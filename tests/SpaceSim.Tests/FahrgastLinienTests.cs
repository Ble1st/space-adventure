using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Fahrgastsystem der KI (docs/FLOTTEN.md Abschnitt 13 „Linienverkehr“, docs/SCHIFFE.md „Pelikan“): Inhalt und Fit des Pelikans und des Pendlers, Aufkommen der
/// bewohnten Stationen, Linien der Fraktionen, Linienbetrieb mit Fahrgeld aus der Abfahrtstation (kein neues Geld), Taxis, Lösegeld und Verlust,
/// Determinismus, Speichern/Laden und Schalter aus = bitgleich.
/// </summary>
public class FahrgastLinienTests
{
    readonly ITestOutputHelper _out;
    public FahrgastLinienTests(ITestOutputHelper o) => _out = o;

    static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Schaltet das Fahrgastsystem aus (Referenzhash-Tests; WorldBuilder nimmt Klasse, Modelle und die großen Kabinenregale heraus).</summary>
    internal static void RevertPassengers(WorldDef def) => (def.Rules ??= new EconomyRules()).NpcPassengers = false;

    internal static WorldDef Def(bool on = true)
    {
        var def = TestWorlds.Def();
        def.Rules!.NpcPassengers = on;
        return def;
    }

    internal static Universe World(ulong seed = 1, bool on = true) => WorldBuilder.Build(Def(on), seed);

    /// <summary>Ein Lauf der Standardwelt mit Linienverkehr (einmal für mehrere Tests): 20000 Ticks, Ereignisse gesammelt.</summary>
    sealed class Run
    {
        public Universe U = null!;
        public List<SimEvent> Events = new();
        public int MaxPaxOverSeats;
    }

    static readonly Lazy<Run> Shared = new(() =>
    {
        var run = new Run { U = World(11) };
        run.U.Events.Raised += run.Events.Add;
        var runner = new SimulationRunner();
        for (int i = 0; i < 20; i++)
        {
            runner.Run(run.U, 1000);
            foreach (var sh in run.U.Ships.Values)
                if (Passengers.IsPassengerShip(sh)) run.MaxPaxOverSeats = Math.Max(run.MaxPaxOverSeats, sh.Pax - Passengers.Seats(sh));
        }
        return run;
    });

    static Ship MakeLiner(Universe u, Station at, FactionId f, int pax = 0, string model = "pelikan", ShipRole role = ShipRole.Liner)
    {
        var m = u.ShipModels[model];
        var ship = ShipPurchase.Create(u, u.NewShipId(), model, u.ShipClasses[m.ClassKey].Slots, m.Fit, role, Controller.Ai, new ActorId(f.Value), at, 800f);
        u.AddShip(ship);
        ship.Pax = pax;
        return ship;
    }

    static float Money(Universe u) => u.Stations.Values.Sum(s => s.Credits) + u.Ships.Values.Sum(s => s.Credits) + u.Actors.Values.Sum(a => a.Treasury.Credits);

    // ───── Inhalt ─────

    [Fact]
    public void Inhalt_PelikanHat20Plaetze_GueltigerFit_MittleresTempo()
    {
        var u = World();
        var cls = u.ShipClasses["liner"];
        Assert.Equal(SlotSize.M, cls.Size);
        Assert.Equal("ship_kit_medium", cls.Kit);
        Assert.Equal(3, cls.Slots.Count(sl => sl.Type == "cargo" && sl.Size == SlotSize.M));
        Assert.Equal(1, cls.Slots.Count(sl => sl.Type == "utility"));
        Assert.Equal(1, cls.Slots.Count(sl => sl.Type == "weapon"));
        var m = u.ShipModels["pelikan"];
        Assert.Equal(new[] { "liner" }, m.Jobs);
        Assert.Equal(3, m.Fit.Count(k => k == "passenger_cabin_m"));
        Assert.Contains("passenger_cabin_s", m.Fit);
        Assert.Contains("weapon_laser_s", m.Fit);   // schwacher Laser, Turm
        var stats = ShipStats.Compute(cls, m.Fit.Select(k => k is null ? null : u.Modules[k]).ToList());
        Assert.Equal(20, stats.Passengers);   // 3 × 6 + 2
        Assert.InRange(stats.Speed, 5f, 9f);   // mittleres Tempo (Einheitsschiffe 8)
        Assert.True(stats.PowerOutput >= stats.PowerDraw);
        Assert.InRange(stats.Hull, 100f, 200f);   // wenig Panzerung
        Assert.Equal(0f, stats.Cargo);   // reines Personenschiff
        Assert.Null(FitRules.Check(u.SlotTypes, u.Modules, cls, cls.Slots, m.Fit));
        // Pendler: Taxi mit Kabine S
        var t = u.ShipModels["shuttle"];
        Assert.Equal(new[] { "taxi" }, t.Jobs);
        var ts = ShipStats.Compute(u.ShipClasses[t.ClassKey], t.Fit.Select(k => k is null ? null : u.Modules[k]).ToList());
        Assert.Equal(2, ts.Passengers);
    }

    [Fact]
    public void Inhalt_WerftregaleLiefernDreiKabinenM_BeiSchalterAusBleibtEins()
    {
        var on = World();
        var yard = on.StationsById().First(s => s.TypeKey == "shipyard");
        Assert.Equal(3f, yard.Market[on.FindGood("passenger_cabin_m")!.Id].Target);
        var off = World(1, on: false);
        var offYard = off.StationsById().First(s => s.TypeKey == "shipyard");
        Assert.Equal(1f, offYard.Market[off.FindGood("passenger_cabin_m")!.Id].Target);
        Assert.False(off.ShipClasses.ContainsKey("liner"));
        Assert.False(off.ShipModels.ContainsKey("pelikan"));
        Assert.False(off.ShipModels.ContainsKey("shuttle"));
    }

    [Fact]
    public void Inhalt_PelikanIstAnJederWerftKaufbar_AuchFuerDenSpieler()
    {
        var u = World();
        var m = u.ShipModels["pelikan"];
        var cls = u.ShipClasses[m.ClassKey];
        var needs = ShipPurchase.Materials(u, cls, m.Fit);
        Assert.NotNull(needs);
        foreach (var yard in u.StationsById().Where(s => s.TypeKey == "shipyard"))
        {
            Assert.True(ShipPurchase.SellsModel(u, yard, m));
            foreach (var n in needs!)   // alle Waren sind Regalwaren der Werft (Lieferbarkeit im Lauf: Messtest unten)
                Assert.True(yard.Market.ContainsKey(n.Good), $"{yard.Name}: {u.Goods[n.Good].Key} fehlt im Regal");
        }
    }

    [Fact]
    public void Inhalt_PelikanWirdImLaufBeiWerftenLieferbar_Messung()
    {
        var u = World(11);
        var m = u.ShipModels["pelikan"];
        var needs = ShipPurchase.Materials(u, u.ShipClasses[m.ClassKey], m.Fit)!;
        var yards = u.StationsById().Where(s => s.TypeKey == "shipyard").ToList();
        int[] ok = new int[yards.Count];
        var runner = new SimulationRunner();
        int samples = 0;
        for (int i = 0; i < 40; i++)
        {
            runner.Run(u, 500);
            samples++;
            for (int y = 0; y < yards.Count; y++) if (ShipPurchase.Missing(yards[y], needs).Count == 0) ok[y]++;
        }
        _out.WriteLine("Lieferbarkeit des Pelikans je Werft (Anteil der Messpunkte, 20000 Ticks): " + string.Join(", ", yards.Select((y, i) => $"{y.Name} {100 * ok[i] / samples} %")));
        Assert.True(ok.Max() > 0, "Pelikan an keiner Werft lieferbar");
    }

    // ───── Aufkommen ─────

    [Fact]
    public void Aufkommen_BewohnteStationenSammelnNachGroesse_AndereNicht()
    {
        var u = World(3);
        new SimulationRunner().Run(u, 2000);
        var inhabited = u.StationsById().Where(s => Passengers.IsInhabited(u, s)).ToList();
        Assert.True(inhabited.Count >= 10, $"{inhabited.Count} bewohnte Stationen");
        Assert.All(inhabited, s => Assert.InRange(s.Waiting, 0.01f, Passengers.PoolOf(u, s) + 0.01f));
        var big = inhabited.Where(s => Passengers.SizeIndex(u, s) == 3).Select(s => Passengers.RateOf(u, s)).DefaultIfEmpty(0f).Max();
        var small = inhabited.Where(s => Passengers.SizeIndex(u, s) == 1).Select(s => Passengers.RateOf(u, s)).DefaultIfEmpty(0f).Min();
        Assert.True(big > small);
        // Fabriken, Baustellen, Verstecke, Plattformen: keine Fahrgäste
        Assert.All(u.StationsById().Where(s => !Passengers.IsInhabited(u, s)), s => Assert.Equal(0f, s.Waiting));
        Assert.Contains(u.StationsById(), s => s.TypeKey == "steelworks");
        Assert.DoesNotContain(u.StationsById(), s => s.Owner == u.PlayerActor && s.Waiting > 0f);
    }

    [Fact]
    public void Aufkommen_IstGetrenntVomAuftragsbrettDesSpielers()
    {
        var on = World(5);
        var off = World(5, on: false);
        new SimulationRunner().Run(on, 600);
        new SimulationRunner().Run(off, 600);
        Assert.True(on.StationsById().Any(s => s.Waiting > 0f));
        Assert.All(off.StationsById(), s => Assert.Equal(0f, s.Waiting));
        // das Auftragsbrett des Spielers hängt nicht an Station.Waiting: dieselben Fahrgastangebote mit und ohne NPC-Linien
        Assert.Equal(off.MissionOffers.Count(o => o.Type == "passenger"), on.MissionOffers.Count(o => o.Type == "passenger"));
    }

    // ───── Linien ─────

    [Fact]
    public void Linien_JedeStaatsOderGildenfraktionHatEineBisDreiLinien_ZweiBisDreiBewohnteHaltestellen()
    {
        var u = World(7);
        new SimulationRunner().Run(u, 300);
        Assert.NotEmpty(u.Lines);
        Assert.True(u.Lines.Count <= (int)u.Rules.MaxLiners);
        foreach (var l in u.Lines)
        {
            Assert.InRange(l.Stops.Count, 2, 3);
            Assert.Equal(l.Stops.Count, l.Stops.Distinct().Count());
            foreach (var id in l.Stops)
            {
                Assert.True(u.Stations.TryGetValue(id, out var st));
                Assert.True(Passengers.IsInhabited(u, st!));
                Assert.Equal(l.Faction, u.FactionOf(st!));
            }
            Assert.True(u.Actors[l.Operator].Kind is ActorKind.State or ActorKind.Guild);
            Assert.True(u.IsNpcFaction(l.Faction));
        }
        foreach (var g in u.Lines.GroupBy(l => l.Faction)) Assert.InRange(g.Count(), 1, u.Rules.LinesPerFaction);
        Assert.Equal(u.Lines.Count, u.Lines.Select(l => string.Join(",", l.Stops.OrderBy(x => x.Value).Select(x => x.Value))).Distinct().Count());
    }

    [Fact]
    public void Linien_FaelltEineHaltestelleWeg_WirdDieLinieEingestellt()
    {
        var u = World(7);
        var runner = new SimulationRunner();
        runner.Run(u, 300);
        var line = u.Lines.First();
        var closed = new List<PassengerLineClosed>();
        u.Events.Raised += e => { if (e is PassengerLineClosed c) closed.Add(c); };
        u.RemoveStation(line.Stops[0], "test");
        runner.Run(u, 200);
        Assert.Contains(closed, c => c.Line == line.Id);
        Assert.DoesNotContain(u.Lines, l => l.Id == line.Id);
    }

    [Fact]
    public void Linien_NaechsteHaltestelleVerschwindetWaehrendDesWartens_KeinAbsturz_LinieEingestellt()
    {
        // Prüferfund: StepLiner las die nächste Haltestelle mit u.Stations[...] — verschwand sie zwischen zwei Linienpflegen (alle 100 Ticks), während das Schiff
        // an der aktuellen wartete, warf das KeyNotFoundException.
        var u = World(7);
        var runner = new SimulationRunner();
        runner.Run(u, 300);
        var line = u.Lines.First();
        foreach (var o in u.Ships.Values.Where(x => x.LineId == line.Id).ToList()) o.LineId = 0;
        var stop = u.Stations[line.Stops[0]];
        var ship = MakeLiner(u, stop, line.Faction);
        ship.LineId = line.Id; ship.LineStop = 0; ship.MinePhase = MinePhase.Idle; ship.IdleSince = u.Tick; ship.Pax = 0;
        Assert.Equal(stop.Id, ship.DockedAt);
        var closed = new List<PassengerLineClosed>();
        u.Events.Raised += e => { if (e is PassengerLineClosed c) closed.Add(c); };
        u.RemoveStation(line.Stops[1], "test");
        while (u.Tick % PassengerSystem.MaintainEvery < PassengerSystem.Interval) u.Tick++;   // zwischen zwei Linienpflegen
        new PassengerSystem().Step(u, PassengerSystem.Interval);
        Assert.Contains(closed, c => c.Line == line.Id && c.Reason == "stop");
        Assert.DoesNotContain(u.Lines, l => l.Id == line.Id);
        Assert.Equal(0, ship.LineId);
        Assert.Null(ship.Transit);
        Assert.Null(ship.Order);
        Assert.Equal(stop.Id, ship.DockedAt);
        runner.Run(u, 500);   // läuft weiter, das Schiff übernimmt ggf. eine andere Linie
        Assert.True(u.Ships.ContainsKey(ship.Id));
    }

    // ───── Betrieb, Geld ─────

    [Fact]
    public void Betrieb_LinienschiffeBefoerdern_NieMehrAlsPlaetze_FahrgeldAusDerAbfahrtstation()
    {
        var r = Shared.Value;
        Assert.True(r.U.Lines.Count >= 4);
        Assert.True(Passengers.CountShips(r.U, ShipRole.Liner) >= 3, "zu wenige Linienschiffe nach 20000 Ticks");
        var boarded = r.Events.OfType<PassengersBoarded>().ToList();
        Assert.True(boarded.Count > 100);
        Assert.All(boarded, b => Assert.True(b.Count > 0 && b.Fare > 0f));
        Assert.True(r.Events.OfType<PassengersDelivered>().Sum(d => d.Count) >= boarded.Sum(b => b.Count) * 0.85f);
        Assert.True(r.MaxPaxOverSeats <= 0, "mehr Fahrgäste als Plätze");
        float avg = boarded.Sum(b => b.Fare) / boarded.Sum(b => b.Count);
        Assert.InRange(avg, r.U.Rules.PassengerFareBase, 100f);
        foreach (var sh in r.U.Ships.Values.Where(x => x.Role == ShipRole.Liner))
            if (sh.LineId != 0) Assert.Equal(r.U.FactionOf(sh), Passengers.LineOf(r.U, sh)!.Faction);
    }

    [Fact]
    public void Betrieb_LinienschiffeHaltenAnJederHaltestelle()
    {
        var r = Shared.Value;
        var stops = r.Events.OfType<PassengersDelivered>().Select(d => d.Station).Distinct().ToList();
        Assert.True(stops.Count >= 4);
        Assert.True(r.U.Lines.Sum(l => l.Carried) > 500);
    }

    [Fact]
    public void Betrieb_TaxisFahrenKurzeStrecken_AufAbruf()
    {
        var r = Shared.Value;
        var taxis = r.U.Ships.Values.Where(s => s.Role == ShipRole.Taxi).ToList();
        Assert.NotEmpty(taxis);
        var taxiIds = taxis.Select(t => t.Id).ToHashSet();
        Assert.Contains(r.Events.OfType<PassengersBoarded>(), b => taxiIds.Contains(b.Ship));
        Assert.All(taxis, t => Assert.Equal(0, t.LineId));
        Assert.All(r.Events.OfType<PassengersBoarded>().Where(b => taxiIds.Contains(b.Ship)), b => Assert.InRange(b.Count, 1, 2));
    }

    [Fact]
    public void Geldfluss_ZusteigenSchoepftKeinGeld_StationZahltAusKasseUeberReserve()
    {
        var u = World(2);
        var st = u.StationsById().First(s => Passengers.IsInhabited(u, s) && Passengers.SizeIndex(u, s) >= 2);
        var f = u.FactionOf(st)!.Value;
        var next = u.StationsById().First(s => s.Id != st.Id && Passengers.IsInhabited(u, s));
        var ship = MakeLiner(u, st, f);
        st.Waiting = 30f; st.Credits = 3000f;
        float total = Money(u), st0 = st.Credits, sh0 = ship.Credits;
        int n = PassengerSystem.Board(u, ship, st, next);
        Assert.InRange(n, 1, 20);
        Assert.Equal(total, Money(u), 0.5f);   // nur umgebucht, nichts geschöpft
        Assert.Equal(n, ship.Pax);
        Assert.Equal(30f - n, st.Waiting, 0.01f);
        float paid = st0 - st.Credits;
        Assert.Equal(paid, ship.Credits - sh0, 0.01f);
        Assert.True(paid <= (st0 - u.Rules.PassengerStationReserve) * u.Rules.PassengerPayShare + 0.01f);
        // Kasse unter der Reserve: niemand steigt zu (die Station kann nicht zahlen)
        var ship2 = MakeLiner(u, st, f);
        st.Waiting = 30f; st.Credits = u.Rules.PassengerStationReserve - 1f;
        Assert.Equal(0, PassengerSystem.Board(u, ship2, st, next));
        Assert.Equal(30f, st.Waiting);
        PassengerSystem.Unload(u, ship, next, null);
        Assert.Equal(0, ship.Pax);
    }

    [Fact]
    public void Geldfluss_FahrpreisSteigtMitFahrzeit()
    {
        var u = World();
        Assert.Equal(u.Rules.PassengerFareBase, Passengers.Fare(u, 0f), 3);
        Assert.True(Passengers.Fare(u, 1000f) > Passengers.Fare(u, 100f));
    }

    [Fact]
    public void Abgang_UnrentableLinienschiffeLaufenUeberDieAbgangsregel()
    {
        var u = World(4);
        var st = u.StationsById().First(s => Passengers.IsInhabited(u, s));
        var ship = MakeLiner(u, st, u.FactionOf(st)!.Value);
        Assert.True(ship.IsEconomyAi);
        Assert.False(Departures.ShipUnprofitable(u, ship));   // frische Messung: Schonfrist
        u.Tick = 200000; ship.Profit.Since = 1000; ship.Profit.Rate = -1f; ship.Profit.LossTicks = 100000;
        Assert.True(Departures.ShipUnprofitable(u, ship));
        ship.Pax = 3;   // mit Fahrgästen an Bord nicht
        Assert.False(Departures.ShipUnprofitable(u, ship));
    }

    // ───── Überfall, Lösegeld, Verlust ─────

    [Fact]
    public void Ueberfall_FahrgaesteSindBeute_LoesegeldAusBetriebskasse_KeinNeuesGeld()
    {
        var u = World(6);
        var st = u.StationsById().First(s => Passengers.IsInhabited(u, s));
        var ship = MakeLiner(u, st, u.FactionOf(st)!.Value, pax: 18);
        ship.Credits = 1000f;
        float expect = 18 * u.Rules.PassengerRansomPerPax;
        Assert.Equal(expect, Passengers.RansomOf(u, ship), 0.01f);
        Assert.Equal(expect, ThreatMap.CargoValue(u, ship), 0.01f);   // Kaperer sehen das Linienschiff als Beute
        ship.Credits = 100f;
        Assert.Equal(100f, Passengers.RansomOf(u, ship), 0.01f);   // höchstens die Betriebskasse
        ship.Credits = 1000f;
        var pirate = u.Actors.Values.First(a => a.Kind == ActorKind.Outlaw);
        float total = Money(u);
        float got = Passengers.TakeRansom(u, ship, pirate.Id);
        Assert.Equal(expect, got, 0.01f);
        Assert.Equal(1000f - expect, ship.Credits, 0.01f);
        Assert.Equal(total - expect, Money(u), 0.5f);   // das Geld verlässt das Schiff, es entsteht nie neues
        u.Rules.NpcPassengers = false;
        Assert.Equal(0f, ThreatMap.CargoValue(u, ship));
    }

    [Fact]
    public void Verlust_KostetDieBetreiberfraktionAnsehenBeimTaeter_UndMeldetEsEinmal()
    {
        var u = World(6);
        var st = u.StationsById().First(s => Passengers.IsInhabited(u, s));
        var f = u.FactionOf(st)!.Value;
        var ship = MakeLiner(u, st, f, pax: 12);
        var pirate = u.Actors.Values.First(a => a.Kind == ActorKind.Outlaw);
        var cm = u.ShipModels["corsair"];
        var raider = ShipPurchase.Create(u, u.NewShipId(), "corsair", u.ShipClasses[cm.ClassKey].Slots, cm.Fit, ShipRole.Pirate, Controller.Ai, pirate.Id, st, 100f);
        u.AddShip(raider);
        var e = Engage.StartRaid(u, raider, ship, u.Sectors[st.Sector]);
        var lost = new List<LinerLost>();
        u.Events.Raised += ev => { if (ev is LinerLost l) lost.Add(l); };
        float rel0 = Relations.Effective(u, new ActorId(f.Value), pirate.Id);
        Engage.Destroy(u, e, e.Participants.First(p => p.Ship == ship.Id), ship);
        var one = Assert.Single(lost);
        Assert.Equal(12, one.Passengers);
        Assert.Equal(pirate.Id, one.Killer);
        Assert.Equal(MathF.Max(-1f, rel0 - u.Rules.LinerLossRelation), Relations.Effective(u, new ActorId(f.Value), pirate.Id), 0.001f);
    }

    [Fact]
    public void Geleit_PolizeiHilftLinienschiffMitFahrgaesten_NurInGefaehrlicherGegend()
    {
        var u = World(6);
        var st = u.StationsById().First(s => Passengers.IsInhabited(u, s));
        var ship = MakeLiner(u, st, u.FactionOf(st)!.Value, pax: 5);
        u.Sectors[ship.Sector].Threat = 0f;
        Assert.False(Passengers.PoliceAlways(u, ship));
        u.Sectors[ship.Sector].Threat = 50f;
        Assert.Equal(ThreatMap.RiskOf(u, ship.Sector) >= u.Rules.LinerEscortRisk, Passengers.PoliceAlways(u, ship));
        Assert.True(Passengers.PoliceAlways(u, ship));
        ship.Pax = 0;
        Assert.False(Passengers.PoliceAlways(u, ship));
    }

    // ───── Anzeige ─────

    [Fact]
    public void Anzeige_ZielkarteZeigtLinieUndAuslastung()
    {
        var u = World(7);
        new SimulationRunner().Run(u, 300);
        var line = u.Lines.First();
        var st = u.Stations[line.Stops[0]];
        var ship = MakeLiner(u, st, line.Faction, pax: 14);
        ship.LineId = line.Id;
        string text = Passengers.Describe(u, ship)!;
        Assert.StartsWith("Linie ", text);
        Assert.EndsWith(" · 14/20 Fahrgäste", text);
        Assert.Contains(Passengers.StopName(u, line, 0), text);
        var taxi = MakeLiner(u, st, line.Faction, pax: 1, model: "shuttle", role: ShipRole.Taxi);
        Assert.Equal("Taxi · 1/2 Fahrgäste", Passengers.Describe(u, taxi));
        Assert.Null(Passengers.Describe(u, u.Ships.Values.First(s => s.Role == ShipRole.Trader)));
    }

    [Fact]
    public void Anzeige_Englisch_UebersetztDieNeuenTexte()
    {
        var u = World(7);
        new SimulationRunner().Run(u, 300);
        var line = u.Lines.First();
        var st = u.Stations[line.Stops[0]];
        var ship = MakeLiner(u, st, line.Faction, pax: 14);
        ship.LineId = line.Id; ship.LineStop = 0;
        using var _ = SpaceSim.Core.Localization.Loc.Scope(SpaceSim.Core.Localization.Language.En);
        string text = Passengers.Describe(u, ship)!;
        Assert.StartsWith("Line ", text);
        Assert.EndsWith(" · 14/20 passengers", text);
        string sched = Passengers.Schedule(u, ship)!;
        Assert.Contains("passengers aboard.", sched);
        Assert.StartsWith("Taxi · 1/2 passengers", Passengers.Describe(u, MakeLiner(u, st, line.Faction, 1, "shuttle", ShipRole.Taxi))!);
        Assert.Equal("Pelican", SpaceSim.Core.Localization.Loc.T("Pelikan"));
    }

    // ───── Determinismus, Speichern, Schalter ─────

    [Fact]
    public void Determinismus_GleicherSamenGleicherHash_AndererSamenAnderer()
    {
        var a = World(21); var b = World(21); var c = World(22);
        new SimulationRunner().Run(a, 6000); new SimulationRunner().Run(b, 6000); new SimulationRunner().Run(c, 6000);
        Assert.Equal(UniverseHash.Compute(a), UniverseHash.Compute(b));
        Assert.NotEqual(UniverseHash.Compute(a), UniverseHash.Compute(c));
        Assert.True(a.Lines.Count > 0 && a.StationsById().Any(s => s.Waiting > 0f));
    }

    [Fact]
    public void Speichern_LadenMitten_Bitgleich_UndWeiterlaufen()
    {
        var u = World(23);
        var runner = new SimulationRunner();
        runner.Run(u, 5200);
        Assert.Contains(u.Ships.Values, s => Passengers.IsPassengerShip(s));
        var json = SaveGameJson.Write(u, Now);
        var (copy, _) = SaveGameJson.Read(json);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        Assert.Equal(u.Lines.Select(l => (l.Id, string.Join(",", l.Stops.Select(x => x.Value)), l.Carried)), copy.Lines.Select(l => (l.Id, string.Join(",", l.Stops.Select(x => x.Value)), l.Carried)));
        Assert.Equal(u.Ships.Values.Where(Passengers.IsPassengerShip).Select(s => (s.Id.Value, s.Pax, s.LineId, s.LineStop)), copy.Ships.Values.Where(Passengers.IsPassengerShip).Select(s => (s.Id.Value, s.Pax, s.LineId, s.LineStop)));
        runner.Run(u, 800);
        new SimulationRunner().Run(copy, 800);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
    }

    [Fact]
    public void SchalterAus_KeinZustand_KeineSchiffe_KeineHashAenderung()
    {
        var off = World(31, on: false);
        new SimulationRunner().Run(off, 4000);
        Assert.Empty(off.Lines);
        Assert.Equal(1, off.NextLineId);
        Assert.All(off.StationsById(), s => Assert.Equal(0f, s.Waiting));
        Assert.DoesNotContain(off.Ships.Values, s => s.Role is ShipRole.Liner or ShipRole.Taxi || s.Pax != 0);
        var viaRevert = Def(true);
        RevertPassengers(viaRevert);
        var other = WorldBuilder.Build(viaRevert, 31);
        new SimulationRunner().Run(other, 4000);
        Assert.Equal(UniverseHash.Compute(off), UniverseHash.Compute(other));
    }

    [Fact]
    public void SchalterAus_SpeicherstandEnthaeltNichtsNeues()
    {
        var off = World(31, on: false);
        new SimulationRunner().Run(off, 1500);
        var json = SaveGameJson.Write(off, Now);
        Assert.DoesNotContain("passengerLines", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pelikan", json);
    }

    [Fact]
    public void Standardwelt_SchalterUndGrenzenGesetzt()
    {
        var def = TestWorlds.Def();
        def.Rules!.NpcPassengers = true;
        var u = WorldBuilder.Build(def);
        Assert.True(u.Rules.NpcPassengers);
        Assert.Equal(6f, u.Rules.MaxLiners);
        Assert.Equal(4f, u.Rules.MaxTaxis);
        Assert.Contains("colony", u.Rules.PassengerStationTypes);
        Assert.Equal(6f, ShipJobs.ByKey("liner")!.Limit(u.Rules));
        Assert.Equal(4f, ShipJobs.ByKey("taxi")!.Limit(u.Rules));
        var plain = WorldBuilder.BuildDefault();
        Assert.True(plain.Rules.NpcPassengers);   // die Standardwelt selbst hat den Schalter an
    }
}
