namespace SpaceSim.Core.Model;

/// <summary>
/// Sprungsektoren ohne Tore (docs/ERKUNDUNG.md „Sprungsektoren ohne Tore“): Für die Sprungweite zählen bei Sektoren ohne ein einziges Tor zusätzlich die
/// Kartennachbarn (waagerecht, senkrecht, diagonal angrenzende Felder des Kartenrasters, <see cref="Sector.MapPosition"/>). Ein solcher Sektor ist nur per
/// Sprungantrieb (oder Wurmloch) erreichbar. Code-Vorgabe AUS (alte Regel: nur Tor-Hops), Standardwelt AN.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Kartennachbarn torloser Sektoren zählen als Sprung-Nachbarn (1 Sprung).</summary>
    public bool JumpMapNeighbours;
}
