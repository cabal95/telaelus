"""Compose construction scenes from the construction pieces, placed by the rules the game uses
(src/Telaelus/assets/models/construction/README.md), and render stages 1 to 4 side by side from
the game camera as one sheet.

Run with the asset factory's environment, after construction_gen.py:
    .venv/Scripts/python tools/construction_scene.py <scaffold|crane> <W> <D> <out.png>

The composed scene is also written as test-output/construction/<kind>_<W>x<D>.obj.
"""
import math
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import preview  # noqa: E402
from construction_gen import BASE_TOP, FOUNDATION_H, JIB_SEG, JIB_UNDER, JIB_Y, LEVEL_H, MAST_H  # noqa: E402
from export_glb import read_obj  # noqa: E402

TOOLS = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.join(TOOLS, "..", "models", "construction")
SCRATCH = os.path.join(TOOLS, "..", "..", "..", "test-output", "construction")

PILES = {"scaffold": ("pile_logs", "pile_stone"), "crane": ("pile_steel", "pile_stone")}
FRAME = {"scaffold": ("scaffold_post", "scaffold_bay"), "crane": ("frame_column", "frame_beam")}
CRANE_TILE = (1, 1)


def rot(p, yaw):
    """Turn p by yaw degrees about Y the way Godot does: x' = x cos + z sin, z' = -x sin + z cos."""
    x, y, z = p
    c, s = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    return (x * c + z * s, y, -x * s + z * c)


def yaw_along(dx, dz):
    """The yaw that turns local +X toward (dx, dz)."""
    return math.degrees(math.atan2(-dz, dx))


def perimeter(w, d):
    """The 2-cell grid points on the footprint's edge, walked (0,0) -> (W,0) -> (W,D) -> (0,D), so
    a bay from each point to the next, turned by yaw_along, has local -Z facing outward."""
    return ([(x, 0) for x in range(0, w, 2)] + [(w, z) for z in range(0, d, 2)]
            + [(x, d) for x in range(w, 0, -2)] + [(0, z) for z in range(d, 0, -2)])


def layout(kind, w, d, stage, swing=0.0):
    """The pieces of one scene as (name, (x, y, z), yaw), footprint min corner at the origin; the
    crane's top is turned `swing` degrees from pointing at the center, as the game swings it."""
    crane = kind == "crane"
    out = []
    tiles = [(1 + 2 * i, 1 + 2 * j) for j in range(d // 2) for i in range(w // 2)]
    for tx, tz in tiles:
        out.append(("foundation", (tx, 0.0, tz), 0.0))

    def from_center(t):
        return (math.hypot(t[0] - w / 2, t[1] - d / 2), t[1], t[0])

    spots = sorted((t for t in tiles if 1 < t[0] < w - 1 and 1 < t[1] < d - 1), key=from_center)
    if not spots:
        spots = sorted((t for t in tiles if not (crane and t == CRANE_TILE)), key=from_center)[:1]
    for i, (tx, tz) in enumerate(spots[:3 if stage < 4 else 1]):
        out.append((PILES[kind][i % 2], (tx, FOUNDATION_H, tz), 90.0 * i))

    post, bay = FRAME[kind]
    pts = perimeter(w, d)
    for level in range(stage - 1):
        y = level * LEVEL_H
        for a, b in zip(pts, pts[1:] + pts[:1]):
            if crane and (0, 0) in (a, b):
                continue
            out.append((bay, (a[0], y, a[1]), yaw_along(b[0] - a[0], b[1] - a[1])))
        for x, z in pts:
            if not (crane and (x, z) == (0, 0)):
                out.append((post, (x, y, z), 0.0))

    if crane:
        cx, cz = CRANE_TILE
        out.append(("crane_base", (cx, 0.0, cz), 0.0))
        segments = 3 + math.ceil(max(w, d) / 4)
        for i in range(segments):
            out.append(("crane_mast", (cx, BASE_TOP + i * MAST_H, cz), 0.0))
        top = (cx, BASE_TOP + segments * MAST_H, cz)
        dx, dz = w / 2 - cx, d / 2 - cz
        dist = math.hypot(dx, dz)
        yaw = yaw_along(dx, dz) + swing
        out.append(("crane_cab", top, yaw))
        for k in range(math.ceil(dist / 2) + 1):
            out.append(("crane_jib", tuple(map(sum, zip(top, rot((k * JIB_SEG, JIB_Y, 0), yaw)))), yaw))
        out.append(("crane_hook", tuple(map(sum, zip(top, rot((dist, JIB_Y + JIB_UNDER, 0), yaw)))), yaw))
    return out


def write_obj(placements, path):
    cache, mats, tris = {}, {}, []
    for name, pos, yaw in placements:
        if name not in cache:
            cache[name] = read_obj(os.path.join(MODELS, name + ".obj"))
        mtl, by_mat = cache[name]
        for mname, faces in by_mat.items():
            key = name + "/" + mname
            mats[key] = mtl[mname]
            for f in faces:
                tris.append((key, [tuple(a + b for a, b in zip(rot(p, yaw), pos)) for p in f]))
    base = os.path.splitext(path)[0]
    idx = {k: i for i, k in enumerate(mats)}
    with open(base + ".mtl", "w") as f:
        for k, i in idx.items():
            f.write("newmtl m%d\nKd %.3f %.3f %.3f\n" % ((i,) + mats[k]["Kd"]))
            if mats[k]["Ke"]:
                f.write("Ke %.3f %.3f %.3f\n" % mats[k]["Ke"])
    with open(base + ".obj", "w") as f:
        f.write("mtllib %s.mtl\n" % os.path.basename(base))
        n = 0
        for k, t in tris:
            f.write("usemtl m%d\n" % idx[k])
            for p in t:
                f.write("v %.4f %.4f %.4f\n" % p)
            f.write("f %d %d %d\n" % (n + 1, n + 2, n + 3))
            n += 3


def main():
    if len(sys.argv) != 5 or sys.argv[1] not in FRAME:
        sys.exit(__doc__)
    kind, w, d, out = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4]
    # The jib starts pointing at the center, which from the game camera is straight at the viewer,
    # so each stage shows it at a point of its swing instead.
    swings = (-60.0, -30.0, 30.0, 60.0)
    # Stages run along the game camera's screen-right axis, (1, 0, -1), so they sit side by side.
    step = (w + d) / math.sqrt(2) + 4
    right = (1 / math.sqrt(2), 0.0, -1 / math.sqrt(2))
    placements = []
    for stage in range(1, 5):
        off = tuple(c * step * (stage - 1) for c in right)
        placements += [(n, tuple(a + b for a, b in zip(p, off)), yaw) for n, p, yaw in layout(kind, w, d, stage, swings[stage - 1])]
    os.makedirs(SCRATCH, exist_ok=True)
    obj = os.path.join(SCRATCH, "%s_%dx%d.obj" % (kind, w, d))
    write_obj(placements, obj)

    view = preview.VIEWS[0]
    img = preview.render_tile(preview.prepare([obj], [view], 0.02), *view, 1600, 2)
    ground = preview.linear_to_srgb(preview.srgb_to_linear(preview.GROUND_SRGB))
    rows = np.where((np.abs(img - ground).max(-1) > 0.02).any(1))[0]
    img = img[max(rows[0] - 12, 0):rows[-1] + 13]
    image = Image.fromarray((img * 255 + 0.5).astype(np.uint8), "RGB")
    image = image.quantize(colors=256, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    image.save(out, optimize=True)
    print("saved %s (%d bytes)" % (out, os.path.getsize(out)))


if __name__ == "__main__":
    main()
