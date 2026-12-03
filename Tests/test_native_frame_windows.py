import contextlib
import io
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import native_frame_windows as report


class NativeFrameWindowTests(unittest.TestCase):
    def test_flip_on_start_is_excluded_and_flip_on_end_is_counted(self):
        result = report.measure([10_000, 30_000, 40_000], [10_000, 20_000, 10_000], 10_000, 40_000)
        flips, intervals, fps, low, p99, worst = result
        self.assertEqual((flips, intervals, fps), (2, 2, 2_000_000 / 30_000))
        self.assertEqual((low, p99, worst), (50, 20, None))

    def test_partial_first_interval_counts_only_toward_native_fps(self):
        result = report.measure([10_000, 30_000, 40_000], [10_000, 20_000, 10_000], 15_000, 40_000)
        flips, intervals, fps, low, p99, _ = result
        self.assertEqual((flips, intervals, fps, low, p99), (2, 1, 80, 100, 10))

    def test_worst_ten_seconds_can_start_at_interior_flip(self):
        times = [1_000_000, 2_000_000, 3_000_000, 12_000_001, 13_000_001]
        intervals = [1_000_000, 1_000_000, 1_000_000, 9_000_001, 1_000_000]
        self.assertEqual(report.measure(times, intervals, 0, 13_000_001)[-1], 0.1)

    def test_headerless_capture_reports_complete_window_and_flags_truncated_tail(self):
        with tempfile.TemporaryDirectory() as temporary:
            frames = Path(temporary) / "frames.csv"
            log = Path(temporary) / "host.log"
            frames.write_text("10000,10000\n20000,10000\n30000,10000\n", encoding="utf-8")
            log.write_text(
                "Live: seq 1 applied at CP flip 1 (t_ms 10, t_us 10000, cp_busy_us 100): no change\n"
                "Live: seq 2 applied at CP flip 2 (t_ms 20, t_us 20000, cp_busy_us 200): no change\n"
                "Live: seq 3 applied at CP flip 4 (t_ms 40, t_us 40000, cp_busy_us 400)"
                " gpu [busy_us 200, idle_us 100, starved_us 30, cmdbufs 9]: no change\n",
                encoding="utf-8",
            )
            output, errors = io.StringIO(), io.StringIO()
            args = ["native_frame_windows.py", str(frames), str(log)]
            with patch("sys.argv", args), contextlib.redirect_stdout(output), contextlib.redirect_stderr(errors):
                self.assertEqual(report.main(), 1)
            self.assertIn("1,2,10000,20000,1,1,1,100.000", output.getvalue())
            self.assertIn("seq 2 to 3: frame capture does not cover both markers", errors.getvalue())
            with patch("sys.argv", [*args, "--window", "1:2"]), contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(report.main(), 0)


if __name__ == "__main__":
    unittest.main()
