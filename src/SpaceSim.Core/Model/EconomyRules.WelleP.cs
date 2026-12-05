namespace SpaceSim.Core.Model;

/// <summary>
/// Welle P (docs/POLITIK.md „Welle P“): Nachbesserungen nach den Spieltests 51–56. Code-Vorgabe AUS = altes Verhalten (Welle O), die Standardwelt schaltet
/// alles an. Alles wirkt nur mit Spielerreich, Spieleraktion oder im Endspiel (Händlerfonds) — die NPC-Welt ohne Spieler bleibt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- B1: Vertragsanschluss erreichbar ----

    /// <summary>
    /// B1: die Beziehungsschwelle des Vertragsanschlusses ist höchstens die Obergrenze der Spenden (<see cref="DonationMaxRelation"/>, 0,45) — vorher verlangte der
    /// Vertrag 0,5, Spenden enden bei 0,45, der Weg war unerreichbar. Spenden bleiben bei 0,45: höher gekauft wäre das Geld auch der Weg zu Bündnissen
    /// (<see cref="PlayerAllianceMinRelation"/> 0,5) und den Verbündeten-Rechten an Toren. Aus = <see cref="TreatyMinRelation"/>.
    /// </summary>
    public bool TreatyAtDonationCap;
    /// <summary>B1: größte Sektorzahl einer Vertragsfraktion (0 = <see cref="TreatyMaxSectors"/>).</summary>
    public int TreatyMaxSectorsP;
    /// <summary>B1: jede Sektorzahl über 2 hebt die Ablöse um diesen Anteil (Ablöse × (1 + k × (n − 2))). 0 = aus.</summary>
    public float TreatyExtraSectorPrice;
    /// <summary>B1: Stärke der Vertragsfraktion im Vergleich zusätzlich je eigenem Sektor (Gebiet zählt, nicht nur Polizei und Geld). 0 = aus.</summary>
    public float TreatySectorStrength;
    /// <summary>B1: … und je fertiger eigener Station.</summary>
    public float TreatyStationStrength;
    /// <summary>B1: nötiges Stärkeverhältnis, wenn Gebiet und Stationen beidseitig zählen (0 = <see cref="TreatyStrengthRatio"/>).</summary>
    public float TreatyStrengthRatioP;

    // ---- B2: Wirtschaftseinfluss ohne Flut ----

    /// <summary>
    /// B2a: der Wirtschaftseinfluss (Welle O B2) wirkt abgestuft schon ab der Hälfte der Wirtschaftsstationen des Besitzers und erreicht bei Gleichstand den vollen
    /// Faktor (vorher: erst bei „mehr als der Besitzer“, dann sprunghaft). Aus = Welle O.
    /// </summary>
    public bool PlayerEconomyInfluenceGraded;
    /// <summary>B2a: voller Faktor der abgestuften Regel (0 = <see cref="PlayerEconomyInfluenceFactor"/>).</summary>
    public float PlayerEconomyInfluenceFactorP;
    /// <summary>
    /// B2b: der Besitzer baut je Sektor höchstens alle so viele Ticks eine Gegenbehörde (Welle B), gemessen am Baudatum seiner Stationen der Gegenbau-Typen dort
    /// (zustandslos). 0 = aus (alter Takt: alle <see cref="PlayerContestReactTicks"/>).
    /// </summary>
    public int PlayerContestCounterCooldown;
    /// <summary>B2b: höchstens so viele Stationen der Gegenbau-Typen des Besitzers je Sektor insgesamt (vorhandene zählen mit). 0 = aus (nur je Typ gedeckelt).</summary>
    public int PlayerContestCounterTotal;

    // ---- B3: Händlerzuschuss ----

    /// <summary>B3: Medianschwelle des Händlerzuschusses (0 = <see cref="TraderGrantMedian"/>).</summary>
    public float TraderGrantMedianP;
    /// <summary>B3: Tagesdeckel des Händlerzuschusses (0 = <see cref="TraderGrantPerDay"/>).</summary>
    public float TraderGrantPerDayP;
    /// <summary>B3: arme Händler werden bis auf diesen Betrag aufgefüllt (0 = <see cref="NewShipStartCredits"/>).</summary>
    public float TraderGrantTarget;
    /// <summary>
    /// B3: freie Händler unter diesem Betrag werden auch dann aufgefüllt, wenn der Median über der Schwelle liegt (Rettung knapp vor der Pleite; Messung
    /// <c>--annexall</c>: die Pleiten kamen von einzelnen armen Händlern bei gutem Median). 0 = aus.
    /// </summary>
    public float TraderGrantRescueBelow;

    // ---- B4: Geldsenken ----

    /// <summary>
    /// B4a: bei jeder Eingliederung durch den Spieler (gewöhnlich und per Vertrag) gehen die Behörden der Fraktion in Sektoren, die danach dem Spieler gehören
    /// (seine eigenen und die ihren beim Vertrag), an den Spieler statt zu verschwinden — sonst hatte der Sektor keine Behörde mehr und Prestige ruhte, ohne
    /// dass der Spieler es erfuhr. Aus = Welle O.
    /// </summary>
    public bool AnnexKeepsAuthorities;
    /// <summary>B4b: Produktion je Ausbaustufe (0 = <see cref="StationUpgradeProduction"/>).</summary>
    public float StationUpgradeProductionP;
    /// <summary>B4b: Stationshülle steigt je Stufe um diesen Anteil. 0 = aus.</summary>
    public float StationUpgradeHullShare;

    // ---- B5: Einzelfehler ----

    /// <summary>
    /// B5a: die Koalition zerfällt wegen des Sektoranteils erst, wenn er so viele Ticks ununterbrochen unter <see cref="CoalitionBreakShare"/> lag (ein kurz
    /// verlorenes Hauptquartier im Krieg löste sie sofort auf); die Meldung nennt den Anteil. 0 = aus (sofort).
    /// </summary>
    public int CoalitionBreakTicks;
}
