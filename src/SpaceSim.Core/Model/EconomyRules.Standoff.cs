namespace SpaceSim.Core.Model;

/// <summary>
/// Begleiter-Abstand (Handytest: „Beim Entsenden der Jäger vom Albatros clippen diese immer wieder in den Albatros“): Folger/Eskorten fliegen nur bis an
/// die Rumpfkante ihres Ziels (halbe Länge beider Schiffe + Lücke), gestartete Bordjäger erscheinen außerhalb des Trägerumrisses, und ein Träger, der im
/// selben Sektor fährt, schleust seine Jäger nicht mehr ein (nur beim Verlassen des Sektors und beim Andocken). Code-Vorgabe aus (bitgleich), Standardwelt an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Schalter: Rumpfabstand für Folgen/Eskorte, Startring außerhalb des Rumpfes, kein Einschleusen bei Fahrt im selben Sektor.</summary>
    public bool EscortClearance;
    /// <summary>Lücke zwischen den Rümpfen (Rand zu Rand) beim Folgen und beim Start aus dem Träger.</summary>
    public float EscortClearGap = 6f;
}
