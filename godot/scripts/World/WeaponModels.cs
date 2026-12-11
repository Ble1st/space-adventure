using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// „Geschütze je Modul“ (docs/SCHIFFE.md): austauschbare Waffenmodelle aus <c>res://assets/weapons/&lt;key&gt;.glb</c> (<c>tools/blender/build_weapons.py</c>) und die
/// Zuordnung Waffenmodul → Optik aus <c>weapons.json</c> (Daten, keine Modulschlüssel im Code). Ursprung = Sockelmitte, oben = +Y, Rohr nach −Z, Maßstab s = 1 = Turmgröße 1;
/// die Stellung in <c>ships.json</c> gibt den Maßstab. Szenen und Materialien sind je Optik geteilt (PackedScene-Cache, Oberflächen-Details einmal je Material).
/// </summary>
public static class WeaponModels
{
	public const string Dir = "res://assets/weapons/";
	/// <summary>Eine Waffenoptik: Datei, Stellungsart, Mündung und Schussrichtung im Waffenraum (Maßstab 1).</summary>
	public sealed record Entry(string Key, string File, string Kind, Vector3 Muzzle, Vector3 Dir);

	/// <summary>Welteinheiten je Modelleinheit, mit denen die Oberflächen-Textur der Waffen skaliert wird (Waffen sind klein, alle Maßstäbe ≈ 0,1–1).</summary>
	const float DetailScale = 0.8f;

	static Dictionary<string, Entry>? _entries;
	static readonly Dictionary<string, string> _modules = new();
	static readonly Dictionary<string, string> _fallback = new();
	static readonly Dictionary<string, string> _gun = new();
	static string _empty = "cap";
	static readonly Dictionary<string, PackedScene?> _scenes = new();

	static void Load()
	{
		if (_entries is not null) return;
		_entries = new();
		try
		{
			if (!FileAccess.FileExists(Dir + "weapons.json")) return;
			using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(Dir + "weapons.json"));
			var root = doc.RootElement;
			if (root.TryGetProperty("weapons", out var ws))
				foreach (var w in ws.EnumerateObject())
				{
					var v = w.Value;
					_entries[w.Name] = new Entry(w.Name, v.GetProperty("file").GetString() ?? w.Name + ".glb", v.GetProperty("kind").GetString() ?? "turret", Vec(v, "muzzle"), Vec(v, "dir"));
				}
			Map(root, "modules", _modules);
			Map(root, "fallback", _fallback);
			Map(root, "gunVariants", _gun);
			if (root.TryGetProperty("empty", out var em) && em.GetString() is { Length: > 0 } e) _empty = e;
		}
		catch (Exception ex) { GD.PushWarning($"weapons.json nicht lesbar: {ex.Message}"); }
	}

	static void Map(JsonElement root, string field, Dictionary<string, string> into)
	{
		if (root.TryGetProperty(field, out var m) && m.ValueKind == JsonValueKind.Object)
			foreach (var p in m.EnumerateObject()) if (p.Value.GetString() is { } s) into[p.Name] = s;
	}

	static Vector3 Vec(JsonElement v, string name)
	{
		var a = v.GetProperty(name);
		return new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
	}

	/// <summary>Daten einer Optik (null = unbekannt).</summary>
	public static Entry? Info(string key) { Load(); return _entries!.GetValueOrDefault(key); }

	/// <summary>Alle Optikschlüssel (Selbsttest).</summary>
	public static IEnumerable<string> Keys { get { Load(); return _entries!.Keys; } }

	/// <summary>Zuordnung Modul → Optik laut <c>weapons.json</c> (Selbsttest/Tests).</summary>
	public static IReadOnlyDictionary<string, string> ModuleMap { get { Load(); return _modules; } }

	/// <summary>Optik für ein Modul laut <c>weapons.json</c> (ohne Stellungsart); null = nicht zugeordnet.</summary>
	public static string? ForModule(string module) { Load(); return _modules.GetValueOrDefault(module); }

	/// <summary>
	/// Mehrzweck-Sockel: Optikschlüssel für das Modul <paramref name="module"/> an einer Stellung der Rumpfart <paramref name="hpKind"/> (turret/pd/gun/missile) —
	/// die Optik folgt der Art des MODULS (Laser → Turm, Werfer → Schachtfeld, PD → Kuppel), nicht der Rumpfart. Auf starren Stellungen (gun) wird für Turmwaffen die
	/// schlanke Rohrfassung (<c>gunVariants</c>) gewählt. Leerer Slot: Abdeckung (auf starren Stellungen nichts). Unbekanntes Modul: Ersatzoptik der Rumpfart
	/// (PD-Stellung ohne Ersatz: Abdeckung). null = keine Waffe zeigen.
	/// </summary>
	public static string? Resolve(string? module, string hpKind)
	{
		Load();
		string? cap = hpKind != "gun" && _entries!.ContainsKey(_empty) ? _empty : null;
		if (module is null) return cap;
		string? key = _modules.GetValueOrDefault(module) ?? _fallback.GetValueOrDefault(hpKind);
		if (key is null || !_entries!.TryGetValue(key, out var e)) return cap;
		if (hpKind == "gun" && e.Kind == "turret" && _gun.TryGetValue(key, out var gv) && _entries.ContainsKey(gv)) key = gv;
		return key;
	}

	/// <summary>Neue Instanz einer Optik (geteilte Szene, Oberflächen-Details, keine Schatten); null ohne Datei.</summary>
	public static Node3D? Instantiate(string key)
	{
		Load();
		if (!_entries!.TryGetValue(key, out var e)) return null;
		if (!_scenes.TryGetValue(key, out var ps))
		{
			string path = Dir + e.File;
			ps = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
			_scenes[key] = ps;
		}
		if (ps is null) return null;
		var n = ps.Instantiate<Node3D>();
		n.Name = "Weapon_" + key;
		SurfaceDetail.Apply(n, DetailScale, SurfaceDetail.ShipTile, false);
		NoShadow(n);
		return n;
	}

	static void NoShadow(Node n)
	{
		if (n is GeometryInstance3D g) g.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		foreach (var c in n.GetChildren()) NoShadow(c);
	}
}
