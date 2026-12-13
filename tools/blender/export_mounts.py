"""Schreibt src/SpaceSim.Core/Content/mounts.json: Montagepunkte der Waffenstellungen fuer die Schusslinien-Regel (Core, Schalter lineOfFire).

Aufruf (Repo-Wurzel):  blender --background --factory-startup --python tools/blender/export_mounts.py

Schiffe: je Modell die halbe Rumpfbreite (Halbachse der Umriss-Ellipse, Halblaenge = 1) und je Stellung (slot) die Mitte der Stellung (x = Steuerbord, z = achtern,
Modelleinheiten aus godot/assets/ships/ships.json). Stationen: je Geschuetz (gun) der Punkt im Einheitskreis (Ebenenradius 1, x/z wie stations.json).
"""
import json
import os

import bpy
from mathutils import Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
B2G = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))


def half_width(path):
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    bpy.ops.import_scene.gltf(filepath=path)
    xs = []
    for o in bpy.context.scene.objects:
        if o.type != "MESH" or o.name.startswith(("Turret_", "Rotor_", "Jaw_", "Harpoon_")):
            continue
        m = B2G @ o.matrix_world
        xs += [abs((m @ v.co).x) for v in o.data.vertices]
    return max(xs) if xs else 0.5


def main():
    ships = json.load(open(os.path.join(REPO, "godot", "assets", "ships", "ships.json"), encoding="utf-8"))["models"]
    stations = json.load(open(os.path.join(REPO, "godot", "assets", "stations", "stations.json"), encoding="utf-8"))["models"]
    out = {"about": "Montagepunkte der Waffenstellungen (tools/blender/export_mounts.py, nicht von Hand aendern). Schiffe: halfWidth = halbe Rumpfbreite (Halblaenge 1), mounts: Slot -> [x Steuerbord, z achtern]. Stationen: guns: Geschuetz -> [x, z] im Einheitskreis.", "ships": {}, "stations": {}}
    for k, e in sorted(ships.items()):
        hps = [h for h in e.get("hardpoints", []) if h["kind"] in ("gun", "turret", "pd")]
        if not hps:
            continue
        path = os.path.join(REPO, "godot", "assets", "ships", k + ".glb")
        if not os.path.exists(path):
            continue
        out["ships"][k] = {"halfWidth": round(half_width(path), 3), "mounts": {str(h["slot"]): [round(h["pos"][0], 3), round(h["pos"][2], 3)] for h in hps}}
    for k, e in sorted(stations.items()):
        g = e.get("hardpoints", [])
        if g:
            out["stations"][k] = {"guns": {str(h["gun"]): [round(h["pos"][0], 3), round(h["pos"][2], 3)] for h in g}}
    with open(os.path.join(REPO, "src", "SpaceSim.Core", "Content", "mounts.json"), "w", encoding="utf-8") as f:
        json.dump(out, f, ensure_ascii=False, indent=1)
        f.write("\n")


main()
