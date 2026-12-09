using System;
using System.Linq;
using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// Grafik-Varianten zum Vergleichen (docs/GRAFIK.md): <c>--gfx-variant=a|b|c</c>. Standard ist B (Nutzerwahl); A = alter Look zum Vergleich, C = „kräftig“.
/// Nur Darstellung — Licht/Glow/Kontrast (<see cref="GameEnvironment"/>, Hauptlicht in <c>Main.BuildEnvironment</c>), Leuchten von Fenstern und Triebwerken
/// (<see cref="SurfaceDetail"/>, <see cref="ShipModels"/>) sowie Kampfeffekte (<see cref="CombatView"/>, <see cref="Fx"/>). Kein Schatten in keiner Variante
/// (mobil teuer). Die Simulation liest nichts davon.
/// </summary>
public static class GfxVariant
{
	public enum Kind { A, B, C }

	public sealed record Params(
		Color Ambient, float AmbientEnergy,
		float MainLight, float FillLight,
		float GlowIntensity, float GlowThreshold, float GlowBloom, float GlowStrength,
		float Contrast, float Saturation, float Exposure,
		float WindowEmission, float EngineBoost,
		float BeamWidth, float BeamEnergy, float MuzzleFlash, int ImpactSparks, bool ShieldFlash, float Explosion, bool ShipExplosion);

	/// <summary>A: alter Look vor dem Grafikvergleich (zum Vergleichen).</summary>
	public static readonly Params A = new(new Color(0.32f, 0.35f, 0.47f), 1.15f, 1.3f, 0.45f,
		0.9f, 0.85f, 0f, 1f, 1f, 1f, 1f,
		2.4f, 1f,
		1f, 3f, 0f, 4, false, 1f, false);

	/// <summary>B „mild“: Hauptlicht aus Sonnenrichtung kräftiger, Umgebung etwas dunkler, leichtes Glühen (Bloom) an Triebwerken/Fenstern, etwas mehr
	/// Kontrast; Strahlen breiter, Mündungsblitz, mehr Funken, Schildsektor leuchtet, Explosion beim Abschuss.</summary>
	public static readonly Params B = new(new Color(0.26f, 0.29f, 0.40f), 0.9f, 2.0f, 0.32f,
		1.05f, 0.78f, 0.02f, 1.05f, 1.1f, 1.08f, 1f,
		3.4f, 1.4f,
		1.7f, 4f, 1f, 10, true, 1.6f, true);

	/// <summary>C „kräftig“: Hauptlicht stark, Umgebung dunkel (harter Licht/Schatten-Kontrast ohne Schattenwurf), starkes Glühen, kräftiger Kontrast;
	/// Kampfeffekte groß.</summary>
	public static readonly Params C = new(new Color(0.20f, 0.23f, 0.33f), 0.8f, 2.4f, 0.25f,
		1.2f, 0.72f, 0.04f, 1.1f, 1.18f, 1.12f, 1f,
		4.6f, 1.9f,
		2.4f, 5f, 1.6f, 18, true, 2.4f, true);

	public static Kind Current { get; private set; } = Kind.B;   // Nutzerwahl nach dem Vergleich: B ist der Standard
	public static Params P => Current switch { Kind.B => B, Kind.C => C, _ => A };
	public static bool Enhanced => Current != Kind.A;
	public static string Name => Current switch { Kind.B => "b (Standard)", Kind.C => "c (kräftig)", _ => "a (alter Look)" };

	public static void Set(Kind k) => Current = k;

	/// <summary>Aus der Befehlszeile: <c>--gfx-variant=a|b|c</c> (oder <c>--gfx-variant b</c>); ohne Angabe/unbekannt = B.</summary>
	public static void FromArgs(string[] args)
	{
		string? v = args.FirstOrDefault(a => a.StartsWith("--gfx-variant=", StringComparison.Ordinal))?["--gfx-variant=".Length..];
		int i = Array.IndexOf(args, "--gfx-variant");
		if (v is null && i >= 0 && i + 1 < args.Length) v = args[i + 1];
		Current = v?.Trim().ToLowerInvariant() switch { "a" => Kind.A, "c" => Kind.C, _ => Kind.B };
		if (v is not null) GD.Print($"[gfx] Variante {Name}");
	}
}
