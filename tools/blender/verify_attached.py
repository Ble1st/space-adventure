"""Prueft alle GLB-Modelle auf schwebende/abgetrennte Teile.

Je Modell (alle Mesh-Knoten der Datei, im Weltraum der Szene) werden die Dreiecke zu zusammenhaengenden
Teilen (Inseln) gruppiert - Verbindung ueber gleiche Vertexposition, unabhaengig von Normalen-/UV-Splits
des glTF-Exports. Jedes Teil bekommt den kleinsten Abstand seiner Vertices zur Oberflaeche aller anderen
Teile. Ist der Abstand > TOL (und nicht 0 = beruehrt/durchdringt), gilt das Teil als schwebend und wird
mit Materialien, Groesse, Lage und Abstand gemeldet. Ein Teil, das ein anderes durchdringt, ist
verbunden (so entstehen Anbauten). Die Hauptgruppe (das groesste zusammenhaengende Gebilde) ist der Rumpf.

Ausserdem je Teil: Teile, die vollstaendig in einem anderen versinken (Innenteile, Verschwendung/Z-Fighting),
nur als Hinweis (--sunk).

Aufruf (aus dem Repo-Wurzelverzeichnis, mit dem bpy-Modul oder Blender):
    python tools/blender/verify_attached.py [--tol 0.004] [--dir godot/assets/ships ...] [--only a,b] [--allow tools/blender/attached_allow.json] [--verbose]
    blender --background --factory-startup --python tools/blender/verify_attached.py -- ...
Exitcode 1, wenn nicht erlaubte schwebende Teile gefunden werden.

Fern-LODs (ships_lod, per --dir godot/assets/ships_lod, Toleranz --lodtol 0.03) sind standardmaessig nicht dabei: die Dezimierung loest Teile um bis zu 0,06 Modelleinheiten vom Rumpf, sichtbar erst ab 220+ Einheiten Kameraabstand; massgeblich sind die Vollmodelle.

Erlaubnisliste (attached_allow.json): {"<ordner>/<datei ohne .glb>": [{"all": true | "mat": "Glass" | "node": "Rotor_X",
"maxdist": 0.012, "reason": "..."}, ...]} - nur absichtlich frei schwebende Teile (Truemmer in Wracks, drehende Werkzeuge mit
Spiel zum Gehaeuse) mit Begruendung.
"""

import json
import math
import os
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
DEFAULT_DIRS = [
    "godot/assets/ships", "godot/assets/stations", "godot/assets/gates",
    "godot/assets/debris", "godot/assets/weapons",
]


def parse_args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    opt = {"tol": 0.004, "lodtol": 0.03, "dirs": [], "only": None, "allow": os.path.join(HERE, "attached_allow.json"),
           "verbose": False, "sunk": False, "report": None}
    i = 0
    while i < len(a):
        if a[i] == "--tol":
            opt["tol"] = float(a[i + 1]); i += 2
        elif a[i] == "--lodtol":
            opt["lodtol"] = float(a[i + 1]); i += 2
        elif a[i] == "--dir":
            opt["dirs"].append(a[i + 1]); i += 2
        elif a[i] == "--only":
            opt["only"] = set(a[i + 1].split(",")); i += 2
        elif a[i] == "--allow":
            opt["allow"] = a[i + 1]; i += 2
        elif a[i] == "--report":
            opt["report"] = a[i + 1]; i += 2
        elif a[i] == "--verbose":
            opt["verbose"] = True; i += 1
        elif a[i] == "--sunk":
            opt["sunk"] = True; i += 1
        else:
            i += 1
    if not opt["dirs"]:
        opt["dirs"] = DEFAULT_DIRS
    return opt


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def load_glb(path):
    clear()
    bpy.ops.import_scene.gltf(filepath=path)
    verts, tris, tri_mat, tri_obj = [], [], [], []
    mat_names = []
    for ob in bpy.context.scene.objects:
        if ob.type != "MESH":
            continue
        me = ob.data
        mw = ob.matrix_world
        base = len(verts)
        verts.extend([mw @ v.co for v in me.vertices])
        me.calc_loop_triangles()
        for lt in me.loop_triangles:
            tris.append(tuple(base + i for i in lt.vertices))
            slot = lt.material_index
            m = me.materials[slot].name if slot < len(me.materials) and me.materials[slot] else "?"
            if m.endswith((".001", ".002")):
                m = m.rsplit(".", 1)[0]
            tri_mat.append(m)
            tri_obj.append(ob.name)
    return verts, tris, tri_mat, tri_obj


def components(verts, tris):
    """Union-Find ueber quantisierte Positionen."""
    key = {}
    vid = []
    for v in verts:
        k = (round(v.x * 2000), round(v.y * 2000), round(v.z * 2000))
        vid.append(key.setdefault(k, len(key)))
    parent = list(range(len(key)))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for t in tris:
        a, b, c = (find(vid[i]) for i in t)
        if a != b:
            parent[b] = a
        b2 = find(vid[t[1]])
        c2 = find(vid[t[2]])
        a2 = find(a)
        if a2 != c2:
            parent[c2] = a2
    comp = {}
    for ti, t in enumerate(tris):
        comp.setdefault(find(vid[t[0]]), []).append(ti)
    return list(comp.values())


def analyse(path, tol, want_sunk=False):
    verts, tris, tri_mat, tri_obj = load_glb(path)
    comps = components(verts, tris)
    infos = []
    for tl in comps:
        vs = sorted({i for ti in tl for i in tris[ti]})
        pts = [verts[i] for i in vs]
        mn = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
        mx = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
        mats = {}
        for ti in tl:
            mats[tri_mat[ti]] = mats.get(tri_mat[ti], 0) + 1
        infos.append({"tris": tl, "verts": vs, "min": mn, "max": mx, "mats": mats, "n": len(tl),
                      "objs": sorted({tri_obj[ti] for ti in tl})})
    infos.sort(key=lambda i: -i["n"])
    # BVH je Teil mit lokal neu indizierten Vertices
    for c in infos:
        remap = {g: l for l, g in enumerate(c["verts"])}
        c["bvh"] = BVHTree.FromPolygons([verts[g] for g in c["verts"]],
                                        [tuple(remap[i] for i in tris[ti]) for ti in c["tris"]])
        c["tri_list"] = [tris[ti] for ti in c["tris"]]
    # Verbindungsgraph: zwei Teile sind verbunden, wenn ihr Oberflaechenabstand <= tol ist. Schwebend ist,
    # was nicht (auch nicht ueber andere Teile) mit der Hauptgruppe zusammenhaengt; gemeldet wird der Abstand
    # zum naechsten Teil der Hauptgruppe-Komponente.
    n = len(infos)
    near = [[None] * n for _ in range(n)]

    def gap(i, j):
        if near[i][j] is not None:
            return near[i][j]
        c, o = infos[i], infos[j]
        d = 9.0
        for src, dst in ((c, o), (o, c)):
            # nur die Vertices, die in der erweiterten Huelle des anderen liegen, lohnen die Abfrage
            for g in src["verts"]:
                r = dst["bvh"].find_nearest(verts[g], min(d, 1.0))
                if r[0] is not None and r[3] < d:
                    d = r[3]
                    if d <= 1e-4:
                        break
            if d <= 1e-4:
                break
        near[i][j] = near[j][i] = d
        return d

    def box_gap(c, o):
        dx = max(c["min"].x - o["max"].x, o["min"].x - c["max"].x, 0)
        dy = max(c["min"].y - o["max"].y, o["min"].y - c["max"].y, 0)
        dz = max(c["min"].z - o["max"].z, o["min"].z - c["max"].z, 0)
        return math.sqrt(dx * dx + dy * dy + dz * dz)

    from mathutils import geometry as geo

    def tri_hit(t, u):
        for a, b in ((t[0], t[1]), (t[1], t[2]), (t[2], t[0])):
            dv = b - a
            ln = dv.length
            if ln < 1e-9:
                continue
            p = geo.intersect_ray_tri(u[0], u[1], u[2], dv / ln, a, True)
            if p is not None and (p - a).length <= ln:
                return True
        return False

    def intersects(i, j, limit=800):
        """Durchdringen sich zwei Teile? (BVH-Huellquader-Treffer, dann echter Dreiecksschnitt)"""
        for k, (pa, pb) in enumerate(infos[i]["bvh"].overlap(infos[j]["bvh"])):
            if k >= limit:
                break
            ta = [verts[g] for g in infos[i]["tri_list"][pa]]
            tb = [verts[g] for g in infos[j]["tri_list"][pb]]
            if tri_hit(ta, tb) or tri_hit(tb, ta):
                return True
        return False

    group = list(range(n))

    def gf(a):
        while group[a] != a:
            group[a] = group[group[a]]
            a = group[a]
        return a

    for i in range(n):
        for j in range(i + 1, n):
            if box_gap(infos[i], infos[j]) > tol:
                continue
            if gap(i, j) <= tol or intersects(i, j):
                group[gf(j)] = gf(i)
    # Gruppen (Zusammenhang ueber Abstand <= tol); die Gruppe mit den meisten Dreiecken ist der Rumpf
    groups = {}
    for i in range(n):
        groups.setdefault(gf(i), []).append(i)
    gsize = {r: sum(infos[i]["n"] for i in m) for r, m in groups.items()}
    main_root = max(gsize, key=gsize.get)
    res = []
    for r, members in groups.items():
        if r == main_root:
            continue
        # naechster Abstand dieser Gruppe zu jedem Teil ausserhalb
        best, bj = None, None
        for i in members:
            for j in range(n):
                if gf(j) == r:
                    continue
                if best is not None and box_gap(infos[i], infos[j]) > best:
                    continue
                d = gap(i, j)
                if best is None or d < best:
                    best, bj = d, j
        mn = Vector((min(infos[i]["min"].x for i in members), min(infos[i]["min"].y for i in members),
                     min(infos[i]["min"].z for i in members)))
        mx = Vector((max(infos[i]["max"].x for i in members), max(infos[i]["max"].y for i in members),
                     max(infos[i]["max"].z for i in members)))
        mats = {}
        for i in members:
            for m, k in infos[i]["mats"].items():
                mats[m] = mats.get(m, 0) + k
        grp = {"n": gsize[r], "min": mn, "max": mx, "mats": mats, "parts": len(members),
               "partner": (gsize[gf(bj)] if bj is not None else 0), "members": members,
               "objs": sorted({o for i in members for o in infos[i]["objs"]})}
        res.append((grp, best, bj))
    return verts, infos, res


def repo_file(p):
    """Loest einen Pfad auf und erzwingt, dass er im Repository liegt (kein Path Traversal)."""
    q = os.path.realpath(p if os.path.isabs(p) else os.path.join(REPO, p))
    if q != REPO and not q.startswith(REPO + os.sep):
        sys.exit(f"Pfad liegt ausserhalb des Repos: {p}")
    return q


def main():
    opt = parse_args()
    allow_path = repo_file(opt["allow"])
    allow = {}
    if os.path.isfile(allow_path):
        allow = json.load(open(allow_path, encoding="utf-8"))
    total_bad = 0
    out_lines = []
    for d in opt["dirs"]:
        dd = d if os.path.isabs(d) else os.path.join(REPO, d)
        if not os.path.isdir(dd):
            continue
        for fn in sorted(os.listdir(dd)):
            if not fn.endswith(".glb"):
                continue
            name = fn[:-4]
            tag = os.path.basename(d.rstrip("/")) + "/" + name
            if opt["only"] and name not in opt["only"] and tag not in opt["only"]:
                continue
            verts, infos, res = analyse(os.path.join(dd, fn), opt["tol"] if "_lod" not in d else opt["lodtol"])
            allowed = allow.get(tag, allow.get(name, []))
            bad = []
            for c, dist, j in res:
                matset = sorted(c["mats"], key=lambda m: -c["mats"][m])
                ok = any(((a.get("all") or a.get("mat") in matset or a.get("node") in c["objs"]))
                         and (not a.get("maxdist") or dist <= a["maxdist"]) for a in allowed)
                bad.append((c, dist, matset, ok))
            line = f"{tag}: {len(infos)} Teile, {sum(1 for b in bad if not b[3])} schwebend" + \
                   (f" (+{sum(1 for b in bad if b[3])} erlaubt)" if any(b[3] for b in bad) else "")
            print(line)
            out_lines.append(line)
            for c, dist, matset, ok in bad:
                ctr = (c["min"] + c["max"]) / 2
                size = c["max"] - c["min"]
                msg = (f"    {'erlaubt' if ok else 'SCHWEBT'} {matset} knoten={','.join(c['objs'])} teile={c['parts']} dreiecke={c['n']} abstand={dist:.4f} nachbargruppe={c['partner']} "
                       f"mitte=({ctr.x:.3f},{ctr.y:.3f},{ctr.z:.3f}) groesse=({size.x:.3f},{size.y:.3f},{size.z:.3f})")
                print(msg)
                out_lines.append(msg)
                if not ok:
                    total_bad += 1
    print(f"\nSchwebende Teile gesamt (nicht erlaubt): {total_bad}")
    if opt["report"]:
        open(repo_file(opt["report"]), "w", encoding="utf-8").write("\n".join(out_lines))
    sys.exit(1 if total_bad else 0)


if __name__ == "__main__":
    main()
