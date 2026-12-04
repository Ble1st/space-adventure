using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 186 (Welle N): (1) eine Fraktion, die der Spieler im Krieg besiegt hat, will eine KI-Fraktion eingliedern — große Meldung mit Restzeit
/// und Vorrang des Siegers; (2) eigene Wirtschaftsstation mit leerer Kasse bekommt Betriebsgeld; (3) echter Tipp auf „Politik“ öffnet „Deine Fraktion“
/// mit den Zeilen „Betriebsgeld eigener Stationen“ und der geglätteten Fiskalbremse.
/// </summary>
public partial class SelfTest
{
	FactionId _wnA, _wnB;
	StationId _wnFarm;

	bool WelleNStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.PlayerAnnexPriority && r.PlayerStationOperating && r.PlayerFiscalSmooth && r.GuardsSideAware && r.YardRescue, "WN: Welle-N-Regeln an");
				var me = u.PlayerFaction!.Value;
				var npc = u.NpcFactionIds().Where(x => !Bandits.IsEstablished(u, x) && Wars.CanWage(u, x)).ToList();
				_wnA = npc[0]; _wnB = npc[1];
				u.Actors[_wnA].Treasury.Credits = 3_000_000f;
				// B besiegt: im Krieg mit dem Spieler und mit A, alle B-Sektoren gehen an A
				Wars.Declare(u, _wnA, _wnB);
				Wars.Declare(u, _wnB, me);
				foreach (var sec in u.Sectors.Values.Where(s => s.Owner == _wnB)) sec.Owner = _wnA;
				AiAnnexRules.Step(u);
				Check(PlayerAnnexClaim.PlayerWon(u, _wnB), "WN: Sieg des Spielers gemerkt");
				return false;
			}
			case 10:
			{
				string alert = hud.TestAlert;
				Check(alert.Contains("gliedert") && alert.Contains("Vorrang"), $"WN: große Meldung mit Vorrang des Siegers ({alert})");
				Check(alert.Contains("in ") && alert.Contains(":"), $"WN: Meldung nennt die Restzeit ({alert})");
				// (2) eigene Sektor-Behörde (Sektor für die Fiskalschwellen) und eigene Farm mit leerer Kasse
				var me = u.PlayerFaction!.Value;
				var hqType = u.StationTypes.Values.First(t => t.Government == GovernmentKind.SectorHq);
				var sec = u.Sectors.Values.OrderBy(s => s.Owner.Value == 0 ? 0 : 1).ThenBy(s => s.Id.Value).First(s => s.Owner.Value == 0);
				for (int i = 0; i < 8 && sec.Owner != me; i++)
				{
					var spot = Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), hqType.Radius, hqType.Radius + 25f, 300f * Mathf.Max(1f, sec.Scale));
					if (spot is null) break;
					var st = SpaceSim.Core.Content.StationFactory.Create(u, u.NewStationId(), hqType, SpaceSim.Core.Content.StationFactory.BuiltName(u, hqType, sec.Id), sec.Id, spot.Value, u.PlayerActor);
					u.AddStation(st);
					SectorControl.Update(u, sec);
				}
				var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
				farm.Owner = u.PlayerActor;
				farm.Credits = 0f;
				_wnFarm = farm.Id;
				u.Player.Treasury.Credits = 5_000_000f;
				PlayerStationOperating.Step(u, u.Rules.DayTicks);
				Check(farm.Credits > 0f && farm.Credits <= u.Rules.PlayerStationOperatingPerDay + 1f, $"WN: Betriebsgeld für die eigene Farm ({farm.Credits:0} Cr)");
				FiscalSmooth.Update(u, 100);
				Check(FiscalSmooth.Has(u), "WN: Fiskalschwellen mitgeführt");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 12: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 16: PressButton(hud.CcComms, "Politik", true); return false;
			case 18: PressButton(hud.CcComms, "Politik", false); return false;
			case 28:
			{
				Check(hud.Screens.Current == hud.CcMyFaction, $"WN: Reiter „Politik“ öffnet „Deine Fraktion“ ({hud.Screens.Current?.Id})");
				string op = hud.CcMyFaction.TestOperatingLine, fis = hud.CcMyFaction.TestFiscalLine;
				Check(op.Contains("Betriebsgeld"), $"WN: „Deine Fraktion“ zeigt das Betriebsgeld ({op})");
				Check(fis.Contains("geglättet"), $"WN: Fiskalbremse geglättet ({fis})");
				Check(Labels(hud.CcMyFaction).Any(l => l.IsVisibleInTree() && l.Text.Contains("Betriebsgeld")), "WN: Betriebsgeld-Zeile sichtbar");
				_m.TestCloseCommand();
				foreach (var w in u.Wars.ToList()) Wars.MakePeace(u, w, "selftest");
				return true;
			}
		}
		return false;
	}
}
