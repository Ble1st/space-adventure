using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// NPC-Bewegung bei Begegnungen (<see cref="EconomyRules.EncounterMotion"/>, docs/KAMPF.md „NPC-Bewegung bei Begegnungen“): Ausweichen nach Trefferchance,
/// atmender Abstand, Vorbeiflug der S-Schiffe, Startabstand nach Ausrüstung, versetzte Auslösung der Slots. Gemessen in der Standardwelt mit den neuen Reichweiten.
/// </summary>
public class BegegnungsbewegungTests
{
    readonly ITestOutputHelper _out;
    public BegegnungsbewegungTests(ITestOutputHelper o) => _out = o;

    static readonly SectorId Nebelmark = new(9);

    /// <summary>Rücknahme für die Referenz-Hash-Tests (erste Zeile von <c>SchutzKonvoiTests.RevertSchutz</c>).</summary>
    internal static void RevertEncounterMotion(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.EncounterMotion = false;
    }

    static Universe World(bool on, ulong seed = 3)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        SektorgroesseTests.RevertSektorgroesse(def);   // Sektorgröße: die Bahnmessungen sind auf die Maßstäbe der Runde 44 kalibriert
        def.Rules!.EncounterMotion = on;
        var u = WorldBuilder.Build(def, seed);
        u.Rules.PlayerRaids = false;
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-400f, -400f));
        u.PlayerSector = Nebelmark;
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

    static (Ship A, Ship B) Pair(Universe u, string modelA, string modelB, Vec2 a, Vec2 b)
    {
        var cop0 = u.ShipsById().First(ThreatMap.IsPolice);
        var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
        int next = u.Ships.Keys.Max(k => k.Value) + 1;
        var sa = WorldBuilder.NewShip(u, new ShipId(next), cop0.Role, cop0.Owner, Nebelmark, a.X, a.Y, modelA);
        var sb = WorldBuilder.NewShip(u, new ShipId(next + 1), raid0.Role, raid0.Owner, Nebelmark, b.X, b.Y, modelB);
        u.AddShip(sa); u.AddShip(sb);
        sa.DockedAt = default; sb.DockedAt = default;
        return (sa, sb);
    }

    [Fact]
    public void Schalter_CodeAus_StandardweltAn_RuecknahmeAus()
    {
        Assert.False(new EconomyRules().EncounterMotion);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.EncounterMotion);
        RevertEncounterMotion(def);
        Assert.False(WorldBuilder.Build(def, 1).Rules.EncounterMotion);
        Assert.False(TestWorlds.Def().Rules!.EncounterMotion || Environment.GetEnvironmentVariable("SPACESIM_MOTION") == "on");
    }

    [Theory]
    [InlineData("falcon")]
    [InlineData("corvette")]
    [InlineData("destroyer")]
    [InlineData("battlecruiser")]
    public void Abstand_atmet_zwischen_085_und_115(string model)
    {
        var u = World(true);
        var (s, _) = Pair(u, model, "corsair", new Vec2(0f, 0f), new Vec2(100f, 0f));
        float wanted = CombatSense.Preferred(u, s);
        int period = EncounterMotion.BreathPeriod(u, s, wanted);
        float lo = float.MaxValue, hi = 0f, maxRate = 0f, prev = float.NaN;
        long start = u.Tick;
        for (int t = 0; t < period; t++)
        {
            u.Tick = start + t;
            float b = EncounterMotion.Breathe(u, s, wanted) / wanted;
            lo = MathF.Min(lo, b); hi = MathF.Max(hi, b);
            if (!float.IsNaN(prev)) maxRate = MathF.Max(maxRate, MathF.Abs(b - prev) * wanted * 4f);
            prev = b;
        }
        _out.WriteLine($"{model}: Rollenabstand {wanted:0} m, Periode {period} Ticks = {period / 4f:0} s, Band {lo:0.000}–{hi:0.000}, größtes Radialtempo {maxRate:0.00} m/s (Tempo {Travel.SpeedOf(s):0.0})");
        Assert.InRange(lo, 0.849f, 0.86f);
        Assert.InRange(hi, 1.14f, 1.151f);
        Assert.True(maxRate <= u.Rules.EncounterBreathSpeedShare * Travel.SpeedOf(s) * 1.05f + 0.01f, $"Radialtempo {maxRate:0.00} über dem Tempoanteil");
        u.Rules.EncounterMotion = false;
        Assert.Equal(EncounterMotion.StartDistance(u, s, 30f), 30f);
    }

    [Fact]
    public void Startabstand_nach_Ausruestung()
    {
        var u = World(true);
        var (falcon, corsair) = Pair(u, "falcon", "corsair", new Vec2(0f, 0f), new Vec2(100f, 0f));
        var (bc, _) = Pair(u, "battlecruiser", "corsair", new Vec2(0f, 50f), new Vec2(100f, 50f));
        foreach (var s in new[] { falcon, bc })
        {
            float want = MathF.Min(1.5f * CombatSense.Preferred(u, s), 0.9f * EncounterMotion.MaxEffectiveRange(u, s));
            float got = EncounterMotion.StartDistance(u, s, u.Rules.CombatStartDistance);
            _out.WriteLine($"{s.ModelKey}: Haltabstand {CombatSense.Preferred(u, s):0} m, wirksam {EncounterMotion.MaxEffectiveRange(u, s):0} m → Start {got:0} m (alt {u.Rules.CombatStartDistance:0})");
            Assert.Equal(MathF.Max(u.Rules.CombatStartDistance, want), got, 3);
            Assert.True(got > u.Rules.CombatStartDistance);
        }
        Assert.Equal(u.Rules.CombatStartDistance, EncounterMotion.StartDistance(u, u.Ships[u.PlayerShip], u.Rules.CombatStartDistance));   // das aktive Spielerschiff nie

        // Abfangen im Spielersektor: der Jäger beginnt im Startabstand und fliegt sichtbar heran
        var e = Engage.StartIntercept(u, falcon, corsair);
        Assert.True(e.Spatial);
        float d0 = Vec2.Distance(e.Of(falcon.Id)!.Pos, e.Of(corsair.Id)!.Pos);
        Assert.Equal(EncounterMotion.StartDistance(u, falcon, u.Rules.CombatStartDistance), d0, 2);
        var runner = new SimulationRunner();
        float min = d0;
        for (int t = 0; t < 80 && u.Fights.Encounters.Contains(e); t++) { runner.Step(u); if (e.Of(falcon.Id) is { Active: true } a && e.Of(corsair.Id) is { Active: true } b) min = MathF.Min(min, Vec2.Distance(a.Pos, b.Pos)); }
        _out.WriteLine($"Abfangen: Start {d0:0} m, nach 20 s kleinster Abstand {min:0} m");
        Assert.True(min < d0 - 10f, "kein sichtbarer Anflug");
    }

    [Fact]
    public void Ausweichen_senkt_die_Chance_ueber_die_Querbewegung()
    {
        var u = World(true);
        var (falcon, corsair) = Pair(u, "falcon", "corsair", new Vec2(0f, 0f), new Vec2(60f, 0f));
        int md = corsair.Fit.FindIndex(k => k == "weapon_massdriver_s");
        Assert.True(md >= 0);
        float d = 60f, v = Travel.SpeedOf(falcon);
        float still = Hit.PreviewChance(u, corsair, md, falcon, d, 0f);
        float weave = Hit.PreviewChance(u, corsair, md, falcon, d, u.Rules.EncounterWeaveShares[0] * v);
        _out.WriteLine($"Massentreiber auf Falke bei {d:0} m: stehend {still:P0}, mit Haken ({u.Rules.EncounterWeaveShares[0] * v:0.0} m/s quer) {weave:P0}");
        Assert.True(weave < still - 0.03f);

        // im Gefecht: der Falke schlägt Haken (Querbewegung zur Linie), solange die Gegnerchance über der Schwelle liegt
        var e = Engage.StartIntercept(u, falcon, corsair);
        var runner = new SimulationRunner();
        int weaving = 0, samples = 0;
        for (int t = 0; t < 400 && u.Fights.Encounters.Contains(e); t++)
        {
            runner.Step(u);
            if (e.Of(falcon.Id) is not { Active: true } p || e.Of(corsair.Id) is not { Active: true } q || p.Move == CombatMove.Flee) continue;
            if (EncounterMotion.ThreatChance(u, e, p, falcon, out _) < u.Rules.EncounterWeaveChance) continue;
            samples++;
            var rel = q.Pos - p.Pos; var mv = p.Pos - p.PrevPos;
            if (rel.Length > 1e-3f && MathF.Abs(mv.X * rel.Y - mv.Y * rel.X) / rel.Length > 0.05f) weaving++;
        }
        _out.WriteLine($"Falke unter Beschuss: {samples} Ticks über der Schwelle, davon {weaving} mit Querbewegung");
        Assert.True(samples > 20 && weaving > samples / 3, $"Haken {weaving}/{samples}");
    }

    [Fact]
    public void Slots_loesen_versetzt_aus_und_Spielerschiff_nie()
    {
        var u = World(true);
        var (bc, corsair) = Pair(u, "battlecruiser", "corsair", new Vec2(0f, 0f), new Vec2(200f, 0f));
        var e = Engage.StartIntercept(u, bc, corsair);
        var offsets = Enumerable.Range(0, bc.Fit.Count).Select(s => EncounterMotion.SlotOffset(u, e, bc, s)).ToList();
        _out.WriteLine("Versatz je Slot (s): " + string.Join(" ", offsets.Select(o => o.ToString("0.00"))));
        Assert.All(offsets, o => Assert.True(o == 0f || (o >= 0.49f && o <= 0.76f)));
        Assert.True(offsets.Distinct().Count() > 1, "alle Slots gleich");
        Assert.Equal(offsets, Enumerable.Range(0, bc.Fit.Count).Select(s => EncounterMotion.SlotOffset(u, e, bc, s)).ToList());   // fest
        Assert.Equal(0f, EncounterMotion.SlotOffset(u, e, u.Ships[u.PlayerShip], 0));
        u.Rules.EncounterMotion = false;
        Assert.All(Enumerable.Range(0, bc.Fit.Count), s => Assert.Equal(0f, EncounterMotion.SlotOffset(u, e, bc, s)));
    }

    sealed record Bahn(float Start, float Min, float Max, float Quer, int Passes, int Ticks, int Hits, string Outcome, ulong Hash, float Role);

    Bahn Messen(bool on, string a, string b, int ticks, ulong seed = 3)
    {
        var u = World(on, seed);
        var (sa, sb) = Pair(u, a, b, new Vec2(40f, 0f), new Vec2(-40f, 0f));
        var e = Engage.StartIntercept(u, sa, sb);
        int hits = 0; string outcome = "läuft";
        u.Events.Raised += ev => { if (ev is ShotFired sf && sf.Hit) hits++; if (ev is EncounterEnded en && en.Encounter == e.Id) outcome = en.Outcome; };
        float start = Vec2.Distance(e.Of(sa.Id)!.Pos, e.Of(sb.Id)!.Pos), min = float.MaxValue, max = 0f;
        int moving = 0, quer = 0, passes = 0, t = 0;
        float d1 = float.NaN, d2 = float.NaN;
        var runner = new SimulationRunner();
        for (; t < ticks && u.Fights.Encounters.Contains(e); t++)
        {
            runner.Step(u);
            if (e.Of(sa.Id) is not { Active: true } p || e.Of(sb.Id) is not { Active: true } q || t < 60 || p.Move == CombatMove.Flee || q.Move == CombatMove.Flee) continue;
            var rel = q.Pos - p.Pos; float d = rel.Length;
            min = MathF.Min(min, d); max = MathF.Max(max, d);
            var mv = p.Pos - p.PrevPos;
            if (mv.Length > 0.05f && d > 1e-3f) { moving++; if (MathF.Abs(mv.X * rel.Y - mv.Y * rel.X) / d > 0.5f * MathF.Abs(mv.X * rel.X + mv.Y * rel.Y) / d) quer++; }
            if (!float.IsNaN(d2) && d1 < d2 && d1 <= d) passes++;
            d2 = d1; d1 = d;
        }
        return new Bahn(start, min, max, moving == 0 ? 0f : quer / (float)moving, passes, t, hits, outcome, UniverseHash.Compute(u), CombatSense.Preferred(u, sa));
    }

    [Theory]
    [InlineData("falcon", "falcon")]
    [InlineData("corvette", "corvette")]
    [InlineData("destroyer", "destroyer")]
    public void Bahn_vorher_nachher(string a, string b)
    {
        var off = Messen(false, a, b, 1200);
        var on = Messen(true, a, b, 1200);
        foreach (var (name, r) in new[] { ("aus", off), ("an ", on) })
            _out.WriteLine($"{a} gegen {b} [{name}]: Rollenabstand {r.Role:0} m | Start {r.Start:0} m | Abstand ohne Flucht {(r.Max > 0f ? $"{r.Min:0}–{r.Max:0} m" : "– (vor Tick 60 entschieden)")} | quer {r.Quer:P0} | Annäherungen {r.Passes} | {r.Ticks} Ticks = {r.Ticks / 4f:0} s, Treffer {r.Hits}, Ausgang {r.Outcome}");
        Assert.True(on.Start > off.Start, "Startabstand nicht nach Ausrüstung");
        Assert.True(on.Max - on.Min >= 0.15f * on.Role, $"Abstand atmet nicht ({on.Min:0}–{on.Max:0} bei {on.Role:0})");
        Assert.True(on.Min > 2f * ShipSizes.HalfLength(null, SlotSize.S), $"zu nah ({on.Min:0.0})");
    }

    [Theory]
    [InlineData(true, 60)]
    [InlineData(false, 60)]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    public void Speichern_Laden_mitten_im_Gefecht_bitgleich(bool on, int pre)
    {
        var u = World(on);
        var (sa, sb) = Pair(u, "falcon", "falcon", new Vec2(40f, 0f), new Vec2(-40f, 0f));
        var e = Engage.StartIntercept(u, sa, sb);
        var runner = new SimulationRunner();
        for (int t = 0; t < pre; t++) runner.Step(u);
        Assert.Contains(e, u.Fights.Encounters);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        var runner2 = new SimulationRunner();
        for (int t = 0; t < 200; t++) { runner.Step(u); runner2.Step(v); }
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }
}
