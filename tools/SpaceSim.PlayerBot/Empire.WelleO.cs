using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using System.Diagnostics;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Test 56 (Welle O): Geldsenken gezielt nutzen — Prestigebau (3 Stufen je Sektor), Forschung für Geld, Stationsausbau — und messen
/// (sinks.csv: Kasse, kumulierte Ausgaben je Senke, Händler-Median, Fonds, ms/Tick). <c>--sinks</c> schaltet es ein, <c>--sinkreserve N</c> die Rücklage.
/// </summary>
public sealed partial class Empire
{
    public static bool Sinks;
    public static float SinkReserve = 2_000_000f;
    public static string? SinkOutDir;
    long _soNext, _soCsv; double _soMs; long _soLastTick; readonly Stopwatch _soSw = Stopwatch.StartNew();
    public float PrestigeSpent, ResearchSpent, UpgradeSpent; public int PrestigeN, ResearchN, UpgradeN;
    public readonly List<string> SinkLog = new();

    void SinkTick()
    {
        if (U.PlayerFaction is null) return;
        if (SinkOutDir is not null && U.Tick >= _soCsv)
        {
            string f = Path.Combine(SinkOutDir, "sinks.csv");
            if (!File.Exists(f)) File.WriteAllText(f, "tick;kasse;prestige_cr;prestige_n;forschung_cr;forschung_n;ausbau_cr;ausbau_n;median_haendler;fonds;sektoren;npc_wirtschaft;ms_tick\n");
            double ms = _soLastTick == 0 ? 0 : (_soSw.Elapsed.TotalMilliseconds - _soMs) / Math.Max(1, U.Tick - _soLastTick);
            _soMs = _soSw.Elapsed.TotalMilliseconds; _soLastTick = U.Tick;
            float med = EndgameEconomy.Median(U);
            int npcEco = U.Stations.Values.Count(st => st.Owner != U.PlayerActor && st.Owner != U.FreeActor && st.Production.Count > 0 && !st.IsBuildSite);
            File.AppendAllText(f, FormattableString.Invariant($"{U.Tick};{Wallet:0};{PrestigeSpent:0};{PrestigeN};{ResearchSpent:0};{ResearchN};{UpgradeSpent:0};{UpgradeN};{(med == float.MaxValue ? 0 : med):0};{TraderFund.Balance(U):0};{WelleISystem.OwnSectors(U)};{npcEco};{ms:0.000}\n"));
            _soCsv = U.Tick + 20_000;
        }
        if (Sinks) SinkDiag();
        if (!Sinks || U.Tick < _soNext) return;
        _soNext = U.Tick + 500;
        try { SinkStep(); } catch (KeyNotFoundException ex) { Note($"Senken: Angebot verschwunden ({ex.Message})"); }
    }

    void SinkStep()
    {
        if (CampaignActive) return;
        foreach (var st in PlayerUpkeepOrder.Governments(U).Where(x => x.Dormant && Wallet > SinkReserve + 1_000_000f).ToList()) { var rr = C.Execute(U, $"rest:off:{st.Id.Value}"); if (rr.Success) SinkAdd($"[{U.Tick}] geweckt {st.Name}"); }
        if (DomSeats()) return;   // Voraussetzung für Prestige: bezahlte Behörde in jedem eigenen Sektor
        // Prestige: eine Stufe je Takt, billigste Stufe zuerst (Angebote zeigen je Sektor nur die nächste Stufe)
        var pr = C.Offers(U).Where(o => o.Key.StartsWith("prestige:") && o.Possible).OrderBy(o => -o.Cost).ThenBy(o => o.Key).FirstOrDefault();
        if (pr.Key is not null && Wallet + pr.Cost >= SinkReserve)
        {
            float w0 = Wallet; var r = C.Execute(U, pr.Key);
            if (r.Success) { PrestigeN++; PrestigeSpent += w0 - Wallet; SinkAdd($"[{U.Tick}] Prestige {r.Message} (Kasse {w0:0} -> {Wallet:0})"); Note(r.Message); }
        }
        if (WelleQ) ResearchSinkNote();   // Welle Q (A3)
        foreach (var o in C.Offers(U).Where(o => o.Key.StartsWith("research:") && o.Possible).OrderBy(o => -o.Cost).Take(2).ToList())
        {
            if (Wallet + o.Cost < SinkReserve) continue;
            float w0 = Wallet; var r = C.Execute(U, o.Key);
            if (r.Success) { ResearchN++; ResearchSpent += w0 - Wallet; SinkAdd($"[{U.Tick}] Forschung {r.Message} (Kasse {w0:0} -> {Wallet:0})"); }
        }
        int n = 0;
        foreach (var o in C.Offers(U).Where(o => o.Key.StartsWith("stationup:") && o.Possible).OrderBy(o => -o.Cost).ThenBy(o => o.Key).ToList())
        {
            if (n >= 3 || Wallet + o.Cost < SinkReserve) break;
            float w0 = Wallet; var r = C.Execute(U, o.Key);
            if (r.Success) { n++; UpgradeN++; UpgradeSpent += w0 - Wallet; SinkAdd($"[{U.Tick}] Ausbau {r.Message}"); }
        }
    }
}
