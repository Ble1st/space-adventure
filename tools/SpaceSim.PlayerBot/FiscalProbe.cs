using SpaceSim.Core.Comms;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Test 33: fiskal.csv alle 2000 Ticks — Spielerkasse, Fiskalbremse (Faktor, Schwellen, Bezug), reichste KI-Kasse, fremde Büros in Spielersektoren,
/// Platzmiete kumuliert, NPC-Wirtschaftsstationen in eigenen Sektoren, eigene Stationen, ms/tick im Fenster. Mit --expel N: ab Tick N werden alle fremden
/// Büros einmal per Comms (Spielerweg) ausgewiesen; das Ergebnis steht im Log.
/// </summary>
public sealed class FiscalProbe
{
    readonly Universe _u; readonly StreamWriter _w; long _next; public long ExpelAt = -1; bool _expelled;
    public float Rent; public int RentDays, Founded, FoundedInPlayer; public readonly Dictionary<string, int> Closed = new();
    public float TaxIn; public readonly List<string> Log = new();
    readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew(); long _lastMs, _lastTick;

    public FiscalProbe(Universe u, string path)
    {
        _u = u; _w = new StreamWriter(path) { AutoFlush = true };
        _w.WriteLine("tick;kasse;faktor;ab;voll;reichste_ki;zielkasse_ki;fremde_bueros;platzmiete_kum;bueros_gegruendet_in_spielersektoren;npc_wirtschaft_in_eigenen;eigene_stationen;eigene_sektoren;steuern_kum;ms_tick");
        u.Events.Raised += On;
    }

    void On(SimEvent e)
    {
        switch (e)
        {
            case OfficeRentPaid r: Rent += r.Amount; RentDays++; break;
            case OfficeFounded f:
                Founded++;
                if (_u.Sectors.TryGetValue(f.Sector, out var s) && _u.PlayerFaction is { } pf && s.Owner == pf) { FoundedInPlayer++; Log.Add($"[{_u.Tick}] Büro gegründet von {_u.ActorName(f.Owner)} in Spielersektor {s.Name} ({f.Cost:0} Cr)"); }
                break;
            case OfficeClosed c:
                Closed[c.Reason] = Closed.GetValueOrDefault(c.Reason) + 1;
                Log.Add($"[{_u.Tick}] Büro geschlossen {_u.ActorName(c.Owner)} in {(_u.Sectors.TryGetValue(c.Sector, out var s2) ? s2.Name : "?")}: {c.Reason}");
                break;
            case PlayerSectorTaxCollected t: TaxIn += t.Amount; break;
        }
    }

    public void OnTick()
    {
        if (ExpelAt >= 0 && !_expelled && _u.Tick >= ExpelAt)
        {
            _expelled = true;
            var act = new OfficeExpelAction();
            var offers = act.Offers(_u).ToList();
            if (offers.Count == 0) Log.Add($"[{_u.Tick}] Ausweisen: kein fremdes Büro in eigenen Sektoren");
            foreach (var o in offers)
            {
                var r = act.Execute(_u, o.Key);
                Log.Add($"[{_u.Tick}] Ausweisen {o.Key}: {(r.Success ? "OK" : "abgelehnt")} — {r.Message}");
            }
        }
        if (_u.Tick < _next || _u.PlayerFaction is not { } me) return;
        _next = _u.Tick + 2000;
        long ms = _sw.ElapsedMilliseconds; double mst = _u.Tick > _lastTick ? (ms - _lastMs) / (double)(_u.Tick - _lastTick) : 0; _lastMs = ms; _lastTick = _u.Tick;
        var (from, to, re) = PlayerFiscalReference.Thresholds(_u);
        float w = _u.PlayerWallet.Credits;
        int foreign = PlayerHostOffices.Foreign(_u).Count;
        int npcEcon = 0, own = 0;
        foreach (var st in _u.Stations.Values)
        {
            if (st.IsBuildSite) continue;
            if (st.Owner == _u.PlayerActor) { own++; continue; }
            if (!_u.Sectors.TryGetValue(st.Sector, out var sec) || sec.Owner != me) continue;
            if (_u.StationTypes.TryGetValue(st.TypeKey, out var ty) && ty.Government == GovernmentKind.None && !ty.Hideout && st.Market.Count > 0) npcEcon++;
        }
        int secs = _u.Sectors.Values.Count(s => s.Owner == me);
        _w.WriteLine($"{_u.Tick};{w:0};{PlayerFiscal.Factor(_u):0.000};{from:0};{to:0};{(re?.RichestTreasury ?? 0):0};{(re?.Target ?? 0):0};{foreign};{Rent:0};{FoundedInPlayer};{npcEcon};{own};{secs};{TaxIn:0};{mst:0.000}");
    }

    public string Summary() =>
        $"Test33 Fiskal/Büros: Büros gegründet {Founded} (davon in Spielersektoren {FoundedInPlayer}), Platzmiete {Rent:0} Cr an {RentDays} Tagen, geschlossen {string.Join(" ", Closed.Select(k => k.Key + ":" + k.Value))}, Steuern aus Gebiet {TaxIn:0} Cr";
}
