using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;

namespace SpaceSim.Core.Combat;

/// <summary>Dynamisches Gefecht: Manöverphase eines NPC-Teilnehmers im räumlichen Gefecht (gespeichert als Zahl; neue Werte nur anhängen).</summary>
public enum RunPhase
{
    None = 0,
    /// <summary>Anflug mit Vorhalt, seitlich versetzt auf die Vorbeiflug-Bahn, Bug (und Bugwaffen) zum Ziel.</summary>
    Attack = 1,
    /// <summary>Vorbeiflug: geradeaus durch, nicht mehr drehen (Feuerfenster der Bugwaffen geht zu Ende, Türme schießen weiter).</summary>
    Pass = 2,
    /// <summary>Ausbrechen: zur Seite weg vom Ziel, Abstand gewinnen.</summary>
    Break = 3,
    /// <summary>Wende zum Ziel mit gedrosseltem Tempo (Bogen nach Wendefähigkeit der Klasse).</summary>
    Turn = 4,
    /// <summary>Großschiff/Abstandsschiff: Abstand halten, quer zur Ziellinie pendeln (Breitseite).</summary>
    Glide = 5,
    /// <summary>Absetzen bei Schaden, bis der Schild zurück ist.</summary>
    Withdraw = 6,
}

/// <summary>
/// Dynamisches Gefecht (Schalter <see cref="EconomyRules.CombatDynamics"/>, docs/KAMPF.md „Dynamisches Gefecht“). Ersetzt im räumlichen Gefecht gegen Schiffsziele
/// den Folge-Flug (<see cref="CombatPursuit"/>) und die Überlagerungen aus <see cref="EncounterMotion"/> durch einen kleinen Zustandsautomaten je Teilnehmer:
/// leichte Schiffe fliegen Angriffsläufe (Anflug → Vorbeiflug → Ausbrechen → Wende → Anflug von der anderen Flanke), Großschiffe und Abstandsschiffe pendeln
/// quer zur Ziellinie. Das Schiff fliegt in Blickrichtung (außer beim Pendeln großer Schiffe, die mit Steuerdüsen gleiten) und dreht nie schneller als seine
/// Klasse. Rein und deterministisch, ohne Zufall: Phasen hängen nur von Lage, Tick und Schiffs-Id ab.
/// </summary>
public static class CombatDynamics
{
    /// <summary>Gilt die Regel in diesem Gefecht (Schalter an, räumlich)?</summary>
    public static bool Active(Universe u, Encounter e) => u.Rules.CombatDynamics && e.Spatial;

    /// <summary>Höchsttempo im räumlichen Gefecht in Einheiten je Sekunde: alt = Reisetempo (Einheiten je Tick) als Tempo je Sekunde gelesen, neu = umgerechnet.</summary>
    public static float SpaceSpeed(Universe u, Encounter e, Ship ship)
    {
        float v = Travel.SpeedOf(ship) * ShipSystems.SpeedFactor(u, ship);
        return Active(u, e) ? v / SimClock.TickInterval * MathF.Max(0f, u.Rules.DynSpeedShare) : v;
    }

    /// <summary>
    /// Tempo des Ziels für die Trefferregel: mit der Regel das Quertempo relativ zum Schützen (Bewegung beider im letzten Takt, senkrecht zur Schusslinie), sonst
    /// das Gesamttempo des Ziels wie bisher.
    /// </summary>
    public static float HitSpeed(Universe u, Encounter e, CombatParticipant shooter, CombatParticipant target, float seconds = 0.25f)
    {
        if (!Active(u, e) || !u.Rules.DynCrossSpeedHits || !shooter.InSpace || !target.InSpace || seconds <= 0f) return target.Speed;
        var line = target.Pos - shooter.Pos;
        float len = line.Length;
        if (len < 1e-4f || float.IsNaN(target.PrevPos.X) || float.IsNaN(shooter.PrevPos.X)) return target.Speed;
        var n = line * (1f / len);
        var rel = (target.Pos - target.PrevPos) - (shooter.Pos - shooter.PrevPos);
        return MathF.Abs(rel.X * n.Y - rel.Y * n.X) / seconds;
    }

    /// <summary>Fliegt dieses Schiff Angriffsläufe (leicht, kurzer Haltabstand) oder pendelt es (groß, Abstandsschiff)?</summary>
    public static bool Runs(Universe u, Ship ship, float wanted) =>
        (int)(Docking.SizeOf(u, ship) ?? SlotSize.S) <= u.Rules.DynRunMaxSize && wanted <= u.Rules.DynRunMaxDistance;

    /// <summary>Hat das Schiff Bugwaffen (Waffe ohne Lenkrakete in einem Slot mit Bogen &lt; 360°)? Dann zeigt auch das pendelnde Großschiff mit dem Bug zum Ziel.</summary>
    public static bool HasBowGuns(Universe u, Ship ship)
    {
        for (int slot = 0; slot < ship.Fit.Count && slot < ship.Slots.Count; slot++)
            if (Gunnery.WeaponAt(u, ship, slot) is { } m && !Missiles.IsMissile(m) && (ship.Slots[slot].Arc ?? 360f) < 360f) return true;
        return false;
    }

    /// <summary>Rang unter den aktiven Mitstreitern derselben Seite mit demselben Ziel (nach Schiffs-Id): Rotten greifen versetzt und von beiden Flanken an.</summary>
    static int Rank(Encounter e, CombatParticipant p)
    {
        int rank = 0;
        foreach (var q in e.Participants)
            if (q.Active && q.Side == p.Side && q.Target == p.Target && q.Ship.Value < p.Ship.Value) rank++;
        return rank;
    }

    static float Angle(Vec2 a, Vec2 b) => MathF.Abs(FiringArc.Normalize180(FiringArc.Bearing(a) - FiringArc.Bearing(b)));
    static Vec2 Rotate(Vec2 d, float deg) => CombatAutopilot.FromBearing(FiringArc.Bearing(d) + deg);
    static void Set(CombatParticipant p, RunPhase phase, long tick) { p.Run = phase; p.RunSince = tick; }

    /// <summary>Ausbrechen beginnen: Kurs einmal festlegen (weg vom Ziel, je Anlauf anders zur Flanke gedreht) — ein mitgedrehter Kurs wäre wieder ein Kreis um das Ziel.</summary>
    static void StartBreak(Universe u, CombatParticipant p, Ship ship, Vec2 toward, int side, long now)
    {
        Set(p, RunPhase.Break, now);
        float h1 = Hash01(ship.Id.Value, now);
        p.RunHeading = FiringArc.Bearing(Rotate(toward * -1f, (side >= 0 ? 1f : -1f) * u.Rules.DynBreakAngle * (0.6f + 0.8f * h1)));
    }

    /// <summary>
    /// Ein Bewegungsschritt gegen ein Schiffsziel (<paramref name="target"/> im Raum). <paramref name="i"/>: Eingabe mit Höchsttempo in E/s, Ziel, Haltabstand
    /// (<see cref="CombatPilotInput.Wanted"/>), Mindestabstand, Drehrate, Gefechtsfläche. Ändert die Manöverphase des Teilnehmers.
    /// </summary>
    public static CombatPilotStep Step(Universe u, Encounter e, CombatParticipant p, Ship ship, in CombatPilotInput i, CombatParticipant target, float seconds)
    {
        var r = u.Rules;
        if (seconds <= 0f) return new CombatPilotStep(i.Pos, i.Dir, 0f);
        long now = u.Tick;
        var to = i.Target - i.Pos;
        float dist = to.Length;
        var toward = dist > 1e-4f ? to * (1f / dist) : i.Dir;
        float wanted = MathF.Max(i.Wanted, MathF.Max(1f, i.MinGap) * 3f);
        bool runs = Runs(u, ship, i.Wanted);
        float tick = SimClock.TickInterval;

        // Zustand anlegen: Rotten versetzt (ungerade Ränge beginnen mit Ausbrechen), Flanke nach Rang
        if (p.Run == RunPhase.None || (!runs && p.Run is not (RunPhase.Glide or RunPhase.Withdraw)) || (runs && p.Run == RunPhase.Glide))
        {
            int rank = Rank(e, p);
            p.RunSide = rank % 2 == 0 ? 1 : -1;
            if (!runs) Set(p, RunPhase.Glide, now - GlideTicks(r, i, wanted) / 2);
            else if (rank % 2 == 1 && dist < wanted * 1.5f) StartBreak(u, p, ship, toward, p.RunSide, now);
            else Set(p, RunPhase.Attack, now);
        }
        int side = p.RunSide >= 0 ? 1 : -1;
        long inPhase = now - p.RunSince;

        // Absetzen bei Schaden (einmal je Schwächephase: ±2 merkt es, bis der Schild zurück ist)
        float shieldMax = ship.Stats.Shield;
        float shieldShare = shieldMax > 0f ? ship.ShieldNow / shieldMax : 0f;
        if (Math.Abs(p.RunSide) == 2 && (shieldMax <= 0f || shieldShare >= r.DynRecoverShield)) p.RunSide = side;
        if (p.Run != RunPhase.Withdraw && Math.Abs(p.RunSide) != 2 && ship.Hull < r.DynWithdrawHull * ship.MaxHull && shieldShare <= r.DynWithdrawShield && dist < i.Reach * 1.1f)
        {
            Set(p, RunPhase.Withdraw, now);
            p.RunSide = side * 2;
            inPhase = 0;
        }

        bool threatened = p.Run is RunPhase.Attack or RunPhase.Turn or RunPhase.Withdraw
            && (ship.Systems.ShieldPauseUntil > now || EncounterMotion.ThreatChance(u, e, p, ship, out _) >= r.DynJinkChance);
        float jink = threatened ? (((now + CombatManeuvers.Offset(ship.Id, 997)) / Math.Max(1, r.DynJinkTicks)) % 2 == 0 ? 1f : -1f) * r.DynJinkDeg : 0f;

        float minGap = MathF.Max(0.5f, i.MinGap);
        float full = MathF.Max(0f, i.MaxSpeed);
        float turnDeg = i.RateDeg(r) * seconds;
        Vec2 face;
        float speed = full;
        Vec2? slide = null;   // Pendeln: Bewegung nicht in Blickrichtung

        switch (p.Run)
        {
            case RunPhase.Withdraw:
            {
                face = Rotate(toward * -1f, jink + side * 20f);
                if ((shieldMax > 0f && shieldShare >= r.DynRecoverShield) || inPhase >= r.DynWithdrawMaxTicks || (i.Arena > 0f && i.Pos.Length > i.Arena * 0.92f))
                    Set(p, RunPhase.Turn, now);
                break;
            }
            case RunPhase.Glide:
            {
                // Breitseiten-Stellung halten: der Abstand wechselt zwischen nah und fern (radial, je Strecke die andere Seite des Bandes), quer nur ein kleiner Drift —
                // kein Umrunden. Bug zum Ziel (Bugwaffen) oder Breitseite (quer zur Ziellinie).
                int legs = GlideTicks(r, i, wanted);
                if (inPhase >= legs) { p.RunSide = -side; side = -side; p.RunSince = now; }
                var perp = new Vec2(-toward.Y, toward.X);
                float want = wanted * (1f - side * r.DynGlideShare);
                if (i.Reach > 0f) want = MathF.Min(want, i.Reach * 0.9f);
                want = MathF.Max(want, minGapFor(i) * 3f);
                float err = dist - want;
                float radial = MathF.Abs(err) <= wanted * r.DynGlideBand * 0.25f ? 0f : Math.Clamp(err / MathF.Max(1f, wanted * 0.25f), -1f, 1f) * full * r.DynGlideRadialShare;
                // Quertempo pendelt sinusförmig hin und her (Netto-Weg ≈ 0, kein Umrunden), schwächt aber die Trefferchance (Quertempo-Term) wie ein Ausweichen
                float weave = r.DynGlideWeaveTicks > 0 ? MathF.Sin(2f * MathF.PI * (now + (ship.Id.Value % 7) * 9) / r.DynGlideWeaveTicks) : side;
                bool far = dist > wanted * 1.6f || (i.Reach > 0f && dist > i.Reach);
                var v = toward * (far ? full * r.DynPursuitBoost : radial) + perp * (far ? 0f : weave * full * r.DynGlideSpeedShare);
                float vl = v.Length;
                float vmax = far ? full * r.DynPursuitBoost : full;
                if (vl > vmax && vl > 1e-6f) v = v * (vmax / vl);
                slide = v;
                face = far || HasBowGuns(u, ship) ? toward : perp * (float)(((ship.Id.Value & 1) == 0) ? 1 : -1);
                break;
            }
            default:
            {
                float pass = MathF.Max(wanted * r.DynPassShare, minGap * 3f);
                // Vorbeiflug an der Flanke des Anlaufs (wechselt je Anlauf: kein Umrunden in eine Richtung); greift das Ziel selbst gerade mich an (Gegenanflug), immer
                // dieselbe Seite (relativ zum eigenen Kurs) für beide, damit sie zu verschiedenen Seiten ausweichen statt aufeinander zu; die Seite wechselt im gemeinsamen Takt (<see cref="EconomyRules.DynHeadOnSideTicks"/>), sonst umrunden sich zwei Gegner Pass für Pass in einer Drehrichtung. Rotten mit wachsendem Seitenabstand.
                bool headOn = target.Run is RunPhase.Attack or RunPhase.Pass && target.Target == p.Ship;
                float gap = (headOn ? HeadOnSide(u, now) : side) * minGap * MathF.Max(1f, r.DynPassGapLengths) * (1f + 0.5f * MathF.Min(3, Rank(e, p)));
                if (p.Run == RunPhase.Attack)
                {
                    // Vorhalt: wohin das Ziel fliegt, seitlich versetzt auf die Vorbeiflug-Bahn der eigenen Flanke
                    var tv = float.IsNaN(target.PrevPos.X) ? default : (target.Pos - target.PrevPos) * (1f / tick);
                    float lead = InterceptSeconds(i.Target - i.Pos, tv, full * 0.9f, r.DynLeadSeconds);
                    var aimC = i.Target + tv * lead;
                    var la = aimC - i.Pos;
                    float ll = la.Length;
                    var ln = ll > 1e-4f ? la * (1f / ll) : toward;
                    var aim = aimC + new Vec2(-ln.Y, ln.X) * gap - i.Pos;
                    face = aim.Length > 1e-4f ? aim.Normalized() : toward;
                    if (dist > pass * 1.6f && dist < wanted * r.DynJinkRangeShare) face = Rotate(face, jink);   // Haken nur im Gefechtsbereich, nicht beim Nachsetzen auf ein fliehendes Ziel (Zickzack kostet Tempo)
                    if (dist < pass) Set(p, RunPhase.Pass, now);
                    else if (dist < wanted && Angle(i.Dir, toward) > 100f) StartBreak(u, p, ship, toward, side, now);   // Ziel ist hinter mir
                    // Kurvenkampf vermeiden: kommt der Bug nicht auf die Anflugbahn (beide drehen umeinander) oder dauert der Anflug zu lange → ausbrechen, neu ansetzen
                    else if (dist < wanted * 2f && ((inPhase >= 8 && Angle(i.Dir, face) > 60f) || inPhase >= r.DynAttackMaxTicks)) StartBreak(u, p, ship, toward, side, now);
                }
                else if (p.Run == RunPhase.Pass)
                {
                    face = i.Dir;
                    if (dist < gap) face = (i.Dir + toward * -1f).Normalized();   // zu nah: vom Ziel weg biegen
                    if ((inPhase >= 2 && (i.Dir.Dot(toward) < 0f || dist > pass * 1.5f)) || inPhase >= 16) StartBreak(u, p, ship, toward, side, now);
                }
                else if (p.Run == RunPhase.Break)
                {
                    // je Anlauf anders (fest aus Schiffs-Id und Beginn des Ausbrechens): Winkel 0,6–1,4 ×, Auslauf 0,8–1,3 × — keine starre Acht
                    float h2 = Hash01(ship.Id.Value * 7 + 3, p.RunSince);
                    face = CombatAutopilot.FromBearing(p.RunHeading);
                    float extend = MathF.Max(wanted * r.DynExtendShare, full * r.DynExtendSeconds) * (0.8f + 0.5f * h2);
                    if (i.Reach > 0f) extend = MathF.Min(extend, MathF.Max(wanted, i.Reach * 0.8f));
                    bool edge = i.Arena > 0f && i.Pos.Length > i.Arena * 0.9f;
                    if ((inPhase >= 4 && dist >= extend) || inPhase >= r.DynBreakMaxTicks || edge) Set(p, RunPhase.Turn, now);
                }
                else   // Wende
                {
                    face = Rotate(toward, jink * 0.5f);
                    speed = full * Math.Clamp(r.DynTurnSpeedShare, 0.1f, 1f);
                    if (Angle(i.Dir, toward) <= r.DynTurnDoneDeg || inPhase >= 60)
                    {
                        Set(p, RunPhase.Attack, now);
                        p.RunSide = Math.Abs(p.RunSide) == 2 ? -side * 2 : -side;   // nächster Anlauf von der anderen Flanke
                    }
                }
                break;
            }
        }

        var dir = CombatAutopilot.Turn(i.Dir, face, turnDeg);
        var pos = slide is { } sv ? i.Pos + sv * seconds : i.Pos + dir * (speed * seconds);
        // nie durch das Ziel; in der Gefechtsfläche bleiben
        var rel = pos - i.Target;
        float d = rel.Length;
        if (d < minGap) pos = i.Target + (d > 1e-4f ? rel * (1f / d) : dir * -1f) * minGap;
        if (i.Arena > 0f && pos.Length > i.Arena) pos = pos * (i.Arena / pos.Length);
        return new CombatPilotStep(pos, dir, (pos - i.Pos).Length / seconds);
    }

    /// <summary>Gemeinsame Ausweichseite im Gegenanflug (aus dem Tick, damit beide dieselbe wählen): wechselt alle <see cref="EconomyRules.DynHeadOnSideTicks"/> Ticks.</summary>
    static float HeadOnSide(Universe u, long now) => (now / Math.Max(1, u.Rules.DynHeadOnSideTicks)) % 2 == 0 ? 1f : -1f;

    static float minGapFor(in CombatPilotInput i) => MathF.Max(0.5f, i.MinGap);

    /// <summary>Abfangzeit: kleinste positive Zeit t mit |r + v·t| = s·t (Vorhalt auf ein querfliegendes Ziel statt Verfolgungskurve), höchstens <paramref name="cap"/>; 0 = kein Abfangen möglich.</summary>
    internal static float InterceptSeconds(Vec2 r, Vec2 v, float s, float cap)
    {
        float a = v.Dot(v) - s * s, b = 2f * r.Dot(v), c = r.Dot(r);
        float t;
        if (MathF.Abs(a) < 1e-4f) t = b < -1e-6f ? -c / b : 0f;
        else
        {
            float disc = b * b - 4f * a * c;
            if (disc < 0f) return MathF.Min(cap, MathF.Sqrt(c) / MathF.Max(1f, s));
            float sq = MathF.Sqrt(disc), t1 = (-b - sq) / (2f * a), t2 = (-b + sq) / (2f * a);
            t = t1 > 0f && t2 > 0f ? MathF.Min(t1, t2) : MathF.Max(t1, t2);
        }
        return Math.Clamp(t, 0f, cap);
    }

    /// <summary>Feste Zahl 0..1 aus zwei Werten (kein Zufallszug).</summary>
    static float Hash01(int a, long b)
    {
        uint h = (uint)a * 2654435761u ^ (uint)b * 40503u ^ (uint)(b >> 32) * 2246822519u;
        h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
        return (h & 0xFFFF) / 65535f;
    }

    /// <summary>Ticks je Pendelstrecke: 2 × Halbhub (Anteil × Haltabstand) bei Quertempo, 40 … 240.</summary>
    static int GlideTicks(EconomyRules r, in CombatPilotInput i, float wanted)
    {
        float v = MathF.Max(0.5f, i.MaxSpeed * MathF.Max(0.05f, r.DynGlideRadialShare));
        float seconds = 2f * r.DynGlideShare * wanted / v;
        return Math.Clamp((int)MathF.Ceiling(seconds / SimClock.TickInterval) + 20, 40, 260);
    }
}
