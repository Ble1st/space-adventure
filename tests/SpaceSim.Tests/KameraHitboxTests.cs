using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Kamera/Hitbox-Runde: Kollision gegen den sichtbaren Umriss (Radiusprofil) statt des umschriebenen Kreises.</summary>
public class KameraHitboxTests
{
    // Stern mit vier Armen: Randabstand 60 in den Armen (±10°), sonst 20
    static float Star(float a)
    {
        float deg = MathF.Abs(((a * 180f / MathF.PI) % 90f + 90f) % 90f);
        return deg < 10f || deg > 80f ? 60f : 20f;
    }

    [Fact]
    public void ZwischenDenArmen_KeinAbprallen()
    {
        var c = new Vec2(100f, 50f);
        var p = c + new Vec2(MathF.Cos(MathF.PI / 4f), MathF.Sin(MathF.PI / 4f)) * 30f;   // 30 m — im Kreis (60), aber neben den Armen
        var q = p;
        Assert.False(Collision.ResolveRadial(ref q, 2f, c, 60f, Star, out _));
        Assert.Equal(p, q);
    }

    [Fact]
    public void ImArm_WirdAufDenRandGeschoben()
    {
        var c = new Vec2(0f, 0f);
        var p = new Vec2(40f, 0f);
        Assert.True(Collision.ResolveRadial(ref p, 2f, c, 60f, Star, out var n));
        Assert.Equal(62f, p.Length, 3);
        Assert.Equal(1f, n.X, 3);
    }

    [Fact]
    public void AusserhalbDesAeusserenKreises_NieBeruehrt()
    {
        var p = new Vec2(70f, 0f);
        Assert.False(Collision.ResolveRadial(ref p, 2f, new Vec2(0f, 0f), 60f, Star, out _));
    }

    [Fact]
    public void SchiffsbreiteZaehlt_ArmNebenDerMitte()
    {
        // knapp neben dem Arm (12°): der Schiffskreis (Radius 6) überdeckt den Arm noch → Rand 60
        var a = 12f * MathF.PI / 180f;
        var p = new Vec2(MathF.Cos(a), MathF.Sin(a)) * 50f;
        Assert.True(Collision.ResolveRadial(ref p, 6f, new Vec2(0f, 0f), 60f, Star, out _));
        Assert.Equal(66f, p.Length, 3);
    }
}
