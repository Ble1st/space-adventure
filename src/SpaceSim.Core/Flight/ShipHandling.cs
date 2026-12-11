using SpaceSim.Core.Model;

namespace SpaceSim.Core.Flight;

/// <summary>Fahreigenschaften eines Schiffs: Drehrate (rad/s und Grad/s), Beschleunigung und Bremsverzögerung (Einheiten/s²).</summary>
public readonly record struct Handling(float TurnRad, float Accel, float Brake, bool Sized)  /* Sized = eine der beiden Regeln ist an: dynamische Anzeige (Triebwerksglühen, Steuerdüsen) */
{
    public float TurnDeg => TurnRad * 180f / MathF.PI;
}

/// <summary>
/// Reine Regel (Wenden und Steuerdüsen): Drehrate nach Größenklasse, Schub aus Schub/Masse. Schalter aus = die alten Zahlen (Spieler 3,2 rad/s, 40/60; Gefecht
/// <see cref="EconomyRules.CombatTurnRate"/>). Kein Zufall, keine Zustände.
/// </summary>
public static class ShipHandling
{
    public const float OldAccel = 40f, OldBrake = 60f;
    static readonly float[] DefaultDeg = { 120f, 75f, 40f, 25f };

    static int Index(SlotSize? s) => s switch { SlotSize.S => 0, SlotSize.M => 1, SlotSize.L => 2, SlotSize.XL => 3, _ => 0 };

    /// <summary>Drehrate in Grad/s für die Größenklasse; Schalter aus: <see cref="EconomyRules.CombatTurnRate"/> (NPC-Gefecht alt).</summary>
    public static float TurnDeg(EconomyRules r, SlotSize? size)
    {
        if (!r.SizeTurnRates) return r.CombatTurnRate;
        int i = Index(size);
        return r.SizeTurnDeg.Count > i && r.SizeTurnDeg[i] > 0f ? r.SizeTurnDeg[i] : DefaultDeg[i];
    }

    /// <summary>Beschleunigung (Einheiten/s²) aus Schub/Masse; ohne Werte oder Schalter aus: alter Festwert 40.</summary>
    public static float Accel(EconomyRules r, ShipStats? st)
    {
        if (!r.ThrustByMass || st is null || st.Mass <= 0f || st.Thrust <= 0f) return OldAccel;
        return Math.Clamp(r.AccelPerThrustRatio * st.Thrust / st.Mass, r.AccelMin, r.AccelMax);
    }

    /// <summary>Fahreigenschaften des Spielerschiffs (Wendetasten, Autopilot, Beschleunigung/Bremsen).</summary>
    public static Handling Of(EconomyRules r, SlotSize? size, ShipStats? st)
    {
        float turn = r.SizeTurnRates ? TurnDeg(r, size) * MathF.PI / 180f : AimAssist.PlayerTurnRate;
        float acc = Accel(r, st);
        float brake = r.ThrustByMass ? acc * r.BrakeFactor : OldBrake;
        return new Handling(turn, acc, brake, r.SizeTurnRates || r.ThrustByMass);
    }
}
