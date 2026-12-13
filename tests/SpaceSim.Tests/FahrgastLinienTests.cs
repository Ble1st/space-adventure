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

    /// <summary>Schaltet das Fahrgastsystem aus (Referenzhash-Tests; WorldBuilder nimmt Klasse, Modelle und die großen Kabinenregale heraus).</summary>
    internal static void RevertPassengers(WorldDef def) => (def.Rules ??= new EconomyRules()).NpcPassengers = false;

    internal static WorldDef Def(bool on = true)
    {
        var def = TestWorlds.Def();
        def.Rules!.NpcPassengers = on;
        return def;
    }

    internal static Universe World(ulong seed = 1, bool on = true) => WorldBuilder.Build(Def(on), seed);

    [Fact]
    public void Messung_Linienbetrieb()
    {
        var u = World(11);
        var events = new List<SimEvent>();
        u.Events.Raised += events.Add;
        var runner = new SimulationRunner();
        for (int block = 0; block < 4; block++)
        {
            runner.Run(u, 5000);
            _out.WriteLine($"--- Tick {u.Tick}: Linien {u.Lines.Count}, Liner {Passengers.CountShips(u, ShipRole.Liner)}, Taxis {Passengers.CountShips(u, ShipRole.Taxi)}");
            foreach (var l in u.Lines) _out.WriteLine($"  Linie {l.Id} {u.Factions[l.Faction].Name}: {Passengers.LineName(u, l)} befördert {l.Carried}");
            foreach (var s in u.ShipsById().Where(Passengers.IsPassengerShip))
                _out.WriteLine($"  {s.Role} #{s.Id.Value} {s.ModelKey} {u.Factions[u.FactionOf(s)!.Value].Name} Linie {s.LineId} Halt {s.LineStop} Pax {s.Pax}/{Passengers.Seats(s)} Kasse {s.Credits:0} Rate {s.Profit.Rate:0.000} {Passengers.Describe(u, s)}");
        }
        _out.WriteLine($"Ereignisse: boarded {events.OfType<PassengersBoarded>().Count()} Fahrgeld {events.OfType<PassengersBoarded>().Sum(e => e.Fare):0}, delivered {events.OfType<PassengersDelivered>().Sum(e => e.Count)}, ransom {events.OfType<PassengerRansomPaid>().Count()}, lost {events.OfType<LinerLost>().Count()}, departed {events.OfType<ShipDeparted>().Count(e => e.Role is ShipRole.Liner or ShipRole.Taxi)}");
        var pelikan = u.ShipModels["pelikan"];
        var stats = ShipStats.Compute(u.ShipClasses[pelikan.ClassKey], pelikan.Fit.Select(k => k is null ? null : u.Modules[k]).ToList());
        _out.WriteLine($"Pelikan: Plätze {stats.Passengers} Tempo {stats.Speed:0.0} Hülle {stats.Hull} Masse {stats.Mass} Leistung {stats.PowerOutput}/{stats.PowerDraw}");
        foreach (var st in u.StationsById().Where(s => Passengers.IsInhabited(u, s))) _out.WriteLine($"  Station {st.Name} {st.TypeKey} wartend {st.Waiting:0.0} Kasse {st.Credits:0}");
    }
}
