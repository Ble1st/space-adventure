namespace SpaceSim.Core.Model;

/// <summary>
/// KI nutzt Sprungantriebe (docs/FORSCHUNG.md „KI springt“): KI-Schiffe mit Befehl (Marine, Polizei, Piraten, Bauschiffe der Fraktionen) springen, wenn der
/// Torweg zum Ziel gesperrt/zerstört ist oder der Sprung mindestens <see cref="AiJumpMinSaveTicks"/> spart. Code-Vorgabe AUS (alte Regel), Standardwelt AN.
/// Spielerschiffe springen nie von selbst.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>KI-Schiffe mit Befehl nutzen ihren Sprungantrieb.</summary>
    public bool AiJumpDrives;
    /// <summary>Mindestersparnis (Ticks) gegenüber dem Torweg, damit ein erreichbares Ziel per Sprung angeflogen wird.</summary>
    public float AiJumpMinSaveTicks = 300f;
}
