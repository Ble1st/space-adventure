namespace SpaceSim.Core.Content;

/// <summary>
/// Reichweiten (KAMPF.md „Reichweiten und Trefferkurve“): die Weltdatei trägt die neuen Waffenreichweiten samt Zusatzwerten (<c>effectiveRange</c>, <c>muzzleSpeed</c>,
/// <c>resolution</c>, <c>aimLag</c>, <c>pointDefenseRadius</c>) und die zusätzlichen Stationsgeschütze. Mit abgeschaltetem
/// <see cref="Model.EconomyRules.RangeScaleV2"/> setzt <see cref="Strip"/> die alten Werte zurück, damit die Welt bitgleich zur Welt davor bleibt.
/// </summary>
public static class RangeContent
{
    /// <summary>Alte Reichweiten (Welt vor dem Schalter).</summary>
    public static readonly Dictionary<string, float> OldRange = new()
    {
        ["weapon_laser_s"] = 60f, ["weapon_laser_s_mk2"] = 65f, ["weapon_massdriver_s"] = 45f, ["weapon_massdriver_s_mk2"] = 50f,
        ["weapon_laser_m"] = 70f, ["weapon_laser_l"] = 85f, ["missile_launcher_optical_s"] = 90f, ["missile_launcher_s"] = 110f,
        ["missile_launcher_s_mk2"] = 120f, ["missile_launcher_radar_s"] = 130f,
    };

    /// <summary>Neue Reichweiten der Weltdatei; nur ein Wert, der noch so lautet, wird zurückgesetzt (ein eigens gesetzter, z. B. ungültiger Wert bleibt).</summary>
    public static readonly Dictionary<string, float> NewRange = new()
    {
        ["weapon_laser_s"] = 250f, ["weapon_laser_s_mk2"] = 275f, ["weapon_massdriver_s"] = 200f, ["weapon_massdriver_s_mk2"] = 225f,
        ["weapon_laser_m"] = 600f, ["weapon_laser_l"] = 1000f, ["missile_launcher_optical_s"] = 450f, ["missile_launcher_s"] = 600f,
        ["missile_launcher_s_mk2"] = 650f, ["missile_launcher_radar_s"] = 800f,
    };

    /// <summary>Neue Geschützlisten der Weltdatei (nur diese werden zurückgesetzt).</summary>
    public static readonly Dictionary<string, string[]> NewGuns = new()
    {
        ["headquarters"] = new[] { "weapon_laser_l", "weapon_laser_s", "missile_launcher_s", "weapon_laser_s", "weapon_laser_m", "missile_launcher_s" },
        ["shipyard"] = new[] { "weapon_laser_s", "weapon_laser_s", "weapon_laser_l" },
        ["police_station"] = new[] { "weapon_laser_l", "weapon_laser_s", "weapon_massdriver_s" },
        ["platform_heavy"] = new[] { "weapon_laser_m", "weapon_laser_m", "weapon_massdriver_s", "missile_launcher_s", "missile_launcher_s", "weapon_laser_m" },
    };

    static readonly string[] Extra = { "effectiveRange", "muzzleSpeed", "resolution", "aimLag", "pointDefenseRadius" };

    /// <summary>Alte Geschützlisten der geänderten Stationstypen (Stationsgeschütze neu: ein schwerer Laser).</summary>
    public static readonly Dictionary<string, string[]> OldGuns = new()
    {
        ["headquarters"] = new[] { "weapon_laser_s", "weapon_laser_s", "missile_launcher_s", "weapon_laser_s", "weapon_laser_m", "missile_launcher_s" },
        ["shipyard"] = new[] { "weapon_laser_s", "weapon_laser_s" },
        ["police_station"] = new[] { "weapon_laser_s", "weapon_laser_s", "weapon_massdriver_s" },
        ["platform_heavy"] = new[] { "weapon_laser_m", "weapon_laser_m", "weapon_massdriver_s", "missile_launcher_s", "missile_launcher_s" },
    };

    /// <summary>
    /// Schalter aus: alte Reichweiten, ohne Zusatzwerte, alte Geschützlisten. Schalter an: Geschützlisten, die ein fehlendes Modul nennen (schwerer Laser ohne
    /// <see cref="Model.EconomyRules.HeavyModules"/>), fallen auf die alte Liste zurück. Idempotent; ändert <paramref name="def"/>.
    /// </summary>
    public static void Strip(WorldDef def)
    {
        bool on = def.Rules?.RangeScaleV2 == true;
        var have = new HashSet<string>(def.Modules.Select(m => m.Key), StringComparer.Ordinal);
        if (!on)
        {
            foreach (var m in def.Modules)
            {
                if (OldRange.TryGetValue(m.Key, out var old) && m.Stats.TryGetValue("range", out var cur) && cur == NewRange[m.Key]) m.Stats["range"] = old;
                foreach (var k in Extra) m.Stats.Remove(k);
            }
        }
        foreach (var t in def.StationTypes)
        {
            if (t.Defense is not { } d || !OldGuns.TryGetValue(t.Key, out var oldGuns)) continue;
            if (!d.Guns.SequenceEqual(NewGuns[t.Key])) continue;   // eigens geänderte Liste bleibt
            if (!on || d.Guns.Any(g => !have.Contains(g))) { d.Guns.Clear(); d.Guns.AddRange(oldGuns); }
        }
    }
}
