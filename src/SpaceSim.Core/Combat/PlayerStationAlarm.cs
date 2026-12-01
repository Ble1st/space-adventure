using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Combat;

/// <summary>
/// Welle H (3): Alarm für Spielerbehörden (<see cref="EconomyRules.PlayerStationAlarm"/>). Befund der Spieltests: die KI-Marine nahm ungeschützte Behörden
/// des Spielers (HQ, Sektor-HQ, Firmensitz) in 5000 Ticks, die Flotte stand woanders und erfuhr nichts davon. Drei Teile, alle ohne Zufall und ohne Geld:
/// <list type="bullet">
/// <item><b>Meldung</b>: der Beginn einer Belagerung und jeder Treffer halten den Alarm (<see cref="StationCondition.AlarmUntil"/>); ein neuer Alarm meldet
/// <see cref="StationAlarmRaised"/> mit Ort und der Zahl der Wachschiffe, die kommen.</item>
/// <item><b>Notschild</b>: dieselbe Regel wie bei Wirtschaftsstationen (<see cref="EconomicHoldout.AfterHit"/>).</item>
/// <item><b>Verteidiger</b>: eigene Kampfschiffe mit dem Befehl „Wache“ an einer eigenen Station bis <see cref="EconomyRules.PlayerAlarmJumps"/> Sprünge
/// entfernt fliegen zur alarmierten Behörde (<see cref="RedirectFor"/>, im Wache-Ausführer) und treten im Sektor dem Gefecht auf der Seite der Station bei
/// (<see cref="JoinDefenders"/>, aus <see cref="Siege.Reinforce"/>).</item>
/// </list>
/// </summary>
public static class PlayerStationAlarm
{
    /// <summary>Eigene, fertige Behörde des Spielers (Regierungsart außer Forschung und Kleinstation), Regel an.</summary>
    public static bool Covers(Universe u, Station st) =>
        u.Rules.PlayerStationAlarm && st.Owner == u.PlayerActor && !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t)
        && t.Government is not (GovernmentKind.None or GovernmentKind.Research or GovernmentKind.Outpost);

    /// <summary>Läuft der Alarm dieser Spielerbehörde?</summary>
    public static bool Alarmed(Universe u, Station st) => Covers(u, st) && st.Condition is { } c && c.AlarmUntil > u.Tick && !StationCombat.IsDown(u, st);

    /// <summary>Die Behörde wird angegriffen (Beginn der Belagerung, jeder Treffer): Alarm verlängern, ein neuer Alarm meldet sich mit Ort.</summary>
    public static void OnAttacked(Universe u, Station st)
    {
        if (!Covers(u, st)) return;
        var c = st.Condition ??= new StationCondition();
        bool fresh = c.AlarmUntil <= u.Tick;
        c.AlarmUntil = u.Tick + Math.Max(1, u.Rules.EconomicAlarmTicks);
        if (!fresh) return;
        int n = Responders(u, st).Count;
        string where = u.Sectors.TryGetValue(st.Sector, out var sec) ? sec.Name : "?";
        string msg = n > 0
            ? $"Alarm: deine Behörde {st.Name} ({where}) wird angegriffen — {n} Wachschiff{(n == 1 ? "" : "e")} unterwegs"
            : $"Alarm: deine Behörde {st.Name} ({where}) wird angegriffen — keine Wachschiffe in der Nähe";
        u.Events.Publish(new StationAlarmRaised(st.Id, st.Sector, st.Owner, n, msg));
    }

    /// <summary>Eigenes, verteidigungsfähiges Wachschiff des Spielers (nicht das aktive Schiff, bewaffnet, Einsatzregeln Verteidigen/Angriff, genug Hülle).</summary>
    static bool CanDefend(Universe u, Ship s) =>
        s.Owner == u.PlayerActor && s.Id != u.PlayerShip && s.Command is GuardCommand && s.Has(Capability.Combat)
        && s.Engagement is Engagement.Defend or Engagement.Attack && s.Hull >= u.Rules.EscortRetreatHull * s.MaxHull && !u.Fights.IsEngaged(s.Id);

    /// <summary>Alarmierte Spielerbehörde, zu der dieses Wachschiff fliegen soll (nächste nach Sprüngen, dann Id); null = keine.</summary>
    public static Station? RedirectFor(Universe u, Ship s)
    {
        if (!u.Rules.PlayerStationAlarm || !CanDefend(u, s)) return null;
        if (s.Command is not GuardCommand g || !u.Stations.TryGetValue(g.Station, out var home) || home.Owner != u.PlayerActor) return null;
        var from = ThreatMap.Where(u, s).Sector;
        Station? best = null; int bestHops = int.MaxValue;
        foreach (var st in u.StationsById())
        {
            if (!Alarmed(u, st)) continue;
            int hops = from == st.Sector ? 0 : u.CachedRoute(from, st.Sector, GateAccess.ProfileOf(u, s))?.Count ?? -1;
            if (hops < 0 || hops > Math.Max(0, u.Rules.PlayerAlarmJumps)) continue;
            if (hops < bestHops) { best = st; bestHops = hops; }
        }
        return best;
    }

    /// <summary>Wachschiffe, die zu dieser Behörde kommen (für die Meldung).</summary>
    public static List<Ship> Responders(Universe u, Station st)
    {
        var list = new List<Ship>();
        if (!Covers(u, st)) return list;
        foreach (var s in u.ShipsById())
            if (s.Owner == u.PlayerActor && RedirectFor(u, s) is { } t && t.Id == st.Id) list.Add(s);
        return list;
    }

    /// <summary>
    /// Aus <see cref="Siege.Reinforce"/>: eigene Wachschiffe im Sektor einer belagerten Spielerbehörde treten auf der Seite der Station bei (Begleittaktik).
    /// </summary>
    public static void JoinDefenders(Universe u, Encounter e)
    {
        if (!u.Rules.PlayerStationAlarm || e.Station.Value == 0 || !u.Stations.TryGetValue(e.Station, out var st) || !Covers(u, st)) return;
        int n = 0;
        foreach (var s in u.ShipsById())
        {
            if (!CanDefend(u, s) || ThreatMap.Where(u, s).Sector != e.Sector) continue;
            float x = e.StationX - 10f - n * Reinforcements.HelperGap;
            var at = e.Spatial ? CombatSpace.Clear(u, e.Sector, CombatSpace.Around(st.Position, s.Position, st.Radius + 15f)) : (Vec2?)null;
            if (e.Of(s.Id) is { Active: false } old && old.Side == 1)
            {
                Engage.Rejoin(u, e, old, s);
                old.X = x;
                if (at is { } ap) { old.Pos = old.PrevPos = ap; s.Position = ap; }
            }
            else Engage.Join(u, e, s, 1, CombatTactics.Escort, x, at);
            n++;
        }
    }
}
