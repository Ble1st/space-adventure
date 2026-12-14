namespace SpaceSim.Core.Model;

/// <summary>
/// Baustellen: keine fertige Station, kein Andocken (docs/STATIONEN.md „Baustelle ohne Liegeplatz“). Code aus = alter Ablauf (Ankunft am Andockpunkt = angedockt,
/// bitgleich), Standardwelt an. Gespeichert wie alle Regeln (additiv, v17).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Eine Baustelle (<see cref="Station.Site"/>) ist kein Liegeplatz: ein Schiff, das an ihrem Andockpunkt ankommt, liegt nicht angedockt (<c>Ship.DockedAt</c> bleibt leer,
    /// es parkt sichtbar am Rand), und der Spieler kann dort nicht andocken — er übergibt Material im Raum (<c>SiteHandover</c>). Lieferung, Treuhandzahlung und Bau
    /// laufen unverändert über den Handel (<c>TradeActions</c>).
    /// </summary>
    public bool SiteNoDock;
    /// <summary>Reichweite der Materialübergabe: Abstand zur Außenhaut der Baustelle (Einheiten, wie das Andocken: 40).</summary>
    public float SiteHandoverRange = 40f;
}
