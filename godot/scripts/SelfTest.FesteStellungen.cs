using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Weapons;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 240 (Handytest „Fixe Waffenstellungen sollen nicht schwenken“, „Raketenwerfer schweben“, „Schiffe und Stationen schießen durch sich durch“).
/// (1) Jede feste Stellung (Slotbogen &lt; 360, Waffe, keine Rakete) bleibt trotz Turmwinkel im Spielzustand am Knoten in Ruhe; echte Türme drehen weiter.
/// (2) Ein Raketenwerfer auf einer starren Bugstellung sitzt an der Rohrwurzel (≥ 1,5 Waffenmaßstäbe hinter der Stellungsmündung), nicht davor.
/// (3) Schusslinie: kein Rand-Rohr ist rundum gesperrt, die Geradeausrichtung ist frei, bei Paaren ist die jeweils andere Seite gesperrt; Stationsgeschütze ebenso.
/// (4) Riesige Stationstürme: Schaden = 3 × L-Waffe auf L/XL-Stationen, nicht auf M, nicht bei Werfern.
/// </summary>
public partial class SelfTest
{
	bool FesteStellungenStage(int f)
	{
		switch (f)
		{
			case 1: _m.TestNewRules = true; _m.TestMenu("new:war"); return false;
			case 8:
				_m.TestNewRules = false;
				if (_m.TestDocked) _m.TestUndock();
				_m.Session.U.Rules.PlayerRaids = false;
				return false;
			case 20:
			{
				var u = _m.Session.U;
				Check(u.Rules.FixedMounts && u.Rules.LineOfFire && u.Rules.StationGiantGuns, "Feste Stellungen: Schalter in der Standardwelt an");

				// (1) feste Stellungen drehen nicht, Türme schon
				int fixedSlots = 0, rotatingFixed = 0, turrets = 0, rotatingTurrets = 0; var bad = new List<string>();
				foreach (var sm in u.ShipModels.Values.OrderBy(m => m.Key, System.StringComparer.Ordinal))
				{
					if (!ShipModels.Has(sm.Key)) continue;
					var v = ShipModels.Create(sm.Key, Colors.White);
					if (v is null) continue;
					_m.AddChild(v.Root);
					v.ApplyFit(sm.Fit);
					var cls = u.ShipClasses[sm.ClassKey];
					var delta = new float[sm.Fit.Count];
					var fixedIdx = new List<int>(); var turretIdx = new List<int>();
					for (int i = 0; i < sm.Fit.Count; i++)
					{
						if (sm.Fit[i] is not { } mk || !u.Modules.TryGetValue(mk, out var mod) || !TurretTracking.IsTurretModule(u, mod) || !v.Hardpoints.Has(i)) continue;
						var arc = (sm.SlotArcs is not null && sm.SlotArcs.TryGetValue(i, out var sa) ? sa.Arc : cls.Slots[i].Arc) ?? 360f;
						delta[i] = Mathf.Min(20f, arc * 0.5f);
						// fest = Klassen-Slot mit begrenztem Bogen (Bug-Geschütze); Türme mit je Modell engerem Schwenkbereich bleiben Türme (Handytest „Turrets drehen nicht“)
						bool classFixed = i < cls.Slots.Count && cls.Slots[i].Arc is { } ca && ca < 360f;
						(classFixed ? fixedIdx : turretIdx).Add(i);
					}
					v.Hardpoints.ShowAngles(delta);
					foreach (int i in fixedIdx)
					{
						fixedSlots++;
						var shown = v.Hardpoints.ShownDeltaDeg(i);
						if (v.Hardpoints.Def(i)?.Kind == "gun" && shown is { } s && Mathf.Abs(s) > 0.05f) { rotatingFixed++; bad.Add($"{sm.Key}#{i}"); }   // starres Rohr: kein Dreh-Node
					}
					if (fixedIdx.Count > 0)
					{
						// Spielzustand: Core dreht feste Stellungen nie (auch Flankentürme mit Slotbogen), Ziel quer zum Bug
						var raid0 = u.ShipsById().First(SpaceSim.Core.Simulation.ThreatMap.IsRaider);
						var tship = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, u.PlayerSector, 0f, 0f, sm.Key);
						tship.Position = new Vec2(0f, 0f);
						for (int k = 0; k < 6; k++) TurretTracking.Advance(u, tship, 0f, tship.Position, new Vec2(-100f, 0f), 0.25f);
						foreach (int i in fixedIdx) if (TurretTracking.DeltaOf(tship, i) != 0f) { rotatingFixed++; bad.Add($"{sm.Key}#{i}(Core)"); }
					}
					foreach (int i in turretIdx)
					{
						turrets++;
						if (v.Hardpoints.ShownDeltaDeg(i) is { } s && Mathf.Abs(s - delta[i]) < 0.05f) rotatingTurrets++;
					}
					v.Root.QueueFree();
				}
				Check(fixedSlots >= 10, $"Feste Stellungen: gezählt ({fixedSlots})");
				Check(rotatingFixed == 0, $"Feste Stellungen: keine dreht am Knoten ({rotatingFixed}/{fixedSlots}: {string.Join(", ", bad)})");
				Check(turrets > 15 && rotatingTurrets == turrets, $"Echte Türme drehen weiter ({rotatingTurrets}/{turrets})");

				// (2) Werfer auf starrer Bugstellung sitzt an der Rohrwurzel
				var fv = ShipModels.Create("falcon", Colors.White);
				if (fv is null) { Check(false, "Werfer: Falke-Modell"); return true; }
				_m.AddChild(fv.Root);
				var fit = new List<string?>(u.ShipModels["falcon"].Fit);
				fit[2] = "missile_launcher_s"; fit[3] = "missile_launcher_s";
				fv.ApplyFit(fit);
				foreach (int i in new[] { 2, 3 })
				{
					var def = fv.Hardpoints.Def(i);
					var mz = fv.Hardpoints.Muzzle(i);
					Check(def is not null && mz is not null, $"Werfer: Stellung {i} vorhanden");
					if (def is null || mz is null) continue;
					float sz = def.Size.X > 0f ? def.Size.X : 0.1f;
					var localMz = fv.Root.ToLocal(mz.Value);
					float behind = (def.Pos - localMz).Dot(def.Dir.Normalized());
					Check(behind > 1.5f * sz, $"Werfer: Mündung {behind / sz:0.0} Waffenmaßstäbe hinter der Stellungsmündung (≥ 1,5; sonst schwebt er vor dem Rohrstumpf)");
				}
				fv.Root.QueueFree();

				// (3) Schusslinie: Rand-Rohre
				int mounts = 0, fullyBlocked = 0, forwardBlocked = 0;
				foreach (var sm in u.ShipModels.Values)
				{
					var cls = u.ShipClasses[sm.ClassKey];
					for (int i = 0; i < sm.Fit.Count; i++)
					{
						if (LineOfFire.ShipMount(sm.Key, i) is not { } mt) continue;
						var arc = (sm.SlotArcs is not null && sm.SlotArcs.TryGetValue(i, out var sa) ? sa.Arc : cls.Slots[i].Arc) ?? 360f;
						if (arc >= 360f) continue;
						mounts++;
						int free = 0;
						for (int b = -180; b < 180; b += 5)
						{
							float rad = b * Mathf.Pi / 180f;
							if (!LineOfFire.IntoHull(u.Rules, mt.X, mt.Z, mt.A, -Mathf.Sin(rad), -Mathf.Cos(rad))) free++;
						}
						if (free < 10) fullyBlocked++;
						if (((sm.SlotArcs is not null && sm.SlotArcs.TryGetValue(i, out var sf) ? sf.Facing : null) ?? cls.Slots[i].Facing ?? "bow") == "bow" && LineOfFire.IntoHull(u.Rules, mt.X, mt.Z, mt.A, 0f, -1f)) forwardBlocked++;
					}
				}
				Check(mounts >= 18, $"Schusslinie: feste Rohre mit Montagepunkt ({mounts})");
				Check(fullyBlocked == 0 && forwardBlocked == 0, $"Schusslinie: kein festes Rohr rundum oder nach vorn gesperrt ({fullyBlocked}/{forwardBlocked})");
				if (LineOfFire.ShipMount("falcon", 2) is { } pm && LineOfFire.ShipMount("falcon", 3) is { } sm2)
				{
					Check(pm.X < 0f && sm2.X > 0f, $"Schusslinie: Falke Slot 2 Backbord ({pm.X:0.00}), Slot 3 Steuerbord ({sm2.X:0.00})");
					Check(LineOfFire.IntoHull(u.Rules, pm.X, pm.Z, pm.A, 1f, 0f) && !LineOfFire.IntoHull(u.Rules, sm2.X, sm2.Z, sm2.A, 1f, 0f), "Schusslinie: quer nach Steuerbord ist das Backbord-Rohr gesperrt, das Steuerbord-Rohr frei");
				}
				int stGuns = 0, stBlocked = 0;
				foreach (var st in u.Stations.Values.Where(s => s.TypeKey is "shipyard" or "headquarters" or "sector_hq" or "police_station").GroupBy(s => s.TypeKey).Select(g => g.First()))
					for (int g = 0; g < 8; g++)
					{
						if (LineOfFire.StationMount(st.TypeKey, g) is not { } sg) continue;
						stGuns++;
						int free = 0;
						for (int b = -180; b < 180; b += 5)
						{
							float rad = b * Mathf.Pi / 180f;
							if (!LineOfFire.IntoHull(u.Rules, sg.X, sg.Z, 1f, -Mathf.Sin(rad), -Mathf.Cos(rad))) free++;
						}
						if (free < 20) stBlocked++;
					}
				Check(stGuns >= 10 && stBlocked == 0, $"Schusslinie: Stationsgeschütze haben alle einen freien Sektor ({stGuns}, gesperrt {stBlocked})");

				// (4) riesige Stationstürme
				var yard = u.Stations.Values.FirstOrDefault(s => s.TypeKey == "shipyard");
				var police = u.Stations.Values.FirstOrDefault(s => s.TypeKey == "police_station");
				var laser = u.Modules["weapon_laser_s"];
				float lDmg = u.Modules["weapon_laser_l"].Stat("damage");
				Check(yard is not null && GiantGuns.GiantDamage(u, yard, laser) == 3f * lDmg, $"Riesige Türme: Werft (L) = 3 × L-Waffe ({lDmg * 3f})");
				Check(police is not null && GiantGuns.GiantDamage(u, police, laser) == 0f, "Riesige Türme: Polizeistation (M) unverändert");
				Check(yard is not null && GiantGuns.GiantDamage(u, yard, u.Modules["missile_launcher_s"]) == 0f, "Riesige Türme: Werfer unverändert");
				return true;
			}
		}
		return false;
	}
}
