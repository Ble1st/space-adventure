using SpaceSim.Core.Model;

namespace SpaceSim.Core.Combat;

/// <summary>
/// Riesige Stationstürme (Schalter <see cref="EconomyRules.StationGiantGuns"/>, docs/KAMPF.md): Geschütze (keine Raketenwerfer) auf Stationen der Größen L und XL
/// sind im Modell um ein Vielfaches größer als jedes Schiffsgeschütz (Turmgröße 0,1 × Stationsradius 88/120 m ≈ 18–24 m Rohr). Sie tragen
/// <see cref="EconomyRules.StationGiantFactor"/> × den Schaden der L-Waffe (<c>weapon_laser_l</c>); Reichweite, Nachladen und Trefferwerte bleiben die des Moduls.
/// Reine Funktion, kein Zufall.
/// </summary>
public static class GiantGuns
{
    public const string ReferenceModule = "weapon_laser_l";

    /// <summary>Ist die Station groß genug (L/XL), dass ihre Türme als riesig gelten?</summary>
    public static bool IsGiantStation(Universe u, Station st) =>
        u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Size >= StationSize.L;

    /// <summary>Schaden eines riesigen Stationsturms (0 = Regel aus oder kein riesiger Turm).</summary>
    public static float GiantDamage(Universe u, Station st, Module m)
    {
        if (!u.Rules.StationGiantGuns || Missiles.IsMissile(m) || !IsGiantStation(u, st) || !u.Modules.TryGetValue(ReferenceModule, out var l)) return 0f;
        return l.Stat("damage") * u.Rules.StationGiantFactor;
    }

    /// <summary>Waffenwerte eines Stationsgeschützes: bei riesigem Turm der größere Schaden (nie weniger als das Modul), sonst unverändert.</summary>
    public static WeaponProfile Profile(Universe u, Station st, Module m, in WeaponProfile w)
    {
        float d = GiantDamage(u, st, m);
        return d > w.Damage ? w with { Damage = d } : w;
    }
}
