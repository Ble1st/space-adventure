using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Tests;

/// <summary>
/// Ausbau Punkt 18: Zufallsuniversum (<see cref="UniverseGenerator"/>). Jede erzeugte Welt läuft durch den normalen <see cref="WorldBuilder.Build"/> und muss
/// dieselben Prüfungen bestehen wie die Weltdatei (Sprungsektoren, Sonnen, Platzierung, Gürtel) — dazu Karte, Rohstoffe, Ketten, Determinismus, Speichern.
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
        var u = Make(seed, sectors);
        string ctx = $"Seed {seed}, {sectors} Sektoren";
        // Sektoren: N mit Toren + 1–2 torlose Sprungsektoren, jeder mit gültigem Kartennachbarn (Prüfregel der Weltquellen)
        var gated = u.Sectors.Values.Where(s => !JumpOnlySectors.Is(u, s)).ToList();
        var jump = u.Sectors.Values.Where(s => JumpOnlySectors.Is(u, s)).ToList();
        Assert.Equal(sectors, gated.Count);
        Assert.InRange(jump.Count, 1, 2);
        Assert.Null(JumpOnlySectors.Validate(u));
        Assert.All(jump, s => { Assert.Equal(new FactionId(0), s.Owner); Assert.Empty(s.Stations); Assert.True(s.Fields.Count >= 2, ctx); Assert.True(s.Nebula, ctx); Assert.NotEmpty(s.GasFields); });
        Assert.Equal(u.Sectors.Count, u.Sectors.Values.Select(s => s.MapPosition).Distinct().Count());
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
        // Grundausstattung: Werften (nicht in Sackgassen), Exportsenken an Planeten, Fraktionen mit HQ und Gebiet, Banditensitz, Piratenverstecke
        var yards = u.Stations.Values.Where(s => s.TypeKey == "shipyard").ToList();
        Assert.True(yards.Count >= 2, ctx);
        Assert.Contains(yards, y => u.Sectors[y.Sector].Gates.Count(g => !u.Gates[g].Wormhole) >= 2);
        Assert.All(u.Stations.Values.Where(s => ExportRules.ConfigOf(u, s) is not null), s => Assert.NotNull(u.Sectors[s.Sector].Planet));
        Assert.True(u.Stations.Values.Count(s => ExportRules.ConfigOf(u, s) is not null) >= 2, ctx);
        foreach (var f in u.NpcFactionIds().Where(f => !Bandits.IsEstablished(u, f)).Select(id => u.Factions[id]))
        {
            Assert.True(f.Territory.Count >= 2, $"{ctx}: {f.Name}");
            Assert.Contains(u.Stations.Values, st => st.TypeKey == "headquarters" && u.FactionOf(st) == f.Id);
        }
        Assert.Contains(u.Stations.Values, s => s.TypeKey == "bandit_seat");
        Assert.Equal(2, u.Stations.Values.Count(s => s.TypeKey == "pirate_hideout"));
        Assert.Contains(u.Sectors.Values, s => s.Owner.Value == 0 && !JumpOnlySectors.Is(u, s));   // herrenloser Grenzsektor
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
        // Startpakete: die drei regulären, jedes baut
        Assert.Equal(new[] { "fighter", "trader", "miner" }, UniverseGenerator.Generate(seed, sectors).Player.StartOptions.Select(o => o.Key).OrderBy(k => k == "fighter" ? 0 : k == "trader" ? 1 : 2));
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
        // die Weltbeschreibung ist bitgleich (JSON)
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(5, 13)), System.Text.Json.JsonSerializer.Serialize(UniverseGenerator.Generate(5, 13)));
    }

    [Fact]
    public void Standardwelt_Unberuehrt()
    {
        // der Generator verändert die eingebettete Standardwelt nicht (Inhalt wird neu geparst)
        var before = UniverseHash.Compute(WorldBuilder.BuildDefault());
        UniverseGenerator.Generate(3);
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
    public void UngueltigeOptionen_Werfen()
    {
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(1, UniverseGenerator.MinSectors - 1));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(1, UniverseGenerator.MaxSectors + 1));
        Assert.Throws<WorldFormatException>(() => UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = 1, JumpOnly = 3 }));
    }

    [Theory]
    [InlineData(11UL, 11)]
    [InlineData(31UL, 13)]
    public void Langlauf_20000Ticks_PreiseImZielbereich_KarteHaelt(ulong seed, int sectors)
    {
        var u = Make(seed, sectors);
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
}
