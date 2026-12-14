using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Abschleppen als Flottenbefehl (docs/SCHIFFSSLOTS.md 15b): ein eigenes Schiff mit Traktorstrahl-Modul fliegt zum Schleppgut (herrenloses Schiff, eigenes Schiff ohne Befehl
/// oder mit „Halt“), hängt den Strahl an, schleppt es zum Ziel (Station: Ablieferung in den Hangar, eine Werft kauft Wracks ab; oder ein Punkt) und löst ihn dort.
/// Zustand = der <see cref="Tow"/> (Anflug, solange keiner besteht; danach Schlepp). Auf Reisen fährt das Schleppgut per gespiegelter Reise mit (<see cref="Towing.SyncFleet"/>,
/// auch durch Tore); das Tempo bremst Masse und Fracht (<see cref="Towing.Strain"/>). Wie die übrigen Flottenbefehle ruht der Befehl im Gefecht und im Notfall (Ausführer
/// gestoppt = Strahl gelöst, danach beginnt er von vorn). Kein Zufall.
/// </summary>
public sealed class TowExecutor : IOrderExecutor
{
    public string Kind => CommandKinds.Tow;
    public Capability Needs => Capability.None;   // Voraussetzung ist das Modul (Reichweite des Strahls), geprüft in Check

    public string? Check(Universe u, Ship ship, ShipCommand command)
    {
        if (command is not TowCommand c) return "Ziel unbekannt.";
        if (!u.Ships.TryGetValue(c.Target, out var target)) return "Schleppgut unbekannt.";
        if (Towing.FleetIssue(u, ship, target) is { } issue) return issue;
        if (Towing.DestinationIssue(u, target, c.Station, c.Sector) is { } dest) return dest;
        var (ts, _) = ThreatMap.Where(u, target);
        if (!OrderMove.Reachable(u, ship, ts) && ship.Sector != ts) return "Das Schleppgut ist für dieses Schiff nicht erreichbar.";
        var ds = c.Station.Value != 0 ? u.Stations[c.Station].Sector : c.Sector;
        if (!OrderMove.Reachable(u, ship, ds) && ship.Sector != ds && ts != ds) return "Das Ziel ist für dieses Schiff nicht erreichbar.";
        return null;
    }

    public void Start(Universe u, Ship ship, ShipCommand command) { ship.Order = null; ship.CommandStep = 0; ship.NextThinkTick = u.Tick; }

    CommandStatus Fail(Universe u, Ship ship, string why)
    {
        if (Towing.OfTower(u, ship.Id) is { Fleet: true } t) Towing.ReleaseFleet(u, t, "failed", why);
        return CommandStatus.Failed;
    }

    public CommandStatus Step(Universe u, Ship ship, ShipCommand command, int dt)
    {
        var c = (TowCommand)command;
        if (!u.Rules.Towing || !u.Rules.TowFleet) return Fail(u, ship, "Abschleppen ist ausgeschaltet.");
        if (!u.Ships.TryGetValue(c.Target, out var target)) return Fail(u, ship, "Das Schleppgut ist weg.");
        var tow = Towing.OfTower(u, ship.Id);
        if (tow is not null && (tow.Towed != c.Target || !tow.Fleet)) { Towing.ReleaseFleet(u, tow, "ended", "Anderer Schlepp."); tow = null; }
        return tow is null ? Approach(u, ship, c, target) : Haul(u, ship, c, tow, target);
    }

    CommandStatus Approach(Universe u, Ship ship, TowCommand c, Ship target)
    {
        if (OrderMove.StepTransit(u, ship) == OrderMove.Progress.Moving) return CommandStatus.Running;
        if (Towing.FleetIssue(u, ship, target) is { } issue) return Fail(u, ship, issue);
        if (Towing.DestinationIssue(u, target, c.Station, c.Sector) is { } dest) return Fail(u, ship, dest);
        float range = ship.Stats.TractorRange;
        if (ship.Transit is null && ship.DockedAt.Value == 0 && ship.Sector == target.Sector && Vec2.Distance(ship.Position, target.Position) <= MathF.Max(2f, range - 2f))
        {
            Towing.ConnectFleet(u, ship, target);
            ship.CommandStep = 0; ship.NextThinkTick = u.Tick;
            return CommandStatus.Running;
        }
        if (u.Tick < ship.NextThinkTick) return CommandStatus.Running;
        ship.NextThinkTick = u.Tick + 10;
        if (OrderMove.Go(u, ship, target.Sector, target.Position + new Vec2(MathF.Min(8f, range * 0.5f), 0f))) { ship.CommandStep = 0; return CommandStatus.Running; }
        ship.NextThinkTick = u.Tick + OrderMove.RetryTicks;
        return ++ship.CommandStep > OrderMove.MaxRetries ? Fail(u, ship, "Kein Weg zum Schleppgut.") : CommandStatus.Running;
    }

    CommandStatus Haul(Universe u, Ship ship, TowCommand c, Tow tow, Ship target)
    {
        var p = OrderMove.StepTransit(u, ship);
        Towing.SyncFleet(u, tow, ship, target);
        if (p == OrderMove.Progress.Moving) return CommandStatus.Running;
        // angekommen?
        if (c.Station.Value != 0)
        {
            if (!u.Stations.TryGetValue(c.Station, out var st)) return Fail(u, ship, "Die Zielstation ist weg.");
            if (ship.Transit is null && ship.DockedAt == st.Id)
            {
                if (Towing.DeliveryKind(u, st, target) is not { } kind) return Fail(u, ship, "Die Station nimmt das Schleppgut nicht.");
                Towing.Deliver(u, tow, ship, target, st, kind);
                return CommandStatus.Done;
            }
        }
        else if (OrderMove.Near(ship, c.Sector, c.Point, 6f))
        {
            Towing.ReleaseFleet(u, tow, "delivered", "Am Zielpunkt abgelegt — der Strahl löst sich.");
            return CommandStatus.Done;
        }
        if (u.Tick < ship.NextThinkTick) return CommandStatus.Running;
        ship.NextThinkTick = u.Tick + 10;
        var before = ship.Transit;
        // Schleppgut am Kontrollpunkt (Fehlerrunde): jedes Tor der Route prüft auch das Schleppgut — weist eines ab, startet die Reise nicht
        var destSector = c.Station.Value != 0 ? u.Stations[c.Station].Sector : c.Sector;
        var route = ship.Sector == destSector ? null : u.FindRoute(ship.Sector, destSector, GateAccess.ProfileOf(u, ship));
        if (Towing.CarryRouteIssue(u, ship, target, route) is { } gateWhy) return Fail(u, ship, gateWhy);
        bool ok = c.Station.Value != 0
            ? OrderMove.Go(u, ship, u.Stations[c.Station].Sector, u.Stations[c.Station].DockPoint(ship.Id), c.Station)
            : OrderMove.Go(u, ship, c.Sector, c.Point);
        if (ok)
        {
            ship.CommandStep = 0;
            if (ship.Transit is { } t && !ReferenceEquals(t, before))
            {
                Towing.Slow(t, Towing.Strain(u, ship, target).TowerSpeedFactor);   // Last bremst
                Towing.PayCarryTolls(u, ship, target, route);   // Zoll auch für das Schleppgut, wie Travel.Start für den Schlepper
            }
            Towing.SyncFleet(u, tow, ship, target);
            return CommandStatus.Running;
        }
        ship.NextThinkTick = u.Tick + OrderMove.RetryTicks;
        return ++ship.CommandStep > OrderMove.MaxRetries ? Fail(u, ship, "Kein Weg zum Ziel.") : CommandStatus.Running;
    }

    public void Stop(Universe u, Ship ship, ShipCommand command)
    {
        if (Towing.OfTower(u, ship.Id) is { Fleet: true } t) Towing.ReleaseFleet(u, t, "stopped", "Der Schleppbefehl ruht — der Strahl löst sich.");
        OrderMove.StopHere(u, ship);
    }

    public string Describe(Universe u, Ship ship, ShipCommand command)
    {
        var c = (TowCommand)command;
        string what = OrderMove.ShipName(u, c.Target);
        string to = c.Station.Value != 0 ? OrderMove.StationName(u, c.Station) : $"{OrderMove.SectorName(u, c.Sector)} ({c.Point.X:0}, {c.Point.Y:0})";
        bool hooked = Towing.OfTower(u, ship.Id) is { Fleet: true };
        return hooked ? $"Schleppt {what} nach {to}" : $"Fliegt zu {what} (Abschleppen nach {to})";
    }
}
