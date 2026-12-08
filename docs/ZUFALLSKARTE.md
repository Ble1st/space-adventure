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
   in mindestens max(2, N/8) Tor-Sektoren.
8. **Regierung nach Besitz:** je Reich Hauptquartier, Forschungsinstitut, Satellit (Hauptstadt), Sektor-HQ in jedem weiteren Sektor, eine leichte
   Waffenstellung, eine Polizeiwache (Reich 1 und jedes Reich ab fünf Sektoren); je Reich ein Bauschiff und zwei Polizeischiffe in der Hauptstadt.
   Banditen: Freistatt und drei Werke je Banditensektor, zwei Kaperer (+ Stufe) und zwei Schutzschiffe. Piratenverstecke: ungerade Gruppen in
   Banditensektoren (einer je Sektor), sonst in Reichssektoren neben Grenze/Banditen (nicht Hauptstadt), dann herrenlose, zuletzt der Sektor mit den
   wenigsten Verstecken.
9. **Lage in den Sektoren** (Grundmaßstab, Abstände wie Phase 21, eigene Zufallsquelle): Gürtel 70–115 vom Mittelpunkt, ≥ 98 von Toren, ≥ 150
   voneinander; Gasfeld 150–200; Stationen ≥ Radius + 94 von Gürtelmitten, ≥ Radius + 43 von Toren/Wurmlöchern, ≥ Summe der Radien + 26 voneinander;
   Sonne, wo nichts in Atmosphäre + Abstand liegt.
10. **Sektoren:** Namen aus einer Liste mit 78 Namen (danach mit römischer Zahl), Maßstab 3,0–8,0, Planeten mit eigenem Namen und Planetenhimmel,
    sonst Sternhimmel.
11. **Spieler:** Reich 1, Hauptstadt; Startpakete Jäger (Werft nahe Grenze/Banditen), Händler (Handelsstation), Schürfer (Metallgürtel mit Stahlwerk).
12. **Regeln:** wie die Standardwelt; `maxStations` + (Wirtschaftsstationen − Standard), `maxStationsPerSector` ≥ größter Sektor + 1, `maxTraders`,
    `maxMiners`, `maxCollectors` im Verhältnis der Wirtschaftsstationen, `maxBuilders` nach Reichen, `maxActiveSites` × √Verhältnis,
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
- Die Wirtschaft ist auf die feste Karte geeicht: Zufallskarten exportieren weniger Konsum- und Luxusgüter (große Karten besonders: 64 Sektoren mit
  5,6-facher Wirtschaft exportieren kaum mehr Konsumgüter als die Standardwelt — Erzeuger und Abnehmer liegen weit auseinander, Fahrten dauern länger).
- Viele HINWEIS-Zeilen (Modulregale ohne Fahrten, Behörden-Instandhaltung am Deckel): 15–35 je Lauf, im Chaos 88 (Krieg).
- Mit vielen Reichen auf wenigen Sektoren hat ein Reich oft nur 1–2 Vorlagen — eigene Wirtschaft, aber keine eigene vollständige Kette.
- Die Banditenstärke wirkt bis zum Anschluss der Entfesselt-Regeln nur über die Ersatzregel (Kaperer, Schutzflotte, Kasse, Ausdehnung).
- Rechenzeit wächst linear mit der Wirtschaft (64 Sektoren ≈ 2,8–3,7 ms/Takt); die Offline-Nachholzeit wird entsprechend länger.
- Das Raster hat nur waagerechte/senkrechte Tore; schlängelnde Karten haben wenige Ringe (gewollt).
