using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Fehlerrunde (Prüfer: 34 von 41 Kopfgeldaufträgen scheiterten mit −0,03 Ansehen, die Kaperer lagen ~27 % der Zeit angedockt): läuft die Frist ab, während das
/// Ziel angedockt liegt oder unter den Geschützen seines Verstecks steht, scheitert der Auftrag straffrei (Regel <see cref="EconomyRules.BountyShelteredAtDeadline"/>).
/// </summary>
public class KopfgeldFristTests
{
    /// <summary>Referenzhash-Tests: Regel aus (Welle-A-Verhalten). Erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>.</summary>
    internal static void RevertBountyShelter(WorldDef def) => (def.Rules ??= new EconomyRules()).BountyShelteredAtDeadline = false;

    static Universe World()
    {
        var u = TestWorlds.DefaultOff();
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 50_000f;
        return u;
    }

    /// <summary>Angenommener Kopfgeldauftrag auf <paramref name="raider"/>, das Ziel hat sein Versteck schon einmal verlassen (Welle A greift nicht).</summary>
    static (Mission M, FactionId F, Station Hq) Accepted(Universe u, Ship raider)
    {
        var hq = u.StationsById().First(st => BountyMission.IsOfferStation(u, st) && u.FactionOf(st.Owner) is { } f && u.IsNpcFaction(f));
        var m = new Mission { Type = BountyMission.KeyId, Client = hq.Owner, At = hq.Id, Deadline = u.Tick + 10, Reserved = 500f, Deposit = 50f };
        m.Args["target"] = raider.Id.Value.ToString();
        m.Args["actor"] = raider.Owner.Value.ToString();
        m.Args["lastSector"] = raider.Sector.Value.ToString();
        m.Args["lastX"] = "0"; m.Args["lastY"] = "0";
        m.Args["left"] = "1";
        u.Missions.Add(m);
        return (m, u.FactionOf(hq.Owner)!.Value, hq);
    }

    static Ship Raider(Universe u, bool docked)
    {
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        var home = u.Stations[raider.HomeBase];
        if (raider.Transit is not null) u.FinishTransit(raider);
        if (docked)
        {
            u.MoveShip(raider, home.Sector);
            raider.Position = home.DockPoint(raider.Id);
            raider.DockedAt = home.Id;
        }
        else
        {
            var other = u.Sectors.Keys.OrderBy(s => s.Value).First(s => s != home.Sector);
            u.MoveShip(raider, other);
            raider.Position = new Vec2(10, 10);
            raider.DockedAt = default;
            Assert.False(BountyMission.Sheltered(u, raider));
        }
        return raider;
    }

    static (float Rel, float Wallet, List<MissionFailed> Failed) Expire(Universe u, Mission m, FactionId f)
    {
        float rel = Relations.Effective(u, f, u.PlayerFaction!.Value);
        float wallet = u.PlayerWallet.Credits;
        var failed = new List<MissionFailed>();
        u.Events.Raised += e => { if (e is MissionFailed mf) failed.Add(mf); };
        u.Tick += 20;
        new BountyMission().Check(u, m);
        Assert.Equal(MissionState.Failed, m.State);
        return (rel, wallet, failed);
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_Ruecknahme()
    {
        Assert.False(new EconomyRules().BountyShelteredAtDeadline);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.BountyShelteredAtDeadline);
        SchutzKonvoiTests.RevertSchutz(def);
        Assert.False(def.Rules.BountyShelteredAtDeadline);
    }

    [Fact]
    public void ZielAmFristendeAngedockt_Straffrei_PfandZurueck_EhrlicheMeldung()
    {
        var u = World();
        var raider = Raider(u, docked: true);
        var (m, f, hq) = Accepted(u, raider);
        var (rel, wallet, failed) = Expire(u, m, f);
        Assert.Equal(rel, Relations.Effective(u, f, u.PlayerFaction!.Value), 4);
        Assert.Equal(wallet + 50f, u.PlayerWallet.Credits, 2);
        Assert.False(u.MissionFactions.TryGetValue(hq.Owner.Value, out var fs) && fs.BlockedUntil > u.Tick);
        var ev = Assert.Single(failed);
        Assert.Contains("angedockt", ev.Reason);
        Assert.Contains("kein Ansehensverlust", ev.Reason);
    }

    [Fact]
    public void ZielFreiImRaum_ScheiternMitAnsehensverlust()
    {
        var u = World();
        var raider = Raider(u, docked: false);
        var (m, f, _) = Accepted(u, raider);
        var (rel, wallet, failed) = Expire(u, m, f);
        Assert.True(Relations.Effective(u, f, u.PlayerFaction!.Value) < rel - 0.001f);
        Assert.Equal(wallet, u.PlayerWallet.Credits, 2);   // Pfand verfällt
        Assert.DoesNotContain("kein Ansehensverlust", Assert.Single(failed).Reason);
    }

    [Fact]
    public void RegelAus_AngedocktesZiel_WieWelleA_MitAnsehensverlust()
    {
        var u = World();
        u.Rules.BountyShelteredAtDeadline = false;
        var raider = Raider(u, docked: true);
        var (m, f, _) = Accepted(u, raider);
        var (rel, _, _) = Expire(u, m, f);
        Assert.True(Relations.Effective(u, f, u.PlayerFaction!.Value) < rel - 0.001f);
    }
}
