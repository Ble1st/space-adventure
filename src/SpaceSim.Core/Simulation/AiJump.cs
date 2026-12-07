using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// KI nutzt Sprungantriebe (Regel <see cref="EconomyRules.AiJumpDrives"/>): wird aus <see cref="OrderMove.MoveTo"/> gefragt, bevor ein KI-Schiff mit
/// Befehl losfliegt. Gesprungen wird, wenn das Ziel per Tor nicht erreichbar ist (zerstörtes/geschlossenes Tor, Sperre) oder der Sprung mindestens
/// <see cref="EconomyRules.AiJumpMinSaveTicks"/> spart. Absprung im eigenen Sektor (am Ort, im Massenschatten an einem freien Punkt) oder — wenn das Ziel
/// außer Reichweite ist — in einem per Tor erreichbaren Sektor in Antriebsreichweite. Politik prüft der Sprung selbst (<see cref="JumpDrive.StartIssue"/>).
/// Kein Zufall, kein gespeicherter Zustand außer dem Ladezustand des Antriebs.
/// </summary>
public static class AiJump
{
    /// <summary>Darf dieses Schiff überhaupt selbst springen (Regel, KI-gesteuert, nicht Eigentum des Spielers, Antrieb vorhanden)?</summary>
    public static bool Eligible(Universe u, Ship ship) =>
        u.Rules.AiJumpDrives && !ship.IsPlayer && ship.Owner != u.PlayerActor && JumpDrive.Fitted(u, ship);

    /// <summary>Erreicht das Schiff den Sektor per Sprung (direkt oder über einen per Tor erreichbaren Absprungsektor)?</summary>
    public static bool CanReach(Universe u, Ship ship, SectorId to)
    {
        if (!Eligible(u, ship) || to == ship.Sector) return false;
        return JumpOff(u, ship, to) is not null && Allowed(u, ship, to);
    }

    static bool Allowed(Universe u, Ship ship, SectorId to)
    {
        var pass = GateAccess.EvaluateJump(u, ship.Sector, to, GateAccess.ProfileOf(u, ship), ship);
        return pass.Allowed;
    }

    /// <summary>Absprung zum Ziel: aktueller Sektor (wenn in Reichweite), sonst der per Tor nächste Sektor in Reichweite; Stelle ohne Massenschatten.</summary>
    public static (SectorId Sector, Vec2 Pos)? JumpOff(Universe u, Ship ship, SectorId target)
    {
        int range = ship.Stats.JumpRange;
        int direct = JumpDrive.Hops(u, ship.Sector, target);
        if (direct >= 0 && direct <= range)
        {
            var here = JumpDrive.ShadowAt(u, ship.Sector, ship.Position) is null ? ship.Position : JumpDrive.ArrivalSpot(u, ship, target, ship.Sector);
            return (ship.Sector, here);
        }
        return SmugglerSystem.Staging(u, ship, target);
    }

    /// <summary>
    /// Ein Schritt der Sprungentscheidung für eine anstehende Reise. true = das Schiff ist mit dem Sprung beschäftigt (lädt, fliegt zum Absprung oder
    /// wartet auf die Abklingzeit) — der Aufrufer startet keine Torreise. false = normal per Tor fliegen.
    /// </summary>
    public static bool Step(Universe u, Ship ship, SectorId sector, Vec2 pos)
    {
        if (JumpDrive.Charging(ship)) return ship.JumpTarget == sector;
        if (!Eligible(u, ship) || ship.Transit is not null || sector == ship.Sector) return false;
        float gate = Travel.Estimate(u, ship.Sector, ship.Position, sector, pos, ship);
        if (JumpOff(u, ship, sector) is not { } off) return false;
        if (!Allowed(u, ship, sector)) return false;
        float speed = MathF.Max(0.1f, Travel.SpeedOf(ship));
        float toOff = off.Sector == ship.Sector ? Vec2.Distance(ship.Position, off.Pos) / speed
            : Travel.Estimate(u, ship.Sector, ship.Position, off.Sector, off.Pos, ship);
        var arrive = JumpDrive.ArrivalSpot(u, ship, off.Sector, sector);
        float jump = toOff + ship.Stats.JumpChargeTicks + Vec2.Distance(arrive, pos) / speed + JumpDrive.CooldownLeft(u, ship);
        bool gateOpen = !float.IsPositiveInfinity(gate);
        if (gateOpen && gate - jump < u.Rules.AiJumpMinSaveTicks) return false;
        // Abklingzeit: offener Torweg wird geflogen; sonst warten
        long cd = JumpDrive.CooldownLeft(u, ship);
        if (cd > 0) { ship.NextThinkTick = u.Tick + Math.Min(cd, 200); return true; }
        if (ship.Sector == off.Sector && Vec2.Distance(ship.Position, off.Pos) <= 2f)
        {
            if (ship.DockedAt.Value != 0) ship.DockedAt = default;
            if (ship.Cloaked) Cloak.Break(u, ship, "off");
            if (JumpDrive.Start(u, ship, sector) is null) return true;
            return false;   // Laden geht nicht (Leistung, Treibstoff, Politik): Torweg
        }
        if (ship.DockedAt.Value != 0 && ship.Sector == off.Sector) ship.DockedAt = default;
        return OrderMove.Go(u, ship, off.Sector, off.Pos);
    }
}
