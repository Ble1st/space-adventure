"""Ein prozedurales Modell je Schiffsmodell (Key = shipModels[].key in default-world.json,
ohne unit_player) plus die kommenden Kampfschiffe corvette und missile_boat.

Gestaltungsregeln
- Vollstaendig geschlossene Raumschiffe: ein durchgehender Rumpf (Builder.loft aus Querschnitten),
  oben und unten gestaltet, kein Deck, keine aufgesetzten Bruecken, nichts offen.
- Rumpffamilien (shape): Sechskant-Frachter, Zigarre, Linse, Raute, Ei, Katamaran/Gondeln,
  Pfeil mit Triebwerksgondeln, Hammerkopf, schwerer Kasten, Stufenkeil, Asymmetrisch, Tankspindel.
- Frachtraum sichtbar zur Kapazitaet: je CARGO_PER_SEGMENT (20) Einheiten ein Frachtsegment der festen
  Laenge SEG (in allen Groessenklassen gleich, die Klassen haben feste Baulaengen S 10, M 15, L 26),
  jedes Segment mit Ladetor/Klappe und Spant. Tanker: ein Druckkoerper je Segment.
- Bis zu zehn Materialien je Schiff, Positionslichter backbord rot, steuerbord blau.

Achsen beim Bauen (Blender): Bug = +Y, oben = +Z, Steuerbord = +X. Nach glTF-Export (Y-up)
zeigt der Bug in Godot nach -Z (Godot-Vorwaerts), oben nach +Y.
Builder.finish(normalize="length") zentriert die Bounding-Box und normiert die Laenge auf 2.
"""

import math
from mathutils import Vector

import bmesh
from mathutils import Euler, Matrix, Quaternion

from stationkit import Builder, material as _material, polar, qdir

# Schiffe nutzen den hellen Rumpfsatz statt der dunklen Stationsfarben.
SHIPMAP = {"Hull": "ShipHull", "Steel": "ShipPanel", "Armor": "ShipArmor"}


def M(name):
    return _material(SHIPMAP.get(name, name))

SHIPS = {}
SIZE_SCALE = {"S": 1.0, "M": 1.5, "L": 2.4, "XL": 3.6}
CARGO_PER_SEGMENT = 20
SEG = 0.8          # Laenge eines Frachtsegments in Baueinheiten
CARGO = {}         # key -> (Kapazitaet, sichtbare Segmente), fuer Bericht und Pruefung


ROLE = {}        # key -> "Handel" | "Bergbau/Bau" | "Kampf"


def ship(key, size, idea, name=None, cargo=0, role=None):
    def deco(fn):
        SHIPS[key] = (fn, size, idea, name)
        ROLE[key] = role or ("Kampf" if cargo == 0 else "Handel")
        CARGO[key] = (cargo, round(cargo / CARGO_PER_SEGMENT))
        return fn
    return deco


MAX_MATERIALS = 10
MERGE = (("Hull", "HullDark"), ("Hazard", "Accent"), ("ShipArmor", "ShipPanel"), ("Window", "Glass"),
         ("Rust", "ShipPanel"), ("Copper", "ShipPanel"), ("Glow", "Engine"), ("Steel", "ShipPanel"),
         ("Window", "Light"))


def merge_material(b, src, dst):
    names = [m.name for m in b.mats]
    if src not in names:
        return
    if dst not in names:
        b.mats.append(M(dst))
        names.append(dst)
    si, di = names.index(src), names.index(dst)
    for f in b.bm.faces:
        if f.material_index == si:
            f.material_index = di
    for f in b.bm.faces:
        if f.material_index > si:
            f.material_index -= 1
    del b.mats[si]


# Verbreiterung je Schiff (Durchlauf 5): Rumpf-Lofts werden in X gestreckt, alle anderen Bauteile
# behalten ihre Form und wandern mit ihrem Schwerpunkt nach aussen.
WIDEN_DEFAULT = 1.15
WIDEN = {
    "unit_trader_100": 1.322,
    "unit_trader_60": 1.552,
    "unit_miner_100": 1.150,
    "unit_miner_60": 1.495,
    "pip": 1.150,
    "nomad": 1.380,
    "prospector": 1.150,
    "swift": 1.155,
    "shuttle": 1.155,
    "pelikan": 1.2,
    "pickaxe": 1.150,
    "corsair": 1.150,
    "falcon": 1.150,
    "mule": 1.380,
    "hauler": 1.438,
    "tinker": 1.150,
    "cistern": 1.552,
    "behemoth": 1.725,
    "rockbreaker": 1.380,
    "excavator": 1.265,
    "foreman": 1.667,
    "quarry": 1.667,
    "rockbreaker_ii": 1.150,
    "warden": 1.150,
    "corvette": 1.380,
    "missile_boat": 1.050,
    "bastion": 1.265,
    "bomber": 1.150,
    "gunboat": 1.322,
    "destroyer": 1.208,
    "battlecruiser": 1.265,
    "strip_miner": 1.495,
    "salvager": 1.30,
}

# Abbauart und bewegliche Werkzeuge (Durchlauf 5)
MINING = {"unit_miner_100": "contact", "unit_miner_60": "contact", "prospector": "contact", "pickaxe": "contact",
          "rockbreaker": "contact", "excavator": "contact", "strip_miner": "contact", "quarry": "contact",
          "rockbreaker_ii": "contact", "pip": "laser", "tinker": "laser"}
ROTOR_INFO = {}     # key -> {"rotors": [...], "jaws": [...], "contactRadius": r}


def rotor(b, name, center, axis, kind="rotor", spin=""):
    """Eigenes Teilobjekt (eigener glTF-Node). Geometrie wird in Schiffskoordinaten gebaut;
    beim Abschluss liegt der Node-Ursprung auf center und seine lokale Z-Achse auf axis."""
    rb = Builder(name)
    rb.center, rb.axis, rb.kind, rb.spin = Vector(center), Vector(axis).normalized(), kind, spin
    if not hasattr(b, "parts"):
        b.parts = []
    b.parts.append(rb)
    return rb


def _islands(bm):
    seen = set()
    for v in bm.verts:
        if v in seen:
            continue
        stack, isl = [v], []
        seen.add(v)
        while stack:
            u = stack.pop()
            isl.append(u)
            for e in u.link_edges:
                w = e.other_vert(u)
                if w not in seen:
                    seen.add(w)
                    stack.append(w)
        yield isl


def widen(b, f, parts=()):
    if abs(f - 1.0) < 1e-6:
        return
    lv = getattr(b, "loft_verts", set())
    for isl in _islands(b.bm):
        if isl[0] in lv:
            for v in isl:
                v.co.x *= f
        else:
            cx = sum(v.co.x for v in isl) / len(isl)
            for v in isl:
                v.co.x += cx * (f - 1)
    # Gelenkketten (Manipulator): jedes Glied wandert mit seinem Gelenk; liegt das naechste Gelenk bei anderem x, wird das Glied
    # entlang seiner Laengsachse so geschert, dass sein Ende genau im naechsten Gelenk endet (sonst klafft zwischen Unterarm und Greifer
    # eine Luecke, weil jedes Teil starr um den EIGENEN Gelenk-x verschoben wird).
    arms = [rb for rb in parts if rb.kind == "arm"]
    centers = {id(rb): rb.center.copy() for rb in parts}
    nxt = {id(a): c for a, c in zip(arms, arms[1:])}
    for rb in parts:
        c0 = centers[id(rb)]
        dx = c0.x * (f - 1)
        shear = None
        n = nxt.get(id(rb))
        if n is not None:
            e = centers[id(n)]
            ln = e - c0
            if ln.length_squared > 1e-9:
                shear = (c0, ln, (e.x - c0.x) * (f - 1))
        rb.center.x += dx
        for v in rb.bm.verts:
            v.co.x += dx
            if shear is not None:
                a, ln, ddx = shear
                t = max(0.0, min(1.0, (Vector((v.co.x - dx, v.co.y, v.co.z)) - a).dot(ln) / ln.length_squared))
                v.co.x += ddx * t


# ---------------------------------------------------------------- Steuerduesen (RCS) und Triebwerksduesen (Wenden und Steuerduesen)
def auto_rcs(b):
    """Je ein Duesenblock pro Seite an Bug und Heck (vorhandene Bloecke werden mitbenutzt) plus Frontduese am Bug.
    Setzt b.rcs_out = [(pos, dir, kind)] in Baueinheiten (Blender: Bug +Y); die Bloecke sitzen mit der halben Dicke im Rumpf."""
    verts = [v.co.copy() for v in b.bm.verts]
    ys = [c.y for c in verts]
    ylo, yhi = min(ys), max(ys)
    L = yhi - ylo
    s = max(0.25, L * 0.024)
    existing = list(getattr(b, "rcs_pts", []))
    out = []
    for kind, yy in (("bow", yhi - 0.2 * L), ("stern", ylo + 0.12 * L)):
        slab = [c for c in verts if abs(c.y - yy) < 0.05 * L]
        if len(slab) < 4:
            continue
        zc = sum(c.z for c in slab) / len(slab)
        zh = max(c.z for c in slab) - min(c.z for c in slab)
        band = [c for c in slab if abs(c.z - zc) <= 0.2 * max(zh, 1e-6)] or slab
        top = max(band, key=lambda c: c.x)
        for side in (1, -1):
            x = top.x
            pos = Vector((side * x, yy, top.z))
            near = [(q, qs) for q, qs in existing if q.x * side > 0 and abs(q.y - yy) < 0.12 * L]
            if near:
                q, qs = min(near, key=lambda t: abs(t[0].y - yy))
                pos = q.copy()
                half = 0.3 * qs
            else:
                b.rcs(pos, s=s)
                half = 0.3 * s
            out.append((pos + Vector((side * half * 1.1, 0, 0)), Vector((side, 0, 0)), kind, pos, half))
            if kind == "bow":
                # Frontduese: kleiner Zylinder nach vorn am Block
                fp = pos + Vector((0, half * 1.05, 0))
                b.cyl(0.12 * s / 0.6 * 0.6, 0.35 * s, material_for("Hull"), seg=6, loc=fp, rot=qdir(Vector((0, 1, 0))), r2=0.2 * s, caps=False)
                out.append((fp + Vector((0, 0.3 * s, 0)), Vector((0, 1, 0)), "front", pos, half))
    b.rcs_out = out


def material_for(name):
    return _material(SHIPMAP.get(name, name))


def engine_nozzles(ob, c0=None):
    """Triebwerksduesen aus den Engine-Schubflaechen des fertigen Rumpfs (Godot-Modellraum): je Insel mit nach hinten (-Y) zeigender
    Normale Mittelpunkt und Radius. Liefert [{pos, r}] sortiert von links nach rechts, hinten nach vorn."""
    me = ob.data
    names = [m.name.split(".")[0] if m else "" for m in me.materials]
    mis = {i for i, n in enumerate(names) if n == "Engine"}
    if not mis:
        return []
    bm = bmesh.new()
    bm.from_mesh(me)
    seen, out = set(), []
    for f in bm.faces:
        if f.material_index not in mis or f in seen:
            continue
        stack, comp = [f], []
        seen.add(f)
        while stack:
            g = stack.pop()
            comp.append(g)
            for v in g.verts:
                for h in v.link_faces:
                    if h.material_index in mis and h not in seen:
                        seen.add(h)
                        stack.append(h)
        nrm = Vector((0, 0, 0))
        area = 0.0
        for g in comp:
            nrm += g.normal * g.calc_area()
            area += g.calc_area()
        if area <= 1e-9 or nrm.length < 1e-9:
            continue
        nrm.normalize()
        if nrm.y > -0.6:
            continue   # nur nach hinten (Heck) gerichtete Schubflaechen
        vs = {v for g in comp for v in g.verts}
        cen = sum((v.co for v in vs), Vector()) / len(vs)
        r = max((v.co - cen).length for v in vs)
        out.append({"pos": [round(cen.x, 4), round(cen.z, 4), round(-cen.y, 4)], "r": round(r, 4)})
    bm.free()
    out.sort(key=lambda e: (round(e["pos"][0], 2), e["pos"][2]))
    return out


# ---------------------------------------------------------------- Harpunenwerfer (Ankertrossen beim Kontaktabbau)
def harpoons(b, base, d, s=1.0, pair=True, up=(0, 0, 1)):
    """Harpunenwerfer am Bug: base = Lafettenfuss am Rumpf, d = Abschussrichtung (nach vorn-aussen).
    pair=True legt zusaetzlich das exakte Spiegelbild (x -> -x) an. Gebaut wird erst in build() nach dem
    Verbreitern (der Werfer wandert starr mit seinem Fuss), damit die Paare spiegelgleich bleiben."""
    if not hasattr(b, "harpoon_specs"):
        b.harpoon_specs = []
    b.harpoon_specs.append((Vector(base), Vector(d).normalized(), s, Vector(up), pair))


def _copy_into(dst, src, mirror=False, shift=None):
    """Kopiert die Geometrie eines Builders in einen anderen, optional an der Mittelebene gespiegelt."""
    shift = shift or Vector()
    vmap = {}
    for v in src.bm.verts:
        co = v.co.copy()
        if mirror:
            co.x = -co.x
        vmap[v] = dst.bm.verts.new(co + shift)
    for f in src.bm.faces:
        vs = [vmap[v] for v in f.verts]
        if mirror:
            vs.reverse()
        dst._face(vs, dst._mi(src.mats[f.material_index]))


def _harpoon_geo(base, d, s, up):
    """Werfer (Rumpfteil) und Harpune (eigener Node) als zwei Builder, in Schiffskoordinaten."""
    L, r = 1.0 * s, 0.2 * s
    q = qdir(d)
    muzzle = base + d * L
    w = d.cross(up).normalized()
    u = w.cross(d).normalized()
    lb = Builder("launcher")
    lb.lathe([(r, 0), (r, L)], M("HullDark"), 6, loc=base, rot=q, cap_bottom=True)
    lb.lathe([(r * 1.18, L * 0.7), (r * 1.18, L * 0.95)], M("Hazard"), 6, loc=base, rot=q)
    lb.lathe([(0.3 * s, -0.32 * s), (0.3 * s, 0.32 * s)], M("Steel"), 5, loc=base - d * 0.18 * s - u * 0.06 * s,
             rot=qdir(w), cap_bottom=True, cap_top=True)
    yaw = math.degrees(math.atan2(d.y, d.x)) - 90
    lb.box(0.36 * s, 0.95 * s, 0.18 * s, M("HullDark"), loc=base + d * (0.4 * L) - u * (r + 0.07 * s), rot=(0, 0, yaw))
    hb = Builder("harpoon")
    hb.strut(muzzle - d * (0.6 * L), muzzle, 0.06 * s, M("Steel"), seg=4)
    hb.lathe([(0.13 * s, 0), (0, 0.42 * s)], M("Steel"), 4, loc=muzzle, rot=q, cap_bottom=True)
    hb.lathe([(0.05 * s, 0.02 * s), (0.24 * s, -0.2 * s)], M("Hazard"), 4, loc=muzzle, rot=q)
    return lb, hb, muzzle


def build_harpoons(b, f):
    """Legt die angemeldeten Werfer an (nach widen): Rumpfgeometrie in b, je Harpune ein Teil-Node."""
    n = 0
    for base, d, s, up, pair in getattr(b, "harpoon_specs", []):
        base = base + Vector((base.x * (f - 1), 0, 0))
        lb, hb, muzzle = _harpoon_geo(base, d, s, up)
        sides = [False, True] if pair else [False]
        for mirror in sides:
            _copy_into(b, lb, mirror)
            mz = muzzle.copy()
            dd = d.copy()
            if mirror:
                mz.x, dd.x = -mz.x, -dd.x
            rb = rotor(b, "Harpoon_%d" % n, mz, dd, kind="harpoon", spin="")
            _copy_into(rb, hb, mirror)
            n += 1
        lb.bm.free()
        hb.bm.free()


# Nachmessung "Turm schwenkt in den Rumpf" (tools/blender/verify_turret_sweep.py, docs/KAMPF.md "Tuerme drehen sichtbar"): zusaetzliche Anhebung der Drehachse
# je Modell und Slot in NORMIERTEN Einheiten (Halblaenge 1) entlang der Turmachse; der Sockel bekommt einen Fuss (Zylinder) bis zur Deckhoehe.
TURRET_LIFT_EXTRA = {
    "pip": {6: 0.03},
    "battlecruiser": {8: 0.03, 9: 0.03},
    "carrier": {9: 0.05, 10: 0.05},
}


def raise_turrets(b, key, parts):
    extra = TURRET_LIFT_EXTRA.get(key)
    if not extra:
        return
    co = [v.co.copy() for v in b.bm.verts] + [v.co.copy() for rb in parts for v in rb.bm.verts]
    k0 = 2.0 / (max(c.y for c in co) - min(c.y for c in co))
    for rb in parts:
        if rb.kind not in ("turret", "pd") or not rb.name.startswith("Turret_"):
            continue
        slot = int(rb.name.split("_")[1])
        if slot not in extra:
            continue
        lift = extra[slot] / k0
        ax = Vector(rb.axis).normalized()
        base = Vector(rb.center)
        for v in rb.bm.verts:
            v.co = v.co + ax * lift
        rb.center = base + ax * lift
        for hp in b.hardpoints:
            if hp["slot"] == slot:
                hp["pos"] = Vector(hp["pos"]) + ax * lift
        # Fuss vom alten Sockelboden bis zum neuen (HullDark wie der Sockel), damit nichts schwebt
        b.cyl(0.55 * getattr(rb, "tsize", 0.4), lift, M("HullDark"), seg=8, loc=base + ax * (lift / 2), rot=qdir(ax))


def _hull_tree(ob):
    from mathutils.bvhtree import BVHTree
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bm.transform(ob.matrix_world)
    t = BVHTree.FromBMesh(bm)
    bm.free()
    return t


def socket_foot(rb, tree, cen, q, tol=0.003, sink=0.012):
    """Turm-/PD-Sockel schweben, wenn die Rumpfhaut unter ihnen tiefer liegt als die Sockelflaeche (Verbreiterung, schraege
    Decks). Vom Sockelrand und der Mitte wird entlang der Drehachse abwaerts auf die Huelle gemessen und ein Fuss
    (Zylinder, gleiche Achse, dreht mit) bis zur tiefsten Trefferstelle plus kleiner Einsinktiefe angesetzt. rb.bm ist
    schon im lokalen Turmraum (Achse = +Z, Sockelboden bei z = 0), cen/q = Ort und Drehung des Nodes im Schiffsraum."""
    low = min(v.co.z for v in rb.bm.verts)
    base = [v for v in rb.bm.verts if v.co.z < low + 1e-4]
    if not base:
        return 0.0
    r = max(math.hypot(v.co.x, v.co.y) for v in base)
    ax = (q @ Vector((0, 0, 1))).normalized()
    gap = 0.0
    for lx, ly in ((0, 0), (0.8 * r, 0), (-0.8 * r, 0), (0, 0.8 * r), (0, -0.8 * r)):
        p = cen + q @ Vector((lx, ly, low))
        hit = tree.ray_cast(p + ax * 0.05, -ax, 0.5)
        if hit[0] is None:
            continue
        g = hit[3] - 0.05 - 0.0
        if g > tol:
            gap = max(gap, g)
    if gap <= 0.0:
        return 0.0
    h = gap + sink
    rb.cyl(0.8 * r, h, M("HullDark"), seg=6, loc=(0, 0, low - h / 2 + sink * 0.5), caps=False)
    return gap


def build(key):
    fn = SHIPS[key][0]
    b = Builder(key)
    b.hardpoints = []
    fn(b)
    parts = getattr(b, "parts", [])
    raise_turrets(b, key, parts)
    f = WIDEN.get(key, WIDEN_DEFAULT)
    widen(b, f, parts)
    for hp in b.hardpoints:
        hp["pos"] = hp["pos"] + Vector((hp["ax"] * (f - 1), 0, 0))
    build_harpoons(b, f)
    auto_rcs(b)
    parts = getattr(b, "parts", [])
    for src, dst in MERGE:
        if len(b.mats) <= MAX_MATERIALS:
            break
        merge_material(b, src, dst)
    # Teil-Nodes nutzen nur Materialien, die der Rumpf auch hat (gemeinsame Grenze von 10)
    hull_names = {m.name for m in b.mats}
    for rb in parts:
        for src, dst in MERGE:
            if src not in hull_names and src in {m.name for m in rb.mats}:
                merge_material(rb, src, dst)
    b.name = "Hull"
    # gemeinsame Normierung: Laenge (inkl. Teile) = 2, Bounding-Box-Mitte = Ursprung
    co = [v.co.copy() for v in b.bm.verts] + [v.co.copy() for rb in parts for v in rb.bm.verts]
    lo = Vector((min(c.x for c in co), min(c.y for c in co), min(c.z for c in co)))
    hi = Vector((max(c.x for c in co), max(c.y for c in co), max(c.z for c in co)))
    c0 = (lo + hi) / 2
    k = 2.0 / (hi.y - lo.y)
    for v in b.bm.verts:
        v.co = (v.co - c0) * k
    ob = b.finish(normalize="none")
    ob.name = "Hull"
    hull_tree = _hull_tree(ob)
    info = {"rotors": [], "jaws": [], "contactRadius": 0.0, "hardpoints": [], "anchors": []}
    info["rcs"] = [{"pos": [round((p.x - c0.x) * k, 4), round((p.z - c0.z) * k, 4), round(-(p.y - c0.y) * k, 4)],
                    "dir": [round(d.x, 4), round(d.z, 4), round(-d.y, 4)], "kind": kd} for p, d, kd, _, _ in getattr(b, "rcs_out", [])]
    info["engines"] = engine_nozzles(ob)
    for rb in parts:
        if rb.kind in ("turret", "pd"):
            # Turm: Blender-lokales +Z (Drehachse) wird nach dem glTF-Export zum lokalen +Y des Nodes,
            # das Rohr (Blender +Y) zeigt in Ruhe nach lokal -Z.
            q = rb.q
        else:
            # Werkzeug: Blender-lokales +Y wird zum lokalen -Z des Nodes (Drehung um lokale Z-Achse).
            q = Vector((0, 1, 0)).rotation_difference(rb.axis)
        qi = q.inverted()
        cen = (rb.center - c0) * k
        rmax = 0.0
        for v in rb.bm.verts:
            w = (v.co - c0) * k
            rmax = max(rmax, math.hypot(w.x - cen.x, w.z - cen.z))
            v.co = qi @ (w - cen)
        if rb.kind in ("turret", "pd"):
            socket_foot(rb, hull_tree, cen, q)
        po = rb.finish(normalize="none", attach=False)
        po.name = rb.name
        po.rotation_mode = "QUATERNION"
        po.rotation_quaternion = q
        po.location = cen
        po.parent = ob
        if rb.kind in ("turret", "pd"):
            continue
        if rb.kind == "harpoon":
            dv = rb.axis
            info["anchors"].append({"node": rb.name,
                                    "pos": [round(cen.x, 4), round(cen.z, 4), round(-cen.y, 4)],
                                    "dir": [round(dv.x, 4), round(dv.z, 4), round(-dv.y, 4)]})
            continue
        entry = {"node": rb.name, "axis": "z", "spin": rb.spin}  # lokale Godot-Z-Achse
        if rb.kind == "arm":
            # Manipulatorgelenk: Reihenfolge Schulter -> Greifer; pivot/tip in Godot-Modellkoordinaten (Hull-Kindraum)
            entry["pivot"] = [round(cen.x, 4), round(cen.z, 4), round(-cen.y, 4)]
            if getattr(rb, "tip", None) is not None:
                tn = (rb.tip - c0) * k
                entry["tip"] = [round(tn.x, 4), round(tn.z, 4), round(-tn.y, 4)]
            info.setdefault("arms", []).append(entry)
            continue
        if rb.kind == "jaw":
            info["jaws"].append(entry)
        else:
            info["rotors"].append(entry)
            info["contactRadius"] = round(max(info["contactRadius"], rmax), 3)
    for hp in sorted(b.hardpoints, key=lambda h: h["slot"]):
        pn = (hp["pos"] - c0) * k
        d = hp["dir"].normalized()
        e = {"slot": hp["slot"], "kind": hp["kind"],
             "pos": [round(pn.x, 4), round(pn.z, 4), round(-pn.y, 4)],      # Godot: Bug -Z, oben +Y
             "dir": [round(d.x, 4), round(d.z, 4), round(-d.y, 4)]}
        if hp.get("node"):
            e["node"] = hp["node"]
        if hp.get("empty"):
            e["empty"] = True
        sz = hp.get("size")
        if isinstance(sz, tuple):
            e["size"] = [round(sz[0] * k, 4), round(sz[1] * k, 4)]   # Schachtfeld: Breite (X) x Tiefe (Z)
        elif sz is not None:
            e["size"] = round(sz * k, 4)                               # Turm: Massstab der Waffenmodelle (s = 1)
        info["hardpoints"].append(e)
    ROTOR_INFO[key] = info
    return ob


# ---------------------------------------------------------------- Geschuetzstellungen (Hardpoints)
def _hp(b, slot, kind, pos, d, ax, node=None, empty=False, size=None):
    b.hardpoints.append({"slot": slot, "kind": kind, "pos": Vector(pos), "dir": Vector(d), "ax": ax,
                         "node": node, "empty": empty, "size": size})


def _burned_gun(rb, kind, s, length, twin, empty, heavy):
    """Eingebranntes Geschuetz (Optik vor "Geschuetze je Modul"): Stationen bekommen ihre Waffen nicht zur Laufzeit
    aufgesetzt (SectorView bindet nur die Stellungen), ihre Tuerme muessen die Rohre also im Modell tragen.
    Gibt die Muendung im Turm-Raum zurueck."""
    if kind == "pd":
        rb.cyl(0.45 * s, 0.3 * s, M("HullDark"), seg=6, loc=(0, 0, 0.15 * s))
        rb.sphere(0.42 * s, M("Steel"), seg=6, rings=4, loc=(0, 0, 0.3 * s), half=True)
        p0 = V(0, 0.2 * s, 0.55 * s)
        tip = p0 + V(0, length * s, 0)
        rb.strut(p0, tip, 0.06 * s, M("HullDark"), seg=4)
        rb.box(0.14 * s, 0.14 * s, 0.1 * s, M("LightRed"), loc=(0, -0.25 * s, 0.6 * s))
        return tip
    rb.cyl(0.78 * s, 0.3 * s, M("HullDark"), seg=8, loc=(0, 0, 0.15 * s))
    hx = [(-0.62, -0.7), (0.62, -0.7), (0.78, 0.15), (0.4, 0.62), (-0.4, 0.62), (-0.78, 0.15)]
    rb.prism([(x * s, y * s) for x, y in hx], 0.5 * s, M("Steel"), loc=(0, 0, 0.55 * s), top_scale=0.82)
    rb.box(0.9 * s, 0.14 * s, 0.05 * s, M("Accent"), loc=(0, -0.38 * s, 0.81 * s))
    zb = 0.55 * s
    if heavy:
        rb.cyl(1.0 * s, 0.14 * s, M("HullDark"), seg=10, loc=(0, 0, 0.07 * s))
        rb.box(0.5 * s, 0.9 * s, 0.22 * s, M("Armor"), loc=(0, 0.1 * s, 0.9 * s))   # sitzt auf dem Sockel (Oberkante 0,8 s)
        for o in (-0.3, 0.3):
            a = V(o * s, 0.35 * s, zb + 0.08 * s)
            bb = a + V(0, length * s, 0)
            rb.strut(a, bb, 0.15 * s, M("HullDark"), seg=6)
            rb.strut(a, a + V(0, 0.55 * length * s, 0), 0.2 * s, M("Steel"), seg=6)
            rb.cyl(0.19 * s, 0.28 * s, M("Steel"), seg=6, loc=bb - V(0, 0.14 * s, 0), rot=(-90, 0, 0))
            rb.sphere(0.12 * s, M("Light"), seg=6, rings=4, loc=bb + V(0, 0.02 * s, 0))
        return V(0, 0.35 * s + length * s, zb + 0.08 * s)
    if empty:
        rb.box(0.5 * s, 0.5 * s, 0.06 * s, M("HullDark"), loc=(0, 0, 0.8 * s))
        return V(0, 0.0, 0.81 * s)
    for o in ((-0.22, 0.22) if twin else (0.0,)):
        a = V(o * s, 0.45 * s, zb)
        bb = a + V(0, length * s, 0)
        rb.strut(a, bb, 0.09 * s, M("HullDark"), seg=5)
        rb.cyl(0.13 * s, 0.2 * s, M("HullDark"), seg=5, loc=bb - V(0, 0.1 * s, 0), rot=(-90, 0, 0))
    return V(0, 0.45 * s + length * s, zb)


def hp_turret(b, slot, base, s=0.5, twin=False, up=True, side=0, length=1.6, kind="turret", empty=False,
              node=None, heavy=False, lift=0.0):
    """Drehturm-SOCKEL als eigener Node Turret_<slot>: Ursprung auf der Drehachse (Sockelmitte), Drehachse nach
    Export = lokales +Y, Rohr in Ruhe nach lokal -Z (Bugrichtung). up=False: Bauchturm, side=+-1: Flanke.
    Seit "Geschuetze je Modul" traegt der Rumpf nur den Sockel (Ring bzw. PD-Sockel); die Waffe selbst ist ein
    eigenes Modell (build_weapons.py) und wird zur Laufzeit je nach Fit aufgesetzt. twin/length/heavy/empty
    beschreiben die alte Fest-Optik und sind nur noch Auslieferungsform: empty=True = Slot ist im Standard-Fit leer.
    Muendung (pos) = Ruhewert der alten Optik; die Laufzeit nimmt die Muendung des aufgesetzten Waffenmodells."""
    if side:
        q = Euler((0, math.radians(90 * side), 0)).to_quaternion()
    elif up:
        q = Quaternion()
    else:
        q = Euler((0, math.pi, 0)).to_quaternion()
    base = Vector(base) + (q @ Vector((0, 0, 1))) * lift   # lift: Drehachse entlang der Achse auf Deckhoehe anheben (Turm-Klipp-Pruefung)
    name = node or ("Turret_%d" % slot)
    rb = Builder(name)
    rb.kind, rb.q, rb.center, rb.axis, rb.spin = kind, q, Vector(base), q @ Vector((0, 0, 1)), ""
    rb.tsize = s
    if getattr(b, "burn_guns", False):
        tip = _burned_gun(rb, kind, s, length, twin, empty, heavy)   # Stationen: Geschuetz eingebrannt (kein Laufzeit-Aufsatz)
    elif kind == "pd":
        rb.cyl(0.45 * s, 0.3 * s, M("HullDark"), seg=6, loc=(0, 0, 0.15 * s))
        tip = V(0, 0.2 * s + length * s, 0.55 * s)
    else:
        rb.cyl(0.78 * s, 0.3 * s, M("HullDark"), seg=8, loc=(0, 0, 0.15 * s))
        tip = V(0, 0.45 * s + length * s, 0.55 * s)
    M4 = Matrix.Translation(Vector(base)) @ q.to_matrix().to_4x4()
    bmesh.ops.transform(rb.bm, matrix=M4, verts=rb.bm.verts)
    if not hasattr(b, "parts"):
        b.parts = []
    b.parts.append(rb)
    _hp(b, slot, kind, M4 @ tip, q @ Vector((0, 1, 0)), Vector(base).x, node=name, empty=empty, size=s)
    return rb


GUN_REF = 2.0   # Laenge der starren Waffenmodelle (gun_*.glb in build_weapons.py)


def hp_gun(b, slot, p, length, r=0.11):
    """Starre Bugwaffe: der Rumpf traegt nur einen kurzen Stumpf an der Rohrwurzel p, die Waffe (gun_*.glb) sitzt
    zur Laufzeit dort; Muendung = p + length nach vorn."""
    p = Vector(p)
    b.box(r * 3.2, 0.5, r * 3.0, M("Steel"), loc=p + Vector((0, 0.05, 0)))
    _hp(b, slot, "gun", p + V(0, length, 0), (0, 1, 0), p.x, size=length / GUN_REF)


def hp_shafts(b, slot, c, rows=2, cols=2, cell=0.34, d=(0, 0, 1), down=False):
    """Raketenschaechte: die Huelle traegt nur die flache Grundplatte, das Schachtfeld (missile_*.glb, Grundflaeche
    1 x 1 skaliert auf Breite x Tiefe) wird zur Laufzeit je nach Werfermodul aufgesetzt, Austritt nach d
    (Standard: nach oben). Position = Mitte der Oeffnungen."""
    c = Vector(c)
    sg = -1 if down else 1
    if down:
        d = (0, 0, -1)
    w, h = cols * cell + 0.16, rows * cell + 0.16
    b.box(w + 0.1, h + 0.1, 0.06, M("Accent"), loc=c)
    _hp(b, slot, "missile", c + V(0, 0, 0.03 * sg), d, c.x, size=(w, h))


def V(x, y, z):
    return Vector((x, y, z))


def segs(key):
    return CARGO[key][1]


# ---------------------------------------------------------------- Rumpf-Hilfen
def interp(secs, y):
    for a, c in zip(secs, secs[1:]):
        if a[0] >= y >= c[0]:
            t = (a[0] - y) / (a[0] - c[0]) if a[0] != c[0] else 0.0
            za = a[3] if len(a) > 3 else 0.0
            zc = c[3] if len(c) > 3 else 0.0
            return a[1] + (c[1] - a[1]) * t, a[2] + (c[2] - a[2]) * t, za + (zc - za) * t
    last = secs[-1] if y < secs[-1][0] else secs[0]
    return last[1], last[2], (last[3] if len(last) > 3 else 0.0)


def band(b, secs, y, mat="HullDark", t=0.22, g=1.05, shape="oct", x=0.0, c=0.35, cap=True):
    """Spant/Panzerkragen an Stelle y."""
    w, h, z = interp(secs, y)
    b.loft([(y + t / 2, w * g, h * g, z), (y - t / 2, w * g, h * g, z)], M(mat), shape=shape, x=x, c=c, cap=cap)


def plate(b, secs, y0, y1, mat="Armor", g=1.04, shape="oct", x=0.0, c=0.35):
    """Panzerplatten-Stufe: aufgedoppelte Rumpfhaut zwischen y0 und y1."""
    w0, h0, z0 = interp(secs, y0)
    w1, h1, z1 = interp(secs, y1)
    b.loft([(y0, w0 * g, h0 * g, z0), (y1, w1 * g, h1 * g, z1)], M(mat), shape=shape, x=x, c=c)


def visor(b, secs, y, width=None, length=0.9, x=0.0, c=0.35, mat="Glass"):
    """Eingelassenes Cockpit-Fensterband auf der Oberseite, der Rumpfneigung folgend."""
    w, h, z = interp(secs, y)
    w2, h2, z2 = interp(secs, y - 0.4)
    a = math.degrees(math.atan(((z2 + h2) - (z + h)) / -0.4))
    width = width or w * (1 - c) * 1.6
    b.box(width, length, 0.08, M(mat), loc=(x, y, z + h + 0.01), rot=(a, 0, 0))


def side_hatch(b, x, y, z, ly, lz, mat="Steel", rib=True):
    """Ladetor an der Bordwand: dunkler Rahmen, erhabene Torflaeche, optional eine Querrippe."""
    s = 1 if x > 0 else -1
    b.box(0.06, ly + 0.14, lz + 0.14, M("HullDark"), loc=(x + s * 0.02, y, z))
    b.box(0.1, ly, lz, M(mat), loc=(x + s * 0.04, y, z))
    if rib:
        b.box(0.14, ly * 0.94, 0.06, M("HullDark"), loc=(x + s * 0.06, y, z))


def top_hatch(b, x, y, z, lx, ly, mat="Steel", down=False, rib=True):
    """Ladeklappe oben/unten: dunkler Rahmen, erhabene Flaeche, optional eine Laengsrippe."""
    s = -1 if down else 1
    b.box(lx + 0.14, ly + 0.14, 0.06, M("HullDark"), loc=(x, y, z + s * 0.02))
    b.box(lx, ly, 0.1, M(mat), loc=(x, y, z + s * 0.04))
    if rib:
        b.box(0.06, ly * 0.94, 0.14, M("HullDark"), loc=(x, y, z + s * 0.06))


def cargo_bay(b, secs, y0, n, x=0.0, sides=(1, -1), top=False, bottom=False, c=0.35, mat="Steel", rib=True,
              frames=True, shape="oct"):
    """n Frachtsegmente ab y0 nach achtern: Spant vor/nach jedem Segment (Querschnitt wie der Rumpf),
    Tor je Seite und Segment."""
    for i in range(n + 1 if frames else 0):
        band(b, secs, y0 - SEG * i, t=0.12, g=1.05, x=x, c=c, cap=False, shape=shape)
    for i in range(n):
        yc = y0 - SEG * (i + 0.5)
        w, h, z = interp(secs, yc)
        for s in sides:
            side_hatch(b, x + s * w, yc, z, SEG * 0.72, h * (1 - c) * 1.5, mat, rib=rib)
        if top:
            top_hatch(b, x, yc, z + h, w * (1 - c) * 1.4, SEG * 0.72, mat, rib=rib)
        if bottom:
            top_hatch(b, x, yc, z - h, w * (1 - c) * 1.4, SEG * 0.72, mat, down=True, rib=rib)


def lens(b, p, r=0.3, d=(0, 1, 0)):
    p, d = Vector(p), Vector(d).normalized()
    b.cyl(r * 1.5, r * 0.8, M("HullDark"), seg=8, loc=p, rot=qdir(d))
    b.sphere(r, M("Light"), seg=6, rings=4, loc=p + d * r * 0.4)


def navl(b, x, y, z, s=0.14):
    b.sphere(s, M("LightRed"), seg=5, rings=3, loc=(-x, y, z))
    b.sphere(s, M("Light"), seg=5, rings=3, loc=(x, y, z))


def stripe(b, secs, y0, y1, x=0.0, width=0.35, mat="Accent"):
    for i in range(3):
        ya = y0 + (y1 - y0) * i / 3
        yb = y0 + (y1 - y0) * (i + 1) / 3
        w, h, z = interp(secs, (ya + yb) / 2)
        wa, ha, za = interp(secs, ya)
        wb, hb, zb = interp(secs, yb)
        a = math.degrees(math.atan(((zb + hb) - (za + ha)) / (yb - ya))) if yb != ya else 0
        b.box(width, abs(yb - ya) + 0.05, 0.06, M(mat), loc=(x, (ya + yb) / 2, z + h + 0.02), rot=(a, 0, 0))


def gun(b, p, length, r=0.11):
    p = Vector(p)
    b.box(r * 3.4, length * 0.3, r * 3.2, M("Steel"), loc=p + V(0, length * 0.05, 0))
    b.strut(p, p + V(0, length, 0), r, M("HullDark"), seg=5)
    b.cyl(r * 1.7, length * 0.15, M("HullDark"), seg=5, loc=p + V(0, length * 0.93, 0), rot=(-90, 0, 0))


def fin(b, pts, t, loc, mat="Accent", side=0.0):
    """Senkrechte Finne: pts = [(y_vor, z_hoch), ...] relativ zu loc."""
    b.prism(pts, t, M(mat), loc=loc, rot=(90, side, 90))


def fin_pair(b, pts, t, x, y, z, cant=0.0, mat="Accent"):
    """Spiegelgleiches Finnenpaar: pts = [(y_vor, z_hoch), ...]; Wurzel bei (+-x, y, z), beide Finnen um
    denselben Winkel cant nach aussen geneigt (0 = senkrecht)."""
    for s in (1, -1):
        a = math.radians(cant * s)
        rot = Euler((0, a, 0)).to_matrix().to_4x4()
        base = Matrix.Translation(Vector((s * x, y, z)))
        mi = b._mi(M(mat) if isinstance(mat, str) else mat)
        vs_b = [b.bm.verts.new(base @ rot @ Vector((-t / 2, py, pz))) for py, pz in pts]
        vs_t = [b.bm.verts.new(base @ rot @ Vector((t / 2, py, pz))) for py, pz in pts]
        n = len(pts)
        faces = [b._face([vs_b[j], vs_b[(j + 1) % n], vs_t[(j + 1) % n], vs_t[j]], mi) for j in range(n)]
        faces += [b._face(list(reversed(vs_b)), mi), b._face(vs_t, mi)]
        bmesh.ops.recalc_face_normals(b.bm, faces=[f for f in faces if f])


def turret(b, p, s=0.5, twin=True, up=True, facing=90):
    b.turret(p, facing=facing, s=s, twin=twin, up=up, hull="HullDark", barrel="Hull", light="LightRed")


def vents(b, p, n=4, length=1.0, side=0, top=True, step=0.22):
    """Kuehlrippen/Lufteinlass: n Rippen auf einer Flaeche (top) oder Bordwand (side = +-1)."""
    p = Vector(p)
    for k in range(n):
        o = (k - (n - 1) / 2) * step
        if side:
            b.box(0.1, 0.08, length, M("HullDark"), loc=p + V(side * 0.03, o, 0))
        else:
            b.box(length, 0.08, 0.1, M("HullDark"), loc=p + V(0, o, 0.03 if top else -0.03))


def sensor(b, p, r=0.32, up=True):
    """Sensorbuckel mit kurzer Antenne."""
    p = Vector(p)
    sg = 1 if up else -1
    b.sphere(r, M("Steel"), seg=6, rings=4, loc=p, half=True, rot=None if up else (180, 0, 0), scale=(1, 1.3, 0.8))
    b.strut(p + V(0, 0, sg * r * 0.6), p + V(0, -0.2, sg * r * 2.4), 0.03, M("HullDark"), seg=4)


def engine(b, p, r, ring="Accent", housing=True):
    """Triebwerk mit Verkleidungsring."""
    p = Vector(p)
    b.nozzle(p, r, housing=housing)
    b.torus(r * 0.86, r * 0.12, M(ring), seg=10, minor=4, loc=p + V(0, r * 0.7, 0), rot=(90, 0, 0))


def thrusters(b, pts, s=0.6):
    for p in pts:
        b.rcs(p, s=s)


def _rand(seed):
    """Deterministischer Zufallsstrom (kein Zufall aus der Umgebung)."""
    r = int(seed * 7919) + 12345
    while True:
        r = (r * 1103515245 + 12345) % 2147483648
        yield r / 2147483648.0


def greebles(b, cx, cy, z, sx, sy, n=8, seed=1.0, up=True, mats=("HullDark", "ShipPanel")):
    """Technikfeld: n kleine Kaesten im Rechteck (cx, cy, sx, sy) auf Hoehe z."""
    rnd = _rand(seed)
    sg = 1 if up else -1
    for i in range(n):
        u, v, a, c, h = next(rnd), next(rnd), next(rnd), next(rnd), next(rnd)
        lx = 0.12 + a * min(0.45, sx * 0.4)
        ly = 0.12 + c * min(0.6, sy * 0.3)
        hh = 0.05 + h * 0.16
        x = cx + (u - 0.5) * (sx - lx)
        y = cy + (v - 0.5) * (sy - ly)
        b.box(lx, ly, hh, M(mats[i % len(mats)]), loc=(x, y, z + sg * hh / 2))


def dress(b, secs, seed=1.0, y0=None, y1=None, x=0.0, shape="oct", c=0.35, trench=True, sides=True,
          accent=True, bottom=True, n=8):
    """Used-universe-Ausstattung eines Rumpfs: dunkler Technikgraben auf dem Ruecken mit Greebles,
    Plattenfugen an den Flanken, kraeftige Accent-Felder vorn an beiden Seiten, Technikfeld unten."""
    y0 = secs[0][0] - (secs[0][0] - secs[-1][0]) * 0.28 if y0 is None else y0
    y1 = secs[-1][0] + (secs[0][0] - secs[-1][0]) * 0.12 if y1 is None else y1
    L = y0 - y1
    ym = (y0 + y1) / 2
    w, h, z = interp(secs, ym)
    flat = {"oct": 1 - c, "hex": 0.55, "wedge": 0.5}.get(shape, 0.35)
    if trench:
        tw = max(0.25, w * flat * 0.55)
        b.box(tw, L * 0.8, 0.05, M("HullDark"), loc=(x, ym, z + h + 0.005))
        greebles(b, x, ym, z + h + 0.03, tw * 0.9, L * 0.75, n=n, seed=seed)
    if shape == "diamond":
        # Rautenrumpf hat keine senkrechte Flanke: Accent als Doppelstreifen auf den Oberflaechen
        if accent:
            ya = y0 - L * 0.12
            wa, ha, za = interp(secs, ya)
            for s in (1, -1):
                ang = math.degrees(math.atan2(ha, wa))
                b.box(wa * 0.7, L * 0.22, 0.05, M("Accent"), loc=(x + s * wa * 0.5, ya, za + ha * 0.5 + 0.02),
                      rot=(0, s * ang, 0))
        sides = accent = False
    if sides:
        for s in (1, -1):
            for k in range(3):
                yk = y0 - L * (k + 1) / 4
                wk, hk, zk = interp(secs, yk)
                b.box(0.04, 0.06, hk * 0.9, M("HullDark"), loc=(x + s * wk * 1.005, yk, zk))
    if accent:
        ya = y0 - L * 0.12
        wa, ha, za = interp(secs, ya)
        for s in (1, -1):
            b.box(0.05, L * 0.22, ha * 0.55, M("Accent"), loc=(x + s * wa * 1.01, ya, za))
            b.box(0.05, L * 0.06, ha * 0.55, M("Accent"), loc=(x + s * wa * 1.01, ya - L * 0.16, za))
    if bottom:
        greebles(b, x, ym, z - h - 0.01, w * flat * 0.8, L * 0.5, n=max(4, n // 2), seed=seed + 3, up=False)


# ---------------------------------------------------------------- Abbauwerkzeuge (eigene Nodes)
def drill(b, name, base, length, r, flutes=2, seg=8, turns=1.5, steps=7):
    """Bohrkegel/Bohrlanze: dreht um die Laengsachse (+Y). Spiralfluegel und ein halber Warnring
    machen die Drehung sichtbar."""
    rb = rotor(b, name, base, (0, 1, 0), spin="laengs (Bugrichtung)")
    base = Vector(base)
    prof = [(r * 0.85, -0.25 * length), (r, 0.0), (r, length * 0.15), (r * 0.72, length * 0.45),
            (r * 0.38, length * 0.75), (0, length)]
    rb.lathe(prof, M("HullDark"), seg=seg, loc=base, rot=(-90, 0, 0))
    rb.lathe([(r * 1.06, -0.2 * length), (r * 1.06, 0.06 * length)], M("Hazard"), seg=seg, loc=base,
             rot=(-90, 0, 0), arc=180)
    rb.lathe([(r * 1.06, -0.2 * length), (r * 1.06, 0.06 * length)], M("Steel"), seg=seg, loc=base,
             rot=(-90, 0, 0), arc=180, start=180)

    def rad(t):
        pts = [(0.15, 1.0), (0.45, 0.72), (0.75, 0.38), (1.0, 0.0)]
        prev = (0.0, 1.0)
        for tt, rr in pts:
            if t <= tt:
                u = (t - prev[0]) / (tt - prev[0])
                return r * (prev[1] + (rr - prev[1]) * u)
            prev = (tt, rr)
        return 0.0
    n = steps
    for f in range(flutes):
        for i in range(n):
            t = 0.08 + 0.8 * i / (n - 1)
            a = math.radians(f * 360 / flutes + t * 360 * turns)
            rr = rad(t) + r * 0.08
            p = base + V(rr * math.cos(a), length * t, rr * math.sin(a))
            rb.box(r * 0.5, length * 0.13, r * 0.14, M("Hazard" if f == 0 else "Steel"), loc=p,
                   rot=(0, 90 - math.degrees(a), 0))
    return rb


def wheel(b, name, center, R, teeth=10):
    """Schneidrad: dreht um die Laengsachse (+Y), Zaehne nach vorn, Warnmarkierung an zwei Speichen."""
    rb = rotor(b, name, center, (0, 1, 0), spin="laengs (Bugrichtung)")
    c = Vector(center)
    rb.ring(R, 0.55, 0.7, M("Steel"), seg=12, loc=c, rot=(90, 0, 0))
    rb.cyl(R * 0.3, 0.9, M("HullDark"), seg=8, loc=c, rot=(-90, 0, 0))
    for k in range(4):
        a = math.radians(90 * k + 20)
        d = V(math.cos(a), 0, math.sin(a))
        rb.beam(c + d * R * 0.28, c + d * (R - 0.5), 0.35, M("Hazard" if k % 2 == 0 else "HullDark"))
    for k in range(teeth):
        a = math.radians(360 * k / teeth)
        d = V(math.cos(a), 0, math.sin(a))
        p = c + d * (R - 0.15) + V(0, 0.25, 0)
        rb.lathe([(0.26, 0), (0.1, 0.55), (0, 0.85)], M("HullDark"), seg=4, loc=p,
                 rot=qdir(V(0, 1, 0) + d * 0.35))
        if k % 2 == 0:
            rb.box(0.5, 0.45, 0.35, M("Steel"), loc=c + d * (R + 0.15), rot=(0, 90 - math.degrees(a), 0))
    return rb


def drum(b, name, center, half, r, rows=6, axle=0.0):
    """Schneidwalze quer zur Flugrichtung: dreht um die Querachse (X), Zaehne in Schraubenlinien,
    Warnstreifen laengs auf der Walze."""
    rb = rotor(b, name, center, (1, 0, 0), spin="quer (Steuerbord-Achse)")
    c = Vector(center)
    rb.cyl(r, half * 2, M("Steel"), seg=12, loc=c, rot=(0, 90, 0))
    for sx in (-1, 1):
        rb.cyl(r * 1.08, 0.3, M("Hazard"), seg=12, loc=c + V(sx * (half - 0.15), 0, 0), rot=(0, 90, 0))
    if axle > 0:
        rb.cyl(axle, (half + 1.4) * 2, M("Steel"), seg=8, loc=c, rot=(0, 90, 0))   # Achse (Stange) bis in die Seitenwangen
    for i in range(rows * 3):
        t = i / (rows * 3 - 1)
        x = -half * 0.85 + 1.7 * half * t
        for f in range(2):
            a = math.radians(f * 180 + t * 540)
            d = V(0, math.cos(a), math.sin(a))
            rb.lathe([(0.34, 0), (0.18, 0.4), (0, 0.78)], M("HullDark"), seg=6, cap_bottom=True, loc=c + V(x, 0, 0) + d * r * 0.9, rot=qdir(d))   # Zaehne: geschlossener Fuss, kraeftiger, ragen nicht in den Bug
    rb.box(half * 1.6, 0.18, 0.12, M("Hazard"), loc=c + V(0, 0, r * 1.02))
    return rb


def mill(b, name, center, r, length, teeth=6):
    """Fraeskopf zwischen Spaltbacken: dreht um die Laengsachse (+Y), radiale Schneidzaehne."""
    rb = rotor(b, name, center, (0, 1, 0), spin="laengs (Bugrichtung)")
    c = Vector(center)
    rb.cyl(r, length, M("HullDark"), seg=8, loc=c, rot=(-90, 0, 0), r2=r * 0.7)
    for row in range(2):
        for k in range(teeth):
            a = math.radians(360 * k / teeth + row * 30)
            d = V(math.cos(a), 0, math.sin(a))
            p = c + V(0, (row - 0.3) * length * 0.45, 0) + d * r * 0.9
            rb.box(r * 0.5, length * 0.25, r * 0.2, M("Steel" if k % 3 else "Hazard"), loc=p,
                   rot=(0, 90 - math.degrees(a), 0))
    rb.lathe([(r * 0.7, 0), (0, r * 0.9)], M("Steel"), seg=8, loc=c + V(0, length / 2, 0), rot=(-90, 0, 0))
    return rb


def arm(b, name, pivot, parts, tip=None):
    """Gelenk eines Manipulators als eigener Node: Drehachse quer (+X, Nick), Ursprung im Gelenk. parts: ("beam", a, b, r, mat) | ("cyl", c, r, length, mat)
    | ("sphere", c, r, mat) | ("claw", p, d, s, mat). tip = Spitze des letzten Glieds (Ruhelage), fuer ships.json ("arms")."""
    rb = rotor(b, name, pivot, (1, 0, 0), kind="arm", spin="Gelenk quer (Nick)")
    rb.tip = Vector(tip) if tip is not None else None
    for p in parts:
        if p[0] == "beam":
            rb.beam(p[1], p[2], p[3], M(p[4]))
        elif p[0] == "cyl":
            rb.cyl(p[2], p[3], M(p[4]), seg=8, loc=p[1], rot=(0, 90, 0))
        elif p[0] == "sphere":
            rb.sphere(p[2], M(p[3]), seg=6, rings=4, loc=p[1])
        elif p[0] == "claw":
            rb.claw(p[1], p[2], s=p[3], mat=p[4])
    return rb


def jaw(b, name, hinge, secs, x):
    """Bewegliche Spaltbacke: Gelenk bei hinge, Drehachse senkrecht (Godot +Y)."""
    rb = rotor(b, name, hinge, (0, 0, 1), kind="jaw", spin="Gelenk senkrecht")
    rb.loft(secs, M("Steel"), x=x)
    rb.cyl(0.35, 1.2, M("HullDark"), seg=8, loc=hinge)
    return rb


# =============================================================== S: Einheitsschiffe
@ship("unit_trader_100", "S", "Standardfrachter gross (Kastenfrachter mit stark abgefaster Frachtsektion): runde Cockpitkapsel vorn, dicke, stark abgefaste Frachtsektion mit senkrechten Torwaenden mit 5 Segmenten (Tore beidseits, Dachklappen), schmaler Antriebsteil mit zwei beringten Duesen, Laserturm, Sensor, Duesen", cargo=100)
def unit_trader_100(b):
    n = segs("unit_trader_100")
    C = [(5.0, 0.0, 0.0), (4.6, 0.55, 0.45), (3.8, 0.9, 0.7), (2.8, 0.95, 0.75), (2.4, 0.7, 0.6)]
    b.loft(C, M("Hull"), shape="round", n=10)
    visor(b, C, 3.9, width=1.0, length=0.8)
    y0 = 2.5
    H = [(y0 + 0.4, 1.4, 1.0), (y0, 2.0, 1.4), (y0 - n * SEG, 2.0, 1.4), (y0 - n * SEG - 0.4, 1.4, 1.0)]
    b.loft(H, M("Hull"), c=0.45)
    cargo_bay(b, H, y0, n, top=True, c=0.45, rib=False)
    E = [(y0 - n * SEG - 0.2, 1.1, 0.8), (-4.6, 1.2, 0.85), (-5.0, 1.0, 0.7)]
    b.loft(E, M("Steel"))
    dress(b, E, seed=1.0, accent=False, sides=False, bottom=False, n=3)
    dress(b, C, seed=1.5, trench=False, sides=False, bottom=False, shape="round")
    vents(b, (0, -3.4, 0.85), n=4, length=1.2)
    for x in (-0.6, 0.6):
        engine(b, (x, -5.3, 0.0), 0.5)
    hp_turret(b, 4, (0, 2.0, 1.4), s=0.34)
    sensor(b, (0, 3.3, 0.72), r=0.22)
    thrusters(b, [(1.6, y0 - 0.2, 1.0), (-1.6, y0 - 0.2, 1.0)], s=0.4)
    b.box(0.35, n * SEG, 0.05, M("Accent"), loc=(0, y0 - n * SEG / 2, 1.42))
    navl(b, 2.05, y0 - 0.3, 0.0)


@ship("unit_trader_60", "S", "Standardfrachter klein (schlanke Zigarre): Bugkapsel mit Fensterring, kurze, nur leicht verdickte Frachtsektion mit 3 Segmenten, ein beringtes Triebwerk, zwei Heckflossen, Laserturm", cargo=60)
def unit_trader_60(b):
    n = segs("unit_trader_60")
    y0 = 1.6
    S = [(5.0, 0.0, 0.0), (4.4, 0.5, 0.5), (3.2, 0.85, 0.85), (y0 + 0.4, 0.9, 0.9), (y0, 1.1, 1.1),
         (y0 - n * SEG, 1.1, 1.1), (y0 - n * SEG - 0.4, 0.85, 0.85), (-4.4, 0.8, 0.8), (-5.0, 0.6, 0.6)]
    b.loft(S, M("Hull"), shape="round", n=10)
    dress(b, S, seed=2.0, shape="round")
    b.loft([(3.9, 0.66, 0.66), (3.5, 0.78, 0.78)], M("Glass"), shape="round", n=10)
    cargo_bay(b, S, y0, n, c=0.0, shape="round")
    plate(b, S, -1.6, -3.6, mat="Steel", shape="round")
    fin_pair(b, [(0.2, 0), (-1.2, 0), (-1.6, 1.0), (-0.8, 1.0)], 0.1, 0.55, -3.8, 0.55, cant=35)
    engine(b, (0, -5.3, 0.0), 0.62)
    hp_turret(b, 4, (0, 2.9, 0.85), s=0.3)
    sensor(b, (0, -2.4, 0.8), r=0.2)
    navl(b, 1.15, y0 - 1.2, 0.0)


@ship("unit_miner_100", "S", "Standardschuerfer gross (Linsenrumpf): flache, breite Linse mit Doppelbohrer am Bug (zwei drehende Bohrkegel auf Panzerarmen), darunter ein grosser Erzraum mit 5 Segmenten und Bodenklappen, zwei beringte Duesen, Kuehlrippen", cargo=100)
def unit_miner_100(b):
    n = segs("unit_miner_100")
    S = [(4.4, 0.9, 0.35), (3.6, 1.8, 0.55), (1.4, 2.4, 0.7), (-3.6, 2.4, 0.7), (-4.8, 1.6, 0.5)]
    b.loft(S, M("Hull"), shape="round", n=10)
    dress(b, S, seed=3.0, shape="round", trench=False, sides=False, bottom=False)
    for s in (1, -1):
        Pr = [(4.9, 0.55, 0.45, -0.05), (3.4, 0.7, 0.55), (2.6, 0.55, 0.45)]
        b.loft(Pr, M("Armor"), x=s * 1.1)
        drill(b, "Rotor_Drill_" + ("R" if s > 0 else "L"), (s * 1.1, 5.1, -0.05), 2.6, 0.62, seg=6, steps=3)
    harpoons(b, (1.85, 3.2, 0.25), (0.4, 1, 0.08), s=1.15)
    y0 = 2.2
    K = [(y0 + 0.5, 0.0, 0.0, 0.5), (y0, 1.3, 0.55, 0.7), (y0 - n * SEG, 1.3, 0.55, 0.7),
         (y0 - n * SEG - 0.6, 0.8, 0.35, 0.6)]
    b.loft(K, M("Armor"))
    cargo_bay(b, K, y0, n, top=True, rib=False, frames=False)
    visor(b, S, 3.3, width=1.4, length=0.7)
    for x in (-0.8, 0.8):
        engine(b, (x, -5.0, 0.0), 0.5)


@ship("unit_miner_60", "S", "Standardschuerfer klein (Rautenrumpf): Rautenrumpf mit kleinem drehendem Bohrkopf am Bug, kleiner Erzraum unten mit 3 Segmenten, ein beringtes Triebwerk, Rueckenfinne", cargo=60)
def unit_miner_60(b):
    n = segs("unit_miner_60")
    S = [(4.0, 0.45, 0.35), (3.2, 0.9, 0.6), (0.6, 1.4, 0.85), (-4.2, 1.3, 0.8), (-5.0, 0.9, 0.55)]
    b.loft(S, M("Hull"), shape="diamond")
    dress(b, S, seed=4.0, shape="diamond")
    band(b, S, 3.7, mat="Armor", g=1.15, t=0.5, shape="diamond")
    drill(b, "Rotor_Drill", (0, 4.2, 0.0), 2.6, 0.8, flutes=2)
    harpoons(b, (1.0, 2.5, 0.2), (0.45, 1, 0.06), s=1.1)
    y0 = 0.8
    K = [(y0 + 0.5, 0.0, 0.0, 0.55), (y0, 0.85, 0.45, 0.75), (y0 - n * SEG, 0.85, 0.45, 0.75),
         (y0 - n * SEG - 0.5, 0.5, 0.3, 0.65)]
    b.loft(K, M("Steel"))
    cargo_bay(b, K, y0, n, top=True)
    visor(b, S, 2.8, width=0.6, length=1.0)
    fin(b, [(0.4, 0), (-1.4, 0), (-1.9, 1.0), (-1.0, 1.0)], 0.1, (0, -3.0, 0.7))
    engine(b, (0, -5.3, 0.0), 0.6)
    navl(b, 1.4, -2.6, 0.0)


# =============================================================== S: Skiffs, Kurier, Schuerfer, Kampf
@ship("pip", "S", "Kleiner Allzweck-Skiff (Ei): eiförmige Kapsel mit Fensterring, backbord drei Kanister-Wölbungen (60), steuerbord eine Frachtblase mit 2 Segmenten (30), Linse unter dem Bug, Heckfinne", cargo=90)
def pip(b):
    S = [(4.2, 0.0, 0.0), (3.6, 1.0, 0.85), (1.6, 1.6, 1.3), (-1.4, 1.55, 1.25), (-3.4, 1.0, 0.8), (-3.9, 0.7, 0.55)]
    b.loft(S, M("Hull"), shape="round", n=10)
    dress(b, S, seed=5.0, shape="round")
    b.loft([(2.95, 1.35, 1.12), (2.45, 1.48, 1.22)], M("Glass"), shape="round", n=10)
    for k in range(3):
        b.sphere(0.62, M("Steel"), seg=8, rings=5, loc=(-1.35, 1.0 - k * SEG * 1.1, -0.1))
    y0 = 0.9
    P = [(y0 + 0.5, 0.0, 0.0), (y0 + 0.2, 0.6, 0.6), (y0 - 2 * SEG, 0.65, 0.65), (y0 - 2 * SEG - 0.5, 0.0, 0.0)]
    b.loft(P, M("Armor"), shape="round", n=8, x=1.4)
    cargo_bay(b, P, y0, 2, x=1.4, sides=(1,), c=0.0, shape="round")
    lens(b, (0, 3.6, -0.8), r=0.22)
    plate(b, S, -1.8, -3.0, mat="Steel", shape="round")
    fin(b, [(0.6, 0), (-1.2, 0), (-1.6, 0.9), (-0.8, 0.9)], 0.12, (0, -2.4, 1.0))
    engine(b, (0, -4.2, 0.0), 0.55)
    thrusters(b, [(1.5, -2.6, 0.3), (-1.5, -2.6, 0.3)], s=0.35)
    navl(b, 2.15, 0.2, 0.3)
    hp_turret(b, 6, (0, -0.6, 1.2), s=0.3)

@ship("nomad", "S", "Fracht-Skiff (Katamaran): schmaler Mittelrumpf mit zwei gleichen angeformten Frachtgondeln (je 3 Segmente), je ein Triebwerk mit Gehaeuse bündig am Gondelheck, Fensterband", cargo=100)
def nomad(b):
    S = [(5.0, 0.0, 0.0), (3.8, 0.55, 0.35), (2.0, 0.8, 0.55), (-4.2, 0.8, 0.55), (-4.8, 0.6, 0.4)]
    b.loft(S, M("Hull"))
    dress(b, S, seed=6.0)
    # beide Gondeln gleich lang (Antrieb symmetrisch); die Kapazitaet (70 bzw. 30) zeigt sich nur an
    # Dicke und Torzahl innerhalb gleicher Laenge
    L4 = 4 * SEG
    for s, n, w in ((1, 3, 0.65), (-1, 3, 0.65)):   # beide Gondeln gleich (Nutzerwunsch: symmetrisch)
        y0 = 1.8
        P = [(y0 + 0.6, 0.0, 0.0, -0.05), (y0, w, w * 0.8, -0.05), (y0 - L4, w, w * 0.8, -0.05),
             (y0 - L4 - 0.6, 0.45, 0.36, -0.05)]
        b.loft(P, M("Steel"), x=s * 1.45)
        ys = y0 - (L4 - n * SEG) / 2
        cargo_bay(b, P, ys, n, x=s * 1.45, sides=(s,))
        b.beam(V(s * 0.75, y0 - 0.6, 0.0), V(s * 0.8, y0 - 0.6, 0.0), 0.4, M("HullDark"))
        engine(b, (s * 1.45, y0 - L4 - 0.6, -0.05), 0.42)   # mit Gehaeuse bündig am Gondelheck (schwebte vorher hinter der Gondel)
    visor(b, S, 3.0, width=0.7, length=1.0)
    stripe(b, S, 1.8, -3.8, width=0.28)
    fin(b, [(0.2, 0), (-1.0, 0), (-1.3, 0.7), (-0.6, 0.7)], 0.1, (0, -3.4, 0.5))
    # kein Mitteltriebwerk mehr: der Katamaran fliegt mit den beiden Gondeltriebwerken (das kleine Mitteltriebwerk wirkte zufaellig)
    navl(b, 2.3, -0.6, 0.0)
    hp_turret(b, 6, (0, -1.4, 0.55), s=0.3)

@ship("prospector", "S", "Schneller Schuerf-Skiff (Lanzenpfeil): Pfeilrumpf, der in eine Bohrlanze mit drehendem Kernbohrer ausläuft, flacher Frachtruecken mit 3 Segmenten und Klappen, gepfeilte Flossen, Einlaesse, ein beringtes Triebwerk", cargo=60)
def prospector(b):
    n = segs("prospector")
    S = [(5.4, 0.16, 0.16, -0.25), (3.4, 0.28, 0.28, -0.2), (2.4, 0.7, 0.45), (0.6, 1.15, 0.6), (-3.8, 1.25, 0.6),
         (-4.6, 0.95, 0.45)]
    b.loft(S, M("Hull"))
    dress(b, S, seed=7.0, y0=0.9)   # Technikgraben/Greebles enden hinter dem Cockpitfenster (lagen auf ihm)
    drill(b, "Rotor_CoreDrill", (0, 5.3, -0.25), 2.2, 0.38, flutes=2, turns=2.0)
    harpoons(b, (0.7, 2.1, 0.25), (0.35, 1, 0.05), s=1.0)
    band(b, S, 3.1, g=1.2, mat="Steel")
    y0 = 0.4
    H = [(y0 + 0.4, 0.0, 0.0, 0.55), (y0, 0.7, 0.35, 0.6), (y0 - n * SEG, 0.75, 0.38, 0.6), (y0 - n * SEG - 0.5, 0.4, 0.2, 0.55)]
    b.loft(H, M("Steel"))
    cargo_bay(b, H, y0, n, sides=(), top=True)
    visor(b, S, 1.6, width=0.8, length=1.0)
    for s in (1, -1):
        b.prism([(0, 0), (2.0, -1.8), (2.0, -2.5), (0, -1.6)], 0.1, M("Accent"), loc=(s * 1.1, -1.8, -0.1),
                scale=(s, 1, 1))
        vents(b, (s * 1.22, 0.4, 0.0), n=3, length=0.4, side=s)
    engine(b, (0, -4.9, 0.0), 0.55)
    navl(b, 3.05, -4.2, -0.1)
    hp_turret(b, 6, (0, 2.75, 0.34), s=0.3, empty=True)   # vor dem Cockpitfenster auf der Nase (stand auf dem Fenster)

@ship("swift", "S", "Kurier (Pfeil mit Gondeln): Rautenpfeil zwischen zwei uebergrossen, beringten Triebwerksgondeln mit Einlaessen, kleine Bauchfracht mit 2 Segmenten, Bugrohr", cargo=30)
def swift(b):
    S = [(5.0, 0.0, 0.0), (3.0, 0.45, 0.3), (0.0, 0.85, 0.5), (-4.0, 0.95, 0.55), (-4.6, 0.7, 0.4)]
    b.loft(S, M("Steel"), shape="diamond")
    dress(b, S, seed=8.0, shape="diamond")
    for s in (1, -1):
        G = [(0.6, 0.0, 0.0), (0.0, 0.7, 0.7), (-0.6, 0.9, 0.9), (-4.0, 0.9, 0.9), (-4.4, 0.78, 0.78)]
        b.loft(G, M("Hull"), shape="round", n=10, x=s * 1.5)
        b.ring(0.97, 0.15, 0.4, M("Accent"), seg=10, loc=(s * 1.5, -1.4, 0.0), rot=(90, 0, 0))
        b.ring(0.97, 0.15, 0.3, M("HullDark"), seg=10, loc=(s * 1.5, -2.8, 0.0), rot=(90, 0, 0))
        b.lathe([(0.55, 0), (0.0, 0.01)], M("HullDark"), seg=8, loc=(s * 1.5, 0.15, 0.0), rot=(-90, 0, 0))
        b.nozzle((s * 1.5, -4.8, 0.0), 0.8, housing=False)
    y0 = 0.4
    P = [(y0 + 0.4, 0.0, 0.0, -0.55), (y0, 0.45, 0.3, -0.6), (y0 - 2 * SEG, 0.45, 0.3, -0.6), (y0 - 2 * SEG - 0.4, 0.0, 0.0, -0.55)]
    b.loft(P, M("Armor"))
    cargo_bay(b, P, y0, 2, sides=(), bottom=True)
    visor(b, S, 2.4, width=0.5, length=1.4)
    hp_turret(b, 4, (0, 0.6, 0.5), s=0.26, lift=0.17)
    fin(b, [(0.0, 0), (-1.4, 0), (-1.8, 0.9), (-1.0, 0.9)], 0.08, (0, -2.6, 0.5))
    engine(b, (0, -4.9, 0.0), 0.35, housing=False)
    navl(b, 2.45, -2.0, 0.0)


@ship("pelikan", "M", "Linienschiff (Pelikan): langer, schlanker Passagierrumpf mit Schnabelbug, erhoehter Bruecke mit warmem Fensterband und Laserturm auf hohem Sockel, deutlicher Andockschleuse (Accent-Kragen, Haltearme, vier Leuchtpunkte), drei gegliederte Kabinensektionen mit je zwei Reihen warm leuchtender Panoramafenster (Seite und Schulter), Accent-Zierstreifen, Salonkuppel auf dem Ruecken, Heckfinne, zwei beringte Duesen", name="Pelikan", cargo=0, role="Handel")
def pelikan(b):
    S = [(9.7, 0.55, 0.45), (9.3, 0.75, 0.62), (8.4, 1.1, 0.9), (7.0, 1.5, 1.1), (-6.8, 1.5, 1.1),
         (-8.4, 1.3, 0.95), (-9.4, 1.1, 0.85), (-9.8, 0.95, 0.75)]
    b.loft(S, M("Hull"), c=0.28)
    # drei Kabinensektionen: Spant am Anfang jeder Sektion; je Seite zwei Reihen grosser warmer Panoramafenster
    # (dunkler Rahmen + vier Fensterzellen je Reihe) und eine Reihe auf der Schulterfase (von oben sichtbar)
    sec_len = 4.5
    for k, y0 in enumerate((6.4, 1.9, -2.6)):
        band(b, S, y0, mat="HullDark", g=1.05, t=0.26, c=0.28)
        yc = y0 - sec_len / 2 - 0.1
        for sd in (1, -1):
            w, h, z = interp(S, yc)
            b.box(0.05, 3.9, 0.9, M("HullDark"), loc=(sd * (w + 0.015), yc, 0.12))
            for zz in (0.36, -0.1):
                for i in range(3):
                    b.box(0.06, 1.1, 0.3, M("WindowWarm"), loc=(sd * (w + 0.035), yc + 1.3 - i * 1.3, zz))
            # Schulterfase (c = 0.28): Mitte (0.86 w, 0.86 h), Neigung ~54 Grad
            for i in range(2):
                b.box(0.05, 1.7, 0.3, M("WindowWarm"), loc=(sd * (w * 0.86 + 0.045), yc + 0.95 - i * 1.9, h * 0.86 + 0.05),
                      rot=(0, -sd * 54, 0))
    band(b, S, -7.1, mat="HullDark", g=1.05, t=0.26, c=0.28)
    # Zierstreifen (Fraktionsfarbe): Rueckenstreifen und ein Band unter den Fenstern
    stripe(b, S, 5.0, -6.6, width=0.5)
    for sd in (1, -1):
        b.box(0.06, 12.6, 0.16, M("Accent"), loc=(sd * 1.52, 0.1, -0.62))
    # Bug: Bruecke (erhoehter Aufbau mit warmem Fensterband vorn und an den Seiten), Andockschleuse
    BR = [(8.0, 0.55, 0.28, 1.18), (7.5, 0.95, 0.5, 1.4), (6.0, 0.95, 0.5, 1.4), (5.4, 0.7, 0.34, 1.22)]
    b.loft(BR, M("Hull"), c=0.3)
    b.box(1.5, 0.06, 0.28, M("WindowWarm"), loc=(0, 7.72, 1.5), rot=(-18, 0, 0))
    for sd in (1, -1):
        for i in range(2):
            b.box(0.05, 0.8, 0.26, M("WindowWarm"), loc=(sd * 0.97, 7.0 - i * 1.0, 1.5))
    # Bugrampe und Schnabel: dunkle Kielkante, Accent-Kragen, Tunnel, Haltearme, vier Leuchtpunkte
    b.ring(0.76, 0.3, 0.6, M("Accent"), seg=12, loc=(0, 9.7, 0.0), rot=(90, 0, 0))
    b.cyl(0.46, 0.7, M("HullDark"), seg=8, loc=(0, 10.05, 0.0), rot=(90, 0, 0))
    for sd in (1, -1):
        b.box(0.14, 0.9, 0.5, M("HullDark"), loc=(sd * 0.72, 9.2, 0.0))
        b.box(0.5, 0.4, 0.1, M("Hazard"), loc=(sd * 0.7, 9.65, 0.5), rot=(0, 0, sd * 18))
    for dx, dz in ((0.6, 0.0), (-0.6, 0.0), (0.0, 0.56), (0.0, -0.56)):
        b.sphere(0.1, M("Light"), seg=5, rings=3, loc=(dx, 9.45, dz))
    # Salon: Trommel auf dem Ruecken hinten mit warmem Fensterring und flacher Kuppel
    w, h, z = interp(S, -5.4)
    b.cyl(0.95, 0.42, M("HullDark"), seg=10, loc=(0, -5.4, z + h + 0.12))
    b.window_band(0.97, z + h + 0.12, 0.2, mat="WindowWarm", seg=16, n=8, gap=0.4, loc=(0, -5.4, 0.0))
    b.canopy((0, -5.4, z + h + 0.33), 0.78, 0.78, 0.3)
    # Laserturm vorn auf hohem Sockel (Turmnode = Schwenkachse), Sensor, Heckfinne, Duesen
    b.cyl(0.62, 0.72, M("Hull"), seg=8, loc=(0, 8.75, 0.9 + 0.2))
    b.ring(0.6, 0.2, 0.06, M("Accent"), seg=10, loc=(0, 8.75, 1.6))
    hp_turret(b, 2, (0, 8.75, 1.62), s=0.4, lift=0.04)
    sensor(b, (0.75, -3.6, 1.1), r=0.26)
    fin(b, [(0.0, 0), (-1.7, 0), (-2.2, 1.1), (-1.0, 1.1)], 0.1, (0, -7.6, 1.05))
    for sd in (1, -1):
        engine(b, (sd * 0.5, -9.9, 0.0), 0.5)
    vents(b, (0, -8.4, 1.0), n=3, length=1.0)
    thrusters(b, [(1.7, 8.0, 0.0), (-1.7, 8.0, 0.0), (1.4, -8.4, 0.0), (-1.4, -8.4, 0.0)], s=0.42)
    navl(b, 1.6, 6.2, 0.2)


@ship("shuttle", "S", "Pendler (Taxi, Mauersegler-Rumpf): wie der Kurier, ein Rautenpfeil zwischen zwei beringten Triebwerksgondeln, Kabine S im Bauch", name="Pendler", cargo=30)
def shuttle(b):
    swift(b)


@ship("pickaxe", "S", "Leichter Schuerfer (Hammerkopf): Sechskantrumpf mit angeformtem Spitzhacken-Querkopf (drehender Fraesdorn in der Mitte, feste Spitzen aussen), Bauch-Erzraum mit 3 Segmenten, Kuehlrippen, ein beringtes Triebwerk", cargo=60)
def pickaxe(b):
    n = segs("pickaxe")
    S = [(2.8, 0.5, 0.45), (2.2, 1.1, 0.75), (-4.0, 1.2, 0.8), (-4.8, 0.9, 0.6)]
    b.loft(S, M("Hull"), shape="hex")
    dress(b, S, seed=9.0, shape="hex")
    T = [(3.6, 0.0, 0.0), (3.2, 2.6, 0.45), (2.4, 2.9, 0.5), (2.0, 1.0, 0.4)]
    b.loft(T, M("Armor"), shape="diamond")
    drill(b, "Rotor_Spike", (0, 3.6, 0.0), 2.8, 0.62, flutes=3, turns=1.0)
    harpoons(b, (1.1, 2.3, 0.42), (0.3, 1, 0.12), s=1.05)
    for s in (1, -1):
        b.lathe([(0.3, 0), (0, 1.2)], M("HullDark"), seg=5, loc=(s * 2.9, 2.6, 0), rot=qdir((s, 0.5, 0)))
        b.box(0.6, 0.6, 0.1, M("Hazard"), loc=(s * 1.9, 2.8, 0.42))
    y0 = 1.2
    K = [(y0 + 0.4, 0.6, 0.3, -0.7), (y0, 0.95, 0.5, -0.75), (y0 - n * SEG, 0.95, 0.5, -0.75), (y0 - n * SEG - 0.5, 0.55, 0.3, -0.7)]
    b.loft(K, M("Steel"))
    cargo_bay(b, K, y0, n, sides=(), bottom=True)
    visor(b, S, 1.8, width=0.9, length=0.7)
    vents(b, (0, -2.6, 0.82), n=4, length=0.9)
    engine(b, (0, -5.1, 0.0), 0.6)
    navl(b, 1.25, -2.0, 0.3)


@ship("skimmer", "S", "Gas-Schuerfer (gas_scoop_s/canister_bay_s/ion_engine_s): Sechskantrumpf wie der Pickaxe, am Bug ein offener Sammeltrichter mit blau leuchtendem Feld statt Bohrer, drei Kanister-Druckkugeln laengs auf dem Bauch, unverkleidetes Ionentriebwerk, Kuehlrippen; kein Kontaktabbau, kein Geschuetzslot (Klasse miner_light ohne Waffen-Slot)", cargo=60, role="Bergbau/Bau")
def skimmer(b):
    n = segs("skimmer")
    S = [(2.6, 0.45, 0.4), (2.0, 0.85, 0.65), (-3.2, 0.9, 0.65), (-4.0, 0.6, 0.42)]
    b.loft(S, M("Hull"), shape="hex")
    dress(b, S, seed=41.0, shape="hex", trench=False, bottom=False)
    # Sammeltrichter am Bug statt Bohrer: Warnkragen, dunkler Schlund, blaues Sammelfeld
    r = 0.85
    c0 = V(0, 4.0, 0.0)
    q = qdir(V(0, 1, 0))
    b.lathe([(r * 0.42, 0), (r * 0.65, 0.4), (r * 0.95, 0.95), (r, 1.25), (r * 0.9, 1.3),
             (r * 0.62, 0.95), (r * 0.35, 0.4)], M("Steel"), seg=10, loc=c0 - V(0, 1.3, 0), rot=q, closed=True)
    b.lathe([(r * 0.8, 0.95), (0, 0.95)], M("HullDark"), seg=10, loc=c0 - V(0, 1.3, 0), rot=q)
    b.lathe([(r * 0.52, 0.65), (0, 0.65)], M("Light"), seg=10, loc=c0 - V(0, 1.3, 0), rot=q)
    b.lathe([(r * 1.03, 1.08), (r * 1.03, 1.26)], M("Hazard"), seg=10, loc=c0 - V(0, 1.3, 0), rot=q)
    b.cyl(r * 0.45, 0.9, M("Hull"), seg=10, loc=c0 - V(0, 1.75, 0), rot=q)
    # Kanister-Druckkugeln laengs mittig auf dem Ruecken (canister_bay_s), von oben sichtbar
    y0 = 1.0
    for i in range(n):
        b.sphere(0.44, M("Steel"), seg=8, rings=5, loc=(0, y0 - i * 0.95, 0.52))
    b.strut(V(0, y0 + 0.4, 0.52), V(0, y0 - (n - 1) * 0.95 - 0.4, 0.52), 0.12, M("HullDark"), seg=6)
    visor(b, S, 1.6, width=0.7, length=0.8)
    vents(b, (0, -2.6, 0.72), n=3, length=0.7)
    engine(b, (0, -4.6, 0.0), 0.55, housing=False)
    b.box(0.22, 2.4, 0.04, M("Accent"), loc=(0, -0.2, 0.68))
    navl(b, 1.1, -1.6, 0.3)
    thrusters(b, [(1.3, -0.4, 0.0), (-1.3, -0.4, 0.0)], s=0.32)


@ship("corsair", "S", "Kaperschiff (Klingenraute): zackiger Rautenrumpf mit nach vorn gepfeilten Klingenfluegeln, zwei Bugrohre, Dornfinne, Sensorbuckel, angedeutete Flickplatten, zwei Heckduesen", cargo=0)
def corsair(b):
    S = [(5.0, 0.0, 0.0), (3.0, 0.7, 0.45), (0.0, 1.0, 0.6), (-3.8, 1.3, 0.55), (-4.6, 0.9, 0.4)]
    b.loft(S, M("HullDark"), shape="diamond")
    dress(b, S, seed=10.0, shape="diamond")
    for s in (1, -1):
        b.prism([(0, 1.0), (3.4, 2.8), (3.0, 1.6), (1.6, -1.4), (0, -1.6)], 0.16, M("Hull"),
                loc=(s * 0.6, -0.4, 0.0), scale=(s, 1, 1))
        b.prism([(1.4, 1.6), (3.3, 2.7), (3.1, 2.1)], 0.2, M("Accent"), loc=(s * 0.6, -0.4, 0.0), scale=(s, 1, 1))
        hp_gun(b, 2 if s < 0 else 3, (s * 1.0, 1.4, -0.05), 2.0 if s < 0 else 2.6, r=0.1 if s < 0 else 0.13)
        b.lathe([(0.2, 0), (0, 1.0)], M("HullDark"), seg=4, loc=(s * 3.7, 2.2, 0), rot=qdir((s * 0.3, 1, 0)))
    fin(b, [(0.4, 0), (-2.4, 0), (-3.0, 1.6)], 0.12, (0, -0.2, 0.45), mat="Hull")
    visor(b, S, 2.2, width=0.55, length=1.0)
    b.box(0.9, 1.3, 0.08, M("Rust"), loc=(-0.4, -1.4, 0.4), rot=(0, 25, 8))
    b.box(0.7, 0.9, 0.08, M("Steel"), loc=(0.5, -2.6, 0.38), rot=(0, -22, -5))
    sensor(b, (0, 0.8, 0.55), r=0.2)
    for x in (-0.55, 0.55):
        engine(b, (x, -4.9, 0.0), 0.42, ring="LightRed", housing=False)
    navl(b, 3.95, 1.8, 0.0)


@ship("falcon", "S", "Jaeger (Ringfluegler): schlanke Rundkapsel mit Kanzel, hinten von einem flachen Ringfluegel umschlossen, zwei Bugwaffen an Fluegelstummeln, zwei Waffen auf dem Ring, Accent-Feld auf dem Ring, Doppeltriebwerk", cargo=0)
def falcon(b):
    S = [(5.0, 0.0, 0.0), (3.8, 0.45, 0.4), (1.6, 0.75, 0.62), (-3.6, 0.8, 0.62), (-4.4, 0.6, 0.5)]
    b.loft(S, M("Hull"), shape="round", n=10)
    dress(b, S, seed=11.0, shape="round", n=6)
    visor(b, S, 2.6, width=0.55, length=1.4, mat="Glass")
    b.torus(2.8, 0.42, M("Steel"), seg=20, minor=4, loc=(0, -2.2, 0.0), minor_scale=(1.0, 0.35))
    b.lathe([(3.24, -0.06), (3.24, 0.06)], M("Accent"), seg=20, loc=(0, -2.2, 0.0))
    for k in range(4):
        a = math.radians(45 + 90 * k)
        b.beam(V(0.7 * math.cos(a), -2.2, 0.55 * math.sin(a)), V(2.5 * math.cos(a), -2.2, 0.15 * math.sin(a)),
               0.14, M("HullDark"))
    for s in (1, -1):
        b.prism([(0, 0.6), (1.4, 0.0), (1.4, -0.6), (0, -0.8)], 0.12, M("Steel"), loc=(s * 0.6, 1.0, -0.05),
                scale=(s, 1, 1))
        hp_gun(b, 2 if s < 0 else 3, (s * 1.9, 0.6, -0.05), 2.4, r=0.09 if s < 0 else 0.11)
        b.box(0.5, 1.0, 0.05, M("Accent"), loc=(s * 2.8, -2.4, 0.16))
    for x in (-0.38, 0.38):
        engine(b, (x, -4.7, 0.0), 0.36, housing=False)
    navl(b, 3.25, -2.2, 0.15)

# =============================================================== M: Frachter und Tanker
@ship("mule", "M", "Leichter Frachter (Dreirumpf): runde Mittelspindel mit Cockpit, zwei Frachtgondeln an Pylonen mit je 3 Segmenten (120), grosses beringtes Haupttriebwerk und Gondelduesen, Laserturm, Antennen", cargo=120)
def mule(b):
    S = [(7.5, 0.0, 0.0), (6.5, 0.7, 0.7), (4.8, 1.2, 1.2), (-6.4, 1.2, 1.2), (-7.2, 1.0, 1.0)]
    b.loft(S, M("Hull"), shape="round", n=10)
    dress(b, S, seed=12.0, shape="round")
    b.loft([(5.9, 0.95, 0.95), (5.4, 1.08, 1.08)], M("Glass"), shape="round", n=10)
    for k in (2.4, -2.0):
        band(b, S, k, shape="round", g=1.06)
    n = 3
    for s in (1, -1):
        y0 = 2.2
        P = [(y0 + 0.8, 0.0, 0.0, -0.2), (y0, 1.0, 1.0, -0.2), (y0 - n * SEG, 1.0, 1.0, -0.2),
             (y0 - n * SEG - 0.8, 0.6, 0.6, -0.2)]
        b.loft(P, M("Steel"), shape="round", n=8, x=s * 2.6)
        cargo_bay(b, P, y0, n, x=s * 2.6, sides=(s,), c=0.0, shape="round")
        for y in (y0 - 0.5, y0 - n * SEG + 0.4):
            b.beam(V(s * 1.0, y, 0.0), V(s * 1.8, y, -0.15), 0.35, M("HullDark"))
        engine(b, (s * 2.6, y0 - n * SEG - 1.1, -0.2), 0.4, housing=False)
    plate(b, S, -3.2, -6.2, mat="Armor", shape="round")
    engine(b, (0, -7.5, 0.0), 0.95)
    hp_turret(b, 3, (0, 4.0, 1.15), s=0.36)
    for x in (-0.4, 0.4):
        b.mast((x, -1.0, 1.15), 0.9, light="Light" if x > 0 else "LightRed")
    thrusters(b, [(1.2, 5.0, 0.0), (-1.2, 5.0, 0.0)], s=0.45)
    navl(b, 3.65, 0.4, -0.2)


@ship("hauler", "M", "Breiter Frachter (schwerer Kasten): bulliger Breitrumpf mit langer Frachtsektion aus 8 Segmenten (Tore beidseits, Dachklappen), Keilbug mit Fensterband, Laserturm, zwei beringte Duesen, Kuehlrippen", cargo=160)
def hauler(b):
    n = segs("hauler")
    y0 = 4.0
    S = [(7.5, 0.0, 0.0), (6.6, 1.4, 0.55), (5.2, 2.8, 1.0), (y0 + 0.3, 3.1, 1.3), (y0 - n * SEG, 3.1, 1.3),
         (-4.6, 2.6, 1.1), (-7.0, 2.2, 0.95), (-7.5, 1.8, 0.8)]
    b.loft(S, M("Hull"), c=0.3)
    dress(b, S, trench=False, seed=13.0, c=0.3)
    cargo_bay(b, S, y0, n, top=True, c=0.3, rib=False)
    visor(b, S, 5.6, width=2.4)
    b.box(0.5, n * SEG, 0.06, M("Accent"), loc=(0, y0 - n * SEG / 2, 1.42))
    for s in (1, -1):
        vents(b, (s * 1.4, -5.6, 1.0), n=5, length=1.4)
        b.box(0.12, 1.6, 0.3, M("Hazard"), loc=(s * 2.65, -6.2, 0.0))
    hp_turret(b, 3, (1.6, 5.4, 0.85), s=0.4, lift=0.09)
    sensor(b, (-1.4, 5.0, 0.9), r=0.28)
    for x in (-1.3, 1.3):
        engine(b, (x, -7.8, 0.0), 0.7)
    thrusters(b, [(3.0, 4.6, 0.0), (-3.0, 4.6, 0.0), (2.4, -6.6, 0.0), (-2.4, -6.6, 0.0)], s=0.45)
    navl(b, 3.2, 5.0, 0.3)


@ship("tinker", "M", "Mehrzweck (asymmetrisch, neu aufgebaut): breiter Sechskant-Mittelrumpf, steuerbord eine Frachtgondel mit 3 Segmenten an zwei Pylonen, backbord ein Lasergehaeuse an Pylonen mit Gelenkkopf und Linse vorn, Laserturm, ein mittiges Haupttriebwerk (Antrieb symmetrisch)", cargo=60)
def tinker(b):
    S = [(7.5, 0.0, 0.0), (6.4, 0.9, 0.6), (4.4, 1.9, 1.0), (-5.6, 1.9, 1.0), (-6.8, 1.4, 0.75)]
    b.loft(S, M("Hull"), shape="hex")
    dress(b, S, seed=14.0, shape="hex")
    y0 = 2.0
    n = segs("tinker")
    P = [(y0 + 1.0, 0.0, 0.0), (y0, 1.0, 0.9), (y0 - n * SEG, 1.0, 0.9), (y0 - n * SEG - 1.0, 0.55, 0.5)]
    b.loft(P, M("Steel"), shape="round", n=8, x=3.2)
    cargo_bay(b, P, y0, n, x=3.2, sides=(1,), c=0.0, shape="round")
    for y in (y0 - 0.3, y0 - n * SEG + 0.3):
        b.beam(V(1.8, y, 0.0), V(2.4, y, 0.0), 0.5, M("HullDark"))
    A = [(5.6, 0.0, 0.0, -0.2), (5.0, 0.55, 0.5, -0.2), (-2.2, 0.6, 0.55, -0.2), (-2.8, 0.4, 0.35, -0.2)]
    b.loft(A, M("Armor"), shape="round", n=8, x=-2.9)
    for y in (3.2, -1.2):
        b.beam(V(-1.8, y, -0.1), V(-2.4, y, -0.15), 0.45, M("HullDark"))
    b.sphere(0.55, M("HullDark"), seg=8, rings=4, loc=(-2.9, 5.5, -0.2))
    b.cyl(0.32, 0.9, M("Steel"), seg=8, loc=(-2.9, 6.1, -0.2), rot=(-90, 0, 0))
    lens(b, (-2.9, 6.6, -0.2), r=0.26)
    b.box(0.06, 2.4, 0.5, M("Accent"), loc=(-3.48, 1.6, -0.2))
    for y in (3.0, -2.8):
        band(b, S, y, shape="hex")
    visor(b, S, 5.4, width=1.4)
    vents(b, (0, -4.0, 1.0), n=4, length=1.2)
    hp_turret(b, 3, (0, 1.0, 1.0), s=0.42)
    engine(b, (0, -7.2, 0.0), 0.85)
    thrusters(b, [(1.9, -5.0, 0.0), (-1.9, -5.0, 0.0)], s=0.45)
    navl(b, 4.25, 0.0, 0.0)

@ship("cistern", "M", "Tanker (Tankspindel): bauchige runde Spindel, 18 Druckkoerper-Wölbungen (9 je Seite, 360) unter Panzerkragen, Bugkapsel mit Fensterring, grosses beringtes Triebwerk, Laserturm", cargo=360)
def cistern(b):
    n = segs("cistern") // 2
    y0 = 4.4
    S = [(7.5, 0.0, 0.0), (6.6, 0.9, 0.7), (5.2, 1.6, 1.15), (y0, 1.75, 1.25), (y0 - n * SEG, 1.75, 1.25),
         (-4.6, 1.5, 1.1), (-7.0, 1.1, 0.85)]
    b.loft(S, M("Hull"), shape="round", n=10)
    dress(b, S, seed=15.0, shape="round")
    for i in range(n):
        y = y0 - SEG * (i + 0.5)
        for s in (1, -1):
            b.sphere(0.62, M("Steel"), seg=8, rings=5, loc=(s * 1.55, y, 0.15))
    for i in range(0, n + 1, 3):
        band(b, S, y0 - SEG * i, shape="round", g=1.32, t=0.28, mat="Armor")
    b.loft([(6.2, 1.1, 0.85), (5.7, 1.3, 1.0)], M("Glass"), shape="round", n=10)
    b.strut(V(0, 4.0, 1.25), V(0, -3.0, 1.25), 0.14, M("Copper"), seg=5)
    hp_turret(b, 9, (0, 5.0, 1.2), s=0.36)
    for x in (-0.4, 0.4):
        b.box(0.12, 1.2, 0.25, M("Hazard"), loc=(x * 3.2, -5.6, 1.0))
    engine(b, (0, -7.4, 0.0), 1.0)
    thrusters(b, [(1.6, -5.2, 0.0), (-1.6, -5.2, 0.0)], s=0.45)
    navl(b, 2.4, -5.0, 0.0)


@ship("mini_cistern", "S", "Minizisterne (Rettungstanker der Raffinerien): kleine Tankspindel wie die Zisterne, 6 Druckkoerper-Woelbungen (3 je Seite, 120) unter Panzerkragen, Bugkapsel mit Fensterring, ein beringtes Triebwerk mittig, kleiner Laserturm", cargo=120)
def mini_cistern(b):
    n = segs("mini_cistern") // 2
    y0 = 2.0
    S = [(4.6, 0.0, 0.0), (4.0, 0.6, 0.45), (3.2, 1.0, 0.8), (y0, 1.15, 0.9), (y0 - n * SEG, 1.15, 0.9),
         (-2.8, 0.95, 0.75), (-4.2, 0.6, 0.5)]
    b.loft(S, M("Hull"), shape="round", n=10)
    dress(b, S, seed=21.0, shape="round")
    for i in range(n):
        y = y0 - SEG * (i + 0.5)
        for s in (1, -1):
            b.sphere(0.5, M("Steel"), seg=8, rings=5, loc=(s * 1.02, y, 0.1))
    for i in range(0, n + 1, 3):
        band(b, S, y0 - SEG * i, shape="round", g=1.3, t=0.24, mat="Armor")
    b.loft([(3.8, 0.62, 0.5), (3.3, 1.06, 0.86)], M("Glass"), shape="round", n=10)
    b.strut(V(0, 2.4, 0.95), V(0, -1.6, 0.95), 0.1, M("Copper"), seg=5)
    for x in (-0.4, 0.4):
        b.box(0.1, 0.9, 0.2, M("Hazard"), loc=(x * 1.6, -3.0, 0.78))
    engine(b, (0, -4.3, 0.0), 0.62)
    thrusters(b, [(1.0, -2.9, 0.0), (-1.0, -2.9, 0.0)], s=0.32)
    hp_turret(b, 6, (0, 2.9, 0.82), s=0.3)
    navl(b, 1.25, -1.6, 0.0)


@ship("behemoth", "L", "Schwerer Frachter (Kastenrueckgrat): langer massiger Rumpf mit fuenf Frachtbloecken zu je 5 Segmenten (500) zwischen Panzerkragen, Keilbug mit Fensterband, Laserturm, Triebwerksblock mit drei beringten Duesen, Antennen", cargo=500)
def behemoth(b):
    nb, per = 5, segs("behemoth") // 5
    gap = 0.35
    y0 = 10.4
    total = nb * per * SEG + (nb - 1) * gap
    S = [(13.0, 0.0, 0.0), (12.0, 1.4, 1.0), (10.9, 2.4, 1.7), (y0 + 0.2, 2.5, 1.8), (y0 - total, 2.5, 1.8),
         (-11.6, 2.2, 1.6), (-12.6, 1.8, 1.3)]
    b.loft(S, M("Hull"), c=0.25)
    dress(b, S, trench=False, seed=16.0, c=0.25)
    for k in range(nb):
        ys = y0 - k * (per * SEG + gap)
        cargo_bay(b, S, ys, per, c=0.25, mat="Steel" if k % 2 else "Armor", rib=False, frames=False)
        top_hatch(b, 0, ys - per * SEG / 2, 1.8, 3.0, per * SEG * 0.85, mat="Steel")
        band(b, S, ys + gap / 2 if k else ys + 0.1, mat="HullDark", g=1.12, t=0.35, c=0.25)
    band(b, S, y0 - total - 0.1, mat="HullDark", g=1.12, t=0.35, c=0.25)
    visor(b, S, 11.6, width=2.6, length=0.8)
    b.box(0.6, total, 0.06, M("Accent"), loc=(0, y0 - total / 2, 1.86))
    hp_turret(b, 8, (0, 11.0, 1.75), s=0.5, lift=0.07)
    b.mast((1.0, -10.8, 1.6), 1.4, light="Light")
    b.mast((-1.0, -10.8, 1.6), 1.4, light="LightRed")
    vents(b, (0, -11.0, 1.6), n=5, length=2.2)
    for x, z in ((-1.2, 0.7), (1.2, 0.7), (0, -0.7)):
        engine(b, (x, -12.9, z), 0.9)
    thrusters(b, [(2.6, 11.0, 0.0), (-2.6, 11.0, 0.0), (2.4, -11.4, 0.0), (-2.4, -11.4, 0.0)], s=0.55)
    navl(b, 2.7, 10.6, 0.8, s=0.2)


# =============================================================== M: Schuerfer, Bau, Brecher
@ship("rockbreaker", "M", "Schwerer Schuerfer (Stufenkeil): zweistufiger Panzerkeil, aus dessen Bugkragen ein gerippter Bohrkegel waechst, zwei gleiche Bauch-Erzraeume (je 4 Segmente = 160), beringtes Grosstriebwerk, Kuehlrippen", cargo=160)
def rockbreaker(b):
    S = [(4.4, 1.5, 1.0), (3.4, 2.3, 1.3), (-5.6, 2.3, 1.3), (-6.8, 1.6, 1.0)]
    b.loft(S, M("Armor"), shape="wedge")
    dress(b, S, seed=17.0, shape="wedge")
    T = [(3.0, 0.0, 0.0, 1.0), (2.2, 1.2, 0.45, 1.2), (-4.6, 1.5, 0.5, 1.2), (-5.6, 1.0, 0.35, 1.1)]
    b.loft(T, M("Hull"))
    band(b, S, 4.2, mat="HullDark", g=1.12, t=0.6, shape="wedge")
    drill(b, "Rotor_Drill", (0, 4.7, 0.0), 3.6, 1.6, flutes=3, seg=10, turns=1.2)
    harpoons(b, (2.2, 3.2, -0.15), (0.4, 1, -0.05), s=1.5)
    harpoons(b, (0, 3.0, 1.35), (0, 1, 0.4), s=1.5, pair=False)
    for s, n in ((1, 4), (-1, 4)):   # gleich lang: Erzraeume und Heck spiegelgleich
        y0 = 2.2
        K = [(y0 + 0.6, 0.4, 0.5, -0.1), (y0, 0.85, 0.95, -0.1), (y0 - n * SEG, 0.85, 0.95, -0.1),
             (y0 - n * SEG - 0.6, 0.5, 0.6, -0.1)]
        b.loft(K, M("Steel"), x=s * 2.9)
        cargo_bay(b, K, y0, n, x=s * 2.9, sides=(s,), top=True)
    visor(b, T, 1.8, width=1.6)
    vents(b, (0, -3.2, 1.72), n=5, length=1.6)
    b.box(0.8, 0.6, 0.06, M("Hazard"), loc=(1.6, 3.2, 1.3))
    engine(b, (0, -7.2, 0.1), 1.1)
    thrusters(b, [(2.0, -6.0, 0.0), (-2.0, -6.0, 0.0)], s=0.45)
    navl(b, 2.35, -3.0, 0.6)


@ship("excavator", "M", "Grossschuerfer Mk3 (Hammerkopf): breiter Hammerkopf-Bug mit grossem drehendem Schneidrad (Zaehne, Schaufeln, Warnspeichen) vor der Stirn, zwei runde Erz-Sponsons mit je 4 Segmenten (160), Reaktorring, zwei beringte Duesen", cargo=160)
def excavator(b):
    S = [(3.0, 1.6, 1.2), (-5.8, 1.8, 1.3), (-6.8, 1.3, 1.0)]
    b.loft(S, M("Armor"))
    dress(b, S, seed=18.0)
    Hd = [(6.6, 3.4, 1.7), (5.6, 3.6, 1.8), (4.0, 2.6, 1.5), (3.0, 1.8, 1.3)]
    b.loft(Hd, M("Hull"))
    b.cyl(0.9, 0.8, M("HullDark"), seg=8, loc=(0, 6.9, 0.0), rot=(-90, 0, 0))
    wheel(b, "Rotor_Wheel", (0, 7.6, 0.0), 2.6, teeth=10)
    harpoons(b, (3.6, 5.0, 0.3), (0.45, 1, 0.05), s=1.5)
    for s in (1, -1):
        y0 = 2.0
        K = [(y0 + 0.8, 0.0, 0.0, -0.2), (y0, 1.05, 1.05, -0.2), (y0 - 4 * SEG, 1.05, 1.05, -0.2),
             (y0 - 4 * SEG - 1.4, 0.6, 0.6, -0.2)]
        b.loft(K, M("Steel"), shape="round", n=8, x=s * 2.6)
        cargo_bay(b, K, y0, 4, x=s * 2.6, sides=(s,), top=True, c=0.0, shape="round")
    visor(b, Hd, 5.2, width=3.0)
    stripe(b, S, 2.6, -5.6, width=0.5)
    for x in (-0.9, 0.9):
        engine(b, (x, -7.1, 0.0), 0.8)
    navl(b, 3.65, 5.4, 0.6)


@ship("foreman", "M", "Bauschiff (Werkrumpf): Achtkantrumpf mit Materialtoren (steuerbord 5, backbord 3 Segmente = 160), eng auf dem Ruecken gefalteter Manipulator mit Greifer, Bugklaue, Warnmarkierungen, zwei beringte Duesen", cargo=160)
def foreman(b):
    y0 = 3.0
    S = [(7.5, 0.0, 0.0), (6.4, 1.1, 0.7), (4.6, 2.0, 1.1), (y0 + 0.2, 2.1, 1.15), (-5.4, 2.1, 1.15), (-7.0, 1.6, 0.85)]
    b.loft(S, M("Hull"))
    dress(b, S, seed=19.0)
    cargo_bay(b, S, y0, 5, sides=(1,))
    for i in range(3):
        yc = y0 - SEG * (i + 0.5)
        w, h, z = interp(S, yc)
        side_hatch(b, -w, yc, z, SEG * 0.72, h * 0.65 * 1.5)
    for y in (4.2, -5.0):
        band(b, S, y, mat="Accent", g=1.05, t=0.35)
    # Manipulator mit drei Gelenken als eigene Nodes (Arm_1 Oberarm, Arm_2 Unterarm, Arm_3 Greifer; Drehachse quer = +X, Nick). Gefaltet wie bisher auf dem
    # Ruecken (Oberarm nach vorn, Unterarm zurueck, Greifer nach hinten); die Ansicht klappt ihn beim Arbeiten aus (Vorwaertskinematik, ShipVisual.AnimateArm)
    j0, j1, j2 = V(0.8, -4.6, 1.35), V(0.8, 3.0, 1.55), V(-0.8, -4.2, 1.75)
    b.box(1.0, 1.0, 0.6, M("HullDark"), loc=j0 + V(0, 0, -0.1))
    arm(b, "Arm_1", j0, [("beam", j0, j1, 0.45, "Hazard"), ("cyl", j0, 0.6, 1.3, "HullDark"), ("sphere", j1, 0.42, "HullDark")])
    arm(b, "Arm_2", j1, [("beam", j1, j2, 0.36, "Hazard"), ("sphere", j2, 0.34, "HullDark")])
    arm(b, "Arm_3", j2, [("claw", j2, (0, -1, 0.15), 0.5, "Steel")], tip=j2 + V(0, -1, 0.15).normalized() * 2.6 * 0.5)
    visor(b, S, 5.6, width=2.2)
    b.claw(V(0, 7.3, -0.2), (0, 1, 0), s=0.55, mat="Hazard")
    sensor(b, (-1.2, 5.0, 1.0), r=0.26)
    for x in (-1.1, 1.1):
        engine(b, (x, -7.3, 0.0), 0.7)
    thrusters(b, [(2.1, 5.6, 0.0), (-2.1, 5.6, 0.0)], s=0.45)
    navl(b, 2.15, -4.0, 0.4)


@ship("quarry", "M", "Asteroidenbrecher (Zangenkeil): Panzer-Wedge, dessen Bug in eine Spaltzange aus zwei Backen auslaeuft, bewegliche Backen (eigene Nodes) mit drehendem Fraeskopf dazwischen, kleiner Bauch-Erzraum mit 3 Segmenten, beringtes Triebwerk", cargo=60)
def quarry(b):
    S = [(3.4, 1.6, 1.0), (2.4, 2.1, 1.25), (-5.6, 2.1, 1.25), (-6.6, 1.5, 0.95)]
    b.loft(S, M("Armor"), shape="wedge")
    dress(b, S, seed=20.0, shape="wedge")
    for s in (1, -1):
        J = [(7.5, 0.0, 0.0), (6.6, 0.25, 0.35), (5.2, 0.4, 0.55), (3.0, 0.65, 0.85), (2.6, 0.7, 0.9)]
        jb = jaw(b, "Jaw_" + ("R" if s > 0 else "L"), (s * 1.2, 3.0, 0.0), J, s * 1.2)
        jb.box(0.12, 1.4, 0.6, M("Hazard"), loc=(s * 1.85, 3.6, 0.0))
    b.cyl(0.55, 1.2, M("HullDark"), seg=6, loc=(0, 3.8, 0.0), rot=(-90, 0, 0))
    mill(b, "Rotor_Mill", (0, 5.0, 0.0), 0.6, 1.4)
    harpoons(b, (2.15, 2.0, 0.45), (0.4, 1, 0.05), s=1.4)
    harpoons(b, (0, 2.2, -1.25), (0, 1, -0.3), s=1.4, pair=False, up=(0, 0, -1))
    y0 = 1.0
    n = segs("quarry")
    y0 = -0.6
    K = [(y0 + 0.6, 0.0, 0.0, 1.1), (y0, 1.2, 0.5, 1.3), (y0 - n * SEG, 1.2, 0.5, 1.3), (y0 - n * SEG - 0.6, 0.7, 0.3, 1.2)]
    b.loft(K, M("Hull"))
    cargo_bay(b, K, y0, n, top=True)
    for y in (2.6, -2.4):
        band(b, S, y, g=1.08, t=0.4, shape="wedge")
    visor(b, S, 1.4, width=1.6)
    vents(b, (0, -5.2, 1.25), n=3, length=1.4)
    engine(b, (0, -7.0, 0.0), 1.0)
    navl(b, 2.15, -2.8, 0.3)


@ship("rockbreaker_ii", "M", "Grossbrecher (Breitzange): breiter Wedge-Rumpf mit Spaltzange am Bug, bewegliche Backen mit drehendem Mahlwerk dazwischen, Sensorkuppel, zwei runde Erzsponsons mit je 4 Segmenten (160), Reaktorring, zwei beringte Duesen", cargo=160)
def rockbreaker_ii(b):
    S = [(3.8, 1.9, 1.1), (2.8, 2.6, 1.3), (-5.6, 2.6, 1.3), (-6.6, 1.9, 0.95)]
    b.loft(S, M("Armor"), shape="wedge")
    dress(b, S, seed=21.0, shape="wedge")
    for s in (1, -1):
        J = [(7.0, 0.0, 0.0), (6.2, 0.3, 0.35), (4.8, 0.45, 0.55), (3.2, 0.6, 0.8), (2.8, 0.65, 0.85)]
        jaw(b, "Jaw_" + ("R" if s > 0 else "L"), (s * 1.3, 3.2, 0.0), J, s * 1.3)
        y0 = 2.0
        K = [(y0 + 0.8, 0.0, 0.0), (y0, 1.05, 1.05), (y0 - 4 * SEG, 1.1, 1.1), (y0 - 4 * SEG - 1.4, 0.7, 0.7)]
        b.loft(K, M("Hull"), shape="round", n=8, x=s * 3.4)
        cargo_bay(b, K, y0, 4, x=s * 3.4, sides=(s,), top=True, c=0.0, shape="round")
    b.cyl(0.6, 1.2, M("HullDark"), seg=6, loc=(0, 4.0, 0.0), rot=(-90, 0, 0))
    mill(b, "Rotor_Mill", (0, 5.2, 0.0), 0.7, 1.6, teeth=8)
    harpoons(b, (2.5, 3.0, 0.5), (0.4, 1, 0.08), s=1.5)
    harpoons(b, (0, 3.0, -1.3), (0, 1, -0.3), s=1.5, pair=False, up=(0, 0, -1))
    visor(b, S, 3.2, width=2.0)
    for x in (-1.1, 1.1):
        engine(b, (x, -6.9, 0.0), 0.85)


@ship("salvager", "M", "Bergeschiff (Bergeschlepper, aus dem Werkrumpf des Polier/Lastkahn abgeleitet): Achtkantrumpf mit gepanzertem Bug, zwei bewegliche Bergungsgreifer-Arme (eigene Nodes Jaw_R/Jaw_L) mit nach innen gebogenen Klauen, dazwischen ein Traktoremitter mit Warnring, offene Schrottwiege auf dem Ruecken (5 Rahmensegmente mit Warnschienen, Schrott und Container darin, Ladekran), Seitenlager mit 5 Segmenten (200), Laserturm, Loeschmitteltanks, zwei beringte Duesen", cargo=200, role="Bergbau/Bau")
def salvager(b):
    S = [(6.2, 0.7, 0.5), (5.4, 1.4, 0.85), (4.0, 2.0, 1.1), (-5.6, 2.0, 1.1), (-7.0, 1.5, 0.85)]
    b.loft(S, M("Hull"))
    dress(b, S, seed=31.0, trench=False)
    plate(b, S, 4.6, 2.6, mat="HullDark", g=1.05)   # Bugpanzer (dunkel; ShipArmor waere das elfte Material)
    band(b, S, 4.4, mat="Hazard", t=0.3, g=1.07)
    band(b, S, -5.0, mat="Accent", t=0.35, g=1.05)
    visor(b, S, 5.0, width=1.8)
    # Traktoremitter im Bug zwischen den Greifern
    lens(b, (0, 6.3, -0.1), r=0.36, d=(0, 1, 0))
    b.torus(0.62, 0.08, M("Hazard"), seg=12, minor=4, loc=(0, 6.22, -0.1), rot=(90, 0, 0))
    # Bergungsgreifer: zwei Arme mit Gelenk am Bug, Klauen nach innen
    for s in (1, -1):
        J = [(7.5, 0.0, 0.0), (7.0, 0.28, 0.32), (6.2, 0.38, 0.42), (5.2, 0.45, 0.5)]
        jb = jaw(b, "Jaw_" + ("R" if s > 0 else "L"), (s * 1.45, 5.4, 0.0), J, s * 1.45)
        jb.box(0.12, 1.1, 0.42, M("Hazard"), loc=(s * 1.88, 6.3, 0.0))
        jb.box(0.85, 0.24, 0.3, M("Hazard"), loc=(s * 1.12, 7.25, 0.0), rot=(0, 0, s * 38))
        jb.box(0.55, 0.2, 0.22, M("HullDark"), loc=(s * 1.15, 6.6, 0.0), rot=(0, 0, s * 30))
        b.box(0.7, 0.9, 0.7, M("HullDark"), loc=(s * 1.45, 5.0, 0.0))
    # offene Schrottwiege auf dem Ruecken: 5 Rahmensegmente (100), Warnschienen, Schrott darin
    top = 1.1
    y0, n = 2.2, 5
    b.box(2.6, n * SEG + 0.2, 0.08, M("Steel"), loc=(0, y0 - n * SEG / 2, top + 0.05))
    for i in range(n + 1):
        y = y0 - SEG * i
        for s in (1, -1):
            b.beam(V(s * 1.3, y, top), V(s * 1.3, y, top + 1.0), 0.16, M("HullDark"))
    for s in (1, -1):
        b.beam(V(s * 1.3, y0, top + 1.0), V(s * 1.3, y0 - n * SEG, top + 1.0), 0.2, M("Hazard"))
        b.box(0.08, n * SEG, 0.35, M("Accent"), loc=(s * 1.38, y0 - n * SEG / 2, top + 0.45))
    b.rock(0.55, M("Container"), seed=3, seg=6, rings=4, loc=(0.45, 1.3, top + 0.5), scale=(1.2, 0.9, 0.7), amp=0.35)
    b.rock(0.45, M("Container"), seed=7, seg=6, rings=4, loc=(-0.5, -0.9, top + 0.45), scale=(1.0, 1.3, 0.8), amp=0.35)
    b.box(0.8, 1.0, 0.6, M("Container"), loc=(-0.45, 1.0, top + 0.35), rot=(0, 0, 18))
    b.cyl(0.32, 1.1, M("ShipPanel"), seg=6, loc=(0.4, -0.6, top + 0.38), rot=(-90, 0, 25))
    # Ladekran hinter der Wiege, Haken ueber dem Schrott
    c0, c1 = V(0, -2.4, top), V(0, -2.4, top + 1.7)
    b.beam(c0, c1, 0.3, M("HullDark"))
    c2 = V(0, 0.6, top + 2.0)
    b.beam(c1, c2, 0.22, M("Hazard"))
    b.strut(c2, c2 - V(0, 0, 0.55), 0.03, M("HullDark"), seg=4)
    b.box(0.45, 0.2, 0.25, M("Hazard"), loc=c2 - V(0, 0, 0.65))
    # Seitenlager: 5 Segmente (100) mit Toren beidseits und Bodenklappen
    cargo_bay(b, S, 1.8, 5, bottom=True, rib=False)
    # Laserturm vorn auf dem Ruecken (Waffenslot 5 der Klasse salvage_tug)
    hp_turret(b, 5, (0, 3.5, 1.15), s=0.38)
    sensor(b, (-1.1, 4.2, 1.0), r=0.24)
    # Loeschmitteltanks am Heck (Loeschanlage)
    for s in (1, -1):
        b.cyl(0.26, 1.2, M("Container"), seg=6, loc=(s * 2.15, -4.2, 0.35), rot=(-90, 0, 0))
        b.box(0.1, 1.4, 0.25, M("Hazard"), loc=(s * 2.05, -6.1, 0.0))
    for x in (-1.1, 1.1):
        engine(b, (x, -7.3, 0.0), 0.72)
    thrusters(b, [(2.1, 4.6, 0.0), (-2.1, 4.6, 0.0)], s=0.45)
    navl(b, 2.1, -3.6, 0.4)


@ship("shadow", "M", "Blockadebrecher (Schattenpfeil, aus dem Klingenrumpf des Korsar und den Gondeln des Kurier abgeleitet): flacher dunkler Rautenpfeil mit facettierten Tarnplatten, Sprungspule als Ring um das Mittelschiff, zwei schraeg gestellte Tarnemitter-Finnen mit Leuchtkanten, in die Huelle versenkte Triebwerke in Heckschachten, zwei flache Schmuggelkapseln unter dem Bauch (je 3 Segmente = 120), versenkter Laserturm", name="Schatten", cargo=120)
def shadow(b):
    S = [(7.5, 0.0, 0.0), (5.0, 1.0, 0.45), (1.5, 1.9, 0.7), (-4.5, 2.2, 0.75), (-6.6, 1.7, 0.55), (-7.2, 1.2, 0.4)]
    b.loft(S, M("HullDark"), shape="diamond")
    dress(b, S, seed=33.0, shape="diamond", n=6)
    # facettierte Tarnplatten (flache, schraeg gestellte Paneele in dunklem Stahlblau)
    dark = _material("Steel")
    for s in (1, -1):
        b.prism([(0, 1.0), (2.6, 0.4), (2.4, -0.6), (0, -1.0)], 0.12, dark,
                loc=(s * 1.0, 1.0, 0.2), rot=(0, s * -12, 0), scale=(s, 1, 1))
        b.prism([(0, 1.0), (2.2, -1.2), (0, -1.8)], 0.12, dark,
                loc=(s * 1.4, -3.0, 0.15), rot=(0, s * -10, 0), scale=(s, 1, 1))
        b.prism([(1.8, 0.2), (2.6, 0.4), (2.5, -0.3)], 0.14, M("Accent"),
                loc=(s * 1.0, 1.0, 0.24), rot=(0, s * -12, 0), scale=(s, 1, 1))
    # Sprungspule: freistehender Ring um das Mittelschiff mit Spulenwicklungen und Haltestreben
    R = 3.0
    b.torus(R, 0.2, M("HullDark"), seg=20, minor=4, loc=(0, -1.6, 0.0), rot=(90, 0, 0))
    b.torus(R, 0.09, M("Engine"), seg=20, minor=4, loc=(0, -1.38, 0.0), rot=(90, 0, 0))
    for k in range(8):
        a = math.radians(22.5 + 45 * k)
        p = V(R * math.cos(a), -1.6, R * math.sin(a))
        b.box(0.34, 0.6, 0.34, M("Accent") if k % 2 == 0 else dark, loc=p, rot=(0, -math.degrees(a), 0))
    for a in (0.0, 180.0):
        r = math.radians(a)
        b.beam(V(1.9 * math.cos(r), -1.6, 0.0), V((R - 0.2) * math.cos(r), -1.6, 0.0), 0.18, M("HullDark"))
    # Tarnemitter-Finnen, schraeg nach aussen, mit Leuchtkante oben
    fin_pair(b, [(0.6, 0), (-2.4, 0), (-3.2, 1.7), (-1.6, 1.5)], 0.1, 0.9, -3.0, 0.6, cant=28, mat=dark)
    fin_pair(b, [(-1.6, 1.42), (-3.25, 1.62), (-3.25, 1.82), (-1.6, 1.62)], 0.16, 0.9, -3.0, 0.6, cant=28,
             mat="Light")
    # zwei flache Schmuggelkapseln unter dem Bauch (je 3 Segmente)
    y0 = 1.6
    for s in (1, -1):
        P = [(y0 + 0.5, 0.0, 0.0, -0.75), (y0, 0.55, 0.28, -0.8), (y0 - 3 * SEG, 0.55, 0.28, -0.8),
             (y0 - 3 * SEG - 0.5, 0.2, 0.12, -0.75)]
        b.loft(P, M("Steel"), x=s * 1.0)
        cargo_bay(b, P, y0, 3, x=s * 1.0, sides=(), bottom=True)
    # versenkter Laserturm auf dem Ruecken (Waffenslot 6)
    b.box(1.2, 1.4, 0.1, M("HullDark"), loc=(0, 1.2, 0.62))
    hp_turret(b, 6, (0, 1.2, 0.6), s=0.32, lift=0.29)
    visor(b, S, 4.0, width=0.7, length=1.2)
    # versenkte Triebwerke in Heckschachten
    for x in (-0.75, 0.75):
        b.box(1.1, 0.9, 0.8, M("HullDark"), loc=(x, -6.9, 0.0))
        engine(b, (x, -7.35, 0.0), 0.4, ring="HullDark", housing=False)
    navl(b, 2.2, -4.6, 0.0, s=0.1)


# =============================================================== M/L: Kampfschiffe
@ship("warden", "M", "Patrouillenboot (Schildkeil): kompakter, breiter flacher Pfeilkeil mit Rueckenkamm, Schildemitter-Wölbungen an den Fluegelspitzen, Zwillings- und Massetreiberturm, Bauchturm, Lichtleiste, zwei beringte Duesen", cargo=0)
def warden(b):
    S = [(7.0, 0.0, 0.0), (5.0, 1.6, 0.7), (1.6, 3.4, 0.9), (-2.4, 4.4, 0.8), (-4.6, 4.4, 0.7), (-5.6, 2.6, 0.75)]
    b.loft(S, M("Steel"), c=0.5)
    dress(b, S, seed=22.0, c=0.5)
    T = [(5.0, 0.0, 0.0, 0.5), (3.8, 0.9, 0.5, 0.6), (-3.6, 1.3, 0.6, 0.6), (-4.8, 1.0, 0.45, 0.55)]
    b.loft(T, M("Hull"))
    plate(b, S, 0.6, -3.6, mat="Armor", c=0.5, g=1.03)
    for s in (1, -1):
        b.sphere(0.85, M("Light"), seg=8, rings=4, loc=(s * 4.3, -3.6, 0.0), scale=(0.7, 1.2, 0.8))
        b.box(0.5, 2.2, 0.25, M("HullDark"), loc=(s * 4.05, -3.6, 0.0))
        b.box(2.6, 0.25, 0.06, M("Accent"), loc=(s * 2.4, -1.4, 0.86), rot=(0, 0, s * 24))
        vents(b, (s * 1.7, -4.4, 0.8), n=3, length=0.8)
    visor(b, T, 3.6, width=1.0)
    b.box(0.5, 0.25, 0.12, M("Light"), loc=(0.3, 2.6, 1.25))
    b.box(0.5, 0.25, 0.12, M("LightRed"), loc=(-0.3, 2.6, 1.25))
    hp_gun(b, 2, (-1.9, 1.6, 0.8), 2.6, r=0.12)   # seitlich vom Rueckenkamm, nicht ueber dem Cockpitfenster
    hp_gun(b, 3, (1.9, 1.6, 0.8), 2.4, r=0.15)
    b.cyl(0.7, 0.2, M("HullDark"), seg=8, loc=(0, -1.2, -0.78))
    hp_turret(b, 7, (0, -1.2, -0.86), s=0.45, up=False, length=1.5)
    for x in (-1.2, 1.2):
        engine(b, (x, -5.9, 0.1), 0.7)
    navl(b, 4.45, -4.6, 0.3)


@ship("corvette", "M", "Korvette (Doppelrumpf): zwei langgestreckte Rumpfrohre mit Panzerkragen um eine Mittelsektion mit Bruecken-Fensterband, zwei Tuerme, Bugrohre, Punktverteidigung, Mast, vier beringte Duesen", cargo=0)
def corvette(b):
    for s in (1, -1):
        H = [(7.5, 0.0, 0.0), (6.4, 0.6, 0.6), (4.4, 1.0, 0.95), (-6.0, 1.05, 1.0), (-7.0, 0.8, 0.8)]
        b.loft(H, M("Steel"), x=s * 2.0, shape="hex")
        dress(b, H, seed=20.0 + s, x=s * 2.0, shape="hex", n=3, bottom=False)
        for y in (2.0, -2.6):
            band(b, H, y, x=s * 2.0, mat="Armor", g=1.12, t=0.6, shape="hex")
        hp_gun(b, 3 if s < 0 else 4, (s * 2.0, 6.9, 0.0), 1.6, r=0.12 if s < 0 else 0.15)
        for x in (s * 1.6, s * 2.4):
            engine(b, (x, -7.3, 0.0), 0.45, housing=False)
    E = [(-4.4, 2.6, 0.9), (-5.2, 3.2, 1.05), (-6.6, 3.2, 1.05)]
    b.loft(E, M("Armor"), c=0.3)
    for x in (-0.7, 0.7):
        engine(b, (x, -7.0, 0.0), 0.55, housing=False)
    C = [(4.6, 0.0, 0.0, 0.2), (3.4, 1.2, 0.6, 0.25), (-4.4, 1.6, 0.75, 0.25), (-5.4, 1.2, 0.6, 0.2)]
    b.loft(C, M("Hull"))
    visor(b, C, 3.0, width=1.4)
    hp_turret(b, 5, (0, 1.4, 0.95), s=0.55)
    hp_turret(b, 6, (0, -3.0, 0.95), s=0.55)
    hp_turret(b, 9, (2.0, -1.8, 1.0), s=0.42, kind="pd")
    navl(b, 3.05, -5.0, 0.0)


@ship("missile_boat", "M", "Raketenboot (Nadel mit Werfersponsons): schlanker Rautenrumpf mit wenig Panzerung, zwei angeformte Werfersponsons mit je 3x4 Startschaechten in der Stirn, Fensterband, Rueckenfinne, zwei beringte Duesen", cargo=0)
def missile_boat(b):
    S = [(7.5, 0.0, 0.0), (4.6, 0.6, 0.45), (0.0, 1.0, 0.6), (-6.4, 1.15, 0.6), (-7.0, 0.8, 0.45)]
    b.loft(S, M("Hull"), shape="diamond")
    dress(b, S, seed=24.0, shape="diamond")
    visor(b, [(7.5, 0.0, 0.0), (4.6, 0.6, 0.45), (0.0, 1.0, 0.6)], 3.4, width=0.5, length=1.4)
    for s in (1, -1):
        P = [(2.4, 0.85, 0.75), (1.8, 0.95, 0.85), (-3.6, 0.95, 0.85), (-4.4, 0.6, 0.55)]
        b.loft(P, M("Steel"), c=0.2, x=s * 1.85)
        b.box(1.95, 0.08, 1.75, M("Accent"), loc=(s * 1.85, 2.38, 0.0))   # Grundplatte; das Schachtfeld (Optik je Werfermodul) sitzt zur Laufzeit davor
        band(b, P, -0.8, x=s * 1.85, c=0.2, g=1.06)
        b.box(1.0, 0.8, 0.06, M("Hazard"), loc=(s * 1.85, 1.2, 0.87))
    fin(b, [(0.2, 0), (-1.6, 0), (-2.0, 1.0), (-1.0, 1.0)], 0.1, (0, -4.6, 0.55))
    stripe(b, S, 2.0, -5.6, width=0.3)
    for x in (-0.55, 0.55):
        engine(b, (x, -7.1, 0.0), 0.45, housing=False)
    navl(b, 2.85, -2.0, 0.0)
    for s in (1, -1):
        _hp(b, 3 if s < 0 else 4, "missile", (s * 1.85, 2.42, 0.0), (0, 1, 0), s * 1.85, size=(1.95, 1.75))   # Austritt nach vorn
    hp_turret(b, 5, (0, -2.4, 0.5), s=0.4, lift=0.3)
    hp_turret(b, 7, (0, 0.9, 0.62), s=0.36, kind="pd", lift=0.13)

@ship("bastion", "L", "Fregatte Bollwerk (schwerer Stufenkeil): massiger zweistufiger Panzerkeil mit Kragen und Seitenschuerzen, eingelassene Bruecke, zwei Raketenbatterien, Zwillings- und Massetreiberturm, Punktverteidigung, Schildwölbungen, Hangarschlitze, drei beringte Duesen", cargo=0)
def bastion(b):
    S = [(13.0, 0.0, 0.0), (10.6, 2.6, 1.3), (7.0, 4.6, 1.9), (1.0, 5.4, 2.1), (-9.6, 5.4, 2.1), (-11.8, 4.0, 1.6)]
    b.loft(S, M("Steel"), c=0.4)
    dress(b, S, seed=25.0, c=0.4)
    T = [(9.0, 0.0, 0.0, 1.9), (7.0, 1.9, 0.7, 2.2), (2.4, 3.2, 1.0, 2.4), (-7.6, 3.3, 1.0, 2.4), (-9.6, 2.6, 0.8, 2.2)]
    b.loft(T, M("Hull"))
    for y in (4.8, 0.0, -4.8):
        band(b, S, y, mat="Armor", g=1.06, t=0.9, c=0.4)
    for y in (6.0, 2.0, -2.0, -6.2):
        for s in (1, -1):
            b.box(0.55, 3.4, 2.1, M("Armor"), loc=(s * 5.55, y, -0.2), rot=(0, s * 14, 0))
    visor(b, T, 7.6, width=2.6)
    b.box(0.7, 14.0, 0.08, M("Accent"), loc=(0, -0.4, 3.42))
    b.mast((1.0, -3.6, 3.4), 2.2, light="Light")
    b.mast((-1.0, -3.6, 3.4), 2.2, light="LightRed")
    sensor(b, (0, -1.6, 3.4), r=0.45)
    hp_shafts(b, 3, (-1.0, 8.4, 1.72), rows=2, cols=3)
    hp_shafts(b, 4, (1.0, 8.4, 1.72), rows=2, cols=3)
    hp_turret(b, 5, (0, 3.8, 2.9), s=1.0, twin=True, lift=0.56)   # hinter dem Bruecken-Fenster (y 7.6)
    hp_turret(b, 6, (0, 0.0, 2.95), s=1.05, length=2.0, lift=0.51)
    hp_turret(b, 12, (4.0, 3.8, 2.0), s=0.6, kind="pd")
    for s in (1, -1):
        b.sphere(1.0, M("Light"), seg=8, rings=4, loc=(s * 5.5, -1.8, 1.0), scale=(0.6, 1.3, 0.6))
        b.hangar_slit(V(s * 5.55, 3.4, 0.6), (s, 0, 0), w=2.4, h=0.7)
        vents(b, (s * 3.2, -9.0, 2.1), n=4, length=1.6)
    for x, z in ((-2.0, 0.5), (2.0, 0.5), (0, -0.8)):
        engine(b, (x, -12.3, z), 1.2)
    thrusters(b, [(4.6, 8.0, 0.0), (-4.6, 8.0, 0.0)], s=0.6)
    navl(b, 5.9, -8.0, 0.5, s=0.2)


# =============================================================== neue Klassen (Durchlauf 4)
@ship("bomber", "S", "Bomber: schwerer Doppelrumpf-Jaeger, zwei dicke Triebwerksrohre mit mittlerer Panzerkanzel, zwei Torpedo-Schachtfelder bündig in den Verbindungsfluegeln, kraeftige Accent-Felder", name="Bomber", cargo=0)
def bomber(b):
    for s in (1, -1):
        G = [(3.4, 0.0, 0.0), (2.6, 0.55, 0.55), (1.4, 0.75, 0.75), (-4.2, 0.8, 0.8), (-4.8, 0.65, 0.65)]
        b.loft(G, M("Steel"), shape="round", n=8, x=s * 1.9)
        dress(b, G, seed=31.0 + s, x=s * 1.9, shape="round", n=2, bottom=False, sides=False)
        engine(b, (s * 1.9, -5.1, 0.0), 0.55, housing=False)
    S = [(5.0, 0.0, 0.0), (3.8, 0.6, 0.5), (1.6, 0.95, 0.7), (-2.0, 0.95, 0.7), (-3.0, 0.6, 0.5)]
    b.loft(S, M("Hull"), shape="hex")
    dress(b, S, seed=33.0, shape="hex", n=4, bottom=False)
    visor(b, S, 3.0, width=0.6, length=1.1, mat="Glass")
    b.prism([(-2.0, 0.6), (2.0, 0.6), (2.0, -1.8), (-2.0, -1.8)], 0.22, M("Armor"), loc=(0, 0.2, -0.1))
    b.box(3.6, 0.5, 0.06, M("Accent"), loc=(0, 0.5, 0.03))
    for s in (1, -1):
        hp_shafts(b, 2 if s < 0 else 3, (s * 1.0, -0.6, 0.06), rows=2, cols=2, cell=0.3)
    navl(b, 2.75, -1.0, 0.0)


@ship("gunboat", "M", "Kanonenboot: gedrungener, breiter Panzerblock, in zwei Panzerwangen am Bug zwei schwere Langrohr-Geschuetze, Rueckenturm, kurzer, breiter Triebwerksblock mit vier Duesen, Technikgraben, Accent-Bug", name="Kanonenboot", cargo=0)
def gunboat(b):
    S = [(5.4, 1.4, 0.8), (4.4, 2.6, 1.2), (-2.6, 2.9, 1.3), (-4.6, 2.6, 1.15), (-5.4, 2.0, 0.9)]
    b.loft(S, M("Hull"), c=0.4)
    dress(b, S, seed=41.0, c=0.4)
    for s in (1, -1):
        W = [(6.6, 0.5, 0.6, -0.1), (5.6, 0.75, 0.85, -0.1), (1.0, 0.85, 0.95, -0.1), (0.2, 0.6, 0.7, -0.1)]
        b.loft(W, M("Armor"), x=s * 2.7)
        p = V(s * 2.7, 6.3, -0.1)
        b.cyl(0.42, 1.0, M("HullDark"), seg=8, loc=p, rot=(-90, 0, 0))
        _hp(b, 2 if s < 0 else 3, "gun", p + V(0, 3.8, 0), (0, 1, 0), p.x, size=3.8 / GUN_REF)   # Rohr = Waffenoptik (gun_*.glb), hier nur das Gehaeuse
        b.box(0.06, 3.2, 0.7, M("Accent"), loc=(s * 3.58, 3.4, -0.1))
    visor(b, S, 3.6, width=2.0, mat="Glass")
    hp_turret(b, 4, (0, 0.4, 1.3), s=0.75, length=1.8)
    for x, z in ((-1.2, 0.45), (1.2, 0.45), (-1.2, -0.45), (1.2, -0.45)):
        engine(b, (x, -5.7, z), 0.5, housing=False)
    thrusters(b, [(3.0, -3.6, 0.6), (-3.0, -3.6, 0.6)], s=0.5)
    navl(b, 3.0, -4.6, 0.6)


@ship("destroyer", "L", "Zerstoerer: langgestreckter Dolchrumpf mit Rautenquerschnitt, Rueckenkamm mit drei schweren Zwillingstuermen in Reihe, zwei Tuerme unten, Brueckenblock im hinteren Drittel, Seitengraeben, Triebwerksbank mit vier Duesen", name="Zerstörer", cargo=0)
def destroyer(b):
    S = [(13.0, 0.0, 0.0), (8.0, 1.8, 1.0), (0.0, 3.0, 1.5), (-9.0, 3.4, 1.6), (-12.0, 3.0, 1.4), (-13.0, 2.6, 1.2)]
    b.loft(S, M("Hull"), shape="diamond")
    dress(b, S, seed=51.0, shape="diamond", n=14)
    K = [(9.0, 0.0, 0.0, 1.0), (6.0, 0.8, 0.5, 1.3), (-8.0, 1.2, 0.7, 1.4), (-9.6, 1.0, 0.6, 1.3)]
    b.loft(K, M("Steel"))
    greebles(b, 0, -1.0, 2.1, 1.4, 12.0, n=10, seed=52.0)
    for sx in (1, -1):
        stripe(b, K, 8.0, -7.0, x=sx * 0.95, width=0.3)
    for slot, y in ((3, 5.2), (4, 1.6), (5, -2.0)):
        hp_turret(b, slot, (0, y, 2.05), s=0.85, twin=True, length=2.0)
    hp_turret(b, 6, (0, 3.0, -1.55), s=0.7, up=False, length=1.8)
    hp_turret(b, 10, (0, -3.0, -1.55), s=0.55, up=False, kind="pd")
    T = [(-4.0, 0.0, 0.0, 2.2), (-4.6, 1.0, 0.7, 2.6), (-7.4, 1.2, 0.8, 2.6), (-8.0, 0.9, 0.6, 2.4)]
    b.loft(T, M("Armor"))
    visor(b, T, -4.8, width=1.6, mat="Glass")
    b.mast((0.4, -6.4, 3.4), 1.8, light="LightRed")
    b.dish((-0.6, -6.6, 3.4), 0.6, M("ShipPanel"), rot=(-20, 0, 0))
    for s in (1, -1):
        b.hangar_slit(V(s * 3.3, -6.0, 0.0), (s, 0, 0), w=2.0, h=0.5)
    for x, z in ((-1.2, 0.6), (1.2, 0.6), (-1.2, -0.6), (1.2, -0.6)):
        engine(b, (x, -13.4, z), 0.75)
    thrusters(b, [(3.0, -10.0, 0.6), (-3.0, -10.0, 0.6)], s=0.6)
    navl(b, 3.45, -9.0, 0.0, s=0.2)


@ship("battlecruiser", "XL", "Schlachtkreuzer/Flaggschiff: Hammer-Bug (breiter Querbalken), langer Rumpf mit drei gestaffelten Terrassen, Kommandoturm mit Brueckenband achtern, Hangarbuchten in beiden Flanken, zwei schwere Laserkanonen L am Bug, Raketenschaechte auf der vorderen Terrasse, acht weitere Geschuetztuerme, Punktverteidigung, Heck-Triebwerksbank mit sechs Duesen", name="Schlachtkreuzer", cargo=0)
def battlecruiser(b):
    S = [(18.0, 3.0, 1.6), (16.5, 6.2, 2.0), (14.6, 4.6, 2.0), (12.6, 2.8, 1.9), (6.0, 3.8, 2.4), (-8.0, 5.4, 2.8),
         (-15.0, 5.6, 2.8), (-18.0, 5.0, 2.4)]
    b.loft(S, M("Hull"), c=0.4)
    dress(b, S, seed=61.0, c=0.4, trench=False, n=8)
    T1 = [(11.0, 0.0, 0.0, 2.4), (9.0, 2.2, 0.8, 2.8), (-12.0, 3.6, 1.0, 3.0), (-15.0, 3.0, 0.8, 2.8)]
    b.loft(T1, M("Steel"))
    T2 = [(5.0, 0.0, 0.0, 3.6), (3.6, 1.6, 0.6, 4.0), (-11.0, 2.4, 0.8, 4.2), (-13.0, 2.0, 0.6, 4.0)]
    b.loft(T2, M("Armor"))
    T3 = [(-5.0, 0.0, 0.0, 4.8), (-6.0, 1.3, 1.0, 5.6), (-10.0, 1.4, 1.0, 5.6), (-10.8, 1.0, 0.8, 5.4)]
    b.loft(T3, M("Steel"))
    visor(b, T3, -6.4, width=1.8, length=0.8, mat="Glass")
    b.mast((0.6, -8.4, 6.6), 2.6, light="LightRed")
    b.mast((-0.6, -8.8, 6.6), 1.8, light="Light")
    b.dish((0, -9.6, 6.6), 0.8, M("ShipPanel"), rot=(-30, 0, 0))
    for s in (1, -1):
        b.box(0.08, 12.0, 0.9, M("Accent"), loc=(s * 5.5, -6.0, 0.6))
        b.box(3.2, 0.8, 0.08, M("Accent"), loc=(s * 2.6, 16.4, 2.04))
        N = [(-6.0, 0.0, 0.0), (-7.0, 1.2, 1.2), (-16.6, 1.4, 1.4), (-18.2, 1.2, 1.2)]
        b.loft(N, M("Steel"), shape="hex", x=s * 6.6)
        b.beam(V(s * 5.4, -9.0, 0.0), V(s * 5.8, -9.0, 0.0), 1.6, M("HullDark"))
        b.beam(V(s * 5.4, -14.0, 0.0), V(s * 5.8, -14.0, 0.0), 1.6, M("HullDark"))
        b.box(0.08, 6.0, 0.8, M("Accent"), loc=(s * 8.02, -11.0, 0.0))
        engine(b, (s * 6.6, -18.6, 0.0), 1.0, housing=False)
        for y in (-2.0, -9.0):
            b.hangar_slit(V(s * 5.5, y, -0.6), (s, 0, 0), w=3.6, h=1.1)
        hp_turret(b, 8 if s < 0 else 9, (s * 3.04, -6.0, 3.7), s=0.85, twin=True, length=2.0)
        # Slots 4/5: schwere Laserkanonen L am Bug (Hammer-Querbalken), Slots 6/7: Raketenschaechte auf der Terrasse
        hp_turret(b, 4 if s < 0 else 5, (s * 2.3, 13.2, 1.9), s=1.4, twin=True, length=2.2, heavy=True)
        hp_shafts(b, 6 if s < 0 else 7, (s * 1.4, 7.6, 3.6), rows=3, cols=2, cell=0.4)
    hp_turret(b, 14, (0, 1.0, 4.4), s=0.7, kind="pd")
    for slot, sx in ((18, -1), (19, 1)):          # Flankentuerme auf den Triebwerksgondeln
        b.box(0.08, 2.4, 0.3, M("Accent"), loc=(sx * 7.75, -11.5, 1.0))
        hp_turret(b, slot, (sx * 6.6, -11.5, 1.35), s=0.85, twin=True, length=2.0)
    b.box(3.6, 0.3, 0.08, M("Accent"), loc=(0, 3.0, -2.45))
    hp_turret(b, 20, (0, 1.5, -2.6), s=0.6, up=False, length=1.8)
    hp_turret(b, 16, (0, 9.5, -2.1), s=0.7, up=False, kind="pd")
    greebles(b, 0, 9.5, 2.45, 4.0, 3.0, n=3, seed=63.0)
    greebles(b, 0, -6.0, -2.8, 6.0, 16.0, n=3, seed=64.0, up=False)
    E = [(-15.0, 4.6, 2.2), (-16.0, 5.0, 2.4), (-18.6, 5.0, 2.4)]
    b.loft(E, M("Armor"), c=0.4)
    for x, z in ((-3.0, 1.0), (0, 1.0), (3.0, 1.0), (-3.0, -1.0), (0, -1.0), (3.0, -1.0)):
        engine(b, (x, -19.0, z), 0.95)
    thrusters(b, [(5.4, 14.0, 0.0), (-5.4, 14.0, 0.0)], s=0.8)
    navl(b, 6.1, 16.0, 0.0, s=0.26)


@ship("carrier", "XL", "Traeger Albatros: breiter Kastenrumpf mit gepanzerter Kommandospange im Heckdrittel, vier geschlossene Hangartore in beiden Flanken (hangarBays 4), zwei Laserturm M auf dem Ruecken, zwei Laserturm S an den Flanken, zwei Punktverteidigungskuppeln am Heck, Schuessel, Antennenmasten, Heck-Triebwerksbank mit vier Duesen")
def carrier(b):
    # Zwischenquerschnitte liegen exakt auf den Verbindungslinien (Form unveraendert). Sie geben dem Rumpf mehr Ecken
    # als der Antennenschuessel (86): _attach_floating nimmt die Insel mit den meisten Ecken als Hauptkoerper, vorher war
    # das die Schuessel, die Spange schwebte und Bruecke/Turm 4 rutschten in den Rumpf.
    S = [(14.5, 2.6, 2.0), (13.5, 3.7, 2.2), (12.5, 4.8, 2.4), (9.75, 5.3, 2.6), (7.0, 5.8, 2.8), (2.0, 6.0, 2.9),
         (-3.0, 6.2, 3.0), (-7.0, 6.0, 2.9), (-11.0, 5.8, 2.8), (-13.0, 5.2, 2.5), (-15.0, 4.6, 2.2), (-16.5, 3.4, 1.7)]
    b.loft(S, M("Hull"), c=0.38)
    dress(b, S, seed=81.0, c=0.38, n=10)
    T = [(4.0, 0.0, 0.0, 3.1), (1.0, 2.2, 0.9, 3.5), (-6.0, 2.6, 1.0, 3.6), (-9.5, 2.0, 0.75, 3.3),
         (-11.0, 1.2, 0.5, 3.0)]
    b.loft(T, M("Steel"))
    # Brueckenkuppel (Glas) vorn auf der Spange, halb eingesenkt; das flache visor() rutschte beim Anheften
    # (_attach_floating) in den Rumpf und war unsichtbar, bei -6.8 lag zudem Turm 4 darauf
    w_, h_, z_ = interp(T, -1.2)
    zt = z_ + h_ - 0.15
    b.loft([(-0.1, 0.5, 0.15, zt), (-0.6, 1.1, 0.42, zt), (-1.8, 1.2, 0.45, zt), (-2.5, 0.7, 0.2, zt)], M("Glass"),
           shape="round", n=10)
    band(b, T, -9.5, mat="HullDark", g=1.08, t=0.3)
    b.mast((0.7, -10.4, 4.6), 2.2, light="LightRed")
    b.mast((-0.7, -10.8, 4.6), 1.5, light="Light")
    b.dish((0, -11.4, 4.6), 1.0, M("ShipPanel"), rot=(-28, 0, 0))
    # vier Hangartore: zwei Positionen x zwei Flanken (hangarBays = 4)
    for s in (1, -1):
        for y in (4.2, -4.6):
            b.hangar_slit(V(s * 6.1, y, -0.3), (s, 0, 0), w=3.4, h=1.4)
        b.box(0.08, 11.5, 0.9, M("Accent"), loc=(s * 6.16, -0.2, 0.55))
        b.box(0.1, 11.5, 0.06, M("HullDark"), loc=(s * 6.2, -0.2, 1.05))
    # sechs Geschuetzstellungen: Slots 3,4 (Laser M), 5,6 (Laser S), 9,10 (Punktverteidigung)
    hp_turret(b, 3, (0, 5.2, 3.15), s=0.85, twin=True, length=2.1)
    hp_turret(b, 4, (0, -7.6, 4.4), s=0.85, twin=True, length=2.1)   # auf der Spange (bei z 2.9 steckte er darin)
    hp_turret(b, 5, (4.3, 0.6, 1.7), s=0.58, side=1, lift=1.8)
    hp_turret(b, 6, (-4.3, 0.6, 1.7), s=0.58, side=-1, lift=1.8)
    hp_turret(b, 9, (2.6, -8.4, 2.5), s=0.55, kind="pd", lift=0.36)
    hp_turret(b, 10, (-2.6, -8.4, 2.5), s=0.55, kind="pd", lift=0.36)
    vents(b, (0, 9.5, 2.6), n=5, length=1.8)
    for x, z in ((-2.6, 1.1), (2.6, 1.1), (-2.6, -1.1), (2.6, -1.1)):
        engine(b, (x, -17.0, z), 1.05)
    thrusters(b, [(5.8, 9.5, 0.0), (-5.8, 9.5, 0.0), (5.4, -12.5, 0.0), (-5.4, -12.5, 0.0)], s=0.65)
    navl(b, 6.9, 10.2, 0.0, s=0.22)


@ship("strip_miner", "L", "Grossschuerfer: massiger Kastenrumpf mit quer liegender, gezahnter Schneidwalze vor einem breiten Schuerfmaul, langer Erzraum mit 15 Segmenten (Tore beidseits), Foerdertunnel auf dem Ruecken, Kommandokanzel mittig vor dem Foerdertunnel, Triebwerksbank mit vier Duesen", name="Großschürfer", cargo=300, role="Bergbau/Bau")
def strip_miner(b):
    n = round(300 / CARGO_PER_SEGMENT)
    y0 = 6.6
    S = [(10.0, 3.6, 1.6), (9.0, 3.9, 1.9), (y0 + 0.2, 3.4, 2.0), (y0 - n * SEG, 3.4, 2.0), (-10.6, 3.0, 1.8),
         (-12.0, 2.6, 1.5)]
    b.loft(S, M("Armor"), c=0.3)
    dress(b, S, seed=71.0, c=0.3, trench=False, sides=False, n=8)
    cargo_bay(b, S, y0, n, c=0.3, rib=False, frames=False)
    for k in range(0, n + 1, 5):
        band(b, S, y0 - SEG * k, mat="HullDark", g=1.08, t=0.35, c=0.3)
    # Walze fast ueber die ganze (verbreiterte) Rumpfbreite; sie selbst wird nicht verbreitert (Mitte x = 0)
    drum(b, "Rotor_Drum", (0, 12.3, -0.2), 5.2, 1.6, rows=7, axle=0.42)
    harpoons(b, (2.5, 8.8, 2.05), (0.3, 1, 0.3), s=2.2)
    harpoons(b, (0, 9.0, -2.1), (0, 1, -0.3), s=2.2, pair=False, up=(0, 0, -1))
    # Wangen, Tragarm und Lagerkappe sind starre Teile: widen() schiebt sie mit ihrem Schwerpunkt um x*(F-1) nach
    # aussen, die Walze (Rotor, Mitte x = 0) bleibt. Deshalb Endlagen angeben und durch F teilen, sonst endet die
    # Achse (Stange) vor der Wange und haengt frei in der Luft. Endlagen: Walzenende 5.2, Wange 5.55..6.3,
    # Achse bis 6.6, Lagerkappe 6.15..7.05, Tragarm 4.5..5.9 (Rumpfflanke vorn ~5.4).
    F = WIDEN["strip_miner"]
    for s in (1, -1):
        b.box(0.75, 3.7, 2.9, M("Hazard"), loc=(s * 5.925 / F, 11.05, -0.2))      # gelbe Seitenwange (dick)
        b.box(1.4, 1.1, 1.0, M("Steel"), loc=(s * 5.2 / F, 9.75, -0.2))           # Tragarm Rumpf -> Wange
        b.cyl(0.62, 0.9, M("Steel"), seg=10, loc=(s * 6.6 / F, 12.3, -0.2), rot=(0, 90, 0))   # Lagerkappe auf der Wange
    T = [(y0, 0.0, 0.0, 2.0), (y0 - 0.6, 0.8, 0.6, 2.3), (-8.0, 0.8, 0.6, 2.3), (-8.6, 0.0, 0.0, 2.0)]
    b.loft(T, M("Steel"), shape="round", n=8)
    C = [(8.8, 0.0, 0.0, 2.2), (8.2, 0.8, 0.7, 2.4), (6.4, 0.9, 0.8, 2.4), (5.8, 0.6, 0.5, 2.3)]
    b.loft(C, M("Hull"), shape="round", n=8)
    # Cockpit-Kuppel (Glas) ragt aus der Kanzel heraus; frueher lag das Fensterband innen in der Kanzel und war unsichtbar
    b.loft([(8.5, 0.35, 0.12, 3.0), (7.9, 0.72, 0.36, 3.05), (6.9, 0.8, 0.4, 3.05), (6.2, 0.6, 0.2, 3.0)], M("Glass"), shape="round", n=10)
    b.box(0.08, 6.0, 1.2, M("Accent"), loc=(3.44, -6.0, 0.0))
    b.box(0.08, 6.0, 1.2, M("Accent"), loc=(-3.44, -6.0, 0.0))
    for x, z in ((-1.3, 0.7), (1.3, 0.7), (-1.3, -0.7), (1.3, -0.7)):
        engine(b, (x, -12.4, z), 0.8)
    thrusters(b, [(3.4, -9.0, 1.0), (-3.4, -9.0, 1.0)], s=0.6)
    navl(b, 3.5, 8.0, 1.0, s=0.2)


for _k in ("unit_miner_100", "unit_miner_60", "prospector", "pickaxe", "rockbreaker", "excavator", "foreman",
           "quarry", "rockbreaker_ii", "strip_miner"):
    ROLE[_k] = "Bergbau/Bau"
