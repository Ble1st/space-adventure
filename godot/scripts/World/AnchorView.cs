using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Events;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;

namespace SpaceAdventure.World;

/// <summary>
/// Phase 32 (Runde 17): Ankertrossen der Kontaktschürfer im Spielersektor — nur Darstellung des Core-Zustands (<see cref="Ship.AnchorRock"/>,
/// <see cref="Ship.AnchorProgress"/>) und der Ereignisse <see cref="AnchorReleased"/>. Die Harpunen fliegen aus den <c>Harpoon_*</c>-Knoten des Modells (die
/// Spitze im Modell wird ausgeblendet) zum Einschlagpunkt auf der Felsoberfläche, die Trosse ist ein dünner Zylinder von der Mündung zur Spitze, gestrafft;
/// beim Lösen/Reißen schnappt sie zurück (Riss: Funken). Während des Abbaus: Abraumfahne am Kontaktpunkt und Stöße der Manövrierdüsen. Ohne Harpunenknoten
/// (eigene Modelle, Grundkörper) gehen zwei Trossen vom Bug aus. Handy: Linien, Spitzen und Partikel werden gepoolt (wenige Knoten).
/// </summary>
public partial class AnchorView : Node3D
{
	// Grafik (Anker): Trosse als durchhängende Röhre (ImmediateMesh, eine Zeichnung je Trosse), Harpunenkopf mit Schaft, Spitze und Widerhaken
	sealed class Tether { public MeshInstance3D Line = null!; public ImmediateMesh Rope = null!; public MeshInstance3D Head = null!; public bool Open; }
	sealed class Entry
	{
		public ShipId Ship; public int Rock; public float Thick = 1f;   // Runde 46: Seildicke nach Schiffsgröße
		public readonly List<Tether> Tethers = new();
		public CpuParticles3D Plume = null!, Puff = null!, Chunks = null!;
		public float Shown;                 // angezeigter Flugfortschritt 0..1 (folgt dem Core weich)
		public float Snap = -1f;            // ≥ 0: Zurückschnappen läuft (Sekunden)
		public bool Violent;
		public Vector3[] Muzzles = Array.Empty<Vector3>();
		public Vector3[] Impacts = Array.Empty<Vector3>();
		public List<Node3D> Hidden = new();
		public float PuffClock; public int PuffSide = 1;
		public bool Landed;                 // Grafik (Anker): Einschlag (Staub/Funken) einmal gezeigt
	}

	const float SnapSeconds = 0.35f, TetherRadius = 0.09f;
	/// <summary>Runde 44h: Spitzen stecken so tief in der Oberfläche (Anteil des Felsradius).</summary>
	public const float ImpactDepth = 0.97f;
	/// <summary>Runde 44h: zusätzliche Spreizung der Einschläge nach außen (Modellraum, mal Modellmaßstab).</summary>
	public const float AnchorSpread = 0.12f;
	/// <summary>Runde 46: Mindestlänge eines Ankerseils als Anteil der Schiffslänge (sonst verschwindet es an Walze/Fels großer Schürfer).</summary>
	public const float MinRopeShare = 0.2f;
	/// <summary>Runde 44h: Seile höchstens so lang (Anteil der Schiffslänge) — Selbsttest.</summary>
	public const float MaxRopeShare = 0.25f;
	readonly Dictionary<ShipId, Entry> _live = new();
	readonly List<Entry> _snapping = new();
	// Runde 43b: Modelle, deren Bohrer gerade im Fels steckt oder herausfährt (reine Ansicht)
	readonly HashSet<ShipVisual> _biting = new();
	readonly HashSet<ShipVisual> _bitTouched = new();
	readonly Stack<Tether> _tetherPool = new();
	readonly Stack<(CpuParticles3D Plume, CpuParticles3D Puff, CpuParticles3D Chunks)> _fxPool = new();
	static StandardMaterial3D? _lineMat, _headMat, _plumeMat, _puffMat, _chunkMat;
	static ArrayMesh? _headClosed, _headOpen;
	/// <summary>Grafik (Anker): Durchhang der Trosse (Anteil der Länge) — straff gehalten, locker im Flug und beim Zurückschnappen.</summary>
	public const float SagHeld = 0.025f, SagFlying = 0.16f, SagSnap = 0.12f;
	/// <summary>Selbsttest: Zahl der gezeigten Einschläge (Staub/Funken).</summary>
	public int Landings { get; private set; }
	/// <summary>Selbsttest: geöffnete Widerhaken (gehaltene Anker).</summary>
	public int OpenClaws => _live.Values.Sum(e => e.Tethers.Count(t => t.Open && t.Head.Visible));

	/// <summary>Effekte für Funken beim Riss (setzt Main).</summary>
	public Fx? Fx { get; set; }

	// ── Selbsttest ──
	public int ActiveCount => _live.Count;
	public int SnappingCount => _snapping.Count;
	public int VisibleTethers => _live.Values.Sum(e => e.Tethers.Count(t => t.Line.Visible));
	public IReadOnlyList<Vector3> MuzzlesOf(ShipId id) => _live.TryGetValue(id, out var e) ? e.Muzzles : Array.Empty<Vector3>();
	public IReadOnlyList<Vector3> TipsOf(ShipId id) => _live.TryGetValue(id, out var e) ? e.Tethers.Select(t => t.Head.GlobalPosition).ToList() : Array.Empty<Vector3>();
	public bool HarpoonsHidden(ShipId id) => _live.TryGetValue(id, out var e) && e.Hidden.Count > 0 && e.Hidden.All(h => !h.Visible);
	public bool PlumeOn(ShipId id) => _live.TryGetValue(id, out var e) && e.Plume.Emitting;
	/// <summary>Runde 43: Brocken-Partikel am Bohrpunkt aktiv (Selbsttest).</summary>
	public bool ChunksOn(ShipId id) => _live.TryGetValue(id, out var e) && e.Chunks.Emitting;
	/// <summary>Runde 43: längste sichtbare Trosse des Schiffs (Selbsttest: Seillänge).</summary>
	public float RopeLength(ShipId id)
	{
		if (!_live.TryGetValue(id, out var e)) return 0f;
		float m = 0f;
		for (int t = 0; t < e.Tethers.Count && t < e.Muzzles.Length; t++)
			m = Mathf.Max(m, e.Muzzles[t].DistanceTo(e.Tethers[t].Head.GlobalPosition));
		return m;
	}
	public int TotalNodes => GetChildCount();

	/// <summary>Sektorwechsel/neue Sitzung: alles in den Pool.</summary>
	public void Clear()
	{
		foreach (var e in _live.Values.Concat(_snapping).ToList()) Recycle(e);
		_live.Clear(); _snapping.Clear();
		foreach (var v in _biting) if (GodotObject.IsInstanceValid(v.Root)) v.ResetBite();
		_biting.Clear();
	}

	/// <summary>Core meldet Lösen/Reißen: die Trossen schnappen zurück.</summary>
	public void OnReleased(AnchorReleased ar)
	{
		if (!_live.Remove(ar.Ship, out var e)) return;
		e.Snap = 0f;
		e.Violent = ar.Reason is "thrust" or "turn" or "impact" or "hit" or "split" or "combat" or "lost_contact";
		e.Plume.Emitting = false; e.Puff.Emitting = false; e.Chunks.Emitting = false;
		if (e.Violent && Fx is { } fx) foreach (var p in e.Impacts) fx.Burst(p, new Color(1f, 0.75f, 0.3f), 8, 9f, 0.4f);
		_snapping.Add(e);
	}

	/// <summary>Je Bild: Trossen aller verankerten Schiffe im Spielersektor nach dem Core-Zustand.</summary>
	public void Update(Universe u, Func<ShipId, (ShipVisual? Visual, Node3D Body)?> bodyOf, float delta)
	{
		var sector = u.Sectors[u.PlayerSector];
		var seen = new HashSet<ShipId>();
		_bitTouched.Clear();
		foreach (var id in u.Tracker.ParkedIn(u.PlayerSector).Append(u.PlayerShip).Distinct())
		{
			if (!u.Ships.TryGetValue(id, out var ship) || ship.AnchorRock == 0 || ship.Sector != u.PlayerSector || ship.Transit is not null) continue;
			if (sector.Asteroids.FirstOrDefault(a => a.Id == ship.AnchorRock) is not { } rock) continue;
			if (bodyOf(id) is not { } body) continue;
			seen.Add(id);
			if (!_live.TryGetValue(id, out var e) || e.Rock != rock.Id)
			{
				if (e is not null) { _live.Remove(id); e.Snap = 0f; _snapping.Add(e); }
				e = Take(id, rock.Id, body.Visual);
				_live[id] = e;
			}
			UpdateEntry(u, e, ship, rock, body, delta);
		}
		foreach (var id in _live.Keys.Where(k => !seen.Contains(k)).ToList())
		{
			var e = _live[id]; _live.Remove(id);
			e.Snap = 0f; e.Plume.Emitting = false; e.Puff.Emitting = false; e.Chunks.Emitting = false;
			_snapping.Add(e);
		}
		for (int i = _snapping.Count - 1; i >= 0; i--)
		{
			var e = _snapping[i];
			e.Snap += delta;
			float k = Mathf.Clamp(e.Snap / SnapSeconds, 0f, 1f);
			var muzzles = bodyOf(e.Ship) is { } b ? Muzzles(b.Visual, b.Body, e.Tethers.Count) : e.Muzzles;
			for (int t = 0; t < e.Tethers.Count; t++)
			{
				var a = t < muzzles.Length ? muzzles[t] : e.Muzzles[Math.Min(t, e.Muzzles.Length - 1)];
				var tip = e.Impacts[t].Lerp(a, 1f - (1f - k) * (1f - k));   // schnappt schnell zurück
				Place(e.Tethers[t], a, tip, e.Thick, SagSnap * (1f - k), false);
			}
			if (k >= 1f) { _snapping.RemoveAt(i); Recycle(e); }
		}
		// Runde 43b: Bohrer ohne laufenden Abbau fahren weich wieder heraus
		foreach (var v in _biting.ToList())
		{
			if (!GodotObject.IsInstanceValid(v.Root)) { _biting.Remove(v); continue; }
			if (_bitTouched.Contains(v)) continue;
			v.AnimateBite(false, delta);
			if (v.BiteShown <= 0f) _biting.Remove(v);
		}
	}

	void UpdateEntry(Universe u, Entry e, Ship ship, Asteroid rock, (ShipVisual? Visual, Node3D Body) body, float delta)
	{
		var center = new Vector3(rock.Position.X, 0f, rock.Position.Y);
		var state = MiningAnchor.State(u, ship);
		float want = state == AnchorState.Held ? 1f : Mathf.Clamp(ship.AnchorProgress / Mathf.Max(1, u.Rules.AnchorTicks) * 1.4f, 0f, 1f);
		e.Shown = Mathf.MoveToward(e.Shown, want, delta * 2.5f);
		bool mining = state == AnchorState.Held && e.Shown >= 0.99f;
		// Runde 43b: Anker halten und Abbau läuft → Bohrer fährt sichtbar etwas in den Fels (Modell nach vorn, Schiffsposition unverändert)
		if (body.Visual is { } bv)
		{
			bv.AnimateBite(mining, delta);
			_biting.Add(bv); _bitTouched.Add(bv);
		}
		e.Muzzles = Muzzles(body.Visual, body.Body, e.Tethers.Count);
		if (e.Impacts.Length != e.Tethers.Count) e.Impacts = new Vector3[e.Tethers.Count];
		// Runde 46: die Harpune fliegt aus der Werfermündung in Werferrichtung und schlägt dort in den Fels ein (Strahl gegen die Felskugel);
		// verfehlt der Strahl den Fels, trifft sie den nächsten Oberflächenpunkt — Seil und Werfer bleiben so sichtbar verbunden
		var dirs = HarpoonDirs(body.Visual, body.Body, e.Tethers.Count);
		if (e.Impacts.Length != e.Tethers.Count) e.Impacts = new Vector3[e.Tethers.Count];
		float rr = rock.Radius * ImpactDepth;
		float minLen = MinRopeShare * 2f * (body.Visual is { } mv ? mv.Root.Scale.X : ShipModels.BaseHalfLength);
		for (int t = 0; t < e.Tethers.Count; t++)
		{
			var o = e.Muzzles[t]; var dvec = dirs[t];
			var oc = o - center;
			float bq = oc.Dot(dvec), cq = oc.LengthSquared() - rr * rr, disc = bq * bq - cq;
			if (disc >= 0f && -bq - Mathf.Sqrt(disc) > 0f) e.Impacts[t] = o + dvec * (-bq - Mathf.Sqrt(disc));
			else { var dd = o - center; e.Impacts[t] = center + (dd.LengthSquared() < 1e-4f ? Vector3.Back : dd.Normalized()) * rr; }
			// Runde 46 (Maulwurf: Werfer liegen direkt an der Walze am Fels — Seile kaum sichtbar): Mindestlänge nach Schiffsgröße; die Harpune fliegt
			// dann weiter in Werferrichtung und seitlich nach außen und trifft die Felsoberfläche dort (oben/seitlich gut sichtbar)
			if (e.Impacts[t].DistanceTo(o) < minLen)
			{
				var outward = o - center; outward -= dvec * outward.Dot(dvec);
				var aimAt = o + dvec * minLen + (outward.LengthSquared() > 1e-6f ? outward.Normalized() : Vector3.Up) * (0.6f * minLen);
				var w = aimAt - center;
				e.Impacts[t] = center + (w.LengthSquared() < 1e-4f ? Vector3.Up : w.Normalized()) * rr;
			}
		}
		e.Thick = Thickness(body.Visual);
		// Grafik (Anker): im Flug hängt die Trosse durch (strafft sich zum Einschlag), gehalten fast gerade; Widerhaken öffnen beim Einschlag
		bool held = e.Shown >= 0.99f;
		float sag = held ? SagHeld : Mathf.Lerp(SagFlying, SagHeld, e.Shown * e.Shown);
		for (int t = 0; t < e.Tethers.Count; t++) Place(e.Tethers[t], e.Muzzles[t], e.Muzzles[t].Lerp(e.Impacts[t], e.Shown), e.Thick, sag, held);
		if (held && !e.Landed)
		{
			e.Landed = true;
			Landings++;
			if (Fx is { } fx) foreach (var p in e.Impacts) { fx.Burst(p, new Color(0.55f, 0.5f, 0.44f), 10, 3.5f, 0.9f); fx.Burst(p, new Color(1f, 0.75f, 0.35f), 5, 8f, 0.25f); }
		}
		// Abbau: Abraumfahne am Kontaktpunkt (nach hinten-seitlich weg vom Schiff), Stöße der Manövrierdüsen gegen die Werkzeugdrehung
		var shipPos = body.Body.GlobalPosition;
		var toShip = (shipPos - center); toShip.Y = 0f;
		var n = toShip.LengthSquared() < 1e-4f ? Vector3.Back : toShip.Normalized();
		var side = new Vector3(-n.Z, 0f, n.X);
		// Runde 19: die Abraumfahne tritt seitlich neben dem Werkzeug aus und zieht flach weg — das Werkzeug (und seine Drehmarke) bleibt sichtbar
		e.Plume.GlobalPosition = center + n * rock.Radius + side * 2.2f + Vector3.Up * 0.2f;
		e.Plume.Direction = (side * 1f + Vector3.Up * 0.25f - n * 0.15f).Normalized();
		if (e.Plume.Emitting != mining) e.Plume.Emitting = mining;
		// Runde 43: abfallende Brocken/Splitter am Bohrpunkt — fallen ab und treiben weg (reine Ansicht, der Fels bleibt ganz)
		e.Chunks.GlobalPosition = center + n * rock.Radius * 0.98f + side * 1.2f;
		e.Chunks.Direction = (side * 0.9f + Vector3.Up * 0.35f - n * 0.2f).Normalized();
		if (e.Chunks.Emitting != mining) e.Chunks.Emitting = mining;
		e.PuffClock -= delta;
		if (mining && e.PuffClock <= 0f)
		{
			e.PuffClock = 0.45f + 0.1f * (ship.Id.Value % 3);
			e.PuffSide = -e.PuffSide;
			e.Puff.GlobalPosition = shipPos + side * (1.4f * e.PuffSide) + Vector3.Up * 0.3f;
			e.Puff.Direction = side * e.PuffSide;
			e.Puff.Restart();
		}
		if (!mining && e.Puff.Emitting) e.Puff.Emitting = false;
		if (mining && body.Visual is { } v) v.SetEngine(0.35f);   // leichtes Triebwerksglühen gegen den Zug
	}

	/// <summary>
	/// Mündungen in Weltkoordinaten: Harpunenknoten — Runde 43 liegt ein Knoten innen im Bohrerbereich (z. B. mittlerer Werfer hinter dem Werkzeug),
	/// wird er radial auf die Flanke geschoben, damit die Trossen außen am Bohrer entlang zur Felsoberfläche laufen; Runde 44h: längs liegt der Start
	/// nahe am Bug (<see cref="ShipVisual.AnchorStart"/>), nicht an der Werfermündung in der Rumpfmitte. Ohne Harpunenknoten zwei
	/// Punkte an den Bugflanken des Grundkörpers.
	/// </summary>
	static Vector3[] Muzzles(ShipVisual? v, Node3D body, int count)
	{
		var list = new Vector3[count];
		if (v is { Harpoons.Count: > 0 } && v.Root.IsInsideTree())
		{
			for (int i = 0; i < count; i++)
			{
				var h = v.Harpoons[Math.Min(i, v.Harpoons.Count - 1)];
				var local = v.AnchorStart(v.LocalOf(h), i);   // Runde 44h: nahe am Bug an der Flanke
				list[i] = v.Root.GlobalTransform * local;
			}
			return list;
		}
		var tr = body.GlobalTransform;
		for (int i = 0; i < count; i++) list[i] = tr * new Vector3(i % 2 == 0 ? 1.3f : -1.3f, 0.2f, -1.6f);
		return list;
	}

	/// <summary>Runde 46: Schussrichtung je Harpune in Weltkoordinaten (lokal −Z des Harpunenknotens); ohne Knoten der Bug.</summary>
	static Vector3[] HarpoonDirs(ShipVisual? v, Node3D body, int count)
	{
		var list = new Vector3[count];
		for (int i = 0; i < count; i++)
		{
			var basis = v is { Harpoons.Count: > 0 } && v.Root.IsInsideTree() ? v.Harpoons[Math.Min(i, v.Harpoons.Count - 1)].GlobalTransform.Basis : body.GlobalTransform.Basis;
			var d = -basis.Z;   // Runde 46: echte Werferrichtung (auch schräg nach oben/unten) — beim Maulwurf liegen die Werfer an der Walze, flach blieben die Seile unsichtbar
			list[i] = d.LengthSquared() < 1e-6f ? -body.GlobalTransform.Basis.Z.Normalized() : d.Normalized();
		}
		return list;
	}

	/// <summary>Runde 46 (Gerätetest: beim Maulwurf keine Anker zu sehen): Seildicke und Harpunenkopf wachsen mit der Schiffsgröße (S = 1).</summary>
	static float Thickness(ShipVisual? v) => v is null ? 1f : Mathf.Max(1f, v.Root.Scale.X / ShipModels.BaseHalfLength);

	/// <summary>
	/// Grafik (Anker): Trosse von <paramref name="a"/> (Werfermündung) zum Harpunenkopf bei <paramref name="b"/> als Röhre entlang einer durchhängenden Kurve
	/// (quadratische Bézierkurve, Mittelpunkt um <paramref name="sag"/> × Länge nach unten versetzt); der Kopf zeigt in Flugrichtung, Widerhaken offen,
	/// wenn der Anker hält. Die Seillänge für die Prüfungen bleibt der gerade Abstand Mündung → Kopf.
	/// </summary>
	void Place(Tether t, Vector3 a, Vector3 b, float thick = 1f, float sag = SagHeld, bool open = false)
	{
		var d = b - a;
		float len = d.Length();
		t.Line.Visible = len > 0.05f;
		t.Head.Visible = len > 0.05f;
		if (len <= 0.05f) return;
		var y = d / len;
		var q = Mathf.Abs(y.Dot(Vector3.Up)) > 0.9999f ? (y.Y > 0 ? Quaternion.Identity : new Quaternion(Vector3.Right, Mathf.Pi)) : new Quaternion(Vector3.Up, y);
		if (t.Open != open) { t.Open = open; t.Head.Mesh = open ? _headOpen : _headClosed; }
		t.Head.GlobalTransform = new Transform3D(new Basis(q) * Basis.FromScale(new Vector3(thick, thick, thick)), b);
		// Röhre: Seil endet am Schaftende des Kopfes (Kopflänge 0,9 × Dicke hinter der Spitze)
		var end = b - y * Mathf.Min(0.9f * thick, len * 0.5f);
		var mid = (a + end) * 0.5f + Vector3.Down * (sag * len);
		BuildRope(t.Rope, a, mid, end, TetherRadius * thick);
		t.Line.GlobalTransform = Transform3D.Identity;
	}

	const int RopeSegments = 8, RopeSides = 4;
	static readonly Vector3[] _ring = new Vector3[RopeSides];

	void BuildRope(ImmediateMesh m, Vector3 p0, Vector3 p1, Vector3 p2, float r)
	{
		m.ClearSurfaces();
		m.SurfaceBegin(Mesh.PrimitiveType.Triangles, _lineMat);
		Vector3 At(float s) { float u = 1f - s; return u * u * p0 + 2f * u * s * p1 + s * s * p2; }
		Vector3 Tan(float s) { var tv = 2f * (1f - s) * (p1 - p0) + 2f * s * (p2 - p1); return tv.LengthSquared() < 1e-8f ? Vector3.Forward : tv.Normalized(); }
		Vector3 prevC = At(0f); var prevT = Tan(0f);
		var side = prevT.Cross(Vector3.Up); if (side.LengthSquared() < 1e-6f) side = prevT.Cross(Vector3.Right); side = side.Normalized();
		Span<Vector3> prev = stackalloc Vector3[RopeSides], cur = stackalloc Vector3[RopeSides];
		Span<Vector3> prevN = stackalloc Vector3[RopeSides], curN = stackalloc Vector3[RopeSides];
		void Ring(Vector3 c, Vector3 tg, Span<Vector3> pts, Span<Vector3> nrm)
		{
			var sd = tg.Cross(Vector3.Up); if (sd.LengthSquared() < 1e-6f) sd = tg.Cross(Vector3.Right); sd = sd.Normalized();
			var up = sd.Cross(tg).Normalized();
			for (int k = 0; k < RopeSides; k++)
			{
				float ang = k * Mathf.Tau / RopeSides;
				var n = sd * Mathf.Cos(ang) + up * Mathf.Sin(ang);
				nrm[k] = n; pts[k] = c + n * r;
			}
		}
		Ring(prevC, prevT, prev, prevN);
		for (int i = 1; i <= RopeSegments; i++)
		{
			float s = i / (float)RopeSegments;
			Ring(At(s), Tan(s), cur, curN);
			for (int k = 0; k < RopeSides; k++)
			{
				int k2 = (k + 1) % RopeSides;
				// zwei Dreiecke je Seitenfläche (Uhrzeigersinn = Vorderseite)
				m.SurfaceSetNormal(prevN[k]); m.SurfaceAddVertex(prev[k]);
				m.SurfaceSetNormal(curN[k]); m.SurfaceAddVertex(cur[k]);
				m.SurfaceSetNormal(curN[k2]); m.SurfaceAddVertex(cur[k2]);
				m.SurfaceSetNormal(prevN[k]); m.SurfaceAddVertex(prev[k]);
				m.SurfaceSetNormal(curN[k2]); m.SurfaceAddVertex(cur[k2]);
				m.SurfaceSetNormal(prevN[k2]); m.SurfaceAddVertex(prev[k2]);
			}
			cur.CopyTo(prev); curN.CopyTo(prevN);
		}
		m.SurfaceEnd();
	}

	/// <summary>Grafik (Anker): Harpunenkopf (+Y = Flugrichtung, Ursprung an der Spitze) — Schaft, Spitze, drei Widerhaken; offen = abgespreizt (Kralle im Fels).</summary>
	static ArrayMesh HeadMesh(bool open)
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		int baseIdx = 0;
		void Add(Mesh m, Transform3D tr)
		{
			var tmp = new SurfaceTool(); tmp.CreateFrom(m, 0);
			var arr = tmp.CommitToArrays();
			var vs = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
			var ns = arr[(int)Mesh.ArrayType.Normal].AsVector3Array();
			var ix = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
			for (int i = 0; i < vs.Length; i++) { st.SetNormal((tr.Basis * ns[i]).Normalized()); st.AddVertex(tr * vs[i]); }
			foreach (var i in ix) st.AddIndex(baseIdx + i);
			baseIdx += vs.Length;
		}
		// Spitze (Kegel), Schaft dahinter
		Add(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.13f, Height = 0.32f, RadialSegments = 6, Rings = 1 }, new Transform3D(Basis.Identity, new Vector3(0f, -0.16f, 0f)));
		Add(new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.05f, Height = 0.6f, RadialSegments = 6, Rings = 1 }, new Transform3D(Basis.Identity, new Vector3(0f, -0.6f, 0f)));
		// Widerhaken: nach hinten gerichtete Zinken am Kegelfuß; offen weiter abgespreizt
		float spread = open ? 0.95f : 0.35f;
		for (int k = 0; k < 3; k++)
		{
			var around = new Basis(Vector3.Up, k * Mathf.Tau / 3f);
			var tilt = new Basis(Vector3.Right, Mathf.Pi - spread);   // zeigt nach hinten-außen
			var b = around * tilt;
			Add(new BoxMesh { Size = new Vector3(0.05f, 0.26f, 0.035f) }, new Transform3D(b, around * new Vector3(0f, -0.3f, 0.08f) + b * new Vector3(0f, 0.13f, 0f)));
		}
		return st.Commit();
	}

	Entry Take(ShipId id, int rock, ShipVisual? vis)
	{
		int count = vis is { Harpoons.Count: > 0 } ? vis.Harpoons.Count : 2;
		var e = new Entry { Ship = id, Rock = rock, Landed = false };
		for (int i = 0; i < count; i++) e.Tethers.Add(_tetherPool.Count > 0 ? _tetherPool.Pop() : NewTether());
		var fx = _fxPool.Count > 0 ? _fxPool.Pop() : NewFx();
		e.Plume = fx.Plume; e.Puff = fx.Puff; e.Chunks = fx.Chunks;
		if (vis is not null) foreach (var h in vis.Harpoons) { h.Visible = false; e.Hidden.Add(h); }
		return e;
	}

	void Recycle(Entry e)
	{
		foreach (var t in e.Tethers) { t.Line.Visible = false; t.Head.Visible = false; t.Open = false; t.Head.Mesh = _headClosed; _tetherPool.Push(t); }
		e.Tethers.Clear();
		foreach (var h in e.Hidden) if (IsInstanceValid(h)) h.Visible = true;
		e.Hidden.Clear();
		e.Plume.Emitting = false; e.Puff.Emitting = false; e.Chunks.Emitting = false;
		_fxPool.Push((e.Plume, e.Puff, e.Chunks));
	}

	Tether NewTether()
	{
		if (_lineMat is null) { _lineMat = Gfx.Mat(new Color(0.82f, 0.84f, 0.86f), 0.45f, 0.5f); /* helles Stahlseil, gegen dunklen Fels sichtbar */ _lineMat.CullMode = BaseMaterial3D.CullModeEnum.Disabled; }
		_headMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.58f, 0.52f, 0.46f), Metallic = 0.85f, Roughness = 0.4f, EmissionEnabled = true, Emission = new Color(1f, 0.5f, 0.15f), EmissionEnergyMultiplier = 0.08f };   // Stahl mit leichtem Warnschimmer
		_headClosed ??= HeadMesh(false);
		_headOpen ??= HeadMesh(true);
		var rope = new ImmediateMesh();
		var line = new MeshInstance3D { Mesh = rope, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
		var head = new MeshInstance3D { Mesh = _headClosed, MaterialOverride = _headMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
		AddChild(line); AddChild(head);
		return new Tether { Line = line, Rope = rope, Head = head };
	}

	(CpuParticles3D Plume, CpuParticles3D Puff, CpuParticles3D Chunks) NewFx()
	{
		_plumeMat ??= Gfx.Mat(new Color(0.62f, 0.55f, 0.48f), 0.4f, 0f);
		_puffMat ??= Gfx.Mat(new Color(0.75f, 0.9f, 1f), 2.5f, 0f);
		_chunkMat ??= Gfx.Mat(new Color(0.5f, 0.44f, 0.38f), 0.5f, 0.3f);   // Runde 43: abfallende Brocken in Felsfarbe
		var plume = new CpuParticles3D
		{
			Amount = 14, Lifetime = 1.1f, Emitting = false, LocalCoords = false, Spread = 25f, Gravity = Vector3.Zero,
			InitialVelocityMin = 3f, InitialVelocityMax = 7f, ScaleAmountMin = 0.3f, ScaleAmountMax = 0.9f, Direction = Vector3.Up,
			Mesh = new BoxMesh { Size = new Vector3(0.35f, 0.35f, 0.35f) }, MaterialOverride = _plumeMat,
		};
		var puff = new CpuParticles3D
		{
			Amount = 6, Lifetime = 0.3f, OneShot = true, Explosiveness = 0.9f, Emitting = false, LocalCoords = false, Spread = 12f, Gravity = Vector3.Zero,
			InitialVelocityMin = 5f, InitialVelocityMax = 9f, ScaleAmountMin = 0.3f, ScaleAmountMax = 0.6f, Direction = Vector3.Right,
			Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 5, Rings = 2 }, MaterialOverride = _puffMat,
		};
		// Runde 43: Brocken/Splitter am Bohrpunkt — kurze Flugbahn, fallen ab (leichter Zug nach unten) und treiben seitlich weg
		var chunks = new CpuParticles3D
		{
			Amount = 9, Lifetime = 1.25f, Emitting = false, LocalCoords = false, Spread = 32f, Gravity = new Vector3(0f, -2.2f, 0f),
			InitialVelocityMin = 2f, InitialVelocityMax = 5f, ScaleAmountMin = 0.35f, ScaleAmountMax = 0.8f, Direction = Vector3.Right,
			Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.4f, 0.5f) }, MaterialOverride = _chunkMat,
		};
		AddChild(plume); AddChild(puff); AddChild(chunks);
		return (plume, puff, chunks);
	}
}
