using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Intel;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Sprungsektoren ohne Tore (docs/ERKUNDUNG.md „Sprungsektoren ohne Tore“, Regel <c>jumpMapNeighbours</c>): „Leere“ in der Standardwelt hat kein Tor,
/// ist per Sprungantrieb über die Kartennachbarn erreichbar, zerteilt die Karte nicht, bleibt frei von NPC-Betrieb; Prüfregel für jede Weltquelle.
/// </summary>
public class SprungsektorTests
{
    static readonly SectorId Beta = new(2), Gamma = new(3), Aurelia = new(8), Kalypso = new(10), Leere = new(12);

    static WorldDef Def(Action<WorldDef>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def);
        return def;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_AusLaesstLeereWeg()
    {
        Assert.False(new EconomyRules().JumpMapNeighbours);
        var on = WorldBuilder.Build(Def());
        Assert.True(on.Rules.JumpMapNeighbours);
        Assert.Equal(12, on.Sectors.Count);
        Assert.Empty(on.Sectors[Leere].Gates);
        Assert.True(JumpOnlySectors.Is(on, Leere));
        var off = WorldBuilder.Build(Def(d => d.Rules!.JumpMapNeighbours = false));
        Assert.Equal(11, off.Sectors.Count);
        Assert.False(off.Sectors.ContainsKey(Leere));
    }

    [Fact]
    public void Aus_GleicherHashWieWeltOhneLeere()
    {
        var a = WorldBuilder.Build(Def(d => d.Rules!.JumpMapNeighbours = false));
        var b = WorldBuilder.Build(Def(d => { d.Rules!.JumpMapNeighbours = false; d.Sectors.RemoveAll(s => s.Id == 12); }));
        new SimulationRunner().Run(a, 1500); new SimulationRunner().Run(b, 1500);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    [Fact]
    public void Leere_NurPerSprung_KarteZerfaelltNicht()
    {
        var u = WorldBuilder.Build(Def());
        Assert.Null(u.FindRoute(Beta, Leere));
        Assert.Equal(1, JumpDrive.Hops(u, Gamma, Leere));
        Assert.Equal(1, JumpDrive.Hops(u, Aurelia, Leere));
        Assert.Equal(1, JumpDrive.Hops(u, Kalypso, Leere));
        Assert.Equal(2, JumpDrive.Hops(u, Beta, Leere));
        Assert.Equal(1, JumpDrive.Hops(u, Leere, Gamma));
        // zwischen zwei Sektoren mit Toren bleibt es beim Tor-Netz (Beta–Gamma sind Nachbarn per Tor, Alpha–Vesta nicht)
        Assert.Equal(2, JumpDrive.Hops(u, new SectorId(1), new SectorId(6)));
        Assert.False(MapParts.Of(u).IsSplit);
        Assert.False(MapConnectivity.Physical(u).IsSplit);
        Assert.False(MapConnectivity.Economy(u).IsSplit);
        Assert.Null(JumpOnlySectors.Validate(u));
    }

    [Fact]
    public void Pruefregel_TorloserSektorOhneNachbarnMitToren_Wirft()
    {
        var ex = Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(Def(d => d.Sectors.First(s => s.Id == 12).Map = new[] { 5f, 5f })));
        Assert.Contains("Leere", ex.Message);
        var ex2 = Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(Def(d => d.Sectors.First(s => s.Id == 12).Map = new[] { 2f, 1f })));
        Assert.Contains("Kartenplatz", ex2.Message);
    }

    static (Universe u, Ship me) Jumper()
    {
        var u = TestWorlds.Default(fuel: false, research: false, startOption: "trader");
        Assert.True(u.Rules.JumpMapNeighbours);
        var me = u.Ships[u.PlayerShip];
        me.Fit[me.Slots.FindIndex(s => s.Type == "utility")] = "jump_drive_s";
        me.RecomputeStats(u);
        if (me.Transit is not null) u.FinishTransit(me);
        me.Order = null; me.DockedAt = default;
        if (me.Sector != Gamma) u.MoveShip(me, Gamma);
        me.Position = Free(u, Gamma);
        u.PlayerSector = Gamma;
        return (u, me);
    }

    static Vec2 Free(Universe u, SectorId sector)
    {
        for (int r = 100; r < 3000; r += 40)
            for (int k = 0; k < 16; k++)
            {
                var p = Vec2.FromAngle(k * MathF.PI / 8f) * r;
                if (JumpDrive.ShadowAt(u, sector, p) is null) return p;
            }
        throw new InvalidOperationException();
    }

    static void Tick(Universe u, int n)
    {
        var sys = new JumpCloakSystem();
        for (int i = 0; i < n; i++) { sys.Step(u, 1); u.Tick++; }
    }

    [Fact]
    public void Spieler_SpringtHinUndZurueck_AnkunftAufDerSeiteDerHerkunft()
    {
        var (u, me) = Jumper();
        Assert.Contains(JumpDrive.Targets(u, me), t => t.Sector == Leere && t.Hops == 1);
        Assert.Null(JumpDrive.Start(u, me, Leere));
        Tick(u, (int)me.Stats.JumpChargeTicks + 2);
        Assert.Equal(Leere, me.Sector);
        // Gamma liegt auf der Karte nordwestlich von Leere ([2,0] gegenüber [3,1]): Ankunft auf dieser Seite
        Assert.True(me.Position.X < 0f && me.Position.Y < 0f, $"Ankunft {me.Position}");
        me.JumpCooldownUntil = u.Tick;
        Assert.Null(JumpDrive.Start(u, me, Kalypso));
        Tick(u, (int)me.Stats.JumpChargeTicks + 2);
        Assert.Equal(Kalypso, me.Sector);
    }

    [Fact]
    public void Erkundung_NachbarsektorZeigtLeere()
    {
        var u = WorldBuilder.BuildDefault(startOption: "trader");
        Assert.NotNull(u.Player.Intel);
        Assert.False(Knowledge.KnowsSector(u, Leere));
        Knowledge.Visit(u, Gamma);
        Assert.True(Knowledge.KnowsSector(u, Leere));
        Assert.Equal(SectorKnowledge.Seen, Knowledge.SectorState(u, Leere));
    }

    [Fact]
    public void Langlauf_KeinNpcBetriebInLeere_SpeichernBitgleich()
    {
        var u = WorldBuilder.BuildDefault();
        var runner = new SimulationRunner();
        runner.Run(u, 8000);
        Assert.Empty(u.Sectors[Leere].Stations);
        Assert.DoesNotContain(u.Ships.Values, s => !s.IsPlayer && (s.Sector == Leere || s.Transit?.ToSector == Leere));
        Assert.False(MapParts.Of(u).IsSplit);
        var copy = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(copy, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
    }
}
