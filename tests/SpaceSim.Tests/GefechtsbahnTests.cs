using SpaceSim.Core.Combat;
using SpaceSim.Core.Events;
using SpaceSim.Core.Weapons;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Comms;

namespace SpaceSim.Tests;

/// <summary>
/// Stufe A „Verfolgen und Schießen“ (<see cref="EconomyRules.SimpleCombat"/>) in der echten Standardwelt: ein räumliches Gefecht im Spielersektor bis zum
/// Ende rechnen und die Bahn der NPC-Schiffe vermessen. Kreisen = Bewegung überwiegend quer zur Ziellinie; Durchflug = Abstand unter der Summe der halben Längen.
/// </summary>
public class GefechtsbahnTests
{
    readonly ITestOutputHelper _out;
    public GefechtsbahnTests(ITestOutputHelper o) => _out = o;

    static readonly SectorId Nebelmark = new(9);

    sealed class Track
    {
        public int Ticks, Moving, Orbit, Radial, Passes, InReach;
        public float Min = float.MaxValue, Max, Swept;
        float _prevAng = float.NaN, _d1 = float.NaN, _d2 = float.NaN;

        public void Add(Vec2 pos, Vec2 prev, Vec2 target, float maxStep, float reach = 0f)
        {
            var rel = pos - target;
            float d = rel.Length;
            Ticks++;
            if (reach > 0f && d <= reach) InReach++;
            Min = MathF.Min(Min, d); Max = MathF.Max(Max, d);
            float ang = MathF.Atan2(rel.Y, rel.X);
            if (!float.IsNaN(_prevAng)) { float da = ang - _prevAng; while (da > MathF.PI) da -= 2 * MathF.PI; while (da < -MathF.PI) da += 2 * MathF.PI; Swept += MathF.Abs(da); }
            _prevAng = ang;
            var v = pos - prev;
            float sp = v.Length;
            if (sp > 0.15f * maxStep && d > 1e-3f)
            {
                Moving++;
                var tw = rel * (1f / d);
                float radial = MathF.Abs(v.X * tw.X + v.Y * tw.Y), tang = MathF.Abs(v.X * tw.Y - v.Y * tw.X);
                if (tang > 2f * radial) Orbit++;
                else if (radial > 2f * tang) Radial++;
            }
            if (!float.IsNaN(_d2) && _d1 < _d2 && _d1 <= d) Passes++;   // lokales Abstandsminimum = Vorbeiflug/größte Annäherung
            _d2 = _d1; _d1 = d;
        }

        public float OrbitShare => Moving == 0 ? 0f : Orbit / (float)Moving;
        public float RadialShare => Moving == 0 ? 0f : Radial / (float)Moving;
        public string Line(string who) =>
            $"{who,-26} Ticks {Ticks,4} | Abstand {Min,5:0.0}–{Max,5:0.0} | Winkel {Swept * 180f / MathF.PI,6:0}° | quer (Kreisen) {OrbitShare,4:P0} | auf/ab {RadialShare,4:P0} | Annäherungen {Passes} | in Reichweite {(Ticks == 0 ? 0f : InReach / (float)Ticks),4:P0}";
    }

    static Universe World(bool simple)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        SektorgroesseTests.RevertSektorgroesse(def);   // Sektorgröße: die Bahnmessungen sind auf die Maßstäbe der Runde 44 kalibriert
        def.Rules!.SimpleCombat = simple;
        StationsabstandTests.RevertStationSpread(def);   // Stationsabstand/Begleiter-Abstand: die Bahnmessungen sind auf die alten Positionen und Abstände kalibriert
        def.Rules.ShipVariants = false;   // die Bahnmessungen sind auf die Werksfits kalibriert
        ReichweiteTests.RevertReichweite(def);   // Reichweiten (danach): die Bahnmessungen sind auf die alten Reichweiten und Abstände kalibriert
        var u = WorldBuilder.Build(def, 3);
        u.Rules.PlayerRaids = false;
        return u;
    }

    static void Place(Universe u, Ship s, SectorId sector, Vec2 pos)
    {
        if (s.Transit is not null) u.FinishTransit(s);
        if (s.Command is not null) Commands.Cancel(u, s);
        if (Squadrons.Get(u, s) is { } sq) Squadrons.Disband(u, sq);
        s.Order = null; s.Phase = TradePhase.Idle; s.MinePhase = MinePhase.Idle;
        if (s.Sector != sector) u.MoveShip(s, sector);
        s.Position = pos;
        s.DockedAt = default;
    }

    static float Half(Universe u, Ship s) => Docking.SizeOf(u, s) is { } z ? ShipSizes.HalfLength(u.Rules, z) : Collision.ShipRadius;

    sealed record Result(Dictionary<ShipId, Track> Tracks, int Ticks, int Hits, float MinGapMargin, ulong Hash);

    /// <summary>Rechnet das Gefecht bis zum Ende und vermisst jedes beobachtete NPC-Schiff gegen sein Ziel. MinGapMargin = kleinster (Abstand − Summe der halben Längen).</summary>
    Result Run(Universe u, Encounter e, IEnumerable<Ship> watch, int maxTicks, Action<int>? hook = null)
    {
        var runner = new SimulationRunner();
        var tracks = watch.ToDictionary(s => s.Id, _ => new Track());
        int hits = 0;
        u.Events.Raised += ev => { if (ev is ShotFired sf && sf.Hit) hits++; };
        float margin = float.MaxValue;
        int t = 0;
        for (; t < maxTicks; t++)
        {
            hook?.Invoke(t);
            runner.Step(u);
            if (!u.Fights.Encounters.Contains(e)) break;
            if (t < 8) continue;   // Anlauf aus der Startaufstellung
            foreach (var (id, tr) in tracks)
            {
                if (e.Of(id) is not { Active: true } p || p.Move == CombatMove.Flee) continue;
                if (e.Of(p.Target) is not { Active: true } tp) continue;
                float maxStep = MathF.Max(0.5f, u.Ships[id].Stats.Speed) * 0.25f;
                tr.Add(p.Pos, p.PrevPos, tp.Pos, maxStep, CombatSense.MaxRange(u, u.Ships[id]));
                margin = MathF.Min(margin, Vec2.Distance(p.Pos, tp.Pos) - Half(u, u.Ships[id]) - Half(u, u.Ships[tp.Ship]));
            }
        }
        return new Result(tracks, t, hits, margin, UniverseHash.Compute(u));
    }

    Result Intercept(bool heavy)
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-300f, -300f));
        u.PlayerSector = Nebelmark;
        var cop = heavy
            ? u.ShipsById().First(s => s.Stats.Mass >= u.Rules.StrafeHeavyMass && s.Has(Capability.Combat) && !s.IsPlayer && !ThreatMap.IsRaider(s))
            : u.ShipsById().First(ThreatMap.IsPolice);
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        Place(u, raider, Nebelmark, new Vec2(0f, 0f));
        Place(u, cop, Nebelmark, new Vec2(40f, 0f));
        var e = Engage.StartIntercept(u, cop, raider);
        Assert.True(e.Spatial);
        var r = Run(u, e, new[] { cop, raider }, 2400);
        foreach (var (id, tr) in r.Tracks) _out.WriteLine(tr.Line($"{(heavy ? "schwer" : "Streife")} #{id.Value} ({u.Ships[id].ModelKey}, m{u.Ships[id].Stats.Mass:0})"));
        _out.WriteLine($"   Gefechtsdauer {r.Ticks} Ticks = {r.Ticks / 4f:0} s | Treffer {r.Hits} | kleinster Abstand über Längen {r.MinGapMargin:0.0}");
        return r;
    }

    static void AssertPursuit(Result r, string what)
    {
        var moving = r.Tracks.Values.Where(t => t.Moving > 20).ToList();
        foreach (var t in moving) Assert.True(t.OrbitShare < 0.3f, $"{what}: Querflug {t.OrbitShare:P0} (Kreisen)");
        Assert.True(r.MinGapMargin > 0f, $"{what}: Durchflug (Abstand über Längen {r.MinGapMargin:0.0})");
        Assert.True(r.Hits > 0, $"{what}: keine Treffer");
    }

    [Fact]
    public void Streife_gegen_Kaperer_verfolgt_statt_zu_kreisen()
    {
        var r = Intercept(false);
        AssertPursuit(r, "Streife");
        Assert.True(r.Tracks.Values.Any(t => t.Moving > 20));
        Assert.True(r.Tracks.Values.Any(t => t.InReach > t.Ticks / 3), "ein Schiff bleibt überwiegend in Reichweite");
    }

    [Fact]
    public void Schweres_Schiff_verfolgt_und_kreist_nicht()
    {
        var r = Intercept(true);
        var cop = r.Tracks.First().Value;
        Assert.True(cop.Ticks > 20);
        Assert.True(cop.Moving == 0 || cop.OrbitShare < 0.3f, $"schwer: Querflug {cop.OrbitShare:P0}");
        Assert.True(r.MinGapMargin > 0f, $"Durchflug ({r.MinGapMargin:0.0})");
    }

    Result RaidRun(bool playerMoves)
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(0f, 0f));
        u.PlayerSector = Nebelmark;
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        Place(u, raider, Nebelmark, new Vec2(80f, 10f));
        var e = Engage.StartRaid(u, raider, me, u.Sectors[Nebelmark]);
        Assert.True(e.Spatial);
        // der Kaperer beginnt weit weg (Anflug), der Spieler steht oder fliegt geradeaus
        var rp = e.Of(raider.Id)!;
        rp.Pos = new Vec2(55f, 20f); rp.PrevPos = rp.Pos; raider.Position = rp.Pos;
        var r = Run(u, e, new[] { raider }, 1200, t => { if (playerMoves) { me.Position += new Vec2(-0.8f, 0.2f); if (e.Of(me.Id) is { } mp) mp.Dir = new Vec2(-0.97f, 0.243f); } });
        _out.WriteLine(r.Tracks[raider.Id].Line($"Kaperer ({raider.ModelKey}) {(playerMoves ? "Spieler fliegt" : "Spieler steht")}"));
        _out.WriteLine($"   Gefechtsdauer {r.Ticks} Ticks = {r.Ticks / 4f:0} s | Treffer {r.Hits} | kleinster Abstand über Längen {r.MinGapMargin:0.0}");
        return r;
    }

    [Fact]
    public void Kaperer_gegen_stehendes_Spielerschiff_verfolgt_und_schiesst()
    {
        var r = RaidRun(false);
        AssertPursuit(r, "Kaperer");
        var t = r.Tracks.Values.First();
        Assert.True(t.InReach > t.Ticks / 2, "Kaperer bleibt nach dem Anflug in Reichweite");
        Assert.Equal(r.Hash, RaidRun(false).Hash);   // deterministisch
    }

    [Fact]
    public void Kaperer_folgt_fliegendem_Spielerschiff_ohne_Kreisen()
    {
        var r = RaidRun(true);
        AssertPursuit(r, "Kaperer folgt");
        Assert.True(r.Tracks.Values.Any(t => t.Moving > 20), "Kaperer fliegt dem Spieler wirklich nach");
        Assert.Equal(r.Hash, RaidRun(true).Hash);
    }

    [Fact]
    public void Belagerung_im_Spielersektor_Angreifer_halten_Abstand_zum_Koerper()
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.SimpleCombat = true;
        var u = WorldBuilder.Build(def, 1, "war");
        var me = u.Ships[u.PlayerShip];
        foreach (var id in (Squadrons.Get(u, me)?.Members ?? new List<ShipId>()).Where(id => id != me.Id).ToList()) Departures.RemoveShip(u, u.Ships[id], DepartureReason.Sold, "test");
        var hq = u.Stations.Values.First(s => s.Name.StartsWith("Sektor-HQ Beta", StringComparison.Ordinal));
        foreach (var a in u.Actors.Values.Where(a => a.IsNpcFaction(u))) a.LastForceTick = -1_000_000;
        Place(u, me, hq.Sector, hq.Position + new Vec2(-(hq.Radius + 20f), 0f));
        u.PlayerSector = hq.Sector;
        var f = u.FactionOf(hq)!.Value;
        var cop = u.ShipsById().First(x => ThreatMap.IsPolice(x) && u.FactionOf(x) == f);
        if (Squadrons.Get(u, cop) is { } csq) Squadrons.Disband(u, csq);
        if (cop.Command is not null) Commands.Cancel(u, cop);
        Place(u, cop, hq.Sector, hq.Position + new Vec2(hq.Radius + 120f, 40f));
        var runner = new SimulationRunner();
        var tracks = new Dictionary<ShipId, Track>();
        float margin = float.MaxValue;
        int hits = 0;
        u.Events.Raised += ev => { if (ev is ShotFired sf && sf.Hit) hits++; };
        for (int i = 0; i < 600; i++)
        {
            me.Hull = me.MaxHull; me.Systems.ShieldMissing = 0f; me.Systems.SectorMissing = null;
            if (i % 20 == 0)
                foreach (int slot in PlayerGunnery.WeaponSlots(u, me))
                    if (PlayerGunnery.TryFireAtStation(u, me, slot, hq.Id, FiringArc.Bearing(hq.Position - me.Position)).Result == GunResult.Fired) break;
            runner.Step(u);
            foreach (var e in u.Fights.Encounters)
            {
                if (!e.Spatial) continue;
                foreach (var p in e.Participants)
                {
                    if (!p.Active || p.Ship == u.PlayerShip || !p.InSpace || !u.Ships.TryGetValue(p.Ship, out var sh)) continue;
                    if (e.Of(p.Target) is not { Active: true, InSpace: true } tp) continue;
                    if (!tracks.TryGetValue(p.Ship, out var tr)) tracks[p.Ship] = tr = new Track();
                    tr.Add(p.Pos, p.PrevPos, tp.Pos, MathF.Max(0.5f, sh.Stats.Speed) * 0.25f, CombatSense.MaxRange(u, sh));
                    margin = MathF.Min(margin, Vec2.Distance(p.Pos, tp.Pos) - Half(u, sh) - Half(u, u.Ships[tp.Ship]));
                }
            }
        }
        foreach (var (id, tr) in tracks) _out.WriteLine(tr.Line($"Verteidiger #{id.Value} ({u.Ships[id].ModelKey})"));
        _out.WriteLine($"Belagerung Beta-HQ (Spieler greift an, Streife verteidigt): Treffer {hits} | kleinster Abstand über Längen {margin:0.0}");
        Assert.NotEmpty(tracks);
        Assert.True(margin > 0f, $"Durchflug ({margin:0.0})");
        foreach (var t in tracks.Values.Where(t => t.Moving > 20)) Assert.True(t.OrbitShare < 0.3f, $"Querflug {t.OrbitShare:P0}");
    }

    [Fact]
    public void Stationsziel_Anflug_haelt_Abstand_zum_Koerper_und_steht()
    {
        var r = new EconomyRules { SimpleCombat = true };
        var station = new Vec2(0f, 0f);
        float radius = 15f, half = 3.6f;
        var i = new CombatPilotInput(new Vec2(200f, 20f), new Vec2(-1f, 0f), 8f, station, CombatMove.Approach, 25f, 45f, 1f, TargetRadius: radius, MinGap: radius + half);
        float min = float.MaxValue, d = 0f, v = 0f;
        for (int t = 0; t < 400; t++)
        {
            var s = CombatPursuit.Step(i, 0.25f, r);
            i = i with { Pos = s.Pos, Dir = s.Dir };
            d = (s.Pos - station).Length; v = s.Speed;
            min = MathF.Min(min, d);
        }
        _out.WriteLine($"Station r{radius}: Endabstand {d:0.0}, kleinster {min:0.0}, Endtempo {v:0.00}");
        Assert.True(min >= radius + half - 0.01f, "nicht in den Körper");
        Assert.InRange(d, radius + half, 45f * 0.8f + 0.5f);
        Assert.True(v < 0.1f, "steht");
        var toward = (station - i.Pos).Normalized();
        Assert.True(i.Dir.X * toward.X + i.Dir.Y * toward.Y > 0.95f, "Bug auf die Station");
    }

    [Fact]
    public void Folgeflug_bewegtes_Ziel_haelt_Platz_ohne_Durchflug()
    {
        var r = new EconomyRules { SimpleCombat = true };
        var tpos = new Vec2(0f, 0f); var tdir = new Vec2(1f, 0f);
        var i = new CombatPilotInput(new Vec2(-90f, 30f), new Vec2(1f, 0f), 12f, tpos, CombatMove.Approach, 30f, 45f, 1f);
        float min = float.MaxValue, last = 0f;
        for (int t = 0; t < 400; t++)
        {
            tpos += tdir * (6f * 0.25f);
            var inp = i with { Target = tpos, TargetDir = tdir, TargetSpeed = 6f, MinGap = 7f };
            var s = CombatPursuit.Step(inp, 0.25f, r);
            i = inp with { Pos = s.Pos, Dir = s.Dir };
            last = (s.Pos - tpos).Length; min = MathF.Min(min, last);
        }
        _out.WriteLine($"Folgeflug: Endabstand {last:0.0}, kleinster {min:0.0}");
        Assert.True(min >= 7f - 0.01f);
        Assert.InRange(last, 20f, 38f);
    }

    [Fact]
    public void Schalter_aus_Standardwelt_Kaperer_wie_bisher()
    {
        var on = World(true); var off = World(false);
        Assert.True(on.Rules.SimpleCombat);
        Assert.False(off.Rules.SimpleCombat);
        Assert.Equal(20, on.Rules.EncounterWarningTicks);
        Assert.Equal(off.Rules.PlayerWarningTicks, off.Rules.EncounterWarningTicks);
    }

    // ───────── Warnphase = Funk ─────────

    static (Universe u, Ship me, Ship raider) Warning()
    {
        var u = World(true);
        u.Rules.PlayerRaids = true;
        var me = u.Ships[u.PlayerShip];
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        var sector = raider.Sector;   // Heimatsektor des Kaperers (sonst schickt ihn die Piratengruppe heim)
        var home = raider.Position;
        Place(u, raider, sector, home + new Vec2(-250f, -300f));
        Assert.True(Commands.Give(u, raider, new LurkCommand(sector, raider.Position, 0), out _, ignoreCapacity: true));
        Place(u, me, sector, raider.Position + new Vec2(60f, 0f));
        u.PlayerSector = sector;
        me.Cargo[u.FindGood("food")!.Id] = 40f;
        // Überfall auslösen wie TryRaid (Wurf erzwingen über Chance 1)
        u.Rules.RaidRatePerTick = 1000f;
        string? text = null; long due = 0;
        u.Events.Raised += ev => { if (ev is EncounterWarning w) { text = w.Message; due = w.DueTick; } };
        for (int i = 0; i < 200 && text is null; i++) PirateSystem.TryRaid(u, raider, 1);
        Assert.NotNull(text);
        Assert.Equal(u.Tick + 20, due);
        Assert.Contains("Fracht her", text);
        Assert.DoesNotContain("andocken", text);
        return (u, me, raider);
    }

    [Fact]
    public void Warnung_ist_Funkspruch_und_Angriff_nach_fuenf_Sekunden()
    {
        var (u, me, raider) = Warning();
        Assert.Single(u.PendingEncounters);
        var runner = new SimulationRunner();
        int n = 0;
        int gone = -1;
        while (u.Fights.Of(me.Id) is null && n < 40) { runner.Step(u); n++; if (gone < 0 && u.PendingEncounters.Count == 0) gone = n; }
        _out.WriteLine($"Warnung weg nach {gone}");
        _out.WriteLine($"Angriff nach {n} Ticks");
        Assert.InRange(n, 15, 30);
    }

    [Fact]
    public void Funk_Schutzgeld_und_Fracht_abwerfen_beenden_die_Warnphase()
    {
        var (u, me, raider) = Warning();
        u.Player.Treasury.Credits = 5000f;
        Assert.True(Hail.Execute(u, HailTarget.OfShip(raider.Id), "bribe").Success);
        Assert.Empty(u.PendingEncounters);
        var (u2, _, raider2) = Warning();
        Assert.True(Hail.Execute(u2, HailTarget.OfShip(raider2.Id), "drop").Success);
        Assert.Empty(u2.PendingEncounters);
    }

    [Fact]
    public void Funk_Hinhalten_nutzt_die_kurze_Frist()
    {
        var (u, me, raider) = Warning();
        var p = u.PendingEncounters[0];
        long due = p.DueTick;
        Assert.True(Hail.Execute(u, HailTarget.OfShip(raider.Id), "stall").Success);
        Assert.Equal(due + 10, p.DueTick);
    }

    [Fact]
    public void Funk_Drohen_geht_in_der_Warnphase()
    {
        var (u, me, raider) = Warning();
        var r = Hail.Execute(u, HailTarget.OfShip(raider.Id), "threaten");
        Assert.True(r.Success, r.Message);   // Erfolg: Kaperer drehen ab; Misserfolg: sofortiger Angriff (Frist = jetzt)
    }

    [Fact]
    public void Speichern_Laden_mitten_im_Verfolgungsgefecht_bitgleich()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(0f, 0f));
        u.PlayerSector = Nebelmark;
        var raider = u.ShipsById().First(ThreatMap.IsRaider);
        Place(u, raider, Nebelmark, new Vec2(80f, 10f));
        Engage.StartRaid(u, raider, me, u.Sectors[Nebelmark]);
        var runner = new SimulationRunner();
        for (int i = 0; i < 40; i++) runner.Step(u);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        var r2 = new SimulationRunner();
        for (int i = 0; i < 200; i++) { runner.Step(u); r2.Step(v); }
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }
}
