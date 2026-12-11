"""Prueft, ob die Triebwerksgeometrie (Material "Engine") jedes Schiffs spiegelgleich zur Mittelebene x=0 ist.

Je zusammenhaengender Engine-Insel wird der Schwerpunkt gebildet; jede nicht mittige Insel braucht ein
Spiegelbild (-x, y, z) mit gleicher Flaechenzahl.

Aufruf (Repo-Wurzel):
    blender -b --factory-startup --python tools/blender/verify_engine_symmetry.py -- [--only k1,k2]
Exit-Code 1, wenn ein Schiff auffaellt.
"""
import os
import sys

import bmesh

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import build_stations as bs  # noqa: E402
import ship_models  # noqa: E402

TOL = 0.012  # Modelleinheiten (Laenge 2)


def islands(bm, mi):
    seen, out = set(), []
    for f in bm.faces:
        if f.material_index != mi or f in seen:
            continue
        stack, comp = [f], []
        seen.add(f)
        while stack:
            g = stack.pop()
            comp.append(g)
            for v in g.verts:
                for h in v.link_faces:
                    if h.material_index == mi and h not in seen:
                        seen.add(h)
                        stack.append(h)
        out.append(comp)
    return out


def check(key):
    bs.reset()
    ob = ship_models.build(key)
    me = ob.data
    names = [m.name if m else "" for m in me.materials]
    mis = [i for i, n in enumerate(names) if n.split(".")[0] == "Engine"]
    if not mis:
        return []
    bm = bmesh.new()
    bm.from_mesh(me)
    cs = []
    for mi in mis:
        for comp in islands(bm, mi):
            vs = {v for f in comp for v in f.verts}
            n = len(vs)
            cs.append(((sum(v.co.x for v in vs) / n, sum(v.co.y for v in vs) / n, sum(v.co.z for v in vs) / n),
                       len(comp)))
    bad, used = [], set()
    for i, (c, n) in enumerate(cs):
        if i in used or abs(c[0]) < TOL:
            continue
        used.add(i)
        j = next((j for j, (d, m) in enumerate(cs) if j not in used and m == n and abs(d[0] + c[0]) < TOL
                  and abs(d[1] - c[1]) < TOL and abs(d[2] - c[2]) < TOL), None)
        if j is None:
            opp = [d for k, (d, m) in enumerate(cs) if k not in used and d[0] * c[0] < 0]
            near = min(opp, key=lambda d: abs(d[0] + c[0]) + abs(d[1] - c[1]) + abs(d[2] - c[2])) if opp else None
            bad.append("Insel x=%.3f y=%.3f z=%.3f (%d Flaechen) ohne Spiegelbild; naechste Gegenseite: %s"
                       % (c[0], c[1], c[2], n, tuple(round(t, 3) for t in near) if near else None))
        else:
            used.add(j)
    return bad


def main():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    only = a[a.index("--only") + 1].split(",") if "--only" in a else None
    fails = 0
    for key in ship_models.SHIPS:
        if only and key not in only:
            continue
        bad = check(key)
        print("%-16s %s" % (key, "OK" if not bad else "ASYMMETRISCH"))
        for m in bad:
            print("    " + m)
        fails += bool(bad)
    print("auffaellig: %d" % fails)
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
