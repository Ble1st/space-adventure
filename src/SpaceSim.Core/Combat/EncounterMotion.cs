using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Combat;

/// <summary>
/// NPC-Bewegung bei Begegnungen (Schalter <see cref="EconomyRules.EncounterMotion"/>, docs/KAMPF.md „NPC-Bewegung bei Begegnungen“). Legt über die
/// Bewegung im räumlichen Gefecht (Spielersektor) fünf Bausteine, rein und ohne Zufall — Phasen kommen aus Schiffs-Id und Tick:
/// <list type="number">
/// <item><b>Ausweichen</b>: S- und M-Schiffe schlagen quer zur Schusslinie Haken (Sinusschwingung), sobald die beste Trefferchance eines Gegners auf sie
/// (<see cref="Hit.PreviewChance"/>, als stünden sie still) die Schwelle erreicht. Das Quertempo geht als Zieltempo in die Querbewegung der Trefferkurve.</item>
/// <item><b>Atmender Abstand</b>: der Haltabstand schwingt zwischen 0,85 und 1,15 × Rollenabstand; die Periode wächst, wenn das Tempo des Schiffs den Hub
/// sonst nicht schafft.</item>
/// <item><b>Vorbeiflug</b> der S-Schiffe (Stufe A: im ersten Teil eines Zyklus) auf die neuen Abstände skaliert: Annäherung bis ½ Haltabstand, seitlich
/// am Ziel vorbei, Auslauf bis 1,3 ×.</item>
/// <item><b>Startabstand</b> nach Ausrüstung: Gefechte im Spielersektor beginnen bei min(1,5 × Haltabstand, 0,9 × größte wirksame Reichweite).</item>
/// <item><b>Versetzte Auslösung</b>: die erste Auslösung je Slot ist um 0–2 Ticks versetzt, danach laufen die Nachladeuhren getrennt.</item>
/// </list>
/// Das aktive Spielerschiff wird nie gesteuert, ausgerichtet oder ausgelöst (Nutzerregel); eigene Flottenschiffe unter Befehl fliegen wie NPCs.
/// </summary>
public static class EncounterMotion
{
    /// <summary>Gilt die Regel für dieses Schiff in diesem Gefecht (Schalter, räumlich, nicht das aktive Spielerschiff)?</summary>
    public static bool Applies(Universe u, Encounter e, Ship ship) => u.Rules.EncounterMotion && e.Spatial && ship.Id != u.PlayerShip;

    static SlotSize SizeOf(Universe u, Ship ship) => Docking.SizeOf(u, ship) ?? SlotSize.S;

    static float At(List<float> l, int i, float fallback) => i >= 0 && i < l.Count ? l[i] : fallback;
    static int At(List<int> l, int i, int fallback) => i >= 0 && i < l.Count ? l[i] : fallback;

    /// <summary>Größte wirksame Reichweite der Waffen (0 = unbewaffnet).</summary>
    public static float MaxEffectiveRange(Universe u, Ship ship)
    {
        float r = 0f;
        foreach (var key in ship.Fit)
            if (key is not null && u.Modules.TryGetValue(key, out var m) && m.IsWeapon && m.Stat("range") > 0f) r = MathF.Max(r, CombatSense.EffectiveRange(m));
        return r;
    }

    // ───────── (2) atmender Abstand ─────────

    /// <summary>Periode des Atmens in Ticks: Grundwert der Größe, länger, wenn der Hub mit dem Tempoanteil nicht zu schaffen ist.</summary>
    public static int BreathPeriod(Universe u, Ship ship, float wanted)
    {
        var r = u.Rules;
        int basis = Math.Max(8, At(r.EncounterBreathTicks, (int)SizeOf(u, ship), 120));
        float v = Travel.SpeedOf(ship) * MathF.Max(0.05f, r.EncounterBreathSpeedShare);
        if (v <= 1e-3f || wanted <= 0f) return basis;
        // Radialtempo eines Sinus mit Halbhub A und Periode T: 2π·A/T ≤ v  →  T ≥ 2π·A/v
        float need = 2f * MathF.PI * r.EncounterBreathShare * wanted / v / SimClock.TickInterval;
        return Math.Max(basis, (int)MathF.Ceiling(need));
    }

    /// <summary>Atmender Haltabstand: Wunschabstand × (1 + Hub · sin(Phase)), Phase aus Tick und fest versetzt je Schiff.</summary>
    public static float Breathe(Universe u, Ship ship, float wanted)
    {
        var r = u.Rules;
        if (wanted <= 0f || r.EncounterBreathShare <= 0f) return wanted;
        int period = BreathPeriod(u, ship, wanted);
        long t = u.Tick + CombatManeuvers.Offset(ship.Id, period);
        float phase = 2f * MathF.PI * (t % period) / period;
        return wanted * (1f + Math.Clamp(r.EncounterBreathShare, 0f, 0.5f) * MathF.Sin(phase));
    }

    // ───────── (1) Ausweichen ─────────

    /// <summary>
    /// Beste Trefferchance eines aktiven Gegners im Raum auf dieses Schiff (alle Waffen, in Reichweite, das Ziel stehend gerechnet — damit das Ausweichen seine
    /// eigene Ursache nicht wegrechnet), dazu die Position dieses Gegners. 0 = niemand kann treffen.
    /// </summary>
    public static float ThreatChance(Universe u, Encounter e, CombatParticipant self, Ship ship, out Vec2 from)
    {
        from = default;
        float best = 0f;
        foreach (var q in CombatSense.Enemies(u, e, self))
        {
            if (!q.InSpace) continue;
            var shooter = u.Ships[q.Ship];
            float d = Vec2.Distance(q.Pos, self.Pos);
            for (int slot = 0; slot < shooter.Fit.Count; slot++)
            {
                if (Gunnery.WeaponAt(u, shooter, slot) is not { } m || d > m.Stat("range")) continue;
                float c = Hit.PreviewChance(u, shooter, slot, ship, d);
                if (c > best) { best = c; from = q.Pos; }
            }
        }
        return best;
    }

    /// <summary>Hakenschlag (S/M): seitlicher Versatz quer zur Linie zum gefährlichsten Gegner; die Gesamtstrecke bleibt im Höchsttempo.</summary>
    public static CombatPilotStep Weave(Universe u, Encounter e, CombatParticipant p, Ship ship, in CombatPilotInput i, CombatPilotStep step, float seconds)
    {
        var r = u.Rules;
        var size = SizeOf(u, ship);
        if (size > SlotSize.M || seconds <= 0f) return step;
        float share = At(r.EncounterWeaveShares, (int)size, 0f);
        if (share <= 0f) return step;
        if (ThreatChance(u, e, p, ship, out var from) < r.EncounterWeaveChance) return step;
        var line = from - step.Pos;
        if (line.Length < 1e-4f) return step;
        var n = line.Normalized();
        var perp = new Vec2(-n.Y, n.X);
        int period = Math.Max(4, At(r.EncounterWeaveTicks, (int)size, 24));
        long t = u.Tick + CombatManeuvers.Offset(ship.Id, period);
        float lateral = share * MathF.Max(0f, i.MaxSpeed) * MathF.Sin(2f * MathF.PI * (t % period) / period);
        var pos = step.Pos + perp * (lateral * seconds);
        float maxStep = MathF.Max(0f, i.MaxSpeed) * seconds;
        var total = pos - i.Pos;
        float len = total.Length;
        if (len > maxStep && len > 1e-6f) { total = total * (maxStep / len); pos = i.Pos + total; len = maxStep; }
        return new CombatPilotStep(pos, step.Dir, len / seconds);
    }

    // ───────── (3) Vorbeiflug der S-Schiffe im Folge-Flug ─────────

    /// <summary>Fliegt das S-Schiff gerade Vorbeiflüge (erster Teil seines Zyklus)? Nur gegen Schiffsziele im Anflug.</summary>
    public static bool StrafeNow(Universe u, Ship ship, in CombatPilotInput i)
    {
        var r = u.Rules;
        if (i.Move != CombatMove.Approach || i.Wanted <= 0f || i.TargetRadius > 0f || SizeOf(u, ship) != SlotSize.S) return false;
        int cycle = Math.Max(16, r.EncounterStrafeCycleTicks);
        long t = u.Tick + CombatManeuvers.Offset(ship.Id, cycle);
        return (t % cycle) < Math.Clamp(r.EncounterStrafeRunShare, 0f, 1f) * cycle;
    }

    /// <summary>Vorbeiflug mit <see cref="CombatManeuvers.Strafe"/> (rechts am Ziel vorbei), danach Mindestabstand und Gefechtsfläche hart halten.</summary>
    public static CombatPilotStep Strafe(Universe u, Ship ship, in CombatPilotInput i, float seconds)
    {
        // Rechts vorbei (fester Drehsinn für alle): zwei Jäger, die einander anfliegen, weichen so zu verschiedenen Seiten aus statt aufeinander zu
        var s = CombatManeuvers.Strafe(i with { OrbitSign = 1f }, false, seconds, u.Rules);
        var rel = s.Pos - i.Target;
        float d = rel.Length, gap = MathF.Max(0.5f, i.MinGap);
        var pos = s.Pos;
        if (d < gap) pos = i.Target + (d > 1e-4f ? rel * (1f / d) : s.Dir * -1f) * gap;
        if (i.Arena > 0f && pos.Length > i.Arena) pos = pos * (i.Arena / pos.Length);
        return new CombatPilotStep(pos, s.Dir, seconds > 0f ? (pos - i.Pos).Length / seconds : 0f);
    }

    // ───────── (4) Startabstand ─────────

    /// <summary>
    /// Startabstand eines Angreifers im Spielersektor: min(<see cref="EconomyRules.EncounterStartFactor"/> × Haltabstand, <see cref="EconomyRules.EncounterStartRangeShare"/>
    /// × größte wirksame Reichweite), mindestens <paramref name="fallback"/> (der alte feste Wert). Ohne Schalter oder unbewaffnet: <paramref name="fallback"/>.
    /// </summary>
    public static float StartDistance(Universe u, Ship ship, float fallback)
    {
        var r = u.Rules;
        if (!r.EncounterMotion || ship.Id == u.PlayerShip) return fallback;
        float eff = MaxEffectiveRange(u, ship);
        if (eff <= 0f) return fallback;
        float d = MathF.Min(r.EncounterStartFactor * CombatSense.Preferred(u, ship), r.EncounterStartRangeShare * eff);
        return MathF.Max(fallback, d);
    }

    // ───────── (5) versetzte Auslösung ─────────

    /// <summary>Anfangswert der Nachladeuhr eines Slots (Sekunden) für eine erste Auslösung 0 … <see cref="EconomyRules.EncounterSlotStaggerTicks"/> Ticks später, fest aus Schiffs-Id und Slot.</summary>
    public static float SlotOffset(Universe u, Encounter e, Ship ship, int slot)
    {
        int n = u.Rules.EncounterSlotStaggerTicks;
        if (n <= 0 || !Applies(u, e, ship)) return 0f;
        uint h = (uint)ship.Id.Value * 2654435761u + (uint)slot * 40503u;
        uint k = (h >> 7) % (uint)(n + 1);
        // die Uhr läuft im selben Takt vor der Prüfung einmal ab: k Ticks Versatz = (k + 1) Takte Anfangswert
        return k == 0 ? 0f : (k + 1) * SimClock.TickInterval;
    }
}
