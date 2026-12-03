namespace SpaceSim.Core.Model;

/// <summary>
/// Welle I (docs/POLITIK.md und docs/KAMPF.md „Welle I“): Befunde aus drei Spieltests mit dem Ziel „Supermacht“. Code-Vorgabe AUS = altes Verhalten, die
/// Standardwelt schaltet alles an. Ohne Spielerhandlung (kein Sitzverlust einer KI-Fraktion, kein Krieg mit dem Spieler) bleibt die NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- I1: Notsitz nicht mehr fast geschenkt ----

    /// <summary>
    /// Strenger Notsitz: nach dem Verlust des Hauptquartiers entsteht ein Not-Sitz nur in einem Sektor, den die Fraktion noch besitzt, der nicht der Sektor des
    /// gerade verlorenen Sitzes ist und in dem weder der Spieler noch ein Kriegsgegner Einfluss über <see cref="ContestedShare"/> hat oder eine Belagerung gegen
    /// sie läuft. Höchstens ein Not-Sitz je <see cref="SeatRelocationCooldownTicks"/>; der Rest wird nur beim ersten Mal erlassen (die Kasse zahlt dann
    /// <see cref="SeatRelocationFirstShare"/>), danach muss die Kasse die vollen Kosten tragen. Findet die Fraktion keinen Platz oder kein Geld, bleibt sie ohne
    /// Sitz (Regierungskrise, Handlungsfähigkeit meldet „kein Sitz“). Aus = alte Regel.
    /// </summary>
    public bool SeatRelocationStrict;
    /// <summary>Mindestabstand zweier Not-Sitze einer Fraktion (Ticks).</summary>
    public int SeatRelocationCooldownTicks = 24000;
    /// <summary>Anteil der Baukosten, den die Kasse beim ERSTEN Not-Sitz zahlt (der Rest wird einmal erlassen).</summary>
    public float SeatRelocationFirstShare = 0.75f;

    // ---- I2: besiegte Fraktion eingliedern ----

    /// <summary>Eine KI-Fraktion ohne eigenen Sektor und ohne Sitz kann der Spieler per Comms eingliedern („annex:&lt;F&gt;“).</summary>
    public bool AnnexDefeated;
    /// <summary>Grundpreis der Eingliederung (Senke aus der Spielerkasse).</summary>
    public float AnnexBaseCost = 20000f;
    /// <summary>Zusätzlich dieser Anteil der Baukosten jeder übernommenen Wirtschaftsstation.</summary>
    public float AnnexStationShare = 0.5f;

    // ---- I3: erobertes Fraktions-HQ umwidmen ----

    /// <summary>Ein erobertes (oder eigenes) Hauptquartier des Spielers kann in eine Sektor-Behörde umgewidmet werden („hqconvert:&lt;Station&gt;“).</summary>
    public bool HqConvert;
    /// <summary>Kosten der Umwidmung = Baukosten des Behördentyps × Baukostenfaktor × dieser Anteil (Senke).</summary>
    public float HqConvertCostShare = 0.5f;

    // ---- I4b: Sperren gelten auch für KI-Kampfschiffe ----

    /// <summary>
    /// Nutzerentscheidung (Nachtrag zu Punkt 4): KI-Kriegsschiffe routen mit ihrem echten Profil statt dem physischen (sie brechen keine Sperren mehr). Ziele
    /// hinter einer Sperre gelten für Angriff, Abwehr, Alarm und Geleit als unerreichbar — kein Befehl, kein Geisterauftrag. Aus = Kriegsschiffe brechen durch (alt).
    /// </summary>
    public bool WarshipsRespectLocks;

    // ---- I5: Sammeln auch bei laufender Spielerbelagerung ----

    /// <summary>Ein Sammelbefehl wartet auch dann auf seinen Anteil (oder die Frist), wenn der Spieler das Ziel schon belagert. Aus = sofort beitreten (alt).</summary>
    public bool MusterDuringPlayerSiege;

    // ---- I6: Fortschritt hält die Kriegsmüdigkeit auf ----

    /// <summary>
    /// In einem Krieg mit dem Spieler endet der Krieg nicht durch Müdigkeit, solange der Spieler Fortschritt macht (laufende Belagerung gegen die KI-Seite oder ein
    /// Verlust der KI-Seite in den letzten <see cref="WarProgressTicks"/>); harte Obergrenze <see cref="WarProgressMaxTicks"/> Kriegsdauer.
    /// </summary>
    public bool WarProgressHoldsWeariness;
    public int WarProgressTicks = 2400;
    public int WarProgressMaxTicks = 40000;
    /// <summary>
    /// Kürzere Friedens-Abklingzeit für eine neue Kriegserklärung des Spielers gegen eine Fraktion, die noch einen Sektor im Spielergebiet hält (an einen
    /// Spielersektor grenzend oder vom Spieler umkämpft). 0 = keine Ausnahme.
    /// </summary>
    public int PlayerRewarCooldownTicks;

    // ---- I7: Endspiel ----

    /// <summary>Meilenstein „Supermacht: alle Sektoren“ (Ereignis, Statistik).</summary>
    public bool SuperpowerGoal;
    /// <summary>Kaufangebot für NPC-Wirtschaftsstationen in eigenen Sektoren („stationbuy:&lt;Station&gt;“).</summary>
    public bool StationBuyOffers;
    /// <summary>Preis = Baukosten × dieser Faktor + Kasse der Station + Lager zum Grundpreis (an die Kasse des Besitzers).</summary>
    public float StationBuyFactor = 1.5f;
    /// <summary>Der Besitzer stimmt zu ab dieser Beziehung zum Spieler (oder wenn seine Fraktion besiegt ist / er keiner Fraktion angehört).</summary>
    public float StationBuyMinRelation = 0.2f;
}
