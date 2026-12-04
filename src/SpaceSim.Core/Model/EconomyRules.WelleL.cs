namespace SpaceSim.Core.Model;

/// <summary>
/// Welle L (docs/POLITIK.md „Welle L“): Entscheidungen des Nutzers zu den offenen Fragen aus Welle K. Code-Vorgabe AUS = altes Verhalten, die Standardwelt
/// schaltet alles an. Ohne Spielerreich (keine Sektoren, keine Spielerkasse über der Bremse, kein Groll, keine Büros in Spielersektoren) bleibt die
/// NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- L1: Händlerfonds ----

    /// <summary>
    /// Händlerfonds: der Anteil der Sektorsteuern im Spielergebiet, der bisher wegen <see cref="PlayerSectorTaxShare"/> und der Spieler-Fiskalbremse
    /// versickerte, fließt in einen Fonds (kein neues Geld). Fällt die Handels- oder Bergbaukapazität eines Kartenteils unter
    /// <see cref="TraderFundFloorShare"/> (0 = <see cref="FleetTreasuryFloorShare"/>) und kann dort kein Schiff der Aufgabe kaufen, kauft der Fonds freie
    /// Ersatzschiffe (Besitzer Freie Kapitäne, Startkapital aus dem Fonds) — wenn der Teil überwiegend dem Spieler gehört oder keine KI-Fraktion zahlen kann.
    /// Die Spielerkasse kauft dann nie mehr KI-Händler. Aus = alt.
    /// </summary>
    public bool TraderFund;
    /// <summary>Höchststand des Fonds; was darüber hinaus käme, versickert wie bisher.</summary>
    public float TraderFundMax = 500_000f;
    /// <summary>Kapazitätsanteil, unter dem der Fonds kauft (0 = <see cref="FleetTreasuryFloorShare"/>).</summary>
    public float TraderFundFloorShare;

    // ---- L2: Fiskalbremse relativ zum Reichtum der KI-Fraktionen ----

    /// <summary>
    /// Die Schwellen der Spieler-Fiskalbremse (<see cref="PlayerFiscalBrake"/>) folgen dem Reichtum der KI-Fraktionen statt fester Beträge: Bezugswert =
    /// max(reichste KI-Kasse, Zielkasse der KI-Steuerbremse = Geldmenge × <see cref="TreasuryTargetShare"/> ÷ KI-Fraktionen); die Bremse beginnt bei
    /// <see cref="PlayerFiscalRelFrom"/> × Bezugswert und ist voll bei <see cref="PlayerFiscalRelTo"/> ×. Ohne KI-Fraktion gelten die festen Schwellen. Aus = fest.
    /// </summary>
    public bool PlayerFiscalRelative;
    public float PlayerFiscalRelFrom = 8f;
    public float PlayerFiscalRelTo = 25f;

    // ---- L3: Revanche nur mit Flotte ----

    /// <summary>
    /// Ein Revanchekrieg wird nur erklärt, wenn die Fraktion mindestens ein kampffähiges Kriegs- oder Polizeischiff hat (Kampffähigkeit, Hülle ab
    /// <see cref="RetreatHull"/>) oder eines aus dem verfügbaren Geld über der Kriegskasse kaufen kann. Aus = nur die Stärke (Welle J/K).
    /// </summary>
    public bool RevengeNeedsFleet;

    // ---- L4: Büros in Spielersektoren ----

    /// <summary>
    /// KI-Fraktionen und Firmen dürfen Büros in Sektoren des Spielers gründen (Beziehung beider Richtungen ≥ <see cref="OfficeMinRelation"/>, kein Krieg, keine
    /// Fehde, keine durchgesetzte Sperre gegen sie). Solche Büros zählen keinen Einfluss, solange der Sektor dem Spieler gehört (sie kippen den Besitz nie).
    /// Der Spieler kann sie per Comms ausweisen. Aus = nur Sektoren anderer KI-Fraktionen (Punkt 9).
    /// </summary>
    public bool OfficesInPlayerSectors;
    /// <summary>Beziehungsverlust zum Gründer beim Ausweisen eines Büros.</summary>
    public float OfficeExpelRelationLoss = 0.03f;
    /// <summary>So lange gründet der ausgewiesene Gründer im selben Sektor kein neues Büro.</summary>
    public int OfficeExpelBanTicks = 48_000;
    /// <summary>Platzmiete je Spieltag, die ein fremdes Büro im Spielersektor an die Spielerkasse zahlt (aus der Kasse des Gründers; kann er nicht zahlen, schließt es).</summary>
    public float OfficeRentPerDay;
}
