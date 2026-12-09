using SpaceSim.Core.Comms;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Verbandsrunde (Handytest): Begleiter schwenken nicht starr mit dem Spieler (<see cref="FormationFollow"/>), Mehrfachauswahl und Verband aus der Auswahl
/// (<see cref="FleetSelection"/>), Funk mit eigenen Schiffen („Befehl geben“, „Wechseln“).
/// </summary>
public class VerbandTests
{
    static Universe Standard() => TestWorlds.Default(null, fuel: false, research: false);

    static Ship Spawn(Universe u, string model = "pip")
    {
        var s = DebugSpawn.SpawnShip(u, model, out var msg);
        Assert.True(s is not null, msg);
        return s!;
    }

    [Fact]
    public void Formation_SchnelleWende_KeinSprung_KeinDurchfliegen()
    {
        // Spieler steht bei (0,0), blickt nach −Y; drei Begleiter im Keil. Dann dreht er schlagartig um 180°.
        var leader = new Vec2(0, 0);
        float gap = 10f, keep = FormationFollow.KeepOut(gap), dt = 1f / 60f;
        var heading = new Vec2(0, -1);
        var states = new FollowerState[3];
        for (int i = 0; i < 3; i++) states[i] = FormationFollow.Step(default, Squadrons.Offset(Formation.Wedge, i + 1, heading, gap), heading, dt, leader, keep);
        var form = heading;
        var player = new Vec2(0, 1);   // 180° gewendet
        float maxStep = 0f, minDist = float.MaxValue, maxPair = float.MaxValue;
        for (int f = 0; f < 600; f++)
        {
            form = FormationFollow.StepHeading(form, player, dt);
            var placed = new List<Vec2>();
            for (int i = 0; i < 3; i++)
            {
                var slot = leader + Squadrons.Offset(Formation.Wedge, i + 1, form, gap);
                var next = FormationFollow.Step(states[i], slot, form, dt, leader, keep, placed);
                maxStep = MathF.Max(maxStep, Vec2.Distance(next.Pos, states[i].Pos));
                minDist = MathF.Min(minDist, Vec2.Distance(next.Pos, leader));
                foreach (var p in placed) maxPair = MathF.Min(maxPair, Vec2.Distance(next.Pos, p));
                states[i] = next;
                placed.Add(next.Pos);
            }
        }
        Assert.True(maxStep <= FormationFollow.MaxSpeed * dt + 1e-3f, $"größter Schritt {maxStep}");
        Assert.True(minDist >= keep - 1e-3f, $"kleinster Abstand zum Spieler {minDist}");
        Assert.True(maxPair >= keep * 0.8f - 0.05f, $"kleinster Abstand untereinander {maxPair}");
        // nach 10 s stehen alle an ihren gedrehten Plätzen
        for (int i = 0; i < 3; i++)
            Assert.True(Vec2.Distance(states[i].Pos, leader + Squadrons.Offset(Formation.Wedge, i + 1, player, gap)) < 1.5f, $"Begleiter {i} nicht am Platz");
    }

    [Fact]
    public void Formation_Bezug_DrehtLangsam()
    {
        var h = FormationFollow.StepHeading(new Vec2(0, -1), new Vec2(0, 1), 0.1f);
        float ang = MathF.Acos(Math.Clamp(h.Dot(new Vec2(0, -1)), -1f, 1f));
        Assert.InRange(ang, FormationFollow.SlotTurnRate * 0.1f - 1e-3f, FormationFollow.SlotTurnRate * 0.1f + 1e-3f);
        var far = FormationFollow.Step(new FollowerState { Init = true, Pos = new Vec2(0, 0) }, new Vec2(500, 0), new Vec2(0, -1), 0.016f, new Vec2(-100, 0), 5f);
        Assert.Equal(new Vec2(500, 0), far.Pos);   // Sprung/Neuaufbau: sofort am Platz
    }

    [Fact]
    public void Auswahl_VerbandBilden_GanzerVerbandBefehl_UndAufloesen()
    {
        var u = Standard();
        var a = Spawn(u); var b = Spawn(u); var c = Spawn(u);
        var sel = FleetSelection.Ships(u, new[] { c.Id, a.Id, b.Id, a.Id });
        Assert.Equal(new[] { a.Id, b.Id, c.Id }, sel.Select(s => s.Id));
        var sq = FleetSelection.Form(u, b, sel, Formation.Box, out var msg);
        Assert.True(sq is not null, msg);
        Assert.Equal(b.Id, sq!.Leader);
        Assert.Equal(Formation.Box, sq.Formation);
        Assert.Equal(3, sq.Members.Count);
        // ein Befehl für den ganzen Verband
        var r = FleetSelection.Give(u, sel, _ => new HoldCommand());
        Assert.Equal(1, r.Given);
        Assert.IsType<HoldCommand>(b.Command);
        Assert.IsType<FollowCommand>(a.Command);
        // Mitglied ohne gewählten Anführer: folgt weiter, mit Grund
        var r2 = FleetSelection.Give(u, new[] { a }, _ => new ReturnCommand());
        Assert.Equal(0, r2.Given);
        Assert.Contains("Anführer wählen", r2.Message);
        // Entfernen, dann auflösen
        Assert.Equal(1, FleetSelection.Remove(u, new[] { a }, out _));
        Assert.Equal(default, a.Squadron);
        Assert.True(Squadrons.Disband(u, sq, out _));
    }

    [Fact]
    public void Auswahl_OhneVerband_JedesSchiffEinzeln_Kapazitaet()
    {
        var u = Standard();
        var ships = Enumerable.Range(0, 8).Select(_ => Spawn(u)).ToList();
        var (cap, _) = Commands.Capacity(u, u.PlayerActor);
        int before = Commands.Commanded(u, u.PlayerActor);
        var r = FleetSelection.Give(u, ships, _ => new HoldCommand());
        Assert.Equal(Math.Min(ships.Count, cap - before), r.Given);
        Assert.True(Commands.Commanded(u, u.PlayerActor) <= cap);
        if (r.Given < ships.Count) Assert.Contains("Befehlskapazität", r.Message);
        // Auswahl mit ungültigen Zielen: nichts passiert
        var none = FleetSelection.Give(u, ships.Take(1).ToList(), _ => null);
        Assert.Equal(0, none.Given);
    }

    [Fact]
    public void Auswahl_Bilden_Verweigert_MitGrund()
    {
        var u = Standard();
        var a = Spawn(u);
        Assert.NotNull(FleetSelection.FormIssue(u, a, new[] { a }));
        var me = u.Ships[u.PlayerShip];
        Assert.Contains("aktive", FleetSelection.FormIssue(u, a, new[] { a, me })!);
        Assert.Null(FleetSelection.FormIssue(u, me, new[] { a, me }));
    }

    [Fact]
    public void Funk_EigenesSchiff_BefehlUndWechsel_AuchAusAnderemSektor()
    {
        var u = Standard();
        var other = Spawn(u);
        var t = HailTarget.OfShip(other.Id);
        var v = Hail.View(u, t);
        Assert.Contains(v.Topics, x => x.Key == "command" && x.Possible);
        Assert.Contains(v.Topics, x => x.Key == "switch" && x.Possible);
        ulong h0 = SpaceSim.Core.Diagnostics.UniverseHash.Compute(u);
        var rc = Hail.Execute(u, t, "command");
        Assert.True(rc.Success && rc.OpenCommands);
        var rs = Hail.Execute(u, t, "switch");
        Assert.True(rs.Success && rs.SwitchShip);
        Assert.Equal(h0, SpaceSim.Core.Diagnostics.UniverseHash.Compute(u));   // Funk ändert nichts — den Wechsel führt die Ansicht aus
        Assert.True(PlayerFleet.SwitchRemote(u, other.Id, out var m), m);
        Assert.Equal(other.Id, u.PlayerShip);
        // eigenes Schiff in anderem Sektor: Flottenfunk erreicht es
        var far = u.Ships.Values.First(s => s.IsPlayer && s.Id != u.PlayerShip);
        var otherSector = u.Sectors.Keys.First(k => k != far.Sector);
        if (far.Transit is not null) u.FinishTransit(far);
        u.MoveShip(far, otherSector);
        Assert.Contains(Hail.View(u, HailTarget.OfShip(far.Id)).Topics, x => x.Key == "switch");
    }
}
