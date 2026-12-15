using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Polizeijagd (Schalter <see cref="EconomyRules.PoliceHunt"/>, docs/KAMPF.md „Polizeijagd auf den gesuchten Spieler“). Betritt der Spieler einen Sektor, in dem er gesucht
/// wird (Fahndungsstufe ≥ <see cref="EconomyRules.PoliceHuntMinLevel"/> bei der Sektorfraktion), prüft die Polizei ihre Stärke: sie greift nur an, wenn der Verband
/// in Reichweite die Spielerseite um <see cref="EconomyRules.PoliceHuntStrengthRatio"/> überwiegt (Stärke wie <see cref="CombatRules.Strength(Ship)"/>). Reicht die Streife
/// im Sektor nicht, werden Streifen aus dem Sektor und den Nachbarsektoren (bis <see cref="EconomyRules.PoliceHuntMusterHops"/> Sprünge) zu einem Verband zusammengerufen
/// (<see cref="GoToCommand"/>); schaffen auch alle zusammen es nicht, beobachtet sie nur. Rein aus gespeichertem Zustand abgeleitet (kein eigener Zustand, kein Zufall).
/// </summary>
public static class PoliceHunt
{
    /// <summary>Ergebnis der Lagebeurteilung.</summary>
    public sealed record Plan(List<Ship> Ready, List<Ship> Coming, float Need, float Have, float ReadyStrength)
    {
        /// <summary>Alle zusammen (mit den herbeigerufenen) überwiegen den Spieler.</summary>
        public bool Enough => Have >= Need;
        /// <summary>Schon die Streifen in Reichweite überwiegen ihn: Angriff.</summary>
        public bool Attack => Enough && ReadyStrength >= Need && Ready.Count > 0;
    }

    /// <summary>Spielerseite: das aktive Schiff und seine bewaffneten, nicht angedockten Schiffe im selben Sektor.</summary>
    public static float PlayerSide(Universe u, Ship player)
    {
        float s = CombatRules.Strength(player);
        foreach (var id in u.Tracker.ParkedIn(player.Sector).OrderBy(i => i.Value))
            if (id != player.Id && u.Ships.TryGetValue(id, out var o) && o.Owner == player.Owner && o.Transit is null && o.DockedAt.Value == 0 && !o.IsDerelict && o.Stats.WeaponPower > 0f)
                s += CombatRules.Strength(o);
        return s;
    }

    /// <summary>Ist die Jagd für diesen Sektor/Spieler aktiv (Schalter, Fahndungsstufe)?</summary>
    public static bool IsWanted(Universe u, Ship player, Sector sector) =>
        u.Rules.PoliceHunt && Simulation.Wanted.LevelOf(u, player.Owner, sector.Owner) >= u.Rules.PoliceHuntMinLevel;

    static IEnumerable<SectorId> Neighbours(Universe u, Sector sector, int hops)
    {
        var seen = new HashSet<SectorId> { sector.Id };
        var frontier = new List<SectorId> { sector.Id };
        for (int h = 0; h < hops; h++)
        {
            var next = new List<SectorId>();
            foreach (var sid in frontier.OrderBy(s => s.Value))
            {
                if (!u.Sectors.TryGetValue(sid, out var sec)) continue;
                foreach (var gid in sec.Gates)
                    if (u.Gates.TryGetValue(gid, out var g) && g.Open && !g.Wormhole && u.Gates.TryGetValue(g.Target, out var far) && seen.Add(far.Sector)) next.Add(far.Sector);
            }
            foreach (var s in next.OrderBy(s => s.Value)) yield return s;
            frontier = next;
        }
    }

    static bool Usable(Universe u, Ship s, FactionId faction) =>
        ThreatMap.IsPolice(s) && u.FactionOf(s) == faction && !u.Fights.IsEngaged(s.Id) && !s.Emergency && !PoliceCommands.NeedsBase(u, s) && s.Command is not (ReturnCommand or PursueCommand);

    /// <summary>Lagebeurteilung: Streifen im Sektor (nach Entfernung zum Spieler), dann aus Nachbarsektoren, bis die Stärke reicht (höchstens ein Verband).</summary>
    public static Plan Assess(Universe u, Ship player, Sector sector)
    {
        var r = u.Rules;
        float need = r.PoliceHuntStrengthRatio * PlayerSide(u, player);
        float range = r.PoliceResponseRange;
        var here = new List<(Ship S, float D)>();
        foreach (var id in u.Tracker.ParkedIn(sector.Id).Concat(u.Tracker.TransitIn(sector.Id)).Distinct().OrderBy(i => i.Value))
        {
            if (!u.Ships.TryGetValue(id, out var s) || !Usable(u, s, sector.Owner)) continue;
            var (where, pos) = ThreatMap.Where(u, s);
            if (where != sector.Id) continue;
            here.Add((s, Vec2.Distance(pos, player.Position)));
        }
        var ready = new List<Ship>(); var coming = new List<Ship>();
        float have = 0f, readyStrength = 0f;
        int max = Math.Max(1, r.SquadronMaxMembers);
        foreach (var (s, d) in here.OrderBy(h => h.D).ThenBy(h => h.S.Id.Value))
        {
            if (ready.Count + coming.Count >= max) break;
            float st = CombatRules.Strength(s);
            have += st;
            if (range <= 0f || d <= range) { ready.Add(s); readyStrength += st; } else coming.Add(s);
        }
        if (have < need && r.PoliceHuntMusterHops > 0)
            foreach (var sid in Neighbours(u, sector, r.PoliceHuntMusterHops))
            {
                foreach (var id in u.Tracker.ParkedIn(sid).Concat(u.Tracker.TransitIn(sid)).Distinct().OrderBy(i => i.Value))
                {
                    if (have >= need || ready.Count + coming.Count >= max) break;
                    if (!u.Ships.TryGetValue(id, out var s) || !Usable(u, s, sector.Owner) || ThreatMap.Where(u, s).Sector != sid) continue;
                    coming.Add(s); have += CombatRules.Strength(s);
                }
                if (have >= need) break;
            }
        return new Plan(ready, coming, need, have, readyStrength);
    }

    /// <summary>Zusammenrufen: die noch nicht in Reichweite stehenden Mitglieder fliegen zu einem Sammelpunkt nahe beim Spieler (je Mitglied ein <see cref="GoToCommand"/>).</summary>
    public static int Muster(Universe u, Ship player, Sector sector, Plan plan)
    {
        float standoff = (u.Rules.PoliceResponseRange > 0f ? u.Rules.PoliceResponseRange * 0.5f : 300f);
        var dir = player.Position.Length > 1f ? player.Position * (-1f / player.Position.Length) : new Vec2(1f, 0f);   // zur Sektormitte hin
        var point = player.Position + dir * standoff;
        int n = 0;
        foreach (var s in plan.Coming)
        {
            if (s.Command is GoToCommand g && g.Sector == sector.Id && g.Station.Value == 0) continue;   // läuft schon
            if (PoliceCommands.Give(u, s, new GoToCommand(sector.Id, point, default))) n++;
        }
        return n;
    }

    /// <summary>Ein herbeigerufenes Mitglied wartet im Sektor des Spielers (Befehl „Hinfliegen“ dorthin, oder nach der Ankunft ohne Befehl), statt von der Streifenzuweisung weggeschickt zu werden.</summary>
    public static bool Holding(Universe u, Ship police)
    {
        if (!u.Rules.PoliceHunt || !u.Ships.TryGetValue(u.PlayerShip, out var player) || !u.Sectors.TryGetValue(ThreatMap.Where(u, player).Sector, out var sector)) return false;
        if (sector.Owner != u.FactionOf(police) || Simulation.Wanted.LevelOf(u, player.Owner, sector.Owner) < u.Rules.PoliceHuntMinLevel) return false;
        if (police.Command is GoToCommand g) return g.Sector == sector.Id && g.Station.Value == 0;
        return police.Command is null && police.Transit is null && police.Sector == sector.Id && police.DutySector != sector.Id;
    }

    /// <summary>Im Gefecht gegen den Spieler: ist die Polizeiseite so unterlegen, dass sie sich zurückzieht?</summary>
    public static bool ShouldRetreat(Universe u, Encounter e, CombatParticipant self)
    {
        float ratio = u.Rules.PoliceHuntRetreatRatio;
        if (!u.Rules.PoliceHunt || ratio <= 0f || e.Cause is not (EncounterCause.Intercept or EncounterCause.Arrest) || e.Victim != u.PlayerShip && e.Of(u.PlayerShip) is not { Active: true }) return false;
        float own = Combat.CombatSense.SideStrength(u, e, self.Side), enemy = Combat.CombatSense.SideStrength(u, e, 1 - self.Side);
        return enemy > 0f && own < ratio * enemy;
    }
}
