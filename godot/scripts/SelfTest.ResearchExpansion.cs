using System;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 191 (Ausbau Punkt 7, Forschung): am Forschungsinstitut der Union läuft „Tiefbau-Schürfer“ (60 % erforscht); drei echte Tipps auf
/// „10000 Cr“ im Bereich „Forschung“ bringen den Anteil des Spielers auf 30 % — die Frühzugangszeile wächst mit, nach dem dritten Tipp ist der
/// Frühzugang erhalten (Meldung, Spielerfraktion hat das Projekt, die Union noch nicht). An der Werft der Union ist der Excavator für den Spieler danach
/// nicht mehr gesperrt.
/// </summary>
public partial class SelfTest
{
	StationId _r7Lab;
	int _r7Locked;

	bool ResearchExpansionStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		var union = new FactionId(1);
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.ResearchExpansion && r.ResearchEarlyAccess && r.ResearchRegression && r.ResearchActive, "R7: Regeln Ausbau Punkt 7 an");
				Check(u.FindGood("medicine") is not null && u.Stations.Values.Any(s => s.TypeKey == "pharma_lab"), "R7: Medizin und Pharmalabor in der Welt");
				u.Player.Treasury.Credits = 1_000_000f;
				var fac = u.Factions[union];
				foreach (var k in new[] { "fusion_mk3", "precision_lasers" })
					if (!fac.Research.IsCompleted(k)) Research.AddPoints(u, fac, u.Research.Get(k)!, u.Research.Get(k)!.Points);
				fac.Research.Current = "deep_mining"; fac.Research.Commissioned = true;
				fac.Research.Progress["deep_mining"] = 3000f;
				var yard = u.StationsById().First(s => s.TypeKey == "shipyard" && Research.TechOf(u, s) == union);
				_r7Locked = ShipDealerService.Quote(u, yard, u.Ships[u.PlayerShip], "excavator")?.Locked is null ? 0 : 1;
				Check(_r7Locked == 1, "R7: Excavator an der Unionswerft vorher gesperrt");
				_r7Lab = Research.StationsOf(u, union).First().Id;
				_m.TestDockAt(_r7Lab);
				return false;
			}
			case 30:
				_m.TestOpenDockArea(Ui.Screens.DockAreas.Research);
				Check(_m.TestScreenOpen("dock.research"), "R7: Bereich „Forschung“ offen");
				return false;
			case 34:
				Check(hud.DockResearch.TestAccessLine.Contains("Frühzugang") && hud.DockResearch.TestAccessLine.Contains("0 %"),
					$"R7: Frühzugangszeile vor dem Tipp ({hud.DockResearch.TestAccessLine})");
				return false;
			case >= 40 and <= 46: return WoTap(hud.DockResearch, b => b.Text == "10000 Cr", f - 40, "10000 Cr");
			case >= 52 and <= 58: return WoTap(hud.DockResearch, b => b.Text == "10000 Cr", f - 52, "10000 Cr");
			case 60:
				Check(Mathf.IsEqualApprox(ResearchAccess.PlayerPoints(u, union, "deep_mining"), 1000f), $"R7: zwei Tipps = 1000 FP ({ResearchAccess.PlayerPoints(u, union, "deep_mining"):0})");
				Check(!ResearchAccess.PlayerHas(u, "deep_mining"), "R7: bei 20 % noch kein Frühzugang");
				hud.DockResearch.Refresh();
				return false;
			case 62:
				Check(hud.DockResearch.TestAccessLine.Contains("20 %"), $"R7: Zeile zeigt 20 % ({hud.DockResearch.TestAccessLine})");
				return false;
			case >= 64 and <= 70: return WoTap(hud.DockResearch, b => b.Text == "10000 Cr", f - 64, "10000 Cr");
			case 76:
			{
				Check(ResearchAccess.PlayerHas(u, "deep_mining"), "R7: dritter Tipp (30 %) gibt Frühzugang");
				Check(!u.Factions[union].Research.IsCompleted("deep_mining"), "R7: die Union selbst hat es noch nicht");
				Check(u.PlayerFaction is { } me && u.Factions[me].Research.IsCompleted("deep_mining"), "R7: Spielerfraktion hat das Projekt");
				Check(hud.DockResearch.TestMessage.Contains("Frühzugang"), $"R7: Meldung nennt den Frühzugang ({hud.DockResearch.TestMessage})");
				Check(_m.TestResearchText.Contains("Frühzugang"), $"R7: große Meldung ({_m.TestResearchText})");
				hud.DockResearch.Refresh();
				return false;
			}
			case 78:
			{
				Check(hud.DockResearch.TestAccessLine.Contains("erhalten"), $"R7: Zeile „erhalten“ ({hud.DockResearch.TestAccessLine})");
				var yard = u.StationsById().First(s => s.TypeKey == "shipyard" && Research.TechOf(u, s) == union);
				Check(ShipDealerService.Quote(u, yard, u.Ships[u.PlayerShip], "excavator")?.Locked is null, "R7: Excavator an der Unionswerft für den Spieler frei");
				_m.TestUndock();
				return false;
			}
			case 90: return true;
		}
		return false;
	}
}
