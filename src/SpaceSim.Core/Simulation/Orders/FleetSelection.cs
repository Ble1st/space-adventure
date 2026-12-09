using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>Ergebnis eines Befehls an eine Mehrfachauswahl: wie viele Einheiten (Verband oder Einzelschiff) ihn bekamen und die Gründe der übrigen.</summary>
public sealed record SelectionResult(int Given, IReadOnlyList<string> Refused, string Message)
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
        int given = 0;
        var refused = new List<string>();
        var done = new HashSet<SquadronId>();
        string first = "";
        foreach (var s in selection)
        {
            if (Squadrons.Get(u, s) is { } sq && sq.Members.Count > 1)
            {
                if (done.Contains(sq.Id)) continue;
                if (!selection.Any(x => x.Id == sq.Leader)) { refused.Add($"#{s.Id.Value}: folgt {sq.Name} (Anführer wählen)"); continue; }
                done.Add(sq.Id);
                var lead = u.Ships[sq.Leader];
                if (make(lead) is not { } scmd) { refused.Add($"{sq.Name}: kein passendes Ziel"); continue; }
                if (Squadrons.Command(u, sq, scmd, out var sm)) { given++; if (first.Length == 0) first = sm; }
                else refused.Add($"{sq.Name}: {sm}");
                continue;
            }
            if (s.Id == u.PlayerShip && !u.PlayerOnFoot) { refused.Add($"#{s.Id.Value}: aktives Schiff – du steuerst selbst"); continue; }
            if (make(s) is not { } cmd) { refused.Add($"#{s.Id.Value}: kein passendes Ziel"); continue; }
            if (Commands.Give(u, s, cmd, out var m)) { given++; if (first.Length == 0) first = $"#{s.Id.Value}: {m}"; }
            else refused.Add($"#{s.Id.Value}: {m}");
        }
        string msg = given == 0 ? "Kein Schiff hat den Befehl erhalten."
            : given == 1 ? first : $"{Commands.Count(given, "Einheit", "Einheiten")} erhielten den Befehl.";
        if (refused.Count > 0) msg += $" {Commands.Count(refused.Count, "verweigert", "verweigert")}: " + string.Join("; ", refused);
        return new SelectionResult(given, refused, msg);
    }
}
