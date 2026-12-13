using SpaceSim.Core.Model;

namespace SpaceSim.Core.Combat;

/// <summary>
/// Lebhafte NPC-Manöver im räumlichen Gefecht (docs/KAMPF.md „Lebhafte Manöver“, Handy-Test: „die Schiffe kreisen nur um ein Ziel“). Über dem
/// <see cref="CombatAutopilot"/> (der weiter <i>wie</i> fliegt) legt diese reine Regel ein Muster, ohne Zufall — die Abwechslung kommt aus Schiffs-Id und Tick:
/// <list type="bullet">
/// <item><b>Angriffslauf</b>: je Zyklus (<see cref="EconomyRules.ManeuverPeriodTicks"/>, je Schiff fest versetzt) zuerst heran auf einen Bruchteil des
/// Wunschabstands, dann <b>abdrehen</b> (schräg weg, der Bug — und damit die zum Gegner ausgerichtete Schildseite — bleibt beim Gegner), dann kreisen; jeder
/// Zyklus <b>wechselt die Flanke</b> (Drehsinn).</item>
/// <item><b>Ausweichen</b>: wird das Schiff beschossen (ein Gegner hat es zum Ziel) oder gerade getroffen, schlägt es Haken quer zur Schusslinie
/// (Richtung wechselt alle <see cref="EconomyRules.ManeuverJinkTicks"/>), auch im „Halten“.</item>
/// <item><b>Zielwechsel nach Bedrohung</b> (<see cref="Retarget"/>): Polizei, Begleiter und Belagerer nehmen den Gegner, der auf sie schießt (nächster in eigener
/// Reichweite); ist das Ziel außer Reichweite, der schwächste in Reichweite. Kaperer behalten ihr Opfer.</item>
/// </list>
/// Nur im räumlichen Gefecht (Spielersektor); auf der Gefechtslinie ändert sich nichts. Fliehen bleibt geradeaus bzw. zur Zuflucht.
/// </summary>
public static class CombatManeuvers
{
    /// <summary>Fester Versatz eines Schiffs im Manöverzyklus (Ticks).</summary>
    public static int Offset(ShipId id, int period) => period <= 1 ? 0 : (int)((uint)id.Value * 2654435761u % (uint)period);

    /// <summary>Aktiver Gegner, der dieses Schiff gerade zum Ziel hat (der nächste; null = keiner).</summary>
    public static CombatParticipant? Threat(Universe u, Encounter e, CombatParticipant self)
    {
        CombatParticipant? best = null;
        float bd = float.MaxValue;
        foreach (var q in CombatSense.Enemies(u, e, self))
        {
            if (q.Target != self.Ship) continue;
            float d = CombatSense.Distance(self, q);
            if (d < bd) { bd = d; best = q; }
        }
        return best;
    }

    /// <summary>Phase des Zyklus für Schiff und Tick: (Zyklusnummer, Anteil 0..1).</summary>
    public static (long Cycle, float Frac) Phase(Universe u, ShipId id)
    {
        int period = Math.Max(8, u.Rules.ManeuverPeriodTicks);
        long t = u.Tick + Offset(id, period);
        return (t / period, (t % period) / (float)period);
    }

    /// <summary>Ein Bewegungsschritt mit Manövern (ohne Regel: genau <see cref="CombatAutopilot.Step"/>).</summary>
    public static CombatPilotStep Step(Universe u, Encounter e, CombatParticipant p, Ship ship, in CombatPilotInput input, float seconds)
    {
        var r = u.Rules;
        if (!r.CombatManeuvers || seconds <= 0f || input.Move == CombatMove.Flee) return CombatAutopilot.Step(input, seconds, r);
        if (r.StrafeRuns && input.Move == CombatMove.Approach && input.Wanted > 0f)
        {
            var sstep = Strafe(input, ship.Stats.Mass >= r.StrafeHeavyMass, seconds, r);
            if (input.Arena > 0f && sstep.Pos.Length > input.Arena) sstep = new CombatPilotStep(sstep.Pos * (input.Arena / sstep.Pos.Length), sstep.Dir, sstep.Speed);   // Gefechtsfläche
            var sthreat = Threat(u, e, p);
            if (sthreat is not null || ship.Systems.ShieldPauseUntil > u.Tick)
            {
                Vec2 from = sthreat is not null && sthreat.InSpace ? sthreat.Pos : input.Target;
                long t = u.Tick + Offset(ship.Id, Math.Max(8, r.ManeuverPeriodTicks));
                sstep = Jink(input, sstep, from, t, seconds, r);
            }
            return sstep;
        }
        var (cycle, frac) = Phase(u, ship.Id);
        float sign = (input.OrbitSign >= 0f ? 1f : -1f) * ((cycle & 1) == 0 ? 1f : -1f);   // Flankenwechsel je Zyklus
        CombatPilotStep step;
        if (input.Move == CombatMove.Approach && input.Wanted > 0f)
        {
            float run = Math.Clamp(r.ManeuverRunShare, 0f, 1f), brk = Math.Clamp(r.ManeuverBreakShare, 0f, 1f);
            if (frac < run) step = CombatAutopilot.Step(input with { Wanted = input.Wanted * Math.Clamp(r.ManeuverRunDistance, 0.1f, 1f), OrbitSign = sign }, seconds, r);
            else if (frac < run + brk) step = BreakOff(input, sign, seconds, r);
            else step = CombatAutopilot.Step(input with { OrbitSign = sign }, seconds, r);
        }
        else step = CombatAutopilot.Step(input, seconds, r);
        var threat = Threat(u, e, p);
        bool hit = ship.Systems.ShieldPauseUntil > u.Tick;
        if (threat is not null || hit)
        {
            Vec2 from = threat is not null && threat.InSpace ? threat.Pos : input.Target;
            long t = u.Tick + Offset(ship.Id, Math.Max(8, r.ManeuverPeriodTicks));
            step = Jink(input, step, from, t, seconds, r);
        }
        return step;
    }

    /// <summary>
    /// Flug und Feuer frei: das Schiff fliegt immer in Blickrichtung. Leicht: auf das Ziel zu (Bug zum Ziel, Waffen tragen); nah am Ziel geradeaus durch
    /// (Vorbeiflug), abgewandt weiter bis <see cref="EconomyRules.StrafeExtendShare"/> × Wunschabstand, dann wenden (Drehung mit der Wendegeschwindigkeit
    /// bei gedrosseltem Tempo) und neuer Anflug. Schwer: frontal heran, nah bleiben, nur gemächlich vor und zurück. Zustandslos, rein.
    /// </summary>
    public static CombatPilotStep Strafe(in CombatPilotInput i, bool heavy, float seconds, EconomyRules r)
    {
        var to = i.Target - i.Pos;
        float dist = to.Length;
        var toward = dist > 1e-4f ? to * (1f / dist) : i.Dir;
        float full = MathF.Max(0f, i.MaxSpeed) * seconds;
        float turn = i.RateDeg(r) * seconds;
        if (heavy)
        {
            var hd = CombatAutopilot.Turn(i.Dir, toward, turn);
            float near = i.Wanted * 0.5f;   // (ein Mindestabstand vom Körper kippte den Kriegstest — Polizei stünde weiter weg; Überlappung mit der Station ist nur Optik)
            float travel = dist > near ? MathF.Min(full, dist - near) : dist < near * 0.5f ? -full * 0.25f : 0f;
            return new CombatPilotStep(i.Pos + hd * travel, hd, MathF.Abs(travel) / seconds);
        }
        if (i.TargetRadius > 0f && dist > 1e-4f)   // Station/Tor: am Körper vorbei zielen (seitlich versetzt), nicht durch den Mittelpunkt
        {
            var off = new Vec2(-toward.Y, toward.X) * ((i.OrbitSign >= 0f ? 1f : -1f) * (i.TargetRadius + 8f));
            var aim = i.Target + off - i.Pos;
            float al = aim.Length;
            if (al > 1e-4f) toward = aim * (1f / al);
        }
        // NPC-Bewegung bei Begegnungen: Vorbeiflug auf die Rollenabstände skaliert (½ Haltabstand, mindestens 2,5 × Mindestabstand), seitlich am Schiffsziel vorbei
        float passShare = r.EncounterMotion ? r.EncounterStrafePassShare : r.StrafePassShare;
        float passMin = r.EncounterMotion ? r.EncounterStrafeMinLengths * MathF.Max(0f, i.MinGap) : 0f;
        if (r.EncounterMotion && i.TargetRadius <= 0f && dist > 1e-4f)
        {
            float side = 0.5f * MathF.Max(i.Wanted * Math.Clamp(passShare, 0.05f, 1f), passMin);
            var off = new Vec2(-toward.Y, toward.X) * ((i.OrbitSign >= 0f ? 1f : -1f) * side);
            var aim = i.Target + off - i.Pos;
            float al = aim.Length;
            if (al > 1e-4f) toward = aim * (1f / al);
        }
        float facing = i.Dir.X * toward.X + i.Dir.Y * toward.Y;   // > 0: Bug zeigt zum Ziel
        float pass = MathF.Max(MathF.Max(i.Wanted * Math.Clamp(passShare, 0.05f, 1f), passMin), i.TargetRadius + 6f), ext = MathF.Max(i.Wanted * MathF.Max(1f, r.StrafeExtendShare), pass * 2f);   // Vorbeiflug dreht ab Körperradius+6, Reichweite beachtet unten
        if (i.Reach > 0f) { pass = MathF.Min(pass, MathF.Max(i.Reach * 0.6f, i.TargetRadius + 6f)); ext = MathF.Min(ext, MathF.Max(i.Reach * 1.2f, pass * 1.5f)); }
        Vec2 dir; float speed = full;
        if (facing > 0f && dist > pass) dir = CombatAutopilot.Turn(i.Dir, toward, turn);          // Anflug
        else if (facing > 0f) dir = i.Dir;                                                           // Vorbeiflug: geradeaus durch
        else if (dist < ext && facing < 0.5f) dir = i.Dir;                                           // Strecke nach dem Vorbeiflug
        else { dir = CombatAutopilot.Turn(i.Dir, toward, turn); speed = full * Math.Clamp(r.StrafeTurnSpeedShare, 0.1f, 1f); }   // Wende
        return new CombatPilotStep(i.Pos + dir * speed, dir, speed / seconds);
    }

    /// <summary>Abdrehen: schräg vom Ziel weg (seitlich im Drehsinn), der Bug bleibt zum Ziel; weiter als 1,3 × Wunschabstand nur noch seitlich.</summary>
    public static CombatPilotStep BreakOff(in CombatPilotInput i, float sign, float seconds, EconomyRules r)
    {
        var to = i.Target - i.Pos;
        float dist = to.Length;
        var toward = dist > 1e-4f ? to * (1f / dist) : i.Dir;
        var side = new Vec2(-toward.Y, toward.X) * sign;
        var moveDir = dist > i.Wanted * 1.3f ? side : (toward * -0.7f + side * 0.7f).Normalized();
        float travel = MathF.Max(0f, i.MaxSpeed) * seconds;
        var dir = CombatAutopilot.Turn(i.Dir, toward, i.RateDeg(r) * seconds);
        return new CombatPilotStep(i.Pos + moveDir * travel, dir, travel / seconds);
    }

    /// <summary>Haken quer zur Schusslinie; die Gesamtstrecke bleibt im Höchsttempo.</summary>
    public static CombatPilotStep Jink(in CombatPilotInput i, CombatPilotStep step, Vec2 threatPos, long tick, float seconds, EconomyRules r)
    {
        var line = threatPos - step.Pos;
        if (line.Length < 1e-4f) return step;
        var n = line.Normalized();
        var perp = new Vec2(-n.Y, n.X);
        int jt = Math.Max(1, r.ManeuverJinkTicks);
        float js = ((tick / jt) & 1) == 0 ? 1f : -1f;
        float maxStep = MathF.Max(0f, i.MaxSpeed) * seconds;
        var pos = step.Pos + perp * (js * maxStep * Math.Clamp(r.ManeuverJinkShare, 0f, 1f));
        var total = pos - i.Pos;
        float len = total.Length;
        if (len > maxStep && len > 1e-6f) { total = total * (maxStep / len); pos = i.Pos + total; len = maxStep; }
        return new CombatPilotStep(pos, step.Dir, len / seconds);
    }

    /// <summary>
    /// Zielwechsel nach Bedrohung (nur räumlich; Polizei, Begleiter, Belagerer, nicht im Fliehen): wer auf das Schiff schießt und in eigener Reichweite ist, wird
    /// Ziel (der nächste); sonst — ist das bisherige Schiffsziel außer Reichweite — der schwächste Gegner in Reichweite. Rein.
    /// </summary>
    public static TacticDecision Retarget(Universe u, Encounter e, CombatParticipant p, Ship ship, TacticDecision d)
    {
        if (!u.Rules.CombatManeuvers || !e.Spatial || !p.InSpace || d.Move == CombatMove.Flee || p.Ship == u.PlayerShip) return d;
        if (p.Tactic is not (CombatTactics.Police or CombatTactics.Escort or CombatTactics.Siege)) return d;
        float reach = CombatSense.MaxRange(u, ship);
        if (reach <= 0f) return d;
        CombatParticipant? attacker = null;
        float bd = float.MaxValue;
        foreach (var q in CombatSense.Enemies(u, e, p))
        {
            if (q.Target != p.Ship) continue;
            float dist = CombatSense.Distance(p, q);
            if (dist > reach) continue;
            if (q.Ship == d.Target) return d;   // schießt das Ziel selbst schon auf mich: dabei bleiben
            if (dist < bd) { bd = dist; attacker = q; }
        }
        if (attacker is not null) return d with { Target = attacker.Ship };
        if (d.Target.Value != 0 && e.Of(d.Target) is { Active: true } cur && CombatSense.Distance(p, cur) > reach
            && CombatSense.Focus(u, e, p, ship, null) is { } weak && weak.Ship != d.Target)
            return d with { Target = weak.Ship };
        return d;
    }
}
