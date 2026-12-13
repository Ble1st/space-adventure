using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Welle N: Fehlerbehebungen (A1–A6) und Entwurfsentscheidungen (B1–B4) nach den Spieltests 30–34.</summary>
public class WelleNTests
{
    /// <summary>Welle N zurücknehmen (erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleN(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.GuardsSideAware = false;
        r.RevengeChecksWar = false;
        r.PlayerSectorHoldTicks = 0;
        r.PlayerSectorHoldMargin = 0f;
        r.PoliceNoCapital = false;
        r.PlayerSectorFollowsShip = false;
        r.PlayerContestLockMaxRelation = 1f;
        r.CoalitionNeedsGrowth = false;
        r.PlayerAnnexPriority = false;
        r.YardRescue = false;
        r.TraderFundPlayerYards = false;
        r.PlayerStationOperating = false;
        r.PlayerFiscalSmooth = false;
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
        return u;
    }

    static FactionId Me(Universe u) => u.PlayerFaction!.Value;

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    static void Place(Universe u, Ship s, SectorId sector, Vec2 pos)
    {
        if (s.Transit is not null) u.FinishTransit(s);
        s.Order = null;
        s.Command = null;
        if (s.Sector != sector) u.MoveShip(s, sector);
        s.Position = pos;
        s.DockedAt = default;
    }

    static Ship Make(Universe u, string model, ActorId owner, ShipRole role, Controller ctl, SectorId sector, Vec2 pos)
    {
        var m = u.ShipModels[model];
        var yard = u.StationsById().First(s => !s.IsBuildSite);
        var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, role, ctl, owner, yard, 0f);
        u.AddShip(s);
        Place(u, s, sector, pos);
        return s;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.GuardsSideAware); Assert.False(c.RevengeChecksWar); Assert.Equal(0, c.PlayerSectorHoldTicks); Assert.False(c.PoliceNoCapital);
        Assert.False(c.PlayerSectorFollowsShip); Assert.True(c.PlayerContestLockMaxRelation >= 1f); Assert.False(c.CoalitionNeedsGrowth);
        Assert.False(c.PlayerAnnexPriority); Assert.False(c.YardRescue); Assert.False(c.TraderFundPlayerYards); Assert.False(c.PlayerStationOperating);
        Assert.False(c.PlayerFiscalSmooth);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.GuardsSideAware && r.RevengeChecksWar && r.PoliceNoCapital && r.PlayerSectorFollowsShip && r.CoalitionNeedsGrowth && r.PlayerAnnexPriority
            && r.YardRescue && r.TraderFundPlayerYards && r.PlayerStationOperating && r.PlayerFiscalSmooth);
        Assert.True(r.PlayerSectorHoldTicks > 0 && r.PlayerContestLockMaxRelation < 1f);
        RevertWelleN(def);
        Assert.False(r.GuardsSideAware || r.YardRescue || r.PlayerFiscalSmooth || r.PlayerStationOperating);
    }

    /// <summary>Ohne Spielerreich, Spielerkrieg und Eingliederungen ändert Welle N nichts: die Standardwelt rechnet mit und ohne die Regeln bitgleich.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleN_Bitgleich()
    {
        var on = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var off = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleN(off);
        var a = WorldBuilder.Build(on); var b = WorldBuilder.Build(off);
        new SimulationRunner().Run(a, 3000); new SimulationRunner().Run(b, 3000);
        Assert.Null(a.WelleN);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    // ───────── A1: Wachen auf der richtigen Seite ─────────

    /// <summary>Leviathan greift eine Spielerstation mit drei Wach-Zerstörern an: echte Belagerung, Wachen verteidigen (Seite 1), keine Startschleife.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wachen_VerteidigenStation_KeineBelagerungsschleife(bool rule)
    {
        var u = World(r => r.GuardsSideAware = rule);
        var me = Me(u);
        var sector = u.Sectors.Values.OrderBy(s => s.Id.Value).First(s => s.Id != u.PlayerSector && s.Owner == Union);
        var away = u.Sectors.Keys.OrderBy(k => k.Value).First(k => k != sector.Id && k != u.PlayerSector);
        foreach (var s in u.ShipsById().ToList())
            if ((ThreatMap.IsPolice(s) || ThreatMap.IsRaider(s) || Wars.IsWarship(s)) && ThreatMap.Where(u, s).Sector == sector.Id) Place(u, s, away, new Vec2(300f, 300f));
        var type = u.StationTypes["farm"];
        var spot = StationLifecycleSystem.FindFreeSpot(u, sector, type.Radius)!.Value;
        var st = StationFactory.Create(u, u.NewStationId(), type, "Testfarm", sector.Id, spot, u.PlayerActor);
        u.AddStation(st);
        var guards = new List<Ship>();
        for (int i = 0; i < 3; i++)
        {
            var g = Make(u, "destroyer", u.PlayerActor, ShipRole.Player, Controller.Player, sector.Id, spot + new Vec2(30f + i * 6f, 0f));
            g.Command = new GuardCommand(st.Id);
            g.Engagement = Engagement.Defend;
            guards.Add(g);
        }
        u.Actors[Union].Treasury.Credits = 5_000_000f;
        Wars.Declare(u, Union, me);
        var lev = Make(u, "battlecruiser", new ActorId(Union.Value), ShipRole.Warship, Controller.Ai, sector.Id, spot + new Vec2(-90f, 0f));
        lev.Command = new AssaultCommand(sector.Id, st.Id);
        var ev = Capture(u);
        bool guardsDefend = false, guardsAttack = false;
        var runner = new SimulationRunner();
        for (int t = 0; t < 600; t++)
        {
            runner.Run(u, 1);
            foreach (var e in u.Fights.Encounters.Where(x => x.Cause == EncounterCause.Siege && x.Station == st.Id))
                foreach (var g in guards)
                    if (e.Of(g.Id) is { Active: true } p) { if (p.Side == 1) guardsDefend = true; else guardsAttack = true; }
        }
        int starts = ev.OfType<SiegeStarted>().Count(x => x.Station == st.Id);
        if (rule)
        {
            Assert.True(starts >= 1 && starts <= 3, $"Belagerungsstarts {starts}");
            Assert.True(guardsDefend, "Wachen auf der Verteidigerseite");
            Assert.False(guardsAttack, "nie eine Wache auf der Angreiferseite");
        }
        else Assert.True(guardsAttack || starts > 3, $"alter Fehler sichtbar: Starts {starts}, Wache auf Seite 0 {guardsAttack}");
    }

    [Fact]
    public void Wachen_HelfenNurFreunden()
    {
        var u = World();
        var me = Me(u);
        var sector = u.Sectors.Values.OrderBy(s => s.Id.Value).First(s => s.Id != u.PlayerSector && s.Owner == Union);
        var st = u.StationsById().First(s => s.Sector == sector.Id && !s.IsBuildSite);
        var g = Make(u, "destroyer", u.PlayerActor, ShipRole.Player, Controller.Player, sector.Id, st.Position + new Vec2(40f, 0f));
        g.Command = new GuardCommand(st.Id);
        var trader = u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Trader);
        Assert.True(GuardSides.Helps(u, g, trader));
        var lev = Make(u, "battlecruiser", new ActorId(Union.Value), ShipRole.Warship, Controller.Ai, sector.Id, st.Position + new Vec2(-60f, 0f));
        Wars.Declare(u, Union, me);
        Assert.False(GuardSides.Helps(u, g, lev));
        Assert.DoesNotContain(FleetGuards.Escorts(u, lev, sector.Id), s => s.Id == g.Id);
        u.Rules.GuardsSideAware = false;
        Assert.Contains(FleetGuards.Escorts(u, lev, sector.Id), s => s.Id == g.Id);   // alter Fehler
    }

    // ───────── A2: Revanche nicht doppelt ─────────

    [Fact]
    public void Revanche_NichtWennSchonImKrieg()
    {
        var u = World();
        var me = Me(u);
        WelleJState.Of(u).Grievance[Union.Value] = 5f;
        u.Actors[Union].Treasury.Credits = 5_000_000f;
        Wars.Declare(u, Union, me);
        Assert.Equal("Schon im Krieg mit dir.", RevengeWar.Issue(u, Union));
        var ev = Capture(u);
        Assert.False(RevengeWar.Try(u));
        Assert.Empty(ev.OfType<RevengeWarDeclared>());
        Assert.Equal(5f, u.WelleJ!.Grievance[Union.Value]);   // Groll bleibt
        u.Rules.RevengeChecksWar = false;
        Assert.NotEqual("Schon im Krieg mit dir.", RevengeWar.Issue(u, Union));
    }

    // ───────── A3: Haltefrist ─────────

    [Fact]
    public void Sektor_Haltefrist_NachWechselMitSpieler()
    {
        var u = World();
        var me = Me(u);
        var sec = u.Sectors.Values.First(s => s.Owner == Union);
        sec.Owner = me;
        WelleJState.Of(u).SectorFlip[sec.Id.Value] = u.Tick;
        float m = u.Rules.OwnerSwitchMargin;
        Assert.True(PlayerSectorHold.Blocks(u, sec, Union, 0.9f, 0.1f, m));    // in der Frist: nur ohne Einfluss
        Assert.False(PlayerSectorHold.Blocks(u, sec, Union, 0.9f, 0f, m));     // kein Einfluss mehr: Wechsel erlaubt
        u.Tick += u.Rules.PlayerSectorHoldTicks;
        Assert.True(PlayerSectorHold.Blocks(u, sec, Union, 0.55f, 0.45f, m));  // nach der Frist: Zusatz-Vorsprung nötig
        Assert.False(PlayerSectorHold.Blocks(u, sec, Union, 0.7f, 0.3f, m));
        // KI-KI-Paare unberührt
        sec.Owner = Union;
        Assert.False(PlayerSectorHold.Blocks(u, sec, Guild, 0.55f, 0.45f, m));
        u.Rules.PlayerSectorHoldTicks = 0; u.Rules.PlayerSectorHoldMargin = 0f;
        sec.Owner = me;
        Assert.False(PlayerSectorHold.Blocks(u, sec, Union, 0.55f, 0.45f, m));
    }

    // ───────── A4: Großkampfschiffe nur über Aufträge ─────────

    [Fact]
    public void Polizei_KauftKeineGrosskampfschiffe()
    {
        var u = World();
        Assert.NotEmpty(u.Rules.CapitalModels);
        Assert.DoesNotContain(CombatModels.All(u), x => u.Rules.CapitalModels.Contains(x.Model.Key));
        u.Rules.PoliceNoCapital = false;
        Assert.Contains(CombatModels.All(u), x => u.Rules.CapitalModels.Contains(x.Model.Key));
        u.Rules.PoliceNoCapital = true;
        // ehrliche Anzeige: Bestand über der Friedensgrenze
        for (int i = 0; i < 3; i++)
            Make(u, u.Rules.CapitalModels[0], new ActorId(Union.Value), ShipRole.Warship, Controller.Ai, u.PlayerSector, new Vec2(200f + 10f * i, 0f));
        int max = AiFleetScale.MaxCapital(u, Union);
        Assert.True(CapitalOrders.CountOf(u, Union) > max);
        Assert.Contains("Bestand aus dem Krieg", CapitalDisplay.Text(u, Union));
        Assert.Null(CapitalOrders.TryPlace(u, Union));   // kein Neubau über der Grenze
    }

    // ───────── A5: Sektor folgt dem Schiff ─────────

    [Fact]
    public void Spielersektor_FolgtDemAktivenSchiff()
    {
        var u = World();
        var ship = u.Ships[u.PlayerShip];
        var other = u.Sectors.Keys.First(k => k != u.PlayerSector);
        var before = u.PlayerSector;
        u.MoveShip(ship, other);
        u.Rules.PlayerSectorFollowsShip = false;
        new PlayerSectorFollowSystem().Step(u, 1);
        Assert.Equal(before, u.PlayerSector);
        u.Rules.PlayerSectorFollowsShip = true;
        u.PlayerAtStation = u.StationsById().First(s => s.Sector == before).Id;   // zu Fuß: bleibt
        new PlayerSectorFollowSystem().Step(u, 1);
        Assert.Equal(before, u.PlayerSector);
        u.PlayerAtStation = default;
        new PlayerSectorFollowSystem().Step(u, 1);
        Assert.Equal(other, u.PlayerSector);
    }

    // ───────── A6: Konkurrenzsperre ─────────

    [Fact]
    public void Konkurrenzsperre_NurBeiSchlechterBeziehung_UndBauErlaubt()
    {
        var u = World();
        var me = Me(u);
        var sec = u.Sectors.Values.First(s => s.Owner == Guild);
        sec.Influence[me] = 0.4f;
        Assert.True(PlayerContest.ContestedByPlayer(u, sec));
        Relations.Set(u, new ActorId(Guild.Value), u.PlayerActor, 0.41f);
        Assert.Equal(0, FactionPolicySystem.Desired(u, sec).Level);   // gute Beziehung: keine Konkurrenzsperre
        Relations.Set(u, new ActorId(Guild.Value), u.PlayerActor, 0.1f);
        var d = FactionPolicySystem.Desired(u, sec);
        Assert.True(d.Level >= 1 && d.Against == me);
        u.Rules.PlayerContestLockMaxRelation = 1f;
        Relations.Set(u, new ActorId(Guild.Value), u.PlayerActor, 0.41f);
        Assert.True(FactionPolicySystem.Desired(u, sec).Level >= 1);   // alte Regel: immer
        u.Rules.PlayerContestLockMaxRelation = 0.25f;
        // reine Konkurrenzsperre: Bau mit eigener Station im Sektor erlaubt, ohne eigene Station nicht
        Relations.Set(u, new ActorId(Guild.Value), u.PlayerActor, 0.1f);
        sec.Access.EntryLevel = 1; sec.Access.Against = me; sec.Access.Enforced = true;
        Assert.True(ContestLock.OnlyContest(u, sec));
        Assert.NotNull(PlayerBuilding.ForeignIssue(u, sec));
        var t = u.StationTypes["farm"];
        var own = StationFactory.Create(u, u.NewStationId(), t, "Eigene Farm", sec.Id, StationLifecycleSystem.FindFreeSpot(u, sec, t.Radius)!.Value, u.PlayerActor);
        u.AddStation(own);
        Assert.Null(PlayerBuilding.ForeignIssue(u, sec));
    }

    [Fact]
    public void Konkurrenzsperre_GrundHeisstPlayerContest()
    {
        var u = World();
        var me = Me(u);
        var sec = u.Sectors.Values.Where(s => s.Owner == Guild).OrderBy(s => s.Id.Value).First();
        sec.Influence[me] = 0.4f;
        sec.Control = ControlStage.Control; sec.Contested = false;
        Relations.Set(u, new ActorId(Guild.Value), u.PlayerActor, 0.1f);
        sec.Access.CooldownUntil = -1;
        var ev = Capture(u);
        new FactionPolicySystem().Step(u, 20);
        var ch = ev.OfType<SectorAccessChanged>().FirstOrDefault(x => x.Sector == sec.Id);
        Assert.NotNull(ch);
        Assert.Equal("player_contest", ch!.Reason);
    }

    // ───────── B1: Koalition braucht Spielerwachstum ─────────

    static void GivePlayer(Universe u, int n)
    {
        var me = Me(u);
        foreach (var sec in u.Sectors.Values.Where(s => !SpaceSim.Core.Simulation.JumpOnlySectors.Is(u, s)).OrderBy(s => s.Owner.Value == 0 ? 0 : 1).ThenBy(s => s.Id.Value))   // Sprungsektoren (Leere) bleiben aus dem Spiel
        {
            if (n <= 0) break;
            if (sec.Owner == me || (sec.Owner.Value != 0 && Bandits.IsEstablished(u, sec.Owner))) continue;
            sec.Owner = me; n--;
        }
    }

    [Fact]
    public void Koalition_ErklaertNurNachWachstum_UndZerfaelltNachZweiKriegen()
    {
        // Welle Q (B5): der zweite Krieg hier erklärt der Spieler selbst — er zählt nur mit der Welle-N-Regel (ohne CoalitionGrowthTheirWars)
        var u = World(r => r.CoalitionGrowthTheirWars = false);
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 5_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        var c = CoalitionRules.Current(u)!;
        u.Tick += u.Rules.CoalitionDeclareDelayTicks;
        CoalitionRules.Step(u);
        Assert.Contains(c.Members, m => Wars.AtWar(u, new FactionId(m), me));
        Assert.Equal(4, u.WelleN!.LastDeclSectors);
        // Frieden (Spieler nicht gewachsen) → ein Krieg ohne Wachstum
        foreach (var w in u.Wars.Where(w => w.Involves(me)).ToList()) Wars.MakePeace(u, w, "test");
        CoalitionGrowth.Track(u);
        Assert.Equal(1, u.WelleN.StaleWars);
        u.Tick += u.Rules.CoalitionWarCooldownTicks + u.Rules.PeaceCooldownTicks;
        Assert.Contains("nicht gewachsen", CoalitionRules.DeclareIssue(u, c, out _));
        // Spieler greift ein Mitglied an → zweiter Koalitionskrieg; endet ohne Wachstum → Koalition zerfällt
        u.PlayerWallet.Credits = 2_000_000f;
        Wars.PlayerDeclare(u, Union);
        CoalitionGrowth.Track(u);
        foreach (var w in u.Wars.Where(w => w.Involves(me)).ToList()) Wars.MakePeace(u, w, "test");
        var ev = Capture(u);
        CoalitionGrowth.Track(u);
        Assert.Null(CoalitionRules.Current(u));
        Assert.Equal("stale", ev.OfType<CoalitionDissolved>().Single().Reason);
    }

    [Fact]
    public void Koalition_ErklaertWiederNachWachstum()
    {
        var u = World();
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 5_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        u.Tick += u.Rules.CoalitionDeclareDelayTicks;
        CoalitionRules.Step(u);
        foreach (var w in u.Wars.Where(w => w.Involves(me)).ToList()) Wars.MakePeace(u, w, "test");
        CoalitionGrowth.Track(u);
        u.Tick += u.Rules.CoalitionWarCooldownTicks + u.Rules.PeaceCooldownTicks;
        var c = CoalitionRules.Current(u)!;
        Assert.NotNull(CoalitionGrowth.Issue(u));
        GivePlayer(u, 1);
        Assert.Null(CoalitionGrowth.Issue(u));
        u.Rules.CoalitionNeedsGrowth = false;
        GivePlayer(u, 0);
        Assert.Null(CoalitionGrowth.Issue(u));
        _ = c;
    }

    // ───────── B2: Vorrang des Siegers ─────────

    [Fact]
    public void KiEingliederung_WartetAufDenSieger()
    {
        var u = World();
        var me = Me(u);
        u.Actors[Union].Treasury.Credits = 3_000_000f;
        u.PlayerWallet.Credits = 3_000_000f;
        Wars.Declare(u, Union, Montan);
        Wars.PlayerDeclare(u, Montan);
        foreach (var sec in u.Sectors.Values.Where(s => s.Owner == Montan)) sec.Owner = Union;
        Assert.True(Annexation.Defeated(u, Montan));
        var ev = Capture(u);
        Assert.False(AiAnnexRules.Step(u));
        Assert.True(PlayerAnnexClaim.PlayerWon(u, Montan));
        long due = ev.OfType<AnnexRivalNoted>().Single().DueTick;
        Assert.Equal(u.Tick + u.Rules.AiAnnexGraceTicks + u.Rules.PlayerAnnexPriorityTicks, due);
        u.Tick += u.Rules.AiAnnexGraceTicks;
        Assert.False(AiAnnexRules.Step(u));   // alte Frist vorbei, Spielerfenster läuft noch
        Assert.Null(Annexation.Issue(u, Montan));
        u.Tick += u.Rules.PlayerAnnexPriorityTicks;
        Assert.True(AiAnnexRules.Step(u));
    }

    [Fact]
    public void KiEingliederung_FristAbAuftretenDerKonkurrenz()
    {
        var u = World();
        Wars.Declare(u, Union, Montan);
        foreach (var sec in u.Sectors.Values.Where(s => s.Owner == Montan)) sec.Owner = Union;
        u.Actors[Union].Treasury.Credits = 0f;   // kann noch nicht zahlen
        Assert.False(AiAnnexRules.Step(u));
        u.Tick += 5000;
        u.Actors[Union].Treasury.Credits = 3_000_000f;
        var ev = Capture(u);
        Assert.False(AiAnnexRules.Step(u));   // erst jetzt tritt die Konkurrenz auf — volle Frist
        Assert.Equal(u.Tick + u.Rules.AiAnnexGraceTicks, ev.OfType<AnnexRivalNoted>().Single().DueTick);
        u.Rules.PlayerAnnexPriority = false;
        Assert.True(AiAnnexRules.Step(u));   // alte Regel: Frist ab Besiegtsein längst vorbei
    }

    // ───────── B3: Endspiel-Wirtschaft ─────────

    static void RemoveYards(Universe u)
    {
        foreach (var st in u.StationsById().ToList())
            if (u.StationTypes.TryGetValue(st.TypeKey, out var t) && YardRescue.IsYardType(u, t)) u.RemoveStation(st.Id, "test");
    }

    [Fact]
    public void WerftRettung_FondsBautWerftNach()
    {
        var u = World();
        RemoveYards(u);
        WelleLState.Of(u).Fund = 400_000f;
        var ev = Capture(u);
        YardRescue.Step(u);
        Assert.Empty(ev.OfType<YardRescued>());
        u.Tick += u.Rules.YardRescueTicks;
        YardRescue.Step(u);
        var y = ev.OfType<YardRescued>().Single();
        Assert.Equal("fund", y.Source);
        var st = u.Stations[y.Station];
        Assert.Equal(u.FreeActor, st.Owner);
        Assert.True(st.Credits > 0f);
        Assert.True(u.WelleL!.Fund < 400_000f);
        Assert.Equal(400_000f, u.WelleL.Fund + y.Cost + st.Credits, 1);   // kein neues Geld
        // eine Werft steht: nichts mehr
        u.Tick += u.Rules.YardRescueTicks * 2;
        YardRescue.Step(u);
        Assert.Single(ev.OfType<YardRescued>());
    }

    [Fact]
    public void WerftRettung_SpielerwerftZaehlt_UndSchalterAus()
    {
        var u = World();
        foreach (var st in u.StationsById())
            if (u.StationTypes.TryGetValue(st.TypeKey, out var t) && YardRescue.IsYardType(u, t)) st.Owner = u.PlayerActor;
        u.Tick += u.Rules.YardRescueTicks * 2;
        var ev = Capture(u);
        YardRescue.Step(u); YardRescue.Step(u);
        Assert.Empty(ev.OfType<YardRescued>());
        RemoveYards(u);
        u.Rules.YardRescue = false;
        u.Tick += u.Rules.YardRescueTicks * 2;
        YardRescue.Step(u);
        Assert.Empty(ev.OfType<YardRescued>());
    }

    [Fact]
    public void Betriebsgeld_FuelltEigeneStationen_OhneKreislauf()
    {
        var u = World();
        var farm = u.StationsById().First(s => s.TypeKey == "farm");
        farm.Owner = u.PlayerActor;
        farm.Credits = 0f;
        u.PlayerWallet.Credits = 100_000f;
        float target = PlayerStationOperating.Target(u, farm);
        Assert.True(target > 0f);
        var ev = Capture(u);
        PlayerStationOperating.Step(u, u.Rules.DayTicks);
        float paid = ev.OfType<StationCashMoved>().Where(x => x.Station == farm.Id).Sum(x => x.Amount);
        Assert.Equal(MathF.Min(target, u.Rules.PlayerStationOperatingPerDay), farm.Credits, 1);
        Assert.Equal(100_000f - paid, u.PlayerWallet.Credits, 1);
        // unter dem Betriebskapital gibt die Station nichts an den Spieler ab — kein Kreislauf
        Assert.True(farm.Credits <= WorkingCapital.Of(u, farm));
        Assert.Equal(0f, PlayerStationSales.IncomePerTick(u, farm, u.StationTypes[farm.TypeKey]));
        // nie unter den Vorrat der Behörden
        farm.Credits = 0f;
        u.PlayerWallet.Credits = PlayerUpkeepOrder.Reserve(u);
        PlayerStationOperating.Step(u, u.Rules.DayTicks);
        Assert.Equal(0f, farm.Credits);
        u.Rules.PlayerStationOperating = false;
        u.PlayerWallet.Credits = 100_000f;
        PlayerStationOperating.Step(u, u.Rules.DayTicks);
        Assert.Equal(0f, farm.Credits);
    }

    [Fact]
    public void Fonds_KauftAnSpielerwerft_ZumMaterialwert()
    {
        var u = World();
        var kitKey = u.Rules.ShipKitGoodKey;
        var kit = u.FindGood(kitKey)!.Id;
        foreach (var st in u.StationsById())
        {
            if (u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.ShipDealer is not null) st.Owner = u.PlayerActor;
            foreach (var (g, e) in st.Market) if (u.Goods[g].Category == "module") e.Amount = 0f;   // keine Module: nur Bausatz-Kauf möglich
        }
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role == ShipRole.Trader).ToList()) u.RemoveShip(s.Id, "test");
        foreach (var f in u.NpcFactionIds()) u.Actors[f].Treasury.Credits = 0f;
        WelleLState.Of(u).Fund = 400_000f;
        var ev = Capture(u);
        new FleetSystem().Step(u, 50);
        var b = ev.OfType<TraderFundBought>().FirstOrDefault();
        Assert.NotNull(b);
        Assert.True(b!.Cost < u.Rules.NewShipCost + u.Rules.NewShipStartCredits, $"Kosten {b.Cost}");
        _ = kit;
    }

    // ───────── B4: Fiskalschwellen geglättet ─────────

    [Fact]
    public void Fiskalschwellen_FolgenLangsam_UndFrierenEin()
    {
        var u = World();
        var me = Me(u);
        GivePlayer(u, 1);
        FiscalSmooth.Update(u, 100);
        Assert.True(FiscalSmooth.Has(u));
        var (f0, t0) = FiscalSmooth.Stored(u);
        // eine Fraktion wird sehr reich: die Schwelle steigt höchstens um den Tagesanteil
        u.Actors[Union].Treasury.Credits = 100_000_000f;
        FiscalSmooth.Update(u, 100);
        var (f1, _) = FiscalSmooth.Stored(u);
        Assert.True(f1 > f0 && f1 <= f0 * (1f + u.Rules.PlayerFiscalFollowPerDay * 100f / u.Rules.DayTicks) + 1f);
        // keine KI-Fraktion mehr: Schwellen bleiben stehen, nicht 3/10 Mio.
        foreach (var f in u.NpcFactionIds().ToList()) WelleIState.Of(u).Dissolved.Add(f.Value);
        FiscalSmooth.Update(u, 100);
        Assert.Equal(f1, FiscalSmooth.Stored(u).From);
        var (from, to, _) = PlayerFiscalReference.Thresholds(u);
        Assert.Equal(f1, from);
        Assert.NotEqual(u.Rules.PlayerFiscalBrakeFrom, from);
        Assert.Contains("eingefroren", PlayerFiscalReference.Line(u));
        _ = t0; _ = to; _ = me;
    }

    [Fact]
    public void Fiskalschwellen_OhneSpielersektorNichtMitgefuehrt()
    {
        var u = World();
        FiscalSmooth.Update(u, 100);
        Assert.False(FiscalSmooth.Has(u));
        Assert.Null(u.WelleN);
    }

    // ───────── Speichern ─────────

    [Fact]
    public void SpeichernLaden_Bitgleich()
    {
        var u = World();
        var me = Me(u);
        GivePlayer(u, 4);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 5_000_000f;
        CoalitionRules.Step(u);
        u.Tick += u.Rules.CoalitionDeclareDelayTicks;
        CoalitionRules.Step(u);
        FiscalSmooth.Update(u, 100);
        var s = WelleNState.Of(u);
        s.RivalSince[3] = 77; s.YardMissingSince[2] = 55; s.PlayerVictory[3] = 66; s.PlayerTook[3] = 60;
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var v = SaveGameJson.Read(json).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.Equal(s.LastDeclSectors, v.WelleN!.LastDeclSectors);
        Assert.Equal(s.FiscalFrom, v.WelleN.FiscalFrom);
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(v, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        _ = me;
    }
}
