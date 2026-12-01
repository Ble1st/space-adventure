namespace SpaceSim.Core.Model;

/// <summary>
/// Welle H2 (docs/FLOTTEN.md Abschnitt 19): die Befehlskapazität des Spielers wird nicht mehr umgangen. Code-Vorgabe AUS = altes Verhalten, die Standardwelt
/// schaltet es an. Betrifft nur Spielerschiffe: NPC-Befehle (Polizei, Piraten, Banditen, Söldner, Herrenlose) bleiben, wie sie sind.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Ehrliche Befehlskapazität: ein freies Spielerschiff (nicht im Verband, kein Bordjäger) bekommt einen neuen Einzelbefehl nur bis zur Kapazität — auch
    /// dort, wo der Kern bisher <c>ignoreCapacity</c> setzte (Flügelangriff mit Sammelpunkt, Sammelpunkt, Konvoi, übernommenes Pannenschiff, Werkzeuge). Was
    /// darüber liegt, wird abgewiesen und in der Meldung genannt („n Schiffe ohne freien Einzelbefehl – erst einen Verband bilden“). Verbandsmitglieder zählen
    /// über den Verband. Aus = alte Regel.
    /// </summary>
    public bool FleetCapacityHonest;
}
