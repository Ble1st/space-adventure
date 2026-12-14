namespace SpaceSim.Core.Model;

/// <summary>
/// Fehlerrunde (Prüfer: 34 von 41 Kopfgeldaufträgen scheiterten, weil die Kaperer ~27 % der Zeit angedockt und damit nicht beschießbar lagen): Stellschraube als
/// eigener Teil der Regeln. Code-Vorgabe AUS = Welle-A-Verhalten; die Standardwelt schaltet sie an. Betrifft nur angenommene Aufträge des Spielers — ohne Spieler
/// bleibt die NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Kopfgeld: läuft die Frist ab, während das Ziel angedockt liegt (irgendwo — angedockt ist es nicht angreifbar) oder im Schutz seines Verstecks steht
    /// (<c>BountyMission.Sheltered</c>), scheitert der Auftrag straffrei wie in Welle A: Rückgabe ohne Ansehensverlust und Sperre, das Pfand kommt zurück.
    /// Aus: straffrei nur, wenn das Ziel das Versteck seit der Annahme nie verlassen hat (<see cref="BountyReachableTargets"/>).
    /// </summary>
    public bool BountyShelteredAtDeadline;
}
