"""Write the town scene's starting layout: src/Telaelus/scenes/Town.tscn.

The town is the loading screen's image and the main menu's backdrop: a small settlement built from
the shipped models (instanced, so it stays current when they change). This script places a
starting layout once; after that the scene is meant to be arranged by hand in the Godot editor,
and running this again overwrites those changes.

Run (no asset-factory environment needed):
    python src/asset-factory/tools/town_layout.py

Coordinates are world units (one map cell is 4 x 4); a building is placed at its footprint
center, a bridge piece at its 2 x 2 tile's center, and a road quarter at its own center. The camera
looks down from +X +Z as the game's does.
"""
import math
from pathlib import Path

from roads import quarter_pieces

REPO = Path(__file__).resolve().parents[3]
OUT = REPO / "src" / "Telaelus" / "scenes" / "Town.tscn"

# The town sits in map cells 0..17 by 0..13 (72 x 56 units, room for the game's building sizes);
# the ground runs well past it so the camera's view never reaches its edge. The river runs
# North-South down column 11.
GROUND_X = range(-10, 30)
GROUND_Z = range(-10, 26)
RIVER_X = 11

resources = {}  # res path -> id
nodes = []


def res(path):
    if path not in resources:
        resources[path] = f"m{len(resources) + 1}"
    return resources[path]


def model(name, path, x, z, yaw_deg=0.0, y=0.0, parent="."):
    nodes.append(f'[node name="{name}" parent="{parent}" instance=ExtResource("{res(path)}")]\n'
                 f"position = Vector3({x:g}, {y:g}, {z:g})\n"
                 + (f"rotation = Vector3(0, {math.radians(yaw_deg):.6f}, 0)\n" if yaw_deg else ""))


def group(name, parent="."):
    nodes.append(f'[node name="{name}" type="Node3D" parent="{parent}"]\n')


def glb(folder, name):
    return f"res://assets/models/{folder}/{name}.glb"


def build():
    # Ground: grass cells in three variants, turned by a fixed pattern; the river down one column.
    group("Ground")
    for mx in GROUND_X:
        for mz in GROUND_Z:
            cx, cz = mx * 4 + 2, mz * 4 + 2
            if mx == RIVER_X:
                model(f"River_{mx}_{mz}", glb("terrain", "river_straight_grass"), cx, cz, parent="Ground")
            else:
                h = (mx * 73856093) ^ (mz * 19349663)
                variant = "abc"[h % 3]
                model(f"Grass_{mx}_{mz}", glb("terrain", f"ground_grass_{variant}"), cx, cz, (h >> 3) % 4 * 90,
                      parent="Ground")

    # Buildings, fronts toward the camera (South) where it reads better.
    group("Buildings")
    for name, file, x, z, yaw in [
        ("HQ", "hq", 10, 16, 180),
        ("Smelter", "smelter_1", 23, 10, 180),
        ("Glassworks", "glassworks", 34, 10, 180),
        ("BurnerGenerator", "burner_generator", 32, 26, 180),
        ("Depot", "depot", 22, 27, 180),
        ("WaterWheel", "water_wheel", 50, 18, 90),
        ("LumberCamp", "lumber_camp_1", 57, 27, 180),
        ("Silo", "silo", 66, 27, 180),
        ("ResearchLab", "research_lab", 57, 45, 0),
        ("Warehouse", "warehouse", 67, 44, 0),
    ]:
        model(name, glb("buildings", file), x, z, yaw, parent="Buildings")

    # Fields: a stand of trees north-east, stone and ore south-west.
    group("Fields")
    for name, file, x, z in [
        ("Trees1", "tree_broadleaf_a", 58, 14), ("Trees2", "tree_conifer_a", 64, 14),
        ("Trees3", "tree_broadleaf_b", 66, 19), ("Trees4", "tree_conifer_b", 54, 8),
        ("Trees5", "tree_broadleaf_c", 60, 6), ("Stone", "stone_a", 10, 46),
        ("IronOre", "iron_ore_a", 4, 40), ("CopperOre", "copper_ore_b", 18, 50),
    ]:
        model(name, glb("nature", file), x, z, parent="Fields")

    # The road along z 36..37 from x 18 to 71, crossing the river on a two-tile bridge at x 44..47,
    # drawn in quarter pieces as the game draws road cells (the bridge's cells count as road).
    group("Roads")
    road = {(x, z) for x in range(18, 72) if not 44 <= x < 48 for z in (36, 37)}
    paved = road | {(x, z) for x in range(44, 48) for z in (36, 37)}
    k = 0
    for piece, x, z, yaw in quarter_pieces(paved):
        if (math.floor(x), math.floor(z)) in road:
            model(f"Road_{k}", glb("infrastructure", piece), x, z, yaw, parent="Roads")
            k += 1
    model("BridgeWest", glb("infrastructure", "bridge_ramp"), 45, 37, 90, parent="Roads")
    model("BridgeEast", glb("infrastructure", "bridge_ramp"), 47, 37, 270, parent="Roads")
    model("BridgePier", glb("infrastructure", "bridge_pier"), 47, 37, 90, parent="Roads")

    # The truck's loop: out along the north lane, back along the south lane.
    points = [(19, 36.55), (70.6, 36.55), (71.3, 37), (70.6, 37.45), (19, 37.45), (18.3, 37), (19, 36.55)]
    data = ", ".join(f"0, 0, 0, 0, 0, 0, {x}, 0, {z}" for x, z in points)
    tilts = ", ".join("0" for _ in points)
    route = (f'[sub_resource type="Curve3D" id="TruckRoute"]\n'
             f'_data = {{\n"points": PackedVector3Array({data}),\n"tilts": PackedFloat32Array({tilts})\n}}\n'
             f"point_count = {len(points)}\n")
    nodes.append('[node name="TruckRoute" type="Path3D" parent="."]\ncurve = SubResource("TruckRoute")\n')
    nodes.append('[node name="Follow" type="PathFollow3D" parent="TruckRoute"]\nrotation_mode = 1\nloop = true\n')
    model("Truck", glb("units", "truck"), 0, 0, parent="TruckRoute/Follow")

    # The character by the HQ.
    res("res://assets/models/character/character.tscn")
    nodes.append(f'[node name="Character" parent="." instance=ExtResource("{resources["res://assets/models/character/character.tscn"]}")]\n'
                 "position = Vector3(17.5, 0, 31.5)\n"
                 f"rotation = Vector3(0, {math.radians(200):.6f}, 0)\n")

    # The camera at the game's angle (yaw 45, pitch -48), orthographic, looking at the town's middle.
    target = (37.0, 0.0, 28.0)
    pitch, yaw, dist = math.radians(48), math.radians(45), 100.0
    cam = (target[0] + math.sin(yaw) * math.cos(pitch) * dist,
           target[1] + math.sin(pitch) * dist,
           target[2] + math.cos(yaw) * math.cos(pitch) * dist)
    nodes.append('[node name="Camera" type="Camera3D" parent="."]\n'
                 f"position = Vector3({cam[0]:.4f}, {cam[1]:.4f}, {cam[2]:.4f})\n"
                 f"rotation = Vector3({-pitch:.6f}, {yaw:.6f}, 0)\n"
                 "projection = 1\nsize = 58.0\nfar = 300.0\ncurrent = true\n")
    # The sun at the art style's angle, as in the game (TownLife sets its color by the time of day).
    nodes.append('[node name="Sun" type="DirectionalLight3D" parent="."]\n'
                 f"rotation = Vector3({math.radians(-50):.6f}, {math.radians(-40):.6f}, 0)\n"
                 "shadow_enabled = true\ndirectional_shadow_max_distance = 200.0\n")
    nodes.append('[node name="Environment" type="WorldEnvironment" parent="."]\nenvironment = SubResource("Environment")\n')
    return route


def write():
    route = build()
    env = ('[sub_resource type="Environment" id="Environment"]\n'
           "background_mode = 1\nbackground_color = Color(0.1, 0.12, 0.11, 1)\n"
           "ambient_light_source = 1\ntonemap_mode = 0\n")
    lines = ["[gd_scene format=3]\n",
             '[ext_resource type="Script" path="res://Presentation/TownLife.cs" id="script"]\n']
    for path, rid in resources.items():
        kind = "PackedScene"
        lines.append(f'[ext_resource type="{kind}" path="{path}" id="{rid}"]\n')
    lines.append(route)
    lines.append(env)
    lines.append('[node name="Town" type="Node3D"]\nscript = ExtResource("script")\n')
    lines.extend(nodes)
    OUT.write_text("\n".join(lines), encoding="utf-8", newline="\n")
    print(f"wrote {OUT} ({len(nodes)} nodes, {len(resources)} models)")


if __name__ == "__main__":
    write()
