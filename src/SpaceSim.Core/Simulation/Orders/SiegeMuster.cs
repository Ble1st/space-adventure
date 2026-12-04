using SpaceSim.Core.Combat;
using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle G: Sammelzustand einer Angriffsgruppe. <paramref name="Started"/> = der Befehl wurde gerade erteilt (sonst: die Gruppe greift jetzt an).
/// Nur Anzeige; nicht gespeichert.
/// </summary>
public sealed record SiegeMusterChanged(ShipId Group, string Target, int Ready, int Total, bool Started, string Text) : SimEvent;

/// <summary>
/// Welle G (G1, docs/FLOTTEN.md „Welle G“): gemeinsamer Angriff auf eine Station oder ein Tor. Befund der Spieltests: einzeln erteilte Angriffsbefehle
/// lassen jedes Schiff mit eigenem Tempo losfliegen — das erste (meist das Führungsschiff) kommt allein an, steht im Feuer der Stationsgeschütze und
/// der Verteidiger und ist beschädigt, bevor die übrigen ankommen; mit einem Sammelpunkt vorher fiel dieselbe Station (7000 Hülle) in 566 Ticks ohne
/// Verlust. Regel (<see cref="EconomyRules.SiegeMuster"/>): bekommen mindestens zwei eigene Schiffe zusammen einen Angriffsbefehl auf ein
/// Belagerungsziel, fliegen sie zuerst zu je einem Platz um einen Sammelpunkt im Zielsektor außerhalb der Geschützreichweite (Ziel und verteidigende
/// Stationen + <see cref="EconomyRules.SiegeMusterMargin"/>, auf der Seite des Eintrittstors). Der Angriff beginnt, wenn
/// <see cref="EconomyRules.SiegeMusterShare"/> der Gruppe dort steht (Schiffe, die schon angreifen, zählen mit) oder die Frist
/// <see cref="EconomyRules.SiegeMusterTicks"/> abgelaufen ist. Kein Zufall, Id-Reihenfolge; Zustand nur im Befehl (<see cref="AttackCommand.Group"/>,
/// <see cref="AttackCommand.MusterUntil"/>, <see cref="AttackCommand.Muster"/>). Nur Spielerschiffe — die NPC-Welt ist unberührt.
/// </summary>
public static class SiegeMuster
{
    /// <summary>Abstand eines Schiffsplatzes vom Sammelpunkt.</summary>
    public const float SlotRadius = 14f;
    /// <summary>So nah muss ein Schiff an seinem Platz stehen, um als „da“ zu zählen.</summary>
    public const float ThereRange = 8f;

    /// <summary>Sammelt der Befehl noch (Gruppe gesetzt, nicht gesammelt)?</summary>
    public static bool Gathering(AttackCommand a) => a.Group.Value != 0 && a.MusterUntil > 0;

    /// <summary>Gilt die Sammelregel für diesen Befehl (Schalter, Belagerungsziel)?</summary>
    public static bool Applies(Universe u, AttackCommand a) => u.Rules.SiegeMuster && a.Ship.Value == 0 && FleetAttack.SiegeTargetOf(u, a) is not null;

    /// <summary>
    /// Sammelpunkt im Zielsektor: Abstand = größte Geschützreichweite von Ziel und verteidigenden Stationen dort (mindestens der Belagerungsabstand) + Rand.
    /// Richtung zuerst zum Eintrittstor des ersten Gruppenschiffs außerhalb des Sektors (sonst zur Mitte der Gruppe), dann in 22,5°-Schritten abwechselnd
    /// links/rechts, bis kein verteidigendes Geschütz den Punkt erreicht. Rein.
    /// </summary>
    public static Vec2 Point(Universe u, ISiegeTarget t, IReadOnlyList<Ship> group)
    {
        var r = u.Rules;
        var guns = DefenderGuns(u, t);
        float reach = MathF.Max(t.GunRange, r.SiegeStartDistance);
        float dist = reach + MathF.Max(0f, r.SiegeMusterMargin);
        var dir = ApproachDir(u, t, group);
        float baseAngle = MathF.Atan2(dir.Y, dir.X);
        Vec2? first = null;
        for (int k = 0; k < 16; k++)
        {
            int side = (k + 1) / 2 * (k % 2 == 1 ? 1 : -1);
            var p = CombatSpace.Clear(u, t.Sector, t.Position + Vec2.FromAngle(baseAngle + side * MathF.PI / 8f) * dist);
            first ??= p;
            bool safe = Vec2.Distance(p, t.Position) >= t.GunRange + r.SiegeMusterMargin * 0.5f;
            foreach (var (pos, range) in guns) if (Vec2.Distance(p, pos) < range + r.SiegeMusterMargin * 0.5f) { safe = false; break; }
            if (safe) return p;
        }
        return first ?? t.Position;
    }

    /// <summary>Geschütze der verteidigenden Stationen im Zielsektor (Position, Reichweite ab Mitte); das Ziel selbst nicht.</summary>
    static List<(Vec2 Pos, float Range)> DefenderGuns(Universe u, ISiegeTarget t)
    {
        var list = new List<(Vec2, float)>();
        if (!u.Sectors.TryGetValue(t.Sector, out var sec)) return list;
        foreach (var id in sec.Stations.OrderBy(i => i.Value))
        {
            if (!u.Stations.TryGetValue(id, out var st) || st.IsBuildSite || (t is StationTarget s0 && s0.Station.Id == st.Id)) continue;
            bool defends = st.Owner == t.Owner || (u.FactionOf(st) is { } f && t.Defenders.Contains(f));
            if (!defends) continue;
            float range = StationCombat.GunRange(u, st);
            if (range > 0f) list.Add((st.Position, range));
        }
        return list;
    }

    /// <summary>Anflugrichtung (Einheitsvektor vom Ziel weg): zum Eintrittstor der Route des ersten Gruppenschiffs außerhalb, sonst zur Gruppenmitte.</summary>
    static Vec2 ApproachDir(Universe u, ISiegeTarget t, IReadOnlyList<Ship> group)
    {
        foreach (var s in group)
        {
            var (sec, _) = ThreatMap.Where(u, s);
            if (sec == t.Sector) continue;
            if (u.FindRoute(sec, t.Sector) is { Count: > 0 } route && u.Gates.TryGetValue(route[^1], out var last) && u.Gates.TryGetValue(last.Target, out var entry))
                return Norm(entry.Position - t.Position);
        }
        float x = 0f, y = 0f; int n = 0;
        foreach (var s in group) { var (sec, pos) = ThreatMap.Where(u, s); if (sec != t.Sector) continue; x += pos.X; y += pos.Y; n++; }
        return n > 0 ? Norm(new Vec2(x / n, y / n) - t.Position) : new Vec2(1f, 0f);
    }

    static Vec2 Norm(Vec2 v)
    {
        float l = MathF.Sqrt(v.X * v.X + v.Y * v.Y);
        return l < 1e-3f ? new Vec2(1f, 0f) : new Vec2(v.X / l, v.Y / l);
    }

    /// <summary>Platz eines Schiffs am Sammelpunkt (fester Winkel je Schiffs-Id, aus Felsen geschoben).</summary>
    public static Vec2 Slot(Universe u, AttackCommand a, Ship ship) =>
        CombatSpace.Clear(u, a.Sector, a.Muster + Vec2.FromAngle(ship.Id.Value * 1.7f) * SlotRadius);

    /// <summary>Steht das Schiff an seinem Sammelplatz?</summary>
    public static bool There(Universe u, AttackCommand a, Ship s) =>
        s.Transit is null && s.Sector == a.Sector && Vec2.Distance(s.Position, Slot(u, a, s)) <= ThereRange;

    static bool SameTarget(AttackCommand x, AttackCommand y) => x.Group == y.Group && x.Station == y.Station && x.Gate == y.Gate && x.Ship == y.Ship;

    /// <summary>Gruppe dieses Befehls (eigene Schiffe mit demselben Sammelbefehl) und wie viele davon bereit sind (am Platz, nicht im Gefecht, oder greifen schon an).</summary>
    public static (int Ready, int Total) Status(Universe u, AttackCommand a)
    {
        int ready = 0, total = 0;
        foreach (var s in u.ShipsById())
        {
            if (!s.IsPlayer || s.Command is not AttackCommand c || !SameTarget(c, a) || c.MusterUntil == 0) continue;
            total++;
            if (c.MusterUntil < 0 || (There(u, c, s) && !u.Fights.IsEngaged(s.Id))) ready++;
        }
        return (ready, total);
    }

    /// <summary>Wie viele müssen bereit sein (Anteil aufgerundet, mindestens 2, höchstens alle)?</summary>
    public static int Needed(Universe u, int total) =>
        total <= 1 ? total : Math.Clamp((int)MathF.Ceiling(Math.Clamp(u.Rules.SiegeMusterShare, 0f, 1f) * total - 1e-4f), 2, total);

    /// <summary>
    /// Ein Schritt des Sammelns für ein Schiff. true = sammelt noch (der Ausführer wartet/fliegt), false = gesammelt (der Befehl trägt jetzt
    /// <see cref="AttackCommand.MusterUntil"/> −1, der Angriff beginnt im selben Schritt).
    /// </summary>
    public static bool Step(Universe u, Ship ship, AttackCommand a)
    {
        if (!Gathering(a)) return false;
        bool due = u.Tick >= a.MusterUntil;
        if (!due && !There(u, a, ship))
        {
            OrderMove.MoveTo(u, ship, a.Sector, Slot(u, a, ship), default, out bool there);
            if (!there) return true;
        }
        if (ship.IsPlayer && ship.Transit is null) ship.DockedAt = default;
        var (ready, total) = Status(u, a);
        if (!due && ready < Needed(u, total)) return true;
        // gesammelt: das erste Schiff, das umschaltet, meldet den Angriff der Gruppe
        bool first = !AnyStarted(u, a);
        ship.Command = a with { MusterUntil = -1 };
        if (first)
        {
            string name = FleetAttack.SiegeTargetOf(u, a)?.Name ?? "das Ziel";
            u.Events.Publish(new SiegeMusterChanged(a.Group, name, ready, total, false,
                due && ready < Needed(u, total) ? $"Sammelfrist abgelaufen: {ready} von {total} Schiffen da — Angriff auf {name} beginnt."
                    : $"Gruppe gesammelt ({ready} von {total}) — Angriff auf {name} beginnt."));
        }
        return false;
    }

    static bool AnyStarted(Universe u, AttackCommand a)
    {
        foreach (var s in u.ShipsById())
            if (s.IsPlayer && s.Command is AttackCommand c && SameTarget(c, a) && c.MusterUntil < 0) return true;
        return false;
    }

    /// <summary>
    /// Gemeinsamer Angriffsbefehl an eine Gruppe eigener Schiffe: mit Regel und mindestens zwei fähigen Schiffen bekommt jedes den Befehl mit Sammelgruppe
    /// (Gruppe = kleinste Schiffs-Id, Sammelpunkt, Frist); sonst jedes den Befehl wie bisher. <paramref name="ignoreCapacity"/> gilt je Schiff
    /// (Verbandsmitglieder zählen über den Verband). Liefert die Zahl der Schiffe mit Befehl.
    /// </summary>
    public static int Order(Universe u, IReadOnlyList<Ship> ships, AttackCommand a, Func<Ship, bool> ignoreCapacity, out string message, out string? why) =>
        Order(u, ships, a, ignoreCapacity, out message, out why, out _);

    /// <summary>Wie oben; <paramref name="capacityRefused"/> = Schiffe, die mangels freiem Einzelbefehl keinen Befehl bekamen (Welle H2: in der Meldung genannt).</summary>
    public static int Order(Universe u, IReadOnlyList<Ship> ships, AttackCommand a, Func<Ship, bool> ignoreCapacity, out string message, out string? why, out int capacityRefused)
    {
        why = null;
        capacityRefused = 0;
        var able = new List<Ship>();
        bool honest = u.Rules.FleetCapacityHonest;
        int free = honest ? HonestCapacity.Free(u) : 0;
        foreach (var s in ships.OrderBy(s => s.Id.Value))
        {
            if (Commands.Check(u, s, a) is { } issue) { why ??= issue; continue; }
            // Welle H2: freie Schiffe ohne laufenden Befehl nur bis zur Kapazität — vorab gezählt, damit Sammelgruppe und Meldung die wirkliche Gruppe kennen
            if (honest && !(ignoreCapacity(s) && !HonestCapacity.Binds(u, s)) && HonestCapacity.NeedsSingle(s))
            {
                if (free <= 0) { capacityRefused++; continue; }
                free--;
            }
            able.Add(s);
        }
        var cmd = a;
        if (Applies(u, a) && able.Count >= 2 && FleetAttack.SiegeTargetOf(u, a) is { } t && (u.Rules.MusterDuringPlayerSiege || !RunningForPlayer(u, t)))   // Welle I (5): auch bei laufender Belagerung sammeln
        {
            var p = Point(u, t, able);
            long until = u.Rules.SiegeMusterTicks > 0 ? u.Tick + u.Rules.SiegeMusterTicks : long.MaxValue / 4;
            cmd = a with { Sector = t.Sector, Group = able[0].Id, MusterUntil = until, Muster = p };
        }
        int n = 0;
        foreach (var s in able)
        {
            bool capped = !(ignoreCapacity(s) && !HonestCapacity.Binds(u, s)) && Commands.CapacityIssue(u, s) is not null;
            if (Commands.Give(u, s, cmd, out var m, ignoreCapacity: ignoreCapacity(s))) n++;
            else { why ??= m; if (capped) capacityRefused++; }
        }
        string name = FleetAttack.SiegeTargetOf(u, a)?.Name ?? "das Ziel";
        if (cmd.Group.Value != 0 && n >= 2)
        {
            int need = Needed(u, n);
            message = $"{n} Schiffe sammeln sich vor {name} (außer Geschützreichweite) — Angriff, sobald {need} da sind, spätestens in {MissionRules.Rest(u.Rules.SiegeMusterTicks)}.";
            u.Events.Publish(new SiegeMusterChanged(cmd.Group, name, 0, n, true, message));
        }
        // Welle K (4): nie eine leere Meldung — ohne Befehl nennt sie den ersten Ablehnungsgrund (oder dass kein Schiff fähig war)
        else message = n == 0 ? (capacityRefused > 0 ? "" : $"Kein Schiff greift {name} an: {why?.TrimEnd('.') ?? (ships.Count == 0 ? "keine Schiffe ausgewählt" : "kein fähiges Schiff")}.")
            : $"{n} Schiff{(n == 1 ? "" : "e")} greift {name} an.";
        if (capacityRefused > 0)
        {
            string r = HonestCapacity.RefusedText(capacityRefused) + ".";
            message = message.Length == 0 ? r : message + " " + r;
            why ??= r;
        }
        return n;
    }

    /// <summary>Läuft gegen das Ziel schon eine Belagerung mit Spielerschiffen auf der Angreiferseite? Dann wird nicht gesammelt (sofort beitreten).</summary>
    static bool RunningForPlayer(Universe u, ISiegeTarget t) =>
        SiegeTargets.SiegeOf(u, t.Ref) is { } e && e.Participants.Any(q => q.Active && q.Side == 0 && u.Ships.TryGetValue(q.Ship, out var s) && s.IsPlayer);

    /// <summary>Anzeigetext des Sammelns für die Flotte („sammelt sich vor … (n/m da · spätestens m:ss)“); null = sammelt nicht.</summary>
    public static string? Describe(Universe u, AttackCommand a)
    {
        if (!Gathering(a)) return null;
        var (ready, total) = Status(u, a);
        string name = FleetAttack.SiegeTargetOf(u, a)?.Name ?? "das Ziel";
        return $"Sammelt sich vor {name} ({ready}/{total} da, Angriff ab {Needed(u, total)} · spätestens {MissionRules.Rest(Math.Max(0L, a.MusterUntil - u.Tick))})";
    }
}
