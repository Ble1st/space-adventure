using System.Linq;

namespace SpaceAdventure.Ui.Kit;

/// <summary>
/// UI-Vorschläge (docs/UI-VORSCHLAEGE.md): umschaltbare Ansichtsvarianten zum Vergleich. 0 = heutige Oberfläche (Vorgabe, unverändert);
/// 1 = „Minimal“, 2 = „Kompakt-Cluster“, 3 = „Radial/kontextuell“. Gesetzt über das Startargument <c>--ui-variant=N</c> (beim ersten Zugriff gelesen,
/// damit auch Teile, die vor <c>Main._Ready</c> entstehen, die Variante kennen); nur Ansicht, keine Spielregel.
/// </summary>
public static class UiVariant
{
	static int? _current;
	public static int Current
	{
		get => _current ??= Parse();
		set => _current = System.Math.Clamp(value, 0, 3);
	}
	static int Parse()
	{
		var a = Godot.OS.GetCmdlineUserArgs().FirstOrDefault(x => x.StartsWith("--ui-variant="));
		// Nutzerentscheidung (docs/UI-VORSCHLAEGE.md): V2 „Kompakt-Cluster“ mit den Ergänzungen aus V1/V3 ist die Vorgabe; 0 = alte Oberfläche zum Vergleich
		return a is not null && int.TryParse(a["--ui-variant=".Length..], out int n) ? System.Math.Clamp(n, 0, 3) : Default;
	}
	/// <summary>Vorgabe ohne Startargument: 2 (Kompakt-Cluster).</summary>
	public const int Default = 2;
	public static SpaceSim.Core.Ui.HudVariant Hud => (SpaceSim.Core.Ui.HudVariant)Current;
	public static bool Slim => Current != 0;
}
