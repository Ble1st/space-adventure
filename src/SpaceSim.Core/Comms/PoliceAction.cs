using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Comms;

/// <summary>
/// Baustellen-Paket: Comms-Aktion „police“ — eigene Polizeiwache bauen (immer als Baustelle, <see cref="PlayerPolice"/>) oder aufgeben. Schlüssel streng:
/// <c>police:found:&lt;SectorId&gt;</c>, <c>police:close:&lt;StationId&gt;</c>. Angeboten nur in Sektoren, in denen der Spieler eine fertige eigene Behörde hat.
/// </summary>
public sealed class PoliceAction : ICommsAction
{
    public const string KeyId = "police";
    public string Key => KeyId;
    public bool Handles(string offer) => offer.StartsWith(KeyId + ":", StringComparison.Ordinal);

    public IReadOnlyList<CommsOffer> Offers(Universe u)
    {
        var list = new List<CommsOffer>();
        if (u.PlayerFaction is null || !u.Rules.PlayerPolice || !u.Rules.FoundingSites) return list;
        if (u.Ships.TryGetValue(u.PlayerShip, out var ship) && PlayerPolice.HasAuthority(u, ship.Sector)) list.Add(Preview(u, $"{KeyId}:found:{ship.Sector.Value}"));
        foreach (var st in PlayerPolice.Stations(u)) list.Add(Preview(u, $"{KeyId}:close:{st.Id.Value}"));
        return list;
    }

    public CommsOffer Preview(Universe u, string offer)
    {
        if (CommsActions.TryId(offer, $"{KeyId}:found", out var sid))
        {
            var sector = new SectorId(sid);
            string name = u.Sectors.TryGetValue(sector, out var sec) ? sec.Name : "?";
            string? issue = PlayerPolice.FoundIssue(u, sector);
            var t = PlayerPolice.PoliceType(u);
            float cost = t is null ? 0f : PlayerPolice.Cost(u, t);
            float upkeep = t is null ? 0f : PlayerHq.UpkeepPerMinute(u, t);
            return new(offer, $"Polizeiwache bauen – {name}",
                issue ?? $"{cost:0} Cr einmalig, Unterhalt {upkeep:0} Cr/min aus deiner Kasse — Einfluss {t!.Influence:0.#}, Sicherheit {t.Security:0.#} (Abdeckung für höhere Sperrstufen), Gericht, Kopfgeld, Reparatur, Hangar. "
                        + PlayerFounding.SiteHint(u, t),
                -cost, issue is null, issue);
        }
        if (CommsActions.TryId(offer, $"{KeyId}:close", out var stid))
        {
            string? issue = PlayerPolice.CloseIssue(u, new StationId(stid));
            string name = u.Stations.TryGetValue(new StationId(stid), out var st) ? st.Name : "?";
            return new(offer, $"Polizeiwache aufgeben – {name}", issue ?? "Kein Erlös; der Unterhalt endet, Einfluss und Abdeckung fallen weg.", 0f, issue is null, issue);
        }
        return new(offer, "Polizeiwache", "", 0f, false, $"Unbekanntes Angebot '{offer}'.");
    }

    public ServiceResult Execute(Universe u, string offer)
    {
        if (CommsActions.TryId(offer, $"{KeyId}:found", out var sid))
        {
            var sector = new SectorId(sid);
            if (PlayerPolice.FoundIssue(u, sector) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
            float cost = PlayerPolice.Cost(u, PlayerPolice.PoliceType(u)!);
            var st = PlayerPolice.Found(u, sector);
            string msg = PlayerFounding.SiteMessage(u, st, cost);
            u.Events.Publish(new CommsActionPerformed(KeyId, sid, -cost, msg));
            return new ServiceResult(true, 1f, -cost, msg);
        }
        if (CommsActions.TryId(offer, $"{KeyId}:close", out var stid))
        {
            if (PlayerPolice.CloseIssue(u, new StationId(stid)) is { } issue) return new ServiceResult(false, 0f, 0f, issue);
            string name = u.Stations[new StationId(stid)].Name;
            PlayerPolice.Close(u, new StationId(stid));
            string msg = $"{name} aufgegeben.";
            u.Events.Publish(new CommsActionPerformed(KeyId, stid, 0f, msg));
            return new ServiceResult(true, 1f, 0f, msg);
        }
        return new ServiceResult(false, 0f, 0f, $"Unbekanntes Angebot '{offer}'.");
    }
}
