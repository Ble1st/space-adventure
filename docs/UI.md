# Oberfläche (Entwurf)

**Status: Stufen 1 (Flug-HUD, Abschnitt 2), 2 (Andock-Menü/Dock-Bereiche, Abschnitt 3) und 3 (Kommandozentrale, Abschnitt 4) sind umgesetzt** in `godot/scripts/Ui/` (Kit unter `Ui/Kit/`, Bildschirme unter `Ui/Screens/`, Platzhalter zentral in `Ui/UiPlaceholders.cs`). Die Bilder entstanden als Godot-Prototyp (`godot/prototypes/`, kein Teil des Spiels). Sie lassen sich neu erzeugen:

```
dotnet build godot
godot-mono --path godot res://prototypes/proto.tscn -- --backdrop out/backdrop.png
godot-mono --path godot res://prototypes/proto.tscn -- --final out out/backdrop.png     # Flug-HUD und Dock-Bereiche
godot-mono --path godot res://prototypes/proto.tscn -- --shots out out/backdrop.png     # fünf frühere Varianten
```

**Screenshot-Werkzeug fürs Review der echten Oberfläche** (nicht headless, braucht DISPLAY): Lädt eine Demo-Welt, wartet bis die Szene steht, und speichert über `RenderingServer.FramePostDraw` + `Viewport.GetTexture().GetImage().SavePng()` vier PNGs, dann beendet sich das Spiel.

```
godot-mono --path godot -- --ui-shots build/ui-shots/     # 01-04 Flug-HUD/Hamburger, 05-11 Dock, 12-22 Kommandozentrale, 23 HUD mit gedrehter Kamera
```

Verweise: [UMSETZUNGSPLAN.md](UMSETZUNGSPLAN.md), [SCHIFFSSLOTS.md](SCHIFFSSLOTS.md) (Dienste, Feuerwinkel), [POLITIK.md](POLITIK.md) (Spielerkasse).

## 1. Grundregeln

- Querformat 1280×720, Touch zuerst. Trefferflächen mindestens 56 px, Text mindestens 18 px, kein Hover (Details per langem Drücken), Farbe nie allein (immer mit Text oder Symbol).
- Höchstens drei Antipper bis zur Aktion; häufige Aktionen (Max, Alles verkaufen, Voll tanken) haben eigene Knöpfe.
- **Die Oberfläche folgt den Daten:** Menü, Tabs und Zeilen entstehen aus `IStationService.Offers`; neue Dienste brauchen nur eine Zeilenform, keinen neuen Aufbau.
- Godot-Code bleibt dünn; Spiellogik (Feuerwinkel, Preise, Taxi) steht im Core.

## 2. Flug-HUD

**Status: umgesetzt** (`Ui/Screens/FlightHud.cs`, Slider `Ui/Kit/KitSlider.cs`, Waffenzustände `SpaceSim.Core/Weapons/FiringArc.cs` mit Tests, Slider-Rechnung `SpaceSim.Core/Flight/Throttle.cs` mit Tests, Kamerarechnung `SpaceSim.Core/Flight/OrbitCamera.cs` mit Tests). Schild, Sprit und Leistung sind gedämpfte Platzhalter (`UiPlaceholders`), Hülle und Credits echt. Der Mining-Laser sitzt als 360°-Turm, damit sich das Spielverhalten nicht ändert.

- **Steuerung:** Wendetasten ◀ und ▶ (große Haltetasten) unten links; Tempo als **waagerechter Slider unten rechts am Bildrand** von STOPP bis MAX (nur vorwärts), der Griff zeigt den Prozentwert, daneben steht die Geschwindigkeit. **Rückwärts ist eine eigene Haltetaste „RÜCK“** zwischen Wendetasten und Tempo-Slider (80×56 px = halbe Kanten, aber Mindest-Trefferfläche 56 px; gehalten: höchstens **20 % der Höchstgeschwindigkeit**, hat Vorrang vor dem Slider, der unverändert stehen bleibt; entschieden). Der virtuelle Stick entfällt. Der Slider bleibt stehen, bis man ihn ändert. **Wenden bleibt bei Haltetasten** (entschieden). Tastatur: A/D bzw. Pfeil links/rechts drehen (rechts = Nase nach rechts), W bzw. Pfeil hoch erhöht den Slider, X = STOPP, S bzw. Pfeil runter = Rückwärts (Haltetaste). Lenkpriorität: Slider/Tasten > Zeiger > Autopilot; manuelle Bedienung bricht Autopilot und Auto-Mining ab.
- **Kamera und Berührung (entschieden):** **Berührung und Mausklick geben dem Schiff nie eine Flugrichtung** – das Schiff fliegt nur über Wendetasten, Tempo-Slider und RÜCK. **Ein Finger bzw. Linksklick: Wischen schwenkt die Kamera, kurzes Antippen wählt das Ziel** (Station, Gate, Asteroid). Die Kamera umkreist das Schiff (Schiff = Drehpunkt, sie bleibt immer darauf ausgerichtet und folgt seiner Position geglättet): waagerechtes Wischen = Gierwinkel (volle 360°), senkrechtes = Neigung (15–85°, nie unter die Ebene, nie exakt senkrecht). **Schwenkrichtung „Welt greifen“:** Wischen nach rechts schiebt die Szene nach rechts (die Kamera wandert nach links), nach unten steigt die Kamera; im Menü lässt sich das **invertieren**. **Zwei Finger: Pinch zoomt** (Abstand begrenzt). Maus: Ziehen mit linker, rechter oder mittlerer Taste schwenkt, **Mausrad** zoomt. **Kamera-Einstellungen im Hamburger-Menü** (Abschnitt „Kamera“): Zoom −/+, **Freie Kamera** oder **Target-Lock** (die Kamera dreht sich hinter das Schiff, sodass das gewählte Ziel – Asteroid, sonst Autopilot-Ziel im selben Sektor – vor dem Schiff liegt; Neigung und Zoom bleiben frei, waagerechtes Wischen wirkt dann nicht; ohne Ziel bleibt die Kamera stehen), Schwenken invertieren und Zurücksetzen auf die Standardansicht (der frühere feste Offset (0, 38, 24); ohne Eingabe sieht das Spiel wie bisher aus). Die Rechnung (Yaw/Pitch/Abstand → Offset, Klemmung, Invertierung, Target-Lock-Yaw, weiches Nachführen) ist reine Core-Funktion in `SpaceSim.Core/Flight/OrbitCamera.cs` mit Unit-Tests. Alles Bildschirm↔Welt (Antippen, Zielmarker, Radar, Feuerwinkel-Kegel) rechnet mit der gedrehten Kamera. In Menüs, Dock und Vollbild-Bildschirmen greifen keine Kamera-Gesten. Die Ansicht bleibt nach Abdocken und Sprung erhalten und wird **nicht im Spielstand gespeichert**.
- **Hamburger-Menü** unten links: **Kamera-Einstellungen** (Zoom, Freie Kamera / Target-Lock, Schwenken invertieren, Zurücksetzen) und die Systemaktionen (Karte, Wirtschaft, Speichern, Laden, Neues Spiel). Die **Kommandozentrale** (Abschnitt 4) hat einen **eigenen Knopf „Kommando“ oben rechts** (mit Comms-Zähler). Die Schalter für Autopilot und Auto-Mining bleiben vorerst an der Zielkarte.
- **Waffen:** Rechts am Rand **eine Taste je Waffenschacht** (Laser, Geschütz, Traktor). Jede Taste zeigt den Feuerwinkel als Symbol und den Zustand:

| Zustand | Darstellung | Bedeutung |
|---|---|---|
| Im Winkel und bereit | grün, „FEUER“ | feuert sofort |
| Ziel außerhalb | orange, Hinweis „◀ 41° drehen“ | gesperrt, zeigt, wie weit zu drehen ist |
| Lädt nach | grau mit Balken | nach dem Schuss |
| Kein Ziel oder keine Beute | gedämpft | z. B. Traktor ohne Brocken in Reichweite |

  Die Feuerwinkel erscheinen auch als Kegel um das Schiff. „Alle Feuer“ löst nur bereite Waffen im Winkel aus. Datenbasis: `facing` und `arc` der Slots (SCHIFFSSLOTS.md).
- **Oben:** Statusbalken (Hülle, Schild, Sprit, Leistung) und Credits links, Sektorchip und Funkfeed Mitte, **„Kommando“ (Kommandozentrale), Karte und Zeitraffer** rechts, darunter die Zielkarte mit Radar und Schnellschaltern (Autopilot, Auto-Mining).
- **Kontexttaste:** Nahe einer Station erscheint „Andocken“, am Gate „Springen“.

**Kein Kampfmodus im Flug-HUD (Schalter `rules.simpleCombat`, Stufe A „Verfolgen und Schießen“).** Bei eingeschaltetem Schalter gibt es für den Spieler keinen eigenen Kampfmodus mehr: Kämpfen ist Fliegen und Schießen mit den normalen Waffenschächten (FEUER, Gruppen, Einzeln). Ausgeblendet sind „Nächster Gegner“, „Ziel folgen“, „Ergeben“, die Fluchtzeile und der Countdown „Angriff in N s“; die Überfallwarnung kommt als Funkmeldung ohne Sekundenzähler (Core-Text, Sekundenangaben werden im View entfernt), Ergeben/Schutzgeld/Fracht abwerfen laufen nur über den Funk (Scanliste „📡 Funk“). Erhalten bleiben Zielwahl per Tipp, die Zielkarte wie bei jedem Ziel, Treffer-/Beschusswarnung, „Station/Tor angreifen“ und das Funkfenster. Schalter aus = altes HUD. Der Selbsttest läuft komplett mit der Regel an (wie im Spiel; `GameSession.TestForceSimpleCombat` wird nicht mehr global gesetzt). Alte Kampfstufen prüfen jetzt die Stufe-A-Entsprechung: ausgeblendete Tasten (Nächster Gegner, Ziel folgen, Ergeben, Fluchtzeile) als „nicht sichtbar“, Ergeben über den Funk (`Main.TestHailPress`: „Kontrolle akzeptieren“ bei der Polizei, „Fracht abwerfen“ bei Kaperern), Zielwahl per `TestSelectShip`, Warnmeldungen als Funkmeldung ohne Sekundenzähler (geprüft auf „Funk“ und keine „N s“, nicht auf die Dauer). Stufe 208 prüft zusätzlich die Bahn (Kaperer bleibt in Waffenreichweite, Nase aufs Ziel, nie unter dem Mindestabstand). `LastStage` bleibt 208.

## 3. Andock-Menü und Dock-Bereiche

**Status: umgesetzt** (`Ui/Screens/DockMenu.cs`, `DockAreaScreen.cs` + `TradeScreen.cs`, `StationInfoScreen.cs`, `HangarScreen.cs`, `PlaceholderAreaScreen.cs`; Bereichsliste datengetrieben in `DockAreas.cs`, Registry-Instanz in `GameSession.Services`). Das alte `DockPanel` entfällt. Handel: Zeilen und Aktionen ausschließlich über `IStationService.Offers`/`Execute` (`buy:<id>`/`sell:<id>`/`sell_all`), Liste/Kacheln umschaltbar, Zeile antippen klappt Stepper/Summe/Kaufen/Verkaufen auf, rechte Spalte Schiff mit Fracht/Laderaum/Credits echt, beste Verkaufsstelle je Ware über `MarketInfo.BestBuyerForGood` (Core, getestet). **Platzhalter:** Taxi, Aufträge (Reparatur & Tanken echt seit Phase 4c; Ausrüster und Werft echt seit Phase 5c: `OutfitterScreen`/`ShipyardScreen`, nur `Offers`/`Execute` der Dienste `outfitter`/`shipdealer`; der Hangar zeigt eigene geparkte Schiffe mit „Übernehmen“) (gedämpft mit „Bald“, kurze Erklärseite, Texte in `UiPlaceholders`); „Rückgängig“ und Preisverlauf-Trends im Handel; Ruf/Zoll/Sperrstufe/Hinweise der Station-Info; fremde/weitere Schiffe und Steuern/Befehle/Verkaufen/Heim schicken im Hangar; Liegeplätze/Gebühr. Schiffwechsel erst in Stufe 3.

**Phase 12:** Hangar (eigene und fremde angedockte Schiffe, Übernehmen, Heim schicken, Verkaufen, Leihschiff), Taxi (`TaxiScreen`, Dienst „taxi“) und die angedockten Schiffe im Menü sind echt; Menü-Raster und Bereichsleiste rollen (bis neun Kacheln), Liegegebühr echt. In der Kommandozentrale sind Flotte (Befehlsraster, Zielwahl, Grenzen der Automatik, Verhalten, Verbände, Befehlskapazität), Schiffwechsel aus der Ferne und „Taxi buchen“ echt.

Beim Andocken erscheint zuerst ein **kleines Auswahlmenü**:

1. **Angedockte Schiffe** oben als Karten (aktives Schiff, weitere eigene, fremde).
2. **Bereiche** darunter, je mit Untertitel: Handel, Reparatur und Tanken, Ausrüster, Werft, Hangar, Station-Info, Taxi, Aufträge.
3. **Abdocken** als große Taste unten, daneben **Schiff verlassen** (nur angedockt an Bord): Die Person ist dann zu Fuß in der Station; das Schiff bleibt geparkt und führt einen Befehl wie ein Flottenschiff weiter. Zu Fuß ist Abdocken gedämpft (erst im Hangar ein Schiff betreten oder mieten).

Jeder Bereich öffnet im Vollbild mit linker Leiste (Wechsel zwischen den Bereichen), „← Menü“ und „Abdocken“ immer sichtbar; in Handel, Reparatur und Tanken zeigt eine rechte Spalte das Schiff mit Fracht.

| Bereich | Inhalt |
|---|---|
| Handel | Liste oder Kacheln (umschaltbar), Zeile antippen klappt Menge, Summe und Kaufen auf; Rückgängig; beste bekannte Verkaufsstelle |
| Reparatur und Tanken | Reparatur verbraucht Hüllenplatten aus dem Stationslager, Treibstoff je Antriebsart zum Marktpreis |
| Ausrüster | Schiffsskizze mit antippbaren Slots, Modulvergleich mit Pfeilen, Leistungsbalken, Upgrade mit offener Chance |
| Werft | Modelle mit Werten, Preis, Bausatz- und Materialverfügbarkeit (kleine Schiffe auch an anderen Stationen) |
| Hangar | Alle angedockten Schiffe mit Zustand und Auftrag; steuern, Befehle, verkaufen, nach Hause schicken |
| Station-Info | Besitzer, Ruf, Zoll, Sperrstufe, Nachfrage, Dienste, Hinweise |
| Taxi | Siehe unten |

### Taxi (entschieden)

Das **Taxi bringt den Spieler allein zu einer anderen Station, das Schiff bleibt im Hangar.** Fracht und Treibstoff bleiben im Schiff, das Geld bleibt bei der Person (POLITIK.md, „Spielerkasse“).

- Die Liste zeigt je Ziel Preis, Dauer, Zoll und Lage, und ob dort ein eigenes Schiff wartet („Dort wartet: Spatz“) oder ein Leihschiff nötig ist („Kein eigenes Schiff · Leihschiff ab 180 Cr“).
- Gesperrte Routen (Gate zu, Embargo) sind nicht buchbar und zeigen den Grund.
- Das zurückbleibende Schiff kostet **Liegegebühr nur an fremden Stationen**, **abhängig von der Schiffsklasse** (kleine Schiffe wenig, schwere viel); an eigenen Stationen ist sie gratis (entschieden). Beispielwerte: Skiff und Kurier 12 Cr je Tag, leichter Frachter und Bergbauer 24, schwerer Frachter 60, später Kampfschiffe mehr.
- **Am Ziel steigt die Person zu Fuß in der Station aus** (kein automatisches Übernehmen, kein automatisches Leihschiff): Sie wählt im Andock-Menü selbst — ein dort wartendes eigenes Schiff im Hangar „Übernehmen“ oder eines mieten (`rental`). Gebucht und bezahlt ist nur die Fahrt.
- Die Routenkarte markiert die eigenen Schiffe an ihren Standorten.

## 4. Kommandozentrale

**Status: umgesetzt** (`Ui/Screens/CommandCenter.cs` als Basis wie `DockAreaScreen` – Vollbild, linke Leiste mit den Bereichen plus „System“, Inhalt rechts, „← Flug“ unten links; geöffnet über den Knopf „Kommando“ oben rechts im HUD (`CommandMenu.cs` ist jetzt das Hamburger-Menü mit Kamera-Einstellungen); registriert in `ScreenRegistry`). Echt angebunden: Sektorkarte (Sektoren/Gates/Fraktions-Halos/Spieler/Stationszahl), Ebenen Fraktion/Schiffe/Preise (Preise über die Core-Funktion `SectorEconomy.PriceLevel`, getestet), Sektor-Draufsicht (Stationen, Gürtel, Gates, NPC-Schiffe via `Materializer`, Spieler), Route über `Universe.FindRoute` (Sprungzahl + Weg), „Sektorkarte öffnen“, „Route planen/Autopilot“ und „Autopilot hierhin“ (setzen das Autopilot-Ziel in Main wie die Sternenkarte), Fraktionsliste (Name, Farbe, Stationen, Schiffe, Vermögen), „Gebiet auf Karte“, Kasse der Person (= Credits des Spielerschiffs, so beschriftet – wandert später zur Person, siehe POLITIK.md), Zahl eigener Schiffe/Stationen, Gesamtwert (Credits + Fracht zu Basispreisen über `SectorEconomy.TotalValue`, getestet), Flottenliste mit Auftrag aus `Ship.Order`/Auto-Mining, Besitz-Tabs und Schiffsdetail, Auto-Mining-Schalter in der Flotte (einzige echte Befehlswirkung). **Platzhalter** (gedämpft, „Platzhalter“/„Bald“, Texte zentral in `UiPlaceholders.cs`): Sicherheitsebene, Taxi buchen (Preis-Platzhalter), Beziehung/Art/Persönlichkeit/Ereignisse der Fraktionen, Größenstufe/Fortschritt/Mitgliedschaft/Unterhalt/Liegegebühr/Einnahmen/Ruf/Fähigkeiten, Befehlsraster/Verhalten/Befehlskapazität, „In dieses Schiff wechseln“ („Bereits aktiv“ bzw. „Bald (Phase 12)“ – der Spieler besitzt nur ein Schiff), Befehle/Heim schicken/Verkaufen, gesamter Comms-Bereich (Nachrichten, Antworten mit Folgenvorschau; Zähler am Hamburger-Menü).

Der Knopf „Kommando“ oben rechts öffnet die Kommandozentrale im Vollbild, gebaut wie das Dock: linke Leiste, Inhalt rechts, „← Flug“ unten links.

| Bereich | Inhalt |
|---|---|
| Universum | Sektoren mit Fraktionsfarben als Halo, Gates offen, gesperrt oder mit Zoll, eigene Schiffe als Symbole, Warnungen. Ebenen schaltbar (Fraktion, Sicherheit, Preise, Schiffe). Tippen wählt einen Sektor; die Karte rechts zeigt Besitzer, Kontrolle, Sicherheit, Stationen, eigene Schiffe, Route, Taxipreis. Knöpfe: Sektorkarte öffnen, Route planen, Taxi buchen. |
| Sektor | Draufsicht auf den Sektor: Stationen, Gürtel, Gates (mit Ziel und Zoll), eigene und fremde Schiffe. Der Umschalter „Universum / Sektor“ oben wechselt die Ebene. Knöpfe: Autopilot hierhin, Andocken, Info öffnen. |
| Fraktionen | Liste aller bekannten Fraktionen mit Beziehung (−100 bis +100), Art, Lage; Detail mit Persönlichkeit (Aggression, Gier, Kooperation, Gesetzestreue), Lage, Beziehungen zu anderen, Beziehung zum Spieler, letzten Ereignissen. Knöpfe: Kontakt aufnehmen, Gebiet auf Karte. |
| Meine Fraktion | Größenstufe und Fortschritt zur nächsten Stufe (Beiträge von Schiffen, Stationen, Kasse), Kasse der Person, Mitgliedschaft (Beitreten, Gründen ab Kleinfirma), Unterhalt, Liegegebühr, Einnahmen; Ruf und Fahndung je Fraktion; Fähigkeiten nach Größe mit Schloss für Gesperrtes. |
| Flotte | Verbände mit Anführer, aktuellem Befehl, Heimatbasis, Ebene und Notfallregel; Befehlsraster (Fliegen, Halten, Handel, Schürfen, Patrouille, Wache, Eskorte, Heimkehr), gesperrt nach Fähigkeit; Verhalten (Passiv, Verteidigen, Angriff, Feuer halten); Automatik mit Reichweite und Budget; Befehlskapazität im Kopf. |
| Besitz | Kasse, Zahl der Schiffe, Stationen, Verträge, Gesamtwert; Tabs Schiffe, Stationen, Verträge, Lager; je Schiff Standort, Auftrag, Hülle, Sprit. Tippen öffnet ein Detailfenster. |
| Comms | Posteingang (Zoll, Warnungen, Angebote) und Verhandlungsfenster mit Antworten und **Folgenvorschau** (Ruf, Kosten, Chance): Vertrag annehmen, Tarif verhandeln, Passierschein kaufen, Schutzvertrag, Krieg erklären (rot, nur mit Kriegsgrund). Ignorieren kostet keinen Ruf, Angebote verfallen. |

### Schiff wechseln (entschieden)

Im Besitz öffnet Tippen auf ein Schiff ein **Detailfenster** (Zustand, Module, Auftrag, Standort, Unterhalt, Wert). Der Knopf **„In dieses Schiff wechseln“** setzt den Spieler in das gewählte Schiff, **dort, wo es ist**:

- Das **alte Schiff bleibt an Ort und Stelle**: angedockt im Hangar (Liegegebühr nur an fremden Stationen), sonst gilt: **Hat es einen Befehl, führt es ihn weiter; hat es keinen, hält es die Position** (entschieden). Ein Schiff im freien Raum bleibt ungeschützt (Warnhinweis).
- **Der Befehl des Zielschiffs endet beim Wechsel nicht**: An Bord pausiert er (die Person hat das Steuer), nach dem Aussteigen („Schiff verlassen“) oder dem nächsten Wechsel läuft er weiter — in der Flottenliste und im Hangar steht er mit dem Hinweis „pausiert“.
- Das **Geld bleibt bei der Person** (POLITIK.md, „Spielerkasse“); Fracht und Treibstoff bleiben im jeweiligen Schiff.
- Weitere Knöpfe im Fenster: Befehle, Heim schicken, Verkaufen.

## 5. Offene Fragen

- Leihschiff: welches Standardmodell, welche Miete und welches Pfand?
- Liegegebühr an fremden Stationen: genaue Staffel je Klasse, mit oder ohne Freitage, Rabatt bei gutem Ruf?
- Aufträge im Andock-Menü sind Platzhalter, bis es Missionen gibt.

## Mehrere Spielstände und Autosave-Einstellung

- **Speicherplätze:** je Stand `user://saves/<id>.json` plus kleine Metadaten `<id>.meta.json` (Name, Zeitpunkt, Tick/Spielzeit, Sektor, Kasse,
  Schiffsmodell, Startpaket, Spielkennung, Autosave ja/nein). Reine Regeln in `SpaceSim.Core/Persistence/SaveSlots.cs` (Namensregel, Kennung aus dem Namen,
  Sortierung „neuester zuerst“, Vorschlag „Sektor + Datum“, Metadaten aus dem Universum, Autosave-Stufen); Datei-IO in `godot/scripts/Game/SaveService.cs`.
- **Ein Autosave je laufendem Spiel:** „Neues Spiel“ vergibt eine Spielkennung, Autosave und „Speichern“ schreiben in `auto-<Kennung>`; wer einen benannten
  Stand lädt, setzt dessen Spiel fort (Autosave in dessen Autosave-Stand).
- **Startbildschirm:** „Fortsetzen“ lädt den neuesten Stand (Name und Zeit in der Unterzeile), „Laden“ öffnet die Liste (Name, Zeit, Sektor · Kasse · Schiff ·
  Spielzeit · Startpaket; „Laden“, „Löschen“ mit Zwei-Tipp). Pause-Menü: „Speichern unter“ (Eingabefeld mit Vorschlag, „Speichern“; vorhandene benannte
  Stände „Überschreiben“ mit Zwei-Tipp). Zurück-Taste schließt den Bildschirm.
- **Autosave-Intervall** in den Einstellungen des Startbildschirms: aus / 30 s / 1 min / 5 min, gespeichert in `user://settings.cfg` (Abschnitt `save`;
  Prüfläufe `settings-test.cfg`). „aus“ beendet nur das regelmäßige Speichern — beim Schließen/Pausieren und „Zum Hauptmenü“ wird weiter gespeichert.
- **Übernahme:** die alte Einzeldatei `user://savegame.json` wird beim ersten Zugriff als Stand „Übernommener Spielstand“ übernommen und bleibt als
  `savegame.json.migrated` liegen (nur die Datei, das Format bleibt v17).
- **Prüfläufe** (Selbsttest, UI-Bilder, ui-check, Handy- und Modellfotos) nutzen eigene Verzeichnisse `user://test-saves/<lauf>/` und leeren sie beim Start
  (ui-check und Handyfotos jetzt schon vor dem Sitzungsstart — vorher lud deren Start den echten Stand). Selbsttest-Stufe 158 (`SelfTest.Saves.cs`),
  ui-check-Zustände `start-laden`, `speichern-unter`, `start-einstellungen`. Simulation unverändert.

## 6. Mehrpunkt-Route und Kartenmenü (Lücke gegenüber Interstellar Pilot 2)

- **Route:** Der Spieler legt auf Universums- und Sektorkarte mehrere Halte nacheinander in eine Route (Stationen, Tore, Sektoren, freie Punkte; höchstens 10 offene Halte, nur Bekanntes). Der normale Autopilot fliegt sie der Reihe nach ab: ein Stationshalt gilt am Stationsrand als erreicht, ein Torhalt im Sektor hinter dem Tor, Sektor und Punkt wie ein einzelnes Autopilot-Ziel. Schalter „An Stationen andocken“ (Standard aus): an, dann dockt der Autopilot am Stationshalt an; „Abdocken“ fliegt weiter.
- **Regeln** rein im Core (`Flight/PlayerRoute.cs`: `PlayerRoutes.Add/Remove/Clear/Current/Leg/Reached/Advance/SkipReached/HudLine/EstimateSeconds/MapPath/StopsIn`), gespeichert additiv am Spielerakteur (`ActorSave.Route`), im Hash nur mit Spielerpolitik — die NPC-Welt liest die Route nie (Hash der Standardwelt unverändert).
- **Abbruch und Fortsetzen:** manuelle Steuerung (dieselben Regeln wie beim Autopiloten: Regler per Finger, ◀ ▶, RÜCK) oder ein anderes Ziel halten die Route an („Route angehalten“); sie bleibt erhalten. „Route starten“ oder der Autopilot auf das Routenziel setzen fort. Der Zeitraffer gilt wie beim einzelnen Ziel.
- **Anzeige:** Flug-HUD-Zeile „Route 2/4 → Werft Delta“ unter der Auftragszeile (gemessen gekürzt; „· angehalten“ wenn sie steht). Universumskarte: Linie über die durchflogenen Sektoren und nummerierte Halte am Knoten; Sektorkarte: Linie zwischen den Halten des Sektors (gestrichelt vom Schiff zum nächsten Halt) und Nummern.
- **Kartenmenü:** langes Drücken (0,5 s) auf Sektor (Universum) bzw. Station, Tor, eigenes Schiff oder freie Stelle (Sektorkarte) öffnet ein kleines Menü: „Ziel wählen“, „Autopilot hin“, „Zur Route hinzufügen“, „Infos“; Stationen im eigenen Sektor zusätzlich „Funk“, eigene Schiffe „Schiffsmenü“. Tasten 56 px hoch, im Mittelteil (sicherer Bereich); Tipp daneben, „Schließen“ oder die Zurück-Taste schließen es. Die Taste „Route (n)“ oben rechts über der Detailkarte öffnet die Routenliste (starten, Andock-Schalter, Halt antippen = entfernen, „Route leeren“ mit zwei Tipps).

## 7. Hilfe, Kontexthinweise und Tutorial (Lücke gegenüber Interstellar Pilot 2)

- **Daten:** alle Texte in `src/SpaceSim.Core/Content/help.json` (eingebettet, `Help/HelpData`, geprüft: eindeutige Schlüssel, bekannte Auslöser und Prüfarten, keine leeren Texte) — Hinweise (`hints`: Schlüssel, Auslöser, Text), Kodex-Themen (`topics`: Titel, Suchwörter, Artikel in Absätzen) und die Tutorialschritte (`tutorial`: Prüfart, Ziel mit `{station}`, Menge). Eigene, neu geschriebene Texte.
- **Kontexthinweise:** kurze Tipps, einmal, wenn eine Lage zum ersten Mal besteht — erstes Andocken, erster Handel, erster Bohrkontakt, erste Überfallwarnung, Tank fast leer, Hitze ≥ 70 %, Rakete im Anflug, Wurmloch in der Nähe (300 m), Sonnenatmosphäre, Kommandozentrale, Flottenbefehle. Die Lagen erkennt der Core rein lesend (`Help/HintRules.Active` aus dem Universum plus dem, was nur die Ansicht weiß: offener Handel/Zentrale/Flotte, Bohrkontakt); `HintRules.Next` wählt den ersten noch nicht gesehenen in Datenreihenfolge. Anzeige als Toast „Tipp: …“ (gleiche Platzierungsregeln wie alle Meldungen, nie über Tasten), höchstens einer je 8 s.
- **Entscheidung „gesehen“:** in den Einstellungen (`user://settings.cfg`, Abschnitt `hints`; `Game/HintSettings`), nicht im Spielstand — man lernt das Spiel einmal, nicht je Spielstand. Schalter „Hinweise an/aus“ und „Zurücksetzen“ im Startbildschirm (Einstellungen) und im Pause-Menü unter „Einstellungen“ („Hinweise“, „Hinweise neu“). Prüfläufe zeigen keine Hinweise (außer Stufe 168).
- **Hilfe (Kodex):** Kommandozentrale „Nachrichten → Hilfe“ und ☰ → „Hilfe“. Suchfeld (filtert beim Tippen, ohne Groß-/Kleinschreibung, Umlaute wie „oe“ gleichwertig; Treffer im Titel zuerst — `Help/HelpBook.Search`), Themen als Tasten mit Vorschau, Artikel in Absätzen; der Bereich rollt als Ganzes. Zurück-Taste: Artikel → Themenliste → Flug. Themen: Steuerung, Andocken, Handel, Bergbau, Kampf, Hitze, Raketen, Flotte, Politik, Aufträge, Treibstoff, Wurmlöcher, Sonnen, Kommandozentrale.
- **Tutorial:** Startpaket „Tutorial“ (Szenario mit `tutorial: true`, steht vorn bei den regulären Paketen): Goldsucher 140 vor dem Stahlwerk Alpha, ruhige Lage. Acht Schritte — hinfliegen, andocken, kaufen, ablegen, 3 Erz abbauen, verkaufen, Kommandozentrale öffnen, Hilfe öffnen. Der reine Schrittprüfer `Help/TutorialRules` erkennt den Fortschritt aus dem Zustand (Abstand, Andockplatz) und der Spielerstatistik (Käufe, Verkäufe, Erz — Grundstand je Schritt); je Aufruf höchstens ein Schritt. Ziel in der Auftragszeile des Flug-HUD (grün, „Tutorial 2/8: …“, sonst in der Routenzeile), jeder neue Schritt als Toast mit Erklärung, Abschluss als große Meldung. Zustand gespeichert (`SaveGame.Tutorial`), nie im Hash; kein System liest ihn — die NPC-Welt bleibt unberührt.

## 8. Vorgabe-Oberfläche: Kompakt-Cluster mit Symbolen (Nutzerentscheidung)

Aus den drei Vorschlägen (`docs/UI-VORSCHLAEGE.md`) gewählt: **V2 „Kompakt-Cluster“ mit Ergänzungen aus V1 und V3, für alles; Symbole zur Vereinfachung.**
`--ui-variant=0` zeigt die alte Oberfläche zum Vergleich.

- **Flug:** schmale Infoleiste oben (Sektor + Kürzel, Statusbalken H/S/T/L/W/F mit Werten, Kasse; daneben Befehle, Zeit, Pause als Symbole); linke
  Daumen-Insel (Menü-Regal ◀ ▶ RÜCK, waagerechter Regler, Autopilot | Auto-Mining); rechte Insel (FEUER in der Ecke, Waffen-/Gerätegruppen daneben,
  ⚡ Energie, Schild-Fokus und die Kampftasten darüber); Kontexttaste unten Mitte (Andocken/Springen/Funk mit Symbol), Lagezeilen links unter der Leiste.
- **Kontextuell (aus V1):** Zielkarte nur mit Ziel (eingeklappt eine Zeile, mit Kampfwerten von selbst voll, Tipp klappt um); FEUER, Waffengruppen,
  Dauerfeuer, Nächster Gegner, Ziel folgen, Ergeben nur im Gefecht, mit feindlichem Ziel oder bei einer Warnung; FEUER und Waffengruppen auch, wenn ein
  angreifbares Ziel (Station/Tor) gewählt ist. Geräte, ⚡ und Schild immer. Kein automatisches Ausblenden. Endet das Gefecht, bleiben die Kampftasten noch 2 s stehen
  (`FlightHud.CombatHoldMs`), damit sie bei kurzem Flackern des Zustands nicht springen.
- **Glas (aus V3):** Zielkarte und Kopfleiste 40 % deckend; Dock-Bereiche und Kommandozentrale 58 % (vorher 74 %).
- **Dock-Menü:** Leiste unten über die ganze Breite — links Station, Kasse, Schiffe, Fracht (Inventar); Mitte Dienste als Kacheln mit Symbol und Namen;
  rechts Menü, Aussteigen und die große Taste „Abdocken“. Die Station bleibt oben frei sichtbar.
- **Symbole:** `KitIcon` (prozedural, einheitlicher Strich); `KitButton.Icon` zeichnet das Symbol, die Unterzeile trägt nur Zahlen/Zustände. Langes
  Drücken (≥ 0,55 s) zeigt den Erklärtext (`KitButton.Tip`) als Hinweis, ohne die Taste auszulösen.

## 9. Regal „☰“: Schiff, Befehle, Inventar (Nutzerwunsch, Kamera/Hitbox-Runde)

Das Regal unten links (☰) hat zwei Spalten: links Scan, Nachrichten, Karte, Kamera; rechts **Schiff** (Schiffsmenü des aktiven Schiffs, Reiter Übersicht),
**Befehle** (Flotte, aktives Schiff gewählt — derselbe Weg wie „Funk → Befehl geben“) und **Inventar** (Schiffsmenü, Reiter Fracht — wie der Tipp auf die
Frachtzeile). Alle Einträge 170 × 64 px mit Symbol im bestehenden Stil (`KitIcon` „ship“, „command“, „inventory“, neu auch „comms“, „camera“), langer Druck zeigt
den Erklärtext. Solange das Regal offen ist, verbirgt es die Bedienelemente darunter (Regler, Autopilot, Auto-Mining — vorher lag es nur darüber), das
Kamerafeld liegt rechts neben der zweiten Spalte. Zurück aus Schiffsmenü/Flotte führt in den Flug. ui-check-Zustände `flug-regal`, `flug-regal-kamera`;
Selbsttest Stufe 206 (echte Tipps ☰ → Schiff/Befehle/Inventar).

Zeitraffer im Gefecht: Taste und Menüzeile gesperrt („gesperrt – im Gefecht“), siehe docs/KAMPF.md „Ruhige Kamera im Gefecht“.

**Zeitraffer bleibt beim Andocken (Handytest 2026-12-13):** Ein eingeschalteter Zeitraffer bleibt beim Andocken (jeder Pfad: selbst, Taxi, Fernwechsel, Laden) bestehen; die Runde-42c-Regel „Zeitraffer aus (angedockt)“ ist abgeschaltet (`Main.ResetFastOnDock` nur noch mit `TestResetFastOnDock`). Gefahr, Warnung und Gefecht schalten ihn weiter ab. Selbsttest-Stufe 121 (42d) prüft das neue Verhalten.

## 10. Bauauftrag an der Werft
Werft/Handelsstation (Dock-Bereich „Werft“): fehlen Teile, heißt die Taste der Modellzeile „In Auftrag geben“ (Material-Zeile nennt Anzahlung und Montagezeit
bzw. warum kein Auftrag geht). Eigene Aufträge dieser Werft stehen oben als Karten: „Teile 7/12“ → „wartet auf Helling (Platz n)“ → „Montage 2:30“ →
„abholbereit — Restzahlung X Cr“, mit „Stornieren“ (zwei Tipps, Gebühr in der Unterzeile; nur vor der Montage) bzw. „Abholen“. Kommandozentrale „Besitz“,
Reiter „Schiffe“: je Auftrag eine Zeile oben (`PlayerShipOrders.Line`) mit „Abholen“ (aus der Ferne nur innerhalb der Befehlskapazität) bzw.
„Stornieren“. Fertigmeldung als Toast und Comms „Schiff fertig“. Regeln: docs/SCHIFFE.md „Bauauftrag an der Werft“.

## 11. Notruf = Tanker rufen (Tankerrettung)

Der Menüpunkt „Notruf“ (Hamburger-Menü, nur mit Treibstoff) ruft jetzt einen Tanker (Details: docs/FLOTTEN.md Abschnitt 21). Antwort als Toast („Minizisterne
(Treibstoffraffinerie Beta) unterwegs · im Sektor · ~1 min · ca. 5670 Cr — Schiff anhalten (Schub 0), bis getankt ist“) und als Routenzeile im Flug-HUD:
Anflug → „Bitte anhalten (Schub 0) – Tanker wartet“ → „Tanken 40 %“. Tanken geht nur im Stillstand (Schubregler auf STOPP, nicht von Hand steuern). Ohne
Tanker erreichbar bleibt der alte Sofort-Notruf als letzte Rettung. Gestrandete Flottenschiffe melden sich im Posteingang mit „Tanker schicken“.
„Stornieren“. Dock-Bereich „Hangar“ derselben Werft: abholbereite Aufträge als Karte („Abholbereit: … · Restzahlung X Cr“, „Abholen“), laufende als
Infozeile. Fertigmeldung als Toast und Comms „Schiff fertig“. Regeln: docs/SCHIFFE.md „Bauauftrag an der Werft“.

## 11. Schiffshändler: „Sofort lieferbar“
Dock-Bereich „Werft“ (an Kolonie, Erzhütten und Gasraffinerie heißt er „Schiffshändler“, Unterzeile „n sofort lieferbar“; an der Handelsstation
„4 Modelle · n sofort“). Oben steht der Abschnitt „Sofort lieferbar“ mit einer Karte je Vorratsmodell: vorrätig = Name · Güteklasse (farbig, wenn besser
als Standard), Werte des gewürfelten Fits, „Fertig im Hangar · Werftpreis + 15 % Händleraufschlag“, Preis und „Kaufen“ (ein Tipp, Dienst `shipstock`,
Schlüssel `stock:<Id>`); ausverkauft = graue Karte mit dem Zustand aus dem Core (`ShipDealers.Status`): „Ausverkauft – bestellt bei Werft X (Teile 3/7 |
Montage 1:20 | fertig, Restzahlung offen)“, „– unterwegs von Werft X“, „– Händler wartet auf Geld“, „– Werften ausgelastet“, „– keine Werft erreichbar“.
An der Handelsstation folgt darunter „Werft: auf Bestellung bauen“ mit den bisherigen Modellzeilen und Bauaufträgen. Regeln: docs/SCHIFFE.md
„Schiffshändler“. Selbsttest-Stufe 212.

## Laden angedockt: Oberfläche bleibt sichtbar (Handy-Fehler)

Fehlerbericht: „Beim Laden aus dem Speicher und in Station drin keine UI sichtbar.“ Ursache: `Main.OnMenu` rief nach jeder Aktion außer „save“
blind `_hud.Screens.Hide()` auf. Beim Laden (`load`, `loadslot:`, auch „Fortsetzen“ im Startbildschirm) öffnet `AttachSession` → `EnterActiveShip`
aber schon das Dock-Menü (angedockt oder zu Fuß in der Station) und blendet das Flug-HUD aus; das abschließende `Hide()` schloss das Dock-Menü
wieder – übrig blieb die nackte 3D-Szene. Fix: am Ende steht `ShowBase()`, der eine Rückweg (angedockt Dock-Menü, sonst Flug-HUD).
Selbsttest-Stufe 218 (`SelfTest.LadenAngedockt.cs`): angedockt speichern, über „Fortsetzen“ und über den Speicherplatz laden, Dock-Menü sichtbar und
Flug-HUD aus; Abdocken → Flug-HUD; dasselbe zu Fuß in der Station.

## Fernkampf-Ansicht (AP 2 der Kampfwerte, nur Anzeige)

Hintergrund: Paket 1 hebt die Reichweiten auf bis 1000 m (Laser S 250, Massebeschleuniger 200, Laser M 600, Laser L 1000, Raketen 450–800), Gefechtsabstände
nach Rolle ≈ 50–400 m. Ohne dieses Paket sind Gefechte über 200 m nicht zu sehen. Es ändert keine Simulationsregel (Referenzhash unverändert); alle
Zahlen kommen aus reinen Core-Lesefunktionen (`Flight/LongRangeView.cs`, `Combat/FireForecast.cs`, Tests `FernkampfTests`), Selbsttest-Stufe 219
(`SelfTest.Fernkampf.cs`).

- **Kamera.** `OrbitCamera.MaxDistance` 140 → 450, Rückansicht `MaxChaseHeight` 120 → 250 und `MaxChaseBack` 140 → 300 (das Menü-Zoomen geht in
  8 gleichen Stufen weiter bis 450). Die Standardansicht bleibt (0, 38, 24), im Gefecht bewegt sich die Kamera weiterhin nicht von selbst.
  Menüeintrag **„Taktikzoom“** (Kamera-Fach im Flug-HUD und Pause-Menü, Aktion `cam_tactic`): einmalig auf Tipp, keine Automatik. Core
  `LongRangeView.TacticalDistance(dx, dz, yaw, pitch, fov, aspect, radius)` sucht den kleinsten Abstand ab dem Standardabstand, bei dem das Ziel (Schiff,
  Station, Tor) mit der wirklichen Kameralage innerhalb von 72 % des halben Bildes liegt (die Neigung verkürzt die Bodentiefe: ein Ziel in Blickrichtung
  braucht mehr Abstand als eines seitlich; die einfache Faustregel 1,15 × Abstand + 12 m bleibt als `TacticalDistance(distance, radius)` für
  Tests). Ohne gewähltes Ziel erscheint die Meldung „erst ein Ziel wählen“.
- **Keine Kamerasperre an Stationen, nie Kamerabewegung von selbst (Nutzerregel).** Ursache der Sperre: `Main.NearLargeStationZoom` multiplizierte den
  Kameraabstand nahe einer großen Station mit einem Faktor bis ≈ 2,5, unabhängig vom gewählten Zoom — der Mindestabstand 18 m wurde dort zu 45 m und
  mehr. Nach der Regel „die Kamera zoomt, dreht und bewegt sich nie automatisch; nur Tasten oder Pinch“ ist der automatische Stationszoom ganz
  abgeschaltet (`Main.StationZoomWanted` = 1); die Core-Funktion `LongRangeView.StationZoomEffective` bleibt als Messung (`TestWouldZoom`). Die Kamera
  darf in der Station stehen: Stationsmodelle werden rückseitig nicht gezeichnet, von innen also unsichtbar. Taktikzoom, Zielwahl, Gefecht oder Nähe
  zu Stationen bewegen die Kamera nie. Selbsttest: Werft Delta, Stationszoom 1,00, Nahzoom Abstand 18,0.
- **Modell-LOD und Marker.** Vollmodell bis zum Kameraabstand S 220 · M 400 · L 700 · XL 1000 m (`LongRangeView.ModelLodDistance`, vorher fest 220 vom
  Spielerschiff aus gemessen; jetzt vom Kamerastandort aus). Der ferne LOD-Körper wird mindestens 14 Bildpunkte groß (`MinWorldSize`, höchstens ×8).
  Strahlbreite, Treffereffekte und Raketen wachsen mit dem Kameraabstand (`EffectScale` = Abstand ÷ 45, 1 … 6).
- **Zielpfeil.** Am Pfeilrand steht „Korsar #22 · 412 m“ plus die Trefferchance der besten Waffe in Farbstufen (grün ≥ 60 %, gelb 30–59 %, grau
  darunter). Dieselbe Zahl steht auf der Zielkarte („Entfernung 412 m · Treffer 62 %“, ersetzt „feindlich“ wegen der Breite) und auf den Waffentasten
  („FEUER · 62 %“, in der Farbstufe; die Gruppentasten zeigen „2/2 · 62 %“). Rechnung: `FireForecast.ForShip/ForSiege` ruft genau `Hit.Chance` mit den
  Eingängen des Schusses (`Gunnery.Shoot`: Waffenprofil des Moduls, Panzerung/Tempo/Signatur des Ziels, Stationen und Tore über ihr `Profile`) — ersetzt
  Paket 1 die Kurve dahinter, stimmt die Anzeige ohne Änderung (Test gegen den direkten Aufruf).
- **Reichweitenmarken.** Mit gewähltem feindlichem Ziel (Schiff, Station, Tor) zeichnet das HUD für die Waffe mit der größten Reichweite zwei Ringbögen um
  das Schiff in Richtung des Ziels (±40°): wirksam (Chance ≥ 60 %, grün, `FireForecast.EffectiveRange` per Bisektion über `Hit.Chance`) und maximal (gelb),
  nur soweit sie im Bild liegen, mit Beschriftung „250 m wirksam“ / „600 m max“.
- **Mehrere Gegner.** Weitere Gegner außerhalb des freien Felds (aus `PlayerCombat.Enemies`) bekommen kleine rote Pfeile mit Entfernung (höchstens 3,
  nächste zuerst; das gewählte Ziel behält seinen großen Pfeil). Ein Treffer außerhalb des Bildes löst einen **Randimpuls** aus (Lichtring am Pfeil, 0,5 s;
  orange Hülle, blau Schild).
- **Strahl und Geschoss.** Der Strahl wächst mit 1200 m/s von der Mündung zum Ziel (Laser S 0,25 s, M 0,6 s, L 1,25 s), die Leuchtspur kinetischer
  Geschosse fliegt mit 450 m/s; Funken, Schildschale und Randimpuls erscheinen erst, wenn die Spitze ankommt (die Simulation entscheidet sofort, nur
  die Anzeige verzögert). Ein Fehlschuss fliegt am Ziel vorbei wie bisher. Raketen-Warnung: „Rakete in n s“ aus der Flugzeit von `MissileLaunched`.

**Nachtrag (Nutzerregel AP 2): nur der Spieler bewegt die Kamera.** Beide automatischen Zooms sind entfernt: der Stationszoom nahe großer Stationen
(`NearLargeStationZoom`, wirkt nicht mehr) und der Anker-Zoom (Runde 18/43b, ×0,7 beim Verankern; `zoomWant` bleibt 1). Modus, Abstand und Winkel
ändern nur Menü, Pinch, Mausrad und Tasten (Taktikzoom nur auf Tipp); die vom Spieler gewählten Modi Rückansicht/Zielfolge bleiben. Die Selbsttests
Runde 43b („Abstand bleibt“) und 219 prüfen das. Ältere Beschreibungen der beiden Zooms (Runde 14, 18, 43b, „Ruhige Kamera“ in docs/KAMPF.md) sind damit überholt.

## Rückansicht ruckelte nahe Objekten (Handy-Fehler)

Nahe Stationen, Toren und gewählten Zielen blendet das HUD Kontexttaste und Zielkarte ein; das freie Feld wird kleiner. In der Rückansicht liegt das Schiff
wegen des Vorausblicks unten im Bild und fiel dabei aus dem freien Feld. Der Schutz „Schiff bleibt im freien Feld“ zog nur den Ist-Blickpunkt zurück, der weiche
Nachlauf schob ihn jedes Bild wieder zum vollen Vorausblick — die Kamera sprang vor und zurück (Selbsttest: 110 Richtungswechsel in 2 s). Jetzt kürzt der
Schutz auch das Soll (Anteil des Vorausblicks, `Main._chaseLookK`), und der Anteil wächst nur zurück, solange das Schiff deutlich innen liegt (Hysterese
0,05 außen / 0,15 innen, 0,4 pro Sekunde). Nur Ansicht, keine automatische Kamerabewegung neu. Selbsttest-Stufe 221 (`SelfTest.RueckRuckeln.cs`): alte Regel
ruckelt nachweislich, neue 0 Richtungswechsel; `LastStage` 221.

## Befehlsstand: X beendet den Befehl; Schiff nach Befehl aus dem Dock nicht mehr winzig (Handy-Fehler)

Befund am Gerät: „Befehl gegeben, im Befehlsstand mit X beendet — das Schiff denkt noch, es hätte einen Befehl; mit Zeit ×10 ist das Schiff winzig,
ohne Zoomänderung.“ Gemessen mit der Sonde der Selbsttest-Stufe 223 (Befehl angedockt über den Flottenweg, X im Flug, dann ×10):

- **Befehl blieb:** X pausierte den Befehl nur (Runde 45): `Ship.Command` blieb gesetzt, Anzeige „… (pausiert im Flug)“, beim nächsten Andocken lief er
  weiter und holte den Befehlsstand zurück. Jetzt **beendet X den Befehl** (`Commands.Cancel`, Ereignis `CommandEnded`): eine laufende Reise endet an der
  gezeigten Stelle, Arbeitsauftrag, Autopilot und Auto-Mining sind aus, X setzt keine Haltemarke `_spectateHoldCmd` mehr (sie bleibt nur fürs selbst Andocken mit laufendem Befehl). Angedockt öffnet
  danach das Dock-Menü. X im Flug kurz nach dem Ablegen: die Reise endet am Andockpunkt, und `FinishTransit` dockte dort wieder an — die Ansicht sprang
  ins Dock-Menü samt Dock-Kamera (gemessen im vollen Selbsttestlauf mit einem XL-Schiff: Kameraabstand 125,7 → 544, Schiff am Bildrand). Jetzt legt X
  in diesem Fall gleich wieder ab (kurze Schonfrist), die Person fliegt. Meldung „Befehl beendet — du steuerst.“; die Texte beim Befehl und im Befehlsstand sagen „X beendet den Befehl“.
- **Schiff winzig:** nicht der Kameraabstand (gemessen konstant 44,9, auch bei ×10), sondern der Maßstab des Spielerknotens: nach dem Andock-Tween steht
  er auf 0,1 (unsichtbar in der Station). Startet ein Befehl angedockt den Befehlsstand, beendete `SetSpectate(true)` den Andock-Zustand der Ansicht und
  den Tween, setzte den Maßstab aber nie zurück — das Schiff legte mit 10 % Größe ab und blieb so, auch nach X und im Zeitraffer (gemessen 0,10 bis
  Stufenende). Der Zeitraffer war nicht die Ursache, nur der Moment, in dem es auffiel. Jetzt setzen `SetSpectate(true)` und `SetSpectate(false)` den
  Maßstab auf 1.

Selbsttest-Stufe 223 (`SelfTest.BefehlX.cs`): mit dem alten Verhalten 3 Fehler plus je Prüfbild „Befehl kam zurück“/„Schiff verkleinert (0,10)“;
neu: Maßstab 1,00, Befehl weg, keine Befehlsstand-Leiste, kein Autopilot, Anzeige „von dir gesteuert“, ×10 ohne Wiedereintritt, Kameraabstand
unverändert, Schiff in der Bildmitte. `LastStage` 223.

## Freie Kamera bleibt hinten

Nutzerwunsch: „Wenn die Kamera auf frei gesetzt ist und hinten aufs Schiff schaut, soll sie da bleiben, bis sie wieder von der Position entfernt wird.“
Reine Regel in `OrbitCamera` (Core): `UpdateRear(headingRad)` wird einmal je Bild im freien Flug aufgerufen (`Main`, nicht angedockt). Eine Spieler-Yaw-Eingabe
(`Orbit`/`OrbitDrag` mit waagrechter Bewegung im Modus Frei) wird dort bewertet: liegt der neue Yaw höchstens `RearToleranceDeg` (15°) neben der Heckrichtung
(Yaw = Kurs in Grad), ist `RearLocked` gesetzt und der Abstand zur Heckrichtung wird gemerkt; danach dreht der Yaw mit dem Kurs mit (Abstand bleibt, wie
der Spieler ihn gewischt hat). Wischen aus der Toleranz löst die Bindung; senkrechtes Wischen (Neigung) und Zoom lassen sie stehen. Ebenso lösen sie
`Reset` („Kamera ↺“), `SetAngles`, jeder Moduswechsel (Rückansicht/Ziel-Sperre/Frei). Nie von selbst: ohne Spielereingabe rastet die Kamera nicht ein, auch nicht,
wenn der Yaw zufällig am Heck steht (Nutzerregel: die Kamera bewegt sich nie von selbst). Nicht im Spielstand. Tests `OrbitHeckTests`, Selbsttest-Stufe 230
(`SelfTest.RearCam.cs`; Stufennummern dürfen Lücken haben, `default` zählt bis `LastStage` weiter — diese Arbeit nutzt 230 und 231, `LastStage` 231).

## Geldverlauf (Handytest: „wenn ich auf mein Geld drücke … den Verlauf“)

Ein Tipp auf die Credits im Flug-HUD (und auf die Kasse in der Kopfleiste der Kommandozentrale) öffnet den **Geldverlauf**; derselbe Bildschirm ist der Reiter **Politik → Geldverlauf** (`MoneyScreen`, Bereich `CommandAreas.Money`; Zurück-Taste und „← Flug“ schließen ihn).
- **Core (nur Anzeige und Buchführung):** `Model/MoneyJournal.cs` — das Journal hängt am `Treasury` der Spielerkasse (`Treasury.Journal`, angelegt in `Universe.EnsureCoreActors`; der Setter von `Credits` meldet jede Änderung), deshalb ist die Buchführung **vollständig**: Anfangsstand + verworfene Buchungen + Σ Einträge = Kontostand (Test `GeldverlaufTests`). Die Kategorie (30 Schlüssel `MoneyCat`: Handel Kauf/Verkauf, Abbau, Aufträge, Kopfgeld, Stationseinnahmen, Steuern, Unterhalt Schiffe/Stationen/Regierung, Liegegebühr, Miete, Treibstoff, Reparatur, Munition, Bau, Schiffskauf/-verkauf, Module, Strafen, Söldner, Schutzvertrag, Bauaufträge, Spenden, Diplomatie, Forschung, Dienste, Umbuchungen, Bergung, Sonstiges) kommt aus einem Buchungsbereich (`MoneyScope.Enter/Label`, z. B. Ware und Station in `PlayerLedger.BookBuy/BookSale`, Schiff und Station bei Liegegebühr/Miete) an den Buchungsstellen ausdrücklich gesetzt (`using (MoneyScope.Enter(kasse, MoneyCat.X, () => text)) kasse.Credits -= …`; Ledger-Buchungen tragen die Kategorie als Parameter, Standard Handel/Erz); was ohne Bereich bucht, steht als „Sonstiges“ — keine Laufzeit-Zuordnung über den Aufrufstapel im Spiel. Begrenzt: die letzten 500 Buchungen; Kleinbuchungen (Unterhalt, Gebühren, Steuern, Treibstoff, Umbuchungen) werden je Kategorie und Gegenstelle in einer Spielminute (240 Ticks) zusammengefasst (`Count` = Einzelbuchungen); daneben Summen je 5-Minuten-Fenster und Kategorie für einen Spieltag (Stunde = 12, Tag = 288 Fenster). Gespeichert additiv (`ActorSave.Money`, Save bleibt v17), **nicht gehasht** (reine Aufzeichnung; die Kasse selbst ist gehasht — sonst unterschieden sich Welten mit gleichem Zustand, aber anderer Kassenhistorie, z. B. nach dem Migrieren alter Stände; der Speichern/Laden-Test vergleicht die Einträge) — die NPC-Welt bleibt bitgleich (20000 Ticks Release 917C4D4C41D74797 vorher = nachher mit `--splitrange 40 --nomint off`). `Diagnostics/MoneyHistoryInfo` formatiert (Liste neueste oben mit Filter, Summen, Kurve).
- **Bildschirm:** Karte „Kontostand“ (Betrag, Taste Stunde/Tag, Einnahmen/Ausgaben/Saldo, Verlaufsgraph als Treppenlinie), „Summen nach Kategorie“, „Buchungen“ mit Filtertasten je vorkommender Kategorie, Liste (breit einzeilig, schmal zweizeilig; 40 Zeilen, „Mehr anzeigen“). Zeitraum, Filter und Länge bleiben über die Neuaufbauten erhalten. Texte über `UiKit.Text`/`DrawText` (ui-check). Tests `GeldverlaufTests`, Selbsttest-Stufe 271, ui-check-Zustände `kz-money`, `kz-geldverlauf-voll/-filter/-schulden`. Nicht umgesetzt: Tipp auf die Kasse im Dock-Bildschirm (dort gibt es keine eigene Kassenanzeige im Gerüst).
- **Diagnosewerkzeug:** nur mit gesetztem `SPACESIM_MONEY_TRACE=datei` (Test/Diagnose, nie im normalen Spiel) wird die buchende Stelle aus dem Aufrufstapel ermittelt und mit Betrag und Kategorie in die Datei geschrieben — ein ganzer Testlauf zeigt, welche Buchungsstellen noch in der Tabelle fehlen.
- **Satelliten-Befund** (Handytest: „Spionagesatellit macht richtig Schotter“): docs/STATIONEN.md „Kleinstationen: Geldquelle über den Debug-Bereich“.

## Sprache (Deutsch / English)

Nutzerwunsch: „Ein Agent soll alles auf Englisch übersetzen und in den Einstellungen einen Wechsel zwischen Deutsch und Englisch einbauen.“ Deutsch bleibt Standard.
Nur Anzeige — kein Simulationszustand: Spielstände, `UniverseHash`, Determinismus und alle Referenzhashes sind unverändert (Balance 20000 Ticks identisch zu main).

**Aufbau (gettext-artig: der deutsche Text ist der Schlüssel).**
- Kern `SpaceSim.Core/Localization/Loc.cs`: `Loc.T("deutsch")`, `Loc.F("Abstand {0}", x)`, `Loc.Current` (prozessweit, Standard Deutsch; bei Deutsch gibt `T` den Text unverändert zurück),
  `Loc.Scope(Language)` (nur für Tests, je Thread). Tabellen sind eingebettete Dateien `Content/lang/en.*.json` (je Bereich eine: `content` Inhaltsnamen, `menus`, `hud`, `dock`,
  `screens`, `misc`, `names` Fraktionsnamen-Bausteine, `words` Wortschatz, `help` Hilfe/Tutorial); spätere Einträge überschreiben frühere.
- **Formatvorlagen:** Schlüssel mit `{0}`, `{1}` … passen auf fertig zusammengesetzte Texte („Abstand 12“ ↔ „Abstand {0}“) und setzen die Platzhalter in der englischen Fassung wieder ein
  (Platzhalter, die selbst bekannte Texte sind, werden mitübersetzt). So brauchen auch Texte, die im Kern zusammengesetzt werden (Comms, Aufträge, Meldungen), keine Änderung der Aufrufer.
- **Wortschatz-Rückfall:** Ist ein Text nicht als Ganzes bekannt, wird er Wort für Wort übersetzt, wenn alle Wörter bekannt, Eigennamen (groß geschrieben), Fraktionskürzel, Mk-/Größen-Marken oder
  Einheiten sind („Stahlwerk Alpha · 120 m“, „Entfernung 40 m · Treffer 62 %“). Ein kleingeschriebenes unbekanntes Wort deutet auf einen Satz hin — dann bleibt der Text unübersetzt
  (statt Wort-für-Wort-Englisch) und erscheint in der Fehlliste.
- **Godot** (`Game/LanguageSettings.cs`): hängt `Loc` über eine `Translation`-Unterklasse (`LocTranslation._GetMessage`) an Godots `TranslationServer` — jedes `Label` (deutscher Text = Schlüssel)
  übersetzt sich ohne Änderung der Aufrufer und setzt sich beim Wechsel selbst neu. Selbst gezeichnete Texte (`UiKit.DrawText/DrawFit/DrawFit2/FitText/Wrap`, `KitButton` Text/Unterzeile/Zustandszeile)
  übersetzen beim Messen und Zeichnen (`KitButton.DisplayText`); gespeichert wird immer der deutsche Schlüssel.
- **Einstellung:** Startbildschirm → Einstellungen → „Sprache“ (Tasten „Deutsch“ / „English“) und Pausenmenü → Einstellungen → „Sprache: …“ (schaltet um). Gespeichert in `user://settings.cfg`,
  Abschnitt `language` (Prüfläufe `settings-test.cfg`), nie im Spielstand. Startargument `--lang=en` (oder `de`) setzt die Sprache für einen Lauf, ohne zu speichern.
- **Wirkung:** sofort für Startbildschirm, Pausenmenü, Flug-HUD, Kommandozentrale und Dock-Bereiche (offene Bereiche bauen beim nächsten Bild neu; selbst gezeichnete Knoten werden neu gezeichnet).
  Texte, die zum Zeitpunkt des Wechsels schon als fertige Zeichenkette in einem langlebigen Knoten stehen (z. B. eine gerade sichtbare Meldung), bleiben bis zur nächsten Aktualisierung in der alten Sprache.
- **Gespeicherte Texte:** Spielstände enthalten deutsche Namen/Meldungen unverändert; übersetzt wird erst beim Anzeigen.

**Messung der Abdeckung.**
- `LokalisierungTests.Abdeckung_Quelltexte_Messung`: durchsucht `godot/scripts` nach Anzeigetexten in Aufrufen der Oberfläche (`Text(`, `new KitButton(`, `Sub =`, `Toast(` …) und zählt, wie viele
  verschiedene Texte die Tabellen kennen (Ratsche `MinCoverage`; `SPACESIM_LOC_REPORT=Datei` schreibt die fehlenden). `LokalisierungTests.Tabellen_Haben…` prüft, dass jede englische Vorlage dieselben
  Platzhalter hat wie das Deutsche und keine Einträge leer sind.
- Laufzeit: `godot-mono --headless --path godot --fixed-fps 60 -- --selftest --lang=en --loc-dump=Datei` schreibt alle in der Oberfläche gezeigten Texte (Zahlen als `{#}`; `M` = nicht in der Tabelle,
  `H` = übersetzt); `SPACESIM_LOC_DUMP=Datei SPACESIM_LOC_REPORT=Ausgabe dotnet test --filter Laufzeitdump` misst den Anteil und listet den Rest nach Häufigkeit.
- Selbsttest-Stufe 232 (`SelfTest.Sprache.cs`): Umschalten auf Englisch, Stichproben (Kern, Godot-Label, Menü, Startbildschirm-Einstellungen, Dock), zurück auf Deutsch, Simulation unberührt.

**Stand und offene Bereiche (Messung).** Tabellen: rund 2000 Einträge (`Loc.EntryCount`). Quelltext-Messung (Aufrufe `Text(`, `KitButton(`, `Sub =` …): 425 von 472 verschiedenen Texten = 90,0 %
(der Rest sind Ausdrücke mit `{(…)}` im Text). Laufzeit-Messung gegen den Korpus des ersten Englisch-Selbsttests (3760 verschiedene Texte, Zahlen als `{#}`): 62,9 % verschiedene Texte, gewichtet nach
Häufigkeit 88,6 % vollständig übersetzt. Offen sind der lange Schwanz der im Kern zusammengesetzten Sätze (Comms-/Diplomatietexte, Aufträge, Schmuggel-/Forschungs-/Fiskalbremsen-Zeilen,
Stationsinfo-Absätze), die Debug-Wirtschaftsübersicht („WIRTSCHAFT …“), Testszenarien-Beschreibungen und Bar-/Gerüchtetexte. Für jede Lücke genügt ein Eintrag in einer `en.*.json`
(Formatvorlage mit `{0}` …) — kein Code. `--ui-check` auf Englisch (2340×1080 und 1280×720, Faktor 1 und 1,3): keine neuen Befunde gegenüber Deutsch (die übrigen gab es schon:
„angedockt: Hauptquartier – Föder…“, „54 m wirksam“ über „· 0 %“); gekürzt wurden einzelne Übersetzungen („Ti smelter“, „Qty“, „Squad attack“, „Scratch“). Der Selbsttest läuft mit `--lang=en`
nicht vollständig durch (einzelne Stufen prüfen deutsche Labeltexte: SJ, WL, WP) — das ist ein Prüfaufbau-, kein Spielfehler; der deutsche Lauf ist `SELFTEST OK`.

## Baustellen sichtbar (Baustellen-Paket, Handytest 2026-12-13)

Datenquelle ist `SpaceSim.Core/Simulation/ConstructionInfo` (docs/STATIONEN.md „Baustellen-Paket“); die Ansicht rechnet nichts selbst.
- **Namensschild im Raum:** über jeder Baustelle „[Kürzel] Baustelle Stahlwerk · 45 %“ statt „Baustelle: Stahlwerk“; `SectorView.SyncStations` hält den Text aktuell (nur bei Änderung).
- **Zielkarte** einer gewählten Baustelle (`Main`, `FlightHudData.TargetSite`, `FlightHud._tSite`): Name mit Prozent, Balken (orange, bei vollem Stand grün; nur bei voller Karte), Zeile
  „Bauschiff #12 · Montage noch 20 s“ bzw. „… wartet auf Material“ / „Kein Bauschiff“ in der Bogenzeile, Zeile „Fehlt: 92 Stahl, 16 Elektronik …“ (in kürzer werdenden Formen) in der
  Kapitänszeile; „Entfernung“ wie bei jeder Station. Die Karte bleibt 330 × 118 (Name, Info, Balken 8 px, zwei Zeilen).
- **Übersicht „Baustellen“** (Kommandozentrale → Besitz → Baustellen, `Ui/Screens/SitesScreen.cs`, Bereich `CommandAreas.Sites`): je eigene laufende Baustelle eine Karte mit Balken, Zielname,
  Sektor, Treuhandgeld, „Fehlt: …“ / „Material komplett“, Bauschiff und Montage-Restzeit; Tasten „Hingehen“ (Autopilot, wie „Autopilot hin“ in der Sektoransicht) und „Bauschiff schicken“
  (gibt dem nächsten freien eigenen Bauschiff den Befehl „Bauen“, `Commands.Give`; gesperrt mit „hat schon eins“ / „kein freies Schiff“). Gründungen (Büro, Sitz, Behörde, HQ, Wache) und
  Wirtschaftsbauten stehen zusammen darin; die Liste „Bauen“ behält ihre Zeilen „Eigene Baustellen“.
- **Prüfung:** Selbsttest-Stufe 280; `--ui-check` neue Zustände `flug-baustelle-ziel`, `kz-baustellen` (Umgebungsvariable `UICHECK_ONLY="a,b"` vermisst nur die genannten Zustände —
  die Einrichtung der übrigen läuft trotzdem).

## Schiffsoptionen: Immer tarnen und Heimatbasis (Befehlsscreen)

Je eigenem Schiff zwei Optionen, Regeln in docs/FLOTTEN.md Abschnitt 23. **Flotte** (Detail des gewählten Schiffs, Zeile „Optionen“ unter Verhalten/Verband): Schalter „Immer tarnen“ (190 × 56; Zeile darunter: `aus` / `an · getarnt` / `an · wartet: <Grund>` / `an · du steuerst selbst`; ohne Tarnmodul gesperrt mit „kein Tarnfeld eingebaut“) und „Heimatbasis: <Station> · gewählt/Kaufort · ändern“ (öffnet statt der Befehlsziele die Auswahlliste: „Automatisch“ plus mögliche Stationen, wie die Zielwahl). **Besitz → Schiffe → Mehrfachwahl** („Optionen für alle“): derselbe Schalter für die ganze Auswahl und eine Heimatbasis-Liste (Zeile je Station mit „m/n“ passenden Schiffen). **Schiffsmenü → Befehl**: beide Optionen mit Liste inline. Die Oberfläche ruft nur `CloakAuto`/`ShipHome` auf.
