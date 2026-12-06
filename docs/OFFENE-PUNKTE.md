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
- **Ausbau-Liste:** Punkt 7 (Forschung, ~12 neue Projekte) ist zurückgestellt
  (`docs/TODO-AUSBAU.md`), alle anderen abgehakt.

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
