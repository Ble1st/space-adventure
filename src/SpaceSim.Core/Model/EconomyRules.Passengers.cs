namespace SpaceSim.Core.Model;

/// <summary>
/// Fahrgastsystem der KI (docs/FLOTTEN.md Abschnitt 13, „Linienverkehr“): bewohnte Stationen erzeugen Fahrgastaufkommen nach Größe, Staats- und Gildenfraktionen
/// betreiben feste Linien mit Linienschiffen (Pelikan), kleine Taxis fahren kurze Strecken nach Abruf. Das Aufkommen ist <b>getrennt vom Auftragsbrett des
/// Spielers</b> (<see cref="Missions.PassengerMission"/>): NPC-Fahrgäste nehmen dem Spieler keine Aufträge weg. Code-Vorgabe = aus (Welt bitgleich: der Inhalt
/// <see cref="Content.PassengerContent"/> wird dann nicht geladen, kein Zustand, kein Zufall); die Standardwelt schaltet es an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter des NPC-Fahrgastverkehrs: aus = <see cref="Simulation.PassengerSystem"/> läuft nicht, die Flottenaufgaben „liner“/„taxi“ haben Grenze 0.</summary>
    public bool NpcPassengers;
    /// <summary>Kapazitätsgrenze der Linienschiffe (Aufgabe „liner“, 1 Einheit je Schiff; Standardwelt 6).</summary>
    public float MaxLiners;
    /// <summary>Kapazitätsgrenze der Taxis (Aufgabe „taxi“, 1 Einheit je Schiff; Standardwelt 4).</summary>
    public float MaxTaxis;
    /// <summary>Stationstypen, die bewohnt sind und Fahrgäste erzeugen (Code: keine; die Standardwelt nennt Hauptquartiere, Sektor-HQ, Kolonien, Handelsstationen, Planetenhandel, Werften, Forschung).</summary>
    public List<string> PassengerStationTypes = new();
    /// <summary>Fahrgäste je Tick und Stationsgröße (S, M, L, XL; XS erzeugt keine).</summary>
    public float[] PassengerRate = { 0.004f, 0.01f, 0.02f, 0.03f };
    /// <summary>Höchstzahl wartender Fahrgäste je Stationsgröße (S, M, L, XL).</summary>
    public float[] PassengerPool = { 20f, 40f, 60f, 80f };
    /// <summary>Fahrpreis je Fahrgast: Grundpreis plus <see cref="PassengerFarePerTick"/> × Fahrzeit (Ticks).</summary>
    public float PassengerFareBase = 10f;
    public float PassengerFarePerTick = 0.015f;
    /// <summary>Die Abfahrtstation zahlt das Fahrgeld nur aus Kasse über dieser Reserve und höchstens zu diesem Anteil der Kasse über der Reserve je Abfahrt.</summary>
    public float PassengerStationReserve = 300f;
    public float PassengerPayShare = 0.25f;
    /// <summary>Linien je Fraktion (1…Wert, nach Zahl der bewohnten Stationen) und höchste Sprungzahl zwischen zwei Haltestellen.</summary>
    public int LinesPerFaction = 3;
    public int LineMaxHops = 3;
    /// <summary>Linienschiff wartet an einer Haltestelle höchstens so viele Ticks auf Fahrgäste (nach der Andock-Verweilzeit), bei Auslastung ab <see cref="LinerBoardShare"/> fährt es sofort.</summary>
    public int LinerWaitTicks = 200;
    public float LinerBoardShare = 0.75f;
    /// <summary>Taxi: längste Fahrt (Ticks Reisezeit) und kleinste Zahl wartender Fahrgäste, für die es sich auf den Weg macht.</summary>
    public int TaxiMaxTicks = 900;
    public float TaxiMinWaiting = 3f;
    /// <summary>Lösegeld je Fahrgast beim Überfall auf ein Linienschiff (aus der Betriebskasse des Schiffs, höchstens deren Bestand) und Ansehensverlust der Betreiberfraktion gegenüber dem Täter beim Verlust.</summary>
    public float PassengerRansomPerPax = 30f;
    public float LinerLossRelation = 0.05f;
    /// <summary>Polizeigeleit: Linienschiffe in Sektoren mit Gefahr ab diesem Wert (Lagekarte) zählen für Streifen doppelt (Bevorzugung).</summary>
    public float LinerEscortRisk = 0.15f;
    /// <summary>Mindestabstand zwischen zwei Käufen für dieselbe Fraktion (Ticks).</summary>
    public int LinerBuyCooldownTicks = 1500;
}
