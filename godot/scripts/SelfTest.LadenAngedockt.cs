using Godot;
using SpaceAdventure.Game;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 218 (Handy-Fehler „Beim Laden aus dem Speicher und in Station drin keine UI sichtbar“): Ursache war das blinde
/// <c>Screens.Hide()</c> am Ende von <c>Main.OnMenu</c>, das das vom Laden geöffnete Dock-Menü wieder schloss. Prüft: angedockt speichern, über
/// Startbildschirm „Fortsetzen“ laden → Dock-Menü sichtbar, Flug-HUD aus; Abdocken → Flug-HUD; wieder andocken, speichern, über den Speicherplatz
/// laden → Dock-Menü; zu Fuß in der Station speichern und laden → Dock-Menü.
/// </summary>
public partial class SelfTest
{
	string _laId = "";

	void LaCheck(string what, bool wantDock)
	{
		var hud = _m.HudRef;
		bool dockVisible = hud.DockMenu.Visible && hud.Screens.Current == hud.DockMenu;
		Check(!hud.Start.Visible, $"LA: {what}: Startbildschirm geschlossen");
		if (wantDock)
		{
			Check(_m.TestDocked, $"LA: {what}: angedockt");
			Check(dockVisible, $"LA: {what}: Dock-Menü sichtbar");
			Check(!hud.Flight.Visible, $"LA: {what}: Flug-HUD aus");
		}
		else
		{
			Check(!_m.TestDocked, $"LA: {what}: nicht angedockt");
			Check(hud.Flight.Visible, $"LA: {what}: Flug-HUD sichtbar");
			Check(!dockVisible, $"LA: {what}: kein Dock-Menü");
		}
	}

	bool LadenAngedocktStage(int f)
	{
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:miner"); return false;
			case 8: _m.TestDockNearest(); return false;
			case 120: LaCheck("neues Spiel, angedockt", true); _m.TestMenu("save"); return false;
			case 122: _m.TestMenu("mainmenu"); return false;
			case 130: _m.TestShowStart(); return false;
			case 136: TapAt(hud.Start.TestContinue, true, "„Fortsetzen“"); return false;
			case 138: TapAt(hud.Start.TestContinue, false, "„Fortsetzen“"); return false;
			case 160: LaCheck("Fortsetzen angedockt", true); _m.TestUndock(); return false;
			case 400: LaCheck("Abdocken nach dem Laden", false); _m.TestDockNearest(); return false;
			case 700:
				LaCheck("wieder angedockt", true);
				_laId = SaveService.SaveAs(_m.Session.U, "LA Test", System.Linq.Enumerable.FirstOrDefault(SaveService.List(), m => m.Name == "LA Test")?.Id, out _) ?? "";
				Check(_laId != "", "LA: Speicherplatz vorhanden");
				return false;
			case 702: _m.TestUndock(); return false;
			case 1000: LaCheck("vor dem Laden im Flug", false); _m.TestMenu("loadslot:" + _laId); return false;
			case 1020: LaCheck("Speicherplatz laden angedockt", true); _m.TestLeaveShip(); return false;
			case 1040:
				Check(_m.Session.U.PlayerOnFoot, "LA: zu Fuß in der Station");
				LaCheck("zu Fuß (vor dem Speichern)", true);
				_m.TestMenu("save");
				_m.TestMenu("mainmenu");
				return false;
			case 1050: _m.TestShowStart(); return false;
			case 1056: TapAt(hud.Start.TestContinue, true, "„Fortsetzen“ (zu Fuß)"); return false;
			case 1058: TapAt(hud.Start.TestContinue, false, "„Fortsetzen“ (zu Fuß)"); return false;
			case 1080:
				Check(_m.Session.U.PlayerOnFoot, "LA: zu Fuß nach dem Laden");
				LaCheck("Fortsetzen zu Fuß", true);
				_m.TestMenu("loadslot:" + _laId);
				return false;
			case 1100: LaCheck("Speicherplatz laden (Schiff angedockt)", true); return true;
		}
		return false;
	}
}
