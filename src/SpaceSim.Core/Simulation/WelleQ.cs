using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle Q: gespeicherter Zustand (additiv, v17 bleibt). Nur der Tick des letzten Vertragsanschlusses (B4a, Schonfrist der Koalition). Spielerpolitik:
/// gehasht nur mit Spielerpolitik und nur, wenn gesetzt.
/// </summary>
public sealed class WelleQState
{
    public long LastTreatyTick = -1;

    public static WelleQState Of(Universe u) => u.WelleQ ??= new WelleQState();
    internal bool Empty => LastTreatyTick < 0;
}

/// <summary>
/// Welle Q (B1): wer zählt für Median und Zuschuss des Händlerfonds. Befund Test 60: im Endspiel waren ~70 KI-Händler Firmenschiffe (beförderte
/// Unabhängige, Median 1360 Cr, 12 unter 600), nur ~9 frei — der Zuschuss sah nur die freien, der Fonds stand bei 500 000, die Pleiten stiegen 9 → 36.
/// Jetzt zählen KI-Händler und -Schürfer der Freien Kapitäne und der Firmen (Art <see cref="ActorKind.Independent"/>); nie Staats-/Gildenfraktionen, Spieler,
/// Banditen oder Schmuggler (Rolle). Die Firmenabschöpfung (Ausbau Punkt 9) nimmt nur einen Anteil des positiven Gewinns; der Zuschuss ist für den
/// Gewinnmesser neutral (<see cref="Profitability.Transfer"/>) und wird deshalb nicht abgeschöpft. Rein.
/// </summary>
public static class TraderGrantQ
{
    public static bool Eligible(Universe u, Ship s)
    {
        if (!u.Rules.TraderGrantFirms) return EndgameEconomy.IsFreeTrader(u, s);
        if (!s.IsEconomyAi || s.Role is not (ShipRole.Trader or ShipRole.Miner)) return false;
        if (s.Owner == u.FreeActor) return true;
        return u.Actors.TryGetValue(s.Owner, out var a) && a.Kind == ActorKind.Independent && !Bandits.IsEstablished(u, s.Owner);
    }

    /// <summary>Besitzerart für Messungen: „frei“, „Firma“ oder null (zählt nicht).</summary>
    public static string? OwnerKind(Universe u, Ship s)
    {
        if (!s.IsEconomyAi || s.Role is not (ShipRole.Trader or ShipRole.Miner)) return null;
        if (s.Owner == u.FreeActor) return "frei";
        return u.Actors.TryGetValue(s.Owner, out var a) && a.Kind == ActorKind.Independent ? "Firma" : null;
    }

    public static string Label(Universe u) => u.Rules.TraderGrantFirms ? "freie und Firmen-KI-Händler/-Schürfer" : "freie KI-Händler";
}

/// <summary>
/// Welle Q (B2): Strafexpedition. Befund Test 59: nach dem Einflussgewinn des Spielers in Abgrund hatte die Bande keinen Sektor mit Zoll mehr — der Angriff
/// auf ihren Sitz, ihre Werke und Schiffe war wieder „assault_station“ (Beziehung −0,6 → −1,0). Jetzt genügt, dass die etablierte Bande eine Station besitzt
/// (auch in einem Spielersektor) oder Zoll/Sperre gegen dich erhebt. Der Sitz fiel dort übrigens wirklich (Welle G, <see cref="BanditSeatLoss"/>: im Spielstand
/// steht der Sitzverlust-Tick); der Bot schrieb für jede Hülle 0 „AUSGESCHALTET“ und protokollierte <c>BanditSeatLost</c> nicht. Rein.
/// </summary>
public static class BanditPunitiveQ
{
    public static bool OwnsStation(Universe u, ActorId owner)
    {
        foreach (var st in u.Stations.Values) if (st.Owner == owner && !st.IsBuildSite) return true;
        return false;
    }
}

/// <summary>
/// Welle Q (B3): Ausbaukosten und Ertragsschätzung. Kosten je Stufe aus <see cref="EconomyRules.StationUpgradeCostsQ"/> (sonst Welle O). Messung Spielstand
/// Test 61 (412 eigene Wirtschaftsstationen, 120 000 Ticks): Stufe 1 überall +2,2 Cr/Tick, Stufe 3 überall +3,8 Cr/Tick — mehr Ertrag ohne Geldschöpfung gibt
/// es nicht (der Absatz begrenzt), also billiger: 0,15/0,25/0,4 der Baukosten (alles auf Stufe 3 ≈ 1,4 Mio. statt 6 Mio., Amortisation ≈ 25 statt ≈ 110
/// Spielstunden). Der Mehrertrag einer Stufe ist geschätzt als Wertschöpfung × Auslastung × Zuwachs, je Ausstoßware gedeckelt durch ihren Anteil an der offenen
/// Fehlmenge der Welt (Schätzung 1,6 Cr/Tick gegen gemessene 2,2 für Stufe 1). Kein neues Geld (die Grundeinnahme bleibt gedeckelt). Rein.
/// </summary>
public static class StationUpgradeCosts
{
    public static List<float> Shares(Universe u) => u.Rules.StationUpgradeCostsQ.Count > 0 ? u.Rules.StationUpgradeCostsQ : u.Rules.StationUpgradeCosts;

    /// <summary>Kosten der Stufe <paramref name="level"/> (1-basiert) dieser Station; 0 = gibt es nicht.</summary>
    public static float CostOf(Universe u, Station st, int level)
    {
        var shares = Shares(u);
        if (level < 1 || level > shares.Count || !u.StationTypes.TryGetValue(st.TypeKey, out var t)) return 0f;
        return MathF.Ceiling(t.BuildCost * shares[level - 1]);
    }

    static float PriceOf(Universe u, Station st, GoodId g) =>
        st.Market.TryGetValue(g, out var e) && e.Price > 0f ? e.Price : u.GoodOf(g)?.BasePrice ?? 0f;

    /// <summary>Wertschöpfung je Tick bei voller Auslastung und Faktor 1 (kann negativ sein).</summary>
    public static float ValueAddedPerTick(Universe u, Station st)
    {
        float sum = 0f;
        foreach (var r in st.Production)
        {
            float v = 0f;
            foreach (var (g, a) in r.Outputs) v += a * PriceOf(u, st, g);
            foreach (var (g, a) in r.Inputs) v -= a * PriceOf(u, st, g);
            sum += v / Math.Max(1, r.TicksPerCycle);
        }
        return sum;
    }

    /// <summary>Abnahmelage für die Schätzung: offene Fehlmenge je Ware (<see cref="ProductionDemand.OpenDemand(Universe, float[])"/>) und Zahl der Hersteller.</summary>
    public sealed class Market
    {
        public readonly float[] Demand;
        public readonly int[] Producers;
        public Market(Universe u)
        {
            Demand = ProductionDemand.OpenDemand(u, (float[]?)null);
            Producers = new int[Demand.Length];
            foreach (var st in u.Stations.Values)
            {
                if (st.IsBuildSite) continue;
                var seen = new HashSet<int>();
                foreach (var r in st.Production) foreach (var g in r.Outputs.Keys) if ((uint)g.Value < (uint)Producers.Length && seen.Add(g.Value)) Producers[g.Value]++;
            }
        }
    }

    /// <summary>
    /// Geschätzter Mehrertrag der nächsten Stufe in Cr je Spielstunde: Wertschöpfung × Auslastung × Zuwachs der Stufe, je Ausstoßware gedeckelt durch ihren Anteil
    /// an der offenen Fehlmenge der Welt (geteilt durch die Zahl der Hersteller) — ohne Abnehmer bringt mehr Ausstoß nichts. 0, wenn die Station nichts
    /// erwirtschaftet oder schon auf der höchsten Stufe ist.
    /// </summary>
    public static float NextGainPerHour(Universe u, Station st, Market? market = null)
    {
        if (StationUpgrades.LevelOf(u, st.Id) >= StationUpgrades.MaxLevel(u)) return 0f;
        float act = Math.Clamp(st.Activity, 0f, 1f), step = MathF.Max(0f, StationUpgradesP.ProductionPerLevel(u));
        if (act <= 0f || step <= 0f) return 0f;
        market ??= new Market(u);
        const float hour = SimClock.TicksPerSecond * 3600f;
        float gain = 0f;
        foreach (var r in st.Production)
        {
            float cycles = hour / Math.Max(1, r.TicksPerCycle) * act * step;   // zusätzliche Zyklen-Äquivalente je Stunde
            float absorb = 1f;
            foreach (var (g, a) in r.Outputs)
            {
                float extra = a * cycles;
                if (extra <= 0f || (uint)g.Value >= (uint)market.Demand.Length) continue;
                float share = market.Demand[g.Value] / Math.Max(1, market.Producers[g.Value]);
                absorb = MathF.Min(absorb, Math.Clamp(share / extra, 0f, 1f));
            }
            float v = 0f;
            foreach (var (g, a) in r.Outputs) v += a * PriceOf(u, st, g);
            foreach (var (g, a) in r.Inputs) v -= a * PriceOf(u, st, g);
            if (v > 0f) gain += v * cycles * absorb;
        }
        return gain;
    }

    /// <summary>Stunden für die Anzeige (unter 10 mit einer Nachkommastelle, nie „0“).</summary>
    public static string Hours(float h) => h >= 10f ? $"{h:0}" : $"{MathF.Max(0.1f, h):0.#}";

    /// <summary>Anzeige: „Stufe n: c Cr · bis +g Cr/h · amortisiert ab ≈ h h“ (null ohne nächste Stufe).</summary>
    public static string? NextLine(Universe u, Station st)
    {
        if (u.Rules.StationUpgradeHonest || u.Rules.StationUpgradeMaintenanceCut > 0f) return StationUpgradeR.NextLine(u, st);   // Welle R (R1)
        int next = StationUpgrades.LevelOf(u, st.Id) + 1;
        float cost = CostOf(u, st, next);
        if (cost <= 0f) return null;
        float gain = NextGainPerHour(u, st);
        string amort = gain > 1f ? $"amortisiert in ≈ {Hours(cost / gain)} h" : "derzeit kein Mehrertrag (keine Abnahme oder Station steht)";
        return $"Ausbau {next}: {cost:0} Cr · ≈ +{gain:0} Cr/h · {amort}";
    }
}

/// <summary>
/// Welle Q (A2-Befund): Wirtschaftseinfluss im eigenen Sektor gegen die stärkste KI-Fraktion mit Stationen dort (meiste fertige Stationen, dann kleinste Id).
/// Ohne sie: keine (der Faktor ist 1). Rein.
/// </summary>
public static class EconomyInfluenceQ
{
    public static FactionId Rival(Universe u, Sector sector)
    {
        var count = new SortedDictionary<int, int>();
        foreach (var id in sector.Stations)
            if (u.Stations.TryGetValue(id, out var st) && !st.IsBuildSite && u.FactionOf(st) is { } f && u.IsNpcFaction(f)) count[f.Value] = count.GetValueOrDefault(f.Value) + 1;
        int best = 0, bestN = 0;
        foreach (var (f, n) in count) if (n > bestN) { best = f; bestN = n; }
        return new FactionId(best);
    }
}

/// <summary>
/// Welle Q (B4a): Schonfrist nach einem Vertragsanschluss. Befund Test 57: der Vertrag mit einer Fraktion mit 2–3 Sektoren hob den Anteil des Spielers über die
/// Koalitionsschwelle — im selben Takt entstand die Koalition, ihre Mitglieder verloren je 0,1 Beziehung. Jetzt entsteht die Koalition erst
/// <see cref="EconomyRules.TreatyCoalitionGraceTicks"/> nach dem Vertrag (danach unverändert, wenn der Anteil noch reicht). Der Beziehungsabfall der Mitglieder
/// (<see cref="EconomyRules.CoalitionRelationLoss"/>) bleibt: er ist ihre Antwort auf deine Übermacht, nicht auf den Vertrag. Rein.
/// </summary>
public static class TreatyGrace
{
    public static void Note(Universe u)
    {
        if (u.Rules.TreatyCoalitionGraceTicks > 0) WelleQState.Of(u).LastTreatyTick = u.Tick;
    }

    public static long RestTicks(Universe u)
    {
        int g = u.Rules.TreatyCoalitionGraceTicks;
        if (g <= 0 || u.WelleQ is not { LastTreatyTick: >= 0 } s) return 0;
        return Math.Max(0L, s.LastTreatyTick + g - u.Tick);
    }

    public static bool Blocks(Universe u) => RestTicks(u) > 0;

    /// <summary>Anzeige für „Deine Fraktion“/Comms (null = keine Schonfrist).</summary>
    public static string? Line(Universe u)
    {
        long rest = RestTicks(u);
        return rest > 0 ? $"Schonfrist nach dem Vertrag: noch {Missions.MissionRules.Rest(rest)} min bildet sich keine Koalition." : null;
    }
}

/// <summary>
/// Welle Q (B5): welche Kriege für den Koalitionszähler (Welle N „nicht gewachsen“) zählen. Befund Test 62: der Zähler sah jeden Krieg eines Mitglieds mit dem
/// Spieler — auch die, die der Spieler selbst erklärt hatte; die Koalition zerfiel durch seine eigenen Angriffe. Jetzt nur Kriege, die ein Mitglied erklärt hat
/// (<see cref="War.A"/> Mitglied, kein Beitrittskrieg). Rein.
/// </summary>
public static class CoalitionGrowthQ
{
    public static bool Running(Universe u, CoalitionInfo? c, FactionId me)
    {
        if (c is null) return false;
        if (!u.Rules.CoalitionGrowthTheirWars) return c.Members.Any(m => Wars.AtWar(u, new FactionId(m), me));
        foreach (var w in u.Wars)
            if (w.B == me && !w.Join && c.Members.Contains(w.A.Value)) return true;
        return false;
    }
}

/// <summary>
/// Welle Q (B6): Behördenstand nach jeder Eingliederung. Befund Test 61: bei Delmor (Vertrag) und Stellan (Eingliederung) hatten alle eigenen Sektoren eine
/// Behörde — der Hinweis fehlte zu Recht, aber ohne Zeile sah das wie ein Fehler aus. Mit <see cref="EconomyRules.AnnexAuthorityAlways"/> nennt die Meldung
/// immer den Stand. Rein.
/// </summary>
public static class AnnexAuthorityQ
{
    public static string Suffix(Universe u)
    {
        if (!u.Rules.AnnexAuthorityAlways) return AnnexAuthority.Suffix(u);
        if (AnnexAuthority.Line(u) is { } l) return " " + l;
        return u.PlayerFaction is null ? "" : " Alle eigenen Sektoren haben eine Behörde.";
    }
}

/// <summary>Welle Q: Speichern/Laden/Hash (additiv, v17 bleibt).</summary>
public sealed class WelleQSave
{
    public long LastTreatyTick { get; set; } = -1;
}

public static class WelleQCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleQ is not { } c || c.Empty) return;
        s.WelleQ = new WelleQSave { LastTreatyTick = c.LastTreatyTick };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleQ is not { } w) return;
        u.WelleQ = new WelleQState { LastTreatyTick = w.LastTreatyTick };
    }

    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix)
    {
        if (!includePlayerPolitics || u.WelleQ is not { } c || c.Empty) return;
        mix(0x2081u);
        mix((ulong)(c.LastTreatyTick + 1));
    }
}
