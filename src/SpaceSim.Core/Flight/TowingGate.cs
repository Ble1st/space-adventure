using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Flight;

/// <summary>
/// Schleppgut am Tor (Fehlerrunde nach den Prüfern, docs/SCHIFFSSLOTS.md 15b „Schleppgut am Kontrollpunkt“): das gezogene Schiff passiert den Kontrollpunkt wie jedes
/// Schiff — dieselbe Prüfung <see cref="GateAccess.Evaluate"/> mit seiner eigenen Fracht (Embargo, Schmuggelware) im Namen des Schleppers (dessen Besitzer haftet:
/// Verbrechen und Zoll gehen an ihn). Abgewiesen → der Schlepp endet vor dem Tor (das Schleppgut bleibt diesseits), Zoll zahlt die Kasse des Schleppers.
/// Vorher rief <see cref="SyncFleet"/>/<see cref="JumpWith"/> <c>StartTransit</c>/<c>MoveShip</c> direkt, das Schleppgut umging Zoll, Embargo und Schmuggelprüfung.
/// Nur Spielerschleppe (manuell und Flottenbefehl) — die KI schleppt nicht, die NPC-Welt bleibt bit-gleich.
/// </summary>
public static partial class Towing
{
    /// <summary>Mobilitätsprofil des Schleppguts: Besitzer = der des Schleppers (er bringt es durch), beladen und Tarnung nach dem Schleppgut selbst.</summary>
    public static MobilityProfile CarryProfile(Universe u, Ship tower, Ship towed)
    {
        var own = GateAccess.ProfileOf(u, towed);
        return MobilityProfile.For(tower.Owner, own.Laden, own.Stealth);
    }

    /// <summary>Rein: weist das Tor das Schleppgut ab? Liefert die Passage (Zoll, Grund, Verbrechen) für das Schleppgut.</summary>
    public static GatePassage CarryPassage(Universe u, Ship tower, Ship towed, Gate gate) => GateAccess.Evaluate(u, gate, CarryProfile(u, tower, towed), towed);

    /// <summary>
    /// Manueller Schlepp (<see cref="EconomyRules.TowCarry"/>): das aktive Spielerschiff springt mit Schleppgut durchs Tor. Prüft das Schleppgut wie
    /// <see cref="GateAccess.TryPlayerJump"/> den Schlepper (Torsensor für versiegelte Auftragsfracht, Verbrechen bei Schmuggelware, Zoll aus der Kasse des Schleppers;
    /// leere Kasse = abgewiesen, kein Verbrechen). null = das Schleppgut darf mit, sonst die Meldung (die Ansicht löst den Strahl vor dem Sprung).
    /// </summary>
    public static string? CarryGateIssue(Universe u, Ship tower, Ship towed, Gate gate)
    {
        if (gate.Wormhole) return null;
        var pass = CarryPassage(u, tower, towed, gate);
        if (!pass.Allowed)
        {
            if (pass.Crime is { } crime && pass.Authority is { } auth && u.Rules.SecurityActive)
            {
                Wanted.Report(u, tower.Owner, auth, crime);
                return $"Schleppgut abgewiesen: {pass.Reason} — {SecurityNames.Crime(crime)} gemeldet. Der Strahl löst sich vor dem Tor.";
            }
            return $"Schleppgut abgewiesen: {pass.Reason}. Der Strahl löst sich vor dem Tor.";
        }
        MissionContraband.AtGate(u, towed, gate);
        if (pass.Toll > 0f)
        {
            if (GateAccess.BrokeAtToll(u, tower) || u.WalletOf(tower).Credits + 0.01f < pass.Toll)
                return $"Zoll für das Schleppgut ({pass.Toll:0} Cr) nicht bezahlbar — der Strahl löst sich vor dem Tor.";
            GateAccess.PayToll(u, tower, gate, pass);
        }
        return null;
    }

    /// <summary>
    /// Flottenschlepp: vor dem Antritt einer Schleppreise über die Tore <paramref name="route"/> — weist eines das Schleppgut ab, startet die Reise nicht (Meldung; der
    /// Befehl scheitert, der Strahl löst sich, kein Verbrechen: das Schiff kommt nie an den Kontrollpunkt). Sonst null; den Zoll zahlt <see cref="PayCarryTolls"/>
    /// nach dem Antritt (wie <see cref="Travel.Start"/> den des Schleppers).
    /// </summary>
    public static string? CarryRouteIssue(Universe u, Ship tower, Ship towed, IReadOnlyList<GateId>? route)
    {
        if (route is null) return null;
        foreach (var gid in route)
        {
            if (!u.Gates.TryGetValue(gid, out var gate) || gate.Wormhole) continue;
            var pass = CarryPassage(u, tower, towed, gate);
            if (!pass.Allowed) return $"Das Schleppgut darf nicht durch das Tor ({pass.Reason}) — der Strahl löst sich.";
        }
        return null;
    }

    /// <summary>Flottenschlepp: Zoll für das Schleppgut je Tor der Route aus der Kasse des Schleppers (an die Sektorfraktion).</summary>
    public static void PayCarryTolls(Universe u, Ship tower, Ship towed, IReadOnlyList<GateId>? route)
    {
        if (route is null || !u.AccessRestricted) return;
        foreach (var gid in route)
        {
            if (!u.Gates.TryGetValue(gid, out var gate) || gate.Wormhole) continue;
            var pass = CarryPassage(u, tower, towed, gate);
            if (pass.Toll > 0f) GateAccess.PayToll(u, tower, gate, pass);
        }
    }
}
