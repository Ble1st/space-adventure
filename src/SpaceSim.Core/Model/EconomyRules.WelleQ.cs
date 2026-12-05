namespace SpaceSim.Core.Model;

/// <summary>
/// Welle Q (docs/POLITIK.md „Welle Q“): Nachbesserungen nach den Spieltests 57–62. Code-Vorgabe AUS = altes Verhalten (Welle P), die Standardwelt schaltet
/// alles an. Alles wirkt nur mit Spielerreich, Spieleraktion oder im Endspiel (Händlerfonds) — die NPC-Welt ohne Spieler bleibt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- B1: Händlerzuschuss auch für Firmenschiffe ----

    /// <summary>
    /// B1: Median und Zuschuss des Händlerfonds (Welle O/P) zählen außer freien KI-Händlern auch KI-Händler und -Schürfer der Firmen (beförderte Unabhängige)
    /// und freie Schürfer — keine Schiffe von Staats-/Gildenfraktionen, Spieler, Banditen, keine Schmuggler. Befund Test 60: im Endspiel sind ~70 Händler
    /// Firmenschiffe, nur ~9 frei; der Fonds stand ungenutzt bei 500 000. Geld nur aus dem Fonds. Aus = nur freie Händler.
    /// </summary>
    public bool TraderGrantFirms;

    // ---- B2: Strafexpedition ----

    /// <summary>
    /// B2: ein Angriff des Spielers auf eine etablierte Banditenfraktion ist kein Verbrechen, solange sie eine Station besitzt (auch in Spielersektoren) oder
    /// Zoll/Sperre gegen ihn erhebt. Welle O verlangte einen eigenen Sektor mit Zoll — nach dem Einflussgewinn des Spielers war der Angriff auf Sitz und Werke
    /// wieder „assault_station“. Aus = Welle O.
    /// </summary>
    public bool BanditPunitiveStations;

    // ---- B3: Stationsausbau ----

    /// <summary>
    /// B3: Kosten je Ausbaustufe als Anteil der Baukosten (leer = <see cref="StationUpgradeCosts"/>). Befund Test 61: 6 Mio. für alle auf Stufe 3 brachten
    /// ~4 Cr/Tick — Amortisation ~100 Spielstunden. Mehr Ertrag ohne Geldschöpfung gibt es nicht (der Absatz begrenzt), also billiger.
    /// </summary>
    public List<float> StationUpgradeCostsQ = new();

    // ---- B4: Vertrag ----

    /// <summary>
    /// B4a: nach einem Vertragsanschluss entsteht so viele Ticks keine Koalition aus dem gestiegenen Sektoranteil (der Anschluss ist freiwillig; die übrigen
    /// Fraktionen tragen ihn erst nach). 0 = aus (sofort).
    /// </summary>
    public int TreatyCoalitionGraceTicks;
    /// <summary>B4b: größte Sektorzahl einer Vertragsfraktion (0 = <see cref="TreatyMaxSectorsP"/>). Die Ablöse steigt weiter je Sektor über 2.</summary>
    public int TreatyMaxSectorsQ;

    /// <summary>
    /// A2-Befund (Botlauf ab Spielstand Test 58): gehört der Sektor dem Spieler, galt der Wirtschaftsfaktor (Welle O/P) nicht mehr — sein Einfluss fiel auf das
    /// Grundgewicht zurück, der alte Besitzer holte den Sektor nach der Haltefrist zurück, Abgrund wechselte alle 4800 Ticks hin und her. Mit der Regel gilt
    /// der Faktor im eigenen Sektor weiter, gemessen an der stärksten KI-Fraktion mit Stationen dort. Aus = Welle P.
    /// </summary>
    public bool EconomyInfluenceKeepsOwned;

    // ---- B5: Koalitionszähler ----

    /// <summary>
    /// B5: für den Zerfall „nicht gewachsen“ (Welle N) zählen nur Kriege, die ein Koalitionsmitglied dem Spieler erklärt hat (kein Beitrittskrieg). Befund
    /// Test 62: Kriege, die der Spieler selbst einem Mitglied erklärte, zählten mit — die Koalition zerfiel durch seine eigenen Angriffe. Aus = Welle N.
    /// </summary>
    public bool CoalitionGrowthTheirWars;

    // ---- B6: Hinweis „ohne Behörde“ ----

    /// <summary>
    /// B6: jede Eingliederung und jeder Vertrag nennt den Behördenstand der eigenen Sektoren — fehlt eine, den Hinweis „ohne Behörde“, sonst „alle eigenen
    /// Sektoren haben eine Behörde“ (Befund Test 61: bei Delmor/Stellan hatten alle Sektoren eine; ohne Zeile sah das wie ein vergessener Hinweis aus).
    /// </summary>
    public bool AnnexAuthorityAlways;
}
