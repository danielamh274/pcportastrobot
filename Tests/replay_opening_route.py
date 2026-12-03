#!/usr/bin/env python3
"""Replay a benchmark route through a dedicated APS5_PAD_INPUT_FILE."""

import argparse
import os
from pathlib import Path
import tempfile
import time


TOWER_ROUTE = "trapped-in-time-first-board-01"
TOWER_CHECKPOINT_ROUTE = "trapped-in-time-final-checkpoint-01"


# Each row contains the offset, hold time (both in ms), button mask and left stick X/Y.
# Rows may include right stick X/Y. Omitted axes default to 128 (centered).
TOWER_BOARD_APPROACH = (
    (400, 640, 0, 78, 158),
    (3300, 480, 16384, 22, 94),
    (3780, 420, 0, 36, 108),
    (5050, 260, 0, 69, 124),
    (5850, 410, 512, 128, 128),
    (6260, 700, 512, 0, 48),
    (6960, 620, 0, 0, 48),
    (8350, 210, 32768, 12, 150),
    (8560, 1080, 0, 9, 159),
    (9640, 250, 0, 0, 108),
    (9950, 720, 512, 128, 128),
    (10670, 500, 0, 0, 116),
)


ROUTES = {
    "creamy-canyon-01": (
        (250, 850, 0, 128, 20),
        (1250, 650, 16384, 128, 20),
        (2050, 300, 32768, 128, 48),
        (2500, 700, 0, 172, 36),
        (3350, 650, 16384, 172, 36),
        (4150, 280, 32768, 128, 128),
        (4650, 850, 0, 156, 44),
        (5750, 550, 16384, 112, 40),
        (6500, 1050, 32768, 113, 62),
        (7850, 550, 0, 98, 50),
        (8550, 300, 32768, 128, 128),
        (9500, 800, 0, 120, 70),
        (10900, 625, 16384, 128, 52),
        (12200, 900, 0, 156, 54),
        (13800, 400, 32768, 128, 64),
        (14900, 650, 16384, 105, 64),
        (16500, 650, 0, 128, 60),
        (17500, 500, 0, 128, 128),
    ),
    "turtles-in-trash-01": (
        (250, 1200, 0, 128, 20),
        (1650, 610, 16384, 128, 20),
        (2450, 250, 32768, 128, 40),
        (2850, 950, 0, 128, 20),
        (3950, 450, 32768, 128, 48),
        (4700, 450, 32768, 128, 48),
        (5400, 850, 32768, 128, 240),
        (6650, 900, 16384, 128, 20),
        (7800, 1000, 32768, 128, 52),
        (9050, 1900, 0, 128, 20),
        (11200, 850, 16384, 128, 34),
        (12300, 1200, 0, 128, 36),
        (13750, 300, 32768, 128, 42),
        (14350, 1100, 32768, 128, 226),
        (15800, 1000, 0, 128, 42),
        (17200, 800, 0, 128, 128),
    ),
    "encore-shelf-01": (
        (250, 3350, 0, 128, 20),
        (3750, 275, 16384, 128, 20),
        (4060, 150, 0, 128, 20),
        (4260, 700, 16384, 128, 20),
        (5250, 300, 32768, 128, 48),
        (5900, 300, 32768, 128, 128),
        (8150, 700, 0, 128, 36),
        (9200, 350, 768, 128, 128),
        (10000, 800, 0, 128, 28),
        (11200, 350, 768, 128, 60),
        (12900, 400, 0, 128, 56),
        (17500, 500, 0, 128, 128),
    ),
    "dashing-dillo-wedge-01": (
        (450, 200, 0, 128, 128),
        (2280, 125, 0, 94, 128),
        (2900, 125, 0, 162, 128),
        (5630, 125, 0, 162, 128),
        (6250, 125, 0, 94, 128),
        (9200, 130, 0, 128, 108),
        (9760, 130, 0, 128, 149),
        (12490, 270, 0, 76, 14),
        (12760, 680, 16384, 36, 16),
        (13440, 820, 0, 128, 128),
    ),
    TOWER_ROUTE: (
        *TOWER_BOARD_APPROACH,
        (11300, 200, 0, 128, 128),
    ),
    TOWER_CHECKPOINT_ROUTE: (
        *TOWER_BOARD_APPROACH,
        (12050, 1050, 512, 128, 128),
        (13100, 620, 16384, 128, 0),
        (14050, 370, 16384, 212, 18),
        (14580, 620, 16384, 212, 14),
        (15200, 410, 0, 212, 19),
        (15680, 510, 16384, 187, 10),
        (16190, 300, 0, 145, 53),
        (17250, 250, 0, 128, 128),
    ),
    # Chewy uses the recorded submission offsets, rounded to the nearest ms.
    "mighty-chewy-roof-01": (
        (0, 2170, 0, 128, 13),
        (2170, 310, 16384, 146, 14),
        (2480, 900, 512, 146, 14),
        (3832, 480, 0, 128, 16),
        (4136, 410, 0, 188, 135),
        (4618, 650, 32768, 149, 141),
        (5458, 360, 16384, 188, 134),
        (5953, 450, 0, 142, 173),
        (6502, 500, 32768, 90, 134),
        (7545, 420, 16384, 70, 123),
        (7726, 420, 0, 113, 97),
        (8335, 560, 32768, 146, 136),
        (9086, 450, 0, 180, 144),
        (9660, 420, 16384, 80, 101),
        (10181, 220, 0, 128, 128),
    ),
}


LEVELS = {
    "creamy-canyon-01": ("bumper_enemy_snowy_canyon", 26),
    "turtles-in-trash-01": ("hoover_beach", 28),
    "encore-shelf-01": ("cymbal_party_land", 2),
    "dashing-dillo-wedge-01": ("symbol_challenge_triangle3", 0),
    "mighty-chewy-roof-01": ("enemy_gorilla", 0),
    TOWER_ROUTE: ("rocket_hourglass", 0),
    TOWER_CHECKPOINT_ROUTE: ("rocket_hourglass", 0),
}
REGIONAL_TAIL_MS = {
    TOWER_ROUTE: 0,
    TOWER_CHECKPOINT_ROUTE: 0,
    "dashing-dillo-wedge-01": 100,
    "mighty-chewy-roof-01": 350,
}
ENCORE_LANDING = (
    b"PLAY: SubLevelLocator sublevel_locator_space_area "
    b"[92CCA390-43F2-BF0C-1DD5-CBAC08D957A3], state changed 7->3"
)
TOWER_CAVE = b"PLAY: SubLevelLocator sublevel_locator [71BC5D5E-4095-C726-93D4-F597AC679027], "
TOWER_SUSPENSION = TOWER_CAVE + b"state changed 7->6"
TOWER_HANDOFF_MS = 2950
PAD_POLL_MARGIN_MS = 150
SECOND = 1_000_000_000
LEVEL_START = b"GAME: Level has started: "


def wait_until(deadline):
    while (remaining := deadline - time.monotonic_ns()) > 0:
        time.sleep(remaining / SECOND)


def command(sequence, buttons=0, hold_ms=1, x=128, y=128, rx=128, ry=128):
    return f"{sequence} {buttons} {hold_ms} {x} {y} {rx} {ry}\n".encode("ascii")


def timeline_command(sequence, events):
    rows = [f"APS5_PAD_TIMELINE 1 {sequence} {len(events)}"]
    for offset, hold, buttons, x, y, *right in events:
        rx, ry = right or (128, 128)
        rows.append(f"{offset} {hold} {buttons} {x} {y} {rx} {ry}")
    return ("\n".join(rows) + "\n").encode("ascii")


def publish(path, current, replacement):
    temporary = None
    try:
        with tempfile.NamedTemporaryFile(dir=path.parent, delete=False) as stream:
            temporary = Path(stream.name)
            stream.write(replacement)
        # Windows can briefly deny replacement while the guest is reading the file.
        for attempt in range(6):
            if path.is_symlink():
                raise ValueError(f"expected a regular command file: {path}")
            if path.exists():
                if not path.is_file() or path.stat().st_nlink != 1:
                    raise ValueError(f"expected a dedicated command file: {path}")
                with path.open("rb") as stream:
                    existing = stream.read(len(current) + 1)
            else:
                existing = b""
            if existing != current:
                raise ValueError(f"command file changed outside this replay: {path}")
            try:
                os.replace(temporary, path)
                return
            except PermissionError:
                if os.name != "nt" or attempt == 5:
                    raise
                time.sleep(0.01)
    finally:
        if temporary is not None:
            temporary.unlink(missing_ok=True)


def check_empty(path):
    if path.is_symlink() or (
        path.exists() and (
            not path.is_file() or path.stat().st_nlink != 1 or path.stat().st_size != 0
        )
    ):
        raise ValueError(f"use an empty or absent dedicated command file: {path}")


def open_log(path):
    deadline = time.monotonic_ns() + 180 * SECOND
    while time.monotonic_ns() < deadline:
        if path.is_symlink():
            raise ValueError(f"expected a regular run log: {path}")
        if path.is_file():
            return path.open("rb")
        time.sleep(0.05)
    raise RuntimeError(f"timed out waiting for run log: {path}")


class RunLog:
    def __init__(self, stream):
        self.stream = stream
        self.path = Path(stream.name)
        info = os.fstat(stream.fileno())
        self.identity = info.st_dev, info.st_ino
        self.size = info.st_size

    def extent(self):
        try:
            current = self.path.stat()
        except FileNotFoundError as error:
            raise RuntimeError(f"run log disappeared: {self.path}") from error
        if (self.path.is_symlink() or (current.st_dev, current.st_ino) != self.identity
                or current.st_size < self.size):
            raise RuntimeError(f"run log replaced or truncated: {self.path}")
        self.size = current.st_size
        return self.size

    def read_line(self):
        position = self.stream.tell()
        available = self.extent() - position
        if not available:
            return None
        line = self.stream.readline(available)
        if not line.endswith(b"\n"):
            self.stream.seek(position)
            return None
        return position, line.removesuffix(b"\n").removesuffix(b"\r")

    def wait(self, expected, timeout, *, prefix=False, guard=None, fresh_after=0):
        deadline = time.monotonic_ns() + timeout * SECOND
        while time.monotonic_ns() < deadline:
            entry = self.read_line()
            if entry is None:
                time.sleep(0.05)
                continue
            position, line = entry
            if line == expected or (prefix and line.startswith(expected)):
                if position < fresh_after:
                    raise RuntimeError("cave suspension was already in the log when armed")
                return
            if guard:
                guard(line)
            if b"(exit, serialize" in line:
                raise RuntimeError("game exited while waiting for the route")
        raise RuntimeError(f"timed out waiting for {expected.decode('ascii')}")


def check_level(line):
    if line.startswith(LEVEL_START):
        raise RuntimeError("level changed or restarted after the expected level started")


def check_tower(line):
    check_level(line)
    if line.startswith(TOWER_CAVE + b"restore to "):
        raise RuntimeError("cave state restored after the expected level started")


def arm_tower(log):
    input("With the chicken equipped, stop inside the cave before the sand warp and press Enter. ")
    armed_at = log.extent()
    print("Armed. Take the sand warp, boost straight up outside, then release the controls.",
          flush=True)
    log.wait(TOWER_SUSPENSION, 180, guard=check_tower, fresh_after=armed_at)
    deadline = time.monotonic_ns() + TOWER_HANDOFF_MS * 1_000_000
    print(f"Cave suspended. Handoff in {TOWER_HANDOFF_MS / 1000:g} seconds.", flush=True)
    wait_until(deadline)


def check_tower_handoff(line):
    check_tower(line)
    if line.startswith(TOWER_CAVE + b"state changed "):
        raise RuntimeError("cave state changed again after suspension")


def watch_tower(log):
    while (entry := log.read_line()) is not None:
        _, line = entry
        check_tower_handoff(line)
        if b"(exit, serialize" in line:
            raise RuntimeError("game exited during the route")


def mark(log, path, current, guard=check_level):
    sequence = str(time.monotonic_ns()).encode("ascii")
    replacement = b"KYTY_LIVE_SEQ=" + sequence + b"\n"
    publish(path, current, replacement)
    log.wait(b"Live: seq " + sequence + b" applied at CP flip ", 15,
             prefix=True, guard=guard)
    return sequence.decode("ascii"), replacement


def play(path, sequence, current, events, on_start, before_pulse=None):
    on_start()
    try:
        started = time.monotonic_ns()
        for offset, hold, buttons, *axes in events:
            deadline = started + offset * 1_000_000
            wait_until(deadline)
            if before_pulse:
                before_pulse()
            if time.monotonic_ns() >= deadline + hold * 1_000_000:
                raise RuntimeError(f"missed the pulse scheduled at {offset} ms")
            sequence += 1
            replacement = command(sequence, buttons, hold, *axes)
            publish(path, current, replacement)
            current = replacement
        offset, hold, *_ = events[-1]
        wait_until(started + (offset + hold) * 1_000_000)
    finally:
        publish(path, current, command(sequence + 1))


def play_timeline(path, sequence, current, events, watch):
    replacement = timeline_command(sequence, events)
    offset, hold, *_ = events[-1]
    submitted = False
    try:
        publish(path, current, replacement)
        submitted = True
        deadline = time.monotonic_ns() + (offset + hold + PAD_POLL_MARGIN_MS) * 1_000_000
        while time.monotonic_ns() < deadline:
            watch()
            wait_until(min(deadline, time.monotonic_ns() + 100_000_000))
        watch()
    finally:
        if not submitted and path.is_file() and not path.is_symlink():
            # Replacement may have completed immediately before an interrupt.
            with path.open("rb") as stream:
                submitted = stream.read(len(replacement) + 1) == replacement
        if submitted:
            publish(path, replacement, command(sequence + 1))


def replay(args, run_dir):
    pad_path = run_dir / "pad.txt"
    live_path = run_dir / "live.txt"
    log_path = args.log.absolute() if args.log else None
    if log_path and (log_path.exists() or log_path.is_symlink()):
        raise ValueError(f"move the previous log away before launching: {log_path}")
    if log_path in (pad_path, live_path):
        raise ValueError("the run log must be separate from the command files")
    sequence = max(1, time.monotonic_ns())
    current = b""
    check_empty(pad_path)
    if args.measure:
        check_empty(live_path)
    events = ROUTES[args.route]
    if args.manual and log_path is None:
        play(pad_path, sequence, current, events,
             lambda: input("Press Enter when Astro is settled at the route start. "))
        return
    print(f"Waiting for a fresh game log at {log_path}", flush=True)
    with open_log(log_path) as stream:
        log = RunLog(stream)
        checkpoint = args.route == TOWER_CHECKPOINT_ROUTE
        tower = checkpoint or args.route == TOWER_ROUTE
        guard = check_tower_handoff if tower else check_level
        level, delay = LEVELS[args.route]
        start_seq = None
        live = b""

        def on_start():
            nonlocal start_seq, live
            log.wait(LEVEL_START + level.encode("ascii"), 180)
            if args.route == "encore-shelf-01":
                log.wait(ENCORE_LANDING, 180, guard=check_level)
            if tower:
                arm_tower(log)
                watch_tower(log)
            elif args.manual:
                input("Expected level started. Press Enter at the route's start landmark. ")
            else:
                wait_until(time.monotonic_ns() + delay * SECOND)
            if args.measure:
                start_seq, live = mark(log, live_path, live, guard)
            requirement = " with queued analog input (requires AnyPS5 patch 0043)" if checkpoint else ""
            print(f"Replaying {args.route}{requirement}", flush=True)

        if checkpoint:
            on_start()
            play_timeline(pad_path, sequence, current, events, lambda: watch_tower(log))
        else:
            play(pad_path, sequence, current, events, on_start,
                 (lambda: watch_tower(log)) if tower else None)
        if args.measure:
            tail_ms = REGIONAL_TAIL_MS.get(args.route, 1000)
            wait_until(time.monotonic_ns() + tail_ms * 1_000_000)
            if tower:
                watch_tower(log)
            end_seq, _ = mark(log, live_path, live, guard)
            if checkpoint:
                print("Check that Astro is on the patterned floor and the final checkpoint marker is lit blue.",
                      flush=True)
            print(f"Traversal window {start_seq}:{end_seq}", flush=True)


def main():
    parser = argparse.ArgumentParser(
        description=__doc__,
        epilog=f"{TOWER_CHECKPOINT_ROUTE} requires libScePad from AnyPS5 patch 0043 or later.",
    )
    parser.add_argument("route", choices=ROUTES)
    parser.add_argument("run_dir", type=Path, help="existing directory for this run's command files")
    parser.add_argument("--log", type=Path, help="fresh launcher stdout log")
    parser.add_argument("--manual", action="store_true",
                        help="press Enter at the route landmark to start or arm the replay")
    parser.add_argument("--measure", action="store_true", help="acknowledge traversal through KYTY_LIVE_FILE")
    args = parser.parse_args()
    if args.route in REGIONAL_TAIL_MS:
        if not (args.manual and args.log and args.measure):
            parser.error("regional routes require --manual, --log and --measure")
    elif bool(args.log) == args.manual:
        parser.error("opening routes require exactly one of --log or --manual")
    if args.measure and not args.log:
        parser.error("--measure requires --log")
    try:
        run_dir = args.run_dir.resolve(strict=True)
        lock = run_dir / ".opening-replay.lock"
        with lock.open("x"):
            pass
        try:
            replay(args, run_dir)
        finally:
            lock.unlink()
    except FileExistsError:
        parser.exit(2, "replay: another replay owns this run directory\n")
    except KeyboardInterrupt:
        parser.exit(130, "\nReplay interrupted.\n")
    except (EOFError, OSError, RuntimeError, ValueError) as error:
        parser.exit(2, f"replay: {error}\n")


if __name__ == "__main__":
    main()
