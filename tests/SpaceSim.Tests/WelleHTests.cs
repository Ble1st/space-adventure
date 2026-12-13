using SpaceSim.Core.Combat;
using SpaceSim.Core.Comms;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Welle H (drei Sonnet-Spieltests): H1 der Ansehensverlust durch umkämpfte Sektoren ist je Fraktion und Tag gedeckelt (Spenden heben die Beziehung wieder
/// über die Sperrschwellen); H2 Durchgangsrecht des Spielers trotz Sperren außerhalb eines Krieges (eigene Station im Sektor, leer auf der Hauptroute);
/// H3 Alarm für Spielerbehörden (Meldung mit Ort, Notschild, eigene Wachschiffe verteidigen).
/// </summary>
public class WelleHTests
{
    readonly Xunit.Abstractions.ITestOutputHelper _out;
    public WelleHTests(Xunit.Abstractions.ITestOutputHelper o) => _out = o;

    static readonly SectorId Beta = new(2), Delta = new(4);

    /// <summary>Welle H zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleH(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.PlayerContestLossPerDay = 0f;
        r.PlayerTransitRight = false;
        r.PlayerStationAlarm = false;
    }

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 500_000f;
        return u;
    }

    static Station St(Universe u, int id) => u.Stations[new StationId(id)];

    static Ship Own(Universe u, string model, Station at)
    {
        var m = u.ShipModels[model];
        var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
        s.HomeBase = at.Id;
        u.AddShip(s);
        s.RecomputeStats(u);
        return s;
    }

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.Equal(0f, c.PlayerContestLossPerDay); Assert.False(c.PlayerTransitRight); Assert.False(c.PlayerStationAlarm);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.Equal(0.05f, r.PlayerContestLossPerDay, 4); Assert.True(r.PlayerTransitRight); Assert.True(r.PlayerStationAlarm);
        Assert.True(r.PlayerContestLossPerDay < r.DonationDailyCap, "Tagesdeckel kleiner als eine Tagesspende");
        RevertWelleH(def);
        Assert.Equal(0f, r.PlayerContestLossPerDay); Assert.False(r.PlayerTransitRight); Assert.False(r.PlayerStationAlarm);
    }

    /// <summary>Ohne Spielerreich, Sperren gegen den Spieler und Angriffe auf Spielerbehörden ändert Welle H nichts an der NPC-Welt.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleH_Bitgleich()
    {
        var on = WorldBuilder.Build(WorldBuilder.Parse(WorldBuilder.DefaultWorldJson()));
        var offDef = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleH(offDef);
        var off = WorldBuilder.Build(offDef);
        new SimulationRunner().Run(on, 3000);
        new SimulationRunner().Run(off, 3000);
        Assert.Equal(UniverseHash.Compute(off), UniverseHash.Compute(on));
    }

    // ───────── H1 ─────────

    [Fact]
    public void Deckel_Rein_JeSchrittGleichmaessig()
    {
        var r = new EconomyRules { ContestOpinionLoss = 0.02f, RelationStepTicks = 100, DayTicks = 2400 };
        Assert.Equal(0.02f, PlayerContestCap.Limit(r, 0.02f));   // aus = alte Regel
        r.PlayerContestLossPerDay = 0.05f;
        Assert.Equal(0.05f / 24f, PlayerContestCap.Limit(r, 0.02f), 5);
        Assert.Equal(0.05f / 24f, PlayerContestCap.Limit(r, 0.06f), 5);   // drei umkämpfte Sektoren: derselbe Tagesdeckel
        Assert.Equal(0.001f, PlayerContestCap.Limit(r, 0.001f), 5);   // kleiner Verlust bleibt
    }

    /// <summary>
    /// Ein dauerhaft umkämpfter Sektor gegen die Union: ohne Deckel zieht er eine Tagesspende in ≈ 500 Ticks zurück auf −0,45; mit Deckel steigt die Beziehung
    /// mit einer Spende je Tag über die erste Sperrschwelle (samt Rückweg-Spanne) — die Sperren können fallen.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Umkaempft_TaeglicheSpende_HebtBeziehungUeberSperrschwelle(bool cap)
    {
        var u = World(r => { if (!cap) r.PlayerContestLossPerDay = 0f; });
        var me = u.PlayerFaction!.Value; var union = new FactionId(1);
        var sec = u.Sectors.Values.First(s => s.Owner == union);
        Relations.Set(u, union, me, -0.45f); Relations.Set(u, me, union, -0.45f);
        var comms = CommsActions.Default();
        int steps = u.Rules.DayTicks / u.Rules.RelationStepTicks;
        float threshold = u.Rules.LockThresholds[0] + u.Rules.LockHysteresis;
        var ends = new List<float>();
        for (int day = 0; day < 14; day++)
        {
            var res = comms.Execute(u, DonationAction.KeyFor(union, 5000f));
            Assert.True(res.Success, res.Message);
            for (int i = 0; i < steps; i++)
            {
                sec.Contested = true;
                sec.Influence[me] = 0.4f; sec.Influence[union] = 0.6f;
                u.Tick += u.Rules.RelationStepTicks;
                FactionPolicySystem.StepRelations(u);
            }
            ends.Add(Relations.Effective(u, union, u.PlayerActor));
        }
        _out.WriteLine($"Deckel {cap}: Tagesenden {string.Join(" ", ends.Select(x => x.ToString("0.00")))} (Schwelle {threshold:0.00})");
        if (cap) Assert.True(ends[^1] > threshold, $"Beziehung {ends[^1]:0.00} über Sperrschwelle {threshold:0.00}");
        else Assert.True(ends.Max() <= -0.40f, "ohne Deckel bleibt die Beziehung am Boden");
    }

    // ───────── H2 ─────────

    static (Universe u, Ship ship, FactionId owner) LockScenario(Action<EconomyRules>? tweak = null)
    {
        var u = World(tweak);
        var me = u.PlayerFaction!.Value;
        var owner = u.Sectors[Delta].Owner;
        Relations.Set(u, owner, me, -0.45f); Relations.Set(u, me, owner, -0.45f);
        u.Sectors[Delta].Control = ControlStage.Control;   // Stufe 3–5 erst mit Kontrolle (sonst Deckel 2)
        Assert.Equal(5, FactionPolicySystem.SetLevel(u, u.Sectors[Delta], 5, me));
        var ship = Own(u, "nomad", St(u, 33));   // Sektor-HQ Beta, eine Hauptroute nach Delta
        return (u, ship, owner);
    }

    static bool Reaches(Universe u, Ship ship, SectorId to) => u.FindRoute(ship.Sector, to, GateAccess.ProfileOf(u, ship)) is not null;

    [Fact]
    public void Sperre_LeeresSchiff_ErreichtWerftUeberHauptroute_BeladenNicht()
    {
        var (u, ship, _) = LockScenario();
        Assert.True(Reaches(u, ship, Delta), "leer über die Hauptroute");
        var gate = u.Gates.Values.First(g => g.Sector == Beta && u.Gates[g.Target].Sector == Delta);
        Assert.True(gate.MainRoute);
        var pass = GateAccess.Evaluate(u, gate, GateAccess.ProfileOf(u, ship), ship);
        Assert.Equal(AccessPolicy.Toll, pass.Policy);
        Assert.Contains("Durchgangsrecht", pass.Reason);
        ship.Cargo[new GoodId(1)] = 10f;
        Assert.False(Reaches(u, ship, Delta), "beladen bleibt das Embargo");
    }

    [Fact]
    public void Sperre_EigeneStationImSektor_AuchBeladenDurch()
    {
        var (u, ship, _) = LockScenario();
        ship.Cargo[new GoodId(1)] = 10f;
        Assert.False(Reaches(u, ship, Delta));
        St(u, 17).Owner = u.PlayerActor;   // eigene Wirtschaftsstation in Delta
        u.TouchAccess();
        Assert.True(Reaches(u, ship, Delta), "eigene Station: Zoll statt Abweisung");
    }

    /// <summary>Gesucht (ab „verwarnt“) bei der Sektorfraktion: kein Durchgangsrecht — die Spielersperre für Verbrecher bleibt.</summary>
    [Fact]
    public void Sperre_Gesucht_KeinDurchgangsrecht()
    {
        var (u, ship, owner) = LockScenario();
        Assert.True(Reaches(u, ship, Delta));
        for (int i = 0; i < 3 && Wanted.LevelOf(u, u.PlayerActor, owner) < 2; i++) Wanted.Report(u, u.PlayerActor, owner, "assault");
        Assert.True(Wanted.LevelOf(u, u.PlayerActor, owner) >= 2);
        u.TouchAccess();
        Assert.False(Reaches(u, ship, Delta));
    }

    [Fact]
    public void Sperre_ImKrieg_Oder_RegelAus_BleibtZu()
    {
        var (u, ship, owner) = LockScenario(r => r.PlayerTransitRight = false);
        Assert.False(Reaches(u, ship, Delta), "Regel aus = alte Sperre");
        var (u2, ship2, owner2) = LockScenario();
        u2.Wars.Add(new War { A = u2.PlayerFaction!.Value, B = owner2, Since = u2.Tick });
        u2.TouchAccess();
        Assert.False(Reaches(u2, ship2, Delta), "im Krieg bleibt alles wie bisher");
        _ = owner;
    }

    // ───────── H3 ─────────

    static (Universe u, Station hq, Ship guard, Ship attacker, List<SimEvent> ev) AlarmScenario(Action<EconomyRules>? tweak = null)
    {
        var u = World(tweak);
        u.Rules.FixedMounts = false; u.Rules.LineOfFire = false; u.Rules.StationGiantGuns = false;   // auf die alten Gefechtswerte kalibriert
        var hq = St(u, 35);   // Sektor-HQ Delta → Spielerbehörde
        hq.Owner = u.PlayerActor;
        var home = St(u, 33);   // Sektor-HQ Beta → zweite Spielerbehörde, Wache dort
        home.Owner = u.PlayerActor;
        var guard = Own(u, "bastion", home);
        guard.Engagement = Engagement.Defend;
        Assert.True(Commands.Give(u, guard, new GuardCommand(home.Id), out var gm, ignoreCapacity: true), gm);
        var m = u.ShipModels["bastion"];
        var union = new ActorId(1);
        var attacker = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Warship, Controller.Ai, union, St(u, 18), 0f);
        u.AddShip(attacker);
        attacker.RecomputeStats(u);
        u.Wars.Add(new War { A = new FactionId(1), B = u.PlayerFaction!.Value, Since = u.Tick });
        attacker.Command = new AssaultCommand(Delta, hq.Id);
        var ev = Capture(u);
        Siege.Start(u, attacker, hq);
        return (u, hq, guard, attacker, ev);
    }

    [Fact]
    public void Behoerde_Belagert_AlarmMitOrt_WacheKommtUndVerteidigt()
    {
        var (u, hq, guard, _, ev) = AlarmScenario();
        var al = Assert.Single(ev.OfType<StationAlarmRaised>(), a => a.Station == hq.Id);
        Assert.Equal(u.PlayerActor, al.Owner);
        Assert.Contains("Delta", al.Message);
        Assert.Equal(1, al.Responders);
        Assert.Same(hq, PlayerStationAlarm.RedirectFor(u, guard));
        var runner = new SimulationRunner();
        bool joined = false;
        for (int i = 0; i < 4000 && !joined; i++)
        {
            runner.Step(u);
            if (!u.Ships.ContainsKey(guard.Id)) break;
            joined = Siege.Of(u, hq.Id) is { } e && e.Of(guard.Id) is { Side: 1 };
        }
        _out.WriteLine($"Wache in {u.Sectors[guard.Sector].Name} nach {u.Tick} Ticks, im Gefecht {joined}");
        Assert.True(joined, "Wachschiff verteidigt die Behörde");
        Assert.Equal(Delta, guard.Sector);
        Assert.IsType<GuardCommand>(guard.Command);   // Befehl bleibt (nach dem Alarm zurück zur Wache)
    }

    [Fact]
    public void Behoerde_UnterHalberHuelle_Notschild()
    {
        var (u, hq, _, attacker, ev) = AlarmScenario();
        var c = hq.Condition ??= new StationCondition();
        c.HullMissing = StationCombat.MaxHull(u, hq) * 0.55f;
        var hit = new HitResult(true, 1f, 0f, 0f, 50f);
        StationCombat.Apply(u, Siege.Of(u, hq.Id), hq, hit, attacker.Owner);
        Assert.Contains(ev, e => e is StationEmergencyShield { Raised: true } es && es.Station == hq.Id);
        Assert.True(EconomicHoldout.ShieldUp(u, hq));
    }

    [Fact]
    public void Behoerde_RegelAus_KeinAlarm_WacheBleibt()
    {
        var (u, hq, guard, _, ev) = AlarmScenario(r => r.PlayerStationAlarm = false);
        Assert.DoesNotContain(ev, e => e is StationAlarmRaised a && a.Station == hq.Id);
        Assert.Null(PlayerStationAlarm.RedirectFor(u, guard));
        new SimulationRunner().Run(u, 600);
        Assert.Equal(Beta, guard.Sector);
    }

    [Fact]
    public void SpeichernLaden_MitSperreUndAlarm_Bitgleich()
    {
        var (u, _, _, _, _) = AlarmScenario();
        new SimulationRunner().Run(u, 50);
        var json = SaveGameJson.Write(u, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        var v = SaveGameJson.Read(json).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(v, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }
}
