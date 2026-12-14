using System;
using System.Collections.Generic;
using Godot;
using SpaceSim.Core.Model;

namespace SpaceAdventure.World;

/// <summary>
/// Phase 24: zeichnet die Schüsse der NPC-Gefechte im Spielersektor als kurze Linien vom Schützen zum Ziel (wie die Laserblitze der NPC-Miner). Enthält keine
/// Kampflogik: jeder Strahl stammt aus einem <c>ShotFired</c>-Ereignis der Simulation (Treffer am Ziel, Fehlschuss knapp daneben; Energie rot, kinetisch gelb).
/// </summary>
public partial class CombatView : Node3D
{
	const double FlashSeconds = 0.18;
	/// <summary>Obergrenze der Anzeigeflugzeit eines Strahls (1000 m ÷ 450 m/s ≈ 2,2 s Leuchtspur); der echte Wert folgt beim ersten Zeichnen.</summary>
	const double MaxFlight = 2.5;
	static readonly Color EnergyColor = new(1f, 0.25f, 0.2f);
	static readonly Color KineticColor = new(1f, 0.85f, 0.35f);

	sealed class Beam { public Node3D Pivot = null!; public MeshInstance3D? Flash, Impact; public ShipId Shooter, Target; public Vector3? FromFixed, ToFixed; public Vector3 Miss; public double Until, Start; public bool Hit, Sized, Tracer; public int Slot = -1; public StationId FromStation; }
	readonly List<Beam> _beams = new();
	/// <summary>Fernkampf (AP 2): Abstand der Kamera zum Schiff (Main setzt ihn je Bild) — Strahlbreite, Treffereffekte und Raketen wachsen mit ihm mit (höchstens ×6).</summary>
	public float CameraDistance { get; set; } = SpaceSim.Core.Flight.OrbitCamera.DefaultDistance;
	float EffectScale => SpaceSim.Core.Flight.LongRangeView.EffectScale(CameraDistance);
	/// <summary>Selbsttest: Strahlen im Wachsen (Spitze noch nicht am Ziel) beim letzten Zeichnen.</summary>
	public int GrowingBeams { get; private set; }
	/// <summary>Selbsttest: Einschläge, die gerade gezeigt werden.</summary>
	public int ImpactsShown { get; private set; }
	/// <summary>Selbsttest: kleinster Anteil der Spitze unter den gezeigten Strahlen (1 = alle angekommen).</summary>
	public float MinTipFraction { get; private set; } = 1f;
	// Grafik-Varianten (docs/GRAFIK.md): Leuchtstärke der Strahlen je Variante (A: 3 wie bisher)
	readonly Material _energy = Gfx.Mat(EnergyColor, GfxVariant.P.BeamEnergy), _kinetic = Gfx.Mat(KineticColor, GfxVariant.P.BeamEnergy), _missile = Gfx.Mat(MissileColor, 4f);
	readonly Material _flash = GlowMat(new Color(1f, 0.9f, 0.7f), 6f);
	static readonly Color MissileColor = new(1f, 0.45f, 0.65f);
	readonly List<Node3D> _missiles = new();

	/// <summary>Runde 11: Anteil der Flugzeit, in dem die Rakete aus dem Schacht steigt, und die Steighöhe.</summary>
	const float LaunchShare = 0.18f, LaunchRise = 4f;
	/// <summary>Selbsttest: Mündung (Schacht/Werfer) der zuletzt gezeichneten Rakete mit bekanntem Slot.</summary>
	public Vector3? LastMissileStart { get; private set; }
	/// <summary>Selbsttest: Schütze und Slot der Rakete zu <see cref="LastMissileStart"/>.</summary>
	public (ShipId Shooter, int Slot) LastMissileSlot { get; private set; }
	/// <summary>Selbsttest: letzte Raketenmündung je Schütze (Slot, Mündung).</summary>
	public readonly System.Collections.Generic.Dictionary<ShipId, (int Slot, Vector3 At)> MissileStarts = new();

	/// <summary>Phase 28: Zahl der zuletzt gezeigten Raketen im Flug (Selbsttest).</summary>
	public int MissilesShown { get; private set; }

	/// <summary>Zahl der gezeichneten Schüsse seit dem letzten Zurücksetzen (Selbsttest).</summary>
	public int ShotsSeen { get; private set; }

	/// <summary>Ein Schuss der Simulation (im Spielersektor): Strahl für kurze Zeit.</summary>
	public void Shot(ShipId shooter, ShipId target, DamageType type, bool hit, double now, int seed) => Shot(shooter, target, null, null, type, hit, now, seed);

	/// <summary>Phase 28: Schuss mit festem Start- oder Endpunkt (Stationsgeschütz bzw. Schuss auf eine Station).</summary>
	public void Shot(ShipId shooter, ShipId target, Vector3? fromFixed, Vector3? toFixed, DamageType type, bool hit, double now, int seed) =>
		Shot(shooter, -1, default, -1, target, fromFixed, toFixed, type, hit, now, seed);

	/// <summary>Runde 11: Schuss aus einer sichtbaren Stellung — Schiffsslot <paramref name="slot"/> bzw. Stationsgeschütz <paramref name="gun"/> (Mündung über
	/// <see cref="MuzzleOf"/>/<see cref="StationMuzzleOf"/>, ohne Stellung die Mitte).</summary>
	public void Shot(ShipId shooter, int slot, StationId fromStation, int gun, ShipId target, Vector3? fromFixed, Vector3? toFixed, DamageType type, bool hit, double now, int seed)
	{
		ShotsSeen++;
		Beam? beam = null;
		foreach (var b in _beams) if (now >= b.Until) { beam = b; break; }
		if (beam is null)
		{
			beam = new Beam { Pivot = MakeBeam() };
			if (GfxVariant.P.MuzzleFlash > 0f) { beam.Flash = Blob(_flash); beam.Impact = Blob(_flash); }
			_beams.Add(beam);
		}
		beam.Shooter = shooter; beam.Target = target; beam.FromFixed = fromFixed; beam.ToFixed = toFixed; beam.Hit = hit; beam.Start = now; beam.Sized = false; beam.Tracer = type == DamageType.Kinetic; beam.Until = now + FlashSeconds + MaxFlight;
		beam.Slot = fromStation.Value != 0 ? gun : slot; beam.FromStation = fromStation;
		float a = (seed % 360) * Mathf.Pi / 180f;
		beam.Miss = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 4f;   // Fehlschuss: knapp am Ziel vorbei (nur Darstellung)
		beam.Pivot.GetChild<MeshInstance3D>(0).MaterialOverride = type == DamageType.Energy ? _energy : type == DamageType.Explosive ? _missile : _kinetic;
	}

	/// <summary>Grafik-Varianten: leuchtendes, unbeleuchtetes Material für Blitze.</summary>
	static StandardMaterial3D GlowMat(Color c, float energy) => new()
	{
		AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy,
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
	};

	MeshInstance3D Blob(Material mat)
	{
		var mi = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4 }, MaterialOverride = mat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild(mi);
		return mi;
	}

	// Grafik-Varianten B/C: getroffener Schildsektor leuchtet kurz auf (flache Schale auf der Seite des Schützen)
	sealed class ShieldFx { public MeshInstance3D Node = null!; public StandardMaterial3D Mat = null!; public ShipId Target, Shooter; public double Until; }
	readonly List<ShieldFx> _shields = new();
	const double ShieldSeconds = 0.32;
	static readonly Color ShieldColor = new(0.35f, 0.75f, 1f);
	/// <summary>Grafik-Varianten: halbe Schiffslänge eines Schiffs (Größe der Schildschale); Main setzt sie.</summary>
	public System.Func<ShipId, float>? RadiusOf;
	/// <summary>Selbsttest/Fotos: Zahl der gezeigten Schildblitze.</summary>
	public int ShieldFlashes { get; private set; }

	/// <summary>Grafik-Varianten B/C: Schildtreffer an <paramref name="target"/> aus Richtung <paramref name="shooter"/>.</summary>
	public void ShieldHit(ShipId shooter, ShipId target, double now)
	{
		if (!GfxVariant.P.ShieldFlash) return;
		ShieldFx? fx = null;
		foreach (var f in _shields) if (now >= f.Until) { fx = f; break; }
		if (fx is null)
		{
			var mat = GlowMat(ShieldColor, 2.5f);
			mat.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
			mat.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
			fx = new ShieldFx { Mat = mat, Node = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16, Rings = 8, IsHemisphere = true }, MaterialOverride = mat, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } };
			AddChild(fx.Node);
			_shields.Add(fx);
		}
		fx.Target = target; fx.Shooter = shooter; fx.Until = now + ShieldSeconds;
		ShieldFlashes++;
	}

	Node3D MakeBeam()
	{
		var pivot = new Node3D { Visible = false };
		float w = 0.12f * GfxVariant.P.BeamWidth;   // Grafik-Varianten: breitere Strahlen (A: 0,12)
		var cyl = Gfx.Mesh(new CylinderMesh { TopRadius = w, BottomRadius = w, Height = 1f, RadialSegments = 6 }, _energy, Vector3.Zero, pivot);
		cyl.RotationDegrees = new Vector3(90, 0, 0);
		AddChild(pivot);
		return pivot;
	}

	/// <summary>Runde 11: Mündung eines Schiffsslots in Weltkoordinaten (Main setzt sie: Sektoransicht und Spielerschiff).</summary>
	public System.Func<ShipId, int, Vector3?>? MuzzleOf;
	/// <summary>Runde 11: Mündung eines Stationsgeschützes.</summary>
	public System.Func<StationId, int, Vector3?>? StationMuzzleOf;
	/// <summary>Runde 11: Schussrichtung einer Schiffsstellung (Raketenschächte zeigen nach oben).</summary>
	public System.Func<ShipId, int, Vector3?>? MuzzleDirOf;
	/// <summary>Runde 11: Schussrichtung einer Stationsstellung.</summary>
	public System.Func<StationId, int, Vector3?>? StationMuzzleDirOf;
	/// <summary>Selbsttest: Startpunkt des zuletzt gezeichneten Strahls.</summary>
	public Vector3? LastBeamFrom { get; private set; }

	/// <summary>Strahlen nachführen (Schiffspositionen kommen aus der Sektoransicht).</summary>
	public void UpdateBeams(System.Func<ShipId, Vector3?> shipPosition, double now)
	{
		GrowingBeams = 0; ImpactsShown = 0; MinTipFraction = 1f;
		foreach (var b in _beams)
		{
			Vector3? start = b.FromStation.Value != 0 ? StationMuzzleOf?.Invoke(b.FromStation, b.Slot) ?? b.FromFixed
				: b.FromFixed ?? (b.Slot >= 0 ? MuzzleOf?.Invoke(b.Shooter, b.Slot) : null) ?? shipPosition(b.Shooter);
			if (now >= b.Until || start is not { } from || (b.ToFixed ?? shipPosition(b.Target)) is not { } to)
			{
				b.Pivot.Visible = false;
				if (b.Flash is not null) b.Flash.Visible = false;
				if (b.Impact is not null) b.Impact.Visible = false;
				continue;
			}
			LastBeamFrom = from;
			var end = b.Hit ? to : to + b.Miss;
			var d = end - from;
			float len = d.Length();
			if (len < 0.5f) { b.Pivot.Visible = false; continue; }
			// Fernkampf (AP 2, nur Anzeige): der Strahl wächst mit 1200 m/s von der Mündung zum Ziel, das Geschoss fliegt als Leuchtspur mit 450 m/s; der Einschlag
			// erscheint erst, wenn die Spitze ankommt (die Simulation hat längst entschieden). Danach hält/verblasst der Strahl FlashSeconds lang.
			float speed = b.Tracer ? SpaceSim.Core.Flight.LongRangeView.TracerSpeed : SpaceSim.Core.Flight.LongRangeView.BeamSpeed;
			float travel = SpaceSim.Core.Flight.LongRangeView.TravelSeconds(len, speed);
			if (!b.Sized) { b.Sized = true; b.Until = b.Start + travel + FlashSeconds; }
			float elapsed = (float)(now - b.Start);
			float tip = SpaceSim.Core.Flight.LongRangeView.TipFraction(elapsed, len, speed);
			float fade = (float)Math.Clamp((b.Until - now) / FlashSeconds, 0.0, 1.0);
			if (tip < 1f) { GrowingBeams++; MinTipFraction = Mathf.Min(MinTipFraction, tip); fade = 1f; }
			float es = EffectScale;
			Vector3 a0, a1;
			bool show = true;
			if (b.Tracer)
			{
				// Leuchtspur: kurzes Stück (≈ 9 m × Maßstab) mit der Spitze vorn; nach der Ankunft nur noch der Einschlagsblitz
				float seg = Mathf.Min(len, 9f * es);
				float head = tip * len;
				a1 = from + d / len * head; a0 = from + d / len * Mathf.Max(0f, head - seg);
				show = tip < 1f;
			}
			else { a0 = from; a1 = from + d * tip; }
			float sl = (a1 - a0).Length();
			if (show && sl > 0.05f)
			{
				b.Pivot.Visible = true;
				b.Pivot.Position = (a0 + a1) / 2f;
				b.Pivot.LookAt(a1, Vector3.Up);
				float wd = (0.6f + fade) * es;
				b.Pivot.Scale = new Vector3(wd, wd, sl);
			}
			else b.Pivot.Visible = false;
			// Grafik-Varianten B/C: Mündungsblitz am Start (erste Hälfte des Strahls), heller Einschlag am Ziel bei Treffern (erst bei Ankunft der Spitze)
			float mf = GfxVariant.P.MuzzleFlash;
			if (b.Flash is { } fl) { fl.Visible = elapsed < 0.12f; fl.Position = from; fl.Scale = Vector3.One * (mf * es * 1.4f); }
			if (b.Impact is { } im)
			{
				bool arrived = tip >= 1f && b.Hit;
				im.Visible = arrived; if (arrived) ImpactsShown++;
				im.Position = end; im.Scale = Vector3.One * (mf * es * (0.8f + 2.2f * fade));
			}
		}
		foreach (var f in _shields)
		{
			if (now >= f.Until || shipPosition(f.Target) is not { } tp || shipPosition(f.Shooter) is not { } sp) { f.Node.Visible = false; continue; }
			var dir = sp - tp; dir.Y = 0f;
			if (dir.LengthSquared() < 1e-4f) { f.Node.Visible = false; continue; }
			dir = dir.Normalized();
			float r = Mathf.Max(2.5f, (RadiusOf?.Invoke(f.Target) ?? 2.4f) * 1.25f);
			float fade = (float)((f.Until - now) / ShieldSeconds);
			f.Node.Visible = true;
			f.Node.Position = tp;
			// Halbkugel mit Öffnung zum Schiff: lokale +Y zeigt zum Schützen, flach gedrückt → leuchtende Schale auf der Trefferseite
			f.Node.Basis = new Basis(dir.Cross(Vector3.Up).Normalized() * r, dir * r * 0.45f, Vector3.Up * r * 0.8f);
			f.Mat.AlbedoColor = new Color(ShieldColor, 0.55f * fade);
			f.Mat.EmissionEnergyMultiplier = 1f + 3f * fade;
		}
	}

	/// <summary>
	/// Phase 28: Raketen im Flug (räumliche Gefechte im Spielersektor) als leuchtende Kugeln — Position rein aus dem Core (<see cref="SpaceSim.Core.Combat.Missiles.PositionOf"/>).
	/// </summary>
	/// <summary>Halblänge des Raketenmodells im Spiel.</summary>
	public const float MissileHalf = 2.2f;

	public void UpdateMissiles(Universe u, float tickFraction = 0f)
	{
		float ahead = Mathf.Clamp(tickFraction, 0f, 1f) * SpaceSim.Core.Simulation.SimClock.TickInterval;   // Raketen gleiten zwischen den Ticks weiter (4 Ticks/s ruckelten sichtbar)
		int n = 0;
		foreach (var e in u.Fights.Encounters)
		{
			if (!e.Spatial || e.Sector != u.PlayerSector) continue;
			foreach (var f in e.Missiles)
			{
				if (n >= _missiles.Count)
				{
					var node = new Node3D();
					// Gerätetest Phase 28: größer und mit Leuchtschweif (vorher am Handy nicht zu sehen)
					// Modellrunde: echte Rakete (assets/debris/missile.glb, Bug -Z wie LookAt) mit Leuchtkern am Heck statt einer leuchtenden Kugel
					if (DebrisModels.Create("missile", MissileHalf) is { } body) node.AddChild(body);
					Gfx.Mesh(new SphereMesh { Radius = 0.7f, Height = 1.4f, RadialSegments = 8, Rings = 4 }, _missile, new Vector3(0f, 0f, MissileHalf), node);
					var trail = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 1.2f, Height = 7f, RadialSegments = 8 }, MaterialOverride = _missile };
					trail.RotationDegrees = new Vector3(90f, 0f, 0f);
					trail.Position = new Vector3(0f, 0f, MissileHalf + 3.5f);
					node.AddChild(trail);
					AddChild(node);
					_missiles.Add(node);
				}
				var p = SpaceSim.Core.Combat.Missiles.PositionOf(u, e, f, ahead);
				var np = new Vector3(p.X, 0.6f, p.Y);
				// Runde 11: Start sichtbar am Schacht/Werfer des feuernden Slots — erst entlang der Schachtrichtung (Senkrechtstart: „dir“ zeigt oft nach oben),
				// dann weich auf die Flugbahn aus dem Core einschwenken (nur Darstellung; Treffer und Flugzeit bestimmt der Core)
				if (f.Slot >= 0 && f.Total > 0.01f)
				{
					Vector3? at = f.FromStation.Value != 0 ? StationMuzzleOf?.Invoke(f.FromStation, f.Slot) : MuzzleOf?.Invoke(f.Shooter, f.Slot);
					Vector3? dir = f.FromStation.Value != 0 ? StationMuzzleDirOf?.Invoke(f.FromStation, f.Slot) : MuzzleDirOf?.Invoke(f.Shooter, f.Slot);
					if (at is { } m0 && (f.Dir.X != 0f || f.Dir.Y != 0f))
					{
						var a0s = m0;
						// Regel missileLaunchStraight (Handytest „Raketen fliegen nicht erst 10 m geradeaus“): kein Senkrechtstart — die Core-Bahn (erst geradeaus in
						// Werferrichtung, dann zum Ziel) wird nur an die Werfermündung verschoben; der Versatz klingt über die Geradeaus-Strecke aus
						float t = 1f - Mathf.Max(0f, f.Left - f.Speed * ahead) / f.Total;
						float lead = Mathf.Max(1f, u.Rules.MissileStraightMeters + u.Rules.MissileTurnMeters);
						float fade = Mathf.Clamp(t * f.Total / lead, 0f, 1f);
						var from3 = new Vector3(f.From.X, a0s.Y, f.From.Y);
						np = np + (a0s - from3) * (1f - Mathf.SmoothStep(0f, 1f, fade));
						LastMissileStart = a0s; LastMissileSlot = (f.Shooter, f.Slot);
						if (f.Shooter.Value != 0) MissileStarts[f.Shooter] = (f.Slot, a0s);
					}
					else if (at is { } a0b)
					{
						var a0 = a0b;
						float t = 1f - Mathf.Max(0f, f.Left - f.Speed * ahead) / f.Total;
						float rise = Mathf.Clamp(t / LaunchShare, 0f, 1f);
						var early = a0 + (dir ?? Vector3.Up) * (LaunchRise * Mathf.Sin(rise * Mathf.Pi * 0.5f));
						float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((t - LaunchShare * 0.4f) / (LaunchShare * 1.6f), 0f, 1f));
						np = early.Lerp(np, w);
						LastMissileStart = a0; LastMissileSlot = (f.Shooter, f.Slot);
						if (f.Shooter.Value != 0) MissileStarts[f.Shooter] = (f.Slot, a0);
					}
				}
				var prev = _missiles[n].Position;
				_missiles[n].Position = np;
				if ((np - prev).LengthSquared() > 0.01f && (np - prev).LengthSquared() < 400f) _missiles[n].LookAt(np + (np - prev), Vector3.Up);   // Schweif zeigt nach hinten
				_missiles[n].Scale = Vector3.One * EffectScale;   // Fernkampf (AP 2): Rakete und Schweif wachsen mit dem Kameraabstand (höchstens ×6)
				_missiles[n].Visible = true;
				n++;
			}
		}
		for (int i = n; i < _missiles.Count; i++) _missiles[i].Visible = false;
		MissilesShown = n;
	}

	/// <summary>Beim Neuaufbau des Sektors: alle Strahlen aus.</summary>
	public void Reset()
	{
		foreach (var b in _beams) { b.Until = 0; b.Pivot.Visible = false; if (b.Flash is not null) b.Flash.Visible = false; if (b.Impact is not null) b.Impact.Visible = false; }
		foreach (var f in _shields) { f.Node.Visible = false; f.Until = 0; }
		foreach (var m in _missiles) m.Visible = false;
		MissileStarts.Clear();
	}
}
