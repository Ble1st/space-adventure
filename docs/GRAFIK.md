# Grafik: Ringe entfernt, Licht und Kampfeffekte (Variante B), Asteroiden, Anker

Stand nach dem Handy-Test (Samsung A15). Reine Darstellung — die Simulation ist unverändert (Balance 20000 Ticks weiter `39A0644E00D43706`).

## A) Ringe unter Schiffen entfernt (umgesetzt)

Nutzerwunsch „Den Ring um Schiffe weg“:

- Der flache, leuchtende Farbring unter jedem fremden Schiff (`SectorView`, Gerätetest Runde ~13) ist entfallen, ebenso die Logik, die ihn unter
  HUD-Tasten ausblendete (`SectorView.HideRingsUnder`, Aufruf in `Main.HideCoveredLabels`).
- Der Cyan-Ring unter dem eigenen Schiff (`PlayerShip`, Runde 13) ist entfallen. Das eigene Schiff bleibt über den kräftigen Cyan-Akzent des Modells
  (`ShipModels.PlayerAccent`, Eigenleuchten 1,4) erkennbar.
- Das Antippen von Schiffen hing nie am Ring: `CombatController.PickScreen` misst den Abstand zur projizierten Markerposition (≥ 56 Gerätepixel). Es
  funktioniert unverändert. Der 2D-Zielring um das gewählte Ziel (HUD) bleibt — er zeigt die Auswahl, kein Dauerschmuck.

## B) Licht/Schatten und Kampfeffekte: erst messen

**Entscheidung des Nutzers nach dem Vergleich: Variante B ist der Standard.** Der Schalter bleibt: `--gfx-variant=a` = alter Look zum Vergleichen,
`b` = Standard (auch ohne Angabe), `c` = kräftig. Werte in `godot/scripts/World/GfxVariant.cs`.

| | A (heute) | B „mild“ | C „kräftig“ |
|---|---|---|---|
| Hauptlicht (aus Sonnenrichtung, `SunView` dreht es) | 1,3 | 2,0 | 2,4 |
| Fülllicht von der Gegenseite | 0,45 | 0,32 | 0,25 |
| Umgebungslicht | 1,15 | 0,9, etwas dunkler | 0,8, dunkler |
| Glow Stärke / Schwelle / Bloom | 0,9 / 0,85 / 0 | 1,05 / 0,78 / 0,02 | 1,2 / 0,72 / 0,04 |
| Kontrast / Sättigung (Adjustment) | aus | 1,10 / 1,08 | 1,18 / 1,12 |
| Fensterleuchten Stationen (`SurfaceDetail`) | 2,4 | 3,4 | 4,6 |
| Triebwerksleuchten (`ShipModels.EngineVariant`) | × 1 | × 1,4 | × 1,9 |
| Strahlbreite / Leuchtkraft | 0,12 / 3 | × 1,7 / 4 | × 2,4 / 5 |
| Mündungsblitz, heller Einschlagspunkt | — | ja | groß |
| Funken je Treffer | 4 | 10 | 18 |
| Schildsektor leuchtet bei Schildtreffer (Halbschale auf der Seite des Schützen) | — | ja | ja |
| Explosion beim Abschuss eines NPC im Spielersektor | keine | Funken + Blitz + Druckwelle + kurzes Licht, × 1,6 | × 2,4 |
| Verlust des eigenen Schiffs | Funken | Explosion × 1,5 | Explosion × 1,5 (× 2,4) |

Schatten bleiben in allen Varianten aus (mobil teuer); „Licht und Schatten“ heißt hier: kräftigeres Hauptlicht aus der Sonnenrichtung, dunklere
Umgebung und Gegenlicht, mehr Kontrast — die Schattenseite der Modelle wird dunkler, ohne Schattenwurf.

### Vergleichsbilder

Werkzeug `--gfx-shots <ordner>` (`godot/scripts/GfxShots.cs`, braucht ein Display):

```
xvfb-run -a -s "-screen 0 1600x800x24" godot-mono --path godot --resolution 1560x720 --fixed-fps 60 -- --gfx-shots <ordner> --gfx-variant=b
```

Gleicher Ablauf für jede Variante (Standardwelt mit festem Seed, feste Bildnummern): Station im Sonnenlicht (Sonnenseite und Schattenseite),
Gefechtstest (Überfall) mit einem echten Gefechtsbild, einem erzwungenen Schusswechsel (Strahl, Mündungsblitz, Einschlag, Schildsektor) und einer
erzwungenen Explosion am Kaperschiff (früh/spät). Erzwungen heißt: nur die Darstellungsaufrufe, keine Simulation. Ergebnis 2026-12:
`/home/user/space-adventure-scratch-archiv/grafik/{a,b,c}/` und Gegenüberstellungen `…/grafik/vergleich/*.png` (A oben, B Mitte, C unten),
dazu `vergleich/01-station-ausschnitt.png`.

Renderer der Aufnahmen: Mobile/Vulkan über lavapipe (llvmpipe) — Zeichenaufrufe sind übertragbar, Zeiten nicht (CPU-Rasterung, drei Läufe parallel).

| Szene | Zeichenaufrufe A / B / C | Primitive A / B / C |
|---|---|---|
| Station (Flug) | 159 / 159 / 159 | 58 658 gleich |
| Gefecht | 170 / 170 / 170 | gleich |
| Explosion | 172 / 175 / 175 | 41 161 / 43 576 / 45 548 |

Kosten: Licht/Glow/Kontrast kosten keine Zeichenaufrufe (nur der Nachbearbeitungsschritt Adjustment kommt hinzu, auf dem Gerät billig).
Kampfeffekte: zwei Blitzkugeln je Strahl, eine Halbschale je Schildtreffer (gepoolt), Explosion = 2 Partikelausbrüche + Blitz + Ring + kurzlebiges
OmniLight (das Licht wirkt im mobilen Renderer je Objekt — bei vielen gleichzeitigen Explosionen am Gerät messen).

### Empfehlung

B „mild“: sichtbar plastischere Stationen (hellere Sonnenseite, dunklere Schattenseite), Triebwerke und Fenster glühen, Kampf lesbar (Mündungsblitz,
Schildschale, sichtbare Explosion), ohne dass Weißflächen ausbrennen. C brennt helle Stationsflächen (weiße Rümpfe) und Einschläge zu weißen Flecken
aus; als Ausgangspunkt nur, wenn es am Gerät (OLED, Helligkeit) zu blass wirkt. Nach der Wahl: Variante zum Standard machen (Werte in A übernehmen)
und den Schalter behalten oder entfernen.

## C) Realistischere Asteroiden (umgesetzt)

Nutzerwunsch „realistischere Asteroiden“. `godot/scripts/World/RockMeshes.cs`, benutzt von `SectorView.SyncAsteroids`. Nur Darstellung.

- **Form:** statt der 8-Segment-Kugel acht geteilte Netzvarianten (fest je Asteroiden-Id), je ein Icosaeder mit deterministischer Verformung: zwölf Beulen,
  4–6 Krater mit Rand, feines Rauschen, flach gedrückte Höhe (0,62–0,9). Felsen ab Radius 3 nutzen das feinere Netz (3 Unterteilungen, 1280 Dreiecke),
  kleinere 2 Unterteilungen (320). Insgesamt 16 Netze für alle Felsen.
- **Größe = Kollisionsradius:** die Unregelmäßigkeit sitzt oben und unten (Kamera schaut schräg von oben). Im Äquatorband (Spielebene) liegt die
  Oberfläche zwischen 0,965 und 1,035 des Radius, die waagerechte Ausdehnung jedes Punkts ist ≤ 1,035 (`RockMeshes.MaxHorizontal`). Von oben gesehen
  deckt sich der Fels also mit `Obstacle.Radius`; Bohrer, Anker und Seile (Kernradius) liegen am sichtbaren Fels an. Maßstab = Radius × 1,01
  (`SectorView.RockFacetFactor`, vorher 1,082 für die Facettenkugel). Felsen drehen nur langsam um die Hochachse (0,03–0,12 rad/s, vorher auch kippend).
  Konstanter Radius (Runde 43) und das Zerbrechen beim Leerabbau bleiben.
- **Material:** geteilt je Erzklasse und Größenstufe (höchstens 5 × 3 Materialien): Rauschtextur (zellular) und Normalmap aus `NoiseTexture2D`, triplanar
  (keine UV nötig); Vertexfarbe dunkelt Krater und Unterseite ab, Kraterränder heller. Klassen: Metall graubraun mit Rost (leicht metallisch), Eis hell
  und glatt, Silikat neutral grau, selten dunkel mit Violettstich, unbeladene Felsen dunkelgrau. Die Datenfarbe der Klasse tönt nur leicht ein (15–25 %).
  Kein Eigenleuchten mehr: schon 0,06 der Erzfarbe färbte den ganzen Fels braun.
- **Kosten:** Zeichenaufrufe unverändert (ein Aufruf je Fels wie vorher; vorher hatte jeder Fels eigenes Netz und Material, jetzt geteilt).
  Dreiecke im Gürtelbild 22 623 → 34 101 (Bergbautest Alpha). Auf dem Gerät messen; bei Bedarf `FineRadius` anheben.

## D) Ankerpunkte der Bergbauschiffe (umgesetzt)

Nutzerwunsch „Ankerpunkte der Miningschiffe“ realistisch. `World/AnchorView.cs`, `World/ShipModels.cs`. Regeln unverändert (Seil ≤ 25 % der
Schiffslänge, Start im vorderen Drittel; Selbsttest-Stufen 96/122/125).

- **Werfer sichtbar:** an jedem `Harpoon_*`-Knoten ein Werfergehäuse (Kasten, Lauf bis zur Mündung, gelber Ring) als eigener Knoten `Launcher_n` am
  Modell (`ShipModels.AddHarpoonLaunchers`, ein geteiltes Netz und Material). Es bleibt sichtbar, auch wenn die Harpune fliegt; die Trosse beginnt an der
  Mündung (wie bisher `AnchorStart`).
- **Harpune:** Kopf aus Spitze, Schaft und drei Widerhaken (Stahl, schwacher Warnschimmer); im Flug angelegt, beim Halten abgespreizt (Kralle im Fels).
- **Trosse:** Röhre entlang einer durchhängenden Kurve (`ImmediateMesh`, ein Zeichenaufruf je Trosse, 8 Abschnitte × 4 Seiten): im Flug locker (16 % der
  Länge), strafft sich zum Einschlag, gehalten fast gerade (2,5 %), beim Zurückschnappen wieder locker. Die Seillänge der Prüfungen bleibt der gerade
  Abstand Mündung → Kopf.
- **Einschlag:** beim ersten Halten einmal Staub (Felsfarbe) und Funken je Einschlagpunkt (`AnchorView.Landings`).

### Vorher/nachher

`--gfx-shots <ordner> --gfx-shots-mining` (`GfxShots.Mining.cs`): Ankertest (Anker fliegt, verankert seitlich/hinten, Nahaufnahme), Gürtel von oben,
Bergbautest (KI-Spitzhacke und KI-Maulwurf verankert), zerbrechender Fels. Bilder: `/home/user/space-adventure-scratch-archiv/grafik/asteroiden/vorher/`,
`…/nachher/`, Gegenüberstellungen `…/vergleich/*.png` (links vorher, rechts nachher). „Vorher“ ist der Stand mit Variante B, aber alten Felsen und Ankern.
