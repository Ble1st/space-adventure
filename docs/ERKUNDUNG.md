# Erkundung und Intel (Ausbau Punkt 16)

Der Spieler kennt am Anfang nicht alles. Was er weiß, gehört dem Spieler-Akteur (`Actor.Intel`, Klasse `PlayerIntel` im Core-Modul `Intel/`) und wird
nur von der Spielerseite gelesen — die NPC-Welt merkt nichts davon.

## Schalter und wer beschränktes Wissen hat

- Regel `rules.playerIntel` (Code aus, Standardwelt an).
- Beschränktes Wissen haben nur die drei **regulären Startpakete** (Jäger, Händler, Schürfer). Welten ohne Startpaket (Balance-Werkzeug, Tests über
  `BuildDefault()`, ältere Tests über `TestWorlds`, dort ist die Regel aus) und **Testszenarien** (Startpakete mit `scenario`) kennen alles wie bisher;
  ein Testszenario kann mit `"knowAll": false` beschränktes Wissen wählen.
- `Actor.Intel == null` heißt „alles bekannt“. Alle Abfragen (`Knowledge.KnowsSector/KnowsStation/KnowsGate/KnowsField/KnowsFaction`) geben dann wahr.
- Prüfläufe (Selbsttest, Bildschirmfotos, ui-check) beginnen neue Spiele mit vollem Wissen (`Main.TestKnowAll`); die Erkundungs-Stufe 147 schaltet das
  beschränkte Wissen für sich ein (`Main.TestIntelOn`).

## Was am Start bekannt ist

- Der Startsektor ganz: besucht, alle Stationen, Rohstoff- und Gasfelder, Tore.
- Die Sektoren hinter seinen Toren dem Namen nach („von fern gesehen“: Name und Lage, Inhalt unbekannt).
- Die Fraktion, der der Startsektor gehört, und die eigene Fraktion.
- Alles andere ist unbekannt: Sektoren (auf den Karten ein graues „?“), Stationen, Felder, Tore, Fraktionen.

## Wissensstufen eines Sektors

| Stufe | Bedeutung | Karten |
|---|---|---|
| unbekannt | kein bekanntes Tor führt hin | graues „?“, keine Tore, keine Route |
| von fern gesehen | Name bekannt (hinter einem bekannten Tor, aus einem Auftrag, aus einer gekauften Stationsliste) | Name, „unerkundet“, Route möglich |
| besucht | betreten oder Sektorkarte gekauft | Besitzerfarbe, alle Tore, bekannte Stationen/Felder |

## Aufdecken

- **Betreten** (jedes eigene Schiff, auch auf der Durchreise): Sektor besucht, alle seine Tore (und die Sektoren dahinter dem Namen nach), die
  Besitzerfraktion wird bekannt.
- **Sensoren**: Stationen (Abstand zum Rand), Tore und Feldmitten im Umkreis von `intelSensorRange` (450 m) um ein eigenes Schiff werden bekannt.
  Das `IntelSystem` prüft alle 5 Ticks jedes eigene Schiff (unterwegs an seiner gerechneten Position) — wenige Dutzend Abstände je Sektor.
- **Andocken**: die Station und ihre Fraktion.
- **Taxifahrt**: Zielstation und Zielsektor sofort (besucht).
- **Begegnung**: wer dich angreift oder den du angreifst (Gefechtsbeginn), wird bekannt; ebenso der Absender einer Comms-Nachricht.
- **Auftrag annehmen**: Zielstation (Lieferung, Transport) und Zielsektoren (Eskorte, Patrouillen-Wegpunkte) werden dem Namen nach bekannt, der
  Auftraggeber begegnet.
- **Intel kaufen** (unten).

Jede Aufdeckung mit Neuem meldet das Ereignis `IntelDiscovered` (Quelle sensor/dock/taxi/contact/comms/mission/intel); die Ansicht zeigt
„Neu entdeckt: Sektor Beta erkundet, 2 Stationen“ als kleinen Hinweis.

## Befehl „Erkunden“ (Flotte, zwei Ebenen)

- **Erkunden: Sektor** (`explore`, mit Zielwahl): das Schiff fliegt ein festes Punktmuster im Sektor ab (Mitte, Ring 0,45 × Ausdehnung mit 6 Punkten,
  Ring 0,85 × Ausdehnung mit 10 Punkten, aus Hindernissen geschoben) und überspringt Punkte, in deren Sensorkreis nichts Unbekanntes liegt; bleibt danach
  noch etwas unbekannt, fliegt es direkt dorthin. Endet, wenn im Sektor nichts mehr unbekannt ist. Zielliste: bekannte Sektoren mit Unbekanntem, nach
  Sprüngen.
- **Erkunden: Universum** (`explore_far`; im Befehlsraster gibt es nur eine Taste „Erkunden“, deren erstes Ziel „Universum“ ist): fliegt nacheinander in den nächsten bekannten, noch nicht besuchten Sektor (wenigste Sprünge,
  dann Id), dort durch das Ankunftstor ein Stück hinein; jeder Besuch deckt die Tore auf und damit die nächsten Ziele. Endet, wenn kein unbesuchter Sektor
  mehr erreichbar ist.
- Beide sind gewöhnliche Spielerbefehle (`IOrderExecutor`; die Universumsebene ohne eigene Rastertaste), zählen wie andere Einzelbefehle gegen die Befehlskapazität, brauchen keine
  Fähigkeit und tanken über die gemeinsame Reiseregel.

## Intel kaufen

- Wo: **Comms → Diplomatie** (Detail einer Fraktion, Abschnitt „Intel kaufen“, Aktion `intel:<F>:<Paket>`) und in der **Behörde** einer Station mit
  Gericht oder Kopfgeldbüro (Dienst `intel`, Schlüssel `buy:<Paket>`, Pakete der Fraktion der Station).
- Nur bei **bekannten** Fraktionen, die **nicht feindlich** sind (Beziehung über −0,15) und nicht im Krieg mit dir.
- Pakete:
  - **Sektorkarte <Sektor>** — ein Sektor der Fraktion: besucht, alle Tore, Stationen und Felder. Preis = 250 Cr (wenn Sektor/Tore neu) + 60 Cr je
    unbekannter Station + 30 Cr je unbekanntem Feld.
  - **Gebietskarte** — alle Sektoren der Fraktion (ab zwei Sektoren mit Neuem), Summe der Sektorpreise × 0,8.
  - **Stationsliste <Typ>** — alle Stationen dieses Typs, die der Fraktion gehören oder in ihrem Gebiet liegen: 60 Cr je Station + 40 Cr.
- Nur Pakete mit Neuem werden angeboten; ein gekauftes Paket verschwindet.
- Geld: Spielerkasse → Kasse der Fraktion; Ereignisse `TreasuryIncome` (Zweck „intel“) und `IntelBought`. Fehlschläge ändern nichts und melden nichts.

## Wirkung auf die Oberfläche (nur Bekanntes)

- Universumskarte und Sternenkarte: unbekannte Sektoren als „?“, nur entdeckte Tore; Route/Autopilot nur zu bekannten Sektoren.
- Sektorkarte: nur bekannte Stationen, Felder und Tore; Zeile „n unbekannt — Erkunden deckt auf“ bzw. „Unerkundet“; kein Autopilot zu Unbekanntem.
- Randpfeile im Flug: nur bekannte Stationen.
- Taxi: nur bekannte Ziele.
- Handelshinweis (bester/ehrlicher Abnehmer): nur bekannte Stationen.
- Auto-Verkauf der Flotte (`TradeActions.BestBuyer`: Auto-Mining, Bergen, Restverkauf im Konvoi): Spielerschiffe fahren nur bekannte Stationen an, NPC-Schiffe sind unverändert.
- Toasts/Meldungen (Krieg, Frieden, Torangriff, Stationsfall, Überfall, Fahndung usw.): eine dem Spieler unbekannte Fraktion wird nicht beim Namen genannt, sondern als „eine unbekannte Fraktion“ (Ist Intel aus, bleibt alles wie bisher).
- Zielwahl der Flottenbefehle (Angreifen, Bergen, Blockade, Liefern, Sammelpunkt): nur bekannte Stationen, Tore und Sektoren.
- Fraktionen und Comms-Diplomatie: nur bekannte Fraktionen (die eigene immer).

## Speichern und Hash

- Gespeichert additiv als `ActorSave.Intel` (Save bleibt v17); ohne beschränktes Wissen wird nichts geschrieben.
- Gehasht nur mit Spielerpolitik (`UniverseHash.Compute(u, tags, includePlayerPolitics: true)`), und nur wenn der Spieler beschränktes Wissen hat — die
  Balance-Welt (ohne Startpaket) hasht unverändert (20000 Ticks Release `48ECEC8C1781997D`). Der Hash ohne Spielerpolitik ist mit und ohne Wissen gleich.

## Schwächen

- Der Sektor-Erkunder weiß, wo noch etwas Unbekanntes liegt (er überspringt leere Musterpunkte) — bequem, aber nicht „blind“.
- Die 3D-Ansicht zeigt im Flug alles, was in Sichtweite liegt; die Sensorreichweite (450 m) deckt es ohnehin schnell auf.
- Missionsangebote nennen ihre Ziele auch vor der Annahme (Text); erst die Annahme deckt sie auf den Karten auf.
- Sprungantrieb: das Sprungziel darf auch ein unbekannter Sektor sein (Erkundung per Sprung).

## Universumsereignisse

Lücke gegenüber Interstellar Pilot 2: im Universum geschieht zufällig etwas, das man finden und nutzen kann. Schalter `rules.universeEvents`
(Code aus, Standardwelt an; Werte in `Model/EconomyRules.UniverseEvents.cs`).

- **Ablauf** (`Simulation/UniverseEvents.cs`, `UniverseEventSystem` im eigenen Modul am Ende des Ticks, Intervall 50): alle 1200 Ticks (5 min) wird mit
  Wahrscheinlichkeit 0,5 ein Ereignis gewürfelt, höchstens 3 gleichzeitig, eines je Sektor; Art nach Gewicht, Sektor gleichverteilt unter den möglichen,
  Dauer 6000–9600 Ticks (25–40 min). Zufall aus einem eigenen RNG aus Welt-Seed und Takt (wie die Auftrags-RNGs) — `Universe.Rng` wird nie gezogen.
  Ein Ereignis endet nach seiner Frist („expired“) oder sobald alles genutzt ist („exhausted“).
- **Arten** (je eigene Klasse hinter `IUniverseEventType`, Registry `UniverseEventTypes.Default`): *Erzschwemme* — 3–5 zusätzliche Felsen mit 2,5-fachem
  Erz in einem Gürtel (über `BeltPlacement`, nie neben dem Spieler); am Ende verschwinden die unberührten, angebrochene bleiben Gürtelfelsen.
  *Frachtfund* — 1–3 treibende Frachtbehälter (Wracks der Art Container) mit einer zufälligen Ware im Wert von 1500–4000 Cr. *Wrackfeld* — 3–5 Wracks
  mit je 1–3 Modulen (Restzustand 0,4–0,95; unter 0,5 Schrott) und manchmal etwas Fracht. Herrenlose Schiffe sind keine eigene Art (gibt es schon).
- **Nutzung**: alles sind gewöhnliche Felsen und Wracks — der Spieler baut ab, zieht mit dem Traktor, birgt mit dem Greifer; NPC-Schürfer und
  NPC-Bergeschiffe nutzen sie mit ihren eigenen Regeln.
- **Anzeige** (`Simulation/UniverseEventInfo.cs`): nur in Sektoren, die der Spieler kennt (Spielerwissen). Beginn im eigenen Sektor = wichtige Meldung
  (Toast), in einem anderen bekannten Sektor = Info, sonst still; Ende im eigenen Sektor = Info. Türkiser Ring am Sektorknoten der Universumskarte,
  Doppelring mit Beschriftung („Frachtfund · noch 25:00“) auf der Sektorkarte, Zeile „Ereignis: …“ in der Detailkarte.
- **Speicher/Hash**: `Universe.UniverseEvents` additiv gespeichert (`SaveGame.UniverseEvents`, `Persistence/UniverseEventCodec.cs`), gehasht nur wenn je
  eines lief. Mit Schalter aus bleibt die Welt bitgleich (20000 Ticks 1099FCA5A206E3D8). Mit Schalter an ändert sich der Hash, weil die Ereignisse die
  Welt verändern (neue Felsen und Wracks, die NPCs nutzen): 20000 Ticks 1FF1C44226010C8C, Preise im Zielbereich, Verlustquote 0,28 → 0,45 %; 60000 Ticks
  65A94E179F3D2323, 0,31 → 0,37 % (Kaperer finden mehr beladene Schürfer/Bergeschiffe; unter 1 %), 19 Ereignisse, 23 von 28 Schwemme-Felsen abgebaut,
  NPC-Bergeschiffe bargen 712 E. und 49 Module, Exporte Nahrung −1 %, Konsumgüter +6 %, Luxus +4 %. Ort eines Frachtfunds/Wrackfelds aus den Positionen von
  Stationen, Toren und Feldern (nicht `Sector.Extent` — abgeleitet und nach dem Laden anders; sonst wäre Laden → Weiterlaufen nicht bitgleich).
  Balance: Zeile „Universumsereignisse“, Option `--universeevents on|off`.

## Sonnen

Jeder Sektor hat eine sichtbare Sonne (`sectors[].sun { pos, radius, color, kind }`, Lage und Radius im Grundmaßstab, × Sektormaßstab). Schalter
`rules.suns` (Code aus, Standardwelt an); aus lässt der Weltaufbau die Sonnen weg (Welt bitgleich). Sternart passend zum Himmel: weiß (Alpha, Nebelmark,
Kalypso blassblau), blau (Delta, Borealis, Vesta), rot (Hephaistos, Abgrund), gelb (Gamma, Aurelia), orange (Beta). Lage: in der größten Lücke zwischen den
Inhalten, außerhalb der Bau- und Felsfläche — kein Station, Tor, Feld oder Gürtelfels liegt in der Atmosphäre (Weltprüfung mit `WorldFormatException`,
Hintergrundfelsen dort fallen weg, Bauplätze und Kleinstationen prüfen die Sonne mit).

- **Zonen** (× Sonnenradius, Regeln in `Model/EconomyRules.Suns.cs`): Körper 1 (Hindernis; das Spielerschiff prallt am Körper ab), Korona bis 1,35
  (Hüllenschaden 3 %/s der Höchsthülle am Rand, bis 6 % an der Oberfläche, nie unter 1 Hülle; `SunSystem`, unabhängig von der Hitzeregel), Atmosphäre bis 2,2
  (Hitze über den Haken `Heat.Environment`: 0 am Rand, 30/s am Koronarand, bis 60/s an der Oberfläche).
- **Wegplanung:** `Universe.GetObstacles` enthält die Sonne mit 1,5 × Radius — NPC-Reisen und der Spielerautopilot fliegen außen herum; der Wegspeicher
  (Punkt 13) vergleicht die Sonne mit. Von Hand kann man bis an die Oberfläche fliegen.
- **Ansicht** (`World/SunView.cs`): Kugel mit bewegter Oberfläche (unbeleuchteter Shader, Randverdunklung, Leuchten), zwei additive Hüllen (Korona, Atmosphäre),
  dünner Ring am Atmosphärenrand, ein farbiges Punktlicht; das Hauptlicht nimmt Farbe und Richtung der Sonne an. Orangefarbener Randpfeil „Sonne · 1,2 km“,
  Sonne mit Korona und Atmosphärenring auf der Sektorkarte. Warnzeile im Flug-HUD („Sonnenatmosphäre: +12/s Hitze“, „SONNENKORONA! Hülle −3 %/s“), Hinweis
  beim Eintritt in die Atmosphäre, Meldung beim Eintritt in die Korona (Zeitraffer aus).
- **Speichern/Hash:** `SectorSave.Sun` additiv (Save bleibt v17), im Hash nur gemischt, wenn gesetzt.
- **Gemessen** (20000 Takte Release): Hash 3342316DBA142070 → 89133FDF47B8EAA7 (`--suns off` = alter Hash); die Ausgabe ist bis auf die Hashzeilen gleich —
  die Sonnen liegen außerhalb der Wege der NPCs, Verlustquote 0,25 %, Preise im Zielbereich.
- **Schwächen:** Atmosphäre und Korona schaden nur Schiffen, die hineinfliegen — NPCs meiden sie, es gibt keine Sonnen-Ereignisse (Flares) und keine
  Sonnenenergie. Alte Spielstände bekommen keine Sonnen.

### Große, gefährliche Sonne (Maßstab, Handy-Test A15)

Befund am Gerät: die Sonne wirkte klein (kleiner als die Hintergrundplaneten), man flog ohne Folgen hinein. Regeln (Code = altes Verhalten, Standardwelt an):

- `rules.sunRadiusScale` (Standardwelt **3**): der Weltaufbau vergrößert den Sonnenradius und rückt die Sonne von der Sektormitte weg, bis kein Objekt
  (Station, Tor, Erz-/Gasfeld, Gürtelfels) in ihre Atmosphäre + Abstand gerät (`Suns.ApplyRadiusScale`, Schritte von 20 m, ohne Zufall). Kalypso: Radius 157
  → 470, Abstand zur Mitte 1642 → 2333; von der Sektormitte aus 11–12° Winkelradius.
- **Planeten des Himmels kleiner:** die vier Planetenhimmel wurden mit `tools/skybox/shrink_planet.py` verkleinert (Scheibe radial gestaucht 25,5° → 8°,
  der nahe Planet Aurelias 48,5° → 10°; die frei gewordene Fläche zeigt Himmel aus einem planetenfreien Nachbarbereich, weich übergeblendet), Mitte tiefer
  (−38°/−36°, Scheibe am oberen Bildrand der Standardansicht). Damit wirkt die Sonne von der Sektormitte aus in jedem Planetensektor größer als der Planet
  (Selbsttest-Stufe 197 prüft das je Sektor).
- **Heller:** Oberfläche 1,55 → 2,4, Korona 1,5 → 2,4, Atmosphäre 0,32 → 0,45, Punktlicht 2,2 → 3 (`SunView`).
- **Gefährlich** (`rules.sunLethal`, dazu `sunHullPerSecond` 0,03 → 0,12, `sunHeatMax` 30 → 90): Korona 12 %/s der Höchsthülle am Rand, bis 24 %/s an der
  Oberfläche; das **aktive Spielerschiff verglüht** (Hülle 0 → Schiffsverlust wie im Gefecht, Meldung „Schiff zerstört (in der Sonne verglüht)“), alle anderen
  bleiben wie bisher bei 1 Hülle (NPCs meiden die Sonne ohnehin). Der Sonnenkörper ist ein festes Hindernis der Spielerkollision (Abprallen, harter Aufprall
  schadet). Warnzeile, Hinweis in der Atmosphäre und Meldung mit Zeitraffer aus beim Eintritt in die Korona bleiben.

### Himmelsplanet weltfest (Handytest „Planet im Hintergrund nicht an der Spielerkamera hängen“)

Befund am Gerät (Sektor Beta): der Planet der Himmelskugel stand immer an derselben Bildstelle, gleich wohin das Schiff flog. Ursache: In der
Rückansicht drehte und neigte sich der ganze Himmel mit der Kamera (Runde 44, `SkyboxView.ChaseFollow`, gespeist aus `Main.ChaseSkyForward`) — gewollt,
damit der Planet bei jedem Kurs „oben vorn“ steht; genau das ließ ihn am Bild kleben. (Die freie Kamera war schon weltfest; Verschieben bewegt eine
Himmelskugel ohnehin nie, sie liegt im Unendlichen — das ist für einen fernen Planeten richtig und kein Kleben.) Der Kulissen-Planet `FollowBackdrop`
(Parallaxe 0,92) betrifft nur Welten ohne Himmel (Rückfall) und war nicht die Ursache.

Entscheidung: der Himmel ist in **jedem** Kameramodus weltfest; seine Drehung hängt nur vom Sektor (`skyboxYaw`) ab. In der Rückansicht wandert der Planet
bei Kurven durchs Bild und verschwindet, wenn man von ihm wegfliegt — er wirkt als fester Hintergrund der Welt, die Kamera dreht relativ zu ihm.
Die Mitdreh-Logik (`ChaseFollow`, Überblendung, `AppliedFollow`/`AppliedTilt`) ist entfernt. Selbsttest-Stufe 127 prüft jetzt „weltfest“ in Rückansicht
(Kurs −Z, Kurs 120°, Höhe 120/15, 15/100) und freier Kamera; neue Stufe 222 (`SelfTest.HimmelWeltfest.cs`): Kurve um 60° — Weltrichtung des Planeten
unverändert (gemessen 0,0°; vorher drehte sie um die Kurve mit), Planet wandert im Bild (hier ganz hinaus), zurück auf −Z wieder an der alten Stelle.

## Wurmlöcher

Lücke zu Interstellar Pilot 2, eigener Entwurf. Schalter `rules.wormholes` (Code aus, Standardwelt an); aus = keine Wurmlöcher, Welt bitgleich
(`--wormholes off`: 89133FDF47B8EAA7). Regeln in `Simulation/Wormholes.cs`, Werte in `Model/EconomyRules.Wormholes.cs`.

- **Stabile Wurmlöcher** (`wormholes[]` in der Weltdatei, zwei Enden mit Tor-Id, Sektor, Lage im Grundmaßstab): Borealis ↔ Kalypso (Tore 29/30) und
  Nebelmark ↔ Hephaistos (31/32) — Sektoren, die über Tore nicht benachbart sind, keine Sackgasse (Gate 17/27 teilt weiter nur Aurelia/Abgrund ab).
  **Entscheidung:** technisch Torpaare mit `Gate.Wormhole`, damit Routensuche (`FindRoute`), Reiseplanung der NPCs, Kartenteile (`MapParts`, physische
  Kanten), Aufklärung und der Torsprung des Spielers ohne Sonderweg gelten. Aber **kein Tor:** kein Kontrollpunkt, kein Zoll, keine Sperre (auch bei
  Abriegelung offen; `GateAccess.Evaluate`, `SyncRestricted`), keine Torklasse (nicht angreifbar, keine Blockade), nie geschlossen, eigener Name
  („Wurmloch Borealis–Kalypso“). NPCs nutzen sie wie Tore — gemessen ohne Schaden für die Wirtschaft, darum keine eigene NPC-Regel.
- **Instabile Wurmlöcher** (`UnstableWormhole`, `Universe.UnstableWormholes`): alle 2400 Takte reißt mit 40 % eines auf (höchstens 2 gleichzeitig, ein
  Sektor höchstens eines), Ort frei im Sektor, Ziel ein zufälliger anderer Sektor (auch unbekannte), Lebensdauer 3600–7200 Takte. Zufall aus eigenem RNG
  (Welt-Seed ⊕ Takt, nie `Universe.Rng`). Einseitig, **nur der Spieler** fliegt hinein (`Wormholes.Traverse`: aktives Schiff, im Einflugradius 10, nicht
  angedockt, nicht im Gefecht); NPCs kennen sie nicht (keine Graphkante). Beim Durchflug wird der Zielsektor besucht (Aufklärung); das Ziel zeigt die
  Anzeige erst danach (sonst „?“). Ereignisse `WormholeOpened/Collapsed/Traversed`.
- **Ansicht:** `World/WormholeView` — flache, wirbelnde Scheibe (unbeleuchteter Shader mit Spiralarmen und dunklem Kern, ein Quad) plus Ring und
  aufrechter Schimmer; stabil violett, instabil rot-orange flackernd. Schilder „Wurmloch → Kalypso“ / „Instabiles Wurmloch → ? · noch 4:10“,
  violette Randpfeile mit Entfernung, Symbole auf Sektorkarte (Wirbel) und Universumskarte (violett gestrichelte Verbindung, oranger Wirbel am Knoten),
  Zeile in der Detailkarte, Scanliste (stabile als Tor-Eintrag „Wurmloch →“, instabile eigene Art), Meldung beim Aufreißen und Zusammenfallen im
  Spielersektor. Antippen/Scanliste wählt das Wurmloch, „Autopilot“ fliegt hinein.
- **Speichern/Hash:** `GateSave.Wormhole`, `SaveGame.UnstableWormholes/NextWormholeId` additiv (v17 bleibt), im Hash nur gemischt, wenn gesetzt bzw. je eines aufriss.
- **Gemessen** (Release, an gegen aus): 20000 Takte Standard-Seed Hash 89133FDF47B8EAA7 → 9987D125373CCE46, Preise im Zielbereich, 8,5 % der NPC-Reisen
  durch ein Wurmloch, Handelsumsatz +0,9 %, Verlustquote 0,25 → 0,44 %, Export Nahrung/Konsumgüter/Luxus 19776/1955/417 → 18650/1906/382; Seeds 1/2:
  Umsatz +5,5 %/+6,1 %, Verlustquote 0,47 → 0,30 % / 0,31 → 0,41 %, Export Konsumgüter +24 %/+46 %; 60000 Takte (Seed 0): Umsatz +2,7 %, Verlustquote
  0,31 → 0,44 %, Export Konsumgüter +6 %, Luxus +8 %, keine Pleiten. Balance-Zeile „Wurmlöcher“, Option `--wormholes on|off`.
- **Schwächen:** Wurmlöcher umgehen Sektorsperren (gewollt: natürliche Erscheinung ohne Kontrollpunkt); der Sprungantrieb zählt stabile Wurmlöcher als
  Sprünge mit. Instabile Wurmlöcher sind nur für den Spieler, die Wirtschaft merkt sie nicht. Alte Spielstände bekommen keine stabilen Wurmlöcher.

## Sprungsektoren ohne Tore

Nutzerwunsch (2026-12-07): ein Sektor ganz ohne Tore, nur per Sprungantrieb erreichbar. Regel `rules.jumpMapNeighbours` (Code aus, Standardwelt an;
`Model/EconomyRules.JumpMap.cs`, Regeln `Simulation/JumpOnlySectors.cs`).

- **Sprungweite:** Der Sprungantrieb zählt Hops über das Tor-Netz (Flight/JumpDrive). Ein Sektor ohne ein einziges Tor hatte dort keine Nachbarn und
  war auch per Sprung unerreichbar. Jetzt zählen bei torlosen Sektoren zusätzlich die **Kartennachbarn** (Rasterfelder waagerecht, senkrecht oder
  diagonal angrenzend, `Sector.MapPosition`) als 1 Sprung. Zwischen zwei Sektoren mit Toren gilt weiter nur das Tor-Netz. Ankunft auf der Seite, auf der
  der Herkunftssektor auf der Karte liegt (Rand der Sektorfläche, erste Stelle ohne Massenschatten).
- **Standardwelt:** Sektor 12 „Leere“ auf Kartenplatz [3,1] (Nachbarn Gamma, Aurelia, Kalypso; von Beta 2 Sprünge), herrenlos, Nebel mit Gasfeld,
  seltener Gürtel (Platin/Titan) und Metallgürtel, weiße Sonne. Ohne Stationen. Erreichbar mit Sprungantrieb, Forschung „Sprungtechnik“ oder einem
  instabilen Wurmloch, das zufällig dorthin führt.
- **Außerhalb des Tor-Netzes:** Kein NPC-Händler, Schürfer, Gassammler, Bauherr oder Investor fliegt hin (alle Wahlen prüfen die Torroute), der
  Stationsbau (`StationLifecycleSystem`) und der Notsitz (`SeatRelocation`) wählen ihn nie. Die Zerlegung der Karte (`MapParts`) und die Kartenprüfung
  (`MapConnectivity`, Balance-Warnung „Karte zerfallen“) lassen torlose Sprungsektoren aus — sie teilen die Karte nicht. KI-Schiffe mit Sprungantrieb
  (`AiJump`) könnten hinspringen, haben dort aber nichts zu tun. Universumsereignisse entstehen dort nicht (die Wirtschaft käme nicht hin; gemessen:
  sonst fielen ungenutzte Modulregale auf 0,28× in 2 von 7 Läufen über 60 000 Ticks). Der Spieler darf dort bauen (herrenloser Sektor) — Bauschiff und Material müssen aber selbst hinspringen (Sprungantrieb oder erforschte Sprungtechnik der eigenen Fraktion).
- **Erkundung:** Wer einen Kartennachbarn betritt, sieht den Sprungsektor dem Namen nach (`Knowledge.Visit`). Universumskarte: feine hellblaue
  Strichlinie zu jedem bekannten Kartennachbarn; Detailkarte und Autopilot: „Leere hat keine Tore – nur per Sprungantrieb von Gamma, Aurelia, Kalypso“
  (`GateAccess.BlockReason`). Die Sternenkarte im Sprungmodus bietet ihn wie jedes Ziel in Reichweite an.
- **Prüfregel für jede Weltquelle** (`JumpOnlySectors.Validate`, im `WorldBuilder`): ein torloser Sektor braucht mindestens einen Kartennachbarn mit
  Toren, und kein zweiter Sektor liegt auf demselben Kartenplatz — sonst `WorldFormatException`. Dieselbe Regel gilt für ein späteres
  **Zufallsuniversum** (docs/TODO-AUSBAU.md Punkt 18, docs/ZUFALLSKARTE.md, umgesetzt): der Generator erzeugt dort ebenfalls 1–2 torlose Sprungsektoren und schickt die Welt durch
  `WorldBuilder.Build`.
- **Regel aus:** Der Weltaufbau lässt torlose Sektoren in Welten mit Toren weg (Welt bitgleich zu davor); die Migrationsbasis entfernt Regel und Sektor.
- Tests `SprungsektorTests` (7); Selbsttest Stufe 49 (12 Sektoren, drei Sprunglinien, Routentext).
