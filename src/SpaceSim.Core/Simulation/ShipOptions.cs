using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Option „Immer tarnen, wenn möglich“ je eigenem Schiff (FLOTTEN.md Abschnitt 23): ein Schiff mit Tarnfeld (<see cref="Cloak"/>) schaltet es selbst ein,
/// sobald die Regeln es erlauben (<see cref="Cloak.ToggleIssue"/>: nicht angedockt, nicht im Gefecht, keine Warnung, genug Leistung), und tut es nach jedem
/// Bruch (Schuss, Treffer, Andocken, Verankern …) erneut, wenn es wieder geht. Nicht für das Schiff, das der Spieler gerade selbst fliegt: dort bleibt die
/// Tarnung seine Sache (Spielerregel „keine Automatik für das eigene aktive Schiff“); die Option bleibt gespeichert und wirkt wieder, sobald er wechselt.
/// Rein, ohne Zufall; läuft im <see cref="JumpCloakSystem"/> in Id-Reihenfolge. Ohne gesetzte Option kostet nichts etwas und die Welt bleibt bitgleich.
/// </summary>
public static class CloakAuto
{
    /// <summary>Steuert die Person dieses Schiff gerade selbst (aktives Schiff an Bord, nicht zu Fuß, nicht im Befehlsstand)?</summary>
    public static bool PlayerFlies(Universe u, Ship ship) => ship.Id == u.PlayerShip && !u.PlayerOnFoot && !u.PlayerSpectates;

    /// <summary>Warum lässt sich die Option bei diesem Schiff nicht einschalten? null = möglich.</summary>
    public static string? SetIssue(Universe u, Ship ship)
    {
        if (!ship.IsPlayer) return "nur für eigene Schiffe";
        if (!u.Rules.Cloaking) return "Tarnfeld abgeschaltet";
        if (!ship.HasModel || ship.Stats.Cloak <= 0f) return "kein Tarnfeld eingebaut";
        return null;
    }

    /// <summary>Option setzen (Einschalten nur mit Tarnfeld, Ausschalten immer). Ein bereits eingeschaltetes Feld bleibt beim Ausschalten der Option an.</summary>
    public static bool Set(Universe u, Ship ship, bool on, out string message)
    {
        if (on && SetIssue(u, ship) is { } issue) { message = $"„Immer tarnen“ nicht möglich: {issue}."; return false; }
        if (!on && !ship.AutoCloak) { message = "„Immer tarnen“ ist schon aus."; return true; }
        ship.AutoCloak = on;
        if (on) Step(u, ship);
        message = !on ? "„Immer tarnen“ aus." : ship.Cloaked ? "„Immer tarnen“ an — getarnt." : $"„Immer tarnen“ an — tarnt, sobald es geht ({Waiting(u, ship)}).";
        return true;
    }

    /// <summary>Kurztext, wie die Option gerade steht (Anzeige).</summary>
    public static string Describe(Universe u, Ship ship)
    {
        if (!ship.AutoCloak) return "aus";
        if (SetIssue(u, ship) is { } issue) return $"an · ohne Wirkung ({issue})";
        if (ship.Cloaked) return "an · getarnt";
        return PlayerFlies(u, ship) ? "an · du steuerst selbst" : $"an · wartet: {Waiting(u, ship)}";
    }

    /// <summary>Grund, warum ein Schiff mit gesetzter Option gerade nicht tarnt (null = es tarnt jetzt).</summary>
    public static string? Blocker(Universe u, Ship ship) =>
        PlayerFlies(u, ship) ? "du steuerst selbst"
        : ship.AnchorRock != 0 ? "verankert (Abbau)"
        : ship.JumpTarget.Value != 0 ? "Sprungantrieb lädt"
        : Cloak.ToggleIssue(u, ship, allowTransit: true);

    static string Waiting(Universe u, Ship ship) => Blocker(u, ship) ?? "gleich";

    /// <summary>Ein Schritt je Tick (aus <see cref="JumpCloakSystem"/>): tarnt ein Schiff mit gesetzter Option, wenn es geht.</summary>
    public static void Step(Universe u, Ship ship)
    {
        if (!ship.AutoCloak || ship.Cloaked || !ship.IsPlayer) return;
        if (Blocker(u, ship) is not null) return;
        Cloak.TurnOn(u, ship, allowTransit: true, reason: "auto");
    }

    /// <summary>Option für mehrere Schiffe setzen (Mehrfachauswahl); liefert (geändert, abgelehnt) und eine Zusammenfassung.</summary>
    public static (int Done, int Refused) SetAll(Universe u, IEnumerable<Ship> ships, bool on, out string summary)
    {
        int done = 0, refused = 0; string? firstIssue = null;
        foreach (var s in ships)
        {
            if (on && SetIssue(u, s) is { } issue) { refused++; firstIssue ??= issue; continue; }
            if (s.AutoCloak != on) { s.AutoCloak = on; if (on) Step(u, s); }
            done++;
        }
        summary = on ? (refused == 0 ? $"„Immer tarnen“ an bei {done} Schiff{(done == 1 ? "" : "en")}." : $"„Immer tarnen“ an bei {done}, nicht möglich bei {refused} ({firstIssue}).")
                     : $"„Immer tarnen“ aus bei {done} Schiff{(done == 1 ? "" : "en")}.";
        return (done, refused);
    }
}

/// <summary>
/// Heimatbasis je eigenem Schiff (FLOTTEN.md Abschnitt 23). Aufgebaut auf <see cref="Ship.HomeBase"/> und <see cref="ReturnExecutor.Home"/> (Heimkehr, Hangar
/// „nach Hause schicken“, Verband): beim Kauf ist es der Kaufort; der Spieler kann eine eigene Wahl treffen (<see cref="Ship.HomeChosen"/>). Eine gewählte Basis gilt
/// zusätzlich (a) für den Notfall (Hülle kritisch, Tank leer, Modulschaden), wenn sie ihn lösen kann (Reparaturdienst bzw. Treibstoff im Markt), und (b) am
/// Ende eines Arbeitsbefehls (<see cref="WorkKinds"/>): das Schiff fliegt heim. Ohne Wahl bleibt alles wie vorher (nächste Reparaturstation, Schiff bleibt stehen).
/// </summary>
public static class ShipHome
{
    /// <summary>Arbeitsbefehle, nach deren Ende ein Schiff mit gewählter Heimatbasis heimfliegt (Ortsbefehle wie „Fliege nach“, Begleiten, Streife bleiben stehen).</summary>
    public static readonly string[] WorkKinds =
    {
        CommandKinds.Attack, CommandKinds.Pursue, CommandKinds.Salvage, CommandKinds.Blockade, CommandKinds.Deliver, CommandKinds.Tow, CommandKinds.Build,
        CommandKinds.Supply, CommandKinds.ExploreSector, CommandKinds.ExploreUniverse,
    };

    /// <summary>Die Heimatbasis, wie sie gilt (Wahl, Kaufort, Verband oder nächste Reparaturstation — dieselbe Regel wie die Heimkehr).</summary>
    public static Station? Current(Universe u, Ship ship) => ReturnExecutor.Home(u, ship);

    /// <summary>Warum kann diese Station nicht Heimatbasis dieses Schiffs werden? null = geht.</summary>
    public static string? Issue(Universe u, Ship ship, Station st)
    {
        if (!ship.IsPlayer) return "nur für eigene Schiffe";
        if (ship.CarrierHome.Value != 0) return "Bordjäger gehören zum Träger";
        if (st.IsBuildSite) return "Baustelle";
        if (!Intel.Knowledge.KnowsStation(u, st)) return "Station unbekannt";
        bool own = st.Owner == ship.Owner;
        if (!own && !(u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Services.Contains(Services.HangarService.ServiceKey))) return "kein Hangar und nicht deine Station";
        if (!own && Outposts.Hostile(u, st, ship)) return "feindliche Station";
        if (!own && u.Actors.TryGetValue(st.Owner, out var a) && a.Kind == ActorKind.Outlaw) return "Station von Gesetzlosen";
        if (!OrderMove.Reachable(u, ship, st.Sector)) return "nicht erreichbar";
        return null;
    }

    /// <summary>Alle möglichen Heimatbasen, nächste (Sprünge) zuerst, dann Id.</summary>
    public static List<Station> Candidates(Universe u, Ship ship) =>
        u.Stations.Values.Where(st => Issue(u, ship, st) is null)
            .OrderBy(st => st.Sector == ship.Sector ? 0 : (u.FindRoute(ship.Sector, st.Sector)?.Count ?? int.MaxValue)).ThenBy(st => st.Id.Value).ToList();

    public static bool Set(Universe u, Ship ship, Station st, out string message)
    {
        if (Issue(u, ship, st) is { } issue) { message = $"Heimatbasis {st.Name} nicht möglich: {issue}."; return false; }
        ship.HomeBase = st.Id;
        ship.HomeChosen = true;
        message = $"Heimatbasis: {st.Name}.";
        return true;
    }

    /// <summary>Wahl zurücknehmen (der Eintrag bleibt, gilt aber nicht mehr für Notfall und Auftragsende).</summary>
    public static void Reset(Ship ship) => ship.HomeChosen = false;

    public static (int Done, int Refused) SetAll(Universe u, IEnumerable<Ship> ships, Station st, out string summary)
    {
        int done = 0, refused = 0; string? first = null;
        foreach (var s in ships)
        {
            if (Issue(u, s, st) is { } issue) { refused++; first ??= issue; continue; }
            Set(u, s, st, out _);
            done++;
        }
        summary = refused == 0 ? $"Heimatbasis {st.Name} für {done} Schiff{(done == 1 ? "" : "e")}." : $"Heimatbasis {st.Name} für {done}, nicht möglich bei {refused} ({first}).";
        return (done, refused);
    }

    /// <summary>Notfallziel: die gewählte Heimatbasis, wenn sie das Problem lösen kann; sonst null (dann gilt die nächste Reparaturstation).</summary>
    public static Station? EmergencyTarget(Universe u, Ship ship)
    {
        if (!ship.HomeChosen || !ship.IsPlayer || !u.Stations.TryGetValue(ship.HomeBase, out var home) || home.IsBuildSite) return null;
        if (!OrderMove.Reachable(u, ship, home.Sector) || Outposts.Hostile(u, home, ship)) return null;
        bool repairs = u.StationTypes.TryGetValue(home.TypeKey, out var t) && t.Services.Contains(Services.RepairService.ServiceKey);
        bool fuel = Refuel.ActiveFuel(ship) is { } f && home.Market.TryGetValue(f, out var e) && e.Amount > 0f && e.Price > 0f;
        return OrderSystem.EmergencyReason(u, ship) == "Tank leer" ? (fuel ? home : null) : (repairs ? home : null);
    }

    /// <summary>Aufruf nach dem regulären Ende eines Befehls (<see cref="OrderSystem"/>): ein Schiff mit gewählter Heimatbasis fliegt nach einem Arbeitsbefehl heim.</summary>
    public static void AfterCommand(Universe u, Ship ship, string kind, bool done)
    {
        if (!done || !ship.HomeChosen || !ship.IsPlayer || ship.Command is not null || ship.Squadron.Value != 0) return;
        if (Array.IndexOf(WorkKinds, kind) < 0 || CloakAuto.PlayerFlies(u, ship)) return;
        if (u.Stations.TryGetValue(ship.HomeBase, out var home) && ship.DockedAt == home.Id) return;
        Commands.Give(u, ship, new ReturnCommand(), out _, ignoreCapacity: true);
    }
}
