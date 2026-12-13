namespace SpaceSim.Core.Model;

/// <summary>
/// Geldverlauf-Runde (Handytest „Spionagesatellit macht richtig Schotter“): gefundene Geldquelle bei eigenen Kleinstationen. Code-Vorgabe = alte Regel,
/// die Standardwelt schaltet ein. Gespeichert wie alle Regeln (additiv, v17).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Keine Gelddruckerei über eigene Stationen: ein im Debug-Bereich erzeugter Stationskörper beginnt mit leerer Kasse (vorher 10 000 Cr aus
    /// <c>StationFactory.Create</c>, die der Spieler mit „Umbuchen“ in seine Kasse ziehen konnte — ein Satellit für 1 200 Cr Baukosten war so eine Geldquelle), und
    /// aus Kleinstationen (Satellit, Waffenstellungen; Regierungsform Außenposten, ohne Handel) lässt sich nichts abheben. Aus = altes Verhalten.
    /// </summary>
    public bool PlayerStationNoMint;
}
