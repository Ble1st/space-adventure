# Zufallsuniversum (Ausbau Punkt 18, umgesetzt)

Stand 2026-12-08. Konzept vom 2026-11-19 (damals „nicht umsetzen“), umgesetzt nach Nutzerwunsch vom 2026-12-07 (docs/TODO-AUSBAU.md Punkt 18).

## Kurz
Unter „Neues Spiel“ wählt man **Standardkarte** (feste Karte aus `default-world.json`, bleibt Vorgabe) oder **Zufallsuniversum** mit Saat und
Sektorzahl. Der Generator `src/SpaceSim.Core/Content/UniverseGenerator.cs` erzeugt aus Saat und Einstellungen eine `WorldDef` und schickt sie durch den
normalen `WorldBuilder.Build` — alle Regeln, Schalter und Prüfungen (Sprungsektoren, Sonnen, Exportsenken an Planeten, Forschungs-Totlauf, Weglassen
bei Regel aus) gelten unverändert. Die Standardwelt, alle Tests und Referenz-Hashes bleiben unberührt (Balance 20 000 Takte weiter 3480EBC112851921).

## Aufruf
- Core: `UniverseGenerator.Generate(seed, sectors)` → `WorldDef`; `UniverseGenerator.Build(new UniverseGeneratorOptions { Seed, Sectors, JumpOnly }, startOption)`
  → `Universe`. Optionen: `Seed` (zugleich Welt-Seed der Wirtschaft), `Sectors` 8–16 Sektoren mit Toren (Vorgabe 11), `JumpOnly` 1–2 (0 = zufällig).
  Ungültige Werte werfen `WorldFormatException`.
- Balance: `--randomworld SAAT [--sectors N]` (Inhalt aus der Standardwelt oder `--world`).
- Spielerbot: `--randomworld SAAT [--sectors N]` (Inhalt aus `--world`; dafür die Standardwelt angeben).
- Spiel: Startbildschirm → „Neues Spiel“ → Taste „Feste Karte/Zufallsuniversum“, Taste „Saat …“ (neue Saat), „− N Sektoren +“; „Starten“ beim
  Paket schickt `newrand:<Saat>:<Sektoren>:<Paket>` an `Main`. Die Saat würfelt die Ansicht aus der Uhr; die Karte selbst ist aus der Saat deterministisch.
  Auf der Zufallskarte gibt es die drei regulären Pakete (Jäger, Händler, Schürfer), kein Tutorial und keine Testszenarien (die brauchen die feste Karte).

## Was erzeugt wird (aller Zufall aus `DeterministicRng` der Saat, nie `Universe.Rng` oder `System.Random`)
1. **Raster:** N Felder wachsen von (0,0) aus, kompakt (Felder mit zwei oder mehr Nachbarn bevorzugt, Kasten höchstens ⌈√N⌉+1 breit/hoch).
2. **Tore** nur zwischen waagerechten/senkrechten Nachbarn (kreuzungsfrei). Hauptrouten = Breitensuche-Spannbaum ab dem Mittelfeld (alle Sektoren über
   Hauptrouten erreichbar). 1–2 Blätter bleiben **Sackgasse**; weitere Nachbarkanten ergeben **Ringe** (≈ 0,4 × (N−1) Zusatztore), danach werden Brücken,
   die mehr als eine Sackgasse abtrennen, mit Ringkanten geschlossen, soweit das Raster es erlaubt. Torlage: Richtung des Nachbarn × 140–160 (+y = Süden).
3. **Torlose Sprungsektoren** (1–2, Pflicht): freies Rasterfeld mit mindestens einem Tor-Sektor als Kartennachbar (auch diagonal), bevorzugt am Rand,
   herrenlos, Nebel, Gasfeld (Dichte 1,5), reiche Gürtel (Seltenfels + Metallfels), Maßstab 3–5. `JumpOnlySectors.Validate` prüft beim Bau.
4. **Wurmlöcher** (mit Regel `wormholes`): zwei stabile Paare zwischen Sektoren ≥ 2 Rasterfelder und ≥ 3 Sprünge voneinander (nie Banditen- oder Sprungsektor).
5. **Rollen:** Banditensektor = die vom Zentrum entfernteste Sackgasse (Fraktion 4 „outlaw“ mit Freistatt, drei Werken, Schlupfwinkel der zweiten
   Piratengruppe, Kaperern und Schutzflotte); ein herrenloser **Grenzsektor** (wenig Tore, nicht neben den Banditen; Ziel der Banditenausdehnung,
   `banditExpansionSectors`); der Rest gehört drei Fraktionen: Hauptstädte möglichst weit auseinander, Wachstum reihum über Tore, jede Fraktion ≥ 2 Sektoren.
6. **Wirtschaftsprofile:** Die Wirtschaftsstationen der Standardwelt sind je Sektor gebündelt (Erzhütten am Gürtel, Kolonie mit Farm/Lebenserhaltung am
   Planeten, Werft mit Titan/Platin/Brennstoffzellen …). Diese **Vorlagen** (Stationen, Gürtel, Planet, Nebel, Gasfeld, freie Gründerschiffe) wandern als
   Ganzes auf zufällige Wirtschaftssektoren; Werften nie in eine Sackgasse. Bei weniger Sektoren legt der Generator die kleinste Vorlage in eine andere
   (nie zwei Planeten zusammen), bei mehr verdoppelt er Vorlagen. So bleibt die geeichte Produktionskette vollständig. Danach hat jedes Erz mindestens
   zwei Tor-Sektoren (fehlt eins, bekommt ein Sektor mit weniger als zwei Gürteln einen dazu).
7. **Regierung nach Besitz:** Hauptquartier, Forschungsinstitut und Satellit in jeder Hauptstadt, Sektor-HQ in jedem weiteren Fraktionssektor, eine
   leichte Waffenstellung je Fraktion, eine Polizeiwache bei Fraktion 1; das Versteck der ersten Piratengruppe in einem Fraktionssektor neben Grenze
   oder Banditen (am Rand, 190–230 vom Mittelpunkt).
8. **Lage in den Sektoren** (Grundmaßstab, Abstände wie Phase 21): Gürtel 70–115 vom Mittelpunkt, ≥ 98 von Toren, ≥ 150 voneinander; Gasfeld 150–200;
   Stationen ≥ Radius + 94 von Gürtelmitten, ≥ Radius + 43 von Toren/Wurmlöchern, ≥ Summe der Radien + 26 voneinander (Suchfeld ±165, wächst bei Bedarf).
   **Sonne** in der Richtung, in der sie am nächsten stehen kann, ohne dass etwas in Atmosphäre + Abstand (`sunClearance` + 15) liegt.
9. **Sektoren:** Namen aus einer Liste („Sektor Orion“), Maßstab 3,0–8,0 (eine Nachkommastelle), Planeten mit neuem Namen und Planetenhimmel
   (Wüste/erdähnlich/Eis/nah, Sternfarbe passend), sonst Sternhimmel weiß/blau/rot (Nebelsektoren mit Nebelhimmel) und zufälliger Drehung.
10. **Schiffe und Spieler:** freie Händler/Schürfer/Gassammler mit ihrer Vorlage, Bauschiffe und Polizei in der Hauptstadt ihrer Fraktion, Piraten in
    ihrem Versteck. Spieler = Fraktion 1, Hauptstadt. Startpakete: Jäger an einer Werft nahe Grenze/Banditen, Händler an der Handelsstation, Schürfer an
    einem Metallgürtel mit Stahlwerk.
11. **Regeln:** wie die Standardwelt; `maxStations` + (Wirtschaftsstationen − Standard), `maxStationsPerSector` ≥ größter Sektor + 1, `maxTraders`,
    `maxMiners`, `maxCollectors` im Verhältnis der Wirtschaftsstationen.
12. **Speichern:** nichts Neues — die erzeugte Welt steht vollständig im Spielstand (Save v17); Speichern → Laden → Weiterlaufen bitgleich (Test).

## Messung (Release, 20 000 Takte, Balance-Werkzeug)
| Saat / Sektoren | Sektoren (mit Sprung) | Torpaare | Stationen | Urteil | Verlustquote | Export Nahrung/Konsum/Luxus |
|---|---|---|---|---|---|---|
| Standardwelt | 12 | 14 | 94 | im Zielbereich | 0,23 % | 18 965 / 3 253 / 629 |
| 11 / 11 | 12 | 13 | 94 | im Zielbereich | 0,54 % | 11 231 / 854 / 273 |
| 23 / 11 | 12 | 13 | 94 | im Zielbereich | 0,51 % | 13 467 / 877 / 196 |
| 42 / 11 | 12 | 12 | 94 | im Zielbereich | 0,43 % | 11 951 / 2 070 / 460 |
| 77 / 9 | 11 | 9 | 92 | im Zielbereich | 0,37 % | 12 506 / 1 568 / 568 |
| 31 / 13 | 15 | 15 | 111 | im Zielbereich | 0,43 % | 15 964 / 1 709 / 291 |
| 101 / 16 | 18 | 21 | 134 | im Zielbereich | 0,24 % | 20 157 / 991 / 696 |

Alle Läufe Exit 0, Handel/Bergbau an der Kapazitätsgrenze, Karte zusammenhängend. Tests: 50 Saaten × 8–16 Sektoren bauen ohne Fehler und bestehen alle
Kartenprüfungen; zwei Saaten 20 000 Takte mit Preisen im Zielbereich (`UniverseGeneratorTests`). Selbsttest Stufe 192.

## Schwächen
- Die Wirtschaft ist auf die feste Karte geeicht: Zufallskarten exportieren weniger (Nahrung −15…−40 %, Konsumgüter −35…−75 %, Luxus −25…−70 % bei 20 000
  Takten), Verlustquote höher (0,4–0,55 % statt 0,23 %); mehr HINWEIS-Zeilen (Hüllenplatten/Elektronik an Behörden oft knapp, Konsumgüter an Kolonien).
  Ursache: Erzeuger und Abnehmer liegen weiter auseinander als in der handgelegten Karte; keine Nachjustierung je Karte.
- Kleine Karten (8–9 Sektoren) legen Vorlagen zusammen — einzelne Sektoren mit bis zu 20 Stationen; Gebiete einer Fraktion können dabei getrennt liegen.
- Das Raster hat nur waagerechte/senkrechte Tore; bei ungünstigem Wachstum gibt es wenige Ringe (Brücken bleiben, wenn das Raster keine Ringkante hat).
- Keine eigene Wahl der Fraktionszahl (immer die drei Fraktionen + Banditen der Standardwelt); Testszenarien und Tutorial nur auf der festen Karte.
- Startpaket-Texte im Startbildschirm sind auf der Zufallskarte allgemein gehalten (der Startsektor steht erst nach dem Erzeugen fest).
