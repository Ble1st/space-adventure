using SpaceSim.Core.Combat;
using SpaceSim.Core.Comms;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Welle P: Nachbesserungen nach den Spieltests 51–56 (Vertrag erreichbar, Wirtschaftseinfluss, Händlerzuschuss, Behörden, Ausbau, Koalition).</summary>
public class WellePTests
{
    /// <summary>Welle P zurücknehmen (erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleP(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.TreatyAtDonationCap = false; r.TreatyMaxSectorsP = 0; r.TreatyExtraSectorPrice = 0f; r.TreatySectorStrength = 0f; r.TreatyStationStrength = 0f; r.TreatyStrengthRatioP = 0f;
        r.PlayerEconomyInfluenceGraded = false; r.PlayerEconomyInfluenceFactorP = 0f; r.PlayerContestCounterCooldown = 0; r.PlayerContestCounterTotal = 0;
        r.TraderGrantMedianP = 0f; r.TraderGrantPerDayP = 0f; r.TraderGrantTarget = 0f; r.TraderGrantRescueBelow = 0f;
        r.AnnexKeepsAuthorities = false; r.StationUpgradeProductionP = 0f; r.StationUpgradeHullShare = 0f;
        r.CoalitionBreakTicks = 0;
    }

    static readonly FactionId Union = new(1), Guild = new(2), Montan = new(3);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        SektorgroesseTests.RevertSektorgroesse(def);   // Sektorgröße: auf die Welt davor kalibriert
        def.Rules!.InfluenceFullStations = 0;
        TestWorlds.RevertWaterStart(def);   // zweites Wasserwerk Alpha: die Gegenbehörden-Zählung ist auf die Welt ohne die Station kalibriert
        TuermeRaketenPolizeiTests.RevertTuermeRaketenPolizei(def);   // gesetzlose Ziele: diese Welle prüft die Fahndung der alten Regel (TuermeRaketenPolizeiTests: eigens an)
        WelleQTests.RevertWelleQ(def);   // Welle P für sich prüfen (Welle Q ändert Zuschussempfänger, Vertragsgröße, Ausbaukosten)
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

    static Station AddStation(Universe u, string type, SectorId sector, ActorId owner)
    {
        var t = u.StationTypes[type];
        var sec = u.Sectors[sector];
        var spot = StationLifecycleSystem.FindFreeSpot(u, sec, t.Radius) ?? Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), t.Radius, t.Radius + 25f, 400f * MathF.Max(1f, sec.Scale))!.Value;
        var st = StationFactory.Create(u, u.NewStationId(), t, StationFactory.BuiltName(u, t, sector), sector, spot, owner);
        u.AddStation(st);
        return st;
    }

    // ───────── Schalter ─────────

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.TreatyAtDonationCap || c.PlayerEconomyInfluenceGraded || c.AnnexKeepsAuthorities);
        Assert.Equal(0, c.TreatyMaxSectorsP); Assert.Equal(0f, c.TreatyExtraSectorPrice); Assert.Equal(0f, c.TreatySectorStrength);
        Assert.Equal(0, c.PlayerContestCounterCooldown); Assert.Equal(0, c.PlayerContestCounterTotal); Assert.Equal(0f, c.TraderGrantTarget);
        Assert.Equal(0f, c.StationUpgradeProductionP); Assert.Equal(0f, c.StationUpgradeHullShare); Assert.Equal(0, c.CoalitionBreakTicks);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.TreatyAtDonationCap && r.PlayerEconomyInfluenceGraded && r.AnnexKeepsAuthorities);
        Assert.Equal(4, r.TreatyMaxSectorsP); Assert.True(r.CoalitionBreakTicks > 0); Assert.True(r.TraderGrantTarget > r.NewShipStartCredits);
        RevertWelleP(def);
        Assert.False(r.TreatyAtDonationCap || r.PlayerEconomyInfluenceGraded || r.AnnexKeepsAuthorities);
    }

    /// <summary>Ohne Spieler ändert Welle P nichts: kein Zustand, und die Standardwelt rechnet mit und ohne die Regeln bitgleich.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleP_Bitgleich()
    {
        var on = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var off = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleP(off);
        var a = WorldBuilder.Build(on); var b = WorldBuilder.Build(off);
        new SimulationRunner().Run(a, 3000); new SimulationRunner().Run(b, 3000);
        Assert.Null(a.WelleP);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    // ───────── B1: Vertrag erreichbar ─────────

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

    /// <summary>Spenden bis zur Spendengrenze 0,45 machen den Vertrag möglich (vorher verlangte er 0,5 — unerreichbar).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Vertrag_PerSpendenErreichbar(bool rule)
    {
        var u = World(r => r.TreatyAtDonationCap = rule);
        Friendly(u, Montan, 0.3f);
        u.Actors[Montan].Treasury.Credits = 1000f;
        Fleet(u, 40);
        u.PlayerWallet.Credits = 50_000_000f;
        var actions = CommsActions.Default();
        for (int day = 0; day < 6; day++)
        {
            actions.Execute(u, $"donate:{Montan.Value}:5000");
            u.Tick += u.Rules.DayTicks;
        }
        float rel = MathF.Min(Relations.Effective(u, (ActorId)Montan, u.PlayerActor), Relations.Effective(u, u.PlayerActor, (ActorId)Montan));
        Assert.Equal(u.Rules.DonationMaxRelation, rel, 3);
        string? issue = TreatyAnnex.Issue(u, Montan);
        if (rule) Assert.Null(issue);
        else Assert.Contains("Beziehung", issue);
        Assert.Equal(rule ? 0.45f : 0.5f, TreatyP.MinRelation(u), 3);
    }

    /// <summary>Fraktionen mit 3–4 Sektoren sind möglich, die Ablöse steigt je Sektor über 2; Gebiet und Stationen zählen zur Stärke der Fraktion.</summary>
    [Fact]
    public void Vertrag_DreiSektoren_TeurerUndStaerkerGewertet()
    {
        var u = World();
        Friendly(u, Montan, 0.5f);
        u.Actors[Montan].Treasury.Credits = 1000f;
        u.PlayerWallet.Credits = 50_000_000f;
        float price2 = TreatyAnnex.Price(u, Montan);
        Assert.Equal(1f, TreatyP.PriceFactor(u, 2));
        // ein dritter Sektor für den Montanbund (herrenlos → seiner)
        var extra = u.Sectors.Values.Where(s => s.Owner.Value == 0 && !Bandits.HoldsSector(u, s)).OrderBy(s => s.Id.Value).First();
        extra.Owner = Montan;
        Assert.Equal(3, TreatyAnnex.SectorsOf(u, Montan));
        Assert.True(TreatyAnnex.Candidate(u, Montan));
        Assert.Equal(1f + u.Rules.TreatyExtraSectorPrice, TreatyP.PriceFactor(u, 3), 4);
        Assert.True(TreatyAnnex.Price(u, Montan) >= price2 * (1f + u.Rules.TreatyExtraSectorPrice) - 1f);
        Assert.Contains("für 3 Sektoren", TreatyAnnex.Preview(u, Montan));
        // Stärke: Gebiet und Stationen zählen
        float war = Wars.Strength(u, Montan), treaty = TreatyP.Strength(u, Montan);
        int stations = u.Stations.Values.Count(st => !st.IsBuildSite && st.Owner == (ActorId)Montan);
        Assert.Equal(war + 3 * u.Rules.TreatySectorStrength + stations * u.Rules.TreatyStationStrength, treaty, 2);
        // acht Kriegsschiffe genügen nicht mehr (Welle O: genügten)
        Fleet(u, 8);
        Assert.Contains("stark genug", TreatyAnnex.Issue(u, Montan));
        u.Rules.TreatySectorStrength = 0f; u.Rules.TreatyStationStrength = 0f;
        Assert.Null(TreatyAnnex.Issue(u, Montan));
        u.Rules.TreatySectorStrength = 60f; u.Rules.TreatyStationStrength = 3f;
        Fleet(u, 40);
        Assert.Null(TreatyAnnex.Issue(u, Montan));
        // fünf Sektoren: zu groß
        foreach (var s in u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).Take(2)) s.Owner = Montan;
        Assert.True(TreatyAnnex.SectorsOf(u, Montan) > 4);
        Assert.Contains("nur bis 4", TreatyAnnex.Issue(u, Montan));
    }

    /// <summary>Gebiet und Stationen zählen beidseitig: ein Wirtschaftsreich braucht weniger Kriegsschiffe für den Vertrag als ein Spieler ohne Gebiet.</summary>
    [Fact]
    public void Vertrag_WirtschaftsreichBrauchtWenigerFlotte()
    {
        int Needed(bool empire)
        {
            var u = World();
            Friendly(u, Montan, 0.45f);
            u.Actors[Montan].Treasury.Credits = 1000f;
            u.PlayerWallet.Credits = 50_000_000f;
            var me = Me(u);
            if (empire)
            {
                foreach (var sec in u.Sectors.Values.Where(s => s.Owner == Union).Take(3)) sec.Owner = me;
                foreach (var st in u.StationsById().Where(st => !st.IsBuildSite && (u.FactionOf(st) == Union || u.FactionOf(st) == Guild) && u.StationTypes[st.TypeKey].Government == GovernmentKind.None).ToList())
                    st.Owner = u.PlayerActor;
            }
            int n = 0;
            while (TreatyAnnex.Issue(u, Montan) is { } why && why.Contains("stark genug") && n < 200) { Fleet(u, 1); n++; }
            Assert.Null(TreatyAnnex.Issue(u, Montan));
            return n;
        }
        int bare = Needed(false), empire = Needed(true);
        Assert.True(empire < bare / 2, $"mit Reich {empire}, ohne {bare}");
    }

    // ───────── B2: Wirtschaftseinfluss ohne Flut ─────────

    [Fact]
    public void Wirtschaftseinfluss_AbgestuftAbHalberZahl()
    {
        Assert.Equal(1f, EconomyInfluenceP.Graded(2.5f, 3, 8));
        Assert.Equal(1f, EconomyInfluenceP.Graded(2.5f, 4, 8));
        Assert.Equal(1.75f, EconomyInfluenceP.Graded(2.5f, 6, 8), 4);
        Assert.Equal(2.5f, EconomyInfluenceP.Graded(2.5f, 8, 8), 4);
        Assert.Equal(2.5f, EconomyInfluenceP.Graded(2.5f, 12, 8), 4);
        Assert.Equal(2.5f, EconomyInfluenceP.Graded(2.5f, 1, 0), 4);
        Assert.Equal(1f, EconomyInfluenceP.Graded(2.5f, 0, 0), 4);
        var u = World();
        var sec = u.Sectors.Values.Where(s => u.IsNpcFaction(s.Owner) && !Bandits.HoldsSector(u, s)).OrderBy(s => s.Id.Value).First();
        var econ = sec.Stations.Select(id => u.Stations[id]).Where(st => !st.IsBuildSite && u.StationTypes[st.TypeKey].Government == GovernmentKind.None && !u.StationTypes[st.TypeKey].Hideout && u.FactionOf(st) == sec.Owner).ToList();
        int n = econ.Count;
        Assert.True(n >= 4);
        // dem Spieler gehören 3/8 der Wirtschaftsstationen: Welle O nichts, Welle P anteilig
        int take = (int)MathF.Ceiling(n * 3f / 8f);
        foreach (var st in econ.Take(take)) st.Owner = u.PlayerActor;
        float graded = EconomyInfluence.Factor(u, sec);
        Assert.Equal(EconomyInfluenceP.Graded(EconomyInfluenceP.FullFactor(u), take, n - take), graded, 4);
        Assert.True(graded > 1f, $"{graded}");
        u.Rules.PlayerEconomyInfluenceGraded = false;
        Assert.Equal(1f, EconomyInfluence.Factor(u, sec));
    }

    /// <summary>Gegenbehörden: höchstens eine je Abklingzeit und Sektor und höchstens <see cref="EconomyRules.PlayerContestCounterTotal"/> insgesamt.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Gegenbehoerden_AbklingzeitUndDeckel(bool rule)
    {
        var u = World(r => { if (!rule) { r.PlayerContestCounterCooldown = 0; r.PlayerContestCounterTotal = 0; } });
        var me = Me(u);
        int Counters(Sector x) => x.Stations.Count(id => u.Stations.TryGetValue(id, out var st) && !st.IsBuildSite && u.FactionOf(st) == Union && u.Rules.PlayerContestCounterTypes.Contains(st.TypeKey));
        // der Unions-Sektor mit den wenigsten Stationen der Gegenbau-Typen
        var sec = u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => Counters(s)).ThenBy(s => s.Id.Value).First();
        int c0 = Counters(sec);
        u.Actors[Union].Treasury.Credits = 50_000_000f;
        // Spielerstationen dazu oder weg, bis der Sektor umkämpft ist, aber der Union bleibt
        void Contest()
        {
            for (int i = 0; i < 40; i++)
            {
                SectorControl.Update(u, sec);
                if (PlayerContest.ContestedByPlayer(u, sec)) return;
                if (sec.Owner == Union) AddStation(u, i % 2 == 0 ? "farm" : "solar_plant", sec.Id, u.PlayerActor);
                else
                {
                    var mine = sec.Stations.Select(id => u.Stations[id]).Last(st => st.Owner == u.PlayerActor);
                    u.RemoveStation(mine.Id, "test");
                    sec.Owner = Union;
                }
            }
        }
        Contest();
        Assert.True(PlayerContest.ContestedByPlayer(u, sec), "umkämpft");
        var log = new List<int>();
        for (int round = 0; round < 6; round++)
        {
            u.Tick += u.Rules.PlayerContestReactTicks;
            Contest();
            PlayerContest.React(u);
            log.Add(Counters(sec));
        }
        if (rule)
        {
            int cap = u.Rules.PlayerContestCounterTotal;
            Assert.Equal(Math.Min(c0 + 1, Math.Max(c0, cap)), log[^1]);   // sechs Reaktionstakte (14 400 Ticks) < Abklingzeit 40 000: höchstens einer
            for (int k = 0; k < 3; k++)
            {
                u.Tick += u.Rules.PlayerContestCounterCooldown;
                Contest();
                PlayerContest.React(u);
            }
            Assert.Equal(Math.Max(c0, cap), Counters(sec));   // Gesamtdeckel
            Assert.Equal(-1, PlayerContestP.NextCounterTick(u, sec, Union));
        }
        else Assert.True(log[^1] >= c0 + 3, $"{c0}: {string.Join(",", log)}");   // alter Takt: alle 2400 Ticks einer, je Typ bis 2
    }

    // ───────── B3: Händlerzuschuss ─────────

    [Fact]
    public void Haendlerzuschuss_FuelltBisZiel_KeinNeuesGeld()
    {
        var u = World();
        WelleLState.Of(u).Fund = 1_000_000f;
        var traders = u.ShipsById().Where(s => EndgameEconomy.IsFreeTrader(u, s)).ToList();
        Assert.NotEmpty(traders);
        foreach (var s in traders) s.Credits = 1200f;   // Median unter 2500 (Welle O: über 1500 → kein Zuschuss)
        float total0 = traders.Sum(s => s.Credits) + TraderFund.Balance(u);
        var ev = Capture(u);
        EndgameEconomy.Grants(u);
        var paid = ev.OfType<TraderGrantPaid>().ToList();
        Assert.NotEmpty(paid);
        Assert.True(paid.Sum(p => p.Amount) <= TraderGrantP.PerDay(u) + 1f);
        Assert.Equal(total0, traders.Sum(s => s.Credits) + TraderFund.Balance(u), 0);
        foreach (var p in paid) Assert.Equal(TraderGrantP.Target(u), u.Ships[p.Ship].Credits, 1);
        Assert.Equal(1300f, paid[0].Amount, 1);
        // Welle O: bei Median 1200 < 1500 nur bis 800 — die ärmsten hatten 1200, also nichts
        var v = World(r => { r.TraderGrantMedianP = 0f; r.TraderGrantPerDayP = 0f; r.TraderGrantTarget = 0f; r.TraderGrantRescueBelow = 0f; });
        WelleLState.Of(v).Fund = 1_000_000f;
        foreach (var s in v.ShipsById().Where(s => EndgameEconomy.IsFreeTrader(v, s))) s.Credits = 1200f;
        var ev2 = Capture(v);
        EndgameEconomy.Grants(v);
        Assert.Empty(ev2.OfType<TraderGrantPaid>());
        // Rettung: Median gut (5000), ein einzelner Händler knapp vor der Pleite wird trotzdem aufgefüllt
        u.Tick += u.Rules.DayTicks;
        foreach (var s in traders) s.Credits = 5000f;
        traders[0].Credits = 100f;
        ev.Clear();
        EndgameEconomy.Grants(u);
        var rescue = ev.OfType<TraderGrantPaid>().ToList();
        Assert.Single(rescue);
        Assert.Equal(traders[0].Id, rescue[0].Ship);
        Assert.Equal(TraderGrantP.Target(u), traders[0].Credits, 1);
    }

    // ───────── B4a: Behörden bleiben bei der Eingliederung ─────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Eingliederung_BehoerdenInSpielersektorenBleiben(bool rule)
    {
        var u = World(r => r.AnnexKeepsAuthorities = rule);
        var me = Me(u);
        // die Montan-Sektoren gehören dem Spieler, der Montanbund ist besiegt (Sitz im fremden Sektor)
        var sectors = u.Sectors.Values.Where(s => s.Owner == Montan).ToList();
        foreach (var s in sectors) s.Owner = me;
        var gov = Annexation.StationsOf(u, Montan).Where(st => u.StationTypes[st.TypeKey].Government is GovernmentKind.Headquarters or GovernmentKind.SectorHq).Select(st => st.Id).ToList();
        Assert.NotEmpty(gov);
        u.PlayerWallet.Credits = 50_000_000f;
        Assert.Null(Annexation.Issue(u, Montan));
        var ev = Capture(u);
        var res = CommsActions.Default().Execute(u, $"annex:{Montan.Value}");
        Assert.True(res.Success, res.Message);
        if (rule)
        {
            foreach (var id in gov) Assert.Equal(u.PlayerActor, u.Stations[id].Owner);
            foreach (var s in sectors) { Assert.Equal(me, s.Owner); Assert.True(SectorControl.HasAuthority(u, s, me), s.Name); }
            Assert.DoesNotContain(AnnexAuthority.Missing(u), s => sectors.Contains(s));
        }
        else
        {
            foreach (var id in gov) Assert.False(u.Stations.ContainsKey(id));
            var miss = AnnexAuthority.Missing(u);
            Assert.Contains(miss, s => sectors.Contains(s));
            Assert.Contains("ohne Behörde", AnnexAuthority.Line(u));
        }
    }

    [Fact]
    public void Hinweis_SektorOhneBehoerde_InDerMeldung()
    {
        var u = World();
        var me = Me(u);
        var sec = u.Sectors.Values.First(s => s.Owner.Value == 0 && !Bandits.HoldsSector(u, s));
        sec.Owner = me;
        Assert.Contains(sec.Name, AnnexAuthority.Line(u));
        Assert.Contains("Prestige erst nach Gründung", AnnexAuthority.Suffix(u));
        u.Rules.AnnexKeepsAuthorities = false;
        Assert.Equal("", AnnexAuthority.Suffix(u));
    }

    // ───────── B4b: Stationsausbau ─────────

    [Fact]
    public void Stationsausbau_ProduktionLagerHuelle()
    {
        var u = World();
        var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
        farm.Owner = u.PlayerActor;
        u.PlayerWallet.Credits = 50_000_000f;
        float hull0 = StationCombat.MaxHull(u, farm);
        var r = farm.Production[0];
        var outGood = r.Outputs.Keys.First();
        float tgt0 = farm.Stock(outGood).Target;
        float income0 = PlayerBuilding.IncomePerTick(u, farm, u.StationTypes[farm.TypeKey]);
        var actions = CommsActions.Default();
        Assert.True(actions.Execute(u, $"stationup:{farm.Id.Value}").Success);
        Assert.Equal(1f + u.Rules.StationUpgradeProductionP, StationUpgrades.Factor(u, farm), 4);
        Assert.Equal(tgt0, farm.Stock(outGood).Target, 2);   // Lagerziele bleiben (Marktpreis folgt Ziel ÷ Bestand)
        Assert.Equal(hull0 * (1f + u.Rules.StationUpgradeHullShare), StationCombat.MaxHull(u, farm), 2);
        Assert.Contains("Hülle", StationUpgrades.Preview(u, farm));
        Assert.True(actions.Execute(u, $"stationup:{farm.Id.Value}").Success);
        // keine Gelderzeugung: Grundeinnahme unverändert, ohne Zutaten kein Ausstoß
        Assert.Equal(income0, PlayerBuilding.IncomePerTick(u, farm, u.StationTypes[farm.TypeKey]), 4);
        foreach (var kv in r.Inputs) farm.Stock(kv.Key).Amount = 0f;
        farm.Stock(outGood).Amount = 0f;
        u.Tick = (u.Tick / r.TicksPerCycle + 1) * r.TicksPerCycle;
        new ProductionSystem().Step(u, 1);
        Assert.Equal(0f, farm.Stock(outGood).Amount, 4);
        // gehört die Station nicht mehr dem Spieler, gilt die Hülle wieder normal
        farm.Owner = (ActorId)Union;
        Assert.Equal(hull0, StationCombat.MaxHull(u, farm), 2);
    }

    // ───────── B5a: Koalitionszerfall ─────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Koalition_ZerfallNurNachHaltezeit_MeldungMitAnteil(bool rule)
    {
        var u = World(r => { if (!rule) r.CoalitionBreakTicks = 0; });
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 5_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        Assert.NotNull(CoalitionRules.Current(u));
        // kurz unter 30 %: drei der vier Sektoren weg
        var mine = u.Sectors.Values.Where(s => s.Owner == me).ToList();
        foreach (var s in mine.Skip(1)) s.Owner = new FactionId(0);
        var ev = Capture(u);
        CoalitionRules.Step(u);
        if (!rule) { Assert.Equal("share", ev.OfType<CoalitionDissolved>().Single().Reason); Assert.Contains("fiel unter", ev.OfType<CoalitionDissolved>().Single().Message); return; }
        Assert.NotNull(CoalitionRules.Current(u));
        Assert.NotNull(u.WelleP);
        // wieder darüber: die Haltezeit beginnt neu
        foreach (var s in mine) s.Owner = me;
        u.Tick += 100; CoalitionRules.Step(u);
        Assert.Equal(-1, u.WelleP!.CoalitionBelowSince);
        foreach (var s in mine.Skip(1)) s.Owner = new FactionId(0);
        u.Tick += 100; CoalitionRules.Step(u);
        u.Tick += u.Rules.CoalitionBreakTicks - 1; CoalitionRules.Step(u);
        Assert.NotNull(CoalitionRules.Current(u));
        // Speichern/Laden mitten in der Haltezeit bitgleich
        var copy = Roundtrip(u);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        Assert.Equal(u.WelleP.CoalitionBelowSince, copy.WelleP!.CoalitionBelowSince);
        u.Tick += 1; CoalitionRules.Step(u);
        var d = ev.OfType<CoalitionDissolved>().Single();
        Assert.Equal("share", d.Reason);
        Assert.Contains("jetzt", d.Message);
        Assert.Null(CoalitionRules.Current(u));
        Assert.Equal(-1, u.WelleP.CoalitionBelowSince);
        // der Grund „stale“ nennt weiter das Wachstum
        CoalitionRules.Dissolve(u, "stale");
    }

    [Fact]
    public void Koalition_StaleMeldung_NenntWachstum()
    {
        var u = World();
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 5_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        var ev = Capture(u);
        CoalitionRules.Dissolve(u, "stale");
        var d = ev.OfType<CoalitionDissolved>().Single();
        Assert.Contains("nicht gewachsen", d.Message);
        Assert.DoesNotContain("Sektoranteil", d.Message);
    }

    // ───────── B5d: Strafexpedition ─────────

    /// <summary>Ein echter Schuss des Spielers auf eine Banditenstation (Zoll in Abgrund) eröffnet die Belagerung ohne Verbrechen; ohne Regel ist es eins.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Strafexpedition_SchussAufBanditenwerk_OhneVerbrechen(bool rule)
    {
        var u = World(r => r.BanditPunitiveExpedition = rule);
        new SimulationRunner().Run(u, 60);
        var bf = u.NpcFactionIds().First(f => Bandits.IsEstablished(u, f));
        var target = u.StationsById().Where(st => st.Owner == (ActorId)bf && !st.IsBuildSite).OrderBy(st => u.StationTypes[st.TypeKey].Hideout ? 1 : 0).First();
        Assert.True(u.Sectors[target.Sector].Access.EntryLevel >= 1);
        var pos = target.Position + new Vec2(1f, 0f) * (target.Radius + 10f);
        var bastion = Make(u, "bastion", u.PlayerActor, ShipRole.Player, Controller.Player, target.Sector, pos);
        PlayerFleet.Activate(u, bastion, default);
        var ev = Capture(u);
        var slots = PlayerGunnery.WeaponSlots(u, bastion);
        float bearing = FiringArc.Bearing((target.Position - bastion.Position).Normalized());
        bool fired = false;
        foreach (var s in slots) fired |= PlayerGunnery.TryFireAtStation(u, bastion, s, target.Id, bearing).Result == GunResult.Fired;
        Assert.True(fired, "Schuss");
        Assert.NotNull(Siege.Of(u, target.Id));
        if (rule) Assert.DoesNotContain(ev.OfType<CrimeReported>(), c => c.Actor == u.PlayerActor);
        else Assert.Contains(ev.OfType<CrimeReported>(), c => c.Actor == u.PlayerActor);
    }
}
