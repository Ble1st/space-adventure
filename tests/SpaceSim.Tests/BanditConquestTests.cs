using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Banditen-Eroberung (docs/BANDITEN.md „Eroberung“): Ziele, Eroberungszug, Kapitulation, Rückeroberung, Behörde, Spieler, Kriegskasse.</summary>
public class BanditConquestTests
{
    static readonly ActorId Bandit = new(4);
    static readonly SectorId Alpha = new(1), Delta = new(4), Nebelmark = new(9), Kalypso = new(10), Abgrund = new(11);

    static Universe World(int level, ulong seed = 1)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        BanditSurge.ApplyLevel(def.Rules!, level);
        return WorldBuilder.Build(def, seed);
    }

    /// <summary>Schwere Bandenflotte am Sitz (Testaufbau).</summary>
    static List<Ship> Fleet(Universe u, int n, string model = "bastion")
    {
        var seat = Bandits.Seat(u, Bandit)!;
        var m = u.ShipModels[model];
        var cls = u.ShipClasses[m.ClassKey];
        var l = new List<Ship>();
        for (int i = 0; i < n; i++)
        {
            var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, cls.Slots, m.Fit, ShipRole.Warship, Controller.Ai, Bandit, seat, 0f);
            s.HomeBase = seat.Id;
            s.DutySector = seat.Sector;
            u.AddShip(s);
            l.Add(s);
        }
        return l;
    }

    [Fact]
    public void Stufen_CodeAus_Stufe1Und2An()
    {
        Assert.False(new EconomyRules().BanditConquest);
        var r0 = new EconomyRules(); BanditSurge.ApplyLevel(r0, 2); BanditSurge.ApplyLevel(r0, 0);
        Assert.False(r0.BanditConquest);
        var r1 = new EconomyRules(); BanditSurge.ApplyLevel(r1, 1);
        var r2 = new EconomyRules(); BanditSurge.ApplyLevel(r2, 2);
        Assert.True(r1.BanditConquest && r2.BanditConquest);
        Assert.True(r2.BanditConquestAfterTicks < r1.BanditConquestAfterTicks);
        Assert.True(r2.BanditConquestJumps > r1.BanditConquestJumps);
        Assert.True(r2.BanditConquestMaxWeight > r1.BanditConquestMaxWeight);
        Assert.False(r1.BanditConquestLastSector || r2.BanditConquestLastSector);
        var u = World(0);
        Assert.False(BanditConquest.Active(u));
        Assert.False(BanditConquest.Saving(u, u.Actors[Bandit]));
        Assert.Equal(u.Rules.BanditWarships, BanditConquest.WantedWarships(u, u.Actors[Bandit]));
    }

    [Fact]
    public void Ziele_Regeln()
    {
        var u = World(2);
        var a = u.Actors[Bandit];
        Assert.Contains("herrenlos", BanditConquest.TargetIssue(u, a, u.Sectors[Nebelmark]));
        Assert.Equal("Bandensektor", BanditConquest.TargetIssue(u, a, u.Sectors[Abgrund]));
        Assert.Equal("Hauptquartier", BanditConquest.TargetIssue(u, a, u.Sectors[Alpha]));
        Assert.Null(BanditConquest.TargetIssue(u, a, u.Sectors[Delta]));
        // letzter Sektor: nimmt man der Gilde alle anderen Sektoren, ist Delta kein Ziel mehr
        var guild = u.Sectors[Delta].Owner;
        foreach (var s in u.Sectors.Values.Where(s => s.Owner == guild && s.Id != Delta)) s.Owner = default;
        Assert.Equal("letzter Sektor des Besitzers", BanditConquest.TargetIssue(u, a, u.Sectors[Delta]));
        u.Rules.BanditConquestLastSector = true;
        Assert.Null(BanditConquest.TargetIssue(u, a, u.Sectors[Delta]));
        // Sperre nach einem Zug
        BanditSurgeState.Of(u).ConquestBlocked[Delta.Value] = u.Tick + 100;
        Assert.Contains("gesperrt", BanditConquest.TargetIssue(u, a, u.Sectors[Delta]));
        // nie Sprungsektoren
        var jump = u.Sectors.Values.FirstOrDefault(s => JumpOnlySectors.Is(u, s));
        if (jump is not null) { jump.Owner = guild; Assert.Equal("Sprungsektor", BanditConquest.TargetIssue(u, a, jump)); }
    }

    [Fact]
    public void Eroberungszug_SchwereFlotte_NimmtSektor_StationenKapitulieren()
    {
        var u = World(2);
        u.Tick = 20000;
        Fleet(u, 6);
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        Assert.True(BanditConquest.TryStart(u, u.Actors[Bandit]));
        var started = Assert.Single(ev.OfType<BanditConquestStarted>());
        var target = u.Sectors[started.Sector];
        var victim = started.Faction;
        Assert.Contains("Eroberungszug gegen", BanditSurge.Line(u, Bandit));
        // Abklingzeit: kein zweiter Zug
        Assert.False(BanditConquest.TryStart(u, u.Actors[Bandit]));
        new SimulationRunner().Run(u, 20000);
        var won = ev.OfType<BanditSectorConquered>().FirstOrDefault(e => e.Sector == target.Id);
        Assert.NotNull(won);
        Assert.True(won!.Taken);
        Assert.True(won.Stations > 0);
        // die Behörden sind gefallen (zerstört), die Wirtschaftsstationen kapitulierten vor der Bande
        Assert.Contains(ev.OfType<StationFell>(), e => e.Sector == target.Id && e.How == "destroyed" && e.Attacker == Bandit);
        Assert.Equal(won.Stations, ev.OfType<StationFell>().Count(e => e.Sector == target.Id && e.How == "capitulated" && e.Attacker == Bandit));
        // erobert: entweder noch gehalten oder schon zurückerobert (Strafschiffe des Reichs)
        bool held = Bandits.HoldsSector(u, target);
        if (held) Assert.Contains(target.Name, BanditConquest.Line(u, Bandit));
        else Assert.Contains(ev.OfType<BanditSectorRetaken>(), e => e.Sector == target.Id);
        Assert.Contains(ev.OfType<BanditCounterStrike>(), e => e.Faction == victim);   // das Reich schlägt zurück
    }

    [Fact]
    public void Eroberung_Rueckeroberung_StationenKapitulierenVorDemFrueherenBesitzer_BehoerdeNeu()
    {
        var u = World(2);
        var a = u.Actors[Bandit];
        var sec = u.Sectors[Delta];
        var guild = sec.Owner;
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditConquest.Conquer(u, a, sec);
        Assert.Equal(Bandit.Value, sec.Owner.Value);
        Assert.Contains("an Banden verloren", BanditConquest.LostLine(u, guild));
        Assert.True(BanditConquest.HeldFrom(u, guild));
        var captured = u.StationsById().Where(st => BanditConquest.IsCaptured(u, st)).ToList();
        Assert.NotEmpty(captured);
        Assert.All(captured, st => Assert.Equal(Bandit, st.Owner));
        // gleich nach der Übergabe: Kapitulationssperre (Ausgleich) — danach Rückeroberung möglich
        Assert.Null(Capitulation.TakerFor(u, captured[0], u.PlayerActor));
        u.Tick += u.Rules.CapitulationCooldownTicks + 1;
        // Rückeroberung: der Spieler und die frühere Fraktion dürfen, eine dritte Fraktion nicht
        var other = u.NpcFactionIds().First(f => f != guild && !Bandits.IsEstablished(u, f));
        Assert.Equal(u.PlayerActor, Capitulation.TakerFor(u, captured[0], u.PlayerActor));
        Assert.Equal((ActorId)guild, Capitulation.TakerFor(u, captured[0], (ActorId)guild));
        Assert.Null(Capitulation.TakerFor(u, captured[0], (ActorId)other));
        // Kein Verbrechen, wenn der Spieler eine Bandenstation zurückholt
        int crimes = ev.OfType<CrimeReported>().Count();
        Capitulation.Capitulate(u, captured[0], u.PlayerActor, u.PlayerActor);
        Assert.Equal(crimes, ev.OfType<CrimeReported>().Count());
        // die Gilde holt den Rest zurück, die Bandenbauten fallen → der Sektor kippt zurück, eine Behörde entsteht
        foreach (var st in captured.Skip(1)) Capitulation.Capitulate(u, st, (ActorId)guild, (ActorId)guild);
        foreach (var st in u.StationsById().Where(x => x.Sector == Delta && x.Owner == Bandit).ToList()) Departures.RemoveStation(u, st, DepartureReason.Destroyed, "siege");
        u.Actors[guild].Treasury.Credits += 500000f;
        SectorControl.Update(u, sec);
        BanditConquest.Housekeeping(u);
        Assert.Equal(guild, sec.Owner);
        var back = Assert.Single(ev.OfType<BanditSectorRetaken>());
        Assert.Equal(guild, back.NewOwner);
        Assert.Contains(ev.OfType<TreasuryUpkeep>(), t => t.Purpose == "conquest_rebuild");
        Assert.Contains(u.StationsById(), st => st.Sector == Delta && u.FactionOf(st) == guild && StationProtection.KindOf(u, st) == GovernmentKind.SectorHq);
        Assert.Empty(BanditSurgeState.Of(u).Captured);
        // derselbe Sektor ist eine Weile kein Ziel (kein Hin-und-her)
        Assert.Contains("gesperrt", BanditConquest.TargetIssue(u, a, sec));
    }

    [Fact]
    public void Spielersektor_KannErobertUndZurueckgeholtWerden()
    {
        var u = World(2);
        var a = u.Actors[Bandit];
        var me = u.PlayerFaction!.Value;
        // Testaufbau: der Spieler hält Delta und Kalypso (Stationen dort gehören ihm)
        foreach (var sid in new[] { Delta, Kalypso })
        {
            var sec = u.Sectors[sid];
            foreach (var st in u.StationsById().Where(x => x.Sector == sid && StationProtection.KindOf(u, x) == GovernmentKind.None && !x.IsBuildSite).ToList())
                StationOwnership.Transfer(u, st, u.PlayerActor, "test");
            sec.Owner = me;
        }
        Assert.Null(BanditConquest.TargetIssue(u, a, u.Sectors[Delta]));
        u.Rules.BanditConquestPlayer = false;
        Assert.Equal("Spielersektor", BanditConquest.TargetIssue(u, a, u.Sectors[Delta]));
        u.Rules.BanditConquestPlayer = true;
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditConquest.Conquer(u, a, u.Sectors[Delta]);
        var c = Assert.Single(ev.OfType<BanditSectorConquered>());
        Assert.Equal(me, c.Faction);
        Assert.True(c.Stations > 0);
        var captured = u.StationsById().First(st => BanditConquest.IsCaptured(u, st));
        u.Tick += u.Rules.CapitulationCooldownTicks + 1;
        Assert.Equal(u.PlayerActor, Capitulation.TakerFor(u, captured, u.PlayerActor));
    }

    [Fact]
    public void Gescheitert_OhneSchiffe_Sperre_UndAbklingzeit()
    {
        var u = World(2);
        u.Tick = 20000;
        var ships = Fleet(u, 6);
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        Assert.True(BanditConquest.TryStart(u, u.Actors[Bandit]));
        var st = Assert.Single(ev.OfType<BanditConquestStarted>());
        foreach (var s in u.Ships.Values.Where(s => s.Owner == Bandit && Wars.IsWarship(s)).ToList()) u.RemoveShip(s.Id, "test");
        BanditSurge.Step(u, 50);
        var fail = Assert.Single(ev.OfType<BanditConquestFailed>());
        Assert.Equal(st.Sector, fail.Sector);
        Assert.Contains("gesperrt", BanditConquest.TargetIssue(u, u.Actors[Bandit], u.Sectors[st.Sector]));
        Fleet(u, 6);
        Assert.False(BanditConquest.TryStart(u, u.Actors[Bandit]));   // Abklingzeit der Bande
    }

    [Fact]
    public void Kriegskasse_SchweresModell_UndZuSchwacheFlotteZiehtNichtLos()
    {
        var u = World(2);
        u.Tick = 20000;
        var a = u.Actors[Bandit];
        // zwei leichte Schiffe reichen nicht (Stärke < Faktor × Verteidigung): kein Zug, die Bande spart
        Assert.False(BanditConquest.TryStart(u, a));
        Assert.True(BanditConquest.Saving(u, a));
        Assert.Equal(u.Rules.BanditSurgeHeavyModel, BanditSurge.WarshipModel(u, a));
        Assert.True(BanditConquest.WantedWarships(u, a) >= u.Rules.BanditConquestFleet);
        // Raubzug wartet, solange gespart wird
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        BanditSurge.Step(u, 50);
        Assert.Empty(ev.OfType<BanditCampaignStarted>());
        // nach der Sparzeit darf wieder ein Raubzug
        u.Tick += u.Rules.BanditConquestSaveTicks;
        Assert.False(BanditConquest.Saving(u, a));
    }

    [Fact]
    public void SpeichernLaden_MitteImZug_Bitgleich()
    {
        var u = World(2, 3);
        u.Tick = 20000;
        Fleet(u, 6);
        Assert.True(BanditConquest.TryStart(u, u.Actors[Bandit]));
        new SimulationRunner().Run(u, 600);
        BanditSurgeState.Of(u).Captured[12345] = 2;   // auch übernommene Stationen werden gespeichert
        BanditSurgeState.Of(u).Conquered[777] = new ConqueredSector { Faction = 2, Bandit = 4, Since = 5 };
        var (copy, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        var c = copy.BanditSurge!.Campaigns[Bandit.Value];
        Assert.NotEqual(0, c.Sector);
        new SimulationRunner().Run(u, 1000);
        new SimulationRunner().Run(copy, 1000);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
    }
}
