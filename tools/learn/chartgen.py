"""Turn detected musical events into a playable five-lane chart.

Pure numpy, no audio libraries, so the charting rules are easy to test and tweak.
learn.py does the listening (librosa) and hands us onsets, strengths, pitches, and beats.

The core ideas, roughly how human charters work:
  * Notes come from onsets, snapped to a beat grid (quarters / 8ths / 16ths).
  * Lanes follow the melody's *contour*, not absolute pitch: up the neck when the line rises,
    down when it falls, same fret for repeated notes.
  * Easier difficulties keep only strong notes on strong subdivisions, spaced further apart,
    on fewer lanes.
"""

from __future__ import annotations

from dataclasses import dataclass

import numpy as np

N_LANES = 5

# Grid levels: 0 = beat (quarter), 1 = 8th, 2 = 16th, 3 = off-grid.
OFF_GRID = 3


@dataclass(frozen=True)
class DifficultySpec:
    name: str
    max_level: int  # finest grid level allowed (0 = quarters only)
    min_strength_pct: float  # drop notes weaker than this percentile of all onsets
    min_gap: float  # seconds between notes
    lanes: int  # how many lanes to use, starting from green


DIFFICULTIES = (
    DifficultySpec("easy", max_level=0, min_strength_pct=45, min_gap=0.45, lanes=3),
    DifficultySpec("medium", max_level=1, min_strength_pct=25, min_gap=0.24, lanes=4),
    DifficultySpec("hard", max_level=2, min_strength_pct=10, min_gap=0.14, lanes=5),
    DifficultySpec("expert", max_level=OFF_GRID, min_strength_pct=0, min_gap=0.085, lanes=5),
)


@dataclass
class Events:
    """Note candidates after quantization. All arrays share one index."""

    t: np.ndarray  # seconds
    level: np.ndarray  # grid level, see OFF_GRID
    strength: np.ndarray  # onset strength, arbitrary units
    pitch: np.ndarray  # pitch height in semitones (MIDI-ish), may be NaN

    def __len__(self) -> int:
        return len(self.t)

    def take(self, mask_or_idx) -> "Events":
        return Events(self.t[mask_or_idx], self.level[mask_or_idx], self.strength[mask_or_idx], self.pitch[mask_or_idx])


def median_beat(beats: np.ndarray, fallback: float = 0.5) -> float:
    if len(beats) < 2:
        return fallback
    d = np.diff(beats)
    d = d[(d > 0.2) & (d < 1.5)]
    return float(np.median(d)) if len(d) else fallback


def build_grid(beats: np.ndarray, duration: float, subdivisions: int = 4) -> tuple[np.ndarray, np.ndarray]:
    """Grid times and their levels, extended past the first/last beat at the median tempo."""
    beats = np.asarray(beats, dtype=float)
    step = median_beat(beats)
    if len(beats) == 0:
        beats = np.arange(0.0, duration + step, step)
    else:
        before = np.arange(beats[0] - step, -step, -step)[::-1]
        after = np.arange(beats[-1] + step, duration + step, step)
        beats = np.concatenate([before, beats, after])

    times: list[float] = []
    levels: list[int] = []
    for a, b in zip(beats[:-1], beats[1:]):
        for k in range(subdivisions):
            times.append(a + (b - a) * k / subdivisions)
            levels.append(0 if k == 0 else (1 if k * 2 == subdivisions else 2))
    if len(beats):
        times.append(beats[-1])
        levels.append(0)

    return np.asarray(times), np.asarray(levels, dtype=int)


def quantize(
    onsets: np.ndarray,
    strengths: np.ndarray,
    pitches: np.ndarray,
    grid: np.ndarray,
    grid_levels: np.ndarray,
    tolerance: float = 0.05,
) -> Events:
    """Snap onsets to the nearest grid point within tolerance; merge onsets that collide."""
    onsets = np.asarray(onsets, dtype=float)
    if len(onsets) == 0 or len(grid) == 0:
        empty = np.zeros(0)
        return Events(empty, empty.astype(int), empty, empty)

    idx = np.clip(np.searchsorted(grid, onsets), 1, len(grid) - 1)
    left, right = grid[idx - 1], grid[idx]
    nearest = np.where(np.abs(onsets - left) <= np.abs(right - onsets), idx - 1, idx)
    dist = np.abs(grid[nearest] - onsets)
    on_grid = dist <= tolerance

    t = np.where(on_grid, grid[nearest], onsets)
    level = np.where(on_grid, grid_levels[nearest], OFF_GRID)

    # Merge events that snapped to (nearly) the same time, keeping the strongest.
    order = np.argsort(t, kind="stable")
    t, level = t[order], level[order]
    strengths, pitches = np.asarray(strengths, float)[order], np.asarray(pitches, float)[order]
    keep: list[int] = []
    for i in range(len(t)):
        if keep and t[i] - t[keep[-1]] < 0.03:
            if strengths[i] > strengths[keep[-1]]:
                keep[-1] = i
        else:
            keep.append(i)
    k = np.asarray(keep, dtype=int)
    return Events(t[k], level[k], strengths[k], pitches[k])


def fill_pitch(pitch: np.ndarray) -> np.ndarray:
    """Replace NaNs (no clear pitch) with the previous pitch, or the median at the start."""
    p = np.asarray(pitch, dtype=float).copy()
    if len(p) == 0:
        return p
    valid = ~np.isnan(p)
    if not valid.any():
        return np.full_like(p, 60.0)
    last = float(np.median(p[valid]))
    for i in range(len(p)):
        if np.isnan(p[i]):
            p[i] = last
        else:
            last = p[i]
    return p


def assign_lanes(pitch: np.ndarray, n_lanes: int = N_LANES, window: int = 8) -> np.ndarray:
    """Map a pitch sequence to lanes by contour, gently pulled toward a local-range target."""
    p = fill_pitch(pitch)
    n = len(p)
    lanes = np.zeros(n, dtype=int)
    if n == 0:
        return lanes

    mid = (n_lanes - 1) / 2
    target = np.zeros(n, dtype=int)
    for i in range(n):
        local = p[max(0, i - window) : min(n, i + window + 1)]
        med = np.median(local)
        spread = max(np.percentile(local, 90) - np.percentile(local, 10), 3.0)
        z = (p[i] - med) / spread
        target[i] = int(np.clip(round(mid + z * (n_lanes - 1)), 0, n_lanes - 1))

    lanes[0] = target[0]
    for i in range(1, n):
        d = p[i] - p[i - 1]
        prev = lanes[i - 1]
        if abs(d) < 0.5:
            lane = prev
        else:
            step = 1 if abs(d) <= 3 else (2 if abs(d) <= 7 else 3)
            lane = prev + int(np.sign(d)) * step
            # Drift back toward the local target so we don't pin to an edge.
            if abs(lane - target[i]) > 2:
                lane += int(np.sign(target[i] - lane))
            lane = int(np.clip(lane, 0, n_lanes - 1))
            # If clipping erased the movement, bounce: the direction matters more than the fret.
            if lane == prev:
                lane = int(np.clip(prev - int(np.sign(d)), 0, n_lanes - 1))
        lanes[i] = lane
    return lanes


def compress_lanes(lanes: np.ndarray, n_lanes: int) -> np.ndarray:
    if n_lanes >= N_LANES:
        return lanes.copy()
    return np.rint(lanes * (n_lanes - 1) / (N_LANES - 1)).astype(int)


def select(events: Events, spec: DifficultySpec) -> np.ndarray:
    """Indices of events kept for a difficulty. Greedy: strongest-first within each gap."""
    if len(events) == 0:
        return np.zeros(0, dtype=int)
    threshold = np.percentile(events.strength, spec.min_strength_pct) if spec.min_strength_pct > 0 else -np.inf
    candidates = np.where((events.level <= spec.max_level) & (events.strength >= threshold))[0]

    # Prefer coarser grid levels, then stronger onsets, when resolving spacing conflicts.
    priority = sorted(candidates, key=lambda i: (events.level[i], -events.strength[i]))
    chosen: list[int] = []
    taken_times: list[float] = []
    for i in priority:
        ti = events.t[i]
        if all(abs(ti - tj) >= spec.min_gap for tj in taken_times):
            chosen.append(i)
            taken_times.append(ti)
    return np.asarray(sorted(chosen), dtype=int)


def sustain_lengths(t: np.ndarray, beat_len: float, end: float) -> np.ndarray:
    """Give long gaps a sustain, so held chords and ringing notes feel held."""
    if len(t) == 0:
        return np.zeros(0)
    nxt = np.append(t[1:], end)
    gap = nxt - t
    threshold = max(0.8, 1.6 * beat_len)
    return np.where(gap > threshold, np.round(np.minimum(gap * 0.6, gap - 0.3), 3), 0.0)


def build_chart_notes(events: Events, beats: np.ndarray, duration: float) -> dict[str, list[dict]]:
    """Full pipeline from quantized events to per-difficulty note lists (recording time)."""
    beat_len = median_beat(beats)
    base_lanes = assign_lanes(events.pitch)
    out: dict[str, list[dict]] = {}
    for spec in DIFFICULTIES:
        idx = select(events, spec)
        t = events.t[idx]
        # Recompute lanes on the reduced sequence so the contour still reads at this density.
        lanes = assign_lanes(events.pitch[idx]) if len(idx) > 2 else base_lanes[idx]
        lanes = compress_lanes(lanes, spec.lanes)
        lens = sustain_lengths(t, beat_len, duration)
        out[spec.name] = [
            {"t": round(float(ti), 3), "lane": int(li), "len": float(si)} for ti, li, si in zip(t, lanes, lens)
        ]
    return out


def compress_envelope(env: np.ndarray) -> list[int]:
    """Scale an onset envelope to 0..255 ints to keep chart files small."""
    env = np.asarray(env, dtype=float)
    if len(env) == 0:
        return []
    peak = np.percentile(env, 99.5) or 1.0
    return np.clip(np.rint(env / peak * 255), 0, 255).astype(int).tolist()
