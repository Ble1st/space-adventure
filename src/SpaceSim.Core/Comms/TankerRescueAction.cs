using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Comms;

/// <summary>
/// Tankerrettung: Comms-Aktion „rescue“ — einen Tanker (eigenes Schiff mit passendem Treibstoff, sonst die Minizisterne einer Raffinerie) zu einem
/// gestrandeten eigenen Flottenschiff schicken. Schlüssel streng: <c>rescue:&lt;ShipId&gt;</c>. Das aktive Schiff ruft über den Notruf im Menü.
/// </summary>
public sealed class TankerRescueAction : ICommsAction
{
    public const string KeyId = "rescue";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (!TankerRescue.Active(u)) return list;
        foreach (var s in u.ShipsById())
            if (s.Owner == u.PlayerActor && TankerRescue.IsStranded(u, s)) list.Add(Preview(u, $"{KeyId}:{s.Id.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out int id) || !u.Ships.TryGetValue(new ShipId(id), out var ship))
            return new(offer, "Tanker schicken", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        string name = ShipNames.Display(u, ship);
        string? issue = TankerRescue.CallIssue(u, ship);
        if (issue is not null) return new(offer, $"Tanker schicken – {name}", issue, 0f, false, issue);
        var plan = TankerRescue.Plan(u, ship);
        if (plan is null) { const string none = "Kein Tanker erreichbar."; return new(offer, $"Tanker schicken – {name}", none, 0f, false, none); }
        return new(offer, $"Tanker schicken – {name}", TankerRescue.DispatchText(u, plan), -plan.EstimatedCost, true, null);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        var p = Preview(u, offer);
        if (!p.Possible) return new ServiceResult(false, 0f, 0f, p.Reason ?? "Nicht möglich.");
        CommsActions.TryId(offer, KeyId, out int id);
        var r = TankerRescue.Call(u, u.Ships[new ShipId(id)]);
        if (r.Success) u.Events.Publish(new CommsActionPerformed(KeyId, id, 0f, r.Message));
        return new ServiceResult(r.Success, r.Success ? 1f : 0f, 0f, r.Message);
    }
}
