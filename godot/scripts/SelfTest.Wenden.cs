using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 216 (Wenden und Steuerdüsen): drei Probe-Spielerschiffe (Falke S, Träger XL, Nomade S mit zwei Pods) drehen mit gleicher Eingabe — das kleine
/// mindestens dreimal so schnell, beide genau mit der Drehrate ihrer Größenklasse. Rechtskurve: Düsen Bug links + Heck rechts feuern, nie die Gegenseite;
/// Bremsen (Rückwärtsschub): Frontdüsen feuern, der Hauptantrieb ist aus; Beschleunigen: Schweif aus jeder Triebwerksdüse des Modells.
/// </summary>
public partial class SelfTest
{
	PlayerShip? _wnS, _wnL, _wnN;

	bool WendenStage(int f)
	{
		var u = _m.Session.U;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 10:
			{
				Check(u.Rules.SizeTurnRates && u.Rules.ThrustByMass, "WD: Regeln sizeTurnRates/thrustByMass an in der Standardwelt");
				PlayerShip Make(string key, float x)
				{
					var p = new PlayerShip(); _m.AddChild(p);
					p.SetModel(key, new Color(0.3f, 0.7f, 1f));
					var m = u.ShipModels[key]; var cls = u.ShipClasses[m.ClassKey];
					var st = ShipStats.Compute(cls, m.Fit.Select(k => k is null ? null : u.Modules[k]).ToList());
					p.Handling = ShipHandling.Of(u.Rules, cls.Size, st);
					p.Position = new Vector3(x, 0, 9000f); p.Heading = 0f;
					return p;
				}
				_wnS = Make("falcon", 0f); _wnL = Make("carrier", 200f); _wnN = Make("nomad", 400f);
				Check(_wnS.Visual is not null && _wnL.Visual is not null, "WD: Probeschiffe haben Modelle");
				Check(_wnS.Handling.TurnRad > _wnL.Handling.TurnRad * 3f, $"WD: Falke dreht ≥ 3× so schnell wie der Träger ({_wnS.Handling.TurnDeg:0}°/s gegen {_wnL.Handling.TurnDeg:0}°/s)");
				Check(_wnL.Handling.Accel < _wnS.Handling.Accel * 0.5f, $"WD: Träger beschleunigt träge ({_wnL.Handling.Accel:0.0} gegen {_wnS.Handling.Accel:0.0})");
				return false;
			}
			case 11:
			{
				float s0 = _wnS!.Heading, l0 = _wnL!.Heading;
				for (int i = 0; i < 30; i++)
				{
					_wnS.Step(1f / 60f, 1f, Vector2.Zero, 0f, 1f, _m.View); _wnS.Animate(0f, 1f / 60f);
					_wnL.Step(1f / 60f, 1f, Vector2.Zero, 0f, 1f, _m.View); _wnL.Animate(0f, 1f / 60f);
				}
				float ds = Mathf.Abs(_wnS.Heading - s0), dl = Mathf.Abs(_wnL.Heading - l0);
				Check(ds > dl * 3f, $"WD: im Bild dreht der Falke {Mathf.RadToDeg(ds):0.0}° gegen {Mathf.RadToDeg(dl):0.0}° des Trägers in 0,5 s");
				Check(Mathf.Abs(dl - _wnL.Handling.TurnRad * 0.5f) < 0.02f, $"WD: Träger dreht genau mit seiner Drehrate ({Mathf.RadToDeg(dl):0.0}° in 0,5 s, erwartet {_wnL.Handling.TurnDeg * 0.5f:0.0}°)");
				Check(_wnS.Heading < s0, "WD: turn = +1 ist eine Rechtskurve (Heading sinkt)");
				var rs = _wnS.Visual!.Rcs(); var rl = _wnL.Visual!.Rcs();
				Check(rs is { Count: > 0 } && rl is { Count: > 0 }, "WD: beide Modelle haben Steuerdüsen (ships.json rcs)");
				if (rs is not null)
				{
					Check(rs.TurnPuffs > 0 && rs.BowLeftPuffs > 0 && rs.SternRightPuffs > 0, $"WD: Rechtskurve — Bug-links ({rs.BowLeftPuffs}) und Heck-rechts ({rs.SternRightPuffs}) feuern");
					Check(rs.BowRightPuffs == 0 && rs.SternLeftPuffs == 0, "WD: Rechtskurve — die Gegenseite bleibt still");
					Check(rs.FrontPuffs == 0, "WD: beim Drehen feuern keine Frontdüsen");
				}
				Check(RcsPuffs.Alive > 0, $"WD: Wölkchen leben ({RcsPuffs.Alive}) in einem gemeinsamen MultiMesh");
				return false;
			}
			case 12:
			{
				var p = _wnS!; var fwd = Vector3.Forward.Rotated(Vector3.Up, p.Heading);
				p.Velocity = fwd * 30f;
				int front0 = p.Visual!.Rcs()!.FrontPuffs;
				for (int i = 0; i < 20; i++) { p.Step(1f / 60f, 0f, new Vector2(fwd.X, fwd.Z), -0.2f, 1f, _m.View); p.Animate(0f, 1f / 60f); }
				Check(p.BrakeShare > 0.1f, $"WD: Rückwärtsschub zählt als Bremsen ({p.BrakeShare:0.00})");
				Check(p.Visual.Rcs()!.FrontPuffs > front0, "WD: beim Bremsen feuern die Frontdüsen");
				Check(p.PlumeNozzles == 0, "WD: beim Bremsen ist der Hauptantrieb aus (kein Schweif)");
				return false;
			}
			case 13:
			{
				var p = _wnN!; p.Velocity = Vector3.Zero; var fwd = Vector3.Forward.Rotated(Vector3.Up, p.Heading);
				int engines = EnginePlumes.Nozzles("nomad").Count, maxFired = 0;
				for (int i = 0; i < 40; i++) { p.Step(1f / 60f, 0f, new Vector2(fwd.X, fwd.Z), 1f, 1f, _m.View); p.Animate(0f, 1f / 60f); maxFired = System.Math.Max(maxFired, p.PlumeNozzles); }
				Check(engines >= 2, $"WD: Nomade hat {engines} Triebwerksdüsen in ships.json");
				Check(maxFired >= engines, $"WD: Schweif kommt aus jeder Düse ({maxFired} von {engines})");
				Check(EnginePlumes.Nozzles("carrier").Count >= 2, $"WD: Träger hat {EnginePlumes.Nozzles("carrier").Count} Triebwerksdüsen");
				Check(p.ThrustShare > 0.3f, $"WD: Schubanteil beim Beschleunigen ({p.ThrustShare:0.00})");
				return false;
			}
			case 14:
			{
				_wnS?.QueueFree(); _wnL?.QueueFree(); _wnN?.QueueFree();
				return true;
			}
		}
		return false;
	}
}
