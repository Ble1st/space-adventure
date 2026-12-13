namespace SpaceSim.Core.Model;

/// <summary>
/// Handytest „Türme, Raketen, Polizei“ (docs/KAMPF.md): zwei Schalter, Code-Vorgabe = aus (Welt bitgleich), die Standardwelt schaltet ein. Gespeichert wie alle Regeln (additiv, v17).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Raketen fliegen nach dem Start zuerst <see cref="MissileStraightMeters"/> geradeaus (Werferrichtung) und drehen dann zum Ziel (nur räumliche Gefechte).</summary>
    public bool MissileLaunchStraight;
    /// <summary>Länge des Geradeausflugs nach dem Start in Metern.</summary>
    public float MissileStraightMeters = 10f;
    /// <summary>Strecke in Metern, über die die Rakete danach weich vom Geradeaus auf die Gerade zum Ziel einschwenkt.</summary>
    public float MissileTurnMeters = 14f;

    /// <summary>Angriffe des Spielers auf Gesetzlose (Piraten, Banditen und ihre Mitglieder, gesuchte oder mit der Behörde verfeindete Ziele) sind kein Verbrechen: keine Fahndung, kein Ansehensverlust, keine Polizei gegen den Spieler.</summary>
    public bool LawfulTargets;
}
