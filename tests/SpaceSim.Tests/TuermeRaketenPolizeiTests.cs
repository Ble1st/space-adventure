using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Handytest „Türme, Raketen, Polizei“ (docs/KAMPF.md): (1) Raketen fliegen zuerst geradeaus, dann zum Ziel (Regel <c>missileLaunchStraight</c>);
/// (2) Angriffe auf Gesetzlose sind kein Verbrechen (Regel <c>lawfulTargets</c>).
/// </summary>
public class TuermeRaketenPolizeiTests
{
    readonly ITestOutputHelper _out;
    public TuermeRaketenPolizeiTests(ITestOutputHelper o) => _out = o;

    static readonly SectorId Nebelmark = new(9);

    /// <summary>Rücknahme für die Referenz-Hash-Tests (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertTuermeRaketenPolizei(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.MissileLaunchStraight = false; r.LawfulTargets = false;
    }

    static Universe World(bool straight, bool lawful)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.MissileLaunchStraight = straight;
        def.Rules.LawfulTargets = lawful;
        var u = WorldBuilder.Build(def, null, "war");
        u.Rules.PlayerRaids = false;
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(0f, 0f));
        u.PlayerSector = Nebelmark;
        return u;
    }

    static void Place(Universe u, Ship s, SectorId sector, Vec2 pos)
    {
        if (s.Transit is not null) u.FinishTransit(s);
        s.Order = null; s.Phase = TradePhase.Idle; s.MinePhase = MinePhase.Idle;
        if (s.Sector != sector) u.MoveShip(s, sector);
        s.Position = pos;
        s.DockedAt = default;
    }

    static Ship Raider(Universe u, string model, SectorId sector, Vec2 pos)
    {
        var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
        var s = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, sector, 0f, 0f, model);
        u.AddShip(s);
        s.Position = pos; s.DockedAt = default;
        return s;
    }

    // ───────── Raketen: erst geradeaus ─────────

    static (Universe U, MissileFlight F, Encounter E, Vec2 Target) Fire(bool straight)
    {
        var u = World(straight, false);
        var me = u.Ships[u.PlayerShip];
        int slot = me.Fit.FindIndex(k => k is not null && u.Modules.TryGetValue(k, out var m) && Missiles.IsMissile(m));
        Assert.True(slot >= 0, "Bollwerk hat einen Raketenwerfer");
        var foe = Raider(u, "falcon", Nebelmark, new Vec2(-90f, 0f));   // Backbord, Bug zeigt nach −Y
        var shot = PlayerGunnery.TryFire(u, me, slot, foe.Id, 0f);
        Assert.Equal(GunResult.Fired, shot.Result);
        var e = u.Fights.Of(me.Id)!;
        Assert.True(e.Spatial);
        return (u, e.Missiles.Single(), e, foe.Position);
    }

    [Fact]
    public void Rakete_FliegtZuerstZehnMeterGeradeaus_DannZumZiel()
    {
        var (u, f, e, target) = Fire(true);
        Assert.Equal(0f, f.Dir.X, 3); Assert.Equal(-1f, f.Dir.Y, 3);   // Bug des Spielerschiffs
        float total = f.Total;
        Assert.True(total > 90f);   // Umweg: geradeaus 10 m, dann zum Ziel
        var from = f.From;
        for (float s = 0.5f; s <= 10f; s += 0.5f)
        {
            f.Left = total - s;
            var p = Missiles.PositionOf(u, e, f);
            Assert.Equal(from.X, p.X, 2);
            Assert.Equal(from.Y - s, p.Y, 2);   // schnurgerade entlang des Bugs
        }
        f.Left = total - 40f;
        var later = Missiles.PositionOf(u, e, f);
        Assert.True(later.X < from.X - 8f, $"danach dreht sie zum Ziel ({later})");
        f.Left = 0f;
        var end = Missiles.PositionOf(u, e, f);
        Assert.True(Vec2.Distance(end, target) < 0.01f);
        Vec2 prev = from;   // Bahn ist stetig (kein Sprung)
        for (float s = 0.25f; s <= total; s += 0.25f) { f.Left = total - s; var p = Missiles.PositionOf(u, e, f); Assert.True(Vec2.Distance(prev, p) < 1.2f, $"Sprung bei {s}"); prev = p; }
    }

    [Fact]
    public void Rakete_SchalterAus_FliegtGeradeZumZiel()
    {
        var (u, f, e, target) = Fire(false);
        Assert.Equal(default, f.Dir);
        Assert.Equal(Vec2.Distance(f.From, target), f.Total, 2);
        f.Left = f.Total - 5f;
        var p = Missiles.PositionOf(u, e, f);
        Assert.True(p.X < f.From.X - 4.9f);   // sofort zum Ziel
    }

    [Fact]
    public void Rakete_SpeichernLaden_BehaeltStartrichtung()
    {
        var (u, f, _, _) = Fire(true);
        var loaded = UniverseSerializer.FromSave(UniverseSerializer.ToSave(u, DateTimeOffset.UnixEpoch));
        var lf = loaded.Fights.Encounters.First(x => x.Missiles.Count > 0).Missiles.Single();
        Assert.Equal(f.Dir, lf.Dir);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(loaded));
    }

    // ───────── Gesetzlose Ziele ─────────

    [Fact]
    public void Piratenversteck_AngriffIstKeinVerbrechen_MitSchalter()
    {
        var uOn = World(false, true);
        var uOff = World(false, false);
        var hideout = uOn.StationsById().First(st => st.TypeKey == "pirate_hideout" && uOn.IsNpcFaction(uOn.Sectors[st.Sector].Owner));
        var hOff = uOff.Stations[hideout.Id];
        Assert.Equal(AttackVerdict.Kind.Crime, AttackVerdict.Of(uOff, hOff));   // altes Verhalten: Verbrechen beim Sektorbesitzer
        Assert.Equal(AttackVerdict.Kind.Lawless, AttackVerdict.Of(uOn, hideout));
        var me = uOn.PlayerActor;
        var authorities = Wanted.ReportAssault(uOn, me, hideout.Sector, hideout.Owner, "assault_station", kill: true);
        Assert.Empty(authorities);
        Assert.Empty(uOn.Actors[me].Wanted);
        var old = Wanted.ReportAssault(uOff, uOff.PlayerActor, hideout.Sector, hideout.Owner, "assault_station", kill: true);
        Assert.NotEmpty(old);
        Assert.NotEmpty(uOff.Actors[uOff.PlayerActor].Wanted);
    }

    [Fact]
    public void Piratenschiff_KeinVerbrechen_RechtschaffenesSchiffSchon()
    {
        var u = World(false, true);
        var pirate = u.ShipsById().First(ThreatMap.IsRaider);
        Assert.False(LawfulTarget.IsCrime(u, Nebelmark, pirate.Owner));
        var trader = u.ShipsById().First(s => s.Role == ShipRole.Trader && s.Owner != u.PlayerActor && !LawfulTarget.Lawless(u, s.Owner));
        Assert.True(LawfulTarget.IsCrime(u, trader.Sector, trader.Owner));
        Assert.NotEmpty(Wanted.ReportAssault(u, u.PlayerActor, trader.Sector, trader.Owner));
        Assert.NotEmpty(u.Actors[u.PlayerActor].Wanted);
    }

    [Fact]
    public void GesuchtesZiel_IstStraflosBeiDerSuchendenBehoerde()
    {
        var u = World(false, true);
        var trader = u.ShipsById().First(s => s.Role == ShipRole.Trader && s.Owner != u.PlayerActor && !LawfulTarget.Lawless(u, s.Owner));
        var sector = trader.Sector;
        var auth = Wanted.AssaultAuthorities(u, sector, trader.Owner);
        Assert.NotEmpty(auth);
        Assert.True(LawfulTarget.IsCrime(u, sector, trader.Owner));
        var actor = u.Actors[trader.Owner];
        foreach (var f in auth) actor.Wanted[f] = new WantedRecord { Heat = 100f, LastCrimeTick = u.Tick };
        Assert.False(LawfulTarget.IsCrime(u, sector, trader.Owner));   // die Behörde sucht ihn selbst
        u.Rules.LawfulTargets = false;
        Assert.True(LawfulTarget.IsCrime(u, sector, trader.Owner));    // Schalter aus: wie bisher
    }

    [Fact]
    public void Schalter_StandardweltAn_RevertAus()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.MissileLaunchStraight);
        Assert.True(def.Rules.LawfulTargets);
        RevertTuermeRaketenPolizei(def);
        var u = WorldBuilder.Build(def);
        Assert.False(u.Rules.MissileLaunchStraight || u.Rules.LawfulTargets);
    }
}
