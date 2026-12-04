// AirOverlay.hlsl - the Custom Function of AirOverlay.shadergraph (docs/CONTRACT.md 25.2, 25.5,
// docs/NEW_BIOMES_AIR_VIRUS.md 6.2), owned by the air-look package.
// Its .meta carries the fixed GUID 438151e7135642b2956d8fc055346b83: AirOverlay.shadergraph references this file by that GUID.
//
// The Air biome's overlay shapes, with the SAME vertex data and shape ids as Overlay.hlsl (Actors/QuadBatch.cs
// AddOverlay), so every overlay view works unchanged: UV0.xy = local coordinate (the quad spans [-1, 1]^2), UV0.z =
// world units per local unit, UV1 = (shape id, a, b, c), UV2 = (cos, sin of the local frame, unused, lobes), vertex
// color = (linear rgb, opacity). Transparent, Blend SrcAlpha OneMinusSrcAlpha, ZTest Always, ZWrite Off. No bloom in
// this biome: every value stays in [0, 1].
// Shared shapes, restyled as air and soap film (same parameters):
//   0 Ring    a = centerline radius, b = tube half width, c = shadow strength. A ring of soap film: a glassy tube
//             faintly tinted by a rainbow that turns around it, a highlight where it faces the upper left, a faint
//             soft shadow ring at _PIO_ShadowOffset.
//   1 Halo    a = radius of the glow peak, b = glow width. Soft glow.
//   2 Chevron a = arm half thickness, b = outline width, c = outline opacity. Flat fill, dark outline.
//   3 Glint   a, b, c unused. THE GUST: a solid white disc of PIO_AIR_GUST_DISC world units in a soft white glow, with
//             three curved wisps whirling around it. Pure white: the brightest moving thing on screen during a chase
//             (contract 25.5; everything else in the biome stays at or below linear 0.8). Sized in world units through
//             UV0.z; the actors package draws the front glint at a 0.5 u half size.
//   4 Flash   a = ring radius, b = band half width, c = glow strength. A white ring pulse with an iridescent fringe.
//   5 Disc    a = radius. Flat antialiased disc.
// AirFx shapes (Biomes/AirFx.cs, never sent by the shared views):
//   6 Bubble  a = seed, b = film strength 0..1, c = unused. A small soap bubble that fills the quad up to 0.9: thin
//             iridescent rim (at least about a pixel wide), denser film toward the rim, a round glint on the upper left.
//   7 Pop     a = progress 0..1, b = seed, c = unused. A bubble popping: its film snaps into a ring that widens and
//             breaks into seven short arcs while it fades, with a brief pale flash in the middle.
//   8 Puff    a = seed, b = density, c = unused. A soft, noisy puff of mist in the vertex color.
// Trait shapes (wave D-2 traits-fx, same ids and parameters as Overlay.hlsl, drawn by Actors/TraitFxView.cs), as air:
//  16 Streak  a slipstream thrown back from a bubble running on its own bank (Conduction).
//  17 Arc     a thin wavering filament between a head and the exposed ribbon it could cut (ArcReach).
//  18 Aura    a soft halo around the bubble with orbiting glints, wider per speed level (KillSpeedBoost).
//  19 Film    a second soap film around the bubble (KillShield).
//  20 Timer   a small glassy ring draining clockwise.
//  21 Shimmer glints running along a shielded ribbon (strip mesh).
// Every trait shape stays below sRGB luma 235 (the gust stays the brightest moving thing).
#ifndef PIO_AIR_OVERLAY_INCLUDED
#define PIO_AIR_OVERLAY_INCLUDED

#include "Assets/Resources/Shaders/LiquidCommon.hlsl"

#define PIO_AIR_OV_WHITE 0.78          // the whitest a shape other than the gust and the cut flash gets (linear)
#define PIO_AIR_GUST_DISC 0.11         // u: radius of the solid white disc of the gust (shape 3)

float PIO_AirOvSq(float x)
{
    return x * x;
}

float PIO_AirOverlayHash(float2 cell)
{
    uint2 q = (uint2)((int2)floor(cell) + 65536);
    uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u);
    h = h * 0x9E3779B1u;
    h ^= h >> 16;
    h *= 0x85EBCA6Bu;
    h ^= h >> 13;
    return (float)h * (1.0 / 4294967296.0);
}

float PIO_AirOverlayNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    float a = PIO_AirOverlayHash(i);
    float b = PIO_AirOverlayHash(i + float2(1.0, 0.0));
    float c = PIO_AirOverlayHash(i + float2(0.0, 1.0));
    float d = PIO_AirOverlayHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float PIO_AirOverlaySegmentDistance(float2 p, float2 a, float2 b)
{
    float2 ab = b - a;
    float t = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-8));
    return length(p - (a + ab * t));
}

float2 PIO_AirOverlayRotate(float2 v, float2 cs)
{
    return float2(v.x * cs.x - v.y * cs.y, v.x * cs.y + v.y * cs.x);
}

// Soap film colors: a smooth rainbow of the phase u (one turn per unit), in [0, 1] per channel.
float3 PIO_AirOverlayIridescence(float u)
{
    return 0.5 + 0.5 * cos(6.2831853 * (u + float3(0.0, 0.33, 0.67)));
}

// Wave D-2 trait shapes (16 - 21) of the air biome (header): air and soap film. Returns (rgb, alpha before opacity).
float4 PIO_AirOverlayTrait(float shape, float2 q, float4 uv0, float4 p, float2 cs, float3 albedo, float aa, float lobes)
{
    float time = _PIO_Time.x;
    float unitsPerLocal = max(uv0.z, 1e-4);
    float rho = length(q);
    float3 white = float3(PIO_AIR_OV_WHITE, PIO_AIR_OV_WHITE, PIO_AIR_OV_WHITE);
    float3 color = albedo;
    float alpha = 0.0;
    if (shape < 16.5)
    {
        // Streak: a slipstream in the bubble's color, wider toward the bubble, with a pale line and two thin air lines.
        float k = saturate(p.y);
        float u = q.x * 0.5 + 0.5;                                 // 0 at the tail, 1 at the bubble's rim
        float wv = 0.18 + 0.82 * pow(saturate(u), 0.7);
        float head = 1.0 - smoothstep(0.88, 1.0, u);
        float body = exp(-(q.y * q.y) / (wv * wv * 0.3)) * smoothstep(0.0, 0.4, u) * head;
        float sheen = exp(-(q.y + 0.15 * wv) * (q.y + 0.15 * wv) / (wv * wv * 0.025)) * smoothstep(0.2, 0.75, u);
        float dash = smoothstep(0.35, 0.65, frac(u * 2.0 + time * 3.0 + p.w));
        float lines = (exp(-PIO_AirOvSq((q.y - 0.6 * wv) / 0.08)) + exp(-PIO_AirOvSq((q.y + 0.6 * wv) / 0.08))) * dash * smoothstep(0.05, 0.6, u);
        color = lerp(albedo, white, saturate(0.5 + 0.4 * sheen + 0.4 * lines));
        alpha = k * saturate(0.45 * body + 0.3 * sheen * body + 0.5 * lines * head);
    }
    else if (shape < 17.5)
    {
        // Arc: a thin wavering filament with a soft colored glow, re-rolled at 18 Hz, a pale contact point at each end.
        // It spans local x in [-0.88, 0.88] (TraitFxView sizes the quad so), inside the quad's round border fade.
        float seed = p.y;
        float lx = q.x * (1.0 / 0.88);
        float halfX = unitsPerLocal * 0.88;
        float halfY = unitsPerLocal * max(p.z, 1e-3);
        float yw = q.y * halfY;
        float tq = floor(time * 18.0 + seed * 7.0);
        float lc = clamp(lx, -1.0, 1.0);
        float path = ((PIO_AirOverlayNoise(float2(lc * 2.6 + seed * 17.0, tq * 1.37)) - 0.5)
                    + 0.6 * (PIO_AirOverlayNoise(float2(lc * 6.5 - seed * 5.0, tq * 2.11)) - 0.5)) * halfY * sqrt(saturate(1.0 - lc * lc));
        float cw = max(p.w, 0.012);
        float dist = abs(yw - path);
        float core = exp(-dist * dist / (cw * cw));
        float glow = exp(-dist / (cw * 4.0));
        float ends = 1.0 - smoothstep(0.96, 1.04, abs(lx));
        float2 wq = float2(q.x * unitsPerLocal, yw);
        float contact = exp(-dot(wq - float2(halfX, 0.0), wq - float2(halfX, 0.0)) / 0.0036)
                      + exp(-dot(wq + float2(halfX, 0.0), wq + float2(halfX, 0.0)) / 0.0036);
        color = lerp(albedo, white, saturate(core * 1.2 + contact));
        alpha = saturate(saturate(core + 0.45 * glow) * ends + 0.8 * contact) * (1.0 - smoothstep(0.8, 1.0, abs(q.y)));
    }
    else if (shape < 18.5)
    {
        // Aura: a soft halo of the color around the bubble, wider and stronger per level, with level orbiting glints.
        float level = max(p.y, 0.0);
        float rim = max(p.z, 0.05);
        float wl = 0.1 + 0.06 * min(level, 3.0);
        float x = (rho - rim) / wl;
        float glow = exp(-x * x) * step(rim * 0.8, rho);
        float ang = atan2(q.y, q.x);
        float n = max(1.0, floor(level + 0.5));
        float orbit = frac((ang / 6.2831853 + 0.5) * n - time * 0.7);
        float glint = exp(-PIO_AirOvSq((orbit - 0.5) / 0.06)) * exp(-PIO_AirOvSq((rho - rim - wl * 0.7) / (wl * 0.35)));
        float burst = saturate(p.w) * exp(-PIO_AirOvSq((rho - rim - 0.35 * (1.0 - p.w)) / 0.08));
        color = lerp(albedo, white, saturate(0.2 + 0.7 * glint + 0.5 * burst));
        alpha = saturate((0.16 + 0.1 * min(level, 3.0)) * glow + 0.75 * glint + 0.7 * burst);
    }
    else if (shape < 19.5)
    {
        // Film: a second soap film around the bubble (Fresnel rim, a window highlight on the upper left, an iridescent
        // tint that drifts), slightly wobbling.
        float r0 = max(p.y, 0.1);
        float ang = atan2(q.y, q.x);
        float wob = 1.0 + 0.025 * sin(ang * 3.0 + time * 5.0) + 0.02 * sin(ang * 5.0 - time * 3.7);
        float rr = rho / (r0 * wob);
        float inside = saturate((1.0 - rr) * r0 / aa + 0.5);
        float fres = pow(saturate(rr), 4.0);
        float edgeLine = exp(-PIO_AirOvSq((rr - 0.965) / 0.035));
        float2 world = float2(q.x * cs.x - q.y * cs.y, q.x * cs.y + q.y * cs.x) / max(rho, 1e-4);
        float lightAz = saturate(dot(world, float2(-0.6, 0.8)));
        float window = exp(-PIO_AirOvSq((rr - 0.74) / 0.08)) * smoothstep(0.72, 0.98, lightAz);
        float lowAz = saturate(dot(world, float2(0.6, -0.8)));
        float bounce = exp(-PIO_AirOvSq((rr - 0.86) / 0.07)) * smoothstep(0.6, 0.95, lowAz);
        float3 iri = PIO_AirOverlayIridescence(rr * 0.8 + time * 0.15 + ang * 0.15915494);
        float shimmer = 0.85 + 0.15 * saturate(p.z) * sin(time * 9.0 + ang * 2.0);
        float pop = saturate(p.w);
        color = lerp(lerp(albedo, iri, 0.55), white, saturate(0.3 * fres + 0.6 * edgeLine + window + 0.5 * pop));
        alpha = inside * saturate(0.08 + 0.45 * fres * shimmer + 0.45 * edgeLine + 0.85 * window + 0.35 * bounce + 0.5 * pop * fres);
    }
    else if (shape < 20.5)
    {
        // Timer: a small glassy ring draining clockwise from 12 o'clock over a faint track.
        float r0 = p.y;
        float hw = max(p.z, 1e-3);
        float frac01 = saturate(p.w);
        float band = saturate((hw - abs(rho - r0)) / aa + 0.5);
        float a01 = frac(0.25 - atan2(q.y, q.x) / 6.2831853 + 1.0);   // 0 at 12 o'clock, growing clockwise
        float onArc = saturate((frac01 - a01) * 6.2831853 * r0 / aa + 0.5);
        float nz = sqrt(saturate(1.0 - PIO_AirOvSq((rho - r0) / hw)));
        float3 tube = lerp(albedo, white, 0.25) * (0.6 + 0.4 * nz);
        color = lerp(float3(0.02, 0.03, 0.07), min(tube, white), onArc);
        alpha = band * lerp(0.55, 1.0, onArc);
    }
    else
    {
        // Shimmer (strip): a faintly iridescent film over the ribbon: a rippling pale line on its upper side and long
        // glints running along its middle toward the head.
        float k = saturate(p.y);
        float y = uv0.y;
        float s = uv0.w;
        float body = exp(-y * y * 2.2);
        float hl = exp(-PIO_AirOvSq((y - 0.35) / 0.18)) * (0.55 + 0.45 * sin(s * 7.0 - time * 9.0));
        float g = frac(s * (1.0 / 0.9) - time * 2.2);
        float glint = exp(-PIO_AirOvSq((g - 0.5) / 0.16)) * exp(-y * y * 9.0);
        float3 iri = PIO_AirOverlayIridescence(s * 0.35 - time * 0.3);
        color = lerp(lerp(albedo, iri, 0.4), white, saturate(0.35 + 0.6 * glint + 0.5 * hl));
        alpha = k * saturate(0.16 * body + 0.5 * hl + 0.85 * glint) * (1.0 - smoothstep(0.75, 1.0, abs(y)));
    }
    return float4(color, alpha);
}

void PIO_AirOverlaySG_float(float4 VertexColor, float4 UV0, float4 UV1, float4 UV2, out float3 BaseColor, out float Alpha)
{
    float2 q = UV0.xy;
    float unitsPerLocal = max(UV0.z, 1e-4);
    float shape = UV1.x;
    float2 cs = UV2.xy;
    float csLength = length(cs);
    cs = csLength > 1e-5 ? cs / csLength : float2(1.0, 0.0);
    float lobes = UV2.w > 1.5 ? 2.0 : 1.0;
    float opacity = saturate(VertexColor.a);
    float3 albedo = saturate(VertexColor.rgb);
    float time = _PIO_Time.x;
    float3 white = float3(PIO_AIR_OV_WHITE, PIO_AIR_OV_WHITE, PIO_AIR_OV_WHITE);

    float rho = length(q);
    float aa = max(fwidth(rho), 1e-5);
    // Every shape fades out before the quad border so no square edge can show.
    float border = saturate((1.0 - rho) / aa + 0.5);

    float3 color = albedo;
    float alpha = 0.0;

    if (shape > 15.5)
    {
        // Wave D-2 trait shapes (header).
        float4 trait = PIO_AirOverlayTrait(shape, q, UV0, UV1, cs, albedo, aa, lobes);
        color = trait.rgb;
        alpha = trait.a;
    }
    else if (shape < 0.5)
    {
        // Ring of soap film: a glassy tube around the centerline radius a, half width b.
        float r0 = UV1.y;
        float w = max(UV1.z, 1e-4);
        float dr = (rho - r0) / w;
        float ringA = saturate((1.0 - abs(dr)) * w / aa + 0.5);
        float sd = clamp(dr, -1.0, 1.0);
        float2 radial = rho > 1e-5 ? q / rho : float2(1.0, 0.0);
        float nz = sqrt(saturate(1.0 - sd * sd));              // 1 on the ridge of the tube, 0 on its sides
        float2 nWorld = PIO_AirOverlayRotate(radial * sd, cs);
        float ang = atan2(q.y, q.x);
        // Two full turns of the rainbow around the ring (an integer number: no seam at the angle wrap).
        float3 film = PIO_AirOverlayIridescence(ang * 0.31830989 + 0.25 * dr + time * 0.1);
        float facing = saturate(dot(nWorld, float2(-0.6, 0.8)));
        float3 tube = lerp(albedo, film, 0.35) * (0.62 + 0.38 * nz);
        tube = min(lerp(tube, white, 0.85 * smoothstep(0.35, 0.8, facing)), PIO_AIR_OV_WHITE);

        // Faint soft shadow ring centered at center - _PIO_ShadowOffset.
        float2 offset = _PIO_ShadowOffset.xy;
        if (dot(offset, offset) < 1e-8) offset = float2(-0.072, 0.096);
        float2 offsetLocal = float2(offset.x * cs.x + offset.y * cs.y, -offset.x * cs.y + offset.y * cs.x) / unitsPerLocal;
        float drs = (length(q + offsetLocal) - r0) / (w * 1.3);
        float shadowA = saturate(UV1.w) * 0.6 * (1.0 - smoothstep(0.45, 1.25, abs(drs)));

        float outA = ringA + shadowA * (1.0 - ringA);
        color = outA > 1e-5 ? tube * (ringA / outA) : float3(0.0, 0.0, 0.0);
        alpha = outA;
    }
    else if (shape < 1.5)
    {
        // Halo: soft glow peaking at radius a.
        float r0 = UV1.y;
        float w = max(UV1.z, 1e-4);
        float x = (rho - r0) / w;
        alpha = exp(-x * x) * saturate((1.0 - rho) * 4.0);
    }
    else if (shape < 2.5)
    {
        // Chevron pointing toward local +x, with a dark outline for contrast over pale mist. The fill never goes
        // above the albedo it receives (the home chevron stays off-white, contract 26.2).
        float t = max(UV1.y, 1e-4);
        float ow = max(UV1.z, 0.0);
        float d = min(PIO_AirOverlaySegmentDistance(q, float2(-0.26, 0.4), float2(0.45, 0.0)),
                      PIO_AirOverlaySegmentDistance(q, float2(0.45, 0.0), float2(-0.26, -0.4)));
        float aq = aa;                                     // d and rho are both unit-gradient distances: no fwidth here
        float fillA = saturate((t - d) / aq + 0.5);
        float lineA = saturate((t + ow - d) / aq + 0.5) * saturate(UV1.w);
        float3 dusk = float3(0.008, 0.011, 0.030);
        float3 fill = albedo * lerp(0.84, 1.0, saturate(0.5 + 0.6 * q.y));
        float outA = fillA + lineA * (1.0 - fillA);
        color = outA > 1e-5 ? (fill * fillA + dusk * lineA * (1.0 - fillA)) / outA : fill;
        alpha = outA;
    }
    else if (shape < 3.5)
    {
        // THE GUST (contract 25.5): the brightest moving thing on screen. Sized in world units through UV0.z (the
        // actors package draws the front glint at a 0.5 u half size): a solid white disc of radius PIO_AIR_GUST_DISC
        // in a soft white glow, and three curved wisps whirling around it (three arms: an integer number, so no seam
        // at the angle wrap). The disc holds its full alpha down to an opacity of 0.62 (the glint flicker and a
        // fading burst dim the wisps and the glow first).
        float rWorld = rho * unitsPerLocal;
        float aaWorld = max(aa * unitsPerLocal, 1e-4);
        float disc = saturate((PIO_AIR_GUST_DISC - rWorld) / aaWorld + 0.5);
        float ang = atan2(q.y, q.x);
        float arms = 0.5 + 0.5 * cos(ang * 3.0 + rho * 7.0 - time * 9.0);
        arms = arms * arms * arms;
        float armsA = 0.85 * arms * (1.0 - smoothstep(0.25, 0.95, rho));
        float glowA = 0.6 * exp(-rho * rho * 5.0);
        float softA = saturate(max(armsA, glowA)) * saturate((1.0 - rho) * 3.0) * opacity;
        float discA = disc * saturate(opacity * 1.6);
        color = lerp(albedo, float3(1.0, 1.0, 1.0), 0.6 + 0.4 * disc);
        alpha = max(discA, softA);
        opacity = 1.0;                                     // already applied per layer
    }
    else if (shape < 4.5)
    {
        // Flash: a white ring pulse with a soft iridescent fringe.
        float r0 = UV1.y;
        float w = max(UV1.z, 1e-4);
        float band = saturate((w - abs(rho - r0)) / aa + 0.5);
        float x = (rho - r0) / (w * 4.0);
        float glow = saturate(UV1.w) * exp(-x * x);
        float3 film = PIO_AirOverlayIridescence(atan2(q.y, q.x) * 0.15915494 + rho * 1.5 - time * 0.4);
        color = lerp(lerp(albedo, film, 0.45), albedo, band);
        alpha = saturate(band + glow);
    }
    else if (shape < 5.5)
    {
        // Disc.
        alpha = saturate((UV1.y - rho) / aa + 0.5);
    }
    else if (shape < 6.5)
    {
        // Bubble (AirFx): a small soap bubble filling the quad up to 0.9.
        float seed = UV1.y;
        float strength = saturate(UV1.z);
        float rr = rho * (1.0 / 0.9);
        float inside = saturate((1.0 - rr) * 0.9 / aa + 0.5);
        float fres = pow(saturate(rr), 5.0);
        float ang = atan2(q.y, q.x);
        float3 film = PIO_AirOverlayIridescence(seed * 5.0 + 0.8 * rr + ang * 0.15915494 + time * 0.2);
        float rimW = max(0.07, 0.9 * aa);                  // a rim thinner than a pixel would flicker
        float rimLine = exp(-PIO_AirOvSq((rr - (1.0 - rimW)) / rimW));
        float2 gp = PIO_AirOverlayRotate(q, cs) * (1.0 / 0.9) - float2(-0.32, 0.40);   // the glint, in world axes
        float glint = exp(-dot(gp, gp) * (1.0 / 0.03));
        color = lerp(lerp(albedo, film, 0.40 + 0.3 * fres), min(lerp(albedo, film, 0.5) + 0.2, PIO_AIR_OV_WHITE), rimLine);
        color = lerp(color, white, glint);
        alpha = inside * saturate((0.10 + 0.5 * fres + 0.55 * rimLine) * strength + 0.9 * glint * strength);
    }
    else if (shape < 7.5)
    {
        // Pop (AirFx): the film snaps into a ring that widens and breaks into seven arcs while it fades.
        float u = saturate(UV1.y);
        float seed = UV1.z;
        float r0 = 0.25 + 0.6 * sqrt(u);
        float wR = max(0.07 * (1.0 - 0.6 * u), 0.9 * aa);
        float ringX = (rho - r0) / wR;
        float ringA = exp(-ringX * ringX);
        float ang = atan2(q.y, q.x);
        float arcs = 0.5 + 0.5 * cos(ang * 7.0 + seed * 40.0);
        float broken = lerp(1.0, smoothstep(0.35, 0.75, arcs), smoothstep(0.1, 0.5, u));
        float fadeP = (1.0 - u) * (1.0 - u);
        float flash = 0.5 * (1.0 - smoothstep(0.0, 0.25, u)) * exp(-rho * rho * 6.0);
        float3 film = PIO_AirOverlayIridescence(seed * 3.0 + ang * 0.15915494 + u);
        color = min(lerp(albedo, film, 0.4) + 0.15, PIO_AIR_OV_WHITE);
        alpha = saturate(ringA * broken * fadeP + flash);
    }
    else
    {
        // Puff (AirFx): a soft, noisy puff of mist.
        float seed = UV1.y;
        float density = saturate(UV1.z);
        float n = PIO_AirOverlayNoise(q * 2.1 + float2(seed * 17.0, seed * 5.0 - time * 0.4)) * 0.6
                + PIO_AirOverlayNoise(q * 4.3 + float2(-seed * 9.0, time * 0.3)) * 0.4;
        float puff = 1.0 - smoothstep(0.15 + 0.3 * n, 1.0, rho);
        alpha = density * puff * (0.55 + 0.45 * n);
        color = albedo * (0.9 + 0.2 * n);
    }

    BaseColor = max(color, 0.0);
    Alpha = saturate(alpha * opacity * border);
}

void PIO_AirOverlaySG_half(half4 VertexColor, half4 UV0, half4 UV1, half4 UV2, out half3 BaseColor, out half Alpha)
{
    float3 baseColor;
    float alpha;
    PIO_AirOverlaySG_float((float4)VertexColor, (float4)UV0, (float4)UV1, (float4)UV2, baseColor, alpha);
    BaseColor = (half3)baseColor;
    Alpha = (half)alpha;
}

#endif // PIO_AIR_OVERLAY_INCLUDED
