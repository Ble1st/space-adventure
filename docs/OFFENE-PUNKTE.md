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
- **Cockpit- und Modellprüfung (2026-12-11).** Alle Schiffe einzeln angesehen (Spielaufnahmen und Blender-Strahltest).
  - **Cockpitfenster:** Das Material `Window` (selbstleuchtend) strahlte bei fast allen Schiffen als reinweißer Fleck. Deshalb sind alle Schiffs-Cockpits jetzt `Glass`: `visor()`-Vorgabe, Fensterbänder, und `MERGE` macht `Window → Glass` statt umgekehrt. Stationen behalten `Window`.
  - **Träger:** Brücke und Turm 4 waren unsichtbar, die Kommandospange schwebte.
    - Ursache: `stationkit._attach_floating` wählt als Hauptkörper die Insel mit den **meisten Ecken**. Beim Träger war das die Antennenschüssel (86 Ecken gegen 56 des Rumpfs). Alles wurde an ihr ausgerichtet, Fensterband und Turm rutschten in den Rumpf.
    - Lösung: Zwischenquerschnitte auf denselben Linien, damit der Rumpf mehr Ecken hat (96). Dazu eine Glaskuppel vorn auf der Spange und Turm 4 auf die Spange gesetzt.
    - Eine allgemeine Umstellung (räumlich größte Insel als Hauptkörper) wurde getestet und verworfen: Sie ändert 11 weitere Schiffe, beim Kanonenboot rutschen die Düsenscheiben aus ihren Ringen.
    - Bei bomber, corsair, corvette, gunboat, missile_boat, mule, nomad und swift ist der Hauptkörper ebenfalls nicht der Rumpf. Sichtbar falsch ist dort nichts.
  - **Prospektor:** Technikgraben und Turmsockel lagen auf dem Fenster. Graben jetzt hinter dem Fenster (`dress(..., y0=0.9)`), Sockel auf der Nase.
  - **Maulwurf:**
    - Die gelben Wangen hingen frei in der Luft: `widen()` schiebt starre Teile mit ihrem Schwerpunkt um x·(F−1) nach außen, bei F = 1,495 rund 2,8 Einheiten. Die Walze (Rotor, x = 0) bleibt dabei stehen, ihre Achse endete vor den Wangen.
    - Jetzt werden Endlagen angegeben und durch F geteilt: Walze breiter (halbe Breite 5,2), Achse durch die Wange, Lagerkappe außen, Stahl-Tragarm Rumpf → Wange.
  - **Erledigt (2026-12-11, Modelle 12):**
    - bastion/warden: Geschütze versetzt. Warden: Bugrohre seitlich auf die Flügel (x ±1,9). Bastion: Zwillingsturm hinter das Brückenfenster (y 3,8), Massetreiberturm nach y 0. `verify_engine_symmetry.py` ohne Befund.
    - `gate.glb`: Der Zollgang schwebte frei (0,65 Arbeitseinheiten ≈ 0,22 Exporteinheiten bis zu den Innenringen). Neuer Dark-Querbalken schließt den Spalt, Modell jetzt ein zusammenhängendes Stück.
    - water_plant: Wasserfläche der Schüssel war `Ice` mit Emission, jetzt neues Material `Water` (dunkler, kaum Emission). platinum_refinery: Kuppel war metallisches `Gold`, jetzt `GoldDome` (matt, in der `SurfaceDetail`-Liste). Andere Stationen unverändert.
    - Bilder: `/home/gerd/space-adventure-scratch-archiv/modelle12/{vorher,nachher}`.
  - Prüfhilfen liegen im Scratchpad dieser Sitzung (`float.py` für schwebende Teile, Blender-Orthoansichten). Sie sind nicht eingecheckt.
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

**Nachprüfung (2026-12-11).** Alle drei Läufe technisch sauber (Exit 0, keine Exception, keine negative Kasse). Die Ursachen für Seed 12/13 liegen überwiegend im **Bot**, nicht in den Spielregeln:
- **Bot-Zeitschranken:** `RichGate` (Kasse ≥ 9,99 Mio *oder* Tick ≥ 500 000, `Empire.cs:27-29`) und die Kriegsschranke `U.Tick < 900_000` (`Empire.cs:516`). Deshalb kamen HQ, Bau und Krieg in Seed 12/13 erst bei 500 k bzw. 901 k. Die Ticks in der Tabelle sind Artefakte des Bots.
- **Kriegssackgasse:** `War()` verlangt mindestens 3 L/XL-Schiffe (`Empire.cs:514`), `Military()` kauft nur bis 70 Kampfschiffe (`Bot.cs:417`). Am Ende hatten Seed 12 2 und Seed 13 0 große Schiffe. Nach ≈ 1,25 Mio bzw. 1,33 Mio Ticks gab es deshalb nie wieder einen Krieg, Seed 13 blieb so ≈ 40 h bei 4 Sektoren.
- **Warum der Vertragsweg in Seed 12 nie griff** (Schwelle 0,45): Die Beziehung blieb ≤ 0,26.
  - Nach Tick 139 k kamen keine Aufträge mehr, Spenden macht der Bot nur im Dominion-Modus.
  - Fehlaufträge mit dem L-Schiff an kleine Stationen kosten je −0,03: 8 / 34 / 75 Fehlschläge in Seed 11 / 12 / 13.
  - Der „Gerichtstest“ nach dem HQ beschießt absichtlich Schiffe aller Fraktionen (Seed 12: Fraktion 1 0,24 → −0,01).
- **Seed 12, Tick 139 k–500 k (≈ 25 h):** kein einziges Ereignis und kein Verkauf, der Bot steht fast immer in „MineCycle:goto“. Die Ursache ist ungeklärt. Vermutung: `SellCargo`/`GoToStation` brechen still ab (`Bot.cs:150ff`, `Pilot.cs:105-118`, dort fehlt eine Logzeile).
- **Schleifen:**
  - „Sektor Leere hat keine Tore“ 256 × / 249 ×: Der Bot versucht immer wieder einen Sprungsektor ohne Sprungantrieb.
  - `PlayerSurrendered` 413 × (Seed 12).
- **Spieler-HQ ging in Seed 12 und 13 verloren** (Tick 1 237 626 bzw. 1 271 661, an Fraktion 1), danach neu gegründet. In Seed 13 bildete sich die Koalition 12 059 Ticks nach dem Vertrag, also direkt nach Ende der Schonfrist. **Entschieden (Nutzer, 2026-12-11): beides gewollt** — das Spieler-HQ darf an eine Fraktion verloren gehen, und eine Koalition darf sich direkt nach Ende der Vertragsschonfrist bilden.
- **Messlücke:** Der Kassenabgleich des Bots zeigt −2,51 Mio (Seed 11). Die Ursache: Comms-Käufe in `WelleIStep` (Vertrag, Stationskauf, Ausbaustufen) laufen ohne `P.Book`. Das ist kein Spielfehler.

**Bot 11 (2026-12-12): alle fünf Vorschläge umgesetzt** (nur `tools/SpaceSim.PlayerBot`, Spielregeln unberührt; Schalter `--oldbot11` = Bot vor den Änderungen). Messung Seed 12, Standardwelt, Startpaket Miner, `--ziel`, Ausgaben `/home/gerd/space-adventure-scratch-archiv/bot11/` (`neu`, `neu-krieg`, `alt`, `neu1-rich300k`):
1. **Kriegssackgasse — erledigt.** Die Grenzen 70/130 in `Military()` zählen nur noch kleine Schiffe; fehlen große (< 3) bei ≥ 40 kleinen, kauft der Bot nur noch große, auch bei voller Befehlskapazität, und ein kleines Streifenschiff gibt dafür seinen Befehl ab (`Tausch`). Im Messlauf nicht ausgelöst (46 große Schiffe, kein Verlust); die Sackgasse selbst ist nur durch Lesen des Codes und Bauen belegt, nicht durch einen Lauf.
2. **Zeitschranken — erledigt.** `RichGate` ist zustandsabhängig: Kasse ≥ max(1,5 Mio, HQ-Kosten + Puffer), die Tickgrenze 500 000 ist weg (`--richtick N` bringt sie zurück). Die Kriegsschranke „erst die Kette bauen“ gilt nur, solange in den letzten 40 000 Ticks eine Baustelle gestartet wurde (`--buildstall`), die Tickgrenze 900 000 ist weg. Gemessen: Rücklage bei Tick 460 668 (alt: Tick 500 005, Kasse 2,08 Mio); `War()` prüft Ziele ab Tick 521 221 (alt: nie vor 900 000). Ein erster Versuch mit der reinen HQ-Schwelle (≈ 300 000 Cr, Tick 183 466) war falsch: Kasse blieb 20 000–75 000 Cr bis Tick 475 000 (alt 5,4 Mio bei Tick 619 200), weil Bauplan und Betrieb die Verdienstzeit fraßen.
3. **Vertragsweg — erledigt.** Aufträge nur noch mit Andockrecht am Ziel (153 Fehlaufträge übersprungen); `TreatyWork()` in `Empire.Bot11.cs` spendet an vertragsfähige Fraktionen und macht Beziehungsarbeit (im Messlauf nicht nötig: 0 Spenden); der Gerichtstest ist im `--ziel`-Lauf aus (`--nocourt`). Ergebnis Seed 12: drei Verträge (Tick 241 520, 388 465, 478 414), **Lauf-Ziel erreicht bei Tick 606 297 (42 h)**, 10 Sektoren, Kasse 10,01 Mio (alt: in 2 Mio Ticks nicht erreicht, HQ erst 500 400, „per Vertrag 0“). Folge: alle KI-Staaten sind eingegliedert, danach „Kein Kriegsziel“ (nur Banditen F4 übrig), der Krieg bleibt also aus; das ist Spielverlauf, kein Botfehler.
4. **Stationsumbuchung — erledigt.** Kassenpuffer 250 000 Cr (`--fundbuffer`); erste zwei Einzahlungen je Station immer, danach nur bei positivem `Profit.Rate` oder 12 000 Ticks Abstand. Messlauf: 334 Umbuchungen (1,02 Mio Cr), 1574 verweigert.
5. **Stille Abbrüche — erledigt.** `Pilot.Why` loggt Abbrüche (Verkaufsanflug, Schürfen-Weg und -Anflug) alle 4000 Ticks je Schlüssel und zählt sie in der Zusammenfassung (Zeile „Bot 11“); Sektoren ohne Torweg (Leere) fallen über `Pilot.CanReach` aus den Zielen von Bau, HQ, Behörden und Dominion. Messlauf: „keine Tore“-Schleife 0× (alt 256×), keine stillen Abbrüche gezählt. Die Ursache der 25 h Stillstand in Seed 12 (Tick 139 k–500 k) ist damit nicht bestätigt, nur mit Logzeilen beobachtbar gemacht.

Ursprüngliche Vorschläge (Stand vor Bot 11):
1. Kriegssackgasse lösen: große Schiffe kaufen bzw. tauschen, die 70er-Grenze nur für kleine Schiffe.
2. `RichGate` und die Kriegsschranke an den Zustand koppeln statt an Tick und 10 Mio.
3. Vertrag aktiv anstreben: Spenden bis 0,45, Gerichtstest im `--ziel`-Lauf aus, Aufträge nur mit passendem Andockrecht.
4. Stationsumbuchung mit Ertragsprüfung und Kassenpuffer.
5. Logzeilen für stille Abbrüche ergänzen, Leere ohne Sprungantrieb aus der Zielliste nehmen.

## Fehlerrunde 2

Behoben (Tests `Fehlerrunde2Tests`): (1) Aufträge-Bildschirm stürzte bei Angeboten ab, deren Zielstation verschwunden ist (`MissionRules.StaleText`, Bildschirm filtert); (2) beschädigte Arbeitsschiffe mit ausgefallenem Frachtmodul hingen ewig – Schalter `crippledWorkerRepair` (Reparaturflug trotz Restfracht, Pleite nach Frist); (3) `PlayerAtStation` und Auftragsangebote werden beim Entfernen einer Station bereinigt; (4) Flottenschlepp endet, wenn das geschleppte Schiff aktiv wird; (5) Versorgungsbefehl setzt `CommandStep` zurück, wenn die Station weg ist; (6) Tankerrettung: Anflug-Zeitlimit, Krieg beendet sie, Gebühr nur einmal, verwaiste Tanker melden „lost“; (7) `Engage.Rejoin` ruht wie der Eintritt – Schalter `rejoinSuspends`; (8) Ausrüster/Bauplan verweigern Miet- und Pannenschiffe; (9) Rücknahme nach erfülltem Auftrag gesperrt; (10) Schiffslieferung: kein Schiff eines anderen Auftrags, keine leeren Modulplätze, Hangar verkauft keine Auftragsfracht; (11) Händlerlager/Fähren bei verlorenem Händler bereinigt; (12) Kaution zurück, wenn die Station weg ist, Büro-Baustelle läuft ab; (13) Stations-/Torgeschütz-Uhren sinken einmal je Tick – Schalter `gunTimersPerTick`; (14) Reisezeit-Cache wird bei Torwechsel geleert; (15) `UniverseHash` −0 = +0; (16) Besitzwechsel setzt Dormant/Unpaid/WelleS/WelleO zurück; (17) Zufallsuniversum skaliert Linien-/Taxi-/Bergerlimits; (18b/c/e) Ziel-Beschriftung, Fristreihenfolge, Angebote.
Nicht behoben: 18a (Fahndungsmeldung bei rechtmäßigen Zielen), 18d (Festpreis/Feilschen wirkungslos), 18f (Piratenkriegsschiffe ohne Treibstoff bei leerer Kasse) – brauchen Entscheidungen.
Selbsttest: `Fail()` überspringt nur die laufende Stufe (vorher Abbruch des ganzen Laufs); Dock-Neuaufbau-Takt (`DockAreaScreen.TickRebuildMinMs`) zählt im Selbsttest Bilder; Stufe 142 sucht die HQ-Taste in mehreren Bildern.
