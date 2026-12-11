using System.Linq;
using Godot;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 211 (Abschleppen, docs/SCHIFFSSLOTS.md Abschnitt 15): neues Spiel (Schürfer), das Schiff bekommt ein Traktorstrahl-Modul (Bergeschlepper-Fit),
/// ein herrenloses schweres Schiff liegt daneben und wird als Ziel gewählt. Ein echter Tipp auf „Traktor“ verbindet (Seil sichtbar, Taste „zieht“); in Fahrt folgt
/// das Schiff und das Tempo des Spielers ist durch die Masse begrenzt; ein zweiter Tipp löst; ein erneuter Schlepp reißt, wenn der Spieler weit wegspringt.
/// </summary>
public partial class SelfTest
{
	Vector2 _towAt;
	ShipId _towShip;
	Vec2 _towStart;
	float _towMaxSpeed;

	bool TowingStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		var fl = hud.Flight;
		int Group(string label) => fl.TestGroupLabels.IndexOf(label);
		switch (f)
		{
			case 1: _m.TestMenu("new:miner"); return false;
			case 8: _m.TestUndock(); u.Rules.PlayerRaids = false; u.Rules.UniverseEventChance = 0f; return false;
			case 30:
			{
				Check(u.Rules.Towing, "Schlepp: Schalter in der Standardwelt an");
				var me = u.Ships[u.PlayerShip];
				var model = u.ShipModels["salvager"];
				var cls = u.ShipClasses[model.ClassKey];
				me.ModelKey = "salvager";
				me.Slots = cls.Slots.Select(s => new ClassSlot { Type = s.Type, Size = s.Size, Facing = s.Facing, Arc = s.Arc }).ToList();
				me.Fit = new System.Collections.Generic.List<string?>(model.Fit);
				me.RecomputeStats(u);
				me.FillFuel();
				Check(me.Stats.TractorRange > 0f, "Schlepp: Traktorstrahl-Modul im Fit");
				var d = Derelicts.Create(u, "behemoth", me.Sector, me.Position + new Vec2(0f, 24f), u.FreeActor, 0.6f, 0);
				if (d is null) { Fail("Schlepp: kein herrenloses Schiff"); return true; }
				_towShip = d.Id;
				_towMaxSpeed = Collision.PlayerMaxSpeed * Towing.Strain(u, me, d).TowerSpeedFactor;
				return false;
			}
			case 40:
			{
				Check(_m.TestSelectShip(_towShip), "Schlepp: herrenloses Schiff als Ziel gewählt");
				int g = Group("Traktor");
				Check(g >= 0, $"Schlepp: Taste „Traktor“ ({string.Join(", ", fl.TestGroupLabels)})");
				if (g < 0) return true;
				_towAt = fl.TestGroupRect(g).GetCenter();
				Tap(_towAt, true);
				return false;
			}
			case 42: Tap(_towAt, false); return false;
			case 50:
			{
				Check(_m.TestTowActive, $"Schlepp: echter Tipp verbindet ({_m.LastTowMessage})");
				Check(u.Tows.Count == 1 && u.Tows[0].Towed == _towShip, "Schlepp: Zustand im Kern");
				Check(!u.Ships[u.PlayerShip].IsDerelict && u.Player.Wanted.Count == 0, "Schlepp: herrenlos = kein Verbrechen");
				_towStart = u.Ships[_towShip].Position;
				fl.SetSlider(0.6f);
				return false;
			}
			case 51: _towStart = u.Ships[_towShip].Position; return false;
			case 54: Check(_m.TestTowRopeVisible, "Schlepp: Seil zwischen den Schiffen sichtbar"); return false;
			case 130:
			{
				var d = u.Ships[_towShip];
				var me = u.Ships[u.PlayerShip];
				float dist = Vec2.Distance(d.Position, _m.TestPlayerPos);
				Check(_m.TestTowActive, $"Schlepp: hängt nach dem Flug noch ({_m.LastTowMessage})");
				Check(Vec2.Distance(d.Position, _towStart) > 4f, $"Schlepp: das gezogene Schiff ist mitgeflogen ({Vec2.Distance(d.Position, _towStart):0.0} m)");
				Check(dist <= u.Rules.TowRopeRest + 6f, $"Schlepp: Seil hängt kurz ({dist:0.0} m)");
				Check(_m.TestPlayerSpeed <= _towMaxSpeed + 1.5f, $"Schlepp: Tempo durch die Masse begrenzt ({_m.TestPlayerSpeed:0.0} ≤ {_towMaxSpeed:0.0})");
				Check(me.Stats.Thrust > 0f, "Schlepp: Schlepper hat Schub");
				fl.SetSlider(0f);
				int g = Group("Traktor");
				if (g >= 0) { _towAt = fl.TestGroupRect(g).GetCenter(); Tap(_towAt, true); }
				else Fail("Schlepp: Taste fehlt beim Lösen");
				return false;
			}
			case 132: Tap(_towAt, false); return false;
			case 140:
				Check(!_m.TestTowActive && u.Tows.Count == 0, $"Schlepp: zweiter Tipp löst ({_m.LastTowMessage})");
				Check(_m.TestTowConnect(_towShip) && _m.TestTowActive, "Schlepp: erneut verbunden");
				return false;
			case 144:
			{
				// weit weg: das Seil reißt
				var d = u.Ships[_towShip];
				_m.TestTeleportTo(d.Position + new Vec2(0f, 120f));
				return false;
			}
			case 150:
				Check(!_m.TestTowActive, "Schlepp: Seil über der Reißlänge gerissen");
				Check(_m.LastTowMessage.Contains("gerissen"), $"Schlepp: Meldung „{_m.LastTowMessage}“");
				return true;
		}
		return false;
	}
}
