using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>Ausbau Punkt 7: der Spieler bekommt ein Projekt früher, weil er es bei <paramref name="Faction"/> mitfinanziert hat.</summary>
public sealed record ResearchEarlyAccessGranted(FactionId Faction, string Project, float Share, long Tick) : SimEvent;

/// <summary>Ausbau Punkt 7: Fraktion hat ihre letzte Forschungsstation verloren — das laufende Projekt verliert <paramref name="Lost"/> FP.</summary>
public sealed record ResearchRegressed(FactionId Faction, string Project, float Lost, float Left) : SimEvent;

/// <summary>
/// Ausbau Punkt 7 (docs/FORSCHUNG.md „Forschungsrezepte“): Forschungsrezepte auf Stationen. Jede fertige Station eines Typs mit Forschungsrezepten trägt
/// genau die Rezepte, die ihr Tech-Stand (<see cref="Research.TechOf"/>) erforscht hat — als Kopie vorn in der Rezeptliste (sie laufen bei gleicher Knappheit
/// zuerst), dahinter die Grundrezepte des Typs unverändert. Wechselt der Tech-Stand (Eroberung, Eingliederung), passt <see cref="Sync"/> die Liste an. Nur mit
/// <see cref="EconomyRules.ResearchExpansion"/> und laufender Forschung (<see cref="EconomyRules.ResearchActive"/>); ohne Forschung gibt es keine Forschungsrezepte.
/// Rein, ohne Zufall, Id-Reihenfolge.
/// </summary>
public static class ResearchRecipes
{
    /// <summary>Gleicht die Rezeptlisten aller Stationen ab (ändert nur, was abweicht; eine neue Liste macht den Rollen-Zwischenspeicher der Station ungültig).</summary>
    public static void Sync(Universe u)
    {
        if (!u.Rules.ResearchExpansion || !u.Rules.ResearchActive || u.Research.Recipes.Count == 0) return;
        var desired = new List<ResearchRecipe>();
        foreach (var st in u.StationsById())
        {
            if (st.IsBuildSite) continue;
            desired.Clear();
            var tech = Research.TechOf(u, st);
            foreach (var rr in u.Research.Recipes)
                if (rr.StationType == st.TypeKey && Research.IsUnlocked(u, tech, UnlockKind.Recipe, rr.Key)) desired.Add(rr);
            if (Matches(st, desired)) continue;
            var list = new List<Recipe>(st.Production.Count + desired.Count);
            foreach (var rr in desired)
            {
                var t = rr.Template;
                list.Add(new Recipe { TicksPerCycle = t.TicksPerCycle, Inputs = new(t.Inputs), Outputs = new(t.Outputs), Research = rr.Key });
                foreach (var g in t.Inputs.Keys.Concat(t.Outputs.Keys)) if (!st.Market.ContainsKey(g)) st.Stock(g);
            }
            foreach (var r in st.Production) if (r.Research is null) list.Add(r);
            st.Production = list;
        }
    }

    /// <summary>Trägt die Station genau diese Forschungsrezepte (Reihenfolge eingeschlossen)?</summary>
    static bool Matches(Station st, List<ResearchRecipe> desired)
    {
        int i = 0;
        foreach (var r in st.Production)
        {
            if (r.Research is null) continue;
            if (i >= desired.Count || desired[i].Key != r.Research) return false;
            i++;
        }
        return i == desired.Count;
    }

    /// <summary>Forschungsrezepte dieser Station (Anzeige).</summary>
    public static IEnumerable<string> NamesOn(Universe u, Station st) =>
        st.Production.Where(r => r.Research is not null).Select(r => u.Research.Recipes.FirstOrDefault(x => x.Key == r.Research)?.Name ?? r.Research!);
}

/// <summary>Ausbau Punkt 7: Mitfinanzierung des Spielers je Fraktion und Projekt (FP) und erhaltener Frühzugang (Projekt → Tick). Gespeichert additiv.</summary>
public sealed class ResearchAccessState
{
    /// <summary>Fraktion → Projekt → vom Spieler bezahlte FP.</summary>
    public SortedDictionary<int, Dictionary<string, float>> Points = new();
    /// <summary>Projekte, auf die der Spieler Frühzugang hat (→ Tick der Freigabe).</summary>
    public Dictionary<string, long> Granted = new(StringComparer.Ordinal);

    public static ResearchAccessState Of(Universe u) => u.ResearchAccess ??= new ResearchAccessState();
    public bool IsEmpty => Points.Count == 0 && Granted.Count == 0;
}

/// <summary>
/// Ausbau Punkt 7 (docs/FORSCHUNG.md „Frühzugang“): Wer bei einer KI-Fraktion mindestens <see cref="EconomyRules.ResearchEarlyAccessShare"/> (25 %) der FP
/// eines Projekts über den Dienst „research“ (<c>fund:</c>) bezahlt hat, bekommt es <see cref="EconomyRules.ResearchEarlyAccessTicks"/> (6000) Ticks vor dem
/// Abschluss bei dieser Fraktion: sobald das Projekt dort läuft und die Rest-FP bei der Nennrate ihrer Forschungsstationen (FP je Takt ÷ Taktlänge, Summe)
/// in höchstens 6000 Ticks erreicht wären — spätestens mit dem Abschluss dort. „Bekommen“ heißt: die Spielerfraktion hat das Projekt erforscht (Module,
/// Modelle, Rezepte, Boni für eigene Schiffe und Stationen), und der Spieler kann das Freigeschaltete auch an Werften/Ausrüstern fremder Fraktionen kaufen
/// (<see cref="BuyerHas"/>). Ohne eigene Fraktion gilt nur das Zweite. Rein, ohne Zufall; Fraktionen nach Id, Projekte in Content-Reihenfolge.
/// </summary>
public static class ResearchAccess
{
    /// <summary>Hat der Spieler dieses Projekt (eigene Fraktion erforscht oder Frühzugang)?</summary>
    public static bool PlayerHas(Universe u, string project) =>
        (u.PlayerFaction is { } pf && u.Factions.TryGetValue(pf, out var fac) && fac.Research.IsCompleted(project))
        || (u.ResearchAccess is { } a && a.Granted.ContainsKey(project));

    /// <summary>Darf dieses Spielerschiff den gesperrten Inhalt an einer fremden Station kaufen/einbauen (Frühzugang oder eigene Forschung)?</summary>
    public static bool BuyerHas(Universe u, Ship buyer, UnlockKind kind, string key)
    {
        if (!u.Rules.ResearchEarlyAccess || (!buyer.IsPlayer && buyer.Owner != u.PlayerActor)) return false;
        return u.Research.LockOf(kind, key) is not { } p || PlayerHas(u, p.Key);
    }

    /// <summary>Vom Spieler bezahlte FP an einem Projekt der Fraktion.</summary>
    public static float PlayerPoints(Universe u, FactionId f, string project) =>
        u.ResearchAccess is { } a && a.Points.TryGetValue(f.Value, out var d) ? d.GetValueOrDefault(project) : 0f;

    /// <summary>Anteil der vom Spieler bezahlten FP an den Projektpunkten (0..).</summary>
    public static float Share(Universe u, FactionId f, ResearchProject p) => p.Points > 0f ? PlayerPoints(u, f, p.Key) / p.Points : 0f;

    /// <summary>Bucht eine Mitfinanzierung (aus dem Dienst „research“). Nur für KI-Fraktionen und mit Regel.</summary>
    public static void Record(Universe u, FactionId f, string project, float points)
    {
        if (!u.Rules.ResearchEarlyAccess || points <= 0f || u.IsPlayerFaction(f)) return;
        var a = ResearchAccessState.Of(u);
        if (!a.Points.TryGetValue(f.Value, out var d)) a.Points[f.Value] = d = new Dictionary<string, float>(StringComparer.Ordinal);
        d[project] = d.GetValueOrDefault(project) + points;
    }

    /// <summary>Nennrate der Forschung einer Fraktion (FP je Tick, Summe über ihre Forschungsstationen).</summary>
    public static float Rate(Universe u, FactionId f)
    {
        float rate = 0f;
        foreach (var st in Research.StationsOf(u, f))
            if (Research.ConfigOf(u, st) is { Ticks: > 0 } cfg) rate += cfg.Points / cfg.Ticks;
        return rate;
    }

    /// <summary>Ticks bis zum Abschluss bei der Fraktion bei Nennrate (nur für das laufende Projekt; null = läuft nicht oder keine Station).</summary>
    public static long? EtaTicks(Universe u, FactionId f, ResearchProject p)
    {
        if (!u.Factions.TryGetValue(f, out var fac)) return null;
        var state = fac.Research;
        if (state.IsCompleted(p.Key)) return 0;
        if (Research.Peek(u, state)?.Key != p.Key) return null;
        float rate = Rate(u, f);
        if (rate <= 0f) return null;
        return (long)MathF.Ceiling(MathF.Max(0f, p.Points - state.Progress.GetValueOrDefault(p.Key)) / rate);
    }

    /// <summary>Ticks bis zum Frühzugang (0 = sofort fällig; null = Anteil zu klein, schon erhalten oder Projekt läuft nicht).</summary>
    public static long? TicksUntil(Universe u, FactionId f, ResearchProject p)
    {
        if (PlayerHas(u, p.Key) || Share(u, f, p) + 1e-4f < u.Rules.ResearchEarlyAccessShare) return null;
        return EtaTicks(u, f, p) is { } eta ? Math.Max(0L, eta - u.Rules.ResearchEarlyAccessTicks) : null;
    }

    /// <summary>Prüft alle Mitfinanzierungen und gibt fälligen Frühzugang frei (aus dem System und direkt nach einer Finanzierung).</summary>
    public static void Check(Universe u)
    {
        if (!u.Rules.ResearchEarlyAccess || u.ResearchAccess is not { } a || a.Points.Count == 0) return;
        foreach (var (fv, byProject) in a.Points)
        {
            var f = new FactionId(fv);
            foreach (var p in u.Research.Projects)
            {
                if (!byProject.ContainsKey(p.Key) || PlayerHas(u, p.Key)) continue;
                if (TicksUntil(u, f, p) is not 0L) continue;
                a.Granted[p.Key] = u.Tick;
                if (u.PlayerFaction is { } pf && u.Factions.TryGetValue(pf, out var me)) Research.Grant(u, me, p);
                u.Events.Publish(new ResearchEarlyAccessGranted(f, p.Key, Share(u, f, p), u.Tick));
            }
        }
    }

    /// <summary>Anzeigezeile im Forschungsbereich für das laufende Projekt der Fraktion (null = nichts zu sagen).</summary>
    public static string? Line(Universe u, FactionId f)
    {
        if (!u.Rules.ResearchEarlyAccess || u.IsPlayerFaction(f) || !u.Factions.TryGetValue(f, out var fac) || Research.Peek(u, fac.Research) is not { } p) return null;
        float share = Share(u, f, p), need = u.Rules.ResearchEarlyAccessShare;
        string head = $"Frühzugang {p.Name}: dein Anteil {share * 100f:0} % (ab {need * 100f:0} %)";
        if (PlayerHas(u, p.Key)) return head + " · erhalten";
        if (share + 1e-4f < need) return head + $" · noch {MathF.Ceiling((need - share) * p.Points):0} FP";
        return TicksUntil(u, f, p) is { } t
            ? head + $" · Freigabe in ≈ {t / (float)SimClock.TicksPerSecond / 60f:0.#} min ({u.Rules.ResearchEarlyAccessTicks} Ticks vor dem Abschluss)"
            : head + " · Freigabe, sobald die Forschung läuft";
    }
}

/// <summary>
/// Ausbau Punkt 7 (docs/FORSCHUNG.md „Rückschritt“): Verliert eine Fraktion ihre letzte Forschungsstation (zerstört, aufgegeben, abgegeben), verliert ihr
/// laufendes Projekt <see cref="EconomyRules.ResearchRegressionShare"/> (50 %) seines Fortschritts, nie unter 0. Abgeschlossenes bleibt. Einmal je Verlust,
/// ohne Zufall, ohne eigenen Zustand (geprüft im Ereignis, solange die abgehende Station noch im Universum steht).
/// </summary>
public static class ResearchRegression
{
    public static void OnEvent(Universe u, SimEvent e)
    {
        if (!u.Rules.ResearchRegression || u.Research.Count == 0) return;
        switch (e)
        {
            case StationDeparted d when IsResearchType(u, d.TypeKey) && u.FactionOf(d.Owner) is { } f:
                if (!Research.StationsOf(u, f).Any(st => st.Id != d.Station)) Regress(u, f);
                break;
            case StationOwnerChanged o when u.Stations.TryGetValue(o.Station, out var st2) && IsResearchType(u, st2.TypeKey) && u.FactionOf(o.From) is { } from
                && u.FactionOf(o.To) != from:
                if (!Research.StationsOf(u, from).Any()) Regress(u, from);
                break;
        }
    }

    static bool IsResearchType(Universe u, string type) => u.StationTypes.TryGetValue(type, out var t) && t.Research is not null;

    /// <summary>Zieht dem laufenden Projekt der Fraktion den Anteil ab (keine Wirkung ohne Fortschritt).</summary>
    public static void Regress(Universe u, FactionId f)
    {
        if (!u.Factions.TryGetValue(f, out var fac) || Research.Peek(u, fac.Research) is not { } p) return;
        float have = fac.Research.Progress.GetValueOrDefault(p.Key);
        if (have <= 0f) return;
        float lost = have * Math.Clamp(u.Rules.ResearchRegressionShare, 0f, 1f);
        float left = MathF.Max(0f, have - lost);
        if (left > 0f) fac.Research.Progress[p.Key] = left; else fac.Research.Progress.Remove(p.Key);
        u.Events.Publish(new ResearchRegressed(f, p.Key, have - left, left));
    }
}

/// <summary>
/// Ausbau Punkt 7: im Forschungsmodul nach dem <see cref="ResearchSystem"/> (Intervall 10) — Forschungsrezepte abgleichen und fälligen Frühzugang freigeben;
/// hört auf Stationsabgänge und Besitzwechsel (Rückschritt). Ohne Regeln nichts.
/// </summary>
public sealed class ResearchExpansionSystem : ISimSystem, ISimEventListener
{
    public const int Interval = 10;

    public void Step(Universe u, int dt)
    {
        if (u.Rules.ResearchRegression) Attach(u);   // auch ohne Runner-Anmeldung (Balance-Werkzeug mit Zeitmessung)
        ResearchRecipes.Sync(u);
        ResearchAccess.Check(u);
    }

    // Ein Hörer je Universum (nicht je Runner): mehrere Runner auf demselben Universum (Tests, Werkzeuge) dürften den Rückschritt sonst mehrfach buchen
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Universe, object> Subscribed = new();

    public void Attach(Universe u)
    {
        if (!u.Rules.ResearchRegression || Subscribed.TryGetValue(u, out _)) return;
        Subscribed.Add(u, new object());
        u.Events.Raised += e => ResearchRegression.OnEvent(u, e);
    }
}

/// <summary>Ausbau Punkt 7: Speichern/Laden/Hash (additiv, v17 bleibt; nur Spielerpolitik, nur wenn vorhanden).</summary>
public sealed class ResearchAccessSave
{
    /// <summary>[Fraktion, Projekt, FP]</summary>
    public List<ResearchAccessPointSave>? Points { get; set; }
    public Dictionary<string, long>? Granted { get; set; }
}

public sealed class ResearchAccessPointSave
{
    public int Faction { get; set; }
    public string Project { get; set; } = "";
    public float Points { get; set; }
}

public static class ResearchAccessCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.ResearchAccess is not { } a || a.IsEmpty) return;
        s.ResearchAccess = new ResearchAccessSave
        {
            Points = a.Points.Count == 0 ? null : a.Points.SelectMany(kv => kv.Value.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => new ResearchAccessPointSave { Faction = kv.Key, Project = p.Key, Points = p.Value })).ToList(),
            Granted = a.Granted.Count == 0 ? null : a.Granted.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => kv.Value),
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.ResearchAccess is not { } r) return;
        var a = new ResearchAccessState();
        foreach (var p in r.Points ?? new())
        {
            if (!a.Points.TryGetValue(p.Faction, out var d)) a.Points[p.Faction] = d = new Dictionary<string, float>(StringComparer.Ordinal);
            d[p.Project] = p.Points;
        }
        foreach (var (k, t) in r.Granted ?? new()) a.Granted[k] = t;
        u.ResearchAccess = a.IsEmpty ? null : a;
    }

    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix, Action<float> mixF, Action<string> mixString)
    {
        if (!includePlayerPolitics || u.ResearchAccess is not { } a || a.IsEmpty) return;
        mix(0x7A01u);
        foreach (var (f, d) in a.Points)
            foreach (var (k, v) in d.OrderBy(kv => kv.Key, StringComparer.Ordinal)) { mix((ulong)f); mixString(k); mixF(v); }
        foreach (var (k, t) in a.Granted.OrderBy(kv => kv.Key, StringComparer.Ordinal)) { mix(0x7A02u); mixString(k); mix((ulong)t); }
    }
}
