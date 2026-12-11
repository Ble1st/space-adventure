namespace SpaceSim.Core.Model;

/// <summary>
/// Bauauftrag an der Werft (docs/SCHIFFE.md „Bauauftrag an der Werft“): fehlt im Werftlager ein Teil (Bausatz oder Modul-Ware), kann der Spieler das Schiff
/// in Auftrag geben statt es sofort zu kaufen. Gleiche Mechanik wie die Großkampfschiff-Aufträge der KI (Welle E, <see cref="Simulation.CapitalOrders"/>):
/// Regalziele steigen um den Restbedarf, vorhandene Teile werden reserviert, Montage erst wenn alles da ist. Anzahlung beim Auftrag, Rest bei der Abholung
/// zum festen Auftragspreis. Code-Vorgabe AUS (kein Auftrag möglich, NPC-Welt unverändert), die Standardwelt schaltet es an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter: Spieler kann an Werft/Handelsstation Schiffe in Auftrag geben, wenn Teile fehlen.</summary>
    public bool PlayerShipOrders;
    /// <summary>Montagezeit je Klassengröße S, M, L, XL (Ticks; 4 Ticks = 1 s), beginnt erst, wenn ALLE Teile reserviert sind und ein Platz frei ist.</summary>
    public List<int> PlayerOrderAssemblyTicks = new() { 240, 480, 960, 1200 };
    /// <summary>Anzahlung beim Auftrag als Anteil am festen Auftragspreis.</summary>
    public float PlayerOrderDepositShare = 0.25f;
    /// <summary>Stornogebühr als Anteil am Auftragspreis (geht an die Werft, wird von der Anzahlung abgezogen).</summary>
    public float PlayerOrderCancelFeeShare = 0.10f;
    /// <summary>Höchstens so viele offene Aufträge je Spieler (abholbereite zählen mit).</summary>
    public int PlayerOrderMax = 3;
    /// <summary>Höchstens so viele offene XL-Aufträge je Spieler.</summary>
    public int PlayerOrderMaxXl = 1;
    /// <summary>Fehlen nach so vielen Ticks noch Teile, kommt eine Nachricht mit der Fehlliste (danach wieder im selben Abstand). 57 600 = 4 Spielstunden.</summary>
    public int PlayerOrderReminderTicks = 57600;

    /// <summary>Montagezeit einer Klassengröße (Liste zu kurz: letzter Wert; leer: <see cref="CapitalAssemblyTicks"/>).</summary>
    public int PlayerOrderAssemblyOf(SlotSize size)
    {
        if (PlayerOrderAssemblyTicks.Count == 0) return CapitalAssemblyTicks;
        int i = Math.Min((int)size, PlayerOrderAssemblyTicks.Count - 1);
        return Math.Max(1, PlayerOrderAssemblyTicks[i]);
    }
}
