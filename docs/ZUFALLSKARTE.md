# Zufallsuniversum (Ausbau Punkt 18, umgesetzt; frei einstellbar)

Stand 2026-12-08. Konzept vom 2026-11-19 (damals „nicht umsetzen“), umgesetzt nach Nutzerwunsch vom 2026-12-07 (docs/TODO-AUSBAU.md Punkt 18).
Ausbau 2026-12-08: frei einstellbar (bis 64 Sektoren, 2–10 Reiche, 0–4 Banditenfraktionen, 0–8 Piratengruppen, Rohstoffe, Ringe, Wurmlöcher,
Sprungsektoren, Schlängeligkeit, Angriffslust), Voreinstellungen, teilbarer Weltcode, Vorschau für die Oberfläche.

## Kurz
Unter „Neues Spiel“ wählt man **Standardkarte** (feste Karte aus `default-world.json`, bleibt Vorgabe) oder **Zufallsuniversum**. Der Generator
`src/SpaceSim.Core/Content/UniverseGenerator.cs` erzeugt aus Saat und Einstellungen (`UniverseGeneratorOptions`) eine `WorldDef` und schickt sie durch
den normalen `WorldBuilder.Build` — alle Regeln, Schalter und Prüfungen (Sprungsektoren, Sonnen, Exportsenken an Planeten, Forschungs-Totlauf,
Weglassen bei Regel aus) gelten unverändert. Die Standardwelt, alle Tests und Referenz-Hashes bleiben unberührt (Balance 20 000 Takte weiter
39A0644E00D43706).

## Einstellungen (`UniverseGeneratorOptions`, Datei `Content/UniverseGeneratorOptions.cs`)
| Eigenschaft | Bereich | Vorgabe | Wirkung |
|---|---|---|---|
| `Seed` | ulong | 1 | Saat der Karte, zugleich Welt-Seed der Wirtschaft |
| `Sectors` | 8–64 | 11 | Sektoren mit Toren (ohne Sprungsektoren) |
| `JumpOnly` | −1, 0–4 | −1 | torlose Sprungsektoren; −1 = zufällig 1–2 |
| `Empires` | 2–10 | 3 | KI-Reiche (Staaten/Gilden); Reich 1 ist Startsektor-Eigner des Spielers |
| `EmpireSectorsMin` | 1–64 | 2 | Mindestsektoren je Reich |
| `EmpireSectorsMax` | 0 oder ≥ Min | 0 | Höchstsektoren je Reich (0 = unbegrenzt); was keiner nimmt, bleibt herrenlos |
| `UnownedShare` | 0–0,6 | 0,1 | Anteil herrenloser Tor-Sektoren (Grenzland, Banditen-Ausdehnungsziel) |
| `MixedSizes` | bool | false | ein (ab 5 Reichen zwei) Großreich mit 3,5–4-fachem Gewicht neben kleinen Staaten |
| `BanditFactions` | 0–4 | 1 | etablierte Banditenfraktionen (Sitz, drei Werke, Kaperer, Schutzflotte) |
| `PirateGroups` | 0–8 | 2 | kleine Piratengruppen (Versteck + Kaperer) |
| `BanditLevel` | Normal/Strong/Supercharged | Normal | Banditenstärke (siehe unten) |
| `Resources` | Poor/Normal/Rich | Normal | Gürtel × 0,75/1/1,3, Erzfaktor × 0,75/1/1,3, Nachwachsen × 1,4/1/0,75, Gasdichte × 0,75/1/1,3, reich: jeder zweite Ein-Gürtel-Sektor bekommt einen zweiten, arm: Grenzsektoren nur ein Gürtel |
| `RingDensity` | 0–1 | 0,4 | Zusatztore über den Spannbaum (× Sektoren − 1; schlängelnd × (1 − 0,6 × Schlange)) |
| `WormholePairs` | −1, 0–8 | −1 | stabile Wurmlochpaare (−1 = 2; nur mit Regel `wormholes`) |
| `Snakiness` | 0–1 | 0 | 0 = kompakter Klumpen, 1 = lange Ketten und Äste mit vielen Sackgassen |
| `Aggression` | 0–1 | 0,3 | Angriffslust: Persönlichkeit (Aggression ≈ 0,15 + 0,7 × A ± 0,12, Kooperation ≈ 0,75 − 0,4 × A) und Startbeziehungen (≈ 0,4 − 0,65 × A, Nachbarn − 0,1 × A); 0,3 ≈ Standardwelt |

- `Issue()` prüft alle Werte und liefert einen deutschen Satz oder null (z. B. „Zu wenige Sektoren für die Reiche: …“, wenn
  Sektoren − Banditen − herrenlose < max(5, Reiche × Mindestsektoren)). Generator, Vorschau und Weltcode werfen `WorldFormatException` mit diesem Satz.
- `Normalized()` rundet die Kommawerte auf Hundertstel — so liegen sie im Weltcode, und der Generator rechnet immer damit (Code = dieselbe Welt).
- `Preset(UniversePreset, seed)`: **Klein** (9 Sektoren, 2 Reiche, 1 Banditen, 1 Piratengruppe, 1 Sprung, 1 Wurmloch), **Mittel** (16, 4 Reiche,
  1/2, 2 Sprung, 2 Wurmlöcher, Schlange 0,2), **Groß** (32, 6 Reiche ≥ 3 Sektoren gemischt, 2 Banditen, 4 Piraten, 3 Sprung, 3 Wurmlöcher, Schlange 0,3),
  **Chaos** (48, 8 Reiche gemischt, 20 % herrenlos, 4 Banditen entfesselt, 6 Piraten, reich, 4 Sprung, 6 Wurmlöcher, Schlange 0,7, Angriffslust 0,85).
  `TryPreset(name)` kennt klein/mittel/gross/groß/chaos (auch englisch).
- `Set(name, wert)` / `OptionNames` (sectors, jumponly, empires, empiremin, empiremax, unowned, mixedsizes, banditfactions, pirategroups,
  banditlevel normal|stark|super, resources arm|normal|reich, rings, wormholepairs, snake, aggression) und `FromArgs(dict)` (worldcode → preset → randomworld
  → Einzelwerte; null ohne randomworld/worldcode/preset) für Werkzeuge; `Describe()` = eine Zeile mit allen Werten und dem Code.

## Weltcode
`ToCode()` / `FromCode(code)` / `TryFromCode(code, out options, out fehler)`: Version (1), Saat als Varint, 15 feste Bytes (alle Werte, Kommawerte in
Hundertsteln), CRC-8; Crockford-Base32 in Vierergruppen, z. B. `045G-P003-0800-M001-0800-2A00-00F0-E` (Saat 11, Vorgaben). Beim Lesen sind
Kleinbuchstaben, fehlende Bindestriche und O/0, I/L/1 egal. Fehler mit Grund: leer, ungültiges Zeichen, zu kurz, zu lang, Prüfsumme falsch
(Tippfehler), Version unbekannt, Werte ungültig (der `Issue()`-Satz).

## Vorschau (für die Oberfläche)
`UniverseGenerator.Preview(options)` → `UniversePreview` (Datei `Content/UniversePreview.cs`) ohne Lageberechnung und ohne Simulation: `Sectors`
(`PreviewSector`: Id, Name, Rasterlage X/Y ≥ 0, Besitzer, `Kind` Empire/Unowned/Bandit/JumpOnly, Hauptstadt, Piratenversteck, Banditensitz, Planet,
Nebel, Maßstab, Stationen, Gürtel, Gasfeld, Werft, Farbe `#RRGGBB`), `Factions` (`PreviewFaction`: Id, Name und Kürzel wie im gebauten Universum, Art,
Farbe, Banditen, Hauptstadt, Sektorzahl, Aggression, Spielerstart), `Pirates` (Name, Kürzel, Versteck-Sektor), `Gates` und `Wormholes`
(`PreviewLink` A, B, Hauptroute), `PlayerSector`, `Width`/`Height` (Raster), `Stations`, `DeadEnds`, `Code`. Gleiche Saat und Werte ergeben genau die
Welt von `Generate` (Test). Farben: `FactionPalette.Hex(id, bandit)` (die ersten vier wie bisher auf den Karten; `MapOverlay.FactionColor` nutzt sie).
Zwei getrennte Zufallsquellen machen das möglich: eine für den Aufbau (Raster, Rollen, Besitz, Vorlagen, Namen), eine nur für die Lage im Sektor.

## Banditenstärke
`BanditLevel` erhöht beim Erzeugen die Startkasse jeder Banditenfraktion (× 1 + 0,75 × Stufe) und ihre Startkaperer (+ Stufe) und ruft
`UniverseGenerator.ApplyBanditLevel(rules, stufe)`. Diese Methode ruft, falls gesetzt, `UniverseGenerator.BanditLevelHook` (für die Entfesselt-Regeln der
Simulation: dort `BanditSurge.ApplyLevel` eintragen) — sonst hebt die Ersatzregel vorhandene Werte an: `BanditMaxRaiderUnits` + Stufe,
`BanditWarships` + Stufe, `MaxRaiderUnitsPerActor` + 0,5 × Stufe, Bau-Abklingzeit ÷ (1 + Stufe) (mind. 600), Ausdehnung früher (÷ (1 + Stufe)).

## Aufruf
- Core: `UniverseGenerator.Generate(seed, sectors)` / `Generate(options[, baseJson])` → `WorldDef`; `Build(options, startOption)` → `Universe`;
  `Preview(options[, baseJson])` → `UniversePreview`.
- Balance: `--randomworld SAAT` oder `--worldcode CODE` oder `--preset klein|mittel|gross|chaos` (mit `--randomworld` als Saat) und je Wert
  `--sectors`, `--jumponly`, `--empires`, `--empiremin`, `--empiremax`, `--unowned`, `--mixedsizes on|off`, `--banditfactions`, `--pirategroups`,
  `--banditlevel`, `--resources`, `--rings`, `--wormholepairs`, `--snake`, `--aggression`; die Ausgabe nennt die Einstellungen samt Code.
  (`--bandits on|off` bleibt der Regelschalter der Banditenfraktionen.)
- Spielerbot: dieselben Schalter (Inhalt aus `--world`; dafür die Standardwelt angeben).
- Spiel: Startbildschirm → „Neues Spiel“ → Taste „Feste Karte/Zufallsuniversum“, Taste „Saat …“, „− N Sektoren +“ (jetzt bis 64);
  dazu „Universum einstellen“ (Seite unten). Die Starttasten der Pakete schicken `newcode:<Weltcode>:<Paket>` an `Main` (der alte Befehl
  `newrand:<Saat>:<Sektoren>:<Paket>` geht weiter).
  Auf der Zufallskarte gibt es die drei regulären Pakete (Jäger, Händler, Schürfer), kein Tutorial und keine Testszenarien.

## Oberfläche: „Universum einstellen“ und Vorschau

Startbildschirm → „Neues Spiel“ → „Zufallsuniversum“ → **„Universum einstellen“** öffnet eine eigene Seite in der Menü-Schicht (Faktor der Ebene,
sicherer Bereich; Datei `godot/scripts/Ui/Screens/UniverseSettingsScreen*.cs`). Die Werte sind dasselbe Objekt wie die des Startbildschirms.

- **Einstellungen** (rollt): Voreinstellungen Klein/Mittel/Groß/Chaos (setzen alle Werte, die Saat bleibt; die passende ist markiert), Saat mit
  „Neu würfeln“, Weltcode (angezeigt, „Kopieren“ legt ihn per `DisplayServer.ClipboardSet` in die Zwischenablage), Eingabefeld für einen Code +
  „Übernehmen“ (Fehler aus `TryFromCode` stehen unten, z. B. „Prüfsumme falsch“). Dann jeder Wert mit −/+ (gesperrt an den Grenzen) bzw. Wahltasten,
  gruppiert: **Karte** (Sektoren, Sprungsektoren „zufällig“/0–4, Ringdichte, Schlängeligkeit, Wurmlochpaare „Vorgabe“/0–8), **Reiche** (Anzahl,
  Sektoren je Reich min./max. „unbegrenzt“, Herrenlos-Anteil, Angriffslust, Größen gleich/gemischt), **Banditen & Piraten** (Fraktionen, Gruppen,
  Stärke Normal/Stark/Entfesselt), **Welt** (Rohstoffe Arm/Normal/Reich). Kurze Erklärungen unter jeder Gruppe.
- **Fußzeile** (beide Ansichten): Prüfung aus `Issue()` („Ungültig: …“ rot, sonst „Gültig · Saat · Sektoren · Reiche“ oder die letzte Meldung),
  Startpaket Jäger/Händler/Schürfer, „Vorschau“ bzw. „Einstellungen“, „Starten“. Solange ungültig sind „Vorschau“ und „Starten“ gesperrt.
- **Vorschau**: Karte aus `UniverseGenerator.Preview` (nur neu erzeugt, wenn sich der Weltcode ändert) — Sektoren im Raster in Besitzerfarbe, Tore
  (dick = Hauptroute), Wurmlöcher gestrichelt violett, Sprungsektoren als gestrichelter Ring, Nebel als violetter Hof, Planet als kleiner Punkt,
  Hauptstadt als Raute, Banditensitz als Kreuz, Piratenversteck als rotes Dreieck, Startsektor mit cyanfarbenem Ring und „Start: …“. Namen stehen
  ohne Überlappung (Beschriftungs-Layout): Start, Auswahl, Hauptstädte und Banditensitze immer, die übrigen nur bei großen Feldern — bei 64 Sektoren
  heißt das: Sektor antippen nennt ihn (Zeile unter der Karte: Besitzer, Hauptstadt, Planet, Nebel, Werft, Stationen, Gürtel, Tore). Zoom „+“/„−“
  (bis 4×) mit Verschieben per Zug, „Alles“ passt wieder ein. Rechts (rollt): Zahlen (Sektoren, Sprungsektoren, Tore, Wurmlöcher, Sackgassen,
  Stationen), Legende mit den gleichen Zeichen, Fraktionen (Farbe, Name, Kürzel, Art, Sektoren, Sitz, „dein Start“), Piratengruppen mit Versteck.
  „Neu würfeln“ im Kopf: neue Saat, Werte bleiben.
- Zurück-Taste: Vorschau → Einstellungen → Startbildschirm.
- **Gemerkt** in `user://settings.cfg`, Abschnitt `universe` (`random`, `code`, `package`; Prüfläufe `settings-test.cfg`), `godot/scripts/Game/UniverseSettings.cs`.
  Jede Änderung speichert sofort (ungültige Werte als leerer Code → beim nächsten Start Vorgabe).
- Prüfung: Selbsttest-Stufe 195 (`SelfTest.UniverseSettings.cs`, echte Tipps), ui-check-Zustände `startpakete-zufall`, `universum-einstellungen`,
  `universum-ungueltig`, `universum-vorschau`, `universum-vorschau-64`, `universum-vorschau-zoom`.
- Schwächen: kein Kneifen zum Zoomen (nur Tasten); die Banditenstärke wird erst mit `BanditLevelHook` wirksam; die Vorschau rechnet bei 64 Sektoren
  im Hauptfaden (einmal je geändertem Code); auf schmalen Flächen stehen die Fußtasten in zwei Reihen.

## Was erzeugt wird (aller Zufall aus `DeterministicRng` der Saat, nie `Universe.Rng` oder `System.Random`)
1. **Raster:** N Felder wachsen von (0,0) aus. Kompakt (Schlange 0) bevorzugt Felder mit zwei oder mehr Nachbarn, Kasten ⌈√N⌉+1; mit Schlängeligkeit
   s wird der Kasten ⌈√N × (1 + 2,5 s)⌉+1 und Felder an Spitzen (ein Nachbar, dessen Feld selbst nur einen hat) werden bevorzugt — lange Ketten und Äste.
2. **Tore** nur zwischen waagerechten/senkrechten Nachbarn (kreuzungsfrei). Hauptrouten = Breitensuche-Spannbaum ab dem Mittelfeld. Sackgassen:
   mindestens so viele Blätter wie Banditenfraktionen (mind. 1–2), dazu ≈ 0,85 × s aller Blätter; Ringe nach `RingDensity`; danach werden Brücken
   (Tarjan) mit Ringkanten geschlossen, soweit das Raster es erlaubt — schlängelnd nur wenige.
3. **Torlose Sprungsektoren** (0–4): freies Rasterfeld mit Tor-Sektor als Kartennachbar (auch diagonal), bevorzugt am Rand; herrenlos, Nebel,
   Gasfeld, reiche Gürtel; ragt einer über den Rand, wird das Raster verschoben (Lagen ≥ 0). `JumpOnlySectors.Validate` prüft beim Bau.
4. **Wurmlöcher** (Regel `wormholes`): `WormholePairs` Paare zwischen Reichs-/herrenlosen Sektoren ≥ 2 Rasterfelder und ≥ 3 (sonst ≥ 2) Sprünge
   auseinander.
5. **Rollen:** Banditen zuerst — je Fraktion ein Sektor mit wenig Toren (Sackgassen zuerst), weit von den anderen Banditen und vom Zentrum. Reiche:
   Hauptstädte weit auseinander (Weiten ohne Banditensektoren), Quoten aus (Sektoren − Banditen − herrenlos) nach Gewicht (gemischt: Großreiche),
   begrenzt durch Min/Max; Wachstum reihum über Tore. Reiche unter der Mindestzahl übernehmen Sektoren größerer Nachbarn. Was übrig bleibt, ist
   herrenlos (Grenzland; der erste bekommt die Grenzvorlage der Standardwelt mit Schürfern, weitere 1–2 zufällige Gürtel).
6. **Fraktionen:** Reiche 1…K (Reich 1 Staat, sonst Staat oder Gilde), Persönlichkeit und symmetrische Startbeziehungen aus der Angriffslust; Banditen
   K+1…K+B als `outlaw` (Persönlichkeit/Kasse der Standardwelt-Bande); Piratengruppen als Akteure (Schlüssel `pirates`, `blades`, dann `pirates3` …).
   Namen und Kürzel würfelt der Weltaufbau (`randomNames`), die Vorschau rechnet dieselben.
7. **Wirtschaftsprofile:** Die Wirtschaftsstationen der Standardwelt sind je Sektor gebündelt (neun Vorlagen: Erzhütten am Gürtel, Kolonie mit Farm am
   Planeten, Werft mit Titan/Platin/Brennstoffzellen …). Bei ≥ 9 Reichssektoren gibt es ganze Sätze (plus einen Teilsatz), bei weniger werden Vorlagen
   zusammengelegt (nie zwei Planeten). Die Vorlagen werden **reihum an die Reiche verteilt**: jedes Reich bekommt möglichst verschiedene, zuerst eine
   Werft — so ist die Kette weltweit vollständig und jedes Gebiet hat eine eigene Wirtschaft; Werften liegen in Sektoren mit ≥ 2 Toren. Jedes Erz liegt
   in mindestens max(2, N/8) Tor-Sektoren. Seit „Export auf großen Karten“: Vorlagen innerhalb des Reichs nach Lieferwegen angeordnet, Kettenausgleich,
   Erz am Ort jeder Erzhütte, Maßstab der Vorlage (siehe unten).
8. **Regierung nach Besitz:** je Reich Hauptquartier, Forschungsinstitut, Satellit (Hauptstadt), Sektor-HQ in jedem weiteren Sektor, eine leichte
   Waffenstellung, eine Polizeiwache (Reich 1 und jedes Reich ab fünf Sektoren); je Reich ein Bauschiff und zwei Polizeischiffe in der Hauptstadt.
   Banditen: Freistatt und drei Werke je Banditensektor, zwei Kaperer (+ Stufe) und zwei Schutzschiffe. Piratenverstecke: ungerade Gruppen in
   Banditensektoren (einer je Sektor), sonst in Reichssektoren neben Grenze/Banditen (nicht Hauptstadt), dann herrenlose, zuletzt der Sektor mit den
   wenigsten Verstecken.
9. **Lage in den Sektoren** (Grundmaßstab, Abstände wie Phase 21, eigene Zufallsquelle): Gürtel 70–115 vom Mittelpunkt, ≥ 98 von Toren, ≥ 150
   voneinander; Gasfeld 150–200; Stationen ≥ Radius + 94 von Gürtelmitten, ≥ Radius + 43 von Toren/Wurmlöchern, ≥ Summe der Radien + 26 voneinander;
   Sonne, wo nichts in Atmosphäre + Abstand liegt.
10. **Sektoren:** Namen aus einer Liste mit 78 Namen (danach mit römischer Zahl), Maßstab 4,0–11,0 (Sprungsektoren 4–7; „Sektorgröße“), Planeten mit eigenem Namen und Planetenhimmel,
    sonst Sternhimmel.
11. **Spieler:** Reich 1, Hauptstadt; Startpakete Jäger (Werft nahe Grenze/Banditen), Händler (Handelsstation), Schürfer (Metallgürtel mit Stahlwerk).
12. **Regeln:** wie die Standardwelt; `maxStations` = Wirtschaftsstationen + Bauspielraum der Standardwelt × Verhältnis, `buildCooldown` ÷ Verhältnis
    (mind. 300), `maxStationsPerSector` ≥ größter Sektor + 1, `maxTraders`, `maxCollectors` im Verhältnis der Wirtschaftsstationen, `maxMiners` dazu
    × `MinerTripFactor` (1 bis 20 Tor-Sektoren, 1,5 ab 60), `maxBuilders` nach Reichen, `maxActiveSites` × √Verhältnis,
    `banditExpansionSectors` = herrenlose Sektoren bis zwei Sprünge von einem Banditensektor (ohne Banditen leer), dann die Banditenstärke.
13. **Speichern:** nichts Neues — die erzeugte Welt steht vollständig im Spielstand (Save v17).

## Rechenzeit großer Karten
Gemessen (`--systemtime all`, 64 Sektoren, 10 Reiche, 4 Banditen, ersten 4000 Takte): 6,98 ms/Takt, TraderSystem 4,0 ms. Ursache: Banditen halten
einen Dauerzoll, also gilt „Zugang eingeschränkt“ und der Routen-Cache leert sich jeden Takt; jede Sektorpaar-Anfrage lief eine eigene Breitensuche
mit Zugangsprüfung jedes Tores. Jetzt läuft je Startsektor und Profil **eine** vollständige Breitensuche (Vorgänger-Feld je Sektor-Id), aus der alle
Routen kommen (`Universe.RouteFromTree`) — dieselbe Suche, nur ohne Abbruch beim Ziel, gleiche Gültigkeit wie der Cache (je Takt bzw. bis
`TouchAccess`). Verhaltensneutral: Standardwelt 20 000 Takte weiter 39A0644E00D43706, 64-Sektor-Welt bitgleich vor/nach. Danach 3,69 ms/Takt
(TraderSystem 1,27 ms) — linear mit der Wirtschaft (5,6-fache Stationen/Schiffe der Standardwelt).

## Messung (Release, 20 000 Takte, Balance-Werkzeug; Maschine parallel ausgelastet)
| Einstellung | Sektoren (mit Sprung) | Torpaare | Stationen | Fraktionen | Urteil | Verlustquote | Export Nahrung/Konsum/Luxus/Medizin | ms/Takt |
|---|---|---|---|---|---|---|---|---|
| Standardwelt | 12 | 14 | 95 | 4 | im Zielbereich | 0,42 % | 18 943 / 2 715 / 503 / 537 | 0,74 |
| Vorgabe Saat 11 | 12 | 12 | 95 | 4 | im Zielbereich | 0,46 % | 8 027 / 807 / 273 / 260 | 0,64 |
| Vorgabe Saat 23 | 12 | 13 | 94 | 4 | im Zielbereich | 0,16 % | 14 081 / 1 159 / 316 / 499 | 0,68 |
| Klein Saat 3 | 10 | 10 | 88 | 3 | im Zielbereich | 0,37 % | 16 561 / 1 669 / 245 / 530 | 0,67 |
| Klein Saat 7 | 10 | 10 | 89 | 3 | im Zielbereich | 0,15 % | 11 285 / 1 633 / 296 / 496 | 0,61 |
| Mittel Saat 4 | 18 | 16 | 115 | 5 | im Zielbereich | 0,23 % | 18 733 / 458 / 620 / 702 | 0,79 |
| Mittel Saat 9 | 18 | 18 | 122 | 5 | im Zielbereich | 0,22 % | 12 694 / 984 / 339 / 820 | 0,69 |
| Groß Saat 5 | 35 | 34 | 229 | 8 | im Zielbereich | 0,35 % | 23 437 / 902 / 194 / 940 | 1,09 |
| 32 Sektoren, 6 Reiche (Saat 12) | 34 | 45 | 270 | 7 | im Zielbereich | 0,17 % | 41 028 / 1 271 / 250 / 773 | 1,31 |
| Chaos Saat 6 (48) | 52 | 47 | 312 | 12 | im Zielbereich | 0,45 % | 20 717 / 241 / 176 / 1 036 | 1,76 |
| 64 Sektoren, 10 Reiche, 4 Banditen (Saat 8) | 65 | 89 | 532 | 14 | im Zielbereich | 0,06 % | 55 321 / 494 / 243 / 95 | 2,80 |

Alle Läufe Exit 0, Karte zusammenhängend. Chaos: 19 Kriegserklärungen in 20 000 Takten (Angriffslust 0,85), 53 Belagerungen, 2 Tributfrieden.

## Tests
`UniverseGeneratorTests`: 50 Saaten × 8–16 Sektoren; Voreinstellungen × 2 Saaten und sieben Extremfälle (64 Sektoren × 10 Reiche × 4 Banditen × 8
Piraten × Schlange 1 × 4 Sprungsektoren; 64 kompakt mit Ringdichte 1 und 8 Wurmlöchern; 64 mit 2 Reichen, 60 % herrenlos; 8 Sektoren ohne Banditen;
8 Sektoren mit 4 Sprungsektoren und Schlange 1; 30 Sektoren mit Höchstzahl je Reich; 40 gemischt) bauen und bestehen alle Karten-, Rohstoff-,
Ketten-, Reichs- (HQ, Polizei, ≥ 3 Wirtschaftsstationen), Banditen-, Versteck-, Platzierungs-, Gürtel- und Sonnenprüfungen; Vorschau = gebaute Welt
(Namen, Kürzel, Besitz, Tore, Wurmlöcher, Sprungsektoren, Verstecke, Banditensitze); Determinismus (auch Vorschau); Weltcode-Rundreise über 300 Zufallswerte,
Fehlertexte; Schlange/Angriffslust/Rohstoffe/gemischte Größen/Höchstzahl/Banditenstärke-Haken wirken; Speichern → Laden bitgleich; drei Läufe über
20 000 Takte (Preise im Zielbereich, Händler/Schürfer an der Grenze).

## Schwächen
- Konsum- und Luxusexporte wachsen seit „Export auf großen Karten“ (unten) mit der Karte, aber nicht im Verhältnis der Wirtschaftsstationen: 64 Sektoren
  (6-fache Wirtschaft) exportieren ≈ 2 × Konsumgüter und ≈ 3 × Luxusgüter der Standardwelt.
- Viele HINWEIS-Zeilen (Modulregale ohne Fahrten, Behörden-Instandhaltung am Deckel): 15–35 je Lauf, im Chaos 88 (Krieg).
- Mit vielen Reichen auf wenigen Sektoren hat ein Reich oft nur 1–2 Vorlagen — eigene Wirtschaft, aber keine eigene vollständige Kette.
- Die Banditenstärke wirkt bis zum Anschluss der Entfesselt-Regeln nur über die Ersatzregel (Kaperer, Schutzflotte, Kasse, Ausdehnung).
- Rechenzeit wächst linear mit der Wirtschaft (64 Sektoren ≈ 2,8–3,7 ms/Takt); die Offline-Nachholzeit wird entsprechend länger.
- Das Raster hat nur waagerechte/senkrechte Tore; schlängelnde Karten haben wenige Ringe (gewollt).

## Export auf großen Karten (2026-12-08)

**Befund vorher:** Standardwelt 60 000 Takte ≈ 13 300 Konsumgüter / 3 500 Luxusgüter Export; Zufallskarten mit 16–64 Sektoren nur 2 200–14 500 /
2 500–5 500 — auch eine Karte der gleichen Größe (Mittel, 16 Sektoren) nur die Hälfte.

**Gemessen (Balance `--probe export`, Datei `tools/SpaceSim.Balance/ExportProbe.cs`: je Kettenware Fahrten und Ø Sprünge vom Abbau-/Verkaufsort zum
Abnehmer, wohin Konsum-/Luxusgüter gehen, Abstand der Endfabriken zu ihren Zutaten; dazu die vorhandenen Zeilen Auslastung je Stationstyp,
Exportsenken leer am Gebotsdeckel, Fahrten Händler/Schürfer):**
- Die Zahl der Konsumgüterfabriken, Luxuswerkstätten, Kolonien und Senken wächst mit der Karte (64 Sektoren: je 12, 24 Senken). Aber die Fabriken laufen
  nur 27–38 % (Standardwelt 78 %), 62–73 % der Zyklen fehlt **Elektronik** (Lager 0–2 an fast jeder Fabrik/Werkstatt, Platin und Stahl liegen da).
  Kolonien schlucken dann fast alles: 64 Sektoren 15 800 von 18 000 Konsumgütern gehen in Kolonien (Standardwelt 2 900 von 11 000).
- Elektronik fehlt, weil die ganze Kette darüber hungert: Kupferhütten 59–69 % ohne Erz, Elektronikfabriken 46–65 % ohne Kupfer/Wafer, Stahlwerke 70–77 %.
  Erz kommt pro Schürfer nur halb so oft an: Schürferfahrt Ø 159 Takte (Standardwelt) → 233 (Mittel) → 297–342 (Groß, 64); Erz wird im Mittel
  1,2 (Standardwelt) bzw. 2,0–2,8 Sprünge vom Abbauort abgeliefert, Kupfer 1,7 → 2,9, Elektronik 1,3 → 2,5–3,0, Platin 1,3 → 3,6 Sprünge.
- Ursachen im Generator: (a) die Vorlagen lagen zufällig im Reich — die nächste Stahl-/Elektronik-/Platinquelle einer End-Fabrik im Mittel 1,3 Sprünge,
  (b) Zufallsmaßstab 3–8 (Ø 5,5) statt der Vorlagenmaßstäbe (Ø 4,6) — längere Wege im Sektor, (c) die Hälfte der Kupferhütten (Vorlage Vesta) ohne Kupfererz
  im eigenen Sektor, (d) der Bauspielraum des Lebenszyklus blieb absolut 6 Plätze (64 Sektoren: 1,4 % statt 8 %), (e) die Schürfergrenze wuchs nur mit der
  Stationszahl, nicht mit den längeren Wegen.
- Gegenproben: Händler × 2 auf 64 Sektoren **senkt** den Export (Konsumgüter 9 400 → 1 000; mehr Schiffskäufe ziehen Stahl/Elektronik in Module,
  Laderäume halb so voll, 5 Pleiten je 5000 Takte); Schürfer × 2 auf Groß +24 % Konsumgüter, +28 % Luxus.

**Änderungen (nur Generator, Standardwelt unberührt — 20 000 Takte weiter 39A0644E00D43706):**
1. **Anordnung nach Lieferwegen** (`ArrangeTemplates`): innerhalb jedes Reichs werden Vorlagen getauscht (Bergsteigen, kein Zufall, höchstens 10 Durchgänge,
   Werften bleiben auf Sektoren mit ≥ 2 Toren), bis je Vorlage und Schlüsselware der Abstand zum nächsten Hersteller möglichst klein ist (gleicher Sektor 3,
   ein Sprung 2, zwei Sprünge 1 Punkt; Schlüsselwaren = direkte Zutaten von Endwaren-Rezepten Gewicht 3 — Stahl, Elektronik, Platin, Wasser —, deren
   Zutaten Gewicht 1 — Kupfer, Wafer, Titan …; ohne Erz und Grundversorgung). Ergebnis: nächste Zutat einer End-Fabrik im Mittel 1,25–1,38 → 0,95–1,06 Sprünge.
2. **Kettenausgleich** (`BalanceChain`): Herstellung ÷ Verbrauch je Schlüsselware (Rezeptraten, ohne Werften und Modulwerke) mindestens wie in der
   Standardwelt (mit ihren Banditenwerken, z. B. Elektronik 0,64) — fehlt es, kommt ein Hersteller in das Reich mit dem größten Fehlbetrag, in den Sektor mit
   dem meisten Verbrauch (≤ 11 Wirtschaftsstationen). Wirkt vor allem bei kleinen und mittleren Karten (1–5 Stationen).
3. **Erz am Ort** (`EnsureOres`): jede Erzhütte bekommt ihr Erz im eigenen Sektor (Gürtelklasse mit dem höchsten Anteil), solange der Sektor < 2 Gürtel hat.
4. **Maßstab (Sektorgröße):** jeder Sektor würfelt seinen eigenen Maßstab aus dem Seed, gleichverteilt 4–11 (Sprungsektoren ohne Tore 4–7, `SectorScales`). Vorher erbten Wirtschaftssektoren den Maßstab ihrer Vorlage ± 0,5 (3–8); das entfällt: jede Welt hat eigene Größenverhältnisse, der Mittelwert (≈ 7,5) entspricht dem der Standardwelt (7,2).
5. **Bauspielraum und Bautakt** wachsen mit der Wirtschaft: `maxStations` = Wirtschaftsstationen + 6 × Verhältnis, `buildCooldown` ÷ Verhältnis (mind. 300).
6. **Schürfer-Zuschlag** `UniverseGenerator.MinerTripFactor(Tor-Sektoren)`: 1 bis 20, linear bis 1,5 bei 60 Sektoren, auf die Schürfergrenze.
   Händler bleiben beim Stationsverhältnis (mehr Händler schadeten, siehe oben).

Keine Simulationsregel geändert; Zufallswelten sind mit derselben Saat andere Welten als vorher (Weltcodes bleiben gültig, ergeben aber die neue Anordnung).

**Messung vorher → nachher** (Release, 60 000 Takte, `--every 20000`, je drei Läufe parallel auf 4 Kernen neben einem zweiten Agenten — ms/Takt nur grob
vergleichbar; Stationen = Start → Ende; „Abgänge“ = Händler/Schürfer pleite oder nicht rentabel je 5000 Takte):

| Karte | Stationen | Export Nahrung | Konsumgüter | Luxusgüter | ms/Takt | Abgänge | Urteil |
|---|---|---|---|---|---|---|---|
| Standardwelt (12) | 116 | 71 034 | 13 274 | 3 529 | 0,43 | 0 | im Zielbereich |
| Mittel Saat 4 (16) | 115→142 / 120→154 | 81 057 → 80 459 | 6 673 → **10 595** | 3 807 → 3 783 | 0,46 → 0,50 | 0 → 0,08 | ok → ok |
| Mittel Saat 9 (16) | 122→135 / 123→138 | 57 746 → 66 973 | 7 387 → **9 718** | 2 511 → 3 036 | 0,42 → 0,44 | 0 → 0,08 | ok → ok |
| Groß Saat 5 (32) | 229→262 / 236→274 | 112 969 → 125 672 | 10 592 → **16 644** | 3 736 → 5 367 | 0,84 → 0,94 | 0,17 → 0 | ok → **Spaltlaser/Speicherbank S 0,30×** |
| Groß Saat 12 (32) | 215→223 / 217→240 | 96 592 → 105 919 | 4 381 → **13 835** | 2 711 → 4 711 | 0,74 → 0,82 | 0,08 → 0 | ok → ok |
| Chaos Saat 6 (48) | 312→328 / 318→357 | 80 844 → 110 888 | 2 212 → **7 757** | 2 915 → 5 619 | 2,12 → 2,79 | 1,25 → 1,50 | ok → ok |
| 48 Sektoren, 6 Reiche, Saat 3 | 345→385 / 349→422 | 199 988 → 182 099 | 14 543 → **29 319** | 5 345 → 9 475 | 1,55 → 1,83 | 0,25 → 0,42 | ok → ok |
| 64 Sektoren, 10 Reiche, 4 Banditen, Saat 8 | 532→565 / 538→612 | 215 595 → 253 781 | 7 218 → **27 772** | 5 448 → 10 460 | 4,24 → 7,19 | 0,92 → 0,33 | ok → ok |
| 64 Sektoren, 8 Reiche, Saat 2 | 531→580 / 537→603 | 242 912 → 278 006 | 9 394 → **27 035** | 5 481 → 10 104 | 3,43 → 6,47 | 0,25 → 1,08 | ok → ok |

Einzelbeiträge (64 Sektoren Saat 2, Konsum-/Luxusexport): Anordnung (erste Fassung) + Maßstab 9 394 / 5 481 → 17 283 / 6 567, + Erz am Ort
21 229 / 7 781, + Schürfer × 1,5 27 137 / 10 419 (ms/Takt 4,7 → 6,2). Kettenausgleich und Bauspielraum ändern auf großen Karten wenig (sie bauen dort
kaum: der Lebenszyklus erkennt die Elektronik-Knappheit im weltweiten Mittel nicht), auf Mittel-Karten bis +30 %.

**Schwächen:**
- Nicht im Verhältnis der Wirtschaftsstationen: 64 Sektoren (≈ 6-fache Wirtschaft) exportieren ≈ 2,1 × Konsum- und ≈ 2,9 × Luxusgüter der Standardwelt.
  Die Kette bleibt transportgebunden: Schürfer/Händler fahren weiter zu den bestbezahlenden Abnehmern über 2–3 Sprünge (die Anordnung verkürzt den Weg zur
  *nächsten* Quelle, nicht die gewählten Fahrten), End-Fabriken laufen 40–60 % statt 78 %. Mittel-Karten erreichen 73–80 % der Standardwelt.
- Groß Saat 5 endet mit Spaltlaser und Speicherbank S im Mittel bei 0,30× (Urteil „instabil“, Exit 1): ungenutzte Modulregale am Rabatt, vorher schon
  0,34–0,35×; andere Läufe im Zielbereich.
- Der Schürfer-Zuschlag kostet Rechenzeit (64 Sektoren ≈ +30 % je Takt durch die zusätzlichen Schiffe); die gemessenen ms/Takt sind wegen paralleler
  Last nur grob vergleichbar (64 Sektoren 3,4–4,2 → 6,5–7,2).
- Händler/Schürfer-Abgänge auf 64 Sektoren Saat 2 0,25 → 1,08 je 5000 Takte (Saat 8 0,92 → 0,33).

**Tests** (`UniverseGeneratorTests`): `ExportKette_ErzAmOrt_LieferantenNahe_MassstabDerVorlage` (16/32/48/64 Sektoren: jede Erzhütte mit Erz am Ort oder
zwei Gürteln, nächste Zutat der End-Fabriken im Mittel ≤ 1,15 Sprünge, Elektronik-Verhältnis ≥ Standardwelt, Ø Maßstab der Wirtschaftssektoren ≤ 9 seit „Sektorgröße“, vorher ≤ 5,3),
`Schuerferzuschlag_WaechstMitDerKarte`.

## Stationsabstand im Zufallsuniversum (Handytest)

`UniverseGenerator.FindSpot` platziert Stationen mit der Start-Lücke der Basisregeln (`startStationGap` 200, Versteck `hideoutGap` 300, jeweils ÷ Sektormaßstab, innerhalb der Platzierungsfläche), erst danach mit der alten Lücke 26; `WorldBuilder` ruft danach `StationSpread.Apply` (gleiche Regel wie die Standardwelt). Messung 24 Sektoren Seed 7: kleinste Lücke 85–366, nur sechs dichte Sektoren unter 150 (Varuna 85, Kappa 91, Vela 108, Cygnus 117, Triton 126, Pegasus 130); Verstecke ≥ 331 von der nächsten Station. Details: docs/STATIONEN.md „Stationsabstand 2“.

## Sektorgröße (Nutzerwunsch: „RNG pro Sektor, also unterschiedliche Größe“; Spanne 4–11 nach „Kleiner“)
Der Generator würfelt den Maßstab jedes Sektors aus dem Seed (`DeterministicRng`, gleiche Reihenfolge wie die Sektornamen): Wirtschafts-, Grenz- und Banditensektoren gleichverteilt **4–11**, Sprungsektoren ohne Tore **4–7**
(`SectorScales.Min/Max2/JumpMin/JumpMax`, eine Nachkommastelle). Die Standardwelt hat die Werte einmal ausgewürfelt in der Datei (docs/STATIONEN.md „Sektorgröße: Spanne 4–11“). Die Fleet-/Puffer-Regeln der Basisdatei (`maxTraders` 130 …) gelten für
Zufallswelten wie bisher mit dem Stationsverhältnis (`UniverseGenerator`, `MinerTripFactor`). Tests (`SektorgroesseTests`): 12 Seeds × 16 Sektoren (Spanne, mindestens 12 verschiedene Werte, Tor-Sektoren erreichbar), gleiche Saat gleiche Maßstäbe,
andere Saat andere; die 50-Saaten-Prüfung der Generator-Tests (Karte, Rohstoffe, Ketten, Platzierung) läuft mit den neuen Größen. Weltcodes bleiben gültig, ergeben aber mit derselben Saat andere Größen als vorher.
