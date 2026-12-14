using SpaceSim.Core.Combat;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Phase 12 (FLOTTEN.md Abschnitt 4 „Ebenen“): führt die Befehle aus. Ein Schiff folgt immer der höchsten dringenden Ebene:
/// 1) <b>Notfall</b> (Hülle unter <see cref="EconomyRules.EmergencyHullFraction"/> oder Tank leer) unterbricht den Befehl: das Schiff fliegt zur
/// nächsten Station mit Reparatur (sonst zur Heimatbasis), tankt und repariert, dann geht der Befehl weiter;
/// 2) <b>Befehl</b> (<see cref="Ship.Command"/>): der registrierte <see cref="IOrderExecutor"/> führt ihn aus, bis er erledigt ist oder ersetzt wird;
/// 3) <b>Automatik</b>: ohne Befehl arbeiten KI-Schiffe wie bisher über ihre Aufgaben-Systeme; Spielerschiffe halten die Position.
/// Läuft vor den Aufgaben-Systemen, damit ein neuer Arbeitsbefehl im selben Tick ausgeführt wird. Schiffe ohne Befehl kosten nichts.
/// </summary>
public sealed class OrderSystem : ISimSystem
{
    readonly OrderExecutors _executors;
    readonly List<Ship> _commanded = new();
    public OrderSystem(OrderExecutors? executors = null) => _executors = executors ?? OrderExecutors.Default;

    public void Step(Universe u, int dt)
    {
        // Punkt 13 (Rechenzeit): wiederverwendete Liste statt einer neuen Liste und Sortierung je Tick (Ids eindeutig: gleiche Reihenfolge wie OrderBy)
        var commanded = _commanded;
        commanded.Clear();
        foreach (var s in u.Ships.Values) if (s.Command is not null) commanded.Add(s);
        if (commanded.Count == 0) return;
        commanded.Sort(static (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        // die Liste ist ein Schnappschuss wie vorher (OrderBy pufferte vor der Schleife); nur dieser Schritt ändert sie
        for (int ci = 0; ci < commanded.Count; ci++)
        {
            var ship = commanded[ci];
            if (!u.Ships.ContainsKey(ship.Id) || ship.Command is not { } cmd) continue;
            if (ship.Id == u.PlayerShip && !u.PlayerOnFoot && ship.DockedAt.Value == 0 && !u.PlayerSpectates) continue;   // an Bord im Flug hat die Person das Steuer: der Befehl pausiert (nicht beendet); angedockt/zu Fuß/abwesend — und im Befehlsstand (PlayerSpectates) — läuft er weiter
            if (!_executors.TryGet(cmd.Kind, out var ex)) { ship.Command = null; continue; }
            // Phase 24: Gefecht steht über dem Notfall — der Befehl ruht (Ausführer beim Eintritt gestoppt, beim Austritt neu gestartet)
            if (FleetAttack.EndFinishedWar(u, ship)) continue;   // Welle A: Kriegsangriff endet mit Frieden/Waffenstillstand (auch im Gefecht oder auf dem Rückzug)
            if (u.Fights.IsEngaged(ship.Id)) continue;

            // Ebene 1: Notfall
            if (!ship.Emergency && cmd is not ReturnCommand && EmergencyReason(u, ship) is { } reason)
            {
                ex.Stop(u, ship, cmd);
                ship.Emergency = true;
                ship.CommandStep = 0;
                ship.NextThinkTick = u.Tick;
                u.Events.Publish(new EmergencyStarted(ship.Id, reason));
            }
            if (ship.Emergency)
            {
                if (ship.CommandStep < 0 && u.Tick < ship.NextThinkTick) continue;   // Welle F (2): wartet nach ungelöstem Notfall
                if (StepEmergency(u, ship))
                {
                    // Welle F (2): Spielerschiff, dessen Notfall sich nicht lösen ließ (kein Geld für Reparatur/Treibstoff): warten statt den Befehl neu zu starten
                    // (vorher: jeden Tick Notfall an, Befehl neu, Notbenzin, Abflug, wieder angehalten)
                    if (u.Rules.PlayerFuelPriority && ship.Owner == u.PlayerActor && EmergencyReason(u, ship) is { } still)
                    {
                        if (ship.CommandStep >= 0) u.Events.Publish(new FleetShipStranded(ship.Id, still, 0f, 0f));
                        ship.CommandStep = -1;
                        ship.NextThinkTick = u.Tick + Math.Max(1, u.Rules.PlayerStrandedWaitTicks);
                        continue;
                    }
                    ship.Emergency = false;
                    ship.CommandStep = 0;
                    ex.Start(u, ship, cmd);
                    u.Events.Publish(new EmergencyEnded(ship.Id));
                }
                continue;
            }

            // Ebene 2: Befehl
            var status = ex.Step(u, ship, cmd, dt);
            if (status == CommandStatus.Running) continue;
            string text = ex.Describe(u, ship, cmd);
            if (status == CommandStatus.Failed) ex.Stop(u, ship, cmd);
            ship.Command = null;
            ship.CommandStep = 0;
            if (ship.IsPlayer && ship.Role != ShipRole.Player && ship.Transit is null) ship.Role = ShipRole.Player;
            u.Events.Publish(new CommandEnded(ship.Id, cmd.Kind, status == CommandStatus.Done ? "done" : "failed", text));
            ShipHome.AfterCommand(u, ship, cmd.Kind, status == CommandStatus.Done);   // gewählte Heimatbasis: nach einem Arbeitsbefehl heim
        }
    }

    /// <summary>Grund für die Notfall-Ebene (null = keiner): Hülle kritisch oder Tank leer (Schiffe mit Tank).</summary>
    public static string? EmergencyReason(Universe u, Ship ship)
    {
        if (ship.Hull < u.Rules.EmergencyHullFraction * ship.MaxHull) return "Hülle kritisch";
        if (u.Rules.DamageActive && NpcRepair.Crippled(u, ship)) return "Modulschaden";   // Phase 26: ausgefallenes Modul oder Brand
        if (u.Rules.FuelActive && ship.Stats.FuelCapacity > 0f && ship.TotalFuel < 0.5f && ship.Transit is null) return "Tank leer";   // Phase 14: nur mit Treibstoff
        return null;
    }

    /// <summary>Notfall: zur nächsten Station mit Reparatur (sonst Heimatbasis), dort versorgen. true = erledigt (oder nicht lösbar).</summary>
    static bool StepEmergency(Universe u, Ship ship)
    {
        // Phase 27: Polizei und Piraten (Kasse des Besitzers) versorgen sich an ihrer Heimatbasis, nicht an der nächsten Reparaturstation
        var target = ShipHome.EmergencyTarget(u, ship)   // gewählte Heimatbasis des Spielers, wenn sie Reparatur/Treibstoff bietet
            ?? (u.Rules.FleetCombat && UnitSupport.IsServiceUnit(ship) && ReturnExecutor.Home(u, ship) is { } home ? home
            : ReturnExecutor.NearestWith(u, ship, Services.RepairService.ServiceKey) ?? ReturnExecutor.Home(u, ship));
        if (target is null) return true;   // nirgends Hilfe erreichbar: Befehl weiter (die Hülle regeneriert langsam angedockt)
        var s = OrderMove.MoveTo(u, ship, target.Sector, target.DockPoint(ship.Id), target.Id, out bool there);
        if (there)
        {
            ReturnExecutor.Service(u, ship, target);
            return true;
        }
        return s == CommandStatus.Failed;
    }
}

/// <summary>
/// Phase 12: Liegegebühr (UI.md Abschnitt 3 „Taxi“, SCHIFFSSLOTS.md Dienst „hangar“): Nicht aktive Spielerschiffe, die an einer fremden Station
/// angedockt liegen, zahlen je Tag den Satz ihrer Klasse (<see cref="ShipClass.BerthFee"/>, sonst nach Größe) an die Station — aus der Kasse des
/// Besitzers. An eigenen Stationen gratis. Was die Kasse nicht decken kann, bleibt offen (gemeldet, keine Schulden). Dazu der Unterhalt der Flotte
/// (FLOTTEN.md Abschnitt 3a Punkt 4, „Unterhalt für jedes Schiff, auch im Verband“): Spielerschiffe mit Befehl zahlen
/// <see cref="EconomyRules.ShipUpkeepPerTick"/> wie KI-Schiffe (Geldsenke, <see cref="FleetUpkeepPaid"/>); das aktive Schiff und Leihschiffe nicht.
/// </summary>
public sealed class HangarSystem : ISimSystem
{
    /// <summary>
    /// Phase 26 (Prüfung Phase 25): Leihmiete läuft täglich — je angefangenem Miettag (<see cref="Hangar.RentalDays"/>), der noch nicht abgerechnet ist, zahlt die
    /// Kasse des Besitzers <see cref="EconomyRules.RentalPerDay"/> an die Verleihstation, notfalls ins Minus (Schulden, sichtbar in HUD und „Meine Fraktion“).
    /// Rückgabe und Verlust rechnen nur noch die offenen Tage ab. Ereignis <see cref="RentCharged"/>.
    /// </summary>
    public static void ChargeRent(Universe u)
    {
        foreach (var ship in u.ShipsById())
        {
            if (!ship.IsPlayer || !ship.IsRental) continue;
            int due = Hangar.RentalDays(u, ship);
            while (ship.RentPaidDays < due)
            {
                ship.RentPaidDays++;
                var wallet = u.WalletOf(ship);
                using var _lbl = MoneyScope.Label(wallet, () => ShipNames.Display(u, ship) + " bei " + (u.Stations.TryGetValue(ship.RentedFrom, out var rs) ? rs.Name : "?"));   // Geldverlauf
                float rent = u.Rules.RentalPerDay;
                float debt = MathF.Max(0f, rent - MathF.Max(0f, wallet.Credits));
                using (MoneyScope.Enter(wallet, MoneyCat.Rent)) wallet.Credits -= rent;
                if (u.Stations.TryGetValue(ship.RentedFrom, out var st)) st.Credits += rent;
                u.Events.Publish(new RentCharged(ship.Id, ship.RentedFrom, ship.RentPaidDays, rent, debt));
            }
        }
    }

    public void Step(Universe u, int dt)
    {
        if (u.Rules.DayTicks <= 0) return;
        ChargeRent(u);
        foreach (var ship in u.Ships.Values.Where(s => Hangar.PaysBerthFee(u, s)).OrderBy(s => s.Id.Value).ToList())   // Runde 36: eine Regel für Anzeige und Buchung
        {
            var st = u.Stations[ship.DockedAt];
            float fee = Hangar.BerthFeePerDay(u, ship) * dt / u.Rules.DayTicks;
            if (fee <= 0f) continue;
            var wallet = u.WalletOf(ship);
            using var _lbl = MoneyScope.Label(wallet, () => ShipNames.Display(u, ship) + " in " + st.Name);   // Geldverlauf
            float paid = MathF.Min(fee, MathF.Max(0f, wallet.Credits));
            using (MoneyScope.Enter(wallet, MoneyCat.Berth)) wallet.Credits -= paid;
            st.Credits += paid;
            u.Events.Publish(new BerthFeePaid(ship.Owner, ship.Id, st.Id, paid, fee - paid));
        }
        float total = 0f;
        ActorId owner = default;
        foreach (var ship in u.ShipsById().Where(s => s.IsPlayer && (s.Id != u.PlayerShip || u.PlayerOnFoot) && s.Command is not null && !s.IsRental).ToList())
        {
            var wallet = u.WalletOf(ship);
            float due = MathF.Min(ShipPricing.FleetUpkeepPerTick(u, ship) * dt, MathF.Max(0f, wallet.Credits));   // Ausgleich (Punkt 6): nach Klassengröße
            using (MoneyScope.Enter(wallet, MoneyCat.UpkeepShip, () => "Flottenunterhalt")) wallet.Credits -= due;
            total += due;
            owner = ship.Owner;
        }
        if (total > 0f) u.Events.Publish(new FleetUpkeepPaid(owner, total));
    }
}
