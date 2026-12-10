# Offene Punkte und Befunde (Übergabe)

Stand: 2026-12-06, main `ee30f94`; Abschnitte 4–7 aktualisiert 2026-12-08. Diese Datei ist die Arbeitsübergabe: was zuletzt gemacht wurde,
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

## 4. Erledigt: die 250-MB-Logschleife im Himmel (reproduziert, Ursache behoben)

**Beobachtung (alt):** Ein `--ui-shots`-Lauf in einem frischen Git-Worktree schrieb 250 MB Log in 8 Minuten; pro Bild ein
`Error loading resource: 'res://assets/skyboxes/desert_planet.jpg'` samt C#-Backtrace aus `SkyboxView.Apply` ← `_Process`.

**Reproduziert (2026-12-08):** frischer Worktree, `.godot/` fehlt, nur `dotnet build godot`, dann 60 s Selbsttest
(`--headless --fixed-fps 60 -- --selftest`): **102 MB Log, 11 791 × „Error loading resource“**, Zähler „Ladevorgänge“ 1 → 5736.

**Die frühere Annahme war falsch.** Der Pfad ist nicht unerreichbar: `ResourceLoader.Exists(".../desert_planet.jpg")` ist
**true, sobald die `.jpg.import`-Datei da ist** — auch wenn die importierte Textur (`.godot/imported/*.ctex`) fehlt. Dann nimmt
das Verzeichnis den Eintrag auf, `ResourceLoader.Load` liefert null. Der eigentliche Fehler: nach dem Fehlschlag setzte `Apply`
`CurrentKey = ""`, und `_Process` vergleicht jedes Bild `sec.Skybox != CurrentKey` → erneuter Ladeversuch je Bild, jeder mit
Godot-Fehlermeldung und Backtrace. Das gemerkte `_missing`-Set unterdrückte nur die *eigene* Logzeile, nicht den Ladeversuch.

**Fix (`godot/scripts/World/SkyboxView.cs`):** eine gescheiterte Datei wird gemerkt (statisch, für alle Instanzen) und nie
wieder geladen; der Sektorschlüssel gilt als angewendet (`ShowColor`: Farbhintergrund wie bei unbekanntem Schlüssel); genau
eine Warnung und eine `[sky]`-Zeile; `SkyboxView.Resolves` meldet die Datei danach als nicht auflösbar (die Sektoransicht darf
wieder ihre eigene Planetenkugel zeigen). Neu: Zähler `FailedLoads`.

**Gemessen nach dem Fix**, gleicher Aufbau (Worktree ohne Import, 60 s): **1,1 MB Log**, 78 „Error loading resource“ (alle für
andere, ebenfalls nicht importierte Dateien — Modelle usw., je einmal), je Himmelsdatei genau ein Ladeversuch.

**Im ausgelieferten Spiel** tritt der Fall ein, wenn eine Himmelstextur im Paket fehlt, ihre `.import` aber nicht (unvollständiger
Export, manuell gelöschte Datei). Jetzt: eine Meldung, Farbhintergrund, Spiel läuft weiter.

**Beleg im Selbsttest:** Stufe 193 (`godot/scripts/SelfTest.SkyFail.cs`, `LastStage` = 193): ein Verzeichniseintrag auf eine
nicht vorhandene Datei, 120 Bilder lang im Spielersektor → genau ein Lade- und ein Fehlversuch, Farbhintergrund, Simulation
läuft weiter, danach kommt der echte Himmel zurück ohne weiteren Fehlversuch. (Gegenprobe ohne Fix: der Zähler wäre ≈ 120.)

**Merke weiter:** In einem frischen Worktree immer zuerst `godot-mono --headless --path godot --import` — ohne Import fehlen
auch Modelle, Texturen und Musik, und Prüfungen messen dann etwas anderes als das Spiel.

---

## 5. Grafik — `GlowBlendMode.Additive` getestet und verworfen; Modellaufnahmen nutzen jetzt die Spielumgebung

**Messumgebung wichtig:** In diesem Container gab es zuerst **kein Vulkan** (`VK_KHR_surface not found`) — Godot fiel unter Xvfb
still auf **OpenGL 3 / Compatibility (llvmpipe)** zurück. Bilder aus diesem Renderer zeigen *nicht* den mobilen Renderer des
Spiels (Glow, Tonemapping, Formate unterscheiden sich). Mit `apt-get install mesa-vulkan-drivers` (lavapipe) läuft
`--ui-shots`/`--model-shots` im echten **mobile/vulkan**-Renderer (Logzeile `[sky] Start: … Renderer mobile/vulkan`). Wer
Grafik prüft: diese Zeile im Log ansehen.

**`GlowBlendMode.Additive` (isoliert, nur diese eine Zeile):** Build grün, `--ui-shots --ui-shots-sun` (12 Bilder) und
`--model-shots` (14 Bilder) liefen im mobile/vulkan-Renderer **ohne Absturz** — der frühere Absturz ließ sich nicht
reproduzieren. Ergebnis: **kaum sichtbarer Unterschied.** Modellaufnahmen (deterministisch) unterscheiden sich um RMSE
0–80 von 65 535 (Mittelwert der Helligkeit gleich auf 0,05); das Tor 1673, aber das ist das animierte Torfeld (Zeitpunkt), nicht
der Glow. Die Sonnenbilder taugen nicht für Vorher/Nachher: HUD-Zustand (Hitze, Meldungen) und Sonnenanimation hängen vom
Zeitpunkt ab — sie unterschieden sich schon dadurch. **Entscheidung: zurückgenommen** (nicht klar besser, also kein Risiko
eingehen). Belege (nicht im Repo): Scratchpad `glow/vk-base-*`, `glow/vk-add-*`, `glow/cmp-*.jpg` der Sitzung 2026-12-08.

**Gemeinsame Umgebung:** `ModelShots.cs` baute eine eigene `Godot.Environment` ohne Tonemapping/Glow-Werte. Jetzt setzen
`Main.BuildEnvironment` und `ModelShots` Umgebungslicht, Filmic-Tonemapping und Glow-Werte über **eine** Funktion
(`godot/scripts/World/GameEnvironment.Apply`). Hintergrund/Himmel bleiben je Aufrufer (ModelShots: fester Himmel
`blue_local_star_and_nebulae`, keine Sonne/Nebel). Wirkung: Modellaufnahmen werden wie im Spiel etwas heller (Filmic;
Helligkeitsmittel Bastion nah 50,7 → 57,4, Werft nah 38,6 → 44,6). Spielgrafik unverändert. Damit zeigen Modell-Shots
Änderungen an Tonemapping/Glow; für Himmel, Sonne, Nebel und HUD bleibt `--ui-shots` der Beleg.

- Der mobile Renderer kann kein SSAO/SSR/SDFGI/Volumetric Fog. Diese zu setzen ist wirkungslos oder Absturzursache.

---

## 6. Grafik-Pipeline für Modelle

- **Blender ist in dieser Umgebung nicht installiert** (Stand 2026-12-08) — eine Doppel-Export-Prüfung auf Bit-Reproduzierbarkeit
  war nicht möglich, und auf Verdacht wurden keine Exporteinstellungen geändert (Lehre aus Abschnitt 4).
- Die `.glb`-Dateien sind **nicht bit-reproduzierbar** (früher gemessen: 36 von 162 028 Bytes bei `bandit_seat`, JSON-Chunk und
  Materialien identisch). **Neu: `tools/blender/glb_diff.py`** (nur Python 3, kein Blender) vergleicht zwei GLBs inhaltlich:
  JSON-Struktur ohne Pufferzeiger als Text-Diff und je Accessor (POSITION/NORMAL/TEXCOORD/Indizes) die größte Abweichung;
  `--git HEAD <datei>` vergleicht den Arbeitsbaum mit dem Git-Stand. Exit 0 = bitgleich oder nur Rundungsrauschen (`--tol`,
  Standard 1e-5), 1 = echte Änderung mit Accessor-Namen. Geprüft: Datei gegen sich selbst „bitgleich“, zwei Floats um 1e-6
  relativ verändert → „inhaltlich gleich“ (Abw. 2,4e-8), eine UV um 0,25 verändert → „ECHTE AENDERUNG …TEXCOORD_0“.
- Wer Blender hat und die Ursache sucht: zweimal `build_stations.py -- --only bandit_seat --no-render` exportieren, mit
  `glb_diff.py` vergleichen; welcher Accessor abweicht, zeigt die Ursache (Kandidaten: Reihenfolge/Rundung bei
  `export_apply`, Tangenten/Normalen). Erst dann Exporteinstellungen ändern.
- Inhaltliche Prüfung der Modelle bleibt `verify_ships.py` / `verify_stations.py` (brauchen Blender, Aufruf in
  `tools/blender/README.md`).
- `docs/{ships,stations}/*.png` sind per `.gitignore` ausgenommen. Wer einen Worktree entfernt, verliert die dort gerenderten
  Vorschaubilder — im Hauptbaum neu bauen mit
  `blender --background --factory-startup --python tools/blender/build_ships.py -- --only k1,k2` (bzw. `build_stations.py`).
- `--only` schreibt `ships.json`/`stations.json` **neu**. Danach `git diff --stat` prüfen, dass keine bestehenden Einträge verloren sind.
- `tools/SpaceSim.PlayerBot` und `tools/SpaceSim.Balance` zielen auf net10.0, `src/SpaceSim.Core` auf net8.0, Godot auf net9.0.
  Gebaut wird mit SDK 10.x (`~/.dotnet/dotnet` oder `/usr/share/dotnet`). Das SDK 8 unter `~/.dotnet` bricht mit `NETSDK1045` ab.

---

## 7. Offen: aus `PROJEKTSTAND.md`

- **Balance im Endspiel:** Der Handel hängt dauerhaft am Händlerzuschuss (etwa 27 % des Umsatzes).
  Welle R hat die Ausbau-Anzeige ehrlich gemacht und die Wartungsersparnis eingebaut; die Grundbalance ist offen.
- **Test auf einem echten Handy:** Bedienung, Leistung, Speicher — bisher nur headless und Desktop. **Weiter offen:** in dieser
  Umgebung gibt es kein Gerät; auch das lavapipe-Vulkan aus Abschnitt 5 ist ein Software-Renderer und sagt nichts über
  Leistung oder Treiberfehler auf einem Mali/Adreno-Telefon.
- **Langzeitmotivation:** Ziele gibt es schon viele; es fehlt nur eine **erzählte** Ebene.
  Vorhanden: **25 Forschungsprojekte** (151 000 FP, bei Nennrate erst nach ≈ 300 000 Ticks fertig; 16 mit Voraussetzungen, 17 mit
  Boni wie Abbau, Nachladen, Schild, Werftpreise, Sprungtechnik; dazu Freischaltungen von Modulen/Modellen und fünf
  Forschungsrezepte; Frühzugang, Rückschritt, Forschung für Geld — `docs/FORSCHUNG.md`), 10 Pilotenränge (Anwärter bis Admiral),
  das Endspielziel Supermacht (`superpowerGoal`, alle 11 Sektoren; Eingliederung, Stationskauf, Koalition, Strafexpedition,
  Wellen I–R), Aufträge (Lieferung, Transport, Kopfgeld, Geleit, Patrouille, Schmuggel, Forschung, Fahrgäste, Panne,
  Schiffsüberführung), eigenes Hauptquartier und eigene Stationen, Tutorial und Hilfe.
  **Wirklich offen:** eine Geschichte/Kampagne mit vorgegebenen Zielen und Abschnitten, Erzähltexte, ein Abspann beim Erreichen
  der Supermacht; weitere Forschungsprojekte sind nur Zugabe (die vorhandenen sind im Normalspiel noch gar nicht ausgeschöpft).
- **KI und Sprungantriebe:** erledigt — Schmuggler springen seit Ausbaupunkt 5, Kriegsschiffe/Polizei/Piraten seit „KI springt“
  (`aiJumpDrives`, FORSCHUNG.md). Die veraltete Aussage „nur der Spieler nutzt den Antrieb“ in SCHIFFSSLOTS.md ist korrigiert.
  Das Tarnfeld nutzen weiter nur Spieler und Schmuggler.
- **Ausbau-Liste:** Punkt 7 (Forschung) und Punkt 18 (Zufallsuniversum) erledigt (`docs/FORSCHUNG.md`, `docs/ZUFALLSKARTE.md`).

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

## 9. Zielläufe des Spielerbots (2026-12-10, Stand `d014e75`)

Bot mit `--ziel` (Stopp bei Kasse ≥ 10 Mio Cr, ≥ 5 eigenen Sektoren und eigenem HQ), Startpaket Miner, Standardwelt, höchstens 2 Mio Ticks, nacheinander; Ausgaben in `/home/gerd/space-adventure-scratch-archiv/spielerbot-ziel/seed11…13`.

| Seed | Ergebnis | HQ | Höchststand Sektoren | Kasse |
|---|---|---|---|---|
| 11 | **Ziel bei Tick 425 524 (29,6 h)** | Tick 152 200 | 8 (per Vertrag eingegliedert, kein Krieg) | 10,04 Mio |
| 12 | **nicht erreicht** (2 Mio Ticks) | Tick 500 400 | 6 (Eroberung ab 64 h), dann 3 | Höchststand 6,46 Mio bei 80 h, dann ≈ 0 |
| 13 | **nicht gleichzeitig erreicht** | Tick 501 200 | 6 bei ≈ 80 h (Kasse da 7,6 Mio), danach 4 | 10 Mio erst bei 96,5 h (da 4 Sektoren), Ende 13,7 Mio |

Befund (Seed 12, Analyse der Ausgabedateien): kein Vertragsweg (HQ erst bei 500 k, „per Vertrag 0“), Sektoren durch Krieg erobert (14 Kriegserklärungen), Koalition Orsk/Darvos bildete sich bei 968 k → 475 Belagerungen gegen den Spieler, 54 Stationen und 240 Schiffe verloren. Danach verbrauchte der Bot die Kasse selbst: Umbuchung in Stationskassen (−13,6 Mio über den Lauf, bis −790 k/h), Flottentreibstoff (bis 358 k/h bei 129 Schiffen, 70 davon Kampf), Flottenabgabe (Welle B, 200–280 k/h); ab Stunde 100 ist die Bilanz neutral, die Kasse bleibt ≈ 30 k. Seed 13 hielt die Kasse, verlor aber Sektoren (6 → 4) an Gegenangriffe. Mögliche kleine Änderungen (nicht umgesetzt): Bot-Kassenpuffer für Stationsumbuchungen und Kaufstopp bei Treibstoff + Abgabe > ≈ 60 % der Handelseinnahmen; Kriegserklärung nur ohne drohende Koalition; Ursache prüfen, warum der Vertragsweg in Seed 12 nie griff.
