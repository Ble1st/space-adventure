namespace SpaceSim.Core.Model;

/// <summary>
/// Welle N (docs/POLITIK.md und docs/KAMPF.md „Welle N“): Fehlerbehebungen und Entwurfsentscheidungen nach den Spieltests 30–34. Code-Vorgabe AUS = altes
/// Verhalten, die Standardwelt schaltet alles an. Ohne Spielerreich, Spielerkrieg und eingegliederte KI-Fraktionen bleibt die NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- A: Fehler ----

    /// <summary>
    /// A1: Wachen (<c>GuardCommand</c>) einer Station stehen nur Schiffen bei, die ihnen nicht feindlich sind (gleicher Besitzer oder kein Krieg und keine
    /// feindliche Beziehung), und treten einer Belagerung nie auf der Angreiferseite bei — stattdessen verteidigen sie die belagerte Station ihres Besitzers.
    /// Vorher zählte jede Wache im Sektor als Begleitschutz jedes Teilnehmers, auch des KI-Angreifers: ein Seite-0-Schiff des Stationsbesitzers ließ die
    /// Station als „erobert“ gelten, die Belagerung endete nach 0 Ticks und der Angreifer startete neu (bis 8700 Starts eines Leviathans). Aus = alt.
    /// </summary>
    public bool GuardsSideAware;

    /// <summary>A2: kein Revanchekrieg einer Fraktion, die schon mit dem Spieler im Krieg ist (vorher: der laufende Krieg wurde zurückgegeben, der Groll verbraucht, die Meldung falsch).</summary>
    public bool RevengeChecksWar;

    /// <summary>
    /// A3: Haltefrist eines Sektors nach einem Besitzwechsel zwischen Spieler und KI: innerhalb dieser Ticks wechselt der Sektor über den Einfluss nur zurück,
    /// wenn der jetzige Besitzer keinen Einfluss mehr hat (Kapitulation, Zerstörung). 0 = aus.
    /// </summary>
    public int PlayerSectorHoldTicks;
    /// <summary>A3: zusätzlicher Vorsprung, den ein Herausforderer zwischen Spieler und KI über <see cref="OwnerSwitchMargin"/> hinaus braucht. 0 = aus.</summary>
    public float PlayerSectorHoldMargin;

    /// <summary>
    /// A4: Polizei, Marine (außerhalb der Bauaufträge) und Piraten kaufen keine Großkampfschiff-Modelle (<see cref="CapitalModels"/>) — Großkampfschiffe
    /// entstehen nur über Bauaufträge (Welle E) bis zur Obergrenze. Aus = alt (die Polizei kaufte Leviathane ohne Auftrag).
    /// </summary>
    public bool PoliceNoCapital;

    /// <summary>A5: der Sektor der Person (<see cref="Universe.PlayerSector"/>) folgt dem aktiven Schiff, solange sie an Bord ist (auch wenn es einen Befehl ausführt).</summary>
    public bool PlayerSectorFollowsShip;

    /// <summary>
    /// A6: die Konkurrenzsperre (Welle B, <see cref="PlayerContestLockLevel"/>) gilt nur, solange die Beziehung des Besitzers zum Spieler unter diesem Wert
    /// liegt; Grund „player_contest“ statt „relation“. Eine reine Konkurrenzsperre hält den Spieler nicht vom Bauen in einem Sektor ab, in dem er schon eine
    /// Station oder Baustelle hat. Wert ≥ 1 = aus (alte Regel: immer).
    /// </summary>
    public float PlayerContestLockMaxRelation = 1f;

    // ---- B: Entwurf ----

    /// <summary>
    /// B1: die Koalition erklärt nur noch Krieg, wenn der Spieler seit der letzten gemeinsamen Erklärung gewachsen ist (mehr Sektoren oder höherer Anteil), und
    /// zerfällt nach <see cref="CoalitionStaleWars"/> Koalitionskriegen, an deren Ende der Spieler nicht größer war als bei der Erklärung. Aus = alt.
    /// </summary>
    public bool CoalitionNeedsGrowth;
    public int CoalitionStaleWars = 2;

    /// <summary>
    /// B2: besiegt der Spieler eine Fraktion selbst (im Krieg mit ihm, oder er nahm ihr letztes Gebiet), darf die KI sie erst nach
    /// <see cref="PlayerAnnexPriorityTicks"/> eingliedern; die Frist der KI (<see cref="AiAnnexGraceTicks"/>) beginnt, wenn eine eingliedernde KI-Fraktion
    /// auftritt (vorher: ab dem Besiegtsein — eine Fraktion, die erst später zahlen konnte, gliederte ohne Vorwarnung ein). Aus = alt.
    /// </summary>
    public bool PlayerAnnexPriority;
    public int PlayerAnnexPriorityTicks = 2400;

    /// <summary>
    /// B3a: fehlt einem Kartenteil mit Wirtschaft eine funktionsfähige Werft (Schiffshändler mit Bausatz-Rezept; Spielerwerften zählen) länger als
    /// <see cref="YardRescueTicks"/>, entsteht eine — bezahlt vom Händlerfonds, sonst von einem Investor der gewöhnlichen Ziehung, auch ohne KI-Fraktion.
    /// Fertig gebaut (wie der Direktbau des Lebenszyklus), damit sie ohne Bauschiffe entsteht. Aus = alt.
    /// </summary>
    public bool YardRescue;
    public int YardRescueTicks = 2400;
    /// <summary>B3a: Betriebsgeld der neuen Werft aus derselben Quelle (Anteil ihres Betriebskapitals).</summary>
    public float YardRescueCashShare = 0.5f;

    /// <summary>B3b: der Händlerfonds kauft Händler auch an einer Spielerwerft, die nur Bausatz und Teile hat — zum Materialwert an die Werft.</summary>
    public bool TraderFundPlayerYards;

    /// <summary>
    /// B3c: eigene Wirtschaftsstationen des Spielers mit leerer Kasse bekommen Betriebsgeld aus der Spielerkasse bis <see cref="PlayerStationOperatingShare"/> ×
    /// Betriebskapital, höchstens <see cref="PlayerStationOperatingPerDay"/> je Station und Tag, nie unter den Vorrat der Behörden (Welle C).
    /// </summary>
    public bool PlayerStationOperating;
    public float PlayerStationOperatingShare = 0.5f;
    public float PlayerStationOperatingPerDay = 1500f;

    /// <summary>
    /// B4: die relativen Fiskalschwellen (Welle L) folgen dem Bezugswert nur langsam (höchstens <see cref="PlayerFiscalFollowPerDay"/> je Spieltag in jede
    /// Richtung) und bleiben stehen, wenn keine KI-Fraktion mehr da ist — kein Sprung auf feste 3/10 Mio. und keiner nach oben, wenn Fraktionen eingegliedert
    /// werden. Mitgeführt erst, sobald dem Spieler ein Sektor gehört. Aus = alt.
    /// </summary>
    public bool PlayerFiscalSmooth;
    public float PlayerFiscalFollowPerDay = 0.1f;
}
