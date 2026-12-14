namespace SpaceSim.Core.Model;

/// <summary>
/// Feste Fahrgastlinie einer Fraktion (<see cref="EconomyRules.NpcPassengers"/>, docs/FLOTTEN.md Abschnitt 13): 2–3 bewohnte Stationen, die ein Linienschiff
/// der Reihe nach anfährt (zwei Stationen = hin und zurück, drei = Rundkurs). Zustand der KI-Welt: gespeichert (additiv) und gehasht, wenn Linien bestehen.
/// </summary>
public sealed class PassengerLine
{
    public int Id;
    /// <summary>Betreiber: Fraktionsakteur (Staat oder Gilde).</summary>
    public ActorId Operator;
    public FactionId Faction;
    public List<StationId> Stops = new();
    public long CreatedTick;
    /// <summary>Bisher beförderte Fahrgäste (Anzeige und Messung).</summary>
    public long Carried;
    /// <summary>Tick des letzten Schiffskaufs für diese Linie (Sperre gegen Kaufen im Kreis).</summary>
    public long LastBuyTick;
}
