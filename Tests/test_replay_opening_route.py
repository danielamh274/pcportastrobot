import argparse
import contextlib
import io
from pathlib import Path
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import replay_opening_route as replay


class ReplayTest(unittest.TestCase):
    def setUp(self):
        contexts = contextlib.ExitStack()
        self.addCleanup(contexts.close)
        self.run_dir = Path(contexts.enter_context(tempfile.TemporaryDirectory()))
        self.log = self.run_dir / "run.log"
        self.pad = self.run_dir / "pad.txt"
        self.live = self.run_dir / "live.txt"
        self.now = 10 * replay.SECOND
        self.writes = []
        self.output = contexts.enter_context(contextlib.redirect_stdout(io.StringIO()))
        contexts.enter_context(patch.object(replay, "time", SimpleNamespace(
            monotonic_ns=lambda: self.now,
            sleep=lambda seconds: self.advance(round(seconds * replay.SECOND)),
        )))
        publish = replay.publish

        def record(path, current, replacement):
            publish(path, current, replacement)
            self.writes.append((self.now, path, replacement))
            if path == self.live:
                self.acknowledge(replacement)

        contexts.enter_context(patch.object(replay, "publish", side_effect=record))

    def advance(self, nanoseconds):
        self.now += nanoseconds

    def append_log(self, line):
        with self.log.open("ab") as stream:
            stream.write(line + b"\n")

    def acknowledge(self, replacement):
        sequence = replacement.removeprefix(b"KYTY_LIVE_SEQ=").strip()
        self.append_log(b"Live: seq " + sequence + b" applied at CP flip 123")

    def level_log(self, route):
        level = replay.LEVELS[route][0].encode("ascii")
        self.append_log(replay.LEVEL_START + b"hub")
        self.append_log(replay.LEVEL_START + level)
        if route == "encore-shelf-01":
            self.append_log(replay.ENCORE_LANDING)
        return self.log.open("rb")

    def run_route(self, route, *, manual=True, measure=True):
        args = argparse.Namespace(route=route, manual=manual, measure=measure,
                                  log=self.log if measure else None)
        with patch.object(replay, "open_log", side_effect=lambda _: self.level_log(route)):
            replay.replay(args, self.run_dir)

    def assert_pulses(self, route, tail_ms, delay_s=0):
        start, *pulses, release, end = self.writes
        self.assertEqual((start[1], end[1]), (self.live, self.live))
        self.assertEqual(start[0], (10 + delay_s) * replay.SECOND)
        for (offset, hold, buttons, *axes), (timestamp, path, pulse) in zip(
            replay.ROUTES[route], pulses, strict=True
        ):
            self.assertEqual(timestamp, start[0] + offset * 1_000_000)
            self.assertEqual(path, self.pad)
            self.assertEqual(pulse.split()[1:], replay.command(1, buttons, hold, *axes).split()[1:])
        offset, hold, *_ = replay.ROUTES[route][-1]
        self.assertEqual(release[2].split()[1:], [b"0", b"1", b"128", b"128", b"128", b"128"])
        self.assertEqual(release[0], start[0] + (offset + hold) * 1_000_000)
        self.assertEqual(end[0], release[0] + tail_ms * 1_000_000)
        self.assertIn(f"Traversal window {start[0]}:{end[0]}", self.output.getvalue())

    def test_manual_regional_replays_wait_for_operator_and_acknowledgements(self):
        for route, tail in replay.REGIONAL_TAIL_MS.items():
            with self.subTest(route=route):
                def ready(_):
                    self.assertFalse(self.pad.exists())
                    self.assertFalse(self.live.exists())
                    self.assertTrue(self.log.exists())
                    self.advance(5 * replay.SECOND)

                with patch("builtins.input", side_effect=ready) as prompt:
                    self.run_route(route)
                prompt.assert_called_once()
                self.assert_pulses(route, tail, delay_s=5)
                for path in (self.pad, self.live, self.log):
                    path.unlink()
                self.writes.clear()
                self.now = 10 * replay.SECOND

    def test_stock_openings_keep_automatic_delays_and_tail(self):
        for route in ("creamy-canyon-01", "turtles-in-trash-01", "encore-shelf-01"):
            with self.subTest(route=route):
                with patch("builtins.input") as prompt:
                    self.run_route(route, manual=False)
                prompt.assert_not_called()
                self.assert_pulses(route, 1000, replay.LEVELS[route][1])
                for path in (self.pad, self.live, self.log):
                    path.unlink()
                self.writes.clear()
                self.now = 10 * replay.SECOND

    def test_stock_manual_without_log(self):
        with patch("builtins.input") as prompt:
            self.run_route("creamy-canyon-01", measure=False)
        prompt.assert_called_once()
        self.assertFalse(self.log.exists())
        self.assertFalse(self.live.exists())
        self.assertEqual(len(self.writes), len(replay.ROUTES["creamy-canyon-01"]) + 1)

    def test_wrong_level_before_start_ack_blocks_pad_output(self):
        with patch("builtins.input", side_effect=lambda _: self.append_log(replay.LEVEL_START + b"hub")):
            with self.assertRaisesRegex(RuntimeError, "level changed"):
                self.run_route("dashing-dillo-wedge-01")
        self.assertFalse(self.pad.exists())
        self.assertNotIn("Traversal window", self.output.getvalue())

    def test_wrong_level_before_end_ack_blocks_window(self):
        acknowledge = self.acknowledge

        def change_level_before_end(replacement):
            if self.pad.exists():
                self.append_log(replay.LEVEL_START + b"symbol_challenge_triangle3")
            acknowledge(replacement)

        with patch("builtins.input"), patch.object(self, "acknowledge", change_level_before_end):
            with self.assertRaisesRegex(RuntimeError, "level changed"):
                self.run_route("dashing-dillo-wedge-01")
        self.assertNotIn("Traversal window", self.output.getvalue())

    def test_missing_acknowledgement_blocks_pad_output(self):
        with patch("builtins.input"), patch.object(self, "acknowledge"):
            with self.assertRaisesRegex(RuntimeError, "timed out waiting for Live: seq"):
                self.run_route("mighty-chewy-roof-01")
        self.assertFalse(self.pad.exists())

    def test_stale_log_refused(self):
        self.log.touch()
        with self.assertRaisesRegex(ValueError, "previous log"):
            self.run_route("dashing-dillo-wedge-01")
        self.assertFalse(self.pad.exists())

    def test_log_replacement_during_manual_setup_refused(self):
        def replace_log(_):
            self.log.rename(self.run_dir / "moved.log")
            self.log.touch()

        with patch("builtins.input", side_effect=replace_log):
            with self.assertRaisesRegex(RuntimeError, "replaced or truncated"):
                self.run_route("dashing-dillo-wedge-01")
        self.assertFalse(self.pad.exists())

    def test_timed_pulse_can_set_right_stick(self):
        replay.play(self.pad, 1, b"", ((450, 200, 16384, 23, 42, 75, 201),), lambda: None)
        self.assertEqual(self.writes[0], (10_450_000_000, self.pad, b"2 16384 200 23 42 75 201\n"))
        self.assertEqual(self.writes[1], (10_650_000_000, self.pad, b"3 0 1 128 128 128 128\n"))

    def test_pad_file_changed_during_manual_setup_refused(self):
        with patch("builtins.input", side_effect=lambda _: self.pad.write_text("another writer")):
            with self.assertRaisesRegex(ValueError, "command file changed"):
                self.run_route("dashing-dillo-wedge-01")
        self.assertEqual(self.pad.read_text(), "another writer")


if __name__ == "__main__":
    unittest.main()
