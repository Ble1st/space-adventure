using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Tests;

/// <summary>
/// Sektorgröße (Runde nach der Stationsabstand-Runde; Nutzerentscheidung „Kleiner: Spanne 4–11“, ≈ ×1,5): jeder Sektor hat einen eigenen, festen Maßstab in <see cref="SectorScales.Min"/>…<see cref="SectorScales.Max2"/>
/// (Runde 44: 3–8). Die Standardwelt hat die Werte einmal ausgewürfelt in der Weltdatei; das Zufallsuniversum würfelt sie je Welt aus dem Seed.
/// Ausgleich der Wirtschaft nur über Kapazität/Puffer/Zeitfenster/Flottengrenzen (Tempo gleich) — Werte siehe default-world.json und docs/STATIONEN.md.
/// </summary>
public class SektorgroesseTests
{
    /// <summary>Die Maßstäbe der Runde 44 je Sektor-Id (Stand vor dieser Runde).</summary>
    static readonly Dictionary<int, float> Runde44 = new()
    {
        [1] = 5.0f, [2] = 5.7f, [3] = 7.3f, [4] = 3.9f, [5] = 4.1f, [6] = 3.1f, [7] = 3.6f, [8] = 3.0f, [9] = 3.8f, [10] = 5.6f, [11] = 7.9f, [12] = 4.4f,
    };

    // Die neuen Ausgleichswerte der Weltdatei (zum Erkennen beim Zurücknehmen; Werte aus der Messreihe, docs/STATIONEN.md „Sektorgröße ×2“)
    internal const int NeuMaxTraders = 130, NeuMaxMiners = 105, NeuExportDelay = 600, NeuEscortMin = 300, NeuFounderMin = 6;
    internal const float NeuOverstock = 3.0f, NeuExpandCredits = 6500f, NeuInputTarget = 45f;
    internal const float NeuRaidReach = 525f, NeuPoliceRange = 900f, NeuRecipeStock = 225f, NeuExportTarget = 7000f;

    /// <summary>
    /// Ältere, auf die Maßstäbe der Runde 44 kalibrierte Tests: Standardwelt wie vor der Runde „Sektorgröße ×2“ (Maßstäbe und alle Ausgleichswerte zurück).
    /// Wird von <see cref="TestWorlds.Def"/> und als erste Zeile der Rücknahmekette (<see cref="Runde44ScaleTests.RevertRunde44"/>) aufgerufen; die Umgebungsvariable
    /// <c>SPACESIM_SECTORS=v2</c> lässt <see cref="TestWorlds.Def"/> die neuen Werte behalten (Messhilfe).
    /// </summary>
    internal static void RevertSektorgroesse(WorldDef def)
    {
        def.Rules ??= new EconomyRules();
        foreach (var sd in def.Sectors) if (Runde44.TryGetValue(sd.Id, out var s) && sd.Scale > 1f) sd.Scale = s;
        var r = def.Rules;
        if (r.MaxTraders == NeuMaxTraders) r.MaxTraders = 80;
        if (r.MaxMiners == NeuMaxMiners) r.MaxMiners = 65;
        if (r.RaidReach == NeuRaidReach) r.RaidReach = 350f;
        if (r.PoliceResponseRange == NeuPoliceRange) r.PoliceResponseRange = 600f;
        if (r.RecipeStockTarget == NeuRecipeStock) r.RecipeStockTarget = 150f;
        if (r.ExportDelayTicks == NeuExportDelay) r.ExportDelayTicks = 800;
        if (r.EscortMinRemainingTicks == NeuEscortMin) r.EscortMinRemainingTicks = 200;
        if (r.OverstockFactor == NeuOverstock) r.OverstockFactor = 2.5f;
        if (r.FleetExpandCredits == NeuExpandCredits) r.FleetExpandCredits = 4000f;
        foreach (var t in def.StationTypes)
        {
            if (t.ModuleFactory is { } mf && mf.InputTarget == NeuInputTarget)
            {
                mf.InputTarget = 20f;
                if (mf.Ticks == 12 && mf.Target == 8f) { mf.Ticks = 20; mf.Target = 5f; }
            }
            if (t.Key == "shipyard" && t.Stocks is { } ys && ys.TryGetValue("reactor_mk1", out var rs) && rs[0] == 12f) ys["reactor_mk1"] = new[] { 5f, 5f };
        }
        foreach (var t in def.StationTypes) if (t.Export is { } ex && ex.TargetValue == NeuExportTarget) ex.TargetValue = 5000f;
        // Gründerflotte: nur halbieren, solange sie noch die verdoppelte ist (Händler 102 gegen 51) — der Aufruf ist von mehreren Ketten aus mehrfach möglich
        if (def.Ships.Where(g => g.Role == "trader").Sum(g => g.Count) >= 100)
            foreach (var g in def.Ships) if (g.Role is "trader" or "miner" && g.Count % 2 == 0 && g.Count >= NeuFounderMin) g.Count /= 2;
        // Treibstoffverbrauch je Strecke: in der neuen Weltdatei halbiert (Wege ×2,3 bei gleichem Tempo — der Spritpreis je Fahrt bleibt), hier wieder verdoppelt
        if (def.Modules.FirstOrDefault(m => m.Key == "chem_engine_s")?.Stats is { } cs && cs.TryGetValue("fuelUse", out var fu) && fu < 0.00075f)
            foreach (var m in def.Modules) if (m.Stats.TryGetValue("fuelUse", out var v)) m.Stats["fuelUse"] = v * 2f;
    }

    static WorldDef NeueWelt() => WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());

    [Fact]
    public void Standardwelt_JederSektorEigenerMassstabInDerSpanne()
    {
        var def = NeueWelt();
        Assert.Equal(12, def.Sectors.Count);
        foreach (var sd in def.Sectors)
            Assert.InRange(sd.Scale, SectorScales.Min, SectorScales.Max2);
        Assert.True(def.Sectors.Select(s => s.Scale).Distinct().Count() >= def.Sectors.Count - 1);   // praktisch alle verschieden (Wurf mit einer Nachkommastelle: Aurelia und Abgrund beide 4,2)
        float mean = def.Sectors.Average(s => s.Scale);
        Assert.InRange(mean, 6.5f, 8.5f);   // etwa ×1,5 gegenüber dem Mittelwert 4,9 der Runde 44
        // Die Spanne wird auch genutzt: kleinster und größter Sektor liegen weit auseinander
        Assert.True(def.Sectors.Max(s => s.Scale) - def.Sectors.Min(s => s.Scale) > 5f);
        // gegenüber Runde 44 im Mittel mindestens ×1,3
        Assert.True(mean > 1.3f * Runde44.Values.Average());
    }

    [Fact]
    public void Standardwelt_WuerfelProtokoll_Reproduzierbar()
    {
        // Dokumentiert in SectorScales: Python random.Random(4411).uniform(4, 11), eine Nachkommastelle, in Sektorreihenfolge — hier mit dem
        // festen Ergebnis geprüft (der Wurf selbst ist ein einmaliges Werkzeug, keine Laufzeitregel).
        var erwartet = new[] { 4.9f, 8.6f, 7.3f, 5.1f, 9.5f, 5.3f, 10.0f, 4.2f, 10.4f, 6.9f, 4.2f, 9.7f };
        Assert.Equal(erwartet, NeueWelt().Sectors.OrderBy(s => s.Id).Select(s => s.Scale).ToArray());
    }

    [Fact]
    public void Standardwelt_KarteZusammenhaengend_UndBautMitDenNeuenMassstaeben()
    {
        var u = WorldBuilder.Build(NeueWelt(), 5);
        foreach (var s in u.Sectors.Values) Assert.True(s.Scale >= SectorScales.Min, s.Name);
        var gated = u.Sectors.Values.Where(s => u.Gates.Values.Any(g => g.Sector == s.Id)).ToList();
        Assert.True(gated.Count >= 11);
        foreach (var a in gated) foreach (var b in gated) Assert.True(u.FindRoute(a.Id, b.Id) is not null, $"{a.Name} → {b.Name}");
        foreach (var s in u.Sectors.Values) Assert.True(s.Extent > 60f);
    }

    [Fact]
    public void Standardwelt_NeuerMassstab_MachtDieWegeLaenger()
    {
        var neu = WorldBuilder.Build(NeueWelt(), 5);
        var altDef = NeueWelt(); RevertSektorgroesse(altDef);
        var alt = WorldBuilder.Build(altDef, 5);
        float Mean(Universe u) => (float)u.Gates.Values.Where(g => u.Stations.Values.Any(s => s.Sector == g.Sector)).Average(g => Vec2.Distance(g.Position, u.Stations.Values.First(s => s.Sector == g.Sector).Position));
        Assert.True(Mean(neu) > 1.3f * Mean(alt), $"{Mean(alt)} → {Mean(neu)}");
    }

    [Fact]
    public void Standardwelt_StationsabstandZielLueckeErreicht_AuchInDichtenSektoren()
    {
        // „Zusammenspiel mit dem Stationsabstand“: Die Lücke (Rumpfkante zu Rumpfkante) ist in Weltmetern fest; mit dem doppelten Maßstab erreichen auch Delta/Vesta
        // ihre Ziel-Lücke (vorher 82/84 von 200). Größere Stationen (XS/Kleinstationen, Baustellen) ausgenommen.
        var def = NeueWelt();
        var u = WorldBuilder.Build(def, 5);
        float want = u.Rules.StartStationGap;
        var small = new List<string>();
        foreach (var s in u.Sectors.Values)
        {
            var st = s.Stations.Select(id => u.Stations[id]).Where(x => u.StationTypes[x.TypeKey].Size != StationSize.XS && x.Site is null).ToList();
            float min = float.MaxValue;
            for (int i = 0; i < st.Count; i++) for (int j = i + 1; j < st.Count; j++)
                min = MathF.Min(min, Vec2.Distance(st[i].Position, st[j].Position) - st[i].Radius - st[j].Radius);
            if (st.Count > 1 && min < want - 1f && !st.Any(x => x.TypeKey.Contains("hideout"))) small.Add($"{s.Name} {min:0}");
        }
        Assert.True(small.Count == 0, "Sektoren unter der Ziel-Lücke " + want + ": " + string.Join(", ", small));
    }

    [Fact]
    public void Weltpruefung_MassstabBis20Erlaubt_DarueberFehler()
    {
        var def = NeueWelt(); def.Sectors[0].Scale = 20f;
        WorldBuilder.Build(def, 1);
        var bad = NeueWelt(); bad.Sectors[0].Scale = 20.1f;
        var ex = Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(bad, 1));
        Assert.Contains("1 und 20", ex.Message);
    }

    [Fact]
    public void Zuruecknehmen_GibtRunde44Zurueck()
    {
        var def = NeueWelt(); RevertSektorgroesse(def);
        foreach (var sd in def.Sectors) Assert.Equal(Runde44[sd.Id], sd.Scale);
        Assert.Equal(80, def.Rules!.MaxTraders);
        Assert.Equal(65, def.Rules.MaxMiners);
        Assert.Equal(350f, def.Rules.RaidReach);
        Assert.Equal(800, def.Rules.ExportDelayTicks);
        Assert.Equal(2.5f, def.Rules.OverstockFactor);
        Assert.Equal(20f, def.StationTypes.First(s => s.Key == "drive_works").ModuleFactory!.InputTarget);
        Assert.Equal(20, def.StationTypes.First(s => s.Key == "drive_works").ModuleFactory!.Ticks);
        Assert.Equal(5f, def.StationTypes.First(s => s.Key == "shipyard").Stocks!["reactor_mk1"][0]);
        Assert.Equal(51, def.Ships.Where(g => g.Role == "trader").Sum(g => g.Count));
    }

    [Fact]
    public void Zuruecknehmen_Standardwelt20000_BitgleichMitDemStandVorDerRunde()
    {
        // Der Hash der Standardwelt (Balance-Werkzeug, 20 000 Ticks) vor „Sektorgröße ×2“ (Stand 05bcc53) — mit der Rücknahme wieder derselbe
        var def = NeueWelt(); RevertSektorgroesse(def); KampfdynamikTests.RevertCombatDynamics(def);
        // seit 05bcc53 dazugekommene Regeln ebenfalls zurück (sonst misst der Test die anderen Pakete mit)
        TestWorlds.RevertWaterStart(def); AbweichendeAusruestungTests.RevertShipVariants(def); FahrgastLinienTests.RevertPassengers(def);
        SpalterNahTests.RevertSplitRange(def); RegierungsunterhaltTests.RevertWelleS(def); BaustellenAndockTests.RevertSiteNoDock(def);
        Fehlerrunde2Tests.RevertFehlerrunde2(def);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 20000);
        Assert.Equal(0x0688B23C048BF5EFUL, SpaceSim.Core.Diagnostics.UniverseHash.Compute(u));
    }

    public static IEnumerable<object[]> Seeds() => Enumerable.Range(1, 12).Select(i => new object[] { (ulong)(i * 104729 + 17) });

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Zufallsuniversum_MassstaebeInDerSpanne_Verschieden_BautUndZusammenhaengend(ulong seed)
    {
        var o = new UniverseGeneratorOptions { Seed = seed, Sectors = 16, JumpOnly = 2 };
        var u = UniverseGenerator.Build(o);
        var gated = u.Sectors.Values.Where(s => u.Gates.Values.Any(g => g.Sector == s.Id)).ToList();
        Assert.NotEmpty(gated);
        foreach (var s in u.Sectors.Values)
        {
            bool jump = !gated.Contains(s);
            Assert.InRange(s.Scale, jump ? SectorScales.JumpMin : SectorScales.Min, jump ? SectorScales.JumpMax : SectorScales.Max2);
        }
        // „RNG pro Sektor“: die Werte unterscheiden sich (bei 16 Sektoren, eine Nachkommastelle, praktisch nie weniger als 12 verschiedene)
        Assert.True(u.Sectors.Values.Select(s => s.Scale).Distinct().Count() >= 12, string.Join(",", u.Sectors.Values.Select(s => s.Scale)));
        Assert.True(u.Sectors.Values.Max(s => s.Scale) - u.Sectors.Values.Min(s => s.Scale) > 3f);
        foreach (var a in gated) foreach (var b in gated) Assert.True(u.FindRoute(a.Id, b.Id) is not null, $"{a.Name} → {b.Name}");
    }

    [Fact]
    public void Zufallsuniversum_AnderesSeedAndereMassstaebe_GleichesSeedGleiche()
    {
        float[] S(ulong seed) => UniverseGenerator.Generate(new UniverseGeneratorOptions { Seed = seed, Sectors = 12 }).Sectors.Select(s => s.Scale).ToArray();
        Assert.Equal(S(5), S(5));
        Assert.NotEqual(S(5), S(6));
    }

    [Fact]
    public void Kopfgeldangebot_MitHoherSchiffsnummer_GiltNichtAlsAbgelaufen()
    {
        // Befund aus dem Selbsttest 42: „target“ ist beim Kopfgeld eine Schiffsnummer; OfferStale hielt sie für eine Station und
        // erklärte jedes Angebot für abgelaufen, sobald es keine Station mit dieser Nummer gab (mehr Schiffe → höhere Nummern).
        var u = WorldBuilder.Build(NeueWelt(), 5);
        var st = u.Stations.Values.First();
        var o = new MissionOffer { Type = BountyMission.KeyId, At = st.Id };
        o.Args["target"] = "99999";
        Assert.False(SpaceSim.Core.Missions.MissionRules.OfferStale(u, o));
        var d = new MissionOffer { Type = DeliveryMission.KeyId, At = st.Id };
        d.Args["target"] = "99999";
        Assert.True(SpaceSim.Core.Missions.MissionRules.OfferStale(u, d));   // Lieferung: das Ziel ist eine Station und fehlt
    }
}
