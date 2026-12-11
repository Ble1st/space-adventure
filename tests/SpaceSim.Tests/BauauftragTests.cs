using SpaceSim.Core;
using SpaceSim.Core.Comms;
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
/// Bauauftrag an der Werft (docs/SCHIFFE.md „Bauauftrag an der Werft“): fehlen Teile, gibt der Spieler das Schiff in Auftrag — Anzahlung, feste Preise,
/// Reservierung und gehobene Regalziele (gemeinsam mit den KI-Großkampfschiff-Aufträgen), Montage je Klassengröße erst bei vollständigem Material und freiem
/// Platz (Helgen S/M, Großdock L/XL geteilt mit KI-Aufträgen), Storno, Abholung mit Restzahlung, Grenzen, Erinnerung nach 4 Spielstunden, Speichern/Laden.
/// </summary>
public class BauauftragTests
{
    /// <summary>Bauaufträge zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): Schalter aus — ohne Auftrag ändert sich nichts.</summary>
    internal static void RevertShipOrders(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.PlayerShipOrders = false;
    }

    static readonly ShipDealerService Svc = new();

    static Universe World()
    {
        var u = TestWorlds.DefaultOff();
        new SimulationRunner().Run(u, 1);
        u.Player.Treasury.Credits = 5_000_000f;
        u.Rules.CapitalRichFactor = 0f; u.Rules.CapitalThreat = 0f;   // im Frieden keine KI-Großkampfschiff-Aufträge
        return u;
    }

    static Station Yard(Universe u, int n = 0) => u.StationsById().Where(s => s.TypeKey == "shipyard").ElementAt(n);

    static Ship Docked(Universe u, Station yard)
    {
        var s = u.Ships[u.PlayerShip];
        PlayerFleet.Dock(u, s, yard);
        return s;
    }

    /// <summary>Erstes Modell (Schlüssel ordinal) dieser Klassengröße, das die Station verkauft.</summary>
    static string ModelOf(Universe u, Station yard, SlotSize size) =>
        ShipDealerService.Models(u, yard).First(m => u.ShipClasses[m.ClassKey].Size == size && ShipPurchase.SellsModel(u, yard, m) && ShipPurchase.Materials(u, m) is not null).Key;

    static IReadOnlyList<MaterialNeed> Needs(Universe u, string model) => ShipPurchase.Materials(u, u.ShipModels[model])!;

    /// <summary>Lager so setzen, dass vom Bausatz nichts, von allem anderen genug da ist (ein Teil fehlt).</summary>
    static GoodId KitMissing(Universe u, Station yard, string model)
    {
        var needs = Needs(u, model);
        foreach (var n in needs) yard.Stock(n.Good).Amount = n.Units + 5f;
        var kit = needs[0].Good;
        foreach (var n in needs) if (u.Goods[n.Good].Key.StartsWith("ship_kit")) kit = n.Good;
        yard.Stock(kit).Amount = 0f;
        return kit;
    }

    static CapitalOrder Order(Universe u, Station yard, Ship ship, string model)
    {
        var r = Svc.Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor($"buy:{model}"), default, 0f));
        Assert.True(r.Success, r.Message);
        return PlayerShipOrders.Of(u).Last();
    }

    static void Steps(Universe u, int ticks, int every = PlayerShipOrderSystem.Interval)
    {
        for (int t = 0; t < ticks; t += every) { u.Tick += every; PlayerShipOrders.Step(u); }
    }

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_Ruecknahme()
    {
        Assert.False(new EconomyRules().PlayerShipOrders);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var on = WorldBuilder.Build(def, 1);
        Assert.True(on.Rules.PlayerShipOrders);
        Assert.Equal(new[] { 240, 480, 960, 1200 }, on.Rules.PlayerOrderAssemblyTicks);
        Assert.Equal(1200, on.Rules.CapitalAssemblyTicks);
        var trade = on.StationTypes["trade_station"].ShipDealer!;
        Assert.Equal(1, trade.Slipways); Assert.Equal(0, trade.LargeDocks);
        var yard = on.StationTypes["shipyard"].ShipDealer!;
        Assert.Equal(2, yard.Slipways); Assert.Equal(1, yard.LargeDocks);
        SchutzKonvoiTests.RevertSchutz(def);
        Assert.False(WorldBuilder.Build(def, 1).Rules.PlayerShipOrders);
    }

    [Fact]
    public void AllesImLager_Sofortkauf_KeinAuftrag()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.S);
        foreach (var n in Needs(u, model)) yard.Stock(n.Good).Amount = n.Units + 2f;
        var q = ShipDealerService.Quote(u, yard, ship, model)!;
        Assert.True(q.Buyable);
        Assert.Equal("Alle Teile im Lager — sofort kaufen.", PlayerShipOrders.OrderIssue(u, yard, ship, q));
        var r = Svc.Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor($"buy:{model}"), default, 0f));
        Assert.False(r.Success);
        Assert.Empty(PlayerShipOrders.Of(u));
    }

    [Fact]
    public void Auftrag_Anzahlung_Reservierung_Regalziel()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.M);
        var kit = KitMissing(u, yard, model);
        float target = yard.Stock(kit).Target;
        var q = ShipDealerService.Quote(u, yard, ship, model)!;
        Assert.False(q.Buyable);
        Assert.Null(PlayerShipOrders.OrderIssue(u, yard, ship, q));
        float cash = u.PlayerWallet.Credits, price = q.Price;
        var o = Order(u, yard, ship, model);
        float dep = PlayerShipOrders.Deposit(u, price);
        Assert.Equal(MathF.Round(price * 0.25f), dep);
        Assert.Equal(cash - dep, u.PlayerWallet.Credits, 2);
        Assert.Equal(price, o.Price);
        Assert.Equal(dep, o.Escrow);
        // alles außer dem Bausatz sofort reserviert (aus dem Regal genommen), Bausatz-Ziel um den Rest gehoben
        foreach (var n in Needs(u, model))
            if (n.Good != kit) { Assert.Equal(n.Units, o.Reserved[n.Good.Value]); Assert.Equal(5f, yard.Stock(n.Good).Amount, 3); }
        Assert.Equal(target + o.Need[kit.Value], yard.Stock(kit).Target, 3);
        Assert.StartsWith("Teile ", PlayerShipOrders.Status(u, o));
        Assert.Equal(-1, o.AssemblyStart);
        // spätere Preissprünge zählen nicht: Preis bleibt
        yard.Stock(kit).Price *= 4f;
        Steps(u, 100);
        Assert.Equal(price, o.Price);
        // Bausatz kommt → reserviert, Ziel zurück, Montage beginnt
        yard.Stock(kit).Amount = o.Need[kit.Value];
        Steps(u, 10);
        Assert.True(o.AssemblyStart >= 0);
        Assert.Equal(target, yard.Stock(kit).Target, 3);
        Assert.StartsWith("Montage ", PlayerShipOrders.Status(u, o));
    }

    [Theory]
    [InlineData(SlotSize.S, 240)]
    [InlineData(SlotSize.M, 480)]
    [InlineData(SlotSize.L, 960)]
    [InlineData(SlotSize.XL, 1200)]
    public void Montagezeit_JeKlassengroesse(SlotSize size, int ticks)
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, size);
        var kit = KitMissing(u, yard, model);
        var o = Order(u, yard, ship, model);
        Assert.Equal(size, o.Size);
        Steps(u, 1000);   // ohne Bausatz keine Montage
        Assert.Equal(-1, o.AssemblyStart);
        yard.Stock(kit).Amount = o.Need[kit.Value];
        Steps(u, 10);
        long start = o.AssemblyStart;
        Assert.True(start >= 0);
        Steps(u, ticks - 10);
        Assert.Equal(-1, o.ReadyTick);
        Steps(u, 10);
        Assert.Equal(start + ticks, o.ReadyTick);
        Assert.StartsWith("abholbereit — Restzahlung ", PlayerShipOrders.Status(u, o));
    }

    [Fact]
    public void Helgen_ZweiGleichzeitig_DritterWartet()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.M);
        var kit = KitMissing(u, yard, model);
        var a = Order(u, yard, ship, model);
        // für die nächsten beiden wieder Teile ins Regal (außer Bausatz)
        KitMissing(u, yard, model);
        var b = Order(u, yard, ship, model);
        KitMissing(u, yard, model);
        var c = Order(u, yard, ship, model);
        yard.Stock(kit).Amount = 3f * a.Need[kit.Value];
        Steps(u, 10);
        Assert.True(a.AssemblyStart >= 0 && b.AssemblyStart >= 0);
        Assert.Equal(-1, c.AssemblyStart);
        Assert.True(c.MaterialComplete);
        Assert.Contains("wartet auf Helling (Platz 1)", PlayerShipOrders.Status(u, c));
        Steps(u, 480);
        Assert.True(a.ReadyTick >= 0 && b.ReadyTick >= 0);
        Assert.True(c.AssemblyStart >= 0, "dritter montiert, sobald eine Helling frei ist");
    }

    [Fact]
    public void Handelsstation_EineHelling_KeinGroßdock()
    {
        var u = World();
        var ts = u.StationsById().First(s => s.TypeKey == "trade_station");
        var ship = Docked(u, ts);
        string model = ModelOf(u, ts, SlotSize.S);
        var kit = KitMissing(u, ts, model);
        var a = Order(u, ts, ship, model);
        KitMissing(u, ts, model);
        var b = Order(u, ts, ship, model);
        ts.Stock(kit).Amount = 2f * a.Need[kit.Value];
        Steps(u, 10);
        Assert.True(a.AssemblyStart >= 0);
        Assert.Equal(-1, b.AssemblyStart);
        Assert.Equal(0, PlayerShipOrders.Capacity(u, ts, large: true));
    }

    [Fact]
    public void Großdock_GeteiltMitKiAuftrag_WerZuerstMontiert()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        // KI-Auftrag (Leviathan) montiert bereits im Großdock
        var npc = new CapitalOrder { Faction = u.NpcFactionIds().First(), Yard = yard.Id, ModelKey = "battlecruiser", Placed = u.Tick, Expires = u.Tick + 60000, AssemblyStart = u.Tick, UnitFactor = 1f };
        foreach (var n in Needs(u, "battlecruiser")) { npc.Need[n.Good.Value] = n.Units; npc.Reserved[n.Good.Value] = n.Units; }
        var st = CapitalOrderState.Of(u);
        npc.Id = st.NextId++;
        st.Orders.Add(npc);
        string model = ModelOf(u, yard, SlotSize.L);
        var kit = KitMissing(u, yard, model);
        var o = Order(u, yard, ship, model);
        yard.Stock(kit).Amount = o.Need[kit.Value];
        Steps(u, 10);
        Assert.True(o.MaterialComplete, "wartende Aufträge sammeln schon Teile");
        Assert.Equal(-1, o.AssemblyStart);
        Assert.Contains("wartet auf Großdock", PlayerShipOrders.Status(u, o));
        // KI fertig (Großkampfschiff entsteht) → Großdock frei → Spieler montiert
        u.Tick = npc.AssemblyStart + u.Rules.CapitalAssemblyTicks;
        CapitalOrders.Step(u);
        Assert.DoesNotContain(npc, st.Orders);
        Steps(u, 10);
        Assert.True(o.AssemblyStart >= 0);

        // umgekehrt: der Spieler montiert, ein vollständiger KI-Auftrag wartet (verfällt dabei nicht)
        var npc2 = new CapitalOrder { Faction = u.NpcFactionIds().First(), Yard = yard.Id, ModelKey = "battlecruiser", Placed = u.Tick, Expires = u.Tick + 10, UnitFactor = 1f };
        foreach (var n in Needs(u, "battlecruiser")) { npc2.Need[n.Good.Value] = n.Units; npc2.Reserved[n.Good.Value] = n.Units; }
        npc2.Id = st.NextId++;
        st.Orders.Add(npc2);
        u.Tick += 50;
        CapitalOrders.Step(u);
        Assert.Contains(npc2, st.Orders);
        Assert.Equal(-1, npc2.AssemblyStart);
        Steps(u, 960);
        Assert.True(o.ReadyTick >= 0);
        CapitalOrders.Step(u);
        Assert.True(npc2.AssemblyStart >= 0, "KI-Auftrag montiert, sobald das Großdock frei ist");
    }

    [Fact]
    public void Storno_AnzahlungMinusGebuehr_TeileZurueck()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.M);
        var kit = KitMissing(u, yard, model);
        float kitTarget = yard.Stock(kit).Target;
        var stockBefore = Needs(u, model).ToDictionary(n => n.Good, n => yard.Stock(n.Good).Amount);
        float cash = u.PlayerWallet.Credits, yardCash = yard.Credits;
        var o = Order(u, yard, ship, model);
        float dep = o.Escrow, fee = MathF.Round(o.Price * 0.10f);
        var r = Svc.Execute(u, yard, ship, new ServiceRequest($"cancelorder:{o.Id}", default, 0f));
        Assert.True(r.Success, r.Message);
        Assert.Equal(cash - fee, u.PlayerWallet.Credits, 1);
        Assert.Equal(yardCash + fee, yard.Credits, 1);
        Assert.Equal(dep - fee, r.Credits, 1);
        foreach (var (g, amt) in stockBefore) Assert.Equal(amt, yard.Stock(g).Amount, 3);
        Assert.Equal(kitTarget, yard.Stock(kit).Target, 3);
        Assert.Empty(PlayerShipOrders.Of(u));
        // nach Montagebeginn kein Storno mehr
        KitMissing(u, yard, model);
        var o2 = Order(u, yard, ship, model);
        yard.Stock(kit).Amount = o2.Need[kit.Value];
        Steps(u, 10);
        Assert.True(o2.AssemblyStart >= 0);
        Assert.NotNull(PlayerShipOrders.CancelIssue(u, o2));
        Assert.False(Svc.Execute(u, yard, ship, new ServiceRequest($"cancelorder:{o2.Id}", default, 0f)).Success);
    }

    /// <summary>
    /// Lücke „fehlende Teile selbst an die Werft verkaufen, dann stornieren“: Der Auftrag hebt das Regalziel (die Werft nimmt mehr an); der Spieler liefert
    /// den fehlenden Bausatz selbst, kassiert den Erlös und storniert. Der Erlös der selbst gelieferten Teile wird beim Storno zurückgefordert — Saldo über
    /// alles = −Gebühr (≤ 0), die Teile bleiben im Werftregal. Mit und ohne Reservierung vor dem Storno (Storno im selben Takt).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Storno_NachEigenlieferung_KeinGewinn(bool reservedFirst)
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.L);
        var kit = KitMissing(u, yard, model);
        // die Werft baut Bausätze selbst (nimmt keine an) — der Spieler liefert ein fehlendes Modul; der Bausatz fehlt weiter, die Montage kann nicht beginnen
        var part = Needs(u, model).First(n => n.Good != kit && u.Modules.ContainsKey(u.Goods[n.Good].Key)).Good;
        yard.Stock(part).Amount = 0f;
        float cash0 = u.PlayerWallet.Credits, yardCash0 = yard.Credits;
        var o = Order(u, yard, ship, model);
        float fee = PlayerShipOrders.CancelFee(u, o);
        // eigene Lieferung der fehlenden Teile (sie kosten den Spieler hier nichts — der strengste Fall)
        float need = o.Need[part.Value];
        ship.Cargo[part] = need;
        var sale = SpaceSim.Core.Trading.TradeActions.Sell(u, ship, yard, part, need);
        Assert.True(sale.Revenue > 0f, "die Werft kauft das fehlende Modul (gehobenes Ziel)");
        Assert.Equal(sale.Sold[part], o.SuppliedUnits[part.Value], 3);
        if (reservedFirst) { Steps(u, 10); Assert.True(o.Reserved.GetValueOrDefault(part.Value) >= sale.Sold[part] - 1e-3f); Assert.Equal(-1, o.AssemblyStart); }
        Assert.Equal(sale.Revenue, PlayerShipOrders.CancelClawback(o), 1);
        var r = Svc.Execute(u, yard, ship, new ServiceRequest($"cancelorder:{o.Id}", default, 0f));
        Assert.True(r.Success, r.Message);
        float net = u.PlayerWallet.Credits - cash0;
        Assert.True(net <= 0.01f, $"kein Gewinn: Saldo {net:0.##}");
        Assert.Equal(-fee, net, 1);
        Assert.Equal(yardCash0 + fee, yard.Credits, 1);   // Werft: Erlös gezahlt, zurückbekommen, plus Gebühr
        Assert.True(yard.Stock(part).Amount >= MathF.Floor(sale.Sold[part]) - 1e-3f, "die gelieferten Teile bleiben im Werftregal");
        Assert.Empty(PlayerShipOrders.Of(u));
    }

    [Fact]
    public void Storno_Ehrlich_KeineRueckforderung()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.M);
        KitMissing(u, yard, model);
        // eine fremde Ware (nicht Teil des Auftrags) an dieselbe Werft verkaufen: zählt nicht
        var o = Order(u, yard, ship, model);
        var other = yard.Market.Keys.First(g => !o.Need.ContainsKey(g.Value) && yard.Market[g].Price > 0f);
        ship.Cargo[other] = 1f;
        SpaceSim.Core.Trading.TradeActions.Sell(u, ship, yard, other, 1f);
        Assert.Empty(o.SuppliedUnits);
        Assert.Equal(0f, PlayerShipOrders.CancelClawback(o));
        Assert.Equal(o.Escrow - PlayerShipOrders.CancelFee(u, o), PlayerShipOrders.CancelRefund(u, o), 2);
    }

    [Fact]
    public void Abholung_Restzahlung_SchiffImHangar()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.S);
        var kit = KitMissing(u, yard, model);
        float yardCash = yard.Credits;
        var o = Order(u, yard, ship, model);
        float price = o.Price, rest = PlayerShipOrders.Rest(o);
        Assert.Equal(price - o.Escrow, rest, 2);
        yard.Stock(kit).Amount = o.Need[kit.Value];
        Steps(u, 10 + 240);
        Assert.True(o.ReadyTick >= 0);
        Assert.False(Svc.Execute(u, yard, ship, new ServiceRequest("pickup:999", default, 0f)).Success);
        u.PlayerWallet.Credits = rest - 1f;
        Assert.NotNull(PlayerShipOrders.PickupIssue(u, o, inPerson: true));
        Assert.False(Svc.Execute(u, yard, ship, new ServiceRequest($"pickup:{o.Id}", default, 0f)).Success);
        u.PlayerWallet.Credits = rest + 100f;
        int before = PlayerFleet.Owned(u).Count;
        var r = Svc.Execute(u, yard, ship, new ServiceRequest($"pickup:{o.Id}", default, 0f));
        Assert.True(r.Success, r.Message);
        Assert.Equal(100f, u.PlayerWallet.Credits, 1);
        Assert.Equal(yardCash + price, yard.Credits, 1);
        var got = PlayerFleet.Owned(u).OrderBy(s => s.Id.Value).Last();
        Assert.Equal(before + 1, PlayerFleet.Owned(u).Count);
        Assert.Equal(model, got.ModelKey);
        Assert.Equal(yard.Id, got.DockedAt);
        Assert.Equal(u.PlayerActor, got.Owner);
        Assert.Equal(u.ShipModels[model].Fit, got.Fit);
        Assert.Empty(PlayerShipOrders.Of(u));
    }

    [Fact]
    public void Fernabholung_NurInnerhalbDerBefehlskapazitaet()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.S);
        var kit = KitMissing(u, yard, model);
        var o = Order(u, yard, ship, model);
        yard.Stock(kit).Amount = o.Need[kit.Value];
        Steps(u, 300);
        u.Rules.CommandShips = new() { 1 };   // eine Einzelbefehl-Stelle, gleich in jeder Befehlsstufe
        Assert.Null(PlayerShipOrders.PickupIssue(u, o, inPerson: false));
        // ein weiteres freies eigenes Schiff → über der Kapazität: nur persönlich
        var m = u.ShipModels[model];
        for (int i = 0; i < 1; i++)
            u.AddShip(ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f));
        Assert.True(ShipyardWarning.OverCapacity(u, u.PlayerActor));
        Assert.NotNull(PlayerShipOrders.PickupIssue(u, o, inPerson: false));
        Assert.Null(PlayerShipOrders.PickupIssue(u, o, inPerson: true));
    }

    [Fact]
    public void Grenzen_DreiOffen_EinXl()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string xl = ModelOf(u, yard, SlotSize.XL);
        KitMissing(u, yard, xl);
        Order(u, yard, ship, xl);
        KitMissing(u, yard, xl);
        var q = ShipDealerService.Quote(u, yard, ship, xl)!;
        Assert.Equal("Höchstens 1 offener XL-Auftrag.", PlayerShipOrders.OrderIssue(u, yard, ship, q));
        string s = ModelOf(u, yard, SlotSize.S);
        KitMissing(u, yard, s); Order(u, yard, ship, s);
        KitMissing(u, yard, s); Order(u, yard, ship, s);
        KitMissing(u, yard, s);
        var q4 = ShipDealerService.Quote(u, yard, ship, s)!;
        Assert.Equal("Höchstens 3 offene Bauaufträge.", PlayerShipOrders.OrderIssue(u, yard, ship, q4));
        // Anzahlung muss in der Kasse liegen
        var v = World();
        var y2 = Yard(v); var sh2 = Docked(v, y2);
        KitMissing(v, y2, s);
        var q5 = ShipDealerService.Quote(v, y2, sh2, s)!;
        v.PlayerWallet.Credits = PlayerShipOrders.Deposit(v, q5.Price) - 1f;
        Assert.StartsWith("Anzahlung ", PlayerShipOrders.OrderIssue(v, y2, sh2, q5));
    }

    [Fact]
    public void Erinnerung_Nach4Stunden_Und_Fertigmeldung_Comms()
    {
        var u = World();
        var comms = new CommsSystem();
        comms.Attach(u);
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.S);
        var kit = KitMissing(u, yard, model);
        var ev = Capture(u);
        var o = Order(u, yard, ship, model);
        Steps(u, 57600 - 20);
        Assert.DoesNotContain(ev, e => e is PlayerShipOrderMissing);
        Steps(u, 40);
        var miss = Assert.Single(ev.OfType<PlayerShipOrderMissing>());
        Assert.Contains(u.Goods[kit].Name, miss.Text);
        Assert.Contains(u.Inbox, m => m.Kind == "shiporder_missing");
        Steps(u, 57600);
        Assert.Equal(2, ev.OfType<PlayerShipOrderMissing>().Count());
        yard.Stock(kit).Amount = o.Need[kit.Value];
        Steps(u, 300);
        Assert.Single(ev.OfType<PlayerShipOrderReady>());
        var msg = u.Inbox.Last(m => m.Kind == "shiporder_ready");
        Assert.StartsWith("Schiff fertig", CommsText.Describe(u, msg).Subject);
    }

    [Fact]
    public void WerftWeg_AnzahlungVollZurueck()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.S);
        KitMissing(u, yard, model);
        float cash = u.PlayerWallet.Credits;
        var o = Order(u, yard, ship, model);
        PlayerFleet.Undock(u, ship);
        u.RemoveStation(yard.Id, "test");
        Steps(u, 10);
        Assert.Empty(PlayerShipOrders.Of(u));
        Assert.Equal(cash, u.PlayerWallet.Credits, 1);
    }

    [Fact]
    public void Bauplan_InAuftrag()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.S);
        var m = u.ShipModels[model];
        var tmp = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
        u.AddShip(tmp);
        var bp = Blueprints.Save(u, tmp, "Auftragstest", out var bpMsg);
        Assert.True(bp is not null, bpMsg);
        var kit = KitMissing(u, yard, model);
        var r = Svc.Execute(u, yard, ship, new ServiceRequest(ShipDealerService.OrderKeyFor($"blueprint:{bp!.Id}"), default, 0f));
        Assert.True(r.Success, r.Message);
        var o = PlayerShipOrders.Of(u).Single();
        Assert.Equal(bp.Id, o.Blueprint);
        Assert.Contains("Auftragstest", o.Label);
    }

    [Fact]
    public void SpeichernLaden_MitLaufendemAuftrag_Bitgleich()
    {
        var u = World();
        var yard = Yard(u); var ship = Docked(u, yard);
        string model = ModelOf(u, yard, SlotSize.M);
        KitMissing(u, yard, model);
        var o = Order(u, yard, ship, model);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        var w = PlayerShipOrders.Of(v).Single();
        Assert.Equal(o.Price, w.Price);
        Assert.Equal(o.Escrow, w.Escrow);
        Assert.Equal(o.Fit, w.Fit);
        Assert.Equal(o.Size, w.Size);
        Assert.Equal(o.SuppliedUnits, w.SuppliedUnits);
        new SimulationRunner().Run(u, 600);
        new SimulationRunner().Run(v, 600);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void OhneAuftrag_NpcWeltBitgleich_SchalterAnAus()
    {
        var a = TestWorlds.DefaultOff(seed: 7);
        var b = TestWorlds.DefaultOff(seed: 7);
        b.Rules.PlayerShipOrders = false;
        new SimulationRunner().Run(a, 1500);
        new SimulationRunner().Run(b, 1500);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(b));
        Assert.Null(a.CapitalOrders);
    }
}
