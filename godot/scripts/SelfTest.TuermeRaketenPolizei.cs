using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 224 (Handytest „Türme drehen nicht, feuern aber; Raketen sollen erst geradeaus fliegen; Polizei greift ein, wenn ich Piraten angreife“).
/// (1) Jedes Schiffsmodell mit Turm-/Bogenwaffe im Standard-Fit: nach <c>ShowAngles</c> mit einem Winkel im erlaubten Bogen zeigt der Knoten genau diesen Winkel
/// (vorher gaben die Bogenstellungen „gun“ der Modelle Wächter, Korsar, Falke, Korvette, Keiler keinen Wert zurück — starres Rohr, Schuss trotzdem seitlich).
/// (2) Eine Rakete aus dem Bollwerk fliegt die ersten Meter schnurgerade in Werferrichtung (Ansichtsposition = Core-Position) und erreicht das Ziel.
/// (3) Ein Angriff auf ein Piratenversteck ist kein Verbrechen: Stationsurteil „Gesetzlose“, keine Fahndung, keine Polizei im Gefecht.
/// </summary>
public partial class SelfTest
{
	bool TuermeRaketenPolizeiStage(int f)
	{
		switch (f)
		{
			case 1: _m.TestMenu("new:war"); return false;
			case 8:
				if (_m.TestDocked) _m.TestUndock();
				_m.Session.U.Rules.PlayerRaids = false;
				return false;
			case 20:
			{
				var u = _m.Session.U;
				Check(u.Rules.MissileLaunchStraight && u.Rules.LawfulTargets, "Türme/Raketen/Polizei: Schalter in der Standardwelt an");
				// (1) jede Turm-/Bogenwaffe zeigt ihren Winkel am Knoten
				int checkedSlots = 0, rotating = 0; var missing = new List<string>();
				foreach (var sm in u.ShipModels.Values.OrderBy(m => m.Key, System.StringComparer.Ordinal))
				{
					if (!ShipModels.Has(sm.Key)) continue;
					var v = ShipModels.Create(sm.Key, Colors.White);
					if (v is null) continue;
					_m.AddChild(v.Root);
					v.ApplyFit(sm.Fit);
					var cls = u.ShipClasses[sm.ClassKey];
					var delta = new float[sm.Fit.Count];
					var slots = new List<int>();
					for (int i = 0; i < sm.Fit.Count; i++)
					{
						if (sm.Fit[i] is not { } mk || !u.Modules.TryGetValue(mk, out var mod) || !TurretTracking.IsTurretModule(u, mod) || !v.Hardpoints.Has(i)) continue;
						var arc = (sm.SlotArcs is not null && sm.SlotArcs.TryGetValue(i, out var sa) ? sa.Arc : cls.Slots[i].Arc) ?? 360f;
						if (u.Rules.FixedMounts && arc < 360f) continue;   // feste Stellungen drehen nicht (Stufe 240)
						delta[i] = Mathf.Min(20f, arc * 0.5f);
						slots.Add(i);
					}
					v.Hardpoints.ShowAngles(delta);
					foreach (int i in slots)
					{
						checkedSlots++;
						var shown = v.Hardpoints.ShownDeltaDeg(i);
						if (shown is { } s && Mathf.Abs(s - delta[i]) < 0.05f) rotating++;
						else missing.Add($"{sm.Key}#{i}({v.Hardpoints.Def(i)?.Kind})");
					}
					v.Root.QueueFree();
				}
				Check(checkedSlots > 15, $"Türme: Turmwaffen im Standard-Fit gezählt ({checkedSlots})");
				Check(missing.Count == 0, $"Türme: jede Turmwaffe zeigt ihren Winkel am Knoten ({rotating}/{checkedSlots}; nicht drehend: {string.Join(", ", missing)})");

				// (2) Rakete: erst geradeaus
				var me = u.Ships[u.PlayerShip];
				int slot = me.Fit.FindIndex(k => k is not null && u.Modules.TryGetValue(k, out var m2) && Missiles.IsMissile(m2));
				Check(slot >= 0, "Rakete: Bollwerk hat einen Werfer");
				var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
				var foe = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, u.PlayerSector, 0f, 0f, "falcon");
				u.AddShip(foe);
				float h = _m.TestHeadingRad;
				var port = new Vec2(-Mathf.Cos(h), Mathf.Sin(h));
				foe.Position = me.Position + port * 80f; foe.DockedAt = default;
				var shot = PlayerGunnery.TryFire(u, me, slot, foe.Id, Mathf.RadToDeg(h));
				Check(shot.Result == GunResult.Fired, $"Rakete: abgefeuert ({shot.Result})");
				var e = u.Fights.Of(me.Id);
				var fl = e?.Missiles.FirstOrDefault();
				Check(fl is not null && (fl.Dir.X != 0f || fl.Dir.Y != 0f), "Rakete: Startrichtung gesetzt");
				if (e is not null && fl is not null)
				{
					fl.Left = fl.Total - 6f;
					var p6 = Missiles.PositionOf(u, e, fl);
					var expect = fl.From + fl.Dir * 6f;
					Check(Vec2.Distance(p6, expect) < 0.01f, $"Rakete: nach 6 m noch auf der Startgeraden ({p6} gegen {expect})");
					fl.Left = fl.Total - 40f;
					var p40 = Missiles.PositionOf(u, e, fl);
					var straight40 = fl.From + fl.Dir * 40f;
					Check(Vec2.Distance(p40, straight40) > 5f, "Rakete: danach dreht sie zum Ziel");
					fl.Left = 0f;
					Check(Vec2.Distance(Missiles.PositionOf(u, e, fl), foe.Position) < 0.05f, "Rakete: erreicht das Ziel");
					e.Missiles.Clear();
				}
				_m.TestFight.ClearTarget();

				// (3) Piratenversteck: kein Verbrechen
				var hide = u.StationsById().FirstOrDefault(st => st.TypeKey == "pirate_hideout" && u.IsNpcFaction(u.Sectors[st.Sector].Owner));
				Check(hide is not null, "Polizei: Piratenversteck in einem Fraktionssektor");
				if (hide is not null)
				{
					Check(AttackVerdict.Of(u, hide) == AttackVerdict.Kind.Lawless, $"Polizei: Urteil für das Piratenversteck „Gesetzlose“ ({AttackVerdict.Of(u, hide)})");
					var auth = Wanted.ReportAssault(u, u.PlayerActor, hide.Sector, hide.Owner, "assault_station", kill: true);
					Check(auth.Count == 0 && u.Actors[u.PlayerActor].Wanted.Count == 0, "Polizei: keine Fahndung nach dem Angriff auf das Versteck");
				}
				var pirate = u.ShipsById().First(ThreatMap.IsRaider);
				Check(!LawfulTarget.IsCrime(u, pirate.Sector, pirate.Owner), "Polizei: Piratenschiff ist kein Verbrechen");
				var trader = u.ShipsById().First(s => s.Role == ShipRole.Trader && s.Owner != u.PlayerActor && !LawfulTarget.Lawless(u, s.Owner));
				Check(LawfulTarget.IsCrime(u, trader.Sector, trader.Owner), "Polizei: Angriff auf rechtschaffenen Händler bleibt Verbrechen");
				return true;
			}
		}
		return false;
	}
}
