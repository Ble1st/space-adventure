using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Tests;

/// <summary>Baustelle ohne Liegeplatz (docs/STATIONEN.md): kein <c>DockedAt</c> an Baustellen, Lieferung und Treuhandzahlung unverändert, Materialübergabe des Spielers im Raum.</summary>
public class BaustellenAndockTests
{
    /// <summary>Rücknahme (ganz zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): Ankunft an der Baustelle = angedockt wie bisher.</summary>
    internal static void RevertSiteNoDock(WorldDef def) => (def.Rules ??= new EconomyRules()).SiteNoDock = false;

    static Universe World(bool on = true)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.SiteNoDock = on;
        return WorldBuilder.Build(def, 1);
    }

    /// <summary>Baustelle des Spielers (Solarkraftwerk) in seinem Sektor, Schiff abgedockt am Rand mit Fracht der Stückliste.</summary>
    static (Station Site, Ship Ship, GoodId Good) Setup(Universe u)
    {
        var ship = u.Ships[u.PlayerShip];
        if (ship.DockedAt.Value != 0) PlayerFleet.Undock(u, ship);
        var sec = u.Sectors[ship.Sector];
        var spot = StationLifecycleSystem.FindFreeSpot(u, sec)!.Value;
        var site = ConstructionRules.StartSite(u, u.StationTypes["solar_plant"], sec.Id, spot, u.PlayerActor, 20000f, null, null, u.PlayerActor, reuseAbandoned: false);
        ship.Position = site.DockPoint(ship.Id);
        var good = site.Site!.Required.Keys.OrderBy(g => g.Value).First();
        ship.CargoCapacity = 500;
        ship.Cargo[good] = 20f;
        return (site, ship, good);
    }

    [Fact]
    public void Schalter_CodeAus_StandardweltAn_TestWeltAus()
    {
        Assert.False(new EconomyRules().SiteNoDock);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.SiteNoDock);
        Assert.False(TestWorlds.Def().Rules!.SiteNoDock);
        RevertSiteNoDock(def);
        Assert.False(def.Rules.SiteNoDock);
    }

    [Fact]
    public void Ankunft_AnBaustelle_KeinLiegeplatz_FertigeStationSchon()
    {
        var u = World();
        var (site, ship, _) = Setup(u);
        Assert.Equal(default, u.StationAt(site.Sector, ship.Position));
        Assert.NotNull(Docking.Issue(u, site, ship));
        var off = World(false);
        var (site2, ship2, _) = Setup(off);
        Assert.Equal(site2.Id, off.StationAt(site2.Sector, ship2.Position));
        Assert.Null(Docking.Issue(off, site2, ship2));
    }

    [Fact]
    public void FinishTransit_ParktAmRand_OhneDockedAt()
    {
        var u = World();
        var (site, ship, _) = Setup(u);
        ship.Position = site.Position + new Vec2(300f, 0f);
        Assert.True(Travel.Start(u, ship, site.Sector, site.DockPoint(ship.Id)));
        u.FinishTransit(ship);
        Assert.Equal(default, ship.DockedAt);
        Assert.True(Vec2.Distance(ship.Position, site.Position) - site.Radius < 10f);
    }

    [Fact]
    public void Uebergabe_VerkauftZuTreuhandpreisen_MeldetLieferung()
    {
        var u = World();
        var (site, ship, good) = Setup(u);
        int delivered = 0;
        u.Events.Raised += e => { if (e is ConstructionDelivered cd && cd.Site == site.Id) delivered++; };
        float wallet = u.WalletOf(ship).Credits, escrow = site.Credits, stock = site.Market[good].Amount;
        Assert.Equal(site.Id, SiteHandover.Nearest(u, ship)?.Id);
        Assert.Null(SiteHandover.Issue(u, ship, site));
        Assert.True(SiteHandover.Deliver(u, ship, site, out var msg), msg);
        Assert.Contains("Material übergeben", msg);
        Assert.True(u.WalletOf(ship).Credits > wallet);
        Assert.True(site.Credits < escrow);
        Assert.True(site.Market[good].Amount > stock);
        Assert.True(delivered > 0);
        Assert.Equal(default, ship.DockedAt);
    }

    [Fact]
    public void Uebergabe_Gruende_ZuWeit_NichtsGebraucht_SchalterAus()
    {
        var u = World();
        var (site, ship, _) = Setup(u);
        ship.Position = site.Position + new Vec2(400f, 0f);
        Assert.Contains("weit", SiteHandover.Issue(u, ship, site));
        Assert.Null(SiteHandover.Nearest(u, ship));
        ship.Position = site.DockPoint(ship.Id);
        ship.Cargo.Clear();
        Assert.Contains("braucht nichts", SiteHandover.Issue(u, ship, site));
        var off = World(false);
        var (s2, sh2, _) = Setup(off);
        Assert.NotNull(SiteHandover.Issue(off, sh2, s2));
    }

    [Fact]
    public void SpeichernLaden_RegelBleibt_UebergabeGleich()
    {
        var u = World();
        var (site, ship, _) = Setup(u);
        var (u2, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UtcNow));
        Assert.True(u2.Rules.SiteNoDock);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(u2));
        Assert.True(SiteHandover.Deliver(u2, u2.Ships[ship.Id], u2.Stations[site.Id], out var msg), msg);
    }

    [Fact]
    public void Lauf_KeinSchiffLiegtAnBaustelleAngedockt()
    {
        var u = World();
        var run = new SimulationRunner();
        int sitesSeen = 0, dockedAtSite = 0;
        for (int i = 0; i < 400; i++)
        {
            run.Run(u, 50);
            sitesSeen += u.Stations.Values.Count(x => x.IsBuildSite);
            foreach (var sh in u.Ships.Values)
                if (sh.DockedAt.Value != 0 && u.Stations.TryGetValue(sh.DockedAt, out var st) && st.IsBuildSite) dockedAtSite++;
        }
        Assert.True(sitesSeen > 0, "keine Baustelle im Lauf");
        Assert.Equal(0, dockedAtSite);
    }
}
