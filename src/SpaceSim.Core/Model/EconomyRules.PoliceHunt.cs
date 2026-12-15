namespace SpaceSim.Core.Model;

/// <summary>
/// Polizeijagd auf den gesuchten Spieler (docs/KAMPF.md „Polizeijagd“): Die Polizei greift den Spieler an, sobald er in einem Sektor ist, in dem er gesucht wird —
/// aber nur mit einem Verband, der ihn überwiegt (<see cref="CombatRules.Strength(Ship)"/>-Summe ≥ Faktor × Spielerseite). Ist die Streife im Sektor zu schwach,
/// ruft sie Streifen aus dem Sektor und den Nachbarsektoren zusammen; reicht auch das nicht, beobachtet sie nur. Im Gefecht zieht sie sich bei Unterlegenheit zurück.
/// Code-Vorgabe AUS = alte Festnahme (Welt bitgleich), die Standardwelt schaltet ein.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter.</summary>
    public bool PoliceHunt;
    /// <summary>Mindest-Fahndungsstufe bei der Sektorfraktion.</summary>
    public int PoliceHuntMinLevel = 3;
    /// <summary>Der Polizeiverband muss mindestens diesen Faktor der Spielerseite an Stärke haben, um anzugreifen.</summary>
    public float PoliceHuntStrengthRatio = 1.25f;
    /// <summary>Streifen aus Sektoren bis zu so vielen Sprüngen Entfernung werden zusammengerufen (0 = nur der Sektor).</summary>
    public int PoliceHuntMusterHops = 1;
    /// <summary>Im Gefecht gegen den Spieler zieht sich die Polizei zurück, wenn ihre Seite schwächer ist als dieser Faktor × die Spielerseite (0 = nie).</summary>
    public float PoliceHuntRetreatRatio = 0.5f;
}
