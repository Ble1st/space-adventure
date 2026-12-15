using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 350 („Dynamisches Gefecht“): neues Spiel mit den Regeln der Standardwelt (Schalter <c>combatDynamics</c> an). Ein Falke (Streife) stellt
/// im Spielersektor einen Korsaren. Gemessen wird die Bahn des Falken relativ zum Korsaren über rund 75 Ticks: er darf nicht kreisen (wenige Netto-Umläufe),
/// muss mehrere Anläufe fliegen (lokale Abstandsminima, Phasen Anflug/Vorbeiflug/Ausbrechen) und mit etwa seinem Reisetempo fliegen (vorher ein Viertel).
/// Zusätzlich folgt der angezeigte Marker der Simulationsbahn (die Ansicht glättet die Bewegung nicht weg).
/// </summary>
public partial class SelfTest
{
	ShipId _kdA, _kdB;
	Encounter? _kdE;
	long _kdTick = -1;
	float _kdMarkerSum, _kdAngle, _kdPrevAng = float.NaN, _kdMaxSpeed, _kdLastD = float.NaN, _kdPrevD = float.NaN, _kdMarkerDev;
	int _kdMinima, _kdTicks, _kdMarkerSamples;
	readonly HashSet<RunPhase> _kdPhases = new();

	bool KampfdynamikStage(int f)
	{
		var u = _m.Session.U;
		if (_kdE is not null && f > 30 && f < 1230 && _kdE.Of(_kdA) is { Active: true } pa && _kdE.Of(_kdB) is { Active: true } pb)
		{
			if (u.Tick != _kdTick)
			{
				_kdTick = u.Tick; _kdTicks++;
				_kdPhases.Add(pa.Run);
				var rel = pa.Pos - pb.Pos;
				float ang = Mathf.Atan2(rel.Y, rel.X), d = rel.Length;
				if (!float.IsNaN(_kdPrevAng)) _kdAngle += Mathf.Wrap(ang - _kdPrevAng, -Mathf.Pi, Mathf.Pi);
				_kdPrevAng = ang;
				if (!float.IsNaN(pa.PrevPos.X)) _kdMaxSpeed = Mathf.Max(_kdMaxSpeed, (pa.Pos - pa.PrevPos).Length / SimClock.TickInterval);
				if (!float.IsNaN(_kdPrevD) && !float.IsNaN(_kdLastD) && _kdLastD < _kdPrevD - 0.5f && d > _kdLastD + 0.5f) _kdMinima++;
				_kdPrevD = _kdLastD; _kdLastD = d;
			}
			var mk = _m.TestView.ShipMarkers().FirstOrDefault(m => m.Id == _kdA);
			if (mk.Id == _kdA && !float.IsNaN(pa.PrevPos.X))
			{
				// Marker liegt zwischen PrevPos und Pos (Interpolation im Tick): Abstand zur Strecke
				var seg = pa.Pos - pa.PrevPos; float len2 = seg.X * seg.X + seg.Y * seg.Y;
				float t = len2 < 1e-6f ? 0f : Mathf.Clamp(((mk.Pos - pa.PrevPos).X * seg.X + (mk.Pos - pa.PrevPos).Y * seg.Y) / len2, 0f, 1f);
				{ float dv = Vec2.Distance(mk.Pos, pa.PrevPos + seg * t); _kdMarkerDev = Mathf.Max(_kdMarkerDev, dv); _kdMarkerSum += dv; }
				_kdMarkerSamples++;
			}
		}
		switch (f)
		{
			case 1: _m.TestNewRules = true; _m.TestMenu("new:war"); return false;
			case 8:
			{
				_m.TestNewRules = false;
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.PlayerRaids = false;
				u.Rules.FixedMounts = false; u.Rules.LineOfFire = false; u.Rules.StationGiantGuns = false;   // misst die Bewegung, nicht die Entscheidung (wie Stufe 220)
				return false;
			}
			case 30:
			{
				Check(u.Rules.CombatDynamics, "Kampfdynamik: Schalter in der Standardwelt an");
				var me = u.Ships[u.PlayerShip];
				var cop0 = u.ShipsById().First(ThreatMap.IsPolice);
				var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
				var a = WorldBuilder.NewShip(u, u.NewShipId(), cop0.Role, cop0.Owner, u.PlayerSector, 0f, 0f, "falcon");
				u.AddShip(a);
				var b = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, u.PlayerSector, 0f, 0f, "corsair");
				u.AddShip(b);
				float h = _m.TestHeadingRad;
				var away = new Vec2(Mathf.Cos(h + 2f), -Mathf.Sin(h + 2f));
				a.Position = CombatSpace.Clear(u, u.PlayerSector, me.Position + away * 300f); a.DockedAt = default;
				b.Position = CombatSpace.Clear(u, u.PlayerSector, a.Position + away * 20f); b.DockedAt = default;
				_kdA = a.Id; _kdB = b.Id;
				_kdE = Engage.StartIntercept(u, a, b);
				Check(_kdE.Spatial, "Kampfdynamik: Gefecht im Spielersektor räumlich");
				return false;
			}
			case 1230:
			{
				var a = u.Ships.GetValueOrDefault(_kdA);
				float travel = a is null ? 40f : Travel.SpeedOf(a) / SimClock.TickInterval;
				float turns = Mathf.Abs(_kdAngle) / Mathf.Tau;
				string phases = string.Join(",", _kdPhases.Select(p => p.ToString()));
				GD.Print($"Kampfdynamik: {_kdTicks} Ticks, netto {turns:0.00} Umläufe, {_kdMinima} Anläufe, Phasen {phases}, Höchsttempo {_kdMaxSpeed:0.0} m/s (Reise {travel:0.0}), Marker-Abweichung {_kdMarkerDev:0.00} m ({_kdMarkerSamples} Bilder)");
				Check(_kdTicks >= 40, $"Kampfdynamik: Gefecht lief lang genug ({_kdTicks} Ticks)");
				Check(turns < 1.5f, $"Kampfdynamik: kein Kreisen ({turns:0.00} Netto-Umläufe in {_kdTicks} Ticks)");
				Check(_kdMinima >= 2, $"Kampfdynamik: mehrere Anläufe ({_kdMinima} Abstandsminima)");
				Check(_kdPhases.Contains(RunPhase.Attack) && _kdPhases.Contains(RunPhase.Break), $"Kampfdynamik: Anflug und Ausbrechen ({phases})");
				Check(_kdMaxSpeed > travel * 0.7f, $"Kampfdynamik: Gefechtstempo nahe Reisetempo ({_kdMaxSpeed:0.0} von {travel:0.0} m/s)");
				// die Ansicht weicht sich nahe beieinander fliegende Schiffe rein optisch aus (Avoidance, bis ein paar Meter beim Vorbeiflug in 10 m): im Mittel auf der Bahn, höchstens wenige Meter daneben
				float meanDev = _kdMarkerSamples > 0 ? _kdMarkerSum / _kdMarkerSamples : 99f;
				Check(_kdMarkerSamples > 100 && meanDev < 1.5f && _kdMarkerDev < 6f, $"Kampfdynamik: Marker folgt der Bahn (Mittel {meanDev:0.00} m, höchstens {_kdMarkerDev:0.00} m)");
				return true;
			}
		}
		return false;
	}
}
