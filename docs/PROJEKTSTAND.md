# Projektstand

Stand: 2026-12-06 (main ee30f94, nach Welle R). Grobe Fertigbewertung: **etwa 78–82 %**.

Die Simulation, die Inhalte und die Spielmechanik sind sehr weit. Das Spielziel „Supermacht mit allen 11 Sektoren“ ist in jedem der letzten Spieltests mit dem Spielerbot erreichbar und haltbar, über Krieg, Verträge oder friedlich über Wirtschaft. Es fehlen vor allem Feinschliff, Balance im Endspiel, echte Tests auf einem Handy und Präsentation (Grafik, Ton).

## Vision
Privates, mobiles 2.5D-Weltraumspiel (Vorbild Interstellar Pilot 2). Wirtschaft und Fraktionen laufen ohne Spieler weiter. Die Welt ist ein Graph aus Sektoren; Wechsel gibt es nur über Sprungtore.

## Grundentscheidungen
- **Engine:** Godot 4.7.2 (.NET) mit C#. Die Simulation liegt in `SpaceSim.Core`, ohne Godot und ohne Datei-IO.
- **Zwei Schichten:** Alle Sektoren werden immer simuliert. Nur der Sektor des Spielers wird als Szene gezeigt.
- **Architektur zuerst:** Funktionen als eigene Module und Systeme hinter klaren Nähten (Registrierung, Schnittstellen, Ereignisse, Datendateien).
- **Determinismus:** Gleicher Seed ergibt gleichen Hash; Speichern, Laden und Weiterlaufen ist bitgleich.

## Was drin ist
- **Welt:**
  - 11 Sektoren über Sprungtore, unterschiedlich groß.
  - Sonnen, Planeten mit Exportsenken, Nebel mit Gasfeldern.
  - Stabile und instabile Wurmlöcher, Zufallsereignisse, Himmelspanoramen.
- **Wirtschaft:** autonom, rund 30 Waren in Ketten vom Erz bis zu Luxusgütern und Modulen.
  - Treibstoff, Forschung, Stationsverschleiß.
  - Schwarzmarkt, Händlerfonds mit Zuschuss im Endspiel.
  - Bauaufträge für Großkampfschiffe.
- **Schiffe:**
  - 34 Modelle in 25 Klassen, vom Skiff bis zu Träger und Schlachtkreuzer.
  - Module in Stufen, Qualitätsstufen, Baupläne, Ausrüster, Werften.
  - Bergbau mit Bohrern, Ankern und Spaltlasern, Gassammler, Sprungantrieb, Tarnung, Fahrgastkabinen.
- **Kampf:** Echtzeit mit Richtungsschilden, Hitze, Modulschaden und Feuer.
  - Raketen mit Lenkarten, Täuschkörpern und Störsendern.
  - Wracks, Bergung, herrenlose Schiffe.
  - Belagerung von Stationen und Toren, Kapitulation, Kriegsschiffe und Seeschlachten.
- **Politik:** eigene Spielerfraktion von Beginn an.
  - Sektorsperren, Krieg, Tribut, Bündnisse, Fehden, Vermittlung, Regierungskrise.
  - Koalition gegen einen übermächtigen Spieler, Revanchekriege.
  - Eingliederung besiegter Fraktionen und Vertragsanschluss.
  - Fahndung, Polizei, Piraten und eine etablierte Banditenfraktion.
- **Eigenes Reich:**
  - Hauptquartier, Sektorbehörden, Firmensitz, Büros, Schutzverträge.
  - Eigene Stationen bauen und ausbauen, Prestigebauten, Forschung für Geld.
  - Sektorsteuern, Fiskalbremse.
- **Flotte:**
  - Über 20 Befehle: Handel, Bergbau, Angriff, Verfolgung, Blockade, Konvoi, Sammelpunkt, Taxi, Versorgung, Bergung, Erkundung.
  - Verbände, Söldner, Träger mit Bordjägern, Fracht umladen.
- **Aufträge:** Lieferung, Transport, Kopfgeld, Eskorte, Patrouille, Schmuggel, Forschung, Fahrgäste, Panne, Schiffslieferung.
- **Bedienung:**
  - Startbildschirm, Touch-HUD, Kommandozentrale, Docking mit Diensten.
  - Karten mit Mehrfachroute und Kontextmenü, Funk, Hilfe mit Tutorial.
  - Mehrere Spielstände, einstellbare UI-Größe, Musik, Bars mit Rubbellosen, Pilotenränge.
- **Absicherung:**
  - Rund 2 100 automatische Tests und ein Godot-Selbsttest mit über 180 Stufen.
  - UI-Prüfung (`--ui-check`) in mehreren Auflösungen.
  - Balancewerkzeug und Spielerbot für lange Spieltests (bis 1,5 Mio. Ticks).

## Was noch fehlt
- **Balance im Endspiel:** Der Handel hängt dauerhaft am Händlerzuschuss (etwa 27 % des Umsatzes). Die Ertragsanzeige des Stationsausbaus ist mit Welle R ehrlich geworden und jede Ausbaustufe senkt die Instandhaltung eigener Stationen (max. 30 %); die Grundbalance bleibt offen.
- **Schürfer und leere Erzlager:** vollständig gemessen, aber ungelöst — 49 Schürfer auf 16 Erzfelder (Gedränge ~45 % Wirkungsgrad), Förderung 4,58 gegen Verbrauch 5,10 Erz/Tick. Der Bestand 1–2 bei Ziel 150 ist ein Gleichgewicht, kein Defekt. Zwei Lösungsversuche sind gemessen gescheitert (Details in `OFFENE-PUNKTE.md`, Abschnitt 3).
- **Tests auf einem echten Handy:** Bedienung, Leistung und Speicher sind bisher nur headless und auf dem Desktop geprüft.
- **Grafik:** alle 34 Schiffsmodelle und 40 Stationstypen haben ein eigenes Design; Tonemapping und Glow sind gesetzt. `GlowBlendMode.Additive` ist getestet und verworfen (kaum Unterschied, siehe `OFFENE-PUNKTE.md` Abschnitt 5). Offen bleiben Feinschliff der Effekte und mehr Abwechslung.
- **Langzeitmotivation:** mehr Forschungsprojekte, eine Geschichte, Kampagnenziele.

**Arbeitsübergabe:** offene Befunde, Messfallen und was bereits verworfen wurde, steht in `OFFENE-PUNKTE.md`.

## Spieltests (Kurzfassung)
Nach Welle Q haben drei Läufe 11/11 erreicht und gehalten:
- Händlerstart: ab Tick 260 000.
- Friedensweg ohne eigene Kriegserklärung: ab Tick 350 400.
- Jägerstart mit Banditenfeldzug: ab Tick 517 600.

Einzelheiten zu jeder Ausbauwelle stehen in `CLAUDE.md` (englisch) und in den Fachdokumenten (`POLITIK.md`, `KAMPF.md`, `STATIONEN.md`, `FLOTTEN.md` …).
