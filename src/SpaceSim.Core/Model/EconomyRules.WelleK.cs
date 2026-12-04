namespace SpaceSim.Core.Model;

/// <summary>
/// Welle K (docs/POLITIK.md und docs/KAMPF.md „Welle K“): Befunde der zweiten Testrunde nach Welle J (fünf Spielerbot-Läufe). Code-Vorgabe AUS = altes
/// Verhalten, die Standardwelt schaltet alles an. Ohne Spielerhandlung (kein Groll, kein Krieg mit dem Spieler, keine Spielerkasse über der Bremse) und ohne
/// dauerhaft unrentablen Stationstyp bleibt die NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- K1: Revanche mit Wirkung ----

    /// <summary>
    /// Ein laufender Krieg des Spielers sperrt den Revanchekrieg nicht mehr (Zweifrontenkrieg); höchstens <see cref="RevengeMaxPlayerWars"/> Kriege des Spielers
    /// zugleich zählen dabei als Grenze. Aus = „Der Spieler führt schon Krieg“ sperrt (Welle J).
    /// </summary>
    public bool RevengeDuringPlayerWar;
    /// <summary>Ein Revanchekrieg wird nur erklärt, solange der Spieler in weniger Kriegen steckt als diese Zahl.</summary>
    public int RevengeMaxPlayerWars = 2;
    /// <summary>
    /// Verbündete zählen mit: zur eigenen Stärke kommt die der verbündeten KI-Fraktionen, und diese treten dem Revanchekrieg bei (Beistand, keine
    /// Kriegskasse, ruft niemanden weiter). Aus = nur die eigene Stärke (Welle J).
    /// </summary>
    public bool RevengeCountsAllies;
    /// <summary>Groll, den jede verbliebene KI-Fraktion bekommt, wenn der Spieler eine Fraktion eingliedert (Angst vor der Supermacht). 0 = aus.</summary>
    public float RevengeAnnexGrievance;
    /// <summary>Ein Revanchekrieg lässt sich frühestens nach so vielen Ticks per Waffenstillstand oder Frieden beenden (auch nicht mit Tribut). 0 = aus.</summary>
    public int RevengeMinTicks;
    /// <summary>Tribut im Revanchekrieg × diesen Faktor (1 = wie jeder Krieg).</summary>
    public float RevengeTributeFactor = 1f;
    /// <summary>Tribut im Revanchekrieg mindestens dieser Anteil der Spielerkasse (0 = aus) — eine reiche Supermacht kauft sich nicht für Kleingeld frei.</summary>
    public float RevengeTributeWalletShare;

    // ---- K2: Endspiel — Fiskalbremse für die Spielerkasse ----

    /// <summary>
    /// Fiskalbremse der Spielerkasse (analog der KI-Steuerbremse von Phase 15): liegt die Spielerkasse über <see cref="PlayerFiscalBrakeFrom"/>, sinkt der
    /// Anteil der Abgaben, der sie erreicht, linear bis 0 bei <see cref="PlayerFiscalBrakeTo"/>. Fremde Zahler zahlen dieselbe Abgabe (der Rest verlässt die
    /// Welt wie bei der KI); die Vermögensabgabe eigener Stationen wird im selben Maß gar nicht erst erhoben — das Geld bleibt in der Stationskasse und
    /// kauft weiter bei den Händlern ein. Aus = keine Bremse.
    /// </summary>
    public bool PlayerFiscalBrake;
    public float PlayerFiscalBrakeFrom = 2_000_000f;
    public float PlayerFiscalBrakeTo = 6_000_000f;

    // ---- K4: Lebenszyklus baut keinen Typ nach, dessen Stationen alle Geld verlieren ----

    /// <summary>
    /// Der Lebenszyklus (und die Umwidmung) baut keinen Stationstyp, von dem mindestens <see cref="BuildSkipUnprofitableMin"/> fertige Stationen stehen und
    /// mehr als <see cref="BuildSkipUnprofitableShare"/> davon länger unrentabel sind (<see cref="Simulation.Profitability.Unprofitable"/>). Gemessen
    /// (Test 24): Farmen wurden bei kurzen Nahrungsspitzen gebaut und nach 40 000 Ticks als unrentabel stillgelegt — 18-mal in einem Lauf. Aus = alt.
    /// </summary>
    public bool BuildSkipUnprofitableType;
    public float BuildSkipUnprofitableShare = 0.5f;
    public int BuildSkipUnprofitableMin = 2;

    /// <summary>
    /// Kassen eigener Spielerstationen sind keine Investoren des Lebenszyklus (sonst baut die KI mit dem Geld des Spielers Spieler-Baustellen, die niemand
    /// fertigstellt). Wichtig mit der Fiskalbremse, die Geld in den Stationen lässt. Aus = alt.
    /// </summary>
    public bool PlayerStationsNoInvest;
}
