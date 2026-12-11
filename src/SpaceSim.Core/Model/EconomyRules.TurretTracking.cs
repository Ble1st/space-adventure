namespace SpaceSim.Core.Model;

/// <summary>
/// „Türme richten aus“ (docs/KAMPF.md): der Drehwinkel eines Turms ist Spielzustand. Code-Vorgabe = alte Regel (jeder Turm feuert, sobald das Ziel in
/// Reichweite ist, die Drehung in der Ansicht ist reine Optik), die Standardwelt schaltet ein. Gespeichert wie alle Regeln (additiv, v17).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Turmwaffen (Laser, Massebeschleuniger) feuern erst, wenn der Turm auf das Ziel zeigt; Werfer sind selbstlenkend (Bogen <see cref="LauncherArcDegrees"/>).</summary>
    public bool TurretTracking;
    /// <summary>Drehgeschwindigkeit eines Turms in Grad je Sekunde nach Modulgröße S/M/L/XL (je Modul überschreibbar über den Wert <c>turnRate</c>).</summary>
    public float TurretTurnRateS = 180f, TurretTurnRateM = 90f, TurretTurnRateL = 45f, TurretTurnRateXL = 30f;
    /// <summary>Ein Turm feuert, wenn seine Richtung höchstens so viele Grad vom Ziel abweicht.</summary>
    public float TurretAimToleranceDegrees = 5f;
    /// <summary>Raketenwerfer lenken selbst: voller Öffnungswinkel um die Stellungsrichtung (Grad, 270 = ±135°), unabhängig vom Slotbogen.</summary>
    public float LauncherArcDegrees = 270f;
    /// <summary>Linien-Gefecht (andere Sektoren, ohne Winkel): nach einem Zielwechsel braucht jeder Turm die Zeit einer halben Wendung (Grad ÷ Drehgeschwindigkeit).</summary>
    public float TurretLineAlignDegrees = 90f;
}
