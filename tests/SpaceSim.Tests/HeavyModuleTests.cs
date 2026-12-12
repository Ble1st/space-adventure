using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Schwerer Laser und L-Module (Laser L, Reaktor L, Schild L, Panzerung L): Inhalt, Herstellung, Fits, Schalter aus = alte Welt.</summary>
public class HeavyModuleTests
{
    /// <summary>Schalter aus (Referenz-Hashes stammen von vor den L-Modulen): <see cref="HeavyModuleContent.Strip"/> nimmt Module, Regale und Fits heraus.</summary>
    internal static void RevertHeavy(WorldDef def) => (def.Rules ??= new EconomyRules()).HeavyModules = false;

    static readonly string[] Keys = HeavyModuleContent.Modules;

    [Fact]
    public void Module_Existieren_GroesseL_UndSindHerstellbar()
    {
        var u = DemoUniverse();
        foreach (var k in Keys)
        {
            var m = u.Modules[k];
            Assert.Equal(SlotSize.L, m.Size);
            Assert.True(m.Tier <= 2, k);   // das Waffen- und Schildwerk baut bis Stufe 2
            var g = u.FindGood(k)!;
            Assert.Contains(u.StationTypes.Values, t => t.Recipes.Any(r => r.Outputs.ContainsKey(g.Id)));   // irgendein Werk stellt es her
        }
        var l = u.Modules["weapon_laser_l"];
        Assert.Equal(30f, l.Stats["damage"]);
        Assert.Equal(1000f, l.Stats["range"]);   // Reichweiten und Trefferkurve: vorher 85
        Assert.Equal(DamageType.Energy, l.DamageType);
    }

    [Fact]
    public void LeviathanUndAlbatros_TragenLModule_FitGueltig()
    {
        var u = DemoUniverse();
        var lev = u.ShipModels["battlecruiser"];
        var cls = u.ShipClasses[lev.ClassKey];
        Assert.Null(FitRules.Check(u.SlotTypes, u.Modules, cls, cls.Slots, lev.Fit));
        Assert.Equal(2, lev.Fit.Count(k => k == "weapon_laser_l"));
        Assert.Equal(3, lev.Fit.Count(k => k == "reactor_l"));
        var car = u.ShipModels["carrier"];
        var cc = u.ShipClasses[car.ClassKey];
        Assert.Null(FitRules.Check(u.SlotTypes, u.Modules, cc, cc.Slots, car.Fit));
        Assert.Contains("shield_l", car.Fit);
    }

    [Fact]
    public void SchalterAus_KeineLModule_AlteFits()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertHeavy(def);
        var u = WorldBuilder.Build(def);
        foreach (var k in Keys) { Assert.False(u.Modules.ContainsKey(k)); Assert.Null(u.FindGood(k)); }
        Assert.DoesNotContain(u.ShipModels["battlecruiser"].Fit, k => k != null && k.EndsWith("_l") && k != "fusion_drive_l");
        Assert.Equal(58, u.Modules.Count);
    }

    static Universe DemoUniverse() => WorldBuilder.BuildDefault();
}
