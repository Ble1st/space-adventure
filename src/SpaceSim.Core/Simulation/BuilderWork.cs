using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>Darstellungs-Haltung eines Bauschiffs an seiner Baustelle: Schwebepunkt, Blickrichtung (zur Baustelle), arbeitet es gerade (Montage läuft)?</summary>
public readonly record struct BuilderPose(Vec2 Position, Vec2 Direction, bool Working);

/// <summary>
/// Baustellen-Paket (docs/SCHIFFE.md „Polier schwebt an der Baustelle“): reine Ableitung für die Ansicht — die Simulation parkt das Bauschiff am Andockpunkt
/// der Baustelle (<see cref="Station.DockPoint"/>, dort liefert es ab), gezeigt wird es solange als Zuteilung und Nähe gelten an einem Arbeitspunkt am Rand der
/// Baustelle, dem Rumpf zugewandt, mit leichtem Schweben. Ändert keinen Zustand und liest keinen Zufall (keine Wirkung auf Hash und Simulation).
/// </summary>
public static class BuilderWork
{
    /// <summary>Abstand des Arbeitspunkts vom Baustellenrand (Einheiten).</summary>
    public const float Hover = 7f;

    /// <summary>Baustelle im Sektor des Schiffs, der es zugeteilt ist (null = keine).</summary>
    public static Station? SiteOf(Universe u, Ship ship)
    {
        if (!u.Sectors.TryGetValue(ship.Sector, out var sec)) return null;
        foreach (var id in sec.Stations)
            if (u.Stations.TryGetValue(id, out var st) && st.Site is { Abandoned: false } bs && bs.Builder == ship.Id) return st;
        return null;
    }

    /// <summary>Haltung des Bauschiffs an seiner Baustelle; null = es ist nicht dort (unterwegs, keine Zuteilung) und wird wie jedes Schiff gezeigt.</summary>
    public static BuilderPose? Of(Universe u, Ship ship, double tick)
    {
        if (ship.Transit is not null || ship.Role != ShipRole.Builder) return null;
        var site = SiteOf(u, ship);
        if (site is null || Vec2.Distance(ship.Position, site.Position) > ConstructionRules.OnSite(site)) return null;
        var bsite = site.Site!;
        var away = ship.Position - site.Position;
        float angle = away.Length < 0.01f ? ship.Id.Value * 2.4f : MathF.Atan2(away.Y, away.X);
        angle += 0.10f * MathF.Sin((float)tick / 70f + ship.Id.Value);   // langsames Pendeln am Rand
        float radius = site.Radius + Hover + 1.2f * MathF.Sin((float)tick / 38f + ship.Id.Value * 0.7f);
        var pos = site.Position + Vec2.FromAngle(angle) * radius;
        var dir = (site.Position - pos).Normalized();
        // Handytest „Bauanimation des Poliers wird nie gezeigt“: die Montage (ConstructionAssemblyTicks, ≈ 50 s) beginnt erst mit vollständigem Material — der Polier
        // stand fast immer wartend mit eingeklapptem Arm daneben. Er arbeitet jetzt sichtbar, solange er an seiner Baustelle steht (Material einbauen).
        bool working = !bsite.Abandoned;
        return new BuilderPose(pos, dir, working);
    }
}
