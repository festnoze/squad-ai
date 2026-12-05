# The globe of the Pays screen

Since 2026-12-05 the map of the Pays screen (`EuropeScreen`) is a full globe of the real Earth size, drawn by
`Assets/Scripts/Runtime/View/EuropeMapView.cs` with the math of `Assets/Scripts/Runtime/View/EuropeGlobe.cs`. It replaces
the curved local map (a paraboloid of radius 55 under a flat projected map). Display only: `countries.json` is never
modified and the levels never read this view.

## Globe model

- Scale: the countries use `MapScale` = 0.01 map unit per km of the catalog. The globe is a sphere of the mean Earth
  radius at that scale: `GlobeRadius` = 6371 km x 0.01 = **63.71 map units**, centred on the `EuropeMapView` transform
  (`GlobeCenter`, world (0, 1000, 0)).
- Axes of the globe's local space: +Y is the north pole, latitude 0 / longitude 0 is at -Z, longitude 90 E at +X, so a
  camera outside the sphere sees east on its right with north up (`EuropeGlobe.Direction`, `North`, `East`).
- Display mapping: a geodetic latitude and longitude are put straight onto the sphere (no ellipsoid on screen).

## From the catalog to latitude and longitude

The catalog stores km in EPSG:3035 (ETRS89 LAEA Europe) relative to the origin (4321000, 3000000) m
(`tools/generate_europe.py`, `project_xy`). `EuropeGlobe.CatalogToGeo` adds the origin back and applies the exact
ellipsoidal inverse of the Lambert azimuthal equal-area projection (EPSG method 9820): GRS80 (a = 6378137 m,
f = 1 / 298.257222101), latitude of origin 52 N, longitude of origin 10 E, false easting 4321000 m, false northing
3210000 m. Following Snyder (Map Projections: A Working Manual, pages 187 to 190) and EPSG Guidance Note 7-2: q, qP,
the authalic latitude of the origin beta0, Rq and D; then rho, C = 2 asin(rho / 2 Rq), the authalic latitude beta',
the longitude from atan2, and the geodetic latitude from the series
phi = beta' + (e2/3 + 31 e4/180 + 517 e6/5040) sin 2beta' + (23 e4/360 + 251 e6/3780) sin 4beta' + (761 e6/45360) sin 6beta'.
`GeoToCatalog` is the forward projection (used by `Pick`). Checked off Unity against the EPSG example (50 N, 5 E gives
E 3962799.45, N 2999718.85; the inverse returns 50 and 5 within 4e-8 degree) and by a round trip over Europe (worst
error 1.4e-8 degree). Each catalog point is projected once (`DirectionOf` caches it for the walls and the glow).

## What is built

- **Playable countries** (`BuildLand`, main thread, once): the top face is the catalog triangulation, each vertex at
  `GlobeRadius + LandHeight` (0.52, that is 52 km) along its direction; walls go down to the ocean sphere along every
  ring, plus a thin outline. Catalog triangles are at most about 570 km long, a sag of 6 km (an eighth of LandHeight), so
  no triangle cuts below the surface and nothing is subdivided. The selection lift is radial, in the vertex shader
  (`EuropeMap.shader`: the vertices of lift weight 1 move along the direction from the globe's centre).
- **Grey world land** (`StartGreyLand`, `BuildGreyLand`, `FinishGreyLand`): `WorldLand.Load()` (main thread) gives the
  parts in degrees; a worker thread (`Task.Run`) maps every vertex onto the sphere at `GlobeRadius + GreyLandHeight`
  (0.16, lower than the playable countries, which stand above it along shared borders), adds walls down to the ocean and
  a thin coastline (`GreyCoastColor`), and the meshes are uploaded in `LateUpdate` once the job is done (16-bit chunks
  under 65000 vertices). Ring segments that are cuts of the generator, not coasts (along lon +-180 or along Antarctica's
  clip at lat -85), get neither wall nor coastline (`IsCutEdge`). Color `GreyLandColor` (118, 118, 115), a neutral grey
  darker than the bluish slate of the locked countries. It has no flag and `Pick` never returns it: a tap on it only
  selects a playable country whose label is within 110 km (the existing fallback), otherwise keeps the selection. When
  `world_land.json` is missing, `Load()` returns null and the globe shows the playable countries alone.
- **Ocean** (`BuildOcean`): a cube sphere of radius `GlobeRadius`, 6 faces x 32 x 32 cells. `EuropeMap.shader` with
  `_Triplanar` = 1 / 15 projects `EuropeOcean.png` on the three axes (one tile per 15 map units, as on the flat map, same
  tint) and tints the sea toward a pale blue haze at the limb.
- **Sky** (`BuildSky`, `EuropeSky.shader`, `EuropeSkyBackdrop.shader`, `EuropeSkyCommon.hlsl`): a quad child of the
  camera fills the view behind everything; each pixel traces its camera ray against the ocean sphere. Rays that miss it
  get the atmosphere as a limb glow (pale rim and blue haze by their clearance above the sphere) fading into dark space,
  and stars fixed in the world (a cube map of the ray direction, sized in screen pixels). The full screen backdrop of the
  screen continues the same sky around the viewport. Each is drawn only while a corner of its area misses the globe
  (`SkyVisible`, `BackdropSkyVisible`; the rays that meet a sphere form a convex region of the view plane).
- **Ornaments**: flags, poles, the micro-state ring and the medals stand on the local normal at the country's label
  (`EuropeGlobe.StandingRotation`: up along the normal, forward toward the north); the golden glow ribbon is built on
  the top face with outward directions tangent to the globe and lifted radially in `EuropeSelectionGlow.shader`, its
  width proportional to the distance to the camera (constant on screen).

## Camera

A perspective camera (`FieldOfView` = 30 degrees vertical), north always up. Its state is the view centre (latitude,
longitude, altitude above the ocean), the zoom `ViewSize` (half height of the view at the view centre, so the camera is
`ViewSize / tan(15 degrees)` away) and the `Tilt` from the local vertical (the camera stands south of the centre and looks
north). The tilt is faded out between `TiltFadeStart` (0.35) and `TiltFadeEnd` (0.95) of the widest zoom
(`EffectiveTilt`), so the whole planet is seen face on. The clip planes follow the distance (the far plane just beyond
the globe's centre).

- **Zoom**: pinch and mouse wheel change `TargetViewSize` (logarithmic steps), from `CloseUpSize` (4.5) to
  `MaxZoomOutSize`, the whole globe and its atmosphere (`GlobeFitMargin` = 1.14 radius) in view for the aspect.
- **Rotation** (`Rotate`, from `EuropeMapGestures` on a one-pointer drag): the delta in fractions of the viewport becomes
  a distance at the view centre (the view spans 2 ViewSize in height there, 2 ViewSize x aspect in width), divided by
  the radius for an angle; the vertical part is divided by cos(effective tilt) (at least 0.35) for the foreshortening and
  turns the latitude, the horizontal part turns the longitude by that angle over cos(latitude) (at least 0.17). The view
  follows at once, so the grabbed point stays under the pointer; the latitude of the view centre is clamped to +-80.
- **Fling** (`Fling` on release, `StopFling` on a new touch): the drag speed (smoothed, degrees per second) keeps turning
  the globe, capped at 240 degrees per second and decaying at 4.5 per second; no fling when the pointer had stopped for
  more than 0.08 s or after a pinch.
- **Framing** (`Focus`, `PlayReveal`): a country's footprint (centre direction and east and north half extents of its top
  face) gives the zoom as before (`FocusGain`, `FocusMargin`, `MinFocusSize`, north extent foreshortened by the tilt) and
  the target latitude and longitude; the view eases there (`FocusRate`), the globe turning on the shortest way.
- **Tilt keys** keep tilting relative to the surface (0 to 65 degrees); the arrows step through the countries; taps
  select (`Pick`: the ray meets the land top sphere, the point goes back to catalog km and is tested against the outlines).

## Intro

`PlayIntro` (each opening): the view jumps to the whole globe (`MaxZoomOutSize`, `IntroTilt` = 0), centred
`IntroLatitudeOffset` = -12 and `IntroLongitudeOffset` = -35 degrees from the middle of the playable countries, then one
smoothstep over `IntroSeconds` = 3 s brings latitude, longitude, altitude, zoom (on its logarithm) and tilt to the
arrival framing at `DefaultTilt` (40 since the evening of 2026-12-05), reached exactly. Any input ends it at once; `HoldIntro` keeps its first frame for
the probes.

## Performance

| Mesh | Triangles | Vertices |
| --- | --- | --- |
| Playable countries (46, tops 16 912 + walls 2 x 17 656) | about 52 200 | about 123 500 |
| Grey world land (tops 32 137 + walls 2 x 18 316, 47 cut segments skipped) | about 68 800 | about 135 400 (3 chunks) |
| Ocean sphere | 12 288 | 6 534 |
| Total land and sea | about 133 000 | |

Every mesh is built once. The playable countries are built on the main thread when the screen first opens: about
18 000 projections (about 10 ms on a desktop PC, so a few tens of ms on a phone, once). The grey land is built on a
worker thread (135 000 vertex mappings, about 8 ms on a desktop PC) and appears a few frames later. Per frame nothing is
allocated: the camera, the sky values and the lift and tint property blocks (one shared block) are updated in place.
