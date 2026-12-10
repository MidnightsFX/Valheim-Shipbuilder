"""Suggests each carving's entry for Carvings.Prow and Carvings.Stern, and draws a sheet to check them by eye.

Usage: python measure.py [--sheet carving-fit.png] <carving.glb> ...

Give it the .glb AssetForge publishes beside each carving's .fbx. For each it prints (turn, plinth):
- turn: degrees about the vertical that bring the side its stem bends toward as it rises to +z, outboard. On a
  scroll that side carries the curl's outer arc, which faces outboard as on the old ships. A head should face
  its snout outboard instead, and AssetForge draws heads facing its front camera, +z in the .glb, so a head
  takes 0 whatever this says. The blue arrow on the sheet shows the side that will face outboard.
- plinth: the share of the height below the first level where the carving is clearly narrower than at its
  foot, which is where a plinth ends. A carving modelled without a plinth needs 0; check the red line.

Unity imports a glTF-convention model with x mirrored, so a top overhanging +x in the .glb overhangs -x in
the game.
"""
import json
import struct
import sys

import numpy as np
from PIL import Image, ImageDraw

TYPES = {5126: np.float32, 5125: np.uint32, 5123: np.uint16}
WIDTHS = {"VEC3": 3, "VEC2": 2, "SCALAR": 1}


def load(path):
    """The vertices, triangles and texture coordinates (None if it has none) of the mesh named LOD0, or of the
    largest mesh."""
    data = open(path, "rb").read()
    length = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + length])
    binary = data[20 + length + 8:]

    def accessor(i):
        a = doc["accessors"][i]
        view = doc["bufferViews"][a["bufferView"]]
        start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        count = a["count"] * WIDTHS[a["type"]]
        return np.frombuffer(binary, TYPES[a["componentType"]], count, start).reshape(a["count"], -1)

    meshes = []
    for node in doc["nodes"]:
        if "mesh" not in node:
            continue
        prim = doc["meshes"][node["mesh"]]["primitives"][0]
        vertices = accessor(prim["attributes"]["POSITION"]).astype(np.float64)
        uvs = accessor(prim["attributes"]["TEXCOORD_0"]).astype(np.float64) if "TEXCOORD_0" in prim["attributes"] else None
        meshes.append(("lod0" in node.get("name", "").lower(), len(vertices), vertices, accessor(prim["indices"]).reshape(-1, 3), uvs))
    return max(meshes, key=lambda m: (m[0], m[1]))[2:]


def section(vertices, triangles, y):
    """The bounds, x and z, of where the level plane at y cuts the mesh."""
    points = []
    for j in range(3):
        a = vertices[triangles[:, j]]
        b = vertices[triangles[:, (j + 1) % 3]]
        crossing = ((a[:, 1] - y) * (b[:, 1] - y) <= 0) & (np.abs(a[:, 1] - b[:, 1]) > 1e-9)
        a, b = a[crossing], b[crossing]
        f = (y - a[:, 1]) / (b[:, 1] - a[:, 1])
        points.append(a[:, [0, 2]] + (b[:, [0, 2]] - a[:, [0, 2]]) * f[:, None])
    points = np.concatenate(points)
    return points.min(0), points.max(0)


def fit(vertices, triangles):
    y = vertices[:, 1]
    low, height = y.min(), np.ptp(y)
    top = vertices[y >= low + 0.6 * height]
    axis = 0 if np.ptp(top[:, 0]) > np.ptp(top[:, 2]) else 2
    column = 0 if axis == 0 else 1

    foot_min, foot_max = section(vertices, triangles, low + 0.01 * height)
    foot = foot_max - foot_min
    plinth = 0.0
    for percent in range(2, 36):
        size_min, size_max = section(vertices, triangles, low + percent / 100 * height)
        if np.any(size_max - size_min < 0.85 * foot):
            plinth = percent / 100
            break

    def centre(share):
        lowest, highest = section(vertices, triangles, low + share * height)
        return (lowest[column] + highest[column]) / 2

    start = centre(plinth + 0.02)
    lean = max((centre(share) - start for share in (0.3, 0.45, 0.6, 0.75)), key=abs)
    toward_plus = lean > 0
    turn = {(0, True): 90, (0, False): -90, (2, True): 0, (2, False): 180}[(axis, toward_plus)]
    return turn, plinth, axis, toward_plus


def tile(vertices, axis, toward_plus, plinth, size=(220, 260)):
    width, height = size
    y = vertices[:, 1]
    low, tall = y.min(), np.ptp(y)
    along = vertices[:, axis] - (vertices[:, axis].min() + vertices[:, axis].max()) / 2
    scale = (height - 20) / tall
    px = (width / 2 + along * scale).astype(int)
    py = (height - 10 - (y - low) * scale).astype(int)
    inside = (px >= 0) & (px < width) & (py >= 0) & (py < height)
    pixels = np.full((height, width), 255, np.uint8)
    pixels[py[inside], px[inside]] = 90
    image = Image.fromarray(pixels).convert("RGB")
    draw = ImageDraw.Draw(image)
    cut = height - 10 - plinth * tall * scale
    draw.line([(0, cut), (width, cut)], fill=(220, 0, 0))
    tip = width - 8 if toward_plus else 8
    draw.line([(width / 2, 12), (tip, 12)], fill=(0, 120, 220), width=2)
    draw.polygon([(tip, 6), (tip, 18), (tip + (6 if toward_plus else -6), 12)], fill=(0, 120, 220))
    return image


def main(args):
    sheet_path = "carving-fit.png"
    if args[:1] == ["--sheet"]:
        sheet_path, args = args[1], args[2:]
    tiles = []
    for path in args:
        vertices, triangles, _ = load(path)
        turn, plinth, axis, toward_plus = fit(vertices, triangles)
        name = path.replace("\\", "/").split("/")[-1].rsplit(".", 1)[0]
        print(f"{name:32s} ({turn}f, {plinth:.2f}f)")
        tiles.append((name, tile(vertices, axis, toward_plus, plinth)))
    columns = min(8, len(tiles))
    rows = (len(tiles) + columns - 1) // columns
    sheet = Image.new("RGB", (220 * columns, 280 * rows), "white")
    draw = ImageDraw.Draw(sheet)
    for i, (name, image) in enumerate(tiles):
        x, y = i % columns * 220, i // columns * 280
        sheet.paste(image, (x, y))
        draw.text((x + 4, y + 263), name, fill="black")
    sheet.save(sheet_path)
    print(f"Sheet: {sheet_path} (blue arrow: the side that faces outboard; red line: where the plinth is cut)")


if __name__ == "__main__":
    main(sys.argv[1:])
