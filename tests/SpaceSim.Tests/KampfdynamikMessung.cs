using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Messung „Dynamisches Gefecht“ (docs/KAMPF.md): räumliche Gefechte in der echten Standardwelt (keine Rücknahmen) bis zum Ende rechnen und die Bahn jedes
/// NPC-Teilnehmers gegen sein Ziel vermessen — Abstand, Winkelgeschwindigkeit um das Ziel, Anteil Kreisen/Anflug/Rückzug/Stehen, Tempo im Gefecht gegen das
/// Reisetempo. Ausgabe als Tabelle; die Asserts stehen in <see cref="KampfdynamikTests"/>.
/// </summary>
public class KampfdynamikMessung
{
    readonly ITestOutputHelper _out;
    public KampfdynamikMessung(ITestOutputHelper o) => _out = o;

    internal static readonly SectorId Nebelmark = new(9);

    internal sealed class Track
    {
        public int[] Phases = new int[8];
        public int[] OrbitPhases = new int[8];
        public int CurPhase, RunNow, RunMax, OrbitOwn;
        readonly List<(float Ang, float D)> _hist = new();
        float _unwrapped;
        public int Ticks, Stand, Orbit, Approach, Retreat, Mixed, Passes, InReach;
        public float Min = float.MaxValue, Max, Swept, Net, SpeedSum, SpeedMax, OmegaSum;
        float _prevAng = float.NaN, _d1 = float.NaN, _d2 = float.NaN, _prevD = float.NaN;

        /// <summary>Ein Tick: eigene Position (vorher/jetzt), Ziel (vorher/jetzt), Reisetempo in E/s.</summary>
        public void Add(Vec2 pos, Vec2 prev, Vec2 target, Vec2 targetPrev, float travelPerSec, float reach, float dtSec)
        {
            var rel = pos - target;
            float d = rel.Length;
            Ticks++;
            if (reach > 0f && d <= reach) InReach++;
            Min = MathF.Min(Min, d); Max = MathF.Max(Max, d);
            float ang = MathF.Atan2(rel.Y, rel.X);
            float da = 0f;
            if (!float.IsNaN(_prevAng)) { da = ang - _prevAng; while (da > MathF.PI) da -= 2 * MathF.PI; while (da < -MathF.PI) da += 2 * MathF.PI; Swept += MathF.Abs(da); Net += da; }
            _prevAng = ang;
            _unwrapped += da;
            _hist.Add((_unwrapped, d));
            float sp = (pos - prev).Length / dtSec;
            SpeedSum += sp; SpeedMax = MathF.Max(SpeedMax, sp);
            // relative Bewegung zum Ziel: radial (Abstandsänderung) und quer (Winkel × Abstand)
            float vr = float.IsNaN(_prevD) ? 0f : (d - _prevD) / dtSec;
            float vt = MathF.Abs(da) * d / dtSec;
            OmegaSum += MathF.Abs(da) * 180f / MathF.PI / dtSec;
            _prevD = d;
            // eigene Bahn: nur die eigene Bewegung gegen die Sichtlinie zum Ziel (ein querfliegendes Ziel zählt nicht mit)
            if (d > 1e-3f && sp >= 0.1f * travelPerSec)
            {
                var ov = (pos - prev) * (1f / dtSec); var los = rel * (-1f / d);
                float ot = MathF.Abs(ov.X * los.Y - ov.Y * los.X), orad = ov.X * los.X + ov.Y * los.Y;
                if (ot > 2f * MathF.Abs(orad)) OrbitOwn++;
            }
            float rel2 = MathF.Max(sp, (target - targetPrev).Length / dtSec);
            if (rel2 < 0.1f * travelPerSec && MathF.Abs(vr) < 0.1f * travelPerSec && vt < 0.1f * travelPerSec) Stand++;
            else if (vt > 2f * MathF.Abs(vr)) { Orbit++; OrbitPhases[CurPhase]++; RunNow++; RunMax = Math.Max(RunMax, RunNow); }
            else if (vr < 0f && -vr > 2f * vt) Approach++;
            else if (vr > 0f && vr > 2f * vt) Retreat++;
            else Mixed++;
            if (!(rel2 >= 0.1f * travelPerSec || MathF.Abs(vr) >= 0.1f * travelPerSec || vt >= 0.1f * travelPerSec && vt > 2f * MathF.Abs(vr))) RunNow = 0;
            else if (vt <= 2f * MathF.Abs(vr)) RunNow = 0;
            if (!float.IsNaN(_d2) && _d1 < _d2 && _d1 <= d) Passes++;
            _d2 = _d1; _d1 = d;
        }

        /// <summary>
        /// Echtes Kreisen: Anteil der 10-s-Fenster, in denen das Schiff mindestens einen halben Umlauf (netto, eine Drehrichtung) um das Ziel flog und dabei den Abstand
        /// nur um höchstens den Faktor 1,6 änderte (Verfolgen eines querfliegenden Ziels oder ein Vorbeiflug ist kein Kreisen).
        /// </summary>
        public float CircleShare(int window = 40)
        {
            int n = 0, total = 0;
            for (int i = 0; i + window < _hist.Count; i++)
            {
                total++;
                float dmin = float.MaxValue, dmax = 0f;
                for (int k = i; k <= i + window; k++) { dmin = MathF.Min(dmin, _hist[k].D); dmax = MathF.Max(dmax, _hist[k].D); }
                if (MathF.Abs(_hist[i + window].Ang - _hist[i].Ang) >= MathF.PI && dmax <= 1.6f * MathF.Max(1f, dmin)) n++;
            }
            return total == 0 ? 0f : n / (float)total;
        }

        public float Share(int n) => Ticks == 0 ? 0f : n / (float)Ticks;
        public float OrbitShare => Share(Orbit);
        public float MeanSpeed => Ticks == 0 ? 0f : SpeedSum / Ticks;
        public float MeanOmega => Ticks == 0 ? 0f : OmegaSum / Ticks;
        public float Revolutions => Swept / (2f * MathF.PI);
        public float NetRevolutions => MathF.Abs(Net) / (2f * MathF.PI);
        public List<string> Trace = new();

        public string Line(string who, float travel) =>
            $"{who,-30} {Ticks,5}T | d {Min,5:0}–{Max,5:0} | Winkel ges. {Revolutions,4:0.0} netto {NetRevolutions,4:0.0} U | ω {MeanOmega,5:0.0}°/s | Kreisen {Share(Orbit),4:P0} Anflug {Share(Approach),4:P0} Rückzug {Share(Retreat),4:P0} gemischt {Share(Mixed),4:P0} Stehen {Share(Stand),4:P0} | Annäh. {Passes,3} | v Ø {MeanSpeed,5:0.0} max {SpeedMax,5:0.0} E/s (Reise {travel,5:0.0}) | in Reichw. {Share(InReach),4:P0} | Phasen A/P/B/W/G/R {string.Join("/", Phases.Skip(1).Take(6).Select(n => (Ticks == 0 ? 0 : 100 * n / Ticks).ToString()))} | Kreisen eig. {Share(OrbitOwn),4:P0} | Kreisen echt {CircleShare(),4:P0} | längste Kreis-Serie {RunMax / 4f,4:0.0} s | Kreisen in {string.Join("/", OrbitPhases.Skip(1).Take(6).Select(n => (Ticks == 0 ? 0 : 100 * n / Ticks).ToString()))}";
    }

    internal static Universe World(bool? dynamic = null, ulong seed = 3)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        if (dynamic is { } on) def.Rules!.CombatDynamics = on;
        var u = WorldBuilder.Build(def, seed);
        u.Rules.PlayerRaids = false;
        return u;
    }

    internal static void Place(Universe u, Ship s, SectorId sector, Vec2 pos)
    {
        if (s.Transit is not null) u.FinishTransit(s);
        if (s.Command is not null) Commands.Cancel(u, s);
        if (Squadrons.Get(u, s) is { } sq) Squadrons.Disband(u, sq);
        s.Order = null; s.Phase = TradePhase.Idle; s.MinePhase = MinePhase.Idle;
        if (s.Sector != sector) u.MoveShip(s, sector);
        s.Position = pos;
        s.DockedAt = default;
    }

    internal static (Ship A, Ship B) Pair(Universe u, string modelA, string modelB, Vec2 a, Vec2 b)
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

    internal sealed record Result(Dictionary<ShipId, Track> Tracks, int Ticks, int Hits, string Outcome);

    /// <summary>Rechnet das Gefecht und vermisst die beobachteten NPC-Schiffe; <paramref name="player"/> steuert das aktive Spielerschiff je Tick (wie die Ansicht).</summary>
    internal static Result Run(Universe u, Encounter e, IEnumerable<Ship> watch, int maxTicks, Action<int>? player = null)
    {
        var runner = new SimulationRunner();
        var tracks = watch.ToDictionary(s => s.Id, _ => new Track());
        int hits = 0;
        string outcome = "läuft";
        u.Events.Raised += ev => { if (ev is ShotFired sf && sf.Hit) hits++; if (ev is EncounterEnded en && en.Encounter == e.Id) outcome = en.Outcome; };
        int t = 0;
        for (; t < maxTicks; t++)
        {
            player?.Invoke(t);
            runner.Step(u);
            if (!u.Fights.Encounters.Contains(e)) break;
            if (t < 4) continue;
            foreach (var (id, tr) in tracks)
            {
                if (e.Of(id) is not { Active: true } p || p.Move == CombatMove.Flee) continue;
                if (e.Of(p.Target) is not { Active: true } tp) continue;
                var ship = u.Ships[id];
                tr.Phases[(int)p.Run]++; tr.CurPhase = (int)p.Run;
                tr.Trace.Add(FormattableString.Invariant($"{t},{p.Pos.X:0.00},{p.Pos.Y:0.00},{tp.Pos.X:0.00},{tp.Pos.Y:0.00},{(int)p.Run},{p.Dir.X:0.000},{p.Dir.Y:0.000}"));
                tr.Add(p.Pos, p.PrevPos, tp.Pos, tp.PrevPos, Travel.SpeedOf(ship) / SimClock.TickInterval, CombatSense.MaxRange(u, ship), SimClock.TickInterval);
            }
        }
        return new Result(tracks, t, hits, outcome);
    }

    /// <summary>Bahnen als CSV (t, x, y, Ziel x, Ziel y, Phase, Blickrichtung) nach SPACESIM_TRACE (Verzeichnis), für die Vorher/Nachher-Bilder.</summary>
    internal static void Dump(Result r, string name)
    {
        var dir = Environment.GetEnvironmentVariable("SPACESIM_TRACE");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        foreach (var (id, tr) in r.Tracks)
            File.WriteAllLines(Path.Combine(dir, $"{name}_{id.Value}.csv"), new[] { "t,x,y,tx,ty,phase,dx,dy" }.Concat(tr.Trace));
    }

    /// <summary>NPC gegen NPC: Streife (Modell A) stellt Kaperer (Modell B).</summary>
    internal static Result Duel(Universe u, string a, string b, int maxTicks = 2400)
    {
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(-900f, -900f));
        u.PlayerSector = Nebelmark;
        var (sa, sb) = Pair(u, a, b, new Vec2(60f, 0f), new Vec2(-60f, 0f));
        var e = Engage.StartIntercept(u, sa, sb);
        return Run(u, e, new[] { sa, sb }, maxTicks);
    }

    /// <summary>
    /// Kaperer (Modell) gegen das Spielerschiff. Spieler: 0 steht, 1 fliegt geradeaus (Reisetempo der Ansicht), 2 dreht auf den Kaperer und fliegt mit halbem
    /// Tempo heran (typischer Angriff), 3 fliegt Kurven (Slalom).
    /// </summary>
    internal static Result Raid(Universe u, string model, int mode, int maxTicks = 1600)
    {
        var me = u.Ships[u.PlayerShip];
        Place(u, me, Nebelmark, new Vec2(0f, 0f));
        u.PlayerSector = Nebelmark;
        var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
        var raider = WorldBuilder.NewShip(u, new ShipId(u.Ships.Keys.Max(k => k.Value) + 1), raid0.Role, raid0.Owner, Nebelmark, 200f, 30f, model);
        u.AddShip(raider); raider.DockedAt = default;
        var e = Engage.StartRaid(u, raider, me, u.Sectors[Nebelmark]);
        var heading = new Vec2(-1f, 0f);
        float v = 45f * SimClock.TickInterval;   // Spieler: 45 E/s in der Ansicht
        return Run(u, e, new[] { raider }, maxTicks, t =>
        {
            if (mode == 0) return;
            var rp = e.Of(raider.Id);
            if (mode == 2 && rp is not null)
            {
                var to = (rp.Pos - me.Position);
                if (to.Length > 1e-3f) heading = CombatAutopilot.Turn(heading, to.Normalized(), 120f * SimClock.TickInterval);
                me.Position += heading * (to.Length > 60f ? v * 0.5f : 0f);
            }
            else if (mode == 3) { heading = CombatAutopilot.Turn(heading, CombatAutopilot.FromBearing(90f + 70f * MathF.Sin(t / 40f)), 120f * SimClock.TickInterval); me.Position += heading * v; }
            else me.Position += heading * v;
            if (e.Of(me.Id) is { } mp) mp.Dir = heading;
        });
    }

    internal static string Header => $"{"Schiff",-30} {"Dauer",6} | Abstand | Umläufe | Winkelgeschw. | Anteile je Tick | Annäherungen (lok. Minima) | Tempo";

    [Fact]
    public void Messung_Gefechtsbahnen()
    {
        bool? dyn = Environment.GetEnvironmentVariable("SPACESIM_DYN") switch { "on" => true, "off" => false, _ => null };
        _out.WriteLine($"Schalter combatDynamics: {(dyn?.ToString() ?? "Standardwelt")}");
        _out.WriteLine(Header);
        foreach (var (a, b) in new[] { ("falcon", "corsair"), ("corsair", "corsair"), ("falcon", "falcon"), ("corvette", "corsair"), ("corvette", "corvette"), ("destroyer", "corsair"), ("bastion", "bastion"), ("destroyer", "destroyer"), ("battlecruiser", "destroyer"), ("gunboat", "gunboat"), ("warden", "corsair"), ("missile_boat", "falcon") })
        {
            var u = World(dyn);
            var r = Duel(u, a, b);
            foreach (var (id, tr) in r.Tracks) _out.WriteLine(tr.Line($"{a}/{b}: #{id.Value} {u.Ships.GetValueOrDefault(id)?.ModelKey ?? "(weg)"}", u.Ships.TryGetValue(id, out var s) ? Travel.SpeedOf(s) / SimClock.TickInterval : 0f));
            _out.WriteLine($"   Dauer {r.Ticks / 4f:0} s, Treffer {r.Hits}, Ausgang {r.Outcome}");
            Dump(r, $"{(dyn == true ? "nachher" : dyn == false ? "vorher" : "welt")}_{a}_{b}");
        }
        foreach (var model in new[] { "corsair", "falcon" })
            for (int mode = 0; mode < 4; mode++)
            {
                var u = World(dyn);
                var r = Raid(u, model, mode);
                foreach (var (id, tr) in r.Tracks) _out.WriteLine(tr.Line($"Raid {model} Spieler {new[] { "steht", "geradeaus", "greift an", "Slalom" }[mode]}", u.Ships.TryGetValue(id, out var s) ? Travel.SpeedOf(s) / SimClock.TickInterval : 0f));
                _out.WriteLine($"   Dauer {r.Ticks / 4f:0} s, Treffer {r.Hits}, Ausgang {r.Outcome}");
                Dump(r, $"{(dyn == true ? "nachher" : dyn == false ? "vorher" : "welt")}_raid_{model}_{mode}");
            }
    }
}

public class KampfdynamikWerte
{
    readonly ITestOutputHelper _out;
    public KampfdynamikWerte(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Werte_je_Modell()
    {
        var u = KampfdynamikMessung.World();
        foreach (var model in new[] { "pip", "falcon", "corsair", "warden", "corvette", "gunboat", "destroyer", "bastion", "battlecruiser", "carrier", "missile_boat", "bomber" })
        {
            if (!u.ShipModels.ContainsKey(model)) { _out.WriteLine($"{model}: fehlt"); continue; }
            var (s, _) = KampfdynamikMessung.Pair(u, model, "corsair", new Vec2(0, 0), new Vec2(50, 0));
            var size = Docking.SizeOf(u, s);
            _out.WriteLine($"{model,-14} {size} Reise {Travel.SpeedOf(s) / SimClock.TickInterval,5:0.0} E/s | Haltabstand {CombatSense.Preferred(u, s),5:0} | Reichweite {CombatSense.MaxRange(u, s),5:0} | halbe Länge {(size is { } z ? ShipSizes.HalfLength(u.Rules, z) : 0f),4:0.0} | Wenden {(size is { } z2 ? SpaceSim.Core.Flight.ShipHandling.TurnDeg(u.Rules, z2) : 0f),4:0}°/s | Masse {s.Stats.Mass:0}");
        }
    }
}
