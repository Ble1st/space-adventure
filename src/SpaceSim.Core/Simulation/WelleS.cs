using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>Welle S: gespeicherter Zustand (additiv, v17 bleibt): Sparbetrieb-Stationen, Effizienzstufen, Sektor-Steuertöpfe. Leer = nie benutzt (Hash unverändert).</summary>
public sealed class WelleSState
{
    public SortedSet<int> Saving { get; } = new();
    public SortedDictionary<int, int> Efficiency { get; } = new();
    public SortedDictionary<int, float> Pool { get; } = new();
    public static WelleSState Of(Universe u) => u.WelleS ??= new WelleSState();
    internal bool Empty => Saving.Count == 0 && Efficiency.Count == 0 && Pool.Count == 0;
}

/// <summary>
/// Welle S (S3–S5): Kostenfaktoren des Regierungsunterhalts einer Spieler-Station — Mengenrabatt, Polizeiwache neben eigener Behörde, Sparbetrieb,
/// Effizienzausbau. Rein (liest nur); alle Faktoren sind exakt 1, solange die Regeln aus sind (bitgleich).
/// </summary>
public static class GovernmentCosts
{
    /// <summary>Behörde im Sinn des Mengenrabatts: Regierungsstation ohne Hauptquartier.</summary>
    public static bool IsAuthority(StationType t) => t.Government != GovernmentKind.None && t.Government != GovernmentKind.Headquarters;

    /// <summary>S3: Rang der Behörde unter den fertigen Spieler-Behörden (Id-Reihenfolge, 0 = die erste).</summary>
    public static int AuthorityRank(Universe u, Station st)
    {
        int n = 0;
        foreach (var o in u.Stations.Values)
            if (o.Id.Value < st.Id.Value && !o.IsBuildSite && o.Owner == u.PlayerActor && u.StationTypes.TryGetValue(o.TypeKey, out var ot) && IsAuthority(ot)) n++;
        return n;
    }

    public static float VolumeFactor(Universe u, Station st, StationType t)
    {
        float per = u.Rules.GovernmentDiscountPerExtra;
        if (per <= 0f || !IsAuthority(t)) return 1f;
        return 1f - MathF.Min(MathF.Max(0f, u.Rules.GovernmentDiscountMax), per * AuthorityRank(u, st));
    }

    /// <summary>S3: gibt es im Sektor ein eigenes Hauptquartier oder eine eigene Sektorbehörde (fertig, in Betrieb)?</summary>
    public static bool HasOwnAuthority(Universe u, Station except)
    {
        foreach (var o in u.Stations.Values)
            if (o.Id != except.Id && o.Sector == except.Sector && !o.IsBuildSite && o.Owner == u.PlayerActor && !o.Dormant && !o.Unpaid
                && u.StationTypes.TryGetValue(o.TypeKey, out var ot) && (ot.Government == GovernmentKind.Headquarters || ot.Government == GovernmentKind.SectorHq)) return true;
        return false;
    }

    public static float PairFactor(Universe u, Station st, StationType t)
    {
        float f = u.Rules.PolicePairedFactor;
        if (f >= 1f || t.Key != u.Rules.PlayerPoliceType) return 1f;
        return HasOwnAuthority(u, st) ? MathF.Max(0f, f) : 1f;
    }

    public static bool IsSaving(Universe u, Station st) => u.Rules.GovernmentSaving && u.WelleS is { Saving.Count: > 0 } s && s.Saving.Contains(st.Id.Value);

    public static float SavingFactor(Universe u, Station st) => IsSaving(u, st) ? MathF.Max(0f, u.Rules.SavingUpkeepFactor) : 1f;

    public static int EfficiencyLevel(Universe u, StationId id) => u.WelleS is { Efficiency.Count: > 0 } s && s.Efficiency.TryGetValue(id.Value, out var l) ? l : 0;

    public static float EfficiencyFactor(Universe u, Station st)
    {
        if (u.Rules.EfficiencyCosts.Count == 0) return 1f;
        int lv = Math.Min(EfficiencyLevel(u, st.Id), u.Rules.EfficiencyCosts.Count);
        return lv <= 0 ? 1f : MathF.Max(0f, 1f - lv * u.Rules.EfficiencyUpkeepCut);
    }

    /// <summary>S6 (Nutzerentscheidung): Unterhaltsfaktor des eigenen Hauptquartiers (<see cref="EconomyRules.PlayerHqUpkeepFactor"/>, 1 = alt); andere Stationen 1.</summary>
    public static float HqFactor(Universe u, StationType t) =>
        t.Government == GovernmentKind.Headquarters ? MathF.Max(0f, u.Rules.PlayerHqUpkeepFactor) : 1f;

    /// <summary>Gesamtfaktor auf den Unterhalt einer Spieler-Regierungsstation (1 = unverändert).</summary>
    public static float Factor(Universe u, Station st, StationType t) =>
        VolumeFactor(u, st, t) * PairFactor(u, st, t) * HqFactor(u, t) * SavingFactor(u, st) * EfficiencyFactor(u, st);

    /// <summary>Kurze Aufschlüsselung für die Anzeige („Mengenrabatt −25 %, Sparbetrieb −50 %, Effizienz 2 −40 %“); leer ohne Wirkung.</summary>
    public static string Breakdown(Universe u, Station st, StationType t)
    {
        var parts = new List<string>();
        float v = VolumeFactor(u, st, t); if (v < 1f) parts.Add($"Mengenrabatt −{(1f - v) * 100f:0} %");
        float h = HqFactor(u, t); if (h < 1f) parts.Add($"Hauptquartier −{(1f - h) * 100f:0} %");
        float p = PairFactor(u, st, t); if (p < 1f) parts.Add($"neben eigener Behörde −{(1f - p) * 100f:0} %");
        if (IsSaving(u, st)) parts.Add($"Sparbetrieb −{(1f - SavingFactor(u, st)) * 100f:0} %");
        int lv = EfficiencyLevel(u, st.Id); if (lv > 0 && u.Rules.EfficiencyCosts.Count > 0) parts.Add($"Effizienz {lv} −{(1f - EfficiencyFactor(u, st)) * 100f:0} %");
        return string.Join(", ", parts);
    }

    /// <summary>Verwaiste Einträge (Station weg) aufräumen.</summary>
    public static void Prune(Universe u)
    {
        if (u.WelleS is not { } s) return;
        foreach (var k in s.Saving.ToList()) if (!u.Stations.ContainsKey(new StationId(k))) s.Saving.Remove(k);
        foreach (var k in s.Efficiency.Keys.ToList()) if (!u.Stations.ContainsKey(new StationId(k))) s.Efficiency.Remove(k);
    }
}

/// <summary>S2: zweckgebundener Steuertopf je Spielersektor. Sektorsteuern fließen wie bisher in die Kasse und füllen zugleich den Topf; der Unterhalt der Behörden desselben Sektors zahlt zuerst aus ihm.</summary>
public static class SectorTaxPool
{
    public static bool Active(Universe u) => u.Rules.SectorTaxPaysAuthorities;

    public static float Of(Universe u, SectorId sector) => u.WelleS is { Pool.Count: > 0 } s && s.Pool.TryGetValue(sector.Value, out var v) ? v : 0f;

    public static void Add(Universe u, SectorId sector, float amount)
    {
        if (!Active(u) || amount <= 0f) return;
        var p = WelleSState.Of(u).Pool;
        p[sector.Value] = p.GetValueOrDefault(sector.Value) + amount;
    }

    /// <summary>Unterhalt je Tick aller nicht ruhenden Regierungsstationen des Spielers in diesem Sektor.</summary>
    public static float SectorUpkeepPerTick(Universe u, SectorId sector)
    {
        float sum = 0f;
        if (!u.Sectors.TryGetValue(sector, out var sec)) return 0f;
        foreach (var id in sec.Stations)
            if (u.Stations.TryGetValue(id, out var st) && !st.IsBuildSite && !st.Dormant && u.StationTypes.TryGetValue(st.TypeKey, out var t) && PlayerUpkeep.IsPlayerGovernment(u, st, t))
                sum += PlayerUpkeep.GovernmentPerTick(u, st, t);
        return sum;
    }

    /// <summary>Wie viel dieser Kosten der Topf des Stationssektors deckt (höchstens Topf, höchstens die verfügbare Kasse); kappt den Topf auf <see cref="EconomyRules.SectorTaxPoolDays"/> Tage Unterhalt.</summary>
    public static float Cover(Universe u, Station st, float cost, float treasury)
    {
        if (!Active(u) || u.WelleS is not { Pool.Count: > 0 } s || !s.Pool.TryGetValue(st.Sector.Value, out var pool) || pool <= 0f) return 0f;
        float cap = SectorUpkeepPerTick(u, st.Sector) * MathF.Max(1, u.Rules.DayTicks) * MathF.Max(0f, u.Rules.SectorTaxPoolDays);
        if (pool > cap) { pool = cap; s.Pool[st.Sector.Value] = pool; }
        return MathF.Max(0f, MathF.Min(MathF.Min(pool, cost), treasury));
    }

    public static void Take(Universe u, SectorId sector, float amount)
    {
        if (u.WelleS is not { } s || !s.Pool.TryGetValue(sector.Value, out var p)) return;
        s.Pool[sector.Value] = MathF.Max(0f, p - amount);
    }
}

/// <summary>S4: Sparbetrieb ein-/ausschalten (halber Unterhalt, geringere Wirkung, Zoll ruht, wenn alle Spielerbehörden des Sektors sparen).</summary>
public static class GovernmentSaving
{
    public static bool Active(Universe u) => u.Rules.GovernmentSaving && u.PlayerActor.Value != 0;

    public static string? Issue(Universe u, StationId id, bool on)
    {
        if (!Active(u)) return "Sparbetrieb ist abgeschaltet.";
        if (!u.Stations.TryGetValue(id, out var st) || st.IsBuildSite || st.Owner != u.PlayerActor
            || !u.StationTypes.TryGetValue(st.TypeKey, out var t) || t.Government == GovernmentKind.None) return "Keine eigene Behörde.";
        bool now = GovernmentCosts.IsSaving(u, st);
        if (on && now) return "Läuft schon im Sparbetrieb.";
        if (!on && !now) return "Läuft schon normal.";
        if (on && st.Dormant) return "Ruht (kein Unterhalt).";
        return null;
    }

    public static void Set(Universe u, StationId id, bool on)
    {
        var st = u.Stations[id];
        var s = WelleSState.Of(u);
        if (on) s.Saving.Add(id.Value); else s.Saving.Remove(id.Value);
        Reevaluate(u, st.Sector);
    }

    static void Reevaluate(Universe u, SectorId sector)
    {
        if (!u.Sectors.TryGetValue(sector, out var sec)) return;
        if (SectorControl.Update(u, sec)) u.TouchAccess();
        if (sec.Owner == u.PlayerFaction && sec.Access.EntryLevel > SectorControl.MaxLevel(u, sec)) FactionPolicySystem.SetLevel(u, sec, SectorControl.MaxLevel(u, sec));
    }

    /// <summary>Zoll ruht: ein Spielersektor, dessen Spieler-Regierungsstationen (mindestens eine) alle im Sparbetrieb sind, setzt keine Sperre durch.</summary>
    public static bool CustomsRest(Universe u, Sector sector)
    {
        if (!u.Rules.GovernmentSaving || u.WelleS is not { Saving.Count: > 0 } s || u.PlayerFaction is not { } me || sector.Owner != me) return false;
        bool any = false;
        foreach (var id in sector.Stations)
            if (u.Stations.TryGetValue(id, out var st) && !st.IsBuildSite && st.Owner == u.PlayerActor && !st.Dormant
                && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government != GovernmentKind.None)
            {
                if (!s.Saving.Contains(id.Value)) return false;
                any = true;
            }
        return any;
    }

    /// <summary>Wirkungsfaktor (Einfluss, Grundschutz) einer Station: 1, im Sparbetrieb der Regelwert.</summary>
    public static float Influence(Universe u, Station st) => GovernmentCosts.IsSaving(u, st) ? MathF.Max(0f, u.Rules.SavingInfluenceFactor) : 1f;
    public static float Security(Universe u, Station st) => GovernmentCosts.IsSaving(u, st) ? MathF.Max(0f, u.Rules.SavingSecurityFactor) : 1f;
}

/// <summary>S5: Ausbaulinie „Effizienz“ für Spieler-Regierungsstationen (−Unterhalt je Stufe, Senke aus der Spielerkasse).</summary>
public static class GovernmentEfficiency
{
    public static int MaxLevel(Universe u) => u.Rules.EfficiencyCosts.Count;

    public static float Cost(Universe u, Station st)
    {
        int lv = GovernmentCosts.EfficiencyLevel(u, st.Id);
        if (lv >= MaxLevel(u) || !u.StationTypes.TryGetValue(st.TypeKey, out var t)) return 0f;
        return t.BuildCost * u.Rules.StationBuildCostFactor * MathF.Max(0f, u.Rules.EfficiencyCosts[lv]);
    }

    public static string? Issue(Universe u, StationId id)
    {
        if (MaxLevel(u) == 0) return "Effizienzausbau ist abgeschaltet.";
        if (!u.Stations.TryGetValue(id, out var st) || st.IsBuildSite || st.Owner != u.PlayerActor
            || !u.StationTypes.TryGetValue(st.TypeKey, out var t) || t.Government == GovernmentKind.None) return "Keine eigene Behörde.";
        int lv = GovernmentCosts.EfficiencyLevel(u, id);
        if (lv >= MaxLevel(u)) return $"Höchste Effizienzstufe ({lv}) erreicht.";
        float cost = Cost(u, st);
        if (u.PlayerWallet.Credits < cost) return $"Effizienzstufe {lv + 1} kostet {cost:0} Cr.";
        return null;
    }

    public static string Preview(Universe u, Station st)
    {
        int next = GovernmentCosts.EfficiencyLevel(u, st.Id) + 1;
        float perDay = u.StationTypes.TryGetValue(st.TypeKey, out var t) ? PlayerUpkeep.GovernmentPerTick(u, st, t) * u.Rules.DayTicks : 0f;
        float save = perDay * u.Rules.EfficiencyUpkeepCut / MathF.Max(0.01f, GovernmentCosts.EfficiencyFactor(u, st));
        return $"Effizienzstufe {next} ({Cost(u, st):0} Cr): −{u.Rules.EfficiencyUpkeepCut * 100f:0} % Unterhalt (≈ {save:0} Cr/Tag gespart).";
    }

    public static string Upgrade(Universe u, StationId id)
    {
        var st = u.Stations[id];
        float cost = Cost(u, st);
        int lv = GovernmentCosts.EfficiencyLevel(u, id) + 1;
        WelleSState.Of(u).Efficiency[id.Value] = lv;
        u.PlayerWallet.Credits -= cost;
        string msg = $"{st.Name}: Effizienzstufe {lv} ({cost:0} Cr), Unterhalt ×{GovernmentCosts.EfficiencyFactor(u, st):0.##}.";
        u.Events.Publish(new GovernmentEfficiencyBuilt(id, lv, cost, msg));
        return msg;
    }
}

/// <summary>Welle S (S5): Effizienzstufe einer Spieler-Regierungsstation gebaut.</summary>
public sealed record GovernmentEfficiencyBuilt(StationId Station, int Level, float Cost, string Message) : SimEvent;

/// <summary>Welle S: Speichern/Laden/Hash (additiv, v17 bleibt).</summary>
public sealed class WelleSSave
{
    public List<int>? Saving { get; set; }
    public List<int[]>? Efficiency { get; set; }
    public List<float[]>? Pool { get; set; }
}

public static class WelleSCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleS is not { } c || c.Empty) return;
        s.WelleS = new WelleSSave
        {
            Saving = c.Saving.Count > 0 ? c.Saving.ToList() : null,
            Efficiency = c.Efficiency.Count > 0 ? c.Efficiency.Select(kv => new[] { kv.Key, kv.Value }).ToList() : null,
            Pool = c.Pool.Count > 0 ? c.Pool.Select(kv => new[] { (float)kv.Key, kv.Value }).ToList() : null,
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleS is not { } w) return;
        var c = new WelleSState();
        if (w.Saving is not null) foreach (var k in w.Saving) c.Saving.Add(k);
        if (w.Efficiency is not null) foreach (var x in w.Efficiency) if (x.Length >= 2) c.Efficiency[x[0]] = x[1];
        if (w.Pool is not null) foreach (var x in w.Pool) if (x.Length >= 2) c.Pool[(int)x[0]] = x[1];
        u.WelleS = c;
    }

    public static void Mix(Universe u, Action<ulong> mix)
    {
        if (u.WelleS is not { } c || c.Empty) return;
        mix(0x1F71u);
        foreach (var k in c.Saving) mix((ulong)k + 0x1F72u);
        foreach (var (k, v) in c.Efficiency) { mix((ulong)k + 0x1F73u); mix((ulong)v); }
        foreach (var (k, v) in c.Pool) { mix((ulong)k + 0x1F74u); mix(BitConverter.SingleToUInt32Bits(v)); }
    }
}
