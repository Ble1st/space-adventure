using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Events;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>Maßstab (Handy-Test A15): größere Stationen, gespreizte Schiffsklassen, große und gefährliche Sonne (docs/STATIONEN.md, SCHIFFE.md, ERKUNDUNG.md).</summary>
public class SkalierungTests
{
    readonly ITestOutputHelper _out;
    public SkalierungTests(ITestOutputHelper o) => _out = o;

    /// <summary>Rücknahme für die Referenz-Hash-Tests: Faktoren 1, Sonne harmlos wie vorher.</summary>
    internal static void RevertScale(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.StationRadiusScale = 1f; r.SmallStationRadiusScale = 1f; r.ShipSizeScales = new();
        RevertSun(def);
    }

    /// <summary>Nur die Sonne zurück (Radius, Lage, Schaden, Hitze wie vorher).</summary>
    internal static void RevertSun(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.SunRadiusScale = 1f; r.SunLethal = false;
        var d = new EconomyRules();
        r.SunHullPerSecond = d.SunHullPerSecond; r.SunHeatMax = d.SunHeatMax;
    }

    static Universe World(Action<WorldDef>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def);
        return WorldBuilder.Build(def);
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn()
    {
        var code = new EconomyRules();
        Assert.Equal(1f, code.StationRadiusScale); Assert.Equal(1f, code.SunRadiusScale); Assert.False(code.SunLethal); Assert.Empty(code.ShipSizeScales);
        var u = World();
        Assert.True(u.Rules.StationRadiusScale >= 3f && u.Rules.SunLethal);
        var off = World(RevertScale);
        Assert.Equal(15f, off.StationTypes["steelworks"].Radius);
        Assert.Equal(15f * u.Rules.StationRadiusScale, u.StationTypes["steelworks"].Radius, 3);
    }

    [Fact]
    public void Standardwelt_GrosseStationen_UeberlappenNichts()
    {
        var u = World();
        var bad = new List<string>();
        foreach (var sec in u.Sectors.Values)
        {
            var sts = sec.Stations.Select(i => u.Stations[i]).ToList();
            for (int i = 0; i < sts.Count; i++)
            {
                var a = sts[i];
                for (int j = i + 1; j < sts.Count; j++)
                    if (Vec2.Distance(a.Position, sts[j].Position) < a.Radius + sts[j].Radius + 10f) bad.Add($"{sec.Name}: {a.Name} ↔ {sts[j].Name} {Vec2.Distance(a.Position, sts[j].Position):0} < {a.Radius + sts[j].Radius + 10f:0}");
                foreach (var g in sec.Gates)
                    if (Vec2.Distance(a.Position, u.Gates[g].Position) < a.Radius + 35f) bad.Add($"{sec.Name}: {a.Name} ↔ Tor {g.Value}");
                foreach (var rock in sec.Asteroids)
                    if (Vec2.Distance(a.Position, rock.Position) < a.Radius + rock.Radius) bad.Add($"{sec.Name}: {a.Name} ↔ Fels {rock.Id}");
            }
        }
        float minSlack = float.MaxValue;
        foreach (var sec in u.Sectors.Values)
            foreach (var a in sec.Stations.Select(i => u.Stations[i]))
                foreach (var b2 in sec.Stations.Select(i => u.Stations[i]).Where(b2 => b2.Id.Value > a.Id.Value))
                    minSlack = MathF.Min(minSlack, Vec2.Distance(a.Position, b2.Position) - a.Radius - b2.Radius);
        _out.WriteLine($"kleinster Abstand zweier Stationsrümpfe: {minSlack:0}");
        foreach (var b in bad) _out.WriteLine(b);
        Assert.Empty(bad);
    }

    [Fact]
    public void Schiffsgroessen_EineRegel_KernWerkzeugUndFormation()
    {
        var u = World();
        Assert.Equal(2.4f, ShipSizes.HalfLength(u.Rules, SlotSize.S), 3);
        Assert.True(ShipSizes.HalfLength(u.Rules, SlotSize.XL) >= 5f * ShipSizes.HalfLength(u.Rules, SlotSize.S));
        Assert.Equal(8.64f, ShipSizes.HalfLength(null, SlotSize.XL), 3);   // Vorgabe wie bisher
        var model = u.ShipModels["strip_miner"];
        var s0 = ShipPurchase.Create(u, u.NewShipId(), model.Key, u.ShipClasses[model.ClassKey].Slots, model.Fit, ShipRole.Miner, Controller.Ai, u.FreeActor, u.Stations.Values.First(), 0f);
        u.AddShip(s0);
        Assert.Equal(ShipSizes.HalfLength(u.Rules, SlotSize.L), SpaceSim.Core.Mining.ContactMining.ToolReach(s0, u), 3);
        Assert.Equal(16f * ShipSizes.Scale(u.Rules, SlotSize.L) / 2.4f, ShipSizes.FormationGap(u.Rules, SlotSize.L), 3);
    }

    [Fact]
    public void Sonne_Groesser_RueckteNachAussen_NichtsInDerAtmosphaere()
    {
        var on = World();
        var off = World(d => RevertSun(d));
        foreach (var sec in on.Sectors.Values)
        {
            var sun = sec.Sun!; var old = off.Sectors[sec.Id].Sun!;
            Assert.Equal(old.Radius * on.Rules.SunRadiusScale, sun.Radius, 2);
            Assert.True(sun.Position.Length > old.Position.Length, sec.Name);
            float atm = Suns.AtmosphereRadius(on.Rules, sun) + on.Rules.SunClearance;
            foreach (var id in sec.Stations) Assert.True(Vec2.Distance(on.Stations[id].Position, sun.Position) >= atm + on.Stations[id].Radius, sec.Name);
            foreach (var g in sec.Gates) Assert.True(Vec2.Distance(on.Gates[g].Position, sun.Position) >= atm + 10f, sec.Name);
        }
    }

    [Fact]
    public void Sonne_Korona_LaesstNurDasAktiveSpielerschiffVerglühen()
    {
        var u = World();
        var sec = u.Sectors[new SectorId(1)];
        var sun = sec.Sun!;
        var me = u.Ships[u.PlayerShip];
        if (me.DockedAt.Value != 0) PlayerFleet.Undock(u, me);
        if (me.Sector != sec.Id) u.MoveShip(me, sec.Id);
        var dir = (default(Vec2) - sun.Position) * (1f / sun.Position.Length);
        var npc = u.ShipsById().First(s => s.Role == ShipRole.Trader && s.Transit is null);
        if (npc.Sector != sec.Id) u.MoveShip(npc, sec.Id);
        npc.DockedAt = default;
        var events = new List<SpaceSim.Core.Events.SimEvent>();
        u.Events.Raised += events.Add;
        var lostId = me.Id;
        var runner = new SimulationRunner();
        for (int i = 0; i < 4 * 30 && u.PlayerShip == lostId; i++)
        {
            if (u.Ships.TryGetValue(lostId, out var m)) m.Position = sun.Position + dir * (sun.Radius * 1.05f);
            npc.Position = sun.Position + dir * (sun.Radius * 1.05f) + new Vec2(5f, 0f);
            runner.Step(u);
        }
        Assert.NotEqual(lostId, u.PlayerShip);   // verglüht: neues aktives Schiff
        Assert.Contains(events, e => e is PlayerShipLost l && l.Lost == lostId && l.Message.Contains("Sonne"));
        Assert.True(npc.Hull >= 1f);              // NPCs bleiben wie bisher bei mindestens 1 Hülle
        // Regel aus: wie bisher nie unter 1
        var v = World(d => { d.Rules!.SunLethal = false; });
        var me2 = v.Ships[v.PlayerShip];
        if (me2.DockedAt.Value != 0) PlayerFleet.Undock(v, me2);
        if (me2.Sector != sec.Id) v.MoveShip(me2, sec.Id);
        var sun2 = v.Sectors[sec.Id].Sun!;
        var r2 = new SimulationRunner();
        for (int i = 0; i < 4 * 30; i++) { me2.Position = sun2.Position + dir * (sun2.Radius * 1.05f); r2.Step(v); }
        Assert.Equal(me2.Id, v.PlayerShip);
        Assert.Equal(1f, me2.Hull);
    }

    [Fact]
    public void Ruecknahme_GleicherHashWieWeltOhneRegeln()
    {
        var a = World(RevertScale);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.StationRadiusScale = 1f; def.Rules.SmallStationRadiusScale = 1f; def.Rules.ShipSizeScales = new(); def.Rules.SunRadiusScale = 1f; def.Rules.SunLethal = false;
        def.Rules.SunHullPerSecond = 0.03f; def.Rules.SunHeatMax = 30f;
        var b = WorldBuilder.Build(def);
        new SimulationRunner().Run(a, 300); new SimulationRunner().Run(b, 300);
        Assert.Equal(SpaceSim.Core.Diagnostics.UniverseHash.Compute(a), SpaceSim.Core.Diagnostics.UniverseHash.Compute(b));
    }

    [Fact]
    public void SpeichernLaden_Bitgleich_MitGrossenStationen()
    {
        var u = World();
        new SimulationRunner().Run(u, 200);
        var (v, _) = SpaceSim.Core.Persistence.SaveGameJson.Read(SpaceSim.Core.Persistence.SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        Assert.Equal(u.StationTypes["headquarters"].Radius, v.StationTypes["headquarters"].Radius);
        Assert.Equal(SpaceSim.Core.Diagnostics.UniverseHash.Compute(u), SpaceSim.Core.Diagnostics.UniverseHash.Compute(v));
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(v, 300);
        Assert.Equal(SpaceSim.Core.Diagnostics.UniverseHash.Compute(u), SpaceSim.Core.Diagnostics.UniverseHash.Compute(v));
    }
}
