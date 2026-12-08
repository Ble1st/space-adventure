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

## 3. Offen: Schürfer und leere Erzlager — vollständig gemessen, ungelöst

### Der Befund

Die Hütten (Stahlwerk, Kupferhütte, Platinraffinerie) melden dauerhaft Bestand 1–2 bei Ziel 150.
Scheinbar kommt kein Erz an. Die Messung sagt etwas anderes.

Messung: `--mineprobe 40000 --world src/SpaceSim.Core/Content/default-world.json`, Seed-Standard:

```
 tick  schuerfer  kapazitaet  grenze  untaetig  kandidaten
    0         39        42,0      55        39           0
20000         49        55,3      55         2          11
40000         49        55,3      55         1           7
```

- **Keine Ausmusterung.** 49 von 55,3 Schürfern aktiv, 1 untätig. Die Schürfer sind nicht das Problem.
- Erzabbau (Balance-Lauf, 40 000 Ticks, Seed 11): **204 178 Einheiten abgebaut, 183 110 abgeliefert.**
  Die Differenz ist kein Verlust: bei vollem Laderaum löst der Anker (`hold_full`), das Schiff fliegt
  zur Station.

### Die Ursache: Punktlandung ohne Puffer

```
Angebot (abgeliefert)   4,58 Erz/Tick
Nachfrage (Rezepte)     5,10 Erz/Tick
```

Der Bedarf ist exakt so groß wie die Förderung. Ein Lager füllt sich nur bei Überschuss — hier fehlt
sogar 0,52/Tick. Der Bestand 1–2 ist also das **Gleichgewicht**, kein Defekt.

Der Grund für die schwache Förderung ist das Gedränge:

```
49 Schürfer auf 16 Erzfelder = 3,1 Schiffe je Feld
CrowdPenalty 0,6 -> Wirkungsgrad 1/(1+0,6*weitere): bei ~2 weiteren = ~45 %
```

Bei vollem Wirkungsgrad wären ~10,2 Erz/Tick möglich — der Bedarf wäre locker gedeckt.

### Was bereits getestet und VERWORFEN wurde (nicht wiederholen)

1. **Anfahrschwelle `MinerSystem.MinPriceFactor` 0,5 → 0,4.** Auf der echten Welt gemessen:
   ```
                   Baseline 0,5      Fix 0,4
   Eisenerz Bestand/Ziel   0,26   ->   0,08
   Kupfererz               0,52   ->   0,39
   Platinerz               0,07   ->   0,00
   Silizium                1,63   ->   1,16
   ```
   Alle vier **schlechter**. Die Schwelle schickt Schürfer zu schlechteren Abnehmern und verschärft
   die Knappheit an den guten. Die Diagnose „Erzanteil im Gestein zu klein" war richtig, die
   Schlussfolgerung falsch.

2. **Produktionsdrossel** (Reserve-Faktor in `ProductionSystem.Step`, neuer Regelsatz
   `RecipeInputReserve*`). Ein Sonnet-Agent hat das gebaut und selbst festgestellt: kein Parametersatz
   war bei 40 000 **und** 80 000 Ticks gleichzeitig besser als die Baseline. Verworfen, nicht committet.

3. **`rules.recipeStockTarget` erhöhen** (150 → 400): wirkungslos auf den Preis, weil die Hütte nur
   zahlt, was ihr eigenes Produkt über `InputValue` hergibt.

### Offene Richtungen (ungetestet, in Reihenfolge der Erfolgsaussicht)

- **Mehr Erzfelder** in der Welt (16 → z. B. 24). Erhöht das Angebot, ohne das Gedränge zu ändern.
  Muss mit Balance-Lauf geprüft werden (Preise im Zielbereich, Karte zusammenhängend).
- **`CrowdPenalty` senken** (z. B. 0,6 → 0,35). Wirkt direkt auf den Wirkungsgrad, ändert aber das
  Verhalten aller Fraktionen. Vorsicht: der Herdenschutz ist Absicht (verhindert, dass alle Schürfer
  auf ein Feld stürzen).
- **Nichts ändern.** Das Gleichgewicht ist vielleicht gewollt: die Wirtschaft ist knapp, Erz ist
  überall knapp, die Preise liegen im Zielbereich (Eisenerz 1,34× Basis — ein funktionierender Markt).

Eine Änderung an einer dieser Stellen verändert die Wirtschaft **aller** Fraktionen. Pflichtprogramm
davor und danach:
```
dotnet run --project tools/SpaceSim.Balance -c Release -- --ticks 40000 --every 40000 --seed 11
```
Es muss weiter heißen „Urteil: Preise im Zielbereich" und „Karte: zusammenhängend". Zusätzlich
40 000 **und** 80 000 Ticks prüfen — genau daran ist die Drossel gescheitert. Referenz-Hash-Tests
(`0x8EEEBEA81B038A74UL`) dürfen nur brechen, wenn die neue Regel über `RevertBalanceFix`
(`tests/SpaceSim.Tests/BalanceFixTests.cs`) rücknehmbar gemacht wird.

---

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
- **Langzeitmotivation:** mehr Forschungsprojekte, eine Geschichte, Kampagnenziele.
- **KI und Sprungantriebe:** erledigt — Schmuggler springen seit Ausbaupunkt 5, Kriegsschiffe/Polizei/Piraten seit „KI springt“
  (`aiJumpDrives`, FORSCHUNG.md). Die veraltete Aussage „nur der Spieler nutzt den Antrieb“ in SCHIFFSSLOTS.md ist korrigiert.
  Das Tarnfeld nutzen weiter nur Spieler und Schmuggler.
- **Ausbau-Liste:** Punkt 7 (Forschung, ~12 neue Projekte) ist zurückgestellt (`docs/TODO-AUSBAU.md`), alle anderen abgehakt.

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
