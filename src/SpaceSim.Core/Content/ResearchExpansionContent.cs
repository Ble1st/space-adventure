namespace SpaceSim.Core.Content;

/// <summary>
/// Ausbau Punkt 7 (docs/FORSCHUNG.md „Forschung Ausbau“): Inhalte, die nur mit <see cref="Model.EconomyRules.ResearchExpansion"/> in die Welt kommen —
/// Ware Medizin, Stationstyp Pharmalabor samt Startstation, das Medizinrezept der Kolonie, das Medizinlager der Forschungsstation und die zwölf neuen
/// Projekte (Forschungsrezepte und Boni). Mit abgeschaltetem Schalter nimmt <see cref="WorldBuilder.Build"/> sie heraus, damit die Welt bitgleich bleibt.
/// </summary>
public static class ResearchExpansionContent
{
    public const string Medicine = "medicine";
    public const string PharmaLab = "pharma_lab";

    /// <summary>Schlüssel der neuen Projekte (Content-Reihenfolge der Weltdatei).</summary>
    public static readonly string[] Projects =
    {
        "med_synthesis", "field_medicine", "hydroponics", "blast_furnace", "nanolithography", "assembly_line",
        "yard_logistics", "modular_hulls", "diamond_drills", "capacitor_banks", "shield_lattice", "shield_harmonics",
    };

    /// <summary>Alle Schlüssel (Ware, Stationstyp), die mit dem Ausbau kamen.</summary>
    public static readonly string[] Keys = { Medicine, PharmaLab };

    /// <summary>Nimmt die Inhalte des Ausbaus aus der Weltbeschreibung (idempotent; ändert <paramref name="def"/>).</summary>
    public static void Strip(WorldDef def)
    {
        def.Goods.RemoveAll(g => g.Key == Medicine);
        def.StationTypes.RemoveAll(t => t.Key == PharmaLab);
        foreach (var t in def.StationTypes)
        {
            t.Recipes.RemoveAll(r => r.In.ContainsKey(Medicine) || r.Out.ContainsKey(Medicine));
            t.Stocks?.Remove(Medicine);
        }
        int removed = 0;
        foreach (var sec in def.Sectors) removed += sec.Stations.RemoveAll(st => st.Type == PharmaLab);
        if (removed > 0 && def.Rules is { } r) r.MaxStations -= removed;   // Bau-Spielraum des Lebenszyklus wie vorher
        def.Research.RemoveAll(p => Array.IndexOf(Projects, p.Key) >= 0);
        foreach (var p in def.Research) p.Recipes.Clear();
    }
}
