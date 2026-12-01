using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Welle H2: die Befehlskapazität des Spielers wird nicht mehr umgangen (<see cref="EconomyRules.FleetCapacityHonest"/>). Flügelangriff, Sammelpunkt, Konvoi
/// und jeder Kern-Aufruf mit <c>ignoreCapacity</c> geben freien Spielerschiffen nie mehr Einzelbefehle als erlaubt; Verbandsmitglieder zählen über den Verband.
/// </summary>
public class WelleH2Tests
{
    /// <summary>Welle H2 zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleH2(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.FleetCapacityHonest = false;
    }

    const int Cap = 2;

    static Universe World(bool honest = true)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.FleetCapacityHonest = honest;
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 200_000f;
        // feste Befehlskapazität, damit der Test nicht von der Größenklasse abhängt
        u.Rules.CommandShips = new() { Cap, Cap, Cap, Cap, Cap };
        u.Rules.CommandSquadrons = new() { 1, 1, 1, 1, 1 };
        return u;
    }

    static Station St(Universe u, int id) => u.Stations[new StationId(id)];

    static Ship Own(Universe u, string model, Station at)
    {
        var m = u.ShipModels[model];
        var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
        s.HomeBase = at.Id;
        u.AddShip(s);
        s.RecomputeStats(u);
        return s;
    }

    /// <summary>Aktives Schiff neben Werft Delta; dazu <paramref name="n"/> freie Bollwerke dort.</summary>
    static (Station yard, List<Ship> wing) Setup(Universe u, int n)
    {
        var yard = St(u, 18);
        var me = u.Ships[u.PlayerShip];
        u.MoveShip(me, yard.Sector);
        me.Position = yard.Position + new Vec2(30f, 30f);
        u.PlayerSector = yard.Sector;
        var wing = new List<Ship>();
        for (int i = 0; i < n; i++) wing.Add(Own(u, "bastion", yard));
        return (yard, wing);
    }

    static int Singles(Universe u) => Commands.Commanded(u, u.PlayerActor);

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        Assert.False(new EconomyRules().FleetCapacityHonest);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.FleetCapacityHonest);
        RevertWelleH2(def);
        Assert.False(def.Rules.FleetCapacityHonest);
    }

    [Theory]
    [InlineData(false)]   // Schiffsziel
    [InlineData(true)]    // Station (mit Sammelpunkt)
    public void Fluegelangriff_UeberDerGrenze_NieMehrEinzelbefehle_MeldungNenntAbgewiesene(bool station)
    {
        var u = World();
        var (yard, wing) = Setup(u, 5);
        var cmd = station ? new AttackCommand(default, St(u, 17).Id, default, St(u, 17).Sector)
            : new AttackCommand(u.Ships.Values.First(s => s.Role == ShipRole.Trader && s.Sector == yard.Sector).Id, default, default, yard.Sector);
        Assert.Equal($"{Cap} Schiffe", FleetAttack.WingLabel(u, cmd));
        int n = FleetAttack.OrderWing(u, cmd, out var msg);
        Assert.Equal(Cap, n);
        Assert.True(Singles(u) <= Cap, $"{Singles(u)} Einzelbefehle > {Cap}");
        Assert.Contains("3 Schiffe ohne freien Einzelbefehl – erst einen Verband bilden", msg);
        Assert.Equal(3, wing.Count(s => s.Command is null));
        // ein Lauf ändert daran nichts
        new SimulationRunner().Run(u, 50);
        Assert.True(Singles(u) <= Cap);
    }

    [Fact]
    public void BotWeg_SiegeMusterOrder_MitIgnoreCapacity_BleibtInDerGrenze()
    {
        var u = World();
        var (_, wing) = Setup(u, 5);
        var t = St(u, 17);
        int n = SiegeMuster.Order(u, wing, new AttackCommand(default, t.Id, default, t.Sector), _ => true, out var msg, out _, out int refused);
        Assert.Equal(Cap, n);
        Assert.Equal(3, refused);
        Assert.True(Singles(u) <= Cap);
        Assert.Contains("ohne freien Einzelbefehl", msg);
        // ohne Regel (alter Weg): der Aufrufer konnte die Grenze überschreiten
        var v = World(honest: false);
        var (_, wv) = Setup(v, 5);
        var tv = St(v, 17);
        Assert.Equal(5, SiegeMuster.Order(v, wv, new AttackCommand(default, tv.Id, default, tv.Sector), _ => true, out _, out _));
        Assert.Equal(5, Singles(v));
    }

    [Fact]
    public void ImVerband_GreifenAlleAn_EinzelbefehleUnveraendert()
    {
        var u = World();
        var (yard, wing) = Setup(u, 6);
        var sq = Squadrons.Create(u, wing[0], "", out var m)!;
        Assert.NotNull(sq);
        foreach (var s in wing.Skip(1)) Assert.True(Squadrons.Join(u, sq, s, out var jm), jm);
        var t = St(u, 17);
        Assert.True(Squadrons.Command(u, sq, new AttackCommand(default, t.Id, default, t.Sector), out var msg), msg);
        Assert.Equal(6, wing.Count(s => s.Command is AttackCommand));
        Assert.Equal(0, Singles(u));
        Assert.DoesNotContain("ohne freien Einzelbefehl", msg);
    }

    [Fact]
    public void Sammelpunkt_UeberDerGrenze_Abgewiesen_InDerGrenzeErlaubt()
    {
        var u = World();
        var (yard, wing) = Setup(u, 4);
        int before = Singles(u);
        Assert.False(FleetFormations.StartRally(u, wing[0], wing.Skip(1), yard, out var msg));
        Assert.Contains("2 Schiffe ohne freien Einzelbefehl", msg);
        Assert.Equal(before, Singles(u));
        Assert.All(wing, s => Assert.Null(s.Command));
        // zwei passen hinein
        Assert.True(FleetFormations.StartRally(u, wing[0], new[] { wing[1] }, yard, out var ok), ok);
        Assert.True(Singles(u) <= Cap);
        for (int i = 0; i < 3000 && wing[0].Squadron.Value == 0; i++) { new SimulationRunner().Run(u, 20); Assert.True(Singles(u) <= Cap); }
        Assert.NotEqual(0, wing[0].Squadron.Value);
        Assert.Equal(0, Singles(u));
        // ohne Regel: alter Weg, alle bekommen den Sammelbefehl
        var v = World(honest: false);
        var (yv, wv) = Setup(v, 4);
        Assert.True(FleetFormations.StartRally(v, wv[0], wv.Skip(1), yv, out _));
        Assert.Equal(4, Singles(v));
    }

    [Fact]
    public void Konvoi_UeberDerEinzelgrenze_GehtImVerband_KeineEinzelbefehle()
    {
        var u = World();
        var yard = St(u, 18);
        Setup(u, 0);
        var ships = new List<Ship> { Own(u, "mule", yard), Own(u, "mule", yard), Own(u, "hauler", yard), Own(u, "bastion", yard), Own(u, "bastion", yard) };
        Assert.True(FleetFormations.StartConvoy(u, ships, AutoLimits.None, out var msg), msg);
        Assert.All(ships, s => Assert.NotNull(s.Command));
        Assert.Equal(0, Singles(u));
        new SimulationRunner().Run(u, 200);
        Assert.True(Singles(u) <= Cap);
    }

    [Fact]
    public void Give_IgnoreCapacity_BindetNurFreieSpielerschiffe()
    {
        var u = World();
        var (yard, wing) = Setup(u, 4);
        int given = wing.Count(s => Commands.Give(u, s, new HoldCommand(), out _, ignoreCapacity: true));
        Assert.Equal(Cap, given);
        Assert.Equal(Cap, Singles(u));
        // laufende Befehle dürfen geändert werden (kein neuer Einzelbefehl)
        Assert.True(Commands.Give(u, wing[0], new GoToCommand(yard.Sector, yard.Position + new Vec2(60f, 0f), default), out var m, ignoreCapacity: true), m);
        // NPC-Schiffe bleiben frei (Polizei, Piraten …)
        var npc = u.Ships.Values.First(s => s.Role == ShipRole.Trader && !s.IsPlayer);
        Assert.True(Commands.Give(u, npc, new HoldCommand(), out var nm, ignoreCapacity: true), nm);
        // ohne Regel wie bisher
        var v = World(honest: false);
        var (_, wv) = Setup(v, 4);
        Assert.Equal(4, wv.Count(s => Commands.Give(v, s, new HoldCommand(), out _, ignoreCapacity: true)));
    }

    /// <summary>Reine Spielerregel: die NPC-Welt läuft mit und ohne Regel bitgleich.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneRegel_Bitgleich()
    {
        var on = WorldBuilder.Build(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson()));
        var offDef = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleH2(offDef);
        var off = WorldBuilder.Build(offDef);
        new SimulationRunner().Run(on, 3000);
        new SimulationRunner().Run(off, 3000);
        off.Rules.FleetCapacityHonest = true;   // nur die Regel selbst unterscheidet sich (sie steht im Hash der Regeln nicht)
        Assert.Equal(UniverseHash.Compute(on), UniverseHash.Compute(off));
    }
}
