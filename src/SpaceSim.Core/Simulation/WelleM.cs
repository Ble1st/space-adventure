using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>Welle M: eine laufende Koalition der KI-Fraktionen gegen den Spieler.</summary>
public sealed class CoalitionInfo
{
    public SortedSet<int> Members { get; } = new();
    /// <summary>Bündnispaare, die die Koalition selbst geschlossen hat (nur diese löst ihr Ende wieder auf).</summary>
    public SortedSet<(int A, int B)> Pairs { get; } = new();
    public long Since;
}

/// <summary>
/// Welle M: gespeicherter Zustand. KI-Teil (immer gehasht, wenn vorhanden): seit wann eine KI-Fraktion besiegt ist, ob die Konkurrenz gemeldet wurde, wer wen
/// eingegliedert hat. Spieler-Teil (nur mit Spielerpolitik gehasht): Koalition, ihr Ende, letzte gemeinsame Kriegserklärung, Koalitionskriege (Mitglied →
/// Kriegsbeginn).
/// </summary>
public sealed class WelleMState
{
    public SortedDictionary<int, long> DefeatedSince { get; } = new();
    public SortedSet<int> RivalNoted { get; } = new();
    public SortedDictionary<int, (int By, long Tick)> AnnexedBy { get; } = new();
    public CoalitionInfo? Coalition { get; set; }
    public long CoalitionEnded;
    public long LastCoalitionWar;
    public SortedDictionary<int, long> CoalitionWarSince { get; } = new();

    public static WelleMState Of(Universe u) => u.WelleM ??= new WelleMState();

    internal bool NpcEmpty => DefeatedSince.Count == 0 && RivalNoted.Count == 0 && AnnexedBy.Count == 0;
    internal bool PlayerEmpty => Coalition is null && CoalitionEnded == 0 && LastCoalitionWar == 0 && CoalitionWarSince.Count == 0;
}

/// <summary>Welle M (1): eine KI-Fraktion hat eine besiegte KI-Fraktion eingegliedert.</summary>
public sealed record FactionAnnexedByAi(FactionId Annexer, FactionId Faction, string Name, float Price, int Stations, int ShipsGone, string Message) : SimEvent;
/// <summary>Welle M (1): eine KI-Fraktion ist besiegt; eine andere wird sie nach der Frist eingliedern, wenn der Spieler nicht zuvorkommt.</summary>
public sealed record AnnexRivalNoted(FactionId Faction, FactionId Rival, long DueTick, string Message) : SimEvent;
/// <summary>Welle M (2): Koalition gegen den Spieler entstanden.</summary>
public sealed record CoalitionFormed(IReadOnlyList<FactionId> Members, float Share, string Message) : SimEvent;
/// <summary>Welle M (2): Koalition aufgelöst (Grund: share, members).</summary>
public sealed record CoalitionDissolved(string Reason, string Message) : SimEvent;
/// <summary>Welle M (2): die Koalition erklärt dem Spieler gemeinsam den Krieg (Anführer).</summary>
public sealed record CoalitionWarDeclared(FactionId Leader, float Strength, float PlayerStrength, string Message) : SimEvent;
/// <summary>Welle M (2): ein Koalitionsmitglied tritt dem Krieg eines anderen gegen den Spieler bei.</summary>
public sealed record CoalitionJoinedWar(FactionId Member, string Message) : SimEvent;

/// <summary>
/// Welle M (1): KI gliedert KI ein (<see cref="EconomyRules.AiAnnex"/>). Dieselbe Eingliederung wie beim Spieler (<see cref="Annexation.AnnexInto"/>):
/// Wirtschaftsstationen gehen an die Eingliedernde, Behörden/Baustellen/Schiffe verlassen die Welt, Kriege/Bündnisse/Fehden/Aufträge enden. Konkurrenz mit dem
/// Spieler: die KI gliedert erst nach <see cref="EconomyRules.AiAnnexGraceTicks"/> Besiegtsein ein (Meldung beim Beginn der Frist); wer zuerst eingliedert,
/// löst die Fraktion auf — danach ist sie für beide keine KI-Fraktion mehr (<see cref="Universe.IsNpcFaction"/>), eine zweite Eingliederung ist unmöglich.
/// Kein Zufall; höchstens eine Eingliederung je Schritt.
/// </summary>
public static class AiAnnexRules
{
    public static float PriceFor(Universe u, FactionId target) => MathF.Ceiling(Annexation.Price(u, target) * MathF.Max(0f, u.Rules.AiAnnexPriceFactor));

    /// <summary>Hat <paramref name="target"/> Stationen in Sektoren von <paramref name="annexer"/>?</summary>
    public static int StationsIn(Universe u, FactionId annexer, FactionId target)
    {
        int n = 0;
        foreach (var st in u.Stations.Values)
            if (st.Owner == (ActorId)target && u.Sectors.TryGetValue(st.Sector, out var sec) && sec.Owner == annexer) n++;
        return n;
    }

    /// <summary>Krieg jetzt oder Frieden vor weniger als <see cref="EconomyRules.AiAnnexWarMemoryTicks"/>?</summary>
    public static bool WarClaim(Universe u, FactionId annexer, FactionId target)
    {
        if (Wars.AtWar(u, annexer, target)) return true;
        return u.PeaceSince.TryGetValue(Wars.Key(annexer, target), out var t) && u.Tick - t < u.Rules.AiAnnexWarMemoryTicks;
    }

    /// <summary>Warum <paramref name="annexer"/> <paramref name="target"/> jetzt nicht eingliedern würde (null = würde). Rein.</summary>
    public static string? Issue(Universe u, FactionId annexer, FactionId target)
    {
        var r = u.Rules;
        if (!r.AiAnnex) return "KI-Eingliederung ist abgeschaltet.";
        if (annexer == target || !u.IsNpcFaction(annexer) || !Wars.CanWage(u, annexer) || Bandits.IsEstablished(u, annexer)) return "Keine eingliedernde Fraktion.";
        if (!Annexation.OwnsSector(u, annexer)) return "Hält selbst keinen Sektor.";
        if (!Annexation.Defeated(u, target)) return "Nicht besiegt.";
        if (!WarClaim(u, annexer, target) && StationsIn(u, annexer, target) == 0) return "Kein Anspruch (kein Krieg, keine Stationen in ihren Sektoren).";
        if (!u.Actors.TryGetValue(annexer, out var a) || FactionViability.Spendable(u, a) < PriceFor(u, target)) return "Ablöse nicht bezahlbar.";
        return null;
    }

    /// <summary>Wer würde <paramref name="target"/> eingliedern (Krieg zuerst, dann meiste Stationen in eigenen Sektoren, dann meistes Geld, dann Id)? null = niemand.</summary>
    public static FactionId? Rival(Universe u, FactionId target)
    {
        FactionId? best = null;
        (int war, int st, float money) bestKey = (-1, -1, -1f);
        foreach (var f in u.NpcFactionIds())
        {
            if (Issue(u, f, target) is not null) continue;
            var key = (Wars.AtWar(u, f, target) ? 1 : 0, StationsIn(u, f, target), FactionViability.Spendable(u, u.Actors[f]));
            if (best is null || key.CompareTo(bestKey) > 0) { best = f; bestKey = key; }
        }
        return best;
    }

    /// <summary>Hinweis für die Vorschau des Spielers (null = keine Konkurrenz).</summary>
    public static string? RivalText(Universe u, FactionId target)
    {
        if (!u.Rules.AiAnnex || u.WelleM is not { } s || !s.DefeatedSince.TryGetValue(target.Value, out var since)) return null;
        if (Rival(u, target) is not { } rival) return null;
        long left = Math.Max(0, PlayerAnnexClaim.Due(u, target, since) - u.Tick);
        return $"Achtung: {FactionName(u, rival)} gliedert sie in {MissionRules.Rest(left)} ein, wenn du nicht zuvorkommst.";
    }

    internal static string FactionName(Universe u, FactionId f) =>
        u.IsPlayerFaction(f) ? PlayerFaction.DisplayName : u.Factions.TryGetValue(f, out var fa) ? fa.Name : $"Fraktion {f.Value}";

    /// <summary>Besiegtsein merken (Frist), höchstens eine Eingliederung. true = eingegliedert.</summary>
    public static bool Step(Universe u)
    {
        var r = u.Rules;
        if (!r.AiAnnex) return false;
        var s = u.WelleM;
        // Merker aktualisieren: nur besiegte Fraktionen behalten ihren Eintrag
        if (s is not null)
            foreach (var k in s.DefeatedSince.Keys.ToList())
                if (!Annexation.Defeated(u, new FactionId(k))) { s.DefeatedSince.Remove(k); s.RivalNoted.Remove(k); PlayerAnnexClaim.Forget(u, k); }
        foreach (var f in u.NpcFactionIds())
        {
            if (!Annexation.Defeated(u, f)) continue;
            s ??= WelleMState.Of(u);
            if (!s.DefeatedSince.TryGetValue(f.Value, out var since)) { s.DefeatedSince[f.Value] = since = u.Tick; PlayerAnnexClaim.NoteDefeated(u, f, since); }   // Welle N (B2)
            var rival = Rival(u, f);
            if (rival is null) continue;
            PlayerAnnexClaim.NoteRival(u, f);   // Welle N (B2): KI-Frist ab dem Auftreten der eingliedernden Fraktion
            if (!s.RivalNoted.Contains(f.Value))
            {
                s.RivalNoted.Add(f.Value);
                long due = PlayerAnnexClaim.Due(u, f, since);
                u.Events.Publish(new AnnexRivalNoted(f, rival.Value, due,
                    $"{FactionName(u, f)} ist besiegt — {FactionName(u, rival.Value)} gliedert sie in {MissionRules.Rest(Math.Max(0, due - u.Tick))} ein, wenn du nicht zuvorkommst"
                    + (PlayerAnnexClaim.PlayerWon(u, f) ? " (Vorrang für dich als Sieger eingerechnet)." : ".")));
            }
            if (u.Tick < PlayerAnnexClaim.Due(u, f, since)) continue;   // Welle N (B2): Vorrang des Siegers
            Annex(u, rival.Value, f);
            return true;
        }
        return false;
    }

    /// <summary>Gliedert ein (ohne Prüfung; vorher <see cref="Issue"/>).</summary>
    public static string Annex(Universe u, FactionId annexer, FactionId target)
    {
        var (name, price, moved, gone) = Annexation.AnnexInto(u, target, annexer, PriceFor(u, target));
        var s = WelleMState.Of(u);
        s.DefeatedSince.Remove(target.Value);
        s.RivalNoted.Remove(target.Value);
        PlayerAnnexClaim.Forget(u, target.Value);
        s.AnnexedBy[target.Value] = (annexer.Value, u.Tick);
        string msg = $"{FactionName(u, annexer)} gliedert {name} ein ({price:0} Cr): {moved} Station{(moved == 1 ? "" : "en")} wechseln, {gone} Schiffe verlassen die Welt.";
        u.Events.Publish(new FactionAnnexedByAi(annexer, target, name, price, moved, gone, msg));
        return msg;
    }

    /// <summary>Zeile für das Fraktionsdetail (null = nichts).</summary>
    public static string? Line(Universe u, FactionId f)
    {
        if (u.WelleM is not { } s) return null;
        if (s.AnnexedBy.TryGetValue(f.Value, out var by)) return $"eingegliedert von {FactionName(u, new FactionId(by.By))} ({Comms.Comms.Ago(u, by.Tick)})";
        var own = s.AnnexedBy.Where(kv => kv.Value.By == f.Value).Select(kv => FactionName(u, new FactionId(kv.Key))).ToList();
        if (own.Count > 0) return $"hat eingegliedert: {string.Join(", ", own)}";
        if (s.DefeatedSince.ContainsKey(f.Value) && RivalText(u, f) is { } rv) return $"besiegt · {rv}";
        return null;
    }
}

/// <summary>
/// Welle M (2): Koalition gegen einen übermächtigen Spieler (<see cref="EconomyRules.Coalition"/>). Maß: Anteil der Spielerfraktion an den Sektoren, die
/// Fraktionen gehören (Spieler + KI-Staaten/-Gilden; herrenlose und Banditensektoren zählen nicht) — Begründung: Sektoren sind, was die KI an den Spieler
/// verliert und was Steuern, Einfluss und Sperren trägt; Stärke schwankt mit der Kasse (Welle A deckelt sie), Reichtum bremst schon die Fiskalbremse.
/// Hysterese: ab <see cref="EconomyRules.CoalitionFormShare"/> entsteht sie, unter <see cref="EconomyRules.CoalitionBreakShare"/> zerfällt sie. Kein Zufall.
/// </summary>
public static class CoalitionRules
{
    public static bool Active(Universe u) => u.Rules.Coalition && u.PlayerFaction is not null;

    /// <summary>(Spielersektoren, gezählte Sektoren, Anteil).</summary>
    public static (int Player, int Total, float Share) Share(Universe u)
    {
        if (u.PlayerFaction is not { } me) return (0, 0, 0f);
        int p = 0, t = 0;
        foreach (var sec in u.Sectors.Values)
        {
            var o = sec.Owner;
            if (o.Value == 0) continue;
            if (o == me) { p++; t++; continue; }
            if (u.IsNpcFaction(o) && !Bandits.IsEstablished(u, o)) t++;
        }
        return (p, t, t > 0 ? p / (float)t : 0f);
    }

    public static CoalitionInfo? Current(Universe u) => u.WelleM?.Coalition;

    public static bool IsMember(Universe u, FactionId f) => u.WelleM?.Coalition is { } c && c.Members.Contains(f.Value);

    /// <summary>Hält die Koalition dieses Bündnis (die Beziehungsschwelle des Bündnissystems gilt dafür nicht)?</summary>
    public static bool HoldsPair(Universe u, FactionId a, FactionId b) =>
        u.WelleM?.Coalition is { } c && c.Members.Contains(a.Value) && c.Members.Contains(b.Value);

    /// <summary>Kann <paramref name="f"/> Mitglied sein (kriegsfähige KI-Fraktion, keine Banditen, nicht mit dem Spieler verbündet)?</summary>
    public static bool Eligible(Universe u, FactionId f) =>
        u.IsNpcFaction(f) && Wars.CanWage(u, f) && !Bandits.IsEstablished(u, f) && !(u.PlayerFaction is { } me && Alliances.Allied(u, me, f))
        && !CoalitionFriendsR.Spared(u, f);   // Welle R (R3): Freunde bleiben neutral

    static int PlayerWars(Universe u, FactionId me)
    {
        int n = 0;
        foreach (var w in u.Wars) if (w.Involves(me)) n++;
        return n;
    }

    public static int MaxPlayerWars(Universe u) => u.Rules.CoalitionMaxPlayerWars > 0 ? u.Rules.CoalitionMaxPlayerWars : Math.Max(1, u.Rules.RevengeMaxPlayerWars);

    static bool PeaceCool(Universe u, FactionId f, FactionId me) =>
        !u.PeaceSince.TryGetValue(Wars.Key(f, me), out var t) || u.Tick - t >= u.Rules.PeaceCooldownTicks;

    public static void Step(Universe u)
    {
        var r = u.Rules;
        if (!Active(u)) return;
        var me = u.PlayerFaction!.Value;
        var (pSec, _, share) = Share(u);
        var s = u.WelleM;
        if (s?.Coalition is { } c)
        {
            Prune(u, c);
            if (CoalitionBreak.Below(u, share)) { Dissolve(u, "share", share); return; }   // Welle P (B5a): Haltezeit, Anteil in der Meldung
            if (c.Members.Count < Math.Max(2, r.CoalitionMinMembers)) { Dissolve(u, "members"); return; }
            AddMembers(u, c, me);
            JointDeclaration(u, c, me);
            JoinWars(u, c, me);
            return;
        }
        if (share < r.CoalitionFormShare || pSec < r.CoalitionMinSectors) return;
        if (TreatyGrace.Blocks(u)) return;   // Welle Q (B4a): Schonfrist nach einem Vertragsanschluss
        if (s is not null && s.CoalitionEnded > 0 && u.Tick - s.CoalitionEnded < r.CoalitionCooldownTicks) return;
        var members = Candidates(u, new List<int>());
        if (members.Count < Math.Max(2, r.CoalitionMinMembers)) return;
        var info = new CoalitionInfo { Since = u.Tick };
        WelleMState.Of(u).Coalition = info;
        CoalitionBreak.Reset(u);
        CoalitionGrowthReset.OnFormed(u);   // Welle O (A1): Wachstumszähler gehört zur neuen Koalition
        foreach (var f in members) Admit(u, info, f, me);
        var names = members.Select(f => AiAnnexRules.FactionName(u, f)).ToList();
        u.Events.Publish(new CoalitionFormed(members, share,
            $"Koalition gegen dich: {string.Join(", ", names)} verbünden sich — du hältst {share:P0} der Sektoren (unter {r.CoalitionBreakShare:P0} zerfällt sie)."));
    }

    /// <summary>Kandidaten in Id-Reihenfolge; wer mit einem früheren Kandidaten (oder Mitglied) im Krieg ist, bleibt draußen.</summary>
    static List<FactionId> Candidates(Universe u, List<int> existing)
    {
        var list = new List<FactionId>();
        var all = existing.Select(x => new FactionId(x)).ToList();
        foreach (var f in u.NpcFactionIds())
        {
            if (existing.Contains(f.Value) || !Eligible(u, f)) continue;
            if (all.Any(m => Wars.AtWar(u, m, f))) continue;
            list.Add(f);
            all.Add(f);
        }
        return list;
    }

    static void Admit(Universe u, CoalitionInfo c, FactionId f, FactionId me)
    {
        foreach (var m in c.Members.ToList())
        {
            var other = new FactionId(m);
            if (Alliances.Allied(u, f, other)) continue;
            Alliances.Form(u, f, other);
            c.Pairs.Add(m < f.Value ? (m, f.Value) : (f.Value, m));
        }
        c.Members.Add(f.Value);
        // gedeckelter Beziehungsabzug: einmal je Beitritt, nie unter die Ansehens-Untergrenze
        float loss = u.Rules.CoalitionRelationLoss;
        if (loss > 0f)
        {
            float rel = Relations.Effective(u, f, me);
            float floor = u.Rules.PlayerStandingFloor < 0f ? u.Rules.PlayerStandingFloor : -1f;
            float delta = MathF.Max(-loss, floor - rel);
            if (delta < 0f) PlayerStanding.Change(u, f, delta, "coalition");
        }
    }

    static void AddMembers(Universe u, CoalitionInfo c, FactionId me)
    {
        foreach (var f in Candidates(u, c.Members.ToList())) Admit(u, c, f, me);
    }

    static void Prune(Universe u, CoalitionInfo c)
    {
        var keep = new List<int>();
        foreach (var m in c.Members.ToList())
        {
            var f = new FactionId(m);
            bool ok = Eligible(u, f) && !keep.Any(k => Wars.AtWar(u, new FactionId(k), f));
            if (ok) keep.Add(m);
            else
            {
                c.Members.Remove(m);
                foreach (var p in c.Pairs.Where(p => p.A == m || p.B == m).ToList())
                {
                    c.Pairs.Remove(p);
                    if (Alliances.Between(u, new FactionId(p.A), new FactionId(p.B)) is { } al) Alliances.Dissolve(u, al, "coalition_end");
                }
            }
        }
    }

    public static void Dissolve(Universe u, string reason, float share = -1f)
    {
        CoalitionBreak.Reset(u);
        var s = WelleMState.Of(u);
        if (s.Coalition is not { } c) return;
        s.Coalition = null;
        s.CoalitionEnded = Math.Max(1, u.Tick);
        foreach (var p in c.Pairs)
            if (Alliances.Between(u, new FactionId(p.A), new FactionId(p.B)) is { } al) Alliances.Dissolve(u, al, "coalition_end");
        string why = reason == "share" ? CoalitionBreak.ShareText(u, share)
            : reason == "stale" ? $"du bist in {u.Rules.CoalitionStaleWars} Koalitionskriegen nicht gewachsen" : "zu wenige Mitglieder";   // Welle N (B1)
        u.Events.Publish(new CoalitionDissolved(reason, $"Die Koalition gegen dich zerfällt ({why})."));
    }

    /// <summary>Gesamtstärke der Koalition (Kriegsstärke aller Mitglieder).</summary>
    public static float Strength(Universe u, CoalitionInfo c)
    {
        float s = 0f;
        foreach (var m in c.Members) s += Wars.Strength(u, new FactionId(m));
        return s;
    }

    /// <summary>Warum die Koalition gerade nicht gemeinsam den Krieg erklärt (null = sie erklärt; Anführer in <paramref name="leader"/>).</summary>
    public static string? DeclareIssue(Universe u, CoalitionInfo c, out FactionId leader)
    {
        var r = u.Rules;
        leader = default;
        if (!r.AiWarOnPlayer || !Wars.Active(u)) return "Krieg gegen den Spieler ist abgeschaltet.";
        var me = u.PlayerFaction!.Value;
        if (c.Members.Any(m => Wars.AtWar(u, new FactionId(m), me))) return "Schon im Krieg mit dir.";
        if (u.Tick - c.Since < r.CoalitionDeclareDelayTicks) return "Koalition zu jung.";
        var s = WelleMState.Of(u);
        if (s.LastCoalitionWar > 0 && u.Tick - s.LastCoalitionWar < r.CoalitionWarCooldownTicks) return "Abklingzeit.";
        if (PlayerWars(u, me) >= MaxPlayerWars(u)) return "Du führst schon genug Kriege.";
        if (CoalitionGrowth.Issue(u) is { } grow) return grow;   // Welle N (B1)
        float own = Strength(u, c), enemy = Wars.Strength(u, me);
        if (own < r.CoalitionStrengthRatio * enemy) return $"Zu schwach ({own:0} gegen {enemy:0}).";
        foreach (var m in c.Members.Select(x => new FactionId(x)).OrderByDescending(f => Wars.Strength(u, f)).ThenBy(f => f.Value))
        {
            if (!PeaceCool(u, m, me) || FactionViability.Spendable(u, u.Actors[m]) < r.WarChest || RevengeFleet.Issue(u, m) is not null) continue;
            leader = m;
            return null;
        }
        return "Kein Mitglied kann den Krieg führen.";
    }

    static void JointDeclaration(Universe u, CoalitionInfo c, FactionId me)
    {
        if (DeclareIssue(u, c, out var leader) is not null) return;
        float own = Strength(u, c), enemy = Wars.Strength(u, me);
        var w = Wars.Declare(u, leader, me);
        var s = WelleMState.Of(u);
        s.LastCoalitionWar = Math.Max(1, u.Tick);
        s.CoalitionWarSince[leader.Value] = w.Since;
        CoalitionGrowth.OnDeclared(u);   // Welle N (B1)
        u.Events.Publish(new CoalitionWarDeclared(leader, own, enemy,
            $"Die Koalition gegen dich erklärt den Krieg — angeführt von {AiAnnexRules.FactionName(u, leader)} (Stärke {own:0} gegen {enemy:0})."));
    }

    /// <summary>Kämpft ein Mitglied gegen den Spieler (ohne Waffenstillstand), treten die übrigen bei (Friedens-Abklingzeit und Höchstzahl der Kriege beachtet).</summary>
    static void JoinWars(Universe u, CoalitionInfo c, FactionId me)
    {
        bool fighting = c.Members.Any(m => Wars.Hostile(u, new FactionId(m), me));
        if (!fighting) return;
        foreach (var m in c.Members.ToList())
        {
            var f = new FactionId(m);
            if (Wars.AtWar(u, f, me) || !Wars.CanWage(u, f) || !PeaceCool(u, f, me)) continue;
            if (FactionViability.Spendable(u, u.Actors[f]) <= 0f) continue;   // nur wer über der Rücklage steht, tritt bei (keine Pflicht-Pleite durch den Beitritt)
            if (PlayerWars(u, me) >= MaxPlayerWars(u)) return;
            var w = Wars.Declare(u, f, me, alliedJoin: true);
            WelleMState.Of(u).CoalitionWarSince[m] = w.Since;
            u.Events.Publish(new CoalitionJoinedWar(f, $"{AiAnnexRules.FactionName(u, f)} tritt als Koalitionsmitglied dem Krieg gegen dich bei."));
        }
    }

    /// <summary>
    /// Ein Koalitionsmitglied tritt über den Beistandspakt (Runde 45) einem Krieg gegen den Spieler bei — auch das ist ein Koalitionskrieg (Mindestdauer).
    /// Befund Bot-Kontrolllauf: erklärte der Spieler einem Mitglied den Krieg, trat das andere bei und der Bot schloss mit ihm im selben Tick Frieden.
    /// </summary>
    public static void NoteAllianceJoin(Universe u, FactionId member, FactionId attacker, War w)
    {
        if (!Active(u) || !u.IsPlayerFaction(attacker) || !IsMember(u, member)) return;
        WelleMState.Of(u).CoalitionWarSince[member.Value] = w.Since;
    }

    /// <summary>Ist dieser Krieg mit der KI-Seite <paramref name="ai"/> ein Koalitionskrieg?</summary>
    public static bool IsCoalitionWar(Universe u, War w, FactionId ai) =>
        u.WelleM is { } s && s.CoalitionWarSince.TryGetValue(ai.Value, out var since) && since == w.Since;

    /// <summary>Warum der Spieler diesen Koalitionskrieg noch nicht beenden kann (null = er kann).</summary>
    public static string? EndIssue(Universe u, War w, FactionId ai)
    {
        int min = u.Rules.CoalitionMinWarTicks;
        if (min <= 0 || !IsCoalitionWar(u, w, ai)) return null;
        long left = w.Since + min - u.Tick;
        return left > 0 ? $"Koalitionskrieg — Verhandlungen erst in {MissionRules.Rest(left)} möglich." : null;
    }

    /// <summary>Nach dem Frieden: Merker entfernen.</summary>
    public static void OnPeace(Universe u, War w)
    {
        if (u.WelleM is not { } s || s.CoalitionWarSince.Count == 0) return;
        foreach (var f in new[] { w.A, w.B })
            if (s.CoalitionWarSince.TryGetValue(f.Value, out var since) && since == w.Since) s.CoalitionWarSince.Remove(f.Value);
    }

    /// <summary>Zeile für Fraktionsdetail/Diplomatie (null = kein Mitglied).</summary>
    public static string? MemberLine(Universe u, FactionId f)
    {
        if (Current(u) is not { } c || !c.Members.Contains(f.Value)) return null;
        var others = c.Members.Where(m => m != f.Value).Select(m => AiAnnexRules.FactionName(u, new FactionId(m))).ToList();
        return $"Koalition gegen dich seit {Comms.Comms.Ago(u, c.Since)}" + (others.Count > 0 ? $", mit {string.Join(", ", others)}" : "");
    }

    /// <summary>Welle R (R3): befreundete Fraktionen, die keiner Koalition beitreten.</summary>
    static string FriendsSuffix(Universe u)
    {
        if (!u.Rules.CoalitionSparesFriends) return "";
        var names = u.NpcFactionIds().Where(f => !Bandits.IsEstablished(u, f) && CoalitionFriendsR.Spared(u, f)).Select(f => AiAnnexRules.FactionName(u, f)).ToList();
        return names.Count > 0 ? $" Befreundet, bleiben neutral: {string.Join(", ", names)}." : "";
    }

    /// <summary>Statuszeile für „Deine Fraktion“ (leer = Regel aus oder keine Spielerfraktion).</summary>
    public static string StatusLine(Universe u)
    {
        if (!Active(u)) return "";
        var r = u.Rules;
        var (p, t, share) = Share(u);
        if (Current(u) is { } c)
            return $"Koalition gegen dich: {string.Join(", ", c.Members.Select(m => AiAnnexRules.FactionName(u, new FactionId(m))))} — dein Sektoranteil {share:P0} ({p} von {t}); sie zerfällt unter {r.CoalitionBreakShare:P0}." + FriendsSuffix(u);
        return $"Dein Sektoranteil {share:P0} ({p} von {t}) — ab {r.CoalitionFormShare:P0} (mindestens {r.CoalitionMinSectors} Sektoren) verbünden sich die KI-Fraktionen gegen dich."
            + (TreatyGrace.Line(u) is { } g ? " " + g : "")   // Welle Q (B4a): Schonfrist nach einem Vertrag
            + FriendsSuffix(u);   // Welle R (R3)
    }
}

/// <summary>
/// Welle M (3): Obergrenzen der KI-Flotte wachsen mit der Spielerstärke (<see cref="EconomyRules.AiFleetScaling"/>), nur für Fraktionen im Krieg mit dem
/// Spieler oder in der Koalition (KI-KI-Kriege unverändert). Gekauft wird weiter nur aus dem verfügbaren Geld über der Rücklage. Rein.
/// </summary>
public static class AiFleetScale
{
    public static bool Applies(Universe u, FactionId f) =>
        u.Rules.AiFleetScaling && u.PlayerFaction is { } me && u.IsNpcFaction(f) && (Wars.AtWar(u, f, me) || CoalitionRules.IsMember(u, f));

    static int Extra(Universe u, float per, int baseCap, int maxCap)
    {
        if (per <= 0f || maxCap <= baseCap) return 0;
        float ps = Wars.Strength(u, u.PlayerFaction!.Value);
        return Math.Clamp((int)MathF.Floor(ps / per), 0, maxCap - baseCap);
    }

    /// <summary>Zusätzliche Kriegsschiffe über <see cref="EconomyRules.WarshipsPerWar"/> × Kriege und <see cref="EconomyRules.MaxWarshipsPerFaction"/>.</summary>
    public static int ExtraWarships(Universe u, FactionId f) =>
        Applies(u, f) ? Extra(u, u.Rules.AiFleetStrengthPerWarship, u.Rules.MaxWarshipsPerFaction, u.Rules.AiFleetMaxWarships) : 0;

    /// <summary>Obergrenze der Großkampfschiffe der Fraktion.</summary>
    public static int MaxCapital(Universe u, FactionId f) =>
        u.Rules.MaxCapitalShipsPerFaction
        + (Applies(u, f) ? Extra(u, u.Rules.AiFleetStrengthPerCapital, u.Rules.MaxCapitalShipsPerFaction, u.Rules.AiFleetMaxCapital) : 0);

    /// <summary>Abklingzeit zwischen Großkampfschiff-Aufträgen (kürzer, solange die Skalierung gilt).</summary>
    public static int CapitalCooldown(Universe u, FactionId f) =>
        u.Rules.AiFleetCapitalCooldownTicks > 0 && Applies(u, f) ? Math.Min(u.Rules.CapitalOrderCooldownTicks, u.Rules.AiFleetCapitalCooldownTicks) : u.Rules.CapitalOrderCooldownTicks;
}

/// <summary>Welle M (Politik-Modul, Intervall 100, nach Krieg und Bündnissen): KI-Eingliederung, Koalition. Ohne Regeln, Spielerreich und Besiegte nichts.</summary>
public sealed class WelleMSystem : ISimSystem
{
    public const int Interval = 100;

    public void Step(Universe u, int dt)
    {
        AiAnnexRules.Step(u);
        CoalitionRules.Step(u);
    }
}

/// <summary>Welle M: Speichern/Laden/Hash (additiv, v17 bleibt). KI-Teil immer, Koalition nur mit Spielerpolitik — jeweils nur, wenn vorhanden.</summary>
public sealed class WelleMSave
{
    public List<long[]>? DefeatedSince { get; set; }   // [Fraktion, Tick]
    public List<int>? RivalNoted { get; set; }
    public List<long[]>? AnnexedBy { get; set; }       // [Fraktion, Eingliedernde, Tick]
    public List<int>? CoalitionMembers { get; set; }
    public List<int[]>? CoalitionPairs { get; set; }
    public long CoalitionSince { get; set; }
    public long CoalitionEnded { get; set; }
    public long LastCoalitionWar { get; set; }
    public List<long[]>? CoalitionWarSince { get; set; }   // [Fraktion, Kriegsbeginn]
}

public static class WelleMCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleM is not { } c || (c.NpcEmpty && c.PlayerEmpty)) return;
        s.WelleM = new WelleMSave
        {
            DefeatedSince = c.DefeatedSince.Count > 0 ? c.DefeatedSince.Select(kv => new[] { (long)kv.Key, kv.Value }).ToList() : null,
            RivalNoted = c.RivalNoted.Count > 0 ? c.RivalNoted.ToList() : null,
            AnnexedBy = c.AnnexedBy.Count > 0 ? c.AnnexedBy.Select(kv => new[] { (long)kv.Key, kv.Value.By, kv.Value.Tick }).ToList() : null,
            CoalitionMembers = c.Coalition?.Members.ToList(),
            CoalitionPairs = c.Coalition?.Pairs.Select(p => new[] { p.A, p.B }).ToList(),
            CoalitionSince = c.Coalition?.Since ?? 0,
            CoalitionEnded = c.CoalitionEnded,
            LastCoalitionWar = c.LastCoalitionWar,
            CoalitionWarSince = c.CoalitionWarSince.Count > 0 ? c.CoalitionWarSince.Select(kv => new[] { (long)kv.Key, kv.Value }).ToList() : null,
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleM is not { } w) return;
        var c = new WelleMState { CoalitionEnded = w.CoalitionEnded, LastCoalitionWar = w.LastCoalitionWar };
        if (w.DefeatedSince is { } d) foreach (var x in d) if (x.Length >= 2) c.DefeatedSince[(int)x[0]] = x[1];
        if (w.RivalNoted is { } rn) foreach (var x in rn) c.RivalNoted.Add(x);
        if (w.AnnexedBy is { } ab) foreach (var x in ab) if (x.Length >= 3) c.AnnexedBy[(int)x[0]] = ((int)x[1], x[2]);
        if (w.CoalitionMembers is { } cm)
        {
            var info = new CoalitionInfo { Since = w.CoalitionSince };
            foreach (var m in cm) info.Members.Add(m);
            if (w.CoalitionPairs is { } cp) foreach (var p in cp) if (p.Length >= 2) info.Pairs.Add((p[0], p[1]));
            c.Coalition = info;
        }
        if (w.CoalitionWarSince is { } ws) foreach (var x in ws) if (x.Length >= 2) c.CoalitionWarSince[(int)x[0]] = x[1];
        u.WelleM = c;
    }

    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix)
    {
        if (u.WelleM is not { } c) return;
        if (!c.NpcEmpty)
        {
            mix(0x1F41u);
            foreach (var (k, v) in c.DefeatedSince) { mix((ulong)k); mix((ulong)v); }
            foreach (var k in c.RivalNoted) mix((ulong)k + 0x1F42u);
            foreach (var (k, v) in c.AnnexedBy) { mix((ulong)k + 0x1F43u); mix((ulong)v.By); mix((ulong)v.Tick); }
        }
        if (!includePlayerPolitics || c.PlayerEmpty) return;
        mix(0x1F44u);
        if (c.Coalition is { } info)
        {
            mix((ulong)info.Since);
            foreach (var m in info.Members) mix((ulong)m + 0x1F45u);
            foreach (var p in info.Pairs) { mix((ulong)p.A); mix((ulong)p.B); }
        }
        mix((ulong)c.CoalitionEnded); mix((ulong)c.LastCoalitionWar);
        foreach (var (k, v) in c.CoalitionWarSince) { mix((ulong)k + 0x1F46u); mix((ulong)v); }
    }
}
