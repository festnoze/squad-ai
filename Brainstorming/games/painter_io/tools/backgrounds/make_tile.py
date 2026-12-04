"""Turns a picture into a repeatable 1024 x 1024 ground tile (docs/CONTRACT.md 15.9, Assets/Resources/Backgrounds).

Usage:
    python make_tile.py <source.png> <tile.png> [--blend PIXELS] [--check-only]

Two kinds of sources:
  - a picture that already repeats (a mirrored pattern such as the circuits): it is only resized (--blend 0, the default);
  - a concept picture that does not repeat (sand, frost): --blend N cuts N pixels off the right and the bottom and cross
    fades them over the left and the top, so the opposite edges become neighbours in the source. The fade keeps the local
    contrast (the detail of both sides is added with weights of unit energy), so the band does not look blurred.

The script prints a seam score before and after: how the step across the wrapped edge compares with the steps between
neighbouring rows and columns inside the picture (in standard deviations; under about 3 the seam is not a line).
"""
import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

TILE_SIZE = 1024
# Radius of the blur that separates the tint of a picture (faded linearly) from its detail (faded at constant energy).
TINT_RADIUS = 14


def tint_of(a: np.ndarray) -> np.ndarray:
    """The low frequencies of a float RGB picture."""
    image = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
    return np.asarray(image.filter(ImageFilter.GaussianBlur(TINT_RADIUS)), dtype=np.float32)


def fade_columns(a: np.ndarray, band: int) -> np.ndarray:
    """Removes the last band columns and cross fades them over the first ones: the result repeats horizontally."""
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


def make_repeatable(a: np.ndarray, band: int) -> np.ndarray:
    a = fade_columns(a, band)
    return fade_columns(a.transpose(1, 0, 2), band).transpose(1, 0, 2)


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


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("source", type=Path)
    parser.add_argument("tile", type=Path)
    parser.add_argument("--blend", type=int, default=0, help="width of the cross fade in source pixels (0: resize only)")
    parser.add_argument("--check-only", action="store_true", help="print the seam scores of the source and write nothing")
    args = parser.parse_args()

    source = Image.open(args.source).convert("RGB")
    a = np.asarray(source, dtype=np.float32)
    lr, tb = seam_scores(a)
    print(f"{args.source.name}: {source.size[0]} x {source.size[1]}, seam score left/right {lr:.1f}, top/bottom {tb:.1f}")
    if args.check_only:
        return 0
    if args.blend > 0:
        if args.blend * 3 > min(a.shape[0], a.shape[1]):
            raise ValueError("the blend band is too wide for this picture")
        a = make_repeatable(a, args.blend)
    if a.shape[0] != a.shape[1]:
        raise ValueError(f"the picture is not square once cut ({a.shape[1]} x {a.shape[0]})")
    tile = Image.fromarray(np.clip(a + 0.5, 0, 255).astype(np.uint8)).resize((TILE_SIZE, TILE_SIZE), Image.Resampling.LANCZOS)
    lr, tb = seam_scores(np.asarray(tile, dtype=np.float32))
    args.tile.parent.mkdir(parents=True, exist_ok=True)
    tile.save(args.tile, optimize=True)
    print(f"{args.tile.name}: {TILE_SIZE} x {TILE_SIZE}, seam score left/right {lr:.1f}, top/bottom {tb:.1f}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
