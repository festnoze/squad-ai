# World land (grey globe land)

`Assets/Resources/Europe/world_land.json` holds every land mass of the Earth that is not a playable
country, drawn in grey on the globe of the Pays screen around the playable European countries
(see `docs/europe/GLOBE.md`). It is read by `Assets/Scripts/Runtime/Game/WorldLand.cs`, display only:
the levels never read it. It is made by `tools/generate_world.py`.

## Source

- Natural Earth 1:10m admin-0 countries, Ukraine point of view (`ne_10m_admin_0_countries_ukr`),
  vector release v5.1.2, public domain, downloaded from the `nvkelso/natural-earth-vector` GitHub tag
  and checked against a pinned sha256 (the same file and hash as `tools/generate_europe.py`).
- The 10m layer is used, then generalized heavily, because its borders are the ones the playable
  countries were cut from: the grey land meets them without a seam. The Ukraine view keeps Crimea
  out of Russia, as in `countries.json`.
- The playable territory is read from `Assets/Resources/Europe/countries.json` itself (the 46 countries,
  exactly as drawn), never from a code list, so the two files cannot disagree.

## Content

- Included: every continent, Russia (Kaliningrad too), Kazakhstan, the Caucasus, the Middle East,
  North Africa, Greenland, Svalbard, the Faroe Islands, the Canaries, Madeira, the Azores (Sao Miguel),
  Antarctica clipped at 85 degrees south. The Caspian Sea is the only hole.
- Excluded: each source polygon of which at least half lies on the playable countries (grown by 2 km),
  which removes metropolitan France, mainland Norway, Northern Cyprus, Kosovo, Aland, Gibraltar, ...
  but keeps the overseas or remote parts that `countries.json` leaves out (French Guiana, Svalbard,
  the Canaries, ...).
- Islands below 1000 km2 are dropped, except a few well known ones of at least 300 km2 (Madeira,
  Sao Miguel, Singapore, Bahrain, the main Faroe island). Holes below 100 000 km2 are filled (the
  country layer covers lakes, so its small holes are gaps between countries, such as Abyei).

## Simplification

- Douglas-Peucker in degrees, 0.14 degree (about 15 km of latitude), less for small islands
  (0.12 times the square root of the island area), topology preserved, then merged again.
- Near the playable countries the land keeps the 10m detail lightly simplified (1 km), see below.
- Coordinates are rounded to 3 decimals (about 100 m); the geometry is snapped to that grid and
  cleaned (0.004 degree) before triangulation so no rounded triangle folds.

## Borders with playable countries

The playable countries are drawn higher, on top of the grey land. Working in EPSG:3035 km around the
playable union P, with N the unsimplified non-playable land and a border zone of 40 km around P:

- fill = (N inside the zone) + (N grown by 8 km, kept inside P shrunk by 3 km)
- cut = the zone minus (N grown by 2 km) minus (P shrunk by 3 km)
- grey land = (simplified land + fill) - cut

So along every land border (Russia, Belarus, Ukraine, Georgia, Armenia, Azerbaijan, Iran, Iraq, Syria,
Kaliningrad, ...) the grey land runs 8 km under the playable country: no sea gap can show, even where the
simplified outlines differ. It stops 3 km inside the playable coast, and within 40 km of a playable country
the simplified grey coast is cut back to at most 2 km from the true non-playable coast, so it never sticks
out into the sea next to a playable coast or island.

## Format and triangulation

- `parts[]`: `Antarctica`, `Greenland`, `Oceania`, `Americas`, `Eurasia and Africa`. Connected land stays
  in one part (Africa and Asia touch at Sinai, the Americas at Panama), so the only false coastlines are
  the cuts at the antimeridian (Chukotka, Fiji, Antarctica) and at 85 degrees south.
- `v`: lon, lat pairs (degrees). `t`: triangles, counter-clockwise in the lon (east) / lat (north)
  plane, which is counter-clockwise seen from outside the Earth. `rings`: the mesh boundary loops (outer
  rings counter-clockwise, the Caspian clockwise), not closed, using the mesh vertices.
- Each polygon is cut by a grid noded once with its outline: rows of 1.4 degree of latitude, columns of
  1.4 degree times a power of two chosen per row so the cells stay about square on the sphere (wider near
  the poles). The column lines of a wide row are also lines of the narrower rows, and the shared row line
  is split at every column of both rows, so there is no T-junction. Each cell is triangulated with a
  constrained Delaunay triangulation, so every triangle edge (and ring segment) is at most a cell
  diagonal: 1.98 degrees of great circle (up to 11.2 degrees of longitude near 85 degrees south, which is
  still 1.2 degrees on the sphere).
- No part crosses the antimeridian: the source polygons stop at +-180 and the land is clipped to
  [-180, 180]. Degenerate triangles are skipped (2 in the current file), and the generator checks that
  the triangles cover each polygon area.

## Regenerate

```
python -P -E tools/generate_world.py --cache-dir <empty folder for the download> [--preview <path.png>]
```

Needs numpy, shapely 2.1 or later (constrained Delaunay), pyproj and, for `--preview`, Pillow. The preview
writes `<name>_world.png` and `<name>_europe.png` (equirectangular, grey land, playable countries on top).
After a new file, keep the existing `world_land.json.meta` (its guid).

## Statistics (current file)

| Part | Polygons | Vertices | Triangles |
|---|---|---|---|
| Antarctica | 26 | 2424 | 3103 |
| Greenland | 10 | 1227 | 1335 |
| Oceania | 44 | 1840 | 2164 |
| Americas | 96 | 8952 | 10801 |
| Eurasia and Africa | 104 | 11086 | 14734 |
| Total | 280 | 25529 | 32137 |

Max edge 1.98 degrees of great circle, file size 1 072 224 bytes.
