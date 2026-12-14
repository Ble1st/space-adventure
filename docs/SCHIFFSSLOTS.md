# Schiffsslots, Treibstoff, Sprungantrieb, Tarnfeld, Dienste (Planung; Sprungantrieb und Tarnfeld umgesetzt)

**Status: reine Planung, nichts davon ist umgesetzt.** Ergänzt [SCHIFFE.md](SCHIFFE.md) (Klassen, Modelle, Multirole). Alle Zahlen sind Startwerte zum Tunen mit `tools/SpaceSim.Balance`.

**Zurückgestellt (nur Referenz und Planung, nicht im ersten Modulsatz):** Sprungantrieb (Abschnitt 4), Tarnfeld (Abschnitt 6), Besatzung und Lebenserhaltung für Schiffe (Abschnitt 11). Die Kolonie verbraucht Lebenserhaltung weiter, Schiffe tun es vorerst nicht.

## 1. Was Slots sind

Ein Schiff besteht aus einer **Klasse** (Rumpf, Größe, Basismasse) mit einer festen Liste von **Slots**. In jeden Slot passt genau ein **Modul** einer bestimmten Art. Die Module bestimmen alle Werte des Schiffs. Dadurch sind Rolle und Leistung eine Frage der Ausrüstung und nicht des Schiffstyps.

- **Art:** Was in den Slot passt (Reaktor, Antrieb, Schild, Panzerung, Waffe, Werkzeug, Fracht, Utility).
- **Größe:** S, M, L, XL (Kapitalschiffe). Ein Modul passt, wenn seine Art stimmt und seine Größe höchstens der Slotgröße entspricht.
- **Pflichtslots:** Reaktor und Antrieb. Ohne sie ist der Fit ungültig.
- **Stufe (Tier):** Mk1 bis Mk3 (später mehr). Höhere Stufen verlangen seltenere Erze.
- **Leistungsbilanz:** Die Dauerlast aller Module (`powerDraw`) darf die Reaktorleistung (`powerOutput`) nicht übersteigen. Kurzzeitige Spitzen (`peakDraw`, zum Beispiel Waffen) darf eine **Speicherbank** abdecken. Die Prüfung findet beim Einbauen statt, nicht pro Tick (NPC-Schiffe haben außerhalb des Spielersektors ohnehin keine Physik).

### Leistung und Energie (entschieden)

Zwei Begriffe, die nicht vermischt werden:

| Begriff | Schlüssel | Wo | Bedeutung |
|---|---|---|---|
| **Leistung** | `power` (`powerOutput`, `powerDraw`, `peakDraw`) | **Schiffe** | was der Reaktor bereitstellt und die Module ziehen; Einheit „Leistung“ |
| **Energie** | `energy` | **Stationen und Produktion** | die Ware, die Kraftwerke herstellen und Fabriken verbrauchen |

Energie (die Ware) ist weder Schiffstreibstoff noch Schiffsleistung. Reaktoren stellen Leistung bereit, ohne die Ware `energy` oder Treibstoff zu verbrauchen.

**Speicherbank (neues Modul, Slotart `storage`):** Sie puffert Leistung. Sie hat eine Kapazität (`powerStorage`) und lädt sich aus dem Überschuss des Reaktors auf. Module mit Spitzenlast (Waffen, später Sprungantrieb und Tarnfeld) dürfen die Dauerleistung kurzzeitig überschreiten, solange die Bank reicht. Für NPC-Schiffe genügt die statische Prüfung beim Einbau (`Spitzenlast − Reaktorüberschuss` über Dauer ≤ Kapazität). Eine dynamische Ladung gibt es höchstens in der Ansicht des Spielers.

### Slotarten

| Art | Zweck | Beispiele | Wirkung |
|---|---|---|---|
| `reactor` | Leistung | Fusionsreaktor Mk1–3 | liefert Dauerleistung (`powerOutput`) |
| `storage` | Speicher | Speicherbank Mk1–3 | puffert Leistung (`powerStorage`), deckt Spitzen |
| `engine` | Antrieb | Chemischer, Ionen-, Hybridantrieb | Schub, Treibstoffart und -verbrauch |
| `shield` | Schild | Schildgenerator | Kapazität, Regeneration |
| `armor` | Panzerung | Plattierung, Titanpanzer | Hülle, aber Masse |
| `weapon` | Waffen | Geschütz, Rakete (später) | Schaden, Leistungsbedarf |
| `tool` | Werkzeug | Mining-Laser I/II, Traktor, Spaltlaser, Bauausleger | Fähigkeit und Leistung |
| `cargo` | Fracht | Frachtmodul, Tank, Flüssigtank | Laderaum, Frachttyp, Treibstofftank |
| `utility` | Sonstiges | Sensor; später Sprungantrieb, Tarnfeld | Sonderfunktionen |

Sprungantrieb und Tarnfeld (beide zurückgestellt) sitzen bewusst im selben Slottyp `utility`: Wer beides will, braucht zwei Slots und genug Leistung. Das ist die Entscheidung, die Vielseitigkeit kostet (Abschnitt 6).

### Fähigkeiten aus Modulen

`Capability` (Flags) wächst auf: `Cargo`, `Mining`, `Combat`, `Construction`, `Salvage`, **`Jump`**, **`Stealth`** (`Research` ist als Schiffsfähigkeit gestrichen, Forschung gehört dem Akteur). Ein Modul trägt sie über `grants` ein; das Schiff hat die Vereinigung aller.

## 2. Datenformat (JSON)

Fünf Abschnitte in `default-world.json`, die aufeinander verweisen: `slotTypes` und `modules` sind unabhängig, `shipClasses` verweisen darauf, `shipModels` auf Klassen.

```json
"slotTypes": [
  { "key": "reactor", "name": "Reaktor",   "required": 1 },
  { "key": "storage", "name": "Speicher" },
  { "key": "engine",  "name": "Antrieb",   "required": 1 },
  { "key": "shield",  "name": "Schild" },
  { "key": "tool",    "name": "Werkzeug" },
  { "key": "cargo",   "name": "Fracht" },
  { "key": "utility", "name": "Utility" }
],
"modules": [
  { "key": "reactor_mk1", "slot": "reactor", "size": "S", "tier": 1,
    "stats": { "powerOutput": 10 }, "mass": 4,
    "cost": { "steel": 4, "electronics": 2 }, "upkeep": 0.2 },
  { "key": "chem_engine_s", "slot": "engine", "size": "S", "tier": 1,
    "stats": { "thrust": 40, "fuelUse": 1.0 }, "powerDraw": 3, "mass": 3,
    "fuel": [ { "good": "propellant", "efficiency": 1.0 } ],
    "cost": { "steel": 3, "electronics": 1 } },
  { "key": "mining_laser_1", "slot": "tool", "size": "S", "tier": 1,
    "grants": ["Mining"], "stats": { "chunkChanceMult": 1.0, "chunkSizeMult": 1.0 },
    "powerDraw": 2, "mass": 1, "cost": { "electronics": 2, "copper": 2 } },
  { "key": "power_bank_s", "slot": "storage", "size": "S", "tier": 1,
    "stats": { "powerStorage": 20 }, "mass": 2,
    "cost": { "steel": 2, "electronics": 2, "copper": 2 } },
  { "key": "cargo_s", "slot": "cargo", "size": "S", "tier": 1,
    "holds": "solid", "stats": { "capacity": 30 }, "mass": 2, "cost": { "steel": 2 } },
  { "key": "canister_bay_s", "slot": "cargo", "size": "S", "tier": 1,
    "holds": "liquid", "stats": { "capacity": 30 }, "mass": 3, "cost": { "steel": 2, "titanium": 1 } },
  { "key": "universal_bay_s", "slot": "cargo", "size": "S", "tier": 1,
    "holds": "any", "stats": { "capacity": 20 }, "mass": 3, "cost": { "steel": 3, "titanium": 1 } },
  // Zurückgestellt (nur Referenz): Sprungantrieb und Tarnfeld stehen nicht im ersten Modulsatz.
  { "key": "jump_drive_s", "slot": "utility", "size": "S", "tier": 1,
    "grants": ["Jump"], "stats": { "jumpRange": 1500, "chargeTicks": 120, "cooldownTicks": 600, "jumpFuel": 6 },
    "powerDraw": 6, "mass": 5, "cost": { "electronics": 4, "platinum": 2, "fuel_cells": 2 } },
  { "key": "cloak_s", "slot": "utility", "size": "S", "tier": 1,
    "grants": ["Stealth"], "stats": { "stealth": 1.0 }, "powerDraw": 5, "mass": 2,
    "cost": { "electronics": 3, "wafers": 4, "platinum": 1 } }
],
"shipClasses": [
  { "key": "skiff", "name": "Skiff", "size": "S", "baseHull": 60, "baseMass": 10,
    "slots": [ { "type": "reactor", "size": "S" }, { "type": "engine", "size": "S" },
               { "type": "tool", "size": "S", "facing": "bow", "arc": 40 },
               { "type": "cargo", "size": "S" }, { "type": "utility", "size": "S" } ],
    "kit": "ship_kit_light" }
],
"shipModels": [
  { "key": "prospector", "class": "skiff", "name": "Prospector",
    "fit": ["reactor_mk1", "chem_engine_s", "mining_laser_1", "cargo_s", null],
    "extraCost": {} }
]
```

- **Slots der Klasse** stehen in fester Reihenfolge, `fit` füllt sie per Index. `null` ist ein leerer Slot.
- **Feuerwinkel (entschieden):** Waffen- und Werkzeug-Slots (`weapon`, `tool`) haben eine Ausrichtung `facing` (`bow` Bug, `port` Backbord, `starboard` Steuerbord, `stern` Heck) und einen halben Öffnungswinkel `arc` in Grad. Ein Modul darf den Winkel einengen (`arcMax`). Ein Ziel ist **im Feuerwinkel**, wenn der Winkel zwischen Schiffsausrichtung plus `facing` und Zielrichtung höchstens `arc` beträgt. Die Oberfläche zeigt je Schacht eine Taste mit Winkelsymbol und Zustand (im Winkel, außerhalb mit Drehhinweis, lädt nach, kein Ziel); „Alle Feuer“ löst nur bereite Waffen im Winkel aus (siehe [UI.md](UI.md)). Die Winkelprüfung ist reine Geometrie im Core (`FireArc.Contains`) und wird für NPC-Schüsse mit derselben Regel verwendet.
- **Gespeichert** wird pro Schiff `ModelKey`, die **Slotliste** und `Fit`. Alles andere (Tempo, Schild, Fähigkeiten, Unterhalt) wird beim Laden aus Klasse und Fit berechnet (`ShipStats`, reiner Core-Code, gut testbar).
- **Slotliste pro Schiff:** Sie ist nicht nur die der Klasse, weil einzelne Schiffe Bonusslots oder größere Slots haben können (Abschnitt 8). Ohne Abweichung entspricht sie der Klasse.
- **Prüfungen:** `WorldBuilder` validiert unbekannte Keys, falsche Slotart, zu große Module und die Leistungsbilanz und wirft `WorldFormatException` mit dem Namen des Modells. `ContentTests` stellen sicher, dass jedes Modell baubar ist, also seine Kosten aus der Erzkette herstellbar sind.
- **Save:** `Fit` und Slotliste gehören in `SaveGame` (v4), `UniverseSerializer` und `UniverseHash`.

### Abgeleitete Werte

| Wert | Berechnung |
|---|---|
| Leistungsbilanz | Summe `powerOutput` ≥ Summe `powerDraw`; Spitzenlast nur mit ausreichender Speicherbank (`powerStorage`); sonst Fit ungültig |
| Tempo | Schub ÷ Gesamtmasse (Klasse + Module + Fracht), begrenzt |
| Hülle | `baseHull` + Panzerung |
| Schild | Kapazität und Regeneration des Schildmoduls |
| Laderaum | Summe der Frachtmodule |
| Spritverbrauch | `fuelUse` × Masse × Strecke ÷ `efficiency` (ersetzt die pauschale Abbuchung in `Travel.Start`) |
| Laserleistung | `chunkChanceMult`, `chunkSizeMult`: stärkerer Laser = bessere Ertragschance und mehr Erz |
| Unterhalt | Summe `upkeep` der Module; höhere Stufen kosten mehr (`UpkeepSystem`) |
| Fähigkeiten | Vereinigung aller `grants` |

### Warenform und Kanister (entschieden)

Jede Ware in `goods` bekommt eine **Form** (`form`): `solid` (fest) oder `liquid` (Flüssigstoff). Gase werden verdichtet und zählen als `liquid`.

| Form | Waren (Start) |
|---|---|
| `liquid` | `water`, `hydrogen`, `propellant`; später `ion_gas`, `fusion_fuel` |
| `solid` | alle übrigen (Erze, Eis, Metalle, Komponenten, Güter, Bausätze, Module) |

- **Flüssigstoffe reisen in Kanistern:** Ein Frachtmodul hat `holds`: `solid`, `liquid` oder `any`. Das **Standardfrachtmodul** fasst nur feste Waren, der **Kanisterraum** (`canister_bay`) nur Flüssigstoffe, der **Universalraum** beides, aber mit geringerer Kapazität (etwa 70 %). Kanister sind Teil des Moduls, keine eigene Ware (ein Pfandsystem mit Leerkanistern wäre zu aufwendig).
- **Der Treibstofftank** (Antriebsgruppe) ist vom Laderaum getrennt. Treibstoff als Handelsware (`propellant`) dagegen liegt im Kanisterraum.
- **Tanker:** eine Klasse mit viel Kanisterkapazität, zum Beispiel für Wasser, Wasserstoff und Treibstoff.
- **Migration:** Bestehende Schiffe bekommen ein Universalraum-Modul mit 100 % Kapazität, damit sich beim Laden nichts ändert. Neue Modelle nutzen die getrennten Räume.
- **Gefahrgut** (`hazard`) ist ein späterer, eigener Marker und noch nicht Teil dieser Entscheidung.
- **Content-Test:** Jede Ware hat eine Form, und jedes Modell kann seine Ware tragen oder weiß, dass es sie nicht kann.

### Module sind Waren, drei Modulfabriken (entschieden)

Ein **Slot** ist der Platz am Schiff, ein **Modul** (Schiffsbauteil) steckt darin, zum Beispiel Laser oder Triebwerk. Jedes Modul bekommt automatisch eine **Ware** gleichen Schlüssels (mit Volumen) in `goods`. Das `cost`-Feld des Moduls wird das **Rezept** der Fabrik. Das Lager einer Station verkauft Module, der Ausrüster baut sie ein.

Statt einer Fabrik für alles oder einer Fabrik je Bauteil gibt es **drei Fabriken nach Fachgebiet**:

| Fabrik | Stellt her | Zutaten (Schwerpunkt) |
|---|---|---|
| **Antriebs- und Reaktorwerk** | Reaktoren, Speicherbänke, Triebwerke, Treibstofftanks, Frachtmodule | Stahl, Titan, Brennstoffzellen |
| **Waffen- und Schildwerk** | Geschütze, Schilde, Panzerung | Platin, Wafer, Titan, Hüllenplatten |
| **Systemwerk** | Laser, Traktor, Sensoren, Automatisierung; später Sprungantrieb und Tarnfeld | Elektronik, Wafer |

- **Stufe nach Stationsgröße:** Eine kleine Fabrik stellt Mk1 her, eine mittlere Mk2, ein Hub Mk3. Das spart Typen und macht Größe zu einer Entscheidung.
- **Warum nicht eine einzige Fabrik:** Sie wäre ein Totalausfall-Punkt, bräuchte alle Zutaten zugleich und würde die Ketten nivellieren.
- **Warum nicht eine pro Bauteil:** 20 und mehr Stationstypen wären zu viel Pflege und würden die Wirtschaft zerstückeln.
- **Erster Modulsatz:** Reaktor, Triebwerke, Tank, Laser, Traktor, Frachtmodul, Schild, Panzerung. Sprungantrieb und Tarnfeld kamen später ins Systemwerk (Abschnitte 4 und 6).

## 3. Treibstoff (entschieden)

Treibstoff ist eine eigene Ware mit eigenem Tank, **für alle Schiffe** (Spieler und NPCs, gleiche Regeln). **Wasserstoff, Wasser, Energie und Brennstoffzellen sind kein Schiffstreibstoff.** Wasserstoff ist nur Rohstoff für die Treibstoffherstellung; Brennstoffzellen bleiben ein Bauteil für Bausätze und Module. NPCs tanken beim Reiseantritt automatisch an der besten erreichbaren Station mit passendem Treibstoff. Die Routenbewertung bezieht Treibstoffkosten und -verfügbarkeit mit ein.

| Treibstoff | Herkunft | Antrieb | Eigenschaft |
|---|---|---|---|
| **Treibstoff** (`propellant`) | Treibstoffraffinerie: Wasserstoff + Energie → Treibstoff | chemisch | billig, viel Verbrauch, Standard für Skiffs und Frachter |
| **Ionengas** (`ion_gas`) | Gasernte-Plattform (Edelgas aus Nebel oder Gasriesen), Gasraffinerie | Ionenantrieb | sparsam, geringer Schub, für lange Strecken |
| **Fusionsbrennstoff** (`fusion_fuel`) | Anreicherung: Eis + Energie + Platin als Katalysator | Fusion | sehr hohe Reichweite, nur große Schiffe |

Neue Stationen dafür (Startwerte, siehe STATIONEN.md):

| Station | Rezept (Start) |
|---|---|
| Treibstoffraffinerie | 3 Wasserstoff + 1 Energie → 4 Treibstoff |
| Gasernte-Plattform | liefert die neue Rohware `gas` |
| Gasraffinerie | 2 Gas + 1 Energie → 1 Ionengas |
| Anreicherungsanlage | 4 Eis + 2 Energie + 1 Platin → 1 Fusionsbrennstoff |

- Der Antrieb nennt seine zulässigen Treibstoffe mit `efficiency`; ein Mehrstoffantrieb nutzt zuerst, was an Bord ist.
- Das Schiff führt `Fuel` als Menge je Treibstoffware, **getrennt vom Laderaum**; die Tankgröße kommt aus einem Tankmodul oder der Klasse.
- **Reaktoren verbrauchen keinen Treibstoff**, sie haben nur eine Leistungsbilanz (hält das System klein). Ein Betriebsstoff für Kapitalreaktoren ist später möglich.
- **Start:** `propellant` allein reicht für die ersten Modelle; Ionengas und Fusionsbrennstoff kommen mit der Gasernte und der Kapitalklasse.
- **Gate-Sprünge sind treibstofffrei**, nur die Strecke im Sektor kostet Treibstoff. Sonst bleiben Schiffe in Sektoren ohne Tankstelle hängen.
- **Liegenbleiber:** Notlösungen sind Rückflug auf Reserve, Schleppdienst und Notkauf zum Aufpreis (Henne-Ei-Logik wie beim Notbau).
- **Wirtschaft:** Wasserstoff konkurriert weiter mit dem Kraftwerk, aber nur über die Verarbeitungsstufe, was die Nachfrage dämpft. Trotzdem vor der Umsetzung mit `tools/SpaceSim.Balance` prüfen, ob die Energieversorgung der Startwelt leidet.

## 4. Sprungantrieb (umgesetzt)

Der Sprungantrieb ist ein Utility-Modul (Fähigkeit `Jump`), mit dem ein Schiff **ohne Gate** in einen anderen Sektor springt. Umgesetzt in `SpaceSim.Core/Flight/JumpDrive.cs` (Regel), `Simulation/JumpCloakSystem.cs` (je Tick im Kampfmodul), Ansicht in `godot/scripts/Main.JumpCloak.cs`; Tests `tests/SpaceSim.Tests/SprungTarnTests.cs`, Selbsttest-Stufe 130.

### Entscheidungen

- **Reichweite in Gate-Hops, nicht auf der Sternenkarte.** Gezählt wird über das ganze Tornetz, **auch über geschlossene, gesperrte und zerstörte Tore** (der Antrieb braucht das Tor nicht, nur die Nachbarschaft). `Sector.MapPosition` bleibt reine Darstellung (kein Hash, keine Spielstandsprüfung). Grund: robust, ohne neue Spieldaten, und die Karte bleibt frei gestaltbar. Modul `jump_drive_s` „Sprungantrieb“: Reichweite 2 Hops.
- **Aufladen** `jumpCharge` (60 Ticks = 15 s) ohne Bewegung (höchstens `jumpMoveTolerance` 4 m vom Ladepunkt), dann der Sprung; danach **Abklingzeit** `jumpCooldown` (1200 Ticks = 5 min). Laden kostet `jumpDraw` (2) Leistung aus dem Reaktorüberschuss (die Dauerlast steigt, Schild/Bank/Antrieb bekommen weniger); ohne genug Überschuss lässt sich nicht laden.
- **Treibstoff nur mit Schalter:** `jumpFuel` (20) wird nur bei `fuelActive` verbraucht; in der Standardwelt (Treibstoff aus) kostet der Sprung nur Zeit und Leistung.
- **Massenschatten** (die Hindernisse der Welt): kein Laden und keine Ankunft näher als 60 an der Hülle einer Station, 60 an einem Gate oder 25 an der Oberfläche eines Felsens ab Radius 6 (Regeln `jumpShadowStation`, `jumpShadowGate`, `jumpShadowRock`, `jumpShadowRockRadius`).
- **Ankunft** deterministisch ohne Zufall (kein `Universe.Rng`, kein `System.Random`): Ring mit 0,7 × Sektorausdehnung um die Mitte (`jumpArrivalRing`), Startrichtung zum Tor, das zum Herkunftssektor führt (sonst aus Schiffs- und Sektor-Ids), dann 16 Richtungen und vier Ringgrößen — die erste Stelle ohne Massenschatten. Die Ansicht gibt danach 2,5 s Schonfrist wie nach einem Gate-Sprung.
- **Politik wie am Gate, aber ohne Gate:** Ausreise aus dem Startsektor und Einreise in den Zielsektor werden mit den vollen Sperrstufen geprüft (`GateAccess.EvaluateJump`; **keine Hauptroute-Ausnahme** — die gilt nur am Gate). Abriegelung (Ausreise Stufe 5) und gesperrte Einreise **weisen den Sprung ab** (kein Schlupfloch durch die Hintertür); Zoll wird beim Sprung gezahlt (sonst Zollflucht wie am Gate), Schmuggelware an der Ankunft ist **Schmuggel** (Fahndung, Lagekarte). Einziger Weg durch eine Sperre: ein **Tarnfeld stärker als die Sprung-Sensoren** (`jumpSensorStrength` 2, „Sprungspur“) — die Sperre ist rechtlich, also undicht, wie am Gate mit dem `DetectionCheck`. Geprüft wird beim Start (Ablehnung ohne Verbrechen) und noch einmal beim Sprung (dann mit Meldung des Verbrechens).
- **Abbruch** des Ladens: Schiff bewegt, angedockt, unterwegs, Torsprung, Gefechtsbeginn, Treffer, Massenschatten, Modul ausgefallen, Leistung fehlt, Schiffswechsel, erneutes Tippen auf „Sprung“.
- **Nur der Spieler** nutzt den Antrieb (die KI nicht): keine NPC-Fahrplanabschnitte, kein `JumpLeg`, keine Routensuche mit Sprungkanten. Die Regeln selbst ändern die NPC-Welt nicht; nur die neuen Modulwaren, Systemwerk-Rezepte und Werftregale verschieben ihren Lauf (ohne diesen Inhalt ist der Referenz-Hash gleich, Test `NpcWelt_OhneDenInhalt_Referenzhash`). Schmuggler/Piraten mit Sprungantrieb sind ein späterer Schritt. **Überholt:** Schmuggler springen seit Ausbaupunkt 5 (`SmugglerSystem`), und seit „KI springt“ (FORSCHUNG.md, Regel `aiJumpDrives`) springen auch Kriegsschiffe, Polizei und Piraten mit erforschtem oder eingebautem Sprungantrieb; Wirtschaftsschiffe fliegen weiter durch Tore. Das Tarnfeld nutzen nur Spieler und Schmuggler.
- **Herstellung:** Modulware, gebaut im Systemwerk (Stufe 2; Elektronik 3, Wafer 2, Platin 2, Brennstoffzellen 2), Werftregal [1, 1]. **Keine Forschungssperre:** eine Freischaltung in „Fusionstechnik Mk3“ hätte die eingefrorene Migrationskette (v15 → v16 ergänzt die Projekte aus der Standardwelt) verändert; mit eingeschalteter Forschung ist der Antrieb frei.
- **Sprungsperre** (Sperrfeld von Stationen/Toren) ist **nicht** gebaut: der Massenschatten deckt die Nähe zu Stationen und Toren schon ab.

### Bedienung

Schacht „Sprung“ im Daumenbogen (eigene Gruppe): „Ziel wählen“ öffnet die Sternenkarte im Sprungmodus (erreichbare Sektoren cyan umrandet), ein Tipp auf einen davon startet das Laden (Regler auf STOPP, Autopilot und Auto-Mining aus). Die Taste zeigt „lädt n %“ bzw. „kühlt m:ss“ oder den Grund („Massenschatten“, „Leistung fehlt“); ein Tipp während des Ladens bricht ab. Ladeleuchten (Kugel und Ring) wachsen mit dem Fortschritt, die Ankunft blitzt. Der Zeitraffer läuft auch beim Laden (Simulationsticks).

### Spielstand

Additiv (v17 bleibt): `ShipSave.JumpTarget`, `JumpCharge`, `JumpFrom`, `JumpCooldownUntil`; gehasht nur wenn gesetzt.

## 5. Geschlossene Jumpgates

Heute hat `Gate` nur `Open` (Standard `true`); `FindRoute` ignoriert geschlossene Gates, aber nichts schaltet sie. Das Fraktionsverhalten ist noch nicht gebaut. Geplant ist ein Zugangsmodell statt eines Schalters:

| Zustand | Bedeutung | Wer löst aus |
|---|---|---|
| `Open` | frei | Standard |
| `Closed` | für alle gesperrt (Wartung, Quarantäne, Blockade) | Fraktion, Ereignis |
| `Restricted` | je Fraktion: erlaubt, Zoll oder gesperrt | Fraktionspolitik |
| `Destroyed` | dauerhaft kaputt, Wiederaufbau nötig | Kampf, später Bauschiff |

- **Zustände sind physisch, Sperrstufen rechtlich:** Die Zustände dieser Tabelle beschreiben das Gate selbst. Die Sperrstufen 0–5 aus [POLITIK.md](POLITIK.md) (Abschnitt 2) sind Politik und werden auf `Restricted` abgebildet (Stufen 1–3) oder setzen die Politik für alle auf `Deny` (Stufen 4–5), ohne das Gate physisch zu schließen. Physisch `Closed` wird ein Gate nur durch Wartung, Ereignis oder Zerstörung.
- **Zugangsregel pro Fraktion:** `GateAccess` mit Besitzerfraktion und Politik je andere Fraktion (`Allow`, `Toll`, `Deny`). `Toll` verlangt einen Betrag (Geldsenke, Einnahme der Besitzerfraktion).
- **Auslöser:** Ein `FactionPolicySystem` (Teil des Fraktionsverhaltens) ändert die Politik nach Beziehungen: Krieg schließt, Frieden öffnet. Entscheidungen haben Hysterese und Mindestdauer, damit Gates nicht flackern.
- **Schiffe unterwegs:** Eine Reise über ein Gate, das sich schließt, wird beim nächsten Nachdenken neu geplant. Schiffe, die den Sektor nicht mehr verlassen können, werden untätig und warten.
- **Sektorabschottung:** Wenn die Weltkarte durch geschlossene Gates zerfällt, driften Preise auseinander, und Stationen ohne Nachschub gehen pleite. Gegenmaßnahmen:
  - eine Hauptroute je Region bleibt immer offen (oder Gates öffnen sich nach einer Frist wieder);
  - die Wirtschaftsstatistik zeigt isolierte Sektoren an, und das Balance-Tool schlägt bei Aufspaltung Alarm;
  - Sprungschiffe und Blockadebrecher füllen die Lücke und verdienen am Preisunterschied.
- **Architektur:** `Gate.Open` wird durch einen Zugriff `gate.CanPass(ship, universe)` ersetzt. `FindRoute` bekommt dafür das Mobilitätsprofil und die Fraktion des Schiffs. Save: `GateSave` erhält Zustand und Politik, plus Migration (alle bisher `Open`).
- **Blockadebrecher** (später): Fähigkeit, Sperren mit Panzerung, Zollzahlung oder Tarnfeld zu passieren; mit Sprungantrieb gar nicht erst mit dem Gate.

## 6. Tarnfeld (umgesetzt)

Ein Utility-Modul mit der Fähigkeit `Stealth`. Es senkt die Wahrscheinlichkeit, entdeckt zu werden — kein Unsichtbarkeitsmantel für den Kampf. Umgesetzt in `SpaceSim.Core/Flight/Cloak.cs`; Tests in `SprungTarnTests.cs`, Selbsttest-Stufe 130.

### Entscheidungen

- **Umschalter statt Dauerwirkung:** Das Modul wirkt nur **eingeschaltet** (`Ship.Cloaked`); eingebaut, aber aus, ist das Schiff normal sichtbar (der passive Modulwert `stealth` bleibt für spätere Inhalte).
- **Entdeckung ohne Würfel:** Tarnstärke gegen Sensorstärke, deterministisch wie der bestehende `DetectionCheck`: stärker getarnt = unbemerkt. Sensoren: Kontrollpunkt am Gate 1 (`gateSensorStrength`), Kaperer 1 (`raiderSensorStrength`), Polizei 2 (`policeSensorStrength`), Kleinstationen 2 (`stationSensorStrength`), Sprung-Ankunft 2 (`jumpSensorStrength`). **Mk1** `cloak_s` (Stärke 1,5) entgeht Kontrollpunkten und Kaperern, **Mk2** `cloak_s_mk2` (2,5) zusätzlich Polizei, Plattformen und der Sprungspur.
- **Wirkung:** am Gate unentdeckt (Sperre und Zoll entfallen, wie bisher im `DetectionCheck`); beim Sprung in gesperrte Sektoren (nur Mk2); Kaperer wählen getarnte Schiffe nicht als Opfer; die Polizei kündigt weder Festnahme noch Kriegsangriff an; Plattformen warnen und schießen nicht von sich aus. Im Gefecht bricht die Tarnung ohnehin.
- **Kosten:** eingeschaltet zieht es `cloakDraw` (Mk1 2, Mk2 3) aus dem Reaktorüberschuss (Dauerlast steigt — Schild, Bank und Antrieb bekommen weniger, gleiche Regel wie die Leistungsverteilung); einschalten nur mit genug Überschuss. Tarnung und Sprungladen zugleich braucht einen stärkeren Reaktor.
- **Bricht bei:** eigenem Schuss oder Abbau (Laser, Spalter, Bohrer/Kontakt, Anker), Andocken, Gefechtsbeginn, Treffer, Modulausfall, Leistungsmangel, Schiffswechsel.
- **Nicht einschaltbar:** angedockt, unterwegs, im Gefecht, solange eine Warnung (Überfall, Festnahme, Krieg, Plattform) auf das Schiff läuft, ohne Leistung. Wer gewarnt ist, ist schon entdeckt.
- **Kein Lizenzsystem:** Tarnung im Hoheitsgebiet ist erlaubt; sie wirkt nur über die Entdeckung (ROADMAP Punkt 7 erledigt).
- **Nur der Spieler** nutzt es (die KI nicht); Schmuggler-KI ist ein späterer Schritt.
- **Herstellung:** Modulwaren im Systemwerk (Mk1 Stufe 2: Wafer 3, Elektronik 2, Platin 1; Mk2 Stufe 3: Wafer 4, Elektronik 3, Platin 2; Aufrüstpfad Mk1 → Mk2), Werftregale [1, 1] und [0, 1]. Keine Forschungssperre (wie beim Sprungantrieb, Abschnitt 4).

### Bedienung

Schacht „Tarnung“ im Daumenbogen (Umschalter): „aus“ / „AN · −2 Leist.“ / Grund. Das eigene Schiff wird eingeschaltet halb durchsichtig (Modell und Marker getarnter Schiffe). Meldungen „Tarnung an“, „Tarnung gebrochen: Treffer“.

### Spielstand

Additiv (v17 bleibt): `ShipSave.Cloaked`; gehasht nur wenn gesetzt.

## 7. Stationsdienste als Zwischenschritt

Die Dienste kommen **vor** den Slots, weil der Ausrüster einer ist und die Schnittstelle sonst fehlt.

```text
IStationService
  Key                                       "trade", "repair", "refuel", "outfitter", "shipdealer", "upgrade", "hangar", "taxi", "rental"
  IsAvailable(Universe, Station, Ship)      läuft hier / kann das Schiff das nutzen?
  Offers(Universe, Station, Ship)           Liste von Angeboten (Text, Preis, Menge)
  Execute(Universe, Station, Ship, Offer)   Ergebnis, Event `ServicePerformed`
```

- **Registrierung wie bei Systemen:** Ein Modul trägt Dienste in eine `StationServices`-Registry ein. Das Godot-Dock-Panel fragt nur `Offers` ab und zeichnet generische Zeilen und Buttons, ohne dienstspezifischen Code.
- **In der JSON:** `"services": ["trade", "repair"]` pro Stationstyp, später mit Parametern. Der heutige Markt wird selbst der Dienst `trade`.

| Dienst | Was er tut | Wirtschaftlicher Bezug |
|---|---|---|
| `trade` | Waren kaufen und verkaufen | wie heute (`TradeActions`) |
| `repair` | Hülle gegen Credits und **Hüllenplatten aus dem Stationslager** | verbraucht Platten, Station zahlt aus Bestand |
| `refuel` | Tank gegen Treibstoff (`propellant`, `ion_gas`, `fusion_fuel`) | Treibstoff ist eine Ware (Abschnitt 3) |
| `outfitter` | Module ein- und ausbauen | Module sind Waren aus dem Stationslager |
| `upgrade` | Module verbessern (Abschnitt 8) | Materialien, Wahrscheinlichkeit |
| `shipdealer` | Schiff kaufen (`BuyShip`) | Bausatz und Zusatzmaterial aus dem Lager; Parameter `classes`, `maxSize`, `assembly` (siehe „Kleine Schiffe an anderen Stationen“) |
| `hangar` | Angedockte Schiffe ansehen, wechseln, Befehle geben, nach Hause schicken | Liegeplätze; Liegegebühr je Tag **nur an fremden Stationen**, nach Schiffsklasse gestaffelt, an eigenen gratis |
| `taxi` | Der **Spieler** reist gegen Gebühr zu einer anderen Station, das **Schiff bleibt** im Hangar | Geld an der Person (POLITIK.md, „Spielerkasse“); Preis aus Strecke, Zoll und Lage |
| `rental` | Leihschiff (Standardmodell) gegen Gebühr und Pfand | damit der Spieler nie ohne Schiff festsitzt |

### Kleine Schiffe an anderen Stationen (entschieden)

Nicht nur die Werft verkauft Schiffe. Kleine Schiffe gibt es auch an **Handelsstationen**, **Ausrüstern (Equipmentshops)** und **Raffinerien**, über den Dienst `shipdealer` mit Einschränkung:

```json
"services": [ { "key": "shipdealer", "classes": ["skiff", "courier"], "maxSize": "S", "assembly": 0.10 } ]
```

- **Montage statt eigener Herstellung:** Die Station baut das Schiff beim Kauf aus einem **leichten Bausatz** (`ship_kit_light`) und den Zusatzmaterialien des Modells zusammen. Beides liegt als Ware im Stationslager und wird über den normalen Handel nachgeliefert. Der Preis ist Bausatz- und Materialpreis plus `assembly` (Montagegebühr). Fehlt der Bausatz, ist das Schiff nicht lieferbar; das Angebot zeigt den Grund.
- **Wer verkauft was:**

| Stationstyp | Klassen | Besonderheit |
|---|---|---|
| Handelsstation | Skiff, Kurier | Standardmodelle, schnell verfügbar |
| Ausrüster | Skiff | mit gewähltem Modulpaket vorgerüstet |
| Raffinerie | Bergbauer leicht, kleiner Tanker | passt zur Rolle der Station (Erz, Flüssigstoffe) |
| Werft | alle Klassen | baut auch mittlere und schwere Schiffe; braucht die passenden Bausatzstufen |

- **Grenzen:** Mittlere und schwere Klassen, Kampfschiffe und Kapitalschiffe gibt es nur an der Werft. Die Größe der Station begrenzt die Auswahl (kleine Station: ein Modell, mittlere: mehrere).
- **Warum:** Die Schiffskette bleibt an Bausätze und Ketten gebunden, aber der Spieler muss für ein erstes kleines Schiff nicht zur Werft reisen. Das verteilt Nachfrage nach Bausätzen auf mehrere Orte und macht Bausätze zu einer Handelsware.
- **Leihschiff (`rental`, Vorschlag):** Ein einfaches Standardmodell (zum Beispiel das Skiff *Pip*) gegen Gebühr, Tagesmiete und Pfand, an Stationen mit Hangar. Es ist der Ausweg, wenn der Spieler nach dem Taxi an einem Ort ohne eigenes Schiff ankommt.

Heute repariert das Andocken die Hülle kostenlos, und Treibstoff ist nur ein Credit-Abzug. Beides werden mit den Diensten echte Kosten und Nachfrage.

## 8. NPC-Variation und Upgrades (Wahrscheinlichkeiten)

### Bessere Ausstattung bei NPC-Schiffen

Neue NPC-Schiffe starten nicht alle gleich. Beim Kauf wird einmal gewürfelt (`Universe.Rng`, deterministisch):

| Güteklasse | Chance (Start) | Wirkung |
|---|---|---|
| Standard | 70 % | Fit des Modells |
| Verbessert | 20 % | ein Modul um eine Stufe besser |
| Elite | 8 % | zwei bis drei Module besser oder ein Slot eine Größe größer |
| Meisterwerk | 2 % | zusätzlich ein Bonusslot (höchstens `maxBonusSlots` der Klasse) |

- **Gütegewinn kostet Material:** Die Werft braucht die besseren Module im eigenen Lager. Fehlen sie, fällt der Wurf auf die nächste Stufe zurück. So gibt es keinen Gratisgewinn, und die Seltenheit der Erze begrenzt die Elite.
- **Einfluss:** Die Chancen verschieben sich mit der Werfttechnik (Werfttyp, später Forschung der Fraktion) und mit dem Reichtum der Fraktion. Startwelt-Schiffe („Gründerschiffe“) würfeln ohne Materialbedarf.
- **Speichern:** Nur der Fit und die Slotliste werden gespeichert, nicht die Chancen.

### Upgrades

Bestehende Schiffe verbessern ihre Module.

- **Spieler:** am Dienst `upgrade`. Pro Versuch werden Credits und Material verbraucht. Die Erfolgschance hängt von der Stufe ab:

| Stufensprung | Erfolgschance (Start) |
|---|---|
| Mk1 → Mk2 | 90 % |
| Mk2 → Mk3 | 60 % |
| Mk3 → Mk4 | 30 % |

  Bei Misserfolg bleibt das alte Modul, das Material ist verbraucht. Jeder Fehlschlag am selben Slot erhöht die nächste Chance um 10 Prozentpunkte (Mitleidszähler), damit niemand ewig scheitert. Ein Slot-Upgrade (Größe oder Bonusslot) ist deutlich seltener (zum Beispiel 15 %) und hat ein Limit je Klasse.
- **NPCs:** Ein `UpgradeSystem` lässt reiche, untätige Schiffe an Stationen mit `upgrade`-Dienst Upgrades versuchen. Sie wählen das mit dem höchsten erwarteten Gewinn pro Kosten und würfeln wie der Spieler. Auch hier kommen Material und Credits aus dem Marktlager der Station, damit Upgrades Nachfrage erzeugen.
- **Determinismus:** Alle Würfe laufen über `Universe.Rng`, deren Zustand gespeichert wird. Wer vor einem Upgrade lädt, bekommt dasselbe Ergebnis. Das schließt Save-Scumming aus und ist bewusst.

### Risiken

- **Balance:** Elite-Schiffe und Upgrades können die Wirtschaft verschieben. Das Balance-Tool bekommt einen Zähler für Güteverteilung und Upgrade-Quote.
- **Zu viele Kombinationen:** wenige Stufen und Slotarten zuerst, mehr als Datenerweiterung.
- **Flottengrenzen:** `MaxTraders`/`MaxMiners` zählen Kapazität, nicht Stückzahl (siehe SCHIFFE.md).

## 9. Reihenfolge

1. **Dienste-Rahmen** (`IStationService`, Registry, generisches Dock-Panel) mit `trade` als erstem Dienst. Keine Verhaltensänderung.
2. **Slot-Format:** Content-Abschnitte, `WorldBuilder`-Prüfung, `ShipStats`, Save v4 mit `ModelKey`, Slotliste und `Fit`. Zuerst Einheitsmodelle, die das heutige Verhalten nachbilden (entschieden: **vor** dem Treibstoff, weil Tank, Antrieb mit Treibstoffliste und Warenform im Modell stecken).
3. **`repair`** (Hüllenplatten), dann **`refuel`** mit `Ship.Fuel` für alle Schiffe (Save-Änderung).
4. **Module als Waren** und **`outfitter`**, danach `shipdealer` (zuerst Werft, dann kleine Schiffe an Handelsstation, Ausrüster und Raffinerie) und Startpakete. `hangar`, `taxi` und `rental` kommen mit der Spielerflotte.
5. **NPC-Güteklassen und `upgrade`-Dienst** mit `UpgradeSystem`.
6. **Gate-Zugangsmodell** und Mobilitätsprofil in der Routensuche (Voraussetzung für Sprungantrieb und Sperren), danach **Sprungantrieb** (zurückgestellt).
7. **Tarnfeld** (zurückgestellt) mit `IDetectionCheck`, erst wenn Gate-Kontrolle und Fraktionsverhalten stehen.

## 10. Noch offen

- Reichweite des Sprungantriebs über `Sector.MapPosition` oder über Gate-Hops?
- Wer darf Gate-Zugangsregeln ändern: nur Fraktionspolitik oder auch Ereignisse (Zerstörung, Wartung)?
- Soll es Sprungsperren als eigene Station oder Station-Dienst geben?
- Tarnung: Gilt sie auch für Handel (Stationen verweigern Tarnschiffe)?
- Zahlen: Güteklassenchancen, Upgrade-Chancen, Mitleidszähler, Sprungkosten.

## 11. Zurückgestellt: Besatzung und Lebenserhaltung für Schiffe

Das Besatzungssystem würde den Umfang sprengen und kommt später. Bis dahin gilt: **Schiffe brauchen keine Besatzung und keine Lebenserhaltung.** Kolonien verbrauchen `life_support` unverändert. Damit die Idee nicht verloren geht, der Stand der Überlegung:

- Besatzung ist abstrakt: Zahl in Einheiten und Erfahrungsstufe (Neuling, Normal, Veteran, Elite), Mindest- und Wunschbesatzung je Klasse.
- Kosten: Sold als Unterhalt, Lebenserhaltung als Verbrauch (beim Tanken mitgekauft).
- Herkunft: Kolonien erzeugen einen Bevölkerungspool, Rekrutierung an Bars und Heuerbüros, die Werft braucht Besatzung für Neubauten. Verluste verkleinern den Pool.
- NPC-Schiffe haben nur Zahl und gewürfelte Erfahrung, der Spieler ist Kapitän mit Rang.
- Offene Fragen: Besatzung als Zahl oder Personen, handelbare Ware oder Pool an der Station, Betriebsstoff für Kapitalreaktoren.

## 12. Treibstoff im Großmaßstab (entschieden)

Treibstoff bleibt in der Standardwelt **aus** (`rules.fuelActive` false, Entscheidung Phase 14). Schaltet ein Spieler oder eine eigene Welt ihn ein (`--fuel on`, `TestWorlds.Default(fuel: true)`), muss die vergrößerte Welt (Runde 44: Sektor-Maßstäbe 3–8, Fahrten ≈ 3,4-mal so lang, Flotte verdreifacht) so gut laufen wie die Grundmaßstab-Welt bei der Kalibrierung in Phase 4b.

**Gemessen vorher** (Balance-Tool `--fuel on --research on`, Standard-Seed und Seeds 1–4, 20000/60000 Ticks; Ausgaben unter `space-adventure-scratch-archiv/treibstoff/`):
- Treibstoffpreis im Schnitt **2,7–3,5× Basis**, Warnung „instabil“ in 6 von 10 Läufen; Raffinerie Beta 55–59 % der Zeit leer.
- **Notkäufe 133–219 (20000) bzw. 423–668 (60000)**; **Pleiten 19–38 Händler/Schürfer je 60000 Ticks** (mit Treibstoff aus: 0).
- Treibstoffkosten = **15–17 % des Handelsumsatzes** (Grundmaßstab mit verdreifachter Flotte: 7,3 % bei Preis 1,26).
- Spieler: Drei-Sektoren-Flug (Median aller Stationspaare mit genau zwei Sprüngen) 2540 Einheiten Strecke statt 484 im Grundmaßstab → 5,1 Treibstoff je Flug, 30–39 Flüge je Tank.

**Ursachen.** (1) Nur zwei Raffinerien (Alpha, Beta — die alte 4-Sektoren-Mitte) für eine dreimal so große Flotte auf 11 Sektoren: Angebot gedeckelt, Preis am Deckel, lange Umwege zur Tankstelle, Notkäufe. (2) Verbrauch je Strecke unverändert, Strecken aber 5-mal so lang (Drei-Sektoren-Flug), während die Handelsspanne je Fahrt an der Ladung hängt und nicht an der Strecke — das Gewicht des Treibstoffs je Fahrt verdoppelte sich gegenüber der Kalibrierung.

**Entscheidungen.**
- **Verbrauch halbiert:** `fuelUse` der Antriebe 0,002 → **0,001** (chem_engine_s), 0,003 → 0,0015 (chem_engine_m), 0,0018 → 0,0009 (chem_engine_s_mk2). Damit liegt das Treibstoffgewicht wieder beim Grundmaßstab (6,4–6,9 % des Handelsumsatzes). Tankgrößen bleiben.
- **Drei weitere Raffinerien** (Stationen 82 Gamma (−65, 130), 83 Delta (130, −65), 84 Vesta (150, 70), geschützt): Osten, Süden und Norden der Karte haben eine Tankstelle in der Nähe; alle fünf Raffinerien haben größere Lager (Wasserstoff 90/150, Energie 120/150, Treibstoff 150/150 — längere Lieferwege brauchen Puffer wie die Rezeptlager in Runde 44). Mit Treibstoff aus fehlen sie wie die beiden alten (`FeatureSwitches.OmitFromWorld`); `maxStations` 66 → **69**, damit der Bau-Spielraum in beiden Fällen gleich bleibt (aus: 69 − 5 = 64 wie bisher 66 − 2; an: drei Plätze mehr für drei Stationen mehr).
- **Spielerreichweite (Phase 4c offen):** Mit halbiertem Verbrauch kostet ein Drei-Sektoren-Flug **2,3–2,6 Treibstoff** (≈ 80 Cr zum Basispreis); ein Tank (150–200) reicht für **59–79** solche Flüge (Grundmaßstab: 155–207, „kaum spürbar“). Entschieden: so lassen — Treibstoff ist für den Spieler ein spürbarer Kostenposten und alle paar Stunden ein Tankstopp, aber keine Reichweitengrenze, die einzelne Flüge plant. Der Notruf bleibt für den leergeflogenen Tank.
- Die Migrationsbasis (`SaveGameJson.MigrationBaseJson`, Stand v17) stellt Verbrauch, Raffinerien und Lager des Stands v17 wieder her.
- Die Hilfswelt `TestWorlds.FuelBaseScale` (Treibstoff-Langläufe im Grundmaßstab) ist entfallen: die beiden Langläufe laufen wieder in der Standardwelt.

**Gemessen nachher** (gleiche Läufe): Treibstoffpreis **1,01–1,10×**, Notkäufe **0** (20000) bzw. **0–2** (60000), Pleiten 0–3 je 60000 Ticks, Treibstoffkosten 2,1–2,8 % (20000) bzw. 6,4–6,9 % (60000) des Handelsumsatzes, Kapazität Handel/Bergbau 80,2–80,5/54,7–55,5 (Grenze 80/55), alle Läufe „Preise im Zielbereich“. Die Raffinerien laufen 18–26 % der Zeit (Reserve für Spieler und Flottenwachstum). Mit Treibstoff und Forschung aus bleibt die Standardwelt bitgleich (Hash nach 20000 Ticks 1364698EE92E10DC vorher wie nachher).

## 13. Gasernte und Nebel (umgesetzt)

Entscheidungen des Nutzers: Abbau über **Gasfelder** und ein Werkzeugmodul **Gassammler**; Gas → **Gasraffinerie** → **Ionengas** für **Ionentriebwerke** (S und M); Gas ist auch Zutat für **Schilde**; ein Nebel bedeckt den **ganzen Sektor**; Nebelwirkungen schwächen Sensoren und Schildregeneration, **kein Tempoabzug**. Fusionsbrennstoff kommt getrennt.

- **Daten.** `sectors[].nebula` (ganzer Sektor im Nebel) und `sectors[].gasFields[] { pos, radius, density }` (Lage und Radius × Sektormaßstab, kein Hindernis, unerschöpflich). Standardwelt: vier Nebelsektoren, mit Seed 45 aus den elf gezogen — **Borealis** (Asteroiden, Union), **Hephaistos** (Schwerindustrie, Montanbund), **Aurelia** (Planet Elysion) und **Abgrund** (Piratenversteck) —, je ein Gasfeld (Radius 40 im Grundmaßstab).
- **Waren.** `gas` „Nebelgas“ (flüssig, Kategorie gas, 18 Cr) und `ion_gas` „Ionengas“ (flüssig, Treibstoff, 55 Cr), am Ende der Warenliste angehängt (Modul-Waren beginnen jetzt bei Id 30). Gas reist im Kanister- oder Universalraum (bestehende Flüssigregel, also auch im Tanker „Zisterne“; der Tanker-Bedarf `TradeJob.Unserved` zählt Gas mit).
- **Gassammler** `gas_scoop_s` (Werkzeug S, Fähigkeit `GasHarvest`, `gasCollect` 1,5 Gas/s, Systemwerk): **eine Regel** für Spieler und KI (`Mining/GasHarvest`): Steht das Schiff in einem Gasfeld, schöpft es Rate × Dichte in den freien Flüssigraum; kein Zufall, kein Verbrauch am Feld.
- **Befehl „Schürfen“ für Gassammler** (Handytest 2026-12-13): Ein eigenes Schiff mit Gassammler ohne Bergbauwerkzeug nimmt den Flottenbefehl „Schürfen“ an und sammelt dann Gas und verkauft es (`MineExecutor.RoleFor` → Etikett `Collector`, ausgeführt von `GasCollectorSystem`, Grenzen des Befehls gelten; Anzeige „Gas sammeln und verkaufen“). `IOrderExecutor.Capable(ship)` ersetzt die reine Fähigkeitsprüfung in Befehlsprüfung und Befehlsrastern. Nur Spielerbefehle — NPC-Welt unverändert. Test `GasNebulaTests.Gassammler_Spieler_BefehlSchuerfen_SammeltGasUndVerkauft`.
- **KI-Aufgabe „gas“** (Etikett `Collector`, Ausführer `GasCollectorSystem`, eigene Grenze `maxCollectors` 10, 1 Einheit je Schiff). Eigene Aufgabe statt „mine“, weil Gas weder Asteroiden noch Abbauwerkzeug, Kontakt oder Anker braucht und den Schürfern keine Plätze wegnehmen soll. Der Auftrag ist ein `MineOrder`, dessen Feldnummer auf die Gasfelder zeigt (kein neues Speicherformat). Kaufwert gewichtet mit dem noch nicht bedienten Gasbedarf. Modell **Gasschöpfer** (`skimmer`, Bergbauer leicht: Reaktor Mk1, Ionentriebwerk S, Gassammler, Kanisterraum 60); sechs freie Gründer (je drei in Borealis und Hephaistos).
- **Gasraffinerie** `gas_refinery` (M, 2 Gas + 1 Energie → 1 Ionengas je 10 Ticks, Dienste Handel/Tanken/Hangar): zwei Startstationen (85 Borealis, 86 Hephaistos), `maxStations` 69 → 71 (bei Treibstoff aus fallen sie wie die Treibstoffraffinerien weg). Die Treibstoffraffinerien führen ein Ionengas-Regal [20, 40] (Tanken mit Ionenantrieb überall dort) und haben einen zweiten Gasweg (2 Gas + 1 Energie → 3 Treibstoff): **gemessen** — ohne ihn blieb Gas ungenutzt (Ionengas hat außer Regalen und Schöpfern kaum Abnehmer, die Gasraffinerie pausierte, die Sammler fanden ab ≈ 10 000 Ticks keine Abnehmer mehr: 1 710 E. in 60 000 Ticks); mit ihm 19 261 E.
- **Ionentriebwerke** `ion_engine_s`/`ion_engine_m` (Stufe 2, Antriebswerk): Treibstoff nur `ion_gas` mit Wirkungsgrad 2,5 (gleiche `fuelUse` wie das chemische Triebwerk derselben Größe = 2,5-fache Reichweite je Einheit), Schub 128 bzw. 192 (−20 %). Treibstoff, den kein eingebauter Antrieb mehr verbrennt, wird beim Umbau abgelassen (`Ship.ClampFuel`).
- **Schilde mit Gas:** Schild Mk1 +1 Gas, Mk2 +2, M +3 in den Kosten (= Rezept des Waffen- und Schildwerks).
- **Nebelwirkungen** (Regel `nebulaEffects`, Code aus, Standardwelt an; `Simulation/Nebula`): Tarnung +`nebulaCloakBonus` (1) gegen jeden Sensor (Kaperer, Polizei, Kleinstationen, Gate-Kontrolle und Sprungspur über das Mobilitätsprofil), Überfallchance × `nebulaRaidFactor` (0,5), Abfangchance × `nebulaInterceptFactor` (0,5), Schildregeneration × `nebulaShieldRegenFactor` (0,6). Kein Tempoabzug.
- **Ansicht.** Nebelsektor: sektorweiter violetter Exponentialnebel über die Umgebung (`World/NebulaView`, billig auf Mobilgeräten), Gasfelder als flache durchscheinende Wolke mit Randring; Schacht **„Gas“** im Daumenbogen als Umschalter (an: „sammelt“ / „kein Gasfeld“ / „Kanister voll“, Füllstand m³); Sektorkarte zeigt Gasfelder als violette Kreise, Universumskarte und Sternenkarte einen violetten Saum um Nebelsektoren, Detailkarte „· Nebel, Gas“.
- **Speichern:** additiv (Sektor `Nebula`, `GasFields`), gehasht nur wenn gesetzt; v17 bleibt.
- **Gemessen (Standardwelt, vorher → nachher):** 20 000 Ticks Hash 8EEEBEA81B038A74 → BD601E9F5E96C684, Preise im Zielbereich, Verlustquote 0,27 → 0,16 %, keine Pleiten, Gas 0,74×, Ionengas 0,84× Basis, 6 515 E. geschöpft / 3 670 geliefert, 8 Sammler; 60 000 Ticks: Verlust 0,24 → 0,19 %, Gas 0,73×, Ionengas 0,87×, 19 261 E. geschöpft / 13 490 in 419 Lieferungen, 10 Sammler (Grenze), Ionengas 72× getankt, Export Nahrung/Konsum/Luxus 71 773/10 643/2 165 → 71 325/12 323/2 408, 0,514 → 0,562 ms/Tick.

## 14. Fusionsbrennstoff und Tankanzeige (umgesetzt)

Freigabe des Nutzers nach der Gasernte: Fusionsbrennstoff für Großkampfschiffe und eine Tankanzeige je Treibstoffart.

- **Ware** `fusion_fuel` „Fusionsbrennstoff“ (flüssig, Treibstoff, 120 Cr), am Ende der Warenliste angehängt (Modul-Waren ab Id 31).
- **Anreicherungsanlage** `enrichment_plant` (L, Bau 20 000, Unterhalt 0,2, Dienste Handel/Tanken/Hangar): 2 Wasserstoff + 1 Energie + 1 Platin → 3 Fusionsbrennstoff je 20 Ticks (mit 4 Wasserstoff + 2 Energie fehlte den Farmen über die Elektrolyse Wasser: 15,5 % statt < 15 % der Messzeit trocken; Lager der Anlagen deshalb voll am Ziel: Wasserstoff 20/20, Energie 20/20, Platin 4/4, Fusionsbrennstoff 60/60 — sie ziehen nur nach, was verbraucht wird). Zwei Startstationen: 87 Kalypso (160, −160) und 88 Hephaistos (−160, −160; neben der Platinraffinerie) — nicht in Delta (dort fehlte bei UI-Faktor 1,3 auf der Sektorkarte der Platz für eine Beschriftung, Selbsttest 37) und nicht in Borealis (dort zog sie der Elektrolyse den Wasserstoff ab, die Farmen waren 17 % der Messzeit trocken). `maxStations` 71 → 73 (bei Treibstoff aus fallen sie wie alle reinen Treibstoffhersteller weg).
- **Fusionstriebwerk L** `fusion_drive_l` (Antrieb L, Stufe 2, Antriebswerk): Schub 300 (chemisch M: 240), `fuelUse` 0,0015 mit Wirkungsgrad 5 — ein Fünftel der Einheiten je Strecke, die Einheit kostet das Vierfache von Treibstoff. Eingebaut in **Bollwerk** (Fregatte), **Sturmvogel** (Zerstörer) und **Leviathan** (Schlachtkreuzer, zwei Triebwerke); deren Triebwerksslots sind jetzt L. Werftregal [1, 2].
- **KI-Kriegsschiffe und Polizei** mit diesen Modellen tanken an ihrer Heimatbasis aus der Fraktionskasse (bestehende Versorgung `PirateSystem.ServiceAtBase`, verbrennt jede Art zum Basispreis); der volle Tank reicht über 1 000 km, unterwegs muss niemand tanken. Geprüft: Bollwerk mit leerem Tank an der Heimatbasis wird voll, 6 000 Ticks ohne liegengebliebene Polizei/Kriegsschiffe; der Kriegstest (drei Bollwerke) hält seine Werte.
- **Tankanzeige** (`Flight/TankInfo`, rein): je Treibstoffart, die die eingebauten Antriebe verbrennen (Treibstoff, Ionengas, Fusionsbrennstoff), Inhalt, Tankgröße, Restreichweite (Inhalt × Wirkungsgrad ÷ Verbrauch, dieselbe Regel wie der Verbrauch) und grob Sprünge (850 m Strecke je Sprung); unter 20 % rot. Flug-HUD: Zeile mit dem Kurznamen der Art („Treibst.“, „Ionengas“, „Fusion“), Balken, Inhalt, darunter „120/200 · ~42 km · ≈49 Spr.“ (weitere Arten dahinter). Dock-Schiffsspalte, Hangar („Fusion 400/400 (~1333 km)“), Besitz-Schiffsdetail, Ausrüster-Vergleich („Treibstoff Treibst. → Ionengas (Tank wird geleert)“, „Reichweite … → …“) und Tankbereich: Tankzeile, und ohne passendes Angebot „Diese Station verkauft kein Fusionsbrennstoff … Nächste Tankstelle für Fusionsbrennstoff: Anreicherungsanlage …“ Der Tankdienst bot schon immer die verbrannte Art an (`Refuel.ActiveFuel`).
- **Gemessen (Standardwelt, nach Gasernte → mit Fusion):** 20 000 Ticks Hash BD601E9F5E96C684 → 48ECEC8C1781997D, Preise im Zielbereich, Verlustquote 0,16 → 0,26 %, keine Pleiten, Fusionsbrennstoff 0,95× Basis, ein KI-Schiff mit Fusionsantrieb (Tank nie leer); 60 000 Ticks 5CA0F0F12C99D68B → 8B66C504B54B9DA3, Verlust 0,19 → 0,20 %, zwei Fusionsschiffe (keins leer), alle Fraktionen 0 % handlungsunfähig, Export Nahrung/Konsum/Luxus 71 325/12 323/2 408 → 72 311/10 981/2 515. Fusionsbrennstoff wird an Stationen kaum getankt (die Kriegsschiffe tanken an der Heimatbasis), die Anlagen laufen deshalb selten — gewollt, sie sind Tankstellen für den Spieler.

## 15. Abschleppen per Traktorstrahl (umgesetzt)

Wunsch: ein Schiff als Ziel wählen, die Taste „Traktor“ drücken, der Strahl hängt, bis er gelöst wird oder reißt. Ein Schiff ohne aktiven Antrieb zieht jedes Schiff; mit zwei aktiven Antrieben gewinnt das stärkere (Tauziehen); bei Gleichstand Patt. Code: `Flight/Towing.cs` (rein + `TowSystem`), Zustand `Universe.Tows`, Ansicht `Main.Towing.cs`, Strahl in `MiningView`. Schalter `rules.towing` (Code aus, Standardwelt an; Knöpfe in `Model/EconomyRules.Towing.cs`).

**Entscheidungen**
- **Wer schleppt:** nur das aktive Spielerschiff, und nur mit einem **Traktorstrahl-Modul** (`tractor_beam_s`, Werkzeug S; neue Schiffsdaten `ShipStats.TractorRange` = `tractorRange` 30). Ohne Modul zeigt der Hinweis „Kein Traktorstrahl-Modul eingebaut“. Der Erz-Traktor (Brocken/Fracht) bleibt für alle Schiffe wie bisher. Die Taste „Traktor“ ist doppelt belegt: **ist ein Schiff als Ziel gewählt, gilt der Tipp dem Schlepp** (verbinden bzw. lösen), sonst schaltet er wie bisher den Erzstrahl um. Der Bergungsgreifer (`wreck_grapple_s`) schleppt nicht (er birgt Module aus Wracks). Eigene Flottenschiffe als Schlepper: offen.
- **Verbinden:** Ziel im selben Sektor, höchstens `tractorRange` (30 m) entfernt, **geparkt** (nicht in Fahrt, nicht angedockt, nicht im Gefecht, nicht als Bordjäger im Hangar), der Schlepper im Raum (nicht angedockt/zu Fuß/im Befehlsstand). Ein Schiff in Fahrt hat keinen Halt für den Strahl — es muss stehen. Ein Strahl hält ein Schiff; kein Kettenschlepp.
- **Wen:** (a) **herrenlose** Schiffe (frei, nie Verbrechen); (b) **eigene** Schiffe ohne Befehl oder mit „Halt“ (Schiffe mit Fahrbefehl nicht: „erst Halt befehlen“); (c) **fremde** Schiffe: Wer **keinen aktiven Antrieb** hat (siehe unten, z. B. ausgefallen, ohne Treibstoff, stromlos) lässt sich schleppen; ein **fremdes Schiff mit Antrieb** nur, wenn es reiner Händler/Schürfer ohne Kommando ist (Polizei, Piraten, Kriegsschiffe, Flotten- und Bauschiffe nicht: „steht unter Kommando“).
- **Verbrechen:** Ein fremdes, nicht herrenloses Schiff in den Schlepp zu nehmen ist **Diebstahl** („theft“, einmalig beim Verbinden): Fahndung wie ein Angriff (`Wanted.Report` bei den zuständigen Fraktionen = Besitzer, Sektorbesitzer, sonst Nachbarn, Hitze 1 nach der Vorgabe für unbekannte Schlüssel, Strafe `towTheftFine` 600 Cr) und Ansehensverlust (`crimeStandingLoss.theft` 0,08, Tagesdeckel wie die übrigen). Eigene und herrenlose Schiffe: nichts.
- **Aktiver Antrieb** (`Towing.DriveActive`, für das gezogene Schiff): Antrieb **betriebsbereit** (Schub > 0, Reaktorleistung > 0, Treibstoff an Bord wo er verbraucht wird, nicht überhitzt; ein ausgefallener Antrieb läuft nach der Schadensregel nur halb und zählt noch) **und** das Schiff **will fahren**: nur KI-Schiffe (Steuerer KI, nicht eigen, nicht herrenlos) — sie stemmen sich immer gegen den Strahl. Herrenlose und geparkte eigene Schiffe haben nie einen aktiven Antrieb („steht still“ = nicht aktiv). Der Antrieb des **Schleppers** gilt als aktiv, sobald er betriebsbereit ist (der Flugassistent hält die Stellung; der Spieler wird nicht mitgezogen, nur weil er den Regler auf Null hat).
- **Tempo ohne aktiven Antrieb am gezogenen Schiff:** m = Masse des Schleppers, M = Masse des gezogenen (`ShipStats.Mass`), T = Schub des Schleppers. v₀ = min(12, T/m), v = min(12, T/(m+M)); Tempofaktor = v/v₀, mindestens `towMinSpeedShare` 12 %. Der Faktor skaliert das Höchsttempo des Spielerschiffs (also Regler und Autopilot). Schwerer = langsamer; ein Schlepper mit Schubüberschuss (T/(m+M) ≥ 12) merkt nichts. Fracht zählt nicht zur Masse (offen).
- **Tauziehen (beide aktiv):** Zugkraft = Schub. Schlepper T, gezogenes T′. T ≥ T′·1,05: **Schlepper gewinnt**, Tempo mit dem Überschuss: v = min(12, (T−T′)/(m+M)), Faktor wie oben. T′ ≥ T·1,05: **gezogenes Schiff gewinnt**: es entfernt sich mit v = (T′−T)/(m+M) (Anteil vom Höchsttempo) vom Schlepper, der am gespannten Seil mitgerissen wird (Schiff wird verschoben, Strahl lösen). Innerhalb ±5 % Schub entscheidet die **Masse** (±5 %): der Größere gewinnt knapp (Mindesttempo/-schleppanteil 12 %); sonst **Patt**: nichts bewegt sich (Schlepper-Tempo 0), das Seil hält, bis es von Hand gelöst wird.
- **Seil:** Ruhelänge 16 m (`towRopeRest`), das gezogene Schiff holt mit mindestens 25 m/s bzw. dem 1,5-Fachen des Schlepptempos auf, weicht Felsen/Stationen weich aus (Kern: `Collision.Resolve`, nie Schaden). **Reißlänge** = 1,5 × `tractorRange` = 45 m: ein hängenbleibendes gezogenes Schiff (Fels), ein Sprung des Schleppers u. Ä. reißen das Seil („Das Seil ist gerissen — zu lang.“). Ab 80 % Reißlänge zeigt die Taste „gespannt“.
- **KI-Schiff am Strahl:** Auftrag und Phase werden verworfen, die Denkpause (`NextThinkTick`) hält sich jeden Tick; es plant nichts, solange es hängt. Fängt es trotzdem eine Reise an, reißt es sich los („resisted“). Nach dem Lösen plant die KI wieder von der neuen Stelle.
- **Andocken/Springen:** Andocken, Sprung durchs Tor, Schiffswechsel, Gefecht (Schlepper oder gezogenes Schiff) und Sektorwechsel **lösen den Strahl** (Meldung); das gezogene Schiff bleibt liegen. Mitziehen in den Hangar und durch Tore: offen (ein Schlepp durchs Tor bräuchte ein gemeinsames Eintreffen im Zielsektor; bewusst nicht jetzt).
- **Kern/Speichern:** Das gezogene Schiff bleibt ein geparktes Schiff; seine `Ship.Position` schreibt `Towing.Step` je Bild (die Ansicht ruft ihn mit Lage des Schleppers), `Materializer` gibt ihm die Blickrichtung des Schleppers (`Tow.Dir`). `Universe.Tows` (Schlepper, Gezogener, Beginn) wird additiv gespeichert (`SaveGame.Tows`, v17 bleibt) und nur gehasht, wenn einer besteht; `TowSystem` (Modul `TowModule`, jeden Tick) prüft die Gültigkeit und löst bei Fehlern. Niemand schleppt = die Welt ist bitgleich.
- **Anzeige:** Strahl in Traktorfarbe zwischen den Schiffen (dicker, orange bei Spannung/Patt), Taste „Traktor“: „zieht · 14 m“ / „gespannt · 38 m“ / „Patt – lösen“ / „unterlegen – lösen“ / nach dem Reißen kurz „gerissen“; Taste ohne Modul: „kein Modul“.

**Offen (Rest nach 15b):** Seilabstand nach Schiffsgröße; Wracks (`Wreck`) als Schleppgut (bewusst nicht — sie sind keine Schiffe, dafür gibt es „Bergen“).

### 15b. Abschleppen, Ausbau (umgesetzt): Flottenbefehl, Tore und Hangar, Abschleppaufträge, Fracht in der Masse

Schalter in `Model/EconomyRules.Towing.cs`, alle Code-Vorgabe **aus**, Standardwelt **an**: `towFleet`, `towCarry`, `towCargoMass` (0,05), `towSalvageShare` (0,6), `missionTowChance` (0,25), `missionTowBaseReward` (500), `missionTowRewardPerMinute` (60). Ohne Schlepp und ohne angenommenen Auftrag ist die Welt bitgleich (Balance 20000 Ticks, Release: Hash C89C0E8FE246C7D9 vor und nach der Änderung; Angebote nutzen den eigenen Missions-RNG und stehen nicht im Hash). `AbschleppenTests.RevertTowing` setzt alles zurück (über `RevertSchutz`).

**1. Flottenbefehl „Abschleppen“** (`CommandKinds.Tow` = „tow“, `TowCommand(Target, Station, Sector, Point)`, Ausführer `Simulation/Orders/TowExecutor.cs`, in `OrderExecutors.CreateDefault` registriert; Codec `FleetOpsCodec`, Hash `FleetOpsHash` 0xF11D). Ein eigenes Schiff mit Traktorstrahl-Modul fliegt zum Schleppgut (Anflug über Tore, `OrderMove.Go`), hängt den Strahl an (`Towing.ConnectFleet`, höchstens `tractorRange − 2`), schleppt zum Ziel und liefert dort ab (`Towing.Deliver`) bzw. legt am Punkt ab. Der Zustand steckt im `Tow` (Anflug, solange keiner besteht), nicht im Befehl; Gefecht, Notfall und Befehlswechsel rufen `Stop` → der Strahl löst sich, danach beginnt der Befehl von vorn. Das Tempo bremst `Towing.Strain` (Masse + Fracht): `Towing.Slow` dehnt die frisch geplante Reise des Schleppers um den Faktor.
- **Was als Schleppgut gilt (Entscheidung):** herrenlose Schiffe (auch Fraktions-Auftragsschiffe) und **eigene** geparkte Schiffe ohne Befehl oder mit „Halt“ (gestrandet, ohne Treibstoff, ausgefallen), nicht im Verband, kein Bordjäger. **Fremde Schiffe nie** (das wäre Diebstahl; der Flottenbefehl begeht kein Verbrechen — manuell bleibt es möglich). **Wracks (`Wreck`) nicht** — sie sind keine Schiffe; ihre Fracht holt „Bergen“. Das aktive Schiff steuert der Spieler selbst (Taste „Traktor“ wie bisher); es ist weder Schlepper noch Schleppgut eines Flottenbefehls („das aktive Schiff steuerst du selbst“).
- **Ziele:** Station (`DestinationIssue`: muss das Schleppgut aufnehmen — Größenregel `Docking`; ein herrenloses Schiff nur eine Station mit Reparaturdienst, d. h. Werft/Reparaturdock/Regierungsstation, oder die Auftragsstation seines Auftrags) oder ein Punkt im Sektor. Befehlsraster der Flotte: Taste „Schleppen“ (nur mit Modul und Schalter; Ziele `FleetTargets.Tow`: Schleppgut im Sektor des Schiffs, im Sektor des aktiven Schiffs und in den Nachbarsektoren, je mit der nächsten Werft und — bei eigenen Schiffen — der nächsten eigenen Station); Mehrfachauswahl und Verbandsbildschirm: `FleetSelection.Kinds/Targeted/Targets` (Schiffe ohne Strahl verweigern einzeln mit Grund).
- **Mitfahren des Schleppguts** (`Towing.SyncFleet`, jeden Tick vom Ausführer und von `TowSystem`): fährt der Schlepper, bekommt das Schleppgut **dieselbe Reise** (gleiche Teilstrecken, Ankunft; Ziel am Andockpunkt derselben Station bzw. hinter dem Schlepper) — so stehen beide in `Universe.Tracker` immer im selben Sektor, auch beim Durchqueren eines Tores (Legs über mehrere Sektoren). Der Schleppzustand wird gespeichert (`SaveGame.Tows`, vierter Wert 1 = Flottenschlepp, additiv; Hash nur bei gesetztem `Fleet`); das Schleppgut trägt seine Reise ohnehin im Speicherstand.

**2. Schlepp durch Tore und in den Hangar** (Schalter `towCarry`). *Flotte:* siehe oben (Tore sind gewöhnliche Teilstrecken). *Manueller Schlepp des aktiven Schiffs:* der Strahl reißt beim Torsprung nicht mehr — `Towing.JumpWith` hängt das Schleppgut mit in den Zielsektor (parkt hinter dem Schlepper am Austritt; `Main.Towing.cs` ruft es nach dem Sprung) —, und beim Andocken (`Towing.OnTowerDocked`, vor dem Lösen in `Main.Dock`) wird das Schleppgut abgeliefert; nimmt die Station es nicht, löst sich der Strahl wie bisher.
- **Ablieferung** (`Towing.DeliveryKind`/`Deliver`, Ereignis `TowDelivered(Tower, Towed, Station, Kind, Payout, Message)`): *eigenes Schiff* → liegt danach **angedockt im Hangar** der Station („parked“; Liegegebühren/Hangarregeln wie sonst). *Herrenloses Schiff* → eine Station mit Reparaturdienst **kauft es als Wrack ab** („sold“): `towSalvageShare` × `Hangar.SellPrice` (Material × Schadensabschlag; höchstens der Kassenbestand der Station) in die Kasse des Schleppers (Fracht und Treibstoff an Bord zählen nicht), das Schiff verlässt die Welt (Abgangsgrund „sold“, Detail „tow_salvage“). Andere Stationen nehmen ein herrenloses Schiff nicht („Hier nimmt niemand das Wrack ab“): der Strahl wird gelöst. Übernehmen (`Derelicts.Claim`) bleibt der kostenlose andere Weg, taugt aber nicht für ein Wrack ohne Antrieb. *Auftragsschiff* → bleibt an der Auftragsstation angedockt („mission“), der Auftrag prüft es.

**3. Abschleppauftrag** (`Missions/TowMission.cs`, Art „tow“, hinten in `MissionTypes.Default` angehängt; Schalter `missionTowChance`, nur mit `towing` und `towCarry`). Angebote an Sektor-HQ, Hauptquartier, Polizeiwache und Werft mit Schiffshändler (die Stationen, die zahlen können — wie die Panne; Firmenwerften haben zu kleine Tagesbudgets): Ort und Modell stehen im Angebot (rein); erst die Annahme legt das Schiff als herrenloses Fraktionsschiff an (35 % Hülle, kein Verfall). **Übernehmen geht nicht** (nur die Panne erlaubt es): das Schiff muss per Traktorstrahl zur Auftragsstation — manuell oder mit dem Flottenbefehl, auch durch Tore; angedockt dort (Art „mission“) ist der Auftrag erfüllt (Belohnung `missionTowBaseReward` + `missionTowRewardPerMinute` × Flugminuten der Strecke Ort → Station, hin und zurück), das Schiff geht an die Fraktion zurück. Frist: (Anflug + 2 × Rückweg) × Fristfaktor. Scheitern bei Frist, Abbruch, Verlust des Schiffs oder Verlust der Zielstation (dann holt die Fraktion ihr Schiff zurück, Ansehensverlust wie bei allen Aufträgen). Eigener Missions-RNG: ohne Schalter keine Würfe; angehängte Art ändert die Würfe der älteren nicht.

**4. Fracht in der Masse** (`towCargoMass`, Einheiten je Frachteinheit; Modellmassen liegen bei 8–60): `Towing.LoadedMass` = Modellmasse + Σ Fracht × Faktor, für Schlepper und Schleppgut. Maßstab des Tempofaktors bleibt die Leermasse des Schleppers (Tempo ohne Last); Tauziehen und Gleichstandsband nutzen die beladenen Massen. Faktor 0 = Fracht zählt nicht (Verhalten davor, Test `Fracht_SchalterAus_WieVorher`).

**5. Fehlerrunde (Prüfer).** (a) *Geisterreise:* verschwand der Schlepper (zerstört, verkauft, eingeschleust) während eines Flottenschlepps, behielt das Schleppgut die gespiegelte Reise. `Towing.OnShipRemoved` und der Fehlfall in `TowSystem` lösen jetzt wie „Halt“ (`ReleaseFleet`: Reise endet an der gezeigten Stelle, Befehle wieder möglich, Tracker konsistent; Meldung „Der Schlepper ist weg — das Schleppgut treibt, wo es ist.“). (b) *Tore:* das Schleppgut fuhr ohne Torprüfung mit (`SyncFleet`/`JumpWith` rufen `StartTransit` direkt) — Schmuggelware, Embargo und Zoll ließen sich umgehen. Jetzt prüft `Towing.CarryGateIssue` (manuell, `Main.TowGateCheck` vor dem Sprung) bzw. `CarryRouteIssue` (Flottenbefehl, vor dem Reisestart) die Tore mit dem Profil des Schleppers und der Ladung des Schleppguts (`GateAccess.Evaluate`): verweigert → der Strahl löst sich vor dem Tor (manuell mit Verbrechensmeldung wie beim eigenen Durchflug, Auftragsschmuggel über `MissionContraband.AtGate`), der Flottenbefehl scheitert mit Grund; Zoll fürs Schleppgut zahlt der Schlepper (`PayCarryTolls`), ohne Geld keine Durchfahrt. Tests in `AbschleppenAusbauTests`.

Tests: `AbschleppenAusbauTests` (Schalter, Masse, Reisedehnung, Prüfgründe, Flottenschlepp über das Tor mit Verkauf, eigenes Schiff im Hangar, Punktziel, Abbruch/Befehlswechsel, Speichern/Laden mitten im Schlepp bitgleich, Welt bitgleich ohne Schlepp, Mehrfachauswahl, manuell Tor/Hangar, Aufträge); Selbsttest-Stufe 217 (`SelfTest.TowCarry.cs`: echter Torsprung mit Schleppgut, Andocken an der Werft, Flottenbefehl per drei Tipps).
