using SpaceSim.Core.Combat;
using SpaceSim.Core.Comms;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Welle J: Eingliedern von Rumpffraktionen mit Sitz im fremden Sektor, friedlicher Bau in Banditensektoren, Revanchekrieg, Besitzwechsel mit Ereignis,
/// Gefolgsschiff gibt auf, veraltete Auftragsangebote, Not-Sitz nicht im gerade gewechselten Sektor, Rechenzeit (gleiche Wahl der Händler/Schürfer).
/// </summary>
public class WelleJTests
{
    readonly ITestOutputHelper _out;
    public WelleJTests(ITestOutputHelper o) => _out = o;

    /// <summary>Welle J zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleJ(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.AnnexWithForeignSeat = false;
        r.PlayerBuildBanditSectors = false;
        r.RevengeWars = false;
        r.FollowGiveUp = false;
        r.SeatStableTicks = 0;
    }

    static readonly FactionId Union = new(1), Guild = new(2), Montan = new(3), BanditF = new(4);
    static readonly SectorId Abgrund = new(11);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 2_000_000f;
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

    /// <summary>Fertige Spielerstation eines Typs an einem freien Platz im Sektor.</summary>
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

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.AnnexWithForeignSeat); Assert.False(c.PlayerBuildBanditSectors); Assert.False(c.RevengeWars); Assert.False(c.FollowGiveUp); Assert.Equal(0, c.SeatStableTicks);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.AnnexWithForeignSeat); Assert.True(r.PlayerBuildBanditSectors); Assert.True(r.RevengeWars); Assert.True(r.FollowGiveUp); Assert.Equal(12000, r.SeatStableTicks);
        RevertWelleJ(def);
        Assert.False(r.AnnexWithForeignSeat); Assert.False(r.RevengeWars); Assert.Equal(0, r.SeatStableTicks);
    }

    /// <summary>Ohne Spielerhandlung ändert Welle J nichts an der NPC-Welt (auch die Rechenzeit-Abkürzungen nicht).</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleJ_Bitgleich()
    {
        var on = WorldBuilder.Build(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson()));
        var offDef = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleJ(offDef);
        var off = WorldBuilder.Build(offDef);
        new SimulationRunner().Run(on, 3000);
        new SimulationRunner().Run(off, 3000);
        Assert.Null(on.WelleJ);
        Assert.Equal(UniverseHash.Compute(off), UniverseHash.Compute(on));
    }

    // ───────── J1: Eingliedern mit Sitz im fremden Sektor ─────────

    /// <summary>Rumpffraktion: kein eigener Sektor, aber Hauptquartier, Behörden und Kleinstationen in (jetzt) Spielersektoren.</summary>
    static void Rump(Universe u, FactionId f)
    {
        foreach (var s in u.Sectors.Values.Where(s => s.Owner == f)) s.Owner = Me(u);
        if (u.Factions.TryGetValue(f, out var fa)) fa.Territory.Clear();
    }

    [Fact]
    public void Eingliedern_RumpffraktionMitFremdsitz_Erfolg_NichtsBleibtHaengen()
    {
        var u = World();
        u.Rules.AnnexKeepsAuthorities = false;   // Welle J für sich: Behörden verschwinden (Welle P B4a lässt sie in Spielersektoren beim Spieler — WellePTests)
        Rump(u, Montan);
        Assert.True(SeatRelocation.HasSeat(u, Montan));
        Assert.Null(Annexation.Issue(u, Montan));
        var comms = CommsActions.Default();
        Assert.Contains(comms.Offers(u), o => o.Key == $"annex:{Montan.Value}" && o.Possible);
        var all = Annexation.StationsOf(u, Montan);
        var gov = all.Where(st => u.StationTypes[st.TypeKey].Government != GovernmentKind.None).Select(st => st.Id).ToList();
        var eco = all.Where(st => u.StationTypes[st.TypeKey].Government == GovernmentKind.None && !st.IsBuildSite).Select(st => st.Id).ToList();
        Assert.NotEmpty(gov);
        // Preis: nur die übernommenen Wirtschaftsstationen (Behörden verschwinden, fließen nicht ein)
        float expected = MathF.Ceiling(u.Rules.AnnexBaseCost + u.Rules.AnnexStationShare * eco.Sum(id => u.StationTypes[u.Stations[id].TypeKey].BuildCost));
        Assert.Equal(expected, Annexation.Price(u, Montan));
        // ein Fremdschiff mit Heimatbasis an einer Montanbund-Behörde, ein Krieg und ein Fahndungseintrag
        var foreign = u.ShipsById().First(s => s.Owner != (ActorId)Montan && s.Owner != u.PlayerActor && s.Role == ShipRole.Trader);
        foreign.HomeBase = gov[0];
        Wars.Declare(u, Guild, Montan);
        u.Actors[u.PlayerActor].Wanted[Montan] = new WantedRecord { Heat = 3f };
        var ev = Capture(u);
        var r = comms.Execute(u, $"annex:{Montan.Value}");
        Assert.True(r.Success, r.Message);
        _out.WriteLine(r.Message);
        Assert.All(eco, id => Assert.Equal(u.PlayerActor, u.Stations[id].Owner));
        Assert.All(gov, id => Assert.False(u.Stations.ContainsKey(id)));
        Assert.Equal(eco.Count, ev.OfType<StationOwnerChanged>().Count(e => e.Reason == "annexed"));
        Assert.DoesNotContain(u.Ships.Values, s => s.Owner == (ActorId)Montan);
        Assert.DoesNotContain(u.Ships.Values, s => gov.Contains(s.HomeBase));
        Assert.DoesNotContain(u.Wars, w => w.Involves(Montan));
        Assert.DoesNotContain(u.Alliances, a => a.Involves(Montan));
        Assert.False(u.Actors[u.PlayerActor].Wanted.ContainsKey(Montan));
        Assert.DoesNotContain(u.Missions, m => m.State == MissionState.Active && m.Client == (ActorId)Montan);
        Assert.False(u.IsNpcFaction(Montan));
        new SimulationRunner().Run(u, 2000);
        Assert.DoesNotContain(u.Stations.Values, st => st.Owner == (ActorId)Montan);
        var v = Roundtrip(u);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Eingliedern_RumpffraktionMitFremdsitz_OhneRegel_Abgelehnt()
    {
        var u = World(r => r.AnnexWithForeignSeat = false);
        Rump(u, Montan);
        Assert.Equal("Sie hat noch einen Sitz.", Annexation.Issue(u, Montan));
        Assert.False(Annexation.Defeated(u, Montan));
        var h0 = UniverseHash.Compute(u);
        Assert.False(CommsActions.Default().Execute(u, $"annex:{Montan.Value}").Success);
        Assert.Equal(h0, UniverseHash.Compute(u));
        // mit Regel, aber noch ein eigener Sektor: abgelehnt
        var v = World();
        Assert.NotNull(Annexation.Issue(v, Montan));
    }

    // ───────── J2: Abgrund friedlich gewinnbar ─────────

    [Fact]
    public void Banditensektor_Bau_TrotzFeindschaft_UndFriedlicheUebernahme()
    {
        var u = World();
        var abgrund = u.Sectors[Abgrund];
        Assert.True(Bandits.IsEstablished(u, abgrund.Owner));
        Assert.True(Relations.Effective(u, (ActorId)abgrund.Owner, u.PlayerActor) <= u.Rules.HostileRelation);
        Assert.Null(PlayerBuilding.ForeignIssue(u, abgrund));
        Assert.Null(PlayerBuilding.SectorIssue(u, Abgrund));
        // Ablehnung: eine gegen den Spieler gerichtete Sperre gilt weiter
        abgrund.Access.Enforced = true; abgrund.Access.EntryLevel = 1; abgrund.Access.Against = Me(u);
        Assert.NotNull(PlayerBuilding.ForeignIssue(u, abgrund));
        abgrund.Access.Against = null;
        // friedlich über Einfluss: genug eigene Stationen verschiedener Typen
        var types = PlayerBuilding.Catalog(u).Where(t => t.Export is null).Select(t => t.Key).ToList();
        var ev = Capture(u);
        for (int i = 0; i < 16 && abgrund.Owner != Me(u); i++)
        {
            PlayerStation(u, Abgrund, types[i % types.Count]);
            SectorControl.Update(u, abgrund);
        }
        _out.WriteLine($"Abgrund: Besitzer {abgrund.Owner.Value}, Einfluss Spieler {abgrund.Influence.GetValueOrDefault(Me(u)):0.00}");
        Assert.Equal(Me(u), abgrund.Owner);
        Assert.Contains(ev, e => e is SectorOwnerChanged so && so.Sector == Abgrund);
        // Banditen führen keinen Revanchekrieg (keine kriegsfähige Fraktion)
        Assert.NotNull(RevengeWar.Issue(u, BanditF));
    }

    [Fact]
    public void Banditensektor_OhneRegel_FeindschaftVerbietetBau()
    {
        var u = World(r => r.PlayerBuildBanditSectors = false);
        Assert.Contains("feindlich", PlayerBuilding.ForeignIssue(u, u.Sectors[Abgrund]) ?? "");
    }

    // ───────── J3: Revanchekrieg ─────────

    /// <summary>Nimmt der Fraktion einen Sektor über Einfluss (Behörden des Spielers).</summary>
    static void TakeSector(Universe u, Sector sec)
    {
        for (int i = 0; i < 8 && sec.Owner != Me(u); i++)
        {
            PlayerStation(u, sec.Id, "sector_hq");
            SectorControl.Update(u, sec);
        }
        Assert.Equal(Me(u), sec.Owner);
    }

    [Fact]
    public void Revanche_GrollAusSektorverlust_ErklaertKrieg()
    {
        var u = World(r => r.InfluenceFullStations = 0);
        var ev = Capture(u);
        var secs = u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).ToList();
        TakeSector(u, secs[0]);
        Assert.Equal(u.Rules.RevengeWarInfluenceWeight, RevengeWar.GrievanceOf(u, Union), 3);
        Assert.Contains("Groll", RevengeWar.Issue(u, Union) ?? "");   // 0,5 < 1
        TakeSector(u, secs[1]);
        Assert.Equal(1f, RevengeWar.GrievanceOf(u, Union), 3);
        Assert.NotNull(RevengeWar.Line(u, Union));
        u.Actors[Union].Treasury.Credits = 5_000_000f;
        u.PlayerWallet.Credits = 0f;
        _out.WriteLine($"Issue: {RevengeWar.Issue(u, Union) ?? "frei"} — Beziehung {Relations.Effective(u, Union, Me(u)):0.00}, Stärke {Wars.Strength(u, Union):0} gegen {Wars.Strength(u, Me(u)):0}");
        Assert.Null(RevengeWar.Issue(u, Union));
        Assert.True(Relations.Effective(u, Union, Me(u)) > Wars.DeclareThreshold(u, Union));   // ohne Revanche: kein Kriegsgrund
        Assert.True(RevengeWar.Try(u));
        Assert.True(Wars.AtWar(u, Union, Me(u)));
        Assert.Single(ev.OfType<RevengeWarDeclared>());
        Assert.Equal(0f, RevengeWar.GrievanceOf(u, Union));
        Assert.Equal(u.Tick, u.WelleJ!.LastRevenge[Union.Value]);
        // Speichern/Laden bitgleich (Groll, Abklingzeit, Sektorwechsel)
        var v = Roundtrip(u);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        new SimulationRunner().Run(u, 300);
        new SimulationRunner().Run(v, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Revanche_Ablehnungen()
    {
        // Welle K schaltet den Zweifrontenkrieg an; hier gilt die Welle-J-Regel (ein laufender Spielerkrieg sperrt)
        var u = World(r => { r.InfluenceFullStations = 0; r.RevengeDuringPlayerWar = false; });
        var secs = u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).ToList();
        TakeSector(u, secs[0]); TakeSector(u, secs[1]);
        u.Actors[Union].Treasury.Credits = 5_000_000f;
        u.PlayerWallet.Credits = 0f;
        Assert.Null(RevengeWar.Issue(u, Union));
        // der Spieler führt schon Krieg: höchstens einer zugleich
        var w = Wars.Declare(u, Guild, Me(u));
        Assert.Contains("schon Krieg", RevengeWar.Issue(u, Union) ?? "");
        // Frieden zu frisch
        Wars.MakePeace(u, w, "test");
        Assert.Null(RevengeWar.Issue(u, Union));
        u.PeaceSince[(Math.Min(Union.Value, Me(u).Value), Math.Max(Union.Value, Me(u).Value))] = u.Tick;
        Assert.Contains("Frieden", RevengeWar.Issue(u, Union) ?? "");
        u.PeaceSince.Clear();
        // viel stärkerer Spieler
        u.PlayerWallet.Credits = 2_000_000f;   // Kriegsstärke des Spielers > 0 (Kasse zählt gedeckelt)
        u.Rules.RevengeWarStrengthRatio = 1000f;
        Assert.Contains("schwach", RevengeWar.Issue(u, Union) ?? "");
        u.Rules.RevengeWarStrengthRatio = 1f;
        u.PlayerWallet.Credits = 0f;
        // keine Kriegskasse
        u.Actors[Union].Treasury.Credits = 0f;
        Assert.Contains("Kriegskasse", RevengeWar.Issue(u, Union) ?? "");
        u.Actors[Union].Treasury.Credits = 5_000_000f;
        // Abklingzeit nach einem Revanchekrieg
        Assert.True(RevengeWar.Try(u));
        Wars.MakePeace(u, Wars.Between(u, Union, Me(u))!, "test");
        u.Tick += u.Rules.PeaceCooldownTicks + 1;
        u.WelleJ!.Grievance[Union.Value] = 5f;
        Assert.Contains("Abklingzeit", RevengeWar.Issue(u, Union) ?? "");
    }

    [Fact]
    public void Revanche_SchalterAus_KeinGroll()
    {
        var u = World(r => { r.RevengeWars = false; r.InfluenceFullStations = 0; });
        var sec = u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).First();
        TakeSector(u, sec);
        Assert.Equal(0f, RevengeWar.GrievanceOf(u, Union));
        Assert.False(RevengeWar.Try(u));
    }

    /// <summary>Befund: in allen Testständen lagen die Beziehungen weit über der Erklärungsschwelle — die Untergrenze der Welle C liegt darüber.</summary>
    [Fact]
    public void Revanche_Ursache_UntergrenzeUeberErklaerungsschwelle()
    {
        var u = World();
        Assert.True(u.Rules.PlayerStandingFloor > u.Rules.WarDeclareRelation + 0.5f * u.Rules.LockAggressionShift);
        foreach (var f in u.NpcFactionIds().Where(f => Wars.CanWage(u, f)))
            Assert.True(u.Rules.PlayerStandingFloor > Wars.DeclareThreshold(u, f), $"Fraktion {f.Value}");
    }

    // ───────── J5: Besitzwechsel mit Ereignis ─────────

    [Fact]
    public void Besitzwechsel_Kauf_Kapitulation_HabenEreignis()
    {
        var u = World();
        var ev = Capture(u);
        var hq = u.StationsById().First(st => st.Owner == (ActorId)Union && StationProtection.KindOf(u, st) == GovernmentKind.Headquarters);
        Capitulation.Capitulate(u, hq, u.PlayerActor, u.PlayerActor);
        Assert.Contains(ev.OfType<StationOwnerChanged>(), e => e.Station == hq.Id && e.From == (ActorId)Union && e.To == u.PlayerActor && e.Reason == "capitulated");
        // Kauf in einem eigenen Sektor
        var sec = u.Sectors[hq.Sector];
        sec.Owner = Me(u);
        var cand = StationBuy.Candidates(u).First();
        Relations.Set(u, u.FactionOf(cand.Owner)!.Value, Me(u), 0.9f);
        Assert.Null(StationBuy.Issue(u, cand.Id));
        var from = cand.Owner;
        StationBuy.Buy(u, cand.Id);
        Assert.Contains(ev.OfType<StationOwnerChanged>(), e => e.Station == cand.Id && e.From == from && e.Reason == "bought");
    }

    // ───────── J6: Gefolgsschiff gibt auf ─────────

    static (Universe U, Ship Follower) Follower(bool rule)
    {
        var u = World(r => r.FollowGiveUp = rule);
        var yard = u.Stations[new StationId(18)];
        var m = u.ShipModels["pickaxe"];
        var f = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
        u.AddShip(f);
        f.RecomputeStats(u);
        // Ziel: ein NPC-Schiff in einem anderen Sektor; nach dem Befehl alle Tore dorthin zu (unerreichbar)
        var target = u.ShipsById().First(s => s.Owner != u.PlayerActor && s.Sector != yard.Sector && s.Transit is null && s.Role == ShipRole.Police);
        Assert.True(Commands.Give(u, f, new FollowCommand(target.Id), out var msg, ignoreCapacity: true), msg);
        foreach (var g in u.Gates.Values.Where(g => g.Sector == target.Sector).ToList()) GateAccess.SetState(u, g, GateState.Closed);
        foreach (var g in u.Gates.Values.Where(g => u.Gates.TryGetValue(g.Target, out var far) && far.Sector == target.Sector).ToList()) GateAccess.SetState(u, g, GateState.Closed);
        return (u, f);
    }

    [Fact]
    public void Gefolge_ZielUnerreichbar_GibtMitGrundAuf()
    {
        var (u, f) = Follower(true);
        var ev = Capture(u);
        new SimulationRunner().Run(u, (u.Rules.FollowGiveUpTries + 2) * OrderMove.RetryTicks);
        var gave = Assert.Single(ev.OfType<FollowGaveUp>());
        _out.WriteLine(gave.Reason);
        Assert.Contains("nicht erreichbar", gave.Reason);
        Assert.Null(f.Command);
        Assert.Contains(ev.OfType<CommandEnded>(), e => e.Ship == f.Id && e.Outcome == "failed");
    }

    [Fact]
    public void Gefolge_OhneRegel_WartetWeiter()
    {
        var (u, f) = Follower(false);
        var ev = Capture(u);
        new SimulationRunner().Run(u, (u.Rules.FollowGiveUpTries + 2) * OrderMove.RetryTicks);
        Assert.Empty(ev.OfType<FollowGaveUp>());
        Assert.IsType<FollowCommand>(f.Command);
    }

    // ───────── J7: veraltete Angebote ─────────

    [Fact]
    public void Auftragsangebot_StationWeg_KeineAusnahme_Abgelehnt()
    {
        var u = World();
        new SimulationRunner().Run(u, 120);
        var ship = u.Ships[u.PlayerShip];
        var offer = u.MissionOffers.FirstOrDefault(o => o.Args.TryGetValue("target", out var tg) && tg != o.At.Value.ToString());
        Assert.NotNull(offer);
        offer!.Args["channel"] = "comms";
        var target = new StationId(int.Parse(offer.Args["target"]));
        Departures.RemoveStation(u, u.Stations[target], DepartureReason.Destroyed, "test");
        Assert.True(MissionRules.OfferStale(u, offer));
        var comms = CommsActions.Default();
        var offers = comms.Offers(u);   // vorher KeyNotFoundException in PreviewLine
        Assert.DoesNotContain(offers, o => o.Key == $"mission:accept:{offer.Id}");
        Assert.False(comms.Preview(u, $"mission:accept:{offer.Id}").Possible);
        Assert.Contains("abgelaufen", MissionRules.AcceptIssue(u, offer.Id, ship, remote: true) ?? "");
        Assert.False(comms.Execute(u, $"mission:accept:{offer.Id}").Success);
        // Angebotsstation selbst weg
        var other = u.MissionOffers.First(o => o != offer && u.Stations.ContainsKey(o.At));
        other.Args["channel"] = "comms";
        Departures.RemoveStation(u, u.Stations[other.At], DepartureReason.Destroyed, "test");
        comms.Offers(u);
        // Fehlerrunde 2: Angebote einer entfernten Station werden mit entfernt (vorher Karteileiche „abgelaufen“)
        Assert.DoesNotContain(u.MissionOffers, o => o.Id == other.Id);
        Assert.NotNull(MissionRules.AcceptIssue(u, other.Id, ship, remote: true));
    }

    // ───────── J8: Not-Sitz nicht im gerade gewechselten Sektor ─────────

    [Fact]
    public void NotSitz_NichtImGeradeGewechseltenSektor()
    {
        foreach (bool rule in new[] { true, false })
        {
            var u = World(r => { r.SeatStableTicks = rule ? 12000 : 0; r.SeatRelocationStrict = true; });
            var own = u.Sectors.Values.Where(s => s.Owner == Union).ToList();
            foreach (var s in own) SectorFlips.Note(u, s, Me(u), Union);   // gerade vom Spieler zurückerobert
            var hq = u.StationsById().First(st => st.Owner == (ActorId)Union && StationProtection.KindOf(u, st) == GovernmentKind.Headquarters);
            Departures.RemoveStation(u, hq, DepartureReason.Destroyed, "test");
            u.Actors[Union].Treasury.Credits = 10_000_000f;
            var seat = SeatRelocation.Ensure(u, Union);
            _out.WriteLine($"Regel {rule}: Not-Sitz {(seat is null ? "keiner" : u.Sectors[seat.Sector].Name)}");
            if (rule)
            {
                Assert.Null(seat);
                // nach der Frist darf er wieder
                u.Tick += u.Rules.SeatStableTicks + 1;
                Assert.NotNull(SeatRelocation.Ensure(u, Union));
            }
            else Assert.NotNull(seat);
        }
    }
}
