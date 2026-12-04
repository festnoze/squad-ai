// VirusOverlay.hlsl - the Custom Function of VirusOverlay.shadergraph (docs/CONTRACT.md 25.2, 25.5,
// docs/NEW_BIOMES_AIR_VIRUS.md 6.2), owned by the Virus biome.
// Its .meta carries the fixed GUID 71205f01a6b44c9dae5f8a2b3c4d5e05: VirusOverlay.shadergraph references this file by that GUID.
//
// The Virus biome's overlay shapes, with the SAME vertex data and shape ids as Overlay.hlsl (Actors/QuadBatch.cs
// AddOverlay): UV0.xy = local coordinate (the quad spans [-1, 1]^2), UV0.z = world units per local unit, UV1 = (shape id,
// a, b, c), UV2 = (cos, sin of the local frame, unused, lobes), vertex color = (linear rgb, opacity).
// Shared shapes, restyled as living matter (same parameters):
//   0 Ring    a = centerline radius, b = tube half width, c = glow strength. A ring of linked cells: a membrane tube
//             that swells at each of its twelve cells, a soft glow instead of a shadow.
//   1 Halo    a = radius of the glow peak, b = glow width. Soft glow in the vertex color.
//   2 Chevron a = arm half thickness, b = outline width, c = outline opacity. Flat fill (capped below white), dark plum
//             outline.
//   3 Glint   a = core size (unused), b = arm length, c = arm half width. THE ANTIBODY PULSE: a solid white disc over a
//             saturated pink halo with three knobbed arms 120 degrees apart (a Y), the brightest moving thing on screen
//             during a chase with or without bloom (contract 25.5); disc and halo are sized in world units.
//   4 Flash   a = ring radius, b = band half width, c = glow strength. A scalloped membrane ring pulse (cut flash).
//   5 Disc    a = radius. Flat antialiased disc.
// VirusFx shapes (Biomes/VirusFx.cs):
//  10 Spore   a = energy 0..1, b = unused, c = seed. A tiny round cell with a pale membrane, in the vertex color.
//  11 Pop     a = progress 0..1, b = unused, c = seed. A cell that bursts: its membrane ring expands, thins and breaks
//             into fragments while six droplets fly out.
//  12 Flake   a = seed, b = unused, c = unused. A flake of dried tissue: an irregular pale husk with a darker edge.
// Trait shapes (wave D-2 traits-fx, same ids and parameters as Overlay.hlsl, drawn by Actors/TraitFxView.cs), as
// living matter:
//  16 Streak  a wake of cytoplasm behind a cell running on its own tissue (Conduction).
//  17 Arc     a thin wavering tendril between a head and the exposed filament it could cut (ArcReach).
//  18 Aura    a crown of cilia around the cell, longer per speed level (KillSpeedBoost).
//  19 Film    a second membrane: a pale shell with a bright rim (KillShield).
//  20 Timer   a small membrane ring draining clockwise.
//  21 Shimmer pale beads running along a shielded filament (strip mesh).
// Every trait shape stays below sRGB luma 235 without bloom (the antibody pulse stays the brightest moving thing).
#ifndef PIO_VIRUS_OVERLAY_INCLUDED
#define PIO_VIRUS_OVERLAY_INCLUDED

#include "Assets/Resources/Shaders/LiquidCommon.hlsl"

#define PIOV_GLINT_DISC 0.11           // u: radius of the solid white disc of the antibody pulse (shape 3)
#define PIOV_GLINT_CORONA 0.16         // u: outer radius of the pale corona around the disc
#define PIOV_GLINT_HALO 0.45           // u: radius of its pink halo (fits the 0.5 u glint quad of the actors)
#define PIOV_GLINT_PINK float3(1.0, 0.12, 0.6)    // linear: the saturated pink of the halo (about #FF61CB)
#define PIOV_CHEVRON_MAX 0.8           // chevron fill cap, linear (sRGB luma about 231: never reads as white)
#define PIOV_OV_PLUM float3(0.012, 0.006, 0.016)  // linear: the dark plum of outlines and tracks
#define PIOV_OV_HUSK float3(0.15, 0.125, 0.105)   // linear: the pale tan of dried tissue
// Wave D-2 trait shapes as living matter: the pale membrane tint of their cores, below sRGB luma 235.
#define PIOV_TRAIT_PALE float3(0.80, 0.62, 0.78)

float PIOV_OvHash(float2 cell)
{
    uint2 q = (uint2)((int2)floor(cell) + 65536);
    uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u);
    h = h * 0x9E3779B1u;
    h ^= h >> 16;
    h *= 0x85EBCA6Bu;
    h ^= h >> 13;
    return (float)h * (1.0 / 4294967296.0);
}

float PIOV_OvNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    float a = PIOV_OvHash(i);
    float b = PIOV_OvHash(i + float2(1.0, 0.0));
    float c = PIOV_OvHash(i + float2(0.0, 1.0));
    float d = PIOV_OvHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float PIOV_OvSegmentDistance(float2 p, float2 a, float2 b)
{
    float2 ab = b - a;
    float t = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-8));
    return length(p - (a + ab * t));
}

float PIOV_OvSq(float x)
{
    return x * x;
}

// Wave D-2 trait shapes (16 - 21) of the virus biome (header). Returns (rgb, alpha before opacity). aa = one pixel in
// local units, taken by the caller: no derivative in here.
float4 PIOV_OverlayTrait(float shape, float2 q, float4 uv0, float4 p, float2 cs, float3 albedo, float aa)
{
    float time = _PIO_Time.x;
    float unitsPerLocal = max(uv0.z, 1e-4);
    float rho = length(q);
    float3 cell = min(albedo * 1.1, float3(1.0, 1.0, 1.0));
    float3 color = cell;
    float alpha = 0.0;
    if (shape < 16.5)
    {
        // Streak: a wake of cytoplasm thrown back from the cell, beaded, denser near the pearl.
        float k = saturate(p.y);
        float u = q.x * 0.5 + 0.5;
        float n = PIOV_OvNoise(float2(q.x * 3.0 + time * 5.0 + p.w * 13.0, q.y * 2.2));
        float beads = 0.75 + 0.25 * cos(q.x * 14.0 + time * 7.0);
        float wv = (0.2 + 0.8 * pow(saturate(u), 0.8)) * beads * (0.8 + 0.4 * n);
        float body = saturate(1.0 - abs(q.y) / max(wv * 0.6, 1e-3)) * smoothstep(0.0, 0.4, u) * (1.0 - smoothstep(0.88, 1.0, u));
        float rimS = saturate(1.0 - body * 2.2) * step(1e-3, body);
        color = lerp(cell * 0.85, PIOV_TRAIT_PALE, saturate(0.7 * rimS + 0.25 * u));
        alpha = k * saturate(body * (1.6 + 0.5 * n));
    }
    else if (shape < 17.5)
    {
        // Arc: a thin tendril pinned at the head and at the filament, wavering slowly.
        float seed = p.y;
        float lx = q.x * (1.0 / 0.88);
        float halfX = unitsPerLocal * 0.88;
        float halfY = unitsPerLocal * max(p.z, 1e-3);
        float yw = q.y * halfY;
        float lc = clamp(lx, -1.0, 1.0);
        float pin = sqrt(saturate(1.0 - lc * lc));
        float path = ((PIOV_OvNoise(float2(lc * 2.2 + seed * 17.0, time * 2.3)) - 0.5)
                    + 0.5 * (PIOV_OvNoise(float2(lc * 5.5 - seed * 5.0, time * 3.7)) - 0.5)) * halfY * pin;
        float cw = max(p.w, 0.012);
        float dist = abs(yw - path);
        float core = exp(-dist * dist / (cw * cw));
        float glow = exp(-dist / (cw * 4.0));
        float ends = 1.0 - smoothstep(0.96, 1.04, abs(lx));
        float2 wq = float2(q.x * unitsPerLocal, yw);
        float contact = exp(-dot(wq - float2(halfX, 0.0), wq - float2(halfX, 0.0)) / 0.0036)
                      + exp(-dot(wq + float2(halfX, 0.0), wq + float2(halfX, 0.0)) / 0.0036);
        color = lerp(cell, PIOV_TRAIT_PALE, saturate(core * 1.3 + contact));
        alpha = saturate(saturate(core + 0.5 * glow) * ends + 0.8 * contact) * (1.0 - smoothstep(0.8, 1.0, abs(q.y)));
    }
    else if (shape < 18.5)
    {
        // Aura: a crown of cilia around the cell, waving, longer and brighter per level.
        float level = max(p.y, 0.0);
        float rim = max(p.z, 0.05);
        float ang = atan2(q.y, q.x);
        float reach = 0.1 + 0.07 * min(level, 3.0);
        float sway = 0.25 * sin(time * 5.0 + rho * 9.0);
        float cilia = 0.5 + 0.5 * cos((ang + sway) * 22.0);
        float hgt = (rho - rim) / max(reach, 1e-3);
        float hair = saturate((cilia * 1.2 - hgt) * 3.0) * step(rim * 0.85, rho) * (1.0 - smoothstep(0.85, 1.0, rho));
        float burst = saturate(p.w) * exp(-PIOV_OvSq((rho - rim - 0.35 * (1.0 - p.w)) / 0.08));
        color = lerp(cell * 0.9, PIOV_TRAIT_PALE, saturate(hair * 0.5 + burst));
        alpha = saturate(hair * (0.45 + 0.12 * min(level, 3.0)) + 0.7 * burst);
    }
    else if (shape < 19.5)
    {
        // Film: a second membrane, a pale shell with a bright rim and a faint veil inside.
        float r0 = max(p.y, 0.1);
        float2 world = float2(q.x * cs.x - q.y * cs.y, q.x * cs.y + q.y * cs.x);
        float n = PIOV_OvNoise(world * 5.0 + float2(time * 0.7, -time * 0.9));
        float rr = rho / (r0 * (1.0 + 0.03 * (n - 0.5)));
        float inside = saturate((1.0 - rr) * r0 / aa + 0.5);
        float rimG = pow(saturate(rr), 6.0);
        float lightAz = saturate(dot(world / max(rho, 1e-4), float2(-0.6, 0.8)));
        float window = exp(-PIOV_OvSq((rr - 0.74) / 0.1)) * smoothstep(0.7, 0.98, lightAz);
        float shimmer = 0.8 + 0.2 * saturate(p.z) * sin(time * 7.0 + n * 6.0);
        float pop = saturate(p.w);
        color = lerp(cell, PIOV_TRAIT_PALE, saturate(0.45 + 0.4 * rimG + window + pop));
        alpha = inside * saturate((0.07 + 0.05 * n) + 0.55 * rimG * shimmer + 0.6 * window + 0.5 * pop * rimG);
    }
    else if (shape < 20.5)
    {
        // Timer: a small membrane ring draining clockwise from 12 o'clock over a dark track.
        float r0 = p.y;
        float hw = max(p.z, 1e-3);
        float frac01 = saturate(p.w);
        float band = saturate((hw - abs(rho - r0)) / aa + 0.5);
        float a01 = frac(0.25 - atan2(q.y, q.x) / 6.2831853 + 1.0);
        float onArc = saturate((frac01 - a01) * 6.2831853 * r0 / aa + 0.5);
        float core = 1.0 - saturate(abs(rho - r0) / hw);
        color = lerp(PIOV_OV_PLUM * 2.5, lerp(cell, PIOV_TRAIT_PALE, 0.35 + core * 0.55), onArc);
        alpha = band * lerp(0.6, 1.0, onArc);
    }
    else
    {
        // Shimmer (strip): a pale sheath over the shielded filament with beads running along it toward the head.
        float k = saturate(p.y);
        float y = uv0.y;
        float s = uv0.w;
        float body = exp(-y * y * 2.5);
        float g = frac(s * (1.0 / 0.8) - time * 2.0);
        float bead = exp(-PIOV_OvSq((g - 0.5) / 0.16)) * exp(-y * y * 7.0);
        float sheath = exp(-PIOV_OvSq((abs(y) - 0.55) / 0.14)) * (0.6 + 0.4 * PIOV_OvNoise(float2(s * 3.0, time * 4.0)));
        color = lerp(cell, PIOV_TRAIT_PALE, saturate(0.35 + bead + 0.4 * sheath));
        alpha = k * saturate(0.16 * body + 0.4 * sheath + 0.9 * bead) * (1.0 - smoothstep(0.75, 1.0, abs(y)));
    }
    return float4(color, alpha);
}

void PIO_VirusOverlaySG_float(float4 VertexColor, float4 UV0, float4 UV1, float4 UV2, out float3 BaseColor, out float Alpha)
{
    float2 q = UV0.xy;
    float unitsPerLocal = max(UV0.z, 1e-4);
    float shape = UV1.x;
    float2 cs = UV2.xy;
    float csLength = length(cs);
    cs = csLength > 1e-5 ? cs / csLength : float2(1.0, 0.0);
    float opacity = saturate(VertexColor.a);
    float3 albedo = max(VertexColor.rgb, 0.0);
    float time = _PIO_Time.x;
    bool hdr = _PIO_Quality.z > 0.5;                      // High: the only tier with bloom

    float rho = length(q);
    float aa = max(fwidth(rho), 1e-5);
    // Every shape fades out before the quad border so no square edge can show.
    float border = saturate((1.0 - rho) / aa + 0.5);
    float3 pale = lerp(albedo, PIOV_TRAIT_PALE, 0.5);

    float3 color = albedo;
    float alpha = 0.0;

    if (shape > 15.5)
    {
        // Wave D-2 trait shapes (header).
        float4 trait = PIOV_OverlayTrait(shape, q, UV0, UV1, cs, albedo, aa);
        color = trait.rgb;
        alpha = trait.a;
    }
    else if (shape < 0.5)
    {
        // Ring of linked cells: a membrane tube that swells at each of its twelve cells, with a soft glow.
        float r0 = UV1.y;
        float w = max(UV1.z, 1e-4);
        float ang = atan2(q.y, q.x);
        float cells = 0.5 + 0.5 * cos(ang * 12.0 + time * 0.8);
        float hw = w * (0.78 + 0.32 * cells);
        float dr = rho - r0;
        float tube = saturate((hw - abs(dr)) / aa + 0.5);
        float core = 1.0 - saturate(abs(dr) / hw);
        // Bright membrane on the outside of the tube, a body tinted plum-pink inside, darker between two cells.
        float3 tubeCol = lerp(albedo, albedo * float3(0.82, 0.58, 0.78), core * core) * (0.82 + 0.18 * cells);
        // A narrow glow: the hole of the ring stays open (the shared views pass a tube of about 0.15 local units).
        float glowX = dr / (w * 2.0);
        float glow = saturate(UV1.w + 0.2) * 0.32 * exp(-glowX * glowX);
        float3 glowCol = albedo * float3(1.0, 0.6, 0.9);
        float outA = tube + glow * (1.0 - tube);
        color = outA > 1e-5 ? (tubeCol * tube + glowCol * glow * (1.0 - tube)) / outA : tubeCol;
        alpha = outA;
    }
    else if (shape < 1.5)
    {
        // Soft halo.
        float r0 = UV1.y;
        float w = max(UV1.z, 1e-4);
        float x = (rho - r0) / w;
        alpha = exp(-x * x) * saturate((1.0 - rho) * 4.0);
        color = albedo;
    }
    else if (shape < 2.5)
    {
        // Chevron pointing toward local +x, with a dark plum outline for contrast over bright tissue.
        float t = max(UV1.y, 1e-4);
        float ow = max(UV1.z, 0.0);
        float d = min(PIOV_OvSegmentDistance(q, float2(-0.26, 0.4), float2(0.45, 0.0)),
                      PIOV_OvSegmentDistance(q, float2(0.45, 0.0), float2(-0.26, -0.4)));
        float aq = aa;                                     // d and rho are both unit-gradient distances
        float fillA = saturate((t - d) / aq + 0.5);
        float lineA = saturate((t + ow - d) / aq + 0.5) * saturate(UV1.w);
        float3 fill = min(albedo * lerp(0.84, 1.0, saturate(0.5 + 0.6 * q.y)), PIOV_CHEVRON_MAX);
        float outA = fillA + lineA * (1.0 - fillA);
        color = outA > 1e-5 ? (fill * fillA + PIOV_OV_PLUM * lineA * (1.0 - fillA)) / outA : fill;
        alpha = outA;
    }
    else if (shape < 3.5)
    {
        // THE ANTIBODY PULSE (contract 25.5): the brightest moving thing on screen, with or without bloom. Sized in
        // world units through UV0.z (the actors package draws the front glint at a 0.5 u half size): a solid white disc
        // of radius PIOV_GLINT_DISC over a saturated pink halo (radius PIOV_GLINT_HALO, alpha 0.8 with a smooth
        // falloff) and three knobbed arms 120 degrees apart, a Y that turns with the quad. Without bloom (Medium and
        // Low) this LDR signature reads by itself; High keeps an HDR boost of the disc and the arms. The disc holds its
        // full alpha down to an opacity of 0.62 (the glint flicker and a fading burst dim the arms and the halo first).
        float len = min(max(UV1.z, 1e-4) * 2.0, 0.78);
        float armHW = max(UV1.w, 1e-4) * 1.15;
        float flick = 0.85 + 0.15 * sin(time * 53.0) * sin(time * 31.0 + 1.3);
        float rWorld = rho * unitsPerLocal;
        float aaWorld = max(aa * unitsPerLocal, 1e-4);
        float disc = saturate((PIOV_GLINT_DISC - rWorld) / aaWorld + 0.5);
        float corona = saturate((PIOV_GLINT_CORONA - rWorld) / aaWorld + 0.5);
        float haloA = 0.8 * (1.0 - smoothstep(0.18, PIOV_GLINT_HALO, rWorld));
        float2 tipA = float2(0.0, len);
        float2 tipB = float2(0.8660254 * len, -0.5 * len);
        float2 tipC = float2(-0.8660254 * len, -0.5 * len);
        float2 hub = float2(0.0, 0.0);
        float armD = min(min(PIOV_OvSegmentDistance(q, hub, tipA), PIOV_OvSegmentDistance(q, hub, tipB)),
                         PIOV_OvSegmentDistance(q, hub, tipC));
        float knobD = min(min(length(q - tipA), length(q - tipB)), length(q - tipC));
        float arms = max(saturate((armHW - armD) / aa + 0.5), saturate((armHW * 1.9 - knobD) / aa + 0.5));
        float armGlow = 0.5 * exp(-armD / (armHW * 2.5));
        float armsA = saturate(max(arms, armGlow) * flick) * saturate((1.0 - rho) * 3.0);
        float3 white = hdr ? float3(4.6, 4.0, 4.6) : float3(1.0, 1.0, 1.0);
        float3 armCol = hdr ? lerp(float3(2.0, 0.7, 1.6), float3(2.8, 2.2, 2.7), arms)
                            : lerp(float3(1.0, 0.45, 0.8), float3(1.0, 0.86, 0.97), arms);
        float3 haloCol = hdr ? PIOV_GLINT_PINK * 2.0 : PIOV_GLINT_PINK;
        float3 coronaCol = hdr ? float3(3.0, 2.2, 2.9) : float3(1.0, 0.86, 0.97);
        // Halo, arms over it (both dimmed by the opacity), then the corona and the disc on top.
        float layerA = haloA;
        float3 layerC = haloCol;
        float outA = armsA + layerA * (1.0 - armsA);
        layerC = outA > 1e-5 ? (armCol * armsA + layerC * layerA * (1.0 - armsA)) / outA : armCol;
        layerA = outA * opacity;
        float discA = max(disc, corona) * saturate(opacity * 1.6);
        float3 discC = lerp(coronaCol, white, disc);
        outA = discA + layerA * (1.0 - discA);
        color = outA > 1e-5 ? (discC * discA + layerC * layerA * (1.0 - discA)) / outA : discC;
        alpha = outA;
        opacity = 1.0;                                     // already applied per layer
    }
    else if (shape < 4.5)
    {
        // Membrane ring pulse: a scalloped band (fourteen cells) with a soft glow.
        float r0 = UV1.y;
        float w = max(UV1.z, 1e-4);
        float ang = atan2(q.y, q.x);
        float scallop = 0.5 + 0.5 * cos(ang * 14.0);
        float band = saturate((w * (0.7 + 0.6 * scallop) - abs(rho - r0)) / aa + 0.5);
        float x = (rho - r0) / (w * 4.0);
        float glow = saturate(UV1.w) * exp(-x * x);
        alpha = saturate(band + glow);
        color = lerp(float3(1.5, 0.35, 1.0), float3(2.1, 1.8, 2.05), band);
    }
    else if (shape < 7.5)
    {
        // Disc (and any unknown shared id).
        alpha = saturate((UV1.y - rho) / aa + 0.5);
    }
    else if (shape < 10.5)
    {
        // Spore: a tiny round cell with a pale membrane.
        float energy = saturate(UV1.y);
        float body = 1.0 - smoothstep(0.7, 0.95, rho);
        float ring = smoothstep(0.4, 0.75, rho);
        alpha = body * (0.5 + 0.5 * energy);
        color = lerp(albedo * 0.85, albedo * 0.5 + pale * 0.6, ring) * (0.8 + 0.3 * energy);
    }
    else if (shape < 11.5)
    {
        // Pop: a cell bursts. Its membrane ring expands, thins and breaks into fragments; six droplets fly out.
        float u = saturate(UV1.y);
        float seed = UV1.w;
        float ang = atan2(q.y, q.x);
        float spread = pow(u, 0.6);
        float ringR = 0.3 + 0.55 * spread;
        float ringW = 0.02 + 0.09 * (1.0 - u);
        float ringA = saturate((ringW - abs(rho - ringR)) / aa + 0.5);
        float torn = PIOV_OvNoise(float2(ang * 2.5 + seed * 31.0, seed * 7.0));
        ringA *= smoothstep(u * 0.9 - 0.15, u * 0.9 + 0.1, torn);
        float sector = 6.2831853 / 6.0;
        float fold = ang - seed * 6.2831853;
        fold -= sector * round(fold / sector);
        float2 sq = float2(rho * cos(fold), rho * sin(fold));
        float dropD = length(sq - float2(0.22 + 0.62 * spread, 0.0));
        float dropA = saturate((0.075 * (1.0 - u) + 0.015 - dropD) / aa + 0.5);
        float fadeOut = 1.0 - u * u;
        alpha = saturate(max(ringA, dropA)) * fadeOut;
        float fresh = (1.0 - u) * (1.0 - u) * (1.0 - u);
        color = lerp(albedo * 0.5 + pale * 0.6, pale * 1.15, fresh);
    }
    else
    {
        // Flake of dried tissue: an irregular pale husk, darker toward its curled edge.
        float seed = UV1.y;
        float n = PIOV_OvNoise(q * 2.3 + seed * 23.0);
        float n2 = PIOV_OvNoise(q * 5.1 - seed * 11.0);
        float edge = 0.6 + 0.3 * n;
        float soft = max(0.1, 2.0 * aa);
        alpha = 1.0 - smoothstep(edge - soft, edge, rho);
        float3 husk = (albedo * 0.22 + PIOV_OV_HUSK) * (0.8 + 0.4 * n2);
        color = husk * lerp(0.55, 1.0, smoothstep(0.0, 0.3, edge - rho));
    }

    BaseColor = max(color, 0.0);
    Alpha = saturate(alpha * opacity * border);
}

void PIO_VirusOverlaySG_half(half4 VertexColor, half4 UV0, half4 UV1, half4 UV2, out half3 BaseColor, out half Alpha)
{
    float3 baseColor;
    float alpha;
    PIO_VirusOverlaySG_float((float4)VertexColor, (float4)UV0, (float4)UV1, (float4)UV2, baseColor, alpha);
    BaseColor = (half3)baseColor;
    Alpha = (half)alpha;
}

#endif // PIO_VIRUS_OVERLAY_INCLUDED
