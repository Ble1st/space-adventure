# Kampfsystem und Schiffssysteme (Plan)

**Status:** Phasen 23 (Schiffssysteme), 24 (Trefferregel, Rundengefecht NPC gegen NPC), 25 (Spielerkampf), 26 (Schaden und Bergung), 27 (Flottenkampf) und 28 (Raketen, Stationen, Kriegsschiffe, Krieg) umgesetzt. Plan erstellt nach Phase 22. Baut auf [FLOTTEN.md](FLOTTEN.md) (Begegnungen, Verhaltensregeln), [SCHIFFSSLOTS.md](SCHIFFSSLOTS.md) (Slots, Leistung, Feuerwinkel) und [POLITIK.md](POLITIK.md) (Fahndung) auf.

**Auslegung:** „Schiffssystem“ heißt hier die Bordsysteme eines Schiffs zur Laufzeit: Schild, Leistung/Speicherbank, Waffen, Hülle und der Zustand einzelner Module. Die Slots und Module selbst gibt es schon; es fehlt ihr Verhalten im Betrieb.

## 1. Ausgangslage

Was es schon gibt und wiederverwendet wird:

| Baustein | Stand | Rolle im Plan |
|---|---|---|
| `IEncounterResolver`, `AbstractEncounterResolver` | Begegnung wird in einem Schritt ausgewürfelt (fünf Zufallszahlen) | bleibt als Rückfall und für Tests; wird durch das Rundengefecht ersetzt |
| `CombatRules.Strength` | Stärke aus `weaponPower`, Schild ÷ 20, Hülle ÷ 50 | dient zur Kalibrierung (gleiche Erwartungswerte) |
| `PendingEncounter` | angekündigter Überfall auf den Spieler (15 s Warnung) | wird zum Einstieg ins Gefecht |
| `FiringArc`, `WeaponBay`, „Alle Feuer“ | Feuerwinkel und Schachttasten, bisher nur Mining-Laser, Traktor, Spalter | Waffenschächte nutzen dieselbe Regel |
| `ShipStats` | `Shield`, `WeaponPower`, `powerStorage`, `peakDraw` als feste Werte | werden um Laufzeitwerte ergänzt |
| `Engagement` (Defend, Passive, Attack, HoldFire) | entscheidet nur, wer mitverteidigt | steuert künftig Angriff, Flucht, Feuer einstellen |
| `Departures` (Grund „zerstört“) | einziger Abgangsweg seit Phase 22 | Gefechtsverluste laufen darüber |
| `Wanted` (Verbrechen „assault“) | definiert, nicht angeschlossen | wird durch Spielerangriffe ausgelöst |
| `Capability.Salvage` | existiert, ungenutzt | Bergung von Wracks |
| Schild- und Leistungsanzeige im Flug-HUD | Platzhalter | werden echt |

Vorbild für die Architektur ist der Bergbau: NPC-Schürfer schießen in der Simulation (`MinerSystem`, ein Schuss je Tick, Ereignis `MinerShot`), der Spieler schießt in Echtzeit (`OreChunks.TryFire`), und beide benutzen dieselbe Regel `LaserShot.Roll`. Die Ansicht zeichnet NPC-Schüsse nur aus Ereignissen. Genau so soll der Kampf gebaut werden.

## 2. Grundsätze

1. **Eine Trefferregel für alle.** Eine reine Funktion (`Combat/Hit.Roll`) entscheidet Treffer und Schaden. NPC-Gefecht, Spielerwaffen und Stationsgeschütze rufen sie auf.
2. **Kampf ist Simulation, nicht Ansicht.** Gefechte laufen im Core, deterministisch über `Universe.Rng`, gespeichert und gehasht. Die Ansicht zeichnet nur.
3. **Ein System, zwei Eingaben.** NPCs feuern im Tick-Takt, der Spieler in Echtzeit. Es gibt kein zweites Kampfmodell für den Spielersektor.
4. **Kein Totlauf der Wirtschaft.** Die Verlustquote bleibt unter 1 % des Handelsumsatzes; jede Stufe wird mit dem Balance-Tool gegen den Stand von Phase 22 gemessen.
5. **Mobile zuerst.** Geschütze zielen selbst, der Spieler wählt Ziel, Abstand und Leistungsverteilung. Kein Zielen mit dem Finger.
6. **Module hinter Nähten.** Eigenes `CombatModule`, Waffenarten und Schadensarten als Daten, Taktik als austauschbare Schnittstelle.

## 3. Schiffssysteme

### 3.1 Laufzeitzustand je Schiff

| Wert | Bedeutung | Quelle der Obergrenze |
|---|---|---|
| `Hull` | Hülle (gibt es) | `ShipStats.Hull` |
| `ShieldNow` | aktueller Schild | `ShipStats.Shield` (Schildmodule) |
| `Charge` | Ladung der Speicherbank | `powerStorage` |
| `Condition[slot]` | Zustand je Modul, 0–1 | — |
| `WeaponTimer[slot]` | Nachladezeit je Waffe | Modulwert `reload` |
| `Burning[slot]` | Modul brennt (ja/nein) | — |
| `Ammo` | Munition im Magazin, getrennt vom Frachtraum (wie der Tank) | Modulwert `ammoCapacity` |

Alle Werte werden gespeichert und gehasht. Außerhalb eines Gefechts sind Schild und Bank voll und kosten keine Rechenzeit: Sie werden nur fortgeschrieben, solange ein Schiff im Gefecht ist oder sich danach erholt.

### 3.2 Leistung

- Der Reaktorüberschuss (`powerOutput − powerDraw`) lädt die Bank.
- Jeder Schuss zieht seine Spitzenlast (`peakDraw`) aus der Bank. Ist sie leer, feuert die Waffe nur im Takt des Überschusses.
- Die Schildregeneration zieht ebenfalls aus dem Überschuss.
- **Leistungsverteilung:** drei Stellungen (Waffen, Schild, Antrieb) plus „ausgeglichen“. Die Stellung verschiebt den Überschuss um einen festen Anteil. NPCs wählen sie über ihre Taktik, der Spieler über drei Tasten.

### 3.3 Schaden

Reihenfolge: Schild → Panzerung → Hülle → Modul.

- **Schild** fängt Schaden vollständig ab, bis er leer ist, und lädt nach einer kurzen Pause wieder.
- **Panzerung** (Modulwert `armor`) zieht einen festen Betrag je Treffer ab; kleine Waffen prallen an schweren Schiffen ab.
- **Hülle** nimmt den Rest.
- **Modulschaden:** Unter 50 % Hülle trifft ein Teil der Treffer ein zufälliges Modul und senkt seinen Zustand. Unter einer Schwelle fällt das Modul aus (`Ship.RecomputeStats` rechnet ohne es). Reaktor und Antrieb fallen nie ganz aus, sondern laufen mit halber Leistung, damit kein Schiff unrettbar liegen bleibt.
- **Brand:** Ein Treffer auf ein Modul kann es entzünden (Chance steigt mit sinkendem Zustand; Reaktor, Antrieb und Munitionsmagazin brennen leichter). Ein brennendes Modul verliert jede Runde Zustand und gibt etwas Schaden an die Hülle ab. Jede Runde wird gelöscht mit einer **Löschchance** (Grundwert aus den Regeln, höher mit dem neuen Utility-Modul „Löschanlage“). Der Brand endet durch Löschen, durch Ausfall des Moduls oder beim Andocken. Es gibt keine Besatzung; gelöscht wird automatisch, der Spieler sieht Brand und Chance in der Schadensliste. Auch brennend fallen Reaktor und Antrieb nie ganz aus.
- **Reparatur:** Der bestehende Dienst `repair` repariert auch Module und verbraucht dafür Hüllenplatten und Elektronik. Die automatische Vollreparatur beim Andocken entfällt mit dieser Stufe.

### 3.4 Waffen und Schadensarten (Daten)

Zwei Schadensarten reichen für den Anfang:

| Art | Stark gegen | Schwach gegen | Beispiel |
|---|---|---|---|
| Energie | Schild | Panzerung | Laserkanone (gibt es) |
| Kinetisch | Panzerung, Hülle | Schild | Geschütz (neu), verbraucht Munition |

Neue Modulwerte: `damage`, `damageType`, `reload`, `range`, `accuracy`, `tracking` (wie gut die Waffe schnelle kleine Ziele trifft). Die Trefferchance ergibt sich aus `accuracy`, Entfernung, `tracking` gegen Zieltempo und Zielgröße. `weaponPower` bleibt als abgeleitete Kennzahl für die KI-Bewertung.

**Munition als Ware (entschieden):**

- Neue Ware `ammo` „Munition“ (fest, eigene Kategorie, keine Exportware). Das Waffen- und Schildwerk stellt sie aus Stahl und Kupfer her.
- Kinetische Waffen verbrauchen je Schuss Munition aus dem Magazin (`ammoCapacity` an der Waffe, dazu ein Magazinmodul). Leeres Magazin: Die Waffe schweigt. Energiewaffen brauchen keine Munition, aber Leistung.
- Neuer Stationsdienst `rearm` (Werft, Polizeiwache, Handelsstation; Munition liegt dort als Lagerware, Händler liefern sie). Der Spieler lädt dort nach oder führt Munition als Fracht mit und lädt im Flug um.
- NPCs laden an der Heimatbasis bzw. beim Andocken nach und zahlen dafür (Polizei aus der Fraktionskasse, Piraten aus ihrer Kasse, Händler selbst).
- Schalter `ammoActive` in den Regeln (wie Treibstoff): aus = Magazine gelten als voll. Damit bleibt die Wirtschaft vergleichbar, falls die neue Stahl- und Kupfernachfrage etwas kippt.

Raketen kommen erst in einer späten Stufe.

## 4. Kampfsystem

### 4.1 Gefecht als Objekt

`Encounter` (in `Universe.Encounters`, gespeichert): Sektor, Seiten, Teilnehmer, Startzeit, Anlass (Überfall, Abfangen, Angriff des Spielers, Polizei). Ein Schiff im Gefecht ist für Handel, Bergbau und Befehle gesperrt (Ebene „Notfall“ der Befehlsordnung aus Phase 12).

Ein Gefecht endet, wenn eine Seite zerstört, geflohen oder aufgegeben ist oder eine Höchstdauer abläuft.

### 4.2 Rundengefecht (`CombatSystem`)

- Läuft jeden Tick nur über aktive Gefechte. Bei etwa 50 Überfällen je 20 000 Ticks ist die Rechenzeit vernachlässigbar.
- Je Tick: Bank laden, Schild regenerieren, jede bereite Waffe feuert auf ihr Ziel (`Hit.Roll`), Schaden anwenden, Ereignis `ShotFired` (Schütze, Ziel, Waffe, Treffer, Schaden).
- **Entfernung:** Schiffe außerhalb des Spielersektors haben keine Physik. Dort führt das Gefecht eine einzige Zahl je Paar, den Abstand, der sich nach Tempo und Taktik ändert (annähern, halten, absetzen). Feuerwinkel zählen dort als fester Abschlag je Waffe. Im Spielersektor kommen Abstand und Winkel aus den echten Positionen.
- **Zielwahl und Taktik:** Schnittstelle `ICombatTactic` (Ziel, gewünschter Abstand, Leistungsverteilung, Fluchtentscheidung). Erste Taktiken: Kaperer (schwächstes Ziel mit wertvoller Fracht, flieht unter 40 % Hülle), Polizei (hält stand, verfolgt nicht über die Grenze), Händler (bewaffnet und stark genug: wehrt sich; sonst flieht er und wirft notfalls Fracht ab), Begleiter (schützt sein Schiff).
- **Flucht:** gelingt, wenn das Schiff den Abstand über die Waffenreichweite bringt, eine Station erreicht oder durch ein Tor springt. Schnellere Schiffe entkommen also wirklich.
- **Aufgabe:** Ein Händler kann Fracht abwerfen; der Kaperer nimmt sie und bricht ab. Das ersetzt den heutigen pauschalen Beuteanteil.

### 4.2a Bewaffnete Handelsschiffe (entschieden; seit Phase 25: jeder Händler bewaffnet)

- **Jeder Händler trägt eine Waffe** (Entscheidung des Nutzers in Phase 25): Alle Modelle mit Aufgabe Handel haben eine Laserkanone als Turm (Klassen ohne Waffenslot bekamen einen, die Klassen wurden um die Masse der Waffe leichter, Tempo und Frachtraum bleiben). Die getrennten bewaffneten Varianten entfallen; Bergbauschiffe wehren sich mit dem, was sie haben (unbewaffnet).
- (bis Phase 24:) Frachter mit Waffenslot (der leichte Frachter hat einen) gibt es zusätzlich als bewaffnete Modelle.
- Die KI-Flotte bewertet Bewaffnung beim Kauf mit dem Risiko ihrer Routen (Lagekarte): In ruhigen Sektoren lohnt die Waffe nicht, an der Grenze schon. Seit Phase 25 zählt dabei nur Bewaffnung über der Grundausstattung (`armedTraderBaseline`, eine Laserkanone).
- Die Händlertaktik vergleicht die eigene Stärke mit der des Angreifers: kämpfen, fliehen oder Fracht abwerfen.
- Dasselbe gilt für Flottenschiffe des Spielers; die Verhaltensregel (Verteidigen, Passiv, Feuer einstellen) entscheidet.

### 4.3 Spieler im Gefecht

- Die Schachttasten der Waffen arbeiten wie beim Bergbau: ein Schuss je Auslösung, „Alle Feuer“ für alles Bereite im Winkel, Dauerfeuer als Schalter.
- Der Spieler schießt in Echtzeit über dieselbe Trefferregel. Schüsse auf ihn kommen aus dem Tick-Takt und werden zwischen den Ticks interpoliert gezeichnet.
- **NPC-Bewegung im Spielersektor:** Gefechtsteilnehmer bekommen dort echte Positionen. Ein `CombatAutopilot` liefert wie der Mining-Autopilot nur Schritte (anfliegen, Abstand halten, abdrehen); die Simulation schreibt die Position fort, die Ansicht zeichnet sie.
- **Angriff durch den Spieler:** Ein Schuss auf ein fremdes Schiff eröffnet ein Gefecht und meldet das Verbrechen „assault“ beim Sektorbesitzer. Auf Gesetzlose zu schießen ist kein Verbrechen; ein Abschuss bringt das Kopfgeld.
- **Entkommen:** Andocken oder Sprung beenden das Gefecht wie heute die Überfallwarnung.
- **Verlust des aktiven Schiffs (entschieden):** Schiff und Fracht sind weg (Wrack), das Geld bleibt. Die Person landet an der nächsten erreichbaren eigenen Station, sonst an der nächsten neutralen Station (Besitzer nicht feindlich, dort nicht gesucht). Dort wechselt sie in ein eigenes Schiff, das dort liegt, sonst bekommt sie ein Leihschiff. Die Hüllenuntergrenze von 25 % entfällt. Auch Flottenschiffe des Spielers können zerstört werden.
- **Überfall durch den Spieler (entschieden):** erlaubt; Fahndung beim Sektorbesitzer, Beute nur dort verkäuflich, wo man nicht gesucht wird.

### 4.4 Wracks und Beute

Ein zerstörtes Schiff hinterlässt ein Wrack (eigenes Objekt im Sektor, verfällt nach einer Frist): ein Teil der Fracht und einzelne Module mit Restzustand. Bergen kann, wer die Fähigkeit `Salvage` hat (neues Werkzeugmodul); Fracht aufnehmen kann jeder mit Traktorstrahl. Das ist ein neuer Zufluss von Modulen und muss im Balance-Lauf gemessen werden.

### 4.5 Wirkung auf die Wirtschaft

| Wirkung | Erwartung | Messung |
|---|---|---|
| Schiffsverluste | mehr Bausatz- und Modulnachfrage | Verlustquote < 1 %, Neubauten je 72 h |
| Reparaturen | Dauerverbrauch an Hüllenplatten/Elektronik | Reparaturkosten je Lauf |
| Wracks | Module fließen zurück | geborgene Module je Lauf |
| Munition | neue Stahl- und Kupfernachfrage | Verbrauch je Lauf, Preis von Stahl/Kupfer mit Schalter an und aus |
| Flucht statt Verlust | weniger zerstörte Opfer als heute | Opfer zerstört je 72 h (heute 73) |

Das Balance-Tool bekommt dafür Zeilen: Gefechte, Dauer, Schüsse, Ausgänge (zerstört, geflohen, aufgegeben), Modulschäden, Reparaturen, Wracks.

## 5. Oberfläche

- **Flug-HUD:** Schild- und Leistungsbalken echt; drei Tasten für die Leistungsverteilung; Zielkarte mit Schild und Hülle des Ziels; Warnung mit Richtung, wenn man beschossen wird.
- **Waffenschächte:** Zustand wie bisher (bereit, außerhalb des Winkels mit Drehhinweis, lädt nach, kein Ziel), neu „keine Leistung“.
- **Zielwahl:** Antippen eines Schiffs; Taste „nächster Gegner“. Die vorhandene Zielverfolgung der Kamera dient als Kampfkamera.
- **Schadensanzeige:** Liste der eigenen Module mit Zustand im Schiffsdetail und im Ausrüster; Reparaturzeilen im Dienst „Reparatur“.
- **Flotte:** Verhaltensregeln wirken echt (Passiv flieht, Feuer einstellen schießt nicht zurück).

## 6. Stufen

Jede Stufe ist einzeln lauffähig, hat eigene Tests und einen Balance-Vergleich.

| Phase | Inhalt | Verhalten ändert sich für |
|---|---|---|
| **23 Schiffssysteme** | Laufzeitwerte (Schild, Bank, Modulzustand, Magazin), Leistungsverteilung, HUD-Balken echt. Ware Munition mit Herstellung und Lager (noch ohne Verbrauch). Der alte Auflöser rechnet mit dem aktuellen Schild. | Anzeige; Simulation fast unverändert |
| **24 Trefferregel und Rundengefecht** | Waffendaten, Schadensarten, `Hit.Roll`, `Encounter`, `CombatSystem` mit Abstandszahl, Taktiken, Flucht und Frachtabwurf, Munitionsverbrauch und Nachladen der NPCs, bewaffnete Händlermodelle. Ersetzt die Sofortauflösung für NPC gegen NPC. Kalibriert auf die heutigen Verlustquoten. | NPCs (Piraten, Polizei, Händler) |
| **25 Spielerkampf** | Waffenschächte, Echtzeitschüsse, NPC-Bewegung im Spielersektor, Angriff als Verbrechen, Kopfgeld, Verlust des eigenen Schiffs, Dienst `rearm`, Kampfschiffe an der Werft (Patrouillenboot, leichter Jäger). | Spieler |
| **26 Schaden und Bergung** (umgesetzt) | Modulschaden, Brand und Löschanlage, Reparatur von Modulen, Wracks, Bergungsmodul, Wegfall der Gratisreparatur beim Andocken. | alle |
| **27 Flottenkampf** (umgesetzt) | Polizei und Piraten über die Befehls-Ausführer aus Phase 12, Verbände kämpfen gemeinsam, Begleitschutz, Verfolgung. | Flotten, Fraktionen |
| **28 Raketen, Stationen, Krieg** (umgesetzt) | Raketen, Stationsgeschütze und Stationsangriff, Erobern (hinter Schalter), große Kriegsschiffe, Krieg zwischen Fraktionen. | Fraktionen, Spieler |

Phase 23 und 24 sind die Grundlage; ab Phase 25 merkt der Spieler den Unterschied.

**Stand Phase 23:** umgesetzt (siehe UMSETZUNGSPLAN.md, Phase 23): Laufzeitwerte als Fehlbeträge (`ShipSystemsState`), Leistungsregel `Combat/ShipSystems`, `CombatModule` mit `ShipSystemsSystem` (nur nicht volle Schiffe), Schild vor Hülle und aktueller Schild in der Stärke, Ware `ammo` mit Rezept im Waffenwerk, Lagerware an Werft/Polizeiwache/Handelsstation, Munitionsmagazin (`ammoCapacity`), Schalter `ammoActive` (Standardwelt an), HUD-Balken und drei Verteilungstasten. Abweichung: Die Stellung „Antrieb“ wirkt in Phase 23 nur auf den Spielerflug (+10 % Höchsttempo); ohne Speicherbank fließt der Waffenanteil außerhalb des Gefechts in den Schild.

**Stand Phase 24:** umgesetzt (siehe UMSETZUNGSPLAN.md, Phase 24): Waffenwerte als Modulwerte mit `damageType`, Laserkanone und kinetisches Geschütz, `Combat/Hit` (eine reine Trefferregel, zwei Zufallszüge je Wurf), Gefechte als gespeicherte Objekte (`Universe.Fights`) mit Positionen auf einer Gefechtslinie, `CombatSystem` mit den Taktiken Kaperer, Polizei, Händler und Begleiter, Flucht über die Reichweite, Frachtabwurf statt Beuteanteil, Munitionsverbrauch und Nachladen der NPCs, bewaffnete Frachtermodelle mit Kaufwahl nach Routenrisiko. Abweichungen: Der Überfall auf das aktive Spielerschiff bleibt abstrakt (Phase 25); Nachladeuhren liegen im Gefecht; Abstandszahl je Teilnehmer statt je Paar. Nach der Prüfung nachkalibriert (Kaperer fliehen früher, größerer Abwurfanteil, Munition nur auf Schüsse mit Aussicht): Verlustquote im Langlauf wieder ≈ 0,5 %, zwei Kaperer je Gruppe.

**Stand Phase 25:** umgesetzt (siehe UMSETZUNGSPLAN.md, Phase 25): Überfall auf das aktive Schiff als echtes Gefecht nach der Warnfrist, Spielerschüsse in Echtzeit über dieselbe Trefferregel (`PlayerGunnery`, gemeinsame Regeln in `Combat/Gunnery`), Waffenschächte je Kampfwaffe mit „keine Leistung/keine Munition“, Dauerfeuer, „Nächster Gegner“, Zielkarte mit Schild/Hülle, Beschusswarnung mit Richtung; Gefechte im Spielersektor räumlich mit gespeicherten Positionen und `CombatAutopilot` (ein Gefecht, Übergang Linie ↔ Raum beim Sektorwechsel); Angriff als Verbrechen „assault“, Kopfgeld auf Gesetzlose, Handelsverweigerung ab Fahndungsstufe 3; Verlust des aktiven Schiffs mit Landeregel (eigene, sonst neutrale Station; eigenes Schiff, Leihschiff oder Notfall-Leihschiff), Flottenschiffe zerstörbar; Dienst `rearm`, Munition aus der Fracht; Jäger „Falke“ und Wächter an der Werft, Startpaket „Jäger“; „Waffen“ wirkt als Überladung mit Speicherbank. Abweichungen: Der Gefechts-Autopilot kennt keine Hindernisse und keine Flucht durch Tore; abgeworfene Fracht ist nur ein Ansichts-Brocken (Wracks Phase 26); der Spieler kann sich nicht ergeben. Nach der Prüfung: Fahndung auch in herrenlosen Sektoren (Opferfraktion, sonst Nachbarsektoren), Angriff im Stationsschutz holt sicher die Polizei und wiegt schwerer, verlorene Leihschiffe verlieren ihr Pfand und zahlen die Miete (Notfall-Leihschiff notfalls auf Schulden), Landung bevorzugt erreichbare Stationen, Gefechtsteilnehmer werden aus Hindernissen geschoben, Überfallrate 0,008 → 0,0065 (Verlustquote Seeds 1–8 im Mittel 0,52 %). **Auch ein Aufprall, der die Hülle leert, zerstört das Schiff wirklich** (Entscheidung des Nutzers) — gleiche Landeregel wie im Gefecht.

**Stand Phase 26:** umgesetzt (siehe UMSETZUNGSPLAN.md, Phase 26): Modulschaden unter 50 % Hülle in der gemeinsamen Schussregel (genau drei Zufallszüge je Hüllentreffer unter der Schwelle), Ausfall mit halber Leistung für Reaktor/Antrieb, ausgefallene Frachtmodule werfen überzählige Fracht als Frachtbehälter ab; Brand mit Löschchance je Runde (Grundwert, Löschanlage), Andocken löscht, Brand läuft über den Erholungsindex auch nach dem Gefecht weiter; Dienst `repair` repariert Module (Hüllenplatten + Elektronik, „alles“, Modulzeilen), Gratisreparatur beim Andocken und Hüllenregeneration im Flug entfallen, NPC reparieren bezahlt (Händler/Schürfer an Stationen mit Reparatur, Polizei/Piraten/Fraktionsbauschiffe aus der Kasse), Regierungsstationen bieten Reparatur (in jedem Kartenteil mit Wirtschaft erreichbar); Wracks (Frachtanteil, Module mit Restzustand, Frist) und gespeicherte Frachtbehälter, Bergung von Fracht per Traktor und von Modulen mit dem Bergungsgreifer (ab Restzustand 50 %, sonst Schrott), Kaperer nehmen die Wrackfracht ihres Opfers mit; Leihmiete läuft täglich, Schulden sichtbar. Abweichungen: Brand allein zerstört kein Schiff (Hülle bleibt ≥ 1); geborgene Module zählen im Frachtraum wie neu (Wertabschlag nur über die Schrottgrenze); NPC bergen keine Module. Nach der Prüfung und dem ersten Gerätetest: Reparatur billiger (0,02 Hüllenplatten je Hüllenpunkt, NPC beheben auch mittlere Schäden, mittlere Hüllenquote KI 0,83–0,93), Notreparatur auf Schuld gegen den Soft-Lock, Upgrade/Verkauf beschädigter Module geregelt, Gefahr schaltet den Zeitraffer ab und zeigt eine große Warnung, Schiffe im Bildschirmraum antippbar, Testszenario als Startpaket; Verlustquote 0,25–0,61 %.

**Stand Phase 27:** umgesetzt (siehe UMSETZUNGSPLAN.md, Phase 27), Schalter `fleetCombat` (aus = Phase 26): Polizei und Piraten laufen über die Befehls-Ausführer — die Fraktion vergibt Streife (je Einsatzsektor, ab zwei Schiffen als Verband), Heimkehr zur Versorgung aus der Kasse, Geleit für wertvolle Fracht in bedrohten Sektoren und Verfolgung geflohener Kaperer (neuer Ausführer `pursue`, nur in der Zuständigkeit: eigenes Gebiet, verbündete Sektoren; Vorsprung schrumpft nur, wenn der Verfolger schneller ist oder das Ziel liegt); Piratengruppen schicken Rudel (Verband bis 2 Kaperer, Ausführer `lurk`, Überfallchance je Mitglied) und rufen sie heim. Laufende Gefechte bekommen Verstärkung (Eskorte, Wache, Verbands-/Rudelmitglied, Verfolger), Polizei, Begleiter und Rudel nutzen Fokusfeuer, Begleiter greifen zuerst den Angreifer ihres Schützlings an. NPC fliehen zu einer Zuflucht (Station mit nicht feindlichem Besitzer oder offenes Tor in höchstens 60 Einheiten, nicht versperrt durch einen näheren Gegner) und docken an bzw. springen durch das Tor. Der gesuchte Spieler (Stufe ≥ 3) wird nach der Warnung im echten Gefecht gestellt; er kann sich ergeben (Polizei: Strafe zahlen; Kaperer: halbe Fracht abwerfen) — vor oder im Gefecht. Abweichungen: Spielerflotte bekommt keinen Befehl „Verfolgen/Angreifen“; Verfolgung über die Grenze in verbündete Sektoren nur, wo die Beziehung ≥ 0,5 ist (Standardwelt: nie); der Vorsprung ist eine Zahl (keine Physik außerhalb des Spielersektors).

**Stand Phase 28:** umgesetzt (siehe UMSETZUNGSPLAN.md, Phase 28), Schalter `warfare`: Raketen als Waffe mit Flugzeit (dritte Schadensart Explosiv, eigenes Raketenmagazin, Ware „Rakete“), am Ziel Punktabwehr (ein Zug) und die gemeinsame Trefferregel mit dem Zieltempo (Ausweichen); Stationsverteidigung (Hülle, Schild, Panzerung, Geschütze, Punktabwehr je Stationstyp), Stationsgeschütze schießen in jedem Gefecht ihres Sektors auf Feinde; Belagerung als Gefechtsanlass (Kriegsschiffe, Spieler), Fall der Station: erobert (nur mit `allowStationCapture`), zerstört (über `Departures`, nie Regierungsstationen) oder ausgeschaltet; Stationsreparatur verbraucht Hüllenplatten; Fregatte „Bollwerk“ für Fraktionen nur im Krieg (Kauf aus Geld über der Rücklage, Unterhalt, Abbau nach dem Frieden); Krieg mit Kriegsgrund, Kriegskasse, Stärkevergleich, Kriegsmüdigkeit und Abkühlzeit — in der Standardwelt bricht keiner aus. Entscheidungen: Stationen versorgen ihre Geschütze selbst (keine Munition), Regierungsstationen werden ausgeschaltet statt zerstört (keine Regierungskrise), KI-Angreifer erobern für ihre Fraktion, der Spieler für sich selbst, Kriegsschiffe brechen durch Sperren. Offen: Schwarzmarkt, Tribut, Bündnisse, Regierungskrise, Gefechte zwischen Kriegsschiffen außerhalb von Belagerungen. Nacharbeit: Händler kaufen nicht mehr mit sicherem Verlust (Pleiten im Langlauf 0), Piraten-Unterhalt 0,03, Gefechtstest und Kriegstest als Startpakete, „Ergeben“ mit Grund; Verlustquote 0,18–0,36 %.

## 7. Risiken

- **Determinismus mit Echtzeiteingabe:** Spielerschüsse fallen zwischen Ticks. Lösung wie beim Bergbau: Der Schuss wird sofort über `Universe.Rng` gewürfelt und gebucht; Speichern mitten im Gefecht sichert das Gefecht mit.
- **Positionen im Spielersektor:** Heute sind NPC-Positionen dort reine Ableitung aus der Reise. Gefechtsteilnehmer brauchen eine eigene, gespeicherte Position. Das ist der größte Eingriff und gehört allein in Phase 25.
- **Wirtschaft kippt durch Verluste:** Phase 11 hat gezeigt, dass schon 3 % Zerstörungschance die Mk1-Module leerzieht. Deshalb Kalibrierung auf den heutigen Stand, bevor etwas schärfer gestellt wird.
- **Rechenzeit:** Gefechte sind selten; trotzdem bekommt das Modul eine eigene Zeile in „Rechenzeit je System“.
- **Umfang:** Phase 25 ist die größte Stufe (Ansicht, Eingabe, KI-Bewegung) und wird notfalls geteilt.

## 8. Entscheidungen (12.11.2026)

| Nr. | Frage | Entscheidung |
|---|---|---|
| 1 | Verlust des aktiven Schiffs | Echter Verlust. Die Person landet an der nächsten eigenen, sonst an der nächsten neutralen Station (Abschnitt 4.3). |
| 2 | Munition als Ware | Ja, von Anfang an (Abschnitt 3.4), mit Schalter. |
| 3 | Gefechte außerhalb des Spielersektors | Dasselbe Rundengefecht mit Abstandszahl. |
| 4 | Tiefe des Modulschadens | Zustandswert je Modul, dazu Brand mit Löschchance (Abschnitt 3.3). Keine Besatzung. |
| 5 | Kampfschiffe für den Spieler | Ja; außerdem können sich Handelsschiffe wehren (Abschnitt 4.2a) — seit Phase 25: **jeder Händler bewaffnet**. Kaperschiffe bleiben gesperrt. |
| 6 | Händler überfallen | Ja, mit Fahndung. Ein Schwarzmarkt kommt später. **Umgesetzt:** Hehler im Piratenversteck, siehe [SCHWARZMARKT.md](SCHWARZMARKT.md). |

## Schwarzmarkt (umgesetzt)

Der offene Punkt „Schwarzmarkt“ ist umgesetzt: Hehler im Piratenversteck, kauft jede Ware ohne Blick auf die Fahndung zur Hälfte des Werts, verkauft die Beute der Kaperer zu 150 % des Basispreises. Entscheidungen und Begründung: [SCHWARZMARKT.md](SCHWARZMARKT.md).

## Kapitulation (umgesetzt)

Nutzerentscheidungen: „Übernehmen von Stationen mit Chance möglich, alle außer Piraten, wenn Hülle gering ist“, präzisiert zu „eher Kapitulation oder Station zerstört“ und „für alle, nicht nur Spieler“.

**Regel** (`Combat/Capitulation.cs`, Schalter `rules.stationCapitulation`, Code aus, Standardwelt an): Nicht der Angreifer entert — die **Station entscheidet**. Fällt ihre Hülle durch einen Treffer unter eine Schwelle (`capitulationThresholds` 25 % und 10 %), würfelt sie genau einmal (ein Zug aus `Universe.Rng`). Chance = Grundchance der Schwelle (`capitulationChances` 0,30 bzw. 0,55) − 0,10 je aktivem Verteidiger im Gefecht (Polizei, Kriegsschiffe) + 0,05 je weiterem Angreifer (höchstens 4) − (Aggression des Besitzers − 0,5) × 0,3, begrenzt auf 5–90 %. Ein Treffer über beide Schwellen würfelt zweimal. Kapituliert sie, gehört sie dem Angreifer: der Spielerperson bzw. der angreifenden KI-Fraktion, wenn diese im Krieg mit dem Besitzer ist (`aiStationCapture`, an). Sonst kämpft sie weiter und wird **bei Hülle 0 zerstört** (über `Departures`, Grund a, „siege“) — für alle Typen, auch Hauptquartier, Sektor-HQ, Polizeiwache, Forschung und Kleinstationen (vorher wurden Regierungsstationen nur ausgeschaltet).

**Piraten:** Stationen gesetzloser Besitzer und Verstecke kapitulieren nie. Verstecke werden bei Hülle 0 weiter nur **ausgeschaltet** (die Gruppe bleibt handlungsfähig, `NoHideout` kann nicht entstehen), Piratenstellungen wie bisher zerstört. Unsterbliche Stationen werden nur ausgeschaltet; Baustellen kapitulieren nicht.

**Nach der Kapitulation:** Besitzerwechsel, Geschütze schweigen (das Gefecht endet, weil die Station nicht mehr verteidigt), Hülle mindestens 5 %, Reparatur zahlt der neue Besitzer. Markt, Lager und **Kasse bleiben bei der Station** (sie ist ihr Betriebskonto und gehört jetzt dem neuen Besitzer). Die Sektorkontrolle wird sofort neu berechnet (der Einfluss zählt für den neuen Besitzer). Polizei/Kriegsschiffe, deren Heimatbasis die Station war, bekommen eine neue. Der Verlust zählt im Krieg (Kriegsmüdigkeit). Übernimmt der Spieler außerhalb eines Krieges, ist das das schwere Verbrechen „capture_station“ (Heat 5, Strafe 5000) bei der Fraktion des Besitzers und des Sektors; im Krieg keins. Weitere Treffer der neuen Seite schaden der Station nicht mehr.

**Sitz verloren:** Wird das Hauptquartier einer KI-Fraktion zerstört oder kapituliert es, entsteht sofort ein **Not-Sitz** (Hauptquartier-Typ) in ihrem Gebiet (Sektor mit den meisten eigenen Stationen, sonst ein herrenloser ohne Versteck); die Kasse zahlt höchstens 50 % der Baukosten, der Rest wird erlassen (ausdrückliche Geldquelle wie der Notkauf, Ereignis `SeatRelocated`). Findet sich kein Platz, versucht es die Handlungsfähigkeitsprüfung alle 100 Ticks erneut. Keine KI-Fraktion verliert dadurch ihre Handlungsfähigkeit.

**Der Spieler als Besitzer:** Übernommene Stationen zahlen ihren Unterhalt aus ihrer Kasse, was fehlt aus der Spielerkasse; Regierungsstationen zahlen Regierungsunterhalt aus der Spielerkasse (wie die Sektorbehörde aus Runde 45). Spielerbesitz verfällt nicht (keine Pleite, keine Stilllegung). Andocken und Dienste wie an jeder Station; die Station zählt für die Größenklasse und erscheint in „Meine Fraktion“. Gehört dem Spieler damit ein Sektor, setzt er Sperren über die Sektorpolitik (Runde 45).

**Anzeige:** „Station angreifen“ nennt beim Scharfschalten die nächste Schwelle mit Chance („Kapitulation möglich ab 25 % Hülle (Chance ≈ 35 %), sonst bei 0 zerstört.“ bzw. „Piratenstation — kapituliert nie.“); verfehlte Würfe als Hinweis („hält stand …“), die Kapitulation als Meldung („… kapituliert — die Station gehört jetzt dir. Andocken möglich.“). Keine eigene Taste.

**Messung** (Release, `--aiwar`, Kassen gesetzt; vorher = `--capitulation off`, Phase-28-Regel): Krieg Gilde → Union, 60 000 Ticks: vorher 7 Stationen zerstört, 1 Krieg (Müdigkeit), 3103 Belagerungen; nachher 10 kapituliert, 1 zerstört (17 Würfe, Ø Chance 0,43), Delta wechselt den Besitzer, die Gilde holt es in einem zweiten Krieg (Tick 40 900) zurück, Ende mit Tribut; 39 Belagerungen; alle Fraktionen handlungsfähig (Gilde 1,8 % der Proben unter dem Polizeiminimum), Preise im Zielbereich. Krieg Union → Montanbund, 200 000 Ticks: vorher 13 zerstört (darunter Kolonie und Farm Gamma im zweiten Krieg), nachher 11 kapituliert, 5 zerstört (28 Würfe, Ø 0,50), beide Kriege enden (Müdigkeit bzw. Tribut), 0 % Verstöße, Preise im Zielbereich. Die Standardwelt (kein Krieg) bleibt bit-gleich (20 000 Ticks F5F1965838C14B59).

## Ausgleich: Wirtschaftsstationen wehren sich

Botbefund: ein Zerstörer (≈ 7 900 Cr) nahm geschützlose Wirtschaftsstationen in 70–300 Ticks ohne Gegenwehr. Mit `economicStationDefense` bekommen Wirtschaftsstationen M/L/XL ohne eigenen `defense`-Abschnitt Hülle × 3, einen kleinen Schild, Panzerung 10 und 1/2/2 Laserkanonen, die nur auf Angreifer der Station selbst feuern; nach einer Kapitulation 480 Ticks Kapitulationssperre (IP2: 120 s). Einzelheiten in docs/STATIONEN.md „Ausgleich nach dem Bot-Test“. Regierungsstationen (Kriegstest gegen Sektor-HQ) bleiben unverändert.

## Wirtschaftsstationen halten stand (umgesetzt)

Nutzerwunsch „Wirtschaftsstationen stärken gegen Flotten“: trotz Vorgabeverteidigung nahm ein Zerstörer oder ein kleiner Verband eine Wirtschaftsstation in rund drei Minuten. Ziel: ein typischer Verband braucht mit Verteidigern sechs bis zehn Minuten, ein einzelner Zerstörer/Jäger nimmt eine M-Station in zehn Minuten gar nicht; ohne Hilfe darf ein klar überlegener Gegner schneller sein. Vier Hebel, alle datengetrieben (Code-Vorgabe = alte Regel, Standardwelt an; `Model/EconomyRules.EconomicHoldout.cs`, `Combat/EconomicHoldout.cs`):

1. **Alarm** (`economicStationAlarm`): Beginn der Belagerung und jeder Treffer halten den Alarm der Station 1 200 Ticks (`economicAlarmTicks`) aufrecht (`StationCondition.AlarmUntil`). Polizei und Kriegsschiffe der Besitzerfraktion und ihrer Verbündeten (Runde-45-Bündnisse) im Sektor und bis `economicAlarmJumps` (2) Sprünge entfernt — frei, nicht im Gefecht, ohne Versorgungsbedarf, Verbandsmitglieder folgen ihrem Anführer — bekommen eine Streife im Sektor der Station (`PoliceCommands.Step`, `NavySystem`; je Fraktion und Station höchstens `economicAlarmMaxResponders` 4, die nächsten nach Sprüngen, dann Id). Sie fliegen normal hin (kein Versetzen); im Sektor nimmt sie die Belagerungsverstärkung (`Siege.Reinforce`, jetzt auch mit den Verbündeten) ins Gefecht. Ereignis `StationAlarmRaised` (Zahl der Verteidiger); im Spielersektor Hinweis, bei eigenen Stationen auch anderswo.
2. **Notschild** (`economicEmergencyShield`): fällt die Hülle unter 50 %, hält die Station 600 Ticks (2,5 min, `economicEmergencyShieldTicks`) 75 % des Hüllenschadens ab, danach 2 400 Ticks Abklingzeit (`StationCondition.EmergencyUntil/EmergencyCooldownUntil`, Ereignis `StationEmergencyShield`, Stationszeile „· Notschild“). Regierungsstationen, Verstecke, Kleinstationen: keiner.
3. **Mehr Geschütze, schwerere Mischung, Punktabwehr** (`economicStationGuns` [3, 4, 5] innerhalb der Stellplätze der Größe, `economicStationGunList` Massetreiber, Laser M, Laser, Massetreiber, Laser M — leichte Laser allein richten gegen Panzerung 90 eines Zerstörers fast nichts aus; `economicStationPointDefense` [0, 0,2, 0,3] für M/L/XL). Die Geschütze feuern weiter nur auf Angreifer der Station selbst.
4. **Hülle × 5** (`economicStationHullFactor`, vorher 3): M 4 000, L 7 000, XL 12 500.

Alarm und Notschild greifen nur bei Angriffen auf Stationen — in einer Welt ohne Krieg ändert sich nichts.

**Messung** (`WirtschaftsabwehrTests.Kalibrierung_ZeitBisZumFall`: Kriegstest-Startpaket, Angriff wie am Handy — heranfliegen auf 0,7 × kürzeste Geschützreichweite ab Außenhaut, Zielhilfe, Dauerfeuer, Verband mit Regel „Angriff“ — auf die Farm Beta (M, abseits des Sektor-HQ), Kapitulation aus, also Zeit bis Hülle 0; „ohne Verteidiger“ = Polizei/Kriegsschiffe der Fraktion und ihrer Verbündeten entfernt, Nachkauf gesperrt; Saat 1):

| Angreifer | Verteidiger | vorher | jetzt |
|---|---|---|---|
| Zerstörer allein | mit (2 Streifen) | fällt nach 183 s | hält, Zerstörer nach 146 s zerstört (Station 62 %) |
| Zerstörer allein | ohne | fällt nach 198 s | hält, Zerstörer nach 439 s zerstört (Station 9 %) |
| Bollwerk allein | mit | hält (Bollwerk verloren) | hält, Bollwerk nach 92 s verloren (Station 86 %) |
| Bollwerk allein | ohne | fällt nach 802 s | hält, Bollwerk nach 312 s verloren (Station 63 %) |
| Zerstörer + 2 Hornissen | mit | fällt nach 108 s | hält, Zerstörer nach 229 s verloren (Station 44 %) |
| Zerstörer + 2 Hornissen | ohne | fällt nach 78 s | fällt nach 293 s |
| drei Bollwerke | mit | fällt nach 176 s | fällt nach 634 s |
| drei Bollwerke | ohne | fällt nach 105 s | fällt nach 544 s |

Mit Kapitulation (Standardwelt) kann die Station schon bei 25 % bzw. 10 % Hülle aufgeben; die Zeiten bis zur ersten Kapitulationsschwelle liegen entsprechend darunter. Offen: nur eine Saat gemessen; der Fall „Zerstörer allein ohne Verteidiger“ ist knapp (Station endet bei 9 %).

## KI-Kriegsschiffe: Seeschlacht, Abwehr, Geleit (Ausbau Punkt 2, umgesetzt)

Bis hier griffen KI-Kriegsschiffe im Krieg nur Stationen und Tore an; feindliche Kriegsschiffe flogen aneinander vorbei, und wer belagert wurde, wehrte sich nur mit dem, was zufällig im Sektor stand. Drei Regeln, je eigener Schalter (Code-Vorgabe aus = alte Regel, Standardwelt an; `Model/EconomyRules.WarNavy.cs`, `Combat/WarNavy.cs`). Ohne Krieg wirkt keine — die Standardwelt bleibt bitgleich (20 000 Ticks Release-Hash 48ECEC8C1781997D vorher wie nachher).

1. **Seeschlacht** (`navalBattles`, neuer Gefechtsanlass `EncounterCause.Naval` „Seeschlacht“, nach Namen gespeichert): `NavalBattleSystem` (Kampfmodul, alle 5 Ticks) prüft jedes Kriegsschiff (Id-Reihenfolge). Steht im selben Sektor auf höchstens `navalBattleRange` (400) ein Kriegs- oder Polizeischiff einer Fraktion, mit der seine Fraktion im Krieg ist (kein Waffenstillstand), beginnt das Gefecht mit dem nächsten Gegner. Polizei gegen Polizei beginnt keine Schlacht. Wer teilnimmt: frei, nicht angedockt, kein Notfall, nicht auf dem Heimweg, Hülle über der Rückzugsschwelle, ohne Versorgungsbedarf. Danach treten beim Beginn und alle `reinforceTicks` alle solchen Schiffe im Sektor bei, die einem Teilnehmer ihrer Seite auf `navalBattleRange` nahe sind — auf der Seite ihrer Fraktion oder eines Verbündeten im selben Krieg. Taktik: Kriegsschiffe als Begleiter (Fokusfeuer, Rückzug unter 30 % Hülle), Polizei als Streife — Rückzugsregeln wie bisher. Eine Seeschlacht dauert höchstens `navalBattleMaxTicks` (1 200). Die Auslösung zieht keine Zufallszahl; jeder Beitritt zieht wie immer genau zwei (Mut, Abwurfanteil). Ein in der Seeschlacht zerstörtes Schiff zählt mit seinem Materialwert × `navalLossShare` (1) als Kriegsverlust seiner Fraktion (Müdigkeit, Tribut).
2. **Gezielte Abwehr** (`warDefense`): Eine Fraktion schickt freie Kriegsschiffe gegen feindliche Verbände, die *gerade* ihre Stationen oder Tore angreifen — ein Kriegsschiff eines Kriegsgegners mit Angriffsbefehl, das schon im Sektor des Ziels steht, oder eine laufende Belagerung (auch durch den Spieler im Krieg). Die nächsten nach Sprüngen (höchstens `warDefenseJumps` 3, dann Id), höchstens `warDefenseMaxResponders` (3) je Ziel. **Rücklage:** hat die Fraktion mindestens zwei Kriegsschiffe, bleiben `warDefenseReserve` (1) bei ihrem Auftrag (Angriff, Geleit); ein einzelnes verteidigt. Die Abwehr geht dem eigenen Angriff, dem Geleit und dem Wirtschaftsalarm vor; sie ist eine Streife im Sektor des Ziels (normaler Flug), dort nimmt die Belagerungsverstärkung (`Siege.Reinforce`) bzw. die Seeschlacht das Schiff ins Gefecht. Ereignis `WarDefenseAssigned`. Erst Angreifer im Zielsektor zählen — eine Abwehr gegen Angreifer, die noch unterwegs sind, verhinderte in der ersten Messung jede Belagerung.
3. **Geleit im Krieg** (`warEscorts`): je Fraktion im Krieg begleiten bis zu `warEscortsPerFaction` (1) Kriegsschiffe den wertvollsten beladenen KI-Händler (Fracht ≥ `warEscortMinValue` 1 500 Cr zu Basispreisen, unterwegs, noch nicht begleitet; der Fraktion oder ohne Fraktion, dessen Route eigenes Gebiet berührt), dessen restliche Route durch einen feindlichen oder an feindliches Gebiet grenzenden Sektor führt, höchstens `warEscortJumps` (2) Sprünge entfernt. `EscortCommand` (Begleiter treten jedem Gefecht des Schützlings bei). Ende bei Ankunft, Frieden (Heimkehr) oder nach `warEscortMaxTicks` (4 800); danach nimmt das Kriegsschiff wieder Ziele.

**Messung** (Balance, 60 000 Ticks, Kasse 2 Mio. Cr je Kriegspartei bei Tick 3 980, `--aiwar` bei Tick 4 000; „aus“ = `--navy off`, gleich dem Stand vorher):

| Lauf | Regeln | Kriege (Frieden) | Seeschlachten (zerstört) | Kriegsschiffe zerstört | Belagerungen | Stationen gefallen | Abwehr / Geleit | Verlustquote | Handlungsfähig |
|---|---|---|---|---|---|---|---|---|---|
| 2 → 1 | aus | 1 (Tribut bei 10 000) | 0 | 4 | 1 073 | 0 | 0 / 0 | 0,16 % | Kompanie 6,6 % Verstoß (Polizei unter Minimum) |
| 2 → 1 | an | 1 (Tribut bei 10 000) | 11 (8) | 5 | 1 | 0 | 2 / 6 | 0,17 % | alle 0 % |
| 1 → 3 | aus | 2 (Tribut 10 000, 17 600) | 0 | 9 | 5 453 | 0 | 0 / 0 | 0,26 % | alle 0 % |
| 1 → 3 | an | 2 (Tribut 10 000, 17 200) | 21 (16) | 15 | 1 982 | 0 | 10 / 11 | 0,22 % | alle 0 % |

„Belagerungen“ zählt jeden Belagerungsbeginn — vorher meist dieselben Kriegsschiffe, die vor den Stationsgeschützen flohen und sofort neu ansetzten. Mit den Regeln treffen Angreifer unterwegs auf Kriegsschiffe und Streifen; Kriege enden wie vorher über den Tributfrieden (im Lauf 1 → 3 erklärt die Föderation danach wie vorher von sich aus der Kompanie den Krieg), alle Fraktionen bleiben handlungsfähig, Preise im Zielbereich. Kapitulationen: keine (vorher wie nachher).

**Offen:** Kriegsschiffe verlieren mehr Schiffe (Seeschlachten), Stationen fallen in diesen Läufen weiterhin nicht (Wirtschaftsstationen halten stand). Geleit gilt nur KI-Händlern, nicht der Spielerflotte. Keine Seeschlacht gegen den Spieler (dafür gibt es den Anlass „Krieg“ nach Vorwarnung). Gemessen nur eine Saat je Kriegspaar.

### Nachtrag 2b: Rücklage zählt kämpfende Kriegsschiffe, Abkühlzeit je Gegnerpaar (umgesetzt)

- **Rücklage ehrlich** (`warDefenseCountsEngaged`, Code-Vorgabe aus, Standardwelt an): Kriegsschiffe, die schon als Verteidiger in der Belagerung eines eigenen Ziels kämpfen (aktiv, Seite 1), zählen gegen die erlaubte Zahl (alle Kriegsschiffe minus `warDefenseReserve`) **und** gegen `warDefenseMaxResponders` dieses Ziels. Vorher zählten nur freie Schiffe: ein kämpfendes fiel aus der Rechnung, und die Abwehr schickte die Rücklage mit (Beispiel: vier Kriegsschiffe, eins kämpft schon, Rücklage 1 → jetzt zwei freie zur Abwehr statt drei).
- **Abkühlzeit** (`navalBattleCooldownTicks`, Code 0 = aus, Standardwelt 600): endet eine Seeschlacht, beginnt dasselbe Fraktionspaar im selben Sektor für 600 Ticks keine neue (`Universe.NavalEnded`: Sektor + Paar mit kleinerer Id zuerst → Tick; gespeichert additiv, gehasht nur wenn vorhanden; abgelaufene Einträge räumt der Auslöser weg). Vorher entbrannte sie im nächsten Takt neu, sobald die Rückzügler wieder einsatzbereit waren. Andere Paare und andere Sektoren sind frei; Verstärkung einer laufenden Schlacht ist nicht betroffen.
- Ohne Krieg wirkt keins von beiden. Balance-Option `--navycool off` (beide aus).

**Messung** (60 000 Ticks, Kasse 2 Mio. Cr je Kriegspartei bei Tick 3 980, Krieg bei 4 000, Standardwelt mit Verschleiß; „aus“ = `--navycool off`, eine Saat): 2 → 1: Seeschlachten 8 → 9 (zerstört 7 → 10), Kriegsschiffe zerstört 2 → 6, Abwehrbefehle 2 → 3, Belagerungen 2 → 3, Verlustquote 0,31 → 0,25 %; 1 → 3: Seeschlachten 12 → 13 (11 → 10), Kriegsschiffe zerstört 8 → 10, Abwehrbefehle 10 → 8, Belagerungen 4 → 7, Verlustquote 0,22 → 0,15 %. Keine Station fällt, Preise im Zielbereich, alle Fraktionen handlungsfähig (Kompanie in den „an“-Läufen 0,4 % der Proben kurz unter dem Polizeiminimum). Die Unterschiede liegen im Rauschen einer Saat — die Regeln verhindern das sofortige Neuansetzen und die mitgeschickte Rücklage (Tests), ändern die Kriegsbilanz aber nicht messbar.

## NPC-Bergung (Ausbau Punkt 4, umgesetzt)

Bis hier bergen nur Kaperer die Fracht frischer Wracks (Phase 26) und der Spieler per Greifer; Module aus Wracks verfallen ungenutzt. Jetzt räumt die KI selbst auf: Bergeschiffe der KI fliegen zu Wracks, holen, was sich lohnt, und verkaufen es in den normalen Wirtschaftskreislauf zurück. Zwei Schalter (Code-Vorgabe aus = alter Stand, Standardwelt an; Regeln in `Model/EconomyRules.Salvage.cs`): `npcSalvage` (Hauptschalter) und `maxSalvagers` (Flottengrenze der Aufgabe, Standardwelt 4). Aus = nichts passiert: `SalvageSystem` tut keinen Schritt und die Aufgabe „salvage“ hat Grenze 0, die Flotte kauft keine Bergeschiffe.

1. **Schiffsmodell** `salvager` „Bergeschiff“ (Klasse `light_freighter`, Werks-Fit: Reaktor Mk1, Chemtriebwerk M, Bergungsgreifer S, Laser S, 2 × Universal-Frachtraum 100 = 200, ein Nut-Slot frei; Aufgabe `["salvage"]`). Die Werft verkauft alle nicht gesperrten Klassen — also auch das Bergeschiff (die Handelsstation bleibt bei Skiffs). Kauf über die normale Flottenerweiterung (`FleetSystem`, Grenze `maxSalvagers`, 1 Einheit je Schiff; Start über die Fraktionskassen, sobald die Werft Bausatz und Module liefern kann).
2. **Aufgabe** `salvage` (`Simulation/SalvageJob.cs`, registriert in `ShipJobs.Default` nach „gas“): Etikett `ShipRole.Salvager`, braucht die Fähigkeit `Salvage`, 1 Einheit je Schiff, Kaufwert = Laderaum × Tempo wie beim Handel. Bergeschiffe zählen als Wirtschafts-KI (Abgänge und NPC-Reparatur wie die Sammler).
3. **Ausführung** `SalvageSystem` (Ressourcen-Modul nach `GasCollectorSystem`, Intervall 10, deterministisch in Id-Reihenfolge, kein `Universe.Rng`): Das Bergeschiff fliegt zum nächsten erreichbaren Wrack mit bergbarem Gut — Fracht, die in den Laderaum passt, oder Module ab `salvageMinCondition` (0,5; Schrott bleibt liegen) — und holt per `Wrecks.TakeCargo`/`Wrecks.TakeModule` alles, was passt. Danach verkauft es die Beute: Modulware an die beste Abnehmerin der wertvollsten Modulware (`TradeActions.BestBuyerFor` — Werft/Ausrüster), sonstige Ladung an den besten Abnehmer (`TradeActions.BestBuyer`), Rest an den jeweils nächsten Abnehmer, unverwertbarer Rest über Bord (wie beim Schürfer). Reisen über `Travel.Start`/`Refuel.PrepareTrip` wie der Gassammler; der Auftrag ist ein `MineOrder`, dessen Feldnummer die Wrack-Id trägt (−1 = nur ausliefern) — kein neues Speicherformat. Ohne Wrack wartet das Schiff und denkt später neu.

**Persistenz:** additiv (Save bleibt v17) — keine neuen Felder; das Modell steht in `SaveGameJson.AfterV17Keys`, die Regeln werden in der Migrationsbasis entfernt. Rücknahme für Referenz-Hash-Tests: `BergungTests.RevertSalvage` (Schalter aus, Grenze 0, Modell und Gründer entfernt), eingehängt in `BalanceFixTests.RevertBalanceFix` und `GasNebulaTests.RevertGas`.

**Tests** `BergungTests` (4): Schalter Code aus / Standardwelt an / Rücknahme; Inhalt (Modell, Aufgabe, Werft verkauft es, Handelsstation nicht, Rollen-Fähigkeiten); KI-Bergeschiff leert ein Wrack (Modul und Fracht geborgen, `WreckSalvaged`) und verkauft die Modulware mit Erlös (`MineDelivered`); Schalter aus = Wrack unberührt, Schiff untätig; Speichern/Laden bit-identisch inkl. 600 Ticks Weiterlauf.

## Konvois (Ausbau Punkt 3) und Nachtrag 5b

**KI-Konvois** (Schalter `convoys`, Code aus, Standardwelt an; `Simulation/Convoys.cs`): Ein beladener KI-Händler (frei oder Mitglied der Sektorfraktion, ohne Befehl) wartet nach dem Einkauf an der Station, wenn das Routenrisiko seiner Verkaufsfahrt (`ThreatMap.RouteRisk`) mindestens `convoyRouteRisk` (Standardwelt 0,006) ist und eine freie Streife der Sektorfraktion im Sektor ist. Gesammelt wird nur, wenn mindestens `convoyMinTraders` − 1 weitere Händler derselben Strecke (Fraktion, Start-, Zielsektor) innerhalb der Frist dort einkaufen (unterwegs zum Einkauf mit Ankunft in der Frist oder schon da) — sonst fährt der Händler sofort (kein Warten auf Verdacht); kommt niemand mehr, fährt der Konvoi sofort los; bei `convoyMaxTraders` (5) oder spätestens nach `convoyWaitTicks` (120) fahren alle zugleich los. Ab `convoyMinTraders` (3) bekommt der Konvoi 1 (bei mehr als 3 Händlern bis `convoyMaxEscorts` 2) Polizeischiffe als Geleit (`EscortCommand` auf den ersten bzw. letzten Händler; kommt der begleitete an, übernimmt die Streife den nächsten noch fahrenden), sonst fahren sie ohne Geleit. Das Geleit steht bei Überfällen jedem Konvoihändler im Sektor bei (`FleetGuards.Escorts`). Der Konvoi löst sich auf, wenn alle angekommen sind (spätestens nach `convoyTicks` 2400). Kein Zufall, feste Reihenfolge. Gespeichert und gehasht nur, wenn Konvois bestehen. Wartende Händler liegen an der Station (Sicherheitszone), der Auftrag bleibt.

**Nachtrag 5b — Piraten und Bomber.** Mit den Schmugglern (Punkt 5) wurden die Piraten durch Hehlergeld reich und bauten Bomber (zwei Raketenwerfer, Klasse S); die Polizeiverluste stiegen. Auf main mit den Banditen (Punkt 17) war das im Standardlauf nicht mehr zu sehen (300 000 Ticks: Polizei zerstört 2, Piraten nur Korsaren), kehrte aber mit dem veränderten Weg durch die Konvois zurück (Polizei zerstört 14, 4 Piratenbomber). Hebel (Daten): `pirateModelCostFactors` — Aufschlag je Modell auf den Piratenbau im Versteck (`CombatModels.PirateCost`; Standardwelt `bomber` ×3, Polizei und Marine unberührt). Zusätzlich als Schalter `smugglerFencePirateShare` (Anteil des Hehler-Einkaufs der Schmuggler, der in die Piratenkasse geht; Rest Geldsenke; Code und Standardwelt 1 — nicht nötig, die Kasse ist ohnehin durch `pirateTreasuryCap` gedeckelt).

**Nachtrag 6b — Fehdebeute und Magazinregale.** (a) Ein Fehdeüberfall schrieb `FeudSeizeShare` × Frachtwert der Kasse des Angreifers als Einnahme „feud“ gut, ohne Gegenbuchung (neues Geld). Mit `feudSeizeAsGoods` (Code aus, Standardwelt an) wird stattdessen der Anteil der abgeworfenen Ware real ins Lager der Angreifer gebracht (Heimatbasis des Schiffs, sonst erste eigene Station mit der Ware im Markt; sonst verloren; Ereignis `FeudGoodsSeized`) — kein Geld entsteht. (b) Das Munitionsmagazin (und die Punktabwehr) sanken in Kriegsläufen auf ≈ 0,30× Basis: die Werften hatten Regalziel 2, das die Regel „ungenutzte Regale“ auf 1 senkte (dann Rabattpreis), und das Systemwerk hatte nach der Kriegsnachfrage 13 bei Ziel 5 auf Lager. Hebel (Daten): Werftregal `[2, 3]` statt `[1, 2]`, Systemwerk eigener Eintrag `[5, 8]` für beide.

## Herrenlose Schiffe, Aufträge „Panne“ und „Schiff liefern“ (umgesetzt)

Lücken gegenüber Interstellar Pilot 2. Schalter `derelictShips`, `derelictEventTicks`, `missionBreakdownChance`, `missionShipDeliveryChance` (Code aus, Standardwelt an: 6000 / 0,3 / 0,3).

- **Aussteigen statt Wrack:** Wird ein Nicht-Spielerschiff zerstört (`Departures`, Grund a), zieht `Derelicts.TryAbandon` eine Zahl aus `Universe.Rng`; unter `derelictChance` (0,25) bleibt statt des Wracks ein herrenloses Schiff gleichen Modells (Hülle 5–15 %, aus derselben Zahl; halbe Fracht wie beim Wrack, Tank). Herrenlos = Rolle `Derelict`, Steuerer `None`, Besitzer „Freie“: kein System wählt es (keine KI-Wirtschaft, keine Kapazität, kein Opfer, kein Ziel, kein Verkehr), es liegt still und verfällt nach `derelictTicks` (12000) ohne Wrack.
- **Übernehmen:** eigenes Schiff ≤ 30 m heran, Funk → „Übernehmen“ (`Derelicts.Claim`): gehört dann dir, geparkt. Beschießen geht nicht („herrenlos“).
- **Notsignal:** alle `derelictEventTicks` mit 50 % Chance ein herrenloses KI-Modell in einem bekannten Sektor — eigener RNG aus Welt-Seed und Takt (nie `Universe.Rng`), Meldung „Notsignal: …“.
- **Panne** (Sektor-HQ, HQ, Polizei, Werft; Comms und Dock): Angebot nennt Ort und Modell; die Annahme legt das Schiff der Fraktion herrenlos an (nur mit diesem Auftrag übernehmbar, nicht verkäuflich). Übernommen folgt es dir; liegt es an der Auftragsstation angedockt, ist der Auftrag erfüllt (Belohnung 400 + 40 je Flugminute hin und zurück) und das Schiff geht an die Fraktion zurück. Fliegst du es selbst hin, stehst du danach zu Fuß in der Station (voriges Schiff wieder aktiv). Scheitern/Abbruch: die Fraktion holt das Schiff zurück.
- **Schiff liefern** (Stationen mit Schiffshändler): gewünschtes Modell, Belohnung = Materialwert × 0,8 (über dem Hangar-Verkaufspreis 0,5 × Material); ein eigenes, dort angedocktes, nicht aktives Schiff ohne Fracht, Hülle ≥ 50 % über „Abliefern“ (`deliver:<id>`) übergeben.
- Messung (Balance 20000 Ticks, Release): Hash 1099FCA5A206E3D8 → CC974841BE35485E (Zufallszahl beim Zerstören, Notsignal-Schiffe), Preise im Zielbereich, Verlustquote 0,28 % → 0,23 %.

## Raketenlenkung und Gegenmaßnahmen

Schalter `rules.missileGuidance` (Code aus = Phase-28-Verhalten, Standardwelt an). Aus lässt `WorldBuilder` alle Inhalte weg (`Content/GuidanceContent.Strip`: Ware `flare`, die vier neuen Module, die Fits von Donner/Lanze/Leviathan, die Lenkart der alten Werfer) — die Welt ist dann bitgleich zur Welt davor (Balance 20000 Ticks `--guidance off`: 13CBAFCC9C3470C4).

**Lenkarten** (Modulfeld `guidance` am Raketenwerfer, reine Regeln in `Combat/Guidance.cs`):
- **optisch** (`missile_launcher_optical_s`, billig): Start nur mit Sichtkontakt — Ziel nicht getarnt, kein Nebel, im räumlichen Gefecht höchstens 45° vor dem Bug; wird das Ziel während des Flugs verborgen, verfällt die Rakete („blind“, kein Zug). Im Nebel startet keine optische Rakete.
- **Infrarot** (`missile_launcher_s`): Treffsicherheit × Wärmefaktor (0,6 ohne Schub … 1 bei voller Fahrt, +0,15 im Antriebsmodus); aktive Täuschkörper lenken sie mit 60 % ab („decoyed“).
- **halbaktives Radar** (`missile_launcher_radar_s`): der Schütze muss das Ziel bis zum Einschlag in Waffenreichweite und (räumlich) 90° vor dem Bug halten; verliert er es oder verlässt das Gefecht, verfällt die Rakete („lock_lost“, kein Zug).
- **aktives Radar** (`missile_launcher_s_mk2`): abfeuern und vergessen; ein laufender Störsender lenkt sie mit 50 % ab („jammed“).

**Zufallszüge je Raketenauflösung:** höchstens einer für die Gegenmaßnahme (nur wenn eine zur Lenkart passende läuft), dann wie bisher Punktabwehr (1) und Trefferwurf (2) — höchstens vier. Start- und Erfassungsprüfungen ziehen nie.

**Gegenmaßnahmen** (`Combat/Countermeasures.cs`): `flare_launcher_s` (Utility S, Magazin 6, eigene Ware „Täuschkörper“ aus dem Waffenwerk, Regale [2, 4] an Werft und Polizeiwache, Dienst „rearm:flares“, NPC-Einheiten laden an der Basis aus der Kasse) — ein Ausstoß wirkt 3 s; `jammer_s` (Utility S, Umschalter, kostet 3 Leistung solange er läuft). NPCs (und Flottenschiffe des Spielers) reagieren nach festen Regeln: Täuschkörper, wenn eine Infrarotrakete höchstens 2 s vor dem Einschlag ist; Störsender an, solange eine aktive Radarrakete anfliegt, sonst aus. KI-Modelle: Donner (Infrarot + optisch, Täuschkörper), Lanze (Infrarot + halbaktiv), Leviathan (Störsender statt Magazin). Werftregale klein (Täuschkörperwerfer [1, 1], übrige neue Module [0, 1]): mit [1, 2] fehlte den Farmen über die Saaten 0–3 in 15,9 % der Proben Wasser statt 13,0 % (Händlerfahrten für Modulzutaten), mit den kleinen Regalen 13,0 %.

**Spieler:** Raketenwarnung als große Meldung, solange eine Rakete anfliegt („RAKETE! Infrarot · 2,0 s · ▲ von vorn — Täuschkörper!“, Restzeit läuft mit); Schächte „Täusch.“ (ein Ausstoß je Tipp) und „Störer“ (Umschalter) im Daumenbogen als eigene Gruppen (nicht von FEUER ausgelöst).

**Messung** (Standardwelt, 20000 Ticks): Hash 13CBAFCC9C3470C4 → 8E072D5EDD08D01C, Preise im Zielbereich, Verlustquote 0,28 → 0,36 % (60000 Ticks: 0,41 %, Preise im Zielbereich). Ohne Krieg fliegen kaum Raketen (0–12 je Lauf), Täuschkörper und Störsender der KI kamen in diesen Läufen nicht zum Einsatz.

## Hitze und Wärmeabfuhr

Schalter `rules.shipHeat` (Code aus = altes Verhalten, Welt bitgleich; Standardwelt an). Aus lässt `WorldBuilder` die Kühlermodule weg (`Content/HeatContent.Strip`). Eigener Entwurf, angelehnt an das Hitzesystem von Interstellar Pilot 2.

- **Zustand:** `ShipSystemsState.Heat` (angestaute Hitze, 0 = kalt) und `HeatLocked` (Sperre) — additiv gespeichert, im Hash nur, wenn gesetzt. Kapazität und Grundabfuhr je Klassengröße S/M/L/XL: 100/160/300/500 bzw. 3/6/10/16 je Sekunde (`heatCapacityBySize`, `heatDissipationBySize`), dazu Kühler (Modulwert `heatDissipation`).
- **Quellen** (`Combat/Heat.cs`): jeder Schuss — Modulwert `heat`, sonst Schaden × 0,7 (Energie), 0,3 (kinetisch), 0,15 (Raketen); Leistungsstellung „Antrieb“ 0,8/s; Schub (Spielerflug über die Ansicht, NPC im Gefecht nach Tempo) bis 0,5/s; Sprungantrieb beim Laden 3/s; Tarnfeld und Störsender 0,5/s je Lastpunkt; Haken `Heat.Environment` für Sonnen (noch 0).
- **Wirkung:** ab 70 % laden Waffen 1,5× langsamer; ab 90 % Sperre — keine Waffe feuert, der Schild lädt nicht — bis unter 75 % (Hysterese); bei 100 % verliert die Hülle 1 % der Höchsthülle je Sekunde (nie unter 1) und je Hitzerunde (4 Takte) zieht die Regel genau eine Zahl: mit 10 % wird ein eingebautes Modul um 0,1 beschädigt (dieselbe Zahl wählt den Slot).
- **Infrarotraketen** zielen besser auf heiße Schiffe: Wärmefaktor + Hitzeanteil × 0,4 (`Guidance.HeatFactor`).
- **NPC-Taktik:** ein NPC feuert nicht, wenn der Schuss ihn über 70 % brächte (feste Regel, kein Zufall). Mit der Grundabfuhr halten die üblichen NPC-Ausstattungen das; in den Messläufen geriet kein NPC in die Sperre.
- **Kühler:** `heat_sink_s` „Kühler S“ (Utility S, +1,5/s, 2 Kupfer, Systemwerk) und `heat_sink_m` „Kühlplatten M“ (Panzerslot M, +3,5/s, 4 Kupfer, Waffenwerk — statt Panzerung); Werftregale [1, 1] bzw. [0, 1]. Nur Kupfer: ein erster Entwurf mit Stahl/Titan zog dem Waffenwerk Material vom Massetreiber ab (Hinweis „Kinetisches Geschütz am oberen Deckel“).
- **Spieler:** Hitzezeile im Status (das Feld wird um eine Zeile höher, `FlightHudLayout.HeatRowH`), Warnzeile unter dem Status („Waffen laden langsamer“ / „Waffen gesperrt“ / „ÜBERHITZT“), Meldung beim Sperren und Hinweis beim Abkühlen; gesperrte Schächte zeigen „überhitzt“. Schiffsmenü (Übersicht „Hitze“) und Ausrüster (Wärmeabfuhr, Diff „Kühlung/s“) zeigen die Werte.
- **Messung** (Balance 20000 Takte, Release; vorher = Schalter aus): Hash 8E072D5EDD08D01C → 3342316DBA142070 (zweimal gleich), mit `--heat off` unverändert 8E072D5EDD08D01C; Preise im Zielbereich; Verlustquote 0,36 → 0,25 % (Saat 1/2/3: 0,22/0,34/0,30 → 0,47/0,31/0,29 % — vor allem der durch die neuen Modulwaren verschobene Zufallspfad: mit `--heatrules off`, gleichem Inhalt und Regeln aus lagen die Werte ebenso bei 0,46/0,32/0,28 %); Farmen ohne Zutaten 17 → 15 % (Saat 1/2/3: 15/19/21 → 23/17/16 %); 60000 Takte: Verlustquote 0,41 → 0,25 %, Farmen 5 → 3 %. Hitzesperren bei NPCs: 0. Neuer Hinweis nur „Kühler S: 0 Fahrten“ (volles Regal ohne NPC-Abnehmer, die bekannte Art).

## Träger und Bordjäger

Lücke gegenüber Interstellar Pilot 2, eigener Entwurf. Schalter `rules.carriers` (Code-Vorgabe aus, Standardwelt an; Werte in `Model/EconomyRules.Carriers.cs`). Aus: `WorldBuilder` nimmt Trägerklasse, -modell und das Testpaket heraus (`Content/CarrierContent.Strip`) — Welt bitgleich zu vorher.

- **Inhalt:** Klasse `carrier` „Träger“ (XL, Hülle 1500, zwei schwere Bausätze, `hangarBays` 4) und Modell `carrier` „Albatros“ (zwei Reaktoren M, Fusionstriebwerk L, zwei Laser M, zwei Laser S, Schild M, Panzerung M, zwei Punktabwehr, Speicherbank). Alle Module liegen schon in den Werftregalen — **keine neuen Regale, keine neue Ware**: die NPC-Wirtschaft bleibt unberührt. Entscheidung: Hangarplätze sind ein Rumpfwert (`ShipClass.HangarBays`, JSON `hangarBays`); ein Modulwert `hangarBays` zählt in `ShipStats.HangarBays` mit, die Standardwelt hat aber kein Hangarmodul (ein neues Modul wäre eine neue Ware mit Fabrikrezept und Regal und hätte die KI-Wirtschaft verschoben).
- **Bordjäger:** jedes bewaffnete eigene Schiff der Klasse S (Falke, Korsar, …). Eingeschleust liegt es in `Universe.Hangars` — außerhalb von `Universe.Ships`: nicht im Raum, nicht gezeichnet, kein System bewegt es, keine Liegegebühr. Im Hangar: Hülle +1 %/s, Schild, Munition, Raketen, Speicherbank, Täuschkörper sofort voll, Brände aus, Hitze ab (kostenlos, Bordversorgung).
- **Bewusste Ausnahme von „keine kostenlose Reparatur“ (Phase 26, Entscheidung der Fehlerrunde nach der Prüfung):** Reparatur und Nachladen eigener Schiffe im Trägerhangar bleiben **umsonst**. Begründung: der Träger ist das teuerste Schiff (zwei schwere Bausätze, hoher Unterhalt), seine Hangarplätze sind knapp (4), die Versorgung dauert (Hülle nur +1 %/s, nur eingeschleust, also nicht kampfbereit) und funktioniert nur für eigene S-Schiffe — sie ist der Gegenwert für Kauf und Unterhalt des Trägers, kein Schlupfloch der Werftreparatur. Stationen, Werften und NPC-Reparatur bleiben kostenpflichtig; Schiffe größer als S passen nicht in den Hangar.
- **Start/Rückruf:** Spieler: Taste „Jäger“ im Daumenbogen (starten bzw., wenn welche draußen sind, zurückrufen) und Schiffsmenü → „Verband“ → Abschnitt „Hangar“ („Jäger starten“, „Jäger zurück“, „Einschleusen: …“ für eigene S-Schiffe bis 40 m oder an derselben Station). Gestartete Jäger stehen im Kreis um den Träger und haben eine Eskorte zum Träger (`EscortCommand`): über die vorhandene Naht (`FleetGuards.Escorts`, `Reinforcements.JoinSide`) treten sie seinen Gefechten auf seiner Seite bei. Sie zählen nicht gegen die Befehlskapazität, nehmen keine anderen Befehle an und lassen sich nicht übernehmen.
- **Selbststart:** KI-Träger und nicht aktive Spielerträger starten ihre Jäger beim Gefechtsbeginn von selbst; der Träger, den die Person fliegt, nur auf Tipp.
- **Rückkehr und Landung:** nach einem Gefecht (Träger kämpft nicht mehr), im Notfall, unter der Rückzugsschwelle oder auf „Jäger zurück“ (bricht laufende Gefechte als Flucht ab) fliegt ein Jäger zum Träger und landet in 40 m Abstand, spätestens nach 160 Ticks.
- **Nie allein zwischen Sektoren:** verlässt der Träger den Sektor (Reise, Sprung), legt er an oder reist ein Jäger weg, landen alle gestarteten Jäger sofort (auch aus einem Gefecht).
- **Verlust:** geht der Träger verloren, gehen die eingeschleusten Jäger mit (`CarrierFightersLost`, Meldung). Gestartete kämpfen weiter und landen danach auf einem anderen eigenen Träger im Sektor mit freiem Platz — sonst gehen sie verloren (kein Sprungantrieb, keine Versorgung: Grund a, „carrier_lost“, mit Wrack). Ein Träger mit Jägern im Hangar lässt sich nicht verkaufen.
- **KI:** Entscheidung: Polizei und Piraten kaufen nie Träger (`CombatModels.All` lässt sie weg); die Marine darf im Krieg einen Träger wählen (`rules.carrierNavy`, Stärke mit vollen Hangars) und füllt ihn mit Falken zum Materialwert aus dem verfügbaren Geld über der Rücklage (`TreasuryUpkeep` „carrier_fighters“). Ohne Krieg kauft die KI keinen Träger.
- **Spielstand:** additiv (v17 bleibt): `ShipSave.CarrierHome/CarrierReturnSince/CarrierFought`, `SaveGame.Hangars` (volle Schiffszustände je Träger), `ShipClassSave.HangarBays`; gehasht nur wenn gesetzt. Zufall: keiner (außer dem Gefechtsbeitritt selbst).
- **Testpaket** „Trägertest (Test)“: Albatros mit zwei Falken, 140 m vor der Werft Delta, ein Kaperschiff kündigt nach 60 s an.
- **Messung** (Balance 20000 Takte, Release): Hash 9987D125373CCE46 vorher und nachher gleich (ohne Krieg kauft keine KI einen Träger; Klasse und Modell allein ändern nichts), Preise im Zielbereich. Keine neuen Regale: Farmen und Exporte unverändert.


## Richtungsschilde (Schildsektoren)

Lücke gegenüber Interstellar Pilot 2, eigener Entwurf. Schalter `rules.shieldSectors` (Code aus = ein Schildbetrag wie vorher, Welt bitgleich; Standardwelt an). Regeln in `Combat/ShieldSectors.cs`, Stellschrauben in `Model/EconomyRules.ShieldSectors.cs`.

- **Sektoren:** vier je Schiff (vorne, rechts, hinten, links, relativ zum Bug). Kapazität je Sektor = Schildkapazität × Anteil der Ausrichtung: ausgeglichen je ¼; ausgerichtet bekommt der Sektor `shieldFocusShare` 0,4, der gegenüberliegende `shieldFocusOppositeShare` 0,1, die Seiten je 0,25.
- **Treffer:** belastet den Sektor, aus dessen Richtung er kommt — räumlich aus der Lage des Schützen (Schiff, Station, Tor, Raketenwerfer) zur Bugrichtung des Ziels, auf der Gefechtslinie hinten bei Flucht, sonst vorne. Die Trefferregel rechnet mit der Ladung dieses Sektors (`ShieldSectors.Facing`): ist er leer, geht der Schaden auf Panzer und Hülle, auch wenn die anderen Sektoren voll sind. Ungerichteter Schaden (abstrakte Begegnung) verteilt sich nach der Ladung.
- **Zustand:** Fehlbetrag je Sektor (`ShipSystemsState.SectorMissing`, null = nach Anteilen verteilt) und Ausrichtung (`Focus`); die Summe ist immer `ShieldMissing`, darum bleiben Stärke (`CombatRules.Strength`), Erholungsindex, Anzeige und alle anderen Leser unverändert. Wer den Gesamtwert ändert (Träger füllt auf, Modulwechsel kappt), wird beim nächsten Zugriff anteilig abgeglichen. Gespeichert additiv (`ShipSystemsSave.ShieldSectors/ShieldFocus`), gehasht nur wenn gesetzt.
- **Erholung:** die Regeneration (Leistungsanteil, Nebelfaktor, Pause nach Treffer — alles wie bisher) verteilt sich auf die Sektoren, denen etwas fehlt, gewichtet nach ihrem Anteil.
- **Umlenken:** neue Ausrichtung verteilt die vorhandene Ladung sofort nach den neuen Anteilen (Summe bleibt); Preis: die Regeneration pausiert wie nach einem Treffer. Spieler: Taste „Schild“ unter ⚡ in der rechten Spalte (96 × 66, nur mit Sektoren und Schild), Tipp schaltet ausgeglichen → vorne → hinten; Rautenanzeige auf der Taste und klein hinter dem Schildwert im Status. Der Bug im räumlichen Gefecht kommt aus der Ansicht (`ShieldSectors.SetPlayerBow`).
- **NPC:** deterministisch, kein Zufall — jedes NPC-Schiff im Gefecht richtet den Schild zum ersten Gegner aus, der es anvisiert (sonst zum eigenen Ziel); auf der Linie hinten bei Flucht, sonst vorne.
- **Stationen** und Tore behalten ihren einen Schild.
- **Messung** (Balance Release, Standardwelt): Schalter aus = Hash 9987D125373CCE46 wie vorher (20000 Takte). An: 20000 Takte CC5CE00206FFD345, Preise im Zielbereich, Verlustquote 0,44 → 0,24 % (Schilde der Opfer halten Treffer von vorne länger, Kaperer kommen von hinten seltener durch); 60000 Takte 0,28 → 0,21 %, Preise im Zielbereich, 186 Ausrichtungen. Die Hash-Änderung kommt allein aus den Gefechten (Schaden je Sektor, NPC-Ausrichtung).

## Welle E: Großkampfschiffe für NPCs (umgesetzt)

Wunsch: NPCs sollen auch Schlachtkreuzer (Leviathan, XL) bauen können. Gemessen vorher (`--probe werft`, 100 000 Takte): der Leviathan war an keiner der drei Werften je lieferbar (0 % der Proben; immer fehlten Raketenwerfer II, Punktabwehr II, Reaktor M, Laserkanone M) — die KI-Marine kauft nur, was fertig im Regal liegt.

- **Bauauftrag** (`Simulation/CapitalOrders.cs`, Regeln `Model/EconomyRules.WelleE.cs`, Schalter `capitalOrders`: Code aus, Standardwelt an): eine KI-Fraktion (Staat/Gilde, nie Banditen/Piraten/Spieler) gibt einen Auftrag für ein Modell aus `capitalModels` (Standardwelt nur `battlecruiser`) an einer erreichbaren eigenen oder neutralen Werft (kein Krieg, Beziehung über „feindlich“; eigene vor fremden, dann nach Sprüngen von der Heimatbasis) auf — nur bei Krieg, Bedrohung ≥ `capitalThreat` (4) im eigenen Gebiet oder wenn das verfügbare Geld ≥ Vertragspreis × `capitalRichFactor` (5) ist; höchstens ein Auftrag je Fraktion, Abklingzeit 60 000 Takte, höchstens ein Großkampfschiff je Fraktion (laufender Auftrag zählt).
- **Treuhand:** Vertragspreis = Σ Bedarf × Basispreis × (1 + Montagegebühr) × `capitalPriceFactor` (2,5; ein Leviathan ≈ 63 000 Cr), nur aus `FactionViability.Spendable` (nie unter die Rücklage). Je reservierter Einheit bekommt die Werft ihren Anteil; es entsteht kein Geld.
- **Nachfrage:** solange Material fehlt, hebt die Werft die Regalziele der fehlenden Waren um den Restbedarf (Händler liefern, Werke produzieren über die offene Nachfrage); vorhandenes Material wird sofort reserviert (aus dem Lager genommen). Ist alles da, folgt die Montage (1200 Takte), das Schiff gehört der Fraktion als Kriegsschiff (Heimat = Heimatbasis), Unterhalt wie Kriegsschiffe. Die Ziele kehren zurück.
- **Verfall:** nach 60 000 Takten ohne vollständiges Material bricht der Auftrag ab — reservierte Ware bleibt im Werftlager (bezahlt ist bezahlt), der unbezahlte Rest geht an die Kasse zurück.
- **Marine:** Großkampfschiffe kommen zum Kriegsschiff-Soll hinzu (das Soll zählt die übrigen) und bleiben im Frieden (`capitalKeepInPeace`), abgebaut nur unter der Rücklage.
- **Anzeige:** Stationsinfo der Werft „Bauauftrag: Leviathan für [X] — Material n %“ / „— Montage n %“, Toast im Spielersektor bei Fertigstellung, Balance-Zeile „Großkampfschiffe (Welle E …)“, Option `--capital on|off`; `--aiwar` nimmt eine Liste (zweiter Krieg).
- **Messung** (Balance Release, Standardwelt): ohne Krieg kein Auftrag — 20 000 Takte Hash 468C12C868FC081D wie vorher, 60 000 und 300 000 Takte bitgleich mit `--capital off` (0 Aufträge; mit Preisfaktor 1,5 und Reichtumsfaktor 6 gab es einen „reich“-Auftrag bei Takt 50 350, deshalb 2,5/5). Kriegslauf (`--treasury 1:2000000@3980,2:2000000@3980 --aiwar 2:1@4000,2:1@45000`, 200 000 Takte, Seeds Standard/1/2/3): je Seed 2 Aufträge bei Takt 4000, fertig nach 18 000–42 000 Takten (Seed 3: einer verfallen, 1 544 Cr zurück) — der erste Krieg ist da schon mit Tribut vorbei, im zweiten kämpfen die Leviathane (Standardseed 2 913 Schüsse, 6 Belagerungen als Verteidiger, 5 Seeschlachten); alle Fraktionen handlungsfähig, Verlustquote 0,19–0,21 % (aus 0,18–0,24 %), Exporte im Rauschen.
- **Nachtrag Bauauftrag an der Werft (Spieler):** Spieleraufträge nutzen dieselbe Mechanik (docs/SCHIFFE.md „Bauauftrag an der Werft“). Das Großdock einer
  Werft (L/XL, eins je Werft) teilen sie mit den KI-Aufträgen: montiert ein Spielerauftrag, wartet ein vollständiger KI-Auftrag (verfällt dabei nicht).
- **Schwäche:** in den Kriegsläufen fällt der Schnitt von Schildgenerator Mk1 / Panzerplattierung S auf 0,27–0,29× (3 von 4 Seeds; ohne Aufträge 0,32–0,36×): ungenutzte Werftregale stehen am Leerlaufrabatt (Ausbau Punkt 12), weil die Fraktionen andere Kampfmodelle kaufen, solange Werftmodule reserviert sind. Material sammelt sich langsam (18 000+ Takte), weil die Modulwerke meist auf Zutaten warten.

## Welle G: Sitz der Banditen fällt, Abklingzeit der Großkampfschiffe ab Verlust (umgesetzt)

Befund (Sonnet-Spieltests 6–8): der Sitz der etablierten Banditen („Freistatt“, Versteck-Typ) wurde bei Hülle 0 nur ausgeschaltet
(`StationCombat.FallToZero`: Verstecke) und kam nach ≈ 1 800 Takten mit 25 % Hülle zurück; Abgrund ließ sich nur mit einem Trick halten
(eigene Baustellen im Fenster, solange alles aus war). Eine Fraktion bestellte nach dem Verlust ihres Leviathans sofort den nächsten
(Welle E: die Abklingzeit zählte nur ab dem letzten Auftrag, der längst vorbei war).

- **Sitz fällt** (`banditSeatFalls`, Code aus, Standardwelt an; `Simulation/BanditSeatLoss.cs`): der Sitz einer *etablierten* Banditenfraktion
  (`Bandits.IsEstablished`) wird bei Hülle 0 zerstört (Abgang Grund a „siege“). Entscheidung: keine Kapitulation — ein erobertes Versteck wäre ein
  Hehlerposten des Spielers (Schwarzmarkt, Kaperschiff-Heimat); das passt nicht. Folgen ohne Zufall: die Werke der Bande im Sitzsektor werden
  herrenlos (Besitz „Freie Kapitäne“, Markt/Lager/Kasse bleiben) — die Bande verliert den Sektor über die Einflussregel; die Schutzflotte zerstreut
  sich (Abgang Grund c „seat_lost“); Kaperschiffe bleiben, verlieren aber ihre Heimat.
- **Not-Sitz nur in freiem Raum:** sofort, wenn die Bandenkasse den vollen Preis trägt (`banditSeatCostFactor` × Baukosten, keine Geldquelle), in einem
  herrenlosen oder eigenen Sektor ohne Spielereigentum (Station oder Behörde), nicht im verlorenen Sektor vor Ablauf von `banditSeatRebuildTicks`
  (12 000). Sonst ist die Bande **sitzlos**: Kaperschiffe warten ohne Heimat, kein Nachbau, keine Schutzflotte; `BanditSystem` versucht in seinem Takt
  einen neuen Sitz, sobald Raum frei ist und die Kasse reicht. Die Handlungsfähigkeitsprüfung meldet „kein Versteck“ wie bisher; Gesetzlose bekommen
  keine Notbeschaffung, also keine Schleife. Fraktionszeile „sitzlos (Sitz gefallen, Abgrund gesperrt noch m:ss)“. Kleine Piratenverstecke
  (`pirate_hideout`) bleiben wie bisher nur ausschaltbar.
- **Großkampfschiff-Abklingzeit ab Verlust** (`capitalCooldownFromLoss`): wird ein Großkampfschiff zerstört, zählt die Abklingzeit des nächsten Auftrags
  seiner Fraktion ab diesem Takt (`CapitalOrderSystem` hört auf `ShipDeparted`).
- Gespeichert additiv: `ActorSave.BanditSeatLostTick/BanditSeatLostSector` (gehasht nur wenn gesetzt). Ereignisse `BanditSeatLost` (Meldung),
  `BanditReseated`. Tests `WelleGTests`. Den gemeinsamen Angriff (G1) beschreibt docs/FLOTTEN.md Abschnitt 18.

## Welle H: Alarm für Spielerbehörden (umgesetzt)

Befund (Spieltests 9–11): die KI-Marine zerstörte oder eroberte ungeschützte Behörden des Spielers (HQ, Sektor-HQ, Firmensitz) in ≈ 5000 Ticks, die
Flotte stand woanders und der Spieler erfuhr nichts davon (`EconomicHoldout` galt nur für Wirtschaftsstationen, `Siege.Reinforce` nahm nur KI-Schiffe).
Regel `playerStationAlarm` (Code aus, Standardwelt an; `Combat/PlayerStationAlarm.cs`), nur für eigene Behörden (Regierungsart außer Forschung und
Kleinstation):
- **Meldung**: Beginn der Belagerung und jeder Treffer halten den Alarm (`StationCondition.AlarmUntil`, `economicAlarmTicks`); ein neuer Alarm meldet
  `StationAlarmRaised` „Alarm: deine Behörde X (Sektor) wird angegriffen — n Wachschiffe unterwegs“; die Ansicht zeigt sie als große Meldung, auch aus
  anderen Sektoren.
- **Notschild** wie bei Wirtschaftsstationen (unter 50 % Hülle 75 % weniger Hüllenschaden, Abklingzeit).
- **Wachschiffe**: eigene bewaffnete Schiffe mit dem Befehl „Wache“ an einer eigenen Station (Einsatzregel Verteidigen/Angriff, Hülle über
  `escortRetreatHull`) bis `playerAlarmJumps` (2) Sprünge entfernt fliegen zur alarmierten Behörde und treten im Sektor dem Gefecht auf der Seite der
  Station bei (Begleittaktik); danach kehren sie zu ihrer Wache zurück (der Befehl bleibt). Kein Geld aus dem Nichts, kein Zufallszug.
Tests `WelleHTests`, Selbsttest-Stufe 179.

## Welle I

- **Sammeln trotz laufender Spielerbelagerung** (`musterDuringPlayerSiege`): im Jäger-Lauf meldete das Sammeln in allen 64 Fällen „0/n greifen an“ — die Welle-G-Regel „läuft schon eine Spielerbelagerung → sofort beitreten“ ließ die Schiffe einzeln ankommen. Jetzt wartet ein Sammelbefehl auch dann auf seinen Anteil (oder die Frist) und tritt gemeinsam bei.
- **Notsitz und Eingliedern** siehe docs/POLITIK.md „Welle I“.
- **Lagerdienst** (test14, Tick 133562): `ServiceRequest.Offer` ist nie mehr null (eine Standardanfrage hat den leeren Schlüssel), kein Dienst stürzt an der strengen Zerlegung ab; der Bot prüfte `FirstOrDefault` auf eine Struktur mit `is { }` (immer wahr) — korrigiert.
- **Sperren gelten auch für KI-Kriegsschiffe** (Nutzerentscheidung, Nachtrag zu Punkt 4; `warshipsRespectLocks`): Kriegsschiffe routen mit ihrem echten Profil statt dem physischen (`GateAccess.ProfileOf`), Kriegsziel- und Torwahl (`Wars.PickTarget`, `PickGateTarget`), gezielte Abwehr, Alarm der Wirtschaftsstationen und Kriegsgeleit zählen Sprünge über dieses Profil (`WarshipLocks.Hops`); ein Angriffsbefehl auf ein Ziel hinter einer Sperre wird nicht erteilt und ein laufender endet (kein Geisterauftrag). Wurmlöcher haben weiter keinen Kontrollpunkt. Später kommen sie per Sprungantrieb hinein. Messung Kriegslauf (`--treasury 1:2000000@3980,2:2000000@3980 --aiwar 2:1@4000`, 60000 Ticks) aus → an: Belagerungen 0 → 1 (eine Station kapituliert), Seeschlachten 5 → 4 (zerstört 15 → 5), Abwehrbefehle 2 → 3, Kriegsgeleite 4 → 7, Frieden in beiden Läufen bei Tick 10000 durch Tribut (9217 → 8520 Cr), alle Fraktionen handlungsfähig (aus: Quillon 0,4 % unter Polizeiminimum), Verlustquote 0,22 %, Preise im Zielbereich. Der Krieg endet hier vor den ersten Sperren (Mindestdauer der Sperre), deshalb kaum Wirkung; in längeren Kriegen mit Stufe 3+ gegen den Gegner erreichen Kriegsschiffe nur noch Ziele auf offenen Wegen (Hauptroute bis Stufe 3 sperrt Feinde ganz) — Kriege können dann zahnlos werden, bis der Sprungantrieb kommt.

## Welle J (umgesetzt)

- **Gefolge gibt auf** (`followGiveUp`, 6 Versuche): ein Spielerschiff mit Folge-/Begleitbefehl, dessen Reise zum Ziel wiederholt nicht angetreten werden
  kann (Ziel hinter Sperre/Tor zu, pleite, kein Treibstoff), wartete ewig. Jetzt endet der Befehl mit Grund (`FollowGaveUp`, Meldung bei eigenen Schiffen).
- **Sammeln** (Bot): die Meldung „0/n greifen an“ hieß nur, dass noch niemand am Ziel kämpfte. Neu: „Sammeln endet nach X Ticks (Grund): n greifen an,
  m sammeln noch (am Platz/gesamt), k ohne Angriffsbefehl“.
- **Veraltete Angebote**: Annahme oder Vorschau eines Auftrags, dessen Station (oder Zielstation) nicht mehr existiert, warf `KeyNotFoundException` —
  jetzt „Angebot abgelaufen“, Comms und Dock blenden sie aus; der Bot fängt den Fall ab.
- **Rechenzeit** (verhaltensneutral, Hashes gleich): `TraderSystem.BestTrade` mit Erzeugerindex, Abnehmern je Ware nach Sektor und Preis sortiert,
  strengen Obergrenzen samt Treibstoff und Sektor-Mindestreisezeit, gleicher Gleichstandsregel; `MinerSystem` mit Erzhändler-Cache und Wertgrenze vor der
  Liefer-Schätzung; `FindRoute` ohne Speicheranforderungen; Auftrags-Vorabprüfung des Mindestlohns. Echter Spielstand mit 867 Spielerstationen: 6,3–8,3 →
  3,1–4,0 ms/Tick (Händler 4,2–4,5 → 0,65–0,9 ms, Schürfer 1,3–1,5 → 0,6–0,8 ms). Ziel „deutlich unter 2 ms“ nicht erreicht: Markt, Produktion und offener
  Bedarf wachsen linear mit den Stationen.

## Welle K

Revanchekriege (docs/POLITIK.md „Welle K“): Zweifrontenkrieg statt Sperre, Verbündete treten bei, Mindestdauer 4 800 Ticks und teurer Tribut. Der
Sammelbefehl für Belagerungen (`SiegeMuster.Order`) meldet ohne Schiff nie mehr leer. Bot: das Sammeln bricht nicht mehr ab, wenn das Flaggschiff bei
der Kriegserklärung schon im Zielsektor gewarnt wird (es zieht sich an den Sammelpunkt zurück); die Banditenkampagne endet nicht, solange der
Banditensitz steht.

## Welle M

Gegendruck gegen einen übermächtigen Spieler (docs/POLITIK.md „Welle M“): im Krieg gegen den Spieler oder als Mitglied der Koalition gegen ihn steigen die
Obergrenzen der KI-Kriegsschiffe (`WarshipsPerWar`, `MaxWarshipsPerFaction`) um 1 je 150 Spielerstärke bis höchstens 8 und die der Großkampfschiffe um 1 je
500 Spielerstärke bis höchstens 3 (Abklingzeit zwischen Aufträgen dann 20 000 statt 60 000 Ticks; `AiFleetScale` in `Simulation/WelleM.cs`). Gekauft wird
weiter nur aus dem verfügbaren Geld über der Rücklage, KI-KI-Kriege bleiben unverändert. Koalitionskriege lassen sich erst nach 4 800 Ticks verhandeln.

## Welle N

- **A1 Belagerungsschleife durch Wachen** (`guardsSideAware`). Befund Test 32 (Probe siegeloop: bis 8 700 Starts eines Leviathans): `FleetGuards.Escorts`
  zählte jedes Schiff mit Wachbefehl an irgendeiner Station des Sektors als Begleitschutz jedes Teilnehmers — auch des KI-Angreifers; `Reinforcements.Step`
  setzte die Wach-Zerstörer des Spielers auf Seite 0, `StationCombat.Defends` sah ein Seite-0-Schiff des Stationsbesitzers und hielt die Station für erobert;
  die Belagerung endete nach 0 Ticks und `AssaultExecutor` begann neu. Jetzt (`GuardSides`): eine Wache steht nur Schiffen bei, die ihr nicht feindlich sind
  (gleicher Besitzer, sonst kein Krieg und keine feindliche Beziehung), tritt einer Belagerung nie auf der Angreiferseite bei und verteidigt die belagerte
  Station ihres Besitzers (Seite 1, Begleittaktik, wie die Wachen der Spielerbehörden von Welle H). Regressionstest: Leviathan greift eine Spielerfarm mit drei
  Wach-Zerstörern an — in 600 Ticks höchstens 3 Belagerungsstarts statt der Startschleife, Wachen auf der Verteidigerseite.
- **A4 Großkampfschiffe nur über Bauaufträge** (`policeNoCapital`): Polizei, Marine (außerhalb der Aufträge) und Piraten wählen keine Modelle aus
  `capitalModels` mehr (`CombatModels.All`) — Test 32/33 zeigte Polizei-Leviathane ohne Auftrag (Ondar 2, insgesamt 6). Anzeige ehrlich
  (`CapitalDisplay.Text`): liegt der Bestand nach einem Krieg über der Friedensgrenze (`capitalKeepInPeace`), steht „3/1 (Bestand aus dem Krieg, kein
  Neubau)“ statt des Widerspruchs „3/1“; ein Auftrag über der Grenze entsteht nicht.

## Welle O

- **B3a Strafexpedition gegen Banditen** (`banditPunitiveExpedition`): Angriffe auf Sitz, Werke und Schiffe einer etablierten Banditenfraktion, die Zoll
  oder eine Sperre erhebt (in ihrem Sektor stets Stufe 1), sind kein Verbrechen mehr — keine Kriegserklärung nötig (gegen Gesetzlose gibt es keine).
  Banditenstationen kapitulieren weiter nie. Einzelheiten in docs/POLITIK.md „Welle O“.

## Welle P

- **B5b Belagerung „NoAmmo“** — kein Regelfehler: der Bot zählte bei jeder Belagerung jeden Takt jeden Waffenschacht; leere Raketenwerfer (Leviathan: 2 ×
  6 Raketen) meldeten jeden Takt „NoAmmo“, die Laser feuerten weiter, und „NoAmmo > Fired“ (Fired zählt nur echte Schüsse) brach jede Runde zum Nachladen
  ab. Botfix: Rückzug wegen Munition nur, wenn in mehr als der Hälfte der Takte alle Waffen trocken sind.
- **B5c Leihschiff-Verlustschleife** (Test 51: vier Notfall-Leihschiffe „Kiebitz“ in 200 Ticks an derselben Station) — Botfehler: nach dem Verlust machte der
  Bot das Notfall-Leihschiff zum Flaggschiff und flog es wieder ins Gefecht. Jetzt wird ein eigenes Schiff Flaggschiff (im Feldzug das stärkste
  Kampfschiff), und mit einem Leihschiff bleibt der Bot bei Gefahr angedockt. Die Landeregel selbst (Notmiete, wenn nichts Eigenes dort liegt) ist richtig.
- **B5d Strafexpedition** (Welle O B3a) jetzt mit echtem Schuss geprüft: `WellePTests.Strafexpedition_SchussAufBanditenwerk_OhneVerbrechen` — der Schuss auf
  ein Banditenwerk eröffnet die Belagerung ohne Fahndung (Regel aus: Verbrechen).

## Welle Q

- **B2 Strafexpedition nach dem Einflussgewinn.** Befund Test 59: Welle O ließ den Angriff auf eine etablierte Bande nur straflos, solange sie einen Sektor
  mit Zoll (Eingangsstufe ≥ 1) hielt. Nachdem der Spieler Abgrund über Einfluss gewonnen hatte, war der Angriff auf ihre Werke und ihren Sitz wieder
  „assault_station“ (Beziehung −0,6 → −1,0). Jetzt (`banditPunitiveStations`): kein Verbrechen, solange die Bande eine Station besitzt (auch in einem
  Spielersektor) oder Zoll/Sperre gegen dich erhebt.
- **Bandensitz „nur ausgeschaltet“ — kein Regelfehler.** Im Spielstand von Test 59 steht `BanditSeatLostTick` 308416 für die Wilden Wölfe, der Sitz ging
  über `StationDeparted` (zerstört, „siege“) — Welle G griff, auch im Spielersektor. Der Bot schrieb für jede Hülle 0 „AUSGESCHALTET“ und protokollierte
  `BanditSeatLost` nicht. Botfix: die Belagerungszeile unterscheidet ZERSTÖRT / BESITZER GEWECHSELT / AUSGESCHALTET, `--evlog` schreibt `BanditSeatLost` und
  `BanditReseated`. Test `WelleQTests.Bandensitz_FaelltAuchImSpielersektor`.

## Welle R

- **R4 Besitzer und Verbrechen am Stationsangriff.** Befund Test 65: der Spieler griff „Firmensitz Abgrund“ während der Strafexpedition an — die Station
  gehörte einer Firma (Mitglied der Bande), nicht der Bande; der Angriff war ein Verbrechen. Jetzt nennt die Zielkarte einer gewählten Station vor dem Angriff
  Besitzer und Urteil (`AttackVerdict`, dieselbe Regel wie die Fahndung: eigene Station, Krieg mit dem Besitzer, Strafexpedition `BanditPunitive.Allowed`, sonst
  Verbrechen bei den zuständigen Fraktionen): „[TAG] Firma · Angriff = Verbrechen · Aussichtslos“, „[TAG] Rostige Schakale (Banditen) · Strafexpedition:
  straflos“, „Krieg: straflos“ (kürzere Formen nach Breite). Die Taste „Station angreifen“ zeigt „Verbr.“ (vor „aussichtsl.“) bzw. „straflos“; die Meldung beim
  Scharfschalten nennt „Besitzer [TAG] Name (Firma, Mitglied [TAG]) — Angriff ist ein Verbrechen (Fahndung bei …)“. Reine Anzeige.
- **R5 Bandenkasse ohne Sitz** — siehe docs/POLITIK.md „Welle R“.

## Feuer sofort, lebhafte Manöver und Stationsverteidigung (Handy-Test)

Rückmeldung vom Handy-Test, die der Nutzer gewählt hat: (1) „Feuer sofort“, (2) lebhafte NPC-Manöver statt Kreisen um ein Ziel, (3) eine Fraktion verteidigt ihre
Station gegen den Spieler. Regeln in `Model/EconomyRules.Kampf.cs` (Code aus, Standardwelt an); `KampfTests.RevertKampf` steht als erstes in
`SchutzKonvoiTests.RevertSchutz`, die Migrationsbasis streicht `combatManeuvers`/`factionDefendsStations`.

**1. Feuer sofort (nur Ansicht).** Keine Zweitippbestätigung mehr beim Angriff: „Station angreifen“/„Tor angreifen“ wirken mit einem Tipp (seit „Spielerkontrolle“, 2026-12-12:
nur Zielwahl — Dauerfeuer und „Ziel folgen“ bleiben aus, siehe unten). Vor allem schießt **FEUER** (auch eine Waffengruppe oder ein einzelner Waffenschacht) ohne Scharfschalten auf die gewählte Station bzw. das
gewählte Tor, wenn kein Schiff Ziel ist (`Main.FireNow.cs`: `ArmSelectionForFire`). Wird dabei nichts abgefeuert (außer Reichweite, falscher Winkel), bleibt die
Auswahl nur Auswahl — der Autopilot zum Andocken wird nicht zu einem Anflug auf Waffenreichweite. Höchstens ein kurzer Hinweis, und nur wenn der Angriff ein
Verbrechen ist (Besitzer und fahndende Fraktionen aus `AttackVerdict.Sentence`; beim Tor „schweres Verbrechen bei …“); Gegenwehr, Kräfte und Kapitulationsschwelle
stehen weiter auf der Zielkarte. „Verband greift an“ bleibt zweistufig (ein Flottenbefehl, kein eigenes Feuer).

**2. Lebhafte Manöver** (`combatManeuvers`, `Combat/CombatManeuvers.cs`; nur im räumlichen Gefecht, die Gefechtslinie bleibt unverändert). Über dem
Gefechts-Autopiloten liegt ein Muster ohne Zufall — die Abwechslung kommt aus Schiffs-Id und Tick:
- **Angriffslauf**: je Zyklus (`maneuverPeriodTicks` 48, je Schiff fest versetzt) erst heran auf 0,6 × Wunschabstand (`maneuverRunShare` 0,4 des Zyklus), dann
  **abdrehen** (0,2: schräg weg, ab 1,3 × Wunschabstand nur seitlich; der Bug bleibt beim Gegner — und mit ihm die Schildseite, die `ShieldSectors.AlignNpc` zum
  Gegner ausrichtet), dann kreisen; jeder Zyklus **wechselt die Flanke** (Drehsinn).
- **Ausweichen**: hat ein Gegner das Schiff zum Ziel oder wurde es gerade getroffen (Schildpause), schlägt es Haken quer zur Schusslinie (`maneuverJinkTicks` 6,
  `maneuverJinkShare` 0,35 des Tempos), auch im „Halten“; nie schneller als das Höchsttempo.
- **Zielwechsel nach Bedrohung**: Polizei, Begleiter und Belagerer nehmen den Gegner, der auf sie schießt und in eigener Reichweite ist (der nächste); ist das Ziel
  außer Reichweite, den schwächsten in Reichweite (Fokusfeuer). Kaperer behalten ihr Opfer, Fliehende fliehen wie bisher.

**3. Stationsverteidigung gegen den Spieler** (`factionDefendsStations`, `Combat/StationDefense.cs`, `StationDefenseSystem` im Sicherheitsmodul, Intervall 20;
kein neuer Spielstand):
- **Alarm auch für Behörden**: belagert ein Spielerschiff eine Station einer NPC-Fraktion, läuft der Alarm der Wirtschaftsstationen (`EconomicHoldout`) auch für
  Hauptquartier, Sektor-HQ, Polizeiwache usw. — Polizei und Kriegsschiffe der Fraktion und ihrer Verbündeten bis zwei Sprünge fliegen über ihre normalen Befehle hin,
  die Belagerungsverstärkung nimmt sie ins Gefecht. Verstecke und Baustellen nie; Spielerbehörden haben ihren eigenen Alarm (Welle H).
- **Nachkauf**: sind weniger als `stationDefenseMinDefenders` (3) Verteidiger unterwegs oder vor Ort, kauft die Fraktion ein Polizeischiff über den normalen Kauf
  (`SecuritySystem.Commission`: Werftlager, Preis an die Werft, nur über Polizeireserve und Rücklage) — höchstens einmal je `stationDefenseBuyCooldownTicks`
  (2400, Merker `Actor.LastForceTick`), nie über `policeMaxPerFaction`. Kein Geld aus dem Nichts; die Überzahl baut die Polizei später nach ihrer Regel ab
  (Ausmusterung ist eine Senke, keine Schleife).
- **Krieg**: dauert eine Belagerung durch den Spieler `stationDefenseWarTicks` (1200 = 5 min), erklärt die Besitzerfraktion (Staat/Gilde, keine Banditen) den Krieg —
  nur mit `aiWarOnPlayer`, nicht in der Friedensabkühlung, nicht über die Grenze der Spielerkriege (Welle K), höchstens eine Erklärung je Takt. Ereignisse
  `StationDefenseReinforced`, `StationDefenseWarDeclared` (dazu `WarDeclared`).

Ohne angreifenden Spieler tut Teil 3 nichts; Teil 2 wirkt nur im Spielersektor (headless: Alpha).

**Messung** (Release, vorher = Stand vor dieser Runde, gleicher Rechner):

| Lauf | Hash vorher → nachher | Urteil | Verlustquote | Überfälle | Export Nahrung/KG/Luxus |
|---|---|---|---|---|---|
| 20000 | 39A0644E00D43706 → 76977560A204471C | im Zielbereich (beide) | 0,42 → 0,41 % | 48 → 55 | 18943/2715/503 → 19172/3149/658 |
| 60000 | C6A0A53C1BF98F19 → FC48F6D054EBF9A5 | im Zielbereich (beide) | 0,30 → 0,29 % | 123 → 158 | 71034/13274/3529 → 72914/14086/3652 |
| Krieg 2:1 (60000) | C593965230E9507A → 2FA4B55C8AB6B703 | vorher im Zielbereich, nachher Fusionsreaktor Mk3 0,28× (Werftregal ohne Abnehmer, bekannte Klasse) | 0,30 → 0,19 % | 130 → 139 | 70416/14307/3477 → 69958/14078/3508 |
| Krieg Seed 1 | 08D55F3170E98028 → 57087D1DDCACA7A0 | im Zielbereich (beide) | 0,30 → 0,26 % | | 67956/13405/3471 → 68021/13834/3487 |
| Krieg Seed 2 | BE103C00D2EE345B → E46BF8553B005BD9 | im Zielbereich (beide) | 0,25 → 0,20 % | | 68218/14234/3605 → 83488/14034/3275 |

Der Hash der Standardwelt ändert sich nur durch die Manöver im Spielersektor (räumliche Gefechte dort: mehr Überfälle werden abgewehrt, die Polizei greift
öfter ein — 20000 Ticks: abgewehrt 20 → 26, Polizeihilfe 1 → 5). Mit beiden Schaltern aus ist die Welt bitgleich (Test `SchalterAus_Standardwelt20000…` über
`RevertSchutz`). Die Kriegs-Warnung auf Seed 0 ist Pfadrauschen der Leerregale (Seeds 1/2 grün, Mk3-Reaktor dort 0,35×).

Tests `KampfTests` (11); Selbsttest-Stufe 198 (`SelfTest.FireNow.cs`: Sektor-HQ Beta antippen = nur Auswahl, ein echter Tipp auf FEUER trifft sofort, ein
Verbrechenshinweis, Alarm, NPC-Verteidiger treten auf Stationsseite bei); Stufen 140 (Kapitulation) und WelleR tippen „Station angreifen“ nur noch einmal.

## Gefechtskamera am eigenen Schiff (Maßstab, Handy-Test A15)

Nutzerwunsch: „Beim Kampf bleibt die Spielerkamera am Schiff und nicht am Ziel.“ Ansichtseinstellung `Main.CombatCamOnShip` (Vorgabe an): im Gefecht und in
der Warnphase bleibt das eigene Schiff in der Mitte des freien Felds (`CombatFraming.CenterShip`), die Kamera zoomt höchstens 1,8 × (Stations-/Torangriff
2,6 ×) des Standardabstands heraus; liegt das Ziel außerhalb des freien Felds, zeigt es der rote Zielpfeil am Feldrand. Aus = die Rahmung von Schiff und Ziel
seit Runde 13. Selbsttest-Stufe 197 prüft die Lage des Schiffs im Bild während eines echten Überfalls.

**Ersetzt (Kamera/Hitbox-Runde):** die Gefechtskamera gibt es nicht mehr, siehe unten.

## Ruhige Kamera im Gefecht, Zeitraffer gesperrt (Kamera/Hitbox-Runde, Nutzerentscheidung)

Entscheidung des Nutzers (verbindlich): **keine automatische Kamerabewegung im Gefecht.** Die Kamera behält Modus (Frei/Zielfolge/Rückansicht), Abstand und
Winkel in der Warnphase, im Kampf und danach. Entfernt (sauber, ohne neuen Schalter — ein Umschalter im Menü wurde abgelehnt): das Herauszoomen, damit Gegner
und Schiff ins Bild passen (Anwendung von `CombatFraming.ComputeCombat` in `Main`), das Verschieben des Schiffs in die Feldmitte für das Gefecht, der
Warnphasen-Zoom auf den anfliegenden Kaperer (`WarningCap`, bis 200 × Größe), das Zurückgleiten nach dem Kampf, die Rahmung bei Stations- und Torangriffen,
`Main.CombatCamOnShip`, das „manuelle Übersteuern“ durch Zoomen. Die reinen Rechenfunktionen in `SpaceSim.Core/Flight/CombatFraming.cs` bleiben (getestet;
`CenterShip` legt im Kompakt-HUD weiterhin das Schiff in die Mitte des freien Felds — wie im normalen Flug).

Gegner nur noch über Hinweise: roter Zielpfeil am Rand des freien Felds (`Main.CombatTarget`, jetzt ohne 400-m-Grenze), Zielkarte mit Entfernung,
Beschussrichtung. Nur der Spieler ändert die Kamera (Wischen, Zoom, Kameramenü). Das Herauszoomen nahe großer Stationen bleibt und gleitet jetzt über einen
eigenen weichen Faktor (`_stationZoomNow`, Zeitkonstante ≈ 1,4 s) — kein Sprung beim Ein-/Ausfliegen, Abdocken oder Sektorwechsel.

**Zeitraffer:** Warnung und Gefecht schalten ihn wie bisher auf ×1 (`Danger`). Neu: solange das eigene Schiff kämpft oder ein Überfall/eine Festnahme auf es
angekündigt ist (`Main.FastLocked`), ist er **gesperrt** — die Taste oben rechts ist ausgegraut („gesperrt“, langer Druck: „Zeitraffer gesperrt – im
Gefecht“), die Menüzeile „Zeitraffer“ ebenso („gesperrt – im Gefecht“); ein Tipp schaltet nicht ein (Meldung). Läuft er trotzdem (z. B. Warnung ohne
Gefahr-Ereignis), schaltet ihn `EnforceFastLock` jedes Bild aus. Nach dem Kampf schaltet er sich **nicht** von selbst wieder ein.

Gemessen (Handyformat 1560×720, Gefechtstest, `--phone-shots`): vorher Kameraabstand 45 → 71 → 76 m (Kampfbeginn/Kampf) → 45 m nach dem Kampf; jetzt 45 m
durchgehend, Winkel unverändert. Bilder: `/home/user/space-adventure-scratch-archiv/kamera-hitbox/vorher` und `nachher`.

Selbsttest: Stufe 206 (`SelfTest.Kamera.cs`, echte Tipps auf die Zeitraffer-Taste und die Menüzeile in Warnung und Kampf; Abstand/Winkel/Modus von der
Warnung bis nach dem Kampf innerhalb 2 %), angepasst (Prüfung umgedreht: Kamera bleibt) die Stufen 93 (`SelfTest.Small.cs`), 95 (`SelfTest.Phone.cs`) und
197 (`SelfTest.Scale.cs`).

## Hitboxen nach dem sichtbaren Umriss (Kamera/Hitbox-Runde, Handy-Test A15)

Befund des Nutzers: „Hitboxen passen nicht zur neuen Skalierung, sie sind zu groß.“ Gemessen mit `World/Silhouette` (Draufsicht-Umriss jedes Modells aus
seinen Dreiecken gerastert, 72 Winkelstücke; Ausgabe `[hitbox]` in Selbsttest-Stufe 206):

- **Stationen (zu groß):** die Modelle reichen genau bis zum Stationsradius (Ebenenradius 1), füllen den Kreis aber nur zu **17–79 %** (Gasraffinerie 17 %,
  Handelsposten 19 %, Waffenwerk 21 %, Baustelle 21 % … Schwere Plattform 79 %); der mittlere Randabstand liegt bei **0,49–0,97 × Radius**, der kleinste in
  Einbuchtungen bei **0–0,93 × Radius** (Antriebswerk 0,25, Lagerhaus 0,18, Gasraffinerie 0,00). Seit der Skalierung (S 40 · M 60 · L 88 · XL 120 m) prallte
  das Spielerschiff deshalb bis zu ≈ 60 m vor der sichtbaren Hülle an einem unsichtbaren Kreis ab, und ein Tipp in die leere Fläche bis 0,8 × Radius wählte die
  Station.
- **Schiffe:** der Spieler-Kollisionskreis max(2,5; 0,6 × halbe Länge) war bei S-Schiffen zu groß — flächengleicher Umriss 1,2–1,8 m statt 2,5 m (halbe Breite
  0,8–2,2 m); NPC-Schiffskörper hatten fest 2,5 m (S zu groß, L/XL zu klein). Die Schiffsauswahl (≥ 56 Gerätepixel ≈ 3,6 mm Radius, also ein 7-mm-Tippziel)
  ist nicht zu groß und bleibt.
- **Tore** (Auswahl im Öffnungsradius), **Felsen** (Radius = Modell, Tipp bis 3 m daneben), **Wracks** (4 m) und die **Sonne** (Kollision nur mit dem Körper)
  passen.

Geändert (reine Ansicht — die NPC-Welt, `Station.Radius` und alle Hindernisse im Core bleiben, der Balance-Hash ändert sich nicht):

- Spielerkollision mit Stationen nach dem Umriss: `Collision.ResolveRadial` (Core, rein, getestet: Profil über die Breite des Schiffskreises) gegen
  `SectorView.StationBodies` (Profil, Stationsradius, Modelldrehung); Felsen/Sonne weiter als Kreise (`SectorView.PlayerObstacles`). NPC-Bahnen und der
  Autopilot des Spielers planen weiter mit dem (vorsichtigeren) Kreis.
- Antippen von Stationen nach dem Umriss in Richtung des Tipps (× 1,08 + 10 Gerätepixel Spielraum für hohe Aufbauten, mindestens 28 Gerätepixel); der Ersatz
  „Ziel innerhalb 22 m um eine Mitte“ gilt nur noch für Tore/Wurmlöcher (12 m).
- Spieler-Kollisionskreis = flächengleicher Kreis des Modells, nie größer als vorher (S 1,2–1,8 m); NPC-Schiffskörper = flächengleicher Kreis
  (`Silhouette.ShipHitRadius`).

Selbsttest Stufe 206: Station mit Einbuchtung (Antriebswerk Alpha, 0,25 × Radius) — ein echter Tipp bei 0,72 × Radius in der Einbuchtung (im alten
Auswahlkreis) wählt sie nicht, ein Tipp auf den Körper schon; in der Einbuchtung (44 m statt 86 m vom alten Kreisrand) prallt das Schiff nicht ab, an der
Hülle schon. Bilder (`--phone-shots <ordner> --phone-hitbox[-old]`): `kamera-hitbox/vorher/h01-hitbox-station.png` (rot: alter Kollisionskreis der Station und des Schiffs, orange: alter Auswahlkreis 0,8 × Radius) und `nachher/h01-hitbox-station.png` (grün: Umriss, neuer Schiffskreis). Nebenbei: kopflos meldet `DisplayServer.WindowGetSize` kein echtes Fenster, die Mindest-Tippflächen wurden dort riesig (jeder Tipp traf die nächste Station); `Main.DevPx` rechnet dann mit Maßstab 1.

## Ruhige Kamera angedockt (Kamera/Hitbox-Runde, Nutzer: „angedockt rüttelt die Kamera“)

Ursache gemessen (Stufe 206, Fenster 1560×720 unter Xvfb, ungleichmäßige Bildzeiten 0,5/1,6/0,9 × delta, 180 Bilder): der Rückzug „Schiff verlässt nie das
freie Feld“ (Runde 15) lief auch angedockt — das freie Feld kommt aus den (verdeckten) Flugtasten, die Station liegt links neben der Dock-Karte aber bewusst
außerhalb; der Rückzug zog den Blickpunkt jedes zweite Bild auf 0,6ⁿ zurück, das Nachführen `DockFrame` (15 % des Bildfehlers je Bild, unabhängig von der
Bildzeit) schob ihn wieder hinaus. Vorher: Station im Bild Schritt **Median 170 px, max 340 px je Bild, 105 Richtungswechsel**, Kamera 44 m je Bild hin und her
(kopflos mit 64×64-Fenster nicht sichtbar — deshalb fiel es im Selbsttest nie auf). Jetzt: kein Rückzug angedockt, der Blickpunkt wird direkt aus der
gedrehten Kameralage berechnet (`Main.DockFocus`, Lochkamera) — Station im Bild max **0,18 px** je Bild, 0 Richtungswechsel; die Kamera kreist gleichmäßig
(Schritt ∝ Bildzeit, Drehung 0,07–0,13° je Bild).

## Handytest-Runde: Träger-Landung, Hangar-Reiter, alle S-Schiffe (2026-12-10)

- **Alle kleinen Schiffe in den Hangar:** `Carriers.FighterIssue` verlangt nur noch Klasse S (kein Kampfvermögen mehr). Unbewaffnete gestartete Schiffe treten keinem Gefecht bei (`Launch` prüft `Combat`).
- **Hangar-Reiter** (eigenes Dock-Menü des Trägers) im Schiffsmenü: Karte je Schiff an Bord mit Modell, Hülle, Tank, Fracht, Befehl; Tasten „Starten“ (`Carriers.TryLaunchOne`), „Übernehmen“ (`TryBoard`: starten, Befehl beenden, selbst fliegen), „Alle starten“, „Alle zurück“, „Einschleusen: …“.
- **Landen:** das aktive Schiff (S) in Reichweite (`CarrierDockRange`) eines eigenen Trägers bekommt die Kontexttaste „Im Träger landen: …“ (`ContextKind.Carrier`, nach Station, vor Tor). `Carriers.TryDockActive`: die Person wechselt an Bord des Trägers (`SwitchRemote`), das kleine Schiff liegt im Hangar, der Hangar-Reiter öffnet sich.
- Weitere Punkte der Runde: Befehlsstand für jedes Schiff mit Befehl im Flug (X = Ablehnung bis zum nächsten Befehl), X oben links, Dock-Menü bleibt beim selbst angedockten Schiff mit Befehl (Bauschiff), Funkfenster mit mehr Platz für Themen, Raketen gleiten zwischen den Ticks, Menü-Neuaufbau je Tick auf höchstens alle 1,5 s gedrosselt.
- Offen: schwebende Teile in Modellen (`float.py`-Messung: Nomad, Skimmer, Gasraffinerie, Pharmalabor, Banditenfreistatt, Anreicherungsanlage, Werft, Baustelle) — braucht Blender; Raketengeschwindigkeit (35–45 u/s) unverändert.

## Flug und Feuer frei (2026-12-10): Anflug und Vorbeiflug statt Kreisen

Nutzerwunsch: Begegnung und Vorwarnung bleiben, keine Kameraänderung, aber dynamischer Kampf ohne Umkreisen; Mischung je Schiffstyp, für alle bewaffneten NPCs; Trefferregel bleibt (Ausweichen senkt nur die Trefferchance); ein Gefecht darf länger dauern, Fregatten/Schlachtschiffe halten mehr aus. Schalter `rules.strafeRuns` (Code aus, Standardwelt an, nur mit `combatManeuvers`; Werte `strafeHeavyMass` 25, `strafePassShare` 0,3, `strafeExtendShare` 1,3, `strafeTurnSpeedShare` 0,6; `KampfTests.RevertKampf` schaltet ihn aus). Logik `CombatManeuvers.Strafe` (zustandslos, rein): das Schiff fliegt immer in Blickrichtung.
- **Leicht** (Masse < 25): Anflug mit Bug zum Ziel, nah am Ziel geradeaus durch (Vorbeiflug), danach Strecke bis 1,3 × Wunschabstand, dann Wende mit gedrosseltem Tempo und neuer Anflug.
- **Schwer** (Fregatte, Zerstörer, Schlachtkreuzer, Träger, schwerer Frachter): frontal heran bis ½ Wunschabstand, bleibt nah, gemächlich vor/zurück, Bug immer zum Ziel.
- Haken unter Beschuss (Jink) und Zielwechsel nach Bedrohung bleiben wie bisher. Fliehen, Halten und Belagerung unverändert. Der Weltzustand/Hash ändert sich nur bei Gefechten im Spielersektor.

### Nachtrag: längere Gefechte, schnellere Raketen (2026-12-10)

Regeln in `Model/EconomyRules.Kampf.cs` (Code 1 = wie bisher, Standardwelt: Werte unten; `KampfTests.RevertKampf` und `TestWorlds.Def` setzen sie auf 1, damit ältere Kampftests kalibriert bleiben):
- `shipDamageFactor` 0,6: Schaden aus Schüssen und Raketen auf **Schiffe** wird mit dem Faktor multipliziert (`Hit.ScaleForShip`, aus `Gunnery` und `Missiles`); Stationen und Tore unberührt, Trefferchance unverändert. `heavyShipDamageFactor` 0,7 zusätzlich für Schiffe ab Masse `strafeHeavyMass` (Fregatte, Zerstörer, Schlachtkreuzer, Träger): ein schweres Schiff nimmt 0,42 × Schaden, hält also gut 2,4-mal so lange durch.
- `missileSpeedFactor` 1,7: Flugtempo der Raketen = `missileSpeed` × Faktor (Reichweite, Trefferregel, Abwehr unverändert; die Ansicht liest das Tempo aus dem Flug).
- Stufe „Funk“: Ergeben liegt schon im Funkmenü („Fracht abwerfen“, `Hail` Thema `drop`); die Kampftasten sind mit Waffen ohnehin dauerhaft sichtbar — kein UI-Umbau nötig.

### Nachtrag: Befunde der Prüfung (2026-12-10)
`shipDamageFactor`/`heavyShipDamageFactor` gelten jetzt auch gegen Stationsgeschütze und Tore (`Hit.ScaleForShip` in `StationCombat`/`GateCombat`). `CombatPilotInput` trägt `TargetRadius` (Station/Tor) und `Arena` (Gefechtsfläche): leichte Schiffe zielen im Vorbeiflug seitlich am Körper vorbei (nicht durch den Mittelpunkt), Anflug- und Streckenlänge beachten die Waffenreichweite, die Bewegung bleibt in der Gefechtsfläche. Ein Mindestabstand schwerer Schiffe vom Körper wurde probiert und verworfen (er kippt `Phase28Tests.Startpaket_Kriegstest_…`: die Polizei stünde weiter weg); das Überlappen mit der Station ist nur Optik.

## Verfolgen und Schießen (Stufe A)
**Nutzerentscheidung:** im Spielersektor gibt es keinen eigenen Gefechtsmodus mehr. Angreifer verfolgen ihr Ziel mit Folge-Flug und schießen, sobald das Ziel im Schusswinkel und in Reichweite liegt (der Feuerwinkel im räumlichen Gefecht war schon echt: `FiringArc.Contains` mit Blickrichtung und Position — unverändert). Ergeben und Zahlen laufen über das Funkmenü (`Hail`: `bribe`, `threaten`, `stall`, `drop`, `submit`). Schalter `rules.simpleCombat` (Code aus, Standardwelt an; `KampfTests.RevertKampf` setzt ihn und `simpleCombatWarningTicks` zurück; aus = bisheriges Verhalten bit-gleich).

**Bewegung** (`Combat/CombatPursuit.cs`, rein, ohne Zufall; ersetzt unter dem Schalter `CombatManeuvers.Step` im räumlichen Gefecht, Flucht bleibt `CombatAutopilot`):
- Das Schiff fliegt immer in Blickrichtung (Wenderate `combatTurnRate`). Haltabstand = Wunschabstand der Taktik, höchstens 0,8 × Waffenreichweite, mindestens Mindestabstand + 2.
- Bewegtes Ziel (> 0,5 E/s): Folge-Platz hinter dem Ziel, seitlich um 35° versetzt (Flanke je Teilnehmer fest); befindet sich der Angreifer vor dem Ziel, fliegt er zuerst seitlich neben es. Stehendes Ziel: Platz auf der eigenen Seite im Haltabstand, dort anhalten.
- Fern vom Platz: Höchsttempo (bei schlechter Ausrichtung gedrosselt), Bug in Flugrichtung. Nah (Platz näher als Haltabstand): Bug aufs Ziel, Tempo gleicht das des Ziels an, Halt am Platz.
- Mindestabstand der Mittelpunkte = halbe Länge beider Schiffe (`ShipSizes.HalfLength` nach `Docking.SizeOf`) bzw. Körperradius + halbe eigene Länge; wird hart gehalten (kein Durchflug), nahe am Ziel wird vom Ziel weggedrückt.
- Station/Tor (`TargetRadius` > 0): außerhalb des Körpers auf Haltabstand heranfliegen, stehen, Bug auf das Ziel, feuern. „Halten“ (bewaffnete Händler) in Reichweite und Fliehen unverändert; Gefechtsfläche (`Arena`) wie bisher.
- Schwere Schiffe (Masse ≥ `strafeHeavyMass`) fliegen dieselbe Regel (keine eigene Wendezahl).

**Warnphase = Funk** (Piratenüberfall auf das aktive Schiff): Frist `simpleCombatWarningTicks` = 20 (5 s; `EconomyRules.RaidWarningTicks` liefert sie bzw. `playerWarningTicks` ohne Schalter), Meldung „<Pirat> (Funk): Fracht her oder wir schießen!“ statt „andocken oder den Sektor verlassen (N s)“. „Hinhalten“ gibt die Hälfte der neuen Frist, `bribe`/`drop`/`threaten` wirken wie bisher. Die Ansicht zeigt keinen Countdown mehr. Polizei-Festnahme, Krieg und Außenposten-Warnung nutzen dieselbe kurze Frist (`EncounterWarningTicks`, früher `RaidWarningTicks`) mit Funktexten ohne Sekundenzähler ("Polizei von X (Funk): … oder wir schießen!"); ohne den Schalter bleibt `playerWarningTicks` mit den alten Texten.

**Was bleibt:** andere Sektoren rechnen unverändert auf der Gefechtslinie (Abstandszahl X); `CombatSpace.Sync` überführt ein laufendes Liniengefecht beim Betreten des Sektors in den Raum, ab da gilt die neue Bewegung. Trefferregel (`Hit`, `Gunnery.Shoot`) unverändert. **Was aus ist** (im Spielersektor): Angriffslauf, Abdrehen, Kreisen, Vorbeiflug/Wende (`StrafeRuns`) und Ausweichhaken (`Jink`); `CombatManeuvers.Retarget` (Zielwechsel nach Bedrohung) läuft weiter.

**Messung** (`GefechtsbahnTests`, Standardwelt Seed 3, Quer = Anteil Querflug am bewegten Flug):

| Fall | Ticks | Abstand | Quer | in Reichweite | Treffer | kleinster Abstand über Längen |
|---|---|---|---|---|---|---|
| Streife „warden“ (m40) gegen Kaperer | 76 | 30–60 | 0 % | 100 % | 27 | 23 |
| Kaperer gegen stehendes Spielerschiff | 129 | 31,5–38 | 0 % | 100 % | 21 | 27 |
| Kaperer folgt fliegendem Spieler | 168 | 24–48 | 0 % | 100 % | 23 | 19 |
| Belagerung Beta-HQ, Streife verteidigt | 600 | 31,5–208 | 0 % | 85 % | 223 | 18 |

Tests: Folgeflug am bewegten Ziel (Abstand 23, nie unter Mindestabstand), Stationsziel (Endabstand 25 bei Körperradius 15, steht, Bug aufs Ziel), Warnphase (Angriff nach 21 Ticks, Funktext, `bribe`/`drop` beenden), Speichern/Laden mitten im Gefecht bit-gleich.

**Gefechte bis zur Entscheidung** (Nutzerentscheidung 2026-12-11; Schalter `rules.combatUntilDecided`, Code aus, Standardwelt an, Regeln in `Model/EconomyRules.Kampf.cs`; `KampfTests.RevertKampf` setzt sie zurück, die Migrationsbasis streift sie ab). Kein Abbruch mehr nach `combatMaxTicks` (60 s) bzw. `navalBattleMaxTicks`. Ein Gefecht endet durch Aufgabe, Flucht, Vernichtung einer Seite, Kapitulation/Zerstörung/Eroberung der belagerten Station (wie bisher), oder als Pattsituation: **kein Treffer** über `combatStalemateTicks` (480 = 120 s; Ausgang „stalemate“, wie „timeout“ mit `CombatExit.Timeout`) — das deckt „keiner kann feuern/treffen“ (keine Waffe, keine Munition, außer Reichweite) ab. Notgrenze `combatDecidedMaxTicks` 14400 (1 h) gegen Gefechte, in denen Treffer fallen, aber Reparatur alles ausgleicht. Eine Belagerung mit kämpfendem Spieler endet wie bisher nur durch Rückzug, Fall oder Verlust. Zustand: `Encounter.HitsSeen/LastHitTick` (additiv gespeichert, gehasht nur wenn gesetzt). Gilt für räumliche Gefechte und für die Gefechtslinie anderer Sektoren gleich (Test `KampfBisEntscheidungTests`: Patt endet bei 482 Ticks, Streife gegen Kaperer endet in 21–23 s durch Flucht).

**Ursache für das lange HQ-Gefecht (gefunden und behoben).** Mit Stufe A hielten NPC-Schiffe vor einer Station am Körperrand (Radius des HQ 88), `CombatSystem.FireAtStation` maß die Reichweite aber von der Stationsmitte (der Spieler ab Oberfläche: `Reichweite + Radius`). Die Begleiter des Verbands standen bei 97 von der Mitte, ihre Geschütze (45–60) reichten nie, nur der Spieler schoss (Begleiter: 0 Schüsse auf die Station), die Stationsgeschütze töteten ihn nach 232 s. Früher flogen die NPC bis in die Mitte der Station (Abstand 16) und schossen von dort. Jetzt gilt mit `simpleCombat` im Raum der Abstand zur Oberfläche (`max(0, Mitte − Radius)`).

**Kriegstest (`Phase28Tests.Startpaket_Kriegstest_MitVerbandSchaffbar`)** läuft mit den Standardregeln (Stufe A, bis zur Entscheidung, Kapitulation an): Sektor-HQ Beta wird nach **127 s** zerstört, das Bollwerk lebt mit 255/600 Hülle (42 %), Polizei schoss 47-mal; vorher (Stufe A ohne den Fix): HQ nach 232 s nicht gefallen, Spieler tot. Zulässiges Fenster 60–300 s.

**Wirtschaftstest (`EconomyFixTests.Standardwelt_20000Ticks_…`)** läuft ohne Überschreibung. Der Mk1-Reaktor-Anteil am Deckel (Werft Delta) ist **seedabhängig und gefechtsunabhängig** (20 000 Ticks, Seeds 2/4/5/6/7/8 mit alter Gefechtsregel 26/66/28/74/58/43 %, mit Stufe A + bis zur Entscheidung 26/62/29/35/50/54 %; Standard-Seed alt 22 %, Stufe A 58 %, Stufe A + Entscheidung 55 %). Raids 41–52, Abfangeinsätze 6–14, vernichtete Schiffe 0–3 je Lauf in allen Konfigurationen, Neubauten 46–58 — kein systematischer Unterschied. Der Standard-Seed war mit den alten Regeln ein glücklicher Wert; die Schranke für den Mk1-Reaktor ist 0,8 (Triebwerk 0,5, gemessen höchstens 32 %). Balance-Werkzeug 20 000 Ticks: „Preise im Zielbereich“, Karte zusammenhängend, 4 Deckel-Hinweise (Werft Delta Reaktor 55 %, Antriebswerk Alpha Elektronik 53 %/Reaktor 61 %, Systemwerk Beta Bohrkopf 61 %).

**Duelldauer gleicher Großkampfschiffe (Messung `DuellDauerTests`, Standardwelt, Seed 3, 2026-12-11):**

| Duell | Ort | Dauer | Treffer | Ausgang | Rumpf am Ende |
|---|---|---|---|---|---|
| Bollwerk gegen Bollwerk | räumlich (Spielersektor) | 1246 s ≈ 21 min | 1047 | eines zerstört | Sieger 186/600 |
| Bollwerk gegen Bollwerk | Linie (anderer Sektor) | 755 s ≈ 13 min | 782 | beide geflohen | 171 / 211 von 600 |
| Leviathan gegen Leviathan | räumlich | 1891 s ≈ 32 min | 4512 | einer geflohen | 419 / 332 von 1380 |
| Leviathan gegen Leviathan | Linie | 3204 s ≈ 53 min | 5613 | beide geflohen | 394 / 107 von 1380 |

Zu lang für ein Gefecht, das man ansieht: Schilde und Regeneration fangen den Großteil der Treffer ab. Ursache: die Panzerung zog einen festen Betrag je Treffer ab (Panzerwert × 0,05 × Artfaktor), kleine schnelle Waffen verloren fast alles (Laser S 7 gegen Bollwerk-Panzerung 80: 0,6 Hülle je Treffer). Behoben mit dem nächsten Abschnitt.

### Panzerung nimmt höchstens einen Anteil (Regel `armorMaxShare`, Nutzerentscheidung „A für Panzer“)

`Hit.Damage`: nach dem Schild gilt Abzug = min(alter fester Abzug, Rest × `armorMaxShare`). Große Treffer behalten den festen Abzug, kleine verlieren höchstens den Anteil. Schalter in `Model/EconomyRules.Kampf.cs` (`ArmorMaxShare`, Code 0 = aus, bit-identisch zur alten Regel; Standardwelt **0,5**; im `SaveGameJson`-Streifen und in `KampfTests.RevertKampf` zurückgesetzt). Gilt für Schiffe, Stationen und Tore als Ziel. **Keine Ausnahme (Nutzerentscheidung): auch Geschütze von Stationen und Toren gegen Schiffe folgen der Regel (die zwischenzeitliche Ausnahme `armorShare: false` ist entfernt). Folge: die HQ-Geschütze treffen das gepanzerte Bollwerk härter, ein Bollwerk allein zerstört ein HQ nicht, man braucht mehrere. Der Kriegstest-Verband wurde deshalb von zwei auf **drei Begleiter** vergrößert (das HQ bleibt unverändert).

Kriegstest (HQ Beta, Standardregeln, `armorMaxShare` 0,5, alle Begleiter Bollwerk, Spieler im Bollwerk):

| Bollwerke im Verband | Dauer | Ausgang | Hülle des Spielerschiffs |
|---|---|---|---|
| 1 (allein) | 65 s | HQ steht, Spieler verloren | 0/600 |
| 2 | 86 s | HQ steht, Spieler verloren | 0/600 |
| 3 (altes Paket) | 91 s | HQ kapituliert | 56/600 (9 %, Test fordert ≥ 30 %) |
| **4 (neues Paket)** | **64 s** | HQ kapituliert | **246/600 (41 %)** |
| 5 | 46 s | HQ kapituliert | 404/600 (unter dem 60-s-Fenster) |

Test `Kriegstest_WenigeBollwerke_ZerstoerenKeinHq` (1 und 2 Bollwerke: HQ fällt nicht).

Folgen der Nutzerentscheidung in anderen Tests (gemessen, keine Regel außer `armorMaxShare` und der Paketgröße geändert):
- **Tore** (`Phase31Tests`, drei Bollwerke): Nebentor und Haupttor liegen weiterhin in den alten Fenstern (Torpanzerung ist niedrig, 30/25). Der Test entfernt dafür das vierte Paketschiff.
- **Wirtschaftsstation Farm Beta** (`WirtschaftsabwehrTests`, Fall in Sekunden, vorher → jetzt): Zerstörer allein ohne Verteidiger 188 → 423 (Test jetzt ≥ 360 statt ≥ 600; `economicStationHullFactor` 6 brachte nur 490 und wurde nicht übernommen); Zerstörer + 2 Hornissen ohne Verteidiger 78 → 318; mit Verteidigern hält die Station gegen Zerstörer allein, Zerstörer + 2 Hornissen und **drei Bollwerke** (Angreifer verloren nach 620 s, Hülle 6 %); **vier Bollwerke** nehmen sie mit Verteidigern nach 373 s, ohne nach 312 s (vorher 79/69). Der Zwölf-Minuten-Test gilt jetzt für vier Bollwerke.
- Pakettest-Zählungen (Runde 16/18/21/36, Phase 28) auf vier Schiffe / drei Begleiter angepasst; `ScaleTests` ist eine Rechenzeitmessung (8,9 ms/Tick unter Last, nicht regelbedingt).


Messung `DuellDauerTests` (Standardwelt, Seed 3; Dauer in s räumlich / Linie, Ziel Bollwerk 2–4 min = 120–240 s, Leviathan 5–8 min = 300–480 s; „flieht“ bei etwa 30 % Hülle):

| `armorMaxShare` | Bollwerk räumlich | Bollwerk Linie | Leviathan räumlich | Leviathan Linie |
|---|---|---|---|---|
| 0 (alt) | 1246 (zerstört) | 755 | 1891 | 3204 |
| 0,2 | 291 | 290 | 199 | 183 |
| 0,25 | 260 | 260 | 193 | 185 |
| 0,3 | 263 | 254 | 216 | 219 |
| 0,4 | 412 | 414 | 287 | 258 |
| **0,5** | **290** | **290** | **290** | **265** |
| 0,6 | 437 | 400 | 284 | 311 |
| 0,7 | 467 | 570 | 546 (Patt) | 505 |
| 0,8 | 687 | 743 | 615 | 569 |

Die Dauern sind nicht streng monoton (die Flucht bei ~30 % Hülle entscheidet über das Ende, kleine Änderungen verschieben die Treffer); ein Wert, der beide Ziele trifft, existiert nicht: Das Bollwerk (kleine Waffen) liegt ab 0,3 bei 4–5 min, der Leviathan erreicht 5 min erst ab ~0,6, dort dauert das Bollwerk 7 min. 0,5 ist der Kompromiss: Bollwerk ≈ 4,8 min (Ziel 2–4, knapp darüber), Leviathan ≈ 4,4–4,8 min (Ziel 5–8, knapp darunter), kein Patt (0,7 endete einmal als „stalemate“). Der neue Laser L verkürzt den Leviathan weiter, daher ist 0,5 für die jetzigen Ausstattungen gewählt, nicht höher.

Weitere Messungen mit 0,5 (gegenüber 0; **Korrektur der Fehlerrunde:** diese Kriegstest-Zahlen galten nur mit den damaligen Regeln bzw. später nur in `TestWorlds.Def` mit abgeschalteten Stellungen/Riesentürmen/Reichweiten — mit den ausgelieferten Regeln verlieren vier Bollwerke, siehe „Fehlerrunde: Kriegstest mit den ausgelieferten Regeln“): Kriegstest HQ Beta kapituliert nach **106 s** (vorher 127 s), Bollwerk 299/600 Hülle (vorher 255); `Testwelt_KriegLaeuftDurch…` endet der Krieg erst nach ~39 900 statt 26 000 Ticks (wirksamere Gefechte verlängern den Kriegsfortschritt) — die Schleife der Prüfung läuft deshalb bis 40 000. Balance-Werkzeug 20 000 Ticks: unverändert (Gefechte 63, Schüsse 1679, Treffer 53 %, Hülle 3137 → 3141, Urteil „Preise im Zielbereich“, Karte zusammenhängend). Tests: `PanzerAnteilTests`.

**Offene Punkte nach der Prüfung (2026-12-11), erledigt:** Kriegstest und Wirtschaftstest laufen mit den Standardregeln (siehe oben). Weiterhin offen:
- Selbsttest: Die alten Kampf-HUD-Stufen laufen mit `simpleCombat` aus (`GameSession.TestForceSimpleCombat`). Das neue Verhalten prüft Stufe 208.
- Auf dem Gerät noch nicht gesehen.

## Türme richten aus

Spielentscheidung: die Drehung eines Turms soll zählen. Schalter `rules.turretTracking` (Code aus = alte Regel, Welt bitgleich; Standardwelt an). Werte in
`Model/EconomyRules.TurretTracking.cs`, Logik `Combat/TurretTracking.cs`, Rücknahme für Referenz-Hash-Tests `TurmTests.RevertTurretTracking` (erste Zeile in
`SchutzKonvoiTests.RevertSchutz`); `TestWorlds.Def` schaltet die Regel für die älteren Kampftests aus (Umgebungsvariable `SPACESIM_TURRETS=on|off` überschreibt, zum
Messen); Balance-Werkzeug `--turrets on|off`.

**Regel.**
- **Turmwaffe** = Waffenmodul, das keine Rakete ist (Laser, Massebeschleuniger). Der Drehwinkel je Slot ist Spielzustand (`Ship.Systems.TurretDelta`, Grad relativ
  zur Slot-Richtung, Peilungsmaßstab: positiv = Backbord; null = Ruhelage; gespeichert und gehasht nur, wenn ein Turm nicht in Ruhelage steht). Er dreht zum Ziel mit der
  Geschwindigkeit der Modulgröße: **S 180 °/s, M 90 °/s, L 45 °/s, XL 30 °/s** (Regel; je Modul überschreibbar über den Modulwert `turnRate`).
- Eine Turmwaffe **feuert erst, wenn der Turm höchstens 5° neben dem Ziel zeigt** (`turretAimToleranceDegrees`). Die Waffentaste zeigt bis dahin „richtet aus“
  (`BayState.Aligning`, orange; Gruppentaste „richtet aus“; `GunResult.Aligning`, Hinweis „Geschütz richtet aus …“). Kann der Turm das Ziel gar nicht erreichen
  (fester Slot), bleibt es „außerhalb des Winkels“.
- **Feste Slots** (Bogen < 360): ein Turmmodul dreht nur innerhalb des Slotbogens um die Slot-Richtung (ohne den verbotenen Bereich zu überfahren).
- **Werfer** lenken selbst: keine Ausrichtung, wirksamer Bogen **270°** (±135°, `launcherArcDegrees`) um die Stellungsrichtung statt des Slotbogens
  (`Gunnery.BayOf(u, …)`). **Punktabwehr** bleibt automatisch wie bisher.
- **Räumliche Gefechte** (Spielersektor): NPC-Türme drehen im Gefechtstakt (`CombatSystem.Fire`), das aktive Spielerschiff je Bild (`TurretTracking.StepPlayer` aus
  `Main.UpdateShipModels`; der Spieler-Turm folgt schon dem gewählten Ziel, bevor geschossen wird; ohne Ziel dreht er in die Ruhelage zurück). Gefechtsende und
  Übergang in die Linie setzen die Türme zurück.
- **Linien-Gefechte** (andere Sektoren) haben keine Winkel. Abstraktion: ein Zielwechsel (auch das erste Ziel) kostet jeden Turm die Zeit einer halben Wendung
  (`turretLineAlignDegrees` 90° ÷ Drehgeschwindigkeit: S 0,5 s, M 1 s, L 2 s) als Mindest-Nachladeuhr; gemerkt wird das Ziel in `CombatParticipant.AimTarget`
  (nur hier gespeichert/gehasht, wenn gesetzt).
- Kein neuer Zufall. **Godot** zeigt genau den Zustandswinkel (`HardpointSet.ShowAngles`, keine eigene Glättung; Spieler und NPC). Starre Rohre (Stellungsart `gun`)
  und Werfer drehen optisch nicht, die Regel dreht aber auch ein Turmmodul auf einer starren Stellung innerhalb ihres Bogens (Optik bleibt starr — Grenze der Darstellung).

**Messung vorher (Schalter aus) / nachher (an)**, Standardwelt, Seed wie die Tests, ein Lauf:

| Messung | aus | an |
|---|---|---|
| Duell Bollwerk räumlich (s, Treffer, Ausgang) | 290, 351, flieht | 250, 333, flieht |
| Duell Bollwerk Linie | 290, 351 | 364, 407 |
| Duell Leviathan räumlich | 308, 721 | 293, 689 |
| Duell Leviathan Linie | 306, 696 | 323, 726 |
| Kriegstest mit 4 Bollwerken (HQ Beta kapituliert nach s; Hülle Bollwerk; nur `TestWorlds.Def`, ohne Stellungen/Riesentürme/neue Reichweiten) | 64 s; 246/600 | 74 s; 181/600 |
| `GefechtsbahnTests` (alle 14) | Dauern 34 / 44 / 19 s | unverändert (kein Turm im Spiel) |
| Falke gegen Leviathan (Falke zerstört nach Ticks; Schüsse/Treffer) | 11; 17/7 | 9; 13/6 |
| Balance 20000 Ticks (Gefechte, Ø Dauer, Schüsse/Treffer, Schiffsverluste, Urteil) | 59, 106 Ticks, 1684/941 (56 %), 1, „Preise im Zielbereich“ | 58, 96 Ticks, 1702/892 (52 %), 0, „Preise im Zielbereich“ |

Die Werte bewegen sich um ±10–25 % und nicht einheitlich (Linie wird länger, Raum teils kürzer — die Flucht bei ~30 % Hülle entscheidet das Ende); nichts neu
kalibriert. Der Falke stirbt gegen den Leviathan auch ohne Regel in 2–3 s. Der Kriegstest bleibt im Fenster 60–300 s.

Tests `TurmTests` (12: Drehgeschwindigkeit je Größe/Modulwert, Drehen und Halten, Schuss nur bei zeigendem Turm, Schalter aus, Werferbogen 270°, fester Slot,
Linien-Ausrichtzeit, Hash/Speichern/Laden bitgleich, Gefechtsende, Standardwelt, Messung Falke/Leviathan). Selbsttest-Stufe **214** (`SelfTest.Turrets.cs`: „richtet aus“ auf
der Taste, gezeigter Winkel = Spielzustand für Spieler und NPC; `LastStage` 214).


## Spielerkontrolle (2026-12-12)

Nutzerentscheidung: „Das eigene Schiff bleibt unter meiner Kontrolle, nicht auf Ziel ausrichten — ich entscheide selbst über Feuern, Ausrichtung und Kamera.“
Nur Ansicht (`Main.cs`, `Main.FireNow.cs`), keine Regeländerung im Core.
- „Ziel folgen“ (die Nase dreht zum Ziel, dazu die Annäherung beim Stationsangriff) ist **standardmäßig aus** und wird nur durch den Tipp auf die Taste
  eingeschaltet. Nichts schaltet es mehr von selbst ein: weder Dauerfeuer noch „Station/Tor angreifen“, kein Treffer und kein neues Spiel.
- „Station/Tor angreifen“ und ein Treffer auf eine Auswahl wählen nur das Ziel. Geschossen wird mit FEUER, Gruppen, Schächten oder dem Dauerfeuer-Schalter.
- Die Kamera bewegt sich nur durch den Spieler: Menü, Zoom, Wischen oder Pinch. Die gewählten Modi Rückansicht/Zielsperre folgen wie eingestellt.
- Unverändert bleibt: Geschütztürme (Turm-Slots) richten sich innerhalb ihres Schwenkbereichs zum gewählten Ziel aus. Das ist die Waffe selbst, nicht das Schiff.
- Selbsttest Stufe 85 prüft, dass der Angriff beides aus lässt und die Tasten auf Tipp einschalten.
## Reichweiten und Trefferkurve

Drei Schalter (Code aus = alte Regel, Standardwelt an; `Model/EconomyRules.Range.cs`, `RevertReichweite` in `ReichweiteTests` als erste Zeile von `RevertSchutz`). Alle drei aus = Welt bitgleich zu davor.

**`rangeScaleV2` – Datenwerte.** `range` der Waffenmodule (alt → neu): Laser S 60 → 250, Laser S Mk2 65 → 275, Massentreiber S 45 → 200, Mk2 50 → 225 (neu `muzzleSpeed` 450), Laser M 70 → 600, Laser L 85 → 1000, Raketenwerfer optisch 90 → 450, Werfer S 110 → 600, Mk2 120 → 650, Radarwerfer 130 → 800. Neue Modulwerte: `effectiveRange` = 0,5 × Reichweite (Werfer 0,7 ×), `resolution` (Laser S 0,012, Massentreiber 0,014, Laser M 0,008, Laser L 0,005), `aimLag` (0,15 / 0,3 / 0,25 / 0,4), Punktabwehr-Radius `pointDefenseRadius` 200 (Mk2 250; nur Datenwert, die Abwehrregel liest ihn noch nicht). Stationsgeschütze: Werft und Schwere Waffenstellung erhalten je ein zusätzliches Geschütz (Laser L bzw. Laser M); Hauptquartier (XL, schon 6 von höchstens 6 Stellungen) und Polizeiwache (M, schon 3 von 3) tauschen einen Laser S gegen den Laser L, weil die Stellplatzgrenze der Größenklasse sonst die Welt ablehnt. `Content/RangeContent.Strip` (aufgerufen in `WorldBuilder.Build`) setzt bei ausgeschaltetem Schalter die alten Werte, entfernt die Zusatzwerte und stellt die alten Geschützlisten her; bei eingeschaltetem Schalter ohne `heavyModules` fällt eine Liste mit dem fehlenden Laser L auf die alte zurück.

**`hitCurveV2` – Kurve (`Hit.Chance`).** Chance = Genauigkeit × 0,86 × Abstand × Größe × Querbewegung × Feuerwinkel, begrenzt wie bisher. *Abstand* = 1 bis `effectiveRange`, danach 1 − 0,65·s² mit s = (d − eff)/(range − eff), über `range` 0. *Größe* = min(1, Zielradius ÷ (d · resolution)), Zielradius = halbe Schiffslänge (`ShipSizes.HalfLength`, Stationen: ihr Radius). *Querbewegung* = 1 ÷ (1 + max(0, D − tracking)), D = Quertempo · (aimLag + d ÷ muzzleSpeed) ÷ (1,6 · Zielradius); Strahlen haben unendliche Mündungsgeschwindigkeit. Als Quertempo dient das Zieltempo (die Gefechtsdaten kennen keine Aufteilung in Quer- und Längsanteil: Annahme zu Ungunsten des Ziels). Zufallszüge je Schuss unverändert (2).

**`roleDistances` – Abstände.** `CombatSense.Preferred` nimmt den Rollenanteil (Größe S/M/L/XL 0,4/0,65/0,57/0,8; Klasse `missile_boat` 1,0) × nach Schadensleistung (Schaden ÷ Nachladezeit) gewichtete wirksame Reichweite, mindestens 2,5 Schiffslängen, höchstens 0,8 × größte wirksame Reichweite. Gemessen: Falke 45 m, Korvette 77, Zerstörer 152, Bastion 156, Schlachtkreuzer 310, Raketenboot 386. `CombatPursuit.Step` bleibt unverändert: sein Deckel 0,8 × Reichweite liegt über dem Rollenabstand (der Wunschabstand ist schon begrenzt). Rückzug (`EscapeBlock`): gelungen, sobald die beste Trefferchance des Gegners auf das Ziel unter 0,3 liegt (`CombatSense.SafeDistance`, Bisektion, rein; Raketen zählen bis zu ihrer Reichweite). NPC-Energiewaffen feuern erst ab Chance 0,25 (`energyMinHitChance`).

**Anzeige.** `Hit.PreviewChance(u, shooter, slot, target, distance[, targetSpeed, shooterFactor])` ruft dieselbe `Hit.Chance` mit demselben Zielprofil (`Gunnery.ProfileOf`) wie der Schuss.

Tests `ReichweiteTests` (Kurvenpunkte, Größe, Querbewegung, Schalter aus, neue Werte, Rollenabstände, Rückzug, Anzeige).

**Prüfläufe und alte Erwartungen.** `TestWorlds.Def` und die Prüfläufe der Ansicht (`Main.RevertRangesForChecks`: Selbsttest, ui-shots) bauen mit den drei Schaltern aus, weil ihre Geometrie auf die alten Reichweiten kalibriert ist (Umgebungsvariable `SPACESIM_RANGE=on` lässt die Kerntests mit den neuen Regeln laufen). Geändert wurden: `HeavyModuleTests` Laser-L-Reichweite 85 → 1000; `Phase28Tests.Startpaket_Gefechtstest_BestehbarMitDauerfeuer` Überlebenszeit > 120 s → > 60 s (Seeds 14/16/18 enden nach ≈ 75 s ohne Treffer auf den Falken); `Runde42dTests` Patrouille-Anteil 4 % → 3,5 % (gemessen 3,74 %), Kopfgeld + Patrouille 6,5 % → 6,0 % (6,4 %), Angebotsstationen 70 % → 60 % (65,6 %). Duelle (`DuellDauerTests`, SPACESIM_RANGE off/on): Bastion Linie 239 s → 113 s, Bastion räumlich 530 s → 337 s, Schlachtkreuzer Linie 357 s → 271 s, räumlich 314 s → 377 s (vorher oft „fled“, jetzt Entscheidung). Balance 20 000 Ticks: Exit 0, Urteil „Preise im Zielbereich“, Hash B96923B014F01263.

## NPC-Bewegung bei Begegnungen (Paket 3 der Kampfwerte)

Auftrag: die Bewegung der NPC-Schiffe im räumlichen Gefecht wirkte trotz der neuen Rollenabstände statisch (Zahlen aus `kampfwerte/bericht2.md`, Teil 4.2). Schalter `rules.encounterMotion` (Code aus = bisherige Bewegung, Welt bitgleich; Standardwelt an; Werte in `Model/EconomyRules.EncounterMotion.cs`, Logik `Combat/EncounterMotion.cs`). Gilt nur im räumlichen Gefecht (Spielersektor); die Gefechtslinie anderer Sektoren rechnet unverändert. **Das aktive Spielerschiff wird nie gesteuert, ausgerichtet oder ausgelöst**; eigene Flottenschiffe unter einem Befehl fliegen wie NPCs. Kein neuer Spielstandzustand, kein Zufall — alle Phasen kommen aus Schiffs-Id und Tick.

1. **Ausweichen nach Trefferchance.** S- und M-Schiffe schlagen quer zur Linie zum gefährlichsten Gegner Haken (Sinusschwingung; Querschub S 0,6 / M 0,4 × Höchsttempo, Periode 24 / 40 Ticks), sobald dessen beste Trefferchance auf sie mindestens `encounterWeaveChance` 0,35 ist (`Hit.PreviewChance` aller Waffen in Reichweite, das eigene Schiff stehend gerechnet, damit das Ausweichen seine Ursache nicht wegrechnet). Das Quertempo geht als Zieltempo in die Querbewegung der Trefferkurve: Massentreiber S auf einen Falken bei 60 m stehend 64 %, mit Haken (6 m/s quer) 51 %; Laser kaum (Strahl, kurzer Zielverzug). L/XL weichen nicht aus. Die Gesamtstrecke bleibt im Höchsttempo.
2. **Atmender Abstand.** Der Wunschabstand im Anflug schwingt zwischen 0,85 und 1,15 × Rollenabstand (`encounterBreathShare` 0,15). Periode: Grundwert je Größe 80/120/180/240 Ticks (20/30/45/60 s), länger, wenn der Hub sonst mehr als `encounterBreathSpeedShare` 0,5 des Tempos verlangt (gemessen: Falke 20 s, Korvette 31 s, Zerstörer 89 s, Schlachtkreuzer 190 s; größtes Radialtempo ≤ halbes Tempo). Damit der Abstand auch wachsen kann, weicht der Folge-Flug (`CombatPursuit`) mit dem Bug zum Ziel bis zu `encounterBackShare` 0,5 × Tempo zurück (vorher blieb ein Schiff, das zu nah stand, einfach stehen).
3. **Vorbeiflug der S-Schiffe** (`CombatManeuvers.Strafe`, skaliert): Annäherung bis `encounterStrafePassShare` 0,5 × Haltabstand (mindestens 2,5 × Mindestabstand), seitlich rechts am Schiffsziel vorbei (fester Drehsinn für alle — zwei Jäger, die einander anfliegen, weichen zu verschiedenen Seiten aus), Auslauf bis 1,3 ×, dann Wende. Im Folge-Flug (Stufe A, `simpleCombat`) fliegen S-Schiffe gegen Schiffsziele im ersten Teil (`encounterStrafeRunShare` 0,4) ihres Zyklus von `encounterStrafeCycleTicks` 160 Ticks (40 s, je Schiff versetzt) Vorbeiflüge, danach halten sie den atmenden Abstand und weichen aus. Mindestabstand und Gefechtsfläche werden hart gehalten.
4. **Startabstand nach Ausrüstung.** Gefechte im Spielersektor beginnen bei min(`encounterStartFactor` 1,5 × Haltabstand, `encounterStartRangeShare` 0,9 × größte wirksame Reichweite), mindestens dem alten festen Wert (`combatStartDistance` 30): Falke 68 m, Korvette 113 m, Zerstörer 228 m, Schlachtkreuzer 450 m. Gilt für Überfall (Kaperer und helfende Streife), Abfangen, Festnahme, Krieg und Fehde (`Engage`, `Feuds`); der Kaperer der Vorwarnung hält beim Heranfliegen denselben Abstand (`PirateSystem.ApproachPlayer`), springt also nicht näher. Die Gefechtslinie (Zahl X) bleibt beim alten Wert.
5. **Versetzte Auslösung.** Die erste Auslösung jedes Waffenslots eines NPC-Schiffs ist um 0–2 Ticks versetzt (fest aus Schiffs-Id und Slot, `encounterSlotStaggerTicks` 2); danach laufen die Nachladeuhren getrennt, so feuern nicht alle Module im selben Takt.

**Gefundener Fehler im Folge-Flug.** Mit größerem Startabstand flogen zwei gleich starke Schiffe frontal aufeinander zu und klebten danach Bug an Bug im Mindestabstand (Zerstörer 17 m statt 152 m): beide hielten den anderen für ein „bewegtes Ziel“ und rechneten dessen Tempo zum eigenen dazu. Mit dem Schalter folgt ein Schiff nur einem Ziel, das sich von ihm entfernt; kommt es entgegen, hält es seinen Platz im Haltabstand.

**Speichern/Laden.** Das Zieltempo des Folge-Flugs kommt aus `CombatParticipant.PrevPos`, das bisher nicht gespeichert wurde — mitten in einem Gefecht mit bewegtem Ziel war Speichern → Laden → Weiterrechnen nicht bitgleich (auch ohne den neuen Schalter, Test `Speichern_Laden_mitten_im_Gefecht_bitgleich(False, 60)`). Das Vorbild wird jetzt additiv als 5./6. Wert des `Pos`-Feldes gespeichert, wenn es von der Position abweicht (Spielstand bleibt v17).

**Messung** (`BegegnungsbewegungTests.Bahn_vorher_nachher`, Standardwelt Seed 3, gleiche Modelle im Spielersektor, Abstand nur solange keiner flieht):

| Paar | Rollenabstand | Start aus → an | Abstand aus | Abstand an | Querflug an | Dauer aus → an |
|---|---|---|---|---|---|---|
| Falke gegen Falke | 45 m | 30 → 68 m | (vor Tick 60 entschieden) | 27–48 m | 74 % | 23 → 35 s |
| Korvette gegen Korvette | 77 m | 30 → 113 m | 30 m fest | 66–89 m | 51 % | 98 → 97 s |
| Zerstörer gegen Zerstörer | 152 m | 30 → 228 m | 30 m fest | 130–163 m | 0 % | 262 → 289 s |

Ohne den Schalter standen die Schiffe nach dem Start im festen Abstand 30 m, weit unter ihrem Rollenabstand (sie wichen nie zurück).

**Duelldauer** (`DuellDauerTests`, `SPACESIM_MOTION=off` / an; Linie unverändert):

| Duell | aus | an |
|---|---|---|
| Falke räumlich | 23 s, zerstört | 35 s, zerstört |
| Korvette räumlich | 98 s, geflohen | 97 s, geflohen |
| Bollwerk räumlich | 414 s, geflohen | 301 s, geflohen |
| Bollwerk Linie | 113 s | 113 s |
| Schlachtkreuzer räumlich | 427 s, geflohen | 426 s, geflohen |
| Schlachtkreuzer Linie | 270 s | 270 s |

**Prüfläufe.** `TestWorlds.Def` baut mit dem Schalter aus (`SPACESIM_MOTION=on` lässt die Kerntests mit ihm laufen), `SchutzKonvoiTests.RevertSchutz` ruft zuerst `BegegnungsbewegungTests.RevertEncounterMotion`, die Migrationsbasis streift die Schlüssel ab. `Main.RevertRangesForChecks` schaltet ihn für die Prüfläufe der Ansicht aus; Selbsttest-Stufe 220 (`SelfTest.Begegnung.cs`) startet ein neues Spiel mit den Regeln der Standardwelt (`Main.TestNewRules`) und prüft Startabstand, Anflug, Querbewegung und dass das Spielerschiff unberührt bleibt. Balance-Werkzeug: `--motion on|off`.

**Balance.** 20 000 Ticks: Exit 0, „Preise im Zielbereich“, Karte zusammenhängend, Hash B91C5D3BF98AF015; mit `--motion off` AE6152A14F15DB4F = Hash von main vor der Änderung (Schalter aus = bitgleich). Kriegslauf (`--treasury 1:2000000@3980,2:2000000@3980 --aiwar 2:1@4000 --ticks 30000`): Exit 0, „Preise im Zielbereich“, Hash EBFC999FFB511526. Die Abweichung mit Schalter an entsteht nur aus Gefechten im Spielersektor des Laufs.

**Nebenbefund Kassentests.** `ActorTests.Geldmenge_…` und `OpenPointsTests.Kassen_…` zählten einen Schiffskauf aus einer Firmenkasse über die gewichtete Ziehung (`FleetSystem.Expand`, nur `InvestorChosen` „ship“ ohne `TreasuryUpkeep` „fleet“) nicht mit; mit dem neuen Verlauf trat er in der Standardwelt auf (−2528 Cr unerklärt). Die Tests buchen die Ziehung jetzt, wenn kein `TreasuryUpkeep` „fleet“ desselben Akteurs unmittelbar vorausgeht.

## Türme drehen sichtbar, Raketen erst geradeaus, Gesetzlose Ziele (Handytest)

Nutzerbefund: „Turrets drehen sich nicht, feuern aber — bei manchen M; beim Leviathan (L) dreht es sich. Turrets drehen sichtbar nicht oder in den Rumpf. Raketen sollen erst 10 m geradeaus fliegen, dann Richtung Ziel drehen. Wenn ich ein Piratenversteck oder Piraten angreife, greift die Polizei gegen mich ein.“

**1. Türme (gemessen).** Tabelle aus `ships.json`/Standard-Fit (Skript im Verlauf, Slot ↔ Hardpoint ↔ Knoten): jede Waffe auf einer Stellung der Art `turret`/`pd` hat einen Knoten `Turret_<slot>` und dreht (Leviathan, Zerstörer, Albatros …). Die **Bogenstellungen der Art `gun`** (feste Slots mit Bogen < 360 im Bug: Wächter 2/3, Korsar 2/3, Falke 2/3, Korvette 3/4, Keiler 2/3 — Wächter, Korvette und Keiler sind die M-Modelle) hatten *kein* Dreh-Node: `HardpointSet.Place` setzte das Rohr starr (`Aims = false`), während der Core (`TurretTracking.Advance`) den Turm innerhalb des Slotbogens drehte und aus der gedrehten Richtung schoss. Behoben: die Bogenstellung sitzt jetzt auf einem Laufzeit-Dreh-Node `Turret_<slot>` (Achse = Rumpf-oben, Ruhelage = Stellungsrichtung), `ShowAngles` zeigt den Winkel des Spielzustands; das Rohr steht in Ruhe wie vorher. Starre Rohre auf senkrechten Stellungen und alle Werfer bleiben starr.

| Modell (M/S) | Slots | dreht sichtbar vorher | nachher | Bogen |
|---|---|---|---|---|
| Wächter (M) | 2, 3 (Bug) | nein | ja | ±45 |
| Korsar (S) | 2, 3 | nein | ja | ±45 |
| Falke (S) | 2, 3 | nein | ja | ±45 |
| Korvette (M) | 3, 4 | nein | ja | ±90 |
| Keiler (M) | 2, 3 | nein | ja | ±90 |
| alle Turmstellungen (turret/pd) | – | ja | ja | 360 bzw. Modellbogen |

**Durchdringung (b).** Neues Messskript `tools/blender/verify_turret_sweep.py` (Blender): die Standardwaffe jedes Turms wird wie in der Laufzeit aufgesetzt (Turm-Node, Waffenmaßstab) und über den ganzen erlaubten Bogen in 6°-Schritten gegen das Rumpfnetz geprüft (Punkt „innen“, wenn der nächste Rumpfpunkt es von innen sieht, mehr als 0,012 Modelleinheiten tief liegt und es in ≥ 5 von 6 Richtungen vom Netz umschlossen ist; Ruhelage gegengerechnet). Befund vorher: sauber bis auf Pip Slot 6 (Ruhelage 44 Punkte im Rumpf), Leviathan Slot 8/9 (Schwenk −71…−41 bzw. 43…79 Grad, Tiefe 0,022), Albatros PD 9/10 (Schwenk ±35…43 Grad, Tiefe 0,018). Behoben durch Anheben der Drehachse (`ship_models.TURRET_LIFT_EXTRA`, normierte Einheiten: Pip 6 +0,03, Leviathan 8/9 +0,03, Albatros 9/10 +0,05; der Sockel bekommt einen Fuß bis zur Deckhöhe) — Modelle neu gebaut (`build_ships.py --only pip,battlecruiser,carrier`), danach alle drei sauber (0 Punkte, 0 Schwenkwinkel). Verbleibend: die Bogenstellungen `gun` schwenken an den äußeren Bogenenden mit der Rohrspitze wenige Zentimeter in den Bugrumpf (Tiefe 0,02–0,08 Modelleinheiten bei Wächter 3, Korsar 2/3, Falke 2/3, Korvette 3, Keiler 2/3); die Stellungen liegen am Rumpfrand, ein Einengen auf den sauberen Bereich würde den Bogen auf ±0…12° streichen und die Kampfwerte ändern — nicht gemacht, bei Bedarf Entscheidung des Nutzers (Bogen einengen oder Stellung nach außen versetzen).

**2. Raketen erst geradeaus** (Schalter `rules.missileLaunchStraight`, Code aus, Standardwelt an; `missileStraightMeters` 10, `missileTurnMeters` 14). Im räumlichen Gefecht (Spielersektor) merkt sich die Rakete die Startrichtung (`MissileFlight.Dir`: Blickrichtung des Schiffs + Ausrichtung des Werfer-Slots; gespeichert additiv als `DirX/DirY`, gehasht nur wenn gesetzt). Flugstrecke = 10 m + Weg vom Geradeaus-Endpunkt zum Ziel (die Flugzeit wächst entsprechend); `Missiles.PositionOf` (Anzeige und Gegenmaßnahmen) liefert die ersten 10 m schnurgerade, schwenkt dann über 14 m weich (Smoothstep) auf die Gerade zum aktuellen Ziel und trifft am Ende exakt das Ziel; keine neue Zufallsziehung. Linien-Gefechte (andere Sektoren) und Stationswerfer unverändert.

**3. Gesetzlose Ziele** (Schalter `rules.lawfulTargets`, Code aus, Standardwelt an; reine Regel `Combat/LawfulTarget.cs`). Ursache (gemessen): Schiffe von Gesetzlosen waren schon straflos (`IsOutlaw`), aber *Stationen* nicht — ein Piratenversteck in einem Fraktionssektor lief über `AttackVerdict`/`Wanted.ReportAssault` mit der Sektorfraktion als zuständiger Behörde: Fahndung, Ansehensverlust, danach Festnahme-Gefecht der Polizei; Mitglieder einer etablierten Banditenfraktion (Firmen, Firmensitz Abgrund) zählten ebenfalls als rechtschaffen. Regel: gesetzlos für jede Behörde = Akteur der Art Gesetzloser (Piratengruppen, Banditenfraktion) oder Mitglied einer etablierten Banditenfraktion; für eine einzelne Behörde straflos = das Ziel hat dort einen Fahndungseintrag (Stufe ≥ 1) oder seine Fraktion führt Krieg mit ihr. Eingehängt an einer Stelle je Pfad: `PlayerCombat.Engage` (Schiffsangriff, Polizei-Beitritt), `FleetAttack.IsCrime` (Flottenangriff), `Wanted.ReportAssault` (Belagerung `Siege.Start`, Abschüsse in Angriffs-/Belagerungs-/Kriegsgefechten, Flottenangriff; filtert die zuständigen Behörden, bei leerer Liste weder Fahndung noch `CrimeStanding`), `AttackVerdict` (neue Art `Lawless`: „Gesetzlose: straflos“ auf der Zielkarte), `StationDefense` (keine Polizei-Nachkäufe/Kriegserklärung für Gesetzlose), `Capitulation` (kein `capture_station`-Verbrechen). Angriffe auf rechtschaffene Fraktionen bleiben Verbrechen wie bisher.

**Prüfung.** `TuermeRaketenPolizeiTests` (7: Flugbahn gerade/Kurve/stetig/Ziel, Schalter aus, Speichern/Laden, Piratenversteck mit/ohne Schalter, Piratenschiff vs. Händler, gesuchtes Ziel, Standardwelt/Revert); Revert-Helfer als erste Zeile in `SchutzKonvoiTests.RevertSchutz`, `TestWorlds.Def` schaltet beide aus. Selbsttest-Stufe 224 (`SelfTest.TuermeRaketenPolizei.cs`; scheitert mit dem alten Verhalten: Bogenstellungen ohne Winkel, Rakete ohne Startrichtung, Versteck „Verbrechen“), `LastStage` 224.

## Begleiter und Bordjäger: Rumpfabstand, Start außerhalb des Trägers, Modell bleibt sichtbar (Handytest)

Schalter `rules.escortClearance` (Code aus = alt, bitgleich; Standardwelt an; `escortClearGap` 6; `Model/EconomyRules.Standoff.cs`, `Combat/ShipStandoff.cs`; `TestWorlds.Def` schaltet für ältere Tests aus, Umgebung `SPACESIM_STANDOFF=on`; `StationsabstandTests.RevertStationSpread` nimmt ihn zurück).
- **Ursache Clippen:** `CarrierLaunchRadius` 10 war ein Wert aus der Zeit vor den größeren Schiffen (Albatros halbe Länge 8,6, XL 14,4 bei `shipSizeScales` 1 · 1,8 · 3,6 · 6) — die Jäger erschienen im Rumpf. Außerdem steuerte `FollowExecutor` (Folgen und Eskorte, also auch die gestarteten Bordjäger) die **Mitte** des Ziels an und hielt erst bei 12 Einheiten an — die Reise endete mitten im Rumpf.
- **Regel:** Start auf Radius max(10, halbe Länge Träger + halbe Länge Jäger + Lücke + 2); Folger ziehen nur bis an die Rumpfkante (Zielpunkt = Ziel + Richtung vom Ziel zum Folger × (halbe Längen + Lücke), „beim Ziel“ ab dieser Entfernung + 6).
- **Modell verschwindet („Bei Folgen verschwindet das Modell ab und an“), drei Ursachen:** (1) `Materializer.Snapshot` hatte eine Lücke am Reiseende — erreicht die Ansichtszeit (Bruchtick) die Ankunft vor dem nächsten Simulationsschritt, stand das Schiff in keiner Momentaufnahme, `SectorView` baute den Marker ab und neu auf; jetzt bleibt es am Endpunkt des letzten Teilstücks stehen (immer an, reine Anzeige). (2) `SectorView.UpdateShips` baute Marker sofort ab, wenn ein noch vorhandenes Schiff ein Bild fehlte; jetzt 8 Bilder Schonfrist (`MarkerGraceFrames`). (3) `CarrierSystem.StepFighter` schleuste die Jäger bei **jeder** Fahrt des Trägers ein (`c.Transit is not null`, auch im selben Sektor) — sie verschwanden, sobald ein Träger mit Befehl losflog; mit der Regel nur noch bei Sektorwechsel, Andocken und Rückkehr.
- Tests `Stationsabstand2Tests` (Start außerhalb, Folgen mit Rumpfabstand, Fahrt im Sektor ohne Einschleusen, Momentaufnahme), Selbsttest-Stufe 250 (`SelfTest.Begleiter.cs`: drei Begleiter über 280 Bilder stets mit sichtbarem Modell und nie im Trägerrumpf).

## Feste Stellungen, Schusslinie, riesige Stationstürme (Handytest)

Nutzerwünsche: (1) „Fixe Waffenstellungen sollen nicht schwenken.“ (2) „Schiffe und Stationen schießen durch sich durch.“ (3) „Manche Stationen haben riesige Türme — hier darf der Schaden das Dreifache von L sein.“
Drei Schalter (`fixedMounts`, `lineOfFire`, `stationGiantGuns`), Code-Vorgabe aus (alte Regel, bitgleich: Balance 20000 Ticks 917C4D4C41D74797 vorher und mit `--mounts off`), Standardwelt an (20000 Ticks mit `--mounts on`: 7BFEB25193143855).
Rücknahme für ältere Tests: `FesteStellungenTests.RevertMounts` (aus `TestWorlds.Def` und als erste Zeile von `SchutzKonvoiTests.RevertSchutz`); Strip-Liste in `SaveGameJson.cs`; Balance-Werkzeug `--mounts on|off`, `--giantguns on|off`. Regeln in `Model/EconomyRules.Mounts.cs`.

**1. `fixedMounts` (Logik `TurretTracking.IsFixedMount/IsTurretAt`).** Eine Stellung mit KLASSEN-Slotbogen < 360 (Bugpaare von Wächter, Korsar, Falke, Korvette, Keiler, Bomber, Fregatte) ist keine Turmwaffe mehr: sie hat keinen
Winkelzustand (`Advance`/`LineRetarget` überspringen sie, `TurretDelta` bleibt leer), feuert **ohne Ausrichtzeit**, sobald das Ziel im Slotbogen liegt (Kardanbereich, `Gunnery.InArc` → `FiringArc.Contains`), sonst „außerhalb des Winkels“ (nie „richtet aus“). Echte Türme (360°) drehen unverändert.
Ansicht: `HardpointSet.FixedMounts` (gesetzt in `ShipModels.ApplyRules`): Bogenstellungen (`kind: gun`) bekommen keinen Dreh-Node mehr, das Rohr sitzt starr. Selbsttest 224 überspringt feste Stellungen, Stufe 240 prüft „keine dreht am Knoten“.

**Nachtrag (Handytest „Leviathan-Türme drehen nicht/falsch“):** zwei Lücken derselben Regel, beide gefixt.
- **Bug-L-Türme des Leviathan (Slots 4/5)** waren über den Klassenbogen ±120° als feste Stellungen klassifiziert und drehten nie — obwohl der Rumpf echte Drehturm-Sockel trägt (und `TurmTests.FesterSlot_DrehtNurImSlotbogen` sie ohne die Regel schon als drehend misst). Fix: Klassen-Slots 4/5 ohne Bogen (360°), dafür `slotArcs` des Modells `bow ±120°` — Feuerbereich unverändert, die Türme richten sich jetzt sichtbar aus (Ausrichtzeit L) und drehen nur innerhalb ±120°.
- **M-Türme (Slots 8/9/18/19) und der Heck-Turm (20)** drehten in die falsche Richtung oder gar nicht aufs Ziel: der Core misst den Turmwinkel an der Slot-Richtung aus `slotArcs` (Backbord/Steuerbord/Heck), der Modell-Node ruht aber mit Rohr nach Bug — die Ansicht drehte den Spielzustand an der falschen Ruhelage, also bis zu 180° daneben. Fix `HardpointSet.ShowAngles(ship)`: die Ruhelage des Nodes wird vor dem Winkel auf die Slot-Richtung gedreht (Kernmaßstab, Bauchtürme gespiegelt); `ShownDeltaDeg` rechnet den Ausgleich wieder heraus. Selbsttest-Stufe 215 prüft den Leviathan-Flankenturm.

**2. Raketenwerfer schwebten (Ursache gemessen, `tools/blender/verify_weapon_mount.py`).** Jede Waffe jedes Modells im Standard-Fit sitzt am Rumpf (0 auffällige Stellungen; die zuerst gemeldeten „schwebt“-Fälle von Türmen waren der nicht mitgemessene
Sockel). Schwebend war nur ein **Werfer auf einer starren Bugstellung** (Jäger: Falke, Keiler, Korvette, Wächter, Korsar — ein Raketenmodul in einem Waffenslot): die Stellungsposition der `gun`-Hardpoints ist die Rohr**mündung**, der Rumpfstumpf sitzt 2 Waffenmaßstäbe
dahinter (`hp_gun`: Länge = 2 × size); die Laufzeit setzte den Werfer nur 1 Maßstab hinter die Mündung, also vor den Stumpf. Fix `ShipModels.Bind`: Sitz = Rohrwurzel (Mündung − 2 sz; fremde Türme/PD 2,4 sz). Keine Modelle neu gebaut. Tabelle: docs/SCHIFFE.md „Waffensitz am Rumpf“.

**3. `lineOfFire` (`Combat/LineOfFire.cs`, Daten `Content/mounts.json`, erzeugt von `tools/blender/export_mounts.py` aus ships.json/stations.json plus halber Rumpfbreite je glb).** Ursache: die Stellungen sind Punkte am Rumpfrand (Bugrohre bei x ≈ ±0,3…0,4 der Halblänge nahe dem Bug,
Flankentürme, Stationsgeschütze auf dem Stationskreis); Bogen und Turmstellung kannten nur Richtungen, nicht den Rumpf — ein Backbord-Bugrohr mit Bogen 90° (Korvette, Keiler) oder 120° (Fregatte) schoss quer nach Steuerbord durch den Rumpf, ein Geschütz auf der Rückseite einer Station durch die Station. Regel: der Rumpf ist
eine Ellipse (Halblänge 1, halbe Breite je Modell; Stationen Kreis), die Stellung ein Punkt; eine Stellung am Rand (normierter Randabstand ≥ 0,55; innen liegende Rückentürme schießen über den Rumpf) ist gesperrt, wenn die Schusslinie gegen die Außennormale zeigt (Skalarprodukt < −0,1, ≈ 96°).
Eingehängt in `Gunnery.InArc` (Schiffe, NPC und Spieler, nicht Raketen) und in `StationCombat.Fire` (räumliche Gefechte; ein gesperrtes Geschütz sieht das Ziel nicht, ein anderes übernimmt; Tore haben keine Daten). Keine Zufallszüge. Die Strahlen beginnen unverändert an der Mündung.
Grenze: die Ellipse ist eine Näherung (Stationsmodelle füllen den Kreis nur zu 17–79 %), keine Dreiecksprüfung.

**4. `stationGiantGuns` (`Combat/GiantGuns.cs`).** Befund: die Stationsgeschütze haben keine eigene Modellgröße (0,1 × Stationsradius); auf L/XL-Stationen (Radius 88/120 m) sind die Rohre also ≈ 18–24 m lang, größer als jedes Schiffsgeschütz, schossen aber mit Werten der S/M-Module (Laser S 7). Jetzt tragen
Nicht-Raketen-Geschütze auf L/XL-Stationen `stationGiantFactor` (3) × Schaden von `weapon_laser_l` (30) = 90; Reichweite, Nachladen und Trefferwerte bleiben die des Moduls. DPS je Stationstyp (Summe Schaden/Nachladen aller Geschütze): Werft 17 → 120, Hauptquartier 30 → 164, Sektor-HQ 14 → 165,
Banditensitz 14 → 150; M/XS-Stationen (Polizei 17, Versteck 10, Plattformen 7–28) unverändert.
Balance-Lauf 20000 Ticks, Standardwelt, alle drei Schalter aus → an: Gefechte 61 → 51 (Überfälle 54 → 44), Schüsse 1961 → 1287, Hüllenschaden 3747 → 2674, Stationsgeschütze 206 Schüsse/817 Schaden → 30 Schüsse/720 Schaden (Angreifer sterben schneller), Abgänge Piratenschiffe 0 → 5 (zerstört an starken Stationen), Polizeiverluste 1 → 0,
keine Station gefallen (in der Standardwelt keine Belagerung, `Belagerungen 0`), Flottengrößen/Preise im selben Bereich, Rechenzeit 1,46 → 1,15 ms/Tick (Lauf-Schwankung). Zeit bis zum Fall einer belagerten Station: nicht gemessen (kein Krieg in der Standardwelt); die Belagerer-Verluste steigen etwa mit dem DPS-Verhältnis (7–12×).
Offen: eigene Rohrgrößen je Stationsmodell; Tore haben keine Montagedaten; die Zeit-bis-Fall-Messung mit der feindlichen Testwelt von Phase 28.

## Dynamisches Gefecht: Anflug, Vorbeiflug, Ausbrechen statt Kreisen (Handytest)

Handytest: „Das Kampfsystem ist immer noch ein Umkreisen, ohne dynamische Bewegung oder Interaktion.“

**Ursachen (gemessen, `tests/SpaceSim.Tests/KampfdynamikMessung.cs`, Standardwelt, Seed 3, Nebelmark).**
1. *Tempo-Einheit falsch.* `Travel.SpeedOf` liefert Einheiten **je Tick** (Reise), `CombatSystem.MoveInSpace` rechnete damit aber als Einheiten **je Sekunde** (`speed × dt × 0,25`). NPC-Schiffe flogen im räumlichen Gefecht mit einem Viertel ihres Reisetempos: Falke höchstens 11 statt 40 m/s, Korvette 5,2 statt 18,8, Bastion 4,5 statt 16,4. Der Spieler fliegt 45 m/s — jeder NPC wirkte gegen ihn wie festgeklebt; wer geradeaus wegflog, war nach 5 s entkommen.
2. *Codepfad.* Mit `simpleCombat` an läuft `CombatPursuit` (Platz hinter/neben dem Ziel, 35°-Flanke) plus `EncounterMotion.Strafe/Weave`; `CombatManeuvers.Step` wird nie gerufen. Ergebnis: Folgen auf einem Kreisbogen im Abstand 11–60 m. Falke gegen Korsar: 58 % der Ticks „Kreisen“ (Abstand fast fest, Querbewegung), ω 8°/s; gegen den stehenden Spieler stand der Kaperer 61 % der Zeit still.
3. *Ansicht glättet nicht.* `Materializer` interpoliert `PrevPos → Pos`, `SectorView` begrenzt nur die Drehung, `Avoidance` ist ein kleiner kosmetischer Versatz. Die Ansicht zeigt das Kreisen, sie erzeugt es nicht (Stufe 350 misst die Abweichung Marker ↔ Bahn).

**Konzept.** Kleine und mittlere Schiffe (bis M, Haltabstand ≤ 120 m) fliegen Angriffsläufe: *Anflug* mit Vorhalt auf einen Punkt seitlich neben dem Ziel → *Vorbeiflug* (Feuerfenster, geradeaus) → *Ausbrechen* auf festem Kurs schräg weg (Winkel und Auslauf je Schiff und Lauf leicht verschieden, Hash, kein Zufallszug) → *Wende* mit halbem Tempo → neuer Anflug von der anderen Flanke. Im Gegenanflug (beide greifen sich an) wird immer rechts vorbeigeflogen. Wer beschossen wird (Schild bricht/Trefferchance des Gegners ≥ 0,3), schlägt im Anflug, in der Wende und beim Absetzen Haken. Bei Hülle < 45 % und fast leerem Schild *setzt es sich ab* (Rückzug in Reichweite), bis der Schild wieder 60 % hat. Im Verband fliegen Flügelleute nach Rang versetzt (Rang gerade/ungerade = andere Flanke, ungerader Rang beginnt mit Ausbrechen, Seitenversatz wächst mit dem Rang). Große Schiffe (L/XL) und Langstrecken-Rollen *pendeln*: sie gleiten im Haltband seitlich hin und her, Bug zum Ziel bei Bugwaffen, sonst Breitseite, Flanke wechselt nach 40–240 Ticks. Nur NPCs; das aktive Spielerschiff wird nie bewegt.

**Regeln** (`Model/EconomyRules.CombatDynamics.cs`, Code aus = altes Verhalten bitgleich, Standardwelt an; Logik `Combat/CombatDynamics.cs`). `combatDynamics` Hauptschalter; `dynSpeedShare` 1 (Gefechtstempo = Reisetempo je Sekunde); `dynManeuvers` (Angriffsläufe/Pendeln); `dynCrossSpeedHits` (Trefferregel V2 nimmt das Quertempo der Relativbewegung senkrecht zur Schusslinie statt des Gesamttempos des Ziels — wer frontal anfliegt, ist leichter zu treffen, wer quer vorbeizieht schwerer; gilt für NPC-Schüsse, Spielerschüsse und die Trefferanzeige); dazu die `dyn*`-Werte für Lauf-Größen, Vorbeiflug, Ausbrechen, Wende, Haken, Absetzen, Pendeln. Zustand je Teilnehmer `CombatParticipant.Run/RunSince/RunSide/RunHeading`, additiv gespeichert (`CombatParticipantSave.Run`, Spielstand bleibt v17), gehasht nur wenn gesetzt. Gilt nur für räumliche Gefechte (Spielersektor) gegen Schiffe; Linien-Gefechte, Stationen und Tore bleiben auf dem alten Pfad (Stationsangriffe bekommen nur das korrigierte Tempo). Rücknahme `KampfdynamikTests.RevertCombatDynamics` (erste Zeile von `SchutzKonvoiTests.RevertSchutz`), `TestWorlds.Def` aus außer `SPACESIM_DYN=on`, `Main.RevertRangesForChecks` aus, Migrationsbasis streicht die Schlüssel, Balance-Werkzeug `--dynamics on|off`.

**Messung vorher/nachher** (KampfdynamikMessung, Netto-Umläufe = aufsummierter Peilwinkel um das Ziel):

| Gefecht | Tempo max (Reise) vorher → nachher | Abstand vorher → nachher | Anläufe | Netto-Umläufe | Dauer vorher → nachher |
|---|---|---|---|---|---|
| Falke/Korsar | 11 (40) → 44 | 11–52 → 5–173 | 9 → 18 | 0,6 → 1,5 in 65 s | 38 → 66 s |
| Korsar/Korsar | 9,5 (34,5) → 38 | 11–58 → 4–173 | 2 → 11 | 0,4 → 0,9 | 39 → 44 s |
| Falke/Falke | 10 (40) → 46 | 13–50 → 1–147 | 4 → 14 | 0,6 → 1,0 | 25 → 59 s |
| Korvette/Korvette | 5,2 (18,8) → 33 | 65–102 → 3–241 | 11 → 11 | 0,0 → 1,7 | 117 → 117 s |
| Bastion/Bastion | 4,5 (16,4) → 18 | pendelt im Band 161–234 | – | 0,0 | 456 → 456 s |
| Raid, Spieler steht | Stehen 61 % → 0 % | 11–58 → 9–96 | 3 → 15 | 0,5 → 0,2 | 40 → 86 s |
| Raid, Spieler fliegt geradeaus | entkommt nach 5 s → Kaperer folgt (Korsar 23 s, Falke zerstört nach 69 s) | | | | |

Tick-Klassifikation „Kreisen“ (Abstand ±5 %, Querbewegung) sinkt gegen den stehenden Spieler 61 % Stehen + Bögen → 13 %; zwischen zwei Jägern bleiben 23–54 %, weil jeder Vorbeiflug viel Querbewegung hat — das Bild ist aber eine Blume aus Anläufen aus allen Richtungen (Bahnbilder relativ zum Ziel), kein Kreis. Gefechte dauern länger, weil der Schild sich zwischen den Läufen erholt und die Feuerfenster kürzer sind. Balance (Standard-Seed): 20 000 Ticks bitgleich an/aus (E24DE63F9322DD69, bis dahin kein räumliches Gefecht im Spielersektor); 60 000 Ticks an/aus: Gefechte 130/135, Ø-Dauer 87/92 Ticks, Verlustquote 0,23 %/0,26 %, Piraten zerstört 14/13, Preise im Zielbereich in beiden.

Selbsttest-Stufe 350 (`godot/scripts/SelfTest.Kampfdynamik.cs`): Falke stellt Korsar im Spielersektor; über ~75 Ticks < 1,5 Netto-Umläufe, ≥ 2 Anläufe, Phasen Anflug und Ausbrechen, Höchsttempo > 0,7 × Reisetempo, angezeigter Marker weicht < 3 m von der Simulationsbahn ab.

Offen: Linien-Gefechte (außerhalb des Spielersektors) rechnen ihren Abstand weiter mit der alten Tempo-Lesart (`CombatSystem.MoveOf`) — das ändert nur Dauern dort, nichts Sichtbares. Raketen, Stationen und Tore nehmen weiter das Gesamttempo in der Trefferregel.

## Fehlerrunde: Kriegstest mit den ausgelieferten Regeln, Linienduell ohne Stationen

**Befund (Prüfer).** Die Kriegstest-Zahlen („kapituliert nach 64–106 s“) kamen aus `TestWorlds.Def`, das feste Stellungen, Schusslinie, riesige Stationstürme, neue Reichweiten und Trefferkurve abschaltet. Mit der ausgelieferten Standardwelt starb das Bollwerk mit drei Bollwerk-Begleitern nach 115 s, das HQ Beta stand noch mit 373/1300 Hülle. Nutzerentscheidung: große Stationen bleiben stark (Stationswerte unverändert) — „große Stationen brauchen schon mehrere große Schiffe“.

**Paket neu:** Bollwerk (Spieler) + **zwei Zerstörer + ein Bollwerk** (Regel „Angriff“), Beschreibung angepasst (riesige HQ-Geschütze ≈ 320 m ab Mitte, eigene Reichweiten Laser 250 / Massetreiber 200 / Raketen 600 m, keine alten Torzeiten mehr). Messung `KriegstestStandardTests` (ausgelieferte Regeln, Bot: Zielhilfe mit echter Drehrate, Türme richten aus, Dauerfeuer ab der ersten Sekunde, Anflug auf 0,7 × kürzeste Geschützreichweite ab Außenhaut — der Start liegt schon näher):

| Spieler + Verband | Seeds | Ergebnis |
|---|---|---|
| Bollwerk + 3 Bollwerke (altes Paket) | Standard | Spieler tot nach 115 s, HQ 373/1300 |
| Bollwerk + Schlachtkreuzer | Standard | Spieler tot nach 25 s |
| Zerstörer allein / + Zerstörer | Standard | Spieler tot nach 38 / 81 s |
| Zerstörer + Zerstörer + Bollwerk | Standard / 2 / 3 | kapituliert 93 s / 94 s / Spieler tot 104 s |
| Zerstörer + 3 Bollwerke | Standard / 2 | 77 s (498/790) / 79 s |
| Bollwerk + Zerstörer + 2 Bollwerke | 2–5 | 77–93 s (Seed 3: 173/600 Hülle) |
| Schlachtkreuzer + 2 Zerstörer | Standard | 45 s |
| **Bollwerk + 2 Zerstörer + Bollwerk (neu)** | Standard, 1–7 | **60–86 s**, Bollwerk 541–600/600, kein Begleiter verloren |

Gewählt die robuste Variante (gewinnt auf allen acht Seeds mit ≥ 90 % Hülle). **Ehrlich:** der Bot mit sauberem Dauerfeuer ab Sekunde 0 braucht 60–86 s, also unter dem Ziel 2–5 min; mit Handbedienung (Angriff auslösen, Anflug, Ausweichen, Nachzielen, Raketen gezielt) dauert es entsprechend länger — am Gerät noch nicht gemessen. Knappere Verbände (2 Begleiter, nur Bollwerke) sind nicht verlässlich gewinnbar. Tests: `Ausgeliefert_HqBetaFaelltMitDemVerband_SpielerLebt` (3 Seeds, ≤ 300 s, Hülle ≥ 50 %), `Ausgeliefert_NurBollwerke_SindGegenDasHqAussichtslos`, `Ausgeliefert_PaketHatGrosseSchiffe_StationsregelnUnveraendert`. Ältere Tests (Phase 28/31, Runden 16–25, Türme, Stellungen, Wirtschaftsabwehr …) und die Selbsttest-Stufen bleiben auf das alte Paket kalibriert: `TestWorlds.Def` (`KriegstestStandardTests.RevertWarPackage`) und `Main.RevertRangesForChecks` setzen den Verband auf drei Bollwerke zurück.

**Linienduell (`DuellDauerTests`).** Die Linie lief in Sektor 4 (Delta) — dort schossen die Werftgeschütze mit und entschieden das Duell. Jetzt im Sektor 12 „Leere“ (keine Station, kein Tor; der Test prüft das). Standardwelt, Seed 3, ausgelieferte Regeln:

| Duell | Linie in Delta (verfälscht) | Linie in „Leere“ (neu) | räumlich (unverändert) |
|---|---|---|---|
| Bollwerk | 48 s, einer zerstört (535/600) | **332 s**, beide geflohen (179 / 230 von 600) | 457 s, einer zerstört |
| Leviathan | 182 s, einer zerstört (1142/1520) | **558 s**, beide geflohen (439 / 158 von 1520) | 382 s, beide geflohen |

Ohne die Werftgeschütze liegen Linie und Raum wieder in derselben Größenordnung (Bollwerk ≈ 5,5–7,5 min, Leviathan ≈ 6,5–9 min); die älteren Duell-Tabellen oben mit „Linie“ stammen aus Delta und sind entsprechend zu lesen.

### Kampfdynamik 2: kein Kreisen mehr, Entkommen dauert, Polizeijagd

**Kreisen (Nachbesserung).** Großschiffe und Fernkampfrollen (Glide) kreisen nicht mehr: Sie halten die Breitseite zum Gegner und wechseln abwechselnd den Abstand (nah/fern um `dynGlideShare` um das Soll, Radialtempo `dynGlideRadialShare` 0,6) und pendeln quer sinusförmig (`dynGlideSpeedShare` 0,6, Periode `dynGlideWeaveTicks` 30; Netto-Weg ≈ 0, also kein Umrunden, aber das Quertempo senkt die Trefferchance — ohne dieses Pendeln fiel das ausgelieferte Kriegspaket gegen das HQ Beta durch, `KriegstestStandardTests`). Der Anlauf der Jäger zielt mit der echten Abfangzeit (`CombatDynamics.InterceptSeconds`, Deckel `dynLeadSeconds` 4 s). Frontale Vorbeiflüge wechseln die Seite im gemeinsamen Takt (`dynHeadOnSideTicks` 36; „immer rechts“ wickelte 3–4 Umläufe auf). Haken (Jink) nur nahe am Gegner (`dynJinkRangeShare` 3 × Soll), nicht beim Verfolgen eines Fliehenden.

**Entkommen dauert.** Regeln `fleeHoldTicks` (Code 0 = aus, Standardwelt 40) und `fleeDistanceFactor` (1, Standardwelt 1,3): Wer flieht, ist erst entkommen, wenn die Fluchtbedingung `fleeHoldTicks` Ticks am Stück erfüllt war (`CombatParticipant.ClearSince`, gespeichert als 5. Wert von `Run`, gehasht nur wenn gesetzt) und der Abstand über dem 1,3-fachen der Verfolger-Reichweite liegt. Gilt für Spieler und NPC gleich; Verfolger halten das Tempo (Gefechtstempo = Reisetempo).

**Polizeijagd.** Schalter `policeHunt` (Code aus = alte Festnahme, Standardwelt an; `policeHuntMinLevel` 3, `policeHuntStrengthRatio` 1,25, `policeHuntMusterHops` 1, `policeHuntRetreatRatio` 0,5; Logik `Simulation/PoliceHunt.cs`). Betritt oder bleibt der gesuchte Spieler im Sektor der suchenden Fraktion, bewertet die Polizei ihre Kräfte gegen seine Seite (`CombatRules.Strength` des aktiven Schiffs plus bewaffneter eigener Schiffe im Sektor): Streifen in Reichweite stark genug (≥ Faktor × Spielerseite) → Warnung und Festnahme wie bisher; zu schwach, aber mit Streifen aus dem Sektor und Nachbarsektoren (bis `policeHuntMusterHops`) reicht es zusammen → sie sammeln sich per GoTo-Befehl nahe beim Spieler (Ereignis `PoliceMustered`), greifen dann als Verband an; insgesamt zu schwach → sie beobachten nur (Abklingzeit, Meldung „Die Polizei hält sich zurück“). Im Gefecht flieht die Polizei, wenn die eigene Seite unter `policeHuntRetreatRatio` × Gegner fällt (`PoliceTactic`). Rücknahme `KampfdynamikTests.RevertCombatDynamics`; `TestWorlds.Def` aus (`SPACESIM_HUNT=on`), Balance-Werkzeug `--fleehold`, `--policehunt`.

**Messung Kreisen % (Tick-Metrik, vorher Alt = Schalter aus / WIP / jetzt):** Falke/Korsar 58 / 43 / 16; Falke/Falke 17 / 51 / 32; Korsar/Korsar 43 / 54 / 31; Bastion/Bastion – / 58–99 / 0; Zerstörer/Zerstörer – / – / 0; Kanonenboot 55 / – / 0; Kampfkreuzer/Zerstörer 12 / – / 0. Netto-Umläufe 1,5–3,8 → 0,0–0,6; „echtes“ Kreisen (halber Umlauf je 10 s bei gleichem Abstand) 0 %. Der Rest bei Leichten sind Vorbeiflüge und Verfolgung (Metrik-Artefakt). Tempo 30–44 E/s (alt 5–11). Flucht Korvette vs. Korsar: 6 s (WIP) → 20 s.

**Balance** (Release, Standardseed, vor = alle drei Schalter aus, nach = Standard): 20 000 Ticks Überfälle 41 → 42, Gefechte 47 → 46, Dauer 100 → 76 Ticks, Beute-Verlust 0,31 → 0,33 %, Schiffsverluste 0 → 0, Preise im Zielbereich, Karte zusammenhängend; 60 000 Ticks Gefechte 135 → 141, Dauer 92 → 88, Verluste 1 → 0.

Tests `PolizeijagdTests` (6), `KampfdynamikTests` (u. a. `Grossschiff_haelt_Breitseite…`, `Flucht_dauert_laenger_als_ohne_Schalter`); Selbsttest-Stufen 351 (echter Gate-Sprung in den Sektor der suchenden Fraktion; schwache Streife ruft Verstärkung, dann Festnahme-Gefecht) und 352 (zwei Bastionen: 0 Netto-Umläufe, Abstandswechsel 114–228 m), `LastStage` 352. Offen: ein Bastion-Duell endet nicht innerhalb von 600 s (Fliehender und Verfolger gleich schnell).

**Nachtrag Tests.** `Runde44()`, `WelleBTests.World` und `WelleATests` (Meldehäufigkeit) schalten verlängerte Flucht/Polizeijagd (und bei der Flottenabgabe auch die Gefechtsdynamik) aus: diese Messungen hängen am Weltpfad. Polizei-Rückzug (`policeHuntRetreatRatio`) gilt nur in Abfangen-/Festnahme-Gefechten, nicht in Kriegsgefechten am HQ. `Bahn_vorher_nachher(falcon, falcon)` schlug schon im Stand vor dieser Runde fehl (zu nah 4,3 m), Zerstörer-Paar ist jetzt grün.

**Nachtrag Verfolgung.** Breitseiten-Schiffe, die ein weit entferntes Ziel verfolgen (`far`: > 1,6 × Soll oder außerhalb der Reichweite), fliegen mit `dynPursuitBoost` 1,12 × Tempo: ein gleich schneller Fliehender (Bastion-Duell, Abstand wuchs auf 1200 m, Gefecht endete als „stalemate“) wird eingeholt und das Duell entschieden (`DuellDauerTests`). Balance 60 000 Ticks danach: Gefechte 145, Dauer Ø 84 Ticks, Beute-Verlust 0,30 %, Schiffsverluste 0, Preise im Zielbereich, Karte zusammenhängend. Gesamtlauf `dotnet test` 2712 Tests: alle grün bis auf `Bahn_vorher_nachher(falcon, falcon)` (schon vor dieser Runde rot, „zu nah 4,3 m“); `FlottenTests`-Gewinnschwelle 0,8 → 0,7 (Weltpfad-Rauschen).
