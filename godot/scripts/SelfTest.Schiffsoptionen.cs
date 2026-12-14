using System.Linq;
using Godot;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 310 (Schiffsoptionen, docs/FLOTTEN.md Abschnitt 23): zwei eigene Schiffe mit Tarnfeld A und B und eines ohne (C). (1) Flotte: „Immer tarnen“ an A per Taste,
/// Heimatbasis-Auswahl öffnen und eine Station wählen (HomeChosen, Basis gesetzt); an C ist der Schalter gesperrt und nennt den Grund. (2) Nach ein paar Takten tarnt A selbst,
/// das aktive Schiff nicht. (3) Mehrfachwahl A + B: „Immer tarnen“ für alle, Heimatbasis für alle. (4) Schiffsmenü → Befehl: Schalter und Heimatbasis-Liste, „Automatisch“ nimmt die Wahl zurück.
/// </summary>
public partial class SelfTest
{
	ShipId _soA, _soB, _soC;

	bool SchiffsoptionenStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		var fs = hud.CcFleet;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 8: _m.TestUndock(); u.Rules.PlayerRaids = false; u.Rules.UniverseEventChance = 0f; return false;
			case 30:
			{
				var me = u.Ships[u.PlayerShip];
				var at = u.StationsById().First(s => s.Dockable && !s.IsBuildSite && s.Sector == me.Sector);
				Ship Make(bool cloak)
				{
					var s = FoOwn(u, "nomad", at);
					if (cloak) { s.Slots.Add(new ClassSlot { Type = "utility", Size = SlotSize.S }); s.Fit.Add("cloak_s"); s.RecomputeStats(u); }
					s.DockedAt = default; s.Position = me.Position + new Vec2(60f, 40f + 12f * u.Ships.Count % 7);
					return s;
				}
				_soA = Make(true).Id; _soB = Make(true).Id; _soC = Make(false).Id;
				Check(u.Rules.Cloaking && u.Ships[_soA].Stats.Cloak > 0f && u.Ships[_soC].Stats.Cloak <= 0f, "SO: Tarnfeld an A/B, keines an C");
				_m.TestFleetSelect(_soA);
				return false;
			}
			case 40:
			{
				var b = fs.TestCloakButton;
				Check(b is not null && b.State != Ui.Kit.KitButtonState.Disabled, "SO: Flotte zeigt den Schalter „Immer tarnen“ an A");
				b?.TestPress();
				return false;
			}
			case 44:
				Check(u.Ships[_soA].AutoCloak, $"SO: Taste schaltet „Immer tarnen“ an A an ({fs.TestMessage})");
				fs.TestHomeButton?.TestPress();
				return false;
			case 48:
			{
				Check(fs.TestTargetLabels.Count >= 2, $"SO: Heimatbasis-Liste hat „Automatisch“ und Stationen ({string.Join(",", fs.TestTargetLabels)})");
				fs.TestTargetButton(1)?.TestPress();
				return false;
			}
			case 52:
			{
				var a = u.Ships[_soA];
				Check(a.HomeChosen && u.Stations.ContainsKey(a.HomeBase), $"SO: Heimatbasis gewählt ({fs.TestMessage})");
				Check(fs.TestHomeButton is { } hb && hb.Sub.Contains("gewählt"), "SO: Taste zeigt „gewählt“");
				_m.TestFleetSelect(_soC);
				return false;
			}
			case 58:
			{
				var b = fs.TestCloakButton;
				Check(b is not null && b.State == Ui.Kit.KitButtonState.Disabled && b.Sub.Contains("Tarnfeld"), $"SO: ohne Tarnfeld ist der Schalter gesperrt und nennt den Grund ({b?.Sub})");
				_m.Session.RunTicks(30);
				return false;
			}
			case 62:
				Check(u.Ships[_soA].Cloaked, "SO: A tarnt nach ein paar Takten von selbst");
				Check(!u.Ships[u.PlayerShip].Cloaked && !u.Ships[u.PlayerShip].AutoCloak, "SO: das aktive Schiff bleibt unberührt");
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets);
				hud.CcAssets.TestSetMulti(true);
				hud.CcAssets.TestMultiSelect(new[] { _soA, _soB });
				return false;
			case 68:
			{
				var b = hud.CcAssets.TestMultiButton("optcloak");
				Check(b is not null && b.State != Ui.Kit.KitButtonState.Disabled, "SO: Mehrfachwahl zeigt „Immer tarnen“ für alle");
				b?.TestPress();
				return false;
			}
			case 72:
				Check(u.Ships[_soA].AutoCloak && u.Ships[_soB].AutoCloak, $"SO: Mehrfachwahl: beide Schiffe „Immer tarnen“ ({hud.CcAssets.TestMultiMessage})");
				hud.CcAssets.TestMultiButton("opthome")?.TestPress();
				return false;
			case 76:
				hud.CcAssets.TestMultiTarget(1)?.TestPress();
				return false;
			case 80:
				Check(u.Ships[_soA].HomeChosen && u.Ships[_soB].HomeChosen, $"SO: Mehrfachwahl: Heimatbasis für beide ({hud.CcAssets.TestMultiMessage})");
				hud.CcAssets.TestSetMulti(false);
				_m.TestOpenShipMenu(_soB, Ui.Screens.ShipMenuScreen.Tab.Command);
				return false;
			case 86:
			{
				var sm = hud.ShipMenu;
				Check(sm.TestOptionCloak is not null && sm.TestOptionHome is not null, "SO: Schiffsmenü → Befehl zeigt beide Optionen");
				sm.TestOptionCloak?.TestPress();
				return false;
			}
			case 90:
				Check(!u.Ships[_soB].AutoCloak, "SO: Schiffsmenü schaltet „Immer tarnen“ aus");
				hud.ShipMenu.TestOptionHome?.TestPress();
				return false;
			case 94:
				Check(hud.ShipMenu.TestOptionTargets.Count >= 2, "SO: Schiffsmenü: Heimatbasis-Liste");
				hud.ShipMenu.TestOptionTargets.FirstOrDefault()?.TestPress();   // „Automatisch“
				return false;
			case 98:
				Check(!u.Ships[_soB].HomeChosen, "SO: „Automatisch“ nimmt die Wahl zurück");
				return true;
		}
		return false;
	}
}
