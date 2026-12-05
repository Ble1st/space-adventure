namespace SpaceSim.Core.Model;

/// <summary>
/// Welle O (docs/POLITIK.md „Welle O“): Fehlerbehebung und Entwurfsentscheidungen nach den Spieltests 41–50. Code-Vorgabe AUS = altes Verhalten, die
/// Standardwelt schaltet alles an. Ohne Spielerreich, Spielerstationen und Spieleraktionen bleibt die NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- A: Fehler ----

    /// <summary>
    /// A1: der Wachstumszähler der Koalition (Welle N B1: Kriege ohne Spielerwachstum, letzte Erklärung) gehört zur jeweiligen Koalition — bei ihrer Bildung
    /// wird er zurückgesetzt, und ein Krieg, der erst nach dem Zerfall endet, zählt für keine Koalition mehr. Vorher zerfiel eine neue Koalition nach ihrem
    /// ersten Krieg mit „2 Koalitionskriege nicht gewachsen“, weil der Zähler aus der früheren stammte. Aus = alt.
    /// </summary>
    public bool CoalitionGrowthPerCoalition;

    // ---- B: Entwurf ----

    /// <summary>
    /// B1: friedlicher Anschluss per Vertrag — eine KI-Staats-/Gildenfraktion mit höchstens <see cref="TreatyMaxSectors"/> eigenen Sektoren, Beziehung
    /// mindestens <see cref="TreatyMinRelation"/> in beide Richtungen und Spielerstärke mindestens <see cref="TreatyStrengthRatio"/> × ihre lässt sich per Comms
    /// eingliedern, auch wenn sie noch Sektoren hält. Nicht im Krieg, nicht in der Koalition, nicht mit einer stärkeren Fraktion verbündet. Aus = nur besiegte.
    /// </summary>
    public bool AnnexTreaty;
    public int TreatyMaxSectors = 2;
    public float TreatyMinRelation = 0.5f;
    public float TreatyStrengthRatio = 3f;
    /// <summary>B1: Baukosten ihrer Regierungsstationen × dieser Faktor kommen auf die Ablöse (dazu ihre Kasse).</summary>
    public float TreatyGovernmentShare = 1f;
    /// <summary>B1: Groll der übrigen Fraktionen nach einem Vertragsanschluss als Anteil des Grolls einer gewöhnlichen Eingliederung (Welle K).</summary>
    public float TreatyGrievanceShare = 0.5f;

    /// <summary>
    /// B2: in einem KI-Sektor, in dem der Spieler mehr fertige Wirtschaftsstationen hat als der Besitzer, zählt jede Spieler-Wirtschaftsstation mit diesem
    /// Faktor Einfluss (die Welle-B-Flutbremse wirkt danach unverändert je Typ). 1 = aus.
    /// </summary>
    public float PlayerEconomyInfluenceFactor = 1f;

    /// <summary>
    /// B3a: Strafexpedition — erhebt eine etablierte Banditenfraktion Zoll oder eine Sperre (in ihrem Sektor stets Zoll Stufe 1), ist ein Angriff des Spielers
    /// auf ihren Sitz und ihre Werke kein Verbrechen (keine Fahndung, kein Ansehensverlust) — eine Kriegserklärung an Gesetzlose gibt es nicht. Aus = alt
    /// (jeder Stationsangriff außerhalb eines Kriegs war „assault_station“ bei den Banditen).
    /// </summary>
    public bool BanditPunitiveExpedition;

    /// <summary>
    /// B3b: Werftregale, deren Ziel nie unter diese Untergrenze fällt (Leerlauf-Rabatt von Punkt 12 senkt das Ziel sonst auf 1) — für die Bauteile des
    /// Bauschiffs. Leer = aus.
    /// </summary>
    public List<string> YardKeepConstructionKeys = new();
    /// <summary>B3b: Untergrenze der Regalziele in <see cref="YardKeepConstructionKeys"/> an Werften (≥ Typziel).</summary>
    public float YardKeepConstructionTarget = 0f;

    /// <summary>
    /// B4a: Händlerzuschuss aus dem Händlerfonds — liegt der Median der Kassen freier KI-Händler unter <see cref="TraderGrantMedian"/>, bekommen die
    /// ärmsten bis <see cref="EconomyRules.NewShipStartCredits"/>, höchstens <see cref="TraderGrantPerDay"/> Cr je Tag, nur aus dem Fonds (kein neues Geld).
    /// </summary>
    public bool TraderFundGrants;
    public float TraderGrantMedian = 1500f;
    public float TraderGrantPerDay = 20000f;

    /// <summary>
    /// B4b: Endspiel-Werften — gehört eine Werft dem Spieler oder gibt es keine KI-Staats-/Gildenfraktion mehr, steigen ihre Modulregalziele auf mindestens
    /// <see cref="EndgameYardModuleTarget"/>, damit Modulwerke weiter Nachfrage sehen und produzieren. 0 = aus.
    /// </summary>
    public float EndgameYardModuleTarget = 0f;

    /// <summary>
    /// B5a: Prestigebauten — Ausbau der eigenen Sektorbehörde (bis <see cref="PrestigeCosts"/>.Count Stufen): je Stufe Einfluss +<see cref="PrestigeInfluence"/>
    /// für den Spieler im Sektor, Grundschutz +<see cref="PrestigeSecurity"/> und Haltevorsprung +<see cref="PrestigeHoldMargin"/>. Leer = aus.
    /// </summary>
    public List<float> PrestigeCosts = new();
    public float PrestigeInfluence = 1f;
    public float PrestigeSecurity = 0.3f;
    public float PrestigeHoldMargin = 0.05f;

    /// <summary>
    /// B5b: Forschung für Geld — der Spieler kauft <see cref="ResearchBuyPoints"/> Forschungspunkte für seine eigene Fraktion zu
    /// <see cref="ResearchCreditsPerPoint"/> × <see cref="ResearchBuyFactor"/> je Punkt. 0 = aus.
    /// </summary>
    public float ResearchBuyFactor = 0f;
    public float ResearchBuyPoints = 500f;

    /// <summary>
    /// B5c: Ausbau eigener Wirtschaftsstationen — Stufe n kostet Baukosten × <see cref="StationUpgradeCosts"/>[n−1] (Senke) und erhöht Ein- und Ausgabe je
    /// Zyklus um <see cref="StationUpgradeProduction"/> je Stufe. Leer = aus.
    /// </summary>
    public List<float> StationUpgradeCosts = new();
    public float StationUpgradeProduction = 0.25f;
}
