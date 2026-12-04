// AirBead.hlsl - the Custom Function of AirBead.shadergraph (docs/CONTRACT.md 25.2, docs/NEW_BIOMES_AIR_VIRUS.md 6.2),
// owned by the air-look package.
// Its .meta carries the fixed GUID 2d173cac8d574437b54bee06e9637a65: AirBead.shadergraph references this file by that GUID.
//
// The Air biome's bead impostors, with the SAME vertex data as Bead.hlsl (Actors/QuadBatch.cs AddBead), so every bead
// view works unchanged:
//   UV0.xy = world offset of the pixel from the bead center; UV1 = (radius in u, stretch, dir.x, dir.y);
//   UV2 = (shadow strength, specular lobes, highlight boost, unused); vertex color = (linear player color, opacity).
// The graph also feeds the world position of the pixel (Position node, World), so center = WorldPos.xy - UV0.xy gives a
// phase per bead that stays continuous while the bead moves.
// Air casts no shadow and has no gloss model of its own, so the shadow and gloss inputs are ignored (the shadow
// strength only tells the size of the quad). What a bead is follows from its radius and stretch:
// - radius >= PIO_AIR_BEAD_BUBBLE: a pearl (when no character picture is drawn) or the pop flash of an eliminated
//   pearl: a SOAP BUBBLE. A clear middle faintly tinted with the player's color, a film that gets denser and more
//   iridescent toward the rim (the colors swirl slowly), a thin bright rim line, a curved window highlight on the
//   upper left with a small round glint, and a faint bounce light on the lower right.
// - smaller: a wisp of mist in the player's pale color (the droplet chain behind the gust, where AirFx pops a bubble
//   on each droplet and this wisp is what remains; the evaporating beads of a thread). A stretched one (a splash drop
//   flying out of a pop, the evaporating gust) gets a brighter core along its direction; the core grows smoothly with
//   the stretch, so a bead whose stretch relaxes to 1 never switches look.
// Nothing goes above PIO_AIR_BEAD_WHITE (linear 0.8, about sRGB 231): the biome has no bloom and the retraction front
// (AirOverlay shape 3) stays the brightest moving thing (contract 25.5).
#ifndef PIO_AIR_BEAD_INCLUDED
#define PIO_AIR_BEAD_INCLUDED

#include "Assets/Resources/Shaders/LiquidCommon.hlsl"

#define PIO_AIR_BEAD_BUBBLE 0.28       // u: beads at least this large are soap bubbles
#define PIO_AIR_BEAD_WHITE 0.8         // the whitest a bead gets (linear)

float PIO_AirBeadHash(float2 cell)
{
    uint2 q = (uint2)((int2)floor(cell) + 65536);
    uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u);
    h = h * 0x9E3779B1u;
    h ^= h >> 16;
    h *= 0x85EBCA6Bu;
    h ^= h >> 13;
    return (float)h * (1.0 / 4294967296.0);
}

float PIO_AirBeadNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    float a = PIO_AirBeadHash(i);
    float b = PIO_AirBeadHash(i + float2(1.0, 0.0));
    float c = PIO_AirBeadHash(i + float2(0.0, 1.0));
    float d = PIO_AirBeadHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

float PIO_AirBeadSq(float x)
{
    return x * x;
}

// Soap film colors: a smooth rainbow of the phase u (one turn per unit), in [0, 1] per channel.
float3 PIO_AirBeadIridescence(float u)
{
    return 0.5 + 0.5 * cos(6.2831853 * (u + float3(0.0, 0.33, 0.67)));
}

void PIO_AirBeadSG_float(float4 VertexColor, float4 UV0, float4 UV1, float4 UV2, float3 WorldPos,
                         out float3 BaseColor, out float Alpha)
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
    float time = _PIO_Time.x;

    float2 local = float2(dot(p, dir), dot(p, perp));
    float2 q = local / radii;
    float d = length(q);
    float minPixels = min(radii.x, radii.y) / wpp;
    float3 col = saturate(VertexColor.rgb);
    float3 pale = lerp(col, float3(1.0, 1.0, 1.0), 0.55);
    float3 white = float3(PIO_AIR_BEAD_WHITE, PIO_AIR_BEAD_WHITE, PIO_AIR_BEAD_WHITE);
    float opacity = saturate(VertexColor.a);
    float2 center = WorldPos.xy - p;
    float phase = dot(center, float2(2.1, 1.3));

    // The quad half extent written by QuadBatch.AddBead: everything soft reaches zero before the quad border.
    float ext = radius * max(stretch, 1.0 / stretch) * 1.08 + (UV2.x > 0.0 ? 0.12 + radius * 0.1 : 0.0) + 0.04;
    float border = max(abs(p.x), abs(p.y));
    float edgeFade = saturate((ext - border) / max(0.3 * ext, 2.0 * wpp));

    float3 color;
    float alpha;
    if (radius >= PIO_AIR_BEAD_BUBBLE)
    {
        // ---- Soap bubble ------------------------------------------------------------------------------------------------
        float discA = saturate((1.0 - d) * minPixels + 0.5);
        float fres = pow(saturate(d), 5.0);
        float ang = atan2(q.y, q.x);
        // The film: its colors swirl slowly (one full turn of the rainbow around the bubble, so no seam at the angle wrap).
        float n = PIO_AirBeadNoise(q * 2.2 + float2(time * 0.35 + phase, -time * 0.22));
        float3 film = PIO_AirBeadIridescence(0.9 * d + 0.6 * n + ang * 0.15915494 + time * 0.12);
        float3 body = lerp(col, film, 0.40 + 0.35 * fres);
        float bodyA = 0.22 + 0.62 * fres;                      // clear in the middle, denser toward the rim
        float rimLine = exp(-PIO_AirBeadSq((d - 0.955) / 0.04));
        float3 rimCol = min(lerp(pale, film, 0.5) + 0.12, PIO_AIR_BEAD_WHITE);
        // Highlights in world axes (the key light comes from the upper left whatever the bead's direction).
        float2 pw = p / radius;
        float rr = length(pw);
        float2 radial = pw / max(rr, 1e-4);
        float window = exp(-PIO_AirBeadSq((rr - 0.70) / 0.09)) * smoothstep(0.80, 0.97, saturate(dot(radial, float2(-0.6, 0.8))));
        float2 gp = pw - float2(-0.30, 0.40);
        float glint = exp(-dot(gp, gp) * (1.0 / 0.010));
        float bounce = exp(-PIO_AirBeadSq((rr - 0.82) / 0.07)) * smoothstep(0.72, 0.96, saturate(dot(radial, float2(0.6, -0.8))));
        float light = saturate(window + glint);
        color = lerp(body, rimCol, rimLine);
        color = lerp(color, pale, 0.5 * bounce);
        color = lerp(color, white, light);
        alpha = saturate(max(max(bodyA + 0.5 * rimLine, light), 0.45 * bounce)) * discA;
    }
    else
    {
        // ---- Wisp of mist (a brighter core when stretched) ---------------------------------------------------------------
        float puff = exp(-d * d * 2.4);
        float moving = saturate((stretch - 1.0) * 4.0);
        float core = saturate((1.0 - d) * minPixels + 0.5) * exp(-d * d * 3.0);
        float wob = 0.85 + 0.15 * sin(time * 2.3 + phase);
        color = lerp(lerp(col, pale, 0.45), pale, moving * core);
        alpha = saturate(puff * (0.42 + 0.2 * moving) * wob + 0.55 * moving * core) * edgeFade;
    }

    BaseColor = max(color, 0.0);
    Alpha = saturate(alpha * opacity);
}

void PIO_AirBeadSG_half(half4 VertexColor, half4 UV0, half4 UV1, half4 UV2, half3 WorldPos, out half3 BaseColor,
                        out half Alpha)
{
    float3 baseColor;
    float alpha;
    PIO_AirBeadSG_float((float4)VertexColor, (float4)UV0, (float4)UV1, (float4)UV2, (float3)WorldPos, baseColor, alpha);
    BaseColor = (half3)baseColor;
    Alpha = (half)alpha;
}

#endif // PIO_AIR_BEAD_INCLUDED
