"""Generate the non-playable land of the whole Earth, triangulated for the globe, from Natural Earth.

Everything that is not one of the playable countries of countries.json (every continent, Russia,
the Middle East, Greenland, Antarctica, ...) is written to Assets/Resources/Europe/world_land.json
in geographic degrees, in the format read by Assets/Scripts/Runtime/Game/WorldLand.cs.
See docs/europe/WORLD_LAND.md.
"""

import argparse
import hashlib
import json
import math
from collections import defaultdict
from pathlib import Path
from urllib.request import urlopen

import numpy as np
import shapely
from pyproj import Geod, Transformer
from shapely.geometry import LineString, Point, Polygon, box, shape
from shapely.geometry.polygon import orient


SOURCE_VERSION = "v5.1.2"
# The same pinned file as tools/generate_europe.py: its borders are the ones the playable
# countries were cut from, so the grey land meets them without a seam.
SOURCES = {
    "ne_10m_admin_0_countries_ukr":
        "28a1a17d7327cad576083d5122b867843f957468b1bb11168ded23fd5aea342e",
}
DATASET = "ne_10m_admin_0_countries_ukr"
ORIGIN = (4321000, 3000000)
PROJECT = Path(__file__).resolve().parents[1]
COUNTRIES = PROJECT / "Assets/Resources/Europe/countries.json"
TO_MAP = Transformer.from_crs("EPSG:4326", "EPSG:3035", always_xy=True)
TO_GEO = Transformer.from_crs("EPSG:3035", "EPSG:4326", always_xy=True)
GEOD = Geod(ellps="WGS84")

# A source polygon is playable when this share of its area lies on the playable countries.
PLAYABLE_SHARE = 0.5
PLAYABLE_MATCH_KM = 2.0
# Lon/lat window around Europe where the source polygons are compared with the playable ones.
EUROPE_WINDOW = (-45.0, 20.0, 80.0, 86.0)
SOUTH_CLIP_DEG = -85.0
ISLAND_MIN_KM2 = 1000.0
# Well known islands kept below ISLAND_MIN_KM2 (a point inside each, lon, lat).
FAMOUS_ISLAND_MIN_KM2 = 300.0
FAMOUS_ISLANDS = {
    "Madeira": (-16.95, 32.75), "Sao Miguel": (-25.5, 37.78),
    "Singapore": (103.82, 1.35), "Bahrain": (50.55, 26.05), "Faroe Islands": (-6.98, 62.1),
}
# The country layer covers the lakes, so its holes are gaps between countries (Abyei, ...).
# Only the Caspian Sea (about 370 000 km2) is large enough to stay open.
LAKE_MIN_KM2 = 100000.0
# Douglas-Peucker tolerance in degrees (about 15 km of latitude), smaller for small islands.
SIMPLIFY_DEG = 0.14
SMALL_SIMPLIFY_FACTOR = 0.12
# Border work, in km of EPSG:3035 around the playable countries.
BORDER_ZONE_KM = 40.0
UNDERLAP_KM = 8.0
COAST_INSET_KM = 3.0
COAST_SLACK_KM = 2.0
BORDER_SIMPLIFY_KM = 1.0
# Triangulation: rows of ROW_DEG latitude, cells about ROW_DEG wide on the sphere, so every
# triangle edge spans at most the cell diagonal (about 2 degrees of great circle).
ROW_DEG = 1.4
DIGITS = 3
GRID_CLEAN_DEG = 0.004
# Rings smaller than this (deg2) are slivers left by rounding, not coastlines.
RING_MIN_DEG2 = 1e-4

# Parts, by the representative point of each land polygon (first match wins).
GROUPS = ["Antarctica", "Greenland", "Oceania", "Americas", "Eurasia and Africa"]


def features(dataset, cache_dir):
    cache_path = cache_dir / f"painter-{dataset}_{SOURCE_VERSION}.geojson"
    if not cache_path.exists():
        url = (f"https://raw.githubusercontent.com/nvkelso/natural-earth-vector/"
               f"{SOURCE_VERSION}/geojson/{dataset}.geojson")
        with urlopen(url, timeout=120) as response:
            data = response.read()
        if hashlib.sha256(data).hexdigest() != SOURCES[dataset]:
            raise ValueError(f"Unexpected content from {url}")
        cache_path.write_bytes(data)
    data = cache_path.read_bytes()
    if hashlib.sha256(data).hexdigest() != SOURCES[dataset]:
        raise ValueError(f"Unexpected content in {cache_path}")
    return json.loads(data)["features"]


def polygon_parts(geometry):
    if geometry.is_empty:
        return
    if geometry.geom_type == "Polygon":
        yield geometry
    elif hasattr(geometry, "geoms"):
        for part in geometry.geoms:
            yield from polygon_parts(part)


def project_xy(coords):
    east, north = TO_MAP.transform(coords[:, 0], coords[:, 1])
    return np.column_stack([(east - ORIGIN[0]) / 1000, (north - ORIGIN[1]) / 1000])


def unproject_xy(coords):
    return np.column_stack(TO_GEO.transform(coords[:, 0] * 1000 + ORIGIN[0],
                                            coords[:, 1] * 1000 + ORIGIN[1]))


def to_map(geometry_deg):
    return shapely.make_valid(shapely.transform(geometry_deg, project_xy))


def to_geo(geometry_km):
    # Short segments first, so straight lines in EPSG:3035 stay close to straight lines in degrees.
    return shapely.make_valid(shapely.transform(shapely.segmentize(geometry_km, 10.0), unproject_xy))


def area_km2(polygon):
    return abs(GEOD.geometry_area_perimeter(polygon)[0]) / 1e6


def load_playable(path):
    countries = json.loads(path.read_text(encoding="utf-8"))["countries"]
    polygons = []
    for country in countries:
        for part in country["parts"]:
            polygons.append(Polygon([(p["x"], p["y"]) for p in part["outer"]],
                                    [[(p["x"], p["y"]) for p in hole["points"]]
                                     for hole in part["holes"]]))
    return {country["code"] for country in countries}, shapely.union_all(polygons)


def split_land(cache_dir, codes, playable):
    """Source polygons that are not drawn as playable countries, in degrees."""
    window = box(*EUROPE_WINDOW)
    match_area = playable.buffer(PLAYABLE_MATCH_KM)
    shapely.prepare(match_area)
    land, kept_codes = [], set()
    for feature in features(DATASET, cache_dir):
        code = feature["properties"]["ISO_A2_EH"]
        for polygon in polygon_parts(shapely.make_valid(shape(feature["geometry"]))):
            if window.contains(polygon.representative_point()):
                mapped = to_map(polygon)
                if mapped.area > 0 and match_area.intersects(mapped) and (
                        mapped.intersection(match_area).area >= PLAYABLE_SHARE * mapped.area):
                    kept_codes.add(code)
                    continue
            land.append(polygon)
    strangers = kept_codes - codes
    if strangers:
        print(f"note: polygons of {sorted(strangers)} lie on the playable countries")
    return land


def clean_land(land):
    world = shapely.union_all(land, grid_size=1e-6)
    world = world.intersection(box(-180, SOUTH_CLIP_DEG, 180, 90))
    kept = []
    for polygon in polygon_parts(world):
        size = area_km2(polygon)
        famous = any(polygon.contains(Point(p)) for p in FAMOUS_ISLANDS.values())
        if size < ISLAND_MIN_KM2 and not (famous and size >= FAMOUS_ISLAND_MIN_KM2):
            continue
        holes = [hole for hole in polygon.interiors if area_km2(Polygon(hole)) >= LAKE_MIN_KM2]
        kept.append(Polygon(polygon.exterior, holes))
    return shapely.MultiPolygon(kept)


def simplify_land(world):
    simplified = []
    for polygon in world.geoms:
        tolerance = min(SIMPLIFY_DEG, SMALL_SIMPLIFY_FACTOR * math.sqrt(Polygon(polygon.exterior).area))
        simplified.append(shapely.make_valid(polygon.simplify(tolerance, preserve_topology=True)))
    return shapely.union_all(simplified)


def fit_borders(simplified, world, playable):
    """Makes the grey land reach under the playable countries along land borders, never past their coasts.

    In EPSG:3035 km around the playable countries P, with N the unsimplified non-playable land:
    fill = (N within the border zone) + (N grown by UNDERLAP_KM, kept COAST_INSET_KM inside P),
    cut = the border zone minus (N grown by COAST_SLACK_KM) minus (P shrunk by COAST_INSET_KM).
    The grey land is (simplified + fill) - cut: no gap along a land border, and the simplified
    coast cannot stick out into the sea next to a playable coast.
    """
    zone = playable.buffer(BORDER_ZONE_KM)
    near = to_map(world.intersection(box(*EUROPE_WINDOW)))
    near = near.intersection(playable.buffer(BORDER_ZONE_KM + UNDERLAP_KM + 5))
    inset = playable.buffer(-COAST_INSET_KM)
    fill = shapely.union(near.intersection(zone), near.buffer(UNDERLAP_KM).intersection(inset))
    fill = fill.simplify(BORDER_SIMPLIFY_KM, preserve_topology=True)
    cut = zone.difference(near.buffer(COAST_SLACK_KM)).difference(inset)
    land = shapely.union(simplified, to_geo(fill)).difference(to_geo(cut))
    land = land.intersection(box(-180, SOUTH_CLIP_DEG, 180, 90))
    # Snap to the output grid, then drop the near-collinear points the snapping leaves, so the
    # rounded triangles do not fold.
    land = shapely.set_precision(shapely.make_valid(land), 10 ** -DIGITS)
    kept = []
    for polygon in polygon_parts(land):
        if area_km2(polygon) < FAMOUS_ISLAND_MIN_KM2:
            continue
        holes = [hole for hole in polygon.interiors if area_km2(Polygon(hole)) >= LAKE_MIN_KM2]
        polygon = Polygon(polygon.exterior, holes).simplify(GRID_CLEAN_DEG, preserve_topology=True)
        kept.extend(orient(part) for part in polygon_parts(shapely.make_valid(polygon)))
    return kept


def group_of(polygon):
    x, y = polygon.representative_point().coords[0]
    if y < -58:
        return "Antarctica"
    if polygon.bounds[0] >= -75 and x <= -10 and 59.5 <= y <= 84:
        return "Greenland"
    if y < 0 and (x > 129 or x < -120):
        return "Oceania"
    if x < -33 and not (x < -168 and y > 62):
        return "Americas"
    return "Eurasia and Africa"


def row_width(lat0, lat1):
    """Longitude width of the cells of one row: a power of two times ROW_DEG, about square on the sphere."""
    equatorward = 0.0 if lat0 < 0 < lat1 else min(abs(lat0), abs(lat1))
    factor = 1
    while factor * 2 * ROW_DEG * math.cos(math.radians(equatorward)) <= ROW_DEG and factor < 64:
        factor *= 2
    return factor * ROW_DEG


def cells(polygon):
    """The polygon cut by the latitude rows and the longitude columns, noded once so neighbours share edges."""
    minx, miny, maxx, maxy = polygon.bounds
    lines = []
    for k in range(math.floor(miny / ROW_DEG), math.ceil(maxy / ROW_DEG) + 1):
        lat0, lat1 = round(k * ROW_DEG, 9), round((k + 1) * ROW_DEG, 9)
        if lat1 <= miny or lat0 >= maxy:
            continue
        if miny < lat0 < maxy:
            lines.append(LineString([(minx - 1, lat0), (maxx + 1, lat0)]))
        width = row_width(lat0, lat1)
        for j in range(math.floor((minx + 180) / width), math.ceil((maxx + 180) / width) + 1):
            lon = round(-180 + j * width, 9)
            if minx < lon < maxx:
                lines.append(LineString([(lon, lat0), (lon, lat1)]))
    if not lines:
        return [polygon]
    noded = shapely.union_all([polygon.boundary, *lines])
    faces = shapely.get_parts(shapely.polygonize(shapely.get_parts(noded)))
    inside = [face for face in faces if polygon.contains(face.representative_point())]
    if not math.isclose(sum(face.area for face in inside), polygon.area, rel_tol=1e-7, abs_tol=1e-7):
        raise ValueError("Grid cells do not cover the source polygon")
    return inside


def signed_area(a, b, c):
    return ((b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])) / 2


def mesh_part(polygons):
    vertices, lookup, indices = [], {}, []
    area, skipped = 0.0, 0
    for polygon in polygons:
        faces = cells(polygon)
        for collection in shapely.constrained_delaunay_triangles(np.array(faces, dtype=object)):
            for triangle in shapely.get_parts(collection):
                corners = []
                for x, y in list(orient(triangle).exterior.coords)[:-1]:
                    key = (round(x, DIGITS), round(y, DIGITS))
                    if key not in lookup:
                        lookup[key] = len(vertices)
                        vertices.append(key)
                    corners.append(lookup[key])
                a, b, c = (vertices[i] for i in corners)
                if len(set(corners)) < 3 or signed_area(a, b, c) <= 1e-9:
                    skipped += 1
                    continue
                indices.extend(corners)
                area += signed_area(a, b, c)
    source = sum(polygon.area for polygon in polygons)
    if not math.isclose(area, source, rel_tol=1e-3):
        raise ValueError(f"Triangles cover {area:.3f} deg2 instead of {source:.3f}")
    if skipped:
        print(f"  ({skipped} triangles flattened by the rounding skipped)")
    # Drop the vertices of skipped triangles.
    used = sorted(set(indices))
    remap = {old: new for new, old in enumerate(used)}
    return [vertices[i] for i in used], [remap[i] for i in indices]


def boundary_rings(vertices, indices):
    """Coastline rings: the triangle edges used once, chained in triangle order (outer rings CCW, holes CW)."""
    count = defaultdict(int)
    for i in range(0, len(indices), 3):
        tri = indices[i:i + 3]
        for k in range(3):
            count[(tri[k], tri[(k + 1) % 3])] += 1
    outgoing = defaultdict(list)
    for (a, b) in count:
        if (b, a) not in count:
            outgoing[a].append(b)
    rings = []
    while outgoing:
        start = next(iter(outgoing))
        ring, here = [start], start
        while True:
            following = outgoing[here].pop()
            if not outgoing[here]:
                del outgoing[here]
            if following == start:
                break
            ring.append(following)
            here = following
            if here not in outgoing:
                raise ValueError("Open coastline ring")
        if len(ring) >= 3 and abs(Polygon([vertices[i] for i in ring]).area) >= RING_MIN_DEG2:
            rings.append(ring)
    return rings


def great_circle_deg(a, b):
    lon1, lat1, lon2, lat2 = map(math.radians, (*a, *b))
    h = (math.sin((lat2 - lat1) / 2) ** 2
         + math.cos(lat1) * math.cos(lat2) * math.sin((lon2 - lon1) / 2) ** 2)
    return math.degrees(2 * math.asin(min(1.0, math.sqrt(h))))


def flat(points):
    return [coordinate for point in points for coordinate in point]


def export(cache_dir, output, preview):
    codes, playable = load_playable(COUNTRIES)
    world = clean_land(split_land(cache_dir, codes, playable))
    land = fit_borders(simplify_land(world), world, playable)
    groups = defaultdict(list)
    for polygon in land:
        groups[group_of(polygon)].append(polygon)
    parts, stats = [], {"edge_flat": 0.0, "edge_sphere": 0.0, "vertices": 0, "triangles": 0}
    for name in GROUPS:
        if not groups[name]:
            continue
        vertices, indices = mesh_part(groups[name])
        rings = boundary_rings(vertices, indices)
        for i in range(0, len(indices), 3):
            tri = [vertices[j] for j in indices[i:i + 3]]
            for k in range(3):
                a, b = tri[k], tri[(k + 1) % 3]
                stats["edge_flat"] = max(stats["edge_flat"], math.dist(a, b))
                stats["edge_sphere"] = max(stats["edge_sphere"], great_circle_deg(a, b))
        stats["vertices"] += len(vertices)
        stats["triangles"] += len(indices) // 3
        print(f"  {name}: {len(groups[name])} polygons, {len(vertices)} vertices, "
              f"{len(indices) // 3} triangles, {len(rings)} rings")
        parts.append({"name": name, "v": flat(vertices), "t": indices,
                      "rings": [{"p": flat(vertices[j] for j in ring)} for ring in rings]})
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(
        '{\n"source":"Natural Earth 1:10m admin-0 countries (Ukraine view), vector v5.1.2, '
        'public domain; playable countries of countries.json removed",\n"parts":[\n'
        + ",\n".join(json.dumps(part, separators=(",", ":")) for part in parts)
        + "\n]}\n",
        encoding="utf-8",
    )
    print(f"{len(parts)} parts, {stats['vertices']} vertices, {stats['triangles']} triangles, "
          f"max edge {stats['edge_flat']:.3f} deg lon/lat, {stats['edge_sphere']:.3f} deg great circle, "
          f"{output.stat().st_size:,} bytes")
    if preview:
        draw_preview(parts, playable, preview)


def draw_preview(parts, playable, path):
    from PIL import Image, ImageDraw

    views = {"world": ((-180, -90, 180, 90), 8), "europe": ((-30, 28, 65, 75), 40)}
    playable_geo = to_geo(playable)
    for label, ((x0, y0, x1, y1), scale) in views.items():
        image = Image.new("RGB", (int((x1 - x0) * scale), int((y1 - y0) * scale)), (24, 48, 90))
        draw = ImageDraw.Draw(image)

        def pixel(lon, lat):
            return ((lon - x0) * scale, (y1 - lat) * scale)

        for part in parts:
            v = part["v"]
            for i in range(0, len(part["t"]), 3):
                draw.polygon([pixel(v[2 * j], v[2 * j + 1]) for j in part["t"][i:i + 3]],
                             fill=(150, 150, 150))
        for part in parts:
            for ring in part["rings"]:
                p = ring["p"]
                points = [pixel(p[2 * k], p[2 * k + 1]) for k in range(len(p) // 2)]
                draw.line(points + points[:1], fill=(90, 90, 90), width=1)
        # The playable countries are drawn last, on top, as on the globe.
        for polygon in polygon_parts(playable_geo):
            draw.polygon([pixel(x, y) for x, y in polygon.exterior.coords], fill=(230, 160, 60))
            for hole in polygon.interiors:
                draw.polygon([pixel(x, y) for x, y in hole.coords], fill=(24, 48, 90))
        target = path.with_name(f"{path.stem}_{label}{path.suffix}")
        image.save(target)
        print(f"preview {target}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cache-dir", type=Path, required=True)
    parser.add_argument("--output", type=Path,
                        default=PROJECT / "Assets/Resources/Europe/world_land.json")
    parser.add_argument("--preview", type=Path,
                        help="optional PNG path; writes <name>_world.png and <name>_europe.png (needs Pillow)")
    args = parser.parse_args()
    args.cache_dir.mkdir(parents=True, exist_ok=True)
    export(args.cache_dir, args.output, args.preview)
