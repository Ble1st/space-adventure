using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Abweichende Ausrüstung neuer KI-Schiffe (docs/SCHIFFE.md „Abweichende Ausrüstung der KI“): gültige Fits, erfüllbare Rolle, Determinismus,
/// Warenverbrauch an der Werft, Schalter aus = bitgleiche Welt.
/// </summary>
public class AbweichendeAusruestungTests
{
    readonly ITestOutputHelper _out;
    public AbweichendeAusruestungTests(ITestOutputHelper output) => _out = output;

    /// <summary>Regel zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertShipVariants(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.ShipVariants = false;
    }

    /// <summary>Standardwelt ohne abweichende KI-Ausrüstung (Tests, die auf die Werksfits der Gründerflotte und die Zufallsfolge der Standardwelt kalibriert sind).</summary>
    internal static Universe DefaultWithoutVariants(ulong? seed = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.ShipVariants = false;
        return WorldBuilder.Build(def, seed);
    }

    static WorldDef Def(bool on, float chance = 0.3f)
    {
        var def = TestWorlds.Def();
        def.Rules!.ShipVariants = on;
        def.Rules.ShipVariantChance = chance;
        return def;
    }

    static ShipStats Stats(Universe u, ShipClass cls, IEnumerable<string?> fit) =>
        ShipStats.Compute(cls, fit.Select(k => k is not null && u.Modules.TryGetValue(k, out var m) ? m : null).ToList());

    /// <summary>Gemeinsame Prüfung: Fit gültig, Fähigkeiten und Fracht des Werksfits erhalten, nur erlaubte Slots, Stufe nahe, gleiche Slotart.</summary>
    static void AssertValidVariant(Universe u, ShipModel model, IReadOnlyList<ClassSlot> slots, IReadOnlyList<string?> fit)
    {
        var cls = u.ShipClasses[model.ClassKey];
        Assert.Equal(model.Fit.Count, fit.Count);
        Assert.Null(FitRules.Check(u.SlotTypes, u.Modules, cls, slots, fit));
        var b = Stats(u, cls, model.Fit);
        var s = Stats(u, cls, fit);
        Assert.Equal(b.Capabilities, s.Capabilities & b.Capabilities);   // Rolle bleibt erfüllbar: keine Fähigkeit geht verloren
        Assert.True(s.Cargo + 0.001f >= b.Cargo, $"{model.Key}: Fracht {s.Cargo} < {b.Cargo}");
        Assert.True(s.Speed > 0f);
        for (int i = 0; i < fit.Count; i++)
        {
            if (fit[i] == model.Fit[i]) continue;
            var a = u.Modules[fit[i]!]; var o = u.Modules[model.Fit[i]!];
            Assert.Equal(o.Slot, a.Slot);
            Assert.Equal(o.Size, a.Size);
            Assert.True(Math.Abs(a.Tier - o.Tier) <= u.Rules.ShipVariantTierSpan, $"{model.Key}: Stufe {o.Key}→{a.Key}");
            Assert.True(a.Key != o.Key);
            if (o.IsWeapon) Assert.True(a.IsWeapon);
        }
    }

    [Fact]
    public void Abwandlung_AllerModelle_IstGueltigUndErhaeltDieRolle()
    {
        var u = WorldBuilder.Build(Def(true, 1f), 7, null);
        u.Rules.ShipVariantMaxSlots = 3;
        int varied = 0, total = 0;
        var kinds = new HashSet<string>();
        foreach (var model in u.ShipModels.Values.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            var cls = u.ShipClasses[model.ClassKey];
            for (int i = 0; i < 120; i++)
            {
                var v = ShipVariants.Apply(u, cls, cls.Slots, model.Fit, model.Fit, null, null);
                total++;
                AssertValidVariant(u, model, cls.Slots, v.Fit);
                if (v.Swapped > 0) { varied++; for (int k = 0; k < v.Fit.Count; k++) if (v.Fit[k] != model.Fit[k]) kinds.Add(cls.Slots[k].Type); }
                else Assert.Equal(model.Fit, v.Fit);
            }
        }
        _out.WriteLine($"{varied}/{total} abgewandelt; Slotarten: {string.Join(",", kinds.OrderBy(x => x))}");
        Assert.True(varied > total / 4, "mit Chance 1 weicht ein großer Teil ab");
        Assert.Contains("weapon", kinds);
        Assert.Contains("engine", kinds);
        Assert.Contains("reactor", kinds);
        Assert.DoesNotContain("cargo", kinds);
        Assert.DoesNotContain("utility", kinds);
    }

    [Fact]
    public void Abwandlung_BehaeltBeiSchuerfernWerkzeugUndBeiKampfschiffenWaffen()
    {
        var u = WorldBuilder.Build(Def(true, 1f), 3, null);
        foreach (var model in u.ShipModels.Values.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            var cls = u.ShipClasses[model.ClassKey];
            var b = Stats(u, cls, model.Fit);
            for (int i = 0; i < 80; i++)
            {
                var v = ShipVariants.Apply(u, cls, cls.Slots, model.Fit, model.Fit, null, null);
                var s = Stats(u, cls, v.Fit);
                if ((b.Capabilities & Capability.Mining) != 0) Assert.True((s.Capabilities & Capability.Mining) != 0, model.Key);
                if ((b.Capabilities & Capability.Combat) != 0) Assert.True((s.Capabilities & Capability.Combat) != 0, model.Key);
                if ((b.Capabilities & Capability.Cargo) != 0) Assert.True(s.Cargo >= b.Cargo - 0.001f, model.Key);
                Assert.Equal(model.Fit.Count(k => k is not null && u.Modules[k].IsWeapon), v.Fit.Count(k => k is not null && u.Modules[k].IsWeapon));
            }
        }
    }

    [Fact]
    public void Gruenderflotte_ManycSeeds_AlleFitsGueltig()
    {
        int varied = 0, ships = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var u = WorldBuilder.Build(Def(true, 0.5f), seed, null);
            foreach (var s in u.Ships.Values.OrderBy(x => x.Id.Value))
            {
                if (!s.HasModel || s.IsPlayer) continue;
                ships++;
                var model = u.ShipModels[s.ModelKey];
                var cls = u.ShipClasses[model.ClassKey];
                Assert.Null(FitRules.Check(u.SlotTypes, u.Modules, cls, s.Slots, s.Fit));
                if (ShipVariants.Differences(u, s).Count > 0) varied++;
                // Werte folgen dem echten Fit (Anzeige/Kampf lesen Ship.Stats, nie das Modell)
                Assert.Equal(Stats(u, cls, s.Fit).Speed, s.Stats.Speed);
            }
        }
        _out.WriteLine($"{varied}/{ships} Gründerschiffe abweichend");
        Assert.True(varied > 20);
    }

    [Fact]
    public void Spielerschiff_BleibtUnveraendert()
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var u = WorldBuilder.Build(Def(true, 1f), seed, null);
            var p = u.Ships[u.PlayerShip];
            Assert.Empty(ShipVariants.Differences(u, p));
        }
    }

    [Fact]
    public void SchalterAus_UndChanceNull_SindBitgleich()
    {
        var off = WorldBuilder.Build(Def(false), 5, null);
        var zero = WorldBuilder.Build(Def(true, 0f), 5, null);
        Assert.Equal(UniverseHash.Compute(off), UniverseHash.Compute(zero));
        new SimulationRunner().Run(off, 1500);
        new SimulationRunner().Run(zero, 1500);
        Assert.Equal(UniverseHash.Compute(off), UniverseHash.Compute(zero));
        foreach (var s in off.Ships.Values) Assert.Empty(ShipVariants.Differences(off, s));
    }

    [Fact]
    public void Determinismus_UndSpeichernLadenFortsetzen_Bitgleich()
    {
        var a = WorldBuilder.Build(Def(true, 0.6f), 9, null);
        var b = WorldBuilder.Build(Def(true, 0.6f), 9, null);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(b));
        new SimulationRunner().Run(a, 2500);
        new SimulationRunner().Run(b, 2500);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(b));
        var json = SaveGameJson.Write(a, DateTimeOffset.UnixEpoch);
        var (c, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(c));
        new SimulationRunner().Run(a, 1500);
        new SimulationRunner().Run(c, 1500);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(c));
        Assert.True(a.Ships.Values.Any(s => ShipVariants.Differences(a, s).Count > 0));
    }

    [Fact]
    public void Werftkauf_VerbrauchtDieTauschmoduleAlsWare()
    {
        var def = Def(true, 1f);
        def.Rules!.QualityChances = new List<float> { 1f, 0f, 0f, 0f };   // nur Standard: der Gütewurf verändert nichts
        var u = WorldBuilder.Build(def, 4, null);
        var yard = u.StationsById().First(s => !s.IsBuildSite);
        int swapped = 0;
        foreach (var model in u.ShipModels.Values.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            var cls = u.ShipClasses[model.ClassKey];
            var needs = ShipPurchase.Materials(u, cls, model.Fit)!;
            for (int i = 0; i < 25; i++)
            {
                // Lager voll: Bausatz und alle Modulwaren
                foreach (var g in u.Goods.Values)
                {
                    if (!yard.Market.TryGetValue(g.Id, out var e)) yard.Market[g.Id] = e = new StockEntry { Amount = 0f, Target = 0f, Price = g.BasePrice };
                    e.Amount = 40f;
                }
                var q = ShipQualityRoll.Roll(u, cls, cls.Slots, model.Fit, yard, needs, null, variants: true);
                var after = q.Materials!;
                Assert.Empty(ShipPurchase.Missing(yard, after));
                // Warenbilanz: gleiche Stückzahl (je Tausch −1 Standardmodul, +1 Ersatzmodul), Bedarf = Bausatz + Module des tatsächlichen Fits
                Assert.Equal(needs.Sum(n => n.Units), after.Sum(n => n.Units), 3);
                var expect = ShipPurchase.Materials(u, cls, q.Fit)!;
                Assert.Equal(expect.OrderBy(n => n.Good.Value).Select(n => (n.Good, n.Units)), after.OrderBy(n => n.Good.Value).Select(n => (n.Good, n.Units)));
                if (q.Fit.Where((k, ix) => k != model.Fit[ix]).Any()) { swapped++; AssertValidVariant(u, model, q.Slots, q.Fit); }
            }
        }
        _out.WriteLine($"{swapped} Werftkäufe mit Tausch geprüft");
        Assert.True(swapped > 50);
    }

    [Fact]
    public void Werftkauf_OhneErsatzmodulImLager_BleibtStandard()
    {
        var u = WorldBuilder.Build(Def(true, 1f), 4, null);
        var yard = u.StationsById().First(s => !s.IsBuildSite);
        var model = u.ShipModels["corvette"];
        var cls = u.ShipClasses[model.ClassKey];
        var needs = ShipPurchase.Materials(u, cls, model.Fit)!;
        foreach (var g in u.Goods.Values)
        {
            if (!yard.Market.TryGetValue(g.Id, out var e)) yard.Market[g.Id] = e = new StockEntry { Amount = 0f, Target = 0f, Price = g.BasePrice };
            e.Amount = needs.Any(n => n.Good == g.Id) ? 40f : 0f;   // nur der Standardbedarf liegt im Lager
        }
        for (int i = 0; i < 30; i++)
        {
            var q = ShipQualityRoll.Roll(u, cls, cls.Slots, model.Fit, yard, needs, null, variants: true);
            Assert.Equal(model.Fit, q.Fit);
        }
    }

    [Fact]
    public void Laufzeit_NeueKIschiffe_HabenGueltigeFits_UndWerdenAbgewandelt()
    {
        var u = WorldBuilder.Build(Def(true, 0.5f), 11, null);
        new SimulationRunner().Run(u, 9000);
        int varied = 0, n = 0;
        foreach (var s in u.Ships.Values.OrderBy(x => x.Id.Value))
        {
            if (!s.HasModel || s.IsPlayer || s.IsDerelict) continue;
            var model = u.ShipModels[s.ModelKey];
            var cls = u.ShipClasses[model.ClassKey];
            Assert.Null(FitRules.Check(u.SlotTypes, u.Modules, cls, s.Slots, s.Fit));
            n++;
            if (ShipVariants.Differences(u, s).Count > 0) varied++;
        }
        _out.WriteLine($"{varied}/{n} KI-Schiffe nach 9000 Ticks mit abweichender Ausrüstung");
        Assert.True(varied > 0);
    }

    [Fact]
    public void Beschreibung_NenntDieEchtenModule()
    {
        var u = WorldBuilder.Build(Def(true, 1f), 3, null);
        var s = u.Ships.Values.OrderBy(x => x.Id.Value).First(x => !x.IsPlayer && x.HasModel && ShipVariants.Differences(u, x).Count > 0);
        var text = ShipVariants.Describe(u, s)!;
        var d = ShipVariants.Differences(u, s)[0];
        Assert.Contains(u.Modules[d.Fitted].Name, text);
        Assert.Contains(u.Modules[d.Standard].Name, text);
        Assert.Null(ShipVariants.Describe(u, u.Ships[u.PlayerShip]));
    }

    [Fact]
    public void StandardWelt_HatDenSchalterAn_RevertSchaltetAus()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.ShipVariants);
        RevertShipVariants(def);
        Assert.False(WorldBuilder.Build(def).Rules.ShipVariants);
    }
}
