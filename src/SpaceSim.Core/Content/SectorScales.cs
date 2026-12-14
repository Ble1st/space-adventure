namespace SpaceSim.Core.Content;

/// <summary>
/// Spannen der Sektor-Maßstäbe (Runde "Sektorgröße", Spanne 4–11 nach Nutzerentscheidung "Kleiner"): jeder Sektor hat einen eigenen, festen Maßstab.
/// Standardwelt: einmal ausgewürfelt (Python <c>random.Random(4411).uniform(4, 11)</c>, eine Nachkommastelle, in Sektorreihenfolge)
/// und als Zahl in default-world.json geschrieben. Zufallsuniversum: je Welt neu aus dem Seed, gleiche Spanne.
/// </summary>
public static class SectorScales
{
    /// <summary>Untere Grenze der Spanne (Standardwelt: 4,2–10,4).</summary>
    public const float Min = 4f;
    /// <summary>Obere Grenze der Spanne.</summary>
    public const float Max2 = 11f;
    /// <summary>Sprungsektoren ohne Tore des Zufallsuniversums (klein: nur Sprungantrieb erreicht sie).</summary>
    public const float JumpMin = 4f, JumpMax = 10f;
    /// <summary>Harte Grenze der Inhaltsprüfung (<c>sectors[].scale</c>).</summary>
    public const float Max = 20f;
}
