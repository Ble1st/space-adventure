using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Abschleppen, Ausbau (docs/SCHIFFSSLOTS.md 15b): Flottenbefehl „Abschleppen“, Schlepp durch Tore und in den Hangar, Abschleppaufträge, Fracht in der Masse.
/// </summary>
public class AbschleppenAusbauTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    static Universe World(Action<EconomyRules>? tweak = null, ulong seed = 1)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def, seed);
        u.Player.Treasury.Credits = 500_000f;
        new SimulationRunner().Run(u, 2);
        foreach (var a in u.Actors.Values) if (a.Id != u.PlayerActor && a.Id != u.FreeActor) a.Treasury.Credits = Math.Max(a.Treasury.Credits, 500000f);   // Auftraggeber mit Geld
        return u;
    }

    /// <summary>Ein eigenes Schiff frei im Raum (nicht aktiv).</summary>
    static Ship Own(Universe u, string model, SectorId sector, Vec2 pos)
    {
        var m = u.ShipModels[model]; var cls = u.ShipClasses[m.ClassKey];
        var anchor = u.StationsById().First(s => s.Sector == sector && !s.IsBuildSite);
        var s = ShipPurchase.Create(u, u.NewShipId(), model, cls.Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, anchor, 0f);
        s.DockedAt = default; s.Sector = sector; s.Position = pos;
        u.AddShip(s);
        return s;
    }

    static Ship Derelict(Universe u, string model, SectorId sector, Vec2 at) => Derelicts.Create(u, model, sector, at, u.FreeActor, 0.5f, 0)!;

    /// <summary>Eine Werft (nimmt Wracks ab) und ein Nachbarsektor von ihr.</summary>
    static (Station Yard, SectorId Other) YardAndNeighbour(Universe u)
    {
        var yard = u.StationsById().First(s => Towing.BuysWrecks(u, s) && s.Dockable && u.Sectors[s.Sector].Gates.Count > 0);
        var g = u.Gates[u.Sectors[yard.Sector].Gates.OrderBy(x => x.Value).First()];
        return (yard, u.Gates[g.Target].Sector);
    }

    static void AssertTracked(Universe u)
    {
        foreach (var s in u.Ships.Values)
        {
            if (s.Transit is { } t)
                Assert.Contains(s.Id, t.Legs.Select(l => l.Sector).Distinct().SelectMany(sec => u.Tracker.TransitIn(sec)).ToList());
            else
                Assert.Contains(s.Id, u.Tracker.ParkedIn(s.Sector).ToList());
        }
    }

    static List<T> Capture<T>(Universe u) where T : SimEvent
    {
        var list = new List<T>();
        u.Events.Raised += e => { if (e is T t) list.Add(t); };
        return list;
    }

    /// <summary>Läuft, bis der Befehl des Schleppers endet (höchstens <paramref name="max"/> Ticks); prüft unterwegs den Schiffsindex.</summary>
    static int RunUntilDone(Universe u, SimulationRunner sim, Ship tower, int max = 60000, bool tracked = true)
    {
        int n = 0;
        while (tower.Command is not null && n < max)
        {
            sim.Run(u, 20); n += 20;
            if (tracked && n % 200 == 0) AssertTracked(u);
        }
        return n;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_Zurueck()
    {
        var r = new EconomyRules();
        Assert.False(r.TowFleet || r.TowCarry || r.MissionTowChance > 0f);
        Assert.Equal(0f, r.TowCargoMass);
        var w = WorldBuilder.BuildDefault().Rules;
        Assert.True(w.TowFleet && w.TowCarry && w.TowCargoMass > 0f && w.MissionTowChance > 0f);
        var def = TestWorlds.Def(false, false);
        AbschleppenTests.RevertTowing(def);
        Assert.False(def.Rules!.TowFleet || def.Rules.TowCarry || def.Rules.MissionTowChance > 0f);
        Assert.Equal(0f, def.Rules.TowCargoMass);
        Assert.Contains(MissionRules.Types.All, t => t.Key == TowMission.KeyId);
    }

    // ───────── Punkt 4: Fracht zählt zur Masse ─────────

    [Fact]
    public void Fracht_BremstSchlepper_UndSchleppgut()
    {
        var u = World();
        var tower = Own(u, "salvager", u.PlayerSector, new Vec2(0, 0));
        var d = Derelict(u, "pip", u.PlayerSector, new Vec2(10, 0));
        float leer = Towing.Strain(u, tower, d).TowerSpeedFactor;
        var gold = u.Goods.Values.First();
        d.Cargo[gold.Id] = 20f;
        float beladenZiel = Towing.Strain(u, tower, d).TowerSpeedFactor;
        tower.Cargo[gold.Id] = 150f;
        float beladenBeide = Towing.Strain(u, tower, d).TowerSpeedFactor;
        Assert.True(beladenZiel < leer, $"leer {leer} Ziel {beladenZiel}");
        Assert.True(beladenBeide < beladenZiel, $"Ziel {beladenZiel} beide {beladenBeide}");
        Assert.InRange(beladenBeide, u.Rules.TowMinSpeedShare, 1f);
        Assert.Equal(Towing.MassOf(d) + 20f * u.Rules.TowCargoMass, Towing.LoadedMass(u, d), 3);
    }

    [Fact]
    public void Fracht_SchalterAus_WieVorher()
    {
        var u = World(r => r.TowCargoMass = 0f);
        var tower = Own(u, "salvager", u.PlayerSector, new Vec2(0, 0));
        var d = Derelict(u, "behemoth", u.PlayerSector, new Vec2(10, 0));
        float vorher = Towing.Strain(u, tower, d).TowerSpeedFactor;
        tower.Cargo[u.Goods.Values.First().Id] = 150f; d.Cargo[u.Goods.Values.First().Id] = 50f;
        Assert.Equal(vorher, Towing.Strain(u, tower, d).TowerSpeedFactor);
        float T = tower.Stats.Thrust, m = Towing.MassOf(tower), M = Towing.MassOf(d);
        Assert.Equal(MathF.Max(u.Rules.TowMinSpeedShare, MathF.Min(12f, T / (m + M)) / MathF.Min(12f, T / m)), vorher, 4);
    }

    [Fact]
    public void Slow_DehntReise_BleibtZusammenhaengend()
    {
        var t = new Transit { StartTick = 100, ArrivalTick = 300, ToSector = new SectorId(1), Legs = { new Leg(new SectorId(1), default, new Vec2(10, 0), 100, 200), new Leg(new SectorId(2), default, new Vec2(5, 0), 200, 300) } };
        Towing.Slow(t, 0.5f);
        Assert.Equal(500, t.ArrivalTick);
        Assert.Equal(100, t.Legs[0].StartTick);
        Assert.Equal(t.Legs[0].EndTick, t.Legs[1].StartTick);
        Assert.Equal(300, t.Legs[0].EndTick);
        Assert.Equal(500, t.Legs[1].EndTick);
        var t2 = new Transit { StartTick = 5, ArrivalTick = 15, Legs = { new Leg(new SectorId(1), default, default, 5, 15) } };
        Towing.Slow(t2, 1f);
        Assert.Equal(15, t2.ArrivalTick);
    }

    // ───────── Punkt 1: Befehl ─────────

    [Fact]
    public void Befehl_Pruefung_Gruende()
    {
        var u = World();
        var (yard, other) = YardAndNeighbour(u);
        var tower = Own(u, "salvager", other, new Vec2(0, 0));
        var d = Derelict(u, "pip", other, new Vec2(40, 0));
        Assert.Null(Commands.Check(u, tower, new TowCommand(d.Id, yard.Id)));
        // ohne Modul
        var plain = Own(u, "pip", other, new Vec2(-30, 0));
        Assert.Contains("Traktorstrahl", Commands.Check(u, plain, new TowCommand(d.Id, yard.Id)));
        // fremdes Schiff
        var fremd = u.ShipsById().First(s => s.IsEconomyAi && s.Owner != u.PlayerActor && !s.IsDerelict);
        Assert.Contains("Fremde Schiffe", Commands.Check(u, tower, new TowCommand(fremd.Id, yard.Id)));
        // Wrack an eine Station ohne Reparaturdienst
        var plainStation = u.StationsById().First(s => s.Dockable && !s.IsBuildSite && !Towing.BuysWrecks(u, s));
        Assert.Contains("herrenlosen", Commands.Check(u, tower, new TowCommand(d.Id, plainStation.Id)));
        // eigenes Schiff mit Fahrbefehl
        var own = Own(u, "pickaxe", other, new Vec2(30, 30));
        own.Command = new GoToCommand(default, default, yard.Id);
        Assert.Contains("Befehl", Commands.Check(u, tower, new TowCommand(own.Id, yard.Id)));
        own.Command = new HoldCommand();
        Assert.Null(Commands.Check(u, tower, new TowCommand(own.Id, yard.Id)));
        // aktives Schiff steuert der Spieler selbst
        Assert.Contains("steuerst", Commands.Check(u, tower, new TowCommand(u.PlayerShip, yard.Id)));
        // Schalter aus
        u.Rules.TowFleet = false;
        Assert.Contains("ausgeschaltet", Commands.Check(u, tower, new TowCommand(d.Id, yard.Id)));
    }

    [Fact]
    public void Befehl_Wrack_UeberDasTor_ZurWerft_WirdAbgekauft()
    {
        var u = World();
        var sim = new SimulationRunner();
        var (yard, other) = YardAndNeighbour(u);
        var tower = Own(u, "salvager", other, new Vec2(0, 0));
        var d = Derelict(u, "behemoth", other, new Vec2(60, 40));
        Assert.True(Commands.Give(u, tower, new TowCommand(d.Id, yard.Id), out var msg, ignoreCapacity: true), msg);
        var delivered = Capture<TowDelivered>(u);
        var ended = Capture<CommandEnded>(u);
        float money0 = u.WalletOf(tower).Credits;
        bool hooked = false, together = false;
        for (int n = 0; tower.Command is not null && n < 60000; n += 10)
        {
            sim.Run(u, 10);
            if (Towing.OfTower(u, tower.Id) is { Fleet: true }) hooked = true;
            if (hooked && u.Ships.TryGetValue(d.Id, out var dd) && tower.Transit is { } tt && dd.Transit is { } dt && tt.ArrivalTick == dt.ArrivalTick && tt.Legs.Count == dt.Legs.Count) together = true;
            if (n % 200 == 0) AssertTracked(u);
        }
        Assert.True(hooked, "Strahl hing");
        Assert.True(together, "gleiche Reise gespiegelt");
        var ev = Assert.Single(delivered);
        Assert.Equal("sold", ev.Kind);
        Assert.True(ev.Payout > 0f);
        Assert.InRange(u.WalletOf(tower).Credits - money0, ev.Payout - 100f, ev.Payout + 0.5f);   // daneben laufen Unterhalt/Liegegebühren der Flotte
        Assert.False(u.Ships.ContainsKey(d.Id));
        Assert.Empty(u.Tows);
        Assert.Equal("done", ended.Last(e => e.Ship == tower.Id).Outcome);
        Assert.Equal(yard.Id, tower.DockedAt);
        AssertTracked(u);
    }

    [Fact]
    public void Befehl_EigenesGestrandetesSchiff_LiegtDanachImHangar()
    {
        var u = World();
        var sim = new SimulationRunner();
        var (yard, other) = YardAndNeighbour(u);
        var tower = Own(u, "salvager", other, new Vec2(0, 0));
        var stranded = Own(u, "pickaxe", other, new Vec2(35, 0));
        stranded.Command = new HoldCommand();
        Assert.True(Commands.Give(u, tower, new TowCommand(stranded.Id, yard.Id), out var msg, ignoreCapacity: true), msg);
        var delivered = Capture<TowDelivered>(u);
        RunUntilDone(u, sim, tower);
        Assert.Equal("parked", Assert.Single(delivered).Kind);
        Assert.True(u.Ships.ContainsKey(stranded.Id));
        Assert.Equal(yard.Id, stranded.DockedAt);
        Assert.Null(stranded.Transit);
        Assert.Equal(yard.Sector, stranded.Sector);
        Assert.Empty(u.Tows);
        AssertTracked(u);
    }

    [Fact]
    public void Befehl_ZuPunkt_LoestDort()
    {
        var u = World();
        var sim = new SimulationRunner();
        var tower = Own(u, "salvager", u.PlayerSector, new Vec2(0, 0));
        var stranded = Own(u, "pickaxe", u.PlayerSector, new Vec2(25, 0));
        stranded.Command = new HoldCommand();
        var goal = new Vec2(-120, 90);
        Assert.True(Commands.Give(u, tower, new TowCommand(stranded.Id, default, u.PlayerSector, goal), out var msg, ignoreCapacity: true), msg);
        RunUntilDone(u, sim, tower);
        Assert.Empty(u.Tows);
        Assert.True(Vec2.Distance(tower.Position, goal) < 8f);
        Assert.True(Vec2.Distance(stranded.Position, goal) < 3f * u.Rules.TowRopeRest, $"{stranded.Position}");
        Assert.Null(stranded.Transit);
        AssertTracked(u);
    }

    [Fact]
    public void Befehl_Abbruch_UnterwegsLoestSchlepp_SchleppgutLiegtAmOrt()
    {
        var u = World();
        var sim = new SimulationRunner();
        var tower = Own(u, "salvager", u.PlayerSector, new Vec2(0, 0));
        var stranded = Own(u, "pickaxe", u.PlayerSector, new Vec2(25, 0));
        stranded.Command = new HoldCommand();
        Assert.True(Commands.Give(u, tower, new TowCommand(stranded.Id, default, u.PlayerSector, new Vec2(-200, 150)), out _, ignoreCapacity: true));
        for (int i = 0; i < 400 && Towing.OfTower(u, tower.Id) is null; i++) sim.Run(u, 5);
        for (int i = 0; i < 6; i++) sim.Run(u, 5);
        Assert.NotNull(Towing.OfTower(u, tower.Id));
        Assert.NotNull(stranded.Transit);
        var rel = Capture<TowReleased>(u);
        Commands.Cancel(u, tower);
        Assert.Empty(u.Tows);
        Assert.Contains(rel, e => e.Reason == "stopped");
        Assert.Null(tower.Transit); Assert.Null(stranded.Transit);
        Assert.True(Vec2.Distance(tower.Position, stranded.Position) < 3f * u.Rules.TowRopeRest + 1f);
        AssertTracked(u);
    }

    [Fact]
    public void Befehl_NeuerBefehlAmSchleppgut_LoestStrahl()
    {
        var u = World();
        var sim = new SimulationRunner();
        var tower = Own(u, "salvager", u.PlayerSector, new Vec2(0, 0));
        var stranded = Own(u, "pickaxe", u.PlayerSector, new Vec2(25, 0));
        stranded.Command = new HoldCommand();
        Commands.Give(u, tower, new TowCommand(stranded.Id, default, u.PlayerSector, new Vec2(-200, 150)), out _, ignoreCapacity: true);
        for (int i = 0; i < 400 && Towing.OfTower(u, tower.Id) is null; i++) sim.Run(u, 5);
        Assert.NotNull(Towing.OfTower(u, tower.Id));
        stranded.Command = new PatrolCommand(new[] { u.PlayerSector });
        sim.Run(u, 2);
        Assert.Empty(u.Tows);
    }

    [Fact]
    public void Befehl_SpeichernLaden_MittenImSchlepp_Bitgleich()
    {
        var u = World();
        var sim = new SimulationRunner();
        var (yard, other) = YardAndNeighbour(u);
        var tower = Own(u, "salvager", other, new Vec2(0, 0));
        var d = Derelict(u, "pip", other, new Vec2(30, 0));
        Commands.Give(u, tower, new TowCommand(d.Id, yard.Id), out _, ignoreCapacity: true);
        for (int i = 0; i < 4000 && !(Towing.OfTower(u, tower.Id) is not null && tower.Transit is not null && d.Transit is not null); i++) sim.Run(u, 5);
        Assert.NotNull(d.Transit);
        sim.Run(u, 50);
        var (copy, _) = SaveGameJson.Read(SaveGameJson.Write(u, Now));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        Assert.True(copy.Tows.Single().Fleet);
        Assert.IsType<TowCommand>(copy.Ships[tower.Id].Command);
        var sim2 = new SimulationRunner();
        sim.Run(u, 3000); sim2.Run(copy, 3000);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        AssertTracked(copy);
    }

    [Fact]
    public void Befehl_OhneSchlepp_WeltBitgleich()
    {
        var a = World(null, 5);
        var b = World(r => { r.TowFleet = false; r.TowCarry = false; r.TowCargoMass = 0f; r.MissionTowChance = 0f; }, 5);
        var sa = new SimulationRunner(); var sb = new SimulationRunner();
        sa.Run(a, 3000); sb.Run(b, 3000);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    [Fact]
    public void Auswahl_MehrereSchiffe_GruendeProSchiff()
    {
        var u = World();
        var (yard, other) = YardAndNeighbour(u);
        var good = Own(u, "salvager", other, new Vec2(0, 0));
        var bad = Own(u, "pip", other, new Vec2(-20, 0));
        var d = Derelict(u, "pip", other, new Vec2(40, 0));
        var targets = FleetTargets.Tow(u, good);
        Assert.Contains(targets, t => t.Command is TowCommand c && c.Target == d.Id && c.Station == yard.Id || t.Command is TowCommand c2 && c2.Target == d.Id);
        var res = FleetSelection.Give(u, new[] { good, bad }, s => new TowCommand(d.Id, yard.Id));
        Assert.Equal(1, res.Given);
        Assert.Single(res.Refused);
        Assert.Contains("Traktorstrahl", res.Refused[0]);
        Assert.Contains(CommandKinds.Tow, FleetSelection.Kinds);
        Assert.Equal("Abschleppen", CommandNames.Kind(CommandKinds.Tow));
        Assert.NotEmpty(FleetSelection.Targets(u, CommandKinds.Tow, new[] { good, bad }, bad));
    }

    // ───────── Punkt 2: Tor und Hangar beim manuellen Schlepp ─────────

    static Ship ManualTower(Universe u, string model = "salvager")
    {
        var p = u.Ships[u.PlayerShip];
        var m = u.ShipModels[model]; var cls = u.ShipClasses[m.ClassKey];
        p.ModelKey = model;
        p.Slots = cls.Slots.Select(s => new ClassSlot { Type = s.Type, Size = s.Size, Facing = s.Facing, Arc = s.Arc }).ToList();
        p.Fit = new List<string?>(m.Fit);
        p.RecomputeStats(u);
        p.DockedAt = default; p.Transit = null; p.DockedSince = -1;
        p.Position = new Vec2(0, 0);
        return p;
    }

    [Fact]
    public void Manuell_Torsprung_SchleppgutSpringtMit()
    {
        var u = World();
        var tower = ManualTower(u);
        var d = Derelict(u, "pip", u.PlayerSector, new Vec2(20, 0));
        Assert.NotNull(Towing.Connect(u, tower, d, tower.Position, out _));
        var g = u.Gates[u.Sectors[u.PlayerSector].Gates.OrderBy(x => x.Value).First()];
        var far = u.Gates[g.Target];
        u.MoveShip(tower, far.Sector); u.PlayerSector = far.Sector;
        Assert.True(Towing.JumpWith(u, tower, far.Position + new Vec2(6, 0)));
        Assert.Equal(far.Sector, d.Sector);
        Assert.NotNull(Towing.OfTower(u, tower.Id));
        AssertTracked(u);
        new SimulationRunner().Run(u, 3);
        Assert.NotNull(Towing.OfTower(u, tower.Id));   // TowSystem löst nicht („jumped“ gilt nur bei Sektorunterschied)
        // Schalter aus: nichts getan
        u.Rules.TowCarry = false;
        Assert.False(Towing.JumpWith(u, tower, default));
    }

    [Fact]
    public void Manuell_Andocken_Wrack_WerftKauft_EigenesSchiffParkt()
    {
        var u = World();
        var (yard, _) = YardAndNeighbour(u);
        var tower = ManualTower(u);
        u.MoveShip(tower, yard.Sector); u.PlayerSector = yard.Sector;
        tower.Position = yard.Position + new Vec2(60, 0);
        var d = Derelict(u, "pip", yard.Sector, tower.Position + new Vec2(20, 0));
        Assert.NotNull(Towing.Connect(u, tower, d, tower.Position, out _));
        var plain = u.StationsById().First(s => s.Dockable && !s.IsBuildSite && !Towing.BuysWrecks(u, s));
        Assert.Null(Towing.OnTowerDocked(u, tower, plain));   // nimmt keine Wracks: der Strahl bleibt für die Ansicht zum Lösen
        Assert.NotNull(Towing.OfTower(u, tower.Id));
        float money0 = u.WalletOf(tower).Credits;
        var delivered = Capture<TowDelivered>(u);
        var msg = Towing.OnTowerDocked(u, tower, yard);
        Assert.NotNull(msg);
        Assert.Equal("sold", Assert.Single(delivered).Kind);
        Assert.True(u.WalletOf(tower).Credits > money0);
        Assert.False(u.Ships.ContainsKey(d.Id));
        Assert.Empty(u.Tows);
        // eigenes Schiff
        var own = Own(u, "pickaxe", yard.Sector, tower.Position + new Vec2(20, 5));
        own.Command = new HoldCommand();
        Assert.NotNull(Towing.Connect(u, tower, own, tower.Position, out _));
        Assert.NotNull(Towing.OnTowerDocked(u, tower, yard));
        Assert.Equal(yard.Id, own.DockedAt);
        Assert.Empty(u.Tows);
        AssertTracked(u);
    }

    [Fact]
    public void Manuell_Andocken_OhneSchalter_KeineMitnahme()
    {
        var u = World(r => r.TowCarry = false);
        var (yard, _) = YardAndNeighbour(u);
        var tower = ManualTower(u);
        u.MoveShip(tower, yard.Sector); u.PlayerSector = yard.Sector;
        var d = Derelict(u, "pip", yard.Sector, tower.Position + new Vec2(20, 0));
        Assert.NotNull(Towing.Connect(u, tower, d, tower.Position, out _));
        Assert.Null(Towing.OnTowerDocked(u, tower, yard));
        Assert.False(Towing.JumpWith(u, tower, default));
    }

    // ───────── Punkt 3: Abschleppauftrag ─────────

    static Station OfferStation(Universe u)
    {
        var t = MissionRules.Types.Get(TowMission.KeyId)!;
        return u.StationsById().First(s => Towing.BuysWrecks(u, s) && s.Dockable && u.FactionOf(s.Owner) is { } f && u.IsNpcFaction(f)
            && Enumerable.Range(0, 40).Any(b => t.Generate(u, s, MissionRng.For(u, s.Id.Value, b), b) is not null));
    }

    [Fact]
    public void Auftrag_AngebotNurMitSchalter_Annehmen_Abschleppen_Erfuellt()
    {
        var u = World();
        var st = OfferStation(u);
        var o = SchmuggelForschungAuftragTests.Offer(u, TowMission.KeyId, st);
        Assert.Equal(st.Id, o.At);
        Assert.True(o.Reward > u.Rules.MissionTowBaseReward - 1f);
        Assert.Contains("schleppen", MissionRules.Types.Get(TowMission.KeyId)!.DescribeOffer(u, o));
        var me = u.Ships[u.PlayerShip];
        var (m, issue) = MissionRules.Accept(u, o.Id, me, remote: true);
        Assert.Null(issue);
        var d = TowMission.ShipOf(u, m!)!;
        Assert.True(d.IsDerelict);
        Assert.Equal(o.Client, d.Owner);
        Assert.Same(m, TowMission.OfShip(u, d));
        Assert.Equal(MissionMarkerKind.Ship, MissionMarkers.For(u).Single(x => x.Mission == m!.Id).Kind);
        // übernehmen geht nicht
        me.DockedAt = default; me.Transit = null;
        if (me.Sector != d.Sector) u.MoveShip(me, d.Sector);
        me.Position = d.Position + new Vec2(15, 0);
        Assert.NotNull(Derelicts.ClaimIssue(u, me, d));
        // Flottenschlepper: nur an die Auftragsstation, nicht an eine andere Werft
        var tower = Own(u, "salvager", d.Sector, d.Position + new Vec2(20, 0));
        var otherYard = u.StationsById().FirstOrDefault(s => s.Id != st.Id && Towing.BuysWrecks(u, s) && s.Dockable);
        if (otherYard is not null) Assert.Contains("herrenlosen", Commands.Check(u, tower, new TowCommand(d.Id, otherYard.Id)) ?? "");
        Assert.True(Commands.Give(u, tower, new TowCommand(d.Id, st.Id), out var msg, ignoreCapacity: true), msg);
        var paid = Capture<MissionPaid>(u);
        var delivered = Capture<TowDelivered>(u);
        var sim = new SimulationRunner();
        for (int n = 0; m!.State == MissionState.Active && n < 80000; n += 20) sim.Run(u, 20);
        Assert.Equal(MissionState.Completed, m!.State);
        Assert.Equal("mission", Assert.Single(delivered).Kind);
        Assert.Equal(o.Reward, paid.Single(p => p.Mission == m.Id).Amount, 1);
        Assert.False(u.Ships.ContainsKey(d.Id));
        Assert.Empty(u.Tows);
    }

    [Fact]
    public void Auftrag_Scheitern_FrachtVerloren_FristAbgelaufen_SchiffWeg()
    {
        var u = World();
        var st = OfferStation(u);
        var me = u.Ships[u.PlayerShip];
        var o = SchmuggelForschungAuftragTests.Offer(u, TowMission.KeyId, st);
        var (m, _) = MissionRules.Accept(u, o.Id, me, remote: true);
        var d = TowMission.ShipOf(u, m!)!;
        u.RemoveShip(d.Id, "destroyed");   // Schleppschiff verloren
        var sim = new SimulationRunner();
        for (int n = 0; u.Missions.Contains(m!) && n < 400; n += 20) sim.Run(u, 20);
        Assert.DoesNotContain(m!, u.Missions);
    }

    [Fact]
    public void Auftrag_Scheitern_FristAbgelaufen_FraktionHoltSchiffZurueck()
    {
        var u = World();
        var st = OfferStation(u);
        var me = u.Ships[u.PlayerShip];
        var sim = new SimulationRunner();
        var o2 = SchmuggelForschungAuftragTests.Offer(u, TowMission.KeyId, st);
        var (m2, issue2) = MissionRules.Accept(u, o2.Id, me, remote: true);
        Assert.Null(issue2);
        var d2 = TowMission.ShipOf(u, m2!)!;
        m2!.Deadline = u.Tick + 5;
        for (int n = 0; u.Missions.Contains(m2) && n < 400; n += 20) sim.Run(u, 20);
        Assert.DoesNotContain(m2, u.Missions);
        Assert.False(u.Ships.ContainsKey(d2.Id));   // die Fraktion holt ihr Schiff zurück
    }

    [Fact]
    public void Auftrag_SchalterAus_KeinAngebot()
    {
        var t = MissionRules.Types.Get(TowMission.KeyId)!;
        var id = OfferStation(World()).Id;
        var u = World(r => r.MissionTowChance = 0f);
        for (long b = 0; b < 100; b++) Assert.Null(t.Generate(u, u.Stations[id], MissionRng.For(u, id.Value, b), b));
        var u2 = World(r => r.TowCarry = false);
        for (long b = 0; b < 100; b++) Assert.Null(t.Generate(u2, u2.Stations[id], MissionRng.For(u2, id.Value, b), b));
        var u3 = World();
        Assert.Contains(Enumerable.Range(0, 100), b => t.Generate(u3, u3.Stations[id], MissionRng.For(u3, id.Value, b), b) is not null);
    }

    // ───── Fehlerrunde: Schlepper verschwindet, Schleppgut am Kontrollpunkt ─────

    [Fact]
    public void Befehl_SchlepperVerschwindetImFlug_SchleppgutHaeltAn_KeineGeisterreise()
    {
        var u = World();
        var sim = new SimulationRunner();
        var tower = Own(u, "salvager", u.PlayerSector, new Vec2(0, 0));
        var stranded = Own(u, "pickaxe", u.PlayerSector, new Vec2(25, 0));
        stranded.Command = new HoldCommand();
        Assert.True(Commands.Give(u, tower, new TowCommand(stranded.Id, default, u.PlayerSector, new Vec2(-200, 150)), out _, ignoreCapacity: true));
        for (int i = 0; i < 400 && Towing.OfTower(u, tower.Id) is null; i++) sim.Run(u, 5);
        for (int i = 0; i < 6; i++) sim.Run(u, 5);
        Assert.NotNull(stranded.Transit);   // gespiegelte Reise läuft
        var rel = Capture<TowReleased>(u);
        Departures.RemoveShip(u, tower, DepartureReason.Destroyed, "test");
        Assert.Empty(u.Tows);
        Assert.Contains(rel, e => e.Reason == "gone");
        Assert.Null(stranded.Transit);   // vorher: Reise ohne Ende
        AssertTracked(u);
        sim.Run(u, 200);
        Assert.Null(stranded.Transit);
        // Befehle gehen wieder
        var goal = stranded.Position + new Vec2(40, 0);
        Assert.True(Commands.Give(u, stranded, new GoToCommand(stranded.Sector, goal, default), out var msg, ignoreCapacity: true), msg);
        for (int i = 0; i < 400 && stranded.Command is not null; i++) sim.Run(u, 10);
        Assert.True(Vec2.Distance(stranded.Position, goal) < 8f, $"{stranded.Position} statt {goal}");
        AssertTracked(u);
    }

    /// <summary>Tor aus dem Spielersektor; der Zielsektor verlangt Einreisestufe 1 (Schmuggelkontrolle) mit „food“ als Schmuggelware.</summary>
    static Gate ContrabandGate(Universe u, SectorId from)
    {
        var g = u.Gates[u.Sectors[from].Gates.OrderBy(x => x.Value).First()];
        var far = u.Gates[g.Target];
        var acc = u.Sectors[far.Sector].Access;
        acc.EntryLevel = 1; acc.ExitLevel = 0; acc.Enforced = true; acc.SinceTick = u.Tick; acc.ExpiresTick = u.Tick + 100_000;
        GateAccess.SyncRestricted(u);
        u.TouchAccess();
        u.Rules.Contraband.Add("food");
        return g;
    }

    [Fact]
    public void Manuell_Torsprung_SchleppgutMitSchmuggelware_WirdAbgewiesen_LeerZahltZoll()
    {
        var u = World();
        var tower = ManualTower(u);
        var d = Derelict(u, "pip", u.PlayerSector, new Vec2(20, 0));
        var g = ContrabandGate(u, u.PlayerSector);
        Assert.True(GateAccess.TryPlayerJump(u, tower, g).Allowed);   // der Schlepper selbst darf durch
        // leer: darf mit, Zoll aus der Kasse des Schleppers
        float before = u.WalletOf(tower).Credits;
        var pass = Towing.CarryPassage(u, tower, d, g);
        Assert.True(pass.Allowed);
        Assert.Null(Towing.CarryGateIssue(u, tower, d, g));
        Assert.Equal(before - pass.Toll, u.WalletOf(tower).Credits, 2);
        // mit Schmuggelware: abgewiesen, das Verbrechen geht an den Schlepper
        d.Cargo[u.FindGood("food")!.Id] = 5f;
        var why = Towing.CarryGateIssue(u, tower, d, g);
        Assert.NotNull(why);
        Assert.Contains("Schmuggel", why);
        Assert.Contains("vor dem Tor", why);
        // Flottenschlepp: die Route über dieses Tor wird gar nicht erst angetreten
        Assert.NotNull(Towing.CarryRouteIssue(u, tower, d, new[] { g.Id }));
        d.Cargo.Clear();
        Assert.Null(Towing.CarryRouteIssue(u, tower, d, new[] { g.Id }));
    }

    [Fact]
    public void Befehl_SchleppgutMitSchmuggelware_ReiseStartetNicht_StrahlLoestSich()
    {
        var u = World();
        var sim = new SimulationRunner();
        var (yard, other) = YardAndNeighbour(u);
        var tower = Own(u, "salvager", other, new Vec2(0, 0));
        var d = Derelict(u, "pip", other, new Vec2(30, 20));
        d.Cargo[u.FindGood("food")!.Id] = 5f;
        // Einreise in den Werftsektor mit Schmuggelkontrolle
        var acc = u.Sectors[yard.Sector].Access;
        acc.EntryLevel = 1; acc.Enforced = true; acc.SinceTick = u.Tick; acc.ExpiresTick = u.Tick + 100_000;
        GateAccess.SyncRestricted(u); u.TouchAccess();
        u.Rules.Contraband.Add("food");
        Assert.True(Commands.Give(u, tower, new TowCommand(d.Id, yard.Id), out var msg, ignoreCapacity: true), msg);
        var ended = Capture<CommandEnded>(u);
        RunUntilDone(u, sim, tower, 20000);
        Assert.Equal("failed", ended.Last(e => e.Ship == tower.Id).Outcome);
        Assert.Empty(u.Tows);
        Assert.Equal(other, d.Sector);
        Assert.Null(d.Transit);
        AssertTracked(u);
    }
}
