using SpaceSim.Core.Model;

namespace SpaceSim.Core.Combat;

/// <summary>Phase 24: Waffenwerte eines Moduls für die Trefferregel (aus <see cref="Module.Stats"/> und <see cref="Module.DamageType"/>).</summary>
public readonly record struct WeaponProfile(string Key, float Damage, DamageType Type, float Reload, float Range, float Accuracy, float Tracking, float AmmoPerShot, float PeakDraw,
    float EffectiveRange = 0f, float MuzzleSpeed = 0f, float Resolution = 0f, float AimLag = 0f)
{
    public static WeaponProfile Of(Module m) => new(m.Key, m.Stat("damage"), m.DamageType, MathF.Max(0.05f, m.Stat("reload")), m.Stat("range"),
        Math.Clamp(m.Stat("accuracy"), 0f, 1f), Math.Clamp(m.Stat("tracking"), 0f, 1f), MathF.Max(0f, m.Stat("ammoPerShot")), MathF.Max(0f, m.PeakDraw),
        m.Stat("effectiveRange"), m.Stat("muzzleSpeed"), m.Stat("resolution"), m.Stat("aimLag"));
}

/// <summary>Phase 24: was die Trefferregel über das Ziel wissen muss (aktueller Schild, Panzerung, Tempo, Größe).</summary>
public readonly record struct TargetProfile(float ShieldNow, float Armor, float Speed, float Signature, float Radius = 0f);

/// <summary>Phase 24: Ergebnis eines Schusses: Treffer, Chance, Schaden am Schild, von der Panzerung abgefangener Schaden, Schaden an der Hülle.</summary>
public readonly record struct HitResult(bool Hit, float Chance, float ShieldDamage, float ArmorAbsorbed, float HullDamage);

/// <summary>
/// Phase 24 (KAMPF.md 2, 3.3, 3.4): die eine Trefferregel für alle Schützen (NPC-Gefecht, ab Phase 25 auch der Spieler). Rein und deterministisch: jeder Wurf
/// zieht genau <see cref="DrawsPerShot"/> Zahlen aus dem übergebenen Zufall (Treffer, Streuung), unabhängig vom Ausgang. Reihenfolge des Schadens: Schild →
/// Panzerung → Hülle (<paramref name="armorShare"/> false = ohne <see cref="EconomyRules.ArmorMaxShare"/>, für Geschütze von Stationen und Toren; Modulschaden und Brand kommen mit Phase 26).
/// </summary>
public static class Hit
{
    /// <summary>Zufallszüge je Wurf (fest).</summary>
    public const int DrawsPerShot = 2;

    /// <summary>
    /// Trefferchance (rein): Treffsicherheit × Abstandsfaktor (1 − Abfall × (Abstand/Reichweite)², außerhalb der Reichweite 0) × Nachführung
    /// (1 ÷ (1 + max(0, Zieltempo/Bezugstempo ÷ Signatur − tracking))) × <paramref name="shooterFactor"/> (Feuerwinkel, Flucht), begrenzt auf
    /// [<see cref="EconomyRules.HitChanceMin"/>, <see cref="EconomyRules.HitChanceMax"/>]; außerhalb der Reichweite 0.
    /// </summary>
    public static float Chance(in WeaponProfile w, in TargetProfile t, float distance, float shooterFactor, EconomyRules r)
    {
        if (w.Range <= 0f || distance > w.Range) return 0f;
        if (r.HitCurveV2) return ChanceV2(w, t, distance, shooterFactor, r);
        float ratio = MathF.Max(0f, distance) / w.Range;
        float rangeF = 1f - r.HitRangeFalloff * ratio * ratio;
        float speedTerm = MathF.Max(0f, t.Speed) / MathF.Max(0.01f, r.HitTrackingSpeedRef) / MathF.Max(0.1f, t.Signature);
        float trackF = 1f / (1f + MathF.Max(0f, speedTerm - w.Tracking));
        float c = w.Accuracy * rangeF * trackF * Math.Clamp(shooterFactor, 0f, 1f);
        return Math.Clamp(c, r.HitChanceMin, r.HitChanceMax);
    }

    /// <summary>
    /// Trefferkurve V2 (<see cref="EconomyRules.HitCurveV2"/>, KAMPF.md „Reichweiten und Trefferkurve“): Genauigkeit × Abstand (1 bis zur wirksamen Reichweite, danach
    /// 1 − Abfall · s², s = Strecke bis zur Reichweite) × Größe (min(1, Zielradius ÷ (Abstand · Auflösung))) × Querbewegung (1 ÷ (1 + max(0, D − tracking)),
    /// D = Quertempo · (Zielverzug + Abstand ÷ Mündungstempo) ÷ (k · Zielradius); Strahlen ohne Flugzeit) × Feuerwinkel/Flucht.
    /// </summary>
    static float ChanceV2(in WeaponProfile w, in TargetProfile t, float distance, float shooterFactor, EconomyRules r)
    {
        float d = MathF.Max(0f, distance);
        float eff = w.EffectiveRange > 0f ? MathF.Min(w.EffectiveRange, w.Range) : 0.5f * w.Range;
        float distF = 1f;
        if (d > eff)
        {
            float s = Math.Clamp((d - eff) / MathF.Max(1e-3f, w.Range - eff), 0f, 1f);
            distF = 1f - r.HitCurveFalloff * s * s;
        }
        float radius = t.Radius > 0f ? t.Radius : ShipSizes.BaseHalfLength * MathF.Max(0.1f, t.Signature);
        float sizeF = w.Resolution > 0f && d > 0f ? MathF.Min(1f, radius / (d * w.Resolution)) : 1f;
        float flight = w.MuzzleSpeed > 0f ? d / w.MuzzleSpeed : 0f;
        float dd = MathF.Max(0f, t.Speed) * (MathF.Max(0f, w.AimLag) + flight) / MathF.Max(0.01f, r.HitCurveLateralK * radius);
        float latF = 1f / (1f + MathF.Max(0f, dd - w.Tracking));
        float c = w.Accuracy * r.HitCurveAccuracyScale * distF * sizeF * latF * Math.Clamp(shooterFactor, 0f, 1f);
        return Math.Clamp(c, r.HitChanceMin, r.HitChanceMax);
    }

    /// <summary>
    /// Lesefunktion für die Anzeige: dieselbe Rechnung wie der Schuss (<see cref="Chance"/>) für den Waffenslot <paramref name="slotIndex"/> des Schützen auf ein Schiff in
    /// <paramref name="distance"/>; <paramref name="targetSpeed"/> (Vorgabe 0), Feuerwinkelfaktor 1, aktueller Schild des Ziels. 0 ohne Waffe im Slot.
    /// </summary>
    public static float PreviewChance(Universe u, Ship shooter, int slotIndex, Ship target, float distance, float targetSpeed = 0f, float shooterFactor = 1f)
    {
        if (Gunnery.WeaponAt(u, shooter, slotIndex) is not { } m) return 0f;
        return Chance(WeaponProfile.Of(m), Gunnery.ProfileOf(u, target, targetSpeed, target.ShieldNow), distance, shooterFactor, u.Rules);
    }

    /// <summary>
    /// Schaden eines Treffers nach Art (rein): Der Schild fängt Schaden × Artfaktor ab, solange er reicht; der Rest (zurückgerechnet) verliert an der Panzerung
    /// Panzerwert × <see cref="EconomyRules.ArmorPerHitShare"/> × Artfaktor; was bleibt, trifft die Hülle.
    /// </summary>
    public static HitResult Damage(float damage, DamageType type, in TargetProfile t, float chance, EconomyRules r, bool armorShare = true)
    {
        float rest = MathF.Max(0f, damage), shieldDmg = 0f, armorAbs = 0f;
        float shieldMult = type switch { DamageType.Energy => r.EnergyVsShield, DamageType.Explosive => r.ExplosiveVsShield, _ => r.KineticVsShield };
        if (t.ShieldNow > 0f && rest > 0f && shieldMult > 0f)
        {
            float eff = rest * shieldMult;
            shieldDmg = MathF.Min(t.ShieldNow, eff);
            rest = (eff - shieldDmg) / shieldMult;
        }
        if (t.Armor > 0f && rest > 0f)
        {
            float armorMult = type switch { DamageType.Energy => r.EnergyVsArmor, DamageType.Explosive => r.ExplosiveVsArmor, _ => r.KineticVsArmor };
            armorAbs = MathF.Min(rest, t.Armor * r.ArmorPerHitShare * armorMult);
            if (armorShare && r.ArmorMaxShare > 0f) armorAbs = MathF.Min(armorAbs, rest * r.ArmorMaxShare);   // Panzerung fängt höchstens einen Anteil des Treffers ab
            rest -= armorAbs;
        }
        return new HitResult(true, chance, shieldDmg, armorAbs, MathF.Max(0f, rest));
    }

    /// <summary>
    /// Ein Schuss: zieht genau zwei Zahlen (Treffer, Streuung ± <see cref="EconomyRules.HitDamageSpread"/>) und liefert Treffer und Schaden. Rein bis auf
    /// den übergebenen Zufall.
    /// </summary>
    public static HitResult Roll(DeterministicRng rng, in WeaponProfile w, in TargetProfile t, float distance, float shooterFactor, EconomyRules r, bool armorShare = true)
    {
        double roll = rng.NextDouble(), spread = rng.NextDouble();
        float chance = Chance(w, t, distance, shooterFactor, r);
        if (roll >= chance) return new HitResult(false, chance, 0f, 0f, 0f);
        float dmg = w.Damage * (1f + r.HitDamageSpread * (float)(2.0 * spread - 1.0));
        return Damage(dmg, w.Type, t, chance, r, armorShare);
    }

    /// <summary>Schaden auf ein Schiff nach <see cref="EconomyRules.ShipDamageFactor"/> (und Schwerfaktor) skaliert; Treffer/Chance unverändert.</summary>
    public static HitResult ScaleForShip(in HitResult h, Ship target, EconomyRules r)
    {
        float f = r.ShipDamageFactor * (target.Stats.Mass >= r.StrafeHeavyMass ? r.HeavyShipDamageFactor : 1f);
        return !h.Hit || f == 1f ? h : h with { ShieldDamage = h.ShieldDamage * f, ArmorAbsorbed = h.ArmorAbsorbed * f, HullDamage = h.HullDamage * f };
    }

    /// <summary>Signatur (Zielgröße) einer Klassengröße aus den Regeln.</summary>
    public static float Signature(EconomyRules r, SlotSize size)
    {
        int i = (int)size;
        return r.CombatSignature.Count == 0 ? 1f : r.CombatSignature[Math.Clamp(i, 0, r.CombatSignature.Count - 1)];
    }

    /// <summary>Fester Abschlag für den Feuerwinkel eines Slots: 1 − <see cref="EconomyRules.CombatArcPenalty"/> × (1 − Winkel/360); ohne Angabe Turm (360°).</summary>
    public static float ArcFactor(EconomyRules r, ClassSlot slot)
    {
        float arc = Math.Clamp(slot.Arc ?? 360f, 0f, 360f);
        return 1f - r.CombatArcPenalty * (1f - arc / 360f);
    }

    /// <summary>
    /// Wendet einen Treffer auf ein Schiff an: Schildschaden über <see cref="ShipSystems.TakeShield"/> (Pause, Erholung), Hüllenschaden mit optionalem Boden
    /// (<paramref name="minHull"/> absolut; Spielerschiffe in Phase 24). Liefert den tatsächlich angerichteten Hüllenschaden.
    /// </summary>
    public static float Apply(Universe u, Ship target, in HitResult hit, float minHull = 0f, int sector = -1)
    {
        if (!hit.Hit) return 0f;
        if (hit.ShieldDamage > 0f) ShipSystems.TakeShield(u, target, hit.ShieldDamage, sector);   // Richtungsschilde: Sektor des Treffers
        float before = target.Hull;
        target.Hull = MathF.Max(MathF.Min(target.Hull, MathF.Max(minHull, target.Hull - hit.HullDamage)), 0f);
        if (hit.HullDamage > 0f) Mining.MiningAnchor.OnHullHit(u, target);   // Phase 32: ein Hüllentreffer reißt die Trossen
        if (hit.Hit) { Flight.Cloak.Break(u, target, "hit"); Flight.JumpDrive.Abort(u, target, "hit", "Treffer"); }   // Tarnfeld und Sprungladen brechen bei Treffern
        return before - target.Hull;
    }
}
