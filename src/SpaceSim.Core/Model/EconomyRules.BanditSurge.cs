namespace SpaceSim.Core.Model;

/// <summary>
/// Banditenwelle (docs/BANDITEN.md „Banditenwelle“): etablierte Banditenfraktionen werden zur Endspielmacht — Banditenfonds, Ausdehnung in herrenlose und
/// schwache Sektoren, wachsende Flotten, Raubzüge (Belagerungen) gegen Stationen der Reiche und des Spielers, Strafexpeditionen der Reiche, Zusammenschlüsse.
/// Stufen über <see cref="Simulation.BanditSurge.ApplyLevel"/> (0 normal, 1 stark, 2 entfesselt). Code-Vorgabe aus, die Standardwelt bleibt auf Stufe 0.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter der Banditenwelle (aus = Verhalten von Punkt 17/Welle G unverändert). Nur zusammen mit <see cref="BanditFactions"/>.</summary>
    public bool BanditSurgeActive;
    /// <summary>Gewählte Stufe (nur Anzeige/Messung; die Werte setzt <see cref="Simulation.BanditSurge.ApplyLevel"/>).</summary>
    public int BanditSurgeLevel;

    // ── Banditenfonds ──
    /// <summary>Anteil der Kasse über <see cref="BanditFundKeep"/>, der je Verwaltungsschritt in den Fonds wandert.</summary>
    public float BanditFundShare = 0.5f;
    /// <summary>Kassenbestand, der nicht in den Fonds geht.</summary>
    public float BanditFundKeep = 15000f;
    /// <summary>Obergrenze des Fonds (darüber bleibt das Geld in der Kasse; der Beuteanteil zieht es dort ab).</summary>
    public float BanditFundCap = 200000f;
    /// <summary>Tribut kleiner Piratengruppen nahe dem Bandengebiet: Anteil ihrer Kasse über 2000 Cr je Schritt in den Fonds.</summary>
    public float BanditTributeShare = 0.25f;
    /// <summary>Plünderung: Anteil der Kasse einer von Banditen zerstörten Station, der in den Fonds geht (Umbuchung, keine neue Geldquelle).</summary>
    public float BanditPlunderShare = 0.5f;

    // ── Ausdehnung ──
    /// <summary>Höchstens so viele Sektoren hält eine Banditenfraktion durch die Welle (Bremse gegen Schneeball).</summary>
    public int BanditSurgeMaxSectors = 4;
    /// <summary>Frühester Tick für Ausdehnung und Raubzüge.</summary>
    public long BanditSurgeAfterTicks = 20000;
    /// <summary>Abklingzeit zwischen zwei Ausbauten (Station in einem Zielsektor).</summary>
    public int BanditSurgeExpandTicks = 10000;
    /// <summary>Ausbau kostet Baukosten × Faktor (aus Fonds, dann Kasse).</summary>
    public float BanditSurgeExpandCostFactor = 2f;
    /// <summary>Herrenlose Zielsektoren höchstens so viele Sprünge vom Bandengebiet.</summary>
    public int BanditSurgeExpandJumps = 2;
    /// <summary>Schwache Sektoren (Besitzer-Einfluss ≤ <see cref="BanditSurgeWeakInfluence"/>) höchstens so viele Sprünge vom Bandengebiet.</summary>
    public int BanditSurgeWeakJumps = 1;
    /// <summary>Ein KI-Sektor gilt als schwach, wenn das Einflussgewicht des Besitzers höchstens so groß ist (Sektor-HQ = 4, Werk = 1).</summary>
    public float BanditSurgeWeakInfluence = 3f;
    /// <summary>Höchstens so viele Bandenstationen je eroberter/umkämpfter Sektor.</summary>
    public int BanditSurgeStationsPerSector = 3;
    /// <summary>Statt eines Lagers als erste Station einen weiteren Sitz bauen, wenn die Bande schon ≥ 2 Sektoren hält und genug Geld hat.</summary>
    public bool BanditSurgeBuildSeats;

    // ── Flotten ──
    /// <summary>Höchstzahl Schutz-/Kriegsschiffe (inklusive <see cref="BanditWarships"/>).</summary>
    public int BanditSurgeWarshipsMax = 5;
    /// <summary>Ein Kriegsschiff mehr je so viel Vermögen (Kasse + Fonds).</summary>
    public float BanditSurgeWealthPerWarship = 40000f;
    /// <summary>Schweres Modell, sobald das Vermögen <see cref="BanditSurgeHeavyWealth"/> erreicht.</summary>
    public string BanditSurgeHeavyModel = "bastion";
    public float BanditSurgeHeavyWealth = 120000f;
    /// <summary>Faktor auf den Unterhalt der Schutz-/Kriegsschiffe der Bande (Beutewirtschaft: billiger als ein Staat; 1 = wie Punkt 17).</summary>
    public float BanditSurgeUpkeepFactor = 1f;
    /// <summary>Zusätzliche Kaper-Kapazitätseinheiten höchstens …</summary>
    public float BanditSurgeRaiderUnitsMax = 2f;
    /// <summary>… eine je so viel Vermögen.</summary>
    public float BanditSurgeRaiderWealthPer = 50000f;

    // ── Raubzüge (Belagerungen) ──
    /// <summary>Abklingzeit zwischen zwei Raubzügen einer Bande.</summary>
    public int BanditSurgeSiegeTicks = 12000;
    /// <summary>Mindestens so viele einsatzbereite Kriegsschiffe für einen Raubzug.</summary>
    public int BanditSurgeSiegeMinShips = 2;
    /// <summary>Höchstens so viele Schiffe je Raubzug.</summary>
    public int BanditSurgeSiegeShips = 3;
    /// <summary>Ziele höchstens so viele Sprünge vom Bandengebiet.</summary>
    public int BanditSurgeSiegeJumps = 1;
    /// <summary>Raubzug endet spätestens nach so vielen Ticks.</summary>
    public int BanditSurgeSiegeMaxTicks = 6000;
    /// <summary>Auch Stationen des Spielers sind Ziele.</summary>
    public bool BanditSurgeSiegePlayer = true;
    /// <summary>Auch Behörden (Sektor-HQ, Polizeiwache; nie Hauptquartiere) sind Ziele.</summary>
    public bool BanditSurgeSiegeGovernment;

    // ── Strafexpeditionen der Reiche ──
    /// <summary>Eine von Banditen belagerte KI-Fraktion kauft Strafschiffe und greift Bandenstationen an.</summary>
    public bool BanditSurgeCounterStrike = true;
    /// <summary>Höchstzahl Strafschiffe je Fraktion.</summary>
    public int BanditSurgeCounterShips = 2;
    /// <summary>So lange nach dem letzten Raubzug gegen sie bleibt die Fraktion auf Strafexpedition.</summary>
    public int BanditSurgeCounterTicks = 20000;
    /// <summary>Erst nach so vielen Raubzügen gegen sie antwortet eine Fraktion mit einer Strafexpedition.</summary>
    public int BanditSurgeCounterSieges = 2;
    /// <summary>Raubzug: so viele einsatzbereite Kriegsschiffe bleiben am Sitz zurück.</summary>
    public int BanditSurgeHomeGuard = 1;

    // ── Zusammenschlüsse ──
    public bool BanditSurgeMerge = true;
    /// <summary>Frühester Tick und Abklingzeit (weltweit) für Zusammenschlüsse.</summary>
    public long BanditSurgeMergeAfterTicks = 30000;
    public int BanditSurgeMergeCooldownTicks = 30000;
    /// <summary>Kleine Piratengruppen schließen sich an, wenn ihr Versteck höchstens so viele Sprünge vom Bandengebiet liegt (0 = im Bandengebiet).</summary>
    public int BanditSurgeMergeJumps;
    /// <summary>Zwei Banditenfraktionen: die schwächere schließt sich an, wenn die stärkere mindestens Faktor × stärker ist (oder die schwächere sitzlos ist).</summary>
    public float BanditSurgeMergeRatio = 1.5f;
}
