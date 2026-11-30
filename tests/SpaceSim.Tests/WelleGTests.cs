using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Trading;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Welle G (drei Sonnet-Spieltests): G1 gemeinsamer Angriff — ein Verband sammelt sich außerhalb der Geschützreichweite, bevor er eine Station/ein Tor
/// angreift; G2 der Sitz der etablierten Banditen fällt (zerstört, Sektor verloren, Not-Sitz nur in freiem Raum, sonst sitzlos ohne Notbeschaffung);
/// G3a Großkampfschiff-Abklingzeit auch ab Verlust; G3b Versorger holt Raketen; G3c eigene Stationen handeln immer.
/// </summary>
public class WelleGTests
{
    readonly Xunit.Abstractions.ITestOutputHelper _out;
    public WelleGTests(Xunit.Abstractions.ITestOutputHelper o) => _out = o;

    static readonly SectorId Delta = new(4), Nebelmark = new(9), Abgrund = new(11);
    static readonly ActorId BanditActor = new(4);

    /// <summary>Welle G zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleG(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.SiegeMuster = false;
        r.BanditSeatFalls = false;
        r.CapitalCooldownFromLoss = false;
        r.SupplyAllGoods = false;
        r.OwnStationsAlwaysTrade = false;
    }

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 200_000f;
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

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.SiegeMuster); Assert.False(c.BanditSeatFalls); Assert.False(c.CapitalCooldownFromLoss); Assert.False(c.SupplyAllGoods); Assert.False(c.OwnStationsAlwaysTrade);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.SiegeMuster); Assert.True(r.BanditSeatFalls); Assert.True(r.CapitalCooldownFromLoss); Assert.True(r.SupplyAllGoods); Assert.True(r.OwnStationsAlwaysTrade);
        Assert.Equal(0.75f, r.SiegeMusterShare);
        RevertWelleG(def);
        Assert.False(r.SiegeMuster); Assert.False(r.BanditSeatFalls);
    }

    /// <summary>Ohne Spieleraktion und ohne Krieg ändert Welle G nichts an der NPC-Welt.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleG_Bitgleich()
    {
        var on = WorldBuilder.Build(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson()));
        var offDef = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleG(offDef);
        var off = WorldBuilder.Build(offDef);
        new SimulationRunner().Run(on, 3000);
        new SimulationRunner().Run(off, 3000);
        on.Rules.SiegeMuster = off.Rules.SiegeMuster;   // Regeln selbst sind nicht gehasht, nur der Zustand
        Assert.Equal(UniverseHash.Compute(off), UniverseHash.Compute(on));
    }

    // ───────── G1 ─────────

    static (Universe u, Station target, List<Ship> ships, Squadron sq) SquadScenario(Action<EconomyRules>? tweak = null)
    {
        var u = World(tweak);
        var target = St(u, 17);   // Wirtschaftsstation in Delta
        var ships = new List<Ship>
        {
            Own(u, "bastion", St(u, 18)),   // Werft Delta (nah)
            Own(u, "bastion", St(u, 50)),   // Werft Vesta (zwei Sektoren weiter)
            Own(u, "destroyer", St(u, 59)), // Werft Hephaistos
        };
        var sq = Squadrons.Create(u, ships[0], "Testverband", out var m)!;
        Assert.NotNull(sq);
        foreach (var s in ships.Skip(1)) Assert.True(Squadrons.Join(u, sq, s, out m), m);
        Squadrons.SetRules(u, sq, Engagement.Attack);
        return (u, target, ships, sq);
    }

    [Fact]
    public void Verband_Station_SammeltZuerst_AngriffGemeinsam()
    {
        var (u, target, ships, sq) = SquadScenario(r => r.SiegeMusterTicks = 30000);
        var ev = Capture(u);
        var cmd = new AttackCommand(default, target.Id, default, target.Sector);
        Assert.True(Squadrons.Command(u, sq, cmd, out var msg), msg);
        Assert.Contains("sammeln sich", msg);
        foreach (var s in ships)
        {
            var a = Assert.IsType<AttackCommand>(s.Command);
            Assert.Equal(ships.Min(x => x.Id.Value), a.Group.Value);
            Assert.True(SiegeMuster.Gathering(a));
            float gun = StationCombat.GunRange(u, target);
            Assert.True(Vec2.Distance(a.Muster, target.Position) >= gun + u.Rules.SiegeMusterMargin * 0.5f, "Sammelpunkt außerhalb der Geschützreichweite");
        }
        Assert.Contains(ev, e => e is SiegeMusterChanged { Started: true, Total: 3 });
        Assert.StartsWith("Sammelt sich vor", Commands.Describe(u, ships[0]));
        var runner = new SimulationRunner();
        int readyAtStart = -1; long startTick = -1;
        var tref = SiegeRef.Of(target.Id);
        for (int i = 0; i < 6000 && startTick < 0; i++)
        {
            runner.Step(u);
            if (SiegeTargets.SiegeOf(u, tref) is { } e && e.Participants.Any(p => ships.Any(s => s.Id == p.Ship)))
            {
                startTick = u.Tick;
                readyAtStart = ships.Count(s => s.Command is AttackCommand a && a.MusterUntil < 0);
            }
        }
        _out.WriteLine($"Belagerung ab Tick {startTick}, gesammelt {readyAtStart}");
        Assert.True(startTick > 0, "Belagerung beginnt");
        Assert.Equal(3, readyAtStart);   // ⌈0,75 × 3⌉ = 3: niemand beginnt allein
        Assert.Contains(ev, e => e is SiegeMusterChanged { Started: false });
        // ohne Regel: der Anführer allein bekommt den Angriff, die übrigen folgen ihm (alte Regel)
        var (u2, t2, s2, sq2) = SquadScenario(r => r.SiegeMuster = false);
        Assert.True(Squadrons.Command(u2, sq2, new AttackCommand(default, t2.Id, default, t2.Sector), out _));
        Assert.IsType<AttackCommand>(s2[0].Command);
        Assert.Equal(0, ((AttackCommand)s2[0].Command!).Group.Value);
        Assert.IsType<FollowCommand>(s2[1].Command);
    }

    [Fact]
    public void Sammeln_Frist_AngekommeneGreifenAn()
    {
        var (u, target, ships, sq) = SquadScenario(r => { r.SiegeMusterTicks = 600; r.SiegeMusterShare = 1f; });
        Assert.True(Squadrons.Command(u, sq, new AttackCommand(default, target.Id, default, target.Sector), out _));
        // das ferne Schiff kommt nicht rechtzeitig: es bleibt angedockt (Befehl ruht über Notfall)
        ships[2].Hull = ships[2].MaxHull * 0.1f;
        var runner = new SimulationRunner();
        var tref = SiegeRef.Of(target.Id);
        long start = -1;
        for (int i = 0; i < 4000 && start < 0; i++)
        {
            runner.Step(u);
            if (SiegeTargets.SiegeOf(u, tref) is { } e && e.Participants.Any(p => p.Ship == ships[0].Id || p.Ship == ships[1].Id)) start = u.Tick;
        }
        _out.WriteLine($"Angriff ab {start}");
        Assert.True(start > 0);
        Assert.True(start >= 600, "vor der Frist greift niemand an (Anteil 1, das dritte Schiff fehlt)");
    }

    [Fact]
    public void VerbandGreiftAn_HUD_SammeltAuch_SpeichernLadenBitgleich()
    {
        var u = World(r => r.SiegeMusterTicks = 30000);
        var yard = St(u, 18);
        var me = u.Ships[u.PlayerShip];
        u.MoveShip(me, yard.Sector);
        me.Position = yard.Position + new Vec2(30f, 30f);
        u.PlayerSector = yard.Sector;
        var a = Own(u, "bastion", yard);
        var b = Own(u, "bastion", yard);
        var target = St(u, 17);
        int n = FleetAttack.OrderWing(u, new AttackCommand(default, target.Id, default, target.Sector), out var msg);
        Assert.Equal(2, n);
        Assert.Contains("sammeln sich", msg);
        Assert.True(SiegeMuster.Gathering((AttackCommand)a.Command!));
        new SimulationRunner().Run(u, 20);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var v = SaveGameJson.Read(json).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.Equal(((AttackCommand)a.Command!), (AttackCommand)v.Ships[a.Id].Command!);
        new SimulationRunner().Run(u, 300);
        new SimulationRunner().Run(v, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    // ───────── G2 ─────────

    static Station Seat(Universe u) => Bandits.Seat(u, BanditActor)!;

    [Fact]
    public void Banditensitz_Faellt_SektorVerloren_NotSitzImFreienRaum()
    {
        var u = World();
        var seat = Seat(u);
        Assert.Equal(Abgrund, seat.Sector);
        Assert.Equal(new FactionId(4), u.Sectors[Abgrund].Owner);
        var works = Bandits.Economic(u, BanditActor).Where(s => s.Sector == Abgrund).Select(s => s.Id).ToList();
        Assert.NotEmpty(works);
        var raiders = u.Ships.Values.Where(s => s.Owner == BanditActor && ThreatMap.IsRaider(s)).Select(s => s.Id).ToList();
        var ev = Capture(u);
        StationCombat.Fall(u, seat, u.PlayerActor);
        Assert.False(u.Stations.ContainsKey(seat.Id));
        Assert.Contains(ev, e => e is StationFell { How: "destroyed" });
        foreach (var id in works) Assert.Equal(u.FreeActor, u.Stations[id].Owner);
        Assert.NotEqual(new FactionId(4), u.Sectors[Abgrund].Owner);
        Assert.DoesNotContain(u.Ships.Values, s => s.Owner == BanditActor && Wars.IsWarship(s));
        foreach (var id in raiders) Assert.True(u.Ships.ContainsKey(id), "Kaperschiffe bleiben");
        var lost = Assert.Single(ev.OfType<BanditSeatLost>());
        // Not-Sitz: Nebelmark (herrenlos, ohne Spielereigentum), bezahlt aus der Bandenkasse
        var ns = Seat(u);
        Assert.Equal(Nebelmark, ns.Sector);
        Assert.Equal(ns.Id, lost.NewSeat);
        Assert.Equal(new FactionId(4), u.Sectors[Nebelmark].Owner);
        Assert.Contains(ev, e => e is TreasuryUpkeep { Purpose: "bandit_seat" });
        // Kaperschiffe haben die neue Heimat
        foreach (var id in raiders) Assert.Equal(ns.Id, PirateSystem.Home(u, u.Ships[id])!.Id);
    }

    [Fact]
    public void Banditensitz_KeinRaum_Sitzlos_KeineNotbeschaffung_SpaeterNeubau()
    {
        var u = World();
        // Spielereigentum in Nebelmark sperrt den einzigen freien Sektor
        var neb = u.Sectors[Nebelmark];
        var any = u.StationsById().First(s => s.Sector == Delta && s.Production.Count > 0);
        any.Owner = u.PlayerActor;
        u.Sectors[Delta].Stations.Remove(any.Id);
        any.Sector = Nebelmark; any.Position = new Vec2(0f, 0f);
        neb.Stations.Add(any.Id);
        var a = u.Actors[BanditActor];
        a.Treasury.Credits = 100_000f;
        StationCombat.Fall(u, Seat(u), u.PlayerActor);
        Assert.Null(Bandits.Seat(u, BanditActor));
        Assert.Contains("sitzlos", Bandits.Text(u, BanditActor));
        Assert.Contains(FactionViability.Check(u, BanditActor), i => i.Kind == ViabilityIssueKind.NoHideout);
        int stations = u.Stations.Count, ships = u.Ships.Count;
        float money = a.Treasury.Credits;
        // keine Notbeschaffung, kein Schleifen: während der Sperrfrist entsteht nichts
        new SimulationRunner().Run(u, 3000);
        Assert.Null(Bandits.Seat(u, BanditActor));
        Assert.DoesNotContain(u.Ships.Values, s => s.Owner == BanditActor && Wars.IsWarship(s));
        // nach der Sperrfrist: Abgrund ist frei (kein Spielereigentum) — Neubau aus der Kasse
        u.Tick = a.BanditSeatLostTick + u.Rules.BanditSeatRebuildTicks;
        a.Treasury.Credits = 100_000f;
        var ev = Capture(u);
        new BanditSystem().Step(u, BanditSystem.Interval);
        var ns = Seat(u);
        Assert.Equal(Abgrund, ns.Sector);
        Assert.Contains(ev, e => e is BanditReseated);
        _out.WriteLine($"Stationen {stations}, Schiffe {ships}, Kasse {money:0}");
    }

    [Fact]
    public void RegelAus_SitzNurAusgeschaltet_KleineVersteckeUnveraendert()
    {
        var u = World(r => r.BanditSeatFalls = false);
        var seat = Seat(u);
        StationCombat.Fall(u, seat, u.PlayerActor);
        Assert.True(u.Stations.ContainsKey(seat.Id));
        Assert.True(seat.Condition!.Disabled);
        var v = World();
        var hideout = v.StationsById().First(s => s.TypeKey == "pirate_hideout");
        StationCombat.Fall(v, hideout, v.PlayerActor);
        Assert.True(v.Stations.ContainsKey(hideout.Id));
        Assert.True(hideout.Condition!.Disabled);
    }

    [Fact]
    public void Banditensitz_SpeichernLadenBitgleich()
    {
        var u = World();
        StationCombat.Fall(u, Seat(u), u.PlayerActor);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var v = SaveGameJson.Read(json).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.Equal(u.Actors[BanditActor].BanditSeatLostTick, v.Actors[BanditActor].BanditSeatLostTick);
        new SimulationRunner().Run(u, 400);
        new SimulationRunner().Run(v, 400);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    // ───────── G3 ─────────

    [Fact]
    public void Grosskampfschiff_AbklingzeitAbVerlust()
    {
        foreach (bool rule in new[] { true, false })
        {
            var u = World(r => r.CapitalCooldownFromLoss = rule);
            new CapitalOrderSystem().Attach(u);
            var f = new FactionId(1);
            var a = u.Actors[new ActorId(1)];
            Wars.Declare(u, new FactionId(2), f);
            var m = u.ShipModels["battlecruiser"];
            var home = SecuritySystem.HomeBaseFor(u, f, null)!;
            var ship = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Warship, Controller.Ai, a.Id, home, 0f);
            u.AddShip(ship);
            var state = CapitalOrderState.Of(u);
            state.LastOrder[f.Value] = 0;
            u.Tick = 100_000;
            Departures.RemoveShip(u, ship, DepartureReason.Destroyed, "test");
            a.Treasury.Credits = 10_000_000f;
            var placed = CapitalOrders.TryPlace(u, f);
            if (rule) { Assert.Equal(100_000L, state.LastOrder[f.Value]); Assert.Null(placed); }
            else Assert.NotNull(placed);
        }
    }

    [Fact]
    public void Versorger_HoltRaketen()
    {
        foreach (bool rule in new[] { true, false })
        {
            var u = World(r => r.SupplyAllGoods = rule);
            var yard = St(u, 18);
            var tanker = Own(u, "hauler", yard);
            var frig = Own(u, "bastion", yard);
            tanker.DockedAt = default; frig.DockedAt = default;
            frig.Position = tanker.Position + new Vec2(5f, 0f);
            frig.Systems.MissilesMissing = 6f;   // ein Raketenwerfer leer geschossen (Bedarf unter der alten Mindestmenge 10)
            Assert.True(frig.Stats.MissileCapacity >= 1f);
            var targets = FleetSupply.Targets(u, tanker);
            var got = FleetSupply.Shortest(u, tanker, targets);
            var mis = Missiles.MissileGood(u)!;
            _out.WriteLine($"Regel {rule}: Bedarf Raketen {frig.Systems.MissilesMissing}, kürzeste Ware {got?.Value}");
            if (rule) Assert.Equal(mis.Id, got);
            else Assert.NotEqual(mis.Id, got);
        }
    }

    [Fact]
    public void EigeneStation_HandeltImmer()
    {
        // Standardwelt (eigene Spielerfraktion): gesucht bei allen NPC-Fraktionen — eigene Station handelt (keine Lücke)
        var u = World();
        var st = u.StationsById().First(s => s.Production.Count > 0 && s.Sector == Delta);
        st.Owner = u.PlayerActor;
        foreach (var f in u.NpcFactionIds())
            u.Actors[u.PlayerActor].Wanted[f] = new WantedRecord { Heat = 4f, Fine = 2000f, LastCrimeTick = u.Tick, LastCrime = "assault" };
        var me = u.Ships[u.PlayerShip];
        Assert.Null(TradeActions.Refusal(u, me, st));
        // ohne eigene Spielerfraktion (Mitglied der Union): die Lücke — ohne Regel verweigert die eigene Station den Handel
        foreach (bool rule in new[] { false, true })
        {
            var v = World(r => { r.PlayerOwnFaction = false; r.OwnStationsAlwaysTrade = rule; });
            var s2 = v.StationsById().First(s => s.Production.Count > 0 && v.FactionOf(s) is not null);
            s2.Owner = v.PlayerActor;
            var mem = v.FactionOf(s2)!.Value;
            v.Actors[v.PlayerActor].Wanted[mem] = new WantedRecord { Heat = 4f, Fine = 2000f, LastCrimeTick = v.Tick, LastCrime = "assault" };
            var r2 = TradeActions.Refusal(v, v.Ships[v.PlayerShip], s2);
            if (rule) Assert.Null(r2); else Assert.NotNull(r2);
        }
    }
}
