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
        self.log_events = []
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
        while self.log_events and self.log_events[0][0] <= self.now:
            _, action = self.log_events.pop(0)
            action()

    def at(self, milliseconds, action):
        self.log_events.append((self.now + milliseconds * 1_000_000, action))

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
        for route in ("dashing-dillo-wedge-01", "mighty-chewy-roof-01"):
            tail = replay.REGIONAL_TAIL_MS[route]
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

    def test_tower_waits_for_fresh_exact_suspension_and_uses_zero_tail(self):
        def arm(_):
            self.assertFalse(self.pad.exists())
            self.assertFalse(self.live.exists())
            self.append_log(replay.TOWER_CAVE + b"state changed 6->7")
            self.append_log(replay.TOWER_SUSPENSION + b" extra")
            self.at(500, lambda: self.append_log(replay.TOWER_SUSPENSION))

        with patch("builtins.input", side_effect=arm) as prompt:
            self.run_route(replay.TOWER_ROUTE)
        prompt.assert_called_once()
        self.assertEqual(len(replay.ROUTES[replay.TOWER_ROUTE]), 13)
        self.assert_pulses(replay.TOWER_ROUTE, 0,
                           delay_s=(500 + replay.TOWER_HANDOFF_MS) / 1000)

    def test_tower_requires_manual_log_and_measure(self):
        for missing in ("--manual", "--log", "--measure"):
            options = {"--manual": ["--manual"], "--log": ["--log", str(self.log)],
                       "--measure": ["--measure"]}
            del options[missing]
            argv = ["replay", replay.TOWER_ROUTE, str(self.run_dir)]
            for values in options.values():
                argv.extend(values)
            with patch("sys.argv", argv), contextlib.redirect_stderr(io.StringIO()):
                with self.assertRaisesRegex(SystemExit, "2"):
                    replay.main()

    def test_tower_refuses_suspension_that_started_before_arming(self):
        for complete in (True, False):
            with self.subTest(complete=complete):
                def arm(_):
                    with self.log.open("ab") as stream:
                        stream.write(replay.TOWER_SUSPENSION + (b"\n" if complete else b""))
                    if not complete:
                        self.at(50, lambda: self.append_log(b""))

                with patch("builtins.input", side_effect=arm):
                    with self.assertRaisesRegex(RuntimeError, "already in the log"):
                        self.run_route(replay.TOWER_ROUTE)
                self.log.unlink()
                self.assertEqual(self.writes, [])

    def test_tower_requires_exact_newline_terminated_marker(self):
        def arm(_):
            self.at(50, lambda: self.append_log(b"prefix " + replay.TOWER_SUSPENSION))
            self.at(100, lambda: self.append_log(replay.TOWER_SUSPENSION + b" suffix"))
            self.at(150, lambda: self.append_log(replay.TOWER_CAVE + b"state changed 6->7"))

        with patch("builtins.input", side_effect=arm):
            with self.assertRaisesRegex(RuntimeError, "timed out"):
                self.run_route(replay.TOWER_ROUTE)
        self.assertEqual(self.writes, [])

    def test_tower_refuses_restart_and_checkpoint_restore_during_handoff(self):
        for line, error in (
            (replay.LEVEL_START + b"rocket_hourglass", "restarted"),
            (replay.TOWER_CAVE + b"restore to 7 (current: 6)", "restored"),
            (replay.TOWER_CAVE + b"state changed 6->7", "changed again"),
        ):
            with self.subTest(line=line):
                def arm(_):
                    self.at(50, lambda: self.append_log(replay.TOWER_SUSPENSION))
                    self.at(100, lambda: self.append_log(line))

                with patch("builtins.input", side_effect=arm):
                    with self.assertRaisesRegex(RuntimeError, error):
                        self.run_route(replay.TOWER_ROUTE)
                self.log.unlink()
                self.assertEqual(self.writes, [])

    def test_tower_refuses_replaced_or_truncated_log_while_waiting(self):
        for action in (lambda: self.log.write_bytes(b""),
                       lambda: (self.log.rename(self.run_dir / "moved.log"), self.log.touch())):
            with self.subTest(action=action):
                def arm(_):
                    self.at(50, action)

                with patch("builtins.input", side_effect=arm):
                    with self.assertRaisesRegex(RuntimeError, "replaced or truncated"):
                        self.run_route(replay.TOWER_ROUTE)
                self.log.unlink()
                self.assertEqual(self.writes, [])

    def test_tower_releases_the_pad_on_checkpoint_restore_during_inputs(self):
        def arm(_):
            self.at(50, lambda: self.append_log(replay.TOWER_SUSPENSION))
            self.at(replay.TOWER_HANDOFF_MS + 600, lambda: self.append_log(
                replay.TOWER_CAVE + b"restore to 7 (current: 6)"
            ))

        with patch("builtins.input", side_effect=arm):
            with self.assertRaisesRegex(RuntimeError, "restored"):
                self.run_route(replay.TOWER_ROUTE)
        start, first_pulse, release = self.writes
        self.assertEqual(start[1], self.live)
        self.assertEqual(first_pulse[1], self.pad)
        self.assertEqual(release[2].split()[1:], replay.command(1).split()[1:])
        self.assertNotIn("Traversal window", self.output.getvalue())

    def test_checkpoint_publishes_one_timeline_between_acknowledgements(self):
        def arm(_):
            self.at(50, lambda: self.append_log(replay.TOWER_SUSPENSION))

        with patch("builtins.input", side_effect=arm) as prompt:
            self.run_route(replay.TOWER_CHECKPOINT_ROUTE)
        prompt.assert_called_once()
        self.assertIn("final checkpoint marker is lit blue", self.output.getvalue())
        start, timeline, release, end = self.writes
        self.assertEqual((start[1], timeline[1], release[1], end[1]),
                         (self.live, self.pad, self.pad, self.live))
        self.assertEqual(timeline[0], start[0])
        header, *rows = timeline[2].splitlines()
        self.assertEqual(header.split(), [b"APS5_PAD_TIMELINE", b"1", b"10000000000", b"20"])
        self.assertEqual(rows[0], b"400 640 0 78 158 128 128")
        self.assertEqual(rows[-1], b"17250 250 0 128 128 128 128")
        self.assertEqual(release[0] - timeline[0],
                         (17500 + replay.PAD_POLL_MARGIN_MS) * 1_000_000)
        self.assertEqual(release[2], replay.command(10_000_000_001))
        self.assertIn(f"Traversal window {start[0]}:{end[0]}", self.output.getvalue())

    def test_checkpoint_releases_if_the_cave_state_restores(self):
        def arm(_):
            self.at(50, lambda: self.append_log(replay.TOWER_SUSPENSION))
            self.at(replay.TOWER_HANDOFF_MS + 600, lambda: self.append_log(
                replay.TOWER_CAVE + b"restore to 7 (current: 6)"
            ))

        with patch("builtins.input", side_effect=arm) as prompt:
            with self.assertRaisesRegex(RuntimeError, "restored"):
                self.run_route(replay.TOWER_CHECKPOINT_ROUTE)
        prompt.assert_called_once()
        start, timeline, release = self.writes
        self.assertEqual((start[1], timeline[1], release[1]), (self.live, self.pad, self.pad))
        self.assertEqual(release[2], replay.command(10_000_000_001))
        self.assertNotIn("Traversal window", self.output.getvalue())

    def test_checkpoint_refuses_to_overwrite_another_pad_writer(self):
        def arm(_):
            self.at(50, lambda: self.append_log(replay.TOWER_SUSPENSION))
            self.at(replay.TOWER_HANDOFF_MS + 600, lambda: self.pad.write_text("another writer"))

        with patch("builtins.input", side_effect=arm):
            with self.assertRaisesRegex(ValueError, "command file changed"):
                self.run_route(replay.TOWER_CHECKPOINT_ROUTE)
        self.assertEqual(self.pad.read_text(), "another writer")
        self.assertNotIn("Traversal window", self.output.getvalue())

    def test_checkpoint_documents_patched_pad_in_cli_help(self):
        with patch("sys.argv", ["replay", "--help"]):
            with self.assertRaisesRegex(SystemExit, "0"):
                replay.main()
        self.assertIn("AnyPS5 patch 0043", self.output.getvalue())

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
