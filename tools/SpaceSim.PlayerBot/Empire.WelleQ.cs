using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle Q (A2): Wirtschaftsmodus ohne feste Grenze. Befund Test 58: mit der Vorgabe (--persector 4, mit --diverse sogar höchstens 3 je Runde) kippte nie ein
/// Sektor; erst --persector 16 kippte. Jetzt baut der Bot im --dominion/--noflood-Pfad so viele Wirtschaftsstationen, wie der Einfluss zum Kippen braucht:
/// Einflussrechnung wie <see cref="SectorControl.Compute"/> (Typdeckel der Flutbremse, abgestufter Wirtschaftsfaktor, Besitzerwechsel nur mit Vorsprung
/// <see cref="EconomyRules.OwnerSwitchMargin"/>), fortgeschrieben für k zusätzliche Stationen. <c>--nowelleq</c> = alte feste Grenze.
/// </summary>
public sealed partial class Empire
{
    public static bool WelleQ = true;
    bool _researchDoneNoted;

    static bool EcoType(StationType t) => t.Government == GovernmentKind.None && !t.Hideout;

    /// <summary>
    /// Wie viele zusätzliche eigene Wirtschaftsstationen braucht der Spieler, damit der Sektor kippt (0 = reicht schon; −1 = auch mit 60 nicht)?
    /// <paramref name="next"/> liefert den Typ der i-ten neuen Station.
    /// </summary>
    public string TipWhy = "";

    public int StationsToTip(Sector sec, Func<int, Dictionary<string, int>, StationType?> next)
    {
        if (U.PlayerFaction is not { } me) return -1;
        var r = U.Rules;
        var inf = SectorControl.Compute(U, sec);
        float meW = inf.Shares.GetValueOrDefault(me) * inf.Total;
        float own = sec.Owner == me ? 0f : inf.Shares.GetValueOrDefault(sec.Owner) * inf.Total;
        float factorNow = EconomyInfluence.Factor(U, sec);
        // eigene Wirtschaftsstationen (Grundgewicht mit Typdeckel) und die des Besitzers zählen
        var seen = new Dictionary<string, int>();
        float baseEco = 0f; int mine = 0, theirs = 0;
        foreach (var id in sec.Stations.OrderBy(i => i.Value))
        {
            if (!U.Stations.TryGetValue(id, out var st) || st.IsBuildSite || !U.StationTypes.TryGetValue(st.TypeKey, out var t) || !EcoType(t)) continue;
            if (st.Owner == U.PlayerActor)
            {
                mine++;
                int n = seen.GetValueOrDefault(t.Key); seen[t.Key] = n + 1;
                float w = MathF.Max(0f, t.Influence);
                if (r.InfluenceFullStations > 0 && n >= r.InfluenceFullStations) w *= MathF.Max(0f, r.InfluenceExtraFactor);
                baseEco += w;
            }
            else if (U.FactionOf(st) == sec.Owner) theirs++;
        }
        float nonEco = meW - baseEco * MathF.Max(1f, factorNow);
        float full = r.PlayerEconomyInfluenceGraded ? EconomyInfluenceP.FullFactor(U) : r.PlayerEconomyInfluenceFactor;
        float rest = inf.Total - meW - own;
        float add = 0f;
        // Besitzerwechsel braucht den Vorsprung plus (nach einem Spieler↔KI-Wechsel) den Haltevorsprung von Welle N
        float margin = r.OwnerSwitchMargin + MathF.Max(0f, r.PlayerSectorHoldMargin);
        float pLast = 0f;
        for (int k = 0; k <= 80; k++)
        {
            if (k > 0)
            {
                var t = next(k - 1, seen);
                if (t is null) { TipWhy = $"kein baubarer Typ nach {k - 1}"; return -1; }
                int n = seen.GetValueOrDefault(t.Key); seen[t.Key] = n + 1;
                float w = MathF.Max(0f, t.Influence);
                if (r.InfluenceFullStations > 0 && n >= r.InfluenceFullStations) w *= MathF.Max(0f, r.InfluenceExtraFactor);
                add += w;
            }
            float f = sec.Owner == me || !U.IsNpcFaction(sec.Owner) ? 1f
                : r.PlayerEconomyInfluenceGraded ? EconomyInfluenceP.Graded(full, mine + k, theirs) : (mine + k > theirs ? full : 1f);
            float p = nonEco + (baseEco + add) * f;
            float total = p + own + rest;
            pLast = p;
            if (p - own >= margin * total + 0.5f) return k;
        }
        TipWhy = $"mit 80 Stationen Einfluss {pLast:0.0} gegen Besitzer {own:0.0}, Rest {rest:0.0}, Faktor bis {full:0.#} (Besitzer-Wirtschaft {theirs})";
        return -1;
    }

    /// <summary>Typ der i-ten neuen Station: mit --diverse der seltenste eigene Typ im Sektor, sonst die Flutliste ab dem aktuellen Index.</summary>
    StationType? TipType(Sector tgt, int i, Dictionary<string, int> seen)
    {
        if (Diverse)
            return PlayerBuilding.Catalog(U).Where(t => EcoType(t))   // ohne TypeIssue: das hängt am Standort des Schiffs und an der Kasse (vorübergehend)
                .OrderBy(t => seen.GetValueOrDefault(t.Key)).ThenBy(t => PlayerBuilding.Cost(U, t)).ThenBy(t => t.Key, StringComparer.Ordinal).FirstOrDefault();
        return U.StationTypes.TryGetValue(Flood[(_floodIdx + i) % Flood.Length], out var ft) ? ft : null;
    }

    /// <summary>A3: einmal vermerken, warum „Forschung für Geld“ nichts kauft (alle Projekte erforscht — Inhaltsgrenze, kein Botfehler).</summary>
    void ResearchSinkNote()
    {
        if (_researchDoneNoted || U.PlayerFaction is not { } me || !U.Factions.TryGetValue(me, out var fac)) return;
        if (U.Rules.ResearchBuyFactor <= 0f || !U.Rules.ResearchActive) { _researchDoneNoted = true; SinkAdd($"[{U.Tick}] Forschung für Geld: abgeschaltet"); return; }
        if (ResearchPurchase.Projects(U).Any()) return;
        _researchDoneNoted = true;
        int done = U.Research.Projects.Count(p => fac.Research.IsCompleted(p.Key));
        SinkAdd($"[{U.Tick}] Forschung für Geld: nichts mehr zu kaufen — {done}/{U.Research.Projects.Count} Projekte erforscht (eigene Forschungsstationen/Eingliederungen)");
    }
}
