# Stationen

Abschnitt 1 beschreibt den Ist-Zustand (umgesetzt). Die Abschnitte 2 bis 5 sind **Planung, nichts davon ist umgesetzt**.

## 1. Bestehende Stationstypen (18)
Werte aus `Content/default-world.json`. Rezept: Dauer in Ticks, Eingänge → Ausgänge.

| Typ | Name | Baukosten | Rezept |
|---|---|---|---|
| solar_plant | Solarkraftwerk | 4000 | 5: – → 8 Energie |
| powerplant | Kraftwerk | 3500 | 5: 1 Wasserstoff → 20 Energie |
| steelworks | Stahlwerk | 5000 | 5: 3 Eisenerz + 1 Energie → 2 Stahl |
| water_plant | Wasserwerk | 3500 | 5: 1 Eis + 1 Energie → 1 Wasser |
| electrolysis | Elektrolyse | 4500 | 5: 2 Eis + 2 Energie → 1 Wasserstoff |
| copper_smelter | Kupferhütte | 5000 | 5: 3 Kupfererz + 1 Energie → 2 Kupfer |
| wafer_fab | Waferfabrik | 6000 | 5: 3 Silizium + 2 Energie → 2 Wafer |
| titanium_works | Titanhütte | 7000 | 6: 3 Titanerz + 2 Energie → 2 Titan |
| platinum_refinery | Platinraffinerie | 9000 | 8: 2 Platinerz + 2 Energie → 1 Platin |
| farm | Farm | 3500 | 5: 1 Wasser + 1 Energie → 2 Nahrung |
| electronics_fab | Elektronikfabrik | 8000 | 10: 2 Kupfer + 2 Wafer → 2 Elektronik |
| plating_works | Panzerwerk | 8000 | 10: 4 Stahl + 1 Titan → 2 Hüllenplatten |
| fuel_cell_fab | Brennstoffzellenfabrik | 9000 | 10: 4 Wasserstoff + 1 Platin → 4 Brennstoffzellen |
| life_support_fab | Lebenserhaltungswerk | 7000 | 10: 3 Wasser + 1 Elektronik → 2 Lebenserhaltung |
| goods_factory | Konsumgüterfabrik | 7000 | 10: 1 Stahl + 1 Elektronik → 1 Konsumgut |
| luxury_workshop | Luxuswerkstatt | 10000 | 12: 1 Platin + 2 Elektronik → 1 Luxusgut |
| shipyard | Werft | 12000 | 20: 2 Hüllenplatten + 1 Elektronik + 1 Brennstoffzelle → 1 Schiffsbausatz |
| colony | Kolonie | 9000 | Verbraucht 4 Nahrung + 1 Konsumgut + 1 Lebenserhaltung (10 Ticks), 1 Luxusgut (20 Ticks); Einkommen 8 |

Ausgangswelt: Alpha (Eisen, Kupfer, Wasser, Energie), Beta (Silizium, Elektronik, Konsumgüter), Gamma (Farm, Kolonie, Lebenserhaltung, Luxus), Delta (Titan, Platin, Panzerwerk, Brennstoffzellen, Werft). Alle Startstationen sind `essential`, also vor Pleite geschützt.

## 2. Ideenliste neuer Stationen (nicht umgesetzt)

### Neue Produktionsketten
| Station | Zweck |
|---|---|
| Recyclinganlage | Schrott und Wracks werden zu Eisen, Kupfer, Titan. Schließt Kreisläufe. |
| Chemiefabrik | Wasser, Eis, Silizium → Kunststoff. Neues Zwischenprodukt (Schiffstreibstoff entsteht in der Treibstoffraffinerie). |
| Pharmalabor | Wasser, Chemikalien, Platin → Medikamente. Zweite Endnachfrage neben der Kolonie. |
| Waffenfabrik | Stahl, Elektronik, Titan → Waffensysteme (mit Kampf). |

### Schiffsbauteile und Treibstoff (entschieden, siehe SCHIFFSSLOTS.md)
| Station | Stellt her | Hinweis |
|---|---|---|
| **Antriebs- und Reaktorwerk** | Reaktoren, Speicherbänke, Triebwerke, Treibstofftanks, Frachtmodule | Stufe nach Stationsgröße (klein Mk1, mittel Mk2, XL/L-Station Mk3; Stand 2026-12-10) |
| **Waffen- und Schildwerk** | Geschütze, Schilde, Panzerung | gleiche Staffelung |
| **Systemwerk** | Laser, Traktor, Sensoren, Automatisierung; später Sprungantrieb und Tarnfeld | gleiche Staffelung |
| **Treibstoffraffinerie** | 3 Wasserstoff + 1 Energie → 4 Treibstoff | Startwerte |
| **Gasernte-Plattform** | Rohware `gas` | siehe Rohstoffe |
| **Gasraffinerie** | 2 Gas + 1 Energie → 1 Ionengas | Startwerte |
| **Anreicherungsanlage** | 4 Eis + 2 Energie + 1 Platin → 1 Fusionsbrennstoff | Startwerte |

Module sind Waren; jedes Modul hat eine Ware gleichen Schlüssels, sein `cost` ist das Rezept der Fabrik.

**Lagerführung ohne Rezept (umgesetzt in Phase 5a: `stocks` am Stationstyp; die Werft führt Module, die drei Modulfabriken stehen in Alpha, Beta und Gamma):** Ausrüster, Handelsstation und Raffinerie sollen Module bzw. `ship_kit_light` im Lager führen und verkaufen, haben aber kein Rezept, aus dem der Markt entsteht (heute legt `StationFactory` Markteinträge nur aus Rezepten an). Vorschlag: Stationstypen bekommen eine Liste `stocks` (Waren mit Zielbestand), die zusätzlich zum Rezept Markteinträge erzeugt; Händler beliefern sie über den normalen Handel.

### Rohstoffe und Fundorte
| Station | Zweck |
|---|---|
| Minenaußenposten | Direkt am Gürtel, kauft Erz sofort. Kürzere Wege für Miner. |
| Eisförderstation | Dasselbe für Eisfelder. |
| Gasernte-Plattform | Neue Rohstoffart ohne Asteroiden (Nebel, Gasriesen). |
| Wrack-Bergung | Zahlt für Schrott, den der Spieler sammelt. |

### Dienste für den Spieler
| Station | Zweck |
|---|---|
| Reparaturdock | Reparatur gegen Geld (heute gratis beim Andocken). |
| Tankstelle | Treibstoff mit marktabhängigem Preis. |
| Handelsposten | Spieler kauft und verkauft frei (heute nur Verkauf). |
| Ausrüster | Laser, Traktor, Frachtraum, Schilde. |
| Schiffshändler | Schiffskauf mit Bausätzen. |
| Missionsbüro | Lieferung, Abbau, Eskorte. |
| Bar / Treffpunkt | Gerüchte, Preisinfos, Besatzung. |
| Bank | Kredite und Zinsen; Geldsenke und -quelle. |

### Sicherheit und Fraktionen
| Station | Zweck |
|---|---|
| Jumpgate-Station | Zoll und Wartung am Tor; Fraktionen können sperren (`Gate.Open`). |
| Patrouillenbasis | Spawnt Polizeischiffe. |
| Militärwerft | Baut Kampfschiffe, braucht Waffen und Schilde. |
| Piratenversteck | Illegaler Markt, Gegenspieler der Fraktionen. |
| Forschungsstation | Schaltet Technologien frei, siehe [FORSCHUNG.md](FORSCHUNG.md). |
| Fraktions-Hauptquartier | Essenziell, Ankerpunkt für Beziehungen und Krieg. |

### Handel und Finanzen (neu, nicht umgesetzt)
| Station | Funktion | Warum |
|---|---|---|
| **Handelsstation** (Handelsposten) | Marktplatz ohne Produktion für viele Waren, kleine Marge, hoher Durchsatz; Medium, in Knotensektoren | Hält Bestände vieler Waren vor, dämpft Preisspitzen und löst das Pendelhandel-Problem durch einen Knoten |
| **Börse** | Preis- und Lagerinformation anderer Stationen, Versteigerung beschlagnahmter Fracht | Information ist ein Spielzug; Beschlagnahme kehrt in die Wirtschaft zurück |
| **Lagerhaus / Depot** | Waren gegen Gebühr einlagern (Spieler und Akteure) | Zeit wird Dimension im Handel; Grundlage für Baustellenlager; Ziel für Plünderung |
| **Frachtterminal** | Sammelpunkt für Konvois, Eskortverträge, Verbandsbildung | Die Konvoimechanik braucht einen Treffpunkt |
| **Bank** | Kredite, Zinsen, Konten | Geldsenke und -quelle; bindet den Zukauf kleiner Akteure an Kapital |
| **Versicherung** | Deckt Verluste durch Überfall/Zerstörung gegen Prämie, Prämie folgt der Bedrohung des Sektors | Verbindet Piraten, Polizei und Wirtschaft |

### Sicherheit und Infrastruktur (neu, nicht umgesetzt)
| Station | Funktion | Warum |
|---|---|---|
| **Rettungs- und Schleppdienst** | Holt havarierte Schiffe ab (Sprit leer, Hülle kaputt), gegen Gebühr | Löst Liegenbleiber aus dem Treibstoffkonzept; Dienst für den Spieler |
| **Sensorstation / Radarposten** | Erhöht die Sensorstärke im Sektor, liefert Daten für die Lagekarte | Wahrnehmung wird eine Investition, die man bauen und verteidigen kann |
| **Sprungbake** | Markiert Ankunftspunkte, erzeugt oder hebt Sprungsperren auf | Sprungantrieb und Sperren brauchen einen räumlichen Anker |
| **Gericht / Haftanstalt** | Verwahrt Festgesetzte Schiffe und Fracht, verwaltet Bußgeld und Haft | Strafe bekommt einen Ort; Beschlagnahme geht an die Börse |
| **Kopfgeldbüro** | Nimmt Jäger an, zahlt Kopfgeld aus der Fraktionskasse (`bounty`) | Rolle als Jäger für Spieler und NPCs; verbindet Fahndung mit Einkommen |
| **Schwarzmarkt / Piratenversteck** | Illegaler Markt, keine Zölle, keine Polizeikontrolle im Versteck | Ohne Gegenpol hat die Polizei nichts zu tun und Embargos sind folgenlos |

**Empfohlene Reihenfolge der Stationsideen:** Handelsstation, Lagerhaus, Rettungsdienst, Kopfgeldbüro mit Gericht; danach Sensorstation, Bank, Versicherung; Börse, Sprungbake und Schwarzmarkt mit Piraten und Sprungantrieb.

### Spezielle Orte
Alien-Artefakt-Lager (seltene Güter, Missionen), Raumdock-Hotel (reine Geldsenke), Schiffsfriedhof (Wrackfeld mit zufälliger Bergung).

## 3. Mögliche Zusammenlegungen (nicht umgesetzt)
Zwei Arten: **Produktionskomplex** (mehrere Rezepte hintereinander, Zwischenprodukte bleiben intern) und **Servicehub** (mehrere Dienste an einem Ort). Hinweis: Das bestehende `water_plant` heißt bereits "Wasserwerk", die Kombination mit der Elektrolyse hieße daher besser *Wasserkomplex*.

### Bestehende Stationen
| Komplex | Enthält | Effekt |
|---|---|---|
| Wasserkomplex | Wasserwerk + Elektrolyse | Eis → Wasser und Wasserstoff direkt |
| Energiekomplex | Solarkraftwerk + Kraftwerk | Energie aus einer Hand, hilft beim Bootstrap |
| Stahl- und Panzerwerk | Stahlwerk + Panzerwerk | Eisen → Hüllenplatten (braucht weiter Titan) |
| Edelmetallraffinerie | Titanhütte + Platinraffinerie | Beide Erze der seltenen Asteroiden |
| Halbleiterwerk | Waferfabrik + Elektronikfabrik (Kupferhütte optional) | Silizium → Elektronik |
| Systemfabrik | Brennstoffzellen + Lebenserhaltung | Ähnliche Eingänge |
| Konsumkombinat | Konsumgüter + Luxuswerkstatt | Beide bedienen die Kolonie |
| Agrarkomplex | Farm + Wasserwerk | Farm mit eigenem Wasser |
| Siedlung | Kolonie + Farm | Teilweise Selbstversorgung |
| Werftkomplex | Werft + Panzerwerk (+ Schiffshändler) | Bausätze selbst herstellen und direkt verkaufen |

### Neue Stationen
| Komplex | Enthält |
|---|---|
| Servicedock | Reparatur + Tankstelle + Ausrüster |
| Handelszentrum | Handelsposten + Bar + Missionsbüro |
| Bank- und Verwaltungszentrum | Bank + Fraktions-HQ + Missionsbüro |
| Förderposten | Minenaußenposten + Eisförderstation + kleine Tankstelle |
| Verwertungswerk | Recycling + Chemiefabrik |
| Rüstungswerk | Waffen + Schilde + Triebwerke |
| Marinebasis | Militärwerft + Patrouillenbasis |
| Torwache | Jumpgate-Station + kleine Patrouille |
| Piratenhafen | Piratenversteck + Wrack-Bergung + Schiffsfriedhof |
| Forschungscampus | Forschungsstation + Pharmalabor |
| Freizeitstation | Hotel + Bar |

### Abwägung
Dafür: weniger Stationen und Routen (Rechenaufwand, weniger Pendelhandel), weniger Zwischenprodukte im Markt, Komplexe fangen die Pleite einzelner Rezepte auf.
Dagegen: weniger Preise für Zwischenprodukte (schlechter lesbar), Klumpenrisiko bei Ausfall, weniger Ziele für Händler, der Lebenszyklus (Neubau bei Knappheit) arbeitet bisher pro Produkt und müsste pro Rezept bewerten.

### Empfehlung
Statt harter Fusionen: ein Stationstyp besteht aus **Modulen** (`recipes: [...]`, `services: [...]`), frei kombinierbar in der JSON. Die Systeme laufen schon pro Rezept; neu wäre nur eine `IStationService`-Schnittstelle für Dienste im Dock-Panel.
Drei Größen: **klein** (ein Rezept, am Feld), **mittel** (zwei bis drei Rezepte), **XL/L-Station** (Dienste + Handel; Stand 2026-12-10: keine Hub-Quote, Platz regelt `StationPlacement.Check` nach Radius).
Zuerst Servicehubs und Werft bündeln. Bei den Produktionsketten nur Wasserkomplex, Energiekomplex und Halbleiterwerk, weil deren Zwischenprodukte kaum separat gehandelt werden. Den Rest getrennt lassen, damit die Märkte lebendig bleiben.

## 5. Funktionen, Dienste und Regierungsstationen (Planung)

### Bestehende Stationen nach Funktion

Heute haben alle Stationen genau eine Funktion: den **Markt** (Handel) und das kostenlose Andocken mit Reparatur. Die Tabelle ordnet die 18 Typen nach ihrer Rolle in der Kette und nennt, **welche Dienste** (siehe [SCHIFFSSLOTS.md](SCHIFFSSLOTS.md), Abschnitt 7) natürlich zu ihnen passen. Das Warum: Der Dienst sitzt dort, wo die Ware sowieso entsteht, damit sein Preis aus der Wirtschaft kommt.

| Gruppe | Typ | Funktion | Natürlicher Dienst (Vorschlag) |
|---|---|---|---|
| Energie | Solarkraftwerk | Energie ohne Eingang | – |
| Energie | Kraftwerk | viel Energie aus Wasserstoff | – |
| Veredelung | Stahlwerk | Eisenerz → Stahl | – |
| Veredelung | Wasserwerk | Eis → Wasser | `refuel` (Wasser für Ionenantriebe) |
| Veredelung | Elektrolyse | Eis → Wasserstoff | `refuel` (Wasserstoff) |
| Veredelung | Kupferhütte | Kupfererz → Kupfer | – |
| Veredelung | Waferfabrik | Silizium → Wafer | – |
| Veredelung | Titanhütte | Titanerz → Titan | – |
| Veredelung | Platinraffinerie | Platinerz → Platin | – |
| Komponenten | Elektronikfabrik | Kupfer + Wafer → Elektronik | `outfitter` (Elektronikmodule) |
| Komponenten | Panzerwerk | Stahl + Titan → Hüllenplatten | `repair` (verbraucht Hüllenplatten) |
| Komponenten | Brennstoffzellenfabrik | Wasserstoff + Platin → Brennstoffzellen | `refuel` (Brennstoffzellen) |
| Komponenten | Lebenserhaltungswerk | Wasser + Elektronik → Lebenserhaltung | – |
| Endgüter | Farm | Wasser + Energie → Nahrung | – |
| Endgüter | Konsumgüterfabrik | Stahl + Elektronik → Konsumgut | – |
| Endgüter | Luxuswerkstatt | Platin + Elektronik → Luxusgut | – |
| Schiffe | Werft | Hüllenplatten + Elektronik + Brennstoffzelle → Bausatz | `shipdealer` (alle Klassen), `upgrade`, `hangar` |
| Nachfrage und Geldquelle | Kolonie | verbraucht Nahrung, Konsum-, Luxusgüter, Lebenserhaltung; Einkommen 8 | Missionsbüro, Bar (später) |

Alle Typen bieten außerdem den Dienst `trade`.

**Kleine Schiffe** gibt es nicht nur an der Werft: Handelsstation (Skiff, Kurier), Ausrüster (Skiff mit Modulpaket) und Raffinerie (leichter Bergbauer, kleiner Tanker) bieten `shipdealer` mit Einschränkung; sie montieren das Schiff aus einem leichten Bausatz im Stationslager (siehe [SCHIFFSSLOTS.md](SCHIFFSSLOTS.md), „Kleine Schiffe an anderen Stationen“).

**Hangar, Taxi und Leihschiff:** Stationen mit Liegeplätzen bieten `hangar` (angedockte Schiffe, Liegegebühr), viele auch `taxi` (der Spieler reist allein, das Schiff bleibt) und `rental` (Leihschiff). Das Andock-Menü zeigt zuerst die angedockten Schiffe und die verfügbaren Bereiche (siehe [UI.md](UI.md)).

### Regierungsstationen (neu)

Hier geht es um Machtstrukturen (siehe [POLITIK.md](POLITIK.md)). Alle sind **Dienste auf Stationen**, nicht Produktionsketten. Sie passen ins Stationsmodul-Modell (`recipes` + `services` frei kombinierbar).

| Form | Größe | Wer baut sie | Dienste | Anzahl |
|---|---|---|---|---|
| **Hauptquartier** | XL | Staat | `headquarters`, `treasury`, `diplomacy`, `police_hq` | genau eines je Fraktion |
| **Firmensitz** | Medium | Firma, Konzern | `headquarters_company`, `treasury`, Verträge | eines je Akteur |
| **Sektor-HQ** (Sektorbehörde) | Medium | Staat, Konzern mit Dominanz im Sektor | `sector_authority`, `customs`, `police_base`, Baugenehmigung | höchstens eine je Sektor und Besitzer |
| **Büro** | Dienst an Station | Kleinfirma | `office` (Konto, Zoll auf der eigenen Station) | eines je Station |
| **Polizeiwache** | Dienst oder Klein | jede Fraktion mit Station | `police` (Scan, Zoll, Kopfgeldbüro) | je Station |
| **Patrouillenbasis** | Medium | Staat, Konzern | `police_base` (Heimat, Tanken, Reparieren für Polizeischiffe) | je Sektor mit Bedarf |

- **Hauptquartier als XL-Station (Stand 2026-12-10):** Es gibt keine Hub-Quote je Sektor; das Hauptquartier (XL) konkurriert mit anderen Großstationen (zum Beispiel einer Werft) über die gemeinsame Platzregel `StationPlacement.Check` um den Platz. Das Warum: Es macht das HQ zu einem greifbaren Ziel und bindet es an knappen Raum.
- **Platzkonflikt (Stand 2026-12-10):** Auch die Werft für Kapitalschiffe ist eine Großstation (L/XL, SCHIFFE.md). Hauptquartier und Kapitalwerft liegen nur dann im selben Sektor, wenn der Platz nach Radius reicht; sonst entscheidet sich die Hauptstadt zwischen Verwaltung und Rüstung. Das ist gewollt.
- **Sektor-HQ ist keine XL-Station (Stand 2026-12-10):** Es ist mittelgroß, damit jeder kontrollierte Sektor eine bekommen kann, ohne den Platz für XL/L-Stationen zu blockieren. Das Hauptquartier liegt in der Hauptstadt, die Sektorbehörden in den übrigen Sektoren.
- **Voraussetzungen:** Eine Sektorbehörde braucht mindestens **Dominanz** im Sektor (über 50 % Einfluss). Ein Hauptquartier braucht die Größenklasse Staat. Beide sind bankrottgeschützt und `Government` (siehe unten); ihr Verlust folgt eigenen Regeln.
- **Verlust:** Fällt ein Hauptquartier aus, folgt eine Regierungskrise. Fällt eine Sektorbehörde aus, sinkt die Kontrolle im Sektor auf Präsenz oder Einfluss.

### `Essential` aufgedröselt (entschieden; `BankruptcyProtected` und `Critical` umgesetzt in Phase 8)

**Heute** ist `Station.Essential` ein einzelnes Flag (aus der JSON, im Save), das an genau einer Stelle wirkt: `StationLifecycleSystem` entfernt bankrotte Stationen nicht, wenn es gesetzt ist. Alle Startstationen sind `essential`. Die Docs haben das Wort für mehr benutzt (Zerstörung, Eroberung, HQ). Das wird in getrennte Eigenschaften zerlegt:

| Eigenschaft | Bedeutung | Quelle |
|---|---|---|
| `BankruptcyProtected` (heute `Essential`) | wird bei Pleite nicht entfernt | JSON, Startwelt, Regierungsstationen |
| `Critical` | einzige oder letzte erreichbare Station einer Kette; löst den Notbau früher aus | **abgeleitet**, nicht gespeichert |
| `Government` | Hauptquartier, Firmensitz, Sektor-HQ, Büro: eigene Verlustregeln (Regierungskrise, Kontrollverlust) | aus dem Dienst |
| `Capturable` | kann erobert werden | Regel `allowStationCapture` (derzeit aus) und Typ; Regierungsstationen nie |
| `Destructible` | kann zerstört werden | Typ; Standard ja, erst mit Kampf relevant |
| `Immortal` | unzerstörbar (Tutorial, Szenario) | nur JSON |

- `Critical` wird beim Prüfen berechnet (gibt es eine andere erreichbare Station, die dieselbe Ware herstellt?) und ist kein Save-Feld.
- Die JSON-Eigenschaft `essential` bleibt zunächst als Alias für `BankruptcyProtected` erhalten, damit alte Welten und Saves unverändert laden.
- Eigene Eigenschaften machen jede Regel prüfbar und verhindern, dass ein Flag unbeabsichtigt mehr schützt als gedacht.


# Phase 30: Stationsgrößen und Kleinstationen – Plan und Fortschritt

Vom Nutzer angenommen: Größenklassen für Stationen „ähnlich Schiffe“, dazu vier Kleinstationen (Satellit, leichte, mittlere, schwere Waffenstellung,
Konzept in `docs/platforms/KONZEPT.md`). Maßgeblich ist die Weltdatei (`stationTypes[].size`, bei XS zusätzlich `radius`); `godot/assets/stations/stations.json`
gleicht der Blender-Agent danach an.

## Größenklassen (Regel im Core, `StationSizes`)

| Klasse | Radius | Grundhülle (ohne `defense`) | Geschütze höchstens (inkl. PD) | Andocken | Kosten/Unterhalt |
|---|---|---|---|---|---|
| XS | je Typ (`radius`) | je Typ (`defense.hull` Pflicht) | 7 | nicht andockbar | × 1 |
| S | 10 | 600 | 2 | Schiffe bis M | × 0,9 |
| M | 15 | 800 | 3 | Schiffe bis L | × 1 |
| L | 22 | 1400 | 4 | alle | × 1,1 |
| XL | 30 | 2500 | 6 | alle | × 1,2 |

Was am Radius hängt: Kollisionskreis/Hindernis, Andockplatz (Radius + 7), Liegeplatz-Erkennung (Radius + 15), Schutzzone gegen Überfälle (Radius + 20,
nur andockbare Stationen), Geschütz-/Raketenreichweite ab der Außenhaut, Belagerungsabstand, Platzwahl (Tore Radius + 35, Stationen Summe der Radien + 20,
Felder Radius + 30, Asteroiden Radius + Asteroid + 6), Modellmaßstab und Picking in der Ansicht.

## Fortschritt

- [x] Plan (diese Datei)
- [x] Größenklasse je Typ in der Weltdatei, Validierung (Radius, Geschützgrenze), Speichern
- [x] `Station.Radius` statt fester 15 in allen Regeln, Andock-Regel (Schiffsgröße) in Spieler-Dock und KI-Zielwahl
- [x] Startwelt: Positionen geprüft/verschoben (Ausweichen, Autopilot, Zollstation) — HQ Alpha, Elektrolyse Gamma, Werft Delta verschoben
- [x] Kleinstationen: vier Typen, Verhalten (Abfangen in Reichweite), Satellit ohne Schutzzone, Bau/Abbau durch Fraktionen, Piraten am Versteck, Startwelt-Exemplare
- [x] Ansicht: Modelle (Radius aus dem Typ), Türme, nicht andockbar („Zu klein“/„Kleinstation“), Kartensymbole — Zielkarte/Kurzinfo nutzen die allgemeine Stationszeile
- [x] Kolonie Gamma: Kassenlage (nicht nur im Frühspiel: dauerhaft ≈ 1000 Cr) — Einkommen 20 → 30, Luxus-Grenze wieder 0,45
- [x] Tests (`Phase30Tests`), Selbsttest-Stufe 93, Balance vorher/nachher, CLAUDE.md

# Eigene Stationen bauen (Nutzerentscheidung: der Spieler baut selbst)

Bisher legte nur der KI-Lebenszyklus Baustellen an. Jetzt baut auch der Spieler eigene Wirtschaftsstationen. Schalter `rules.playerBuilding` (Code aus, Standardwelt an). Aus — oder an, solange niemand baut — ist die NPC-Welt bitgleich (20 000 Ticks Release: Hash 8EEEBEA81B038A74 unverändert).

## Ablauf

1. **Baufenster** — eigener Bereich „Bauen“ in der Kommandozentrale (Leiste nach „Besitz“; ein eigener Bereich passt besser als ein weiterer Block in der schon vollen Karte „Meine Fraktion“). Links alle baubaren Typen (`PlayerBuilding.Catalog`): Produktion, Handelsstation, Planetenhandel, Lagerhaus, Raffinerie, Modulwerke, Werft, Kolonie … — **nicht**: Regierungstypen (dafür gibt es Behörde und Hauptquartier), Verstecke, Forschungsstationen, Kleinstationen (XS), Baustelle, Typen eines abgeschalteten Systems. Je Eintrag: Bausumme, Stückliste (`ConstructionRules.Bill`), Unterhalt, Einfluss, Rezepte (Zutaten → Erzeugnisse je Zyklus), Größe und Radius, „hier möglich“ oder der Grund. Darüber die eigenen Baustellen (Materialstand, „Baustelle aufgeben“ mit zwei Tipps).
2. **Platzierungsmodus im Flug** — „Bauplatz wählen“ schließt die Zentrale, das Schiff hält an, vor dem Bug steht ein durchsichtiger Geist des Stationsmodells mit Radius-Ring. Das Platzierungs-HUD ersetzt das Flug-HUD: Steuerkreuz ▲ ▼ ◀ ▶ (verschiebt um 8 m in der Ebene, relativ zur Kamera), „↻ 15°“, „↻ 45°“, „Abbrechen“, „Platzieren“ — alle Tasten 64 px. Am Desktop Pfeiltasten (60 m/s), Q/E drehen, Eingabe setzt, Escape bricht ab (Zurück-Taste ebenso). Grün = gültig, rot mit Grundzeile.
3. **Die eine Platzregel** — `StationPlacement.Check` (Core, rein): Platzierungsfläche ±150 × Maßstab, Tor Radius + 35, Station Summe der Radien + 20, Gürtelmitte Radius + 30, Fels Radius + Fels + 6. `StationLifecycleSystem.FindFreeSpot` fragt seit dieser Runde dieselbe Funktion (gleiche Vergleiche in gleicher Reihenfolge — Hash unverändert). Für den Spieler kommen davor die Typ-/Sektorbedingungen (`PlayerBuilding.TypeIssue`) und danach der Abstand zum eigenen Schiff (Radius + 10).
4. **Bauen im Core** — „Platzieren“ ruft `PlayerBuilding.Start`: Bausumme = Baukosten (mit Größenfaktor) × `StationBuildCostFactor` aus der Spielerkasse als Treuhandgeld, gewöhnliche Baustelle über `ConstructionRules.StartSite` (Besitzer und Investor = Spielerakteur; eine verlassene Baustelle im Sektor wird **nicht** übernommen — der gewählte Platz gilt). Material bringen eigene Bauschiffe mit Befehl „Bauen“ (aus dem Treuhandgeld bezahlt) oder NPC-Händler über den normalen Handel (Gebot Basispreis × 1,25 wie bei KI-Baustellen; im Test liefern Händler in 20 000 Ticks). Fertig gehört die Station dem Spieler.
5. **Drehung** — rein optisch (der Core rechnet mit Kreis-Hindernissen), `Station.Rotation` in Grad, additiv in `StationSave.Rotation` gespeichert und nur gehasht, wenn gesetzt (0 = alle KI-Stationen, alte Spielstände). Die Baustelle trägt sie, die fertige Station übernimmt sie, die Sektoransicht dreht das Modell.

## Entscheidungen

- **Erlaubte Sektoren:** eigene und herrenlose ohne Piratenversteck. **Fremde Sektoren nicht** (auch nicht mit Zoll oder guter Beziehung): eine Spielerstation gäbe dort Einfluss gegen den Besitzer und könnte Besitz kippen lassen — das wäre ein politischer Akt ohne Gegenzug. In der Standardwelt also Nebelmark (Abgrund hat das Versteck) und später eigene Sektoren.
- **Obergrenzen:** Spielerstationen zählen **nicht** gegen `MaxStations`/`MaxStationsPerSector` der KI (`StationProtection.CountEconomic` lässt sie mit Regel an weg; auch Baustellen des Spielers zählen nicht als KI-Baustellen oder als „Typ schon im Bau“), damit der Lebenszyklus nicht verhungert. Eigene Grenzen: höchstens 2 Baustellen gleichzeitig (`playerMaxSites`), 10 eigene Wirtschaftsstationen (`playerMaxStations`), 4 je Sektor (`playerMaxStationsPerSector`). Den Platz teilen sich KI und Spieler über dieselbe Platzregel.
- **Montage braucht ein eigenes Bauschiff** (Polier, an Werften käuflich, Befehl „Bauen“). KI-Bauschiffe übernehmen keine Spielerbaustelle (sonst fehlten sie den KI-Baustellen); die Fraktion kauft für eine Spielerbaustelle kein Bauschiff aus der Spielerkasse; es gibt **keinen Notbau** (er erschüfe Material) und **keinen Verfall** — die Baustelle wartet auf den Spieler, er kann sie aufgeben (Rest des Treuhandgelds zurück, geliefertes Material verfällt).
- **Kein Startkapital:** eine fertige Spielerstation beginnt mit 0 Cr (KI-Stationen bekommen 2000 Cr neues Geld); der Rest des Treuhandgelds verschwindet wie bei der KI als Kreditanteil, das eigene Bauschiff erhält die Montagegebühr (10 %) in die Spielerkasse.
- **Unterhalt** aus der Stationskasse, der Rest aus der Spielerkasse (die Regel der übernommenen Stationen). **Grundeinkommen höchstens der Unterhalt:** das Grundeinkommen der Typen (Raffinerie 1,5, Kolonie 30 je Tick) hält KI-Stationen am Leben; beim Spieler wäre es Geld ohne Ware zum Abschöpfen. Eine ruhende eigene Station kostet also nichts, verdient aber nichts — Geld kommt nur aus verkaufter Ware.
- **Nie als pleite oder unrentabel entfernt** (schon für übernommene Stationen so: Lebenszyklus und Überprüfung lassen Spielerstationen aus); keine Subvention (nur KI-Fraktionen).
- **Exportsenke des Spielers ohne Aufschlag:** der Planet zahlt einer Spielersenke nur, was sie bezahlt hat. Mit Aufschlag könnte der Spieler an seine eigene Senke verkaufen und 18 % neues Geld schöpfen. (In der Standardwelt ohnehin nicht baubar: alle Planetensektoren gehören KI-Fraktionen.)
- **Geld umbuchen:** „Besitz“ → „Stationen“: je Station Kasse, Produktion (Auslastung), Lager, Unterhalt und „+1000 einzahlen“, „−1000 auszahlen“, „Alles auszahlen“ (`PlayerBuilding.Transfer`, reine Umbuchung, Rentabilitätsmessung neutral). Nur fertige Stationen — das Treuhandgeld einer Baustelle bleibt gebunden. Die Stationsinfo zeigt „Deine Station: Produktion n %“.

## Missbrauchsprüfung (ehrlich)

Geprüft (Test `EigeneStationenTests.Missbrauch_KeineGeldschleifeUeberEigeneStationen` und Überlegung):
- **Kauf/Rückverkauf an der eigenen Station** — Geld wandert nur zwischen Spielerkasse und Stationskasse (Summe gleich); der Rückkaufdeckel (`PlayerLedger`) gilt auch dort, eigene Erzeugnisse nimmt die Station ohnehin nicht zurück (`NoIntake`). 30 Runden, mit und ohne Takt dazwischen: die Summe steigt nie.
- **Ruhende Station** — 3000 Ticks ohne Handel: kein Geldzuwachs (Grundeinkommen ≤ Unterhalt).
- **Baumaterial selbst liefern und aufgeben** — der Spieler bekommt für Lieferungen an die eigene Baustelle Geld aus seinem eigenen Treuhandgeld; beim Aufgeben kommt nur der Rest zurück: Summe = vorher (minus Einkaufspreis des Materials).
- **Eigene Exportsenke** — Planet zahlt genau den Ankaufspreis (kein Aufschlag).
- **Vermögensabgabe** der Spielerstation fließt in die Spielerkasse (Umbuchung, keine Bremse beim Spieler). **Instandhaltung** erstattet die Spielerkasse der eigenen Station (Umbuchung).
- **Eigene Werft/Raffinerie/Reparatur** — Kauf von Schiffen, Treibstoff, Reparatur an der eigenen Station bezahlt die eigene Station (Umbuchung, Material wird wirklich verbraucht); Schiffsverkauf im Hangar zahlt ½ des Materialwerts — Verlust.
- Nicht ausgeschlossen, aber kein Geldkreislauf: Die eigene Station verkauft Ware an NPC-Händler zum Marktpreis und kauft Zutaten — das ist die gewollte Einnahme (echte Ware, echtes Geld anderer).

## Prüfungen

Tests `EigeneStationenTests` (12): Schalter und Katalog, Platzregel = KI-Regel mit Gründen, Bedingungen (fremder Sektor, Geld, Schiffsabstand, abgedockt, Versteck, Planet), Kosten/Treuhand/eigene Grenzen/zählt nicht gegen die KI, Aufgeben, Fertigstellung mit eigenem Bauschiff (Besitzer, Drehung, kein Startkapital, nie pleite entfernt), KI-Bauschiffe nehmen keine Spielerbaustelle/kein Notbau/NPC-Händler liefern, Drehung gespeichert und gehasht, Speichern/Laden mitten im Bau bitgleich, Schalter aus = gleiche NPC-Welt, Umbuchung Nullsumme, Missbrauch, Grundeinkommen gedeckelt. Selbsttest-Stufe 143 (`SelfTest.PlayerBuild.cs`). Prüfwerkzeug: Zustände `kz-build`, `flug-platzierung2` (grün) und `flug-platzierung-rot`.

## Ausgleich nach dem Bot-Test: kein Baulimit, Bau in fremden und Piratensektoren, Wirtschaftsstationen wehren sich

Die Entscheidungen oben („nur eigene oder herrenlose Sektoren“, „höchstens 2/10/4“) sind durch drei Nutzerentscheidungen ersetzt (Schalter in `rules`, Code-Vorgabe = alte Regel, Standardwelt an):

- **Kein Baulimit** („Spieler soll kein Baulimit haben“): `playerMaxSites`, `playerMaxStations`, `playerMaxStationsPerSector` gelten mit **0 als unbegrenzt**; die Standardwelt setzt alle drei auf 0. Auch die Zahl gleichzeitiger Baustellen ist frei — technisch nötig ist sie nicht: jede Baustelle bindet ihr Treuhandgeld sofort und braucht zur Montage ein eigenes Bauschiff vor Ort. Platzregel, Sektorbedingungen und Kasse gelten weiter. Damit ist auch der Botbefund „39 von 10“ (eroberte Stationen zählten gegen die eigene Obergrenze) erledigt — die Anzeige nennt keine Obergrenze mehr („Eigene Baustellen (n)“).
- **Fremde Sektoren** („Bau auch möglich in Sektoren anderer Fraktionen“, `playerBuildForeignSectors`): erlaubt, solange der Spieler mit dem Besitzer **nicht im Krieg** ist, dessen Beziehung zu ihm **über** `hostileRelation` (−0,15) liegt und **keine durchgesetzte Sperre** ihn ausschließt (Stufe ≥ 4 schließt alle Fremden aus, jede Stufe ≥ 1, die gegen ihn gerichtet ist, ebenso). Der Einfluss der Spielerstation zählt normal in der Sektorkontrolle. Wird der Sektor dadurch zwischen Spieler und Besitzer **umkämpft** (beide über `contestedShare`), sinkt **nur diese eine Beziehung** um `contestOpinionLoss` je Beziehungsschritt (100 Ticks) — dieselbe Regel wie zwischen KI-Fraktionen, Dritte bleiben unberührt (Test `Umkaempft_SenktNurDieBeziehungZumBesitzer`). Das ist bewusst teuer (0,02 je 100 Ticks): wer einem Besitzer den Sektor streitig macht, verärgert ihn bald bis zur Feindschaft — danach verweigert der Besitzer weiteren Bau.
- **Piratensektoren** („auch in Sektoren mit Piratenversteck“, `playerBuildHideoutSectors`): erlaubt (Abgrund). Der Abstand zum Versteck folgt der gemeinsamen Platzregel wie zu jeder Station. Überfälle laufen nach den normalen Regeln (Piraten überfallen Schiffe, nicht Stationen; das Versteck hat Einfluss 0). Gründung von Behörde/Hauptquartier bleibt dort verboten (eigene Regeln).

**Wirtschaftsstationen wehren sich** (`economicStationDefense`, Botbefund: ein Zerstörer für ≈ 7 900 Cr nahm geschützlose Wirtschaftsstationen in 70–300 Ticks): Wirtschaftsstationen der Größe M/L/XL **ohne** eigenen `defense`-Abschnitt bekommen eine Vorgabeverteidigung — Hülle = Grundhülle × 3 (M 2 400, L 4 200, XL 7 500), Schild = 10 % der Grundhülle (M 80, L 140, XL 250; lädt 2 % je Sekunde), Panzerung 10, Geschütze 1/2/2 × Laserkanone S (`economicStationGuns`). Die Geschütze feuern nur auf Angreifer der Station selbst (`economicGunsSelfDefenseOnly`): Überfälle in der Nähe und die NPC-Wirtschaft ändern sich nicht (ohne Krieg bitgleich). Regierungsstationen, Werft, Versteck, Kleinstationen und S-Stationen behalten ihre Werte. Nach einer Kapitulation kann eine Station **480 Ticks (120 s, wie IP2)** nicht erneut kapitulieren (`capitulationCooldownTicks`; Station.CapitulationLockUntil gespeichert).

## Stationsverschleiß (Ausbau Punkt 8, umgesetzt)

Bis hier war offene Instandhaltung (Phase 15) nur ein Statuswert — ohne Material verfiel nichts. Jetzt hat jede instand gehaltene Station einen **Zustand** (`Station.Integrity`, 0–100 %, gespeichert additiv und gehasht nur, wenn ≠ 100 %). Schalter `stationWear` (Code-Vorgabe aus = alte Regel, Standardwelt an; Regeln in `Model/EconomyRules.Wear.cs`, Logik `Simulation/StationWear.cs`, aufgerufen aus `MaintenanceSystem`, Takt 50, skaliert mit dt, ohne Zufall).

- **Verfall:** Liegt die offene Instandhaltung (Basiswert) über `wearBacklogShare` (50 %) des Tagesbedarfs, sinkt der Zustand um `wearLossPerDay` (1 %) je Tag. **Regierungsstationen** (jede Behördenart) und **geschützte Startstationen** (`BankruptcyProtected` aus der Welt) höchstens bis `wearProtectedFloor` (50 %).
- **Erholung mit Material:** Liegt der Rückstand unter `wearRecoverBelowShare` (10 %), repariert die Station mit Material aus ihrem Instandhaltungslager: +`wearRecoverPerDay` (2 %) je Tag, je 1 % Zustand `wearRepairNeedPerPoint` (0,5) Tagesbedarfe — +2 %/Tag kosten also einen zusätzlichen Tagesbedarf; fehlt Material, nur anteilig; nie über 100 %. Die Fraktionskasse erstattet das Reparaturmaterial wie die Instandhaltung.
- **Wirkung:** unter `wearSlowBelow` (70 %) laufen Rezepte mit dem Faktor Zustand ÷ 70 % auf Zutaten **und** Ausstoß je Takt (gleiche Wirkung wie eine um den Kehrwert längere Taktzeit, ohne neuen Zustand und ohne Zufall); unter `wearStopBelow` (30 %) steht die Produktion (zählt als Pause, nicht als Zutatenmangel). **Andocken, Handel und Dienste bleiben** — eine stillstehende Station kann also weiter beliefert werden und sich erholen. Geschützte/Regierungsstationen kommen nie unter 50 % und laufen schlimmstenfalls mit 71 %.
- **Notinstandhaltung** (`wearEmergencyBelow`, Standardwelt 75 %, Code 0 = aus): liegt eine Station einer **KI-Fraktion** unter 75 % und ist ihr Rückstand über der Verfallsschwelle, kauft die Kasse den offenen Rückstand zum Basispreis × `wearEmergencyMarkup` (2) — nur aus `FactionViability.Spendable`, nie aus der Rücklage. Das Material wird nicht aus der Wirtschaft gezogen (Geldsenke wie der Notbau, `TreasuryUpkeep` „wear_emergency“, Ereignis `StationWearEmergency`). Damit bleibt der Zustand knapp unter 75 % stehen; erholen kann sich die Station nur mit echtem Material. Spielerstationen bekommen keine Notinstandhaltung (sie verfallen, bis der Spieler liefert). Eine Fraktion ohne Geld lässt ihre Stationen verfallen; ungeschützte Stationen, die dadurch stillstehen, verlieren Geld und fallen über die Rentabilitätsprüfung (Phase 22, `StationReview`) heraus; geschützte und Regierungsstationen halten 50 % (keine Zerfallsspirale).
- **Anzeige:** Stationsinfo „Zustand n %“ und darunter die Wirkung („Produktion 79 %, erholt sich“, „verfällt: Instandhaltung offen“, „Stillstand (Produktion steht)“); Sektoransicht der Kommandozentrale (Karte der gewählten Station) zeigt die Zeile bei Verschleiß und für eigene Stationen; „Besitz → Stationen“ stellt den Zustand vor die Lagerzeile. Balance-Werkzeug: Zeile „Stationsverschleiß (Punkt 8)“ (Stationen, Mittel, unter 70/30 %, Wechsel, Reparatur, Notinstandhaltung, schlechteste mit offenem Rückstand), Optionen `--wear on|off`, `--wearbid`, `--weardays`, `--wearrepair`.

**Warum die Notinstandhaltung (Messung).** Ohne sie blieben im großen Maßstab die kleinen Stationen (Wasserwerke, Elektrolysen, Farmen, Kraftwerke; Tagesbedarf 2–3 Stahl) **nie** beliefert: Ein Wunschbestand von zwei Tagesbedarfen lohnt keinem Händler die Fahrt (Gewinn × Menge minus Unterhalt × Flugzeit), sie verfielen ununterbrochen 1 %/Tag. 300 000 Ticks ohne Notinstandhaltung: 63 von 85 Stationen unter 70 %, 4 gebaute auf 0 %, Export Nahrung/Konsumgüter/Luxus −6/−13/−32 %. Verworfen: höheres Gebot der verschlissenen Station (`wearMaxBidFactor` 1,6–2,0) und größerer Wunschbestand (`wearStockDays` 6–15 Tage) — beides zog Stahl aus der Konsumgüterkette: 60 000 Ticks Konsumgüterexport −35 bis −90 %, 300 000 Ticks −43 % (Luxus −59 %). Beide Knöpfe bleiben als Regel (Vorgabe 0 = aus).

**Messung** (Release, Standardwelt, vorher = `--wear off --navycool off`):

| Lauf | Hash vorher → nachher | Preise | Ø Zustand (Messmittel) | unter 70/30 % | Notinstandhaltung | Instandhaltung erstattet | Export Nahrung/KG/Luxus |
|---|---|---|---|---|---|---|---|
| 20 000 | 48ECEC8C1781997D → 6D3C01B1ED7DEBCD | im Zielbereich | 94,4 % (97,0 %) | 0 / 0 | 0 | 118 235 → 121 602 Cr | 19 522/2 365/353 → 19 880/2 206/355 |
| 60 000 | 8B66C504B54B9DA3 → C0FC1F81475E9B0D | im Zielbereich | 86,4 % (91,7 %) | 0 / 0 | 0 | 488 315 → 507 867 Cr | 72 311/10 981/2 515 → 72 438/10 769/2 476 |
| 60 000, Saat 2 | 3F4F62E592FAF41B → 57FF1CB0DF3ADF74 | im Zielbereich | 86,5 % (92,2 %) | 0 / 0 | 0 | — | 87 157/8 658/940 → 76 695/10 045/2 019 |
| 300 000 | D59605CF2FDEB0EF → 36FADEC9DA5EB827 | im Zielbereich | 85,2 % (85,9 %) | 0 / 0 | 5 569× · 940 754 Cr | 2 809 539 → 2 814 810 Cr | 388 965/66 073/15 286 → 390 387/66 589/14 815 |

Stahl Ø Preis/Basis im letzten Viertel 1,23/1,21/1,19 → 1,21/1,17/1,18; das Reparaturmaterial ist 3–10 % zusätzliche Instandhaltungsnachfrage (Stahl, Hüllenplatten, Elektronik). Die Notinstandhaltung kostet über 300 000 Ticks 0,94 Mio. Cr (≈ 4 % der Abgaben in die Kassen); der Kassenanteil an der Geldmenge bleibt 27–28 %. Keine Station fällt unter 70 %, keine Stilllegung durch Verschleiß, keine Händlerpleiten. Die schlechtesten Stationen sind die kleinen Startstationen, die nie beliefert werden (75 %, gedeckt durch Notinstandhaltung). Der Spieler spürt den Verschleiß an eigenen Stationen (keine Notinstandhaltung) und in Kriegen/Pleiten (leere Kasse → Verfall bis 50 % bzw. Stillstand ungeschützter Stationen).

Tests `StationsverschleissTests` (13, mit Nachtrag 2b): Schalter, Verfall 1 %/Tag bis 0, geschützte/Regierungsstationen nicht unter 50 %, Erholung +2 %/Tag mit einem zusätzlichen Tagesbedarf und anteilig ohne Material, Notinstandhaltung (nur unter 75 %, Preis, nie unter die Rücklage, nie Spielerstation), Produktion 100 %/80 %/0 % je Zustand und Regel aus, Speichern/Laden bitgleich und Hash nur bei ≠ 100 %, Langlauf 20 000 Ticks Standardwelt. Rücknahme `StationsverschleissTests.RevertWear` in der Kette über `BalanceFixTests.RevertBalanceFix`. Selbsttest-Stufe 149 (`SelfTest.Wear.cs`).
# Ungenutzte Regale werden günstiger (Ausbau Punkt 12, umgesetzt)
# Ungenutzte Modulregale werden günstiger (Ausbau Punkt 12, umgesetzt)

Nur **Modulregale** — stock-only Markteinträge einer Modulware (`Station.IsStockOnly`, Warenkategorie „module“), also die Modulregale der Werften und Handelsstationen. Exportsenken, Instandhaltungseinträge, Forschungslager, Lagerhaus und Munitions-/Raketenregale bleiben unberührt (dort hätte ein halber Preis Gebote und Lieferungen verzerrt).

- **Bewegung** = jede Änderung des Bestands, gleich über welchen Weg: Handel über das Rückkaufbuch, aber auch Verbrauch ohne Handel (Schiffsbau der KI, der Polizei, von Kriegsschiffen und des Spielers über `ShipPurchase.Consume`, Upgrades, Reparatur, Ausrüster). Das `IdleShelfSystem` (Intervall 100, Trade-Modul) vergleicht dazu den Bestand mit dem zuletzt beobachteten (`StockEntry.SeenAmount`) — eine Nahtstelle statt eines Aufrufs an jedem Verbrauchsweg. Handelsbuchungen merken die Bewegung zusätzlich sofort, damit ein Kauf vom vergünstigten Regal den Rabatt schon im nächsten Tick beendet.
- Ist ein Modulregal `idleShelfTicks` (20 000) lang unbewegt, sinkt sein Ziel einmal um 1 (mindestens 1), und solange es mindestens eine Einheit hat, verkauft es zu `idleShelfPriceFactor` (0,5) × Marktpreis. Ein leeres Regal behält sein Gebot (es hat nichts zu verkaufen; ein halbes Gebot würde es nur seltener auffüllen).
- **Missbrauch:** Ein vergünstigtes Regal ganz leerkaufen bringt höchstens den Rabatt auf wenige Einheiten (Regalziele 1–8), einmal je 20 000 Ticks und Regal; der Rückverkauf an derselben Station ist durch das Rückkaufbuch auf den Kaufpreis gedeckelt.
- **Balance-Werkzeug:** Ein vergünstigtes Modulregal liegt regelgemäß nahe am Preisboden; es zählt nicht als „unterer Deckel“ (HINWEIS), sondern steht in der Zeile „Ungenutzte Modulregale“.

Regeln in `EconomyRules.IdleShelves.cs` (`idleShelfActive`: Code aus, Standardwelt an; `idleShelfTicks`, `idleShelfPriceFactor`). `LastMove`/`SeenAmount` additiv gespeichert, im Hash nur gemischt, wenn gesetzt; deterministisch, kein Zufall. Tests `IdleShelfTests`.

# Luxusexport-Start (Ausbau Punkt 11, umgesetzt)

Luxuswerkstatt hält Platin und Elektronik mit [150, 300] (statt Rezept-Standard 150); zweite Luxuswerkstatt „Luxuswerkstatt Kalypso“ (Id 89) nahe Planet Tethys. Die zusätzlichen Platin-/Elektronikfahrten banden Händler, die vorher Wasser fuhren (Farmen ohne Wasser 394 → 683 von 3 604 Messpunkten, Standard-Seed; mehr Händler halfen kaum); deshalb ein viertes Start-Wasserwerk „Wasserwerk Gamma“ (Id 90, am Eisfeld, Nachbar Kalypsos): wieder 471. `maxStations` 73 → 75, der Lebenszyklus behält seinen Spielraum.

# Welle R: Stationsausbau ehrlich und lohnend

Siehe docs/POLITIK.md „Welle R“ (R1). Die Ausbauzeile in „Besitz → Stationen“ verspricht Mehrabsatz nur, wenn die Station ihre Takte ausschöpft (pausiert
< 15 %, Zutatenmangel < 30 %), sonst „Absatz begrenzt“/„Zutaten fehlen“/„Station steht“. Jede Stufe senkt den Instandhaltungsbedarf eigener Wirtschafts-
stationen um 10 % (`stationUpgradeMaintenanceCut`) — gesparte eigene Ausgabe, keine Geldschöpfung.

## Größere Stationen (Maßstab, Handy-Test A15)

Befund am Gerät: das eigene Schiff war fast so groß wie die Stationen. Regel `rules.stationRadiusScale` (Code 1 = wie bisher, Standardwelt **4**) und
`rules.smallStationRadiusScale` (Code 1, Standardwelt **2**) multiplizieren beim Weltaufbau den Körperradius jedes Stationstyps (Klassenradius bzw. JSON
`radius`): S 10 → 40, M 15 → 60, L 22 → 88, XL 30 → 120; Kleinstationen (XS) nur × 2 (Satellit 5,2, leichte Plattform 7, schwere 16), damit sie im
Verhältnis bleiben. Gespeichert wird wie bisher der Typradius (`StationTypeSave.Radius`), alte Spielstände bleiben, wie sie sind.

- **Eine Größe überall:** Hindernis (`Obstacle.Radius`), Andockpunkt (Radius + 7), Schutzradius (Radius + 20), Geschützreichweite ab Außenhaut, Belagerung,
  Fluchtpunkte, Gürtel-/Felsabstände, Platzregel (`StationPlacement`), Lebenszyklus-Bauplatz und das Stationsmodell (`StationModels`, Ebenenradius =
  Körperradius) folgen alle dem Radius — nichts davon musste einzeln geändert werden. Feste Abstände ab der Stationsmitte wurden auf den Radius umgestellt:
  „am Bauplatz“ (`ConstructionRules.OnSite` = 30 + Radius − 15) und der Suchring für freie Plätze (`Outposts.FreeSpot`: Suchweite × Faktor + 2 × Radius × (1 − 1/Faktor) —
  Sektorbehörde, Hauptquartier, Kleinstationen, Banditen).
- **Startwelt:** bei Faktor 4 überlappt nichts (kleinster Abstand zweier Rümpfe 49 m, Test `SkalierungTests.Standardwelt_GrosseStationen_UeberlappenNichts`);
  bis Faktor 4,5 gemessen ohne Überlappung. Das Zufallsuniversum rechnet den Faktor beim Platzieren mit (Radius × Faktor ÷ Sektormaßstab in Grundkoordinaten).
- **Kamera:** in der Nähe einer Station zoomt die Standardansicht nach deren Radius heraus (M ≈ 1,5 · L ≈ 2 · XL ≈ 2,5, Umkreis 40 + 0,6 × Radius).
- **Rücknahme für Referenz-Hash-Tests:** `SkalierungTests.RevertScale` (erste Zeile von `ForschungsboniTests.RevertResearchEffects`, damit von `RevertSchutz`).
- **Gemessen** (Release, Standardwelt; vorher = main a4a4e5f): 20 000 Takte Hash 39A0644E00D43706 → E9C9D0D8D73D554E, 60 000 C6A0A53C1BF98F19 →
  7B585D4B1801C014; beide „Preise im Zielbereich“; Händlerfahrten Ø 167 → 177 bzw. 158 → 167 Takte (Umwege um die größeren Stationen); Export bei 60 000
  Nahrung/Konsumgüter/Luxus 71 034/13 274/3 529 → 70 804/13 204/3 438; Verlustquote 0,42 → 0,32 % bzw. 0,30 → 0,34 %; zwei Händlerpleiten in den ersten
  5000 Takten (vorher keine).

## Stationsabstand (Nutzerwunsch: „Stationen nicht so nah beieinander, Piratenverstecke weit weg von der Sektormitte, Abstandsgrenze verdoppeln“)

Regelschalter `rules.stationSpread` (Code aus = alte Positionen und alte Abstände, bitgleich; Standardwelt an; Werte in `Model/EconomyRules.StationSpread.cs`).
`StationsabstandTests.RevertStationSpread` ist die erste Zeile von `SchutzKonvoiTests.RevertSchutz`,
`TestWorlds.Def` schaltet die Regel für ältere Tests aus (Umgebungsvariable `SPACESIM_SPREAD=on` schaltet sie dort an).

- **Gemessen wird Rand zu Rand** (Abstand der Mittelpunkte minus beide Radien). Die bestehende Regel (`StationPlacement`, Lebenszyklus-Bau und Spielerbau-Geist)
  verlangte 20 (`Outposts.FreeSpot` für Kleinstellungen 15). Mit der Regel: `stationGapFactor` 2 → 40 (Kleinstellungen 30). Tore (Radius + 35), Gürtelmitten
  (+30), Felsen (+6) und Sonne bleiben unverändert.
- **Startstationen der Standardwelt:** die Weltdatei hielt durch den Sektormaßstab schon 49–55 in Delta/Vesta/Aurelia (sonst 146–435), die verdoppelte
  Grenze 40 hätte dort nichts bewegt. Deshalb zusätzlich `startStationGap` 80: `Simulation/StationSpread.Apply` (aufgerufen von `WorldBuilder` nach den Sonnen,
  Id-Reihenfolge, kein Zufall) rückt Stationen, die zu einer Station mit kleinerer Id näher als 80 liegen, zum nächsten freien Platz (Ringsuche um die alte
  Stelle, volle Platzregel gegen Tore/Felder/Felsen/Sonne/Fläche). Nur Stationen, die die Startlücke verletzen, wandern.
- **Piratenverstecke** (`StationType.Hideout`, also auch `bandit_seat`): mindestens `hideoutOuterShare` 0,7 × Platzierungsradius (150 × Maßstab) von der
  Sektormitte. In der Weltdatei liegen sie schon bei 1,9 (Delta, Abgrund) bzw. 0,92 — sie bleiben stehen; verletzt eines die Regel, wandert es
  nach außen/zur nächsten freien Stelle (Verstecke dürfen wie bisher hinter der Platzierungsfläche liegen, aber nicht weiter als bisher + 20).
  Neue Verstecke/Banditensitze: `Bandits.Spot` (Ausbau, Expansion) und `BanditSeatLoss.TryReseat` nehmen ohne eigenen Anker `StationSpread.OuterAnchor`
  (Rand, Richtung nach Sektor-Id gestreut) statt der Sektormitte.
- **Dichte Sektoren:** Gürtel (Radius 86), Felsen (+45) und Tore lassen nicht überall 80 zu; dann nimmt `Relocate` die größte erreichbare Lücke (nie unter 40).
  Der Selbsttest und `StationsabstandTests` verlangen ≥ 65.
- **Gemessen** (kleinste Lücke je Sektor, vorher → nachher): Delta 49,4 → 82,8 · Vesta 50,5 → 75,5 · Aurelia 55,4 → 74,3 (dichte Gürtel; vorher erreichten 80,3 in
  einer Zwischenfassung mit schwächerer Felsregel, die den Pfadplaner-Test `AllKeyPointPairs_HaveCollisionFreeLegs` brach) · übrige Sektoren ≥ 146 unverändert; Verstecke Delta/Abgrund 1,94/1,89/0,92 unverändert. Balance 20 000 Takte (`--spread off|on`): beide Exit 0, „Preise im Zielbereich“,
  Karte zusammenhängend.
- Tests `StationsabstandTests`, Selbsttest-Stufe 231 (`SelfTest.StationSpread.cs`).

## Stationsabstand 2 (Handytest: „Stationen zu nah aneinander — weiter auseinander, auch in Zufallswelten“; Banditenverstecke)

Die erste Stufe (Lücke 40 neu / 80 Start) reichte nicht. Werte der Standardwelt (`default-world.json`, Regel `stationSpread` bleibt der Schalter):

| Wert | vorher | jetzt | Wirkung |
|---|---|---|---|
| `stationGapFactor` | 2 | **8** | Lücke Rumpfkante-zu-Rumpfkante für neue Stationen (Lebenszyklus, Panikbau, Spielerbau) 40 → **160** (`StationPlacement.Check`) |
| `startStationGap` | 80 | **200** | Startlücke, die `StationSpread.Apply` beim Weltaufbau herstellt |
| `hideoutGap` (neu) | – | **300** | Mindestlücke Versteck ↔ jede andere Station (Weltaufbau, Zufallsgenerator, **und** neue Stationen halten sie zu Verstecken: `StationPlacement.GapTo`) |

- **Verschieben (`StationSpread.Relocate`)** arbeitet jetzt mit einem Erfüllungsgrad (kleinste Lücke ÷ Soll-Lücke des Paares, Versteck-Paare 300): der nächste Platz, der
  alle Soll-Lücken erfüllt, gewinnt; sonst der beste erreichbare, nie unter 40 und nur wenn besser als jetzt. Verstecke prüfen gegen alle anderen Stationen, die übrigen
  gegen die mit kleinerer Id.
- **Neue Verstecke/Banditensitze** (`StationSpread.OuterAnchor`): aus 24 Richtungen die mit dem größten Abstand zur nächsten Station und zum nächsten Tor (statt einer festen Richtung nach Sektor-Id).
- **Kleinstationen** (`Outposts.Fits`) behalten die alte Lücke 30 (Faktor höchstens 2): Satelliten/Stellungen sollen an ihrer Station stehen.
- **Zufallsuniversum** (`UniverseGenerator.FindSpot`): erst mit Start-/Versteck-Lücke in Weltmaß ÷ Sektormaßstab innerhalb der Platzierungsfläche (1500 Versuche), gibt es dort keinen Platz die alte Lücke 26; danach greift wie in der Standardwelt `StationSpread.Apply` (der Generator übernimmt die Regelwerte der Basisdatei).
- **Grenzen:** dichte Sektoren (Delta 12 Stationen, Vesta) haben keinen Platz für 200 — ein 1170 × 1170-Sektor fasst bei Lücke 200 etwa sechs Stationen neben Gürteln und Felsen; dort die größte erreichbare Lücke.
- **Banditenversteck „Sol“/Startpaket Jäger:** in der Standardwelt liegen die Verstecke (Delta 1,94, Abgrund 1,89/0,92 × Platzierungsradius) schon außerhalb der Fläche, in Delta 474 von der nächsten Station, 1111 vom Startpunkt des Jägers; ein Sektor „Sol“ gibt es weder in der Weltdatei noch im Namensvorrat — gemeint sind vermutlich nachträglich gebaute Banditen-Werke/Sitze (Mitte) und Zufallswelten; dort gilt jetzt die 300er Versteck-Lücke (Test `CheckHideouts` in Standard- und Zufallswelt).
- **Gemessen (kleinste Lücke je Sektor, Rand zu Rand; vorher = Regel aus, nachher = 160/200/300):**
  Standardwelt Alpha 150 → 197 · Beta 162 → 202 · Gamma 216 → 216 · Delta 49 → 82 · Borealis 159 → 201 · Vesta 51 → 84 · Hephaistos 146 → 198 · Aurelia 55 → 191 · Kalypso 256 · Abgrund 435.
  Zufallswelt (24 Sektoren, Seed 7): kleinste Lücke vor Apply (Regel aus, Generator mit Lücke) 83–366, nach Apply Varuna 85 · Kappa 91 · Vela 108 · Cygnus 117 · Triton 126 · Pegasus 130 · alle übrigen ≥ 186; Verstecke ≥ 331 von der nächsten Station.
  Balance 40 000 Takte (`--spread off|on`): beide „Preise im Zielbereich“, Karte zusammenhängend; Stationen 137 → 133, Händler 66/62, Schürfer 59/57, Kassenanteil 27 % beide, Munitionspreis letzte 25 % 1,45× → 2,28× (längere Wege, ohne Hinweis).
- Tests `Stationsabstand2Tests`, Selbsttest-Stufe 231 (alte Grenzwerte 65/40 bleiben gültig).

## Baustellen-Paket: Gründungen als Baustelle, Baustand sichtbar
Regeln und Zusammenhang: docs/POLITIK.md „Gründungen als Baustelle“ (Regeln `foundingSites`, `playerPolice`). Für die Baustellen selbst ändert sich nichts: Treuhandgeld, Stückliste,
Bauschiff mit Befehl „Bauen“, Montage (`constructionAssemblyTicks`), Fertigstellung in `ConstructionRules.Complete`. Neu ist die **Anzeigeableitung** `ConstructionInfo` (Core, rein):
`SiteStatus.Overall` = Gesamtstand 0..1 (Material zählt 80 %, die Montage 20 %, `ConstructionInfo.MaterialShare`), `Missing` (fehlende Waren), `Assembling`, `AssemblyShare`,
`AssemblyLeftTicks`/`AssemblyLeftSeconds`, `BuilderShip`, `Percent`; `ConstructionInfo.Tag` = „Baustelle Stahlwerk · 45 %“; `ConstructionInfo.OwnSites` = alle eigenen laufenden Bauten.
`PlayerFounding.FreeBuilders` liefert die freien eigenen Bauschiffe (Bauausleger, ohne Baustelle, erreichbar; nächstes zuerst).
**Bauschiff schwebt** (Handytest „Im Moment dockt Polier nur an“): die Simulation parkt ein Bauschiff am Liegeplatz der Baustelle (`Station.DockPoint`, `Universe.FinishTransit` setzt
`DockedAt`; dort wird abgeladen) — nichts davon ändert sich, **es ist nur die Ansicht**. `Simulation/BuilderWork.Of` (rein, kein Zustand, keine Zufallszahl, keine Wirkung auf den
Hash) liefert für ein zugeteiltes Bauschiff in Reichweite einen Arbeitspunkt am Rand der Baustelle (Radius + `BuilderWork.Hover` 7, langsames Pendeln und Schweben), den Rumpf zugewandt, und
`Working` (Material komplett, Montage läuft). `Materializer.Snapshot` setzt das Bauschiff dorthin (`ShipSnapshot.Working`). Weder Regelschalter noch Spielstandänderung nötig.

## Kleinstationen: Geldquelle über den Debug-Bereich (Geldverlauf-Runde)
Befund (Handytest „Spionagesatellit macht richtig Schotter“, gemessen mit dem Geldverlauf, `GeldverlaufTests.Satellit_*`): der Satellit (`satellite_sensor`, Außenposten, Einkommen 0, Unterhalt 0,1/Tick, keine Dienste, nicht eroberbar) ist **kein laufender Verdiener** — mit und ohne eigenen Satelliten bleibt die Kasse über 6000 Ticks gleich (mit: −90 Cr Unterhalt). Die Quelle ist **einmalig 10 000 Cr je Satellit**: Kleinstationen sind kein baubarer Typ (`PlayerBuilding.IsBuildableKind`), der Spieler bekommt sie nur im **Debug-Bereich** (`DebugSpawn.SpawnStation`), und jede mit `StationFactory.Create` erzeugte Station beginnt mit 10 000 Cr Stationskasse. `PlayerBuilding.TransferIssue` ließ das Abheben von jeder eigenen fertigen Station zu — „Umbuchen“ zog die 10 000 Cr in die Spielerkasse (Satellit 1 200 Cr Baukosten, im Debug-Bereich ganz ohne Kosten). Im Geldverlauf stand das als „Umbuchungen +10 000“. Nicht betroffen (geprüft): Zerstören/Erobern (Satelliten nicht eroberbar, Zerstörung zahlt nichts, Plünderung nur mit der Banditenwelle), Sektorsteuern (Einfluss 0), Intel (zahlt nur der Spieler), Kleinstationen der Fraktionen (`OutpostBuilderSystem` setzt die Kasse auf 0).
Behoben mit Regel `playerStationNoMint` (Code aus = altes Verhalten, Standardwelt an; `EconomyRules.Geldverlauf.cs`): im Debug-Bereich erzeugte Stationen beginnen mit leerer Kasse („kein neues Geld“ wie Spielerbau und Hauptquartier), und aus Kleinstationen lässt sich nichts abheben. Schlüssel in der Strip-Liste der Migration, zurückgesetzt von `SpalterNahTests.RevertSplitRange` (erste Zeile von `RevertSchutz`).

## Sektorgröße: Spanne 4–11 (Nutzerwunsch „Sektorgröße stark vergrößern und RNG pro Sektor“, dann Entscheidung „Kleiner: Spanne 4–11“)
Erst gebaut als Spanne 6–16 (≈ ×2,3; Messung unten in „Vergleich“), dann auf Nutzerentscheidung **„Kleiner: Spanne 4–11“** (≈ ×1,5 gegenüber Runde 44 mit 3–8) umgestellt: weiter **jeder Sektor ein zufälliger Wert**,
Standardwelt einmal fest ausgewürfelt, Zufallsuniversum je Seed. Die Bindungen der Runde 44 gelten weiter: Gürtel wandern mit dem Maßstab, behalten Größe und Dichte; Reisetempo **nicht** schneller (Ausgleich nur über Kapazität,
Laderäume/Puffer, Zeitfenster, Flottengrenzen); Zeitraffer auch für den eigenen Flug.

**Maßstäbe der Standardwelt (einmal ausgewürfelt, fest in `default-world.json`).** Würfel: Python `random.Random(4411)`, je Sektor in Dateireihenfolge `uniform(4, 11)` auf eine Nachkommastelle (`SectorScales`, Test
`Standardwelt_WuerfelProtokoll_Reproduzierbar`). Alpha 4,9 (Runde 44: 5,0) · Beta 8,6 (5,7) · Gamma 7,3 (7,3) · Delta 5,1 (3,9) · Borealis 9,5 (4,1) · Vesta 5,3 (3,1) · Hephaistos 10,0 (3,6) · Aurelia 4,2 (3,0) ·
Nebelmark 10,4 (3,8) · Kalypso 6,9 (5,6) · Abgrund 4,2 (7,9) · Leere (Sprungsektor) 9,7 (4,4). Mittel 7,2 (vorher 4,9, ×1,46); elf verschiedene Werte (Aurelia und Abgrund würfelten beide 4,2 — der Wurf bleibt, wie er ist).
Inhaltsprüfung `scale` weiter 1–20 (`SectorScales.Max`, harte Grenze). **Zufallsuniversum:** jeder Sektor würfelt seinen Maßstab aus dem Seed (`DeterministicRng`, `SectorScales.Min/Max2` 4–11, Sprungsektoren ohne Tore 4–7); die
Vorlagen-Vererbung der Wirtschaftssektoren (Herkunftsmaßstab ± 0,5) entfällt — jede Welt hat eigene Größenverhältnisse (docs/ZUFALLSKARTE.md).

**Zusammenspiel mit dem Stationsabstand (`stationSpread`).** Die Lücken sind in Weltmetern fest (160/200/300). Auch bei 4–11 erreichen alle Sektoren der Standardwelt die Ziel-Lücke (Test
`Standardwelt_StationsabstandZielLueckeErreicht_AuchInDichtenSektoren` grün).
Neue Stationen (Lebenszyklus, Spielerbau) finden mehr Platz (`HalfArea` = 150 × Maßstab).

**Ausgleich (nur soweit nötig, gemessen).** Die 6–16-Werte des Vorgängers wurden bei 4–11 auf die **Mitte zwischen Runde 44 und 6–16** gesetzt (das Maßstabsverhältnis ist 1,5 statt 2,3): zusammen mit unveränderten Gründerflotten ×2.
Gemessen (Standardwelt, Release; 60 000 Ticks Standardseed): Vorgänger-Werte (180/145 …) 6,00 Mio Ausfuhr, aber Medizin nur 28 %; Mitte 5,76 Mio (89 %), Medizin 87 %, Luxus 80 %, Konsum 85 %, Nahrung 105 %.
Werte alt (Runde 44) → neu (4–11): `maxTraders` 80 → 130, `maxMiners` 65 → 105 (Kapazitätseinheiten; beide Grenzen werden erreicht: 130,5/130 und 105,4/105), Gründerflotte Händler/Schürfer ×2 (51/39 → 102/78),
`raidReach` 350 → 525, `policeResponseRange` 600 → 900, `recipeStockTarget` 150 → 225, `exportDelayTicks` 800 → 600, `escortMinRemainingTicks` 200 → 300, Exportsenken `targetValue` 5000 → 7000, `overstockFactor` 2,5 → 3,0,
`fleetExpandCredits` (neu in der Datei, Code-Vorgabe 4000) 6500, `moduleFactory.inputTarget` 20 → 45 (drei Modulwerke), Antriebs-/Systemwerk `ticks` 20 → 12 und `target` 5 → 8, Werftregal `reactor_mk1` [5,5] → [12,12],
`fuelUse` aller Antriebe **weiter halbiert** (chem. S 0,001 → 0,0005, M 0,0015 → 0,00075, Mk2, Ion S/M, Fusion L). Das Tempo der Schiffe ist unverändert.

**Ist die Halbierung von `fuelUse` bei 4–11 noch nötig? (gemessen, ja)** Bei 60 000 Ticks Standardseed, Vorgänger-Ausgleich: unverändert (Faktor 1): zwei Händler-Pleiten, Treibstoffpreis 1,32 × Basis (3336 Tankkäufe, 2,25 Mio Cr statt 0,74 Mio),
Medizin-Ausfuhr 137, Erlös 5,47 Mio; Faktor 0,7 (Sprit je Fahrt wie vorher): eine Pleite bei 5000 Ticks, Erlös 5,26 Mio (mit dem neuen Mittel-Ausgleich: 5,30 Mio gegen 5,76 Mio bei Faktor 0,5, keine Pleite); Faktor 0,5: keine Pleite, Preis 1,01 ×.
Also bleibt die Halbierung (der Kraftstoff wird durch die längeren Wege und den Flottenzuwachs ohnehin teurer; eine Abschwächung auf 0,7 kostet rund 8 % Ausfuhr, Einzelläufe schwanken aber um ± 5 %).

**Vergleich vorher / 6–16 (Vorgänger) / 4–11 (jetzt)** — Standardwelt Standardseed, Release, Balance-Werkzeug; 3–8 = main 05bcc53 neu gemessen, 6–16 = Messung des Vorgängers (docs-Stand a8e54b7):

| Kennzahl | 3–8 · 20 000 | 6–16 · 20 000 | 4–11 · 20 000 | 3–8 · 60 000 | 6–16 · 60 000 | 4–11 · 60 000 |
|---|---|---|---|---|---|---|
| Hash | 0688B23C048BF5EF | A971630B0B188CC4 | 0BBCF73E327D5F51 | 72F13800B8BD5D6F | 5DFD92A4992BAE9A | FFAAA54070292C1D |
| Urteil Preise / Karte | im Zielbereich / zusammenhängend | ebenso | ebenso | ebenso | ebenso | ebenso |
| Fahrten Händler Ø / 90 % (Ticks) | 176 / 341 | 381 / 788 | 268 / 523 | 171 / 333 | 383 / 813 | 262 / 513 |
| Fahrten Schürfer Ø / 90 % | 164 / 329 | 357 / 846 | 274 / 637 | 154 / 300 | 348 / 709 | 269 / 540 |
| Kapazität Handel / Bergbau | 80,5 / 64,7 | 120 / 88 | 130,4 / 94,7 | 80,5 / 64,7 | 163 / 88 | 130,5 / 105,4 |
| Händler/Schürfer pleite (Ø je 5000) | 0 | 0 | 0 | 0 | 0 | 0 |
| Laderaum in Fahrt (Händler) | 27 % | 30 % | 25 % | 28 % | 31 % | 25 % |
| Kassenanteil | 23 % | 17 % | 20 % | 29 % | 24 % | 28 % |
| Ausfuhr Nahrung / Konsum / Luxus / Medizin | 15 931 / 2 543 / 660 / 1 041 | 14 469 / 449 / 28 / 56 | 19 165 / 1 649 / 173 / 373 | 68 238 / 13 779 / 3 623 / 5 495 | 73 274 / 8 335 / 1 398 / 790 | 71 960 / 11 700 / 2 909 / 4 775 |
| Ausfuhr-Erlös gesamt | 1,29 Mio | 0,33 Mio | 0,78 Mio | 6,45 Mio | 3,81 Mio (59 %) | 5,76 Mio (89 %) |
| Überfälle / Gefechte | 40 / 48 | 24 / 29 | 34 / 39 | 79 / 101 | 67 / 90 | 113 / 137 |
| Hinweise (Deckel / ohne Fahrten) | 22 (2 / 18) | 34 (10 / 23) | 19 (3 / 15) | 14 (0 / 14) | 20 (1 / 19) | 16 (3 / 13) |

Seeds 1–3 bei 20 000 Ticks (4–11 gegen 3–8): alle sechs Läufe „Preise im Zielbereich“, Karte zusammenhängend, keine Pleiten (3–8: Seeds 2 und 3 je eine Pleite). Händlerfahrten Ø 259–272 (3–8: 173–182); Ausfuhr Nahrung 19 305–20 783
(15 497–18 383), Konsumgüter 1 536–1 786 (2 728–3 038), Luxus 157–186 (337–605), Medizin 241–606 (476–499); Erlös 0,77–0,84 Mio (1,14–1,29).

**Ehrliche Grenzen.** (1) Beim Anlauf (20 000 Ticks) liegt der Ausfuhr-Erlös bei rund 60–70 % der Runde-44-Welt, bei 60 000 Ticks bei 89 % — längere Wege heißen längere Anlaufzeit der Ketten. (2) Überfälle: 113 gegen 79 bei 60 000 Ticks
(größere `raidReach`, längere Wege der Händler = mehr Gelegenheit), Gefechte laufen weiter; Polizeieingriffe 20 gegen 8. (3) Das Rechnerauslastungsproblem verhindert saubere ms/Tick-Werte (1,1–2,1 je nach Last, vorher 0,95–1,3).
(4) Geräte-Test auf dem Handy steht aus (Beschriftungsgrößen bei Kilometer-Abständen, Zeitraffer über 4–5 km im größten Sektor). (5) Die Rücknahme `fuelUse` ist wie oben gemessen nicht ratsam.

**Nebenbefunde beim Zusammenführen (alle behoben, kein Regelwechsel).** (1) `MissionRules.OfferStale` hielt bei Kopfgeldangeboten die Schiffsnummer in `target` für eine Station und erklärte das Angebot für abgelaufen, sobald es keine Station
mit dieser Nummer gab — sichtbar erst, seit die doppelte Gründerflotte die Schiffsnummern erhöhte (Selbsttest 42, „kein annehmbares Kopfgeld-Angebot“); jetzt gilt die Station-Prüfung nicht für `bounty` (Test `Kopfgeldangebot_MitHoherSchiffsnummer_...`).
(2) Die Rücknahme `RevertSektorgroesse` halbierte die Gründerflotte bei mehrfachem Aufruf (Ketten rufen sie zweimal) mehrfach — jetzt nur solange sie noch die doppelte ist; außerdem steht sie als erste Zeile in `RevertSchutz`, damit Tests, die die Standardwelt selbst parsen,
die Referenz-Hashes wieder erreichen; auf Runde 44 kalibrierte Tests bauen mit `TestWorlds.Runde44()` bzw. `RevertSektorgroesse` (EconomyFix, OpenPoints, ModuleGoods, Construction, IdleShelf, WelleP, Gefechtsbahn, Begegnungsbewegung). (3) Selbsttest: Stufe 320 nahm einen Sektor ohne
andockbare Station (Nebelmark, 10,4) und wartete nicht auf das Zeichnen der Maßstabsleiste; Sonne (Stufe 197) lief bei vollem Schub im selben Bild gegen den Sonnenkörper, in dem das Schiff verglühte (Rennen Aufprall/Hitze, jetzt halber Regler);
Target-Lock (Stufe 25/26) übernahm ein altes Abbauziel (Fels hat Vorrang vor dem Autopilotziel). Die Stufen „Tipp 5 öffnet die getroffene Zeile“ und „MW“ (Mehrfachwahl) sind auch auf main (05bcc53) lastabhängig (dort schlug „MW“ im Vergleichslauf einmal fehl).

**Rücknahme für ältere Tests.** `SektorgroesseTests.RevertSektorgroesse(def)` schreibt die Maßstäbe der Runde 44 und alle obigen Werte zurück (erste Zeile von `Runde44ScaleTests.RevertRunde44`, und `TestWorlds.Def` ruft sie auf, außer
`SPACESIM_SECTORS=v2`); der zurückgenommene 20 000-Tick-Hash ist wieder 0688B23C048BF5EF (Test `Zuruecknehmen_Standardwelt20000_BitgleichMitDemStandVorDerRunde`). Tests: `SektorgroesseTests`, Selbsttest-Stufe 320 (`SelfTest.Sektorgroesse.cs`).
Die Messläufe des Vorgängers bei 6–16 (alle Stufen des Ausgleichs, Messreihe: Flotten, Puffer, Annahmegrenze, Modulwerke, Treibstoff) stehen im Git-Verlauf (a8e54b7) dieses Abschnitts.

## Baustelle ohne Liegeplatz (Handytest: „Keine fertige Station – kein Andocken“)

**Regel** `rules.siteNoDock` (Code aus = alter Ablauf bitgleich, Standardwelt an, `siteHandoverRange` 40). Eine Baustelle (`Station.Site`) ist kein Liegeplatz mehr.

**Alter Ablauf (gemessen am Code).** `Universe.FinishTransit` setzte `Ship.DockedAt = StationAt(…)`; `StationAt` fand auch Baustellen. Händler und Bauschiffe liefen den `DockPoint` an, die Lieferung ging über `TradeActions.SellAll` → `ConstructionRules.OnDelivered`, der Spieler dockte an und handelte im Dock-Menü.

**Neu.**
- `StationAt` überspringt Baustellen: das Schiff parkt am Andockpunkt (Rand, außerhalb des Rumpfes, sichtbar), `DockedAt` bleibt leer. Die Liegezeit (`dockDwellTicks`) gilt auch dort (`Universe.SiteAt`), damit ein abladender Händler sichtbar bleibt. Die Planer (`Docking.Allows`) und die Wirtschaft (Lieferung, Treuhandzahlung, Bau) bleiben unverändert.
- Spieler: `Docking.Issue` verweigert („Baustelle: kein Andocken — Material im Raum übergeben“); in 40 Einheiten Abstand zur Außenhaut bietet die Kontexttaste „Material übergeben“ (`ContextKind.Handover`), wenn die Fracht etwas enthält, das die Baustelle annimmt. `SiteHandover.Deliver` = `TradeActions.SellAll` an der Baustelle (gleiche Preis-, Annahme-, Rückkaufdeckel- und Treuhandregel wie im Dock-Handel), Meldung „Material übergeben: … — Treuhand zahlt … Cr.“. Der Autopilot meldet bei Ankunft nur „Baustelle erreicht“.
- Anzeige bleibt: Schild mit Baustand, Zielkarte, Übersicht „Baustellen“.
- **Materialstrom** (nur Ansicht, `World/SiteTransfer.cs`): ein Ladestrahl vom liefernden Schiff zum Rand der Baustelle, Frachtkisten wandern im Bogen (Menge ∝ gelieferte Einheiten, 3–10 Kisten, 2,6 s). Ausgelöst von `ConstructionDelivered` im Spielersektor (Händler, Bauschiff, Spieler) und – kleiner, alle 2,4 s – vom Greifer des Poliers, solange er montiert.

**Messung** (Standardwelt, Seed 1, Balance-Tool `--sitedock on|off`; Ausgaben `/home/gerd/.cache/baustelle2/bal_*.txt`):

| Lauf | Hash | Baustellen angelegt/fertig/verfallen | Hinweise | Urteil | Karte |
|---|---|---|---|---|---|
| 20 000 an | E24DE63F9322DD69 | 6 / 6 / 0 | 10 | Preise im Zielbereich | zusammenhängend |
| 20 000 aus | B1894442C1444620 | 6 / 6 / 0 | 10 | Preise im Zielbereich | zusammenhängend |
| 60 000 an | AC51EE4B5522BC48 | 6 / 6 / 0 | 9 | Preise im Zielbereich | zusammenhängend |
| 60 000 aus | 76160A8D439128FD | 6 / 6 / 0 | 9 | Preise im Zielbereich | zusammenhängend |

Die Hashes unterscheiden sich nur durch `DockedAt` an Baustellen (und die Liegezeit dort); Bauzeiten, fertige Baustellen und Preise sind gleich. Aus = der alte 20 000-Tick-Hash der Standardwelt (Test `SchutzKonvoiTests.SchalterAus_Standardwelt20000_BitgleichMitMain`). Tests `BaustellenAndockTests`, Selbsttest Stufe 330. Fehlerrunde: die Stufe flackerte, weil `World/SiteTransfer.cs` die Ströme nach der Wanduhr (`Time.GetTicksMsec`) alterte — im festen 60-fps-Lauf ist die Wanduhr langsamer oder schneller als die Spielzeit. Jetzt zählt eine eigene Uhr aus den Frame-Deltas (`_clock += delta`), und die Stufe prüft, dass die vor ihrem Prüfpunkt gestarteten Ströme abgelaufen sind (`Stream.Serial`, `ActiveStartedBefore`) — neue Lieferungen derselben Zeit stören nicht mehr.
