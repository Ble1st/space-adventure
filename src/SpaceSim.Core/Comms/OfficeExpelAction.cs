using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Comms;

/// <summary>
/// Welle L (4): Comms-Aktion „officeexpel“ — ein fremdes Büro in einem Sektor des Spielers ausweisen (<see cref="PlayerHostOffices.Expel"/>: kein Erlös,
/// kleiner Beziehungsverlust zum Gründer, Sperre für denselben Sektor). Schlüssel streng: <c>officeexpel:&lt;StationId&gt;</c>.
/// </summary>
public sealed class OfficeExpelAction : ICommsAction
{
    public const string KeyId = "officeexpel";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        foreach (var st in PlayerHostOffices.Foreign(u)) list.Add(Preview(u, $"{KeyId}:{st.Id.Value}"));
        return list;
    }

    /// <summary>Angebote für die Büros einer Fraktion (Fraktionsakteur oder Mitgliedsfirma) — Anzeige im Diplomatie-Detail.</summary>
    public static IReadOnlyList<string> KeysFor(Universe u, FactionId f) =>
        PlayerHostOffices.Foreign(u).Where(st => u.FactionOf(st.Owner) == f).Select(st => $"{KeyId}:{st.Id.Value}").ToList();

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new(offer, "Büro ausweisen", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        string? issue = PlayerHostOffices.ExpelIssue(u, id);
        string name = u.Stations.TryGetValue(id, out var st) ? st.Name : "?";
        string pre = st is null ? "" :
            $"Büro von {u.ActorName(st.Owner)} schließen (kein Erlös): Beziehung −{u.Rules.OfficeExpelRelationLoss:0.00}, kein neues Büro dort für {Missions.MissionRules.Rest(u.Rules.OfficeExpelBanTicks)}"
            + (u.Rules.OfficeRentPerDay > 0f ? $"; die Platzmiete ({u.Rules.OfficeRentPerDay:0} Cr/Tag) entfällt." : ".");
        return new(offer, $"Ausweisen – {name}", issue ?? pre, 0f, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        if (PlayerHostOffices.ExpelIssue(u, id) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        string msg = PlayerHostOffices.Expel(u, id);
        u.Events.Publish(new CommsActionPerformed(KeyId, sid, 0f, msg));
        return new ServiceResult(true, 1f, 0f, msg);
    }
}
