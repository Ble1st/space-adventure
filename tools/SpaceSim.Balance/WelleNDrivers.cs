using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Welle N: Testtreiber „alle KI-Fraktionen eingegliedert“ (Endspiel wie Test 31) und Messreihe der Endspiel-Wirtschaft (B3): KI-Händler, Pleiten,
/// Handelsfahrten, Kasse der Spielerstationen, Werften, Fonds.
/// </summary>
static class WelleNDrivers
{
    /// <summary>
    /// Der Spieler gliedert jede KI-Staats-/Gildenfraktion ein (keine Banditen): ihre Behörden gehen vorher an ihn (damit sie besiegt ist und die Sektoren
    /// ihm gehören), dann die gewöhnliche Eingliederung (Wirtschaftsstationen an den Spieler, ihre Kasse verschwindet). Spielerkasse vorher 10 Mio.
    /// </summary>
    public static string AnnexAll(Universe u)
    {
        if (u.PlayerFaction is null) return "Eingliedern: keine Spielerfraktion";
        u.PlayerWallet.Credits = Math.Max(u.PlayerWallet.Credits, 10_000_000f);
        int factions = 0, stations = 0;
        foreach (var f in u.NpcFactionIds().ToList())
        {
            if (Bandits.IsEstablished(u, f) || !u.Actors.TryGetValue(f, out var a) || a.Kind is not (ActorKind.State or ActorKind.Guild)) continue;
            foreach (var st in u.StationsById().Where(st => st.Owner == (ActorId)f && !st.IsBuildSite).ToList())
                if (u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government != GovernmentKind.None) StationOwnership.Transfer(u, st, u.PlayerActor, "test_annexall");
            foreach (var sec in u.Sectors.Values.OrderBy(s => s.Id.Value)) SectorControl.Update(u, sec);
            foreach (var sec in u.Sectors.Values.Where(s => s.Owner == f)) sec.Owner = u.PlayerFaction!.Value;
            if (Annexation.Issue(u, f) is { } why) { Console.WriteLine($"   Eingliedern {f.Value}: {why}"); continue; }
            stations += Annexation.StationsOf(u, f).Count;
            Annexation.Annex(u, f);
            factions++;
        }
        foreach (var sec in u.Sectors.Values.OrderBy(s => s.Id.Value)) SectorControl.Update(u, sec);
        u.TouchAccess();
        return $"Alle KI-Fraktionen eingegliedert bei Tick {u.Tick}: {factions} Fraktionen, {stations} Stationen; Spielersektoren {u.Sectors.Values.Count(s => s.Owner == u.PlayerFaction)}";
    }
}

static class WelleNYards
{
    /// <summary>Entfernt alle Werften (Schiffshändler mit Bausatz-Rezept) — Endspiel wie Test 31 (zerstörte/verlorene Werften).</summary>
    public static string KillYards(Universe u)
    {
        int n = 0;
        foreach (var st in u.StationsById().ToList())
            if (u.StationTypes.TryGetValue(st.TypeKey, out var t) && YardRescue.IsYardType(u, t)) { Departures.RemoveStation(u, st, DepartureReason.Destroyed, "test_killyards"); n++; }
        return $"Werften entfernt bei Tick {u.Tick}: {n}";
    }
}

/// <summary>Welle N (B3): Messreihe nach der Eingliederung.</summary>
sealed class WelleNStats
{
    long _from = -1, _next = -1;
    int _trips, _bankrupt, _unprofit, _yards, _fundBuys, _grants;
    float _grantSum;
    float _operating;
    readonly List<string> _rows = new();
    int _rescued;

    public void Start(Universe u) { _from = u.Tick; _next = u.Tick; }

    public void On(Universe u, SimEvent e)
    {
        if (_from < 0) { if (e is YardRescued) _rescued++; return; }
        switch (e)
        {
            case TradeCompleted tc when u.Ships.TryGetValue(tc.Ship, out var s) && s.Controller == Controller.Ai: _trips++; break;
            case ShipDeparted sd when sd.Role is ShipRole.Trader or ShipRole.Miner:
                if (sd.Reason == DepartureReason.Bankrupt) _bankrupt++; else if (sd.Reason == DepartureReason.Unprofitable) _unprofit++;
                break;
            case YardRescued: _yards++; _rescued++; break;
            case TraderFundBought: _fundBuys++; break;
            case TraderGrantPaid gp: _grants++; _grantSum += gp.Amount; break;   // Welle O (B4a)
            case StationCashMoved m when u.Stations.TryGetValue(m.Station, out var st) && st.Owner == u.PlayerActor: _operating += m.Amount; break;
        }
    }

    public void Tick(Universe u)
    {
        if (_from < 0 || u.Tick < _next) return;
        _next = u.Tick + 20_000;
        var trade = ShipJobs.Default.First(j => j.Role == ShipRole.Trader);
        int traders = u.Ships.Values.Count(s => s.IsEconomyAi && s.Role == ShipRole.Trader);
        var cash = u.Stations.Values.Where(st => st.Owner == u.PlayerActor && !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government == GovernmentKind.None)
            .Select(st => st.Credits).OrderBy(x => x).ToList();
        float median = cash.Count == 0 ? 0f : cash[cash.Count / 2];
        var (yards, _) = YardRescue.Count(u);
        _rows.Add($"{u.Tick}: Händler {traders} ({ShipJobs.UsedUnits(u, trade):0.0} E.), Fahrten {_trips}, Pleiten {_bankrupt}, unrentabel {_unprofit}, "
            + $"Werften {yards.Values.Sum()} (gerettet {_yards}), Fonds {TraderFund.Balance(u):0} (Käufe {_fundBuys}), Spielerstationen Median-Kasse {median:0} Cr, Betriebsgeld {_operating:0} Cr, Spielerkasse {u.PlayerWallet.Credits:0}"
            + $" | Welle O: {EndgameEconomy.Line(u)}, Zuschüsse {_grants} ({_grantSum:0} Cr), Werft-Modulregale leer {ShelvesEmpty(u)}");
        _trips = _bankrupt = _unprofit = _yards = _fundBuys = _grants = 0; _operating = _grantSum = 0f;
    }

    /// <summary>Welle O (B4b): leere Modulregale an Werften / alle Modulregale an Werften.</summary>
    static string ShelvesEmpty(Universe u)
    {
        int n = 0, empty = 0;
        foreach (var st in u.StationsById())
        {
            if (st.IsBuildSite || !u.StationTypes.TryGetValue(st.TypeKey, out var t) || t.ShipDealer is null) continue;
            foreach (var (g, e) in st.Market)
                if (st.IsStockOnly(g) && u.Goods[g].Category == "module") { n++; if (e.Amount < 1f) empty++; }
        }
        return $"{empty}/{n}";
    }

    public string Line() => (_from < 0 ? $"Welle N: Werften gerettet {_rescued}" : "Welle N Endspiel:\n   " + string.Join("\n   ", _rows));
}
