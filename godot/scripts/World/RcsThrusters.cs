using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// Steuerdüsen (docs/SCHIFFE.md „Wenden und Steuerdüsen“): kleine Gaswölkchen aus den Düsenblöcken an Bug und Heck, wenn ein Schiff dreht
/// (Bug links + Heck rechts für eine Rechtskurve) und aus den nach vorn gerichteten Düsen am Bug beim Bremsen. Nur Anzeige, kein Einfluss auf die
/// Simulation. Billig für Handys: alle Wölkchen der ganzen Szene leben in EINEM MultiMesh (ein Zeichenaufruf, ein geteiltes Material, feste Pool-Größe).
/// </summary>
public sealed partial class RcsPuffs : Node3D
{
	public const int Capacity = 384;
	struct Puff { public Vector3 Pos, Vel; public float Age, Life, Size; public Color Col; }
	readonly Puff[] _p = new Puff[Capacity];
	int _n;
	MultiMeshInstance3D _mmi = null!;
	MultiMesh _mm = null!;
	static RcsPuffs? _inst;

	/// <summary>Selbsttest: lebende Wölkchen.</summary>
	public static int Alive => _inst is { } i && IsInstanceValid(i) ? i._n : 0;
	/// <summary>Selbsttest: seit dem Start ausgestoßene Wölkchen insgesamt.</summary>
	public static int Emitted { get; private set; }

	public static RcsPuffs? Ensure(Node ctx)
	{
		if (_inst is { } i && IsInstanceValid(i)) return i;
		var root = ctx.GetTree()?.Root;
		if (root is null) return null;
		_inst = new RcsPuffs { Name = "RcsPuffs" };
		root.AddChild(_inst);
		return _inst;
	}

	public override void _Ready()
	{
		_mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, InstanceCount = Capacity,
			Mesh = new QuadMesh { Size = Vector2.One },
		};
		var mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add, VertexColorUseAsAlbedo = true, BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
			BillboardKeepScale = true, AlbedoColor = Colors.White, CullMode = BaseMaterial3D.CullModeEnum.Disabled, NoDepthTest = false,
			AlbedoTexture = SoftDot(),
		};
		_mmi = new MultiMeshInstance3D { Multimesh = _mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 4000f };
		AddChild(_mmi);
		_mm.VisibleInstanceCount = 0;
	}

	static ImageTexture SoftDot()
	{
		const int n = 32;
		var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
		for (int y = 0; y < n; y++)
			for (int x = 0; x < n; x++)
			{
				float d = new Vector2(x - (n - 1) / 2f, y - (n - 1) / 2f).Length() / (n / 2f);
				float a = Mathf.Clamp(1f - d, 0f, 1f); a *= a;
				img.SetPixel(x, y, new Color(1, 1, 1, a));
			}
		return ImageTexture.CreateFromImage(img);
	}

	public void Emit(Vector3 pos, Vector3 vel, float size, float life = 0.4f, Color? col = null)
	{
		if (_n >= Capacity) return;
		_p[_n++] = new Puff { Pos = pos, Vel = vel, Age = 0f, Life = life, Size = size, Col = col ?? new Color(0.75f, 0.88f, 1f) };
		Emitted++;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		for (int i = 0; i < _n; i++)
		{
			ref var p = ref _p[i];
			p.Age += dt; p.Pos += p.Vel * dt; p.Vel *= MathF.Exp(-3f * dt);
			if (p.Age >= p.Life) { _p[i] = _p[--_n]; i--; }
		}
		for (int i = 0; i < _n; i++)
		{
			ref var p = ref _p[i];
			float t = p.Age / p.Life, s = p.Size * (0.6f + 0.9f * t);
			_mm.SetInstanceTransform(i, new Transform3D(Basis.FromScale(new Vector3(s, s, s)), p.Pos));
			float a = (1f - t) * 0.9f;
			_mm.SetInstanceColor(i, new Color(p.Col.R, p.Col.G, p.Col.B, a));
		}
		_mm.VisibleInstanceCount = _n;
	}
}

/// <summary>Ein Düsenpunkt im Modellraum (Bug −Z, oben +Y, Halblänge 1) mit Ausstoßrichtung; <see cref="Kind"/> = bow | stern | front.</summary>
public sealed record RcsEmitter(Vector3 Pos, Vector3 Dir, string Kind);

/// <summary>Düsen eines Schiffsmodells (aus ships.json <c>rcs</c>) und die Regel, wann welche feuern. Je Schiffsinstanz ein Objekt mit Zählern für den Selbsttest.</summary>
public sealed class RcsSet
{
	static Dictionary<string, List<RcsEmitter>>? _byModel;
	/// <summary>Drehrate (rad/s) ab der die Seitendüsen feuern; Bremsanteil (0..1) ab dem die Frontdüsen feuern.</summary>
	public const float TurnThreshold = 0.06f, BrakeThreshold = 0.15f;
	/// <summary>Pause zwischen zwei Wölkchen einer Düse in Sekunden.</summary>
	public const float Interval = 0.07f;

	readonly List<RcsEmitter> _em;
	readonly float[] _clock;
	/// <summary>Selbsttest: Wölkchen seit dem Anlegen, getrennt nach Seiten- und Frontdüsen (und welche Seite: Links-/Rechtsdrehung).</summary>
	public int TurnPuffs, FrontPuffs, BowLeftPuffs, BowRightPuffs, SternLeftPuffs, SternRightPuffs;
	public int Count => _em.Count;

	RcsSet(List<RcsEmitter> em) { _em = em; _clock = new float[em.Count]; }

	public static RcsSet? For(string modelKey)
	{
		_byModel ??= Load();
		return _byModel.TryGetValue(modelKey, out var l) && l.Count > 0 ? new RcsSet(l) : null;
	}

	static Dictionary<string, List<RcsEmitter>> Load()
	{
		var res = new Dictionary<string, List<RcsEmitter>>();
		try
		{
			if (!FileAccess.FileExists(ShipModels.InfoPath)) return res;
			using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(ShipModels.InfoPath));
			if (!doc.RootElement.TryGetProperty("models", out var models)) return res;
			foreach (var m in models.EnumerateObject())
			{
				if (!m.Value.TryGetProperty("rcs", out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
				var l = new List<RcsEmitter>();
				foreach (var e in arr.EnumerateArray())
				{
					var p = e.GetProperty("pos"); var d = e.GetProperty("dir");
					l.Add(new RcsEmitter(new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()), new Vector3(d[0].GetSingle(), d[1].GetSingle(), d[2].GetSingle()), e.GetProperty("kind").GetString() ?? ""));
				}
				res[m.Name] = l;
			}
		}
		catch (Exception ex) { GD.PushWarning($"ships.json rcs nicht lesbar: {ex.Message}"); }
		return res;
	}

	/// <summary>Pure Regel (Selbsttest/Tests): feuert die Düse bei dieser Drehrate (+ = Linkskurve, Godot gegen den Uhrzeigersinn) und diesem Bremsanteil?</summary>
	public static bool Fires(RcsEmitter e, float yawRate, float brake)
	{
		if (e.Kind == "front") return brake > BrakeThreshold;
		if (MathF.Abs(yawRate) < TurnThreshold) return false;
		// Linkskurve (Nase nach −X): Bug-Düse rechts (+X, Ausstoß +X) und Heck-Düse links. Rechtskurve umgekehrt.
		bool left = yawRate > 0f;
		bool bow = e.Kind == "bow", rightSide = e.Pos.X > 0f;
		return bow ? rightSide == left : rightSide != left;
	}

	/// <param name="root">Skalierte Modellwurzel (Bug −Z); die Düsenpositionen werden mit ihrer Weltlage umgerechnet.</param>
	/// <param name="yawRate">Drehrate in rad/s, + = Linkskurve (Godot: Heading wächst).</param>
	/// <param name="brake">0..1 Stärke des Bremsens (Rückwärtsschub / Verzögerung).</param>
	/// <param name="scale">Größe der Wölkchen (Weltmaßstab des Schiffs).</param>
	public void Update(Node3D root, float yawRate, float brake, float delta, float scale)
	{
		if (!root.IsInsideTree() || !root.Visible) return;
		var puffs = RcsPuffs.Ensure(root);
		if (puffs is null) return;
		var xf = root.GlobalTransform;
		for (int i = 0; i < _em.Count; i++)
		{
			var e = _em[i];
			if (!Fires(e, yawRate, brake)) { _clock[i] = 0f; continue; }
			_clock[i] -= delta;
			if (_clock[i] > 0f) continue;
			_clock[i] = Interval;
			var wp = xf * e.Pos;
			var wd = (xf.Basis * e.Dir).Normalized();
			puffs.Emit(wp, wd * 7f, 0.22f * scale, 0.38f);
			if (e.Kind == "front") FrontPuffs++;
			else
			{
				TurnPuffs++;
				bool bow = e.Kind == "bow", right = e.Pos.X > 0f;
				if (bow) { if (right) BowRightPuffs++; else BowLeftPuffs++; } else { if (right) SternRightPuffs++; else SternLeftPuffs++; }
			}
		}
	}
}

/// <summary>Anbindung an <see cref="ShipVisual"/> ohne dessen Klasse zu erweitern: ein <see cref="RcsSet"/> je Modellinstanz.</summary>
public static class ShipVisualRcs
{
	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ShipVisual, RcsSet?> _sets = new();

	public static RcsSet? Rcs(this ShipVisual v)
	{
		if (!_sets.TryGetValue(v, out var s)) { s = RcsSet.For(v.Info.Key); _sets.Add(v, s); }
		return s;
	}

	/// <summary>Düsen eines Schiffs je Bild bedienen (Spieler oder NPC-Marker).</summary>
	public static void UpdateRcs(this ShipVisual v, float yawRate, float brake, float delta)
	{
		if (v.Rcs() is { } s) s.Update(v.Root, yawRate, brake, delta, MathF.Max(0.6f, v.Info.Scale));
	}
}

/// <summary>Antriebsschweif aus JEDER Triebwerksdüse des Modells (ships.json <c>engines</c>: Mittelpunkt und Radius der Schubflächen), Stärke nach Schubanteil.</summary>
public static class EnginePlumes
{
	static Dictionary<string, List<(Vector3 Pos, float R)>>? _by;
	static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ShipVisual, float[]> _clock = new();
	/// <summary>Selbsttest: Zahl der Schweifwölkchen seit dem Start.</summary>
	public static int Emitted { get; private set; }

	public static IReadOnlyList<(Vector3 Pos, float R)> Nozzles(string modelKey)
	{
		_by ??= Load();
		return _by.TryGetValue(modelKey, out var l) ? l : System.Array.Empty<(Vector3, float)>();
	}

	static Dictionary<string, List<(Vector3, float)>> Load()
	{
		var res = new Dictionary<string, List<(Vector3, float)>>();
		try
		{
			if (!FileAccess.FileExists(ShipModels.InfoPath)) return res;
			using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(ShipModels.InfoPath));
			if (!doc.RootElement.TryGetProperty("models", out var models)) return res;
			foreach (var m in models.EnumerateObject())
			{
				if (!m.Value.TryGetProperty("engines", out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
				var l = new List<(Vector3, float)>();
				foreach (var e in arr.EnumerateArray())
				{
					var p = e.GetProperty("pos");
					l.Add((new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()), e.GetProperty("r").GetSingle()));
				}
				res[m.Name] = l;
			}
		}
		catch (Exception ex) { GD.PushWarning($"ships.json engines nicht lesbar: {ex.Message}"); }
		return res;
	}

	/// <summary>Schweif je Düse: Rate und Größe wachsen mit <paramref name="share"/> (0..1). Rückgabe = Zahl der Düsen, aus denen es kam (Selbsttest).</summary>
	public static int Emit(ShipVisual v, float share, float delta)
	{
		var nozzles = Nozzles(v.Info.Key);
		if (nozzles.Count == 0 || share < 0.05f || !v.Root.IsInsideTree() || !v.Root.Visible) return 0;
		var puffs = RcsPuffs.Ensure(v.Root);
		if (puffs is null) return 0;
		if (!_clock.TryGetValue(v, out var clk) || clk.Length != nozzles.Count) { clk = new float[nozzles.Count]; _clock.AddOrUpdate(v, clk); }
		var xf = v.Root.GlobalTransform;
		int fired = 0;
		for (int i = 0; i < nozzles.Count; i++)
		{
			clk[i] -= delta;
			if (clk[i] > 0f) continue;
			clk[i] = 0.05f / MathF.Max(0.3f, share);
			var (pos, r) = nozzles[i];
			var back = (xf.Basis * Vector3.Back).Normalized();
			float size = MathF.Max(0.3f, r * xf.Basis.Scale.X * 1.6f) * (0.5f + share);
			puffs.Emit(xf * pos + back * 0.3f, back * (6f + 8f * share), size, 0.45f, new Color(1f, 0.55f + 0.2f * share, 0.2f));
			Emitted++; fired++;
		}
		return fired;
	}
}
