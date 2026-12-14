using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;

namespace SpaceSim.Core.Simulation;

/// <summary>Bauauftrag: Spieler hat ein Schiff in Auftrag gegeben (Auftrag, Werft, Anzeigename, fester Preis, Anzahlung).</summary>
public sealed record PlayerShipOrderPlaced(int Order, StationId Yard, string Label, float Price, float Deposit) : SimEvent;
/// <summary>Bauauftrag: alle Teile reserviert und Platz frei — Montage beginnt.</summary>
public sealed record PlayerShipOrderAssemblyStarted(int Order, StationId Yard, string Label) : SimEvent;
/// <summary>Bauauftrag: Schiff fertig, wartet an der Werft auf Abholung (Restzahlung <paramref name="Rest"/>).</summary>
public sealed record PlayerShipOrderReady(int Order, StationId Yard, string Label, float Rest, string Text) : SimEvent;
/// <summary>Bauauftrag: nach <see cref="EconomyRules.PlayerOrderReminderTicks"/> fehlen noch Teile (Text nennt sie).</summary>
public sealed record PlayerShipOrderMissing(int Order, StationId Yard, string Label, string Text) : SimEvent;
/// <summary>Bauauftrag beendet ohne Schiff (Grund cancelled/yard_lost) mit Rückzahlung und Gebühr.</summary>
public sealed record PlayerShipOrderEnded(int Order, StationId Yard, string Label, string Reason, float Refund, float Fee, string Text) : SimEvent;
/// <summary>Bauauftrag abgeholt: Restzahlung gebucht, Schiff liegt im Hangar der Werft.</summary>
public sealed record PlayerShipOrderPickedUp(int Order, ShipId Ship, StationId Yard, float Rest) : SimEvent;

/// <summary>
/// Bauauftrag an der Werft (docs/SCHIFFE.md „Bauauftrag an der Werft“, Regel <see cref="EconomyRules.PlayerShipOrders"/>). Der Spieler bestellt ein Modell
/// (oder einen Bauplan), dessen Teile im Werftlager nicht vollständig liegen. Die Mechanik ist die der KI-Großkampfschiff-Aufträge (<see cref="CapitalOrders"/>,
/// gemeinsame Klasse <see cref="CapitalOrder"/> mit <see cref="CapitalOrder.Player"/>): Regalziele steigen um den Restbedarf (Händler liefern), vorhandene
/// Teile werden sofort reserviert, die Montage beginnt erst, wenn ALLE Teile reserviert sind und ein Platz frei ist — S/M auf einer Helling
/// (<see cref="ShipDealerConfig.Slipways"/>), L/XL im Großdock (<see cref="ShipDealerConfig.LargeDocks"/>, geteilt mit KI-Großkampfschiffen; wer zuerst
/// montiert, belegt es, der Zweite wartet). Wartende Aufträge sammeln schon Teile; nur die Montage braucht den Platz. Geld: Anzahlung beim Auftrag (gehalten),
/// Rest bei der Abholung zum festen Auftragspreis, beides geht dann an die Werft. Storno bis zum Montagebeginn: Anzahlung minus Gebühr zurück, Teile ins Regal.
/// Keine Zufallszahl, feste Reihenfolge (Auftrags-Id, Waren-Id).
/// </summary>
public static class PlayerShipOrders
{
    /// <summary>Alle Spieleraufträge in Auftragsreihenfolge.</summary>
    public static IReadOnlyList<CapitalOrder> Of(Universe u) =>
        u.CapitalOrders is { } st ? st.Orders.Where(o => o.IsPlayer).ToList() : Array.Empty<CapitalOrder>();

    /// <summary>Spieleraufträge an einer Werft.</summary>
    public static IReadOnlyList<CapitalOrder> AtYard(Universe u, StationId yard) => Of(u).Where(o => o.Yard == yard).ToList();

    public static CapitalOrder? Find(Universe u, int id) => u.CapitalOrders?.Orders.FirstOrDefault(o => o.Id == id && o.IsPlayer);

    /// <summary>Klassengröße eines Auftrags (KI: Klasse des Modells, Leviathan XL).</summary>
    public static SlotSize SizeOf(Universe u, CapitalOrder o) =>
        o.IsPlayer || o.IsDealer ? o.Size : u.ShipModels.TryGetValue(o.ModelKey, out var m) && u.ShipClasses.TryGetValue(m.ClassKey, out var c) ? c.Size : SlotSize.XL;

    /// <summary>L/XL montiert im Großdock, S/M auf einer Helling.</summary>
    public static bool IsLarge(SlotSize s) => s >= SlotSize.L;

    public static string PlaceName(bool large) => large ? "Großdock" : "Helling";

    /// <summary>Montageplätze der Station für diese Platzart (0 ohne Schiffshändler).</summary>
    public static int Capacity(Universe u, Station yard, bool large) =>
        u.StationTypes.TryGetValue(yard.TypeKey, out var t) && t.ShipDealer is { } cfg ? (large ? cfg.LargeDocks : cfg.Slipways) : 0;

    static bool Assembling(CapitalOrder o) => o.AssemblyStart >= 0 && o.ReadyTick < 0;

    /// <summary>Belegte Plätze dieser Art an der Werft (laufende Montagen, KI und Spieler).</summary>
    public static int Busy(Universe u, Station yard, bool large) =>
        u.CapitalOrders?.Orders.Count(o => o.Yard == yard.Id && Assembling(o) && IsLarge(SizeOf(u, o)) == large) ?? 0;

    /// <summary>Montagezeit (Ticks): Spieler je Klassengröße, KI <see cref="EconomyRules.CapitalAssemblyTicks"/>.</summary>
    public static int AssemblyTicks(Universe u, CapitalOrder o) => o.IsPlayer || o.IsDealer ? u.Rules.PlayerOrderAssemblyOf(o.Size) : u.Rules.CapitalAssemblyTicks;

    /// <summary>
    /// Muss ein vollständiger KI-Auftrag warten? Nur, wenn ein Spielerauftrag an dieser Werft im selben Platz montiert und alle Plätze belegt sind —
    /// KI-Aufträge untereinander behalten die alte Regel (ohne Spieleraufträge bleibt die NPC-Welt bitgleich).
    /// </summary>
    public static bool BlocksNpc(Universe u, Station yard, CapitalOrder npc)
    {
        if (u.CapitalOrders is not { } st || !st.Orders.Any(o => o.IsPlayer)) return false;
        bool large = IsLarge(SizeOf(u, npc));
        if (!st.Orders.Any(o => o.IsPlayer && o.Yard == yard.Id && Assembling(o) && IsLarge(o.Size) == large)) return false;
        return Busy(u, yard, large) >= Math.Max(1, Capacity(u, yard, large));
    }

    /// <summary>
    /// Wartende, vollständige Aufträge derselben Platzart an dieser Werft, die vor diesem kamen (Warteschlange nach Auftrags-Id). Schiffshändler-Bestellungen
    /// kommen nach allen anderen: sie zählen nie vor einem Spieler-/KI-Auftrag, vor ihnen zählen alle anderen wartenden.
    /// </summary>
    public static int Ahead(Universe u, CapitalOrder o)
    {
        bool large = IsLarge(SizeOf(u, o));
        return u.CapitalOrders?.Orders.Count(x => x != o && x.Yard == o.Yard && x.AssemblyStart < 0 && IsLarge(SizeOf(u, x)) == large && x.MaterialComplete
            && (o.IsDealer ? !x.IsDealer || x.Id < o.Id : !x.IsDealer && x.Id < o.Id)) ?? 0;
    }

    internal static bool CanStart(Universe u, Station yard, CapitalOrder o)
    {
        bool large = IsLarge(o.Size);
        return Busy(u, yard, large) < Capacity(u, yard, large) && Ahead(u, o) == 0;
    }

    /// <summary>Anzahlung für einen Auftragspreis.</summary>
    public static float Deposit(Universe u, float price) => MathF.Round(price * Math.Clamp(u.Rules.PlayerOrderDepositShare, 0f, 1f));

    /// <summary>Restzahlung bei der Abholung (fester Preis minus gehaltene Anzahlung).</summary>
    public static float Rest(CapitalOrder o) => MathF.Max(0f, o.Price - o.Escrow);

    /// <summary>Stornogebühr (Anteil am Auftragspreis, höchstens die Anzahlung).</summary>
    public static float CancelFee(Universe u, CapitalOrder o) => MathF.Min(o.Escrow, MathF.Round(o.Price * MathF.Max(0f, u.Rules.PlayerOrderCancelFeeShare)));

    static Ship? Buyer(Universe u) => u.Ships.GetValueOrDefault(u.PlayerShip);

    /// <summary>
    /// Kann der Spieler dieses Angebot in Auftrag geben? null = ja, sonst der Grund. Nur wenn Teile fehlen (sonst Sofortkauf), Modell erforscht, die Station
    /// einen Platz der Größe hat, höchstens <see cref="EconomyRules.PlayerOrderMax"/> offene (davon <see cref="EconomyRules.PlayerOrderMaxXl"/> XL) und die
    /// Anzahlung in der Kasse liegt. Rein.
    /// </summary>
    public static string? OrderIssue(Universe u, Station yard, Ship buyer, ShipQuote q)
    {
        if (!u.Rules.PlayerShipOrders) return "Bauaufträge gibt es hier nicht.";
        if (!buyer.IsPlayer) return "Nur der Spieler gibt Bauaufträge.";
        if (Trading.TradeActions.PersonRefusal(u, buyer, yard) is { } refused) return refused;   // Fehlerrunde: gesucht/Krieg → keine Bauaufträge
        if (q.Locked is { } locked) return $"{q.Model.Name}: {locked}.";
        if (q.Missing.Count == 0) return "Alle Teile im Lager — sofort kaufen.";
        if (yard.IsBuildSite || yard.Condition is { Disabled: true }) return "Die Werft ist außer Betrieb.";
        bool large = IsLarge(q.Class.Size);
        if (Capacity(u, yard, large) <= 0) return large ? "Diese Station hat kein Großdock für L/XL." : "Diese Station hat keine Helling.";
        var mine = Of(u).Where(o => o.Player == buyer.Owner).ToList();
        if (mine.Count >= u.Rules.PlayerOrderMax) return $"Höchstens {u.Rules.PlayerOrderMax} offene Bauaufträge.";
        if (q.Class.Size == SlotSize.XL && mine.Count(o => o.Size == SlotSize.XL) >= u.Rules.PlayerOrderMaxXl)
            return $"Höchstens {u.Rules.PlayerOrderMaxXl} offener XL-Auftrag.";
        float dep = Deposit(u, q.Price);
        if (u.WalletOf(buyer).Credits < dep) return $"Anzahlung {dep:0} Cr nötig.";
        return null;
    }

    /// <summary>
    /// Gibt den Auftrag auf (Aufrufer hat <see cref="OrderIssue"/> geprüft): Preis fest, Anzahlung aus der Kasse in die Treuhand des Auftrags, vorhandene Teile
    /// sofort reserviert, Regalziele um den Rest gehoben; ist schon alles da (Rest beim Reservieren), beginnt die Montage sofort, wenn ein Platz frei ist.
    /// </summary>
    public static CapitalOrder Place(Universe u, Station yard, Ship buyer, ShipQuote q)
    {
        float dep = Deposit(u, q.Price);
        var o = new CapitalOrder
        {
            Player = buyer.Owner, Yard = yard.Id, ModelKey = q.Model.Key, Fit = new List<string?>(q.Fit), Blueprint = q.Blueprint?.Id ?? 0,
            Label = q.Blueprint is { } bp ? $"Bauplan „{bp.Name}“ ({q.Model.Name})" : q.Model.Name, Size = q.Class.Size,
            Price = q.Price, Escrow = dep, Placed = u.Tick, Expires = long.MaxValue,
        };
        foreach (var n in q.Materials) o.Need[n.Good.Value] = n.Units;
        var state = CapitalOrderState.Of(u);
        o.Id = state.NextId++;
        state.Orders.Add(o);
        using (MoneyScope.Enter(u.WalletOf(buyer), MoneyCat.Order)) u.WalletOf(buyer).Credits -= dep;
        u.Events.Publish(new PlayerShipOrderPlaced(o.Id, yard.Id, o.Label, o.Price, dep));
        Work(u, yard, o);
        return o;
    }

    /// <summary>Teile reservieren, Montage starten wenn möglich, Regalziele setzen (gemeinsame Regeln aus <see cref="CapitalOrders"/>).</summary>
    static void Work(Universe u, Station yard, CapitalOrder o)
    {
        bool complete = CapitalOrders.Reserve(u, yard, o);
        if (complete && CanStart(u, yard, o))
        {
            o.AssemblyStart = u.Tick;
            u.Events.Publish(new PlayerShipOrderAssemblyStarted(o.Id, yard.Id, o.Label));
        }
        CapitalOrders.Raise(u, yard, o);
        if (!complete)
        {
            long since = o.Reminded > 0 ? o.Reminded : o.Placed;
            if (u.Rules.PlayerOrderReminderTicks > 0 && u.Tick - since >= u.Rules.PlayerOrderReminderTicks)
            {
                o.Reminded = u.Tick;
                u.Events.Publish(new PlayerShipOrderMissing(o.Id, yard.Id, o.Label,
                    $"Bauauftrag {o.Label} an {yard.Name}: es fehlen noch {MissingText(u, o)} (Teile {PartsText(o)})."));
            }
        }
    }

    /// <summary>Ein Durchlauf aller Spieleraufträge (Auftrags-Id-Reihenfolge).</summary>
    public static void Step(Universe u)
    {
        if (u.CapitalOrders is not { } st || st.Orders.Count == 0) return;
        foreach (var o in st.Orders.ToList()) if (o.IsPlayer) Advance(u, o);
    }

    static void Advance(Universe u, CapitalOrder o)
    {
        if (!u.Stations.TryGetValue(o.Yard, out var yard) || yard.IsBuildSite) { End(u, o, "yard_lost", 0f); return; }
        if (o.ReadyTick >= 0) return;
        if (yard.Condition is { Disabled: true }) return;   // außer Gefecht: Auftrag ruht
        if (o.AssemblyStart < 0) { Work(u, yard, o); return; }
        if (u.Tick - o.AssemblyStart < AssemblyTicks(u, o)) return;
        o.ReadyTick = u.Tick;
        CapitalOrders.Lower(u, yard, o);
        float rest = Rest(o);
        u.Events.Publish(new PlayerShipOrderReady(o.Id, yard.Id, o.Label, rest,
            $"{o.Label} ist an {yard.Name} fertig — abholbereit, Restzahlung {rest:0} Cr."));
    }

    /// <summary>Storno möglich? null = ja (Montage noch nicht begonnen).</summary>
    public static string? CancelIssue(Universe u, CapitalOrder? o)
    {
        if (o is null) return "Bauauftrag unbekannt.";
        if (o.ReadyTick >= 0) return "Das Schiff ist fertig — abholen statt stornieren.";
        if (o.AssemblyStart >= 0) return "Die Montage läuft — Storno nicht mehr möglich.";
        return null;
    }

    /// <summary>
    /// Eigenlieferung (Hook aus <see cref="Trading.PlayerLedger.BookSale"/>, jede Spieler-Verkaufsbuchung): verkauft der Auftraggeber (oder ein Schiff seines
    /// Akteurs) an diese Werft eine Ware, die ein offener, noch nicht montierter Auftrag von ihm braucht, merkt sich der erste solche Auftrag Einheiten und Erlös.
    /// Ohne Spieleraufträge nichts (NPC-Welt unverändert).
    /// </summary>
    public static void NoteSupply(Universe u, Ship ship, Station st, GoodId good, float units, float revenue)
    {
        if (u.CapitalOrders is not { } state || units <= 0f) return;
        foreach (var o in state.Orders)
        {
            if (!o.IsPlayer || o.Player != ship.Owner || o.Yard != st.Id || o.AssemblyStart >= 0 || !o.Need.ContainsKey(good.Value)) continue;
            o.SuppliedUnits[good.Value] = o.SuppliedUnits.GetValueOrDefault(good.Value) + units;
            o.SuppliedValue[good.Value] = o.SuppliedValue.GetValueOrDefault(good.Value) + MathF.Max(0f, revenue);
            return;
        }
    }

    /// <summary>
    /// Rückforderung beim Storno (Lücke „fehlende Teile selbst an die Werft verkaufen, dann stornieren“): für jede Ware der Erlös der selbst gelieferten Einheiten,
    /// höchstens so viele wie der Auftrag von der Ware braucht (anteilig nach Durchschnittspreis). Diese Teile gehörten zum eigenen Auftrag — beim Storno bleiben sie im Werftregal,
    /// bezahlt werden sie nicht noch einmal. Ehrlicher Storno (nichts selbst geliefert): 0.
    /// </summary>
    public static float CancelClawback(CapitalOrder o)
    {
        float claw = 0f;
        foreach (var (g, units) in o.SuppliedUnits)
        {
            if (units <= 0f) continue;
            float n = MathF.Min(units, o.Need.GetValueOrDefault(g));   // höchstens der Bedarf des Auftrags (auch noch nicht reservierte: Storno im selben Takt)
            claw += o.SuppliedValue.GetValueOrDefault(g) * n / units;
        }
        return claw;
    }

    /// <summary>Was ein Storno jetzt zurückzahlt (Anzahlung − Gebühr − Rückforderung, nie unter 0; den Rest der Rückforderung zahlt die Kasse).</summary>
    public static float CancelRefund(Universe u, CapitalOrder o) => MathF.Max(0f, o.Escrow - CancelFee(u, o) - CancelClawback(o));

    /// <summary>
    /// Storno: Teile zurück ins Regal, Anzahlung minus Gebühr minus Rückforderung selbst gelieferter Teile zurück in die Kasse (übersteigt die Rückforderung
    /// die Anzahlung, zahlt die Kasse den Rest, höchstens bis 0), Gebühr und Rückforderung an die Werft. Aufrufer hat <see cref="CancelIssue"/> geprüft.
    /// Rückgabe: Saldo für die Kasse (negativ = Nachzahlung).
    /// </summary>
    public static float Cancel(Universe u, CapitalOrder o) => End(u, o, "cancelled", CancelFee(u, o), CancelClawback(o));

    static float End(Universe u, CapitalOrder o, string reason, float fee, float claw = 0f)
    {
        var yard = u.Stations.GetValueOrDefault(o.Yard);
        CapitalOrders.ReleaseParts(u, yard, o);
        if (yard is null) { fee = 0f; claw = 0f; }
        fee = MathF.Min(fee, o.Escrow);
        float back = o.Escrow - fee - claw;   // < 0: Nachzahlung aus der Kasse
        var a = u.Actors.GetValueOrDefault(o.Player);
        if (back < 0f) back = -MathF.Min(-back, MathF.Max(0f, a?.Treasury.Credits ?? 0f));
        float toYard = o.Escrow - back;
        if (yard is not null) yard.Credits += toYard;
        if (a is not null) using (MoneyScope.Enter(a.Treasury, MoneyCat.Order)) a.Treasury.Credits += back;
        float refund = back;
        o.Escrow = 0f;
        u.CapitalOrders?.Orders.Remove(o);
        string where = yard?.Name ?? "der Werft";
        string text = reason == "cancelled"
            ? (claw > 0f
                ? $"Bauauftrag {o.Label} storniert — {(refund >= 0f ? $"{refund:0} Cr zurück" : $"{-refund:0} Cr nachgezahlt")} (Gebühr {fee:0} Cr, selbst gelieferte Teile {claw:0} Cr zurückgefordert), Teile bleiben im Regal."
                : $"Bauauftrag {o.Label} storniert — {refund:0} Cr zurück (Gebühr {fee:0} Cr), Teile zurück ins Regal.")
            : $"Bauauftrag {o.Label}: {where} gibt es nicht mehr — Anzahlung {refund:0} Cr zurück.";
        u.Events.Publish(new PlayerShipOrderEnded(o.Id, o.Yard, o.Label, reason, refund, fee, text));
        return refund;
    }

    /// <summary>Ist die Person an dieser Werft (angedockt im aktiven Schiff oder zu Fuß dort)?</summary>
    public static bool InPerson(Universe u, StationId yard) =>
        u.PlayerOnFoot ? u.PlayerAtStation == yard : Buyer(u) is { } s && s.DockedAt == yard && s.Transit is null;

    /// <summary>
    /// Abholung möglich? null = ja. Fertig, Werft da und in Betrieb, Restzahlung in der Kasse; aus der Ferne nur innerhalb der Befehlskapazität
    /// (<see cref="ShipyardWarning.OverCapacity"/>) — sonst persönlich an der Werft.
    /// </summary>
    public static string? PickupIssue(Universe u, CapitalOrder? o, bool inPerson)
    {
        if (o is null) return "Bauauftrag unbekannt.";
        if (o.ReadyTick < 0) return "Das Schiff ist noch nicht fertig.";
        if (!u.Stations.TryGetValue(o.Yard, out var yard)) return "Die Werft gibt es nicht mehr.";
        if (yard.Condition is { Disabled: true }) return "Die Werft ist außer Gefecht.";
        if (!u.Actors.TryGetValue(o.Player, out var a)) return "Auftraggeber unbekannt.";
        if (o.Player == u.PlayerActor && Trading.TradeActions.PlayerRefusal(u, yard) is { } refused) return refused;   // Fehlerrunde: gesucht/Krieg → keine Abholung (Storno bleibt erlaubt)
        float rest = Rest(o);
        if (a.Treasury.Credits < rest) return $"Restzahlung {rest:0} Cr nötig.";
        if (!inPerson && ShipyardWarning.OverCapacity(u, o.Player)) return "Über der Befehlskapazität — persönlich an der Werft abholen.";
        return null;
    }

    /// <summary>
    /// Abholung (Aufrufer hat <see cref="PickupIssue"/> geprüft): Restzahlung aus der Kasse, Anzahlung und Rest an die Werft, das Schiff entsteht angedockt im
    /// Hangar der Werft (Spielerbesitz, Heimat = Werft, Standard-Güteklasse). Die Person steigt nicht ein (wie beim Kauf; Hangar oder Fernwechsel).
    /// </summary>
    public static Ship? Pickup(Universe u, CapitalOrder o)
    {
        if (!u.Stations.TryGetValue(o.Yard, out var yard) || !u.Actors.TryGetValue(o.Player, out var a)
            || !u.ShipModels.TryGetValue(o.ModelKey, out var model) || !u.ShipClasses.TryGetValue(model.ClassKey, out var cls)) return null;
        float rest = Rest(o);
        using (MoneyScope.Enter(a.Treasury, MoneyCat.Order)) a.Treasury.Credits -= rest;
        yard.Credits += o.Escrow + rest;
        o.Escrow = 0f;
        u.CapitalOrders?.Orders.Remove(o);
        var id = u.NewShipId();
        var ship = ShipPurchase.Create(u, id, model.Key, cls.Slots, o.Fit ?? model.Fit, ShipRole.Player, Controller.Player, o.Player, yard, 0f);
        ship.HomeBase = yard.Id;
        u.AddShip(ship);
        u.Events.Publish(new ShipPurchased(id, yard.Id, model.Key, o.Price));
        u.Events.Publish(new PlayerShipOrderPickedUp(o.Id, id, yard.Id, rest));
        return ship;
    }

    // ── Anzeige (rein) ──

    /// <summary>„7/12“: reservierte und benötigte Teile (Einheiten).</summary>
    public static string PartsText(CapitalOrder o) => $"{(int)MathF.Floor(o.ReservedTotal + 1e-3f)}/{(int)MathF.Round(o.NeedTotal)}";

    /// <summary>Was noch fehlt: „3× Laserkanone M, 1× Reaktor M“ (Waren-Id-Reihenfolge).</summary>
    public static string MissingText(Universe u, CapitalOrder o) => string.Join(", ", o.Need
        .Select(kv => (Good: new GoodId(kv.Key), Miss: kv.Value - o.Reserved.GetValueOrDefault(kv.Key)))
        .Where(x => x.Miss > 1e-4f)
        .Select(x => $"{MathF.Ceiling(x.Miss - 1e-3f):0}× {(u.Goods.TryGetValue(x.Good, out var g) ? g.Name : "?")}"));

    /// <summary>Zustand: „Teile 7/12“ → „Teile 12/12 — wartet auf Helling (Platz 2)“ → „Montage 2:30“ → „abholbereit — Restzahlung X Cr“.</summary>
    public static string Status(Universe u, CapitalOrder o)
    {
        if (o.ReadyTick >= 0) return $"abholbereit — Restzahlung {Rest(o):0} Cr";
        if (o.AssemblyStart >= 0) return $"Montage {Missions.MissionRules.Rest(AssemblyTicks(u, o) - (u.Tick - o.AssemblyStart))}";
        if (o.MaterialComplete) return $"Teile {PartsText(o)} — wartet auf {PlaceName(IsLarge(o.Size))} (Platz {Ahead(u, o) + 1})";
        return $"Teile {PartsText(o)}";
    }

    /// <summary>Zeile für „Besitz“: „Bauauftrag: Falke an Werft Delta — Teile 7/12“.</summary>
    public static string Line(Universe u, CapitalOrder o) =>
        $"Bauauftrag: {o.Label} an {(u.Stations.TryGetValue(o.Yard, out var y) ? y.Name : "?")} — {Status(u, o)}";
}

/// <summary>Bauauftrag an der Werft: Spieleraufträge (Reservieren, Montage, Fertigmeldung, Erinnerung) im Sicherheitsmodul nach den KI-Aufträgen. Ohne Auftrag nichts.</summary>
public sealed class PlayerShipOrderSystem : ISimSystem
{
    public const int Interval = 10;
    public void Step(Universe u, int dt) => PlayerShipOrders.Step(u);
}
