namespace SpaceSim.Core.Model;

/// <summary>
/// Welle S (docs/POLITIK.md „Welle S“): Regierungsstationen des Spielers kosten zu viel — Messung mit Hauptquartier und mehreren Behörden zeigte
/// Unterhalt + Instandhaltung weit über den Sektorsteuern. Code-Vorgabe AUS = altes Verhalten (Welle F), die Standardwelt schaltet alles an.
/// Alles wirkt nur auf Regierungsstationen des Spielers — die NPC-Welt ohne Spielerreich bleibt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// S1: die Instandhaltung der Spieler-Regierungsgebäude folgt demselben Anteil wie der Unterhalt (<see cref="PlayerGovernmentUpkeepShare"/>) statt
    /// <see cref="PlayerGovernmentMaintenanceShare"/>. Aus = Welle F.
    /// </summary>
    public bool GovernmentMaintenanceLinked;

    /// <summary>S2: Sektorsteuern zahlen zuerst den Unterhalt der Behörden im selben Sektor (zweckgebundener Topf je Sektor). Aus = alles aus einer Kasse.</summary>
    public bool SectorTaxPaysAuthorities;
    /// <summary>S2: der Topf eines Sektors hält höchstens so viele Spieltage Unterhalt seiner Behörden (der Rest bleibt allgemeine Kasse).</summary>
    public float SectorTaxPoolDays = 3f;

    /// <summary>S3: Mengenrabatt je weiterer Spieler-Behörde (ohne Hauptquartier) auf den Unterhalt (0 = aus; 0,25 = −25 % je weiterer).</summary>
    public float GovernmentDiscountPerExtra;
    /// <summary>S3: höchster Mengenrabatt (0,5 = −50 %).</summary>
    public float GovernmentDiscountMax = 0.5f;
    /// <summary>S3: Unterhaltsfaktor der Polizeiwache (<see cref="PlayerPoliceType"/>) in einem Sektor mit eigenem Hauptquartier/eigener Sektorbehörde (1 = aus).</summary>
    public float PolicePairedFactor = 1f;

    /// <summary>S4: „Sparbetrieb“ je Spieler-Regierungsstation einschaltbar (halber Unterhalt, geringere Wirkung, Zoll ruht). Aus = nicht verfügbar.</summary>
    public bool GovernmentSaving;
    /// <summary>S4: Unterhaltsfaktor im Sparbetrieb.</summary>
    public float SavingUpkeepFactor = 0.5f;
    /// <summary>S4: Einflussfaktor im Sparbetrieb.</summary>
    public float SavingInfluenceFactor = 0.5f;
    /// <summary>S4: Faktor für Grundschutz (Sicherheit, Polizeistärke) im Sparbetrieb.</summary>
    public float SavingSecurityFactor = 0.5f;

    /// <summary>S5: Ausbaulinie „Effizienz“ — Kosten je Stufe als Anteil der Baukosten der Station (leer = aus; Länge = Stufenzahl).</summary>
    public List<float> EfficiencyCosts = new();
    /// <summary>S5: Unterhaltsminderung je Stufe (0,2 = −20 %, additiv).</summary>
    public float EfficiencyUpkeepCut = 0.2f;

    /// <summary>S6 (Nutzerentscheidung): Unterhaltsfaktor des eigenen Hauptquartiers des Spielers (1 = alt, 0,667 = ein Drittel weniger); wirkt über <c>GovernmentCosts.Factor</c> auch auf die Instandhaltung (S1).</summary>
    public float PlayerHqUpkeepFactor = 1f;
}
