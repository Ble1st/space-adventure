using SpaceSim.Core.Comms;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Welle R: Nachbesserungen nach den Spieltests 63–65 (ehrlicher und lohnender Ausbau, Schürfer-Fondskauf, Koalition schont Freunde, Besitzer/Verbrechen am Stationsangriff, Bandenkasse ohne Sitz).</summary>
public class WelleRTests
{
    /// <summary>Welle R zurücknehmen (erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleR(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.StationUpgradeHonest = false; r.StationUpgradeMaintenanceCut = 0f;
        r.TraderFundMineFloorShare = 0f; r.TraderFundMineNeedsWork = false;
        r.CoalitionSparesFriends = false; r.BanditNoTaxWithoutSeat = false;
    }

    static readonly FactionId Union = new(1), Guild = new(2), Montan = new(3);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.InfluenceFullStations = 0;
        TuermeRaketenPolizeiTests.RevertTuermeRaketenPolizei(def);   // gesetzlose Ziele: diese Welle prüft die Fahndung der alten Regel (TuermeRaketenPolizeiTests: eigens an)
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

    static void Friendly(Universe u, FactionId f, float rel)
    {
        Relations.Set(u, (ActorId)f, u.PlayerActor, rel);
        Relations.Set(u, u.PlayerActor, (ActorId)f, rel);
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

    // ───────── Schalter ─────────

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.StationUpgradeHonest || c.TraderFundMineNeedsWork || c.CoalitionSparesFriends || c.BanditNoTaxWithoutSeat);
        Assert.Equal(0f, c.StationUpgradeMaintenanceCut); Assert.Equal(0f, c.TraderFundMineFloorShare);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.StationUpgradeHonest && r.TraderFundMineNeedsWork && r.CoalitionSparesFriends && r.BanditNoTaxWithoutSeat);
        Assert.True(r.StationUpgradeMaintenanceCut > 0f && r.TraderFundMineFloorShare > 0f && r.TraderFundMineFloorShare < r.TraderFundFloorShare);
        RevertWelleR(def);
        Assert.False(r.StationUpgradeHonest || r.TraderFundMineNeedsWork || r.CoalitionSparesFriends || r.BanditNoTaxWithoutSeat);
        Assert.Equal(0f, r.StationUpgradeMaintenanceCut);
    }

    /// <summary>Ohne Spieler ändert Welle R nichts: die Standardwelt rechnet mit und ohne die Regeln bitgleich.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleR_Bitgleich()
    {
        var on = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var off = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleR(off);
        var a = WorldBuilder.Build(on); var b = WorldBuilder.Build(off);
        new SimulationRunner().Run(a, 3000); new SimulationRunner().Run(b, 3000);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    // ───────── R1: Ausbau ehrlich und lohnend ─────────

    static Station PlayerFarm(Universe u)
    {
        var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
        farm.Owner = u.PlayerActor;
        u.PlayerWallet.Credits = 50_000_000f;
        return farm;
    }

    /// <summary>Pausiert die Station (Lager voll) oder fehlen Zutaten, verspricht die Anzeige keinen Mehrabsatz — die Welle-Q-Schätzung hätte es getan.</summary>
    [Fact]
    public void Ausbau_Anzeige_EhrlichBeiBegrenztemAbsatz()
    {
        var u = World();
        var farm = PlayerFarm(u);
        // läuft voll: Mehrabsatz wie die Schätzung
        farm.Activity = 1f; farm.Starved = 0f;
        var (gain, limit) = StationUpgradeR.SalesGain(u, farm);
        Assert.Null(limit);
        Assert.Equal(StationUpgradeCosts.NextGainPerHour(u, farm), gain, 1);
        // pausiert 40 %: Absatz begrenzt, kein versprochener Mehrertrag (Welle Q sagte trotzdem > 0)
        farm.Activity = 0.6f; farm.Starved = 0f;
        Assert.True(StationUpgradeCosts.NextGainPerHour(u, farm) > 0f);
        (gain, limit) = StationUpgradeR.SalesGain(u, farm);
        Assert.Equal(0f, gain);
        Assert.Contains("Absatz begrenzt", limit);
        Assert.Contains("Absatz begrenzt", StationUpgradeCosts.NextLine(u, farm));
        Assert.Contains("Wartung", StationUpgradeCosts.NextLine(u, farm));
        // Zutaten fehlen
        farm.Activity = 0.4f; farm.Starved = 0.5f;
        Assert.Contains("Zutaten fehlen", StationUpgradeR.SalesGain(u, farm).Limit);
        // steht
        farm.Activity = 0f; farm.Starved = 0f;
        Assert.Contains("steht", StationUpgradeR.SalesGain(u, farm).Limit);
        // die Anzeige nennt trotzdem die Amortisation aus der Wartungsersparnis
        Assert.True(StationUpgradeR.NextSavingPerHour(u, farm) > 0f);
        Assert.Contains("amortisiert", StationUpgradeCosts.NextLine(u, farm));
        Assert.Contains("unabhängig vom Absatz", StationUpgrades.Preview(u, farm));
        // jede kürzere Form ist kürzer
        var forms = StationUpgradeR.NextLines(u, farm);
        Assert.Equal(3, forms.Count);
        Assert.True(forms[0].Length > forms[1].Length && forms[1].Length > forms[2].Length);
        // Regel aus: Welle Q (Obergrenze)
        u.Rules.StationUpgradeHonest = false; u.Rules.StationUpgradeMaintenanceCut = 0f;
        farm.Activity = 0.6f;
        Assert.DoesNotContain("Absatz begrenzt", StationUpgradeCosts.NextLine(u, farm));
    }

    /// <summary>R1b: Ausbau senkt den Instandhaltungsbedarf eigener Wirtschaftsstationen — fremde und nicht ausgebaute bleiben bei 1.</summary>
    [Fact]
    public void Ausbau_SenktInstandhaltung_NurEigeneAusgebaute()
    {
        var u = World();
        var farm = PlayerFarm(u);
        var t = u.StationTypes[farm.TypeKey];
        float need0 = Maintenance.NeedFor(u, farm, t).Sum(x => x.PerDay);
        Assert.Equal(1f, StationUpgradeR.MaintenanceFactor(u, farm));
        for (int i = 0; i < 2; i++) Assert.True(CommsActions.Default().Execute(u, $"stationup:{farm.Id.Value}").Success);
        Assert.Equal(1f - 2f * u.Rules.StationUpgradeMaintenanceCut, StationUpgradeR.MaintenanceFactor(u, farm), 4);
        Assert.Equal(need0 * (1f - 2f * u.Rules.StationUpgradeMaintenanceCut), Maintenance.NeedFor(u, farm, t).Sum(x => x.PerDay), 3);
        // gehört die Station nicht mehr dem Spieler, gilt der Faktor nicht
        var npc = u.StationsById().First(s => s.TypeKey == "farm" && s.Id != farm.Id && !s.IsBuildSite);
        Assert.Equal(1f, StationUpgradeR.MaintenanceFactor(u, npc));
        farm.Owner = (ActorId)Union;
        Assert.Equal(1f, StationUpgradeR.MaintenanceFactor(u, farm));
    }

    /// <summary>
    /// R1b, Missbrauch: der Ausbau schöpft kein Geld. Zwei gleiche Welten mit gefülltem Instandhaltungslager, in einer ist die Farm auf Stufe 3: dort werden
    /// 30 % weniger Material verbraucht und die Spielerkasse erstattet entsprechend weniger — die Kasse sinkt in beiden Welten (keine Einnahme), nur langsamer.
    /// </summary>
    [Fact]
    public void Ausbau_Wartungsersparnis_IstNurEingesparteAusgabe()
    {
        (float used, float wallet) Run(bool up)
        {
            var u = World();
            var farm = PlayerFarm(u);
            if (up) WelleOState.Of(u).Upgrades[farm.Id.Value] = 3;
            var need = Maintenance.NeedPerDay(u, u.StationTypes[farm.TypeKey]);
            foreach (var (g, _) in need) farm.Stock(g).Amount = 1000f;
            float stock0 = need.Sum(x => farm.Stock(x.Good).Amount), w0 = u.PlayerWallet.Credits;
            var ms = new MaintenanceSystem();
            for (int i = 0; i < 48; i++) { u.Tick += 50; ms.Step(u, 50); }
            return (stock0 - need.Sum(x => farm.Stock(x.Good).Amount), u.PlayerWallet.Credits - w0);
        }
        var full = Run(false); var cut = Run(true);
        Assert.True(full.used > 0f && full.wallet < 0f, $"ohne Ausbau Verbrauch {full.used:0.0}, Kasse {full.wallet:0}");
        Assert.Equal(full.used * (1f - 3f * 0.1f), cut.used, 1);
        Assert.True(cut.wallet < 0f && cut.wallet > full.wallet, $"Kasse mit Ausbau {cut.wallet:0} gegen {full.wallet:0}");
    }

    // ───────── R2: Schürfer aus dem Fonds ─────────

    static Universe FundWorld(Action<EconomyRules>? tweak = null)
    {
        var u = World(tweak);
        WelleLState.Of(u).Fund = 2_000_000f;
        foreach (var f in u.NpcFactionIds()) u.Actors[(ActorId)f].Treasury.Credits = 0f;   // keine KI-Fraktion kann zahlen: der Fonds springt ein
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role is ShipRole.Miner or ShipRole.Trader)) { s.Credits = 100f; s.IdleSince = -1; }
        return u;
    }

    static IShipJob Mine => ShipJobs.Default.First(j => j.Role == ShipRole.Miner);

    static void ShrinkMiners(Universe u, float toUnits)
    {
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role == ShipRole.Miner).ToList())
        {
            if (ShipJobs.UsedUnits(u, Mine) <= toUnits) break;
            Departures.RemoveShip(u, s, DepartureReason.Sold, "test");
        }
    }

    /// <summary>Der Fonds kauft Schürfer unter dem Schürferboden; zwischen Schürfer- und Händlerboden nur ohne die Regel.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fonds_KauftSchuerfer_UnterEigenemBoden(bool rule)
    {
        var u = FundWorld(r => { if (!rule) { r.TraderFundMineFloorShare = 0f; r.TraderFundMineNeedsWork = false; } });
        float limit = Mine.Limit(u.Rules);
        // zwischen den Böden (60 % … 85 % der Grenze)
        ShrinkMiners(u, limit * 0.8f);
        float used = ShipJobs.UsedUnits(u, Mine);
        Assert.InRange(used, limit * 0.6f, limit * 0.85f);
        Assert.Equal(rule ? 0.6f : u.Rules.TraderFundFloorShare, MineFundR.FloorShare(u, Mine), 3);
        var ev = Capture(u);
        new FleetSystem().Step(u, 1);
        Assert.Equal(!rule, ev.OfType<TraderFundBought>().Any(b => b.Job == "mine"));
        // tief unter dem Boden kauft der Fonds auch mit der Regel
        ShrinkMiners(u, limit * 0.4f);
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role == ShipRole.Miner)) s.IdleSince = -1;
        ev.Clear();
        new FleetSystem().Step(u, 1);
        Assert.Contains(ev.OfType<TraderFundBought>(), b => b.Job == "mine");
    }

    /// <summary>Liegt ein Schürfer untätig (auch ein armer), kauft der Fonds keinen weiteren — der fände auch nichts.</summary>
    [Fact]
    public void Fonds_KeinSchuerferKauf_SolangeEinerUntaetigLiegt()
    {
        var u = FundWorld();
        ShrinkMiners(u, Mine.Limit(u.Rules) * 0.4f);
        var idle = u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Miner);
        u.Tick += 5000;
        if (idle.Transit is not null) u.FinishTransit(idle);
        idle.Order = null; idle.IdleSince = u.Tick - u.Rules.ExpandIdleTicks - 1; idle.Credits = 300f;   // arm (unter dem Startkapital), aber nicht pleite
        Assert.True(MineFundR.Blocks(u, Mine, 0));
        var ev = Capture(u);
        new FleetSystem().Step(u, 1);
        Assert.DoesNotContain(ev.OfType<TraderFundBought>(), b => b.Job == "mine");
        u.Rules.TraderFundMineNeedsWork = false;
        Assert.False(MineFundR.Blocks(u, Mine, 0));
    }

    // ───────── R3: Koalition schont Freunde ─────────

    /// <summary>Eine Fraktion mit Beziehung ≥ Vertragsschwelle (beidseitig) tritt nicht bei; bleiben weniger als zwei, entsteht keine Koalition.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Koalition_FreundTrittNichtBei(bool rule)
    {
        var u = World(r => r.CoalitionSparesFriends = rule);
        GivePlayer(u, 4);
        Friendly(u, Guild, TreatyP.MinRelation(u));
        CoalitionRules.Step(u);
        var c = CoalitionRules.Current(u)!;
        Assert.NotNull(c);
        Assert.Equal(!rule, c.Members.Contains(Guild.Value));
        Assert.Contains(Union.Value, c.Members);
        if (rule) Assert.Contains("bleiben neutral", CoalitionRules.StatusLine(u));
        // zwei Freunde: nur ein Mitglied bliebe — keine Koalition (mit Regel)
        var u2 = World(r => r.CoalitionSparesFriends = rule);
        GivePlayer(u2, 4);
        Friendly(u2, Guild, 0.6f); Friendly(u2, Montan, 0.5f);
        CoalitionRules.Step(u2);
        Assert.Equal(rule, CoalitionRules.Current(u2) is null);
    }

    /// <summary>Wird ein Mitglied zum Freund, verlässt es die Koalition (sie zerfällt bei zu wenigen Mitgliedern) und erklärt keinen Koalitionskrieg.</summary>
    [Fact]
    public void Koalition_MitgliedWirdFreund_ScheidetAus_KeinKrieg()
    {
        var u = World();
        var me = Me(u);
        foreach (var f in new[] { Union, Guild, Montan }) u.Actors[f].Treasury.Credits = 2_000_000f;
        u.PlayerWallet.Credits = 2_000_000f;
        GivePlayer(u, 4);
        CoalitionRules.Step(u);
        var c = CoalitionRules.Current(u)!;
        Assert.Equal(3, c.Members.Count);
        Friendly(u, Union, 0.45f); Friendly(u, Montan, 0.5f);
        u.Tick += u.Rules.CoalitionDeclareDelayTicks;
        var ev = Capture(u);
        CoalitionRules.Step(u);
        Assert.Null(CoalitionRules.Current(u));   // nur die Gilde bliebe
        Assert.Single(ev.OfType<CoalitionDissolved>());
        Assert.Empty(ev.OfType<CoalitionWarDeclared>());
        Assert.False(Wars.AtWar(u, Union, me) || Wars.AtWar(u, Montan, me));
    }

    // ───────── R4: Besitzer und Verbrechen am Stationsangriff ─────────

    /// <summary>Eine Firmenstation im Bandensektor: Besitzer „Firma“, Angriff ist ein Verbrechen (dieselbe Regel wie die Fahndung); die Bandenstation straflos.</summary>
    [Fact]
    public void Angriff_Firmenstation_IstVerbrechen_BandenstationStraflos()
    {
        var u = World();
        new SimulationRunner().Run(u, 60);
        var bf = u.NpcFactionIds().First(f => Bandits.IsEstablished(u, f));
        var works = u.StationsById().First(st => st.Owner == (ActorId)bf && !st.IsBuildSite && !u.StationTypes[st.TypeKey].Hideout);
        Assert.True(BanditPunitive.Allowed(u, (ActorId)bf));
        Assert.Equal(AttackVerdict.Kind.Punitive, AttackVerdict.Of(u, works));
        Assert.Contains("straflos", AttackVerdict.Lines(u, works)[0]);
        Assert.Contains("Banditen", AttackVerdict.OwnerLabel(u, works.Owner));
        // eine Firma (Mitglied der Bande) übernimmt die Station
        var trader = u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Trader && s.Owner == u.FreeActor);
        var firm = ActorRules.Promote(u, trader);
        u.Actors[firm].Membership = bf;
        StationOwnership.Transfer(u, works, firm, "test");
        Assert.Equal(AttackVerdict.Kind.Crime, AttackVerdict.Of(u, works));
        Assert.True(AttackVerdict.Crime(u, works));
        var label = AttackVerdict.OwnerLabel(u, firm);
        Assert.Contains("Firma", label); Assert.Contains("Mitglied", label);
        Assert.Contains("Verbrechen", AttackVerdict.Sentence(u, works));
        // dieselbe Regel wie die Fahndung: ReportAssault meldet ein Verbrechen
        var ev = Capture(u);
        Wanted.ReportAssault(u, u.PlayerActor, works.Sector, works.Owner, "assault_station");
        Assert.Contains(ev.OfType<CrimeReported>(), c => c.Actor == u.PlayerActor);
        // Krieg mit dem Besitzer: straflos
        var union = u.StationsById().First(st => st.Owner == (ActorId)Union && !st.IsBuildSite);
        Assert.Equal(AttackVerdict.Kind.Crime, AttackVerdict.Of(u, union));
        Wars.Declare(u, Me(u), Union);
        Assert.Equal(AttackVerdict.Kind.War, AttackVerdict.Of(u, union));
    }

    /// <summary>Die Comms-Vorschau des Vertrags nennt das wirklich geltende Stärkeverhältnis (Welle P), nicht das alte Welle-O-Verhältnis.</summary>
    [Fact]
    public void Vertrag_Vorschau_NenntGeltendenFaktor()
    {
        var u = World();
        string pre = TreatyAnnex.Preview(u, Montan);
        Assert.Contains($"nötig das {TreatyP.Ratio(u):0.#}-fache", pre);
        Assert.NotEqual(u.Rules.TreatyStrengthRatio, TreatyP.Ratio(u));
    }

    // ───────── R5: Bandenkasse ohne Sitz ─────────

    /// <summary>Ohne Sitz bekommt die Bande keine Steuern ihrer Mitgliedsfirma mehr (Befund Test 65: 3 704 → 1,3 Mio. Cr); mit Sitz unverändert.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Bande_OhneSitz_KeineSteuern(bool rule)
    {
        var u = World(r => r.BanditNoTaxWithoutSeat = rule);
        var bf = u.NpcFactionIds().First(f => Bandits.IsEstablished(u, f));
        var trader = u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Trader && s.Owner == u.FreeActor);
        var firm = ActorRules.Promote(u, trader);
        u.Actors[firm].Membership = bf;
        trader.Credits = 200_000f;
        var band = u.Actors[(ActorId)bf];
        // mit Sitz: Steuer geht an die Bande
        Assert.Equal(bf, UpkeepSystem.TaxAuthority(u, trader));
        foreach (var st in u.StationsById().Where(st => st.Owner == (ActorId)bf).ToList()) Departures.RemoveStation(u, st, DepartureReason.Destroyed, "test");
        Assert.Null(Bandits.Seat(u, (ActorId)bf));
        float before = band.Treasury.Credits;
        new UpkeepSystem().Step(u, 50);
        if (rule)
        {
            Assert.Null(UpkeepSystem.TaxAuthority(u, trader));
            Assert.Equal(before, band.Treasury.Credits, 1);
        }
        else
        {
            Assert.Equal(bf, UpkeepSystem.TaxAuthority(u, trader));
            Assert.True(band.Treasury.Credits > before);
        }
    }
}
