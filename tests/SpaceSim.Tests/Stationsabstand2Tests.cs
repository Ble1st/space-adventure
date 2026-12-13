using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Combat;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>Stationsabstand, zweite Stufe (docs/STATIONEN.md „Stationsabstand 2“): große Lücken, Verstecke weit weg von Mitte, Start und anderen Stationen.</summary>
public class Stationsabstand2Tests
{
    readonly ITestOutputHelper _out;
    public Stationsabstand2Tests(ITestOutputHelper output) => _out = output;

    static string Dump(Universe u, string label)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"== {label}");
        foreach (var s in u.Sectors.Values.OrderBy(x => x.Id.Value))
        {
            float min = float.MaxValue, half = StationPlacement.HalfArea(s);
            var l = s.Stations.Select(id => u.Stations[id]).ToList();
            for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++) min = MathF.Min(min, Vec2.Distance(l[i].Position, l[j].Position) - l[i].Radius - l[j].Radius);
            var hide = l.Where(st => StationSpread.IsHideout(u, st)).ToList();
            string h = string.Join(" ", hide.Select(st => $"[V r/halb {st.Position.Length / half:0.00} nächste {l.Where(o => o != st).Select(o => Vec2.Distance(o.Position, st.Position) - o.Radius - st.Radius).DefaultIfEmpty(-1).Min():0}" +
                (u.Ships.TryGetValue(u.PlayerShip, out var ps) && ps.Sector == s.Id ? $" Start {Vec2.Distance(ps.Position, st.Position):0}" : "") + "]"));
            sb.AppendLine($"{s.Name,-14} scale {s.Scale:0.0} halb {half:0} n {l.Count,2} min Lücke {(min > 1e9 ? -1 : min):0.0} {h}");
        }
        return sb.ToString();
    }

    static Universe Std(bool on = true, string? start = "fighter")
    {
        var def = TestWorlds.Def(); def.Rules!.StationSpread = on; def.Rules.EscortClearance = on;
        if (on) { def.Rules.StationGapFactor = 8f; def.Rules.StartStationGap = 200f; def.Rules.HideoutGap = 300f; }
        return WorldBuilder.Build(def, 1, start);
    }

    static float MinGap(Universe u, Sector s)
    {
        float min = float.MaxValue;
        var l = s.Stations.Select(id => u.Stations[id]).ToList();
        for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++) min = MathF.Min(min, Vec2.Distance(l[i].Position, l[j].Position) - l[i].Radius - l[j].Radius);
        return min;
    }

    static void CheckHideouts(Universe u, float gap)
    {
        foreach (var s in u.Sectors.Values)
        {
            var l = s.Stations.Select(id => u.Stations[id]).ToList();
            foreach (var h in l.Where(x => StationSpread.IsHideout(u, x)))
            {
                Assert.True(h.Position.Length >= 0.7f * StationPlacement.HalfArea(s) - 0.01f, $"{s.Name}: {h.Name} zu nah an der Mitte");
                foreach (var o in l.Where(x => x != h))
                {
                    float g = Vec2.Distance(h.Position, o.Position) - h.Radius - o.Radius;
                    // zwei Verstecke/Banditensitz-Werke desselben Besitzers dürfen dichter liegen (eigener Haufen)
                    if (o.Owner == h.Owner) continue;
                    Assert.True(g >= gap - 0.5f, $"{s.Name}: Versteck {h.Name} nur {g:0} von {o.Name}");
                }
            }
        }
    }

    [Fact]
    public void StandardWelt_GrosseLuecken_VerstecktWeitWeg()
    {
        var u = Std();
        Assert.Equal(200f, u.Rules.StartStationGap);
        int wide = 0;
        foreach (var s in u.Sectors.Values)
        {
            if (s.Stations.Count < 2) continue;
            float g = MinGap(u, s);
            Assert.True(g >= 75f, $"{s.Name}: {g}");
            if (g >= 150f) wide++;
        }
        Assert.True(wide >= 7, $"Sektoren mit Lücke >= 150: {wide}");
        CheckHideouts(u, 300f);
    }

    [Fact]
    public void Zufallswelt_24Sektoren_GrosseLuecken_VerstecktWeitWeg()
    {
        foreach (ulong seed in new ulong[] { 7, 11 })
        {
            var def = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = seed, Sectors = 24 });
            Assert.True(def.Rules!.StationSpread);
            var u = WorldBuilder.Build(def, 1, null);
            int wide = 0, n = 0;
            foreach (var s in u.Sectors.Values)
            {
                if (s.Stations.Count < 2) continue;
                n++;
                float g = MinGap(u, s);
                Assert.True(g >= 60f, $"Seed {seed} {s.Name}: {g}");
                if (g >= 150f) wide++;
            }
            Assert.True(wide * 2 >= n, $"Seed {seed}: nur {wide} von {n} Sektoren mit Lücke >= 150");
            CheckHideouts(u, 300f);
        }
    }

    [Fact]
    public void NeueStation_HaeltGrosseLuecke_UndVersteckAbstand()
    {
        var u = Std();
        foreach (var s in u.Sectors.Values.OrderBy(x => x.Id.Value))
        {
            if (StationLifecycleSystem.FindFreeSpot(u, s, 15f) is not { } pos) continue;
            foreach (var id in s.Stations)
            {
                var o = u.Stations[id];
                float g = Vec2.Distance(pos, o.Position) - 15f - o.Radius;
                Assert.True(g >= (StationSpread.IsHideout(u, o) ? 300f : 160f) - 0.01f, $"{s.Name}: {g}");
            }
        }
    }

    [Fact]
    public void SchalterAus_AlteWerte()
    {
        var u = Std(false);
        Assert.False(u.Rules.EscortClearance);
        Assert.Equal(1f, u.Rules.EffectiveGapFactor);
        Assert.Equal(0f, StationSpread.HideGap(u));
    }

    static Universe CarrierWorld()
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.Carriers = true; def.Rules.EscortClearance = true;
        return WorldBuilder.Build(def, 1, "carrier");
    }

    [Fact]
    public void Traeger_JaegerStartenAusserhalbDesRumpfes_FolgenNieImRumpf()
    {
        var u = CarrierWorld();
        var c = u.Ships[u.PlayerShip];
        Assert.True(SpaceSim.Core.Combat.Carriers.TryLaunch(u, c, out var msg), msg);
        var fighters = SpaceSim.Core.Combat.Carriers.Launched(u, c.Id);
        Assert.NotEmpty(fighters);
        float need(Ship f) => ShipStandoff.HalfLength(u, c) + ShipStandoff.HalfLength(u, f);
        foreach (var f in fighters) Assert.True(Vec2.Distance(f.Position, c.Position) >= need(f), $"Start im Rumpf: {Vec2.Distance(f.Position, c.Position)} < {need(f)}");
        // Träger fährt im selben Sektor ein Stück: Jäger bleiben draußen (kein Einschleusen) und kommen dem Rumpf nie näher als die halben Längen
        var ev = new List<SpaceSim.Core.Events.SimEvent>(); u.Events.Raised += ev.Add;
        var runner = new SimulationRunner();
        Assert.True(SpaceSim.Core.Simulation.Travel.Start(u, c, c.Sector, c.Position + new Vec2(220f, 0f), 6f));
        float min = float.MaxValue;
        for (int i = 0; i < 700; i++)
        {
            runner.Step(u);
            if (c.Transit is null) break;   // danach kann das Szenario (Überfall nach 60 s) die Jäger regulär zurückrufen
            foreach (var f in fighters)
            {
                Assert.True(u.Ships.ContainsKey(f.Id), $"Jäger wurde bei Fahrt im Sektor eingeschleust (Tick {i}, Träger Transit {c.Transit is not null} Sektor {c.Sector} angedockt {c.DockedAt.Value}): " + string.Join(",", ev.OfType<SpaceSim.Core.Events.CarrierFighterDocked>().Select(e => e.Reason)));
                var pos = SpaceSim.Core.Simulation.Materializer.Snapshot(u, c.Sector, u.Tick).FirstOrDefault(x => x.Id == f.Id);
                var cp = SpaceSim.Core.Simulation.Materializer.Snapshot(u, c.Sector, u.Tick).FirstOrDefault(x => x.Id == c.Id);
                if (pos.Id.Value != 0 && cp.Id.Value != 0) min = MathF.Min(min, Vec2.Distance(pos.Position, cp.Position) - need(f));
            }
        }
        Assert.True(min > -0.5f, $"Jäger flog in den Rumpf: {min}");
    }

    [Fact]
    public void Folgen_HaeltRumpfabstand_ZumGrossenZiel()
    {
        var u = CarrierWorld();
        var c = u.Ships[u.PlayerShip];
        var model = u.ShipModels["falcon"];
        var cls = u.ShipClasses[model.ClassKey];
        var at = u.StationsById().First(s => !s.IsBuildSite);
        var f = ShipPurchase.Create(u, u.NewShipId(), model.Key, cls.Slots, model.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
        f.DockedAt = default; f.Sector = c.Sector; f.Position = c.Position + new Vec2(120f, 0f);
        u.AddShip(f);
        Assert.True(Commands.Give(u, f, new FollowCommand(c.Id), out var msg, ignoreCapacity: true), msg);
        var runner = new SimulationRunner();
        float need = ShipStandoff.HalfLength(u, c) + ShipStandoff.HalfLength(u, f);
        for (int i = 0; i < 400; i++) runner.Step(u);
        Assert.True(Vec2.Distance(f.Position, c.Position) >= need, $"{Vec2.Distance(f.Position, c.Position)} < {need}");
        Assert.True(Vec2.Distance(f.Position, c.Position) <= need + 40f);
    }

    [Fact]
    public void Momentaufnahme_HatKeineLueckeAmReiseende()
    {
        var u = CarrierWorld();
        var c = u.Ships[u.PlayerShip];
        var model = u.ShipModels["falcon"];
        var cls = u.ShipClasses[model.ClassKey];
        var at = u.StationsById().First(s => !s.IsBuildSite);
        var f = ShipPurchase.Create(u, u.NewShipId(), model.Key, cls.Slots, model.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
        f.DockedAt = default; f.Sector = c.Sector; f.Position = c.Position + new Vec2(60f, 0f);
        u.AddShip(f);
        Assert.True(SpaceSim.Core.Simulation.Travel.Start(u, f, c.Sector, f.Position + new Vec2(50f, 0f), 8f));
        double end = f.Transit!.ArrivalTick;
        foreach (double t in new[] { end - 0.5, end, end + 0.3, end + 0.99 })
            Assert.Contains(SpaceSim.Core.Simulation.Materializer.Snapshot(u, c.Sector, t), x => x.Id == f.Id);
    }

    [Fact]
    public void Messung()
    {
        foreach (var on in new[] { false, true })
        {
            var def = TestWorlds.Def(); def.Rules!.StationSpread = on;
            _out.WriteLine(Dump(WorldBuilder.Build(def, 1, "fighter"), $"Standardwelt Jäger spread={(on ? "an" : "aus")}"));
        }
        foreach (var on in new[] { false, true })
        {
            var def = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 7, Sectors = 24 }); def.Rules!.StationSpread = on;
            _out.WriteLine(Dump(WorldBuilder.Build(def, 1, null), $"Zufallswelt 24 Sektoren Seed 7 spread={(on ? "an" : "aus")}"));
        }
    }
}
