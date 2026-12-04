// VirusBead.hlsl - the Custom Function of VirusBead.shadergraph (docs/CONTRACT.md 25.2, 25.5,
// docs/NEW_BIOMES_AIR_VIRUS.md 6.2), owned by the Virus biome.
// Its .meta carries the fixed GUID 71205b01c4d24f7a8b3e6c9d1e2f3a03: VirusBead.shadergraph references this file by that GUID.
//
// The Virus biome's bead impostors, with the SAME vertex data as Bead.hlsl (Actors/QuadBatch.cs AddBead):
//   UV0.xy = world offset of the pixel from the bead center; UV1 = (radius in u, stretch, dir.x, dir.y);
//   UV2 = (shadow strength, specular lobes, highlight boost, unused); vertex color = (linear player color, opacity).
// Living cells glow, so the gloss inputs are ignored; the shadow strength is only read to know the quad margin. What a
// bead is follows from its radius and stretch:
// - radius >= 0.28 u: a pearl (or the pop of an eliminated pearl): a SPIKED CELL. A body in the player's color shaded
//   as a dome lit from the upper left, a dark nucleus, a glowing membrane rim, and nine knobbed spikes around it that
//   turn slowly and breathe in and out; a soft glow separates it from what lies under it. The spikes reach 1.35 radii
//   and fade before the quad border (QuadBatch gives a pearl about 1.5 radii).
// - smaller and stretched (> 1.04): a drop of cytoplasm thrown by a burst (the splash drops of an elimination).
// - smaller and round: a small cell (the chain left behind the antibody pulse, the evaporating beads of a saved
//   return): a body, a dark nucleus and a membrane ring that pulses. VirusFx pops a membrane ring where each appears.
// The membrane tint is the player's secondary color (_PIO_SecondaryColors of the player whose _PIO_Colors entry
// matches the vertex color). Every color is linear; below High (no bloom) the luminance is capped so the retraction
// front stays the brightest moving thing (contract 25.5).
#ifndef PIO_VIRUS_BEAD_INCLUDED
#define PIO_VIRUS_BEAD_INCLUDED

#include "Assets/Resources/Shaders/LiquidCommon.hlsl"

#define PIOV_BEAD_PEARL 0.28           // u: a bead of at least this radius is a pearl
#define PIOV_BEAD_SPIKES 9.0           // spikes around a pearl
#define PIOV_BEAD_LDR_CAP 0.68         // linear luminance cap below High (about sRGB luma 214)

float PIOV_BeadHash(float2 cell)
{
    uint2 q = (uint2)((int2)floor(cell) + 65536);
    uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u);
    h = h * 0x9E3779B1u;
    h ^= h >> 16;
    h *= 0x85EBCA6Bu;
    h ^= h >> 13;
    return (float)h * (1.0 / 4294967296.0);
}

float PIOV_BeadNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    float a = PIOV_BeadHash(i);
    float b = PIOV_BeadHash(i + float2(1.0, 0.0));
    float c = PIOV_BeadHash(i + float2(0.0, 1.0));
    float d = PIOV_BeadHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// The membrane tint of a player color: the matching player's secondary color, else a pale tint of the color.
float3 PIOV_BeadMembrane(float3 col)
{
    float3 mem = lerp(col, float3(1.0, 0.92, 0.98), 0.6);
    float best = 0.004;
    [unroll] for (int i = 0; i < 4; i++)
    {
        float3 d = col - _PIO_Colors[i].rgb;
        float e = dot(d, d);
        if (e < best)
        {
            best = e;
            mem = _PIO_SecondaryColors[i].rgb;
        }
    }
    return mem;
}

// Keeps the hue of c and limits its linear luminance to cap.
float3 PIOV_BeadCap(float3 c, float cap)
{
    float lum = dot(c, float3(0.2126, 0.7152, 0.0722));
    return c * min(1.0, cap / max(lum, 1e-4));
}

// Premultiplied "over": layer (c, a) over (cb, ab).
void PIOV_BeadOver(float3 c, float a, inout float3 cb, inout float ab)
{
    float outA = a + ab * (1.0 - a);
    cb = outA > 1e-5 ? (c * a + cb * ab * (1.0 - a)) / outA : float3(0.0, 0.0, 0.0);
    ab = outA;
}

void PIO_VirusBeadSG_float(float4 VertexColor, float4 UV0, float4 UV1, float4 UV2, out float3 BaseColor, out float Alpha)
{
    float2 p = UV0.xy;
    float radius = max(UV1.x, 1e-4);
    float stretch = clamp(UV1.y, 0.25, 4.0);
    float2 dir = UV1.zw;
    float dirLength = length(dir);
    dir = dirLength > 1e-5 ? dir / dirLength : float2(1.0, 0.0);
    float2 perp = float2(-dir.y, dir.x);
    float2 radii = radius * float2(stretch, 1.0 / stretch);
    float wpp = max(max(fwidth(p.x), fwidth(p.y)), 1e-6);
    float2 local = float2(dot(p, dir), dot(p, perp));
    float2 q = local / radii;
    float d = length(q);
    float minPixels = min(radii.x, radii.y) / wpp;
    float aaQ = 1.0 / max(minPixels, 1e-3);              // one pixel, in bead radii
    float opacity = saturate(VertexColor.a);
    float3 col = saturate(VertexColor.rgb);
    float3 mem = PIOV_BeadMembrane(col);
    float3 memCol = col * 0.5 + mem * 0.6;
    float time = _PIO_Time.x;
    float seed = frac(radius * 37.17 + col.r * 3.1 + col.g * 5.3 + col.b * 1.7);
    bool hdr = _PIO_Quality.z > 0.5;                      // High: the only tier with bloom

    // The quad half extent written by QuadBatch.AddBead: everything outside the body fades before the quad border.
    float ext = radius * max(stretch, 1.0 / stretch) * 1.08 + (UV2.x > 0.0 ? 0.12 + radius * 0.1 : 0.0) + 0.04;
    // Radial fades (never the square of the quad): a steep one for the spikes, a soft one for the glow.
    float edgeFade = saturate((ext - length(p)) / max(0.12 * ext, 2.0 * wpp));
    float glowFade = saturate((ext - length(p)) / (0.45 * ext));
    float bodyA = saturate((1.0 - d) * minPixels + 0.5);
    float2 pw = p / radius;                               // world-oriented offset, in bead radii
    float lightW = dot(pw, float2(-0.6, 0.8));            // > 0 on the side facing the key light (upper left)

    float3 color = col;
    float alpha = 0.0;

    if (radius >= PIOV_BEAD_PEARL)
    {
        // ---- Spiked cell -----------------------------------------------------------------------------------------------
        float breath = 0.5 + 0.5 * sin(time * 2.6 + seed * 17.0);
        // Nine knobbed spikes, in the frame of the nearest one (x along its axis), turning slowly.
        float sector = 6.2831853 / PIOV_BEAD_SPIKES;
        float ang = atan2(q.y, q.x) - (time * 0.35 + seed * 6.2831853);
        ang -= sector * round(ang / sector);
        float2 sq = float2(d * cos(ang), d * sin(ang));
        float tip = 1.2 + 0.06 * breath;                  // radius of the knob centre, in bead radii
        float run = saturate((sq.x - 0.9) / (tip - 0.9));
        float stalkHW = lerp(0.085, 0.045, run);
        float stalk = saturate((stalkHW - abs(sq.y)) / aaQ + 0.5) * step(0.9, sq.x) * saturate((tip - sq.x) / aaQ + 0.5);
        float knobD = length(sq - float2(tip, 0.0));
        float knob = saturate((0.085 - knobD) / aaQ + 0.5);
        float spikesA = max(stalk, knob) * edgeFade;
        float3 spikeCol = lerp(col * 0.78, memCol, max(knob, 0.35 * run)) * (0.9 + 0.2 * lightW);

        // The body.
        float dome = sqrt(saturate(1.0 - d * d));
        float mottle = PIOV_BeadNoise(q * 3.1 + seed * 13.0);
        float3 body = col * ((0.62 + 0.22 * dome + 0.26 * lightW) * (0.9 + 0.2 * mottle));
        float nucleus = 1.0 - smoothstep(0.22, 0.34, length(q - float2(0.08, -0.06)));
        body = lerp(body, col * 0.38, 0.6 * nucleus);
        float rimB = smoothstep(0.72, 0.97, d);
        body = lerp(body, memCol * (0.95 + 0.2 * breath), 0.85 * rimB);
        float2 hs = pw - float2(-0.33, 0.44);
        body += mem * (0.4 * exp(-dot(hs, hs) * 14.0) * (1.0 - rimB));
        if (!hdr)
        {
            body = PIOV_BeadCap(body, PIOV_BEAD_LDR_CAP);
            spikeCol = PIOV_BeadCap(spikeCol, PIOV_BEAD_LDR_CAP);
        }

        float glowA = 0.28 * exp(-max(d - 1.0, 0.0) * 3.2) * glowFade;
        color = col;
        alpha = glowA;
        PIOV_BeadOver(spikeCol, spikesA, color, alpha);
        PIOV_BeadOver(body, bodyA, color, alpha);
    }
    else if (stretch > 1.04)
    {
        // ---- A drop of cytoplasm thrown by a burst ---------------------------------------------------------------------
        float rimB = smoothstep(0.55, 0.95, d);
        float3 c = lerp(col * (0.82 + 0.18 * lightW), memCol, 0.8 * rimB);
        if (!hdr)
        {
            c = PIOV_BeadCap(c, PIOV_BEAD_LDR_CAP);
        }
        float glowA = 0.25 * exp(-max(d - 0.9, 0.0) * 4.0) * glowFade;
        color = col;
        alpha = glowA;
        PIOV_BeadOver(c, bodyA, color, alpha);
    }
    else
    {
        // ---- A small cell ----------------------------------------------------------------------------------------------
        float beat = 0.5 + 0.5 * sin(time * (5.0 + 3.0 * seed) + seed * 31.0);
        float rimB = smoothstep(0.5, 0.92, d);
        float nucleus = 1.0 - smoothstep(0.2, 0.48, length(q - float2(0.06, -0.05)));
        float3 c = col * (0.74 + 0.2 * lightW);
        c = lerp(c, col * 0.4, 0.55 * nucleus);
        c = lerp(c, memCol * (0.85 + 0.25 * beat), 0.9 * rimB);
        if (!hdr)
        {
            c = PIOV_BeadCap(c, PIOV_BEAD_LDR_CAP);
        }
        float glowA = 0.24 * exp(-max(d - 0.9, 0.0) * 6.0) * glowFade;
        color = col;
        alpha = glowA;
        PIOV_BeadOver(c, bodyA, color, alpha);
    }

    BaseColor = max(color, 0.0);
    Alpha = saturate(alpha * opacity);
}

void PIO_VirusBeadSG_half(half4 VertexColor, half4 UV0, half4 UV1, half4 UV2, out half3 BaseColor, out half Alpha)
{
    float3 baseColor;
    float alpha;
    PIO_VirusBeadSG_float((float4)VertexColor, (float4)UV0, (float4)UV1, (float4)UV2, baseColor, alpha);
    BaseColor = (half3)baseColor;
    Alpha = (half)alpha;
}

#endif // PIO_VIRUS_BEAD_INCLUDED
