#!/usr/bin/env python3
"""Build the Xbox controller-prompt patch data for Astro Bot.

Reads the verified PPSA21564 01.007.000 UI textures, redraws the PlayStation button
glyphs as Xbox ones, and stores only the BC7 blocks that changed. The launcher patches
those blocks into the player's own texture and writes the result to mods/.

Requires numpy, Pillow and texture2ddecoder (pip install numpy pillow texture2ddecoder).
"""
from __future__ import annotations

import argparse
import hashlib
import os
import re
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
import texture2ddecoder

TEXTURES = "data/prein/ui/gfx"
HEADER = 0x10000
PAYLOAD = 0x10000
ELEMENT = 16

XBOX = {
    "A": (92, 184, 60),
    "B": (226, 62, 62),
    "X": (72, 146, 226),
    "Y": (240, 200, 60),
}

# (texture, caption, style, tint). style: xbox = Xbox colour, white = white,
# auto = keep the texture's own caption colour.
ASSETS = [
    ("ui_buuton_ps5_cross.gnfp", "A", "xbox", None),
    ("ui_buuton_ps5_circle.gnfp", "B", "xbox", None),
    ("ui_buuton_ps5_square.gnfp", "X", "xbox", None),
    ("ui_buuton_ps5_triangle.gnfp", "Y", "xbox", None),
    ("nx_ui_btn_shapes_cross.gnfp", "A", "white", (92, 184, 60)),
    ("nx_ui_btn_shapes_circle.gnfp", "B", "white", (226, 62, 62)),
    ("nx_ui_btn_shapes_square.gnfp", "X", "white", (72, 146, 226)),
    ("nx_ui_btn_shapes_tri.gnfp", "Y", "white", (240, 200, 60)),
    ("nx_ui_btn_shapes_cross_2.gnfp", "A", "white", (92, 184, 60)),
    ("nx_ui_btn_shapes_circle_2.gnfp", "B", "white", (226, 62, 62)),
    ("ui_buuton_1.gnfp", "A", "xbox", None),
    ("ui_buuton_2.gnfp", "A", "xbox", None),
    ("ui_buuton_3.gnfp", "A", "xbox", None),
    ("ui_buuton_4.gnfp", "A", "xbox", None),
    ("ui_buuton_ps5_l2.gnfp", "LT", "white", None),
    ("ui_buuton_ps5_r2.gnfp", "RT", "white", None),
    ("ui_buuton_1_r2.gnfp", "RT", "auto", None),
    ("ui_buuton_2_r2.gnfp", "RT", "auto", None),
    ("ui_buuton_3_r2.gnfp", "RT", "auto", None),
    ("ui_buuton_4_r2.gnfp", "RT", "auto", None),
    ("nx_ui_btn_basic_06.gnfp", "RT", "auto", None),
    ("nx_ui_btn_basic_06_3.gnfp", "RT", "auto", None),
    ("nx_ui_btn_basic_07.gnfp", "LT", "auto", None),
    ("nx_ui_btn_basic_08.gnfp", "RB", "auto", None),
    ("nx_ui_btn_basic_09.gnfp", "LB", "auto", None),
]

FONT = Path(__file__).resolve().parents[2] / "AstroHybrid.App.Avalonia" / "Assets" / "Fonts" / "selawkb.ttf"
WEIGHTS = np.array([0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64], dtype=np.int32)


# ---------------------------------------------------------------- PS5 texture layout
def _thin64k(x: int, y: int) -> int:
    offset = 0
    offset ^= (x << 6) & 0xC0
    offset ^= (x << 7) & 0x200
    offset ^= (x << 8) & 0x800
    offset ^= (x << 9) & 0x2000
    offset ^= (x << 10) & 0x8000
    offset ^= (y << 4) & 0x30
    offset ^= (y << 6) & 0x100
    offset ^= (y << 7) & 0x400
    offset ^= (y << 8) & 0x1000
    offset ^= (y << 9) & 0x4000
    return offset


def deswizzle(tiled: bytes, width: int = 256, height: int = 256) -> bytes:
    wide, high = width // 4, height // 4
    blocks_per_row = ((wide + 63) // 64)
    out = bytearray(wide * high * ELEMENT)
    for y in range(high):
        for x in range(wide):
            block = x // 64 + blocks_per_row * (y // 64)
            src = block * 0x10000 + _thin64k(x % 64, y % 64)
            dst = (y * wide + x) * ELEMENT
            out[dst:dst + ELEMENT] = tiled[src:src + ELEMENT]
    return bytes(out)


def swizzle(linear: bytes, width: int = 256, height: int = 256) -> bytes:
    wide, high = width // 4, height // 4
    blocks_per_row = ((wide + 63) // 64)
    out = bytearray(blocks_per_row * ((high + 63) // 64) * 0x10000)
    for y in range(high):
        for x in range(wide):
            block = x // 64 + blocks_per_row * (y // 64)
            dst = block * 0x10000 + _thin64k(x % 64, y % 64)
            src = (y * wide + x) * ELEMENT
            out[dst:dst + ELEMENT] = linear[src:src + ELEMENT]
    return bytes(out)


# ---------------------------------------------------------------- BC7 mode 6 encoder
def _endpoints(px):
    mean = px.mean(axis=1, keepdims=True)
    d = px - mean
    cov = np.einsum("nia,nib->nab", d, d) / 16.0
    v = np.ones((px.shape[0], 4), dtype=np.float64)
    v[:, 0] += 0.01
    for _ in range(8):
        v = np.einsum("nab,nb->na", cov, v)
        n = np.linalg.norm(v, axis=1, keepdims=True)
        v = np.where(n > 1e-9, v / np.maximum(n, 1e-9), np.array([[1.0, 0.0, 0.0, 0.0]]))
    t = np.einsum("nia,na->ni", d, v)
    return mean[:, 0, :] + v * t.min(axis=1)[:, None], mean[:, 0, :] + v * t.max(axis=1)[:, None]


def _refine(px, idx):
    w = WEIGHTS[idx] / 64.0
    a = 1.0 - w
    aa = (a * a).sum(1)
    ab = (a * w).sum(1)
    bb = (w * w).sum(1)
    ax = np.einsum("ni,nic->nc", a, px)
    bx = np.einsum("ni,nic->nc", w, px)
    det = aa * bb - ab * ab
    ok = np.abs(det) > 1e-6
    det = np.where(ok, det, 1.0)
    e0 = np.zeros((px.shape[0], 4))
    e1 = np.zeros_like(e0)
    e0[ok] = ((bb * ax.T - ab * bx.T).T / det[:, None])[ok]
    e1[ok] = ((aa * bx.T - ab * ax.T).T / det[:, None])[ok]
    mean = px.mean(1)
    e0[~ok] = mean[~ok]
    e1[~ok] = mean[~ok]
    return np.clip(e0, 0, 255), np.clip(e1, 0, 255)


def _quantize(e, p):
    q = np.clip(np.round((e - p) / 2.0), 0, 127).astype(np.int32)
    return q, (q << 1) | p


def _indices(px, c0, c1):
    palette = ((64 - WEIGHTS)[None, :, None] * c0[:, None, :] +
               WEIGHTS[None, :, None] * c1[:, None, :] + 32) >> 6
    diff = px[:, :, None, :] - palette[:, None, :, :]
    err = (diff * diff).sum(-1)
    idx = err.argmin(-1)
    return idx, np.take_along_axis(err, idx[..., None], -1)[..., 0].sum(1)


def encode_blocks(blocks):
    blocks = blocks.astype(np.float64)
    n = blocks.shape[0]
    e0, e1 = _endpoints(blocks)
    best_err = np.full(n, np.inf)
    best = None
    for _ in range(3):
        for p0 in (0, 1):
            for p1 in (0, 1):
                q0, c0 = _quantize(e0, p0)
                q1, c1 = _quantize(e1, p1)
                idx, err = _indices(blocks, c0, c1)
                better = err < best_err
                if best is None:
                    best = [q0.copy(), q1.copy(), np.full(n, p0), np.full(n, p1), idx.copy()]
                    best_err = err
                else:
                    for k, value in enumerate((q0, q1, np.full(n, p0), np.full(n, p1), idx)):
                        best[k][better] = value[better]
                    best_err = np.where(better, err, best_err)
        e0, e1 = _refine(blocks, best[4])
    q0, q1, p0, p1, idx = best
    swap = idx[:, 0] >= 8
    q0s = np.where(swap[:, None], q1, q0)
    q1s = np.where(swap[:, None], q0, q1)
    p0s = np.where(swap, p1, p0)
    p1s = np.where(swap, p0, p1)
    idx = np.where(swap[:, None], 15 - idx, idx)
    out = np.zeros((n, 16), dtype=np.uint8)
    for b in range(n):
        bits = 1 << 6
        pos = 7
        for ch in range(4):
            bits |= int(q0s[b, ch]) << pos
            pos += 7
            bits |= int(q1s[b, ch]) << pos
            pos += 7
        bits |= int(p0s[b]) << pos
        pos += 1
        bits |= int(p1s[b]) << pos
        pos += 1
        bits |= int(idx[b, 0]) << pos
        pos += 3
        for i in range(1, 16):
            bits |= int(idx[b, i]) << pos
            pos += 4
        out[b] = np.frombuffer(bits.to_bytes(16, "little"), dtype=np.uint8)
    return out.tobytes()


# ---------------------------------------------------------------- glyph redraw
def _components(mask):
    h, w = mask.shape
    labels = np.zeros((h, w), dtype=np.int32)
    current = 0
    for y0 in range(h):
        for x0 in range(w):
            if not mask[y0, x0] or labels[y0, x0]:
                continue
            current += 1
            stack = [(y0, x0)]
            labels[y0, x0] = current
            while stack:
                y, x = stack.pop()
                for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    ny, nx = y + dy, x + dx
                    if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not labels[ny, nx]:
                        labels[ny, nx] = current
                        stack.append((ny, nx))
    return labels, current


def _boxes(labels, count, min_area):
    boxes = []
    for i in range(1, count + 1):
        ys, xs = np.nonzero(labels == i)
        if len(xs) >= min_area:
            boxes.append((len(xs), int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max()), i))
    boxes.sort(reverse=True)
    return boxes


def _dilate(mask, radius=1):
    out = mask.copy()
    for _ in range(radius):
        grown = out.copy()
        grown[1:, :] |= out[:-1, :]
        grown[:-1, :] |= out[1:, :]
        grown[:, 1:] |= out[:, :-1]
        grown[:, :-1] |= out[:, 1:]
        out = grown
    return out


def _luminance(rgb):
    return 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]


def _inpaint(rgb, mask, iterations=200):
    out = rgb.astype(np.float32).copy()
    valid = ~mask
    if valid.any():
        out[mask] = np.median(out[valid], axis=0)
    for _ in range(iterations):
        average = (np.roll(out, 1, 0) + np.roll(out, -1, 0) +
                   np.roll(out, 1, 1) + np.roll(out, -1, 1)) * 0.25
        out[mask] = average[mask]
    return np.clip(out, 0, 255).astype(np.uint8)


def _badges(rgba):
    solid = rgba[:, :, 3] > 200
    labels, count = _components(solid)
    selected = []
    for box in _boxes(labels, count, 80):
        _, x0, y0, x1, y1, _ = box
        cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
        if any(ax0 <= cx <= ax1 and ay0 <= cy <= ay1 for _, ax0, ay0, ax1, ay1, _ in selected):
            continue
        selected.append(box)
        if len(selected) == 3:
            break
    return selected


def _analyse(rgba, box, kind):
    x0, y0, x1, y1 = [int(v) for v in box]
    sub = rgba[y0:y1 + 1, x0:x1 + 1]
    solid = sub[:, :, 3] > 200
    h, w = solid.shape
    lum = _luminance(sub[:, :, :3].astype(np.float32))
    yy, xx = np.mgrid[0:h, 0:w]
    radius = np.sqrt(((xx - (w - 1) / 2.0) / max((w - 1) / 2.0, 1)) ** 2 +
                     ((yy - (h - 1) / 2.0) / max((h - 1) / 2.0, 1)) ** 2)
    background = None
    if kind == "face":
        disk = solid & (radius < 0.88)
        background = _inpaint(sub[:, :, :3], disk)
        diff = np.abs(sub[:, :, :3].astype(np.int32) - background.astype(np.int32)).sum(axis=2)
        ink = disk & (diff > 100)
        erase_mask = disk
    else:
        transparent = solid.mean() < 0.5
        if transparent:
            ink = solid
        elif float(np.median(lum[solid])) < 110:
            ink = solid & (lum > 165)
        else:
            ink = solid & (lum < 95)
    labels, count = _components(ink)
    keep = np.zeros_like(ink)
    drop = np.zeros_like(ink)
    for area, cx0, cy0, cx1, cy1, lab in _boxes(labels, count, 6):
        touches = cx0 <= 1 or cy0 <= 1 or cx1 >= w - 2 or cy1 >= h - 2
        if kind != "face" and touches:
            drop |= labels == lab
        else:
            keep |= labels == lab
    if keep.sum() < 8:
        ink = solid & (radius < 0.7)
        labels, count = _components(ink)
        keep = np.zeros_like(ink)
        drop = np.zeros_like(ink)
        for area, cx0, cy0, cx1, cy1, lab in _boxes(labels, count, 4):
            keep |= labels == lab
        if keep.sum() < 4:
            return None
    ys, xs = np.nonzero(keep)
    if kind == "face" and max(xs.max() - xs.min(), ys.max() - ys.min()) > 0.72 * min(w, h):
        side = max(6, int(min(w, h) * 0.52))
        cx, cy = w // 2, h // 2
        keep = np.zeros_like(keep)
        keep[max(0, cy - side // 2):cy + side // 2, max(0, cx - side // 2):cx + side // 2] = True
        ys, xs = np.nonzero(keep)
    core_box = (int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max()))
    if kind != "face" and min(w, h) < 30:
        side = max(6, int(min(w, h) * 0.55))
        cx, cy = x0 + w // 2, y0 + h // 2
        ink_box = (cx - side // 2, cy - side // 2, cx + side // 2, cy + side // 2)
    else:
        ink_box = (core_box[0] + x0, core_box[1] + y0, core_box[2] + x0, core_box[3] + y0)
    fg = np.median(sub[:, :, :3][keep], axis=0).astype(np.uint8)
    if kind == "face":
        erase = erase_mask
    else:
        if min(w, h) < 30:
            erase = solid & (radius < 0.6)
        else:
            erase = _dilate(keep, min(4, max(2, int(min(w, h) / 16)))) & ~drop
    return dict(erase=erase, ink_offset=(x0, y0), ink_box=ink_box, fg=fg, background=background, sub=sub)


def _draw_text(w, h, text):
    image = Image.new("L", (w, h), 0)
    draw = ImageDraw.Draw(image)
    size = max(6, int(h * 2))
    font = ImageFont.truetype(str(FONT), size)
    bbox = draw.textbbox((0, 0), text, font=font)
    while size > 4:
        font = ImageFont.truetype(str(FONT), size)
        bbox = draw.textbbox((0, 0), text, font=font)
        if bbox[2] - bbox[0] <= w and bbox[3] - bbox[1] <= h:
            break
        size -= 1
    bbox = draw.textbbox((0, 0), text, font=font)
    draw.text(((w - (bbox[2] - bbox[0])) / 2 - bbox[0], (h - (bbox[3] - bbox[1])) / 2 - bbox[1]),
              text, font=font, fill=255)
    return np.array(image)


def _tint_fill(sub, tint):
    rgb = sub[:, :, :3].astype(np.float32)
    h, w = sub.shape[0], sub.shape[1]
    yy, xx = np.mgrid[0:h, 0:w]
    radius = np.sqrt(((xx - (w - 1) / 2.0) / max((w - 1) / 2.0, 1)) ** 2 +
                     ((yy - (h - 1) / 2.0) / max((h - 1) / 2.0, 1)) ** 2)
    solid = sub[:, :, 3] > 200
    maximum = rgb.max(axis=2)
    minimum = rgb.min(axis=2)
    saturation = np.where(maximum > 0, (maximum - minimum) / np.maximum(maximum, 1), 0)
    ring = (saturation < 0.3) & (maximum > 150)
    fill = solid & (radius < 0.93) & ~ring
    values = maximum[fill]
    if values.size == 0:
        return
    low, high = np.percentile(values, 5), np.percentile(values, 95)
    span = max(high - low, 1)
    scale = (0.5 + 0.5 * np.clip((maximum - low) / span, 0, 1))[:, :, None]
    sub[:, :, :3][fill] = np.clip(np.array(tint, dtype=np.float32) * scale[fill], 0, 255).astype(np.uint8)


def apply_prompt(rgba, text, color, tint):
    kind = "label" if len(text) > 1 else "face"
    infos = []
    for box in _badges(rgba):
        info = _analyse(rgba, box[1:5], kind)
        if info is not None:
            infos.append(info)
    if not infos:
        return 0
    if color is not None:
        texture_fg = np.array(color, dtype=np.uint8)
    else:
        texture_fg = max((i["fg"] for i in infos), key=lambda c: int(c[0]) + int(c[1]) + int(c[2]))
    for info in infos:
        sub = info["sub"]
        erase = info["erase"]
        if info["background"] is not None:
            sub[:, :, :3][erase] = info["background"][erase]
        else:
            sub[:, :, :3] = _inpaint(sub[:, :, :3], erase)
        sub[:, :, 3][erase] = 255
        if tint is not None:
            _tint_fill(sub, tint)
        x0, y0, x1, y1 = info["ink_box"]
        mask = _draw_text(x1 - x0 + 1, y1 - y0 + 1, text)
        target = rgba[y0:y1 + 1, x0:x1 + 1]
        alpha = (mask.astype(np.float32) / 255.0)[:, :, None]
        target[:, :, :3] = (target[:, :, :3].astype(np.float32) * (1 - alpha) + texture_fg * alpha).astype(np.uint8)
        target[:, :, 3] = np.maximum(target[:, :, 3], mask)
    return len(infos)


# ---------------------------------------------------------------- build
def _blocks(rgba):
    h, w, _ = rgba.shape
    return rgba.reshape(h // 4, 4, w // 4, 4, 4).transpose(0, 2, 1, 3, 4).reshape(-1, 16, 4)


# ---------------------------------------------------------------- localization text rules
def _build_single_text_patch(gt_path: Path, preview_lines: list[str] | None) -> tuple[bytes, list[tuple[str, str, str, str]]]:
    raw_bytes = gt_path.read_bytes()
    digest = hashlib.sha256(raw_bytes).digest()
    tree = ET.fromstring(raw_bytes.decode("utf-8"))
    langs_el = tree.find(".//langs")
    if langs_el is None:
        raise SystemExit(f"{gt_path}: <langs> element not found")

    rules: list[tuple[str, str, str, str]] = []
    for lang_el in langs_el:
        lang = lang_el.tag
        el = lang_el.find("options_acc_camera_exp_01")
        if el is None or not el.text:
            raise SystemExit(f"{gt_path}: missing options_acc_camera_exp_01 for {lang}")
        val = el.text
        if "\u3007" in val:
            rules.append((lang, "options_acc_camera_exp_01", "\u3007", "B"))
            after = val.replace("\u3007", "B")
        elif lang == "hu":
            # Hungarian definite article agrees with consonant "B" ("a B" instead of "az O").
            rules.append((lang, "options_acc_camera_exp_01", "az O gomb", "a B gomb"))
            rules.append((lang, "options_acc_camera_exp_01", "Az O gomb", "A B gomb"))
            after = val.replace("az O gomb", "a B gomb").replace("Az O gomb", "A B gomb")
        else:
            if not re.findall(r"(?:^|[\s(])O(?:[\s\-\.]|$)", val):
                raise SystemExit(f"{gt_path}: no O button token in {lang}/options_acc_camera_exp_01")
            after = val
            seen: list[tuple[str, str]] = []
            for tok in re.finditer(r"([^\w]|^)O([^\w]|$)", val):
                # Avoid newline-prefixed tokens (raw XML may use CRLF or LF) and overlapping rules.
                lead = "" if tok.group(1) in ("\r", "\n") else tok.group(1)
                pair = (lead + "O" + tok.group(2), lead + "B" + tok.group(2))
                if pair not in seen:
                    seen.append(pair)
            for old_tok, new_tok in seen:
                if old_tok not in after:
                    continue
                rules.append((lang, "options_acc_camera_exp_01", old_tok, new_tok))
                after = after.replace(old_tok, new_tok)
        if after == val:
            raise SystemExit(f"{gt_path}: no change for {lang}/options_acc_camera_exp_01")
        if preview_lines is not None:
            preview_lines.append(f"[{lang}] options_acc_camera_exp_01:\n  - {val!r}\n  + {after!r}\n")

        el = lang_el.find("options_acc_doublepush_exp_02")
        if el is None or not el.text or "L2" not in el.text or "R2" not in el.text:
            raise SystemExit(f"{gt_path}: invalid options_acc_doublepush_exp_02 for {lang}")
        rules.append((lang, "options_acc_doublepush_exp_02", "L2", "LT"))
        rules.append((lang, "options_acc_doublepush_exp_02", "R2", "RT"))
        if preview_lines is not None:
            after = el.text.replace("L2", "LT").replace("R2", "RT")
            preview_lines.append(f"[{lang}] options_acc_doublepush_exp_02:\n  - {el.text!r}\n  + {after!r}\n")

        el = lang_el.find("options_acc_hold_exp_02")
        if el is None or not el.text or "R2" not in el.text:
            raise SystemExit(f"{gt_path}: invalid options_acc_hold_exp_02 for {lang}")
        rules.append((lang, "options_acc_hold_exp_02", "R2", "RT"))
        if preview_lines is not None:
            after = el.text.replace("R2", "RT")
            preview_lines.append(f"[{lang}] options_acc_hold_exp_02:\n  - {el.text!r}\n  + {after!r}\n")

    _verify_text_rules_roundtrip(raw_bytes.decode("utf-8"), rules, gt_path)
    return digest, rules


def _verify_text_rules_roundtrip(raw_xml: str, rules: list[tuple[str, str, str, str]], gt_path: Path) -> None:
    """Mirror ControllerPrompts.ApplyTextRules on the raw XML bytes (preserving CRLF/LF)."""
    patched = raw_xml
    by_lang: dict[str, dict[str, list[tuple[str, str]]]] = {}
    for lang, tag, find_s, repl_s in rules:
        by_lang.setdefault(lang, {}).setdefault(tag, []).append((find_s, repl_s))
    for lang, tags in by_lang.items():
        lo, lc = f"<{lang}>", f"</{lang}>"
        ls = patched.find(lo)
        if ls < 0:
            raise SystemExit(f"{gt_path}: roundtrip missing {lo}")
        le = patched.find(lc, ls + len(lo))
        if le < 0:
            raise SystemExit(f"{gt_path}: roundtrip unclosed {lo}")
        body = patched[ls:le]
        for tag, tag_rules in tags.items():
            to, tc = f"<{tag}>", f"</{tag}>"
            ts = body.find(to)
            if ts < 0:
                raise SystemExit(f"{gt_path}: roundtrip missing {lang}/{tag}")
            cs = ts + len(to)
            te = body.find(tc, cs)
            if te < 0:
                raise SystemExit(f"{gt_path}: roundtrip unclosed {lang}/{tag}")
            updated = body[cs:te]
            for find_s, repl_s in tag_rules:
                if find_s not in updated:
                    raise SystemExit(f"{gt_path}: roundtrip rule {find_s!r} not found in {lang}/{tag}")
                updated = updated.replace(find_s, repl_s)
            body = body[:cs] + updated + body[te:]
        patched = patched[:ls] + body + patched[le:]
    parsed = ET.fromstring(patched)
    langs_el = parsed.find(".//langs")
    assert langs_el is not None
    for en_lang in ("us", "en"):
        cam = langs_el.find(f"{en_lang}/options_acc_camera_exp_01")
        if cam is None or not cam.text or cam.text.count("B button") != 2 or "O button" in cam.text:
            raise SystemExit(f"{gt_path}: roundtrip {en_lang}/options_acc_camera_exp_01 failed: {cam.text if cam is not None else None!r}")


def build_text_patches(dump: Path, preview: Path, extra_dumps: list[Path]) -> list[tuple[bytes, list[tuple[str, str, str, str]]]]:
    preview_lines = ["Astro Bot game_text.xml Xbox text replacements (31 languages)\n"]
    seen_hashes: set[bytes] = set()
    entries: list[tuple[bytes, list[tuple[str, str, str, str]]]] = []
    for idx, base in enumerate([dump] + extra_dumps):
        gt_path = base / "data" / "common" / "game_text.xml"
        if not gt_path.exists():
            continue
        digest, rules = _build_single_text_patch(gt_path, preview_lines if idx == 0 else None)
        if digest not in seen_hashes:
            seen_hashes.add(digest)
            entries.append((digest, rules))
    (preview / "text_preview.txt").write_text("\n".join(preview_lines), encoding="utf-8")
    return entries


def pack_text_section(text_entries: list[tuple[bytes, list[tuple[str, str, str, str]]]]) -> bytes:
    out = bytearray(struct.pack("<I", len(text_entries)))
    name_b = b"data/common/game_text.xml"
    for text_digest, rules in text_entries:
        out += struct.pack("<H", len(name_b)) + name_b
        out += struct.pack("<B", len(text_digest)) + text_digest
        out += struct.pack("<I", len(rules))
        for lang, tag, find_s, repl_s in rules:
            for s in (lang, tag, find_s, repl_s):
                sb = s.encode("utf-8")
                out += struct.pack("<H", len(sb)) + sb
    return bytes(out)


def build(dump: Path, output: Path, preview: Path, extra_dumps: list[Path]):
    preview.mkdir(parents=True, exist_ok=True)
    entries = []
    for name, text, style, tint in ASSETS:
        source = (dump / TEXTURES / name).read_bytes()
        if len(source) != HEADER + PAYLOAD:
            raise SystemExit(f"{name}: unexpected size {len(source)}")
        header, payload = source[:HEADER], source[HEADER:]
        linear = deswizzle(payload)
        original = np.frombuffer(texture2ddecoder.decode_bc7(linear, 256, 256), dtype=np.uint8)
        original = original.reshape(256, 256, 4)[:, :, [2, 1, 0, 3]].copy()
        rgba = original.copy()
        color = XBOX[text] if style == "xbox" else ((255, 255, 255) if style == "white" else None)
        count = apply_prompt(rgba, text, color, tint)
        if count == 0:
            raise SystemExit(f"{name}: no glyphs found")
        changed = np.any(rgba != original, axis=2)
        ys, xs = np.nonzero(changed)
        new_blocks = _blocks(rgba)
        patches = []
        for index in sorted(set((ys // 4 * 64 + xs // 4).tolist())):
            encoded = np.frombuffer(encode_blocks(new_blocks[index:index + 1].reshape(1, 16, 4)), dtype=np.uint8)
            if not np.array_equal(encoded, np.frombuffer(linear[index * 16:(index + 1) * 16], dtype=np.uint8)):
                patches.append((index, encoded.tobytes()))
        check = bytearray(linear)
        for index, data in patches:
            check[index * 16:(index + 1) * 16] = data
        decoded = np.frombuffer(texture2ddecoder.decode_bc7(bytes(check), 256, 256), dtype=np.uint8)
        decoded = decoded.reshape(256, 256, 4)[:, :, [2, 1, 0, 3]].astype(np.float64)
        mse = ((decoded - rgba.astype(np.float64)) ** 2).mean()
        psnr = 10 * np.log10(255 * 255 / max(mse, 1e-9))
        if psnr < 30:
            raise SystemExit(f"{name}: patched texture quality is too low ({psnr:.1f} dB)")
        entries.append((name, header, payload, hashlib.sha256(payload).digest(), patches, rgba))
        array = rgba.copy()
        checker = np.zeros((256, 256, 3), dtype=np.uint8)
        a = array[:, :, 3:4].astype(np.float32) / 255.0
        yy, xx = np.mgrid[0:256, 0:256]
        base = ((yy // 8 + xx // 8) % 2 * 55 + 90).astype(np.float32)[:, :, None]
        checker[:] = (array[:, :, :3] * a + base * (1 - a)).astype(np.uint8)
        Image.fromarray(checker).save(preview / name.replace(".gnfp", ".png"))
        print(f"{name}: {len(patches)} blocks, {psnr:.1f} dB")

    text_entries = build_text_patches(dump, preview, extra_dumps)

    blob = bytearray(b"AHCP" + struct.pack("<I", 2) + struct.pack("<I", len(entries)))
    for name, header, payload, digest, patches, rgba in entries:
        encoded_name = (TEXTURES + "/" + name).encode("utf-8")
        blob += struct.pack("<H", len(encoded_name)) + encoded_name
        blob += struct.pack("<B", len(digest)) + digest
        blob += struct.pack("<I", len(patches))
        for index, data in patches:
            blob += struct.pack("<i", index) + data
    blob += pack_text_section(text_entries)
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_bytes(blob)
    total_rules = sum(len(r) for _, r in text_entries)
    print(f"wrote {output} ({len(blob):,} bytes: {len(entries)} textures, {len(text_entries)} text builds/{total_rules} rules)")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dump", required=True, help="folder with data/prein/ui/gfx and data/common/game_text.xml")
    parser.add_argument("--extra-dump", action="append", default=[], help="additional verified build folder for game_text.xml fingerprints")
    parser.add_argument("--output", default=str(Path(__file__).resolve().parents[2] / "AstroHybrid.App" / "Resources" / "controller-prompts.bin"))
    parser.add_argument("--preview", default=str(Path(__file__).resolve().parents[2] / "work" / "prompts"))
    args = parser.parse_args()
    extras = [Path(p) for p in args.extra_dump]
    dev_app0 = Path(__file__).resolve().parents[2] / "work" / "dev" / "Build" / "RunHybrid" / "app0"
    if not extras and dev_app0.exists():
        extras.append(dev_app0)
    build(Path(args.dump), Path(args.output), Path(args.preview), extras)
    return 0


if __name__ == "__main__":
    sys.exit(main())
