using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>Banditenwelle (Balance-Zeile): Bandensektoren über die Zeit, Ausbauten, Zusammenschlüsse, Raubzüge und deren Ziele, Plünderung, Strafexpeditionen.</summary>
sealed class BanditSurgeStats
{
    int _expanded, _taken, _merged, _campaigns, _vsPlayer, _counter, _seatsLost, _banditSieges, _destroyedByBandits, _banditStationsLost;
    double _plunder, _fundIn, _fundOut;
    readonly List<string> _log = new();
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

    void Log(Universe u, string s) { if (_log.Count < 40) _log.Add(s); }

    public void Sample(Universe u)
    {
        if (u.Tick < _nextSample) return;
        _nextSample = u.Tick + SampleEvery;
        int sectors = u.Sectors.Values.Count(s => Bandits.HoldsSector(u, s));
        int warships = u.Ships.Values.Count(s => Wars.IsWarship(s) && Bandits.IsEstablished(u, s.Owner));
        int raiders = u.Ships.Values.Count(s => SpaceSim.Core.Simulation.ThreatMap.IsRaider(s) && Bandits.IsEstablished(u, s.Owner));
        float fund = u.BanditSurge is { } st ? st.Fund.Values.Sum() : 0f;
        _timeline.Add($"t{u.Tick / 1000}k {sectors}S/{warships}K/{raiders}R/F{fund / 1000:0}k");
    }

    public string Line(Universe u) =>
        $"Banditenwelle (Stufe {u.Rules.BanditSurgeLevel}, {(u.Rules.BanditSurgeActive ? "an" : "aus")}): Bandensektoren jetzt {u.Sectors.Values.Count(s => Bandits.HoldsSector(u, s))}, "
        + $"Ausbauten {_expanded} (Sektor übernommen {_taken}), Zusammenschlüsse {_merged}, Raubzüge {_campaigns} (gegen Spieler {_vsPlayer}), Bandenbelagerungen {_banditSieges}, "
        + $"von Banden zerstört {_destroyedByBandits}, Bandenstationen verloren {_banditStationsLost}, Sitze gefallen {_seatsLost}, Strafschiffe {_counter}, "
        + $"Fonds ein {_fundIn:0} / aus {_fundOut:0} Cr (Plünderung {_plunder:0}); Verlauf (Sektoren/Kriegsschiffe/Kaperer/Fonds): {string.Join(" ", _timeline)}"
        + (_log.Count > 0 ? " — " + string.Join("; ", _log) : "");
}
