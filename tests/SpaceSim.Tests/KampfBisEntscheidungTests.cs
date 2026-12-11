using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>Stufe A „bis zur Entscheidung“ (<see cref="EconomyRules.CombatUntilDecided"/>): kein Abbruch nach der Höchstdauer, Pattsituation endet nach <see cref="EconomyRules.CombatStalemateTicks"/>.</summary>
public class KampfBisEntscheidungTests
{
    readonly ITestOutputHelper _out;
    public KampfBisEntscheidungTests(ITestOutputHelper o) => _out = o;

    static readonly SectorId Nebelmark = new(9);

    static Universe World(bool decided, bool playerHere)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.SimpleCombat = true;
        def.Rules.CombatUntilDecided = decided;
        var u = WorldBuilder.Build(def, 3);
        u.Rules.PlayerRaids = false;
        if (playerHere)
        {
            var me = u.Ships[u.PlayerShip];
            Place(u, me, Nebelmark, new Vec2(-300f, -300f));
            u.PlayerSector = Nebelmark;
        }
        return u;
    }

    static void Place(Universe u, Ship s, SectorId sector, Vec2 pos)
    {
        if (s.Transit is not null) u.FinishTransit(s);
        if (s.Command is not null) Commands.Cancel(u, s);
        if (Squadrons.Get(u, s) is { } sq) Squadrons.Disband(u, sq);
        s.Order = null; s.Phase = TradePhase.Idle; s.MinePhase = MinePhase.Idle;
        if (s.Sector != sector) u.MoveShip(s, sector);
        s.Position = pos;
        s.DockedAt = default;
    }

    (Encounter E, int Ticks, List<CombatExit> Exits) Fight(Universe u, bool playerHere, int max)
    {
        var cop = u.ShipsById().First(ThreatMap.IsPolice);
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        // zweites Gefecht in einem anderen Sektor als dem des Spielers = Gefechtslinie
        var sector = playerHere ? Nebelmark : new SectorId(4);
        Place(u, raider, sector, new Vec2(0f, 0f));
        Place(u, cop, sector, new Vec2(40f, 0f));
        var e = Engage.StartIntercept(u, cop, raider);
        Assert.Equal(playerHere, e.Spatial);
        var runner = new SimulationRunner();
        int t = 0;
        for (; t < max && u.Fights.Encounters.Contains(e); t++) runner.Step(u);
        var exits = e.Participants.Select(p => p.Exit).ToList();
        return (e, t, exits);
    }

    [Theory]
    [InlineData(true)]    // räumlich (Spielersektor)
    [InlineData(false)]   // Gefechtslinie (anderer Sektor)
    public void Schiffsgefecht_endet_durch_Aufgabe_Flucht_oder_Zerstoerung_nicht_durch_Zeit(bool playerHere)
    {
        var u = World(true, playerHere);
        var (e, ticks, exits) = Fight(u, playerHere, 6000);
        _out.WriteLine($"{(playerHere ? "räumlich" : "Linie")}: {ticks} Ticks = {ticks / 4} s, Treffer {e.Hits}, Ausgänge [{string.Join(", ", exits)}]");
        Assert.DoesNotContain(e, u.Fights.Encounters);
        Assert.Contains(exits, x => x is CombatExit.Destroyed or CombatExit.Fled or CombatExit.Surrendered);
        Assert.True(ticks < u.Rules.CombatDecidedMaxTicks);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pattsituation_ohne_Treffer_endet_nach_der_Frist(bool playerHere)
    {
        var u = World(true, playerHere);
        u.Rules.HitChanceMin = 0f; u.Rules.HitChanceMax = 0f;   // keiner kann treffen
        var (e, ticks, exits) = Fight(u, playerHere, 6000);
        _out.WriteLine($"Patt {(playerHere ? "räumlich" : "Linie")}: {ticks} Ticks, Treffer {e.Hits}");
        Assert.Equal(0, e.Hits);
        Assert.DoesNotContain(CombatExit.Destroyed, exits);
        Assert.InRange(ticks, u.Rules.CombatStalemateTicks, u.Rules.CombatStalemateTicks + 40);
    }

    [Fact]
    public void Ohne_den_Schalter_gilt_die_alte_Hoechstdauer()
    {
        var u = World(false, true);
        u.Rules.HitChanceMin = 0f; u.Rules.HitChanceMax = 0f;
        var (_, ticks, _) = Fight(u, true, 6000);
        Assert.InRange(ticks, u.Rules.CombatMaxTicks, u.Rules.CombatMaxTicks + 5);
    }

    [Fact]
    public void Speichern_und_Laden_mitten_im_Gefecht_bleibt_bitgleich()
    {
        var u = World(true, true);
        u.Rules.HitChanceMin = 0f; u.Rules.HitChanceMax = 0f;
        var cop = u.ShipsById().First(ThreatMap.IsPolice);
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        Place(u, raider, Nebelmark, new Vec2(0f, 0f));
        Place(u, cop, Nebelmark, new Vec2(40f, 0f));
        var e = Engage.StartIntercept(u, cop, raider);
        var runner = new SimulationRunner();
        for (int i = 0; i < 100; i++) runner.Step(u);
        Assert.NotEqual(0, e.LastHitTick);
        var (u2, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        var runner2 = new SimulationRunner();
        for (int i = 0; i < 600; i++) { runner.Step(u); runner2.Step(u2); }
        Assert.Equal(SpaceSim.Core.Diagnostics.UniverseHash.Compute(u), SpaceSim.Core.Diagnostics.UniverseHash.Compute(u2));
    }
}
