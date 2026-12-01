using System.Text;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle H2: Messung von Durchgangsrecht (H2, <see cref="EconomyRules.PlayerTransitRight"/>) und Contest-Tagesdeckel (H1,
/// <see cref="EconomyRules.PlayerContestLossPerDay"/>) im Bot-Lauf. Nur lesend: zählt Ereignisse und wertet Tore mit und ohne Durchgangsrecht aus
/// (die Regel wird dafür kurz umgeschaltet; <see cref="GateAccess.Evaluate"/> ist rein). Ausgaben: durchgang.txt, durchgang.csv, contest.csv.
/// </summary>
public sealed class H2Measure
{
    public static H2Measure? Current;
    readonly Universe U;
    readonly StreamWriter _gate, _contestOut;
    long _nextDay;

    // Durchgang
    public int TollsPlayer, TollsRelieved, TollsJumpDrive, RouteBlocked, Rerouted, JumpsDenied, JumpsAllowed;
    public readonly Dictionary<string, int> DenyReasons = new();
    long _sideDays, _deniedEmpty, _deniedEmptyOff, _deniedLaden, _deniedLadenOff;

    // Contest/Ansehen
    readonly Dictionary<(int f, long day), float> _contest = new();
    readonly Dictionary<int, float> _contestTotal = new();
    readonly Dictionary<int, float> _contestMaxDay = new();
    readonly Dictionary<int, (int n, float amount, float gain)> _don = new();
    readonly Dictionary<int, (int up, int down)> _cross = new();
    readonly Dictionary<int, (float min, float max, float last)> _rel = new();
    readonly Dictionary<int, int> _daysBelow = new(), _daysAbove = new(), _upAfterDonation = new();
    readonly Dictionary<int, long> _lastDonation = new();
    readonly Dictionary<(int f, long day), int> _donDay = new();
    int _days;

    public H2Measure(Universe u, string outDir)
    {
        U = u; Current = this;
        _gate = new StreamWriter(Path.Combine(outDir, "durchgang.csv")) { AutoFlush = true };
        _gate.WriteLine("tag;tick;zoll_spieler;dank_durchgangsrecht;sprungantrieb_zoll;route_blockiert;umgeplant;sprung_abgewiesen;tore_gesperrt_leer;tore_gesperrt_leer_ohne_recht;tore_gesperrt_beladen;tore_gesperrt_beladen_ohne_recht;sektoren_eigen");
        _contestOut = new StreamWriter(Path.Combine(outDir, "contest.csv")) { AutoFlush = true };
        _contestOut.WriteLine("tag;tick;fraktion;contest_abzug;deckel;beziehung;sperrstufe_gg_spieler;umkaempft;spenden_heute");
        u.Events.Raised += OnEvent;
    }

    float Threshold => U.Rules.LockThresholds.Count > 0 ? U.Rules.LockThresholds[0] : -0.15f;

    void OnEvent(SimEvent e)
    {
        switch (e)
        {
            case TollPaid tp when U.Ships.TryGetValue(tp.Ship, out var s) && s.Owner == U.PlayerActor:
                TollsPlayer++;
                if (tp.Gate.Value == 0) { TollsJumpDrive++; break; }
                if (U.Gates.TryGetValue(tp.Gate, out var g) && U.Rules.PlayerTransitRight)
                {
                    U.Rules.PlayerTransitRight = false;
                    try { if (GateAccess.Evaluate(U, g, GateAccess.ProfileOf(U, s), s).Policy == AccessPolicy.Deny) TollsRelieved++; }
                    finally { U.Rules.PlayerTransitRight = true; }
                }
                break;
            case RouteBlocked rb when U.Ships.TryGetValue(rb.Ship, out var s2) && s2.Owner == U.PlayerActor: RouteBlocked++; break;
            case ShipRerouted rr when U.Ships.TryGetValue(rr.Ship, out var s3) && s3.Owner == U.PlayerActor: Rerouted++; break;
            case StandingChanged sc when sc.Reason == "player_contest":
                {
                    long day = U.Tick / Math.Max(1, U.Rules.DayTicks);
                    float loss = sc.From - sc.To;
                    _contest[(sc.Faction.Value, day)] = _contest.GetValueOrDefault((sc.Faction.Value, day)) + loss;
                    _contestTotal[sc.Faction.Value] = _contestTotal.GetValueOrDefault(sc.Faction.Value) + loss;
                    break;
                }
            case DonationMade d:
                {
                    var o = _don.GetValueOrDefault(d.Faction.Value);
                    _don[d.Faction.Value] = (o.n + 1, o.amount + d.Amount, o.gain + d.Gain);
                    _lastDonation[d.Faction.Value] = U.Tick;
                    var dk = (d.Faction.Value, U.Tick / Math.Max(1, U.Rules.DayTicks)); _donDay[dk] = _donDay.GetValueOrDefault(dk) + 1;
                    break;
                }
        }
        if (e is StandingChanged st && Math.Abs(st.To - st.From) > 0f)
        {
            float thr = Threshold;
            var c = _cross.GetValueOrDefault(st.Faction.Value);
            if (st.From < thr && st.To >= thr) { c.up++; if (_lastDonation.TryGetValue(st.Faction.Value, out var ld) && U.Tick - ld <= 4L * U.Rules.DayTicks) _upAfterDonation[st.Faction.Value] = _upAfterDonation.GetValueOrDefault(st.Faction.Value) + 1; }
            if (st.From >= thr && st.To < thr) c.down++;
            _cross[st.Faction.Value] = c;
        }
    }

    /// <summary>Vom Piloten: Torsprung des aktiven Schiffs abgewiesen bzw. erlaubt.</summary>
    public void OnJump(bool allowed, string reason)
    {
        if (allowed) { JumpsAllowed++; return; }
        JumpsDenied++;
        string key = reason.Length > 60 ? reason[..60] : reason;
        DenyReasons[key] = DenyReasons.GetValueOrDefault(key) + 1;
    }

    /// <summary>Einmal je Spieltag: Tore mit und ohne Durchgangsrecht, Beziehungen, Contest-Summe des Tages.</summary>
    public void OnTick()
    {
        if (U.Tick < _nextDay) return;
        long dayTicks = Math.Max(1, U.Rules.DayTicks);
        long day = U.Tick / dayTicks;
        _nextDay = (day + 1) * dayTicks;
        _days++;
        // Tore: wie viele Torseiten weisen ein leeres/beladenes Spielerschiff ab — mit und ohne Durchgangsrecht
        int de = 0, deo = 0, dl = 0, dlo = 0;
        bool rule = U.Rules.PlayerTransitRight;
        foreach (var g in U.Gates.Values)
        {
            if (g.Wormhole) continue;
            var empty = new MobilityProfile(U.PlayerActor, false, 0f, false);
            var laden = empty with { Laden = true };
            if (!GateAccess.Evaluate(U, g, empty).Allowed) de++;
            if (!GateAccess.Evaluate(U, g, laden).Allowed) dl++;
            U.Rules.PlayerTransitRight = false;
            try
            {
                if (!GateAccess.Evaluate(U, g, empty).Allowed) deo++;
                if (!GateAccess.Evaluate(U, g, laden).Allowed) dlo++;
            }
            finally { U.Rules.PlayerTransitRight = rule; }
        }
        _sideDays++; _deniedEmpty += de; _deniedEmptyOff += deo; _deniedLaden += dl; _deniedLadenOff += dlo;
        int own = U.Sectors.Values.Count(x => U.PlayerFaction is { } pf && x.Owner == pf);
        _gate.WriteLine($"{day};{U.Tick};{TollsPlayer};{TollsRelieved};{TollsJumpDrive};{RouteBlocked};{Rerouted};{JumpsDenied};{de};{deo};{dl};{dlo};{own}");
        // Contest und Beziehung je Fraktion (gestriger Tag ist abgeschlossen)
        long prev = day - 1;
        foreach (var f in U.NpcFactionIds())
        {
            float rel = Relations.Effective(U, new ActorId(f.Value), U.PlayerActor);
            var r = _rel.TryGetValue(f.Value, out var rr) ? (Math.Min(rr.min, rel), Math.Max(rr.max, rel), rel) : (rel, rel, rel);
            _rel[f.Value] = r;
            if (rel < Threshold) _daysBelow[f.Value] = _daysBelow.GetValueOrDefault(f.Value) + 1; else _daysAbove[f.Value] = _daysAbove.GetValueOrDefault(f.Value) + 1;
            float loss = _contest.GetValueOrDefault((f.Value, prev));
            if (loss > _contestMaxDay.GetValueOrDefault(f.Value)) _contestMaxDay[f.Value] = loss;
            int lockLvl = U.Sectors.Values.Where(x => x.Owner == f && x.Access.Against is { } ag && U.PlayerFaction is { } pf2 && ag == pf2).Select(x => x.Access.EntryLevel).DefaultIfEmpty(0).Max();
            int contested = U.Sectors.Values.Count(x => x.Owner == f && x.Contested);
            int donToday = _donDay.GetValueOrDefault((f.Value, prev));
            _contest.Remove((f.Value, prev - 1));
            WriteContest(prev, f.Value, loss, rel, lockLvl, contested, donToday);
        }
    }

    void WriteContest(long day, int f, float loss, float rel, int lockLvl, int contested, int don) =>
        _contestOut.WriteLine($"{day};{U.Tick};{f};{loss:0.0000};{U.Rules.PlayerContestLossPerDay:0.000};{rel:0.000};{lockLvl};{contested};{don}");

    public string Summary()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Welle H2 Messung (Durchgangsrecht {(U.Rules.PlayerTransitRight ? "an" : "aus")}, Contest-Deckel {U.Rules.PlayerContestLossPerDay:0.00}/Tag, Befehlsgrenze ehrlich {(U.Rules.FleetCapacityHonest ? "an" : "aus")})");
        sb.AppendLine($"Zoll gezahlt (Spielerschiffe): {TollsPlayer}, davon dank Durchgangsrecht (ohne Regel abgewiesen): {TollsRelieved}, Sprungantrieb: {TollsJumpDrive}");
        sb.AppendLine($"Abgewiesen: Torsprünge des aktiven Schiffs {JumpsDenied} (erlaubt {JumpsAllowed}), Flotte Route blockiert {RouteBlocked}, umgeplant {Rerouted}");
        foreach (var kv in DenyReasons.OrderByDescending(k => k.Value).Take(8)) sb.AppendLine($"   {kv.Value}× {kv.Key}");
        double d = Math.Max(1, _sideDays);
        sb.AppendLine($"Gesperrte Torseiten im Tagesmittel: leer {_deniedEmpty / d:0.0} (ohne Recht {_deniedEmptyOff / d:0.0}), beladen {_deniedLaden / d:0.0} (ohne Recht {_deniedLadenOff / d:0.0}) — {_sideDays} Tage");
        sb.AppendLine($"Contest-Abzug je Fraktion (Summe / größter Tag; Deckel {U.Rules.PlayerContestLossPerDay:0.00}/Tag):");
        foreach (var f in U.NpcFactionIds())
        {
            var r = _rel.GetValueOrDefault(f.Value);
            var dn = _don.GetValueOrDefault(f.Value);
            var c = _cross.GetValueOrDefault(f.Value);
            sb.AppendLine($"   Fraktion {f.Value}: Abzug {_contestTotal.GetValueOrDefault(f.Value):0.00} / max {_contestMaxDay.GetValueOrDefault(f.Value):0.000}; Beziehung min {r.min:0.00} max {r.max:0.00} Ende {r.last:0.00}; Tage unter {Threshold:0.00}: {_daysBelow.GetValueOrDefault(f.Value)} von {_days}; Spenden {dn.n} ({dn.amount:0} Cr, +{dn.gain:0.00}); über die erste Sperrschwelle gestiegen {c.up}× (davon ≤ 4 Tage nach Spende {_upAfterDonation.GetValueOrDefault(f.Value)}), darunter gefallen {c.down}×");
        }
        return sb.ToString();
    }
}
