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

/// <summary>Welle O: Fehlerbehebung (A1) und Entwurf (B1–B5) nach den Spieltests 41–50.</summary>
public class WelleOTests
{
    /// <summary>Welle O zurücknehmen (erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleO(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.CoalitionGrowthPerCoalition = false;
        r.AnnexTreaty = false;
        r.PlayerEconomyInfluenceFactor = 1f;
        r.BanditPunitiveExpedition = false;
        r.YardKeepConstructionKeys = new();
        r.YardKeepConstructionTarget = 0f;
        r.TraderFundGrants = false;
        r.EndgameYardModuleTarget = 0f;
        r.PrestigeCosts = new();
        r.ResearchBuyFactor = 0f;
        r.StationUpgradeCosts = new();
    }

    static readonly FactionId Union = new(1), Guild = new(2), Montan = new(3);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.InfluenceFullStations = 0;
        TuermeRaketenPolizeiTests.RevertTuermeRaketenPolizei(def);   // gesetzlose Ziele: ältere Wellen prüfen die alte Fahndungsregel
        WelleQTests.RevertWelleQ(def);
        WellePTests.RevertWelleP(def);   // Welle O für sich prüfen (Welle P ändert Vertragsschwelle/-stärke, Zuschuss, Ausbau)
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

    /// <summary>Eigene Sektor-Behörde in einem herrenlosen Sektor (macht ihn zum Spielersektor).</summary>
    static Sector OwnSectorWithAuthority(Universe u)
    {
        var me = Me(u);
        var hqType = u.StationTypes.Values.First(t => t.Government == GovernmentKind.SectorHq);
        var sec = u.Sectors.Values.Where(s => s.Owner.Value == 0 && !Bandits.HoldsSector(u, s)).OrderBy(s => s.Id.Value).First();
        for (int i = 0; i < 6 && sec.Owner != me; i++)
        {
            var spot = Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), hqType.Radius, hqType.Radius + 25f, 300f * MathF.Max(1f, sec.Scale))!.Value;
            var st = StationFactory.Create(u, u.NewStationId(), hqType, StationFactory.BuiltName(u, hqType, sec.Id), sec.Id, spot, u.PlayerActor);
            u.AddStation(st);
            SectorControl.Update(u, sec);
        }
        Assert.Equal(me, sec.Owner);
        return sec;
    }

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

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.CoalitionGrowthPerCoalition); Assert.False(c.AnnexTreaty); Assert.Equal(1f, c.PlayerEconomyInfluenceFactor);
        Assert.False(c.BanditPunitiveExpedition); Assert.Empty(c.YardKeepConstructionKeys); Assert.False(c.TraderFundGrants);
        Assert.Equal(0f, c.EndgameYardModuleTarget); Assert.Empty(c.PrestigeCosts); Assert.Equal(0f, c.ResearchBuyFactor); Assert.Empty(c.StationUpgradeCosts);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.CoalitionGrowthPerCoalition && r.AnnexTreaty && r.BanditPunitiveExpedition && r.TraderFundGrants);
        Assert.True(r.PlayerEconomyInfluenceFactor > 1f && r.EndgameYardModuleTarget > 0f && r.ResearchBuyFactor > 0f);
        Assert.Equal(3, r.PrestigeCosts.Count); Assert.Equal(3, r.StationUpgradeCosts.Count); Assert.Contains("construction_rig_s", r.YardKeepConstructionKeys);
        RevertWelleO(def);
        Assert.False(r.AnnexTreaty || r.TraderFundGrants || r.BanditPunitiveExpedition);
        Assert.Empty(r.PrestigeCosts);
    }

    /// <summary>Ohne Spieleraktion ändert Welle O nichts: kein Zustand, und die Standardwelt rechnet mit und ohne die Regeln bitgleich (die Werftregal-Untergrenze
    /// greift erst nach 20 000 unbewegten Ticks).</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleO_Bitgleich()
    {
        var on = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var off = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleO(off);
        var a = WorldBuilder.Build(on); var b = WorldBuilder.Build(off);
        new SimulationRunner().Run(a, 3000); new SimulationRunner().Run(b, 3000);
        Assert.Null(a.WelleO);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    // ───────── A1: Wachstumszähler je Koalition ─────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Koalition_NeueKoalition_UebernimmtKeinenZaehler(bool rule)
    {
        var u = World(r => r.CoalitionGrowthPerCoalition = rule);
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 5_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        Assert.NotNull(CoalitionRules.Current(u));
        u.Tick += u.Rules.CoalitionDeclareDelayTicks;
        CoalitionRules.Step(u);
        CoalitionGrowth.Track(u);
        Assert.Contains(u.Wars, w => w.Involves(me));
        // die Koalition zerfällt mitten im Krieg (Anteil fällt) — der Krieg endet erst danach
        foreach (var sec in u.Sectors.Values.Where(s => s.Owner == me)) sec.Owner = new FactionId(0);
        CoalitionRules.Step(u);
        Assert.Null(CoalitionRules.Current(u));
        foreach (var w in u.Wars.Where(w => w.Involves(me)).ToList()) Wars.MakePeace(u, w, "test");
        CoalitionGrowth.Track(u);
        Assert.Equal(rule ? 0 : 1, u.WelleN!.StaleWars);
        // neue Koalition nach der Abklingzeit: ihr erster Krieg ohne Wachstum löst sie nicht auf
        u.Tick += u.Rules.CoalitionCooldownTicks + u.Rules.PeaceCooldownTicks + u.Rules.CoalitionWarCooldownTicks;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        Assert.NotNull(CoalitionRules.Current(u));
        Assert.Equal(rule ? 0 : 1, u.WelleN!.StaleWars);
        u.Tick += u.Rules.CoalitionDeclareDelayTicks;
        CoalitionRules.Step(u);
        CoalitionGrowth.Track(u);
        foreach (var w in u.Wars.Where(w => w.Involves(me)).ToList()) Wars.MakePeace(u, w, "test");
        var ev = Capture(u);
        CoalitionGrowth.Track(u);
        if (rule) { Assert.NotNull(CoalitionRules.Current(u)); Assert.Equal(1, u.WelleN.StaleWars); }
        else Assert.Equal("stale", ev.OfType<CoalitionDissolved>().Single().Reason);   // Altfehler: Zähler aus der früheren Koalition
    }

    // ───────── B1: Anschluss per Vertrag ─────────

    static void PrepareTreaty(Universe u)
    {
        var me = Me(u);
        Relations.Set(u, (ActorId)Montan, u.PlayerActor, 0.7f);
        Relations.Set(u, u.PlayerActor, (ActorId)Montan, 0.7f);
        u.Actors[Montan].Treasury.Credits = 1000f;
        var home = u.Sectors.Values.First(s => s.Owner == Montan);
        for (int i = 0; i < 8; i++) Make(u, "bastion", u.PlayerActor, ShipRole.Player, Controller.Player, home.Id, new Vec2(400 + i * 10, 400));
        u.PlayerWallet.Credits = 10_000_000f;
    }

    [Fact]
    public void Vertrag_KleineFreundlicheFraktion_SektorenUndBehoerdenGehenAnDenSpieler()
    {
        var u = World();
        var me = Me(u);
        PrepareTreaty(u);
        var montanSectors = u.Sectors.Values.Where(s => s.Owner == Montan).Select(s => s.Id).ToList();
        Assert.Equal(2, montanSectors.Count);
        Assert.True(TreatyAnnex.Candidate(u, Montan));
        Assert.Null(TreatyAnnex.Issue(u, Montan));
        Assert.Contains("Annex", nameof(TreatyAnnex));
        var gov = Annexation.StationsOf(u, Montan).Where(st => u.StationTypes[st.TypeKey].Government is GovernmentKind.Headquarters or GovernmentKind.SectorHq).Select(st => st.Id).ToList();
        Assert.NotEmpty(gov);
        float price = TreatyAnnex.Price(u, Montan);
        Assert.True(price > Annexation.Price(u, Montan));
        float before = u.PlayerWallet.Credits;
        var ev = Capture(u);
        var res = CommsActions.Default().Execute(u, $"treaty:{Montan.Value}");
        Assert.True(res.Success, res.Message);
        Assert.Equal(before - price, u.PlayerWallet.Credits, 1);
        Assert.False(u.IsNpcFaction(Montan));
        foreach (var sid in montanSectors) Assert.Equal(me, u.Sectors[sid].Owner);
        foreach (var id in gov) Assert.Equal(u.PlayerActor, u.Stations[id].Owner);
        Assert.Single(ev.OfType<FactionAnnexed>());
        Assert.Contains(ev.OfType<StationOwnerChanged>(), e => e.Reason == TreatyAnnex.Reason);
        // halber Groll der übrigen Fraktionen
        var fear = ev.OfType<AnnexFearNoted>().Single();
        Assert.Equal(u.Rules.RevengeAnnexGrievance * u.Rules.TreatyGrievanceShare, fear.Added, 3);
    }

    [Fact]
    public void Vertrag_ZweitesHauptquartier_WirdSektorBehoerde()
    {
        var u = World();
        PrepareTreaty(u);
        // der Spieler hat schon ein Hauptquartier
        var own = OwnSectorWithAuthority(u);
        var hqType = PlayerHq.HqType(u)!;
        var spot = Outposts.FreeSpot(u, own, new Vec2(0f, 0f), hqType.Radius, hqType.Radius + 25f, 400f * MathF.Max(1f, own.Scale))!.Value;
        var myHq = StationFactory.Create(u, u.NewStationId(), hqType, "Mein HQ", own.Id, spot, u.PlayerActor);
        u.AddStation(myHq);
        Assert.NotNull(PlayerHq.Current(u));
        var theirHq = Annexation.StationsOf(u, Montan).First(st => u.StationTypes[st.TypeKey].Government == GovernmentKind.Headquarters).Id;
        Assert.Null(TreatyAnnex.Issue(u, Montan));
        TreatyAnnex.Annex(u, Montan);
        Assert.Equal(GovernmentKind.SectorHq, u.StationTypes[u.Stations[theirHq].TypeKey].Government);
        Assert.Equal(u.PlayerActor, u.Stations[theirHq].Owner);
        Assert.Single(PlayerHq.All(u));
    }

    [Fact]
    public void Vertrag_Ablehnungen()
    {
        var u = World();
        var me = Me(u);
        PrepareTreaty(u);
        Assert.Contains("Sektoren", TreatyAnnex.Issue(u, Union));   // Union hält mehr als zwei Sektoren
        Relations.Set(u, (ActorId)Montan, u.PlayerActor, 0.3f);
        Assert.Contains("Beziehung", TreatyAnnex.Issue(u, Montan));
        Relations.Set(u, (ActorId)Montan, u.PlayerActor, 0.7f);
        u.PlayerWallet.Credits = 10f;
        Assert.Contains("Ablöse", TreatyAnnex.Issue(u, Montan));
        u.PlayerWallet.Credits = 10_000_000f;
        foreach (var s in u.ShipsById().Where(s => s.Owner == u.PlayerActor && s.ModelKey == "bastion").ToList()) u.RemoveShip(s.Id, "test");
        u.Actors[Montan].Treasury.Credits = 5_000_000f;
        Assert.Contains("stark genug", TreatyAnnex.Issue(u, Montan));
        PrepareTreaty(u);
        Wars.Declare(u, Montan, me);
        Assert.Contains("Krieg", TreatyAnnex.Issue(u, Montan));
        u.Rules.AnnexTreaty = false;
        Assert.False(TreatyAnnex.Candidate(u, Montan));
        Assert.False(CommsActions.Default().Execute(u, $"treaty:{Montan.Value}").Success);
    }

    // ───────── B2: Wirtschaftseinfluss ─────────

    [Fact]
    public void Wirtschaftseinfluss_MehrStationenAlsDerBesitzer_ZaehltMehr()
    {
        var u = World();
        var sec = u.Sectors.Values.Where(s => u.IsNpcFaction(s.Owner) && !Bandits.HoldsSector(u, s)).OrderBy(s => s.Id.Value).First();
        Assert.Equal(1f, EconomyInfluence.Factor(u, sec));
        var econ = sec.Stations.Select(id => u.Stations[id]).Where(st => !st.IsBuildSite && u.StationTypes[st.TypeKey].Government == GovernmentKind.None && !u.StationTypes[st.TypeKey].Hideout && u.FactionOf(st) == sec.Owner).ToList();
        // der Spieler übernimmt alle bis auf eine — dann hat er mehr als der Besitzer
        foreach (var st in econ.Skip(1)) st.Owner = u.PlayerActor;
        Assert.Equal(u.Rules.PlayerEconomyInfluenceFactor, EconomyInfluence.Factor(u, sec));
        float withRule = SectorControl.Compute(u, sec).Shares.GetValueOrDefault(Me(u));
        u.Rules.PlayerEconomyInfluenceFactor = 1f;
        float without = SectorControl.Compute(u, sec).Shares.GetValueOrDefault(Me(u));
        Assert.True(withRule > without + 0.01f, $"{withRule} vs {without}");
    }

    // ───────── B3: Banditen ─────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Strafexpedition_AngriffAufBanditenstation_KeinVerbrechen(bool rule)
    {
        var u = World(r => r.BanditPunitiveExpedition = rule);
        new SimulationRunner().Run(u, 60);
        var bf = u.NpcFactionIds().First(f => Bandits.IsEstablished(u, f));
        var seat = Bandits.Seat(u, (ActorId)bf)!;
        Assert.True(u.Sectors[seat.Sector].Access.EntryLevel >= 1);
        var ev = Capture(u);
        var list = Wanted.ReportAssault(u, u.PlayerActor, seat.Sector, seat.Owner, "assault_station");
        if (rule) { Assert.Empty(list); Assert.Empty(ev.OfType<CrimeReported>()); }
        else Assert.NotEmpty(ev.OfType<CrimeReported>());
        Assert.Equal(rule, BanditPunitive.Allowed(u, seat.Owner));
        Assert.False(BanditPunitive.Allowed(u, (ActorId)Union));
    }

    [Fact]
    public void Werft_BauschiffTeile_RegalzielFaelltNichtUnterDieUntergrenze()
    {
        var u = World();
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        var rig = u.Goods.Values.First(g => g.Key == "construction_rig_s").Id;
        var cu100 = u.Goods.Values.First(g => g.Key == "cargo_universal_100").Id;
        var t = u.StationTypes[yard.TypeKey];
        Assert.True(IdleShelfSystem.Floor(u, yard, rig) >= 2f);
        Assert.True(IdleShelfSystem.Floor(u, yard, cu100) >= 6f);   // Typziel bleibt (Leerlauf senkte es früher auf 1)
        u.Rules.YardKeepConstructionKeys = new();
        Assert.Equal(1f, IdleShelfSystem.Floor(u, yard, rig));
        _ = t;
    }

    // ───────── B4: Händler und Werften im Endspiel ─────────

    [Fact]
    public void Haendlerzuschuss_AusDemFonds_GedeckeltJeTag()
    {
        var u = World();
        WelleLState.Of(u).Fund = 100_000f;
        var traders = u.ShipsById().Where(s => EndgameEconomy.IsFreeTrader(u, s)).ToList();
        Assert.NotEmpty(traders);
        foreach (var s in traders) s.Credits = 100f;
        float total0 = traders.Sum(s => s.Credits) + TraderFund.Balance(u);
        var ev = Capture(u);
        EndgameEconomy.Grants(u);
        var paid = ev.OfType<TraderGrantPaid>().ToList();
        Assert.NotEmpty(paid);
        Assert.InRange(paid.Sum(p => p.Amount), 1f, u.Rules.TraderGrantPerDay + 1f);
        Assert.Equal(total0, traders.Sum(s => s.Credits) + TraderFund.Balance(u), 0);   // kein neues Geld
        foreach (var p in paid) Assert.True(u.Ships[p.Ship].Credits <= u.Rules.NewShipStartCredits + 0.5f);
        // am selben Tag nichts mehr
        ev.Clear();
        EndgameEconomy.Grants(u);
        Assert.Empty(ev.OfType<TraderGrantPaid>());
        // reiche Händler (Median über der Schwelle): nichts
        u.Tick += u.Rules.DayTicks;
        foreach (var s in traders) s.Credits = 5000f;
        EndgameEconomy.Grants(u);
        Assert.Empty(ev.OfType<TraderGrantPaid>());
        u.Rules.TraderFundGrants = false;
        foreach (var s in traders) s.Credits = 100f;
        EndgameEconomy.Grants(u);
        Assert.Empty(ev.OfType<TraderGrantPaid>());
    }

    [Fact]
    public void EndspielWerft_SpielerWerft_ModulregaleSteigen()
    {
        var u = World();
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        var mods = yard.Market.Where(kv => yard.IsStockOnly(kv.Key) && u.Goods[kv.Key].Category == ModuleGoods.ModuleCategory).Select(kv => kv.Key).ToList();
        foreach (var g in mods) yard.Market[g].Target = 1f;
        EndgameEconomy.Yards(u);
        Assert.All(mods, g => Assert.Equal(1f, yard.Market[g].Target));   // KI-Werft mit KI-Fraktionen: unverändert
        yard.Owner = u.PlayerActor;
        EndgameEconomy.Yards(u);
        Assert.All(mods, g => Assert.True(yard.Market[g].Target >= u.Rules.EndgameYardModuleTarget));
        Assert.True(IdleShelfSystem.Floor(u, yard, mods[0]) >= u.Rules.EndgameYardModuleTarget);
    }

    // ───────── B5: Geldsenken ─────────

    [Fact]
    public void Prestigebau_EinflussSchutzHalt_DreiStufen()
    {
        var u = World();
        var me = Me(u);
        var sec = OwnSectorWithAuthority(u);
        u.PlayerWallet.Credits = 5_000_000f;
        float infl0 = SectorControl.Compute(u, sec).Total;
        float sec0 = ThreatMap.BaseSecurity(u, sec, me);
        var actions = CommsActions.Default();
        for (int lv = 1; lv <= 3; lv++)
        {
            float cost = Prestige.Cost(u, sec.Id);
            Assert.Equal(u.Rules.PrestigeCosts[lv - 1], cost);
            float w = u.PlayerWallet.Credits;
            var res = actions.Execute(u, $"prestige:{sec.Id.Value}");
            Assert.True(res.Success, res.Message);
            Assert.Equal(w - cost, u.PlayerWallet.Credits, 1);
            Assert.Equal(lv, Prestige.LevelOf(u, sec.Id));
        }
        Assert.Contains("Höchste", Prestige.Issue(u, sec.Id));
        Assert.Equal(infl0 + 3f * u.Rules.PrestigeInfluence, SectorControl.Compute(u, sec).Total, 3);
        Assert.Equal(sec0 + 3f * u.Rules.PrestigeSecurity, ThreatMap.BaseSecurity(u, sec, me), 3);
        Assert.True(Prestige.HoldMargin(u, sec) > 0f);
        // ohne bezahlte Behörde ruht die Wirkung
        foreach (var id in sec.Stations) if (u.Stations[id].Owner == u.PlayerActor) u.Stations[id].Dormant = true;
        Assert.Equal(0, Prestige.Effective(u, sec));
        // fremder Sektor: nicht möglich
        var foreign = u.Sectors.Values.First(s => u.IsNpcFaction(s.Owner));
        Assert.Contains("eigenen", Prestige.Issue(u, foreign.Id));
    }

    [Fact]
    public void ForschungFuerGeld_EigeneFraktion()
    {
        var u = World();
        var me = Me(u);
        var p = ResearchPurchase.Projects(u).First();
        u.PlayerWallet.Credits = 10f;
        Assert.Contains("fehlen", ResearchPurchase.Issue(u, p.Key));
        u.PlayerWallet.Credits = 10_000_000f;
        var (pts, cost) = ResearchPurchase.Quote(u, p);
        Assert.Equal(MathF.Ceiling(pts * u.Rules.ResearchCreditsPerPoint * u.Rules.ResearchBuyFactor), cost);
        var actions = CommsActions.Default();
        int n = 0;
        var fac = u.Factions[me];
        while (!fac.Research.IsCompleted(p.Key) && n++ < 50) Assert.True(actions.Execute(u, ResearchBuyAction.KeyFor(p.Key)).Success);
        Assert.True(fac.Research.IsCompleted(p.Key));
        Assert.Contains("erforscht", ResearchPurchase.Issue(u, p.Key));
        Assert.False(actions.Execute(u, "research:gibtsnicht").Success);
        Assert.False(actions.Execute(u, "research:").Success);
    }

    [Fact]
    public void Stationsausbau_MehrProduktion_SpeichernLadenBitgleich()
    {
        var u = World();
        var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
        Assert.Contains("eigene", StationUpgrades.Issue(u, farm.Id));
        farm.Owner = u.PlayerActor;
        u.PlayerWallet.Credits = 5_000_000f;
        Assert.Equal(1f, StationUpgrades.Factor(u, farm));
        var actions = CommsActions.Default();
        Assert.True(actions.Execute(u, $"stationup:{farm.Id.Value}").Success);
        Assert.Equal(1f + u.Rules.StationUpgradeProduction, StationUpgrades.Factor(u, farm), 4);
        // Ausstoß eines Zyklus mit und ohne Ausbau
        var r = farm.Production[0];
        var outGood = r.Outputs.Keys.First();
        foreach (var kv in r.Inputs) farm.Stock(kv.Key).Amount = 1000f;
        farm.Stock(outGood).Amount = 0f;
        var sys = new ProductionSystem();
        long t = (u.Tick / r.TicksPerCycle + 1) * r.TicksPerCycle;
        u.Tick = t;
        sys.Step(u, 1);
        Assert.Equal(r.Outputs[outGood] * (1f + u.Rules.StationUpgradeProduction), farm.Stock(outGood).Amount, 3);
        // Prestige dazu, dann Speichern/Laden bitgleich
        var sec = OwnSectorWithAuthority(u);
        Assert.True(actions.Execute(u, $"prestige:{sec.Id.Value}").Success);
        var copy = Roundtrip(u);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        Assert.Equal(1, StationUpgrades.LevelOf(copy, farm.Id));
        Assert.Equal(1, Prestige.LevelOf(copy, sec.Id));
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(copy, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        // gehört die Station nicht mehr dem Spieler, wirkt der Ausbau nicht
        farm.Owner = (ActorId)Union;
        Assert.Equal(1f, StationUpgrades.Factor(u, farm));
    }
}
