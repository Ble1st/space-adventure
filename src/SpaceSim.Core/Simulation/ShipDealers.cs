using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>Ein fertiges Schiff im Vorrat eines Händlers (leichter Datensatz: nicht simuliert, kein Unterhalt, nicht im Raum sichtbar).</summary>
public sealed class DealerStockItem
{
    public int Id;
    public StationId Dealer;
    public string ModelKey = "";
    /// <summary>An der Werft gewürfelte Güteklasse (Anfangsvorrat: Standard).</summary>
    public ShipQuality Quality;
    public List<ClassSlot> Slots = new();
    public List<string?> Fit = new();
    /// <summary>Einkaufspreis des Händlers (Werftpreis bei der Bestellung; Anfangsvorrat: Materialwert zu Basispreisen).</summary>
    public float Cost;
    public long Since;
}

/// <summary>Ein Überführungsflug: echtes Schiff (Rolle <see cref="ShipRole.Ferry"/>, Steuerer <see cref="Controller.None"/>) von der Werft zum Händler.</summary>
public sealed class DealerFerry
{
    public ShipId Ship;
    public StationId Dealer;
    public StationId Yard;
    public string ModelKey = "";
    public float Cost;
}

/// <summary>Zustand der Schiffshändler (null auf <see cref="Universe.ShipDealers"/> = Regel nie benutzt).</summary>
public sealed class ShipDealerState
{
    public List<DealerStockItem> Stock = new();
    public List<DealerFerry> Ferries = new();
    public int NextId = 1;

    public static ShipDealerState Of(Universe u) => u.ShipDealers ??= new ShipDealerState();
}

/// <summary>Schiffshändler: Bestellung an einer Werft (Händler, Werft, Modell, Werftpreis, Anzahlung).</summary>
public sealed record DealerOrderPlaced(StationId Dealer, StationId Yard, string Model, float Price, float Deposit) : SimEvent;
/// <summary>Schiffshändler: Bestellung fertig und bezahlt — das Schiff wird überführt (<paramref name="Ferry"/>) oder liegt schon beim Händler (Werft = Händler).</summary>
public sealed record DealerShipFinished(StationId Dealer, StationId Yard, ShipId Ferry, string Model, ShipQuality Quality) : SimEvent;
/// <summary>Schiffshändler: ein Schiff ist im Vorrat angekommen.</summary>
public sealed record DealerShipDelivered(StationId Dealer, string Model, ShipQuality Quality) : SimEvent;
/// <summary>Schiffshändler: Überführungsschiff verloren (zerstört) — der Händler bestellt neu, sobald das Geld reicht.</summary>
public sealed record DealerFerryLost(StationId Dealer, ShipId Ship, string Model) : SimEvent;
/// <summary>Schiffshändler: Bestellung ohne Schiff beendet (Werft/Händler verloren); Anzahlung <paramref name="Refund"/> zurück an den Händler.</summary>
public sealed record DealerOrderEnded(StationId Dealer, StationId Yard, string Model, string Reason, float Refund) : SimEvent;
/// <summary>Schiffshändler: der Spieler hat ein Vorratsschiff gekauft.</summary>
public sealed record DealerShipSold(StationId Dealer, ShipId Ship, string Model, ShipQuality Quality, float Price) : SimEvent;

/// <summary>
/// Schiffshändler mit fertigen Schiffen (docs/SCHIFFE.md „Schiffshändler“, Regel <see cref="EconomyRules.ShipDealers"/>). Stationen, deren Typ
/// <see cref="StationType.DealerStock"/> trägt und die keiner Spielerfraktion gehören, halten je gelistetem Modell ein fertiges Schiff vorrätig (höchstens
/// <see cref="DealerStockConfig.Max"/> zusammen, fertig + bestellt + unterwegs). Nur der Spieler kauft hier (sofort, Werftpreis des Spielers +
/// <see cref="EconomyRules.DealerMarkup"/>), die KI kauft weiter an den Werften.
/// <list type="bullet">
/// <item>Nachbestellung: fehlt ein Modell, bestellt der Händler es an der nächsten erreichbaren Werft seiner oder einer befreundeten Fraktion
/// (<see cref="CapitalOrders.YardUsable"/>), die das Modell baut und eine Helling hat, höchstens eine Händlerbestellung je Werft. Gleiche Mechanik wie der
/// Bauauftrag des Spielers (<see cref="CapitalOrder"/> mit <see cref="CapitalOrder.Dealer"/>): Anzahlung, Reservierung, gehobene Regalziele, Montage je
/// Klassengröße. Nur mit Geld: Kasse − Anzahlung ≥ Betriebskapital + <see cref="EconomyRules.DealerCashReserveShare"/> × Werftpreis.</item>
/// <item>Vorrang an der Werft: Händlerbestellungen kommen nach Spieler- und KI-Aufträgen — sie reservieren keine Ware, die ein vorrangiger Auftrag dort
/// noch braucht, und montieren erst, wenn kein vorrangiger vollständiger Auftrag auf die Helling wartet (<see cref="PlayerShipOrders.Ahead"/>).</item>
/// <item>Fertig: Restzahlung (wartet, bis die Kasse sie trägt), Güteklasse wird an der Werft gewürfelt (gleiche Regel wie beim Kauf), dann fliegt das
/// Schiff als echtes Überführungsschiff zum Händler (kann überfallen werden; geht es verloren, bestellt der Händler neu) und wird bei Ankunft Vorrat.</item>
/// </list>
/// Keine Zufallszahl außer dem Gütewurf, feste Reihenfolge (Ids).
/// </summary>
public static class ShipDealers
{
    /// <summary>Abstand der Nachbestellungsprüfung (Ticks; Überführungen und Bestellungen laufen jeden Systemtakt).</summary>
    public const int PlaceEvery = 100;

    /// <summary>Vorratsdaten des Stationstyps (null = kein Händler oder Regel aus).</summary>
    public static DealerStockConfig? Config(Universe u, Station st) =>
        u.Rules.ShipDealers && u.StationTypes.TryGetValue(st.TypeKey, out var t) ? t.DealerStock : null;

    /// <summary>Ist diese Station ein Schiffshändler (Regel, Typdaten, fertig, nicht in Spielerbesitz)?</summary>
    public static bool IsDealer(Universe u, Station st) =>
        Config(u, st) is not null && !st.IsBuildSite && st.Owner != u.PlayerActor && !(u.FactionOf(st) is { } f && u.IsPlayerFaction(f));

    /// <summary>Vorratsmodelle des Händlers, die es in diesem Universum gibt (Listenreihenfolge).</summary>
    public static IReadOnlyList<ShipModel> Models(Universe u, Station st) =>
        Config(u, st) is { } c ? c.Models.Where(u.ShipModels.ContainsKey).Select(k => u.ShipModels[k]).ToList() : Array.Empty<ShipModel>();

    /// <summary>Materialwert eines Modells zu Basispreisen (Einkaufspreis des Anfangsvorrats).</summary>
    public static float BaseCost(Universe u, ShipModel model) =>
        ShipPurchase.Materials(u, model) is { } needs ? needs.Sum(n => n.Units * u.Goods[n.Good].BasePrice) : 0f;

    /// <summary>
    /// Anfangsvorrat beim Weltbau: jeder Händler bekommt je Modell (Listenreihenfolge, bis zur Obergrenze) ein Schiff in Standard-Güteklasse. Keine Zufallszahl.
    /// Regel aus = nichts.
    /// </summary>
    public static void Seed(Universe u)
    {
        if (!u.Rules.ShipDealers) return;
        foreach (var st in u.StationsById())
        {
            if (!IsDealer(u, st) || Config(u, st) is not { } cfg) continue;
            int n = 0;
            foreach (var model in Models(u, st))
            {
                if (n >= cfg.Max || !u.ShipClasses.TryGetValue(model.ClassKey, out var cls)) break;
                // abweichende Ausrüstung des Vorratsschiffs (Anfangsvorrat ohne Material wie bei den Gründerschiffen); Kosten nach dem tatsächlichen Fit
                var fit = ShipVariants.ForSpawn(u, cls, model.Fit);
                AddStock(u, st.Id, model.Key, ShipQuality.Standard, cls.Slots, fit, ShipPurchase.Materials(u, cls, fit) is { } fn ? fn.Sum(x => x.Units * u.Goods[x.Good].BasePrice) : BaseCost(u, model));
                n++;
            }
        }
    }

    static DealerStockItem AddStock(Universe u, StationId dealer, string model, ShipQuality q, IReadOnlyList<ClassSlot> slots, IReadOnlyList<string?> fit, float cost)
    {
        var state = ShipDealerState.Of(u);
        var item = new DealerStockItem
        {
            Id = state.NextId++, Dealer = dealer, ModelKey = model, Quality = q, Cost = cost, Since = u.Tick, Fit = new List<string?>(fit),
            Slots = slots.Select(s => new ClassSlot { Type = s.Type, Size = s.Size, Facing = s.Facing, Arc = s.Arc }).ToList(),
        };
        state.Stock.Add(item);
        return item;
    }

    // ── Abfragen (rein) ──

    /// <summary>Vorrat eines Händlers (Id-Reihenfolge).</summary>
    public static IReadOnlyList<DealerStockItem> StockAt(Universe u, StationId dealer) =>
        u.ShipDealers is { } s ? s.Stock.Where(i => i.Dealer == dealer).ToList() : Array.Empty<DealerStockItem>();

    public static DealerStockItem? FindItem(Universe u, int id) => u.ShipDealers?.Stock.FirstOrDefault(i => i.Id == id);

    /// <summary>Laufende Bestellungen eines Händlers (Auftrags-Id-Reihenfolge).</summary>
    public static IReadOnlyList<CapitalOrder> OrdersOf(Universe u, StationId dealer) =>
        u.CapitalOrders is { } st ? st.Orders.Where(o => o.Dealer == dealer).ToList() : Array.Empty<CapitalOrder>();

    /// <summary>Alle Händlerbestellungen.</summary>
    public static IReadOnlyList<CapitalOrder> AllOrders(Universe u) =>
        u.CapitalOrders is { } st ? st.Orders.Where(o => o.IsDealer).ToList() : Array.Empty<CapitalOrder>();

    public static IReadOnlyList<DealerFerry> FerriesOf(Universe u, StationId dealer) =>
        u.ShipDealers is { } s ? s.Ferries.Where(f => f.Dealer == dealer).ToList() : Array.Empty<DealerFerry>();

    /// <summary>Fertig + bestellt + unterwegs eines Modells (<paramref name="model"/> null = alle Modelle).</summary>
    public static int Pending(Universe u, StationId dealer, string? model)
    {
        int n = 0;
        if (u.ShipDealers is { } s)
        {
            foreach (var i in s.Stock) if (i.Dealer == dealer && (model is null || i.ModelKey == model)) n++;
            foreach (var f in s.Ferries)
                if (f.Dealer == dealer && (model is null || f.ModelKey == model)) n++;
        }
        if (u.CapitalOrders is { } st) foreach (var o in st.Orders) if (o.Dealer == dealer && (model is null || o.ModelKey == model)) n++;
        return n;
    }

    /// <summary>Anzahlung des Händlers für einen Werftpreis.</summary>
    public static float Deposit(Universe u, float price) => MathF.Round(price * Math.Clamp(u.Rules.DealerDepositShare, 0f, 1f));

    /// <summary>Geldregel: nach der Anzahlung bleibt die Kasse über Betriebskapital + Anteil × vollem Preis.</summary>
    public static bool CanAfford(Universe u, Station dealer, float price) =>
        dealer.Credits - Deposit(u, price) >= WorkingCapital.Of(u, dealer) + MathF.Max(0f, u.Rules.DealerCashReserveShare) * price;

    /// <summary>Darf der Händler an dieser Werft bestellen? Eigene oder befreundete Fraktion (kein Krieg, nicht feindlich), fertig, nicht außer Gefecht.</summary>
    public static bool YardUsable(Universe u, Station dealer, Station yard) =>
        CapitalOrders.YardUsable(u, u.FactionOf(dealer) ?? default, yard);

    /// <summary>
    /// Nächste erreichbare Werft für dieses Modell: baut das Modell (Klasse, Forschung), hat eine Helling, nutzbar, noch ohne Händlerbestellung; nach Sprüngen,
    /// dann eigene Fraktion vor fremder, dann Stations-Id. Der Händler selbst zählt mit (eine Handelsstation baut ihre Skiffs selbst). null = keine.
    /// </summary>
    public static Station? FindYard(Universe u, Station dealer, ShipModel model) => FindYard(u, dealer, model, ignoreBusy: false);

    /// <summary>Wie oben; <paramref name="ignoreBusy"/> = auch Werften mit laufender Händlerbestellung (Anzeige: gibt es überhaupt eine Werft?).</summary>
    public static Station? FindYard(Universe u, Station dealer, ShipModel model, bool ignoreBusy)
    {
        Station? best = null; int bestHops = int.MaxValue; bool bestOwn = false;
        var own = u.FactionOf(dealer);
        foreach (var st in u.StationsById())
        {
            if (!ShipPurchase.SellsModel(u, st, model) || PlayerShipOrders.Capacity(u, st, large: false) <= 0 || !YardUsable(u, dealer, st)) continue;
            if (!ignoreBusy && u.CapitalOrders is { } co && co.Orders.Any(o => o.IsDealer && o.Yard == st.Id)) continue;   // höchstens eine Händlerbestellung je Werft
            int hops = st.Sector == dealer.Sector ? 0 : u.Hops(dealer.Sector, st.Sector);
            if (hops < 0) continue;
            bool isOwn = own is not null && u.FactionOf(st) == own;
            if (best is null || hops < bestHops || (hops == bestHops && isOwn && !bestOwn)) { best = st; bestHops = hops; bestOwn = isOwn; }
        }
        return best;
    }

    /// <summary>Werftpreis eines Modells an dieser Werft (KI-Kaufregel: Marktpreise × (1 + Montagegebühr)).</summary>
    public static float YardPrice(Universe u, Station yard, ShipModel model) =>
        ShipPurchase.Materials(u, model) is { } needs ? ShipPurchase.Price(u, yard, needs, ShipPurchase.AssemblyOf(u, yard)) : 0f;

    /// <summary>
    /// Preis eines Vorratsschiffs für den Spieler: Werftpreis des Spielers (<see cref="ShipPricing.PlayerPrice"/> über den Einkaufspreis, mit den Werten des
    /// gewürfelten Fits und der Beziehung zum Händler) × (1 + <see cref="EconomyRules.DealerMarkup"/>), gerundet wie Schiffspreise.
    /// </summary>
    public static float PlayerPrice(Universe u, Station dealer, DealerStockItem item, ActorId buyer)
    {
        float p = item.Cost;
        if (u.Rules.PlayerShipPricing && u.ShipModels.TryGetValue(item.ModelKey, out var m) && u.ShipClasses.TryGetValue(m.ClassKey, out var cls))
            p = ShipPricing.PlayerPrice(u, dealer, buyer, item.Cost, StatsOf(u, cls, item), 0f);
        return ShipPricing.Round(u.Rules, p * (1f + MathF.Max(0f, u.Rules.DealerMarkup)));
    }

    /// <summary>Werte des Vorratsschiffs (gewürfelter Fit).</summary>
    public static ShipStats StatsOf(Universe u, ShipClass cls, DealerStockItem item) =>
        ShipStats.Compute(cls, item.Fit.Select(k => k is not null && u.Modules.TryGetValue(k, out var mo) ? mo : null).ToList());

    /// <summary>Beutewert eines Überführungsschiffs für die Opferwahl der Kaperer (<see cref="EconomyRules.DealerFerryLootShare"/> × Einkaufspreis).</summary>
    public static float FerryLootValue(Universe u, Ship ship) =>
        u.ShipDealers?.Ferries.FirstOrDefault(f => f.Ship == ship.Id) is { } f ? f.Cost * MathF.Max(0f, u.Rules.DealerFerryLootShare) : 0f;

    // ── Kauf durch den Spieler ──

    /// <summary>Kann der Spieler dieses Vorratsschiff kaufen? null = ja, sonst der Grund. Rein.</summary>
    public static string? BuyIssue(Universe u, Station dealer, Ship buyer, DealerStockItem? item)
    {
        if (!IsDealer(u, dealer)) return "Diese Station hat keine fertigen Schiffe.";
        if (item is null || item.Dealer != dealer.Id) return "Dieses Schiff steht hier nicht.";
        if (!buyer.IsPlayer) return "Nur der Spieler kauft hier Schiffe.";
        if (Trading.TradeActions.PersonRefusal(u, buyer, dealer) is { } refused) return refused;   // Fehlerrunde: gesucht/Krieg → kein Verkauf
        if (!u.ShipModels.ContainsKey(item.ModelKey)) return "Modell unbekannt.";
        float price = PlayerPrice(u, dealer, item, buyer.Owner);
        if (u.WalletOf(buyer).Credits < price) return $"Nicht genügend Credits ({price:0} Cr nötig).";
        return null;
    }

    /// <summary>
    /// Kauf (Aufrufer hat <see cref="BuyIssue"/> geprüft): Preis aus der Spielerkasse an den Händler, das Schiff entsteht angedockt am Händler (Heimat =
    /// Händler, gewürfelte Güteklasse und Fit), der Vorratsposten verschwindet. Die Person steigt nicht ein (wie beim Werftkauf).
    /// </summary>
    public static Ship Buy(Universe u, Station dealer, Ship buyer, DealerStockItem item)
    {
        float price = PlayerPrice(u, dealer, item, buyer.Owner);
        using (MoneyScope.Enter(u.WalletOf(buyer), MoneyCat.ShipBuy)) u.WalletOf(buyer).Credits -= price;
        dealer.Credits += price;
        u.ShipDealers!.Stock.Remove(item);
        var id = u.NewShipId();
        var ship = ShipPurchase.Create(u, id, item.ModelKey, item.Slots, item.Fit, ShipRole.Player, Controller.Player, buyer.Owner, dealer, 0f, item.Quality);
        ship.HomeBase = dealer.Id;
        u.AddShip(ship);
        u.Events.Publish(new ShipPurchased(id, dealer.Id, item.ModelKey, price));
        u.Events.Publish(new DealerShipSold(dealer.Id, id, item.ModelKey, item.Quality, price));
        return ship;
    }

    // ── Simulation ──

    /// <summary>Ein Durchlauf: Überführungen, Bestellungen (Auftrags-Id), dann Nachbestellungen (Händler-Id, Listenreihenfolge).</summary>
    public static void Step(Universe u)
    {
        Cleanup(u);
        if (u.ShipDealers is { } state)
            foreach (var f in state.Ferries.ToList()) StepFerry(u, state, f);
        if (u.CapitalOrders is { } co)
            foreach (var o in co.Orders.ToList()) if (o.IsDealer) Advance(u, o);
        if (!u.Rules.ShipDealers || u.Tick % PlaceEvery != 0) return;   // Nachbestellungen nur alle 100 Ticks prüfen (Werftsuche, Betriebskapital)
        foreach (var st in u.StationsById())
        {
            if (!IsDealer(u, st) || Config(u, st) is not { } cfg || st.Condition is { Disabled: true }) continue;
            if (Pending(u, st.Id, null) >= cfg.Max) continue;
            foreach (var model in Models(u, st))
            {
                if (Pending(u, st.Id, model.Key) > 0) continue;
                if (Pending(u, st.Id, null) >= cfg.Max) break;
                TryOrder(u, st, model);
            }
        }
    }

    /// <summary>
    /// Fehlerrunde 2 (11): Vorratsposten einer Station, die kein Händler mehr ist (abgerissen/zerstört, vom Spieler übernommen), werden entfernt — vorher blieben
    /// sie als verwaiste Daten (Station weg) oder unverkäuflich (der Dienst „shipstock“ gibt es nur an Händlern) im Zustand liegen. Nur mit eingeschalteter Regel.
    /// </summary>
    static void Cleanup(Universe u)
    {
        if (!u.Rules.ShipDealers || u.ShipDealers is not { } state || state.Stock.Count == 0) return;
        state.Stock.RemoveAll(i => !u.Stations.TryGetValue(i.Dealer, out var d) || !IsDealer(u, d));
    }

    /// <summary>Bestellt ein Modell, wenn eine Werft da ist und das Geld reicht. null = keine Bestellung.</summary>
    public static CapitalOrder? TryOrder(Universe u, Station dealer, ShipModel model)
    {
        if (FindYard(u, dealer, model) is not { } yard) return null;
        float price = YardPrice(u, yard, model);
        if (price <= 0f || !CanAfford(u, dealer, price)) return null;
        return Place(u, dealer, yard, model);
    }

    /// <summary>Gibt die Bestellung an genau dieser Werft auf (ohne Geld-/Werftprüfung; Aufrufer: <see cref="TryOrder"/>, Tests). null = Modell unbekannt.</summary>
    public static CapitalOrder? Place(Universe u, Station dealer, Station yard, ShipModel model)
    {
        if (!u.ShipClasses.TryGetValue(model.ClassKey, out var cls) || ShipPurchase.Materials(u, model) is not { } needs) return null;
        float price = YardPrice(u, yard, model);
        float dep = Deposit(u, price);
        var o = new CapitalOrder
        {
            Dealer = dealer.Id, Yard = yard.Id, ModelKey = model.Key, Fit = new List<string?>(model.Fit), Label = model.Name.Length > 0 ? model.Name : model.Key,
            Size = cls.Size, Price = price, Escrow = dep, Placed = u.Tick, Expires = long.MaxValue,
        };
        foreach (var n in needs) o.Need[n.Good.Value] = n.Units;
        var state = CapitalOrderState.Of(u);
        o.Id = state.NextId++;
        state.Orders.Add(o);
        dealer.Credits -= dep;
        u.Events.Publish(new DealerOrderPlaced(dealer.Id, yard.Id, model.Key, price, dep));
        Work(u, yard, o);
        return o;
    }

    /// <summary>Braucht ein vorrangiger Auftrag (Spieler/KI, noch ohne Montage) an dieser Werft diese Ware noch?</summary>
    static bool Held(Universe u, Station yard, CapitalOrder dealerOrder, int good)
    {
        if (u.CapitalOrders is not { } st) return false;
        foreach (var x in st.Orders)
            if (x != dealerOrder && !x.IsDealer && x.Yard == yard.Id && x.AssemblyStart < 0
                && x.Need.TryGetValue(good, out var need) && need - x.Reserved.GetValueOrDefault(good) > 1e-4f) return true;
        return false;
    }

    /// <summary>
    /// Was eine Händlerbestellung im Werftregal lassen muss: alles, solange ein vorrangiger Auftrag die Ware braucht; sonst
    /// <see cref="EconomyRules.DealerShelfKeepShare"/> × Grundziel des Regals (Ziel ohne die Aufschläge der Aufträge) — die KI-Flotte kauft weiter an der Werft.
    /// </summary>
    static float Keep(Universe u, Station yard, CapitalOrder o, int good)
    {
        if (Held(u, yard, o, good)) return float.MaxValue;
        if (u.Rules.DealerShelfKeepShare <= 0f || !yard.Market.TryGetValue(new GoodId(good), out var e)) return 0f;
        float raised = 0f;
        if (u.CapitalOrders is { } st) foreach (var x in st.Orders) if (x.Yard == yard.Id) raised += x.Raised.GetValueOrDefault(good);
        return MathF.Ceiling(MathF.Max(0f, e.Target - raised) * u.Rules.DealerShelfKeepShare - 1e-4f);
    }

    static void Work(Universe u, Station yard, CapitalOrder o)
    {
        bool complete = CapitalOrders.Reserve(u, yard, o, g => Keep(u, yard, o, g));
        if (complete && PlayerShipOrders.CanStart(u, yard, o)) o.AssemblyStart = u.Tick;
        CapitalOrders.Raise(u, yard, o);
    }

    static void Advance(Universe u, CapitalOrder o)
    {
        if (!u.Stations.TryGetValue(o.Dealer, out var dealer)) { End(u, o, null, "dealer_lost"); return; }
        if (u.Rules.ShipDealers && !IsDealer(u, dealer)) { End(u, o, dealer, "dealer_lost"); return; }   // Fehlerrunde 2 (11): vom Spieler übernommen — keine Händlerbestellung mehr
        if (!u.Stations.TryGetValue(o.Yard, out var yard) || !YardUsable(u, dealer, yard)) { End(u, o, dealer, "yard_lost"); return; }
        if (o.ReadyTick >= 0) { Finish(u, o, dealer, yard); return; }
        if (yard.Condition is { Disabled: true }) return;
        if (o.AssemblyStart < 0) { Work(u, yard, o); return; }
        if (u.Tick - o.AssemblyStart < PlayerShipOrders.AssemblyTicks(u, o)) return;
        o.ReadyTick = u.Tick;
        CapitalOrders.Lower(u, yard, o);
        Finish(u, o, dealer, yard);
    }

    /// <summary>Bestellung ohne Schiff beenden: Teile zurück ins Regal, Anzahlung zurück an den Händler (Händler weg: an die Werft).</summary>
    static void End(Universe u, CapitalOrder o, Station? dealer, string reason)
    {
        var yard = u.Stations.GetValueOrDefault(o.Yard);
        CapitalOrders.ReleaseParts(u, yard, o);
        float refund = o.Escrow;
        o.Escrow = 0f;
        if (dealer is not null) dealer.Credits += refund;
        else if (yard is not null) { yard.Credits += refund; refund = 0f; }
        u.CapitalOrders?.Orders.Remove(o);
        u.Events.Publish(new DealerOrderEnded(o.Dealer, o.Yard, o.ModelKey, reason, refund));
    }

    /// <summary>
    /// Fertige Bestellung: Restzahlung (wartet, bis die Kasse sie trägt), Gütewurf an der Werft (reservierte Teile zählen wieder als Werftlager, bessere
    /// Module kommen zusätzlich aus dem Lager — wie beim Kauf), dann Überführungsschiff bzw. direkt Vorrat (Werft = Händler).
    /// </summary>
    static void Finish(Universe u, CapitalOrder o, Station dealer, Station yard)
    {
        float rest = MathF.Max(0f, o.Price - o.Escrow);
        if (dealer.Credits < rest) return;   // wartet auf die Restzahlung
        if (!u.ShipModels.TryGetValue(o.ModelKey, out var model) || !u.ShipClasses.TryGetValue(model.ClassKey, out var cls)) { End(u, o, dealer, "model_lost"); return; }
        dealer.Credits -= rest;
        yard.Credits += o.Escrow + rest;
        o.Escrow = 0f;
        u.CapitalOrders?.Orders.Remove(o);
        // Gütewurf: reservierte Teile zurück ins Lager, dann wie der Kauf verbrauchen (fehlende Einträge vorübergehend anlegen)
        var created = new List<GoodId>();
        foreach (var (g, units) in o.Reserved)
        {
            var gid = new GoodId(g);
            if (!yard.Market.TryGetValue(gid, out var e)) { e = new StockEntry { Amount = 0f, Target = 0f, Price = u.Goods[gid].BasePrice }; yard.Market[gid] = e; created.Add(gid); }
            e.Amount += units;
        }
        var needs = o.Reserved.Where(kv => kv.Value > 0f).Select(kv => new MaterialNeed(new GoodId(kv.Key), kv.Value)).ToList();
        var fit = o.Fit ?? model.Fit;
        var q = ShipQualityRoll.Roll(u, cls, cls.Slots, fit, yard, needs, variants: true);
        ShipPurchase.Consume(yard, q.Materials ?? needs);
        foreach (var g in created)
            if (yard.Market.TryGetValue(g, out var e) && e.Amount <= 1e-4f && e.Target <= 0f) yard.Market.Remove(g);
        if (yard.Id == dealer.Id)
        {
            AddStock(u, dealer.Id, model.Key, q.Grade, q.Slots, q.Fit, o.Price);
            u.Events.Publish(new DealerShipFinished(dealer.Id, yard.Id, default, model.Key, q.Grade));
            u.Events.Publish(new DealerShipDelivered(dealer.Id, model.Key, q.Grade));
            return;
        }
        var ship = ShipPurchase.Create(u, u.NewShipId(), model.Key, q.Slots, q.Fit, ShipRole.Ferry, Controller.None, dealer.Owner, yard, 0f, q.Grade);
        ship.HomeBase = dealer.Id;
        u.AddShip(ship);
        ShipDealerState.Of(u).Ferries.Add(new DealerFerry { Ship = ship.Id, Dealer = dealer.Id, Yard = yard.Id, ModelKey = model.Key, Cost = o.Price });
        u.Events.Publish(new DealerShipFinished(dealer.Id, yard.Id, ship.Id, model.Key, q.Grade));
        StepFerry(u, ShipDealerState.Of(u), ShipDealerState.Of(u).Ferries[^1]);   // gleich abfliegen
    }

    /// <summary>Überführung: Reise abwickeln, beim Händler angedockt → Vorrat; verloren → Datensatz weg (Nachbestellung folgt über den Bestand).</summary>
    static void StepFerry(Universe u, ShipDealerState state, DealerFerry f)
    {
        if (!u.Ships.TryGetValue(f.Ship, out var ship))
        {
            state.Ferries.Remove(f);
            u.Events.Publish(new DealerFerryLost(f.Dealer, f.Ship, f.ModelKey));
            return;
        }
        if (!u.Stations.TryGetValue(f.Dealer, out var dealer) || u.Rules.ShipDealers && !IsDealer(u, dealer))
        {
            // Händler gibt es nicht mehr: das Schiff bleibt bei der Werft (geht in deren Bestand über, kein Abgang im Sinne von Phase 22)
            state.Ferries.Remove(f);
            u.RemoveShip(ship.Id, "dealer_lost");
            return;
        }
        if (u.Fights.IsEngaged(ship.Id)) return;
        if (ship.Transit is { } t)
        {
            if (u.Tick < t.ArrivalTick) return;
            u.FinishTransit(ship);
        }
        if (ship.DockedAt == dealer.Id)
        {
            state.Ferries.Remove(f);
            AddStock(u, dealer.Id, ship.ModelKey, ship.Quality, ship.Slots.Count > 0 ? ship.Slots : u.ShipClasses[u.ShipModels[ship.ModelKey].ClassKey].Slots, ship.Fit, f.Cost);
            u.RemoveShip(ship.Id, "dealer_stock");   // kein Abgang: das Schiff besteht als Vorratsposten weiter (wie das Verstauen im Träger)
            u.Events.Publish(new DealerShipDelivered(dealer.Id, ship.ModelKey, ship.Quality));
            return;
        }
        if (u.Tick < ship.NextThinkTick) return;
        if (!Travel.Start(u, ship, dealer.Sector, dealer.DockPoint(ship.Id))) ship.NextThinkTick = u.Tick + OrderMove.RetryTicks;
    }

    // ── Anzeige (rein) ──

    /// <summary>
    /// Zustand eines Vorratsmodells ohne fertiges Schiff: „Ausverkauft – unterwegs von Werft X“, „… bestellt bei Werft X (Teile 3/7)“, „… Händler wartet
    /// auf Geld“, „… Werften ausgelastet“ (jede passende Werft hat schon eine Händlerbestellung), „… keine Werft erreichbar“. null = vorrätig.
    /// </summary>
    public static string? Status(Universe u, Station dealer, ShipModel model)
    {
        if (StockAt(u, dealer.Id).Any(i => i.ModelKey == model.Key)) return null;
        string YardName(StationId id) => u.Stations.TryGetValue(id, out var y) ? y.Name : "?";
        if (u.ShipDealers is { } s)
            foreach (var f in s.Ferries)
                if (f.Dealer == dealer.Id && f.ModelKey == model.Key)
                    return $"Ausverkauft – unterwegs von {YardName(f.Yard)}";
        foreach (var o in OrdersOf(u, dealer.Id))
            if (o.ModelKey == model.Key)
            {
                string st = o.ReadyTick >= 0 ? "fertig, Restzahlung offen"
                    : o.AssemblyStart >= 0 ? $"Montage {Missions.MissionRules.Rest(PlayerShipOrders.AssemblyTicks(u, o) - (u.Tick - o.AssemblyStart))}"
                    : $"Teile {PlayerShipOrders.PartsText(o)}";
                return $"Ausverkauft – bestellt bei {YardName(o.Yard)} ({st})";
            }
        if (Config(u, dealer) is { } cfg && Pending(u, dealer.Id, null) >= cfg.Max) return "Ausverkauft – Händler hat genug andere Schiffe";
        if (FindYard(u, dealer, model) is not { } yard)
            return FindYard(u, dealer, model, ignoreBusy: true) is null ? "Ausverkauft – keine Werft erreichbar" : "Ausverkauft – Werften ausgelastet";
        if (!CanAfford(u, dealer, YardPrice(u, yard, model))) return "Ausverkauft – Händler wartet auf Geld";
        return "Ausverkauft – bestellt in Kürze";
    }
}

/// <summary>Schiffshändler im Sicherheitsmodul nach den Bauaufträgen (Intervall 10). Ohne Regel und ohne Bestand nichts.</summary>
public sealed class ShipDealerSystem : ISimSystem
{
    public const int Interval = 10;
    public void Step(Universe u, int dt)
    {
        if (!u.Rules.ShipDealers && u.ShipDealers is null) return;
        ShipDealers.Step(u);
    }
}

/// <summary>Speichern/Laden/Hash (additiv, v17 bleibt). Überführungen immer gehasht (wirken auf die NPC-Welt), der Vorrat nur mit Spielerpolitik.</summary>
public sealed class ShipDealerStateSave
{
    public int NextId { get; set; }
    public List<DealerStockSave>? Stock { get; set; }
    public List<DealerFerrySave>? Ferries { get; set; }
}

public sealed class DealerStockSave
{
    public int Id { get; set; }
    public int Dealer { get; set; }
    public string Model { get; set; } = "";
    public string Quality { get; set; } = "Standard";
    public List<Persistence.ShipSlotSave> Slots { get; set; } = new();
    public List<string?> Fit { get; set; } = new();
    public float Cost { get; set; }
    public long Since { get; set; }
}

public sealed class DealerFerrySave
{
    public int Ship { get; set; }
    public int Dealer { get; set; }
    public int Yard { get; set; }
    public string Model { get; set; } = "";
    public float Cost { get; set; }
}

public static class ShipDealerCodec
{
    public static void Save(Universe u, Persistence.SaveGame s)
    {
        if (u.ShipDealers is not { } st) return;
        s.ShipDealers = new ShipDealerStateSave
        {
            NextId = st.NextId,
            Stock = st.Stock.Count == 0 ? null : st.Stock.Select(i => new DealerStockSave
            {
                Id = i.Id, Dealer = i.Dealer.Value, Model = i.ModelKey, Quality = i.Quality.ToString(), Cost = i.Cost, Since = i.Since, Fit = new List<string?>(i.Fit),
                Slots = i.Slots.Select(x => new Persistence.ShipSlotSave { Type = x.Type, Size = x.Size.ToString(), Facing = x.Facing, Arc = x.Arc }).ToList(),
            }).ToList(),
            Ferries = st.Ferries.Count == 0 ? null : st.Ferries.Select(f => new DealerFerrySave { Ship = f.Ship.Value, Dealer = f.Dealer.Value, Yard = f.Yard.Value, Model = f.ModelKey, Cost = f.Cost }).ToList(),
        };
    }

    public static void Load(Persistence.SaveGame s, Universe u)
    {
        if (s.ShipDealers is not { } w) return;
        var st = new ShipDealerState { NextId = Math.Max(1, w.NextId) };
        if (w.Stock is { } stock)
            foreach (var i in stock)
                st.Stock.Add(new DealerStockItem
                {
                    Id = i.Id, Dealer = new StationId(i.Dealer), ModelKey = i.Model, Cost = i.Cost, Since = i.Since, Fit = new List<string?>(i.Fit),
                    Quality = Enum.TryParse<ShipQuality>(i.Quality, true, out var q) ? q : ShipQuality.Standard,
                    Slots = i.Slots.Select(x => new ClassSlot { Type = x.Type, Size = Enum.Parse<SlotSize>(x.Size, ignoreCase: true), Facing = x.Facing, Arc = x.Arc }).ToList(),
                });
        if (w.Ferries is { } fs)
            foreach (var f in fs) st.Ferries.Add(new DealerFerry { Ship = new ShipId(f.Ship), Dealer = new StationId(f.Dealer), Yard = new StationId(f.Yard), ModelKey = f.Model, Cost = f.Cost });
        u.ShipDealers = st;
    }

    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix, Action<float> mixF, Action<string> mixString)
    {
        if (u.ShipDealers is not { } st) return;
        foreach (var f in st.Ferries) { mix(0xD301u); mix((ulong)f.Ship.Value); mix((ulong)f.Dealer.Value); mix((ulong)f.Yard.Value); mixString(f.ModelKey); mixF(f.Cost); }
        if (!includePlayerPolitics) return;
        mix(0xD302u); mix((ulong)st.NextId);
        foreach (var i in st.Stock)
        {
            mix(0xD303u); mix((ulong)i.Id); mix((ulong)i.Dealer.Value); mixString(i.ModelKey); mix((ulong)i.Quality); mixF(i.Cost); mix((ulong)i.Since);
            foreach (var k in i.Fit) { mix(0xD304u); if (k is not null) mixString(k); }
            foreach (var x in i.Slots) { mix(0xD305u); mixString(x.Type); mix((ulong)x.Size); }
        }
    }
}
