using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Tests;

/// <summary>
/// Ausbau Punkt 18: Zufallsuniversum (<see cref="UniverseGenerator"/>), frei einstellbar (<see cref="UniverseGeneratorOptions"/>). Jede erzeugte Welt läuft
/// durch den normalen <see cref="WorldBuilder.Build"/> und muss dieselben Prüfungen bestehen wie die Weltdatei (Sprungsektoren, Sonnen, Platzierung,
/// Gürtel) — dazu Karte, Rohstoffe, Ketten, Reiche, Banditen, Determinismus, Weltcode, Vorschau, Speichern.
/// </summary>
public class UniverseGeneratorTests
{
    static readonly string[] Ores = { "iron_ore", "ice", "copper_ore", "silicon", "titanium_ore", "platinum_ore" };

    static Universe Make(ulong seed, int sectors = UniverseGenerator.DefaultSectors) =>
        UniverseGenerator.Build(new UniverseGeneratorOptions { Seed = seed, Sectors = sectors });

    public static IEnumerable<object[]> FiftySeeds() => Enumerable.Range(1, 50).Select(i => new object[] { (ulong)(i * 7919 + 3), 8 + i % 9 });

    [Theory]
    [MemberData(nameof(FiftySeeds))]
    public void VieleSeeds_BauenOhneFehler_KarteRohstoffeKettenPlatzierung(ulong seed, int sectors)
    {
        var o = new UniverseGeneratorOptions { Seed = seed, Sectors = sectors };
        CheckWorld(o, UniverseGenerator.Build(o));
    }

    /// <summary>Voreinstellungen und Extremwerte (64 Sektoren, 10 Reiche, 4 Banditenfraktionen, Schlange 0/1, 0–4 Sprungsektoren).</summary>
    public static IEnumerable<object[]> OptionMatrix()
    {
        foreach (var p in Enum.GetValues<UniversePreset>())
            foreach (var seed in new ulong[] { 3, 101 })
                yield return new object[] { UniverseGeneratorOptions.Preset(p, seed).ToCode() };
        var ext = new List<UniverseGeneratorOptions>
        {
            new() { Seed = 7, Sectors = 64, Empires = 10, BanditFactions = 4, PirateGroups = 8, JumpOnly = 4, Snakiness = 1f },
            new() { Seed = 8, Sectors = 64, Empires = 10, BanditFactions = 4, PirateGroups = 0, JumpOnly = 0, Snakiness = 0f, RingDensity = 1f, WormholePairs = 8 },
            new() { Seed = 9, Sectors = 64, Empires = 2, EmpireSectorsMin = 5, MixedSizes = true, BanditFactions = 0, UnownedShare = 0.6f, JumpOnly = 2, Resources = UniverseResources.Poor },
            new() { Seed = 10, Sectors = 8, Empires = 2, BanditFactions = 0, PirateGroups = 0, UnownedShare = 0f, JumpOnly = 0, RingDensity = 0f, WormholePairs = 0 },
            new() { Seed = 11, Sectors = 8, Empires = 2, BanditFactions = 1, PirateGroups = 3, UnownedShare = 0f, JumpOnly = 4, Snakiness = 1f, Aggression = 1f },
            new() { Seed = 12, Sectors = 30, Empires = 10, EmpireSectorsMin = 2, EmpireSectorsMax = 3, BanditFactions = 4, Snakiness = 0.5f, Resources = UniverseResources.Rich, BanditLevel = BanditStrength.Supercharged },
            new() { Seed = 13, Sectors = 40, Empires = 5, MixedSizes = true, EmpireSectorsMax = 6, Aggression = 0f, Snakiness = 0.8f },
        };
        foreach (var e in ext) yield return new object[] { e.ToCode() };
    }

    [Theory]
    [MemberData(nameof(OptionMatrix))]
    public void Einstellungen_VoreinstellungenUndExtremwerte_BauenUndBestehenPruefungen(string code)
    {
        var o = UniverseGeneratorOptions.FromCode(code);
        var u = UniverseGenerator.Build(o);
        CheckWorld(o, u);
        // Vorschau = gebaute Welt (Besitz, Namen, Kürzel, Tore, Wurmlöcher, Sprungsektoren, Verstecke, Banditensitze)
        var p = UniverseGenerator.Preview(o);
        Assert.Equal(u.Sectors.Count, p.Sectors.Count);
        foreach (var ps in p.Sectors)
        {
            var s = u.Sectors[new SectorId(ps.Id)];
            Assert.Equal(s.Name, ps.Name);
            Assert.Equal(new Vec2(ps.X, ps.Y), s.MapPosition);
            Assert.Equal(ps.Kind == PreviewSectorKind.JumpOnly, JumpOnlySectors.Is(u, s));
            Assert.Equal(ps.Stations, s.Stations.Count);
            Assert.Equal(ps.PirateHideout, s.Stations.Any(id => u.Stations[id].TypeKey == "pirate_hideout"));
            Assert.Equal(ps.BanditSeat, s.Stations.Any(id => u.Stations[id].TypeKey == "bandit_seat"));
            Assert.Equal(ps.Planet, s.Planet?.Name);
        }
        foreach (var pf in p.Factions)
        {
            var a = u.Actors[new ActorId(pf.Id)];
            Assert.Equal(a.Name, pf.Name);
            Assert.Equal(a.Tag, pf.Tag);
            Assert.Equal(pf.Bandit, a.Kind == ActorKind.Outlaw);
        }
        Assert.Equal(u.Factions.Count - 1, p.Factions.Count);   // ohne Spielerfraktion
        var pirateActors = u.Actors.Values.Where(a => a.Kind == ActorKind.Outlaw && a.Membership is null).OrderBy(a => a.Id.Value).ToList();
        Assert.Equal(pirateActors.Select(a => (a.Name, a.Tag)), p.Pirates.Select(x => (x.Name, x.Tag)));
        var gatePairs = u.Gates.Values.Where(g => !g.Wormhole && g.Id.Value < g.Target.Value)
            .Select(g => (Math.Min(g.Sector.Value, u.Gates[g.Target].Sector.Value), Math.Max(g.Sector.Value, u.Gates[g.Target].Sector.Value))).OrderBy(x => x).ToList();
        Assert.Equal(gatePairs, p.Gates.Select(g => (g.A, g.B)).OrderBy(x => x).ToList());
        Assert.Equal(u.Gates.Values.Count(g => g.Wormhole) / 2, p.Wormholes.Count);
    }

    static void CheckWorld(UniverseGeneratorOptions o, Universe u)
    {
        o = o.Normalized();
        string ctx = o.Describe();
        // Sektoren: N mit Toren + gewünschte torlose Sprungsektoren, jeder mit gültigem Kartennachbarn (Prüfregel der Weltquellen)
        var gated = u.Sectors.Values.Where(s => !JumpOnlySectors.Is(u, s)).ToList();
        var jump = u.Sectors.Values.Where(s => JumpOnlySectors.Is(u, s)).ToList();
        Assert.Equal(o.Sectors, gated.Count);
        if (o.JumpOnly < 0) Assert.InRange(jump.Count, 1, 2); else Assert.Equal(o.JumpOnly, jump.Count);
        Assert.Null(JumpOnlySectors.Validate(u));
        Assert.All(jump, s => { Assert.Equal(new FactionId(0), s.Owner); Assert.Empty(s.Stations); Assert.True(s.Fields.Count >= 2, ctx); Assert.True(s.Nebula, ctx); Assert.NotEmpty(s.GasFields); });
        Assert.Equal(u.Sectors.Count, u.Sectors.Values.Select(s => s.MapPosition).Distinct().Count());
        Assert.All(u.Sectors.Values, s => Assert.True(s.MapPosition.X >= 0 && s.MapPosition.Y >= 0, ctx));
        // Karte über Tore zusammenhängend, Hauptrouten als Spannbaum
        Assert.False(MapParts.Of(u).IsSplit, ctx);
        var start = gated[0].Id;
        foreach (var s in gated) Assert.NotNull(u.FindRoute(start, s.Id));
        var seen = new HashSet<SectorId> { start }; var q = new Queue<SectorId>(seen);
        while (q.Count > 0)
            foreach (var gid in u.Sectors[q.Dequeue()].Gates)
            {
                var g = u.Gates[gid];
                if (g.MainRoute && seen.Add(u.Gates[g.Target].Sector)) q.Enqueue(u.Gates[g.Target].Sector);
            }
        Assert.Equal(gated.Count, seen.Count);
        // Tore nur zwischen waagerechten/senkrechten Rasternachbarn (kreuzungsfrei)
        foreach (var g in u.Gates.Values.Where(g => !g.Wormhole))
        {
            var a = u.Sectors[g.Sector].MapPosition; var b = u.Sectors[u.Gates[g.Target].Sector].MapPosition;
            Assert.Equal(1f, MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y));
        }
        // Rohstoffe: jedes Erz in mindestens zwei Tor-Sektoren
        foreach (var key in Ores)
        {
            var good = u.FindGood(key)!.Id;
            Assert.True(gated.Count(s => s.Fields.Any(f => u.AsteroidClasses[f.ClassKey].Yields.Any(y => y.Good == good))) >= 2, $"{ctx}: {key}");
        }
        // jede Ware, die ein Stationstyp herstellt, hat in der Welt einen Erzeuger; jede Rezeptzutat ist erhältlich (Erzeuger oder Gürtel)
        var produced = u.Stations.Values.SelectMany(st => st.Production.SelectMany(r => r.Outputs.Keys)).ToHashSet();
        var mined = u.Sectors.Values.SelectMany(s => s.Fields).SelectMany(f => u.AsteroidClasses[f.ClassKey].Yields.Select(y => y.Good)).ToHashSet();
        foreach (var good in u.Goods.Values.Where(g => u.StationTypes.Values.Any(t => t.Recipes.Any(r => r.Outputs.ContainsKey(g.Id)))))
            Assert.True(produced.Contains(good.Id), $"{ctx}: {good.Key} ohne Erzeuger");
        foreach (var st in u.Stations.Values)
            foreach (var r in st.Production)
                foreach (var inp in r.Inputs.Keys)
                    Assert.True(produced.Contains(inp) || mined.Contains(inp) || u.Goods[inp].Key == "gas", $"{ctx}: Zutat {u.Goods[inp].Key} nicht erhältlich");
        // Grundausstattung: Werften (nicht nur in Sackgassen), Exportsenken an Planeten, Reiche mit HQ, Gebiet und eigener Wirtschaft
        var yards = u.Stations.Values.Where(s => s.TypeKey == "shipyard").ToList();
        Assert.True(yards.Count >= 2, ctx);
        Assert.Contains(yards, y => u.Sectors[y.Sector].Gates.Count(g => !u.Gates[g].Wormhole) >= 2);
        Assert.All(u.Stations.Values.Where(s => ExportRules.ConfigOf(u, s) is not null), s => Assert.NotNull(u.Sectors[s.Sector].Planet));
        Assert.True(u.Stations.Values.Count(s => ExportRules.ConfigOf(u, s) is not null) >= 2, ctx);
        var empires = u.NpcFactionIds().Where(f => !Bandits.IsEstablished(u, f)).ToList();
        Assert.Equal(o.Empires, empires.Count);
        foreach (var f in empires.Select(id => u.Factions[id]))
        {
            Assert.True(f.Territory.Count >= 1, $"{ctx}: {f.Name}");
            Assert.Contains(u.Stations.Values, st => st.TypeKey == "headquarters" && u.FactionOf(st) == f.Id);
            int econ = u.Stations.Values.Count(st => u.FactionOf(st) == f.Id && st.Production.Count > 0);
            Assert.True(econ >= 3, $"{ctx}: {f.Name} hat nur {econ} Wirtschaftsstationen");
            Assert.True(u.Ships.Values.Count(s => s.Owner.Value == f.Id.Value && s.Role == ShipRole.Police) >= 1, $"{ctx}: {f.Name} ohne Polizei");
        }
        var p = UniverseGenerator.Preview(o);
        foreach (var pf in p.Factions.Where(x => !x.Bandit))
            Assert.True(pf.Sectors >= Math.Min(o.EmpireSectorsMin, 2), $"{ctx}: {pf.Name} hat {pf.Sectors} Sektoren");
        Assert.Equal(o.BanditFactions, u.Stations.Values.Count(s => s.TypeKey == "bandit_seat"));
        Assert.Equal(o.BanditFactions, u.NpcFactionIds().Count(f => Bandits.IsEstablished(u, f)));
        Assert.Equal(o.PirateGroups, u.Stations.Values.Count(s => s.TypeKey == "pirate_hideout"));
        // Platzierung wie Phase 21 (Abstände nach Radius) und Gürtel erreichen ihre Sollzahl
        foreach (var st in u.Stations.Values)
        {
            var sector = u.Sectors[st.Sector];
            Assert.All(sector.Fields, f => Assert.True(Vec2.Distance(f.Position, st.Position) > st.Radius + 86f, $"{ctx}: {st.Name} zu nah am Gürtel"));
            Assert.All(sector.Gates, g => Assert.True(Vec2.Distance(u.Gates[g].Position, st.Position) > st.Radius + 35f, $"{ctx}: {st.Name} zu nah am Tor"));
            Assert.All(sector.Stations.Where(x => x != st.Id), x => Assert.True(Vec2.Distance(u.Stations[x].Position, st.Position) > st.Radius + u.Stations[x].Radius + 20f, $"{ctx}: {st.Name} zu nah an {u.Stations[x].Name}"));
        }
        foreach (var g in u.Gates.Values) Assert.All(u.Sectors[g.Sector].Fields, f => Assert.True(Vec2.Distance(f.Position, g.Position) > 86f, $"{ctx}: Tor {g.Id.Value} zu nah am Gürtel"));
        foreach (var sector in u.Sectors.Values)
        {
            foreach (var f in sector.Fields) Assert.Equal(f.TargetAsteroids, Belt.AsteroidsOf(sector, f).Count());
            Assert.NotNull(sector.Sun);
            Assert.False(string.IsNullOrEmpty(sector.Skybox));
        }
        // Startpakete: die drei regulären
        Assert.Equal(new[] { "fighter", "trader", "miner" }, UniverseGenerator.Generate(o).Player.StartOptions.Select(x => x.Key).OrderBy(k => k == "fighter" ? 0 : k == "trader" ? 1 : 2));
    }

    [Fact]
    public void Startpakete_BauenUndStartenImRichtigenSektor()
    {
        foreach (var key in new[] { "fighter", "trader", "miner" })
        {
            var u = UniverseGenerator.Build(new UniverseGeneratorOptions { Seed = 4242 }, key);
            Assert.True(u.Ships.ContainsKey(u.PlayerShip));
            var sector = u.Sectors[u.PlayerSector];
            if (key == "fighter") Assert.Contains(sector.Stations, id => u.Stations[id].TypeKey == "shipyard");
            if (key == "miner") Assert.Contains(sector.Fields, f => f.ClassKey == "metal_rock");
            Assert.NotNull(u.Player.Intel);   // reguläre Pakete: beschränktes Wissen
        }
    }

    [Fact]
    public void Determinismus_GleicherSeedGleicheWelt_AndererSeedAndere()
    {
        var a = Make(77); var b = Make(77); var c = Make(78);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(b));
        Assert.NotEqual(UniverseHash.Compute(a), UniverseHash.Compute(c));
        new SimulationRunner().Run(a, 2000); new SimulationRunner().Run(b, 2000);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(b));
        // die Weltbeschreibung ist bitgleich (JSON), auch mit allen Einstellungen
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(5, 13)), System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(5, 13)));
        var chaos = UniverseGeneratorOptions.Preset(UniversePreset.Chaos, 21);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(chaos)), System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(chaos.Clone())));
        // die Vorschau ist eine reine Funktion (gleiche Werte → gleiche Vorschau)
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Preview(chaos)), System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Preview(chaos.Clone())));
    }

    [Fact]
    public void Standardwelt_Unberuehrt()
    {
        // der Generator verändert die eingebettete Standardwelt nicht (Inhalt wird neu geparst)
        var before = UniverseHash.Compute(WorldBuilder.BuildDefault());
        UniverseGenerator.Generate(3);
        UniverseGenerator.Generate(UniverseGeneratorOptions.Preset(UniversePreset.Chaos, 3));
        Assert.Equal(before, UniverseHash.Compute(WorldBuilder.BuildDefault()));
    }

    [Theory]
    [InlineData(7UL, 11)]
    [InlineData(19UL, 14)]
    public void SpeichernLaden_BitIdentisch_UndWeiterlaufen(ulong seed, int sectors)
    {
        var u = Make(seed, sectors);
        new SimulationRunner().Run(u, 1500);
        var (loaded, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(loaded));
        Assert.Equal(u.Sectors.Count, loaded.Sectors.Count);
        Assert.Equal(u.Sectors.Values.Select(s => s.Skybox), loaded.Sectors.Values.Select(s => s.Skybox));
        new SimulationRunner().Run(u, 1500); new SimulationRunner().Run(loaded, 1500);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(loaded));
    }

    [Fact]
    public void UngueltigeOptionen_Werfen_MitGrund()
    {
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(1, UniverseGenerator.MinSectors - 1));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(1, UniverseGenerator.MaxSectors + 1));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 1, JumpOnly = 5 }));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 1, Empires = 11 }));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 1, BanditFactions = 5 }));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 1, Snakiness = 1.5f }));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 1, EmpireSectorsMin = 3, EmpireSectorsMax = 2 }));
        // zu viele Reiche für die Sektoren: klarer Grund
        var tooMany = new UniverseGeneratorOptions { Seed = 1, Sectors = 12, Empires = 8, EmpireSectorsMin = 2 };
        Assert.Contains("Zu wenige Sektoren", tooMany.Issue());
        var ex = Assert.Throws<WorldFormatException>(() => UniverseGenerator.Preview(tooMany));
        Assert.Contains("Zu wenige Sektoren", ex.Message);
        Assert.Null(new UniverseGeneratorOptions().Issue());
        Assert.All(Enum.GetValues<UniversePreset>(), p => Assert.Null(UniverseGeneratorOptions.Preset(p).Issue()));
    }

    [Fact]
    public void Weltcode_Rundreise_UndKlareFehler()
    {
        var rng = new DeterministicRng(99);
        for (int i = 0; i < 300; i++)
        {
            var o = new UniverseGeneratorOptions
            {
                Seed = rng.NextUInt64() >> (int)rng.NextInt(64), Sectors = 8 + rng.NextInt(57), JumpOnly = rng.NextInt(6) - 1, Empires = 2 + rng.NextInt(3),
                EmpireSectorsMin = 1 + rng.NextInt(2), EmpireSectorsMax = rng.NextInt(2) == 0 ? 0 : 3 + rng.NextInt(20), UnownedShare = rng.NextInt(30) / 100f,
                MixedSizes = rng.NextInt(2) == 0, BanditFactions = rng.NextInt(3), PirateGroups = rng.NextInt(9), BanditLevel = (BanditStrength)rng.NextInt(3),
                Resources = (UniverseResources)rng.NextInt(3), RingDensity = rng.NextInt(101) / 100f, WormholePairs = rng.NextInt(10) - 1,
                Snakiness = rng.NextInt(101) / 100f, Aggression = rng.NextInt(101) / 100f,
            };
            if (o.Issue() is not null) continue;
            var code = o.ToCode();
            var back = UniverseGeneratorOptions.FromCode(code);
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(o), System.Text.Json.JsonSerializer.Serialize(back));
            Assert.Equal(code, back.ToCode());
            // Kleinbuchstaben, ohne Bindestriche, verwechselbare Zeichen (O/0, I/1)
            Assert.Equal(code, UniverseGeneratorOptions.FromCode(code.ToLowerInvariant().Replace("-", "")).ToCode());
        }
        // Kommawerte werden auf Hundertstel gerundet — der Code ergibt dieselbe Welt wie die Werte
        var frac = new UniverseGeneratorOptions { Seed = 5, Snakiness = 0.333333f, Aggression = 0.6789f };
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(frac)), System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(UniverseGeneratorOptions.FromCode(frac.ToCode()))));
        // Fehler mit Grund
        var good = new UniverseGeneratorOptions { Seed = 123456789 }.ToCode();
        Assert.False(UniverseGeneratorOptions.TryFromCode("", out _, out var e1)); Assert.Contains("leer", e1);
        Assert.False(UniverseGeneratorOptions.TryFromCode("AB!C", out _, out var e2)); Assert.Contains("Zeichen", e2);
        Assert.False(UniverseGeneratorOptions.TryFromCode(good[..6], out _, out var e3)); Assert.Contains("kurz", e3);
        var chars = good.ToCharArray(); int k = good.Length / 2; if (chars[k] == '-') k++;
        chars[k] = chars[k] == 'A' ? 'B' : 'A';
        Assert.False(UniverseGeneratorOptions.TryFromCode(new string(chars), out _, out var e4)); Assert.Contains("Prüfsumme", e4);
        Assert.Throws<WorldFormatException>(() => UniverseGeneratorOptions.FromCode("ZZZZ-ZZZZ-ZZZZ-ZZZZ-ZZZZ-ZZZZ-ZZZZ"));
        // Voreinstellungen und Werkzeug-Argumente
        Assert.True(UniverseGeneratorOptions.TryPreset("Groß", out var gp)); Assert.Equal(UniversePreset.Gross, gp);
        var fromArgs = UniverseGeneratorOptions.FromArgs(new Dictionary<string, string> { ["preset"] = "chaos", ["randomworld"] = "17", ["empires"] = "5", ["snake"] = "0.5", ["banditlevel"] = "stark", ["resources"] = "arm", ["mixedsizes"] = "off" })!;
        Assert.Equal(17UL, fromArgs.Seed); Assert.Equal(5, fromArgs.Empires); Assert.Equal(0.5f, fromArgs.Snakiness); Assert.Equal(BanditStrength.Strong, fromArgs.BanditLevel);
        Assert.Equal(UniverseResources.Poor, fromArgs.Resources); Assert.False(fromArgs.MixedSizes); Assert.Equal(48, fromArgs.Sectors);
        Assert.Null(UniverseGeneratorOptions.FromArgs(new Dictionary<string, string> { ["sectors"] = "20" }));
        Assert.Equal(20, UniverseGeneratorOptions.FromArgs(new Dictionary<string, string> { ["worldcode"] = good, ["sectors"] = "20" })!.Sectors);
        Assert.Throws<WorldFormatException>(() => UniverseGeneratorOptions.FromArgs(new Dictionary<string, string> { ["randomworld"] = "1", ["empires"] = "x" }));
    }

    [Fact]
    public void Schlange_Angriffslust_Rohstoffe_Banditenstaerke_WirkenWieBeschrieben()
    {
        int dead0 = 0, dead1 = 0, span0 = 0, span1 = 0;
        float rel0 = 0, rel1 = 0, agg0 = 0, agg1 = 0;
        for (ulong s = 1; s <= 6; s++)
        {
            var compact = UniverseGenerator.Preview(new UniverseGeneratorOptions { Seed = s, Sectors = 40, Snakiness = 0f, Empires = 4 });
            var snake = UniverseGenerator.Preview(new UniverseGeneratorOptions { Seed = s, Sectors = 40, Snakiness = 1f, Empires = 4 });
            dead0 += compact.DeadEnds; dead1 += snake.DeadEnds;
            span0 += compact.Width + compact.Height; span1 += snake.Width + snake.Height;
            var calm = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = s, Aggression = 0f });
            var wild = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = s, Aggression = 1f });
            rel0 += calm.Factions.Where(f => f.Kind != "outlaw").SelectMany(f => f.Relations!.Values).Average();
            rel1 += wild.Factions.Where(f => f.Kind != "outlaw").SelectMany(f => f.Relations!.Values).Average();
            agg0 += calm.Factions.Where(f => f.Kind != "outlaw").Average(f => f.Personality!.Aggression);
            agg1 += wild.Factions.Where(f => f.Kind != "outlaw").Average(f => f.Personality!.Aggression);
        }
        Assert.True(dead1 > dead0 * 1.5, $"Sackgassen kompakt {dead0}, Schlange {dead1}");
        Assert.True(span1 > span0, $"Ausdehnung kompakt {span0}, Schlange {span1}");
        Assert.True(rel1 < rel0 - 6 * 0.4f && rel1 < 0, $"Beziehungen ruhig {rel0 / 6:0.00}, angriffslustig {rel1 / 6:0.00}");
        Assert.True(agg1 > agg0 + 6 * 0.5f, $"Aggression ruhig {agg0 / 6:0.00}, angriffslustig {agg1 / 6:0.00}");
        // Rohstoffe: reich = mehr Erz-Asteroiden und höherer Erzfaktor als arm
        var poor = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 4, Resources = UniverseResources.Poor });
        var rich = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 4, Resources = UniverseResources.Rich });
        Assert.True(rich.Sectors.Sum(s => s.Fields.Sum(f => f.Belt)) > 1.4f * poor.Sectors.Sum(s => s.Fields.Sum(f => f.Belt)));
        Assert.True(rich.AsteroidClasses[0].OreFactor > poor.AsteroidClasses[0].OreFactor);
        Assert.True(rich.Sectors.Where(s => s.GasFields.Count > 0).Sum(s => s.GasFields[0].Density) > poor.Sectors.Where(s => s.GasFields.Count > 0).Sum(s => s.GasFields[0].Density));
        // Gemischte Größen: ein Großreich deutlich größer als die kleinen
        var mixed = UniverseGenerator.Preview(new UniverseGeneratorOptions { Seed = 2, Sectors = 40, Empires = 4, MixedSizes = true, EmpireSectorsMin = 2 });
        var sizes = mixed.Factions.Where(f => !f.Bandit).Select(f => f.Sectors).OrderByDescending(x => x).ToList();
        Assert.True(sizes[0] >= 2 * sizes[^1], string.Join(",", sizes));
        // Höchstzahl je Reich: Rest bleibt herrenlos
        var capped = UniverseGenerator.Preview(new UniverseGeneratorOptions { Seed = 2, Sectors = 40, Empires = 3, EmpireSectorsMax = 5 });
        Assert.All(capped.Factions.Where(f => !f.Bandit), f => Assert.True(f.Sectors <= 5));
        Assert.True(capped.Sectors.Count(s => s.Kind == PreviewSectorKind.Unowned) >= 40 - 15 - 1);
        // Banditenstärke: Haken bekommt die Stufe; ohne Haken hebt die Ersatzregel die Banditenwerte an
        var normal = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 4 }).Rules!;
        var strong = UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 4, BanditLevel = BanditStrength.Supercharged }).Rules!;
        Assert.True(strong.BanditWarships > normal.BanditWarships && strong.BanditMaxRaiderUnits > normal.BanditMaxRaiderUnits);
        int seenLevel = -1;
        UniverseGenerator.BanditLevelHook = (r, l) => seenLevel = l;
        try { UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 4, BanditLevel = BanditStrength.Strong }); }
        finally { UniverseGenerator.BanditLevelHook = null; }
        Assert.Equal(1, seenLevel);
    }

    [Theory]
    [InlineData(11UL, 11)]
    [InlineData(31UL, 13)]
    public void Langlauf_20000Ticks_PreiseImZielbereich_KarteHaelt(ulong seed, int sectors) => LongRun(new UniverseGeneratorOptions { Seed = seed, Sectors = sectors });

    [Fact]
    public void Langlauf_20000Ticks_Voreinstellung_Mittel() => LongRun(UniverseGeneratorOptions.Preset(UniversePreset.Mittel, 4));

    static void LongRun(UniverseGeneratorOptions o)
    {
        var u = UniverseGenerator.Build(o);
        var watch = new MarketWatch(u);
        var runner = new SimulationRunner();
        for (int t = 1; t <= 20_000; t++)
        {
            runner.Step(u);
            if (t >= 2000 && t % 20 == 0) watch.Sample(u);
        }
        foreach (var g in u.Goods.Values.Where(g => u.Stations.Values.Any(st => st.Market.ContainsKey(g.Id))))
            if (watch.AverageRatio(g.Id, 15_000) is { } r) Assert.InRange(r, 0.3f, 3.0f);
        Assert.True(ShipJobs.UsedUnits(u, ShipJobs.ByKey("trade")!) >= 0.7f * u.Rules.MaxTraders, "Händler brechen nicht ein");
        Assert.True(ShipJobs.UsedUnits(u, ShipJobs.ByKey("mine")!) >= 0.7f * u.Rules.MaxMiners, "Bergleute brechen nicht ein");
        foreach (var f in u.NpcFactionIds().Where(f => !Bandits.IsEstablished(u, f)).Select(id => u.Factions[id]))
            Assert.True(f.Territory.Count >= 1, f.Name);
    }
    // ─── Export auf großen Karten (docs/ZUFALLSKARTE.md): Erz am Ort, Lieferanten neben Abnehmern, Maßstab der Vorlage, Schürfer-Zuschlag ───

    public static IEnumerable<object[]> ExportMaps() => new[]
    {
        new object[] { 4UL, 16 }, new object[] { 9UL, 16 }, new object[] { 5UL, 32 }, new object[] { 12UL, 32 }, new object[] { 3UL, 48 }, new object[] { 2UL, 64 },
    };

    static int NearestMaker(Universe u, Station st, GoodId good)
    {
        int best = 99;
        foreach (var o in u.Stations.Values)
            if (o.Production.Any(r => r.Inputs.Count > 0 && r.Outputs.ContainsKey(good))) { int h = u.Hops(st.Sector, o.Sector); if (h >= 0 && h < best) best = h; }
        return best;
    }

    [Theory]
    [MemberData(nameof(ExportMaps))]
    public void ExportKette_ErzAmOrt_LieferantenNahe_MassstabDerVorlage(ulong seed, int sectors)
    {
        var o = new UniverseGeneratorOptions { Seed = seed, Sectors = sectors, Empires = Math.Max(3, sectors / 8) };
        var u = UniverseGenerator.Build(o);
        string ctx = o.Describe();
        var ores = u.Goods.Values.Where(g => g.Category == "ore").Select(g => g.Id).ToHashSet();
        // jede Erzhütte hat ihr Erz im eigenen Sektor, sofern der Sektor nicht schon zwei Gürtel trägt
        foreach (var st in u.Stations.Values.Where(s => s.Production.Count > 0 && u.FactionOf(s) is { } f && f.Value > 0 && !Bandits.IsEstablished(u, f)))
        {
            var sec = u.Sectors[st.Sector];
            var local = sec.Fields.SelectMany(fl => u.AsteroidClasses[fl.ClassKey].Yields.Select(y => y.Good)).ToHashSet();
            foreach (var ore in st.Production.SelectMany(r => r.Inputs.Keys).Where(ores.Contains).Distinct())
                Assert.True(local.Contains(ore) || sec.Fields.Count >= 2, $"{ctx}: {st.Name} ohne {u.Goods[ore].Key} am Ort");
        }
        // Konsumgüterfabriken und Luxuswerkstätten: Stahl, Elektronik, Platin im Mittel höchstens 1,5 Sprünge entfernt
        var steel = u.FindGood("steel")!.Id; var elec = u.FindGood("electronics")!.Id; var plat = u.FindGood("platinum")!.Id;
        var gf = u.Stations.Values.Where(s => s.TypeKey == "goods_factory").ToList();
        var lw = u.Stations.Values.Where(s => s.TypeKey == "luxury_workshop").ToList();
        Assert.NotEmpty(gf); Assert.NotEmpty(lw);
        double near = gf.Average(s => NearestMaker(u, s, steel) + NearestMaker(u, s, elec)) / 2 + lw.Average(s => NearestMaker(u, s, plat) + NearestMaker(u, s, elec)) / 2;
        Assert.True(near / 2 <= 1.15, $"{ctx}: Zutaten im Mittel {near / 2:0.00} Sprünge entfernt");
        // Kettenausgleich: Elektronik (Herstellung ÷ Verbrauch nach Rezeptraten, ohne Werften und Modulwerke) mindestens wie in der Standardwelt
        Assert.True(Ratio(u, elec) >= Ratio(WorldBuilder.BuildDefault(), elec) - 0.01f, $"{ctx}: Elektronik {Ratio(u, elec):0.00}");
        // Sektorgröße ×2: jeder Wirtschaftssektor würfelt 6–16 (Mittel 11; Standardwelt Ø 11,2) — im Mittel nicht größer als 13
        var econSectors = u.Sectors.Values.Where(s => !JumpOnlySectors.Is(u, s) && s.Owner.Value > 0 && !Bandits.IsEstablished(u, s.Owner)).ToList();
        Assert.True(econSectors.Average(s => s.Scale) <= 13f, $"{ctx}: Maßstab Ø {econSectors.Average(s => s.Scale):0.00}");
    }

    static float Ratio(Universe u, GoodId good)
    {
        float make = 0f, use = 0f;
        foreach (var st in u.Stations.Values)
        {
            if (st.Owner.Value == u.PlayerActor.Value || st.Production.Any(r => r.Outputs.Keys.Any(g => u.Goods[g].Category is "module" or "kit"))) continue;
            foreach (var r in st.Production.Where(r => r.Inputs.Count > 0 && r.Research is null))
            {
                make += r.Outputs.GetValueOrDefault(good) / r.TicksPerCycle;
                use += r.Inputs.GetValueOrDefault(good) / r.TicksPerCycle;
            }
        }
        return use > 0f ? make / use : 1f;
    }

    [Fact]
    public void Schuerferzuschlag_WaechstMitDerKarte()
    {
        Assert.Equal(1f, UniverseGenerator.MinerTripFactor(11));
        Assert.Equal(1f, UniverseGenerator.MinerTripFactor(20));
        Assert.Equal(1.25f, UniverseGenerator.MinerTripFactor(40), 3);
        Assert.Equal(1.5f, UniverseGenerator.MinerTripFactor(60), 3);
        Assert.Equal(1.5f, UniverseGenerator.MinerTripFactor(64), 3);
        // die Schürfergrenze der 64er-Karte liegt über dem reinen Stationsverhältnis, die Händlergrenze nicht
        var big = UniverseGenerator.Build(new UniverseGeneratorOptions { Seed = 2, Sectors = 64, Empires = 8 });
        var def = WorldBuilder.BuildDefault();
        Assert.True(big.Rules.MaxMiners / (float)def.Rules.MaxMiners > 1.4f * big.Rules.MaxTraders / def.Rules.MaxTraders, $"{big.Rules.MaxMiners}/{big.Rules.MaxTraders}");
    }
}
