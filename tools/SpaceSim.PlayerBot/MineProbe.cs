using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Welle R (R2): Schürfer im Endspiel — reine Simulation ab Spielstand (kein Bot). Je Fenster: Schürferzahl und Kapazität, Erzpreise, Abgänge je Grund,
/// Fondskäufe je Aufgabe, warum der Fonds keinen Schürfer kauft (CanGrow-Gründe), Gewinnmesser der Schürfer; Exporte und Händlerpleiten zum Vergleich.
/// Aufruf: --load spielstand.json --mineprobe 200000 [--every 20000].
/// </summary>
static class MineProbe
{
    public static void Run(Universe u, int ticks, int window, TextWriter o)
    {
        var mine = ShipJobs.Default.First(j => j.Role == ShipRole.Miner);
        var dep = new SortedDictionary<string, int>(); var fund = new SortedDictionary<string, int>(); var exp = new SortedDictionary<string, float>();
        float mineRev = 0f; int deliveries = 0, retiredInfo = 0; float tradeRev = 0f;
        u.Events.Raised += e =>
        {
            switch (e)
            {
                case ShipDeparted sd when sd.Role is ShipRole.Miner or ShipRole.Trader:
                    { var k = $"{sd.Role}/{sd.Reason}"; dep[k] = dep.GetValueOrDefault(k) + 1; break; }
                case ShipRetired r when u.Ships.TryGetValue(r.Ship, out var rs) && rs.Role == ShipRole.Miner && retiredInfo++ < 12:
                    o.WriteLine($"  [{u.Tick}] Schürfer #{rs.Id.Value} {rs.ModelKey} ausgemustert: Kasse {rs.Credits:0}, Rate {rs.Profit.Rate:0.000}, Verlust-Ticks {rs.Profit.LossTicks}, seit {rs.Profit.Since}, Sektor {u.Sectors[rs.Sector].Name}, Besitzer {u.ActorName(rs.Owner)}");
                    break;
                case TraderFundBought fb: fund[fb.Job] = fund.GetValueOrDefault(fb.Job) + 1; break;
                case MineDelivered md: mineRev += md.Revenue; deliveries++; break;
                case TradeCompleted tc: tradeRev += tc.Revenue; break;
                case GoodsExported ge: { var k = u.Goods[ge.Good].Name; exp[k] = exp.GetValueOrDefault(k) + ge.Amount; break; }
            }
        };
        var runner = new SimulationRunner();
        o.WriteLine("tick;schuerfer;kap;grenze;median_kasse;rate_neg;rate_mittel;untaetig;kandidaten;cangrow;sperre_ausmusterung;untaetig_reich;erz_preis;umsatz_erz;lieferungen;handel");
        for (int t = 0; t <= ticks; t += window)
        {
            if (t > 0) runner.Run(u, window);
            var ms = u.Ships.Values.Where(s => s.IsEconomyAi && s.Role == ShipRole.Miner).ToList();
            var cash = ms.Select(s => s.Credits).OrderBy(x => x).ToList();
            int neg = ms.Count(s => s.Profit.Rate < 0f);
            float rate = ms.Count > 0 ? ms.Average(s => s.Profit.Rate) : 0f;
            int idle = ms.Count(s => s.Order is null && s.Transit is null);
            int cands = ms.Count(s => s.Credits >= u.Rules.FleetExpandCredits);
            bool grow = FleetSystem.CanGrow(u, mine, 0);
            bool block = u.Rules.ExpandAfterRetireTicks > 0 && u.IdleRetiredTick.TryGetValue((mine.Key, 0), out var at) && u.Tick - at < u.Rules.ExpandAfterRetireTicks;
            int idleRich = ms.Count(s => s.Transit is null && s.Order is null && s.IdleSince >= 0 && u.Tick - s.IdleSince >= u.Rules.ExpandIdleTicks && s.Credits >= u.Rules.NewShipStartCredits);
            float ore = OreRatio(u);
            o.WriteLine($"{u.Tick};{ms.Count};{ShipJobs.UsedUnits(u, mine):0.0};{mine.Limit(u.Rules):0};{(cash.Count > 0 ? cash[cash.Count / 2] : 0):0};{neg};{rate:0.000};{idle};{cands};{grow};{block};{idleRich};{ore:0.00};{mineRev:0};{deliveries};{tradeRev:0}");
            mineRev = 0f; deliveries = 0; tradeRev = 0f;
        }
        Holders(u, o);
        o.WriteLine($"Abgänge: {string.Join(", ", dep.Select(k => $"{k.Key} {k.Value}"))}");
        o.WriteLine($"Fondskäufe: {string.Join(", ", fund.Select(k => $"{k.Key} {k.Value}"))}; Fonds {TraderFund.Balance(u):0}");
        o.WriteLine($"Exporte: {string.Join(", ", exp.Select(k => $"{k.Key} {k.Value:0}"))}");
        foreach (var g in u.Goods.Values.Where(g => g.Category == "ore").OrderBy(g => g.Id.Value))
        {
            var es = u.Stations.Values.Where(s => !s.IsBuildSite && s.Market.ContainsKey(g.Id)).Select(s => s.Market[g.Id]).ToList();
            if (es.Count == 0) continue;
            o.WriteLine($"  Erz {g.Name}: Ø Preis/Basis {es.Average(e => e.Price / g.BasePrice):0.00}, Bestand/Ziel {es.Sum(e => e.Amount) / MathF.Max(1f, es.Sum(e => e.Target)):0.00}, Abnehmer {es.Count}");
        }
    }

    /// <summary>Je Gesteinsklasse und Erz-Abnehmer: Mischungswert/Basis (Filter MinPriceFactor 0,5), Kasse, Besitzer — warum untätige Schürfer nichts finden.</summary>
    public static void Holders(Universe u, TextWriter o)
    {
        foreach (var cls in u.AsteroidClasses.Values.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            float total = cls.Yields.Sum(y => y.Weight), basis = cls.MeanBasePrice(u);
            if (total <= 0f || basis <= 0f) continue;
            foreach (var st in u.Stations.Values.Where(s => !s.IsBuildSite).OrderBy(s => s.Id.Value))
            {
                float value = 0f; var parts = new List<string>();
                foreach (var y in cls.Yields)
                    if (st.Market.TryGetValue(y.Good, out var e))
                    {
                        float acc = st.AcceptableUnits(e, u.Rules);
                        parts.Add($"{u.Goods[y.Good].Key} {e.Price / u.Goods[y.Good].BasePrice:0.00}x Bestand {e.Amount:0}/{e.Target:0} nimmt {acc:0}");
                        if (acc >= 5f) value += y.Weight / total * e.Price;
                    }
                if (parts.Count == 0) continue;
                o.WriteLine($"  {cls.Key} @ {st.Name} ({(st.Owner == u.PlayerActor ? "Spieler" : u.ActorName(st.Owner))}): Wert/Basis {value / basis:0.00} {(value < basis * 0.5f ? "UNTER 0,5" : "ok")}, Kasse {st.Credits:0} | {string.Join("; ", parts)}");
            }
        }
    }

    static float OreRatio(Universe u)
    {
        double sum = 0; int n = 0;
        foreach (var st in u.Stations.Values)
        {
            if (st.IsBuildSite) continue;
            foreach (var (g, e) in st.Market)
                if (u.GoodOf(g) is { Category: "ore" } good && good.BasePrice > 0f) { sum += e.Price / good.BasePrice; n++; }
        }
        return n > 0 ? (float)(sum / n) : 0f;
    }
}
