using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Polizeijagd (docs/KAMPF.md „Polizeijagd auf den gesuchten Spieler“): Angriff nur mit überlegenem Verband, Zusammenrufen, Beobachten, Rückzug.</summary>
public class PolizeijagdTests
{
    static readonly SectorId Alpha = new(1);
    static readonly FactionId Union = new(1);

    static Universe Standard()
    {
        var u = TestWorlds.Default(null, fuel: false, research: false);
        u.Rules.PoliceHunt = true;
        u.Rules.PlayerRaids = true;
        return u;
    }

    static List<SimEvent> Capture(Universe u) { var l = new List<SimEvent>(); u.Events.Raised += l.Add; return l; }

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

    static Ship Police(Universe u, int i) => SecuritySystem.PoliceOf(u, Union).OrderBy(s => s.Id.Value).Skip(i).First();

    static SectorId Neighbour(Universe u) => u.Gates[u.Sectors[Alpha].Gates.OrderBy(g => g.Value).First()] is var g && u.Gates.TryGetValue(g.Target, out var far) ? far.Sector : default;

    /// <summary>Spieler gesucht in Alpha; eine Streife nahe beim Spieler, eine weitere im Nachbarsektor.</summary>
    static (Universe u, Ship me, Ship near, Ship far, SectorId nb) Scene(float ratio)
    {
        var u = Standard();
        var me = u.Ships[u.PlayerShip];
        var near = Police(u, 0); var far = Police(u, 1);
        Place(u, me, Alpha, new Vec2(0f, 300f));
        u.PlayerSector = Alpha;
        Place(u, near, Alpha, new Vec2(40f, 300f));
        var nb = Neighbour(u);
        Place(u, far, nb, new Vec2(0f, 0f));
        near.DutySector = Alpha; far.DutySector = nb;
        foreach (var other in SecuritySystem.PoliceOf(u, Union).Where(p => p.Id != near.Id && p.Id != far.Id).ToList()) { Place(u, other, nb, new Vec2(900f, 900f)); other.DutySector = nb; }
        Wanted.Report(u, u.PlayerActor, Union, "assault");
        Assert.True(Wanted.LevelOf(u, u.PlayerActor, Union) >= 3);
        u.PlayerWallet.Credits = 50_000f;
        // Verhältnis so wählen, dass eine Streife allein nicht reicht, zwei zusammen schon
        float sp = CombatRules.Strength(near), sm = PoliceHunt.PlayerSide(u, me);
        u.Rules.PoliceHuntStrengthRatio = ratio * sp / sm;
        return (u, me, near, far, nb);
    }

    [Fact]
    public void Schalter_CodeAus_StandardweltAn_RuecknahmeAus()
    {
        Assert.False(new EconomyRules().PoliceHunt);
        Assert.Equal(0, new EconomyRules().FleeHoldTicks);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.PoliceHunt);
        Assert.True(def.Rules.FleeHoldTicks > 0);
        SchutzKonvoiTests.RevertSchutz(def);
        Assert.False(def.Rules.PoliceHunt);
        Assert.Equal(0, def.Rules.FleeHoldTicks);
        Assert.False(TestWorlds.Def().Rules!.PoliceHunt && Environment.GetEnvironmentVariable("SPACESIM_HUNT") != "on");
    }

    [Fact]
    public void Ueberlegene_Streife_greift_den_gesuchten_Spieler_an()
    {
        var (u, me, near, _, _) = Scene(0.5f);   // eine Streife reicht
        var ev = Capture(u);
        var sec = new SecuritySystem();
        u.Tick++; sec.Step(u, 1);
        Assert.Contains(ev, e => e is EncounterWarning { Kind: EncounterKind.Intercept });
        for (int i = 0; i < u.Rules.EncounterWarningTicks + 2; i++) { u.Tick++; sec.Step(u, 1); }
        var fight = u.Fights.Of(me.Id);
        Assert.NotNull(fight);
        Assert.Equal(EncounterCause.Arrest, fight!.Cause);
        Assert.Contains(fight.Participants, p => p.Ship == near.Id && p.Side == 0);
    }

    [Fact]
    public void Zu_schwache_Streife_ruft_Verstaerkung_und_greift_erst_im_Verband_an()
    {
        var (u, me, near, far, nb) = Scene(1.5f);   // zwei Streifen nötig
        var ev = Capture(u);
        var sec = new SecuritySystem();
        u.Tick++; sec.Step(u, 1);
        Assert.DoesNotContain(ev, e => e is EncounterWarning);
        Assert.Contains(ev, e => e is PoliceMustered { Ships: 1 });
        var go = Assert.IsType<GoToCommand>(far.Command);
        Assert.Equal(Alpha, go.Sector);
        for (int i = 0; i < 3; i++) { u.Tick++; sec.Step(u, 1); }
        Assert.IsType<GoToCommand>(far.Command);   // die Streifenzuweisung ruft sie nicht zurück
        Assert.True(PoliceHunt.Holding(u, far));
        Assert.False(u.Fights.IsEngaged(me.Id));
        // die Streife aus dem Nachbarsektor trifft ein (der Befehl ist Teil der Wartestellung: die Streifenzuweisung schickt sie nicht zurück)
        Place(u, far, Alpha, new Vec2(-40f, 300f));
        far.Command = null;
        Assert.True(PoliceHunt.Holding(u, far) || far.DutySector == Alpha);
        for (int i = 0; i < 5; i++) { u.Tick++; sec.Step(u, 1); }
        Assert.Contains(ev, e => e is EncounterWarning { Kind: EncounterKind.Intercept });
        for (int i = 0; i < u.Rules.EncounterWarningTicks + 2; i++) { u.Tick++; sec.Step(u, 1); }
        var fight = u.Fights.Of(me.Id);
        Assert.NotNull(fight);
        Assert.Contains(fight!.Participants, p => p.Ship == near.Id);
        Assert.Contains(fight.Participants, p => p.Ship == far.Id);
    }

    [Fact]
    public void Zu_schwache_Polizei_beobachtet_nur()
    {
        var (u, me, near, far, _) = Scene(1f);
        u.Rules.PoliceHuntStrengthRatio = 1000f;
        var ev = Capture(u);
        var sec = new SecuritySystem();
        for (int i = 0; i < 120; i++) { u.Tick++; sec.Step(u, 1); }
        Assert.Empty(ev.OfType<EncounterWarning>());
        Assert.Empty(ev.OfType<PoliceMustered>());
        Assert.False(u.Fights.IsEngaged(me.Id));
        Assert.False(u.Fights.IsEngaged(near.Id));
        Assert.True(far.Command is not GoToCommand);
    }

    [Fact]
    public void Ohne_Schalter_alte_Festnahme_ohne_Staerkevergleich()
    {
        var (u, me, _, _, _) = Scene(1f);
        u.Rules.PoliceHuntStrengthRatio = 1000f;
        u.Rules.PoliceHunt = false;
        var ev = Capture(u);
        var sec = new SecuritySystem();
        u.Tick++; sec.Step(u, 1);
        Assert.Contains(ev, e => e is EncounterWarning { Kind: EncounterKind.Intercept });
    }

    [Fact]
    public void Unterlegene_Polizei_zieht_sich_im_Gefecht_zurueck()
    {
        var (u, me, near, _, _) = Scene(0.5f);
        var e = Engage.StartArrest(u, new List<Ship> { near }, me, u.Sectors[Alpha]);
        var pp = e.Of(near.Id)!;
        u.Rules.PoliceHuntRetreatRatio = 0f;
        var tactic = new PoliceTactic();
        Assert.NotEqual(CombatMove.Flee, tactic.Decide(u, e, pp, near).Move);
        u.Rules.PoliceHuntRetreatRatio = 100f;   // unterlegen gegenüber dem Hundertfachen
        Assert.Equal(CombatMove.Flee, tactic.Decide(u, e, pp, near).Move);
        u.Rules.PoliceHunt = false;
        Assert.NotEqual(CombatMove.Flee, tactic.Decide(u, e, pp, near).Move);
    }
}
