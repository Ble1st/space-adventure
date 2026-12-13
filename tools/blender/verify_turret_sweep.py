"""Prueft je Schiffsmodell und Waffenstellung (Turm/PD/Bogenstellung), ob die aufgesetzte Standardwaffe beim Schwenken ueber den erlaubten Bogen
(Klassen-/Modell-Bogen, 360 = volle Drehung) in den Rumpf faehrt (Durchdringung, Handytest "Turrets drehen in Rumpf").

Aufruf (aus dem Repo-Wurzelverzeichnis):
    blender --background --factory-startup --python tools/blender/verify_turret_sweep.py -- [modell ...]

Ausgabe je Stellung: Modell, Slot, Modul, Stellungsart, Bogen, Zahl der durchdringenden Waffenpunkte in Ruhe / im Schwenk, tiefste Eindringtiefe
(Modelleinheiten, Halblaenge 1) und der erste/letzte Winkel mit Durchdringung. Die Waffe sitzt wie in der Laufzeit (godot/scripts/World/ShipModels.cs):
Turm-Node = Schwenkachse, Waffe im Massstab der Stellung (size), Bogenstellung ("gun") auf einem Dreh-Node an der Rohrwurzel.
"""

import json
import math
import os
import sys

import bpy
from bpy_extras import io_utils  # noqa: F401
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
SHIPS = os.path.join(REPO, "godot", "assets", "ships")
WEAP = os.path.join(REPO, "godot", "assets", "weapons")
B2G = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))   # Blender (Z oben) -> glTF/Godot (Y oben)
DIRS = [Vector(v) for v in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
TOL = 0.012     # Eindringtiefe unterhalb der nur Beruehrung ist (Modelleinheiten)
STEP = 6.0
SOLVE = os.environ.get('SWEEP_SOLVE', '') != ''
LIFTS = {}      # Winkelschritt im Schwenk (Grad)


def clear():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for blk in (bpy.data.meshes, bpy.data.materials, bpy.data.images):
        for b in list(blk):
            blk.remove(b)


def load(path):
    clear()
    bpy.ops.import_scene.gltf(filepath=path)
    return list(bpy.context.scene.objects)


_weapon_cache = {}


def weapon_points(key):
    if key in _weapon_cache:
        return _weapon_cache[key]
    objs = load(os.path.join(WEAP, key + ".glb"))
    pts = []
    for o in objs:
        if o.type != "MESH":
            continue
        m = B2G @ o.matrix_world
        pts += [m @ v.co for v in o.data.vertices]
    _weapon_cache[key] = pts
    return pts


def rot_y(deg):
    return Matrix.Rotation(math.radians(deg), 4, "Y")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ships = json.load(open(os.path.join(SHIPS, "ships.json"), encoding="utf-8"))
    weap = json.load(open(os.path.join(WEAP, "weapons.json"), encoding="utf-8"))
    world = json.load(open(os.path.join(REPO, "src", "SpaceSim.Core", "Content", "default-world.json"), encoding="utf-8"))
    cls = {c["key"]: c for c in world["shipClasses"]}
    mods = {m["key"]: m for m in world["modules"]}
    mod2optic = weap.get("modules", {})
    print("MODELL|SLOT|MODUL|ART|BOGEN|RUHE|SCHWENK|TIEFE|WINKEL")
    for sm in world["shipModels"]:
        key = sm["key"]
        if argv and key not in argv:
            continue
        info = ships["models"].get(key)
        if not info or not os.path.exists(os.path.join(SHIPS, key + ".glb")):
            continue
        c = cls[sm["class"]]
        arcs = {int(k): v for k, v in (sm.get("slotArcs") or {}).items()}
        hps = [h for h in info.get("hardpoints", []) if h["kind"] in ("turret", "pd", "gun")]
        if not hps:
            continue
        objs = load(os.path.join(SHIPS, key + ".glb"))
        hull_tris, hull_verts, pivots = [], [], {}
        for o in objs:
            if o.type != "MESH" or o.name.startswith(("Turret_", "Rotor_", "Jaw_", "Harpoon_")):
                if o.name.startswith("Turret_"):
                    pivots[o.name] = B2G @ o.matrix_world @ B2G.inverted()
                continue
            m = B2G @ o.matrix_world
            base = len(hull_verts)
            hull_verts += [m @ v.co for v in o.data.vertices]
            o.data.calc_loop_triangles()
            hull_tris += [tuple(base + i for i in t.vertices) for t in o.data.loop_triangles]
        for o in objs:   # leere Turm-Nodes (Empties)
            if o.name.startswith("Turret_") and o.name not in pivots:
                pivots[o.name] = B2G @ o.matrix_world @ B2G.inverted()
        bvh = BVHTree.FromPolygons(hull_verts, hull_tris)
        for h in hps:
            slot = h["slot"]
            fit = sm["fit"][slot] if slot < len(sm["fit"]) else None
            module = fit or h.get("module")
            optic = mod2optic.get(module) if module else None
            if not optic or optic not in weap["weapons"] or weap["weapons"][optic]["kind"] == "missile":
                continue
            wk = weap["weapons"][optic]["kind"]
            sz = h.get("size", 0.1)
            sz = sz if isinstance(sz, (int, float)) and sz > 0 else 0.1
            pts = [p for p in weapon_points(optic)]
            S = Matrix.Scale(sz, 4)
            if h["kind"] == "gun" or wk == "gun":
                d = Vector(h["dir"]).normalized()
                z = -d
                x = Vector((0, 1, 0)).cross(z).normalized()
                y = z.cross(x)
                T = Matrix(((x.x, y.x, z.x, h["pos"][0]), (x.y, y.y, z.y, h["pos"][1]), (x.z, y.z, z.z, h["pos"][2]), (0, 0, 0, 1)))
                mz = Vector(weap["weapons"][optic]["muzzle"]) * sz
                off = Matrix.Translation(-mz)
                W = off @ S
            else:
                T = pivots.get(h.get("node"))
                if T is None:
                    continue
                W = S
            sl = c["slots"][slot] if slot < len(c["slots"]) else {}
            arc = (arcs.get(slot, {}).get("arc") if slot in arcs else None) or sl.get("arc") or 360
            full = arc >= 360
            angles = [a * STEP for a in range(int(360 / STEP))] if full else [x for x in frange(-arc, arc, STEP)]
            wpts = [W @ p for p in pts]
            lim = 0.05 * sz   # Sockelboden (knapp ueber der Achse) gilt als aufliegend
            wpts = [p for p in wpts if p.y > lim]

            def enclosed(g):
                # innen = in (fast) allen Raumrichtungen vom Rumpfnetz umschlossen (Netz ist nicht ueberall geschlossen: 5 von 6 genuegen)
                hits = 0
                for d in DIRS:
                    if bvh.ray_cast(g, d)[0] is not None:
                        hits += 1
                return hits >= 5

            def count(T0, a, pl):
                M = T0 @ rot_y(a)
                n = 0
                for p in pl:
                    g = M @ p
                    hit = bvh.find_nearest(g)
                    if hit[0] is None:
                        continue
                    loc, nor, _, dist = hit
                    if (g - loc).dot(nor) < 0 and dist > TOL and enclosed(g):
                        n += 1
                return n

            def inside(a):
                M = T @ rot_y(a)
                n, deepest = 0, 0.0
                for p in wpts:
                    g = M @ p
                    hit = bvh.find_nearest(g)
                    if hit[0] is None:
                        continue
                    loc, nor, _, dist = hit
                    if (g - loc).dot(nor) < 0 and dist > TOL and enclosed(g):
                        n += 1
                        deepest = max(deepest, dist)
                return n, deepest
            rest_n, _ = inside(0.0)
            bad, deep = [], 0.0
            for a in angles:
                n, dd = inside(a)
                if n > rest_n + 2:
                    bad.append(a)
                    deep = max(deep, dd)
            solved = ""
            if SOLVE and h["kind"] in ("turret", "pd") and (rest_n > 0 or bad):
                ax = (T.to_3x3() @ Vector((0, 1, 0))).normalized()
                found = None
                for li in range(1, 41):
                    L = li * 0.01
                    wl = [p + Vector((0, L, 0)) for p in wpts]
                    n0 = count(T, 0.0, wl)
                    if n0 > 0:
                        continue
                    if all(count(T, a, wl) == 0 for a in (angles if len(angles) < 40 else angles[::2])):
                        found = L
                        break
                if found is not None:
                    LIFTS.setdefault(key, {})[str(slot)] = found
                    solved = " LIFT+%.2f" % found
                else:
                    solved = " KEIN-LIFT<=0.40"
            win = "-" if not bad else "%d..%d" % (round(min(bad)), round(max(bad)))
            print("%s|%d|%s|%s|%s|%d|%d|%.3f|%s%s" % (key, slot, module, h["kind"], "360" if full else "+-%d" % arc, rest_n, len(bad), deep, win, solved), flush=True)


def frange(a, b, s):
    x = a
    while x <= b + 1e-6:
        yield x
        x += s


main()
if SOLVE:
    json.dump(LIFTS, open(os.environ['SWEEP_SOLVE'], 'w'), indent=1, sort_keys=True)
