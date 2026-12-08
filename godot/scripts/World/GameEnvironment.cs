using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// Gemeinsame Bildeinstellungen der Spielumgebung (Umgebungslicht, Tonemapping, Glow). Benutzt von <c>Main.BuildEnvironment</c> und
/// <c>ModelShots</c>, damit Modellaufnahmen dieselbe Nachbearbeitung zeigen wie das Spiel (vorher hatte ModelShots eine eigene Umgebung ohne
/// Tonemapping/Glow-Werte — Änderungen an der Spielgrafik waren dort unsichtbar, OFFENE-PUNKTE.md Abschnitt 5). Hintergrund/Himmel setzt
/// jeder Aufrufer selbst. Nur Parameter, die der mobile Renderer kann (kein SSAO/SSR/SDFGI/Volumennebel).
/// </summary>
public static class GameEnvironment
{
	public static void Apply(Godot.Environment env)
	{
		env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
		// Runde 8: Stationsmodelle in Gunmetal/Graphit — Umgebung etwas heller, damit die Flächen im Schatten lesbar bleiben
		env.AmbientLightColor = new Color(0.32f, 0.35f, 0.47f);
		env.AmbientLightEnergy = 1.15f;
		env.GlowEnabled = true;
		// Schritt 2 (Grafik vorsichtig verbessern): Filmic rollt helle Werte (Sonnenkorona, helle Nebel) weich ab statt hart abzuschneiden;
		// Exposure 1 = unverändert hell.
		env.TonemapMode = Godot.Environment.ToneMapper.Filmic;
		env.TonemapExposure = 1f;
		// Schritt 3a: GlowIntensity angehoben (Default 0.8) — etwas mehr Leuchtkraft an ohnehin hellen Flächen.
		env.GlowIntensity = 0.9f;
		// Schritt 3b: GlowHdrThreshold gesenkt (Default 1.0) — etwas mehr Flächen fangen an zu leuchten, nicht nur reine HDR-Spitzen.
		env.GlowHdrThreshold = 0.85f;
		// Grafik-Varianten (docs/GRAFIK.md, --gfx-variant=b|c): dunklere Umgebung, mehr Glühen/Bloom und Kontrast; A bleibt genau wie oben
		if (!GfxVariant.Enhanced) return;
		var p = GfxVariant.P;
		env.AmbientLightColor = p.Ambient;
		env.AmbientLightEnergy = p.AmbientEnergy;
		env.TonemapExposure = p.Exposure;
		env.GlowIntensity = p.GlowIntensity;
		env.GlowHdrThreshold = p.GlowThreshold;
		env.GlowBloom = p.GlowBloom;
		env.GlowStrength = p.GlowStrength;
		env.AdjustmentEnabled = true;
		env.AdjustmentContrast = p.Contrast;
		env.AdjustmentSaturation = p.Saturation;
	}
}
