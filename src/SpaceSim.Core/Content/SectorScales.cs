namespace SpaceSim.Core.Content;

/// <summary>
/// Spannen der Sektor-Maßstäbe (Runde "Sektorgröße ×2"): jeder Sektor hat einen eigenen, festen Maßstab.
/// Standardwelt: einmal ausgewürfelt (Python <c>random.Random(6161).uniform(6, 16)</c>, eine Nachkommastelle, in Sektorreihenfolge)
/// und als Zahl in default-world.json geschrieben. Zufallsuniversum: je Welt neu aus dem Seed, gleiche Spanne.
/// </summary>
public static class SectorScales
{
    /// <summary>Untere Grenze der Spanne (wirtschaftende und Sprungsektoren der Standardwelt: 6,1–15,2).</summary>
    public const float Min = 6f;
    /// <summary>Obere Grenze der Spanne.</summary>
    public const float Max2 = 16f;
    /// <summary>Sprungsektoren ohne Tore des Zufallsuniversums (klein: nur Sprungantrieb erreicht sie).</summary>
    public const float JumpMin = 6f, JumpMax = 10f;
    /// <summary>Harte Grenze der Inhaltsprüfung (<c>sectors[].scale</c>).</summary>
    public const float Max = 20f;
}
