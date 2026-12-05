#!/usr/bin/env python3
"""Riffover learn pass: WAV of a song (captured while it played once) -> chart JSON.

Invoked by the game after a song plays through once, but runs fine by hand too:

    python tools/learn/learn.py --in song.wav --out chart.json --title "Song" --artist "Band"

Analysis (librosa):
  1. Beat tracking for the grid and count-in tempo.
  2. Onset detection for note candidates.
  3. Harmonic/percussive split, then a constant-Q transform on the harmonic part to estimate
     a pitch height at each onset, which drives the lane contour.
Charting rules live in chartgen.py (pure numpy, unit tested).

All analysis happens in WAV time; --start-offset shifts it to song time (the music app's position).
The game deletes the WAV as soon as this exits, pass or fail.
"""

from __future__ import annotations

import argparse
import json
import sys
import time
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import chartgen  # noqa: E402

SR = 22050
ONSET_HOP = 256
BEAT_HOP = 512
GENERATOR = "riffover-learn/0.1 (librosa onsets + cqt contour)"


def analyze(path: Path) -> dict:
    import librosa  # imported lazily so --help works without it

    y, sr = librosa.load(str(path), sr=SR, mono=True)
    duration = len(y) / sr
    if duration < 5:
        raise ValueError(f"Only heard {duration:.1f}s of audio; nothing to chart.")

    # Beats from the full mix.
    tempo, beat_frames = librosa.beat.beat_track(y=y, sr=sr, hop_length=BEAT_HOP, trim=False)
    beats = librosa.frames_to_time(beat_frames, sr=sr, hop_length=BEAT_HOP)
    bpm = float(np.atleast_1d(tempo)[0]) if np.size(tempo) else 120.0

    # Onsets: the full-mix envelope catches drums *and* guitar attacks, which is what players
    # expect to strum on. Median aggregation is a little less drum-dominated than mean.
    onset_env = librosa.onset.onset_strength(y=y, sr=sr, hop_length=ONSET_HOP, aggregate=np.median)
    onset_frames = librosa.onset.onset_detect(
        onset_envelope=onset_env, sr=sr, hop_length=ONSET_HOP, backtrack=False, units="frames"
    )
    onset_times = librosa.frames_to_time(onset_frames, sr=sr, hop_length=ONSET_HOP)
    strengths = onset_env[onset_frames] if len(onset_frames) else np.zeros(0)

    # Pitch height: weighted log-frequency centroid of the strongest CQT bins of the harmonic
    # component, just after each onset. Not true transcription, but it tracks melodic contour.
    y_harm = librosa.effects.harmonic(y, margin=2.0)
    fmin = librosa.note_to_hz("E2")
    n_bins = 60
    cqt = np.abs(librosa.cqt(y_harm, sr=sr, hop_length=ONSET_HOP, fmin=fmin, n_bins=n_bins, bins_per_octave=12))
    midi_of_bin = librosa.hz_to_midi(fmin) + np.arange(n_bins)
    pitches = np.array([pitch_at(cqt, f, midi_of_bin) for f in onset_frames])

    return {
        "duration": duration,
        "bpm": bpm,
        "beats": beats,
        "onsets": onset_times,
        "strengths": strengths,
        "pitches": pitches,
        "envelope": onset_env,
        "envelope_rate": sr / ONSET_HOP,
    }


def pitch_at(cqt: np.ndarray, frame: int, midi_of_bin: np.ndarray, span: int = 6, top: int = 3) -> float:
    """Pitch height (MIDI semitones) around a frame, or NaN if there's nothing tonal."""
    seg = cqt[:, frame : min(cqt.shape[1], frame + span)]
    if seg.size == 0:
        return float("nan")
    spectrum = seg.mean(axis=1)
    if spectrum.max() <= 1e-6:
        return float("nan")
    idx = np.argsort(spectrum)[-top:]
    weights = spectrum[idx]
    return float(np.sum(midi_of_bin[idx] * weights) / np.sum(weights))


def build_chart(analysis: dict, title: str, artist: str, song_duration: float, start_offset: float) -> dict:
    beats = analysis["beats"]
    duration = analysis["duration"]
    grid, levels = chartgen.build_grid(beats, duration)
    events = chartgen.quantize(analysis["onsets"], analysis["strengths"], analysis["pitches"], grid, levels)
    notes = chartgen.build_chart_notes(events, beats, duration)

    # Shift from recording time to song time.
    for lst in notes.values():
        for n in lst:
            n["t"] = round(n["t"] + start_offset, 3)
        if song_duration > 0:
            lst[:] = [n for n in lst if n["t"] < song_duration]

    return {
        "version": 1,
        "title": title,
        "artist": artist,
        "durationSec": round(song_duration if song_duration > 0 else duration + start_offset, 3),
        "bpm": round(analysis["bpm"], 2),
        "chartStartSec": round(start_offset, 3),
        "beats": [round(float(b) + start_offset, 3) for b in beats],
        "difficulties": notes,
        "envelope": {
            "rate": round(float(analysis["envelope_rate"]), 4),
            "startSec": round(start_offset, 3),
            "data": chartgen.compress_envelope(analysis["envelope"]),
        },
        "generator": GENERATOR,
    }


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--in", dest="inp", required=True, type=Path, help="WAV recording of the song")
    ap.add_argument("--out", required=True, type=Path, help="chart JSON to write")
    ap.add_argument("--title", default="")
    ap.add_argument("--artist", default="")
    ap.add_argument("--duration", type=float, default=0.0, help="song length in seconds (from the music app)")
    ap.add_argument("--start-offset", type=float, default=0.0, help="song position where the recording starts")
    args = ap.parse_args(argv)

    if not args.inp.exists():
        print(f"error: {args.inp} not found", file=sys.stderr)
        return 2

    started = time.time()
    try:
        analysis = analyze(args.inp)
    except ImportError as e:
        print(f"error: missing dependency ({e.name}). Run: pip install -r tools/learn/requirements.txt", file=sys.stderr)
        return 3
    except Exception as e:  # noqa: BLE001 - surface any analysis failure to the game
        print(f"error: analysis failed: {e}", file=sys.stderr)
        return 1

    chart = build_chart(analysis, args.title, args.artist, args.duration, args.start_offset)
    args.out.parent.mkdir(parents=True, exist_ok=True)
    tmp = args.out.with_suffix(".tmp")
    tmp.write_text(json.dumps(chart, separators=(",", ":")), encoding="utf-8")
    tmp.replace(args.out)  # atomic: the game never sees a half-written chart

    counts = {k: len(v) for k, v in chart["difficulties"].items()}
    print(json.dumps({"ok": True, "out": str(args.out), "bpm": chart["bpm"], "notes": counts, "seconds": round(time.time() - started, 1)}))
    return 0


if __name__ == "__main__":
    sys.exit(main())
