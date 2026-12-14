namespace SpaceSim.Core.Content;

/// <summary>
/// Fahrgastsystem der KI (docs/FLOTTEN.md Abschnitt 13, docs/SCHIFFE.md „Pelikan“): Inhalte, die nur mit <see cref="Model.EconomyRules.NpcPassengers"/> in die Welt
/// kommen — die Linienklasse, die Modelle Pelikan (Linienschiff) und Pendler (Taxi) und die größeren Werftregale der Kabine M (drei je Pelikan). Mit
/// abgeschaltetem Schalter nimmt <see cref="WorldBuilder.Build"/> sie heraus bzw. setzt die Regale zurück, damit die Welt bitgleich zur Welt davor bleibt.
/// </summary>
public static class PassengerContent
{
    public const string ClassKey = "liner", LinerKey = "pelikan", TaxiKey = "shuttle", CabinM = "passenger_cabin_m";

    /// <summary>Nimmt die Fahrgastinhalte aus der Weltbeschreibung (idempotent; ändert <paramref name="def"/>).</summary>
    public static void Strip(WorldDef def)
    {
        def.ShipModels.RemoveAll(m => m.Key == LinerKey || m.Key == TaxiKey || m.Class == ClassKey);
        def.ShipClasses.RemoveAll(c => c.Key == ClassKey);
        foreach (var t in def.StationTypes)
            if (t.Stocks is { } st && st.TryGetValue(CabinM, out var v) && v.Length >= 2 && v[0] == 3f && v[1] == 3f) st[CabinM] = new[] { 1f, 1f };
    }
}
