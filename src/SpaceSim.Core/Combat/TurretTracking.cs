using SpaceSim.Core.Model;
using SpaceSim.Core.Weapons;

namespace SpaceSim.Core.Combat;

/// <summary>
/// „Türme richten aus“ (Schalter <see cref="EconomyRules.TurretTracking"/>, docs/KAMPF.md): der Drehwinkel eines Turms ist Spielzustand
/// (<see cref="ShipSystemsState.TurretDelta"/>, Grad relativ zur Slot-Richtung, Peilungsmaßstab wie <see cref="FiringArc.Bearing"/>).
/// <list type="bullet">
/// <item><b>Turmwaffe</b> = Waffenmodul, das keine Rakete ist (Laser, Massebeschleuniger). Sie dreht mit der Geschwindigkeit ihrer Modulgröße
/// (<see cref="TurnRate"/>) zum Ziel und feuert erst, wenn sie höchstens <see cref="EconomyRules.TurretAimToleranceDegrees"/> daneben zeigt.</item>
/// <item><b>Feste Slots</b> (Bogen &lt; 360): der Turm dreht nur innerhalb des Slotbogens um die Slot-Richtung.</item>
/// <item><b>Werfer</b> lenken selbst: kein Ausrichten, wirksamer Bogen <see cref="EconomyRules.LauncherArcDegrees"/> um die Stellungsrichtung
/// (<see cref="Gunnery.BayOf(Universe, Ship, int, Module)"/>). Punktabwehr bleibt automatisch (kein Waffenmodul, keine Regel hier).</item>
/// <item><b>Räumliche Gefechte</b> (Spielersektor): NPC-Schiffe drehen im Gefechtstakt (<see cref="Advance"/> aus <see cref="CombatSystem"/>), das aktive
/// Spielerschiff je Bild (<see cref="StepPlayer"/>, gleiche Regel mit Bildzeit). <b>Linien-Gefechte</b> (andere Sektoren) haben keine Winkel: ein
/// Zielwechsel kostet jeden Turm die Zeit einer halben Wendung (<see cref="LineRetarget"/>, über die ohnehin gespeicherten Nachladeuhren).</item>
/// </list>
/// Kein Zufall; reine Funktionen auf dem Zustand.
/// </summary>
public static class TurretTracking
{
    public static bool Active(Universe u) => u.Rules.TurretTracking;

    /// <summary>Raketenwerfer (selbstlenkend), nur mit eingeschaltetem Schalter und Kriegsführung.</summary>
    public static bool IsLauncher(Universe u, Module m) => u.Rules.TurretTracking && u.Rules.Warfare && m.IsWeapon && Missiles.IsMissile(m);

    /// <summary>Turmwaffe (richtet sich aus): Waffenmodul, das kein Werfer ist, nur mit eingeschaltetem Schalter.</summary>
    public static bool IsTurretModule(Universe u, Module m) => u.Rules.TurretTracking && m.IsWeapon && !(u.Rules.Warfare && Missiles.IsMissile(m));

    /// <summary>
    /// Feste Stellung (Schalter <see cref="EconomyRules.FixedMounts"/>): dreht nicht, feuert ohne Ausrichtzeit, sobald das Ziel im Bogen liegt. Maßgeblich ist der
    /// Bogen des KLASSEN-Slots (Bug-Geschütze der Jäger/Korvetten …) — nicht der je Modell enger gesetzte Schwenkbereich echter Türme (<c>slotArcs</c> gegen
    /// Rumpf-Clipping): Handytest „Turrets drehen jetzt überhaupt nicht“ — mit dem Modellbogen galten fast alle Türme als fest.
    /// </summary>
    public static bool IsFixedMount(Universe u, Ship ship, int slot) => u.Rules.FixedMounts && ClassArc(u, ship, slot) < 360f;

    /// <summary>Bogen des Slots laut Schiffsklasse (ohne Modell-Überschreibung); unbekannt/Bonus-Slot = Modell-/Schiffswert.</summary>
    static float ClassArc(Universe u, Ship ship, int slot)
    {
        if (u.ShipModels.TryGetValue(ship.ModelKey, out var m) && u.ShipClasses.TryGetValue(m.ClassKey, out var cls) && slot >= 0 && slot < cls.Slots.Count)
            return cls.Slots[slot].Arc ?? 360f;
        return SlotArc(ship, slot);
    }

    /// <summary>Wie <see cref="IsTurretModule"/>, aber ohne feste Stellungen (die drehen nicht).</summary>
    public static bool IsTurretAt(Universe u, Ship ship, int slot, Module m) => IsTurretModule(u, m) && !IsFixedMount(u, ship, slot);

    /// <summary>Drehgeschwindigkeit des Moduls in Grad je Sekunde: Modulwert <c>turnRate</c>, sonst nach Größe (S/M/L/XL).</summary>
    public static float TurnRate(EconomyRules r, Module m)
    {
        float own = m.Stat("turnRate");
        if (own > 0f) return own;
        return m.Size switch { SlotSize.S => r.TurretTurnRateS, SlotSize.M => r.TurretTurnRateM, SlotSize.L => r.TurretTurnRateL, _ => r.TurretTurnRateXL };
    }

    /// <summary>Gespeicherter Winkel des Slots (null/fehlend = Ruhelage 0).</summary>
    public static float DeltaOf(Ship ship, int slot) => ship.Systems.TurretDelta is { } d && slot >= 0 && slot < d.Length ? d[slot] : 0f;

    /// <summary>Halber Öffnungswinkel des Slots in Grad (360 = Turmstellung ohne Begrenzung).</summary>
    public static float SlotArc(Ship ship, int slot) => slot >= 0 && slot < ship.Slots.Count ? ship.Slots[slot].Arc ?? 360f : 360f;

    /// <summary>Richtung der Stellung relativ zum Bug in Grad (Bug 0, Backbord +90, Heck 180).</summary>
    public static float FacingOf(Ship ship, int slot) =>
        FiringArc.FacingOffset(Gunnery.FacingOf(slot >= 0 && slot < ship.Slots.Count ? ship.Slots[slot].Facing : null));

    /// <summary>Absolute Peilung, in die der Turm des Slots gerade zeigt.</summary>
    public static float AimBearing(Ship ship, int slot, float headingDeg) => FiringArc.Normalize180(headingDeg + FacingOf(ship, slot) + DeltaOf(ship, slot));

    /// <summary>Zeigt der Turm höchstens die Toleranz neben das Ziel?</summary>
    public static bool Aligned(Universe u, Ship ship, int slot, float headingDeg, Vec2 from, Vec2 to)
    {
        var d = to - from;
        if (d.Length < 1e-4f) return true;
        return MathF.Abs(FiringArc.Normalize180(FiringArc.Bearing(d) - AimBearing(ship, slot, headingDeg))) <= u.Rules.TurretAimToleranceDegrees + 1e-4f;
    }

    /// <summary>Kann der Turm das Ziel überhaupt erreichen (Slotbogen plus Toleranz)? Sonst „außerhalb des Winkels“ statt „richtet aus“.</summary>
    public static bool CanReach(Universe u, Ship ship, int slot, float headingDeg, Vec2 from, Vec2 to)
    {
        float arc = SlotArc(ship, slot);
        if (arc >= 360f) return true;
        var d = to - from;
        if (d.Length < 1e-4f) return true;
        float rel = FiringArc.Normalize180(FiringArc.Bearing(d) - (headingDeg + FacingOf(ship, slot)));
        return MathF.Abs(rel) <= arc + u.Rules.TurretAimToleranceDegrees + 1e-4f;
    }

    /// <summary>
    /// Dreht alle Türme von <paramref name="ship"/> um höchstens Drehgeschwindigkeit × <paramref name="seconds"/> zum Ziel (<paramref name="to"/>; null = zurück in
    /// die Ruhelage). Feste Slots drehen nur innerhalb ihres Bogens (ohne den verbotenen Bereich zu überfahren), Turmstellungen auf dem kürzesten Weg.
    /// </summary>
    public static void Advance(Universe u, Ship ship, float headingDeg, Vec2 from, Vec2? to, float seconds)
    {
        if (!u.Rules.TurretTracking || seconds <= 0f) return;
        float[]? delta = ship.Systems.TurretDelta;
        bool any = delta is not null;
        for (int slot = 0; slot < ship.Fit.Count; slot++)
        {
            if (Gunnery.WeaponAt(u, ship, slot) is not { } m || !IsTurretAt(u, ship, slot, m)) continue;
            float cur = delta is not null && slot < delta.Length ? delta[slot] : 0f;
            float arc = SlotArc(ship, slot);
            float want = 0f;
            if (to is { } t && (t - from).Length >= 1e-4f)
            {
                want = FiringArc.Normalize180(FiringArc.Bearing(t - from) - (headingDeg + FacingOf(ship, slot)));
                if (arc < 360f) want = Math.Clamp(want, -arc, arc);
            }
            float diff = arc < 360f ? want - cur : FiringArc.Normalize180(want - cur);
            float step = TurnRate(u.Rules, m) * seconds;
            float next = MathF.Abs(diff) <= step ? want : cur + MathF.Sign(diff) * step;
            if (arc >= 360f) next = FiringArc.Normalize180(next);
            if (next == cur) continue;
            if (delta is null || slot >= delta.Length)
            {
                var grown = new float[ship.Fit.Count];
                if (delta is not null) Array.Copy(delta, grown, Math.Min(delta.Length, grown.Length));
                delta = grown; any = true;
            }
            delta[slot] = next;
        }
        if (!any) return;
        ship.Systems.TurretDelta = delta is not null && Array.Exists(delta, v => v != 0f) ? delta : null;
    }

    /// <summary>Alle Türme zurück in die Ruhelage (Gefechtsende, Übergang in das Linien-Gefecht).</summary>
    public static void Reset(Ship ship) => ship.Systems.TurretDelta = null;

    /// <summary>
    /// Aktives Spielerschiff, je Bild: Türme zum gewählten Ziel drehen (<paramref name="to"/> = Position von Schiff, Station oder Tor; null = Ruhelage).
    /// Ohne Schalter oder außerhalb des Spielersektors/angedockt tut es nichts (angedockt: Ruhelage).
    /// </summary>
    public static void StepPlayer(Universe u, Ship ship, float headingDeg, Vec2? to, float seconds)
    {
        if (!u.Rules.TurretTracking) return;
        if (ship.DockedAt.Value != 0 || ship.Sector != u.PlayerSector) { if (ship.Systems.TurretDelta is not null) Reset(ship); return; }
        Advance(u, ship, headingDeg, ship.Position, to, seconds);
    }

    /// <summary>
    /// Linien-Gefecht (ohne Winkel): ändert sich das Ziel, braucht jeder Turm die Zeit einer halben Wendung (<see cref="EconomyRules.TurretLineAlignDegrees"/> ÷ Drehgeschwindigkeit),
    /// ausgedrückt als Mindest-Nachladeuhr des Slots; das erste Ziel eines Gefechts zählt als Zielwechsel.
    /// </summary>
    public static void LineRetarget(Universe u, CombatParticipant p, Ship ship)
    {
        if (!u.Rules.TurretTracking || p.Target.Value == 0 || p.Target == p.AimTarget) return;
        p.AimTarget = p.Target;
        for (int slot = 0; slot < ship.Fit.Count; slot++)
        {
            if (Gunnery.WeaponAt(u, ship, slot) is not { } m || !IsTurretAt(u, ship, slot, m)) continue;
            while (p.Timers.Count <= slot) p.Timers.Add(0f);
            p.Timers[slot] = MathF.Max(p.Timers[slot], u.Rules.TurretLineAlignDegrees / MathF.Max(1f, TurnRate(u.Rules, m)));
        }
    }

    /// <summary>Gefechtsende/Geometriewechsel: Winkel und Linien-Ziel vergessen.</summary>
    public static void ResetParticipant(Universe u, CombatParticipant p)
    {
        p.AimTarget = default;
        if (u.Ships.TryGetValue(p.Ship, out var ship) && ship.Systems.TurretDelta is not null && p.Ship != u.PlayerShip) Reset(ship);
    }
}
