namespace SpaceSim.Core.Model;

/// <summary>
/// Kampf nach dem Handy-Test (docs/KAMPF.md „Lebhafte Manöver und Stationsverteidigung“): lebhafte NPC-Manöver im räumlichen Gefecht und eine Fraktion, die ihre
/// Station gegen den Spieler verteidigt. Code-Vorgabe = alte Regel (alles aus), die Standardwelt schaltet ein. Gespeichert wie alle Regeln (additiv, v17).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Lebhafte Manöver: NPC-Schiffe im räumlichen Gefecht fliegen Angriffsläufe (heran, abdrehen, die Flanke wechseln), weichen unter Beschuss seitlich aus,
    /// halten beim Abdrehen den Bug (und damit die ausgerichtete Schildseite) zum Gegner und wechseln das Ziel nach der Bedrohung. Kein Zufall: die Abwechslung
    /// kommt aus Schiffs-Id und Tick.
    /// </summary>
    public bool CombatManeuvers;
    /// <summary>Länge eines Manöverzyklus (Anflug, Abdrehen, Flanke) in Ticks; jedes Schiff ist um einen festen Teil versetzt.</summary>
    public int ManeuverPeriodTicks = 48;
    /// <summary>Anteil des Zyklus für den Angriffslauf (heran auf <see cref="ManeuverRunDistance"/> × Wunschabstand).</summary>
    public float ManeuverRunShare = 0.4f;
    /// <summary>Anteil des Zyklus für das Abdrehen (schräg weg, Bug bleibt zum Gegner).</summary>
    public float ManeuverBreakShare = 0.2f;
    /// <summary>Angriffslauf bis auf diesen Anteil des Wunschabstands.</summary>
    public float ManeuverRunDistance = 0.6f;
    /// <summary>Haken unter Beschuss: die Ausweichrichtung wechselt alle so viele Ticks.</summary>
    public int ManeuverJinkTicks = 6;
    /// <summary>Seitlicher Anteil des Tempos beim Ausweichen.</summary>
    public float ManeuverJinkShare = 0.35f;

    /// <summary>
    /// Fraktion verteidigt ihre Station gegen den Spieler: auch Regierungsstationen rufen Polizei und Kriegsschiffe aus der Nähe (Alarm wie bei
    /// Wirtschaftsstationen), fehlen Verteidiger, kauft die Fraktion aus ausgebbarem Geld Polizei nach, und nach einer anhaltenden Belagerung erklärt sie dem
    /// Spieler den Krieg (nur mit <see cref="AiWarOnPlayer"/>).
    /// </summary>
    public bool FactionDefendsStations;
    /// <summary>So viele Verteidiger (unterwegs oder vor Ort) soll eine vom Spieler angegriffene Station haben, sonst wird nachgekauft.</summary>
    public int StationDefenseMinDefenders = 3;
    /// <summary>Höchstens ein Nachkauf je Fraktion in so vielen Ticks (über <see cref="Actor.LastForceTick"/>).</summary>
    public int StationDefenseBuyCooldownTicks = 2400;
    /// <summary>Nach so vielen Ticks Belagerung durch den Spieler erklärt die Besitzerfraktion den Krieg (0 = nie).</summary>
    public int StationDefenseWarTicks = 1200;
}
