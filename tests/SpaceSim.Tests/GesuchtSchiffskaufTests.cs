using SpaceSim.Core;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Trading;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Fehlerrunde (Prüfer): wer bei der Stationsfraktion gesucht ist (ab <see cref="EconomyRules.TradeRefusalWantedLevel"/>) oder mit ihr im Krieg liegt, bekommt
/// dort auch keine Schiffe — Werft (Sofortkauf, Bauplan, Bauauftrag, Abholung), Schiffshändler, Hangar-Verkauf und Ausrüster verweigern mit derselben Meldung wie der
/// Warenhandel (<see cref="TradeActions.PersonRefusal"/>). Storno eines Bauauftrags bleibt erlaubt (Abwicklung, kein neues Geschäft).
/// </summary>
public class GesuchtSchiffskaufTests
{
    static readonly ShipDealerService Dealer = new();
    static readonly ShipStockService Stock = new();
    static readonly OutfitterService Outfitter = new();
    static readonly HangarService HangarSvc = new();

    static Universe World()
    {
        var u = TestWorlds.DefaultOff();
        new SimulationRunner().Run(u, 100);
        u.Player.Treasury.Credits = 5_000_000f;
        u.Rules.CapitalRichFactor = 0f; u.Rules.CapitalThreat = 0f;
        return u;
    }

    static Ship Docked(Universe u, Station st)
    {
        var s = u.Ships[u.PlayerShip];
        PlayerFleet.Dock(u, s, st);
        return s;
    }

    /// <summary>Macht die Person bei der Fraktion der Station gesucht (genau die Verweigerungsstufe).</summary>
    static string MakeWanted(Universe u, Station st)
    {
        var f = u.FactionOf(st)!.Value;
        float heat = u.Rules.WantedLevels[u.Rules.TradeRefusalWantedLevel - 1] + 0.5f;
        u.Player.Wanted[f] = new WantedRecord { Heat = heat, Fine = 500f, LastCrimeTick = u.Tick, LastCrime = "assault" };
        var why = TradeActions.PlayerRefusal(u, st);
        Assert.NotNull(why);
        Assert.StartsWith("Handel verweigert", why);
        return why!;
    }

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    static Ship OwnShipAt(Universe u, Station st, string model = "pip")
    {
        var m = u.ShipModels[model];
        var s = ShipPurchase.Create(u, u.NewShipId(), model, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, st, 0f);
        u.AddShip(s);
        return s;
    }

    [Fact]
    public void Werft_Gesucht_KeinKauf_KeinAuftrag_KeineAbholung_StornoErlaubt()
    {
        var u = World();
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        var ship = Docked(u, yard);
        string model = ShipDealerService.Models(u, yard).First(m => u.ShipClasses[m.ClassKey].Size == SlotSize.S && ShipPurchase.SellsModel(u, yard, m) && ShipPurchase.Materials(u, m) is not null).Key;
        var needs = ShipPurchase.Materials(u, u.ShipModels[model])!;
        // zwei Aufträge noch sauber: Bausatz fehlt → Auftrag
        foreach (var n in needs) yard.Stock(n.Good).Amount = n.Units + 5f;
        var kit = needs.First(n => u.Goods[n.Good].Key.StartsWith("ship_kit")).Good;
        yard.Stock(kit).Amount = 0f;
        Assert.True(Dealer.Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor($"buy:{model}"), default, 0f)).Success);
        Assert.True(Dealer.Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor($"buy:{model}"), default, 0f)).Success);
        var ready = PlayerShipOrders.Of(u)[0];
        var open = PlayerShipOrders.Of(u)[1];
        ready.ReadyTick = u.Tick;   // fertig (Abholung)
        Assert.Null(PlayerShipOrders.PickupIssue(u, ready, inPerson: true));

        string why = MakeWanted(u, yard);
        float wallet = u.Player.Treasury.Credits, cash = yard.Credits;
        int ships = u.Ships.Count;
        var events = Capture(u);
        // Angebote sichtbar, aber nicht kaufbar, Grund als Hinweis
        var offers = Dealer.Offers(u, yard, ship);
        Assert.NotEmpty(offers);
        Assert.All(offers, o => { Assert.Equal(0f, o.Amount); Assert.Equal(why, o.Note); });
        // Sofortkauf (alle Teile da), Bauauftrag, Abholung: verweigert ohne Zustandsänderung
        yard.Stock(kit).Amount = 50f;
        var buy = Dealer.Execute(u, yard, ship, new ServiceRequest($"buy:{model}", default, 0f));
        Assert.False(buy.Success); Assert.Equal(why, buy.Message);
        yard.Stock(kit).Amount = 0f;
        var order = Dealer.Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor($"buy:{model}"), default, 0f));
        Assert.False(order.Success); Assert.Equal(why, order.Message);
        Assert.Equal(why, PlayerShipOrders.PickupIssue(u, ready, inPerson: true));
        Assert.Equal(why, PlayerShipOrders.PickupIssue(u, ready, inPerson: false));
        var pick = Dealer.Execute(u, yard, ship, new ServiceRequest($"{ShipDealerService.PickupPrefix}{ready.Id}", default, 0f));
        Assert.False(pick.Success); Assert.Equal(why, pick.Message);
        Assert.Equal(wallet, u.Player.Treasury.Credits);
        Assert.Equal(cash, yard.Credits);
        Assert.Equal(ships, u.Ships.Count);
        Assert.Equal(2, PlayerShipOrders.Of(u).Count);
        Assert.Empty(events);
        // Storno bleibt erlaubt: Anzahlung minus Gebühr zurück
        var cancel = Dealer.Execute(u, yard, ship, new ServiceRequest($"{ShipDealerService.CancelPrefix}{open.Id}", default, 0f));
        Assert.True(cancel.Success, cancel.Message);
        Assert.True(u.Player.Treasury.Credits > wallet);
        // Strafe bezahlt → wieder alles möglich
        u.Player.Wanted.Clear();
        Assert.Null(PlayerShipOrders.PickupIssue(u, ready, inPerson: true));
        Assert.Contains(Dealer.Offers(u, yard, ship), o => o.Note != why);
    }

    [Fact]
    public void Haendler_Hangar_Ausruester_Gesucht_Verweigert()
    {
        var u = World();
        var ts = u.StationsById().First(s => s.TypeKey == "trade_station");
        var ship = Docked(u, ts);
        var parked = OwnShipAt(u, ts);
        Assert.Null(Hangar.SellIssue(u, ts, parked));
        Assert.NotEmpty(ShipDealers.StockAt(u, ts.Id));
        string why = MakeWanted(u, ts);
        float wallet = u.Player.Treasury.Credits;
        int ships = u.Ships.Count;
        var events = Capture(u);
        // Schiffshändler
        var item = ShipDealers.StockAt(u, ts.Id).First();
        Assert.Equal(why, ShipDealers.BuyIssue(u, ts, ship, item));
        Assert.All(Stock.Offers(u, ts, ship), o => { Assert.Equal(0f, o.Amount); Assert.Equal(why, o.Note); });
        var r = Stock.Execute(u, ts, ship, new ServiceRequest($"{ShipStockService.Prefix}{item.Id}", default, 0f));
        Assert.False(r.Success); Assert.Equal(why, r.Message);
        // Hangar-Verkauf
        Assert.Equal(why, Hangar.SellIssue(u, ts, parked));
        var sell = HangarSvc.Execute(u, ts, ship, new ServiceRequest($"{HangarService.SellShip}:{parked.Id.Value}", default, 0f));
        Assert.False(sell.Success); Assert.Equal(why, sell.Message);
        Assert.Contains(HangarSvc.Offers(u, ts, ship), o => o.Key == $"{HangarService.SellShip}:{parked.Id.Value}" && o.Amount == 0f && o.Note == why);
        // Ausrüster (falls die Handelsstation einen hat; sonst an der Werft)
        var outSt = u.StationsById().First(s => u.StationTypes[s.TypeKey].Services.Contains(OutfitterService.ServiceKey) && u.FactionOf(s) == u.FactionOf(ts));
        if (outSt.Id != ts.Id) { Docked(u, outSt); }
        var outOffers = Outfitter.Offers(u, outSt, ship);
        Assert.NotEmpty(outOffers);
        Assert.All(outOffers, o => Assert.Equal(0f, o.Amount));
        var fit = Outfitter.Execute(u, outSt, ship, new ServiceRequest(outOffers[0].Key, default, 0f));
        Assert.False(fit.Success); Assert.Equal(why, fit.Message);
        Assert.Equal(wallet, u.Player.Treasury.Credits);
        Assert.Equal(ships, u.Ships.Count);
        Assert.DoesNotContain(events, e => e is ServicePerformed or ShipPurchased or ShipRefitted);
    }

    [Fact]
    public void Krieg_MitDerStationsfraktion_VerweigertSchiffskaufWieHandel()
    {
        var u = World();
        var ts = u.StationsById().First(s => s.TypeKey == "trade_station");
        var ship = Docked(u, ts);
        Assert.Null(TradeActions.PersonRefusal(u, ship, ts));
        var f = u.FactionOf(ts)!.Value;
        Wars.Declare(u, u.PlayerFaction!.Value, f);
        var why = TradeActions.PersonRefusal(u, ship, ts);
        Assert.NotNull(why);
        Assert.Equal(TradeActions.Refusal(u, ship, ts), why);
        Assert.Equal(why, ShipDealers.BuyIssue(u, ts, ship, ShipDealers.StockAt(u, ts.Id).First()));
    }

    [Fact]
    public void KiSchiffe_NieVerweigert()
    {
        var u = World();
        var ts = u.StationsById().First(s => s.TypeKey == "trade_station");
        MakeWanted(u, ts);
        var npc = u.Ships.Values.First(s => s.IsEconomyAi);
        Assert.Null(TradeActions.PersonRefusal(u, npc, ts));
        Assert.Null(TradeActions.Refusal(u, npc, ts));
    }
}
