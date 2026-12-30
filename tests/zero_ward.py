"""Check the playable geometry in AUMapRuntime's ZIP using only the standard library."""

from collections import deque
from itertools import pairwise
import json
import math
from pathlib import Path
import struct
import sys
from zipfile import ZipFile
import zlib


def require(ok, message):
    if not ok:
        raise ValueError(message)


def edges(paths):
    return [(a, b) for path in paths for a, b in pairwise(path["points"])]


def check_outline(segments, points, label):
    # The exporter may reverse the path or merge it into a neighbouring wall.
    for a, b in pairwise(points):
        require(any((math.dist(a, u) < 0.001 and math.dist(b, v) < 0.001) or
                    (math.dist(a, v) < 0.001 and math.dist(b, u) < 0.001)
                    for u, v in segments), f"Missing {label} edge {a} to {b}")


def check_sprite(package, objects, name, size, ppu, at, pivot, layer):
    matches = [o for o in objects if o["image"] == f"obj_local_images_{name}.png"]
    require(len(matches) == 1, f"Expected one independent {name}.png, found {len(matches)}")
    sprite, = matches
    require(sprite["layer"] == layer and sprite["ppu"] == ppu and sprite["at"] == at,
            f"Unexpected {name} layer, scale or anchor: {sprite}")
    require(math.dist(sprite["pivot"], pivot) < 1e-7, f"Unexpected {name} pivot: {sprite['pivot']}")
    with package.open(sprite["image"]) as stream:
        header = stream.read(24)
    require(len(header) == 24 and header[:8] == b"\x89PNG\r\n\x1a\n" and
            struct.unpack_from(">I4sII", header, 8) == (13, b"IHDR", *size),
            f"Expected {name}.png size {size}")
    return sprite


def png_alpha(png):
    # Non-interlaced RGBA8. PNG filters only refer to the same channel, so
    # checking the exported foreground does not require decoding colors.
    width, height, *fmt = struct.unpack_from(">IIBBBBB", png, 16)
    require(fmt == [8, 6, 0, 0, 0], "Expected non-interlaced RGBA8 town sprites")
    data = bytearray()
    offset = 8
    while offset < len(png):
        size, tag = struct.unpack_from(">I4s", png, offset)
        if tag == b"IDAT":
            data.extend(png[offset + 8:offset + 8 + size])
        offset += size + 12
    stride = 4 * width + 1
    pixels = zlib.decompress(data)
    require(len(pixels) == stride * height, "Invalid PNG scanlines")
    rows = []
    above = bytearray(width)
    for start in range(0, len(pixels), stride):
        kind = pixels[start]
        require(kind <= 4, "Invalid PNG filter")
        row = bytearray(pixels[start + 4:start + stride:4])
        for i, value in enumerate(row):
            left = row[i - 1] if i else 0
            up = above[i]
            if kind == 4:  # Paeth
                corner = above[i - 1] if i else 0
                a, b, c = abs(up - corner), abs(left - corner), abs(left + up - 2 * corner)
                predictor = left if a <= b and a <= c else up if b <= c else corner
            else:
                predictor = (0, left, up, (left + up) // 2)[kind]
            row[i] = (value + predictor) & 255
        rows.append(row)
        above = row
    return rows


def tower_alpha(package, objects):
    city = check_sprite(package, objects, "city", (4000, 4000), 80, [0, 25], [0.5, 1], "back")
    mast = check_sprite(package, objects, "mast", (480, 1080), 120, [6.84, 9.8],
                        [0.5, 0.28], "just")
    require(not any("_city_" in o["image"] for o in objects), "Obsolete split city layers")
    require(math.isclose(mast["z"], mast["at"][1] / 1000) and mast["z"] < city["z"],
            "Tower must sort at its base in front of the city")
    rows = png_alpha(package.read(mast["image"]))
    height, width = len(rows), len(rows[0])
    ox, oy = mast["at"]
    px, py = mast["pivot"]

    def alpha(x, y):
        # Avoid losing a pixel at integer boundaries due to the decimal pivot.
        i = math.floor(round(px * width + (x - ox) * mast["ppu"], 6))
        j = math.floor(round((1 - py) * height + (oy - y) * mast["ppu"], 6))
        # The independent mast does not extend over the rest of the map.
        return rows[j][i] if 0 <= i < width and 0 <= j < height else 0

    for dx, dy in [(.15, 1.05), (-1.35, 1.55), (1.6, 1.55), (.5, 2.55), (.5, 4.05)]:
        require(alpha(ox + dx, oy + dy) >= 200, f"Missing tower detail at offset {dx}, {dy}")
    for x, y in [(4.85, 11.15), (9.35, 11.15), (7.34, 14.85), (0, 0), (8.9, 14.55)]:
        require(alpha(x, y) == 0, f"Unexpected tower foreground at {x}, {y}")
    # The plinth and its painted contact shadow fit in the left roof bay.
    # The truss above it may project over the sidewalk and road.
    for j, row in enumerate(rows):
        y = oy + ((1 - py) * height - j - .5) / mast["ppu"]
        if y > oy + 2 or not any(row):
            continue
        for i in (next(i for i, a in enumerate(row) if a),
                  width - 1 - next(i for i, a in enumerate(reversed(row)) if a)):
            x = ox + (i + .5 - px * width) / mast["ppu"]
            require(4.94 <= x <= 8.82 and 7.89 <= y <= 11.93,
                    f"Mast base outside its mounting bay at {x}, {y}")
    # The beacon, horizontal trusses, and front feet share one vertical axis.
    def axis(y):
        row = rows[round((1 - py) * height + (oy - y) * mast["ppu"])]
        occupied = [i for i, a in enumerate(row) if a >= 200]
        require(occupied, f"Missing mast at y={y}")
        return (occupied[0] + occupied[-1] + 1) / 2

    centres = [axis(oy + dy) for dy in (6.2, 5.28, 4.05, 2.55, -.35, -1.2)]
    require(max(centres) - min(centres) <= 5, f"Tower leans sideways: {centres}")
    return alpha


def reachable(segments, rect):
    # Block a margin around the exported wall segments, including the edges of
    # the cars and debris. Flood from the crossing without jumping diagonals.
    step = 0.05
    clearance = 0.28
    left, bottom, right, top = rect
    width = math.ceil((right - left) / step) + 1
    height = math.ceil((top - bottom) / step) + 1
    grid = bytearray(width * height)

    def point(x, y):
        return round((x - left) / step), round((y - bottom) / step)

    def index(x, y):
        i, j = point(x, y)
        require(0 <= i < width and 0 <= j < height, f"Outside map: {x}, {y}")
        return j * width + i

    for (x, y), (u, v) in segments:
        i0, j0 = point(min(x, u) - clearance, min(y, v) - clearance)
        i1, j1 = point(max(x, u) + clearance, max(y, v) + clearance)
        dx, dy = u - x, v - y
        length2 = dx * dx + dy * dy or 1
        for j in range(max(0, j0), min(height, j1 + 1)):
            b = bottom + j * step - y
            for i in range(max(0, i0), min(width, i1 + 1)):
                a = left + i * step - x
                t = min(1, max(0, (a * dx + b * dy) / length2))
                if (a - dx * t) ** 2 + (b - dy * t) ** 2 <= clearance**2:
                    grid[j * width + i] = 1

    start = index(0, 0)
    require(grid[start] == 0, "The central crossing is blocked")
    grid[start] = 2
    queue = deque([start])
    while queue:
        p = queue.popleft()
        require(p % width not in (0, width - 1) and width <= p < len(grid) - width,
                "The boundary leaks into the backdrop")
        for q in (p - 1, p + 1, p - width, p + width):
            if not grid[q]:
                grid[q] = 2
                queue.append(q)
    return lambda x, y: grid[index(x, y)] == 2


def check_pedestal(obj, walls, can_walk):
    x, y = obj["at"]
    room = obj["console"]["room"]
    # The dropship's narrower console merges with the rear cabin wall.
    cabin = room == "ZWRescue"
    width, top = (0.30, 0.29) if cabin else (0.34, 0.53)
    outline = [(x - width, y + top), (x - width, y + 0.05),
               (x + width, y + 0.05), (x + width, y + top)]
    if not cabin:
        outline.append(outline[0])
    check_outline(walls, outline, room + " pedestal")
    for offset in (0.17, 0.22):
        require(not can_walk(x, y + offset), f"Walkable pedestal in {room} at {x}, {y + offset}")
    # A wall between the usable point and the anchor would block CheckWalls.
    for (u, v), (a, b) in walls:
        if min(u, a) <= x <= max(u, a):
            if u == a:
                clear = max(v, b) < y - 0.45 or min(v, b) > y
            else:
                clear = not y - 0.45 <= v + (x - u) * (b - v) / (a - u) <= y
            require(clear, f"Console in {room} cannot be used from the front")


def check_tower(walls, shadows, can_walk):
    # The building itself is solid. No remnant of the old street-level plinth
    # should block movement or vision between the facade and the north road.
    profile = [(6.21, 14.23), (9.9749, 14.23), (14.11, 10.0949)]
    for segments, label in [(walls, "collision"), (shadows, "shadow")]:
        check_outline(segments, profile, f"radio station {label}")
        for (x, y), (u, v) in segments:
            require(max(x, u) < 6.7 or min(x, u) > 11.2 or
                    max(y, v) < 14.3 or min(y, v) > 15.95,
                    f"Old tower {label} in north passage: {(x, y), (u, v)}")
    for x in (5.4, 6.84, 8.5):
        require(not can_walk(x, 9.8), f"Accessible mast mounting bay at x={x}")
    for step in range(91):
        x = 6.7 + step * 0.05
        for row in range(29):
            y = 14.55 + row * 0.05
            require(can_walk(x, y), f"Blocked behind radio station at {x}, {y}")


def check_hero_sites(cx, cy, radius, can_walk, alpha):
    # Match HeroIntegration.Spawn, including the detour around the antenna.
    sites = []
    for i in range(24):
        angle = -math.pi / 8 if i == 22 else math.tau * i / 24
        x, y = cx - radius * math.sin(angle), cy + radius * math.cos(angle)
        for offset in (0, -0.3636):
            require(can_walk(x, y + offset), f"Blocked hero site {i} at {x}, {y + offset}")
            for dx in (-0.28, 0, 0.28):
                require(alpha(x + dx, y + offset) == 0, f"Tower obscures hero site {i}")
        for j, other in enumerate(sites):
            # Destination measures from the player's feet to the other site's
            # snap origin. Check that distance in both directions as well.
            gap = min(math.dist((x, y + dy), other) for dy in (0, -0.3636, 0.3636))
            require(gap >= 2.0, f"Hero sites {i} and {j} too close for warp ({gap:.3f})")
        sites.append((x, y))
    return sites


def check_minimap(meta, png, outline, consoles, sites):
    # AUMapRuntime uses a top-left pixel origin and world coordinates with Y up.
    rows = png_alpha(png)
    width, height = len(rows[0]), len(rows)
    require(meta["size"] == [width, height], "Minimap PNG dimensions disagree with Minimap.json")
    require(meta["ppu"] == 200 and width % 2 == height % 2 == 0, "Expected a 2x minimap at 200 ppu")
    require(math.isfinite(meta["mapScale"]) and meta["mapScale"] > 0, "Invalid minimap scale")
    scale = meta["ppu"] / meta["mapScale"]
    ox, oy = meta["origin"]
    xs, ys = zip(*outline)
    # Allow for rounding the native raster up before doubling its dimensions.
    padding = (ox / scale + min(xs), (width - ox) / scale - max(xs),
               oy / scale - max(ys), (height - oy) / scale + min(ys))
    require(all(abs(p - 2.65) < 0.25 for p in padding), f"Unexpected minimap margins: {padding}")

    def alpha(point):
        x, y = point
        i, j = math.floor(ox + x * scale), math.floor(oy - y * scale)
        require(0 <= i < width and 0 <= j < height, f"Minimap clips {point}")
        return rows[j][i]

    # Only the narrow dropship extends above the city. Do not depend on the
    # shader's colors or the fill/icons inside the four inaccessible blocks.
    require(alpha((0, 24)) > 0 and alpha((0, 0)) > 0, "Missing dropship or crossing on minimap")
    for point in [(-5, 24), (5, 24), (-23.5, 0), (23.5, 0), (0, -23.5)]:
        require(alpha(point) < 16, f"Unexpected minimap fill outside streets at {point}")
    for obj in consoles:
        require(alpha(obj["at"]) > 0, f"Missing minimap under {obj['console']['room']} task")
    for i, site in enumerate(sites):
        require(alpha(site) > 0, f"Hero site {i} outside visible minimap")
    for label in meta["labels"]:
        name, point = label["systemType"], label["world"]
        require(label["text"].strip(), f"Empty minimap label: {name}")
        if name == "ZWRescue":
            # The narrow ship has a leader line to its name in the right margin.
            require(4 < point[0] < 9 and 23 < point[1] < 26 and alpha((2.5, point[1])) > 0,
                    "Dropship callout is missing or disconnected")
        else:
            require(alpha(point) > 0, f"Misplaced minimap label: {name}")
        gap = min(math.dist(point, obj["at"]) for obj in consoles)
        require(gap >= 3.0, f"Minimap label {name} too close to a task pin ({gap:.2f})")


def verify(path):
    with ZipFile(path) as package:
        require(package.testzip() is None, "Corrupt map ZIP")
        def read(name):
            return json.loads(package.read(name))
        manifest = read("MapManifest.json")
        require(manifest["name"] == "tanuki.hero.zeroWard", "Unexpected map")
        require(set(manifest["files"]) <= set(package.namelist()), "Missing map files")
        rooms = read(manifest["rooms"])["rooms"]
        minimap = read(manifest["minimap"])
        minimap_png = package.read(minimap["image"])
        labels = minimap["labels"]
        systems = read(manifest["definition"])["systemTypes"]
        scene, = [read(obj["file"]) for obj in manifest["objects"] if obj["kind"] == "room"]
        for image in [scene["image"], minimap["image"], *(r["minimap"]["image"] for r in rooms)]:
            require(image in package.namelist(), f"Missing map image {image}")
        for obj in scene["objects"]:
            require(obj["image"] in package.namelist(), f"Missing sprite {obj['image']}")
        alpha = tower_alpha(package, scene["objects"])

    walls = edges(scene["walls"])
    can_walk = reachable(walls, manifest["ground"]["rect"])
    check_tower(walls, edges(scene["shadows"]), can_walk)
    names = {r["systemType"] for r in rooms}
    require(len(names) == len(rooms) == len(labels) == len(systems) == 10, "Expected 10 distinct zones")
    require({label["systemType"] for label in labels} == {s["name"] for s in systems} == names,
            "Room definitions and minimap do not match")
    for system in systems:
        require(all(system["text"].get(lang, "").strip() for lang in ("Japanese", "English")),
                f"Missing room name: {system['name']}")
    for x, y in [(0, 20), (0, 23), (0, 26), (0, -18), (-18, 0), (18, 0)]:
        require(can_walk(x, y), f"Route blocked at {x}, {y}")
    for x in (-8, 8):
        for y in (-8, 8):
            require(not can_walk(x, y), f"Accessible ruined block at {x}, {y}")
    consoles = [o for o in scene["objects"] if "console" in o]
    groups = manifest["tasks"]
    require(len(groups["short"]) == len(consoles) == 9 and len(groups["common"]) == len(groups["long"]) == 1,
            "Expected 9 short, 1 common and 1 long task on 9 consoles")
    tasks = groups["short"] + groups["common"] + groups["long"]
    require(len({t["taskType"] for t in tasks}) == 11, "Duplicate task type")
    require({t["startAt"] for t in groups["short"]} == names - {"ZWEpicenter"},
            "Each zone outside the central crossing needs a short task")
    for task in tasks:
        matches = [o for o in consoles if task["taskType"] in o["console"]["taskTypes"]]
        require(len(matches) == 1, f"No unique console for {task['taskType']}")
        obj, = matches
        x, y = obj["at"]
        require(obj["console"]["room"] == task["startAt"] in names, f"Room mismatch: {task}")
        require(can_walk(x, y - 0.45) and obj["console"]["usableDistance"] >= 0.45,
                f"Cannot approach {task['taskType']} at {obj['at']}")
    for obj in consoles:
        check_pedestal(obj, walls, can_walk)
    cx, cy = manifest["spawn"]["center"]
    radius = manifest["spawn"]["radius"]
    require((cx, cy, radius) == (0, 0, 18.5), "Ward Zero spawn ring changed")
    sites = check_hero_sites(cx, cy, radius, can_walk, alpha)
    check_minimap(minimap, minimap_png, scene["minimap"]["fill"][0], consoles, sites)
    # Keep testing unmodified ShipStatus circles and the 12-site fallback.
    blocked = []
    for n in range(1, 25):
        for i in range(n):
            angle = 2 * math.pi * i / n
            x, y = cx - radius * math.sin(angle), cy + radius * math.cos(angle)
            for offset in ((0, -0.3636) if n in (12, 24) else (0,)):
                if not can_walk(x, y + offset):
                    blocked.append((n, i, round(x, 2), round(y + offset, 2)))
    require(not blocked, f"Blocked spawns (count, index, x, y): {blocked}")
    print("OK: 10 zones, 11 tasks (9 short), 9 console pedestals, dropship, city and mast sprites, "
          "rooftop mast, station collision/shadow and north passage, 2x minimap and marker alignment, "
          "24 hero spawn/warp sites, 12 fallback sites and 1-24 player circles")


if __name__ == "__main__":
    verify(Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[1] / "dist/ZeroWard.zip")
