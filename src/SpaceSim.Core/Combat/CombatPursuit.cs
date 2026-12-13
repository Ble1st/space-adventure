using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Combat;

/// <summary>
/// Stufe A „Verfolgen und Schießen“ (docs/KAMPF.md; Schalter <see cref="EconomyRules.SimpleCombat"/>): Bewegung der NPC-Schiffe im räumlichen Gefecht
/// (Spielersektor). Kein Kreisen, kein Vorbeiflug: der Angreifer folgt seinem Ziel wie ein Begleiter (Folge-Platz hinter/neben dem Ziel im Haltabstand),
/// fliegt immer in Blickrichtung, gleicht nahe am Platz das Tempo des Ziels an und hält den Bug aufs Ziel, damit die Waffen tragen. Stationen/Tore: auf
/// Haltabstand außerhalb des Körpers heranfliegen, dann stehen und feuern. Nie durch das Ziel (Mindestabstand). Rein und deterministisch, ohne Zufall.
/// </summary>
public static class CombatPursuit
{
    /// <summary>Füllt Ziel-Richtung, Ziel-Tempo und Mindestabstand der Eingabe aus den Teilnehmern.</summary>
    public static CombatPilotInput Prepare(Universe u, in CombatPilotInput i, Ship self, CombatParticipant? reference, float bodyRadius, float seconds)
    {
        float selfHalf = HalfLength(u, self);
        if (reference is null) return i with { MinGap = bodyRadius + selfHalf };
        float tSpeed = seconds > 0f && reference.InSpace ? Vec2.Distance(reference.Pos, reference.PrevPos) / seconds : 0f;
        float other = u.Ships.TryGetValue(reference.Ship, out var rs) ? HalfLength(u, rs) : Collision.ShipRadius;
        return i with { TargetDir = reference.Dir, TargetSpeed = tSpeed, MinGap = selfHalf + other };
    }

    static float HalfLength(Universe u, Ship s) =>
        Docking.SizeOf(u, s) is { } sz ? ShipSizes.HalfLength(u.Rules, sz) : Collision.ShipRadius;

    public static CombatPilotStep Step(in CombatPilotInput i, float seconds, EconomyRules r)
    {
        if (seconds <= 0f) return new CombatPilotStep(i.Pos, i.Dir, 0f);
        // Flucht und stehendes „Halten“ (Ziel in Reichweite) bleiben beim bisherigen Autopiloten
        if (i.Move == CombatMove.Flee || (i.Move == CombatMove.Hold && !(i.Reach > 0f && Vec2.Distance(i.Pos, i.Target) > i.Reach && i.Wanted > 0f)))
            return Clamp(CombatAutopilot.Step(i, seconds, r), i);

        var to = i.Target - i.Pos;
        float dist = to.Length;
        var toward = dist > 1e-4f ? to * (1f / dist) : i.Dir;
        float minGap = MathF.Max(0.5f, i.MinGap);
        float keep = i.Wanted > 0f ? i.Wanted : minGap * 4f;
        if (i.Reach > 0f) keep = MathF.Min(keep, i.Reach * 0.8f);
        keep = MathF.Max(keep, minGap + (i.TargetRadius > 0f ? 3f : 2f));
        float maxStep = MathF.Max(0f, i.MaxSpeed) * seconds;
        float tStep = i.TargetSpeed * seconds;

        // Folge-Platz: bewegtes Schiff = hinter/seitlich vom Ziel (fester Flankenwinkel je Teilnehmer), sonst auf der eigenen Seite im Haltabstand
        Vec2 slot;
        bool moving = i.TargetRadius <= 0f && i.TargetSpeed > 0.5f && i.TargetDir.Length > 0.5f;
        // NPC-Bewegung bei Begegnungen: nur einem Ziel folgen, das sich entfernt — fliegt es auf mich zu (beide im Anflug), halte ich meinen Platz im Haltabstand
        // (sonst rechneten beide das Tempo des anderen dazu und trafen sich Bug an Bug im Mindestabstand)
        if (moving && r.EncounterMotion && i.TargetDir.X * toward.X + i.TargetDir.Y * toward.Y <= 0f) moving = false;
        if (moving)
        {
            float ang = (i.OrbitSign >= 0f ? 1f : -1f) * 35f;
            float tb = Vec2Bearing(i.TargetDir);
            var back = CombatAutopilot.FromBearing(Normalize(tb + 180f));
            var fromT = dist > 1e-4f ? toward * -1f : back;   // vom Ziel zu mir
            Vec2 slotDir;
            if (fromT.X * back.X + fromT.Y * back.Y >= 0f) slotDir = CombatAutopilot.FromBearing(Normalize(tb + 180f + ang));   // ich bin hinten: Platz hinter/neben dem Ziel
            else
            {
                // ich bin vor dem Ziel: erst seitlich neben es (auf meiner Seite), nicht durch es hindurch
                float cross = back.X * fromT.Y - back.Y * fromT.X;
                slotDir = new Vec2(-back.Y, back.X) * (cross >= 0f ? 1f : -1f);
            }
            slot = i.Target + slotDir * keep;
        }
        else slot = i.Target - toward * keep;
        var toSlot = slot - i.Pos;
        float slotDist = toSlot.Length;
        var desired = slotDist > 1e-4f ? toSlot * (1f / slotDist) : toward;
        // nicht durch das Ziel: nahe am Ziel vom Ziel weg abdrängen
        if (dist < minGap * 2f)
        {
            float w = Math.Clamp(1f - (dist - minGap) / MathF.Max(0.1f, minGap), 0f, 1f);
            var away = toward * -1f;
            var mix = desired * (1f - w) + away * w;
            if (mix.Length > 1e-4f) desired = mix.Normalized();
        }

        bool near = slotDist < keep || dist < keep * 1.2f;
        var face = near ? toward : desired;   // nah: Bug aufs Ziel (Waffen tragen), fern: in Flugrichtung
        var dir = CombatAutopilot.Turn(i.Dir, face, i.RateDeg(r) * seconds);
        float travel;
        if (near)
        {
            float along = dir.X * toSlot.X + dir.Y * toSlot.Y;
            if (r.EncounterMotion)   // NPC-Bewegung bei Begegnungen: wächst der (atmende) Abstand, weicht das Schiff mit dem Bug zum Ziel zurück
                travel = Math.Clamp(along + (moving ? tStep : 0f), -maxStep * Math.Clamp(r.EncounterBackShare, 0f, 1f), maxStep);
            else
            {
                travel = Math.Clamp(along + (moving ? tStep : 0f), 0f, maxStep);
                if (dist < minGap * 2f && along <= 0f) travel = 0f;
            }
        }
        else
        {
            float align = dir.X * desired.X + dir.Y * desired.Y;
            travel = maxStep * MathF.Max(0.3f, align);
            travel = MathF.Min(travel, slotDist + tStep);
        }
        var pos = i.Pos + dir * travel;
        // Mindestabstand hart halten (nie durch das Ziel hindurch)
        var rel = pos - i.Target;
        float d = rel.Length;
        if (d < minGap)
        {
            var push = d > 1e-4f ? rel * (1f / d) : toward * -1f;
            pos = i.Target + push * minGap;
        }
        return Clamp(new CombatPilotStep(pos, dir, (pos - i.Pos).Length / seconds), i);
    }

    static CombatPilotStep Clamp(CombatPilotStep s, in CombatPilotInput i) =>
        i.Arena > 0f && s.Pos.Length > i.Arena ? new CombatPilotStep(s.Pos * (i.Arena / s.Pos.Length), s.Dir, s.Speed) : s;

    static float Vec2Bearing(Vec2 d) => Weapons.FiringArc.Bearing(d);
    static float Normalize(float deg) => Weapons.FiringArc.Normalize180(deg);
}
