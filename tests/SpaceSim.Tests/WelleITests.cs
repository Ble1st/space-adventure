using SpaceSim.Core.Combat;
using SpaceSim.Core.Comms;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Welle I: strenger Not-Sitz, Eingliedern besiegter Fraktionen, Umwidmen eroberter Hauptquartiere, Sammeln auch bei laufender Spielerbelagerung,
/// Fortschritt hält die Kriegsmüdigkeit auf, Endspiel (Supermacht, Stationskauf) und der Absturz im Lagerdienst.
/// </summary>
public class WelleITests
{
    readonly ITestOutputHelper _out;
    public WelleITests(ITestOutputHelper o) => _out = o;

    /// <summary>Welle I zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleI(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.SeatRelocationStrict = false;
        r.AnnexDefeated = false;
        r.HqConvert = false;
        r.MusterDuringPlayerSiege = false;
        r.WarshipsRespectLocks = false;
        r.WarProgressHoldsWeariness = false;
        r.PlayerRewarCooldownTicks = 0;
        r.SuperpowerGoal = false;
        r.StationBuyOffers = false;
    }

    static readonly FactionId Union = new(1), Guild = new(2), Montan = new(3);
    static readonly SectorId Alpha = new(1), Hephaistos = new(7), Aurelia = new(8);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 2_000_000f;
        return u;
    }

    static Station St(Universe u, int id) => u.Stations[new StationId(id)];
    static FactionId Me(Universe u) => u.PlayerFaction!.Value;

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    static Ship Own(Universe u, string model, Station at)
    {
        var m = u.ShipModels[model];
        var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
        s.HomeBase = at.Id;
        u.AddShip(s);
        s.RecomputeStats(u);
        return s;
    }

    static Station HqOf(Universe u, FactionId f) =>
        u.StationsById().First(st => st.Owner == (ActorId)f && StationProtection.KindOf(u, st) == GovernmentKind.Headquarters);

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.SeatRelocationStrict); Assert.False(c.AnnexDefeated); Assert.False(c.HqConvert); Assert.False(c.MusterDuringPlayerSiege);
        Assert.False(c.WarProgressHoldsWeariness); Assert.Equal(0, c.PlayerRewarCooldownTicks); Assert.False(c.SuperpowerGoal); Assert.False(c.StationBuyOffers);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.SeatRelocationStrict); Assert.True(r.AnnexDefeated); Assert.True(r.HqConvert); Assert.True(r.MusterDuringPlayerSiege);
        Assert.True(r.WarProgressHoldsWeariness); Assert.Equal(8000, r.PlayerRewarCooldownTicks); Assert.True(r.SuperpowerGoal); Assert.True(r.StationBuyOffers);
        RevertWelleI(def);
        Assert.False(r.SeatRelocationStrict); Assert.False(r.StationBuyOffers);
    }

    /// <summary>Ohne Sitzverlust, Krieg oder Spieleraktion ändert Welle I nichts an der NPC-Welt.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleI_Bitgleich()
    {
        var on = WorldBuilder.Build(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson()));
        var offDef = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleI(offDef);
        var off = WorldBuilder.Build(offDef);
        new SimulationRunner().Run(on, 3000);
        new SimulationRunner().Run(off, 3000);
        Assert.Null(on.WelleI);
        Assert.Equal(UniverseHash.Compute(off), UniverseHash.Compute(on));
    }

    // ───────── I1 ─────────

    [Fact]
    public void NotSitz_NichtImVerlorenenSektor_Abklingzeit_ErlassNurEinmal()
    {
        var u = World();
        var ev = Capture(u);
        var hq = HqOf(u, Union);
        Assert.Equal(Alpha, hq.Sector);
        Capitulation.Capitulate(u, hq, u.PlayerActor, u.PlayerActor);
        var reloc = Assert.Single(ev.OfType<SeatRelocated>());
        _out.WriteLine($"Not-Sitz in {u.Sectors[reloc.Sector].Name}, gezahlt {reloc.Paid:0}, erlassen {reloc.Waived:0}");
        Assert.NotEqual(Alpha, reloc.Sector);
        Assert.Equal(Union, u.Sectors[reloc.Sector].Owner);
        Assert.True(reloc.Paid >= (reloc.Paid + reloc.Waived) * 0.75f - 1f || u.Actors[Union].Treasury.Credits <= 1f, "erstes Mal: 75 % aus der Kasse");
        // zweiter Verlust innerhalb der Abklingzeit: kein neuer Sitz, Handlungsfähigkeit meldet ihn
        u.Actors[Union].Treasury.Credits = 10_000_000f;
        var hq2 = St(u, reloc.Station.Value);
        Capitulation.Capitulate(u, hq2, u.PlayerActor, u.PlayerActor);
        Assert.Single(ev.OfType<SeatRelocated>());
        Assert.False(SeatRelocation.HasSeat(u, Union));
        Assert.Contains(FactionViability.Check(u, Union), i => i.Kind == ViabilityIssueKind.NoSeat);
        // nach der Abklingzeit: neuer Sitz nur mit voller Bezahlung
        u.Tick += u.Rules.SeatRelocationCooldownTicks + 1;
        u.Actors[Union].Treasury.Credits = 100f;
        Assert.Null(SeatRelocation.Ensure(u, Union));
        u.Actors[Union].Treasury.Credits = 10_000_000f;
        var third = SeatRelocation.Ensure(u, Union);
        Assert.NotNull(third);
        var r3 = ev.OfType<SeatRelocated>().Last();
        Assert.Equal(0f, r3.Waived);
        Assert.NotEqual(hq2.Sector, third!.Sector);
    }

    [Fact]
    public void NotSitz_AlteRegel_ImSelbenSektor_UndUmkaempfterSektorAusgeschlossen()
    {
        var u = World(r => r.SeatRelocationStrict = false);
        var ev = Capture(u);
        Capitulation.Capitulate(u, HqOf(u, Union), u.PlayerActor, u.PlayerActor);
        var reloc = Assert.Single(ev.OfType<SeatRelocated>());
        Assert.Equal(Alpha, reloc.Sector);   // alte Regel: sofort im eroberten Sektor
        // streng: ein umkämpfter Sektor (Spieler-Einfluss über der Schwelle) kommt nicht in Frage
        var v = World();
        var owned = v.Sectors.Values.Where(s => s.Owner == Union && s.Id != Alpha).ToList();
        foreach (var s in owned) s.Influence[Me(v)] = 0.9f;
        var ev2 = Capture(v);
        Capitulation.Capitulate(v, HqOf(v, Union), v.PlayerActor, v.PlayerActor);
        Assert.Empty(ev2.OfType<SeatRelocated>());
        Assert.False(SeatRelocation.HasSeat(v, Union));
        // 2000 Ticks: keine Endlosschleife, keine Ausnahme
        new SimulationRunner().Run(v, 2000);
    }

    // ───────── I2 ─────────

    static void Defeat(Universe u, FactionId f)
    {
        Departures.RemoveStation(u, HqOf(u, f), DepartureReason.Destroyed, "test");
        foreach (var s in u.Sectors.Values.Where(s => s.Owner == f)) s.Owner = Me(u);
    }

    [Fact]
    public void Eingliedern_BesiegteFraktion_StationenAnSpieler_FraktionVerschwindet()
    {
        var u = World();
        Assert.NotNull(Annexation.Issue(u, Montan));   // hält noch Sektoren und Sitz
        Defeat(u, Montan);
        var comms = CommsActions.Default();
        Assert.Contains(comms.Offers(u), o => o.Key == $"annex:{Montan.Value}" && o.Possible);
        var eco = Annexation.StationsOf(u, Montan).Where(st => u.StationTypes[st.TypeKey].Government == GovernmentKind.None).Select(st => st.Id).ToList();
        Assert.NotEmpty(eco);
        float price = Annexation.Price(u, Montan);
        float before = u.PlayerWallet.Credits;
        var ev = Capture(u);
        var r = comms.Execute(u, $"annex:{Montan.Value}");
        Assert.True(r.Success, r.Message);
        _out.WriteLine(r.Message);
        Assert.Equal(before - price, u.PlayerWallet.Credits, 1);
        Assert.All(eco, id => Assert.Equal(u.PlayerActor, u.Stations[id].Owner));
        Assert.DoesNotContain(u.Stations.Values, st => st.Owner == (ActorId)Montan);
        Assert.DoesNotContain(u.Ships.Values, s => s.Owner == (ActorId)Montan);
        Assert.False(u.IsNpcFaction(Montan));
        Assert.DoesNotContain(Montan, u.NpcFactionIds());
        Assert.Equal(0f, u.Actors[Montan].Treasury.Credits);
        Assert.Contains(ev, e => e is FactionAnnexed);
        // 3000 Ticks: kein Not-Sitz, keine Polizei, nichts entsteht neu für die aufgelöste Fraktion
        new SimulationRunner().Run(u, 3000);
        Assert.DoesNotContain(u.Stations.Values, st => st.Owner == (ActorId)Montan);
        Assert.DoesNotContain(u.Ships.Values, s => s.Owner == (ActorId)Montan);
        Assert.False(comms.Execute(u, $"annex:{Montan.Value}").Success);
        // Speichern/Laden bitgleich
        var v = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.False(v.IsNpcFaction(Montan));
        new SimulationRunner().Run(u, 300);
        new SimulationRunner().Run(v, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Eingliedern_Ablehnungen_OhneZustandsaenderung()
    {
        var u = World();
        var comms = CommsActions.Default();
        var h0 = UniverseHash.Compute(u);
        Assert.False(comms.Execute(u, $"annex:{Montan.Value}").Success);   // nicht besiegt
        Assert.False(comms.Execute(u, "annex:x").Success);
        Assert.False(comms.Execute(u, $"annex:{Me(u).Value}").Success);
        Assert.Equal(h0, UniverseHash.Compute(u));
        Defeat(u, Montan);
        u.PlayerWallet.Credits = 10f;
        Assert.Contains("fehlt", comms.Execute(u, $"annex:{Montan.Value}").Message);
        var off = World(r => r.AnnexDefeated = false);
        Defeat(off, Montan);
        Assert.False(comms.Execute(off, $"annex:{Montan.Value}").Success);
    }

    // ───────── I3 ─────────

    [Fact]
    public void Umwidmen_ErobertesHq_WirdSektorbehoerde_SektorBleibt()
    {
        var u = World();
        var hq = HqOf(u, Montan);
        var sector = u.Sectors[hq.Sector];
        Capitulation.Capitulate(u, hq, u.PlayerActor, u.PlayerActor);
        var comms = CommsActions.Default();
        string key = $"hqconvert:{hq.Id.Value}";
        Assert.Contains(comms.Offers(u), o => o.Key == key && o.Possible);
        float before = u.PlayerWallet.Credits;
        var r = comms.Execute(u, key);
        Assert.True(r.Success, r.Message);
        var st = u.Stations[hq.Id];
        Assert.Equal(GovernmentKind.SectorHq, StationProtection.KindOf(u, st));
        Assert.Equal(u.PlayerActor, st.Owner);
        Assert.True(u.PlayerWallet.Credits < before);
        Assert.DoesNotContain(PlayerHq.All(u), s => s.Id == hq.Id);
        Assert.False(comms.Execute(u, key).Success);   // kein HQ mehr
        Assert.False(comms.Execute(u, $"hqconvert:{St(u, 18).Id.Value}").Success);   // fremde Station
        _out.WriteLine($"{r.Message} Einfluss Spieler {sector.Influence.GetValueOrDefault(Me(u)):0.00}");
    }

    // ───────── I5 ─────────

    [Fact]
    public void Sammeln_AuchBeiLaufenderSpielerbelagerung()
    {
        foreach (bool rule in new[] { true, false })
        {
            var u = World(r => { r.MusterDuringPlayerSiege = rule; r.SiegeMusterTicks = 30000; });
            var yard = St(u, 18);
            var target = St(u, 17);
            var me = u.Ships[u.PlayerShip];
            u.MoveShip(me, yard.Sector);
            me.Position = target.Position + new Vec2(40f, 0f);
            u.PlayerSector = yard.Sector;
            Siege.Start(u, me, target);
            var a = Own(u, "bastion", St(u, 50));
            var b = Own(u, "bastion", St(u, 59));
            int n = SiegeMuster.Order(u, new List<Ship> { a, b }, new AttackCommand(default, target.Id, default, target.Sector), _ => true, out var msg, out _);
            Assert.Equal(2, n);
            Assert.Equal(rule, SiegeMuster.Gathering((AttackCommand)a.Command!));
            _out.WriteLine($"Regel {rule}: {msg}");
        }
    }

    // ───────── I6 ─────────

    [Fact]
    public void Krieg_FortschrittHaeltMuedigkeitAuf_HarteObergrenze()
    {
        foreach (bool rule in new[] { true, false })
        {
            var u = World(r => r.WarProgressHoldsWeariness = rule);
            var w = Wars.PlayerDeclare(u, Montan);
            w.Since = u.Tick - 20000;
            w.LossB = w.LossA = 0f;
            // Verlust der KI-Seite gerade eben (Fortschritt)
            Wars.OnLoss(u, (ActorId)Montan, u.PlayerActor, 50000f);
            Assert.Equal(rule, w.ProgressTick > 0);
            var ws = new WarSystem();
            ws.Step(u, 100);
            Assert.Equal(rule, u.Wars.Contains(w));
        }
        // harte Obergrenze: nach WarProgressMaxTicks endet der Krieg trotz Fortschritt
        var v = World();
        var w2 = Wars.PlayerDeclare(v, Montan);
        Wars.OnLoss(v, (ActorId)Montan, v.PlayerActor, 50000f);
        w2.Since = v.Tick - v.Rules.WarProgressMaxTicks - 1;
        new WarSystem().Step(v, 100);
        Assert.DoesNotContain(w2, v.Wars);
    }

    [Fact]
    public void Krieg_KuerzereAbklingzeit_GegenFraktionImSpielergebiet()
    {
        var u = World();
        var w = Wars.PlayerDeclare(u, Montan);
        Wars.MakePeace(u, w, "test");
        Assert.NotNull(Wars.PlayerDeclareIssue(u, Montan));
        u.Tick += u.Rules.PlayerRewarCooldownTicks + 1;
        Assert.Contains("zu frisch", Wars.PlayerDeclareIssue(u, Montan) ?? "");   // noch kein Spielergebiet daneben
        // ein Nachbarsektor von Hephaistos gehört dem Spieler
        var heph = u.Sectors[Hephaistos];
        var nb = heph.Gates.Select(g => u.Gates[u.Gates[g].Target].Sector).First(s => u.Sectors[s].Owner != Montan);
        u.Sectors[nb].Owner = Me(u);
        Assert.True(WarProgress.HoldsPlayerArea(u, Montan));
        Assert.Null(Wars.PlayerDeclareIssue(u, Montan));
    }

    // ───────── I7 ─────────

    [Fact]
    public void Supermacht_AlleSektoren_Meilenstein()
    {
        var u = World();
        var ev = Capture(u);
        new WelleISystem().Step(u, 100);
        Assert.Null(u.WelleI);
        foreach (var s in u.Sectors.Values) s.Owner = Me(u);
        new WelleISystem().Step(u, 100);
        Assert.True(u.WelleI!.SuperpowerTick > 0);
        Assert.Single(ev.OfType<SuperpowerReached>());
        new WelleISystem().Step(u, 100);
        Assert.Single(ev.OfType<SuperpowerReached>());
        var off = World(r => r.SuperpowerGoal = false);
        foreach (var s in off.Sectors.Values) s.Owner = Me(off);
        new WelleISystem().Step(off, 100);
        Assert.Null(off.WelleI);
    }

    [Fact]
    public void Stationskauf_Zustimmung_GeldAnBesitzer()
    {
        var u = World();
        var st = u.StationsById().First(s => u.Sectors[s.Sector].Owner == Union && u.StationTypes[s.TypeKey].Government == GovernmentKind.None && !s.IsBuildSite && s.Owner == (ActorId)Union);
        var comms = CommsActions.Default();
        string key = $"stationbuy:{st.Id.Value}";
        Assert.False(comms.Execute(u, key).Success);   // nicht dein Sektor
        u.Sectors[st.Sector].Owner = Me(u);
        Relations.Set(u, (ActorId)Union, u.PlayerActor, -0.5f);
        var refused = comms.Execute(u, key);
        Assert.False(refused.Success);
        Assert.Contains("will nicht", refused.Message);
        Relations.Set(u, (ActorId)Union, u.PlayerActor, 0.5f);
        float price = StationBuy.Price(u, st);
        float treasury = u.Actors[Union].Treasury.Credits, wallet = u.PlayerWallet.Credits;
        var r = comms.Execute(u, key);
        Assert.True(r.Success, r.Message);
        Assert.Equal(u.PlayerActor, st.Owner);
        Assert.Equal(treasury + price, u.Actors[Union].Treasury.Credits, 1);
        Assert.Equal(wallet - price, u.PlayerWallet.Credits, 1);
        Assert.False(comms.Execute(u, key).Success);
        // Speichern/Laden bitgleich
        var v = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    // ───────── I8 ─────────

    /// <summary>test14 Tick 133562: der Lagerdienst warf bei einem Standardangebot ohne Schlüssel (Bot: <c>FirstOrDefault</c> auf eine Struktur) eine Ausnahme.</summary>
    [Fact]
    public void Dienste_OhneSchluessel_KeineAusnahme()
    {
        var u = World();
        var ship = u.Ships[u.PlayerShip];
        var registry = StationServices.Default();
        foreach (var st in u.StationsById().Take(60))
            foreach (var svc in registry.ForStation(u, st))
            {
                var h = UniverseHash.Compute(u);
                var r = svc.Execute(u, st, ship, default);
                Assert.False(r.Success, $"{svc.Key}@{st.Name}");
                Assert.Equal(h, UniverseHash.Compute(u));
            }
    }

    [Fact]
    public void NotSitzZustand_SpeichernLadenBitgleich()
    {
        var u = World();
        Capitulation.Capitulate(u, HqOf(u, Union), u.PlayerActor, u.PlayerActor);
        Assert.NotNull(u.WelleI);
        var v = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        new SimulationRunner().Run(u, 500);
        new SimulationRunner().Run(v, 500);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    // ───────── Nachtrag 4: Sperren gelten auch für KI-Kriegsschiffe ─────────

    [Fact]
    public void KiKriegsschiffe_RespektierenSperren_KeinBefehlHinterSperre()
    {
        foreach (bool rule in new[] { true, false })
        {
            var u = World(r => r.WarshipsRespectLocks = rule);
            Wars.Declare(u, Guild, Union);
            Relations.Set(u, (ActorId)Union, (ActorId)Guild, -0.9f); Relations.Set(u, (ActorId)Guild, (ActorId)Union, -0.9f);   // wie im Krieg (sonst Hauptroute Stufe 3 = Zoll)
            var locked = u.Sectors.Values.Where(s => s.Owner == Union).ToList();
            foreach (var sec in locked) { sec.Access.EntryLevel = 5; sec.Access.Enforced = true; sec.Access.Against = Guild; sec.Access.ExpiresTick = -1; }
            GateAccess.SyncRestricted(u);
            u.TouchAccess();
            var yard = u.StationsById().First(st => u.FactionOf(st) == Guild && st.TypeKey == "shipyard");
            var m = u.ShipModels["bastion"];
            var ship = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Warship, Controller.Ai, (ActorId)Guild, yard, 0f);
            u.AddShip(ship); ship.RecomputeStats(u);
            Assert.Equal(!rule, GateAccess.ProfileOf(u, ship).IsPhysical);
            var target = Wars.PickTarget(u, Guild, ship);
            if (target is not null) { var rt = u.FindRoute(ship.Sector, target.Sector, GateAccess.ProfileOf(u, ship)); _out.WriteLine($"Regel {rule}: {target.Name} in {u.Sectors[target.Sector].Name} von {u.Sectors[ship.Sector].Name}, Route {string.Join(",", rt ?? new())} restricted {u.AccessRestricted} " + string.Join(" ", (rt ?? new()).Select(g => GateAccess.Evaluate(u, u.Gates[g], GateAccess.ProfileOf(u, ship)).Reason))); }
            var lockedIds = locked.Select(s => s.Id).ToHashSet();
            if (rule)
            {
                // gewählt wird nur, was mit dem echten Profil erreichbar ist (Wurmlöcher haben keinen Kontrollpunkt und bleiben offen)
                var prof = GateAccess.ProfileOf(u, ship);
                Assert.True(target is null || target.Sector == ship.Sector || u.FindRoute(ship.Sector, target.Sector, prof) is not null, "Ziel hinter der Sperre gewählt");
                var behind = u.StationsById().First(st => st.Owner == (ActorId)Union && lockedIds.Contains(st.Sector) && u.FindRoute(ship.Sector, st.Sector, prof) is null);
                Assert.NotNull(u.FindRoute(ship.Sector, behind.Sector));   // physisch erreichbar — nur die Sperre hält es auf
                Assert.False(Commands.Give(u, ship, new AssaultCommand(behind.Sector, behind.Id), out _, ignoreCapacity: true));
            }
            else Assert.NotNull(target);
            _out.WriteLine($"Regel {rule}: Ziel {target?.Name ?? "keins"}");
        }
    }
}
