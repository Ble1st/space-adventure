namespace SpaceSim.Core.Model;

/// <summary>
/// Schwenkbereich je Schiffsmodell (docs/SCHIFFE.md „Schwenkbereiche und Turmachsen“). Code-Vorgabe = aus (nur die Werte der Schiffsklasse gelten, Welt bitgleich),
/// die Standardwelt schaltet ein. Gespeichert wie alle Regeln (additiv, v17).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Modelle dürfen Ausrichtung/Halbbogen einzelner Slots über <c>shipModels[].slotArcs</c> von der Klasse abweichen lassen (nur für neu angelegte Schiffe).</summary>
    public bool ModelSlotArcs;
}
