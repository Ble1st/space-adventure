using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Combat;

/// <summary>
/// Rumpfabstand zwischen zwei Schiffen (Regel <see cref="EconomyRules.EscortClearance"/>): halbe Länge beider Schiffe plus Lücke. Folger und Eskorten zielen
/// nicht mehr auf die Mitte ihres Ziels (die Reise endete mitten im Rumpf großer Schiffe), und gestartete Bordjäger stehen außerhalb des Trägerrumpfes.
/// </summary>
public static class ShipStandoff
{
    /// <summary>Halbe Länge des Schiffs (Größenklasse), ohne Klasse der Schiffsradius.</summary>
    public static float HalfLength(Universe u, Ship s) =>
        Docking.SizeOf(u, s) is { } sz ? ShipSizes.HalfLength(u.Rules, sz) : Collision.ShipRadius;

    /// <summary>Mittenabstand, unter dem sich zwei Schiffe überlappen würden, plus Lücke.</summary>
    public static float Clear(Universe u, Ship a, Ship b) => HalfLength(u, a) + HalfLength(u, b) + u.Rules.EscortClearGap;

    /// <summary>Abstand, ab dem ein Folger als „beim Ziel“ gilt: mindestens <paramref name="keep"/>, bei großem Ziel hinter dem Rumpf.</summary>
    public static float KeepRange(Universe u, Ship follower, Ship target, float keep) =>
        u.Rules.EscortClearance ? MathF.Max(keep, Clear(u, follower, target) + 6f) : keep;

    /// <summary>
    /// Zielpunkt eines Folgers im selben Sektor: auf der Linie vom Ziel zum Folger, einen Rumpfabstand vom Ziel (nie die Mitte). Schalter aus oder anderer
    /// Sektor = <paramref name="pos"/> unverändert.
    /// </summary>
    public static Vec2 GoalNear(Universe u, Ship follower, Ship target, SectorId sector, Vec2 pos)
    {
        if (!u.Rules.EscortClearance || follower.Sector != sector || target.Sector != sector) return pos;
        var from = follower.Transit is null ? follower.Position : pos + new Vec2(0f, 1f);
        var d = from - pos;
        var dir = d.Length > 1e-3f ? d.Normalized() : Vec2.FromAngle(follower.Id.Value * 0.9f);
        return pos + dir * Clear(u, follower, target);
    }
}
