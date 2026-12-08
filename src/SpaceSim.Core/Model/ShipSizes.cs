namespace SpaceSim.Core.Model;

/// <summary>
/// Schiffsgrößen (docs/SCHIFFE.md „Schiffsgrößen“): eine Regel für Kern und Ansicht. Halbe Länge = <see cref="BaseHalfLength"/> × Größenfaktor der Klasse
/// (<see cref="EconomyRules.ShipSizeScales"/>, Vorgabe 1 · 1,5 · 2,4 · 3,6). Davon hängen die Werkzeugreichweite der Bergbauschiffe, der Formationsabstand
/// und der Modellmaßstab der Ansicht ab.
/// </summary>
public static class ShipSizes
{
    public const float BaseHalfLength = 2.4f;
    static readonly float[] Defaults = { 1f, 1.5f, 2.4f, 3.6f };

    static int Index(SlotSize s) => s switch { SlotSize.S => 0, SlotSize.M => 1, SlotSize.L => 2, SlotSize.XL => 3, _ => 0 };

    /// <summary>Größenfaktor der Klasse (Regel, sonst Vorgabe).</summary>
    public static float Scale(EconomyRules? r, SlotSize s)
    {
        int i = Index(s);
        if (r is not null && r.ShipSizeScales.Count > i && r.ShipSizeScales[i] > 0f) return r.ShipSizeScales[i];
        return Defaults[i];
    }

    /// <summary>Halbe Schiffslänge der Klasse in Welteinheiten.</summary>
    public static float HalfLength(EconomyRules? r, SlotSize s) => BaseHalfLength * Scale(r, s);

    /// <summary>Formationsabstand der Klasse (bisher S 7 · M 10 · L 16 · XL 24; wächst mit dem Größenfaktor).</summary>
    public static float FormationGap(EconomyRules? r, SlotSize s)
    {
        float old = s switch { SlotSize.S => 7f, SlotSize.M => 10f, SlotSize.L => 16f, _ => 24f };
        return old * Scale(r, s) / Defaults[Index(s)];
    }
}
