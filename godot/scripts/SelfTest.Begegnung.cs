using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 220 („NPC-Bewegung bei Begegnungen“): neues Spiel mit den echten Reichweiten und dem Schalter an. Ein Falke (Streife) stellt im Spielersektor
/// einen Korsaren, 250 m vom Spielerschiff: das Gefecht beginnt im Startabstand nach Ausrüstung (größer als der alte feste Wert), die Schiffe fliegen sichtbar
/// heran und bewegen sich quer zur Linie (Ausweichen/Vorbeiflug). Das aktive Spielerschiff ist kein Teilnehmer und wird weder bewegt noch gedreht.
/// </summary>
public partial class SelfTest
{
	ShipId _bgA, _bgB;
	float _bgStart, _bgMin = float.MaxValue, _bgHeading;
	int _bgQuer;
	Vec2 _bgMe;
	Encounter? _bgE;

	bool BegegnungStage(int f)
	{
		var u = _m.Session.U;
		if (_bgE is not null && f > 30 && f < 400 && _bgE.Of(_bgA) is { Active: true } pa && _bgE.Of(_bgB) is { Active: true } pb)
		{
			var rel = pb.Pos - pa.Pos;
			float d = rel.Length;
			_bgMin = Mathf.Min(_bgMin, d);
			var mv = pa.Pos - pa.PrevPos;
			if (d > 1e-3f && Mathf.Abs(mv.X * rel.Y - mv.Y * rel.X) / d > 0.05f) _bgQuer++;
		}
		switch (f)
		{
			case 1: _m.TestNewRules = true; _m.TestMenu("new:war"); return false;
			case 8:
			{
				_m.TestNewRules = false;
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.PlayerRaids = false;
				u.Rules.FixedMounts = false; u.Rules.LineOfFire = false; u.Rules.StationGiantGuns = false;   // misst die Bewegung: mit festen Stellungen endet das Gefecht, bevor der Anflug zu sehen ist (Stufe 240 prüft die neuen Regeln)
				return false;
			}
			case 30:
			{
				Check(u.Rules.EncounterMotion && u.Rules.RoleDistances, "Begegnung: Schalter in der Standardwelt an");
				var me = u.Ships[u.PlayerShip];
				_bgHeading = _m.TestHeadingRad;
				var cop0 = u.ShipsById().First(ThreatMap.IsPolice);
				var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
				var a = WorldBuilder.NewShip(u, u.NewShipId(), cop0.Role, cop0.Owner, u.PlayerSector, 0f, 0f, "falcon");
				u.AddShip(a);
				var b = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, u.PlayerSector, 0f, 0f, "corsair");
				u.AddShip(b);
				var away = new Vec2(Mathf.Cos(_bgHeading + 2f), -Mathf.Sin(_bgHeading + 2f));
				a.Position = CombatSpace.Clear(u, u.PlayerSector, me.Position + away * 250f); a.DockedAt = default;
				b.Position = CombatSpace.Clear(u, u.PlayerSector, a.Position + away * 20f); b.DockedAt = default;
				_bgA = a.Id; _bgB = b.Id;
				_bgE = Engage.StartIntercept(u, a, b);
				Check(_bgE.Spatial, "Begegnung: Gefecht im Spielersektor räumlich");
				_bgStart = Vec2.Distance(_bgE.Of(a.Id)!.Pos, _bgE.Of(b.Id)!.Pos);
				float want = EncounterMotion.StartDistance(u, a, u.Rules.CombatStartDistance);
				Check(Mathf.Abs(_bgStart - want) < 2f && _bgStart > u.Rules.CombatStartDistance + 10f,
					$"Begegnung: Startabstand nach Ausrüstung ({_bgStart:0} m, Soll {want:0} m, alt {u.Rules.CombatStartDistance:0} m)");
				return false;
			}
			case 120:
			{
				_bgMe = u.Ships[u.PlayerShip].Position; _bgHeading = _m.TestHeadingRad;   // nach dem Abdocken: ab hier steht das Spielerschiff
				return false;
			}
			case 400:
			{
				Check(_bgMin < _bgStart - 10f, $"Begegnung: sichtbarer Anflug (Start {_bgStart:0} m, kleinster Abstand {_bgMin:0} m)");
				Check(_bgQuer > 3, $"Begegnung: Querbewegung des Falken (Ausweichen/Vorbeiflug, {_bgQuer} Bilder)");
				var me = u.Ships[u.PlayerShip];
				Check(_bgE is null || _bgE.Of(u.PlayerShip) is null, "Begegnung: das Spielerschiff ist kein Teilnehmer");
				Check(Vec2.Distance(me.Position, _bgMe) < 1f && Mathf.Abs(_m.TestHeadingRad - _bgHeading) < 0.01f,
					$"Begegnung: Spielerschiff weder bewegt noch gedreht ({Vec2.Distance(me.Position, _bgMe):0.00} m)");
				GD.Print($"Begegnung: Start {_bgStart:0} m, kleinster Abstand {_bgMin:0} m, Querbewegung {_bgQuer} Bilder");
				return true;
			}
		}
		return false;
	}
}
