namespace SpaceSim.Core.Content;

/// <summary>
/// Schwerer Laser und L-Module: Inhalte, die nur mit <see cref="Model.EconomyRules.HeavyModules"/> in die Welt kommen — <c>weapon_laser_l</c>,
/// <c>reactor_l</c>, <c>shield_l</c>, <c>armor_plating_l</c>, ihre Werftregale und die neuen Fits von Leviathan und Albatros. Mit abgeschaltetem Schalter
/// nimmt <see cref="WorldBuilder.Build"/> sie heraus und stellt die alten Fits wieder her, damit die Welt bitgleich zur Welt davor bleibt.
/// </summary>
public static class HeavyModuleContent
{
    public static readonly string[] Modules = { "weapon_laser_l", "reactor_l", "shield_l", "armor_plating_l" };

    static readonly Dictionary<string, string[]> OldFits = new()
    {
        ["battlecruiser"] = new[] { "reactor_m", "reactor_m", "fusion_drive_l", "fusion_drive_l", "missile_launcher_s_mk2", "missile_launcher_s_mk2",
            "weapon_laser_m", "weapon_laser_m", "weapon_laser_m", "weapon_laser_m", "shield_m", "shield_m", "armor_plating_m", "armor_plating_m",
            "point_defense_s_mk2", "jammer_s", "point_defense_s_mk2", "power_bank_s_mk2", "weapon_laser_m", "weapon_laser_m", "weapon_laser_s", "reactor_m" },
        ["carrier"] = new[] { "reactor_m", "reactor_m", "fusion_drive_l", "weapon_laser_m", "weapon_laser_m", "weapon_laser_s", "weapon_laser_s",
            "shield_m", "armor_plating_m", "point_defense_s", "point_defense_s", "power_bank_s" },
    };

    /// <summary>Nimmt die L-Module aus der Weltbeschreibung und stellt die alten Fits her (idempotent; ändert <paramref name="def"/>).</summary>
    public static void Strip(WorldDef def)
    {
        def.Modules.RemoveAll(m => Array.IndexOf(Modules, m.Key) >= 0);
        foreach (var t in def.StationTypes)
        {
            t.Recipes.RemoveAll(r => Modules.Any(r.In.ContainsKey) || Modules.Any(r.Out.ContainsKey));
            if (t.Stocks is { } st) foreach (var k in Modules) st.Remove(k);
        }
        foreach (var md in def.ShipModels)
            if (OldFits.TryGetValue(md.Key, out var old) && md.Fit.Count == old.Length)
            {
                // Ersetzt nur die Einträge, die ein L-Modul tragen, und die zwei Raketenwerfer, die dafür aus den Bug-Slots wichen — andere Rücknahmen
                // (Fusionstriebwerk, Kühler …) setzen ihre eigenen Einträge selbst zurück und dürfen nicht wiederkehren.
                bool changed = md.Fit.Any(k => k != null && Array.IndexOf(Modules, k) >= 0);
                if (!changed) continue;
                for (int i = 0; i < old.Length; i++)
                    if (md.Fit[i] is { } cur && (Array.IndexOf(Modules, cur) >= 0 || cur != old[i] && Array.IndexOf(Modules, old[i]) < 0 && md.Key == "battlecruiser" && i is >= 4 and <= 7))
                        md.Fit[i] = old[i];
            }
        def.Rules?.YardLargeModuleKeys?.RemoveAll(k => Array.IndexOf(Modules, k) >= 0);
    }
}
