"""Baut die austauschbaren Waffenmodelle der Schiffe (je Waffenmodul eine Optik) und exportiert GLB + weapons.json.

Aufruf (aus dem Repo-Wurzelverzeichnis):
    blender --background --factory-startup --python tools/blender/build_weapons.py -- [--glbdir DIR]

Ausgaben:
    godot/assets/weapons/<key>.glb   ein Mesh je Waffe, Ursprung = Mitte der Sockelflaeche, Drehachse/oben = Godot +Y,
                                     Rohr in Ruhe nach Godot -Z (Bug), Massstab s = 1 (siehe unten)
    godot/assets/weapons/weapons.json  Muendung je Waffe im Modellraum, Zuordnung Waffenmodul -> Optik

Konvention: Die Rumpf-Modelle (ship_models.py) tragen nur noch den Sockel ("Turret_<slot>": Ring bzw. Kappe,
bei Raketenfeldern eine flache Platte, bei starren Bugwaffen ein kurzer Stumpf). Die Waffe selbst sitzt
zur Laufzeit als Kind des Turm-Nodes (Drehturm/PD), des Modellstamms (Raketenschacht, starre Waffe).
Alle Waffen sind fuer die Turmgroesse s = 1 gebaut (Sockelradius 0,78); die Stellung gibt in ships.json den
Massstab ("size" = s x Rumpfnormierung). Materialien wie bei den Schiffen (ShipPanel/HullDark/Light ...),
kein "Accent" (die Waffe wird nicht in der Besitzerfarbe umgefaerbt).
"""

import json
import math
import os
import sys

import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))

import importlib  # noqa: E402
import stationkit  # noqa: E402
import build_stations as bs  # noqa: E402
import ship_models  # noqa: E402

importlib.reload(stationkit)
importlib.reload(ship_models)

from ship_models import M, V  # noqa: E402
from stationkit import Builder  # noqa: E402

GLB_DIR = os.path.join(REPO, "godot", "assets", "weapons")

WEAPONS = {}   # key -> (fn, kind)


def weapon(key, kind):
    def deco(fn):
        WEAPONS[key] = (fn, kind)
        return fn
    return deco


HEX = [(-0.62, -0.7), (0.62, -0.7), (0.78, 0.15), (0.4, 0.62), (-0.4, 0.62), (-0.78, 0.15)]
ZB = 0.55   # Hoehe der Rohrachse ueber der Sockelflaeche (Mitte des Gehaeuses 0,3 .. 0,8)


def housing(b, k=1.0, mat="Steel"):
    """Sechskantgehaeuse auf dem Sockel (liegt auf z 0,3 .. 0,8 wie beim alten Turm)."""
    b.prism([(x * k, y * k) for x, y in HEX], 0.5, M(mat), loc=(0, 0, 0.55), top_scale=0.82)


def barrel(b, x, y0, length, r, mat="HullDark", z=ZB):
    a = V(x, y0, z)
    t = a + V(0, length, 0)
    b.strut(a, t, r, M(mat), seg=5)
    return t


def brake(b, tip, r, mat="HullDark"):
    b.cyl(r * 1.45, 0.2, M(mat), seg=5, loc=tip - V(0, 0.1, 0), rot=(-90, 0, 0))


# ---------------------------------------------------------------- Laser
@weapon("laser_s", "turret")
def laser_s(b):
    housing(b)
    b.box(0.9, 0.14, 0.05, M("HullDark"), loc=(0, -0.38, 0.81))
    t = barrel(b, 0, 0.45, 1.6, 0.09)
    brake(b, t, 0.09)
    b.sphere(0.07, M("Light"), seg=6, rings=4, loc=t + V(0, 0.03, 0))
    return [t]


@weapon("laser_s_mk2", "turret")
def laser_s_mk2(b):
    housing(b)
    b.box(0.9, 0.14, 0.05, M("HullDark"), loc=(0, -0.38, 0.81))
    b.box(0.5, 0.5, 0.1, M("HullDark"), loc=(0, 0.0, 0.84))             # Kondensatoraufsatz
    a = V(0, 0.45, ZB)
    t = a + V(0, 1.75, 0)
    b.strut(a, t, 0.1, M("HullDark"), seg=6)
    b.strut(a, a + V(0, 0.9, 0), 0.15, M("Steel"), seg=6)                # Kuehlmantel
    brake(b, t, 0.1)
    b.sphere(0.09, M("Light"), seg=6, rings=4, loc=t + V(0, 0.03, 0))
    b.box(0.07, 0.5, 0.05, M("LightRed"), loc=(0, 0.1, 0.87))
    return [t]


@weapon("laser_m", "turret")
def laser_m(b):
    housing(b, 1.12, "Steel")
    b.box(1.0, 0.16, 0.06, M("HullDark"), loc=(0, -0.45, 0.82))        # liegt auf dem Gehaeuse (Oberkante 0,8), schwebte vorher 0,02 darueber
    tips = []
    for o in (-0.27, 0.27):
        t = barrel(b, o, 0.45, 1.85, 0.11)
        brake(b, t, 0.11)
        b.sphere(0.075, M("Light"), seg=6, rings=4, loc=t + V(0, 0.03, 0))
        tips.append(t)
    b.box(0.34, 0.5, 0.08, M("HullDark"), loc=(0, 0.1, 0.83))
    return tips


@weapon("laser_l", "turret")
def laser_l(b):
    """Schwere Laserkanone: breiter Aufbau, zwei dicke Rohre mit Kuehlmantel, leuchtende Linse am Rohrende."""
    housing(b, 1.3, "Steel")
    b.cyl(1.0, 0.14, M("HullDark"), seg=10, loc=(0, 0, 0.37))            # Schutzring um den Aufsatz
    b.box(0.5, 0.9, 0.22, M("ShipArmor"), loc=(0, 0.1, 0.9))           # Aufsatz sitzt auf dem Gehaeuse (Oberkante 0,8); stand 0,09 darueber
    tips = []
    for o in (-0.3, 0.3):
        a = V(o, 0.35, ZB + 0.08)
        t = a + V(0, 2.4, 0)
        b.strut(a, t, 0.15, M("HullDark"), seg=6)
        b.strut(a, a + V(0, 1.3, 0), 0.2, M("Steel"), seg=6)
        b.cyl(0.19, 0.28, M("Steel"), seg=6, loc=t - V(0, 0.14, 0), rot=(-90, 0, 0))
        b.sphere(0.12, M("Light"), seg=6, rings=4, loc=t + V(0, 0.02, 0))
        tips.append(t)
    return tips


# ---------------------------------------------------------------- Massebeschleuniger
@weapon("massdriver_s", "turret")
def massdriver_s(b):
    b.prism([(x * 0.9, y * 0.9) for x, y in HEX], 0.46, M("HullDark"), loc=(0, 0, 0.53), top_scale=0.85)
    b.box(0.5, 0.9, 0.2, M("Steel"), loc=(0, -0.1, 0.84))                 # Magazinkasten
    a = V(0, 0.4, ZB)
    t = a + V(0, 2.3, 0)
    b.strut(a, t, 0.11, M("Steel"), seg=6)                                # langes Rohr
    for y in (0.7, 1.15, 1.6):
        b.cyl(0.19, 0.12, M("HullDark"), seg=6, loc=a + V(0, y, 0), rot=(-90, 0, 0))   # Spulenringe
    b.cyl(0.15, 0.3, M("HullDark"), seg=6, loc=t - V(0, 0.15, 0), rot=(-90, 0, 0))
    return [t]


@weapon("massdriver_s_mk2", "turret")
def massdriver_s_mk2(b):
    b.prism([(x * 1.0, y * 1.0) for x, y in HEX], 0.5, M("HullDark"), loc=(0, 0, 0.55), top_scale=0.85)
    b.box(0.7, 1.0, 0.24, M("Steel"), loc=(0, -0.1, 0.9))
    a = V(0, 0.4, ZB)
    t = a + V(0, 2.5, 0)
    for o in (-0.1, 0.1):                                                  # Zwillingsschienen
        b.strut(a + V(o, 0, 0), t + V(o, 0, 0), 0.07, M("Steel"), seg=5)
    for y in (0.6, 1.0, 1.4, 1.8):
        b.box(0.5, 0.1, 0.34, M("HullDark"), loc=a + V(0, y, 0))
    b.box(0.34, 0.3, 0.3, M("HullDark"), loc=t - V(0, 0.15, 0))
    b.sphere(0.07, M("Light"), seg=6, rings=4, loc=t + V(0, 0.02, 0))
    b.box(0.07, 0.5, 0.05, M("LightRed"), loc=(0, -0.1, 1.03))
    return [t]


# ---------------------------------------------------------------- Punktverteidigung
@weapon("pd", "pd")
def pd(b):
    b.sphere(0.42, M("Steel"), seg=6, rings=4, loc=(0, 0, 0.3), half=True)   # Kuppel auf dem Sockel
    p0 = V(0, 0.2, 0.55)
    t = p0 + V(0, 1.5, 0)
    b.strut(p0, t, 0.06, M("HullDark"), seg=4)
    b.box(0.14, 0.14, 0.1, M("LightRed"), loc=(0, -0.25, 0.6))
    return [t]


@weapon("pd_mk2", "pd")
def pd_mk2(b):
    b.sphere(0.45, M("Steel"), seg=6, rings=4, loc=(0, 0, 0.3), half=True)
    p0 = V(0, 0.2, 0.6)
    t = p0 + V(0, 1.7, 0)
    for o in (-0.09, 0.09):
        b.strut(p0 + V(o, 0, 0), t + V(o, 0, 0), 0.05, M("HullDark"), seg=4)
    b.box(0.3, 0.22, 0.1, M("HullDark"), loc=(0, 0.2, 0.62))
    b.box(0.14, 0.14, 0.1, M("Light"), loc=(0, -0.25, 0.62))
    return [t + V(0, 0, 0)]


# ---------------------------------------------------------------- Raketenwerfer (Schachtfeld 1 x 1, Austritt nach +Z)
def pod(b, accent_light="LightRed", mk2=False):
    b.box(1.0, 1.0, 0.12, M("Steel"), loc=(0, 0, 0.06))
    for i in (-1, 1):
        for j in (-1, 1):
            c = V(i * 0.25, j * 0.25, 0.12)
            b.box(0.4, 0.4, 0.04, M("HullDark"), loc=c)
            b.box(0.14, 0.14, 0.05, M(accent_light), loc=c + V(0, 0, 0.02))
    if mk2:
        b.box(0.08, 1.0, 0.04, M("HullDark"), loc=(0, 0, 0.14))
        b.box(1.0, 0.08, 0.04, M("HullDark"), loc=(0, 0, 0.14))


@weapon("missile_s", "missile")
def missile_s(b):
    pod(b)
    return [V(0, 0, 0.15)]


@weapon("missile_s_mk2", "missile")
def missile_s_mk2(b):
    pod(b, "Light", mk2=True)
    return [V(0, 0, 0.16)]


@weapon("missile_optical", "missile")
def missile_optical(b):
    pod(b)
    b.sphere(0.13, M("Glass"), seg=8, rings=4, loc=(0.0, -0.36, 0.14), half=True)     # Linse der optischen Lenkung
    b.sphere(0.06, M("Light"), seg=6, rings=4, loc=(0.0, -0.36, 0.2))
    return [V(0, 0, 0.15)]


@weapon("missile_radar", "missile")
def missile_radar(b):
    pod(b)
    b.dish(V(0.0, -0.36, 0.14), 0.2, M("ShipPanel"), rot=(-35, 0, 0), depth=0.35, seg=8)   # kleine Radarschuessel
    return [V(0, 0, 0.15)]


# ---------------------------------------------------------------- leere Stellung
@weapon("cap", "turret")
def cap(b):
    b.box(0.55, 0.55, 0.06, M("HullDark"), loc=(0, 0, 0.33))
    b.box(0.2, 0.2, 0.03, M("LightRed"), loc=(0, 0, 0.37))
    return [V(0, 0, 0.37)]



# ---------------------------------------------------------------- starre Bugwaffen (Laenge 2, Rohrachse = Ursprung)
# Fuer die Stellungen kind=gun (fest montiert, nicht drehbar): schlank, Rohr beginnt im Ursprung und zeigt nach +Y.
def gun_base(b, w=0.34, mat="Steel"):
    b.box(w, 0.7, w * 0.95, M(mat), loc=(0, 0.2, 0))


@weapon("gun_laser", "gun")
def gun_laser(b):
    gun_base(b)
    b.strut(V(0, 0, 0), V(0, 2.0, 0), 0.1, M("HullDark"), seg=5)
    b.cyl(0.16, 0.24, M("HullDark"), seg=5, loc=V(0, 1.88, 0), rot=(-90, 0, 0))
    b.sphere(0.085, M("Light"), seg=6, rings=4, loc=V(0, 2.0, 0))
    return [V(0, 2.0, 0)]


@weapon("gun_laser_mk2", "gun")
def gun_laser_mk2(b):
    gun_base(b, 0.38)
    b.strut(V(0, 0, 0), V(0, 2.0, 0), 0.11, M("HullDark"), seg=6)
    b.strut(V(0, 0.3, 0), V(0, 1.2, 0), 0.17, M("Steel"), seg=6)
    b.cyl(0.17, 0.24, M("HullDark"), seg=5, loc=V(0, 1.88, 0), rot=(-90, 0, 0))
    b.sphere(0.09, M("Light"), seg=6, rings=4, loc=V(0, 2.0, 0))
    b.box(0.06, 0.5, 0.05, M("LightRed"), loc=V(0, 0.2, 0.2))
    return [V(0, 2.0, 0)]


@weapon("gun_laser_m", "gun")
def gun_laser_m(b):
    gun_base(b, 0.46)
    for o in (-0.13, 0.13):
        b.strut(V(o, 0, 0), V(o, 2.0, 0), 0.085, M("HullDark"), seg=5)
        b.sphere(0.07, M("Light"), seg=6, rings=4, loc=V(o, 2.0, 0))
    b.cyl(0.26, 0.2, M("HullDark"), seg=6, loc=V(0, 1.9, 0), rot=(-90, 0, 0))
    return [V(0, 2.0, 0)]


@weapon("gun_massdriver", "gun")
def gun_massdriver(b):
    gun_base(b, 0.38, "HullDark")
    b.strut(V(0, 0, 0), V(0, 2.0, 0), 0.085, M("Steel"), seg=6)
    for y in (0.6, 1.0, 1.4):
        b.cyl(0.17, 0.1, M("HullDark"), seg=6, loc=V(0, y, 0), rot=(-90, 0, 0))
    b.cyl(0.13, 0.28, M("HullDark"), seg=6, loc=V(0, 1.88, 0), rot=(-90, 0, 0))
    return [V(0, 2.0, 0)]


@weapon("gun_massdriver_mk2", "gun")
def gun_massdriver_mk2(b):
    gun_base(b, 0.42, "HullDark")
    for o in (-0.07, 0.07):
        b.strut(V(o, 0, 0), V(o, 2.0, 0), 0.055, M("Steel"), seg=5)
    for y in (0.5, 0.85, 1.2, 1.55):
        b.box(0.34, 0.08, 0.26, M("HullDark"), loc=V(0, y, 0))
    b.box(0.26, 0.24, 0.22, M("HullDark"), loc=V(0, 1.9, 0))
    b.sphere(0.06, M("Light"), seg=6, rings=4, loc=V(0, 2.0, 0))
    return [V(0, 2.0, 0)]


# ---------------------------------------------------------------- Zuordnung Modul -> Optik
MODULES = {
    "weapon_laser_s": "laser_s",
    "weapon_laser_s_mk2": "laser_s_mk2",
    "weapon_laser_m": "laser_m",
    "weapon_laser_l": "laser_l",
    "weapon_massdriver_s": "massdriver_s",
    "weapon_massdriver_s_mk2": "massdriver_s_mk2",
    "missile_launcher_s": "missile_s",
    "missile_launcher_s_mk2": "missile_s_mk2",
    "missile_launcher_optical_s": "missile_optical",
    "missile_launcher_radar_s": "missile_radar",
    "point_defense_s": "pd",
    "point_defense_s_mk2": "pd_mk2",
}
# Schlanke Variante fuer starre Bugwaffen (Stellung kind=gun): Optik -> Optik
GUN = {"laser_s": "gun_laser", "laser_s_mk2": "gun_laser_mk2", "laser_m": "gun_laser_m", "laser_l": "gun_laser_m",
       "massdriver_s": "gun_massdriver", "massdriver_s_mk2": "gun_massdriver_mk2"}
# Ersatzoptik je Stellungsart, wenn ein Modul (z. B. in einem Mod) nicht in MODULES steht
FALLBACK = {"turret": "laser_s", "gun": "gun_laser", "missile": "missile_s"}


def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = GLB_DIR
    if "--glbdir" in a:
        p = os.path.realpath(os.path.join(REPO, a[a.index("--glbdir") + 1]))
        if p != REPO and not p.startswith(REPO + os.sep):
            sys.exit(f"--glbdir liegt ausserhalb des Repos: {a[a.index('--glbdir') + 1]}")
        out = p
    return out


def gd(v):
    """Blender (x, y, z) -> Godot (x, z, -y)."""
    return [round(v.x, 4), round(v.z, 4), round(-v.y, 4)]


def main():
    out = args()
    os.makedirs(out, exist_ok=True)
    info = {}
    for key, (fn, kind) in WEAPONS.items():
        bs.reset()
        bs.setup_scene()
        b = Builder(key)
        tips = fn(b)
        ob = b.finish(normalize="none", attach=False)
        ob.name = key
        bpy.context.scene.collection.objects.link(ob)
        glb = os.path.join(out, key + ".glb")
        bs.export_glb(ob, glb)
        mid = sum(tips, V(0, 0, 0)) / len(tips)
        tris = stationkit.tri_count(ob)
        info[key] = {"file": key + ".glb", "kind": kind, "muzzle": gd(mid), "dir": [0.0, 1.0, 0.0] if kind == "missile" else [0.0, 0.0, -1.0]}
        print(f"{key:18s} {kind:7s} tris={tris:4d} glb={os.path.getsize(glb) / 1024:5.1f} KiB muzzle={info[key]['muzzle']}")
    meta = {
        "about": "Austauschbare Waffenoptiken (tools/blender/build_weapons.py). Ursprung = Sockelmitte, oben = +Y, Rohr nach -Z; "
                 "Massstab s = 1 entspricht Turmgroesse 1. 'muzzle' = Muendung im Raum der Waffe (mal Stellungsmassstab). "
                 "'modules' ordnet Waffenmodule ihrer Optik zu, 'fallback' je Stellungsart, 'empty' = Abdeckung bei leerem Slot.",
        "weapons": info,
        "gunVariants": GUN,
        "modules": MODULES,
        "fallback": FALLBACK,
        "empty": "cap",
    }
    with open(os.path.join(out, "weapons.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
        f.write("\n")


if __name__ == "__main__":
    main()
