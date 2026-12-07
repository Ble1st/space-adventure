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
