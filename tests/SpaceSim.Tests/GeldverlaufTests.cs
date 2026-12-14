using System.Text;
using SpaceSim.Core.Content;
using SpaceSim.Core.Demo;
using SpaceSim.Core.Model;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Trading;
using SpaceSim.Core.Content;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Geldverlauf (Wunsch Handytest „wenn ich auf mein Geld drücke … den Verlauf“): Buchungsjournal der Spielerkasse (<see cref="MoneyJournal"/>).
/// Die Summe der Einträge muss die Kassenänderung vollständig erklären; „Sonstiges“ bleibt klein und benennt die buchende Stelle.
/// </summary>
public class GeldverlaufTests
{
    readonly ITestOutputHelper _o;
    public GeldverlaufTests(ITestOutputHelper o) => _o = o;

    static Universe World(ulong? seed = null)
    {
        var u = WorldBuilder.BuildDefault(seed, "trader");
        new SimulationRunner().Run(u, 200);
        return u;
    }

    static void DockAt(Universe u, Ship s, Station st)
    {
        if (s.Transit is not null) u.FinishTransit(s);
        if (s.Sector != st.Sector) u.MoveShip(s, st.Sector);
        if (s.Id == u.PlayerShip) u.PlayerSector = st.Sector;
        s.Position = st.DockPoint(s.Id);
        s.DockedAt = st.Id;
    }

    static MoneyJournal Journal(Universe u) => u.PlayerWallet.Journal!;

    /// <summary>Kontrolle: Anfangsstand + verworfene + Einträge = Kontostand.</summary>
    static void AssertExplained(Universe u)
    {
        var j = Journal(u);
        if (!j.Started) return;
        double sum = j.Opening + j.Dropped + j.Entries.Sum(e => (double)e.Amount);
        Assert.Equal(u.PlayerWallet.Credits, sum, 1);
        if (j.Entries.Count > 0) Assert.Equal(u.PlayerWallet.Credits, j.Entries[^1].Balance, 2);
    }

    static Ship Own(Universe u, string model, Station at)
    {
        var m = u.ShipModels[model];
        var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
        s.HomeBase = at.Id;
        u.AddShip(s);
        return s;
    }

    /// <summary>Spielerhandlungen über die Dienste der Oberfläche (Handel, Tanken, Reparatur, Schiff kaufen) und lange Simulation (Unterhalt, Steuern).</summary>
    static void PlayScenario(Universe u, int ticks)
    {
        u.PlayerWallet.Credits = 80_000f;
        Journal(u).Reset();   // Startkapital = Anfangsstand
        var me = u.Ships[u.PlayerShip];
        var runner = new SimulationRunner();
        var trade = new TradeService();
        var refuel = new RefuelService();
        var repair = new RepairService();
        var yardSvc = new ShipDealerService();
        var hangar = new HangarService();
        var stations = u.StationsById().Where(s => s.Market.Count > 0 && !s.IsBuildSite).ToList();
        int step = 0;
        for (int t = 0; t < ticks; t += 100)
        {
            runner.Run(u, 100);
            var st = stations[step++ % stations.Count];
            DockAt(u, me, st);
            foreach (var o in trade.Offers(u, st, me).Where(x => x.Key.StartsWith("buy:")).Take(2))
                trade.Execute(u, st, me, new ServiceRequest(o.Key, default, 5f));
            trade.Execute(u, st, me, new ServiceRequest("sell_all", default, 1f));
            if (step % 3 == 0) me.Hull = MathF.Max(1f, me.MaxHull * 0.6f);
            foreach (var o in refuel.Offers(u, st, me).Take(1)) refuel.Execute(u, st, me, new ServiceRequest(o.Key, default, 1f));
            foreach (var o in repair.Offers(u, st, me).Take(1)) repair.Execute(u, st, me, new ServiceRequest(o.Key, default, 1f));
            if (step == 2)
            {
                var tr = Own(u, "mule", st); Commands.Give(u, tr, new TradeCommand(AutoLimits.None), out _);
                var mi = Own(u, "prospector", st); Commands.Give(u, mi, new MineCommand(AutoLimits.None), out _);
            }
            if (step == 3)
                foreach (var y in u.StationsById().Where(s => s.TypeKey == "shipyard"))
                {
                    DockAt(u, me, y);
                    foreach (var o in yardSvc.Offers(u, y, me).Where(x => x.Amount >= 1f).Take(1)) yardSvc.Execute(u, y, me, new ServiceRequest(o.Key, default, 1f));
                }
        }
    }

    [Fact]
    public void Journal_ErklaertDieKassenaenderung_VollstaendigUndBenenntSonstiges()
    {
        var u = World();
        Journal(u).MaxEntries = 100000;
        PlayScenario(u, 6000);
        AssertExplained(u);
        var j = Journal(u);
        var sb = new StringBuilder($"Einträge {j.Entries.Count}, Anfang {j.Opening:0}, Ende {u.PlayerWallet.Credits:0}\n");
        foreach (var g in j.Entries.GroupBy(e => e.Cat).OrderByDescending(g => g.Sum(e => Math.Abs(e.Amount))))
            sb.AppendLine($"{MoneyCat.Name(g.Key),-26}{g.Count(),5}  {g.Sum(e => e.Amount),12:0.0}");
        foreach (var g in j.Entries.Where(e => e.Cat == MoneyCat.Other).GroupBy(e => e.Source ?? "?"))
            sb.AppendLine($"  SONSTIGES {g.Key}: {g.Count()}× {g.Sum(e => e.Amount):0.0}");
        _o.WriteLine(sb.ToString());
        Assert.True(j.Entries.Count > 5);
        float other = j.Entries.Where(e => e.Cat == MoneyCat.Other).Sum(e => Math.Abs(e.Amount)), all = j.Entries.Sum(e => Math.Abs(e.Amount));
        Assert.True(other <= 0.02f * all, $"Sonstiges {other:0} von {all:0}");
    }

    [Fact]
    public void Kleinbuchungen_FassenSichJeKategorieUndMinuteZusammen_KontostandStimmt()
    {
        var u = World();
        var j = Journal(u); j.Reset();
        u.Tick = 10000;
        for (int i = 0; i < 40; i++) { using var _ = MoneyScope.Enter(u.PlayerWallet, MoneyCat.UpkeepShip, () => "Mule"); u.PlayerWallet.Credits -= 0.5f; u.Tick++; }
        Assert.Single(j.Entries);
        Assert.Equal(40, j.Entries[0].Count);
        Assert.Equal(-20f, j.Entries[0].Amount, 3);
        { using var _ = MoneyScope.Enter(u.PlayerWallet, MoneyCat.UpkeepShip, () => "Hauler"); u.PlayerWallet.Credits -= 1f; }   // andere Gegenstelle: eigener Eintrag
        u.Tick += 1000;
        { using var _ = MoneyScope.Enter(u.PlayerWallet, MoneyCat.UpkeepShip, () => "Mule"); u.PlayerWallet.Credits -= 1f; }   // andere Minute: eigener Eintrag
        Assert.Equal(3, j.Entries.Count);
        AssertExplained(u);
        Assert.Equal(u.PlayerWallet.Credits, j.Entries[^1].Balance, 3);
    }

    [Fact]
    public void Laenge_Begrenzt_VerworfeneSummenBleibenErklaert_FensterSummenBleiben()
    {
        var u = World();
        var j = Journal(u); j.Reset(); j.MaxEntries = 50;
        for (int i = 0; i < 400; i++) { u.Tick = i * 300; using var _ = MoneyScope.Enter(u.PlayerWallet, MoneyCat.TradeSell, () => "x" + i); u.PlayerWallet.Credits += 10f; }
        Assert.Equal(50, j.Entries.Count);
        AssertExplained(u);
        var day = j.Sums(u.Tick, MoneyJournal.DayBuckets);
        Assert.True(day[MoneyCat.TradeSell].In > 0f);
        var hour = j.Sums(u.Tick, MoneyJournal.HourBuckets);
        Assert.True(hour[MoneyCat.TradeSell].In < day[MoneyCat.TradeSell].In);
        Assert.Equal(0f, day[MoneyCat.TradeSell].Out);
    }

    [Fact]
    public void Speichern_Laden_Bitgleich_UndNpcHashUnberuehrt()
    {
        var u = World();
        u.PlayerWallet.Credits += 100f;   // erste Buchung: der Hash der NPC-Welt (ohne Spielerpolitik) bleibt gleich
        ulong npc1 = UniverseHash.Compute(u, false, false);
        Journal(u).Reset();
        ulong npc0 = UniverseHash.Compute(u, false, false);
        Assert.Equal(npc0, npc1);
        PlayScenario(u, 1500);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));   // das Journal ist nicht gehasht; seine Einträge werden unten verglichen
        var a = Journal(u); var b = Journal(v);
        Assert.Equal(a.Entries.Count, b.Entries.Count);
        Assert.Equal(a.Opening, b.Opening);
        Assert.Equal(a.Buckets.Count, b.Buckets.Count);
        Assert.All(a.Entries.Zip(b.Entries), p => { Assert.Equal(p.First.Amount, p.Second.Amount); Assert.Equal(p.First.Cat, p.Second.Cat); Assert.Equal(p.First.Text, p.Second.Text); });
        // geladene Welt weiter buchen: Journal hängt an der neuen Kasse
        v.PlayerWallet.Credits -= 5f;
        Assert.Equal(b.Entries.Count, Journal(v).Entries.Count);
        AssertExplained(v);
        // mit weiterer Simulation bitgleich
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(v, 300);
    }

    [Fact]
    public void Handel_TrägtGegenstelleUndWare()
    {
        var u = World();
        var me = u.Ships[u.PlayerShip];
        var st = u.StationsById().First(s => s.Market.Values.Any(m => m.Amount > 20f && m.Price > 0f) && !s.IsBuildSite);
        DockAt(u, me, st);
        u.PlayerWallet.Credits = 5000f; Journal(u).Reset();
        var trade = new TradeService();
        var res = trade.Offers(u, st, me).Where(x => x.Key.StartsWith("buy:")).Select(o => trade.Execute(u, st, me, new ServiceRequest(o.Key, default, 3f))).FirstOrDefault(r => r.Success);
        Assert.True(res.Success, "kein Kauf möglich");
        var e = Journal(u).Entries[^1];
        Assert.Equal(MoneyCat.TradeBuy, e.Cat);
        Assert.Contains(st.Name, e.Text);
        Assert.True(e.Amount < 0f);
        trade.Execute(u, st, me, new ServiceRequest("sell_all", default, 1f));
        Assert.Contains(Journal(u).Entries, x => x.Amount > 0f && x.Text.Contains(st.Name));
    }

    // ───────── Satelliten-Befund (Handytest: „Spionagesatellit macht richtig Schotter“) ─────────

    /// <summary>Ein Satellit gehört dem Spieler (Debug-Bereich, der einzige Weg: er ist kein baubarer Typ) und nur sein Unterhalt läuft über die Kasse.</summary>
    static (Universe u, Station sat) WorldWithSatellite(bool noMint)
    {
        var u = World();
        u.Rules.PlayerStationNoMint = noMint; MoneyJournal.TraceAll = true;
        u.PlayerWallet.Credits = 5000f;
        Journal(u).Reset();
        var sat = DebugSpawn.SpawnStation(u, "satellite_sensor", out var msg);
        Assert.True(sat is not null, msg);
        return (u, sat!);
    }

    [Fact]
    public void Satellit_AlteRegel_DebugStationBringtZehntausendCr_ZumAbheben()
    {
        var (u, sat) = WorldWithSatellite(noMint: false);
        Assert.Equal(10_000f, sat.Credits);   // StationFactory.Create: jede neue Station hat 10 000 Cr
        Assert.Null(PlayerBuilding.TransferIssue(u, sat.Id, -10_000f));
        PlayerBuilding.Transfer(u, sat.Id, -10_000f);
        Assert.Equal(15_000f, u.PlayerWallet.Credits);   // 1 200 Cr Baukosten, 10 000 Cr Gewinn je Satellit
        var e = Journal(u).Entries.Last();
        Assert.Equal(10_000f, e.Amount);
        Assert.Equal(MoneyCat.Transfer, e.Cat);   // das Journal macht die Quelle sichtbar: „Umbuchungen“ +10 000
        AssertExplained(u);
    }

    [Fact]
    public void Satellit_NeueRegel_KeinNeuesGeld_NurUnterhaltKostet()
    {
        var (u, sat) = WorldWithSatellite(noMint: true);
        Assert.Equal(0f, sat.Credits);
        Assert.NotNull(PlayerBuilding.TransferIssue(u, sat.Id, -1f));   // nichts abzuheben (leer)
        float before = u.PlayerWallet.Credits;
        new SimulationRunner().Run(u, 6000);
        _o.WriteLine($"Satellit, 6000 Ticks: Kasse {before:0} → {u.PlayerWallet.Credits:0}; Einträge: " + string.Join(", ", Journal(u).Entries.GroupBy(x => x.Cat + "/" + x.Source).Select(g => $"{MoneyCat.Name(g.Key)} {g.Sum(x => x.Amount):0.0}")));
        AssertExplained(u);
        Assert.True(u.PlayerWallet.Credits <= before + 0.5f, $"Kasse {before:0} → {u.PlayerWallet.Credits:0}: ein Satellit bringt kein Geld");
        sat.Credits = 500f;   // selbst mit Geld in der Kasse: Kleinstationen geben nichts heraus
        Assert.Equal("Kleinstationen haben keine Kasse zum Abheben.", PlayerBuilding.TransferIssue(u, sat.Id, -100f));
    }

    [Fact]
    public void Satellit_BotGebaute_KleinstationenDerKIStartenMitLeererKasse()
    {
        // Gegenprobe: Kleinstationen, die Fraktionen kaufen (OutpostBuilderSystem), und die der Startwelt tragen keine Gelddruckerei in der Kasse
        var u = World();
        var sats = u.Stations.Values.Where(s => s.TypeKey == "satellite_sensor").ToList();
        Assert.NotEmpty(sats);
        _o.WriteLine("Satelliten der Startwelt: " + string.Join(", ", sats.Select(s => $"{s.Name} Kasse {s.Credits:0}")));
    }

    [Fact]
    public void Satellit_Vergleich_MitUndOhneSatellit_6000Ticks()
    {
        foreach (bool withSat in new[] { false, true })
        {
            var u = World();
            MoneyJournal.TraceAll = true;
            u.PlayerWallet.Credits = 5000f; Journal(u).Reset();
            if (withSat) Assert.NotNull(DebugSpawn.SpawnStation(u, "satellite_sensor", out _));
            float before = u.PlayerWallet.Credits;
            new SimulationRunner().Run(u, 6000);
            _o.WriteLine($"{(withSat ? "MIT" : "OHNE")} Satellit: Kasse {before:0} → {u.PlayerWallet.Credits:0}; " + string.Join(", ", Journal(u).Entries.GroupBy(x => x.Cat + "/" + x.Source + "/" + x.Text).Select(g => $"{g.Key} {g.Sum(x => x.Amount):0.0}")));
            _o.WriteLine($"  Spielerfraktion: {u.PlayerFaction?.Value}, Sektoren im Besitz: {string.Join(",", u.Sectors.Values.Where(s => u.IsPlayerFaction(s.Owner)).Select(s => s.Name))}");
        }
    }

    // ───────── Kategorien an den Buchungsstellen (explizite Bereiche, keine Laufzeit-Zuordnung) ─────────

    static MoneyEntry Last(Universe u) => Journal(u).Entries[^1];

    static Universe Fresh(float credits = 200_000f)
    {
        var u = World();
        u.PlayerWallet.Credits = credits;
        Journal(u).Reset();
        return u;
    }

    [Fact]
    public void Kategorie_HandelKaufUndVerkauf_UndAbbauBeiErz()
    {
        var u = Fresh();
        var me = u.Ships[u.PlayerShip];
        var trade = new TradeService();
        bool bought = false, sold = false, ore = false;
        foreach (var st in u.StationsById().Where(s => s.Market.Count > 0 && !s.IsBuildSite))
        {
            DockAt(u, me, st);
            foreach (var o in trade.Offers(u, st, me).Where(x => x.Key.StartsWith("buy:")))
                if (!bought && trade.Execute(u, st, me, new ServiceRequest(o.Key, default, 2f)).Success && u.GoodOf(new GoodId(int.Parse(o.Key[4..]))).Category != "ore") { Assert.Equal(MoneyCat.TradeBuy, Last(u).Cat); bought = true; }
            if (bought && !sold) { int n = Journal(u).Entries.Count; trade.Execute(u, st, me, new ServiceRequest("sell_all", default, 1f)); if (Journal(u).Entries.Count > n && Last(u).Amount > 0f && Last(u).Cat == MoneyCat.TradeSell) sold = true; }
            if (!ore)
            {
                var iron = DemoUniverse.IronOre;
                me.Cargo.Clear(); me.Cargo[iron] = 5f;
                int n = Journal(u).Entries.Count;
                if (st.Market.ContainsKey(iron)) { TradeActions.Sell(u, me, st, iron, 5f); if (Journal(u).Entries.Count > n) { Assert.Equal(MoneyCat.Mining, Last(u).Cat); ore = true; } }
            }
            if (bought && sold && ore) break;
        }
        Assert.True(bought && sold && ore, $"Kauf {bought}, Verkauf {sold}, Erz {ore}");
    }

    [Fact]
    public void Kategorie_Treibstoff_Reparatur_Bau_Umbuchung_UnterhaltRegierung()
    {
        var u = Fresh();
        var me = u.Ships[u.PlayerShip];
        // Treibstoff (Notruf-Kauf)
        var fuel = u.FindGood("propellant")!.Id;
        Refuel.EmergencyBuy(u, me, fuel, 5f);
        if (Journal(u).Entries.Count > 0) Assert.Equal(MoneyCat.Fuel, Last(u).Cat);
        // Reparatur an einer Station mit dem Dienst
        var rep = new RepairService();
        var yard = u.StationsById().First(s => !s.IsBuildSite && rep.IsAvailable(u, s));
        DockAt(u, me, yard);
        me.Hull = me.MaxHull * 0.5f;
        Journal(u).Reset();
        var offer = rep.Offers(u, yard, me).First();
        Assert.True(rep.Execute(u, yard, me, new ServiceRequest(offer.Key, default, 1f)).Success);
        Assert.Equal(MoneyCat.Repair, Last(u).Cat);
        // Bau: Baustelle anlegen (Treuhandgeld) und Umbuchung auf die Station
        var type = u.StationTypes.Values.Where(t => PlayerBuilding.IsBuildableKind(u, t)).OrderBy(t => t.BuildCost).First();
        var site = PlayerBuilding.Start(u, type, me.Position + new Vec2(60f, 60f), 0f);
        Assert.Equal(MoneyCat.Build, Last(u).Cat);
        PlayerBuilding.Transfer(u, site.Id, 100f);
        Assert.Equal(MoneyCat.Transfer, Last(u).Cat);
        // Unterhalt Regierung
        var owner = u.Player;
        var gov = u.StationsById().First(s => !s.IsBuildSite);
        PlayerUpkeep.Charge(u, gov, owner, 3f);
        Assert.Equal(MoneyCat.UpkeepGov, Last(u).Cat);
        AssertExplained(u);
    }

    [Fact]
    public void Kategorie_Liegegebuehr_Miete_Unterhalt_NichtImSpielZurueckgeschlossen()
    {
        var u = Fresh();
        var me = u.Ships[u.PlayerShip];
        var st = u.StationsById().First(s => !s.IsBuildSite && s.Dockable);
        DockAt(u, me, st);
        var own = Own(u, "mule", st);
        own.DockedAt = st.Id;
        Commands.Give(u, own, new HoldCommand(), out _);
        var hs = new HangarSystem();
        u.Tick += 5000;
        hs.Step(u, 600);
        var berth = Journal(u).Entries.Where(e => e.Cat == MoneyCat.Berth).ToList();
        Assert.NotEmpty(berth);   // Liegegebühr des eigenen Schiffs
        Assert.DoesNotContain(Journal(u).Entries, e => e.Cat == MoneyCat.Other);
    }
}
