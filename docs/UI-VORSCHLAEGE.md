# Drei Vorschläge für eine schlankere Oberfläche

## Entscheidung (umgesetzt)

Nutzer: „V2 mit Ergänzungen von V1 und V3 – für alles. Aber Symbole trotzdem zur Vereinfachung.“ Umgesetzt (Vorgabe ohne Startargument;
`--ui-variant=0` zeigt die alte Oberfläche zum Vergleich, `1`/`3` die beiden anderen Vorschläge):

- **V2 „Kompakt-Cluster“** ist die Vorgabe: Infoleiste oben (48 hoch, Statusbalken, Kasse), linke Daumen-Insel (Menü ◀ ▶ RÜCK, Regler, Autopilot |
  Auto-Mining), rechte Insel (FEUER in der Ecke, Gruppen, Symboltasten), Kontexttaste Mitte unten; Dock-Menü als Leiste unten.
- **Aus V1**: Zielkarte nur mit Ziel; FEUER, Waffengruppen, Dauerfeuer, Nächster Gegner, Ziel folgen, Ergeben nur im Gefecht bzw. mit feindlichem
  Ziel oder Warnung (angekündigter Überfall, Beschuss, scharfer Angriff). FEUER und die Waffengruppen stehen außerdem bereit, sobald ein angreifbares
  Ziel (Station/Tor) gewählt ist — damit bleibt „ein Tipp auf FEUER greift an“. Geräte (Bohrer, Traktor, Sprung, Tarnung …), ⚡ und Schild immer.
  **Kein** automatisches Ausblenden. Die Zielkarte (V2: einklappbar) klappt von selbst voll auf, wenn sie Kampfwerte trägt; ein Tipp kehrt das um.
- **Aus V3**: durchsichtigere Glasflächen (Zielkarte 40 %, Kopfleiste 40 %; Dock-Bereiche und Kommandozentrale `UiKit.PanelBg` 58 % statt 74 %,
  `UiKit.Card` 64 % statt 80 %).
- **Symbole** (`godot/scripts/Ui/Kit/KitIcon.cs`, prozedural, ein Stil: Linien 7 % der Kante): Waffengruppen (Laser, Geschütz, Rakete, Kanone,
  Abbaulaser, Bohrer, Traktor, Spalter, Bergen, Gas, Sprung, Tarnung, Täuschkörper, Störer, Jäger), FEUER, Dauerfeuer, Ziel folgen, Nächster Gegner,
  Ergeben, Energie-Modus, Autopilot, Auto-Mining, Andocken/Springen/Funk (links in der Kontexttaste), Station/Tor angreifen, Menü (Regal), Befehle,
  Zeit, Pause, Einzeln; im Dock-Menü alle Dienste, Fracht, Menü, Aussteigen, Abdocken. `KitButton.Icon` zeichnet das Symbol (mittig, darunter eine
  kleine Unterzeile für Zahlen/Zustände: „1/2 bereit“, „×10“, „AN“, „4 feindl.“); Zustände bleiben sichtbar (Rahmenfarbe, Ladebalken, Puls).
  `KitButton.Text` bleibt als feste Kennung (Selbsttest, Eingabe-Protokoll) und wird bei Symboltasten nicht gezeichnet.
- **Langer Druck** (≥ 0,55 s) auf eine Symboltaste mit `Tip` zeigt einen kurzen Erklärtext als Hinweis und löst die Taste nicht aus (FEUER behält
  „halten = Dauerfeuer“; Angriffstasten mit zwei Tipps haben keinen Erklärtext).

Bilder vorher (alte Oberfläche) / nachher: `/home/user/space-adventure-scratch-archiv/ui-final/{vorher,nachher,vergleich}/`.

Nutzerwunsch: „Drei Vorschläge für schlankere UI“. Diese Runde ist ein **Vorschlag zum Anschauen**: die heutige Oberfläche bleibt Vorgabe und unverändert,
die drei Varianten lassen sich mit dem Startargument `--ui-variant=1|2|3` einschalten (Flug-HUD normal, Gefecht, Bergbau und das Dock-Menü; die
Dock-Bereiche und die Kommandozentrale bleiben in allen Varianten wie heute). Nach der Wahl des Nutzers wird die gewählte Variante ausgebaut und zur Vorgabe.

Bilder (Handyformat wie am A15: Fenster 1560 × 720 = Seitenverhältnis 2340 × 1080, UI-Faktor 1,15 „normal“, Kamera-Aussparung links 53 logisch):

| Ordner | Inhalt |
|---|---|
| `/home/user/space-adventure-scratch-archiv/ui-vorschlaege/ist/` | heutige Oberfläche |
| `/home/user/space-adventure-scratch-archiv/ui-vorschlaege/v1/` | V1 „Minimal“ |
| `/home/user/space-adventure-scratch-archiv/ui-vorschlaege/v2/` | V2 „Kompakt-Cluster“ |
| `/home/user/space-adventure-scratch-archiv/ui-vorschlaege/v3/` | V3 „Radial/kontextuell“ |
| `/home/user/space-adventure-scratch-archiv/ui-vorschlaege/vergleich/` | je Szene ein Bild mit allen vier nebeneinander (2 × 2) |

Szenen je Ordner: `01-flug-normal`, `01b-flug-ruhig` (nach einigen Sekunden ohne Eingabe — nur V1 ändert sich), `02-flug-automining`,
`03-flug-warnung` (Überfall angekündigt), `04-flug-gefecht` (Ziel, Waffengruppen, Kampftasten), `04b-flug-gefecht-offen` (V2 Zielkarte aufgeklappt,
V3 Aktionsring offen), `05-dockmenue` (Werft), `06-dock-handel`, `07-kommandozentrale`.

Selbst erzeugen: `xvfb-run -a godot-mono --path godot --resolution 1560x720 -- --ui-variant=N --variant-shots <ordner>` (`godot/scripts/VariantShots.cs`).

## Was heute Platz nimmt (Bestandsaufnahme)

Gemessen auf dem A15 bei „normal“ (logisch 1357 × 626 mit Aussparung links):

- **Kopfleiste** über die ganze Breite, 70 hoch (11 % der Höhe) — trägt nur Sektor, Fraktion, Kasse und drei Symboltasten.
- **Statuskarte** 260 × 140 (Hülle, Schild, Treibstoff mit Infozeile, Leistung, Hitze, Fracht mit Text) plus Lagezeile darunter — immer voll da,
  auch wenn alles in Ordnung ist.
- **Zielkarte** 330 × 118 mit Radar — auch ohne Ziel („Kein Ziel · Station, Tor, Fels antippen“).
- **Rechte Spalte** (96 × 66 je Zelle): ⚡, Nächster Gegner („keiner“), Dauerfeuer, Ergeben … — ein Teil davon ist außerhalb des Gefechts grau.
- **Unten** drei volle Zonen: Menü + ◀ ▶ links, Kontexttaste + Autopilot + Auto-Mining in der Mitte (340 breit), RÜCK + Regler (bis 360 breit) rechts;
  dazu FEUER und die Waffengruppen.
- Randpfeile der Stationen mit Namen, Lage-/Auftrags-/Routenzeilen mit eigenen dunklen Feldern.

Ergebnis: in Ruhe sind gut 35 % des Bildschirms mit Flächen belegt, im Gefecht über 45 %; das eigene Schiff sitzt mittig, aber oben und rechts bleibt
nur ein schmaler Blick ins All.

## V1 „Minimal“

Leitidee: so wenig Flächen wie möglich, alles Unnötige weg oder erst bei Bedarf.

- **Keine Kopfleiste**: Sektor und Fraktion als schlichte Zeile oben links, Kasse als Text oben rechts, daneben drei Symboltasten (Befehle, Zeit,
  Pause) **ohne Beschriftung**.
- **Status als sechs dünne Balken** (H, S, T, L, W, F — Hülle, Schild, Treibstoff, Leistung, Wärme, Fracht) in einem 196 × 66 großen Feld ohne Kasten;
  ein Tipp öffnet wie heute das Inventar.
- **Zielkarte nur mit Ziel**, schmal (290 × 64: Name und eine Infozeile).
- **Kampftasten nur im Gefecht** (Gefecht, Gegner im Sektor, angekündigter Überfall oder Angriffsziel gewählt): Nächster Gegner, Ziel folgen,
  Dauerfeuer, Ergeben, Angriff und FEUER erscheinen dann rechts; sonst nur ⚡ (und „Schild“ mit Richtungsschilden). Geräte (Bohrer, Traktor) bleiben immer.
- **Autopilot/Auto-Mining** als zwei 64er-Symboltasten („AP“/„AM“) über dem Regler; die Kontexttaste unten Mitte nur, wenn es etwas zu tun gibt.
- **Ausblenden nach 4 s ohne Eingabe** (nur außerhalb des Gefechts, nicht bei offenem Regal/Scan/Funk, nicht bei laufendem Autopilot): Status,
  Kopfzeile, Symboltasten, Steuerung und Geräte treten auf 30 % Deckkraft zurück; jede Berührung holt sie sofort.
- **Dock-Menü**: schmale Spalte rechts (372 breit) mit einer Liste der Dienste, Frachtzeile und „Abdocken“; links bleibt die Station frei.

Vorteile: das ruhigste Bild, die Station/der Weltraum steht im Vordergrund; nichts Neues zu lernen (gleiche Tasten, nur weniger gleichzeitig).
Nachteile: Werte sind kleiner (Balken statt Zahlen mit Beschriftung — Zahlen stehen rechts daneben); Tasten erscheinen/verschwinden je nach Lage
(kann anfangs überraschen); Ausblenden kann bei Gerätetests irritieren.

## V2 „Kompakt-Cluster“

Leitidee: alles in zwei Daumen-Inseln — links bewegen, rechts handeln — oben nur ein schmaler Infostreifen.

- **Infoleiste oben 48 hoch** (statt 70): Sektor + Kürzel, der Status als zwei Reihen kleiner Balken direkt in der Leiste, Kasse; rechts daneben
  Befehle/Zeit/Pause (64er-Tasten, beschriftet).
- **Linke Insel**: unten Menü ◀ ▶ RÜCK, darüber der waagerechte Regler, darüber Autopilot | Auto-Mining — alles mit dem linken Daumen erreichbar.
- **Rechte Insel**: FEUER (128) in der Ecke, Waffengruppen links daneben, die Symboltasten (⚡, Schild, Gegner, folgen, Dauer, Ergeben, Angriff)
  darüber; reicht die Höhe nicht (viele Gruppen), weichen sie in eine Spalte links der Gruppen aus.
- **Zielkarte einklappbar**: eingeklappt eine Zeile (300 × 64), ein Tipp klappt sie voll auf (Radar, Reichweite, Kräfte); ohne Ziel keine Karte.
- **Mitte unten nur die Kontexttaste**, darüber Beschuss-/Fluchtzeile.
- **Dock-Menü als Leiste unten** über die ganze Breite (Station, Kasse, Fracht links; Dienste als Kachelraster in drei Reihen; „Abdocken“ groß rechts,
  darüber Menü und Aussteigen) — die Station bleibt oben frei sichtbar.

Vorteile: am besten für zwei Daumen im Querformat; Bewegung und Kampf getrennt, kaum Griffe quer über den Bildschirm; die Werte bleiben als Zahlen sichtbar;
die Infoleiste spart ein Drittel der Kopfleiste. Nachteile: links unten wird es voll (vier Reihen übereinander); der Status in der Leiste ist kleiner
als heute; im Gefecht mit vielen Waffengruppen wird die rechte Insel breit.

## V3 „Radial/kontextuell“

Leitidee: eine zentrale Aktionstaste statt vieler Tasten; Informationen erscheinen nur, wenn sie gebraucht werden; Flächen fast nur Glas.

- **Aktionstaste unten Mitte** (88). Ein Tipp öffnet einen **Ring** darüber (bis zu 13 Tasten auf drei Bögen 200°…340°): Autopilot, Auto-Mining, ⚡,
  Schild, Befehle, Nächster Gegner, Ziel folgen, Dauerfeuer, Ergeben, Angriff, Zeit, Pause, Einzeln. Einmalige Aktionen (Autopilot, Befehle, Pause …)
  schließen den Ring; Kampfschalter lassen ihn offen. Geschlossen zeigt die Taste, was gerade läuft („AP an“).
- **Statusring** oben links (104 × 104): vier Bögen (Hülle, Schild, Treibstoff, Leistung), in der Mitte die Fracht.
- **Senkrechter Schubregler** am linken Rand, unten Menü ◀ ▶ RÜCK.
- **FEUER** (120) unten rechts, Waffengruppen darüber — die einzigen ständigen Kampftasten.
- **Zielkarte schwebend oben Mitte**, nur mit Ziel; **Kontexttaste** über der Aktionstaste.
- **Sehr durchsichtige Flächen** (Glas 28 % statt 72–78 %), keine Kopfleiste.
- **Dock-Menü als Ring** um eine große Taste „Abdocken“ in der rechten Hälfte: Dienste, Fracht, Aussteigen und Menü auf einer Ellipse;
  Titel als schwebende Zeile oben links.

Vorteile: das aufgeräumteste Bild im Flug (unten nur fünf Tasten), Weltraum und Schiff stehen klar im Vordergrund; neue Funktionen haben im Ring Platz.
Nachteile: jede seltene Aktion kostet einen Tipp mehr (Ring öffnen); Autopilot/Auto-Mining sind nicht mehr direkt sichtbar; der Ring deckt beim Öffnen
die Mitte über dem Schiff; der senkrechte Regler braucht die linke Randspalte; am meisten Umgewöhnung.

## Prüfung

- Core: `FlightHudLayout.Compute(…, HudVariant, HudContext)` und `FitFactor(…, variant)` (`src/SpaceSim.Core/Ui/FlightHudLayout.Variants.cs`),
  Tests `UiVariantenTests`: auf jeder Prüffläche (1280 × 720, 1560 × 720, 16:10, 4:3; ohne und mit A15-Aussparung; Faktor 1 / 1,15 / 1,3; 0–6 Gruppen;
  0/2/10 Einzelschächte, auf und zu; FEUER an/aus; sieben Kombinationen aus Gefecht/Ziel/Karte offen/Ring offen) nach dem Faktor aus `FitFactor`
  nichts außerhalb, keine Taste über einer anderen, jede Taste ≥ 64 logisch (bei 1,15 am A15 ≥ 7 mm). Die Vorgabe-Variante ist bitgleich zur heutigen
  Anordnung (Test), `FlightHudLayoutTests` unverändert grün.
- Ansicht: `godot/scripts/Ui/Kit/UiVariant.cs` (Schalter), `FlightHud.Variants.cs`, `DockMenu.Variants.cs`; Variante 0 läuft durch denselben Code wie
  vorher (Selbsttest mit Vorgabe: SELFTEST OK).
- ui-check je Variante: siehe Abschnitt „Ergebnisse“ unten.

## Ergebnisse ui-check

Läufe mit `--ui-variant=N --ui-check <ordner> --ui-check-flight` (A15 mit Aussparung `2340x1080a` und `1280x720`, Faktor 1 und 1,15) und
`--ui-check-noflight` (A15, Faktor 1,15; Dock-Menüs an Werft, Lagerhaus, Sektor-HQ, Handelsstation und Piratenversteck). Protokolle und Bilder:
`/home/user/space-adventure-scratch-archiv/ui-vorschlaege/uicheck/` (`flug-vN`, `flug2-vN` = Nachlauf nach den Korrekturen, `dock-vN`).

- **Heute (V0)**: Flug ohne Befund (Überlappung, außerhalb, Text über Text 0).
- **V3**: Flug `UI-CHECK OK` (alle 84 Messungen). Dock-Menü: Überlappung/außerhalb 0; die eine Kürzung („Reparatur & Ta…“ im Ring) ist behoben
  (zweizeilig „Reparatur“ / „& Tanken“).
- **V1**: Überlappung/außerhalb/Text über Text 0. Erster Lauf: gekürzte Schachtnamen in der aufgeklappten Leviathan-Leiste (Zellen 138 breit) und ein
  Zähler am Menüknopf über „◀“ — beides behoben (Zellen ≥ 150, sonst senkt `FitFactor` den Faktor; Zähler rechnet mit der Tastenbreite).
  „instabil“ beim Träger: das kontextuelle Ein-/Ausblenden der Kampftasten wechselt während der Messung (Jäger starten) — gewollt.
- **V2**: Überlappung/außerhalb/Text über Text 0. Erster Lauf: die Statustaste in der Infoleiste war nur 42 hoch (4,6 mm) — jetzt 64 (Balken in der
  Leiste, Tippfläche darunter verlängert). Dock-Menü ohne Befund.
- **Dock-Menüs V1/V2**: ein langer Stationsname („Versteck – Rostige Korsaren“) war gekürzt — jetzt erst kleinere Schrift bzw. Name ohne Besitzer.

Nachlauf nach den Korrekturen (A15 und 1280 × 720, Faktor 1,15): **V2 `UI-CHECK OK`**; **V1** nur noch „instabil“ beim Träger (kontextuelle
Kampftasten wechseln während der Messung, keine Überlappung/Kürzung). Das Dock-Menü von V3 mit der neuen Ringbeschriftung und die Titel in V1/V2 wurden
nur in den Bildern geprüft, nicht in einem zweiten ui-check-Lauf.

## Empfehlung

**V2 „Kompakt-Cluster“ als Grundlage**, ergänzt um zwei Ideen aus V1 und eine aus V3:

1. Aus V2: zwei Daumen-Inseln (links bewegen, rechts handeln) und die schmale Infoleiste — das passt am besten zum Querformat-Halten des A15 und
   verkürzt die Griffwege; die Werte bleiben als Zahlen lesbar; nichts ist hinter einem zusätzlichen Tipp versteckt.
2. Aus V1: Zielkarte nur mit Ziel und die Kampftasten (Gegner, folgen, Dauer, Ergeben, Angriff) nur im Gefecht — spart in Ruhe die halbe rechte Seite.
   Das Ausblenden nach einigen Sekunden würde ich **nicht** übernehmen (am Gerät eher irritierend, Tasten „verschwinden“ unter dem Daumen).
3. Aus V3: durchsichtigere Flächen (Glas ~40 % statt 72–78 %) — der Weltraum bleibt sichtbar, ohne dass Texte schlechter lesbar werden.

V3 (Ring) ist das ruhigste Bild, kostet aber für Autopilot/Auto-Mining und Pause einen Tipp mehr und deckt beim Öffnen die Mitte; als
Zusatz (z. B. lange auf „☰“ drücken öffnet einen Ring) später denkbar. Beim Dock-Menü empfehle ich die Leiste unten aus V2 (Station bleibt sichtbar,
alle Dienste auf einen Blick) oder die schmale Spalte aus V1 (näher am heutigen Menü).

Nächster Schritt nach der Wahl: gewählte Variante zur Vorgabe machen, Selbsttest-Stufen auf die neue Anordnung umstellen, ui-check aller Bildschirme,
Handytest am A15.
