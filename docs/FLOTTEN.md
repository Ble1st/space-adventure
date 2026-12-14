# Flotten, Befehle, Patrouillen, Polizei (Planung)

**Status:** Lagekarte, Polizei, Fahndung, Piraten und abstrakte Begegnungen sind seit Phase 11 umgesetzt; Befehle mit Ausführern (Ebenen Notfall > Befehl > Automatik), Verbände, Verhaltensregeln, Befehlskapazität und die Spielerflotte mit Automatikaufträgen seit Phase 12 (siehe UMSETZUNGSPLAN.md, Abschnitt Phase 12). Offen: Polizei/Piraten über die Befehls-Ausführer, Blockade, Schleppen, echter Kampf. Baut auf [POLITIK.md](POLITIK.md) (Kontrollpunkte, Sperren) und [SCHIFFE.md](SCHIFFE.md) (Fähigkeiten, Aufgaben) auf.

## 1. Grundidee: ein Fundament für eigene Flotten und Polizei

Die Frage „eigene Flotten oder Polizeisystem?" ist **kein Entweder-oder**. Beide brauchen dasselbe:

- **Verbände** (mehrere Schiffe, ein Befehl),
- **Befehle** mit Ausführung und Verhaltensregeln,
- ein **Stärkemodell**, um Begegnungen aufzulösen,
- eine **Lagekarte** (wo ist es unsicher).

Der Unterschied liegt nur darin, **wer die Befehle gibt**:

| Betreiber | Gibt Befehle | Beispiel |
|---|---|---|
| Spieler | von Hand, über die Flottenoberfläche | „Eskortiere diesen Frachter", „Schürfe Eisen in Sektor B" |
| Fraktions-KI (Polizei) | ein Sicherheitssystem nach Lage und Budget | Patrouillen, Gate-Wache, Abfangen |
| Piraten (Gegenfraktion) | ein Raubsystem | Überfälle auf unbewachte Routen |

Daraus folgt für die Architektur: **Polizei ist keine Sonderlogik, sondern eine Fraktions-KI, die Verbänden Patrouillen- und Wachbefehle gibt**, mit denselben Befehlen, die der Spieler benutzt.

## 2. Bestehendes

`Ship.Order` ist ein `ShipOrder`-Record; es gibt bereits `TradeOrder`, `MineOrder`, `PatrolOrder(SectorId)` und `GoToOrder(StationId)`. Die beiden letzten werden noch nicht ausgeführt. `OrderSave` speichert Befehle als `Kind` mit drei Ganzzahlen. `Faction` hat `Relations` und `Territory`, aber keine Kasse. Der Name `FleetSystem` ist schon vergeben (er kauft Schiffe), deshalb heißt die neue Einheit **Verband** (Begriff in allen Dokumenten; „Flotte“ meint die Gesamtheit der Schiffe eines Akteurs).

## 3. Verband

Ein Verband ist eine Gruppe von Schiffen mit einem **Anführer**, einer Formation und einem gemeinsamen Befehl.

- **Planung einmal:** Der Anführer plant die Reise (`Travel.Plan`), die Mitglieder folgen mit Versatz. Das spart Rechenzeit, auch bei vielen Schiffen.
- **Bestand:** Neues Modell `Squadron` (Id, Besitzer, Anführer, Mitglieder, Befehl, Regeln). `Ship.Squadron` verweist darauf. Bewegung läuft weiter über `Universe.AddShip/StartTransit/FinishTransit`.
- **Tempo:** Der Verband fliegt mit dem langsamsten Mitglied.
- **Zusammensetzung:** Er braucht passende Fähigkeiten (Patrouille braucht `Combat`, Eskorte `Combat` und ein Begleitziel). Gemischte Verbände (ein Frachter mit Eskorte) sind erlaubt.
- **Auflösung:** Fällt der Anführer aus, übernimmt das nächste Mitglied; fehlt der Treibstoff, kehrt der Verband um.

## 3a. Referenz: Interstellar Pilot 2 und Verbände (entschieden)

Befund aus `~/ip2-decomp/docs/04-flotten-und-befehle.md` (Dekompilat-Analyse, zeigt Klassen und Felder, kaum Regeln) und dem Quellcode von `InterstellarPilot-OpenFrontier`:

- Die Flotte ist ein eigenes Objekt (`ModelFleet`) mit Heimatbasis, Strategie, Formation und Befehlsliste. Das Flag `ExcludeFromFactionAI` nimmt sie aus der Fraktions-KI.
- Limits: `Fleet.MaxFleetPilots = 8` (vermutlich Obergrenze je Flotte, nicht ausdrücklich dokumentiert), je Fraktion `MaxFleetUnitCount` und für KI-Gruppen `MaxGroupUnitCount`.
- Befehle: Bewegen, Patrouille, Handel (autonom und manuell), Abbauen, Plündern, Angreifen, Schützen, Wiederbewaffnen, Reparieren, Schleppen, Station bauen, Schiff verkaufen, Flotte beitreten, Erkunden, Passagiere, Kopfgeld, Heimkehr, Warten.
- Formationen: sechs feste Entwürfe (Linie, V, Stern, Box).
- „Hyperschlaf“: Flotten führen Befehle aus, während der Spieler weg ist; bei uns entspricht das `OfflineCatchUp`.
- Nicht belegt: ob und zu welchen Kosten der Spieler Flotten frei anlegen darf.

### Frei anlegen, aber begrenzt

**Frei** (kostenlos): Verbände anlegen, benennen, auflösen, zusammenführen; Schiffe zuordnen (`JoinFleet`); Befehle geben, soweit die Fähigkeiten reichen; Formation wählen (nur Darstellung ohne Wirkung auf die Simulation).

**Begrenzt:**
1. **Mitglieder je Verband:** höchstens 8 (Richtwert wie in der Referenz; Kapital- und Frachtverbände können später eine eigene Grenze bekommen). **Warum:** hält Rechenzeit und Bedienung klein.
2. **Befehlskapazität des Akteurs** (Anzahl Verbände und Schiffe) hängt von der Größe ab (Büro, Firmensitz, Hauptquartier, siehe POLITIK.md). **Warum:** die Obergrenze ist politisch und wirtschaftlich begründet.
3. **Heimatbasis:** Jeder Verband braucht eine eigene Station zum Tanken und Reparieren. **Warum:** sonst wären Verbände kostenlos und ohne Versorgungsweg.
4. **Unterhalt** für jedes Schiff, auch im Verband.
5. **Befehle nach Fähigkeit:** `Patrol`, `Escort`, `Blockade` setzen `Combat` voraus, `Mine` setzt `Mining` voraus. Gemischte Verbände (Frachter mit Eskorte) sind erlaubt; ein Befehl gilt für die Mitglieder, die ihn können, die übrigen folgen dem Anführer.
6. **Automatikauftrag:** Ein Verband ohne Befehl arbeitet im Rahmen seiner Fähigkeiten über das `JobAssignmentSystem`, mit Reichweite und Budget als Grenzen. Das ist das Gegenstück zu `ExcludeFromFactionAI`.

### Übernommen aus der Referenz

| Aus der Referenz | Bei uns |
|---|---|
| Heimatbasis je Flotte | ja |
| Autonome Befehle (Handel, Passagiere, Kopfgeld) | ja, als Automatikaufträge mit Grenzen |
| `Tow`, `Rearm`, `Repair` | ja, mit Rettungsdienst und Stationsdiensten |
| `Scavenge`, `ClaimUnit` | später, mit Wracks |
| `Explore` | später, wenn Sektoren verborgen sind |
| `JoinFleet` | ja |
| Feste Formationen | nur Darstellung |
| Persönlichkeitswerte der Fraktionen | ja, siehe POLITIK.md, Abschnitt 6 |
| Banditen-Fraktionen | ja, als Piraten |

## 4. Befehle

Befehle werden zu einer erweiterbaren Familie mit **Ausführern**, die man registriert (wie Systeme): `IOrderExecutor` pro Befehlstyp. Neue Befehle sind neue Ausführer, nicht neue Verzweigungen in zentralen Klassen.

| Befehl | Wirkung | Fähigkeit |
|---|---|---|
| `GoTo` (Ziel) | Fliegen, andocken | – |
| `Hold` | Position halten | – |
| `Patrol` (Sektoren, Route) | Runde fliegen, Kontrollen und Scans ausführen | `Combat` |
| `Guard` (Station, Gate, Sektor) | Bereich bewachen | `Combat` |
| `Escort` (Schiff oder Verband) | Begleiten und verteidigen | `Combat` |
| `Follow` | Folgen | – |
| `Trade` (Auftrag oder automatisch) | wie heute | `Cargo` |
| `Mine` (Gürtel, Ziel) | wie heute | `Mining` |
| `Build` (Baustelle) | Material liefern (siehe SCHIFFE.md) | `Construction` |
| `Blockade` (Gate) | Zugang verhindern | `Combat` |
| `Return` | Zur Heimatbasis, tanken, reparieren | – |

### Ebenen

Ein Schiff folgt immer der **höchsten dringenden Ebene**:

1. **Notfall** (Treibstoff leer, Hülle kritisch, Flucht): unterbricht alles.
2. **Befehl** (von Spieler oder Fraktion): gilt, bis er beendet oder ersetzt wird.
3. **Automatik** (`JobAssignmentSystem`): wählt nach Gewinn eine Aufgabe unter den Fähigkeiten, wenn kein Befehl vorliegt.

Das trennt Handbefehle von Autonomie und lässt NPCs und Spielerflotte dieselbe Maschine benutzen.

### Verhaltensregeln (Rules of Engagement)

| Regel | Bedeutung |
|---|---|
| `Passiv` | keine Waffen, flieht |
| `Verteidigen` | feuert nur, wenn angegriffen oder ein Schützling angegriffen wird |
| `Angriff` | greift Feinde und gesuchte Schiffe an (nur Fraktionen im Krieg oder Verbrecher) |
| `Feuer halten` | nie feuern, auch zur Selbstverteidigung (Schmuggel, Tarnung) |

### Speichern

`OrderSave` (`Kind`, A, B, C) trägt die neuen Befehle weiter, soweit drei Ganzzahlen reichen. Reicht das nicht, wächst das DTO um eine Liste. Dazu kommen `Squadron`-Liste und `Ship.Squadron`. Save-Version erhöhen, `UniverseHash` ergänzen.

## 5. Eigene Flotten des Spielers

- **Besitz:** Schiffe gehören einer Fraktion; für den Spieler braucht es die Spielerfraktion (POLITIK.md). Gekaufte Schiffe (`BuyShip`) sind ihre Flotte.
- **Bedienung auf dem Handy:** Eine Flottenliste (Schiff oder Verband wählen), ein Menü mit den wenigen Befehlen aus der Tabelle, Ziel per Tipp auf die Karte. Nicht mehr als drei Schritte bis zum Befehl.
- **Kosten:** Unterhalt (`UpkeepSystem`), Treibstoff, Reparatur. Die Flotte kostet laufend Geld, das sie durch Handel, Bergbau oder Zölle einspielen muss.
- **Automatik:** Ein Schiff ohne Befehl arbeitet im Rahmen seiner Fähigkeiten (Händler handelt, Schürfer schürft) und liefert Gewinn an den Spieler. Der Spieler gibt nur Richtung und Grenzen vor (Reichweite, Budget).
- **Ansicht:** Außerhalb des Spielersektors keine Physik, wie bei NPCs. Im Spielersektor zeigt `Materializer` die Verbände.

## 6. Polizei (Sicherheit der Fraktion)

### Lagekarte

Jede Fraktion führt pro Sektor ein **Sicherheitsniveau** und eine **Bedrohung**:

- Die Bedrohung steigt durch Vorfälle (Überfälle, Schmuggel, fremde Schiffe im Sperrgebiet) und fällt durch Patrouillen.
- Eine Statistik wie `EconomyStats` zeigt die Lage; sie ist zunächst reine Beobachtung.

### Zuweisung

Ein **`SecuritySystem`** verteilt die verfügbaren Polizeischiffe nach Bedrohung × Wert des Sektors (Handelsvolumen) auf Patrouillen- und Wachbefehle. Wie `FleetSystem` zieht es nach, wenn die Lage schlecht ist und die Kasse es erlaubt, und baut ab, wenn nichts passiert (Unterhalt). Polizeischiffe haben eine **Heimatstation** zum Tanken und Reparieren.

### Aufgaben

| Aufgabe | Mechanik |
|---|---|
| Scan | Kontrollpunkt-Prüfung (POLITIK.md) im Sektor, Entdeckungswurf gegen Tarnfeld |
| Zoll | Zahlung bei `Toll`-Politik; Einnahme für die Kasse |
| Abfangen | Schiffe mit Schmuggelware oder gesuchte Schiffe |
| Eskorte | Begleitschutz für Handelsrouten und Konvois |
| Gate-Wache | Gate bewachen, Sperren durchsetzen |

### Verbrechen und Fahndung

- Schiffe und Spieler haben pro Fraktion ein **Fahndungsniveau** („Heat"). Es steigt durch Verbrechen und fällt mit der Zeit.
- Folgen nach Stufen: Scan und Bußgeld, Beschlagnahme, Angriff auf Sicht, Kopfgeld.
- **Kopfgeld** zahlt die Kasse der Fraktion; Jäger (Spieler oder NPC) holen es sich. Das ist eine eigene Rolle.

### Piraten

Eine **Gegenfraktion** (Ausgestoßene) mit Räubern, die ihr Revier nach Beute wählen: unbewachte Routen mit wertvoller Fracht. Sie schwächen die Wirtschaft (verlorene Fracht), erzeugen Bedrohung und damit Nachfrage nach Polizei und Eskorten.

### Was die Polizei kann (entschieden)

| Fähigkeit | Was genau | Voraussetzung / Grenze |
|---|---|---|
| **Wahrnehmen** | Schiffe im Sektor, an Gates und Stationen entdecken | Sensorstärke gegen Tarnstärke; Treffer als Wurf über `Universe.Rng` |
| **Kontrollieren** | Fracht prüfen, Zoll kassieren, Lizenzen kontrollieren | nur an Kontrollpunkten oder nach dem Abfangen |
| **Abfangen** | Schiff stoppen, Frachtprüfung erzwingen | Schiff im Sektor, Patrouille in Reichweite, Stärke reicht |
| **Bestrafen** | Bußgeld, Beschlagnahme, Festsetzung, Kopfgeld | nur im Hoheitsgebiet und nach Fahndungsstufe |
| **Schützen** | Patrouille, Eskorte, Gate- und Stationswache | begrenzt durch Schiffszahl und Heimatbasis |
| **Durchsetzen** | Sperrstufen, Blockade, Sprungsperre | nur bei Kontrolle über den Sektor |
| **Helfen** | Havarierte Schiffe schleppen, Liegenbleiber retten | Rettungsdienst (Station, siehe STATIONEN.md) |

**Grenzen:** Die Polizei handelt nicht außerhalb des Hoheitsgebiets (nur Verträge oder Rechtshilfe), sieht nicht alles (Tarnfelder, fehlende Sensorabdeckung), ist nicht überall (jedes Schiff kostet Unterhalt und hat eine Heimatbasis) und straft nicht unbegrenzt (Beschlagnahmen belasten die Wirtschaft). **Warum:** Eine Polizei, die jedes Schiff immer entdeckt und überall wirkt, würde Schmuggel und Tarnung wertlos machen.

**Verbrechen und Folgen:**

| Verbrechen | Beispiel | Folge (Fahndungsstufe) |
|---|---|---|
| Zollhinterziehung | Gate ohne Zahlung passiert | Bußgeld (2) |
| Schmuggel | verbotene Ware an Bord | Beschlagnahme, Festsetzung (3) |
| Gebietsverletzung | gesperrten Sektor betreten | Abweisung, Bußgeld, Fahndung (2–3) |
| Flucht vor Kontrolle | Abfangen ignoriert | Fahndung erhöht, Angriff auf Sicht (4) |
| Piraterie | Frachter überfallen | Kopfgeld, Angriff auf Sicht (4) |
| Zerstörung | Schiff oder Station zerstört | Kopfgeld, Haftbefehl (4) |
| Unlizenzierte Tarnung | Tarnfeld im Hoheitsgebiet ohne Lizenz | Bußgeld, Beschlagnahme des Moduls (2–3) |

**Fahndungsniveau („Heat“):**

| Stufe | Name | Verhalten der Polizei |
|---|---|---|
| 0 | sauber | normal |
| 1 | auffällig | öfter gescannt |
| 2 | verwarnt | Bußgeld bei Kontrolle |
| 3 | gesucht | Abfangen, Beschlagnahme, Festsetzung |
| 4 | Staatsfeind | Angriff auf Sicht, Kopfgeld |

Das Niveau steigt durch Vorfälle und **fällt mit der Zeit** (Verfall), schneller bei bezahltem Bußgeld. Es gilt **je Hoheitsgebiet**, nicht global. Optional später: Bestechung gegen Gebühr mit Erfolgschance (bei Misserfolg steigt das Niveau), als Gegenmittel für Schmuggler.

**Simulation:** Kontrollen laufen an Kontrollpunkten ereignisbasiert (Durchflug, Andocken), Patrouillen würfeln in einem Intervall (LOD), wie oft sie ein Schiff im Sektor kontrollieren; die Rate hängt von Streifenzahl, Sektorgröße und Sensorstärke ab. Die Reaktionszeit ist die Flugzeit (`Travel.Estimate`) der nächsten Patrouille zum Vorfall; wer schneller wegkommt (Sprungantrieb), entkommt. Alles deterministisch über `Universe.Rng`.

### Polizeistufen, Zuständigkeit, Finanzierung

Die Stationsformen (Polizeiwache, Patrouillenbasis, Sektor-HQ) stehen in [STATIONEN.md](STATIONEN.md), Abschnitt 5; die Kontrollstufen in [POLITIK.md](POLITIK.md), Abschnitt 8.

| Stufe | Wer | Aufgabe |
|---|---|---|
| **Wache** (Stationssicherheit) | jede Station mit Dienst `police` | Zoll, Scan beim Andocken, Festsetzen, Kopfgeldbüro |
| **Sektorpolizei** | Sektor-HQ mit Patrouillenbasis | Patrouille, Gate-Kontrolle, Abfangen im Sektor |
| **Flottenpolizei / Marine** | Hauptquartier | Konvois, Verfolgung über Sektoren, Gegen-Piraten, Sperrdurchsetzung |

**Zuständigkeit:** Polizei handelt nur im eigenen Hoheitsgebiet.

| Gebiet | Befugnis |
|---|---|
| Eigener Sektor (Kontrolle) | volle Polizeigewalt |
| Eigener Sektor (nur Dominanz) | Scan, Zoll, Festnahme bei Haftbefehl |
| Verbündeter Sektor | Rechtshilfe, Verfolgung bis zur Grenze |
| Neutral oder umkämpft | nur Schutz eigener Konvois; Verträge möglich |
| Feindlicher Sektor | keine Befugnis |

**Warum:** Die Zuständigkeit verhindert, dass eine Fraktion überall Recht durchsetzt, und macht Grenzen spielerisch relevant.

**Finanzierung:** Zölle, Strafen und Steuern speisen die Fraktionskasse. Polizeischiffe verursachen Unterhalt, Treibstoff und Reparaturen und erzeugen damit echte Nachfrage nach Hüllenplatten und Treibstoff. **Warum:** Polizei als Kostenstelle begrenzt sie von selbst, denn sie wächst nur, wenn die Kasse es hergibt.

**Schutzverträge:** Kleinere Akteure ohne eigene Polizei können Sicherheit **mieten** (Söldner oder Schutz einer größeren Fraktion), gegen laufende Zahlung. **Warum:** Kleine bekommen einen Weg, ihre Stationen zu schützen, und es entstehen Beziehungen, die verschwinden, wenn man nicht zahlt.

**Fahndung** gilt je Hoheitsgebiet; Auslieferung nur unter Verbündeten.

### Verbände nach Größe

Die Zahl der Verbände und Schiffe je Verband hängt von der Größe des Akteurs ab (Befehlskapazität, siehe POLITIK.md, Abschnitt 7): Kleinfirma ein Verband, Firma bis zu drei, Konzern und Staat mehr, bestimmt durch Firmensitz oder Hauptquartier. **Warum:** Befehlsgewalt ist die Grenze der Macht; ohne sie wächst die Rechenlast mit jeder Flotte.

## 7. Begegnungen ohne Kampfsystem

Das Kampfsystem fehlt noch. Damit Polizei und Piraten trotzdem sinnvoll werden, gibt es eine **abstrakte Auflösung**:

- Eine Schnittstelle `IEncounterResolver`. Die einfache Variante vergleicht die **Stärke** beider Seiten (aus Modulen: Waffen, Schild, Hülle) und würfelt über `Universe.Rng`. Ergebnis: ein Schiff flieht, wird beschädigt, verliert Fracht oder wird zerstört.
- Im Spielersektor ersetzt später ein echter Kampf (Ansicht, Waffen, Schilde) diese Variante, und die Simulation übernimmt das Ergebnis. Der Core bleibt unverändert, weil nur der Auflöser wechselt.
- Das ist für NPC gegen NPC ohnehin der richtige Weg, weil ohne Physik außerhalb des Spielersektors nur ein Würfelwurf möglich ist.

## 7a. Eroberung (zunächst abgeschaltet)

Regel `rules.allowStationCapture` (JSON, im Save), **Standard aus**. Das Flag entspricht dem Szenario-Schalter `AllowStationCapture` der Referenz. Solange es aus ist, wirken Kriege nur über Sperren, Embargo, Blockade, Handel und Plünderung von Schiffen; Stationen werden weder erobert noch zerstört. Der Entwurf für später:

**Grundregel:** Erobern darf nur, wer mit dem Besitzer im Kriegszustand ist (Fehde: einzelne Stationen eines Akteurs, Krieg: auch Behörden, totaler Krieg: auch das HQ). Sonst ist es Piraterie.

1. **Belagern:** Der Verband sperrt Zufahrt und Versorgung; die Station verliert Nachschub, Kunden und Einnahmen.
2. **Niederkämpfen:** Hülle und Schild sinken (abstrakt über den Auflöser, später im Kampf). Wachen und Schiffe verteidigen.
3. **Wehrlos:** Bei null Verteidigung hat der Angreifer drei Optionen.

| Option | Folge |
|---|---|
| Erobern (Enterkommando) | Besitzer wechselt; die Station arbeitet weiter |
| Plündern | Fracht und ein Teil der Kasse wandern ab, Station bleibt beim Besitzer |
| Zerstören | Station verschwindet (`StationRemoved`), Rohstoffe als Beute |

**Folgen einer Eroberung:** Lager und Kasse bleiben zur Hälfte, der Rest ist Beute. Für eine Frist läuft die Produktion mit halber Leistung. Regierungsstationen (`Government`) sind nicht übernehmbar, nur zerstörbar oder entkernbar; ihr Verlust löst Regierungskrise oder Kontrollverlust aus. Kolonien erzeugen Unruhe und verkleinern den Bevölkerungspool. Eroberte Fabriken liefern nicht mehr an die alte Seite (Kriegswirtschaft, im Balance-Tool beobachten).

**Schutz gegen Weltuntergang:** Verliert ein Akteur die letzte Station, wird er ein **Exilakteur** (nur Schiffe, kann neu bauen). Die Schutzeigenschaften stehen in STATIONEN.md ("`Essential` aufgedröselt"): `Capturable`, `Destructible`, `Immortal`.

**Abhängigkeiten:** Kampf (oder der abstrakte Auflöser), Fraktionsverhalten, Stationsdienste und die Akteur/Fraktion-Unterscheidung.

## 8. Architektur

| Baustein | Aufgabe |
|---|---|
| `Squadron` | Verband (Anführer, Mitglieder, Befehl, Regeln) |
| `IOrderExecutor` + `OrderSystem` | führt Befehle aus, registriert pro Typ |
| `ThreatMap` / `SecuritySystem` | Lage und Zuweisung der Polizei |
| `IAccessCheck` / `CheckpointSystem` | Prüfungen an Kontrollpunkten (POLITIK.md) |
| `IEncounterResolver` | Auflösung von Begegnungen (abstrakt, später echter Kampf) |
| `WantedSystem` | Fahndungsniveau, Kopfgeld |
| Events | `PatrolScanned`, `ContrabandSeized`, `ShipIntercepted`, `BountyPaid`, `Raid` |
| Fraktionskasse (`Treasury`) | Quelle und Senke für Zölle, Strafen, Polizeikosten |

Alle in neuen oder bestehenden Modulen registriert (`DefaultModules()`), alle Zufallsentscheide über `Universe.Rng`, damit die Determinismus-Tests gelten.

## 9. Risiken

- **Eroberung** ist abgeschaltet; sobald sie eingeschaltet wird, gelten zusätzlich die Risiken aus Abschnitt 7a (Kriegswirtschaft, Kettenbruch).

- **Rechenzeit:** Scans und Patrouillen pro Tick wären teuer. Systeme laufen mit Intervall (LOD), Verbände planen einmal.
- **Wirtschaftlicher Schaden:** Zu viele Piraten ruinieren den Handel, zu viel Polizei die Fraktionskasse. Beides mit `tools/SpaceSim.Balance` messen (Verlustquote, Polizeianteil am Haushalt).
- **Fahndung:** Falsche Treffer und endlose Verfolgungen vermeiden: Mindestdauer, Verfall, Obergrenzen je Schiff.
- **Umfang:** Der Auflöser ist klein, das Kampfsystem ist groß. Deshalb zuerst abstrakt.
- **Abhängigkeiten:** Beziehungen, Zugangsmodell, Fähigkeiten und Schiffsmodule müssen vor Polizei und Piraten stehen.

## 10. Reihenfolge

1. **Befehls-Ausführer** (`IOrderExecutor`) für die bestehenden Befehle, Verhalten unverändert, dann `GoTo`, `Hold`, `Patrol`.
2. **Spielerfraktion und eigene Flotte** mit Automatik (Händler und Schürfer unter Befehl), Flottenoberfläche.
3. **Verbände** (`Squadron`), Eskorte.
4. **Lagekarte** (nur Beobachtung), dann `SecuritySystem` und Polizeischiffe mit abstrakter Auflösung.
5. **Fahndung und Kopfgeld**, Kontrollpunkt-Scans.
6. **Piraten** als Gegenfraktion.
7. **Echter Kampf** im Spielersektor als Ersatz des Auflösers.

## 11. Offene Entscheidungen

- Sollen Verbände schon vor der Spielerfraktion für NPCs (Polizei) kommen oder erst gleichzeitig?
- Soll es für den Spieler Polizeiarbeit geben (Kopfgeld, Eskortenaufträge) oder nur Besitz und Befehle?
- ~~Startet die Welt mit Piraten, oder entstehen sie durch Pleiten und Fahndung?~~ Entschieden (Phase 11): Die Welt startet mit einem gesetzlosen Akteur samt Versteck und drei Kaperschiffen.
- ~~Hat jede Fraktion eine eigene Polizeiflotte, oder teilen sich Verbündete die Lage?~~ Entschieden (Phase 11): eigene Polizei je Fraktion; die Lagekarte ist je Sektor (Sicht des Besitzers).
- Wie viele Verbände sind je Größenklasse erlaubt (Richtwerte: 1 / 3 / mehr)?

- Gemischte Verbände: erlaubt (Entscheidung steht in Abschnitt 3a); offen ist nur, wie Befehle an Mitglieder ohne passende Fähigkeit aufgeteilt werden.

## 12. Flottenbefehle des Spielers (Ausbau Punkt 1 und 1b)

Neue Befehle der eigenen Flotte, jeweils ein eigener Ausführer in der Registry (`OrderExecutors`), gespeichert als Befehlsart im `OrderSave` (additiv, Save bleibt v17, Codec `Persistence/FleetOpsCodec`), im Hash nur über Spielerschiffe (NPC-Schiffe tragen diese Befehle nie — die NPC-Welt bleibt bitgleich). Zielwahl im Flottenbildschirm in höchstens drei Tipps: **Schiff → Befehl → Ziel** (Ziellisten rein im Core: `FleetTargets`). Jeder Befehl zählt wie andere Einzelbefehle gegen die Befehlskapazität; die Verhaltensregeln gelten („Passiv“ und „Feuer halten“ greifen nicht an); unter der Rückzugsschwelle zieht sich ein Schiff zur Reparatur zurück (Notfall-Ebene), danach geht der Befehl weiter.

- **Angreifen** (`AttackCommand`): Ziel ist ein Schiff, eine Station oder ein Tor. Schiffsziel: das Schiff nähert sich bis 60 Einheiten und stellt das Ziel — es tritt dessen laufendem Gefecht auf der Gegenseite bei oder eröffnet ein Gefecht „Angriff“ (Begleit-Taktik). Verlässt das Ziel den Sektor, in dem es beim Befehl stand, ist es entkommen (dafür gibt es „Verfolgen“). Stationen und Tore: Anflug auf den Belagerungsabstand, dann Belagerung (bestehende Belagerung über `ISiegeTarget`; einer laufenden Belagerung tritt das Schiff auf der Angreiferseite bei). Erledigt, wenn das Ziel zerstört, ausgeschaltet, erobert oder weg ist; Verbandsmitglieder folgen danach wieder ihrem Anführer.
- **Verbrechen**: außerhalb eines Kriegs ist jeder Angriff ein Verbrechen mit derselben Meldung wie ein eigener Schuss (`Wanted.ReportAssault`, im Schutzradius einer Station „assault_station“, Stationen „assault_station“, Tore „assault_gate“ bei beiden Endfraktionen); eine Streife der Sektorfraktion greift mit der Antwortchance der Überfälle ein. Angriffe auf Gesetzlose und Kriegsgegner sind keine Verbrechen.
- **Verfolgen** (`PursueCommand`, jetzt auch für den Spieler): folgt dem Ziel über Sektorgrenzen (Reiseziel des Ziels) und stellt es in Reichweite; nach dem Gefecht geht die Verfolgung weiter. Ende: Ziel weg, Frist 2400 Ticks, oder der Sektor des Ziels ist für das Schiff gesperrt. Die NPC-Polizei behält ihren eigenen Zweig.
- **„Verband greift an“** (Flug, Zielkarte): rechts neben der Kontexttaste, zwei Tipps. Alle bewaffneten eigenen Schiffe im Verband des aktiven Schiffs und frei im Sektor bekommen den Angriffsbefehl auf das gewählte Schiff, die gewählte Station oder das gewählte Tor (`FleetAttack.OrderWing`).
- **Bergen** (`SalvageCommand`, braucht Bergungsgreifer und Frachtraum): leert Wracks und Behälter eines Sektors (Fracht, Module ab dem Mindestzustand), fährt die Beute zum besten Abnehmer, verkauft (Kasse des Besitzers, Rückkaufregeln) und wiederholt; ohne Wrack wartet es im Sektor.
- **Tor blockieren** (`BlockadeCommand`): ein bewaffnetes Schiff hält am Tor und greift jedes Schiff der gewählten Fraktion an, das im Umkreis von 80 Einheiten vorbeikommt. Nur im Krieg mit dieser Fraktion (Waffenstillstand: ruht; Frieden: erledigt) — also nie ein Verbrechen. Ohne Krieg zeigt die Zielwahl „nur im Krieg“.
- **Liefern** (`DeliverCommand`, Pendel): feste Route A → B mit fester Ware; Menge je Fahrt (voll, 10 … 200) und Einkaufsgrenze (wie bei Handel). Einkauf und Verkauf über die Handelsregeln des Spielers (`TradeActions`, Rückkaufdeckel). Nimmt B nichts oder hat A nichts, wartet das Schiff angedockt. Ziellisten: zuerst der Bedarf eigener Stationen, dann die besten Spannen bis zwei Sprünge. **Nachtrag 1c: Verlustschutz** wie beim Handel (Standard an, `DeliverCommand.AllowLoss` false): an A wird nicht gekauft, wenn B je Einheit (mit Rückkaufdeckel) nicht mehr zahlt, als der Einkauf an A kostet (mit Rückkaufboden) — Ereignis `TraderBuyRefused`, das Schiff wartet. Im Liefern-Bereich schaltet die Taste „Verlustschutz“ / „Verlust erlaubt“ (gleiche Einstellung wie „Verlustkauf“ bei den Grenzen) für die danach gewählte Route.
- **Sammelpunkt** (`RallyCommand`): links „mit“ tippen, dann Station wählen. Die Schiffe fliegen neben die Station (kein Andocken); sind alle da, bildet das zuerst gewählte Schiff den Verband. Geprüft vorab: mindestens zwei, höchstens die Verbandsgröße, freier Verbandsplatz der Befehlsstufe, kein Schiff schon im Verband. **Nachtrag 1c: Frist** (`rallyDeadlineTicks`, 2 400 Ticks = 10 min, im Befehl als `Until` gespeichert): danach bilden die angekommenen Schiffe den Verband (der Anführer, wenn er da ist, sonst das erste angekommene Schiff), wer fehlt, verliert den Sammelbefehl; sind weniger als zwei da, entsteht kein Verband und alle Befehle enden — niemand steht mehr dauerhaft über der Befehlskapazität. Die Befehlszeile nennt die Restzeit („· Frist 7:12“).
- **Konvoi** (`ConvoyCommand`): links „mit“ tippen, „Konvoi bilden“. Händler (Frachtraum) und Geleitschutz (bewaffnet ohne Frachtraum) bilden einen Verband; Anführer ist der langsamste Händler, er handelt automatisch in den Grenzen; die übrigen Händler übernehmen seine Kaufrunde (gleiche Einkaufs- und Verkaufsstation, gleiche Ware) und fahren sie mit dem Tempo des Verbands; der Geleitschutz begleitet den Anführer und tritt jedem Gefecht eines Konvoi-Schiffs im selben Sektor bei.

Bekannte Schwächen: Ein Schiffsangriff endet, sobald das Ziel den Sektor verlässt; „Verband greift an“ nimmt nur Schiffe im Sektor oder im eigenen Verband. Konvoi-Mitglieder fahren den Verkaufsweg mit eigenem Tempo (nur der Einkaufsweg nutzt das Verbandstempo). Bergen verkauft auch geborgene Module beim besten Abnehmer, nicht gezielt an einer Werft.

## 13. Fahrgäste und Personentaxi (Ausbau Punkt 14)

- **Passagierkabine** S (Utility-Slot, 2 Plätze, Leistung 1, Masse 1; Stahl, Elektronik, Hüllenplatten — Systemwerk) und M (Frachtslot M, 6 Plätze, Leistung 2,
  Masse 3 — Antriebswerk); Werftregale [1, 1] (gemessen: [1, 2] zog so viel Stahl/Elektronik in die Modulwerke, dass die Farmen im 20000-Tick-Lauf 18–20 % statt 12 % der Zeit ohne Wasser waren). `ShipStats.Passengers` = Summe der Plätze.
- **Mauersegler (Swift):** bekommt die Kabine S in seinen freien Utility-Slot (2 Plätze, Tempo bleibt über 10). Entscheidung zunächst: keine KI-Fahrgastaufgabe (seit dem
  „Linienverkehr der KI“ unten gibt es sie, mit eigenem Pendler-Modell statt des Mauerseglers); die Rolle des Mauerseglers ist das schnelle Fahrgast- und Eilschiff des Spielers (Eilfahrten haben die Frist 1,5 × Flugzeit).
- **Auftragsart „Fahrgast“** (`PassengerMission`, Schalter `missionPassengers`) an Stationen mit Taxi oder Hangar, nur am Dock: 1–3 Fahrgäste (selten 4–6), Lohn
  (60 + 25 je Flugminute) × Fahrgäste × Art-Faktor; Arten: normal, **Eilfahrt** (× 1,5, knappe Frist), **VIP** (× 2, +0,02 Ansehen), **Flüchtling** (× 2,5, nur
  an Stationen ohne Staatsfraktion; Kontrolle wie Schmuggel → Verbrechen „smuggling“), **Diplomat** (× 1,5, Ziel bei einer anderen Fraktion; +0,04 Ansehen bei
  beiden). Annahme braucht freie Plätze (laufende Fahrgastaufträge belegen sie). Im Lohn steckt ein Trinkgeld (25 %); jeder Hüllentreffer kostet ein Viertel
  davon — der Betrag geht an den Auftraggeber zurück (`PassengerTipLost`). Schiff verloren: gescheitert + zusätzlich −0,05 Ansehen. Ablieferung durch Andocken.
- **Flottenbefehl „Taxi fahren“** (`TaxiCommand`, Ausführer `TaxiExecutor`, Schalter `passengerTaxi`): eigenes Schiff mit Kabine; Umkreis wie die
  Handelsautomatik. Das Taxi fährt die **echte Fahrgastnachfrage**: es nimmt an Ständen im Umkreis die vorhandenen Fahrgast-Angebote an (Annahme als
  Flottenauftrag, `MissionRules.Accept(…, fleet: true)` — Missions-RNG, feste Zahl je Angebotstakt, Lohn aus Tagesbudget und verfügbarem Geld des
  Auftraggebers reserviert, keine Flüchtlinge) und liefert durch Andocken am Ziel ab. Kein neues Geld, kein Grundpreis je Sprung; Fahrgastziele haben
  eine Mindeststrecke (`passengerMinDistance` 500 oder anderer Sektor), der Grundlohn je Fahrgast ist 20 (der Rest wächst mit der Flugzeit).
  Flottenaufträge zählen nicht gegen die Höchstzahl laufender Aufträge des Spielers. Erste Fassung (Fahrgeld als neues Geld, Grundpreis 20 je Platz,
  Ziel nach Fahrgeld je Zeit) brachte im Pendel zwischen zwei nahen Ständen 300–500 Cr/min je 6-Platz-Schiff — verworfen.

### Linienverkehr der KI (Pelikan, Taxis) und Fahrgastbefehl

Nutzerplan „Fahrgastsystem mit sichtbaren Schiffen“. Schalter `rules.npcPassengers` (Code aus = bitgleich, Standardwelt an; Werte in `Model/EconomyRules.Passengers.cs`,
Inhalt `Content/PassengerContent.Strip`, Revert-Helfer `FahrgastLinienTests.RevertPassengers` als erste Zeile von `SchutzKonvoiTests.RevertSchutz`, `TestWorlds.Def` schaltet aus,
Umgebungsvariable `SPACESIM_PAX=on` zum Messen; die Migrationsbasis entfernt die Regelschlüssel und die Inhalte `liner`/`pelikan`/`shuttle`). Aus: kein Zustand, kein Zufall, die
Welt ist bitgleich (Balance 20000 Ticks 917C4D4C41D74797 und 60000 Ticks 1A81D2EF6572A719 = Stand vorher, `ab2d7e7`).

- **Aufkommen** (`Station.Waiting`, gespeichert und gehasht nur wenn > 0): bewohnte Stationen (`Passengers.IsInhabited`: fertig, andockbar, in Betrieb, Typ in `passengerStationTypes` —
  Hauptquartier, Sektor-HQ, Kolonie, Handelsstation, Planetenhandel, Werft, Forschung —, im Besitz einer KI-Fraktion vom Typ Staat/Gilde) sammeln Wartende nach ihrer Größe:
  Rate je Tick S 0,004 · M 0,01 · L 0,02 · XL 0,03, Höchstzahl 20/40/60/80; XS erzeugt nichts. Das Aufkommen ist **getrennt vom Auftragsbrett des Spielers**
  (`PassengerMission` liest `Waiting` nie): die NPC nehmen dem Spieler keine Aufträge weg (Test mit gleichen Angebotszahlen an/aus).
- **Linien** (`Universe.Lines`, `Model/PassengerLine.cs`, gespeichert als `SaveGame.PassengerLines`, gehasht wenn vorhanden): jede Staats-/Gildenfraktion richtet 1…`linesPerFaction`
  (3) feste Linien ein, nach Zahl ihrer bewohnten Stationen (`(n + 1) ÷ 3`, mindestens 1), insgesamt höchstens `maxLiners` (6). Entwurf (`PassengerSystem.Design`, reine Auswertung):
  Anker = die Station mit den wenigsten Linien (dann die größte, kleinste Id); Partner = beste andere Station in Reichweite höchstens `lineMaxHops` (3) Sprünge entfernt, Wert =
  Größe ÷ (1 + Sprünge), ein anderer Sektor zählt × 1,5 („gern über Tore“); die erste Linie einer Fraktion mit mindestens drei Stationen bekommt einen dritten Halt (Rundkurs).
  Fällt eine Haltestelle weg oder wird unerreichbar, wird die Linie eingestellt (`PassengerLineClosed`), ihr Schiff übernimmt später eine freie Linie der Fraktion.
  Fehlerrunde: verschwand die *nächste* Haltestelle zwischen zwei Wartungsläufen (Intervall), während das Schiff an der aktuellen wartete, warf `StepLiner` beim Nachschlagen eine
  `KeyNotFoundException`. Jetzt `TryGetValue`: die Linie wird sofort sauber eingestellt (`PassengerSystem.CloseLine`, gleicher Weg wie die Wartung), das Schiff wird frei (Auftrag weg,
  Fahrgäste aus). Die Welt ändert sich nur, wenn der Fall eintritt (Test `Linien_NaechsteHaltestelleVerschwindetWaehrendDesWartens_…`).
- **Linienschiff** (Rolle `Liner`, Modell **Pelikan**, Aufgabe „liner“): pendelt die Linie ab. An jeder Haltestelle steigen die Fahrgäste des Vorlaufs aus (`PassengersDelivered`),
  neue zu (`PassengersBoarded`); es wartet bis zur Auslastung `linerBoardShare` (0,75) höchstens `linerWaitTicks` (200) Ticks, danach fährt es weiter. Die Andock-Verweilzeit der Welt
  (`dockDwellTicks`) kommt dazu — im Spielersektor sieht man das Ein- und Aussteigen als Liegezeit am Andockpunkt. Tankstopps wie bei jedem KI-Schiff (`Refuel.PrepareTrip`).
- **Taxi** (Rolle `Taxi`, Modell **Pendler** = Mauersegler-Rumpf mit Kabine S, Aufgabe „taxi“): holt auf Abruf die beste wartende Gruppe ab (Wartende × Fahrpreis ÷ Zeit; mindestens
  `taxiMinWaiting` 3, Anfahrt höchstens `taxiMaxTicks` 900) und fährt sie zur nächsten anderen bewohnten Station innerhalb derselben Dauer. Das Ziel steht in `Ship.HomeBase`.
- **Fahrgeld ohne neues Geld:** `fare = passengerFareBase 10 + passengerFarePerTick 0,015 × Fahrzeit`; die **Abfahrtstation** zahlt es beim Zusteigen aus ihrer Kasse in die
  Betriebskasse des Schiffs — aber nur aus Kasse über der Reserve `passengerStationReserve` (300) und je Abfahrt höchstens `passengerPayShare` (25 %) davon; die Zahl der Zusteigenden
  richtet sich danach. Für die Station ist das ein Kapitalabfluss, kein Geschäftsverlust (`Profitability.Transfer`). Unterhalt, Steuer und Treibstoff zahlt der Betreiber wie jedes
  KI-Schiff (`IsEconomyAi` zählt `Liner`/`Taxi` mit). Test: Zusteigen bucht nur um (Summe aller Konten unverändert).
- **Flotte und Kauf:** Aufgaben `liner` (Grenze `maxLiners` 6) und `taxi` (`maxTaxis` 4) in `ShipJobs.Default`; `FleetSystem.Expand` überspringt beide, gekauft wird von der **Kasse der
  Fraktion, der die Linie gehört** (`PassengerSystem.BuyShips` → `FleetSystem.BuyForActor`, aus `BuyFromTreasury` herausgelöst: dieselbe Kaufwahl, Bausatz mittel und Module vom
  Werftlager, Güteklasse, `FactionViability.Spendable`; Mindestabstand `linerBuyCooldownTicks` 1500 je Linie; ein Taxi je Fraktion). Unrentable Schiffe laufen über die vorhandene
  Abgangsregel (Grund c, `Departures.ShipUnprofitable` ohne die Prüfung „kein Auftrag“, nicht mit Fahrgästen an Bord); der Kaufsperre `IdleRetiredTick` folgt `CanGrow`.
- **Überfall, Lösegeld, Verlust, Geleit:** Fahrgäste an Bord sind Beute (`ThreatMap.CargoValue` + `Passengers.RansomOf` = Fahrgäste × `passengerRansomPerPax` 30, höchstens die
  Betriebskasse); gibt das Linienschiff auf (`CombatSystem.Surrender`), zahlt es das Lösegeld aus seiner Kasse (`PassengerRansomPaid`, das Geld verlässt das Schiff, kein neues
  entsteht; die Täter bekommen es nur über die bekannte Hehlerei mit Deckel). Wird es zerstört, verliert die Betreiberfraktion `linerLossRelation` (0,05) Ansehen beim Täter
  (`Engage.Destroy` → `Passengers.OnLost`, Ereignis `LinerLost`). Geleit: eine Streife im Überfallbereich hilft einem Linienschiff mit Fahrgästen ohne Zufallswurf, sobald die
  Sektorgefahr (`ThreatMap.RiskOf`) `linerEscortRisk` (0,15) erreicht (`Passengers.PoliceAlways` in `Engage.StartRaid`).
- **Anzeige:** Zielkarte (Kapitänszeile) und Scan zeigen „Linie Alpha – Delta · 14/20 Fahrgäste“ bzw. „Taxi · 2/2 Fahrgäste“ (kürzere Formen für die 306-px-Zeile:
  `Passengers.DescribeOptions`); der Funk hat das Thema „Fahrplan erfragen“ bzw. „Ziel erfragen“ (`Hail` Schlüssel `schedule`: Linie, aktueller/nächster Halt, danach,
  Auslastung). Dabei zeigte sich ein Fehler im Funk: fremde Schiffe **unterwegs** wurden nach `Ship.Sector` (Abflugsektor) statt nach ihrer tatsächlichen Lage
  (`ThreatMap.Where`) beurteilt — ein durchfliegendes Linienschiff antwortete „Keine Verbindung“; behoben.
- **Wartende Linienschiffe (Korrektur nach den Merges):** das Warten an der Haltestelle ist Zustand (`LineId` + Verweilzeit `linerWaitTicks`), kein Auftrag. Früher legte `Park` einen `GoToOrder` ohne Reise (Parkauftrag gegen den Leerlauf-Abgang) — das verletzte die Invariante „GoTo nie ohne Reise“ (Tests „Geister-GoTo“). Jetzt ist `Order` an der Haltestelle null, und `Departures.ShipBankrupt` nimmt Linienschiffe mit gültiger Linie aus (die Rentabilitätsregel `ShipUnprofitable` galt für Linien/Taxis schon eigenständig).
- **Fahrgastbefehl des Spielers:** der Flottenbefehl „Taxi fahren“ heißt jetzt **„Fahrgäste befördern“** (`CommandNames`, Tastentext „Fahrgäste“) und steht für Schiffe mit Kabinen
  schon in den Hauptbefehlen des Flottenbildschirms (`FleetScreen.MainKindsFor`, ohne „Mehr …“); der Pelikan füllt damit seine 20 Plätze aus der echten Nachfrage (bestehende Taxi-Regel,
  Annahme von Fahrgastangeboten der Stände im Umkreis).

Messung (Balance-Tool `--passengers on|off`, Standardwelt, Samen der Standardwelt; Ausgabe `/home/gerd/.cache/pax/bal_*.txt`):

| | aus 20000 | an 20000 | aus 60000 | an 60000 |
|---|---|---|---|---|
| Hash | 917C4D4C41D74797 (= Stand vorher) | 5FCBA9EC3EA43496 | 1A81D2EF6572A719 (= Stand vorher) | 12F30FF49B4142AB |
| Linien / Linienschiffe / Taxis jetzt | 0 / 0 / 0 | 6 / 2 / 3 | 0 / 0 / 0 | 6 / 4 / 3 |
| Fahrgäste zugestiegen (Fahrgeld) | 0 | 2297 (28150 Cr) | 0 | 10400 (127873 Cr) |
| Geldmenge Stationen + Schiffe + Kassen | 1 956 522 | 1 994 152 | 2 916 238 | 2 950 561 |
| Kassenanteil an der Geldmenge | 23 % | 23 % | 29 % | 29 % |
| Handel / Schürfen (Kapazität) | 80,5 / 65,3 | 80,5 / 64,7 | 80,5 / 65,3 | 80,5 / 65,3 |
| Abgänge Händler/Schürfer je 5000 Ticks | Ø 0,25 | Ø 0,25 | Ø 0,08 | Ø 0,08 |
| Ø Preis/Basis aller Waren (Mittel der Spalten) | 0,95 | 0,93 | 0,62 | 0,66 |
| Passagierkabine S/M Preis/Basis | 0,9 / 0,9 | 0,9 / 0,8 | 0,6 / 0,6 | 0,6 / 0,7 |
| „Plätze voll“ der Lifecycle | 0 % | 16 % | 0 % | 49 % |

Die Preise bleiben im Zielbereich (alle Waren Ø 0,3–2,3 × Basis wie ohne Linien), keine Pleitewelle (Abgänge gleich), der Kassenanteil ist unverändert; Linienschiffe und Taxis
verließen die Welt in 60000 Ticks nie (keine unrentable Linie). Der Hinweis „Passagierkabine M/S: 0 Fahrten“ des Balance-Tools entfällt (Kabinen gehen jetzt zu den Werften). Im 20000-Tick-Lauf
stand einmal „Hüllenplatten 64 % am oberen Deckel“ am Hauptsitz einer Gilde (die Kabine M braucht 2 Hüllenplatten, drei je Pelikan) — im 60000-Tick-Lauf nicht mehr; beobachten. Der
Regalzielwert der Kabine M an den Werften ist [3, 3] (drei je Pelikan; [1, 1] vorher), der einzige Eingriff in die NPC-Wirtschaft außer der Zahlung des Fahrgelds.

**Nachtrag: trockene Farmen (Befund Test `Standardwelt_20000Ticks_WasserFuerBeideFarmen_…`, 18,0 % mit gegen 14,0 % ohne Linien, Grenze 17 %).**
Gemessen mit einer Messsonde über 20000 Ticks (Proben ab Tick 2000 alle 20 Ticks, vier Farmen, Saaten 0 = Standard und 1–7; Ausgaben `/home/gerd/.cache/wasser/probe.txt`).
Teilschalter am Standardseed: ohne Linien 14,0 %; `maxLiners` 0 (Taxis bleiben, kaufen aber ohne Linie nichts) = ohne Linien (bitgleich); `maxTaxis` 0 = 16,9 %; Regal Kabine M [1, 1] 15,4 %;
Fahrgeld 0 (`passengerPayShare` 0) 23,7 % — also kein Ursachenpfad über Fahrgeld, Treibstoff (Treibstoffbestand je Station Ø 150,3–151,5 in allen Läufen) oder Kauf aus der
Fraktionskasse. Die Streuung je Saat ist groß: trockene Proben je Saat 0–7 mit Linien 18,0/15,1/20,0/10,8/16,8/10,6/19,0/17,7 % (Ø 16,0), ohne Linien 14,0/12,0/19,6/11,5/17,0/16,9/23,8/15,7 % (Ø 16,3).
**Ergebnis: die Linien haben keinen messbaren systematischen Einfluss auf das Wasser** (Ø 16,0 gegen 16,3 %); der Standardseed war mit 18,0 % ein Ausreißer der Zufallsfolge (Pelikane verschieben nur Zeitpunkte:
die Eislieferungen an die Wasserwerke blieben ähnlich — Alpha 4675 gegen 3857, Borealis 4247 gegen 4457 —, aber bei den Wasserwerken Borealis/Aurelia war der Eisbestand in 175/250 statt 23/128 von 901 Proben leer).
Der Grundwert um 16 % liegt dicht an der Grenze 17 %, deshalb wurde die Wasserbasis gestärkt statt die Grenze zu lockern:

- **Zweites Wasserwerk in Alpha** (Station 96 „Wasserwerk Alpha II“, Typ `water_plant`, geschützt, bei (−60, 105) nahe dem Eisgürtel (−80, 80); `maxStations` 79 → 80, Lebenszyklus-Spielraum wie vorher).
  Verworfen: größerer Wasserpuffer der Farmen (Ziel 150 / Bestand 300; Ø 15,6 %, Standardseed 21,3 %), weniger Linienschiffe (`maxLiners` 4, Standardseed 18,1 %), längere Kaufsperre (5000 Ticks, unverändert 18,0 %).
- Zurücknahme für ältere Tests: `TestWorlds.RevertWaterStart` (entfernt Station 96, `maxStations` − 1) steht in `TestWorlds.Def` und als erste Zeile von `SchutzKonvoiTests.RevertSchutz`;
  die Referenz-Hash-Tests und die älteren Kalibrierungen bleiben so unverändert. Tests, die die Standardwelt direkt bauen und auf die Zufallsfolge ohne die Station kalibriert sind (Bautests, Zu-Fuß-Schürfen, Welle A/P, Langlauf `EconomyFixTests` — dort war die Kupferhütte am Standardseed 33 % leer, Saaten 1–3 ohne Hinweis), nehmen sie mit `TestWorlds.DefaultWithoutWaterStart`/`RevertWaterStart` zurück; Tests mit `maxStations`-Rechnung zählen die Station mit. Der Wassertest misst jetzt **mit** Linien und mit dem zweiten Wasserwerk (der Notbehelf `RevertPassengers` ist entfernt, Grenze 17 % unverändert).

| 20000 Ticks, Standardseed | Linien an, ein Wasserwerk (vorher) | Linien aus | Linien an, zweites Wasserwerk (jetzt) |
|---|---|---|---|
| trockene Farm-Proben | 650/3604 = 18,0 % | 506/3604 = 14,0 % | 472/3604 = 13,1 % |
| trockene Proben Ø Saaten 0–7 | 16,0 % | 16,3 % | 13,9 % |
| Nahrungsexport | 16570 | 16947 | 17427 |
| Treibstoff im Markt (Ø je Station) | 151,5 | 151,1 | 151,2 |
| Fahrgäste zugestiegen | 2183 | 0 | 1691 |
| Fahrgeld gesamt (Cr) | 292665 | 0 | 247772 |

Balance-Tool (Release, 20000 Ticks, Standardseed, `/home/gerd/.cache/wasser/bal_neu.txt`): „Preise im Zielbereich“, Karte zusammenhängend, keine Pleitewelle, Exportsenken wie vorher (nur Exportnachfrage-Hinweise).

Lieferbarkeit des Pelikans je Werft: Messtest `FahrgastLinienTests.Inhalt_PelikanWirdImLaufBeiWerftenLieferbar_Messung` (Ausgabe im Testprotokoll). Mit 6 Linien und 20000 Ticks
Laufzeit stehen 6 Linienschiffe und 3 Taxis (Standardwelt, Samen 11: nach 5000 Ticks 1, nach 10000 2, nach 15000 3 Linienschiffe, die übrigen folgen im Takt des Werftlagers). Im Balance-Lauf (anderer Samen und Namen) waren es nach 20000 Ticks 2/6 und nach 60000 Ticks 4/6 Linienschiffe: die Lieferbarkeit des Pelikans an den Werften begrenzt den Aufbau, nicht die Nachfrage.

Tests: `FahrgastLinienTests` (Inhalt/Fit/Tempo/Plätze, Werftregale, Aufkommen, Linien, Betrieb mit Taxis, Geldfluss ohne Schöpfung, Abgang, Lösegeld/Verlust/Geleit, Anzeige deutsch und
englisch, Determinismus, Speichern/Laden bitgleich, Schalter aus bitgleich); Selbsttest-Stufe 290 (`SelfTest.PassengerLines.cs`: Pelikan unterwegs, Zielkarte/Scan/Funk, „Fahrgäste“ in den
Hauptbefehlen, echter Tipp, Fahrgeld kommt an), `LastStage` 290; ui-check-Zustände `flug-linienschiff-ziel`, `kz-flotte-fahrgaeste`.

## 14. Lücken gegenüber Interstellar Pilot 2: Umladen, Umbenennen, Statistik

- **Fracht umladen** (`Trading/CargoTransfer.cs`, rein, keine Kosten, kein Zufall): zwischen zwei Schiffen des Spielerakteurs im selben Sektor, beide nicht unterwegs und nicht im Gefecht, entweder an derselben Station angedockt oder beide frei im Raum höchstens 40 m auseinander. Menge je Ware begrenzt durch den freien Platz der Zielform (`Ship.FreeUnits`, versiegelte Auftragsfracht belegt mit); versiegelte Auftragsfracht selbst wird nie umgeladen. Ereignis `CargoTransferred`. Oberfläche: Schiffsmenü → „Inventar“ → Abschnitt „Umladen“ (Zielschiff antippen = nächstes, je Ware −/+/Max/„Umladen“); im Hangar „Fracht umladen“ auf der Karte des aktiven Schiffs, wenn ein zweites eigenes Schiff dort liegt.
- **Umbenennen**: eigene Schiffe (`Ship.CustomName`, gespeichert, nicht gehasht — nur Anzeige; `ShipNames.Display` = „Name (#Nr)“ bzw. „#Nr Modell“; höchstens 24 Zeichen, leer = zurück zum Modellnamen), Schiffsmenü → „Übersicht“ → Feld + „Umbenennen“. Eigene Fraktion: Name (2–32 Zeichen, nicht gleich dem eines anderen Akteurs) und Kürzel (genau drei Zeichen A–Z/0–9, eindeutig unter allen Akteuren) über `PlayerIdentity`; „Politik → Deine Fraktion“ → „Name/Kürzel ändern“. Eingabe über Godot-`LineEdit` (virtuelle Tastatur auf Android, `Ui/Kit/KitLineEdit`).
- **Spielerstatistik** (`Model/PlayerStats.cs` auf dem Spielerakteur, geführt von `PlayerStatsSystem`, eigenes Modul zuletzt): Zu- und Abgänge der Kasse, höchste Kasse, Handelserlös/-ausgaben, Verkäufe/Einkäufe, abgebautes Erz (auch Kontaktabbau des Spielers, jetzt als `OreCollected` gemeldet), umgeladene Fracht, Abschüsse mit eigener Beteiligung, verlorene eigene Schiffe, Kopfgelder, erfüllte/gescheiterte Aufträge, Sektorwechsel; Spielzeit aus dem Tick. Die Statistik entsteht erst beim ersten Spielerereignis, wird additiv gespeichert und nur mit Spielerpolitik gehasht — die NPC-Welt bleibt bitgleich (Balance 20000 Ticks: 1099FCA5A206E3D8 vorher und nachher). Laufen mehrere Läufer auf derselben Welt, zählt nur der zuletzt angemeldete. Oberfläche: „Politik → Statistik“.

## Söldner per Comms (Lücke gegenüber Interstellar Pilot 2)

- Schalter `rules.mercenaries` (Code aus, Standardwelt an). Comms → Reiter „Aufträge“ → Abschnitt „Söldner“: je Anbieter (Gilden-Fraktionen und aufgestiegene Unabhängige, bekannt, nicht im Krieg, Beziehung ≥ `mercenaryMinRelation` 0) „Anheuern“ für 1 oder 3 Tage (`mercenaryDays`), Schlüssel `merc:hire:<Akteur>:<Tage>`; laufende Verträge mit „Entlassen“ (`merc:end:<Schiff>`). Höchstens `mercenaryMaxActive` 2 gleichzeitig.
- Das Schiff (`mercenaryModel` „corvette“ = Hornisse) gehört dem Anbieter, Rolle `Fighter`, Steuerer KI, Start an der erreichbaren, nicht feindlichen Station mit Hangar mit den wenigsten Sprüngen (bei Gleichstand eine des Anbieters). Es begleitet das aktive Spielerschiff über den vorhandenen `EscortCommand` (verteidigt nach den Einsatzregeln wie jede Eskorte; wechselt der Spieler das Schiff, folgt es dem neuen). Kein eigenes Schiff: nicht im Besitz, nicht verkaufbar, nicht umrüstbar, keine Befehle; sein Wrack enthält keine Module (kein Gratis-Material durch Abschuss — die Zufallsziehungen bleiben gleich).
- **Sold:** `mercenaryFeePerDay` 400 Cr je angefangenem Spieltag im Voraus aus der Spielerkasse in die Kasse des Anbieters (`TreasuryIncome` „mercenary“). Entscheidung: **keine Schulden** — reicht die Kasse für den nächsten Tag nicht, endet der Vertrag („broke“). Begründung: ein Söldner arbeitet nicht auf Pump, und laufende Kosten sollen den Spieler nicht unbemerkt ins Minus ziehen (anders als Liegegebühr/Miete, die an ein eigenes Schiff gebunden sind).
- **Ende** (Ablauf, Kasse leer, Entlassen): `ReturnCommand` zur Startstation, danach verlässt das Schiff die Welt (`DepartureReason.Returned`, Detail „mercenary“). Zerstört: Vertrag endet, bezahlte Tage verfallen.
- `MercenarySystem` (Orders-Modul, Intervall 10): ohne Vertrag nichts, kein Zufall — die NPC-Welt bleibt bitgleich. Verträge additiv gespeichert (`SaveGame.Mercenaries`), gehasht nur wenn vorhanden.

## 15. Piloten, Ränge und Rangliste (Lücke gegenüber Interstellar Pilot 2; eigener Entwurf)

Schalter `rules.pilotRanks` (Code aus, Standardwelt an; `Model/EconomyRules.Pilots.cs`). **Entscheidung:** reine Anzeige/Statistik — Rang und Wertung
wirken auf nichts in der Simulation (keine Boni, keine Preise, keine Freischaltungen); die NPC-Welt bleibt bitgleich (Balance 20000 Ticks mit und ohne
Schalter gleicher Hash).

- **Spielerpilot** (`Pilots/PilotBook`): Name aus dem Welt-Seed (eigener Name `PlayerStats.PilotName` gewinnt), prozedurales Porträt (`PortraitSpec`, in
  Godot `Ui/Kit/PilotPortrait` als Schichten gezeichnet: Hintergrund, Anzug, Gesicht, Haare, Augen, Narbe, Helm, Abzeichen — keine Bilddateien).
  Wertung = Abschusspunkte + 5 je erfülltem Auftrag + 10 je Kopfgeld − 15 je Verbrechen − 20 je verlorenem Schiff (nie unter 0). Abschusspunkte =
  Stärke des Ziels bei voller Hülle/Schild × 2, Gesetzlose und Gesuchte × 1,5. Abschüsse, Verluste, Aufträge und Kopfgelder kommen aus der bestehenden
  Spielerstatistik (`Actor.Stats`); neu dort nur `KillPoints`, `Crimes` (ein Vergehen bei mehreren Behörden im selben Tick zählt einmal), `RankSeen`
  und `PilotName` (gespeichert additiv, gehasht nur mit Spielerpolitik und nur wenn gesetzt).
- **Ränge** (allein aus der Wertung): Anwärter 0, Kadett 25, Fähnrich 75, Leutnant 150, Oberleutnant 300, Hauptmann 500, Kommandant 800,
  Geschwaderführer 1200, Kommodore 1800, Admiral 2600. Aufstieg = großer Hinweis „Beförderung: …“, Abstieg kleiner Hinweis (`PilotRankChanged`).
- **NPC-Kapitäne**: KI-Polizei, Kriegsschiffe, Kaperer und Söldner haben einen benannten Kapitän; Name, Porträt und Grundwertung (nach Rolle + feste
  Streuung) folgen rein aus Welt-Seed und Schiffs-Id (kein `Universe.Rng`). Abschüsse zählt `PilotSystem` (eigenes `PilotModule`, zuletzt) aus
  `CombatExited` — Schütze = letzter Treffer (flüchtig), sonst erster aktiver Gegner — in `Universe.Captains` (gespeichert, **nicht** gehasht: kein
  System liest es). Gefallene/ausgemusterte Kapitäne mit Abschüssen bleiben (höchstens 60) in der Rangliste.
- **Oberfläche**: Kommandozentrale „Politik → Rangliste“ (`PilotsScreen`): Profilkarte (Porträt, Name, Rang, Punkte, Fortschritt, Platz, Abschüsse,
  Abschusspunkte, Verluste, K:D, Aufträge, Kopfgelder, Verbrechen) und die obersten 12 Plätze (der Spieler zusätzlich, wenn weiter unten). Zielkarte
  (Kräftezeile, wenn frei) und Funkfenster nennen bei Schiffen mit Kapitän „Kpt. Rang Name“ (kürzere Formen, mit der Schrift gemessen).
- Tests `PilotenTests` (9), Selbsttest-Stufe 167 (`SelfTest.Pilots.cs`).

## 16. Welle D: Versorgung der Spielerflotte und Nachschub an eigenen Stationen

Anlass: Spielerbot (`--s4 --supply --wellec`, Schürfer, Seed 9, Spielstand bei Tick 260 000) erreichte nach Welle C 9 Sektoren und brach bei Tick ≈ 660 000
auf 2 Sektoren ein; die Kasse fiel in sechs Spielstunden von 2,4 Mio. auf 0. Schalter in `Model/EconomyRules.WelleD.cs` (Code aus, Standardwelt an,
`WelleDTests.RevertWelleD`).

**Ursache Treibstoff (gemessen, Bot-Auswertung `treibstoff.txt` je Modell/Befehl/Stunde).** Nicht die Kampfschiffe: 98 % der Treibstoffkäufe der Flotte
fielen bei Handels- und Schürfautomatik an (Großschürfer allein 62 %), zum normalen Preis (Ø 33–48 Cr/E, Treibstoff ≈ 1×). Ab Stunde 40 verdreifachte sich
die getankte Menge (4 000 → 12 000–16 000 E/h) bei gleicher Schiffszahl: die Schürfautomatik (`MinerSystem.BestMine`) rechnete den Treibstoff gar nicht und
fuhr mit Großschürfern (Radius unbegrenzt) quer über das gewachsene Reich. Als die Kasse leer war, tankten die Schiffe je Fahrt nur noch den Bedarf (30 % der
Kasse als Vorratsbudget), kamen leer an und kauften zum doppelten Preis nach — Notkauf bis 280 000 Cr/h, die Einnahmen gingen vollständig darin auf.

**Abhilfe (Spielerwege, KI unverändert).**
- `playerMinerFuelCost`: eigene Schürfschiffe ziehen die Treibstoffkosten der Runde (Anflug + beladene Fahrt × Treibstoffpreis, je Einheit der Ladung) vom
  Wert ab, wie die Handelsautomatik.
- `playerTankReserve`: eigene Schiffe tanken an einer Tankstelle mindestens bis zur Reserve (75 % des Tanks), auch mit kleiner Kasse.
- Befehl **„Versorgen“** (`fleetSupply`, `SupplyCommand`, `Simulation/Orders/SupplyExecutor.cs`): ein eigenes Schiff mit Frachtraum (Tanker Zisterne,
  360 flüssig) gibt aus seiner Fracht Treibstoff in den Tank, Munition ins Magazin und Raketen in den Schacht der eigenen Schiffe seines Verbands (folgt dem
  Anführer) bzw. seines Sektors (Reichweite 60, alle 20 Ticks, Ereignis `FleetSupplied`); fehlt ihm, was die Flotte braucht, kauft er an der nächsten
  Station nach (Spielerkasse, Marktpreis) und kehrt zurück. Logistik statt geschenktem Treibstoff: der Tanker kauft zum Marktpreis.
- `playerWaitForSupplier`: hat ein eigener Versorger im Sektor die Sorte an Bord, wartet ein eigenes Schiff, statt doppelt teuer nachzukaufen.
- Anzeige „Treibstoff Flotte“ in „Meine Fraktion“: Kosten des letzten Spieltags je Spielstunde, davon Notkauf (`PlayerIncome.FuelText`).
- Nicht gewählt: Tanken zum Grundpreis an eigenen Behörden. Die Messung zeigte, dass nicht die Kampfflotte tankt; Grundpreis aus dem Nichts wäre geschenkter
  Treibstoff.

**Großkampfschiff-Regale (Punkt 2).** `idleShelfKeepLargeYard`: ungenutzte Werftregale der großen Module (`yardLargeModuleKeys`) senken ihr Ziel nicht unter
den Welle-B-Wert 2. Damit nimmt die Werft vom Spieler 6 Laserkanonen M an (3 × Ziel); der Schlachtkreuzer ist über Spielerlieferung baubar (Test).
Die KI liefert ihn nie von selbst (0 % lieferbar über 400 000 Ticks, zwei Raketenwerfer Mk2/Punktabwehr Mk2 mit Ziel 1 fehlen) — das bleibt Spielerweg.

**Schatten kaufbar (Punkt 3).** `idleShelfKeepKeys` (Reaktor Mk2, Triebwerk M, Universalfrachtraum 60, Sprungantrieb, Tarnfeld): auch diese Werftregale
bleiben am Typziel. Werft-Sonde (`--probe werft`, 400 000 Ticks NPC-Welt): Schatten lieferbar vorher Delta 30 %, Hephaistos 56 %, Vesta 55 % der Proben
(meist fehlte Reaktor Mk2, Ziel durch Ungenutztheit auf 1 gesunken) → nachher 96 % / 97 % / 98 %. Ändert die NPC-Welt erst nach 20 000 unbewegten Ticks
(20 000-Tick-Hash unverändert; 60 000 Ticks Preise im Zielbereich, Verlustquote 0,25 → 0,29 %, keine Pleiten).

**Nachschub an eigenen Stationen (Punkt 4).** Gemessen am Spielstand: alle eigenen Behörden hatten 0/8 Hüllenplatten, Kasse 19–271 Cr, Regalpreis 400 Cr
(Knappheitsdeckel) — Händler meiden Spielerstationen nicht, die Station kann nur nicht zahlen (KI-Behörden stützt `SubsidySystem`). `playerStationFunding`:
alle 50 Ticks füllt die Spielerkasse die Kasse eigener Versorgungsstationen (Typ mit Reparatur oder Nachladen) bis zum Wert der fehlenden Regalware auf
(höchstens 6 000 Cr je Station und Tag, nie unter den Behördenvorrat der Welle C, Umbuchung `StationCashMoved`). Nach 2 000 Ticks hatten die Behörden
5–7 von 8 Hüllenplatten. Eigene Stationen ohne Handelsdienst nehmen Lieferungen des Spielers über „trade“ an. Munitions-/Raketenregale eigener Stationen mit
Nachladedienst: Ziel mindestens 120 / 30 (`playerStationAmmoTarget`/`MissileTarget`; ein großes Schiff fasst ein Vielfaches des alten Regalziels 8) — nur an Spielerstationen, die KI-Regale
(Ziel 8) bleiben, weil höhere Ziele die Munitionsherstellung der ganzen Welt anheben würden.

**Bot-Lauf (Spielstand bei Tick 260 000 → 900 000, `--s4 --supply --wellec --welled`, Schürfer Seed 9).** Vorher (Welle C): Spitze 9 Sektoren, ab Tick
≈ 660 000 Einbruch auf 2, Kasse 0; Flottentreibstoff 420 000–700 000 Cr/h, Notkauf bis 280 000 Cr/h (2,3 Mio. gesamt). Nachher: 10 Sektoren ab Tick
733 200 und bis zum Ende gehalten (Ziel „10 Sektoren“ erreicht), Flottentreibstoff 70 000–160 000 Cr/h in jeder Stunde, Notkauf 128 Cr über den ganzen Lauf,
Kasse am Ende 71 000 Cr (der Bot baut weiter Handelsstationen, 315 eigene am Ende — der Rückgang kommt aus Bau, Behörden und Flottenabgabe, nicht aus Treibstoff).
Ab Start (900 000 Ticks): Treibstoff 60 000–130 000 Cr/h, Notkauf 8 400 Cr gesamt; Spitze 7 Sektoren, am Ende 4 (Kriegsverluste und Behördenunterhalt).
Offen: der Bot nutzt „Versorgen“ noch nicht; die Kampfflotte brauchte ihn im Lauf nicht (kein Treibstoffmangel an der Front).

## 17. Welle F: Treibstoffvorrang der Spielerflotte

Befund (Probe `fueltrace`, Spielstand Test 8 A bei Tick 700 000, Kasse ≈ 0): ein Frachter mit kritischer Hülle lag an einer Reparaturstation, konnte
nicht zahlen; die Notfall-Ebene beendete sich sofort, der Handelsbefehl startete neu, der Händler kaufte 1–2 Einheiten Notbenzin zum doppelten Preis,
flog los und wurde im nächsten Tick vom Notfall wieder angehalten — jeden Tick. Dazu reichte ein Notkauf nur für die Luftlinie (die geplante Strecke
ist länger) und das Tanken nahm nur 30 % des Bargelds. Probe `fuelwhy` (6 000 Ticks): 1 390 Notkäufe, 114 000 Cr Notbenzin.

Regeln (`playerFuelPriority`, `playerFuelDebtLimit` 5 000 Cr, `playerStrandedWaitTicks` 200; nur Spielerschiffe, NPCs unverändert):
- An einer Tankstelle tankt ein Spielerschiff mindestens bis zur nächsten anderen Tankstelle (geplante Strecke × 1,25 + 2) bzw. zur Reserve der Welle D —
  dieses Pflichtmaß notfalls auf Schuld bis zur Grenze; erst danach der Vorrat aus dem Tankbudget.
- Ein Notkauf kauft auf einmal genug bis zur nächsten Tankstelle (geplante Strecke mit Aufschlag) oder gar nichts; geht nichts, wartet das Schiff
  200 Ticks (`FleetShipStranded`, Meldung höchstens einmal je Spieltag und Schiff).
- Lässt sich ein Notfall nicht lösen (Reparatur/Treibstoff unbezahlbar), bleibt das Schiff im Notfall und wartet; Handel und Schürfen ruhen, der Befehl
  wird nicht jeden Tick neu gestartet.

Gemessen (`fuelwhy`, gleicher Spielstand): Notkäufe 1 390 → 2 (114 000 → 576 Cr in 6 000 Ticks), normale Käufe 19 000 → 94 000 Cr, Kasse min −4 985
(Schuldgrenze). Tests `WelleFTests`.

**Bot-Lauf (Spielstand Test 8 A bei Tick 600 000 → 820 000, `--s4 --supply --evlog --richgate 1000000 --austerity 4 --nodonate`, nachher mit `--wellef`).**
Vorher: Notbenzin 3,14 Mio Cr (≈ 205 000 Cr/h), normaler Flottentreibstoff 1,24 Mio (≈ 81 000 Cr/h), Kasse am Ende 16 Cr, 3–4 Sektoren gehalten,
1,39 ms/Tick. Nachher: Notbenzin 0 Cr, Flottentreibstoff 1,16 Mio (≈ 76 000 Cr/h), Steuern 1,62 → 1,94 Mio, Kasse am Ende 629 635 Cr, 4 Sektoren
durchgehend, 0,71 ms/Tick (die Notkauf-Schleife kostete auch Rechenzeit).

## 18. Welle G: gemeinsamer Angriff (Sammeln vor der Belagerung), Versorger holt Raketen

Befund (Sonnet-Test 8, Proben `siegefly`/`siegerally`, Antriebswerk Hephaistos mit 7 000 Hülle, 8 Kampfschiffe drei Sprünge entfernt): einzeln
erteilte Angriffsbefehle lassen jedes Schiff mit eigenem Tempo losfliegen (Ankunft im Zielsektor über 443 Takte gestreut); ein Verband erteilte den
Angriff nur dem Anführer, die übrigen folgten ihm — das Führungsschiff kam allein an und stand im Feuer der Geschütze. Erst „Sammelpunkt“, dann
Angriff: Station fiel in 566 Takten, kein Schiff verloren, Ankunft gleichzeitig.

- **Regel** (`siegeMuster`, Code aus, Standardwelt an; `Simulation/Orders/SiegeMuster.cs`): bekommen mindestens zwei eigene Schiffe zusammen einen
  Angriffsbefehl auf eine Station oder ein Tor — „Angreifen“ an einen Verband im Flottenbildschirm (jedes kampffähige Mitglied bekommt ihn, die übrigen
  folgen dem Anführer) oder „Verband greift an“ auf der Zielkarte —, fliegt jedes zuerst zu seinem Platz um einen **Sammelpunkt** im Zielsektor:
  außerhalb der Geschützreichweite des Ziels und der verteidigenden Stationen dort (+ `siegeMusterMargin` 40), auf der Seite des Eintrittstors der
  Gruppe. Angriff, sobald `siegeMusterShare` (75 %, aufgerundet, mindestens zwei) dort ist oder nach `siegeMusterTicks` (2 400 = 10 min). Kein Zufall,
  Zustand nur im Befehl (`AttackCommand.Group/MusterUntil/Muster`, additiv gespeichert und gehasht). Läuft schon eine Belagerung mit eigenen Schiffen,
  treten neue gleich bei. Schiffsziele bleiben wie bisher (bewegen sich).
- **Anzeige:** Flotte „Sammelt sich vor X (n/m da, Angriff ab k · spätestens m:ss)“, Meldung beim Befehl („… sammeln sich vor X (außer
  Geschützreichweite) — Angriff, sobald k da sind …“) und beim Start („Gruppe gesammelt (n von m) — Angriff auf X beginnt.“).
- **Versorger holt Raketen** (`supplyAllGoods`): der Versorgungsbefehl (Welle D) fuhr nur für Waren mit Bedarf ≥ 10 Einheiten und wählte nach
  Einheiten — ein leergeschossener Raketenwerfer (6 Raketen) löste nie eine Fahrt aus. Jetzt je Ware eine Mindestmenge (Raketen 1, Munition 5,
  Treibstoff 10) und Rangfolge nach Wert (Einheiten × Basispreis).
- **Eigene Stationen handeln immer** (`ownStationsAlwaysTrade`): mit eigener Spielerfraktion gab es keine Lücke (Fahndungen gehen nie an die eigene
  Fraktion); ohne sie (`playerOwnFaction` aus) verweigerte die eigene Station dem Staatsfeind den Handel — jetzt nicht mehr.
- Tests `WelleGTests`; Selbsttest-Stufe 178 (zwei echte Tipps „Verband greift an“ → Sammeln → gemeinsamer Angriff). Spielerbot: gemeinsamer Angriff
  vor jeder Belagerung (Standard an, `--nomuster` aus), `--welleg` überträgt die Regeln auf ältere Spielstände.

**Bot-Lauf** (Spielstand Test 8 D bei Tick 500 000 → 900 000, `--s4 --supply --evlog --richgate 1000000 --austerity 4 --nodonate --wellef
--banditonly`; vorher ohne Welle-G-Regeln mit `--nomuster`, nachher mit `--welleg`): Belagerungen begonnen 20 → 21, Belagerungsrunden 65 → 28
(je Belagerung 3,3 → 1,3), eigene Schiffsverluste 44 → 2, Kampfschiffe am Ende 9 → 55, gehaltene Sektoren am Ende 8 → 10. Banditen: vorher fiel
der Sitz elfmal (nur ausgeschaltet, Abgrund wechselte zwischen herrenlos und Banditen hin und her) und Abgrund wurde erst über 14 Baustellen im
Fenster gehalten (Kampagne erledigt bei Takt 614 553); nachher fiel der Sitz einmal (Takt 517 201, zerstört), Abgrund war herrenlos und ab Takt
527 050 Spielersektor bis zum Ende, Kampagne erledigt bei 518 007. 15 Sammelbefehle mit 62 Schiffen, gewartet zusammen 9 386 Takte.


## 19. Welle H2: ehrliche Befehlsgrenze, Messung Durchgangsrecht und Contest-Deckel

**Befehlsgrenze** (Regel `fleetCapacityHonest`, Code aus, Standardwelt an; `Model/EconomyRules.WelleH2.cs`, `Simulation/Orders/HonestCapacity.cs`):
`Commands.Give` ignoriert `ignoreCapacity` für freie Spielerschiffe (nicht im Verband, kein Bordjäger) — ein **neuer** Einzelbefehl kommt nur bis zur
Kapazität, ein laufender Befehl darf wie bisher geändert werden. Damit gilt die Grenze überall: „Verband greift an“ und `SiegeMuster.Order` zählen die
freien Plätze vorab (Sammelgruppe = wirklich beauftragte Schiffe), die Meldung nennt den Rest („n Schiffe ohne freien Einzelbefehl – erst einen Verband
bilden“), die Taste zählt nur die erlaubten Schiffe; der Sammelpunkt prüft vorher, dass seine Sammelbefehle (Einzelbefehle bis zur Verbandsbildung) in
die Kapazität passen, sonst abgewiesen; der Konvoi bildet den Verband vor den Befehlen (unverändert, zählt über den Verband); ein übernommenes Pannenschiff
folgt nur mit freiem Einzelbefehl. Verbandsmitglieder zählen über den Verband. NPC-Befehle (Polizei, Piraten, Banditen, Söldner, Träger, Herrenlose) sind
nicht betroffen. Der Spielerbot gibt seine Befehle nur noch in der Grenze (Sammeln, Nachschub, Wachen, Angriffe). Tests `WelleH2Tests`, Selbsttest-Stufe 180.

**Messung H1/H2 im Bot** (`tools/SpaceSim.PlayerBot/H2Measure.cs`, Ausgaben `durchgang.txt/.csv`, `contest.csv`; `--noh12` schaltet Durchgangsrecht und
Contest-Deckel aus): Läufe je 1,3 Mio. Takte ab 0, `--s4 --supply --evlog --richgate 1000000 --austerity 4 --banditfirst`, Rohdaten scratchpad `wh2/an`, `wh2/aus`.

| Lauf | Zoll dank Durchgangsrecht | Sprünge abgewiesen | Flotte Route blockiert | gesperrte Torseiten beladen (Tagesmittel) | Contest-Abzug größter Tag | Tage unter −0,15 (F1/F2/F3) | Spitze/Ende Sektoren |
|---|---|---|---|---|---|---|---|
| Schürfer 32 an / aus | 112 / – | 4 / 20 | 690 / 519 | 1,2 / 4,5 | 0,05 / 0,55 | 63/60/52 / 443/468/465 | 7/7 / 9/8 |
| Jäger 35 an / aus | 62 / – | 1 / 6 | 205 / 177 | 2,0 / 1,8 | 0,05 / 0,48 | 259/34/222 / 83/62/480 | 6/5 / 5/4 |
| Händler 31 an / aus | 1 578 / – | 2 / 22 | 297 / 1 864 | 3,0 / 9,4 | 0,05 / 0,56 | 325/225/305 / 411/414/69 | 8/3 / 3/2 |

Befund: der Tagesdeckel hält (größter Tagesabzug genau 0,05 statt bis 0,56); mit Deckel heben Spenden die Beziehung beim Schürfer dauerhaft über die erste
Sperrschwelle (8–11 Anstiege je Fraktion, fast alle ≤ 4 Tage nach einer Spende, 52–63 statt 443–468 Tage darunter), ohne Deckel bleibt sie am Boden −0,45
(Welle C). Das Durchgangsrecht lässt je Lauf 62–1 578 Durchfahrten gegen Zoll statt abgewiesen durch, die abgewiesenen Torsprünge des aktiven Schiffs fallen
von 6–22 auf 1–4, beim Händler sinken blockierte Flottenrouten 1 864 → 297. Die Befehlsgrenze änderte an diesen Läufen nichts (der Bot war seit Welle H
schon begrenzt, 0 Schiffe beim Sammeln abgewiesen; „an“ ist bitgleich mit Welle H „nach“). Spitze/Ende der Sektoren streut stark mit dem Pfad (Jäger und
Händler mit Regeln besser, Schürfer ohne).

## 20. Verbandsrunde: Begleiter fliegen selbst, Verbandsbildschirm mit Mehrfachauswahl, Funk mit eigenen Schiffen

Handytest (Nutzer): „Bei Verband drehen des eigenen Schiffs zieht alle Verbandschiffe einfach mit. Eigener UI-Screen für Verbandbildung mit Befehl für
ganzen Verband und Mehrfachauswahl eigener Schiffe. Wenn eigenes Schiff ausgewählt ist als Ziel: Kommunikation mit diesem (Befehl geben oder zu dem
Schiff wechseln).“ Keine neue Simulationsregel: alles nutzt die bestehende Core-API, die Formation war schon immer nur Darstellung. NPC-Welt und
Spielstand unverändert (Standardwelt 20000 Ticks Hash `39A0644E00D43706`).

**Begleiter schwenken nicht mehr starr mit.** Ursache: `Materializer.Snapshot` setzte die Begleiter eines Verbands, den der Spieler führt, in jedem Bild an
ihren Formationsplatz relativ zur *aktuellen* Blickrichtung des Spielers — eine schnelle Wende drehte alle Plätze sofort mit, die Schiffe sprangen.
Jetzt (rein Darstellung, `SpaceSim.Core/Flight/FormationFollow.cs`, Ansicht `World/SectorView.Formation.cs`): der Formationsbezug dreht mit höchstens
1,2 rad/s zur Blickrichtung nach (`SlotTurnRate`), und jeder Begleiter fliegt mit eigener Höchstgeschwindigkeit (60/s, der Spieler fliegt höchstens 45),
Beschleunigung (55/s²) und Wendigkeit (2,6 rad/s) zu seinem Platz. Er hält mindestens 0,6 × Formationsabstand (mindestens 5) Abstand zum Spieler und
0,8 davon zu anderen Begleitern (kein Durchfliegen). Weiter als 200 vom Platz (Sprung, Neuaufbau) steht er sofort dort. Nur Begleiter eines vom
Spieler geführten Verbands (Person an Bord); alle anderen Schiffe unverändert. Gemessen (Selbsttest, Wende um 180°): größter Schritt je Bild 0,18
(Grenze 1,0), kleinster Abstand zum Spieler 8,7 (Grenze 6), nach rund 2,6 s stehen die Begleiter hinter dem gewendeten Spieler.

**Verbandsbildschirm** (Kommando → Besitz → „Verbände“, oder in der Flotte „Verbände & Mehrfachauswahl“, das gewählte Schiff samt Verband ist dann
vorgewählt; `Ui/Screens/SquadronScreen.cs`, Regeln `SpaceSim.Core/Simulation/Orders/FleetSelection.cs`):
- links die eigenen Schiffe zum Antippen (an/aus, Modell, Ort, Befehl, Hülle), oben „Alle“, „Keine“, „Freie“ (ohne Verband) und die bestehenden Verbände
  als Schnellwahl (ein Tipp wählt alle Mitglieder samt Anführer und Formation);
- rechts „Anführer“ (Tipp = nächstes gewähltes Schiff; vorgewählt: ein Anführer in der Auswahl, sonst das aktive Schiff, sonst das erste), „Formation“
  (Linie/Keil/Stern/Block), „Verband bilden“ (mindestens zwei, keiner schon in einem Verband, höchstens acht, das aktive Schiff nur als Anführer, freier
  Verbandsplatz — der Grund steht auf der gesperrten Taste), „Hinzufügen“ (freie gewählte Schiffe zum Verband des Anführers), „Entfernen“, „Auflösen“
  (Runde 36: über der Befehlskapazität verweigert, mit Grund);
- **ein Befehl an die ganze Auswahl**: Halten, Heimkehr, Fliegen, Streife, Bewachen, Begleiten, Folgen, Handel, Schürfen, Angreifen, Versorgen (mit
  Ziel: Zielliste darunter). Ein Verband, dessen Anführer gewählt ist, bekommt ihn einmal über `Squadrons.Command` (zählt als ein Verbandsbefehl);
  freie Schiffe bekommen ihn einzeln über `Commands.Give` — Befehlskapazität und die ehrliche Kapazität (Welle H2) gelten unverändert, verweigerte
  Schiffe stehen mit Grund in der Meldung. Mitglieder ohne gewählten Anführer folgen weiter ihrem Verband („Anführer wählen“); das aktive Schiff mit
  Person an Bord steuert der Spieler selbst (ausgenommen als Anführer: dann wie in der Flotte der Befehlsstand).

**Funk mit eigenen Schiffen.** Ist ein eigenes (nicht aktives) Schiff Ziel — Tipp im Flug oder Scanliste —, heißt die Kontexttaste „Funk“ (das gewählte
Ziel hat Vorrang vor Andocken/Springen, wie seit Runde 20). Das Gespräch (`Comms/Hail.cs`) bietet zuerst „Befehl geben“ (öffnet die Flotte mit diesem
Schiff) und „Zu diesem Schiff wechseln“ (Fernwechsel `PlayerFleet.SwitchRemote`, derselbe Weg wie „Übernehmen“; gesperrt für Bordjäger), dann wie
bisher Schiffsmenü, „Folge mir“, „Position halten“, „Zur Heimatbasis“. Eigene Schiffe hören den Flottenfunk in jedem Sektor (fremde nur im eigenen).
Solange ein Funkgespräch offen ist, ist die Kontexttaste ausgeblendet (sie lag im kompakten HUD unter „Funk aus“). Die Funkthemen selbst ändern nichts am Zustand; Wechsel und Befehle führt die Ansicht über die vorhandenen Wege aus.

Tests: `VerbandTests` (Wende ohne Sprung und ohne Durchfliegen, langsamer Bezug, Verband aus der Auswahl + Befehl an den Verband, Einzelbefehle mit
Kapazität, Verweigerungsgründe, Funk „Befehl geben“/„Wechseln“ auch aus anderem Sektor); `HailTests` erwartet die neue Themenreihenfolge.
Selbsttest-Stufe 199 (`SelfTest.Verband.cs`, echte Tipps); ui-check-Zustände `kz-squadrons`, `kz-verbaende-auswahl`, `flug-funk-eigen`.

## 21. Tankerrettung: echter Retter statt Sofort-Notruf

Nutzerentscheidung: der Notruf bei leerem Tank kauft nicht mehr sofort Treibstoff zum doppelten Preis, sondern ruft einen **Tanker**. Das Tanken dauert
und braucht Stillstand. Schalter `rules.tankerRescue` (Code aus = alter Notruf und sofortiger Versorger, Standardwelt an); Regeln in
`Model/EconomyRules.Rescue.cs`, Logik `Simulation/TankerRescue.cs` (Befehl „Retten“ `RescueCommand`, Ausführer `RescueExecutor`, `TankerRescueSystem` im
Aufträge-Modul, Intervall 20), Comms `Comms/TankerRescueAction.cs`, Ansicht `godot/scripts/Main.Rescue.cs`.

**Wer kommt (in dieser Reihenfolge).**
1. *Eigener Tanker:* das nächste eigene Schiff (Besitzer des Gestrandeten, nicht das aktive Schiff, kein Minizisternen-Schiff), das ≥ 5 Einheiten einer
   Treibstoffsorte im Laderaum hat, die der Tank des Gestrandeten fasst, nicht im Gefecht/Notfall, Ziel erreichbar (auch über Tore) und der eigene Tank
   reicht. Es fliegt hin (Meldung „Zisterne unterwegs · 3 Sprünge · ~4 min“), tankt aus seiner Fracht (keine Extrakosten, die Fracht war schon gekauft) und
   **nimmt danach seinen früheren Befehl wieder auf** (`RescueCommand.Previous`, gespeichert).
2. *Minizisterne:* jede fertige **Treibstoffraffinerie** und **Gasraffinerie** (`rules.tankerStationTypes`; Anreicherungsanlage nicht) besitzt eine
   Minizisterne (Modell `mini_cistern`, Klasse Skiff S — wie jedes Modell auch an Werft und Handelsstation kaufbar (Phase 29) —, zwei Kanisterräume = 120 Einheiten, kleiner Laserturm, Rolle `Tanker`). Sie entsteht, sobald die
   Raffinerie fertig ist (auch bei neu gebauten), gehört dem Besitzer der Station, handelt nicht und schürft nicht (`Ship.IsEconomyAi` schließt die Rolle
   aus: kein Handel, keine Flottengrenze, keine Messung, kein Unterhalt). Geht sie verloren, wird sie nach `tankerRespawnTicks` (6000 = 25 min) ersetzt
   (`Station.TankerRespawnAt`: 0 noch nie, −1 vorhanden, sonst Tick). Beim Ruf lädt sie bis zu 120 Einheiten aus dem Lager der Raffinerie, fliegt zum Schiff,
   tankt gegen Bezahlung und fliegt heim; was übrig ist, geht zurück ins Lager.
3. *Letzte Rettung* (`tankerNotrufFallback`, nur für das aktive Schiff): ist kein Tanker erreichbar, kauft der alte Sofort-Notruf (2 × Basispreis, nur bis
   zur nächsten Tankstelle) — mit der klaren Meldung „Kein Tanker erreichbar – letzte Rettung: …“. Aus: dann keine Hilfe.

**Preis der Minizisterne.** Einsatzpauschale `tankerCallFee` 60 Cr (bei Ankunft, wird sie nicht gezahlt, bricht der Einsatz ab) plus je Einheit
min(Marktpreis der Raffinerie × `tankerPriceFactor` 1,5; Basispreis × `tankerPriceCap` 1,8), beim Abflug festgelegt (`RescueCommand.Price`, das leere Lager
treibt den Preis nicht hoch). Das Geld geht an die Station. Damit ist der Einheitspreis nie über dem alten Notruf (2 ×) und meist darunter; der Notruf kaufte
aber nur den Weg bis zur Tankstelle, die Minizisterne füllt bis 120 Einheiten (Vorschau „ca. n Cr“ in der Meldung und in Comms).

**Tanken dauert (auch beim Versorger).** Rate je Sekunde nach Größe des Spenders (`tankerRateS/M/L/Xl` 4 · 8 · 16 · 24; 4 Ticks = 1 s). Beide Schiffe müssen
**stillstehen** (NPC: nicht unterwegs; aktives Schiff im Flug: `Universe.PlayerSpeed ≤ tankerStillSpeed` 0,5, die Ansicht setzt es je Bild, nie gespeichert) und
nah beieinander liegen (`tankerTransferRange` 30, oder an derselben Station). Bewegt sich das Ziel, ruht das Tanken; steht es `tankerWaitTicks` (1200 = 5 min)
nicht still, gibt der Tanker auf. Der Befehl „Versorgen“ (Welle D) fließt jetzt ebenfalls mit Rate und nur im Stillstand (Reichweite wie bisher
`fleetSupplyRange`; Munition und Raketen bleiben sofort; sich selbst tanken geht sofort). Regel aus = wie vorher.

**Oberfläche.** Menü „Notruf“ (nur mit Treibstoff) ruft den Tanker; die Routenzeile zeigt „Zisterne unterwegs · n Sprünge · ~n min“, dann „Bitte anhalten
(Schub 0) – Tanker wartet“, dann „Tanken 40 %“; Toasts bei Ende (voll, leer, aufgegeben, Kasse).

**Eigene Flottenschiffe ohne Treibstoff** (nicht das aktive, frei im Raum): `tankerFleetAutoCall` — gibt es einen eigenen Tanker, ruft das Schiff ihn selbst
(das System prüft alle 20 Ticks); sonst kommt eine Funknachricht „Ohne Treibstoff – Schiff X“ (einmal je Schiff, Verfall nach einem Tag) mit der Antwort
„Tanker schicken“ (Comms-Aktion `rescue:<ShipId>`: eigener Tanker, sonst Minizisterne; Vorschau mit Kosten).

**Speichern.** Additiv (Save bleibt v17): `OrderSave.Inner` (der unterbrochene Befehl), `StationSave.TankerRespawnAt`; die Minizisterne ist ein normales Schiff mit
`HomeBase`. Die Migrationsbasis streicht Modell und Regeln. Tests: `TankerRescueTests` (12), Selbsttest-Stufe 214.
### Mehrfachwahl im Besitz
Besitz → Schiffe hat den Schalter „Mehrfachwahl“ (neben den Reitern). An: Schiffszeilen sind Tasten mit ☐/☑, Zähler „n gewählt“, „Alle“/„Keine“; rechts die Aktionskarte
mit Anführer, Formation, „Verband bilden“ und dem Befehlsraster (Ziele einmal gewählt, gelten für alle). Aus: die Auswahl wird geleert, die Einzelansicht
(Zeile = Detailfenster) kehrt zurück. Die Logik liegt im Core (`FleetSelection`): `Kinds`/`Targeted` (Raster), `SimpleCommand` (Befehle ohne Ziel), `Targets`
(Zielliste je Befehl; der Verbandsbildschirm nutzt dieselben), `Summary` („4 von 5 übernommen – Name: Grund“; `SelectionResult.AcceptedShips` zählt Schiffe,
auch die eines Verbands). Ausführung wie im Verbandsbildschirm über `FleetSelection.Give`/`Form` (Befehlskapazität, ehrliche Kapazität unverändert).
Tests: `MehrfachwahlTests`; Selbsttest-Stufe 213 (`SelfTest.Mehrfachwahl.cs`); ui-check-Zustände `kz-besitz-mehrfach`, `kz-besitz-mehrfach-ergebnis`.

## 22. Befehl „Abschleppen“ (Ausbau 15b)

Neuer Flottenbefehl `CommandKinds.Tow` („Schleppen“ im Raster, „Abschleppen“ in Meldungen), Ausführer `TowExecutor` (Registry, `ForPlayer`), Schalter `rules.towFleet`. Regeln, Zielwahl, Ablieferung und Zahlen: **docs/SCHIFFSSLOTS.md Abschnitt 15b**.
- **Befehl:** `TowCommand(Target, Station, Sector, Point)` — Schleppgut (herrenloses Schiff oder eigenes geparktes Schiff ohne Befehl/mit „Halt“) und Ziel (Station: Hangar bzw. Werft kauft Wracks ab; oder Punkt). Das Schiff braucht ein Traktorstrahl-Modul (Prüfung im Ausführer, `Capability` bleibt leer).
- **Raster:** Flottenbildschirm (Taste „Schleppen“, Ziele = Schleppgut + nächstes annehmendes Ziel), Mehrfachauswahl im Besitz und Verbandsbildschirm (`FleetSelection.Kinds`; Schiffe ohne Modul verweigern einzeln: „Kein Traktorstrahl-Modul eingebaut“). Das aktive Schiff steuert der Spieler selbst (Taste „Traktor“).
- **Ablauf:** Anflug (auch durch Tore) → Strahl → Schlepp mit gespiegelter Reise des Schleppguts (langsamer nach Masse und Fracht) → Ablieferung/Ablegen; „Gefecht“, Notfall (Tank, Hülle), neuer Befehl lösen den Strahl, das Schleppgut bleibt dort liegen; danach beginnt der Befehl von vorn. Verband: der Anführer schleppt, Begleiter folgen ihm wie bei jedem Befehl.
- **Speichern:** `OrderSave` (Ziel, Station, Sektor, Punkt) + `Universe.Tows` (Flottenschlepp-Kennzeichen als vierter Wert), Save bleibt v17.


## 23. Schiffsoptionen: „Immer tarnen“ und Heimatbasis

Nutzerwunsch: „Bei jedem Schiff auch im Befehlsscreen die Option, ob es sich immer tarnt, wenn es kann, und eine Heimatbasis festlegen.“ Nur eigene Schiffe; ohne gesetzte Option ist die Welt bitgleich (kein Regelschalter nötig, die Optionen sind je Schiff und standardmäßig aus). Balance 20000 Ticks (Standardwelt) vorher = nachher, siehe Abschlussbericht der Runde.

**Immer tarnen** (`Ship.AutoCloak`, `Simulation/ShipOptions.cs` `CloakAuto`, Schritt im `JumpCloakSystem`, Id-Reihenfolge, ohne Zufall):
- Einschalten nur mit Tarnfeld (`CloakAuto.SetIssue`: nur eigene Schiffe, `rules.cloaking`, Modul eingebaut); ausschalten immer. Die Option bleibt gespeichert, auch wenn das Modul fehlt (dann ohne Wirkung, die Anzeige sagt es).
- Das Schiff tarnt, sobald `Cloak.ToggleIssue` es erlaubt (nicht angedockt, nicht im Gefecht, keine Warnung, genug Leistung) und zusätzlich nicht verankert (Abbau) und nicht beim Sprungladen. Anders als beim selbst geflogenen Schiff darf ein Flottenschiff **unterwegs** (Befehlsreise, `Transit`) tarnen (`allowTransit`), sonst käme es nie zum Zug.
- Nach jedem Bruch (Treffer, Schuss, Andocken, Verankern, Gefechtsende) tarnt es erneut, sobald es wieder geht; kein Flackern, weil die Bedingungen die Bruchgründe von `Cloak.Check` spiegeln (Leistung, Anker, Gefecht, Docken).
- **Nicht für das Schiff, das der Spieler selbst fliegt** (aktives Schiff an Bord, nicht zu Fuß, nicht im Befehlsstand: `CloakAuto.PlayerFlies`) — Spielerregel „keine Automatik für das eigene aktive Schiff“. Die Option bleibt gespeichert und wirkt, sobald er wechselt. Eine bestehende Tarnung bleibt beim Einsteigen bestehen (er kann sie selbst ausschalten).
- Wechselwirkung `Cloak.Check`: ein nicht aktives Spielerschiff brach die Tarnung früher mit Grund „Schiffswechsel“; mit gesetzter Option bleibt sie (ohne Option unverändert: Bruch).
- Zoll/Schmuggel, Polizei, Kaperer: unverändert die Tarnstärke gegen die Sensorstärke (`Cloak.HiddenFrom`); ein getarntes Flottenschiff mit Schmuggelware passiert Kontrollpunkte genauso wie das getarnte Spielerschiff. Andocken bricht die Tarnung (Handel/Liegeplatz), danach tarnt es nach dem Abflug wieder. Begleitschutz/Befehle laufen unberührt weiter; die Tarnlast (`CloakDraw`) senkt wie beim aktiven Schiff Schild-/Bank-/Antriebsleistung.
- Ereignis `CloakChanged(…, On, "auto")`.

**Heimatbasis** (`Ship.HomeBase` gab es schon: Kaufort, Verband, Heimkehr, Hangar „nach Hause schicken“ — darauf aufgebaut, nichts doppelt). Neu: `Ship.HomeChosen` (vom Spieler gewählt) und `ShipHome`:
- Wahl (`ShipHome.Set`): eigene Station oder Station mit Hangar-Dienst; bekannt (`Intel`), keine Baustelle, erreichbar, nicht feindlich (`Outposts.Hostile`), nicht von Gesetzlosen; nicht für Bordjäger. „Automatisch“ nimmt die Wahl zurück (`Reset`; der Eintrag bleibt, gilt aber nur noch für die alten Regeln).
- Wirkung einer gewählten Basis: (a) `ReturnCommand`/Hangar „nach Hause“ gehen dorthin (wie bisher über `ReturnExecutor.Home`); (b) **Notfall** (Hülle kritisch, Modulschaden, Tank leer): das Schiff fliegt zur gewählten Basis, wenn sie das Problem lösen kann (Reparaturdienst bzw. Treibstoff im Markt), sonst wie bisher zur nächsten Reparaturstation; dort tankt und repariert es (`ReturnExecutor.Service`); (c) **Auftragsende**: nach einem regulär beendeten Arbeitsbefehl (`ShipHome.WorkKinds`: Angreifen, Verfolgen, Bergen, Blockade, Liefern, Schleppen, Bauen, Versorgen, Erkunden) fliegt das Schiff heim (`ReturnCommand`, ohne Kapazitätsprüfung); Ortsbefehle (Fliege nach, Streife, Wache, Begleiten) enden wie bisher. Schiffe in Verbänden folgen weiter dem Verband; das selbst geflogene Schiff nie. Wird die Station zerstört/entfernt, fällt die Wahl zurück (`Universe.RemoveStation`).
- Tanker-/Versorgungsregeln (`TankerRescue`, `SupplyCommand`) haben ihre eigenen Heimatbasen (Raffinerie des Tankers); sie ändert die Wahl nicht — nur das Ende des Befehls „Versorgen“ führt heim (siehe oben).

**Speichern/Hash:** `ShipSave.AutoCloak`/`HomeChosen` additiv (`WhenWritingDefault`, Save bleibt v17); `UniverseHash` mischt sie nur, wenn gesetzt (`0x5A04`, `0x5A05`).

**Oberfläche:** Flotte (Detail je Schiff, Zeile „Optionen“), Besitz → Schiffe → Mehrfachwahl („Optionen für alle“: Schalter schaltet alle an, sonst alle aus; Heimatbasis-Liste für die Auswahl, Meldung „… bei n, nicht möglich bei m (Grund)“) und Schiffsmenü → Reiter „Befehl“. Ohne Tarnmodul ist der Schalter gesperrt und nennt den Grund. Tests: `SchiffsoptionenTests` (18), Selbsttest-Stufe 310 (`SelfTest.Schiffsoptionen.cs`), ui-check-Zustände `kz-flotte-heimat`, `kz-besitz-mehrfach-heimat`, `schiffsmenue-befehl-heimat`.
