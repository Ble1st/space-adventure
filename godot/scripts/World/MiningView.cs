using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;

namespace SpaceAdventure.World;

/// <summary>
/// Zeichnet Laserblitze, Traktorstrahl, Erzbrocken und die Zielmarkierung. Enthält keine Abbau-Logik: Spielerschüsse kommen aus
/// <see cref="OreChunks"/>, NPC-Schüsse aus den <c>MinerShot</c>-Ereignissen der Simulation. Jeder Schuss erscheint als kurzer Blitz.
/// </summary>
public partial class MiningView : Node3D
{
	const double FlashSeconds = 0.14;
	static readonly Color LaserColor = new(1f, 0.35f, 0.15f);
	static readonly Color TractorColor = new(0.3f, 0.9f, 1f);
	static readonly Color OreColor = new(1f, 0.8f, 0.25f);

	readonly Node3D _laser, _targetRing;
	readonly List<Node3D> _tractorBeams = new();
	/// <summary>Abschleppen: Seil zwischen Schlepper und gezogenem Schiff (Traktorfarbe, bei Spannung/Patt orange).</summary>
	readonly Node3D _towRope, _towRopeStrained;
	readonly List<MeshInstance3D> _chunks = new();
	// Modellrunde: kantiges Felsstück (assets/debris/ore_chunk.glb) statt Kugel; Radius 0.7 wie zuvor
	readonly Mesh _chunkMesh = ChunkOrSphere();
	static Mesh ChunkOrSphere()
	{
		if (DebrisModels.ChunkMesh() is { } m) return m;
		return new SphereMesh { Radius = 0.7f, Height = 1.4f, RadialSegments = 8, Rings = 4 };
	}
	readonly Dictionary<GoodId, Material> _oreMats = new();

	/// <summary>Farbe einer Erzsorte (von der Hauptszene gesetzt, stammt aus den Inhaltsdaten).</summary>
	public Func<GoodId, Color> GoodColor { get; set; } = _ => OreColor;

	Material OreMaterial(GoodId good)
	{
		if (!_oreMats.TryGetValue(good, out var m)) _oreMats[good] = m = Gfx.Mat(GoodColor(good), 2.5f);
		return m;
	}

	double _laserUntil;
	Vector3 _laserTarget;

	sealed class NpcBeam { public Node3D Pivot = null!; public double Until; public Vector3 Target; }
	sealed class FlyingChunk { public MeshInstance3D Node = null!; public Vector3 From, Last; public ShipId Ship; public double Start, Duration; }
	readonly Dictionary<ShipId, NpcBeam> _npcBeams = new();
	readonly List<FlyingChunk> _flying = new();

	public MiningView()
	{
		_laser = MakeBeam(LaserColor, 0.2f, 4f);
		_targetRing = new Node3D { Visible = false };
		Gfx.Mesh(new TorusMesh { InnerRadius = 0.96f, OuterRadius = 1f, Rings = 24, RingSegments = 6 }, Gfx.Mat(new Color(1f, 0.9f, 0.3f), 3f), Vector3.Zero, _targetRing);
		AddChild(_targetRing);
		for (int i = 0; i < 6; i++) _tractorBeams.Add(MakeBeam(TractorColor, 0.08f, 2.5f, alpha: 0.55f));
		_towRope = MakeBeam(TractorColor, 0.16f, 3f, alpha: 0.7f);
		_towRopeStrained = MakeBeam(new Color(1f, 0.6f, 0.2f), 0.2f, 3.5f, alpha: 0.8f);
	}

	/// <summary>Abschleppen: das Seil von <paramref name="a"/> (Schlepper) zu <paramref name="b"/> (gezogen); <paramref name="strained"/> = gespannt/Patt/unterlegen (orange). null = kein Seil.</summary>
	public void SetTow(Vector3? a, Vector3? b, bool strained)
	{
		if (a is not { } pa || b is not { } pb) { _towRope.Visible = false; _towRopeStrained.Visible = false; return; }
		Place(strained ? _towRopeStrained : _towRope, pa, pb);
		(strained ? _towRope : _towRopeStrained).Visible = false;
	}
	public bool TowRopeVisible => _towRope.Visible || _towRopeStrained.Visible;

	Node3D MakeBeam(Color color, float radius, float emissive, float alpha = 1f)
	{
		var pivot = new Node3D { Visible = false };
		var c = color; c.A = alpha;
		var mat = Gfx.Mat(c, emissive);
		if (alpha < 1f) mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		var cyl = Gfx.Mesh(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 1f, RadialSegments = 6 }, mat, Vector3.Zero, pivot);
		cyl.RotationDegrees = new Vector3(90, 0, 0);   // Zylinderachse entlang Z; die Länge kommt aus der Skalierung des Pivots
		AddChild(pivot);
		return pivot;
	}

	static void Place(Node3D beam, Vector3 a, Vector3 b, float thickness = 1f)
	{
		var d = b - a;
		float len = d.Length();
		if (len < 0.05f) { beam.Visible = false; return; }
		beam.Visible = true;
		beam.Position = (a + b) / 2f;
		beam.LookAt(b, Vector3.Up);
		beam.Scale = new Vector3(thickness, thickness, len);
	}

	// ───────── Spieler ─────────

	/// <summary>Ein Schuss des Spielers: kurzer Laserblitz zum Ziel.</summary>
	public void FirePlayer(Vector3 target, double now) { _laserTarget = target; _laserUntil = now + FlashSeconds; }

	public void UpdatePlayer(Vector3 ship, bool tractor, IReadOnlyList<OreChunk> chunks, double now)
	{
		if (now < _laserUntil)
		{
			float fade = (float)((_laserUntil - now) / FlashSeconds);
			Place(_laser, ship + (_laserTarget - ship).Normalized() * 2.5f, _laserTarget, 0.5f + 1.3f * fade);
		}
		else _laser.Visible = false;

		while (_chunks.Count < chunks.Count) _chunks.Add(Gfx.Mesh(_chunkMesh, OreMaterial(default), Vector3.Zero, this));
		for (int i = 0; i < _chunks.Count; i++)
		{
			bool used = i < chunks.Count;
			_chunks[i].Visible = used;
			if (!used) continue;
			_chunks[i].MaterialOverride = OreMaterial(chunks[i].Good);   // jede Sorte hat ihre Farbe
			_chunks[i].Position = new Vector3(chunks[i].Position.X, 0, chunks[i].Position.Y);
			_chunks[i].Scale = Vector3.One * ChunkScale(chunks[i].Units);   // größere Brocken sind sichtbar größer
		}

		var near = tractor
			? chunks.Select(c => (c, d: Vec2.Distance(c.Position, new Vec2(ship.X, ship.Z)))).Where(x => x.d <= MiningRules.TractorRange)
				.OrderBy(x => x.d).Take(_tractorBeams.Count).ToList()
			: new();
		for (int i = 0; i < _tractorBeams.Count; i++)
		{
			if (i < near.Count) Place(_tractorBeams[i], ship, new Vector3(near[i].c.Position.X, 0, near[i].c.Position.Y));
			else _tractorBeams[i].Visible = false;
		}
	}

	static float ChunkScale(float units) => 0.55f + 0.14f * units;

	public void SetTarget(Vector3? center, float radius)
	{
		_targetRing.Visible = center != null;
		if (center is { } c) { _targetRing.Position = c + new Vector3(0, 0.5f, 0); _targetRing.Scale = Vector3.One * (radius + 2.5f); }
	}

	public void ClearPlayer()
	{
		_laser.Visible = false;
		_laserUntil = 0;
		foreach (var b in _tractorBeams) b.Visible = false;
		_towRope.Visible = false; _towRopeStrained.Visible = false;
		foreach (var c in _chunks) c.Visible = false;
		_targetRing.Visible = false;
	}

	// ───────── Spalter (Asteroidenbrecher; docs/SCHIFFE.md „Spalter nur nah“) ─────────

	static readonly Color SplitColor = new(0.75f, 0.95f, 1f);
	sealed class SplitFx { public Func<Vector3?> From = null!; public Vector3 Target; public float Radius; public double Start; public Node3D Beam = null!; public MeshInstance3D Glow = null!; public StandardMaterial3D GlowMat = null!; }
	readonly List<SplitFx> _splits = new();
	/// <summary>Selbsttest: laufende Spalteffekte.</summary>
	public int ActiveSplits => _splits.Count;
	/// <summary>Letzte Strahllänge/Dicke (Selbsttest: der Strahl baut sich auf).</summary>
	public float LastSplitBeamWidth { get; private set; }

	/// <summary>
	/// Spaltschuss (Spieler oder NPC): ein heller Strahl vom Werkzeug zum Felsen baut sich über <see cref="SectorView.SplitBuildSeconds"/> auf, auf dem Fels
	/// glüht der Riss (wachsende Hülle). Das Bersten mit Trümmern, Staub und Ton löst <see cref="SectorView.AsteroidSplitBurst"/> aus, wenn der Fels fällt.
	/// </summary>
	public void StartSplit(Func<Vector3?> from, Vector3 target, float radius, double now)
	{
		var mat = Gfx.Mat(new Color(1f, 0.55f, 0.2f, 0.5f), 4f);
		mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		var glow = Gfx.Mesh(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 14, Rings = 7 }, mat, target, this);
		glow.Scale = Vector3.One * radius * 0.6f;
		glow.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		_splits.Add(new SplitFx { From = from, Target = target, Radius = radius, Start = now, Beam = MakeBeam(SplitColor, 0.2f, 5f, alpha: 0.85f), Glow = glow, GlowMat = mat });
	}

	/// <summary>Spalteffekte weiterführen (je Bild).</summary>
	public void UpdateSplits(double now)
	{
		for (int i = _splits.Count - 1; i >= 0; i--)
		{
			var s = _splits[i];
			float t = (float)Mathf.Clamp((now - s.Start) / SectorView.SplitBuildSeconds, 0.0, 1.0);
			if (t >= 1f || now < s.Start - 0.5)
			{
				s.Beam.QueueFree(); s.Glow.QueueFree(); s.GlowMat.Dispose(); _splits.RemoveAt(i);
				if (_splits.Count == 0) LastSplitBeamWidth = 0f;
				continue;
			}
			if (s.From() is { } a)
			{
				float width = 0.35f + 1.9f * t * t;   // baut sich auf: dünner Faden → breiter Strahl
				Place(s.Beam, a, s.Target - (s.Target - a).Normalized() * s.Radius * 0.7f, width);
				LastSplitBeamWidth = width;
			}
			else s.Beam.Visible = false;
			// Riss-Leuchten: die Hülle wächst und wird heller, kurz vor dem Bersten weißglühend
			s.Glow.Scale = Vector3.One * s.Radius * (0.6f + 0.55f * t);
			var c = new Color(1f, 0.45f + 0.5f * t, 0.15f + 0.7f * t * t, 0.25f + 0.55f * t);
			s.GlowMat.AlbedoColor = c; s.GlowMat.Emission = new Color(c.R, c.G, c.B); s.GlowMat.EmissionEnergyMultiplier = 2f + 5f * t;
		}
	}

	// ───────── NPC-Miner (aus Simulationsereignissen) ─────────

	/// <summary>Ein NPC-Miner hat geschossen: Laserblitz zum Asteroiden; bei einem Treffer fliegt ein Brocken zu seinem Schiff.</summary>
	public void NpcShot(ShipId ship, Vector3 target, float units, GoodId good, double now)
	{
		if (!_npcBeams.TryGetValue(ship, out var beam)) _npcBeams[ship] = beam = new NpcBeam { Pivot = MakeBeam(LaserColor, 0.14f, 3f) };
		beam.Target = target;
		beam.Until = now + FlashSeconds;
		if (units <= 0f) return;

		var chunk = Gfx.Mesh(_chunkMesh, OreMaterial(good), target, this);
		chunk.Scale = Vector3.One * ChunkScale(units);
		_flying.Add(new FlyingChunk { Node = chunk, From = target, Last = target, Ship = ship, Start = now, Duration = 1.1 });
	}

	/// <param name="shipPosition">Aktuelle angezeigte Position eines NPC-Schiffs (null, wenn es nicht mehr im Sektor ist).</param>
	public void UpdateNpc(Func<ShipId, Vector3?> shipPosition, double now)
	{
		foreach (var (id, beam) in _npcBeams.ToList())
		{
			var pos = shipPosition(id);
			if (pos is { } p && now < beam.Until)
			{
				float fade = (float)((beam.Until - now) / FlashSeconds);
				Place(beam.Pivot, p + (beam.Target - p).Normalized() * 2.2f, beam.Target, 0.5f + 1.2f * fade);
			}
			else beam.Pivot.Visible = false;
			if (pos == null && now > beam.Until + 3) { beam.Pivot.QueueFree(); _npcBeams.Remove(id); }
		}

		for (int i = _flying.Count - 1; i >= 0; i--)
		{
			var f = _flying[i];
			double t = (now - f.Start) / f.Duration;
			if (shipPosition(f.Ship) is { } dest) f.Last = dest;
			if (t >= 1.0) { f.Node.QueueFree(); _flying.RemoveAt(i); continue; }
			f.Node.Position = f.From.Lerp(f.Last, (float)(t * t));   // beschleunigt zum Schiff, wie vom Traktorstrahl gezogen
		}
	}

	/// <summary>Beim Neuaufbau des Sektors: NPC-Strahlen und fliegende Brocken verwerfen.</summary>
	public void ResetNpc()
	{
		foreach (var b in _npcBeams.Values) b.Pivot.QueueFree();
		_npcBeams.Clear();
		foreach (var f in _flying) f.Node.QueueFree();
		_flying.Clear();
		foreach (var s in _splits) { s.Beam.QueueFree(); s.Glow.QueueFree(); }
		_splits.Clear(); LastSplitBeamWidth = 0f;
	}
}
