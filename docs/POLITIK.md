# Politik: Kontrollpunkte, Sperren, Folgen (Planung)

**Status: Planung; seit Phase 9 umgesetzt ist Abschnitt 6 in Teilen** (Akteure und Fraktionen, `Ship.Owner`, Sammelgruppe „Freie“ mit trägem Aufstieg, Größenklassen, Zukauf als gewichtete Ziehung, Kassen aus Abgaben, sparsame Beziehungen, Persönlichkeit; siehe UMSETZUNGSPLAN.md Phase 9). **Seit Phase 10 umgesetzt:** Kontrollpunkte (Abschnitt 1, `IAccessCheck` Politik/Ware/Entdeckung am Gate; Station und Sprung-Ankunft noch nicht), Sperrstufen 0–5 je Sektor mit Richtung, Mindestdauer, Hysterese, Ablauf, Hauptroute und Durchsetzungskosten (Abschnitt 2), Beziehungsänderungen aus Handel, umkämpften Sektoren und Sperren (Abschnitt 3, ohne Krieg), Sektorkontrolle (Abschnitt 8) und die Regierungsstationen als Typen (Abschnitt 7, ohne Regierungskrise); siehe UMSETZUNGSPLAN.md Phase 10. Offen: Spielerfraktion (Abschnitt 4), Krieg, Polizei.

## 1. Kontrollpunkt

Ein Kontrollpunkt ist **jeder Ort, an dem das Spiel prüft, ob ein Schiff durchdarf**. Die Prüfung hat drei Teile:

1. **Politik:** Was erlaubt der Besitzer dieser Fraktion? (`Allow`, `Toll`, `Deny`)
2. **Ware:** Ist die Fracht erlaubt? (Embargo, Schmuggelware)
3. **Entdeckung:** Hat der Kontrollpunkt das Schiff bemerkt? (Sensorstärke gegen Tarnfeld)

| Kontrollpunkt | Wann geprüft | Was er kann |
|---|---|---|
| Gate | beim Durchflug | Sperren, Zoll, Scan |
| Station (Zoll) | beim Andocken | Andockverbot, Zoll, Beschlagnahme |
| Sprung-Ankunft | beim Auftauchen im Sektor | Sensor erkennt die Sprungspur, Sprungsperre verhindert die Ankunft |
| Patrouille (siehe FLOTTEN.md) | im Sektor | Abfangen, Scan, Kampf |

Jeder Kontrollpunkt hat **Sensorstärke** und **Durchsetzungsstärke**. Ein Kontrollpunkt ohne Durchsetzung ist nur ein Schild: Er verbietet, hält aber niemanden auf.

## 2. Sektor dicht: Stufen statt Schalter

Die Stufen gelten für alle Gates des Sektors; Einzelne Gates dürfen Ausnahmen haben.

| Stufe | Bedeutung | Wirkung |
|---|---|---|
| 0 Offen | frei | normal |
| 1 Kontrolle | Scan und Zoll | Schiffe zahlen, Schmuggelware wird gefunden |
| 2 Embargo | bestimmte Waren verboten | erlaubte Waren fließen, verbotene nicht |
| 3 Nur Verbündete | nur Freunde und Neutrale | Feinde bleiben draußen |
| 4 Gesperrt | niemand rein, wer drin ist, darf raus | Schiffe im Sektor verlassen ihn |
| 5 Abriegelung | niemand rein oder raus | Schiffe sitzen fest |

- **Richtung:** Einreise und Ausreise werden getrennt gesteuert (Stufe 4 sperrt nur die Einreise).
- **Zusammenhang mit den Gate-Zuständen:** Die Stufen hier sind Politik; die Zustände des Gates (offen, eingeschränkt, geschlossen, zerstört) stehen in [SCHIFFSSLOTS.md](SCHIFFSSLOTS.md), Abschnitt 5. Stufen 1–3 setzen `Restricted`, Stufen 4–5 setzen für alle `Deny`; physisch geschlossen wird ein Gate nur durch Wartung, Ereignis oder Zerstörung.
- **Physisch oder rechtlich:** *Physisch geschlossen* heißt, das Gate ist wirklich zu (Wartung, Zerstörung) und kann nur per Sprungantrieb umgangen werden. *Rechtlich eingeschränkt* heißt, das Gate funktioniert und Scanner kontrollieren es. Das ist undicht (Tarnfeld, Entdeckungswurf).
- **Kosten:** Durchsetzung hat laufende Kosten im `UpkeepSystem`. Wer nicht zahlt, hat nur eine Sperre auf dem Papier.
- **Dauer:** Jede Sperre hat Mindestdauer (Hysterese) und Ablauf. Keine dauerhafte Schließung durch Fraktionen (entschieden: mit Ablauf, damit die Welt nicht erstarrt).

## 3. Politische Folgen

Alle Folgen entstehen aus bestehenden Daten und Events, nicht aus Sonderregeln.

**Wirtschaftlich:**
- Handelsströme (`TradeCompleted`, `RouteRecorder`) durch den Sektor brechen ein; Händler zahlen Umwege oder verlieren den Markt.
- Liegt der Sektor im Zentrum des Graphen, ist er ein **Engpass**: Seine Schließung teilt die Karte. Das ist Hebel, aber auch Provokation.
- Die eigenen Stationen verlieren Importe, Exporte und Zolleinnahmen. Wer zu hart abriegelt, hungert sich selbst aus.

**Diplomatisch:**
- Jede Sperre gegen eine Fraktion senkt deren Meinung. Das Maß ist der Handelsverlust, den sie dadurch hat. Wer wenig handelt, ärgert sich kaum.
- Unbeteiligte Fraktionen reagieren auf Betroffenheit, nicht auf Absicht.
- Schwellen: Unter einem Grenzwert antwortet die Gegenseite mit Gegensperren, Embargo oder Krieg. Verbündete können vermitteln oder mitziehen.

**Sicherheit:**
- Im Sektor festsitzende Fremdschiffe können ausgewiesen, beschlagnahmt oder festgesetzt werden (Anlass für Streit).
- Wo hinter einer Sperre ein Preisunterschied wächst, lohnt sich Schmuggel mit Tarnfeld oder Sprungantrieb. Blockadebrecher werden zu einer echten Rolle.

**Dämpfer:**
- Mindestdauer und Hysterese, eine Hauptroute je Region bleibt offen, Sperren laufen aus.
- Das Balance-Tool meldet, wenn die Karte zerfällt oder Stationen ohne Nachschub pleitegehen.

## 4. Spielerfraktion

Der Spieler besitzt heute keinen Sektor und keine Fraktion. Für Sperren braucht er eine **Spielerfraktion**, die Sektoren oder Stationen besitzt (zum Beispiel über Bauschiffe oder Kauf).

- Der Spieler stellt die Politik von Hand, KI-Fraktionen tun es über das `FactionPolicySystem`. **Beide nutzen dieselben Regeln und Kosten.**
- Die Folgen treffen ihn genauso: Beziehungen sinken, Handel bricht ein, Durchsetzung kostet Geld.
- Der Spieler kann sich zum Engpassherrscher machen (Zoll kassieren) und riskiert Krieg. Das ist ein Spielstil, der aus den Regeln folgt.

## 5. Was dafür gebaut werden müsste

1. **Beziehungsmodell** zwischen Fraktionen (Wert, Verlauf, Auslöser). `Faction.Relations` existiert als Skelett.
2. **Gate-Zugangsmodell** (Stufen, Richtung, Politik je Fraktion) statt `Gate.Open`; Save-Migration (alle bisher offen).
3. **Prüfschnittstelle** `IAccessCheck` für Politik, Ware und Entdeckung.
4. **`FactionPolicySystem`**: entscheidet nach Beziehungen, Wirtschaft und Stärke, mit Hysterese.
5. **Mobilitätsprofil** in `FindRoute`, damit Schiffe um Sperren herum planen.
6. **Spielerfraktion** und Politikmaske in der Oberfläche.

Reihenfolge: Beziehungen, Zugangsmodell, Kontrollpunkte und Politik, zuletzt Spielerfraktion. Sprungantrieb und Tarnfeld hängen am Zugangsmodell.

## 6. Akteure und Größe

Statt harter Arten (Staat, Konzern, Einzelschiff) gibt es **einen Akteurtyp** (`Faction` / `Actor`) mit einer **Größenzahl**, aus Besitz berechnet:

`Größe = Schiffe × Gewicht + Stationen × Gewicht + Sektoreinfluss × Gewicht + Kasse / Skala`

Die Art (`Kind`: Staat, Gilde, Gesetzlose, Spieler) bleibt als Etikett. **Was ein Akteur darf, hängt von der Größe ab.** Richtwerte:

| Klasse | Richtwert | Typisch |
|---|---|---|
| Einzelakteur | 1 Schiff, keine Station | freier Händler, Spieler am Anfang |
| Kleinfirma | 2–5 Schiffe oder 1 Station | Werftbesitzer, kleiner Schürfbetrieb |
| Firma | mehrere Stationen, 6+ Schiffe | regionaler Händler |
| Konzern | Stationen in mehreren Sektoren | großer Wirtschaftsakteur |
| Staat | kontrolliert Sektoren | die heutigen Fraktionen |

**Warum:** Eine feste Trennung bricht beim ersten Aufsteiger. Eine Zahl erlaubt stufenloses Wachstum, und der Spieler wächst nach denselben Regeln wie jeder NPC.

### Akteur und Fraktion (entschieden)

**Akteur** ist ein Wirtschaftssubjekt: Besitz, Konto, Fahndung, Ruf. **Fraktion** ist eine politische Organisation: Sektoren, Politik, Beziehungen, Krieg. Eine Fraktion ist ein Akteur mit **Politik-Fähigkeit** (ab Firma); jeder andere Akteur hat sie nicht.

| | Akteur | Fraktion |
|---|---|---|
| Wesen | besitzt und handelt | herrscht und verhandelt |
| Besitz und Konto | ja | über die Kasse der Organisation |
| Fahndung und Ruf | persönlich | als Gruppe (Staatsruf) |
| Politik (Sperren, Zoll) | nein | ja |
| Krieg | Fehde möglich | Krieg, totaler Krieg |
| Beziehungen | Abweichungen | Hauptbeziehungen |
| HQ und Sektoren | Büro, Firmensitz | Hauptquartier, Sektorbehörde |

- **Mitgliedschaft:** Ein Akteur kann Mitglied einer Fraktion sein (Bürger, Gildenmitglied, Söldner) oder unabhängig. Er erbt Beziehungen, Schutz und Pflichten (Steuer), behält aber Besitz und Fahndung.
- **Spieler:** immer ein Akteur. Er startet unabhängig oder als Mitglied (Startpaket) und kann ab einer Größe eine eigene Fraktion gründen.
- **Migration:** `Ship.Faction` (heute Eigentümer) wird `Ship.Owner` (ein Akteur); `Actor.Faction` ist die Mitgliedschaft. Jede bestehende Fraktion wird ein Akteur der Art Staat, der zugleich Fraktion ist. Der Spieler wird ein Einzelakteur mit Mitgliedschaft in der bisherigen Fraktion, damit sich beim Laden nichts ändert.
- **Effektive Beziehung eines Schiffs:** persönliche Abweichung, sonst Beziehung seiner Fraktion, sonst Vorgabe der Art.

### Spielerkasse: das Geld hängt an der Person (entschieden)

Heute hängt das Geld des Spielers am Schiff (`Ship.Credits`). Das trägt nicht, sobald der Spieler ohne Schiff reist (**Taxi**, siehe [UI.md](UI.md)), mehrere Schiffe besitzt (**Hangar**, Spielerflotte) oder Schiffe verkauft.

- **Der Spieler ist von Anfang an ein ausdrücklicher Akteur (Person)** mit eigener Kasse `Actor.Credits`. Einnahmen und Ausgaben des Spielers (Verkauf, Kauf, Taxi, Reparatur, Zoll) laufen über diese Kasse, nicht über das Schiff.
- **Handelsaktionen** (`TradeActions.Buy/Sell/SellAll`) buchen auf die Kasse des **Besitzers** des handelnden Schiffs (`Universe.WalletOf(ship)`), nicht mehr auf `ship.Credits`. Für NPC-Einzelschiffe, die nur implizite Akteure sind, ist das Schiff die Kasse; das Verhalten bleibt gleich.
- **Schiffe sind Besitz, keine Geldbeutel.** Verkauft der Spieler ein Schiff, fließt der Erlös in seine Kasse. Verliert er ein Schiff, bleibt sein Geld.
- **Geld bei der Person, Fracht beim Schiff:** Fracht und Treibstoff bleiben im Schiff, beim Taxi bleiben sie also mit dem Schiff zurück.
- **Zwischenstufe (Plan Phase 5):** Die Spielerkasse kommt vor dem Akteurmodell (Phase 9). Bis dahin ist die Person ein kleines Objekt `PlayerWallet` an `Universe` (Kasse, Besitzer-Fraktion), `WalletOf(ship)` liefert sie für Spielerschiffe und `ship.Credits` für NPCs; Phase 9 macht daraus die Kasse des Spielerakteurs.
- **Migration:** Das heutige `Ship.Credits` des Spielerschiffs wird in die Kasse des Spielerakteurs übernommen; für NPC-Schiffe ändert sich nichts. Ein Save-Format erhöht die Version.
- **Warum:** Sonst gäbe es drei unlösbare Fälle: reisen ohne Schiff, Schiff verlieren und dabei das Geld verlieren, und Schiffe verkaufen oder tauschen, ohne dass das Geld mitwandert.
- **Prüfung:** `EconomyStats` und das Balance-Tool zählen die Geldmenge nach Akteuren; die Summe aus Spielerkasse und Schiffen darf sich durch Taxi und Schiffswechsel nicht ändern.

### Einzelschiffe träge anlegen

- Alle freien Schiffe teilen sich die Sammelgruppe **Freie**; ihre Beziehungen sind einmal gespeichert.
- Ein Einzelschiff wird erst zum eigenen Akteur, wenn es etwas Besonderes tut (Station bauen, weiteres Schiff kaufen, Verbrechen, vom Spieler geführt). Davor ist das Schiff der implizite Akteur und `Ship.Credits` seine Kasse (nur für NPC-Einzelschiffe, siehe „Spielerkasse“ unten).
- **Aufstieg** Einzelakteur → Kleinfirma → Firma → Konzern ergibt sich aus Besitz; **Abstieg** ohne Besitz und Geld entfernt den Akteur (wie eine bankrotte Station).
- **Warum:** Tausende Mini-Fraktionen würden die Beziehungen quadratisch aufblähen. Träges Anlegen und Sammelgruppe halten das klein.

### Beziehungen sparsam speichern

- Vorgabewerte nach Art und Gruppe (Staat–Staat, Staat–Freie, alle–Gesetzlose).
- Nur Abweichungen werden als Eintrag gespeichert; Änderungen entstehen aus Ereignissen (Handelsverlust durch Sperre, Überfall, Bündnis), nicht aus Neuberechnung aller Paare.
- Einzelne Schiffe haben keinen Ruf bei jedem, sondern ein **Fahndungsniveau** bei den Staaten, mit denen sie Ärger haben.
- **Warum:** Rechenzeit und Speicher bleiben linear.

### Zukauf durch kleinere Akteure

Heute baut bei Knappheit der **reichste** Teilnehmer eine Station oder kauft ein Schiff. Neu:

1. **Erstzugriff für Große:** Der Akteur, der den Bedarf strategisch decken will (Besitz im Sektor, passende Kette, Politik), entscheidet zuerst.
2. **Zweitzugriff für Kleine:** Winkt er ab (Budget, kein Interesse, Reserve zu niedrig), dürfen kleinere Akteure mit genug Geld einspringen. Die Wahl ist eine **gewichtete Ziehung** über `Universe.Rng`: Gewicht = Geld über der Schwelle × Appetit der Größenklasse. Kleine kaufen **seltener** (Appetit etwa 0,25 gegenüber 1,0 bei Großen).

**Warum:** So bleibt die Welt in Bewegung, wenn die Großen stocken, und es entstehen kleine Firmen, die aufsteigen. Der Vorrang der Großen verhindert Chaos, die Ziehung verhindert, dass ein Einzelner alles bekommt. Das Balance-Tool zeigt die Verteilung der Neubauten auf Größenklassen. Der Erstzugriff ist weich: Große haben nur höheres Gewicht, keine absolute Priorität.

### Krieg: jeder darf, es kostet

| Stufe | Wer | Wirkung |
|---|---|---|
| Fehde | auch Kleinakteure | betrifft nur Schiffe und Stationen der Beteiligten |
| Krieg | Firmen aufwärts | Gebiete werden angegriffen, Gates gesperrt, Embargo |
| Totaler Krieg | Konzerne und Staaten | Ziel ist das HQ, Tribut oder Sektorverlust (Eroberung ist zunächst abgeschaltet, siehe FLOTTEN.md) |

- Erklären verlangt einen **Kriegsgrund** (Beziehung unter Schwelle, Vorfall, Gebietsverletzung) und eine **Kriegskasse**; die KI wertet das Stärkeverhältnis aus und erklärt selten, wenn sie klar unterlegen wäre.
- Kriege enden durch **Kriegsmüdigkeit** (Dauer, Verluste, leere Kasse), Waffenstillstand oder Tribut; Dritte können vermitteln oder beitreten.
- **Warum:** Wer Krieg nur großen Staaten erlaubt, nimmt Spielern und kleinen Gruppen Spielraum. Kosten und Grund verhindern ständige Kriege. Die Stufen halten kleine Konflikte klein. Kriegsmüdigkeit stoppt ewige Kriege, die die Wirtschaft aushungern.

### Fraktionskasse (entschieden)

Akteure mit Besitz haben eine **Kasse** (`Treasury`), gespeist aus Zöllen, Steuern und Strafen, belastet durch Polizei, Unterhalt und Kopfgeld. Bei träge angelegten NPC-Einzelschiffen ist `Ship.Credits` die Kasse des impliziten Akteurs, beim Spieler und bei jedem ausdrücklich angelegten Akteur gehört sie dem **Akteur** (siehe „Spielerkasse“). Alle Übertragungen laufen über Ereignisse, damit das Balance-Tool die Geldmenge prüfen kann.

### Persönlichkeitswerte (entschieden, nach dem Vorbild der Referenz)

Die Referenz (`~/ip2-decomp/docs/08-fraktionen-krieg-intel.md`) gibt jeder Fraktion Werte wie `Aggression`, `Virtue`, `Greed`, `Cooperation` und `TradeEfficiency`. Wir übernehmen vier, jeweils zwischen 0 und 1:

| Wert | Wirkung | Beispiel |
|---|---|---|
| **Aggression** | senkt die Schwelle für Kriegserklärung, Fehde und Angriff auf Sicht | aggressive Akteure erklären früher Krieg |
| **Gier** | erhöht den Appetit beim Zukauf und den Zoll; senkt die Bereitschaft zu Frieden mit Tribut | gierige Akteure kaufen häufiger zu |
| **Kooperation** | Bündnisse, Waffenstillstand, Schutzverträge | kooperative Akteure schließen leichter Bündnisse |
| **Gesetzestreue** (Referenz: `Virtue`) | Strenge der Polizei und Neigung zu Schmuggel | gesetzestreue Akteure verbieten mehr, handeln nie mit verbotener Ware |

- **Herkunft:** Benannte Fraktionen bekommen Werte aus der JSON, erzeugte Akteure würfeln sie bei der Anlage über `Universe.Rng` (Mittelwert nach Art, etwa höhere Aggression bei Gesetzlosen).
- **Veränderung:** langsam durch Ereignisse (verlorener Krieg senkt Aggression, Verrat senkt Kooperation), mit Grenzen, damit Akteure erkennbar bleiben.
- **Speichern:** Werte gehören in den Akteur, in `SaveGame`, `UniverseSerializer` und `UniverseHash`.
- **Warum:** Ohne sie handeln alle Akteure identisch, wenn die Zahlen gleich sind. Mit ihnen unterscheidet sich eine zurückhaltende Handelsfirma von einem kriegerischen Staat bei gleicher Größe.

## 7. Hauptquartier, Firmensitz, Sektor-HQ

Die Formen stehen mit Größe, Diensten und Anzahl in [STATIONEN.md](STATIONEN.md), Abschnitt 5. Hier die politische Bedeutung:

| Größe des Akteurs | Was möglich ist |
|---|---|
| Einzelakteur | kein HQ; Eigentum an Station und Schiff |
| Kleinfirma | **Büro** an einer eigenen Station: Konto, Zoll auf der eigenen Station, ein Verband |
| Firma | **Firmensitz** (Medium): Verträge, bis zu 3 Verbände, Fehde, kleine Wachstation |
| Konzern | Firmensitz plus **Sektor-HQs** in bis zu N Sektoren, Sektorpolitik bis Stufe 2 |
| Staat | **Hauptquartier** (Hub, genau eines) plus **Sektor-HQ** in jedem kontrollierten Sektor |

- **Hauptquartier (Hub):** Krieg und Frieden, Diplomatie, Steuerrahmen, Forschung, Gesamtbudget. Liegt in der Hauptstadt.
- **Sektor-HQ (Sektorbehörde, Medium):** Durchsetzung vor Ort: Gate-Einstellungen, Zoll, Polizeibasis, Baugenehmigung, Sektorsperre. Es ist **keine Hub-Station**, damit jeder kontrollierte Sektor eine haben kann.
- **Verlust:** Fällt das Hauptquartier aus, folgt eine **Regierungskrise** mit Frist: Kasse eingefroren, keine Kriegserklärung, Diplomatie ausgesetzt, Neuaufbau kostet Geld. Fällt ein Sektor-HQ aus, sinkt die Kontrolle im Sektor.
- **Umzug** des Hauptquartiers ist teuer und mit Ruhezeit möglich.
- **Warum:** Das HQ legt die Richtung fest, die Behörde setzt sie am Ort um. Die Rechenlast bleibt lokal, und ein verlorener Sektor schwächt nicht gleich das ganze Reich. Es spiegelt auch, dass Zentralmacht und Durchsetzung vor Ort verschiedene Dinge sind.

| | **Hauptquartier** (global, eines) | **Sektor-HQ** (lokal, mehrere) |
|---|---|---|
| Krieg und Frieden | ja | nein |
| Diplomatie, Verträge | ja | nein |
| Steuersätze, Haushalt | Rahmen | innerhalb des Rahmens |
| Forschung | Budget und Richtung (Durchführung in der Forschungsstation, siehe FORSCHUNG.md) | nein |
| Sperren, Zoll, Embargo | Richtlinie | Durchsetzung im Sektor |
| Polizeibasis, Patrouillen | Gesamtbudget | Einsatz im Sektor |
| Baugenehmigung | Grundsatz | Einzelentscheidung |
| Bei Verlust | Regierungskrise | Sektor sinkt auf Präsenz oder Einfluss |

## 8. Sektorkontrolle

**Kontrolle** entsteht aus dem **Einfluss** jedes Akteurs: Stationen (nach Typ gewichtet), Sektor-HQ oder Wache, Gate-Kontrolle, Patrouillenpräsenz. `Sector.Owner` existiert schon und wird dann **abgeleitet**, nicht von Hand gesetzt. Änderungen haben Hysterese, damit der Besitzer nicht flackert.

| Stufe | Bedingung | Rechte |
|---|---|---|
| **Präsenz** | mindestens eine eigene Station | Steuern auf die eigene Station |
| **Einfluss** | größter Anteil, aber unter 50 % | Zoll an eigenen Gates der Station, Hausrecht in den eigenen Anlagen |
| **Dominanz** | über 50 % und Wache oder Sektor-HQ | Sektorzoll, Sperrstufe 1–2, Polizeibefugnis, Baugenehmigung für Fremde |
| **Kontrolle** | Dominanz, Sektor-HQ und Patrouillenabdeckung | Sperrstufe 3–5, Sprungsperre, Embargo, Tribut, Kriegsgrund bei Gebietsverletzung |
| **Umkämpft** | zwei Akteure über 30 % | niemand höher als Stufe 1; Konflikte entstehen |

**Warum:** Einfluss beruht auf tatsächlicher Präsenz, nicht auf einer Behauptung. Sektoren werden erobert und verloren: Wer Stationen baut, wächst, wer sie verliert, verliert Rechte. Die Stufen verbinden Sperren (Abschnitt 2) mit echtem Aufwand: Ein Sektor ist erst dicht, wenn jemand ihn durchsetzen kann. „Umkämpft“ ist der natürliche Auslöser von Konflikten, und niemand soll einen Sektor schließen, den er nicht durchsetzen kann.

## 9. Weitere Annahmen und ihr Grund

- **Kriegsmüdigkeit statt Frieden per Zufall:** Sonst enden Kriege nie oder zufällig.
- **Hysterese bei Kontrolle, Sperren und Krieg:** Ohne sie flackert der Zustand bei kleinen Ausschlägen, und die Wirtschaft schwankt.
- **Gewichtete Ziehung statt „der Reichste“:** Reiche sollen bevorzugt werden, aber nicht immer gewinnen; sonst entstehen Monopole.
- **Zölle und Strafen fließen in die Kasse, nicht ins Nichts:** Sonst gäbe es eine Geldquelle ohne Senke, und das Balance-Tool fände die Geldmenge nicht stimmig.
- **Gründung von Akteuren nur mit Besitz, Gebühr und Frist:** Sonst umgehen Spieler Fahndung und Ruf mit Schalenfirmen.
- **Politik nur für Akteure mit Besitz:** Das `FactionPolicySystem` läuft nur für Akteure über einer Besitzschwelle. Das hält die Rechenzeit klein und verhindert, dass ein Einzelschiff einen Krieg erklärt. Einzelakteure entscheiden nur über ihr Schiff.
- **Spieler und NPC nutzen dieselben Regeln:** Einziger Unterschied ist die Entscheidungsquelle (Oberfläche statt KI). Das macht das Spiel erklärbar und testbar.

## 10. Reihenfolge der Fraktionsarbeit

1. Größenzahl und Größenklassen, Zukauf mit Erst- und Zweitzugriff (nur Investitionswahl in der Wirtschaft).
2. Fraktionskasse und Beziehungsmodell.
3. Einflussberechnung, abgeleiteter `Sector.Owner`, Sektorstufen.
4. Dienst `headquarters`, Büro, Firmensitz, Sektor-HQ (siehe STATIONEN.md, Abschnitt 5).
5. Polizeistufen und Zuständigkeit (FLOTTEN.md), Schutzverträge.
6. Krieg mit Stufen, Kriegsgrund, Müdigkeit.
7. Spielerfraktion nutzt dieselben Regeln.

## 11. Offene Entscheidungen

- ~~Gilt eine Sperre für Sektoren oder für einzelne Gates?~~ Entschieden (Phase 10): Sektor-Stufen, Gate-Ausnahme über die Hauptroute.
- Soll die Spielerfraktion früh (direkt nach dem Bauschiff) oder erst am Ende kommen?
- Wie hart soll der Erstzugriff der Großen sein? Vorschlag: weich (nur höheres Gewicht).
- Darf ein Kleinakteur Sektoren erobern oder nur Stationen halten? Eroberung von Stationen ist zunächst abgeschaltet; Sektoren wechseln über Einfluss (Abschnitt 8).
- Soll der Spieler Polizeigewalt bekommen, sobald er Dominanz erreicht, oder bleibt Polizei immer KI?
- Soll ein freies Schiff sofort ein eigener Akteur sein (einfacher, teurer) oder träge zum Akteur werden (Vorschlag)?
- Darf der Spieler einer Fraktion beitreten und aufsteigen, oder bleibt er unabhängig?

## Runde 45: Tribut, Bündnisse, eigene Sperren

Die Entscheidungen dieser Runde traf der Bearbeiter selbstständig (Auftrag „offene Liste abarbeiten“). Bindend blieben: Handel bleibt wie er ist, der Spieler ist eine eigene Fraktion, Krieg ohne Kriegsgrund, Sperren gegen den Spieler ärgern Dritte nicht (38b), Speicherstand bleibt v17 (nur additiv), NPC-Wirtschaft unverändert, solange niemand die neuen Wege benutzt.

**Befund vorab.** `aiWarOnPlayer` steht in der Standardwelt **schon seit Runde 40 auf an** (`default-world.json`, `Runde40Tests.AiWarOnPlayer_StandardweltAn_…`); der Ausweg des Spielers (Waffenstillstand, Frieden, Tribut zahlen per Comms) existiert und ist getestet. Diese Runde ergänzt ihn um „Tribut fordern“ und um Verbündete, die einen angegriffenen Spieler verteidigen. Die Comms-Diplomatie von Runde 40 hatte keinen eigenen Abschnitt in CLAUDE.md; der Entwurf `plan-1.0/hermes-diplomatie.md` beschrieb den Code im Wesentlichen richtig.

### Tribut

| Regel | Wert | Bedeutung |
|---|---|---|
| `aiTributePeace` | Code aus, Standardwelt an | KI-gegen-KI-Kriege können durch Tribut enden |
| `TributePeaceWeariness` | 0,15 | entspricht der Mindestdauer (6000 von 40 000 Ticks); vorher kein Tributfrieden |
| `TributeStrengthRatio` | 1,2 | Sieger ist, wer mindestens 1,2-mal so stark ist (`Wars.Strength`) |
| `TributeAcceptShare` | 0,8 | angenommen, wenn der Verlierer mindestens 80 % der Forderung zahlen kann |
| `TributeMaxSpendableShare` | 0,5 | ein KI-Zahler gibt höchstens die Hälfte seines verfügbaren Geldes — **nie** die Rücklage |
| `PlayerDemandRelationLoss` | 0,03 | fordert der Spieler, sinkt die Achtung aller anderen KI-Fraktionen (wie beim Krieg) |

- **KI gegen KI** (`WarSystem`, alle 100 Ticks): nach der Mindestdauer, ohne laufende Angebots-Abkühlzeit und mit einem klaren Sieger fordert der Sieger `TributeFor` (Grundbetrag × (1 − Müdigkeit) + halbe eigene Verluste, abzüglich schon gezahlten Tributs). Kann der Verlierer genug aus seinem Budget zahlen, zahlt er und es ist Frieden (Grund „tribute“), sonst gilt das als Angebot (`LastOfferTick`) und der nächste Versuch kommt erst nach `OfferCooldownTicks` — kein Flackern. Die Pflicht-Friedensschlüsse („broke“, „weary“) bleiben vorrangig.
- **Spieler fordert** (`demand:<F>`, Comms → Diplomatie, zwei Tipps): **dieselbe Regel** — Mindestdauer, Müdigkeit, klare Überlegenheit, Zahlungsfähigkeit. Geld geht von der KI-Kasse in die Spielerkasse, Frieden, alle anderen KI-Fraktionen −0,03.
- **Spieler zahlt**: unverändert aus Runde 40 (Waffenstillstand/Frieden gegen Tribut, „Tribut zahlen“).
- **Buchung**: jede Zahlung als Paar `TreasuryUpkeep`/`TreasuryIncome` „tribute“ plus `TributePaid` und `TributePeace` — die Kassen bleiben aus Ereignissen exakt erklärbar.
- **Missbrauch**: kein Geldkreislauf. Nach einem Frieden sperrt die Friedens-Abkühlzeit (30 000 Ticks) den nächsten Krieg mit derselben Fraktion; vorab gezahlter Tribut mindert die Forderung (Test: wer erst zahlt und dann fordert, steht um mindestens das Doppelte der Zahlung schlechter); jede Forderung kostet Achtung bei allen Dritten, die nie zurückdriftet (Runde 38). **Bewusst offen:** die Kriegsstärke zählt das Geld mit (wie seit Phase 28), ein sehr reicher Spieler ist darum „überlegen“, auch mit wenigen Schiffen; die KI-Polizei greift ihn im Krieg trotzdem an, und die Forderung ist auf das halbe verfügbare Geld der KI gedeckelt.

### Bündnisse

| Regel | Wert | Bedeutung |
|---|---|---|
| `alliancesActive` | Code aus, Standardwelt an | Hauptschalter |
| `AllianceMinRelation` | 0,6 | Gründung/Annahme ab dieser Beziehung, beide Richtungen |
| `AllianceBreakRelation` | 0,4 | darunter zerbricht das Bündnis (Hysterese) |
| `AllianceMinCooperation` | 0,55 | KI-Fraktionen nur mit genug Kooperation |
| `MaxAlliancesPerFaction` | 2 | kein Netz aus Schutzbündnissen |
| `AllianceCooldownTicks` | 20 000 | nach dem Ende kein neues Bündnis mit demselben Partner |
| `AllianceRestBonus` | 0,4 | Bündnistreue: der Ruhewert der Beziehungsdrift steigt um 0,4 (mit 0,25 zog die Drift ein erzwungenes Bündnis in 4900 Ticks unter 0,4 — gemessen) |
| `AllianceCallTicks` | 2400 | Frist des Beistandsrufs an den Spieler |
| `AllianceBetrayalLoss` / `AllianceDeclineLoss` / `AllianceLeaveLoss` | 0,3 / 0,1 / 0,05 | Achtungsverlust bei Verrat / ausbleibendem Beistand / Austritt |

- **Gespeichert** als `Universe.Alliances` (A, B, seit) und `AllianceEnded` (Paar → Tick); gehasht nur, wenn vorhanden — der Hash ohne Spielerpolitik lässt Paare mit der Spielerfraktion aus. Beitrittskriege tragen `War.Join` (gespeichert, gehasht nur wenn gesetzt).
- **Gründung (KI)**: `AllianceSystem` (Politik, nach dem Krieg, Intervall 100) prüft KI-Paare in Id-Reihenfolge, höchstens eine Gründung je Takt; nicht während eines Kriegs einer der beiden (kein Bündnis, um jemanden in einen laufenden Krieg zu ziehen), keine Gesetzlosen. In der Standardwelt liegen die KI-Beziehungen bei 0,1–0,3: es entsteht kein Bündnis (gemessen, Hash unverändert).
- **Spieler**: schlägt per Comms vor (`alliance:propose:<F>`), die KI entscheidet sofort nach derselben Prüfung; der Posteingang meldet, wann eine Fraktion annehmen würde („Bündnis möglich“). KI-Fraktionen schlagen dem Spieler selbst nichts vor. Austritt jederzeit (`alliance:leave:<F>`). Der Weg dorthin ist die Beziehung: Aufträge heben sie (Runde 41), Krieg, Forderungen und Sperren senken sie.
- **Wirkung 1 — Beistandspakt (defensiv, Tiefe 1)**: erklärt jemand einem Mitglied den Krieg, erklären die **KI-Verbündeten** des Opfers dem Angreifer sofort den Krieg (ohne Kriegskasse und Kriegsgrund, aber nicht in der Friedens-Abkühlzeit mit dem Angreifer). Beitrittskriege rufen niemanden weiter — keine Weltkriegskaskade. Kriegsschiffe kaufen die Beigetretenen nach den normalen Kriegsregeln. Der **Spieler** als Verbündeter wird nicht gezwungen: er bekommt einen Beistandsruf (Posteingang „Beistandsruf“, Taste „Beistand: Krieg gegen …“, ohne Kriegskasse); tritt er binnen 2400 Ticks nicht bei, endet das Bündnis (−0,1). Wird der **Spieler** angegriffen (KI-Krieg auf den Spieler), verteidigen ihn seine KI-Verbündeten. Greift der Spieler eine Fraktion mit KI-Verbündeten an, treten diese gegen ihn bei — Folge seiner eigenen Handlung, nicht KI-Initiative (deshalb nicht hinter `aiWarOnPlayer`).
- **Wirkung 2 — Verbündete an Kontrollpunkten, bei der Zuständigkeit der Polizei und beim Sperrgroll**: `PolicyCheck`, `CargoCheck`, `Jurisdiction.Covers` und `LocksAgainst` behandeln Bündnispartner wie Verbündete. Die alte Beziehungsschwelle `AllyRelation` (0,5) gilt **zusätzlich** weiter — ohne Bündnis ist das Verhalten also genau wie bisher.
- **Auflösung**: Beziehung einer Richtung unter 0,4 („relation“); Angriff auf den Partner („betrayal“); Angriff auf einen Verbündeten des Partners („betrayal_ally“, der Verratene verliert 0,3 und steht dem Opfer bei); fehlender Beistand („no_aid“); Austritt („left“). Danach 20 000 Ticks Abkühlzeit. Zusammen mit der Hysterese 0,6/0,4 verhindert das ein Hin und Her (Test: Beziehung pendelt 40 Mal, höchstens eine Gründung je Abkühlzeit).
- **Nicht gebaut**: Vermittlung durch Dritte, gemeinsamer Kriegsplan, Angriffsbündnisse, Bündnisse von Kleinakteuren.

### Eigene Sperren der Spielerfraktion

**Befund**: Die Sperrlogik (`FactionPolicySystem.SetLevel`) war bereit; es fehlte der Besitz. Die Spielerfraktion besaß keinen Sektor und hatte keinen Weg dorthin.

**Entscheidung (kleinster ehrlicher Weg, keine zweite Regelwelt):**
- **Sektorbehörde gründen** (`seat:found:<Sektor>`, „Meine Fraktion“ → Karte „Sektorpolitik“, zwei Tipps): ein **Sektor-HQ** (`playerSeatType`), fertig gekauft wie eine Kleinstation, Kosten = Baukosten × `StationBuildCostFactor` (Standardwelt 22 000 Cr, Senke), Unterhalt 3,3 Cr/Tick (≈ 790 Cr/min) aus der Spielerkasse über den normalen Regierungsunterhalt, dazu die normale Instandhaltung. Nur in einem **herrenlosen** Sektor **ohne Piratenversteck**, in dem das aktive Schiff steht, ab Größenklasse **Firma** (§7: Sektorpolitik für größere Akteure). In der Standardwelt ist das Nebelmark; Abgrund ist wegen des Verstecks ausgeschlossen (sonst sperrte ein Spieler die Piraten aus ihrer Heimat und schaltete sie billig ab). KI-Sektoren können nicht übernommen werden — dort ist der Einfluss der Altsassen ohnehin uneinholbar, und ein Teilanteil würde Sektoren „umkämpft“ machen und KI-Sperren deckeln.
- **Einfluss nach den bestehenden Regeln** (`SectorControl`): Anteil 100 % + Behörde → **Dominanz** → Sperrstufe höchstens 2 (`StageMaxLevel`). Stufe 3–5 verlangen Kontrolle = Behörde **und** Patrouillenabdeckung; der Spieler hat keine Polizei, darum bleiben sie gesperrt — die Oberfläche nennt den Grund.
- **Sperre setzen** (`lock:<Sektor>:<Stufe>`): über `FactionPolicySystem.SetLevel` mit denselben Regeln wie die KI — Deckel nach Kontrollstufe, Mindestdauer zwischen Änderungen (`LockMinTicks`), Ablauf (`LockMaxTicks`), danach Abkühlzeit. Aufheben auf 0 startet die Abkühlzeit ebenfalls (sonst ließe sich der Ablauf durch Aus/An umgehen). Die KI-Politik entscheidet in Spielersektoren nichts (nur Ablauf und Deckel) — sonst hätte `Desired` die Stufe des Spielers nach 2000 Ticks aus seinen Beziehungen überschrieben.
- **Kosten und Wirkung**: Durchsetzung 0,5 Cr je Stufe und Tick aus der Spielerkasse (leer → Sperre nur auf dem Papier), Zoll an der Einreise in die Spielerkasse, **Groll der KI-Fraktionen nach derselben Formel wie KI-Sperren** (`LockOpinionLoss` × Stufen × 0,5; Verbündete ausgenommen). Weil Spielerbeziehungen nie zurückdriften (Runde 38), summiert sich der Groll — eine Sperre ist ein teures politisches Werkzeug, keine Einnahmequelle.
- **Schließen** (`seat:close:<Station>`): ohne Erlös; die Stufe fällt mit der Kontrollstufe.
- **Nebenwirkung, bewusst gelassen**: Die Kasse der Spielerbehörde über ihrem Betriebskapital wird wie jede Stationskasse besteuert — die Abgabe geht an den Besitzer, also in die Spielerkasse (klein: die Behörde verdient nur an Reparaturen von NPC-Schiffen).

### Messung

- Standardwelt 20 000 Ticks: Hash 1364698EE92E10DC (unverändert), ohne Spielerpolitik 96750C8EBDA8B9EE; 60 000 Ticks DE796E82E883BA84 (unverändert). Kein Bündnis entsteht, kein Tributfrieden — die neuen Wege ändern die NPC-Wirtschaft nur, wenn jemand sie benutzt.
- Vorführung mit Testtreibern des Balance-Tools (`--alliance A:B@tick`, `--aiwar A:B@tick`, `--treasury F:Betrag@tick`): Zahlen in CLAUDE.md „Round 45“, Ausgaben in `/home/gerd/space-adventure-scratch-archiv/runde45/`.

## Spielersperre: Verbrechen senken das Ansehen

Wunsch „Spieler sperren wenn Beziehung schlecht“. Die Sperrregel gab es schon (Runde 38: `FactionPolicySystem.WorstRelation` sieht die Spielerfraktion), aber nichts, was der Spieler verbrach, senkte seine Beziehung — Verbrechen hoben nur die Fahndung. Jetzt senkt jedes gemeldete Verbrechen des Spielers (`Wanted.Report`, nur Spielerakteur, nur KI-Fraktionen) auch sein Ansehen bei der verfolgenden Fraktion (`Simulation/CrimeStanding.cs`, über `PlayerStanding.Change`, Grund „crime:<Schlüssel>“).

- **Werte** (`rules.crimeStandingLoss`, Code-Vorgabe leer = aus, Standardwelt an): Schmuggel −0,04, Zollflucht −0,02, Piraterie −0,10, Angriff −0,10, Angriff im Stationsschutz −0,15, Angriff auf ein Tor −0,15, Abschuss zusätzlich −0,05 (`Wanted.ReportAssault(…, kill: true)` an allen Abschussstellen von `CombatSystem.Finish`).
- **Deckel:** höchstens −0,30 je Fraktion und Tag (`crimeStandingCapPerDay`, festes Fenster von 2400 Ticks ab dem ersten Verlust). Entscheidung: ein Gefecht allein bringt den Spieler von +0,2 auf −0,1 (noch keine Sperre), ein zweiter Tag auf −0,4 (Stufe 2), ein dritter auf −0,7 (Stufe 4 und, mit `aiWarOnPlayer`, Kriegserklärung). So bleibt Zeit zu reagieren (Strafe zahlen).
- **Erholung:** nur solange die Fahndungsstufe bei der Fraktion 0 ist und kein Krieg herrscht, +0,02 je Tag (`crimeStandingRecoveryPerDay`; −0,5 sind nach 25 Tagen ≈ 4 h Spielzeit zurück), höchstens bis zur Beziehung vor dem ersten Verbrechen (`CrimeStandingRecord.Base`; was Frieden, Aufträge oder Bündnis schon gehoben haben, zählt mit). Bezahlte Strafe (Gericht oder Comms) gibt sofort +0,05 (`crimeStandingFineBonus`).
- **Keine eigene Fahndungssperre:** eine hohe Fahndungsstufe allein zählt nicht als feindlich — eine Regel (die Beziehung) erklärt alle Sperren; Fahndung bleibt der Weg zu Festnahme und Handelsverweigerung.
- **Dritte:** Sperren gegen den Spieler gelten für alle (Runde 38) und ärgern Dritte nicht (Runde 38b) — unverändert.
- **Anzeige:** Hinweis „Fahndung bei X: … (Angriff) · Beziehung −0,10“; Fraktionen-Detail neben der Bündniszeile „Ansehen −0,30 durch Angriff (vor 3 min)“ (offen = Abstand zum Ausgangswert).
- **Speicherstand:** additiv `ActorSave.CrimeStanding`, gehasht nur mit Spielerpolitik.
- **Messung** (Balance-Tool `--playercrime F:art[*n]@tick,…`, Ausgaben `/home/gerd/space-adventure-scratch-archiv/spielersperre/`): Standardwelt ohne Verbrechen unverändert (20 000 Ticks F5F1965838C14B59, ohne Spielerpolitik 4A53E782E7FA5B2D). Union: 3 Angriffe bei Tick 2000 → −0,10 (keine Sperre), 3 bei 4500 → −0,40, Alpha/Beta/Borealis/Vesta Stufe 2 gegen dich; 2 Abschüsse bei 7000 → −0,70, Stufe 4; Tick 9000 Kriegserklärung, Frieden (pleite) bei 10 620, Sektoren wieder offen; Zoll der übrigen Welt 41 472 Cr in 40 000 Ticks (1,3 % der Abgaben), 5 Reisen umgeplant, 7 angehalten, 0 Pleiten, Preise im Zielbereich. Gilde mit Schmuggel/Zollflucht über vier Tage: Stufen 1 → 2 → 3 → 4, dann Krieg (Kriegssperren bis Tick 47 000), Zoll 133 868 Cr in 60 000 Ticks, 40 umgeplant, 23 angehalten, 0 Pleiten, Preise im Zielbereich.

## Eigenes Hauptquartier

**Entscheidung des Nutzers:** Der Spieler darf genau ein eigenes Hauptquartier bauen (Stationstyp `headquarters`: Größe XL, Einfluss 6, Sicherheit 1,5, die vorhandene Verteidigung mit sechs Geschützen, Dienste Gericht, Kopfgeld, Reparatur, Hangar, Taxi). Bisher konnte er nur Sektorbehörden gründen (Runde 45).

**Regeln (Schalter `playerHq`, Code aus, Standardwelt an):**
- **Gründen** (`hq:found:<Sektor>`, „Meine Fraktion“ → Karte „Sektorpolitik“, Block „Hauptquartier“, zwei Tipps): nur in einem Sektor, der **der Spielerfraktion schon gehört** (in der Standardwelt also erst über eine Sektorbehörde in Nebelmark), wo das aktive Schiff steht, ab Größenklasse **Konzern** (`playerHqMinClass` 3; §7: das Hauptquartier ist die Form der Großen). Mit Sektorbehörde (Sektor 10 + Station 3 + Schiff) reicht dafür schon etwa 50 000 Cr Kasse. Kosten = Baukosten × `StationBuildCostFactor` = 40 000 × Größenfaktor XL 1,2 = **48 000 Cr** aus der Spielerkasse (Senke, kein Erlös). Platz über dieselbe Freiplatzregel wie die Behörde (Radius des XL-Typs, 48–150 Einheiten vom Schiff).
- **Höchstens eines:** Ein durch Kapitulation übernommenes KI-Hauptquartier zählt als sein Hauptquartier. Solange er eines besitzt (gegründet oder übernommen), ist die Gründung gesperrt („Du hast schon ein Hauptquartier (…)“); er kann das übernommene aufgeben und danach ein eigenes gründen. Zwei übernommene (zwei Kapitulationen) bleiben ihm beide — Kapitulation ist eine Kriegsfolge, keine Gründung; die Aufgabe geht für jedes.
- **Wirkung über die bestehenden Regeln:** Einfluss über `SectorControl`; die Sicherheit 1,5 ist Abdeckung (`CoverageSecurity` 1), damit erreicht der Sektor **Kontrolle** und die Sperrstufe bis 5 (vorher höchstens 2: „Stufe 3–5 brauchen Patrouillenabdeckung, z. B. ein eigenes Hauptquartier“). Die Stufenknöpfe der Karte reichen bis zum Deckel. Eigene bewaffnete Schiffe ohne eigene Heimatbasis bekommen das Hauptquartier als Heimat (Heimbefehl, Notfall-Reparatur dort); beim Abriss löscht `Universe.RemoveStation` die Heimat wie bei jeder Station.
- **Gericht und Kopfgeld am eigenen Hauptquartier:** ohne Sonderregel. Das Gericht nimmt Strafen nach der Rechtshilferegel an (Beziehung der fordernden Fraktion zur Spielerfraktion ≥ `ExtraditionRelation` 0); das Geld geht wie überall an die fordernde Fraktion. Nach Verbrechen sinkt diese Beziehung (Spielersperre), dann lehnt das eigene Gericht ab — ein Krimineller kauft sich nicht am eigenen Schalter frei, wenn ihm die Fraktion zürnt. Kopfgeld gegen die eigene Fraktion gibt es nie (Fahndungen werden der Spielerfraktion nie gemeldet, `BountyOn` ist 0) — das Büro zeigt nichts und zahlt nichts aus.
- **Unterhalt** = Regierungsunterhalt des Typs, 6 × 1,2 = 7,2 Cr/Tick ≈ **1 728 Cr/min** aus der Spielerkasse (Sektorbehörde ≈ 792 Cr/min). Zum Vergleich: ein automatischer Händler der Spielerflotte verdient im Flottentest 1,4–1,7 Cr/Tick (≈ 340–410 Cr/min), das Hauptquartier kostet also etwa vier bis fünf Handelsschiffe. Bewusst gleich wie für die KI — kein Rabatt, kein Sonderrecht.
- **Schulden statt Gratis-Behörde** (Schalter `playerGovernmentDebt`, Code aus, Standardwelt an): Bis Runde 45 galt für jede Regierungsstation „reicht die Kasse für einen Schritt nicht, bleibt er unbezahlt (keine Schulden)“. Für den Spieler hieß das: eine leere Kasse hielt Behörde und Hauptquartier mit Geschützen, Gericht und Einfluss umsonst. Jetzt buchen Regierungsstationen des Spielers (auch übernommene) immer aus der Spielerkasse, notfalls ins Minus — wie Liegegebühr und Leihmiete (Runde 26). Schulden sperren Käufe; der Ausweg ist Aufgeben. KI-Fraktionen unverändert.
- **Aufgeben** (`hq:close:<Station>`): ohne Erlös, Abgang „geschlossen“; Einfluss und Kontrolle fallen sofort, eine zu hohe Sperrstufe sinkt auf den neuen Deckel. Die Sektorbehörde hält den Sektor weiter.
- **Anzeige:** „Meine Fraktion“ zeigt Bedingungen, Kosten und den Grund, wenn es nicht geht, oder Name, Sektor und Unterhalt mit „Hauptquartier aufgeben“; die Fähigkeit „Zoll und Sperren“ nennt „Stufe 1–5“; das Fraktionen-Detail der eigenen Fraktion nennt das Hauptquartier.
- **Speicherstand:** nichts Neues (die Station ist eine gewöhnliche Station, die Regeln stehen in den gespeicherten Regeln); Version bleibt 17.

**Messung:** Standardwelt 20 000 Ticks (Release) Hash 8EEEBEA81B038A74 unverändert — ohne Gründung liest keine Station die neuen Regeln. Test `SchalterAus_OhneGruendung_NpcWeltGleich`: 6 000 Ticks mit beiden Schaltern an und aus bitgleich.

## Ausgleich nach dem Bot-Test

Ein skeptischer Spielerbot (tools/SpaceSim.PlayerBot, Lauf `spielerbot2/lauf4`) und der Vergleich mit Interstellar Pilot 2 / OpenFrontier fanden Schwächen der Spielerpolitik. Jede Änderung hat einen eigenen Schalter (Code-Vorgabe = alte Regel, Standardwelt an; `BalanceFixTests.RevertBalanceFix` nimmt alles zurück).

- **Regierungsunterhalt** (`playerGovernmentUpkeepShare` 0,15; `playerUpkeepFloorActive`, `playerUpkeepFloor` 0, `playerUpkeepResumeBuffer` 2 000): Im Botlauf kosteten sechs Behörden, das Hauptquartier und eroberte Behörden 672 000 Cr/h, die Kasse stand nach 51 h im Minus. IP2 kennt gar keinen Unterhalt. Jetzt zahlt der Spieler 15 % des Typ-Unterhalts: Hauptquartier 7,2 → 1,08 Cr/Tick (≈ 15 600 Cr/h), Behörde 3,3 → 0,5 (≈ 7 100 Cr/h); HQ + 6 Behörden ≈ 58 000 Cr/h ≈ 13 % einer mittleren Flotteneinnahme von 450 000 Cr/h — spürbar, aber tragbar. Eroberte Behörden kosten denselben Anteil (sie bringen Einfluss, Gericht und Kontrolle). **Untergrenze 0** (wie IP2, das Credits bei 0 kappt): würde der Unterhalt die Kasse unter 0 drücken, wird die Station **„unbezahlt“** statt Schulden zu machen — kein Einfluss, kein Grundschutz, zählt nicht als Behörde (die Kontrollstufe und damit die erlaubte Sperrstufe fallen), kein Gericht und kein Kopfgeldbüro. Sie läuft wieder, wenn danach noch 2 000 Cr über der Untergrenze bleiben (kein Flackern). Meldung als Alarm, Zeile in „Meine Fraktion“. Andere gewollte Schulden (Leihmiete, Notreparatur, Strafe bei Kapitulation, Liegegebühr) bleiben möglich.
- **Sperren des Spielers ärgern nur ihr Ziel** (`playerLocksSourOnlyTarget`): Eine Sperrstufe 5 des Spielers trieb alle KI-Beziehungen in 15 000 Ticks auf −1 (Embargos, Flottenhandel brach ein). Wie Runde 38b für Sperren *gegen* den Spieler: Sperren *des* Spielers zählen beim Groll nur für die Fraktion, gegen die sie gerichtet sind (`SectorAccess.Against`). In IP2 reagieren Dritte erst, wenn man sie um Kriegsbeistand bittet.
- **Größenklasse nach Kampfstärke** (`playerSizeByStrength`, `playerSizeStrengthRef` 20, Gewicht 0,25–4): Schiffe zählten je 1, ein Schwarm billiger Schürfer machte schnell einen „Staat“. Nach IP2 (Kampfwertung) zählt ein Spielerschiff jetzt Stärke ÷ 20 (Waffenleistung + Schild/20 + Hülle/50 + 0,5): Schürfer ¼, Händler mit Laser ≈ 0,4, Wächter ≈ 1,2, Zerstörer ≈ 3,1, Schlachtkreuzer 4. Schwellen unverändert; 30 Schürfer sind jetzt eine Firma statt eines Staats. Nur der Spieler (KI-Akteure unverändert); die Befehlsstufe (Runde 24) rechnet weiter mit `commandShipWeight`.
- **Tribut fordern erst nach echten Verlusten** (`tributeDemandNeedsLosses`): Die KI zahlte Tribut ohne jeden Kampf (Kriegsmüdigkeit entsteht auch aus der Dauer). Jetzt muss der Gegner im Krieg mit dem Spieler etwas verloren haben — ein im Gefecht zerstörtes Schiff (`War.ShipsLostA/B`, gezählt nur in Kriegen mit der Spielerfraktion) oder eine Station/ein Tor (`LossA/B`). Freikaufen durch Zahlung (Weg des Zahlers) bleibt.
- **Eigenes Gericht nimmt jede Strafe** (`ownCourtAcceptsAll`): Das Gericht am eigenen Sitz lehnte bei Beziehung < 0 ab, und ein Verbrechen kostet ≈ 0,25 Beziehung. Wie IP2 (Kopfgeld 1:1 ohne Beziehungsbedingung) nimmt das Gericht an Behörde/Hauptquartier des Spielers Strafen jeder Fraktion an; das Geld geht an die Kasse dieser Fraktion (keine Geldschleife), der Ansehensbonus bleibt. Fremde Gerichte unverändert (Rechtshilfe ab Beziehung 0).

## Firmensitz und Büro (Ausbau Punkt 9)

Schalter `firmSeats`, `playerFirmSeat`, `offices`, `playerOffices` (Code aus, Standardwelt an; Regeln in `Model/EconomyRules.Seats.cs`, Logik `Simulation/Seats.cs`, Comms `Comms/SeatOfficeActions.cs`). Aus — oder an, solange niemand gründet — rechnet die Welt bitgleich wie vorher (20 000 Ticks 6D3C01B1ED7DEBCD, 60 000 C0FC1F81475E9B0D mit `--firmseats off`).

### Firmensitz der KI-Firmen

- **Wer:** aufgestiegene unabhängige Akteure (Firmen) ab Größenklasse `firmSeatMinClass` mit Mitgliedschaft; genau ein Sitz je Firma (Typ `company_seat`, Größe L, Einfluss 3). **Abweichung von der Vorgabe „ab Firma“:** gemessen erreicht in 300 000 Ticks keine Firma die Klasse Firma (höchstens 4 Schiffe, Größe 4,3; Schiffe sind arm, Ø 2 600 Cr). Die Standardwelt setzt deshalb `firmSeatMinClass` 1 (Kleinfirma); der Code-Standard bleibt 2. Mit dem Sitz (Station × 3) steigt die Firma dann auf Firma.
- **Wo:** im Sektor ihrer **Mitgliedsfraktion** mit dem meisten eigenen Besitz (Stationen × 3 + Schiffe), höchstens `firmSeatsPerSector` 2 Sitze je Sektor. Begründung: der Einfluss 3 zählt für die Mitgliedsfraktion — in einem fremden oder herrenlosen Sektor würde ein Firmensitz Grenzen verschieben (Nebelmark bliebe dem Spieler nicht offen). Firmen ohne Mitgliedschaft gründen nicht.
- **Kosten:** Baukosten × Baukostenfaktor × `firmSeatCostShare` 0,4 (≈ 8 800 Cr; die Firmen sind klein, der Rest entfällt — fertig gekauft wie eine Behörde, keine Baustelle). Die Firma gründet erst, wenn ihr verfügbares Geld (Kasse + Schiffskassen über `firmShipKeep` 1 000 + Stationskassen über dem Betriebskapital) mindestens Kosten × `firmSeatMoneyFactor` 1,5 beträgt; bezahlt wird aus Kasse, dann Stationen, dann Schiffen (Id-Reihenfolge, Rentabilität neutral). Abklingzeit `firmFoundCooldownTicks` 6 000 zwischen Gründungen (Sitz und Büro).
- **Firmenkasse:** Der Sitz schöpft je 50 Ticks `firmSkimShare` 0,3 des positiven Gewinns jedes Firmenschiffs (Rentabilitätsmessung) über dem Rückhalt ab und `firmSkimPerTick` 0,2 %/Tick des Stationsüberschusses über dem Betriebskapital — nur solange die Kasse unter `firmTreasuryTarget` 15 000 liegt. Aus der Kasse stockt die Firma arme Schiffe bis zum Rückhalt auf (über einer Rücklage von einem Spieltag Sitz-Unterhalt) und kauft Schiffe (Kassen-Kandidat in der Zukaufziehung `Investors.ForShip`, Ort = erstes geparktes Schiff der Rolle) und Stationen (`Investors.ForStation`, wie bisher). Ereignisse `TreasuryIncome` „firm_skim“, `TreasuryUpkeep` „firm_capital“/„company_seat“, `InvestorChosen` (Kasse) — die Kassen bleiben aus Ereignissen erklärbar.
- **Unterhalt:** `firmSeatUpkeepShare` 0,1 des Typ-Unterhalts (2,2 → 0,22 Cr/Tick) aus der Firmenkasse; die Mitgliedsfraktion subventioniert Sitz und Büros einer Firma nicht. Trägt die Kasse einen Unterhaltsschritt `firmSeatArrearsTicks` 4 800 lang nicht, wird der Sitz aufgegeben (Grund b, „Sitz unbezahlt“). **Sitz verloren** (unbezahlt oder zerstört) → keine Abschöpfung, kein Schiffskauf aus der Kasse; die Firma verhält sich wieder wie vorher (die Restkasse bleibt Stationsinvestor wie jede Akteurskasse).
- **Gemessen:** Mit 0,5 Unterhaltsanteil fraß der Sitz fast alles Abgeschöpfte; mit `firmSkimShare` 0,5 sanken die Schiffskassen und zwei Händler gingen pleite. Ohne Kassenziel und Aufstocken lagen 80 000–140 000 Cr ungenutzt in Firmenkassen (die KI-Flotte steht an der Kapazitätsgrenze, Schiffskäufe aus der Kasse sind selten) — deshalb Ziel 15 000 und Rückfluss an arme Schiffe.

### Büros

- **Typ** `office` (Größe S, Einfluss 1,5, andockbar): Dienste Hangar und Auftragsbrett (Runde 41 hängt „Aufträge“ an jede andockbare Station; der Hangar kam neu in den Typ). **Schutzverträge** kommen mit Punkt 3 — Haken `Offices.ProtectionContracts` (heute immer nein), die Stationsinfo sagt es.
- **Zustimmung des Gastgebers** (`Offices.HostIssue`, für KI und Spieler gleich): nur im Sektor einer **anderen** KI-Fraktion; Beziehung beider Richtungen ≥ `officeMinRelation` 0, kein Krieg, keine durchgesetzte Sperre gegen den Gründer (Stufe ≥ 4 oder ≥ 1 gegen ihn). Fällt die Zustimmung weg, schließt `OfficeSystem` das Büro (Grund c „unerwünscht“, auch Spielerbüros, nicht während einer Belagerung).
- **KI:** Je Fraktion höchstens `officesPerFaction` 3 Büros, Abklingzeit `officeCooldownTicks` 12 000; Ort = fremder Sektor mit den meisten laufenden Handels- und Schürfaufträgen von Schiffen der Fraktion samt Mitgliedsfirmen (ab `officeMinTrade` 3), in dem sie noch keine Station hat; bezahlt aus `FactionViability.Spendable`. Firmen mit Sitz: höchstens ein Büro, ab 2 eigenen Aufträgen, aus der Firmenkasse.
- 1,5 Einfluss verschiebt in den gemessenen Läufen keinen Besitz und macht keinen Sektor umkämpft.

### Spieler

- **Firmensitz** (Comms `firmseat:found:<Sektor>` / `firmseat:close:<Station>`, „Meine Fraktion“ → Karte „Sektorpolitik“, zwei Tipps): genau einer, im **eigenen oder herrenlosen** Sektor ohne Piratenversteck, aktives Schiff dort, ab Größenklasse `playerFirmSeatMinClass` 2 (Firma), volle Kosten 22 000 Cr (Senke), Unterhalt als Regierungsunterhalt mit Spieleranteil. Wirkung: **Befehlsstufe +`firmSeatCommandBonus` 1** (Befehlskapazität eine Klasse höher, höchstens Staat), **Fehden freigeschaltet** (`PlayerSeatsOffices.FeudUnlocked`; seit Punkt 6 echt: Fehden per Comms, „Meine Fraktion“: „Fehde erklären · freigeschaltet · Comms“), Einfluss 3 (im herrenlosen Sektor wird er damit Besitzer, Stufe Einfluss — Sperren brauchen weiter eine Behörde). Aufgeben ohne Erlös.
- **Büro** (Comms `office:found:<Sektor>` / `office:close:<Station>`): im fremden Sektor mit Zustimmung des Gastgebers, eines je Sektor, ab `playerOfficeMinClass` 1 (Kleinfirma), 4 500 Cr, Unterhalt mit Spieleranteil. Hangar und Auftragsbrett in fremden Sektoren.
- **Anzeige:** Fähigkeiten in „Meine Fraktion“ (Firmensitz, Fehde, Büros) statt der Platzhalter; Fraktionen-Detail: Firmensitz und Firmenkasse einer KI-Firma, Sitz und Büros der eigenen Fraktion; Stationsinfo: „Firmensitz von … — Firmenkasse …“ bzw. „Büro von … — Hangar und Auftragsbrett; Schutzverträge folgen (Punkt 3)“.

### Messung (Release, Standardwelt; vorher = Stand Punkt 8)

| | 20 000 | 60 000 | 300 000 |
|---|---|---|---|
| Hash vorher → nachher | 6D3C01B1ED7DEBCD → 9D6D0AD5906A7040 | C0FC1F81475E9B0D → 426643BEE164E802 | 36FADEC9DA5EB827 → D4D8541348E459C5 |
| Urteil | im Zielbereich | im Zielbereich | im Zielbereich |
| Sitze / Büros (gegründet, verloren/geschlossen) | 7 / 6 (0/0) | 9 / 11 (0/0) | 13 / 13 (0/0) |
| abgeschöpft, Firmenkassen am Ende | 40 652 / 16 009 Cr | 251 825 / 36 797 Cr | 1 824 303 / 35 917 Cr |
| Geldmenge vorher → nachher | 1,83 M → 1,78 M | 2,31 M → 2,39 M | 2,27 M → 2,26 M |
| Kassenanteil am Ende | 21 % → 22 % | 28 % → 28 % | 27 % → 26 % |
| Händler/Schürfer pleite oder nicht rentabel | 0 → 0 | 0 → 1 | 0 → 1 |
| Export Nahrung/KG/Luxus | 19 880/2 206/355 → 19 268/2 257/370 | 72 438/10 769/2 476 → 71 624/11 307/2 629 | 390 387/66 589/14 815 → 388 435/66 803/16 322 |

Firmen 24–25 (vorher 24); Schiffskäufe aus Firmenkassen selten (0–1: die KI-Flotte steht an der Kapazitätsgrenze), das Geld fließt über das Aufstocken an die Schiffe zurück. Neue HINWEIS-Zeilen nur aus der bekannten Klasse (Werft-Regale, Stahlwerk Kalypso am Deckel bei 300 000).

## Fehden, Vermittlung, Regierungskrise (Ausbau Punkt 6)

Schalter `feudsActive`, `playerFeuds`, `mediation`, `playerMediation`, `governmentCrisis` (Code aus, Standardwelt an; Regeln in `Model/EconomyRules.Feuds.cs`, Logik `Simulation/Feuds.cs` mit `Feuds`, `Mediation`, `GovernmentCrisis` und `FeudSystem` im Politik-Modul nach den Bündnissen, Intervall 100; Comms `Comms/FeudActions.cs`). Ohne feindliche Beziehung mit umkämpftem Sektor, ohne Krieg und ohne Verlust eines Hauptquartiers greift keine Regel — die Standardwelt rechnet bitgleich wie mit allen fünf Schaltern aus (gemessen, siehe unten). Spielstand bleibt v17 (additiv: `SaveGame.Feuds`, `FeudEnded`, `Crises`, `WarSave.MediationBonus/LastMediationTick`; gehasht nur, wenn gesetzt; Fehden mit der Spielerfraktion nur im Hash mit Spielerpolitik).

### Fehde

- **Beginn (KI):** zwei kriegsfähige KI-Fraktionen (Staat/Gilde), die schlechtere Beziehung beider Richtungen unter `feudRelation` −0,4 **und** mindestens ein zwischen ihnen umkämpfter Sektor (beide über dem Umkämpft-Anteil); kein Krieg, kein Bündnis, keine laufende Fehde einer der beiden, keine Fehde desselben Paares in den letzten `feudCooldownTicks` 12 000. Höchstens eine neue Fehde je Takt (Paare in Id-Reihenfolge). Eine KI kann dem Spieler nach derselben Regel eine Fehde erklären — aber nur, wenn er Fehden freigeschaltet hat (Firmensitz).
- **Dauer:** `feudTicks` 6 000 (25 min). Ende von selbst nach Ablauf („expired“), wenn sich die Beziehung beider Richtungen über `feudEndRelation` −0,2 erholt („relation“, nur KI-Fehden — Spielerbeziehungen driften nicht), wenn Krieg herrscht („war“: die Kriegsregeln von Phase 28 entscheiden — jeder Überfall senkt die Beziehung um `feudRaidRelationLoss` 0,02, so kann eine Fehde unter die Kriegsschwelle −0,6 rutschen), durch Vermittlung („mediated“) oder durch den Spieler („ended“).
- **Wirkung:**
  - **Überfälle:** je Fehde höchstens alle `feudRaidTicks` 600 Ticks stellt ein einsatzbereites Polizei- oder Kriegsschiff einer Seite ein Handelsschiff der Gegenseite — zuerst in den zwischen beiden umkämpften Sektoren, dann im eigenen Gebiet des Angreifers (dort sind seine Streifen; ein umkämpfter Sektor kann während der Fehde wieder ruhig werden, und ohne diese Erweiterung fand eine erzwungene Fehde gemessen keinen einzigen Überfall). Handelsschiff der Gegenseite = Mitglied der Fraktion oder unterwegs, um an eine ihrer Stationen zu verkaufen; beim Spieler seine nicht aktiven Flottenschiffe (wie die Flottenüberfälle der Piraten). Das Gefecht hat den neuen Anlass `EncounterCause.Feud`: Angreifer mit der Kaperer-Taktik, Opfer wehrt sich, flieht oder wirft Fracht ab; die überfallende Fraktion beschlagnahmt `feudSeizeShare` 0,5 des Werts in ihre Kasse (`TreasuryIncome` „feud“, keine Hehlerei, kein Piratendeckel). „Beute schonen“ gilt wie bei Piraten. Keine Fahndung (KI gegen KI), keine Belagerung, keine Eroberung — eine Fehde ist kein Krieg (`Wars.Hostile` bleibt falsch).
  - **Sperren:** in den Sektoren beider Seiten mindestens `feudLockLevel` 2 gegen die Gegenseite (über `FactionPolicySystem.Desired`, gedeckelt durch die Kontrollstufe wie jede Sperre).
- **Spieler** (Comms `feud:declare:<F>` / `feud:end:<F>`, Diplomatie-Detail „Fehde erklären“ (zwei Tipps) / „Fehde beenden“): nur mit Firmensitz (`PlayerSeatsOffices.FeudUnlocked`), nicht im Krieg, nicht verbündet, Abkühlzeit wie oben. Die Beziehung der Gegenseite zu ihm fällt auf höchstens −0,45 (Sperren gegen ihn folgen), alle anderen KI-Fraktionen −`feudThirdPartyLoss` 0,02 (leicht). Während der Fehde ist ein Angriff des Spielers auf **Schiffe** seines Fehdegegners kein Verbrechen (wie im Krieg); Stationen bleiben geschützt (Stationsangriff bleibt ein Verbrechen).
- **Anzeige:** Fraktionen-Detail und Comms-Diplomatie zeigen „Fehde mit … (noch m:ss)“ (`Feuds.FactionLine`), Nachrichten „Fehde – …“, „Fehde vorbei – …“; „Meine Fraktion“: „Fehde erklären · freigeschaltet · Comms“ bzw. „läuft · Comms“.

### Vermittlung

- **KI:** In jedem Krieg und jeder Fehde zwischen KI-Fraktionen, der mindestens `mediationMinTicks` 2 000 läuft, vermittelt die dritte KI-Fraktion mit der besten Beziehung zu beiden, wenn sie in beiden Richtungen mindestens `mediatorRelation` 0,25 hat und mit keiner im Krieg oder in Fehde ist. Beide Seiten heben ihre Beziehung zur Vermittlerin um `mediationRelationGain` 0,1. **Krieg:** Zuschlag `mediationWearinessBonus` 0,25 auf die Kriegsmüdigkeit (`War.MediationBonus`, zählt in der Müdigkeitsformel; höchstens eine Vermittlung je `mediationCooldownTicks` 10 000); **Fehde:** endet. Konflikte mit der Spielerfraktion vermittelt die KI nicht (sein Ausweg bleibt Comms: Waffenstillstand, Frieden, Tribut).
- **Spieler** (Comms `mediate:<A>:<B>`, Diplomatie-Detail „Vermitteln: Krieg/Fehde mit …“; Nachricht „Konflikt – …“ beim Beginn mit Antwort, sobald möglich): beide Parteien mindestens `playerMediatorRelation` 0,1 zu ihm, er selbst mit keiner im Krieg/in Fehde, Mindestdauer und Abkühlzeit wie bei der KI. Beide zahlen ihm je höchstens `mediationFee` 1 500 Cr, höchstens die Hälfte ihres verfügbaren Geldes (`TreasuryUpkeep` „mediation“, nie unter die Rücklage), beide +0,1 Ansehen bei ihm, Wirkung wie oben. Entscheidung: „für Geld“ heißt hier, der Spieler **bekommt** eine Gebühr (er leistet einen Dienst).

### Regierungskrise

- **Auslöser:** eine KI-Fraktion verliert ihr **Hauptquartier** (zerstört oder kapituliert). Der Not-Sitz aus `SeatRelocation` entsteht trotzdem sofort (Handlungsfähigkeit bleibt).
- **Dauer** `crisisTicks` 12 000; Wirkung: nur `crisisTaxFactor` 0,5 der Steuern erreicht die Kasse (der Rest verlässt die Welt wie bei der Steuerbremse), **keine freiwilligen Polizeikäufe** (der Ersatz der Mindestpolizei mit Vorrang und der Notkauf bleiben — keine Todesspirale), Sperren in ihren Sektoren höchstens `crisisMaxLockLevel` 1, ihre Sektoren laufen schon mit `crisisOwnerSwitchMargin` 0,02 Vorsprung statt 0,1 über. Ein zweiter HQ-Verlust verlängert die Krise. Ereignis `GovernmentCrisisChanged`, Nachricht „Regierungskrise – …“, Fraktionszeile „Regierungskrise (noch m:ss)“.

### Messung (Release, Standardwelt)

| Lauf (60 000 Ticks, Standardwelt) | Ergebnis |
|---|---|
| Standardwelt 20 000 / 60 000, Schalter an gegen `--feuds off` | bitgleich: 12D6D4F32D86E79B / 70CBA501910FEFB7 (Stand vor dem Rebase; nach dem Rebase auf main 43093e2: 20 000 Ticks EF98482620425E60 = Hash von main) — keine Fehde, keine Krise, keine Vermittlung (KI-Beziehungen +0,12…+0,25, nichts umkämpft); Preise im Zielbereich |
| `--feud 1:2@2000` (Beziehung −0,5, Fehde erzwungen) | 9 Fehdeüberfälle, Fehde läuft ab (Tick 8000); die Beziehung sinkt weiter, die Union erklärt der Gilde bei Tick 9 900 den Krieg (−0,62), Tributfrieden bei 15 900 (11 686 Cr). Händlerabgänge Ø 0,08 je 5 000 Ticks, Verlustquote 0,20 %, Preise im Zielbereich |
| `--aiwar 2:1@4000` + Kassen, ohne Vermittlerin | keine Vermittlung (Montanbund 0,2 zu beiden — unter 0,25); bitgleich mit `--feuds off`; Tributfrieden bei 10 000 für 7 274 Cr |
| dasselbe mit `--mediator 3@5900` (Montanbund 0,5 zu allen) | Montanbund vermittelt bei Tick 6 000 (Müdigkeit +0,25); Tributfrieden bei 10 000 für 4 771 Cr (die höhere Müdigkeit senkt die Forderung) |
| `--crisis 1@5000` | Regierungskrise der Union von 5 000 bis 17 000; Preise im Zielbereich, keine Händlerabgänge, kein Sektor wechselt den Besitzer |

Testtreiber im Bilanzwerkzeug: `--feud A:B@tick`, `--crisis F@tick`, `--mediator F@tick`, `--feuds on|off`; Zeile „Fehden (Punkt 6 …)“ mit Beginn, Überfällen, Enden nach Grund, Vermittlungen, Krisen.

## Verfolgung über die Grenze und Schutzvertrag (Ausbau Punkt 3)

Schalter `pursuitCrossBorder`, `protectionContracts` (Code aus, Standardwelt an). Rücknahme für Referenz-Hash-Tests: `SchutzKonvoiTests.RevertSchutz` (erste Zeile in `BalanceFixTests.RevertBalanceFix` und `GasNebulaTests.RevertGas`).

**Verfolgung über die Grenze** (`Jurisdiction.CoversPursuit`): Die Polizei verfolgt ein geflohenes Kaperschiff im eigenen Gebiet und höchstens `pursuitForeignJumps` (1) Sprung weit in Sektoren einer Fraktion, mit der sie befreundet (Beziehung ≥ `AllyRelation`) oder verbündet ist. Nie in Feindesgebiet (Krieg, Fehde, Beziehung ≤ `HostileRelation`), nie in Sektoren von Gesetzlosen oder etablierten Banditen, nie in herrenlose Sektoren. Die Endgründe der Verfolgung bleiben (border, safe, caught, lost, expired). Geleit und Rechtshilfe behalten die alte Zuständigkeit (ganzes befreundetes Gebiet). Diagnose-Ereignis `PursuitAbroad`. In der Standardwelt liegen die Beziehungen bei 0,12–0,25 (unter 0,5) ohne Bündnisse — dort gibt es keine Grenzverfolgung, erst mit Bündnis oder gutem Verhältnis.

**Schutzvertrag** (`Simulation/Protection.cs`, Comms-Aktion `protection:buy:<F>` / `protection:end:<F>`, Diplomatie-Detail „Schutzvertrag schließen“ mit zwei Tipps, „kündigen“): Der Spieler zahlt einer KI-Fraktion `protectionFeePerDay` (200 Cr) je Tag im Voraus (Spielerkasse → Fraktionskasse, `TreasuryIncome` „protection“). Solange er läuft, behandelt ihre Polizei die Schiffe des Spielers in ihrem Gebiet wie die eigenen Händler: Ein Überfall bekommt sicher Hilfe, wenn eine Streife im Sektor (in Reichweite) ist — kein Zufallswurf (`Engage.StartRaid`, `PirateSystem.ResolveRaid`); in bedrohten Sektoren kann eine Streife ihnen Geleit geben wie dem wertvollsten Händler. Büros dieser Fraktion bieten ihn ebenfalls an (`Offices.ProtectionContracts`, Stations-Info „Schutzvertrag … Cr/Tag, Comms“). Er endet bei Krieg, Fehde, feindlicher Beziehung, Spielerkasse unter 0 oder wenn die nächste Tagesgebühr nicht bezahlbar ist (`ProtectionSystem`, alle 50 Ticks). Gesetzlose und Banditen bieten keinen Schutz. Gespeichert additiv (`SaveGame.Protections`), gehasht nur mit Spielerpolitik; in NPC-Läufen gibt es keinen Vertrag.

**Nachtrag 17b (Banditen).** (a) Eine nachgebaute Wirtschaftsstation der Banditen bekam 4000 Cr Betriebsgeld ohne Gegenbuchung — jetzt aus der Bandenkasse (höchstens, was sie hat; gebucht mit dem Bau als „bandit_build“). (b) Farmen ohne Wasser: Die Farmen halten einen größeren Wasserpuffer (Lagerziel 200 statt 150, damit auch ein höheres Gebot) — Standardsaat 20 000 Ticks 10,3 % der Proben trocken (vorher 16,5 %), Testgrenze wieder 15 %. (c) Etablierte Banditenfraktionen sind auf allen Karten rot (`MapOverlay.BanditFactions`, beim Sitzungswechsel gesetzt).

## Welle A: Korrekturen nach drei Spieltest-Durchläufen (Spielerbot)

Fünf Regeln, Code-Vorgabe AUS (alte Regel), Standardwelt AN (`Model/EconomyRules.WelleA.cs`). Ohne Spieler ändert keine davon die NPC-Welt (Balance 20000 Ticks: Hash CC5CE00206FFD345 vorher und nachher).

1. **Angriffsbefehl der Flotte** (`fleetAttackOnce`): Ursache — `FleetAttack.Besiege` lief bei jedem Schritt des Befehls und meldete jedes Mal Verbrechen und `FleetAttackStarted` (Test: 543 Verbrechen „assault_station“ in 600 Ticks Belagerung). Jetzt: kein Beitritt, wenn das Schiff schon aktiver Teilnehmer der Belagerung ist; Verbrechen und Meldung je Befehl einmal (`AttackCommand.Reported`, additiv gespeichert); ein im Krieg erteilter Befehl (`AttackCommand.War`) endet, sobald der Krieg endet oder ein Waffenstillstand gilt — auch mitten im Gefecht (Rückzug) oder auf dem Weg zur Reparatur (`FleetAttack.EndFinishedWar`). Gleiches gilt für Schiffsziele.
2. **Tribut im Spielerkrieg** (`playerTributeOnlyIfAiAhead`): `Wars.TributeFor` der KI-Seite ist 0, solange die KI nicht vorne liegt (`Wars.AiAhead`: klarer Sieger nach `TributeWinner` **und** höchstens so viele eigene Verluste wie der Spieler). Vorher wuchs die Forderung mit den Verlusten, die der Spieler der KI zufügte. Comms-Vorschau zeigt „Du liegst nicht zurück — die KI nimmt ohne Tribut an“. Tribut fordern geht wie bisher (Runde 45).
3. **Kriegsstärke der Spielerkasse** (`playerWarMoneyShare` 0,2, `playerWarMoneyCap` 200 000 Cr): von der Spielerkasse zählt ein Fünftel, höchstens 200 000 Cr (= Stärke 10 bei Maßstab 20 000) — die KI zählt auch nur ihr verfügbares Geld über der Rücklage. Gewählt, weil ein fester Deckel allein kleine Kassen voll zählen ließe, ein Anteil allein reiche Spieler weiter unangreifbar machte. Gemessen (30 000 Ticks, Spieler tötet bei Fraktion 1 je 3× bei Tick 2000/4500/7000): mit 20 Mio Cr Kasse alte Regel 0 Kriegserklärungen, neue Regel Krieg bei Tick 12 800; nur eine Zollflucht (Beziehung −0,02) → kein Krieg, keine Sperre. Mit 2 Mio Cr erklärt die KI schon nach alter Regel (ihr verfügbares Geld reicht).
4. **Leere Kasse am Zoll** (`gateBrokeNoEvasion`): hat der Spieler beim Torzoll (auch Sprungantrieb) nichts in der Kasse (≤ 0), verweigert das Tor den Durchflug mit Grund „deine Kasse ist leer“ — kein Verbrechen. Mit etwas Geld, aber zu wenig, bleibt die Zollflucht (bewusster Durchflug, Rest als Bußgeld). Nur Spielerschiffe. **Startpaket Jäger:** 2000 Cr statt 600 und ein Frachtraum 60 m³ (Bonus-Slot über das neue Startpaketfeld `extraModules`) statt des Zusatzmagazins (`fit`), damit Bergen und Verkaufen gehen; Tempo 9,05 > Korsar 8,64.
5. **Kopfgeld auf erreichbare Ziele** (`bountyReachableTargets`): kein Angebot auf ein Kaperschiff, das in seinem Versteck angedockt ist oder in Geschützreichweite + `hideoutGunMargin` davon steht (`BountyMission.Sheltered`). Scheitert ein Auftrag, ohne dass das Ziel diesen Bereich seit der Annahme je verlassen hat (Args „left“), gibt es nur die Rückgabe: Reservierung an den Auftraggeber, Pfand zurück, kein Ansehensverlust, keine Sperre.
6. **Fristende im Schutz (Fehlerrunde, `bountyShelteredAtDeadline`)**: Punkt 5 prüfte nur das Angebot und „hat das Versteck nie verlassen“. Ein Ziel, das das Versteck verlassen hatte und **zum Fristende** angedockt war oder unter den Geschützen seines Verstecks stand (`BountyMission.Sheltered`), kostete trotzdem Ansehen und Pfand — der Spieler konnte es in diesem Moment nicht erreichen. Jetzt gilt dort ebenfalls nur die Rückgabe (Reservierung an den Auftraggeber, Pfand zurück, kein Ansehensverlust, keine Sperre). Die Meldung sagt ehrlich, warum: „Frist abgelaufen (Ziel lag zum Fristende angedockt an X — kein Ansehensverlust, Pfand zurück)“ bzw. „… unter den Geschützen seines Verstecks …“ (`BountyMission.DeadlineExcuse`). Frei im Raum zum Fristende = Strafe wie bisher. Code-Vorgabe aus, Standardwelt an; Rücknahme `KopfgeldFristTests.RevertBountyShelter` (erste Zeile von `SchutzKonvoiTests.RevertSchutz`), Migrationsbasis streicht den Schlüssel. Nur Spieleraufträge: die NPC-Welt bleibt bitgleich. Tests `KopfgeldFristTests`.

Tests `WelleATests`; Selbsttest-Stufe 172 (Angriff per Tipp → nach 200 Ticks genau ein Verbrechen, eine Meldung; Frieden → Befehl endet nach ≤ 100 Ticks). Balance-Option `--playerwarmoney off`.

## Welle B: Befunde aus drei Spielerbot-Durchspielen (Ziel Supermacht)

Acht Punkte, jede Regel mit eigenem Schalter in `Model/EconomyRules.WelleB.cs` (Code-Vorgabe AUS = alte Regel, Standardwelt AN). Mit allen Welle-B-Schaltern aus bleibt die Welt bitgleich (Balance 20000 Ticks `--welleb off`: CC5CE00206FFD345).

1. **Großkampfschiffe beschaffbar** (`playerModuleShelfFactor` 3, `yardLargeModuleTarget` 2, `yardLargeModuleKeys`): Modulregale (Lager ohne Rezept, Modulware) nehmen von Spielerschiffen bis Wunschbestand × 3 an (`Trading/PlayerShelf` — eine Regel für Anzeige `MarketInfo.Acceptance` und Ausführung `TradeActions.SaleCaps`); NPC-Händler sehen das alte Regal-Limit. Werftziele von Laserkanone M, Reaktor M, Schild M, Panzerung M und Fusionsantrieb L mindestens 2 (`Content/WelleBContent` vor dem Weltbau). Erst „alle M-Module“ gemessen: ungenutzte Kühlplatten M fielen bei 60 000 Ticks auf 0,28× (Warnung „instabil“) — darum die Liste.
2. **Stationsflut eingedämmt.** (a) Abnehmender Einfluss (`influenceFullStations` 2, `influenceExtraFactor` 0,3): je Besitzer, Stationstyp und Sektor zählen die ersten zwei Stationen voll, jede weitere 0,3 (`SectorControl.Compute`, gilt für alle). In der NPC-Welt hat kein Besitzer mehr als zwei Stationen eines Typs in einem Sektor — Hash mit `--influence off` gleich. (b) KI-Reaktion (`playerContestReaction`, `Simulation/PlayerContest`): liegt der Einfluss der Spielerfraktion im Sektor einer KI-Fraktion über `ContestedShare`, setzt sie die Sperre gegen den Spieler auf mindestens Stufe 1 (`FactionPolicySystem.Desired`), beginnt bei Beziehung unter `feudRelation` eine Fehde (vorhandene Regel, hier auch ohne Firmensitz des Spielers) und baut je 2400 Ticks (zustandslos über den Tick, kein Zufall) eine fertige Station aus ihrer freien Kasse (`Spendable`) — Sektor-HQ, dann Polizeiwache, je höchstens 2 im Sektor (Ereignis `PlayerContestCountered`, Kasse „contest_build“).
3. **Flottenabgabe** (`playerFleetLevyShare` 0,5, `playerFleetLevyTicks` 2400): gewählt statt eines größenabhängigen Unterhalts, weil sie genau den Gewinn der Automatik trifft und kleine oder unrentable Flotten (Schutz, Bergung) nicht bestraft. Alle Marktbuchungen (`PlayerLedger.BookBuy/BookSale`) der Spielerschiffe außer dem aktiven bilden einen Saldo; je Abrechnung zahlt die Spielerkasse die Hälfte eines positiven Saldos (auch in Schulden), aufgeteilt nach Verkaufserlös an die Fraktionen der Verkaufssektoren (`TreasuryIncome` „fleet_levy“, herrenlos versenkt; Ereignis `FleetLevyPaid`); ein Verlust wird vorgetragen. Gemessen (4 automatische Händler, 7200 Ticks): Kassenzuwachs 65 457 → 33 932 Cr (−48 %). Zustand `Universe.WelleB` (additiv gespeichert, nur mit Spielerpolitik gehasht).
4. **Spende** (Comms `donate:<Fraktion>:<Betrag>`, `donations`): 1000 Cr = +0,02 Ansehen, höchstens +0,1 je Fraktion und Tag, nicht über 0,45 (Bündnisse nicht kaufbar), nicht im Krieg. Geld in die Fraktionskasse („donation“). Knöpfe „Spende 1000/5000 Cr“ in der Diplomatie.
5. **Aufträge bei schlechter Beziehung** (`missionLowStandingExtraChance` 0,5): gemessen — die Beziehung sperrt keine Angebote (nur Krieg und Fahndung ≥ 2); bei Beziehung < 0 und bei etablierten Banditen gibt es je Angebotsrunde mit Chance 0,5 ein zusätzliches Transport- und Lieferangebot (Missions-RNG, Angebote nicht gehasht). 5000 Ticks bei Beziehung −0,3: Transport/Lieferung 290 statt 231 Angebote (+26 %).
6. **Bündnisschwelle des Spielers** (`playerAllianceMinRelation` 0,5) statt 0,6 — nur Paare mit dem Spieler.
7. **Kaufwarnung** (`shipyardCapacityWarning`, `Services/ShipyardWarning`): Werftangebote (`ServiceOffer.Note`), Kopfzeile der Werft und Kaufmeldung sagen „über der Befehlskapazität – Schiff bekommt keinen Einzelbefehl“, wenn alle freien eigenen Schiffe die Einzelbefehle schon füllen. Kein Verbot.
8. **Rechenzeit** (verhaltensneutral, Hash gleich): Messhilfe `--playerstations N` (Balance). 300 Spielerstationen: 1,6 → 2,5 ms/Tick (Anlauf, 4000 Ticks); am stärksten wuchsen TraderSystem (+330 µs), Auftragsbörse (+270 µs, fast ganz Spielerflugzeit `PlayerTrip.Seconds` je neuem Stationspaar), Markt (+160 µs) und Produktion (+100 µs, linear). Profil (dotnet-trace): `PathPlanner.Detour` mit bis zu 192 × 192 Streckenprüfungen über alle Hindernisse war die teuerste Einzelrechnung (NPC-Wegplanung und Spielerflugzeit). Jetzt nach X sortierter Index mit Abbruch beim ersten Blocker (`PathPlanner.BlockIndex`, Vergleichstest gegen die alte Suche) und ein X-Fenster für die Bremsprüfung in `PlayerTrip`. Detour inklusiv 10,6 % → 7,8 % der Laufzeit, Spielerflugzeit der Börse ≈ −15 %. Markt und Produktion wachsen linear mit den Stationen (kein Fehler).

Tests `WelleBTests`; Selbsttest-Stufe 173 (Spende per Tipp, Werftwarnung, Großmodul per Tipp über das Regalziel verkauft). Balance-Optionen `--welleb off`, `--influence off`, `--yardtarget off`, `--playerstations N`.

## Welle C: ein Spielerreich trägt sich (fünf Spieltests „Supermacht“)

Befund (Sonnet-Test 5, Spielerbot): Kassenabgleich über 600 000 Ticks netto ≈ +0,6 Mio Cr; mit 22 eroberten Behörden lief die Kasse leer, bei Tick 355 210 wurden **alle** Behörden im selben Schritt unbezahlt und vier Sektoren fielen sofort zurück; das Ansehen aller KI-Fraktionen stand dauerhaft auf −1,00 (Streitsektor −0,02 je Schritt, Fehden, Eroberungen). Vier Schalter (`Model/EconomyRules.WelleC.cs`, Code aus, Standardwelt an; `WelleCTests.RevertWelleC`):

1. **Steuern aus eigenem Gebiet** (`playerSectorTaxes`, `playerSectorTaxShare` 0,6): die Spielerfraktion ist Steuerbehörde ihrer Sektoren — Vermögensabgaben freier Schiffe und fraktionsloser Stationen dort (und von Mitgliedern der Spielerfraktion) gehen zu 60 % in die Spielerkasse, der Rest versinkt wie vorher (`UpkeepSystem.TaxAuthority`/`StationTaxAuthority`, Ereignis `PlayerSectorTaxCollected`, „Steuern“ in den Einnahmen von „Meine Fraktion“ und in der Statistik). Die Steuerbremse zählt den Spieler weiterhin nicht. Gemessen (Bot ab Spielstand 260 000 Ticks, 4–5 Sektoren, 260 000 Ticks): voller Anteil 78 700 Cr/h gegen 43 200 Cr/h Regierungsunterhalt (1,8 ×) — mit 0,6 ≈ 1,1 ×: das Gebiet trägt seine Verwaltung, die Flotte bleibt die Geldquelle. Eine Senkung der Flottenabgabe (Welle B) war danach nicht nötig.
2. **Gestaffelter Ausfall** (`playerUpkeepPriority`, `playerUpkeepReserveTicks` 2400, `playerUpkeepWarnDays` 3): `PlayerUpkeepOrder` bezahlt in Rangfolge — Hauptquartier, dann Behörden, ohne die der eigene Sektor verloren ginge, dann übrige eigene Sektoren, dann der Rest (Einfluss absteigend, Id). Eine Station wird nur bezahlt, wenn danach ein Tagesvorrat für alle wichtigeren über der Untergrenze bleibt: bei sinkender Kasse fallen die unwichtigsten zuerst. Vorwarnung als Alarm im Flug und Zeile in „Meine Fraktion“ („Regierungsunterhalt n Cr/Tag · Kasse reicht für x Tage“). Die Flottenabgabe (Welle B) nimmt der Kasse diesen Vorrat nicht mehr: der Rest wird gestundet (bleibt als Gewinn für die nächste Abrechnung) — im Botlauf riss die Abgabe, alle 2400 Ticks als Klumpen gebucht, die Kasse ins Minus und alle Behörden fielen im selben Schritt aus. Jede eigene Behörde kann **ruhen** (Comms-Aktion `rest:on|off:<Station>`, „Meine Fraktion“ mit zwei Tipps): kein Unterhalt, kein Einfluss, keine Sperren, kein Gericht, jederzeit wieder an (`Station.Dormant`, additiv gespeichert).
3. **Ansehen erholt sich** (`playerStandingFloor` −0,45, `playerStandingRecoveryPerDay` 0,05, `playerStandingSoftReasons` Streitsektor/Fehde): weiche Verluste senken die Beziehung nicht unter −0,45 — über jeder Kriegserklärungsschwelle (−0,5 … −0,7), ein Streit allein löst also keinen Krieg aus. Sobald kein Krieg, keine Fehde und kein Streitsektor mit der Fraktion besteht, erholt sich die Beziehung um 0,05 je Tag bis zum Wert vor dem ersten weichen Verlust (nicht darüber). Krieg und Verbrechen gehen weiter tiefer. Frieden/Waffenstillstand hängen ohnehin nur an Kriegsdauer, Müdigkeit und Tribut. Anzeige im Fraktionsdetail.
4. **Behörde im umkämpften Fremdsektor** (`playerSeatContested`): Sektorbehörde und Firmensitz auch im Sektor einer KI-Fraktion, wenn der Spieler dort umkämpft ist (Einfluss > `ContestedShare`) und nicht im Krieg mit dem Besitzer; Kosten wie bisher, die Reaktion des Besitzers (Gegenbau, Welle B) bleibt.

Ohne Spielerreich ist die NPC-Welt bitgleich (Balance 20 000 Ticks: Hash unverändert). Tests `WelleCTests`; Selbsttest-Stufe 174 (Vorwarnung als Alarm und Zeile, „Ruhen lassen“ mit zwei Tipps, „Wieder an“ mit einem Tipp). Spielerbot: `--wellec` setzt die Welle-C-Regeln der Welt-Datei auch für einen älteren Spielstand.

## Welle F: Reichskosten, Kriegspleite (drei Spieltests „alle elf Sektoren erobern und halten“)

**1. Das Reich trägt sich.** Gemessen mit der Probe `reich` des Spielerbots (`--probe3 reich`, eine Spielstunde ohne Bot-Aktionen; Spielstände Test 8,
4–8 Sektoren): Steuern fremder Zahler ≈ 23 000 Cr/h je Sektor (Anteil 0,6; stark schwankend, 0–80 000), Kosten je Sektor ≈ 30 000 Cr/h bei voller
Instandhaltung. Größter Posten nach dem Regierungsunterhalt war die **Instandhaltung der Spielerbehörden**: ihr Unterhalt zahlt seit dem Ausgleich nur 15 %
(`playerGovernmentUpkeepShare`), ihre Instandhaltung aber den vollen Typbedarf (Hauptquartier, Sektor-HQ, Polizeiwache — Gebäude mit hohen Baukosten).
Gemessen (8 Sektoren, Test 8 K/L): Instandhaltung real −70 000 bis −80 000 Cr/h, davon ≈ 90 % Behörden; Steuern +183 000 bis +207 000.
Hebel: `playerGovernmentMaintenanceShare` 0,25 (Tagesbedarf der Spielerbehörden × 0,25 — weniger Materialverbrauch, keine Geldquelle) und
`playerSectorTaxShare` 0,6 → 0,75 (die NPC-Zahler zahlen dieselbe Abgabe, nur versinkt weniger; keine Schleife, weil der Spieler fremden Zahlern erst Geld
geben müsste, um 0,03 %/Tick davon zurückzubekommen). Nachher (gleiche Spielstände, eine Stunde, `--wellef`): Steuern K/L/A 183 000/207 000/105 000 → 223 000/243 000/132 000 Cr/h,
Instandhaltung 70 000/80 000/30 000 → 21 000/22 000/14 000, Kassenzuwachs ohne Bot-Aktionen K +38 000 → +157 000, L +45 000 → +174 000,
A (4 Sektoren, 279 eigene Leerlaufstationen) +16 000 → +10 000 Cr/h (Rauschen; die Flut bleibt teuer). Rechnung je Sektor ohne Flut ≈ ausgeglichen bis
positiv (z. B. Alpha mit erobertem HQ +24 000 / −23 000 Cr/h); nach Abzug der Flottenkosten des Bots (≈ 45 000 Cr/h bei 8 Sektoren) bleibt ein
8-Sektoren-Reich leicht positiv. Sektoren voller eigener Leerlaufstationen (Bot-Flut, Aktivität 0) bleiben ein Minus — gewollt, eine Station ohne Absatz erzeugt kein Geld.
Abgewogen und verworfen: Steueranteil 0,9 (8 Sektoren deutlich über „leicht positiv“), niedrigere Kosten für Leerlaufstationen (macht Einflussflut billig).
Eigene Wirtschaftsstationen führen weiter nur ihre Kasse über dem Betriebskapital ab (Vermögensabgabe) — echter Absatz, kein Sockel.
Anzeige: „Meine Fraktion“ → Karte „Sektorpolitik“ → **Reich je Sektor (Cr/h)** (`EmpireBalance`, rein): je Sektor Steuer, Stationsertrag, Behörden,
Instandhaltung (bei voller Versorgung), Betrieb, Sperren, dazu die Summe.

**3. Krieg endet „leere Kasse“ erst nach anhaltender Pleite.** Ursache (Bot-Lauf ab Test-8-Spielstand 200 000, Diagnosezeile im Ereignislog): stets
die **KI-Seite** — ihre Kasse liegt im Frieden genau an der Rücklage (jede freiwillige Ausgabe nimmt nur `Spendable`), ein Pflichtposten oder eine
neue Behörde schiebt sie kurz darunter (43 779 bei Rücklage 44 040; 48 654 bei 56 520) → Frieden nach 1 928 bzw. 140 Ticks, mitten in Belagerungen.
Regel (`warBrokeTicks` 2400, `warBrokeMaxTicks` 9600): eine Seite gilt erst als pleite, wenn ihre Kasse 2 400 Ticks ununterbrochen unter der Rücklage
(Spieler: unter 0) liegt (`War.BrokeSinceA/B`, gespeichert, gehasht nur wenn gesetzt; ein Tick darüber setzt zurück); solange die zahlungsfähige Seite
eine Station/ein Tor der pleiten Seite belagert, wartet der Frieden, spätestens nach 9 600 Ticks Pleite ist er Pflicht. Die Handlungsfähigkeit bleibt:
Kriegsausgaben kommen nur aus dem Verfügbaren, Kriegsschiffe werden unter der Rücklage abgebaut. Meldung beim Beginn der Pleite (`WarBrokeNoticed`),
Restzeit in „Meine Fraktion“. Gleicher Bot-Lauf nachher: diese zwei Kriege dauerten 5 296 und 2 193 Ticks (Frieden ausgehandelt), ein Krieg endete nach
genau 2 400 Ticks „leere Kasse“ ohne laufende Belagerung.

Schalter Code aus, Standardwelt an; ohne Spielerreich und Krieg ist die NPC-Welt bitgleich (Balance 20 000 Ticks Hash 468C12C868FC081D vorher und
nachher). Tests `WelleFTests`; Selbsttest-Stufe 177.

## Welle H: Beziehung vom Boden, Durchgangsrecht, Alarm für Behörden (drei Spieltests 9–11)

Regeln in `Model/EconomyRules.WelleH.cs` (Code aus = alte Regel, Standardwelt an); ohne Spielerreich, Sperren gegen den Spieler und Angriffe auf
Spielerbehörden ist die NPC-Welt bitgleich (Balance 20 000 Ticks Hash 468C12C868FC081D vorher und nachher).

**1. Beziehung kommt vom Boden wieder hoch** (`playerContestLossPerDay` 0,05). Ursache (Ereignislog Test 11, Jäger Seed 35): eine Spende hob die Beziehung
um +0,10 (höchstens einmal je Fraktion und Tag), der umkämpfte Sektor zog `ContestOpinionLoss` 0,02 je Beziehungsschritt (100 Ticks) ab — nach ≈ 500
Ticks stand sie wieder am Boden −0,45 (2 047 „player_contest“-Abzüge gegen 489 Spenden), Sperren blieben für immer. Geprüft: der Abzug trifft schon nur
die Fraktion, mit der der Sektor umkämpft ist (`ContestedBetween` je Paar, beide über `ContestedShare`). Neu: je Fraktion und Spieltag höchstens 0,05,
gleichmäßig auf die Schritte verteilt (rein, ohne Zustand, `PlayerContestCap`). Gemessen (Test, dauerhaft umkämpft, eine 5000-Cr-Spende je Tag):
mit Deckel −0,40 → +0,25 in 14 Tagen, über der ersten Sperrschwelle samt Rückweg-Spanne (−0,05) nach Tag 9; ohne Deckel jeden Tag wieder −0,45.

**2. Durchgangsrecht trotz Sperren** (`playerTransitRight`). Befund: „Weg zu Werft Delta verwehrt (Embargo)“ — weder Großkampfschiff noch Schatten
kaufbar, Märsche „aufgegeben“. Außerhalb eines Krieges mit der Sektorfraktion wird eine Abweisung ohne Verbrechen zu Zoll (Stufe × 8 Cr), wenn
(a) der Spieler im Sektor eine eigene, fertige und bezahlte (nicht ruhende) Station hat — auch beladen, auch per Sprungantrieb — oder (b) ein leeres
Spielerschiff ein Tor der Hauptroute benutzt (die Hauptrouten bilden einen Spannbaum, jede Werft ist erreichbar). Das Embargo für beladene Schiffe auf
fremden Wegen und das Schmuggelverbot bleiben; im Krieg gilt alles wie bisher, ebenso für einen Spieler, der bei der Sektorfraktion gesucht ist (ab
„verwarnt“): die Spielersperre für Verbrecher bleibt (`PlayerTransit`, in `GateAccess.CheckLevel`).

**3. Alarm für Spielerbehörden** siehe docs/KAMPF.md „Welle H“.

**4. Spielerbot** (tools/SpaceSim.PlayerBot, `Empire.WelleH.cs`): (a) Kriegserklärung erst, wenn drei Viertel des Verbands im Zielsektor stehen (vorher
nach vier Versuchen auch mit 0 von 7), sonst nach 12 Versuchen Abbruch ohne Krieg; nie zwei Kriege gleichzeitig; (b) Anführer = stärkstes Kampfschiff mit
mindestens halber Hülle (vorher schlug „ganz heil“ die Kampfkraft), beim Rückzug Wechsel in ein gesundes Kampfschiff im Sektor; (c) Frieden wegen
erfolgloser Belagerung nur, wenn die Station in den letzten drei Runden nicht 5 % Hülle+Schild verloren hat; (d) nach Totalverlust (kein Sektor, kein HQ)
mit Geld Verband neu kaufen, Krieg ohne HQ, Bau auch in KI-Sektoren ohne eigene Station; (e) Ziele nur mit Einfluss, im schon eigenen umkämpften Sektor
nur Behörden; (f) nicht über die Befehlskapazität kaufen — Kampfschiffe ohne freien Einzelbefehl kommen in Streifenverbände (Verband zählt als ein
Befehl; im Krieg fliegen sie als Ganzes in den Zielsektor), Nachzügler mit leerem Tank oder ohne Weg zählen beim Sammeln nicht; Flaggschiff-Tausch nimmt das gekaufte Schiff wirklich (vorher parkte es, `--capfleet`
verkaufte es als überzählig, Kauf/Verkauf alle 3000 Ticks) und bewertet das alte Schiff wie die Kandidaten; (g) Spenden standardmäßig an (ab 50 000 Cr,
nicht im Krieg mit der Fraktion).

Bot-Läufe (je 1,3 Mio. Ticks ab Tick 0, `--s4 --supply --evlog --richgate 1000000 --austerity 4 --banditfirst`, Welt default-world.json; Rohdaten
scratchpad `wh/vor`, `wh/nach1` (H1–H4 ohne Streifenverband), `wh/nach2` (+ Nachzügler), `wh/nach` (+ Streifenverbände)):

| Lauf | Spitze Sektoren | Ende Sektoren | Kasse Ende | Kampfschiffe Ende | Verluste | Sperren gg. Spieler | Kriege |
|---|---|---|---|---|---|---|---|
| Schürfer 32 vorher | 11 (600k) | 11 | 0,28 Mio. | 70 | 25 | 219 | 18 |
| Schürfer 32 nach1 / nach2 / nach | 11 (940k) / 7 / 7 | 11 / 7 / 7 | 12,3 / 8,0 / 6,9 Mio. | 15 / 12 / 12 | 41 / 64 / 153 | 135 / 183 / 164 | 30 / 30 / 30 |
| Jäger 35 vorher | 3 (180k) | 0 | 4,66 Mio. | 63 | 68 | 178 | 22 |
| Jäger 35 nach1 / nach2 / nach | 7 / 8 / 6 | 4 / 7 / 5 | 0,09 / 0,07 / 4,95 Mio. | 12 / 14 / 7 | 136 / 98 / 38 | 226 / 104 / 130 | 21 / 30 / 22 |
| Händler 31 vorher | 3 (200k) | 3 | 10,0 Mio. | 71 | 222 | 146 | 35 |
| Händler 31 nach1 / nach2 / nach | 3 / 11 (900k) / 8 | 3 / 11 / 3 | 6,2 / 3,7 / 0,0 Mio. | 14 / 18 / 14 | 15 / 626 / 76 | 92 / 160 / 646 | 5 / 26 / 18 |

Befund: Jäger- und Händlerstart kommen deutlich weiter (Spitze 6–11 statt 3, der Jäger endet nicht mehr bei 0 Sektoren), der Schürfer erreicht
11/11 nur im ersten Nachher-Lauf. Hauptursache der Streuung ist (f): vorher kaufte der Bot 60–70 Kampfschiffe über die Befehlskapazität und setzte sie
über `ignoreCapacity` im Flügelangriff ein; ehrlich begrenzt hält er 7–18 Kampfschiffe (Streifenverbände helfen wenig, weil der Bot im Herrschaftsmodus
selten in den Militärkauf kommt). Die Pfade sind sehr empfindlich (kleine Änderungen verschieben Kriege und Belagerungen). Offen: Bot-Kaufstrategie für
Kampfschiffe in Verbänden (statt Einzelstreifen) und Abbau der verbliebenen `ignoreCapacity`-Befehle im Flügelangriff.

## Welle I: Notsitz, Eingliedern, Umwidmen, Kriegsfortschritt, Endspiel

Befunde aus drei Spieltests mit dem Ziel „Supermacht“ (Händler und Schürfer erreichten 11/11, Jäger nur 9/11). Alle Regeln: Code-Vorgabe aus, Standardwelt an (`Model/EconomyRules.WelleI.cs`, Logik `Simulation/WelleI.cs`, Comms `Comms/WelleIActions.cs`). Ohne Sitzverlust, Krieg oder Spieleraktion bleibt die NPC-Welt bitgleich.

- **Notsitz nicht mehr fast geschenkt** (`seatRelocationStrict`). Ursache Lauf P: nach jedem HQ-Verlust entstand sofort ein neues HQ im selben, gerade eroberten Sektor (Hephaistos 252×, 99,5 % erlassen). Jetzt nur in einem Sektor, den die Fraktion noch besitzt, nicht im Sektor des verlorenen Sitzes, nicht wo Spieler oder Kriegsgegner Einfluss über `contestedShare` haben oder eine Belagerung gegen sie läuft. Höchstens ein Notsitz je `seatRelocationCooldownTicks` (24000); der erste zahlt 75 % (Rest einmal erlassen), jeder weitere die vollen Kosten. Sonst bleibt die Fraktion ohne Sitz (Regierungskrise, Handlungsfähigkeit meldet „kein Sitz“) — keine Schleife.
- **Besiegte Fraktion eingliedern** (`annexDefeated`, Comms `annex:<F>`, zwei Tipps im Diplomatie-Detail). Besiegt = Staat/Gilde ohne eigenen Sektor und ohne Sitz. Ablöse 20000 Cr + 50 % der Baukosten ihrer Wirtschaftsstationen (Senke). Entscheidung: die Wirtschaftsstationen gehen an den Spieler (Regeln eigener Stationen: Unterhalt aus ihrer Kasse, sonst aus der Spielerkasse, Einnahme höchstens Unterhalt — keine Geldquelle); Kasse der Fraktion und Stationskassen verschwinden; Behörden, Baustellen, Schiffe verlassen die Welt (`Departures`, „annexed“); Kriege enden, Bündnisse, Fehden, Schutzverträge, Bauaufträge, Krisen, Fahndungen dieser Fraktion werden aufgelöst, ihre Aufträge scheitern ohne Strafe. Die Fraktion bleibt als „aufgelöst“ im Verzeichnis (alte Beziehungen, Nachrichten, Hash zeigen auf eine gültige Fraktion), ist aber keine KI-Fraktion mehr (`IsNpcFaction`, `NpcFactionIds`): kein Notsitz, keine Polizei, keine Kriege. Gespeichert (`SaveGame.WelleI`).
- **Erobertes HQ umwidmen** (`hqConvert`, Comms `hqconvert:<Station>`, zwei Tipps in „Meine Fraktion“). Ursache „Hephaistos kippt zurück“: das Schließen des eroberten HQs nahm den Einfluss 6, die übrigen Stationen der Fraktion holten den Sektor zurück, dazu der Notsitz im selben Sektor. Umwidmen macht daraus eine Sektor-Behörde (Einfluss 4, deren Unterhalt) für 50 % ihrer Baukosten; die Unterhaltsregel eroberter HQs selbst bleibt unverändert (Nutzerentscheidung).
- **Kriegsfortschritt** (`warProgressHoldsWeariness`): in einem Krieg mit dem Spieler endet der Krieg nicht durch Müdigkeit, solange eine Spielerbelagerung gegen die KI-Seite läuft oder sie in den letzten 2400 Ticks etwas verloren hat (`War.ProgressTick`); harte Grenze 40000 Ticks Kriegsdauer. Grund: die Verluste der KI-Seite trieben die Müdigkeit über 1 — der Fortschritt selbst beendete den Krieg nach der Mindestdauer. Neue Kriegserklärung des Spielers gegen eine Fraktion, die noch einen Sektor im Spielergebiet hält (grenzt an einen Spielersektor oder vom Spieler umkämpft): Abklingzeit 8000 statt 30000 Ticks (`playerRewarCooldownTicks`).
- **Endspiel** (`superpowerGoal`, `stationBuyOffers`): Meilenstein „Supermacht: alle Sektoren“ (Alarm, Statistikzeile „Eigene Sektoren n von 11 · Supermacht seit …“). Kaufangebot für NPC-Wirtschaftsstationen in eigenen Sektoren (Comms `stationbuy:<Station>`, im Diplomatie-Detail des Besitzers, zwei Tipps): Preis = Baukosten × 1,5 + Stationskasse + Lager zum Grundpreis an die Kasse des Besitzers (die Kasse der Station gehört danach dem Spieler, ist aber bezahlt — keine Geldquelle). Zustimmung ab Beziehung 0,2, bei besiegter Fraktion oder fraktionslosem Besitzer; nie im Krieg, nie Banditen/Gesetzlose.
- Kriegssperren gelten für Kampfschiffe des Spielers weiter wie für Händler und jetzt auch für KI-Kriegsschiffe (Nutzerentscheidung; `warshipsRespectLocks`, siehe docs/KAMPF.md „Welle I“; der Weg in einen gesperrten Sektor kommt später über den Sprungantrieb).

## Welle J: Rumpffraktionen, Abgrund friedlich, Revanchekrieg, Besitzwechsel sichtbar, Not-Sitz-Sperre

Fünf Spieltests (15–19) nach Welle I. Regeln in `Model/EconomyRules.WelleJ.cs` (Code-Vorgabe aus, Standardwelt an), Logik in `Simulation/WelleJ.cs`,
Rücksetzer `WelleJTests.RevertWelleJ` (zuerst in `SchutzKonvoiTests.RevertSchutz`). Ohne Spielerhandlung bleibt die NPC-Welt bitgleich (Bilanz 20 000 Ticks
Release 468C12C868FC081D, 60 000 Ticks 23733792714435FC vorher und nachher).

- **J1 Eingliedern lockern** (`annexWithForeignSeat`): Befund — besiegte Fraktionen behielten Sektor-HQ/Behörden in Spielersektoren und waren deshalb nie
  eingliederbar („erst besiegen“), blieben aber ohne eigenen Sektor handlungsunfähig. Jetzt reicht „kein eigener Sektor“; der Sitz im fremden Sektor wird
  mit eingegliedert. Preis unverändert (20 000 + 0,5 × Baukosten der *Wirtschafts*stationen — Behörden zählen nicht, sie verlassen die Welt). Geprüft, dass
  nichts hängen bleibt: keine Heimatbasis auf entfernte Stationen, kein Krieg, keine Fahndung, kein Groll der Fraktion, Speichern/Laden bitgleich.
- **J2 Abgrund friedlich** (`playerBuildBanditSectors`): Ursache gemessen — der Spieler durfte im Banditensektor nicht bauen, weil die Beziehung zur Bande
  feindlich ist; die Sperre der Bande (Stufe 1, `Against` leer) hätte nicht verboten. Entscheidung: Bau im Sektor einer etablierten Bande trotz feindlicher
  Beziehung erlaubt (nicht im Krieg mit ihr, nicht hinter einer gegen ihn gerichteten Sperre). So kippt der Abgrund über Einfluss (Test: 16 Spielerstationen
  genügen), ohne Belagerung. Der Bot nutzt das (`BanditPeaceful`).
- **J3 Revanchekrieg** (`revengeWars`): Ursache gemessen (Spielstände Test 15/19): die Beziehungen der KI zum Spieler lagen bei 0,45…0,94; die Erklärungsschwelle
  liegt bei −0,61…−0,64, die Ansehens-Untergrenze von Welle C (−0,45) darüber — die alte Regel konnte nie greifen; viele Fraktionen hatten zudem keine
  freie Kriegskasse. Neu: Groll je an den Spieler verlorenem Sektor (im Krieg 1, friedlich über Einfluss 0,5 — Entscheidung: Einfluss zählt, aber halb,
  weil eine Übernahme durch Bauen ebenso Gebiet kostet, aber keine Gewalt war). Ab Groll 1 erklärt die Fraktion den Krieg, wenn sie zahlen (Kriegskasse aus
  `Spendable`) und kämpfen kann (Stärke ≥ Spielerstärke), nie in der Friedens-Abklingzeit, nie wenn der Spieler schon Krieg führt, höchstens alle 60 000
  Ticks je Fraktion; der Groll wird verbraucht. Anzeige: Fraktionsdetail „Groll wegen verlorener Sektoren“, Großmeldung bei der Erklärung.
- **J5 Besitzwechsel sichtbar**: Befund Test 5 Lauf B — nur 16 `StationDeparted`, weil die Stationen nicht verschwanden, sondern per Stationskauf (Welle I)
  an den Spieler gingen (300 000 → 600 000 Ticks: 58 von 64 NPC-Wirtschaftsstationen gekauft, 0 entfernt); das Bot-Protokoll schrieb `StationBought` nicht
  mit. Jetzt veröffentlicht jeder Besitzwechsel `StationOwnerChanged` (Kapitulation, Eroberung, Kauf, Eingliederung, Banditensitz, wiederverwendeter Bauplatz;
  eine Stelle `StationOwnership.Transfer`), der Bot protokolliert ihn.
- **J8 Not-Sitz** (`seatStableTicks` 12 000): kein Not-Sitz in einem Sektor, dessen Besitz in den letzten 12 000 Ticks zwischen Spieler und KI wechselte.
  Dass eine einzelne Kapitulation einen Sektor kippen kann, ist gewollt: Hauptquartier und Sektor-HQ tragen Einfluss 6 bzw. 4 — wer die Behörde nimmt,
  nimmt den Sektor.
- **J10 Überschuss**: Spielerproduzenten von Nahrung/Wasser/Wasserstoff lagen (Spielstand Test 19 B2) bei 0,6 × Lagerziel, höchstens eine über 2,4 × —
  die Bedarfsregel greift, keine Änderung. Flottenabgabe = 49–51 % des Flotten-Marktsaldos (Regel 0,5), 21–25 % des Umsatzes; keine Änderung.

## Welle K: Revanche mit Wirkung, Endspiel-Bremse, Farm-Schleife, Meldungen

Zweite Testrunde nach Welle J (fünf Spielerbot-Läufe, Tests 20–24). Regeln in `Model/EconomyRules.WelleK.cs` (Code-Vorgabe aus, Standardwelt an), Logik in
`Simulation/WelleK.cs`, Rücksetzer `WelleKTests.RevertWelleK` (zuerst in `SchutzKonvoiTests.RevertSchutz`). Punkt 1 (Banditensitz/Werke und
Piratenverstecke bleiben in Spielersektoren stehen) bleibt laut Nutzerentscheidung unverändert.

- **K1 Revanche mit Wirkung.** Befund (Test 21, Revanche-Probe alle 2 000 Ticks, 265 Proben): nie erklärt — „Frieden zu frisch“ 84, „Zu schwach“ 50
  (KI 50…300 gegen Spieler 870…1 270), „Spieler führt schon Krieg“ 47; im friedlichen Flut-Lauf kamen zwei Revanchekriege, die der Bot sofort für
  9 950/8 475 Cr Tribut beendete; der Groll einer eingegliederten Fraktion ging spurlos verloren. Neu:
  `revengeDuringPlayerWar` (ein laufender Spielerkrieg sperrt nicht mehr — Zweifrontenkrieg bis `revengeMaxPlayerWars` 2 Kriege),
  `revengeCountsAllies` (Stärke der Verbündeten zählt mit, sie treten dem Revanchekrieg bei — Beitritt ohne Kriegskasse, ruft niemanden weiter,
  Meldung `RevengeAllyJoined`), `revengeWarStrengthRatio` 1 → 0,15 (die KI erklärt auch als deutlich Schwächere — Gegendruck, kein Untergang des
  Spielers: er ist stärker), `revengeAnnexGrievance` 0,5 (jede Eingliederung gibt allen übrigen kriegsfähigen KI-Fraktionen Groll — „Angst vor der
  Supermacht“, Meldung `AnnexFearNoted`), `revengeMinTicks` 4 800 (Waffenstillstand/Frieden frühestens nach 20 Spielminuten, auch nicht mit Tribut),
  `revengeTributeFactor` 3 und `revengeTributeWalletShare` 0,02 (Tribut im Revanchekrieg dreifach, mindestens 2 % der Spielerkasse — bei 5 Mio. Cr also
  100 000 Cr statt ≈ 9 950). Gegen Dauerkriege bleiben: Groll wird mit der Erklärung verbraucht, Abklingzeit 60 000 je Fraktion, Friedens-Abklingzeit,
  höchstens eine Erklärung je Schritt. Merker „ist Revanchekrieg“ in `WelleKState` (gespeichert, gehasht nur mit Spielerpolitik). Anzeige: Grund unter
  „Frieden“/„Waffenstillstand“ in Comms, Kriegszeile in „Deine Fraktion“.
- **K2 Endspiel — Fiskalbremse der Spielerkasse** (`playerFiscalBrake`, ab 3 Mio. Cr linear bis 0 bei 10 Mio. Cr). Gemessen (Test 21, Spielstände ohne Bot
  weitergerechnet): nach dem Eingliedern aller Fraktionen wächst die Spielerkasse um ≈ 170 000–220 000 Cr/h allein aus der Vermögensabgabe der eigenen
  Stationen und den Sektorsteuern. Wie die KI-Steuerbremse: fremde Zahler zahlen gleich, der gebremste Teil verlässt die Welt; die Vermögensabgabe eigener
  Stationen wird im selben Maß gar nicht erhoben (das Geld bleibt in der Stationskasse). Zeile „Fiskalbremse …“ in „Deine Fraktion“, `EmpireBalance` und
  `PlayerStationSales` rechnen den Faktor mit. Dazu `playerStationsNoInvest`: Kassen eigener Spielerstationen sind keine Investoren des Lebenszyklus mehr —
  vorher legte die KI mit ihrem Geld Spieler-Farmbaustellen an, die kein KI-Bauschiff übernimmt und die nie verfallen (Test 24, Spielstand 800 000: vier
  hängende Baustellen in Nebelmark in 75 000 Ticks).
- **Endspiel, nicht gelöst (Empfehlung):** die KI-Händler verarmen nach dem Eingliedern (Test 21: Geld der KI-Schiffe 287 000 → 66 000 → 37 000 Cr,
  Median-Kasse 3 231 → 800 → 670 Cr, kein Händler mehr über der Kaufschwelle 4 000, Händler 61 → 41). Ursache ist nicht das Stationsgeld: ein
  Gegenversuch ohne Vermögensabgabe der Spielerstationen (Stationsgeld 0,55 → 1,8 Mio.) änderte Händlerumsatz und Pleiten nicht (80 000 Ticks: 8 vs 9
  Pleiten). Der Umsatz je Fahrt fiel von ≈ 1 000 auf ≈ 400 Cr — dünne Spannen in einer vom Spieler geschwemmten Wirtschaft (370 Spielerstationen). Ein
  Ersatz-Kauf wie `FleetSystem.BuyFromTreasury` greift nicht, weil es keine KI-Fraktionskasse mehr gibt. Offene Designfrage: Handelslizenzen/Kapital für
  freie Händler aus der Spielerkasse, Spielerpolizei-Druck oder Aufstände.
- **K4 Farm-Schleife** (`buildSkipUnprofitableType`, mindestens 2 fertige Stationen eines Typs, mehr als die Hälfte länger unrentabel → kein Neubau durch
  Lebenszyklus oder Umwidmung). Ursache (Test 24, Spielstand 800 000 weitergerechnet): die Nahrungsknappheit sprang kurz über 1,6 (Exportsenken des
  Spielers erhöhen den Nahrungs-Wunschbestand), der Lebenszyklus baute eine Farm, alle Farmen (auch die 7 des Spielers) liefen mit Verlust, nach
  40 000 Ticks folgte die Stilllegung — 200 000 Ticks: 6 KI-Farmbauten und 5 Stilllegungen vorher, 0 und 0 nachher.
- **K4 Meldungen:** Sektorwechsel mit dem Spieler (`SectorChangeText`: „… verloren an X (durch Einfluss — …)“ als große Meldung, Gewinn als Hinweis);
  Firmensitz/Büro einer KI-Firma im eigenen Gebiet aufgegeben als Hinweis; der Sammelbefehl meldet nie mehr leer („Kein Schiff greift … an: Grund“).
  Ursachen: `seat_unpaid` — die Firmenkassen laufen knapp an null (Abschöpfung ≈ Regierungsunterhalt + Aufstocken, gemessen 250 000 Ticks Test 23 ohne
  Bot), fällt der Händlerumsatz (Endspiel, s. o.), reicht es nicht mehr; `office_unwelcome` — gewollt: wird der Sektor des Gastgebers Spielergebiet, fehlt
  die Zustimmung eines fremden KI-Gastgebers (offene Frage: soll der Spieler Gastgeber sein dürfen?).
- **Kassenabgleich Test 24 (−227 000 Cr):** keine Lücke im Spiel — `ProtectionPaid` (200 Cr/Tag) fehlte im Bot-Abgleich (1 376 Takte ≈ 275 000 Cr).

Hashes (Release-Bilanz): 20 000 Ticks unverändert 468C12C868FC081D; die Bausperre ändert längere NPC-Läufe — 60 000 Ticks 23733792714435FC →
232DAC9B9C7156A6, 300 000 Ticks A10A4E9769E53522 (mit `--unprofitable off`) → 8F29BCA547A472E4; Preise im Zielbereich, Exporte bei 60 000 ±4 %, bei 300 000
Nahrung +12 %, Stilllegungen „Überzahl“ 2 → 0.

Bot-Kontrolllauf (Händler-Start, Seed 71, `--s4 --supply --evlog --richgate 1000000 --austerity 4 --nostop`, 700 000 Ticks, gleich wie Test 20):
Revanchekriege 0 → 4 (bei 115 600, 130 000, 305 400, 309 100 Ticks; der Bot konnte sie nicht sofort freikaufen — „Verhandlungen erst in …“), alle elf Sektoren
bei 396 600 Ticks (Test 20: 472 800), Kassenzuwachs zwischen 600 000 und 700 000 Ticks 2,45 → 1,67 Mio. Cr (Bremse), im Kassenabgleich unerklärt nur noch
−3 569 Cr. Die Revanche-Probe zeigt jetzt vor allem „Kein Groll (0,5)“ (ein friedlich übernommener Sektor) und „Frieden zu frisch“; „Zu schwach“ nur noch 11-mal.

## Welle L: Händlerfonds, Fiskalbremse nach dem Reichtum der KI, Revanche nur mit Flotte, Büros in Spielersektoren

Entscheidungen des Nutzers zu den offenen Fragen aus Welle K. Regeln in `Model/EconomyRules.WelleL.cs` (Code-Vorgabe aus, Standardwelt an), Logik in
`Simulation/WelleL.cs`, Comms-Aktion `Comms/OfficeExpelAction.cs`, Rücksetzer `WelleLTests.RevertWelleL` (zuerst in `SchutzKonvoiTests.RevertSchutz`).
Speichern additiv (`SaveGame.WelleL`: Fondsstand, Sperren nach dem Ausweisen; v17 bleibt), Hash nur, wenn gesetzt. Ohne Spielerreich ändert sich die
NPC-Welt nicht (Release-Bilanz 20 000 Ticks 468C12C868FC081D, 60 000 Ticks 232DAC9B9C7156A6 — beide wie Welle K).

- **L1 Händlerfonds** (`traderFund`, `traderFundMax` 500 000, `traderFundFloorShare` 0,85). Was von den Sektorsteuern fremder Zahler im Spielergebiet wegen
  des Sektorsteuer-Anteils (0,75) und der Spieler-Fiskalbremse bisher versickerte, fließt in einen Fonds (kein neues Geld: nur, was sonst die Welt
  verlassen hätte; über dem Deckel versickert es weiter). Liegt die Handels- oder Bergbaukapazität eines Kartenteils unter 85 % der Grenze, kann dort
  kein Schiff der Aufgabe kaufen und führt die Spielerfraktion den Teil (meiste Sektoren) oder kann keine KI-Fraktion zahlen, kauft der Fonds ein freies
  Ersatzschiff (gleiche Kaufwahl wie der Fraktionsnotkauf von Phase 20, Besitzer Freie Kapitäne, `NewShipStartCredits` Startkapital aus dem Fonds, Ereignis
  `TraderFundBought`); höchstens ein Kauf je Schritt, und nicht, solange ein Schiff der Aufgabe mit Startkapital untätig liegt (`CanGrow`).
  **Fehler gefunden:** ohne Fonds bezahlte den Notkauf von Phase 20 die Fraktion mit den meisten Sektoren — im Endspiel die Spielerfraktion, also die
  Spielerkasse; der gekaufte „KI-Händler“ gehörte dem Spieler und handelte auf dessen Kasse (Bot-Lauf Welle K: „Kosten fleet −81 624 Cr“, Händler 48 → 62
  bei Tick 680 000 im Weiterrechnen). Mit Fonds kauft die Spielerkasse nie mehr KI-Händler. Anzeige: Zeile „Händlerfonds: … Cr“ mit Handels- und
  Bergbaukapazität in „Deine Fraktion“.
  **Rückfall Bausatz (Abweichung):** kann keine Werft ein vollständiges Modell liefern, kauft der Fonds wie die alte Bausatz-Kopie (Phase 5c/6) das
  Einheitsmodell der Aufgabe aus einem Bausatz zur Pauschale `newShipCost` (1 500 Cr an die Werft). Grund (gemessen): im Endspiel stehen die Modulregale der
  inzwischen dem Spieler gehörenden Werften nach der Leerlauf-Regel ungenutzter Modulregale (Punkt 12) auf Sollwert 1, und je Werft fehlt ein Modul
  (Test 21 bei 1 000 000 Ticks: Reaktor Mk1 0/1 überall, Elektronik 0/10; Welle-K-Bot bei 600 000: Delta ohne Frachtmodul 100, Vesta ohne Antrieb,
  Hephaistos ohne Laser) — ohne Rückfall kaufte der volle Fonds (500 000 Cr) im Endspiel ein einziges Schiff in 200 000 Ticks.
  Gemessen (nur Kern, Spielstände weitergerechnet, ohne → mit Fonds 0,85 samt Rückfall):
  Test 21 (Spielstand 600 000, +400 000 Ticks, eine KI-Fraktion): belegte Handelskapazität bei 700 000/800 000/900 000/1 000 000 Ticks 50/41/32/40 →
  68/64/60/42 (62 Fondskäufe), KI-Handelsfahrten 25 854 → 28 514 (+10 %), Händlerumsatz 13,2 → 13,8 Mio. Cr (+4 %), Umsatz je Fahrt 512 → 483 Cr, Geld der
  KI-Schiffe am Ende 41 800 → 31 700 Cr, Händlerpleiten 41 → 71. Welle-K-Bot (Spielstand 800 000, alle Fraktionen eingegliedert, +200 000 Ticks): Händler
  am Anfang 30 → 48…53, danach wieder 33 (Fondskäufe enden, wenn die Bausätze der Werften aufgebraucht sind und ein untätiger Händler mit Startkapital den
  Zukauf sperrt), Pleiten 21 → 20. Boden 0,6 wie vorgeschlagen griff kaum (Test 21: 9 Käufe, die Kapazität fiel erst spät unter 48 Einheiten), 1,0 kaufte
  wegen der Untätigkeitssperre nicht mehr als 0,85 — darum 0,85 mit eigenem Wert. **Bewertung:** der Fonds hält die Zahl der freien Händler lange hoch,
  die zusätzlichen Schiffe finden in der vom Spieler geschwemmten Wirtschaft aber nur dünne Spannen (mehr Pleiten, Geld je Schiff sinkt) — das Endspiel-
  Spannenproblem aus Welle K löst er nicht, er verwandelt versickerndes Steuergeld in Handelsverkehr. Offen: Modulversorgung der Werften im Endspiel.
- **L2 Fiskalbremse relativ zum Reichtum der KI** (`playerFiscalRelative`, `playerFiscalRelFrom` 8, `playerFiscalRelTo` 25). Bezugswert = max(reichste
  KI-Fraktionskasse, Zielkasse der KI-Steuerbremse = Geldmenge ohne Spieler × `treasuryTargetShare` 0,4 ÷ Anzahl KI-Fraktionen); die Bremse beginnt bei
  8 × Bezug und ist voll bei 25 ×. Etablierte Banditen zählen nicht (wie bei der KI-Bremse); ohne KI-Fraktion gelten die festen Schwellen 3/10 Mio. Cr.
  Begründung der Werte (Bot-Spielstände der Tests 13/16/22/24 und Welle K, 32 Stände): reichste Kasse 4…480 000 Cr, Zielkasse 240 000…740 000 Cr —
  die Zielkasse war in allen Ständen der größere Wert (die KI-Bremse hält die Kassen darunter); 8 × ergibt Schwellen von 1,9 bis 5,9 Mio. Cr statt fest
  3 Mio.: eine reiche Wirtschaft (Test 22, Spielstand 600 000) bremst eine Spielerkasse von 6,6 Mio. nur noch auf 0,93 (fest 0,49), eine arme (Test 13,
  Spielstand 600 000) eine von 5,2 Mio. auf 0,24 (fest 0,69); bei Welle K/Test 24 (Zielkasse ≈ 500 000) liegen die Schwellen mit 4,0/12,5 Mio. nahe bei
  den festen. Die reichste Kasse dient als Kurzweg (liegt die Spielerkasse unter 8 × ihr, greift die Bremse sicher nicht — die NPC-Welt rechnet so nichts
  zusätzlich). Anzeige in „Deine Fraktion“ immer, mit Vergleichswert: „Fiskalbremse ab 4,0 Mio. Cr (8× die Zielkasse der KI (500 Tsd. Cr; reichste:
  … ), voll bei 12,5 Mio. Cr; deine Kasse … — greift nicht / n % der Abgaben …“. Was die Bremse von fremden Zahlern nicht durchlässt, nimmt jetzt der
  Händlerfonds (L1).
- **L3 Revanche nur mit Flotte** (`revengeWarStrengthRatio` 0,15 → 0,35, `revengeNeedsFleet`). Verbündete zählen weiter mit (Welle K). Neu: eine Fraktion
  erklärt nur, wenn sie mindestens ein kampffähiges Kriegs- oder Polizeischiff hat (Kampffähigkeit, Hülle ab `retreatHull` 50 %) oder an einer
  erreichbaren Werft eines aus dem verfügbaren Geld über der Kriegskasse kaufen kann (`RevengeFleet`); Grund „Keine kampffähige Flotte.“
  Bot-Läufe (Händler-Start, Seed 71, `--s4 --supply --evlog --richgate 1000000 --austerity 4 --nostop`, je 1 000 000 Ticks; Welle K gegen Welle L — L
  einmal mit Fondsboden 0,6, einmal mit der endgültigen Welt, beide ohne den Bausatz-Rückfall): Revanchekriege 4 → 3 → 3 (Welle K: 115 600, 130 000,
  305 400, 309 100; Welle L: 131 200, 211 900, 399 600), Revanche-Probe „Zu schwach“ 13 → 29 → 29, „Keine kampffähige Flotte“ 0 → 0 → 1 (die Fraktionen
  hatten bis kurz vor der Eingliederung Polizei); alle elf Sektoren bei 396 600 → 647 800 → 838 000 Ticks, eingegliedert 3 → 3 → 3, Stationen gekauft
  6 → 1 → 16. Der Weg zur Supermacht wird deutlich langsamer, weil Schwächere keine aussichtslosen Kriege mehr erklären, die der Bot gewann und mit dem
  Eingliedern beendete — gewollt laut Befund. Der Spielerbot-Pfad schwankt stark (eine einzelne Regel verschiebt Kriegszeitpunkte), die Zahlen sind
  Richtwerte.
- **L4 Büros in Spielersektoren** (`officesInPlayerSectors`, `officeExpelRelationLoss` 0,03, `officeExpelBanTicks` 48 000, `officeRentPerDay` 200).
  KI-Fraktionen und ihre Firmen gründen Büros auch in Sektoren des Spielers (gleicher Auslöser wie Punkt 9: eigene Handelsaufträge dorthin), wenn die
  Beziehung beider Richtungen mindestens `officeMinRelation` (0) ist, kein Krieg und keine Fehde mit dem Spieler läuft und keine durchgesetzte Sperre gegen
  den Gründer gilt (Stufe ≥ 4 oder ≥ 1 gegen ihn) — sonst schließt `WelleLSystem` (Politik, Intervall 100) ein bestehendes Büro („player_host“).
  **Entscheidung Einfluss:** ein fremdes Büro zählt im Spielersektor gar keinen Einfluss (nicht gedeckelt) — es soll den Besitz nie kippen; schon drei Büros
  (3 × 1,5) überträfen eine Sektorbehörde (4), und ein Deckel hätte die Lücke nur verschoben. Geht der Sektor auf anderem Weg verloren, zählt das Büro wieder.
  **Nutzen:** Platzmiete 200 Cr je Spieltag aus der Kasse des Gründers an die Spielerkasse (`OfficeRentPaid`, Einnahme „Büromiete“); kann der Gründer nicht
  zahlen, schließt das Büro („rent“, Abgang pleite). Kein Geldkreislauf: es fließt nur KI-Geld zum Spieler, nichts entsteht neu. **Ausweisen** per Comms
  (`officeexpel:<Station>`, Diplomatie-Detail der Gründerfraktion „Ausweisen – …“, zwei Tipps): Büro schließt ohne Erlös (Abgang „Verkauf“), Beziehung des
  Gründers −0,03, kein neues Büro desselben Gründers in diesem Sektor für 48 000 Ticks (sonst gründete er im nächsten Schritt neu). Meldungen bei Gründung
  und Schließung im eigenen Gebiet, Zeile „Fremde Büros in deinen Sektoren“ in „Deine Fraktion“. Bot-Läufe: Platzmiete 6 600 bzw. 11 000 Cr (33 bzw. 55
  Büro-Tage) über 1 000 000 Ticks.

Selbsttest-Stufe 184 (`SelfTest.WelleL.cs`): Gildenbüro im Spielersektor ohne Einfluss, zwei echte Tipps „Ausweisen“ → „Wirklich?“ in Comms → Diplomatie
(Büro weg, Beziehung sinkt, Sperre), echter Tipp auf den Reiter „Politik“ öffnet „Deine Fraktion“ mit Fonds-Zeile und Fiskalbremse samt Vergleichswert.

## Welle M: KI gliedert KI ein, Koalition gegen einen übermächtigen Spieler, KI-Flotte wächst mit der Spielerstärke

Nutzerfrage: KI-Fraktionen können den Spieler kaum je übertreffen — nur der Spieler gliedert ein, KI-Kassen sind durch die Fiskalbremse gedeckelt, die
Kriegsflotten fest begrenzt (2 je Krieg, höchstens 3, ein Großkampfschiff). Auftrag „1, 2 und 3 einbauen und nachher testen“. Regeln in
`Model/EconomyRules.WelleM.cs` (Code-Vorgabe aus, Standardwelt an), Logik in `Simulation/WelleM.cs`, Rücksetzer `WelleMTests.RevertWelleM` (zuerst in
`SchutzKonvoiTests.RevertSchutz`), Migrationsbasis entfernt die Schlüssel. Speichern additiv (`SaveGame.WelleM`, v17 bleibt); Hash: KI-Teil (besiegt seit,
Konkurrenz gemeldet, wer wen eingegliedert hat) immer, wenn vorhanden — Koalition nur mit Spielerpolitik. Ohne Spielerreich, Spielerkrieg und besiegte
KI-Fraktion ändert sich nichts: Release-Bilanz 20 000 Ticks 468C12C868FC081D, 60 000 Ticks 232DAC9B9C7156A6 (beide wie Welle L).

- **M1 KI gliedert KI ein** (`aiAnnex`, `aiAnnexGraceTicks` 2 400, `aiAnnexWarMemoryTicks` 60 000, `aiAnnexPriceFactor` 1). Eine KI-Fraktion (Staat/Gilde,
  keine Banditen, hält selbst einen Sektor) gliedert eine besiegte KI-Fraktion ein (gleiche Regel wie beim Spieler: kein eigener Sektor, Sitz im fremden
  Sektor erlaubt), wenn sie mit ihr im Krieg ist oder vor weniger als 60 000 Ticks war **oder** die Besiegte Stationen in ihren Sektoren hat, und die Ablöse
  (gleiche Formel wie beim Spieler: 20 000 + 0,5 × Baukosten der Wirtschaftsstationen) aus dem verfügbaren Geld zahlen kann (nie die Rücklage; Ereignis
  „annex“). Eine gemeinsame Eingliederung (`Annexation.AnnexInto`) für Spieler und KI: Wirtschaftsstationen wechseln über `StationOwnership.Transfer`
  (Ereignis), Behörden/Baustellen/Schiffe verlassen die Welt, Kriege, Bündnisse, Fehden, Schutzverträge, Großkampfaufträge und Aufträge der Fraktion enden.
  **Abweichungen für die KI (begründet):** die Stationskassen bleiben bei den Stationen (ihr Betriebskonto — es ist kein neues Geld, und auf null gesetzt
  gingen die Stationen sofort pleite; beim Spieler bleibt die Senke, weil dort die Spielerkasse einspringt), die Restkasse der Aufgelösten geht an die
  Eingliedernde (Ereignis „annex_treasury“ statt zu verschwinden), Firmen als Mitglieder treten ihr bei (beim Spieler werden sie frei), und es gibt keinen
  Groll (`RevengeK.OnAnnexed` nur für Spieler-Eingliederungen).
  **Konkurrenz Spieler/KI:** die KI gliedert erst nach 2 400 Ticks Besiegtsein ein; beim Beginn der Frist meldet `AnnexRivalNoted` „… gliedert sie in m:ss
  ein, wenn du nicht zuvorkommst“, dieselbe Zeile steht in der Vorschau der Comms-Aktion „Eingliedern“. Wer zuerst eingliedert, löst die Fraktion auf —
  danach ist sie für beide keine KI-Fraktion mehr, eine zweite Eingliederung ist unmöglich (keine Doppelbuchung). Unter mehreren Bewerbern gewinnt die KI im
  Krieg mit der Besiegten, dann die mit den meisten Stationen der Besiegten in eigenen Sektoren, dann das meiste verfügbare Geld, dann die kleinste Id; höchstens
  eine Eingliederung je Schritt, kein Zufall. Anzeige: Meldung `FactionAnnexedByAi` (große Meldung, wenn die Eingliedernde dich bekriegt oder zur Koalition
  gehört, sonst Hinweis), Fraktionsdetail „eingegliedert von …“ / „hat eingegliedert: …“ / „besiegt · Achtung …“.
  **Nebenbefund behoben:** `Actor.IsNpcFaction` zählte eine aufgelöste Fraktion weiter als KI-Fraktion (Söldneranbieter, Kleinstationen,
  Handlungsfähigkeitsprüfung — seit Welle I); jetzt wie `Universe.IsNpcFaction`.
- **M2 Koalition gegen einen übermächtigen Spieler** (`coalition`, `coalitionFormShare` 0,4, `coalitionBreakShare` 0,3, `coalitionMinSectors` 3,
  `coalitionMinMembers` 2, `coalitionCooldownTicks` 24 000, `coalitionRelationLoss` 0,1, `coalitionDeclareDelayTicks` 2 400,
  `coalitionWarCooldownTicks` 40 000, `coalitionStrengthRatio` 0,6, `coalitionMinWarTicks` 4 800, `coalitionMaxPlayerWars` 3).
  **Maß (Entscheidung):** Anteil der Spielerfraktion an den Sektoren, die Fraktionen gehören (Spieler + KI-Staaten/-Gilden; herrenlose und Banditensektoren
  zählen nicht). Begründung: Sektoren sind genau das, was die KI an den Spieler verliert und was Steuern, Einfluss und Sperren trägt; die Kriegsstärke
  schwankt mit Kasse und Verlusten (Welle A deckelt das Kriegsgeld), Reichtum bremst schon die Fiskalbremse. **Hysterese:** ab 40 % (in der Standardwelt
  4 von 10 gezählten Sektoren) und mindestens 3 eigenen Sektoren entsteht die Koalition, unter 30 % zerfällt sie; danach 24 000 Ticks Pause.
  Mitglieder: kriegsfähige KI-Staaten/-Gilden, keine Banditen, nicht mit dem Spieler verbündet, nicht im Krieg mit einem früheren Mitglied (Id-Reihenfolge;
  wer später frei wird, tritt bei). Die Koalition schließt echte Bündnisse zwischen allen Mitgliedern **ohne Beziehungs- und Anzahlschwelle**; das
  Bündnissystem löst sie nicht wegen schlechter Beziehung auf, Mitglieder bekriegen sich nicht („Koalitionspartner.“), der Spieler kann einem Mitglied kein
  Bündnis vorschlagen. Beim Beitritt sinkt die Beziehung jedes Mitglieds zum Spieler einmalig um 0,1, nie unter die Ansehens-Untergrenze (−0,45).
  **Folgen:** frühestens 2 400 Ticks nach der Gründung (danach höchstens alle 40 000 Ticks) erklärt das stärkste Mitglied mit Kriegskasse und kampffähiger
  Flotte (`RevengeFleet`) gemeinsam den Krieg, wenn die summierte Kriegsstärke aller Mitglieder mindestens 0,6 × die Spielerstärke ist; kämpft ein
  Mitglied gegen den Spieler (gemeinsame Erklärung, Revanche, Erklärung des Spielers), treten die übrigen sofort bei (Beitritt ohne Kriegskasse, aber nur
  über der Rücklage, Friedens-Abklingzeit mit dem Spieler beachtet, höchstens 3 Spielerkriege zugleich). Erklärt der Spieler einem Mitglied den Krieg,
  greift zusätzlich der Beistandspakt der Bündnisse (Runde 45). Koalitionskriege lassen sich erst nach 4 800 Ticks verhandeln („Koalitionskrieg —
  Verhandlungen erst in m:ss möglich.“) — auch der Beitritt eines Mitglieds über den Beistandspakt, wenn der Spieler ein anderes Mitglied angreift
  (Befund Bot-Kontrolllauf: der Bot schloss mit dem beigetretenen Mitglied im selben Tick Frieden; `CoalitionRules.NoteAllianceJoin`); der Angegriffene selbst
  bleibt verhandelbar (der Spieler hat angefangen). **Kein Dauerkrieg:** Abklingzeit der gemeinsamen Erklärung, Friedens-Abklingzeit je Paar, Kriegsmüdigkeit und
  -pleite beenden Kriege wie bisher, unter 30 % zerfällt die Koalition (laufende Kriege enden dann nach den üblichen Regeln, neue Beitritte gibt es nicht).
  **Anzeige:** große Meldung beim Entstehen („Koalition gegen dich: … verbünden sich — du hältst 50 % der Sektoren (unter 30 % zerfällt sie).“), bei der
  gemeinsamen Erklärung und jedem Beitritt; Comms → Diplomatie: Zeile „Koalition“ im Detail, „· Koalition gegen dich“ in der Fraktionszeile;
  Fraktionsdetail: Koalitionszeile; „Deine Fraktion“: Sektoranteil mit beiden Schwellen bzw. die Koalition.
- **M3 KI-Flotte wächst mit der Spielerstärke** (`aiFleetScaling`, `aiFleetStrengthPerWarship` 150, `aiFleetMaxWarships` 8,
  `aiFleetStrengthPerCapital` 500, `aiFleetMaxCapital` 3, `aiFleetCapitalCooldownTicks` 20 000). Nur für KI-Fraktionen im Krieg mit dem Spieler oder in der
  Koalition: zusätzliche Kriegsschiffe = ⌊Spielerstärke ÷ 150⌋ (Soll = min(3 + extra, 2 × Kriege + extra), höchstens 8), Großkampfschiffe 1 + ⌊Stärke ÷ 500⌋
  (höchstens 3, Abklingzeit zwischen Aufträgen 20 000 statt 60 000). Spielerstärke = `Wars.Strength` (Kampfstärke der bewaffneten Spielerschiffe +
  gedeckeltes Kriegsgeld). Gekauft wird weiter nur aus dem verfügbaren Geld über der Rücklage; KI-KI-Kriege bleiben unverändert.
- **Befund und Fehlerbehebung (Koalitionslauf):** ein KI-Kriegsschiff knapp unter der Rückzugsschwelle (Bomber 37/110 Hülle, Raketen leer) begann im
  Belagerungsbefehl (`AssaultExecutor`) jeden Tick eine neue Belagerung, aus der die Belagerungstaktik es sofort fliehen ließ — 25 070 Belagerungen in
  25 000 Ticks; die Marine sah das Schiff wegen der Reihenfolge der Systeme (Befehle → Sicherheit → Gefecht) nie ungebunden und schickte es nie heim. Jetzt
  endet der Belagerungsbefehl eines Kriegsschiffs, das zur Versorgung muss (`NavySystem.NeedsBase`), die Marine gibt den Heimweg. Der Fehler bestand schon
  vor Welle M (jeder lange Krieg); er ändert KI-KI-Kriegsläufe (Kriegslauf 200 000 Ticks: Hash 9651417260BACBDD → 54403B73824A1E79), nicht die Standardwelt.
- **Gemessen** (Release-Bilanz, Testtreiber `--conquer A:B@tick` = alle Stationen von B in B-Sektoren gehen an A, `--playersectors N@tick` = Spielerfraktion
  bekommt N Sektoren über Sektor-Behörden und 5 Mio. Cr; neue Zeilen „Welle M“ und „Belagerungen je Ziel“, Gefechte je Anlass):
  - Standardwelt 20 000 / 60 000 Ticks: Hashes unverändert (468C12C868FC081D / 232DAC9B9C7156A6), keine Eingliederung, keine Koalition.
  - KI-Krieg Gilde→Union (`--treasury 1:2000000@3980,2:2000000@3980 --aiwar 2:1@4000`, 200 000 Ticks): mit und ohne Welle M bitgleich (54403B73824A1E79) —
    niemand verliert alle Sektoren; alle Fraktionen handlungsfähig, Preise im Zielbereich.
  - KI-Eingliederung (`--treasury 1:2000000@3980,3:600000@3980 --aiwar 1:3@4000 --conquer 1:3@8000`, 200 000 Ticks): Handelsbund Pyrrha ist ab Tick 8 000
    besiegt, Tributfrieden bei 10 000, Föderation Nyxar gliedert bei 10 400 ein (24 000 Cr, 1 Wirtschaftsstation, 9 Schiffe verlassen die Welt; Konkurrenz
    1× gemeldet). Ohne Welle M bleibt Pyrrha bis zum Ende als nicht handlungsfähiger Rumpf stehen („kein Hauptquartier/Sitz“ 100 % der Messpunkte); mit
    Welle M sind alle verbliebenen Fraktionen 100 % handlungsfähig, Preise im Zielbereich (Hash F9E4643048AA3153 statt 56E929AF14239595).
  - Koalition (`--playersectors 5@4000 --playerwarmoney off`, Spielerstärke ≈ 250, 200 000 Ticks): Koalition aus allen drei KI-Fraktionen bei Tick 4 000
    (Anteil 50 %), gemeinsame Erklärungen bei 6 400, 47 400 und 85 900 (Stärke 174 bzw. 161 gegen 252/224; dazwischen Abklingzeit), 2 Beitritte; 7
    Spielerbehörden kapitulieren, der Spieler hält am Ende trotzdem 5 von 10 (die Koalition bleibt). Kriegsschiffe höchstens 3/4/3 je Fraktion (ohne Welle M
    wäre bei einem Krieg das Soll 2); Belagerungen 126 (vor der Fehlerbehebung 25 512). Rücklage unterschritten (Anteil der Messpunkte) Nyxar 22,2 %,
    Quillon 1,8 %, Pyrrha 15,9 % — ohne Welle M (gleiches Spielerreich, kein Krieg) 21,6 / 0 / 5 %, ein Spielerkrieg ohne Koalition
    (`--playerwar 2@6400 --wellem off`, 60 000 Ticks) 4,4 / 0 / 39,1 %: Kriegskosten im üblichen Rahmen, alle Fraktionen am Ende handlungsfähig, Preise im
    Zielbereich.
  - Flottenwachstum (`--treasury 1001:20000000@4100 --playerwar 2@8000`, Spielerstärke ≈ 1 000, 60 000 Ticks, gemessen vor der Fehlerbehebung): Kriegsschiffe höchstens 4 (Nyxar) bzw. 6
    (Quillon) statt 3 ohne Welle M; der Krieg endet früher (Müdigkeit bei 22 700 statt 34 400 — mehr Verluste beiderseits). Ein so reicher Spieler wird von
    der Koalition nicht angegriffen (Stärke 180 gegen 1 000 < 0,6): die Koalition entsteht, erklärt aber erst, wenn sie stark genug ist; greift der Spieler
    an, treten die Mitglieder über den Beistandspakt bei.
- **Bot-Kontrolllauf** (Händlerstart, Seed 71, Welle-L-Spielstand 400 000 mit `--wellem`, +120 000 Ticks, `--s4 --supply --evlog --richgate 1000000
  --austerity 4 --nostop`): der Spieler hält 8 von 11 gezählten Sektoren (73 %) — die Koalition (Hegemonie Jessar + Gilde Delmor) entsteht beim Laden;
  gemeinsame Erklärungen bei 442 400 (Stärke 490 gegen 430) und 482 400 (494 gegen 711), dazwischen Kriege des Bots gegen Jessar mit Beistand Delmors
  (10 211 Ticks statt des Sofortfriedens vor der Korrektur); Kriegsschiffe der KI höchstens 6 (Jessar) bzw. 8 (Delmor, mit Großkampfschiff) statt 3; der
  Spieler hält am Ende weiter 8 Sektoren; keine Ausnahme, Kassenabgleich bis auf 1 400 Cr erklärt; keine KI-Eingliederung (keine Restfraktion im Lauf).
- **Offen:** die Koalition greift einen Spieler, dessen Stärke vor allem aus Geld besteht, kaum an (Welle A deckelt das Kriegsgeld auf 200 000 Cr = 10
  Stärke — in der Standardwelt zählt also vor allem die Flotte); KI-Eingliederung braucht eine vollständig besiegte Fraktion, was in KI-KI-Kriegen ohne
  Testtreiber selten geschieht (Kriege enden meist mit Tribut). Bot-Kontrolllauf siehe unten; die großen Bot-Läufe macht eine eigene Testrunde.

Selbsttest-Stufe 185 (`SelfTest.WelleM.cs`): KI gliedert eine besiegte Fraktion ein (Meldung), Spielerreich mit echten Sektor-Behörden → Koalition (große
Meldung), echte Tipps Comms → „Diplomatie“ (Zeile „Koalition“ im Detail eines Mitglieds) und „Politik“ (Koalitionszeile in „Deine Fraktion“). ui-check:
Zustände `kz-comms-koalition`, `kz-meinefraktion-koalition`, `kz-fraktionsdetail-koalition`. Bot: `--wellem` setzt die Welle-M-Regeln auf ältere
Spielstände, Ausgabe `koalition.csv` (alle 2 000 Ticks: Anteil, Mitglieder, Spieler- und Koalitionskriege, Stärken, Kriegs-/Großkampfschiffe je Fraktion mit
Obergrenze) und `koalition.txt`; bei einer Konkurrenz um eine Restfraktion gliedert der Bot schon ab 20 000 Cr Rücklage ein.

## Welle N: Fehlerbehebungen und Endspiel nach den Spieltests 30–34

Auftrag nach fünf Spieltests (Ordner test30–test34); der Nutzer hat alle Punkte freigegeben. Regeln in `Model/EconomyRules.WelleN.cs` (Code-Vorgabe aus,
Standardwelt an), Logik in `Simulation/WelleN.cs`, Rücksetzer `WelleNTests.RevertWelleN` (zuerst in `SchutzKonvoiTests.RevertSchutz`), Migrationsbasis
entfernt die Schlüssel. Speichern additiv (`SaveGame.WelleN`, v17 bleibt); Hash: KI-Teil (seit wann eine eingliedernde KI auftrat, seit wann ein Kartenteil
ohne Werft ist) immer, wenn vorhanden — Spieler-Teil (Sieg des Spielers, Koalitionsmerker, Fiskalschwellen) nur mit Spielerpolitik. Ohne Spielerreich,
Spielerkrieg und eingegliederte Fraktionen ändert sich nichts: Release-Bilanz 20 000 Ticks 468C12C868FC081D, 60 000 Ticks 232DAC9B9C7156A6 (wie Welle M);
der KI-KI-Kriegslauf (`--treasury 1:2000000@3980,2:2000000@3980 --aiwar 2:1@4000`, 60 000 Ticks) ist mit und ohne Welle N bitgleich (2EA6A3370A03B8D3).

**Fehler (A):**
- **A1 Belagerungsschleife durch Wachen** (`guardsSideAware`, Begründung in docs/KAMPF.md „Welle N“).
- **A2 Revanche doppelt** (`revengeChecksWar`): `RevengeWar.Issue` prüfte nicht, ob die Fraktion schon mit dem Spieler im Krieg ist — `Wars.Declare` gab den
  laufenden Krieg zurück, der Groll wurde verbraucht, die Meldung war falsch. Jetzt „Schon im Krieg mit dir.“, der Groll bleibt.
- **A3 Sektor-Flackern** (`playerSectorHoldTicks` 4 800, `playerSectorHoldMargin` 0,1). Befund Test 30 (Borealis 4 Wechsel in 2 700 Ticks): Kapitulationen
  im Krieg und das ruhende Sektor-HQ des Spielers (Sparkurs) gaben den Sektor hin und her. Nach einem Wechsel zwischen Spieler und KI wechselt der Sektor
  4 800 Ticks lang über den Einfluss nur zurück, wenn der Besitzer gar keinen Einfluss mehr hat; danach braucht der Herausforderer zusätzlich 0,1 Vorsprung.
  Nur Paare mit dem Spieler; KI-KI unverändert.
- **A5 Spielersektor** (`playerSectorFollowsShip`): Test 31 (Seed 182) — das angedockte aktive Schiff flog mit Wachbefehl nach Sektor 5, `PlayerSector`
  blieb 2. Ein System im Befehlsmodul setzt den Sektor der Person auf den des aktiven Schiffs, solange sie an Bord ist (im Befehlsstand mit laufender Reise
  führt weiter die Ansicht nach).
- **A6 Konkurrenzsperre bei guter Beziehung** (`playerContestLockMaxRelation` 0,25). Ursache (Test 34: Grenn sperrt Gamma Stufe 1 bei Beziehung 0,41,
  Grund „relation“, 275 000 Ticks kein Bau): die Sperre stammte aus der Konkurrenzregel von Welle B (vom Spieler umkämpfter Sektor → mindestens Stufe 1),
  nicht aus der Beziehung; `Decide` beschriftete jede Sperre ohne Deckelung als „relation“, und `PlayerBuilding.ForeignIssue` verbot jeden Bau. Jetzt: die
  Konkurrenzsperre gilt nur bei einer Beziehung unter 0,25, heißt „player_contest“, und eine reine Konkurrenzsperre hält den Spieler nicht vom Bauen in einem
  Sektor ab, in dem er schon eine Station oder Baustelle hat (das Durchgangsrecht von Welle H gilt dort ohnehin).

**Entwurf (B):**
- **B1 Koalition braucht Spielerwachstum** (`coalitionNeedsGrowth`, `coalitionStaleWars` 2). Befund Test 33a: 17 Erklärungen gegen einen Spieler, der bei
  4–5 Sektoren stehen blieb. Die Koalition erklärt nur noch, wenn der Spieler seit der letzten gemeinsamen Erklärung mehr Sektoren oder einen höheren Anteil
  hat; endet ein Koalitionskrieg (gemeinsam erklärt oder durch Beitritt) zweimal, ohne dass der Spieler größer ist als bei seinem Beginn, zerfällt sie
  (Grund „stale“, danach die gewöhnliche Abklingzeit).
- **B2 Vorrang des Siegers** (`playerAnnexPriority`, `playerAnnexPriorityTicks` 2 400). Befund Test 31: „gliedert sie in 8:45 ein“ — die KI-Frist zählte ab
  dem Besiegtsein, eine erst später zahlungsfähige KI gliederte ohne volle Vorwarnung ein. Jetzt beginnt die KI-Frist, wenn eine eingliedernde KI-Fraktion
  auftritt; hat der Spieler die Fraktion selbst besiegt (Krieg mit ihm beim Besiegtsein, oder er nahm ihr kurz zuvor einen Sektor), läuft zuerst sein Fenster
  von 2 400 Ticks, dann die Frist (zusammen 20 min). Die Meldung `AnnexRivalNoted` ist jetzt eine große Meldung mit Restzeit („Vorrang für dich als Sieger
  eingerechnet“).
- **B3 Endspiel-Wirtschaft.** Befund Test 31 (Seed 182): nach der letzten Eingliederung KI-Händler 64 → 5, 72 Pleiten, Median-Kasse der Spielerstationen
  9 Cr bei 8,7 Mio. in der Spielerkasse, eine Werft ohne Bausätze und Module. (a) **Werft-Rettung** (`yardRescue`, `yardRescueTicks` 2 400,
  `yardRescueCashShare` 0,5): fehlt einem Kartenteil mit mindestens 3 Wirtschaftsstationen 2 400 Ticks lang eine funktionsfähige Werft (Schiffshändler mit
  Bausatz-Rezept; Spielerwerften zählen), entsteht eine fertige Werft (wie der Direktbau, ohne Bauschiff), bezahlt vom Händlerfonds samt halbem
  Betriebskapital als Startkasse (Besitzer Freie Kapitäne), sonst von einem Investor der Ziehung; kein neues Geld. (b) **Fondskauf an Spielerwerften**
  (`traderFundPlayerYards`): der Rückfallkauf des Fonds aus einem Bausatz zahlt an einer Spielerwerft den Materialwert (Bausatz zum Marktpreis samt Montage)
  statt der Pauschale. (c) **Betriebsgeld** (`playerStationOperating`, Anteil 0,5, höchstens 1 500 Cr je Station und Tag): eigene Wirtschaftsstationen mit
  Rezept (auch Werften, deren Bausatz-Zutaten Welle D nicht deckt) bekommen aus der Spielerkasse Geld bis zum halben Betriebskapital, nie unter den Vorrat der Behörden (Welle C); Umbuchung `StationCashMoved`,
  Zeile in „Deine Fraktion“. Kein Kreislauf: eigene Stationen geben nur Geld **über** dem Betriebskapital an den Spieler ab (Welle F).
  **Gemessen** (Bilanz, Testtreiber `--annexall 20000`: der Spieler gliedert bei Tick 20 000 alle drei KI-Fraktionen ein, 70 Stationen, 9 Sektoren; 300 000
  Ticks danach; `--endgame off` = B3 aus): Handelsfahrten je 20 000 Ticks 2 760–3 590 (aus: 1 370–3 000), Händler-/Schürferpleiten 3/0 (aus: 23/4),
  Median-Kasse der Spielerstationen 4 800–13 000 Cr (aus: 190–6 200), Betriebsgeld ≈ 55 000–105 000 Cr je 20 000 Ticks nach dem Anlauf (≈ 3–5 Cr/Tick).
  Mit `--killyards 20000` (alle Werften weg): mit B3 entsteht nach 2 400 Ticks eine Werft aus dem Fonds, Handelskapazität 80,5/80 bis zum Ende; ohne B3
  keine Werft, Kapazität 80,5 → 68,7, 8 Händlerpleiten. Preise überall im Zielbereich.
- **B4 Fiskalbremse ohne KI-Gegner** (`playerFiscalSmooth`, `playerFiscalFollowPerDay` 0,1). Befund Test 34: die Schwelle sprang mit nur einer reichen
  KI-Fraktion auf 17,6 Mio. (Zielkasse = Geld ÷ Zahl der Fraktionen), ohne KI fiel sie auf feste 3/10 Mio. zurück. Jetzt werden die relativen Schwellen
  mitgeführt, sobald dem Spieler ein Sektor gehört: sie folgen dem Bezugswert höchstens 10 % je Spieltag in jede Richtung (eine Eingliederung lässt sie nicht
  springen) und bleiben ohne KI-Fraktion stehen. Anzeige „geglättet …“ bzw. „eingefroren — keine KI-Fraktion mehr“. Entscheidung gegen einen reinen
  Durchschnitt: der Durchschnitt fällt beim Eingliedern genauso sprunghaft.

**Bot** (`tools/SpaceSim.PlayerBot`): Bot-Commits der Tests 31–34 übernommen; die drei HQ-Korrekturen zu einer Lösung zusammengeführt (Hq() blockiert nie,
gescheiterte Sektoren 20 000 Ticks meiden, freien Platz im Sektor suchen, verlorenes eigenes HQ nicht als erobert umwidmen); `--noflood` baut im
Herrschaftspfad höchstens eine Station je Bedarf (eine offene Baustelle, höchstens `--persector` eigene je Sektor, danach Behörde); `--wellen` übernimmt die
Welle-N-Regeln der Welt-Datei in ältere Spielstände; `koalition.csv` zeigt die Großkampfschiffe ehrlich (`CapitalDisplay`). Bilanz-Werkzeug: `--wellen off`,
`--endgame off`, Testtreiber `--annexall T`, `--killyards T`, Messreihe „Welle N Endspiel“.

## Welle O: Anschluss per Vertrag, Wirtschaftseinfluss, Strafexpedition, Endspiel-Wirtschaft, Geldsenken (Spieltests 41–50)

Auftrag nach zehn Spieltests (Ordner test41–test50; 11/11 dreimal erreicht); der Nutzer hat alle Punkte freigegeben. Regeln in
`Model/EconomyRules.WelleO.cs` (Code-Vorgabe aus, Standardwelt an), Logik in `Simulation/WelleO.cs`, Comms-Aktionen in `Comms/WelleOActions.cs`
(„treaty“, „prestige“, „research“, „stationup“, angehängt nach „officeexpel“), Rücksetzer `WelleOTests.RevertWelleO` (zuerst in
`SchutzKonvoiTests.RevertSchutz`), Migrationsbasis entfernt die Schlüssel. Speichern additiv (`SaveGame.WelleO`: Prestigestufen je Sektor, Ausbaustufen je
Station, Tageszähler des Händlerzuschusses; v17 bleibt), gehasht sobald gesetzt (alles wirkt auf die Welt) — ohne Spieleraktion bleibt der Zustand leer.

**Hashes (Release-Bilanz):** 20 000 Ticks unverändert 468C12C868FC081D. 60 000 Ticks 232DAC9B9C7156A6 → B6421098D492136E, KI-KI-Kriegslauf
2EA6A3370A03B8D3 → 9D7AEC30D68B312C — allein durch B3b (Untergrenze der Bauschiff-Regale; mit `--o3b off` beide Hashes wie vorher). Die Untergrenze wirkt
auch in der NPC-Welt, sobald ein Regal 20 000 Ticks unbewegt war; Preise im Zielbereich, Verlustquote 0,28 → 0,30 %, Exporte Nahrung/Konsumgüter/Luxus
71 001/11 373/3 024 → 70 818/11 529/3 016 (60 000 Ticks), Kriegslauf unverändert bis auf 1 Cr Erlös.

**Fehler (A):**
- **A1 Koalition: geerbter Wachstumszähler** (`coalitionGrowthPerCoalition`). Befund: „Die Koalition zerfällt (2 Koalitionskriege nicht gewachsen)“ nach dem
  ersten Krieg einer neuen Koalition — `WelleNState.StaleWars` stammte aus einer früheren Koalition (ein Krieg, der erst nach dem Zerfall durch den
  Sektoranteil endete, zählte noch weiter). Jetzt setzt die Bildung einer Koalition Zähler und Bezugsgrößen zurück, und ein Krieg, der nach dem Zerfall endet,
  zählt für keine Koalition. Test mit Gegenprobe (Regel aus: Altfehler „stale“).
- **A2 Bot**: Tester-Commits übernommen (Feldzug-Zustand ohne HQ nach 20 000 Ticks zurücksetzen, `--seccap N`, `--opexp/--noop`), Bot baut ohne Warnungen;
  `--welleo` überträgt die Welle-O-Regeln auf alte Spielstände; Bauschiffkauf sucht die nächste Werft, die liefern kann, und nennt das fehlende Teil.

**Entwurf (B):**
- **B1 Anschluss per Vertrag** (`annexTreaty`, `treatyMaxSectors` 2, `treatyMinRelation` 0,5, `treatyStrengthRatio` 3, `treatyGovernmentShare` 1,
  `treatyGrievanceShare` 0,5; `TreatyAnnex`, Comms „treaty:<F>“). Eine KI-Staats-/Gildenfraktion mit höchstens zwei Sektoren, Beziehung ≥ 0,5 in beide
  Richtungen und Spielerstärke ≥ 3 × ihre (`Wars.Strength`) schließt sich an, auch wenn sie Sektoren hält. Nicht im Krieg, nicht in der Koalition, nicht mit
  einer stärkeren Fraktion verbündet. Dieselbe Eingliederung wie bei Besiegten (`Annexation.AnnexInto`, neuer Schalter `keepGovernment`): ihre Behörden in
  ihren eigenen Sektoren (Hauptquartier, Sektor-HQ, Polizeiwache, Forschung, Kleinstationen) bleiben stehen und gehören dem Spieler (Unterhalt nach
  Spielerregeln), so werden ihre Sektoren seine; ein zweites Hauptquartier wird zur Sektor-Behörde. Büros und Firmensitze anderswo, Baustellen und Schiffe
  verlassen die Welt wie bisher. Ablöse = Eingliederungsformel + Baukosten der Regierungsstationen × 1 + Fraktionskasse (Senke; Selbsttest: 174 061 Cr für
  den Montanbund-Nachfolger mit 17 Stationen). Groll der übrigen Fraktionen halb so groß wie bei einer Eingliederung: der Anschluss ist freiwillig, verschiebt
  aber Macht. Comms → Diplomatie: Knopf „Anschluss per Vertrag“ (zwei Tipps) mit Vorschau bzw. Grund.
- **B2 Wirtschaftseinfluss** (`playerEconomyInfluenceFactor` 1,5; `EconomyInfluence`): hat der Spieler in einem KI-Sektor mehr fertige Wirtschaftsstationen
  als der Besitzer, zählt jede seiner Wirtschaftsstationen 1,5-fach; die Welle-B-Flutbremse je Typ wirkt danach unverändert. NPC-Welt unberührt (nur
  Spielerstationen). Bot-Messung (Spielstand Test 47 bei 400 000 Ticks, `--dominion --peaceextras --noflood --persector 8`, bis 600 000 Ticks, mit/ohne
  `--welleo`): in beiden Läufen bleibt es bei einem Sektor — mit acht eigenen Wirtschaftsstationen je KI-Sektor hat der Spieler nirgends mehr als der
  Besitzer (12–16), und gegen Hauptquartier/Sektor-HQ reicht der Faktor allein nicht; einzig Abgrund wurde mit B2 umkämpft (Spieleranteil über 30 %). Der
  Vertragsanschluss (B1) wäre bei den Beziehungen dieses Laufs (0,53–0,77) möglich, scheitert aber an der Stärke: der friedliche Bot hat keine Kampfschiffe.
  Offen: der friedliche Weg braucht weiter eine Flotte oder viel mehr Stationen.
- **B3a Strafexpedition** (`banditPunitiveExpedition`; `BanditPunitive`). Befund: es blockierte keine harte Sperre — die Bot-Kampagne konnte schießen —,
  aber jeder Angriff außerhalb eines Kriegs war „assault_station“ bei den Banditen (Fahndung, Ansehensverlust), und einen Krieg gegen Gesetzlose gibt es
  nicht (Kriegsparteien sind nur Staaten und Gilden). Jetzt: erhebt die etablierte Banditenfraktion Zoll oder eine Sperre (in Abgrund stets Zoll Stufe 1),
  ist ein Angriff auf ihre Stationen und Schiffe kein Verbrechen (`Wanted.ReportAssault` meldet nichts). Kapitulation weiter nie (Welle G: der Sitz fällt);
  der Angriffshinweis nennt die Strafexpedition.
- **B3b Bauschiff-Teile an Werften** (`yardKeepConstructionKeys` reactor_mk1, chem_engine_m, construction_rig_s, cargo_universal_100, cargo_universal_60;
  `yardKeepConstructionTarget` 2; `YardKeep`). Befund in den Spielständen der Tests 41/44/50: „Universalfrachtraum 100“ an Werft Delta leer bei Ziel 1 —
  der Leerlauf-Rabatt (Punkt 12) hatte die Ziele der Bauschiff-Teile von 6/2/5 auf 1 gesenkt, ein Kauf leerte das Regal. Jetzt bleibt das Ziel mindestens beim
  Typziel (mindestens 2).
- **B4a Händlerzuschuss** (`traderFundGrants`, `traderGrantMedian` 1 500, `traderGrantPerDay` 20 000; `EndgameEconomy.Grants`, Ereignis `TraderGrantPaid`):
  liegt der Median der Kassen freier KI-Händler unter 1 500 Cr, füllt der Händlerfonds die ärmsten bis `NewShipStartCredits` auf — höchstens 20 000 Cr je
  Spieltag, nur Fondsgeld (kein neues Geld). **B4b Endspiel-Werften** (`endgameYardModuleTarget` 2): gehört eine Werft dem Spieler oder gibt es keine
  KI-Staats-/Gildenfraktion mehr, steigen ihre Modulregalziele auf mindestens 2 (Leerlauf-Untergrenze ebenso). Messung `--annexall 20000`, 300 000 Ticks
  (`--o4 off` = B4 aus): Pleiten 5 → 4, Zuschüsse 338 (114 000 Cr), Median freier Händlerkassen 1 669–3 598 Cr (aus: 1 675–3 598), Werft-Modulregale leer
  0–5/184 in beiden Läufen (der Treiber erzeugt die leeren Regale der Bot-Spiele nicht). Spielstände (20 000 Ticks ohne Bot, `--welleo`): Test 50
  Spielerwerften leer 4 → 0 Regale, Ø Ziel 1,29 → 2,10, Median freier Händler 1 521 → 1 687 Cr; Test 41 Median 1 866 → 2 005 Cr.
- **B5 Geldsenken fürs Endspiel** (Fiskalbremse unverändert):
  - **a Prestigebauten** (`prestigeCosts` 250 000/750 000/2 000 000, `prestigeInfluence` 1, `prestigeSecurity` 0,3, `prestigeHoldMargin` 0,05; `Prestige`,
    Comms „prestige:<Sektor>“): Denkmal → Kulturzentrum → Ruhmeshalle als Ausbau der eigenen Sektorbehörde — kein eigener Stationstyp, eine Stufe je Sektor
    statt beliebig vieler Stationen, so wird die Flutbremse nicht umgangen. Je Stufe Einfluss +1 für den Spieler, Grundschutz +0,3 (Bedrohung sinkt über die
    Lagekarte), Haltevorsprung +5 %; ohne bezahlte eigene Behörde ruht die Wirkung. „Deine Fraktion“ → Sektorpolitik: „Denkmal errichten“ (zwei Tipps).
  - **b Forschung für Geld** (`researchBuyFactor` 3, `researchBuyPoints` 500; `ResearchPurchase`, Comms „research:<Projekt>“): die Spielerfraktion forscht
    sonst nur mit eigenen Forschungsstationen (ihr Tech-Stand gilt an ihren Werften, Modulwerken und im Baukatalog). Gekauft werden 500 Punkte für ein
    verfügbares Projekt zu 20 × 3 = 60 Cr je Punkt (30 000 Cr je Kauf; weniger, wenn das Projekt fertig wird). Nur die eigene Fraktion.
  - **c Stationsausbau** (`stationUpgradeCosts` 0,5/1/2 × Baukosten, `stationUpgradeProduction` 0,25; `StationUpgrades`, Comms „stationup:<Station>“):
    eigene Wirtschaftsstationen mit Produktion bekommen bis zu drei Stufen, je Stufe +25 % Zutaten und Ausstoß je Zyklus (wie der Verschleißfaktor). Keine
    Gelderzeugung: die Grundeinnahme bleibt durch `PlayerBuilding.IncomePerTick` gedeckelt, mehr Ware heißt nur mehr Handel; wirkt nur, solange die Station
    dem Spieler gehört. Besitz → Stationen: Knopf „Ausbau“ je Zeile.

**Bilanz-Werkzeug:** `--welleo off`, `--o4 off`, `--o3b off`; die Messreihe „Welle N Endspiel“ nennt zusätzlich den Median freier Händlerkassen, Zuschüsse und
leere Werft-Modulregale; `--probe werft` prüft auch das Bauschiff. Selbsttest-Stufe 187 (`SelfTest.WelleO.cs`): echte Tipps auf „Ausbau“, „Denkmal
errichten“ → „Wirklich?“ und „Anschluss per Vertrag“ → „Wirklich?“ (Vorschau geprüft).

## Welle P: Vertrag erreichbar, Wirtschaftseinfluss ohne Flut, Händlerzuschuss, Behörden bleiben, Ausbau, Koalitionszerfall (Spieltests 51–56)

Auftrag nach sechs Spieltests (Ordner test51–test56; alle erreichten und hielten 11/11); der Nutzer hat alle Punkte freigegeben. Regeln in
`Model/EconomyRules.WelleP.cs` (Code-Vorgabe aus = Welle O, Standardwelt an), Logik in `Simulation/WelleP.cs` (`TreatyP`, `EconomyInfluenceP`,
`PlayerContestP`, `TraderGrantP`, `AnnexAuthority`, `StationUpgradesP`, `CoalitionBreak`), eingehängt in die Welle-O-/I-/M-Regeln und
`PlayerContest`. Rücksetzer `WellePTests.RevertWelleP` (zuerst in `SchutzKonvoiTests.RevertSchutz`), Migrationsbasis entfernt die Schlüssel. Gespeichert
(additiv, v17 bleibt) wird nur der Beginn der Koalitions-Haltezeit (`SaveGame.WelleP`), gehasht nur mit Spielerpolitik und nur, wenn gesetzt.

**Hashes (Release-Bilanz):** unverändert — 20 000 Ticks 468C12C868FC081D, 60 000 Ticks B6421098D492136E, KI-KI-Kriegslauf 9D7AEC30D68B312C. Alles wirkt
nur mit Spielerreich, Spieleraktion oder im Endspiel (Händlerfonds).

- **B1 Vertragsanschluss erreichbar.** Befund: der Vertrag (Welle O) verlangte Beziehung 0,5, Spenden enden bei 0,45 (`donationMaxRelation`); nur bis 2
  Sektoren; die Stärke der Fraktion zählte nur Polizei, Kriegsschiffe und freies Geld. Entscheidung: die **Vertragsschwelle sinkt auf die Spendengrenze**
  (`treatyAtDonationCap`, `TreatyP.MinRelation` = min(0,5; 0,45), kleine Rundungstoleranz) — Spenden bleiben bei 0,45, denn höher gekauft wäre Geld auch der
  Weg zu Bündnissen (`playerAllianceMinRelation` 0,5) und den Verbündeten-Rechten an Toren. Bis **4 Sektoren** (`treatyMaxSectorsP`), Ablöse × (1 + 0,5 ×
  (Sektoren − 2)) (`treatyExtraSectorPrice`). **Stärke beidseitig mit Gebiet und Stationen** (`treatySectorStrength` 60 je Sektor,
  `treatyStationStrength` 3 je Station; `TreatyP.Strength` für Fraktion und Spieler gleich), nötig das **Doppelte** (`treatyStrengthRatioP` 2 statt 3):
  acht Kriegsschiffe allein genügen gegen eine Fraktion mit Gebiet nicht mehr, ein großes friedliches Wirtschaftsreich dagegen schon. Messung (Probe
  „vertrag“ mit `--wellep` auf Spielständen der Tests 52–55): Fraktionen mit 1–2 Sektoren und 15–30 Stationen kommen auf 180–240 (vorher 23–60), 4 Sektoren
  mit 46–56 Stationen auf 640–800; ein Spieler mit 3 Sektoren, 57 Stationen und Stärke 190 kommt auf 541 und schließt mit einer Zweisektorfraktion (Zunft
  Aldric, 242 × 2 = 484). Comms-Vorschau nennt den Aufschlag („×1,5 für 3 Sektoren“).
- **B2 Wirtschaftseinfluss ohne Flut.** (a) `playerEconomyInfluenceGraded`: der Faktor steigt linear ab der **Hälfte** der Wirtschaftsstationen des
  Besitzers bis zum vollen Faktor bei Gleichstand (`EconomyInfluenceP.Graded`; hat der Besitzer keine, voll ab der ersten); voller Faktor
  `playerEconomyInfluenceFactorP` **3** (Welle O 1,5, sprunghaft erst bei „mehr als der Besitzer“). Die Flutbremse je Typ (Welle B) wirkt danach
  unverändert. (b) Gegenbehörden: je Sektor höchstens eine je **40 000 Ticks** (`playerContestCounterCooldown`, zustandslos über das Baudatum seiner
  Stationen der Gegenbau-Typen) und höchstens **2** insgesamt (`playerContestCounterTotal`, vorhandene zählen mit). Botlauf (Spielstand Test 55 bei
  400 000 Ticks, `--dominion --peaceextras --noflood --diverse --focus Vesta`): alt baute der Bot 32 Stationen in Vesta, die Union hielt mit Gegenbauten
  dagegen (Einfluss 24 → 30), Vesta kippte bis 800 000 nie; neu kippte Vesta bei Tick ≈ 519 000 mit 12 Wirtschaftsstationen (+ Büro), etwa 5000 Ticks
  nach dem ersten Bau. Grenze bleibt der Haltevorsprung von Welle N (Besitzwechsel braucht 0,1 + 0,1 Vorsprung).
- **B3 Händlerzuschuss.** Befund: Welle O füllte nur bis `NewShipStartCredits` (800) auf, Median-Schwelle 1500 — gemittelt 241 Cr je Zuschuss, der Fonds
  lag voll. Jetzt Schwelle Median < **2500** (`traderGrantMedianP`), Auffüllen bis **2500** (`traderGrantTarget`), Tagesdeckel **100 000**
  (`traderGrantPerDayP`); dazu **Rettung**: liegt der Median darüber, bekommt ein freier Händler unter **600 Cr** trotzdem bis 2500
  (`traderGrantRescueBelow`) — die Pleiten kamen in der Messung von einzelnen armen Händlern bei gutem Median. Nur Fondsgeld (versickerte Sektorsteuern),
  kein neues Geld. Messung `--annexall 20000`, 300 000 Ticks: Median freier Händlerkassen 1670–3600 → 3300–5200 Cr, Zuschüsse je 20 000 Ticks 0–29 000 →
  340 000–460 000 Cr (Fonds bleibt bei ≈ 500 000), Händlerpleiten 4 → 3, Preise im Zielbereich, Verlustquote 0,49 → 0,54 %.
- **B4a Behörden bleiben bei der Eingliederung** (`annexKeepsAuthorities`): Befund Test 56 — Prestige verlangt eine bezahlte Behörde, die gewöhnliche
  Eingliederung ließ Sektor-HQs der Fraktion in Spielersektoren (Gegenbehörden, Sitz im fremden Sektor) verschwinden, ohne Hinweis. Entscheidung: beides —
  Behörden (Hauptquartier, Sektor-HQ, Polizei, Forschung, Kleinstationen) in Sektoren, die danach dem Spieler gehören (seine und beim Vertrag ihre), gehen an
  ihn (ein zweites Hauptquartier wird Sektor-Behörde, wie beim Vertrag); zusätzlich nennt die Eingliederungsmeldung und die Prestige-Karte in „Deine
  Fraktion“ eigene Sektoren ohne bezahlte Behörde („Sektor X ohne Behörde – Prestige erst nach Gründung“, `AnnexAuthority.Line`).
- **B4b Stationsausbau mit mehr Wirkung.** Produktion je Stufe **+50 %** (`stationUpgradeProductionP`, vorher 25 %) und Hülle je Stufe **+50 %**
  (`stationUpgradeHullShare`, `StationCombat.MaxHull`). Größere Lagerziele wurden gemessen und verworfen: der Marktpreis folgt Ziel ÷ Bestand, höhere Ziele
  hoben Gebote und Betriebsgeld und kosteten den Spieler im Messlauf 1,5 Mio. Cr. Keine Gelderzeugung (Grundeinnahme bleibt durch
  `PlayerBuilding.IncomePerTick` gedeckelt, Zutaten skalieren mit). Messung `--opexp 40000 --upall` (Spielstand Test 56, 1301 eigene Stationen auf Stufe 3):
  Zuwachs Spieler gesamt +1,91 Mio. ohne Ausbau, +2,17 Mio. mit (+261 000; Welle O: +85 000) — der Ausbau bleibt vor allem Geldsenke und Verteidigung, die
  Nachfrage begrenzt den Ertrag.
- **B5a Koalitionszerfall** (`coalitionBreakTicks` 2400): Befund Test 51/53 — im Krieg fiel ein Spieler-Hauptquartier, der Anteil sank für wenige Ticks
  auf 27 %, die Koalition zerfiel „unter 30 %“, die 2000-Tick-Auswertung sah 36 %. Jetzt zerfällt sie am Anteil erst nach 2400 Ticks ununterbrochen
  darunter (`CoalitionBreak`), die Meldung nennt den Anteil („lag 10 min unter 30 %, jetzt 27 %“); „stale“ nennt weiter das ausbleibende Wachstum.
- **B5b–d (Bot und Prüfung):** siehe docs/KAMPF.md „Welle P“.

**Werkzeuge:** Spielerbot `--wellep` (Regeln auf alte Spielstände), `--nowellep` (alter Bot), Zeile „Welle P: …“ in der Zusammenfassung; Probe „vertrag“ zeigt
die Vertragsstärke und die Schwelle. Selbsttest-Stufe 188 (`SelfTest.WelleP.cs`): echte Tipps auf „Ausbau“ (Produktion und Hülle), „Anschluss per Vertrag“
→ „Wirklich?“ mit einer Dreisektorfraktion an der Spendengrenze (Vorschau mit Aufschlag, Behörde im dritten Sektor bleibt), Hinweis „ohne Behörde“ in
„Deine Fraktion“.

## Welle Q: Händlerzuschuss für Firmen, Strafexpedition, Ausbaukosten, Vertrag mit Schonfrist, Koalitionszähler (Spieltests 57–62)

Regeln in `Model/EconomyRules.WelleQ.cs` (Code aus = Welle P, Standardwelt an), Logik `Simulation/WelleQ.cs`. Ohne Spielerreich, Spieleraktion oder
Endspielfonds ändert sich an der NPC-Welt nichts (Balance Release 20 000 Ticks 468C12C868FC081D, 60 000 B6421098D492136E, KI-KI-Kriegslauf
9D7AEC30D68B312C — alle unverändert).

- **B1 Händlerzuschuss auch für Firmenschiffe** (`traderGrantFirms`). Befund Test 60: im Endspiel waren ~70 KI-Händler Firmenschiffe (beförderte
  Unabhängige), nur ~9 frei; Median und Zuschuss sahen nur die freien, der Fonds stand ungenutzt bei 500 000, die Pleiten stiegen. Jetzt zählen KI-Händler
  und -Schürfer der Freien Kapitäne und der Firmen (Art „Independent“); nie Staats-/Gildenschiffe, Spielerschiffe, Banditen oder Schmuggler. Die Rettung
  unter 600 Cr gilt ebenso. Geld nur aus dem Fonds. Die Firmenabschöpfung (Ausbau Punkt 9) nimmt nur einen Anteil des positiven Gewinns, und der Zuschuss
  ist für den Gewinnmesser neutral — er wird nicht wieder abgeschöpft (Test). Messung ab Spielstand Test 60 (1 200 000, 200 000 Ticks NPC-Welt,
  `--flowprobe`): Händlerpleiten 16 → 0; Handelsumsatz 33,6 → 35,9 Mio. (+7 %); Export Nahrung +1 %, Konsumgüter +18 %, Luxus +5 %; Median-Kasse
  Firmenhändler 1150 → 2222 Cr (unter 600: 19 → 5), freie Schürfer Median 0 → 1986 (unter 600: 20 → 0); Zuschüsse 1,4 → 8,4 Mio. Cr (Tagesdeckel), Fonds
  bleibt ≈ 470 000–500 000. Balance `--annexall 20000`, 300 000 Ticks: Händlerpleiten 3 → 0, Umsatz 64,2 → 67,2 Mio. (+5 %), Export Nahrung +9 %,
  Konsumgüter +11 %, Luxus −6 %, Verlustquote 0,54 → 0,53 %, Preise im Zielbereich.
- **B2 Strafexpedition** (`banditPunitiveStations`): siehe docs/KAMPF.md „Welle Q“.
- **B3 Stationsausbau billiger** (`stationUpgradeCostsQ` 0,15/0,25/0,4 der Baukosten statt 0,5/1/2). Gemessen ab Spielstand Test 61 (412 eigene
  Wirtschaftsstationen, `--opexp 120000 --noup` gegen `--upto N`): Stufe 1 überall +2,2 Cr/Tick, Stufe 3 überall +3,8 Cr/Tick. Mehr Ertrag ohne
  Geldschöpfung gibt es nicht — der Absatz begrenzt (Welle P: größere Lager verworfen), die Grundeinnahme bleibt gedeckelt —, also billiger: alles auf
  Stufe 3 kostet ≈ 1,4 statt 6,1 Mio. Cr, Amortisation ≈ 25 statt ≈ 110 Spielstunden (Stufe 1 allein ≈ 8 h, danach abnehmender Ertrag). Neu ist die
  Ertragsschätzung je Station (`StationUpgradeCosts.NextGainPerHour`: Wertschöpfung × Auslastung × Zuwachs, je Ausstoßware gedeckelt durch ihren Anteil an
  der offenen Fehlmenge der Welt; Summe 1,6 Cr/Tick gegen gemessene 2,2): „Besitz → Stationen“ zeigt je ausbaufähiger Station „Ausbau n: Kosten · ≈ +x Cr/h
  · amortisiert in ≈ y h“, die Comms-Vorschau dasselbe. Missbrauch: ohne Zutaten kein Ausstoß, Grundeinnahme unverändert (Test).
- **B4a Schonfrist nach Vertrag** (`treatyCoalitionGraceTicks` 12 000). Befund Test 57: ein Vertrag hob den Sektoranteil über die Koalitionsschwelle, im
  selben Takt entstand die Koalition. Jetzt entsteht sie frühestens 12 000 Ticks (50 min) nach dem Vertrag — danach unverändert, wenn der Anteil noch reicht.
  Der Beziehungsabfall der Mitglieder bei der Bildung (`coalitionRelationLoss` 0,1) bleibt: er ist ihre Antwort auf deine Übermacht, nicht auf den Vertrag
  (der Vertrag selbst kostet nur den halben Groll einer Eingliederung). Vertragsvorschau, Vertragsmeldung und die Koalitionszeile in „Deine Fraktion“ nennen
  die Schonfrist. **B4b** Verträge bis **5** Sektoren (`treatyMaxSectorsQ`), Ablöse weiter × (1 + 0,5 × (n − 2)), also × 2,5 bei fünf.
- **B5 Koalitionszähler** (`coalitionGrowthTheirWars`): für den Zerfall „nicht gewachsen“ (Welle N) zählen nur Kriege, die ein Koalitionsmitglied dem
  Spieler erklärt hat (`War.A` Mitglied, kein Beitrittskrieg). Befund Test 62: auch die Kriege, die der Spieler selbst einem Mitglied erklärte (und die
  Beitrittskriege der Verbündeten darauf), zählten — die Koalition zerfiel durch seine eigenen Angriffe.
- **B6 Hinweis „ohne Behörde“** — kein Fehler: in Test 61 hatten nach Delmor (Vertrag, 109 418) und Stellan (Eingliederung, 121 318) alle eigenen Sektoren
  eine bezahlte Behörde (Spielstand 200 000 geprüft); der Hinweis fehlte zu Recht. Damit es nicht wie ein vergessener Hinweis aussieht, nennt jede
  Eingliederung und jeder Vertrag jetzt den Stand (`annexAuthorityAlways`): „Alle eigenen Sektoren haben eine Behörde.“ oder den Hinweis.

**Bot:** Tester-Commits Test 60/61 übernommen (`--flowprobe N`, `--noup`); `--welleq` (Regeln auf alte Spielstände), `--nowelleq` (alter Bot);
`--flowprobe` zeigt Kassen, Pleiten und Zuschüsse je Besitzerart (Händler und Schürfer, frei/Firma); `--opexp … --upto N` setzt alle eigenen
Wirtschaftsstationen auf Stufe N (Kosten nach geltender Regel, Ertragsschätzung). **A2** Wirtschaftsmodus (`--noflood`, auch mit `--diverse`): statt fester
Grenze (`--persector 4`, je Runde höchstens 3) so viele Stationen, wie der Einfluss zum Kippen braucht (`Empire.StationsToTip`: Einflussrechnung mit
Typdeckel, abgestuftem Wirtschaftsfaktor, Besitzerwechsel- und Haltevorsprung; hängende Baustellen über 20 000 Ticks zählen nicht). Botlauf ab Spielstand
Test 58 (out2, 400 000 → 600 000, `--dominion --peaceextras --noflood --diverse`): alt blieb Abgrund bei Einfluss 12 gegen 15 der Bande, neu kippte er bei
Tick 502 850 mit 4 zusätzlichen Stationen; danach ging der Bot zu Kalypso („fehlen 7“). Der Lauf deckte einen **Regelfehler** auf: im eigenen Sektor galt
der Wirtschaftsfaktor nicht mehr (Welle O/P), der Einfluss fiel aufs Grundgewicht, die Bande holte Abgrund nach der Haltefrist zurück — Abgrund wechselte
alle 4800 Ticks hin und her (mindestens 10 Wechsel zwischen Tick 522 000 und 566 000). Neu `economyInfluenceKeepsOwned`: der Faktor gilt im eigenen Sektor weiter, gemessen an der
stärksten KI-Fraktion mit Stationen dort (`EconomyInfluenceQ.Rival`); danach blieb Abgrund beim Spieler. **A3** „Forschung für Geld“ kaufte in Test 61 nichts, weil alle drei Projekte
der Spielerfraktion schon bei Tick ≈ 126 000 erforscht waren (eigene Forschungsstationen nach den Eingliederungen) — eine Inhaltsgrenze, kein Botfehler;
der Bot vermerkt es jetzt einmal in senken.txt.

Selbsttest-Stufe 189 (`SelfTest.WelleQ.cs`): echte Tipps — Besitz → Stationen zeigt die Ausbauzeile (Kosten, ≈ Cr/h, Amortisation), „Ausbau“ bucht die
neuen Kosten; Comms → Diplomatie → „Anschluss per Vertrag“ → „Wirklich?“ hebt den Anteil auf 40 % ohne sofortige Koalition, Meldung und „Deine Fraktion“
nennen die Schonfrist.

## Welle R: ehrlicher Stationsausbau, Schürfer im Endspiel, Koalition schont Freunde, Besitzer am Stationsangriff, Bandenkasse ohne Sitz (Spieltests 63–65)

Regeln in `Model/EconomyRules.WelleR.cs` (Code aus = Welle Q, Standardwelt an), Logik `Simulation/WelleR.cs` (`StationUpgradeR`, `MineFundR`,
`CoalitionFriendsR`, `BanditTaxR`, `AttackVerdict`). Kein neuer gespeicherter Zustand. Ohne Spielerreich ändert sich an der NPC-Welt nichts (Balance Release
20 000 Ticks 468C12C868FC081D, 60 000 B6421098D492136E, KI-KI-Kriegslauf 9D7AEC30D68B312C — alle unverändert).

- **R1a Ausbauanzeige ehrlich** (`stationUpgradeHonest`, `stationUpgradePausedLimit` 0,15, `stationUpgradeStarvedLimit` 0,3). Ursache der Überschätzung (Test 63):
  die Welle-Q-Schätzung rechnete Wertschöpfung × Auslastung × Zuwachs; eine Station, die pausiert, weil ihr Lager voll ist, pausiert mit mehr Ausstoß je Takt
  nur öfter. Jetzt rechnet die Anzeige mit Mehrabsatz nur, wenn die Station ihre Takte ausschöpft (pausiert < 15 %, Mangel < 30 %); sonst steht dort „Absatz
  begrenzt – kaum Mehrertrag“, „Zutaten fehlen – kaum Mehrertrag“ oder „Station steht – kein Mehrertrag“ statt einer Stundenzahl. Gemessen auf dem
  Spielstand Test 63 (1,4 Mio., 106 eigene Wirtschaftsstationen): Welle Q versprach +33 707 Cr/h, die ehrliche Anzeige 0 (36 Stationen Absatz begrenzt, 45
  stehen, 25 ohne Zutaten); `--opexp 40000`: Spieler gesamt ohne Ausbau +376 552, Stufe 1 +329 529, Stufe 3 +485 959 — die Streuung des Handels (±150 000)
  ist größer als jeder Mehrabsatz.
- **R1b Ausbau mit echtem Nutzen** (`stationUpgradeMaintenanceCut` 0,1): je Stufe 10 % weniger Instandhaltungsbedarf (Stahl, Hüllenplatten, Elektronik) an
  eigenen ausgebauten Wirtschaftsstationen — unabhängig vom Absatz, weniger Material zu kaufen und zu erstatten, langsamerer Verschleiß. Keine
  Geldschöpfung: gespart wird eigene Ausgabe, höchstens 30 % (drei Stufen); fremde Stationen behalten Faktor 1 (Test). Gemessen (gleicher Spielstand, 40 000
  Ticks): Instandhaltungserstattung der Spielerkasse ohne Ausbau 343 827 Cr, alle auf Stufe 3 233 875 Cr (−32 %, ≈ 2,7 Cr/Tick); die Stufe-3-Kosten aller
  106 Stationen (511 068 Cr) amortisieren sich allein darüber in ≈ 13 Spielstunden. Anzeige: „Ausbau 1: 525 Cr · Wartung −10 % (≈ 63 Cr/h) · Absatz
  begrenzt – kaum Mehrertrag · amortisiert in ≈ 8.3 h“ (kürzere Formen nach Breite), Comms-Vorschau und Ausbaumeldung nennen die Instandhaltung.
  Nebenwirkung (weniger Instandhaltungsnachfrage → andere Handelswege), je 200 000 Ticks NPC-Welt ab den Spielständen Test 63: ab 1,2 Mio. Export
  Konsumgüter/Luxus/Nahrung 28 908/9 037/412 314 → 24 701/6 799/417 407, ab 1,0 Mio. 29 931/8 445/409 888 → 32 318/9 652/400 056 — Pfadrauschen in
  beide Richtungen; Schürfer am Ende 32 → 29 bzw. 34 → 33 (Abgänge „unrentabel“ 1 → 4 bzw. 0 → 1), Erz weiter 0,4–0,6× Basis. Ohne Wartungsabschlag
  (`--rcut 0`) ist der Lauf mit den übrigen Welle-R-Regeln bitgleich zu vorher (sie greifen auf diesem Spielstand nicht).
- **R2 Schürfer im Endspiel** (`traderFundMineFloorShare` 0,6, `traderFundMineNeedsWork`). Befund (Kassen-/Schürferprobe `--mineprobe` ab Spielstand Test 63,
  1,2 Mio. und 1,0 Mio., je 200 000 Ticks ohne Bot): der Händlerfonds ist **nicht** auf Händler beschränkt — er kaufte keinen Schürfer, weil
  `FleetSystem.CanGrow` zu Recht sperrte: 3–7 Schürfer lagen jederzeit untätig, Erz kostete 0,4–0,6× Basis, alle Erzabnehmer gehörten dem Spieler und hatten
  volle Lager oder pausierten (Stahl, Kupfer, Wasser im Überfluss; Eis-Lager 2,3× Ziel). Die 34 „unrentabel“ Ausgemusterten (Test 63) waren Schiffe, deren
  Erz niemand mehr brauchte (Rate −0,02…−0,09 Cr/Tick über > 20 000 Ticks). Ein Nachkauf auf 85 % der Grenze hätte nur Schiffe erzeugt, die nach der
  Schonfrist wieder gehen. Deshalb eigener, tieferer Boden für die Aufgabe „mine“ (60 %) und kein Fondskauf, solange irgendein KI-Schürfer untätig liegt
  (auch ein armer; `CanGrow` zählt nur Schiffe mit Startkapital). Unter dem Boden und mit Arbeit kauft der Fonds Schürfer wie Händler (Test). Nebenbefund
  (offen): eine Station, die nur eine Erzart einer Mischung nimmt (Stahlwerk und Metallasteroid), fällt unter den Mindestwert `MinPriceFactor` 0,5 — leere
  Eisenerzlager (Bestand/Ziel 0,04) bei 0,4–0,7× Basis, die kein Schürfer anfliegt; eine Änderung dort träfe die NPC-Welt.
- **R3 Koalition schont Freunde** (`coalitionSparesFriends`). Eine KI-Fraktion mit Beziehung zum Spieler ≥ Vertragsschwelle (0,45 = Spendengrenze) in beide
  Richtungen tritt keiner Koalition bei, verlässt eine bestehende (sie zerfällt, wenn weniger als zwei Mitglieder bleiben) und erklärt keinen
  Koalitionskrieg — sie bleibt neutral. Begründung: Spenden und Aufträge sind ein friedlicher Weg, sich die Übermacht nicht als Feindschaft auszulegen;
  wer so befreundet ist, dass ein Vertrag möglich wäre, verbündet sich nicht gegen dich. Die Koalitionszeile in „Deine Fraktion“ nennt „Befreundet, bleiben
  neutral: …“. Befund Test 64: ein Mitglied mit 0,45 erklärte mit.
- **R4 Anzeige.** Comms-Vorschau des Vertrags nennt jetzt das geltende Stärkeverhältnis („Stärke a gegen b (nötig das 2-fache)“, `TreatyP.Ratio`); die
  Bot-Probe „vertrag“ druckte das alte Welle-O-Verhältnis (×3). Stationsangriff: siehe docs/KAMPF.md „Welle R“.
- **R5 Bandenkasse ohne Sitz** (`banditNoTaxWithoutSeat`). Befund Test 65: nach dem Sitzverlust wuchs die Kasse der Bande (0 Stationen, kein Sektor,
  2 Schiffe) von 3 704 auf 1 298 157 Cr. Quelle (Kassenprobe `--treasuryprobe 4 20000` ab Spielstand 800 000): +39 028 Cr, davon Steuer +40 228 — die
  Vermögensabgabe einer Mitgliedsfirma (Firmensitz in Abgrund) und ihrer Schiffe; Hehlerei und Versteckeinkommen spielten keine Rolle. Jetzt versickern Steuern
  an eine etablierte Bande ohne Sitz; mit Sitz unverändert (NPC-Welt). Gleicher Spielstand mit Regel: −1 200 Cr (nur Piratenkosten).

**Bot (R6):** `--weller` wendet die Welle-R-Regeln auf alte Spielstände an, `--noweller` = alter Bot. Der Wirtschaftsmodus baut nicht mehr in Sektoren von
Koalitionsmitgliedern oder Kriegsgegnern (ein laufendes Ziel wird aufgegeben; Befund Test 64: 32 im Koalitionskrieg kapitulierte Stationen); Verträge werden
getrennt von Eingliederungen gezählt (Zusammenfassung „per Vertrag n“, Bot-Log „VERTRAG …“, `--evlog` „FactionAnnexed (Vertrag)“). Neue Proben:
`--mineprobe N` (Schürfer, Erzpreise, Abgänge, Fondskäufe, CanGrow-Gründe, Erzabnehmer je Gesteinsklasse), `--treasuryprobe A N` (Kassenfluss eines Akteurs
nach Ereignissen), `--opexp` druckt die ehrliche Schätzung und die Instandhaltungserstattung, `--rcut X` setzt den Wartungsabschlag (Messung); Probe „vertrag“
nennt das geltende Verhältnis.

Selbsttest-Stufe 190 (`SelfTest.WelleR.cs`): echte Tipps — Besitz → Stationen zeigt für eine pausierende Farm „Absatz begrenzt“ und die Wartungsersparnis
statt einer Mehrertrags-Stundenzahl, „Ausbau“ hebt sie auf Stufe 1 (Instandhaltung ×0,9); im Flug nennt die Zielkarte einer Firmenstation „Firma · Angriff =
Verbrechen“, die Taste zeigt „Verbr.“, zwei Tipps schalten den Angriff scharf und die Meldung nennt Besitzer und Fahndung; eine Bandenstation zeigt „straflos“.

## Gründungen als Baustelle (Baustellen-Paket, Handytest 2026-12-13)

Nutzerwunsch: „Büro gründen etc. benötigen auch Bau mit Bauschiff“ und „Warum kann ich keine Polizei bauen?“. Regeln `foundingSites` und `playerPolice` (Code **aus** =
alter Weg: sofort fertig; Standardwelt **an**; `Model/EconomyRules.Founding.cs`; `GruendungsBaustellenTests.RevertFounding` ist die erste Zeile von
`SchutzKonvoiTests.RevertSchutz`, `TestWorlds.Def` schaltet beide aus, der Migrationsrumpf streift die Schlüssel). Logik `Simulation/PlayerFounding.cs`.

- **Was sich ändert (nur der Spieler):** Büro (`office`), Firmensitz (`company_seat`), Sektorbehörde (`seat:found`), Hauptquartier (`hq:found`) und die neue Polizeiwache
  (`police:found`) werden nicht mehr fertig gekauft. `…Found` legt über den gewöhnlichen Weg (`ConstructionRules.StartSite`, wie `PlayerBuilding.Start`) eine **Baustelle
  des Spielers** an: Treuhandgeld = bisherige Gründungskosten (Baukosten × `stationBuildCostFactor`) aus der Spielerkasse, Stückliste `ConstructionRules.Bill`, Material und
  Montage durch eigene Bauschiffe (Befehl „Bauen“; KI-Bauschiffe übernehmen Spielerbaustellen nicht, kein Notbau, kein Verfall). Gilt nur zusammen mit `playerBuilding`
  und einer auflösbaren Stückliste. Die KI gründet unverändert (ruft `PlayerFounding` nie auf): NPC-Welt bitgleich.
- **Voraussetzungen** unverändert und bei der Gründung geprüft (Sektor, Größenklasse, Kasse, freier Platz am Schiff, „schon vorhanden“). Neu: eine laufende Gründungs-Baustelle
  zählt als „schon vorhanden“ (kein zweiter Sitz/HQ/Büro im Sektor/Behörde im Sektor während des Baus). Das Hauptquartier verlangt weiter einen **fertigen** eigenen Sektor
  (also eine fertige Behörde) — erst Behörde bauen, dann Hauptquartier.
- **Wirkung erst bei Fertigstellung:** `ConstructionRules.Complete` ruft `PlayerFounding.OnCompleted` — dort die Ereignisse und Nebenwirkungen des Direktkaufs
  (`PlayerSeatFounded`/`PlayerHqFounded`/`CompanySeatFounded`/`OfficeFounded`, Hauptquartier: Heimatbasis eigener Kampfschiffe, `SectorControl.Update`). Bis dahin gibt es
  keinen Einfluss, keinen Befehlsbonus, keine Fehden, keine Dienste und keinen Unterhalt; die fertige Station beginnt ohne Startkapital (wie jede Spielerstation).
  Aufgeben einer Baustelle: Baustellenfenster („Baustelle aufgeben“, Rest des Treuhandgelds zurück).
- **Polizeiwache** (`police_station`, Regierungsart Polizei, Einfluss 2, Sicherheit 2, Dienste Gericht/Kopfgeld/Reparatur/Hangar/Aufrüsten): `PlayerPolice` — nur in einem
  Sektor, in dem der Spieler eine **fertige eigene Sektorbehörde oder ein Hauptquartier** hat (`HasAuthority`), höchstens `playerPolicePerSector` (1) je Sektor (fertig oder
  im Bau), immer als Baustelle; Aufgeben über `police:close:<Station>` (kein Erlös). Wirkung: Einfluss und die Sicherheit 2 (Abdeckung für Sperrstufe 3–5 über
  `SectorControl`), die Dienste der Wache, Unterhalt aus der Spielerkasse wie jede Regierungsstation.
  **Eigene Polizeischiffe gibt es weiterhin nicht** (offen, bewusst nicht gebaut): `SecuritySystem`/`PoliceCommands` sind auf KI-Fraktionen gebaut („Runde 38: die
  Spielerfraktion hat keine Polizei“: `Manage` läuft über `NpcFactionIds`, Kauf, Soll aus Territorium und Bedrohung, Zuständigkeit je Fraktion). Ein sauberer Weg wäre, die
  Spielerfraktion in `Manage`/`Desired` aufzunehmen und den Kauf über die Spielerkasse zu buchen — das berührt die Polizeilogik, die Fahndungsstufen des Spielers (er wäre
  sein eigener Verfolger) und die Kassenregeln und braucht eine eigene Entscheidung. Heute stehen dem Spieler Streife/Wache/Geleit als Befehle für seine Kampfschiffe zur Verfügung.
  **Sichtbar (Handytest „Polizeistation bauen: bei mir nicht sichtbar“):** die Wache gab es nur in der Comms-Registry — kein Bildschirm bot `police:found` an. Jetzt zeigt die
  Karte „Sektorpolitik“ in **Kommandozentrale → Meine Fraktion** (nach dem Hauptquartier) den Abschnitt „Polizeiwache“: je fertiger Wache eine Zeile mit Unterhalt und
  „Wache aufgeben“, darunter (mit fertiger Behörde/HQ im Sektor des aktiven Schiffs) die Taste „Polizeiwache bauen“ mit Vorschau bzw. Grund, sonst der Hinweis auf die
  Voraussetzung. Selbsttest-Stufe 280 prüft die Taste.
- **Bedienung:** unverändert die Comms-Angebote (`seat:found`, `hq:found`, `firmseat:found`, `office:found`, neu `police:found`); Vorschau und Meldung nennen Stückliste und
  „Baustelle“. Fortschritt: siehe docs/UI.md „Baustellen sichtbar“. Tests `GruendungsBaustellenTests` (10), Selbsttest-Stufe 280 (`SelfTest.Baustellen.cs`). Ältere Selbsttest-Stufen,
  die die Wirkung der fertigen Behörde prüfen (Hauptquartier, Fehden, Welle C/F, Runde 45, ui-check „sitz“), schalten `foundingSites` im Test aus. Der Spielerbot
  (`tools/SpaceSim.PlayerBot`) gründet noch sofort fertig: er schaltet `foundingSites` aus (`--founding` lässt die Baustellen an, dann ohne Gewähr) — ein Baustellenweg im Bot ist offen.

## Welle S: Regierungsunterhalt des Spielers senken

Auftrag: Regierungsstationen des Spielers kosten zu viel. Schalter (Code aus = Welle F bitgleich, Standardwelt an; `Model/EconomyRules.WelleS.cs`, Logik
`Simulation/WelleS.cs`, Comms `Comms/WelleSActions.cs`; `RegierungsunterhaltTests.RevertWelleS` ist die erste Zeile von `SchutzKonvoiTests.RevertSchutz`, `TestWorlds.Def`
schaltet aus; die Migrationsbasis streift die Schlüssel). Zustand additiv `SaveGame.WelleS` (Sparbetrieb-Stationen, Effizienzstufen, Steuertöpfe), gehasht nur wenn gesetzt;
Save bleibt v17. NPC-Welt ohne Spielerreich bitgleich (Test `SchalterAus_GleicherHash_20000Ticks`; Balance-Hash siehe Bericht).

**Messung vorher** (Test `Messung_VorherNachher_Tabelle`, 1 Spielstunde = 14 400 Ticks simuliert, Cr/h): Reich = Hauptquartier + Sektorbehörde + Polizeiwache in Nebelmark, Sektorbehörde +
Polizeiwache + Büro in Leere, freie Händler zahlen Sektorsteuern.

| Variante | Steuern | Unterhalt | Instandhaltung | Steuern − Unterhalt − Instandh. |
|---|---|---|---|---|
| vorher (Welle F) | 15 902 | 37 260 | 2 594 | −23 952 |
| nachher (S1–S4, ohne HQ-Faktor) | 18 339 | 28 755 | 1 512 | −11 928 |
| nachher (S1–S4 + S6: Hauptquartier ×0,667) | 17 779 | 23 576 | 1 512 | −7 309 |
| + Effizienz 2 auf allen | 17 748 | 14 146 | 1 512 | +2 090 |
| + Effizienz 3 auf allen | 13 799 | 9 430 | 1 512 | +2 857 |

(Die Steuern schwanken je Lauf: Händler im Sektor, 13,8–18,3 k. Zeile 2 ist die Messung vor dem Nutzerentscheid S6, Zeile 3 die aktuelle Standardwelt. Das Hauptquartier macht vor S6 12 960 des Unterhalts
aus und bekommt keinen Mengenrabatt. „Kasse“ im Testprotokoll enthält zusätzlich die Welle-D-Umbuchungen in Munitions-/Raketenregale der Wachen; das sind keine Reichskosten.)

**S6 (Nutzerentscheidung): Hauptquartier ein Drittel billiger** (`playerHqUpkeepFactor`, Code 1 = alt, Standardwelt 0,667; `GovernmentCosts.HqFactor`, nur Typen mit `GovernmentKind.Headquarters`; multipliziert sich in
`GovernmentCosts.Factor`, also auch in Anzeige-Aufschlüsselung „Hauptquartier −33 %“). Ergebnis der Messung: ohne Effizienz-Ausbau bleibt das Reich bei −7,3 k Cr/h (Steuern 17,8 k gegen Unterhalt 23,6 k + Instandhaltung 1,5 k) —
**nicht ganz ausgeglichen** (Lücke etwa 41 % der Steuern); mit Effizienz 2 auf allen Behörden dreht es ins Plus (+2,1 k). Der Faktor wurde bewusst nicht weiter gedrückt (Vorgabe: genau ein Drittel).

1. **Instandhaltung** (`governmentMaintenanceLinked`): Spieler-Regierungsgebäude brauchen denselben Anteil wie ihr Unterhalt (`playerGovernmentUpkeepShare` 0,15) statt 0,25 (`FactionBudget.GovernmentShare`).
2. **Steuern zahlen zuerst die Behörden** (`sectorTaxPaysAuthorities`, `sectorTaxPoolDays` 3): fremde Sektorsteuern fließen wie bisher in die Kasse und füllen zugleich einen Topf je Sektor
   (`SectorTaxPool`, höchstens 3 Tage Behördenunterhalt des Sektors). `PlayerUpkeep.Charge` zahlt die Behörde aus dem Topf zuerst: ist ihr Unterhalt ganz gedeckt, braucht sie nur Bargeld in der Kasse
   (kein Vorrat der Rangfolge, keine Untergrenze) — Behörden steuerzahlender Sektoren fallen als letzte aus. „Meine Fraktion“ zeigt je Sektor die Zeile „… · Steuern − Behörden: ±X“ (`SectorBalance.AuthorityNet`).
3. **Mengenrabatt** (`governmentDiscountPerExtra` 0,25, `governmentDiscountMax` 0,5): Rang der Behörde (ohne Hauptquartier) nach Station-Id unter den fertigen Spielerbehörden: die erste voll, jede weitere −25 %, höchstens −50 %.
   `policePairedFactor` 0,5: eine Polizeiwache in einem Sektor mit eigenem Hauptquartier oder eigener Sektorbehörde (fertig, in Betrieb) zahlt zusätzlich nur die Hälfte (multiplikativ).
4. **Sparbetrieb** (`governmentSaving`, Comms `saving:on|off:<Station>`, Knopf „Sparbetrieb/Normalbetrieb“ je Behörde in „Meine Fraktion“): Unterhalt ×0,5, Einfluss ×0,5 (`SectorControl.Compute`), Grundschutz/Polizeistärke ×0,5
   (`ThreatMap.BaseSecurity`); sparen alle Spieler-Regierungsstationen eines Spielersektors, **ruht der Zoll** (`SectorControl.MaxLevel` = 0, die Sperre fällt sofort). Anzeige: Zustand „Sparbetrieb“ und Aufschlüsselung der Abschläge in der Behördenzeile.
5. **Ausbaulinie Effizienz** (`efficiencyCosts` [0,5; 1,0; 1,5] × Baukosten der Station, `efficiencyUpkeepCut` 0,2 je Stufe, drei Stufen = −60 %; Comms `efficiency:<Station>`, Knopf mit Kosten und Bestätigung): für jede Spieler-Regierungsstation inklusive Hauptquartier.
   Rückzahlung: Hauptquartier Stufe 1 kostet 20 000 Cr und spart 2 592 Cr/h (≈ 8 h), Stufe 3 gesamt 120 000 Cr bei 7 776 Cr/h Ersparnis (≈ 15 h).

Faktoren multiplizieren sich: Unterhalt = Typ × `playerGovernmentUpkeepShare` × Mengenrabatt × Polizeipaarung × HQ-Faktor (nur Hauptquartier) × Sparbetrieb × Effizienz (`GovernmentCosts.Factor`). Tests `RegierungsunterhaltTests` (Schalter, Hash, S1–S5, Speichern/Laden, Messung), Selbsttest-Stufe 300 (`SelfTest.Regierung.cs`).


## Fehlerrunde: Gesuchte und Krieg — keine Schiffe aus Werft, Händler, Ausrüster, Hangar

**Befund (Prüfer).** `TradeActions.Refusal` (Fahndung ≥ `TradeRefusalWantedLevel` oder Krieg mit dem Besitzer) galt nur für den Handel; ein Gesuchter kaufte an derselben Station Schiffe, gab Bauaufträge auf, holte sie ab und rüstete um.

**Regel.** Eine gemeinsame Prüfung `TradeActions.PlayerRefusal(u, station)` (eigene Stationen ausgenommen, Krieg, Fahndung — genau die Handelsregel) und `PersonRefusal(u, ship, station)` für jedes Schiff des Spielers (aktiv, Flotte, zu Fuß). Angewendet in: Werft (`shipdealer`: `buy:`, `order:buy:`/`order:blueprint:`, `pickup:`), Schiffshändler (`shipstock`: `stock:`), Ausrüster (`outfitter`), Hangar-Verkauf (`Hangar.SellIssue`). Angebote zeigen Menge 0 mit dem Grund als Hinweis, `Execute` verweigert ohne Zustandsänderung und ohne Ereignis. **Stornieren bleibt erlaubt** (`cancelorder:`): der Spieler bekommt nur seine Anzahlung abzüglich der Gebühr zurück, die Station gibt keine Ware ab — eine Sperre würde ihn zwingen, Geld für ein Schiff stehen zu lassen, das er nicht abholen darf. Abholen ist gesperrt (die Station gibt ein Schiff ab). Werftansicht: rote Zeile mit dem Grund oben, Kauftasten heißen „Verweigert“ (Warnfarbe; Tipp liefert die Meldung des Dienstes). NPC-Käufe laufen über andere Wege: NPC-Welt bitgleich. Tests `GesuchtSchiffskaufTests`.
