using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle L: gespeicherter Zustand — Stand des Händlerfonds und Sperren nach dem Ausweisen eines Büros ((Sektor, Gründer) → bis Tick). Entsteht nur mit einem
/// Spielerreich (Sektorsteuern) bzw. durch Spielerhandlungen; die NPC-Welt bleibt bitgleich.
/// </summary>
public sealed class WelleLState
{
    public float Fund { get; set; }
    public SortedDictionary<(int Sector, int Founder), long> OfficeBans { get; } = new();

    public static WelleLState Of(Universe u) => u.WelleL ??= new WelleLState();
}

/// <summary>Welle L (1): der Händlerfonds hat ein freies Ersatzschiff gekauft.</summary>
public sealed record TraderFundBought(ShipId Ship, string Job, float Cost, float FundLeft) : SimEvent;
/// <summary>Welle L (1): Steueranteil, der statt zu versickern in den Händlerfonds floss (je Unterhaltsschritt, Summe).</summary>
public sealed record TraderFundDeposited(float Amount, float Fund) : SimEvent;
/// <summary>Welle L (4): ein fremdes Büro im Spielersektor zahlt Platzmiete an die Spielerkasse.</summary>
public sealed record OfficeRentPaid(ActorId Founder, StationId Station, float Amount) : SimEvent;

/// <summary>
/// Welle L (1): Händlerfonds. Befund (Welle K, Test 21, Spielstände 600 000 → 1 000 000 Ticks): nach dem Eingliedern aller Fraktionen fiel die belegte
/// Handelskapazität von 69,7 auf 45,2 von 80 Einheiten, Median-Kasse der Händler 670 Cr, keiner über der Kaufschwelle (4 000 Cr) — und den Notkauf
/// (<see cref="FleetSystem"/>, Phase 20) hätte die Fraktion mit den meisten Sektoren bezahlt: die Spielerfraktion, also die Spielerkasse (ein KI-Händler im
/// Besitz des Spielers). Neu: was von den Sektorsteuern im Spielergebiet wegen des Sektorsteuer-Anteils und der Spieler-Fiskalbremse versickerte, sammelt
/// ein Fonds (höchstens <see cref="EconomyRules.TraderFundMax"/>); er kauft freie Ersatzschiffe, wenn die Spielerfraktion den Kartenteil anführt oder keine
/// KI-Fraktion zahlen kann. Kein neues Geld: der Fonds bekommt nur, was sonst die Welt verlassen hätte.
/// </summary>
public static class TraderFund
{
    public static bool Active(Universe u) => u.Rules.TraderFund;

    public static float Balance(Universe u) => u.WelleL?.Fund ?? 0f;

    public static float FloorShare(Universe u) => u.Rules.TraderFundFloorShare > 0f ? u.Rules.TraderFundFloorShare : u.Rules.FleetTreasuryFloorShare;

    /// <summary>Zahlt <paramref name="amount"/> ein, höchstens bis zum Deckel; gibt zurück, was angenommen wurde (der Rest versickert beim Aufrufer).</summary>
    public static float Deposit(Universe u, float amount)
    {
        if (!Active(u) || amount <= 0f) return 0f;
        var s = WelleLState.Of(u);
        float take = MathF.Min(amount, MathF.Max(0f, u.Rules.TraderFundMax - s.Fund));
        if (take <= 0f) return 0f;
        s.Fund += take;
        return take;
    }

    /// <summary>Kann eine KI-Fraktion mit Sektor im Teil einen Notkauf bezahlen (gleiche Budgetregel wie der Fraktionsnotkauf)?</summary>
    public static bool NpcCanPay(Universe u, IReadOnlyList<SectorId> part)
    {
        var r = u.Rules;
        var seen = new HashSet<int>();
        foreach (var id in part)
        {
            var f = u.Sectors[id].Owner;
            if (f.Value == 0 || !seen.Add(f.Value) || !u.IsNpcFaction(f) || !u.Actors.TryGetValue(f, out var a) || a.Kind == ActorKind.Outlaw) continue;
            float budget = MathF.Min(a.Treasury.Credits - r.SubsidyReserve, FactionViability.Spendable(u, a));
            if (budget > r.NewShipStartCredits) return true;
        }
        return false;
    }

    /// <summary>Heimatsektor eines Fondskaufs: der erste Sektor des Teils, der dem Spieler gehört, sonst der erste.</summary>
    public static SectorId Home(Universe u, IReadOnlyList<SectorId> part)
    {
        foreach (var id in part) if (u.PlayerFaction is { } me && u.Sectors[id].Owner == me) return id;
        return part[0];
    }

    /// <summary>Anzeigezeile für „Deine Fraktion“ (leer = Regel aus).</summary>
    public static string Line(Universe u)
    {
        if (!Active(u) || u.PlayerFaction is null) return "";
        var trade = ShipJobs.Default.FirstOrDefault(j => j.Role == ShipRole.Trader);
        var mine = ShipJobs.Default.FirstOrDefault(j => j.Role == ShipRole.Miner);
        string cap = trade is null ? "" : $" · Handel {ShipJobs.UsedUnits(u, trade):0.#}/{trade.Limit(u.Rules):0}";
        if (mine is not null) cap += $", Bergbau {ShipJobs.UsedUnits(u, mine):0.#}/{mine.Limit(u.Rules):0}";
        return $"Händlerfonds: {Balance(u):0} Cr (aus versickerten Sektorsteuern, höchstens {u.Rules.TraderFundMax:0}){cap} — kauft freie Ersatzschiffe unter {FloorShare(u):P0} der Kapazität";
    }
}

/// <summary>
/// Welle L (2): Bezugswert der Spieler-Fiskalbremse — reichste KI-Kasse oder die Zielkasse der KI-Steuerbremse (Geldmenge ohne Spieler ×
/// <see cref="EconomyRules.TreasuryTargetShare"/> ÷ KI-Fraktionen), der größere Wert. Gemessen (Bot-Spielstände der Tests 13/16/22/24): reichste Kasse
/// 57 000…480 000 Cr, Zielkasse 240 000…740 000 Cr; die Zielkasse hält den Bezug, wenn ausgeblutete Fraktionen nur noch Kleingeld haben (Test 16: 4 Cr).
/// Etablierte Banditen zählen nicht (wie bei der KI-Steuerbremse). Rein.
/// </summary>
public static class PlayerFiscalReference
{
    public readonly record struct Ref(float Value, FactionId? Richest, float RichestTreasury, float Target, int Factions);

    /// <summary>Reichste KI-Fraktion (ohne Banditen) und ihre Kasse; Anzahl der Fraktionen.</summary>
    public static (FactionId? Richest, float Treasury, int Count) Richest(Universe u)
    {
        FactionId? best = null; float t = 0f; int n = 0;
        foreach (var f in u.NpcFactionIds())
        {
            if (Bandits.IsEstablished(u, f)) continue;
            n++;
            float c = u.Actors.TryGetValue(f, out var a) ? a.Treasury.Credits : 0f;
            if (best is null || c > t) { best = f; t = c; }
        }
        return (best, MathF.Max(0f, t), n);
    }

    public static Ref Compute(Universe u)
    {
        var (f, t, n) = Richest(u);
        if (n == 0) return new Ref(0f, null, 0f, 0f, 0);
        double money = 0;
        foreach (var st in u.Stations.Values) money += Math.Max(0f, st.Credits);
        foreach (var sh in u.Ships.Values) if (sh.IsEconomyAi) money += Math.Max(0f, sh.Credits);
        foreach (var a in u.Actors.Values) if (a.Id != u.PlayerActor) money += Math.Max(0f, a.Treasury.Credits);
        float target = (float)(money * MathF.Max(0f, u.Rules.TreasuryTargetShare) / n);
        return new Ref(MathF.Max(t, target), f, t, target, n);
    }

    /// <summary>Schwellen (ab, voll) und Bezug; ohne KI-Fraktion oder ohne Regel die festen Schwellen.</summary>
    public static (float From, float To, Ref? Reference) Thresholds(Universe u)
    {
        var r = u.Rules;
        if (r.PlayerFiscalRelative && FiscalSmooth.Has(u))   // Welle N (B4): geglättete, eingefrorene Schwellen
        {
            var (sf, st) = FiscalSmooth.Stored(u);
            var cur = Compute(u);
            return (sf, st, cur.Factions > 0 ? cur : null);
        }
        if (r.PlayerFiscalRelative)
        {
            var re = Compute(u);
            if (re.Factions > 0 && re.Value > 0f)
            {
                float from = re.Value * MathF.Max(0f, r.PlayerFiscalRelFrom);
                return (from, MathF.Max(from + 1f, re.Value * r.PlayerFiscalRelTo), re);
            }
        }
        return (r.PlayerFiscalBrakeFrom, MathF.Max(r.PlayerFiscalBrakeFrom + 1f, r.PlayerFiscalBrakeTo), null);
    }

    /// <summary>
    /// Faktor der Bremse für Kasse <paramref name="wallet"/>. Kurzweg: der Bezug ist nie kleiner als die reichste KI-Kasse — liegt die Kasse darunter mal
    /// dem Ab-Faktor, greift die Bremse sicher nicht (ohne Durchlauf über das ganze Geld; die NPC-Welt rechnet so fast nichts).
    /// </summary>
    public static float Factor(Universe u, float wallet)
    {
        var r = u.Rules;
        if (r.PlayerFiscalRelative && FiscalSmooth.Has(u))
        {
            var (sf, st) = FiscalSmooth.Stored(u);
            if (wallet <= sf) return 1f;
            return Math.Clamp(1f - (wallet - sf) / (st - sf), 0f, 1f);
        }
        if (r.PlayerFiscalRelative)
        {
            var (_, t, n) = Richest(u);
            if (n > 0 && t > 0f && wallet <= t * r.PlayerFiscalRelFrom) return 1f;
        }
        var (from, to, _) = Thresholds(u);
        if (wallet <= from) return 1f;
        return Math.Clamp(1f - (wallet - from) / (to - from), 0f, 1f);
    }

    /// <summary>Anzeigezeile mit Vergleichswert („Deine Fraktion“).</summary>
    public static string Line(Universe u)
    {
        var r = u.Rules;
        float w = u.PlayerWallet.Credits;
        var (from, to, re) = Thresholds(u);
        float f = Factor(u, w);
        static string M(float v) => v >= 1e6f ? $"{v / 1e6f:0.0} Mio." : $"{v / 1e3f:0} Tsd.";
        string basis = FiscalSmooth.Has(u)
            ? (re is { } y
                ? $"geglättet, folgt {r.PlayerFiscalRelFrom:0.#}× dem KI-Bezug langsam ({r.PlayerFiscalFollowPerDay:P0} je Tag): Zielkasse der KI {M(y.Target)} Cr, reichste {(y.Richest is { } yr ? u.ActorName((ActorId)yr) : "–")} {M(y.RichestTreasury)} Cr"
                : "eingefroren — keine KI-Fraktion mehr zum Vergleich")
            : re is { } x
            ? (x.RichestTreasury >= x.Target && x.Richest is { } rf
                ? $"{r.PlayerFiscalRelFrom:0.#}× die reichste Fraktion {u.ActorName((ActorId)rf)} ({M(x.RichestTreasury)} Cr)"
                : $"{r.PlayerFiscalRelFrom:0.#}× die Zielkasse der KI ({M(x.Target)} Cr; reichste: {(x.Richest is { } rr ? u.ActorName((ActorId)rr) : "–")} {M(x.RichestTreasury)} Cr)")
            : "feste Schwelle (keine KI-Fraktion zum Vergleich)";
        string state = f >= 1f ? "greift nicht" : $"{f:P0} der Abgaben erreichen deine Kasse, eigene Stationen behalten den Rest";
        return $"Fiskalbremse ab {M(from)} Cr ({basis}), voll bei {M(to)} Cr; deine Kasse {M(w)} Cr — {state}";
    }
}

/// <summary>
/// Welle L (3): Revanche nur mit Flotte. Befund (Welle K, Bot-Lauf): mit Stärkeverhältnis 0,15 erklärten ausgeblutete Fraktionen Selbstmordkriege und
/// beschleunigten das Eingliedern. Neu: ein kampffähiges Kriegs- oder Polizeischiff (Kampffähigkeit, Hülle ab <see cref="EconomyRules.RetreatHull"/>) oder das
/// Geld, eines über der Kriegskasse an einer erreichbaren Werft zu kaufen. Rein.
/// </summary>
public static class RevengeFleet
{
    public static bool HasCombatShip(Universe u, FactionId f)
    {
        foreach (var s in u.ShipsById())
            if ((ThreatMap.IsPolice(s) || Wars.IsWarship(s)) && u.FactionOf(s) == f && s.Has(Capability.Combat) && s.Hull >= s.MaxHull * u.Rules.RetreatHull)
                return true;
        return false;
    }

    public static bool CanBuy(Universe u, FactionId f)
    {
        if (!u.Actors.TryGetValue(f, out var a) || SecuritySystem.HomeBaseFor(u, f, null) is not { } home) return false;
        float budget = FactionViability.Spendable(u, a) - u.Rules.WarChest;
        return budget > 0f && CombatModels.AtYard(u, home.Sector, budget, 1f) is not null;
    }

    /// <summary>null = darf erklären, sonst der Grund.</summary>
    public static string? Issue(Universe u, FactionId f) =>
        !u.Rules.RevengeNeedsFleet || HasCombatShip(u, f) || CanBuy(u, f) ? null : "Keine kampffähige Flotte.";
}

/// <summary>
/// Welle L (4): Büros in Spielersektoren. Zustimmung des Spielers als Gastgeber (Beziehung beider Richtungen ≥ <see cref="EconomyRules.OfficeMinRelation"/>,
/// kein Krieg, keine Fehde, keine durchgesetzte Sperre gegen den Gründer, keine Sperre nach dem Ausweisen); Einfluss zählt dort nicht (Entscheidung: ein Büro
/// soll den Spielersektor nie kippen — schon drei Büros (3 × 1,5) überträfen eine Sektorbehörde (4) beim Gleichstand der übrigen Stationen, und gedeckelter
/// Einfluss hätte dieselbe Lücke nur verschoben). Platzmiete je Spieltag an den Spieler; wer nicht zahlen kann, schließt.
/// </summary>
public static class PlayerHostOffices
{
    public static bool Active(Universe u) => u.Rules.OfficesInPlayerSectors && u.PlayerFaction is not null;

    /// <summary>Ist der Sektor ein Spielersektor, in dem fremde Büros gelten (Regel an)?</summary>
    public static bool HostSector(Universe u, Sector sec) => Active(u) && u.PlayerFaction is { } me && sec.Owner == me;

    /// <summary>Fremdes Büro in einem Spielersektor?</summary>
    public static bool IsForeignOffice(Universe u, Station st) =>
        Active(u) && st.Owner != u.PlayerActor && Offices.IsOffice(u, st) && u.Sectors.TryGetValue(st.Sector, out var sec) && HostSector(u, sec);

    /// <summary>Warum der Spieler als Gastgeber kein Büro von <paramref name="founder"/> zulässt (null = zulässig).</summary>
    public static string? HostIssue(Universe u, Sector sec, ActorId founder)
    {
        if (u.PlayerFaction is not { } me) return "Keine Spielerfraktion.";
        var ff = u.FactionOf(founder);
        if (ff is { } f && (!u.IsNpcFaction(f) || Bandits.IsEstablished(u, f))) return "Nur KI-Fraktionen und ihre Firmen.";
        if (ff is { } g)
        {
            if (Wars.AtWar(u, me, g)) return "Krieg mit dem Spieler — kein Büro.";
            if (Feuds.InFeud(u, me, g)) return "Fehde mit dem Spieler — kein Büro.";
        }
        float min = u.Rules.OfficeMinRelation;
        if (Relations.Effective(u, u.PlayerActor, founder) < min || Relations.Effective(u, founder, u.PlayerActor) < min)
            return $"Beziehung zum Spieler unter {min:0.00}.";
        var acc = sec.Access;
        if (acc.Enforced && (acc.EntryLevel >= 4 || (acc.EntryLevel >= 1 && ff is { } h && acc.Against == h)))
            return $"Du sperrst {sec.Name} (Stufe {acc.EntryLevel}) — kein Büro.";
        if (u.WelleL is { } s && s.OfficeBans.TryGetValue((sec.Id.Value, founder.Value), out var until) && u.Tick < until)
            return $"Ausgewiesen — kein neues Büro in {sec.Name} vor Ablauf der Sperre.";
        return null;
    }

    /// <summary>Fremde Büros in Spielersektoren (Id-Reihenfolge).</summary>
    public static List<Station> Foreign(Universe u)
    {
        var list = new List<Station>();
        if (!Active(u)) return list;
        foreach (var st in u.StationsById()) if (IsForeignOffice(u, st)) list.Add(st);
        return list;
    }

    /// <summary>Kann der Spieler dieses Büro ausweisen? null = ja.</summary>
    public static string? ExpelIssue(Universe u, StationId id)
    {
        if (!Active(u)) return "Büros in deinen Sektoren sind abgeschaltet.";
        if (!u.Stations.TryGetValue(id, out var st)) return "Unbekannte Station.";
        if (!IsForeignOffice(u, st)) return $"{st.Name} ist kein fremdes Büro in deinem Sektor.";
        if (SpaceSim.Core.Combat.Siege.Of(u, st.Id) is not null) return "Das Büro wird belagert.";
        return null;
    }

    /// <summary>Weist das Büro aus: Abgang (kein Erlös), kleiner Beziehungsverlust zum Gründer, Sperre für denselben Sektor.</summary>
    public static string Expel(Universe u, StationId id)
    {
        var st = u.Stations[id];
        var founder = st.Owner;
        var sec = u.Sectors[st.Sector];
        WelleLState.Of(u).OfficeBans[(sec.Id.Value, founder.Value)] = u.Tick + Math.Max(0, u.Rules.OfficeExpelBanTicks);
        if (u.FactionOf(founder) is { } f && u.IsNpcFaction(f) && u.Rules.OfficeExpelRelationLoss > 0f)
            PlayerStanding.Change(u, f, -u.Rules.OfficeExpelRelationLoss, "office_expel");
        string name = st.Name;
        Offices.Close(u, st, "expelled");
        return $"{name} ausgewiesen — {u.ActorName(founder)} −{u.Rules.OfficeExpelRelationLoss:0.00} Beziehung, kein neues Büro in {sec.Name} für {MissionsRest(u.Rules.OfficeExpelBanTicks)}.";
    }

    static string MissionsRest(long ticks) => Missions.MissionRules.Rest(ticks);
}

/// <summary>
/// Welle L (4): Büros in Spielersektoren (Politik-Modul, Intervall 100): schließt fremde Büros, denen der Spieler als Gastgeber nicht mehr zustimmt (Krieg,
/// Fehde, Beziehung, Sperre), und zieht an jeder Spieltag-Grenze die Platzmiete ein (Gründerkasse → Spielerkasse; wer nicht zahlen kann, schließt). Ohne
/// Spielersektor nichts.
/// </summary>
public sealed class WelleLSystem : ISimSystem
{
    public const int Interval = 100;

    public void Step(Universe u, int dt)
    {
        if (!PlayerHostOffices.Active(u)) return;
        var list = PlayerHostOffices.Foreign(u);
        if (list.Count == 0) return;
        int day = Math.Max(1, u.Rules.DayTicks);
        bool rentDue = u.Rules.OfficeRentPerDay > 0f && (u.Tick / day) != ((u.Tick - dt) / day);
        foreach (var st in list)
        {
            var sec = u.Sectors[st.Sector];
            if (PlayerHostOffices.HostIssue(u, sec, st.Owner) is not null && SpaceSim.Core.Combat.Siege.Of(u, st.Id) is null)
            {
                Offices.Close(u, st, "player_host");
                continue;
            }
            if (!rentDue) continue;
            float rent = u.Rules.OfficeRentPerDay;
            if (!u.Actors.TryGetValue(st.Owner, out var a) || a.Treasury.Credits < rent) { Offices.Close(u, st, "rent"); continue; }
            a.Treasury.Credits -= rent;
            using (MoneyScope.Enter(u.Player.Treasury, MoneyCat.Income, () => "Büromiete")) u.Player.Treasury.Credits += rent;
            u.Events.Publish(new TreasuryUpkeep(a.Id, "office_rent", rent, 0f));
            u.Events.Publish(new TreasuryIncome(u.PlayerActor, "office_rent", rent));
            u.Events.Publish(new OfficeRentPaid(a.Id, st.Id, rent));
        }
    }
}

/// <summary>Welle L: Speichern/Laden/Hash (additiv, v17 bleibt; nur wenn gesetzt).</summary>
public sealed class WelleLSave
{
    public float Fund { get; set; }
    public List<long[]>? OfficeBans { get; set; }   // [Sektor, Gründer, bis Tick]
}

public static class WelleLCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleL is not { } c || (c.Fund == 0f && c.OfficeBans.Count == 0)) return;
        s.WelleL = new WelleLSave
        {
            Fund = c.Fund,
            OfficeBans = c.OfficeBans.Count > 0 ? c.OfficeBans.Select(kv => new[] { (long)kv.Key.Sector, kv.Key.Founder, kv.Value }).ToList() : null,
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleL is not { } w) return;
        var c = new WelleLState { Fund = w.Fund };
        if (w.OfficeBans is { } b) foreach (var d in b) if (d.Length >= 3) c.OfficeBans[((int)d[0], (int)d[1])] = d[2];
        u.WelleL = c;
    }

    public static void Mix(Universe u, Action<ulong> mix)
    {
        if (u.WelleL is not { } c || (c.Fund == 0f && c.OfficeBans.Count == 0)) return;
        mix(0x1F31u);
        mix(BitConverter.SingleToUInt32Bits(c.Fund));
        foreach (var (k, v) in c.OfficeBans) { mix((ulong)k.Sector); mix((ulong)k.Founder); mix((ulong)v); }
    }
}
