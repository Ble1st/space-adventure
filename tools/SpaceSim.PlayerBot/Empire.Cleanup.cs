using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Test 14: Nach 11/11 (und einer Haltezeit) vorsichtige Übernahme der restlichen NPC-Stationen. --cleanupauto D schaltet Cleanup an, wenn D Ticks lang alle Sektoren
/// gehalten wurden; --hqpolicy close|rest|keep bestimmt, was mit eroberten Fraktions-Hauptquartieren geschieht (nur Spielerwege: Comms hq:close / rest:on).
/// </summary>
public sealed partial class Empire
{
    public static long CleanupAuto = -1, CleanupAt = -1; public static string HqPolicy = "convert"; public static bool NoStop, GoalStop;   // Welle I: eroberte Fraktions-HQs umwidmen (Sektor bleibt); keep/close/rest wie Test 14
    long _elevenSince = -1, _cleanupOn = -1, _polNext; public int HqClosed, HqRested, HqConverted; StationId _ownHq; public readonly List<string> CleanupLog = new();
    public long CleanupStarted => _cleanupOn;

    void CleanupTick()
    {
        if (U.PlayerFaction is not { } me) return;
        // Test 34: eigenes HQ verloren (erobert/zerstört) → Merker zurücksetzen; sonst galt jedes neu gegründete eigene HQ als „erobert“ und wurde sofort umgewidmet
        if (_ownHq.Value != 0 && (!U.Stations.TryGetValue(_ownHq, out var oh) || oh.Owner != U.PlayerActor || oh.TypeKey != U.Rules.PlayerHqType)) _ownHq = default;
        if (_ownHq.Value == 0 && PlayerHq.Current(U) is { } h0 && U.Tick > 0) _ownHq = h0.Id;
        int secs = U.Sectors.Values.Count(s => s.Owner == me);
        if (secs >= U.Sectors.Count) { if (_elevenSince < 0) _elevenSince = U.Tick; } else _elevenSince = -1;
        if (!Cleanup && ((CleanupAuto >= 0 && _elevenSince >= 0 && U.Tick - _elevenSince >= CleanupAuto) || (CleanupAt >= 0 && U.Tick >= CleanupAt)))
        {
            Cleanup = true; _cleanupOn = U.Tick; _nextWar = U.Tick; if (_ws == WarState.Done) _ws = WarState.Idle;
            Note($"Cleanup beginnt: {secs}/{U.Sectors.Count} Sektoren seit Tick {_elevenSince}; HQ-Politik {HqPolicy}"); CleanupLog.Add($"[{U.Tick}] Cleanup beginnt");
        }
        if (Cleanup && (CleanupAuto >= 0 || CleanupAt >= 0) && _ws == WarState.Done && U.Tick >= _cleanupOn) { _ws = WarState.Idle; _nextWar = U.Tick + 2000; }
        if (HqPolicy == "keep" || U.Tick < _polNext) return;
        _polNext = U.Tick + 100;
        foreach (var hq in PlayerHq.All(U))
        {
            if (hq.Id == _ownHq) continue;
            if (HqPolicy == "close") { var r = C.Execute(U, $"hq:close:{hq.Id.Value}"); if (r.Success) { HqClosed++; CleanupLog.Add($"[{U.Tick}] HQ geschlossen {hq.Name} in {U.Sectors[hq.Sector].Name}"); } }
            else if (HqPolicy == "convert") { var r = C.Execute(U, $"hqconvert:{hq.Id.Value}"); if (r.Success) { HqConverted++; CleanupLog.Add($"[{U.Tick}] HQ umgewidmet {hq.Name} in {U.Sectors[hq.Sector].Name}"); } }
            else if (HqPolicy == "rest" && !hq.Dormant) { var r = C.Execute(U, $"rest:on:{hq.Id.Value}"); if (r.Success) { HqRested++; CleanupLog.Add($"[{U.Tick}] HQ ruht {hq.Name} in {U.Sectors[hq.Sector].Name}"); } }
        }
    }
}

/// <summary>Messung Test 14: HQ-Neubauten, Stationszahlen je Fraktion, Regierungsunterhalt.</summary>
public sealed class CleanupMeasure
{
    readonly Universe U; readonly StreamWriter _ev, _csv; long _next; readonly Metrics M;
    public int Falls, Reseats; public double SeatPaid, SeatWaived; public readonly Dictionary<int, int> SeatsPerFaction = new();
    public readonly Dictionary<int, long> FirstGone = new();
    public CleanupMeasure(Universe u, string dir, Metrics m)
    {
        U = u; M = m;
        _ev = new StreamWriter(Path.Combine(dir, "hq-ereignisse.csv")) { AutoFlush = true }; _ev.WriteLine("tick;art;fraktion;sektor;station;detail;kosten_gezahlt;kosten_erlassen");
        _csv = new StreamWriter(Path.Combine(dir, "fraktionen.csv")) { AutoFlush = true };
        _csv.WriteLine("tick;fraktion;name;stationen_wirtschaft;stationen_regierung;hat_sitz;sektoren_eigen;schiffe;kasse;npc_stationen_gesamt;spieler_stationen;spieler_sektoren;spieler_gov_unterhalt_kumuliert;spieler_kasse;spieler_gov_stationen;spieler_gov_ruhend");
        u.Events.Raised += e =>
        {
            switch (e)
            {
                case StationFell f: { Falls++; _ev.WriteLine($"{U.Tick};fall;{f.OldOwner.Value};{U.Sectors[f.Sector].Name};{f.Station.Value} {f.Name};{f.How} Angreifer {(f.Attacker == U.PlayerActor ? "SPIELER" : f.Attacker.Value.ToString())};;"); break; }
                case SeatRelocated s: { Reseats++; SeatPaid += s.Paid; SeatWaived += s.Waived; SeatsPerFaction[s.Faction.Value] = SeatsPerFaction.GetValueOrDefault(s.Faction.Value) + 1; _ev.WriteLine($"{U.Tick};neues_hq;{s.Faction.Value};{U.Sectors[s.Sector].Name};{s.Station.Value};Notsitz;{s.Paid:0};{s.Waived:0}"); break; }
                case StationDeparted d when U.StationTypes.TryGetValue(d.TypeKey, out var t) && t.Government is GovernmentKind.Headquarters or GovernmentKind.CompanySeat:
                    _ev.WriteLine($"{U.Tick};abgang;{d.Owner.Value};{U.Sectors[d.Sector].Name};{d.Station.Value} {d.Name};{d.Reason}/{d.Detail};;"); break;
            }
        };
    }
    public void OnTick()
    {
        if (U.Tick < _next) return; _next = U.Tick + 10000;
        if (U.PlayerFaction is not { } me) return;
        var npcIds = U.NpcFactionIds();
        int npcSt = U.Stations.Values.Count(x => x.Owner != U.PlayerActor && !x.IsBuildSite && !StationProtection.IsHideout(U, x) && npcIds.Contains(new FactionId(x.Owner.Value)));
        var own = U.Stations.Values.Where(x => x.Owner == U.PlayerActor && !x.IsBuildSite).ToList();
        int gov = own.Count(x => U.StationTypes[x.TypeKey].Government != GovernmentKind.None), govRest = own.Count(x => U.StationTypes[x.TypeKey].Government != GovernmentKind.None && x.Dormant);
        foreach (var f in npcIds)
        {
            var a = U.Actors[new ActorId(f.Value)];
            var st = U.Stations.Values.Where(x => !x.IsBuildSite && x.Owner == new ActorId(f.Value)).ToList();
            int govSt = st.Count(x => U.StationTypes[x.TypeKey].Government != GovernmentKind.None), eco = st.Count - govSt;
            int ships = U.Ships.Values.Count(x => x.Owner == new ActorId(f.Value));
            if (st.Count == 0 && !FirstGone.ContainsKey(f.Value)) FirstGone[f.Value] = U.Tick;
            _csv.WriteLine(string.Join(";", U.Tick, f.Value, a.Name, eco, govSt, (Bandits.IsEstablished(U, f) ? Bandits.Seat(U, f) is not null : SeatRelocation.HasSeat(U, f)) ? 1 : 0, U.Sectors.Values.Count(s => s.Owner == f), ships, (long)a.Treasury.Credits, npcSt, own.Count, U.Sectors.Values.Count(s => s.Owner == me), (long)M.Costs.GetValueOrDefault("government"), (long)U.PlayerWallet.Credits, gov, govRest));
        }
    }
}
