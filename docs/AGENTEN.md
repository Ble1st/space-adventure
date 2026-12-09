# Kurzanleitung für fremde Agenten

Diese Seite ist für KI-Agenten (und Menschen), die am Spiel mitarbeiten, ohne die ganze
Vorgeschichte zu kennen. Sie fasst zusammen, was Pflicht ist. Die ausführlichen Regeln stehen
in `CLAUDE.md` (englisch, lang) und den Fachdokumenten in `docs/` (deutsch).

## 1. Was das Projekt ist

- `src/SpaceSim.Core` – die ganze Simulation in C# (net8.0), **ohne Godot und ohne Datei-IO**.
- `godot/` – die Ansicht (Godot 4.7.2 .NET, net9.0). Sie liest Core-Daten, erfindet keinen Simulationszustand.
- `tests/SpaceSim.Tests` – xUnit-Tests (über 2200).
- `tools/SpaceSim.Balance` – kopfloser Wirtschaftslauf mit Bericht und Hash.
- `tools/SpaceSim.PlayerBot` – Spielerbot für lange Läufe.
- Weltdaten: `src/SpaceSim.Core/Content/default-world.json` (eingebettet).
- Sprache mit dem Nutzer: **Deutsch**. Code und Bezeichner wie im Bestand.

## 2. Arbeitsweise

1. **Eigener Branch**, nie direkt auf `main` arbeiten. Ein Thema pro Branch.
2. Vor dem Start lesen: `CLAUDE.md` (mindestens „Core architecture“ und die Abschnitte zum Thema)
   und `docs/OFFENE-PUNKTE.md` (bereits verworfene Ansätze, Messfallen).
3. **Neue Funktionen als eigene Module/Systeme** hinter klaren Nahtstellen (Registrierung,
   Interfaces, Events, Datendateien) – zentrale Klassen nicht aufblähen.
4. Fertig ist etwas erst, wenn alle Prüfungen aus Abschnitt 4 grün sind. Ergebnisse ehrlich
   berichten: Was nicht lief, sagen; Zahlen vorher/nachher nennen.

## 3. Feste Regeln (die häufigsten Fehlerquellen)

- **Determinismus:** jeder Zufall über `Universe.Rng` (oder einen eigenen, aus dem Welt-Seed
  abgeleiteten Generator, wie `MissionRng`). Kein `System.Random`, keine Uhrzeit, keine
  Iteration in Hash-/Dictionary-Reihenfolge, wo sie das Ergebnis beeinflusst.
- **Jede neue Regel hinter einem Schalter** in `EconomyRules` (eigene `partial`-Datei in
  `Model/`): Code-Standard **aus** (= altes Verhalten), Standardwelt (`default-world.json`,
  Abschnitt `rules`) **an**.
- **Rückbau-Helfer:** jede Regel bekommt im Test eine `RevertXyz(def)`-Funktion, die sie
  abschaltet. Sie wird **zuerst** in `SchutzKonvoiTests.RevertSchutz` (oder
  `ForschungsboniTests.RevertResearchEffects`) aufgerufen, damit die Referenz-Hash-Tests ihre
  Werte behalten.
- **Migrationsbasis:** neue Regelschlüssel und neue Inhalte (Güter, Module, Modelle) werden in
  `Persistence/SaveGameJson` aus der Migrationsbasis entfernt (`AfterV17Keys` usw.).
- **Speicherstand bleibt v17:** neue Felder nur additiv in den Save-DTOs, im `UniverseHash` nur
  mischen, wenn gesetzt. Speichern → Laden → Weiterlaufen muss bitgleich sein.
- **Schiffe und Stationen** nur über `Universe.AddShip/RemoveShip/StartTransit/...` bewegen
  bzw. über `Simulation/Departures` entfernen (Gründe: zerstört, pleite, lange unrentabel).
- **Spielergeld** immer über `Universe.WalletOf(ship)` / `PlayerWallet`, nie `Ship.Credits`.
- **UI:** Tasten mindestens 56 px (Ziel ≈ 7 mm am Handy), Texte mit der Schrift vermessen statt
  abschneiden, Inhalte im sicheren Bereich (Kamera-Aussparung links beim A15). Neue
  Bildschirme bekommen `--ui-check`-Zustände.

## 4. Pflichtprüfungen

```
export PATH=/root/.dotnet:/root/.local/bin:$PATH   # je nach Umgebung
dotnet build                     # 0 Warnungen
dotnet test                      # alle grün (dauert ~7 min)
dotnet build godot               # 0 Warnungen
godot-mono --headless --path godot --import          # nach neuen .glb/Texturen und in frischen Bäumen
godot-mono --headless --path godot --fixed-fps 60 -- --selftest   # muss "SELFTEST OK" drucken
dotnet build tools/SpaceSim.Balance -c Release -o bal
dotnet bal/SpaceSim.Balance.dll --ticks 20000 --every 5000        # Preise im Zielbereich, Hash notieren
```

- Der Selbsttest **braucht `--fixed-fps 60`**, sonst meldet er Dutzende falsche Fehler.
- Neue Funktion mit Bedienung → **neue Selbsttest-Stufe** mit echten Taps (`LastStage` erhöhen,
  Stufen in `godot/scripts/SelfTest.*.cs`).
- **Referenz-Hash** der Standardwelt (Release, 20 000 Ticks, Standard-Seed): derzeit
  `39A0644E00D43706` (Änderungen werden in `CLAUDE.md` je Runde notiert). Ändert eine Arbeit ihn, muss das gewollt und begründet sein (z. B. neue
  Weltinhalte); reine Ansichts- oder Spieler-Änderungen dürfen ihn nicht ändern.
- Balance-Werkzeug **vor dem Lauf neu bauen** – eine alte Release-Binärdatei liefert still alte Ergebnisse.
- Spielerbot ohne `--world src/SpaceSim.Core/Content/default-world.json` liest eine alte Testwelt.
- Bilder prüfen: `--phone-shots <dir>`, `--ui-shots <dir>`, `--ui-check <dir>` (brauchen ein
  Display, z. B. `xvfb-run -a`; Vulkan über `mesa-vulkan-drivers`).

## 5. Abgabe

- Kurze deutsche Notiz im passenden `docs/`-Dokument und ein englischer Abschnitt am Ende von
  `CLAUDE.md` (was, warum, Schalter, Messwerte vorher/nachher, Tests).
- Commit mit aussagekräftiger Nachricht auf dem eigenen Branch, pushen, Ergebnis melden.
- Zusammenführen auf `main` erst nach Prüfung (Tests, Selbsttest, Hash). Jeder Push auf `main`
  baut über GitHub Actions eine Debug-APK als Vorab-Release.

## 6. Gut geeignet für fremde Agenten

- Bot- und Balance-Läufe ausführen und auswerten.
- Testszenarien (Startpakete mit `scenario`), Texte, Übersetzungen, Dokumentation.
- Weltdaten nach Vorgabe ändern (Rezepte, Stationen, Schiffsmodelle) – mit Rückbau-Helfer.
- Kleine, abgegrenzte Ansichts-Fehler mit Selbsttest-Stufe.

Größere Regeländerungen an Wirtschaft, Kampf oder Politik bitte vorher abstimmen.
