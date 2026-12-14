namespace SpaceSim.Core.Model;

/// <summary>
/// Fehlerrunde 2 (docs/OFFENE-PUNKTE.md): die Fehlerbehebungen, die das Verhalten der NPC-Welt ändern, hängen an Schaltern (Code aus = altes Verhalten,
/// bitgleich; Standardwelt an). Fehlerbehebungen nur für Fehlerfälle (Absturz, Hänger, Geldleck des Spielers) haben keinen Schalter.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Händler/Schürfer/Sammler/Berger, denen durch ein ausgefallenes Modul die Fähigkeit fehlt (z. B. Frachtraum), fliegen trotzdem zur Reparatur — auch mit
    /// Restfracht —, und werden nach <see cref="ShipBankruptTicks"/> ohne Geld aus der Welt genommen (vorher hingen sie ewig: Fähigkeit weg → Freigabe vor Reparatursuche).
    /// </summary>
    public bool CrippledWorkerRepair;
    /// <summary>Die Nachladeuhren der Stations- und Torgeschütze laufen einmal je Tick statt einmal je Gefecht im Sektor (n Gefechte luden n-mal so schnell nach).</summary>
    public bool GunTimersPerTick;
    /// <summary>Der Wiedereintritt in ein Gefecht (<c>Engage.Rejoin</c>) lässt Reise, Befehl, Tarnung und Sprungladung wie der Eintritt ruhen.</summary>
    public bool RejoinSuspends;
}
