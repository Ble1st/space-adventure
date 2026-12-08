using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Ausbau Punkt 7 (docs/FORSCHUNG.md „Forschung Ausbau“): zwölf neue Projekte (Forschungsrezepte, Medizin mit Pharmalabor, Boni Schild/Werft/Bohren/Nachladen),
/// Frühzugang ab 25 % Mitfinanzierung (6000 Ticks vor dem Abschluss) und Rückschritt beim Verlust der letzten Forschungsstation.
/// </summary>
public class ForschungAusbauTests
{
    /// <summary>Schaltet den Ausbau ab — der WorldBuilder nimmt Medizin, Pharmalabor und die neuen Projekte heraus (Welt wie vorher).</summary>
    internal static void RevertResearchExpansion(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.ResearchExpansion = false;
        r.ResearchEarlyAccess = false;
        r.ResearchRegression = false;
        ResearchExpansionContent.Strip(def);   // sofort, nicht erst im Weltaufbau: spätere Rücknahmen (Banditen, Luxusexport) prüfen maxStations auf den alten Wert
    }

    static readonly FactionId Union = new(1);

    static Universe World(Action<WorldDef>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def);
        return WorldBuilder.Build(def);
    }

    static ResearchProject P(Universe u, string key) => u.Research.Get(key)!;

    static void Complete(Universe u, FactionId f, string key) => Research.AddPoints(u, u.Factions[f], P(u, key), P(u, key).Points);

    static Station ResearchStation(Universe u, FactionId f) => Research.StationsOf(u, f).First();

    [Fact]
    public void Schalter_CodeAus_WeltAn_AusNimmtInhalteHeraus()
    {
        var rules = new EconomyRules();
        Assert.False(rules.ResearchExpansion); Assert.False(rules.ResearchEarlyAccess); Assert.False(rules.ResearchRegression);
        var on = World();
        Assert.True(on.Rules.ResearchExpansion && on.Rules.ResearchEarlyAccess && on.Rules.ResearchRegression);
        Assert.Equal(25, on.Research.Count);
        Assert.NotNull(on.FindGood("medicine"));
        Assert.Contains(on.Stations.Values, s => s.TypeKey == "pharma_lab");

        var off = World(RevertResearchExpansion);
        Assert.Equal(13, off.Research.Count);
        Assert.Null(off.FindGood("medicine"));
        Assert.DoesNotContain(off.Stations.Values, s => s.TypeKey == "pharma_lab");
        Assert.Empty(off.Research.Recipes);
        Assert.Equal(on.Rules.MaxStations - 1, off.Rules.MaxStations);   // Bau-Spielraum wie vorher
        Assert.DoesNotContain(off.Stations.Values.SelectMany(s => s.Market.Keys), g => off.Goods[g].Key == "medicine");
    }

    [Fact]
    public void Abgeschaltet_GleicherHashWieWeltOhneAusbau_SystemTutNichts()
    {
        var a = World(RevertResearchExpansion);
        var b = World(d => { RevertResearchExpansion(d); ResearchExpansionContent.Strip(d); });
        new SimulationRunner().Run(a, 1500); new SimulationRunner().Run(b, 1500);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
        Assert.All(a.Stations.Values, s => Assert.All(s.Production, r => Assert.Null(r.Research)));
        Assert.Null(a.ResearchAccess);
    }

    [Fact]
    public void Inhalt_Medizin_Kette_und_Projekte()
    {
        var u = World();
        var med = u.FindGood("medicine")!;
        Assert.Equal("end", med.Category);
        // Hersteller Pharmalabor, Abnehmer Kolonien und Exportsenken
        Assert.Contains(u.StationTypes["pharma_lab"].Recipes, r => r.Outputs.ContainsKey(med.Id));
        Assert.Contains(u.StationTypes["colony"].Recipes, r => r.Inputs.ContainsKey(med.Id) && r.Outputs.Count == 0);
        Assert.All(u.StationTypes.Values.Where(t => t.Export is not null), t => Assert.Contains(med.Id, t.Export!.Goods));
        // fünf Forschungsrezepte auf Pharmalabor, Farm, Stahlwerk, Elektronikfabrik, Werft — je mit Freischaltung „recipe:“
        Assert.Equal(new[] { "pharma_lab", "farm", "steelworks", "electronics_fab", "shipyard" }, u.Research.Recipes.Select(r => r.StationType));
        foreach (var rr in u.Research.Recipes)
            Assert.Equal(rr.Project, u.Research.LockOf(UnlockKind.Recipe, rr.Key)!.Key);
        // Boni erreichen genau die Obergrenze 0,3
        foreach (var key in new[] { "mining", "reload", "shieldRegen" })
            Assert.Equal(0.3f, u.Research.Projects.Sum(p => p.Effects.GetValueOrDefault(key)), 4);
        Assert.Equal(0.2f, u.Research.Projects.Sum(p => p.Effects.GetValueOrDefault("shield")), 4);
        Assert.Equal(0.2f, u.Research.Projects.Sum(p => p.Effects.GetValueOrDefault("shipPrice")), 4);
    }

    [Theory]
    [InlineData("stationType", "nirgendwo", "unbekannt")]
    [InlineData("good", "luxury_goods", "führt der Typ")]
    [InlineData("module", "reactor_mk1", "führt der Typ")]
    public void Weltdatei_PrueftForschungsrezepte(string what, string value, string msg)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var rd = def.Research.First(p => p.Key == "hydroponics").Recipes[0];
        if (what == "stationType") rd.StationType = value;
        else rd.Out = new() { [value] = 1 };
        var ex = Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(def));
        Assert.Contains(msg, ex.Message);
    }

    [Fact]
    public void Forschungsrezept_NurBeiDerFraktion_vorn_undWirkt()
    {
        var u = World();
        new SimulationRunner().Run(u, 10);
        var farm = u.StationsById().First(s => s.TypeKey == "farm" && Research.TechOf(u, s) is { } f && u.IsNpcFaction(f));
        var f = Research.TechOf(u, farm)!.Value;
        var other = u.StationsById().First(s => s.TypeKey == "farm" && Research.TechOf(u, s) != f);
        Assert.All(farm.Production, r => Assert.Null(r.Research));

        Complete(u, f, "hydroponics");
        ResearchRecipes.Sync(u);
        Assert.Equal("farm_hydroponics", farm.Production[0].Research);
        Assert.Equal(2, farm.Production.Count);
        Assert.All(other.Production, r => Assert.Null(r.Research));
        Assert.Contains("Hydrokultur", ResearchRecipes.NamesOn(u, farm));

        // Wirkung: ohne Wasser erzeugt die Farm Nahrung aus Energie
        var water = u.FindGood("water")!.Id; var food = u.FindGood("food")!.Id; var energy = u.FindGood("energy")!.Id;
        farm.Market[water].Amount = 0f; farm.Market[food].Amount = 0f; farm.Market[energy].Amount = 100f;
        new SimulationRunner().Run(u, 10);
        Assert.True(farm.Market[food].Amount >= 1f, $"Nahrung {farm.Market[food].Amount}");

        // Tech-Stand ohne das Projekt (z. B. nach einer Eroberung) → Rezept wieder weg, Grundrezept bleibt
        u.Factions[f].Research.Completed.Remove("hydroponics");
        ResearchRecipes.Sync(u);
        Assert.All(farm.Production, r => Assert.Null(r.Research));
        Assert.Single(farm.Production);
    }

    [Fact]
    public void Boni_SchildUndWerftpreis()
    {
        var u = World();
        new SimulationRunner().Run(u, 1);
        var ship = u.ShipsById().First(s => s.HasModel && u.FactionOf(s) == Union && s.Stats.Shield > 0f);
        float shield = ship.Stats.Shield;
        Complete(u, Union, "fusion_mk3"); Complete(u, Union, "shield_matrix");
        Complete(u, Union, "shield_lattice");
        Assert.Equal(shield * 1.1f, ship.Stats.Shield, 3);

        var yard = u.StationsById().First(s => s.TypeKey == "shipyard" && Research.TechOf(u, s) == Union);
        var needs = new List<MaterialNeed> { new(u.FindGood("steel")!.Id, 10f) };
        float before = ShipPurchase.Price(u, yard, needs, 0.05f);
        Complete(u, Union, "yard_logistics");
        Assert.Equal(before * 0.9f, ShipPurchase.Price(u, yard, needs, 0.05f), 2);
        var foreignYard = u.StationsById().First(s => s.TypeKey == "shipyard" && Research.TechOf(u, s) != Union);
        Assert.Equal(1f, ResearchEffects.YardFactor(u, foreignYard));
    }

    /// <summary>Union forscht an Tiefbau-Schürfer (5000 FP, Voraussetzungen erfüllt), der Spieler steht an ihrer Forschungsstation.</summary>
    static (Universe U, Station St, Ship Ship, ResearchService Svc) FundSetup(float progress = 0f)
    {
        var u = World();
        new SimulationRunner().Run(u, 1);
        Complete(u, Union, "fusion_mk3"); Complete(u, Union, "precision_lasers");
        var state = u.Factions[Union].Research;
        state.Current = "deep_mining"; state.Commissioned = true;
        if (progress > 0f) state.Progress["deep_mining"] = progress;
        var st = ResearchStation(u, Union);
        var ship = u.Ships[u.PlayerShip];
        u.WalletOf(ship).Credits = 1_000_000f;
        return (u, st, ship, new ResearchService());
    }

    static void Fund(Universe u, Station st, Ship ship, ResearchService svc, params int[] amounts)
    {
        foreach (var a in amounts) Assert.True(svc.Execute(u, st, ship, new ServiceRequest($"fund:{a}", default, 0f)).Success);
    }

    [Fact]
    public void Fruehzugang_AbViertelAnteil_6000TickVorAbschluss()
    {
        var (u, st, ship, svc) = FundSetup();
        var p = P(u, "deep_mining");
        float rate = ResearchAccess.Rate(u, Union);
        Assert.True(rate > 0f);
        // 24 % reichen nicht: 10000 + 2000 + 2000 + 2000 Cr = 800 FP von 5000 → nicht freigeschaltet, auch nicht später
        Fund(u, st, ship, svc, 10000, 2000, 2000, 2000);
        Assert.Equal(800f, ResearchAccess.PlayerPoints(u, Union, "deep_mining"), 2);
        Assert.Null(ResearchAccess.TicksUntil(u, Union, p));
        // auf 26 %: 10000 Cr = 500 FP → 1300 FP; Rest 3700 FP bei Nennrate
        Fund(u, st, ship, svc, 10000);
        float left = p.Points - u.Factions[Union].Research.Progress.GetValueOrDefault("deep_mining");
        long eta = (long)MathF.Ceiling(left / rate);
        Assert.Equal(eta, ResearchAccess.EtaTicks(u, Union, p));
        long expect = Math.Max(0L, eta - u.Rules.ResearchEarlyAccessTicks);
        Assert.Equal(expect, ResearchAccess.TicksUntil(u, Union, p));
        Assert.Equal(expect == 0, ResearchAccess.PlayerHas(u, "deep_mining"));
        Assert.Contains("26 %", ResearchAccess.Line(u, Union));

        // Rest unter Nennrate × 6000 → Freigabe beim nächsten Abgleich; Union selbst hat es noch nicht
        u.Factions[Union].Research.Progress["deep_mining"] = p.Points - rate * u.Rules.ResearchEarlyAccessTicks + 1f;
        var granted = new List<ResearchEarlyAccessGranted>();
        u.Events.Raised += e => { if (e is ResearchEarlyAccessGranted g) granted.Add(g); };
        ResearchAccess.Check(u);
        Assert.Single(granted);
        Assert.True(ResearchAccess.PlayerHas(u, "deep_mining"));
        Assert.False(u.Factions[Union].Research.IsCompleted("deep_mining"));
        Assert.True(u.Factions[u.PlayerFaction!.Value].Research.IsCompleted("deep_mining"));
        ResearchAccess.Check(u);
        Assert.Single(granted);   // nur einmal
        Assert.Contains("erhalten", ResearchAccess.Line(u, Union));
    }

    [Fact]
    public void Fruehzugang_SpielerKauftGesperrtesModellBeiFremderWerft_KiNicht()
    {
        var (u, st, ship, svc) = FundSetup(progress: 3000f);
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard" && Research.TechOf(u, s) == Union);
        Assert.NotNull(ShipDealerService.Quote(u, yard, ship, "excavator")!.Locked);
        Fund(u, st, ship, svc, 10000, 10000, 10000);   // 1500 FP = 30 %, Rest ≤ 6000 Ticks Nennrate → sofort
        Assert.True(ResearchAccess.PlayerHas(u, "deep_mining"));
        Assert.Null(ShipDealerService.Quote(u, yard, ship, "excavator")!.Locked);
        // eine KI am selben Ort bleibt gesperrt (die Werft-Fraktion hat es nicht)
        var npc = u.ShipsById().First(s => !s.IsPlayer && s.Owner != u.PlayerActor);
        Assert.NotNull(ShipDealerService.Quote(u, yard, npc, "excavator")!.Locked);
        // Schalter aus: kein Frühzugang über fremde Werften
        u.Rules.ResearchEarlyAccess = false;
        Assert.NotNull(ShipDealerService.Quote(u, yard, ship, "excavator")!.Locked);
    }

    [Fact]
    public void Fruehzugang_SpaetestensMitAbschlussDerFraktion_NurMitAnteil()
    {
        var (u, st, ship, svc) = FundSetup();
        Fund(u, st, ship, svc, 10000, 10000, 10000);   // 1500 FP = 30 %
        Complete(u, Union, "deep_mining");
        ResearchAccess.Check(u);
        Assert.True(ResearchAccess.PlayerHas(u, "deep_mining"));

        var (u2, st2, ship2, svc2) = FundSetup();
        Fund(u2, st2, ship2, svc2, 2000);   // 100 FP = 2 %
        Complete(u2, Union, "deep_mining");
        ResearchAccess.Check(u2);
        Assert.False(ResearchAccess.PlayerHas(u2, "deep_mining"));
    }

    [Fact]
    public void Rueckschritt_LetzteForschungsstationWeg_HalberFortschritt()
    {
        var u = World();
        new SimulationRunner().Run(u, 1);
        var state = u.Factions[Union].Research;
        state.Current = "fusion_mk3"; state.Progress["fusion_mk3"] = 1000f;
        var events = new List<ResearchRegressed>();
        u.Events.Raised += e => { if (e is ResearchRegressed r) events.Add(r); };
        var runner = new SimulationRunner();
        runner.Run(u, 1);   // Ereignis-Hörer anmelden
        float before = state.Progress["fusion_mk3"];
        int done = state.Completed.Count;
        var stations = Research.StationsOf(u, Union).ToList();
        Assert.Single(stations);
        Departures.RemoveStation(u, stations[0], DepartureReason.Destroyed, "test");
        Assert.Single(events);
        Assert.Equal(before * 0.5f, state.Progress["fusion_mk3"], 2);
        Assert.Equal(before * 0.5f, events[0].Lost, 2);
        Assert.Equal(done, state.Completed.Count);   // Abgeschlossenes bleibt
    }

    [Fact]
    public void Rueckschritt_MitZweiterStation_Nicht_und_Schalter()
    {
        var u = World();
        new SimulationRunner().Run(u, 1);
        var state = u.Factions[Union].Research;
        state.Current = "fusion_mk3"; state.Progress["fusion_mk3"] = 1000f;
        var other = Research.StationsOf(u, new FactionId(2)).First();
        // zweite Station für die Union: die Station der Gilde wird ihr übertragen
        StationOwnership.Transfer(u, other, new ActorId(Union.Value), "test");
        var runner = new SimulationRunner();
        runner.Run(u, 1);
        float have = state.Progress["fusion_mk3"];
        Departures.RemoveStation(u, Research.StationsOf(u, Union).First(), DepartureReason.Destroyed, "test");
        Assert.Equal(have, state.Progress["fusion_mk3"]);
        // Schalter aus: auch der Verlust der letzten bleibt ohne Folgen
        u.Rules.ResearchRegression = false;
        Departures.RemoveStation(u, Research.StationsOf(u, Union).First(), DepartureReason.Destroyed, "test");
        Assert.Equal(have, state.Progress["fusion_mk3"]);
    }

    [Fact]
    public void Rueckschritt_NieUnterNull_OhneFortschrittNichts()
    {
        var u = World();
        u.Rules.ResearchRegressionShare = 1.5f;   // wird auf 1 begrenzt
        var state = u.Factions[Union].Research;
        state.Current = "fusion_mk3"; state.Progress["fusion_mk3"] = 40f;
        ResearchRegression.Regress(u, Union);
        Assert.False(state.Progress.ContainsKey("fusion_mk3"));
        ResearchRegression.Regress(u, Union);   // nichts mehr zu verlieren
        Assert.False(state.Progress.ContainsKey("fusion_mk3"));
    }

    [Fact]
    public void Speichern_Laden_Bitgleich_MitRezeptUndFruehzugang()
    {
        var (u, st, ship, svc) = FundSetup(progress: 1000f);
        Fund(u, st, ship, svc, 10000, 10000, 10000);
        Complete(u, Union, "hydroponics"); Complete(u, Union, "blast_furnace");
        new SimulationRunner().Run(u, 20);
        Assert.Contains(u.Stations.Values, s => s.Production.Any(r => r.Research is not null));
        Assert.NotNull(u.ResearchAccess);
        var (v, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.Equal(u.Research.Recipes.Count, v.Research.Recipes.Count);
        Assert.Equal(ResearchAccess.PlayerPoints(u, Union, "deep_mining"), ResearchAccess.PlayerPoints(v, Union, "deep_mining"));
        new SimulationRunner().Run(u, 400); new SimulationRunner().Run(v, 400);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Determinismus_GleicherSeedGleicherHash()
    {
        var a = World(); var b = World();
        Complete(a, Union, "hydroponics"); Complete(b, Union, "hydroponics");
        new SimulationRunner().Run(a, 1500); new SimulationRunner().Run(b, 1500);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(b));
    }
}
