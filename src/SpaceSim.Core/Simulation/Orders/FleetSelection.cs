using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>Ergebnis eines Befehls an eine Mehrfachauswahl: wie viele Einheiten (Verband oder Einzelschiff) ihn bekamen und die Gründe der übrigen.</summary>
public sealed record SelectionResult(int Given, IReadOnlyList<string> Refused, string Message, int AcceptedShips = 0)
{
    public bool Any => Given > 0;
}

/// <summary>
/// Verbandsbildschirm (Handytest: „Eigener UI-Screen für Verbandbildung mit Befehl für ganzen Verband und Mehrfachauswahl eigener Schiffe“): Aktionen für
/// eine Auswahl eigener Schiffe über die bestehende Core-API (<see cref="Squadrons"/>, <see cref="Commands"/>) — keine neue Regel. Befehlskapazität und
/// die ehrliche Kapazität (Welle H2) gelten unverändert: Einzelbefehle nur über <see cref="Commands.Give"/> ohne <c>ignoreCapacity</c>, Verbände über
/// <see cref="Squadrons.Command"/>. Feste Reihenfolge (Auswahlreihenfolge bzw. Id), keine Zufallszahl.
/// </summary>
public static class FleetSelection
{
    /// <summary>Gültige Auswahl: eigene Schiffe in der Reihenfolge der Ids (doppelte und fremde fallen weg).</summary>
    public static List<Ship> Ships(Universe u, IEnumerable<ShipId> ids) =>
        ids.Distinct().Select(id => u.Ships.GetValueOrDefault(id)).Where(s => s is not null && s.IsPlayer && s.Owner == u.PlayerActor)
           .Select(s => s!).OrderBy(s => s.Id.Value).ToList();

    /// <summary>Grund, warum aus der Auswahl kein neuer Verband mit <paramref name="leader"/> gebildet werden kann (null = möglich).</summary>
    public static string? FormIssue(Universe u, Ship leader, IReadOnlyList<Ship> selection)
    {
        if (selection.Count < 2) return "Mindestens zwei Schiffe wählen.";
        if (!selection.Any(s => s.Id == leader.Id)) return "Der Anführer muss zur Auswahl gehören.";
        if (selection.FirstOrDefault(s => s.Squadron.Value != 0) is { } inSq) return $"{OrderMove.ShipName(u, inSq.Id)} gehört schon zu einem Verband – erst entfernen oder den Verband auflösen.";
        if (selection.Count > u.Rules.SquadronMaxMembers) return $"Höchstens {u.Rules.SquadronMaxMembers} Schiffe je Verband.";
        if (selection.Any(s => s.Id == u.PlayerShip) && leader.Id != u.PlayerShip) return "Das aktive Schiff kann nur Anführer sein.";
        var (_, cap) = Commands.Capacity(u, u.PlayerActor);
        if (Squadrons.Of(u, u.PlayerActor).Count >= cap) return $"Befehlskapazität erreicht ({Commands.Count(cap, "Verband", "Verbände")}) – Schiffe einem bestehenden Verband hinzufügen oder mehr Besitz hebt die Befehlsstufe.";
        return null;
    }

    /// <summary>Bildet aus der Auswahl einen Verband (Anführer <paramref name="leader"/>, Formation <paramref name="formation"/>). null (mit Grund) = nichts geändert.</summary>
    public static Squadron? Form(Universe u, Ship leader, IReadOnlyList<Ship> selection, Formation formation, out string message)
    {
        if (FormIssue(u, leader, selection) is { } issue) { message = issue; return null; }
        var sq = Squadrons.Create(u, leader, "", out message);
        if (sq is null) return null;
        sq.Formation = formation;
        int joined = 0;
        var refused = new List<string>();
        foreach (var s in selection)
        {
            if (s.Id == leader.Id) continue;
            if (Squadrons.Join(u, sq, s, out var jm)) joined++; else refused.Add($"#{s.Id.Value}: {jm}");
        }
        message = $"{sq.Name} gebildet: Anführer {OrderMove.ShipName(u, leader.Id)}, {Commands.Count(joined, "Begleiter", "Begleiter")}, Formation {CommandNames.Formation(formation)}."
                  + (refused.Count > 0 ? " Nicht dabei: " + string.Join("; ", refused) : "");
        return sq;
    }

    /// <summary>Fügt die freien Schiffe der Auswahl dem Verband hinzu. Liefert die Zahl der neuen Mitglieder.</summary>
    public static int Add(Universe u, Squadron sq, IReadOnlyList<Ship> selection, out string message)
    {
        int n = 0;
        var refused = new List<string>();
        foreach (var s in selection)
        {
            if (s.Squadron == sq.Id) continue;
            if (Squadrons.Join(u, sq, s, out var jm)) n++; else refused.Add($"#{s.Id.Value}: {jm}");
        }
        message = n > 0 ? $"{sq.Name}: {Commands.Count(n, "Schiff", "Schiffe")} hinzugefügt." : "Kein Schiff hinzugefügt.";
        if (refused.Count > 0) message += " " + string.Join("; ", refused);
        return n;
    }

    /// <summary>Nimmt die Schiffe der Auswahl aus ihren Verbänden (Anführer zuletzt; Runde 36: über der Kapazität verweigert). Liefert die Zahl.</summary>
    public static int Remove(Universe u, IReadOnlyList<Ship> selection, out string message)
    {
        int n = 0;
        var refused = new List<string>();
        foreach (var s in selection.OrderBy(s => Squadrons.Get(u, s)?.Leader == s.Id ? 1 : 0).ThenBy(s => s.Id.Value))
        {
            if (s.Squadron.Value == 0) continue;
            if (Squadrons.Leave(u, s, out var lm)) n++; else refused.Add($"#{s.Id.Value}: {lm}");
        }
        message = n > 0 ? $"{Commands.Count(n, "Schiff", "Schiffe")} aus dem Verband genommen." : "Kein Schiff entfernt.";
        if (refused.Count > 0) message += " " + string.Join("; ", refused);
        return n;
    }

    /// <summary>
    /// Ein Befehl an die ganze Auswahl. Jeder Verband, dessen Anführer gewählt ist, bekommt ihn einmal (<see cref="Squadrons.Command"/>); freie Schiffe
    /// bekommen ihn einzeln über <see cref="Commands.Give"/> (Befehlskapazität gilt). Mitglieder ohne gewählten Anführer folgen weiter ihrem Verband,
    /// das aktive Schiff mit Person an Bord steuert der Spieler selbst. <paramref name="make"/> baut den Befehl je Einheit (null = für diese Einheit nicht möglich).
    /// </summary>
    public static SelectionResult Give(Universe u, IReadOnlyList<Ship> selection, Func<Ship, ShipCommand?> make)
    {
        int given = 0, accepted = 0;
        var refused = new List<string>();
        var done = new HashSet<SquadronId>();
        string first = "";
        foreach (var s in selection)
        {
            if (Squadrons.Get(u, s) is { } sq && sq.Members.Count > 1)
            {
                if (done.Contains(sq.Id)) continue;
                if (!selection.Any(x => x.Id == sq.Leader)) { refused.Add($"{OrderMove.ShipName(u, s.Id)}: folgt {sq.Name} (Anführer wählen)"); continue; }
                done.Add(sq.Id);
                var lead = u.Ships[sq.Leader];
                if (make(lead) is not { } scmd) { refused.Add($"{sq.Name}: kein passendes Ziel"); continue; }
                if (Squadrons.Command(u, sq, scmd, out var sm)) { given++; accepted += selection.Count(x => x.Squadron == sq.Id); if (first.Length == 0) first = sm; }
                else refused.Add($"{sq.Name}: {sm}");
                continue;
            }
            if (s.Id == u.PlayerShip && !u.PlayerOnFoot) { refused.Add($"{OrderMove.ShipName(u, s.Id)}: aktives Schiff – du steuerst selbst"); continue; }
            if (make(s) is not { } cmd) { refused.Add($"{OrderMove.ShipName(u, s.Id)}: kein passendes Ziel"); continue; }
            if (Commands.Give(u, s, cmd, out var m)) { given++; accepted++; if (first.Length == 0) first = $"{OrderMove.ShipName(u, s.Id)}: {m}"; }
            else refused.Add($"{OrderMove.ShipName(u, s.Id)}: {m}");
        }
        string msg = given == 0 ? "Kein Schiff hat den Befehl erhalten."
            : given == 1 ? first : $"{Commands.Count(given, "Einheit", "Einheiten")} erhielten den Befehl.";
        if (refused.Count > 0) msg += $" {Commands.Count(refused.Count, "verweigert", "verweigert")}: " + string.Join("; ", refused);
        return new SelectionResult(given, refused, msg, accepted);
    }

    // ── Befehlsraster und Ziele für eine Auswahl (gemeinsam für „Verbände“ und die Mehrfachauswahl im Besitz) ──

    /// <summary>Befehle im Raster (Reihenfolge).</summary>
    public static readonly string[] Kinds = { CommandKinds.Hold, CommandKinds.Return, CommandKinds.GoTo, CommandKinds.Patrol, CommandKinds.Guard, CommandKinds.Escort,
        CommandKinds.Follow, CommandKinds.Trade, CommandKinds.Mine, CommandKinds.Attack, CommandKinds.Supply, CommandKinds.Tow };
    /// <summary>Befehle, die erst ein Ziel brauchen.</summary>
    public static readonly string[] Targeted = { CommandKinds.GoTo, CommandKinds.Patrol, CommandKinds.Guard, CommandKinds.Escort, CommandKinds.Follow, CommandKinds.Attack, CommandKinds.Tow };

    /// <summary>Befehl ohne Ziel für ein Schiff (Halten, Heimkehr, Handel, Schürfen, Versorgen); null für Befehle mit Ziel oder unbekannte.</summary>
    public static ShipCommand? SimpleCommand(Universe u, string kind, Ship s) => kind switch
    {
        CommandKinds.Hold => new HoldCommand(),
        CommandKinds.Return => new ReturnCommand(),
        CommandKinds.Trade => new TradeCommand(DefaultLimits(u, s)),
        CommandKinds.Mine => new MineCommand(DefaultLimits(u, s)),
        CommandKinds.Supply => new SupplyCommand(ThreatMap.Where(u, s).Sector),
        _ => null,
    };

    static AutoLimits DefaultLimits(Universe u, Ship s) => new(s.Sector, u.Rules.AutoRadiusJumps, u.Rules.AutoMaxBuyFactor, u.Rules.AutoReserve);

    /// <summary>Eine Zielwahl für einen Befehl mit Ziel (<paramref name="Command"/> ist für jedes Schiff derselbe).</summary>
    public sealed record TargetOption(string Label, string Sub, ShipCommand Command);

    static int Hops(Universe u, SectorId from, SectorId to) => from == to ? 0 : u.FindRoute(from, to)?.Count ?? int.MaxValue;
    static string SectorLabel(Universe u, SectorId id) => u.Sectors.TryGetValue(id, out var s) ? s.Name : "?";

    /// <summary>Mögliche Ziele für <paramref name="kind"/> (nach Entfernung vom Anführer <paramref name="lead"/> geordnet); leer bei Befehlen ohne Ziel.</summary>
    public static List<TargetOption> Targets(Universe u, string kind, IReadOnlyList<Ship> selection, Ship lead)
    {
        var options = new List<TargetOption>();
        switch (kind)
        {
            case CommandKinds.GoTo:
            case CommandKinds.Guard:
                foreach (var st in u.Stations.Values.Where(s => !s.IsBuildSite && Intel.Knowledge.KnowsStation(u, s.Id))
                    .OrderBy(s => Hops(u, lead.Sector, s.Sector)).ThenBy(s => s.Id.Value).Take(24))
                    options.Add(new(st.Name, SectorLabel(u, st.Sector), kind == CommandKinds.GoTo ? new GoToCommand(default, default, st.Id) : new GuardCommand(st.Id)));
                break;
            case CommandKinds.Patrol:
                foreach (var sec in u.Sectors.Values.OrderBy(s => Hops(u, lead.Sector, s.Id)).ThenBy(s => s.Id.Value))
                    options.Add(new(sec.Name, "", new PatrolCommand(new[] { sec.Id })));
                break;
            case CommandKinds.Escort:
            case CommandKinds.Follow:
                foreach (var other in PlayerFleet.Owned(u).Where(s => !selection.Any(x => x.Id == s.Id)).OrderBy(s => s.Id.Value))
                    options.Add(new(ShipNames.Display(u, other), other.Id == u.PlayerShip ? "aktiv" : SectorLabel(u, other.Sector),
                        kind == CommandKinds.Escort ? new EscortCommand(other.Id) : new FollowCommand(other.Id)));
                break;
            case CommandKinds.Attack:
                foreach (var t in FleetTargets.Attack(u, lead).Take(24)) options.Add(new(t.Label, t.Sub, t.Command));
                break;
            case CommandKinds.Tow:   // Abschleppen (15b): Ziele des Anführers; Schiffe ohne Strahl lehnen den Befehl einzeln ab (Gründe in der Ergebniszeile)
                foreach (var t in FleetTargets.Tow(u, selection.FirstOrDefault(s => s.Stats.TractorRange > 0f) ?? lead)) options.Add(new(t.Label, t.Sub, t.Command));
                break;
        }
        return options;
    }

    /// <summary>Ergebniszeile für den Spieler: „4 von 5 übernommen – #7: kein Frachtraum“ (<paramref name="total"/> = Zahl der gewählten Schiffe).</summary>
    public static string Summary(SelectionResult r, int total) =>
        r.Given == 0 && r.Refused.Count == 0 ? "Kein Schiff hat den Befehl erhalten."
        : $"{r.AcceptedShips} von {total} übernommen" + (r.Refused.Count > 0 ? " – " + string.Join("; ", r.Refused) : "");
}
