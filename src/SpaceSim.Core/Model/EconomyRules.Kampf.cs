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
    /// Flug und Feuer frei (kein Kreisen): leichte Schiffe fliegen Anflug – Vorbeiflug – Strecke – Wende – neuer Anflug (der Bug zeigt beim Anflug zum Ziel,
    /// beim Vorbeiflug geradeaus, sie fliegen immer in Blickrichtung); schwere Schiffe (Masse ab <see cref="StrafeHeavyMass"/>) gehen frontal heran und
    /// bleiben nah. Aus = altes Verhalten (Angriffslauf, Abdrehen, Kreisen). Nur mit <see cref="CombatManeuvers"/>. Kein Zufall.
    /// </summary>
    public bool StrafeRuns;

    /// <summary>
    /// Einfacher Kampf (Stufe A, docs/KAMPF.md „Verfolgen und Schießen“): im Spielersektor kein eigener Gefechtsmodus — Angreifer verfolgen ihr Ziel mit
    /// der Folge-Logik und schießen, sobald es im Schusswinkel und in Reichweite liegt; die Warnphase ist nur eine kurze Funkmeldung (Ergeben/Zahlen über
    /// Funk), die Ansicht blendet den Gefechtsmodus aus. Andere Sektoren rechnen unverändert auf der Abstandslinie. Aus = bisheriges Verhalten.
    /// </summary>
    public bool SimpleCombat;
    /// <summary>Stufe A: Zeit zwischen Funkwarnung (Piratenüberfall) und Angriff in Ticks (20 = 5 s); nur mit <see cref="SimpleCombat"/>. „Hinhalten“ verlängert um die Hälfte.</summary>
    public int SimpleCombatWarningTicks = 20;
    /// <summary>
    /// Gefechte dauern, bis sie entschieden sind (Stufe A, Nutzerentscheidung): kein Abbruch nach <see cref="CombatMaxTicks"/>/<see cref="NavalBattleMaxTicks"/>, sondern
    /// bis eine Seite aufgibt, flieht oder vernichtet ist bzw. die belagerte Station kapituliert, fällt oder erobert wird. Gegen unentscheidbare Gefechte:
    /// kein Treffer über <see cref="CombatStalemateTicks"/> (Pattsituation, keiner kann feuern oder treffen) und die Notgrenze <see cref="CombatDecidedMaxTicks"/>.
    /// Aus = bisherige Höchstdauer.
    /// </summary>
    public bool CombatUntilDecided;
    /// <summary>Ohne Treffer so lange (Ticks, 480 = 120 s) endet das Gefecht als „stalemate“ (nur mit <see cref="CombatUntilDecided"/>).</summary>
    public int CombatStalemateTicks = 480;
    /// <summary>Notgrenze der Gefechtsdauer mit <see cref="CombatUntilDecided"/> (Ticks, 14400 = 1 h), falls Treffer fallen, aber nichts entscheiden (Reparatur gleicht aus).</summary>
    public int CombatDecidedMaxTicks = 14400;
    /// <summary>
    /// Panzerung fängt höchstens diesen Anteil eines Treffers ab (nach dem Schild): Abzug = min(fester Abzug, Rest × Anteil). Kleine schnelle Waffen
    /// verlieren so nicht mehr fast alles an dicker Panzerung; gilt für Schiffe, Stationen und Tore. 0 = aus (alte Regel, bit-identisch).
    /// </summary>
    public float ArmorMaxShare;
    /// <summary>Gesamtmasse, ab der ein Schiff frontal statt im Vorbeiflug kämpft.</summary>
    public float StrafeHeavyMass = 25f;
    /// <summary>Vorbeiflug: so nah (Anteil des Wunschabstands) fliegt das Schiff gerade durch, ohne zum Ziel zu drehen.</summary>
    public float StrafePassShare = 0.3f;
    /// <summary>Strecke nach dem Vorbeiflug bis zur Wende (Anteil des Wunschabstands).</summary>
    public float StrafeExtendShare = 1.3f;
    /// <summary>Tempo in der Wende (Anteil des Höchsttempos).</summary>
    public float StrafeTurnSpeedShare = 0.6f;

    /// <summary>
    /// Längere Gefechte zwischen Schiffen: Schaden aus Schüssen und Raketen auf ein Schiff wird mit diesem Faktor multipliziert (Stationen und Tore
    /// unberührt). 1 = wie bisher.
    /// </summary>
    public float ShipDamageFactor = 1f;
    /// <summary>Raketen fliegen so viel schneller (Flugtempo = missileSpeed × Faktor; Reichweite und Treffer unverändert). 1 = wie bisher.</summary>
    public float MissileSpeedFactor = 1f;
    /// <summary>Zusätzlicher Faktor, wenn das getroffene Schiff schwer ist (Masse ab <see cref="StrafeHeavyMass"/>): Fregatten und Schlachtschiffe halten länger aus.</summary>
    public float HeavyShipDamageFactor = 1f;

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
