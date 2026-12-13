using System.Text.Json;
using SpaceSim.Core.Model;
using SpaceSim.Core.Weapons;

namespace SpaceSim.Core.Combat;

/// <summary>
/// Schusslinie (Schalter <see cref="EconomyRules.LineOfFire"/>): eine Stellung am Rand des Rumpfs feuert nicht in den eigenen Rumpf hinein.
/// Der Rumpf ist eine Ellipse (Halblänge 1, halbe Breite <c>halfWidth</c>; Stationen ein Kreis), die Stellung ein Punkt aus <c>Content/mounts.json</c>.
/// Blockiert, wenn die Schussrichtung gegen die Außennormale der Stellung zeigt. Keine Zufallszüge.
/// </summary>
public static class LineOfFire
{
    sealed class Data
    {
        public Dictionary<string, ShipData> Ships { get; set; } = new();
        public Dictionary<string, StationData> Stations { get; set; } = new();
    }
    sealed class ShipData { public float HalfWidth { get; set; } = 0.5f; public Dictionary<string, float[]> Mounts { get; set; } = new(); }
    sealed class StationData { public Dictionary<string, float[]> Guns { get; set; } = new(); }

    static readonly Lazy<Data> Table = new(() =>
    {
        using var s = typeof(LineOfFire).Assembly.GetManifestResourceStream("SpaceSim.Core.Content.mounts.json") ?? throw new InvalidOperationException("mounts.json fehlt");
        return JsonSerializer.Deserialize<Data>(s, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new Data();
    });

    /// <summary>Montagepunkt (x Steuerbord, z achtern) und halbe Rumpfbreite einer Schiffsstellung; null = keine Daten.</summary>
    public static (float X, float Z, float A)? ShipMount(string modelKey, int slot) =>
        Table.Value.Ships.TryGetValue(modelKey, out var d) && d.Mounts.TryGetValue(slot.ToString(), out var m) && m.Length >= 2 ? (m[0], m[1], d.HalfWidth) : null;

    /// <summary>Montagepunkt eines Stationsgeschützes im Einheitskreis; null = keine Daten.</summary>
    public static (float X, float Z)? StationMount(string typeKey, int gun) =>
        Table.Value.Stations.TryGetValue(typeKey, out var d) && d.Guns.TryGetValue(gun.ToString(), out var m) && m.Length >= 2 ? (m[0], m[1]) : null;

    /// <summary>
    /// Zeigt die Schussrichtung (dirX, dirZ im Modellraum, x Steuerbord, z achtern) vom Punkt (x, z) in den Rumpf (Ellipse mit Halbachse <paramref name="a"/> quer, 1 längs)?
    /// Innen liegende Punkte (Randabstand &lt; <see cref="EconomyRules.LineOfFireRim"/>) blockieren nie.
    /// </summary>
    public static bool IntoHull(EconomyRules r, float x, float z, float a, float dirX, float dirZ)
    {
        a = MathF.Max(0.05f, a);
        float rim = MathF.Sqrt(x * x / (a * a) + z * z);
        if (rim < r.LineOfFireRim) return false;
        float nx = x / (a * a), nz = z;
        float len = MathF.Sqrt(nx * nx + nz * nz);
        float dl = MathF.Sqrt(dirX * dirX + dirZ * dirZ);
        if (len < 1e-6f || dl < 1e-6f) return false;
        return (nx * dirX + nz * dirZ) / (len * dl) < r.LineOfFireInward;
    }

    /// <summary>Schiffsstellung: blockiert die Schusslinie vom Schiff (Kurs <paramref name="headingDeg"/>, Peilungsmaßstab wie <see cref="FiringArc.Bearing"/>, Backbord +) zum Ziel?</summary>
    public static bool Blocked(Universe u, Ship ship, int slot, float headingDeg, Vec2 from, Vec2 to)
    {
        if (!u.Rules.LineOfFire || ship.ModelKey.Length == 0 || ShipMount(ship.ModelKey, slot) is not { } mt) return false;
        var d = to - from;
        if (d.Length < 1e-4f) return false;
        float rel = FiringArc.Normalize180(FiringArc.Bearing(d) - headingDeg) * MathF.PI / 180f;
        return IntoHull(u.Rules, mt.X, mt.Z, mt.A, -MathF.Sin(rel), -MathF.Cos(rel));
    }

    /// <summary>Stationsgeschütz: blockiert die Linie zum Ziel? Die Stationsmodelle stehen unverdreht (Modell-x = Welt-x, Modell-z = Welt-y).</summary>
    public static bool BlockedStation(Universe u, Station st, int gun, Vec2 to)
    {
        if (!u.Rules.LineOfFire || StationMount(st.TypeKey, gun) is not { } mt) return false;
        var d = to - st.Position;
        if (d.Length < 1e-4f) return false;
        return IntoHull(u.Rules, mt.X, mt.Z, 1f, d.X, d.Y);
    }
}
