using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Content;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 195 (Ausbau Punkt 18, Oberfläche): Startbildschirm → echte Tipps auf „Feste Karte“ (→ Zufallsuniversum) und „Universum einstellen“;
/// auf der Seite Voreinstellung „Mittel“, Reiche +1, Sektoren +2, ungültige Werte sperren „Starten“; „Vorschau“ zeigt so viele Sektoren, ein Tipp auf einen
/// Sektor nennt ihn, „Neu würfeln“ ändert die Saat und behält die Werte, Zurück-Taste → Einstellungen; falscher Weltcode gibt den Grund, ein richtiger
/// übernimmt Werte und Saat; Paket „Schürfer“, „Starten“ → die Welt passt zu den Werten und der Code steht in der Einstellungsdatei.
/// </summary>
public partial class SelfTest
{
	List<(string What, Func<Ui.Kit.KitButton?> Button, Action After)>? _usSteps;
	int _usStep, _usFrame;
	ulong _usSeed;
	string _usCode = "";
	Vector2 _usAt;
	int _usSector, _usRetry;

	bool UniverseSettingsStage(int f)
	{
		var hud = _m.HudRef;
		var page = hud.Universe;
		if (f == 1)
		{
			GetTree().Root.Size = new Vector2I(1280, 720);
			hud.Start.Random = false;
			hud.Start.RandomOptions = new UniverseGeneratorOptions { Seed = 515151 };
			hud.Start.Package = "trader";
			_m.TestShowStart();
			var target = UniverseGeneratorOptions.Preset(UniversePreset.Klein, 777);
			target.Empires = 3;
			_usCode = target.ToCode();
			_usSteps = new()
			{
				("Feste Karte", () => hud.Start.TestRandomToggle, () => Check(hud.Start.Random, "US: Tipp schaltet auf Zufallsuniversum")),
				("Universum einstellen", () => hud.Start.TestUniverseButton, () =>
				{
					Check(page.Visible && page.Current == Ui.Screens.UniverseSettingsScreen.Page.Settings, "US: Seite „Universum einstellen“ offen");
					Check(page.TestStatus.StartsWith("Gültig"), $"US: Vorgabe gültig ({page.TestStatus})");
				}),
				("Mittel", () => page.TestButton("preset:Mittel"), () =>
				{
					Check(page.Options.Sectors == 16 && page.Options.Empires == 4 && page.Options.Seed == 515151, $"US: Voreinstellung Mittel ({page.Options.Describe()})");
					Check(page.TestButton("preset:Mittel")?.State == Ui.Kit.KitButtonState.On, "US: Mittel als gewählt markiert");
				}),
				("Reiche +", () => page.TestButton("empires:+"), () => Check(page.Options.Empires == 5 && page.TestValue("empires") == "5", $"US: 5 Reiche ({page.TestValue("empires")})")),
				("Sektoren +", () => page.TestButton("sectors:+"), () => { }),
				("Sektoren +", () => page.TestButton("sectors:+"), () => Check(page.Options.Sectors == 18, $"US: 18 Sektoren ({page.Options.Sectors})")),
				("min +", () => page.TestButton("empiremin:+"), () => { }),
				("min +", () => page.TestButton("empiremin:+"), () =>
				{
					Check(page.Options.Issue() is not null && page.TestStatus.StartsWith("Ungültig"), $"US: zu viele Mindestsektoren ungültig ({page.TestStatus}; {page.Options.Describe()})");
					Check(page.TestButton("start")?.State == Ui.Kit.KitButtonState.Disabled && page.TestButton("preview")?.State == Ui.Kit.KitButtonState.Disabled, "US: Starten/Vorschau gesperrt solange ungültig");
				}),
				("min −", () => page.TestButton("empiremin:-"), () => { }),
				("min −", () => page.TestButton("empiremin:-"), () => Check(page.Options.Issue() is null && page.TestButton("start")?.State == Ui.Kit.KitButtonState.Ready, $"US: wieder gültig ({page.TestStatus})")),
				("Vorschau", () => page.TestButton("preview"), () =>
				{
					Check(page.Current == Ui.Screens.UniverseSettingsScreen.Page.Preview, "US: Vorschau offen");
					var pv = page.CurrentPreview();
					Check(pv is not null && pv.Sectors.Count(s => s.Kind != PreviewSectorKind.JumpOnly) == 18, $"US: Vorschau mit 18 Sektoren ({page.TestPreviewSummary})");
					Check(page.TestMap is { } mp && pv is not null && mp.TestDrawnSectors == pv.Sectors.Count, $"US: Karte zeichnet alle Sektoren ({page.TestMap?.TestDrawnSectors})");
					Check(pv is not null && pv.Factions.Count(fa => !fa.Bandit) == 5, $"US: Vorschau mit 5 Reichen ({pv?.Factions.Count(fa => !fa.Bandit)})");
					_usSeed = page.Options.Seed;
				}),
				("Sektor antippen", () => null, () =>
				{
					var pv = page.CurrentPreview()!;
					var s = pv.Sectors.First(x => x.Id == _usSector);
					Check(page.TestSelected == _usSector && page.TestInfo.StartsWith(s.Name), $"US: Tipp nennt den Sektor ({page.TestSelected}/{_usSector}: {page.TestInfo})");
				}),
				("Neu würfeln", () => page.TestButton("reroll"), () =>
				{
					Check(page.Options.Seed != _usSeed && page.Options.Empires == 5 && page.Options.Sectors == 18, $"US: neue Saat, Werte bleiben ({_usSeed} → {page.Options.Seed})");
					Check(page.CurrentPreview()?.Options.Seed == page.Options.Seed, "US: Vorschau zur neuen Saat");
					Check(page.TestStatus.Contains("Neue Saat"), $"US: Meldung zur neuen Saat ({page.TestStatus})");
					string r = _m.HandleBack();
					Check(page.Visible && page.Current == Ui.Screens.UniverseSettingsScreen.Page.Settings, $"US: Zurück-Taste → Einstellungen ({r})");
				}),
				("Übernehmen (falsch)", () => page.TestButton("applycode"), () => Check(page.TestStatus.Contains("Weltcode"), $"US: falscher Code nennt den Grund ({page.TestStatus})")),
				("Übernehmen", () => page.TestButton("applycode"), () =>
				{
					Check(page.Options.Seed == 777 && page.Options.Sectors == 9 && page.Options.Empires == 3, $"US: Code übernommen ({page.Options.Describe()})");
					Check(page.TestCode == _usCode, $"US: angezeigter Code = eingegebener ({page.TestCode} / {_usCode})");
				}),
				("Schürfer", () => page.TestButton("pkg:miner"), () => Check(page.Package == "miner", "US: Paket Schürfer gewählt")),
				("Starten", () => page.TestButton("start"), () => { }),
			};
			return false;
		}
		if (f < 8 || _usSteps is null) return false;
		if (_usStep < _usSteps.Count)
		{
			var (what, btn, after) = _usSteps[_usStep];
			int k = _usFrame++;
			if (k == 0)
			{
				if (what == "Übernehmen (falsch)" || what == "Übernehmen")
				{
					var ed = page.TestCodeEdit;
					string text = what == "Übernehmen" ? _usCode.ToLowerInvariant() : "XXXX-YYYY";
					if (ed is null) { Fail("US: kein Codefeld"); return true; }
					ScrollIntoView(ed);
					ed.Text = text;
					ed.EmitSignal(LineEdit.SignalName.TextChanged, text);   // wie ein Tippen melden
				}
				if (what == "Sektor antippen")
				{
					var map = page.TestMap;
					var pv = page.CurrentPreview();
					if (map is null || pv is null) { Fail("US: keine Vorschaukarte"); return true; }
					var s = pv.Sectors.Where(x => x.Id != pv.PlayerSector).OrderBy(x => x.Id).First();
					_usSector = s.Id;
					_usAt = map.GetGlobalTransformWithCanvas() * map.PosOf(s);
				}
				else if (btn() is { } b) ScrollIntoView(b);
				return false;
			}
			if (k == 3)
			{
				if (what != "Sektor antippen")
				{
					var b = btn();
					if (b is null || !b.IsVisibleInTree()) { Fail($"US: Taste „{what}“ fehlt"); return true; }
					_usAt = b.GetGlobalRect().GetCenter();
					// eine gemerkte Rollposition (Neuaufbau nach dem letzten Tipp) kann das Hineinrollen überschreiben — dann noch einmal
					var sc = b.GetParent();
					while (sc is not null && sc is not ScrollContainer) sc = sc.GetParent();
					if (sc is ScrollContainer scr && !scr.GetGlobalRect().HasPoint(_usAt) && _usRetry++ < 20) { ScrollIntoView(b); _usFrame = 1; return false; }
					_usRetry = 0;
				}
				Log($"US: tippe {what} bei {_usAt}");
				Tap(_usAt, true);
				return false;
			}
			if (k == 5) { Tap(_usAt, false); return false; }
			if (k == 14) { after(); _usStep++; _usFrame = 0; }
			return false;
		}
		// nach „Starten“: die Welt passt zu den Werten
		_usFrame++;
		if (_usFrame == 30)
		{
			var u = _m.Session.U;
			Check(!_m.TestInStartMenu && !page.Visible, "US: Spiel gestartet, Seite zu");
			Check(u.Seed == 777, $"US: Welt-Seed aus dem Code ({u.Seed})");
			int gated = u.Sectors.Values.Count(s => !JumpOnlySectors.Is(u, s));
			Check(gated == 9, $"US: 9 Sektoren mit Toren ({gated})");
			int empires = u.NpcFactionIds().Count(id => !Bandits.IsEstablished(u, id));
			Check(empires == 3, $"US: 3 Reiche ({empires})");
			Check(u.Ships.TryGetValue(u.PlayerShip, out var ps) && ps.ModelKey == WorldBuilder.DefaultStartOptions().First(o => o.Key == "miner").Model, $"US: Startpaket Schürfer ({ps?.ModelKey})");
			Check(Game.UniverseSettings.FileCode() == _usCode, $"US: Code in der Einstellungsdatei ({Game.UniverseSettings.FileCode()})");
			Check(Audio.AudioSettings.Path.Contains("settings-test"), "US: Testeinstellungsdatei");
			// Aufräumen: nachfolgende Läufe/Stufen wieder mit der festen Karte und Vorgabewerten
			hud.Start.Random = false;
			hud.Start.RandomOptions = new UniverseGeneratorOptions { Seed = 515151 };
			hud.Start.Package = "trader";
			hud.Start.SaveUniverse();
			return true;
		}
		return false;
	}
}
