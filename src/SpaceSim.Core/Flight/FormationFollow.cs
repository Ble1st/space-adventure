using SpaceSim.Core.Model;

namespace SpaceSim.Core.Flight;

/// <summary>Angezeigter Zustand eines Verbandsbegleiters (nur Darstellung, nie gespeichert).</summary>
public struct FollowerState
{
    public Vec2 Pos;
    public Vec2 Vel;
    public Vec2 Dir;
    public bool Init;
}

/// <summary>
/// Verbandsfolge (Handytest: „Bei Verband drehen des eigenen Schiffs zieht alle Verbandschiffe einfach mit“): reine Darstellungsmathematik für die Begleiter
/// eines Verbands, den der Spieler führt. Statt die Formationsplätze starr mit der Blickrichtung des Spielers zu drehen, dreht der Formationsbezug langsam
/// (<see cref="SlotTurnRate"/>) nach, und jeder Begleiter fliegt mit eigener Höchstgeschwindigkeit, Beschleunigung und Wendigkeit zu seinem Platz. Begleiter
/// halten Abstand zum Spieler und zueinander (kein Durchfliegen). Die Simulation bleibt unberührt (die Formation war schon immer nur Darstellung).
/// </summary>
public static class FormationFollow
{
    /// <summary>Drehrate des Formationsbezugs (rad/s) — eine schnelle Wende des Spielers schwenkt die Plätze langsam herum.</summary>
    public const float SlotTurnRate = 1.2f;
    /// <summary>Höchstgeschwindigkeit eines Begleiters (Einheiten/s; der Spieler fliegt höchstens 45).</summary>
    public const float MaxSpeed = 60f;
    /// <summary>Beschleunigung (Einheiten/s²).</summary>
    public const float Accel = 55f;
    /// <summary>Wendigkeit der Nase (rad/s).</summary>
    public const float TurnRate = 2.6f;
    /// <summary>Weiter weg als das (Sprung, Neuaufbau, Einstieg): sofort an den Platz setzen.</summary>
    public const float SnapDistance = 200f;
    /// <summary>Zielgeschwindigkeit je Einheit Abstand zum Platz (1/s).</summary>
    public const float Gain = 2.2f;

    /// <summary>Dreht <paramref name="cur"/> höchstens um <paramref name="maxRad"/> in Richtung <paramref name="target"/> (beide normiert zurück).</summary>
    public static Vec2 TurnToward(Vec2 cur, Vec2 target, float maxRad)
    {
        var c = cur.Normalized();
        var t = target.Normalized();
        float a = MathF.Atan2(c.X * t.Y - c.Y * t.X, c.Dot(t));
        if (MathF.Abs(a) <= maxRad) return t;
        float step = MathF.Sign(a) * maxRad;
        float cs = MathF.Cos(step), sn = MathF.Sin(step);
        return new Vec2(c.X * cs - c.Y * sn, c.X * sn + c.Y * cs).Normalized();
    }

    /// <summary>Nachgezogener Formationsbezug: dreht mit <see cref="SlotTurnRate"/> zur Blickrichtung des Spielers.</summary>
    public static Vec2 StepHeading(Vec2 current, Vec2 playerHeading, float dt) =>
        current.Length < 1e-4f ? playerHeading.Normalized() : TurnToward(current, playerHeading, SlotTurnRate * MathF.Max(0f, dt));

    /// <summary>Mindestabstand eines Begleiters zum Spieler bzw. zueinander bei Formationsabstand <paramref name="gap"/>.</summary>
    public static float KeepOut(float gap) => MathF.Max(5f, gap * 0.6f);

    /// <summary>
    /// Ein Schritt eines Begleiters zu seinem Platz <paramref name="slot"/>: Geschwindigkeit begrenzt, Beschleunigung begrenzt, Nase mit
    /// <see cref="TurnRate"/> (in Fahrt zur Flugrichtung, sonst zur Formationsrichtung <paramref name="facing"/>), danach Abstand zum Spieler
    /// <paramref name="leader"/> und zu <paramref name="others"/> (bereits gesetzte Begleiter) mindestens <paramref name="keepOut"/>. Zu weit weg = sofort am Platz.
    /// </summary>
    public static FollowerState Step(FollowerState s, Vec2 slot, Vec2 facing, float dt, Vec2 leader, float keepOut, IReadOnlyList<Vec2>? others = null)
    {
        if (!s.Init || Vec2.Distance(s.Pos, slot) > SnapDistance)
            return new FollowerState { Pos = slot, Vel = default, Dir = facing.Normalized(), Init = true };
        dt = MathF.Max(0f, dt);
        var to = slot - s.Pos;
        float d = to.Length;
        var want = d < 1e-4f ? default : to.Normalized() * MathF.Min(MaxSpeed, d * Gain);
        var dv = want - s.Vel;
        float maxDv = Accel * dt;
        var vel = dv.Length <= maxDv ? want : s.Vel + dv.Normalized() * maxDv;
        if (vel.Length > MaxSpeed) vel = vel.Normalized() * MaxSpeed;
        var pos = s.Pos + vel * dt;
        // kein Durchfliegen: Abstand zum Spieler und zu den anderen Begleitern (nach außen schieben — höchstens so weit, wie sich der Spieler in diesem Schritt bewegt hat)
        pos = PushOut(pos, leader, keepOut);
        if (others is not null) foreach (var o in others) pos = PushOut(pos, o, keepOut * 0.8f);
        var face = vel.Length > 2f ? vel : facing;
        var dir = TurnToward(s.Dir.Length < 1e-4f ? facing : s.Dir, face, TurnRate * dt);
        return new FollowerState { Pos = pos, Vel = vel, Dir = dir, Init = true };
    }

    static Vec2 PushOut(Vec2 p, Vec2 from, float r)
    {
        var d = p - from;
        float l = d.Length;
        if (l >= r) return p;
        var n = l > 1e-4f ? d * (1f / l) : new Vec2(1f, 0f);
        return from + n * r;
    }
}
