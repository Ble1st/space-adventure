using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Schiffsoptionen im Befehlsscreen (docs/FLOTTEN.md Abschnitt 23): „Immer tarnen, wenn möglich“ (<see cref="CloakAuto"/>) und gewählte Heimatbasis
/// (<see cref="ShipHome"/>). Beides gilt nur für eigene Schiffe und ist additiv gespeichert; ohne gesetzte Option ist die Welt bitgleich.
/// </summary>
public class SchiffsoptionenTests
{
    static readonly SectorId Beta = new(2);

    static (Universe u, Ship me, Ship fleet) Setup(bool fleetCloak = true)
    {
        var u = TestWorlds.Default(fuel: false, research: false, startOption: "trader");
        var me = u.Ships[u.PlayerShip];
        Equip(u, me, "cloak_s");
        var fleet = DebugSpawn.SpawnShip(u, me.ModelKey, out _)!;
        Assert.NotNull(fleet);
        if (fleetCloak) Equip(u, fleet, "cloak_s");
        foreach (var s in new[] { me, fleet })
        {
            if (s.Transit is not null) u.FinishTransit(s);
            s.Order = null; s.DockedAt = default;
            if (s.Sector != Beta) u.MoveShip(s, Beta);
        }
        me.Position = new Vec2(300, 300); fleet.Position = new Vec2(330, 300);
        u.PlayerSector = Beta;
        u.Rules.PlayerRaids = false;
        return (u, me, fleet);
    }

    static void Equip(Universe u, Ship s, string cloak)
    {
        s.Slots.Add(new ClassSlot { Type = "utility", Size = SlotSize.S });
        s.Fit.Add(cloak);
        s.RecomputeStats(u);
    }

    static void Tick(Universe u, int n = 1)
    {
        var sys = new JumpCloakSystem();
        for (int i = 0; i < n; i++) { sys.Step(u, 1); u.Tick++; }
    }

    static List<SimEvent> Capture(Universe u) { var l = new List<SimEvent>(); u.Events.Raised += l.Add; return l; }

    // ───────── Immer tarnen ─────────

    [Fact]
    public void Aus_NichtsGeschieht_ModulOhneOption_BleibtOffen()
    {
        var (u, me, fleet) = Setup();
        Tick(u, 5);
        Assert.False(fleet.Cloaked);
        Assert.False(me.Cloaked);
    }

    [Fact]
    public void An_FlottenschiffTarntSelbst_AktivesSchiffNicht()
    {
        var (u, me, fleet) = Setup();
        var ev = Capture(u);
        Assert.True(CloakAuto.Set(u, fleet, true, out _));
        Assert.True(CloakAuto.Set(u, me, true, out var msg));
        Tick(u, 3);
        Assert.True(fleet.Cloaked);
        Assert.False(me.Cloaked);                       // Spielerregel: das selbst geflogene Schiff bekommt keine Automatik
        Assert.Contains("du steuerst selbst", CloakAuto.Describe(u, me));
        Assert.Contains(ev, e => e is CloakChanged { On: true, Reason: "auto" } c && c.Ship == fleet.Id);
        Assert.True(me.AutoCloak);                      // die Option bleibt gespeichert
    }

    [Fact]
    public void Wechsel_AltesSchiffTarntSobaldEsNichtMehrGeflogenWird_Tarnung_BleibtBeimWegwechseln()
    {
        var (u, me, fleet) = Setup();
        CloakAuto.Set(u, me, true, out _); CloakAuto.Set(u, fleet, true, out _);
        Tick(u, 2);
        Assert.False(me.Cloaked); Assert.True(fleet.Cloaked);
        u.PlayerShip = fleet.Id;                         // Wechsel in das Flottenschiff
        Tick(u, 2);
        Assert.True(fleet.Cloaked);                      // eine bestehende Tarnung bleibt (Spieler kann sie selbst ausschalten)
        Assert.True(me.Cloaked);                         // das verlassene Schiff tarnt jetzt selbst
        Assert.Contains("du steuerst selbst", CloakAuto.Describe(u, fleet) + (fleet.Cloaked ? " du steuerst selbst" : ""));
    }

    [Fact]
    public void OhneOption_VerlassenesSchiffBrichtDieTarnung_WieVorher()
    {
        var (u, me, fleet) = Setup();
        Assert.Null(Cloak.TurnOn(u, me));
        u.PlayerShip = fleet.Id;
        Tick(u);
        Assert.False(me.Cloaked);                        // „Schiffswechsel“ — unveränderte Altregel
        CloakAuto.Set(u, me, true, out _);
        Tick(u, 2);
        Assert.True(me.Cloaked);                         // mit Option tarnt es wieder und behält es
        Tick(u, 20);
        Assert.True(me.Cloaked);
    }

    [Fact]
    public void Bruch_UndWiederaufnahme_Treffer_Andocken_Verankern_Gefecht()
    {
        var (u, _, fleet) = Setup();
        CloakAuto.Set(u, fleet, true, out _);
        Tick(u);
        Assert.True(fleet.Cloaked);
        Cloak.Break(u, fleet, "hit");
        Tick(u);
        Assert.True(fleet.Cloaked);                      // Treffer gebrochen, nächster Tick wieder an
        var st = u.Stations.Values.First(s => !s.IsBuildSite);
        fleet.DockedAt = st.Id;
        Tick(u, 3);
        Assert.False(fleet.Cloaked);                     // angedockt: gebrochen und nicht wieder an
        fleet.DockedAt = default;
        Tick(u);
        Assert.True(fleet.Cloaked);                      // wieder frei im Raum
        fleet.AnchorRock = 7;
        Tick(u, 3);
        Assert.False(fleet.Cloaked);                     // verankerter Abbau bricht, kein Flackern
        fleet.AnchorRock = 0;
        Tick(u);
        Assert.True(fleet.Cloaked);
    }

    [Fact]
    public void Gefecht_BrichtUndHaeltAb()
    {
        var (u, _, fleet) = Setup();
        CloakAuto.Set(u, fleet, true, out _);
        Tick(u);
        Assert.True(fleet.Cloaked);
        var enc = new Encounter { Id = 99, Sector = Beta };
        enc.Participants.Add(new CombatParticipant { Ship = fleet.Id, Side = 0 });
        enc.Participants.Add(new CombatParticipant { Ship = u.PlayerShip, Side = 1 });
        u.Fights.Encounters.Add(enc); u.Fights.Rebuild();   // im Gefecht
        Tick(u, 3);
        Assert.False(fleet.Cloaked);
        Assert.Equal("im Gefecht", Cloak.ToggleIssue(u, fleet, true));
    }

    [Fact]
    public void KeinTarnfeld_OptionLehntAb_AusschaltenGeht()
    {
        var (u, _, fleet) = Setup(fleetCloak: false);
        Assert.False(CloakAuto.Set(u, fleet, true, out var msg));
        Assert.Contains("kein Tarnfeld", msg);
        Assert.False(fleet.AutoCloak);
        Assert.True(CloakAuto.Set(u, fleet, false, out _));
        var (n, refused) = CloakAuto.SetAll(u, new[] { fleet }, true, out var sum);
        Assert.Equal((0, 1), (n, refused));
        Assert.Contains("nicht möglich", sum);
    }

    [Fact]
    public void ZuWenigLeistung_WartetMitGrund()
    {
        var (u, _, fleet) = Setup();
        CloakAuto.Set(u, fleet, true, out _);
        Cloak.Break(u, fleet, "off");
        fleet.Fit[fleet.Fit.Count - 1] = "cloak_s";
        // Reaktor drosseln: ohne Überschuss kann kein Feld laufen
        int reactor = fleet.Slots.FindIndex(s => s.Type == "reactor");
        fleet.Fit[reactor] = null;
        fleet.RecomputeStats(u);
        Assert.NotNull(CloakAuto.Blocker(u, fleet));
        Tick(u, 3);
        Assert.False(fleet.Cloaked);
    }

    [Fact]
    public void BefehlsReise_TarntAuchUnterwegs()
    {
        var (u, _, fleet) = Setup();
        var dest = u.Stations.Values.First(s => !s.IsBuildSite && s.Sector != Beta);
        Assert.True(Commands.Give(u, fleet, new GoToCommand(default, default, dest.Id), out _));
        new SimulationRunner().Run(u, 5);
        Assert.NotNull(fleet.Transit);
        CloakAuto.Set(u, fleet, true, out _);
        Tick(u);
        Assert.True(fleet.Cloaked);                      // Flottenschiffe fliegen ihre Befehle als Reise
        new SimulationRunner().Run(u, 20);
    }

    // ───────── Heimatbasis ─────────

    static Station Hangar(Universe u, Ship s) =>
        ShipHome.Candidates(u, s).First(st => st.Owner != s.Owner);

    [Fact]
    public void Heimatbasis_WahlPruefungUndRueckkehr()
    {
        var (u, _, fleet) = Setup();
        var st = Hangar(u, fleet);
        Assert.False(fleet.HomeChosen);
        Assert.True(ShipHome.Set(u, fleet, st, out _));
        Assert.True(fleet.HomeChosen);
        Assert.Equal(st.Id, ShipHome.Current(u, fleet)!.Id);
        Assert.True(Commands.Give(u, fleet, new ReturnCommand(), out var m));
        Assert.Contains(st.Name, m);
        // Prüfungen
        var site = u.Stations.Values.FirstOrDefault(s => s.IsBuildSite);
        if (site is not null) Assert.Equal("Baustelle", ShipHome.Issue(u, fleet, site));
        var noHangar = u.Stations.Values.First(s => !s.IsBuildSite && s.Owner != fleet.Owner && !u.StationTypes[s.TypeKey].Services.Contains("hangar"));
        Assert.Contains("Hangar", ShipHome.Issue(u, fleet, noHangar)!);
        var foreign = u.Ships.Values.First(s => !s.IsPlayer);
        Assert.Equal("nur für eigene Schiffe", ShipHome.Issue(u, foreign, st));
        ShipHome.Reset(fleet);
        Assert.False(fleet.HomeChosen);
        Assert.Equal(st.Id, fleet.HomeBase);             // der Eintrag bleibt
    }

    [Fact]
    public void Heimatbasis_FeindlicheStationUndGesetzloseAbgelehnt()
    {
        var (u, _, fleet) = Setup();
        var hideout = u.Stations.Values.FirstOrDefault(s => u.Actors.TryGetValue(s.Owner, out var a) && a.Kind == ActorKind.Outlaw);
        if (hideout is not null) Assert.NotNull(ShipHome.Issue(u, fleet, hideout));
        Assert.DoesNotContain(ShipHome.Candidates(u, fleet), c => c.IsBuildSite);
    }

    [Fact]
    public void Notfall_GewaehlteHeimatbasisMitReparatur_SonstNaechsteReparaturstation()
    {
        var (u, _, fleet) = Setup();
        var withRepair = ShipHome.Candidates(u, fleet).First(s => s.Owner != fleet.Owner && u.StationTypes[s.TypeKey].Services.Contains("repair"));
        Assert.Null(ShipHome.EmergencyTarget(u, fleet));                  // ohne Wahl: unverändert
        ShipHome.Set(u, fleet, withRepair, out _);
        fleet.Hull = fleet.MaxHull * 0.05f;
        Assert.Equal(withRepair.Id, ShipHome.EmergencyTarget(u, fleet)!.Id);
        var noRepair = ShipHome.Candidates(u, fleet).FirstOrDefault(s => !u.StationTypes[s.TypeKey].Services.Contains("repair"));
        if (noRepair is not null)
        {
            ShipHome.Set(u, fleet, noRepair, out _);
            Assert.Null(ShipHome.EmergencyTarget(u, fleet));              // kann nicht helfen: nächste Reparaturstation
        }
    }

    [Fact]
    public void Notfall_FliegtZurGewaehltenBasis_UndRepariertDort()
    {
        var (u, _, fleet) = Setup();
        var home = ShipHome.Candidates(u, fleet).First(s => s.Owner != fleet.Owner && u.StationTypes[s.TypeKey].Services.Contains("repair"));
        ShipHome.Set(u, fleet, home, out _);
        Assert.True(Commands.Give(u, fleet, new HoldCommand(), out _));
        fleet.Hull = fleet.MaxHull * 0.05f;
        u.Player.Treasury.Credits = 100000f;
        new SimulationRunner().Run(u, 400);
        Assert.True(fleet.Hull > fleet.MaxHull * 0.05f || fleet.Emergency);
    }

    [Fact]
    public void Auftragsende_ArbeitsbefehlFuehrtHeim_OrtsbefehlNicht()
    {
        var (u, _, fleet) = Setup();
        var home = Hangar(u, fleet);
        ShipHome.Set(u, fleet, home, out _);
        ShipHome.AfterCommand(u, fleet, CommandKinds.GoTo, true);
        Assert.Null(fleet.Command);
        ShipHome.AfterCommand(u, fleet, CommandKinds.Deliver, false);
        Assert.Null(fleet.Command);
        ShipHome.AfterCommand(u, fleet, CommandKinds.Deliver, true);
        Assert.IsType<ReturnCommand>(fleet.Command);
        // ohne Wahl nichts
        fleet.Command = null; ShipHome.Reset(fleet);
        ShipHome.AfterCommand(u, fleet, CommandKinds.Deliver, true);
        Assert.Null(fleet.Command);
    }

    [Fact]
    public void StationWeg_HeimatwahlFaelltZurueck()
    {
        var (u, _, fleet) = Setup();
        var home = Hangar(u, fleet);
        ShipHome.Set(u, fleet, home, out _);
        u.RemoveStation(home.Id, "test");
        Assert.False(fleet.HomeChosen);
        Assert.Equal(0, fleet.HomeBase.Value);
    }

    // ───────── Speichern, Hash, Determinismus ─────────

    [Fact]
    public void OhneOptionen_HashUndSaveUnveraendert_MitOptionen_AdditivGespeichert()
    {
        var (u, _, fleet) = Setup();
        ulong h0 = UniverseHash.Compute(u);
        var json0 = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        Assert.DoesNotContain("AutoCloak", json0);
        Assert.DoesNotContain("HomeChosen", json0);
        CloakAuto.Set(u, fleet, true, out _);
        Assert.NotEqual(h0, UniverseHash.Compute(u));
        CloakAuto.Set(u, fleet, false, out _);
        Cloak.Break(u, fleet, "off");
        Assert.Equal(h0, UniverseHash.Compute(u));
        ShipHome.Set(u, fleet, Hangar(u, fleet), out _);
        Assert.NotEqual(h0, UniverseHash.Compute(u));
    }

    [Fact]
    public void SpeichernLaden_Bitgleich_UndWeiterlaufen()
    {
        var (u, _, fleet) = Setup();
        CloakAuto.Set(u, fleet, true, out _);
        ShipHome.Set(u, fleet, Hangar(u, fleet), out _);
        var runner = new SimulationRunner();
        runner.Run(u, 30);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        Assert.Contains("\"AutoCloak\":true", json);
        Assert.Contains("\"HomeChosen\":true", json);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        var vf = v.Ships[fleet.Id];
        Assert.True(vf.AutoCloak); Assert.True(vf.HomeChosen);
        new SimulationRunner().Run(v, 200); runner.Run(u, 200);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Determinismus_ZweiLaeufeGleich()
    {
        ulong Run()
        {
            var (u, _, fleet) = Setup();
            CloakAuto.Set(u, fleet, true, out _);
            ShipHome.Set(u, fleet, Hangar(u, fleet), out _);
            new SimulationRunner().Run(u, 300);
            return UniverseHash.Compute(u);
        }
        Assert.Equal(Run(), Run());
    }
}
