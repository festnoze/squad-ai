// VirusComposite.hlsl - the Custom Function of VirusComposite.shadergraph (docs/CONTRACT.md 25.2, 25.5,
// docs/NEW_BIOMES_AIR_VIRUS.md 6.2), owned by the Virus biome.
// Its .meta carries the fixed GUID 71205c01f8a94e3b9d2c6a5b7e4f1a01: the graph references this file by that GUID.
//
// The Virus biome composite. Same inputs, globals and layering as LiquidComposite (one full-resolution pass over the
// static DomainArea quad, UV1 = world position w of the pixel), with a living tissue look instead of glossy paint:
// - Ground: a dark culture medium (_PIO_GroundColor, near black with a plum tint), soft mottling, faint marbling and a
//   few dim motes floating in it; light grey outside the arena past the yellow neon line (shared PIO_ArenaFrame). A
//   ground picture (PIO_GroundPicture) replaces the medium, the marbling and the motes. Every domain lights the medium
//   around it with a soft glow in its color.
// - Domain interior: packed cells in the player's color (animated cellular noise). Each cell has a glowing membrane, a
//   body shaded as a small dome lit from the upper left, a dark nucleus and a small highlight; a slow pulse travels
//   through the tissue (membranes brighten and thin as the wave passes).
// - Domain edge: the contour (narrow field t_j = 0.5) is a bright membrane. Budding cells swell out of it, divide in two
//   lobes that slide apart along the border and are absorbed again: round cells of 0.17 to 0.26 u radius whose centre is
//   projected on the contour (world distance and outward normal from the narrow field), sunk by a quarter of their
//   radius, so a bud is always a lobe of its own domain and never floats alone. The buds reach at most about 0.2 u past
//   the contour; the contour itself stays exact and is drawn as a membrane under them.
// - Fill (FillDuration 0.50 s, driven by _PIO_RevealTime): cells multiply. A captured area first shows a dark gel in
//   the owner's color; in it every cell swells from a dot to its full size, its membrane flashing, in the order the
//   fill wave revealed it. The age of a cell is read at its centre (one cell is young or grown as a whole, so nothing
//   follows the 0.125 u reveal cells) and limited by the age of the pixel itself (the advancing front never shows a
//   grown cell ahead of its centre); both ages are clamped before use.
// - Elimination (_PIO_PlayerFade): the tissue dries and flakes. Its colors turn to a pale dry husk, the membranes
//   become dark cracks that widen, then the cells flake away one by one (a threshold per cell) and the medium shows.
//   The domain keeps its shape until the end of the fade (VirusFx adds the falling flakes).
// - Pending pockets: flat diagonal strings of linked cells (a beaded stripe) in the owner's color over a dimmed ground:
//   no membrane mosaic, no buds, no pulse, so home stays the only tissue.
// - Actors (only where max a_i >= 0.003): k = argmax a_i, fA = a_k + t_k (same-color fusion). A thread is a filament
//   of linked cells: small cells cut it into segments, its outline swells at each cell and pinches at each membrane
//   (within 0.02 u of the contract width), pulses of light run along the chain, a soft glow surrounds it.
// - Biome traits (wave D-2, docs/BIOME_TRAITS.md 5 and 7, generic: any trait may run in this biome):
//   - Rim: with Propagation a domain may reach the border of the grid: the narrow field is limited by a straight edge
//     lying on the border, so the tissue ends there with its membrane.
//   - Scorched ground (ScorchedEarth): a sterilised patch, a pale dead crust with dark remains. The scorch level is the
//     G channel of the reveal fetch at the pixel: no extra fetch.
//   - Growth (Propagation, _PIO_GrowPulse): the buds of a growing domain swell larger and its rim glows brighter.
// - Biome mix (BiomeMixRenderer): a player whose _PIO_PlayerFade is 0 is not drawn at all (its field is removed before
//   the argmax), so this composite works as a guest picture (only its own players) and as the round (guests hidden).
// Parameters (VirusTheme.ShaderParams, _PIO_BiomeParams): x = cells per world unit, y = membrane glow level, z = bud
// size factor (1 = buds of 0.17 to 0.26 u radius, at most 1.1), w = pulse and animation rate. A zero entry takes the
// default below.
// Cost: every expensive layer runs in a coherent dynamic branch: the buds only in the band around a contour, the
// tissue only where it shows, the ground only where the tissue does not cover, the actors only where the actor field
// is not empty. No derivative and no implicit-LOD sample sits inside a dynamic branch (every fwidth, ddx and ddy is
// taken at the top, every fetch is LOD 0, every antialiasing width inside a branch is analytic, from the pixel size).
// Tiers (_PIO_Quality.z bicubic is 1 on High only, .y shadows is 1 on High and Medium):
// High = B-spline domain, 3 x 3 animated cells, nuclei and highlights, two layers of dividing buds, HDR rim (bloom);
// Medium = bilinear, 2 x 2 animated cells (same cell identities), nuclei and highlights, two layers of dividing buds;
// Low = 2 x 2 static cells, one layer of static buds, no nucleus, no highlight, no marbling, no motes.
// Fetch budget (Medium): domain field 1, reveal at the pixel 1 (age and scorch), reveal at the cell centre 1, pocket 1,
// actor 1 = 5, with or without actors (contract 12.2 item 4: at most 7 and 12). High uses B-spline domain fetches (4).
// Values above 1 feed the High-tier bloom (threshold 1.1); below High the membranes are capped in luminance so the
// retraction front stays the brightest moving thing (contract 25.5).
#ifndef PIO_VIRUS_COMPOSITE_INCLUDED
#define PIO_VIRUS_COMPOSITE_INCLUDED

#include "Assets/Resources/Shaders/LiquidCommon.hlsl"
#include "Assets/Resources/Shaders/CountryDistance.hlsl"

#define PIOV_ACTOR_MIN 0.003
#define PIOV_STRIPE_PERIOD 0.35        // u: pocket stripe period (contract 12.2)
#define PIOV_STRIPE_OPACITY 0.8
#define PIOV_CELL_FREQ 1.6             // tissue cells per world unit (default of _PIO_BiomeParams.x)
#define PIOV_BUD_FREQ 1.25             // bud slots per world unit along each axis (two layers on Medium and High)
#define PIOV_BUD_SCALE_MAX 1.1         // largest bud size factor that stays inside the 2 x 2 slots a pixel visits
#define PIOV_NARROW_SIGMA 0.176        // u: width of the narrow domain field across a straight edge (blur 1.28 cells
                                       // of 0.125 u and the B-spline upsample)
#define PIOV_FILL_AGE 0.6              // s: reveal ages are clamped to [0, this]; a cell is grown at this age
#define PIOV_THREAD_FREQ 4.2           // cells per world unit along a filament
#define PIOV_THREAD_SWELL 0.2          // field units, peak to peak: the filament outline swells and pinches by 0.02 u
#define PIOV_LDR_CAP 0.62              // linear luminance cap of the membranes below High (about sRGB luma 206)
#define PIOV_STERILE float3(0.075, 0.066, 0.078)   // linear: the pale dead crust of a sterilised patch

// Signed distance (world units, > 0 outside) to the border of the grid rectangle. No derivative.
float PIOV_GridBorder(float2 w)
{
    float2 halfR = _PIO_ArenaRect.zw * 0.5;
    float2 q = abs(w - (_PIO_ArenaRect.xy + halfR)) - halfR;
    return max(q.x, q.y);
}

// Logistic approximation of the standard normal CDF: the profile of a blurred straight edge.
float PIOV_EdgeProfile(float x)
{
    return 1.0 / (1.0 + exp(-1.702 * x));
}

float PIOV_Max4(float4 v)
{
    return max(max(v.x, v.y), max(v.z, v.w));
}

// One-hot mask of the largest channel (the first one on ties).
float4 PIOV_Argmax(float4 v)
{
    float m = PIOV_Max4(v);
    float4 e = step(m, v);
    e.y *= 1.0 - e.x;
    e.z *= saturate(1.0 - e.x - e.y);
    e.w *= saturate(1.0 - e.x - e.y - e.z);
    return e;
}

float3 PIOV_Color(float4 m)
{
    return m.x * _PIO_Colors[0].rgb + m.y * _PIO_Colors[1].rgb + m.z * _PIO_Colors[2].rgb + m.w * _PIO_Colors[3].rgb;
}

// The membrane tint of the player (VirusTheme.SecondaryColors, published per sim player).
float3 PIOV_Secondary(float4 m)
{
    return m.x * _PIO_SecondaryColors[0].rgb + m.y * _PIO_SecondaryColors[1].rgb
         + m.z * _PIO_SecondaryColors[2].rgb + m.w * _PIO_SecondaryColors[3].rgb;
}

// Keeps the hue of c and limits its linear luminance to cap.
float3 PIOV_CapLuminance(float3 c, float cap)
{
    float lum = dot(c, float3(0.2126, 0.7152, 0.0722));
    return c * min(1.0, cap / max(lum, 1e-4));
}

// Integer hash of a lattice point, in [0, 1).
float PIOV_Hash(float2 cell)
{
    uint2 q = (uint2)((int2)floor(cell) + 65536);
    uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u);
    h = h * 0x9E3779B1u;
    h ^= h >> 16;
    h *= 0x85EBCA6Bu;
    h ^= h >> 13;
    return (float)h * (1.0 / 4294967296.0);
}

float2 PIOV_Hash2(float2 cell)
{
    return float2(PIOV_Hash(cell), PIOV_Hash(cell + float2(113.0, 57.0)));
}

float PIOV_Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    float a = PIOV_Hash(i);
    float b = PIOV_Hash(i + float2(1.0, 0.0));
    float c = PIOV_Hash(i + float2(0.0, 1.0));
    float d = PIOV_Hash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Animated cellular noise over the 3 x 3 neighbourhood (High): (distance to the nearest centre, distance to the
// membrane, hash of the nearest cell), and the position of the nearest centre (the centre of the tissue cell), all in
// noise space. The membrane is the bisector of the two nearest centres, so its distance is exact and a membrane keeps
// the same width wherever two cells meet. The centres drift slowly.
float3 PIOV_Cells9(float2 p, float time, out float2 centre)
{
    float2 i = floor(p);
    float2 f = p - i;
    float f1 = 8.0;
    float f2 = 8.0;
    float id = 0.0;
    float2 best = float2(0.0, 0.0);
    float2 second = float2(1.0, 0.0);
    [unroll] for (int y = -1; y <= 1; y++)
    {
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 c = float2((float)x, (float)y);
            float2 h = PIOV_Hash2(i + c);
            float2 o = c + 0.5 + 0.36 * sin(time * 0.33 + 6.2831853 * h) - f;
            float d = dot(o, o);
            if (d < f1)
            {
                f2 = f1;
                second = best;
                f1 = d;
                id = h.x;
                best = o;
            }
            else if (d < f2)
            {
                f2 = d;
                second = o;
            }
        }
    }
    centre = p + best;
    return float3(sqrt(f1), (f2 - f1) / (2.0 * max(length(second - best), 1e-4)), id);
}

// The same cells over the 2 x 2 lattice cells whose centres surround p (Medium: 4 cells instead of 9). With centres
// kept within 0.33 of their lattice cell centre, F1 is always exact and every membrane lies inside the block (same
// hash, same cell identities as High).
float3 PIOV_Cells4(float2 p, float time, out float2 centre)
{
    float2 i = floor(p - 0.5);
    float2 f = p - i;
    float f1 = 8.0;
    float f2 = 8.0;
    float id = 0.0;
    float2 best = float2(0.0, 0.0);
    float2 second = float2(1.0, 0.0);
    [unroll] for (int y = 0; y <= 1; y++)
    {
        [unroll] for (int x = 0; x <= 1; x++)
        {
            float2 c = float2((float)x, (float)y);
            float2 h = PIOV_Hash2(i + c);
            float2 o = c + 0.5 + 0.33 * sin(time * 0.33 + 6.2831853 * h) - f;
            float d = dot(o, o);
            if (d < f1)
            {
                f2 = f1;
                second = best;
                f1 = d;
                id = h.x;
                best = o;
            }
            else if (d < f2)
            {
                f2 = d;
                second = o;
            }
        }
    }
    centre = p + best;
    return float3(sqrt(f1), (f2 - f1) / (2.0 * max(length(second - best), 1e-4)), id);
}

// Low, and the cells of a filament: the same 2 x 2 cellular look with static centres, one hash per lattice cell.
float3 PIOV_CellsStatic(float2 p, out float2 centre)
{
    float2 i = floor(p - 0.5);
    float2 f = p - i;
    float f1 = 8.0;
    float f2 = 8.0;
    float id = 0.0;
    float2 best = float2(0.0, 0.0);
    float2 second = float2(1.0, 0.0);
    [unroll] for (int y = 0; y <= 1; y++)
    {
        [unroll] for (int x = 0; x <= 1; x++)
        {
            float2 c = float2((float)x, (float)y);
            float hx = PIOV_Hash(i + c);
            float2 h = float2(hx, frac(hx * 61.73));
            float2 o = c + 0.5 + 0.33 * (2.0 * h - 1.0) - f;
            float d = dot(o, o);
            if (d < f1)
            {
                f2 = f1;
                second = best;
                f1 = d;
                id = hx;
                best = o;
            }
            else if (d < f2)
            {
                f2 = d;
                second = o;
            }
        }
    }
    centre = p + best;
    return float3(sqrt(f1), (f2 - f1) / (2.0 * max(length(second - best), 1e-4)), id);
}

// Cubic B-spline reconstruction from 4 bilinear taps (Sigg and Hadwiger). texel = (1/w, 1/h, w, h).
float4 PIOV_SampleBSpline(TEXTURE2D_PARAM(tex, smp), float2 uv, float4 texel)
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

// Exact signed distance of the rounded-square arena (< 0 inside), or of the country polygon.
float PIOV_ArenaSdf(float2 p)
{
    float r = _PIO_ArenaShape.y;
    float2 q = abs(p) - (_PIO_ArenaShape.x - r);
    return PIO_OptionalCountryDistance(p, length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r);
}

// Signed outward distance (world units, > 0 outside) of a point whose narrow field reads t, for a straight edge:
// t = Phi(-d / sigma). Inverse normal CDF by Abramowitz and Stegun 26.2.23 (|error| < 4.5e-4 in z).
float PIOV_EdgeDistance(float t)
{
    float p = clamp(min(t, 1.0 - t), 1e-7, 0.5);
    float s = sqrt(-2.0 * log(p));
    float z = s - (2.515517 + s * (0.802853 + s * 0.010328)) / (1.0 + s * (1.432788 + s * (0.189269 + s * 0.001308)));
    return (t < 0.5 ? z : -z) * PIOV_NARROW_SIGMA;
}

// One layer of budding cells (header). One bud slot per cell of a PIOV_BUD_FREQ lattice (salt picks the layer). The
// lattice point of a slot is projected on the contour with the distance d and the outward normal nOut of the pixel
// (first order: exact on a straight edge), so a bud always sits ON the border, sunk by a quarter of its radius: a
// round lobe of the domain, never a floating cell. Only lattice points within 0.16 to 0.26 u of the contour bud. A bud
// swells, divides in two lobes that slide apart ALONG the border, then is absorbed; the next cycle starts on another
// phase. Reach: a pixel covered by a bud is at most 0.16 + (0.25 + 0.8 + 1) x 0.203 x scale u from its lattice point,
// which stays below the 0.62 u a pixel sees of the 2 x 2 nearest slots for scale <= 1.1. animated = false (Low) keeps
// static, undivided buds. cover = coverage of the buds so far, k = distance to the centre of the nearest bud over its
// radius (1 on its edge). pix = world units per pixel. No derivative: usable inside a dynamic branch.
void PIOV_BudLayer(float2 w, float d, float2 nOut, float time, float scale, float pix, bool animated, float salt,
                   inout float cover, inout float k)
{
    float2 tangent = float2(-nOut.y, nOut.x);
    float2 p = w * PIOV_BUD_FREQ + salt * 0.5;
    float2 base = floor(p - 0.5);
    [unroll] for (int i = 0; i < 4; i++)
    {
        float2 cid = base + float2((float)(i & 1), (float)(i >> 1));
        float h = PIOV_Hash(cid + float2(7.0 + 41.0 * salt, 19.0 + 23.0 * salt));
        float h2 = frac(h * 61.73);
        float h3 = frac(h * 157.31);
        float u = animated ? frac(time * (0.14 + 0.1 * h2) + h3) : 0.4;
        float swell = smoothstep(0.0, 0.4, u);
        float split = smoothstep(0.5, 0.8, u);
        float absorbed = 1.0 - smoothstep(0.85, 1.0, u);
        float2 c = (cid + 0.5 + 0.22 * (2.0 * float2(h2, h3) - 1.0) - salt * 0.5) * (1.0 / PIOV_BUD_FREQ);
        float dc = d + dot(c - w, nOut);                   // distance of the lattice point to the contour
        float close = 1.0 - smoothstep(0.16, 0.26, abs(dc));
        float r = (0.17 + 0.09 * h) * lerp(1.0, 0.78, split) * swell * absorbed * close * scale;
        float2 foot = c - nOut * (dc + 0.25 * r);
        float2 side = tangent * (0.8 * r * split);
        float dist = min(length(w - foot - side), length(w - foot + side));
        cover = max(cover, saturate((r - dist) / pix + 0.5) * step(0.02, r));
        k = min(k, dist / max(r, 1e-4));
    }
}

// Scorched ground (ScorchedEarth, header): a sterilised patch over the medium g. level = the scorch level (DomainField
// fades it), pix = world units per pixel. No derivative: called inside the ground branch.
float3 PIOV_Sterile(float3 g, float level, float2 w, float pix)
{
    float rag = PIOV_Noise(w * 2.1 + float2(5.0, 1.0)) * 0.6 + PIOV_Noise(w * 5.7 + float2(-2.0, 9.0)) * 0.4;
    float edge = level - 0.5 + 0.45 * (rag - 0.5);
    float cover = saturate(edge / max(0.08, 2.0 * pix) + 0.5);
    float mottle = PIOV_Noise(w * 1.3 + float2(41.0, 3.0));
    float fine = PIOV_Noise(w * 17.0 + float2(3.0, 7.0));
    float3 crust = PIOV_STERILE * (0.7 + 0.5 * mottle) * (0.9 + 0.2 * fine);
    // Dark remains of dead cells: one candidate per cell of a 0.38 u lattice.
    float2 cellP = w * 2.6;
    float2 cid = floor(cellP);
    float h = PIOV_Hash(cid + float2(17.0, 3.0));
    float2 ctr = cid + 0.25 + 0.5 * float2(h, frac(h * 47.13));
    float dist = length(cellP - ctr);
    float speck = saturate(1.0 - dist / (0.12 + 0.1 * h)) * step(0.6, h) * cover;
    float3 c = lerp(g, crust, cover);
    return c * (1.0 - 0.5 * speck);
}

void PIO_VirusCompositeSG_float(float4 VertexColor, float2 UV1, out float3 BaseColor, out float Alpha)
{
    float2 w = UV1;
    // World units per pixel, taken here, outside every dynamic branch: the branches below get analytic AA widths.
    float pix = max(max(fwidth(w.x), fwidth(w.y)), 1e-5);
    float time = _PIO_Time.x;
    bool bicubic = _PIO_Quality.z > 0.5;       // High
    bool rich = _PIO_Quality.y > 0.5;          // Medium and High
    float actorScale = max(_PIO_ActorScale, 1e-4);
    // VirusTheme.ShaderParams (header); a zero entry takes the default.
    float4 params = _PIO_BiomeParams;
    float cellFreq = params.x > 0.1 ? params.x : PIOV_CELL_FREQ;
    float glowLevel = params.y > 0.01 ? params.y : 1.0;
    float budScale = params.z > 0.01 ? min(params.z, PIOV_BUD_SCALE_MAX) : 1.0;
    float rate = params.w > 0.01 ? params.w : 1.0;
    float animTime = time * rate;

    // ---- Domain field (narrow): owner, contour, contact of two domains --------------------------------------------
    float2 uvT = (w - _PIO_ArenaRect.xy) / _PIO_ArenaRect.zw;
    float4 tRaw;
    [branch] if (bicubic)
    {
        tRaw = PIOV_SampleBSpline(TEXTURE2D_ARGS(_PIO_DomainField, sampler_PIO_DomainField), uvT, _PIO_DomainTexel);
    }
    else
    {
        tRaw = SAMPLE_TEXTURE2D_LOD(_PIO_DomainField, sampler_PIO_DomainField, uvT, 0);
    }
    // Rim (header): a domain that reaches the grid border ends there.
    float dB = PIOV_GridBorder(w);
    tRaw = min(tRaw, PIOV_EdgeProfile(-dB / PIO_WALL_SIGMA_NARROW));
    // A fading player keeps its full shape until the very end of the fade (the tissue dries and flakes instead); a
    // player at fade 0 (eliminated, or hidden by the biome mix) is not in the field at all.
    float4 fade = saturate(_PIO_PlayerFade);
    float4 t = tRaw * saturate(fade * 25.0);
    float4 mj = PIOV_Argmax(t);
    float tj = dot(t, mj);
    float fwTj = max(fwidth(tj), 1e-4);
    float cT = saturate((tj - 0.5) / fwTj + 0.5);
    // World distance to the contour (> 0 outside) and its outward normal, from the narrow field and its screen
    // derivatives (taken here, outside every dynamic branch). Both are only used in the band around the contour.
    float dN = PIOV_EdgeDistance(tj);
    float dxw = ddx(w.x);
    float dyw = ddy(w.y);
    float2 gN = float2(ddx(dN) / (abs(dxw) > 1e-7 ? dxw : 1e-7), ddy(dN) / (abs(dyw) > 1e-7 ? dyw : 1e-7));
    float gLen = length(gN);
    float2 nOut = gLen > 1e-4 ? gN / gLen : float2(0.0, 1.0);
    float normalOk = smoothstep(0.4, 0.8, gLen);        // about 1 along an edge, 0 where edges meet
    // Where two colors touch, blend the two strongest over about one pixel and draw a dark gap between them.
    float4 others = t * (1.0 - mj);
    float4 m2 = PIOV_Argmax(others);
    float t2 = dot(others, m2);
    float gap = tj - t2;
    float wj = 0.5 + 0.5 * saturate(gap / max(fwidth(gap), 1e-4));
    float3 colJ = lerp(PIOV_Color(m2), PIOV_Color(mj), wj);
    float3 secJ = lerp(PIOV_Secondary(m2), PIOV_Secondary(mj), wj);
    float fadeJ = dot(fade, mj);
    float aliveJ = fadeJ * fadeJ;
    float dry = 1.0 - fadeJ;                    // 0 alive, 1 at the end of the elimination
    float growJ = dot(_PIO_GrowPulse, mj);      // growth envelope (Propagation)

    // ---- Reveal at the pixel: the age of the fill (clamped) and the scorch level in G -------------------------------
    float2 revRG = SAMPLE_TEXTURE2D_LOD(_PIO_RevealTime, sampler_PIO_RevealTime, uvT, 0).rg;
    float agePixel = clamp(_PIO_Now - revRG.x, 0.0, PIOV_FILL_AGE);
    float scorch = revRG.y * saturate(0.5 - dB / pix);

    // ---- Pending pocket coverage (its derivative is taken here; the stripes are drawn below) ------------------------
    float4 pocket = SAMPLE_TEXTURE2D_LOD(_PIO_PocketMask, sampler_PIO_PocketMask, uvT, 0);
    float4 mp = PIOV_Argmax(pocket);
    float pm = dot(pocket, mp);
    float pocketCover = saturate((pm - 0.5) / max(fwidth(pm), 1e-4) + 0.5);

    // ---- Actor field (sampled here so fwidth(fA) stays outside the dynamic branch) ----------------------------------
    float2 uvA = (w - _PIO_ActorRect.xy) / _PIO_ActorRect.zw;
    float4 a = SAMPLE_TEXTURE2D_LOD(_PIO_ActorField, sampler_PIO_ActorField, uvA, 0) / actorScale;
    float maxA = PIOV_Max4(a);
    float4 mk = PIOV_Argmax(a);
    float ak = dot(a, mk);
    float tk = dot(t, mk);
    float fA = ak + tk;
    float fwA = max(fwidth(fA), 1e-4);

    // ---- Budding cells: round lobes sitting on the contour, in the band around it ------------------------------------
    float budCover = 0.0;
    float budK = 1.0;
    [branch] if (tj > 0.04 && tj < 0.7 && aliveJ > 0.0)
    {
        float budSize = min(budScale * (1.0 + 0.25 * growJ), PIOV_BUD_SCALE_MAX) * aliveJ * normalOk;
        PIOV_BudLayer(w, dN, nOut, animTime, budSize, pix, rich, 0.0, budCover, budK);
        [branch] if (rich)
        {
            PIOV_BudLayer(w, dN, nOut, animTime, budSize, pix, rich, 1.0, budCover, budK);
        }
    }
    float cover = max(cT, budCover);

    // The slow pulse: a wave travelling through the tissue (also the breathing of the rim and of the glow).
    float beatW = 0.5 + 0.5 * sin(animTime * 1.7 - dot(w, float2(0.9, 0.6)) * cellFreq);

    // ---- The tissue (only where it shows) -------------------------------------------------------------------------
    float3 surface = float3(0.0, 0.0, 0.0);
    float tissueCover = cover;
    [branch] if (cover > 0.0)
    {
        float2 pN = w * cellFreq;
        float2 centreN = pN;
        float3 cells = float3(1.0, 1.0, 0.0);
        [branch] if (bicubic)
        {
            cells = PIOV_Cells9(pN, animTime, centreN);
        }
        else if (rich)
        {
            cells = PIOV_Cells4(pN, animTime, centreN);
        }
        else
        {
            cells = PIOV_CellsStatic(pN, centreN);
        }
        float2 rel = pN - centreN;                       // from the centre of the cell, noise units
        float id = cells.z;
        float border = cells.y;                          // distance to the membrane between two cells, noise units
        float aaN = pix * cellFreq;                      // one pixel, noise units

        // Fill: the age of the cell, read at its centre and limited by the age of the pixel (header).
        float2 uvC = (centreN / cellFreq - _PIO_ArenaRect.xy) / _PIO_ArenaRect.zw;
        float revC = SAMPLE_TEXTURE2D_LOD(_PIO_RevealTime, sampler_PIO_RevealTime, uvC, 0).r;
        float ageCell = min(agePixel, clamp(_PIO_Now - revC, 0.0, PIOV_FILL_AGE));
        float born = saturate((ageCell - 0.12 * id) * (1.0 / 0.3));
        float grown = born * born * (3.0 - 2.0 * born);  // 0 = a dot in the gel, 1 = a full cell
        float young = 1.0 - smoothstep(0.85, 1.0, grown);
        float flash = 1.0 - smoothstep(0.15, PIOV_FILL_AGE, ageCell);

        // The pulse of this cell, and its membrane (brighter and thinner as the wave passes).
        float beat = 0.5 + 0.5 * sin(animTime * 1.7 - dot(centreN, float2(0.9, 0.6)) + id * 2.0);
        float memW = 0.018 + 0.014 * (1.0 - beat);
        float membrane = 1.0 - smoothstep(memW, memW + max(0.035, 2.0 * aaN), border);
        float3 memBase = colJ * 0.5 + secJ * 0.55;
        float3 memCol = memBase * (0.62 + 0.33 * beat) * glowLevel;
        float3 ringCol = memBase * glowLevel;
        float3 rimCol = memBase * ((bicubic ? 1.45 : 1.1) * (0.85 + 0.25 * beatW + 0.35 * growJ) * glowLevel);
        [flatten] if (!bicubic)
        {
            // No bloom below High: the membranes keep their hue under the brightness of the retraction front.
            memCol = PIOV_CapLuminance(memCol, PIOV_LDR_CAP);
            ringCol = PIOV_CapLuminance(ringCol, PIOV_LDR_CAP);
            rimCol = PIOV_CapLuminance(rimCol, PIOV_LDR_CAP);
        }

        // The body: a small dome lit from the upper left, a dark nucleus, a small highlight.
        float dome = saturate(1.0 - cells.x * 1.5);
        float lightSide = dot(rel, float2(-0.6, 0.8));
        float3 body = colJ * (0.66 + 0.14 * dome + 0.28 * lightSide + 0.08 * (id - 0.5));
        body *= lerp(0.8, 1.0, smoothstep(0.0, 0.15, border));         // a soft shade along the membrane: round cells
        [branch] if (rich)
        {
            float nucleus = 1.0 - smoothstep(0.13, 0.13 + max(0.05, 2.0 * aaN), length(rel - float2(0.05, -0.04)));
            body = lerp(body, colJ * 0.36, 0.75 * nucleus * step(0.3, id));
            float2 sp = rel - float2(-0.12, 0.16);
            body += secJ * (0.35 * exp(-dot(sp, sp) * 70.0));
        }
        float3 tissue = lerp(body, memCol, membrane * (1.0 - young));

        // A young cell: a disc that swells in the gel, inside a flashing membrane ring.
        float rDisc = 0.82 * grown;
        float aaDisc = max(0.05, 2.0 * aaN);
        float disc = 1.0 - smoothstep(rDisc - aaDisc, rDisc, cells.x);
        float ring = (1.0 - smoothstep(0.03, 0.03 + aaDisc, abs(cells.x - rDisc + 0.05))) * young * step(1e-3, grown);
        tissue = lerp(colJ * 0.26, tissue, lerp(1.0, disc, young));
        tissue = lerp(tissue, ringCol * (1.0 + (bicubic ? 0.5 : 0.15) * flash), ring);

        // The edge: the contour is a bright membrane; a bud is one plain cell with its own membrane.
        float inner = smoothstep(0.5, 0.62, tj);
        float budZone = budCover * (1.0 - smoothstep(0.42, 0.5, tj));
        float kk = saturate(budK);
        float3 budBody = colJ * (0.72 + 0.2 * (1.0 - kk * kk)) + secJ * (0.16 * (1.0 - kk));
        float3 surf = lerp(tissue, budBody, budZone);
        surf += colJ * ((1.0 - smoothstep(0.5, 0.95, tj)) * 0.12 * inner);
        float rimIn = 1.0 - smoothstep(0.5, 0.67, tj);
        float budRing = smoothstep(0.62, 0.9, kk);
        surf = lerp(surf, rimCol, lerp(rimIn, budRing, budZone));
        // The dark gap where two domains touch.
        float seam = (1.0 - smoothstep(0.0, 0.1, gap)) * smoothstep(0.22, 0.42, t2);
        surf *= 1.0 - 0.7 * seam;

        // Elimination: the tissue dries to a pale husk, its membranes crack open, then the cells flake away.
        [branch] if (dry > 0.0)
        {
            float dried = smoothstep(0.0, 0.4, dry);
            float3 husk = (colJ * 0.22 + float3(0.15, 0.125, 0.105)) * (0.75 + 0.5 * id);
            husk *= lerp(0.45, 1.0, smoothstep(0.0, 0.1, border));
            surf = lerp(surf, husk, dried);
            float crackW = 0.16 * smoothstep(0.1, 0.9, dry);
            float cellMask = smoothstep(crackW, crackW + max(0.035, 2.0 * aaN), border + 0.01);
            cellMask = lerp(1.0, cellMask, smoothstep(0.0, 0.15, dry));
            float flakeAt = 0.3 + 0.55 * id;
            float gone = smoothstep(flakeAt, flakeAt + 0.08, dry);
            tissueCover = cover * cellMask * (1.0 - gone);
        }
        surface = surf;
    }

    // ---- Ground: the culture medium (only where the tissue does not cover) ------------------------------------------
    float3 ground = float3(0.0, 0.0, 0.0);
    [branch] if (tissueCover < 1.0)
    {
        float sd = PIOV_ArenaSdf(w);
        float mottle = PIOV_Noise(w * 0.55 + float2(31.0, 4.0));
        float fine = PIOV_Noise(w * 19.0) - 0.5;
        float3 inside = _PIO_GroundColor.rgb * (0.78 + 0.5 * mottle) * (1.0 + 0.16 * fine);
        [branch] if (rich && _PIO_GroundTexParams.x < 0.5)
        {
            // Faint marbling of the medium.
            float vein = 1.0 - abs(2.0 * PIOV_Noise(w * 0.75 + float2(7.3, -2.1)) - 1.0);
            vein *= vein;
            vein *= vein;
            inside += float3(0.02, 0.008, 0.024) * (vein * smoothstep(0.35, 0.75, mottle));
            // Motes floating in the medium: one candidate per cell of a 1.1 u lattice that drifts slowly upward.
            float2 moteP = w * 0.9 + float2(0.0, -time * 0.02);
            float2 moteCell = floor(moteP);
            float mh = PIOV_Hash(moteCell + float2(17.0, 3.0));
            float2 moteAt = moteCell + 0.3 + 0.4 * float2(mh, frac(mh * 47.13))
                          + 0.06 * float2(sin(time * 0.4 + mh * 30.0), cos(time * 0.33 + mh * 17.0));
            float md = length(moteP - moteAt) * (1.0 / 0.9);          // world units
            float mr = 0.035 + 0.05 * frac(mh * 91.7);
            float present = step(0.5, mh);
            float moteDisc = saturate((mr - md) / max(pix, 0.25 * mr) + 0.5) * present;
            float moteGlow = saturate(1.0 - md / (mr * 3.0)) * present;
            float breath = 0.6 + 0.4 * sin(time * (0.7 + 0.6 * mh) + mh * 40.0);
            inside += float3(0.085, 0.035, 0.095) * (breath * (moteDisc * 0.6 + moteGlow * moteGlow * 0.25));
        }
        // A ground picture (GroundPictures) replaces the medium; the rim shadow, the sterilised patches and the glow
        // of the domains stay.
        inside = PIO_GroundPicture(inside, w, pix);
        inside *= 1.0 - 0.35 * (1.0 - smoothstep(0.0, 1.4, -sd));
        [branch] if (scorch > 0.002)
        {
            inside = PIOV_Sterile(inside, scorch, w, pix);
        }
        ground = PIO_ArenaFrame(inside, sd, pix, time);         // flat light grey outside, yellow neon edge (shared)
        // The glow of the membranes on the medium around a domain; it swells a little while the domain grows.
        float halo = saturate(tj * 2.0);
        halo *= sqrt(halo);
        ground += PIOV_Color(mj) * (halo * (1.0 - cover) * (0.18 + 0.05 * beatW + 0.14 * growJ) * aliveJ * glowLevel);
    }
    float3 color = lerp(ground, surface, tissueCover);

    // ---- Pending pockets: flat strings of linked cells over a dimmed ground (mp and pocketCover come from above) -----
    {
        float across = (w.x + w.y) * (0.70710678 / PIOV_STRIPE_PERIOD) - time * 0.22;
        float along = (w.x - w.y) * (0.70710678 / PIOV_STRIPE_PERIOD);
        float beadW = 0.19 + 0.09 * cos(along * 6.2831853);
        float aaStripe = max(1.41421356 * pix / PIOV_STRIPE_PERIOD, 1e-4);
        float stripe = saturate((beadW - abs(frac(across) - 0.5)) / aaStripe + 0.5);
        float3 pc = PIOV_Color(mp);
        float3 ps = PIOV_Secondary(mp);
        float glimmer = 0.88 + 0.12 * sin(time * 2.3 + along * 1.7);
        color = lerp(color, color * 0.6 + pc * 0.06, 0.55 * pocketCover);
        color = lerp(color, (pc * 0.92 + ps * 0.12) * glimmer, PIOV_STRIPE_OPACITY * stripe * pocketCover);
    }

    // ---- Actors: filaments of linked cells ----------------------------------------------------------------------------
    [branch] if (maxA >= PIOV_ACTOR_MIN)
    {
        float3 colK = PIOV_Color(mk);
        float3 secK = PIOV_Secondary(mk);
        float own = smoothstep(0.35, 0.85, tk);                   // lying on its own domain: it merges
        float2 chainAt;
        float3 chain = PIOV_CellsStatic(w * PIOV_THREAD_FREQ, chainAt);
        float aaChain = pix * PIOV_THREAD_FREQ;
        // The outline swells at each cell and pinches at each membrane (PIOV_THREAD_SWELL: within 0.02 u).
        float swell = 0.5 - smoothstep(0.0, 0.45, chain.x);
        float fB = fA + PIOV_THREAD_SWELL * swell * (1.0 - own);
        float cA = saturate((fB - 0.5) / (fwA + 2.0 * pix) + 0.5);
        float wall = 1.0 - smoothstep(0.015, 0.015 + max(0.05, 2.0 * aaChain), chain.y);
        float core = saturate((fA - 0.78) * (1.0 / 0.3));         // toward the middle of the filament
        float beatK = 0.5 + 0.5 * sin(animTime * 5.0 - dot(chainAt, float2(1.7, 1.3)));
        float3 bodyK = colK * (0.74 + 0.22 * core) + secK * (0.1 * core);
        float3 memK = (colK * 0.5 + secK * 0.55) * ((0.8 + 0.3 * beatK) * glowLevel);
        float3 skinK = memK * (bicubic ? 1.3 : 1.05);
        [flatten] if (!bicubic)
        {
            memK = PIOV_CapLuminance(memK, PIOV_LDR_CAP);
            skinK = PIOV_CapLuminance(skinK, PIOV_LDR_CAP);
        }
        float3 filament = lerp(bodyK, memK, 0.85 * wall);
        float nucleusK = (1.0 - smoothstep(0.08, 0.08 + max(0.08, 2.0 * aaChain), chain.x)) * core;
        filament = lerp(filament, colK * 0.4, 0.6 * nucleusK);
        float skin = 1.0 - smoothstep(0.5, 0.72, fB);
        filament = lerp(filament, skinK, skin);
        // A faint leftover of the actor field (a thread just absorbed by a fill) fades out instead of drawing specks.
        float actorA = cA * (1.0 - own) * smoothstep(PIOV_ACTOR_MIN, 0.04, maxA);
        color = lerp(color, filament, actorA);
        // A soft glow outside the visible body (fainter over its own domain).
        float glow = smoothstep(0.06, 0.5, ak) * (1.0 - actorA) * (1.0 - 0.7 * own);
        color += colK * (glow * 0.22 * glowLevel);
    }

    BaseColor = max(color, 0.0);
    Alpha = 1.0;
}

void PIO_VirusCompositeSG_half(half4 VertexColor, half2 UV1, out half3 BaseColor, out half Alpha)
{
    float3 baseColor;
    float alpha;
    PIO_VirusCompositeSG_float((float4)VertexColor, (float2)UV1, baseColor, alpha);
    BaseColor = (half3)baseColor;
    Alpha = (half)alpha;
}

#endif // PIO_VIRUS_COMPOSITE_INCLUDED
