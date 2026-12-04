using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.PlayerBot;

/// <summary>Test 32: Belagerungsschleife. Lauf ohne Bot ab Spielstand; je Belagerungsstart Angreiferschiff, Modell, Rolle, Hülle, NeedsBase, Befehl,
/// Ausgang (CombatExited) und Dauer der Belagerung; zusammengefasst je Schiff.</summary>
static class SiegeLoopProbe
{
    public static void Run(Universe u, Pilot pilot, Action<string> P, int ticks)
    {
        var starts = new Dictionary<long, int>();
        var exits = new Dictionary<string, int>();
        var encStart = new Dictionary<int, long>();
        var durations = new List<long>();
        int shown = 0;
        u.Events.Raised += e =>
        {
            switch (e)
            {
                case SiegeStarted ss:
                    encStart[ss.Encounter] = u.Tick;
                    var enc = u.Fights.Encounters.FirstOrDefault(f => f.Id == ss.Encounter);
                    if (enc is null) return;
                    foreach (var p in enc.Participants.Where(p => p.Side == 0))
                    {
                        starts[p.Ship.Value] = starts.GetValueOrDefault(p.Ship.Value) + 1;
                        if (shown < 60 && u.Ships.TryGetValue(p.Ship, out var s))
                        {
                            shown++;
                            var st = u.Stations.TryGetValue(ss.Station, out var sx) ? sx : null;
                            P($"[{u.Tick}] Start Enc{ss.Encounter} #{s.Id.Value} {s.ModelKey} Rolle {s.Role} Hülle {s.Hull / s.MaxHull:0.00} NeedsBase {NavySystem.NeedsBase(u, s)} Raketen fehlen {s.Systems.MissilesMissing:0}/{s.Stats.MissileCapacity:0} Krüppel {NpcRepair.Crippled(u, s)} Befehl {s.Command?.GetType().Name} Ziel {st?.Name} Abstand {(st is null ? -1 : Vec2.Distance(s.Position, st.Position)):0} Reichweite? Teilnehmer {enc.Participants.Count}: {string.Join(", ", enc.Participants.Select(q => $"#{q.Ship.Value} S{q.Side} {q.Tactic} {(u.Ships.TryGetValue(q.Ship, out var qs) ? qs.ModelKey + "/" + qs.Owner.Value : "?")}"))} Station Zustand {(st?.Condition is { } c ? $"dis {c.Disabled}" : "null")} Defends {SpaceSim.Core.Combat.SiegeTargets.Defends(u, enc)} Spatial {enc.Spatial} Besitzer {st?.Owner.Value}");
                        }
                    }
                    break;
                case CombatExited ce:
                    var k = $"{ce.Role} {ce.Exit}";
                    exits[k] = exits.GetValueOrDefault(k) + 1;
                    if (shown < 120 && starts.ContainsKey(ce.Ship.Value)) { shown++; P($"[{u.Tick}]   Ausgang Enc{ce.Encounter} #{ce.Ship.Value} {ce.Role} {ce.Exit}"); }
                    break;
                case EncounterEnded ee when encStart.TryGetValue(ee.Encounter, out var t0):
                    durations.Add(u.Tick - t0); encStart.Remove(ee.Encounter);
                    if (shown < 140) { shown++; var en3 = u.Fights.Encounters.FirstOrDefault(f => f.Id == ee.Encounter); P($"[{u.Tick}]   Ende Enc{ee.Encounter} {ee.Outcome} Ticks {ee.Ticks} Teilnehmer: {(en3 is null ? "(weg)" : string.Join(", ", en3.Participants.Select(q => $"#{q.Ship.Value} S{q.Side} {q.Tactic} {q.Exit} aktiv {q.Active} own {q.Owner.Value} {(u.Ships.TryGetValue(q.Ship, out var qq) ? qq.ModelKey + " Rolle " + qq.Role + " Befehl " + qq.Command?.GetType().Name + " Sektor " + qq.Sector.Value + " Hülle " + (qq.Hull / qq.MaxHull).ToString("0.00") : "?")}")))} | {ee}"); }
                    break;
            }
        };
        pilot.Runner.Run(u, ticks);
        P($"Belagerungsstarts je Angreiferschiff: {string.Join(" ", starts.OrderByDescending(k => k.Value).Take(15).Select(k => $"#{k.Key}:{k.Value}({(u.Ships.TryGetValue(new ShipId((int)k.Key), out var s) ? s.ModelKey + " " + (s.Hull / s.MaxHull).ToString("0.00") : "weg")})"))}");
        P($"Ausgänge: {string.Join(" ", exits.OrderByDescending(k => k.Value).Select(k => k.Key + ":" + k.Value))}");
        if (durations.Count > 0) P($"Belagerungsdauer: n {durations.Count}, Median {durations.OrderBy(x => x).ElementAt(durations.Count / 2)}, Anteil ≤2 Ticks {durations.Count(d => d <= 2) * 100 / durations.Count} %");
    }
}
