using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>Ergebnis der Ausrüstungsabwandlung: neuer Fit, Gesamtbedarf an der Werft (null = ohne Material) und Zahl getauschter Slots.</summary>
public sealed record VariantOutcome(List<string?> Fit, IReadOnlyList<MaterialNeed>? Materials, int Swapped);

/// <summary>
/// Abweichende Ausrüstung neuer KI-Schiffe (<see cref="EconomyRules.ShipVariants"/>). Ein Wurf über <see cref="Universe.Rng"/> entscheidet mit
/// <see cref="EconomyRules.ShipVariantChance"/>, ob das Schiff abweicht; dann werden 1..<see cref="EconomyRules.ShipVariantMaxSlots"/> Slots, die noch das
/// Standardmodul tragen (also nicht von der Güteklasse verbessert), gegen ein <b>Ersatzmodul</b> getauscht. Ersatz: gleiche Slotart und Modulgröße, Stufe höchstens
/// <see cref="EconomyRules.ShipVariantTierSpan"/> daneben, gleiche Fähigkeiten und Werteart (Waffe: Rakete/Nichtrakete und Munitionsart; Antrieb: gleiche
/// Treibstoffe), Fraktion hat es erforscht. Das Ergebnis muss <see cref="FitRules.Check"/> bestehen (Energiebilanz), alle Fähigkeiten und mindestens die
/// Fracht des Standardfits behalten (Händler behält Fracht, Schürfer sein Werkzeug, Kampfschiff seine Waffen) und ggf. die Annahme des Käufers (Kapazitätsgrenze).
/// An der Werft verbraucht der Tausch die Modulware: das ersetzte Standardmodul wird nicht verbraucht (nur wenn der Kauf es überhaupt bezahlt) und das Ersatzmodul
/// kommt aus dem Werftlager — fehlt es, bleibt der Slot beim Standard. Reine Bausatz-Käufe (Modul nicht im Bedarf) tauschen nichts.
/// </summary>
public static class ShipVariants
{
    /// <summary>Slotarten, deren Module getauscht werden dürfen (Fracht, Hilfssysteme, Sprung/Tarnung bleiben).</summary>
    static readonly HashSet<string> Swappable = new() { "reactor", "engine", "weapon", "shield", "armor", "storage", "tool" };

    public static bool Enabled(Universe u) => u.Rules.ShipVariants && u.Rules.ShipVariantChance > 0f && u.Rules.ShipVariantMaxSlots > 0;

    static bool Missile(Module m) => m.Stat("missileSpeed") > 0f;

    /// <summary>Darf <paramref name="alt"/> statt <paramref name="baseMod"/> in diesen Slot (ohne Fit-Prüfung)? Rein.</summary>
    public static bool Compatible(Module baseMod, Module alt, ClassSlot slot, int tierSpan)
    {
        if (alt.Key == baseMod.Key || alt.Slot != baseMod.Slot || !Swappable.Contains(alt.Slot) || alt.Size != baseMod.Size) return false;
        if (FitRules.SlotIssue(alt, slot, 0) is not null) return false;
        if (Math.Abs(alt.Tier - baseMod.Tier) > tierSpan) return false;
        if (alt.Cost.Count == 0) return false;   // nur gebaute Module (Modulware)
        if (alt.Grants.Count != baseMod.Grants.Count || alt.Grants.Except(baseMod.Grants).Any()) return false;
        if (alt.IsWeapon != baseMod.IsWeapon) return false;
        if (baseMod.IsWeapon)
            return Missile(alt) == Missile(baseMod) && (alt.Stat("ammoCapacity") > 0f) == (baseMod.Stat("ammoCapacity") > 0f);
        if (alt.Stats.Count != baseMod.Stats.Count || alt.Stats.Keys.Except(baseMod.Stats.Keys).Any()) return false;
        if (baseMod.FuelTypes.Count > 0 || alt.FuelTypes.Count > 0)
            return alt.FuelTypes.Select(f => f.Good.Value).OrderBy(x => x).SequenceEqual(baseMod.FuelTypes.Select(f => f.Good.Value).OrderBy(x => x));
        return true;
    }

    /// <summary>Alle Ersatzmodule für dieses Standardmodul (nach Modulschlüssel sortiert, ohne Fit- und Lagerprüfung).</summary>
    public static List<Module> Alternatives(Universe u, Module baseMod, ClassSlot slot) =>
        u.Modules.Values.Where(m => Compatible(baseMod, m, slot, u.Rules.ShipVariantTierSpan)).OrderBy(m => m.Key, StringComparer.Ordinal).ToList();

    static ShipStats StatsOf(Universe u, ShipClass cls, IReadOnlyList<string?> fit) =>
        ShipStats.Compute(cls, fit.Select(k => k is not null && u.Modules.TryGetValue(k, out var m) ? m : null).ToList());

    /// <summary>
    /// Würfelt und wendet die Abwandlung an. <paramref name="baseFit"/> ist der Werksfit des Modells (nur dort noch unveränderte Slots dürfen abweichen),
    /// <paramref name="fit"/> der aktuelle (ggf. schon durch die Güteklasse verbesserte) Fit, <paramref name="yard"/> null = ohne Material, <paramref name="needs"/> der
    /// bisherige Gesamtbedarf. Regel aus: kein Wurf, Ergebnis = Eingabe.
    /// </summary>
    public static VariantOutcome Apply(Universe u, ShipClass cls, IReadOnlyList<ClassSlot> slots, IReadOnlyList<string?> baseFit, IReadOnlyList<string?> fit,
        Station? yard, IReadOnlyList<MaterialNeed>? needs, Func<List<ClassSlot>, List<string?>, bool>? accept = null)
    {
        var none = new VariantOutcome(new List<string?>(fit), needs, 0);
        if (!Enabled(u)) return none;
        if (u.Rng.NextDouble() >= u.Rules.ShipVariantChance) return none;
        int wanted = 1 + u.Rng.NextInt(u.Rules.ShipVariantMaxSlots);

        var cur = new List<string?>(fit);
        var baseStats = StatsOf(u, cls, fit);
        var need = new Dictionary<GoodId, float>();
        if (needs is not null) foreach (var n in needs) need[n.Good] = need.GetValueOrDefault(n.Good) + n.Units;
        var tech = yard is null ? null : Research.TechOf(u, yard);
        var done = new HashSet<int>();
        int swapped = 0;
        for (int round = 0; round < wanted; round++)
        {
            // Slots mit unverändertem Standardmodul und mindestens einem verwendbaren Ersatz (fester Aufbau, Reihenfolge nach Slotindex)
            var options = new List<(int Slot, List<Module> Alts)>();
            for (int i = 0; i < cur.Count && i < slots.Count; i++)
            {
                if (done.Contains(i) || cur[i] is not { } key || i >= baseFit.Count || baseFit[i] != key || !u.Modules.TryGetValue(key, out var bm)) continue;
                var alts = new List<Module>();
                foreach (var alt in Alternatives(u, bm, slots[i]))
                {
                    if (!Research.IsUnlocked(u, tech, UnlockKind.Module, alt.Key) || u.FindGood(alt.Key) is not { } ag) continue;
                    if (yard is not null)
                    {
                        // das Standardmodul muss der Kauf bezahlt haben (sonst wäre das Ersatzmodul eine Extra-Entnahme) und das Ersatzmodul im Lager liegen
                        if (u.FindGood(key) is not { } bg || need.GetValueOrDefault(bg.Id) < 1f) continue;
                        float have = yard.Market.TryGetValue(ag.Id, out var e) ? MathF.Floor(e.Amount) : 0f;
                        if (have < need.GetValueOrDefault(ag.Id) + 1f) continue;
                    }
                    var trial = new List<string?>(cur) { [i] = alt.Key };
                    if (FitRules.Check(u.SlotTypes, u.Modules, cls, slots, trial) is not null) continue;
                    var st = StatsOf(u, cls, trial);
                    if ((st.Capabilities & baseStats.Capabilities) != baseStats.Capabilities || st.Cargo + 0.001f < baseStats.Cargo || st.Speed <= 0f) continue;
                    if (accept is not null && !accept(slots.Select(s => new ClassSlot { Type = s.Type, Size = s.Size, Facing = s.Facing, Arc = s.Arc }).ToList(), trial)) continue;
                    alts.Add(alt);
                }
                if (alts.Count > 0) options.Add((i, alts));
            }
            if (options.Count == 0) break;
            var (slot, list) = options[u.Rng.NextInt(options.Count)];
            var pick = list[u.Rng.NextInt(list.Count)];
            if (yard is not null)
            {
                need[u.FindGood(cur[slot]!)!.Id] -= 1f;
                var pg = u.FindGood(pick.Key)!.Id;
                need[pg] = need.GetValueOrDefault(pg) + 1f;
            }
            cur[slot] = pick.Key;
            done.Add(slot);
            swapped++;
        }
        if (swapped == 0) return none;
        IReadOnlyList<MaterialNeed>? outNeeds = yard is null && needs is null ? null
            : need.Where(kv => kv.Value > 0f).OrderBy(kv => kv.Key.Value).Select(kv => new MaterialNeed(kv.Key, kv.Value)).ToList();
        return new VariantOutcome(cur, outNeeds, swapped);
    }

    /// <summary>Kauf an einer Werft ohne Gütewurf (Polizei, Marine, Schmuggler, Baukolonne): Fit und Gesamtbedarf nach der Abwandlung (Regel aus = Eingabe).</summary>
    public static VariantOutcome ForPurchase(Universe u, ShipClass cls, IReadOnlyList<string?> baseFit, Station yard, IReadOnlyList<MaterialNeed> needs) =>
        Apply(u, cls, cls.Slots, baseFit, baseFit, yard, needs);

    /// <summary>Neues KI-Schiff ohne Warenverbrauch (Gründerflotte, Banditenflotte, Bordjäger, Herrenlose, Wiederherstellung): der Fit nach der Abwandlung (Regel aus = Werksfit).</summary>
    public static List<string?> ForSpawn(Universe u, ShipClass cls, IReadOnlyList<string?> baseFit) =>
        Apply(u, cls, cls.Slots, baseFit, baseFit, null, null).Fit;

    /// <summary>Abweichungen des Schiffs vom Werksfit seines Modells: (Slot, Standardmodul, eingebautes Modul), nur geänderte Slots. Rein; leer ohne Modell.</summary>
    public static List<(int Slot, string Standard, string Fitted)> Differences(Universe u, Ship ship)
    {
        var list = new List<(int, string, string)>();
        if (!ship.HasModel || !u.ShipModels.TryGetValue(ship.ModelKey, out var model)) return list;
        for (int i = 0; i < ship.Fit.Count && i < model.Fit.Count; i++)
            if (ship.Fit[i] is { } f && model.Fit[i] is { } b && f != b && !(ship.Quality != ShipQuality.Standard && u.Modules.TryGetValue(b, out var bm) && bm.UpgradeTo == f)) list.Add((i, b, f));   // bei verbesserter Güteklasse zählt das Upgrade-Ziel als Verbesserung, nicht als Abweichung
        return list;
    }

    /// <summary>Kurzform für die Scanliste („umgerüstet: Impulslaser Mk2, Ionenantrieb“); null = Werksausstattung oder eigenes Schiff. Rein.</summary>
    public static string? ShortText(Universe u, Ship ship)
    {
        if (ship.Owner == u.PlayerActor) return null;
        var d = Differences(u, ship);
        if (d.Count == 0) return null;
        string N(string k) => u.Modules.TryGetValue(k, out var m) && m.Name.Length > 0 ? m.Name : k;
        return "umgerüstet: " + string.Join(", ", d.Select(x => N(x.Fitted)));
    }

    /// <summary>Anzeigetext der Abweichungen („Abweichend: Impulslaser Mk2 statt Impulslaser“); null = Werksausstattung. Rein.</summary>
    public static string? Describe(Universe u, Ship ship)
    {
        var d = Differences(u, ship);
        if (d.Count == 0) return null;
        string N(string k) => u.Modules.TryGetValue(k, out var m) && m.Name.Length > 0 ? m.Name : k;
        return "Abweichend: " + string.Join(", ", d.Select(x => $"{N(x.Fitted)} statt {N(x.Standard)}"));
    }
}
