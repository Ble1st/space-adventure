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
/// Welle L: Händlerfonds aus versickerten Sektorsteuern (freie Ersatzschiffe statt Spielerkasse), Fiskalbremse relativ zum Reichtum der KI-Fraktionen,
/// Revanche nur mit Flotte, Büros der KI in Sektoren des Spielers (kein Einfluss, Platzmiete, Ausweisen per Comms).
/// </summary>
public class WelleLTests
{
    /// <summary>Welle L zurücknehmen (Referenz-Hash-Tests; erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>).</summary>
    internal static void RevertWelleL(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.TraderFund = false;
        r.PlayerFiscalRelative = false;
        r.RevengeNeedsFleet = false;
        r.RevengeWarStrengthRatio = 0.15f;   // Welle-K-Wert (RevertWelleK setzt danach den Welle-J-Wert)
        r.OfficesInPlayerSectors = false;
        r.OfficeRentPerDay = 0f;
    }

    static readonly FactionId Union = new(1), Guild = new(2);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules!.InfluenceFullStations = 0;
        TuermeRaketenPolizeiTests.RevertTuermeRaketenPolizei(def);   // gesetzlose Ziele: ältere Wellen prüfen die alte Fahndungsregel
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 0f;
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

    static Station PlayerStation(Universe u, SectorId sector, string typeKey)
    {
        var sec = u.Sectors[sector];
        var t = u.StationTypes[typeKey];
        var spot = Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), t.Radius, t.Radius + 25f, 300f * MathF.Max(1f, sec.Scale))
            ?? throw new InvalidOperationException("kein Platz");
        var st = StationFactory.Create(u, u.NewStationId(), t, StationFactory.BuiltName(u, t, sector), sector, spot, u.PlayerActor);
        u.AddStation(st);
        return st;
    }

    static Sector TakeUnionSector(Universe u)
    {
        var sec = u.Sectors.Values.Where(s => s.Owner == Union).OrderBy(s => s.Id.Value).First();
        if (u.PlayerWallet.Credits < 50_000f) u.PlayerWallet.Credits = 50_000f;   // Behörden bezahlt (sonst unbezahlt = kein Einfluss)
        for (int i = 0; i < 8 && sec.Owner != Me(u); i++)
        {
            PlayerStation(u, sec.Id, "sector_hq");
            SectorControl.Update(u, sec);
        }
        Assert.Equal(Me(u), sec.Owner);
        return sec;
    }

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.TraderFund); Assert.False(c.PlayerFiscalRelative); Assert.False(c.RevengeNeedsFleet); Assert.False(c.OfficesInPlayerSectors); Assert.Equal(0f, c.OfficeRentPerDay);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.TraderFund); Assert.True(r.PlayerFiscalRelative); Assert.True(r.RevengeNeedsFleet); Assert.True(r.OfficesInPlayerSectors);
        Assert.Equal(0.35f, r.RevengeWarStrengthRatio); Assert.Equal(0.85f, r.TraderFundFloorShare); Assert.Equal(8f, r.PlayerFiscalRelFrom); Assert.Equal(25f, r.PlayerFiscalRelTo); Assert.True(r.OfficeRentPerDay > 0f);
        RevertWelleL(def);
        Assert.False(r.TraderFund); Assert.False(r.PlayerFiscalRelative); Assert.False(r.RevengeNeedsFleet); Assert.False(r.OfficesInPlayerSectors); Assert.Equal(0.15f, r.RevengeWarStrengthRatio);
    }

    /// <summary>Ohne Spielerreich ändert Welle L nichts: die Standardwelt mit und ohne die Regeln rechnet bitgleich.</summary>
    [Fact]
    public void NpcWelt_MitUndOhneWelleL_Bitgleich()
    {
        var on = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var off = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWelleL(off);
        off.Rules!.RevengeWarStrengthRatio = 0.35f;   // nur die neuen Schalter vergleichen
        var a = WorldBuilder.Build(on); var b = WorldBuilder.Build(off);
        new SimulationRunner().Run(a, 3000); new SimulationRunner().Run(b, 3000);
        a.Rules.TraderFund = b.Rules.TraderFund; a.Rules.PlayerFiscalRelative = b.Rules.PlayerFiscalRelative; a.Rules.RevengeNeedsFleet = b.Rules.RevengeNeedsFleet;
        a.Rules.OfficesInPlayerSectors = b.Rules.OfficesInPlayerSectors; a.Rules.OfficeRentPerDay = b.Rules.OfficeRentPerDay;
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    /// <summary>Sektorsteuer im Spielergebiet: was Anteil und Bremse nicht durchlassen, geht in den Fonds (Deckel), der Rest der Abgabe ist unverändert.</summary>
    [Fact]
    public void Fonds_NimmtVersickertenSteueranteil_MitDeckel()
    {
        var u = World();
        var sec = TakeUnionSector(u);
        var payer = u.ShipsById().First(s => s.IsEconomyAi && s.Owner == u.FreeActor);
        if (payer.Transit is not null) u.FinishTransit(payer);
        payer.Order = null;
        u.MoveShip(payer, sec.Id);
        payer.Credits = 1_000_000f;
        var ev = Capture(u);
        float before = payer.Credits;
        new UpkeepSystem().Step(u, 1);
        float tax = (before - u.Rules.ShipUpkeepPerTick - u.Rules.WealthTaxFree) * u.Rules.ShipWealthTax;   // Abgabe des Zahlers (gleich wie ohne Fonds)
        Assert.Equal(before - u.Rules.ShipUpkeepPerTick - tax, payer.Credits, 1);
        var dep = ev.OfType<TraderFundDeposited>().Single();
        float share = u.Rules.TaxToTreasuryShare;
        // Kasse unter der Bremse (Faktor 1): mindestens der Anteil dieses Zahlers; andere fremde Zahler im Sektor kommen dazu
        float mine = tax * share * (1f - u.Rules.PlayerSectorTaxShare);
        Assert.InRange(dep.Amount, mine - 0.01f, mine + 5f);
        Assert.Equal(dep.Amount, TraderFund.Balance(u), 2);
        // Deckel: voller Fonds nimmt nichts mehr, der Rest versickert wie bisher
        WelleLState.Of(u).Fund = u.Rules.TraderFundMax;
        ev.Clear();
        new UpkeepSystem().Step(u, 1);
        Assert.Empty(ev.OfType<TraderFundDeposited>());
        Assert.Equal(u.Rules.TraderFundMax, TraderFund.Balance(u));
        // Regel aus: nichts in den Fonds
        var off = World(r => r.TraderFund = false);
        var sec2 = TakeUnionSector(off);
        var p2 = off.ShipsById().First(s => s.IsEconomyAi && s.Owner == off.FreeActor);
        if (p2.Transit is not null) off.FinishTransit(p2);
        off.MoveShip(p2, sec2.Id); p2.Credits = 1_000_000f;
        new UpkeepSystem().Step(off, 1);
        Assert.Equal(0f, TraderFund.Balance(off));
    }

    /// <summary>
    /// Befund Welle K: fiel die Handelskapazität unter den Boden, hätte die Spielerfraktion (meiste Sektoren) den Notkauf aus der Spielerkasse bezahlt. Mit
    /// Fonds: freie Ersatzschiffe aus dem Fonds, die Spielerkasse bleibt unberührt.
    /// </summary>
    [Fact]
    public void Fonds_KauftFreienHaendler_WennSpielerFuehrt_NieAusDerSpielerkasse()
    {
        var u = World();
        foreach (var s in u.Sectors.Values.Where(s => s.Owner.Value != 0 && u.IsNpcFaction(s.Owner) && !Bandits.IsEstablished(u, s.Owner)).OrderBy(s => s.Id.Value).Take(6).ToList())
        {
            for (int i = 0; i < 8 && s.Owner != Me(u); i++) { PlayerStation(u, s.Id, "sector_hq"); SectorControl.Update(u, s); }
        }
        var trade = ShipJobs.Default.First(j => j.Role == ShipRole.Trader);
        // Händler bis unter den Boden entfernen
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role == ShipRole.Trader).ToList())
        {
            if (ShipJobs.UsedUnits(u, trade) < trade.Limit(u.Rules) * u.Rules.FleetTreasuryFloorShare * 0.8f) break;
            u.RemoveShip(s.Id, "test");
        }
        foreach (var s in u.Ships.Values.Where(s => s.IsEconomyAi)) s.Credits = 0f;   // kein Schiff kann kaufen
        u.PlayerWallet.Credits = 2_000_000f;
        WelleLState.Of(u).Fund = 100_000f;
        var ev = Capture(u);
        float usedBefore = ShipJobs.UsedUnits(u, trade);
        new FleetSystem().Step(u, 20);
        var bought = ev.OfType<TraderFundBought>().ToList();
        Assert.NotEmpty(bought);
        var ship = u.Ships[bought[0].Ship];
        Assert.Equal(u.FreeActor, ship.Owner);
        Assert.Equal(u.Rules.NewShipStartCredits, ship.Credits);
        Assert.Equal(2_000_000f, u.PlayerWallet.Credits);
        Assert.Equal(100_000f - bought.Sum(b => b.Cost), TraderFund.Balance(u), 1);   // je Aufgabe (Handel, Bergbau) höchstens ein Kauf
        Assert.True(ShipJobs.UsedUnits(u, trade) > usedBefore);
        // leerer Fonds: kein Kauf, und die Spielerkasse springt nicht ein
        WelleLState.Of(u).Fund = 0f;
        ev.Clear();
        new FleetSystem().Step(u, 20);
        Assert.Empty(ev.OfType<FleetShipBuilt>());
        Assert.Equal(2_000_000f, u.PlayerWallet.Credits);
    }

    /// <summary>
    /// Endspiel-Befund: keine Werft liefert ein vollständiges Modell (je Werft fehlt ein Modul) — dann kauft der Fonds wie die alte Bausatz-Kopie das
    /// Einheitsmodell aus einem Bausatz zur Pauschale (Werft bekommt <see cref="EconomyRules.NewShipCost"/>).
    /// </summary>
    [Fact]
    public void Fonds_OhneVollstaendigesModell_KauftAusDemBausatz()
    {
        var u = World();
        foreach (var s in u.Sectors.Values.Where(s => s.Owner.Value != 0 && u.IsNpcFaction(s.Owner) && !Bandits.IsEstablished(u, s.Owner)).OrderBy(s => s.Id.Value).Take(6).ToList())
            for (int i = 0; i < 8 && s.Owner != Me(u); i++) { PlayerStation(u, s.Id, "sector_hq"); SectorControl.Update(u, s); }
        var trade = ShipJobs.Default.First(j => j.Role == ShipRole.Trader);
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role == ShipRole.Trader).ToList())
        {
            if (ShipJobs.UsedUnits(u, trade) < trade.Limit(u.Rules) * 0.5f) break;
            u.RemoveShip(s.Id, "test");
        }
        foreach (var s in u.Ships.Values.Where(s => s.IsEconomyAi)) s.Credits = 0f;
        // alle Module aus allen Lagern: kein vollständiges Modell lieferbar, Bausätze bleiben
        foreach (var st in u.Stations.Values)
            foreach (var (g, e) in st.Market)
                if (u.Goods.TryGetValue(g, out var gd) && gd.Category == "module") e.Amount = 0f;
        WelleLState.Of(u).Fund = 100_000f;
        var ev = Capture(u);
        new FleetSystem().Step(u, 20);
        var buy = ev.OfType<TraderFundBought>().FirstOrDefault(b => b.Job == trade.Key);
        Assert.NotNull(buy);
        var built = ev.OfType<FleetShipBuilt>().First(b => b.Ship == buy!.Ship);
        Assert.False(built.WithModules);
        Assert.Equal(u.Rules.NewShipCost, built.Price);
        Assert.Equal(u.Rules.NewShipCost + u.Rules.NewShipStartCredits, buy!.Cost);
        Assert.Equal(u.FreeActor, u.Ships[buy.Ship].Owner);
    }

    /// <summary>Relative Fiskalbremse: Schwellen = Faktor × max(reichste KI-Kasse, Zielkasse der KI); ohne KI-Fraktion die festen Schwellen.</summary>
    [Fact]
    public void Fiskalbremse_RelativZurReichstenFraktion()
    {
        var u = World();
        u.Actors[Union].Treasury.Credits = 2_000_000f;   // weit über der Zielkasse
        var (from, to, re) = PlayerFiscalReference.Thresholds(u);
        Assert.NotNull(re);
        Assert.Equal(Union, re!.Value.Richest);
        Assert.Equal(2_000_000f * 8f, from, 0);
        Assert.Equal(2_000_000f * 25f, to, 0);
        u.PlayerWallet.Credits = 15_000_000f; Assert.Equal(1f, PlayerFiscal.Factor(u));
        u.PlayerWallet.Credits = (from + to) / 2f; Assert.Equal(0.5f, PlayerFiscal.Factor(u), 2);
        Assert.Contains("reichste Fraktion", PlayerFiscal.Line(u));
        // arme Fraktionen: die Zielkasse der KI hält den Bezug
        foreach (var f in u.NpcFactionIds()) u.Actors[f].Treasury.Credits = 10f;
        var (from2, _, re2) = PlayerFiscalReference.Thresholds(u);
        Assert.True(re2!.Value.Target > 10f);
        Assert.Equal(re2.Value.Target * 8f, from2, 0);
        Assert.Contains("Zielkasse", PlayerFiscal.Line(u));
        // Regel aus: feste Schwellen
        u.Rules.PlayerFiscalRelative = false;
        u.PlayerWallet.Credits = u.Rules.PlayerFiscalBrakeFrom - 1f; Assert.Equal(1f, PlayerFiscal.Factor(u));
        u.PlayerWallet.Credits = u.Rules.PlayerFiscalBrakeTo + 1f; Assert.Equal(0f, PlayerFiscal.Factor(u));
        u.Rules.PlayerFiscalRelative = true;
        // ohne KI-Fraktion: feste Schwellen
        foreach (var f in u.NpcFactionIds().ToList()) WelleIState.Of(u).Dissolved.Add(f.Value);
        var (from3, to3, re3) = PlayerFiscalReference.Thresholds(u);
        Assert.Null(re3);
        Assert.Equal(u.Rules.PlayerFiscalBrakeFrom, from3); Assert.Equal(u.Rules.PlayerFiscalBrakeTo, to3);
        Assert.Contains("feste Schwelle", PlayerFiscal.Line(u));
    }

    /// <summary>Revanche nur mit Flotte: ohne kampffähiges Schiff und ohne Geld für eines keine Erklärung; mit Polizeischiff schon.</summary>
    [Fact]
    public void Revanche_NurMitKampffaehigerFlotte()
    {
        var u = World();
        WelleJState.Of(u).Grievance[Union.Value] = 2f;
        u.Rules.RevengeWarStrengthRatio = 0f;
        u.Actors[Union].Treasury.Credits = FactionViability.ReserveOf(u, u.Actors[Union]) + u.Rules.WarChest + 1000f;   // Kriegskasse, aber kein Geld für ein Schiff
        Assert.True(RevengeFleet.HasCombatShip(u, Union));
        Assert.Null(RevengeWar.Issue(u, Union));
        foreach (var s in u.ShipsById().Where(s => (ThreatMap.IsPolice(s) || Wars.IsWarship(s)) && u.FactionOf(s) == Union).ToList()) s.Hull = 1f;   // alle zerschossen
        Assert.False(RevengeFleet.HasCombatShip(u, Union));
        Assert.False(RevengeFleet.CanBuy(u, Union));
        Assert.Equal("Keine kampffähige Flotte.", RevengeWar.Issue(u, Union));
        u.Actors[Union].Treasury.Credits = 5_000_000f;   // kann ein Schiff kaufen
        Assert.True(RevengeFleet.CanBuy(u, Union));
        Assert.Null(RevengeWar.Issue(u, Union));
        u.Actors[Union].Treasury.Credits = FactionViability.ReserveOf(u, u.Actors[Union]) + u.Rules.WarChest + 1000f;
        u.Rules.RevengeNeedsFleet = false;
        Assert.Null(RevengeWar.Issue(u, Union));
        // Standardwelt: Verhältnis 0,35
        Assert.Equal(0.35f, World().Rules.RevengeWarStrengthRatio);
    }

    static (Universe u, Sector sec, Station office) OfficeInPlayerSector(Action<EconomyRules>? tweak = null)
    {
        var u = World(tweak);
        var sec = TakeUnionSector(u);
        u.Actors[Guild].Treasury.Credits = 5_000_000f;
        // drei Gildenschiffe handeln in den Spielersektor (Auslöser der Gründung)
        var target = u.Stations.Values.Where(st => st.Sector == sec.Id && !st.IsBuildSite && st.Market.Count > 0).OrderBy(st => st.Id.Value).First();
        foreach (var s in u.ShipsById().Where(s => s.IsEconomyAi && s.Role == ShipRole.Trader).Take(3).ToList())
        {
            s.Owner = (ActorId)Guild;
            s.Order = new TradeOrder(target.Id, target.Id, target.Market.Keys.First());
        }
        var ev = Capture(u);
        new OfficeSystem().Step(u, OfficeSystem.Interval);
        var founded = ev.OfType<OfficeFounded>().FirstOrDefault(o => o.Sector == sec.Id);
        Assert.NotNull(founded);
        return (u, sec, u.Stations[founded!.Station]);
    }

    /// <summary>KI-Fraktion gründet ein Büro im Spielersektor; es zählt keinen Einfluss (kippt den Sektor nie), zahlt Platzmiete; ohne Regel kein Büro.</summary>
    [Fact]
    public void Buero_ImSpielersektor_OhneEinfluss_MitMiete()
    {
        var (u, sec, office) = OfficeInPlayerSector();
        Assert.Equal(Guild, u.FactionOf(office.Owner));
        Assert.True(PlayerHostOffices.IsForeignOffice(u, office));
        var inf = SectorControl.Compute(u, sec);
        Assert.Equal(0f, inf.Shares.GetValueOrDefault(Guild));
        Assert.Equal(Me(u), sec.Owner);
        // auch viele Büros kippen den Sektor nicht
        for (int i = 0; i < 5; i++) Offices.Build(u, (ActorId)Guild, Offices.OfficeType(u)!, sec, FirmSeats.Spot(u, sec, Offices.OfficeType(u)!, (ActorId)Guild)!.Value, 0f);
        SectorControl.Update(u, sec);
        Assert.Equal(Me(u), sec.Owner);
        // Platzmiete an der Tagesgrenze
        var ev = Capture(u);
        float w0 = u.PlayerWallet.Credits, g0 = u.Actors[Guild].Treasury.Credits;
        int day = u.Rules.DayTicks;
        u.Tick = (u.Tick / day + 1) * day;
        new WelleLSystem().Step(u, WelleLSystem.Interval);
        int n = PlayerHostOffices.Foreign(u).Count;
        Assert.Equal(n, ev.OfType<OfficeRentPaid>().Count());
        Assert.Equal(w0 + n * u.Rules.OfficeRentPerDay, u.PlayerWallet.Credits, 1);
        Assert.Equal(g0 - n * u.Rules.OfficeRentPerDay, u.Actors[Guild].Treasury.Credits, 1);
        // Gründer kann nicht zahlen → Büros schließen
        u.Actors[Guild].Treasury.Credits = 0f;
        u.Tick += day;
        new WelleLSystem().Step(u, WelleLSystem.Interval);
        Assert.Empty(PlayerHostOffices.Foreign(u));
        // Regel aus: keine Gründung im Spielersektor
        var off = World(r => r.OfficesInPlayerSectors = false);
        var sec2 = TakeUnionSector(off);
        Assert.NotNull(Offices.HostIssue(off, sec2, (ActorId)Guild));
    }

    /// <summary>Zustimmung des Spielers: Krieg, Fehde, Beziehung, Sperre gegen den Gründer verweigern — ein bestehendes Büro schließt dann.</summary>
    [Fact]
    public void Buero_Zustimmung_KriegSchliesst()
    {
        var (u, sec, office) = OfficeInPlayerSector();
        Assert.Null(PlayerHostOffices.HostIssue(u, sec, office.Owner));
        Relations.Set(u, (ActorId)Me(u), (ActorId)Guild, -0.5f);
        Assert.Contains("Beziehung", PlayerHostOffices.HostIssue(u, sec, office.Owner));
        Relations.Set(u, (ActorId)Me(u), (ActorId)Guild, 0.3f);
        Wars.Declare(u, Guild, Me(u));
        Assert.Contains("Krieg", PlayerHostOffices.HostIssue(u, sec, office.Owner));
        var ev = Capture(u);
        new WelleLSystem().Step(u, WelleLSystem.Interval);
        Assert.False(u.Stations.ContainsKey(office.Id));
        Assert.Contains(ev.OfType<OfficeClosed>(), c => c.Station == office.Id && c.Reason == "player_host");
    }

    /// <summary>Ausweisen per Comms: kein Erlös, kleiner Beziehungsverlust, Sperre — in der Sperrzeit keine neue Gründung im selben Sektor; strenge Schlüssel.</summary>
    [Fact]
    public void Buero_AusweisenPerComms()
    {
        var (u, sec, office) = OfficeInPlayerSector();
        var comms = CommsActions.Default();
        string key = $"officeexpel:{office.Id.Value}";
        Assert.Contains(key, OfficeExpelAction.KeysFor(u, Guild));
        Assert.True(comms.Preview(u, key).Possible);
        Assert.False(comms.Execute(u, "officeexpel:x").Success);
        Assert.False(comms.Execute(u, "officeexpel:999999").Success);
        float rel0 = Relations.Effective(u, (ActorId)Guild, u.PlayerActor);
        float w0 = u.PlayerWallet.Credits;
        var ev = Capture(u);
        var res = comms.Execute(u, key);
        Assert.True(res.Success, res.Message);
        Assert.False(u.Stations.ContainsKey(office.Id));
        Assert.Contains(ev.OfType<OfficeClosed>(), c => c.Reason == "expelled");
        Assert.Contains(ev.OfType<StationDeparted>(), d => d.Station == office.Id && d.Reason == DepartureReason.Sold);
        Assert.Equal(rel0 - u.Rules.OfficeExpelRelationLoss, Relations.Effective(u, (ActorId)Guild, u.PlayerActor), 3);
        Assert.Equal(w0, u.PlayerWallet.Credits);
        Assert.Contains("Ausgewiesen", PlayerHostOffices.HostIssue(u, sec, (ActorId)Guild));
        Assert.False(comms.Execute(u, key).Success);   // weg
        // Sperre: keine neue Gründung im selben Sektor
        u.Actors[Guild].LastFoundTick = 0;
        var ev2 = Capture(u);
        new OfficeSystem().Step(u, OfficeSystem.Interval);
        Assert.DoesNotContain(ev2.OfType<OfficeFounded>(), o => o.Sector == sec.Id);
        // nach der Sperre wieder erlaubt
        u.Tick += u.Rules.OfficeExpelBanTicks + 1;
        Assert.Null(PlayerHostOffices.HostIssue(u, sec, (ActorId)Guild));
    }

    /// <summary>Fonds und Büro-Sperren überleben Speichern/Laden bitgleich, auch beim Weiterrechnen.</summary>
    [Fact]
    public void SpeichernLaden_Bitgleich()
    {
        var (u, sec, office) = OfficeInPlayerSector();
        WelleLState.Of(u).Fund = 12_345f;
        CommsActions.Default().Execute(u, $"officeexpel:{office.Id.Value}");
        var back = Roundtrip(u);
        Assert.Equal(12_345f, TraderFund.Balance(back));
        Assert.Single(back.WelleL!.OfficeBans);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(back));
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(back, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(back));
    }
}
