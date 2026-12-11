using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Weapons;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Wenden und Steuerdüsen: Drehrate nach Größenklasse, Schub nach Schub/Masse, Schalter aus = alte Zahlen.</summary>
public class WendenTests
{
    internal static void RevertWenden(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.SizeTurnRates = false; r.ThrustByMass = false;
    }

    static Universe Default() => WorldBuilder.BuildDefault();

    static ShipStats StatsOf(Universe u, string model)
    {
        var m = u.ShipModels[model]; var c = u.ShipClasses[m.ClassKey];
        return ShipStats.Compute(c, m.Fit.Select(k => k is null ? null : u.Modules[k]).ToList());
    }

    [Fact]
    public void Standardwelt_SchaltetEin_CodeVorgabeAus()
    {
        Assert.True(Default().Rules.SizeTurnRates && Default().Rules.ThrustByMass);
        var r = new EconomyRules();
        Assert.False(r.SizeTurnRates || r.ThrustByMass);
    }

    [Fact]
    public void Drehrate_JeGroesse_KleinSchnellerAlsGross()
    {
        var r = Default().Rules;
        Assert.Equal(120f, ShipHandling.TurnDeg(r, SlotSize.S));
        Assert.Equal(75f, ShipHandling.TurnDeg(r, SlotSize.M));
        Assert.Equal(40f, ShipHandling.TurnDeg(r, SlotSize.L));
        Assert.Equal(25f, ShipHandling.TurnDeg(r, SlotSize.XL));
        Assert.True(ShipHandling.Of(r, SlotSize.S, null).TurnRad < AimAssist.PlayerTurnRate);   // auch das kleinste Schiff dreht langsamer als vorher (183 Grad/s)
    }

    [Fact]
    public void SchalterAus_AlteZahlen()
    {
        var r = new EconomyRules();
        foreach (var s in new[] { SlotSize.S, SlotSize.M, SlotSize.L, SlotSize.XL })
        {
            Assert.Equal(r.CombatTurnRate, ShipHandling.TurnDeg(r, s));
            var h = ShipHandling.Of(r, s, new ShipStats { Mass = 100, Thrust = 100 });
            Assert.Equal(AimAssist.PlayerTurnRate, h.TurnRad);
            Assert.Equal(40f, h.Accel); Assert.Equal(60f, h.Brake);
        }
    }

    [Fact]
    public void Schub_SchwereSchiffeBeschleunigenUndBremsenLangsam()
    {
        var u = Default(); var r = u.Rules;
        var light = ShipHandling.Of(r, SlotSize.S, StatsOf(u, "swift"));
        var unit = ShipHandling.Of(r, SlotSize.S, StatsOf(u, "unit_miner_100"));
        var carrier = ShipHandling.Of(r, SlotSize.XL, StatsOf(u, "carrier"));
        Assert.Equal(40f, unit.Accel, 1);
        Assert.True(light.Accel > unit.Accel && unit.Accel > carrier.Accel * 3f);
        Assert.True(carrier.Brake > carrier.Accel);
        Assert.InRange(carrier.Accel, r.AccelMin, r.AccelMax);
        Assert.InRange(45f / unit.Accel, 1.0f, 1.3f);       // Zeit bis Höchsttempo 45 E/s: Einheitsschiff ≈ 1,1 s
        Assert.InRange(45f / carrier.Accel, 3.5f, 4.5f);    // Träger ≈ 3,9 s
    }

    [Fact]
    public void Gefecht_EingabeDrehrate_BegrenztDenSchritt()
    {
        var r = new EconomyRules { CombatTurnRate = 120f };
        float Turned(float deg)
        {
            var i = new CombatPilotInput(new Vec2(0, 0), new Vec2(0, -1), 10f, new Vec2(0, 100), CombatMove.Approach, 0f, 0f, 1f, TurnDeg: deg);
            var step = CombatAutopilot.Step(i, 1f, r);
            return MathF.Abs(FiringArc.Normalize180(FiringArc.Bearing(step.Dir) - FiringArc.Bearing(i.Dir)));
        }
        Assert.Equal(120f, Turned(0f), 1);   // 0 = Regel
        Assert.Equal(25f, Turned(25f), 1);
        Assert.Equal(120f, Turned(120f), 1);
    }

    [Fact]
    public void Gefecht_SpielweltSchiffeDrehenNachGroesse()
    {
        var u = Default();
        var carrierModel = u.ShipModels["carrier"]; var swift = u.ShipModels["swift"];
        Assert.Equal(SlotSize.XL, u.ShipClasses[carrierModel.ClassKey].Size);
        Assert.Equal(SlotSize.S, u.ShipClasses[swift.ClassKey].Size);
        Assert.True(ShipHandling.TurnDeg(u.Rules, SlotSize.S) > ShipHandling.TurnDeg(u.Rules, SlotSize.XL) * 4f);
    }
}
