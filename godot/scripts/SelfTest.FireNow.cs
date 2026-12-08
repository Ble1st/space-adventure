using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 198 (Kampf „Feuer sofort“ und Stationsverteidigung, docs/KAMPF.md): Kriegstest (Bollwerk), Sektor-HQ Beta antippen (nur Auswahl — kein
/// Scharfschalten), ein echter Tipp auf „FEUER“ → die Waffen treffen die Station sofort (keine Zweitippbestätigung), ein kurzer Verbrechenshinweis, die Station
/// ist Feuerziel; die Fraktion ruft Alarm und NPC-Verteidiger treten auf ihrer Seite ins Gefecht.
/// </summary>
public partial class SelfTest
{
	StationId _fnHq;
	Vector2 _fnAt;
	float _fnBefore;
	List<SimEvent>? _fnEvents;
	int _fnShotFrame;

	bool FireNowStage(int f)
	{
		var u = _m.Session.U;
		var fl = _m.HudRef.Flight;
		switch (f)
		{
			case 1: _m.TestMenu("new:war"); return false;
			case 8:
			{
				Check(u.Rules.FactionDefendsStations && u.Rules.CombatManeuvers, "Feuer sofort: Stationsverteidigung und Manöver in der Standardwelt an");
				var me = u.Ships[u.PlayerShip];
				var hq = u.StationsById().Where(s => s.Sector == u.PlayerSector && s.TypeKey == "sector_hq").OrderBy(s => Vec2.Distance(s.Position, me.Position)).FirstOrDefault();
				if (hq is null) { Fail("Feuer sofort: kein Sektor-HQ im Startsektor des Kriegstests"); return true; }
				_fnHq = hq.Id;
				var away = (me.Position - hq.Position).Normalized();
				var pos = hq.Position + away * (hq.Radius + 24f);
				_m.TestTeleportTo(pos);
				_m.Player.Heading = SpaceSim.Core.Flight.AimAssist.Bearing(pos, hq.Position);
				_m.TestSelectStation(hq.Id);
				_m.SyncHudForTest();
				Check(!_m.TestFight.AtStation, "Feuer sofort: Antippen wählt nur (keine scharfe Station)");
				_m.LastAttackHint = "";
				_fnBefore = StationCombat.Hull(u, hq) + StationCombat.Shield(u, hq);
				_fnEvents = new List<SimEvent>();
				u.Events.Raised += _fnEvents.Add;
				return false;
			}
			case 12: _fnAt = fl.TestFireRect.GetCenter(); Tap(_fnAt, true); return false;
			case 14: Tap(_fnAt, false); _fnShotFrame = f; return false;
			case 16:
			{
				int shots = _fnEvents!.OfType<ShotAtStation>().Count(s => s.Station == _fnHq && s.Shooter == u.PlayerShip);
				Check(shots > 0, $"Feuer sofort: ein Tipp auf „FEUER“ schießt sofort auf die gewählte Station ({shots} Schüsse)");
				Check(_m.TestFight.AtStation && _m.TestFight.StationTarget == _fnHq, "Feuer sofort: die Station ist danach Feuerziel");
				Check(Siege.Of(u, _fnHq) is not null, "Feuer sofort: der erste Schuss eröffnet die Belagerung");
				string t = _m.LastAttackHint;
				Check(t.Contains("Verbrechen"), $"Feuer sofort: ein kurzer Verbrechenshinweis ({t})");
				return false;
			}
			default:
				if (f <= 16) return false;
				var ship = u.Ships[u.PlayerShip];
				ship.Hull = ship.MaxHull; ship.Systems.ShieldMissing = 0f; ship.Systems.SectorMissing = null;   // geprüft wird die Verteidigung, nicht das Überleben
				if (!u.Stations.TryGetValue(_fnHq, out var st)) { Fail("Feuer sofort: Station verschwunden"); return true; }
				if (f == 60)
					Check(StationCombat.Hull(u, st) + StationCombat.Shield(u, st) < _fnBefore - 1f, $"Feuer sofort: die Station nimmt Schaden ({_fnBefore:0} → {StationCombat.Hull(u, st) + StationCombat.Shield(u, st):0})");
				if (Siege.Of(u, _fnHq) is { } e && e.Participants.Any(p => p.Active && p.Side == 1 && p.Ship != u.PlayerShip && u.Ships.TryGetValue(p.Ship, out var s) && !s.IsPlayer) && f > 60)
				{
					Check(_fnEvents!.OfType<StationAlarmRaised>().Any(a => a.Station == _fnHq), "Feuer sofort: die Behörde ruft Alarm (Stationsverteidigung)");
					u.Events.Raised -= _fnEvents!.Add;
					_m.TestFight.ClearTarget(); _m.TestFight.AutoFire = false;
					return true;
				}
				if (f > 60 * 40) { Fail("Feuer sofort: kein NPC-Verteidiger in 40 s"); u.Events.Raised -= _fnEvents!.Add; return true; }
				return false;
		}
	}
}
