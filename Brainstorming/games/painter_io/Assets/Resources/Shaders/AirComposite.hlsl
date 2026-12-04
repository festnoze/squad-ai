// AirComposite.hlsl - the Custom Function of AirComposite.shadergraph (docs/CONTRACT.md 25.2, 25.5,
// docs/NEW_BIOMES_AIR_VIRUS.md 6.2 and 6.3), owned by the air-look package.
// Its .meta carries the fixed GUID ba74c6db2f8b4b04a2f7bbbb7dfc75fa: the graph references this file by that GUID.
//
// The Air biome composite. Same inputs, globals and layering as LiquidComposite (one full-resolution pass over the
// static DomainArea quad, UV1 = world position w of the pixel), with a soft, non emissive look: banks of soap foam on a
// dusk sky (designer request 2026-12-04: the domain was a bank of cloud, it is now a tangle of soap bubbles). Nothing
// here goes above PIO_AIR_WHITE (linear 0.8, about sRGB 231): the biome has no bloom and the retraction front
// (AirOverlay shape 3, the gust) stays the brightest moving thing on screen during a chase (contract 25.5).
// - Ground: a deep dusk sky, dark and desaturated (_PIO_GroundColor with a broad slow mottle toward a lighter violet
//   afterglow, thin high streaks and a few faint stars on Medium and High), light grey outside the arena past the yellow
//   neon line (shared PIO_ArenaFrame). A ground picture (PIO_GroundPicture) replaces the procedural sky. Each bank of
//   foam lays a soft shadow and a faint tint of its color on the ground around it (what separates the layers).
// - Domain: j = argmax t_i, with t_i the narrow field times a fade that keeps the shape until the very end of an
//   elimination. d, the signed distance to the contour in world units, is the inverse normal CDF of t_j (the narrow
//   field is a Gaussian-blurred mask, sigma PIO_AIR_NARROW_SIGMA): the whole edge is laid out in world units.
//   - Interior: a foam of soap bubbles in the player's color (PIO_AirFoamLayer). Round bubbles of three sizes, laid
//     back to front (small ones on High only, medium, large), each on its own jittered lattice turned against the
//     others; a bubble veils the ones behind it. Each bubble is clear in its middle (the player's color), paler toward
//     its limb where the film looks thicker, with a thin pale film line along the limb, a window highlight up left
//     and a fainter bounce down right; the color between the bubbles is deeper. The foam drifts slowly as a whole and
//     each bubble wanders inside its cell.
//   - Edge: the bubbles scallop the body's edge (at most about 0.06 u around the true contour), loose small bubbles
//     leave the foam up to PIO_AIR_REACH (PIO_AirLooseBubbles, rarer farther out), and a thin iridescent soap film
//     line runs just inside the edge, with a faint iridescent sheen behind it.
// - Fill (FillDuration 0.45 s, driven by _PIO_RevealTime): the captured cells appear in order of distance from the
//   return point, so the soft contour itself is the front of the foam rolling in. The clamped reveal age only tints
//   what it reveals: fresh foam is paler and settles to the player's color within PIO_AIR_FILL_AGE, and a pale crest
//   rides just behind the advancing contour while the fill runs. The reveal is read with a small ragged jitter so the
//   boundary between fresh and settled foam does not trace the 0.125 u cells.
// - Elimination: while _PIO_PlayerFade drops the foam pales, its loose bubbles reach farther and holes open in it (a
//   noise threshold) until nothing is left; AirFx pops the bubble and lets a few puffs rise.
// - Pending pockets: flat diagonal bands of thin mist in the owner's color with a slight waver, no bubbles, no film
//   line: home stays the only bank with relief and a rim.
// - Actors (only where max a_i >= 0.003): k = argmax a_i, fA = a_k + t_k (same-color fusion: the ribbon leaves its own
//   bank and merges back into it). A thread is a ribbon of air current: a pale body in the player's color with
//   wavering strands that follow the thread (they are level lines of the field), a thin soft shadow along its sides,
//   and a string of small soap bubbles: one candidate per cell of a PIO_AIR_BUBBLE_CELL lattice, shown when its
//   centre lies in the core of the ribbon (one LOD 0 fetch of the actor field at that centre).
// - Biome traits (wave D-2 traits-fx, docs/BIOME_TRAITS.md 5 and 7, generic: any trait may run in this biome):
//   - Rim: a bank that reaches the border of the grid ends there (the narrow field and the contour distance are
//     limited by a straight edge lying on the border).
//   - Scorched ground (ScorchedEarth): a patch of stale grey smog. The scorch level is the G channel of the reveal
//     fetch: no extra fetch.
//   - Growth (Propagation, _PIO_GrowPulse): the loose bubbles of a growing bank reach a little farther and its edge is
//     a little paler while its ring creeps out; no crest (that stays the capture's).
//   - Inherited domain (KillInheritance): DomainField sweeps a fill wave in the killer's color over it, so the foam
//     rolls in over the domain the killer takes.
// - Biome mix (BiomeMixRenderer): a guest's picture is drawn with _PIO_PlayerFade zeroed for every other player, so a
//   hidden player contributes nothing here (no bank, no loose bubble, no shadow, no tint); the mix overlay copies the
//   picture up to about 0.33 u outside the contour, which is why the loose bubbles stay within PIO_AIR_REACH.
// Tunables (AirTheme.ShaderParams, published as _PIO_BiomeParams; an all-zero vector means the defaults below):
//   x = reach of the loose bubbles past the contour (u), y = strength of the iridescent film line and sheen (0..1),
//   z = strength of the thread bubbles (0..1), w = contrast of the foam (1 = as designed).
// Cost: every expensive layer runs in a coherent dynamic branch: the foam only within reach of a bank, the loose
// bubbles only in the edge band, the ground only where the foam does not fully cover, the procedural sky only without
// a ground picture, the actor path only near actors. No derivative and no implicit-LOD sample runs inside a dynamic branch
// (fwidth is taken at the top, every fetch in a branch is LOD 0).
// Tiers (_PIO_Quality.z bicubic is 1 on High only, .y shadows is 1 on High and Medium): High = B-spline domain, three
// layers of animated bubbles; Medium = bilinear, two layers of animated bubbles; Low = two layers of bubbles that
// stay in place, no streaks and no stars.
// Fetch budget (Medium): domain field 1, reveal 1 (age in R, scorch in G), pocket 1, actor 1 = 4 without actors; the
// actor path adds the bubble fetch (5). High uses a B-spline domain fetch (4 taps). The wide relief field is not read.
#ifndef PIO_AIR_COMPOSITE_INCLUDED
#define PIO_AIR_COMPOSITE_INCLUDED

#include "Assets/Resources/Shaders/LiquidCommon.hlsl"
#include "Assets/Resources/Shaders/CountryDistance.hlsl"

#define PIO_AIR_ACTOR_MIN 0.003
#define PIO_AIR_STRIPE_PERIOD 0.35     // u: pocket band period (contract 12.2)
#define PIO_AIR_STRIPE_OPACITY 0.6
#define PIO_AIR_NARROW_SIGMA 0.175     // u: sigma of the narrow field across a straight edge (1.4 mask texels)
#define PIO_AIR_WHITE 0.8              // the whitest anything of the composite gets (linear, about sRGB 231)
#define PIO_AIR_REACH 0.35             // u: default reach of the loose bubbles past the contour
#define PIO_AIR_BILLOW 0.10            // u: how far the bubbles move the body's edge (out by 55 %, in by 45 % of it)
#define PIO_AIR_EDGE_SOFT 0.045        // u: softness of the body's edge (at least 1.5 pixels)
// The three layers of the foam (PIO_AirFoamLayer): cell size (u), smallest and largest radius (cells), line weight.
#define PIO_AIR_FOAM_LARGE float4(0.60, 0.40, 0.62, 1.0)
#define PIO_AIR_FOAM_MEDIUM float4(0.31, 0.38, 0.60, 0.9)
#define PIO_AIR_FOAM_SMALL float4(0.165, 0.34, 0.56, 0.8)
#define PIO_AIR_FOAM_JITTER 0.24       // a bubble's centre stays this close to its cell centre (see PIO_AirFoamLayer)
#define PIO_AIR_FOAM_VEIL 0.6          // how much a bubble hides of the bubbles behind it
#define PIO_AIR_LOOSE_CELL 0.21        // u: one loose bubble candidate per cell of this lattice, past the edge
#define PIO_AIR_RIM_INSET 0.02         // u: the film line sits this far inside the body's edge
#define PIO_AIR_RIM_HALF 0.016         // u: half width of the film line (at least 0.6 pixel)
#define PIO_AIR_FILL_AGE 0.6           // s: reveal ages are clamped to [0, this]; fresh foam has settled at this age
#define PIO_AIR_JITTER 0.06            // u: ragged reveal sampling
#define PIO_AIR_BUBBLE_CELL 0.27       // u: one thread bubble candidate per cell of this lattice
#define PIO_AIR_SMOG float3(0.060, 0.058, 0.066)   // linear grey of the stale smog (scorched ground)

// Wave D-2 rim (header): signed distance (world units, > 0 outside) to the border of the grid rectangle. No derivative.
float PIO_AirGridBorder(float2 w)
{
    float2 halfR = _PIO_ArenaRect.zw * 0.5;
    float2 q = abs(w - (_PIO_ArenaRect.xy + halfR)) - halfR;
    return max(q.x, q.y);
}

// Logistic approximation of the standard normal CDF: the profile of a blurred straight edge.
float PIO_AirEdgeProfile(float x)
{
    return 1.0 / (1.0 + exp(-1.702 * x));
}

float PIO_AirMax4(float4 v)
{
    return max(max(v.x, v.y), max(v.z, v.w));
}

// One-hot mask of the largest channel (the first one on ties).
float4 PIO_AirArgmax(float4 v)
{
    float m = PIO_AirMax4(v);
    float4 e = step(m, v);
    e.y *= 1.0 - e.x;
    e.z *= saturate(1.0 - e.x - e.y);
    e.w *= saturate(1.0 - e.x - e.y - e.z);
    return e;
}

float3 PIO_AirColor(float4 m)
{
    return m.x * _PIO_Colors[0].rgb + m.y * _PIO_Colors[1].rgb + m.z * _PIO_Colors[2].rgb + m.w * _PIO_Colors[3].rgb;
}

// The pale, lit color of the player's mist (AirTheme.SecondaryColors, published per sim player).
float3 PIO_AirSecondary(float4 m)
{
    return m.x * _PIO_SecondaryColors[0].rgb + m.y * _PIO_SecondaryColors[1].rgb
         + m.z * _PIO_SecondaryColors[2].rgb + m.w * _PIO_SecondaryColors[3].rgb;
}

// Integer hash of a lattice point, in [0, 1).
float PIO_AirHash(float2 cell)
{
    uint2 q = (uint2)((int2)floor(cell) + 65536);
    uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u);
    h = h * 0x9E3779B1u;
    h ^= h >> 16;
    h *= 0x85EBCA6Bu;
    h ^= h >> 13;
    return (float)h * (1.0 / 4294967296.0);
}

float2 PIO_AirHash2(float2 cell)
{
    return float2(PIO_AirHash(cell), PIO_AirHash(cell + float2(113.0, 57.0)));
}

float PIO_AirNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    float a = PIO_AirHash(i);
    float b = PIO_AirHash(i + float2(1.0, 0.0));
    float c = PIO_AirHash(i + float2(0.0, 1.0));
    float d = PIO_AirHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Soap film colors: a smooth rainbow of the phase u (one turn per unit), in [0, 1] per channel.
float3 PIO_AirIridescence(float u)
{
    return 0.5 + 0.5 * cos(6.2831853 * (u + float3(0.0, 0.33, 0.67)));
}

// Cubic B-spline reconstruction from 4 bilinear taps (Sigg and Hadwiger). texel = (1/w, 1/h, w, h).
float4 PIO_AirSampleBSpline(TEXTURE2D_PARAM(tex, smp), float2 uv, float4 texel)
{
    float2 st = uv * texel.zw - 0.5;
    float2 i = floor(st);
    float2 f = st - i;
    float2 f2 = f * f;
    float2 f3 = f2 * f;
    float2 w0 = (1.0 / 6.0) * (-f3 + 3.0 * f2 - 3.0 * f + 1.0);
    float2 w1 = (1.0 / 6.0) * (3.0 * f3 - 6.0 * f2 + 4.0);
    float2 w2 = (1.0 / 6.0) * (-3.0 * f3 + 3.0 * f2 + 3.0 * f + 1.0);
    float2 w3 = (1.0 / 6.0) * f3;
    float2 g0 = w0 + w1;
    float2 g1 = w2 + w3;
    float2 p0 = (i + 0.5 - 1.0 + w1 / g0) * texel.xy;
    float2 p1 = (i + 0.5 + 1.0 + w3 / g1) * texel.xy;
    float4 s00 = SAMPLE_TEXTURE2D_LOD(tex, smp, float2(p0.x, p0.y), 0);
    float4 s10 = SAMPLE_TEXTURE2D_LOD(tex, smp, float2(p1.x, p0.y), 0);
    float4 s01 = SAMPLE_TEXTURE2D_LOD(tex, smp, float2(p0.x, p1.y), 0);
    float4 s11 = SAMPLE_TEXTURE2D_LOD(tex, smp, float2(p1.x, p1.y), 0);
    return g0.y * (g0.x * s00 + g1.x * s10) + g1.y * (g0.x * s01 + g1.x * s11);
}

// Signed outward distance (world units, > 0 outside) of a point whose Gaussian-blurred edge field reads t, for a
// straight edge: t = Phi(-d / sigma). Inverse normal CDF by Abramowitz and Stegun 26.2.23 (|error| < 4.5e-4 in z).
// The result saturates at about 5.2 sigma (0.9 u for the narrow field), which reads as "far".
float PIO_AirEdgeDistance(float t, float sigma)
{
    float p = clamp(min(t, 1.0 - t), 1e-7, 0.5);
    float s = sqrt(-2.0 * log(p));
    float z = s - (2.515517 + s * (0.802853 + s * 0.010328)) / (1.0 + s * (1.432788 + s * (0.189269 + s * 0.001308)));
    return (t < 0.5 ? z : -z) * sigma;
}

// Exact signed distance of the rounded-square arena (< 0 inside).
float PIO_AirArenaSdf(float2 p)
{
    float r = _PIO_ArenaShape.y;
    float2 q = abs(p) - (_PIO_ArenaShape.x - r);
    return PIO_OptionalCountryDistance(p, length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r);
}

// One layer of the foam at p (world units): one soap bubble per cell of a square lattice, laid over the layers already
// in 'film' and 'shape' (the caller goes back to front). layer = (cell size in u, smallest radius, largest radius, both
// in cells, weight of the layer's lines). film: x = the film line along the limb of a bubble, y = its glints (a window
// highlight up left, a fainter bounce down right), z = the limb (the film looks thicker toward the rim of a bubble).
// shape: x = height of the dome (1 on a bubble's top, 0 between bubbles), y = 1 inside a bubble.
// A bubble's centre stays within PIO_AIR_FOAM_JITTER (0.24) of its cell centre and its radius is at most 0.62 cell, so
// every bubble that can cover p belongs to the 2 x 2 cells that surround it (any other centre is at least 0.76 cell
// away): no step where the block changes. A bubble veils what lies behind it (PIO_AIR_FOAM_VEIL), which keeps a tangle
// of bubbles readable; two bubbles of one layer that overlap both show. animated: the centres wander slowly inside
// their cells (else they are fixed). pix = world units per pixel (the lines and glints never get thinner than a
// pixel, they get fainter). No derivative, no fetch.
void PIO_AirFoamLayer(float2 p, float4 layer, float2 seed, float pix, float time, bool animated,
                      inout float3 film, inout float2 shape)
{
    float2 q = p * (1.0 / layer.x);
    float2 i = floor(q - 0.5);
    float2 f = q - i;
    float3 lf = float3(0.0, 0.0, 0.0);
    float2 ls = float2(0.0, 0.0);
    [unroll] for (int y = 0; y <= 1; y++)
    {
        [unroll] for (int x = 0; x <= 1; x++)
        {
            float2 c = float2((float)x, (float)y);
            float2 h = PIO_AirHash2(i + c + seed);
            float2 j = animated ? sin(time * float2(0.23, 0.19) + 6.2831853 * h) : (2.0 * h - 1.0);
            float2 o = (f - (c + 0.5 + PIO_AIR_FOAM_JITTER * j)) * layer.x;     // from the bubble's centre, u
            float r = lerp(layer.y, layer.z, frac(h.x * 37.7 + h.y * 11.3)) * layer.x;
            float dist = length(o);
            float s = r - dist;
            float disc = saturate(s / pix + 0.5);
            float lwN = 0.045 * r + 0.004;
            float lw = max(lwN, 0.6 * pix);
            float rimLine = saturate((lw - abs(s - lw)) / pix + 0.5) * min(1.0, lwN / lw + 0.35);
            float qn = saturate(dist / r);
            float limb = disc * qn * qn * qn;
            float dome = disc * sqrt(1.0 - qn * qn);
            float gr = max(0.17 * r, 0.7 * pix);
            float ge = 0.17 * r / gr;
            float2 gp = o - r * float2(-0.40, 0.44);
            float glint = exp(-dot(gp, gp) / (gr * gr)) * ge * ge;
            float br = max(0.08 * r, 0.7 * pix);
            float be = 0.08 * r / br;
            float2 bp = o - r * float2(0.46, -0.50);
            glint = max(glint, 0.55 * exp(-dot(bp, bp) / (br * br)) * be * be);
            lf = max(lf, layer.w * float3(rimLine, glint * disc, limb));
            ls = max(ls, float2(dome * (0.55 + 0.45 * layer.w), disc));
        }
    }
    film = max(film * (1.0 - PIO_AIR_FOAM_VEIL * ls.y), lf);
    shape = max(shape, ls);
}

// The loose bubbles that leave the foam past its edge: x = how much of the pixel they cover, y = their glint.
// h = 0 on the contour, 1 at the reach: the bubbles get rarer farther out. One candidate per cell of the
// PIO_AIR_LOOSE_CELL lattice, jittered by a quarter of a cell and bobbing slightly; a bubble is at most 0.43 cell
// wide, so the 2 x 2 cells that surround w hold every bubble that can cover it. No derivative, no fetch.
float2 PIO_AirLooseBubbles(float2 w, float h, float pix, float time)
{
    float2 q = w * (1.0 / PIO_AIR_LOOSE_CELL);
    float2 i = floor(q - 0.5);
    float2 f = q - i;
    float2 res = float2(0.0, 0.0);
    [unroll] for (int y = 0; y <= 1; y++)
    {
        [unroll] for (int x = 0; x <= 1; x++)
        {
            float2 c = float2((float)x, (float)y);
            float hb = PIO_AirHash(i + c + float2(31.0, 17.0));
            float2 jb = float2(frac(hb * 61.73), frac(hb * 127.1)) - 0.5;
            float2 bob = 0.07 * float2(sin(time * (0.9 + hb) + hb * 40.0), cos(time * (0.7 + hb) + hb * 23.0));
            float2 o = (f - (c + 0.5 + 0.5 * jb + bob)) * PIO_AIR_LOOSE_CELL;
            float r = 0.035 + 0.055 * frac(hb * 13.7);
            float s = r - length(o);
            float disc = saturate(s / pix + 0.5);
            float lw = max(0.010, 0.6 * pix);
            float rimLine = saturate((lw - abs(s - lw)) / pix + 0.5);
            float gr = max(0.24 * r, 0.7 * pix);
            float ge = 0.24 * r / gr;
            float2 gp = o - r * float2(-0.36, 0.42);
            float glint = exp(-dot(gp, gp) / (gr * gr)) * ge * ge * disc;
            float show = saturate((hb * 1.25 - h - 0.12) * 3.0) * (1.0 - h * h);
            res = max(res, show * float2(saturate(0.22 * disc + 0.85 * rimLine + glint), glint));
        }
    }
    return res;
}

// The nearest thread bubble candidate around w: xy = its centre (world), z = its radius (world), w = its hash.
// distR = the distance from w to that centre, in radii. One candidate per cell of the PIO_AIR_BUBBLE_CELL lattice,
// jittered by a quarter of a cell and bobbing slightly; a bubble is at most 0.32 cell wide, so the 2 x 2 cells that
// surround w hold every bubble that can cover it. No derivative, no fetch.
float4 PIO_AirNearestBubble(float2 w, float time, out float distR)
{
    float2 bp = w * (1.0 / PIO_AIR_BUBBLE_CELL);
    float2 bi = floor(bp - 0.5);
    float2 bf = bp - bi;
    float4 best = float4(w, 0.06, 0.0);
    float bestD = 8.0;
    [unroll] for (int y = 0; y <= 1; y++)
    {
        [unroll] for (int x = 0; x <= 1; x++)
        {
            float2 c = float2((float)x, (float)y);
            float hb = PIO_AirHash(bi + c + float2(31.0, 17.0));
            float2 jb = float2(frac(hb * 61.73), frac(hb * 127.1)) - 0.5;
            float2 bob = 0.06 * float2(sin(time * (1.1 + hb) + hb * 40.0), cos(time * (0.9 + hb) + hb * 23.0));
            float2 o = c + 0.5 + 0.5 * jb + bob - bf;
            float r = (0.05 + 0.035 * frac(hb * 13.7)) * (1.0 / PIO_AIR_BUBBLE_CELL);
            float dn = length(o) / r;
            if (dn < bestD)
            {
                bestD = dn;
                best = float4((bp + o) * PIO_AIR_BUBBLE_CELL, r * PIO_AIR_BUBBLE_CELL, hb);
            }
        }
    }
    distR = bestD;
    return best;
}

// The procedural dusk sky (no ground picture): _PIO_GroundColor with a broad slow mottle toward a lighter violet
// afterglow; on Medium and High, thin high streaks stretched along x and a few faint stars. pix = world units per
// pixel, taken by the caller: no derivative in here, usable inside dynamic branches.
float3 PIO_AirSky(float2 w, float time, float pix, bool rich)
{
    float3 g0 = _PIO_GroundColor.rgb;
    float3 g1 = g0 * float3(1.5, 1.22, 1.3);
    float mottle = PIO_AirNoise(w * 0.16 + float2(time * 0.006, 4.0));
    float3 sky = lerp(g0, g1, smoothstep(0.3, 0.85, mottle));
    [branch] if (rich)
    {
        float streak = PIO_AirNoise(float2(w.x * 0.22 + time * 0.012, w.y * 1.3 + 7.0)) * 0.6
                     + PIO_AirNoise(float2(w.x * 0.55 - time * 0.02, w.y * 3.1 - 3.0)) * 0.4;
        sky += g1 * (0.22 * smoothstep(0.55, 0.85, streak));
        // Stars: one candidate per cell of a 0.9 u lattice, about one in three lit, twinkling slowly. A star smaller
        // than a pixel keeps its energy instead of flickering.
        float2 sp = w * (1.0 / 0.9);
        float2 cid = floor(sp);
        float hs = PIO_AirHash(cid + float2(71.0, 9.0));
        float2 ctr = cid + 0.2 + 0.6 * float2(frac(hs * 53.17), frac(hs * 91.7));
        float dist = length(sp - ctr) * 0.9;
        float r = 0.018 + 0.016 * frac(hs * 17.3);
        float drawn = max(r, 0.6 * pix);
        float star = saturate((drawn - dist) / pix + 0.5) * (r * r) / (drawn * drawn) * step(0.68, hs);
        float twinkle = 0.7 + 0.3 * sin(time * (0.8 + 2.0 * hs) + hs * 40.0);
        sky += float3(0.55, 0.60, 0.75) * (0.30 * star * twinkle);
    }
    return sky;
}

// Wave D-2 scorched ground (header): a patch of stale grey smog over the ground g. level = the scorch level
// (DomainField fades it in and out), pix = world units per pixel. No derivative: called inside the ground branch.
float3 PIO_AirSmog(float3 g, float level, float2 w, float time, float pix)
{
    float rag = PIO_AirNoise(w * 2.1 + float2(5.0, 1.0)) * 0.6 + PIO_AirNoise(w * 5.7 + float2(-2.0, 9.0)) * 0.4;
    float edge = level - 0.5 + 0.45 * (rag - 0.5);
    float cover = saturate(edge / max(0.08, 2.0 * pix) + 0.5);
    float roll = PIO_AirNoise(w * 1.2 + float2(time * 0.05, 41.0));
    float3 smog = PIO_AIR_SMOG * (0.75 + 0.5 * roll);
    return lerp(g, smog, cover * (0.55 + 0.25 * roll));
}

void PIO_AirCompositeSG_float(float4 VertexColor, float2 UV1, out float3 BaseColor, out float Alpha)
{
    float2 w = UV1;
    // World units per pixel, taken here, outside every dynamic branch: the branches below get analytic AA widths.
    float pix = max(max(fwidth(w.x), fwidth(w.y)), 1e-5);
    float time = _PIO_Time.x;
    bool bicubic = _PIO_Quality.z > 0.5;       // High: B-spline domain, the layer of small bubbles
    bool rich = _PIO_Quality.y > 0.5;          // Medium and High: bubbles that wander, streaks, stars
    float actorScale = max(_PIO_ActorScale, 1e-4);
    // Tunables (header); an unset (all-zero) vector gives the defaults.
    float4 prm = dot(abs(_PIO_BiomeParams), float4(1.0, 1.0, 1.0, 1.0)) > 1e-5
               ? _PIO_BiomeParams : float4(PIO_AIR_REACH, 0.75, 1.0, 1.0);
    float reachBase = clamp(prm.x, 0.0, 0.5);
    float rimLevel = saturate(prm.y);
    float bubbleLevel = saturate(prm.z);
    float contrast = clamp(prm.w, 0.0, 2.0);

    // ---- Domain field (narrow): owner, contour distance, crease -----------------------------------------------------
    float2 uvT = (w - _PIO_ArenaRect.xy) / _PIO_ArenaRect.zw;
    float4 tRaw;
    [branch] if (bicubic)
    {
        tRaw = PIO_AirSampleBSpline(TEXTURE2D_ARGS(_PIO_DomainField, sampler_PIO_DomainField), uvT, _PIO_DomainTexel);
    }
    else
    {
        tRaw = SAMPLE_TEXTURE2D_LOD(_PIO_DomainField, sampler_PIO_DomainField, uvT, 0);
    }
    // Wave D-2 rim (header): a bank that reaches the grid border ends there.
    float dB = PIO_AirGridBorder(w);
    tRaw = min(tRaw, PIO_AirEdgeProfile(-dB / PIO_WALL_SIGMA_NARROW));
    // A fading player keeps its full shape until the very end of the fade (the foam thins out instead); a player whose
    // fade is zero (eliminated, or hidden by the biome mix) is not there at all.
    float4 fade = saturate(_PIO_PlayerFade);
    float4 t = tRaw * saturate(fade * 25.0);
    float4 mj = PIO_AirArgmax(t);
    float tj = dot(t, mj);
    float fadeJ = saturate(dot(fade, mj));
    float thin = 1.0 - fadeJ;
    // Crease: where two banks touch, blend the two strongest channels over about a pixel and draw a soft dark seam.
    float4 others = t * (1.0 - mj);
    float4 m2 = PIO_AirArgmax(others);
    float t2 = dot(others, m2);
    float gap = tj - t2;
    float wj = 0.5 + 0.5 * saturate(gap / max(fwidth(gap), 1e-4));
    float3 colJ = lerp(PIO_AirColor(m2), PIO_AirColor(mj), wj);
    float3 secJ = lerp(PIO_AirSecondary(m2), PIO_AirSecondary(mj), wj);
    // Wave D-2 growth (Propagation): the envelope of the bank under or nearest to the pixel.
    float growJ = saturate(dot(_PIO_GrowPulse, mj));
    // Signed distance to the contour (u, > 0 outside); at the grid border the border is the edge.
    float dN = max(PIO_AirEdgeDistance(tj, PIO_AIR_NARROW_SIGMA), dB);

    // ---- Reveal age (the fill) and scorch level: one fetch, read with a small ragged jitter -------------------------
    float2 jit = PIO_AIR_JITTER * float2(sin(w.y * 23.0 + time * 1.7), sin(w.x * 21.0 - time * 1.3));
    float2 revRG = SAMPLE_TEXTURE2D_LOD(_PIO_RevealTime, sampler_PIO_RevealTime, uvT + jit / _PIO_ArenaRect.zw, 0).rg;
    float ageC = clamp(_PIO_Now - revRG.x, 0.0, PIO_AIR_FILL_AGE);
    float gate = 1.0 - smoothstep(0.05, 0.45, ageC);                 // 1 while the foam is rolling in over this cell
    float fresh = 1.0 - smoothstep(0.10, PIO_AIR_FILL_AGE, ageC);    // fresh foam is paler, then settles
    float scorch = revRG.y * saturate(0.5 - dB / pix);

    // ---- Pending pocket coverage and bands (derivatives taken here, outside every dynamic branch) -------------------
    float4 pocket = SAMPLE_TEXTURE2D_LOD(_PIO_PocketMask, sampler_PIO_PocketMask, uvT, 0);
    float4 mp = PIO_AirArgmax(pocket);
    float pm = dot(pocket, mp);
    float pocketCover = saturate((pm - 0.5) / max(fwidth(pm), 1e-4) + 0.5);
    float sd2 = (w.x + w.y) * (0.70710678 / PIO_AIR_STRIPE_PERIOD) - time * 0.22 + 0.10 * sin((w.x - w.y) * 2.2 + time * 0.6);
    float stripe = saturate((0.25 - abs(frac(sd2) - 0.5)) / max(fwidth(sd2), 1e-4) + 0.5);

    // ---- Actor field (sampled here so fwidth(fA) stays outside the dynamic branch) ----------------------------------
    float2 uvA = (w - _PIO_ActorRect.xy) / _PIO_ActorRect.zw;
    float4 a = SAMPLE_TEXTURE2D_LOD(_PIO_ActorField, sampler_PIO_ActorField, uvA, 0) / actorScale;
    float maxA = PIO_AirMax4(a);
    float4 mk = PIO_AirArgmax(a);
    float ak = dot(a, mk);
    float tk = dot(t, mk);
    float fA = ak + tk;
    float fwA = max(fwidth(fA), 1e-4);

    // ---- The foam: bubbles, scalloped soft edge, loose bubbles, film line (only within reach of a bank) --------------
    // Capped below the distance PIO_AirEdgeDistance saturates at, so the bare sky far from any bank skips the branch.
    float reach = min(reachBase * (1.0 + 0.35 * growJ + 0.6 * thin), 0.7);
    float3 mist = float3(0.0, 0.0, 0.0);
    float cover = 0.0;
    [branch] if (dN < reach && fadeJ > 0.0)
    {
        // The bubbles, back to front: small (High only), medium, large. The whole foam drifts slowly; the three
        // lattices are turned against each other, so they never line up.
        float2 fp = w + time * float2(0.045, 0.018);
        float3 film = float3(0.0, 0.0, 0.0);
        float2 shape = float2(0.0, 0.0);
        [branch] if (bicubic)
        {
            PIO_AirFoamLayer(float2(0.5 * fp.x + 0.866 * fp.y - 5.1, 0.5 * fp.y - 0.866 * fp.x + 2.3), PIO_AIR_FOAM_SMALL,
                             float2(43.0, 15.0), pix, time * 1.5, true, film, shape);
        }
        PIO_AirFoamLayer(float2(0.866 * fp.x - 0.5 * fp.y + 3.7, 0.5 * fp.x + 0.866 * fp.y - 1.9), PIO_AIR_FOAM_MEDIUM,
                         float2(19.0, 7.0), pix, time * 1.2, rich, film, shape);
        PIO_AirFoamLayer(fp, PIO_AIR_FOAM_LARGE, float2(0.0, 0.0), pix, time, rich, film, shape);
        float hgt = shape.x;
        float limb = film.z;

        // The body: its edge is scalloped by the bubbles and soft (a soft edge is its own antialiasing).
        float dC = dN - (hgt - 0.45) * PIO_AIR_BILLOW * (1.0 + 0.5 * gate);
        float soft = max(PIO_AIR_EDGE_SOFT, 1.5 * pix);
        float body = saturate(0.5 - dC / soft);

        // Loose bubbles leave the foam past its edge, rarer toward the reach.
        float2 loose = float2(0.0, 0.0);
        [branch] if (dN > -0.08 && reach > 1e-3)
        {
            loose = PIO_AirLooseBubbles(w, saturate(dN / reach), pix, time);
        }

        // Elimination: holes open in the foam until nothing is left.
        float alive = 1.0;
        [branch] if (thin > 0.0)
        {
            alive = saturate((fadeJ * 1.35 - 0.6 * PIO_AirNoise(w * 1.7 + float2(13.0, time * 0.2))) * 4.0);
        }
        cover = (1.0 - (1.0 - body) * (1.0 - loose.x)) * alive;

        // Colors: deep between the bubbles, the player's color inside a bubble, paler toward its limb where the film
        // looks thicker, a pale film line along the limb and white glints.
        float3 iri = PIO_AirIridescence(dot(w, float2(0.23, 0.17)) + 0.9 * limb + 0.35 * hgt + time * 0.06);
        float3 deep = colJ * (1.0 - 0.34 * contrast);
        float3 pale = lerp(colJ, secJ, 0.75);
        float3 bodyCol = lerp(deep, lerp(colJ, pale, saturate((0.04 + 0.36 * limb) * contrast)), shape.y);
        bodyCol = lerp(bodyCol, lerp(bodyCol, iri, 0.5), 0.30 * rimLevel * limb);
        float3 filmCol = min(lerp(secJ, iri, 0.30 * rimLevel) * 0.95 + 0.06, PIO_AIR_WHITE);
        bodyCol = lerp(bodyCol, filmCol, saturate(0.78 * film.x));
        bodyCol = lerp(bodyCol, float3(PIO_AIR_WHITE, PIO_AIR_WHITE, PIO_AIR_WHITE), saturate(0.95 * film.y));
        // Paler foam toward the edge (a little more while the bank grows).
        float rimIn = saturate(1.0 + dC / 0.3);                  // 1 on the edge, 0 from 0.3 u inside
        bodyCol = lerp(bodyCol, pale, (0.14 + 0.2 * growJ) * rimIn * rimIn);
        // The fill: fresh foam is paler, and a pale crest rides just behind the advancing contour.
        float crestX = (dN + 0.16) * (1.0 / 0.12);
        float crest = gate * exp(-crestX * crestX);
        bodyCol = lerp(bodyCol, pale, saturate(0.30 * fresh + 0.55 * crest));
        // Two banks that touch: a soft dark seam, and no film line along a rival.
        float seam = (1.0 - smoothstep(0.0, 0.13, gap)) * smoothstep(0.22, 0.42, t2);
        bodyCol *= 1.0 - 0.4 * seam;
        float freeEdge = 1.0 - smoothstep(0.15, 0.4, t2);
        // The soap film of the whole bank: a faint iridescent sheen behind the edge and a thin iridescent line just
        // inside it.
        float sheenX = (dC + 0.09) * (1.0 / 0.07);
        float sheen = exp(-sheenX * sheenX);
        bodyCol = lerp(bodyCol, lerp(bodyCol, iri, 0.5), 0.35 * rimLevel * sheen * freeEdge);
        float rimHW = max(PIO_AIR_RIM_HALF, 0.6 * pix);
        float rimLine = saturate((rimHW - abs(dC + PIO_AIR_RIM_INSET)) / pix + 0.5);
        float3 rimCol = min(lerp(secJ, iri, 0.6) * 0.95 + 0.08, PIO_AIR_WHITE);
        bodyCol = lerp(bodyCol, rimCol, saturate(rimLevel * rimLine) * freeEdge);

        float3 looseCol = lerp(lerp(secJ, iri, 0.4), float3(PIO_AIR_WHITE, PIO_AIR_WHITE, PIO_AIR_WHITE), saturate(loose.y));
        mist = lerp(looseCol, bodyCol, body);
        mist = lerp(mist, pale * 0.9, 0.55 * thin);
        mist = min(mist, PIO_AIR_WHITE);
    }

    // ---- Ground: the dusk sky (only where the foam does not fully cover) --------------------------------------------
    float3 ground = float3(0.0, 0.0, 0.0);
    [branch] if (cover < 1.0)
    {
        float sd = PIO_AirArenaSdf(w);
        float3 inside = _PIO_GroundColor.rgb;
        [branch] if (_PIO_GroundTexParams.x < 0.5)
        {
            inside = PIO_AirSky(w, time, pix, rich);
        }
        // A ground picture (GroundPictures) replaces the procedural sky; the rim shadow, the smog and the shadow of
        // the banks stay.
        inside = PIO_GroundPicture(inside, w, pix);
        inside *= 1.0 - 0.35 * (1.0 - smoothstep(0.0, 1.4, -sd));
        // Wave D-2 scorched ground (header), in its own branch: no cost without a scorch.
        [branch] if (scorch > 0.002)
        {
            inside = PIO_AirSmog(inside, scorch, w, time, pix);
        }
        // Each bank lays a soft shadow and a faint tint of its color on the sky around it (the narrow field of the
        // visible players only: nothing around a player hidden by the biome mix).
        float nearT = smoothstep(0.015, 0.5, tj) * fadeJ;
        inside *= 1.0 - 0.30 * nearT;
        inside += colJ * (0.05 * nearT);
        ground = PIO_ArenaFrame(inside, sd, pix, time);         // flat light grey outside, yellow neon edge (shared)
    }
    float3 color = lerp(ground, mist, cover);

    // ---- Pending pockets: flat bands of thin mist, no bubbles, no film line -------------------------------------------
    float3 pocketCol = PIO_AirColor(mp);
    float3 bandCol = lerp(pocketCol, PIO_AirSecondary(mp), 0.3) * (0.92 + 0.06 * sin(time * 2.3 + (w.x - w.y) * 1.7));
    color = lerp(color, lerp(color, pocketCol, 0.35), 0.3 * pocketCover);
    color = lerp(color, bandCol, PIO_AIR_STRIPE_OPACITY * stripe * pocketCover);

    // ---- Actors: ribbons of air current carrying a string of small bubbles ------------------------------------------
    [branch] if (maxA >= PIO_AIR_ACTOR_MIN)
    {
        float3 colK = PIO_AirColor(mk);
        float3 secK = PIO_AirSecondary(mk);
        float cA = saturate((fA - 0.5) / fwA + 0.5);
        float onOwn = smoothstep(0.42, 0.85, tk);                     // lying on its own bank: it merges
        // A faint leftover of the actor field (a thread just absorbed by a spreading fill) fades out.
        float present = (1.0 - onOwn) * smoothstep(PIO_AIR_ACTOR_MIN, 0.04, maxA);
        // Strands: level lines of the field run along the thread; a moving noise makes them waver.
        float sn = PIO_AirNoise(w * 3.1 + float2(time * 0.9, -time * 0.6));
        float strand = 0.5 + 0.5 * cos((fA - 1.0) * 9.0 + 2.2 * (sn - 0.5));
        float3 ribbonBase = lerp(colK, secK, 0.30) * 0.92;
        float3 strandCol = min(lerp(colK, secK, 0.85) + 0.04, PIO_AIR_WHITE);
        float3 ribbon = lerp(ribbonBase, strandCol, 0.55 * strand * strand);
        // The bubbles: the nearest candidate, shown when its centre lies in the core of the ribbon.
        float distR;
        float4 bub = PIO_AirNearestBubble(w, time, distR);
        [branch] if (distR < 1.3 && bubbleLevel > 0.0 && bub.w > 0.2)
        {
            float aC = dot(SAMPLE_TEXTURE2D_LOD(_PIO_ActorField, sampler_PIO_ActorField,
                                                (bub.xy - _PIO_ActorRect.xy) / _PIO_ActorRect.zw, 0), mk) / actorScale;
            float show = smoothstep(0.80, 0.93, aC) * bubbleLevel;
            float2 po = w - bub.xy;
            float rw = length(po);
            float lw = max(0.012, 0.6 * pix);
            float disc = saturate((bub.z - rw) / pix + 0.5);
            float ring = saturate((lw - abs(rw - bub.z + lw)) / pix + 0.5);
            float glintR = max(0.26 * bub.z, 0.6 * pix);
            float glint = saturate((glintR - length(po - bub.z * float2(-0.36, 0.42))) / pix + 0.5);
            float3 film = PIO_AirIridescence(bub.w * 3.0 + rw / max(bub.z, 1e-3) * 0.6 + time * 0.25);
            float3 ringCol = min(lerp(secK, film, 0.5) + 0.10, PIO_AIR_WHITE);
            float3 bubCol = lerp(lerp(secK, ringCol, ring), float3(PIO_AIR_WHITE, PIO_AIR_WHITE, PIO_AIR_WHITE), glint);
            ribbon = lerp(ribbon, bubCol, show * saturate(0.30 * disc + 0.85 * ring + glint));
        }
        // A thin soft shadow along the sides of the ribbon separates it from what lies under it.
        color *= 1.0 - 0.22 * smoothstep(0.25, 0.5, fA) * saturate(ak * 8.0) * (1.0 - cA) * present;
        color = lerp(color, ribbon, 0.94 * cA * present);
    }

    BaseColor = max(color, 0.0);
    Alpha = 1.0;
}

void PIO_AirCompositeSG_half(half4 VertexColor, half2 UV1, out half3 BaseColor, out half Alpha)
{
    float3 baseColor;
    float alpha;
    PIO_AirCompositeSG_float((float4)VertexColor, (float2)UV1, baseColor, alpha);
    BaseColor = (half3)baseColor;
    Alpha = (half)alpha;
}

#endif // PIO_AIR_COMPOSITE_INCLUDED
