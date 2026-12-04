"""App icons of Painter.io from a finished picture (designer request 2026-12-04): tools/logo/app_icon_source.png, a square
picture whose subject sits in a rounded square on a dark ground. It replaces the procedural mark of icons.py.

    python tools/logo/app_icon.py [--source <png>] [--out <folder>] [--preview <folder>]

Outputs (default Assets/Art/Icon/, the same files and names as icons.py, so the Unity metas and PlayerSettings stay):
- icon_<n>.png for n in 16 ... 1024: the rounded square, transparent outside it (Windows player icon, default icon);
- android_legacy.png (192, the rounded square) and android_round.png (192, a circle cut inside the rounded square);
- android_adaptive_fg.png / android_adaptive_bg.png (432 x 432, the 108 dp adaptive layers): the picture scaled so its
  rounded square spans ADAPTIVE_SPAN_DP dp, a little more than the 72 dp a launcher shows, so the picture's own rim
  never appears under a launcher mask; the background is the picture's ground colour.
The outside of the rounded square is found in the picture itself (the dark ground reached from the four corners, stopped
by the bright rim), so no corner radius is assumed.
"""
import argparse
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
SOURCE = Path(__file__).resolve().parent / 'app_icon_source.png'
OUT_ICON = ROOT / 'Assets' / 'Art' / 'Icon'
SIZES = (16, 32, 48, 64, 128, 256, 512, 1024)
DARK_SUM = 80              # r + g + b under this is the ground outside the rounded square (rim: 110 and more)
ADAPTIVE_SPAN_DP = 74.5    # width of the rounded square in the 108 dp adaptive layer
ROUND_INSET = 0.012        # the round icon's circle stays this share of the width inside the rounded square
LANCZOS = getattr(Image, 'Resampling', Image).LANCZOS


def cut_out(picture):
    """The picture as RGBA, transparent outside its rounded square, and the bounding box of the square."""
    rgb = picture.convert('RGB')
    a = np.asarray(rgb).astype(np.int32)
    # .copy(): an image made by fromarray is read-only, and floodfill then changes nothing without saying so.
    dark = Image.fromarray(((a.sum(axis=2) < DARK_SUM) * 255).astype(np.uint8), 'L').copy()
    w, h = dark.size
    for corner in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)):
        if dark.getpixel(corner) == 255:
            ImageDraw.floodfill(dark, corner, 128)
    outside = np.asarray(dark) == 128
    alpha = Image.fromarray(((~outside) * 255).astype(np.uint8), 'L')
    # Pull the edge in by about a pixel and soften it, so no dark fringe of the ground survives the downscales.
    alpha = alpha.filter(ImageFilter.MinFilter(3)).filter(ImageFilter.GaussianBlur(0.8))
    out = rgb.convert('RGBA')
    out.putalpha(alpha)
    if not outside.any():
        raise ValueError('no dark ground found around the rounded square (DARK_SUM too low for this picture?)')
    ys, xs = np.nonzero(~outside)
    return out, (int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1)


def resized(img, size):
    """Premultiplied Lanczos resize (no dark halo around the transparent corners)."""
    a = np.asarray(img).astype(np.float32) / 255.0
    a[..., :3] *= a[..., 3:4]
    pre = Image.fromarray((a * 255.0 + 0.5).astype(np.uint8), 'RGBA').resize((size, size), LANCZOS)
    b = np.asarray(pre).astype(np.float32) / 255.0
    alpha = np.maximum(b[..., 3:4], 1e-6)
    b[..., :3] = np.clip(b[..., :3] / alpha, 0.0, 1.0)
    return Image.fromarray((b * 255.0 + 0.5).astype(np.uint8), 'RGBA')


def square_crop(img, box, margin):
    """The square around 'box', grown by 'margin' (a share of its width) on every side, on a transparent ground."""
    x0, y0, x1, y1 = box
    side = max(x1 - x0, y1 - y0)
    pad = int(round(side * margin))
    full = side + 2 * pad
    out = Image.new('RGBA', (full, full), (0, 0, 0, 0))
    cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
    out.paste(img, (full // 2 - cx, full // 2 - cy))
    return out


def ground_colour(picture, box):
    """Mean colour of the picture just inside the rim, on the middle of its four sides."""
    a = np.asarray(picture.convert('RGB')).astype(np.float32)
    x0, y0, x1, y1 = box
    side = x1 - x0
    d, half = int(side * 0.035), int(side * 0.05)
    cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
    samples = [a[cy - half:cy + half, x0 + d:x0 + d + 4], a[cy - half:cy + half, x1 - d - 4:x1 - d],
               a[y0 + d:y0 + d + 4, cx - half:cx + half], a[y1 - d - 4:y1 - d, cx - half:cx + half]]
    mean = np.concatenate([s.reshape(-1, 3) for s in samples]).mean(axis=0)
    return tuple(int(round(v)) for v in mean)


def make_icons(source=SOURCE, out_dir=OUT_ICON, preview_dir=None):
    out_dir = Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    picture = Image.open(source)
    cut, box = cut_out(picture)
    side = box[2] - box[0]
    tile = square_crop(cut, box, 0.016)                      # the rounded square with a thin transparent margin
    written = []
    for size in SIZES:
        p = out_dir / ('icon_%d.png' % size)
        resized(tile, size).save(p, optimize=True)
        written.append(p)
    resized(tile, 192).save(out_dir / 'android_legacy.png', optimize=True)

    # Round icon: a circle inside the rounded square.
    plain = square_crop(picture.convert('RGBA'), box, 0.0)
    mask = Image.new('L', plain.size, 0)
    inset = int(round(side * ROUND_INSET))
    ImageDraw.Draw(mask).ellipse((inset, inset, plain.size[0] - 1 - inset, plain.size[1] - 1 - inset), fill=255)
    disc = plain.copy()
    disc.putalpha(mask.filter(ImageFilter.GaussianBlur(0.8)))
    resized(square_crop(disc, (inset, inset, plain.size[0] - inset, plain.size[1] - inset), 0.016), 192).save(
        out_dir / 'android_round.png', optimize=True)

    # Adaptive layers (432 px = 108 dp at xxxhdpi).
    layer = 432
    span = int(round(layer * ADAPTIVE_SPAN_DP / 108.0))
    fg = Image.new('RGBA', (layer, layer), (0, 0, 0, 0))
    small = resized(square_crop(cut, box, 0.0), span)
    fg.alpha_composite(small, ((layer - span) // 2, (layer - span) // 2))
    fg.save(out_dir / 'android_adaptive_fg.png', optimize=True)
    Image.new('RGBA', (layer, layer), ground_colour(picture, box) + (255,)).save(out_dir / 'android_adaptive_bg.png', optimize=True)
    written += [out_dir / n for n in ('android_legacy.png', 'android_round.png', 'android_adaptive_fg.png', 'android_adaptive_bg.png')]
    for p in written:
        print('wrote', p)
    if preview_dir:
        import sys
        sys.path.insert(0, str(Path(__file__).resolve().parent))
        try:
            import icons
            icons.preview_sheet(out_dir, Path(preview_dir))
            print('preview in', preview_dir)
        except Exception as e:                               # the preview needs icons.py and its helpers
            print('no preview:', e)
    return written


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--source', default=str(SOURCE))
    ap.add_argument('--out', default=str(OUT_ICON))
    ap.add_argument('--preview', default=None)
    args = ap.parse_args()
    make_icons(Path(args.source), args.out, args.preview)


if __name__ == '__main__':
    main()
