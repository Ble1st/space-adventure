using SpaceSim.Core.Comms;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Tests;

/// <summary>
/// Baustellen-Paket (docs/POLITIK.md „Gründungen als Baustelle“): Büro, Firmensitz, Sektorbehörde, Hauptquartier und Polizeiwache des Spielers entstehen als
/// Baustelle; erst die fertige Station wirkt. Dazu die Anzeige-Ableitungen (Baustand, Namenszug) und das Schweben des Bauschiffs an der Baustelle.
/// </summary>
public class GruendungsBaustellenTests
{
    static readonly SectorId Nebelmark = new(9);

    /// <summary>Rücknahme (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): Gründungen sofort fertig, keine Spieler-Polizeiwache.</summary>
    internal static void RevertFounding(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.FoundingSites = false;
        r.PlayerPolice = false;
    }

    static Universe World(Action<EconomyRules>? tweak = null, ulong seed = 1)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.FoundingSites = true; def.Rules.PlayerPolice = true;   // TestWorlds.Def schaltet aus; hier eigens an
        tweak?.Invoke(def.Rules);
        return WorldBuilder.Build(def, seed);
    }

    /// <summary>Spieler reich, aktives Schiff abgedockt im Sektor.</summary>
    static Ship Ready(Universe u, SectorId sector, float credits = 2_000_000f)
    {
        u.Player.Treasury.Credits = credits;
        var ship = u.Ships[u.PlayerShip];
        if (ship.DockedAt.Value != 0) PlayerFleet.Undock(u, ship);
        u.MoveShip(ship, sector);
        ship.Position = new Vec2(0f, 0f);
        return ship;
    }

    static Station Finish(Universe u, Station site)
    {
        var bs = site.Site!;
        foreach (var (g, units) in bs.Required) site.Stock(g).Amount = units;
        return ConstructionRules.Complete(u, site);
    }

    [Fact]
    public void Schalter_CodeAus_StandardweltAn_TestWeltAus()
    {
        var code = new EconomyRules();
        Assert.False(code.FoundingSites); Assert.False(code.PlayerPolice);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.FoundingSites && def.Rules.PlayerPolice);
        Assert.False(TestWorlds.Def().Rules!.FoundingSites);
        RevertFounding(def);
        Assert.False(def.Rules.FoundingSites);
    }

    [Fact]
    public void Sektorbehoerde_EntstehtAlsBaustelle_ErstFertigWirkt()
    {
        var u = World();
        var ship = Ready(u, Nebelmark);
        float before = u.Player.Treasury.Credits;
        Assert.Null(PlayerSeats.FoundIssue(u, Nebelmark));
        var site = PlayerSeats.Found(u, Nebelmark);
        Assert.True(site.IsBuildSite);
        Assert.Equal("sector_hq", site.Site!.TypeKey);
        Assert.Equal(u.PlayerActor, site.Owner);
        Assert.True(before - u.Player.Treasury.Credits > 1f);   // Treuhandgeld aus der Kasse
        Assert.Equal(before - u.Player.Treasury.Credits, site.Credits, 1);
        Assert.Empty(PlayerSeats.Seats(u));
        Assert.NotEqual(u.PlayerFaction, u.Sectors[Nebelmark].Owner);   // noch kein Einfluss
                Assert.NotNull(PlayerSeats.FoundIssue(u, Nebelmark));

        var st = Finish(u, site);
        Assert.False(st.IsBuildSite);
        Assert.Single(PlayerSeats.Seats(u));
        Assert.Equal(u.PlayerFaction, u.Sectors[Nebelmark].Owner);
        _ = ship;
    }

    [Fact]
    public void SchalterAus_AlterWeg_SofortFertig()
    {
        var u = World(r => r.FoundingSites = false);
        Ready(u, Nebelmark);
        var st = PlayerSeats.Found(u, Nebelmark);
        Assert.False(st.IsBuildSite);
        Assert.Single(PlayerSeats.Seats(u));
    }

    [Fact]
    public void ComminsAktion_SeatFound_MeldetBaustelle()
    {
        var u = World();
        Ready(u, Nebelmark);
        var comms = CommsActions.Default();
        var offer = comms.Preview(u, $"seat:found:{Nebelmark.Value}");
        Assert.True(offer.Possible, offer.Reason);
        Assert.Contains("Baustelle", offer.Preview);
        var res = comms.Execute(u, $"seat:found:{Nebelmark.Value}");
        Assert.True(res.Success, res.Message);
        Assert.Contains("Baustelle", res.Message);
        Assert.Single(PlayerFounding.PendingSites(u));
    }

    [Fact]
    public void Hauptquartier_Firmensitz_Buero_AlsBaustelle()
    {
        var u = World(r => { r.PlayerHqMinClass = 0; r.PlayerFirmSeatMinClass = 0; r.PlayerOfficeMinClass = 0; });
        Ready(u, Nebelmark);
        var seat = Finish(u, PlayerSeats.Found(u, Nebelmark));
        Assert.Equal(u.PlayerFaction, u.Sectors[Nebelmark].Owner);
        u.Player.Treasury.Credits = 2_000_000f;
        // Hauptquartier
        Assert.Null(PlayerHq.FoundIssue(u, Nebelmark));
        var hqSite = PlayerHq.Found(u, Nebelmark);
        Assert.True(hqSite.IsBuildSite);
        Assert.Null(PlayerHq.Current(u));
        Assert.Contains("baust", PlayerHq.FoundIssue(u, Nebelmark));
        var hq = Finish(u, hqSite);
        Assert.Equal(hq.Id, PlayerHq.Current(u)!.Id);
        // Firmensitz
        u.Player.Treasury.Credits = 2_000_000f;
        Assert.Null(PlayerSeatsOffices.SeatIssue(u, Nebelmark));
        var fsSite = PlayerSeatsOffices.FoundSeat(u, Nebelmark);
        Assert.True(fsSite.IsBuildSite);
        Assert.Null(PlayerSeatsOffices.Seat(u));
        Assert.NotNull(PlayerSeatsOffices.SeatIssue(u, Nebelmark));
        Finish(u, fsSite);
        Assert.NotNull(PlayerSeatsOffices.Seat(u));
        Assert.True(PlayerSeatsOffices.CommandBonus(u, u.PlayerActor) > 0);
        _ = seat;
    }

    [Fact]
    public void Polizeiwache_NurMitEigenerBehoerde_AlsBaustelle()
    {
        var u = World();
        Ready(u, Nebelmark);
        Assert.Contains("Sektorbehörde", PlayerPolice.FoundIssue(u, Nebelmark));
        Finish(u, PlayerSeats.Found(u, Nebelmark));
        u.Player.Treasury.Credits = 2_000_000f;
        Assert.Null(PlayerPolice.FoundIssue(u, Nebelmark));
        var site = PlayerPolice.Found(u, Nebelmark);
        Assert.True(site.IsBuildSite);
        Assert.Empty(PlayerPolice.Stations(u));
        Assert.NotNull(PlayerPolice.FoundIssue(u, Nebelmark));   // eine je Sektor
        var st = Finish(u, site);
        Assert.Single(PlayerPolice.Stations(u));
        Assert.Equal(GovernmentKind.Police, StationProtection.KindOf(u, st));
        Assert.Null(PlayerPolice.CloseIssue(u, st.Id));
        PlayerPolice.Close(u, st.Id);
        Assert.Empty(PlayerPolice.Stations(u));
        // andere Sektoren: ohne eigene Behörde nicht
        Assert.Contains("Sektorbehörde", PlayerPolice.FoundIssue(u, new SectorId(1)));
    }

    [Fact]
    public void PolizeiSchalterAus_KeinBau()
    {
        var u = World(r => r.PlayerPolice = false);
        Ready(u, Nebelmark);
        Assert.Contains("abgeschaltet", PlayerPolice.FoundIssue(u, Nebelmark));
        Assert.Empty(new PoliceAction().Offers(u));
    }

    [Fact]
    public void Baustand_ProzentMaterialUndMontage()
    {
        var u = World();
        Ready(u, Nebelmark);
        var site = PlayerSeats.Found(u, Nebelmark);
        var s0 = ConstructionInfo.Of(u, site)!;
        Assert.Equal(0, s0.Percent);
        Assert.NotEmpty(s0.Missing);
        Assert.False(s0.Assembling);
        Assert.StartsWith("Baustelle ", ConstructionInfo.Tag(u, site));
        Assert.EndsWith("· 0 %", ConstructionInfo.Tag(u, site));
        var g0 = site.Site!.Required.Keys.OrderBy(g => g.Value).First();
        site.Stock(g0).Amount = site.Site.Required[g0];
        var s1 = ConstructionInfo.Of(u, site)!;
        Assert.InRange(s1.Overall, 0.001f, 0.8f);
        foreach (var (g, units) in site.Site.Required) site.Stock(g).Amount = units;
        var s2 = ConstructionInfo.Of(u, site)!;
        Assert.Equal(0.8f, s2.Overall, 3);   // Material voll, Montage 0
        Assert.Empty(s2.Missing);
        Assert.Contains(site.Id, ConstructionInfo.OwnSites(u).Select(x => x.Site.Id));
    }

    [Fact]
    public void Bauschiff_SchwebtNebenDerBaustelle_ArbeitetBeiMontage()
    {
        var u = World();
        Ready(u, Nebelmark);
        var site = PlayerSeats.Found(u, Nebelmark);
        foreach (var (g, units) in site.Site!.Required) site.Stock(g).Amount = units;
        var m = u.ShipModels["foreman"];
        var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, site, 0f);
        s.DockedAt = default;
        u.AddShip(s);
        Assert.True(Commands.Give(u, s, new BuildCommand(site.Id), out var msg, ignoreCapacity: true), msg);
        s.Position = site.DockPoint(s.Id);   // der Liegeplatz der Simulation
        var sim = new SimulationRunner();
        sim.Run(u, 4);
        Assert.Equal(site.Id, site.Site!.Builder == s.Id ? site.Id : default);
        var snap = Materializer.Snapshot(u, Nebelmark, u.Tick).First(x => x.Id == s.Id);
        float d = Vec2.Distance(snap.Position, site.Position);
        Assert.InRange(d, site.Radius + 6f, site.Radius + 13f);   // am Rand, nicht im Körper
        var toSite = (site.Position - snap.Position).Normalized();
        Assert.True(snap.Direction.X * toSite.X + snap.Direction.Y * toSite.Y > 0.99f);    // dem Rumpf zugewandt
        Assert.True(snap.Working || site.Site.Complete(site));
        // die Simulation baut fertig
        sim.Run(u, u.Rules.ConstructionAssemblyTicks + 60);
        Assert.False(u.Stations[site.Id].IsBuildSite);
    }

    [Fact]
    public void Gruendungsbaustelle_SpeichernLaden_Bitgleich()
    {
        var u = World();
        Ready(u, Nebelmark);
        PlayerSeats.Found(u, Nebelmark);
        new SimulationRunner().Run(u, 200);
        var (back, _) = SaveGameJson.Read(SaveGameJson.Write(u, new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero)));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(back));
        Assert.Single(PlayerFounding.PendingSites(back));
    }
}
