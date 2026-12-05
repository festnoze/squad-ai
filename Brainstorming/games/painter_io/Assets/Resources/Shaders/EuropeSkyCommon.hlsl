// Shared sky of the Europe globe (docs/europe/GLOBE.md, docs/CONTRACT.md 15.8), included by EuropeSky.shader (the quad
// behind the globe, in the map camera's render texture) and EuropeSkyBackdrop.shader (the full screen backdrop of the
// country screen, a canvas Image). Both evaluate EuropeSkyColor on the same "picture" coordinates (-1..1 across the map
// viewport, beyond it outside) with the same per-material values (EuropeMapView.FeedSky), so the limb glow and the stars
// line up across the edges of the viewport.
//
// The map camera is a perspective camera: the ray of a picture point leaves _CamPos along
// _Forward + _CamRight * x * _View.x + _CamUp * (y * _View.y - _View.w) (_View.xy = tangent of the half field of view,
// times the aspect for x; _View.w = the shift of the camera axis above the picture's centre, in tangent), the points outside the viewport being the linear extension of the picture's. A ray that meets the globe
// (the sphere of radius _Radius around _Origin, the ocean) gets _Ground, the camera's clear color, hidden by the ocean
// sphere drawn over it. A ray that passes beside it is sky: its lowest clearance above the sphere (map units, the
// altitude above the limb; for a ray leaving the globe, the camera's own altitude) drives a pale rim and a blue haze
// hugging the limb that fade outward into dark space, and a hashed star field fixed in the world (cube map of the ray's
// direction, so the stars turn with the camera around the planet). Their size is set in screen pixels (_View.z = screen
// pixels in half the viewport's height), so they look the same in the supersampled render texture and on the screen.
#ifndef PAINTERIO_EUROPE_SKY_COMMON_INCLUDED
#define PAINTERIO_EUROPE_SKY_COMMON_INCLUDED

CBUFFER_START(UnityPerMaterial)
float4 _Ground;     // clear color of the map camera (EuropeMapView.OceanBackground)
float4 _Origin;     // world centre of the globe (the map view's position)
float4 _CamPos;     // world position of the map camera
float4 _CamRight;   // camera axes (world, unit)
float4 _CamUp;
float4 _Forward;
float4 _View;       // x: tan(half fov) * aspect; y: tan(half fov); z: screen pixels in the half height; w: tangent offset
                    // of the picture's centre below the camera axis (off-centre projection, EuropeMapView.SetFramingArea)
float4 _Picture;    // backdrop only: centre (xy) and half size (zw) of the map viewport in canvas space
float _Radius;      // radius of the globe (the ocean sphere)
float _Overscan;    // sky quad only: quad size / view size
float _PIO_ShaderId;
CBUFFER_END

// Atmosphere: e-folding heights (map units) of the rim and of the haze above the limb, and their colors (linear).
#define SKY_RIM_HEIGHT 1.4
#define SKY_HAZE_HEIGHT 8.0
#define SKY_SPACE_COLOR float3(0.004, 0.007, 0.018)
#define SKY_HAZE_COLOR float3(0.05, 0.17, 0.55)
#define SKY_RIM_COLOR float3(0.50, 0.78, 1.0)
// Stars: cells per unit of a cube face's coordinate (a face spans -1..1, 90 degrees), share of cells holding a star.
#define SKY_STAR_CELLS 18.0
#define SKY_STAR_SHARE 0.36

// Hash without sine (stable across GPUs): a cell of the star grid to [0, 1).
float EuropeSkyHash(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// One star at most per cell, kept inside its cell (centre in 0.25..0.75, radius capped far below 0.25 cell), so a single
// cell is read per pixel. pixelCells = star cells per screen pixel; sizes and brightness come in three levels.
float3 EuropeSkyStars(float2 p, float pixelCells)
{
    float2 cell = floor(p);
    if (EuropeSkyHash(cell) > SKY_STAR_SHARE) return float3(0, 0, 0);
    float2 centre = 0.25 + 0.5 * float2(EuropeSkyHash(cell + 17.31), EuropeSkyHash(cell + 41.73));
    float kind = EuropeSkyHash(cell + 7.77);
    float radiusPixels = kind < 0.62 ? 1.0 : (kind < 0.9 ? 1.5 : 2.2);
    float brightness = kind < 0.62 ? 0.35 : (kind < 0.9 ? 0.65 : 1.0);
    float radius = min(radiusPixels * pixelCells, 0.16);
    float d = length(p - cell - centre) / radius;
    float3 tint = lerp(float3(0.78, 0.86, 1.0), float3(1.0, 0.92, 0.80), EuropeSkyHash(cell + 3.13));
    return tint * (brightness * exp(-d * d));
}

// The star grid point of a world direction: its cube face's coordinates (each face offset in the grid so the six
// faces hold different stars). Face edges fall on cell edges (SKY_STAR_CELLS is a whole number).
float2 EuropeSkyStarPoint(float3 d)
{
    float3 a = abs(d);
    float2 face;
    float id;
    if (a.x >= a.y && a.x >= a.z) { face = d.zy / a.x; id = d.x > 0.0 ? 0.0 : 1.0; }
    else if (a.y >= a.z) { face = d.xz / a.y; id = d.y > 0.0 ? 2.0 : 3.0; }
    else { face = d.xy / a.z; id = d.z > 0.0 ? 4.0 : 5.0; }
    return face * SKY_STAR_CELLS + id * 131.0;
}

// The color (linear) seen along the camera ray of a picture point: _Ground on the globe, the sky beside it.
float3 EuropeSkyColor(float2 picture)
{
    float3 d = normalize(_Forward.xyz + _CamRight.xyz * (picture.x * _View.x) + _CamUp.xyz * (picture.y * _View.y - _View.w));
    float3 o = _CamPos.xyz - _Origin.xyz;
    float along = -dot(o, d);   // distance along the ray to its closest approach to the centre
    float closest = along > 0.0 ? length(o + d * along) : length(o);
    float clearance = closest - _Radius;
    if (clearance <= 0.0) return _Ground.rgb;

    float haze = exp(-clearance / SKY_HAZE_HEIGHT);
    float rim = exp(-clearance / SKY_RIM_HEIGHT);
    float3 sky = lerp(SKY_SPACE_COLOR, SKY_HAZE_COLOR, haze);
    sky = lerp(sky, SKY_RIM_COLOR, rim * 0.85);
    float pixelCells = SKY_STAR_CELLS * _View.y / max(_View.z, 1.0);
    sky += EuropeSkyStars(EuropeSkyStarPoint(d), pixelCells) * saturate(1.0 - haze * 1.6);   // the glow of the atmosphere hides them
    return sky;
}

#endif
