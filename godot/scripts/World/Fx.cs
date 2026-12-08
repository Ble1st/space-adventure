using Godot;

namespace SpaceAdventure.World;

/// <summary>Einmalige Partikeleffekte (Treffer, Explosion). Dauerhafte Effekte gehören zu ihren Objekten (z.B. Triebwerk am Schiff).</summary>
public partial class Fx : Node3D
{
	// Runde 17 (Speicher am Gerät): Kugel und Material je Farbe geteilt statt je Ausbruch neu (Gefechte erzeugen Hunderte Ausbrüche)
	static SphereMesh? _mesh;
	static readonly System.Collections.Generic.Dictionary<Color, StandardMaterial3D> _mats = new();
	static StandardMaterial3D MatOf(Color c) { if (!_mats.TryGetValue(c, out var m)) { m = Gfx.Mat(c, 4f); if (_mats.Count < 64) _mats[c] = m; } return m; }
	/// <summary>Selbsttest: Zahl der geteilten Effektmaterialien.</summary>
	public static int MaterialCount => _mats.Count;

	public void Burst(Vector3 pos, Color color, int amount, float speed, float lifetime = 0.8f)
	{
		var p = new CpuParticles3D
		{
			Position = pos, Amount = amount, Lifetime = lifetime, OneShot = true, Explosiveness = 1f, Emitting = true,
			Direction = new Vector3(0, 1, 0), Spread = 180f, InitialVelocityMin = speed * 0.4f, InitialVelocityMax = speed,
			Gravity = Vector3.Zero, ScaleAmountMin = 0.4f, ScaleAmountMax = 1.2f,
			Mesh = _mesh ??= new SphereMesh { Radius = 0.3f, Height = 0.6f, RadialSegments = 6, Rings = 3 },
			MaterialOverride = MatOf(color),
		};
		AddChild(p);
		var timer = GetTree().CreateTimer(lifetime + 0.3f);
		timer.Timeout += p.QueueFree;
	}

	/// <summary>Selbsttest/Fotos: Zahl der Explosionen seit dem Start.</summary>
	public static int Explosions { get; private set; }

	/// <summary>
	/// Grafik-Varianten (docs/GRAFIK.md): Explosion eines Schiffs — Funken, heller Blitz und (B/C) Druckwelle; Größe × <see cref="GfxVariant.Params.Explosion"/>.
	/// Variante A: nur der bisherige Funkenausbruch.
	/// </summary>
	public void Explosion(Vector3 pos, float size = 1f)
	{
		Explosions++;
		var p = GfxVariant.P;
		float k = size * p.Explosion;
		Burst(pos, new Color(1f, 0.5f, 0.2f), (int)Mathf.Clamp(40 * k, 20, 140), 18f * Mathf.Sqrt(k), 1.0f + 0.15f * k);
		if (!GfxVariant.Enhanced) return;
		Burst(pos, new Color(1f, 0.9f, 0.6f), (int)(16 * k), 7f * Mathf.Sqrt(k), 0.45f);
		var flashMat = new StandardMaterial3D
		{
			AlbedoColor = new Color(1f, 0.8f, 0.5f, 0.7f), EmissionEnabled = true, Emission = new Color(1f, 0.7f, 0.35f), EmissionEnergyMultiplier = 8f,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BlendMode = BaseMaterial3D.BlendModeEnum.Add, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		};
		var flash = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 12, Rings = 6 }, MaterialOverride = flashMat, Position = pos, Scale = Vector3.One * 0.5f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild(flash);
		var ringMat = (StandardMaterial3D)flashMat.Duplicate();
		ringMat.Emission = new Color(1f, 0.55f, 0.25f); ringMat.EmissionEnergyMultiplier = 4f;
		var ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f, Rings = 32, RingSegments = 4 }, MaterialOverride = ringMat, Position = pos, Scale = Vector3.One * 0.5f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		AddChild(ring);
		var light = new OmniLight3D { Position = pos + Vector3.Up * 2f, LightColor = new Color(1f, 0.6f, 0.3f), LightEnergy = 4f * k, OmniRange = 30f * k, ShadowEnabled = false };
		AddChild(light);
		var t = CreateTween().SetParallel();
		t.TweenProperty(flash, "scale", Vector3.One * 3.5f * k, 0.3);
		t.TweenProperty(flashMat, "albedo_color:a", 0f, 0.3);
		t.TweenProperty(ring, "scale", new Vector3(16f * k, 1f, 16f * k), 0.8);
		t.TweenProperty(ringMat, "albedo_color:a", 0f, 0.8);
		t.TweenProperty(light, "light_energy", 0f, 0.6);
		t.Chain().TweenCallback(Callable.From(() => { flash.QueueFree(); ring.QueueFree(); light.QueueFree(); }));
	}
}
