using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>KI springt (docs/FORSCHUNG.md „KI springt“): KI-Schiffe mit Befehl nutzen den erforschten Sprungantrieb.</summary>
public class KiSprungTests
{
    static readonly FactionId Union = new(1);
    static readonly SectorId Gamma = new(3), Aurelia = new(8);

    static Universe World(bool aiJump = true)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.AiJumpDrives = aiJump;
        def.Rules.SecurityActive = false;   // Polizei bekommt keine eigenen Befehle, der Testbefehl bleibt
        var u = WorldBuilder.Build(def);
        var p = u.Research.Get("jump_technology")!;
        Research.AddPoints(u, u.Factions[Union], p, p.Points);
        return u;
    }

    /// <summary>Polizeischiff der Union nach Gamma (frei von Massenschatten) versetzen, Tor Gamma–Aurelia zerstören.</summary>
    static (Ship Ship, Station Target) Setup(Universe u)
    {
        var ship = u.ShipsById().First(s => s.Role == ShipRole.Police && u.FactionOf(s) == Union);
        ship.DockedAt = default;
        u.MoveShip(ship, Gamma);
        ship.Position = JumpDrive.ArrivalSpot(u, ship, Aurelia, Gamma);
        foreach (var g in u.Gates.Values.Where(g => g.Sector == Gamma && u.Gates[g.Target].Sector == Aurelia).ToList()) GateAccess.SetState(u, g, GateState.Destroyed);
        Assert.False(u.IsReachable(Gamma, Aurelia, GateAccess.ProfileOf(u, ship)));
        var target = u.StationsById().First(s => s.Sector == Aurelia && s.Dockable);
        return (ship, target);
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn()
    {
        Assert.False(new EconomyRules().AiJumpDrives);
        Assert.True(WorldBuilder.Build(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson())).Rules.AiJumpDrives);
    }

    [Fact]
    public void Ki_SpringtUeberZerstoertesTor_ZumZiel()
    {
        var u = World();
        var (ship, target) = Setup(u);
        Assert.True(JumpDrive.Fitted(u, ship));
        Assert.Null(JumpDrive.ReadyIssue(u, ship));
        var jumps = new List<ShipDriveJumped>();
        u.Events.Raised += ev => { if (ev is ShipDriveJumped e && e.Ship == ship.Id) jumps.Add(e); };
        Assert.True(Commands.Give(u, ship, new GoToCommand(Aurelia, target.DockPoint(ship.Id), target.Id), out var msg, ignoreCapacity: true), msg);
        var runner = new SimulationRunner();
        for (int i = 0; i < 3000 && ship.Command is not null; i++) runner.Run(u, 1);
        Assert.Single(jumps);
        Assert.Equal(Aurelia, jumps[0].To);
        Assert.Equal(Aurelia, ship.Sector);
        Assert.Null(ship.Command);
        Assert.Equal(target.Id, ship.DockedAt);
        Assert.True(JumpDrive.CooldownLeft(u, ship) > 0);
    }

    [Fact]
    public void SchalterAus_KeinSprung_BefehlScheitert()
    {
        var u = World(aiJump: false);
        var (ship, target) = Setup(u);
        int jumps = 0;
        u.Events.Raised += ev => { if (ev is ShipDriveJumped e && e.Ship == ship.Id) jumps++; };
        Assert.False(Commands.Give(u, ship, new GoToCommand(Aurelia, target.DockPoint(ship.Id), target.Id), out _, ignoreCapacity: true));
        new SimulationRunner().Run(u, 600);
        Assert.Equal(0, jumps);
        Assert.Equal(Gamma, ship.Sector);
    }

    [Fact]
    public void Spielerschiffe_UndFreieSchiffe_SpringenNieVonSelbst()
    {
        var u = World();
        var player = u.Ships[u.PlayerShip];
        Assert.False(AiJump.Eligible(u, player));
        var free = u.ShipsById().First(s => s.HasModel && u.FactionOf(s) is null && s.Owner != u.PlayerActor);
        Assert.False(AiJump.Eligible(u, free));   // ohne Antrieb (keine Fraktionsforschung)
    }

    [Fact]
    public void Kriegsziel_HinterZerstoertemTor_ZaehltMitSprungweite()
    {
        var u = World();
        var (ship, _) = Setup(u);
        Assert.Equal(1, WarshipLocks.Hops(u, ship, Gamma, Aurelia));
        u.Rules.AiJumpDrives = false;
        Assert.Equal(-1, WarshipLocks.Hops(u, ship, Gamma, Aurelia));
    }

    [Fact]
    public void SpeichernLaden_WaehrendDesLadens_Bitgleich()
    {
        var u = World();
        var (ship, target) = Setup(u);
        Commands.Give(u, ship, new GoToCommand(Aurelia, target.DockPoint(ship.Id), target.Id), out _, ignoreCapacity: true);
        var runner = new SimulationRunner();
        for (int i = 0; i < 400 && !JumpDrive.Charging(ship); i++) runner.Run(u, 1);
        Assert.True(JumpDrive.Charging(ship));
        runner.Run(u, 20);
        var (v, _) = SpaceSim.Core.Persistence.SaveGameJson.Read(SpaceSim.Core.Persistence.SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        new SimulationRunner().Run(u, 400); new SimulationRunner().Run(v, 400);
        Assert.Equal(SpaceSim.Core.Diagnostics.UniverseHash.Compute(u), SpaceSim.Core.Diagnostics.UniverseHash.Compute(v));
        Assert.Equal(Aurelia, u.Ships[ship.Id].Sector);
    }
}
