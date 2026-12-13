using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Welle M: KI gliedert besiegte KI-Fraktionen ein (Konkurrenz mit dem Spieler über eine Frist), Koalition der KI-Fraktionen gegen einen übermächtigen
/// Spieler (Sektoranteil mit Hysterese, Bündnisse ohne Beziehungsschwelle, gemeinsame Erklärung, Beitritt, Mindestkriegsdauer), mitwachsende KI-Flotte.
/// </summary>
public class WelleMTests
{
    /// <summary>Welle M zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleM(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.AiAnnex = false;
        r.Coalition = false;
        r.AiFleetScaling = false;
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

    static Universe Roundtrip(Universe u) => SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;

    /// <summary>Montanbund verliert alle Sektoren an die Union (direkt gesetzt, ohne Einflussrechnung).</summary>
    static void DefeatMontan(Universe u)
    {
        foreach (var sec in u.Sectors.Values.Where(s => s.Owner == Montan)) sec.Owner = Union;
        Assert.True(Annexation.Defeated(u, Montan));
    }

    /// <summary>Gibt dem Spieler <paramref name="n"/> Sektoren (zuerst herrenlose, dann KI-Sektoren in Id-Reihenfolge; Banditen bleiben).</summary>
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
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.AiAnnex); Assert.False(c.Coalition); Assert.False(c.AiFleetScaling);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.AiAnnex); Assert.True(r.Coalition); Assert.True(r.AiFleetScaling);
        Assert.Equal(0.4f, r.CoalitionFormShare); Assert.Equal(0.3f, r.CoalitionBreakShare); Assert.Equal(8, r.AiFleetMaxWarships); Assert.Equal(3, r.AiFleetMaxCapital);
        RevertWelleM(def);
        Assert.False(r.AiAnnex); Assert.False(r.Coalition); Assert.False(r.AiFleetScaling);
    }

    /// <summary>Ohne Spielerreich, Spielerkrieg und Besiegte ändert Welle M nichts: die Standardwelt mit und ohne die Regeln rechnet bitgleich.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleM_Bitgleich()
    {
        var on = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var off = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleM(off);
        var a = WorldBuilder.Build(on); var b = WorldBuilder.Build(off);
        new SimulationRunner().Run(a, 3000); new SimulationRunner().Run(b, 3000);
        Assert.Null(a.WelleM);
        a.Rules.AiAnnex = b.Rules.AiAnnex; a.Rules.Coalition = b.Rules.Coalition; a.Rules.AiFleetScaling = b.Rules.AiFleetScaling;
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    /// <summary>KI-Eingliederung: erst nach der Frist (Meldung der Konkurrenz zuvor), Wirtschaftsstationen an die Union (Kasse bleibt), Rest verlässt die Welt, Ablöse aus der Union-Kasse, kein Groll.</summary>
    [Fact]
    public void KiGliedertBesiegteFraktionEin_NachFrist()
    {
        var u = World();
        Wars.Declare(u, Union, Montan);
        u.Actors[Union].Treasury.Credits = 3_000_000f;
        DefeatMontan(u);
        var eco = Annexation.StationsOf(u, Montan).Where(st => !st.IsBuildSite && u.StationTypes[st.TypeKey].Government == GovernmentKind.None && !u.StationTypes[st.TypeKey].Hideout).ToList();
        Assert.NotEmpty(eco);
        float cash = eco.Sum(st => st.Credits);
        float price = AiAnnexRules.PriceFor(u, Montan);
        var ev = Capture(u);
        Assert.Null(AiAnnexRules.Issue(u, Union, Montan));
        Assert.Equal(Union, AiAnnexRules.Rival(u, Montan));
        Assert.False(AiAnnexRules.Step(u));   // Frist läuft
        var rival = ev.OfType<AnnexRivalNoted>().Single();
        Assert.Equal(Montan, rival.Faction); Assert.Equal(Union, rival.Rival);
        Assert.Contains("wenn du nicht zuvorkommst", Annexation.Preview(u, Montan));
        Assert.NotNull(AiAnnexRules.RivalText(u, Montan));
        u.Tick += u.Rules.AiAnnexGraceTicks;
        float before = u.Actors[Union].Treasury.Credits, montanCash = u.Actors[Montan].Treasury.Credits;
        Assert.True(AiAnnexRules.Step(u));
        Assert.False(u.IsNpcFaction(Montan));
        Assert.All(eco, st => Assert.Equal((ActorId)Union, u.Stations[st.Id].Owner));
        Assert.Equal(cash, eco.Sum(st => u.Stations[st.Id].Credits), 1);
        Assert.DoesNotContain(u.ShipsById(), s => s.Owner == (ActorId)Montan);
        Assert.Equal(before - price + montanCash, u.Actors[Union].Treasury.Credits, 0);
        Assert.False(Wars.AtWar(u, Union, Montan));
        var done = ev.OfType<FactionAnnexedByAi>().Single();
        Assert.Equal(Union, done.Annexer);
        Assert.Empty(ev.OfType<AnnexFearNoted>());   // Groll nur bei Spieler-Eingliederungen
        Assert.Contains("eingegliedert von", AiAnnexRules.Line(u, Montan));
        Assert.Contains("hat eingegliedert", AiAnnexRules.Line(u, Union));
        // keine zweite Eingliederung
        Assert.False(AiAnnexRules.Step(u));
        Assert.Equal("Keine KI-Fraktion.", Annexation.Issue(u, Montan));
    }

    /// <summary>Konkurrenz: der Spieler gliedert innerhalb der Frist zuerst ein — die KI kommt danach nicht mehr zum Zug.</summary>
    [Fact]
    public void Spieler_KommtDerKiZuvor()
    {
        var u = World();
        Wars.Declare(u, Union, Montan);
        u.Actors[Union].Treasury.Credits = 3_000_000f;
        u.PlayerWallet.Credits = 2_000_000f;
        DefeatMontan(u);
        AiAnnexRules.Step(u);
        Assert.Null(Annexation.Issue(u, Montan));
        Annexation.Annex(u, Montan);
        u.Tick += u.Rules.AiAnnexGraceTicks;
        var ev = Capture(u);
        Assert.False(AiAnnexRules.Step(u));
        Assert.Empty(ev.OfType<FactionAnnexedByAi>());
        Assert.True(u.WelleM!.DefeatedSince.Count == 0);
        Assert.Contains(u.Stations.Values, st => st.Owner == u.PlayerActor);
    }

    /// <summary>Ohne Anspruch (kein Krieg, keine Stationen in den eigenen Sektoren) oder ohne Geld keine Eingliederung.</summary>
    [Fact]
    public void KiEingliederung_BrauchtAnspruchUndGeld()
    {
        var u = World();
        // Montanbund-Sektoren werden herrenlos, nicht Unions: kein Krieg, keine Stationen in Union-Sektoren
        foreach (var sec in u.Sectors.Values.Where(s => s.Owner == Montan)) sec.Owner = default;
        Assert.True(Annexation.Defeated(u, Montan));
        u.Actors[Union].Treasury.Credits = 3_000_000f;
        Assert.Contains("Anspruch", AiAnnexRules.Issue(u, Union, Montan));
        Wars.Declare(u, Union, Montan);
        u.Actors[Union].Treasury.Credits = 0f;
        Assert.Contains("bezahlbar", AiAnnexRules.Issue(u, Union, Montan));
        u.Rules.AiAnnex = false;
        Assert.NotNull(AiAnnexRules.Issue(u, Union, Montan));
    }

    /// <summary>Koalition: entsteht ab dem Sektoranteil, Bündnisse aller Mitglieder ohne Beziehungsschwelle, Beziehungsabzug gedeckelt; zerfällt unter der unteren Schwelle.</summary>
    [Fact]
    public void Koalition_EntstehtUndZerfaellt_MitHysterese()
    {
        var u = World();
        u.Rules.CoalitionBreakTicks = 0;   // Welle M für sich: sofortiger Zerfall (Welle P B5a: Haltezeit — WellePTests)
        var me = Me(u);
        var (p0, t0, _) = CoalitionRules.Share(u);
        Assert.Equal(0, p0);
        CoalitionRules.Step(u);
        Assert.Null(CoalitionRules.Current(u));
        GivePlayer(u, 4);
        var (p, t, share) = CoalitionRules.Share(u);
        Assert.True(share >= u.Rules.CoalitionFormShare, $"{p}/{t}");
        float relBefore = Relations.Effective(u, Union, u.PlayerActor);
        var ev = Capture(u);
        CoalitionRules.Step(u);
        var c = CoalitionRules.Current(u)!;
        Assert.NotNull(c);
        Assert.Contains(Union.Value, c.Members); Assert.Contains(Guild.Value, c.Members); Assert.Contains(Montan.Value, c.Members);
        Assert.True(Alliances.Allied(u, Union, Guild) && Alliances.Allied(u, Union, Montan) && Alliances.Allied(u, Guild, Montan));
        Assert.Single(ev.OfType<CoalitionFormed>());
        Assert.InRange(relBefore - Relations.Effective(u, Union, u.PlayerActor), 0f, u.Rules.CoalitionRelationLoss + 0.001f);
        Assert.Contains("Koalition gegen dich", CoalitionRules.MemberLine(u, Union));
        Assert.Contains("Mitglied", Alliances.ProposeIssue(u, Union));
        Assert.Equal("Koalitionspartner.", Wars.DeclareIssue(u, Union, Guild));
        // Bündnissystem löst die Koalitionsbündnisse trotz schlechter Beziehung nicht
        Relations.Set(u, Union, Guild, -0.5f); Relations.Set(u, Guild, Union, -0.5f);
        new AllianceSystem().Step(u, 100);
        Assert.True(Alliances.Allied(u, Union, Guild));
        // Hysterese: ein Sektor weniger (Anteil zwischen den Schwellen) hält sie
        var mine = u.Sectors.Values.Where(s => s.Owner == me).OrderBy(s => s.Id.Value).ToList();
        mine[0].Owner = Union;
        Assert.True(CoalitionRules.Share(u).Share >= u.Rules.CoalitionBreakShare);
        CoalitionRules.Step(u);
        Assert.NotNull(CoalitionRules.Current(u));
        // darunter zerfällt sie, Bündnisse weg, Abklingzeit
        mine[1].Owner = Union; mine[2].Owner = Union;
        CoalitionRules.Step(u);
        Assert.Null(CoalitionRules.Current(u));
        Assert.Single(ev.OfType<CoalitionDissolved>());
        Assert.False(Alliances.Allied(u, Union, Guild));
        foreach (var s in mine) s.Owner = me;
        CoalitionRules.Step(u);
        Assert.Null(CoalitionRules.Current(u));   // Abklingzeit
        u.Tick += u.Rules.CoalitionCooldownTicks;
        CoalitionRules.Step(u);
        Assert.NotNull(CoalitionRules.Current(u));
    }

    /// <summary>Gemeinsame Kriegserklärung nach der Gründungsfrist (stärkstes Mitglied führt), sofortiger Beitritt der übrigen, Mindestdauer sperrt Frieden.</summary>
    [Fact]
    public void Koalition_ErklaertGemeinsam_UndTrittBei_Mindestdauer()
    {
        var u = World();
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 2_000_000f;
        u.PlayerWallet.Credits = 2_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        var c = CoalitionRules.Current(u)!;
        Assert.Equal("Koalition zu jung.", CoalitionRules.DeclareIssue(u, c, out _));
        u.Tick += u.Rules.CoalitionDeclareDelayTicks;
        var ev = Capture(u);
        CoalitionRules.Step(u);
        Assert.Single(ev.OfType<CoalitionWarDeclared>());
        foreach (var f in new[] { Union, Guild, Montan }) Assert.True(Wars.AtWar(u, f, me), $"{f.Value}");
        Assert.Equal(2, ev.OfType<CoalitionJoinedWar>().Count());
        var w = Wars.PlayerWar(u, Guild)!;
        Assert.Contains("Koalitionskrieg", Wars.PeaceIssue(u, Guild));
        Assert.Contains("Koalitionskrieg", Wars.CeasefireIssue(u, Guild));
        u.Tick += u.Rules.CoalitionMinWarTicks;
        Assert.DoesNotContain("Koalitionskrieg", Wars.PeaceIssue(u, Guild) ?? "");
        // Abklingzeit: nach dem Frieden mit allen keine neue gemeinsame Erklärung
        foreach (var x in u.Wars.Where(x => x.Involves(me)).ToList()) Wars.MakePeace(u, x, "test");
        Assert.Empty(u.WelleM!.CoalitionWarSince);
        Assert.NotNull(CoalitionRules.DeclareIssue(u, c, out _));
        _ = w;
    }

    /// <summary>Beitritt, wenn ein Mitglied den Spieler bekriegt — höchstens bis zur Höchstzahl der Spielerkriege, Friedens-Abklingzeit beachtet.</summary>
    [Fact]
    public void Koalition_Beitritt_HoechstzahlUndFriedensAbklingzeit()
    {
        var u = World(r => r.CoalitionMaxPlayerWars = 2);
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 2_000_000f;   // Beitritt nur über der Rücklage
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        u.PeaceSince[(Math.Min(Montan.Value, me.Value), Math.Max(Montan.Value, me.Value))] = u.Tick;   // frischer Frieden mit Montanbund
        Wars.Declare(u, Union, me);
        CoalitionRules.Step(u);
        Assert.True(Wars.AtWar(u, Guild, me));
        Assert.False(Wars.AtWar(u, Montan, me));
        Assert.Equal(2, u.Wars.Count(w => w.Involves(me)));
    }

    /// <summary>Erklärt der Spieler einem Mitglied den Krieg, treten die anderen über den Beistandspakt bei — mit Mindestdauer (kein Sofortfrieden).</summary>
    [Fact]
    public void Koalition_SpielerGreiftAn_BeistandMitMindestdauer()
    {
        var u = World();
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 2_000_000f;
        u.PlayerWallet.Credits = 2_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        Assert.Null(Wars.PlayerDeclareIssue(u, Union));
        Wars.PlayerDeclare(u, Union);
        Assert.True(Wars.AtWar(u, Guild, me));
        Assert.Contains("Koalitionskrieg", Wars.PeaceIssue(u, Guild));
        Assert.Null(CoalitionRules.EndIssue(u, Wars.PlayerWar(u, Union)!, Union));   // der Angegriffene: der Spieler hat selbst angefangen
    }

    /// <summary>Ein Mitglied unter seiner Rücklage tritt nicht bei (der Beitritt soll keine Pflicht-Pleite auslösen).</summary>
    [Fact]
    public void Koalition_KeinBeitrittUnterDerRuecklage()
    {
        var u = World();
        var me = Me(u);
        u.Actors[Union].Treasury.Credits = 2_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        u.Actors[Guild].Treasury.Credits = FactionViability.Reserve(u, Guild) * 0.5f;
        Wars.Declare(u, Union, me);
        CoalitionRules.Step(u);
        Assert.False(Wars.AtWar(u, Guild, me));
        u.Actors[Guild].Treasury.Credits = 2_000_000f;
        CoalitionRules.Step(u);
        Assert.True(Wars.AtWar(u, Guild, me));
    }

    /// <summary>Flotte wächst mit der Spielerstärke — nur im Krieg gegen den Spieler bzw. in der Koalition; KI-KI unverändert; gedeckelt.</summary>
    [Fact]
    public void Flotte_WaechstMitSpielerstaerke_NurGegenSpieler()
    {
        var u = World();
        var me = Me(u);
        u.PlayerWallet.Credits = 0f;
        Assert.Equal(0, AiFleetScale.ExtraWarships(u, Union));
        Assert.Equal(u.Rules.MaxCapitalShipsPerFaction, AiFleetScale.MaxCapital(u, Union));
        Wars.Declare(u, Union, Guild);
        Assert.Equal(0, AiFleetScale.ExtraWarships(u, Union));   // KI gegen KI: unverändert
        Wars.Declare(u, Union, me);
        // Spielerstärke über Kriegsgeld erhöhen (Deckel PlayerWarMoneyCap beachtet)
        u.Rules.PlayerWarMoneyShare = 0f; u.Rules.PlayerWarMoneyCap = 0f;
        u.PlayerWallet.Credits = 20000f * 400f;   // ≈ 400 Stärke
        float ps = Wars.Strength(u, me);
        int expect = Math.Clamp((int)(ps / u.Rules.AiFleetStrengthPerWarship), 0, u.Rules.AiFleetMaxWarships - u.Rules.MaxWarshipsPerFaction);
        Assert.Equal(expect, AiFleetScale.ExtraWarships(u, Union));
        Assert.True(expect >= 2);
        Assert.Equal(0, AiFleetScale.ExtraWarships(u, Guild));
        u.PlayerWallet.Credits = 20000f * 100_000f;
        Assert.Equal(u.Rules.AiFleetMaxWarships - u.Rules.MaxWarshipsPerFaction, AiFleetScale.ExtraWarships(u, Union));
        Assert.Equal(u.Rules.AiFleetMaxCapital, AiFleetScale.MaxCapital(u, Union));
        Assert.Equal(u.Rules.AiFleetCapitalCooldownTicks, AiFleetScale.CapitalCooldown(u, Union));
        Assert.Equal(u.Rules.CapitalOrderCooldownTicks, AiFleetScale.CapitalCooldown(u, Guild));
        u.Rules.AiFleetScaling = false;
        Assert.Equal(0, AiFleetScale.ExtraWarships(u, Union));
    }

    /// <summary>Die Marine kauft im Spielerkrieg mehr Kriegsschiffe als die feste Obergrenze — nur aus dem verfügbaren Geld.</summary>
    [Fact]
    public void Marine_KauftUeberDieAlteObergrenze()
    {
        var u = World();
        var me = Me(u);
        u.Rules.PlayerWarMoneyShare = 0f; u.Rules.PlayerWarMoneyCap = 0f;
        u.PlayerWallet.Credits = 20000f * 1000f;
        u.Actors[Union].Treasury.Credits = 50_000_000f;
        Wars.Declare(u, Union, me);
        var navy = new NavySystem();
        for (int i = 0; i < 12; i++) { navy.Step(u, 100); u.Tick += 100; }
        int n = Wars.WarshipsOf(u, Union).Count;
        Assert.True(n > u.Rules.MaxWarshipsPerFaction, $"{n} Kriegsschiffe");
        Assert.True(n <= u.Rules.AiFleetMaxWarships);
        // ohne Geld kein Kauf über die Rücklage
        var u2 = World();
        u2.Rules.PlayerWarMoneyShare = 0f; u2.Rules.PlayerWarMoneyCap = 0f;
        u2.PlayerWallet.Credits = 20000f * 1000f;
        u2.Actors[Union].Treasury.Credits = FactionViability.Reserve(u2, Union);
        Wars.Declare(u2, Union, Me(u2));
        new NavySystem().Step(u2, 100);
        Assert.Empty(Wars.WarshipsOf(u2, Union));
    }

    /// <summary>Befund Koalitionslauf: ein Kriegsschiff unter der Rückzugsschwelle beginnt keine Belagerung mehr (vorher jeden Tick eine neue, sofort geflohen).</summary>
    [Fact]
    public void Kriegsschiff_UnterRueckzugsschwelle_BeginntKeineBelagerung()
    {
        var u = World();
        var me = Me(u);
        u.Actors[Union].Treasury.Credits = 50_000_000f;
        Wars.Declare(u, Union, Guild);
        var ship = NavySystem.Commission(u, Union);
        Assert.NotNull(ship);
        var target = u.StationsById().First(st => !st.IsBuildSite && u.FactionOf(st) == Guild && u.StationTypes[st.TypeKey].Government == GovernmentKind.None);
        var cmd = new AssaultCommand(target.Sector, target.Id);
        if (ship!.Transit is not null) u.FinishTransit(ship);
        u.MoveShip(ship, target.Sector);
        ship.Position = AssaultExecutor.Standoff(u, target.Sector, target.Position, ship);
        ship.Hull = ship.MaxHull * (u.Rules.WarshipRetreatHull - 0.02f);
        Assert.Equal(CommandStatus.Done, new AssaultExecutor().Step(u, ship, cmd, 1));
        Assert.False(u.Fights.IsEngaged(ship.Id));
        ship.Hull = ship.MaxHull;
        ship.Systems.MissilesMissing = 0f;
        Assert.Equal(CommandStatus.Running, new AssaultExecutor().Step(u, ship, cmd, 1));
        Assert.True(u.Fights.IsEngaged(ship.Id));
        _ = me;
    }

    /// <summary>Speichern/Laden mitten in Koalition, Koalitionskrieg und nach einer KI-Eingliederung: bitgleich (mit und ohne Spielerpolitik).</summary>
    [Fact]
    public void SpeichernLaden_Bitgleich()
    {
        var u = World();
        var me = Me(u);
        Wars.Declare(u, Union, Montan);
        u.Actors[Union].Treasury.Credits = 3_000_000f;
        DefeatMontan(u);
        AiAnnexRules.Step(u);
        u.Tick += u.Rules.AiAnnexGraceTicks;
        AiAnnexRules.Step(u);
        u.Actors[Guild].Treasury.Credits = 2_000_000f;
        GivePlayer(u, 3);
        u.WelleM!.Coalition = new CoalitionInfo { Since = u.Tick };
        u.WelleM.Coalition.Members.Add(Union.Value); u.WelleM.Coalition.Members.Add(Guild.Value);
        Wars.Declare(u, Union, me);
        u.WelleM.CoalitionWarSince[Union.Value] = u.Tick;
        var b = Roundtrip(u);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(b));
        Assert.Equal(UniverseHash.Compute(u, true, false), UniverseHash.Compute(b, true, false));
        Assert.Equal(u.WelleM.AnnexedBy.Count, b.WelleM!.AnnexedBy.Count);
        Assert.NotNull(b.WelleM.Coalition);
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(b, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(b));
    }
}
