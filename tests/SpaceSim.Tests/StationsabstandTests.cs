using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Stationsabstand (docs/STATIONEN.md „Stationsabstand“): Lücke zwischen den Rümpfen doppelt (20 → 40), Piratenverstecke weit von der Sektormitte,
/// neue Stationen und Verstecke halten dieselben Regeln; Schalter aus = alte Positionen.
/// </summary>
public class StationsabstandTests
{
    readonly ITestOutputHelper _out;
    public StationsabstandTests(ITestOutputHelper output) => _out = output;

    /// <summary>Regel zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertStationSpread(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.StationSpread = false;
        r.EscortClearance = false; r.HideoutGap = 0f;
    }

    static Universe Build(bool on)
    {
        var def = TestWorlds.Def();
        def.Rules!.StationSpread = on;
        return WorldBuilder.Build(def, 1, "war");
    }

    /// <summary>Kleinste Lücke (Rand zu Rand) je Sektor.</summary>
    public static float MinGap(Universe u, Sector s)
    {
        float min = float.MaxValue;
        var l = s.Stations.Select(id => u.Stations[id]).ToList();
        for (int i = 0; i < l.Count; i++)
            for (int j = i + 1; j < l.Count; j++)
                min = MathF.Min(min, Vec2.Distance(l[i].Position, l[j].Position) - l[i].Radius - l[j].Radius);
        return min;
    }

    [Fact]
    public void Messung_VorherNachher()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); var off = Build(false); long tOff = sw.ElapsedMilliseconds; sw.Restart(); var on = Build(true); _out.WriteLine($"Aufbau aus {tOff} ms, an {sw.ElapsedMilliseconds} ms");
        foreach (var s in off.Sectors.Values.OrderBy(x => x.Id.Value))
        {
            var s2 = on.Sectors[s.Id];
            string Hide(Universe u, Sector sec) => string.Join(",", sec.Stations.Select(id => u.Stations[id]).Where(st => StationSpread.IsHideout(u, st))
                .Select(st => $"{st.Position.Length / StationPlacement.HalfArea(sec):0.00}"));
            var l2 = s2.Stations.Select(id => on.Stations[id]).ToList();
            for (int i = 0; i < l2.Count; i++) for (int j = i + 1; j < l2.Count; j++) { float g = Vec2.Distance(l2[i].Position, l2[j].Position) - l2[i].Radius - l2[j].Radius; if (g < 80f) _out.WriteLine($"   eng: {l2[i].Name}({l2[i].Id.Value}) {l2[j].Name}({l2[j].Id.Value}) {g:0.0} pos {l2[i].Position} / {l2[j].Position} half {StationPlacement.HalfArea(s2)}"); }
            _out.WriteLine($"{s.Name,-12} scale {s.Scale:0.0} min Lücke {MinGap(off, s):0.0} -> {MinGap(on, s2):0.0}   Versteck r/halb {Hide(off, s)} -> {Hide(on, s2)}");
        }
    }

    [Fact]
    public void StandardWelt_LueckeVierzig_VerstecktAmRand_AllesImSektor()
    {
        var u = Build(true); var old = Build(false);
        foreach (var s in u.Sectors.Values)
        {
            if (s.Stations.Count > 1) Assert.True(MinGap(u, s) >= 65f - 0.01f && MinGap(u, s) >= MathF.Min(MinGap(old, old.Sectors[s.Id]), 80f) - 0.01f, $"{s.Name}: Lücke {MinGap(u, s)}");   // volle 80 wo der Sektor Platz hat, sonst die größte erreichbare, nie unter 70 (dichte Gürtel: Aurelia 69,5)
            float half = StationPlacement.HalfArea(s);
            foreach (var id in s.Stations)
            {
                var st = u.Stations[id];
                bool hide = StationSpread.IsHideout(u, st);
                bool moved = Vec2.Distance(st.Position, old.Stations[id].Position) > 0.001f;
                if (!moved) continue;   // unbewegte Startstationen behalten ihre Weltdatei-Abstände zu Toren/Gürteln
                if (!hide) Assert.True(MathF.Abs(st.Position.X) <= half && MathF.Abs(st.Position.Y) <= half, $"{st.Name} außerhalb");
                if (hide) Assert.True(st.Position.Length >= 0.7f * half - 0.01f, $"{st.Name}: {st.Position.Length / half}");
                foreach (var g in s.Gates) Assert.True(Vec2.Distance(st.Position, u.Gates[g].Position) > st.Radius + 35f - 0.01f, $"{st.Name} am Tor");
                foreach (var f in s.Fields) Assert.True(Vec2.Distance(st.Position, f.Position) > st.Radius + 30f - 0.01f, $"{st.Name} im Gürtel");
            }
            foreach (var f in s.Fields)
            {
                int n = s.Asteroids.Count(a => a.ClassKey == f.ClassKey && Vec2.Distance(a.Position, f.Position) < SpaceSim.Core.Mining.MiningRules.BeltRadius + 20f);
                Assert.True(n >= f.TargetAsteroids * 0.9f, $"{s.Name}: Gürtel {n}/{f.TargetAsteroids}");
            }
        }
    }

    [Fact]
    public void SchalterAus_AlteLuecken_Alterpositionen()
    {
        var u = Build(false);
        Assert.False(u.Rules.StationSpread);
        Assert.Equal(1f, u.Rules.EffectiveGapFactor);
        var a = Build(false); var b = Build(false);
        Assert.Equal(SpaceSim.Core.Diagnostics.UniverseHash.Compute(a), SpaceSim.Core.Diagnostics.UniverseHash.Compute(b));
        // der Hash mischt keine Stationspositionen (Takt 0), also die Positionen selbst vergleichen: aus = alle gleich, an = einige verschoben
        var on = Build(true);
        Assert.All(a.Stations.Values, st => Assert.Equal(st.Position, b.Stations[st.Id].Position));
        Assert.Contains(a.Stations.Values, st => st.Position != on.Stations[st.Id].Position);
    }

    [Fact]
    public void NeueStation_HaeltDoppelteLuecke()
    {
        var u = Build(true);
        foreach (var s in u.Sectors.Values.OrderBy(x => x.Id.Value))
        {
            var p = StationLifecycleSystem.FindFreeSpot(u, s, 15f);
            if (p is not { } pos) continue;
            foreach (var id in s.Stations)
                Assert.True(Vec2.Distance(pos, u.Stations[id].Position) - 15f - u.Stations[id].Radius >= 40f - 0.01f, $"{s.Name}");
        }
    }

    [Fact]
    public void NeuesVersteck_LiegtAmRand()
    {
        var u = Build(true);
        foreach (var s in u.Sectors.Values.OrderBy(x => x.Id.Value))
        {
            var a = StationSpread.OuterAnchor(u, s);
            Assert.True(a.Length >= 0.7f * StationPlacement.HalfArea(s));
            if (Bandits.Spot(u, s, 15f) is { } p) Assert.True(p.Length > 0.4f * StationPlacement.HalfArea(s), $"{s.Name}");
        }
        var off = Build(false);
        Assert.Equal(0f, StationSpread.OuterAnchor(off, off.Sectors.Values.First()).Length);
    }
}
