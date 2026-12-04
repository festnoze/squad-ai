// Shared sky of the Europe map (docs/CONTRACT.md 15.8), included by EuropeSky.shader (the quad behind the map, in the
// map camera's render texture) and EuropeSkyBackdrop.shader (the full screen backdrop of the country screen, a canvas
// Image). Both evaluate EuropeSkyColor on the same "picture" coordinates (-1..1 across the map viewport, beyond it
// outside) with the same per-material values (EuropeMapView.FeedSky), so the horizon, the haze and the stars line up
// across the edges of the viewport.
//
// The map camera is orthographic: the ray of a picture point starts on the camera plane at
// _CamPos + _CamRight * x * _View.x + _CamUp * y * _View.y and runs along _Forward. A ray that meets the curved sea (the
// paraboloid y = -(x^2 + z^2) / (2 _Radius) around _Origin, EuropeMapView.SurfaceHeight) gets _Ground, the camera's clear
// color. A ray that passes above it is sky: its lowest clearance above the sea (map units, the altitude above the limb)
// drives a pale rim and a blue haze hugging the horizon that fade upward into dark space, and a hashed star field. The
// stars depend only on the picture coordinates and the camera tilt (_View.w, as if half the viewport's height spanned
// SKY_STAR_HALF_ANGLE degrees), never on the zoom or the pan; their size is set in screen pixels (_View.z = screen pixels
// in half the viewport's height), so they look the same in the supersampled render texture and on the screen.
#ifndef PAINTERIO_EUROPE_SKY_COMMON_INCLUDED
#define PAINTERIO_EUROPE_SKY_COMMON_INCLUDED

CBUFFER_START(UnityPerMaterial)
float4 _Ground;     // clear color of the map camera (EuropeMapView.OceanBackground)
float4 _Origin;     // world origin of the curved sea (the map view's position)
float4 _CamPos;     // world position of the map camera (centre of its view plane)
float4 _CamRight;   // camera axes (world, unit)
float4 _CamUp;
float4 _Forward;
float4 _View;       // x, y: half width and half height of the view (map units); z: screen pixels in the half height; w: tilt (degrees)
float4 _Picture;    // backdrop only: centre (xy) and half size (zw) of the map viewport in canvas space
float _Radius;      // curvature radius of the sea
float _Overscan;    // sky quad only: quad size / view size
float _PIO_ShaderId;
CBUFFER_END

// Atmosphere: e-folding heights (map units) of the rim and of the haze above the limb, and their colors (linear).
#define SKY_RIM_HEIGHT 1.4
#define SKY_HAZE_HEIGHT 8.0
#define SKY_SPACE_COLOR float3(0.004, 0.007, 0.018)
#define SKY_HAZE_COLOR float3(0.05, 0.17, 0.55)
#define SKY_RIM_COLOR float3(0.50, 0.78, 1.0)
// Stars: degrees spanned by half the viewport's height, star cells per half height, share of cells holding a star.
#define SKY_STAR_HALF_ANGLE 30.0
#define SKY_STAR_CELLS 12.0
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

// The color (linear) seen along the camera ray of a picture point: _Ground under the horizon, the sky above it.
float3 EuropeSkyColor(float2 picture)
{
    float3 o = _CamPos.xyz + _CamRight.xyz * (picture.x * _View.x) + _CamUp.xyz * (picture.y * _View.y) - _Origin.xyz;
    float3 d = _Forward.xyz;
    // Clearance of the ray above the sea along its line: c + b t + a t^2, lowest at c - b^2 / 4a.
    float a = dot(d.xz, d.xz) / (2.0 * _Radius);
    float b = d.y + dot(o.xz, d.xz) / _Radius;
    float c = o.y + dot(o.xz, o.xz) / (2.0 * _Radius);
    float clearance = a > 1e-6 ? c - b * b / (4.0 * a) : -1.0;   // a vertical ray always meets the sea
    if (clearance <= 0.0) return _Ground.rgb;

    float haze = exp(-clearance / SKY_HAZE_HEIGHT);
    float rim = exp(-clearance / SKY_RIM_HEIGHT);
    float3 sky = lerp(SKY_SPACE_COLOR, SKY_HAZE_COLOR, haze);
    sky = lerp(sky, SKY_RIM_COLOR, rim * 0.85);
    float aspect = _View.x / max(_View.y, 1e-5);
    float2 starPoint = float2(picture.x * aspect, picture.y + (_View.w - 90.0) / SKY_STAR_HALF_ANGLE) * SKY_STAR_CELLS;
    float pixelCells = SKY_STAR_CELLS / max(_View.z, 1.0);
    sky += EuropeSkyStars(starPoint, pixelCells) * saturate(1.0 - haze * 1.6);   // the glow of the atmosphere hides them
    return sky;
}

#endif
