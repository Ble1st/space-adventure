using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Schiffshändler (Balance-Zeilen): Bestellungen, Überführungen, Verkäufe, Kasse der Händler, leere Werftregale der Händlermaterialien. Mit
/// <c>--dealerbuys N</c> kauft ein Testtreiber alle N Ticks reihum (Händler-Id) ein Vorratsschiff zum Spielerpreis (das Geld kommt aus der Spielerkasse,
/// das gekaufte Schiff verlässt die Welt sofort wieder) — ohne Käufe ruht der Vorrat und die NPC-Welt merkt nichts.
/// </summary>
sealed class DealerStats
{
    public const int SampleEvery = 100;
    readonly int _buyEvery;
    int _cursor;
    int _placed, _finished, _delivered, _lost, _ended, _sold, _boughtByDriver, _noStock;
    float _orderSum, _soldSum;
    readonly SortedDictionary<string, int> _endReasons = new(StringComparer.Ordinal);
    // Proben: Händlerkasse, wartende Modelle (Geld/Werft), leere Werftregale je Material
    long _samples;
    double _cashSum;
    float _cashMin = float.MaxValue, _cashStart = -1f;
    long _waitMoney, _waitYard, _waitBusy, _missingModels, _orderSamples;
    readonly SortedDictionary<int, (long Empty, long Total, double Price)> _shelf = new();
    readonly List<string> _log = new();

    public DealerStats(int buyEvery) => _buyEvery = buyEvery;

    public void On(Universe u, SimEvent e)
    {
        switch (e)
        {
            case DealerOrderPlaced p: _placed++; _orderSum += p.Price; if (_log.Count < 12) _log.Add($"{u.Tick} {Name(u, p.Dealer)} bestellt {p.Model} bei {Name(u, p.Yard)} ({p.Price:0} Cr)"); break;
            case DealerShipFinished: _finished++; break;
            case DealerShipDelivered: _delivered++; break;
            case DealerFerryLost l: _lost++; if (_log.Count < 20) _log.Add($"{u.Tick} Überführung {l.Model} für {Name(u, l.Dealer)} verloren"); break;
            case DealerOrderEnded x: _ended++; _endReasons[x.Reason] = _endReasons.GetValueOrDefault(x.Reason) + 1; break;
            case DealerShipSold s: _sold++; _soldSum += s.Price; break;
        }
    }

    static string Name(Universe u, StationId id) => u.Stations.TryGetValue(id, out var st) ? st.Name : $"#{id.Value}";

    /// <summary>Nach jedem Simulationsschritt: Testkauf und Proben.</summary>
    public void Tick(Universe u)
    {
        if (u.Rules.ShipDealers && _buyEvery > 0 && u.Tick % _buyEvery == 0) Buy(u);
        if (u.Tick % SampleEvery == 0) Sample(u);
    }

    void Buy(Universe u)
    {
        var dealers = u.StationsById().Where(s => ShipDealers.IsDealer(u, s)).ToList();
        if (dealers.Count == 0 || !u.Ships.TryGetValue(u.PlayerShip, out var buyer)) return;
        for (int k = 0; k < dealers.Count; k++)
        {
            var d = dealers[_cursor++ % dealers.Count];
            var item = ShipDealers.StockAt(u, d.Id).FirstOrDefault();
            if (item is null) continue;
            u.Player.Treasury.Credits = MathF.Max(u.Player.Treasury.Credits, ShipDealers.PlayerPrice(u, d, item, buyer.Owner) + 1f);
            var ship = ShipDealers.Buy(u, d, buyer, item);
            u.RemoveShip(ship.Id, "dealer_test");   // Testtreiber: das gekaufte Schiff verlässt die Welt (keine Spielerflotte)
            _boughtByDriver++;
            return;
        }
        _noStock++;
    }

    void Sample(Universe u)
    {
        _samples++;
        // Kasse: alle Stationen mit Händlerdaten im Typ (auch bei abgeschalteter Regel, für den Vergleich)
        var dealers = u.StationsById().Where(s => u.StationTypes.TryGetValue(s.TypeKey, out var t) && t.DealerStock is not null && !s.IsBuildSite && s.Owner != u.PlayerActor).ToList();
        float cash = dealers.Sum(s => s.Credits);
        if (_cashStart < 0f) _cashStart = cash;
        _cashSum += cash;
        _cashMin = MathF.Min(_cashMin, dealers.Count == 0 ? 0f : dealers.Min(s => s.Credits));
        // Materialien der Händlermodelle aus den Typdaten (auch bei abgeschalteter Regel, für den Vergleich)
        var goods = new SortedSet<int>();
        foreach (var t in u.StationTypes.Values)
            if (t.DealerStock is { } cfg)
                foreach (var key in cfg.Models)
                    if (u.ShipModels.TryGetValue(key, out var mm) && ShipPurchase.Materials(u, mm) is { } needs) foreach (var n in needs) goods.Add(n.Good.Value);
        foreach (var d in dealers)
            foreach (var m in ShipDealers.Models(u, d))
            {
                string? st = ShipDealers.Status(u, d, m);
                if (st is null) continue;
                _missingModels++;
                if (st.Contains("wartet auf Geld")) _waitMoney++;
                else if (st.Contains("keine Werft")) _waitYard++;
                else if (st.Contains("ausgelastet")) _waitBusy++;
                else if (st.Contains("bestellt") || st.Contains("unterwegs")) _orderSamples++;
            }
        foreach (var yard in u.StationsById().Where(s => u.StationTypes.TryGetValue(s.TypeKey, out var t) && t.ShipDealer is not null && t.ShipDealer.Classes is null))
            foreach (var g in goods)
            {
                var (empty, total, price) = _shelf.GetValueOrDefault(g);
                bool has = yard.Market.TryGetValue(new GoodId(g), out var e);
                _shelf[g] = (empty + (!has || e!.Amount < 1f ? 1 : 0), total + 1, price + (has ? e!.Price : 0f));
            }
    }

    public IEnumerable<string> Lines(Universe u)
    {
        var dealers = u.StationsById().Where(s => ShipDealers.IsDealer(u, s)).ToList();
        int stock = u.ShipDealers?.Stock.Count ?? 0, ferries = u.ShipDealers?.Ferries.Count ?? 0, orders = ShipDealers.AllOrders(u).Count;
        yield return $"Schiffshändler ({(u.Rules.ShipDealers ? "an" : "aus")}, Testkauf alle {(_buyEvery > 0 ? _buyEvery.ToString() : "–")} Ticks): Händler {dealers.Count}, "
            + $"Vorrat {stock}, Bestellungen laufend {orders}, Überführungen {ferries}; Testkäufe {_boughtByDriver} (ohne Vorrat {_noStock}), verkauft {_sold} ({_soldSum:0} Cr); "
            + $"bestellt {_placed} ({_orderSum:0} Cr), fertig {_finished}, angekommen {_delivered}, Überführung verloren {_lost}, abgebrochen {_ended}"
            + (_endReasons.Count > 0 ? " (" + string.Join(", ", _endReasons.Select(k => $"{k.Key} {k.Value}")) + ")" : "");
        if (_samples > 0)
        {
            var cands = u.StationsById().Where(s => u.StationTypes.TryGetValue(s.TypeKey, out var t) && t.DealerStock is not null && !s.IsBuildSite && s.Owner != u.PlayerActor).ToList();
            yield return $"   Händlerkasse ({cands.Count} Stationen mit Händlerdaten): Summe Anfang {_cashStart:0}, Mittel {_cashSum / _samples:0}, Ende {cands.Sum(s => s.Credits):0} Cr, kleinste Einzelkasse {_cashMin:0} Cr; "
                + $"fehlende Modelle je Probe {(double)_missingModels / _samples:0.00} (davon wartet auf Geld {(double)_waitMoney / _samples:0.00}, keine Werft {(double)_waitYard / _samples:0.00}, Werften ausgelastet {(double)_waitBusy / _samples:0.00}, "
                + $"bestellt/unterwegs {(double)_orderSamples / _samples:0.00})";
            yield return "   Werftregal leer (Anteil der Proben, Werften mit allen Klassen) / Ø Preis: "
                + string.Join(", ", _shelf.Select(kv => $"{(u.Goods.TryGetValue(new GoodId(kv.Key), out var g) ? g.Key : kv.Key.ToString())} {100.0 * kv.Value.Empty / Math.Max(1, kv.Value.Total):0} % / {kv.Value.Price / Math.Max(1, kv.Value.Total):0}"));
        }
        if (_log.Count > 0) yield return "   " + string.Join("; ", _log);
    }
}
