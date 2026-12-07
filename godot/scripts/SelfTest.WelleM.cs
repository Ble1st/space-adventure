using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 185 (Welle M): (1) eine KI-Fraktion gliedert eine besiegte KI-Fraktion ein — Meldung; (2) die Spielerfraktion hält genug Sektoren, die
/// Koalition entsteht (große Meldung); (3) Comms → Diplomatie (echte Tipps): das Detail eines Mitglieds zeigt die Zeile „Koalition“; (4) ein echter Tipp auf
/// „Politik“ öffnet „Deine Fraktion“ mit der Koalitionszeile (Sektoranteil, Zerfallsschwelle).
/// </summary>
public partial class SelfTest
{
	FactionId _wmA, _wmB, _wmC;

	bool WelleMStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.AiAnnex && r.Coalition && r.AiFleetScaling, "WM: Welle-M-Regeln an");
				var npc = u.NpcFactionIds().Where(x => !Bandits.IsEstablished(u, x) && Wars.CanWage(u, x)).ToList();
				_wmA = npc[0]; _wmB = npc[1]; _wmC = npc[2];
				foreach (var x in npc) u.Actors[x].Treasury.Credits = 2_000_000f;
				// (1) C verliert alle Sektoren an A (Krieg), die Frist ist abgelaufen → A gliedert ein
				Wars.Declare(u, _wmA, _wmC);
				foreach (var sec in u.Sectors.Values.Where(s => s.Owner == _wmC)) sec.Owner = _wmA;
				WelleMState.Of(u).DefeatedSince[_wmC.Value] = u.Tick - r.AiAnnexGraceTicks;
				WelleNState.Of(u).RivalSince[_wmC.Value] = u.Tick - r.AiAnnexGraceTicks;   // Welle N (B2): die KI-Frist zählt ab dem Auftreten der Konkurrenz
				bool done = AiAnnexRules.Step(u);
				Check(done && !u.IsNpcFaction(_wmC), $"WM: KI gliedert die besiegte Fraktion ein ({AiAnnexRules.Issue(u, _wmA, _wmC) ?? "ok"})");
				return false;
			}
			case 8:
			{
				Check(_m.TestWelleMText.Contains("gliedert") && _m.TestWelleMText.Contains("ein"), $"WM: Meldung zur KI-Eingliederung ({_m.TestWelleMText})");
				// (2) die Spielerfraktion bekommt genug Sektoren (zuerst herrenlose)
				var me = u.PlayerFaction!.Value;
				int need = 4;
				var hqType = u.StationTypes.Values.First(t => t.Government == GovernmentKind.SectorHq);
				foreach (var sec in u.Sectors.Values.Where(s => !SpaceSim.Core.Simulation.JumpOnlySectors.Is(u, s)).OrderBy(s => s.Owner.Value == 0 ? 0 : 1).ThenBy(s => s.Id.Value).ToList())
				{
					if (need <= 0) break;
					if (sec.Owner == me || (sec.Owner.Value != 0 && Bandits.IsEstablished(u, sec.Owner))) continue;
					// echte Sektor-Behörden des Spielers (Einfluss), damit die Sektorkontrolle den Besitz hält
					for (int i = 0; i < 8 && sec.Owner != me; i++)
					{
						var spot = Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), hqType.Radius, hqType.Radius + 25f, 300f * Mathf.Max(1f, sec.Scale));
						if (spot is null) break;
						var st = SpaceSim.Core.Content.StationFactory.Create(u, u.NewStationId(), hqType, SpaceSim.Core.Content.StationFactory.BuiltName(u, hqType, sec.Id), sec.Id, spot.Value, u.PlayerActor);
						u.AddStation(st);
						SectorControl.Update(u, sec);
					}
					if (sec.Owner == me) need--;
				}
				u.Player.Treasury.Credits = 5_000_000f;   // Behörden bezahlt (sonst kein Einfluss)
				CoalitionRules.Step(u);
				var c = CoalitionRules.Current(u);
				Check(c is not null && c.Members.Contains(_wmA.Value) && c.Members.Contains(_wmB.Value) && Alliances.Allied(u, _wmA, _wmB),
					$"WM: Koalition entsteht ({CoalitionRules.StatusLine(u)})");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 10: Check(_m.TestWelleMText.Contains("Koalition gegen dich"), $"WM: große Meldung zur Koalition ({_m.TestWelleMText})"); return false;
			case 12: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 14: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 16: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 18: hud.CcComms.TestSelectFaction(_wmA); hud.Screens.Current?.Refresh(); return false;
			case 24:
			{
				string row = hud.CcComms.TestCoalitionRow;
				Check(row.Contains("Koalition gegen dich"), $"WM: Diplomatie-Detail zeigt die Koalition ({row})");
				Check(Labels(hud.CcComms).Any(l => l.IsVisibleInTree() && l.Text.Contains("Koalition gegen dich")), "WM: Koalitionszeile sichtbar");
				return false;
			}
			case 26: PressButton(hud.CcComms, "Politik", true); return false;
			case 28: PressButton(hud.CcComms, "Politik", false); return false;
			case 38:
			{
				Check(hud.Screens.Current == hud.CcMyFaction, $"WM: Reiter „Politik“ öffnet „Deine Fraktion“ ({hud.Screens.Current?.Id})");
				string line = hud.CcMyFaction.TestCoalitionLine;
				Check(line.Contains("Koalition gegen dich") && line.Contains("zerfällt"), $"WM: „Deine Fraktion“ zeigt die Koalition ({line})");
				Check(Labels(hud.CcMyFaction).Any(l => l.IsVisibleInTree() && l.Text.Contains("Koalition gegen dich")), "WM: Koalitionszeile in „Deine Fraktion“ sichtbar");
				_m.TestCloseCommand();
				CoalitionRules.Dissolve(u, "share");
				foreach (var w in u.Wars.Where(w => w.Involves(u.PlayerFaction!.Value)).ToList()) Wars.MakePeace(u, w, "selftest");
				u.Player.Treasury.Credits = 5_000_000f;
				return true;
			}
		}
		return false;
	}
}
