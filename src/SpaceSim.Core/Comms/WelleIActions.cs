using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Comms;

/// <summary>Welle I (2): besiegte KI-Fraktion eingliedern („annex:&lt;F&gt;“). Vorschau rein, Ausführung über <see cref="Annexation"/>.</summary>
public sealed class AnnexAction : ICommsAction
{
    public const string KeyId = "annex";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (!u.Rules.AnnexDefeated || u.PlayerFaction is null) return list;
        foreach (var f in u.NpcFactionIds()) if (Annexation.Defeated(u, f)) list.Add(Preview(u, $"{KeyId}:{f.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryFaction(offer, KeyId, out var f)) return new(offer, "Eingliedern", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        string name = u.Factions.TryGetValue(f, out var fac) ? fac.Name : "?";
        string? issue = Annexation.Issue(u, f);
        float price = u.IsNpcFaction(f) ? Annexation.Price(u, f) : 0f;
        return new(offer, $"Eingliedern – {name}", issue ?? Annexation.Preview(u, f), -price, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryFaction(offer, KeyId, out var f)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        if (Annexation.Issue(u, f) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        float price = Annexation.Price(u, f);
        string msg = Annexation.Annex(u, f);
        u.Events.Publish(new CommsActionPerformed(KeyId, f.Value, -price, msg));
        return new ServiceResult(true, 1f, -price, msg);
    }
}

/// <summary>Welle I (3): erobertes Hauptquartier in eine Sektor-Behörde umwidmen („hqconvert:&lt;Station&gt;“).</summary>
public sealed class HqConvertAction : ICommsAction
{
    public const string KeyId = "hqconvert";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (!u.Rules.HqConvert) return list;
        foreach (var st in PlayerHq.All(u)) list.Add(Preview(u, $"{KeyId}:{st.Id.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new(offer, "Umwidmen", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        string name = u.Stations.TryGetValue(id, out var st) ? st.Name : "?";
        string? issue = HqConversion.Issue(u, id);
        var t = HqConversion.Target(u);
        float cost = t is null ? 0f : HqConversion.Cost(u, t);
        return new(offer, $"In Sektor-Behörde umwidmen – {name}",
            issue ?? $"{cost:0} Cr einmalig: das Hauptquartier wird eine Sektor-Behörde (Einfluss {t?.Influence ?? 0:0.#}) — der Sektor bleibt deiner, Unterhalt einer Behörde.",
            -cost, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        if (HqConversion.Issue(u, id) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        float cost = HqConversion.Cost(u, HqConversion.Target(u)!);
        string msg = HqConversion.Convert(u, id);
        u.Events.Publish(new CommsActionPerformed(KeyId, sid, -cost, msg));
        return new ServiceResult(true, 1f, -cost, msg);
    }
}

/// <summary>Welle I (7): NPC-Wirtschaftsstation in einem eigenen Sektor kaufen („stationbuy:&lt;Station&gt;“).</summary>
public sealed class StationBuyAction : ICommsAction
{
    public const string KeyId = "stationbuy";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (!u.Rules.StationBuyOffers || u.PlayerFaction is null) return list;
        foreach (var st in StationBuy.Candidates(u)) list.Add(Preview(u, $"{KeyId}:{st.Id.Value}"));
        return list;
    }

    /// <summary>Angebote für die Stationen eines Besitzers (Fraktion) — Anzeige im Diplomatie-Detail.</summary>
    public static IReadOnlyList<string> KeysFor(Universe u, FactionId f) =>
        !u.Rules.StationBuyOffers ? Array.Empty<string>()
        : StationBuy.Candidates(u).Where(st => u.FactionOf(st.Owner) == f).Select(st => $"{KeyId}:{st.Id.Value}").ToList();

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new(offer, "Station kaufen", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        if (!u.Stations.TryGetValue(id, out var st)) return new(offer, "Station kaufen", "", 0f, false, "Station unbekannt.");
        string? issue = StationBuy.Issue(u, id);
        float price = StationBuy.Candidate(u, st) ? StationBuy.Price(u, st) : 0f;
        return new(offer, $"Kaufen – {st.Name}",
            issue ?? $"{price:0} Cr an {u.ActorName(st.Owner)} (Baukosten × {u.Rules.StationBuyFactor:0.#}, dazu Kasse und Lager). Danach deine Station: Unterhalt aus ihrer Kasse, sonst aus deiner.",
            -price, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        if (StationBuy.Issue(u, id) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        float price = StationBuy.Price(u, u.Stations[id]);
        string msg = StationBuy.Buy(u, id);
        u.Events.Publish(new CommsActionPerformed(KeyId, sid, -price, msg));
        return new ServiceResult(true, 1f, -price, msg);
    }
}
