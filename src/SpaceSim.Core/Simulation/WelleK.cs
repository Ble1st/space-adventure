using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle K: gespeicherter Zustand — welcher Krieg ein Revanchekrieg ist (Fraktion → Beginn des Kriegs). Entsteht nur durch Spielerhandlungen (Groll aus
/// Sektorverlusten an den Spieler, Eingliederung); die NPC-Welt bleibt bitgleich.
/// </summary>
public sealed class WelleKState
{
    public SortedDictionary<int, long> RevengeSince { get; } = new();

    public static WelleKState Of(Universe u) => u.WelleK ??= new WelleKState();
}

/// <summary>Welle K (1): eine verbündete KI-Fraktion tritt einem Revanchekrieg gegen den Spieler bei.</summary>
public sealed record RevengeAllyJoined(FactionId Ally, FactionId Avenger, string Message) : SimEvent;
/// <summary>Welle K (1): eine Eingliederung durch den Spieler weckt Groll bei den verbliebenen KI-Fraktionen.</summary>
public sealed record AnnexFearNoted(FactionId Annexed, int Factions, float Added, string Message) : SimEvent;

/// <summary>
/// Welle K (1): Revanchekrieg mit Wirkung. Befund (Test 21, Revanche-Probe alle 2000 Ticks, 265 Proben): erklärt wurde nie — „Frieden zu frisch“ 84,
/// „Zu schwach“ 50 (KI 50…300 gegen Spieler 870…1 270), „Spieler führt schon Krieg“ 47; im friedlichen Flut-Lauf kamen zwei Revanchekriege, die der Bot
/// sofort für 9 950/8 475 Cr Tribut beendete. Neu (alles schaltbar): ein laufender Spielerkrieg sperrt nicht mehr (Zweifrontenkrieg bis
/// <see cref="EconomyRules.RevengeMaxPlayerWars"/>), Verbündete zählen zur Stärke und treten bei, die Eingliederung einer Fraktion weckt Groll bei den
/// übrigen, und ein Revanchekrieg lässt sich erst nach <see cref="EconomyRules.RevengeMinTicks"/> und nur für mehr Tribut beenden. Gegen Dauerkriege
/// bleiben: Groll wird mit der Erklärung verbraucht, Abklingzeit je Fraktion (60 000), Friedens-Abklingzeit, höchstens ein Revanchekrieg je Schritt.
/// </summary>
public static class RevengeK
{
    /// <summary>Stärke der Revanche-Seite: eigene Stärke, mit Regel plus die der verbündeten, kriegsfähigen KI-Fraktionen (nicht schon im Krieg mit dem Spieler).</summary>
    public static float Strength(Universe u, FactionId f)
    {
        float s = Wars.Strength(u, f);
        if (!u.Rules.RevengeCountsAllies) return s;
        foreach (var ally in JoiningAllies(u, f)) s += Wars.Strength(u, ally);
        return s;
    }

    /// <summary>Verbündete von <paramref name="f"/>, die einem Revanchekrieg beitreten würden (Id-Reihenfolge).</summary>
    public static List<FactionId> JoiningAllies(Universe u, FactionId f)
    {
        var list = new List<FactionId>();
        if (!u.Rules.RevengeCountsAllies || u.Alliances.Count == 0 || u.PlayerFaction is not { } me) return list;
        foreach (var ally in Alliances.AlliesOf(u, f))
            if (ally != me && u.IsNpcFaction(ally) && Wars.CanWage(u, ally) && !Bandits.IsEstablished(u, ally) && !Wars.AtWar(u, ally, me)
                && !Alliances.Allied(u, ally, me))
                list.Add(ally);
        return list;
    }

    /// <summary>Darf ein laufender Spielerkrieg die Revanche sperren? null = nein (Regel an und unter der Grenze), sonst der Grund.</summary>
    public static string? PlayerWarIssue(Universe u, FactionId me)
    {
        int n = 0;
        foreach (var w in u.Wars) if (w.Involves(me)) n++;
        if (n == 0) return null;
        if (!u.Rules.RevengeDuringPlayerWar) return "Der Spieler führt schon Krieg.";
        return n >= Math.Max(1, u.Rules.RevengeMaxPlayerWars) ? $"Der Spieler führt schon {n} Kriege." : null;
    }

    /// <summary>Nach der Erklärung: Revanche merken (für Mindestdauer und Tribut) und Verbündete beitreten lassen.</summary>
    public static void OnDeclared(Universe u, FactionId f, War w)
    {
        if (u.Rules.RevengeMinTicks > 0 || u.Rules.RevengeTributeFactor != 1f || u.Rules.RevengeTributeWalletShare > 0f)
            WelleKState.Of(u).RevengeSince[f.Value] = w.Since;
        if (u.PlayerFaction is not { } me) return;
        string avenger = u.Factions.TryGetValue(f, out var fa) ? fa.Name : "?";
        foreach (var ally in JoiningAllies(u, f))
        {
            var jw = Wars.Declare(u, ally, me, alliedJoin: true);
            if (u.Rules.RevengeMinTicks > 0 || u.Rules.RevengeTributeFactor != 1f || u.Rules.RevengeTributeWalletShare > 0f)
                WelleKState.Of(u).RevengeSince[ally.Value] = jw.Since;
            string name = u.Factions.TryGetValue(ally, out var fb) ? fb.Name : "?";
            u.Events.Publish(new RevengeAllyJoined(ally, f, $"{name} steht {avenger} bei und erklärt dir ebenfalls den Krieg."));
        }
    }

    /// <summary>Ist dieser Krieg (mit der KI-Seite <paramref name="ai"/>) ein Revanchekrieg?</summary>
    public static bool IsRevenge(Universe u, War w, FactionId ai) =>
        u.WelleK is { } s && s.RevengeSince.TryGetValue(ai.Value, out var since) && since == w.Since;

    /// <summary>Warum der Spieler diesen Revanchekrieg noch nicht beenden kann (null = er kann).</summary>
    public static string? EndIssue(Universe u, War w, FactionId ai)
    {
        int min = u.Rules.RevengeMinTicks;
        if (min <= 0 || !IsRevenge(u, w, ai)) return null;
        long left = w.Since + min - u.Tick;
        return left > 0 ? $"Revanchekrieg — Verhandlungen erst in {MissionRules.Rest(left)} möglich." : null;
    }

    /// <summary>Tribut im Revanchekrieg: Faktor und Mindestanteil der Spielerkasse (sonst unverändert).</summary>
    public static float Tribute(Universe u, War w, FactionId ai, float raw)
    {
        if (raw <= 0f || !IsRevenge(u, w, ai)) return raw;
        float t = raw * MathF.Max(0f, u.Rules.RevengeTributeFactor);
        if (u.Rules.RevengeTributeWalletShare > 0f) t = MathF.Max(t, MathF.Max(0f, u.PlayerWallet.Credits) * u.Rules.RevengeTributeWalletShare);
        return t;
    }

    /// <summary>Nach dem Frieden: Merker entfernen.</summary>
    public static void OnPeace(Universe u, War w)
    {
        if (u.WelleK is not { } s || s.RevengeSince.Count == 0) return;
        foreach (var f in new[] { w.A, w.B })
            if (s.RevengeSince.TryGetValue(f.Value, out var since) && since == w.Since) s.RevengeSince.Remove(f.Value);
    }

    /// <summary>Eingliederung: jede verbliebene kriegsfähige KI-Fraktion bekommt Groll (<see cref="EconomyRules.RevengeAnnexGrievance"/>).</summary>
    public static void OnAnnexed(Universe u, FactionId annexed, float share = 1f)
    {
        float add = u.Rules.RevengeAnnexGrievance * share;   // Welle O (B1): Vertragsanschluss mit kleinerem Anteil
        if (add <= 0f || !u.Rules.RevengeWars || u.PlayerFaction is not { } me) return;
        var s = WelleJState.Of(u);
        int n = 0;
        foreach (var f in u.NpcFactionIds())
        {
            if (f == annexed || !Wars.CanWage(u, f) || Bandits.IsEstablished(u, f)) continue;
            s.Grievance[f.Value] = s.Grievance.GetValueOrDefault(f.Value) + add;
            n++;
        }
        if (n == 0) return;
        string name = u.Factions.TryGetValue(annexed, out var fa) ? fa.Name : "?";
        u.Events.Publish(new AnnexFearNoted(annexed, n, add,
            $"Die Eingliederung von {name} beunruhigt die übrigen Fraktionen (Groll +{add:0.#} bei {n})."));
    }
}

/// <summary>
/// Welle K (2): Fiskalbremse der Spielerkasse. Gemessen (Test 21, Spielstände ohne Bot weitergerechnet): nach dem Eingliedern aller Fraktionen wuchs die
/// Spielerkasse um ≈ 200 000 Cr/h allein aus der Vermögensabgabe der eigenen Stationen und den Sektorsteuern, während die KI-Händler verarmten (Geld der
/// KI-Schiffe 287 000 → 66 000 Cr, Median-Kasse 3 231 → 800 Cr, kein Händler mehr über der Kaufschwelle). Faktor 1 bis
/// <see cref="EconomyRules.PlayerFiscalBrakeFrom"/>, linear 0 bei <see cref="EconomyRules.PlayerFiscalBrakeTo"/>. Rein.
/// </summary>
public static class PlayerFiscal
{
    public static float Factor(Universe u)
    {
        var r = u.Rules;
        if (!r.PlayerFiscalBrake || u.PlayerFaction is null) return 1f;
        if (r.PlayerFiscalRelative) return PlayerFiscalReference.Factor(u, u.PlayerWallet.Credits);   // Welle L (2): relativ zum Reichtum der KI
        float w = u.PlayerWallet.Credits, from = r.PlayerFiscalBrakeFrom, to = MathF.Max(r.PlayerFiscalBrakeFrom + 1f, r.PlayerFiscalBrakeTo);
        if (w <= from) return 1f;
        return Math.Clamp(1f - (w - from) / (to - from), 0f, 1f);
    }

    /// <summary>Anzeigezeile für „Meine Fraktion“ (null = Bremse greift nicht).</summary>
    public static string? Line(Universe u)
    {
        if (u.Rules.PlayerFiscalBrake && u.Rules.PlayerFiscalRelative && u.PlayerFaction is not null) return PlayerFiscalReference.Line(u);   // Welle L (2): immer mit Vergleichswert
        float f = Factor(u);
        if (f >= 1f) return null;
        return $"Fiskalbremse: {f:P0} der Abgaben erreichen deine Kasse (ab {u.Rules.PlayerFiscalBrakeFrom / 1e6f:0.#} Mio. Cr gebremst, bei {u.Rules.PlayerFiscalBrakeTo / 1e6f:0.#} Mio. nichts mehr); eigene Stationen behalten den Rest";
    }
}

/// <summary>Welle K (4): Ist ein Stationstyp überwiegend dauerhaft unrentabel (<see cref="EconomyRules.BuildSkipUnprofitableType"/>)? Rein.</summary>
public static class TypeProfit
{
    public static bool Unprofitable(Universe u, StationType type)
    {
        var r = u.Rules;
        if (!r.BuildSkipUnprofitableType) return false;
        int n = 0, bad = 0;
        foreach (var st in u.Stations.Values)
        {
            if (st.IsBuildSite || st.TypeKey != type.Key) continue;
            n++;
            if (Profitability.Unprofitable(u, st.Profit)) bad++;
        }
        return n >= Math.Max(1, r.BuildSkipUnprofitableMin) && bad > n * r.BuildSkipUnprofitableShare;
    }
}

/// <summary>Welle K (4): Meldungen zu Sektorwechseln mit dem Spieler (rein, für Ansicht und Bot).</summary>
public static class SectorChangeText
{
    /// <summary>Text für einen Besitzwechsel, an dem der Spieler beteiligt ist (null = nicht beteiligt).</summary>
    public static string? For(Universe u, SectorOwnerChanged e)
    {
        if (u.PlayerFaction is not { } me || !u.Sectors.TryGetValue(e.Sector, out var sec)) return null;
        string Name(FactionId f) => f.Value == 0 ? "niemanden" : u.Factions.TryGetValue(f, out var fa) ? fa.Name : u.ActorName(f);
        bool war = e.To.Value != 0 && e.From.Value != 0 && Wars.AtWar(u, e.From, e.To);
        if (e.From == me)
            return $"{sec.Name} verloren an {Name(e.To)} ({(war ? "im Krieg" : "durch Einfluss — mehr eigene Stationen oder eine Behörde halten ihn")}).";
        if (e.To == me)
            return $"{sec.Name} gehört jetzt dir (vorher {Name(e.From)}).";
        return null;
    }
}

/// <summary>Welle K: Speichern/Laden/Hash (additiv, v17 bleibt; nur Spielerpolitik).</summary>
public sealed class WelleKSave
{
    public List<long[]>? RevengeSince { get; set; }   // [Fraktion, Kriegsbeginn]
}

public static class WelleKCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleK is not { } c || c.RevengeSince.Count == 0) return;
        s.WelleK = new WelleKSave { RevengeSince = c.RevengeSince.Select(kv => new[] { (long)kv.Key, kv.Value }).ToList() };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleK is not { } w) return;
        var c = new WelleKState();
        if (w.RevengeSince is { } r) foreach (var d in r) if (d.Length >= 2) c.RevengeSince[(int)d[0]] = d[1];
        u.WelleK = c;
    }

    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix)
    {
        if (!includePlayerPolitics || u.WelleK is not { } c || c.RevengeSince.Count == 0) return;
        mix(0x1F21u);
        foreach (var (k, v) in c.RevengeSince) { mix((ulong)k); mix((ulong)v); }
    }
}
