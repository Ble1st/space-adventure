using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>Test 21: Abgleich Stationsbestand gegen Ereignisse. Meldet Stationen, die verschwinden ohne
/// StationDeparted, oder den Besitzer wechseln ohne StationOwnerChanged (inkl. „herrenlos“ = Freie Kapitäne).</summary>
public sealed class StationAudit
{
    readonly Universe _u; readonly StreamWriter _w;
    readonly Dictionary<StationId, (ActorId owner, string name, SectorId sector, string type)> _seen = new();
    readonly HashSet<StationId> _departed = new(), _removed = new(), _ownerEv = new();
    public int Vanished, Silent, OwnerEvents, Departures, ToFree;
    public StationAudit(Universe u, string path)
    {
        _u = u; _w = new StreamWriter(path) { AutoFlush = true };
        _w.WriteLine("tick;art;station;name;sektor;typ;vorher;nachher;detail");
        u.Events.Raised += e =>
        {
            switch (e)
            {
                case StationDeparted d: _departed.Add(d.Station); Departures++; break;
                case StationRemoved r: _removed.Add(r.Station); break;
                case StationOwnerChanged o: _ownerEv.Add(o.Station); OwnerEvents++;
                    _w.WriteLine($"{u.Tick};wechsel_ereignis;{o.Station.Value};{o.Name};{Sec(o.Sector)};;{o.From.Value};{o.To.Value};{o.Reason}"); break;
            }
        };
        Snapshot();
    }
    string Sec(SectorId s) => _u.Sectors.TryGetValue(s, out var x) ? x.Name : s.Value.ToString();
    void Snapshot() { _seen.Clear(); foreach (var st in _u.Stations.Values) _seen[st.Id] = (st.Owner, st.Name, st.Sector, st.TypeKey); }
    long _next;
    public void OnTick()
    {
        if (_u.Tick < _next) return; _next = _u.Tick + 5;
        foreach (var (id, old) in _seen)
        {
            if (!_u.Stations.TryGetValue(id, out var st))
            {
                if (!_departed.Contains(id)) { Vanished++; _w.WriteLine($"{_u.Tick};weg_ohne_departed;{id.Value};{old.name};{Sec(old.sector)};{old.type};{old.owner.Value};;removedEv={_removed.Contains(id)}"); }
                continue;
            }
            if (st.Owner != old.owner)
            {
                bool toFree = st.Owner == _u.FreeActor; if (toFree) ToFree++;
                if (!_ownerEv.Contains(id)) { Silent++; _w.WriteLine($"{_u.Tick};besitz_still;{id.Value};{st.Name};{Sec(st.Sector)};{st.TypeKey};{old.owner.Value};{st.Owner.Value};frei={toFree}"); }
                else if (toFree) _w.WriteLine($"{_u.Tick};herrenlos_mit_ereignis;{id.Value};{st.Name};{Sec(st.Sector)};{st.TypeKey};{old.owner.Value};{st.Owner.Value};");
            }
        }
        _departed.Clear(); _removed.Clear(); _ownerEv.Clear();
        Snapshot();
    }
    public string Summary() => $"Stationsabgleich: weg ohne StationDeparted {Vanished}, Besitzwechsel ohne StationOwnerChanged {Silent}, StationOwnerChanged {OwnerEvents}, StationDeparted {Departures}, an Freie Kapitäne {ToFree}";
}
