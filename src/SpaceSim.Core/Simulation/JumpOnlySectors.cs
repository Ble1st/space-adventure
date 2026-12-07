using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Sprungsektoren ohne Tore (Regel <see cref="EconomyRules.JumpMapNeighbours"/>, docs/ERKUNDUNG.md): ein Sektor ohne ein einziges Tor in einer Welt mit
/// Toren. Er liegt außerhalb des Tor-Netzes — kein NPC-Händler, Schürfer, Bauherr oder Investor fliegt hin, er zählt nicht zur Zerlegung der Karte
/// (<see cref="MapParts"/>) und nicht als isoliert (<see cref="Diagnostics.MapConnectivity"/>). Erreichbar per Sprungantrieb über die Kartennachbarn
/// (<see cref="MapNeighbours"/>, 1 Sprung) oder per Wurmloch. Rein, ohne Zufall. <see cref="Validate"/> ist die Prüfregel für jede Weltquelle — die
/// Weltdatei heute, ein späterer Zufallsgenerator morgen: jeder torlose Sektor braucht mindestens einen Kartennachbarn mit Toren.
/// </summary>
public static class JumpOnlySectors
{
    /// <summary>Ist der Sektor ein torloser Sprungsektor (Regel an, Sektor ohne Tore, die Welt hat Tore)?</summary>
    public static bool Is(Universe u, SectorId id) => u.Rules.JumpMapNeighbours && u.Sectors.TryGetValue(id, out var s) && Is(u, s);

    /// <summary>Wie <see cref="Is(Universe, SectorId)"/> für einen Sektor.</summary>
    public static bool Is(Universe u, Sector s) => u.Rules.JumpMapNeighbours && s.Gates.Count == 0 && u.Gates.Count > 0;

    /// <summary>Gibt es in der Welt überhaupt einen torlosen Sprungsektor?</summary>
    public static bool Any(Universe u)
    {
        if (!u.Rules.JumpMapNeighbours || u.Gates.Count == 0) return false;
        foreach (var s in u.Sectors.Values) if (s.Gates.Count == 0) return true;
        return false;
    }

    /// <summary>Grenzen zwei Sektoren im Kartenraster aneinander (waagerecht, senkrecht, diagonal; nicht derselbe Platz)?</summary>
    public static bool MapAdjacent(Sector a, Sector b)
    {
        float dx = MathF.Abs(a.MapPosition.X - b.MapPosition.X), dy = MathF.Abs(a.MapPosition.Y - b.MapPosition.Y);
        return a.Id != b.Id && dx <= 1.01f && dy <= 1.01f && dx + dy > 0.01f;
    }

    /// <summary>
    /// Sprung-Nachbarn über die Karte: Kartennachbarn, bei denen dieser oder der andere Sektor torlos ist (Regel an); nach Sektor-Id. Zwischen zwei
    /// Sektoren mit Toren gibt es keine Kartenkante — dort gilt das Tor-Netz.
    /// </summary>
    public static IEnumerable<SectorId> MapNeighbours(Universe u, Sector s)
    {
        if (!u.Rules.JumpMapNeighbours || u.Gates.Count == 0) yield break;
        foreach (var o in u.Sectors.Values.OrderBy(x => x.Id.Value))
            if ((s.Gates.Count == 0 || o.Gates.Count == 0) && MapAdjacent(s, o)) yield return o.Id;
    }

    /// <summary>Anzeige: „keine Tore – nur per Sprungantrieb (Nachbarn: …)“; die Nachbarn nur, soweit der Spieler sie kennt.</summary>
    public static string RouteText(Universe u, SectorId sector)
    {
        if (!u.Sectors.TryGetValue(sector, out var s)) return "keine Tore – nur per Sprungantrieb";
        var names = MapNeighbours(u, s).Where(n => Intel.Knowledge.KnowsSector(u, n))
            .Select(n => u.Sectors[n].Name.StartsWith("Sektor ") ? u.Sectors[n].Name[7..] : u.Sectors[n].Name).ToList();
        return names.Count == 0 ? $"{s.Name} hat keine Tore – nur per Sprungantrieb" : $"{s.Name} hat keine Tore – nur per Sprungantrieb von {string.Join(", ", names)}";
    }

    /// <summary>
    /// Prüfregel jeder Weltquelle: jeder torlose Sektor hat einen Kartennachbarn mit Toren, und kein zweiter Sektor liegt auf demselben Kartenplatz.
    /// Liefert den Fehler (deutsch, mit Sektornamen) oder null. Ohne Regel oder ohne Tore: null.
    /// </summary>
    public static string? Validate(Universe u)
    {
        if (!u.Rules.JumpMapNeighbours || u.Gates.Count == 0) return null;
        var all = u.Sectors.Values.OrderBy(s => s.Id.Value).ToList();
        foreach (var s in all)
        {
            if (s.Gates.Count != 0) continue;
            if (all.Any(o => o.Id != s.Id && MathF.Abs(o.MapPosition.X - s.MapPosition.X) < 0.01f && MathF.Abs(o.MapPosition.Y - s.MapPosition.Y) < 0.01f))
                return $"Torloser Sektor '{s.Name}' liegt auf demselben Kartenplatz wie ein anderer Sektor";
            if (!all.Any(o => o.Gates.Count > 0 && MapAdjacent(s, o)))
                return $"Torloser Sektor '{s.Name}' hat keinen Kartennachbarn mit Toren — per Sprung unerreichbar";
        }
        return null;
    }
}
