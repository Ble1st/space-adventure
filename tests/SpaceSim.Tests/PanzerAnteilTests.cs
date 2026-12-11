using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Regel <see cref="EconomyRules.ArmorMaxShare"/>: die Panzerung fängt höchstens einen Anteil eines Treffers ab (nach dem Schild).</summary>
public class PanzerAnteilTests
{
    static readonly TargetProfile Bollwerk = new(0f, 80f, 0f, 1f);

    [Fact]
    public void Aus_IstDieAlteRegel()
    {
        var r = new EconomyRules();
        Assert.Equal(0f, r.ArmorMaxShare);
        // alt: fester Abzug 80 × 0,05 × 1,5 = 6 von 7
        var h = Hit.Damage(7f, DamageType.Energy, Bollwerk, 1f, r);
        Assert.Equal(6f, h.ArmorAbsorbed, 3);
        Assert.Equal(1f, h.HullDamage, 3);
    }

    [Fact]
    public void An_BegrenztDenAbzugAufDenAnteil()
    {
        var r = new EconomyRules { ArmorMaxShare = 0.5f };
        var h = Hit.Damage(7f, DamageType.Energy, Bollwerk, 1f, r);
        Assert.Equal(3.5f, h.ArmorAbsorbed, 3);
        Assert.Equal(3.5f, h.HullDamage, 3);
    }

    [Fact]
    public void An_GrosseTreffer_BleibenBeimFestenAbzug()
    {
        var r = new EconomyRules { ArmorMaxShare = 0.5f };
        var h = Hit.Damage(100f, DamageType.Energy, Bollwerk, 1f, r);   // fester Abzug 6 < Anteil 50
        Assert.Equal(6f, h.ArmorAbsorbed, 3);
        Assert.Equal(94f, h.HullDamage, 3);
    }

    [Fact]
    public void An_AnteilGiltFuerDenRestNachDemSchild()
    {
        var r = new EconomyRules { ArmorMaxShare = 0.5f };
        var h = Hit.Damage(20f, DamageType.Energy, new TargetProfile(10f, 400f, 0f, 1f), 1f, r);
        Assert.True(h.ShieldDamage > 0f);
        Assert.Equal(h.ArmorAbsorbed, h.HullDamage, 3);   // Rest wird halbiert
    }
}
