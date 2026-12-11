using System.Linq;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 208 (Stufe A „Verfolgen und Schießen“, rules.simpleCombat an): im Überfall gibt es keinen Kampfmodus im Flug-HUD — keine Tasten
/// „Nächster Gegner“/„Ergeben“/„Ziel folgen“, keine Fluchtzeile, kein Countdown in der Meldung; Waffenschächte und FEUER bleiben bedienbar; der Funk
/// bietet Schutzgeld und Fracht abwerfen an.
/// </summary>
public partial class SelfTest
{
	ShipId _scRaider;

	bool SimpleCombatStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: Game.GameSession.TestForceSimpleCombat = true; _m.TestMenu("new:fighter"); return false;
			case 10:
			{
				Check(u.Rules.SimpleCombat, "SC: Regel simpleCombat an");
				var me = u.Ships[u.PlayerShip];
				me.Cargo[u.FindGood("food")!.Id] = 30f;
				u.Player.Treasury.Credits = 5000f;
				var raider = u.ShipsById().First(ThreatMap.IsRaider);
				if (raider.Transit is not null) u.FinishTransit(raider);
				raider.Order = null; raider.DockedAt = default;
				if (raider.Sector != me.Sector) u.MoveShip(raider, me.Sector);
				raider.Position = me.Position + new Vec2(45f, 0f);
				_scRaider = raider.Id;
				u.PendingEncounters.RemoveAll(x => x.Target == me.Id);
				var pe = new PendingEncounter { Kind = EncounterKind.Raid, Source = raider.Id, Target = me.Id, Sector = me.Sector, DueTick = u.Tick + 4000 };
				u.PendingEncounters.Add(pe);
				u.Events.Publish(new EncounterWarning(EncounterKind.Raid, me.Sector, raider.Id, me.Id, pe.DueTick, "Piraten! Testbande nimmt Kurs auf dich — andocken oder den Sektor verlassen (15 s)."));
				return false;
			}
			case 30:
			{
				_m.SyncHudForTest();
				var fl = hud.Flight;
				Check(!fl.TestNextEnemyVisible, "SC: keine Taste „Nächster Gegner“");
				Check(!fl.TestSurrenderVisible, "SC: keine Taste „Ergeben“");
				Check(!fl.TestAimAssistVisible, "SC: keine Taste „Ziel folgen“");
				Check(fl.TestEscapeStatus.Length == 0, "SC: keine Fluchtzeile");
				string al = hud.TestAlert;
				Check(al.Length > 0 && !al.Contains(" s)") && !System.Text.RegularExpressions.Regex.IsMatch(al, @"in \d+ s"), $"SC: Funkmeldung ohne Countdown („{al}“)");
				Check(fl.TestFireRect.Size.X > 0, "SC: FEUER-Taste vorhanden");
				Check(_m.TestSelectShip(_scRaider), "SC: Raider per Auswahl als Ziel");
				hud.Flight.SetScanOpen(true); _m.TestRefreshScan();
				return false;
			}
			case 40: _m.TestRefreshScan(); return false;
			case 45: TapKit(hud.Flight.Scan.TestHailButton, true, "Funk"); return false;
			case 48: TapKit(hud.Flight.Scan.TestHailButton, false, "Funk"); return false;
			case 55:
				Check(hud.Flight.HailOpen, "SC: Funk öffnet sich");
				Check(hud.Flight.Hail.TestTopic("Schutzgeld") is not null, "SC: Funk bietet Schutzgeld");
				Check(hud.Flight.Hail.TestTopic("Fracht abwerfen") is not null, "SC: Funk bietet „Fracht abwerfen“ (Ergeben)");
				return false;
			case 60:
				hud.Flight.SetHailOpen(false);
				u.PendingEncounters.RemoveAll(x => x.Target == u.PlayerShip);
				Game.GameSession.TestForceSimpleCombat = false;
				return true;
		}
		return false;
	}
}
