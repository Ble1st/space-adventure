namespace SpaceSim.Core.Model;

/// <summary>
/// Welle H (drei Sonnet-Spieltests, docs/POLITIK.md und docs/KAMPF.md „Welle H“). Code-Vorgabe AUS = altes Verhalten, die Standardwelt schaltet alles an.
/// Alle drei Regeln betreffen nur den Spieler: ohne Spielerreich, ohne Sperren gegen den Spieler und ohne Angriff auf Spielerbehörden bleibt die NPC-Welt
/// bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ───────── H1: Beziehung kommt vom Boden wieder hoch ─────────

    /// <summary>
    /// Höchstens so viel Ansehen verliert der Spieler je Fraktion und Spieltag (<see cref="DayTicks"/>) durch umkämpfte Sektoren (Grund „player_contest“) —
    /// gleichmäßig auf die Beziehungsschritte verteilt, ohne Zustand. Kleiner als eine Tagesspende, damit Spenden, Aufträge und Frieden die Beziehung wieder
    /// über die Sperrschwellen heben können. 0 = alte Regel (<see cref="ContestOpinionLoss"/> je Schritt und Sektor, ≈ 0,48 je Tag und Sektor).
    /// </summary>
    public float PlayerContestLossPerDay;

    // ───────── H2: Durchgangsrecht trotz Sperren ─────────

    /// <summary>
    /// Außerhalb eines Krieges darf eine Sperre den Spieler nicht ganz abschneiden: (a) in Sektoren mit einer eigenen, fertigen und bezahlten Station des
    /// Spielers wird statt der Abweisung Zoll fällig (auch beladen, auch beim Sprungantrieb); (b) an Toren der Hauptroute (die einen Spannbaum bilden, also jede
    /// Werft erreichen) passiert ein leeres Spielerschiff gegen Zoll statt abgewiesen zu werden — das Embargo für beladene Schiffe bleibt. Schmuggelware bleibt
    /// verboten. Aus = alte Regel.
    /// </summary>
    public bool PlayerTransitRight;

    // ───────── H3: Alarm für Spielerbehörden ─────────

    /// <summary>
    /// Eigene Behörden des Spielers (Hauptquartier, Sektor-HQ, Firmensitz, Büro, Polizeiwache) lösen bei Belagerung Alarm aus (Meldung mit Ort an den
    /// Spieler), heben unter der Hüllenschwelle den Notschild wie Wirtschaftsstationen (<see cref="EconomicEmergencyShield"/>), und eigene Kampfschiffe mit dem
    /// Befehl „Wache“ an einer eigenen Station bis <see cref="PlayerAlarmJumps"/> Sprünge entfernt fliegen hin und verteidigen. Kein Geld aus dem Nichts.
    /// Aus = alte Regel.
    /// </summary>
    public bool PlayerStationAlarm;
    /// <summary>Reichweite (Sprünge) der Wachschiffe, die einer alarmierten Spielerbehörde zu Hilfe kommen.</summary>
    public int PlayerAlarmJumps = 2;
}
