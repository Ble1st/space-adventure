using Godot;
using SpaceAdventure.Game;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Localization;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 232 (Sprache Deutsch/English): neues Spiel, Umschalten auf Englisch über <c>LanguageSettings</c> (wie die Einstellungen es tun) →
/// Stichproben: Kern-Übersetzer, Godots Übersetzer für Labels (<c>Tr</c>), Hamburger-Menü (Taste „Zum Hauptmenü“ → „To main menu“, Sprachtaste), Startbildschirm-Einstellungen
/// mit zwei Sprachtasten, Dock-Menü („Handel“ → „Trade“, „Abdocken“ → „Undock“), Statuszeile mit Zahlen („Abstand 12“-Vorlage); zurück auf Deutsch: alles wieder deutsch,
/// Spielzustand (Tick, Kasse) von der Sprache unberührt, gespeicherter Wert in der Einstellungsdatei (außer bei <c>--lang=</c>).
/// </summary>
public partial class SelfTest
{
	Language _spStart;
	ulong _spTick;
	double _spCredits;

	static KitButton? FindButton(Node n, string germanText)
	{
		if (n is KitButton b && b.Text == germanText) return b;
		foreach (var c in n.GetChildren()) if (FindButton(c, germanText) is { } r) return r;
		return null;
	}

	bool SpracheStage(int f)
	{
		var hud = _m.HudRef;
		switch (f)
		{
			case 1:
				_spStart = Loc.Current;
				_m.TestMenu("new:trader");
				return false;
			case 20:
				_spTick = (ulong)_m.Session.U.Tick; _spCredits = _m.Session.U.PlayerWallet.Credits;
				Check(Loc.Current == Language.De || LanguageSettings.ForcedByArg, "SP: Standardsprache ist Deutsch");
				LanguageSettings.Set(Language.En);
				return false;
			case 24:
				Check(Loc.Current == Language.En, "SP: Kern-Sprache Englisch");
				Check(TranslationServer.GetLocale() == "en", "SP: Godot-Sprache en");
				Check(Loc.T("Zum Hauptmenü") == "To main menu", $"SP: Loc.T Menütext ({Loc.T("Zum Hauptmenü")})");
				Check(Loc.T("Stahlwerk Alpha · 120 m") == "Steelworks Alpha · 120 m", $"SP: Name aus Wortschatz ({Loc.T("Stahlwerk Alpha · 120 m")})");
				Check(Loc.F("Abstand {0}", 12) == "Distance 12", $"SP: Formatvorlage ({Loc.F("Abstand {0}", 12)})");
				var lbl = new Label { Text = "Einstellungen" };
				hud.AddChild(lbl);
				Check(lbl.Tr("Einstellungen") == "Settings", $"SP: Godot-Label-Übersetzung ({lbl.Tr("Einstellungen")})");
				lbl.QueueFree();
				var mm = hud.Command.TestEntry("mainmenu");
				Check(mm is not null && mm.DisplayText == "To main menu", $"SP: Menütaste „Zum Hauptmenü“ englisch ({mm?.DisplayText})");
				var lang = hud.Command.TestEntry("language_toggle");
				Check(lang is not null && lang.DisplayText == "Language: English", $"SP: Sprachtaste im Menü ({lang?.DisplayText})");
				if (!LanguageSettings.ForcedByArg) Check(LanguageSettings.FileValue() == "en", "SP: Sprache in der Einstellungsdatei gespeichert");
				_m.TestShowStart();
				hud.Start.ShowSettings();
				return false;
			case 40:
				Check(hud.Start.TestLanguageEnglish is not null && hud.Start.TestLanguageGerman is not null, "SP: Einstellungen zeigen beide Sprachtasten");
				Check(hud.Start.TestLanguageGerman?.DisplayText == "Deutsch" && hud.Start.TestLanguageEnglish?.DisplayText == "English", "SP: Sprachtasten heißen Deutsch / English");
				Check(hud.Start.TestSettings?.DisplayText == "Settings", $"SP: Starttaste Einstellungen englisch ({hud.Start.TestSettings?.DisplayText})");
				Check(hud.Start.TestSettings?.DisplaySub == "Sound · Controls · Autosave", $"SP: Unterzeile englisch ({hud.Start.TestSettings?.DisplaySub})");
				hud.Start.Close();
				_m.TestMenu("new:trader");
				return false;
			case 90: _m.TestDockNearest(); return false;
			case 200:
				var trade = FindButton(hud.DockMenu, "Handel");
				Check(trade is not null && trade.DisplayText == "Trade", $"SP: Dock-Bereich „Handel“ → Trade ({trade?.DisplayText})");
				var undock = FindButton(hud.DockMenu, "Abdocken");
				Check(undock is not null && undock.DisplayText == "Undock", $"SP: „Abdocken“ → Undock ({undock?.DisplayText})");
				_m.TestUndock();
				return false;
			case 260:
				LanguageSettings.Set(Language.De);
				return false;
			case 264:
				Check(Loc.Current == Language.De, "SP: zurück auf Deutsch");
				Check(Loc.T("Zum Hauptmenü") == "Zum Hauptmenü", "SP: Loc.T deutsch unverändert");
				Check(hud.Command.TestEntry("mainmenu")?.DisplayText == "Zum Hauptmenü", "SP: Menütaste wieder deutsch");
				Check(hud.Command.TestEntry("language_toggle")?.DisplayText == "Sprache: Deutsch", $"SP: Sprachtaste deutsch ({hud.Command.TestEntry("language_toggle")?.DisplayText})");
				Check(TranslationServer.GetLocale() == "de", "SP: Godot-Sprache de");
				if (!LanguageSettings.ForcedByArg) Check(LanguageSettings.FileValue() == "de", "SP: gespeicherter Wert de");
				Check(_m.Session.U.Tick >= (long)_spTick, "SP: Simulation lief weiter");
				Check(System.Math.Abs(_m.Session.U.PlayerWallet.Credits - _spCredits) < 1e6, "SP: Kasse von der Sprache unberührt");
				LanguageSettings.Set(_spStart);   // Ausgangslage wiederherstellen (bei --lang=en bleibt es Englisch)
				return true;
		}
		return false;
	}
}
