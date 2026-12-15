#!/usr/bin/env python3
"""Vergleicht zwei GLB-Dateien inhaltlich - ohne Blender, nur Python-Standardbibliothek.

Hintergrund (docs/OFFENE-PUNKTE.md Abschnitt 6): Blender-Exporte sind nicht bit-reproduzierbar; ein erneuter Lauf kann einzelne
Bytes im BIN-Teil aendern (gemessen: 36 von 162 028 Bytes bei bandit_seat, JSON identisch). `git diff` auf die Binaerdatei sagt dann
nur "geaendert". Dieses Werkzeug zeigt, WAS sich geaendert hat:

  * JSON-Teil: Knoten-, Mesh-, Material- und Accessor-Struktur (Namen, Anzahlen, min/max) als Text-Diff,
  * BIN-Teil: je Accessor (POSITION, NORMAL, TEXCOORD_0, Indizes ...) die groesste Abweichung der Werte.

Abweichungen bis --tol (Standard 1e-5) gelten als Rundungsrauschen des Exports und werden als "gleich" gemeldet.

Aufruf:
    python3 tools/blender/glb_diff.py alt.glb neu.glb [--tol 1e-5]
    python3 tools/blender/glb_diff.py --git HEAD godot/assets/stations/bandit_seat.glb   # Arbeitsbaum gegen Git-Stand

Exitcode 0 = inhaltlich gleich (innerhalb der Toleranz), 1 = echte Aenderung, 2 = Aufruffehler.
"""

import json
import os
import re
import struct
import subprocess
import sys
import difflib

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
GIT_REV = re.compile(r"[A-Za-z0-9][A-Za-z0-9._/-]*")

COMP = {5120: ("b", 1), 5121: ("B", 1), 5122: ("h", 2), 5123: ("H", 2), 5125: ("I", 4), 5126: ("f", 4)}
NCOMP = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT2": 4, "MAT3": 9, "MAT4": 16}


def repo_path(spec):
    """Loest einen Pfad auf und erzwingt, dass er im Repository liegt (kein Path Traversal)."""
    p = os.path.realpath(spec if os.path.isabs(spec) else os.path.join(REPO, spec))
    if p != REPO and not p.startswith(REPO + os.sep):
        print(f"Pfad liegt ausserhalb des Repos: {spec}", file=sys.stderr)
        sys.exit(2)
    return p


def read_glb(data):
    magic, version, length = struct.unpack_from("<III", data, 0)
    if magic != 0x46546C67:
        raise ValueError("keine GLB-Datei")
    off, js, bin_ = 12, None, b""
    while off < len(data):
        clen, ctype = struct.unpack_from("<II", data, off)
        chunk = data[off + 8: off + 8 + clen]
        if ctype == 0x4E4F534A:
            js = json.loads(chunk.decode("utf-8"))
        elif ctype == 0x004E4942:
            bin_ = chunk
        off += 8 + clen
    return js, bin_


def accessor_values(js, bin_, i):
    a = js["accessors"][i]
    if "bufferView" not in a:
        return []
    bv = js["bufferViews"][a["bufferView"]]
    fmt, size = COMP[a["componentType"]]
    n = NCOMP[a["type"]]
    stride = bv.get("byteStride", size * n)
    base = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
    out = []
    for k in range(a["count"]):
        out.extend(struct.unpack_from("<" + fmt * n, bin_, base + k * stride))
    return out


def accessor_names(js):
    """Lesbarer Name je Accessor: mesh/primitiv/Attribut."""
    names = {}
    for mi, m in enumerate(js.get("meshes", [])):
        for pi, p in enumerate(m.get("primitives", [])):
            for attr, idx in p.get("attributes", {}).items():
                names[idx] = f"{m.get('name', mi)}[{pi}].{attr}"
            if "indices" in p:
                names[p["indices"]] = f"{m.get('name', mi)}[{pi}].indices"
    return names


def structure(js):
    """JSON ohne Pufferzeiger (byteOffset/byteLength verschieben sich mit), sortiert ausgegeben."""
    js = json.loads(json.dumps(js))
    for bv in js.get("bufferViews", []):
        bv.pop("byteOffset", None)
        bv.pop("byteLength", None)
    for b in js.get("buffers", []):
        b.pop("byteLength", None)
    for a in js.get("accessors", []):
        for k in ("min", "max"):
            if k in a:
                a[k] = [round(v, 4) for v in a[k]]
    js.get("asset", {}).pop("generator", None)
    return json.dumps(js, indent=1, sort_keys=True).splitlines()


def load(spec, git_rev):
    p = repo_path(spec)
    rel = os.path.relpath(p, REPO)
    if git_rev:
        if not GIT_REV.fullmatch(git_rev):
            print(f"Ungueltige Git-Revision: {git_rev}", file=sys.stderr)
            sys.exit(2)
        return subprocess.run(["git", "show", f"{git_rev}:{rel}"], check=True, capture_output=True).stdout
    with open(p, "rb") as f:
        return f.read()


def main(argv):
    tol, git_rev, files = 1e-5, None, []
    i = 0
    while i < len(argv):
        if argv[i] == "--tol":
            tol = float(argv[i + 1]); i += 2
        elif argv[i] == "--git":
            git_rev = argv[i + 1]; i += 2
        else:
            files.append(argv[i]); i += 1
    if git_rev and len(files) == 1:
        a_data, b_data, la, lb = load(files[0], git_rev), load(files[0], None), f"{git_rev}:{files[0]}", files[0]
    elif len(files) == 2 and not git_rev:
        a_data, b_data, la, lb = load(files[0], None), load(files[1], None), files[0], files[1]
    else:
        print(__doc__)
        return 2
    if a_data == b_data:
        print(f"bitgleich ({len(a_data)} Bytes)")
        return 0
    (ja, ba), (jb, bb) = read_glb(a_data), read_glb(b_data)
    changed = False
    sa, sb = structure(ja), structure(jb)
    if sa != sb:
        changed = True
        print("JSON-Struktur verschieden:")
        for line in difflib.unified_diff(sa, sb, la, lb, n=1, lineterm=""):
            print("  " + line)
    else:
        print("JSON-Struktur gleich")
    names = accessor_names(ja)
    if len(ja.get("accessors", [])) == len(jb.get("accessors", [])):
        worst = 0.0
        for k in range(len(ja["accessors"])):
            va, vb = accessor_values(ja, ba, k), accessor_values(jb, bb, k)
            name = names.get(k, f"accessor {k}")
            if len(va) != len(vb):
                changed = True
                print(f"  {name}: Anzahl {len(va)} -> {len(vb)}")
                continue
            d = max((abs(x - y) for x, y in zip(va, vb)), default=0.0)
            worst = max(worst, d)
            if d > tol:
                changed = True
                n = sum(1 for x, y in zip(va, vb) if abs(x - y) > tol)
                print(f"  {name}: {n} Werte weichen ab, groesste Abweichung {d:.6g}")
        print(f"Daten: groesste Abweichung aller Accessoren {worst:.3g} (Toleranz {tol:g})")
    else:
        changed = True
    print("ECHTE AENDERUNG" if changed else "inhaltlich gleich (nur Rundungsrauschen)")
    return 1 if changed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
