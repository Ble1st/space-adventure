using SpaceSim.Core;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Fehlerrunde (Prüfer: der Kriegstest gewann nur in <see cref="TestWorlds.Def"/> mit abgeschalteten Stellungen/Riesentürmen/Reichweiten): das Startpaket „war“ mit den
/// AUSGELIEFERTEN Standardregeln (Weltdatei unverändert, Treibstoff und Forschung an). Nutzerentscheidung: große Stationen bleiben stark — „große Stationen brauchen
/// schon mehrere große Schiffe“; deshalb bekommt das Paket große Schiffe, die Stationswerte bleiben.
/// </summary>
public class KriegstestStandardTests
{
    readonly ITestOutputHelper _out;
    public KriegstestStandardTests(ITestOutputHelper o) => _out = o;

    /// <summary>Ausgelieferte Standardwelt mit dem Startpaket (optional mit anderem Schiff/Verband — nur zum Messen).</summary>
    internal static Universe Shipped(string? model = null, string[]? wingmen = null, ulong? seed = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var opt = def.Player.StartOptions.First(o => o.Key == "war");
        if (model is not null) opt.Model = model;
        if (wingmen is not null) opt.Scenario!.Wingmen = wingmen.ToList();
        return WorldBuilder.Build(def, seed, "war");
    }

    /// <summary>
    /// Ältere Kampftests (Phase 28/31, Runde 16–25, Türme, Stellungen, Wirtschaftsabwehr …) sind auf das alte Paket kalibriert (vier Bollwerke, Regeln der
    /// <see cref="TestWorlds.Def"/>): stellt den alten Verband wieder her. Diese Tests messen das Paket mit den ausgelieferten Regeln eigens.
    /// </summary>
    public static void RevertWarPackage(WorldDef def)
    {
        if (def.Player?.StartOptions?.FirstOrDefault(o => o.Key == "war") is { Scenario: { } sc }) sc.Wingmen = new List<string> { "bastion", "bastion", "bastion" };
    }

    internal sealed record Result(bool Decided, string How, bool Alive, long Seconds, float Hull, float MaxHull, int WingmenLeft, int WingmenStart, int PoliceShots);

    /// <summary>
    /// Spielweg wie am Handy: Verband mit Regel „Angriff“ folgt, das aktive Schiff fliegt auf 0,7 × kürzeste Geschützreichweite (ohne Raketen) ab Außenhaut an das
    /// HQ heran (wie die Anflugautomatik), Zielhilfe mit echter Drehrate, Türme richten aus, Dauerfeuer auf die Station; bis die Station entschieden ist.
    /// </summary>
    internal static Result Attack(Universe u, int maxSeconds, Action<string>? log = null)
    {
        var me = u.Ships[u.PlayerShip];
        var hq = u.Stations.Values.First(x => x.Name == "Sektor-HQ Beta");
        var sq = Squadrons.Get(u, me);
        var wing = sq?.Members.Where(id => id != me.Id).ToList() ?? new List<ShipId>();
        int police = 0;
        string? fell = null;
        void Watch(SimEvent e)
        {
            if (e is ShotFired f && u.Ships.TryGetValue(f.Shooter, out var s) && ThreatMap.IsPolice(s)) police++;
            if (e is StationFell sf && sf.Station == hq.Id) fell = sf.How;
        }
        u.Events.Raised += Watch;
        float shortest = float.MaxValue;
        foreach (int slot in PlayerGunnery.WeaponSlots(u, me))
            if (Gunnery.WeaponAt(u, me, slot) is { } wm && !Missiles.IsMissile(wm)) shortest = MathF.Min(shortest, wm.Stat("range"));
        float standoff = hq.Radius + MathF.Max(12f, 0.7f * (shortest == float.MaxValue ? 40f : shortest));
        var runner = new SimulationRunner();
        float heading = AimAssist.Bearing(me.Position, hq.Position);
        long start = u.Tick;
        bool Decided() => fell is not null || !u.Stations.ContainsKey(hq.Id) || StationCombat.IsDown(u, hq);
        for (int i = 0; i < maxSeconds * SimClock.TicksPerSecond && !Decided(); i++)
        {
            runner.Step(u);
            if (u.PlayerShip != me.Id || !u.Ships.ContainsKey(me.Id)) break;
            float d = Vec2.Distance(me.Position, hq.Position);
            if (d > standoff) me.Position += (hq.Position - me.Position).Normalized() * MathF.Min(d - standoff, me.Stats.Speed / SimClock.TicksPerSecond);
            heading = AimAssist.Turn(heading, AimAssist.Bearing(me.Position, hq.Position), AimAssist.PlayerTurnRate, 1f / SimClock.TicksPerSecond);
            TurretTracking.StepPlayer(u, me, heading * 180f / MathF.PI, hq.Position, 1f / SimClock.TicksPerSecond);
            foreach (int slot in PlayerGunnery.WeaponSlots(u, me)) PlayerGunnery.TryFireAtStation(u, me, slot, hq.Id, heading * 180f / MathF.PI);
            if (log is not null && i % (30 * SimClock.TicksPerSecond) == 0)
                log($"t={(u.Tick - start) / SimClock.TicksPerSecond}s HQ Hülle {StationCombat.Hull(u, hq):0}/{StationCombat.MaxHull(u, hq):0} · ich {me.Hull:0}/{me.MaxHull:0} · Verband {wing.Count(id => u.Ships.ContainsKey(id))}/{wing.Count} · Abstand {Vec2.Distance(me.Position, hq.Position) - hq.Radius:0} m ab Außenhaut");
        }
        u.Events.Raised -= Watch;
        bool alive = u.PlayerShip == me.Id && u.Ships.ContainsKey(me.Id);
        return new Result(Decided(), fell ?? (!u.Stations.ContainsKey(hq.Id) ? "weg" : StationCombat.IsDown(u, hq) ? "ausgeschaltet" : "-"), alive,
            (u.Tick - start) / SimClock.TicksPerSecond, alive ? me.Hull : 0f, me.MaxHull, wing.Count(id => u.Ships.ContainsKey(id)), wing.Count, police);
    }

    [Fact]
    public void Ausgeliefert_PaketHatGrosseSchiffe_StationsregelnUnveraendert()
    {
        var u = Shipped();
        Assert.True(u.Rules.FixedMounts && u.Rules.StationGiantGuns && u.Rules.RangeScaleV2 && u.Rules.HitCurveV2);   // ausgelieferte Regeln, nicht die der TestWorlds.Def
        var me = u.Ships[u.PlayerShip];
        Assert.Equal("bastion", me.ModelKey);
        var sq = Squadrons.Get(u, me)!;
        var wing = sq.Members.Where(id => id != me.Id).Select(id => u.Ships[id].ModelKey).OrderBy(k => k).ToList();
        Assert.Equal(new[] { "bastion", "destroyer", "destroyer" }, wing);
        var hq = u.Stations.Values.First(x => x.Name == "Sektor-HQ Beta");
        Assert.True(StationCombat.GunRange(u, hq) > Vec2.Distance(me.Position, hq.Position), "Start in Reichweite der riesigen HQ-Geschütze");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1ul)]
    [InlineData(4ul)]
    public void Ausgeliefert_HqBetaFaelltMitDemVerband_SpielerLebt(ulong? seed)
    {
        var u = Shipped(seed: seed);
        var r = Attack(u, 300, s => _out.WriteLine("   " + s));
        _out.WriteLine($"Seed {seed?.ToString() ?? "Standard"}: {r}");
        Assert.True(r.Decided, $"HQ entschieden binnen 5 min ({r})");
        Assert.True(r.Alive, "Spieler lebt");
        Assert.True(r.Hull >= 0.5f * r.MaxHull, $"Bollwerk ≥ 50 % Hülle ({r.Hull:0}/{r.MaxHull:0})");
        Assert.InRange(r.Seconds, 40, 300);   // Bot mit sauberem Dauerfeuer ab der ersten Sekunde: ≈ 60–90 s; von Hand mit Anflug und Nachzielen länger
    }

    [Fact]
    public void Ausgeliefert_NurBollwerke_SindGegenDasHqAussichtslos()
    {
        // Nutzerentscheidung „große Stationen bleiben stark“: das alte Paket (vier Bollwerke) verliert mit den ausgelieferten Regeln
        var u = Shipped(wingmen: new[] { "bastion", "bastion", "bastion" });
        var r = Attack(u, 300);
        _out.WriteLine($"vier Bollwerke: {r}");
        Assert.False(r.Decided && r.Alive, $"vier Bollwerke nehmen das HQ nicht ({r})");
    }

    /// <summary>Messhilfe (Umgebung SPACESIM_WARPROBE=1): Varianten des Pakets gegen das HQ Beta mit den ausgelieferten Regeln.</summary>
    [Fact]
    public void Messung_Varianten()
    {
        if (Environment.GetEnvironmentVariable("SPACESIM_WARPROBE") is not { Length: > 0 } spec) return;
        foreach (var v in spec.Split(';'))
        {
            var at = v.Split('@');
            var parts = at[0].Split(':');
            var u = Shipped(parts[0], parts.Length < 2 ? null : parts[1].Length > 0 ? parts[1].Split(',') : Array.Empty<string>(), at.Length > 1 ? ulong.Parse(at[1]) : null);
            var me0 = u.Ships[u.PlayerShip]; var hq0 = u.Stations.Values.First(x => x.Name == "Sektor-HQ Beta");
            _out.WriteLine($"   HQ Radius {hq0.Radius:0} Geschütze {StationCombat.GunRange(u, hq0):0} · Abstand Start {Vec2.Distance(me0.Position, hq0.Position) - hq0.Radius:0} · Waffen " + string.Join(", ", PlayerGunnery.WeaponSlots(u, me0).Select(sl => Gunnery.WeaponAt(u, me0, sl) is { } w ? $"{w.Key} {w.Stat("range"):0}" : "-")) + $" · Wallet {u.PlayerWallet.Credits:0}");
            long t0 = u.Tick; float c0 = u.PlayerWallet.Credits;
            var r = Attack(u, 600, s => _out.WriteLine("   " + s));
            _out.WriteLine($"   Kasse {u.PlayerWallet.Credits - c0:0} in {(u.Tick - t0) / SimClock.TicksPerSecond} s");
            _out.WriteLine($"{v}: {r}");
        }
    }
}
