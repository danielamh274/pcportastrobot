#!/usr/bin/env python3
"""Measure native frames between acknowledged CP boundaries from the same run."""

import argparse
from bisect import bisect_right
import csv
from dataclasses import dataclass
from pathlib import Path
import re
import sys

SECOND = 1_000_000
ROLLING_US = 10 * SECOND
APPLIED = re.compile(r"Live: seq (\d+|-) applied\b")
MARKER = re.compile(
    r"Live: seq (\d+|-) applied at CP flip (\d+) "
    r"\(t_ms \d+, t_us (\d+), cp_busy_us (\d+)\)"
    r"(?: gpu \[[^\]]*\])?: (.*)"
)


@dataclass(frozen=True)
class Marker:
    seq: str
    flip: int
    time: int
    busy: int
    change: str


def read_markers(path):
    markers = []
    with path.open(encoding="utf-8-sig", errors="replace") as source:
        for number, line in enumerate(source, 1):
            if not APPLIED.search(line):
                continue
            match = MARKER.search(line)
            if not match:
                raise ValueError(f"{path}:{number}: malformed applied marker")
            seq, flip, time, busy, change = match.groups()
            marker = Marker(seq, int(flip), int(time), int(busy), change.rstrip())
            if markers:
                previous = markers[-1]
                if (
                    marker.flip <= previous.flip
                    or marker.time <= previous.time
                    or marker.busy < previous.busy
                ):
                    raise ValueError(f"{path}:{number}: applied markers out of order")
            markers.append(marker)
    if len(markers) < 2:
        raise ValueError(f"{path}: need at least two applied markers")
    return markers


def read_frames(path):
    times = []
    intervals = []
    with path.open(encoding="utf-8-sig", newline="") as source:
        for number, row in enumerate(csv.reader(source), 1):
            if not row or (number == 1 and row == ["t_us", "interval_us"]):
                continue
            try:
                time, interval = map(int, row)
            except ValueError as error:
                raise ValueError(f"{path}:{number}: expected t_us,interval_us") from error
            if time < interval or interval <= 0:
                raise ValueError(f"{path}:{number}: invalid frame interval")
            if times and abs(time - times[-1] - interval) > 1:
                # The C++ writer floors the timestamp and interval independently.
                raise ValueError(f"{path}:{number}: non-contiguous frame samples")
            if times and time <= times[-1]:
                raise ValueError(f"{path}:{number}: non-increasing frame timestamps")
            times.append(time)
            intervals.append(interval)
    if not times:
        raise ValueError(f"{path}: no frame samples")
    return times, intervals


def worst_10s_fps(times, start, end, first, past_last):
    if end - start < ROLLING_US:
        return None
    # Count flips in (left, left + 10s]. The count can only decrease when a
    # flip exits through the left edge, so check those edges and the start.
    lowest = bisect_right(times, start + ROLLING_US, first, past_last) - first
    right = first
    for index in range(first, past_last):
        left = times[index]
        if left + ROLLING_US > end:
            break
        right = bisect_right(times, left + ROLLING_US, max(right, index + 1), past_last)
        lowest = min(lowest, right - index - 1)
    return lowest / 10


def measure(times, intervals, start, end):
    if end <= start:
        raise ValueError("end marker must follow start marker")
    if start < times[0] - intervals[0] or end > times[-1]:
        raise ValueError("frame capture does not cover both markers")
    first = bisect_right(times, start)
    past_last = bisect_right(times, end)
    # Exclude an interval that began before the start marker from percentiles.
    # Count its ending flip in FPS, which uses wall time between CP markers.
    sample_first = first
    if first < past_last:
        preceding = times[first - 1] if first else times[0] - intervals[0]
        sample_first += preceding < start
    sorted_intervals = sorted(intervals[sample_first:past_last])
    count = len(sorted_intervals)
    if not count:
        raise ValueError("no complete frame intervals")
    slow_count = (count + 99) // 100
    p99_index = (99 * count + 99) // 100 - 1
    return (
        past_last - first,
        count,
        (past_last - first) * SECOND / (end - start),
        slow_count * SECOND / sum(sorted_intervals[-slow_count:]),
        sorted_intervals[p99_index] / 1000,
        worst_10s_fps(times, start, end, first, past_last),
    )


def window_spec(value):
    if not re.fullmatch(r"[0-9]+:[0-9]+", value):
        raise argparse.ArgumentTypeError("expected START_SEQ:END_SEQ")
    return value.split(":")


def select_windows(markers, selected):
    if not selected:
        return zip(markers, markers[1:])
    by_seq = {}
    for marker in markers:
        by_seq.setdefault(marker.seq, []).append(marker)
    windows = []
    for start, end in selected:
        if any(len(by_seq.get(seq, ())) != 1 for seq in (start, end)):
            raise ValueError(f"expected unique acknowledgements for sequences {start} and {end}")
        windows.append((by_seq[start][0], by_seq[end][0]))
    return windows


def main():
    parser = argparse.ArgumentParser(
        description=__doc__,
        epilog=(
            "By default each adjacent marker pair defines a window. FPS counts native flips per "
            "wall second. 1% low is the inverse mean of the slowest ceil(1%) complete "
            "intervals. P99 uses nearest rank. Average CP uses busy-time delta per "
            "CP flip. Worst 10s FPS uses rolling wall-time windows."
        ),
    )
    parser.add_argument("frames", type=Path, help="KYTY_FRAME_TIMES_LOG CSV, with or without header")
    parser.add_argument("log", type=Path, help="same run's host log with KYTY_LIVE_FILE acknowledgements")
    parser.add_argument(
        "--window", action="append", type=window_spec, metavar="START_SEQ:END_SEQ",
        help="report just this sequence pair, repeat for each measured segment",
    )
    args = parser.parse_args()
    try:
        times, intervals = read_frames(args.frames)
        markers = read_markers(args.log)
        windows = select_windows(markers, args.window)
    except (OSError, ValueError, csv.Error) as error:
        parser.exit(2, f"{error}\n")

    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow((
        "start_seq", "end_seq", "start_us", "end_us", "native_flips", "frame_intervals",
        "cp_flips", "fps", "1pct_low_fps", "avg_cp_ms_per_flip", "p99_ms", "worst_10s_fps",
        "start_change",
    ))
    incomplete = False
    for start, end in windows:
        try:
            flips, count, fps, low, p99, worst = measure(times, intervals, start.time, end.time)
        except ValueError as error:
            print(f"seq {start.seq} to {end.seq}: {error}", file=sys.stderr)
            incomplete = True
            continue
        cp_flips = end.flip - start.flip
        avg_cp_ms = (end.busy - start.busy) / cp_flips / 1000
        writer.writerow((
            start.seq, end.seq, start.time, end.time, flips, count, cp_flips,
            f"{fps:.3f}", f"{low:.3f}", f"{avg_cp_ms:.3f}", f"{p99:.3f}",
            "" if worst is None else f"{worst:.3f}", start.change,
        ))
    return int(incomplete)


if __name__ == "__main__":
    sys.exit(main())
