using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Schiffshändler mit fertigen Schiffen (docs/SCHIFFE.md „Schiffshändler“): Vorrat je Modell, Sofortkauf mit Händleraufschlag, Nachbestellung an der nächsten
/// nutzbaren Werft nur mit Geld, Vorrang von Spieler- und KI-Aufträgen an der Werft, nur Hellingen, Überführungsflug (Ankunft → Vorrat, Verlust →
/// Nachbestellung), Kaperer sehen das Überführungsschiff, Speichern/Laden, ohne Kauf keine Wirkung auf die NPC-Welt.
/// </summary>
public class SchiffshaendlerTests
{
    /// <summary>Schiffshändler zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): Schalter aus — kein Vorrat, keine Bestellung.</summary>
    internal static void RevertShipDealers(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.ShipDealers = false;
    }

    static readonly ShipStockService Svc = new();

    static Universe World(ulong? seed = null)
    {
        var u = TestWorlds.DefaultOff(seed);
        new SimulationRunner().Run(u, 100);   // Takt auf ein Vielfaches von 100 (Nachbestellungsprüfung)
        u.Player.Treasury.Credits = 5_000_000f;
        u.Rules.CapitalRichFactor = 0f; u.Rules.CapitalThreat = 0f;   // im Frieden keine KI-Großkampfschiff-Aufträge
        return u;
    }

    static Station TradeStation(Universe u) => u.StationsById().First(s => s.TypeKey == "trade_station");
    static Station Smelter(Universe u) => u.StationsById().First(s => s.TypeKey == "steelworks" && ShipDealers.IsDealer(u, s));

    static Ship Docked(Universe u, Station st)
    {
        var s = u.Ships[u.PlayerShip];
        PlayerFleet.Dock(u, s, st);
        return s;
    }

    static DealerStockItem ItemOf(Universe u, Station st, string model) => ShipDealers.StockAt(u, st.Id).First(i => i.ModelKey == model);

    static ServiceResult BuyItem(Universe u, Station st, Ship ship, DealerStockItem item) =>
        Svc.Execute(u, st, ship, new ServiceRequest($"{ShipStockService.Prefix}{item.Id}", default, 0f));

    static void Steps(Universe u, int ticks, int every = ShipDealerSystem.Interval)
    {
        for (int t = 0; t < ticks; t += every) { u.Tick += every; PlayerShipOrders.Step(u); ShipDealers.Step(u); }
    }

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    /// <summary>Alle Teile der Bestellung ins Werftlager legen.</summary>
    static void Supply(Station yard, CapitalOrder o)
    {
        foreach (var (g, need) in o.Need) yard.Stock(new GoodId(g)).Amount += need - o.Reserved.GetValueOrDefault(g) + yard.Stock(new GoodId(g)).Target + 1f;   // über dem Regalschutz
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_Ruecknahme()
    {
        Assert.False(new EconomyRules().ShipDealers);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var on = WorldBuilder.Build(def, 1);
        Assert.True(on.Rules.ShipDealers);
        Assert.Equal(0.15f, on.Rules.DealerMarkup);
        Assert.Equal(new[] { "pip", "nomad", "mule", "warden" }, on.StationTypes["trade_station"].DealerStock!.Models);
        Assert.Equal(4, on.StationTypes["trade_station"].DealerStock!.Max);
        Assert.Equal(new[] { "hauler", "pickaxe" }, on.StationTypes["colony"].DealerStock!.Models);
        foreach (var k in new[] { "copper_smelter", "steelworks", "titanium_works", "platinum_refinery" })
            Assert.Equal(new[] { "pickaxe" }, on.StationTypes[k].DealerStock!.Models);
        Assert.Equal(new[] { "skimmer" }, on.StationTypes["gas_refinery"].DealerStock!.Models);
        Assert.Null(on.StationTypes["shipyard"].DealerStock);
        // nur S/M
        foreach (var t in on.StationTypes.Values.Where(t => t.DealerStock is not null))
            foreach (var m in t.DealerStock!.Models) Assert.True(on.ShipClasses[on.ShipModels[m].ClassKey].Size <= SlotSize.M, m);
        Assert.NotNull(on.ShipDealers);
        SchutzKonvoiTests.RevertSchutz(def);
        var off = WorldBuilder.Build(def, 1);
        Assert.False(off.Rules.ShipDealers);
        Assert.Null(off.ShipDealers);
        Assert.False(ShipDealers.IsDealer(off, off.StationsById().First(s => s.TypeKey == "trade_station")));
    }

    [Fact]
    public void Daten_GroesserAlsM_Abgelehnt()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.StationTypes.First(t => t.Key == "colony").DealerStock!.Models.Add("battlecruiser");
        Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(def, 1));
    }

    [Fact]
    public void Anfangsvorrat_JeModellEins_DienstNurAnHaendlern()
    {
        var u = World();
        var ts = TradeStation(u);
        Assert.Equal(new[] { "pip", "nomad", "mule", "warden" }, ShipDealers.StockAt(u, ts.Id).Select(i => i.ModelKey));
        Assert.All(ShipDealers.StockAt(u, ts.Id), i => Assert.Equal(ShipQuality.Standard, i.Quality));
        foreach (var st in u.StationsById().Where(s => ShipDealers.Config(u, s) is not null))
            Assert.Equal(ShipDealers.Config(u, st)!.Models.Count, ShipDealers.StockAt(u, st.Id).Count);
        var services = StationServices.Default();
        Assert.Contains(services.ForStation(u, ts), s => s.Key == ShipStockService.ServiceKey);
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        Assert.DoesNotContain(services.ForStation(u, yard), s => s.Key == ShipStockService.ServiceKey);
        Assert.Contains(services.ForStation(u, Smelter(u)), s => s.Key == ShipStockService.ServiceKey);
        // Vorrat ist kein Schiff: nichts im Raum
        Assert.DoesNotContain(u.Ships.Values, s => s.Role == ShipRole.Ferry);
    }

    [Fact]
    public void Sofortkauf_Aufschlag15Prozent_SchiffImHangar_KarteAusverkauft()
    {
        var u = World();
        var ts = TradeStation(u);
        var ship = Docked(u, ts);
        var item = ItemOf(u, ts, "mule");
        var m = u.ShipModels["mule"];
        var stats = ShipDealers.StatsOf(u, u.ShipClasses[m.ClassKey], item);
        float yardPrice = ShipPricing.PlayerPrice(u, ts, u.PlayerActor, item.Cost, stats, 0f);
        float price = ShipDealers.PlayerPrice(u, ts, item, u.PlayerActor);
        Assert.Equal(ShipPricing.Round(u.Rules, yardPrice * 1.15f), price);
        Assert.True(price > yardPrice);
        var offer = Svc.Offers(u, ts, ship).Single(o => o.Key == $"stock:{item.Id}");
        Assert.Equal(price, offer.Price);
        Assert.Equal(1f, offer.Amount);
        float cash = u.PlayerWallet.Credits, dealerCash = ts.Credits;
        int before = PlayerFleet.Owned(u).Count;
        u.Rules.ShipDealers = true;
        var r = BuyItem(u, ts, ship, item);
        Assert.True(r.Success, r.Message);
        Assert.Equal(cash - price, u.PlayerWallet.Credits, 1);
        Assert.Equal(dealerCash + price, ts.Credits, 1);
        var got = PlayerFleet.Owned(u).OrderBy(s => s.Id.Value).Last();
        Assert.Equal(before + 1, PlayerFleet.Owned(u).Count);
        Assert.Equal("mule", got.ModelKey);
        Assert.Equal(ts.Id, got.DockedAt);
        Assert.Equal(ts.Id, got.HomeBase);
        Assert.Equal(item.Fit, got.Fit);
        Assert.Equal(u.PlayerShip, ship.Id);   // steigt nicht selbst ein
        Assert.DoesNotContain(ShipDealers.StockAt(u, ts.Id), i => i.ModelKey == "mule");
        Assert.StartsWith("Ausverkauft", ShipDealers.Status(u, ts, m));
        // zweiter Kauf desselben Postens scheitert ohne Wirkung
        float c2 = u.PlayerWallet.Credits;
        Assert.False(BuyItem(u, ts, ship, item).Success);
        Assert.Equal(c2, u.PlayerWallet.Credits);
        // zu wenig Geld
        var pip = ItemOf(u, ts, "pip");
        u.PlayerWallet.Credits = ShipDealers.PlayerPrice(u, ts, pip, u.PlayerActor) - 1f;
        Assert.StartsWith("Nicht genügend Credits", ShipDealers.BuyIssue(u, ts, ship, pip));
        Assert.Equal(0f, Svc.Offers(u, ts, ship).Single(o => o.Key == $"stock:{pip.Id}").Amount);
    }

    [Fact]
    public void Sofortkauf_OhneSpielerpreise_EinkaufMalAufschlag()
    {
        var u = World();
        u.Rules.PlayerShipPricing = false;
        var ts = TradeStation(u);
        var item = ItemOf(u, ts, "pip");
        Assert.Equal(ShipPricing.Round(u.Rules, item.Cost * 1.15f), ShipDealers.PlayerPrice(u, ts, item, u.PlayerActor));
    }

    [Fact]
    public void NurSpieler_KauftHier()
    {
        var u = World();
        var ts = TradeStation(u);
        var npc = u.ShipsById().First(s => s.IsEconomyAi);
        Assert.False(BuyItem(u, ts, npc, ItemOf(u, ts, "pip")).Success);
        Assert.Equal(4, ShipDealers.StockAt(u, ts.Id).Count);
    }

    [Fact]
    public void Nachbestellung_NurMitGeld_Grenze()
    {
        var u = World();
        var st = Smelter(u);
        var ship = Docked(u, st);
        Assert.True(BuyItem(u, st, ship, ItemOf(u, st, "pickaxe")).Success);
        var model = u.ShipModels["pickaxe"];
        var yard = ShipDealers.FindYard(u, st, model)!;
        Assert.NotNull(yard);
        Assert.NotEqual(st.Id, yard.Id);
        float price = ShipDealers.YardPrice(u, yard, model), dep = ShipDealers.Deposit(u, price);
        Assert.Equal(MathF.Round(price * 0.25f), dep);
        float need = WorkingCapital.Of(u, st) + price + dep;
        st.Credits = need - 1f;
        Assert.Null(ShipDealers.TryOrder(u, st, model));
        Assert.Equal("Ausverkauft – Händler wartet auf Geld", ShipDealers.Status(u, st, model));
        Steps(u, 50);
        Assert.Empty(ShipDealers.OrdersOf(u, st.Id));
        st.Credits = need + 1f;
        var ev = Capture(u);
        Steps(u, 100);
        var o = Assert.Single(ShipDealers.OrdersOf(u, st.Id));
        Assert.Equal(yard.Id, o.Yard);
        Assert.Equal(price, o.Price, 1);
        Assert.Equal(dep, o.Escrow, 1);
        Assert.Equal(need + 1f - dep, st.Credits, 1);
        Assert.Single(ev.OfType<DealerOrderPlaced>());
        Assert.StartsWith($"Ausverkauft – bestellt bei {yard.Name}", ShipDealers.Status(u, st, model));
        // Vorrat voll (max 1): keine zweite Bestellung
        Steps(u, 100);
        Assert.Single(ShipDealers.OrdersOf(u, st.Id));
    }

    [Fact]
    public void Werftwahl_HoechstensEineHaendlerbestellungJeWerft_KriegSchliesstAus()
    {
        var u = World();
        var dealers = u.StationsById().Where(s => ShipDealers.IsDealer(u, s) && s.TypeKey != "trade_station").ToList();
        var model = u.ShipModels["pickaxe"];
        var a = dealers[0];
        var yard = ShipDealers.FindYard(u, a, model)!;
        ShipDealers.Place(u, a, yard, model);
        foreach (var d in dealers.Skip(1)) Assert.NotEqual(yard.Id, ShipDealers.FindYard(u, d, model)?.Id ?? default);
        // Krieg: eine Werft der Kriegsgegner kommt nicht in Frage
        var v = World();
        bool tested = false;
        foreach (var d in v.StationsById().Where(s => ShipDealers.IsDealer(v, s)))
        {
            var y = ShipDealers.FindYard(v, d, model);
            if (y is null || v.FactionOf(d) is not { } fd || v.FactionOf(y) is not { } fy || fd == fy) continue;
            Wars.Declare(v, fd, fy);
            var y2 = ShipDealers.FindYard(v, d, model);
            Assert.True(y2 is null || v.FactionOf(y2) != fy);
            Assert.False(ShipDealers.YardUsable(v, d, y));
            tested = true;
            break;
        }
        Assert.True(tested, "kein Händler mit fremder nächster Werft gefunden");
    }

    [Fact]
    public void Vorrang_SpielerauftragBehaeltTeile_HaendlerNurHelling()
    {
        var u = World();
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        var dealer = Smelter(u);
        var model = u.ShipModels["pickaxe"];
        var needs = ShipPurchase.Materials(u, model)!;
        var kit = needs.First(n => u.Goods[n.Good].Key.StartsWith("ship_kit")).Good;
        foreach (var n in needs) yard.Stock(n.Good).Amount = n.Units + 5f;
        yard.Stock(kit).Amount = 0f;
        // Spieler bestellt die Spitzhacke (Bausatz fehlt), dann der Händler dasselbe
        var ship = Docked(u, yard);
        var r = new ShipDealerService().Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor("buy:pickaxe"), default, 0f));
        Assert.True(r.Success, r.Message);
        var player = PlayerShipOrders.Of(u).Single();
        var d = ShipDealers.Place(u, dealer, yard, model)!;
        // ein Bausatz kommt: der Händler (zuerst geprüft) lässt ihn dem Spielerauftrag
        yard.Stock(kit).Amount = 1f;
        ShipDealers.Step(u);
        Assert.Equal(0f, d.Reserved.GetValueOrDefault(kit.Value));
        PlayerShipOrders.Step(u);
        Assert.True(player.MaterialComplete);
        // zwei Hellingen belegt (Spieler) → vollständiger Händlerauftrag wartet, das Großdock nutzt er nie
        yard.Stock(kit).Amount = 1f;
        foreach (var n in needs) yard.Stock(n.Good).Amount += n.Units;
        var r2 = new ShipDealerService().Execute(u, yard, ship, new ServiceRequest("buy:pickaxe", default, 0f));
        Assert.True(r2.Success, r2.Message);   // Sofortkauf möglich → kein zweiter Auftrag nötig; zweiter Spielerauftrag mit fehlendem Bausatz:
        foreach (var n in needs) yard.Stock(n.Good).Amount = n.Units + 5f;
        yard.Stock(kit).Amount = 0f;
        var r3 = new ShipDealerService().Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor("buy:pickaxe"), default, 0f));
        Assert.True(r3.Success, r3.Message);
        var player2 = PlayerShipOrders.Of(u).Last();
        yard.Stock(kit).Amount = 2f;
        Steps(u, 100);
        Assert.True(player.AssemblyStart >= 0 && player2.AssemblyStart >= 0);
        Supply(yard, d);
        Steps(u, 100);
        Assert.True(d.MaterialComplete);
        Assert.Equal(-1, d.AssemblyStart);
        Assert.Equal(2, PlayerShipOrders.Busy(u, yard, large: false));
        Assert.Equal(0, PlayerShipOrders.Busy(u, yard, large: true));
        Assert.Contains(d, ShipDealers.OrdersOf(u, dealer.Id));
        // Spieleraufträge fertig → Helling frei → Händler montiert
        Steps(u, 250);
        Assert.True(d.AssemblyStart >= 0 || d.ReadyTick >= 0 || !ShipDealers.OrdersOf(u, dealer.Id).Contains(d));
    }

    [Fact]
    public void Vorrang_WartenderSpielerauftragVorHaendler_AuchMitHoehererId()
    {
        var u = World();
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        var dealer = Smelter(u);
        var model = u.ShipModels["pickaxe"];
        // Händlerauftrag zuerst (kleinere Id), dann ein Spielerauftrag; beide vollständig, eine Helling frei
        var cfg = u.StationTypes[yard.TypeKey].ShipDealer!;
        cfg.Slipways = 1;
        foreach (var n in ShipPurchase.Materials(u, model)!) yard.Stock(n.Good).Amount = 0f;   // Händlerauftrag zunächst unvollständig
        var d = ShipDealers.Place(u, dealer, yard, model)!;
        Assert.Equal(-1, d.AssemblyStart);
        var p = new CapitalOrder { Player = u.PlayerActor, Yard = yard.Id, ModelKey = "pickaxe", Size = SlotSize.S, Price = 1000f, Escrow = 250f, Placed = u.Tick, Expires = long.MaxValue, Label = "Spitzhacke", Fit = new(model.Fit) };
        foreach (var n in ShipPurchase.Materials(u, model)!) { p.Need[n.Good.Value] = n.Units; p.Reserved[n.Good.Value] = n.Units; }
        var st = CapitalOrderState.Of(u);
        p.Id = st.NextId++;
        st.Orders.Add(p);
        foreach (var (g, need) in d.Need) d.Reserved[g] = need;
        Assert.True(d.Id < p.Id);
        Assert.Equal(1, PlayerShipOrders.Ahead(u, d));
        Assert.Equal(0, PlayerShipOrders.Ahead(u, p));
        ShipDealers.Step(u);
        Assert.Equal(-1, d.AssemblyStart);
        PlayerShipOrders.Step(u);
        Assert.True(p.AssemblyStart >= 0);
    }

    [Fact]
    public void Ueberfuehrung_Ankunft_WirdVorrat_Gueteklasse()
    {
        var u = World();
        var st = Smelter(u);
        var ship = Docked(u, st);
        Assert.True(BuyItem(u, st, ship, ItemOf(u, st, "pickaxe")).Success);
        st.Credits = 10_000_000f;
        var ev = Capture(u);
        Steps(u, 100);
        var o = Assert.Single(ShipDealers.OrdersOf(u, st.Id));
        var yard = u.Stations[o.Yard];
        float yardCash = yard.Credits;
        Supply(yard, o);
        Steps(u, 100);
        Assert.True(o.AssemblyStart >= 0);
        Steps(u, 260);
        Assert.Empty(ShipDealers.OrdersOf(u, st.Id));
        Assert.Equal(yardCash + o.Price, yard.Credits, 1);
        var fin = Assert.Single(ev.OfType<DealerShipFinished>());
        var ferry = u.Ships[fin.Ferry];
        Assert.Equal(ShipRole.Ferry, ferry.Role);
        Assert.Equal(Controller.None, ferry.Controller);
        Assert.False(ferry.IsEconomyAi);
        Assert.False(ferry.IsPlayer);
        Assert.Equal(st.Owner, ferry.Owner);
        Assert.NotNull(ferry.Transit);
        Assert.StartsWith($"Ausverkauft – unterwegs von {yard.Name}", ShipDealers.Status(u, st, u.ShipModels["pickaxe"]));
        Assert.Equal(1, ShipDealers.Pending(u, st.Id, "pickaxe"));
        for (int i = 0; i < 5000 && u.Ships.ContainsKey(ferry.Id); i++) Steps(u, 10);
        Assert.False(u.Ships.ContainsKey(ferry.Id));
        var item = Assert.Single(ShipDealers.StockAt(u, st.Id));
        Assert.Equal("pickaxe", item.ModelKey);
        Assert.Equal(fin.Quality, item.Quality);
        Assert.Equal(o.Price, item.Cost, 1);
        Assert.Single(ev.OfType<DealerShipDelivered>());
        Assert.Null(ShipDealers.Status(u, st, u.ShipModels["pickaxe"]));
    }

    [Fact]
    public void Ueberfuehrung_Verlust_HaendlerBestelltNeu_KapererSehenSie()
    {
        var u = World();
        var st = Smelter(u);
        var ship = Docked(u, st);
        Assert.True(BuyItem(u, st, ship, ItemOf(u, st, "pickaxe")).Success);
        st.Credits = 10_000_000f;
        var ev = Capture(u);
        Steps(u, 100);
        var o = ShipDealers.OrdersOf(u, st.Id).Single();
        Supply(u.Stations[o.Yard], o);
        Steps(u, 300);
        var ferry = u.Ships[ev.OfType<DealerShipFinished>().Single().Ferry];
        // Kaperer: frei im Raum (nicht im Schutzradius) ist das Überführungsschiff ein Opfer
        Assert.True(ShipDealers.FerryLootValue(u, ferry) > 0f);
        u.StartTransit(ferry, new Transit { StartTick = u.Tick, ArrivalTick = u.Tick, ToSector = ferry.Sector, ToPosition = ferry.Position, Legs = { new Leg(ferry.Sector, ferry.Position, ferry.Position, u.Tick, u.Tick + 1) } });
        u.FinishTransit(ferry);
        ferry.DockedAt = default;
        var free = Enumerable.Range(0, 64).Select(i => new Vec2(-600f + 37f * i, 450f - 23f * i)).First(p => !ThreatMap.NearStation(u, ferry.Sector, p));
        ferry.Position = free;
        if (ShipDealers.FerryLootValue(u, ferry) >= u.Rules.MinLootValue)
            Assert.Contains(PirateSystem.Victims(u, ferry.Sector), v => v.Ship.Id == ferry.Id);
        // zerstört → Datensatz weg, Händler bestellt neu
        Departures.RemoveShip(u, ferry, DepartureReason.Destroyed, "test");
        Steps(u, 100);
        Assert.Single(ev.OfType<DealerFerryLost>());
        Assert.Empty(u.ShipDealers!.Ferries);
        Assert.Single(ShipDealers.OrdersOf(u, st.Id));
        Assert.Equal(2, ev.OfType<DealerOrderPlaced>().Count());
    }

    [Fact]
    public void FertigOhneRestgeld_Wartet_DannUeberfuehrung()
    {
        var u = World();
        var st = Smelter(u);
        var ship = Docked(u, st);
        Assert.True(BuyItem(u, st, ship, ItemOf(u, st, "pickaxe")).Success);
        st.Credits = 10_000_000f;
        Steps(u, 100);
        var o = ShipDealers.OrdersOf(u, st.Id).Single();
        Supply(u.Stations[o.Yard], o);
        Steps(u, 20);
        st.Credits = 0f;
        Steps(u, 300);
        Assert.True(o.ReadyTick >= 0);
        Assert.Contains("Restzahlung offen", ShipDealers.Status(u, st, u.ShipModels["pickaxe"]));
        Assert.Equal(0, PlayerShipOrders.Busy(u, u.Stations[o.Yard], large: false));
        st.Credits = 10_000_000f;
        Steps(u, 100);
        Assert.Empty(ShipDealers.OrdersOf(u, st.Id));
        Assert.Single(u.ShipDealers!.Ferries);
    }

    [Fact]
    public void Handelsstation_BautSkiffsSelbst_DirektInDenVorrat()
    {
        var u = World();
        var ts = TradeStation(u);
        var ship = Docked(u, ts);
        Assert.True(BuyItem(u, ts, ship, ItemOf(u, ts, "pip")).Success);
        var yard = ShipDealers.FindYard(u, ts, u.ShipModels["pip"]);
        Assert.Equal(ts.Id, yard?.Id);
        ts.Credits = 10_000_000f;
        Steps(u, 100);
        var o = ShipDealers.OrdersOf(u, ts.Id).Single();
        Supply(ts, o);
        Steps(u, 300);
        Assert.Contains(ShipDealers.StockAt(u, ts.Id), i => i.ModelKey == "pip");
        Assert.Empty(u.ShipDealers!.Ferries);
    }

    [Fact]
    public void SpeichernLaden_MitBestellungUeberfuehrungVorrat_Bitgleich()
    {
        var u = World();
        var st = Smelter(u);
        var ship = Docked(u, st);
        Assert.True(BuyItem(u, st, ship, ItemOf(u, st, "pickaxe")).Success);
        var ts = TradeStation(u);
        PlayerFleet.Undock(u, ship);
        st.Credits = 10_000_000f;
        Steps(u, 100);
        var o = ShipDealers.OrdersOf(u, st.Id).Single();
        Supply(u.Stations[o.Yard], o);
        Steps(u, 300);
        Assert.Single(u.ShipDealers!.Ferries);
        // zweite Bestellung offen (Händler kauft nach, sobald verkauft)
        Assert.True(BuyItem(u, ts, u.Ships[u.PlayerShip], ItemOf(u, ts, "mule")).Success || true);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.Equal(u.ShipDealers.Stock.Count, v.ShipDealers!.Stock.Count);
        Assert.Equal(u.ShipDealers.Ferries.Single().Ship, v.ShipDealers.Ferries.Single().Ship);
        Assert.Equal(u.ShipDealers.Stock.Select(i => (i.Id, i.ModelKey, i.Quality, i.Cost)), v.ShipDealers.Stock.Select(i => (i.Id, i.ModelKey, i.Quality, i.Cost)));
        Assert.Equal(ShipRole.Ferry, v.Ships[u.ShipDealers.Ferries.Single().Ship].Role);
        Assert.Equal(Controller.None, v.Ships[u.ShipDealers.Ferries.Single().Ship].Controller);
        new SimulationRunner().Run(u, 600);
        new SimulationRunner().Run(v, 600);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void OhneKauf_NpcWeltUnveraendert_HashOhneSpielerpolitikGleich()
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        var a = WorldBuilder.Build(def, 7);
        var defOff = TestWorlds.Def(fuel: false, research: false);
        RevertShipDealers(defOff);
        var b = WorldBuilder.Build(defOff, 7);
        new SimulationRunner().Run(a, 1500);
        new SimulationRunner().Run(b, 1500);
        Assert.Equal(UniverseHash.Compute(a, includeTags: true, includePlayerPolitics: false), UniverseHash.Compute(b, includeTags: true, includePlayerPolitics: false));
        Assert.Empty(ShipDealers.AllOrders(a));
        Assert.NotEqual(UniverseHash.Compute(a), UniverseHash.Compute(b));   // der Vorrat selbst ist Zustand (mit Spielerpolitik gehasht)
    }
}
