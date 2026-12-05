using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Comms;

/// <summary>Welle O (B1): friedlicher Anschluss per Vertrag („treaty:&lt;F&gt;“). Vorschau rein, Ausführung über <see cref="TreatyAnnex"/>.</summary>
public sealed class TreatyAction : ICommsAction
{
    public const string KeyId = "treaty";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (!u.Rules.AnnexTreaty || u.PlayerFaction is null) return list;
        foreach (var f in u.NpcFactionIds()) if (TreatyAnnex.Candidate(u, f)) list.Add(Preview(u, $"{KeyId}:{f.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryFaction(offer, KeyId, out var f)) return new(offer, "Anschluss per Vertrag", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        string name = u.Factions.TryGetValue(f, out var fac) ? fac.Name : "?";
        string? issue = TreatyAnnex.Issue(u, f);
        float price = u.IsNpcFaction(f) ? TreatyAnnex.Price(u, f) : 0f;
        return new(offer, $"Anschluss per Vertrag – {name}", issue ?? TreatyAnnex.Preview(u, f), -price, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryFaction(offer, KeyId, out var f)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        if (TreatyAnnex.Issue(u, f) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        float price = TreatyAnnex.Price(u, f);
        string msg = TreatyAnnex.Annex(u, f);
        u.Events.Publish(new CommsActionPerformed(KeyId, f.Value, -price, msg));
        return new ServiceResult(true, 1f, -price, msg);
    }
}

/// <summary>Welle O (B5a): Prestigebau in einem eigenen Sektor („prestige:&lt;Sektor&gt;“).</summary>
public sealed class PrestigeAction : ICommsAction
{
    public const string KeyId = "prestige";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (Prestige.MaxLevel(u) == 0 || u.PlayerFaction is not { } me) return list;
        foreach (var s in u.Sectors.Values.Where(s => s.Owner == me).OrderBy(s => s.Id.Value)) list.Add(Preview(u, $"{KeyId}:{s.Id.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new(offer, "Prestigebau", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        var id = new SectorId(sid);
        string? issue = Prestige.Issue(u, id);
        int next = Prestige.LevelOf(u, id) + 1;
        string name = u.Sectors.TryGetValue(id, out var sec) ? sec.Name : "?";
        float cost = Prestige.MaxLevel(u) >= next ? Prestige.Cost(u, id) : 0f;
        return new(offer, $"{Prestige.Name(next)} – {name}", issue ?? Prestige.Preview(u, id), -cost, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        var id = new SectorId(sid);
        if (Prestige.Issue(u, id) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        float cost = Prestige.Cost(u, id);
        string msg = Prestige.Build(u, id);
        u.Events.Publish(new CommsActionPerformed(KeyId, sid, -cost, msg));
        return new ServiceResult(true, 1f, -cost, msg);
    }
}

/// <summary>Welle O (B5b): Forschungspunkte für die eigene Fraktion kaufen („research:&lt;Projekt&gt;“).</summary>
public sealed class ResearchBuyAction : ICommsAction
{
    public const string KeyId = "research";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public static string KeyFor(string project) => $"{KeyId}:{project}";

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (u.Rules.ResearchBuyFactor <= 0f || !u.Rules.ResearchActive) return list;
        foreach (var p in ResearchPurchase.Projects(u)) list.Add(Preview(u, KeyFor(p.Key)));
        return list;
    }

    static bool TryProject(string offer, out string key)
    {
        key = offer.Length > KeyId.Length + 1 ? offer[(KeyId.Length + 1)..] : "";
        return offer.StartsWith(KeyId + ":", StringComparison.Ordinal) && key.Length > 0 && key.All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!TryProject(offer, out var key)) return new(offer, "Forschung kaufen", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        string? issue = ResearchPurchase.Issue(u, key);
        if (u.Research.Get(key) is not { } p) return new(offer, "Forschung kaufen", "", 0f, false, issue);
        var (pts, cost) = ResearchPurchase.Quote(u, p);
        string preview = $"{pts:0} Forschungspunkte für {p.Name} zu {ResearchPurchase.PricePerPoint(u):0} Cr je Punkt (Senke; nur deine Fraktion — gilt an deinen Werften, Modulwerken und für deinen Baukatalog).";
        return new(offer, $"Forschung kaufen – {p.Name}", issue ?? preview, -cost, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!TryProject(offer, out var key)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        if (ResearchPurchase.Issue(u, key) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        var (_, cost) = ResearchPurchase.Quote(u, u.Research.Get(key)!);
        string msg = ResearchPurchase.Buy(u, key);
        u.Events.Publish(new CommsActionPerformed(KeyId, 0, -cost, msg));
        return new ServiceResult(true, 1f, -cost, msg);
    }
}

/// <summary>Welle O (B5c): eigene Wirtschaftsstation ausbauen („stationup:&lt;Station&gt;“).</summary>
public sealed class StationUpgradeAction : ICommsAction
{
    public const string KeyId = "stationup";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (StationUpgrades.MaxLevel(u) == 0) return list;
        foreach (var st in u.StationsById().Where(st => StationUpgrades.Applies(u, st))) list.Add(Preview(u, $"{KeyId}:{st.Id.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new(offer, "Ausbauen", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        string? issue = StationUpgrades.Issue(u, id);
        if (!u.Stations.TryGetValue(id, out var st)) return new(offer, "Ausbauen", "", 0f, false, issue);
        float cost = StationUpgrades.Cost(u, st);
        return new(offer, $"Ausbauen – {st.Name}", issue ?? StationUpgrades.Preview(u, st), -cost, issue is null, issue);
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (!CommsActions.TryId(offer, KeyId, out var sid)) return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
        var id = new StationId(sid);
        if (StationUpgrades.Issue(u, id) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
        float cost = StationUpgrades.Cost(u, u.Stations[id]);
        string msg = StationUpgrades.Upgrade(u, id);
        u.Events.Publish(new CommsActionPerformed(KeyId, sid, -cost, msg));
        return new ServiceResult(true, 1f, -cost, msg);
    }
}
