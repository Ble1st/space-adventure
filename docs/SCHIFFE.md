# Schiffe: Klassen, Modelle, Multirole (Planung)

**Status: reine Planung, nichts davon ist umgesetzt.** Heute gibt es ein Standardschiff mit einer festen `ShipRole` (Trader, Miner, Fighter, Player), Fracht 100 und Hülle 100 (`Ship.MaxHull` ist eine Konstante). Neue Schiffe entstehen über den Bausatz `ship_kit` (`FleetSystem.Expand`). Siehe auch [ROADMAP.md](ROADMAP.md) und CLAUDE.md ("Planned: ship building").

## 1. Zwei Ebenen: Klasse und Modell

- **Klasse** (`ShipClass`): Rolle und Größenstufe, zum Beispiel "Leichter Frachter". Sie bestimmt Slots, Bausatzstufe und Materialien.
- **Modell** (`ShipModel`): das konkrete kaufbare Schiff innerhalb einer Klasse. Es bestimmt Werte (Fracht, Hülle, Tempo, Preis) und kann ein Spezialmaterial verlangen.

Beide stehen in der JSON mit eigenen Schlüsseln. Ein Schiff speichert nur `ModelKey` (plus Module und Aufgabe, siehe Abschnitt 3); die Klasse folgt daraus.

## 2. Klassen und Modelle

Jede Klasse hat auch einen **Liegegebührsatz** für fremde Stationen (kleine Klassen wenig, schwere Klassen viel); siehe [UI.md](UI.md).

Alle Zahlen sind Startwerte zum Tunen (Fracht / Hülle / Tempo).

| Klasse | Modelle | Zusatzmaterial |
|---|---|---|
| **Skiff** (Einstieg) | *Pip* (30 / 60 / schnell), *Nomad* (50 / 80 / mittel) | keines, leichter Bausatz |
| **Kurier** | *Swift* (20 / 50 / sehr schnell), für wertvolle Waren pro Volumen | Elektronik |
| **Leichter Frachter** | *Mule* (120 / 100 / mittel), *Hauler* (180 / 120 / langsam) | Hüllenplatten |
| **Schwerer Frachter** | *Behemoth* (500 / 250 / langsam) | Hüllenplatten, Titan |
| **Bergbauer leicht** | *Pickaxe* (60 / 100, Laser Stufe 1) | Hüllenplatten |
| **Bergbauer schwer** | *Rockbreaker* (150 / 200, Laser Stufe 2) | Hüllenplatten, Titan, Brennstoffzellen |
| **Tanker** | *Cistern* (viel Kanisterraum, nur Flüssigstoffe, hohe Kapazität) | Stahl, Titan |
| **Bauschiff** | *Foreman* (baut Stationen) | Stahl, Elektronik, Plattierung |
| **Asteroidenbrecher** | *Quarry*, *Rockbreaker II* | Titan, Brennstoffzellen, Hüllenplatten |
| **Korvette** (später) | *Sting*, *Hornet* | `ship_kit_medium`, Platin |
| **Fregatte** (später) | *Warden*, *Lancer* | Platin, Titan |
| **Schlachtschiff** (später) | *Bulwark*, *Warhammer* | Hub-Werft, Kapital-Bausatz |
| **Blockadebrecher** (später) | *Smuggler* | braucht Fraktionssystem |
| **Abwracker** (später) | *Scrapper* | braucht Wracks und Recycling |

### Bausätze und Erzketten

- Der eine `ship_kit` wird in Stufen aufgeteilt: `ship_kit_light`, `ship_kit_medium`, `ship_kit_heavy`, später `ship_kit_capital`. Die Werft stellt sie aus mehr oder anderen Komponenten her.
- Das Zusatzmaterial des Modells verbraucht die Werft beim Kauf aus dem eigenen Lager. So gibt es wenige neue Waren, aber viele Modelle.
- Leichte Schiffe brauchen nur Eisen, Kupfer, Silizium. Titan und Platin sind das Tor zu schweren und Kampfschiffen. Treibstoff bindet die Gas- und Wasserstoffketten an die Flotte (siehe SCHIFFSSLOTS.md, Abschnitt 3).

## 3. Multirole: Fähigkeiten statt fester Rolle

Heute hängt die gesamte KI an `ShipRole`. Neu wird sie in zwei Dinge aufgeteilt:

- **Fähigkeiten (Capabilities)** hängen am Schiff: `Cargo`, `Mining`, `Combat`, `Construction`, `Salvage` (`Research` entfällt: Forschung gehört dem Akteur, nicht dem Schiff; `Jump` und `Stealth` kommen mit den zurückgestellten Modulen). Sie ergeben sich aus Klasse, Modell und eingebauten Modulen.
- **Aufgabe (Job)** ist Zustand: Handeln, Schürfen, Patrouille, Bauen. Die KI wählt sie unter den Aufgaben, die das Schiff kann.

Der Spieler ist ein Schiff ohne KI-Wahl. `ShipRole.Player` entfällt als Fähigkeit; der Spieler wird stattdessen über einen **Steuerer** (`Controller = Player`) erkannt. Das ist nötig, weil heute `TradeActions` und die Ereignisse (`PlayerSold`, `PlayerBought`) und `Materializer` die Rolle `Player` abfragen.

### Slots

Jede Klasse hat feste Slots, ein Modell belegt sie ab Werk, Spieler können sie am Ausrüster ändern.

| Slot | Beispiele | Gibt |
|---|---|---|
| Frachtraum | Standard, Gefahrgut, Flüssigtank | `Cargo` |
| Werkzeug | Mining-Laser I/II, Traktor, Bauausleger, Spaltlaser | `Mining`, `Construction` |
| Waffen | Geschütz, Rakete | `Combat` |
| Antrieb / Kern | Reaktor, Sprungantrieb, Schild | Tempo, Hülle, Leistung |

Die Slotzahl ist der Preis der Vielseitigkeit: Wer wenige Slots hat, muss sich entscheiden. Spezialisten bleiben in ihrer Aufgabe besser, ein Generalist ist nie die beste Wahl für eine Einzelaufgabe, sondern die flexibelste.

### Multirole-Modelle (Beispiele)

| Modell | Klasse | Ab Werk | Charakter |
|---|---|---|---|
| *Prospector* | Skiff | 1 Laser + kleiner Frachtraum | Schürfer, der selbst verkauft; Spieler-Einstieg |
| *Tinker* | Leichter Frachter | Laser + großer Frachtraum + 1 Geschütz | Generalist |
| *Gunrunner* | Kurier | 2 Geschütze + kleiner Frachtraum | Schneller Händler mit Gegenwehr |
| *Salvager* | Mittel | Laser + Traktor + Frachtraum | Bergung von Wracks und Erz |
| *Foreman* | Bauschiff | Bauausleger + Frachtraum + Laser | Bauen und Material holen |

## 4. Schlachtschiffe (Capital-Klasse)

- **Bau nur an der Hub-Werft** (Stationsgröße "Hub", höchstens eine pro Sektor) mit `ship_kit_capital`: Platin, Titan, viel Hüllenplatten.
- **Hoher Unterhalt** (`UpkeepSystem`, Treibstoff; Besatzung ist zurückgestellt, siehe SCHIFFSSLOTS.md, Abschnitt 11). Eine Fraktion kann sich nur wenige leisten; das ist die natürliche Bremse.
- **Viele Slots, wenig Tempo**, etwa 6 Waffen, 2 Werkzeug, 1 Frachtraum.
- **Rolle:** Machtfaktor statt Händler. Es bewacht Sektoren, sichert Gates, eskortiert. Das setzt Fraktionsverhalten (Beziehungen, Krieg, geschlossene Gates) voraus und kommt daher nach diesem System.
- **Modelle:** *Bulwark* (defensiv), *Warhammer* (Angriff). Ein Carrier mit Hangar-Slots würde ich weglassen.

## 5. Brecher: drei Lesarten

**Entschieden: Lesart 1 (Asteroidenbrecher).** Die anderen beiden bleiben als spätere Optionen stehen.

1. **Asteroidenbrecher (empfohlen):** schweres Bergbauschiff, dessen Spaltlaser große Asteroiden in mehrere kleinere zerlegt, die dieselbe Erzmischung tragen. Passt zu `Asteroid.Ore`, `AsteroidClass` und `AsteroidRespawnSystem`. Er verschafft Zugang zu Erz, produziert aber keines.
2. **Blockadebrecher:** gepanzerter Frachter/Kurier, der durch gesperrte Gates (`Gate.Open=false`) oder feindliche Sektoren liefert. Braucht Fraktionskonflikt und Kampf.
3. **Schiffsbrecher / Abwracker:** zerlegt Wracks und aufgegebene Schiffe zu Stahl und Komponenten. Braucht Wracks als neue Entität und die Recycling-Kette (siehe [STATIONEN.md](STATIONEN.md)).

## 6. Auswirkungen auf die Architektur

1. **`ShipRole` ersetzen:** Systeme fragen `ship.Has(Capability.Mining)` statt `ship.Role == Miner`. `MinerSystem`, `TraderSystem`, `FleetSystem` bleiben getrennte Systeme und verwalten nur Schiffe mit der jeweiligen aktuellen Aufgabe.
2. **`JobAssignmentSystem`:** Wählt für ein untätiges Schiff die Aufgabe mit dem höchsten erwarteten Gewinn pro Tick unter seinen Fähigkeiten, mit vorhandenem Scoring (Handelsmarge, `MiningRules.ExpectedOrePerSecond`).
3. **Wechselkosten:** Mindestdauer oder Hysterese für Aufgabenwechsel, sonst flackern die Schiffe und die Wirtschaft kippt.
4. **Flottengrenzen nach Kapazität:** `MaxTraders`/`MaxMiners` zählen heute Schiffe, künftig die aktuell ausgeführten Aufgaben. `FleetSystem` kauft das Modell, das die größte Lücke füllt. Die Klassenwahl läuft über eine Scoring-Regel in der JSON.
5. **Pro-Schiff-Werte:** `MaxHull`, Tempo, Fracht, Laserstufe, Spritverbrauch kommen aus dem Modell.
6. **Save v4:** Schiff speichert `ModelKey`, Module, aktuelle Aufgabe. Alte Schiffe werden nach altem `Role` auf Standardmodelle migriert. `UniverseHash` und DTOs müssen mit.
7. **Kauf:** `BuyShip` nutzt dieselbe Regel für Spieler und NPCs. Bausatz und Zusatzmaterial gehen aus dem Werftlager, die Werft bekommt das Geld. Der Spieler konkurriert um knappe Bausätze.
8. **Ausrüster (`IStationService`):** Slots ändern ist der Dock-Dienst "Ausrüster". Module sind Waren (SCHIFFSSLOTS.md, „Module sind Waren“): Jedes Modul hat eine Ware gleichen Schlüssels, die eine der drei Modulfabriken nach dem `cost`-Rezept herstellt; der Ausrüster verkauft sie aus dem Stationslager und baut sie ein.
9. **NPCs bauen nicht um:** Sie kaufen nur fertige Modelle. Das ist einfacher und besser balancierbar.

## 7. Risiken

- **Balance:** Ein Generalist darf nicht fast so gut schürfen wie ein Spezialist. Die Strafe (weniger Fracht, schwächerer Laser durch geteilte Leistung) muss messbar sein; vor dem KI-Kauf mit `tools/SpaceSim.Balance` prüfen.
- **Herdenverhalten:** Ein einheitlicher Job-Score lässt alle Schiffe gleichzeitig dieselbe Aufgabe wählen. Die Crowd-Penalty der Miner muss auf alle Aufgaben ausgeweitet werden.
- **Umfang:** Der Umbau von `ShipRole` betrifft viele Stellen. Er lohnt sich eher vor dem Kampf als danach.
- **Zählgrenzen:** Ein Behemoth darf nicht viele kleine Schiffe verdrängen, deshalb Kapazität statt Stückzahl zählen.

## 8. Vorgeschlagene Reihenfolge

1. Capabilities und Job trennen, noch ohne neue Schiffe (Verhalten bleibt gleich, Tests unverändert).
2. `ShipClass`/`ShipModel` mit Slots in der JSON, Save v4.
3. Job-Zuteilungssystem, erste Multirole-Modelle (*Prospector*, *Tinker*) und der Asteroidenbrecher als Test für das Slot-Modell.
4. Ausrüster als Dock-Service, `BuyShip` für den Spieler.
5. Später, nach Kampf und Fraktionsverhalten: Fregatten, Schlachtschiffe, Blockadebrecher. In der JSON dürfen sie vorher reserviert werden, die KI baut sie noch nicht. Abwracker mit dem Recycling.

## 9. Startpakete (entschieden)

Der Spieler startet nicht mit einem festen Schiff, sondern wählt ein **Startpaket**. Es ist ein Eintrag in der JSON (`player.startOptions`): Schiffsmodell, Startcredits, optional Startausrüstung und Startsektor. Alle Pakete nutzen dieselben Systeme; nur die Ausgangslage unterscheidet sich.

| Paket | Schiff | Idee |
|---|---|---|
| **Schürfer** | *Prospector* (Skiff mit Laser) | Erz abbauen und selbst verkaufen; wenig Credits, dafür sofort produktiv |
| **Händler** | *Nomad* (Skiff, mehr Fracht) | Etwas mehr Startgeld, kein Laser; lebt von Preisunterschieden |
| **Generalist** | *Tinker* oder *Pip* mit Werkzeug-Slot | Von allem etwas, nichts richtig |
| **Kämpfer** (später) | Korvette | Reserviert, erst mit dem Kampfsystem |
| **Bauer** (später) | *Foreman* | Reserviert, erst mit dem Bauschiffsystem (Abschnitt 10) |

Die Pakete sind austauschbar, weil das Fähigkeitenmodell (Abschnitt 3) die Rolle nicht mehr festlegt: Wer als Schürfer beginnt, kann später Fracht oder Waffen nachrüsten. Das Paket ist in `SaveGame` nicht nötig; nur das Schiff zählt.

## 10. Bauschiff genauer

### Heute
`StationLifecycleSystem` baut eine neue Station, wenn eine Ware knapp ist. Der reichste Teilnehmer (Station oder Schiff) zahlt die Baukosten in **Credits**, und die Station erscheint sofort am Zielort. Es werden keine Materialien verbraucht und kein Schiff gebraucht.

### Ziel
Eine Station entsteht in einem **Bauprojekt** und braucht echte Materialien und ein Schiff, das sie liefert:

1. Das Lifecycle-System entscheidet wie bisher, dass ein Typ an einem Ort fehlt, und legt ein **Bauprojekt** an (`BuildSite`): Typ, Position, Besitzer, noch fehlende Materialien. Es verbraucht noch keine Station.
2. Ein **Bauschiff** (Fähigkeit `Construction`) übernimmt den Auftrag. Es holt Stahl, Hüllenplatten und Elektronik bei Stationen, die sie liefern, und fliegt zur Baustelle.
3. Es liefert Material ab (Event `ConstructionDelivered`). Sind alle Materialien da, erscheint die Station (`StationBuilt`) und der Besitzer zahlt den Credit-Anteil.
4. Die Baustelle ist ein eigenes Objekt im Sektor: Sie hat eine Position, ist ein Hindernis und kann vom Spieler gesehen und beliefert werden. **Spielerbau (entschieden):** Der Spieler bringt Material hin und bekommt den Marktpreis (freier Handel an der Baustelle, ohne Missionssystem), über dieselbe Handelslogik wie an Stationen.

Das Bauschiff ist ein normales Schiff mit der Fähigkeit `Construction`; es nutzt dieselbe Handels-Logik wie Händler, aber sein Ziel ist die Baustelle statt eines Marktes. Es kann nebenbei Fracht transportieren und, mit Laser, selbst Material schürfen (*Foreman*).

### Das Henne-Ei-Problem

Sobald Bau echte Materialien braucht, entstehen Abhängigkeitskreise:

- **Materialkreis:** Eine Stahlhütte braucht Stahl zum Bauen, den nur Stahlhütten herstellen. Fällt die letzte Stahlhütte aus, kann keine neue gebaut werden.
- **Werftkreis:** Ein Bauschiff entsteht aus einem Bausatz der Werft; die Werft braucht Hüllenplatten, die ein Plattierwerk herstellt. Fehlt eine Station in der Kette, gibt es keine Bauschiffe, also keine neuen Stationen und keine Reparatur der Kette.
- **Startwelt:** Alle bestehenden Stationen und die Startflotte sind ohne Bauschiff entstanden. Alte Spielstände haben weder Baustellen noch Bauschiffe.

Die Lösungen sind gestaffelt und sollen zusammen verhindern, dass die Welt in einen Zustand ohne Weg zurück gerät:

1. **Bestandsschutz:** Bestehende Stationen bleiben unverändert. Sie müssen nicht nachträglich "gebaut" worden sein. Das Bauschiffsystem gilt nur für neue Stationen. Die vorhandene Markierung `Essential` verhindert, dass die letzte Station einer kritischen Kette (Stahl, Plattierung, Werft) entfernt wird.
2. **Notbau gegen Deadlock (entschieden):**
   - *Auslöser nach Zustand:* Er greift erst, wenn das Projekt **blockiert** ist (kein erreichbarer Lieferant hat das Material auf Lager oder kein Bauschiff ist erreichbar) und das seit einer Frist anhält. Die Frist verhindert, dass Material, das gerade unterwegs ist, umgangen wird.
   - *Nur Fehlendes ersetzen:* Nur die fehlenden Materialien werden durch Credits ersetzt (Grundpreis × Aufschlag). Die Credits verschwinden (Geldsenke), die Ware entsteht aus dem Nichts; das ist nur im Notfall vertretbar.
   - *Kritikalität:* Stationen kritischer Ketten (Stahl, Plattierung, Werft) lösen den Notbau früher aus als unkritische.
   - *Bremse:* Pro Fraktion läuft höchstens ein Notbau gleichzeitig, mit Abkühlzeit. Das Balance-Tool misst den Anteil des Notbaus an allen Neubauten, er darf nicht zum Normalfall werden.
   - *Werte in `EconomyRules` (JSON):* Aufschlag, Frist, Kritikalitätsfaktor, Abkühlzeit. Startwerte zum Tunen: Aufschlag x2, Frist 2000 Ticks (etwa 8 Minuten Spielzeit bei 4 Ticks/s).
3. **Zyklenfreie Baukosten:** Die Baukosten eines Typs dürfen keine Ware verlangen, die nur dieser Typ herstellt. Ein `ContentTests`-Test prüft den Abhängigkeitsgraphen: Jeder Stationstyp muss aus der Startwelt oder über den Notbau erreichbar sein.
4. **Startbestand an Bauschiffen:** Die Startwelt enthält pro Fraktion mindestens ein Bauschiff, damit die Mechanik von Anfang an läuft und nicht erst nach dem Kauf eines Bausatzes.
5. **Zeitgrenzen für Baustellen:** Ein Projekt ohne Fortschritt verfällt nach einer Frist, die Credits gehen zurück. Bereits gelieferte Materialien **bleiben als Lager an der Baustelle** (entschieden) und können von einem neuen Projekt oder vom Spieler aufgenommen werden. Wird das Bauschiff entfernt, lässt sich das Projekt neu vergeben.
6. **Migration:** Save v4 legt eine leere Baustellenliste an. Bestehende Welten laufen unverändert weiter, bis ein neues Projekt entsteht. Ein Schalter in `EconomyRules` (JSON) erlaubt zunächst den alten Direktbau, bis genug Bauschiffe existieren.

### Architektur
Neu wären das Modell `BuildSite`, ein `ConstructionSystem` (Module "Lifecycle") und die Events `ConstructionStarted/Delivered/Completed/Abandoned`. `StationLifecycleSystem` entscheidet nur noch, **ob** etwas gebaut wird, nicht mehr **wie**. `UniverseHash` und `SaveGame` bekommen die Baustellenliste. Die Balance muss danach mit `tools/SpaceSim.Balance` neu geprüft werden, weil Materialverbrauch die Nachfrage nach Stahl und Hüllenplatten dauerhaft erhöht.

## 11. Asteroidenbrecher (entschieden)

Der Brecher ist ein schweres Bergbauschiff, dessen **Spaltlaser** große Asteroiden in kleinere zerlegt.

- **Spaltregel:** Ein Spaltschuss teilt einen Asteroiden in 2 bis 4 Fragmente mit derselben `ClassKey`. Das Erz wird auf die Fragmente verteilt (ein kleiner Teil geht als Staub verloren, damit Spalten nicht kostenlos Erz erzeugt). Der Radius jedes Fragments folgt wie bisher aus dem Resterz.
- **Laserstärke (entschieden):** Es gibt **keine Härte und keine Sperre**. Ein stärkerer Laser hat eine **bessere Chance auf Ertrag und mehr Erz je Schuss** (Laserstufe geht in `LaserShot.Roll` ein: höhere `ChunkChance`, größere Chunks). So bleibt jeder Fels für jeden Laser abbaubar, und höhere Stufen sind einfach effizienter. Das gilt für den Spieler und die NPC-Miner gleichermaßen.
- **Warum Brecher:** Große Asteroiden sind für wenige Spieler gleichzeitig nutzbar. Der Brecher zerlegt sie, sodass mehrere Miner parallel arbeiten können, und erhöht das nutzbare Erz eines Gürtels.
- **Wirtschaftliche Rolle:** Er erschließt Erz, statt es selbst zu liefern. Spieler und NPCs können ihn zusätzlich als Dienstleistung nutzen (Gürtel "vorbereiten").
- **Beziehung zu bestehenden Systemen:**
  - `ResourceField.TargetAsteroids` und `AsteroidRespawnSystem`: Fragmente erhöhen die Zahl der Asteroiden. Respawn darf erst wieder greifen, wenn die Zahl unter dem Ziel liegt. **Limit pro Gürtel (entschieden):** eine Obergrenze als Vielfaches von `TargetAsteroids` plus eine Mindestgröße der Fragmente (Performance, Hindernisse für `PathPlanner`).
  - `BeltPlacement`: Fragmente werden in der Nähe des Ursprungsfelsens platziert und müssen die Platzregeln einhalten, sonst überlappen sie Hindernisse.
  - Determinismus: Alle Würfe laufen über `Universe.Rng`. Fragment-Ids sind sequenziell und gehören zum Save.
  - Event `AsteroidSplit` für Darstellung und Statistik; die Ansicht zeigt Spaltung nur im Spielersektor.
- **Risiken:** Mehr nutzbares Erz kann die Wirtschaft aus dem Gleichgewicht bringen (Erzpreise fallen, Miner verlieren), ebenso die höhere Ausbeute starker Laser. Balancetest nötig.
- **Modelle:** *Quarry* (reiner Brecher), *Rockbreaker II* (Brecher mit größerem Frachtraum).
- **Spalter nur nah (Handytest, Regel `splitRange`):** der Spaltschuss geht nur auf Nahdistanz — Abstand von der Felsoberfläche ≤ `EconomyRules.SplitRange` (Code-Vorgabe 40 = Laserreichweite, also das alte Verhalten; Standardwelt **12**). Eine Regel für Spieler (`AsteroidSplitter.Fire` → `InSplitRange`, Meldung „zu weit — näher ran“) und NPC-Brecher (`MinerSystem`: Laserbrecher spalten nur, wenn ihr Arbeitspunkt ≤ 12 vom Fels liegt; Kontaktbrecher spalten am Fels, d. h. nach `ApproachRock`). Schalter-Muster: Schlüssel `splitRange` in der Strip-Liste der Migration, `SpalterNahTests.RevertSplitRange` (erste Zeile von `SchutzKonvoiTests.RevertSchutz`), `TestWorlds.Def` setzt 40. Anzeige: der Schacht „Spalter“ zeigt außerhalb „zu weit – näher ran“ (nicht feuerbereit), in Nahdistanz „SPALTEN“.
  **Effekt (nur Ansicht):** das Ereignis `AsteroidSplit` (Spieler und NPC im Spielersektor) startet `Main.StartSplitEffect`: ein heller Strahl vom Bug-Werkzeug zum Fels baut sich in 0,55 s auf (dünner Faden → breiter Strahl, `MiningView.StartSplit/UpdateSplits`), um den Fels glüht der Riss (wachsende, heller werdende Hülle), der Fels bleibt für diese Zeit stehen und seine Fragmente erscheinen erst danach (`SectorView.BeginSplit`, Halte in `SyncAsteroids`); beim Bersten (`AsteroidSplitBurst`) Funkengarbe, graue Staubwolke und Knall (`SfxId.Explosion`; zu Beginn `SfxId.Zap`). Selbsttest-Stufe 270.

**Spalterfolg nach der Sektorgröße 4–11 (gemessen, `SpaltErfolgTests`).** Verdacht war, dass Spalten in der vergrößerten Welt kaum noch gelingt (Selbsttest-Stufe 270: „Kein Platz für die Fragmente“ bei einem großen Fels). Gemessen in der Standardwelt (12 Sektoren, jeder spaltbare Fels nacheinander gespalten): neu 125 von 126 (99,2 %), alt (Maßstäbe der Runde 44) 121 von 122 (99,2 %). Platzprobe um den Fels (400 Punkte je Fels, Fragmentradius ½ Felsradius): 96,5 % frei in beiden Welten; Abstand zu Toren, Stationen, Gürtelrand (`FieldFor`) und Feldmitte blockiert nichts, abgewiesen wird fast nur durch Nachbarfelsen. Die Regeln (`BeltRadius`, `ClearRadius`, `FragmentLimitFactor`, `FragmentMinRadius`) sind vom Maßstab unabhängig, also ist die Welt nicht schuld. Ursache der Stufe 270: ein Zufallsfehlschlag der Platzsuche (vier Fragmente, das vierte findet in 24 Versuchen keinen Platz; der Fehlschlag ändert nichts am Fels und verbraucht nur Zufall, ≈ 1 % der Schüsse, alt wie neu). Behoben im Selbsttest: die Stufe schießt bis zu fünfmal (ein zweiter Schuss gelingt, wie beim Spieler); keine Regeländerung, Hashes unverändert.


## 12. Kampf-Platzhalter (nur Dokumentation)

Die Kampfklassen werden zunächst **nur hier beschrieben** (entschieden, ebenso: kein Kämpfer-Startpaket, bis es Kampf gibt). Es gibt weder JSON-Einträge noch Code, bis das Kampfsystem eingeplant ist. Später können sie mit einem Flag `reserved` in der JSON stehen, damit Klassenliste und Bausatzstufen schon stimmen.

| Klasse | Modelle | Voraussetzungen |
|---|---|---|
| **Korvette** | *Sting*, *Hornet* | `ship_kit_medium`, Platin, Waffen-Slots |
| **Fregatte** | *Warden*, *Lancer* | Titan, Platin, Fraktionsverhalten |
| **Schlachtschiff** | *Bulwark*, *Warhammer* | Hub-Werft, `ship_kit_capital` |
| **Blockadebrecher** | *Smuggler* | Fraktionssystem, geschlossene Gates |

Das Kampfsystem selbst (Waffen, Schilde, Patrouille, Piraten) steht auf der Roadmap hinter dem Fraktionsverhalten.

## 13. Noch offen

Keine inhaltlichen Fragen mehr offen. Die Zahlen (Notbau-Aufschlag und -Frist, Fragmentlimit, Laserstufenbonus) sind Startwerte und werden mit `tools/SpaceSim.Balance` getunt, sobald die jeweilige Funktion existiert.

## Phase 29: Schiffsraster – Umsetzungsplan und Fortschritt

Entscheidungen des Nutzers: kein „Einheitsspieler“, Startschiff ist der Einheitsschürfer 100; Skiffs sind Standardmodelle; jede Fraktion und die Piraten
können alle Modelle kaufen und nutzen (auch die Fregatte); Module sind änderbar und in Stufen aufrüstbar (z. B. stärkere Schilde).

**Entscheidung Einheitsmodelle:** `unit_trader_100/60` und `unit_miner_100/60` bleiben als reguläre Standardmodelle im Raster (sie tragen die
Gründerflotte und fast alle Wirtschaftstests; ein Ersatz durch umbenannte Modelle mit denselben Werten brächte nur Umbenennungen). `unit_player`
entfällt (gleiche Werte wie `unit_miner_100`; alte Spielstände laden ihn als `unit_miner_100`). Die Skiffs grenzen sich davon ab: leichter, schneller,
kleiner Rumpf, Nutzlast kleiner bzw. formgebunden.

**Namen:** Schlüssel englisch (unverändert), Anzeigenamen einheitlich deutsche Eigennamen; nur die Standardmodelle heißen beschreibend
„Einheitsfrachter/-schürfer“ (Wortlaut des Nutzers).

| Rolle | S | M | L |
|---|---|---|---|
| Handel | `unit_trader_100` Einheitsfrachter 100, `unit_trader_60` Einheitsfrachter 60, `nomad` Nomade (Skiff, 70+30), `swift` Mauersegler (Kurier) | `mule` Maultier (schnell), `hauler` Lastkahn (viel Raum), `cistern` Zisterne (Tanker) | `behemoth` Behemoth |
| Bergbau | `unit_miner_100` Einheitsschürfer 100, `unit_miner_60` Einheitsschürfer 60, `prospector` Goldsucher (Skiff, schnell), `pickaxe` Spitzhacke (alle Bohrkopf) | `rockbreaker` Felsbrecher (Schneidrad S), `rockbreaker_ii` Felsbrecher II (Spaltlaser + Schneidrad S), `quarry` Steinbruch (Spaltlaser + Bohrkopf, Spieler), `excavator` Bagger (Schneidrad M) | – |
| Mehrzweck | `pip` Kiebitz (Skiff: Handel + Bergbau) | `tinker` Kesselflicker (Handel + Bergbau) | – |
| Kampf | `falcon` Falke (Jäger, Energiespeicher), `corsair` Korsar (Abfangjäger, nicht mehr gesperrt), `bomber` Donner (Bomber: zwei Raketenwerfer, langsam, gegen Stationen/Großschiffe) | `warden` Wächter (Patrouillenboot, zäh), `corvette` Hornisse (Geleitschutz: 2 Bug- + 2 Turmwaffen, Punktabwehr, M-Schild), `missile_boat` Lanze (Raketenboot, Distanz, keine Panzerung), `gunboat` Keiler (Kanonenboot: zwei M-Laser, doppelte M-Panzerung, langsam, schwaches Nachführen) | `bastion` Bollwerk (Fregatte: Raketen, Belagerung), `destroyer` Sturmvogel (Zerstörer: vier Türme, M-Schilde, Schiffsjäger) |
| Kampf XL | – | – | `battlecruiser` Leviathan (Schlachtkreuzer, Klasse XL, drei schwere Bausätze, L-Slots) |
| Bergbau L | – | – | `strip_miner` Maulwurf (Großschürfer: Schneidwalze L, 300 Erzraum, langsam) |
| Sonder | – | `foreman` Polier (Bau) | – |

**Stein-Schere-Papier im Kampf:** Raketen (Bomber, Lanze, Bollwerk) treffen große, langsame Ziele gut, werden von Punktabwehr (Hornisse, Zerstörer,
Schlachtkreuzer) abgefangen und verfehlen schnelle Jäger (Ausweichen über das Tempo). M-Laser (Keiler, Sturmvogel, Leviathan) schaden viel, führen aber schlecht
nach (Tracking 0,65) — Jäger (Falke, Korsar) entkommen ihnen. Jäger sind schnell, aber dünn gepanzert und verlieren gegen Panzerung und Schilde großer Schiffe.
Die Kampfmodellwahl nutzt die Klassenleiter: ohne Lage das beste Verhältnis Stärke je Preis (Korsar/Bomber), mit wachsender Lage Stärke² je Preis (Hornisse,
Zerstörer, Schlachtkreuzer, sofern bezahlbar und lieferbar). `ShipClass.KitCount` (Weltdatei `kitCount`): Bausätze je Schiff (Schlachtkreuzer 3 schwere).

**Skiffs als Standardmodelle:** Klasse `skiff` bekommt einen Waffenslot (S) und wird um 2 leichter (Laser 2); `nomad` Handel + Laser, `pip` Handel + Bergbau + Laser,
`prospector` Bergbau (ohne Laser im Waffenslot – Bergbauschiffe sind nicht pflichtbewaffnet; dadurch etwas schneller).

**Module in Stufen (Kampf):** neue Modulgüter mit Rezept im Waffen- und Schildwerk bzw. Antriebswerk/Systemwerk (Fabrik-Mechanik, `maxTier` 2), Upgrade-Pfad Mk1 → Mk2
(Upgrade-Dienst), kleine Werftregale:
`shield_mk2` (S, 70 / 0,8), `shield_m` (M, 120 / 1,2), `armor_plating_s_mk2` (S, 60), `armor_plating_m` (M, 90), `weapon_laser_s_mk2` (9 Schaden),
`weapon_laser_m` (M, 14 Schaden, 70 m), `weapon_massdriver_s_mk2` (13), `missile_launcher_s_mk2` (38, Magazin 8), `power_bank_s_mk2` (35), `point_defense_s_mk2` (0,5),
`reactor_m` (M, 24). M-Slots an M/L-Kampfklassen (Schild, Bugwaffe, Panzerung, Reaktor); kleinere Module passen weiter (FitRules unverändert).

### L-Module (Schwerer Laser und L-Ausstattung)

**Entschieden (Nutzer, 2026-12-11): so gewollt.** Die L-Module haben keine regelmäßige Nachfrage; sie entsteht nur durch Großkampfschiff-Aufträge (NPC-Welle E, Bauauftrag des Spielers) und durch Käufe beim Ausrüster.
Nutzerentscheidung: jede Slotart (außer Werkzeug) hat auch eine Größe-L-Variante, damit Schiffe mit L-Slots sie bestücken können (Triebwerk L = `fusion_drive_l` gab es schon).
Alle Stufe 2, damit das Waffen- und Schildwerk (`maxTier` 2) und das Antriebs- und Reaktorwerk (`maxTier` 3) sie über die normale Modulfabrik herstellen (kein Eingriff in `maxTier`).

| Modul | Slot | Werte | Leistung | Masse | Kosten |
|---|---|---|---|---|---|
| `weapon_laser_l` „Schwere Laserkanone“ | Waffe L, Energie | 30 Schaden, 3 s, 85 m, Treffer 0,8, Nachführung 0,5 (träge gegen kleine, schnelle Ziele) | 12 (Spitze 4) | 8 | 6 Elektronik, 4 Kupfer, 5 Titan, 2 Platin |
| `reactor_l` „Fusionsreaktor L“ | Reaktor L | 40 Leistung | – | 12 | 10 Stahl, 6 Elektronik, 5 Titan |
| `shield_l` „Schildgenerator L“ | Schild L | 220 / 2,2 | 7 | 7 | 6 Wafer, 5 Elektronik, 3 Titan, 4 Gas |
| `armor_plating_l` „Panzerplattierung L“ | Panzerung L | 160 | – | 14 | 7 Hüllenplatten, 4 Titan |

Hergestellt: Laser/Schild/Panzerung L im Waffen- und Schildwerk, Reaktor L im Antriebs- und Reaktorwerk. Werftregale (`stocks` Werft, `yardLargeModuleKeys`) führen alle vier wie die M-Module. Kein Upgradepfad, keine Forschungssperre.
Fits: Leviathan — Reaktor L ×3, zwei Schwere Laser in den Bug-L-Slots, die zwei Raketenwerfer Mk2 wandern in M-Slots (4 statt 6 Laser M), Schild L ×2, Panzerung L ×2;
Albatros (Träger) — Reaktor L ×2, Schild L, Panzerung L. Andere Klassen haben keine L-Waffen-/Reaktor-/Schild-/Panzerungs-Slots (Fregatte, Zerstörer nur Triebwerk L, Großschürfer Werkzeug L).

Werftregale der neuen Module klein ([0, 1]: Wunschbestand 1) — größere Regale zogen Elektronik/Titan aus der Kette der Mk1-Reaktoren (Werft Delta 70 % der Zeit leer).
Neue Module ohne Platin (Platin bleibt der Luxusgüterkette).

**Wer kauft was:**
- Wirtschaftsflotte: alle Handels-/Bergbaumodelle über `ChooseModel` wie bisher (mit Jobs).
- Polizei und Marine: gemeinsame Kampfmodellwahl (`CombatModels.Choose`) unter allen Modellen ohne Fracht-/Bergbau-/Baufähigkeit mit Kampffähigkeit,
  Wert = Kampfstärke^(1+w) ÷ Preis, w = Gewicht der Lage (Bedrohung der Polizei, im Krieg 1) — schwerere Schiffe, wo es brennt; Kauf an Werften über die gemeinsame Kaufregel.
- Piraten: dieselbe Wahl nach Kasse; Bau im Versteck zum Materialwert (Basispreise) × `PirateBuildFactor` aus der Kasse (keine Fraktionswerft); Gruppengröße in
  Kapazitätseinheiten (S 1, M 1,5, L 2; höchstens `MaxRaiderUnitsPerActor` 2: zwei Korsaren oder ein M-Schiff oder eine Fregatte).
- Spieler: alle Modelle an Werften.

**Fortschritt**
- [x] Plan (dieser Abschnitt)
- [x] Inhalt: unit_player weg, Skiffs, Korsar frei, neue Module/Klassen/Modelle, M-Slots, Namen
- [x] Code: Startschiff (`WorldBuilder.UnitModelFor` Spieler → unit_miner_100), Migrationsbasis (Stand v17)
- [x] Kampfmodellwahl Polizei/Marine/Piraten (`CombatModels`), Piratenbau (Materialwert × 0,65 × Einheiten, Tempo zählt), Kapazitätseinheiten, Güteklassenwurf
- [x] Zusatz: 30 Modelle (Bomber, Kanonenboot, Zerstörer, Schlachtkreuzer XL, Großschürfer), `kitCount`
- [x] Tests (Raster, Kaufbarkeit, Modellwahl, Modulstufen, Startpakete, Revert-Helfer `Phase29Tests.RevertPhase29`)
- [x] Balance-Läufe (Ergebnis im Bericht), Selbsttest, CLAUDE.md
- [x] Zusatz F/G: Fraktionskürzel, Namensliste, Schilder mit fester Bildschirmgröße, kräftigerer Akzent
- [x] Zusatz H: Kontaktabbau mit physischen Abbaugeräten (Regel, Module, Fits, NPC, Spieler, Automodus, Anzeige, Tests)

**Kontaktabbau (Zusatz H, Wunsch „bei fast allen Miningschiffen physische Abbaugeräte“).** Ein Kontaktwerkzeug (Werkzeugslot, Wert `contactMining` = Erz je
Sekunde an einer Klasse mit Brockenchance 0,5) baut ab, solange der Bug den Asteroiden berührt (`Mining/ContactMining`: Bug höchstens 35° neben der Mitte und
höchstens 2,5 von der Oberfläche). Erz geht direkt in den Laderaum (keine Brocken, kein Traktor, kein Rückstoß, kein Verlust), in Portionen zu einer Einheit, Erzsorte
je Portion nach den Klassengewichten (ein Zufallszug). Spieler (`OreChunks.Contact`) und NPC-Schürfer (`MinerSystem`, Ereignis `ContactMined`) benutzen dieselbe Regel.
Stufen so gewählt, dass der Erzfluss dem Laser derselben Stufe entspricht: `drill_head_s` Bohrkopf (3,4 ≈ Laser Mk1, Upgrade → Schneidrad), `cutting_wheel_s`
Schneidrad S (5,525 ≈ Laser Mk2), `cutting_wheel_m` Schneidrad M (8,16 ≈ Laser Mk3; Werkzeugslot des schweren Schürfers jetzt M), `cutting_drum_l` Schneidwalze L
(10,2; Großschürfer). Laser behalten nur die Mehrzweckschiffe (Kiebitz, Kesselflicker) — sie bauen aus der Distanz und brauchen keinen Fels-Kontakt.
Ansicht: Schacht „Bohrer“ zeigt „kein Kontakt · Bug an Fels“ / „Abbau läuft“ / „Laderaum voll“, Funken an der Kontaktstelle (Spieler und NPC im Spielersektor);
der Automodus fliegt mit `ContactPush` (12 % Schub) an die Oberfläche — weit unter der Rammschwelle (`PlayerShip.HardImpact` 14), kein Hüllenschaden.
Drehende Werkzeuge an den Schiffsmodellen folgen, sobald die Blender-Modelle sie haben (`ContactMining.Spin` liefert die Drehzahl).

**Kaperer schonen die Beute (Regel `RaidersSpareLoot`).** Seit die Piraten Bomber kaufen, vernichtete eine Raketensalve leichte Schürfer (Skiff, Hülle 60) statt sie zur
Aufgabe zu zwingen (300000 Ticks: 59 statt 6 zerstörte Schürfer). Im Überfall feuert ein Kaperer keine Waffe mehr, deren Höchstschaden mit den schon fliegenden Raketen
Schild und Hülle eines beladenen Opfers aufbrauchen könnte (nicht beim aktiven Spielerschiff) — danach 7.

## Ausgleich nach dem Bot-Test: Schiffspreise wie in IP2, Flottenunterhalt nach Größe, schneller Falke

Nutzer: „Schiffspreise wie im decomp“. Schalter `playerShipPricing` (Code aus, Standardwelt an), **nur für den Spieler** — die KI-Flotte und die Polizei kaufen weiter zum Materialpreis × (1 + Montage), damit sich die NPC-Wirtschaft nicht verschiebt.

- **Kaufpreis** = max(Materialpreis zu Marktpreisen, Kampfstärke × 210) × (1 + 0,2 Händleraufschlag − sign(rel) × rel² × 0,2), aufgerundet auf 250 Cr (IP2/OpenFrontier: Herstellkosten × (1 + 0,2 ± |Ansehen|² × 0,2), gerundet auf 250). rel = Beziehung der Werftfraktion zum Spieler: freundlich bis 20 % billiger, feindlich bis 20 % teurer, nie unter dem Materialpreis. Der Aufschlag ersetzt beim Spieler die Montagegebühr.
- **Mindestpreis je Kampfstärke 210** (`playerShipMinPricePerStrength`): Kampfschiffe waren gemessen an ihrer Stärke billig (Material je Stärke: Zerstörer 163, Schlachtkreuzer 180, Bomber/Korsar 180–205, Händler 187–230, Schürfer 570–840). Jetzt kostet Stärke beim Spieler mindestens so viel wie bei zivilen Schiffen; zivile Schiffe ändern sich dadurch nicht.
- **Wiederverkauf** bleibt bei 0,5 × Material (immer unter dem Kaufpreis — keine Schleife; die 2,5 % Abgabe von IP2 würde mit dem Ansehensrabatt eine Schleife öffnen).
- **Flottenunterhalt nach Größe** (`playerFleetUpkeepBySize` [1, 1,5, 2,5, 4] für S/M/L/XL): statt flach 144 Cr/h je Schiff mit Befehl kostet ein Schlachtkreuzer 576 Cr/h. (IP2 hat keinen Unterhalt; ganz streichen hätte die letzte laufende Flottenkost genommen.)
- **Falke schneller als der Korsar** (Botbefund: Kopfgeldjagd unmöglich, Korsaren waren so schnell wie der Falke und schneller als jedes andere Kampfschiff): Grundmasse des Jägers 5 → 2, Tempo 8,64 → 10,0 (Korsar 8,64, mit Antriebsmodus +10 % 9,5). Datenänderung in der Weltdatei; Polizei und Piraten wählen den Falken kaum (Stärke je Preis wie der Korsar). Hinweis zum Bot: Seine Jagd bewegt das aktive Schiff im Kopflos-Gefecht nicht (der Spieler fliegt sonst in der Ansicht), dort flieht ein Korsar auch vor einem schnelleren Schiff.

## Pelikan (Linienschiff) und Pendler (Taxi) – Fahrgastsystem der KI

Plan „Fahrgastsystem mit sichtbaren Schiffen“ (Regeln: docs/FLOTTEN.md Abschnitt 13, „Linienverkehr der KI“). Schalter `rules.npcPassengers`; aus: Klasse und Modelle fehlen
(`Content/PassengerContent.Strip`), die Werftregale der Kabine M stehen wieder auf [1, 1] — Welt bitgleich.

- **Klasse `liner` „Linienschiff“** (Größe M, mittlerer Bausatz, Hülle 140, Masse 14, Tank 260): Slots Reaktor S, Antrieb M, Waffe S (Turm), 3 × Fracht M, Utility S, Speicher S.
  Wenig Panzerung (keiner), kein Frachtraum: die drei Fracht-Slots tragen **Passagierkabinen M** (je 6 Plätze).
- **Modell `pelikan` „Pelikan“:** Fit `reactor_mk2`, `chem_engine_m`, `weapon_laser_s`, 3 × `passenger_cabin_m`, `passenger_cabin_s` (+2), `power_bank_s` = **20 Plätze**
  (3 × 6 + 2), Leistung 14/14 (der Laser braucht Spitzenlast 1 — die Leistungsbank deckt sie; `reactor_mk3` ist erforscht-pflichtig und fiel weg), Masse 36, **Tempo 6,7** (Einheitsschiffe 8,
  Mauersegler > 10), Hülle 140. Aufgabe „liner“. An jeder Werft kaufbar (Bausatz mittel + die acht Module aus dem Regal; kein `classes`-Filter), auch für den Spieler
  (Händler-Dienst `shipdealer`). Werftregal Kabine M [3, 3] (drei je Schiff), die Kabine S bleibt [1, 1].
- **Modell `shuttle` „Pendler“** (Klasse `courier`, Fit wie der Mauersegler: `reactor_mk1`, `chem_engine_s`, `cargo_solid_s`, Kabine S, Laser S = 2 Plätze, Aufgabe „taxi“) mit dem
  Rumpf des Mauerseglers (`ship_models.shuttle` ruft `swift`; eigene GLB und Fern-LOD, damit Aufgabe und Name getrennt bleiben).
- **Blender-Modell** (`tools/blender/ship_models.py`, `pelikan`; Blender 5.2): langer, schlanker Rumpf (Länge etwa 20 Baueinheiten, Schnabelbug), **drei gegliederte Kabinensektionen**
  mit Spanten und je zwei Fensterreihen (Material `Window`, leuchtend) je Seite, Accent-Zierstreifen (Rücken und unter den Fenstern — die Fraktionsfarbe), **Andockschleuse am Bug**
  (Accent-Kragen, dunkler Tunnel, vier Leuchtpunkte), Brückenfensterband, Kabinenkuppel S auf dem Rücken hinten, Laserturm vorn (Slot 2, 360°, `verify_turret_sweep.py`: 0 Durchdringungen),
  Sensor, Heckfinne, zwei beringte Düsen (`engines`), vier Steuerdüsen (`rcs`), Navigationslichter. 2320 Dreiecke (M-Grenze 2400), 10 Materialien. Im Spiel trägt der Pelikan zusätzlich die
  beleuchteten Fensterreihen des gemeinsamen Detailsatzes (`hull_lights.png` auf den Rumpfmaterialien, `ShipModels.LitModels`, wie bewohnte Stationen). `verify_ships.py` und
  `verify_engine_symmetry.py` ohne Befund für `pelikan`/`shuttle` (der Mauersegler-Rumpf liegt mit 1620 Dreiecken schon vorher über der S-Grenze 1600).
- **Nacharbeit nach dem Bilderbefund (Dezember 2026):** (1) Fenster: neues Palettenmaterial `WindowWarm` (warme Emission 2,0, `stationkit.PALETTE`) statt der kalten
  `Window`-Kästchen; je Sektion und Seite ein dunkler Rahmen mit zwei Reihen aus je drei langen Panoramazellen, dazu zwei lange Zellen auf der Schulterfase (von oben
  sichtbar); Salonkuppel mit warmem Fensterring; aus Spieldistanz lesen sich die Reihen als Lichtpunktbänder. Hinweis: Das blaue „Kuppelchen" war die Salonkuppel
  (Glass), nicht der Laserturm; die Waffe selbst wird zur Laufzeit aufgesetzt. (2) Laserturm auf hohem Sockel (Trommel + Accent-Ring) am Bug vor der Brücke, Turmnode
  `Turret_2` an der Sockelspitze: `verify_turret_sweep.py` 0 Durchdringungen, `verify_weapon_mount.py` ok. (3) Silhouette: erhöhte Brücke (Rumpfmaterial, warmes Fensterband
  vorn und seitlich), Andockschleuse mit größerem Kragen, zwei Haltearmen, Warnklammern (Hazard) und vier Leuchtpunkten; Zierstreifen endet vor der Brücke.
  2388 Dreiecke (M-Grenze 2400); Fern-LOD (`build_debris.py`: `WindowWarm` fällt im LOD auf `HullDark`, Selbsttest-Grenze 4 Flächen) 480 Dreiecke.
  Vorher/Nachher-Bilder: `/home/gerd/.cache/pelikan/vorher` und `/nachher` (`--model-shots`).
  Dateien: `godot/assets/ships/pelikan.glb`, `shuttle.glb`, `ships.json` (Hardpoint Slot 2), Fern-LODs `godot/assets/ships_lod/pelikan.glb` (480 Dreiecke), `shuttle.glb` (360).

## Bergeschiff (Bergeschlepper) und Schatten – eigene Modelle

**Bergeschiff `salvager`, Klasse `salvage_tug` „Bergeschlepper“ (neu).** Das Bergeschiff stand bisher auf der Klasse des leichten
Frachters (ein Werkzeugslot, kein Panzer); die NPC-Bergung braucht aber ein Arbeitsschiff, das an Wracks in umkämpften Sektoren
länger aushält. Eigene Klasse M, Bausatz `ship_kit_medium`, Rumpf 160, Grundmasse 14, Tank 250, Slots: Reaktor S, Triebwerk M,
**zwei** Werkzeug S, Panzer S, Waffe S (Drehturm — „jeder Händler bewaffnet“), zwei Fracht S, Utility S.
Werks-Fit: `reactor_mk2`, `chem_engine_m`, `wreck_grapple_s` (Bergen), `tractor_beam_s` (Traktorstrahl für Fracht),
`armor_plating_s`, `weapon_laser_s`, 2 × `cargo_universal_100` (200 universell), `wet_suppressor_s` (Löschanlage — brennende Wracks).
Leistung 14 gegen Verbrauch 13 (Triebwerk 4, Greifer 2, Traktor 1, Laser 3, Löschanlage 1 … Spitze Laser 1 im Überschuss),
mit dem Mk1-Reaktor ginge die Spitzenlast nicht auf. Masse 41 → Tempo ≈ 5,9 (zwischen Lastkahn 5,5 und Maultier 7,7), Hülle 160 + 40 Panzer.
Werft (alle Klassen) verkauft es, die Handelsstation nicht; die KI kauft es über die Aufgabe `salvage`.
`BergungTests.RevertSalvage` entfernt auch die Klasse, `SaveGameJson.AfterV17Keys` kennt `salvage_tug`.

**3D-Modell** (`tools/blender/ship_models.py`, `salvager`): aus dem Werkrumpf von Polier/Lastkahn abgeleitet — Achtkantrumpf mit
dunklem Bugpanzer und Warnring, **zwei bewegliche Greiferarme** (`Jaw_R`/`Jaw_L`, Gelenk senkrecht wie die Spaltbacken) mit nach innen
gebogenen Klauen, dazwischen der **Traktoremitter** mit Warnring, auf dem Rücken eine **offene Schrottwiege** (5 Rahmensegmente
mit Warnschienen, Schrott und Container darin, Ladekran), Seitenlager mit 5 Segmenten (zusammen 10 Segmente = 200), Laserturm
(`Turret_5`, Hardpoint Slot 5), Löschmitteltanks am Heck, zwei beringte Düsen. 2358 Dreiecke, zehn Materialien (`Hazard`, `Accent`,
`Engine` dabei), Box-UV (Oberflächentexturen greifen). Die Greifer klappen im Spiel bei jedem `WreckSalvaged` im Spielersektor
(Spieler und NPC) einmal auf und zu (`Main` → `ShipVisual.SnapJaws`). `verify_ships.py`: Nutzlast in der Wiege darf asymmetrisch sein.

**Schatten `shadow`** (Schmuggler-Blockadebrecher, Klasse `blockade_runner` M — Weltdaten auf einem anderen Zweig): hier nur das
Modell. Flacher dunkler Rautenpfeil aus dem Klingenrumpf des Korsar, facettierte Tarnplatten in dunklem Stahlblau, **Sprungspule**
als freistehender Ring mit leuchtender Wicklung um das Mittelschiff, zwei schräge **Tarnemitter-Finnen** mit Leuchtkante, versenkte
Triebwerke in Heckschächten, zwei flache Schmuggelkapseln unter dem Bauch (je 3 Segmente = 120), versenkter Laserturm
(`Turret_6`, Slot 6 laut Fit). 1734 Dreiecke. `build_ships.EXTRA_FITS` liefert den Fit für den Hardpoint-Eintrag, solange die
Weltdatei das Modell nicht kennt; `ShipModels` lädt es per Schlüssel, sobald beide Zweige zusammen sind.
`build_ships.py` bricht bei Modellen ohne Blender-Modell (z. B. `skimmer`) nicht mehr ab, sondern meldet sie.
`--model-shots <dir> --model-shots-ships=a,b,c` rendert nur diese Schiffe (nah, Spielabstand, bei Backen/Greifern zusätzlich halb offen).

## Baupläne (eigene Schiffsvarianten, Lücke gegenüber Interstellar Pilot 2)

- **Speichern:** Schiffsmenü → Reiter „Module“ → Namensfeld + „Als Bauplan speichern“. Gespeichert werden Modell (Klasse und Werks-Steckplätze) und das Fit der Werks-Steckplätze; Module in Zusatzsteckplätzen aus Upgrades fallen weg (Meldung nennt es). Gleicher Name ersetzt; höchstens 20 Baupläne, Name ≤ 32 Zeichen. Löschen mit zwei Tipps. Nur eigene Schiffe. Das Fit muss auf den Werks-Steckplätzen nach `FitRules` gültig sein.
- **Kaufen:** Werft (Dienst `shipdealer`) listet Baupläne als Angebot `blueprint:<Id>` neben den Modellen — gleiche Kaufregel `ShipPurchase` (Bausatz + Module aus dem Lager, Preis an die Station, Spiegelboden des Rückkaufdeckels, Ausgleichspreis für Spielerschiffe), die Werft muss die Klasse verkaufen; gesperrt, wenn Modell oder ein Modul für die Fraktion der Werft nicht erforscht ist. Kein Güteklassen-Wurf (der Bauplan legt die Module fest). Das Schiff liegt danach im Hangar (kein automatisches Einsteigen).
- **Anwenden:** Ausrüster → Abschnitt „Baupläne“ (gleiches Modell): „Anwenden“ baut je abweichendem Steckplatz das Modul des Bauplans über `OutfitterService.Execute` ein (aus der Fracht kostenlos, sonst aus dem Lager zum Preis; Fit-, Fracht- und Schadensregeln wie beim Einzeleinbau; zwei Durchgänge wegen der Leistungsbilanz). Was fehlt, bleibt.
- Zustand `Actor.Blueprints` (Spielerakteur), additiv gespeichert (`SaveGame.Blueprints`), gehasht nur mit Spielerpolitik und nur wenn vorhanden. Reine Spieleraktion — die NPC-Welt bleibt bitgleich.

## Schiffsgrößen (Maßstab, Handy-Test A15)

Die Klassen waren zu nah beieinander (S 1 · M 1,5 · L 2,4 · XL 3,6 × halbe Grundlänge 2,4). Regel `rules.shipSizeScales` (Code leer = diese Werte,
Standardwelt **1 · 1,8 · 3,6 · 6**): eine Regel für Kern und Ansicht (`Model/ShipSizes.cs`). Daraus folgen
- die Werkzeugreichweite der Bergbauschiffe (`ContactMining.ToolReach` = halbe Länge; M 4,3 · L 8,6 · XL 14,4),
- der Formationsabstand (`ShipSizes.FormationGap`: bisher S 7 · M 10 · L 16 · XL 24, wächst mit dem Faktor),
- der Modellmaßstab der Ansicht (`ShipModels.ApplyRules` beim Anhängen einer Sitzung — die Werte aus ships.json gelten nur ohne Regel),
- der Kollisionskreis des Spielerschiffs (0,6 × halbe Länge, mindestens 2,5) und der Kameraabstand (Größenfaktor^0,6: M 1,4 · L 2,2 · XL 2,9).
Ein S-Schiff ist unverändert; ein XL-Schiff (Leviathan, Träger) ist 29 m lang — immer noch kürzer als der halbe Radius einer XL-Station (120 m).

## Keine schlichten Grundkörper mehr (Modellrunde: Wracks, Behälter, herrenlose Schiffe, Fern-LOD)

Wunsch: „Wrack auch schönes Modell, keine schlichten mehr für nichts“. Bestandsaufnahme vorher (Grundkörper statt Modell):
Wracks (zwei Kästen) und Frachtbehälter (Würfel) in `SectorView.SyncWrecks`; Fernkörper jedes NPC-Schiffs jenseits von 220 m (Prisma);
Spielerschiff und NPCs ohne Modell (Prisma/Kasten/Kugel); Stationstypen ohne Modell (Zylinder, Torus, Kugeln — betraf das Pharmalabor) und die
Baustelle ohne Modell; Raketen (leuchtende Kugel); Erzbrocken des Spieler-Lasers (Kugel); herrenlose Schiffe sahen aus wie normale Schiffe.
Alle Schiffsmodelle (auch Albatros und Gasschöpfer) und alle übrigen Stationstypen hatten schon ein .glb.

Umgesetzt (nur Ansicht, kein Simulationscode):
- **Wracks** (`tools/blender/build_debris.py` → `godot/assets/debris/wreck_<s|m|l|xl>_<0..2>.glb`): aus echten Schiffsrümpfen geschnitten
  (S: Standardfrachter, Korsar, Spitzhacke · M: Lastkahn, Wächter, Muli · L: Behemoth, Bollwerk, Zerstörer · XL: Schlachtkreuzer, Albatros):
  Bruchebene mit zerklüfteter, verkohlter Kraterfläche, zwei auseinandertreibende Hälften / Bug allein / drei Teile, Brandflecken mit Einschusslöchern
  (dunkle Innenwand), freiliegende Spanten, verbogene Plattenfetzen und Trümmerbrocken; Triebwerke, Lichter und Fenster tot, Anstrich verblichen.
  Im Spiel (`World/DebrisModels.cs`): Größenklasse aus dem Quellschiff (Modellname im Wracknamen), sonst aus der Modulzahl; Bruchbild = Id mod 3;
  zusätzlich abgedunkelt (`DerelictLook`), deterministisch schräg gelegt, dreht langsam (treibt).
- **Frachtbehälter**: Wellblech-Container mit Eckbeschlägen, Verschlussstangen, Warnstreifen und Bake (`container_box`), zwei verzurrte
  Container (`container_pair`, ab 40 Einheiten Fracht oder je dritte Id) und ein Tankcontainer im Gitterrahmen für flüssige Fracht (`container_tank`).
- **Herrenlose Schiffe**: ihr eigenes Modell, abgedunkelt (geteilte dunkle Materialkopien, Triebwerke aus), leicht gekippt; bei Übernahme wieder normal.
- **Fern-LOD** (`godot/assets/ships_lod/<key>.glb`): je Schiff das Modell samt Türmen dezimiert (S 360, M 480, L 700, XL 1000 Dreiecke) mit nur
  3–4 Materialien (Rumpf, dunkel, Accent, Engine) — ersetzt das Prisma ab 220 m; Accent in der Besitzerfarbe.
- **Ersatzmodelle**: Schiffe ohne Modell zeigen `unit_trader_60`, Stationstypen ohne Modell `warehouse`; die Grundkörper-Zweige sind entfernt.
- **Pharmalabor** (`pharma_lab`): Labor-Nabenturm mit zwei Kränzen verglaster Reinraumkapseln, Sanitäts-Kennbänder, Gas-Druckkugeln, Kühlflügel.
- **Rakete** (`missile.glb`, mit Leuchtkern und Schweif) und **Erzbrocken** (`ore_chunk.glb`, kantiges Felsstück statt Kugel).

Bleiben bewusst Effekte (keine Körper): Strahlen, Funken, Partikel, Missions-Leuchtfeuer, Schiffsringe, Tor-Ersatzring (nur wenn `gate.glb` fehlt).
Nicht angefasst (andere Arbeitsstränge): Felsen und Felsbruch-Trümmer, Harpunen/Anker-Darstellung, Licht.

Werkzeug: Blender 5.2 als Python-Modul (`python3 -m venv …; pip install bpy==5.2.5`, dann `…/bin/python tools/blender/build_debris.py`);
Blender 4.0 aus apt kann die Skripte nicht ausführen (`set_sharp_from_angle` fehlt). Ein Neubau von `gas_refinery` damit ist laut `glb_diff.py`
inhaltlich gleich zum Bestand. Selbsttest-Stufe 205 (`SelfTest.Models.cs`), Bilder: `--model-shots … --model-shots-debris=… --model-shots-lod=…
--model-shots-derelict=…`, Szene im Handyformat: `--ui-shots <dir> --ui-shots-models`.

## Schwebende Teile (2026-12-10)
`stationkit.Builder.finish` ruft `_attach_floating`: lose Netzinseln (Lücke bis 25 % der Ausdehnung) werden entlang der kürzesten Flächenverbindung (BVH, nicht Eckpunkt oder Umgebungsbox) an den Hauptkörper geschoben und sinken leicht ein; Rotoren und Türme (eigene Nodes) bleiben unberührt (`attach=False`). Alle Schiffs- und Stationsmodelle neu exportiert. Die leuchtenden Drehmarker am Werkzeug (`AddRotorMarker`, „Lampen drehen am Rad“) sind abgeschaltet; die Modelle tragen ihre Warnstreifen selbst.

## Bauauftrag an der Werft (Spieler)
Nutzerentscheidung: Fehlt im Werftlager ein Teil (Bausatz oder Modul-Ware), kann der Spieler das Schiff **in Auftrag geben** statt nur ein graues „Kaufen“
zu sehen — auch für Baupläne und an der Handelsstation (Skiffs). Liegt alles im Lager, bleibt es beim Sofortkauf wie bisher. Schalter `rules.playerShipOrders`
(Code aus, Standardwelt an; Werte in `Model/EconomyRules.ShipOrders.cs`), Logik `Simulation/PlayerShipOrders.cs`, gemeinsame Mechanik mit den
KI-Großkampfschiff-Aufträgen (`Simulation/CapitalOrders.cs`, Welle E: dieselbe Klasse `CapitalOrder` mit `Player` ≠ 0, dieselben Funktionen
`Reserve`/`Raise`/`Lower`/`ReleaseParts`).

- **Auftrag** (Dienst `shipdealer`, Schlüssel `order:buy:<Modell>` bzw. `order:blueprint:<Id>`): fester Preis = der Kaufpreis zum Auftragszeitpunkt
  (`ShipDealerService.Quote`, mit Spielerpreisen); spätere Preissprünge zählen nicht. **Anzahlung** `playerOrderDepositShare` 25 % aus der Kasse in die
  Treuhand des Auftrags; **Rest** bei der Abholung. Beides geht erst bei der Abholung an die Werft. Keine Güteklassen-Würfel (Standard, wie beim Bauplan).
- **Teile:** vorhandene Teile werden sofort reserviert (aus dem Regal genommen), für fehlende steigen die Regalziele um den Restbedarf (Händler und Werke
  liefern wie bei den KI-Aufträgen). Aufträge verfallen nicht; fehlen nach `playerOrderReminderTicks` (57 600 = 4 Spielstunden) noch Teile, kommt eine
  Comms-Nachricht „Bauauftrag: Teile fehlen“ mit der Fehlliste (danach im selben Abstand wieder).
- **Montage** erst, wenn ALLE Teile reserviert sind und ein Platz frei ist: `playerOrderAssemblyTicks` S 240 (1 min), M 480, L 960, XL 1200 (= KI).
  **Plätze** je Stationstyp (`shipDealer.slipways`/`largeDocks`, fehlt = 2/1): Werft 2 Helgen (S/M) und 1 Großdock (L/XL), Handelsstation 1 Helling, kein
  Großdock. **Entscheidung Warteschlange:** wartende Aufträge sammeln schon Teile, nur die Montage braucht den Platz; wer zuerst vollständig ist und einen
  freien Platz findet, montiert, die übrigen warten nach Auftrags-Id („wartet auf Helling (Platz 2)“). Das Großdock teilen Spieler und KI-Großkampfschiffe:
  montiert ein Spielerauftrag, wartet ein vollständiger KI-Auftrag (und verfällt dabei nicht); montiert die KI, wartet der Spieler. KI-Aufträge untereinander
  behalten die alte Regel — ohne Spieleraufträge bleibt die NPC-Welt bitgleich.
- **Grenzen:** höchstens `playerOrderMax` 3 offene Aufträge je Spieler (abholbereite zählen mit), davon `playerOrderMaxXl` 1 XL.
- **Storno** (nur vor Montagebeginn, zwei Tipps): Anzahlung minus `playerOrderCancelFeeShare` 10 % **des Auftragspreises** (höchstens die Anzahlung) zurück,
  die Gebühr bekommt die Werft, reservierte Teile gehen zurück ins Regal, Regalziele zurück. Verschwindet die Werft, gibt es die ganze Anzahlung zurück
  (Comms „Bauauftrag beendet“); ist sie außer Gefecht, ruht der Auftrag.
- **Fertig:** Comms „Schiff fertig“ und Toast. **Entscheidung:** Das Schiff entsteht erst bei der Abholung (kein „gesperrtes“ Schiff, das an ~20 Stellen
  — Wechsel, Befehle, Verkauf, Automatik, Liegegebühr — gesperrt werden müsste). Bis dahin steht der Auftrag als „abholbereit — Restzahlung X Cr“ auf der
  Werftkarte und in „Besitz“. **Abholen** = Restzahlung; das Schiff liegt danach angedockt im Hangar der Werft (Heimat = Werft), Übernehmen über den Hangar
  oder den Fernwechsel. Persönlich (angedockt oder zu Fuß an der Werft) immer; aus der Ferne („Besitz“) nur innerhalb der Befehlskapazität
  (`ShipyardWarning.OverCapacity`), sonst „persönlich an der Werft abholen“.
- **Speichern/Hash:** additiv in `CapitalOrderEntrySave` (Spielerfelder nur bei Spieleraufträgen), gehasht nur wenn vorhanden (Marke 0xE007); v17 bleibt.
  Regelschlüssel in der Migrationsbasis gestrichen; Rücknahme `BauauftragTests.RevertShipOrders` (zuerst in `SchutzKonvoiTests.RevertSchutz`).
- **Messung:** Balance 20 000 Takte Release vorher/nachher EF096B8B5F412C12; Kriegslauf mit KI-Großkampfschiff-Aufträgen
  (`--treasury 1:2000000@3980,2:2000000@3980 --aiwar 2:1@4000 --ticks 30000`) vorher/nachher 60B1A611525C81EC.
- **Eigenlieferung und Storno (Lücke geschlossen):** Verkauft der Spieler (jedes Schiff seines Akteurs) nach dem Auftrag an diese Werft eine Ware, die
  ein offener, noch nicht montierter Auftrag von ihm braucht, merkt sich der Auftrag Einheiten und Erlös (`PlayerShipOrders.NoteSupply`, Haken in
  `PlayerLedger.BookSale` — der einen Verkaufsbuchung aller Spielerverkäufe). Beim **Storno** wird der Erlös dieser Einheiten zurückgefordert (höchstens so
  viele, wie der Auftrag von der Ware braucht, anteilig nach Durchschnittspreis; `CancelClawback`): erst aus der Anzahlung, ein Rest aus der Kasse (höchstens
  bis 0); die Teile bleiben im Werftregal. Begründung: Teile für den eigenen Auftrag gehören zum Auftrag — wer storniert, bekommt sie nicht noch einmal
  bezahlt. Saldo „bestellen → fehlende Teile selbst verkaufen → stornieren“ = −Gebühr (Test mit kostenlos beschafften Teilen, mit und ohne Reservierung
  vor dem Storno); ehrlicher Storno weiter Anzahlung − Gebühr. Wird der Auftrag abgeholt, gilt die Eigenlieferung als normaler Verkauf. Reservierte Teile
  erzeugen keine Rückkaufposten. Gespeichert (`SuppliedUnits`/`SuppliedValue`), gehasht nur bei Spieleraufträgen.

- **Hangar:** Aufträge dieser Werft stehen auch im Dock-Bereich „Hangar“ — abholbereite als Karte mit Restzahlung und „Abholen“, laufende als Infozeile.

Tests `BauauftragTests` (22), Selbsttest-Stufe 209 (`SelfTest.Bauauftrag.cs`: „In Auftrag geben“ per Tipp, Teile per Debug, Montage, „Besitz“-Zeile,
Hangar-Zeilen, „Abholen“ per Tipp im Hangar).

## Geschütze je Modul (Waffenoptik folgt dem Fit)

Bisher war die Optik einer Stellung in den Rumpf eingebrannt (fester Turm bzw. Schacht), unabhängig von `Ship.Fit[slot]`. Jetzt trägt der Rumpf nur noch einen **Sockel**; die Waffe ist ein eigenes kleines Modell, das zur Laufzeit je nach Modul im Slot aufgesetzt wird. Reine Darstellung, kein Core-/Simulationsbezug (Hash unverändert).

**Modelle** (`tools/blender/build_weapons.py` → `godot/assets/weapons/*.glb` + `weapons.json`, 18 Stück, je 3–21 KiB): Türme `laser_s`, `laser_s_mk2`, `laser_m` (Zwilling), `laser_l` (schwer, Linse), `massdriver_s`, `massdriver_s_mk2` (Zwillingsschienen); Punktabwehr `pd`, `pd_mk2`; Raketenwerfer `missile_s`, `missile_s_mk2`, `missile_optical` (Linse), `missile_radar` (Schüssel); `cap` (Abdeckung des leeren Slots); starre Bugwaffen `gun_laser`, `gun_laser_mk2`, `gun_laser_m`, `gun_massdriver`, `gun_massdriver_mk2` (schlanker, Länge 2). Gleiche Materialnamen wie die Schiffe (`ShipPanel`, `HullDark`, `Light` …, kein `Accent`), deshalb statten `SurfaceDetail` und Schiffs-Beleuchtung sie ohne Sonderfall aus. Ursprung = Sockelmitte, oben +Y, Rohr −Z, Maßstab s = 1 = Turmgröße 1.

**Rumpf:** `hp_turret` baut nur den Sockel (Ring bzw. PD-Sockel) in den Node `Turret_<slot>` (Drehachse, Drehung wie bisher), `hp_shafts` nur die flache Grundplatte, `hp_gun` nur einen kurzen Stumpf. Entscheidung „sauberer“: die eingebrannte Geometrie wurde **aus dem Rumpf entfernt** (nicht zur Laufzeit versteckt) — kein doppeltes Mesh, leere Slots zeigen ehrlich nur den Sockel. Rumpfsilhouetten und `pos`/`dir` der Stellungen bleiben; die Längennormierung der Rümpfe verschob sich minimal, wo ein langes Bugrohr die Länge bestimmt hatte. `ships.json` bekommt je Stellung `size` (Turm/Waffe: Maßstab = s × Rumpfnormierung; Schachtfeld: [Breite, Tiefe]).

**Zuordnung (Daten):** `weapons.json` → `modules` (Modul → Optik), `gunVariants` (Optik → schlanke Fassung für starre Waffen), `fallback` (je Stellungsart, falls ein Modul unbekannt ist), `empty` (Abdeckung). Keine Modulschlüssel im C#-Code. Die Art muss passen (ein Werfer in einer Turmstellung zeigt die Ersatzoptik des Turms).

**Godot** (`World/WeaponModels.cs`, `HardpointSet.ApplyFit`, `ShipVisual.ApplyFit`): `Create` setzt den Standard-Fit aus `ships.json` (`module`), `Main.UpdateShipModels` (Spielerschiff) und `SectorView.SyncShipBody`-Schleife (NPC, nur nahe Modelle ohne Fern-LOD) rufen `ApplyFit(ship.Fit)` je Bild — ohne Änderung kostet das einen String-Vergleich je Stellung, bei Umbau (Ausrüster, Laden, Kauf) wird die Waffe getauscht. Türme: Waffe als Kind des drehenden Turm-Nodes, Mündung = Waffen-Mündung × Maßstab im Turmraum (`AimAll`/`Muzzle`/`Direction` unverändert). Schächte: Optik auf der Platte, Austritt nach `dir`. Starre Waffen: ihre Mündung liegt auf der Stellungsmündung, die Waffe ragt in den Rumpf. Szenen/Materialien sind je Optik geteilt (PackedScene-Cache); Waffen werfen keine Schatten.

**Neues Modell/Modul:** Optik in `build_weapons.py` ergänzen (und in `MODULES`), `blender --background --factory-startup --python tools/blender/build_weapons.py`, danach `godot-mono --headless --path godot --import`. Ein neues Waffenmodul ohne Eintrag zeigt die Ersatzoptik (Selbsttest Stufe 210 prüft, dass alle Waffenmodule der Standardwelt zugeordnet sind). Stationsgeschütze (`stations.json`) sind nicht Teil dieser Umstellung. Selbsttest Stufe 210: Umrüsten Laser S → Massebeschleuniger → leer → Laser S am Ausrüster.

### Mehrzweck-Sockel (Nachtrag zu „Geschütze je Modul“)

**Entschieden (Nutzer, 2026-12-11): so gewollt.** Raketenwerfer auf starren Bugplätzen (z. B. Keiler) zeigen einen großen, flachen Werferkasten nach vorne; das bleibt so.

Nachtrag „Türme richten aus“ (docs/KAMPF.md): mit `turretTracking` zeigt die Optik den Zustandswinkel des Turms (`HardpointSet.ShowAngles`), nicht mehr ein eigenes Zielen.

Die Stellungsart im Rumpf (`turret`/`pd`/`gun`/`missile` in `ships.json`) legt nur noch den **Sockel** und die Standard-Schussrichtung (`dir`) fest; die gezeigte Optik folgt der Art des **eingebauten Moduls** (`WeaponModels.Resolve`, `HardpointSet.Place`). Rumpfgeometrie unverändert: Turmsockel (Ring), Grundplatte des Schachtfelds, kurzer Stumpf der starren Waffe — jede trägt jede Optik. Keine neuen Daten in `ships.json` (pos/dir/size reichen; `size` bei Schachtplatten = [Breite, Tiefe]).

| Modul-Art ↓ / Stellung → | Turm / PD (Node `Turret_n` im Rumpf) | Schacht (Platte, Austritt `dir`) | starr (`gun`) |
|---|---|---|---|
| Laser / Massebeschleuniger | Turm, richtet sich aus | **Laufzeit-Turm** `Turret_n` auf der Platte (Achse Rumpf-oben, bei Bauchfeldern unten), richtet sich aus | starres Rohr (`gun_*`), Bogenstellung bleibt |
| Punktabwehr | Kuppel, richtet sich aus | Laufzeit-Turm | kleiner Laufzeit-Turm hinter der Mündung |
| Raketenwerfer | Schachtfeld auf dem Sockel, dreht nicht, schießt nach oben | Schachtfeld (wie bisher) | Werferkasten nach vorn (`dir`) |
| leer | Abdeckung | Abdeckung auf der Platte | nur der Stumpf |

Mündung und Richtung kommen immer aus dem aufgesetzten Modell (`Muzzle`/`Direction`); `TurretCount` zählt nur Stellungen, die sich gerade ausrichten (ein Werfer auf einem Turmsockel dreht nicht). Beim Tausch wird die Waffe samt Laufzeit-Turm entfernt und der Rumpf-Anker wiederhergestellt. Nebenbei: die Raketenplatten des Bollwerks lagen im Rumpf (z 1,42 unter der Oberseite) und sind jetzt auf den Rücken gesetzt (z 1,72). Prüfung: Selbsttest-Stufe 210 (Laser M auf den Bollwerk-Schächten, Werfer auf Pip-Turm und Keiler-Stumpf), `WaffenOptikTests`.

Tests `BauauftragTests` (19), Selbsttest-Stufe 209 (`SelfTest.Bauauftrag.cs`: „In Auftrag geben“ per Tipp, Teile per Debug, Montage, „Besitz“-Zeile,
„Abholen“ per Tipp).

## Schiffshändler (fertige Schiffe sofort, Nachschub über Bauaufträge an Werften)
Nutzerentscheidung: Händlerstationen halten fertige kleine Schiffe vorrätig, die der Spieler sofort kauft; was verkauft ist, bestellt der Händler an einer
Werft nach (gleiche Auftragsmechanik wie der Bauauftrag des Spielers) und lässt es überführen. Schalter `rules.shipDealers` (Code aus, Standardwelt an;
Werte in `Model/EconomyRules.ShipDealers.cs`), Logik `Simulation/ShipDealers.cs` (`ShipDealerSystem` im Sicherheitsmodul nach den Bauaufträgen,
Intervall 10; Nachbestellungen werden alle 100 Ticks geprüft), Dienst `Services/ShipStockService.cs` („shipstock“).

- **Wer, was** (Daten je Stationstyp, `dealerStock: { models, max }`; nur Klassen S/M, sonst `WorldFormatException`; Modelle, die ein Inhaltsschalter
  entfernt, fallen still weg): Handelsstation Kiebitz, Nomade, Maultier, Wächter (max 4; **Entscheidung:** Wächter als Begleitschiff, kleiner und billiger
  als die Hornisse); Kolonien Lastkahn, Spitzhacke (max 2); Kupferhütte, Stahlwerk, Titanhütte, Platinraffinerie je eine Spitzhacke (max 1);
  Gasraffinerie ein Gasschöpfer (max 1). Ziel je Modell 1; `max` begrenzt fertig + bestellt + unterwegs. Werften sind keine Händler. Stationen in
  Spielerbesitz (Spielerakteur oder Spielerfraktion) sind keine Händler.
- **Vorrat** (**Entscheidung:** leichter Datensatz `DealerStockItem` — Modell, Slots, Fit, gewürfelte Güteklasse, Einkaufspreis — kein Schiff: nicht
  simuliert, kein Unterhalt, nicht im Raum sichtbar). Anfangsvorrat beim Weltbau je Modell eins in Standard-Güteklasse (Einkaufspreis = Materialwert zu
  Basispreisen, keine Zufallszahl). Neu gebaute Händlerstationen (z. B. eine neue Hütte) beginnen leer und bestellen.
- **Kauf** (nur der Spieler; die KI kauft weiter an den Werften): sofort, Preis = Werftpreis des Spielers (`ShipPricing.PlayerPrice` über den
  Einkaufspreis, mit den Werten des gewürfelten Fits und der Beziehung zum Händler) × (1 + `dealerMarkup` 0,15), gerundet wie Schiffspreise; ohne
  Spielerpreise Einkaufspreis × 1,15. Geld an die Händlerstation, das Schiff liegt angedockt im Hangar des Händlers (Heimat = Händler), die Person
  steigt nicht ein. **Entscheidung UI:** kein eigener Dock-Bereich, sondern der Bereich „Werft“ mit dem Abschnitt „Sofort lieferbar“ (an Stationen ohne
  Werft heißt er „Schiffshändler“; docs/UI.md Abschnitt 11). Der Dienst hängt wie die Bar an jeder Station mit Händlerdaten (nicht in der Dienstliste).
- **Nachbestellung:** fehlt ein Modell (und `max` ist nicht erreicht), bestellt der Händler an der **nächsten erreichbaren Werft** (Sprünge, dann eigene
  Fraktion vor fremder, dann Id), die das Modell baut (Klasse, Forschung), eine Helling hat und von seiner oder einer befreundeten Fraktion ist
  (`CapitalOrders.YardUsable`: kein Krieg, nicht feindlich, nicht außer Gefecht). Die Handelsstation baut ihre Skiffs selbst (eigene Helling, kein
  Überführungsflug). **Höchstens eine Händlerbestellung je Werft.** Bestellung = `CapitalOrder` mit `Dealer` ≠ 0 (Fraktion 0): Werftpreis fest (KI-Kaufregel:
  Marktpreise × (1 + Montagegebühr)), **Anzahlung** `dealerDepositShare` 25 % aus der Stationskasse, Teile reserviert, Regalziele um den Rest gehoben, Montage
  je Klassengröße wie beim Spielerauftrag (S 240, M 480 Ticks). **Geldregel:** nur wenn Kasse − Anzahlung ≥ Betriebskapital (`WorkingCapital.Of`) +
  `dealerCashReserveShare` 1 × voller Werftpreis — sonst „Ausverkauft – Händler wartet auf Geld“.
- **Vorrang an der Werft:** Händlerbestellungen kommen nach Spieler- und KI-Aufträgen: sie nehmen keine Ware, die ein vorrangiger Auftrag dort noch braucht,
  und montieren erst, wenn kein vorrangiger vollständiger Auftrag auf eine Helling wartet (`PlayerShipOrders.Ahead`; umgekehrt zählt eine Händlerbestellung
  nie vor einem Spielerauftrag). Nur Hellingen, nie das Großdock (nur S/M). **Regalschutz** `dealerShelfKeepShare` 0,5: eine Händlerbestellung nimmt nur, was
  über der Hälfte des Grundziels im Werftregal liegt (Ziel ohne Auftragsaufschläge) — die KI-Flotte kauft weiter an der Werft (Messung unten).
- **Fertig:** Restzahlung aus der Händlerkasse (reicht sie nicht, wartet das fertige Schiff an der Werft — die Helling ist dann frei; Karte „fertig,
  Restzahlung offen“), Anzahlung und Rest an die Werft. Die **Güteklasse wird an der Werft gewürfelt** (gleiche Regel wie beim Kauf: reservierte Teile
  zählen wieder als Werftlager, bessere Module kommen zusätzlich aus dem Regal). Dann **Überführungsflug** (**Entscheidung:** echtes Schiff, Rolle
  `ShipRole.Ferry` (angehängt), Steuerer `Controller.None` wie herrenlose Schiffe — kein Wirtschafts-KI-Schiff, kein Auftrag, keine Flotte, keine
  Kapazität; Besitzer = Besitzer des Händlers; `ShipDealers.StepFerry` fliegt es mit `Travel.Start` zum Andockpunkt des Händlers, Fehlversuch → neu nach
  100 Ticks). Angedockt beim Händler wird es Vorrat (`Universe.RemoveShip(…, "dealer_stock")` — kein Abgang, das Schiff besteht als Vorratsposten weiter,
  wie das Verstauen im Träger). **Überfall:** Kaperer sehen es als Opfer mit `dealerFerryLootShare` 0,5 × Einkaufspreis als Beutewert; geht es verloren,
  verschwindet der Überführungsdatensatz (`DealerFerryLost`) und der Händler bestellt neu, sobald das Geld reicht. Verschwindet der Händler, bleibt das Schiff
  bei der Werft (`"dealer_lost"`); verschwindet die Werft oder wird sie unbrauchbar (Krieg), endet die Bestellung, Anzahlung zurück, Teile ins Regal.
- **Karte** (`ShipDealers.Status`): „Ausverkauft – bestellt bei Werft X (Teile 3/7 | Montage m:ss | fertig, Restzahlung offen)“, „– unterwegs von
  Werft X“, „– Händler wartet auf Geld“, „– Werften ausgelastet“ (jede passende Werft hat schon eine Händlerbestellung), „– keine Werft erreichbar“.
- **Speichern/Hash:** additiv (`SaveGame.ShipDealers`: Vorrat, Überführungen; `CapitalOrderEntrySave.Dealer`; `StationTypeSave.DealerStock`), v17 bleibt.
  Überführungen und Händlerbestellungen immer gehasht (wirken auf die NPC-Welt; Marke 0xE00A/0xD301), der Vorrat nur mit Spielerpolitik — ohne Kauf ist
  der Hash ohne Spielerpolitik gleich mit Schalter an und aus (solange keine neue Händlerstation entsteht). Regelschlüssel in der Migrationsbasis gestrichen;
  Rücknahme `SchiffshaendlerTests.RevertShipDealers` (zuerst in `SchutzKonvoiTests.RevertSchutz`).
- **Messung** (Balance Release, Standardwelt, `--shipdealers on|off`, Testkäufer `--dealerbuys N`: kauft alle N Ticks reihum ein Vorratsschiff, das
  Schiff verlässt die Welt sofort wieder). „leer“ = Anteil der Proben, in denen das Regal der drei Werften leer war.

  | Lauf | Käufe | bestellt/fertig/angekommen/verloren | Händlerkasse Mittel / Ende | Reaktor Mk1 leer / Ø Preis | Chem.-Antrieb M leer | Schild Mk1 leer | Urteil |
  |---|---|---|---|---|---|---|---|
  | 20 000 aus | – | – | 144 009 / 306 597 | 29 % / 921 | 14 % | 0 % | im Zielbereich |
  | 20 000 an | 0 | 2/2/2/0 (neue Hütten) | 143 969 / 309 795 | 29 % / 926 | 14 % | 0 % | im Zielbereich |
  | 20 000 an, alle 2000 | 10 | 11/11/11/0 | 147 367 / 285 759 | 32 % / 972 | 12 % | 14 % | im Zielbereich |
  | 20 000 an, alle 400, **ohne** Regalschutz | 44 | 35/31/30/1 | 161 954 / 313 452 | **75 % / 1 337** | 5 % | 0 % | **Fusionsreaktor Mk1 3,43× instabil** |
  | 20 000 an, alle 400, Regalschutz 0,5 | 30 | 18/14/11/1 | 146 269 / 271 589 | 12 % / 926 | 45 % | 0 % | im Zielbereich |
  | 60 000 aus | – | – | 270 827 / 362 868 | 10 % / 468 | 5 % | 0 % | im Zielbereich |
  | 60 000 an | 0 | 2/2/2/0 | 270 697 / 321 299 | 10 % / 498 | 5 % | 0 % | im Zielbereich |
  | 60 000 an, alle 2000 | 30 | 30/30/30/0 | 277 566 / 340 087 | 11 % / 566 | 4 % | 5 % | im Zielbereich |
  | 60 000 an, alle 400 | 130 | 130/130/129/1 | 273 518 / 345 040 | 4 % / 593 | 15 % | 0 % | im Zielbereich |

  Bausätze leicht/mittel nie leer (Preis leicht 300 → 286–451 bei 60 000). Händler gehen nicht pleite (Kasse wächst um den Aufschlag; „wartet auf Geld“
  im Mittel 0,3–0,5 Modelle). Ohne Regalschutz leerten die Händlerbestellungen beim Dauerkauf das Reaktorregal der Werften (75 % der Zeit leer, Urteil
  instabil) — deshalb `dealerShelfKeepShare` 0,5 (statt der Geldregel, die die Händler gar nicht bremste). Beim Dauerkauf (alle 400 Ticks = 100 s) begrenzt
  „eine Händlerbestellung je Werft“ den Nachschub („Werften ausgelastet“ im Mittel 4,5 Modelle). Rechenzeit unverändert (0,91–0,97 ms/Tick bei 60 000).
  Ohne Kauf ändert sich die NPC-Welt nur, weil neu gebaute Händlerstationen (Hütten) leer beginnen und bestellen (2 Bestellungen in 60 000 Ticks).
- **Bekannt / offen:** Der Händler übernimmt einen beim Überfall beschädigten Überführungsflug als vollen Vorrat (Hülle wird nicht gespeichert). Eine
  Überführung, deren Route dauerhaft gesperrt ist, wartet an der Werft (Neuversuch alle 100 Ticks, kein Abbruch).

Tests `SchiffshaendlerTests` (16), Selbsttest-Stufe 212 (`SelfTest.Schiffshaendler.cs`: Handelsstation, „Sofort lieferbar“, echter Tipp auf „Kaufen“,
Karte wechselt auf „Ausverkauft – …“).

## Wenden und Steuerdüsen

Designer-Rückmeldung: „Schiffe drehen zu schnell“, dazu „Schub an die Triebwerke anpassen“ und „Schub aus jedem Triebwerk, nicht nur mittig“.

- **Vorher (gemessen):** Spieler 3,2 rad/s = 183 °/s mit den Wendetasten (`AimAssist.PlayerTurnRate`), Autopilot bis 7/s Glättung; NPC im Gefecht 120 °/s
  (`CombatTurnRate`) für alle Klassen; Beschleunigen 40 / Bremsen 60 E/s² für jedes Schiff; Triebwerksleuchten nur nach Tempo; EIN mittiger
  Antriebsschweif (`CpuParticles3D`) für das Spielerschiff.
- **Regel `sizeTurnRates`** (Code aus = alt, Standardwelt an; `Model/EconomyRules.Handling.cs`, Reine Regel `Flight/ShipHandling.cs`): Drehrate nach
  Größenklasse (`sizeTurnDeg`) **S 120 · M 75 · L 40 · XL 25 °/s**. Gilt für die Wendetasten und den Autopiloten des Spielers, die Zielhilfe,
  die Gefechts-KI der NPC (`CombatPilotInput.TurnDeg`, von `CombatSystem` aus `Docking.SizeOf` gesetzt) und die Blickrichtung der NPC-Marker in der Ansicht.
  Das S-Schiff dreht damit auch 35 % langsamer als vorher der Spieler (183 °/s); ein Träger (XL) braucht 7,2 s für eine Wende (vorher 1 s).
- **Regel `thrustByMass`:** Beschleunigung = `accelPerThrustRatio` (5) × Schub/Masse, begrenzt auf 8…70 E/s²; Bremsen = 1,5 × Beschleunigung.
  Einheitsschiff (Schub/Masse 8) = 40/60 wie vorher; Falke (10) 50; Schwalbe (11,4) 57; Behemoth (4,4) 22; Zerstörer (3,2) 16; Träger (2,3) 11,5.
  Höchsttempo bleibt (`Collision.PlayerMaxSpeed` 45): Einheitsschiff 1,1 s bis Vollgas, Träger 3,9 s. Die NPC-Marker folgen den Legs der Simulation
  (konstantes Tempo) — dort zeigen Triebwerksleuchten und Düsen das aus dem sichtbaren Tempoverlauf (Anfahren/Abbremsen an den Wegenden).
- **Triebwerksleuchten nach Schub:** hell beim Beschleunigen (Schubanteil = Beschleunigung ÷ Höchstbeschleunigung), gedimmt (0,3) bei gehaltenem Tempo, **aus**
  beim Bremsen (Rückwärtsschub). Der Antriebsschweif des Spielers kommt aus **jeder** Düse des Modells (`engines` in ships.json: Mittelpunkt und Radius
  jeder nach hinten zeigenden Schubfläche, von `ship_models.engine_nozzles` aus dem Material „Engine“ des fertigen Rumpfs abgeleitet; Nomade 2, Bollwerk 3,
  Zerstörer 4, Leviathan 8), die Leuchtflächen am Modell sitzen ohnehin an jeder Düse.
- **Steuerdüsen (RCS), nur Anzeige** (`World/RcsThrusters.cs`): beim Drehen Wölkchen aus den Seitendüsen — Rechtskurve: Bug links + Heck rechts, Linkskurve
  gespiegelt; beim Bremsen aus den nach vorn gerichteten Düsen am Bug. Alle Wölkchen der Szene leben in einem MultiMesh (384 Plätze, ein Zeichenaufruf, ein
  geteiltes Material, kein Material je Schiff); nur Schiffe mit sichtbarem Modell (nicht Fern-LOD) feuern.
- **Modelle:** `ship_models.auto_rcs` setzt an Bug (80 % der Länge) und Heck (12 %) je Seite einen kleinen Düsenblock (Größe 2,4 % der Länge, halb im Rumpf) und
  am Bug je eine Frontdüse; vorhandene Blöcke (`thrusters(...)`) werden mitbenutzt statt verdoppelt. `build_ships.py` schreibt `rcs` (pos, dir, kind bow|stern|front)
  und `engines` in ships.json. Silhouetten, Größen, Materialanzahl unverändert; `verify_engine_symmetry.py`: 0 auffällig. Alle Schiffe neu gebaut.
- **Autopilot:** ein träges Schiff baut vor engen Kurven Tempo ab (Wendekreis v/ω gegen Wegpunktabstand), sonst kreiste es um den Wegpunkt.
- Tests `WendenTests` (Drehrate je Größe, Schalter aus = alte Zahlen, Schub nach Schub/Masse, Gefechtseingabe), Selbsttest-Stufe 216 (`SelfTest.Wenden.cs`).


## Schwenkbereiche und Turmachsen

Anlass: die Turm-Klipp-Prüfung (Bericht `kampfwerte/bericht.md` Abschnitt C, Blender-Messung `clip2.py`, 72 Winkel je Turm) fand versenkte Drehachsen
(Turm ragt nur zum Teil oder gar nicht aus dem Rumpf) und Bögen, in denen das Rohr in den eigenen Rumpf schießt. Der Nutzer hat die Empfehlung genehmigt.

**1. Geometrie (`tools/blender/ship_models.py`, `hp_turret`).** Neuer Parameter `lift` hebt die Drehachse entlang der Montageachse an (Blender-Einheiten);
die Mündung wandert mit. Angehoben wurden: Albatros (`carrier`) 5/6 (Seitentürme: Achse 1,8 nach außen und z 1,4 → 1,7, damit der Sockel über Zierleisten und
Flanke sitzt) und 9/10 (PD, +0,36), Leviathan 8/9 (statt Anheben nach außen versetzt: x 2,4 → 3,04, denn neben der Achse steigt eine Rumpfwand an; Anheben allein
verschlechterte die Körpertiefe 0,38 → 0,47), Mauersegler 4 (+0,17), Lastkahn 3 (+0,09), Behemoth 8 (+0,07), Lanze 5/7 (+0,30/+0,13), Bollwerk 5/6 (+0,56/+0,51),
Schatten 6 (+0,29). Alle acht Modelle neu gebaut (`build_ships.py --only …`), `ships.json` behält alle Einträge (nur Mündungs-/Positionswerte der Türme ändern
sich), `verify_engine_symmetry.py`: 0 auffällig, `godot-mono --headless --path godot --import` gelaufen.

**Messfehler im Bericht (korrigiert).** `clip2.py` drehte alle Türme um die Rumpf-Hochachse. Die Seitentürme des Albatros (Slot 5/6, Achse nach außen)
drehen im Spiel aber um ihre eigene Montageachse; die Kopie `kampfwerte/nachher/clip2.py` rechnet Seitentürme (Achse waagerecht) so. Die Vorher-Werte der Tabelle
sind mit derselben korrigierten Messung am alten Stand neu erhoben (`kampfwerte/vorher/`), daher stimmen die Albatros-Zeilen nicht mit dem Bericht überein
(dort „Sockel versenkt, 0° frei“; neu gemessen: Sockel 2,6 Turmgrößen tief im Rumpf, 0° frei – gleiche Aussage, andere Zahl).

Vorher → nachher (nur geänderte Türme; Achse = Deckversatz in Turmgrößen s, Körper = Tiefe des Sockels im Rumpf in s, Klipp/Strahl/frei in Grad von 360):

| Modell | Slot | Achse (s) | Körper (s) | Rohr klippt (°) | Strahl < 0,35 ME (°) | frei (°) |
|---|---|---|---|---|---|---|
| swift | 4 | +0.65 → -0.01 | 0.15 → 0.00 | 80 → 0 | 100 → 30 | 240 → 330 |
| hauler | 3 | +0.21 → -0.01 | 0.16 → 0.00 | 305 → 75 | 50 → 70 | 35 → 230 |
| behemoth | 8 | -0.23 → -0.37 | 0.14 → 0.09 | 180 → 0 | 0 → 0 | 180 → 360 |
| shadow | 6 | +0.90 → -0.01 | 0.23 → 0.00 | 15 → 0 | 15 → 0 | 340 → 360 |
| missile_boat | 5 | +0.74 → -0.01 | 0.13 → 0.00 | 0 → 0 | 260 → 5 | 100 → 355 |
| missile_boat | 7 | +0.35 → -0.01 | 0.00 → 0.00 | 0 → 0 | 265 → 0 | 95 → 360 |
| bastion | 5 | +0.56 → +0.00 | 0.13 → 0.00 | 205 → 0 | 30 → 5 | 140 → 355 |
| bastion | 6 | +0.49 → +0.00 | 0.13 → 0.00 | 0 → 0 | 10 → 10 | 350 → 350 |
| battlecruiser | 8 | +0.11 → -0.10 | 0.38 → 0.00 | 175 → 125 | 140 → 140 | 185 → 200 |
| battlecruiser | 9 | +0.09 → -0.12 | 0.38 → 0.00 | 175 → 120 | 145 → 140 | 185 → 200 |
| carrier | 5 | +3.48 → -0.09 | 2.62 → 0.00 | 360 → 0 | 235 → 0 | 0 → 360 |
| carrier | 6 | +3.48 → -0.09 | 2.62 → 0.00 | 360 → 0 | 235 → 0 | 0 → 360 |
| carrier | 9 | +0.66 → +0.01 | 0.37 → 0.00 | 255 → 115 | 320 → 130 | 15 → 205 |
| carrier | 10 | +0.66 → +0.01 | 0.37 → 0.00 | 255 → 115 | 320 → 125 | 15 → 205 |

Rest-Einschränkungen nach der Geometrie (Bögen unten): Lastkahn 3 (230° frei), Leviathan 8/9 (200°), Albatros 9/10 (205°), Leviathan 18/19 und 20, Zisterne 9,
Minizisterne 6, Bergeschiff 5.

**2. Schwenkbereich je Modell (Daten, Regel `rules.modelSlotArcs`).** `ClassSlot.Facing/Arc` hängt an der Schiffsklasse und gilt für alle Modelle der Klasse
(Lastkahn, Maultier, Kesselflicker teilen `light_freighter`). Neu: optionales Feld `shipModels[].slotArcs` (Slotindex → `{ "facing": bow|port|starboard|stern, "arc": Grad }`,
beide Teile optional, mindestens eines), das beim Anlegen von `Ship.Slots` die Klassenwerte überschreibt – in `ShipModel.ApplySlotArcs` (idempotent), aufgerufen
von `Ship.RecomputeStats` (Slotliste leer), dem Laden alter Schiffe ohne Slotliste, `ShipPurchase.Create` (alle Käufe und Nachbauten), Wracks (`Derelicts`), Bordjägern
und `DebugSpawn`. Bereits gespeicherte Schiffe behalten ihre Slotliste (alte Spielstände sind unwichtig). `WorldBuilder` prüft Slotindex (< Slotanzahl der Klasse),
bekannte Ausrichtung, Bogen in (0, 360] und „nicht leer“ (`WorldFormatException`). Das Feld steht im Save wie die übrige Slot-Registry (`ShipModelSave.SlotArcs`,
additiv, Save bleibt v17). Regel aus (Code-Vorgabe): `WorldBuilder` lässt die Einträge fallen, die Welt ist bitgleich (`SchwenkbereichTests`, Revert-Helfer
`SchwenkbereichTests.RevertSlotArcs` zuerst in `SchutzKonvoiTests.RevertSchutz`; die Migrationsbasis entfernt den Regelschlüssel).

Die Regel für den Bogen braucht keine Änderung: `TurretTracking.Advance` dreht nur innerhalb des Bogens um die Ausrichtung, `CanReach` liefert außerhalb
„außerhalb des Winkels“ (Waffentaste), `Gunnery.BayOf` liest dieselben Slotdaten.

Gesetzte Werte (nach der Achskorrektur neu gemessen, kleinerer der Werte von eingebauter und längster passender Optik, auf 5° abgerundet):

| Modell | Slot | Ausrichtung | Halbbogen | Messung (frei, °) | Klassenwert vorher |
|---|---|---|---|---|---|
| Zisterne `cistern` | 9 | Bug | ±100° | 205 | 360 |
| Minizisterne `mini_cistern` | 6 | Bug | ±130° | 265 | 360 |
| Bergeschiff `salvager` | 5 | Bug | ±120° | 270 | 360 |
| Einheitsfrachter 60 | 4 | Bug | ±150° | 315 | 360 |
| Lastkahn `hauler` | 3 | Bug | ±95° | 230 (neu nach Anheben) | 360 |
| Sturmvogel `destroyer` | 5 | Bug | ±150° | 315 | 360 |
| Leviathan `battlecruiser` | 8 / 9 | Backbord / Steuerbord | ±95° | 200 (neu nach Versatz) | Bug 360 |
| Leviathan | 18 / 19 | Backbord / Steuerbord | ±105° | 220 | 360 |
| Leviathan | 20 | Heck | ±110° | 305 | 360 |
| Albatros `carrier` | 3 | Bug | ±145° | 295 | 360 |
| Albatros | 9 / 10 | Steuerbord / Backbord | ±85° | 205 (neu nach Anheben) | 360 |
| Bollwerk `bastion` | 12 (PD) | Steuerbord | ±95° | 225 | 360 |
| Korsar, Wächter | 2 / 3 (starre Rohre `gun`) | Bug | ±45° | – | ±60° |

Leviathan 4/5: Klassenwert jetzt 360° (Turm statt feste Stellung), `slotArcs` des Modells setzt Bug ±120° (gemessen ±125°; nicht aufgeweitet) — Feuerbereich unverändert, die Bug-L-Türme richten sich sichtbar aus. Falke hat ±45° schon in der Klasse. Ohne Einschränkung bleiben Maultier,
Wächter-Turm, Hornisse, Keiler, Einheitsfrachter 100, Nomade, Kiebitz, Schatten, Kesselflicker, Mauersegler, Lanze, Bollwerk 5/6, Behemoth (Messung 330–360° frei).
Der Goldsucher (Slot 6 leer) hat keine Waffe. Prüfung im Spiel (Sichtprüfung) steht aus; das Messskript liegt unter `kampfwerte/nachher/clip2.py`
(`blender -b --python clip2.py`, 6 s) – Core liest keine GLBs, ein Test kann die Messung nicht halten.

## Waffensitz am Rumpf (Handytest „Raketenwerfer schweben“)

Messung mit `tools/blender/verify_weapon_mount.py` (`blender --background --factory-startup --python tools/blender/verify_weapon_mount.py -- [modell …]`; Umgebungsvariablen `MOUNT_ALT=<modul>` prüft ein anderes Modul auf jeder Stellung, `MOUNT_SEAT`/`MOUNT_SEATA` den Sitz).
Je Stellung im Standard-Fit wird die Waffe wie in `ShipModels.Bind` platziert (Turm/PD auf dem Turm-Node, Werfer als Schachtfeld, starre Rohre mit der Mündung auf der Stellung) und der kleinste Abstand zum Rumpf (Modelleinheiten, Halblänge 1; > 0,012 = schwebt) sowie die größte Eindringtiefe (> 0,08 = versenkt) gemessen. Turm-Sockel zählen zum Rumpf.

| Fall | Modelle | Ergebnis |
|---|---|---|
| Standard-Fit, alle Waffen-/Werferstellungen aller Modelle | alle | 0 schwebend, 0 versenkt (größte Tiefe 0,046) |
| Raketenwerfer auf starrer Bugstellung, **vorher** (Sitz 1 sz hinter der Mündung) | Falke 0,126 · Korvette 0,084/0,079 · Keiler 0,265 schweben; Wächter 0,080/0,066 versenkt; Korsar ok | 5 von 10 Stellungen auffällig |
| dasselbe, **nachher** (Sitz 2 sz = Rohrwurzel) | Falke, Korsar, Korvette, Keiler ok; Wächter Slot 3 Tiefe 0,071 (Toleranz 0,08) | 0 auffällig |
| PD/Turm auf starrer Bugstellung, Sitz 2,4 sz | Wächter 0,031/0,026, Korsar 0,014/0,017, Falke 0,019 schweben knapp (kleiner Sockel); Keiler Tiefe 0,063 | bekannte Randfälle, nicht im Standard-Fit |

## Polier: beweglicher Arm, schwebt an der Baustelle (Baustellen-Paket)
**Arm als Gelenkkette** (`tools/blender/ship_models.py` `foreman` mit Hilfsfunktion `arm`): drei eigene Nodes `Arm_1` (Oberarm, Gelenk auf dem Heck des Rückens), `Arm_2` (Unterarm, Ellbogen),
`Arm_3` (Greifer, Handgelenk); jedes dreht um seinen Ursprung um die Modell-Querachse (Nicken). Gefaltet wie bisher (Oberarm nach vorn, Unterarm zurück, Greifer nach hinten; Unterarm jetzt
7,2 statt 5,3 Modelleinheiten lang, damit der Greifer im Arbeitszustand vor den Bug reicht). `ships.json` trägt je Modell `arms` (Reihenfolge Schulter → Greifer, `pivot`, beim Greifer
`tip`); neu gebaut mit Blender 5.2 (`--only foreman`), danach `godot-mono --headless --path godot --import`.
**Ansicht** (`World/ShipModels.cs` `ShipVisual.AnimateArm`): Vorwärtskinematik — jedes Gelenk dreht um seinen Ursprung, die Kette trägt die folgenden Glieder mit. Ausgeklappt Schulter +26°,
Ellbogen +132°, Handgelenk −38° (positiv hebt die Bugrichtung), `ArmSeconds` 1,8 s sanft zwischen den Lagen, beim Arbeiten leichtes Zittern von Ellbogen und Greifer; Schweißlicht (OmniLight,
flackernd) und ein dünner Strahl von der Greiferspitze zum Baustellenrand, Funken über `Fx` (`SectorView.WeldSpark`); im Flug gefaltet, nach der Arbeit wieder eingeklappt.
`--model-shots` mit `MODELSHOT_ARM=open` zeigt den ausgeklappten Arm. **Schweben:** siehe docs/STATIONEN.md „Bauschiff schwebt“ (nur Ansicht, `BuilderWork`). Selbsttest-Stufe 280 prüft
Gelenkwinkel, Greiferspitze und Abstand zur Baustelle.

**Handytest-Nachtrag:** Die Bauanimation war fast nie zu sehen, weil der Arm nur in der kurzen Montagephase (`ConstructionAssemblyTicks` 200 ≈ 50 s, erst bei vollständigem Material) arbeitete. Jetzt arbeitet er sichtbar, solange der Polier an seiner (nicht aufgegebenen) Baustelle steht (`BuilderWork.Of`: `Working = !Abandoned`) — nur Darstellung.

**Handytest-Nachtrag 2 („Polier-Arm bewegt sich nicht beim Bauen“):** Auch ausgeklappt stand der Arm praktisch still — das ±4°-Zittern ist auf dem Handy unsichtbar, und der Materialstrom flog alle 2,4 s allein vom Greifer zur Baustelle („rübergeworfen“). Jetzt arbeitet der Arm die ganze Zeit durch: Schulter/Ellbogen/Greifer schwingen im Takt von `ArmWorkPeriod` (1,2 s) zur Baustelle und zurück (greifen und setzen, plus Zittern), und der Materialstrom (`SectorView.AnimateBuilder` → `MaterialPulse`, Kistenzahl = Zahl der noch fehlenden Waren der Stückliste) setzt erst im Takt des Arms ab — und nur, solange die Baustelle Material braucht (Montage ohne fehlende Ware: nur Funken und Schweißlicht). Selbsttest-Stufe 280 prüft die durchgehende Bewegung und das Absetzen im Takt.

## Abweichende Ausrüstung der KI
Nutzerwunsch: „NPC-Schiffe können per Zufall auch andere Module verbaut haben als normal.“ Schalter `rules.shipVariants` (Code aus = bitgleiche Welt, kein Zufallswurf;
Standardwelt an; Werte in `Model/EconomyRules.ShipVariants.cs`: `shipVariantChance` 0,3 je Schiff, `shipVariantMaxSlots` 2, `shipVariantTierSpan` 1). Logik `Simulation/ShipVariants.cs`;
`AbweichendeAusruestungTests.RevertShipVariants` ist die erste Zeile von `SchutzKonvoiTests.RevertSchutz`, `TestWorlds.Def` schaltet aus (Umgebung `SPACESIM_VARIANTS=on`),
`Main.RevertRangesForChecks` ebenso für die Prüfläufe (Selbsttest-Stufe 260 schaltet eigens ein). Balance-Werkzeug: `--variants on|off`. Save bleibt v17: der Fit steht schon im Spielstand; die Schlüssel stehen in der Strip-Liste der Migrationsbasis.
**Regel.** Ein Wurf über `Universe.Rng` (genau ein `NextDouble`, bei Regel aus keiner) entscheidet, ob ein neues KI-Schiff abweicht; dann werden 1..2 Slots getauscht
(Slot und Ersatz per `NextInt`). Getauscht wird nur ein Slot, der noch das Standardmodul des Modells trägt (also nicht von der Güteklasse verbessert, kein Bonusslot).
Ersatzmodul (`ShipVariants.Compatible`): gleiche Slotart und gleiche Modulgröße, Stufe höchstens ±`shipVariantTierSpan` daneben, gebautes Modul (hat `cost`), gleiche
Fähigkeiten (`grants`); Waffe: Rakete bleibt Rakete, Munitionswaffe bleibt Munitionswaffe (Laser ↔ Laser Mk2, Massebeschleuniger ↔ Mk2, Raketenwerfer untereinander — ein
Händler bekommt so nie plötzlich Munitionsbedarf); sonst gleiche Wertearten (Reaktor, Schild, Panzerung, Speicher, Abbauwerkzeug Laser 1/2/3 bzw. Bohrkopf/Schneidrad);
Antrieb: gleiche Treibstoffe (kein Ionenantrieb statt Chemie). Nicht getauscht werden Fracht (Händler behält seine Ladung), Hilfsslots (Sprung, Tarnung, Magazin, Kabinen,
Gegenmaßnahmen) und leere Slots. Danach muss der Fit `FitRules.Check` (Slotart, Größe, Energiebilanz) bestehen, alle Fähigkeiten des Werksfits behalten (Schürfer
Abbau, Kampfschiff Waffen, Bauschiff Bauwerkzeug), mindestens die Fracht des Werksfits haben und – beim Flottenkauf – die Kapazitätsprüfung `Fits` bestehen. Erforschung:
an der Werft gilt der Tech-Stand der Werft, ohne Werft nur freie Module (Stand der Standardwelt: nur Reaktor Mk3 und Bergbaulaser 3 sind gesperrt).
**Erzeugungsstellen** (alle KI-Schiffe; Spielerschiff, Startpakete, Spielerkauf, Bauaufträge des Spielers, Blaupausen, Leih- und Söldnerschiffe bleiben unverändert):
| Stelle | Weg |
|---|---|
| Gründerflotte `WorldBuilder` (Händler, Schürfer, Bauschiffe, Bergung) | im Gütewurf `RollFounderQuality` (ohne Material) |
| Polizei, Kaperschiffe, Kriegsschiffe Gesetzloser der Startwelt | `VaryFounder` (ohne Material) |
| Flottenkauf `FleetSystem` (Kauf, Fraktionskasse, Händlerfonds, Fonds-Bausatzkauf, Bausatz-Kopie) | `ShipQualityRoll.Roll(..., variants: true)` |
| Piraten im Versteck, Polizeikauf und Marine mit Modellwahl, Händler-Überführung | derselbe Aufruf |
| Polizeikauf und Marine mit festem Modell, Schmuggler, Baukolonne | `ShipVariants.ForPurchase` an der Werft |
| Banditenflotte, Wiederherstellung der Fraktion (`FactionViability`), Bordjäger der KI-Träger | `ShipVariants.ForSpawn` (ohne Warenverbrauch, die Kasse zahlt den Materialwert wie bisher) |
| Herrenlose (Pannen-/Schleppaufträge) | `ForSpawn`; ein verlassenes Schiff behält seinen echten Fit |
| Händler-Lager `ShipDealers` (Anfangsvorrat) | `ForSpawn`, Kosten nach dem tatsächlichen Fit; nachbestellte Schiffe über den Werftweg |
| Nicht verändert: Bauaufträge `CapitalOrders` der Marine (Teile fest reserviert), Tanker (Minizisterne), Söldner, Mietschiffe | – |
**Warenverbrauch.** An der Werft wird der Tausch im Gesamtbedarf gebucht (gleiches Muster wie der Gütewurf): das ersetzte Standardmodul wird nicht verbraucht, das
Ersatzmodul kommt als Modulware aus dem Werftlager — es muss dort liegen (sonst bleibt der Slot Standard) und der Kauf muss das Standardmodul überhaupt bezahlt haben
(reine Bausatz-Käufe tauschen nichts). Stückzahl bleibt gleich (−1/+1), `Missing(yard, Bedarf)` ist leer; der Preis wird wie bei der Güteklasse vor dem Wurf berechnet.
Ware entsteht nirgends aus dem Nichts.
**Anzeige.** Alles liest `Ship.Fit`/`Ship.Stats` (Hardpoint-Optik `HardpointSet.ApplyFit`, Kampfwerte, Schiffsmenü, Verkaufswert `Hangar`), nie das Modell. Neu: die Scanliste
nennt bei abweichenden KI-Schiffen „umgerüstet: <Modul>“ (`ShipVariants.ShortText`), `ShipVariants.Describe` liefert „Abweichend: X statt Y“ (Güte-Verbesserungen zählen nicht).
Alle tauschbaren Waffenmodule haben eine Optik in `assets/weapons/weapons.json`.
**Messung (Balance-Werkzeug, Standardseed, `--variants off|on`).**
| Lauf | Hash | Handelskapazität / Schürfen | Gefechte (Schüsse, Treffer) | Hinweise | Urteil |
|---|---|---|---|---|---|
| 20 000 aus | 917C4D4C41D74797 | 80,5/80 · 65,3/65 | 61 (1961, 56 %) | 17 | Preise im Zielbereich |
| 20 000 an | 55D1AD1C6F7CCCAD | 80,4/80 · 65,2/65 | 60 (1590, 55 %) | 17 | Preise im Zielbereich |
| 60 000 aus | 26C0ADDEE9E49DB8 | 80,5/80 · 65,3/65 | 160 (4790, 55 %) | 12 | Preise im Zielbereich |
| 60 000 an | 7E010401A6DCCFE8 | 80,4/80 · 65,4/65 | 166 (4328, 56 %) | 11 | Preise im Zielbereich |
Flottengröße und Kapazität unverändert, Gefechtszahl und Trefferquote gleich, Karte zusammenhängend, keine Preisentartung. Schalter aus: alle Referenz-Hash-Tests
der Kerntests bleiben grün (Wurf entfällt).
**Tests.** `AbweichendeAusruestungTests` (alle Modelle × viele Würfe gültig und rollentreu, Gründerflotte über 12 Seeds, Spielerschiff unverändert, Schalter aus = Chance 0 bitgleich,
Determinismus und Speichern → Laden → Fortsetzen, Werftkauf bucht die Tauschmodule, Lager ohne Ersatz bleibt Standard, Laufzeit-Schiffe gültig), Selbsttest-Stufe 260 (`SelfTest.Ausruestung.cs`).

## Modellprüfung: schwebende Teile

Anlass: „Einige Modelle haben die Fenster vom Modell fliegend getrennt und andere Punkte.“ Werkzeug `tools/blender/verify_attached.py`
(bpy/Blender 5.x, `…/bin/python tools/blender/verify_attached.py [--dir …] [--only …] [--lodtol …]`): je GLB werden die Dreiecke
über gleiche Eckpunktpositionen zu Inseln gruppiert; eine Insel (bzw. Gruppe aneinanderhängender Kleinteile) gilt als schwebend, wenn
ihr Oberflächenabstand (BVH) zum Hauptkörper > 0,004 Modelleinheiten ist und sie ihn nicht berührt/durchdringt. Gemeldet werden
Material, Größe, Lage, Abstand. Absichtliche Ausnahmen stehen mit Begründung in `tools/blender/attached_allow.json` (Wracks:
abgesprengte Teile; zerstörtes Tor; drehende Fräs-/Bohrwalzen `Rotor_*` mit Spiel zum Gehäuse bis 0,012). Exitcode 1 bei Befunden.
Fern-LODs (`ships_lod`) sind nicht Teil des Standardlaufs: die Dezimierung löst Kleinteile um bis 0,06 vom Rumpf (sichtbar erst ab
220+ Einheiten Kamerabstand); der Lauf geht mit `--dir godot/assets/ships_lod` (Toleranz `--lodtol` 0,03).

**Befunde vorher (Stand main 2531364): 320 schwebende Teile in 68 Modellen**, davon 62 `Window`-Flächen (Panoramafenster, Fensterbänder
der Stationen), 143 `HullDark` (Sensorboxen, Antennen, Turmsockel, Streben), 55 `Light`/20 `LightRed` (Baken, Positionslichter),
Accent-/Hull-/Panel-Platten, Rotoren. Betroffen u. a. alle Schiffe außer Skiff/Wasserwerke-Gruppe: bastion, battlecruiser (13),
carrier, destroyer, gunboat (11), warden, foreman, salvager, skimmer, pelikan, unit_*; Stationen: police_station (20), solar_plant (26),
titanium_works (14), electrolysis (13), trade_post (11), gas_refinery, platform_heavy (8, darunter 4 Fenster), headquarters, sector_hq,
build_site …; Tor `gate` (Innenring-Speichen hingen nur über den Zollgang, Spalt 0,1); Trümmer `container_tank` (Kennschild frei neben dem Gitter),
`missile` (Flossen 0,07 über dem Körper, 9 Teile); Waffen `laser_m`/`laser_l` (Aufsätze 0,02/0,09 über dem Gehäuse).
Jetzt: **0 Befunde** (Schiffe, Stationen, Tor, Trümmer, Waffen; nur die begründeten Ausnahmen oben).

Behoben an der Quelle:
- `stationkit.Builder._attach_floating`: Berührung nur noch bei echter Dreiecksdurchdringung (`_really_touch`, vorher zählte die
  Hüllquader-Überlappung langer Dreiecke), Einsinktiefe `_sink` (5 × Toleranz, höchstens 40 % der Teildicke; flache Teile wie Fenster/
  Leuchtflächen bleiben knapp über der Haut statt z-zu-fighten) und `_attach_cleanup` (Gruppen, die erst durch das Verschieben anderer
  Teile frei hängen, werden nachgezogen; Spiegelinseln bewegen sich weiterhin gleich). Das hat die meisten Fenster-/Lichter-/Sensorbefunde
  an allen Schiffen und Stationen erledigt (alle Schiffe, Stationen, Tor, Wracks, Waffen neu exportiert; Fern-LODs neu).
- `ship_models.socket_foot`: Turm-/PD-Sockel, unter denen die Rumpfhaut tiefer liegt (Verbreiterung, schräge Decks), bekommen einen Fuß bis auf
  die Haut; Manipulatorarm (`foreman`): Gelenkglieder werden so geschert, dass jedes Glied im nächsten Gelenk endet (Lücke zwischen Unterarm und Greifer).
- `station_models.police_station`: Türme auf den Zacken statt in den Tälern; `pirate_hideout`: Aufsätze der Flickplatten im Koordinatensystem
  der gedrehten Platte; `gate_model.rails`: Speichen Innenring → Schiene; `build_debris`: Kennschild und Raketenflossen sitzen am Körper;
  `build_weapons`: Aufsätze von `laser_m`/`laser_l` liegen auf dem Gehäuse.
- **Stationsgeschütze bleiben eingebrannt** (`hp_turret` mit `b.burn_guns`, `_burned_gun`): seit „Geschütze je Modul“ trägt `hp_turret` nur
  noch den Sockel, die Waffe kommt zur Laufzeit — aber nur für Schiffe (`SectorView` bindet bei Stationen bloß die Stellungen). Ein reiner
  Neuexport der Stationen hätte alle Rohre der Stationen (shipyard, headquarters, sector_hq, police_station, pirate_hideout, platform_*,
  bandit_seat) entfernt; mit der Option entsteht dieselbe Optik wie im alten Export, nur ohne die schwebenden Teile.
- `verify_stations.py` misst `pos` jetzt als Abstand zur Oberfläche (BVH), nicht zum nächsten Eckpunkt (Schachtfelder = flache Platten;
  Umgebungsvariable `STATIONS_DIR` für andere Verzeichnisse); verbleibende vier Befunde (Radius bandit_seat/sector_hq, Stellungszahl platform_heavy/shipyard) sind älter.
- Folge: durch das flachere Einsinken wurde der Falke 0,03 breiter (halbe Breite 0,658 → 0,685, `mounts.json` neu); der Schusslinien-Test
  `Schusslinie_AndereStellungUebernimmt` lag mit 40° genau an der Schwelle und prüft jetzt bei 45°. `mounts.json` enthält jetzt auch pelikan/shuttle.

Offen: Rotoren (`Rotor_*` bei prospector/quarry/rockbreaker_ii) haben absichtlich 0,004–0,012 Spiel; die Tor-Sektionen und Wracks
bleiben begründete Ausnahmen. Neu exportieren braucht Blender 5.x (bpy-Modul): `build_stations.py` wird mit `python … -- --only a,b …`
aufgerufen (nach dem `--` stehen die Optionen; `write_meta` baut zusätzlich alle übrigen Typen, daher ~30 min für alle Stationen).
