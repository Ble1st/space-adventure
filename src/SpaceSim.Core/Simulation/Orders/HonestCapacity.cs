using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle H2 (<see cref="EconomyRules.FleetCapacityHonest"/>): die Befehlskapazität des Spielers gilt für jedes freie Spielerschiff, auch wo ein Aufrufer
/// <c>ignoreCapacity</c> setzt. Verbandsmitglieder zählen über ihren Verband, Bordjäger über ihren Träger, NPC-Schiffe nie. Rein, ohne Zustand.
/// </summary>
public static class HonestCapacity
{
    /// <summary>Bindet die Kapazität dieses Schiff trotz <c>ignoreCapacity</c>? (Regel an, Spielerschiff, nicht im Verband, kein Bordjäger.)</summary>
    public static bool Binds(Universe u, Ship ship) =>
        u.Rules.FleetCapacityHonest && ship.IsPlayer && ship.Squadron.Value == 0 && ship.CarrierHome.Value == 0;

    /// <summary>Braucht dieses Schiff für einen Befehl einen <b>neuen</b> Einzelbefehl (Spielerschiff, frei, ohne laufenden Befehl)?</summary>
    public static bool NeedsSingle(Ship s) => s.IsPlayer && s.Command is null && s.Squadron.Value == 0 && s.CarrierHome.Value == 0;

    /// <summary>Freie Einzelbefehle des Spielers (Kapazität minus laufende Einzelbefehle, nie negativ).</summary>
    public static int Free(Universe u) => Math.Max(0, Commands.Capacity(u, u.PlayerActor).Ships - Commands.Commanded(u, u.PlayerActor));

    /// <summary>Meldung für abgewiesene Schiffe: „n Schiffe ohne freien Einzelbefehl – erst einen Verband bilden“.</summary>
    public static string RefusedText(int n) =>
        $"{n} Schiff{(n == 1 ? "" : "e")} ohne freien Einzelbefehl – erst einen Verband bilden";
}
