"""Preview of the drawn hand cursor variants: mirrors UiCursor.Shade (signed distance layers on a 32 unit grid)."""
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

OUTLINE = 1.5
SHADOW_ALPHA = 0.4
SHADOW_BLUR = 1.3
SHADOW_OFF = (1.1, 1.6)
OUTLINE_COL = np.array([0x15, 0x1D, 0x38]) / 255.0
FILL_TOP = np.array([1.0, 1.0, 1.0])
FILL_BOTTOM = np.array([0xDC, 0xE2, 0xF2]) / 255.0


def capsule(px, py, a, b, r):
    pax, pay = px - a[0], py - a[1]
    bax, bay = b[0] - a[0], b[1] - a[1]
    h = np.clip((pax * bax + pay * bay) / max(1e-6, bax * bax + bay * bay), 0, 1)
    return np.hypot(pax - bax * h, pay - bay * h) - r


def round_box(px, py, c, half, r):
    qx = np.abs(px - c[0]) - half[0] + r
    qy = np.abs(py - c[1]) - half[1] + r
    outside = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0))
    return outside + np.minimum(np.maximum(qx, qy), 0) - r


def smooth_min(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def render(layers, size):
    scale = size / 32.0
    ys, xs = np.mgrid[0:size, 0:size]
    px = (xs + 0.5) / scale
    py = (ys + 0.5) / scale
    rgb = np.zeros((size, size, 3))
    a = np.zeros((size, size))

    def over(col, alpha):
        nonlocal rgb, a
        alpha = np.clip(alpha, 0, 1)
        k = 1 - alpha
        rgb = col * alpha[..., None] + rgb * k[..., None]
        a = alpha + a * k

    union = np.full((size, size), 1e9)
    for l in layers:
        if getattr(l, "stroke", False):
            continue
        union = np.minimum(union, l(px - SHADOW_OFF[0], py - SHADOW_OFF[1]))
    t = np.clip((union - OUTLINE + SHADOW_BLUR) / (2 * SHADOW_BLUR), 0, 1)
    over(OUTLINE_COL, SHADOW_ALPHA * (1 - t * t * (3 - 2 * t)))
    tt = np.clip((py - 4) / 24, 0, 1) ** 2
    fill = FILL_TOP + (FILL_BOTTOM - FILL_TOP) * tt[..., None]
    for l in layers:
        d = l(px, py)
        if getattr(l, "stroke", False):
            over(OUTLINE_COL, np.clip(0.5 - d * scale, 0, 1))
            continue
        over(OUTLINE_COL, np.clip(0.5 - (d - OUTLINE) * scale, 0, 1))
        over(fill, np.clip(0.5 - d * scale, 0, 1))
    out = np.zeros((size, size, 4))
    safe = np.maximum(a, 1e-4)
    out[..., :3] = rgb / safe[..., None]
    out[..., 3] = a
    return Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA")


def current_hand():
    return [
        lambda x, y: capsule(x, y, (10.5, 22.5), (6, 17.5), 2.6),
        lambda x, y: smooth_min(capsule(x, y, (12, 5), (12, 16), 3), round_box(x, y, (16.5, 21), (7.5, 6.5), 4.5), 2),
        lambda x, y: capsule(x, y, (24.9, 17.8), (24.9, 19.8), 2.1),
        lambda x, y: capsule(x, y, (21.4, 16.2), (21.4, 18.4), 2.4),
        lambda x, y: capsule(x, y, (17.4, 15.4), (17.4, 17.8), 2.5),
    ]


def pan_hand():
    def f(x, y):
        d = round_box(x, y, (16, 20.5), (7, 6.5), 4.5)
        d = smooth_min(d, capsule(x, y, (11.4, 16), (8.2, 7), 2), 0.9)
        d = smooth_min(d, capsule(x, y, (14.9, 15), (13.9, 4.2), 2), 0.9)
        d = smooth_min(d, capsule(x, y, (18.3, 15), (19.8, 5), 2), 0.9)
        d = smooth_min(d, capsule(x, y, (21.4, 17), (25, 9.8), 1.9), 0.9)
        d = smooth_min(d, capsule(x, y, (10.5, 22), (4.4, 15.6), 2.4), 0.9)
        return d
    return [f]


def hand(knuckle=13.0, rise=(4.6, 3.6, 1.8), fold=4.5, taper=0.0, thumb="straight", index_r=2.8, bottom=29.0, pitch=(5.2, 9.8, 13.8),
         radii=(2.6, 2.5, 2.2), thumb_r=2.6):
    """knuckle: y of the palm top (the index runs from y = 2 down to it); rise: how far each folded finger stands above
    the knuckle line; fold: how far its drawn segment runs below it; taper: narrowing of the palm toward the wrist."""
    ix = 12.0
    left = ix - index_r - 0.5
    right = ix + pitch[2] + radii[2] + 0.2
    cx, hw = (left + right) / 2, (right - left) / 2
    cy, hh = (knuckle + bottom) / 2, (bottom - knuckle) / 2

    def palm(x, y):
        d = round_box(x, y, (cx, cy), (hw, hh), 5.0)
        if taper > 0:
            # Upper body full width, lower body narrower: the heel of the hand.
            up = round_box(x, y, (cx, knuckle + hh * 0.62), (hw, hh * 0.62), 4.5)
            low = round_box(x, y, (cx - taper * 0.35, bottom - hh * 0.75), (hw - taper, hh * 0.75), 4.0)
            d = smooth_min(up, low, 2.5)
        return smooth_min(capsule(x, y, (ix, 2 + index_r), (ix, knuckle + 2), index_r), d, 1.6)

    layers = []
    if thumb == "straight":
        layers.append(lambda x, y: capsule(x, y, (left + 2.4, knuckle + hh * 1.3), (left - 3.6, knuckle + hh * 0.42), thumb_r))
    else:
        def bent(x, y):
            a = capsule(x, y, (left + 2.6, knuckle + hh * 1.35), (left - 2.6, knuckle + hh * 0.75), thumb_r + 0.2)
            b = capsule(x, y, (left - 2.6, knuckle + hh * 0.75), (left - 3.4, knuckle + hh * 0.22), thumb_r - 0.2)
            return smooth_min(a, b, 1.2)
        layers.append(bent)
    layers.append(palm)
    for i in (2, 1, 0):
        x0 = ix + pitch[i]
        r = radii[i]
        top = knuckle - rise[i] + r
        layers.append(lambda x, y, x0=x0, r=r, top=top: capsule(x, y, (x0, top), (x0, knuckle + fold), r))
    return layers


def stroke(a, b, half):
    def f(x, y):
        return capsule(x, y, a, b, half)
    f.stroke = True
    return f


def hand2(knuckle=12.5, rise=(4.4, 3.4, 1.6), fold=5.0, taper=1.8, index_r=2.8, bottom=28.2, pitch=(5.2, 10.0, 14.2),
          radii=(2.6, 2.5, 2.2), thumb_r=2.8, thumb_out=3.8, thumb_up=0.3, crease=0.5, blend=0.5, wrist=0.0):
    """One silhouette (index, folded fingers, palm) with thin crease lines between the fingers; the thumb behind."""
    ix = 12.0
    left = ix - index_r - 0.4
    right = ix + pitch[2] + radii[2]
    cx, hw = (left + right) / 2, (right - left) / 2
    hh = (bottom - knuckle) / 2
    tops = [knuckle - rise[i] + radii[i] for i in range(3)]

    def body(x, y):
        up = round_box(x, y, (cx, knuckle + hh * 0.6), (hw, hh * 0.6), 4.5)
        low = round_box(x, y, (cx - taper * 0.3, bottom - hh * 0.8), (hw - taper, hh * 0.8), 4.0)
        d = smooth_min(up, low, 2.5) if taper > 0 else round_box(x, y, (cx, knuckle + hh), (hw, hh), 5.0)
        d = smooth_min(d, capsule(x, y, (ix, 2 + index_r), (ix, knuckle + 3), index_r), 1.2)
        for i in range(3):
            d = smooth_min(d, capsule(x, y, (ix + pitch[i], tops[i]), (ix + pitch[i], knuckle + 3), radii[i]), blend)
        return d

    layers = [
        lambda x, y: capsule(x, y, (left + 2.6, knuckle + hh * 1.3), (left - thumb_out, knuckle + hh * thumb_up), thumb_r),
        body,
    ]
    # Creases: index / middle, middle / ring, ring / pinky.
    xs = [ix + index_r + (pitch[0] - index_r - radii[0]) / 2,
          ix + (pitch[0] + radii[0] + pitch[1] - radii[1]) / 2,
          ix + (pitch[1] + radii[1] + pitch[2] - radii[2]) / 2]
    starts = [tops[0] - 0.7, max(tops[0], tops[1]) - 0.9, max(tops[1], tops[2]) - 0.9]
    for i in range(3):
        layers.append(stroke((xs[i], starts[i]), (xs[i], knuckle + fold - i * 0.5), crease))
    return layers


def hand3(knuckle=12.5, rise=(4.4, 3.3, 1.5), drop=3.6, taper=1.8, index_r=2.8, bottom=28.2, pitch=(4.9, 9.0, 12.7),
          radii=(2.5, 2.4, 2.1), thumb_r=2.8, thumb_out=3.8, thumb_up=0.3, margin=0.9, length=None):
    """The B body (index, tapered palm, thumb behind) with the folded fingers drawn as outlined rounds stacked over the
    palm, as in the first drawing: little finger first, middle finger on top. drop: how far a round runs below the
    knuckle line; length: when set, the distance between the two centres of each round instead (drop ignored)."""
    ix = 12.0
    left = ix - index_r - 0.4
    right = ix + pitch[2] + radii[2] + margin
    cx, hw = (left + right) / 2, (right - left) / 2
    hh = (bottom - knuckle) / 2
    tops = [knuckle - rise[i] + radii[i] for i in range(3)]

    def body(x, y):
        up = round_box(x, y, (cx, knuckle + hh * 0.6), (hw, hh * 0.6), 4.5)
        low = round_box(x, y, (cx - taper * 0.3, bottom - hh * 0.8), (hw - taper, hh * 0.8), 4.0)
        d = smooth_min(up, low, 2.5)
        return smooth_min(d, capsule(x, y, (ix, 2 + index_r), (ix, knuckle + 3), index_r), 1.2)

    layers = [
        lambda x, y: capsule(x, y, (left + 2.6, knuckle + hh * 1.3), (left - thumb_out, knuckle + hh * thumb_up), thumb_r),
        body,
    ]
    for i in (2, 1, 0):
        x0, r, top = ix + pitch[i], radii[i], tops[i]
        end = top + length[i] if length else knuckle + drop - r
        layers.append(lambda x, y, x0=x0, r=r, top=top, end=end: capsule(x, y, (x0, top), (x0, end), r))
    return layers


VARIANTS = [
    ("Actuel", "avant retouche", current_hand()),
    ("B", "version à traits (écartée)", hand2(knuckle=12.5, rise=(4.4, 3.3, 1.5), fold=5.0, taper=1.8)),
    ("E", "ronds, hauteur de A", hand3(knuckle=13.5, rise=(3.4, 2.5, 1.0), drop=3.4, taper=1.4)),
    ("F", "ronds, hauteur de B", hand3(knuckle=12.5, rise=(4.4, 3.3, 1.5), drop=3.4)),
    ("G", "ronds courts, hauteur de B", hand3(knuckle=12.5, rise=(4.4, 3.4, 1.8), length=(2.4, 2.2, 2.0))),
    ("H", "ronds en escalier, plus serrés", hand3(knuckle=12.5, rise=(4.2, 2.8, 0.8), length=(2.6, 2.4, 2.0),
                                                 pitch=(4.7, 8.5, 11.9), margin=1.3)),
]

def font(px):
    try:
        return ImageFont.truetype("arialbd.ttf", px)
    except OSError:
        return ImageFont.load_default()


def sheet(path, variants, with_pan=True):
    big = 256
    col_w = big + 40
    bgs = [(244, 246, 250), (120, 170, 230), (24, 30, 58)]
    row_h = 84
    h = 84 + big + 30 + row_h * len(bgs) + 20
    cols = list(variants)
    img = Image.new("RGB", (col_w * len(cols) + 20, h), (58, 66, 92))
    dr = ImageDraw.Draw(img)
    for i, (name, sub, layers) in enumerate(cols):
        x0 = 20 + i * col_w
        dr.text((x0, 10), name, fill=(255, 255, 255), font=font(30))
        dr.text((x0, 50), sub, fill=(200, 210, 235), font=font(14))
        # Checker of two blues behind the big render, so both the white fill and the shadow read.
        tile = Image.new("RGB", (big, big), (96, 150, 214))
        img.paste(tile, (x0, 84))
        img.paste(render(layers, big), (x0, 84), render(layers, big))
        for j, bg in enumerate(bgs):
            y0 = 84 + big + 30 + j * row_h
            dr.rectangle([x0, y0, x0 + big, y0 + row_h - 10], fill=bg)
            xx = x0 + 14
            for s in (32, 48, 64):
                c = render(layers, s)
                img.paste(c, (xx, y0 + (row_h - 10 - s) // 2), c)
                xx += s + 22
    img.save(path)


if __name__ == "__main__":
    sheet(sys.argv[1], VARIANTS)
