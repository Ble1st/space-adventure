"""Prueft je Schiffsmodell und Waffenstellung im Standard-Fit, ob die aufgesetzte Waffe/der Werfer AM Rumpf sitzt: kein Abstand zur Huelle (schwebt) und
nicht tief im Rumpf versenkt (Handytest "Raketenwerfer schweben"). Die Waffe wird in Ruhelage genau wie in der Laufzeit platziert
(godot/scripts/World/ShipModels.cs, Bind): Turm/PD auf dem Turm-Node, Werfer als Schachtfeld bzw. Laufzeit-Turm, starre Rohre ("gun") mit der Muendung
auf der Stellungsposition.

Aufruf (Repo-Wurzel):
    blender --background --factory-startup --python tools/blender/verify_weapon_mount.py -- [modell ...]

Ausgabe je Stellung: MODELL|SLOT|MODUL|ART|OPTIK|ABSTAND|TIEFE|URTEIL   (Einheiten = Modelleinheiten, Halblaenge 1).
ABSTAND = kleinster Abstand eines Waffenpunktes zur Huelle (0 bei Beruehrung/Durchdringung), TIEFE = tiefster eingedrungener Punkt.
URTEIL: ok | SCHWEBT (ABSTAND > GAP) | VERSENKT (TIEFE > SINK) | beides.
"""

import json
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
SHIPS = os.path.join(REPO, "godot", "assets", "ships")
WEAP = os.path.join(REPO, "godot", "assets", "weapons")
B2G = Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, 0), (0, 0, 0, 1)))
DIRS = [Vector(v) for v in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))]
GAP = float(os.environ.get("MOUNT_GAP", "0.012"))
SEAT = float(os.environ.get("MOUNT_SEAT", "2"))      # Werfer auf starrer Stellung: Sitz = Rohrwurzel (Muendung - 2 sz)
SEATA = float(os.environ.get("MOUNT_SEATA", "2.6"))  # Fremdturm/PD auf starrer Stellung
ALT = os.environ.get("MOUNT_ALT", "")
SINK = float(os.environ.get("MOUNT_SINK", "0.06"))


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


_wc = {}


def weapon_points(key, weap):
    if key in _wc:
        return _wc[key]
    objs = load(os.path.join(WEAP, weap["weapons"][key]["file"]))
    pts = []
    for o in objs:
        if o.type == "MESH":
            m = B2G @ o.matrix_world
            pts += [m @ v.co for v in o.data.vertices]
    _wc[key] = pts
    return pts


def basis_toward(to):
    to = Vector(to).normalized()
    if to.y < -0.99:
        return Matrix.Rotation(math.pi, 4, "X")
    return Vector((0, 1, 0)).rotation_difference(to).to_matrix().to_4x4()


def looking_at(d):
    z = -Vector(d).normalized()
    x = Vector((0, 1, 0)).cross(z).normalized()
    y = z.cross(x)
    return Matrix(((x.x, y.x, z.x, 0), (x.y, y.y, z.y, 0), (x.z, y.z, z.z, 0), (0, 0, 0, 1)))


def scale3(x, y, z):
    return Matrix.Diagonal((x, y, z, 1))


def resolve(module, kind, weap):
    cap = "cap" if kind != "gun" and "cap" in weap["weapons"] else None
    if module is None:
        return cap
    key = weap["modules"].get(module) or weap["fallback"].get(kind)
    if key is None or key not in weap["weapons"]:
        return cap
    if kind == "gun" and weap["weapons"][key]["kind"] == "turret" and weap["gunVariants"].get(key) in weap["weapons"]:
        key = weap["gunVariants"][key]
    return key


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ships = json.load(open(os.path.join(SHIPS, "ships.json"), encoding="utf-8"))
    weap = json.load(open(os.path.join(WEAP, "weapons.json"), encoding="utf-8"))
    world = json.load(open(os.path.join(REPO, "src", "SpaceSim.Core", "Content", "default-world.json"), encoding="utf-8"))
    print("MODELL|SLOT|MODUL|ART|OPTIK|ABSTAND|TIEFE|URTEIL")
    bad = 0
    for sm in world["shipModels"]:
        key = sm["key"]
        if argv and key not in argv:
            continue
        info = ships["models"].get(key)
        if not info or not os.path.exists(os.path.join(SHIPS, key + ".glb")):
            continue
        hps = info.get("hardpoints", [])
        if not hps:
            continue
        objs = load(os.path.join(SHIPS, key + ".glb"))
        verts, tris, pivots = [], [], {}
        for o in objs:
            if o.name.startswith("Turret_"):
                pivots[o.name] = B2G @ o.matrix_world @ B2G.inverted()
            if o.type != "MESH" or o.name.startswith(("Rotor_", "Jaw_", "Harpoon_")):
                continue
            m = B2G @ o.matrix_world
            base = len(verts)
            verts += [m @ v.co for v in o.data.vertices]
            o.data.calc_loop_triangles()
            tris += [tuple(base + i for i in t.vertices) for t in o.data.loop_triangles]
        bvh = BVHTree.FromPolygons(verts, tris)

        def enclosed(g):
            return sum(1 for d in DIRS if bvh.ray_cast(g, d)[0] is not None) >= 5

        for h in hps:
            slot = h["slot"]
            module = sm["fit"][slot] if slot < len(sm["fit"]) else h.get("module")
            if ALT and (h["kind"] == "gun" or not ALT.startswith("!")) and h["kind"] != "missile_x":
                module = ALT
            if not module:
                continue
            kind = h["kind"]
            optic = resolve(module, kind, weap)
            if optic is None:
                continue
            ok = weap["weapons"][optic]["kind"]
            muz = Vector(weap["weapons"][optic]["muzzle"])
            sz = h.get("size", 0.1)
            pos = Vector(h["pos"])
            d = Vector(h["dir"]).normalized()
            if kind in ("turret", "pd"):
                T = pivots.get(h.get("node"))
                if T is None:
                    continue
                if ok == "missile":
                    f = (0.75 if kind == "pd" else 1.2) * sz
                    W = scale3(f, 1.5 * f, f)
                else:
                    W = Matrix.Scale(sz, 4)
                M = T @ W
            elif kind == "missile":
                sx = sz[0] if isinstance(sz, list) else sz
                sy = sz[1] if isinstance(sz, list) and len(sz) > 1 else sx
                if ok in ("turret", "pd"):
                    s = 0.6 * min(sx, sy) / 0.78
                    T = Matrix.Translation(pos)
                    if d.y < -0.5:
                        T = T @ Matrix.Rotation(math.pi, 4, "Z")
                    M = T @ Matrix.Scale(s, 4)
                else:
                    b = basis_toward(d)
                    sc = Matrix.Scale(min(sx, sy), 4) if optic == "cap" else scale3(sx, 0.75 * (sx + sy), sy)
                    M = Matrix.Translation(pos) @ b @ sc
            elif kind == "gun" and ok != "gun":
                # Fremdwaffe auf einer starren Bugstellung (z. B. Raketenwerfer auf dem Jaeger): Sitz = Rohrwurzel (Stumpf) = Muendung - 2 sz nach hinten
                sx = sz
                root = pos - d * (SEAT * sz)
                if ok in ("turret", "pd"):
                    T = Matrix.Translation(pos - d * (SEATA * sz))
                    M = T @ Matrix.Scale(0.8 * sz, 4)
                else:
                    f = 1.2 * sz
                    b = basis_toward(d)
                    sc = Matrix.Scale(f * 0.6, 4) if optic == "cap" else scale3(f, 1.5 * f, f)
                    M = Matrix.Translation(root) @ b @ sc
            elif kind == "gun":
                b = Matrix.Identity(4) if abs(d.dot(Vector((0, 1, 0)))) > 0.99 else looking_at(d)
                M = Matrix.Translation(pos) @ b @ Matrix.Translation(-(muz * sz)) @ Matrix.Scale(sz, 4)
            else:
                continue
            mind, deep = 1e9, 0.0
            for p in weapon_points(optic, weap):
                g = M @ p
                hit = bvh.find_nearest(g)
                if hit[0] is None:
                    continue
                loc, nor, _, dist = hit
                inside = (g - loc).dot(nor) < 0 and enclosed(g)
                if inside:
                    deep = max(deep, dist)
                    mind = 0.0
                else:
                    mind = min(mind, dist)
            verdict = []
            if mind > GAP:
                verdict.append("SCHWEBT")
            if deep > SINK:
                verdict.append("VERSENKT")
            if verdict:
                bad += 1
            print("%s|%d|%s|%s|%s|%.3f|%.3f|%s" % (key, slot, module, kind, optic, mind, deep, "+".join(verdict) or "ok"), flush=True)
    print("SUMME_AUFFAELLIG|%d" % bad)


main()
