"""Fire, electric, air and virus variants of the Painter.io wordmark, built on the same geometry as the liquid one.

Fire: ember letters (white-hot core, orange body, deep red rim with a cooling crust), flame tongues licking up from the
top edges, a fireball pearl and a burning green chemical fuse, warm glow.
Electric: neon plasma letters (white-hot core, neon body, faint hex cells), small jagged arcs jumping between letters
and crawling on them, a plasma-orb pearl and a cyan live wire, neon glow.
Air: soap-film letters (deep blue heart, swirling pink, gold and cyan interference toward the rim, bright edge line,
window reflections), a soap-bubble pearl, a glassy iridescent thread and a few free bubbles, airy blue halo.
Virus: glossy jelly letters (violet membrane, hot magenta heart, faint filaments, a few cells with a nucleus) with round
knobs on their outline (none on the i dots), a knobbed pearl, a beaded acid-green strand, violet membrane glow.
"""
import numpy as np
from PIL import Image, ImageDraw

from sdf import blur, coverage, hex_rgb, over, premul, shift, smoothstep, srgb_to_linear, value_noise
from shading import letter_height, normal_from_height, shade_liquid


def ramp(x, stops):
    """Piecewise linear color ramp (sRGB stops) evaluated on x in [0, 1]; returns linear rgb [..., 3]."""
    xs = [s[0] for s in stops]
    cols = np.array([srgb_to_linear(hex_rgb(s[1])) for s in stops], np.float32)
    out = np.empty(x.shape + (3,), np.float32)
    for c in range(3):
        out[..., c] = np.interp(x, xs, cols[:, c])
    return out


def glow_layer(cov, sigma, color_lin, strength):
    a = np.clip(blur(cov, sigma) * strength, 0.0, 1.0)
    return premul(color_lin, a)


def run_down(mask):
    """Distance in rows from each pixel down to the first True pixel of mask in its column (0 on True pixels)."""
    h = mask.shape[0]
    ys = np.arange(h, dtype=np.float32)[:, None]
    rows = np.where(mask, ys, np.float32(4 * h))
    below = np.minimum.accumulate(rows[::-1], axis=0)[::-1]
    return below - ys


def run_up(mask):
    """Distance in rows from each pixel up to the first True pixel of mask in its column."""
    return run_down(mask[::-1])[::-1]


# ---------------------------------------------------------------------------------------------------------------------
# Fire

FIRE_BODY = [(0.00, '#5A0D04'), (0.12, '#B3200A'), (0.34, '#F0460F'), (0.58, '#FF7E1C'), (0.80, '#FFC547'),
             (1.00, '#FFF3C4')]
FLAME = [(0.00, '#7A1604'), (0.25, '#D9340B'), (0.55, '#FF7A18'), (0.80, '#FFC23A'), (1.00, '#FFF0B8')]
FUSE = [(0.00, '#0B5A47'), (0.40, '#16B894'), (0.75, '#5CF5CF'), (1.00, '#E8FFF8')]


def flames(g, cov, length_em=0.24, seed=11):
    """Flame tongues rising from the top edges of a shape: intensity in [0, 1] outside the shape."""
    h, w = cov.shape
    inside = cov > 0.5
    # Wiggle: shift each row sideways by a smooth noise that grows with the height above the letters.
    warp = (value_noise((h, w), 0.09 * g.em, seed, octaves=2) - 0.5) * 2.0
    down = run_down(inside)
    reach = length_em * g.em
    amount = np.clip(down / reach, 0.0, 1.0)
    dx = np.round(warp * amount * 0.07 * g.em).astype(np.int32)
    cols = np.clip(np.arange(w)[None, :] + dx, 0, w - 1)
    down_w = np.take_along_axis(down, cols, axis=1)
    # Tongue length per column only (no change with height, so no flame breaks into floating specks), with sharp
    # peaks so the edge splits into separate licks.
    tongue = value_noise((8, w), 0.045 * g.em, seed + 1, octaves=2)[:1]
    tongue = 0.20 + 1.0 * smoothstep(0.32, 0.85, tongue) ** 1.4
    t = 1.0 - down_w / (reach * tongue)
    inten = np.clip(t, 0.0, 1.0) ** 1.6
    # No fire inside counters: the column must stay open above for a while.
    up = run_up(inside)
    inten *= smoothstep(0.10 * g.em, 0.22 * g.em, up)
    inten *= (down_w > 0)
    return blur(inten, 0.008 * g.em)


def fuse_sparks(g, count=6, seed=41):
    """Hot spots burning on the fuse and two small sparks flying off it, all on the last third, toward the pearl."""
    rng = np.random.default_rng(seed)
    pts = g.thread_pts
    core = np.zeros((g.H, g.W), np.float32)
    for k in range(count):
        s = 0.62 + 0.34 * (k + rng.random() * 0.6) / count
        i = int(np.clip(s * (len(pts) - 1), 1, len(pts) - 2))
        p = pts[i]
        tangent = pts[i + 1] - pts[i - 1]
        nrm = np.array([tangent[1], -tangent[0]]) / max(float(np.hypot(*tangent)), 1e-6)
        if nrm[1] > 0:
            nrm = -nrm                                   # sparks jump upward
        lift = (0.05 + 0.04 * rng.random()) if k % 3 == 2 else 0.0      # most sparks sit on the fuse itself
        q = p + nrm * g.em * lift + rng.normal(0, 0.004 * g.em, 2)
        r = (0.006 + 0.006 * rng.random()) * g.em
        core = np.maximum(core, np.exp(-((g.xx - q[0]) ** 2 + (g.yy - q[1]) ** 2) / (2 * r * r)))
    glow = blur(core, 0.012 * g.em) * 2.5
    col = srgb_to_linear(hex_rgb('#C8FFEC'))
    layer = premul(srgb_to_linear(hex_rgb('#22E0B8')), np.clip(glow, 0, 0.8))
    return over(layer, premul(col, np.clip(core * 1.3, 0, 1)))


def render_fire(g):
    W, H = g.W, g.H
    img = np.zeros((H, W, 4), np.float32)
    front = coverage(g.sdf_front)
    letters = coverage(g.sdf_letters)

    # Warm shadow and an ember glow on the ground.
    sh = blur(shift(coverage(g.sdf_all), int(0.02 * g.em), int(0.035 * g.em)), 0.03 * g.em) * 0.55
    img = over(img, premul(srgb_to_linear(hex_rgb('#0E0503')), sh))
    img = over(img, glow_layer(front, 0.07 * g.em, srgb_to_linear(hex_rgb('#FF5A1A')), 0.55))

    # Flame tongues behind the letters (their base is hidden under the letter edge).
    fl = flames(g, front)
    fl_col = ramp(np.clip(fl, 0, 1) ** 0.8, FLAME)
    img = over(img, premul(fl_col, np.clip(fl * 1.15, 0.0, 1.0)))

    # Burning fuse (the thread), green chemical flame with a hot core and a few sparks.
    if g.thread_pts is not None:
        q = np.clip(g.thread_d / g.thread_rad, 0.0, 1.0)
        core = 1.0 - q
        flick = value_noise((H, W), 0.05 * g.em, 23, octaves=2)
        col = ramp(np.clip(core * (0.75 + 0.5 * flick), 0, 1), FUSE)
        occl = blur(shift(front, int(0.012 * g.em), int(0.022 * g.em)), 0.016 * g.em)
        col = col * (1.0 - 0.6 * occl)[..., None]
        tc = coverage(g.sdf_thread)
        img = over(img, glow_layer(tc, 0.02 * g.em, srgb_to_linear(hex_rgb('#22E0B8')), 0.6))
        img = over(img, premul(col, tc))
        img = over(img, fuse_sparks(g))

    # Ember letters: heat rises toward the stroke center, a cooling crust near the rim, bevel light for the form.
    d = np.maximum(-g.sdf_letters, 0.0)
    half = 0.085 * g.em
    core = np.clip(d / half, 0.0, 1.0)
    n1 = value_noise((H, W), 0.045 * g.em, 31, octaves=3)
    n2 = value_noise((H, W), 0.022 * g.em, 37, octaves=2)
    vertical = np.clip((g.baseline - g.yy) / (0.75 * g.em), 0.0, 1.0)      # a little hotter near the bottom
    heat = 0.16 + 0.84 * core ** 0.75
    heat = heat * (0.86 + 0.28 * n1) + 0.06 * (1.0 - vertical)
    crust = smoothstep(0.64, 0.78, n2) * (1.0 - smoothstep(0.30, 0.70, core))
    heat = np.clip(heat - 0.22 * crust, 0.0, 1.0)
    col = ramp(heat, FIRE_BODY)
    hgt, hmax = letter_height(g)
    n = normal_from_height(hgt)
    lit = shade_liquid(np.full(3, 0.5, np.float32), n, np.clip(hgt / hmax, 0, 1), lobes=2, gloss=0.55)
    col = col * (0.62 + 0.76 * lit[..., :1]) + 0.25 * np.clip(lit - 0.5 * 1.1, 0, None)
    img = over(img, premul(col, letters))

    # Fireball pearl: a white-hot core toward the upper left, swirling orange body, deep red rim, its own glow.
    pc = coverage(g.sdf_pearl)
    r = np.clip(g.pearl_dist / g.pearl_r, 0.0, 1.0)
    ox = (g.xx - (g.pearl_c[0] - 0.22 * g.pearl_r)) / g.pearl_r
    oy = (g.yy - (g.pearl_c[1] - 0.26 * g.pearl_r)) / g.pearl_r
    hot = np.clip(1.0 - np.sqrt(ox * ox + oy * oy) * 0.95, 0.0, 1.0)
    swirl = value_noise((H, W), 0.05 * g.em, 53, octaves=3)
    heat = 0.34 + 0.78 * hot ** 0.6 + 0.14 * (swirl - 0.5) - 0.18 * r ** 8
    col = ramp(np.clip(heat, 0, 1), FIRE_BODY)
    img = over(img, glow_layer(pc, 0.06 * g.em, srgb_to_linear(hex_rgb('#FF8A1F')), 0.9))
    img = over(img, premul(col, pc))
    return img


# ---------------------------------------------------------------------------------------------------------------------
# Electric

NEON = '#FF4D6D'
NEON_DEEP = '#A3123A'
WIRE = '#2EF2FF'


def hex_cells(g, cell_em=0.07):
    """Distance to the nearest hexagon edge, normalized (0 on an edge, 1 at a cell center)."""
    s = cell_em * g.em
    x, y = g.xx / s, g.yy / s
    # Axial hex coordinates (pointy top), rounded to the nearest cell center.
    q = (np.sqrt(3) / 3 * x - y / 3)
    r = 2.0 / 3.0 * y
    cx, cz = q, r
    cy = -cx - cz
    rx, ry, rz = np.round(cx), np.round(cy), np.round(cz)
    dx, dy, dz = np.abs(rx - cx), np.abs(ry - cy), np.abs(rz - cz)
    fix_x = (dx > dy) & (dx > dz)
    fix_y = (~fix_x) & (dy > dz)
    rx = np.where(fix_x, -ry - rz, rx)
    ry = np.where(fix_y, -rx - rz, ry)
    rz = np.where(~fix_x & ~fix_y, -rx - ry, rz)
    px = (np.sqrt(3) * rx + np.sqrt(3) / 2 * rz)
    py = 1.5 * rz
    ex, ey = x - px, y - py
    # Hexagon distance (pointy top, circumradius 1): max of the three slab distances.
    a = np.abs(ex)
    b = np.abs(ex * 0.5 + ey * np.sqrt(3) / 2)
    c = np.abs(ex * 0.5 - ey * np.sqrt(3) / 2)
    hexd = np.maximum(a, np.maximum(b, c)) / (np.sqrt(3) / 2)
    return np.clip(1.0 - hexd, 0.0, 1.0)


def jagged(a, b, rng, depth=5, rough=0.22):
    """Midpoint-displacement lightning between two points."""
    pts = [np.array(a, np.float64), np.array(b, np.float64)]
    for level in range(depth):
        new = [pts[0]]
        for i in range(len(pts) - 1):
            p, q = pts[i], pts[i + 1]
            m = (p + q) * 0.5
            dvec = q - p
            ln = np.hypot(dvec[0], dvec[1])
            nrm = np.array([-dvec[1], dvec[0]]) / max(ln, 1e-6)
            m = m + nrm * rng.normal(0.0, rough * ln * 0.5)
            new += [m, q]
        pts = new
    return pts


def arc_layers(g, seed=5):
    """Short jagged arcs: bridges between neighbouring letters plus small crawlers on letter tops.
    Returns (core, glow) coverage arrays."""
    rng = np.random.default_rng(seed)
    core = Image.new('L', (g.W, g.H), 0)
    draw = ImageDraw.Draw(core)
    em = g.em
    masks = [g.glyph_mask(i) > 0.5 for i in range(len(g.glyphs))]
    arcs = []
    # Bridges across chosen gaps: (left glyph index, height on its right edge, height on the next glyph's left edge),
    # heights in em above the baseline.
    for i, h_left, h_right in ((0, 0.50, 0.30), (3, 0.30, 0.34), (5, 0.42, 0.40)):
        ya, yb = int(g.baseline - h_left * em), int(g.baseline - h_right * em)
        right = np.where(masks[i][ya])[0]
        left = np.where(masks[i + 1][yb])[0]
        if len(right) == 0 or len(left) == 0:
            continue
        arcs.append(((right.max() - 0.012 * em, ya), (left.min() + 0.012 * em, yb), 0.30))
    # The pawn crackles: from the pearl's right side to the stem of the "i" after it.
    i_index = len(g.glyphs) - 2
    yc = int(g.pearl_c[1])
    left = np.where(masks[i_index][yc])[0]
    if len(left):
        arcs.append(((g.pearl_c[0] + g.pearl_r * 0.85, yc - 0.02 * em), (left.min() + 0.012 * em, yc - 0.05 * em), 0.35))
    # Crawlers hugging the top edges of a few letters: (glyph index, start and end in em from its ink left).
    for i, (x0, x1) in ((0, (0.04, 0.30)), (8, (0.06, 0.26))):
        cols = np.where(masks[i].any(axis=0))[0]
        if len(cols) == 0:
            continue
        xa, xb = cols[0] + x0 * em, cols[0] + x1 * em
        ya = np.where(masks[i][:, int(xa)])[0]
        yb = np.where(masks[i][:, int(xb)])[0]
        if len(ya) == 0 or len(yb) == 0:
            continue
        arcs.append(((xa, ya.min() - 0.03 * em), (xb, yb.min() - 0.025 * em), 0.35))
    for a, b, rough in arcs:
        pts = jagged(a, b, rng, depth=5, rough=rough)
        flat = [tuple(map(float, p)) for p in pts]
        draw.line(flat, fill=255, width=max(2, int(0.017 * em)), joint='curve')
        # A small fork off the middle.
        k = len(pts) // 2 + rng.integers(-3, 4)
        p = pts[int(np.clip(k, 1, len(pts) - 2))]
        tip = p + rng.normal(0, 1, 2) * 0.06 * em + np.array([0, -0.04 * em])
        fork = jagged(p, tip, rng, depth=3, rough=0.3)
        draw.line([tuple(map(float, q)) for q in fork], fill=200, width=max(1, int(0.007 * em)), joint='curve')
    c = np.asarray(core, np.float32) / 255.0
    return blur(c, 0.6 * g.ss), c


def render_electric(g):
    W, H = g.W, g.H
    img = np.zeros((H, W, 4), np.float32)
    front = coverage(g.sdf_front)
    letters = coverage(g.sdf_letters)
    neon = srgb_to_linear(hex_rgb(NEON))
    wire = srgb_to_linear(hex_rgb(WIRE))

    sh = blur(shift(coverage(g.sdf_all), int(0.02 * g.em), int(0.035 * g.em)), 0.03 * g.em) * 0.5
    img = over(img, premul(srgb_to_linear(hex_rgb('#03050C')), sh))
    # Neon halo: a wide soft one and a tight bright one.
    img = over(img, glow_layer(front, 0.10 * g.em, neon, 0.40))
    img = over(img, glow_layer(front, 0.035 * g.em, neon, 0.75))

    # Live wire (the thread): cyan tube, white-hot core, jittered glow.
    if g.thread_pts is not None:
        q = np.clip(g.thread_d / g.thread_rad, 0.0, 1.0)
        tc = coverage(g.sdf_thread)
        img = over(img, glow_layer(tc, 0.03 * g.em, wire, 0.9))
        core = smoothstep(0.75, 0.0, q)
        col = wire * (0.55 + 0.45 * (1 - q))[..., None] + core[..., None] * 0.9
        occl = blur(shift(front, int(0.012 * g.em), int(0.022 * g.em)), 0.016 * g.em)
        col = col * (1.0 - 0.5 * occl)[..., None]
        img = over(img, premul(col, tc))

    # Plasma letters: neon body with faint hex cells, a white-hot core along the stroke center, a deep rim.
    d = np.maximum(-g.sdf_letters, 0.0)
    half = 0.085 * g.em
    core = smoothstep(0.50, 1.05, d / half)
    hexes = hex_cells(g)
    cells = smoothstep(0.0, 0.10, hexes)                       # 0 on the cell lines
    deep = srgb_to_linear(hex_rgb(NEON_DEEP))
    rim = smoothstep(0.0, 0.25, d / half)
    body = deep[None, None, :] * (1 - rim)[..., None] + neon[None, None, :] * rim[..., None]
    body = body * (0.80 + 0.20 * cells)[..., None] + (1 - cells)[..., None] * neon * 0.35
    col = body * 1.15 + core[..., None] * np.array([1.0, 0.80, 0.85], np.float32) * 0.85
    hgt, hmax = letter_height(g)
    lit = shade_liquid(np.full(3, 0.5, np.float32), normal_from_height(hgt), np.clip(hgt / hmax, 0, 1), lobes=2, gloss=0.5)
    col = col * (0.75 + 0.5 * lit[..., :1]) + 0.20 * np.clip(lit - 0.55, 0, None)
    img = over(img, premul(col, letters))

    # Plasma orb pearl.
    pc = coverage(g.sdf_pearl)
    r = np.clip(g.pearl_dist / g.pearl_r, 0.0, 1.0)
    col = neon * (0.6 + 0.6 * r ** 2)[..., None] + smoothstep(0.75, 0.0, r)[..., None] * np.array([1.0, 0.9, 0.95])
    img = over(img, glow_layer(pc, 0.05 * g.em, neon, 0.9))
    img = over(img, premul(col.astype(np.float32), pc))

    # Arcs on top: white core with a pink-white glow.
    glow, core_line = arc_layers(g)
    img = over(img, glow_layer(core_line, 0.030 * g.em, wire * 0.75 + neon * 0.25, 4.0))
    img = over(img, glow_layer(core_line, 0.010 * g.em, wire * 0.5 + 0.5, 2.2))
    img = over(img, premul(np.array([1.0, 0.97, 1.0], np.float32), np.clip(glow * 1.3, 0, 1)))
    return img


# ---------------------------------------------------------------------------------------------------------------------
# Helpers shared by the air and virus variants


def gloss_band(g, sdf, offset_em=(0.030, 0.042), inset_em=0.016, soft_em=0.010):
    """Soft gloss crescent along the inner edge of a shape facing away from offset (the same construction as glare()
    in make_logo.py, kept here so this module does not import the entry point). A negative offset puts the crescent
    on the lower-right inner edge instead of the upper-left one."""
    ox, oy = int(round(offset_em[0] * g.em)), int(round(offset_em[1] * g.em))
    inner = smoothstep(inset_em * g.em, inset_em * g.em * 1.8, -sdf)
    moved = shift(sdf, ox, oy, fill=1e4)
    band = inner * smoothstep(-0.004 * g.em, 0.02 * g.em, moved)
    return blur(band, soft_em * g.em) * 0.9


def height_of(g, sdf, bevel_em=0.058, dome_em=0.05):
    """letter_height() for any shape: meniscus bevel plus a soft dome, from a signed distance in working pixels.
    bevel_em may be an array (a narrower bevel on thin parts keeps them lit instead of all slope)."""
    d = np.maximum(-sdf, 0.0)
    b = np.asarray(bevel_em, np.float32) * g.em
    t = np.clip(d / b, 0.0, 1.0)
    bevel = b * 0.95 * np.sqrt(1.0 - (1.0 - t) ** 2)
    dome = blur(coverage(sdf), dome_em * g.em)
    return blur(bevel + dome * b * 0.9, 0.9 * g.ss), float(np.max(b)) * 1.85


def sample(field, x, y):
    """Nearest-pixel lookup of a 2D field at float positions, clamped to the array."""
    h, w = field.shape
    xi = np.clip(np.round(x).astype(np.int64), 0, w - 1)
    yi = np.clip(np.round(y).astype(np.int64), 0, h - 1)
    return field[yi, xi]


def smin(a, b, k):
    """Polynomial smooth minimum of two signed distances (a rounded fillet of width about k where they meet)."""
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b + (a - b) * h - k * h * (1.0 - h)


def disc_field(g, c, r, pad):
    """Signed distance of a disc, evaluated only in its padded box (1e4 elsewhere); returns (field, box slices)."""
    x0, x1 = int(max(0, c[0] - r - pad)), int(min(g.W, c[0] + r + pad + 1))
    y0, y1 = int(max(0, c[1] - r - pad)), int(min(g.H, c[1] + r + pad + 1))
    sl = (slice(y0, y1), slice(x0, x1))
    return np.sqrt((g.xx[sl] - c[0]) ** 2 + (g.yy[sl] - c[1]) ** 2) - r, sl


# ---------------------------------------------------------------------------------------------------------------------
# Air

# Soap-film interference colors, cycled by film thickness (pink, gold, cyan, blue, violet).
FILM = [(0.00, '#FF5FD2'), (0.20, '#FFE45C'), (0.40, '#3FF0FF'), (0.60, '#3D6BFF'), (0.80, '#B45CFF'),
        (1.00, '#FF5FD2')]
AIR_HEART = [(0.00, '#3F82FF'), (0.45, '#2950E2'), (1.00, '#1B3AC0')]
AIR_GLOW = '#58B4FF'
AIR_RIM = '#E2F6FF'

# Free soap bubbles around the word: (x from the ink left, y from the baseline, radius), all in em.
AIR_BUBBLES = [(-0.22, -0.88, 0.070), (0.05, -1.10, 0.028), (1.50, -1.00, 0.050), (1.78, -1.15, 0.024),
               (3.00, -1.02, 0.040), (3.98, -1.02, 0.062), (4.30, -1.16, 0.026), (4.88, -0.34, 0.056),
               (4.96, 0.04, 0.026), (4.45, 0.40, 0.042), (0.30, 0.64, 0.032)]


def film(t):
    """Thin-film color (linear rgb) for a film phase t (any real; one cycle per unit)."""
    return ramp(np.mod(t, 1.0), FILM)


def soap_bubble(g, c, r, seed):
    """One free soap bubble: a clear blue-tinted center, an iridescent rim, a bright edge line and a white highlight.
    Returns a premultiplied layer covering only its box (and the box slices)."""
    pad = 0.03 * g.em
    sd, sl = disc_field(g, c, r, pad)
    px = (g.xx[sl] - c[0]) / r
    py = (g.yy[sl] - c[1]) / r
    q = np.clip(np.sqrt(px * px + py * py), 0.0, 1.0)
    ang = np.arctan2(py, px)
    cov = coverage(sd)
    ring = smoothstep(0.45, 1.0, q)
    col = film(q * 1.1 + 0.18 * np.sin(ang * 2.0 + seed) + seed * 0.37)
    col = col * (0.55 + 0.75 * ring)[..., None] + srgb_to_linear(hex_rgb('#2448D8')) * (1.0 - ring)[..., None] * 0.6
    edge = smoothstep(0.80, 0.97, q)
    col = col + edge[..., None] * 0.55
    spot = np.exp(-((px + 0.36) ** 2 + (py + 0.40) ** 2) / (2 * 0.13 ** 2))
    spot2 = np.exp(-((px - 0.42) ** 2 + (py - 0.40) ** 2) / (2 * 0.07 ** 2)) * 0.5
    col = col + (spot * 1.1 + spot2)[..., None]
    alpha = cov * np.clip(0.16 + 0.70 * ring ** 1.5 + 0.5 * edge + spot * 0.9, 0.0, 1.0)
    glow = np.clip(blur(cov, 0.012 * g.em) - cov, 0.0, 1.0) * 0.35
    layer = premul(srgb_to_linear(hex_rgb(AIR_GLOW)), glow)
    return over(layer, premul(col.astype(np.float32), alpha)), sl


def render_air(g):
    W, H = g.W, g.H
    img = np.zeros((H, W, 4), np.float32)
    front = coverage(g.sdf_front)
    letters = coverage(g.sdf_letters)
    sky = srgb_to_linear(hex_rgb(AIR_GLOW))

    # Light shadow (a bubble casts little) and an airy blue halo.
    sh = blur(shift(coverage(g.sdf_all), int(0.02 * g.em), int(0.035 * g.em)), 0.03 * g.em) * 0.45
    img = over(img, premul(srgb_to_linear(hex_rgb('#050A1E')), sh))
    img = over(img, glow_layer(front, 0.09 * g.em, sky, 0.38))
    img = over(img, glow_layer(front, 0.025 * g.em, srgb_to_linear(hex_rgb('#9FD8FF')), 0.45))

    # Thread: a glassy soap-film tube, pale with colors drifting along its length.
    if g.thread_pts is not None:
        q = np.clip(g.thread_d / g.thread_rad, 0.0, 1.0)
        tc = coverage(g.sdf_thread)
        filmc = film(g.thread_s * 2.6 + q * 0.35 + 0.1)
        pale = srgb_to_linear(hex_rgb(AIR_RIM))
        col = filmc * 0.55 + pale * 0.30
        col = col * (0.55 + 0.45 * q)[..., None]                                 # bright rims, clearer center
        hot = np.exp(-((q - 0.30) ** 2) / (2 * 0.12 ** 2)) * (g.thread_ny < 0.2)
        col = col + hot[..., None] * 0.75
        occl = blur(shift(front, int(0.012 * g.em), int(0.022 * g.em)), 0.016 * g.em)
        col = col * (1.0 - 0.5 * occl)[..., None]
        img = over(img, glow_layer(tc, 0.02 * g.em, sky, 0.5))
        img = over(img, premul(col, tc * (0.80 + 0.20 * q)))

    # Soap-film letters: a deep blue heart, swirling interference colors toward the rim, a bright edge line.
    d = np.maximum(-g.sdf_letters, 0.0)
    half = 0.085 * g.em
    r = np.clip(d / half, 0.0, 1.0)
    n1 = value_noise((H, W), 0.22 * g.em, 61, octaves=2)
    n2 = value_noise((H, W), 0.12 * g.em, 67, octaves=2)
    heart = ramp(r, AIR_HEART)
    phase = 1.3 * r + 1.6 * n1 + 0.12 * g.xx / g.em
    fmask = (1.0 - smoothstep(0.10, 0.70, r)) * (0.55 + 0.45 * smoothstep(0.30, 0.70, n2))
    col = heart * (1.0 - fmask)[..., None] + film(phase) * fmask[..., None] * 1.05
    edge = 1.0 - smoothstep(0.004 * g.em, 0.016 * g.em, d)
    col = col * (1.0 - 0.6 * edge)[..., None] + srgb_to_linear(hex_rgb(AIR_RIM)) * edge[..., None] * 0.9
    hgt, hmax = letter_height(g)
    n = normal_from_height(hgt)
    thick = np.clip(hgt / hmax, 0, 1)
    lit = shade_liquid(np.full(3, 0.5, np.float32), n, thick, lobes=2, gloss=0.0)
    spec = shade_liquid(np.zeros(3, np.float32), n, thick, lobes=2, gloss=1.15)
    col = col * (0.70 + 0.60 * lit[..., :1]) + spec
    # Window reflections: a white crescent upper left, a cyan one lower right (light seen through the film).
    col = col + gloss_band(g, g.sdf_letters)[..., None] * 0.65
    back = gloss_band(g, g.sdf_letters, offset_em=(-0.026, -0.036), inset_em=0.020, soft_em=0.012)
    col = col + back[..., None] * film(0.42 + 0.3 * n2) * 0.55
    img = over(img, premul(col, letters))

    # Pearl: a soap bubble (the same material on a sphere).
    pc = coverage(g.sdf_pearl)
    px = (g.xx - g.pearl_c[0]) / g.pearl_r
    py = (g.yy - g.pearl_c[1]) / g.pearl_r
    q = np.clip(g.pearl_dist / g.pearl_r, 0.0, 1.0)
    ang = np.arctan2(py, px)
    ring = smoothstep(0.50, 0.98, q)
    col = ramp(1.0 - q, AIR_HEART) * (1.0 - ring)[..., None]
    col = col + film(q * 1.2 + 0.15 * np.sin(2.0 * ang + 1.0) + 0.6 * n1) * ring[..., None] * 1.05
    edge = smoothstep(0.90, 0.99, q)
    col = col * (1.0 - 0.5 * edge)[..., None] + srgb_to_linear(hex_rgb(AIR_RIM)) * edge[..., None] * 0.8
    angw = np.radians(-38.0)
    ex, ey = px + 0.34, py + 0.40
    rx = ex * np.cos(angw) - ey * np.sin(angw)
    ry = ex * np.sin(angw) + ey * np.cos(angw)
    window = 1.0 - smoothstep(0.55, 1.0, np.sqrt((rx / 0.30) ** 2 + (ry / 0.16) ** 2))
    spot = np.exp(-((px - 0.40) ** 2 + (py - 0.42) ** 2) / (2 * 0.08 ** 2))
    col = col + (window * 0.85)[..., None] + spot[..., None] * srgb_to_linear(hex_rgb('#8FF6FF')) * 0.6
    img = over(img, glow_layer(pc, 0.04 * g.em, sky, 0.6))
    img = over(img, premul(col.astype(np.float32), pc))

    # A few free bubbles drifting around the word.
    x_ink = g.ink_x[0]
    for k, (bx, by, br) in enumerate(AIR_BUBBLES):
        c = (x_ink + bx * g.em, g.baseline + by * g.em)
        layer, sl = soap_bubble(g, c, br * g.em, seed=k * 1.7)
        img[sl] = over(img[sl], layer)
    return img


# ---------------------------------------------------------------------------------------------------------------------
# Virus

VIRUS_BODY = [(0.00, '#3A0F86'), (0.30, '#6A1FC8'), (0.55, '#A21CB8'), (0.80, '#E3279F'), (1.00, '#FF5EC0')]
VIRUS_KNOB = '#FF48B8'
VIRUS_GLOW = '#A63BFF'
VIRUS_MEMBRANE = '#FF9BE0'
STRAND = [(0.00, '#1F5200'), (0.45, '#62C400'), (0.80, '#B8FF3A'), (1.00, '#F2FFC8')]


def enclosed(field, x, y, reach, rays=16):
    """True when a point sits in a counter: nearly every ray from it meets the shape (field < 0) within reach."""
    hits = 0
    steps = np.linspace(0.0, reach, 48)
    for a in np.linspace(0.0, 2 * np.pi, rays, endpoint=False):
        v = sample(field, x + np.cos(a) * steps, y + np.sin(a) * steps)
        hits += bool((v < 0).any())
    return hits >= rays - 2


def knob_sites(g, sdf, spacing_em=0.30, seed=7, avoid=None):
    """Points on the outline with room outside them for a knob: [(x, y, nx, ny, scale)] with n the outward normal.
    avoid: optional signed distance of parts that get no knob (a site closer than 0.03 em to it is skipped)."""
    em = g.em
    rng = np.random.default_rng(seed)
    gy, gx = np.gradient(sdf)
    band = np.abs(sdf) < 0.6
    ys, xs = np.nonzero(band[::2, ::2])
    ys, xs = ys * 2, xs * 2
    order = rng.permutation(len(xs))
    chosen = []
    spacing = spacing_em * em
    reach_len = 0.14 * em
    ts = np.linspace(0.03 * em, reach_len, 12)
    for i in order:
        x, y = float(xs[i]), float(ys[i])
        if chosen:
            c = np.array([(p[0], p[1]) for p in chosen])
            if np.min((c[:, 0] - x) ** 2 + (c[:, 1] - y) ** 2) < spacing * spacing:
                continue
        if avoid is not None and avoid[ys[i], xs[i]] < 0.03 * em:
            continue
        nx, ny = float(gx[ys[i], xs[i]]), float(gy[ys[i], xs[i]])
        ln = np.hypot(nx, ny)
        if ln < 1e-3:
            continue
        nx, ny = nx / ln, ny / ln
        # Room: moving out along the normal, the distance to every front shape must keep growing nearly as fast, and
        # the thread must stay clear.
        px, py = x + nx * ts, y + ny * ts
        if np.any(sample(sdf, px, py) < 0.75 * ts):
            continue
        if np.any(sample(g.sdf_thread, px, py) < 0.06 * em):
            continue
        tip_x, tip_y = x + nx * 0.09 * em, y + ny * 0.09 * em
        if not (0.05 * em < tip_x < g.W - 0.05 * em and 0.05 * em < tip_y < g.H - 0.05 * em):
            continue
        if enclosed(sdf, tip_x, tip_y, 0.6 * em):
            continue
        chosen.append((x, y, nx, ny, 0.85 + 0.30 * rng.random()))
    return chosen


def knob_field(g, sites, length_em=0.060, ball_em=0.046, stalk_em=0.026):
    """Signed distance of the knobs (a short stalk and a ball at its tip, per site), 1e4 far from them."""
    em = g.em
    f = np.full((g.H, g.W), 1e4, np.float32)
    for x, y, nx, ny, s in sites:
        L, R, rs = length_em * em * s, ball_em * em * s, stalk_em * em * s
        a = np.array([x - nx * 0.03 * em, y - ny * 0.03 * em])
        b = np.array([x + nx * L, y + ny * L])
        pad = R + 0.04 * em
        x0, x1 = int(max(0, min(a[0], b[0]) - pad)), int(min(g.W, max(a[0], b[0]) + pad + 1))
        y0, y1 = int(max(0, min(a[1], b[1]) - pad)), int(min(g.H, max(a[1], b[1]) + pad + 1))
        sl = (slice(y0, y1), slice(x0, x1))
        X, Y = g.xx[sl], g.yy[sl]
        ab = b - a
        t = np.clip(((X - a[0]) * ab[0] + (Y - a[1]) * ab[1]) / max(float(ab @ ab), 1e-6), 0.0, 1.0)
        # The stalk swells toward the ball (a cone), so the knob reads as one drop of matter.
        cap = np.hypot(X - (a[0] + t * ab[0]), Y - (a[1] + t * ab[1])) - rs * (1.0 + 0.35 * t)
        ball = np.hypot(X - b[0], Y - b[1]) - R
        f[sl] = np.minimum(f[sl], smin(cap, ball, 0.016 * em))
    return f


def cell_sites(g, count=20, seed=19):
    """Small cells floating inside the strokes: [(x, y, r)], kept off the edges and apart from each other."""
    em = g.em
    rng = np.random.default_rng(seed)
    d = -g.sdf_letters
    ys, xs = np.nonzero(d[::4, ::4] > 0.050 * em)
    ys, xs = ys * 4, xs * 4
    out = []
    for i in rng.permutation(len(xs)):
        if len(out) >= count:
            break
        x, y = float(xs[i]), float(ys[i])
        room = float(d[ys[i], xs[i]])
        r = min(room - 0.018 * em, (0.022 + 0.020 * rng.random()) * em)
        if r < 0.018 * em:
            continue
        if any((x - p[0]) ** 2 + (y - p[1]) ** 2 < (r + p[2] + 0.15 * em) ** 2 for p in out):
            continue
        out.append((x, y, r))
    return out


def i_dots_sdf(g):
    """Signed distance (positive outside, rough inside) of the dots of the i letters: a knob on a dot would turn it
    into a tadpole, so they stay plain."""
    dots = np.zeros((g.H, g.W), bool)
    for i, (ch, _) in enumerate(g.glyphs):
        if ch != 'i':
            continue
        m = g.glyph_mask(i) > 0.5
        rows = np.nonzero(m.any(axis=1))[0]
        gaps = np.nonzero(np.diff(rows) > 1)[0]
        if len(gaps):
            m[rows[gaps[0]] + 1:] = False                      # keep the rows above the first gap: the dot
            dots |= m
    reach = int(0.06 * g.em)
    from sdf import edt
    return np.where(dots, -1.0, edt(dots, reach)).astype(np.float32)


def render_virus(g):
    W, H = g.W, g.H
    em = g.em
    img = np.zeros((H, W, 4), np.float32)
    violet = srgb_to_linear(hex_rgb(VIRUS_GLOW))

    # The body: letters and pearl with knobs on their outline, fused by a small fillet.
    sites = knob_sites(g, g.sdf_front, avoid=i_dots_sdf(g))
    knobs = knob_field(g, sites)
    body_sdf = smin(g.sdf_front, knobs, 0.030 * em).astype(np.float32)
    body = coverage(body_sdf)

    # Plum shadow and the membrane glow (violet wide, magenta tight).
    sh = blur(shift(np.maximum(body, coverage(g.sdf_thread)), int(0.02 * em), int(0.035 * em)), 0.03 * em) * 0.55
    img = over(img, premul(srgb_to_linear(hex_rgb('#0A0412')), sh))
    img = over(img, glow_layer(body, 0.10 * em, violet, 0.45))
    img = over(img, glow_layer(body, 0.025 * em, srgb_to_linear(hex_rgb('#FF3FB4')), 0.55))

    # Thread: a beaded acid-green strand (like a chain of particles), glossy.
    if g.thread_pts is not None:
        seg = np.sqrt(np.sum(np.diff(g.thread_pts, axis=0) ** 2, axis=1))
        beads = float(seg.sum()) / (0.105 * em)
        wave = 0.5 + 0.5 * np.cos(2 * np.pi * g.thread_s * beads)
        rad = g.thread_rad * (0.62 + 0.62 * np.sqrt(wave))
        tsdf = g.thread_d - rad
        tc = coverage(tsdf)
        q = np.clip(g.thread_d / rad, 0.0, 0.999)
        tn = np.stack([g.thread_nx * q / np.sqrt(1 - q * q) * 0.85, -g.thread_ny * q / np.sqrt(1 - q * q) * 0.85,
                       np.ones_like(q)], axis=-1)
        col = shade_liquid(ramp(np.clip(1.0 - 0.7 * q, 0, 1), STRAND), tn, np.sqrt(1 - q * q), lobes=2, gloss=1.0)
        occl = blur(shift(body, int(0.012 * em), int(0.022 * em)), 0.016 * em)
        col = col * (1.0 - 0.55 * occl)[..., None]
        img = over(img, glow_layer(tc, 0.02 * em, srgb_to_linear(hex_rgb('#8CFF2A')), 0.45))
        img = over(img, premul(col, tc))

    # Body color: violet membrane at the rim, hot magenta toward the heart; knobs turn pink toward their ball.
    d = np.maximum(-body_sdf, 0.0)
    half = 0.085 * em
    r = np.clip(d / half, 0.0, 1.0)
    n1 = value_noise((H, W), 0.06 * em, 71, octaves=3)
    heat = np.clip(r ** 0.8 * (0.85 + 0.30 * n1), 0.0, 1.0)
    col = ramp(heat, VIRUS_BODY)
    # Knobs: a magenta stalk (its own heart, not the letter's thin rim) turning pink toward the ball.
    out_of_letter = smoothstep(-0.004 * em, 0.012 * em, g.sdf_front)
    to_ball = smoothstep(0.02 * em, 0.07 * em, g.sdf_front)
    kcol = ramp(np.clip(0.50 + 0.45 * d / (0.025 * em), 0.0, 1.0), VIRUS_BODY)
    kcol = kcol * (1.0 - to_ball)[..., None] + srgb_to_linear(hex_rgb(VIRUS_KNOB)) * to_ball[..., None]
    col = col * (1.0 - out_of_letter)[..., None] + kcol * out_of_letter[..., None]
    # Faint filaments in the jelly.
    v = value_noise((H, W), 0.07 * em, 79, octaves=2)
    vein = (1.0 - smoothstep(0.0, 0.035, np.abs(v - 0.5))) * smoothstep(0.25, 0.7, r)
    col = col + vein[..., None] * srgb_to_linear(hex_rgb(VIRUS_MEMBRANE)) * 0.14
    # Membrane: a bright thin skin just inside the edge.
    mem = smoothstep(0.003 * em, 0.010 * em, d) * (1.0 - smoothstep(0.012 * em, 0.026 * em, d))
    col = col + mem[..., None] * srgb_to_linear(hex_rgb(VIRUS_MEMBRANE)) * 0.55
    hgt, hmax = height_of(g, body_sdf, bevel_em=0.058 - 0.030 * out_of_letter)
    n = normal_from_height(hgt)
    col = shade_liquid(col, n, np.clip(hgt / hmax, 0, 1), lobes=2, gloss=1.1)
    col = col + gloss_band(g, body_sdf)[..., None] * 0.50
    img = over(img, premul(col, body))

    # Cells inside the strokes: a lighter vesicle with a pink ring and a tiny highlight.
    for cx, cy, cr in cell_sites(g):
        sd, sl = disc_field(g, (cx, cy), cr, 0.02 * em)
        cov = coverage(sd)
        px = (g.xx[sl] - cx) / cr
        py = (g.yy[sl] - cy) / cr
        q = np.clip(np.sqrt(px * px + py * py), 0.0, 1.0)
        ring = smoothstep(0.62, 0.92, q)
        ccol = srgb_to_linear(hex_rgb('#FF7AD2')) * (0.55 + 0.6 * ring)[..., None]
        spot = np.exp(-((px + 0.35) ** 2 + (py + 0.38) ** 2) / (2 * 0.16 ** 2))
        nuc = 1.0 - smoothstep(0.26, 0.36, np.sqrt((px - 0.12) ** 2 + (py - 0.10) ** 2))
        ccol = ccol * (1.0 - 0.6 * nuc)[..., None] + nuc[..., None] * srgb_to_linear(hex_rgb('#7A1590')) * 0.6
        ccol = ccol + spot[..., None] * 0.9
        a = cov * np.clip(0.28 + 0.55 * ring + 0.6 * spot + 0.45 * nuc, 0.0, 1.0)
        img[sl] = over(img[sl], premul(ccol.astype(np.float32), a))
    return img
