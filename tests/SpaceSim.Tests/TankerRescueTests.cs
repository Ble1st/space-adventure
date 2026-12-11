using SpaceSim.Core;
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
/// Tankerrettung (docs/FLOTTEN.md Abschnitt 21): eigener Tanker oder Minizisterne einer Raffinerie rettet ein Schiff ohne Treibstoff; Tanken dauert und
/// braucht Stillstand; verlorene Minizisternen werden ersetzt; letzte Rettung ist der alte Sofort-Notruf; gestrandete Flottenschiffe rufen selbst.
/// </summary>
public class TankerRescueTests
{
    /// <summary>Tankerrettung zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): Schalter aus — keine Minizisternen, Notruf wie vorher.</summary>
    internal static void RevertTankerRescue(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.TankerRescue = false;
    }

    static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    static Universe World(Action<EconomyRules>? tweak = null)
    {
        var def = TestWorlds.Def(fuel: true, research: false);
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        u.Player.Treasury.Credits = 500_000f;
        return u;
    }

    static GoodId Propellant(Universe u) => u.Goods.Values.First(g => g.Key == "propellant").Id;

    static Station Refinery(Universe u) => u.StationsById().First(s => s.TypeKey == "fuel_refinery");

    /// <summary>Ein eigenes Schiff frei im Raum (nicht aktiv), optional mit leerem Tank.</summary>
    static Ship Own(Universe u, string model, SectorId sector, Vec2 pos, bool empty = false)
    {
        var m = u.ShipModels[model]; var cls = u.ShipClasses[m.ClassKey];
        var anchor = u.StationsById().First(s => s.Sector == sector && !s.IsBuildSite);
        var s = ShipPurchase.Create(u, u.NewShipId(), model, cls.Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, anchor, 0f);
        s.DockedAt = default; s.Sector = sector; s.Position = pos;
        u.AddShip(s);
        if (empty) s.Fuel.Clear();
        return s;
    }

    static Ship Cistern(Universe u, SectorId sector, Vec2 pos, float fuel = 200f)
    {
        var s = Own(u, "cistern", sector, pos);
        s.Cargo[Propellant(u)] = fuel;
        return s;
    }

    static void Run(Universe u, SimulationRunner sim, int ticks) => sim.Run(u, ticks);

    static List<T> Capture<T>(Universe u) where T : SimEvent
    {
        var list = new List<T>();
        u.Events.Raised += e => { if (e is T t) list.Add(t); };
        return list;
    }

    [Fact]
    public void Standardwelt_Schalter_An_Und_Zurueck()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.TankerRescue && r.TankerNotrufFallback && r.TankerFleetAutoCall);
        Assert.Contains("fuel_refinery", r.TankerStationTypes);
        Assert.Contains("gas_refinery", r.TankerStationTypes);
        Assert.DoesNotContain("enrichment_plant", r.TankerStationTypes);
        Assert.True(def.ShipModels.Any(m => m.Key == "mini_cistern"));
        RevertTankerRescue(def);
        Assert.False(r.TankerRescue);
    }

    [Fact]
    public void Minizisternen_StehenBeiAllenRaffinerien_UndHandelnNicht()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 3000);
        var refineries = u.StationsById().Where(s => s.TypeKey is "fuel_refinery" or "gas_refinery").ToList();
        Assert.NotEmpty(refineries);
        foreach (var st in refineries)
        {
            var t = u.Ships.Values.Where(s => s.Role == ShipRole.Tanker && s.HomeBase == st.Id).ToList();
            Assert.Single(t);
            Assert.False(t[0].IsEconomyAi);
            Assert.Equal(st.Id, t[0].DockedAt);
            Assert.Null(t[0].Command);
            Assert.Equal(st.Owner, t[0].Owner);
            Assert.Equal("mini_cistern", t[0].ModelKey);
        }
        Assert.DoesNotContain(u.Ships.Values, s => s.Role == ShipRole.Tanker && !refineries.Any(r => r.Id == s.HomeBase));
        Assert.Empty(u.StationsById().Where(s => s.TypeKey == "enrichment_plant").SelectMany(st => u.Ships.Values.Where(x => x.HomeBase == st.Id && x.Role == ShipRole.Tanker)));
    }

    [Fact]
    public void NeuGebauteRaffinerie_BekommtSofortEineMinizisterne()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 40);
        var sec = u.Sectors.Values.First();
        var type = u.StationTypes["fuel_refinery"];
        var spot = Outposts.FreeSpot(u, sec, default, type.Radius, type.Radius + 25f, 600f);
        Assert.NotNull(spot);
        var st = StationFactory.Create(u, u.NewStationId(), type, "Neue Raffinerie", sec.Id, spot!.Value, u.PlayerActor);
        u.AddStation(st);
        Run(u, sim, 25);
        var t = Assert.Single(u.Ships.Values, s => s.Role == ShipRole.Tanker && s.HomeBase == st.Id);
        Assert.Equal(u.PlayerActor, t.Owner);
    }

    [Fact]
    public void VerlorenerTanker_WirdNachWartezeitErsetzt()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 60);
        var st = Refinery(u);
        var t = u.Ships.Values.First(s => s.Role == ShipRole.Tanker && s.HomeBase == st.Id);
        Departures.RemoveShip(u, t, DepartureReason.Destroyed, "Test");
        Run(u, sim, 3000);
        Assert.DoesNotContain(u.Ships.Values, s => s.Role == ShipRole.Tanker && s.HomeBase == st.Id);   // Wartezeit läuft noch (6000)
        Run(u, sim, 3200);
        Assert.Single(u.Ships.Values, s => s.Role == ShipRole.Tanker && s.HomeBase == st.Id);
    }

    [Fact]
    public void EigenerTanker_FliegtHin_TanktMitRate_NurImStillstand_UndNimmtBefehlWiederAuf()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 40);
        var st = Refinery(u);
        var stranded = Own(u, "pickaxe", st.Sector, st.Position + new Vec2(120f, 0f), empty: true);
        var tanker = Cistern(u, st.Sector, st.Position + new Vec2(-120f, 0f));
        var prev = new HoldCommand();
        tanker.Command = prev;
        Assert.True(TankerRescue.IsStranded(u, stranded));
        var fin = Capture<RescueFinished>(u);
        var call = TankerRescue.Call(u, stranded);
        Assert.True(call.Success, call.Message);
        Assert.Contains("unterwegs", call.Message);
        Assert.IsType<RescueCommand>(tanker.Command);
        Assert.Equal(tanker.Id, TankerRescue.RescuerOf(u, stranded.Id)?.Id);
        // Anflug: noch kein Treibstoff
        Run(u, sim, 8);
        Assert.Equal(0f, stranded.TotalFuel);
        // bis zur Ankunft laufen
        for (int i = 0; i < 400 && !(tanker.Command is RescueCommand { Phase: 1 }); i++) Run(u, sim, 1);
        Assert.True(tanker.Command is RescueCommand { Phase: 1 }, "Tanker kommt an");
        Assert.True(TankerRescue.InRange(u, tanker, stranded));
        float before = stranded.TotalFuel, cargoBefore = tanker.Cargo[Propellant(u)];
        Run(u, sim, 20);
        float got = stranded.TotalFuel - before;
        // Zisterne M: 8 Einheiten/s = 2 je Tick; 20 Ticks ≈ 40
        Assert.InRange(got, 30f, 42f);
        Assert.Equal(cargoBefore - got, tanker.Cargo[Propellant(u)], 2);
        // fertig
        for (int i = 0; i < 400 && fin.Count == 0; i++) Run(u, sim, 5);
        Assert.Single(fin);
        Assert.Equal("full", fin[0].Reason);
        Assert.Equal(stranded.Stats.FuelCapacity, stranded.TotalFuel, 1);
        Assert.Same(prev.GetType(), tanker.Command?.GetType());   // früherer Befehl wieder da
    }

    [Fact]
    public void AktivesSchiff_TanktNurBeiStillstand_Tempo_Unterbricht()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 40);
        var me = u.Ships[u.PlayerShip];
        var st = u.StationsById().First(s => s.Sector == me.Sector && !s.IsBuildSite);
        me.DockedAt = default; me.Position = st.Position + new Vec2(100f, 0f);
        me.Fuel.Clear();
        var tanker = Cistern(u, me.Sector, me.Position + new Vec2(10f, 0f));
        Assert.True(TankerRescue.Call(u, me).Success);
        u.PlayerSpeed = 6f;   // fliegt noch
        for (int i = 0; i < 300 && !(tanker.Command is RescueCommand { Phase: 1 }); i++) Run(u, sim, 1);
        Assert.True(tanker.Command is RescueCommand { Phase: 1 });
        var status = TankerRescue.StatusOf(u, me);
        Assert.NotNull(status);
        Assert.True(status!.NeedsStop);
        Assert.Contains("anhalten", TankerRescue.StatusText(u, status));
        Run(u, sim, 40);
        Assert.Equal(0f, me.TotalFuel);   // in Fahrt kein Treibstoff
        u.PlayerSpeed = 0f;
        Run(u, sim, 20);
        Assert.InRange(me.TotalFuel, 30f, 42f);
        status = TankerRescue.StatusOf(u, me);
        Assert.False(status!.NeedsStop);
        Assert.StartsWith("Tanken", TankerRescue.StatusText(u, status));
        u.PlayerSpeed = 4f;   // wieder los: Fluss stoppt
        float f = me.TotalFuel;
        Run(u, sim, 20);
        Assert.Equal(f, me.TotalFuel, 3);
    }

    [Fact]
    public void Minizisterne_RettetGegenBezahlung_UndFliegtHeim()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 60);
        var st = Refinery(u);
        var tankerHome = u.Ships.Values.First(s => s.Role == ShipRole.Tanker && s.HomeBase == st.Id);
        var stranded = Own(u, "pickaxe", st.Sector, st.Position + new Vec2(90f, 0f), empty: true);
        float price = MathF.Min(st.Market[Propellant(u)].Price * u.Rules.TankerPriceFactor, u.Goods[Propellant(u)].BasePrice * u.Rules.TankerPriceCap);
        float wallet0 = u.Player.Treasury.Credits, cash0 = st.Credits, stock0 = st.Market[Propellant(u)].Amount;
        var call = TankerRescue.Call(u, stranded);
        Assert.True(call.Success, call.Message);
        Assert.Contains("Minizisterne", call.Message);
        Assert.IsType<RescueCommand>(tankerHome.Command);
        Assert.True(st.Market[Propellant(u)].Amount < stock0, "lädt Treibstoff aus dem Lager");
        var fin = Capture<RescueFinished>(u);
        for (int i = 0; i < 1500 && fin.Count == 0; i++) Run(u, sim, 1);
        Assert.Single(fin);
        // die Minizisterne fasst 120 Einheiten (zwei Kanisterräume): reicht bis zur nächsten Tankstelle, füllt den Tank des Pickaxe (200) nicht
        Assert.Equal("empty", fin[0].Reason);
        float cap = stranded.TotalFuel;
        Assert.InRange(cap, 100f, 121f);
        float paid = wallet0 - u.Player.Treasury.Credits;
        // Pauschale + Menge × Marktpreis × Faktor (Preis schwankt leicht mit dem Lager)
        Assert.InRange(paid, u.Rules.TankerCallFee + cap * price * 0.99f, u.Rules.TankerCallFee + cap * price * 1.01f);
        Assert.True(st.Credits > cash0);
        // heim, Rest ins Lager
        for (int i = 0; i < 1500 && !(tankerHome.Command is null && tankerHome.DockedAt == st.Id); i++) Run(u, sim, 1);
        Assert.Null(tankerHome.Command);
        Assert.Equal(st.Id, tankerHome.DockedAt);
        Assert.Empty(tankerHome.Cargo);
        Assert.True(tankerHome.TotalFuel >= tankerHome.Stats.FuelCapacity - 1f, "eigener Tank wieder voll");
    }

    [Fact]
    public void KeinTanker_LetzteRettung_IstDerAlteSofortNotruf()
    {
        var u = World(r => r.TankerStationTypes = new List<string>());
        var sim = new SimulationRunner();
        Run(u, sim, 60);
        Assert.DoesNotContain(u.Ships.Values, s => s.Role == ShipRole.Tanker);
        var me = u.Ships[u.PlayerShip];
        me.DockedAt = default;
        me.Fuel.Clear();
        float cr = u.Player.Treasury.Credits;
        var none = TankerRescue.Call(u, me, allowFallback: false);
        Assert.False(none.Success);
        var r = TankerRescue.Call(u, me, allowFallback: true);
        Assert.True(r.Success, r.Message);
        Assert.Contains("letzte Rettung", r.Message);
        Assert.True(me.TotalFuel > 0f);
        Assert.True(u.Player.Treasury.Credits < cr);
        // Fallback aus: gar nichts
        me.Fuel.Clear();
        u.Rules.TankerNotrufFallback = false;
        Assert.False(TankerRescue.Call(u, me, allowFallback: true).Success);
        Assert.Equal(0f, me.TotalFuel);
    }

    [Fact]
    public void Versorger_GibtTreibstoffZeitlich_NurImStillstand()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 40);
        var st = Refinery(u);
        var supplier = Cistern(u, st.Sector, st.Position + new Vec2(60f, 40f));
        var target = Own(u, "pickaxe", st.Sector, st.Position + new Vec2(70f, 40f), empty: true);
        float cap = target.Stats.FuelCapacity;
        // 20 Ticks Abgabetakt, Zisterne M 8/s → höchstens 40 je Aufruf
        FleetSupply.Serve(u, supplier);
        Assert.InRange(target.TotalFuel, 1f, 41f);
        float afterOne = target.TotalFuel;
        // Ziel in Fahrt (aktives Schiff): kein Fluss
        var me = u.Ships[u.PlayerShip];
        me.DockedAt = default; me.Sector = st.Sector; me.Position = st.Position + new Vec2(65f, 40f); me.Fuel.Clear();
        u.PlayerSpeed = 5f;
        var before = me.TotalFuel;
        FleetSupply.Transfer(u, supplier, me, 20);
        Assert.Equal(before, me.TotalFuel);
        u.PlayerSpeed = 0f;
        FleetSupply.Transfer(u, supplier, me, 20);
        Assert.InRange(me.TotalFuel, 1f, 41f);
        // Schalter aus: sofort voll (altes Verhalten)
        u.Rules.TankerRescue = false;
        FleetSupply.Transfer(u, supplier, target, 20);
        Assert.True(target.TotalFuel > afterOne + 41f, "sofort deutlich mehr als eine zeitliche Gabe");
        Assert.True(cap >= target.TotalFuel);
    }

    [Fact]
    public void FlottenSchiff_RuftEigenenTankerSelbst_SonstFunkmeldungMitAktion()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 60);
        var st = Refinery(u);
        var stranded = Own(u, "pickaxe", st.Sector, st.Position + new Vec2(100f, 0f), empty: true);
        // ohne eigenen Tanker: Funkmeldung (einmal), Aktion „Tanker schicken“ ruft die Minizisterne
        Run(u, sim, 60);
        var msgs = u.Inbox.Where(m => m.Kind == "stranded").ToList();
        Assert.Single(msgs);
        var answers = CommsText.Answers(u, msgs[0]);
        Assert.Single(answers);
        Run(u, sim, 60);
        Assert.Single(u.Inbox.Where(m => m.Kind == "stranded"));   // keine Doppelmeldung
        var actions = CommsActions.Default();
        Assert.Contains(actions.Offers(u), o => o.Key == answers[0] && o.Possible);
        var res = actions.Execute(u, answers[0]);
        Assert.True(res.Success, res.Message);
        Assert.NotNull(TankerRescue.RescuerOf(u, stranded.Id));
        // zweites gestrandetes Schiff mit eigenem Tanker: automatisch
        var stranded2 = Own(u, "pickaxe", st.Sector, st.Position + new Vec2(-100f, 20f), empty: true);
        var tanker = Cistern(u, st.Sector, st.Position + new Vec2(-130f, 20f));
        Run(u, sim, 40);
        Assert.Equal(tanker.Id, TankerRescue.RescuerOf(u, stranded2.Id)?.Id);
        Assert.DoesNotContain(u.Inbox, m => m.Kind == "stranded" && m.Args["ship"] == stranded2.Id.Value.ToString());
    }

    [Fact]
    public void SpeichernLaden_MitLaufenderRettung_BleibtBitgleich()
    {
        var u = World();
        var sim = new SimulationRunner();
        Run(u, sim, 60);
        var st = Refinery(u);
        var stranded = Own(u, "pickaxe", st.Sector, st.Position + new Vec2(130f, 0f), empty: true);
        var tanker = Cistern(u, st.Sector, st.Position + new Vec2(-130f, 0f));
        tanker.Command = new HoldCommand();
        Assert.True(TankerRescue.Call(u, stranded).Success);
        Run(u, sim, 25);
        var (copy, _) = SaveGameJson.Read(SaveGameJson.Write(u, Now));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        var rc = Assert.IsType<RescueCommand>(copy.Ships[tanker.Id].Command);
        Assert.IsType<HoldCommand>(rc.Previous);
        var sim2 = new SimulationRunner();
        Run(u, sim, 600);
        Run(copy, sim2, 600);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(copy));
        Assert.Equal(stranded.Stats.FuelCapacity, copy.Ships[stranded.Id].TotalFuel, 1);
        // Stationszustand der Minizisternen bleibt erhalten
        Assert.Equal(u.StationsById().Select(s => s.TankerRespawnAt).ToList(), copy.StationsById().Select(s => s.TankerRespawnAt).ToList());
    }

    [Fact]
    public void SchalterAus_KeineMinizisternen_AlterNotruf()
    {
        var u = World(r => r.TankerRescue = false);
        var sim = new SimulationRunner();
        Run(u, sim, 600);
        Assert.DoesNotContain(u.Ships.Values, s => s.Role == ShipRole.Tanker);
        var me = u.Ships[u.PlayerShip];
        me.DockedAt = default; me.Fuel.Clear();
        Assert.False(TankerRescue.Call(u, me).Success);   // Regel aus: kein Tankerruf
        Assert.True(Refuel.PlayerEmergency(u, me).Success);   // der alte Weg bleibt
    }
}
