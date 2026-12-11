using SpaceSim.Core;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Kampf nach dem Handy-Test (docs/KAMPF.md „Lebhafte Manöver und Stationsverteidigung“): lebhafte NPC-Manöver im räumlichen Gefecht (Angriffslauf, Abdrehen,
/// Flankenwechsel, Haken unter Beschuss, Zielwechsel nach Bedrohung) und eine Fraktion, die ihre Station gegen den Spieler verteidigt (Alarm auch für Behörden,
/// Nachkauf aus ausgebbarem Geld, Krieg nach anhaltender Belagerung). „Feuer sofort“ ist reine Ansicht (Selbsttest-Stufe 198).
/// </summary>
public class KampfTests
{
    static readonly SectorId Nebelmark = new(9);

    /// <summary>Regeln dieser Runde zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): Manöver und Stationsverteidigung aus.</summary>
    internal static void RevertKampf(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.CombatManeuvers = false;
        r.StrafeRuns = false;
        r.SimpleCombat = false;
        r.SimpleCombatWarningTicks = 20;
        r.CombatUntilDecided = false;
        r.CombatStalemateTicks = 480;
        r.CombatDecidedMaxTicks = 14400;
        r.ArmorMaxShare = 0f;
        r.ShipDamageFactor = 1f;
        r.MissileSpeedFactor = 1f;
        r.HeavyShipDamageFactor = 1f;
        r.FactionDefendsStations = false;
    }

    static Universe War(bool on = true)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        if (!on) RevertKampf(def);
        return WorldBuilder.Build(def, 1, "war");
    }

    static void Place(Universe u, Ship s, SectorId sector, Vec2 pos)
    {
        if (s.Transit is not null) u.FinishTransit(s);
        s.Order = null; s.Phase = TradePhase.Idle; s.MinePhase = MinePhase.Idle;
        if (s.Sector != sector) u.MoveShip(s, sector);
        s.Position = pos;
        s.DockedAt = default;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_Ruecknahme()
    {
        var code = new EconomyRules();
        Assert.False(code.CombatManeuvers || code.FactionDefendsStations);
        var world = TestWorlds.Default(fuel: false, research: false).Rules;
        Assert.True(world.CombatManeuvers && world.FactionDefendsStations);
        var def = TestWorlds.Def(fuel: false, research: false);
        SchutzKonvoiTests.RevertSchutz(def);
        var off = WorldBuilder.Build(def, 1).Rules;
        Assert.False(off.CombatManeuvers || off.FactionDefendsStations);
    }

    // ───────── Manöver ─────────

    static readonly EconomyRules On = new() { CombatManeuvers = true };

    [Fact]
    public void Abdrehen_EntferntSichSchraeg_BugBleibtBeimGegner()
    {
        var i = new CombatPilotInput(new Vec2(0f, 0f), new Vec2(1f, 0f), 10f, new Vec2(30f, 0f), CombatMove.Approach, 30f, 45f, 1f);
        var s = CombatManeuvers.BreakOff(i, 1f, 0.25f, On);
        Assert.True(Vec2.Distance(s.Pos, i.Target) > 30f, "Abdrehen vergrößert den Abstand");
        Assert.True(MathF.Abs(s.Pos.Y) > 0.5f, "schräg, nicht geradeaus zurück");
        Assert.True(s.Dir.Dot(new Vec2(1f, 0f)) > 0.99f, "Bug bleibt beim Gegner");
        Assert.True(s.Speed <= 10f + 1e-3f);
        // weit draußen nur noch seitlich
        var far = CombatManeuvers.BreakOff(i with { Target = new Vec2(50f, 0f) }, 1f, 0.25f, On);
        Assert.Equal(50f, Vec2.Distance(far.Pos, new Vec2(50f, 0f)), 0);
    }

    [Fact]
    public void Haken_QuerZurSchusslinie_WechseltRichtung_HaeltDasTempo()
    {
        var i = new CombatPilotInput(new Vec2(0f, 0f), new Vec2(1f, 0f), 10f, new Vec2(30f, 0f), CombatMove.Hold, 30f, 45f, 1f);
        var stand = new CombatPilotStep(i.Pos, i.Dir, 0f);
        int jt = On.ManeuverJinkTicks;
        var a = CombatManeuvers.Jink(i, stand, new Vec2(30f, 0f), 0, 0.25f, On);
        var b = CombatManeuvers.Jink(i, stand, new Vec2(30f, 0f), jt, 0.25f, On);
        Assert.True(MathF.Abs(a.Pos.Y) > 0.5f && MathF.Abs(a.Pos.X) < 1e-3f, "quer zur Schusslinie");
        Assert.True(MathF.Sign(a.Pos.Y) != MathF.Sign(b.Pos.Y), "die Hakenrichtung wechselt");
        var fast = CombatManeuvers.Jink(i, new CombatPilotStep(new Vec2(0f, 2.5f), i.Dir, 10f), new Vec2(30f, 0f), 0, 0.25f, On);
        Assert.True(Vec2.Distance(fast.Pos, i.Pos) <= 2.5f + 1e-3f, "nie schneller als das Höchsttempo");
    }

    [Fact]
    public void Phase_FesterVersatzJeSchiff_Deterministisch()
    {
        Assert.Equal(CombatManeuvers.Offset(new ShipId(7), 48), CombatManeuvers.Offset(new ShipId(7), 48));
        var offs = Enumerable.Range(1, 20).Select(i => CombatManeuvers.Offset(new ShipId(i), 48)).Distinct().Count();
        Assert.True(offs > 10, "Schiffe sind im Zyklus verschieden versetzt");
    }

    /// <summary>
    /// Räumliches Gefecht (Spielersektor) Streife gegen Kaperer: mit Manövern schwankt der Abstand (Anlauf, Abdrehen) und die Streife wechselt die Flanke —
    /// ohne Regel kreist sie gleichmäßig. Zweimal gerechnet bitgleich.
    /// </summary>
    [Fact]
    public void RaeumlichesGefecht_Manoever_LebhafterAlsKreisen_UndDeterministisch()
    {
        var (min1, max1, flips1, h1) = Duel(true);
        var (min0, max0, flips0, _) = Duel(false);
        var (_, _, _, h2) = Duel(true);
        Assert.Equal(h1, h2);
        Assert.True(max1 - min1 > max0 - min0 + 3f, $"Abstandsspanne mit Manövern {min1:0.0}–{max1:0.0}, ohne {min0:0.0}–{max0:0.0}");
        Assert.True(flips1 > flips0, $"Flankenwechsel mit {flips1}, ohne {flips0}");
    }

    static (float Min, float Max, int Flips, ulong Hash) Duel(bool on)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        if (!on) RevertKampf(def);
        def.Rules!.SimpleCombat = false;   // dieser Test prüft die Manöver-Regel (Stufe A „Verfolgen und Schießen“: GefechtsbahnTests)
        var u = WorldBuilder.Build(def, 3);
        u.Rules.PlayerRaids = false;
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-300f, -300f));
        u.PlayerSector = Nebelmark;
        var cop = u.ShipsById().First(ThreatMap.IsPolice);
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        if (cop.Command is not null) Commands.Cancel(u, cop);
        if (Squadrons.Get(u, cop) is { } sq) Squadrons.Disband(u, sq);
        Place(u, raider, Nebelmark, new Vec2(0f, 0f));
        Place(u, cop, Nebelmark, new Vec2(40f, 0f));
        var e = Engage.StartIntercept(u, cop, raider);
        Assert.True(e.Spatial);
        var runner = new SimulationRunner();
        float min = float.MaxValue, max = 0f;
        int flips = 0; float lastCross = 0f;
        for (int t = 0; t < 400; t++)
        {
            foreach (var s in new[] { cop, raider }) { s.Hull = s.MaxHull; s.Systems.ShieldMissing = 0f; s.Systems.SectorMissing = null; }
            runner.Step(u);
            var pc = e.Of(cop.Id); var pr = e.Of(raider.Id);
            if (pc is not { Active: true } || pr is not { Active: true }) break;
            if (t < 40) continue;
            float d = Vec2.Distance(pc.Pos, pr.Pos);
            min = MathF.Min(min, d); max = MathF.Max(max, d);
            // Drehsinn um den Kaperer (Kreuzprodukt Lage × Bewegung)
            var rel = pc.Pos - pr.Pos; var mv = pc.Pos - pc.PrevPos;
            float cross = rel.X * mv.Y - rel.Y * mv.X;
            if (MathF.Abs(cross) > 1f) { if (lastCross != 0f && MathF.Sign(cross) != MathF.Sign(lastCross)) flips++; lastCross = cross; }
        }
        return (min, max, flips, UniverseHash.Compute(u));
    }

    [Fact]
    public void Zielwechsel_NimmtDenAngreifer_InReichweite()
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        var u = WorldBuilder.Build(def, 3);
        u.Rules.PlayerRaids = false;
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-300f, -300f));
        u.PlayerSector = Nebelmark;
        var cops = u.ShipsById().Where(ThreatMap.IsPolice).Take(1).ToList();
        var raiders = u.ShipsById().Where(ThreatMap.IsRaider).Take(2).ToList();
        Assert.Equal(2, raiders.Count);
        var cop = cops[0];
        if (cop.Command is not null) Commands.Cancel(u, cop);
        Place(u, cop, Nebelmark, new Vec2(0f, 0f));
        Place(u, raiders[0], Nebelmark, new Vec2(200f, 0f));   // Ziel, weit weg
        Place(u, raiders[1], Nebelmark, new Vec2(20f, 0f));    // Angreifer, nah
        var e = Engage.StartIntercept(u, cop, raiders[0]);
        var a = Engage.Join(u, e, raiders[1], 1, CombatTactics.Raider, 0f, raiders[1].Position);
        a.Target = cop.Id;
        var pc = e.Of(cop.Id)!;
        pc.Pos = new Vec2(0f, 0f); e.Of(raiders[0].Id)!.Pos = new Vec2(200f, 0f); a.Pos = new Vec2(20f, 0f);   // Lage festlegen (der Beitritt setzt die Streife neben das Ziel)
        var d = new TacticDecision(raiders[0].Id, CombatMove.Approach, 30f, PowerMode.Weapons, true, false);
        var nd = CombatManeuvers.Retarget(u, e, pc, cop, d);
        Assert.Equal(raiders[1].Id, nd.Target);
        u.Rules.CombatManeuvers = false;
        Assert.Equal(raiders[0].Id, CombatManeuvers.Retarget(u, e, pc, cop, d).Target);
    }

    // ───────── Stationsverteidigung ─────────

    static (Universe u, Ship me, Station hq, FactionId f) Siege(bool on)
    {
        var u = War(on);
        var me = u.Ships[u.PlayerShip];
        foreach (var id in (Squadrons.Get(u, me)?.Members ?? new List<ShipId>()).Where(id => id != me.Id).ToList()) Departures.RemoveShip(u, u.Ships[id], DepartureReason.Sold, "test");
        var hq = u.Stations.Values.First(s => s.Name.StartsWith("Sektor-HQ Beta", StringComparison.Ordinal));
        var f = u.FactionOf(hq)!.Value;
        foreach (var a in u.Actors.Values.Where(a => a.IsNpcFaction(u))) a.LastForceTick = -1_000_000;
        Place(u, me, hq.Sector, hq.Position + new Vec2(-(hq.Radius + 20f), 0f));
        return (u, me, hq, f);
    }

    static GunShot Shoot(Universe u, Ship me, Station st)
    {
        GunShot last = default;
        foreach (int slot in PlayerGunnery.WeaponSlots(u, me))
        {
            var r = PlayerGunnery.TryFireAtStation(u, me, slot, st.Id, FiringArc.Bearing(st.Position - me.Position));
            if (r.Result == GunResult.Fired) return r;
            last = r;
        }
        return last;
    }

    [Fact]
    public void SpielerGreiftBehoerdeAn_Alarm_StreifeAusDemNachbarsektorKommt()
    {
        var (u, me, hq, f) = Siege(true);
        var police = u.ShipsById().Where(s => ThreatMap.IsPolice(s) && u.FactionOf(s) == f).ToList();
        Assert.NotEmpty(police);
        var cop = police[0];
        if (Squadrons.Get(u, cop) is { } csq) Squadrons.Disband(u, csq);
        if (cop.Command is not null) Commands.Cancel(u, cop);
        var gate = u.Gates.Values.First(g => g.Sector == hq.Sector);
        var far = u.Gates[gate.Target];
        Place(u, cop, far.Sector, far.Position + new Vec2(30f, 0f));
        foreach (var p in police.Skip(1)) Departures.RemoveShip(u, p, DepartureReason.Sold, "test");
        foreach (var w in u.ShipsById().Where(s => Wars.IsWarship(s) && u.FactionOf(s) == f).ToList()) Departures.RemoveShip(u, w, DepartureReason.Sold, "test");
        foreach (var a in u.Actors.Values.Where(a => a.IsNpcFaction(u))) a.LastForceTick = u.Tick + 10_000_000;   // hier nur der Alarm, kein Nachkauf
        var ev = new List<SimEvent>();
        u.Events.Raised += ev.Add;
        Assert.Equal(GunResult.Fired, Shoot(u, me, hq).Result);
        Assert.NotNull(StationDefense.PlayerSiege(u, hq));
        Assert.True(EconomicHoldout.Alarmed(u, hq), "auch eine Behörde ruft Alarm, wenn der Spieler sie angreift");
        Assert.Contains(ev.OfType<StationAlarmRaised>(), a => a.Station == hq.Id && a.Responders >= 1);
        Assert.Equal(hq.Sector, EconomicHoldout.AlarmSectorFor(u, cop));
        var runner = new SimulationRunner();
        bool joined = false;
        for (int i = 0; i < 3000 && !joined; i++)
        {
            me.Hull = me.MaxHull; me.Systems.ShieldMissing = 0f; me.Systems.SectorMissing = null;
            runner.Step(u);
            if (i % 40 == 0) Shoot(u, me, hq);
            if (!u.Ships.ContainsKey(cop.Id)) break;
            joined = Siege(u, hq) is { } se && se.Of(cop.Id) is { Active: true, Side: 1 };
        }
        Assert.True(joined, "die Streife aus dem Nachbarsektor fliegt hin und verteidigt");
    }

    static Encounter? Siege(Universe u, Station st) => SpaceSim.Core.Combat.Siege.Of(u, st.Id);

    [Fact]
    public void SchalterAus_BehoerdeOhneAlarm_KeinKaufKeinKrieg()
    {
        var (u, me, hq, f) = Siege(false);
        var ev = new List<SimEvent>();
        u.Events.Raised += ev.Add;
        Assert.Equal(GunResult.Fired, Shoot(u, me, hq).Result);
        Assert.Null(StationDefense.PlayerSiege(u, hq));
        Assert.False(EconomicHoldout.Alarmed(u, hq));
        Siege(u, hq)!.StartTick = u.Tick - 5000;
        StationDefense.Step(u);
        Assert.Empty(ev.OfType<StationDefenseReinforced>());
        Assert.False(Wars.AtWar(u, f, u.PlayerFaction!.Value));
    }

    [Fact]
    public void ZuWenigVerteidiger_FraktionKauftNach_AusAusgebbaremGeld()
    {
        var (u, me, hq, f) = Siege(true);
        foreach (var s in u.ShipsById().Where(s => (ThreatMap.IsPolice(s) || Wars.IsWarship(s)) && u.FactionOf(s) == f).ToList()) Departures.RemoveShip(u, s, DepartureReason.Sold, "test");
        var actor = u.Actors[f];
        actor.Treasury.Credits = 2_000_000f;
        var ev = new List<SimEvent>();
        u.Events.Raised += ev.Add;
        Assert.Equal(GunResult.Fired, Shoot(u, me, hq).Result);
        float before = actor.Treasury.Credits;
        StationDefense.Step(u);
        var buy = ev.OfType<StationDefenseReinforced>().SingleOrDefault();
        Assert.NotNull(buy);
        var commissioned = ev.OfType<PoliceCommissioned>().Single();
        Assert.Equal(before - commissioned.Price, actor.Treasury.Credits, 1);   // bezahlt, kein Geld aus dem Nichts
        // Abklingzeit: nicht im nächsten Takt gleich wieder
        StationDefense.Step(u);
        Assert.Single(ev.OfType<StationDefenseReinforced>());
        // leere Kasse: kein Kauf (die Rücklage bleibt)
        actor.LastForceTick = -1_000_000;
        actor.Treasury.Credits = 0f;
        StationDefense.Step(u);
        Assert.Single(ev.OfType<StationDefenseReinforced>());
    }

    [Fact]
    public void AnhaltendeBelagerung_FraktionErklaertDenKrieg_Einmal()
    {
        var (u, me, hq, f) = Siege(true);
        var player = u.PlayerFaction!.Value;
        var ev = new List<SimEvent>();
        u.Events.Raised += ev.Add;
        Assert.Equal(GunResult.Fired, Shoot(u, me, hq).Result);
        var e = Siege(u, hq)!;
        Assert.NotNull(StationDefense.WarIssue(u, hq, f, e));   // frisch: noch kein Krieg
        StationDefense.Step(u);
        Assert.False(Wars.AtWar(u, f, player));
        e.StartTick = u.Tick - u.Rules.StationDefenseWarTicks;
        StationDefense.Step(u);
        Assert.True(Wars.AtWar(u, f, player));
        Assert.Single(ev.OfType<StationDefenseWarDeclared>());
        StationDefense.Step(u);
        Assert.Single(ev.OfType<StationDefenseWarDeclared>());
        // ohne Krieg gegen den Spieler: nie
        var (u2, me2, hq2, f2) = Siege(true);
        u2.Rules.AiWarOnPlayer = false;
        Shoot(u2, me2, hq2);
        Siege(u2, hq2)!.StartTick = u2.Tick - 5000;
        StationDefense.Step(u2);
        Assert.False(Wars.AtWar(u2, f2, u2.PlayerFaction!.Value));
    }

    [Fact]
    public void SpeichernLaden_MitManoevernUndVerteidigung_Bitgleich()
    {
        var (u, me, hq, _) = Siege(true);
        Shoot(u, me, hq);
        var runner = new SimulationRunner();
        for (int i = 0; i < 300; i++) { runner.Step(u); if (i % 40 == 0) Shoot(u, me, hq); }
        var json = SpaceSim.Core.Persistence.SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SpaceSim.Core.Persistence.SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        var r2 = new SimulationRunner();
        for (int i = 0; i < 400; i++) { runner.Step(u); r2.Step(v); }
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    // ── Flug und Feuer frei: Anflug, Vorbeiflug, Wende statt Kreisen ──
    static (float Min, float Max, float Orbit) Fly(bool heavy)
    {
        var r = new EconomyRules { CombatManeuvers = true, StrafeRuns = true };
        var tgt = new Vec2(0f, 0f);
        var i = new CombatPilotInput(new Vec2(40f, 0f), new Vec2(-1f, 0f), 12f, tgt, CombatMove.Approach, 30f, 45f, 1f);
        float min = float.MaxValue, max = 0f, orbit = 0f;
        for (int t = 0; t < 480; t++)
        {
            var s = CombatManeuvers.Strafe(i, heavy, 0.25f, r);
            float d = (s.Pos - tgt).Length;
            if (t > 40) { min = MathF.Min(min, d); max = MathF.Max(max, d); }
            i = i with { Pos = s.Pos, Dir = s.Dir };
        }
        return (min, max, orbit);
    }

    [Fact]
    public void Strafe_Leicht_FliegtDurchUndWendet_KreistNicht()
    {
        var (min, max, _) = Fly(false);
        Assert.True(min < 15f, $"Vorbeiflug nah am Ziel ({min:0.0})");
        Assert.True(max > 38f, $"Strecke nach dem Vorbeiflug ({max:0.0})");
        Assert.Equal(Fly(false), Fly(false));
    }

    [Fact]
    public void Strafe_Schwer_BleibtFrontalNah()
    {
        var (min, max, _) = Fly(true);
        Assert.True(max < 20f && min > 3f, $"schwer: nah und frontal ({min:0.0}..{max:0.0})");
    }

    // ── längere Gefechte, schnellere Raketen ──
    [Fact]
    public void SchiffsschadenFaktor_SkaliertSchaden_SchwerLaengerAlsLeicht()
    {
        var u = War(on: false);
        var r = new EconomyRules { ShipDamageFactor = 0.6f, HeavyShipDamageFactor = 0.5f, StrafeHeavyMass = 25f };
        var light = u.Ships.Values.First(s => s.Stats.Mass < 25f);
        var h = new HitResult(true, 1f, 10f, 2f, 20f);
        var l = Hit.ScaleForShip(h, light, r);
        Assert.Equal(12f, l.HullDamage, 3);
        Assert.Equal(6f, l.ShieldDamage, 3);
        light.Stats.Mass = 30f;
        var hv = Hit.ScaleForShip(h, light, r);
        Assert.Equal(6f, hv.HullDamage, 3);
        Assert.Equal(h, Hit.ScaleForShip(h, light, new EconomyRules()));
        Assert.False(Hit.ScaleForShip(new HitResult(false, 0.2f, 0, 0, 0), light, r).Hit);
    }

    [Fact]
    public void Raketentempo_Faktor_WirdAufDasModulTempoGerechnet()
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        Assert.Equal(1f, def.Rules!.MissileSpeedFactor);
        Assert.True(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson()).Rules!.MissileSpeedFactor > 1f);
    }

    [Fact]
    public void Strafe_Koerperradius_UndGefechtsflaeche_WerdenEingehalten()
    {
        var r = new EconomyRules { CombatManeuvers = true, StrafeRuns = true };
        // schweres Schiff vor großer Station: geht frontal heran
        var heavy = new CombatPilotInput(new Vec2(60f, 0f), new Vec2(-1f, 0f), 12f, new Vec2(0f, 0f), CombatMove.Approach, 20f, 45f, 1f, TargetRadius: 30f);
        var pos = heavy.Pos;
        for (int t = 0; t < 400; t++) { var s = CombatManeuvers.Strafe(heavy with { Pos = pos }, true, 0.25f, r); pos = s.Pos; heavy = heavy with { Dir = s.Dir }; }
        Assert.True(pos.Length < 40f, $"schwer geht frontal heran ({pos.Length:0.0})");
        // leichtes Schiff: dreht ab Körperradius + 6 ab, fliegt nicht durch den Mittelpunkt
        var light = new CombatPilotInput(new Vec2(80f, 0f), new Vec2(-1f, 0f), 12f, new Vec2(0f, 0f), CombatMove.Approach, 20f, 45f, 1f, TargetRadius: 30f);
        float min = float.MaxValue; pos = light.Pos;
        for (int t = 0; t < 600; t++) { var s = CombatManeuvers.Strafe(light with { Pos = pos }, false, 0.25f, r); pos = s.Pos; light = light with { Dir = s.Dir }; if (t > 5) min = MathF.Min(min, pos.Length); }
        Assert.True(min > 8f, $"Vorbeiflug nicht durch den Mittelpunkt ({min:0.0})");
    }
}
