using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Test 19 (--peaceextras): friedliche Strukturwege — Firmensitz, Büros in fremden Sektoren (mit Zustimmung), Schutzverträge (Bündnisse macht Diplo).
/// Nur Comms-Aktionen (Spielerwege). Opportunistisch am Ort des aktiven Schiffs; ein gezielter Flug zu einem Sektor, in dem ein Büro/Firmensitz möglich ist.
/// </summary>
public sealed partial class Empire
{
    public static bool PeaceExtras;
    long _pxNext, _pxTrip; public int PxSeat, PxOffices, PxProtect; public readonly List<string> PxLog = new();

    bool PeaceStep()
    {
        if (!PeaceExtras || U.PlayerFaction is null || U.Tick < _pxNext) return false;
        _pxNext = U.Tick + 800;
        float keep = 250_000f;
        foreach (var o in C.Offers(U).Where(o => o.Possible).ToList())
        {
            if (Wallet + o.Cost < keep) continue;
            bool fs = o.Key.StartsWith("firmseat:found"), of = o.Key.StartsWith("office:found"), pr = o.Key.StartsWith("protection:buy");
            if (!fs && !of && !pr) continue;
            if (of && PxOffices >= 6) continue;
            var r = P.Book(fs ? "Firmensitz" : of ? "Büro" : "Schutzvertrag", () => C.Execute(U, o.Key));
            if (r.Success) { if (fs) PxSeat++; else if (of) PxOffices++; else PxProtect++; PxLog.Add($"[{U.Tick}] {o.Key}: {r.Message}"); Note($"Friedensweg {o.Key}: {r.Message}"); Mark(fs ? "Firmensitz" : of ? "Büro" : "Schutzvertrag"); return true; }
        }
        if (U.Tick >= _pxTrip && Wallet > keep + 60000f && !P.Danger())
        {
            foreach (var sec in U.Sectors.Values.OrderBy(s => U.Hops(P.Me.Sector, s.Id)))
            {
                if (sec.Id == P.Me.Sector || U.Hops(P.Me.Sector, sec.Id) < 0) continue;
                bool wantOffice = U.Rules.PlayerOffices && PxOffices < 6 && PlayerSeatsOffices.OfficeIssue(U, sec.Id) is null;
                bool wantSeat = U.Rules.PlayerFirmSeat && PxSeat == 0 && PlayerSeatsOffices.Seat(U) is null && PlayerSeatsOffices.SeatIssue(U, sec.Id) is null;
                if (!wantOffice && !wantSeat) continue;
                _pxTrip = U.Tick + 6000;
                if (P.GoToSector(sec.Id, out var why)) Note($"Friedensweg: Flug nach {sec.Name} ({(wantSeat ? "Firmensitz" : "Büro")})");
                else Note($"Friedensweg: Weg nach {sec.Name} verwehrt: {why}");
                return true;
            }
        }
        return false;
    }
}
