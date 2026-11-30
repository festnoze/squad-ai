"""Check Assets/Resources/Europe/countries.json: validity, shared borders, vertex counts.

Usage:
    python tools/check_europe_geometry.py [--before path/to/previous/countries.json]

Without --before it checks validity and prints the vertex counts. With --before it also
compares the adjacency graph (pairs of countries sharing at least one exact edge) and prints
the before and after vertex counts. Exit code 1 when a check fails.
"""

import argparse
import json
import sys
from collections import defaultdict
from pathlib import Path

from shapely.geometry import Polygon
from shapely.validation import explain_validity

PROJECT = Path(__file__).resolve().parents[1]
DEFAULT = PROJECT / "Assets/Resources/Europe/countries.json"
QUANTUM = 1000  # coordinates are in km with 1 m precision


def key(point):
    return (round(point["x"] * QUANTUM), round(point["y"] * QUANTUM))


def rings(part):
    yield part["outer"]
    for hole in part.get("holes", []):
        yield hole["points"]


def load(path):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    countries = data["countries"]
    problems, shared, counts, unique = [], defaultdict(set), {}, set()
    for country in countries:
        code = country["code"]
        ring_vertices = 0
        for part in country["parts"]:
            for ring in rings(part):
                ring_vertices += len(ring)
                for point in ring:
                    unique.add(key(point))
                for i, point in enumerate(ring):
                    a, b = key(point), key(ring[(i + 1) % len(ring)])
                    if a != b:
                        shared[(a, b) if a < b else (b, a)].add(code)
            polygon = Polygon([(p["x"], p["y"]) for p in part["outer"]],
                              [[(p["x"], p["y"]) for p in hole["points"]] for hole in part.get("holes", [])])
            if not polygon.is_valid:
                problems.append(f"{code} part invalid: {explain_validity(polygon)}")
        level = [(p["x"], p["y"]) for p in country["level"]]
        if any(level[i] == level[(i + 1) % len(level)] for i in range(len(level))):
            problems.append(f"{code} level has repeated consecutive vertices")
        if not Polygon(level).is_valid:
            problems.append(f"{code} level invalid: {explain_validity(Polygon(level))}")
        counts[code] = {"parts_rings": ring_vertices, "level": len(level)}
    pairs = {tuple(sorted(owners)) for owners in shared.values() if len(owners) == 2}
    return {"countries": len(countries), "problems": problems, "pairs": pairs,
            "rings": sum(c["parts_rings"] for c in counts.values()),
            "unique": len(unique), "level": sum(c["level"] for c in counts.values()), "per": counts}


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("path", nargs="?", default=str(DEFAULT))
    parser.add_argument("--before", help="previous countries.json, for the adjacency comparison")
    args = parser.parse_args()
    after = load(args.path)
    ok = not after["problems"]
    print(f"countries={after['countries']} rings={after['rings']} unique_atlas_vertices={after['unique']} "
          f"level_vertices={after['level']} adjacency_pairs={len(after['pairs'])}")
    for problem in after["problems"]:
        print("FAIL", problem)
    if args.before:
        before = load(args.before)
        same = before["pairs"] == after["pairs"]
        ok = ok and same
        print(f"before: rings={before['rings']} unique_atlas_vertices={before['unique']} "
              f"level_vertices={before['level']} adjacency_pairs={len(before['pairs'])}")
        print("adjacency unchanged" if same else
              f"FAIL adjacency changed: lost={sorted(before['pairs'] - after['pairs'])} "
              f"gained={sorted(after['pairs'] - before['pairs'])}")
    print("OK" if ok else "FAILED")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
