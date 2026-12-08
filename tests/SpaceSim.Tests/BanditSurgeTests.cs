using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Banditenwelle (docs/BANDITEN.md „Banditenwelle“): Fonds, Flotten, Ausdehnung, Raubzüge, Strafexpedition, Zusammenschlüsse.</summary>
public class BanditSurgeTests
{
    static readonly ActorId Bandit = new(4);
    static readonly SectorId Nebelmark = new(9), Abgrund = new(11), Delta = new(4);

    /// <summary>Banditenwelle zurücknehmen (Referenz-Hash-Tests, Rücknahmekette über <see cref="ForschungsboniTests.RevertResearchEffects"/>).</summary>
    internal static void RevertBanditSurge(WorldDef def) => BanditSurge.ApplyLevel(def.Rules ??= new EconomyRules(), 0);

    static Universe World(int level, ulong seed = 1)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        BanditSurge.ApplyLevel(def.Rules!, level);
        return WorldBuilder.Build(def, seed);
    }

    static Actor Small(Universe u, string name) => u.Actors.Values.First(a => a.Name == name);

    [Fact]
    public void Stufen_CodeAus_StandardweltStufe0()
    {
        Assert.False(new EconomyRules().BanditSurgeActive);
        var u = World(0);
        Assert.False(u.Rules.BanditSurgeActive);
        Assert.Equal(0, u.Rules.BanditSurgeLevel);
        var r1 = new EconomyRules(); BanditSurge.ApplyLevel(r1, 1);
        var r2 = new EconomyRules(); BanditSurge.ApplyLevel(r2, 2);
        Assert.True(r1.BanditSurgeActive && r2.BanditSurgeActive);
        Assert.True(r2.BanditSurgeMaxSectors > r1.BanditSurgeMaxSectors);
        Assert.True(r2.BanditSurgeWarshipsMax > r1.BanditSurgeWarshipsMax);
        Assert.True(r2.BanditSurgeSiegeTicks < r1.BanditSurgeSiegeTicks);
        BanditSurge.ApplyLevel(r2, 0);
        Assert.False(r2.BanditSurgeActive);
        Assert.Equal(0, BanditSurge.ExtraWarships(u, u.Actors[Bandit]));
        Assert.Equal(0f, BanditSurge.ExtraRaiderUnits(u, u.Actors[Bandit]));
    }

    [Fact]
    public void Stufe0_UndNurWerteOhneSchalter_Bitgleich()
    {
        var a = World(0, 5);
        var def = TestWorlds.Def(fuel: false, research: false);
        BanditSurge.ApplyLevel(def.Rules!, 2);
        def.Rules!.BanditSurgeActive = false;   // alle Werte der Stufe 2, nur der Schalter aus
        var b = WorldBuilder.Build(def, 5);
        new SimulationRunner().Run(a, 4000);
        new SimulationRunner().Run(b, 4000);
        Assert.Null(a.BanditSurge);
        Assert.Null(b.BanditSurge);
        // die Regelwerte gehen nicht in den Hash ein, die Welt läuft gleich
        Assert.Equal(UniverseHash.Compute(a, includeTags: false, includePlayerPolitics: false), UniverseHash.Compute(b, includeTags: false, includePlayerPolitics: false));
    }

    [Fact]
    public void Fonds_NimmtKassenueberschuss_ErklaertDurchEreignisse()
    {
        var u = World(1);
        var a = u.Actors[Bandit];
        a.Treasury.Credits = 100000f;
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditSurge.Step(u, 50);
        float fund = BanditSurge.Fund(u, Bandit);
        float intake = ev.OfType<TreasuryUpkeep>().Where(t => t.Actor == Bandit && t.Purpose == "bandit_fund").Sum(t => t.Amount);
        Assert.Equal((100000f - u.Rules.BanditFundKeep) * u.Rules.BanditFundShare, intake, 1);
        Assert.Equal(100000f - intake, a.Treasury.Credits, 1);
        // dazu Tribut kleiner Gruppen nahe dem Bandengebiet (aus deren Kasse, kein neues Geld)
        float tribute = ev.OfType<TreasuryUpkeep>().Where(t => t.Purpose == "bandit_tribute").Sum(t => t.Amount);
        Assert.Equal(intake + tribute, fund, 1);
        Assert.Equal(ev.OfType<BanditFundChanged>().Sum(e => e.Delta), fund, 1);
        // Bezahlen: zuerst aus dem Fonds
        float fromTreasury = BanditSurge.Pay(u, a, fund + 100f, "test");
        Assert.Equal(100f, fromTreasury, 1);
        Assert.Equal(0f, BanditSurge.Fund(u, Bandit), 1);
    }

    [Fact]
    public void Flotte_WaechstMitVermoegen_SchweresModell()
    {
        var u = World(2);
        var a = u.Actors[Bandit];
        a.Treasury.Credits = 0f;
        BanditSurgeState.Of(u).Fund[Bandit.Value] = 200000f;
        Assert.Equal(u.Rules.BanditSurgeWarshipsMax - u.Rules.BanditWarships, BanditSurge.ExtraWarships(u, a));
        Assert.Equal(u.Rules.BanditSurgeHeavyModel, BanditSurge.WarshipModel(u, a));
        Assert.Equal(u.Rules.BanditMaxRaiderUnits + u.Rules.BanditSurgeRaiderUnitsMax, Bandits.RaiderUnitsCap(u, a));
        // Verwaltung kauft ein schweres Schutzschiff aus dem Fonds
        a.LastForceTick = -100000;
        int before = u.Ships.Values.Count(s => Wars.IsWarship(s) && s.Owner == Bandit);
        new BanditSystem().Step(u, 50);
        var ships = u.Ships.Values.Where(s => Wars.IsWarship(s) && s.Owner == Bandit).ToList();
        Assert.Equal(before + 1, ships.Count);
        Assert.Contains(ships, s => s.ModelKey == u.Rules.BanditSurgeHeavyModel);
        Assert.True(BanditSurge.Fund(u, Bandit) < 200000f);
    }

    [Fact]
    public void Ausdehnung_NimmtHerrenlosenSektorInReichweite()
    {
        var u = World(1);
        u.Tick = 30000;
        var a = u.Actors[Bandit];
        BanditSurgeState.Of(u).Fund[Bandit.Value] = 100000f;
        Assert.Equal(0, u.Sectors[Nebelmark].Owner.Value);
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditSurge.Step(u, 50);
        var exp = Assert.Single(ev.OfType<BanditExpanded>());
        Assert.Equal(Nebelmark, exp.Sector);   // Abgrund–Delta–Nebelmark: 2 Sprünge, herrenlos
        Assert.True(exp.Taken);
        Assert.Equal(4, u.Sectors[Nebelmark].Owner.Value);
        Assert.Contains("Sektoren", Bandits.Text(u, Bandit));
        Assert.Contains("Fonds", Bandits.Text(u, Bandit));
        // Abklingzeit: im nächsten Schritt kein weiterer Ausbau
        ev.Clear();
        BanditSurge.Step(u, 50);
        Assert.Empty(ev.OfType<BanditExpanded>());
        // Höchstzahl: mit Grenze 2 Sektoren baut die Bande keinen dritten
        u.Rules.BanditSurgeMaxSectors = 2;
        u.Tick += u.Rules.BanditSurgeExpandTicks;
        BanditSurge.Step(u, 50);
        Assert.Equal(2, u.Sectors.Values.Count(s => s.Owner.Value == 4));
    }

    [Fact]
    public void Raubzug_GegenSchwaechsteStation_UndStrafexpedition()
    {
        var u = World(1);
        u.Tick = 30000;
        var a = u.Actors[Bandit];
        a.Treasury.Credits = 0f;
        u.Rules.BanditSurgeHomeGuard = 0;   // die Startwelt hat zwei Schutzschiffe — beide ziehen los
        var ws = u.Ships.Values.Where(s => Wars.IsWarship(s) && s.Owner == Bandit).ToList();
        Assert.True(ws.Count >= 2);
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditSurge.Step(u, 50);
        var c = Assert.Single(ev.OfType<BanditCampaignStarted>());
        var target = u.Stations[c.Station];
        Assert.True(BanditSurge.IsPrey(u, target));
        Assert.Contains(target.Sector, BanditSurge.Hops(u, new[] { Abgrund }, u.Rules.BanditSurgeSiegeJumps).Keys);
        foreach (var s in ws.Take(c.Ships))
        {
            var cmd = Assert.IsType<AssaultCommand>(s.Command);
            Assert.Equal(target.Id, cmd.Station);
            Assert.True(AssaultExecutor.StillTarget(u, s, target));
            Assert.True(BanditSurge.OnCampaign(u, s));
        }
        // Strafexpedition: die belagerte Fraktion kauft ein Strafschiff, das eine Bandenstation angreift
        var victim = u.FactionOf(target)!.Value;
        u.Actors[victim].Treasury.Credits = 2_000_000f;
        BanditSurgeState.Of(u).BesiegedCount[victim.Value] = u.Rules.BanditSurgeCounterSieges;   // wiederholte Raubzüge
        ev.Clear();
        BanditSurge.Step(u, 50);
        var cs = ev.OfType<BanditCounterStrike>().FirstOrDefault();
        Assert.NotNull(cs);
        var p = u.Ships[cs!.Ship];
        Assert.True(BanditSurge.IsPunitive(u, p));
        var pc = Assert.IsType<AssaultCommand>(p.Command);
        Assert.True(Bandits.IsEstablished(u, u.Stations[pc.Station].Owner));
        Assert.True(AssaultExecutor.StillTarget(u, p, u.Stations[pc.Station]));
        // die Marine lässt Strafschiffe im Frieden in Ruhe
        new NavySystem().Step(u, 100);
        Assert.True(u.Ships.ContainsKey(p.Id));
        Assert.IsType<AssaultCommand>(p.Command);
    }

    [Fact]
    public void Pluenderung_NimmtStationskasseInDenFonds()
    {
        var u = World(1);
        var st = u.Stations.Values.First(s => s.Sector == Delta && !s.IsBuildSite && u.FactionOf(s) is { } f && Wars.CanWage(u, f) && s.Production.Count > 0);
        st.Credits = 10000f;
        BanditSurge.Plunder(u, st, Bandit);
        Assert.Equal(10000f * u.Rules.BanditPlunderShare, BanditSurge.Fund(u, Bandit), 1);
        Assert.Equal(10000f * (1 - u.Rules.BanditPlunderShare), st.Credits, 1);
        // fremder Angreifer: nichts
        float before = st.Credits;
        BanditSurge.Plunder(u, st, u.FreeActor);
        Assert.Equal(before, st.Credits);
    }

    [Fact]
    public void Zusammenschluss_KleineGruppeImBandengebiet()
    {
        var u = World(1);
        u.Tick = 40000;
        var blades = Small(u, "Schwarze Klingen");
        var hideout = u.Stations.Values.First(s => s.Owner == blades.Id && StationProtection.IsHideout(u, s));
        Assert.Equal(Abgrund, hideout.Sector);
        int raiders = u.Ships.Values.Count(s => s.Owner == blades.Id);
        blades.Treasury.Credits = 5000f;
        var seatBefore = Bandits.Seat(u, Bandit)!.Id;
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditSurge.Step(u, 50);
        var m = Assert.Single(ev.OfType<BanditsMerged>());
        Assert.Equal(blades.Id, m.Absorbed);
        Assert.Equal(Bandit, hideout.Owner);
        Assert.Equal(0, u.Ships.Values.Count(s => s.Owner == blades.Id));
        Assert.Equal(raiders, m.Ships);
        Assert.Equal(0f, blades.Treasury.Credits);
        Assert.True(BanditSurge.IsMerged(u, blades.Id));
        Assert.Empty(FactionViability.Check(u, blades.Id));
        Assert.Equal(seatBefore, Bandits.Seat(u, Bandit)!.Id);   // der echte Sitz bleibt Sitz
        // die Korsaren in Delta (1 Sprung) bleiben auf Stufe 1 eigenständig
        u.Tick += u.Rules.BanditSurgeMergeCooldownTicks;
        ev.Clear();
        BanditSurge.Step(u, 50);
        Assert.Empty(ev.OfType<BanditsMerged>());
    }

    [Fact]
    public void Zusammenschluss_ZweiBanden_SchwaechereGehtAuf()
    {
        var u = World(2);
        u.Tick = 40000;
        // die kleinen Gruppen vorher aufgehen lassen, dann eine zweite Bandenfraktion simulieren: die Korsaren als Fraktion
        var corsairs = Small(u, "Rote Korsaren");
        var cf = new FactionId(corsairs.Id.Value);
        u.Factions[cf] = new Faction { Id = cf, Name = corsairs.Name };
        Assert.True(Bandits.IsEstablished(u, corsairs.Id));
        var hideout = u.Stations.Values.First(s => s.Owner == corsairs.Id && StationProtection.IsHideout(u, s));
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditSurge.Absorb(u, u.Actors[Bandit], corsairs);
        Assert.Single(ev.OfType<BanditsMerged>());
        Assert.Equal(Bandit, hideout.Owner);
        Assert.False(Bandits.IsEstablished(u, corsairs.Id));
        Assert.False(u.IsNpcFaction(cf));
    }

    [Fact]
    public void SpeichernLaden_MitZustand_Bitgleich()
    {
        var u = World(2, 3);
        var runner = new SimulationRunner();
        runner.Run(u, 12000);
        BanditSurgeState.Of(u).Fund[Bandit.Value] += 1234f;
        Assert.NotNull(u.BanditSurge);
        var (copy, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        new SimulationRunner().Run(u, 2000);
        new SimulationRunner().Run(copy, 2000);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
    }

    [Fact]
    public void Langlauf_Stufe2_SchlaegtAberUeberlebbar()
    {
        var u = World(2, 2);
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        new SimulationRunner().Run(u, 30000);
        Assert.Contains(ev, e => e is BanditCampaignStarted);
        Assert.Contains(ev, e => e is BanditExpanded);
        int banditSectors = u.Sectors.Values.Count(s => Bandits.HoldsSector(u, s));
        Assert.InRange(banditSectors, 1, u.Rules.BanditSurgeMaxSectors);
        // alle Reiche bleiben im Spiel (Sitz und Polizei-Mindestbestand)
        foreach (var f in u.NpcFactionIds().Where(f => Wars.CanWage(u, f)))
            Assert.DoesNotContain(FactionViability.Check(u, new ActorId(f.Value)), i => i.Kind == ViabilityIssueKind.NoSeat);
    }
}
