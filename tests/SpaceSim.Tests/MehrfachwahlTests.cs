using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Mehrfachwahl im Besitz: gemeinsame Core-Teile (Befehlsraster, Ziele, Ergebniszeile) der Auswahl eigener Schiffe.</summary>
public class MehrfachwahlTests
{
    static Universe Standard() => TestWorlds.Default(null, fuel: false, research: false);

    static Ship Spawn(Universe u, string model = "pip")
    {
        var s = DebugSpawn.SpawnShip(u, model, out var msg);
        Assert.True(s is not null, msg);
        return s!;
    }

    [Fact]
    public void SimpleCommand_OhneZiel_UndMitZiel()
    {
        var u = Standard();
        var a = Spawn(u);
        Assert.IsType<HoldCommand>(FleetSelection.SimpleCommand(u, CommandKinds.Hold, a));
        Assert.IsType<ReturnCommand>(FleetSelection.SimpleCommand(u, CommandKinds.Return, a));
        Assert.IsType<TradeCommand>(FleetSelection.SimpleCommand(u, CommandKinds.Trade, a));
        foreach (var k in FleetSelection.Targeted) Assert.Null(FleetSelection.SimpleCommand(u, k, a));
    }

    [Fact]
    public void Targets_Ziele_ProBefehl_AusDemCore()
    {
        var u = Standard();
        var a = Spawn(u); var b = Spawn(u);
        var sel = new[] { a };
        Assert.NotEmpty(FleetSelection.Targets(u, CommandKinds.GoTo, sel, a));
        Assert.All(FleetSelection.Targets(u, CommandKinds.Patrol, sel, a), t => Assert.IsType<PatrolCommand>(t.Command));
        var follow = FleetSelection.Targets(u, CommandKinds.Follow, sel, a);
        Assert.DoesNotContain(follow, t => t.Command is FollowCommand f && f.Target == a.Id);
        Assert.Contains(follow, t => t.Command is FollowCommand f && f.Target == b.Id);
        Assert.Empty(FleetSelection.Targets(u, CommandKinds.Hold, sel, a));
    }

    [Fact]
    public void Summary_ZaehltSchiffe_MitGruenden()
    {
        var u = Standard();
        var ships = Enumerable.Range(0, 5).Select(_ => Spawn(u)).ToList();
        // das fünfte Schiff verweigert den Befehl (kein Ziel), die anderen übernehmen
        var r = FleetSelection.Give(u, ships, s => s.Id == ships[4].Id ? null : new HoldCommand());
        Assert.Equal(4, r.AcceptedShips);
        var line = FleetSelection.Summary(r, ships.Count);
        Assert.StartsWith("4 von 5 übernommen – ", line);
        Assert.Contains(OrderMove.ShipName(u, ships[4].Id), line);
        // alle verweigert
        var none = FleetSelection.Give(u, ships.Take(1).ToList(), _ => null);
        Assert.Equal(0, none.AcceptedShips);
        Assert.StartsWith("0 von 1 übernommen", FleetSelection.Summary(none, 1));
    }

    [Fact]
    public void Summary_Verband_ZaehltAlleMitglieder()
    {
        var u = Standard();
        var a = Spawn(u); var b = Spawn(u); var c = Spawn(u);
        var sel = FleetSelection.Ships(u, new[] { a.Id, b.Id, c.Id });
        Assert.NotNull(FleetSelection.Form(u, a, sel, Formation.Wedge, out _));
        var r = FleetSelection.Give(u, sel, _ => new HoldCommand());
        Assert.Equal(1, r.Given);
        Assert.Equal(3, r.AcceptedShips);
        Assert.Equal("3 von 3 übernommen", FleetSelection.Summary(r, 3));
    }
}
