using System.Collections.Generic;
using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// Kamera/Hitbox-Runde (Handy-Test A15: „Hitboxen passen nicht zur Skalierung, sie sind zu groß“): Draufsicht-Umriss eines Modells in der Spielebene (XZ) —
/// Radiusprofil in <see cref="Bins"/> Winkelstücken (größter Abstand eines belegten Rasterpunkts je Richtung), Flächenanteil am umschriebenen Kreis und
/// gleichflächiger Radius. Einheiten = Modellmaße (Stationen: Ebenenradius 1; Schiffe: halbe Länge 1). Einmal je Modell aus den Dreiecken gerastert und
/// gemerkt (reine Ansicht, keine Simulation).
/// </summary>
public sealed class Silhouette
{
	public const int Bins = 72;
	const int Grid = 160;
	/// <summary>Größter Abstand je Winkelstück (Winkel atan2(z, x) im Modellraum), bereits über ± ein Nachbarstück gemaxt (glatter Rand).</summary>
	public readonly float[] Radius = new float[Bins];
	/// <summary>Größter Abstand überhaupt (umschriebener Kreis).</summary>
	public float MaxRadius { get; private set; }
	/// <summary>Belegte Fläche ÷ Fläche des umschriebenen Kreises.</summary>
	public float AreaShare { get; private set; }
	/// <summary>Radius des flächengleichen Kreises.</summary>
	public float EquivRadius { get; private set; }
	/// <summary>Mittlerer Profilradius über alle Richtungen.</summary>
	public float MeanRadius { get; private set; }
	/// <summary>Halbe Breite quer zur Längsachse (Schiffe: Bug −Z), größter |x|.</summary>
	public float HalfWidth { get; private set; }

	static readonly Dictionary<string, Silhouette?> _cache = new();

	public static Silhouette? ForStation(string typeKey) => Of("res://assets/stations/" + typeKey + ".glb");
	public static Silhouette? ForShip(string modelKey) => Of("res://assets/ships/" + modelKey + ".glb");

	static readonly Dictionary<string, float> _hit = new();
	/// <summary>
	/// Kollisionsradius eines Schiffsmodells: Radius des flächengleichen Kreises seines Draufsicht-Umrisses in Weltmaßen (Modellmaßstab
	/// <see cref="ShipModels.ScaleOf"/>), mindestens 1 m; ohne Modell <see cref="SpaceSim.Core.Simulation.Collision.ShipRadius"/>.
	/// </summary>
	public static float ShipHitRadius(string modelKey)
	{
		if (_hit.TryGetValue(modelKey, out var r)) return r;
		string key = ShipModels.ShownKey(modelKey);
		r = ForShip(key) is { EquivRadius: > 0f } s ? Mathf.Max(1f, s.EquivRadius * ShipModels.ScaleOf(key)) : SpaceSim.Core.Simulation.Collision.ShipRadius;
		_hit[modelKey] = r;
		return r;
	}
	/// <summary>Nach einem Regelwechsel (Größenfaktoren der Klassen) neu berechnen.</summary>
	public static void ClearShipCache() => _hit.Clear();

	static Silhouette? Of(string path)
	{
		if (_cache.TryGetValue(path, out var s)) return s;
		Silhouette? r = null;
		if (ResourceLoader.Exists(path) && ResourceLoader.Load<PackedScene>(path) is { } scene)
		{
			var node = scene.Instantiate<Node3D>();
			r = Compute(node);
			node.Free();
		}
		_cache[path] = r;
		return r;
	}

	/// <summary>Profilradius in Weltrichtung <paramref name="worldAngle"/> (atan2(z, x)) bei Modelldrehung <paramref name="yawRad"/> um die Hochachse.</summary>
	public float RadiusAt(float worldAngle, float yawRad = 0f)
	{
		// Godot: Drehung um +Y um yaw bildet Modell-(x, z) auf Welt (x cos + z sin, −x sin + z cos) ab — Weltwinkel θ entspricht Modellwinkel θ + yaw
		float a = worldAngle + yawRad;
		float t = a / Mathf.Tau * Bins;
		int i = Mathf.PosMod(Mathf.FloorToInt(t), Bins);
		int j = (i + 1) % Bins;
		float f = t - Mathf.Floor(t);
		return Mathf.Lerp(Radius[i], Radius[j], f);
	}

	static Silhouette Compute(Node3D root)
	{
		var tris = new List<Vector2>();
		void Walk(Node n, Transform3D xf)
		{
			foreach (var c in n.GetChildren())
			{
				if (c is not Node3D c3) continue;
				var t = xf * c3.Transform;
				if (c3 is MeshInstance3D mi && mi.Mesh is not null)
					foreach (var v in mi.Mesh.GetFaces()) { var w = t * v; tris.Add(new Vector2(w.X, w.Z)); }
				Walk(c3, t);
			}
		}
		Walk(root, Transform3D.Identity);
		var s = new Silhouette();
		float ext = 0f;
		foreach (var p in tris) ext = Mathf.Max(ext, p.Length());
		if (ext <= 1e-5f) return s;
		float lo = -ext * 1.02f, size = ext * 2.04f, cell = size / Grid;
		var filled = new bool[Grid * Grid];
		for (int k = 0; k + 2 < tris.Count; k += 3)
		{
			Vector2 a = tris[k], b = tris[k + 1], c = tris[k + 2];
			int x0 = Mathf.Clamp((int)((Mathf.Min(a.X, Mathf.Min(b.X, c.X)) - lo) / cell), 0, Grid - 1);
			int x1 = Mathf.Clamp((int)((Mathf.Max(a.X, Mathf.Max(b.X, c.X)) - lo) / cell), 0, Grid - 1);
			int y0 = Mathf.Clamp((int)((Mathf.Min(a.Y, Mathf.Min(b.Y, c.Y)) - lo) / cell), 0, Grid - 1);
			int y1 = Mathf.Clamp((int)((Mathf.Max(a.Y, Mathf.Max(b.Y, c.Y)) - lo) / cell), 0, Grid - 1);
			float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
			bool degenerate = Mathf.Abs(area) < 1e-9f;
			for (int y = y0; y <= y1; y++)
				for (int x = x0; x <= x1; x++)
				{
					if (filled[y * Grid + x]) continue;
					if (degenerate) { filled[y * Grid + x] = true; continue; }   // senkrecht stehende Fläche: ihr Rasterstreifen zählt
					var p = new Vector2(lo + (x + 0.5f) * cell, lo + (y + 0.5f) * cell);
					float w0 = (b.X - p.X) * (c.Y - p.Y) - (c.X - p.X) * (b.Y - p.Y);
					float w1 = (c.X - p.X) * (a.Y - p.Y) - (a.X - p.X) * (c.Y - p.Y);
					float w2 = (a.X - p.X) * (b.Y - p.Y) - (b.X - p.X) * (a.Y - p.Y);
					// halbe Zelle Spielraum, damit schmale (fast senkrechte) Dreiecke ihren Streifen belegen
					float tol = Mathf.Abs(area) * 0.5f * cell / Mathf.Max(1e-6f, (a - b).Length() + (b - c).Length() + (c - a).Length()) * 2f;
					if ((w0 >= -tol && w1 >= -tol && w2 >= -tol) || (w0 <= tol && w1 <= tol && w2 <= tol)) filled[y * Grid + x] = true;
				}
		}
		var raw = new float[Bins];
		int count = 0;
		float hw = 0f;
		for (int y = 0; y < Grid; y++)
			for (int x = 0; x < Grid; x++)
			{
				if (!filled[y * Grid + x]) continue;
				count++;
				var p = new Vector2(lo + (x + 0.5f) * cell, lo + (y + 0.5f) * cell);
				float r = p.Length() + cell * 0.5f;
				int bin = Mathf.PosMod(Mathf.FloorToInt(Mathf.Atan2(p.Y, p.X) / Mathf.Tau * Bins), Bins);
				raw[bin] = Mathf.Max(raw[bin], Mathf.Min(r, ext));
				hw = Mathf.Max(hw, Mathf.Abs(p.X) + cell * 0.5f);
			}
		float sum = 0f;
		for (int i = 0; i < Bins; i++)
		{
			s.Radius[i] = Mathf.Max(raw[i], Mathf.Max(raw[(i + 1) % Bins], raw[(i + Bins - 1) % Bins]));
			sum += s.Radius[i];
		}
		s.MaxRadius = ext;
		float areaW = count * cell * cell;
		s.AreaShare = areaW / (Mathf.Pi * ext * ext);
		s.EquivRadius = Mathf.Sqrt(areaW / Mathf.Pi);
		s.MeanRadius = sum / Bins;
		s.HalfWidth = Mathf.Min(hw, ext);
		return s;
	}
}
