namespace SpaceSim.Core.Model;

/// <summary>
/// Welle J (docs/POLITIK.md und docs/KAMPF.md „Welle J“): Befunde aus fünf Spieltests nach Welle I. Code-Vorgabe AUS = altes Verhalten, die Standardwelt
/// schaltet alles an. Ohne Spielerhandlung (keine Spielerfraktion, keine Sektorverluste an den Spieler, keine Spielerschiffe) bleibt die NPC-Welt bitgleich.
/// </summary>
public sealed partial class EconomyRules
{
    // ---- J1: Eingliedern lockern ----

    /// <summary>
    /// Nutzerentscheidung „Eingliedern lockern“: eine KI-Fraktion (Staat/Gilde) ohne eigenen Sektor ist eingliederbar, auch wenn ihr Sitz noch in einem fremden
    /// Sektor steht (Rumpffraktion mit Behörden und Kleinstationen in Spielersektoren). Aus = nur ohne Sektor UND ohne Sitz (Welle I).
    /// </summary>
    public bool AnnexWithForeignSeat;

    // ---- J2: Abgrund friedlich gewinnbar ----

    /// <summary>
    /// Im Sektor einer etablierten Banditenfraktion darf der Spieler trotz feindlicher Beziehung bauen (nur nicht im Krieg mit ihr und nicht hinter einer
    /// gegen ihn gerichteten Sperre); so gewinnt er den Sektor friedlich über Einfluss. Aus = feindliche Beziehung verbietet den Bau (alt).
    /// </summary>
    public bool PlayerBuildBanditSectors;

    // ---- J3: Revanchekrieg ----

    /// <summary>
    /// Eine KI-Fraktion, der der Spieler Sektoren abgenommen hat, darf ihm unabhängig von der Beziehung einen Revanchekrieg erklären (Kriegskasse, Stärke,
    /// Abklingzeiten wie unten). Aus = nur über die Beziehungsschwelle (alt; mit der Ansehens-Untergrenze von Welle C nie erreicht).
    /// </summary>
    public bool RevengeWars;
    /// <summary>Groll je Sektor, den die Fraktion im Krieg mit dem Spieler an ihn verlor.</summary>
    public float RevengeWarWarWeight = 1f;
    /// <summary>Groll je Sektor, den der Spieler ihr friedlich über Einfluss abnahm (0 = Einfluss zählt nicht).</summary>
    public float RevengeWarInfluenceWeight = 0.5f;
    /// <summary>Ab diesem Groll erklärt die Fraktion den Revanchekrieg.</summary>
    public float RevengeWarMinGrievance = 1f;
    /// <summary>Eigene Kriegsstärke mindestens dieser Anteil der Spielerstärke (nie gegen einen viel stärkeren Spieler).</summary>
    public float RevengeWarStrengthRatio = 1f;
    /// <summary>Abklingzeit je Fraktion zwischen zwei Revanchekriegen (Ticks).</summary>
    public int RevengeWarCooldownTicks = 60000;

    // ---- J6: Gefolgsschiff gibt auf ----

    /// <summary>
    /// Ein Spielerschiff mit Folge-/Begleitbefehl, dessen Reise zum Ziel wiederholt nicht angetreten werden kann (Ziel unerreichbar, pleite, kein
    /// Treibstoff), gibt nach <see cref="FollowGiveUpTries"/> Versuchen mit Grund auf statt ewig zu warten. Aus = wartet ewig (alt).
    /// </summary>
    public bool FollowGiveUp;
    public int FollowGiveUpTries = 6;

    // ---- J8: Not-Sitz nicht im gerade umkämpften Sektor ----

    /// <summary>
    /// Ein Not-Sitz entsteht nicht in einem Sektor, dessen Besitz in den letzten so vielen Ticks zwischen Spieler und KI wechselte (gerade zurückerobert).
    /// 0 = aus (alt).
    /// </summary>
    public int SeatStableTicks;
}
