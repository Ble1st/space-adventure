using SpaceSim.Core.Content;
using SpaceSim.Core.Demo;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>Spaltbarkeit der Felsen in der Standardwelt (Messung vorher/nachher Sektorgröße).</summary>
public class SpaltErfolgTests(ITestOutputHelper o)
{
    static (int Cand, int Ok) Messen(Universe u, ITestOutputHelper o, string tag)
    {
        int cand = 0, ok = 0;
        var tot = new int[7];
        foreach (var s in u.Sectors.Values)
        {
            foreach (var rock in s.Asteroids.Where(a => a.Minable).ToList())
            {
                if (AsteroidSplitter.Issue(u, s, rock) is not null) continue;
                var f = s.FieldFor(rock.Position)!;
                float r = MathF.Max(u.Rules.FragmentMinRadius, rock.Radius * 0.5f);
                var rr = new Random(1);
                for (int i = 0; i < 400; i++)
                {
                    var p = rock.Position + Vec2.FromAngle((float)rr.NextDouble() * MathF.Tau) * (rock.Radius * 0.3f + (float)rr.NextDouble() * (rock.Radius + r));
                    tot[0]++;
                    bool bad = false;
                    if (!ReferenceEquals(s.FieldFor(p), f)) { tot[1]++; bad = true; }
                    if (s.Gates.Any(g => Vec2.Distance(p, u.Gates[g].Position) <= BeltPlacement.GateClear + r)) { tot[2]++; bad = true; }
                    if (s.Stations.Any(x => Vec2.Distance(p, u.Stations[x].Position) <= BeltPlacement.StationClear - Station.BodyRadius + u.Stations[x].Radius + r)) { tot[3]++; bad = true; }
                    if (s.Fields.Any(x => Vec2.Distance(p, x.Position) <= ResourceField.ClearRadius + r)) { tot[4]++; bad = true; }
                    if (s.Asteroids.Any(a => a != rock && Vec2.Distance(p, a.Position) <= a.Radius + r + 0.5f)) { tot[5]++; bad = true; }
                    if (!bad) tot[6]++;
                }
                cand++;
            }
        }
        o.WriteLine($"{tag} Felsen={cand} Proben={tot[0]} frei={100.0 * tot[6] / tot[0]:0.0}% ausserhalbGuertel={tot[1]} Tor={tot[2]} Station={tot[3]} Feldmitte={tot[4]} Asteroid={tot[5]}");
        // Spaltversuch je Fels in frischer Welt (ohne Anhäufung)
        int k = 0, c = 0;
        var ids = u.Sectors.Values.SelectMany(s => s.Asteroids.Where(a => a.Minable && AsteroidSplitter.Issue(u, s, a) is null).Select(a => (s.Id, a.Id))).ToList();
        foreach (var (sid, aid) in ids)
        {
            var s = u.Sectors[sid]; var rock = s.Asteroids.FirstOrDefault(a => a.Id == aid);
            if (rock is null || AsteroidSplitter.Issue(u, s, rock) is not null) continue;
            c++; if (AsteroidSplitter.Split(u, s, rock, new ShipId(0)) is not null) k++;
        }
        o.WriteLine($"{tag} Split: {k}/{c} ({(c == 0 ? 0 : 100.0 * k / c):0.0} %)");
        return (c, k);
    }

    [Fact]
    public void Standardwelt_SpaltenGelingtFuerSpaltbareFelsen()
    {
        var (c, ok) = Messen(DemoUniverse.Create(), o, "NEU");
        var altDef = TestWorlds.Def(); SektorgroesseTests.RevertSektorgroesse(altDef);
        Messen(WorldBuilder.Build(altDef), o, "ALT");
        Assert.True(c > 0);
        Assert.True(ok >= c * 0.9, $"{ok}/{c}");
    }
}
