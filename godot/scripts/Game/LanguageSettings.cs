using System;
using System.Linq;
using Godot;
using SpaceSim.Core.Localization;

namespace SpaceAdventure.Game;

/// <summary>
/// Sprache der Oberfläche (Deutsch / English): Einstellung in <c>user://settings.cfg</c>, Abschnitt <c>language</c> (Prüfläufe nutzen <c>settings-test.cfg</c>),
/// nie im Spielstand. Der Übersetzer selbst liegt im Kern (<see cref="Loc"/>); hier hängt er sich an Godots <see cref="TranslationServer"/>, damit jedes Label
/// (deutscher Text = Schlüssel) ohne Änderung der Aufrufer übersetzt und bei einem Wechsel von selbst neu gesetzt wird; selbst gezeichnete Texte
/// (<c>UiKit.DrawText</c>/<c>DrawFit</c>, <see cref="Ui.Kit.KitButton"/>) übersetzen beim Zeichnen. Startargument <c>--lang=en</c> setzt die Sprache für einen Lauf
/// ohne zu speichern (Selbsttest, ui-check).
/// </summary>
public static class LanguageSettings
{
	/// <summary>Wird nach jedem Wechsel gerufen (offene Bildschirme bauen neu auf).</summary>
	public static event Action? Changed;
	static LocTranslation? _translation;
	static bool _forcedByArg;
	/// <summary>Sprache per Startargument <c>--lang=</c> festgelegt (wird dann nicht gespeichert).</summary>
	public static bool ForcedByArg => _forcedByArg;

	public static Language Current => Loc.Current;

	/// <summary>Beim Start: gespeicherte Sprache (oder <c>--lang=</c>) laden und anwenden.</summary>
	public static void Init()
	{
		var lang = Language.De;
		var cfg = new ConfigFile();
		if (cfg.Load(SpaceAdventure.Audio.AudioSettings.Path) == Error.Ok) lang = Loc.FromCode((string)cfg.GetValue("language", "code", "de"));
		var arg = OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()).FirstOrDefault(a => a.StartsWith("--lang="));
		if (arg is not null) { lang = Loc.FromCode(arg["--lang=".Length..]); _forcedByArg = true; }
		Apply(lang, save: false);
		_dumpPath = OS.GetCmdlineUserArgs().Concat(OS.GetCmdlineArgs()).FirstOrDefault(a => a.StartsWith("--loc-dump="))?["--loc-dump=".Length..];
		if (_dumpPath is not null) Loc.Record = true;
	}

	static string? _dumpPath;

	/// <summary>Prüfwerkzeug (<c>--lang=en --loc-dump=Datei</c>): am Ende alle gesehenen Texte schreiben, „H“ = übersetzt, „M“ = nicht in der Tabelle.</summary>
	public static void DumpRecord()
	{
		if (_dumpPath is null) return;
		string Norm(string x) => System.Text.RegularExpressions.Regex.Replace(x.Replace("\n", "\\n"), @"(?<!\p{L})\d+([.,]\d+)?", "{#}");
		var lines = Loc.Misses.Select(Norm).GroupBy(x => x).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => "M\t" + g.Count() + "\t" + g.Key)
			.Concat(Loc.Hits.Select(Norm).Distinct().OrderBy(x => x, StringComparer.Ordinal).Select(x => "H\t1\t" + x));
		System.IO.File.WriteAllLines(_dumpPath, lines);
	}

	/// <summary>Sprache setzen, speichern (außer bei Startargument) und alle offenen Oberflächen benachrichtigen.</summary>
	public static void Set(Language lang) => Apply(lang, save: !_forcedByArg);

	public static void Toggle() => Set(Loc.Current == Language.De ? Language.En : Language.De);

	static void Apply(Language lang, bool save)
	{
		bool same = Loc.Current == lang && _translation is not null;
		Loc.Current = lang;
		if (_translation is null) { _translation = new LocTranslation { Locale = "en" }; TranslationServer.AddTranslation(_translation); }
		TranslationServer.SetLocale(Loc.Code(lang));
		if (save)
		{
			var cfg = new ConfigFile();
			cfg.Load(SpaceAdventure.Audio.AudioSettings.Path);   // andere Abschnitte bleiben
			cfg.SetValue("language", "code", Loc.Code(lang));
			cfg.Save(SpaceAdventure.Audio.AudioSettings.Path);
		}
		if (!same) Changed?.Invoke();
	}

	/// <summary>Selbsttest: gespeicherter Wert in der Datei.</summary>
	public static string? FileValue()
	{
		var cfg = new ConfigFile();
		return cfg.Load(SpaceAdventure.Audio.AudioSettings.Path) == Error.Ok && cfg.HasSectionKey("language", "code") ? (string)cfg.GetValue("language", "code") : null;
	}

	/// <summary>Beschriftung der Umschalttaste (deutscher Schlüssel + Sprachname).</summary>
	public static string Text => "Sprache: " + Loc.NativeName(Loc.Current);

	/// <summary>Alle gezeichneten Knoten neu zeichnen lassen (selbst gezeichnete Texte lesen die Sprache beim Zeichnen).</summary>
	public static void RedrawAll(Node root)
	{
		if (root is CanvasItem ci) ci.QueueRedraw();
		foreach (var c in root.GetChildren()) RedrawAll(c);
	}
}

/// <summary>Brücke zum Godot-Übersetzer: der Text wird im Kern-Übersetzer nachgeschlagen; unbekannt = leer = Godot zeigt den Schlüssel.</summary>
public partial class LocTranslation : Translation
{
	public override StringName _GetMessage(StringName srcMessage, StringName context)
	{
		string src = srcMessage.ToString();
		string t = Loc.T(src);
		return t == src ? new StringName() : new StringName(t);
	}
}
