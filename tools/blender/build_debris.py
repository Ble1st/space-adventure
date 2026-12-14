"""Wracks, Frachtbehaelter, Rakete, Erzbrocken und Fern-LOD der Schiffe (alles, was im Spiel bisher als
schlichter Grundkoerper gezeichnet wurde).

Aufruf (aus dem Repo-Wurzelverzeichnis; Blender 5.2 oder das bpy-Modul 5.2):
    blender --background --factory-startup --python tools/blender/build_debris.py -- [--only wrecks,containers,missile,chunk,lod] [--outdir DIR]
    python3 tools/blender/build_debris.py -- ...            (mit installiertem bpy-Modul)

Ausgaben:
    godot/assets/debris/wreck_<s|m|l|xl>_<n>.glb   Wracks je Groessenklasse, aus echten Schiffsrumpfen geschnitten
    godot/assets/debris/container_<box|pair|tank>.glb
    godot/assets/debris/missile.glb, ore_chunk.glb
    godot/assets/debris/debris.json                 Varianten je Groessenklasse, Quellschiffe, Dreiecke
    godot/assets/ships_lod/<key>.glb                Fern-LOD je Schiff: dezimiert, 3-4 Materialien (Rumpf, dunkel, Accent, Engine)

Alles deterministisch (feste Saat je Modell). Achsen wie bei den Schiffen: Bug in Blender +Y, nach glTF in Godot -Z,
Laenge 2 (Halblaenge 1), Ursprung = Bounding-Box-Mitte.
"""

import json
import math
import os
import random
import sys

import bpy
import bmesh
from mathutils import Matrix, Vector, Euler

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import importlib  # noqa: E402
import stationkit  # noqa: E402
import build_stations as bs  # noqa: E402
import ship_models  # noqa: E402

importlib.reload(stationkit)
importlib.reload(ship_models)

from stationkit import Builder, material as MAT, qdir  # noqa: E402

REPO = bs.REPO
OUT = os.path.join(REPO, "godot", "assets", "debris")
LOD_OUT = os.path.join(REPO, "godot", "assets", "ships_lod")

# Quellschiffe der Wracks je Groessenklasse (drei Bruchbilder je Klasse)
WRECK_SOURCES = {
    "s": ["unit_trader_100", "corsair", "pickaxe"],
    "m": ["hauler", "warden", "mule"],
    "l": ["behemoth", "bastion", "destroyer"],
    "xl": ["battlecruiser", "carrier", "battlecruiser"],
}
# Tote Systeme: keine Triebwerke, Lichter, Fenster; der Fraktionsanstrich ist verblichen
DEAD = {"ShipHull": "ShipPanel", "ShipArmor": "ShipPanel", "Hull": "ShipPanel", "Engine": "HullDark", "Light": "Glass", "Window": "Glass", "WindowWarm": "Glass", "LightRed": "Glass", "Glow": "Scorch",
        "Plasma": "Glass", "Accent": "Rust"}
LOD_MAP = {"Accent": "Accent", "Engine": "Engine", "Hazard": "Accent",
           "HullDark": "HullDark", "Glass": "HullDark", "Window": "HullDark", "Light": "HullDark", "WindowWarm": "HullDark",
           "LightRed": "HullDark", "Panel": "HullDark", "Glow": "Engine", "Plasma": "Engine"}
LOD_TRIS = {"S": 360, "M": 480, "L": 700, "XL": 1000}   # Zieldreiecke je Groessenklasse


def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    opt = {"only": None, "outdir": None, "lodout": None}
    i = 0
    while i < len(a):
        if a[i] == "--only":
            opt["only"] = a[i + 1].split(",")
            i += 1
        elif a[i] == "--outdir":
            opt["outdir"] = a[i + 1]
            i += 1
        elif a[i] == "--lodout":
            opt["lodout"] = a[i + 1]
            i += 1
        i += 1
    return opt


# ---------------------------------------------------------------- Schiff als ein bmesh
def _world(o):
    m = o.matrix_basis.copy()
    p = o.parent
    while p is not None:
        m = p.matrix_basis @ m
        p = p.parent
    return m


def ship_bmesh(key, remap):
    """Rumpf und alle Teil-Nodes (Tuerme, Werkzeuge) eines Schiffs als ein bmesh in Modellkoordinaten
    (Laenge 2, Bug +Y). remap: Materialname -> Materialname. Rueckgabe (bm, Materialnamen)."""
    ob = ship_models.build(key)
    objs = [ob] + list(ob.children_recursive)
    names = []
    bm = bmesh.new()
    for o in objs:
        me = o.data
        tb = bmesh.new()
        tb.from_mesh(me)
        tb.transform(_world(o))
        idx = []
        for m in me.materials:
            n = remap.get(m.name, m.name) if m else "ShipHull"
            if n not in names:
                names.append(n)
            idx.append(names.index(n))
        for f in tb.faces:
            f.material_index = idx[f.material_index] if f.material_index < len(idx) else 0
        tmp = bpy.data.meshes.new("tmp")
        tb.to_mesh(tmp)
        tb.free()
        bm.from_mesh(tmp)
        bpy.data.meshes.remove(tmp)
    for o in reversed(objs):
        me = o.data
        bpy.data.objects.remove(o, do_unlink=True)
        if me.users == 0:
            bpy.data.meshes.remove(me)
    return bm, names


def builder_from(name, bm, names):
    b = Builder(name)
    b.bm.free()
    b.bm = bm
    b.mats = [MAT(n) for n in names]
    return b


def append(dst, src):
    tmp = bpy.data.meshes.new("tmp")
    src.to_mesh(tmp)
    src.free()
    dst.from_mesh(tmp)
    bpy.data.meshes.remove(tmp)


# ---------------------------------------------------------------- Wracks
def cut_piece(src, co, no, keep_pos, rng, scorch_i):
    """Ein Bruchstueck: Rumpf an der Ebene (co, no) abschneiden, Bruchflaeche zerklueftet und verkohlt schliessen."""
    b2 = src.copy()
    geom = b2.verts[:] + b2.edges[:] + b2.faces[:]
    res = bmesh.ops.bisect_plane(b2, geom=geom, dist=1e-5, plane_co=co, plane_no=no,
                                 clear_inner=keep_pos, clear_outer=not keep_pos)
    sgn = 1.0 if keep_pos else -1.0
    cut_v = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMVert) and e.is_valid]
    edges = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge) and e.is_valid and e.is_boundary]
    filled = []
    if edges:
        filled = bmesh.ops.holes_fill(b2, edges=edges, sides=0)["faces"]
    if filled:
        poked = bmesh.ops.poke(b2, faces=filled)
        for v in poked["verts"]:
            v.co -= no * sgn * rng.uniform(0.04, 0.14)   # Krater in die Bruchflaeche
        for f in poked["faces"]:
            f.material_index = scorch_i
            f.smooth = False
    # zerrissene Kante: Schnittpunkte entlang der Normalen versetzen (gezackt, je Punkt eigene Tiefe)
    for v in cut_v:
        if v.is_valid:
            v.co += no * sgn * rng.uniform(-0.07, 0.05) + Vector((rng.uniform(-1, 1), 0, rng.uniform(-1, 1))) * 0.015
    # Brandspuren nahe der Bruchkante
    for f in b2.faces:
        d = abs((f.calc_center_median() - co).dot(no))
        if d < 0.09 or (d < 0.32 and rng.random() < 0.3):
            f.material_index = scorch_i
    return b2, cut_v


def scorch_patches(bm, scorch_i, rng, n=4, r=0.16, holes=0.0):
    """Brandflecken; holes > 0: ein Teil der Flaechen im Fleck fehlt (Einschussloch, Blick ins dunkle Innere)."""
    faces = list(bm.faces)
    if not faces:
        return
    kill = set()
    for _ in range(n):
        c = rng.choice(faces).calc_center_median()
        rr = r * rng.uniform(0.6, 1.2)
        for f in faces:
            dd = (f.calc_center_median() - c).length
            if dd < rr:
                f.material_index = scorch_i
                if dd < rr * 0.45 and rng.random() < holes:
                    kill.add(f)
    if kill:
        bmesh.ops.delete(bm, geom=list(kill), context="FACES")


def transform_bm(bm, m):
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts[:])


def rot_about(center, axis_euler):
    return Matrix.Translation(center) @ Euler(axis_euler).to_matrix().to_4x4() @ Matrix.Translation(-center)


def add_debris(b, rng, around, spread, n, size):
    """Kleine Truemmer: unregelmaessige Brocken und verbogene Plattenfetzen."""
    panel = b._mi(MAT("ShipPanel"))
    scorch = b._mi(MAT("Scorch"))
    for k in range(n):
        p = Vector(around) + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.5, 0.5))) * spread
        if k % 2 == 0:
            res = bmesh.ops.create_icosphere(b.bm, subdivisions=1, radius=size * rng.uniform(0.6, 1.2))
            vs = res["verts"]
            for v in vs:
                v.co *= rng.uniform(0.6, 1.25)
                v.co.z *= 0.55
            for f in {f for v in vs for f in v.link_faces}:
                f.material_index = scorch if rng.random() < 0.5 else panel
                f.smooth = False
            m = Matrix.Translation(p) @ Euler((rng.uniform(0, 3), rng.uniform(0, 3), rng.uniform(0, 3))).to_matrix().to_4x4()
            bmesh.ops.transform(b.bm, matrix=m, verts=vs)
        else:
            # verbogener Plattenfetzen: zwei duenne Platten im Knick
            L, W = size * rng.uniform(2.0, 3.2), size * rng.uniform(1.0, 1.6)
            rot = (rng.uniform(-60, 60), rng.uniform(-60, 60), rng.uniform(0, 360))
            b.box(L, W, 0.012, MAT("ShipPanel"), loc=p, rot=rot)
            q = Euler(tuple(math.radians(a) for a in rot)).to_matrix()
            bend = rng.uniform(25, 55)
            off = q @ Vector((L * 0.5, 0, 0))
            b.box(L * 0.6, W, 0.012, MAT("Scorch"), loc=p + off + q @ Vector((L * 0.27 * math.cos(math.radians(bend)), 0, L * 0.27 * math.sin(math.radians(bend)))),
                  rot=(rot[0], rot[1] - bend, rot[2]))


def _two_sided(b):
    """Loecher und Bruchkanten zeigen ein dunkles Inneres: zu jeder Flaeche eine nach innen gekehrte, leicht versetzte dunkle Kopie (Innenwand)."""
    inner = b._mi(MAT("HullDark"))
    src = [f for f in b.bm.faces]
    res = bmesh.ops.duplicate(b.bm, geom=src)
    new_faces = [g for g in res["geom"] if isinstance(g, bmesh.types.BMFace)]
    new_verts = [g for g in res["geom"] if isinstance(g, bmesh.types.BMVert)]
    b.bm.normal_update()
    for v in new_verts:
        v.co -= v.normal * 0.012
    for f in new_faces:
        f.material_index = inner
        f.normal_flip()
        f.smooth = False


def ribs(b, center, no, r, rng, n=5):
    """Freiliegende Spanten/Traeger an der Bruchstelle."""
    no = no.normalized()
    side = no.cross(Vector((0, 0, 1)))
    if side.length < 1e-3:
        side = Vector((1, 0, 0))
    side.normalize()
    up = side.cross(no).normalized()
    for k in range(n):
        a = rng.uniform(0, math.tau)
        base = center + (side * math.cos(a) + up * math.sin(a)) * r * rng.uniform(0.3, 0.8)
        tip = base + no * rng.uniform(0.08, 0.22) + (side * rng.uniform(-1, 1) + up * rng.uniform(-1, 1)) * 0.05
        b.strut(base - no * 0.05, tip, 0.012 + 0.01 * rng.random(), MAT("HullDark"), seg=4)


def section_radius(bm, co, no):
    pts = [v.co for v in bm.verts if abs((v.co - co).dot(no)) < 0.06]
    if not pts:
        return 0.2
    c = sum(pts, Vector()) / len(pts)
    return max((p - c).length for p in pts)


def build_wreck(size, variant):
    key = WRECK_SOURCES[size][variant]
    rng = random.Random(f"wreck-{size}-{variant}")
    src, names = ship_bmesh(key, DEAD)
    if "Scorch" not in names:
        names.append("Scorch")
    scorch_i = names.index("Scorch")
    out = bmesh.new()
    ribs_at = []
    if variant == 2:
        # drei Teile: Bug, Mittelstueck, Heck — zwei Bruchstellen
        cuts = [(rng.uniform(0.18, 0.4), Vector((rng.uniform(-0.3, 0.3), 1, rng.uniform(-0.25, 0.25))).normalized()),
                (rng.uniform(-0.45, -0.2), Vector((rng.uniform(-0.3, 0.3), 1, rng.uniform(-0.25, 0.25))).normalized())]
        (y1, n1), (y2, n2) = cuts
        bow, _ = cut_piece(src, Vector((0, y1, 0)), n1, True, rng, scorch_i)
        rest, _ = cut_piece(src, Vector((0, y1, 0)), n1, False, rng, scorch_i)
        mid, _ = cut_piece(rest, Vector((0, y2, 0)), n2, True, rng, scorch_i)
        stern, _ = cut_piece(rest, Vector((0, y2, 0)), n2, False, rng, scorch_i)
        rest.free()
        transform_bm(bow, Matrix.Translation(n1 * 0.34) @ rot_about(Vector((0, y1, 0)), (0.15, 0.05, -0.35)))
        transform_bm(mid, rot_about(Vector((0, (y1 + y2) / 2, 0)), (-0.12, 0.4, 0.12)))
        transform_bm(stern, Matrix.Translation(-n2 * 0.36) @ rot_about(Vector((0, y2, 0)), (-0.2, -0.3, 0.28)))
        ribs_at = [(Vector((0, y1 + 0.2, 0)), n1), (Vector((0, y2 - 0.25, 0)), -n2)]
        for p in (bow, mid, stern):
            append(out, p)
    else:
        y = rng.uniform(-0.25, 0.2) if variant == 0 else rng.uniform(-0.05, 0.3)
        no = Vector((rng.uniform(-0.35, 0.35), 1, rng.uniform(-0.3, 0.3))).normalized()
        co = Vector((0, y, 0))
        r = section_radius(src, co, no)
        front, _ = cut_piece(src, co, no, True, rng, scorch_i)
        back, _ = cut_piece(src, co, no, False, rng, scorch_i)
        if variant == 0:
            # zwei Haelften treiben auseinander
            transform_bm(front, Matrix.Translation(no * 0.38) @ rot_about(co, (0.22, 0.12, -0.42)))
            transform_bm(back, Matrix.Translation(-no * 0.38) @ rot_about(co, (-0.2, -0.32, 0.3)))
            append(out, front)
            append(out, back)
            ribs_at = [(co + no * 0.38, no), (co - no * 0.38, -no)]
        else:
            # vorderer Teil allein, das Heck ist weg (nur verstreute Reste)
            transform_bm(front, rot_about(co, (0.1, 0.35, -0.12)))
            back.free()
            append(out, front)
            ribs_at = [(co, -no)]
        ribs_at = [(c, n, r) for c, n in ribs_at]
    src.free()
    b = builder_from(f"wreck_{size}_{variant}", out, names)
    scorch_patches(b.bm, scorch_i, rng, n=12, r=0.2, holes=0.55)
    _two_sided(b)
    for item in ribs_at:
        c, n = item[0], item[1]
        r = item[2] if len(item) > 2 else 0.25
        ribs(b, c, n, max(0.12, r), rng, n=6)
    debris_at = ribs_at[0][0] if ribs_at else Vector()
    add_debris(b, rng, debris_at, 0.55, 12 if variant == 1 else 9, 0.05)
    return b, key


# ---------------------------------------------------------------- Frachtbehaelter
def box_container(b, loc=(0, 0, 0), body="Container", L=6.0, W=2.4, H=2.6):
    x0, y0, z0 = loc
    b.box(W, L, H, MAT(body), loc=loc, bevel=0.04)
    # Wellblech: senkrechte Sicken an den Seiten, quer auf dem Dach
    n = 13
    for k in range(n):
        y = y0 - L / 2 + 0.45 + k * (L - 0.9) / (n - 1)
        for s in (1, -1):
            b.box(0.07, 0.17, H - 0.35, MAT(body), loc=(x0 + s * (W / 2 + 0.02), y, z0))
        b.box(W - 0.35, 0.17, 0.07, MAT(body), loc=(x0, y, z0 + H / 2 + 0.02))
    # Eckbeschlaege
    for sx in (1, -1):
        for sy in (1, -1):
            for sz in (1, -1):
                b.box(0.32, 0.32, 0.32, MAT("HullDark"), loc=(x0 + sx * (W / 2 - 0.1), y0 + sy * (L / 2 - 0.1), z0 + sz * (H / 2 - 0.1)))
    # Tuer: Rahmen, vier Verschlussstangen mit Griffen
    yd = y0 + L / 2 + 0.03
    b.box(W - 0.2, 0.06, H - 0.2, MAT("ShipPanel"), loc=(x0, yd, z0))
    for k in range(4):
        x = x0 - W * 0.36 + k * W * 0.24
        b.cyl(0.04, H - 0.3, MAT("Steel"), seg=6, loc=(x, yd + 0.07, z0))
        b.box(0.07, 0.12, 0.25, MAT("Hazard"), loc=(x + 0.08, yd + 0.1, z0 - 0.2))
    # Warnstreifen an beiden Enden, Kennschild, Bake
    for sy in (1, -1):
        b.box(W + 0.06, 0.22, H + 0.06, MAT("Hazard"), loc=(x0, y0 + sy * (L / 2 - 0.55), z0))
    b.box(0.03, 1.4, 0.7, MAT("Accent"), loc=(x0 + W / 2 + 0.07, y0, z0 + 0.4))
    b.sphere(0.13, MAT("LightRed"), seg=8, rings=4, loc=(x0 + W / 2 - 0.25, y0 + L / 2 - 0.3, z0 + H / 2 + 0.12))
    b.sphere(0.11, MAT("Light"), seg=8, rings=4, loc=(x0 - W / 2 + 0.25, y0 - L / 2 + 0.3, z0 + H / 2 + 0.12))


def build_container(kind):
    b = Builder(f"container_{kind}")
    if kind == "box":
        box_container(b)
    elif kind == "pair":
        box_container(b, loc=(-1.3, 0.2, 0))
        box_container(b, loc=(1.3, -0.35, 0.15), body="Rust")
        for y in (-1.6, 1.6):   # Spanngurte um beide
            b.ring(2.95, 0.12, 0.25, MAT("Steel"), seg=12, loc=(0, y, 0), rot=(90, 0, 0))
    else:
        # Tankcontainer: Gitterrahmen mit liegendem Druckkessel (fluessige Fracht)
        L, W, H = 6.0, 2.4, 2.6
        for sx in (1, -1):
            for sz in (1, -1):
                b.box(0.18, L, 0.18, MAT("HullDark"), loc=(sx * (W / 2 - 0.09), 0, sz * (H / 2 - 0.09)))
        for sy in (1, -1):
            for sx in (1, -1):
                b.box(0.18, 0.18, H, MAT("HullDark"), loc=(sx * (W / 2 - 0.09), sy * (L / 2 - 0.09), 0))
            b.box(W, 0.18, 0.18, MAT("HullDark"), loc=(0, sy * (L / 2 - 0.09), H / 2 - 0.09))
            b.box(W, 0.18, 0.18, MAT("HullDark"), loc=(0, sy * (L / 2 - 0.09), -H / 2 + 0.09))
            b.beam(Vector((W / 2 - 0.1, sy * (L / 2 - 0.1), -H / 2 + 0.1)), Vector((-W / 2 + 0.1, sy * (L / 2 - 0.1), H / 2 - 0.1)), 0.08, MAT("Steel"))
        b.capsule(Vector(), Vector((0, 1, 0)), L - 0.35, 1.08, MAT("ShipPanel"), seg=14)
        for y in (-1.6, 0.0, 1.6):
            b.ring(1.12, 0.06, 0.16, MAT("Steel"), seg=14, loc=(0, y, 0), rot=(90, 0, 0))
        b.ring(1.13, 0.05, 0.5, MAT("Hazard"), seg=14, loc=(0, 0.8, 0), rot=(90, 0, 0))
        b.cyl(0.14, 0.35, MAT("Steel"), seg=8, loc=(0, 0, 1.15))
        b.cyl(0.22, 0.08, MAT("Hazard"), seg=8, loc=(0, 0, 1.33))
        b.cyl(0.1, 0.4, MAT("Steel"), seg=8, loc=(0.6, 2.3, 0.85))
        # Kennschild auf dem Kessel (Normale 33,7 Grad nach oben), vorher frei neben dem Gitterrahmen
        b.box(0.03, 1.2, 0.5, MAT("Accent"), loc=(0.907, 0, 0.605), rot=(0, -33.7, 0))
        b.sphere(0.13, MAT("LightRed"), seg=8, rings=4, loc=(W / 2 - 0.1, L / 2 - 0.1, H / 2 + 0.05))
    return b


# ---------------------------------------------------------------- Rakete, Erzbrocken
def build_missile():
    b = Builder("missile")
    prof = [(0, -1.0), (0.09, -0.98), (0.12, -0.9), (0.12, 0.55), (0.1, 0.72), (0.06, 0.88), (0, 1.0)]
    b.lathe(prof, MAT("ShipPanel"), seg=10, rot=(-90, 0, 0))   # Achse +Y (Bug)
    b.lathe([(0.122, 0.5), (0.122, 0.6)], MAT("Hazard"), seg=10, rot=(-90, 0, 0))
    b.lathe([(0.122, -0.3), (0.122, -0.22)], MAT("Accent"), seg=10, rot=(-90, 0, 0))
    b.lathe([(0.105, -1.05), (0.07, -0.99)], MAT("HullDark"), seg=10, rot=(-90, 0, 0))
    b.sphere(0.075, MAT("Engine"), seg=8, rings=4, loc=(0, -1.04, 0))
    for k in range(4):
        a = 45 + 90 * k
        d = Vector((math.cos(math.radians(a)), 0, math.sin(math.radians(a))))
        # Flossen: Plattenebene enthaelt die Radialrichtung d (lokal Z = radial), Fuss 0,02 / 0,01 im Rumpf (r = 0,12);
        # vorher lag die Platte tangential 0,07 ueber dem Koerper und schwebte
        b.box(0.02, 0.32, 0.17, MAT("HullDark"), loc=d * (0.12 + 0.085 - 0.02) + Vector((0, -0.8, 0)), rot=(0, 90 - a, 0))
        b.box(0.016, 0.16, 0.09, MAT("ShipPanel"), loc=d * (0.12 + 0.045 - 0.01) + Vector((0, 0.35, 0)), rot=(0, 90 - a, 0))
    return b


def build_chunk():
    b = Builder("ore_chunk")
    rng = random.Random("ore-chunk")
    res = bmesh.ops.create_icosphere(b.bm, subdivisions=2, radius=1.0)
    for v in res["verts"]:
        v.co *= rng.uniform(0.8, 1.1)
        v.co.z *= 0.75
    mi = b._mi(MAT("Rock"))
    for f in b.bm.faces:
        f.material_index = mi
        f.smooth = False
    return b


# ---------------------------------------------------------------- Fern-LOD
def build_lod(key):
    bm, names = ship_bmesh(key, {})
    lod_names = []
    idx = []
    for n in names:
        t = LOD_MAP.get(n, "ShipHull")
        if t not in lod_names:
            lod_names.append(t)
        idx.append(lod_names.index(t))
    for f in bm.faces:
        f.material_index = idx[f.material_index]
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    b = builder_from(key, bm, lod_names)
    tris = sum(len(f.verts) - 2 for f in b.bm.faces)
    ob = b.finish(normalize="none", sharp_angle=40.0)
    bpy.context.scene.collection.objects.link(ob)
    mod = ob.modifiers.new("dec", "DECIMATE")
    mod.ratio = min(1.0, LOD_TRIS[ship_models.SHIPS[key][1]] / max(1, tris))
    mod.use_collapse_triangulate = True
    return ob, tris


def tris_of(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    me = ob.evaluated_get(dg).to_mesh()
    t = sum(len(p.vertices) - 2 for p in me.polygons)
    ob.evaluated_get(dg).to_mesh_clear()
    return t


def export(ob, path):
    bpy.context.scene.collection.objects.link(ob) if ob.name not in bpy.context.scene.collection.objects else None
    bs.export_glb(ob, path)


def finish_export(b, path, normalize="length", radius=1.0):
    ob = b.finish(normalize=normalize, target_radius=radius)
    bpy.context.scene.collection.objects.link(ob)
    t = tris_of(ob)
    bs.export_glb(ob, path)
    nm = len(ob.data.materials)
    bpy.data.objects.remove(ob, do_unlink=True)
    return t, nm


def main():
    opt = args()
    out = opt["outdir"] or OUT
    lod_out = opt["lodout"] or (os.path.join(opt["outdir"], "lod") if opt["outdir"] else LOD_OUT)
    os.makedirs(out, exist_ok=True)
    only = opt["only"]
    meta_path = os.path.join(out, "debris.json")
    meta = {"axes": "Wie Schiffe: Bug (laengste Achse) in Godot -Z, Laenge 2 (Halblaenge 1), Ursprung = Bounding-Box-Mitte",
            "wrecks": {}, "models": {}}
    if os.path.exists(meta_path):
        with open(meta_path, encoding="utf-8") as f:
            meta.update(json.load(f))

    def want(k):
        return only is None or k in only

    bs.reset()
    bs.setup_scene()
    if want("wrecks"):
        for size, keys in WRECK_SOURCES.items():
            meta["wrecks"][size] = []
            for v in range(len(keys)):
                b, src = build_wreck(size, v)
                name = f"wreck_{size}_{v}"
                t, nm = finish_export(b, os.path.join(out, name + ".glb"))
                meta["wrecks"][size].append(name)
                meta["models"][name] = {"source": src, "tris": t, "materials": nm}
                print(f"{name:16s} aus {src:16s} tris={t:5d} mats={nm}")
    if want("containers"):
        for kind in ("box", "pair", "tank"):
            name = f"container_{kind}"
            t, nm = finish_export(build_container(kind), os.path.join(out, name + ".glb"))
            meta["models"][name] = {"tris": t, "materials": nm}
            print(f"{name:16s} tris={t:5d} mats={nm}")
    if want("missile"):
        t, nm = finish_export(build_missile(), os.path.join(out, "missile.glb"))
        meta["models"]["missile"] = {"tris": t, "materials": nm}
        print(f"missile          tris={t:5d} mats={nm}")
    if want("chunk"):
        t, nm = finish_export(build_chunk(), os.path.join(out, "ore_chunk.glb"), normalize="plane", radius=0.7)
        meta["models"]["ore_chunk"] = {"tris": t, "materials": nm}
        print(f"ore_chunk        tris={t:5d} mats={nm}")
    with open(meta_path, "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
        f.write("\n")
    if want("lod"):
        os.makedirs(lod_out, exist_ok=True)
        for key in ship_models.SHIPS:
            ob, full = build_lod(key)
            t = tris_of(ob)
            bs.export_glb(ob, os.path.join(lod_out, key + ".glb"))
            print(f"LOD {key:16s} {full:5d} -> {t:4d} tris, mats={len(ob.data.materials)}")
            bpy.data.objects.remove(ob, do_unlink=True)


if __name__ == "__main__":
    main()
