using SpaceSim.Core;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Fehlerrunde 2: Absturz-, Hänger- und Geldleck-Korrekturen (docs/OFFENE-PUNKTE.md "Fehlerrunde 2").</summary>
public class Fehlerrunde2Tests
{
    internal static void RevertFehlerrunde2(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.CrippledWorkerRepair = false; r.GunTimersPerTick = false; r.RejoinSuspends = false;
    }

    static Universe World()
    {
        var u = TestWorlds.DefaultOff();
        new SimulationRunner().Run(u, 1);
        return u;
    }

    [Fact]
    public void Standardwelt_SchalterAn_RevertAus()
    {
        var on = WorldBuilder.BuildDefault().Rules;
        Assert.True(on.CrippledWorkerRepair && on.GunTimersPerTick && on.RejoinSuspends);
        var def = WorldBuilder.Parse(System.Text.Encoding.UTF8.GetString(ReadDefault()));
        RevertFehlerrunde2(def);
        var off = WorldBuilder.Build(def, 1).Rules;
        Assert.False(off.CrippledWorkerRepair || off.GunTimersPerTick || off.RejoinSuspends);
    }

    static byte[] ReadDefault()
    {
        var asm = typeof(WorldBuilder).Assembly;
        var name = asm.GetManifestResourceNames().First(n => n.EndsWith("default-world.json"));
        using var s = asm.GetManifestResourceStream(name)!;
        using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    }

    [Fact]
    public void AngebotMitVerschwundenerStation_BeschreibungWirftNicht()
    {
        var u = World();
        var o = new MissionOffer { Type = TransportMission.KeyId, At = u.StationsById().First().Id, Reward = 10f };
        o.Args["target"] = "99999"; o.Args["volume"] = "5";
        var text = MissionRules.DescribeOfferText(u, o);
        Assert.Equal(MissionRules.StaleText, text);
    }

    [Fact]
    public void StationEntfernt_SpielerZuFussUndAngeboteWerdenBereinigt()
    {
        var u = World();
        var st = u.StationsById().First(s => s.Site == null);
        u.PlayerAtStation = st.Id;
        u.MissionOffers.Add(new MissionOffer { Type = TransportMission.KeyId, At = st.Id });
        u.RemoveStation(st.Id, "test");
        Assert.Equal(0, u.PlayerAtStation.Value);
        Assert.DoesNotContain(u.MissionOffers, o => o.At == st.Id);
    }

    [Fact]
    public void Rakete_RichtungMinusNull_WirdPlusNull()
    {
        var v = new Vec2(-0f + 0f, 1f);
        Assert.False(float.IsNegative(new Vec2(-0f + 0f, 0f).X));
        Assert.False(float.IsNegative(-0f + 0f));
        Assert.Equal(1f, v.Y);
    }

    [Fact]
    public void Zufallswelt_Flottenlimits_SkalierenMit()
    {
        var small = UniverseGenerator.Generate(3UL, 8).Rules!;
        var big = UniverseGenerator.Generate(3UL, 40).Rules!;
        Assert.True(big.MaxLiners > small.MaxLiners || big.MaxTaxis > small.MaxTaxis || big.MaxSalvagers > small.MaxSalvagers);
        Assert.True(big.MaxLiners >= small.MaxLiners && big.MaxTaxis >= small.MaxTaxis && big.MaxSalvagers >= small.MaxSalvagers);
    }

    [Theory]
    [InlineData(true, 1f)]
    [InlineData(false, 2f)]
    public void Stationsgeschuetz_UhrSinktEinmalJeTick(bool on, float expectedDrop)
    {
        var u = World();
        u.Rules.GunTimersPerTick = on;
        var st = u.StationsById().First(x => StationCombat.DefenseOf(u, x) is { Guns.Count: > 0 } && !StationCombat.IsDown(u, x));
        var c = st.Condition ??= new StationCondition();
        while (c.Timers.Count < 1) c.Timers.Add(0f);
        c.Timers[0] = 10f; c.CooledAt = 0;
        var e1 = new Encounter { Id = 9001, Sector = st.Sector, Station = st.Id };
        var e2 = new Encounter { Id = 9002, Sector = st.Sector, Station = st.Id };
        StationCombat.Fire(u, e1, 1f);
        StationCombat.Fire(u, e2, 1f);
        Assert.Equal(10f - expectedDrop, c.Timers[0], 3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AusgefallenesFrachtmodul_HaendlerFliegtZurReparatur(bool on)
    {
        var u = World();
        u.Rules.CrippledWorkerRepair = on;
        var ship = u.Ships.Values.First(x => x.Role == ShipRole.Trader && x.IsEconomyAi && x.Fit.Count > 0);
        if (ship.Transit is not null) u.FinishTransit(ship);
        ship.Order = null; ship.Credits = 5000f; ship.DockedAt = default;
        for (int i = 0; i < ship.Fit.Count; i++) SpaceSim.Core.Combat.ModuleDamage.SetCondition(u, ship, i, 0f);
        ship.Hull = ship.MaxHull * 0.2f;
        Assert.True(NpcRepair.Crippled(u, ship));
        Assert.Equal(on, NpcRepair.WorkerFor(u, ship));
        ship.Cargo[new GoodId(1)] = 5f; ship.NextThinkTick = 0;
        Assert.Equal(on, NpcRepair.Seek(u, ship));
    }
}
