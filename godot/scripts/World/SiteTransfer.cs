using System.Collections.Generic;
using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// Materialübertragung an einer Baustelle (Handytest „Keine fertige Station – kein Andocken“): ein Ladestrahl vom liefernden Schiff (oder dem Greifer des Poliers)
/// zur Baustelle, auf dem Frachtkisten in einem Bogen wandern. Reine Ansicht — gestartet aus Core-Ereignissen (<c>ConstructionDelivered</c>) und der
/// Polier-Haltung (<c>BuilderWork</c>); nichts davon wirkt auf die Simulation. Der Strahl und die Kisten teilen Mesh und Materialien (kein Speicherwachstum).
/// </summary>
public partial class SiteTransfer : Node3D
{
	sealed class Stream
	{
		public Vector3 From, To;
		public double T0, Dur;
		public int Serial;
		public MeshInstance3D Beam = null!;
		public readonly List<MeshInstance3D> Crates = new();
	}

	static BoxMesh? _crateMesh;
	static CylinderMesh? _beamMesh;
	static StandardMaterial3D? _beamMat, _crateMatA, _crateMatB;
	readonly List<Stream> _streams = new();
	/// <summary>
	/// Spielzeit dieses Knotens (Summe der Bild-<c>delta</c>, Sekunden). Fehlerrunde: vorher Wanduhr — unter <c>--fixed-fps 60</c> laufen die Bilder schneller
	/// als Echtzeit, die Übertragung dauerte dann im Bildtakt mal kürzer, mal länger (Selbsttest-Stufe 330 flackerte).
	/// </summary>
	double _clock;

	/// <summary>Selbsttest: laufende Übertragungen.</summary>
	public int ActiveCount => _streams.Count;
	/// <summary>Selbsttest: Zahl der bisher gestarteten Übertragungen.</summary>
	public int Started { get; private set; }
	/// <summary>Selbsttest: laufende Übertragungen, die vor der <paramref name="serial"/>-ten gestartet wurden (spätere — etwa Polier-Pulse — zählen nicht).</summary>
	public int ActiveStartedBefore(int serial) { int n = 0; foreach (var s in _streams) if (s.Serial < serial) n++; return n; }
	/// <summary>Selbsttest: Zahl der Kisten, die in allen laufenden Übertragungen unterwegs sind.</summary>
	public int CrateCount { get { int n = 0; foreach (var s in _streams) n += s.Crates.Count; return n; } }

	/// <summary>Startet eine Übertragung <paramref name="from"/> → <paramref name="to"/> (Weltpunkte), <paramref name="crates"/> Kisten über <paramref name="seconds"/>.</summary>
	public void Add(Vector3 from, Vector3 to, float seconds, int crates)
	{
		if (_streams.Count >= 12) return;   // Gedränge an einer Baustelle: nicht mehr Knoten als nötig
		_crateMesh ??= new BoxMesh { Size = new Vector3(1.1f, 0.8f, 0.8f) };
		_beamMesh ??= new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 1f, RadialSegments = 6, Rings = 1 };
		_beamMat ??= new StandardMaterial3D
		{
			AlbedoColor = new Color(0.45f, 0.85f, 1f, 0.35f), EmissionEnabled = true, Emission = new Color(0.4f, 0.85f, 1f), EmissionEnergyMultiplier = 3f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
		};
		_crateMatA ??= Gfx.Mat(new Color(0.85f, 0.5f, 0.15f), 0.6f);
		_crateMatB ??= Gfx.Mat(new Color(0.6f, 0.65f, 0.7f), 0.4f);
		var st = new Stream { From = from, To = to, T0 = _clock, Dur = seconds, Serial = Started };
		st.Beam = new MeshInstance3D { Mesh = _beamMesh, MaterialOverride = _beamMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild(st.Beam);
		PlaceBeam(st.Beam, from, to, 1f);
		for (int i = 0; i < crates; i++)
		{
			var c = new MeshInstance3D { Mesh = _crateMesh, MaterialOverride = i % 2 == 0 ? _crateMatA : _crateMatB, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			AddChild(c);
			st.Crates.Add(c);
		}
		_streams.Add(st);
		Started++;
	}

	static void PlaceBeam(MeshInstance3D beam, Vector3 a, Vector3 b, float width)
	{
		var d = b - a;
		float len = d.Length();
		if (len < 0.01f) { beam.Visible = false; return; }
		beam.Visible = true;
		beam.Position = (a + b) * 0.5f;
		var up = d / len;
		var axis = Vector3.Up.Cross(up);
		beam.Basis = axis.LengthSquared() < 1e-6f ? Basis.Identity : new Basis(axis.Normalized(), Vector3.Up.AngleTo(up));
		beam.Scale = new Vector3(width, len, width);
	}

	public override void _Process(double delta)
	{
		_clock += delta;
		double now = _clock;
		for (int i = _streams.Count - 1; i >= 0; i--)
		{
			var s = _streams[i];
			double k = (now - s.T0) / s.Dur;
			if (k >= 1.0) { s.Beam.QueueFree(); foreach (var c in s.Crates) c.QueueFree(); _streams.RemoveAt(i); continue; }
			float fade = (float)Mathf.Min(Mathf.Min(k * 6.0, (1.0 - k) * 6.0), 1.0);   // Strahl blendet ein und aus
			PlaceBeam(s.Beam, s.From, s.To, Mathf.Max(0.05f, fade) * (0.8f + 0.2f * Mathf.Sin((float)now * 18f)));
			int n = s.Crates.Count;
			for (int j = 0; j < n; j++)
			{
				// Kisten laufen gestaffelt in der ersten Dreiviertelzeit los und brauchen je ein Drittel der Dauer für den Weg
				double t0 = 0.75 * j / System.Math.Max(1, n), tt = (k - t0) / 0.33;
				var c = s.Crates[j];
				if (tt < 0.0 || tt > 1.0) { c.Visible = false; continue; }
				float f = (float)tt;
				var p = s.From.Lerp(s.To, f);
				p.Y += 2.2f * Mathf.Sin(f * Mathf.Pi);   // Bogen
				c.Position = p;
				c.Rotation = new Vector3(0f, f * 3f + j, f * 2f);
				c.Scale = Vector3.One * (0.5f + 0.5f * Mathf.Sin(f * Mathf.Pi));
				c.Visible = true;
			}
		}
	}
}
