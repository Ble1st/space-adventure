using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle I: neue Wege des Spielers nutzen — besiegte Fraktionen eingliedern (Comms „annex“), NPC-Wirtschaftsstationen in eigenen Sektoren kaufen
/// („stationbuy“, nur mit Rücklage), Supermacht-Meilenstein. Standardmäßig an (<see cref="WelleIBot"/>, <c>--nowellei</c> = alter Bot).
/// </summary>
public sealed partial class Empire
{
    public static bool WelleIBot = true;
    /// <summary>Rücklage, die der Stationskauf nie unterschreitet.</summary>
    public static float BuyReserve = 400_000f;
    long _wiNext;
    public int Annexed, StationsBought, AnnexRaces; public float AnnexSpent, BuySpent;
    public readonly List<string> WelleILog = new();

    public string WelleIText
    {
        get
        {
            string sp = U.WelleI is { SuperpowerTick: > 0 } wi ? "ab Tick " + wi.SuperpowerTick : "nie";
            string dis = string.Join(" ", U.WelleI?.Dissolved ?? new SortedSet<int>());
            string seats = string.Join(" ", (U.WelleI?.Seats ?? new SortedDictionary<int, SeatRelocationRecord>()).Select(k => k.Key + ":" + k.Value.Total));
            return $"Supermacht {sp}, aufgelöst [{dis}], Not-Sitze je Fraktion [{seats}], eigene Sektoren {WelleISystem.OwnSectors(U)}/{U.Sectors.Count}";
        }
    }

    void WelleITick()
    {
        if (!WelleIBot || U.PlayerFaction is null || U.Tick < _wiNext) return;
        _wiNext = U.Tick + 500;
        // Welle J (7): Angebote können zwischen Liste und Ausführung verschwinden (Station weg) — ein Fehler bricht den Lauf nicht mehr ab
        try { WelleIStep(); }
        catch (KeyNotFoundException ex) { Note($"Welle I: Angebot verschwunden ({ex.Message})"); }
    }

    void WelleIStep()
    {
        if (U.Rules.SuperpowerGoal && U.WelleI is { SuperpowerTick: > 0 }) Mark("Supermacht");
        foreach (var o in C.Offers(U).Where(o => o.Key.StartsWith("annex:") && o.Possible).ToList())
        {
            // Welle M: will eine KI-Fraktion dieselbe Restfraktion eingliedern (Frist läuft), reicht eine kleinere Rücklage — sonst ist sie weg
            bool race = int.TryParse(o.Key["annex:".Length..], out var af) && AiAnnexRules.RivalText(U, new FactionId(af)) is not null;
            if (Wallet + o.Cost < (race ? 20_000f : 100_000f)) continue;
            var r = C.Execute(U, o.Key);
            if (!r.Success) continue;
            Annexed++; AnnexSpent += -o.Cost; if (race) AnnexRaces++;
            WelleILog.Add($"[{U.Tick}] {r.Message}"); Note(r.Message); Mark("Fraktion eingegliedert");
        }
        // Welle O (B1): kleine, freundliche, schwache Fraktionen per Vertrag anschließen (Rücklage wie beim Eingliedern)
        foreach (var o in C.Offers(U).Where(o => o.Key.StartsWith("treaty:") && o.Possible).ToList())
        {
            if (Wallet + o.Cost < 100_000f) continue;
            var r = C.Execute(U, o.Key);
            if (!r.Success) continue;
            if (WelleR) { Treaties++; TreatySpent += -o.Cost; } else { Annexed++; AnnexSpent += -o.Cost; }   // Welle R (R6): Vertrag getrennt gezählt
            WelleILog.Add($"[{U.Tick}] VERTRAG {r.Message}"); Note(r.Message); Mark("Anschluss per Vertrag");
        }
        if (CampaignActive) return;
        // Welle O (B5c): überschüssiges Geld (über 5 Mio.) in Ausbaustufen eigener Stationen — höchstens einen je Takt
        if (Wallet > 5_000_000f && C.Offers(U).Where(o => o.Key.StartsWith("stationup:") && o.Possible).OrderBy(o => -o.Cost).FirstOrDefault() is { Key: not null } up)
        {
            var r = C.Execute(U, up.Key);
            if (r.Success) { WelleILog.Add($"[{U.Tick}] {r.Message}"); Note(r.Message); }
        }
        // eine Station je Takt, die günstigste zuerst
        var buy = C.Offers(U).Where(o => o.Key.StartsWith("stationbuy:") && o.Possible).OrderBy(o => -o.Cost).FirstOrDefault();
        if (buy.Key is not null && Wallet + buy.Cost >= BuyReserve)
        {
            var r = C.Execute(U, buy.Key);
            if (r.Success) { StationsBought++; BuySpent += -buy.Cost; WelleILog.Add($"[{U.Tick}] {r.Message}"); Note(r.Message); Mark("Station gekauft"); }
        }
    }
}
