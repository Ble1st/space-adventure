namespace SpaceSim.Core.Model;

/// <summary>
/// Welle M (docs/POLITIK.md „Welle M“): mehr Gegendruck der KI gegen einen übermächtigen Spieler. Code-Vorgabe AUS = altes Verhalten, die Standardwelt
/// schaltet alles an. Ohne Spielerreich, Spielerkrieg und besiegte KI-Fraktion bleibt die NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- M1: KI gliedert KI ein ----

    /// <summary>
    /// Eine KI-Fraktion (Staat/Gilde) gliedert eine besiegte KI-Fraktion (<see cref="Simulation.Annexation.Defeated"/>) ein, wenn sie mit ihr im Krieg ist oder
    /// war (<see cref="AiAnnexWarMemoryTicks"/>) oder diese Stationen in ihren Sektoren hat, und die Ablöse (Preisformel des Spielers ×
    /// <see cref="AiAnnexPriceFactor"/>) aus dem verfügbaren Geld zahlen kann. Erst nach <see cref="AiAnnexGraceTicks"/> Besiegtsein — so lange kann der Spieler
    /// zuvorkommen. Aus = nur der Spieler gliedert ein.
    /// </summary>
    public bool AiAnnex;
    /// <summary>Frist zwischen „besiegt“ und der KI-Eingliederung (der Spieler kann in dieser Zeit selbst eingliedern).</summary>
    public int AiAnnexGraceTicks = 2400;
    /// <summary>So lange nach dem Frieden zählt ein Krieg als Anspruch auf die Eingliederung.</summary>
    public int AiAnnexWarMemoryTicks = 60_000;
    /// <summary>Faktor auf die Ablöse (<see cref="AnnexBaseCost"/> + <see cref="AnnexStationShare"/> × Baukosten der Wirtschaftsstationen).</summary>
    public float AiAnnexPriceFactor = 1f;

    // ---- M2: Koalition gegen einen übermächtigen Spieler ----

    /// <summary>
    /// Hält die Spielerfraktion mindestens <see cref="CoalitionFormShare"/> der Sektoren, die Fraktionen gehören (Spieler + KI-Staaten/-Gilden, ohne Banditen
    /// und herrenlose Sektoren), und mindestens <see cref="CoalitionMinSectors"/> Sektoren, schließen sich die kriegsfähigen KI-Fraktionen zu einer Koalition
    /// zusammen (Bündnisse untereinander ohne Beziehungsschwelle); unter <see cref="CoalitionBreakShare"/> löst sie sich auf (Hysterese). Aus = keine Koalition.
    /// </summary>
    public bool Coalition;
    public float CoalitionFormShare = 0.4f;
    public float CoalitionBreakShare = 0.3f;
    public int CoalitionMinSectors = 3;
    /// <summary>Mindestens so viele Mitglieder, sonst keine Koalition.</summary>
    public int CoalitionMinMembers = 2;
    /// <summary>Abklingzeit nach dem Ende einer Koalition, bevor eine neue entsteht.</summary>
    public int CoalitionCooldownTicks = 24_000;
    /// <summary>Einmaliger Beziehungsabzug jedes Mitglieds zum Spieler beim Beitritt (nie unter <see cref="PlayerStandingFloor"/>).</summary>
    public float CoalitionRelationLoss = 0.1f;
    /// <summary>So lange nach der Gründung erklärt die Koalition frühestens gemeinsam den Krieg.</summary>
    public int CoalitionDeclareDelayTicks = 2400;
    /// <summary>Abklingzeit zwischen zwei gemeinsamen Kriegserklärungen.</summary>
    public int CoalitionWarCooldownTicks = 40_000;
    /// <summary>Gemeinsame Erklärung nur, wenn die summierte Kriegsstärke der Mitglieder mindestens dieser Anteil der Spielerstärke ist.</summary>
    public float CoalitionStrengthRatio = 0.6f;
    /// <summary>Mindestdauer eines Koalitionskriegs, bevor der Spieler Waffenstillstand oder Frieden verhandeln kann.</summary>
    public int CoalitionMinWarTicks = 4800;
    /// <summary>Höchstens so viele Kriege des Spielers gleichzeitig durch Beitritte und Erklärungen der Koalition.</summary>
    public int CoalitionMaxPlayerWars = 3;

    // ---- M3: KI-Flotte wächst mit der Spielerstärke ----

    /// <summary>
    /// Im Krieg gegen den Spieler oder als Koalitionsmitglied steigen die Obergrenzen der Kriegsschiffe (<see cref="WarshipsPerWar"/>,
    /// <see cref="MaxWarshipsPerFaction"/>) um 1 je <see cref="AiFleetStrengthPerWarship"/> Spielerstärke (höchstens <see cref="AiFleetMaxWarships"/>) und die der
    /// Großkampfschiffe um 1 je <see cref="AiFleetStrengthPerCapital"/> (höchstens <see cref="AiFleetMaxCapital"/>, Abklingzeit
    /// <see cref="AiFleetCapitalCooldownTicks"/>). Gekauft wird weiter nur aus dem verfügbaren Geld über der Rücklage. Aus = feste Obergrenzen.
    /// </summary>
    public bool AiFleetScaling;
    public float AiFleetStrengthPerWarship = 150f;
    public int AiFleetMaxWarships = 8;
    public float AiFleetStrengthPerCapital = 500f;
    public int AiFleetMaxCapital = 3;
    /// <summary>Abklingzeit zwischen Großkampfschiff-Aufträgen, solange die Skalierung gilt (0 = <see cref="CapitalOrderCooldownTicks"/>).</summary>
    public int AiFleetCapitalCooldownTicks = 20_000;
}
