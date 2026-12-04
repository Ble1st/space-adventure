using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Test 31: Endspiel-Messung endspiel.csv (alle 5000 Ticks): Händlerfonds (Stand, Einzahlungen, Käufe), KI-Händler/-Schürfer (Anzahl, Kapazität, Kasse),
/// Abgänge (pleite/unrentabel/zerstört), Werftregale der Module (Einträge leer/gefüllt) und lieferbare Modelle je Werft.
/// </summary>
public sealed class EndgameProbe
{
    readonly Universe _u; readonly StreamWriter _w; long _next;
    public int FundBuys, Bankrupt, Unprofitable, Destroyed, FleetBuilt; public float FundDeposited, FundSpent;
    readonly Dictionary<string, int> _fundJobs = new();

    public EndgameProbe(Universe u, string path)
    {
        _u = u; _w = new StreamWriter(path) { AutoFlush = true };
        _w.WriteLine("tick;fonds;fonds_ein_kum;fonds_kaeufe_kum;fonds_ausgaben_kum;haendler;haendler_kap;schuerfer;schuerfer_kap;median_kasse_haendler;pleite_kum;unrentabel_kum;zerstoert_kum;ki_neubau_kum;werft_modulregale(leer/gesamt);lieferbare_modelle_je_werft");
        u.Events.Raised += On;
    }

    void On(SimEvent e)
    {
        switch (e)
        {
            case TraderFundBought b: FundBuys++; FundSpent += b.Cost; _fundJobs[b.Job] = _fundJobs.GetValueOrDefault(b.Job) + 1; break;
            case TraderFundDeposited d: FundDeposited += d.Amount; break;
            case FleetShipBuilt: FleetBuilt++; break;
            case ShipDeparted sd when sd.Role is ShipRole.Trader or ShipRole.Miner:
                if (sd.Reason == DepartureReason.Bankrupt) Bankrupt++;
                else if (sd.Reason == DepartureReason.Unprofitable) Unprofitable++;
                else if (sd.Reason == DepartureReason.Destroyed) Destroyed++;
                break;
        }
    }

    public void OnTick()
    {
        if (_u.Tick < _next) return;
        _next = _u.Tick + 5000;
        var traders = _u.Ships.Values.Where(s => s.IsEconomyAi && s.Role == ShipRole.Trader).ToList();
        var miners = _u.Ships.Values.Where(s => s.IsEconomyAi && s.Role == ShipRole.Miner).ToList();
        var tj = ShipJobs.ByKey("trade")!; var mj = ShipJobs.ByKey("mine")!;
        float tcap = ShipJobs.UsedUnits(_u, tj), mcap = ShipJobs.UsedUnits(_u, mj);
        var cash = traders.Select(s => s.Credits).OrderBy(x => x).ToList();
        float med = cash.Count == 0 ? 0f : cash[cash.Count / 2];
        var yards = new List<string>(); var deliv = new List<string>();
        foreach (var st in _u.StationsById().Where(s => !s.IsBuildSite && _u.StationTypes.TryGetValue(s.TypeKey, out var t) && t.ShipDealer is not null))
        {
            int empty = 0, all = 0;
            foreach (var (gid, e) in st.Market)
                if (_u.GoodOf(gid) is { Category: "module" } && st.IsStockOnly(gid)) { all++; if (e.Amount < 1f) empty++; }
            yards.Add($"{st.Id.Value}@{st.Owner.Value}:{empty}/{all}");
            int ok = 0, tot = 0;
            foreach (var m in _u.ShipModels.Values)
            {
                if (!ShipPurchase.SellsModel(_u, st, m)) continue;
                tot++;
                if (ShipPurchase.Materials(_u, m) is { } need && ShipPurchase.Missing(st, need).Count == 0) ok++;
            }
            deliv.Add($"{st.Id.Value}:{ok}/{tot}");
        }
        _w.WriteLine($"{_u.Tick};{TraderFund.Balance(_u):0};{FundDeposited:0};{FundBuys};{FundSpent:0};{traders.Count};{tcap:0.0};{miners.Count};{mcap:0.0};{med:0};{Bankrupt};{Unprofitable};{Destroyed};{FleetBuilt};{string.Join(" ", yards)};{string.Join(" ", deliv)}");
    }

    public string Summary() => $"Endspiel: Fonds-Einzahlungen {FundDeposited:0} Cr, Fonds-Käufe {FundBuys} ({string.Join(", ", _fundJobs.Select(kv => kv.Key + " " + kv.Value))}, {FundSpent:0} Cr), KI-Neubauten {FleetBuilt}, Händler/Schürfer-Abgänge pleite {Bankrupt}, unrentabel {Unprofitable}, zerstört {Destroyed}";
}
