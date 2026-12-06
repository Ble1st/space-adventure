namespace SpaceSim.Core.Model;

/// <summary>
/// Welle R (docs/POLITIK.md „Welle R“): Nachbesserungen nach den Spieltests 63–65. Code-Vorgabe AUS = altes Verhalten (Welle Q), die Standardwelt schaltet
/// alles an. Alles wirkt nur mit Spielerreich, Spielerstationen oder im Endspiel (Händlerfonds, Banditen ohne Sitz) — die NPC-Welt ohne Spieler bleibt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- R1: Stationsausbau ehrlich und lohnend ----

    /// <summary>
    /// R1a: die Ertragsanzeige des Ausbaus rechnet nur dann mit Mehrabsatz, wenn die Station ihre Takte wirklich ausschöpft. Pausiert sie mehr als
    /// <see cref="StationUpgradePausedLimit"/> der Takte (Lager voll, keine Abnahme) bzw. fehlen ihr mehr als <see cref="StationUpgradeStarvedLimit"/> der Takte die
    /// Zutaten, bringt mehr Ausstoß je Takt nichts — die Anzeige sagt das statt einer Stundenzahl. Befund Test 63: die Schätzung (Welle Q) versprach +33 707 Cr/h
    /// über 106 Stationen, gemessen brachte Stufe 1 nichts (Absatz begrenzt). Aus = Welle Q (Obergrenze).
    /// </summary>
    public bool StationUpgradeHonest;
    /// <summary>R1a: Anteil pausierter Takte (1 − Auslastung − Mangel), ab dem der Absatz als begrenzt gilt.</summary>
    public float StationUpgradePausedLimit = 0.15f;
    /// <summary>R1a: Anteil der Takte ohne Zutaten, ab dem der Ausbau als zutatenbegrenzt gilt.</summary>
    public float StationUpgradeStarvedLimit = 0.3f;

    /// <summary>
    /// R1b: echter Nutzen unabhängig vom Absatz — je Ausbaustufe sinkt der Instandhaltungsbedarf einer eigenen Wirtschaftsstation um diesen Anteil (Material,
    /// das die Spielerkasse sonst erstattet, und weniger Verschleiß). Keine Geldschöpfung: gespart wird eigene Ausgabe; höchstens 3 Stufen. 0 = aus.
    /// </summary>
    public float StationUpgradeMaintenanceCut;

    // ---- R2: Schürfer im Endspiel ----

    /// <summary>
    /// R2: Boden des Händlerfonds für die Aufgabe „mine“ (Anteil der Kapazitätsgrenze; 0 = wie Händler <see cref="TraderFundFloorShare"/>). Befund Test 63
    /// (Spielstand 1,2 Mio.): der Fonds kauft auch Schürfer — er blieb aber zu Recht still: 3–5 Schürfer lagen untätig, Erz kostete 0,4–0,6× Basis, die
    /// Abnehmer waren voll oder pausierten (Absatzgrenze, nicht Schiffsmangel). Ein Nachkauf auf 85 % der Grenze hätte nur Schiffe erzeugt, die nach der Schonfrist
    /// als unrentabel gehen. Deshalb tiefer.
    /// </summary>
    public float TraderFundMineFloorShare;
    /// <summary>R2: der Fonds kauft keinen Schürfer, solange irgendein KI-Schürfer seit <see cref="ExpandIdleTicks"/> untätig liegt (auch ein armer).</summary>
    public bool TraderFundMineNeedsWork;

    // ---- R3: Koalition gegen Freunde ----

    /// <summary>
    /// R3: eine KI-Fraktion, deren Beziehung zum Spieler in beide Richtungen die Vertragsschwelle (<see cref="Simulation.TreatyP.MinRelation"/>, 0,45 =
    /// Spendengrenze) erreicht, tritt keiner Koalition bei, verlässt eine bestehende und erklärt keinen Koalitionskrieg — sie bleibt neutral. Befund Test 64:
    /// ein Mitglied mit 0,45 erklärte mit. Aus = Welle M.
    /// </summary>
    public bool CoalitionSparesFriends;

    // ---- R5: Kasse der aufgelösten Bande ----

    /// <summary>
    /// R5: eine etablierte Banditenfraktion ohne Sitz erhält keine Steuern (Mitgliedsfirmen, Schiffe) — sie versickern. Befund Test 65: nach dem Sitzverlust
    /// wuchs die Kasse der Bande von 3 704 auf 1 298 157 Cr, Quelle (Kassenprobe): Vermögensabgabe einer Mitgliedsfirma (≈ 2 Cr/Tick). Aus = altes Verhalten.
    /// </summary>
    public bool BanditNoTaxWithoutSeat;
}
