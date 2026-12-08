using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>Banditenwelle (Balance-Zeile): Bandensektoren über die Zeit, Ausbauten, Zusammenschlüsse, Raubzüge und deren Ziele, Plünderung, Strafexpeditionen.</summary>
sealed class BanditSurgeStats
{
    int _conqStarted, _conqFailed, _conquered, _retaken, _captured, _retakenStations, _authRebuilt;
    int _expanded, _taken, _merged, _campaigns, _vsPlayer, _counter, _seatsLost, _banditSieges, _destroyedByBandits, _banditStationsLost;
    double _plunder, _fundIn, _fundOut;
    readonly List<string> _log = new();
    readonly SortedDictionary<string, int> _warshipLoss = new();
    readonly List<string> _timeline = new();
    long _nextSample;
    const long SampleEvery = 20000;

    public void On(Universe u, SimEvent e)
    {
        switch (e)
        {
            case BanditExpanded be: _expanded++; if (be.Taken) _taken++; Log(u, $"t{u.Tick} Ausbau {u.Sectors[be.Sector].Name}{(be.Taken ? " (übernommen)" : "")}"); break;
            case BanditsMerged bm: _merged++; Log(u, $"t{u.Tick} Zusammenschluss {u.ActorName(bm.Absorbed)} → {u.ActorName(bm.Absorber)}"); break;
            case BanditCampaignStarted bc:
                _campaigns++;
                if (bc.TargetOwner == u.PlayerActor) _vsPlayer++;
                Log(u, $"t{u.Tick} Raubzug {bc.Ships} gegen {(u.Stations.TryGetValue(bc.Station, out var st) ? st.Name : "?")}");
                break;
            case BanditCounterStrike: _counter++; break;
            case ShipDeparted sd0 when sd0.Role == ShipRole.Warship && Bandits.IsEstablished(u, sd0.Owner):
                _warshipLoss[sd0.Detail] = _warshipLoss.GetValueOrDefault(sd0.Detail) + 1; break;
            case BanditConquestStarted cs0: _conqStarted++; Log(u, $"t{u.Tick} Eroberungszug {cs0.Ships} gegen {u.Sectors[cs0.Sector].Name}"); break;
            case BanditConquestFailed cf0: _conqFailed++; Log(u, $"t{u.Tick} Eroberung {u.Sectors[cf0.Sector].Name} gescheitert ({cf0.Reason})"); break;
            case BanditSectorConquered sc0:
                if (sc0.Taken) _conquered++;
                _captured += sc0.Stations;
                Log(u, $"t{u.Tick} {(sc0.Taken ? "erobert" : "Behörden zerschlagen")} {u.Sectors[sc0.Sector].Name} ({sc0.Stations} kapituliert)");
                break;
            case BanditSectorRetaken rt0: _retaken++; Log(u, $"t{u.Tick} {u.Sectors[rt0.Sector].Name} verloren an {(rt0.NewOwner.Value == 0 ? "niemand" : u.ActorName(new ActorId(rt0.NewOwner.Value)))}"); break;
            case StationFell sf0 when sf0.How == "capitulated" && Bandits.IsEstablished(u, sf0.OldOwner): _retakenStations++; break;
            case TreasuryUpkeep tu0 when tu0.Purpose == "conquest_rebuild": _authRebuilt++; break;
            case BanditSeatLost bl: _seatsLost++; Log(u, $"t{u.Tick} Sitz gefallen ({u.Sectors[bl.Sector].Name})"); break;
            case BanditFundChanged fc:
                if (fc.Purpose == "plunder") _plunder += fc.Delta;
                if (fc.Delta > 0) _fundIn += fc.Delta; else _fundOut -= fc.Delta;
                break;
            case SiegeStarted ss when Bandits.IsEstablished(u, ss.Attacker) || (u.FactionOf(ss.Attacker) is { } fa && Bandits.IsEstablished(u, fa)): _banditSieges++; break;
            case StationFell sf when sf.How == "destroyed":
                if (Bandits.IsEstablished(u, sf.Attacker)) _destroyedByBandits++;
                if (Bandits.IsEstablished(u, sf.OldOwner)) _banditStationsLost++;
                break;
        }
    }

    void Log(Universe u, string s) { if (_log.Count < 60) _log.Add(s); }

    public void Sample(Universe u)
    {
        if (u.Tick < _nextSample) return;
        _nextSample = u.Tick + SampleEvery;
        int sectors = u.Sectors.Values.Count(s => Bandits.HoldsSector(u, s));
        int warships = u.Ships.Values.Count(s => Wars.IsWarship(s) && Bandits.IsEstablished(u, s.Owner));
        int raiders = u.Ships.Values.Count(s => SpaceSim.Core.Simulation.ThreatMap.IsRaider(s) && Bandits.IsEstablished(u, s.Owner));
        float fund = u.BanditSurge is { } st ? st.Fund.Values.Sum() : 0f;
        _timeline.Add($"t{u.Tick / 1000}k {sectors}S/{warships}K/{raiders}R/F{fund / 1000:0}k/E{(u.BanditSurge?.Conquered.Count ?? 0)}");
    }

    public string Line(Universe u) =>
        $"Banditenwelle (Stufe {u.Rules.BanditSurgeLevel}, {(u.Rules.BanditSurgeActive ? "an" : "aus")}): Bandensektoren jetzt {u.Sectors.Values.Count(s => Bandits.HoldsSector(u, s))}, "
        + $"Ausbauten {_expanded} (Sektor übernommen {_taken}), Zusammenschlüsse {_merged}, Raubzüge {_campaigns} (gegen Spieler {_vsPlayer}), Bandenbelagerungen {_banditSieges}, "
        + $"von Banden zerstört {_destroyedByBandits}, Bandenstationen verloren {_banditStationsLost}, Sitze gefallen {_seatsLost}, Strafschiffe {_counter}, "
        + $"Eroberung: Züge {_conqStarted} (gescheitert {_conqFailed}), erobert {_conquered}, kapituliert {_captured}, zurückgefallen/verloren {_retaken}, zurückkapituliert {_retakenStations}, Behörden neu {_authRebuilt}, jetzt erobert gehalten {(u.BanditSurge?.Conquered.Count ?? 0)}, Bandenkriegsschiffe weg {string.Join(" ", _warshipLoss.Select(kv => kv.Key + " " + kv.Value))}; "
        + $"Fonds ein {_fundIn:0} / aus {_fundOut:0} Cr (Plünderung {_plunder:0}); Verlauf (Sektoren/Kriegsschiffe/Kaperer/Fonds/erobert gehalten): {string.Join(" ", _timeline)}"
        + (_log.Count > 0 ? " — " + string.Join("; ", _log) : "");
}
