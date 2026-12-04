using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Test 32: mitwachsende KI-Flotte. marine.csv alle 5000 Ticks je NPC-Fraktion (Kasse, Rücklage, Spendable, Kriegsschiffe, Großkampf, Polizei,
/// Handlungsfähigkeit) gegen Spielerstärke; marine_ereignisse.log mit Käufen, Seeschlachten, Belagerungen gegen Spieler, Spielerverlusten,
/// Belagerungsschleifen (Starts je Angreiferschiff).
/// </summary>
public sealed class NavyProbe
{
    readonly Universe _u; readonly StreamWriter _w, _ev; long _next;
    public int WarshipBuys, CapitalDone, CapitalOrders, Naval, NavalWithPlayer, SiegesOnPlayer, SiegesByPlayer, PlayerStationsFell, PlayerShipsLost, PlayerCapitalLost, GateSiegeOnPlayer, Decom;
    public float WarshipSpend;
    readonly Dictionary<long, int> _siegePerAttackerShip = new();
    readonly Dictionary<string, int> _lostByModel = new();
    readonly Dictionary<int, int> _buysByFaction = new();
    public NavyProbe(Universe u, string dir)
    {
        _u = u;
        _w = new StreamWriter(Path.Combine(dir, "marine.csv")) { AutoFlush = true };
        _ev = new StreamWriter(Path.Combine(dir, "marine_ereignisse.log")) { AutoFlush = true };
        _w.WriteLine("tick;fraktion;kasse;ruecklage;spendable;kriegsschiffe;extra_soll;grosskampf;grosskampf_max;polizei;kriege;mit_spieler;probleme;spielerstaerke;spieler_kampfschiffe;spieler_sektoren");
        u.Events.Raised += On;
    }
    bool PlayerOwned(ActorId a) => a == _u.PlayerActor || (_u.PlayerFaction is { } pf && a.Value == pf.Value);
    void E(string s) => _ev.WriteLine($"[{_u.Tick}] {s}");
    void On(SimEvent e)
    {
        switch (e)
        {
            case WarshipCommissioned wc:
                WarshipBuys++; WarshipSpend += wc.Price; _buysByFaction[wc.Faction.Value] = _buysByFaction.GetValueOrDefault(wc.Faction.Value) + 1;
                E($"Kriegsschiff gekauft F{wc.Faction.Value} {(_u.Ships.TryGetValue(wc.Ship, out var ws) ? ws.ModelKey : "?")} {wc.Price:0} Cr; Spendable danach {(_u.Actors.TryGetValue(new ActorId(wc.Faction.Value), out var fa) ? FactionViability.Spendable(_u, fa) : 0):0}");
                break;
            case WarshipDecommissioned wd: Decom++; E($"Kriegsschiff abgemustert F{wd.Faction.Value} {wd.Reason}"); break;
            case CapitalOrderPlaced cp: CapitalOrders++; E($"Großkampf-Auftrag F{cp.Faction.Value} {cp.Model} {cp.Escrow:0} Cr ({cp.Reason})"); break;
            case CapitalShipCompleted cc: CapitalDone++; E($"Großkampf fertig F{cc.Faction.Value} {cc.Model}"); break;
            case CapitalOrderEnded ce: E($"Großkampf-Auftrag Ende F{ce.Faction.Value} {ce.Reason} {ce.Refund:0}"); break;
            case EncounterStarted es when es.Cause == EncounterCause.Naval:
                Naval++;
                if (_u.Fights.Encounters.FirstOrDefault(f => f.Id == es.Encounter) is { } enc && enc.Participants.Any(p => _u.Ships.TryGetValue(p.Ship, out var s) && s.Owner == _u.PlayerActor)) NavalWithPlayer++;
                break;
            case SiegeStarted ss:
                if (_u.Stations.TryGetValue(ss.Station, out var st) && PlayerOwned(st.Owner)) { SiegesOnPlayer++; E($"Belagerung gegen Spieler: {st.Name} durch A{ss.Attacker.Value}"); }
                if (PlayerOwned(ss.Attacker)) SiegesByPlayer++;
                if (_u.Fights.Encounters.FirstOrDefault(f => f.Id == ss.Encounter) is { } en2)
                    foreach (var p in en2.Participants.Where(p => p.Side == 0)) _siegePerAttackerShip[p.Ship.Value] = _siegePerAttackerShip.GetValueOrDefault(p.Ship.Value) + 1;
                break;
            case GateAttacked ga when !PlayerOwned(ga.Attacker): GateSiegeOnPlayer++; E($"Torangriff KI: {ga.Message}"); break;
            case StationFell sf when PlayerOwned(sf.OldOwner): PlayerStationsFell++; E($"Spielerstation gefallen: {sf.Name} ({sf.How}) durch A{sf.Attacker.Value}"); break;
            case ShipDeparted sd when sd.Owner == _u.PlayerActor && sd.Reason == DepartureReason.Destroyed:
                PlayerShipsLost++;
                var m = _u.Ships.TryGetValue(sd.Ship, out var ls) ? ls.ModelKey : "?";
                if (m is "battlecruiser" or "carrier" or "bastion" or "destroyer") PlayerCapitalLost++;
                _lostByModel[m] = _lostByModel.GetValueOrDefault(m) + 1;
                E($"Spielerschiff zerstört: {m} #{sd.Ship.Value} ({sd.Detail}) in S{sd.Sector.Value}");
                break;
        }
    }
    public void OnTick()
    {
        if (_u.Tick < _next || _u.PlayerFaction is not { } me) return;
        _next = _u.Tick + 5000;
        float ps = Wars.Strength(_u, me);
        int pships = _u.Ships.Values.Count(s => s.Owner == _u.PlayerActor && s.Stats.WeaponPower > 0 && !s.Has(Capability.Cargo));
        int psec = _u.Sectors.Values.Count(x => x.Owner == me);
        foreach (var f in _u.NpcFactionIds())
        {
            if (!_u.Actors.TryGetValue(new ActorId(f.Value), out var a)) continue;
            var iss = FactionViability.Check(_u, a.Id);
            int pol = _u.Ships.Values.Count(s => s.Role == ShipRole.Police && _u.FactionOf(s) == f);
            _w.WriteLine($"{_u.Tick};{f.Value};{a.Treasury.Credits:0};{FactionViability.Reserve(_u, f):0};{FactionViability.Spendable(_u, a):0};{Wars.WarshipsOf(_u, f).Count};{AiFleetScale.ExtraWarships(_u, f)};{SpaceSim.Core.Simulation.CapitalOrders.CountOf(_u, f)};{AiFleetScale.MaxCapital(_u, f)};{pol};{Wars.CountOf(_u, f)};{(_u.Wars.Any(w => w.Involves(f) && w.Involves(me)) ? 1 : 0)};{string.Join(",", iss.Select(i => i.Kind))};{ps:0};{pships};{psec}");
        }
    }
    public string Summary()
    {
        var loops = _siegePerAttackerShip.Where(k => k.Value >= 50).OrderByDescending(k => k.Value).Take(8);
        return $"Marine (Test 32): KI-Kriegsschiffe gekauft {WarshipBuys} ({WarshipSpend:0} Cr; je Fraktion {string.Join(" ", _buysByFaction.Select(k => k.Key + ":" + k.Value))}), abgemustert {Decom}, Großkampf-Aufträge {CapitalOrders}, fertig {CapitalDone}; Seeschlachten {Naval} (mit Spielerschiff {NavalWithPlayer}); Belagerungen gegen Spieler {SiegesOnPlayer}, durch Spieler {SiegesByPlayer}, KI-Torangriffe {GateSiegeOnPlayer}; Spielerstationen gefallen {PlayerStationsFell}; Spielerschiffe zerstört {PlayerShipsLost} (groß {PlayerCapitalLost}; {string.Join(" ", _lostByModel.OrderByDescending(k => k.Value).Select(k => k.Key + ":" + k.Value))}); Belagerungsstarts je Angreiferschiff ≥50: {string.Join(" ", loops.Select(k => "#" + k.Key + ":" + k.Value))}";
    }
}
