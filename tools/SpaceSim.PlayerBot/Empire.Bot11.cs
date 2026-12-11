using SpaceSim.Core.Comms;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Bot 11 (docs/OFFENE-PUNKTE.md, Nachprüfung der Zielläufe): Vertragsweg aktiv anstreben (Punkt 3) und Stationsumbuchung mit Kassenpuffer und Ertragsprüfung
/// (Punkt 4). Nur Spielerwege (Comms „donate“, Aufträge, Dienst), kein Eingriff in die Spielregeln.
/// </summary>
public sealed partial class Empire
{
    /// <summary>Punkt 3: Gerichtstest aus (im <c>--ziel</c>-Lauf Vorgabe, sonst <c>--nocourt</c>): er beschießt absichtlich Schiffe aller Fraktionen und senkt deren Beziehung.</summary>
    public static bool NoCourt;
    /// <summary>Punkt 3: aus mit <c>--novertrag</c>.</summary>
    public static bool NoTreaty;
    /// <summary>Punkt 4: Kasse, unter die keine Stationsumbuchung führt (Vorgabe 250 000 Cr, <c>--fundbuffer</c>).</summary>
    public static float FundBuffer = 250_000f;

    long _vtNext; readonly Dictionary<FactionId, int> _vtDon = new(); readonly Dictionary<FactionId, long> _vtJob = new();
    public int TreatyDonations, TreatyJobs; public float TreatyDonated; public readonly List<string> TreatyLog = new();

    /// <summary>
    /// Punkt 3: Für Fraktionen, die für einen Vertrag in Frage kommen (klein, kein Krieg, keine Koalition, Spieler stark genug), die Beziehung bis zur Schwelle
    /// heben: Spenden (auch ohne Dominion-Modus), danach Aufträge dieser Fraktion — nur solche, bei denen das Flaggschiff am Ziel andocken darf.
    /// </summary>
    bool TreatyWork()
    {
        if (NoTreaty || OldBot11 || !U.Rules.AnnexTreaty || U.PlayerFaction is not { } me || U.Tick < _vtNext || CampaignActive) return false;
        _vtNext = U.Tick + 1500;
        FactionId? pick = null; float pickRel = -9f;
        foreach (var f in U.NpcFactionIds())
        {
            if (!TreatyAnnex.Candidate(U, f) || Wars.AtWar(U, f, me) || CoalitionRules.IsMember(U, f)) continue;
            float rel = Math.Min(Relations.Effective(U, (ActorId)f, U.PlayerActor), Relations.Effective(U, U.PlayerActor, (ActorId)f));
            if (TreatyP.RelationOk(U, rel)) continue;
            if (TreatyP.Strength(U, me) < TreatyP.Strength(U, f) * TreatyP.Ratio(U)) continue;   // ohne Stärke nützt die Beziehung nichts
            if (rel > pickRel) { pickRel = rel; pick = f; }   // die Fraktion mit der höchsten Beziehung zuerst: am schnellsten über der Schwelle
        }
        if (pick is not { } tf) return false;
        // Spenden (kleine Kasse schont der Bot: höchstens 5 % der Kasse, wie im Dominion-Modus)
        if (Wallet > 150_000f && _vtDon.GetValueOrDefault(tf) < 60)
        {
            var amt = U.Rules.DonationAmounts.Where(a => a <= Wallet * 0.05f).DefaultIfEmpty(0f).Max();
            if (amt > 0f && Donations.Issue(U, tf, amt) is null)
            {
                var dr = P.Book("Spende", () => C.Execute(U, $"donate:{tf.Value}:{amt:0}"));
                if (dr.Success) { _vtDon[tf] = _vtDon.GetValueOrDefault(tf) + 1; TreatyDonations++; TreatyDonated += amt; _vtNext = U.Tick + 300; if (_vtDon[tf] % 5 == 1) TreatyLog.Add($"[{U.Tick}] Vertragsweg F{tf.Value}: Spende {amt:0}, Beziehung {pickRel:0.00}→{Math.Min(Relations.Effective(U, (ActorId)tf, U.PlayerActor), Relations.Effective(U, U.PlayerActor, (ActorId)tf)):0.00} (Schwelle {TreatyP.MinRelation(U):0.00})"); return true; }
            }
        }
        // Tageslimit der Spende erreicht: Aufträge dieser Fraktion (Beziehungsarbeit), höchstens alle 3000 Ticks
        if (_vtJob.TryGetValue(tf, out var jt) && U.Tick - jt < 3000) return false;
        _vtJob[tf] = U.Tick;
        if (P.NearestWith("missions", s => U.FactionOf(s) == tf && !s.IsBuildSite && P.CanReach(s.Sector)) is null) return false;
        TreatyJobs++; TreatyLog.Add($"[{U.Tick}] Vertragsweg F{tf.Value}: Beziehungsarbeit (Beziehung {pickRel:0.00})");
        return Repair(tf);
    }

    /// <summary>
    /// Punkt 4: darf diese Station jetzt Betriebskapital aus der Spielerkasse bekommen? Nur über dem Kassenpuffer und nur, wenn die Station sich lohnt: erste zwei
    /// Einzahlungen immer (Anlaufzeit), danach nur bei positivem Ertrag (<c>Station.Profit.Rate</c> &gt; 0) oder seit 12 000 Ticks ohne Einzahlung.
    /// </summary>
    bool FundAllowed(Station st)
    {
        if (OldBot11) return true;
        if (Wallet < FundBuffer + 60_000f) { FundDenied++; return false; }
        var (n, last) = _fund.GetValueOrDefault(st.Id);
        if (n < 2) return true;
        if (st.Profit.Rate > 0f) return true;
        if (U.Tick - last >= 12_000) return true;
        FundDenied++; return false;
    }
    readonly Dictionary<StationId, (int n, long last)> _fund = new(); public int FundDenied, FundBooked; public float FundSum;
    void FundNote(StationId id, float amt) { var (n, _) = _fund.GetValueOrDefault(id); _fund[id] = (n + 1, U.Tick); FundBooked++; FundSum += amt; }
}
