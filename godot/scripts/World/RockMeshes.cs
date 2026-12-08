using System;
using System.Collections.Generic;
using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// Grafik (docs/GRAFIK.md, „realistischere Asteroiden“): unregelmäßige Felsformen statt Kugeln. Wenige geteilte Netzvarianten (<see cref="Variants"/>), je
/// Variante ein Icosaeder (2 Unterteilungen, 320 Dreiecke) mit deterministischer Verformung — Beulen, Krater mit Rand, abgeflachte Höhe. Wichtig: in der
/// Spielebene (Äquatorband, |y| klein) liegt die Oberfläche eng am Einheitsradius und die waagerechte Ausdehnung bleibt ≤ <see cref="MaxHorizontal"/>, damit der
/// sichtbare Fels dem Kollisionskreis (<c>Obstacle.Radius</c>) entspricht — Bohrer, Anker und Seile rechnen auf diesem Radius. Die Unregelmäßigkeit sitzt oben
/// und unten (Kamera schaut schräg von oben). Felsen drehen deshalb nur um die Hochachse. Vertexfarbe = Verdunklung in Kratern und Flecken (Albedo × Farbe).
/// Geteilte Materialien je Erzklasse und Größenstufe (<see cref="MaterialFor"/>) mit Rauschtextur und Normalmap (triplanar, ohne UV).
/// </summary>
public static class RockMeshes
{
	public const int Variants = 8;
	/// <summary>Höchste waagerechte Ausdehnung (Anteil des Radius) eines Vertex — Silhouette von oben ≈ Kollisionskreis.</summary>
	public const float MaxHorizontal = 1.035f;
	/// <summary>Kleinster Radius im Äquatorband (|y| &lt; 0,15).</summary>
	public const float MinEquator = 0.965f;

	static readonly ArrayMesh?[] _meshes = new ArrayMesh?[Variants * 2];
	/// <summary>Ab diesem Radius (Welteinheiten) das feinere Netz (3 Unterteilungen, 1280 Dreiecke) — Felsen ab Schiffsgröße; Splitter und Kiesel bleiben bei 320.</summary>
	public const float FineRadius = 3f;
	static readonly Dictionary<(string, int), StandardMaterial3D> _mats = new();
	static NoiseTexture2D? _albedo, _normal;

	/// <summary>Netzvariante eines Felsens (fest je Asteroiden-Id).</summary>
	public static ArrayMesh For(int asteroidId, float radius = 0f) => Mesh((int)((uint)(asteroidId * 2654435761u) % Variants), radius >= FineRadius);

	public static ArrayMesh Mesh(int variant, bool fine = false)
	{
		variant = Math.Clamp(variant, 0, Variants - 1);
		return _meshes[variant + (fine ? Variants : 0)] ??= Build(variant, fine ? 3 : 2);
	}

	/// <summary>Prüfwert: größte waagerechte Ausdehnung und kleinster Äquatorradius einer Variante (Selbsttest).</summary>
	public static (float MaxH, float MinEq) Extent(int variant, bool fine = false)
	{
		var arr = Mesh(variant, fine).SurfaceGetArrays(0);
		var v = arr[(int)Godot.Mesh.ArrayType.Vertex].AsVector3Array();
		float maxH = 0f, minEq = 9f;
		foreach (var p in v)
		{
			float h = new Vector2(p.X, p.Z).Length();
			maxH = Mathf.Max(maxH, h);
			if (Mathf.Abs(p.Y) < 0.15f) minEq = Mathf.Min(minEq, p.Length());
		}
		return (maxH, minEq);
	}

	sealed class Rng
	{
		ulong _s;
		public Rng(ulong seed) => _s = seed * 6364136223846793005UL + 1442695040888963407UL;
		public float Next() { _s = _s * 6364136223846793005UL + 1442695040888963407UL; return (float)((_s >> 40) / (double)(1UL << 24)); }
		public float Range(float a, float b) => a + (b - a) * Next();
		public Vector3 Dir() { float z = Range(-1f, 1f), t = Range(0f, Mathf.Tau), r = Mathf.Sqrt(1f - z * z); return new Vector3(r * Mathf.Cos(t), z, r * Mathf.Sin(t)); }
	}

	static ArrayMesh Build(int variant, int subdiv)
	{
		var rng = new Rng((ulong)(variant + 1) * 0x9E3779B97F4A7C15UL);
		// Beulen und Krater je Variante
		int bumps = 12, craters = 4 + variant % 3;
		var bd = new Vector3[bumps]; var ba = new float[bumps]; var bw = new float[bumps];
		for (int i = 0; i < bumps; i++) { bd[i] = rng.Dir(); ba[i] = rng.Range(-0.22f, 0.3f); bw[i] = rng.Range(0.08f, 0.45f); }
		var cd = new Vector3[craters]; var cr = new float[craters]; var cdep = new float[craters];
		for (int i = 0; i < craters; i++)
		{
			var d = rng.Dir(); if (d.Y < 0.15f && i < craters - 1) d.Y = Mathf.Abs(d.Y) + 0.3f;   // die meisten Krater oben (sichtbar)
			cd[i] = d.Normalized(); cr[i] = rng.Range(0.2f, 0.45f); cdep[i] = rng.Range(0.09f, 0.17f);
		}
		float squash = rng.Range(0.62f, 0.9f);
		float tint = rng.Range(-0.08f, 0.08f);

		var (verts, tris) = Icosphere(subdiv);
		var pos = new Vector3[verts.Count];
		var col = new Color[verts.Count];
		for (int i = 0; i < verts.Count; i++)
		{
			var n = verts[i];
			float r = 0f, ao = 0f;
			for (int b = 0; b < bumps; b++) r += ba[b] * Mathf.Exp(-(1f - n.Dot(bd[b])) / (bw[b] * 0.5f));
			for (int c = 0; c < craters; c++)
			{
				float ang = Mathf.Acos(Mathf.Clamp(n.Dot(cd[c]), -1f, 1f));
				float t = ang / cr[c];
				if (t < 1f) { r -= cdep[c] * (1f - t * t); ao += 0.6f * (1f - t * t); }
				else if (t < 1.35f) { r += cdep[c] * 0.55f * (1f - (t - 1f) / 0.35f); ao -= 0.12f * (1f - (t - 1f) / 0.35f); }   // Kraterrand (heller)
			}
			// feines Rauschen (Kanten)
			r += 0.04f * Mathf.Sin(n.X * 11.3f + variant) * Mathf.Sin(n.Y * 9.7f + 2f * variant) * Mathf.Sin(n.Z * 12.1f)
				+ 0.025f * Mathf.Sin(n.X * 23.1f - variant) * Mathf.Sin(n.Z * 19.7f + variant);
			// Äquatorband (Spielebene) nahe am Kollisionsradius, Unregelmäßigkeit wächst zu den Polen
			float lat = Mathf.SmoothStep(0.05f, 0.6f, Mathf.Abs(n.Y));
			r = 1f + r * (0.15f + 0.85f * lat);
			var p = n * r;
			p.Y *= squash;
			if (Mathf.Abs(p.Y) < 0.16f && p.Length() < MinEquator) p = p.Normalized() * MinEquator;   // Äquatorband (nach dem Abflachen gemessen)
			float h = new Vector2(p.X, p.Z).Length();
			if (h > MaxHorizontal) { p.X *= MaxHorizontal / h; p.Z *= MaxHorizontal / h; }
			pos[i] = p;
			float spot = 0.12f * Mathf.Sin(n.X * 5.1f + 1.7f * variant) * Mathf.Cos(n.Z * 4.3f - variant) * Mathf.Sin(n.Y * 3.3f + variant);
			float under = 0.18f * Mathf.Clamp(-n.Y, 0f, 1f);   // Unterseite dunkler (Hohlkehlen, weniger Streulicht)
			float g = Mathf.Clamp(1f - ao + spot + tint - under, 0.25f, 1.12f);
			col[i] = new Color(g, g, g);
		}
		// glatte Normalen aus den Flächen
		var nrm = new Vector3[verts.Count];
		for (int t = 0; t < tris.Count; t += 3)
		{
			var fnorm = (pos[tris[t + 1]] - pos[tris[t]]).Cross(pos[tris[t + 2]] - pos[tris[t]]);   // Icosaeder-Liste: gegen den Uhrzeigersinn von außen
			nrm[tris[t]] += fnorm; nrm[tris[t + 1]] += fnorm; nrm[tris[t + 2]] += fnorm;
		}
		for (int i = 0; i < nrm.Length; i++) { nrm[i] = nrm[i].Normalized(); if (nrm[i].Dot(pos[i]) < 0f) nrm[i] = -nrm[i]; }
		// Godot: Vorderseite im Uhrzeigersinn → Dreiecke umdrehen
		var idx = new int[tris.Count];
		for (int t = 0; t < tris.Count; t += 3) { idx[t] = tris[t]; idx[t + 1] = tris[t + 2]; idx[t + 2] = tris[t + 1]; }
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Godot.Mesh.ArrayType.Max);
		arrays[(int)Godot.Mesh.ArrayType.Vertex] = pos;
		arrays[(int)Godot.Mesh.ArrayType.Normal] = nrm;
		arrays[(int)Godot.Mesh.ArrayType.Color] = col;
		arrays[(int)Godot.Mesh.ArrayType.Index] = idx;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
		return mesh;
	}

	static (List<Vector3> Verts, List<int> Tris) Icosphere(int subdiv)
	{
		float t = (1f + Mathf.Sqrt(5f)) / 2f;
		var v = new List<Vector3>
		{
			new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
			new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
		};
		for (int i = 0; i < v.Count; i++) v[i] = v[i].Normalized();
		var f = new List<int> { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
			3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
		for (int s = 0; s < subdiv; s++)
		{
			var mid = new Dictionary<long, int>();
			int Mid(int a, int b)
			{
				long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
				if (mid.TryGetValue(key, out int m)) return m;
				v.Add(((v[a] + v[b]) * 0.5f).Normalized());
				return mid[key] = v.Count - 1;
			}
			var nf = new List<int>(f.Count * 4);
			for (int i = 0; i < f.Count; i += 3)
			{
				int a = f[i], b = f[i + 1], c = f[i + 2];
				int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
				nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
			}
			f = nf;
		}
		return (v, f);
	}

	/// <summary>Felsklasse aus dem Schlüssel der Asteroidenklasse (Metall, Eis, Silikat, selten, sonst/unbeladen = „plain“).</summary>
	public static string KindOf(string classKey, bool minable)
	{
		if (!minable) return "plain";
		var k = classKey.ToLowerInvariant();
		if (k.Contains("ice") || k.Contains("water")) return "ice";
		if (k.Contains("rare") || k.Contains("platin") || k.Contains("titan")) return "rare";
		if (k.Contains("silic")) return "silicate";
		if (k.Contains("metal") || k.Contains("iron") || k.Contains("copper") || k.Contains("legacy")) return "metal";
		return "silicate";
	}

	/// <summary>Grundfarbe einer Felsklasse; die Klassenfarbe der Daten färbt leicht ein (Erz erkennbar, Fels bleibt Fels).</summary>
	public static Color BaseColor(string kind, Color classColor)
	{
		var rock = kind switch
		{
			"ice" => new Color(0.72f, 0.80f, 0.86f),
			"metal" => new Color(0.33f, 0.31f, 0.30f),
			"rare" => new Color(0.27f, 0.26f, 0.30f),
			"silicate" => new Color(0.42f, 0.42f, 0.42f),
			_ => new Color(0.30f, 0.29f, 0.28f),
		};
		return kind == "plain" ? rock : rock.Lerp(classColor, kind == "ice" ? 0.25f : kind == "metal" ? 0.2f : 0.15f);
	}

	/// <summary>Geteiltes Material je Klasse und Größenstufe (Texturmaßstab: kleine Felsen feinere Körnung relativ zum Radius).</summary>
	public static StandardMaterial3D MaterialFor(string kind, Color classColor, float radius)
	{
		int bucket = radius < 4f ? 0 : radius < 10f ? 1 : 2;
		var key = (kind + ":" + classColor.ToHtml(false), bucket);
		if (_mats.TryGetValue(key, out var m)) return m;
		_albedo ??= new NoiseTexture2D
		{
			Width = 256, Height = 256, Seamless = true, GenerateMipmaps = true,
			Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 0.035f, FractalOctaves = 3, CellularReturnType = FastNoiseLite.CellularReturnTypeEnum.Distance2Add },
			ColorRamp = new Gradient { Colors = new[] { new Color(0.42f, 0.42f, 0.42f), new Color(0.8f, 0.8f, 0.8f), new Color(1.15f, 1.15f, 1.15f) }, Offsets = new[] { 0f, 0.45f, 1f } },
		};
		_normal ??= new NoiseTexture2D
		{
			Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 16f, GenerateMipmaps = true,
			Noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.045f, FractalOctaves = 5 },
		};
		float uv = bucket switch { 0 => 1.6f, 1 => 3.2f, _ => 6f };
		m = new StandardMaterial3D
		{
			AlbedoColor = BaseColor(kind, classColor),
			VertexColorUseAsAlbedo = true,
			AlbedoTexture = _albedo,
			NormalEnabled = true, NormalTexture = _normal, NormalScale = 1.6f,
			Uv1Triplanar = true, Uv1Scale = Vector3.One * uv, Uv1TriplanarSharpness = 2f,
			Roughness = kind == "ice" ? 0.38f : 0.95f,
			Metallic = kind == "metal" ? 0.3f : kind == "rare" ? 0.15f : 0f,
			MetallicSpecular = kind == "ice" ? 0.7f : 0.25f,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
		};
		// kein Eigenleuchten: schon 0,06 der Erzfarbe färbte den ganzen Fels (Emission addiert sich ungedämpft zum beleuchteten Grau) — das Erz zeigt
		// nur die leichte Grundtönung (BaseColor) und die Klasse (Eis hell und glatt, Metall rostig, selten dunkel)
		_mats[key] = m;
		return m;
	}
}
