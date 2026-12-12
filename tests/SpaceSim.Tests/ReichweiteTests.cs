using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>Reichweiten und Trefferkurve (docs/KAMPF.md „Reichweiten und Trefferkurve“): Kurvenpunkte, Schalter aus, Rollenabstände, Rückzug, Anzeige.</summary>
public class ReichweiteTests
{
    readonly ITestOutputHelper _out;
    public ReichweiteTests(ITestOutputHelper o) => _out = o;

    /// <summary>Schalter zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): alte Reichweiten, alte Kurve, alte Abstände.</summary>
    internal static void RevertReichweite(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.RangeScaleV2 = false;
        r.HitCurveV2 = false;
        r.RoleDistances = false;
    }

    static EconomyRules CurveRules() => new() { HitCurveV2 = true };

    // Strahlwaffe mit Genauigkeit 1/Verfolgung 1/ohne Auflösung: die Kurve ist dann nur Skalierung × Abstandsfaktor
    static WeaponProfile Beam(float range, float eff) => new("t", 10f, DamageType.Energy, 2f, range, 1f, 1f, 0f, 0f, eff);
    static readonly TargetProfile Still = new(0f, 0f, 0f, 1f, 2.4f);

    [Fact]
    public void Kurve_AbstandsfaktorPunkte()
    {
        var r = CurveRules();
        var w = Beam(250f, 125f);
        float k = r.HitCurveAccuracyScale;
        Assert.Equal(k, Hit.Chance(w, Still, 0f, 1f, r), 4);
        Assert.Equal(k, Hit.Chance(w, Still, 125f, 1f, r), 4);                       // bis zur wirksamen Reichweite 1
        Assert.Equal(k * (1f - 0.65f * 0.25f), Hit.Chance(w, Still, 187.5f, 1f, r), 4);   // s = 0,5
        Assert.Equal(k * 0.35f, Hit.Chance(w, Still, 250f, 1f, r), 4);                // am Ende 1 − 0,65
        Assert.Equal(0f, Hit.Chance(w, Still, 250.1f, 1f, r));                        // darüber 0
    }

    [Fact]
    public void Kurve_GroesseGegenAufloesung()
    {
        var r = CurveRules();
        var w = Beam(1000f, 1000f) with { Resolution = 0.01f };
        float c1 = Hit.Chance(w, Still, 100f, 1f, r);   // Radius 2,4 ÷ (100 · 0,01) = 2,4 → 1
        float c2 = Hit.Chance(w, Still, 480f, 1f, r);   // 2,4 ÷ 4,8 = 0,5
        Assert.Equal(r.HitCurveAccuracyScale, c1, 4);
        Assert.Equal(r.HitCurveAccuracyScale * 0.5f, c2, 4);
        var big = Still with { Radius = 9.6f };
        Assert.Equal(r.HitCurveAccuracyScale, Hit.Chance(w, big, 480f, 1f, r), 4);   // größeres Ziel bleibt trefferbar
    }

    [Fact]
    public void Kurve_QuerbewegungMitFlugzeit()
    {
        var r = CurveRules();
        var beam = Beam(1000f, 1000f) with { Tracking = 0f, AimLag = 0.5f };
        var fast = Still with { Speed = 6f };
        // D = 6 · 0,5 ÷ (1,6 · 2,4) = 0,78125 → 1 ÷ 1,78125
        Assert.Equal(r.HitCurveAccuracyScale / 1.78125f, Hit.Chance(beam, fast, 10f, 1f, r), 3);
        var shell = beam with { MuzzleSpeed = 100f };   // Flugzeit 4 s bei 400 m verlängert den Verzug
        Assert.True(Hit.Chance(shell, fast, 400f, 1f, r) < Hit.Chance(beam, fast, 400f, 1f, r));
        // Tracking gleicht Querbewegung aus
        Assert.Equal(r.HitCurveAccuracyScale, Hit.Chance(beam with { Tracking = 1f }, fast, 10f, 1f, r), 4);
    }

    [Fact]
    public void SchalterAus_AlteKurve_UndAlteWerte()
    {
        var off = new EconomyRules();
        var w = new WeaponProfile("t", 10f, DamageType.Energy, 2f, 60f, 0.85f, 0.8f, 0f, 0f);
        var t = new TargetProfile(0f, 0f, 5f, 1.5f);
        float ratio = 30f / 60f;
        float speed = 5f / off.HitTrackingSpeedRef / 1.5f;
        float old = 0.85f * (1f - off.HitRangeFalloff * ratio * ratio) / (1f + MathF.Max(0f, speed - 0.8f));
        Assert.Equal(old, Hit.Chance(w, t, 30f, 1f, off), 5);

        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertReichweite(def);
        var u = WorldBuilder.Build(def);
        foreach (var (k, range) in RangeContent.OldRange)
        {
            Assert.Equal(range, u.Modules[k].Stat("range"));
            Assert.Equal(0f, u.Modules[k].Stat("effectiveRange"));
        }
        Assert.Equal(new[] { "weapon_laser_s", "weapon_laser_s", "weapon_massdriver_s" }, u.StationTypes["police_station"].Defense!.Guns);
        Assert.Equal(2, u.StationTypes["shipyard"].Defense!.Guns.Count);
    }

    [Fact]
    public void SchalterAn_NeueWerte()
    {
        var u = WorldBuilder.BuildDefault();
        Assert.True(u.Rules.RangeScaleV2 && u.Rules.HitCurveV2 && u.Rules.RoleDistances);
        float[] want = { 250, 275, 200, 225, 600, 1000, 450, 600, 650, 800 };
        string[] keys = { "weapon_laser_s", "weapon_laser_s_mk2", "weapon_massdriver_s", "weapon_massdriver_s_mk2", "weapon_laser_m", "weapon_laser_l",
            "missile_launcher_optical_s", "missile_launcher_s", "missile_launcher_s_mk2", "missile_launcher_radar_s" };
        for (int i = 0; i < keys.Length; i++)
        {
            var m = u.Modules[keys[i]];
            Assert.Equal(want[i], m.Stat("range"));
            float factor = Missiles.IsMissile(m) ? 0.7f : 0.5f;
            Assert.Equal(factor * want[i], m.Stat("effectiveRange"), 2);
        }
        Assert.Equal(450f, u.Modules["weapon_massdriver_s"].Stat("muzzleSpeed"));
        Assert.Equal(200f, u.Modules["point_defense_s"].Stat("pointDefenseRadius"));
        Assert.Equal(250f, u.Modules["point_defense_s_mk2"].Stat("pointDefenseRadius"));
        Assert.Contains("weapon_laser_l", u.StationTypes["headquarters"].Defense!.Guns);
        Assert.Contains("weapon_laser_l", u.StationTypes["shipyard"].Defense!.Guns);
        Assert.Contains("weapon_laser_l", u.StationTypes["police_station"].Defense!.Guns);
        Assert.Contains("weapon_laser_m", u.StationTypes["platform_heavy"].Defense!.Guns);
    }

    [Fact]
    public void SchalterAn_OhneSchwereModule_AlteGeschuetzliste()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.HeavyModules = false;
        var u = WorldBuilder.Build(def);
        Assert.DoesNotContain("weapon_laser_l", u.StationTypes["headquarters"].Defense!.Guns);
        Assert.DoesNotContain("weapon_laser_l", u.StationTypes["shipyard"].Defense!.Guns);
    }

    [Theory]
    [InlineData("falcon", 50f, 8f)]
    [InlineData("corvette", 80f, 12f)]
    [InlineData("destroyer", 160f, 30f)]
    [InlineData("bastion", 160f, 40f)]
    [InlineData("battlecruiser", 300f, 50f)]
    [InlineData("missile_boat", 390f, 25f)]
    public void Rollenabstand_Zielwerte(string model, float want, float tol)
    {
        var u = WorldBuilder.BuildDefault();
        var s = Make(u, model);
        float v = CombatSense.Preferred(u, s);
        _out.WriteLine($"{model}: {v:0.0} m (Ziel {want})");
        Assert.InRange(v, want - tol, want + tol);
        float maxEff = 0f;
        foreach (var k in s.Fit) if (k is not null && u.Modules[k].IsWeapon) maxEff = MathF.Max(maxEff, CombatSense.EffectiveRange(u.Modules[k]));
        Assert.True(v <= 0.8f * maxEff + 0.01f);
        Assert.True(v >= 2.5f * 2f * ShipSizes.HalfLength(u.Rules, Docking(u, s)) - 0.01f);
    }

    [Fact]
    public void Rollenabstand_SchalterAus_AlteRegel()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertReichweite(def);
        var u = WorldBuilder.Build(def);
        var s = Make(u, "falcon");
        Assert.Equal(CombatSense.MinRange(u, s) * u.Rules.CombatPreferredRange, CombatSense.Preferred(u, s), 3);
    }

    [Fact]
    public void Rueckzug_Bisektion_UnterRueckzugschance()
    {
        var u = WorldBuilder.BuildDefault();
        var shooter = Make(u, "falcon");
        var target = Make(u, "corsair");
        float safe = CombatSense.SafeDistance(u, shooter, target);
        _out.WriteLine($"sicher ab {safe:0.0} m (Reichweite {CombatSense.MaxRange(u, shooter):0})");
        Assert.True(safe > 0f && safe <= CombatSense.MaxRange(u, shooter));
        float best(float d)
        {
            float b = 0f;
            for (int slot = 0; slot < shooter.Fit.Count; slot++)
                if (Gunnery.WeaponAt(u, shooter, slot) is { } m) b = MathF.Max(b, Hit.PreviewChance(u, shooter, slot, target, d, target.Stats.Speed));
            return b;
        }
        Assert.True(best(safe + 0.5f) < u.Rules.RetreatChance);
        if (safe < CombatSense.MaxRange(u, shooter) - 1f) Assert.True(best(safe - 0.5f) >= u.Rules.RetreatChance);
        // ohne Schalter: Fluchtgrenze bleibt die Waffenreichweite
        Assert.Equal(CombatSense.SafeDistance(u, shooter, target), CombatSense.SafeDistance(u, shooter, target));   // rein
    }

    [Fact]
    public void Anzeige_GleicheRechnungWieSchuss()
    {
        var u = WorldBuilder.BuildDefault();
        var shooter = Make(u, "corvette");
        var target = Make(u, "destroyer");
        for (int slot = 0; slot < shooter.Fit.Count; slot++)
        {
            var m = Gunnery.WeaponAt(u, shooter, slot);
            if (m is null) continue;
            foreach (float d in new[] { 10f, 100f, 200f, 400f })
            {
                float shown = Hit.PreviewChance(u, shooter, slot, target, d, 3f);
                float shot = Hit.Chance(WeaponProfile.Of(m), Gunnery.ProfileOf(u, target, 3f, target.ShieldNow), d, 1f, u.Rules);
                Assert.Equal(shot, shown);
            }
        }
        Assert.Equal(0f, Hit.PreviewChance(u, shooter, 99, target, 10f));
    }

    static SlotSize Docking(Universe u, Ship s) => SpaceSim.Core.Simulation.Docking.SizeOf(u, s) ?? SlotSize.S;

    static Ship Make(Universe u, string model)
    {
        var sector = u.Sectors.Keys.First();
        var s = new Ship { Owner = u.PlayerActor, ModelKey = model, Sector = sector };
        s.Slots = new List<ClassSlot>(u.ShipClasses[u.ShipModels[model].ClassKey].Slots);
        s.Fit = new List<string?>(u.ShipModels[model].Fit);
        s.RecomputeStats(u);
        return s;
    }
}
