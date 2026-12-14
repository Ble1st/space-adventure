using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Fahrgastsystem (docs/FLOTTEN.md Abschnitt 13): Flottenaufgabe „liner“ — Linienschiffe (Pelikan, ab <see cref="Passengers.LinerMinSeats"/> Plätzen), die eine feste
/// Linie ihrer Fraktion befahren (<see cref="PassengerSystem"/>). Eigene Aufgabe mit eigener Grenze (<see cref="EconomyRules.MaxLiners"/>, 1 Einheit je Schiff, nur mit
/// <see cref="EconomyRules.NpcPassengers"/>); gekauft wird nicht über den Zufallskäufer des <see cref="FleetSystem"/>, sondern von der Fraktionskasse, der die Linie
/// gehört (<see cref="FleetSystem.BuyForActor"/> mit derselben Kaufwahl, Bausatz und Werftlager). Modelle ohne ausreichende Plätze zählen nicht (Einheiten 0).
/// </summary>
public sealed class LinerJob : IShipJob
{
    public const string JobKey = "liner";
    public string Key => JobKey;
    public ShipRole Role => ShipRole.Liner;
    /// <summary>Keine besondere Fähigkeit: die Plätze (<see cref="ShipStats.Passengers"/>) entscheiden; Kabinen vergeben keine Fähigkeit (die alten Modelle bleiben bitgleich).</summary>
    public Capability Needs => Capability.None;
    public float Limit(EconomyRules rules) => rules.NpcPassengers ? rules.MaxLiners : 0f;
    public float Units(ShipStats stats, float cargoCapacity, EconomyRules rules) => stats.Passengers >= Passengers.LinerMinSeats ? 1f : 0f;
    /// <summary>Plätze × Tempo-Faktor (wie beim Handel gegen das Einheitstempo).</summary>
    public float FleetValue(ShipStats stats, EconomyRules rules) =>
        stats.Passengers >= Passengers.LinerMinSeats ? stats.Passengers / 20f * MathF.Min(1.5f, stats.Speed / Travel.ShipSpeed) : 0f;
    /// <summary>Kein Mehrzweckschiff, keine Bewertung (die Linie ist fest).</summary>
    public float Score(Universe u, Ship ship) => 0f;
}

/// <summary>
/// Fahrgastsystem: Flottenaufgabe „taxi“ — kleine Schiffe mit Kabine S (Pendler, Mauersegler-Rumpf), die kurze Strecken nach Abruf fahren
/// (<see cref="PassengerSystem"/>); Grenze <see cref="EconomyRules.MaxTaxis"/>.
/// </summary>
public sealed class TaxiJob : IShipJob
{
    public const string JobKey = "taxi";
    public string Key => JobKey;
    public ShipRole Role => ShipRole.Taxi;
    public Capability Needs => Capability.None;
    public float Limit(EconomyRules rules) => rules.NpcPassengers ? rules.MaxTaxis : 0f;
    public float Units(ShipStats stats, float cargoCapacity, EconomyRules rules) => stats.Passengers is > 0 and < Passengers.LinerMinSeats ? 1f : 0f;
    public float FleetValue(ShipStats stats, EconomyRules rules) =>
        stats.Passengers is > 0 and < Passengers.LinerMinSeats ? stats.Passengers / 2f * MathF.Min(1.5f, stats.Speed / Travel.ShipSpeed) : 0f;
    public float Score(Universe u, Ship ship) => 0f;
}
