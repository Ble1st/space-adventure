# Offene Punkte und Befunde (Übergabe)

Stand: 2026-12-06, main `ee30f94`. Diese Datei ist die Arbeitsübergabe: was zuletzt gemacht wurde,
was nachweislich gemessen ist, was offen ist und **woran man nicht weiterkommt**. Alles hier ist
belegt oder ausdrücklich als Vermutung gekennzeichnet.

Der allgemeine Projektstand (Umfang, Architektur, Spielziel) steht in `PROJEKTSTAND.md`; die
Ausbau-Liste in `TODO-AUSBAU.md`. Hier stehen nur die **offenen Baustellen und Fallstricke**.

---

## 1. Wie man dieses Projekt prüft (wichtig — hier lauern zwei Fallen)

### Der Abnahmebefehl hat `--fixed-fps 60`, sonst sind die Zahlen Müll

```
godot-mono --headless --path godot --fixed-fps 60 -- --selftest
```

**Ohne `--fixed-fps 60` meldet derselbe Code 86 Fehler statt 0.** Der Selbsttest zählt echte
Bilder (`_frame++`) und vergleicht gegen Frame-Budgets, die 60 fps annehmen. Headless rendert der
RendererDummy deutlich langsamer, also laufen alle Zeitfenster zu früh ab und Dutzende Prüfungen
scheitern scheinbar grundlos. Gemessen: 86 Fehler ohne, 0 Fehler mit dem Flag, keine Zeile Code
dazwischen geändert.

Zweite Falle: Godot liest Nutzerargumente **nur nach `--`**. `--headless -- --selftest` ist richtig,
`--headless --selftest` startet stillschweigend ohne Selbsttest.

Dritte Falle: für C#-Projekte `godot-mono` benutzen, nicht `godot`. Plain godot scheitert mit
`No loader found for resource: res://scripts/Main.cs`.

### `Fail()` bricht den ganzen Lauf ab, `Check()` nicht

`SelfTest.Fail()` setzt `_stage = 999` und beendet den Lauf sofort. Ein Lauf, der nach wenigen
Fehlern endet, hat eine `Fail()`-Stelle getroffen und die späteren Stufen **nie erreicht** — seine
Fehlerzahl sagt über die restlichen Stufen nichts. Nur die Schlusszeile (`SELFTEST OK` /
`SELFTEST FAILED` aus dem regulären Pfad) belegt vollständige Abdeckung.

### Der PlayerBot baut standardmäßig aus einer veralteten Welt

`tools/SpaceSim.PlayerBot` liest ohne `--world` die Datei `tools/SpaceSim.PlayerBot/Content/world24.json`:
24 Sektoren, 27 Waren, **68 Regeln** (die Standardwelt hat 380). Alle Welle-R-Schalter fehlen dort.
Messungen mit dem Bot ohne `--world src/SpaceSim.Core/Content/default-world.json` beschreiben also
**nicht** das Spiel. Dieser Fehler ist bei der Schürfer-Untersuchung passiert und hat eine Runde
gekostet.

---

## 2. Erledigt in der letzten Sitzung (alles auf main, gepusht)

| Commit | Inhalt | Verifiziert durch |
|---|---|---|
| `06f9fbb` | Fünf fehlende 3D-Modelle: `skimmer` (Gasschöpfer), `carrier` (Albatros), `gas_refinery`, `enrichment_plant`, `bandit_seat` (Freistatt) | `verify_ships.py` 34/34, `verify_stations.py` 40/40, je 0 Probleme; Godot-Import erzeugt alle `.import` |
| `2082540` | Selbsttest Stufe 79: Autopilot-Fenster 45 s → 150 s je Start | Vorher starb der Lauf bei Stufe 79 und erreichte 29–190 nie; nachher alle 4 Starts, Lauf bis Stufe 190 |
| `63c24fa` | Zwei echte Testfehler in Welle J und L | voller Lauf `SELFTEST OK` |
| `ee30f94` | Grafik: Filmic-Tonemapping, Glow-Intensity 0,9, Glow-HdrThreshold 0,85 | `--ui-shots` 48/48 ohne Absturz, Bildsichtprüfung |

Damit haben **alle** Schiffsmodelle (34) und **alle** Stationstypen (40) ein eigenes Design, kein
Primitiv-Fallback mehr.

### Zwei Testfehler, die behoben wurden (als Muster nützlich)

- **Welle J**: Die Prüfung verlangte, dass nach dem Eingliedern *keine* Station mehr der Rumpffraktion
  gehört. Der Vorgang lässt aber Nicht-Hauptquartier-Stationen übrig. Zugesichert ist nur: keine
  KI-Fraktion mehr + Sitz nicht mehr ihrer. Prüfung auf genau das reduziert.
- **Welle L**: Der Fondstext wurde wörtlich gegen `"Händlerfonds: 123"` geprüft — eine fest
  verdrahtete Zahl aus einem alten Teststand. Der Fonds zeigt eine echte Zahl. Prüfung auf Struktur
  umgestellt (Beschriftung, Betrag mit Einheit, Deckel, Kapazitätszeile).

---

## 3. Erledigt: Schürfer und leere Erzlager (Erzmix + 65 Schürfer)

**Korrektur der früheren Diagnose:** `MinerSystem.CrowdPenalty` senkt **nicht** den Wirkungsgrad. Es ist nur ein Abschlag in der
Feldwahl (`BestMine`, Herdenschutz). Die Rechnung „~45 % Wirkungsgrad, voll wären 10,2 Erz/Tick" war falsch; den Abschlag zu senken
würde nur mehr Schürfer auf dieselben Felder schicken.

Gemessen (Seed 11, 40 000 Ticks): Schürfer sind 83–87 % der Zeit unterwegs, das Abbauen selbst ist kurz. Mehr Schürfer helfen wenig
(55 → 65 → 75: abgeliefert 183 110 → 195 519 → 202 522; mit Seed 2 fast nichts). Den Stahlwerken fehlte in 59 % der Messzeit Eisenerz,
weil der Metallasteroid nur 35 % Eisen, aber 15 % Titan lieferte — Titanerz war im Überfluss (0,43× Basis).

**Umgesetzt:** Metallasteroid Eisen 3,5 → 4,0, Titan 1,5 → 1,0 (Kupfer 5 unverändert) und `maxMiners` 55 → 65. Rückgängig über
`ForschungsboniTests.RevertResearchEffects` (Referenz-Hash-Tests) und in der Migrationsbasis. Ein stärkerer Mix (4,5 / 0,5) versorgte die
Stahlwerke noch besser, ließ aber die Farmen austrocknen (18,6 % statt 12,7 % der Proben ohne Wasser): mehr Stahl zieht Energie von den
Wasserwerken ab. Mit 4,0 / 1,0: 11,0 %.

| Seed 11 | vorher 40k | nachher 40k | vorher 80k | nachher 80k |
|---|---|---|---|---|
| Erz abgeliefert | 183 110 | 211 700 | 373 520 | 416 000 |
| Stahlwerk ohne Zutaten | 59 % | 47 % | 61 % | 39 % |
| Kupferhütte ohne Zutaten | 50 % | 38 % | 52 % | 44 % |
| Export Konsumgüter | 6 431 | 8 340 | 16 454 | 19 321 |
| Export Luxusgüter | 1 519 | 2 150 | 4 491 | 5 304 |

Seed 2 (40k): Stahlwerk 55 % → 43 %, abgeliefert 197 170 → 212 689. Alle Läufe „Preise im Zielbereich", Karte zusammenhängend.
Offen bleibt: Kupferhütten und Platinraffinerien warten noch 40–60 % der Zeit auf Erz; Schürfer verbringen die meiste Zeit auf dem Weg.

## 4. Offen: die 250-MB-Logschleife im Himmel (nicht diagnostiziert)

**Beobachtung:** Ein `--ui-shots`-Lauf in einem frischen Git-Worktree schrieb **250 MB Log in
8 Minuten** und wirkte eingefroren. Im Log stand pro Bild ein `Error loading resource:
'res://assets/skyboxes/desert_planet.jpg'` samt C#-Backtrace aus
`SkyboxView.Apply` ← `SkyboxView._Process`.

**Was daran falsch war:** Der Worktree hatte keine importierten Assets (`.godot/imported/` fehlte).
Nach `--import` trat der Fehler nicht mehr auf. Die Datei war da, nur nicht importiert.

**Was NICHT stimmt:** Ein Fix in `SkyboxView.Apply` (Schlüssel nach gescheitertem Laden als
„versucht" merken) wurde eingebaut und wieder **verworfen** — der betroffene Pfad (Zeile ~178–190)
ist praktisch unerreichbar, weil das Manifest einen Schlüssel nur aufnimmt, wenn
`ResourceLoader.Exists(Dir + file)` vorher true war. Der Fix war wirkungslos.

**Offene Frage:** Kann dieselbe Schleife im ausgelieferten Spiel auftreten (z. B. wenn ein Nutzer
eine Skybox-Datei löscht, ohne das Manifest anzupassen)? Unbekannt. Wer es angeht: erst reproduzieren
(Manifest-Eintrag auf eine nicht existierende Datei zeigen lassen, die `ResourceLoader.Exists` als
vorhanden ansieht), dann messen — nicht wie hier auf Verdacht patchen.

---

## 5. Offen: Grafik

Der letzte Schritt hat Tonemapping und Glow-Grundwerte gesetzt (Commit `ee30f94`). **Nicht** getestet:

- `GlowBlendMode.Additive` — genau dieser Parameter war der Verdächtige eines früheren Absturzes
  (Build grün, `--ui-shots` lief, der nächste `--model-shots`-Lauf starb). Wer ihn testet: **isoliert**,
  eine Änderung, danach `--ui-shots` **und** `--model-shots` prüfen, bei Absturz sofort zurücknehmen.
- `ModelShots.cs` baut eine eigene `Godot.Environment` mit eigener Skybox. Änderungen an
  `Main.BuildEnvironment()` sind dort **unsichtbar** — Sichtprüfungen am Modell-Shot taugen deshalb
  nicht als Beleg für die Spielgrafik. Für das echte Spiel `--ui-shots` nehmen.
- Der mobile Renderer kann kein SSAO/SSR/SDFGI/Volumetric Fog. Diese zu setzen ist wirkungslos oder
  Absturzursache.

---

## 6. Offen: Grafik-Pipeline für Modelle

- Die `.glb`-Dateien sind **nicht bit-reproduzierbar**: ein erneuter Blender-Lauf kann einzelne Bytes
  ändern (gemessen: 36 von 162 028 Bytes bei `bandit_seat`, JSON-Chunk und Materialien identisch).
  Für Diffs `verify_ships.py` / `verify_stations.py` nehmen, nicht `git diff` auf die Binärdateien.
- `docs/{ships,stations}/*.png` sind per `.gitignore` ausgenommen. Wer einen Worktree entfernt,
  verliert die dort gerenderten Vorschaubilder — im Hauptbaum neu bauen mit
  `blender --background --factory-startup --python tools/blender/build_ships.py -- --only k1,k2`
  (bzw. `build_stations.py`).
- `--only` schreibt `ships.json`/`stations.json` **neu**. Danach `git diff --stat` prüfen, dass keine
  bestehenden Einträge verloren sind.
- `tools/SpaceSim.PlayerBot` und `tools/SpaceSim.Balance` zielen auf net10.0, `src/SpaceSim.Core` auf
  net8.0, Godot auf net9.0. Gebaut wird mit SDK 10.x (`~/.dotnet/dotnet` oder `/usr/share/dotnet`).
  Das SDK 8 unter `~/.dotnet` bricht mit `NETSDK1045` ab.

---

## 7. Offen: aus `PROJEKTSTAND.md` (unverändert gültig)

- **Balance im Endspiel:** Der Handel hängt dauerhaft am Händlerzuschuss (etwa 27 % des Umsatzes).
  Welle R hat die Ausbau-Anzeige ehrlich gemacht und die Wartungsersparnis eingebaut; die
  Grundbalance ist offen.
- **Test auf einem echten Handy:** Bedienung, Leistung, Speicher — bisher nur headless und Desktop.
- **Langzeitmotivation:** mehr Forschungsprojekte, eine Geschichte, Kampagnenziele.
- **Ausbau-Liste:** Punkt 7 (Forschung) Teil 1 erledigt: 10 neue Projekte mit Boni und Sprungtechnik
  (`docs/FORSCHUNG.md`). Offen: Ware „Medizin“, früher Zugang, Rückschritt, KI nutzt Sprungantriebe.

---

## 8. Prüfstand zum Abschluss dieser Sitzung

```
main = ee30f94, main...origin/main = 0/0, Arbeitsbaum sauber
2114 xunit-Tests          2114 grün
Selbsttest ab Stufe 0     SELFTEST OK, 0 Fehler (--fixed-fps 60)
Balance Seed 11, 40k      Preise im Zielbereich, Karte zusammenhängend
Schiffsmodelle            34/34 mit eigenem GLB
Stationsmodelle           40/40 mit eigenem GLB
```
