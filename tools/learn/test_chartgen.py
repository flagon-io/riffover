"""Tests for the charting rules. Run: python -m unittest discover -s tools/learn"""

import importlib.util
import json
import sys
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import chartgen  # noqa: E402
import learn  # noqa: E402


def synthetic_song(bpm=120.0, seconds=60.0, seed=0):
    """8th-note onsets with jitter, a melody that climbs and falls, accents on beats."""
    rng = np.random.default_rng(seed)
    beat = 60.0 / bpm
    beats = np.arange(0.5, seconds, beat)
    eighths = np.arange(0.5, seconds, beat / 2)
    onsets = eighths + rng.normal(0, 0.012, len(eighths))
    strengths = np.where(np.isclose((eighths - 0.5) % beat, 0, atol=1e-6), 1.0, 0.5) + rng.uniform(0, 0.2, len(eighths))
    # Melody: up a scale for 8 notes, down for 8, repeat.
    scale = np.array([0, 2, 4, 5, 7, 9, 11, 12, 12, 11, 9, 7, 5, 4, 2, 0], dtype=float)
    pitches = 55 + np.resize(scale, len(eighths))
    return beats, onsets, strengths, pitches


class GridTests(unittest.TestCase):
    def test_grid_levels_and_extension(self):
        beats = np.array([1.0, 1.5, 2.0, 2.5])
        grid, levels = chartgen.build_grid(beats, duration=4.0)
        self.assertAlmostEqual(grid[0], 0.0, places=6)  # extended back to 0
        self.assertGreaterEqual(grid[-1], 4.0 - 1e-9)  # extended to the end
        idx = int(np.argmin(np.abs(grid - 1.25)))
        self.assertEqual(levels[idx], 1)  # 8th
        idx = int(np.argmin(np.abs(grid - 1.125)))
        self.assertEqual(levels[idx], 2)  # 16th
        idx = int(np.argmin(np.abs(grid - 1.5)))
        self.assertEqual(levels[idx], 0)  # beat

    def test_quantize_snaps_and_merges(self):
        grid, levels = chartgen.build_grid(np.array([0.0, 0.5, 1.0]), duration=1.0)
        ev = chartgen.quantize(
            onsets=np.array([0.012, 0.02, 0.26, 0.4]),
            strengths=np.array([0.5, 0.9, 1.0, 1.0]),
            pitches=np.array([60, 61, 62, 63.0]),
            grid=grid,
            grid_levels=levels,
            tolerance=0.03,
        )
        # 0.012 and 0.02 both snap to 0.0 and merge, keeping the stronger (pitch 61).
        self.assertAlmostEqual(ev.t[0], 0.0)
        self.assertEqual(ev.pitch[0], 61)
        self.assertAlmostEqual(ev.t[1], 0.25)
        # 0.4 is 0.025 from 0.375: within tolerance, a 16th.
        self.assertAlmostEqual(ev.t[2], 0.375)
        self.assertEqual(ev.level[2], 2)
        self.assertEqual(len(ev), 3)


class LaneTests(unittest.TestCase):
    def test_rising_melody_moves_right(self):
        lanes = chartgen.assign_lanes(np.array([50, 52, 54, 56, 58.0]))
        self.assertTrue(all(b > a for a, b in zip(lanes, lanes[1:])), lanes)

    def test_repeated_pitch_holds_lane(self):
        lanes = chartgen.assign_lanes(np.array([60, 60, 60, 64, 64.0]))
        self.assertEqual(lanes[0], lanes[1])
        self.assertEqual(lanes[1], lanes[2])
        self.assertEqual(lanes[3], lanes[4])
        self.assertGreater(lanes[3], lanes[2])

    def test_lanes_stay_in_range_and_never_pin(self):
        lanes = chartgen.assign_lanes(np.arange(40, 80, 1.0))
        self.assertTrue(((lanes >= 0) & (lanes <= 4)).all())
        # A long climb shouldn't sit on orange forever.
        self.assertLess(np.mean(lanes == 4), 0.6)

    def test_nan_pitches_are_filled(self):
        lanes = chartgen.assign_lanes(np.array([np.nan, 60, np.nan, 62.0]))
        self.assertEqual(len(lanes), 4)

    def test_compress_lanes(self):
        self.assertEqual(chartgen.compress_lanes(np.array([0, 1, 2, 3, 4]), 3).tolist(), [0, 0, 1, 2, 2])


class DifficultyTests(unittest.TestCase):
    def setUp(self):
        beats, onsets, strengths, pitches = synthetic_song()
        grid, levels = chartgen.build_grid(beats, 60.0)
        self.events = chartgen.quantize(onsets, strengths, pitches, grid, levels)
        self.notes = chartgen.build_chart_notes(self.events, beats, 60.0)

    def test_density_increases_with_difficulty(self):
        counts = [len(self.notes[d.name]) for d in chartgen.DIFFICULTIES]
        self.assertEqual(counts, sorted(counts), counts)
        self.assertGreater(counts[0], 20)

    def test_min_gap_respected(self):
        for spec in chartgen.DIFFICULTIES:
            t = np.array([n["t"] for n in self.notes[spec.name]])
            if len(t) > 1:
                self.assertGreaterEqual(np.diff(t).min(), spec.min_gap - 1e-6, spec.name)

    def test_lane_counts_respected(self):
        for spec in chartgen.DIFFICULTIES:
            lanes = {n["lane"] for n in self.notes[spec.name]}
            self.assertTrue(lanes <= set(range(spec.lanes)), (spec.name, lanes))

    def test_easy_is_on_the_beat(self):
        beat = 0.5
        for n in self.notes["easy"]:
            phase = (n["t"] - 0.5) % beat
            self.assertTrue(min(phase, beat - phase) < 1e-6, n)

    def test_sustains_on_long_gaps(self):
        lens = chartgen.sustain_lengths(np.array([0.0, 0.5, 3.0]), beat_len=0.5, end=4.0)
        self.assertEqual(lens[0], 0.0)
        self.assertGreater(lens[1], 1.0)  # 2.5s gap
        self.assertLess(lens[1], 2.5)


class BuildChartTests(unittest.TestCase):
    def test_build_chart_shape_and_offset(self):
        beats, onsets, strengths, pitches = synthetic_song(seconds=30)
        analysis = {
            "duration": 30.0,
            "bpm": 120.0,
            "beats": beats,
            "onsets": onsets,
            "strengths": strengths,
            "pitches": pitches,
            "envelope": np.abs(np.sin(np.arange(2000) / 10.0)),
            "envelope_rate": 86.1328,
        }
        chart = learn.build_chart(analysis, "Song", "Band", song_duration=40.0, start_offset=10.0)
        json.dumps(chart)  # serializable
        self.assertEqual(chart["chartStartSec"], 10.0)
        self.assertEqual(set(chart["difficulties"]), {"easy", "medium", "hard", "expert"})
        first = chart["difficulties"]["expert"][0]
        self.assertGreaterEqual(first["t"], 10.0)
        self.assertTrue(all(n["t"] < 40.0 for n in chart["difficulties"]["expert"]))
        self.assertEqual(set(first), {"t", "lane", "len"})
        self.assertTrue(all(0 <= v <= 255 for v in chart["envelope"]["data"]))


@unittest.skipUnless(importlib.util.find_spec("librosa"), "librosa not installed")
class EndToEndTests(unittest.TestCase):
    def test_synthetic_wav(self):
        import tempfile

        import soundfile as sf

        sr = 22050
        bpm = 110
        beat = 60 / bpm
        t = np.arange(int(sr * 20)) / sr
        y = np.zeros_like(t)
        for i, start in enumerate(np.arange(0.5, 19.5, beat / 2)):
            idx = (t >= start) & (t < start + 0.2)
            freq = 220 * 2 ** (([0, 2, 4, 7, 9, 7, 4, 2][i % 8]) / 12)
            y[idx] += np.sin(2 * np.pi * freq * (t[idx] - start)) * np.exp(-(t[idx] - start) * 12)
        with tempfile.TemporaryDirectory() as d:
            wav = Path(d) / "song.wav"
            out = Path(d) / "chart.json"
            sf.write(wav, y * 0.5, sr)
            code = learn.main(["--in", str(wav), "--out", str(out), "--title", "T", "--artist", "A"])
            self.assertEqual(code, 0)
            chart = json.loads(out.read_text())
            self.assertGreater(len(chart["difficulties"]["expert"]), 10)
            self.assertTrue(80 < chart["bpm"] < 240)


if __name__ == "__main__":
    unittest.main()
