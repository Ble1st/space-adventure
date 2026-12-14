using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Messung (Stufe A, „bis zur Entscheidung“): wie lange zwei gleiche Großkampfschiffe (Fregatte „Bollwerk“, Schlachtkreuzer „Leviathan“) brauchen,
/// bis eines zerstört ist, aufgibt oder flieht — räumlich im Spielersektor und als Gefechtslinie in einem anderen Sektor. Prüft nur, dass das Gefecht
/// entschieden wird (kein Patt, keine Notgrenze); die Zeiten stehen in der Ausgabe und in docs/KAMPF.md.
/// </summary>
public class DuellDauerTests
{
    readonly ITestOutputHelper _out;
    public DuellDauerTests(ITestOutputHelper o) => _out = o;

    static readonly SectorId Nebelmark = new(9);
    /// <summary>Fehlerrunde: die Linie lief in Sektor 4 (Delta) — dort schossen die Werftgeschütze mit. „Leere“ hat weder Stationen noch Tore.</summary>
    static readonly SectorId Leere = new(12);

    [Theory]
    [InlineData("bastion", true)]
    [InlineData("bastion", false)]
    [InlineData("battlecruiser", true)]
    [InlineData("battlecruiser", false)]
    [InlineData("corvette", true)]
    [InlineData("falcon", true)]
    public void Duell_GleicherGrosskampfschiffe_WirdEntschieden(string model, bool playerHere)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        TestWorlds.ApplyTurretEnv(def.Rules!, def.Rules!.TurretTracking);   // Messung vorher/nachher (SPACESIM_TURRETS)
        if (Environment.GetEnvironmentVariable("SPACESIM_RANGE") == "off") ReichweiteTests.RevertReichweite(def);   // Messung alt/neu (Reichweiten und Trefferkurve)
        if (Environment.GetEnvironmentVariable("SPACESIM_MOTION") == "off") BegegnungsbewegungTests.RevertEncounterMotion(def);   // Messung vorher/nachher (NPC-Bewegung bei Begegnungen)
        var u = WorldBuilder.Build(def, 3);
        u.Rules.PlayerRaids = false;
        Assert.True(u.Rules.SimpleCombat && u.Rules.CombatUntilDecided);
        var me = u.Ships[u.PlayerShip];
        if (me.Transit is not null) u.FinishTransit(me);
        if (me.Sector != Nebelmark) u.MoveShip(me, Nebelmark);
        me.Position = new Vec2(-300f, -300f); me.DockedAt = default;
        u.PlayerSector = Nebelmark;

        var sector = playerHere ? Nebelmark : Leere;
        Assert.Empty(u.Stations.Values.Where(x => x.Sector == Leere));
        Assert.Empty(u.Gates.Values.Where(g => g.Sector == Leere));
        var cop0 = u.ShipsById().First(ThreatMap.IsPolice);
        var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
        int next = u.Ships.Keys.Max(k => k.Value) + 1;
        var a = WorldBuilder.NewShip(u, new ShipId(next), cop0.Role, cop0.Owner, sector, 0f, 0f, model);
        var b = WorldBuilder.NewShip(u, new ShipId(next + 1), raid0.Role, raid0.Owner, sector, 0f, 0f, model);
        u.AddShip(a); u.AddShip(b);
        a.Position = new Vec2(60f, 0f); b.Position = new Vec2(-60f, 0f);
        a.DockedAt = default; b.DockedAt = default;

        var e = Engage.StartIntercept(u, a, b);
        Assert.Equal(playerHere, e.Spatial);
        var runner = new SimulationRunner();
        int t = 0;
        string outcome = "?";
        u.Events.Raised += ev => { if (ev is EncounterEnded en && en.Encounter == e.Id) outcome = en.Outcome; };
        for (; t < u.Rules.CombatDecidedMaxTicks + 10 && u.Fights.Encounters.Contains(e); t++) runner.Step(u);
        var pa = e.Of(a.Id); var pb = e.Of(b.Id);
        _out.WriteLine($"{model} {(playerHere ? "räumlich" : "Linie")}: {t} Ticks = {t / 4f:0} s, Treffer {e.Hits}, Ausgang {outcome}, " +
                       $"A {pa?.Exit} Rumpf {a.Hull:0}/{a.MaxHull:0}, B {pb?.Exit} Rumpf {b.Hull:0}/{b.MaxHull:0}");
        Assert.DoesNotContain(e, u.Fights.Encounters);
        Assert.NotEqual("stalemate", outcome);
        Assert.NotEqual("timeout", outcome);
    }
}
