using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Combat;

/// <summary>Stationsverteidigung: die Fraktion kauft für ihre vom Spieler angegriffene Station Polizei nach.</summary>
public sealed record StationDefenseReinforced(FactionId Faction, StationId Station, ShipId Ship, float Price, string Message) : SimEvent;
/// <summary>Stationsverteidigung: nach anhaltender Belagerung erklärt die Besitzerfraktion dem Spieler den Krieg.</summary>
public sealed record StationDefenseWarDeclared(FactionId Faction, StationId Station, string Message) : SimEvent;

/// <summary>
/// Fraktion verteidigt ihre Station gegen den Spieler (docs/KAMPF.md „Stationsverteidigung gegen den Spieler“, Handy-Test). Schalter
/// <see cref="EconomyRules.FactionDefendsStations"/>; drei Bausteine aus vorhandenen Teilen, kein neuer Spielstand:
/// <list type="number">
/// <item><b>Alarm auch für Behörden</b>: belagert ein Spielerschiff eine Station einer NPC-Fraktion (Hauptquartier, Sektor-HQ, Polizeiwache …), läuft der
/// Alarm der Wirtschaftsstationen (<see cref="EconomicHoldout"/>) auch für sie — Polizei und Kriegsschiffe der Fraktion und ihrer Verbündeten bis
/// <see cref="EconomyRules.EconomicAlarmJumps"/> Sprünge fliegen hin, die Belagerungsverstärkung (<see cref="Siege.Reinforce"/>) nimmt sie ins Gefecht.</item>
/// <item><b>Nachkauf</b>: sind weniger als <see cref="EconomyRules.StationDefenseMinDefenders"/> Verteidiger unterwegs oder vor Ort, kauft die Fraktion ein
/// Polizeischiff über den normalen Kauf (<see cref="SecuritySystem.Commission"/>: Werftlager, Preis an die Werft, nur über Reserve und Rücklage) — höchstens
/// einmal je <see cref="EconomyRules.StationDefenseBuyCooldownTicks"/> (Merker <see cref="Actor.LastForceTick"/>). Kein Geld aus dem Nichts; Überzahl baut die
/// Polizei später nach ihrer Regel ab.</item>
/// <item><b>Krieg</b>: dauert die Belagerung durch den Spieler <see cref="EconomyRules.StationDefenseWarTicks"/>, erklärt die Besitzerfraktion (Staat/Gilde,
/// keine Banditen) den Krieg — nur mit <see cref="EconomyRules.AiWarOnPlayer"/>, nicht innerhalb der Friedensabkühlung, nicht über die Grenze der Spielerkriege.</item>
/// </list>
/// Ohne angreifenden Spieler tut nichts davon etwas — die NPC-Welt bleibt unberührt.
/// </summary>
public static class StationDefense
{
    public const int Interval = 20;

    /// <summary>Laufende Belagerung dieser Station mit einem aktiven Spielerschiff auf der Angreiferseite (null = keine; ohne Regel immer null).</summary>
    public static Encounter? PlayerSiege(Universe u, Station st)
    {
        if (!u.Rules.FactionDefendsStations || u.Fights.Count == 0) return null;
        if (Siege.Of(u, st.Id) is not { } e) return null;
        foreach (var p in e.Participants)
            if (p.Active && p.Side == 0 && u.Ships.TryGetValue(p.Ship, out var s) && s.Owner == u.PlayerActor) return e;
        return null;
    }

    /// <summary>Gilt der erweiterte Alarm für diese Station einer Fraktion? (NPC-Fraktion, kein Versteck, keine Baustelle)</summary>
    public static bool Covers(Universe u, Station st, FactionId f) =>
        u.Rules.FactionDefendsStations && u.IsNpcFaction(f) && !LawfulTarget.Lawless(u, st.Owner) && !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t) && !t.Hideout;

    /// <summary>Verteidiger dieser Station: zugeteilte Alarmschiffe plus Polizei/Kriegsschiffe der Besitzerfraktion im Sektor.</summary>
    public static int Defenders(Universe u, Station st, FactionId f)
    {
        int n = 0;
        foreach (var (_, a) in EconomicHoldout.Assignments(u)) if (a.Station == st.Id) n++;
        foreach (var s in u.ShipsById())
            if (s.Sector == st.Sector && s.Controller == Controller.Ai && (ThreatMap.IsPolice(s) || Wars.IsWarship(s)) && u.FactionOf(s) == f && !EconomicHoldout.Assignments(u).ContainsKey(s.Id))
                n++;
        return n;
    }

    /// <summary>Einmal je Takt: Nachkauf und Kriegserklärung für die vom Spieler belagerten Stationen (Stations-Id-Reihenfolge, höchstens eine Erklärung).</summary>
    public static void Step(Universe u)
    {
        var r = u.Rules;
        if (!r.FactionDefendsStations || u.Fights.Count == 0) return;
        bool declared = false;
        foreach (var st in u.StationsById())
        {
            if (u.FactionOf(st) is not { } f || !u.IsNpcFaction(f) || LawfulTarget.Lawless(u, st.Owner) || StationCombat.IsDown(u, st) || PlayerSiege(u, st) is not { } e) continue;
            Reinforce(u, st, f);
            if (!declared && WarIssue(u, st, f, e) is null) { DeclareWar(u, st, f); declared = true; }
        }
    }

    static void Reinforce(Universe u, Station st, FactionId f)
    {
        var r = u.Rules;
        if (!u.Actors.TryGetValue(f, out var actor) || u.Tick - actor.LastForceTick < r.StationDefenseBuyCooldownTicks) return;
        if (Defenders(u, st, f) >= r.StationDefenseMinDefenders) return;
        int police = 0;
        foreach (var s in u.ShipsById()) if (ThreatMap.IsPolice(s) && s.Owner == actor.Id) police++;
        if (police >= r.PoliceMaxPerFaction) { actor.LastForceTick = u.Tick; return; }   // Obergrenze: erst nach der Abklingzeit wieder prüfen
        var ship = SecuritySystem.Commission(u, f);
        actor.LastForceTick = u.Tick;   // auch ohne Kauf (Werft leer, Kasse unter der Rücklage): nicht jeden Takt neu versuchen
        if (ship is null) return;
        string name = u.Factions.TryGetValue(f, out var fa) ? fa.Name : "?";
        u.Events.Publish(new StationDefenseReinforced(f, st.Id, ship.Id, 0f, $"{name} schickt Verstärkung zur Verteidigung von {st.Name}."));
    }

    /// <summary>Warum die Besitzerfraktion (noch) keinen Krieg erklärt (null = sie erklärt ihn jetzt).</summary>
    public static string? WarIssue(Universe u, Station st, FactionId f, Encounter siege)
    {
        var r = u.Rules;
        if (r.StationDefenseWarTicks <= 0 || !r.AiWarOnPlayer || !Wars.Active(u)) return "Kein Krieg gegen den Spieler.";
        if (u.PlayerFaction is not { } me) return "Keine Spielerfraktion.";
        if (!Wars.CanWage(u, f) || Bandits.IsEstablished(u, f)) return "Keine kriegsfähige Fraktion.";
        if (Wars.AtWar(u, f, me)) return "Schon im Krieg.";
        long held = u.Tick - siege.StartTick;
        if (held < r.StationDefenseWarTicks) return $"Belagerung erst {held} Ticks.";
        if (u.PeaceSince.TryGetValue(Wars.Key(f, me), out var peace) && u.Tick - peace < r.PeaceCooldownTicks) return "Frieden ist zu frisch.";
        if (RevengeK.PlayerWarIssue(u, me) is { } busy) return busy;
        return null;
    }

    static void DeclareWar(Universe u, Station st, FactionId f)
    {
        var me = u.PlayerFaction!.Value;
        Wars.Declare(u, f, me);
        string name = u.Factions.TryGetValue(f, out var fa) ? fa.Name : "?";
        u.Events.Publish(new StationDefenseWarDeclared(f, st.Id, $"{name} erklärt dir den Krieg — du belagerst {st.Name}."));
    }
}

/// <summary>Stationsverteidigung (Sicherheitsmodul, Intervall <see cref="StationDefense.Interval"/>): ohne Regel oder ohne Spielerbelagerung nichts.</summary>
public sealed class StationDefenseSystem : ISimSystem
{
    public void Step(Universe u, int dt) => StationDefense.Step(u);
}
