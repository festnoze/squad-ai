"""Turns a picture into a repeatable 1024 x 1024 ground tile (docs/CONTRACT.md 15.9, Assets/Resources/Backgrounds).

Usage:
    python make_tile.py <source.png> <tile.png> [--crop W H [X Y]] [--blend PIXELS | --blend PX,PY]
                        [--find-band MIN MAX] [--heal-centre REACH] [--check-only]

Three kinds of sources:
  - a picture that already repeats (a mirrored pattern such as the circuits): it is only resized (--blend 0, the default);
  - a concept picture that does not repeat (sand, frost, moss): --blend N cuts N pixels off the right and the bottom and
    cross fades them over the left and the top, so the opposite edges become neighbours in the source. The fade keeps the
    local contrast (the detail of both sides is added with weights of unit energy), so the band does not look blurred.
    --blend PX,PY gives each axis its own band (PX for the left/right seam, PY for the top/bottom one);
  - a STRUCTURED pattern (tiles, tread plate, rows of setts) that does not repeat: a plain cross fade overlays two copies
    of the pattern out of phase (ghosting). --find-band MIN MAX searches, for each axis, the band in [MIN, MAX] whose
    cut strip best matches the strip it is faded over (correlation of the detail, printed), and uses it: the fade then
    mixes the pattern with itself one or more modules further, in phase, and only evens out the light. For a strictly
    periodic pattern this is the same as a band of (side - n * module).
A picture made repeatable by its painter with a half-picture roll (the "raccord" landscapes) can keep a faint step of
tone along its middle column and row, where the former edges met: --heal-centre REACH removes that step as a smooth
ramp of REACH pixels on each side, without touching the detail. The middle line score is printed (under about 4: none).
--crop W H [X Y] keeps a W x H rectangle at X, Y (default 0, 0) of the source first, for example a whole number of
modules of a periodic pattern (then no blend is needed).

The cut picture should be square; with per-axis bands it can be off by up to 3 % and is then stretched to the square by
the final resize (an error beyond that).

The script prints a seam score before and after: how the step across the wrapped edge compares with the steps between
neighbouring rows and columns inside the picture (in standard deviations; under about 3 the seam is not a line). A low
score does not prove a structured pattern lines up (a grout line can be cut in the middle of a module): look at a 2 x 2
tiling of the result.
"""
import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

TILE_SIZE = 1024
# Radius of the blur that separates the tint of a picture (faded linearly) from its detail (faded at constant energy).
TINT_RADIUS = 14
# Largest relative difference between the sides of the cut picture that the final resize may stretch away.
MAX_STRETCH = 0.03
# Length, along a healed line, over which its step of tone is averaged (so the detail does not count as a step).
HEAL_SMOOTH = 16


def tint_of(a: np.ndarray) -> np.ndarray:
    """The low frequencies of a float RGB picture."""
    image = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
    return np.asarray(image.filter(ImageFilter.GaussianBlur(TINT_RADIUS)), dtype=np.float32)


def fade_columns(a: np.ndarray, band: int) -> np.ndarray:
    """Removes the last band columns and cross fades them over the first ones: the result repeats horizontally."""
    if band <= 0:
        return a
    width = a.shape[1] - band
    tint = tint_of(a)
    detail = a - tint
    t = (np.arange(band, dtype=np.float32) + 0.5) / band
    t = t * t * (3.0 - 2.0 * t)                       # weight of the picture itself, 0 at the edge
    t = t[None, :, None]
    energy = np.sqrt(t * t + (1.0 - t) * (1.0 - t))
    out = a[:, :width].copy()
    out[:, :band] = (
        tint[:, :band] * t + tint[:, width:] * (1.0 - t)
        + (detail[:, :band] * t + detail[:, width:] * (1.0 - t)) / energy
    )
    return out


def make_repeatable(a: np.ndarray, band_x: int, band_y: int) -> np.ndarray:
    a = fade_columns(a, band_x)
    return fade_columns(a.transpose(1, 0, 2), band_y).transpose(1, 0, 2)


def heal_column_step(a: np.ndarray, at: int, reach: int) -> np.ndarray:
    """Removes the step of tone between column at - 1 and column at, spread as a ramp over reach pixels on each side.

    Only the tone moves (the step is averaged along the line first), so the detail on both sides is kept as painted.
    """
    width = a.shape[1]
    c = width // 2
    b = np.roll(a, c - at, axis=1)                    # the step now sits between columns c - 1 and c
    # One pixel away on each side (a resized step takes two pixels), less the slope the picture has there anyway.
    step = (b[:, c + 1] - b[:, c - 2]) - 0.5 * ((b[:, c - 2] - b[:, c - 5]) + (b[:, c + 4] - b[:, c + 1]))
    radius = 3 * HEAL_SMOOTH
    kernel = np.exp(-0.5 * (np.arange(-radius, radius + 1) / HEAL_SMOOTH) ** 2).astype(np.float32)
    kernel /= kernel.sum()
    padded = np.pad(step, ((radius, radius), (0, 0)), mode="wrap")
    step = np.stack([np.convolve(padded[:, k], kernel, mode="valid") for k in range(3)], axis=1)
    t = (np.arange(reach, dtype=np.float32) + 0.5) / reach
    fall = 1.0 - t * t * (3.0 - 2.0 * t)              # 1 next to the line, 0 at reach
    b[:, c : c + reach] -= 0.5 * step[:, None, :] * fall[None, :, None]
    b[:, c - reach : c] += 0.5 * step[:, None, :] * fall[::-1][None, :, None]
    return np.roll(b, at - c, axis=1)


def heal_centre(a: np.ndarray, reach: int) -> np.ndarray:
    """Heals the middle column and the middle row: where a half-picture roll put the former edges of a picture."""
    a = heal_column_step(a, a.shape[1] // 2, reach)
    return heal_column_step(a.transpose(1, 0, 2), a.shape[0] // 2, reach).transpose(1, 0, 2)


def line_scores(a: np.ndarray) -> tuple[float, float]:
    """How much the middle column and the middle row stand out as lines (robust standard deviations; under 4: none)."""
    scores = []
    for axis in (1, 0):
        b = a if axis == 1 else a.transpose(1, 0, 2)
        step = np.abs(np.diff(b, axis=1)).mean(axis=(0, 2))
        median = np.median(step)
        spread = np.median(np.abs(step - median)) * 1.4826 + 1e-6
        c = b.shape[1] // 2
        scores.append(float((step[c - 2 : c + 1].max() - median) / spread))
    return scores[0], scores[1]


def find_band(a: np.ndarray, low: int, high: int) -> tuple[int, float]:
    """The band in [low, high] whose last columns best match the first ones (correlation of the detail)."""
    detail = (a - tint_of(a)).mean(axis=2)
    width = detail.shape[1]
    best, best_r = low, -2.0
    for band in range(low, high + 1):
        x = detail[:, :band].ravel()
        y = detail[:, width - band :].ravel()
        x = x - x.mean()
        y = y - y.mean()
        r = float((x * y).sum() / max(np.sqrt((x * x).sum() * (y * y).sum()), 1e-6))
        if r > best_r:
            best, best_r = band, r
    return best, best_r


def seam_scores(a: np.ndarray) -> tuple[float, float]:
    """Score of the wrapped vertical and horizontal seams, in standard deviations above the inner steps."""
    scores = []
    for axis in (1, 0):
        b = a if axis == 1 else a.transpose(1, 0, 2)
        step = np.roll(b, -1, axis=1) - b              # step[:, x] = column x + 1 minus column x, wrapped
        # A seam is a step that keeps its sign along the edge: average it over runs of 32 pixels before the magnitude.
        runs = step[: step.shape[0] // 32 * 32].reshape(-1, 32, step.shape[1], 3).mean(axis=1)
        per_column = np.abs(runs).mean(axis=(0, 2))
        inner = per_column[:-1]
        scores.append(float((per_column[-1] - inner.mean()) / max(inner.std(), 1e-6)))
    return scores[0], scores[1]


def parse_blend(text: str) -> tuple[int, int]:
    parts = [int(p) for p in text.split(",")]
    if len(parts) == 1:
        return parts[0], parts[0]
    if len(parts) == 2:
        return parts[0], parts[1]
    raise argparse.ArgumentTypeError("--blend takes N or PX,PY")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("source", type=Path)
    parser.add_argument("tile", type=Path)
    parser.add_argument("--blend", type=parse_blend, default=(0, 0),
                        help="width of the cross fade in source pixels, N or PX,PY (0: resize only)")
    parser.add_argument("--find-band", type=int, nargs=2, metavar=("MIN", "MAX"),
                        help="search each axis' band in [MIN, MAX] that fades the pattern in phase (overrides --blend)")
    parser.add_argument("--crop", type=int, nargs="+", metavar="N", help="W H [X Y]: keep that rectangle of the source first")
    parser.add_argument("--heal-centre", type=int, default=0, metavar="REACH",
                        help="remove the step of tone along the middle column and row, as a ramp of REACH source pixels")
    parser.add_argument("--check-only", action="store_true", help="print the seam scores of the source and write nothing")
    args = parser.parse_args()

    source = Image.open(args.source).convert("RGB")
    a = np.asarray(source, dtype=np.float32)
    lr, tb = seam_scores(a)
    cx, cy = line_scores(a)
    print(f"{args.source.name}: {source.size[0]} x {source.size[1]}, seam score left/right {lr:.1f}, top/bottom {tb:.1f}, "
          f"middle line column {cx:.1f}, row {cy:.1f}")
    if args.check_only:
        return 0
    if args.crop:
        if len(args.crop) not in (2, 4):
            raise ValueError("--crop takes W H [X Y]")
        w, h = args.crop[0], args.crop[1]
        x, y = (args.crop[2], args.crop[3]) if len(args.crop) == 4 else (0, 0)
        if x < 0 or y < 0 or x + w > a.shape[1] or y + h > a.shape[0]:
            raise ValueError("the crop leaves the picture")
        a = a[y : y + h, x : x + w].copy()
        print(f"  cropped to {w} x {h} at {x}, {y}")
    if args.heal_centre > 0:
        if args.heal_centre * 2 + 12 > min(a.shape[0], a.shape[1]):
            raise ValueError("the healing reach is too wide for this picture")
        a = heal_centre(a, args.heal_centre)
        cx, cy = line_scores(a)
        print(f"  middle lines healed over {args.heal_centre} pixels: column {cx:.1f}, row {cy:.1f}")
    band_x, band_y = args.blend
    if args.find_band:
        low, high = args.find_band
        band_x, rx = find_band(a, low, high)
        band_y, ry = find_band(a.transpose(1, 0, 2), low, high)
        print(f"  bands found: left/right {band_x} (correlation {rx:.2f}), top/bottom {band_y} (correlation {ry:.2f})")
    if band_x * 3 > a.shape[1] or band_y * 3 > a.shape[0]:
        raise ValueError("the blend band is too wide for this picture")
    a = make_repeatable(a, band_x, band_y)
    h, w = a.shape[0], a.shape[1]
    if abs(w - h) > MAX_STRETCH * max(w, h):
        raise ValueError(f"the picture is not square once cut ({w} x {h})")
    tile = Image.fromarray(np.clip(a + 0.5, 0, 255).astype(np.uint8)).resize((TILE_SIZE, TILE_SIZE), Image.Resampling.LANCZOS)
    made = np.asarray(tile, dtype=np.float32)
    lr, tb = seam_scores(made)
    cx, cy = line_scores(made)
    args.tile.parent.mkdir(parents=True, exist_ok=True)
    tile.save(args.tile, optimize=True)
    stretch = f" (cut {w} x {h}, stretched)" if w != h else ""
    print(f"{args.tile.name}: {TILE_SIZE} x {TILE_SIZE}{stretch}, seam score left/right {lr:.1f}, top/bottom {tb:.1f}, "
          f"middle line column {cx:.1f}, row {cy:.1f}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
