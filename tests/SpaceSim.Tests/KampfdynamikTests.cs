using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;
using static SpaceSim.Tests.KampfdynamikMessung;

namespace SpaceSim.Tests;

/// <summary>
/// Dynamisches Gefecht (<see cref="EconomyRules.CombatDynamics"/>, docs/KAMPF.md „Dynamisches Gefecht“): Gefechtstempo in echten Einheiten je Sekunde,
/// Angriffsläufe statt Kreisen, Pendeln der Großschiffe, Absetzen bei Schaden, Quertempo in der Trefferregel. Gemessen in der echten Standardwelt.
/// </summary>
public class KampfdynamikTests
{
    readonly ITestOutputHelper _out;
    public KampfdynamikTests(ITestOutputHelper o) => _out = o;

    /// <summary>Rücknahme für die Referenz-Hash-Tests (erste Zeile von <c>SchutzKonvoiTests.RevertSchutz</c>).</summary>
    internal static void RevertCombatDynamics(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.CombatDynamics = false;
        r.FleeHoldTicks = 0; r.FleeDistanceFactor = 1f;
        r.PoliceHunt = false;
    }

    [Fact]
    public void Schalter_CodeAus_StandardweltAn_RuecknahmeAus()
    {
        Assert.False(new EconomyRules().CombatDynamics);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.CombatDynamics);
        RevertCombatDynamics(def);
        Assert.False(WorldBuilder.Build(def, 1).Rules.CombatDynamics);
        Assert.False(TestWorlds.Def().Rules!.CombatDynamics && Environment.GetEnvironmentVariable("SPACESIM_DYN") != "on");
    }

    [Fact]
    public void Gefechtstempo_ist_Reisetempo_je_Sekunde()
    {
        foreach (bool on in new[] { false, true })
        {
            var u = World(on);
            var r = Duel(u, "falcon", "corsair", 400);
            var falcon = r.Tracks.First();
            float travel = 40f;   // Falke: 10 Einheiten je Tick = 40 je Sekunde
            _out.WriteLine($"{(on ? "an " : "aus")}: Falke Ø {falcon.Value.MeanSpeed:0.0} E/s, höchstens {falcon.Value.SpeedMax:0.0} E/s (Reise {travel:0})");
            if (on) Assert.InRange(falcon.Value.SpeedMax, travel * 0.95f, travel * 1.25f);   // Stellung „Antrieb“ gibt bis +10 %
            else Assert.True(falcon.Value.SpeedMax < travel * 0.35f, "alte Lesart: ein Viertel des Reisetempos");
        }
    }

    [Theory]
    [InlineData("falcon", "corsair")]
    [InlineData("falcon", "falcon")]
    [InlineData("corsair", "corsair")]
    [InlineData("corvette", "corvette")]
    public void Jaeger_fliegen_Angriffslaeufe_statt_zu_kreisen(string a, string b)
    {
        var u = World(true);
        var r = Duel(u, a, b);
        foreach (var (id, tr) in r.Tracks.Where(kv => kv.Value.Ticks > 120))
        {
            float minutes = tr.Ticks / 240f;
            _out.WriteLine(tr.Line($"{a}/{b} #{id.Value}", 0f));
            Assert.True(tr.Phases[(int)RunPhase.Pass] > 0 && tr.Phases[(int)RunPhase.Break] > 0 && tr.Phases[(int)RunPhase.Turn] > 0, "alle Phasen eines Angriffslaufs");
            Assert.True(tr.Passes >= 3, $"zu wenige Annäherungen ({tr.Passes})");
            Assert.True(tr.NetRevolutions / minutes < 2.5f, $"kreist: {tr.NetRevolutions:0.0} Umläufe netto in {minutes:0.0} min");
            Assert.True(tr.Share(tr.Stand) < 0.05f, "steht nicht herum");
        }
        Assert.NotEqual("timeout", r.Outcome);
    }

    [Fact]
    public void Kaperer_greift_stehendes_Spielerschiff_aus_wechselnden_Richtungen_an()
    {
        foreach (bool on in new[] { false, true })
        {
            var u = World(on);
            var r = Raid(u, "corsair", 0);
            var tr = r.Tracks.Single().Value;
            _out.WriteLine(tr.Line(on ? "an" : "aus", 34.5f) + $" | Dauer {r.Ticks / 4f:0} s, {r.Outcome}");
            if (!on) continue;
            Assert.True(tr.Passes >= 6, $"Vorbeiflüge {tr.Passes}");
            Assert.True(tr.NetRevolutions < 1f, $"netto {tr.NetRevolutions:0.0} Umläufe (Kreisen)");
            Assert.True(tr.Share(tr.Stand) < 0.05f, $"steht {tr.Share(tr.Stand):P0}");
            Assert.Equal("destroyed", r.Outcome);
        }
    }

    [Theory]
    [InlineData("bastion", "bastion")]
    [InlineData("destroyer", "destroyer")]
    [InlineData("gunboat", "gunboat")]
    public void Grossschiff_haelt_Breitseite_und_wechselt_den_Abstand_statt_zu_kreisen(string a, string b)
    {
        var u = World(true);
        var r = Duel(u, a, b, 1200);
        var tr = r.Tracks.First().Value;
        _out.WriteLine(tr.Line(a, 16.4f));
        Assert.True(tr.Phases[(int)RunPhase.Glide] > tr.Ticks / 2, "hält Stellung");
        Assert.Equal(0, tr.Phases[(int)RunPhase.Attack] + tr.Phases[(int)RunPhase.Pass]);
        Assert.True(tr.NetRevolutions < 0.3f, $"kreist: {tr.NetRevolutions:0.00} Umläufe");
        // (das Quer-Pendeln der Breitseite zählt als Quertempo, aber nicht als Umrunden: netto 0 und kein halber Umlauf in 10 s, siehe unten)
        Assert.True(tr.CircleShare() < 0.02f, "kein halber Umlauf in 10 s");
        Assert.True(tr.Max - tr.Min > 25f, $"Abstand wechselt nicht ({tr.Min:0}–{tr.Max:0})");
        Assert.True(tr.Min > 60f, $"zu nah: {tr.Min:0}");
    }

    [Theory]
    [InlineData("falcon", "corsair")]
    [InlineData("corsair", "corsair")]
    [InlineData("falcon", "falcon")]
    public void Jaeger_umrunden_sich_nicht_in_eine_Drehrichtung(string a, string b)
    {
        var u = World(true);
        var r = Duel(u, a, b);
        foreach (var tr in r.Tracks.Values.Where(t => t.Ticks > 120))
        {
            Assert.True(tr.CircleShare() < 0.02f, $"{a}/{b}: halber Umlauf in 10 s bei gleichem Abstand ({tr.CircleShare():P0})");
            Assert.True(tr.NetRevolutions / (tr.Ticks / 240f) < 1.2f, $"{a}/{b}: netto {tr.NetRevolutions:0.0} Umläufe");
        }
    }

    [Fact]
    public void Flucht_dauert_laenger_als_ohne_Schalter()
    {
        int Time(int hold, out string outcome)
        {
            var u = World(true);
            u.Rules.FleeHoldTicks = hold; u.Rules.FleeDistanceFactor = hold > 0 ? 1.3f : 1f;
            var r = Duel(u, "corvette", "corsair");
            outcome = r.Outcome;
            return r.Ticks;
        }
        int off = Time(0, out var o0), on = Time(40, out var o1);
        _out.WriteLine($"Flucht Korsar vor Korvette: aus {off / 4f:0} s ({o0}), an {on / 4f:0} s ({o1})");
        Assert.Equal("fled", o0); Assert.Equal("fled", o1);
        Assert.True(on >= off + 40, $"Flucht nicht länger: {off} → {on} Ticks");
    }

    [Fact]
    public void Flucht_Frist_wird_gespeichert_und_gehasht()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-900f, -900f));
        u.PlayerSector = Nebelmark;
        var (sa, sb) = Pair(u, "corvette", "corsair", new Vec2(60f, 0f), new Vec2(-60f, 0f));
        var e = Engage.StartIntercept(u, sa, sb);
        var runner = new SimulationRunner();
        for (int t = 0; t < 120 && !e.Participants.Any(p => p.ClearSince != 0); t++) runner.Step(u);
        Assert.Contains(e.Participants, p => p.ClearSince != 0);
        var h0 = UniverseHash.Compute(u);
        var (v, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        Assert.Equal(h0, UniverseHash.Compute(v));
        var runner2 = new SimulationRunner();
        for (int t = 0; t < 120; t++) { runner.Step(u); runner2.Step(v); }
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Beschaedigter_Jaeger_setzt_sich_ab_bis_der_Schild_zurueck_ist()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-900f, -900f));
        u.PlayerSector = Nebelmark;
        var (sa, sb) = Pair(u, "falcon", "corsair", new Vec2(60f, 0f), new Vec2(-60f, 0f));
        var e = Engage.StartIntercept(u, sa, sb);
        var runner = new SimulationRunner();
        for (int t = 0; t < 12; t++) runner.Step(u);
        sa.Hull = sa.MaxHull * 0.4f;
        sa.Systems.ShieldMissing = sa.Stats.Shield;
        var pa = e.Of(sa.Id)!;
        float d0 = Vec2.Distance(pa.Pos, e.Of(sb.Id)!.Pos);
        bool withdrew = false;
        float dMax = d0;
        for (int t = 0; t < 40 && u.Fights.Encounters.Contains(e) && pa.Active; t++)
        {
            runner.Step(u);
            withdrew |= pa.Run == RunPhase.Withdraw;
            if (e.Of(sb.Id) is { Active: true } pb) dMax = MathF.Max(dMax, Vec2.Distance(pa.Pos, pb.Pos));
        }
        _out.WriteLine($"Absetzen: {withdrew}, Abstand {d0:0} → größter {dMax:0} m");
        Assert.True(withdrew, "setzt sich ab");
        Assert.True(dMax > d0 + 30f, "gewinnt Abstand");
    }

    [Fact]
    public void Trefferregel_zaehlt_das_Quertempo()
    {
        var u = World(true);
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-900f, -900f));
        u.PlayerSector = Nebelmark;
        var (sa, sb) = Pair(u, "falcon", "corsair", new Vec2(100f, 0f), new Vec2(0f, 0f));
        var e = Engage.StartIntercept(u, sa, sb);
        var shooter = e.Of(sb.Id)!; var target = e.Of(sa.Id)!;
        shooter.Pos = shooter.PrevPos = new Vec2(0f, 0f);
        target.PrevPos = new Vec2(110f, 0f); target.Pos = new Vec2(100f, 0f); target.Speed = 40f;   // frontal heran
        Assert.True(CombatDynamics.HitSpeed(u, e, shooter, target) < 0.01f);
        target.PrevPos = new Vec2(100f, -10f);   // quer vorbei
        Assert.Equal(40f, CombatDynamics.HitSpeed(u, e, shooter, target), 2);
        u.Rules.CombatDynamics = false;
        Assert.Equal(40f, CombatDynamics.HitSpeed(u, e, shooter, target));   // alt: Gesamttempo
    }

    [Fact]
    public void Ohne_Schalter_keine_Manoeverphase()
    {
        var u = World(false);
        var r = Duel(u, "falcon", "corsair", 300);
        foreach (var tr in r.Tracks.Values) Assert.Equal(tr.Ticks, tr.Phases[0]);
    }

    [Theory]
    [InlineData(true, 60)]
    [InlineData(true, 0)]
    [InlineData(true, 137)]
    public void Speichern_Laden_mitten_im_Gefecht_bitgleich(bool on, int pre)
    {
        var u = World(on);
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-900f, -900f));
        u.PlayerSector = Nebelmark;
        var (sa, sb) = Pair(u, "falcon", "corsair", new Vec2(40f, 0f), new Vec2(-40f, 0f));
        var e = Engage.StartIntercept(u, sa, sb);
        var runner = new SimulationRunner();
        for (int t = 0; t < pre; t++) runner.Step(u);
        Assert.Contains(e, u.Fights.Encounters);
        Assert.Contains(e.Participants, p => p.Run != RunPhase.None || pre == 0);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        var runner2 = new SimulationRunner();
        for (int t = 0; t < 200; t++) { runner.Step(u); runner2.Step(v); }
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }

    [Fact]
    public void Deterministisch()
    {
        ulong Run()
        {
            var u = World(true);
            Duel(u, "falcon", "corsair", 400);
            return UniverseHash.Compute(u);
        }
        Assert.Equal(Run(), Run());
    }
}
