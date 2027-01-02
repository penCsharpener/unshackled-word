#!/usr/bin/env python3
"""Builds src/assets/maps/basemap.json, the outlines behind PlaceMap (roadmap 0048.4).

Source: Natural Earth 1:10m, tag v5.1.2, public domain. Needed only to change the map, never at build time or at runtime.
Download these three files into a new empty directory and check the hashes below (the script refuses other files):

  https://raw.githubusercontent.com/nvkelso/natural-earth-vector/v5.1.2/geojson/<name>.geojson

  python3 -I src/UnshackledWord.Web/scripts/build-basemap.py <directory> src/UnshackledWord.Web/src/assets/maps/basemap.json

Each layer is one SVG path in 1/1000 degree, x = longitude, y = latitude (north is up, PlaceMap flips it).
Left out: borders, cities, reservoirs and canals, because a reader of the Bible would take them for ancient.
"""

import gzip
import hashlib
import json
import math
import sys
from pathlib import Path

LAND, LAKES, RIVERS = "ne_10m_land", "ne_10m_lakes", "ne_10m_rivers_lake_centerlines"
SHA256 = {
    LAND: "1ac90796408bc6ad6911d69448485d3c4dbf2190370080368a09976e1c9f7416",
    LAKES: "2d036f53dedec578001c5c30c2959ee7d4eebc1306900fa4367c49929ec8f2d9",
    RIVERS: "bb854a900ecbd3b408df46d5e16e3e0f974ba55993f9d8b5c26e855273c0905a",
}

# One degree more than the largest section of lib/bible/places.ts on every side, so that no cut edge is visible.
WEST, SOUTH, EAST, NORTH = 6, 21, 56, 47
# The section "Israel" is shown about ten times larger and keeps more detail.
DETAIL = (33, 29, 38, 35)
TOLERANCE, DETAIL_TOLERANCE = 0.012, 0.001
MODERN_LAKES = {"Lake Razazah"}  # flooded in the 20th century, but not marked as a reservoir
MAX_GZIP = 80_000


def load(directory, name):
    data = (directory / f"{name}.geojson").read_bytes()
    if hashlib.sha256(data).hexdigest() != SHA256[name]:
        sys.exit(f"{name}.geojson is not the file of v5.1.2")
    return [f for f in json.loads(data)["features"] if f["geometry"] and f["geometry"]["coordinates"]]


def parts(feature, single):
    """The polygons or lines of a feature; `single` is the geometry type without 'Multi'."""
    geometry = feature["geometry"]
    return [geometry["coordinates"]] if geometry["type"] == single else geometry["coordinates"]


def clip_ring(ring):
    """Sutherland-Hodgman against the box."""
    for axis, limit, sign in ((0, WEST, 1), (0, EAST, -1), (1, SOUTH, 1), (1, NORTH, -1)):
        result = []
        for a, b in zip(ring, ring[1:] + ring[:1]):
            inside_a, inside_b = (a[axis] - limit) * sign >= 0, (b[axis] - limit) * sign >= 0
            if inside_a:
                result.append(a)
            if inside_a != inside_b:
                t = (limit - a[axis]) / (b[axis] - a[axis])
                result.append([a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1])])
        ring = result
        if not ring:
            break
    return ring


def clip_line(line):
    """The stretches inside the box, each with its neighbour outside."""
    runs, run = [], []
    inside = [WEST <= x <= EAST and SOUTH <= y <= NORTH for x, y in line]
    for i, point in enumerate(line):
        if any(inside[max(i - 1, 0) : i + 2]):
            run.append(point)
        elif run:
            runs.append(run)
            run = []
    return [r for r in [*runs, run] if len(r) > 1]


def weight(point):
    west, south, east, north = DETAIL
    detailed = west <= point[0] <= east and south <= point[1] <= north
    return 1 / (DETAIL_TOLERANCE if detailed else TOLERANCE)


def distance(p, a, b):
    """Distance to the segment in degrees, longitudes shortened for the latitude."""
    k = math.cos(math.radians(p[1]))
    px, py, bx, by = (p[0] - a[0]) * k, p[1] - a[1], (b[0] - a[0]) * k, b[1] - a[1]
    length = bx * bx + by * by
    t = max(0, min(1, (px * bx + py * by) / length)) if length else 0
    return math.hypot(px - t * bx, py - t * by)


def simplify(line):
    """Douglas-Peucker with a finer tolerance inside DETAIL."""
    keep = {0, len(line) - 1}
    stack = [(0, len(line) - 1)]
    while stack:
        first, last = stack.pop()
        if last - first < 2:
            continue
        off, index = max(
            (distance(line[i], line[first], line[last]) * weight(line[i]), i) for i in range(first + 1, last)
        )
        if off > 1:
            keep.add(index)
            stack += [(first, index), (index, last)]
    return [line[i] for i in sorted(keep)]


def to_path(line, closed):
    points = [(round(x * 1000), round(y * 1000)) for x, y in line]
    points = [p for i, p in enumerate(points) if i == 0 or p != points[i - 1]]
    if closed and points[0] == points[-1]:
        points.pop()
    if len(points) < (3 if closed else 2):
        return ""
    steps = [f"{b[0] - a[0]} {b[1] - a[1]}" for a, b in zip(points, points[1:])]
    path = f"M{points[0][0]} {points[0][1]}l{' '.join(steps)}{'z' if closed else ''}"
    return path.replace(" -", "-")


def polygons(features):
    rings = (ring for f in features for polygon in parts(f, "Polygon") for ring in polygon)
    clipped = (clip_ring(ring[:-1]) for ring in rings)
    return "".join(to_path(simplify([*ring, ring[0]]), True) for ring in clipped if ring)


def lines(features):
    clipped = (run for f in features for line in parts(f, "LineString") for run in clip_line(line))
    return "".join(to_path(simplify(run), False) for run in clipped)


def main():
    source, target = Path(sys.argv[1]), Path(sys.argv[2])
    lakes = [
        f
        for f in load(source, LAKES)
        if f["properties"]["featurecla"] != "Reservoir" and f["properties"]["name"] not in MODERN_LAKES
    ]
    rivers = [
        f
        for f in load(source, RIVERS)
        if not any(word in (f["properties"]["name"] or "") for word in ("Canal", "Csatorna"))
    ]
    basemap = {
        "origin": "Made with Natural Earth 1:10m v5.1.2 (naturalearthdata.com), public domain. "
        "Clipped and simplified by scripts/build-basemap.py; do not edit by hand.",
        "land": polygons(load(source, LAND)),
        "lakes": polygons(lakes),
        "rivers": lines(rivers),
    }
    text = json.dumps(basemap, indent=2) + "\n"
    size = len(gzip.compress(text.encode()))
    if size > MAX_GZIP:
        sys.exit(f"{size} bytes gzipped, more than {MAX_GZIP}")
    target.write_text(text, newline="\n")
    print(f"{len(text)} bytes, {size} gzipped;", {k: len(v) for k, v in basemap.items()})


main()
