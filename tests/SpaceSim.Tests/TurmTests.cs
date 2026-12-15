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
/// „Türme richten aus“ (docs/KAMPF.md): Drehgeschwindigkeit nach Modulgröße, Schuss nur bei zeigendem Turm, Werferbogen 270°, Begrenzung fester Slots,
/// Linien-Gefechte (Ausrichtzeit), Schalter aus = altes Verhalten, Speichern/Laden bitgleich. Dazu die Messung vorher/nachher (Falke gegen Leviathan).
/// </summary>
public class TurmTests
{
    readonly ITestOutputHelper _out;
    public TurmTests(ITestOutputHelper o) => _out = o;

    static readonly SectorId Nebelmark = new(9);

    /// <summary>Turmregel zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): Türme feuern ohne Ausrichtzeit, Werfer mit dem Slotbogen.</summary>
    internal static void RevertTurretTracking(WorldDef def) => (def.Rules ??= new EconomyRules()).TurretTracking = false;

    /// <summary>Kriegstest-Welt (Spieler im Bollwerk) mit dem Schalter wie gewünscht; Spieler in Nebelmark, kein Überfall auf ihn.</summary>
    static Universe World(bool on)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.TurretTracking = on;
        def.Rules.ModelSlotArcs = true;   // Standardwelt: die engeren Bögen echter Türme stehen im Modell (slotArcs), nicht mehr in der Klasse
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

    static Ship Cop(Universe u, string model, SectorId sector, Vec2 pos)
    {
        var cop0 = u.ShipsById().First(ThreatMap.IsPolice);
        var s = WorldBuilder.NewShip(u, u.NewShipId(), cop0.Role, cop0.Owner, sector, 0f, 0f, model);
        u.AddShip(s);
        s.Position = pos; s.DockedAt = default;
        return s;
    }

    static Module Mod(Universe u, string key) => u.Modules[key];

    [Fact]
    public void Drehgeschwindigkeit_NachModulgroesse_UndModulwert()
    {
        var u = World(true);
        var r = u.Rules;
        Assert.Equal(180f, TurretTracking.TurnRate(r, Mod(u, "weapon_laser_s")));
        Assert.Equal(90f, TurretTracking.TurnRate(r, Mod(u, "weapon_laser_m")));
        Assert.Equal(45f, TurretTracking.TurnRate(r, Mod(u, "weapon_laser_l")));
        var own = new Module { Key = "x", Size = SlotSize.L, Stats = new() { ["damage"] = 5f, ["turnRate"] = 33f } };
        Assert.Equal(33f, TurretTracking.TurnRate(r, own));
    }

    [Fact]
    public void Turm_DrehtMitDerRate_UndHaeltAmZiel()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        int laser = me.Fit.IndexOf("weapon_laser_s");
        Assert.True(laser >= 0);
        var target = me.Position + new Vec2(-100f, 0f);   // Peilung +90 (Backbord)
        TurretTracking.Advance(u, me, 0f, me.Position, target, 0.25f);
        Assert.Equal(45f, TurretTracking.DeltaOf(me, laser), 3);   // S: 180 °/s × 0,25 s
        TurretTracking.Advance(u, me, 0f, me.Position, target, 0.25f);
        TurretTracking.Advance(u, me, 0f, me.Position, target, 0.25f);
        Assert.Equal(90f, TurretTracking.DeltaOf(me, laser), 3);   // am Ziel angehalten, nicht darüber hinaus
        Assert.True(TurretTracking.Aligned(u, me, laser, 0f, me.Position, target));
        // zurück in die Ruhelage: ohne Ziel dreht der Turm heim und der Zustand verschwindet
        for (int i = 0; i < 8; i++) TurretTracking.Advance(u, me, 0f, me.Position, null, 0.25f);
        Assert.Null(me.Systems.TurretDelta);
    }

    [Fact]
    public void Turmwaffe_FeuertNurBeiZeigendemTurm()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        int laser = me.Fit.IndexOf("weapon_laser_s");
        var foe = Raider(u, "falcon", Nebelmark, new Vec2(-30f, 0f));   // Backbord, 30 m
        Assert.Equal(BayState.Aligning, PlayerGunnery.State(u, me, laser, 0f, foe.Id));
        var early = PlayerGunnery.TryFire(u, me, laser, foe.Id, 0f);
        Assert.Equal(GunResult.Aligning, early.Result);
        TurretTracking.StepPlayer(u, me, 0f, foe.Position, 0.25f);   // 45° von 90°
        Assert.Equal(BayState.Aligning, PlayerGunnery.State(u, me, laser, 0f, foe.Id));
        TurretTracking.StepPlayer(u, me, 0f, foe.Position, 0.25f);   // am Ziel
        Assert.Equal(BayState.Ready, PlayerGunnery.State(u, me, laser, 0f, foe.Id));
        Assert.Equal(GunResult.Fired, PlayerGunnery.TryFire(u, me, laser, foe.Id, 0f).Result);
    }

    [Fact]
    public void SchalterAus_TurmFeuertSofort_KeinWinkelzustand()
    {
        var u = World(false);
        var me = u.Ships[u.PlayerShip];
        int laser = me.Fit.IndexOf("weapon_laser_s");
        var foe = Raider(u, "falcon", Nebelmark, new Vec2(-30f, 0f));
        Assert.Equal(BayState.Ready, PlayerGunnery.State(u, me, laser, 0f, foe.Id));
        TurretTracking.StepPlayer(u, me, 0f, foe.Position, 1f);
        Assert.Null(me.Systems.TurretDelta);
        Assert.Equal(120f, Gunnery.BayOf(u, me, me.Fit.IndexOf("missile_launcher_s"), Mod(u, "missile_launcher_s")).ArcDegrees);   // Slotbogen wie vorher
    }

    [Fact]
    public void Werfer_BogenVon270Grad_UmDieStellungsrichtung()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        int rl = me.Fit.IndexOf("missile_launcher_s");
        var m = Mod(u, "missile_launcher_s");
        Assert.Equal(135f, Gunnery.BayOf(u, me, rl, m).ArcDegrees);   // halber Winkel; Slotbogen war 120
        var from = new Vec2(0f, 0f);
        // Peilung 130° (Backbord hinten) liegt im Bogen, 140° nicht; ganz ohne Drehen des Werfers
        Vec2 At(float bearingDeg) => new(-MathF.Sin(bearingDeg * MathF.PI / 180f), -MathF.Cos(bearingDeg * MathF.PI / 180f));
        Assert.True(Gunnery.InArc(u, me, rl, m, 0f, from, At(130f) * 50f));
        Assert.False(Gunnery.InArc(u, me, rl, m, 0f, from, At(140f) * 50f));
        Assert.True(Gunnery.InArc(u, me, rl, m, 0f, from, At(-130f) * 50f));
        Assert.False(TurretTracking.IsTurretModule(u, m));
        TurretTracking.StepPlayer(u, me, 0f, At(130f) * 50f, 1f);
        Assert.Equal(0f, TurretTracking.DeltaOf(me, rl));   // Werfer drehen nicht
    }

    [Fact]
    public void FesterSlot_DrehtNurImSlotbogen()
    {
        var u = World(true);
        var cruiser = Raider(u, "battlecruiser", Nebelmark, new Vec2(200f, 200f));
        int slot = cruiser.Fit.IndexOf("weapon_laser_l");   // Bug, Bogen 120, Größe L (45 °/s)
        Assert.True(slot >= 0);
        Assert.Equal(120f, TurretTracking.SlotArc(cruiser, slot));
        var behind = cruiser.Position + new Vec2(0f, 100f);   // Peilung 180
        for (int i = 0; i < 40; i++) TurretTracking.Advance(u, cruiser, 0f, cruiser.Position, behind, 0.25f);
        Assert.Equal(120f, MathF.Abs(TurretTracking.DeltaOf(cruiser, slot)), 3);   // am Anschlag
        Assert.False(TurretTracking.Aligned(u, cruiser, slot, 0f, cruiser.Position, behind));
        Assert.False(TurretTracking.CanReach(u, cruiser, slot, 0f, cruiser.Position, behind));
        var side = cruiser.Position + new Vec2(-100f, 0f);   // Peilung +90, im Bogen
        for (int i = 0; i < 40; i++) TurretTracking.Advance(u, cruiser, 0f, cruiser.Position, side, 0.25f);
        Assert.Equal(90f, TurretTracking.DeltaOf(cruiser, slot), 3);
        Assert.True(TurretTracking.Aligned(u, cruiser, slot, 0f, cruiser.Position, side));
        // L dreht langsam: 45 °/s → 0,25 s = 11,25 °
        TurretTracking.Reset(cruiser);
        TurretTracking.Advance(u, cruiser, 0f, cruiser.Position, side, 0.25f);
        Assert.Equal(11.25f, TurretTracking.DeltaOf(cruiser, slot), 3);
    }

    [Fact]
    public void Linie_ZielwechselKostetAusrichtzeit()
    {
        var u = World(true);
        var a = Cop(u, "bastion", new SectorId(4), new Vec2(60f, 0f));
        var b = Raider(u, "bastion", new SectorId(4), new Vec2(-60f, 0f));
        var e = Engage.StartIntercept(u, a, b);
        Assert.False(e.Spatial);
        var p = e.Of(a.Id)!;
        p.Target = b.Id;
        for (int i = 0; i < p.Timers.Count; i++) p.Timers[i] = 0f;
        int laser = a.Fit.IndexOf("weapon_laser_s");
        TurretTracking.LineRetarget(u, p, a);
        Assert.Equal(0.5f, p.Timers[laser], 3);   // S: 90° ÷ 180 °/s
        Assert.Equal(b.Id, p.AimTarget);
        p.Timers[laser] = 0f;
        TurretTracking.LineRetarget(u, p, a);   // gleiches Ziel: keine neue Zeit
        Assert.Equal(0f, p.Timers[laser]);
        Assert.Null(a.Systems.TurretDelta);   // auf der Linie keine Winkel
    }

    [Fact]
    public void Zustand_GehashtNurWennGesetzt_UndSpeichernLadenBitgleich()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        var h0 = UniverseHash.Compute(u);
        TurretTracking.Advance(u, me, 0f, me.Position, me.Position + new Vec2(-100f, 0f), 0.25f);
        Assert.NotNull(me.Systems.TurretDelta);
        Assert.NotEqual(h0, UniverseHash.Compute(u));
        TurretTracking.Reset(me);
        Assert.Equal(h0, UniverseHash.Compute(u));

        // mitten im räumlichen Gefecht: speichern, laden, weiterlaufen
        var foe = Cop(u, "bastion", Nebelmark, new Vec2(-80f, 0f));
        Place(u, me, Nebelmark, new Vec2(0f, 0f));
        var e = Engage.StartIntercept(u, foe, Raider(u, "bastion", Nebelmark, new Vec2(80f, 10f)));
        Assert.True(e.Spatial);
        var runner = new SimulationRunner();
        foreach (var pp in e.Participants) pp.Dir = new Vec2(0f, 1f);   // Bug quer zu den Gegnern: die Türme müssen drehen
        for (int i = 0; i < 2; i++) runner.Step(u);
        Assert.Contains(u.ShipsById(), s => s.Systems.TurretDelta is not null);   // NPC-Türme haben gedreht
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.Equal(u.ShipsById().Count(s => s.Systems.TurretDelta is not null), v.ShipsById().Count(s => s.Systems.TurretDelta is not null));
        var r2 = new SimulationRunner();
        for (int i = 0; i < 200; i++) { runner.Step(u); r2.Step(v); }
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Gefechtsende_TuermeZurueckInRuhelage()
    {
        var u = World(true);
        var a = Cop(u, "bastion", Nebelmark, new Vec2(60f, 0f));
        var b = Raider(u, "bastion", Nebelmark, new Vec2(-60f, 0f));
        var e = Engage.StartIntercept(u, a, b);
        var runner = new SimulationRunner();
        e.Of(a.Id)!.Dir = new Vec2(0f, 1f);   // Bug quer zum Gegner: die Türme müssen drehen
        e.Of(b.Id)!.Dir = new Vec2(0f, -1f);
        for (int i = 0; i < 2; i++) runner.Step(u);
        Assert.True(a.Systems.TurretDelta is not null || b.Systems.TurretDelta is not null);
        CombatSystem.Finish(u, e, "ended");
        Assert.Null(a.Systems.TurretDelta);
        Assert.Null(b.Systems.TurretDelta);
    }

    [Fact]
    public void Standardwelt_Schalter_AnUndZurueckgenommen()
    {
        Assert.False(new EconomyRules().TurretTracking);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.TurretTracking);
        RevertTurretTracking(def);
        Assert.False(WorldBuilder.Build(def).Rules.TurretTracking);
    }

    // ───────── Messung vorher/nachher: Falke gegen Leviathan (räumlich, Spielersektor) ─────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Messung_FalkeGegenLeviathan(bool on)
    {
        var u = World(on);
        var falcon = Raider(u, "falcon", Nebelmark, new Vec2(150f, 0f));
        var cruiser = Cop(u, "battlecruiser", Nebelmark, new Vec2(-150f, 0f));
        var e = Engage.StartIntercept(u, cruiser, falcon);
        var runner = new SimulationRunner();
        int t = 0;
        for (; t < 4800 && u.Fights.Encounters.Contains(e); t++) runner.Step(u);
        var pc = e.Of(cruiser.Id); var pf = e.Of(falcon.Id);
        _out.WriteLine($"Falke gegen Leviathan, Türme {(on ? "an" : "aus")}: {t} Ticks = {t / 4f:0} s, Schüsse {e.Shots}, Treffer {e.Hits}, " +
                       $"Leviathan {pc?.Exit} Rumpf {cruiser.Hull:0}/{cruiser.MaxHull:0}, Falke {pf?.Exit} Rumpf {falcon.Hull:0}/{falcon.MaxHull:0}");
        Assert.DoesNotContain(e, u.Fights.Encounters);
    }
}
