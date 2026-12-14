using SpaceSim.Core.Model;
using SpaceSim.Core.Trading;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Materialübergabe an einer Baustelle (Handytest „Keine fertige Station – kein Andocken“, docs/STATIONEN.md „Baustelle ohne Liegeplatz“): mit der Regel
/// <see cref="EconomyRules.SiteNoDock"/> dockt niemand an einer Baustelle an; der Spieler übergibt die Fracht, die die Baustelle braucht, im Raum. Die Buchung ist
/// dieselbe wie der Verkauf im Dock-Handel (<see cref="TradeActions.Sell"/>: Treuhandpreise, Annahmegrenzen, Rückkaufdeckel, <c>ConstructionDelivered</c>) —
/// nur der Ort ist ein anderer. Rein bis auf die Buchung.
/// </summary>
public static class SiteHandover
{
    /// <summary>Waren an Bord, die die Baustelle gerade annimmt (Ware, Menge nach der Verkaufsregel), in GoodId-Reihenfolge.</summary>
    public static List<(GoodId Good, float Units)> Acceptable(Universe u, Ship ship, Station site)
    {
        var list = new List<(GoodId, float)>();
        if (site.Site is not { Abandoned: false }) return list;
        foreach (var good in ship.Cargo.Keys.OrderBy(k => k.Value))
        {
            float have = ship.Cargo[good];
            if (have <= 0f || !site.Market.TryGetValue(good, out var e) || e.Price <= 0f) continue;
            var (cap, allCap) = TradeActions.SaleCaps(u, site, good, site.Credits, null, ship);
            float n = TradeActions.SaleUnits(have, have, cap, allCap);
            if (n > 0f) list.Add((good, n));
        }
        return list;
    }

    /// <summary>Liegt das Schiff nah genug an der Baustelle (Abstand zur Außenhaut ≤ <see cref="EconomyRules.SiteHandoverRange"/>)?</summary>
    public static bool InRange(Universe u, Ship ship, Station site) =>
        ship.Sector == site.Sector && Vec2.Distance(ship.Position, site.Position) - site.Radius <= u.Rules.SiteHandoverRange;

    /// <summary>Grund, warum jetzt nichts übergeben werden kann (null = es geht).</summary>
    public static string? Issue(Universe u, Ship ship, Station site)
    {
        if (!u.Rules.SiteNoDock || site.Site is null) return "Das ist keine Baustelle.";
        if (site.Site.Abandoned) return "Die Baustelle ist verlassen.";
        if (ship.Transit is not null || ship.DockedAt.Value != 0 || u.PlayerOnFoot) return "Nur im Raum.";
        if (!InRange(u, ship, site)) return "Zu weit weg — näher an die Baustelle fliegen.";
        if (TradeActions.Refusal(u, ship, site) is { } why) return why;
        if (Acceptable(u, ship, site).Count == 0) return "Die Baustelle braucht nichts von deiner Fracht.";
        return null;
    }

    /// <summary>Übergibt alles Annehmbare (wie „alles verkaufen“ im Dock-Handel); <paramref name="message"/> sagt, was geschah.</summary>
    public static bool Deliver(Universe u, Ship ship, Station site, out string message)
    {
        if (Issue(u, ship, site) is { } why) { message = why; return false; }
        var r = TradeActions.SellAll(u, ship, site);
        if (r.Sold.Count == 0) { message = "Die Baustelle nimmt nichts an."; return false; }
        var parts = r.Sold.OrderBy(kv => kv.Key.Value).Select(kv => $"{kv.Value:0.#} {u.Goods[kv.Key].Name}");
        message = $"Material übergeben: {string.Join(", ", parts)} — Treuhand zahlt {r.Revenue:0} Cr.";
        return true;
    }

    /// <summary>Nächste Baustelle in Übergabereichweite des Schiffs, die etwas von seiner Fracht braucht (null = keine).</summary>
    public static Station? Nearest(Universe u, Ship ship)
    {
        if (!u.Rules.SiteNoDock || !u.Sectors.TryGetValue(ship.Sector, out var sec) || ship.Cargo.Count == 0) return null;
        Station? best = null; float bd = float.MaxValue;
        foreach (var id in sec.Stations)
        {
            if (!u.Stations.TryGetValue(id, out var st) || st.Site is not { Abandoned: false } || !InRange(u, ship, st)) continue;
            float d = Vec2.Distance(ship.Position, st.Position);
            if (d < bd && Acceptable(u, ship, st).Count > 0) { bd = d; best = st; }
        }
        return best;
    }
}
