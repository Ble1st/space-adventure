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

/// <summary>Welle Q: Nachbesserungen nach den Spieltests 57–62 (Händlerzuschuss für Firmen, Strafexpedition, Ausbaukosten, Vertrag, Koalitionszähler, Behördenhinweis).</summary>
public class WelleQTests
{
    /// <summary>Welle Q zurücknehmen (erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleQ(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.TraderGrantFirms = false; r.BanditPunitiveStations = false; r.StationUpgradeCostsQ = new List<float>();
        r.TreatyCoalitionGraceTicks = 0; r.TreatyMaxSectorsQ = 0; r.CoalitionGrowthTheirWars = false; r.AnnexAuthorityAlways = false;
        r.EconomyInfluenceKeepsOwned = false;
    }

    static readonly FactionId Union = new(1), Guild = new(2), Montan = new(3);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.InfluenceFullStations = 0;
        TuermeRaketenPolizeiTests.RevertTuermeRaketenPolizei(def);   // gesetzlose Ziele: ältere Wellen prüfen die alte Fahndungsregel
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        return u;
    }

    static FactionId Me(Universe u) => u.PlayerFaction!.Value;

    static List<SimEvent> Capture(Universe u)
    {
        var list = new List<SimEvent>();
        u.Events.Raised += list.Add;
        return list;
    }

    static Universe Roundtrip(Universe u) => SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;

    static Ship Make(Universe u, string model, ActorId owner, ShipRole role, Controller ctl, SectorId sector, Vec2 pos)
    {
        var m = u.ShipModels[model];
        var yard = u.StationsById().First(s => !s.IsBuildSite);
        var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, role, ctl, owner, yard, 0f);
        u.AddShip(s);
        if (s.Sector != sector) u.MoveShip(s, sector);
        s.Position = pos;
        s.DockedAt = default;
        return s;
    }

    static void GivePlayer(Universe u, int n)
    {
        var me = Me(u);
        foreach (var sec in u.Sectors.Values.Where(s => !SpaceSim.Core.Simulation.JumpOnlySectors.Is(u, s)).OrderBy(s => s.Owner.Value == 0 ? 0 : 1).ThenBy(s => s.Id.Value))   // Sprungsektoren (Leere) bleiben aus dem Spiel
        {
            if (n <= 0) break;
            if (sec.Owner == me || (sec.Owner.Value != 0 && Bandits.IsEstablished(u, sec.Owner))) continue;
            sec.Owner = me; n--;
        }
    }

    static void Friendly(Universe u, FactionId f, float rel)
    {
        Relations.Set(u, (ActorId)f, u.PlayerActor, rel);
        Relations.Set(u, u.PlayerActor, (ActorId)f, rel);
    }

    static void Fleet(Universe u, int n)
    {
        var home = u.Sectors.Values.First(s => s.Owner == Montan);
        for (int i = 0; i < n; i++) Make(u, "bastion", u.PlayerActor, ShipRole.Player, Controller.Player, home.Id, new Vec2(400 + i * 10, 400));
    }

    // ───────── Schalter ─────────

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.TraderGrantFirms || c.BanditPunitiveStations || c.CoalitionGrowthTheirWars || c.AnnexAuthorityAlways);
        Assert.Empty(c.StationUpgradeCostsQ); Assert.Equal(0, c.TreatyCoalitionGraceTicks); Assert.Equal(0, c.TreatyMaxSectorsQ);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.TraderGrantFirms && r.BanditPunitiveStations && r.CoalitionGrowthTheirWars && r.AnnexAuthorityAlways);
        Assert.Equal(3, r.StationUpgradeCostsQ.Count); Assert.True(r.TreatyCoalitionGraceTicks > 0); Assert.Equal(5, r.TreatyMaxSectorsQ);
        RevertWelleQ(def);
        Assert.False(r.TraderGrantFirms || r.BanditPunitiveStations || r.CoalitionGrowthTheirWars || r.AnnexAuthorityAlways);
        Assert.Empty(r.StationUpgradeCostsQ);
    }

    /// <summary>Ohne Spieler ändert Welle Q nichts: kein Zustand, und die Standardwelt rechnet mit und ohne die Regeln bitgleich.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleQ_Bitgleich()
    {
        var on = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var off = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleQ(off);
        var a = WorldBuilder.Build(on); var b = WorldBuilder.Build(off);
        new SimulationRunner().Run(a, 3000); new SimulationRunner().Run(b, 3000);
        Assert.Null(a.WelleQ);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    // ───────── B1: Händlerzuschuss für Firmenschiffe ─────────

    static ActorId Firm(Universe u, out Ship trader, out Ship miner)
    {
        trader = u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Trader && s.Owner == u.FreeActor);
        var firm = ActorRules.Promote(u, trader);
        miner = u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Miner && s.Owner == u.FreeActor);
        miner.Owner = firm;
        return firm;
    }

    [Fact]
    public void Zuschuss_ZaehltFirmenschiffe_NichtFraktionenSpielerSchmuggler()
    {
        var u = World();
        var firm = Firm(u, out var trader, out var miner);
        Assert.Equal(ActorKind.Independent, u.Actors[firm].Kind);
        Assert.True(TraderGrantQ.Eligible(u, trader));
        Assert.True(TraderGrantQ.Eligible(u, miner));
        Assert.True(TraderGrantQ.Eligible(u, u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Trader && s.Owner == u.FreeActor)));
        // nie Staats-/Gildenschiffe, Spieler, Schmuggler
        var sec = u.Sectors.Values.First().Id;
        var fac = Make(u, "unit_trader_100", (ActorId)Union, ShipRole.Trader, Controller.Ai, sec, new Vec2(10, 10));
        Assert.False(TraderGrantQ.Eligible(u, fac));
        var pl = Make(u, "unit_trader_100", u.PlayerActor, ShipRole.Player, Controller.Player, sec, new Vec2(20, 10));
        Assert.False(TraderGrantQ.Eligible(u, pl));
        var sm = Make(u, "unit_trader_100", firm, ShipRole.Smuggler, Controller.Ai, sec, new Vec2(30, 10));
        Assert.False(TraderGrantQ.Eligible(u, sm));
        // Regel aus: nur freie Händler
        u.Rules.TraderGrantFirms = false;
        Assert.False(TraderGrantQ.Eligible(u, trader));
        Assert.False(TraderGrantQ.Eligible(u, miner));
    }

    /// <summary>Ein armes Firmenschiff wird aus dem Fonds gerettet (nur Fondsgeld), und die Firmenabschöpfung nimmt den Zuschuss nicht wieder ab.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Zuschuss_RettetFirmenschiff_AbschoepfungNimmtNichts(bool rule)
    {
        var u = World(r => r.TraderGrantFirms = rule);
        var firm = Firm(u, out var trader, out var miner);
        WelleLState.Of(u).Fund = 1_000_000f;
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role is ShipRole.Trader or ShipRole.Miner)) s.Credits = 5000f;
        trader.Credits = 100f; miner.Credits = 200f;
        float sum0 = u.ShipsById().Sum(s => s.Credits) + TraderFund.Balance(u);
        var ev = Capture(u);
        EndgameEconomy.Grants(u);
        var paid = ev.OfType<TraderGrantPaid>().ToList();
        if (!rule) { Assert.DoesNotContain(paid, p => p.Ship == trader.Id || p.Ship == miner.Id); return; }
        Assert.Contains(paid, p => p.Ship == trader.Id);
        Assert.Contains(paid, p => p.Ship == miner.Id);
        Assert.Equal(TraderGrantP.Target(u), trader.Credits, 1);
        Assert.Equal(sum0, u.ShipsById().Sum(s => s.Credits) + TraderFund.Balance(u), 0);   // kein neues Geld
        // Firmensitz: die Abschöpfung nimmt nur Gewinn, der Zuschuss ist für den Gewinnmesser neutral
        var t = FirmSeats.SeatType(u)!;
        var home = u.Sectors[trader.Sector];
        var spot = Outposts.FreeSpot(u, home, new Vec2(0f, 0f), t.Radius, t.Radius + 25f, 400f * MathF.Max(1f, home.Scale))!.Value;
        FirmSeats.Build(u, firm, t, home, spot, 0f);
        float before = trader.Credits;
        var prof = new ProfitabilitySystem(); var seats = new FirmSeatSystem();
        for (int i = 0; i < 4; i++) { u.Tick += 50; prof.Step(u, 50); seats.Step(u, 50); }
        Assert.True(trader.Credits >= before - 1f, $"Abschöpfung nahm den Zuschuss ({before:0} → {trader.Credits:0})");
    }

    [Fact]
    public void Zuschuss_MedianUeberFirmenUndFreie()
    {
        var u = World();
        Firm(u, out var trader, out var miner);
        foreach (var s in u.ShipsById().Where(s => TraderGrantQ.Eligible(u, s))) s.Credits = 4000f;
        trader.Credits = 10f; miner.Credits = 10f;
        int n = u.ShipsById().Count(s => TraderGrantQ.Eligible(u, s));
        Assert.True(n > u.ShipsById().Count(s => EndgameEconomy.IsFreeTrader(u, s)));
        Assert.Equal(4000f, EndgameEconomy.Median(u));
        Assert.Contains("Firmen", EndgameEconomy.Line(u));
    }

    // ───────── B2: Strafexpedition ─────────

    /// <summary>Gehört Abgrund dem Spieler (kein Zoll der Bande mehr), ist ein Angriff auf ihre Werke dennoch kein Verbrechen, solange sie Stationen hat.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Strafexpedition_InSpielersektor_SolangeStationen(bool rule)
    {
        var u = World(r => r.BanditPunitiveStations = rule);
        new SimulationRunner().Run(u, 60);
        var bf = u.NpcFactionIds().First(f => Bandits.IsEstablished(u, f));
        var target = u.StationsById().First(st => st.Owner == (ActorId)bf && !st.IsBuildSite && !u.StationTypes[st.TypeKey].Hideout);
        var sec = u.Sectors[target.Sector];
        foreach (var s in u.Sectors.Values) if (s.Owner == bf) { s.Owner = Me(u); s.Access.EntryLevel = 0; }
        Assert.DoesNotContain(u.Sectors.Values, s => s.Owner == bf);
        Assert.Equal(rule, BanditPunitive.Allowed(u, (ActorId)bf));
        var ev = Capture(u);
        Wanted.ReportAssault(u, u.PlayerActor, sec.Id, (ActorId)bf, "assault_station");
        if (rule) Assert.DoesNotContain(ev.OfType<CrimeReported>(), c => c.Actor == u.PlayerActor);
        else Assert.Contains(ev.OfType<CrimeReported>(), c => c.Actor == u.PlayerActor);
        // ohne Stationen und ohne Zoll ist es wieder ein Verbrechen
        foreach (var st in u.StationsById().Where(st => st.Owner == (ActorId)bf).ToList()) Departures.RemoveStation(u, st, DepartureReason.Destroyed, "test");
        Assert.False(BanditPunitive.Allowed(u, (ActorId)bf));
    }

    /// <summary>Der Bandensitz fällt bei Hülle 0 (Welle G) auch dann, wenn sein Sektor schon dem Spieler gehört.</summary>
    [Fact]
    public void Bandensitz_FaelltAuchImSpielersektor()
    {
        var u = World();
        new SimulationRunner().Run(u, 60);
        var bf = u.NpcFactionIds().First(f => Bandits.IsEstablished(u, f));
        var seat = Bandits.Seat(u, (ActorId)bf)!;
        var sec = u.Sectors[seat.Sector];
        sec.Owner = Me(u);
        sec.Access.EntryLevel = 0;
        var ev = Capture(u);
        StationCombat.Fall(u, seat, u.PlayerActor);
        Assert.False(u.Stations.ContainsKey(seat.Id));
        Assert.Single(ev.OfType<BanditSeatLost>());
        Assert.Equal(sec.Id.Value, u.Actors[(ActorId)bf].BanditSeatLostSector);
    }

    // ───────── B3: Stationsausbau ─────────

    [Fact]
    public void Ausbau_BilligerMitErtragsschaetzung()
    {
        var u = World();
        var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
        farm.Owner = u.PlayerActor;
        u.PlayerWallet.Credits = 50_000_000f;
        float build = u.StationTypes[farm.TypeKey].BuildCost;
        Assert.Equal(MathF.Ceiling(build * u.Rules.StationUpgradeCostsQ[0]), StationUpgrades.Cost(u, farm));
        Assert.Equal(MathF.Ceiling(build * u.Rules.StationUpgradeCostsQ[2]), StationUpgradeCosts.CostOf(u, farm, 3));
        Assert.Equal(3, StationUpgrades.MaxLevel(u));
        // Wertschöpfung und Mehrertrag: Farm läuft, Ertrag > 0, Vorschau nennt die Amortisation
        farm.Activity = 1f;
        Assert.True(StationUpgradeCosts.ValueAddedPerTick(u, farm) > 0f);
        Assert.True(StationUpgradeCosts.NextGainPerHour(u, farm) > 0f);
        Assert.Contains("amortisiert", StationUpgrades.Preview(u, farm));
        Assert.Contains("Cr/h", StationUpgradeCosts.NextLine(u, farm)!);
        // steht die Station, ist kein Mehrertrag zu erwarten
        farm.Activity = 0f;
        Assert.Equal(0f, StationUpgradeCosts.NextGainPerHour(u, farm));
        // Ausbau über Comms bucht genau die neuen Kosten
        float cost = StationUpgrades.Cost(u, farm), w0 = u.PlayerWallet.Credits;
        Assert.True(CommsActions.Default().Execute(u, $"stationup:{farm.Id.Value}").Success);
        Assert.Equal(w0 - cost, u.PlayerWallet.Credits, 0);
        // Regel aus: alte Kosten (Welle O) — Welle R aus, sonst nennt die ehrliche Vorschau die Wartungsersparnis mit Amortisation
        u.Rules.StationUpgradeCostsQ = new List<float>();
        u.Rules.StationUpgradeHonest = false; u.Rules.StationUpgradeMaintenanceCut = 0f;
        Assert.Equal(MathF.Ceiling(build * u.Rules.StationUpgradeCosts[1]), StationUpgrades.Cost(u, farm));
        Assert.DoesNotContain("amortisiert", StationUpgrades.Preview(u, farm));
    }

    /// <summary>Ausbau schöpft kein Geld: ohne Zutaten kein Ausstoß, Grundeinnahme gedeckelt (wie Welle P).</summary>
    [Fact]
    public void Ausbau_KeineGeldschoepfungImLeerlauf()
    {
        var u = World();
        var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
        farm.Owner = u.PlayerActor;
        u.PlayerWallet.Credits = 50_000_000f;
        float income0 = PlayerBuilding.IncomePerTick(u, farm, u.StationTypes[farm.TypeKey]);
        for (int i = 0; i < 3; i++) Assert.True(CommsActions.Default().Execute(u, $"stationup:{farm.Id.Value}").Success);
        Assert.Equal(income0, PlayerBuilding.IncomePerTick(u, farm, u.StationTypes[farm.TypeKey]), 4);
        var r = farm.Production[0];
        var outGood = r.Outputs.Keys.First();
        foreach (var kv in r.Inputs) farm.Stock(kv.Key).Amount = 0f;
        farm.Stock(outGood).Amount = 0f;
        u.Tick = (u.Tick / r.TicksPerCycle + 1) * r.TicksPerCycle;
        new ProductionSystem().Step(u, 1);
        Assert.Equal(0f, farm.Stock(outGood).Amount, 4);
    }

    // ───────── A2-Befund: Wirtschaftseinfluss hält den eigenen Sektor ─────────

    /// <summary>Gehört der Sektor dem Spieler, gilt sein Wirtschaftsfaktor weiter (gegen die stärkste KI-Fraktion dort) — sonst kippte er nach der Haltefrist zurück.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wirtschaftseinfluss_GiltImEigenenSektorWeiter(bool rule)
    {
        var u = World(r => r.EconomyInfluenceKeepsOwned = rule);
        var me = Me(u);
        var sec = u.Sectors.Values.First(s => s.Owner == Montan);
        var farmType = u.StationTypes["farm"];
        int theirs = sec.Stations.Count(id => u.Stations[id].Owner == (ActorId)Montan && !u.Stations[id].IsBuildSite && u.StationTypes[u.Stations[id].TypeKey].Government == GovernmentKind.None);
        for (int i = 0; i < Math.Max(2, theirs); i++)
        {
            var spot = StationLifecycleSystem.FindFreeSpot(u, sec, farmType.Radius) ?? Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), farmType.Radius, farmType.Radius + 25f, 400f * MathF.Max(1f, sec.Scale))!.Value;
            u.AddStation(StationFactory.Create(u, u.NewStationId(), farmType, StationFactory.BuiltName(u, farmType, sec.Id), sec.Id, spot, u.PlayerActor));
        }
        float before = EconomyInfluence.Factor(u, sec);
        Assert.True(before > 1f);
        sec.Owner = me;
        Assert.Equal(Montan, EconomyInfluenceQ.Rival(u, sec));
        float after = EconomyInfluence.Factor(u, sec);
        if (rule) Assert.Equal(before, after, 3);
        else Assert.Equal(1f, after);
    }

    // ───────── B4: Vertrag ─────────

    static Universe TreatyWorld(Action<EconomyRules>? tweak = null)
    {
        var u = World(tweak);
        Friendly(u, Montan, 0.5f);
        u.PlayerWallet.Credits = 80_000_000f;
        Fleet(u, 60);
        foreach (var f in new[] { Union, Guild }) u.Actors[f].Treasury.Credits = 5_000_000f;
        u.Actors[Montan].Treasury.Credits = 1000f;
        return u;
    }

    /// <summary>Ein Vertragsanschluss, der den Anteil über die Koalitionsschwelle hebt, löst erst nach der Schonfrist eine Koalition aus.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Vertrag_LoestKoalitionErstNachSchonfristAus(bool rule)
    {
        var u = TreatyWorld(r => { if (!rule) r.TreatyCoalitionGraceTicks = 0; });
        GivePlayer(u, 2);
        CoalitionRules.Step(u);
        Assert.Null(CoalitionRules.Current(u));
        Assert.Null(TreatyAnnex.Issue(u, Montan));
        var res = CommsActions.Default().Execute(u, $"treaty:{Montan.Value}");
        Assert.True(res.Success, res.Message);
        var (_, _, share) = CoalitionRules.Share(u);
        Assert.True(share >= u.Rules.CoalitionFormShare, $"Anteil {share:P0}");
        CoalitionRules.Step(u);
        if (!rule) { Assert.NotNull(CoalitionRules.Current(u)); return; }
        Assert.Null(CoalitionRules.Current(u));
        Assert.Contains("Schonfrist", res.Message);
        Assert.NotNull(TreatyGrace.Line(u));
        // Speichern/Laden in der Schonfrist bitgleich
        var copy = Roundtrip(u);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        Assert.Equal(u.WelleQ!.LastTreatyTick, copy.WelleQ!.LastTreatyTick);
        u.Tick += u.Rules.TreatyCoalitionGraceTicks - 1;
        CoalitionRules.Step(u);
        Assert.Null(CoalitionRules.Current(u));
        u.Tick += 1;
        CoalitionRules.Step(u);
        Assert.NotNull(CoalitionRules.Current(u));
        Assert.Null(TreatyGrace.Line(u));
    }

    /// <summary>Verträge auch mit fünf Sektoren, Ablöse weiter steigend; sechs bleiben zu viel.</summary>
    [Fact]
    public void Vertrag_FuenfSektoren_TeurerJeSektor()
    {
        var u = TreatyWorld();
        float p2 = TreatyAnnex.Price(u, Montan);
        foreach (var s in u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).Take(3)) s.Owner = Montan;
        Assert.Equal(5, TreatyAnnex.SectorsOf(u, Montan));
        Assert.True(TreatyAnnex.Candidate(u, Montan));
        Assert.Equal(1f + 3f * u.Rules.TreatyExtraSectorPrice, TreatyP.PriceFactor(u, 5), 4);
        Assert.True(TreatyAnnex.Price(u, Montan) > p2 * 2f);
        Fleet(u, 80);
        Assert.Null(TreatyAnnex.Issue(u, Montan));
        foreach (var s in u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).Take(1)) s.Owner = Montan;
        Assert.Contains("nur bis 5", TreatyAnnex.Issue(u, Montan));
        u.Rules.TreatyMaxSectorsQ = 0;
        Assert.Contains("nur bis 4", TreatyAnnex.Issue(u, Montan));
    }

    // ───────── B5: Koalitionszähler ─────────

    /// <summary>Kriege, die der Spieler einem Mitglied erklärt, zählen nicht für „nicht gewachsen“; ein Krieg, den ein Mitglied erklärt, zählt.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Koalitionszaehler_NurKriegeDerKoalition(bool rule)
    {
        var u = World(r => r.CoalitionGrowthTheirWars = rule);
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 5_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        var c = CoalitionRules.Current(u);
        Assert.NotNull(c);
        // der Spieler erklärt einem Mitglied den Krieg und wächst nicht
        var w = Wars.Declare(u, me, Union);
        Assert.Equal(!rule, CoalitionGrowthQ.Running(u, c, me));
        CoalitionGrowth.Track(u);
        foreach (var x in u.Wars.Where(x => x.Involves(me)).ToList()) Wars.MakePeace(u, x, "test");   // auch die Beitrittskriege der Verbündeten
        u.Tick += 10;
        CoalitionGrowth.Track(u);
        Assert.Equal(rule ? 0 : 1, u.WelleN?.StaleWars ?? 0);
        // ein Krieg, den ein Mitglied erklärt, zählt
        var w2 = Wars.Declare(u, Guild, me);
        Assert.True(CoalitionGrowthQ.Running(u, c, me));
        CoalitionGrowth.Track(u);
        foreach (var x in u.Wars.Where(x => x.Involves(me)).ToList()) Wars.MakePeace(u, x, "test");
        u.Tick += 10;
        CoalitionGrowth.Track(u);
        Assert.True((u.WelleN?.StaleWars ?? 0) >= 1 || CoalitionRules.Current(u) is null);
    }

    // ───────── B6: Behördenhinweis ─────────

    [Fact]
    public void Behoerdenhinweis_ImmerMitStand()
    {
        var u = World();
        var me = Me(u);
        Assert.Contains("Alle eigenen Sektoren haben eine Behörde", AnnexAuthorityQ.Suffix(u));
        var sec = u.Sectors.Values.First(s => s.Owner.Value == 0 && !Bandits.HoldsSector(u, s));
        sec.Owner = me;
        Assert.Contains("Prestige erst nach Gründung", AnnexAuthorityQ.Suffix(u));
        u.Rules.AnnexAuthorityAlways = false;
        sec.Owner = new FactionId(0);
        Assert.Equal("", AnnexAuthorityQ.Suffix(u));
    }

    /// <summary>Die Vertragsmeldung nennt den Behördenstand, auch wenn alle Sektoren eine Behörde haben.</summary>
    [Fact]
    public void Vertrag_MeldungNenntBehoerdenstand()
    {
        var u = TreatyWorld();
        var res = CommsActions.Default().Execute(u, $"treaty:{Montan.Value}");
        Assert.True(res.Success, res.Message);
        Assert.True(res.Message.Contains("Alle eigenen Sektoren haben eine Behörde") || res.Message.Contains("ohne Behörde"), res.Message);
    }
}
