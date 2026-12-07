namespace SpaceSim.Core.Model;

/// <summary>
/// Forschungsboni (docs/FORSCHUNG.md „Forschungsboni“): Projekte mit <c>effects</c> geben ihrer Fraktion Prozent-Boni (Abbau, Nachladen, Schild, Treibstoff,
/// Wartung, Reparatur) und mit „Sprungtechnik“ allen Schiffen einen eingebauten Sprungantrieb. Code-Vorgabe AUS: dann lässt der WorldBuilder alle Projekte
/// mit <c>effects</c> weg (die Welt ist bitgleich zum Stand davor); die Standardwelt schaltet es an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Forschungsboni an (Projekte mit <c>effects</c> werden geladen und wirken).</summary>
    public bool ResearchEffects;
    /// <summary>Obergrenze je Prozent-Bonus (Summe über alle abgeschlossenen Projekte einer Fraktion).</summary>
    public float ResearchEffectCap = 0.3f;
}
