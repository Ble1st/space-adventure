using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;

namespace SpaceAdventure;

/// <summary>
/// UI-Vorschläge (docs/UI-VORSCHLAEGE.md): dieselben Szenen je Ansichtsvariante im Handyformat. Startargument <c>--variant-shots &lt;ordner&gt;</c>
/// (nicht headless; Fenster 1560×720 = Seitenverhältnis des A15), Faktor 1,15 („normal“ am A15) und die Laufzeit-Aussparung links (53 logisch).
/// Szenen: Flug normal, Auto-Mining, Gefecht mit Ziel und Waffengruppen, Dock-Menü an der Werft, Handel, Kommandozentrale.
/// Aufruf: godot-mono --path godot --resolution 1560x720 -- --ui-variant=2 --variant-shots /pfad
/// </summary>
public partial class VariantShots : Node
{
	readonly Main _m;
	readonly string _dir;
	readonly List<(string File, System.Action Setup, int Wait)> _plan = new();
	int _idx = -1, _wait;

	public VariantShots(Main m, string dir) { _m = m; _dir = dir; }

	public override void _Ready()
	{
		DirAccess.MakeDirRecursiveAbsolute(_dir);
		UiScale.TestInsets = new SpaceSim.Core.Ui.UiInsets(80f * 720f / 1080f, 0f, 0f, 0f);
		UiScale.PinnedFactor = 1.15f;
		UiScale.Apply();
		var u = () => _m.Session.U;
		_plan.Add(("01-flug-normal.png", () => _m.TestMenu("new:trader"), 90));
		// V1: ohne Eingabe treten Anzeigen nach einigen Sekunden zurück (andere Varianten: gleiches Bild)
		_plan.Add(("01b-flug-ruhig.png", () => { _m.HudRef.HideAlert(); _m.HudRef.Toast("", 0.01f); }, 420));
		_plan.Add(("02-flug-automining.png", () => { _m.TestMenu("new:miner"); }, 40));
		_plan.Add(("02-flug-automining.png", () => _m.TestStartMining(), 120));
		_plan.Add(("", () => _m.TestMenu("new:combat"), 40));
		_plan.Add(("03-flug-warnung.png", () => { }, 1));
		_plan.Add(("", () => _m.TestSetFast(true), 120));
		_plan.Add(("04-flug-gefecht.png", () => _m.TestSetFast(false), 30));
		// V2: Zielkarte aufgeklappt, V3: Aktionsring offen (V0/V1: gleiches Gefecht noch einmal)
		_plan.Add(("04b-flug-gefecht-offen.png", () =>
		{
			if (UiVariant.Current == 2) _m.HudRef.Flight.TestCardOpen = true;
			if (UiVariant.Current == 3) _m.HudRef.Flight.TestRadialOpen = true;
		}, 20));
		_plan.Add(("", () => { _m.HudRef.Flight.TestCardOpen = false; _m.HudRef.Flight.TestRadialOpen = false; }, 2));
		_plan.Add(("05-dockmenue.png", () =>
		{
			_m.HudRef.HideAlert(); _m.HudRef.Toast("", 0.01f);
			_m.TestMenu("new:trader");
		}, 30));
		_plan.Add(("05-dockmenue.png", () =>
		{
			var st = u().StationsById().First(s => s.TypeKey == "shipyard");
			_m.TestDockAt(st.Id);
		}, 40));
		_plan.Add(("06-dock-handel.png", () => _m.TestOpenDockArea(Ui.Screens.DockAreas.Trade), 30));
		_plan.Add(("07-kommandozentrale.png", () => { _m.TestUndock(); _m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets); }, 40));
	}

	bool _captured;
	public override void _Process(double delta)
	{
		if (--_wait > 0) return;
		if (!_captured && _idx >= 0 && _plan[_idx].File is { Length: > 0 } f && (_idx + 1 >= _plan.Count || _plan[_idx + 1].File != f))
		{ Capture(f); _captured = true; _wait = 4; return; }   // erst nach dem Bild die nächste Szene stellen
		_captured = false;
		_idx++;
		if (_idx >= _plan.Count) { GD.Print("[variant-shots] fertig"); GetTree().Quit(0); SetProcess(false); return; }
		_plan[_idx].Setup();
		_wait = _plan[_idx].Wait;
	}

	void Capture(string file)
	{
		if (!file.Contains("ruhig")) _m.HudRef.Flight.TestWake();
		string path = Path.Combine(_dir, file);
		RenderingServer.FramePostDraw += Shot;
		void Shot()
		{
			RenderingServer.FramePostDraw -= Shot;
			GetViewport().GetTexture().GetImage().SavePng(path);
			GD.Print($"[variant-shots] {file}");
		}
	}
}
