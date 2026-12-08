using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;

namespace SpaceAdventure.World;

/// <summary>
/// Wracks, Frachtbehälter, Raketen und Erzbrocken als echte Modelle (<c>res://assets/debris/</c>, Blender-Export aus <c>tools/blender/build_debris.py</c>) statt
/// schlichter Grundkörper. Wracks sind aus echten Schiffsrümpfen geschnitten (je Größenklasse drei Bruchbilder), die Variante folgt deterministisch aus der Wrack-Id,
/// die Größenklasse aus dem Quellschiff (Name im Wrack) bzw. der Modulzahl. Szenen und Meshes werden geteilt; nur Darstellung, keine Simulation.
/// </summary>
public static class DebrisModels
{
	public const string Dir = "res://assets/debris/";
	static readonly Dictionary<string, PackedScene?> _scenes = new();
	static readonly string[] Sizes = { "s", "m", "l", "xl" };
	/// <summary>Halblänge eines Wracks je Größenklasse (etwas kleiner als das Schiff: Teile fehlen, der Rest treibt auseinander).</summary>
	static readonly float[] WreckHalf = { 2.4f, 3.4f, 5.4f, 8f };
	/// <summary>Halblänge eines Frachtbehälters im Spiel.</summary>
	public const float ContainerHalf = 1.7f;

	static PackedScene? Scene(string name)
	{
		if (_scenes.TryGetValue(name, out var s)) return s;
		string path = Dir + name + ".glb";
		s = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
		_scenes[name] = s;
		return s;
	}

	/// <summary>Gibt es dieses Trümmermodell?</summary>
	public static bool Has(string name) => Scene(name) is not null;

	/// <summary>Zahl der Bruchbilder je Größenklasse (Modelle wreck_&lt;s|m|l|xl&gt;_&lt;n&gt;).</summary>
	public static int Variants(string size)
	{
		int n = 0;
		while (Has($"wreck_{size}_{n}")) n++;
		return n;
	}

	/// <summary>Instanz eines Trümmermodells mit Halblänge <paramref name="half"/>; null ohne Modell.</summary>
	public static Node3D? Create(string name, float half)
	{
		if (Scene(name) is not { } scene) return null;
		var node = scene.Instantiate<Node3D>();
		node.Name = name;
		node.Scale = Vector3.One * half;
		SurfaceDetail.Apply(node, half, SurfaceDetail.ShipTile, false);
		foreach (var mi in Meshes(node)) mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		return node;
	}

	/// <summary>Größenklasse (Index in s/m/l/xl) eines Wracks: aus dem Schiffsmodell, dessen Name im Wracknamen steht, sonst aus der Zahl der Module.</summary>
	public static int SizeIndex(Universe u, Wreck w)
	{
		string? best = null;
		foreach (var m in u.ShipModels.Values)
			if (m.Name.Length > 0 && w.Name.Contains(m.Name) && (best is null || m.Name.Length > best.Length)) best = m.Key;
		if (best is not null && u.ShipModels.TryGetValue(best, out var model) && u.ShipClasses.TryGetValue(model.ClassKey, out var cls))
			return cls.Size switch { SlotSize.S => 0, SlotSize.M => 1, SlotSize.L => 2, _ => 3 };
		int mods = w.Modules.Count;
		return mods <= 4 ? 0 : mods <= 8 ? 1 : mods <= 12 ? 2 : 3;
	}

	/// <summary>Modellname eines Wracks/Behälters (deterministisch aus Id, Größe bzw. Fracht).</summary>
	public static string NameOf(Universe u, Wreck w)
	{
		if (w.Kind == WreckKind.Container)
		{
			bool liquid = w.Cargo.Keys.Any(g => u.Goods.TryGetValue(g, out var good) && good.Form == GoodForm.Liquid);
			if (liquid) return "container_tank";
			return w.CargoUnits > 40f || w.Id % 3 == 2 ? "container_pair" : "container_box";
		}
		int si = SizeIndex(u, w);
		for (; si >= 0; si--)
		{
			int n = Variants(Sizes[si]);
			if (n > 0) return $"wreck_{Sizes[si]}_{(int)((uint)w.Id % (uint)n)}";
		}
		return "wreck_s_0";
	}

	/// <summary>Wrack- oder Behältermodell, deterministisch gedreht (treibt schräg im All); null ohne Modell.</summary>
	public static Node3D? CreateFor(Universe u, Wreck w, out float top)
	{
		string name = NameOf(u, w);
		float half = w.Kind == WreckKind.Container ? ContainerHalf : WreckHalf[Mathf.Clamp(SizeIndex(u, w), 0, 3)];
		top = half * 0.8f;
		var node = Create(name, half);
		if (node is null) return null;
		if (w.Kind == WreckKind.Wreck) DerelictLook.Apply(node, true);   // ausgebrannt: stumpfer, dunkler Rumpf (geteilte dunkle Materialkopien)
		uint h = (uint)w.Id * 2654435761u;
		float r(int s) => ((h >> s) & 255) / 255f;
		node.Rotation = new Vector3((r(0) - 0.5f) * 0.9f, r(8) * Mathf.Tau, (r(16) - 0.5f) * 0.9f);
		return node;
	}

	/// <summary>Die Mesh-Instanzen eines Modells.</summary>
	public static IEnumerable<MeshInstance3D> Meshes(Node n)
	{
		foreach (var c in n.GetChildren())
		{
			if (c is MeshInstance3D mi) yield return mi;
			foreach (var x in Meshes(c)) yield return x;
		}
	}

	static Mesh? _chunk;
	/// <summary>Erzbrocken: unregelmäßiges, kantiges Felsstück (Radius 1) statt Kugel — geteiltes Mesh, Farbe per MaterialOverride.</summary>
	public static Mesh? ChunkMesh()
	{
		if (_chunk is not null) return _chunk;
		if (Scene("ore_chunk") is not { } s) return null;
		var n = s.Instantiate<Node3D>();
		_chunk = Meshes(n).FirstOrDefault()?.Mesh;
		n.Free();
		return _chunk;
	}
}

/// <summary>
/// Herrenlose Schiffe (Pannenschiffe, aufgegebene Schiffe): ihr Schiffsmodell, aber abgedunkelt — Triebwerke und Lichter aus, Anstrich stumpf. Dunkle Kopien der Materialien
/// werden je Quellmaterial geteilt; beim Übernehmen kommen die vorherigen Überschreibungen zurück (wie <see cref="CloakLook"/>).
/// </summary>
public static class DerelictLook
{
	/// <summary>Helligkeit der Albedo eines herrenlosen Schiffs.</summary>
	public const float Dim = 0.42f;
	static readonly Dictionary<Material, Material> Dark = new();
	static readonly Material NoOverride = new StandardMaterial3D();

	public static void Apply(Node root, bool derelict)
	{
		foreach (var mi in DebrisModels.Meshes(root))
		{
			if (mi.Mesh is not { } mesh) continue;
			for (int i = 0; i < mesh.GetSurfaceCount(); i++)
			{
				string key = $"derelict_orig_{i}";
				bool stored = mi.HasMeta(key);
				if (derelict)
				{
					if (stored) continue;
					var over = mi.GetSurfaceOverrideMaterial(i);
					var src = over ?? mesh.SurfaceGetMaterial(i);
					if (src is null) continue;
					mi.SetMeta(key, over ?? NoOverride);
					mi.SetSurfaceOverrideMaterial(i, DarkOf(src));
				}
				else if (stored)
				{
					var orig = mi.GetMeta(key).As<Material>();
					mi.SetSurfaceOverrideMaterial(i, orig == NoOverride ? null : orig);
					mi.RemoveMeta(key);
				}
			}
		}
	}

	/// <summary>Selbsttest: Ist dieses Material eine abgedunkelte Kopie?</summary>
	public static bool IsDark(Material? m) => m is not null && Dark.ContainsValue(m);

	static Material DarkOf(Material src)
	{
		if (Dark.TryGetValue(src, out var d)) return d;
		if (src is BaseMaterial3D b)
		{
			var c = (BaseMaterial3D)b.Duplicate();
			var a = c.AlbedoColor;
			c.AlbedoColor = new Color(a.R * Dim, a.G * Dim, a.B * Dim * 0.95f, a.A);
			c.EmissionEnabled = false;
			c.Roughness = Mathf.Min(1f, c.Roughness + 0.2f);
			d = c;
		}
		else d = src;
		Dark[src] = d;
		return d;
	}
}
