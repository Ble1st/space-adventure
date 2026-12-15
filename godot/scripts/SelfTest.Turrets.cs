using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 215 („Türme richten aus“): Kriegstest-Paket (Bollwerk, Laser-Turm S). Ein gewähltes Ziel genau backbord: der Turm dreht (≈ 0,5 s), solange
/// zeigt die Waffentaste „richtet aus“ (Core-Zustand <see cref="BayState.Aligning"/>, Gruppentaste), der gezeigte Turmwinkel am Knoten ist gleich dem Winkel
/// im Spielzustand (<c>Systems.TurretDelta</c>); danach „bereit“ und der Turm steht bei ≈ 90°. Ein NPC-Schiff mit gesetztem Spielzustandswinkel zeigt exakt
/// diesen Winkel (keine eigene Glättung der Ansicht).
/// </summary>
public partial class SelfTest
{
	ShipId _tuFoe, _tuNpc, _tuCap;
	int _tuSlot, _tuNpcSlot, _tuCapSlot;

	bool TurretStage(int f)
	{
		var u = _m.Session.U;
		var fl = _m.HudRef.Flight;
		if (f > 30 && f < 91 && u.Ships.TryGetValue(_tuFoe, out var pin) && u.Ships.TryGetValue(u.PlayerShip, out var pme))
		{
			// das Ziel bleibt genau backbord (sonst fliegt es davon oder das Geleit schießt es ab)
			float hh = _m.TestHeadingRad;
			pin.Position = pme.Position + new Vec2(-Mathf.Cos(hh), Mathf.Sin(hh)) * 40f; pin.Hull = pin.MaxHull;
		}
		switch (f)
		{
			case 1: _m.TestMenu("new:war"); return false;
			case 8:
			{
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.PlayerRaids = false;
				return false;
			}
			case 30:
			{
				Check(u.Rules.TurretTracking, "Türme: Schalter in der Standardwelt an");
				var me = u.Ships[u.PlayerShip];
				_tuSlot = me.Fit.IndexOf("weapon_laser_s");
				Check(_tuSlot >= 0, "Türme: Bollwerk hat einen Laser S");
				float h = _m.TestHeadingRad;
				var port = new Vec2(-Mathf.Cos(h), Mathf.Sin(h));   // Peilung +90 (Backbord)
				var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
				var foe = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, u.PlayerSector, 0f, 0f, "falcon");
				u.AddShip(foe);
				foe.Position = me.Position + port * 40f; foe.DockedAt = default;
				_tuFoe = foe.Id;
				_m.TestSetShipTarget(foe.Id);
				return false;
			}
			case 36:
			{
				// Turm dreht noch (S: 90° ÷ 180 °/s = 0,5 s ≈ 30 Bilder): „richtet aus“ auf der Taste, Ansicht = Spielzustand
				var me = u.Ships[u.PlayerShip];
				float head = Mathf.RadToDeg(_m.TestHeadingRad);
				var st = PlayerGunnery.State(u, me, _tuSlot, head, _tuFoe);
				float delta = TurretTracking.DeltaOf(me, _tuSlot);
				Check(st == BayState.Aligning, $"Türme: Zustand „richtet aus“ während der Drehung ({st}, Winkel {delta:0.0}°)");
				Check(delta > 1f && delta < 89f, $"Türme: Turm dreht (Winkel {delta:0.0}°)");
				Check(AnyGroupSub(fl, "richtet aus"), "Türme: Waffentaste zeigt „richtet aus“");
				var shown = _m.Player.Visual?.Hardpoints.ShownDeltaDeg(_tuSlot);
				Check(shown is { } s0 && Mathf.Abs(s0 - delta) < 0.05f, $"Türme: gezeigter Turmwinkel = Spielzustand ({shown:0.00}° gegen {delta:0.00}°)");
				var t = PlayerGunnery.TryFire(u, me, _tuSlot, _tuFoe, head);
				Check(t.Result == GunResult.Aligning, $"Türme: kein Schuss, solange der Turm dreht ({t.Result})");
				return false;
			}
			case 90:
			{
				var me = u.Ships[u.PlayerShip];
				float head = Mathf.RadToDeg(_m.TestHeadingRad);
				var st = PlayerGunnery.State(u, me, _tuSlot, head, _tuFoe);
				float delta = TurretTracking.DeltaOf(me, _tuSlot);
				Check(Mathf.Abs(delta - 90f) < 5f, $"Türme: Turm steht backbord am Ziel ({delta:0.0}°)");
				Check(st is BayState.Ready or BayState.Reloading, $"Türme: nach dem Ausrichten bereit ({st})");
				Check(!AnyGroupSub(fl, "richtet aus"), "Türme: „richtet aus“ ist wieder weg");
				var shown = _m.Player.Visual?.Hardpoints.ShownDeltaDeg(_tuSlot);
				Check(shown is { } s1 && Mathf.Abs(s1 - delta) < 0.05f, $"Türme: gezeigter Turmwinkel = Spielzustand beim Halten ({shown:0.00}° gegen {delta:0.00}°)");
				// ein NPC-Schiff mit Turm: die Ansicht zeigt genau den Winkel aus dem Spielzustand
				var cop0 = u.ShipsById().First(ThreatMap.IsPolice);
				var npc = WorldBuilder.NewShip(u, u.NewShipId(), cop0.Role, cop0.Owner, u.PlayerSector, 0f, 0f, "bastion");
				u.AddShip(npc);
				npc.Position = me.Position + new Vec2(0f, 60f); npc.DockedAt = default;
				_tuNpc = npc.Id; _tuNpcSlot = npc.Fit.IndexOf("weapon_laser_s");
				var d = new float[npc.Fit.Count];
				d[_tuNpcSlot] = 37f;
				npc.Systems.TurretDelta = d;
				// Handytest „Leviathan-Türme drehen in die falsche Richtung“: die Slot-Richtung (Backbord, ±95°) ist nicht die Ruhelage des
				// Modell-Nodes (Rohr nach Bug) — die Ansicht gleicht die Ruhelage auf die Slot-Richtung aus und zeigt dann den Spielzustand
				var cap = WorldBuilder.NewShip(u, u.NewShipId(), cop0.Role, cop0.Owner, u.PlayerSector, 0f, 0f, "battlecruiser");
				u.AddShip(cap);
				cap.Position = me.Position + new Vec2(0f, -60f); cap.DockedAt = default;
				_tuCap = cap.Id; _tuCapSlot = 8;   // Laserturm M auf der vorderen Terrasse, Slot-Richtung Backbord
				var dc = new float[cap.Fit.Count]; dc[_tuCapSlot] = -20f;
				cap.Systems.TurretDelta = dc;
				return false;
			}
			case 120:
			{
				var npc = u.Ships[_tuNpc];
				var vis = _m.TestView.TestVisual(_tuNpc);
				Check(vis is not null, "Türme: NPC-Schiff hat ein Modell in der Nähe");
				var shown = vis?.Hardpoints.ShownDeltaDeg(_tuNpcSlot);
				Check(shown is { } s2 && Mathf.Abs(s2 - 37f) < 0.05f, $"Türme: NPC-Turm zeigt exakt den Winkel des Spielzustands ({shown:0.00}° gegen 37°)");
				npc.Systems.TurretDelta = null;
				var cap = u.Ships[_tuCap];
				var visc = _m.TestView.TestVisual(_tuCap);
				var showc = visc?.Hardpoints.ShownDeltaDeg(_tuCapSlot);
				Check(showc is { } s3 && Mathf.Abs(s3 + 20f) < 0.05f, $"Türme: Leviathan-Flankenturm zeigt den Spielzustand trotz anderer Slot-Richtung ({showc:0.00}° gegen −20°)");
				cap.Systems.TurretDelta = null;
				_m.TestFight.ClearTarget();
				return true;
			}
		}
		return false;
	}

	static bool AnyGroupSub(Ui.Screens.FlightHud fl, string text)
	{
		int n = fl.TestGroupLabels.Count;
		for (int i = 0; i < 12; i++)
		{
			try { if (fl.TestGroupSub(i) == text && fl.TestGroupRect(i).Size.X > 0f) return true; } catch { return false; }
			if (i > n + 4) break;
		}
		return false;
	}
}
