using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SpaceSim.Core.Content;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// „Geschütze je Modul“ (docs/SCHIFFE.md): die Zuordnung Waffenmodul → Optik liegt als Daten in <c>godot/assets/weapons/weapons.json</c>. Jedes Waffenmodul und jede
/// Punktabwehr der Standardwelt hat eine Optik, jede Optik eine GLB-Datei, jede Stellung in ships.json trägt einen Maßstab, und die Optik passt zur Stellungsart.
/// </summary>
public class WaffenOptikTests
{
    static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "SpaceSim.slnx"))) d = d.Parent;
        Assert.NotNull(d);
        return d!.FullName;
    }

    static JsonDocument Load(params string[] rel) => JsonDocument.Parse(File.ReadAllText(Path.Combine(new[] { RepoRoot() }.Concat(rel).ToArray())));

    [Fact]
    public void JedesWaffenmodul_HatEineOptik_MitDatei()
    {
        using var w = Load("godot", "assets", "weapons", "weapons.json");
        var weapons = w.RootElement.GetProperty("weapons");
        var modules = w.RootElement.GetProperty("modules");
        var u = WorldBuilder.BuildDefault();
        foreach (var m in u.Modules.Values.Where(x => x.IsWeapon && !x.Stats.ContainsKey("mining") || x.Key.StartsWith("point_defense")))
        {
            if (m.Key.StartsWith("mining") || m.Key.Contains("breaker") || m.Key.Contains("drill") || m.Key.Contains("tractor")) continue;
            Assert.True(modules.TryGetProperty(m.Key, out var vis), $"Waffenmodul {m.Key} ohne Optik in weapons.json");
            Assert.True(weapons.TryGetProperty(vis.GetString()!, out _), $"Optik {vis} von {m.Key} fehlt unter weapons");
        }
        foreach (var o in weapons.EnumerateObject())
            Assert.True(File.Exists(Path.Combine(RepoRoot(), "godot", "assets", "weapons", o.Value.GetProperty("file").GetString()!)), $"Datei von {o.Name} fehlt");
    }

    [Fact]
    public void Stellungen_TragenMassstab_UndOptikPasstZurArt()
    {
        using var w = Load("godot", "assets", "weapons", "weapons.json");
        using var s = Load("godot", "assets", "ships", "ships.json");
        var weapons = w.RootElement.GetProperty("weapons");
        var modules = w.RootElement.GetProperty("modules");
        foreach (var model in s.RootElement.GetProperty("models").EnumerateObject())
            foreach (var hp in model.Value.GetProperty("hardpoints").EnumerateArray())
            {
                Assert.True(hp.TryGetProperty("size", out _), $"{model.Name} Slot {hp.GetProperty("slot")} ohne size");
                if (hp.TryGetProperty("module", out var mod) && mod.ValueKind == JsonValueKind.String && modules.TryGetProperty(mod.GetString()!, out var vis))
                {
                    string kind = hp.GetProperty("kind").GetString()!;
                    string wk = weapons.GetProperty(vis.GetString()!).GetProperty("kind").GetString()!;
                    // starre Bugwaffen nutzen die schlanke gun-Fassung der Turmoptik (gunVariants), sonst muss die Art gleich sein
                    Assert.True(kind == wk || kind == "gun" && wk == "turret", $"{model.Name}: {mod} ({wk}) passt nicht zur Stellungsart {kind}");
                }
            }
    }
}
