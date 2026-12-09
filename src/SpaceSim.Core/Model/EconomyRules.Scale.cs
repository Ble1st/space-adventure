namespace SpaceSim.Core.Model;

/// <summary>
/// Maßstab (Handy-Test A15: „Schiff fast so groß wie die Stationen, Sonne kleiner als die Hintergrundplaneten, man fliegt einfach in die Sonne“;
/// docs/STATIONEN.md „Größere Stationen“, docs/SCHIFFE.md „Schiffsgrößen“, docs/ERKUNDUNG.md „Sonnen“). Code-Vorgabe = altes Verhalten (Faktor 1,
/// leere Liste, aus), die Standardwelt schaltet es an. Die Faktoren greifen beim Weltaufbau (Stationstyp-Radien, Sonnenradius); gespeichert wird das
/// Ergebnis (Typ-Radius, Sonne), alte Spielstände bleiben, wie sie sind.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Faktor auf den Körperradius der Stationstypen S–XL (Klassenradius bzw. JSON <c>radius</c>) beim Weltaufbau. 1 = wie bisher.</summary>
    public float StationRadiusScale = 1f;
    /// <summary>Faktor auf den Radius der Kleinstationen (XS: Satellit, Plattformen) — kleiner als bei den großen Stationen, damit sie im Verhältnis bleiben.</summary>
    public float SmallStationRadiusScale = 1f;
    /// <summary>
    /// Größenfaktor je Schiffsklasse (S, M, L, XL) auf die halbe Grundlänge 2,4 (Werkzeugreichweite der Bergbauschiffe, Formationsabstand, Darstellung).
    /// Leer = Vorgabe 1 · 1,5 · 2,4 · 3,6 (wie bisher).
    /// </summary>
    public List<float> ShipSizeScales = new();

    /// <summary>
    /// Faktor auf den Sonnenradius beim Weltaufbau. Die Sonne rückt dabei so weit nach außen, dass der Rand ihrer Atmosphäre gleich weit von der
    /// Sektormitte bleibt wie vorher (keine Station, kein Tor, kein Feld gerät in die Atmosphäre). 1 = wie bisher.
    /// </summary>
    public float SunRadiusScale = 1f;
    /// <summary>
    /// Gefährliche Sonne: der Sonnenkörper ist ein hartes Hindernis (Prallen schadet wie ein Fels), die Korona darf das aktive Spielerschiff verglühen
    /// lassen (Hülle 0 → Schiffsverlust wie im Gefecht). Aus = Hülle bleibt in der Korona bei 1 (bisher).
    /// </summary>
    public bool SunLethal;
}
