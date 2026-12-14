namespace SpaceSim.Core.Model;

/// <summary>
/// Abweichende Ausrüstung neuer KI-Schiffe (docs/SCHIFFE.md „Abweichende Ausrüstung der KI“). Code-Vorgabe AUS = bitgleiche Welt (kein Zufallswurf),
/// die Standardwelt schaltet es an. Betrifft nur KI-Schiffe; Spielerschiffe, Startpakete und Bauaufträge des Spielers bleiben unverändert.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter: ein neues KI-Schiff bekommt mit <see cref="ShipVariantChance"/> einzelne Module gegen passende andere getauscht (Reaktor, Antrieb, Waffe, Schild, Panzerung, Speicher, Abbauwerkzeug).</summary>
    public bool ShipVariants;

    /// <summary>Chance je neuem KI-Schiff auf eine abweichende Ausrüstung (0..1).</summary>
    public float ShipVariantChance = 0.3f;

    /// <summary>Höchstzahl getauschter Slots je Schiff (mindestens 1 bei Treffer; gewürfelt 1..Wert).</summary>
    public int ShipVariantMaxSlots = 2;

    /// <summary>Größte Stufendifferenz zwischen Standard- und Ersatzmodul (|Δ Stufe| ≤ Wert).</summary>
    public int ShipVariantTierSpan = 1;
}
