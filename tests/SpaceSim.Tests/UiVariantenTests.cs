using SpaceSim.Core.Ui;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// UI-Vorschläge (docs/UI-VORSCHLAEGE.md): die drei schlanken Varianten des Flug-HUD — auf jeder Prüffläche nach dem Faktor aus FitFactor nichts außerhalb,
/// keine Taste über einer anderen, jede Taste ≥ 64; die Vorgabe-Variante ist bitgleich zur heutigen Anordnung.
/// </summary>
public class UiVariantenTests
{
    readonly ITestOutputHelper _out;
    public UiVariantenTests(ITestOutputHelper o) => _out = o;

    static readonly HudContext[] Contexts =
    {
        default, new(Combat: true), new(Target: true), new(Combat: true, Target: true), new(Combat: true, Target: true, CardOpen: true),
        new(Combat: true, Target: true, CardOpen: true, RadialOpen: true), new(RadialOpen: true),
    };

    [Theory]
    [InlineData(HudVariant.Minimal)]
    [InlineData(HudVariant.Cluster)]
    [InlineData(HudVariant.Radial)]
    public void Variante_PasstAufJedePruefflaeche(HudVariant v)
    {
        var a15 = new UiInsets(80f * 720f / 1080f, 0f, 0f, 0f);
        int bad = 0;
        foreach (var (w, h) in new[] { (1280f, 720f), (1560f, 720f), (1920f * 720f / 1200f, 720f), (960f * 4f / 3f, 960f) })
            foreach (var safe in new[] { new UiInsets(0, 0, 0, 0), a15 })
                foreach (float want in new[] { 1f, 1.15f, 1.3f })
                    foreach (int groups in new[] { 0, 2, 4, 6 })
                        foreach (int bays in new[] { 0, 2, 10 })
                        {
                            float f = FlightHudLayout.FitFactor(w, h, safe, groups, bays, want, heat: true, shield: true, variant: v);
                            var s = new UiInsets(safe.Left / f, safe.Top / f, safe.Right / f, safe.Bottom / f);
                            foreach (var ctx in Contexts)
                                foreach (bool ex in new[] { false, true })
                                    foreach (bool fire in new[] { false, true })
                                    {
                                        var l = FlightHudLayout.Compute(w / f, h / f, s, groups, bays, ex, fire, true, true, v, ctx);
                                        if (l.Overflow != 0) { bad++; if (bad < 8) _out.WriteLine($"{v} {w}x{h} f{f} g{groups} b{bays} ex{ex} fire{fire} {ctx}: Überlauf {l.Overflow} {Why(l)}"); continue; }
                                        foreach (var (it, r) in l.Rects)
                                            if (!l.Hidden(it) && r.W > 0f && FlightHudLayout.IsInteractive(it) && (r.W < FlightHudLayout.Tap - 0.01f || r.H < FlightHudLayout.Tap - 0.01f))
                                            { bad++; _out.WriteLine($"{v}: {it} zu klein {r}"); }
                                    }
                        }
        Assert.Equal(0, bad);
    }

    /// <summary>Welche Teile überlappen bzw. ragen hinaus (Meldung im Testprotokoll).</summary>
    static string Why(FlightHudLayout l)
    {
        var vis = l.Rects.Where(kv => !l.Hidden(kv.Key) && kv.Value.W > 0f && kv.Key != HudItem.ScanPanel).ToList();
        var o = new List<string>();
        foreach (var (k, r) in vis)
        {
            if (!r.Inside(l.Area, 0.5f)) o.Add($"{k} außen {r}");
            if (!FlightHudLayout.IsInteractive(k)) continue;
            foreach (var (k2, r2) in vis) if (k2 != k && k2 != HudItem.TopBar && r.Intersects(r2, -0.5f)) o.Add($"{k}×{k2}");
        }
        return string.Join("; ", o.Distinct().Take(6));
    }

    [Fact]
    public void Vorgabe_UnveraendertGegenueberAlterAnordnung()
    {
        var a = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 3, 4, false, true, true, true);
        var b = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 3, 4, false, true, true, true, HudVariant.Current, HudContext.Worst);
        foreach (var (it, r) in a.Rects) Assert.Equal(r, b[it]);
        Assert.True(a.Hidden(HudItem.Radial));
        Assert.Equal(HudVariant.Current, a.Variant);
    }

    [Fact]
    public void Minimal_KampftastenNurImGefecht_Radial_RingNurOffen()
    {
        var l = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 2, 0, false, true, false, false, HudVariant.Minimal, default);
        Assert.True(l.Hidden(HudItem.FireBtn)); Assert.True(l.Hidden(HudItem.NextEnemy)); Assert.True(l.Hidden(HudItem.TopBar)); Assert.True(l.Hidden(HudItem.Card));
        var c = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 2, 0, false, true, false, false, HudVariant.Minimal, new HudContext(Combat: true, Target: true));
        Assert.False(c.Hidden(HudItem.FireBtn)); Assert.False(c.Hidden(HudItem.NextEnemy)); Assert.False(c.Hidden(HudItem.Card));
        var r = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 2, 0, false, true, false, false, HudVariant.Radial, default);
        Assert.True(r.Hidden(HudItem.Autopilot)); Assert.False(r.Hidden(HudItem.Radial));
        var ro = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 2, 0, false, true, false, false, HudVariant.Radial, new HudContext(RadialOpen: true));
        Assert.False(ro.Hidden(HudItem.Autopilot)); Assert.True(ro.Hidden(HudItem.Context));
        var k = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 2, 0, false, true, false, false, HudVariant.Cluster, new HudContext(Target: true));
        var ko = FlightHudLayout.Compute(1357f, 626f, new UiInsets(46f, 0, 0, 0), 2, 0, false, true, false, false, HudVariant.Cluster, new HudContext(Target: true, CardOpen: true));
        Assert.True(k[HudItem.Card].H < ko[HudItem.Card].H);
    }
}
