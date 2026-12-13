using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Welle K: Revanchekrieg mit Wirkung (Zweifrontenkrieg, Verbündete, Groll nach Eingliederung, Mindestdauer und teurer Tribut), Fiskalbremse der
/// Spielerkasse, keine Neubauten dauerhaft unrentabler Stationstypen (Farm-Schleife), Meldungstexte zu Sektorwechseln und leeren Sammelbefehlen.
/// </summary>
public class WelleKTests
{
    readonly ITestOutputHelper _out;
    public WelleKTests(ITestOutputHelper o) => _out = o;

    /// <summary>Welle K zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleK(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.RevengeDuringPlayerWar = false;
        r.RevengeCountsAllies = false;
        r.RevengeAnnexGrievance = 0f;
        r.RevengeMinTicks = 0;
        r.RevengeTributeFactor = 1f;
        r.RevengeTributeWalletShare = 0f;
        r.RevengeWarStrengthRatio = 1f;   // Welle-J-Wert
        r.PlayerFiscalBrake = false;
        r.BuildSkipUnprofitableType = false;
        r.PlayerStationsNoInvest = false;
    }

    static readonly FactionId Union = new(1), Guild = new(2), Montan = new(3);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.InfluenceFullStations = 0;
        TuermeRaketenPolizeiTests.RevertTuermeRaketenPolizei(def);   // gesetzlose Ziele: ältere Wellen prüfen die alte Fahndungsregel
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 0f;
        return u;
    }

    static FactionId Me(Universe u) => u.PlayerFaction!.Value;

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    static Universe Roundtrip(Universe u) => SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;

    static Station PlayerStation(Universe u, SectorId sector, string typeKey)
    {
        var sec = u.Sectors[sector];
        var t = u.StationTypes[typeKey];
        var spot = Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), t.Radius, t.Radius + 25f, 300f * MathF.Max(1f, sec.Scale))
            ?? throw new InvalidOperationException("kein Platz");
        var st = StationFactory.Create(u, u.NewStationId(), t, StationFactory.BuiltName(u, t, sector), sector, spot, u.PlayerActor);
        u.AddStation(st);
        return st;
    }

    static void TakeSector(Universe u, Sector sec)
    {
        for (int i = 0; i < 8 && sec.Owner != Me(u); i++)
        {
            PlayerStation(u, sec.Id, "sector_hq");
            SectorControl.Update(u, sec);
        }
        Assert.Equal(Me(u), sec.Owner);
    }

    /// <summary>Spieler nimmt der Union zwei Sektoren ab (Groll 1) und hat eine Kampfflotte, die viel stärker ist als die Union.</summary>
    static Universe AngryUnion(Action<EconomyRules>? tweak = null)
    {
        var u = World(tweak);
        var secs = u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).ToList();
        TakeSector(u, secs[0]); TakeSector(u, secs[1]);
        u.Actors[Union].Treasury.Credits = 5_000_000f;
        return u;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.RevengeDuringPlayerWar); Assert.False(c.RevengeCountsAllies); Assert.Equal(0f, c.RevengeAnnexGrievance); Assert.Equal(0, c.RevengeMinTicks);
        Assert.Equal(1f, c.RevengeTributeFactor); Assert.Equal(0f, c.RevengeTributeWalletShare); Assert.False(c.PlayerFiscalBrake); Assert.False(c.BuildSkipUnprofitableType);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.RevengeDuringPlayerWar); Assert.True(r.RevengeCountsAllies); Assert.Equal(0.5f, r.RevengeAnnexGrievance); Assert.Equal(4800, r.RevengeMinTicks);
        Assert.Equal(3f, r.RevengeTributeFactor); Assert.Equal(0.35f, r.RevengeWarStrengthRatio); Assert.True(r.PlayerFiscalBrake);   // Welle L: 0,35 statt 0,15
        Assert.True(r.BuildSkipUnprofitableType);
        RevertWelleK(def);
        Assert.False(r.RevengeDuringPlayerWar); Assert.False(r.PlayerFiscalBrake); Assert.False(r.BuildSkipUnprofitableType); Assert.Equal(1f, r.RevengeWarStrengthRatio);
    }

    /// <summary>Befund Test 21: „Spieler führt schon Krieg“ sperrte; jetzt Zweifrontenkrieg bis zur Grenze, darüber gesperrt.</summary>
    [Fact]
    public void Revanche_ZweifrontenkriegBisZurGrenze()
    {
        var u = AngryUnion();
        Wars.Declare(u, Guild, Me(u));
        Assert.Null(RevengeWar.Issue(u, Union));   // ein Krieg läuft — mit Welle K kein Hindernis
        u.Rules.RevengeMaxPlayerWars = 1;
        Assert.Contains("1 Kriege", RevengeWar.Issue(u, Union) ?? "");
        u.Rules.RevengeMaxPlayerWars = 2;
        u.Rules.RevengeDuringPlayerWar = false;
        Assert.Contains("schon Krieg", RevengeWar.Issue(u, Union) ?? "");
    }

    /// <summary>Befund Test 21: KI 50…300 gegen Spieler 870…1 270 — mit Anteil 1 nie; mit 0,15 und Verbündeten erklärt sie, Verbündete treten bei.</summary>
    [Fact]
    public void Revanche_Verbuendete_ZaehlenUndTretenBei()
    {
        var u = AngryUnion();
        float ai = Wars.Strength(u, Union);
        u.PlayerWallet.Credits = 2_000_000f;
        float me = Wars.Strength(u, Me(u));
        // Schwelle so, dass die Union allein knapp zu schwach ist, mit dem Verbündeten aber reicht
        Alliances.Form(u, Union, Montan);
        float both = RevengeK.Strength(u, Union);
        Assert.True(both > ai);
        u.Rules.RevengeWarStrengthRatio = (ai + both) * 0.5f / MathF.Max(1f, me);
        u.Rules.RevengeCountsAllies = false;
        Assert.Contains("schwach", RevengeWar.Issue(u, Union) ?? "");
        u.Rules.RevengeCountsAllies = true;
        Assert.Null(RevengeWar.Issue(u, Union));
        var ev = Capture(u);
        Assert.True(RevengeWar.Try(u));
        Assert.NotNull(Wars.Between(u, Union, Me(u)));
        Assert.NotNull(Wars.Between(u, Montan, Me(u)));
        Assert.Contains(ev, e => e is RevengeAllyJoined ra && ra.Ally == Montan && ra.Avenger == Union);
        Assert.True(Wars.Between(u, Montan, Me(u))!.Join);
    }

    /// <summary>Befund Flut-Lauf: Revanche sofort für ≈ 9 950 Cr Tribut beendet. Jetzt: Mindestdauer, danach dreifacher Tribut, mindestens 2 % der Kasse.</summary>
    [Fact]
    public void Revanche_MindestdauerUndTeurerTribut()
    {
        var u = AngryUnion();
        u.Rules.RevengeWarStrengthRatio = 0f;
        Assert.True(RevengeWar.Try(u));
        var w = Wars.Between(u, Union, Me(u))!;
        Assert.True(RevengeK.IsRevenge(u, w, Union));
        u.PlayerWallet.Credits = 5_000_000f;
        Assert.Contains("Revanchekrieg", Wars.PeaceIssue(u, Union) ?? "");
        Assert.Contains("Revanchekrieg", Wars.CeasefireIssue(u, Union) ?? "");
        // Tribut: Faktor und Kassenanteil (Rohwert über die Regel des normalen Kriegs)
        u.Rules.PlayerTributeOnlyIfAiAhead = false;
        u.Rules.RevengeTributeFactor = 1f; u.Rules.RevengeTributeWalletShare = 0f;
        float plain = Wars.TributeFor(u, w, Union);
        u.Rules.RevengeTributeFactor = 3f; u.Rules.RevengeTributeWalletShare = 0.02f;
        float rev = Wars.TributeFor(u, w, Union);
        _out.WriteLine($"Tribut normal {plain:0}, Revanche {rev:0}");
        Assert.True(plain > 0f);
        Assert.Equal(MathF.Max(plain * 3f, 5_000_000f * 0.02f), rev, 1);
        // nach der Mindestdauer verhandelbar
        u.Tick = w.Since + u.Rules.RevengeMinTicks + 1;
        Assert.DoesNotContain("Revanchekrieg", Wars.PeaceIssue(u, Union) ?? "");
        Wars.MakePeace(u, w, "test");
        Assert.False(u.WelleK is { } s && s.RevengeSince.ContainsKey(Union.Value));
    }

    /// <summary>Groll ging beim Eingliedern verloren — jetzt bekommen die übrigen Fraktionen Groll (Angst vor der Supermacht).</summary>
    [Fact]
    public void Eingliedern_WecktGrollBeiDenUebrigen()
    {
        var u = World();
        var ev = Capture(u);
        RevengeK.OnAnnexed(u, Montan);
        Assert.Equal(u.Rules.RevengeAnnexGrievance, RevengeWar.GrievanceOf(u, Union), 3);
        Assert.Equal(u.Rules.RevengeAnnexGrievance, RevengeWar.GrievanceOf(u, Guild), 3);
        Assert.Equal(0f, RevengeWar.GrievanceOf(u, Montan));
        Assert.Contains(ev, e => e is AnnexFearNoted { Factions: 2 });
        var off = World(r => r.RevengeAnnexGrievance = 0f);
        RevengeK.OnAnnexed(off, Montan);
        Assert.Equal(0f, RevengeWar.GrievanceOf(off, Union));
    }

    /// <summary>Kein Dauerkrieg: Groll wird verbraucht, Abklingzeit je Fraktion, höchstens eine Erklärung je Schritt.</summary>
    [Fact]
    public void Revanche_KeinDauerkrieg()
    {
        var u = AngryUnion(r => r.RevengeWarStrengthRatio = 0f);
        u.Actors[Guild].Treasury.Credits = 5_000_000f;
        WelleJState.Of(u).Grievance[Guild.Value] = 2f;
        Assert.True(RevengeWar.Try(u));
        Assert.Single(u.Wars, w => w.Involves(Me(u)) && !w.Join);   // höchstens einer je Schritt
        Assert.True(RevengeWar.Try(u));                                       // nächster Schritt: zweite Front
        Assert.False(RevengeWar.Try(u));                                      // Grenze 2 Kriege
        foreach (var w in u.Wars.ToList()) Wars.MakePeace(u, w, "test");
        u.Tick += u.Rules.PeaceCooldownTicks + 1;
        WelleJState.Of(u).Grievance[Union.Value] = 3f;
        Assert.Contains("Abklingzeit", RevengeWar.Issue(u, Union) ?? "");
    }

    [Fact]
    public void Revanche_SpeichernLaden_Bitgleich()
    {
        var u = AngryUnion(r => r.RevengeWarStrengthRatio = 0f);
        Assert.True(RevengeWar.Try(u));
        var back = Roundtrip(u);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(back));
        Assert.True(RevengeK.IsRevenge(back, Wars.Between(back, Union, Me(back))!, Union));
        var r1 = new SimulationRunner(); var r2 = new SimulationRunner();
        r1.Run(u, 300); r2.Run(back, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(back));
    }

    // ───────── K2: Fiskalbremse ─────────

    [Fact]
    public void Fiskalbremse_FaktorUndWirkung()
    {
        var u = World();
        u.Rules.PlayerFiscalRelative = false;   // Welle L: hier die festen Schwellen (relativ: WelleLTests)
        u.Rules.PlayerFiscalBrakeFrom = 1000f; u.Rules.PlayerFiscalBrakeTo = 3000f;
        u.PlayerWallet.Credits = 500f; Assert.Equal(1f, PlayerFiscal.Factor(u));
        u.PlayerWallet.Credits = 2000f; Assert.Equal(0.5f, PlayerFiscal.Factor(u), 3);
        u.PlayerWallet.Credits = 9000f; Assert.Equal(0f, PlayerFiscal.Factor(u));
        Assert.NotNull(PlayerFiscal.Line(u));
        u.Rules.PlayerFiscalBrake = false; Assert.Equal(1f, PlayerFiscal.Factor(u)); Assert.Null(PlayerFiscal.Line(u));
        u.Rules.PlayerFiscalBrake = true;
        // eigene Station über dem Betriebskapital: mit voller Bremse keine Abgabe — das Geld bleibt in der Station
        var st = PlayerStation(u, u.Sectors.Values.First(s => s.Owner.Value == 0 && !s.Stations.Any(id => StationProtection.IsHideout(u, u.Stations[id]))).Id, "steelworks");
        st.Credits = WorkingCapital.Of(u, st) + 100_000f;
        float before = st.Credits, wallet = u.PlayerWallet.Credits;
        new UpkeepSystem().Step(u, 10);
        Assert.Equal(wallet, u.PlayerWallet.Credits, 1);
        Assert.True(st.Credits > before - 10f);
        u.PlayerWallet.Credits = 0f; wallet = 0f;
        new UpkeepSystem().Step(u, 10);
        Assert.True(u.PlayerWallet.Credits > wallet);
    }

    // ───────── K4: Bausperre für dauerhaft unrentable Typen ─────────

    [Fact]
    public void Bausperre_UnrentablerTyp()
    {
        var u = World();
        var farm = u.StationTypes["farm"];
        var farms = u.Stations.Values.Where(s => s.TypeKey == "farm" && !s.IsBuildSite).ToList();
        Assert.True(farms.Count >= 2);
        Assert.False(TypeProfit.Unprofitable(u, farm));
        u.Tick = 100_000;
        foreach (var f in farms) { f.Profit.Since = 0; f.Profit.LossTicks = u.Rules.UnprofitableTicks + 1; }
        Assert.True(TypeProfit.Unprofitable(u, farm));
        farms[0].Profit.LossTicks = 0;
        Assert.Equal(farms.Count - 1 > farms.Count * u.Rules.BuildSkipUnprofitableShare, TypeProfit.Unprofitable(u, farm));
        u.Rules.BuildSkipUnprofitableType = false;
        Assert.False(TypeProfit.Unprofitable(u, farm));
    }

    /// <summary>Der Lebenszyklus baut bei knapper Nahrung keine Farm, wenn die Farmen überwiegend dauerhaft Geld verlieren.</summary>
    [Fact]
    public void Bausperre_LebenszyklusBautKeineFarm()
    {
        foreach (bool rule in new[] { false, true })
        {
            var u = World(r => { r.BuildSkipUnprofitableType = rule; r.BuildCooldown = 0; });
            var food = u.Goods.Values.First(g => g.Key == "food").Id;
            foreach (var st in u.Stations.Values) foreach (var (g, e) in st.Market) if (g != food) e.Amount = e.Target; else e.Amount = 0f;
            u.Tick = 100_000;
            foreach (var f in u.Stations.Values.Where(s => s.TypeKey == "farm")) { f.Profit.Since = 0; f.Profit.LossTicks = u.Rules.UnprofitableTicks + 1; }
            foreach (var st in u.Stations.Values) st.Credits = MathF.Max(st.Credits, 200_000f);
            var ev = Capture(u);
            var sys = new StationLifecycleSystem();
            for (int i = 0; i < 5; i++) { sys.Step(u, 10); u.Tick += 10; }
            bool built = ev.Any(e => e is ConstructionStarted cs && cs.TypeKey == "farm");
            _out.WriteLine($"Regel {rule}: Farm-Baustelle {built}");
            Assert.Equal(!rule, built);
        }
    }

    /// <summary>Spielerstationen investieren nicht in Lebenszyklus-Bauten (sonst hängende Spieler-Baustellen).</summary>
    [Fact]
    public void Spielerstationen_SindKeineInvestoren()
    {
        foreach (bool rule in new[] { false, true })
        {
            var u = World(r => r.PlayerStationsNoInvest = rule);
            var st = PlayerStation(u, u.Sectors.Values.First(s => s.Owner.Value == 0 && !s.Stations.Any(id => StationProtection.IsHideout(u, u.Stations[id]))).Id, "steelworks");
            st.Credits = 10_000_000f;
            bool has = Investors.ForStation(u, 1_000_000f).Any(i => i.Station == st);
            Assert.Equal(!rule, has);
        }
    }

    // ───────── K4: Meldungen ─────────

    [Fact]
    public void Sektorwechsel_Meldung()
    {
        var u = World();
        var sec = u.Sectors.Values.First(s => s.Owner == Union);
        var ev = Capture(u);
        TakeSector(u, sec);
        var gained = ev.OfType<SectorOwnerChanged>().Last(e => e.Sector == sec.Id);
        Assert.Contains("gehört jetzt dir", SectorChangeText.For(u, gained) ?? "");
        var lost = new SectorOwnerChanged(sec.Id, Me(u), Guild);
        Assert.Contains("verloren an", SectorChangeText.For(u, lost) ?? "");
        Assert.Contains("Einfluss", SectorChangeText.For(u, lost) ?? "");
        Assert.Null(SectorChangeText.For(u, new SectorOwnerChanged(sec.Id, Union, Guild)));
    }

    [Fact]
    public void SammelBefehl_OhneSchiff_NieLeereMeldung()
    {
        var u = World();
        var st = u.Stations.Values.First(s => s.TypeKey == "steelworks");
        int n = SiegeMuster.Order(u, new List<Ship>(), new AttackCommand(default, st.Id, default, st.Sector), _ => true, out var msg, out _);
        Assert.Equal(0, n);
        Assert.False(string.IsNullOrWhiteSpace(msg));
        Assert.Contains("Kein Schiff", msg);
    }

    /// <summary>Ohne Spielerhandlung ändert Welle K nichts an der NPC-Welt (6000 Ticks, Regeln an/aus).</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleK_Bitgleich()
    {
        var on = WorldBuilder.Build(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson()));
        var defOff = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleK(defOff);
        var off = WorldBuilder.Build(defOff);
        new SimulationRunner().Run(on, 6000);
        new SimulationRunner().Run(off, 6000);
        Assert.Equal(UniverseHash.Compute(off, includeTags: true, includePlayerPolitics: false), UniverseHash.Compute(on, includeTags: true, includePlayerPolitics: false));
    }
}
