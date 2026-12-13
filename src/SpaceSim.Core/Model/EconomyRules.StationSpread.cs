namespace SpaceSim.Core.Model;

/// <summary>
/// Stationsabstand (Nutzerwunsch: „Stationen in einem Sektor nicht so nah beieinander, Piratenverstecke weit weg von der Sektormitte, Abstandsgrenze
/// verdoppeln“; docs/STATIONEN.md „Stationsabstand“). Code-Vorgabe aus = alte Positionen und alte Abstände (bitgleich), Standardwelt an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Schalter: Startstationen der Welt werden nach dem Aufbau auseinandergerückt (Mindestlücke zwischen den Rümpfen = <see cref="StationGapFactor"/> × 20),
    /// Piratenverstecke liegen mindestens <see cref="HideoutOuterShare"/> × Platzierungsradius von der Sektormitte entfernt; neue Stationen (Lebenszyklus,
    /// Spielerbau, Kleinstellungen) halten dieselbe Lücke, neue Verstecke/Banditensitze werden am Rand gebaut.
    /// </summary>
    public bool StationSpread;
    /// <summary>Faktor auf die Lücke zwischen zwei Stationsrümpfen (Rand zu Rand, vorher 20, bei Kleinstellungen 15). Nur mit <see cref="StationSpread"/> wirksam.</summary>
    public float StationGapFactor = 2f;
    /// <summary>Mindestabstand der Piratenverstecke von der Sektormitte als Anteil der halben Platzierungsfläche (150 × Maßstab).</summary>
    public float HideoutOuterShare = 0.7f;

    /// <summary>
    /// Mindestlücke zwischen den Rümpfen der Startstationen der Welt (Rand zu Rand). Die Weltdatei hält schon 49–55 (kleinste Lücke in Delta/Vesta/Aurelia
    /// bei Maßstab 3–4), die verdoppelte Grenze für neue Stationen (40) hätte dort nichts bewegt; darum liegt die Startlücke höher.
    /// </summary>
    public float StartStationGap = 80f;

    /// <summary>
    /// Mindestlücke (Rand zu Rand) zwischen einem Piratenversteck und jeder anderen Station (Nutzerwunsch „Verstecke weit weg“); neue Stationen halten sie zu
    /// Verstecken ebenfalls. 0 = keine eigene Grenze. Nur mit <see cref="StationSpread"/> wirksam.
    /// </summary>
    public float HideoutGap;

    /// <summary>Wirksamer Lückenfaktor (1 bei ausgeschaltetem Schalter).</summary>
    public float EffectiveGapFactor => StationSpread ? MathF.Max(1f, StationGapFactor) : 1f;
}
