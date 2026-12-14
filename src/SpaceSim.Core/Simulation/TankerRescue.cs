using SpaceSim.Core.Comms;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>Tankerrettung: ein Tanker ist zu einem gestrandeten Schiff aufgebrochen (Art: eigener Tanker oder Minizisterne der Raffinerie).</summary>
public sealed record RescueDispatched(ShipId Tanker, ShipId Target, bool Station, int Jumps, int EtaTicks) : SimEvent;
/// <summary>Tankerrettung: der Einsatz ist zu Ende (Grund: full = Tank voll, empty = Tanker leer, timeout = Schiff stand nicht still, funds = kein Geld, lost = Ziel weg).</summary>
public sealed record RescueFinished(ShipId Tanker, ShipId Target, string Reason) : SimEvent;

/// <summary>Anzeige für das HUD: wo steht die Rettung eines Schiffs? Phase 0 = Anflug, 1 = am Ziel (tankt oder wartet auf Stillstand), 2 = Rückflug.</summary>
public sealed record RescueStatus(ShipId Tanker, string TankerName, bool Station, int Phase, int Jumps, int EtaTicks, bool NeedsStop, float TankPercent);

/// <summary>Ein möglicher Retter samt Anflug (für Vorschau und Einsatz).</summary>
public sealed record RescuePlan(Ship Tanker, bool Station, GoodId Fuel, int Jumps, int EtaTicks, float EstimatedCost);

/// <summary>Ergebnis eines Rufs: Erfolg, Meldung, Art (Retter eingesetzt?).</summary>
public sealed record RescueCall(bool Success, string Message, bool Dispatched);

/// <summary>
/// Tankerrettung (docs/FLOTTEN.md Abschnitt 21), reine Regeln: Retter wählen, Einsatz geben, Tanken mit Rate und Stillstand. Ohne
/// <see cref="EconomyRules.TankerRescue"/> bleibt alles beim Alten (Notruf kauft sofort, der Versorger gibt sofort ab). Kein Zufall, feste Id-Reihenfolge.
/// </summary>
public static class TankerRescue
{
    /// <summary>Mindestmenge, die ein eigener Tanker vom passenden Treibstoff an Bord haben muss (Einheiten).</summary>
    public const float MinCargo = 5f;

    public static bool Active(Universe u) => u.Rules.TankerRescue && Refuel.Active(u);

    /// <summary>Tankrate des Spenders je Tick (Einheiten): nach Größe seiner Klasse, Regelwert je Sekunde ÷ Takt.</summary>
    public static float RatePerTick(Universe u, Ship giver)
    {
        var size = u.ShipModels.TryGetValue(giver.ModelKey, out var m) && u.ShipClasses.TryGetValue(m.ClassKey, out var c) ? c.Size : SlotSize.S;
        float perSecond = size switch { SlotSize.M => u.Rules.TankerRateM, SlotSize.L => u.Rules.TankerRateL, SlotSize.XL => u.Rules.TankerRateXl, _ => u.Rules.TankerRateS };
        return perSecond / SimClock.TicksPerSecond;
    }

    /// <summary>Steht das Schiff still? Das aktive Schiff im Flug nach <see cref="Universe.PlayerSpeed"/>, alle anderen, wenn sie nicht reisen.</summary>
    public static bool Still(Universe u, Ship s)
    {
        if (s.Transit is not null) return false;
        if (s.Id == u.PlayerShip && s.DockedAt.Value == 0 && !u.PlayerOnFoot) return u.PlayerSpeed <= u.Rules.TankerStillSpeed;
        return true;
    }

    /// <summary>Liegen die Schiffe nah genug (gleicher Sektor, Abstand höchstens <see cref="EconomyRules.TankerTransferRange"/>, oder an derselben Station angedockt)?</summary>
    public static bool InRange(Universe u, Ship a, Ship b, float range = 0f) =>
        a.Transit is null && b.Transit is null && a.Sector == b.Sector
        && (a.DockedAt.Value != 0 && a.DockedAt == b.DockedAt || Vec2.Distance(a.Position, b.Position) <= (range > 0f ? range : u.Rules.TankerTransferRange));

    /// <summary>Welcher Treibstoff des Spenders passt in den Tank des Ziels (erste Sorte des Ziels, die der Spender in ≥ <paramref name="min"/> Einheiten hat)? null = keiner.</summary>
    public static GoodId? FuelFor(Ship target, Ship giver, float min = 0.01f)
    {
        foreach (var f in target.Stats.FuelTypes)
            if (giver.Cargo.GetValueOrDefault(f.Good) >= min) return f.Good;
        return null;
    }

    /// <summary>Gestrandet: Tank leer, Antrieb mit Tank, nicht unterwegs, nicht an einer Station angedockt (dort tankt es von selbst).</summary>
    public static bool IsStranded(Universe u, Ship s) =>
        Active(u) && s.Stats.FuelCapacity > 0f && s.Stats.FuelTypes.Count > 0 && s.TotalFuel < 0.5f && s.Transit is null && s.DockedAt.Value == 0 && !s.IsDerelict;

    /// <summary>Läuft schon eine Rettung für dieses Ziel? Liefert den Tanker.</summary>
    public static Ship? RescuerOf(Universe u, ShipId target)
    {
        foreach (var s in u.ShipsById()) if (s.Command is RescueCommand r && r.Target == target) return s;
        return null;
    }

    /// <summary>Verschiebt Treibstoff vom Laderaum des Spenders in den Tank des Ziels (≤ <paramref name="amount"/>); liefert die bewegte Menge.</summary>
    public static float Pump(Ship giver, Ship target, GoodId good, float amount)
    {
        float n = MathF.Min(MathF.Min(amount, giver.Cargo.GetValueOrDefault(good)), target.FuelSpace);
        if (n <= 0.0001f) return 0f;
        float left = giver.Cargo.GetValueOrDefault(good) - n;
        if (left <= 0.001f) giver.Cargo.Remove(good); else giver.Cargo[good] = left;
        target.Fuel[good] = target.FuelAmount(good) + n;
        return n;
    }

    // ───────── Retter wählen ─────────

    static (int Jumps, int Eta) Route(Universe u, Ship tanker, Ship target)
    {
        float t = Travel.Estimate(u, tanker.Sector, tanker.Position, target.Sector, target.Position, tanker);
        var route = tanker.Sector == target.Sector ? null : u.FindRoute(tanker.Sector, target.Sector, GateAccess.ProfileOf(u, tanker));
        return (route?.Count ?? 0, float.IsPositiveInfinity(t) ? int.MaxValue : (int)MathF.Ceiling(t));
    }

    /// <summary>Kann der Tanker das Ziel erreichen (Sektor erreichbar, Tank reicht bis dorthin)?</summary>
    static bool CanReach(Universe u, Ship tanker, Ship target)
    {
        if (!OrderMove.Reachable(u, tanker, target.Sector)) return false;
        if (tanker.Stats.FuelCapacity <= 0f) return true;
        float dist = Travel.EstimateDistance(u, tanker.Sector, tanker.Position, target.Sector, target.Position, tanker);
        return float.IsFinite(dist) && tanker.TotalFuel >= Refuel.Consumption(tanker, dist) * 1.1f;
    }

    /// <summary>Der nächste eigene Tanker (Besitzer des Ziels, trägt passenden Treibstoff, nicht selbst in Not): kürzeste Anflugzeit, dann Id.</summary>
    public static RescuePlan? OwnPlan(Universe u, Ship target)
    {
        RescuePlan? best = null;
        foreach (var s in u.ShipsById())
        {
            if (s.Id == target.Id || s.Owner != target.Owner || s.Role == ShipRole.Tanker || s.Id == u.PlayerShip || s.IsDerelict || s.Command is RescueCommand) continue;
            if (u.Fights.IsEngaged(s.Id) || s.Emergency || s.Transit is not null && s.Command is null) continue;
            if (FuelFor(target, s, MinCargo) is not { } fuel || !CanReach(u, s, target)) continue;
            var (jumps, eta) = Route(u, s, target);
            if (eta == int.MaxValue || best is not null && eta >= best.EtaTicks) continue;
            best = new RescuePlan(s, false, fuel, jumps, eta, 0f);
        }
        return best;
    }

    /// <summary>Die nächste Minizisterne einer Raffinerie (wartet zu Hause, ihr Treibstoff passt, Lager ≥ 10 Einheiten): kürzeste Anflugzeit, dann Id.</summary>
    public static RescuePlan? StationPlan(Universe u, Ship target)
    {
        RescuePlan? best = null;
        foreach (var s in u.ShipsById())
        {
            if (s.Role != ShipRole.Tanker || s.Command is not null || s.DockedAt.Value == 0 || s.DockedAt != s.HomeBase || u.Fights.IsEngaged(s.Id)) continue;
            if (!u.Stations.TryGetValue(s.HomeBase, out var home) || home.IsBuildSite) continue;
            if (AtWarWith(u, home, target)) continue;   // Fehlerrunde 2 (6): keine Rettung durch die Raffinerie einer Kriegsgegnerin
            GoodId? fuel = null;
            foreach (var f in target.Stats.FuelTypes)
                if (home.Market.TryGetValue(f.Good, out var e) && e.Amount >= 10f && e.Price > 0f) { fuel = f.Good; break; }
            if (fuel is null || !CanReach(u, s, target)) continue;
            var (jumps, eta) = Route(u, s, target);
            if (eta == int.MaxValue || best is not null && eta >= best.EtaTicks) continue;
            float units = MathF.Min(target.FuelSpace, MathF.Min(home.Market[fuel.Value].Amount, s.Stats.Cargo));
            float cost = u.Rules.TankerCallFee + units * MathF.Min(home.Market[fuel.Value].Price * u.Rules.TankerPriceFactor, u.Goods[fuel.Value].BasePrice * u.Rules.TankerPriceCap);
            best = new RescuePlan(s, true, fuel.Value, jumps, eta, cost);
        }
        return best;
    }

    /// <summary>Fehlerrunde 2 (6): Steht die Fraktion der Raffinerie im Krieg mit der Fraktion des Ziels?</summary>
    internal static bool AtWarWith(Universe u, Station home, Ship target) =>
        u.Wars.Count > 0 && u.FactionOf(home.Owner) is { } hf && u.FactionOf(target.Owner) is { } tf && Wars.AtWar(u, hf, tf);

    static string Name(Universe u, Ship s) => u.ShipModels.TryGetValue(s.ModelKey, out var m) ? m.Name : $"#{s.Id.Value}";

    /// <summary>Text „Zisterne unterwegs · 3 Sprünge · ~4 min“.</summary>
    public static string DispatchText(Universe u, RescuePlan p)
    {
        string name = p.Station ? (u.Stations.TryGetValue(p.Tanker.HomeBase, out var h) ? $"Minizisterne ({h.Name})" : "Minizisterne") : Name(u, p.Tanker);
        string jumps = p.Jumps == 0 ? "im Sektor" : p.Jumps == 1 ? "1 Sprung" : $"{p.Jumps} Sprünge";
        float min = p.EtaTicks / (float)SimClock.TicksPerSecond / 60f;
        string cost = p.Station ? $" · ca. {p.EstimatedCost:0} Cr" : "";
        return $"{name} unterwegs · {jumps} · ~{MathF.Max(1f, MathF.Round(min)):0} min{cost} — Schiff anhalten (Schub 0), bis getankt ist";
    }

    /// <summary>Wer würde jetzt kommen (eigener Tanker zuerst, mit <paramref name="allowStation"/> sonst die Minizisterne)? null = niemand.</summary>
    public static RescuePlan? Plan(Universe u, Ship target, bool allowStation = true) => OwnPlan(u, target) ?? (allowStation ? StationPlan(u, target) : null);

    /// <summary>Warum ein Ruf für dieses Schiff nicht geht (null = möglich).</summary>
    public static string? CallIssue(Universe u, Ship target)
    {
        if (!Active(u)) return "Tankerrettung ist in dieser Welt abgeschaltet.";
        if (target.Owner != u.PlayerActor) return "Nur eigene Schiffe rufen einen Tanker.";
        if (target.Stats.FuelCapacity <= 0f || target.Stats.FuelTypes.Count == 0) return "Kein Treibstoffantrieb an Bord.";
        if (target.TotalFuel >= 0.5f) return "Tank ist nicht leer – kein Notruf nötig.";
        if (target.DockedAt.Value != 0) return "Angedockt – an der Station tanken.";
        if (RescuerOf(u, target.Id) is { } r) return $"Ein Tanker ({Name(u, r)}) ist schon unterwegs.";
        return null;
    }

    /// <summary>
    /// Ruf nach Hilfe: eigener Tanker, sonst (mit <paramref name="allowStation"/>) die nächste Minizisterne. Ohne Retter und mit
    /// <paramref name="allowFallback"/> (nur das aktive Schiff im Flug) der alte Sofort-Notruf zum doppelten Preis als letzte Rettung.
    /// </summary>
    public static RescueCall Call(Universe u, Ship target, bool allowStation = true, bool allowFallback = false)
    {
        if (CallIssue(u, target) is { } issue) return new RescueCall(false, issue, false);
        var plan = Plan(u, target, allowStation);
        if (plan is null)
        {
            if (!allowFallback || !u.Rules.TankerNotrufFallback)
                return new RescueCall(false, "Kein Tanker erreichbar (kein eigenes Schiff mit passendem Treibstoff, keine Raffinerie in Reichweite).", false);
            var r = Refuel.PlayerEmergency(u, target);
            return new RescueCall(r.Success, "Kein Tanker erreichbar – letzte Rettung: " + r.Message, false);
        }
        var cmd = new RescueCommand(target.Id, plan.Station ? null : plan.Tanker.Command);
        Assign(u, plan.Tanker, cmd);
        u.Events.Publish(new RescueDispatched(plan.Tanker.Id, target.Id, plan.Station, plan.Jumps, plan.EtaTicks));
        return new RescueCall(true, DispatchText(u, plan), true);
    }

    /// <summary>Gibt den Befehl am Befehlsmodul vorbei: ohne Kapazitätsprüfung (eine Rettung ist kein neuer Dauerbefehl), alter Befehl wird vom Ausführer gestoppt.</summary>
    internal static void Assign(Universe u, Ship ship, ShipCommand cmd)
    {
        var ex = OrderExecutors.Default;
        if (ship.Command is { } old && ex.TryGet(old.Kind, out var oldEx) && !ship.Emergency) oldEx.Stop(u, ship, old);
        ship.Emergency = false;
        ship.Command = cmd;
        ship.CommandSince = u.Tick;
        ship.CommandStep = 0;
        if (ex.TryGet(cmd.Kind, out var e)) e.Start(u, ship, cmd);
        u.Events.Publish(new CommandGiven(ship.Id, cmd.Kind, e?.Describe(u, ship, cmd) ?? cmd.Kind));
    }

    /// <summary>Anzeige für das HUD des gestrandeten Schiffs (null = keine Rettung läuft).</summary>
    public static RescueStatus? StatusOf(Universe u, Ship target)
    {
        if (RescuerOf(u, target.Id) is not { } t || t.Command is not RescueCommand c) return null;
        var (jumps, eta) = c.Phase is 0 or 3 ? Route(u, t, target) : (0, 0);
        bool near = InRange(u, t, target);
        float pct = target.Stats.FuelCapacity > 0f ? 100f * target.TotalFuel / target.Stats.FuelCapacity : 0f;
        return new RescueStatus(t.Id, Name(u, t), t.Role == ShipRole.Tanker, c.Phase == 3 ? 0 : c.Phase, jumps, eta == int.MaxValue ? 0 : eta,
            c.Phase == 1 && near && !Still(u, target), pct);
    }

    /// <summary>Beschreibt <see cref="StatusOf"/> kurz fürs HUD („Zisterne unterwegs · 3 Sprünge · ~4 min“, „Tanken 40 %“, „Bitte anhalten – Tanker wartet“).</summary>
    public static string StatusText(Universe u, RescueStatus s)
    {
        if (s.Phase == 0)
        {
            string jumps = s.Jumps == 0 ? "im Sektor" : s.Jumps == 1 ? "1 Sprung" : $"{s.Jumps} Sprünge";
            return $"{s.TankerName} unterwegs · {jumps} · ~{MathF.Max(1f, MathF.Round(s.EtaTicks / (float)SimClock.TicksPerSecond / 60f)):0} min";
        }
        if (s.NeedsStop) return "Bitte anhalten (Schub 0) – Tanker wartet";
        return $"Tanken {s.TankPercent:0} %";
    }
}

/// <summary>
/// Tankerrettung: Ausführer des Befehls „Retten“. Phase 0 Anflug (auch über Tore), Phase 1 am Ziel: wartet auf Stillstand beider Schiffe und tankt mit
/// der Rate der Spenderklasse; eine Minizisterne kassiert Einsatzpauschale und Treibstoffpreis (Marktpreis × Faktor) von der Kasse des Ziels und fliegt
/// danach nach Hause (Phase 2, lädt den Rest zurück ins Lager); ein eigener Tanker nimmt seinen früheren Befehl wieder auf.
/// </summary>
public sealed class RescueExecutor : IOrderExecutor
{
    public string Kind => CommandKinds.Rescue;
    public Capability Needs => Capability.Cargo;
    public bool ForPlayer => false;   // nicht im Befehlsraster: Rettung wird über den Notruf/Funk gegeben

    public string? Check(Universe u, Ship ship, ShipCommand command)
    {
        if (!TankerRescue.Active(u)) return "Tankerrettung ist in dieser Welt abgeschaltet.";
        return command is RescueCommand c && u.Ships.ContainsKey(c.Target) ? null : "Ziel unbekannt.";
    }

    public void Start(Universe u, Ship ship, ShipCommand command)
    {
        ship.Order = null; ship.CommandStep = 0; ship.NextThinkTick = u.Tick;
        var c = (RescueCommand)command;
        if (c.Phase != 0 || ship.Role != ShipRole.Tanker || !u.Ships.TryGetValue(c.Target, out var tgt) || !u.Stations.TryGetValue(ship.HomeBase, out var home)) return;
        // Minizisterne lädt den Treibstoff aus dem Lager der Raffinerie (bezahlt wird bei der Abgabe)
        foreach (var f in tgt.Stats.FuelTypes)
        {
            if (!home.Market.TryGetValue(f.Good, out var e) || e.Amount < 1f || e.Price <= 0f) continue;
            float have = ship.Cargo.GetValueOrDefault(f.Good);
            float want = MathF.Min(MathF.Min(tgt.Stats.FuelCapacity, e.Amount), MathF.Floor(ship.FreeUnits(u, f.Good)));
            float take = MathF.Floor(MathF.Max(0f, want - have));
            float price = MathF.Min(e.Price * u.Rules.TankerPriceFactor, u.Goods[f.Good].BasePrice * u.Rules.TankerPriceCap);
            if (take >= 1f) { e.Amount -= take; ship.Cargo[f.Good] = have + take; }
            if (ship.Command is RescueCommand rc) ship.Command = rc with { Price = price };
            break;
        }
    }

    public CommandStatus Step(Universe u, Ship ship, ShipCommand command, int dt)
    {
        var c = (RescueCommand)command;
        if (!TankerRescue.Active(u)) return Finish(u, ship, c, null, "lost");
        if (OrderMove.StepTransit(u, ship) == OrderMove.Progress.Moving) return CommandStatus.Running;
        u.Ships.TryGetValue(c.Target, out var tgt);
        if (c.Phase == 2) return GoHome(u, ship, c);
        if (tgt is null) return Finish(u, ship, c, tgt, "lost");

        if (tgt.FuelSpace < 0.5f) return Finish(u, ship, c, tgt, "full");
        // Fehlerrunde 2 (6): Anflug ohne Ende (Phase 0/3 = noch nicht am Ziel) wird nach TankerApproachTicks beendet; Krieg zwischen Raffinerie und Ziel beendet die Rettung
        if (c.Phase is 0 or 3 && u.Rules.TankerApproachTicks > 0 && u.Tick - ship.CommandSince > u.Rules.TankerApproachTicks) return Finish(u, ship, c, tgt, "timeout");
        if (ship.Role == ShipRole.Tanker && c.Phase != 2 && u.Stations.TryGetValue(ship.HomeBase, out var homeW) && TankerRescue.AtWarWith(u, homeW, tgt)) return Finish(u, ship, c, tgt, "war");
        var fuel = TankerRescue.FuelFor(tgt, ship, 0.5f);
        if (fuel is null) return Finish(u, ship, c, tgt, "empty");

        if (!TankerRescue.InRange(u, ship, tgt))
        {
            // Anflug (oder das Ziel ist weitergetrieben): zum Ziel fliegen; wer zu lange vergeblich wartet, gibt auf
            if (c.Phase == 1 && c.Since != 0 && u.Tick - c.Since > u.Rules.TankerWaitTicks) return Finish(u, ship, c, tgt, "timeout");
            if (c.Phase == 1) ship.Command = c with { Phase = 3 };   // Fehlerrunde 2 (6): Phase 3 = erneuter Anflug, Pauschale schon bezahlt
            if (u.Tick < ship.NextThinkTick) return CommandStatus.Running;
            ship.NextThinkTick = u.Tick + 10;
            bool ok = tgt.DockedAt.Value != 0 && u.Stations.TryGetValue(tgt.DockedAt, out var dock)
                ? OrderMove.Go(u, ship, dock.Sector, dock.DockPoint(ship.Id), dock.Id)
                : OrderMove.Go(u, ship, tgt.Sector, tgt.Position + new Vec2(7f, 7f));
            if (!ok) ship.NextThinkTick = u.Tick + OrderMove.RetryTicks;
            return CommandStatus.Running;
        }

        // am Ziel: Einsatzpauschale einmal bei der Ankunft
        if (c.Phase is 0 or 3)
        {
            if (c.Phase == 0 && ship.Role == ShipRole.Tanker && u.Stations.TryGetValue(ship.HomeBase, out var home0))
            {
                var wallet = u.WalletOf(tgt);
                if (wallet.Credits < u.Rules.TankerCallFee) return Finish(u, ship, c, tgt, "funds");
                using (MoneyScope.Enter(wallet, MoneyCat.Fuel, () => "Tanker")) wallet.Credits -= u.Rules.TankerCallFee;
                home0.Credits += u.Rules.TankerCallFee;
            }
            c = c with { Phase = 1, Since = (int)u.Tick };
            ship.Command = c;
        }
        // Stillstand beider Schiffe nötig; das Warten läuft über Since in die Aufgabe
        if (!TankerRescue.Still(u, ship) || !TankerRescue.Still(u, tgt))
        {
            if (u.Tick - c.Since > u.Rules.TankerWaitTicks) return Finish(u, ship, c, tgt, "timeout");
            return CommandStatus.Running;
        }
        float amount = TankerRescue.RatePerTick(u, ship) * Math.Max(1, dt);
        float units = MathF.Min(amount, MathF.Min(ship.Cargo.GetValueOrDefault(fuel.Value), tgt.FuelSpace));
        if (ship.Role == ShipRole.Tanker && u.Stations.TryGetValue(ship.HomeBase, out var home) && home.Market.TryGetValue(fuel.Value, out var me))
        {
            float price = c.Price;
            var wallet = u.WalletOf(tgt);
            if (price > 0f) units = MathF.Min(units, MathF.Max(0f, wallet.Credits) / price);
            if (units < 0.001f) return Finish(u, ship, c, tgt, "funds");
            float cost = units * price;
            using (MoneyScope.Enter(wallet, MoneyCat.Fuel, () => "Tanker")) wallet.Credits -= cost;
            home.Credits += cost;
        }
        float moved = TankerRescue.Pump(ship, tgt, fuel.Value, units);
        if (moved > 0f && c.Since != (int)u.Tick) ship.Command = c with { Since = (int)u.Tick };   // das Warten beginnt neu, solange Treibstoff fließt
        return CommandStatus.Running;
    }

    CommandStatus Finish(Universe u, Ship ship, RescueCommand c, Ship? tgt, string reason)
    {
        u.Events.Publish(new RescueFinished(ship.Id, c.Target, reason));
        if (ship.Role == ShipRole.Tanker)
        {
            if (!u.Stations.ContainsKey(ship.HomeBase)) return CommandStatus.Done;
            ship.Command = c with { Phase = 2 };
            ship.NextThinkTick = u.Tick;
            return CommandStatus.Running;
        }
        // eigener Tanker: früheren Befehl wieder aufnehmen
        if (c.Previous is { } prev && Commands.Check(u, ship, prev) is null) { TankerRescue.Assign(u, ship, prev); return CommandStatus.Running; }
        return CommandStatus.Done;
    }

    CommandStatus GoHome(Universe u, Ship ship, RescueCommand c)
    {
        if (!u.Stations.TryGetValue(ship.HomeBase, out var home)) return CommandStatus.Done;
        if (ship.Transit is null && ship.DockedAt == home.Id)
        {
            // Rest zurück ins Lager der Raffinerie
            foreach (var g in ship.Cargo.Keys.ToList())
                if (home.Market.TryGetValue(g, out var e) && u.Goods.TryGetValue(g, out var good) && good.Category == "fuel")
                { e.Amount += ship.Cargo[g]; ship.Cargo.Remove(g); }
            // eigener Tank wieder voll aus dem Lager (die Minizisterne hat kein Geld, der Marktweg bliebe ihr verschlossen)
            foreach (var ft in ship.Stats.FuelTypes)
                if (home.Market.TryGetValue(ft.Good, out var fe) && fe.Amount >= 1f)
                {
                    float n = MathF.Min(MathF.Floor(ship.FuelSpace), MathF.Floor(fe.Amount));
                    if (n >= 1f) { fe.Amount -= n; ship.Fuel[ft.Good] = ship.FuelAmount(ft.Good) + n; }
                    break;
                }
            return CommandStatus.Done;
        }
        if (u.Tick < ship.NextThinkTick) return CommandStatus.Running;
        ship.NextThinkTick = u.Tick + 10;
        if (!OrderMove.Go(u, ship, home.Sector, home.DockPoint(ship.Id), home.Id)) ship.NextThinkTick = u.Tick + OrderMove.RetryTicks;
        return CommandStatus.Running;
    }

    public void Stop(Universe u, Ship ship, ShipCommand command) => OrderMove.StopHere(u, ship);

    public string Describe(Universe u, Ship ship, ShipCommand command)
    {
        var c = (RescueCommand)command;
        string who = OrderMove.ShipName(u, c.Target);
        return c.Phase switch { 2 => "Rettung beendet — fliegt nach Hause", 1 => $"Tankt {who}", _ => $"Fliegt zu {who} (Tanker)" };
    }
}

/// <summary>
/// Tankerrettung: hält jede fertige Treibstoff- und Gasraffinerie mit ihrer Minizisterne besetzt (sofort nach dem Bau, verlorene nach
/// <see cref="EconomyRules.TankerRespawnTicks"/> ersetzt) und lässt eigene gestrandete Flottenschiffe selbsttätig einen eigenen Tanker rufen
/// (sonst Funkmeldung mit „Tanker schicken“).
/// </summary>
public sealed class TankerRescueSystem : ISimSystem
{
    public const int Interval = 20;
    readonly HashSet<int> _homes = new();

    public void Step(Universe u, int dt)
    {
        if (!TankerRescue.Active(u)) return;
        MaintainTankers(u);
        if (u.Rules.TankerFleetAutoCall && u.PlayerActor.Value != 0) FleetCalls(u);
    }

    void MaintainTankers(Universe u)
    {
        if (u.Rules.TankerStationTypes.Count == 0 || !u.ShipModels.TryGetValue(u.Rules.TankerRescueModel, out var model) || !u.ShipClasses.TryGetValue(model.ClassKey, out var cls)) return;
        _homes.Clear();
        List<Ship>? orphans = null;
        foreach (var s in u.Ships.Values)
        {
            if (s.Role != ShipRole.Tanker) continue;
            if (u.Stations.TryGetValue(s.HomeBase, out var h)) { _homes.Add(s.HomeBase.Value); if (s.Owner != h.Owner) s.Owner = h.Owner; }
            else (orphans ??= new()).Add(s);
        }
        if (orphans is not null)
            foreach (var s in orphans.OrderBy(x => x.Id.Value))
            {
                // Fehlerrunde 2 (6): stirbt die Raffinerie mitten in der Rettung, erfährt der Spieler es (sonst wartet er ohne Meldung)
                if (s.Command is RescueCommand rc) u.Events.Publish(new RescueFinished(s.Id, rc.Target, "lost"));
                s.Command = null; Departures.RemoveShip(u, s, DepartureReason.Bankrupt, "Heimatstation verloren");
            }
        foreach (var st in u.StationsById())
        {
            if (st.IsBuildSite || !u.Rules.TankerStationTypes.Contains(st.TypeKey)) continue;
            if (_homes.Contains(st.Id.Value)) { st.TankerRespawnAt = -1; continue; }
            if (st.TankerRespawnAt == -1) { st.TankerRespawnAt = u.Tick + Math.Max(1, u.Rules.TankerRespawnTicks); continue; }
            if (st.TankerRespawnAt != 0 && u.Tick < st.TankerRespawnAt) continue;
            var ship = ShipPurchase.Create(u, u.NewShipId(), model.Key, cls.Slots, model.Fit, ShipRole.Tanker, Controller.Ai, st.Owner, st, 0f);
            ship.HomeBase = st.Id;
            u.AddShip(ship);
            st.TankerRespawnAt = -1;
        }
    }

    void FleetCalls(Universe u)
    {
        foreach (var s in u.ShipsById())
        {
            if (s.Owner != u.PlayerActor || s.Id == u.PlayerShip || !TankerRescue.IsStranded(u, s) || TankerRescue.CallIssue(u, s) is not null || u.Fights.IsEngaged(s.Id)) continue;
            if (TankerRescue.OwnPlan(u, s) is not null) { TankerRescue.Call(u, s, allowStation: false); continue; }
            string key = s.Id.Value.ToString();
            if (u.Inbox.Any(m => m.Kind == "stranded" && m.Args.TryGetValue("ship", out var a) && a == key)) continue;
            SpaceSim.Core.Comms.Comms.Add(u, u.PlayerActor, "stranded", new Dictionary<string, string> { ["ship"] = key, ["label"] = ShipNames.Display(u, s),
                ["sector"] = OrderMove.SectorName(u, s.Sector) }, ttl: u.Rules.DayTicks);
        }
    }
}
