using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure.World;

/// <summary>Ziel, das der Spieler antippen kann.</summary>
public readonly record struct PickTarget(string Kind, int Id, Vector3 Position, string Label);

/// <summary>
/// Materialisiert den Spielersektor aus Core-Daten: Stationen, Gates, Asteroiden und NPC-Schiffe.
/// Enthält keine Spiellogik, sondern rendert nur, was die Simulation vorgibt.
/// </summary>
public partial class SectorView : Node3D
{
	/// <summary>NPC-Schiff in der Szene. Runde 11: <see cref="Visual"/> = Schiffsmodell (ShipModels), <see cref="Simple"/> = Grundkörper (ohne Modell oder weit weg).</summary>
	sealed class Marker { public Node3D Pivot = null!; public float Yaw; public Vector3 Offset; public Vector3 Recoil; public ShipVisual? Visual; public Node3D? Simple; public string ModelKey = ""; public Color Color; public bool Far; public Vector3? Base; public bool Cloaked; public Color LodAccent; public bool Derelict; public SpaceSim.Core.Flight.Handling Hand; public string HandKey = "\u0000"; public Vector3 LastShown; public bool HaveLast; public float V; public int Missing; }

	Universe? _u;
	SectorId _sector;
	int _structureVersion = -1;
	Node3D _root = null!;
	readonly List<MeshInstance3D> _gateRings = new();
	sealed class RockNode { public MeshInstance3D Node = null!; public float Scale; public float Spin; public Vector3 Pos; public float Radius; public Color Col; public float Base = 1f; }
	readonly Dictionary<int, RockNode> _rocks = new();
	/// <summary>Spalter (docs/SCHIFFE.md „Spalter nur nah“): der gespaltene Fels bleibt noch <see cref="SplitBuildSeconds"/> stehen (Strahl baut sich auf, Riss glüht), seine Fragmente erscheinen erst beim Bersten.</summary>
	readonly Dictionary<int, double> _holdRock = new(), _holdFrag = new();
	public const double SplitBuildSeconds = 0.55;
	/// <summary>Ein Fels ist geborsten (nach dem Spalten): Mitte und Radius für Staub und Ton.</summary>
	public event System.Action<Vector3, float>? AsteroidSplitBurst;
	/// <summary>Beginnt die Spaltdarstellung: Fels halten, Fragmente verstecken. Liefert Mitte und Radius des Felsens (null = nicht im Bild).</summary>
	public (Vector3 Pos, float Radius)? BeginSplit(int rockId, IReadOnlyList<int> fragments, double now)
	{
		if (!_rocks.TryGetValue(rockId, out var r)) return null;
		_holdRock[rockId] = now + SplitBuildSeconds;
		foreach (var f in fragments) _holdFrag[f] = now + SplitBuildSeconds;
		return (r.Pos, r.Radius);
	}
	/// <summary>Selbsttest: Zahl der gehaltenen Felsen und versteckten Fragmente.</summary>
	public (int Rocks, int Fragments) TestSplitHolds => (_holdRock.Count, _holdFrag.Count);
	/// <summary>Runde 43: Zerbrechen eines leer abgebauten Felsens — Trümmer fliegen auseinander und verblassen (~2 s), gepoolt.</summary>
	sealed class Breakup { public float Age; public float Radius; public StandardMaterial3D Mat = null!; public readonly List<MeshInstance3D> Parts = new(); public Vector3[] Vel = System.Array.Empty<Vector3>(); public Vector3[] Spin = System.Array.Empty<Vector3>(); }
	readonly List<Breakup> _breakups = new();
	readonly Stack<MeshInstance3D> _debrisPool = new();
	/// <summary>Dauer des Zerbrechens in Sekunden.</summary>
	public const float BreakupSeconds = 2f;
	/// <summary>Selbsttest: Zahl der gerade zerbrechenden Felsen.</summary>
	public int TestBreakupCount => _breakups.Count;
	readonly Dictionary<ShipId, Marker> _markers = new();
	/// <summary>Bilder, die ein vorhandenes Schiff in der Momentaufnahme fehlen darf, ohne dass sein Marker abgebaut wird.</summary>
	public const int MarkerGraceFrames = 8;
	/// <summary>Selbsttest: Marker eines Schiffs (Modell sichtbar?): null = kein Marker.</summary>
	public bool? TestModelVisible(ShipId id) => _markers.TryGetValue(id, out var m) ? m.Pivot.IsVisibleInTree() && ((m.Visual?.Root.Visible ?? false) || (m.Simple?.Visible ?? false)) : null;
	/// <summary>Phase 26: angezeigte Wracks und Frachtbehälter (Id → Knoten), abgeglichen mit <see cref="Universe.Wrecks"/>.</summary>
	readonly Dictionary<int, Node3D> _wrecks = new();
	/// <summary>Runde 8: Stationsmodell je Station (null = Grundkörper) und der zuletzt angewandte Look (Farbe, Zustand) für <see cref="SyncStations"/>.</summary>
	sealed class StationNode { public Node3D Root = null!; public Node3D? Model; public Color Accent; public StationModels.Look Look; public float Top; public HardpointSet? Guns; public Label3D? Label; public string LabelText = ""; }
	readonly Dictionary<StationId, StationNode> _stations = new();

	public List<Obstacle> Obstacles { get; private set; } = new();
	public List<(GateId Id, Vector3 Pos)> Gates { get; } = new();
	public List<PickTarget> Targets { get; } = new();
	/// <summary>NPC-Miner, die laut Simulation gerade abbauen (angezeigte Position), für die Laser-Darstellung.</summary>
	public List<(ShipId Id, Vector3 Pos)> MiningShips { get; } = new();
	public SectorId Sector => _sector;

	/// <summary>Ein Asteroid ist leer abgebaut worden und verschwindet (Ort, Radius) – für Effekte.</summary>
	public event System.Action<Vector3, float>? AsteroidGone;

	/// <summary>True, wenn Sektor gewechselt oder Stationen hinzugekommen/entfernt wurden.</summary>
	public bool NeedsRebuild(Universe u) => _u != u || _sector != u.PlayerSector || _structureVersion != u.StructureVersion;

	/// <summary>Gerätetest Phase 27: alle 3D-Beschriftungen des Sektors (Stationen, Tore, Gürtel, Wracks) — Main blendet verdeckte aus.</summary>
	public List<Label3D> Labels()
	{
		var list = new List<Label3D>();
		void Walk(Node n) { foreach (var c in n.GetChildren()) { if (c is Label3D l) list.Add(l); Walk(c); } }
		if (_root is not null) Walk(_root);
		return list;
	}

	public void Rebuild(Universe u)
	{
		_u = u; _sector = u.PlayerSector; _structureVersion = u.StructureVersion;
		_root?.QueueFree();
		_root = new Node3D { Name = "Sector" };
		AddChild(_root);
		// Runde 43: Trümmer des Zerbrechens hängen am alten _root und werden mit ihm frei — aktive Zerbrechen und Pool zurücksetzen
		foreach (var b in _breakups) if (IsInstanceValid(b.Mat)) b.Mat.Dispose();
		_breakups.Clear();
		_debrisPool.Clear();
		_holdRock.Clear(); _holdFrag.Clear(); _gateRings.Clear(); _gateNodes.Clear(); _unstable.Clear(); _portals.Clear(); Unstable.Clear(); _gateStatus.Clear(); _rocks.Clear(); _markers.Clear(); _wrecks.Clear(); _wreckModels.Clear(); _stations.Clear(); Gates.Clear(); Targets.Clear();

		var sector = u.Sectors[_sector];
		foreach (var sid in sector.Stations) BuildStation(u.Stations[sid]);
		foreach (var gid in sector.Gates) BuildGate(u, u.Gates[gid]);
		SyncAsteroids(u, 1f, instant: true);
		foreach (var f in sector.Fields) BuildFieldMarker(u, f);
		BuildPlanet(sector);
		Obstacles = SpaceSim.Core.Simulation.Suns.CollisionObstacles(u, _sector, u.GetObstacles(_sector));   // Sonnen: Kollision nur mit dem Körper
		RefreshStationBodies(u);   // Kamera/Hitbox-Runde: Stationen für das Spielerschiff nach ihrem sichtbaren Umriss
	}

	/// <summary>Phase 14: Kulissen-Planet des Sektors (nur Darstellung, keine Kollision); null ohne Planet.</summary>
	public MeshInstance3D? PlanetNode { get; private set; }
	/// <summary>Runde 44: Lage des Planeten relativ zur Kamera-Bodenposition (er folgt der Kamera mit Parallaxe, <see cref="FollowBackdrop"/>).</summary>
	public Vector3 PlanetBase { get; private set; }
	/// <summary>Runde 44: Anteil, mit dem der Planet der Kamera folgt (1 = steht fest im Bild, 0 = steht fest in der Welt).</summary>
	public const float PlanetParallax = 0.92f;

	/// <summary>
	/// Runde 44 (größere Sektoren): der Kulissen-Planet folgt der Kamera fast ganz (Parallaxe) — sonst läge er in einem Sektor von mehreren Kilometern
	/// nur nahe dem Ursprung im Bild.
	/// </summary>
	public void FollowBackdrop(Vector3 cam)
	{
		if (PlanetNode is null) return;
		PlanetNode.Position = PlanetBase + new Vector3(cam.X, 0f, cam.Z) * PlanetParallax;
	}

	/// <summary>
	/// Phase 14: große Kugel weit unterhalb der Spielfläche (Ebene y = 0) als Kulisse — sie liegt nie zwischen Kamera und Schiff, gehört nicht zu den
	/// Hindernissen (Collision/PathPlanner kennen sie nicht) und das Antippen rechnet weiter gegen die Ebene.
	/// </summary>
	void BuildPlanet(Sector sector)
	{
		PlanetNode = null;
		if (sector.Planet is not { } p) return;
		// Himmelskugel: zeigt der Sektorhimmel den Planeten schon, ersetzt er die Kugel (kein doppelter Planet); die Kugel bleibt Rückfall für Welten ohne Himmel
		if (SkyboxView.Resolves(sector.Skybox)) return;
		// Gerätetest Phase 27: der Planet füllte von oben gesehen das halbe Bild (HUD-Texte unlesbar) — jetzt dunkler, weit unten und hinten am Rand
		// des Blickfelds (die Kamera reicht dafür weiter, Main: Far 4000)
		var color = Color.FromHtml(p.Color).Darkened(0.55f);
		var mat = Gfx.Mat(color, 0.05f, 0f);
		mat.Roughness = 1f;
		var mesh = new SphereMesh { Radius = p.Radius, Height = p.Radius * 2f, RadialSegments = 48, Rings = 24 };
		PlanetBase = new Vector3(-p.Radius * 0.8f, -(p.Radius + 1300f), -(p.Radius + 1700f));
		PlanetNode = Gfx.Mesh(mesh, mat, PlanetBase, _root!);
		PlanetNode.Name = "Planet";
		PlanetNode.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
	}

	public void Animate(float delta)
	{
		foreach (var r in _gateRings) r.RotateZ(delta * 0.8f);
		foreach (var r in _rocks.Values) r.Node.RotateY(delta * r.Spin);   // nur um die Hochachse: der Fels bleibt in der Spielebene am Kollisionsradius
		// Runde 43: Trümmer eines zerbrochenen Felsens auseinanderfliegen und verblassen lassen
		for (int i = _breakups.Count - 1; i >= 0; i--)
		{
			var b = _breakups[i];
			b.Age += delta;
			float k = Mathf.Clamp(b.Age / BreakupSeconds, 0f, 1f);
			var col = b.Mat.AlbedoColor; col.A = 1f - k; b.Mat.AlbedoColor = col;
			for (int p = 0; p < b.Parts.Count; p++)
			{
				var n = b.Parts[p];
				if (!IsInstanceValid(n)) continue;
				n.Position += b.Vel[p] * delta;
				b.Vel[p] += new Vector3(0f, -2.5f * delta, 0f);   // leichter Zug nach unten
				n.RotateX(b.Spin[p].X * delta); n.RotateY(b.Spin[p].Y * delta); n.RotateZ(b.Spin[p].Z * delta);
				n.Scale = Vector3.One * (1f - k * 0.85f);
			}
			if (k >= 1f)
			{
				foreach (var n in b.Parts) { if (IsInstanceValid(n)) { n.Visible = false; _debrisPool.Push(n); } }
				b.Parts.Clear();
				b.Mat.Dispose();
				_breakups.RemoveAt(i);
			}
		}
	}

	/// <summary>Runde 43: ein Fels ist leer abgebaut (AsteroidDepleted) — er zerbricht sichtbar: Trümmer fliegen auseinander und verblassen ~2 s.</summary>
	void SpawnBreakup(Vector3 pos, float radius, Color col)
	{
		var b = new Breakup { Age = 0f, Radius = radius };
		b.Mat = Gfx.Mat(col, 0.15f, 0.2f);
		b.Mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
		int count = Mathf.Clamp((int)(radius * 2.2f), 6, 16);
		var rng = new RandomNumberGenerator { Seed = (ulong)(pos.X * 73856093f) ^ (ulong)(pos.Z * 19349663f) ^ (ulong)radius * 83492791UL };
		float size = Mathf.Max(0.35f, radius * 0.32f);
		for (int p = 0; p < count; p++)
		{
			MeshInstance3D n = new() { Mesh = new BoxMesh() };
			while (_debrisPool.Count > 0)
			{
				var c = _debrisPool.Pop();
				if (IsInstanceValid(c)) { n = c; break; }
			}
			if (n.Mesh is not BoxMesh) n.Mesh = new BoxMesh();
			((BoxMesh)n.Mesh).Size = new Vector3(size * rng.RandfRange(0.5f, 1.2f), size * rng.RandfRange(0.4f, 0.9f), size * rng.RandfRange(0.5f, 1.2f));
			n.MaterialOverride = b.Mat;
			n.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			float ang = rng.RandfRange(0f, Mathf.Tau);
			float rr = rng.RandfRange(0f, radius * 0.7f);
			n.Position = pos + new Vector3(Mathf.Cos(ang) * rr, rng.RandfRange(-0.3f, 0.3f) * radius, Mathf.Sin(ang) * rr);
			n.Rotation = new Vector3(rng.RandfRange(0f, 3f), rng.RandfRange(0f, 3f), rng.RandfRange(0f, 3f));
			n.Scale = Vector3.One;
			n.Visible = true;
			if (n.GetParent() is null) _root.AddChild(n);
			b.Parts.Add(n);
			float speed = rng.RandfRange(2.5f, 2.5f + radius * 1.1f);
			System.Array.Resize(ref b.Vel, p + 1);
			System.Array.Resize(ref b.Spin, p + 1);
			b.Vel[p] = new Vector3(Mathf.Cos(ang), rng.RandfRange(0.4f, 1.2f), Mathf.Sin(ang)) * speed;
			b.Spin[p] = new Vector3(rng.RandfRange(-4f, 4f), rng.RandfRange(-4f, 4f), rng.RandfRange(-4f, 4f));
		}
		_breakups.Add(b);
	}

	/// <summary>
	/// Gleicht die Asteroiden-Szene mit den Core-Daten ab: neue (Respawn) wachsen ein, abgebaute behalten ihren Radius (Runde 43: kein Schrumpfen),
	/// leere zerbrechen sichtbar (Trümmer) und verschwinden. Aktualisiert außerdem die Kollisionskreise.
	/// </summary>
	/// <summary>Runde 45 (Gerätetest: Luft zwischen Bohrer/Anker und Fels): Bohrspitze, Anker und Trossen rechnen auf dem Kernradius (<c>rock.Radius</c>);
	/// der Darstellungsmaßstab hebt die Facettenflächen des Netzes auf diesen Radius. Grafik „realistischere Asteroiden“: das Icosaeder-Netz
	/// (<see cref="RockMeshes"/>) liegt im Äquatorband zwischen 0,965 und 1,035 des Radius, die Flächen höchstens ~1 % innen — Faktor 1,01 (vorher 1,082
	/// für die 8-Segment-Kugel).</summary>
	public const float RockFacetFactor = 1.01f;

	/// <summary>Selbsttest (Grafik „realistischere Asteroiden“): jeder gezeigte Fels hat ein unregelmäßiges Netz und den Maßstab Radius × Facettenfaktor
	/// (sichtbare Größe = Kollisionsradius); liefert Abweichungen.</summary>
	public List<string> TestRockIssues(Universe u)
	{
		var bad = new List<string>();
		foreach (var a in u.Sectors[_sector].Asteroids)
		{
			if (!_rocks.TryGetValue(a.Id, out var r)) continue;
			if (r.Node.Mesh is not ArrayMesh) bad.Add($"Fels {a.Id}: kein Felsnetz");
			float want = a.Radius * RockFacetFactor;
			if (Mathf.Abs(r.Node.Scale.X - want) > want * 0.02f + 0.01f && r.Scale > 0.98f) bad.Add($"Fels {a.Id}: Maßstab {r.Node.Scale.X:0.00} statt {want:0.00}");
			if (Mathf.Abs(r.Node.Rotation.X) > 1e-3f || Mathf.Abs(r.Node.Rotation.Z) > 1e-3f) bad.Add($"Fels {a.Id}: gekippt");
		}
		return bad;
	}

	public void SyncAsteroids(Universe u, float delta, bool instant = false)
	{
		var sector = u.Sectors[_sector];
		var live = new HashSet<int>();
		double nowS = Time.GetTicksMsec() / 1000.0;
		foreach (var a in sector.Asteroids)
		{
			live.Add(a.Id);
			var minable = a.Minable;
			var clsColor = minable && u.AsteroidClasses.TryGetValue(a.ClassKey, out var cls) ? Color.FromHtml(cls.Color) : new Color(0.4f, 0.4f, 0.42f);
			if (!_rocks.TryGetValue(a.Id, out var rock))
			{
				// Grafik „realistischere Asteroiden“ (docs/GRAFIK.md): unregelmäßige Felsform aus wenigen geteilten Netzen, geteiltes Material je Erzklasse
				// und Größenstufe; die Oberfläche liegt in der Spielebene am Kollisionsradius (RockMeshes), gedreht wird nur um die Hochachse
				var kind = RockMeshes.KindOf(a.ClassKey, minable);
				var color = RockMeshes.BaseColor(kind, clsColor);
				var node = new MeshInstance3D { Mesh = RockMeshes.For(a.Id, a.BaseRadius), MaterialOverride = RockMeshes.MaterialFor(kind, clsColor, a.BaseRadius), Position = new Vector3(a.Position.X, 0, a.Position.Y), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
				_root.AddChild(node);
				var rng = new RandomNumberGenerator { Seed = (ulong)a.Id * 2654435761UL };
				node.Rotation = new Vector3(0, rng.Randf() * Mathf.Tau, 0);
				rock = new RockNode { Node = node, Scale = instant ? a.Radius / a.BaseRadius : 0.05f, Spin = rng.RandfRange(0.03f, 0.12f) * (rng.Randf() < 0.5f ? -1f : 1f), Pos = node.Position, Radius = a.Radius, Col = color, Base = a.BaseRadius * RockFacetFactor };
				node.Scale = Vector3.One * rock.Scale * rock.Base;
				if (_holdFrag.TryGetValue(a.Id, out var hideUntil) && nowS < hideUntil) node.Visible = false;   // Fragment erscheint erst beim Bersten
				_rocks[a.Id] = rock;
			}
			else if (!rock.Node.Visible && (!_holdFrag.TryGetValue(a.Id, out var showAt) || nowS >= showAt)) { rock.Node.Visible = true; _holdFrag.Remove(a.Id); }
			// Runde 43: Asteroiden schrumpfen nicht mehr — die Skalierung bleibt 1 (Restvorrat steckt in abfallenden Brocken, nicht im Radius)
			float target = a.Radius / a.BaseRadius;
			rock.Scale = instant ? target : Mathf.Lerp(rock.Scale, target, 1f - Mathf.Exp(-4f * delta));
			rock.Node.Scale = Vector3.One * rock.Scale * rock.Base;
			rock.Radius = a.Radius;
		}
		foreach (var id in _rocks.Keys.Where(id => !live.Contains(id)).ToList())
		{
			var r = _rocks[id];
			bool split = false;
			if (_holdRock.TryGetValue(id, out var holdUntil)) { if (nowS < holdUntil) continue; _holdRock.Remove(id); split = true; }   // gespaltener Fels: erst nach dem Aufbau bersten
			if (split) AsteroidSplitBurst?.Invoke(r.Pos, r.Radius);
			AsteroidGone?.Invoke(r.Pos, r.Radius);
			SpawnBreakup(r.Pos, r.Radius, r.Col);   // Runde 43: leer abgebaut → zerbricht sichtbar
			r.Node.QueueFree();
			_rocks.Remove(id);
		}
		Obstacles = SpaceSim.Core.Simulation.Suns.CollisionObstacles(u, _sector, u.GetObstacles(_sector));   // Sonnen: Kollision nur mit dem Körper
		RefreshStationBodies(u);   // Kamera/Hitbox-Runde: Stationen für das Spielerschiff nach ihrem sichtbaren Umriss
	}

	/// <summary>Angezeigte Position eines NPC-Schiffs; null, wenn es nicht im Sektor ist.</summary>
	public Vector3? ShipPosition(ShipId id) => _markers.TryGetValue(id, out var m) ? m.Pivot.Position : null;

	/// <summary>Phase 25: angezeigte NPC-Schiffe mit Position (Antippen als Ziel).</summary>
	public IEnumerable<(ShipId Id, Vec2 Pos)> ShipMarkers() => _markers.Select(kv => (kv.Key, new Vec2(kv.Value.Pivot.Position.X, kv.Value.Pivot.Position.Z)));

	/// <summary>Rückstoß eines abgefeuerten Lasers: Das Schiff wird kurz weggestoßen und federt zurück (nur Darstellung).</summary>
	public void Kick(ShipId id, Vector3 impulse) { if (_markers.TryGetValue(id, out var m)) m.Recoil += impulse; }

	/// <summary>
	/// Aktuelle (angezeigte) Positionen der NPC-Schiffe als Kollisionskreise. Kamera/Hitbox-Runde: Radius nach dem sichtbaren Umriss des Modells
	/// (flächengleicher Kreis, <see cref="Silhouette.ShipHitRadius"/>) statt fest 2,5 m — kleine Schiffe sind schmaler, große breiter.
	/// </summary>
	public IEnumerable<Obstacle> ShipBodies() =>
		_markers.Values.Select(m => new Obstacle(new Vec2(m.Pivot.Position.X, m.Pivot.Position.Z), Silhouette.ShipHitRadius(m.ModelKey)));

	/// <summary>Kamera/Hitbox-Runde: Station als Körper nach ihrem sichtbaren Umriss (Mitte, Stationsradius, Draufsicht-Profil, Modelldrehung).</summary>
	public readonly record struct StationBody(StationId Id, Vec2 Centre, float Radius, Silhouette Shape, float YawRad)
	{
		/// <summary>Randabstand des sichtbaren Umrisses in Weltrichtung (Winkel atan2(z, x)), in Weltmaßen.</summary>
		public float EdgeAt(float worldAngle) => Shape.RadiusAt(worldAngle, YawRad) * Radius;
		/// <summary>Größter Randabstand (umschriebener Kreis des Modells).</summary>
		public float Outer => Shape.MaxRadius * Radius;
	}
	/// <summary>Stationen des Sektors mit Umriss (Spieler-Kollision, Antippen).</summary>
	public List<StationBody> StationBodies { get; } = new();
	/// <summary>Kollisionskreise für das Spielerschiff ohne die Stationskreise (die prüft <see cref="StationBodies"/> nach dem Umriss).</summary>
	public List<Obstacle> PlayerObstacles { get; private set; } = new();

	void RefreshStationBodies(Universe u)
	{
		StationBodies.Clear();
		var list = new List<Obstacle>(Obstacles.Count);
		var sector = u.Sectors[_sector];
		foreach (var o in Obstacles)
		{
			bool station = false;
			foreach (var sid in sector.Stations)
				if (u.Stations.TryGetValue(sid, out var st) && st.Position.X == o.Position.X && st.Position.Y == o.Position.Y && st.Radius == o.Radius) { station = Silhouette.ForStation(StationModelKey(st)) is { MaxRadius: > 0f }; break; }
			if (!station) list.Add(o);
		}
		foreach (var sid in sector.Stations)
			if (u.Stations.TryGetValue(sid, out var st) && Silhouette.ForStation(StationModelKey(st)) is { MaxRadius: > 0f } sh)
				StationBodies.Add(new StationBody(st.Id, st.Position, st.Radius, sh, Mathf.DegToRad(st.Rotation)));
		PlayerObstacles = list;
	}

	/// <summary>Modell, mit dem eine Station gezeigt wird (Baustelle, eigenes Modell oder Ersatzmodell).</summary>
	public static string StationModelKey(Station st) => st.IsBuildSite ? "build_site" : StationModels.Has(st.TypeKey) ? st.TypeKey : StationModels.FallbackKey;

	/// <summary>
	/// NPC-Schiffe aus der Core-Materialisierung: erscheinen am Gate, fliegen ihre Teilstrecke und verschwinden am Ausgangsgate.
	/// Ausweichen (Schiff↔Schiff, Schiff↔Spieler) ist reine Darstellung und verändert die Simulation nicht.
	/// </summary>
	public void UpdateShips(Universe u, double tick, Vector3? playerPos, float delta, Vec2? playerHeading = null)
	{
		var formHeading = FormationHeading(playerHeading, delta);   // Verbandsrunde: der Formationsbezug dreht langsam nach (Begleiter schwenken nicht starr)
		var snaps = Materializer.Snapshot(u, _sector, tick, formHeading);   // Runde 12: Begleiter des Spielers in Formation
		var neighbours = snaps.Select(x => (x.Id, x.Position)).ToList();
		if (playerPos is { } pp) neighbours.Add((Avoidance.Player, new Vec2(pp.X, pp.Z)));
		var seen = new HashSet<ShipId>();
		MiningShips.Clear();

		foreach (var s in snaps)
		{
			seen.Add(s.Id);
			var target = new Vector3(s.Position.X, 0, s.Position.Y);
			u.Ships.TryGetValue(s.Id, out var ship);
			float collideR = Collision.ShipRadius;
			Vec2? faceRock = null;
			bool contact = false;
			if (s.Mining && ship is not null)
			{
				// Runde 43: abbauender NPC-Schürfer steht mit der Bohrerspitze an der Felsoberfläche, ausgerichtet auf den Fels
				// (die Simulation hält die Schiffsmitte am Kontaktpunkt, die Ansicht setzt das Modell mit seiner Werkzeugspitze auf die Oberfläche)
				var rock = u.Sectors[_sector].Asteroids.FirstOrDefault(a => a.Id == (ship.AnchorRock != 0 ? ship.AnchorRock : ship.MineAsteroid));
				var toR = rock is null ? default : rock.Position - s.Position;
				if (rock is not null && toR.Length > 1e-4f)
				{
					faceRock = toR;
					// nur im Kontakt laut Core (der Anflug zum Fels zeigt die echte Position — die Ansicht erfindet keinen Kontakt)
					contact = ship.Stats.UsesContact && SpaceSim.Core.Mining.ContactMining.InContact(s.Position, toR.Normalized(), rock,
						SpaceSim.Core.Mining.ContactMining.ToolReach(ship, u));
					if (contact)
					{
						var dn = (s.Position - rock.Position).Normalized();
						float tip = ShipModels.TipOffsetOf(ship.ModelKey);
						var at = rock.Position + dn * (rock.Radius + tip);
						target = new Vector3(at.X, 0f, at.Y);
						collideR = Mathf.Min(Collision.ShipRadius, tip);
					}
				}
			}
			if (!_markers.TryGetValue(s.Id, out var m))
			{
				// Phase 11: Polizei blau, Kaperschiffe rot
				var color = s.Role switch
				{
					ShipRole.Miner => new Color(0.4f, 1f, 0.4f),
					ShipRole.Police => new Color(0.35f, 0.55f, 1f),
					ShipRole.Pirate => new Color(1f, 0.25f, 0.25f),
					_ => new Color(1f, 0.7f, 0.2f),
				};
				var pivot = new Node3D { Position = target };
				// Grafik (Handy-Test A15): kein leuchtender Ring mehr unter fremden Schiffen — das Tippen trifft weiter über die Markerposition (PickScreen)
				_root.AddChild(pivot);
				_markers[s.Id] = m = new Marker { Pivot = pivot, Color = color };
			}
			SyncShipBody(u, m, ship, playerPos);

			// Verbandsrunde: Begleiter des Spielers fliegen selbst zu ihrem Platz (Tempo, Wendigkeit, Abstand) — kein starres Mitschwenken
			bool follower = !s.Mining && playerPos is { } fpp && FollowsPlayer(u, ship, out var fsq) && fsq is not null;
			Vec2 followDir = default; bool followMoving = false;
			if (follower) target = FollowStep(u, u.Squadrons[ship!.Squadron], s.Id, s.Position, playerPos!.Value, delta, out followDir, out followMoving);

			bool towedNow = u.Tows.Count > 0 && SpaceSim.Core.Flight.Towing.OfTowed(u, s.Id) is not null;   // Abschleppen: das gezogene Schiff hängt am Seil — kein Ausweichversatz, kein Schubglühen
			var desired = follower || towedNow ? default : Avoidance.Desired(s.Id, s.Position, neighbours);
			m.Offset = m.Offset.Lerp(new Vector3(desired.X, 0, desired.Y), 1f - Mathf.Exp(-5f * delta));
			m.Recoil = m.Recoil.Lerp(Vector3.Zero, 1f - Mathf.Exp(-6f * delta));
			// Runde 43: der Anflug an den Fels läuft im Core in Schritten (Tempo je Tick) — Ansicht glättet nur die Anzeige dieser kurzen Strecke
			if (s.Mining && !s.Moving && m.Base is { } prev && prev.DistanceTo(target) < 60f) target = prev.Lerp(target, 1f - Mathf.Exp(-8f * delta));
			m.Base = target;
			var shown = target + m.Offset + m.Recoil;
			var shown2 = new Vec2(shown.X, shown.Z);
			Collision.Resolve(ref shown2, collideR, Obstacles, out _);   // Ausweichen führt nie in Hindernisse
			m.Pivot.Position = new Vector3(shown2.X, 0, shown2.Y);
			if (s.Mining) MiningShips.Add((s.Id, m.Pivot.Position));
			// Wenden und Steuerdüsen: Fahreigenschaften nach Größenklasse und Schub/Masse (nur bei Modellwechsel neu bestimmt)
			if (ship is not null && m.HandKey != ship.ModelKey) { m.HandKey = ship.ModelKey; m.Hand = SpaceSim.Core.Flight.ShipHandling.Of(u.Rules, SpaceSim.Core.Simulation.Docking.SizeOf(u, ship), ship.Stats); }
			float yawBefore = m.Yaw;
			if (follower)
			{
				m.Yaw = Mathf.Atan2(-followDir.X, -followDir.Y);   // Wendigkeit begrenzt schon FormationFollow
				m.Pivot.Rotation = new Vector3(0, m.Yaw, 0);
			}
			else if (s.Moving)
			{
				float wantYaw = Mathf.Atan2(-s.Direction.X, -s.Direction.Y);
				float lerped = Mathf.LerpAngle(m.Yaw, wantYaw, 1f - Mathf.Exp(-10f * delta));
				if (m.Hand.Sized && u.Rules.SizeTurnRates)   // Größenklasse: nie schneller drehen als die Drehrate (kleine flink, große träge)
				{
					float maxStep = m.Hand.TurnRad * delta, d = Mathf.AngleDifference(m.Yaw, lerped);
					if (Mathf.Abs(d) > maxStep) lerped = m.Yaw + Mathf.Sign(d) * maxStep;
				}
				m.Yaw = lerped;
				m.Pivot.Rotation = new Vector3(0, m.Yaw, 0);
			}
			else if (faceRock is { } fr)   // Runde 43: abbauender NPC blickt zum Fels
			{
				var fd = fr.Normalized();
				m.Yaw = Mathf.LerpAngle(m.Yaw, Mathf.Atan2(-fd.X, -fd.Y), 1f - Mathf.Exp(-10f * delta));
				m.Pivot.Rotation = new Vector3(0, m.Yaw, 0);
			}
			if (m.Visual is { } vis && !m.Far)
			{
				// Runde 11: Schub nach Bewegung, Werkzeuge drehen bei Kontaktabbau (ContactMining.Spin), Türme zum Gefechtsziel
				if (m.Hand.Sized && !m.Derelict && !towedNow)
				{
					// Schub nach tatsächlichem Tempo: hell beim Anfahren, gedimmt bei gleichem Tempo, aus beim Bremsen (dann feuern die Frontdüsen)
					float vNow = m.HaveLast && delta > 1e-4f ? (m.Pivot.Position - m.LastShown).Length() / delta : 0f;
					float vNew = Mathf.Lerp(m.V, vNow, 1f - Mathf.Exp(-3f * delta));
					float acc = delta > 1e-4f ? (vNew - m.V) / delta : 0f;
					m.V = vNew;
					float brake = Mathf.Clamp(-acc / 12f, 0f, 1f), thrustShare = Mathf.Clamp(acc / 12f, 0f, 1f);
					vis.SetEngine(brake > 0.1f ? 0f : Mathf.Max(thrustShare, s.Moving || followMoving ? 0.35f : 0.1f));
					vis.UpdateRcs(Mathf.AngleDifference(yawBefore, m.Yaw) / Mathf.Max(delta, 1e-3f), brake, delta);
				}
				else vis.SetEngine(m.Derelict || towedNow ? 0f : s.Moving || followMoving ? 1f : 0.15f);
				if (ship is not null)
				{
					vis.ApplyFit(ship.Fit);   // Geschütze je Modul: Waffenoptik je Slot nach dem Fit (nur ein Stringvergleich je Stellung, solange sich nichts ändert)
					vis.Spin(SpaceSim.Core.Mining.ContactMining.Spin(ship.Stats, s.Mining && (contact || !ship.Stats.UsesContact) ? SpaceSim.Core.Mining.ContactState.Mining : SpaceSim.Core.Mining.ContactState.NoContact), delta);
					if (u.Rules.TurretTracking) { if (vis.Hardpoints.TurretCount > 0) vis.Hardpoints.ShowAngles(ship); }   // Türme richten aus: genau der Winkel des Spielzustands (keine eigene Glättung), Ruhelage = Slot-Richtung
					else if (vis.Hardpoints.TurretCount > 0 && u.Fights.IsEngaged(s.Id) && CombatTarget(u, s.Id) is { } aim) vis.Hardpoints.AimAll(aim, delta);   // Runde 13: nur im Gefecht
					vis.AnimateJaws(delta);
					if (vis.Arms.Count > 0) AnimateBuilder(u, vis, ship, s, delta);   // Baustellen-Paket: Manipulator des Poliers
				}
			}
		}
		ForgetFollowers(seen);
		foreach (var m in _markers) if (seen.Contains(m.Key)) m.Value.Missing = 0;
		foreach (var id in _markers.Keys.Where(id => !seen.Contains(id)).ToList())
		{
			// Schonfrist: fehlt ein noch vorhandenes Schiff einzelne Bilder in der Momentaufnahme (Übergang zwischen Reise und Liegen), bleibt sein Marker an der
			// letzten Stelle stehen, statt abgebaut und neu instanziert zu werden („Bei Folgen verschwindet das Modell ab und an“)
			var mk = _markers[id];
			if (u.Ships.ContainsKey(id) && ++mk.Missing <= MarkerGraceFrames) continue;
			mk.Pivot.QueueFree();
			_markers.Remove(id);
		}
	}

	/// <summary>
	/// Runde 11: Schiffskörper eines Markers — Modell aus <see cref="ShipModels"/> (Akzent in der Besitzerfarbe), weit weg oder ohne Modell der alte Grundkörper
	/// (Distanz-LOD für das Handy, mit Hysterese). Wechselt das Modell (Umbau), wird neu instanziert.
	/// </summary>
	void SyncShipBody(Universe u, Marker m, Ship? ship, Vector3? camera)
	{
		string key = ship?.ModelKey ?? "";
		if (key != m.ModelKey || (m.Visual is null && m.Simple is null))
		{
			m.ModelKey = key;
			m.Cloaked = false;   // neues Modell: Durchsichtigkeit neu setzen
			m.Derelict = false;
			m.Visual?.ClearFx(); m.Visual?.Root.QueueFree(); m.Visual = null;
			m.Simple?.QueueFree(); m.Simple = null;
			// Modellrunde: auch ohne eigenes Modell ein echtes Schiff (Ersatzmodell), in der Ferne das dezimierte LOD-Modell statt des Prismen-Grundkörpers
			var accent = ship is not null ? ShipModels.AccentOf(u, ship.Owner) : m.Color;
			if (ship is not null && ShipModels.Create(ShipModels.ShownKey(key), accent) is { } v) { m.Visual = v; m.Pivot.AddChild(v.Root); }
			if (ShipModels.CreateLod(key, accent) is { } lod) { m.Simple = lod; m.LodAccent = accent; m.Pivot.AddChild(lod); }
		}
		if (m.Simple is not null && ship is not null && m.Simple.Visible && ShipModels.AccentOf(u, ship.Owner) is var la && la != m.LodAccent) { m.LodAccent = la; ShipModels.SetLodAccent(m.Simple, la); }
		if (m.Visual is not null && ship is not null) m.Visual.SetAccent(ShipModels.AccentOf(u, ship.Owner));
		// Fernkampf (AP 2): Modell-LOD nach Schiffsgröße (S 220 · M 400 · L 700 · XL 1000 m) und vom Kamera-Standort aus gemessen (Reichweiten bis 1000 m, Kamera bis 450 m
		// entfernt — vom Spielerschiff aus gemessen blieb ein Gegner auf dem Bildschirm schon bei kleiner Größe ein Prisma)
		var cam3 = GetViewport()?.GetCamera3D();
		Vector3? from = cam3 is not null && cam3.IsInsideTree() ? cam3.GlobalPosition : camera;
		float dist = from is { } c ? (m.Pivot.Position - c).Length() : 0f;
		var size = ship is not null ? SpaceSim.Core.Simulation.Docking.SizeOf(u, ship) ?? SlotSize.S : SlotSize.S;
		float lodDist = SpaceSim.Core.Flight.LongRangeView.ModelLodDistance(size);
		m.Far = m.Far ? dist > lodDist * 0.9f : dist > lodDist;
		bool model = m.Visual is not null && !m.Far;
		if (m.Visual is not null) m.Visual.Root.Visible = model;
		if (m.Simple is not null)
		{
			m.Simple.Visible = !model;
			// Marker-Mindestgröße ≈ 14 px: der ferne Körper wächst, bis er so viele Bildpunkte misst (höchstens ×8 der Modellgröße)
			if (!model && cam3 is not null && from is not null)
			{
				float baseScale = ShipModels.ScaleOf(ShipModels.ShownKey(key));
				float minWorld = SpaceSim.Core.Flight.LongRangeView.MinWorldSize(SpaceSim.Core.Flight.LongRangeView.MarkerMinPixels, dist, cam3.Fov, GetViewport()!.GetVisibleRect().Size.Y);
				float f = Mathf.Clamp(minWorld / Mathf.Max(0.1f, 2f * baseScale), 1f, 8f);
				m.Simple.Scale = Vector3.One * (baseScale * f);
			}
		}
		// Tarnfeld: getarnte Schiffe (heute nur Spielerschiffe — die KI tarnt nicht) halb durchsichtig; nur bei Änderung neu setzen
		bool cloaked = ship?.Cloaked == true;
		if (cloaked != m.Cloaked) { m.Cloaked = cloaked; CloakLook.Apply(m.Pivot, cloaked); }
		// Modellrunde: herrenlose Schiffe — eigenes Modell, abgedunkelt, Triebwerke aus, leicht gekippt (treibt)
		bool derelict = ship?.IsDerelict == true;
		if (derelict != m.Derelict)
		{
			m.Derelict = derelict;
			if (derelict) m.Visual?.SetEngine(0f);   // erst Schub aus, dann abdunkeln (sonst überschreibt die Schubstufe das dunkle Material)
			DerelictLook.Apply(m.Pivot, derelict);
			if (!derelict) m.Visual?.ResetLook();
			float tilt = derelict ? 0.22f + (ship!.Id.Value % 5) * 0.05f : 0f;
			if (m.Visual is not null) m.Visual.Root.Rotation = new Vector3(derelict ? -0.08f : 0f, 0f, tilt);
			if (m.Simple is not null) m.Simple.Rotation = new Vector3(0f, 0f, tilt);
		}
	}

	/// <summary>Runde 11: Weltposition des Gefechtsziels eines Schiffs (Schiff oder Station), nur lesend aus dem Core.</summary>
	Vector3? CombatTarget(Universe u, ShipId id)
	{
		if (u.Fights.Of(id) is not { } e || e.Of(id) is not { Active: true } p) return null;
		if (p.Target.Value != 0) return p.Target == u.PlayerShip ? PlayerPosition : ShipPosition(p.Target);
		if (SpaceSim.Core.Combat.SiegeTargets.Resolve(u, p.TargetSiege) is { } st) return new Vector3(st.Position.X, 0, st.Position.Y);   // Phase 31: Station oder Tor
		return null;
	}

	/// <summary>Position des Spielerschiffs (setzt Main je Bild), für Turmziele.</summary>
	public Vector3? PlayerPosition { get; set; }

	/// <summary>Runde 11: Mündung des Slots <paramref name="slot"/> eines NPC-Schiffs (Welt); ohne Modell/Stellung die Schiffsposition.</summary>
	public Vector3? Muzzle(ShipId id, int slot)
	{
		if (!_markers.TryGetValue(id, out var m)) return null;
		if (slot >= 0 && m.Visual is { } v && !m.Far && v.Hardpoints.Muzzle(slot) is { } p) return p;
		return m.Pivot.Position;
	}

	/// <summary>Runde 11: Schussrichtung der Stellung (Raketenschächte zeigen nach oben); null ohne Stellung.</summary>
	public Vector3? MuzzleDirection(ShipId id, int slot) =>
		_markers.TryGetValue(id, out var m) && slot >= 0 && m.Visual is { } v && !m.Far ? v.Hardpoints.Direction(slot) : null;

	/// <summary>Runde 11: Mündung des Geschützes <paramref name="gun"/> einer Station (Welt); ohne Stellung die Stationsmitte.</summary>
	public Vector3? StationMuzzle(StationId id, int gun)
	{
		if (!_stations.TryGetValue(id, out var n)) return null;
		if (gun >= 0 && n.Guns?.Muzzle(gun) is { } p) return p;
		return n.Root.Position;
	}

	/// <summary>Runde 11: Schussrichtung einer Stationsstellung; null ohne Stellung.</summary>
	public Vector3? StationMuzzleDirection(StationId id, int gun) => _stations.TryGetValue(id, out var n) && gun >= 0 ? n.Guns?.Direction(gun) : null;

	/// <summary>Runde 11: Stationstürme zum Gefechtsziel drehen (je Bild; nur Stationen mit Türmen).</summary>
	public void AimStationGuns(Universe u, float delta)
	{
		if (!u.Fights.Encounters.Any(e => e.Sector == _sector)) return;   // Runde 13 (FPS): ohne Gefecht im Sektor nichts zu tun
		foreach (var (id, n) in _stations)
		{
			if (n.Guns is not { TurretCount: > 0 } guns) continue;
			Vector3? aim = null;
			foreach (var e in u.Fights.Encounters)
			{
				if (e.Sector != _sector) continue;
				foreach (var p in e.Participants)
				{
					if (!p.Active || !u.Ships.TryGetValue(p.Ship, out var ship) || !u.Stations.TryGetValue(id, out var st) || !SpaceSim.Core.Combat.StationCombat.Hostile(u, st, e, p, ship)) continue;
					aim = p.Ship == u.PlayerShip ? PlayerPosition : ShipPosition(p.Ship);
					if (aim is not null) break;
				}
				if (aim is not null) break;
			}
			if (aim is { } a) guns.AimAll(a, delta);
		}
	}

	/// <summary>Runde 12: Spaltbacken eines NPC-Schiffs bewegen (Ereignis AsteroidSplit).</summary>
	public void SnapJaws(ShipId id) { if (_markers.TryGetValue(id, out var m)) m.Visual?.SnapJaws(); }

	/// <summary>Selbsttest: Schiffsmodell eines Markers (null = Grundkörper).</summary>
	public ShipVisual? TestVisual(ShipId id) => _markers.TryGetValue(id, out var m) ? m.Visual : null;
	/// <summary>Phase 32: Körper eines NPC-Markers (Modell, sonst der Drehpunkt) für die Ankertrossen; null = nicht im Bild.</summary>
	public (ShipVisual? Visual, Node3D Body)? BodyOf(ShipId id) =>
		_markers.TryGetValue(id, out var m) ? (m.Visual is { } v && v.Root.Visible ? v : null, m.Pivot) : null;
	/// <summary>Phase 32: verankerte NPC-Schürfer drehen ihren Marker zum Fels (Darstellung; die Simulation kennt nur den Arbeitspunkt).</summary>
	public void FaceTo(ShipId id, Vector3 world, float delta)
	{
		if (!_markers.TryGetValue(id, out var m)) return;
		var d = world - m.Pivot.Position;
		if (d.LengthSquared() < 1e-4f) return;
		m.Yaw = Mathf.LerpAngle(m.Yaw, Mathf.Atan2(-d.X, -d.Z), 1f - Mathf.Exp(-6f * delta));
		m.Pivot.Rotation = new Vector3(0, m.Yaw, 0);
	}
	/// <summary>Selbsttest: Geschützstellungen einer Station.</summary>
	public HardpointSet? TestStationGuns(StationId id) => _stations.TryGetValue(id, out var n) ? n.Guns : null;
	/// <summary>
	/// Modellrunde (Selbsttest): schlichte Grundkörper (Box/Kugel/Zylinder/Prisma) in Schiffs-, Stations- und Wrackknoten — die Markierungsringe und die
	/// Drehmarken der Werkzeuge zählen nicht (Anzeigehilfen, kein Körper). Soll 0 sein.
	/// </summary>
	public int TestPrimitiveBodies()
	{
		int n = 0;
		void Walk(Node x)
		{
			foreach (var c in x.GetChildren())
			{
				if (c is MeshInstance3D mi && mi.Mesh is PrimitiveMesh && mi.Mesh is not TorusMesh && !mi.Name.ToString().StartsWith("RotorMark")) n++;
				Walk(c);
			}
		}
		foreach (var m in _markers.Values) Walk(m.Pivot);
		foreach (var st in _stations.Values) Walk(st.Root);
		foreach (var w in _wrecks.Values) Walk(w);
		return n;
	}
	/// <summary>Modellrunde (Selbsttest): Marker, deren Fernkörper ein LOD-Modell ist (Name „ShipLod“ oder Vollmodell), und alle Marker.</summary>
	public (int Lod, int All) TestLodBodies() => (_markers.Values.Count(m => m.Simple is not null && m.Simple is not MeshInstance3D { Mesh: PrimitiveMesh }), _markers.Count);
	/// <summary>Modellrunde (Selbsttest): Fernkörper eines Markers.</summary>
	public Node3D? TestLod(ShipId id) => _markers.TryGetValue(id, out var m) ? m.Simple : null;
	/// <summary>Modellrunde (Selbsttest): ist der Marker als herrenlos abgedunkelt?</summary>
	public bool TestDerelictLook(ShipId id) => _markers.TryGetValue(id, out var m) && m.Derelict && m.Visual is { } v
		&& DebrisModels.Meshes(v.Root).Any(mi => mi.Mesh is { } me && Enumerable.Range(0, me.GetSurfaceCount()).Any(i => DerelictLook.IsDark(mi.GetSurfaceOverrideMaterial(i))));

	/// <summary>Selbsttest: Zahl der Marker mit Modell bzw. mit Grundkörper (LOD).</summary>
	public (int Models, int Simple) TestBodies() => (_markers.Values.Count(m => m.Visual is not null && !m.Far), _markers.Values.Count(m => m.Visual is null || m.Far));

	// ───────── Aufbau aus Core-Daten ─────────

	/// <summary>Runde 8: Farbe des Akzents einer Station — Fraktionsfarbe des Besitzers, Gesetzlose rot, sonst (herrenlos, frei) grau.</summary>
	public static Color AccentOf(Universe u, Station st)
	{
		if (u.FactionOf(st) is { } f) return Ui.MapOverlay.FactionColor(f);
		if (u.Actors.TryGetValue(st.Owner, out var a) && a.Kind == ActorKind.Outlaw) return new Color(1f, 0.28f, 0.22f);
		return new Color(0.62f, 0.64f, 0.68f);
	}

	static StationModels.Look LookOf(Universe u, Station st) =>
		st.IsBuildSite && st.Site!.Abandoned ? StationModels.Look.Abandoned
		: SpaceSim.Core.Combat.StationCombat.IsDown(u, st) ? StationModels.Look.Disabled : StationModels.Look.Normal;

	/// <summary>Runde 8: Selbsttest — Stationen mit Modell (Id → Modellknoten, null = Grundkörper) und Oberkante.</summary>
	public IEnumerable<(StationId Id, Node3D? Model, float Top)> StationModelNodes() => _stations.Select(kv => (kv.Key, kv.Value.Model, kv.Value.Top));

	/// <summary>
	/// Runde 8: Besitzerwechsel, Ausschalten und Wiedereinschalten ändern keine Struktur (kein Neuaufbau) — die Einfärbung folgt hier je Bild (billig: nur
	/// ein Vergleich je Station, neu eingefärbt wird nur bei einer Änderung).
	/// </summary>
	public void SyncStations(Universe u)
	{
		foreach (var (id, n) in _stations)
		{
			if (n.Model is null || !u.Stations.TryGetValue(id, out var st)) continue;
			if (n.Label is not null && st.IsBuildSite && st.Site is { Abandoned: false } && ConstructionInfo.Tag(u, st) is { } tagText)   // Baustellen-Paket: Baustand im Schild
			{
				string full = ActorNames.Tagged(u, st.Owner, tagText);
				if (full != n.LabelText) { n.LabelText = full; n.Label.Text = full; }
			}
			var accent = AccentOf(u, st); var look = LookOf(u, st);
			if (accent == n.Accent && look == n.Look) continue;
			n.Accent = accent; n.Look = look;
			StationModels.Apply(n.Model, accent, look);
		}
		SyncGates(u);   // Jumpgate-Modelle: Zustand und Sektorfarbe
	}

	/// <summary>Funken am Greifer des Poliers (Ort); Main zeigt sie über <c>Fx</c>.</summary>
	public event System.Action<Vector3>? WeldSpark;
	float _sparkClock;
	/// <summary>Materialstrom vom Greifer zur Baustelle (von, nach, Zahl der noch fehlenden Waren); Main zeigt ihn über <see cref="SiteTransfer"/>.</summary>
	public event System.Action<Vector3, Vector3, int>? MaterialPulse;
	float _sparkClock;

	/// <summary>
	/// Baustellen-Paket: der Manipulator klappt aus, wenn die Montage läuft (<see cref="ShipSnapshot.Working"/>), schwenkt zur Baustelle, Schweißlicht und Funken am
	/// Greifer. Der Arm arbeitet dauerhaft im eigenen Takt (greifen und setzen); der Materialstrom setzt im selben Takt ab — nicht einfach „rüberwerfen“: er fliegt
	/// nur, solange die Baustelle Material ihrer Stückliste braucht, und seine Dichte folgt der Zahl der fehlenden Waren. Rein Darstellung.
	/// </summary>
	void AnimateBuilder(Universe u, ShipVisual vis, Ship ship, ShipSnapshot s, float delta)
	{
		vis.AnimateArm(delta, s.Working);
		Vector3? site = null;
		int missing = 0;
		if (s.Working && SpaceSim.Core.Simulation.BuilderWork.SiteOf(u, ship) is { } st)
		{
			var toC = (st.Position - s.Position).Normalized();
			var edge = st.Position - toC * (st.Radius * 0.96f);
			site = new Vector3(edge.X, 0.5f, edge.Y);
			if (st.Site is { Abandoned: false } bs)
				missing = bs.Required.Count(g => bs.Missing(st, g) > 0.001f);   // Stückliste: so viele Waren fehlen noch
		}
		double now = Time.GetTicksMsec() / 1000.0;
		vis.WeldFx(s.Working, site, (float)now);
		if (s.Working && vis.ArmOpen >= 0.98f && vis.ArmTipWorld is { } tip)
		{
			_sparkClock += delta;
			if (_sparkClock >= 0.14f) { _sparkClock = 0f; WeldSpark?.Invoke(site ?? tip); }
			if (missing > 0 && site is { } sp && vis.ArmPlaceNow)
				MaterialPulse?.Invoke(tip, sp, System.Math.Clamp(missing + 2, 3, 10));   // der Greifer setzt ab: Kisten je fehlender Ware
		}
	}

	void BuildStation(Station st)
	{
		var pos = new Vector3(st.Position.X, 0, st.Position.Y);
		var root = new Node3D { Position = pos, Name = $"Station{st.Id.Value}" };
		_root.AddChild(root);
		// Runde 8: Modell des Typs (Baustellen: build_site), Radius in der Ebene = Kollisionskreis (Station.BodyRadius = Obstacle.Radius)
		var u = _u!;
		// Modellrunde: Typen ohne eigenes Modell (eigene Welten) zeigen ein Ersatzmodell statt des alten Grundkörpers
		string key = StationModelKey(st);
		var accent = AccentOf(u, st); var look = LookOf(u, st);
		if (StationModels.Create(key, st.Radius, accent, look, out float top, out _) is { } model)   // Phase 30: Maßstab = Radius der Größenklasse
		{
			if (st.Rotation != 0f) model.RotationDegrees = new Vector3(0f, st.Rotation, 0f);   // eigene Stationen: Drehung (rein optisch)
			root.AddChild(model);
			_stations[st.Id] = new StationNode { Root = root, Model = model, Accent = accent, Look = look, Top = top, Guns = HardpointSet.Bind(model, ShipModels.StationGuns(key)) };
			// Baustellen-Paket: das Schild einer Baustelle zeigt den Baustand („Baustelle Stahlwerk · 45 %“, SyncStations hält ihn aktuell)
			string label = st.IsBuildSite && !st.Site!.Abandoned ? ConstructionInfo.Tag(u, st) ?? st.Name : st.Name;
			var tag = Gfx.Label(ActorNames.Tagged(u, st.Owner, label), new Vector3(0, top + 2.5f, 0));   // Phase 29: „[UNI] Werft Vesta“
			root.AddChild(tag);
			_stations[st.Id].Label = tag; _stations[st.Id].LabelText = tag.Text;
			Targets.Add(new PickTarget("station", st.Id.Value, pos, st.Name));
			return;
		}
		// nur wenn selbst das Ersatzmodell fehlt (Ressourcen nicht importiert): kein Körper, nur Schild und Ziel
		_stations[st.Id] = new StationNode { Root = root, Top = 6f };
		root.AddChild(Gfx.Label(ActorNames.Tagged(u, st.Owner, st.Name), new Vector3(0, 6, 0)));
		Targets.Add(new PickTarget("station", st.Id.Value, pos, st.Name));
	}

	void BuildGate(Universe u, Gate g)
	{
		if (g.Wormhole) { BuildWormholeGate(u, g); return; }   // Wurmlöcher: Portal statt Tormodell
		var pos = new Vector3(g.Position.X, 0, g.Position.Y);
		var root = new Node3D { Position = pos };
		_root.AddChild(root);
		float labelY = 8f;
		if (BuildGateModel(u, g, root) is { } top) labelY = top + 2.5f;   // Tormodell (GateModels), sonst der alte Ring
		else
		{
			var ring = Gfx.Mesh(new TorusMesh { InnerRadius = 12, OuterRadius = 14 }, Gfx.Mat(new Color(0.2f, 0.7f, 1f), 3f), Vector3.Zero, root);
			ring.RotationDegrees = new Vector3(90, 0, 0);
			_gateRings.Add(ring);
			var core = Gfx.Mat(new Color(0.3f, 0.6f, 1f, 0.25f), 1f);
			core.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			Gfx.Mesh(new SphereMesh { Radius = 8, Height = 16 }, core, Vector3.Zero, root);
		}
		var target = u.Sectors[u.Gates[g.Target].Sector];
		// Runde 11: Schild wie die Stationen (feste Bildschirmgröße, HUD-Ausblendung über Labels()), mit Kürzel des Besitzers des Zielsektors
		string targetName = target.Owner.Value != 0 ? ActorNames.Tagged(u, target.Owner, target.Name) : target.Name;
		// Runde 17 (Handy-Test: „Jumpgate → …“ vom Tormodell angeschnitten): Torschilder immer vor dem Modell (ohne Tiefentest, höhere Zeichenreihenfolge)
		var name = Gfx.Label($"Jumpgate → {targetName}", new Vector3(0, labelY, 0));
		name.NoDepthTest = true; name.RenderPriority = 10;
		root.AddChild(name);
		// Phase 31: Zustandsschild unter dem Namen (beschädigt / außer Betrieb mit Reparaturfortschritt), sonst ausgeblendet
		var status = Gfx.Label("", new Vector3(0, labelY - 3f, 0));
		status.NoDepthTest = true; status.RenderPriority = 10;
		status.Visible = false;
		root.AddChild(status);
		_gateStatus[g.Id] = status;
		Gates.Add((g.Id, pos));
		Targets.Add(new PickTarget("gate", g.Id.Value, pos, $"Gate → {target.Name}"));
	}

	/// <summary>Phase 26: Zahl der angezeigten Wracks/Behälter (Selbsttest).</summary>
	public int WreckCount => _wrecks.Count;
	readonly Dictionary<int, Node3D> _wreckModels = new();
	/// <summary>Selbsttest: Modell eines angezeigten Wracks/Behälters (null = keins).</summary>
	public Node3D? TestWreckModel(int id) => _wreckModels.TryGetValue(id, out var m) ? m : null;
	/// <summary>Selbsttest: alle angezeigten Wrack-/Behälter-Ids.</summary>
	public IEnumerable<int> TestWreckIds => _wrecks.Keys;

	/// <summary>Modellrunde: Wracks drehen sich langsam (treiben), je Wrack eigene Achse aus der Id — nur Darstellung.</summary>
	public void TumbleWrecks(float delta)
	{
		foreach (var (id, m) in _wreckModels)
		{
			uint h = (uint)id * 2246822519u;
			var axis = new Vector3(((h & 255) / 255f) - 0.5f, 1f, (((h >> 8) & 255) / 255f) - 0.5f).Normalized();
			m.RotateObjectLocal(axis, delta * (0.04f + ((h >> 16) & 255) / 255f * 0.08f));
		}
	}

	/// <summary>
	/// Phase 26: gleicht Wracks (dunkle, schräg liegende Trümmer mit Beschriftung) und Frachtbehälter (kleine orange Kisten) mit den Core-Daten des Sektors ab.
	/// Keine Kollision (kein Hindernis), nur Darstellung.
	/// </summary>
	public void SyncWrecks(Universe u)
	{
		var live = new HashSet<int>();
		foreach (var w in u.Wrecks)
		{
			if (w.Sector != _sector) continue;
			// Gerätetest Phase 28: ein Wrack, aus dem nichts mehr zu holen ist (nur Schrott unter der Bergungsgrenze), wird nicht mehr gezeichnet — die Bucht sagt dann
			// „kein Wrack“, das Bild zeigte es weiter bis zum Ablauf der Frist
			bool useful = w.Cargo.Values.Any(v => v > 0.001f) || w.Modules.Exists(m => m.Condition >= u.Rules.SalvageMinCondition);
			if (!useful) continue;
			live.Add(w.Id);
			if (_wrecks.ContainsKey(w.Id)) continue;
			bool container = w.Kind == WreckKind.Container;
			var node = new Node3D { Name = $"Wreck{w.Id}", Position = new Vector3(w.Position.X, 0, w.Position.Y) };
			_root.AddChild(node);
			// Modellrunde: echte Modelle statt Kisten — Wracks aus geschnittenen Schiffsrümpfen (Größenklasse und Bruchbild aus Herkunft/Id), Behälter als Container/Tank
			float top = 3f;
			if (DebrisModels.CreateFor(u, w, out float t) is { } model) { node.AddChild(model); top = t + 1.5f; _wreckModels[w.Id] = model; }
			node.AddChild(Gfx.Label(container ? "Frachtbehälter" : "Wrack", new Vector3(0, top, 0)));
			_wrecks[w.Id] = node;
		}
		foreach (var id in _wrecks.Keys.Where(id => !live.Contains(id)).ToList())
		{
			_wrecks[id].QueueFree();
			_wrecks.Remove(id);
			_wreckModels.Remove(id);
		}
	}

	void BuildFieldMarker(Universe u, ResourceField f)
	{
		var label = Gfx.Label(u.AsteroidClasses.TryGetValue(f.ClassKey, out var cls) ? $"{cls.Name}-Gürtel" : "Rohstoffgürtel", new Vector3(f.Position.X, 4, f.Position.Y));
		_root.AddChild(label);
	}
}
