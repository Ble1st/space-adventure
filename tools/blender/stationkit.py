"""Gemeinsames Hilfsmodul fuer die prozeduralen Stationsmodelle.

Alles wird in EIN bmesh pro Station gebaut (Primitive direkt hineingeschrieben,
Materialindex je Flaeche). Am Ende: ein Mesh-Objekt, glatte Schattierung mit
scharfen Kanten ueber einem Winkel (Hard-Surface-Look), Ursprung in der Mitte,
Groesse so normiert, dass der Koerper in der Spielebene (Blender XY = Godot XZ)
in den Einheitsradius 1 passt.

Nur Blender-eigene Module, kein Fremdcode.
"""

import math
import bmesh
import bpy
from mathutils import Euler, Matrix, Quaternion, Vector

# ---------------------------------------------------------------- Materialien
# Gemeinsame Palette, fraktionsneutral. "Accent" ist fast weiss, damit das Spiel
# es spaeter per Fraktionsfarbe einfaerben (multiplizieren) kann.
PALETTE = {
    #  name        base color              metal rough  emission color        strength
    "Hull":      ((0.33, 0.35, 0.37), 0.55, 0.46, None, 0),      # Gunmetal
    "HullDark":  ((0.075, 0.08, 0.09), 0.50, 0.55, None, 0),     # Graphit
    "Armor":     ((0.23, 0.26, 0.22), 0.40, 0.60, None, 0),      # gedecktes Oliv
    "Steel":     ((0.18, 0.23, 0.30), 0.50, 0.50, None, 0),      # Stahlblau
    "Accent":    ((0.80, 0.80, 0.78), 0.05, 0.40, None, 0),      # wird spaeter fraktionsgefaerbt
    "Window":    ((0.40, 0.55, 0.65), 0.00, 0.40, (0.50, 0.80, 1.00), 1.1),
    "WindowWarm": ((0.85, 0.62, 0.28), 0.00, 0.40, (1.00, 0.66, 0.24), 2.0),   # warm beleuchtete Fenster (Linienschiff)
    "Light":     ((0.00, 0.25, 0.60), 0.00, 0.40, (0.00, 0.45, 1.00), 1.6),
    "LightRed":  ((0.50, 0.01, 0.00), 0.00, 0.40, (1.00, 0.02, 0.00), 1.5),
    "Glass":     ((0.04, 0.10, 0.15), 0.00, 0.08, (0.02, 0.10, 0.18), 0.4),
    "Panel":     ((0.03, 0.06, 0.16), 0.50, 0.25, (0.00, 0.03, 0.10), 0.4),
    "Glow":      ((0.50, 0.06, 0.00), 0.00, 0.50, (1.00, 0.12, 0.00), 1.4),
    "Plasma":    ((0.02, 0.15, 0.55), 0.00, 0.30, (0.03, 0.30, 1.00), 1.8),
    "Rock":      ((0.12, 0.105, 0.095), 0.00, 0.92, None, 0),
    "Gold":      ((0.75, 0.55, 0.22), 0.70, 0.35, None, 0),
    "GoldDome":  ((0.46, 0.33, 0.13), 0.35, 0.62, None, 0),       # matte Kuppel (Platinum-Raffinerie): Gold ueberstrahlte im Spiel
    "Water":     ((0.10, 0.27, 0.40), 0.00, 0.30, (0.03, 0.12, 0.20), 0.2),   # Wasserflaeche der Eisfaenger-Schuessel: Ice ueberstrahlte im Spiel
    "Copper":    ((0.62, 0.30, 0.15), 0.60, 0.40, None, 0),
    "Hazard":    ((0.85, 0.58, 0.03), 0.05, 0.55, None, 0),
    "Plant":     ((0.05, 0.40, 0.08), 0.00, 0.60, (0.05, 0.85, 0.10), 1.0),
    "Ice":       ((0.55, 0.72, 0.82), 0.00, 0.20, (0.10, 0.28, 0.40), 0.4),
    "Crystal":   ((0.35, 0.10, 0.60), 0.10, 0.12, (0.50, 0.08, 1.00), 1.1),
    "Container": ((0.45, 0.22, 0.12), 0.15, 0.65, None, 0),
    "Rust":      ((0.33, 0.14, 0.06), 0.30, 0.80, None, 0),
    "Engine":    ((0.05, 0.20, 0.55), 0.00, 0.40, (0.15, 0.55, 1.00), 3.2),   # Triebwerksschub (Spiel faerbt/pulsiert)
    # Schiffsrumpf ("used universe"): heller Grundton, zwei Plattentoene
    "ShipHull":  ((0.64, 0.63, 0.59), 0.15, 0.58, None, 0),      # Knochenweiss
    "ShipPanel": ((0.46, 0.46, 0.44), 0.20, 0.58, None, 0),      # Sandgrau
    "ShipArmor": ((0.50, 0.54, 0.58), 0.30, 0.50, None, 0),      # helles Stahlgrau
    "Ember":     ((0.25, 0.00, 0.00), 0.00, 0.60, (1.00, 0.03, 0.00), 0.9),
    # Wracks (build_debris.py): verkohlte Bruchflaechen und Brandspuren
    "Scorch":    ((0.035, 0.030, 0.027), 0.35, 0.88, None, 0),
}


def material(name):
    m = bpy.data.materials.get(name)
    if m is not None:
        return m
    col, metal, rough, emis, strength = PALETTE[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*col, 1.0)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = rough
    if emis:
        bsdf.inputs["Emission Color"].default_value = (*emis, 1.0)
        bsdf.inputs["Emission Strength"].default_value = strength
    m.diffuse_color = (*col, 1.0)
    return m


# ---------------------------------------------------------------- Hilfen
def rot_matrix(rot):
    """rot: Euler in Grad (x, y, z) oder Quaternion."""
    if rot is None:
        return Matrix.Identity(4)
    if isinstance(rot, Quaternion):
        return rot.to_matrix().to_4x4()
    return Euler(tuple(math.radians(a) for a in rot), "XYZ").to_matrix().to_4x4()


def trs(loc=(0, 0, 0), rot=None, scale=(1, 1, 1)):
    return Matrix.Translation(Vector(loc)) @ rot_matrix(rot) @ Matrix.Diagonal((*scale, 1.0))


def qdir(d):
    """Quaternion, die die lokale Z-Achse auf Richtung d dreht."""
    return Vector((0, 0, 1)).rotation_difference(Vector(d).normalized())


def polar(n, radius, start=0.0):
    """n Punkte (x, y, winkel_grad) auf einem Kreis."""
    out = []
    for i in range(n):
        a = start + 360.0 * i / n
        r = math.radians(a)
        out.append((radius * math.cos(r), radius * math.sin(r), a))
    return out


class Builder:
    """Sammelt Geometrie fuer genau eine Station."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.mats = []

    # -------------------------------------------------- intern
    def _mi(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def _verts(self, pts):
        return [self.bm.verts.new(p) for p in pts]

    def _face(self, vs, mi):
        try:
            f = self.bm.faces.new(vs)
        except ValueError:
            return None
        f.material_index = mi
        f.smooth = True
        return f

    def _apply(self, verts, M):
        bmesh.ops.transform(self.bm, matrix=M, verts=verts)

    # -------------------------------------------------- Rotationskoerper
    def lathe(self, profile, mat, seg=16, loc=(0, 0, 0), rot=None, scale=(1, 1, 1),
              closed=False, cap_bottom=False, cap_top=False, start=0.0, arc=360.0):
        """Dreht ein (r, z)-Profil um Z. Profil von unten nach oben (aussen = rechts).
        r == 0 an einem Ende ergibt einen Pol. closed=True verbindet Ende mit Anfang
        (Profil dann gegen den Uhrzeigersinn in der (r, z)-Ebene, z. B. Torus).
        arc < 360 ergibt ein offenes Segment (z. B. halbe Ringe)."""
        mi = self._mi(mat)
        full = arc >= 359.999
        nseg = seg if full else max(1, int(seg))
        ncol = nseg if full else nseg + 1
        rings = []
        allv = []
        for (r, z) in profile:
            if r <= 1e-6 and not closed:
                v = self.bm.verts.new((0, 0, z))
                rings.append([v] * ncol)
                allv.append(v)
            else:
                ring = []
                for j in range(ncol):
                    a = math.radians(start + arc * j / nseg)
                    ring.append(self.bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
                rings.append(ring)
                allv.extend(ring)
        nrow = len(rings) if closed else len(rings) - 1
        for i in range(nrow):
            ra, rb = rings[i], rings[(i + 1) % len(rings)]
            for j in range(nseg):
                j2 = (j + 1) % ncol
                quad = [ra[j], ra[j2], rb[j2], rb[j]]
                uniq = []
                for v in quad:
                    if v not in uniq:
                        uniq.append(v)
                if len(uniq) >= 3:
                    self._face(uniq, mi)
        if cap_bottom and full and len(set(rings[0])) > 1:
            self._face(list(reversed(rings[0])), mi)
        if cap_top and full and len(set(rings[-1])) > 1:
            self._face(list(rings[-1]), mi)
        self.last = list(dict.fromkeys(allv))
        self._apply(self.last, trs(loc, rot, scale))
        return self

    def rock(self, r, mat, seed=1, seg=14, rings=9, loc=(0, 0, 0), scale=(1, 1, 1), amp=0.22):
        """Unregelmaessiger Asteroidenkoerper (deterministisch verbeult)."""
        self.sphere(r, mat, seg=seg, rings=rings)
        vs = self.last
        for v in vs:
            p = v.co.normalized() if v.co.length > 0 else Vector((0, 0, 1))
            n = (math.sin(3.1 * p.x + seed) * math.cos(2.3 * p.y - seed * 0.7)
                 + 0.6 * math.sin(5.7 * p.z + 1.3 * seed + 2 * p.x)
                 + 0.35 * math.cos(9.1 * p.y + 4.0 * p.z + seed))
            v.co = p * r * (1 + amp * n / 1.95)
        self._apply(vs, trs(loc, None, scale))
        return self

    def cyl(self, r, h, mat, seg=16, loc=(0, 0, 0), rot=None, r2=None, caps=True):
        """Zylinder/Kegelstumpf entlang der lokalen Z-Achse, zentriert."""
        r2 = r if r2 is None else r2
        return self.lathe([(r, -h / 2), (r2, h / 2)], mat, seg, loc, rot,
                          cap_bottom=caps, cap_top=caps)

    def sphere(self, r, mat, seg=16, rings=8, loc=(0, 0, 0), rot=None, scale=(1, 1, 1),
               half=False):
        prof = []
        lo = 0 if not half else rings // 2
        for i in range(lo, rings + 1):
            phi = math.pi * i / rings
            prof.append((r * math.sin(phi), -r * math.cos(phi)))
        if half:
            prof[0] = (r, 0.0)
        return self.lathe(prof, mat, seg, loc, rot, scale, cap_bottom=half)

    def torus(self, R, r, mat, seg=24, minor=8, loc=(0, 0, 0), rot=None, scale=(1, 1, 1),
              minor_scale=(1, 1), start_minor=0.0):
        prof = []
        for i in range(minor):
            a = math.radians(start_minor) + 2 * math.pi * i / minor
            prof.append((R + r * minor_scale[0] * math.cos(a), r * minor_scale[1] * math.sin(a)))
        return self.lathe(prof, mat, seg, loc, rot, scale, closed=True)

    def ring(self, R, width, height, mat, seg=24, loc=(0, 0, 0), rot=None, arc=360.0, start=0.0):
        """Ring mit rechteckigem Querschnitt (Aussenradius R)."""
        ri = R - width
        prof = [(ri, -height / 2), (R, -height / 2), (R, height / 2), (ri, height / 2)]
        if arc >= 359.999:
            return self.lathe(prof, mat, seg, loc, rot, closed=True)
        # offenes Segment: zusaetzlich Endflaechen
        self.lathe(prof, mat, seg, loc, rot, closed=True, arc=arc, start=start)
        return self

    # -------------------------------------------------- Prismen und Kaesten
    def prism(self, pts2d, h, mat, loc=(0, 0, 0), rot=None, scale=(1, 1, 1), top_scale=1.0):
        """Prisma aus einem 2D-Polygon, Hoehe h, zentriert in Z. Umlaufsinn wird automatisch
        korrigiert; eine Spiegelung per negativem scale dreht die Normalen mit."""
        area = sum(pts2d[i][0] * pts2d[(i + 1) % len(pts2d)][1] - pts2d[(i + 1) % len(pts2d)][0] * pts2d[i][1]
                   for i in range(len(pts2d)))
        if area < 0:
            pts2d = list(reversed(pts2d))
        mi = self._mi(mat)
        bot = self._verts([(x, y, -h / 2) for x, y in pts2d])
        top = self._verts([(x * top_scale, y * top_scale, h / 2) for x, y in pts2d])
        n = len(pts2d)
        faces = []
        for j in range(n):
            faces.append(self._face([bot[j], bot[(j + 1) % n], top[(j + 1) % n], top[j]], mi))
        faces.append(self._face(list(reversed(bot)), mi))
        faces.append(self._face(top, mi))
        if scale[0] * scale[1] * scale[2] < 0:
            for f in faces:
                if f is not None:
                    f.normal_flip()
        self._apply(bot + top, trs(loc, rot, scale))
        return self

    def box(self, sx, sy, sz, mat, loc=(0, 0, 0), rot=None, bevel=0.0):
        mi = self._mi(mat)
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        verts = res["verts"]
        faces = list({f for v in verts for f in v.link_faces})
        for f in faces:
            f.material_index = mi
            f.smooth = True
        bmesh.ops.scale(self.bm, vec=(sx, sy, sz), verts=verts)
        if bevel > 0:
            edges = list({e for v in verts for e in v.link_edges})
            out = bmesh.ops.bevel(self.bm, geom=edges + verts, offset=bevel, segments=1,
                                  profile=0.5, affect="EDGES", clamp_overlap=True)
            verts = list(set(verts) | set(out.get("verts", [])))
            verts = [v for v in verts if v.is_valid]
            for f in out.get("faces", []):
                f.material_index = mi
                f.smooth = True
        self._apply(verts, trs(loc, rot))
        return self

    def beam(self, p1, p2, w, mat, h=None):
        """Vierkantstrebe von p1 nach p2."""
        p1, p2 = Vector(p1), Vector(p2)
        d = p2 - p1
        L = d.length
        if L < 1e-6:
            return self
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        return self.box(w, h or w, L, mat, loc=(p1 + p2) / 2, rot=q)

    def strut(self, p1, p2, r, mat, seg=6):
        """Runde Strebe/Rohr von p1 nach p2."""
        p1, p2 = Vector(p1), Vector(p2)
        d = p2 - p1
        L = d.length
        if L < 1e-6:
            return self
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        return self.cyl(r, L, mat, seg=seg, loc=(p1 + p2) / 2, rot=q)

    def truss(self, p1, p2, size, w, mat, n=4):
        """Dreiecksgittertraeger von p1 nach p2 (drei Gurte + Zickzack)."""
        p1, p2 = Vector(p1), Vector(p2)
        d = (p2 - p1)
        L = d.length
        if L < 1e-6:
            return self
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        M = q.to_matrix()
        offs = []
        for k in range(3):
            a = math.radians(90 + 120 * k)
            offs.append(M @ Vector((size * math.cos(a), size * math.sin(a), 0)))
        for o in offs:
            self.beam(p1 + o, p2 + o, w, mat)
        for i in range(n):
            t0, t1 = i / n, (i + 1) / n
            a0 = p1 + d * t0 + offs[i % 3]
            a1 = p1 + d * t1 + offs[(i + 1) % 3]
            self.beam(a0, a1, w * 0.7, mat)
        return self

    # -------------------------------------------------- Bausteine
    def turret(self, loc, facing=0.0, s=1.0, hull="HullDark", barrel="Hull", light="LightRed",
               up=True, twin=True):
        """Geschuetzturm: Sockel, Kuppel, Rohre. facing in Grad (Richtung der Rohre in XY)."""
        x, y, z = loc
        sg = 1 if up else -1
        self.cyl(0.9 * s, 0.5 * s, material(hull), seg=10, loc=(x, y, z + sg * 0.25 * s))
        self.lathe([(0.85 * s, 0), (0.8 * s, 0.35 * s), (0.45 * s, 0.75 * s), (0, 0.8 * s)],
                   material(hull), seg=10, loc=(x, y, z + sg * 0.5 * s),
                   rot=None if up else (180, 0, 0))
        a = math.radians(facing)
        dx, dy = math.cos(a), math.sin(a)
        px, py = -dy, dx
        zz = z + sg * 0.85 * s
        offs = (-0.22, 0.22) if twin else (0.0,)
        for o in offs:
            b0 = Vector((x + px * o * s + dx * 0.3 * s, y + py * o * s + dy * 0.3 * s, zz))
            b1 = b0 + Vector((dx, dy, 0)) * 1.6 * s
            self.strut(b0, b1, 0.1 * s, material(barrel), seg=6)
        self.box(0.18 * s, 0.18 * s, 0.1 * s, material(light),
                 loc=(x - dx * 0.5 * s, y - dy * 0.5 * s, zz + sg * 0.05 * s))
        return self

    def dish(self, loc, r, mat, rot=None, depth=0.35, seg=14, feed=True, feed_mat="HullDark"):
        """Parabolschuessel, oeffnet nach lokal +Z."""
        prof = [(0.0, 0.0), (0.35 * r, 0.12 * depth * r), (0.7 * r, 0.5 * depth * r),
                (r, depth * r), (r * 0.97, depth * r + 0.05 * r), (0.68 * r, 0.56 * depth * r + 0.05 * r),
                (0.34 * r, 0.17 * depth * r + 0.05 * r), (0.0, 0.05 * r)]
        self.lathe(prof, mat, seg, loc, rot)
        if feed:
            M = trs(loc, rot)
            base = M @ Vector((0, 0, 0.05 * r))
            tip = M @ Vector((0, 0, depth * r * 1.8))
            self.strut(base, tip, 0.04 * r, material(feed_mat), seg=5)
            self.sphere(0.09 * r, material("Light"), seg=6, rings=4, loc=tip)
        return self

    def window_band(self, r, z, h, mat="Window", seg=16, n=8, gap=0.45, rot=None, loc=(0, 0, 0)):
        """Leuchtende Fensterbaender auf einem Zylinder (Segmente mit Luecken)."""
        step = 360.0 / n
        for i in range(n):
            self.lathe([(r, z - h / 2), (r, z + h / 2)], material(mat), max(2, seg // n),
                       loc=loc, rot=rot, start=i * step, arc=step * (1 - gap))
        return self

    def nav_lights(self, pts, mat="Light", s=0.25):
        for p in pts:
            self.sphere(s, material(mat), seg=6, rings=4, loc=p)
        return self


    # -------------------------------------------------- Raumstations-Bausteine
    def capsule(self, p, d, L, r, mat, seg=12):
        """Druckmodul: Zylinder mit gerundeten Enden, Achse d, Mitte p."""
        prof = [(0, -L / 2), (r * 0.72, -L / 2 + r * 0.28), (r, -L / 2 + r * 0.8),
                (r, L / 2 - r * 0.8), (r * 0.72, L / 2 - r * 0.28), (0, L / 2)]
        return self.lathe(prof, mat, seg, loc=p, rot=qdir(d))

    def spindle(self, r, h, mat, seg=14, loc=(0, 0, 0), cap=0.45):
        """Symmetrischer Kern: Zylinder mit Kegelkappen oben UND unten."""
        hh = h / 2
        prof = [(0, -hh - r * cap), (r * 0.55, -hh), (r, -hh + r * 0.3), (r, hh - r * 0.3),
                (r * 0.55, hh), (0, hh + r * cap)]
        return self.lathe(prof, mat, seg, loc=loc)

    def dock(self, p, d, r=0.7, L=2.2, mat="HullDark"):
        """Andockstutzen ab p in Richtung d mit Kragen und Leuchtring."""
        p, d = Vector(p), Vector(d).normalized()
        q = qdir(d)
        self.cyl(r, L, material(mat), seg=10, loc=p + d * (L / 2), rot=q)
        self.ring(r * 1.55, r * 0.5, 0.45, material("Hull"), seg=10, loc=p + d * L, rot=q)
        self.ring(r * 1.12, r * 0.12, 0.47, material("Light"), seg=10, loc=p + d * L, rot=q)
        return self

    def radiator(self, p, d, length, width, tilt=0.0, mat="Hull", stripe="Glow", n=3):
        """Radiator-/Kuehlfluegel: Ausleger ab p entlang d (in der Ebene), Paneel um d gekippt."""
        p, d = Vector(p), Vector((d[0], d[1], 0)).normalized()
        yaw = math.degrees(math.atan2(d.y, d.x))
        self.beam(p, p + d * length * 0.25, 0.3, material("HullDark"))
        c = p + d * length * 0.6
        self.box(length * 0.78, width, 0.1, material(mat), loc=c, rot=(tilt, 0, yaw))
        for k in range(n):
            o = (k - (n - 1) / 2) * width / (n + 0.5)
            q = Vector((-d.y, d.x, 0))
            off = q * o * math.cos(math.radians(tilt)) + Vector((0, 0, o * math.sin(math.radians(tilt))))
            self.box(length * 0.74, width * 0.07, 0.16, material(stripe), loc=c + off, rot=(tilt, 0, yaw))
        self.box(length * 0.78, 0.18, 0.2, material("HullDark"), loc=c, rot=(tilt, 0, yaw))
        return self

    def rcs(self, p, s=1.0):
        """Kleiner Manoevrierduesenblock."""
        p = Vector(p)
        if not hasattr(self, "rcs_pts"):
            self.rcs_pts = []
        self.rcs_pts.append((p.copy(), s))
        self.box(0.6 * s, 0.6 * s, 0.6 * s, material("HullDark"), loc=p)
        for d in ((1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1)):
            dv = Vector(d)
            self.cyl(0.12 * s, 0.35 * s, material("Hull"), seg=6, loc=p + dv * 0.45 * s, rot=qdir(dv),
                     r2=0.2 * s, caps=False)
        return self

    def claw(self, p, d, s=1.0, mat="Hazard"):
        """Greifer mit drei Fingern ab p in Richtung d."""
        p, d = Vector(p), Vector(d).normalized()
        q = qdir(d)
        self.cyl(0.5 * s, 0.8 * s, material("HullDark"), seg=8, loc=p, rot=q)
        for k in range(3):
            a = math.radians(120 * k)
            o = q @ Vector((math.cos(a), math.sin(a), 0))
            j = p + d * 1.2 * s + o * 0.9 * s
            t = p + d * 2.6 * s + o * 0.45 * s
            self.beam(p + d * 0.4 * s, j, 0.2 * s, material(mat))
            self.beam(j, t, 0.16 * s, material(mat))
        return self


    # -------------------------------------------------- Wehrhafte Bausteine
    def pd(self, loc, up=True, s=1.0, facing=0.0):
        """Kleiner Punktverteidigungsturm: Sockel, kantiger Kopf, ein langes Rohr schraeg nach oben."""
        x, y, z = loc
        sg = 1 if up else -1
        self.cyl(0.55 * s, 0.4 * s, material("HullDark"), seg=6, loc=(x, y, z + sg * 0.2 * s))
        self.box(0.8 * s, 0.7 * s, 0.5 * s, material("Hull"), loc=(x, y, z + sg * 0.6 * s),
                 rot=(0, 0, facing))
        a = math.radians(facing)
        d = Vector((math.cos(a), math.sin(a), sg * 0.6)).normalized()
        b0 = Vector((x, y, z + sg * 0.65 * s))
        self.strut(b0, b0 + d * 1.6 * s, 0.07 * s, material("HullDark"), seg=4)
        self.box(0.15 * s, 0.15 * s, 0.1 * s, material("LightRed"),
                 loc=(x - math.cos(a) * 0.35 * s, y - math.sin(a) * 0.35 * s, z + sg * 0.9 * s))
        return self

    def missile_pod(self, loc, facing=0.0, up=True, s=1.0, rows=2, cols=3):
        """Raketenwerfer: Kasten mit Rohroeffnungen (rot) auf Schwenksockel."""
        x, y, z = loc
        sg = 1 if up else -1
        self.cyl(0.6 * s, 0.4 * s, material("HullDark"), seg=6, loc=(x, y, z + sg * 0.2 * s))
        c = Vector((x, y, z + sg * 0.85 * s))
        self.box(1.8 * s, 1.4 * s, 0.9 * s, material("Steel"), loc=c, rot=(0, -sg * 20, facing), bevel=0.06 * s)
        a = math.radians(facing)
        fwd = Vector((math.cos(a), math.sin(a), 0))
        side = Vector((-math.sin(a), math.cos(a), 0))
        for i in range(cols):
            for j in range(rows):
                p = c + fwd * 0.92 * s + side * ((i - (cols - 1) / 2) * 0.42 * s) + \
                    Vector((0, 0, (j - (rows - 1) / 2) * 0.38 * s + sg * 0.3 * s))
                self.box(0.08 * s, 0.26 * s, 0.24 * s, material("LightRed"), loc=p, rot=(0, -sg * 20, facing))
        return self

    def insignia(self, p, d, s=1.0, up=(0, 0, 1)):
        """Hoheitszeichen: kleines Wappenschild in Accent mit dunklem Rand, Blickrichtung d."""
        p, d = Vector(p), Vector(d).normalized()
        q = qdir(d)
        shield = [(-1.0, 1.0), (1.0, 1.0), (1.0, -0.15), (0.0, -1.25), (-1.0, -0.15)]
        rot90 = Euler((0, 0, 0)).to_quaternion()
        # Schild in lokaler XY-Ebene, Normale = lokale Z = d; lokales Y soll nach oben zeigen
        up = Vector(up)
        y_axis = (q @ Vector((0, 1, 0)))
        twist = y_axis.rotation_difference((up - d * up.dot(d)).normalized()) if (up - d * up.dot(d)).length > 1e-3 else rot90
        rq = twist @ q
        self.prism([(x * 1.15 * s, y * 1.15 * s) for x, y in shield], 0.12 * s, material("HullDark"), loc=p, rot=rq)
        self.prism([(x * s, y * s) for x, y in shield], 0.2 * s, material("Accent"), loc=p + d * 0.05 * s, rot=rq)
        return self

    def armor_belt(self, R, z, h, n, mat="Armor", tilt=12.0, t=0.35, loc=(0, 0, 0), start=0.0):
        """Panzerguertel aus n schraegen Plattensegmenten um die Z-Achse."""
        w = 2 * math.pi * R / n * 0.92
        for i in range(n):
            a = start + 360.0 * i / n
            r = math.radians(a)
            c = Vector(loc) + Vector((R * math.cos(r), R * math.sin(r), z))
            self.box(w, t, h, material(mat), loc=c, rot=(tilt, 0, a + 90))
        return self

    def hangar_slit(self, p, d, w=2.4, h=0.9):
        """Hangarschlitz: dunkle Oeffnung mit Leuchtrahmen, Blickrichtung d (in der Ebene)."""
        p, d = Vector(p), Vector((d[0], d[1], 0)).normalized()
        yaw = math.degrees(math.atan2(d.y, d.x))
        self.box(0.3, w, h, material("HullDark"), loc=p, rot=(0, 0, yaw))
        for zz in (h / 2, -h / 2):
            self.box(0.34, w, 0.07, material("Light"), loc=p + Vector((0, 0, zz)), rot=(0, 0, yaw))
        return self

    def mast(self, p, h, up=True, mat="HullDark", light="LightRed"):
        """Sensormast mit Querstreben und Licht."""
        p = Vector(p)
        sg = 1 if up else -1
        top = p + Vector((0, 0, sg * h))
        self.strut(p, top, 0.08, material(mat), seg=4)
        for k in (0.45, 0.75):
            c = p + Vector((0, 0, sg * h * k))
            self.box(0.9 * (1.2 - k), 0.06, 0.06, material(mat), loc=c)
        self.sphere(0.16, material(light), seg=6, rings=4, loc=top)
        return self


    # -------------------------------------------------- Schiffs-Bausteine (Bug = +Y)
    def hull(self, pts, up, down, mat, su=0.8, sd=0.85, loc=(0, 0, 0), mat_down=None):
        """Rumpf aus einem Draufsicht-Umriss (gegen Uhrzeigersinn): Oberteil (Hoehe up) zur Mitte
        abgeschraegt (su), Unterteil (Hoehe down) ebenso (sd)."""
        x0, y0, z0 = loc
        self.prism(pts, up, material(mat), loc=(x0, y0, z0 + up / 2), top_scale=su)
        self.prism([(x * sd, y * sd) for x, y in pts], down, material(mat_down or mat),
                   loc=(x0, y0, z0 - down / 2), top_scale=1 / sd)
        return self

    def loft(self, secs, mat, shape="oct", c=0.35, n=12, x=0.0, cap=True):
        """Geschlossener Rumpf entlang Y aus Querschnitten secs = [(y, halbe Breite, halbe Hoehe[, z]), ...]
        (Bug zuerst). shape: "oct" (abgefaste Kiste, Fase c), "round" (n-Eck-Ellipse), "diamond",
        "hex" (Sechskant), "wedge" (oben schmaler Keil).
        Ein Querschnitt mit Breite und Hoehe 0 wird zur Spitze. Normalen zeigen nach aussen."""
        if shape == "oct":
            k = 1 - c
            prof = [(1, -k), (1, k), (k, 1), (-k, 1), (-1, k), (-1, -k), (-k, -1), (k, -1)]
        elif shape == "diamond":
            prof = [(1, 0), (0, 1), (-1, 0), (0, -1)]
        elif shape == "hex":
            prof = [(1, 0), (0.55, 1), (-0.55, 1), (-1, 0), (-0.55, -1), (0.55, -1)]
        elif shape == "wedge":
            prof = [(1, -0.6), (0.5, 1), (-0.5, 1), (-1, -0.6), (-0.6, -1), (0.6, -1)]
        else:
            prof = [(math.cos(2 * math.pi * i / n), math.sin(2 * math.pi * i / n)) for i in range(n)]
        mi = self._mi(mat)
        rings = []
        for sec in secs:
            y, w, h = sec[0], sec[1], sec[2]
            zo = sec[3] if len(sec) > 3 else 0.0
            if w < 1e-5 and h < 1e-5:
                v = self.bm.verts.new((x, y, zo))
                rings.append([v] * len(prof))
            else:
                rings.append([self.bm.verts.new((x + px * w, y, zo + pz * h)) for px, pz in prof])
        faces = []
        m = len(prof)
        for i in range(len(rings) - 1):
            for j in range(m):
                quad = [rings[i][j], rings[i][(j + 1) % m], rings[i + 1][(j + 1) % m], rings[i + 1][j]]
                u = []
                for v in quad:
                    if v not in u:
                        u.append(v)
                if len(u) >= 3:
                    f = self._face(u, mi)
                    if f:
                        faces.append(f)
        if cap:
            for r in (rings[0], rings[-1]):
                if len(set(r)) > 2:
                    f = self._face(list(r), mi)
                    if f:
                        faces.append(f)
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        if not hasattr(self, "loft_verts"):
            self.loft_verts = set()
        for r in rings:
            self.loft_verts.update(r)
        return self

    def nozzle(self, p, r, L=None, seg=10, housing=True):
        """Triebwerk am Heck: Gehaeuse, Duesenglocke nach -Y, Schubflaeche in Material "Engine"."""
        p = Vector(p)
        L = L or r * 1.3
        if housing:
            self.cyl(r * 0.8, r * 1.2, material("Hull"), seg=seg, loc=p + Vector((0, r * 0.6, 0)), rot=(90, 0, 0))
        self.lathe([(r * 0.62, 0), (r * 0.85, L * 0.5), (r, L), (r * 0.9, L), (r * 0.55, L * 0.25)],
                   material("HullDark"), seg, loc=p, rot=(90, 0, 0), closed=True)
        self.lathe([(r * 0.86, L * 0.8), (0, L * 0.8)], material("Engine"), seg, loc=p, rot=(90, 0, 0))
        return self

    def canopy(self, p, w, l, h, mat="Glass"):
        """Cockpitkanzel (flache, facettierte Halbkugel)."""
        self.sphere(1.0, material(mat), seg=8, rings=4, loc=p, half=True, scale=(w, l, h))
        return self

    def gun(self, p, length, r=0.12, mat="HullDark"):
        """Festes Bugrohr ab p nach vorn (+Y) mit Mantel."""
        p = Vector(p)
        self.box(r * 3.2, length * 0.35, r * 3.0, material("Steel"), loc=p + Vector((0, length * 0.1, 0)))
        self.strut(p, p + Vector((0, length, 0)), r, material(mat), seg=5)
        self.cyl(r * 1.6, length * 0.12, material(mat), seg=5, loc=p + Vector((0, length * 0.94, 0)), rot=(-90, 0, 0))
        return self

    # -------------------------------------------------- Abschluss
    def finish(self, sharp_angle=21.0, target_radius=1.0, center_z=True, normalize="plane", attach=True):
        """normalize="plane": groesste Ausdehnung in XY = target_radius (Stationen);
        normalize="length": Laenge entlang Y = 2 * target_radius (Schiffe, Bug +Y)."""
        bm = self.bm
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        if attach:
            self._attach_floating()
        if normalize == "none":
            return self._to_object(sharp_angle)
        # Zentrieren: XY auf Bounding-Box-Mitte, Z auf Box-Mitte
        xs = [v.co.x for v in bm.verts]
        ys = [v.co.y for v in bm.verts]
        zs = [v.co.z for v in bm.verts]
        c = Vector(((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2,
                    (min(zs) + max(zs)) / 2 if center_z else 0.0))
        for v in bm.verts:
            v.co -= c
        if normalize == "length":
            rad = (max(ys) - min(ys)) / 2
        else:
            rad = max(math.hypot(v.co.x, v.co.y) for v in bm.verts)
        k = target_radius / rad
        for v in bm.verts:
            v.co *= k
        return self._to_object(sharp_angle)

    def _attach_floating(self, max_gap=0.25, overlap=0.0015):
        """Lose Teile (eigene Netzinseln) bis zur Beruehrung an den Hauptkoerper schieben: kein frei fliegendes Bauteil
        mehr. Abstand und Richtung kommen von den Flaechen (BVH), nicht von Eckpunkten oder Umgebungsboxen. Nur Luecken
        bis max_gap * Ausdehnung werden geschlossen; deterministisch, Reihenfolge nach Groesse."""
        from mathutils.bvhtree import BVHTree
        bm = self.bm
        bm.verts.ensure_lookup_table()
        seen, islands = set(), []
        for v in bm.verts:
            if v.index in seen:
                continue
            stack, isl = [v], []
            seen.add(v.index)
            while stack:
                a = stack.pop()
                isl.append(a)
                for e in a.link_edges:
                    o = e.other_vert(a)
                    if o.index not in seen:
                        seen.add(o.index)
                        stack.append(o)
            islands.append(isl)
        if len(islands) < 2:
            return
        islands.sort(key=len, reverse=True)
        allv = [v.co for v in bm.verts]
        ext = max(max(c[i] for c in allv) - min(c[i] for c in allv) for i in range(3))

        def tree(isls):
            vs = [v for isl in isls for v in isl]
            idx = {v.index: i for i, v in enumerate(vs)}
            faces = {f.index: f for v in vs for f in v.link_faces}
            polys = [tuple(idx[x.index] for x in f.verts) for f in faces.values()]
            if not polys:
                return None, vs, None
            coords = [v.co.copy() for v in vs]
            return BVHTree.FromPolygons(coords, polys, epsilon=0.0), vs, (coords, polys)

        attached = [islands[0]]
        rest = islands[1:]
        while rest:
            ta, va, ga = tree(attached)
            best = None
            for isl in rest:
                ti, vi, gi = tree([isl])
                if ta is None or ti is None:
                    continue
                if self._really_touch(ta, ga, ti, gi):
                    best = (0.0, isl, None)
                    break
                for v in vi:                       # Inselpunkt -> Hauptflaeche
                    hit = ta.find_nearest(v.co)
                    if hit[0] is not None and (best is None or hit[3] < best[0]):
                        best = (hit[3], isl, hit[0] - v.co)
                for v in va:                       # Hauptpunkt -> Inselflaeche
                    hit = ti.find_nearest(v.co)
                    if hit[0] is not None and (best is None or hit[3] < best[0]):
                        best = (hit[3], isl, v.co - hit[0])
            if best is None:
                break
            d, isl, vec = best
            partner = self._mirror_partner(isl, rest)
            if vec is not None and overlap * ext < d <= max_gap * ext:
                move = vec.normalized() * (d + self._sink(isl, vec.normalized(), overlap, ext))   # etwas einsinken, damit es sichtbar fest sitzt
                for v in isl:
                    v.co += move
                if partner is not None:
                    # Spiegelinsel (x -> -x) bekommt die gespiegelte Verschiebung: Paare bleiben spiegelgleich
                    for v in partner:
                        v.co += Vector((-move.x, move.y, move.z))
            rest.remove(isl)
            attached.append(isl)
            if partner is not None:
                rest.remove(partner)
                attached.append(partner)
        self._attach_cleanup(ext, max_gap, overlap)

    def _attach_cleanup(self, ext, max_gap, overlap, passes=6):
        """Nachpruefung nach dem Ansetzen: Inseln, die sich beruehren/durchdringen/dicht beieinander liegen, bilden eine
        Gruppe; die Gruppe mit den meisten Ecken ist der Rumpf. Jede andere Gruppe haengt noch frei und wird als Ganzes
        bis zur Beruehrung an den Rumpf geschoben (Kleinteile, die nur aneinander haengen - z. B. ein Paar Sensorboxen
        oder Spiegelinseln, die mit der Verschiebung ihres Partners an anderer Stelle landeten -, bleiben so nicht
        schwebend). Mehrere Durchgaenge, weil das Verschieben weitere Beruehrungen ergibt."""
        from mathutils.bvhtree import BVHTree
        bm = self.bm
        touch = overlap * ext
        for _ in range(passes):
            bm.verts.ensure_lookup_table()
            seen, islands = set(), []
            for v in bm.verts:
                if v.index in seen:
                    continue
                stack, isl = [v], []
                seen.add(v.index)
                while stack:
                    a = stack.pop()
                    isl.append(a)
                    for e in a.link_edges:
                        o = e.other_vert(a)
                        if o.index not in seen:
                            seen.add(o.index)
                            stack.append(o)
                islands.append(isl)
            n = len(islands)
            if n < 2:
                return
            info = []
            for isl in islands:
                idx = {v.index: i for i, v in enumerate(isl)}
                faces = {f.index: f for v in isl for f in v.link_faces}
                polys = [tuple(idx[x.index] for x in f.verts) for f in faces.values()]
                coords = [v.co.copy() for v in isl]
                bvh = BVHTree.FromPolygons(coords, polys, epsilon=0.0) if polys else None
                lo = Vector(tuple(min(c[i] for c in coords) for i in range(3)))
                hi = Vector(tuple(max(c[i] for c in coords) for i in range(3)))
                info.append((bvh, coords, polys, lo, hi))
            group = list(range(n))

            def find(a):
                while group[a] != a:
                    group[a] = group[group[a]]
                    a = group[a]
                return a

            for i in range(n):
                if info[i][0] is None:
                    continue
                for j in range(i + 1, n):
                    if info[j][0] is None or find(i) == find(j):
                        continue
                    if any(info[i][3][k] > info[j][4][k] + touch or info[j][3][k] > info[i][4][k] + touch for k in range(3)):
                        continue
                    close = False
                    for c in info[i][1]:
                        if info[j][0].find_nearest(c, touch)[0] is not None:
                            close = True
                            break
                    if not close:
                        for c in info[j][1]:
                            if info[i][0].find_nearest(c, touch)[0] is not None:
                                close = True
                                break
                    if close or self._really_touch(info[i][0], (info[i][1], info[i][2]), info[j][0], (info[j][1], info[j][2])):
                        group[find(j)] = find(i)
            members = {}
            for i in range(n):
                members.setdefault(find(i), []).append(i)
            if len(members) < 2:
                return
            size = {r: sum(len(islands[i]) for i in m) for r, m in members.items()}
            main = max(size, key=lambda r: (size[r], -r))
            main_ids = [i for i in members[main] if info[i][0] is not None]
            # Rumpfbaum aus allen Inseln der Hauptgruppe
            mv = [v for i in main_ids for v in islands[i]]
            midx = {v.index: k for k, v in enumerate(mv)}
            mfaces = {f.index: f for v in mv for f in v.link_faces}
            mpoly = [tuple(midx[x.index] for x in f.verts) for f in mfaces.values()]
            mco = [v.co.copy() for v in mv]
            mtree = BVHTree.FromPolygons(mco, mpoly, epsilon=0.0)
            moved = False
            for r in sorted(members, key=lambda r: -size[r]):
                if r == main:
                    continue
                gv = [v for i in members[r] for v in islands[i]]
                gidx = {v.index: k for k, v in enumerate(gv)}
                gfaces = {f.index: f for v in gv for f in v.link_faces}
                gpoly = [tuple(gidx[x.index] for x in f.verts) for f in gfaces.values()]
                if not gpoly:
                    continue
                gco = [v.co.copy() for v in gv]
                gtree = BVHTree.FromPolygons(gco, gpoly, epsilon=0.0)
                best = None
                for v in gv:
                    hit = mtree.find_nearest(v.co)
                    if hit[0] is not None and (best is None or hit[3] < best[0]):
                        best = (hit[3], hit[0] - v.co)
                for v in mv:
                    hit = gtree.find_nearest(v.co)
                    if hit[0] is not None and (best is None or hit[3] < best[0]):
                        best = (hit[3], v.co - hit[0])
                if best is None:
                    continue
                d, vec = best
                if touch < d <= max_gap * ext and vec.length > 1e-9:
                    move = vec.normalized() * (d + self._sink(gv, vec.normalized(), overlap, ext))
                    for v in gv:
                        v.co += move
                    moved = True
            if not moved:
                return

    @staticmethod
    def _really_touch(ta, geo_a, ti, geo_i, limit=600):
        """BVH.overlap liefert nur Huellquader-Treffer (lange Dreiecke ueberlappen sich in der Box, ohne sich zu
        beruehren): ein Paar zaehlt erst, wenn sich die Dreiecke wirklich durchdringen."""
        from mathutils import geometry as geo

        def tris(g, pi):
            co, polys = g
            p = polys[pi]
            return [(co[p[0]], co[p[k]], co[p[k + 1]]) for k in range(1, len(p) - 1)]

        def hit(t, u):
            for a, b in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
                dv = b - a
                ln = dv.length
                if ln < 1e-9:
                    continue
                p = geo.intersect_ray_tri(u[0], u[1], u[2], dv / ln, a, True)
                if p is not None and (p - a).length <= ln:
                    return True
            return False

        for n, (pa, pi) in enumerate(ta.overlap(ti)):
            if n >= limit:
                break
            for t in tris(geo_a, pa):
                for u in tris(geo_i, pi):
                    if hit(t, u) or hit(u, t):
                        return True
        return False

    @staticmethod
    def _sink(verts, dirn, overlap, ext):
        """Einsinktiefe beim Ansetzen: 5 x Beruehrungstoleranz, aber hoechstens 40 % der Ausdehnung des Teils in
        Schieberichtung - sonst wird ein kleiner Block durch duenne Rumpfteile hindurch auf die andere Seite gesetzt.
        Flache Teile (Fenster, Leuchtflaechen: Dicke ~ 0) sinken nicht ein, sondern bleiben knapp ueber der Haut
        (negative Einsinktiefe = 0.3 x Toleranz Abstand), damit sie nicht mit der Rumpffaeche z-fighten."""
        proj = [v.co.dot(dirn) for v in verts]
        thick = max(proj) - min(proj)
        if thick < 0.5 * overlap * ext:
            return -0.3 * overlap * ext
        return min(5.0 * overlap * ext, 0.4 * thick)

    @staticmethod
    def _mirror_partner(isl, rest, tol=0.01):
        """Insel in rest, die das Spiegelbild (x -> -x) von isl ist (gleiche Eckenzahl, Schwerpunkt und Ausdehnung
        innerhalb tol; die Normierung verschiebt die Mitte um wenige Tausendstel), sonst None."""
        def sig(vs):
            n = len(vs)
            cs = [sum(v.co[i] for v in vs) / n for i in range(3)]
            lo = [min(v.co[i] for v in vs) for i in range(3)]
            hi = [max(v.co[i] for v in vs) for i in range(3)]
            return cs, lo, hi
        c, lo, hi = sig(isl)
        if abs(c[0]) < tol:
            return None
        for o in rest:
            if o is isl or len(o) != len(isl):
                continue
            c2, lo2, hi2 = sig(o)
            if (abs(c2[0] + c[0]) < tol and abs(c2[1] - c[1]) < tol and abs(c2[2] - c[2]) < tol
                    and abs(lo2[0] + hi[0]) < tol and abs(hi2[0] + lo[0]) < tol
                    and abs(lo2[1] - lo[1]) < tol and abs(hi2[1] - hi[1]) < tol
                    and abs(lo2[2] - lo[2]) < tol and abs(hi2[2] - hi[2]) < tol):
                return o
        return None

    def _to_object(self, sharp_angle):
        bm = self.bm
        bm.normal_update()
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me)
        bm.free()
        for m in self.mats:
            me.materials.append(m)
        me.set_sharp_from_angle(angle=math.radians(sharp_angle))
        # Fels flach schattieren (kantig): alle Kanten von Fels-Flaechen scharf
        flat = [i for i, m in enumerate(self.mats) if m.name in ("Rock",)]
        if flat:
            sharp = me.attributes.get("sharp_edge") or me.attributes.new("sharp_edge", "BOOLEAN", "EDGE")
            ek = {tuple(sorted(e.vertices)): e.index for e in me.edges}
            for p in me.polygons:
                if p.material_index in flat:
                    for e in p.edge_keys:
                        sharp.data[ek[e]].value = True
        ob = bpy.data.objects.new(self.name, me)
        return ob




def box_uv(objects, name="UVMap"):
    """Kasten-Projektion als UV fuer die gemeinsamen Oberflaechen-Texturen (surface_textures.py): jede Flaeche wird
    entlang ihrer dominanten Normalenachse (Weltraum = fertiges, normiertes Modell) projiziert, 1 UV-Einheit = 1
    Modelleinheit (Stationen Radius 1, Schiffe Halblaenge 1). Rueckseiten werden gespiegelt, damit die Textur nicht
    seitenverkehrt liegt. Das Spiel setzt den Kachelmassstab je Modell (SurfaceDetail.cs)."""
    for ob in objects:
        if ob.type != "MESH":
            continue
        me = ob.data
        if me.uv_layers:
            for l in list(me.uv_layers):
                me.uv_layers.remove(l)
        layer = me.uv_layers.new(name=name)
        mw = ob.matrix_world
        nm = mw.to_3x3().inverted_safe().transposed()
        verts = me.vertices
        for p in me.polygons:
            n = nm @ p.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            sg = 1.0 if n[ax] >= 0 else -1.0
            for li in p.loop_indices:
                co = mw @ verts[me.loops[li].vertex_index].co
                if ax == 0:
                    uv = (co.y * sg, co.z)
                elif ax == 1:
                    uv = (-co.x * sg, co.z)
                else:
                    uv = (co.x, co.y * sg)
                layer.data[li].uv = uv


def tri_count(ob):
    me = ob.data
    me.calc_loop_triangles()
    return len(me.loop_triangles)
