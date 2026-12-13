using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Comms;

/// <summary>
/// Welle S (S4): Comms-Aktion „saving“ — eigene Behörde in den Sparbetrieb schalten oder zurück. Schlüssel streng: <c>saving:on:&lt;StationId&gt;</c>,
/// <c>saving:off:&lt;StationId&gt;</c>.
/// </summary>
public sealed class SavingAction : ICommsAction
{
    public const string KeyId = "saving";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (!GovernmentSaving.Active(u)) return list;
        foreach (var st in PlayerUpkeepOrder.Governments(u)) list.Add(Preview(u, $"{KeyId}:{(GovernmentCosts.IsSaving(u, st) ? "off" : "on")}:{st.Id.Value}"));
        return list;
    }

    static bool Parse(string offer, out bool on, out StationId id)
    {
        on = false; id = default;
        if (CommsActions.TryId(offer, $"{KeyId}:on", out var a)) { on = true; id = new StationId(a); return true; }
        if (CommsActions.TryId(offer, $"{KeyId}:off", out var b)) { id = new StationId(b); return true; }
        return false;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!Parse(offer, out bool on, out var id)) return new(offer, "Sparbetrieb", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        string? issue = GovernmentSaving.Issue(u, id, on);
        string name = u.Stations.TryGetValue(id, out var st) ? st.Name : "?";
        string text = on ? $"Sparbetrieb – {name}" : $"Normalbetrieb – {name}";
        string pre = on
            ? $"Halber Unterhalt (−{(1f - u.Rules.SavingUpkeepFactor) * 100f:0} %); dafür Einfluss ×{u.Rules.SavingInfluenceFactor:0.##}, Sicherheit/Polizeistärke ×{u.Rules.SavingSecurityFactor:0.##}; "
              + "sparen alle Behörden des Sektors, ruht der Zoll (keine Sperren). Jederzeit rückgängig."
            : "Voller Unterhalt, voller Einfluss, voller Schutz; der Zoll läuft wieder.";
        return new(offer, text, issue ?? pre, 0f, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!Parse(offer, out bool on, out var id)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        if (GovernmentSaving.Issue(u, id, on) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        GovernmentSaving.Set(u, id, on);
        string name = u.Stations[id].Name;
        string msg = on ? $"{name} im Sparbetrieb — halber Unterhalt, geringere Wirkung." : $"{name} wieder im Normalbetrieb.";
        u.Events.Publish(new CommsActionPerformed(KeyId, id.Value, 0f, msg));
        return new ServiceResult(true, 1f, 0f, msg);
    }
}

/// <summary>Welle S (S5): Ausbaulinie „Effizienz“ einer eigenen Behörde („efficiency:&lt;Station&gt;“).</summary>
public sealed class EfficiencyAction : ICommsAction
{
    public const string KeyId = "efficiency";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (GovernmentEfficiency.MaxLevel(u) == 0) return list;
        foreach (var st in PlayerUpkeepOrder.Governments(u)) list.Add(Preview(u, $"{KeyId}:{st.Id.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new(offer, "Effizienz ausbauen", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        string? issue = GovernmentEfficiency.Issue(u, id);
        if (!u.Stations.TryGetValue(id, out var st)) return new(offer, "Effizienz ausbauen", "", 0f, false, issue);
        return new(offer, $"Effizienz ausbauen – {st.Name}", issue ?? GovernmentEfficiency.Preview(u, st), -GovernmentEfficiency.Cost(u, st), issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        if (GovernmentEfficiency.Issue(u, id) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        float cost = GovernmentEfficiency.Cost(u, u.Stations[id]);
        string msg = GovernmentEfficiency.Upgrade(u, id);
        u.Events.Publish(new CommsActionPerformed(KeyId, sid, -cost, msg));
        return new ServiceResult(true, 1f, -cost, msg);
    }
}
