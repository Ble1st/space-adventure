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
	int _scSamples, _scNear, _scBowOk, _scClose;
	float _scMin = 1e9f;

	bool SimpleCombatStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		// Stufe A, Bewegung: nach dem Angriffsbeginn (Ende der Funkfrist) folgt und schießt der Kaperer — er bleibt in Waffenreichweite, die Nase zeigt auf
		// das Ziel, und er kommt dem Ziel nie näher als der Mindestabstand (Ersatz für frühere Kreis-/Vorbeiflugannahmen; die Altstufen prüften keine Bahnen)
		if (f > 62 && f < 700 && u.Fights.Of(u.PlayerShip) is { Spatial: true } fight && fight.Of(_scRaider) is { Active: true } rp && fight.Of(u.PlayerShip) is { } pp)
		{
			var to = pp.Pos - rp.Pos; float d = to.Length;
			_scSamples++; _scMin = System.MathF.Min(_scMin, d);
			if (d <= 80f) _scNear++;
			if (d > 0.01f && (rp.Dir.X * to.X + rp.Dir.Y * to.Y) / d > 0.5f) _scBowOk++;
			if (d < 4f) _scClose++;
		}
		switch (f)
		{
			case 1: _m.TestMenu("new:fighter"); return false;
			case 10:
			{
				Check(u.Rules.SimpleCombat, "SC: Regel simpleCombat an");
				var me = u.Ships[u.PlayerShip];
				// weg von jeder Station, sonst „entkommt“ der Spieler dem Überfall (Raumgefecht braucht freien Raum)
				_m.TestTeleportTo(SpaceSim.Core.Combat.CombatSpace.Clear(u, u.PlayerSector, me.Position + new Vec2(0f, -400f)));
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
				{
					// der Kaperer steht beim Spieler (die Piratenbefehle können ihn in den 60 Bildern weggeschickt haben), dann läuft die Frist ab
					var me = u.Ships[u.PlayerShip]; var rd = u.Ships[_scRaider];
					if (rd.Command is not null) SpaceSim.Core.Simulation.Commands.Cancel(u, rd);
					if (rd.Transit is not null) u.FinishTransit(rd);
					if (rd.Sector != me.Sector) u.MoveShip(rd, me.Sector);
					rd.DockedAt = default; rd.Order = null; rd.NextThinkTick = u.Tick + 100000; rd.Position = me.Position + new Vec2(45f, 0f);
					var pe = u.PendingEncounters.FirstOrDefault(x => x.Target == u.PlayerShip && x.Source == _scRaider);
					if (pe is null) { pe = new PendingEncounter { Kind = EncounterKind.Raid, Source = _scRaider, Target = me.Id, Sector = me.Sector, DueTick = u.Tick }; u.PendingEncounters.Add(pe); }
					pe.DueTick = u.Tick;
				}   // Frist abgelaufen: der Angriff beginnt
				return false;
			case 700:
				Check(_scSamples >= 20, $"SC: Gefecht lief räumlich ({_scSamples} Proben; Lage „{_m.LastSecurityMessage}“, Gefecht {u.Fights.Of(u.PlayerShip) is not null})");
				Check(_scSamples == 0 || _scNear >= _scSamples * 0.7f, $"SC: Kaperer bleibt in Waffenreichweite ({_scNear}/{_scSamples})");
				Check(_scSamples == 0 || _scBowOk >= _scSamples * 0.6f, $"SC: Nase zeigt auf das Ziel ({_scBowOk}/{_scSamples})");
				Check(_scClose == 0, $"SC: nie unter dem Mindestabstand (kleinster {_scMin:0.0})");
				foreach (var e in u.PendingEncounters.Where(x => x.Target == u.PlayerShip).ToList()) u.PendingEncounters.Remove(e);
				if (u.Fights.Of(u.PlayerShip) is { } fe && fe.Of(u.PlayerShip) is { Active: true } fp) SpaceSim.Core.Combat.Engage.Leave(u, fe, fp, CombatExit.Fled);
				return true;
		}
		return false;
	}
}
