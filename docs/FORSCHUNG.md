# Forschung und Technologie

> **Stand:** In Phase 13 umgesetzt (Save v16) — Projekte im Weltdatei-Abschnitt `research`, Forschungsstationen je Fraktion, fraktionsweite Freischaltungen (Mk3-Module, Excavator), Dienst „research“ (beauftragen, mitfinanzieren). Abweichungen (Verbrauch ohne Elektronik als Hauptgut, nur Modul-/Modell-Freischaltungen) stehen in [UMSETZUNGSPLAN.md](UMSETZUNGSPLAN.md), Phase 13.

## Idee
Die Forschungsstation ist eine **Wissenssenke mit Langzeitwirkung**: Sie verbraucht teure Güter und liefert keine Ware, sondern schaltet über die Zeit neue Möglichkeiten frei. Sie ist die einzige Station, die den *Inhalt* der Wirtschaft verändert und nicht nur ihre Mengen.

## Verbrauch
Elektronik (Hauptverbrauch), Platin (selten, teuer), Energie; optional Titan und Siliziumwafer für Spezialzweige. Die Station hängt damit an Halbleiterwerk, Platinraffinerie und Energie und ist ein zusätzlicher Abnehmer neben Schiffsbau und Kolonie (hilft gegen die einseitige Endnachfrage).

## Ablauf
1. Die Station sammelt Forschungspunkte (FP), indem sie pro Intervall (z. B. 10 Ticks) Güter verbraucht.
2. Eine Warteschlange bestimmt das aktuelle Projekt (Fraktionsplaner oder Heuristik nach Knappheit; später der Spieler).
3. Reichen die FP, gilt das Projekt als abgeschlossen und wird freigeschaltet (Event `ResearchCompleted`).
4. Fehlen Güter oder Geld, stockt die Forschung, wie bei der Produktion.

## Was freigeschaltet werden kann
| Art | Beispiel |
|---|---|
| Rezepte | Besserer Stahlofen mit weniger Eisenverbrauch |
| Stationstypen | Rüstungswerk, Chemiefabrik werden erst baubar |
| Schiffsklassen | Frachter mit mehr Laderaum, Miner mit besserem Laser |
| Verbesserungen | Höhere `ChunkChance`, schnelleres Nachladen, weniger Fuel-Kosten |
| Güter/Erze | Seltene Erze, die erst nach Forschung sinnvoll abbaubar sind |

## Besitz
- **Fraktionsweit (empfohlen):** Der Tech-Stand gehört der Fraktion und gilt für alle ihre Stationen und Schiffe. Technologie wird zum Wettbewerbsvorteil, die Station zum Angriffsziel. Passt zu den geplanten Fraktionen.
- Weltweit: einfacher, aber ohne Wettbewerb.

## Spieler
Kann Forschung beschleunigen, indem er Güter liefert (z. B. Mission "Liefere 50 Platin"), und erhält früheren Zugriff auf neue Schiffe und Ausrüstung.

## Architektur (Nähte)
- **Daten:** Abschnitt `research` in der Welt-JSON. Projekt: `key`, `name`, `cost` (Güterliste + FP), `requires`, `unlocks`.
- **System:** `ResearchSystem` in einem eigenen Modul, mit Intervall (dt-skaliert), veröffentlicht `ResearchCompleted` über den Event-Bus.
- **Nutzung:** Systeme, die etwas freischalten (Lifecycle für Stationsbau, `FleetSystem` für Schiffsklassen, Rezepte), fragen `faction.IsUnlocked(key)`, nichts wird hartcodiert.
- **Persistenz:** abgeschlossene Projekte und FP-Stand im `SaveGame` (Version 4 mit Migration), Eintrag in `UniverseHash`.
- Zufall nur über `Universe.Rng`, damit die Simulation deterministisch bleibt.

## Risiken
- **Balance:** Zu schnell entwertet neue Inhalte, zu langsam lässt sie nie erscheinen. Das Balance-Tool braucht einen Parameter für den Forschungsstand.
- **Totlauf:** Eine Kette darf nicht Güter brauchen, die erst durch Forschung entstehen. Die Startwirtschaft muss ohne Forschung vollständig sein.
- **Rückschritt:** Wird die Station zerstört, soll nichts rückgängig gemacht werden, oder es wird bewusst entworfen.

## Reihenfolge
Erst Handelsposten, Schiffshändler und Fraktionsverhalten, dann Forschung, denn ihr Wert entsteht durch sinnvolle Freischaltungen. Das `research`-Datenformat kann früh angelegt werden, damit neue Inhalte von Anfang an als freischaltbar markiert werden können.

## Forschung im Großmaßstab (entschieden)

Forschung bleibt in der Standardwelt **aus** (`rules.researchActive` false, Phase 14). Eingeschaltet (`--research on`) lief sie in der vergrößerten Welt (Runde 44) langsamer als bei der Kalibrierung in Phase 13 (Fusion ≈ 6700, Präzisionslaser ≈ 12700, Tiefbau ≈ 22700 Ticks):

- **Vorher** (mit Treibstoff an, Standard-Seed und Seeds 1–4): Fusionstechnik 8470–9980, Präzisionslaser 14700–36580, Tiefbau-Schürfer 26910–51080 Ticks (die dritte Fraktion bis zu doppelt so spät); 1600–5000 Forschungstakte gestockt (Wafer, Energie, Titan fehlen).
- **Ursache:** Die Lager der Forschungsstation (Energie 30, Wafer 8, Platin 4, Titan 6) reichten für 150–400 Ticks Betrieb — kürzer als eine Lieferfahrt in der vergrößerten Welt (Ø 150–200 Ticks, 90 % bis 390). Kleine Lieferungen über lange Wege sind für Händler zudem wenig lohnend.
- **Entscheidung:** Lagerziele der Forschungsstation verdreifacht (Energie 60/90, Platin 6/12, Wafer 12/24, Titan 9/18; Elektronik unverändert 6/10) — derselbe Hebel wie die Rezeptlager in Runde 44. Punkte, Takte, Projektkosten und Budget bleiben.
- **Nachher:** Fusionstechnik **7080–9040**, Präzisionslaser **13080–15040**, Tiefbau-Schürfer **23080–25040** Ticks — wieder die Zeiten aus Phase 13, und alle drei Fraktionen liegen dicht beieinander. Gestockt nur noch 500–630 Takte (etwa die Hälfte „Budget fehlt“). Budget aus den Kassen: **10,9–11,4 %** der Kasseneinnahmen über 20000 Ticks (Phase 13: 15,8 %), **5,4–5,6 %** über 60000 Ticks (Phase 13: 7,4 %; nach Tick ≈ 25000 ist alles erforscht, die Kassen der größeren Welt wachsen weiter).

## Forschungsboni und Sprungtechnik (Ausbau Punkt 7, Teil 1)

Regel `rules.researchEffects` (Code aus, Standardwelt an). Aus: der WorldBuilder lässt alle Projekte mit `effects` weg — die Welt ist dann
bitgleich zum Stand davor (`ForschungsboniTests.RevertResearchEffects`, zuerst in `SchutzKonvoiTests.RevertSchutz`).

- **Weltdatei:** `research[].effects` (Schlüssel → Wert). Prozent-Boni `mining`, `reload`, `shieldRegen`, `fuel`, `maintenance`, `repair` werden über alle
  abgeschlossenen Projekte einer Fraktion summiert und auf `researchEffectCap` (0,3) gedeckelt. `jumpRange`, `jumpCharge`, `jumpCooldown`, `jumpDraw`,
  `jumpFuel` sind die Werte eines eingebauten Sprungantriebs (bester Wert); `jumpRange` braucht `jumpCharge` und `jumpCooldown`.
- **Wirkung** (`Simulation/ResearchEffects.cs`, rein, je Fraktion zwischengespeichert):
  - Abbau: an der Abbaustelle (`ContactMining.Step`, Brockengröße beim Laser) — zählt bewusst nicht in die Flottenkapazität, sonst kaufte die Flotte
    weniger Schürfer und es käme nicht mehr Erz an.
  - Nachladen: `Gunnery.DrawPower`. Wartung: `Maintenance.StationFactor`. Reparatur: Lohnaufschlag `RepairService.Labor`.
  - Schildregeneration, Treibstoffverbrauch und Sprungantrieb: in `Ship.RecomputeStats`. Nach einem Abschluss rechnet `Research.AddPoints` alle Schiffe
    der Fraktion neu.
- **Sprungtechnik** (`jump_technology`, 10 000 FP, nach Sparsame Triebwerke + Fusionstechnik Mk3): jedes Schiff der Fraktion bekommt einen eingebauten
  Sprungantrieb — 1 Sprung, 120 Ticks Aufladen, 2400 Ticks Abklingzeit, 3 Leistung, 30 Treibstoff. Das Modul (2 Sprünge, 60/1200) bleibt besser; ein
  Schiff mit Modul behält seine Werte. Gilt für **alle** Schiffe der Fraktion, auch KI-Schiffe (Fähigkeit `Jump`). Die KI nutzt Sprungantriebe aber
  noch nicht (eigener späterer Schritt). Freie Kapitäne gehören keiner Fraktion und bekommen nichts.
- **Spieler:** die Boni gelten für die Spielerfraktion, sobald sie das Projekt hat — über „Forschung für Geld“ (Welle O), eine eroberte oder per Vertrag
  übernommene Forschungsstation.

| Zweig | Projekt | FP | Voraussetzung | Bonus |
|---|---|---|---|---|
| Industrie | Effiziente Bohrköpfe | 4000 | Tiefbau-Schürfer | Abbau +10 % |
| Industrie | Erzaufbereitung II | 8000 | Effiziente Bohrköpfe | Abbau +10 % |
| Industrie | Leichtbauwartung | 4000 | – | Wartung −10 % |
| Industrie | Modulare Instandsetzung | 7000 | Leichtbauwartung | Wartung −10 %, Reparatur −15 % |
| Militär | Schnellladesysteme | 4000 | Präzisionslaser | Nachladen −10 % |
| Militär | Schildmatrix | 5000 | Fusionstechnik Mk3 | Schildregeneration +15 % |
| Militär | Gefechtsdoktrin | 9000 | Schnellladesysteme, Schildmatrix | Nachladen −10 %, Schild +10 % |
| Logistik | Sparsame Triebwerke | 4000 | – | Treibstoff −10 % |
| Logistik | Plasma-Einspritzung | 8000 | Sparsame Triebwerke | Treibstoff −15 % |
| Logistik | Sprungtechnik | 10000 | Sparsame Triebwerke, Fusionstechnik Mk3 | eingebauter Sprungantrieb |

**Gemessen** (Seed 11, mit dem Erzmix unten): bis 80 000 Ticks haben die KI-Fraktionen 7–8 von 13 Projekten (Effiziente Bohrköpfe ≈ 33 000, Leichtbauwartung
≈ 57 000, Schnellladesysteme ≈ 79 000); Forschungsbudget 9,9 % der Kasseneinnahmen. Die Sprungtechnik kommt bei der KI erst spät (letztes Projekt der Reihe).

Nicht umgesetzt (später): Ware „Medizin“, früher Zugang für Geldgeber, Rückschritt beim Verlust der letzten Forschungsstation, KI nutzt Sprungantriebe.

## KI springt (Folgeschritt der Sprungtechnik)

Regel `aiJumpDrives` (Code aus, Standardwelt an; Wert `aiJumpMinSaveTicks` 300). KI-Schiffe mit **Befehl** (Marine, Polizei, Piraten und alle
anderen Ausführer, die über `OrderMove.MoveTo` fliegen) nutzen einen vorhandenen Sprungantrieb — den erforschten eingebauten oder ein Modul:

- **Wann:** das Ziel ist per Tor nicht erreichbar (zerstörtes/geschlossenes Tor, Sperre gegen das Torprofil), oder der Sprung (Anflug zum Absprung +
  Ladezeit + Flug von der Ankunftsstelle + Rest-Abklingzeit) spart mindestens 300 Ticks gegenüber dem Torweg.
- **Absprung:** im eigenen Sektor, wenn das Ziel in Antriebsreichweite liegt (am Ort, im Massenschatten an einer freien Stelle); sonst ein per Tor
  erreichbarer Sektor in Reichweite (gleiche Regel wie die Schmuggler, `SmugglerSystem.Staging`).
- **Politik:** der Sprung prüft Sperren, Zoll und Schmuggel wie beim Spieler (`JumpDrive.StartIssue`); eine Lockdown-Sperre verweigert also auch den
  Sprung. Abklingzeit: ist der Torweg offen, fliegt das Schiff; sonst wartet es.
- **Kriegsziele:** `WarshipLocks.Hops` zählt ein nur per Sprung erreichbares Ziel mit seiner Sprungweite, `AssaultExecutor` bricht so ein Ziel nicht ab.
- **Nicht:** Spielerschiffe (auch Flottenschiffe) springen nie von selbst; Händler, Schürfer, Sammler und Bergeschiffe der Wirtschaft fliegen weiter per
  Tor (sie planen nur erreichbare Routen; ein Sprung lohnt bei ihnen selten und würde die Wirtschaft verschieben).

Kein Zufall, kein neuer gespeicherter Zustand (nur der vorhandene Ladezustand des Antriebs). Gemessen: in der Standardwelt erforscht bis 80 000 Ticks
keine Fraktion die Sprungtechnik — Hash bei 20 000/80 000 Ticks mit und ohne Regel gleich. Bis 200 000 Ticks haben alle drei Fraktionen alles
erforscht (94–99 KI-Schiffe mit Antrieb), trotzdem **0 Sprünge** im Frieden und im Krieg (`--aiwar 2:1@100000`): der Torweg ist offen, und ein
Sprung über einen Sektor mit 30 s Ladezeit spart nie 300 Ticks. Mit Schwelle 50 genau 1 Sprung je Lauf. Die Regel wirkt also, wo sie soll —
hinter zerstörten/geschlossenen Toren (Torkampf, Kartenteilung) —, und bleibt sonst still. Tests `KiSprungTests`.

## Forschung Ausbau (Ausbau Punkt 7, umgesetzt)

Schalter in `Model/EconomyRules.ResearchExpansion.cs` (Code-Vorgabe aus, Standardwelt an): `researchExpansion` (neue Inhalte), `researchEarlyAccess` (+ `researchEarlyAccessShare` 0,25, `researchEarlyAccessTicks` 6000), `researchRegression` (+ `researchRegressionShare` 0,5). Ohne `researchExpansion` nimmt der Weltaufbau Medizin, Pharmalabor, das Medizinrezept der Kolonie, das Medizinlager der Forschungsstation und die zwölf Projekte heraus (`Content/ResearchExpansionContent.Strip`) — die Welt ist bitgleich zum Stand davor (20 000 Ticks Hash 3480EBC112851921 mit `--research7 off`).

### Neue Ware Medizin
- **Medizin** (`medicine`, Kategorie `end`, Grundpreis 90) — die Startwirtschaft kommt ohne Forschung aus (Totlauf-Regel): **Pharmalabor** (`pharma_lab`, M, Baukosten 7000) mit Grundrezept 3 Nebelgas + 1 Energie → 1 Medizin je 10 Ticks; eine Startstation „Pharmalabor Borealis“ (Id 95, nahe Gasfeld und Gasraffinerie), `maxStations` 78 → 79 (Bau-Spielraum des Lebenszyklus unverändert).
- **Abnehmer:** Kolonien (eigenes Rezept 1 Medizin je 40 Ticks — fehlt Medizin, stockt nur dieses Rezept, Nahrung/Konsumgüter laufen weiter), alle vier Exportsenken (Kategorie `end`, Ziel aus dem Warenwert), die Forschungsstation (Lager 6/12, Zusatzverbrauch des Projekts „Bordmedizin“). Nebelgas bekommt damit einen zweiten Abnehmer neben der Gasraffinerie.

### Forschungsrezepte (neue Freischaltungsart `recipe:`)
Ein Projekt kann im Feld `recipes` zusätzliche Rezepte für Stationstypen tragen (`key`, `name`, `stationType`, `ticks`, `in`, `out`); die Freischaltung `recipe:<key>` kommt automatisch dazu. Regeln (Weltaufbau prüft): bekannter Stationstyp mit Rezepten, nur Waren, die der Typ schon führt (Rezept oder Lager — kein neuer Markteintrag), kein Modul als Erzeugnis, Schlüssel eindeutig.
- **Wirkung:** `ResearchRecipes.Sync` (System `ResearchExpansionSystem` im Forschungsmodul, alle 10 Ticks) gibt jeder fertigen Station genau die Forschungsrezepte ihres Tech-Stands (`Research.TechOf`: Besitzerfraktion, sonst Sektor) — als Kopie **vorn** in die Rezeptliste (bei gleicher Knappheit laufen sie zuerst), dahinter die Grundrezepte unverändert. Verliert der Tech-Stand das Projekt (Eroberung, Eingliederung an eine Fraktion ohne es), fällt das Rezept wieder weg. Ohne laufende Forschung (`researchActive` aus) gibt es keine Forschungsrezepte. Die Rezepte stehen gespeichert in der Station (`RecipeSave.Research`), gehasht nur wenn vorhanden.
- Rezepte: Wirkstoffsynthese (Pharmalabor 2 Gas + 1 Energie → 2 Medizin), Hydrokultur (Farm 2 Energie → 1 Nahrung, ohne Wasser — entlastet die Wasserkette), Hochofen II (Stahlwerk 2 Eisenerz + 2 Energie → 2 Stahl, weniger Erz je Stahl), Nanolithografie (Elektronikfabrik 2 Kupfer + 2 Wafer → 3 Elektronik), Fließbandmontage (Werft 1 Hüllenplatte + 1 Elektronik + 1 Brennstoffzelle → leichter Bausatz — billigere Schiffe).

### Zwölf neue Projekte
| Projekt | FP | Voraussetzung | Wirkung | Zusatzverbrauch je Takt |
|---|---|---|---|---|
| Wirkstoffsynthese | 4000 | – | Rezept Pharmalabor | 0,1 Wafer |
| Bordmedizin | 5000 | Wirkstoffsynthese | Reparatur −10 % | 0,2 Medizin |
| Hydrokultur | 4000 | – | Rezept Farm | 0,1 Wafer |
| Hochofen II | 5000 | – | Rezept Stahlwerk | 0,1 Titan |
| Nanolithografie | 6000 | Präzisionslaser | Rezept Elektronikfabrik | 0,2 Wafer |
| Fließbandmontage | 6000 | – | Rezept Werft (Bausatz) | 0,1 Elektronik |
| Werftlogistik | 5000 | – | Werftpreise −10 % | 0,1 Titan |
| Modulrümpfe | 9000 | Werftlogistik, Fließbandmontage | Werftpreise −10 % | 0,05 Platin |
| Diamantbohrer | 9000 | Erzaufbereitung II | Abbau +10 % | 0,05 Platin |
| Kondensatorbänke | 9000 | Gefechtsdoktrin | Nachladen −10 % | 0,1 Elektronik |
| Schildgitter | 6000 | Schildmatrix | Schildkapazität +10 % | 0,05 Platin |
| Schildharmonik | 9000 | Schildgitter | Schildkapazität +10 %, Schildregeneration +5 % | 0,2 Wafer |

- **Neue Bonus-Schlüssel** mit der bestehenden Deckelregel (`researchEffectCap` 0,3 je Schlüssel, Summe über die erforschten Projekte): `shield` (Schildkapazität aller Schiffe der Fraktion, in `Ship.RecomputeStats`) und `shipPrice` (Preis von Schiffen und Verbesserungen an Werften der Fraktion, `ShipPurchase.Price`; beim Spielerpreis wirkt er auf den ganzen Preis, nicht doppelt auf den Materialwert). Abbau, Nachladen und Schildregeneration erreichen mit den neuen Projekten genau den Deckel 0,3; Schild und Werft enden bei 0,2.
- Die neuen Projekte stehen am Ende der Liste; die Heuristik (weitest fortgeschrittenes, sonst Content-Reihenfolge) nimmt sie erst nach den alten. Bei Nennrate (0,5 FP je Tick und Fraktion) sind alle 25 Projekte (151 000 FP) erst nach etwa 300 000 Ticks erforscht — Inhalt für lange Spiele; das Forschungsbudget der Kassen läuft entsprechend länger (bisher 74 000 FP, nach ≈ 150 000 Ticks fertig).

### Frühzugang (Deutung, testbar)
FORSCHUNG.md „Spieler“ verspricht dem fördernden Spieler früheren Zugriff. Genaue Regel (`Simulation/ResearchExpansion.cs`, `ResearchAccess`):
- Jede Mitfinanzierung über den Dienst „research“ (`fund:<Betrag>`, Betrag ÷ 20 = FP) bucht die FP als **Anteil des Spielers** an genau diesem Projekt bei genau dieser Fraktion (`ResearchAccessState.Points`, nur KI-Fraktionen).
- Hat der Spieler mindestens **25 %** der Projektpunkte bezahlt, bekommt er das Projekt **6000 Ticks vor dem Abschluss bei dieser Fraktion**: sobald es dort das laufende Projekt ist und die Rest-FP bei der **Nennrate** ihrer Forschungsstationen (Σ FP je Takt ÷ Taktlänge, ohne Stocken) in höchstens 6000 Ticks erreicht wären (`TicksUntil` = Restticks − 6000, geprüft direkt nach jeder Finanzierung und alle 10 Ticks). Spätestens mit dem Abschluss bei der Fraktion. Ohne Forschungsstation (Rate 0) und solange das Projekt dort nicht läuft, gibt es keinen vorgezogenen Termin.
- „Bekommen“ heißt: die **Spielerfraktion** hat das Projekt erforscht (`Research.Grant`, ohne FP: Module/Modelle/Rezepte/Boni für eigene Schiffe und Stationen) **und** der Spieler darf das Freigeschaltete auch an Werften und Ausrüstern fremder Fraktionen kaufen/einbauen (`Research.LockText(…, buyer)` → `ResearchAccess.BuyerHas`; KI-Käufer unverändert). Das Zweite gilt auch für Projekte, die die Spielerfraktion auf anderem Weg erforscht hat (Welle O: Forschung für Geld). Ohne eigene Fraktion gilt nur das Zweite.
- Anzeige: Bereich „Forschung“ zeigt „Frühzugang <Projekt>: dein Anteil n % (ab 25 %) · noch x FP / Freigabe in ≈ m min / erhalten“; die Freigabe kommt als große Meldung. Gespeichert additiv (`SaveGame.ResearchAccess`), gehasht nur mit Spielerpolitik und nur wenn vorhanden.

### Rückschritt (entworfen)
Verliert eine Fraktion ihre **letzte** Forschungsstation (zerstört, aufgegeben, an einen anderen Besitzer abgegeben — Ereignisse `StationDeparted`/`StationOwnerChanged`), verliert ihr **laufendes** Projekt **50 %** seines Fortschritts (`researchRegressionShare`, nie unter 0). Abgeschlossene Projekte bleiben (keine Rücknahme von Freischaltungen). Einmal je Verlust, ohne Zufall, ohne eigenen gespeicherten Zustand (geprüft im Ereignis, solange die abgehende Station noch im Universum steht). Ereignis `ResearchRegressed` (Meldung bei bekannten Fraktionen). Mit einer zweiten Station passiert nichts.

### Messung (Release, Standard-Seed)
- `--research7 off`: 20 000 Ticks Hash 3480EBC112851921 (= Stand davor), 60 000 808976E023A94EF7.
- An: 20 000 39A0644E00D43706, 60 000 C6A0A53C1BF98F19, Seeds 1/2 (20 000) 53826FEB2421887A / 0B05E10616190EC1 — überall „Preise im Zielbereich“.
- Medizin: 55 Fahrten und 537 exportiert (20 000), 95 Fahrten und 2041 exportiert (60 000); das eine Pharmalabor läuft 98 % der Zeit; Kolonie Gamma mit Überschuss (0,52×), die Exportsenken meist leer am Gebotsdeckel (EXPORTNACHFRAGE, kein Fehler).
- Exporte an/aus: 20 000 Nahrung 18 943/18 965, Konsumgüter 2715/3253, Luxus 503/629; 60 000 Nahrung 71 034/71 735, Konsumgüter 13 274/14 050 (−5,5 %), Luxus 3529/3617 — Medizin bindet Händler.
- Forschungsstand bei 60 000 Ticks: 6/25 je Fraktion; die neuen Projekte beginnen erst nach den alten (≈ 150 000 Ticks), wirken also erst in langen Spielen.

### Schwächen
- Die neuen Projekte zählen nur in langen Spielen. Medizin kommt anfangs aus einem Labor, bis der Lebenszyklus weitere baut.
- Der Frühzugang rechnet mit der Nennrate; stockt die Forschung der Fraktion, kommt der Zugang mehr als 6000 Ticks vor dem echten Abschluss.
- Forschungsrezepte zeigt nur die Projektliste (und `ResearchRecipes.NamesOn` für spätere Anzeigen), nicht die Stationsinfo.
