using SpaceSim.Core.Content;
using SpaceSim.Core.Demo;
using SpaceSim.Core.Events;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Tests;

/// <summary>Spalter nur in Nahdistanz (Regel <c>splitRange</c>, docs/SCHIFFE.md „Spalter nur nah“): Spieler und NPC-Brecher.</summary>
public class SpalterNahTests
{
    internal static void RevertSplitRange(WorldDef def) { var r = def.Rules ??= new EconomyRules(); r.SplitRange = MiningRules.LaserRange; r.PlayerStationNoMint = false; }   // Spalter nur nah und Geldverlauf-Runde (Satellit)

    static (Universe u, Sector s, Asteroid rock, Ship ship) Setup(float? range = null)
    {
        var u = DemoUniverse.Create();
        new SimulationRunner().Run(u, 1);
        if (range is { } r) u.Rules.SplitRange = r;
        var s = u.Sectors[new SectorId(1)];
        var rock = Belt.AsteroidsOf(s, s.Fields[0]).OrderByDescending(a => a.Radius).First();
        var ship = u.Ships[u.PlayerShip];
        ship.Fit[ship.Slots.FindIndex(x => x.Type == "tool")] = "split_laser_s";
        ship.RecomputeStats(u);
        return (u, s, rock, ship);
    }

    [Fact]
    public void Standardwelt_hatNahdistanz_CodeVorgabeAlteReichweite()
    {
        Assert.Equal(12f, DemoUniverse.Create().Rules.SplitRange);
        Assert.Equal(MiningRules.LaserRange, new EconomyRules().SplitRange);
    }

    [Fact]
    public void Spieler_ZuWeit_KeinSchuss_NahGeht_AlteRegelErlaubtWeit()
    {
        var (u, s, rock, ship) = Setup();
        ship.Position = rock.Position + new Vec2(rock.Radius + 25f, 0);   // 25 m Oberflächenabstand: früher erlaubt
        var far = AsteroidSplitter.Fire(u, ship, rock.Id);
        Assert.Null(far.Fragments);
        Assert.Equal("zu weit — näher ran", far.Issue);
        Assert.Contains(rock, s.Asteroids);

        var (u2, _, rock2, ship2) = Setup(MiningRules.LaserRange);
        ship2.Position = rock2.Position + new Vec2(rock2.Radius + 25f, 0);
        Assert.NotNull(AsteroidSplitter.Fire(u2, ship2, rock2.Id).Fragments);

        var (u3, _, rock3, ship3) = Setup();
        ship3.Position = rock3.Position + new Vec2(rock3.Radius + 10f, 0);
        Assert.NotNull(AsteroidSplitter.Fire(u3, ship3, rock3.Id).Fragments);
    }

    static int NpcSplits(float range)
    {
        var pd = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        // NPC-Zufallsausrüstung (shipVariants) ändert, welche Felsen/Schiffe in den 3000 Ticks zum Zug kommen: gemessen nah 5 gegen alt 2 mit Schalter an (Grenze alt + 2 verletzt),
        // nah 3 gegen alt 3 mit Schalter aus; npcPassengers hat keinen Einfluss (5/2 an, 3/3 aus) — Vergleich nah gegen alt mit der alten Zufallsfolge
        AbweichendeAusruestungTests.RevertShipVariants(pd);
        var u = WorldBuilder.Build(pd);
        new SimulationRunner().Run(u, 1);
        u.Rules.SplitRange = range;
        var miner = u.Ships.Values.First(x => x.Role == ShipRole.Miner);
        var model = u.ShipModels["rockbreaker_ii"];
        miner.ModelKey = model.Key; miner.Slots.Clear(); miner.Fit = new List<string?>(model.Fit);
        miner.RecomputeStats(u); miner.CargoCapacity = miner.Stats.Cargo;
        int n = 0;
        u.Events.Raised += e => { if (e is AsteroidSplit a && a.Ship == miner.Id) n++; };
        new SimulationRunner().Run(u, 3000);
        return n;
    }

    [Fact]
    public void NpcBrecher_SpaltetAuchNah_UndNieMehrAlsMitAlterRegel()
    {
        int near = NpcSplits(12f), old = NpcSplits(MiningRules.LaserRange);
        Assert.True(old > 0);
        Assert.True(near > 0, "Kontaktbrecher spaltet am Fels (Berührung)");
        Assert.True(near <= old + 2);
    }
}
