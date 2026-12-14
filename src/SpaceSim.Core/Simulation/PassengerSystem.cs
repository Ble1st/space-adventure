using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Fahrgastsystem der KI (docs/FLOTTEN.md Abschnitt 13 „Linienverkehr“), Intervall 10, Hauptschalter <see cref="EconomyRules.NpcPassengers"/> (aus = nichts passiert).
/// <list type="number">
/// <item><b>Aufkommen:</b> jede bewohnte Station (<see cref="Passengers.IsInhabited"/>) sammelt Wartende nach ihrer Größe (<see cref="EconomyRules.PassengerRate"/>, Höchstzahl
/// <see cref="EconomyRules.PassengerPool"/>) in <see cref="Station.Waiting"/> — getrennt vom Auftragsbrett des Spielers.</item>
/// <item><b>Linien:</b> jede Staats-/Gildenfraktion richtet 1…<see cref="EconomyRules.LinesPerFaction"/> feste Linien zwischen 2–3 ihrer bewohnten Stationen ein
/// (<see cref="PassengerLine"/>, gern über Tore), insgesamt höchstens <see cref="EconomyRules.MaxLiners"/>; eine Linie fällt weg, wenn eine Haltestelle verschwindet.</item>
/// <item><b>Linienschiffe</b> (Rolle <see cref="ShipRole.Liner"/>): pendeln ihre Linie ab; an jeder Haltestelle steigen die Fahrgäste des Vorlaufs aus und neue zu
/// (das Fahrgeld zahlt die Abfahrtstation aus ihrer Kasse über der Reserve), das Schiff wartet auf Auslastung (<see cref="EconomyRules.LinerBoardShare"/>) höchstens
/// <see cref="EconomyRules.LinerWaitTicks"/> Ticks (die Andock-Verweilzeit der Welt kommt dazu: sichtbar im Spielersektor).</item>
/// <item><b>Taxis</b> (Rolle <see cref="ShipRole.Taxi"/>): holen auf Abruf wartende Fahrgäste an der besten Station in Reichweite ab und fahren sie zur nächsten bewohnten
/// Station (kurze Strecken, <see cref="EconomyRules.TaxiMaxTicks"/>).</item>
/// <item><b>Käufe:</b> die Kasse der Fraktion kauft für eine Linie ohne Schiff ein Linienschiff und für sich ein Taxi (<see cref="FleetSystem.BuyForActor"/>: Bausatz und
/// Module vom Werftlager wie jeder KI-Kauf); unrentable Schiffe laufen über die vorhandene Abgangsregel (<see cref="Departures.ShipUnprofitable"/>, Grund c).</item>
/// </list>
/// Deterministisch: feste Reihenfolgen (Id), kein <see cref="Universe.Rng"/> (die Wahl ist eine reine Auswertung), Zustand nur in <see cref="Station.Waiting"/>,
/// <see cref="Universe.Lines"/> und den Schiffsfeldern <see cref="Ship.Pax"/>/<see cref="Ship.LineId"/>/<see cref="Ship.LineStop"/> (Taxi-Ziel: <see cref="Ship.HomeBase"/>).
/// </summary>
public sealed class PassengerSystem : ISimSystem
{
    public const int Interval = 10;
    /// <summary>Linien und Käufe werden in diesem Takt geprüft (Ticks).</summary>
    public const int MaintainEvery = 100;

    public void Step(Universe u, int dt)
    {
        if (!u.Rules.NpcPassengers) return;
        GrowPools(u, dt);
        if (u.Tick % MaintainEvery < dt)
        {
            MaintainLines(u);
            AssignLiners(u);
            BuyShips(u);
        }
        foreach (var ship in u.ShipsById())
        {
            if (!Passengers.IsPassengerShip(ship) || !u.Ships.ContainsKey(ship.Id) || u.Fights.IsEngaged(ship.Id)) continue;
            if (ship.Role == ShipRole.Liner) StepLiner(u, ship); else StepTaxi(u, ship);
        }
    }

    // ───────── Aufkommen ─────────

    static void GrowPools(Universe u, int dt)
    {
        foreach (var st in u.StationsById())
        {
            if (!Passengers.IsInhabited(u, st)) { if (st.Waiting > 0f) st.Waiting = 0f; continue; }
            st.Waiting = MathF.Min(Passengers.PoolOf(u, st), st.Waiting + Passengers.RateOf(u, st) * dt);
        }
    }

    // ───────── Linien ─────────

    /// <summary>Haltestellen-Eignung für ein Linienschiff: bewohnt und die Klasse des Schiffs darf andocken.</summary>
    static bool LineStopOk(Universe u, Station st, SlotSize? size) => Passengers.IsInhabited(u, st) && Docking.Allows(st, size);

    static int Hops(Universe u, SectorId a, SectorId b, MobilityProfile profile)
    {
        if (a == b) return 0;
        return u.CachedRoute(a, b, profile)?.Count ?? -1;
    }

    /// <summary>Größe der Linienschiffsklasse (Standard M) für die Andockprüfung — aus dem Modell „pelikan“ der Welt.</summary>
    static SlotSize? LinerSize(Universe u) =>
        u.ShipModels.TryGetValue(Content.PassengerContent.LinerKey, out var m) && u.ShipClasses.TryGetValue(m.ClassKey, out var c) ? c.Size : SlotSize.M;

    /// <summary>Stellt eine Linie ein: aus der Liste, ihre Schiffe linienlos (ein stehendes Schiff verliert seinen Fahrauftrag), Ereignis <see cref="PassengerLineClosed"/>.
    /// Gemeinsam für die Linienpflege (alle <see cref="MaintainEvery"/> Ticks) und den Linienbetrieb, wenn eine Haltestelle dazwischen verschwindet.</summary>
    static void CloseLine(Universe u, PassengerLine l, string reason)
    {
        if (!u.Lines.Remove(l)) return;
        foreach (var s in u.ShipsById()) if (s.LineId == l.Id) { s.LineId = 0; s.LineStop = 0; if (s.Transit is null && s.Order is GoToOrder) { s.Order = null; s.MinePhase = MinePhase.Idle; } }
        u.Events.Publish(new PassengerLineClosed(l.Id, l.Faction, reason));
    }

    static void MaintainLines(Universe u)
    {
        var r = u.Rules;
        var size = LinerSize(u);
        // 1) Linien mit weggefallener oder unbrauchbarer Haltestelle einstellen
        for (int i = u.Lines.Count - 1; i >= 0; i--)
        {
            var l = u.Lines[i];
            string? bad = null;
            var profile = MobilityProfile.For(l.Operator);
            if (!u.IsNpcFaction(l.Faction)) bad = "faction";
            else
                for (int k = 0; k < l.Stops.Count && bad is null; k++)
                {
                    if (!u.Stations.TryGetValue(l.Stops[k], out var st) || !LineStopOk(u, st, size)) { bad = "stop"; break; }
                    if (!u.Stations.TryGetValue(l.Stops[(k + 1) % l.Stops.Count], out var nx)) { bad = "stop"; break; }   // nächster Halt weg (Station entfernt) — vorher KeyNotFoundException
                    if (Hops(u, st.Sector, nx.Sector, profile) < 0) bad = "unreachable";
                }
            if (bad is null) continue;
            CloseLine(u, l, bad);
        }
        // 2) neue Linien (Fraktionen in Id-Reihenfolge, insgesamt höchstens MaxLiners)
        if (u.Lines.Count >= (int)MathF.Floor(r.MaxLiners) || r.LinesPerFaction <= 0) return;
        foreach (var f in u.NpcFactionIds())
        {
            if (!u.Actors.TryGetValue(new ActorId(f.Value), out var actor) || actor.Kind is not (ActorKind.State or ActorKind.Guild)) continue;
            var stations = u.StationsById().Where(st => u.FactionOf(st) == f && LineStopOk(u, st, size)).ToList();
            if (stations.Count < 2) continue;
            int want = Math.Clamp((stations.Count + 1) / 3, 1, r.LinesPerFaction);
            int have = u.Lines.Count(l => l.Faction == f);
            while (have < want && u.Lines.Count < (int)MathF.Floor(r.MaxLiners))
            {
                var line = Design(u, f, actor, stations, have);
                if (line is null) break;
                u.Lines.Add(line);
                have++;
                u.Events.Publish(new PassengerLineOpened(line.Id, f, line.Stops.Count));
            }
        }
    }

    /// <summary>
    /// Entwirft die nächste Linie einer Fraktion: Anker = die Station mit den wenigsten Linien (dann die größte, dann kleinste Id), Partner = beste andere Station in
    /// Reichweite höchstens <see cref="EconomyRules.LineMaxHops"/> Sprünge entfernt (Wert = Größe ÷ (1 + Sprünge), Gleichstand kleinste Id; ein anderer Sektor zählt mehr —
    /// „gern über Tore“), die nicht schon dieselbe Linie bildet; bei der ersten Linie der Fraktion mit mindestens drei Stationen ein dritter Halt (Rundkurs).
    /// </summary>
    static PassengerLine? Design(Universe u, FactionId f, Actor actor, List<Station> stations, int ordinal)
    {
        var profile = MobilityProfile.For(actor.Id);
        int Uses(Station s) => u.Lines.Count(l => l.Stops.Contains(s.Id));
        float Weight(Station s) => 1f + Passengers.SizeIndex(u, s);
        bool Dup(List<StationId> stops) => u.Lines.Any(l => l.Stops.Count == stops.Count && stops.All(l.Stops.Contains));
        foreach (var anchor in stations.OrderBy(Uses).ThenByDescending(Weight).ThenBy(s => s.Id.Value))
        {
            var partners = new List<(Station St, float Score)>();
            foreach (var p in stations)
            {
                if (p.Id == anchor.Id) continue;
                int hops = Hops(u, anchor.Sector, p.Sector, profile), back = Hops(u, p.Sector, anchor.Sector, profile);
                if (hops < 0 || back < 0 || hops > u.Rules.LineMaxHops) continue;
                if (Dup(new List<StationId> { anchor.Id, p.Id })) continue;
                float score = Weight(p) / (1f + hops) * (hops > 0 ? 1.5f : 1f) / (1f + Uses(p));
                partners.Add((p, score));
            }
            if (partners.Count == 0) continue;
            var best = partners.OrderByDescending(x => x.Score).ThenBy(x => x.St.Id.Value).First().St;
            var stops = new List<StationId> { anchor.Id, best.Id };
            if (ordinal == 0 && stations.Count >= 3)
            {
                var third = stations.Where(s => s.Id != anchor.Id && s.Id != best.Id
                        && Hops(u, anchor.Sector, s.Sector, profile) is >= 0 and var h1 && h1 <= u.Rules.LineMaxHops
                        && Hops(u, best.Sector, s.Sector, profile) is >= 0 and var h2 && h2 <= u.Rules.LineMaxHops
                        && Hops(u, s.Sector, anchor.Sector, profile) >= 0 && Hops(u, s.Sector, best.Sector, profile) >= 0)
                    .OrderByDescending(Weight).ThenBy(s => s.Id.Value).FirstOrDefault();
                if (third is not null && !Dup(new List<StationId> { anchor.Id, best.Id, third.Id })) stops.Add(third.Id);
            }
            return new PassengerLine { Id = u.NextLineId++, Operator = actor.Id, Faction = f, Stops = stops, CreatedTick = u.Tick };
        }
        return null;
    }

    /// <summary>Linienlose Linienschiffe übernehmen eine Linie ihrer Fraktion ohne Schiff (kleinste Id).</summary>
    static void AssignLiners(Universe u)
    {
        if (u.Lines.Count == 0) return;
        foreach (var ship in u.ShipsById())
        {
            if (ship.Role != ShipRole.Liner || ship.Controller != Controller.Ai) continue;
            if (Passengers.LineOf(u, ship) is not null) continue;
            var f = u.FactionOf(ship);
            if (f is null) continue;
            foreach (var l in u.Lines)
            {
                if (l.Faction != f) continue;
                bool taken = false;
                foreach (var o in u.Ships.Values) if (o.LineId == l.Id) { taken = true; break; }
                if (taken) continue;
                ship.LineId = l.Id; ship.LineStop = 0; ship.MinePhase = MinePhase.GoingToStation; ship.Order = null; ship.IdleSince = -1;
                break;
            }
        }
    }

    // ───────── Käufe ─────────

    static void BuyShips(Universe u)
    {
        var r = u.Rules;
        IShipJob? linerJob = ShipJobs.ByKey(LinerJob.JobKey), taxiJob = ShipJobs.ByKey(TaxiJob.JobKey);
        if (linerJob is null || taxiJob is null) return;
        foreach (var f in u.NpcFactionIds())
        {
            if (!u.Actors.TryGetValue(new ActorId(f.Value), out var actor) || actor.Kind is not (ActorKind.State or ActorKind.Guild)) continue;
            // Linienschiff für die erste Linie ohne Schiff
            foreach (var l in u.Lines)
            {
                if (l.Faction != f || u.Tick - l.LastBuyTick < r.LinerBuyCooldownTicks && l.LastBuyTick != 0) continue;
                bool served = false;
                foreach (var s in u.Ships.Values) if (s.LineId == l.Id || (s.Role == ShipRole.Liner && s.Owner == actor.Id && s.LineId == 0)) { served = true; break; }
                if (served) continue;
                if (u.Stations.TryGetValue(l.Stops[0], out var first) && TryBuy(u, linerJob, actor, first.Sector)) { l.LastBuyTick = u.Tick; break; }
            }
            // ein Taxi je Fraktion (höchstens MaxTaxis)
            bool hasTaxi = false;
            foreach (var s in u.Ships.Values) if (s.Role == ShipRole.Taxi && s.Owner == actor.Id) { hasTaxi = true; break; }
            if (!hasTaxi && u.Lines.Any(l => l.Faction == f))
            {
                var st = u.StationsById().FirstOrDefault(x => u.FactionOf(x) == f && Passengers.IsInhabited(u, x));
                if (st is not null) TryBuy(u, taxiJob, actor, st.Sector);
            }
        }
    }

    static bool TryBuy(Universe u, IShipJob job, Actor actor, SectorId home)
    {
        var r = u.Rules;
        int part = FleetCapacity.PartOf(u, home);
        if (!FleetSystem.CanGrow(u, job, part)) return false;
        float used = ShipJobs.UsedUnits(u, job), limit = job.Limit(r);
        if (used + 1f > limit + r.FleetCapacityOvershoot) return false;
        float budget = MathF.Min(actor.Treasury.Credits - r.SubsidyReserve, FactionViability.Spendable(u, actor));
        if (budget <= r.NewShipStartCredits) return false;
        return FleetSystem.BuyForActor(u, job, actor, home, budget, used, limit) is not null;
    }

    // ───────── Reisen ─────────

    /// <summary>Fahrt zur Station antreten (Treibstoff sichern, Auftrag = Ziel). false = liegen geblieben.</summary>
    static bool Depart(Universe u, Ship ship, Station to)
    {
        ship.Order = new GoToOrder(to.Id);
        ship.MinePhase = MinePhase.GoingToStation;
        ship.IdleSince = -1;
        var plan = Refuel.PrepareTrip(u, ship, to.Sector, to.DockPoint(ship.Id));
        if (plan == Refuel.TripPlan.FuelStop) return true;   // Auftrag ist jetzt der Tankstopp, Reise läuft
        if (plan == Refuel.TripPlan.Stuck) { ship.Order = null; ship.MinePhase = MinePhase.Idle; return false; }
        if (!Travel.Start(u, ship, to.Sector, to.DockPoint(ship.Id))) { ship.Order = null; ship.MinePhase = MinePhase.Idle; return false; }
        return true;
    }

    static void Park(Universe u, Ship ship, Station at)
    {
        ship.Order = null;   // Warten an der Haltestelle ist Zustand des Linienschiffs (LineId + Verweilzeit), kein Auftrag; der Leerlauf-Abgang erkennt es an der Linie (Departures.ShipBankrupt)
        ship.MinePhase = MinePhase.Idle;
        ship.IdleSince = u.Tick;
    }

    /// <summary>Aussteigen: alle Fahrgäste an Bord verlassen das Schiff an dieser Station.</summary>
    public static void Unload(Universe u, Ship ship, Station st, PassengerLine? line)
    {
        int n = ship.Pax;
        if (n <= 0) return;
        ship.Pax = 0;
        if (line is not null) line.Carried += n;
        u.Events.Publish(new PassengersDelivered(ship.Id, st.Id, n));
    }

    /// <summary>
    /// Zusteigen an <paramref name="st"/> mit Ziel <paramref name="next"/>: so viele Wartende, wie Platz ist und die Station das Fahrgeld zahlen kann
    /// (Kasse über <see cref="EconomyRules.PassengerStationReserve"/>, je Abfahrt höchstens <see cref="EconomyRules.PassengerPayShare"/> davon). Das Fahrgeld wandert aus der
    /// Stationskasse in die Betriebskasse des Schiffs (ein Kapitalabfluss der Station, kein Geschäftsverlust: <see cref="Profitability.Transfer"/>). Liefert die Zahl.
    /// </summary>
    public static int Board(Universe u, Ship ship, Station st, Station next)
    {
        var r = u.Rules;
        int n = Math.Min(Passengers.Seats(ship) - ship.Pax, (int)MathF.Floor(st.Waiting));
        if (n <= 0) return 0;
        float ticks = Travel.Estimate(u, st.Sector, st.DockPoint(ship.Id), next.Sector, next.DockPoint(ship.Id), ship);
        if (float.IsPositiveInfinity(ticks) || float.IsNaN(ticks)) return 0;
        float fare = Passengers.Fare(u, ticks);
        float budget = MathF.Max(0f, st.Credits - r.PassengerStationReserve) * r.PassengerPayShare;
        n = Math.Min(n, (int)MathF.Floor(budget / MathF.Max(0.01f, fare)));
        if (n <= 0) return 0;
        float pay = n * fare;
        st.Credits -= pay;
        Profitability.Transfer(st.Profit, -pay);
        ship.Credits += pay;
        st.Waiting -= n;
        ship.Pax += n;
        u.Events.Publish(new PassengersBoarded(ship.Id, st.Id, n, pay));
        return n;
    }

    // ───────── Linienschiff ─────────

    static void StepLiner(Universe u, Ship ship)
    {
        var line = Passengers.LineOf(u, ship);
        if (ship.Transit is { } t)
        {
            if (u.Tick >= t.ArrivalTick) ArriveLiner(u, ship, line);
            return;
        }
        if (line is null || line.Stops.Count < 2 || ship.LineStop < 0 || ship.LineStop >= line.Stops.Count || !u.Stations.TryGetValue(line.Stops[ship.LineStop], out var stop))
        {
            if (ship.IdleSince < 0) ship.IdleSince = u.Tick;   // ohne Linie: warten, bis eine frei wird
            ship.Order = null; ship.MinePhase = MinePhase.Idle;
            ship.Pax = 0;   // die Linie ist weg: die Fahrgäste steigen am nächsten Halt aus (abstrakt), sonst bliebe das Schiff mit Fracht aus Luft hängen
            if (line is null) ship.LineId = 0;
            return;
        }
        if (ship.MinePhase == MinePhase.GoingToStation || ship.DockedAt != stop.Id)
        {
            // unterwegs verloren (Gefecht, Laden) oder neu zugewiesen: Haltestelle (wieder) anfahren, mit Pause bei Fehlschlag
            if (u.Tick < ship.NextThinkTick) return;
            if (ship.DockedAt == stop.Id) { Park(u, ship, stop); return; }
            if (!Depart(u, ship, stop)) ship.NextThinkTick = u.Tick + 50 + ship.Id.Value % 7;
            return;
        }
        // an der Haltestelle: zusteigen, auf Auslastung warten, weiterfahren
        if (!u.Stations.TryGetValue(line.Stops[(ship.LineStop + 1) % line.Stops.Count], out var next))
        {
            // die nächste Haltestelle verschwand zwischen zwei Linienpflegen (vorher KeyNotFoundException): Linie sofort einstellen; das Schiff liegt
            // linienlos an der aktuellen Haltestelle und übernimmt bei der nächsten Pflege eine freie Linie seiner Fraktion
            CloseLine(u, line, "stop");
            ship.Order = null; ship.MinePhase = MinePhase.Idle; ship.Pax = 0; ship.IdleSince = u.Tick;
            return;
        }
        Board(u, ship, stop, next);
        long waited = u.Tick - Math.Max(0L, ship.IdleSince);
        bool full = ship.Pax >= Passengers.Seats(ship) * u.Rules.LinerBoardShare;
        if (!full && waited < u.Rules.LinerWaitTicks) return;
        if (u.Tick < ship.NextThinkTick) return;
        ship.LineStop = (ship.LineStop + 1) % line.Stops.Count;
        if (!Depart(u, ship, next)) { ship.LineStop = (ship.LineStop + line.Stops.Count - 1) % line.Stops.Count; Park(u, ship, stop); ship.NextThinkTick = u.Tick + 50 + ship.Id.Value % 7; }
    }

    static void ArriveLiner(Universe u, Ship ship, PassengerLine? line)
    {
        u.FinishTransit(ship);
        NpcRepair.OnArrival(u, ship);
        if (line is null || ship.LineStop < 0 || ship.LineStop >= line.Stops.Count || !u.Stations.TryGetValue(line.Stops[ship.LineStop], out var stop)) { ship.Order = null; ship.MinePhase = MinePhase.Idle; ship.IdleSince = u.Tick; return; }
        if (ship.Order is GoToOrder g && g.Target != stop.Id && u.Stations.TryGetValue(g.Target, out var fuelSt))
        {
            // Tankstopp: tanken und weiter zur Haltestelle
            Refuel.TankUp(u, ship, fuelSt);
            if (!Depart(u, ship, stop)) { ship.NextThinkTick = u.Tick + 50; }
            return;
        }
        Unload(u, ship, stop, line);
        Park(u, ship, stop);
    }

    // ───────── Taxi ─────────

    static void StepTaxi(Universe u, Ship ship)
    {
        if (ship.Transit is { } t)
        {
            if (u.Tick >= t.ArrivalTick) ArriveTaxi(u, ship);
            return;
        }
        if (ship.MinePhase == MinePhase.GoingToStation)
        {
            // Fahrt verloren (Gefecht, Laden) oder Stau: Ziel (Abholung bzw. Zielstation) wieder anfahren
            if (u.Tick < ship.NextThinkTick) return;
            if (!u.Stations.TryGetValue(ship.HomeBase, out var target)) { ResetTaxi(u, ship); return; }
            if (ship.DockedAt == target.Id) { ServeTaxi(u, ship, target); return; }
            if (!Depart(u, ship, target)) ship.NextThinkTick = u.Tick + 50 + ship.Id.Value % 7;
            return;
        }
        if (u.Tick < ship.NextThinkTick) return;
        var pick = BestPickup(u, ship);
        if (pick is null)
        {
            if (ship.IdleSince < 0) ship.IdleSince = u.Tick;
            ship.NextThinkTick = u.Tick + 40 + ship.Id.Value % 7;
            return;
        }
        ship.HomeBase = pick.Id;
        ship.LineStop = 0;
        if (ship.DockedAt == pick.Id) { ServeTaxi(u, ship, pick); return; }
        if (!Depart(u, ship, pick)) { ship.HomeBase = default; ship.NextThinkTick = u.Tick + 50 + ship.Id.Value % 7; }
    }

    static void ResetTaxi(Universe u, Ship ship)
    {
        ship.HomeBase = default; ship.LineStop = 0; ship.Order = null; ship.MinePhase = MinePhase.Idle; ship.Pax = 0;
        ship.IdleSince = u.Tick; ship.NextThinkTick = u.Tick + 20 + ship.Id.Value % 7;
    }

    static void ArriveTaxi(Universe u, Ship ship)
    {
        u.FinishTransit(ship);
        NpcRepair.OnArrival(u, ship);
        if (!u.Stations.TryGetValue(ship.HomeBase, out var target)) { ResetTaxi(u, ship); return; }
        if (ship.Order is GoToOrder g && g.Target != target.Id && u.Stations.TryGetValue(g.Target, out var fuelSt))
        {
            Refuel.TankUp(u, ship, fuelSt);
            if (!Depart(u, ship, target)) ship.NextThinkTick = u.Tick + 50;
            return;
        }
        ServeTaxi(u, ship, target);
    }

    /// <summary>Taxi steht am Ziel seiner aktuellen Fahrt: an der Abholstation einsteigen lassen und zur Zielstation fahren, an der Zielstation aussteigen lassen.</summary>
    static void ServeTaxi(Universe u, Ship ship, Station at)
    {
        if (ship.LineStop == 1 || (ship.Pax > 0 && ship.LineStop != 0))
        {
            Unload(u, ship, at, null);
            ResetTaxi(u, ship);
            return;
        }
        var dest = BestDestination(u, ship, at);
        if (dest is null || Board(u, ship, at, dest) == 0) { ResetTaxi(u, ship); return; }
        ship.HomeBase = dest.Id;
        ship.LineStop = 1;
        if (!Depart(u, ship, dest)) { ship.NextThinkTick = u.Tick + 50; }
    }

    /// <summary>Abholstation: die beste bewohnte Station in Reichweite (Wartende × Fahrpreis je Zeit), an der noch kein anderes Taxi abholt und die das Fahrgeld zahlen kann.</summary>
    static Station? BestPickup(Universe u, Ship ship)
    {
        var r = u.Rules;
        var profile = GateAccess.ProfileOf(u, ship);
        var size = Docking.SizeOf(u, ship);
        int seats = Passengers.Seats(ship);
        Station? best = null;
        float bestScore = 0f;
        foreach (var st in u.StationsById())
        {
            if (st.Waiting < r.TaxiMinWaiting || !Passengers.IsInhabited(u, st) || !Docking.Allows(st, size)) continue;
            if (!u.IsReachable(ship.Sector, st.Sector, profile)) continue;
            bool taken = false;
            foreach (var o in u.Ships.Values) if (o.Id != ship.Id && o.Role == ShipRole.Taxi && o.HomeBase == st.Id && o.LineStop == 0) { taken = true; break; }
            if (taken) continue;
            float toPickup = ship.DockedAt == st.Id ? 0f : Travel.Estimate(u, ship.Sector, ship.Position, st.Sector, st.DockPoint(ship.Id), ship);
            if (float.IsPositiveInfinity(toPickup) || toPickup > r.TaxiMaxTicks) continue;
            var dest = BestDestination(u, ship, st);
            if (dest is null) continue;
            float trip = Travel.Estimate(u, st.Sector, st.DockPoint(ship.Id), dest.Sector, dest.DockPoint(ship.Id), ship);
            float fare = Passengers.Fare(u, trip);
            if (MathF.Max(0f, st.Credits - r.PassengerStationReserve) * r.PassengerPayShare < fare) continue;
            float score = MathF.Min(st.Waiting, seats) * fare / (toPickup + trip + 100f);
            if (score > bestScore + 1e-5f) { bestScore = score; best = st; }
        }
        return best;
    }

    /// <summary>Zielstation einer Taxifahrt: die nächste andere bewohnte Station innerhalb der Höchstdauer (kleinste Fahrzeit, Gleichstand kleinste Id).</summary>
    static Station? BestDestination(Universe u, Ship ship, Station from)
    {
        var r = u.Rules;
        var profile = GateAccess.ProfileOf(u, ship);
        var size = Docking.SizeOf(u, ship);
        Station? best = null;
        float bestT = float.MaxValue;
        foreach (var st in u.StationsById())
        {
            if (st.Id == from.Id || !Passengers.IsInhabited(u, st) || !Docking.Allows(st, size) || !u.IsReachable(from.Sector, st.Sector, profile)) continue;
            float t = Travel.Estimate(u, from.Sector, from.DockPoint(ship.Id), st.Sector, st.DockPoint(ship.Id), ship);
            if (float.IsPositiveInfinity(t) || t > r.TaxiMaxTicks || t < 30f) continue;
            if (t < bestT - 1e-4f) { bestT = t; best = st; }
        }
        return best;
    }
}
