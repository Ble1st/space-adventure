using Godot;
using SpaceSim.Core.Content;

namespace SpaceAdventure.Game;

/// <summary>
/// Ausbau Punkt 18 (Oberfläche): letzte Einstellungen des Zufallsuniversums — Wahl „Zufallsuniversum“, Weltcode (Saat und alle Werte) und Startpaket —
/// in der Einstellungsdatei (<c>user://settings.cfg</c>, Abschnitt <c>universe</c>; Prüfläufe nutzen <c>settings-test.cfg</c> wie Ton und Autosave).
/// Ein unlesbarer Code (ältere Version, Tippfehler in der Datei) fällt still auf die Vorgabe zurück.
/// </summary>
public static class UniverseSettings
{
	public const string DefaultPackage = "trader";

	/// <summary>Gespeicherte Wahl: Zufallsuniversum an, Einstellungen (null = keine gespeichert), Startpaket.</summary>
	public static (bool Random, UniverseGeneratorOptions? Options, string Package) Load()
	{
		var cfg = new ConfigFile();
		if (cfg.Load(Audio.AudioSettings.Path) != Error.Ok) return (false, null, DefaultPackage);
		bool random = (bool)cfg.GetValue("universe", "random", false);
		string code = (string)cfg.GetValue("universe", "code", "");
		string pkg = (string)cfg.GetValue("universe", "package", DefaultPackage);
		UniverseGeneratorOptions.TryFromCode(code, out var o, out _);
		return (random, o, string.IsNullOrEmpty(pkg) ? DefaultPackage : pkg);
	}

	public static void Save(bool random, UniverseGeneratorOptions options, string package)
	{
		var cfg = new ConfigFile();
		cfg.Load(Audio.AudioSettings.Path);   // andere Abschnitte bleiben
		cfg.SetValue("universe", "random", random);
		cfg.SetValue("universe", "code", options.Issue() is null ? options.Normalized().ToCode() : "");
		cfg.SetValue("universe", "package", package);
		cfg.Save(Audio.AudioSettings.Path);
	}

	/// <summary>Selbsttest: gespeicherter Code in der Datei (ohne Zwischenspeicher).</summary>
	public static string? FileCode()
	{
		var cfg = new ConfigFile();
		return cfg.Load(Audio.AudioSettings.Path) == Error.Ok && cfg.HasSectionKey("universe", "code") ? (string)cfg.GetValue("universe", "code") : null;
	}
}
