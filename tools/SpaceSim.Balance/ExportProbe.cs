using System.Globalization;
using System.Text;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

/// <summary>
/// Export auf Zufallskarten (docs/ZUFALLSKARTE.md „Export auf großen Karten“): <c>--probe export</c> — je Kettenware Fahrten, Ø Sprünge zwischen
/// Verkäufer und Abnehmer, wohin Konsum- und Luxusgüter gehen (Kolonie / Exportsenke / Lager), und je
/// Konsumgüterfabrik und Luxuswerkstatt die Sprünge zur nächsten Stahl-/Elektronik-/Platinquelle und zur nächsten Exportsenke. Reine Messung.
/// </summary>
sealed class ExportProbe
{
    static readonly string[] Goods = { "iron_ore", "copper_ore", "silicon", "platinum_ore", "steel", "copper", "wafers", "electronics", "platinum", "consumer_goods", "luxury_goods" };
    readonly Dictionary<string, (int n, long hops, double units)> _acc = new(StringComparer.Ordinal);
    readonly Dictionary<string, double> _dest = new(StringComparer.Ordinal);
    readonly Dictionary<ShipId, SectorId> _minedIn = new();

    public void Attach(Universe u) => u.Events.Raised += e =>
    {
        switch (e)
        {
            case TradeCompleted tc when u.Stations.TryGetValue(tc.From, out var a) && u.Stations.TryGetValue(tc.To, out var b):
                Note(u, u.Goods[tc.Good].Key, a.Sector, b.Sector, tc.Amount, b);
                break;
            case ContactMined cm: _minedIn[cm.Ship] = cm.Sector; break;
            case MinerShot ms: _minedIn[ms.Ship] = ms.Sector; break;
            case MineDelivered md when u.Stations.TryGetValue(md.To, out var c) && u.Ships.TryGetValue(md.Ship, out var s):
                Note(u, u.Goods[md.Good].Key, _minedIn.TryGetValue(md.Ship, out var ms0) ? ms0 : s.Sector, c.Sector, md.Amount, c);
                break;
        }
    };

    void Note(Universe u, string key, SectorId from, SectorId to, float amount, Station dest)
    {
        if (Array.IndexOf(Goods, key) < 0) return;
        int h = Math.Max(0, u.Hops(from, to));
        var a = _acc.GetValueOrDefault(key);
        _acc[key] = (a.n + 1, a.hops + h, a.units + amount);
        if (key is "consumer_goods" or "luxury_goods" or "electronics" or "steel" or "copper_ore")
        {
            string kind = SpaceSim.Core.Simulation.ExportRules.ConfigOf(u, dest) is not null ? "Senke" : dest.TypeKey == "colony" ? "Kolonie" : dest.TypeKey;
            _dest[$"{key} → {kind}"] = _dest.GetValueOrDefault($"{key} → {kind}") + amount;
        }
    }

    public string Report(Universe u)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("Exportsonde: Ø Sprünge je Lieferung (Fahrten, Einheiten)\n");
        foreach (var g in Goods)
            if (_acc.TryGetValue(g, out var a) && a.n > 0)
                sb.AppendLine($"  {g,-15} {a.n,6} Fahrten, {a.units,9:0} E., Ø {((double)a.hops / a.n).ToString("0.00", ci)} Sprünge");
        foreach (var kv in _dest.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.AppendLine($"  {kv.Key}: {kv.Value:0}");
        // Nähe der Endfabriken zu Zutaten und Senken
        int Near(Station st, Func<Station, bool> pred)
        {
            int best = 99;
            foreach (var o in u.Stations.Values)
                if (!o.IsBuildSite && pred(o)) { int h = u.Hops(st.Sector, o.Sector); if (h >= 0 && h < best) best = h; }
            return best;
        }
        bool Makes(Station s, string key) => u.FindGood(key) is { } g && s.Production.Any(r => r.Outputs.ContainsKey(g.Id));
        // Erzgürtel: Sektoren mit Gürtel je Erzklasse; Abnehmer je Erz
        foreach (var (ore, proc) in new[] { ("iron_ore", "steelworks"), ("copper_ore", "copper_smelter"), ("silicon", "wafer_fab"), ("platinum_ore", "platinum_refinery") })
        {
            var procs = u.Stations.Values.Where(s => s.TypeKey == proc && !s.IsBuildSite).ToList();
            if (procs.Count == 0) continue;
            sb.AppendLine($"  {proc} ×{procs.Count}: eigener Sektor hat Gürtel mit {ore}: {procs.Count(s => u.Sectors[s.Sector].Fields.Any(f => u.AsteroidClasses.TryGetValue(f.ClassKey, out var ac) && ac.Yields.Any(y => u.Goods[y.Good].Key == ore)))}");
        }
        foreach (var (type, ins) in new[] { ("goods_factory", new[] { "steel", "electronics" }), ("luxury_workshop", new[] { "platinum", "electronics" }) })
        {
            var list = u.Stations.Values.Where(s => s.TypeKey == type && !s.IsBuildSite).ToList();
            if (list.Count == 0) continue;
            var parts = ins.Select(k => $"{k} Ø {list.Average(s => Near(s, o => Makes(o, k))).ToString("0.0", ci)}");
            sb.AppendLine($"  {type} ×{list.Count}: nächste Quelle " + string.Join(", ", parts) + $", nächste Senke Ø {list.Average(s => Near(s, o => SpaceSim.Core.Simulation.ExportRules.ConfigOf(u, o) is not null)).ToString("0.0", ci)} Sprünge");
        }
        return sb.ToString();
    }
}
