using SpaceSim.Core.Flight;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Freie Kamera bleibt hinten (docs/UI.md „Freie Kamera bleibt hinten“): einrasten nur durch Spielereingabe, mitdrehen, lösen durch Eingabe.</summary>
public class OrbitHeckTests
{
    static float Deg(float rad) => OrbitCamera.Wrap360(rad * 180f / MathF.PI);

    [Fact]
    public void OhneEingabe_RastetNieEin_AuchAmHeck()
    {
        var c = new OrbitCamera();
        c.SetAngles(Deg(0.5f), 45f, 50f);
        c.UpdateRear(0.5f);
        Assert.False(c.RearLocked);
        float y = c.YawDeg;
        c.UpdateRear(2f);
        Assert.Equal(y, c.YawDeg);
    }

    [Fact]
    public void WischInDieToleranz_BindetUndDrehtMit()
    {
        var c = new OrbitCamera();
        c.SetAngles(Deg(1f) + 10f, 45f, 50f);
        c.OrbitDrag(1f, 0f);   // Spielereingabe
        c.UpdateRear(1f);
        Assert.True(c.RearLocked);
        float off = OrbitCamera.ShortestAngleDelta(Deg(1f), c.YawDeg);
        c.UpdateRear(3f);
        c.UpdateRear(3f);
        Assert.True(c.RearLocked);
        Assert.Equal(off, OrbitCamera.ShortestAngleDelta(Deg(3f), c.YawDeg), 2);
    }

    [Fact]
    public void WischAusDerToleranz_Loest()
    {
        var c = new OrbitCamera();
        c.SetAngles(Deg(1f), 45f, 50f);
        c.OrbitDrag(1f, 0f); c.UpdateRear(1f);
        Assert.True(c.RearLocked);
        c.OrbitDrag(100f, 0f); c.UpdateRear(1f);
        Assert.False(c.RearLocked);
        float y = c.YawDeg;
        c.UpdateRear(2.5f);
        Assert.Equal(y, c.YawDeg);
    }

    [Fact]
    public void SenkrechtesWischen_BehaeltDieBindung()
    {
        var c = new OrbitCamera();
        c.SetAngles(Deg(1f), 45f, 50f);
        c.OrbitDrag(1f, 0f); c.UpdateRear(1f);
        c.OrbitDrag(0f, 40f); c.UpdateRear(1f);
        Assert.True(c.RearLocked);
    }

    [Fact]
    public void FernVomHeck_GewischtBindetNicht()
    {
        var c = new OrbitCamera();
        c.SetAngles(Deg(1f) + 90f, 45f, 50f);
        c.OrbitDrag(1f, 0f); c.UpdateRear(1f);
        Assert.False(c.RearLocked);
    }

    [Fact]
    public void ResetModuswechselSetAngles_LoesenDieBindung()
    {
        OrbitCamera Locked()
        {
            var c = new OrbitCamera();
            c.SetAngles(Deg(1f), 45f, 50f);
            c.OrbitDrag(1f, 0f); c.UpdateRear(1f);
            Assert.True(c.RearLocked);
            return c;
        }
        var a = Locked(); a.Reset(); Assert.False(a.RearLocked);
        var b = Locked(); b.Mode = CameraMode.Chase; Assert.False(b.RearLocked);
        var d = Locked(); d.SetAngles(10f, 45f, 50f); Assert.False(d.RearLocked);
        var e = Locked(); e.Mode = CameraMode.TargetLock; e.UpdateRear(1f); Assert.False(e.RearLocked);
    }

    [Fact]
    public void Heckrichtung_ueberNull_DreiSechzigGrad()
    {
        var c = new OrbitCamera();
        c.SetAngles(358f, 45f, 50f);
        c.OrbitDrag(1f, 0f); c.UpdateRear(0.02f);   // Heck bei ca. 1,1 Grad
        Assert.True(c.RearLocked);
    }
}
