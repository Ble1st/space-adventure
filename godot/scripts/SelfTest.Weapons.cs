using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 210 („Geschütze je Modul“): ein Schiff mit Turmstellung (Kiebitz) wird am Ausrüster umgerüstet — Laser S → Massebeschleuniger → Slot leer
/// → Laser S. Die Stellung zeigt jeweils die Optik des Moduls (weapons.json), das alte Waffenmodell ist weg (genau eine Waffe je Stellung), die Mündung
/// kommt aus dem Waffenmodell und bleibt am Turm; alle Waffenmodule der Standardwelt sind in weapons.json zugeordnet, alle Optiken haben ein Modell.
/// </summary>
public partial class SelfTest
{
	ShipId _wpShip;
	int _wpSlot;
	Vector3 _wpMuzzleLaser;

	static bool WeaponModuleKey(string k) => k.StartsWith("weapon_laser") || k.StartsWith("weapon_massdriver") || k.StartsWith("missile_launcher") || k.StartsWith("point_defense");

	bool WeaponVisualStage(int f)
	{
		var u = _m.Session.U;
		string? Key() => _m.Player.Visual?.Hardpoints.WeaponKeyOf(_wpSlot);
		switch (f)
		{
			case 1: _m.TestMenu("new"); return false;
			case 10:
			{
				// Datenprüfung: jedes Waffenmodul der Standardwelt hat eine Optik, jede Optik ein Modell
				foreach (var m in u.Modules.Values.Where(x => WeaponModuleKey(x.Key)))
					Check(WeaponModels.ForModule(m.Key) is { } k && WeaponModels.Info(k) is not null, $"WV: Waffenmodul {m.Key} hat eine Optik");
				foreach (var k in WeaponModels.Keys)
				{
					var n = WeaponModels.Instantiate(k);
					Check(n is not null, $"WV: Optik {k} lädt");
					n?.QueueFree();
				}
				// Kiebitz (Turm, Laser S) am Ausrüster der Werft
				var model = u.ShipModels["pip"]; var cls = u.ShipClasses[model.ClassKey];
				var yard = u.StationsById().First(s => !s.IsBuildSite && u.StationTypes[s.TypeKey].Services.Contains("outfitter"));
				var sh = ShipPurchase.Create(u, u.NewShipId(), model.Key, cls.Slots, model.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
				u.AddShip(sh); _wpShip = sh.Id;
				PlayerFleet.SwitchRemote(u, sh.Id, out _);
				_m.TestDockAt(yard.Id);
				u.PlayerWallet.Credits = 200000f;
				foreach (var k in new[] { "weapon_massdriver_s", "weapon_laser_s" })
				{
					var g = u.FindGood(k)!.Id;
					yard.Market[g].Amount = System.Math.Max(yard.Market[g].Amount, 4f);
				}
				_m.TestOpenDockArea(Ui.Screens.DockAreas.Outfitter);
				return false;
			}
			case 40:
			{
				var pv = _m.Player.Visual;
				_wpSlot = pv?.Hardpoints.Indices.FirstOrDefault(i => pv.Hardpoints.Def(i)?.Kind == "turret", -1) ?? -1;
				Check(u.PlayerShip == _wpShip && pv is not null && _wpSlot >= 0, $"WV: Kiebitz aktiv mit Turmstellung (Slot {_wpSlot})");
				if (pv is null || _wpSlot < 0) return false;
				Check(Key() == "laser_s", $"WV: Laser S zeigt die Optik laser_s ({Key()})");
				var tur = pv.Hardpoints.WeaponNodeOf(_wpSlot);
				Check(tur is not null && tur.GetParent() is { } par && par.Name.ToString().StartsWith("Turret_"), $"WV: Waffe sitzt am Turm-Node (dreht mit) [{tur?.Name} in {tur?.GetParent()?.Name}]");
				_wpMuzzleLaser = pv.Hardpoints.Muzzle(_wpSlot) ?? Vector3.Zero;
				Check(_wpMuzzleLaser != Vector3.Zero, "WV: Mündung aus dem Waffenmodell");
				_m.HudRef.DockOutfitter.TestSelectSlot(_wpSlot);
				var r = _m.HudRef.DockOutfitter.Execute($"fit:{_wpSlot}:weapon_massdriver_s");
				Check(r.Success, $"WV: Umrüsten Laser S → Massebeschleuniger am Ausrüster ({r.Message})");
				return false;
			}
			case 70:
			{
				var pv = _m.Player.Visual!;
				Check(u.Ships[_wpShip].Fit[_wpSlot] == "weapon_massdriver_s", "WV: Fit im Core getauscht");
				Check(Key() == "massdriver_s", $"WV: Stellung zeigt den Massebeschleuniger ({Key()})");
				Check(pv.Hardpoints.WeaponNodeOf(_wpSlot) is { } w && w.GetParent()!.GetChildren().OfType<Node3D>().Count(c => c.Name.ToString().StartsWith("Weapon_")) == 1, "WV: genau eine Waffe je Stellung (altes Modell entfernt)");
				var mz = pv.Hardpoints.Muzzle(_wpSlot) ?? Vector3.Zero;
				Check(mz.DistanceTo(_wpMuzzleLaser) > 1e-3f, $"WV: Mündung wandert mit der längeren Waffe ({mz.DistanceTo(_wpMuzzleLaser):0.000})");
				_m.HudRef.DockOutfitter.TestSelectSlot(_wpSlot);
				var r = _m.HudRef.DockOutfitter.Execute($"remove:{_wpSlot}");
				Check(r.Success, $"WV: Ausbau der Waffe ({r.Message})");
				return false;
			}
			case 100:
			{
				Check(u.Ships[_wpShip].Fit[_wpSlot] is null, "WV: Slot im Core leer");
				Check(Key() == "cap", $"WV: leerer Slot zeigt nur die Abdeckung ({Key()})");
				var r = _m.HudRef.DockOutfitter.Execute($"fit:{_wpSlot}:weapon_laser_s");
				Check(r.Success, $"WV: Laser S wieder eingebaut ({r.Message})");
				return false;
			}
			case 130:
			{
				Check(Key() == "laser_s", $"WV: wieder Optik laser_s ({Key()})");
				var pv = _m.Player.Visual!;
				pv.Hardpoints.AimAll(pv.Root.GlobalPosition + new Vector3(30f, 0f, 30f), 0.1f, 0f);
				Check((pv.Hardpoints.Muzzle(_wpSlot) ?? Vector3.Zero).DistanceTo(_wpMuzzleLaser) < 3f, "WV: Turm dreht samt Waffe, Mündung bleibt am Turm");
				// Raketenfelder und starre Waffen: Optik zeigt in Austrittsrichtung (Werferkasten des Lanze-Bootes nach vorn, Keiler-Rohre nach vorn)
				foreach (var mk in new[] { "missile_boat", "gunboat", "bastion" })
				{
					var v = ShipModels.Create(mk, Colors.White);
					Check(v is not null, $"WV: Modell {mk}");
					if (v is null) continue;
					foreach (int i in v.Hardpoints.Indices)
					{
						var d = v.Hardpoints.Def(i)!;
						if (d.Kind is not ("missile" or "gun")) continue;
						var wn = v.Hardpoints.WeaponNodeOf(i);
						Check(wn is not null, $"WV: {mk} Slot {i} ({d.Kind}) trägt eine Waffenoptik");
						if (wn is null) continue;
						var axis = d.Kind == "missile" ? wn.Basis * Vector3.Up : wn.Basis * Vector3.Forward;
						Check(axis.Normalized().Dot(d.Dir.Normalized()) > 0.98f, $"WV: {mk} Slot {i} zeigt in Austrittsrichtung ({axis.Normalized()} vs {d.Dir})");
					}
					v.Root.QueueFree();
				}
				// Mehrzweck-Sockel: die Optik folgt dem Modul, nicht der Stellungsart
				{
					var bv = ShipModels.Create("bastion", Colors.White)!;
					_m.AddChild(bv.Root);
					var missileSlots = bv.Hardpoints.Indices.Where(i => bv.Hardpoints.Def(i)!.Kind == "missile").ToList();
					Check(missileSlots.Count >= 2, $"WV: Bollwerk hat Schachtstellungen ({missileSlots.Count})");
					var fit = new System.Collections.Generic.List<string?>();
					for (int i = 0; i <= bv.Hardpoints.Indices.Max(); i++) fit.Add(null);
					foreach (int i in missileSlots) fit[i] = "weapon_laser_m";
					bv.ApplyFit(fit);
					var rests = missileSlots.ToDictionary(i => i, i => bv.Hardpoints.WeaponNodeOf(i)!.GetParent<Node3D>().Basis);
					bv.Hardpoints.AimAll(bv.Root.GlobalPosition + new Vector3(40f, 0f, 10f), 0.1f, 0f);
					foreach (int i in missileSlots)
					{
						var wn = bv.Hardpoints.WeaponNodeOf(i);
						Check(bv.Hardpoints.WeaponKeyOf(i) == "laser_m", $"WV: Laser M auf Schachtstellung {i} zeigt einen Turm ({bv.Hardpoints.WeaponKeyOf(i)})");
						Check(wn?.GetParent() is { } tp && tp.Name.ToString() == $"Turret_{i}", $"WV: Turm-Node Turret_{i} zur Laufzeit erzeugt");
						var m0 = bv.Hardpoints.Muzzle(i) ?? Vector3.Zero;
						Check(m0 != Vector3.Zero, "WV: Mündung des Turms auf der Schachtstellung");
						var par = wn!.GetParent<Node3D>();
						Check(!par.Basis.IsEqualApprox(rests[i]), $"WV: Turm auf Schachtstellung {i} richtet sich aus");
						Check(bv.Hardpoints.Direction(i) is { } dd && dd.Length() > 0.9f, "WV: Schussrichtung der Turmstellung");
					}
					Check(bv.Hardpoints.TurretCount >= missileSlots.Count, "WV: Türme zählen für die Ausrichtung");
					foreach (int i in missileSlots) fit[i] = "missile_launcher_s_mk2";
					bv.ApplyFit(fit);
					foreach (int i in missileSlots) Check(bv.Hardpoints.WeaponKeyOf(i) == "missile_s_mk2" && bv.Hardpoints.WeaponNodeOf(i)!.GetParent() == bv.Root, "WV: zurück auf Raketenwerfer: Schachtfeld, Laufzeit-Turm entfernt");
					foreach (int i in missileSlots) fit[i] = null;
					bv.ApplyFit(fit);
					foreach (int i in missileSlots) Check(bv.Hardpoints.WeaponKeyOf(i) == "cap", $"WV: leere Schachtstellung zeigt die Abdeckung ({bv.Hardpoints.WeaponKeyOf(i)})");
					bv.Root.QueueFree();

					var pv2 = ShipModels.Create("pip", Colors.White)!;
					_m.AddChild(pv2.Root);
					int ts = pv2.Hardpoints.Indices.First(i => pv2.Hardpoints.Def(i)!.Kind == "turret");
					var fit2 = new System.Collections.Generic.List<string?>();
					for (int i = 0; i <= pv2.Hardpoints.Indices.Max(); i++) fit2.Add(null);
					fit2[ts] = "missile_launcher_s";
					int before2 = pv2.Hardpoints.TurretCount;
					pv2.ApplyFit(fit2);
					Check(pv2.Hardpoints.WeaponKeyOf(ts) == "missile_s", $"WV: Werfer auf Turmstellung zeigt das Schachtfeld ({pv2.Hardpoints.WeaponKeyOf(ts)})");
					Check(pv2.Hardpoints.TurretCount == before2 - 1, "WV: Werfer auf Turmsockel dreht nicht");
					Check((pv2.Hardpoints.Direction(ts) ?? Vector3.Zero).Y > 0.9f, "WV: Werfer auf Turmsockel schießt nach oben");
					pv2.Root.QueueFree();

					var gb = ShipModels.Create("gunboat", Colors.White)!;
					_m.AddChild(gb.Root);
					int gs = gb.Hardpoints.Indices.First(i => gb.Hardpoints.Def(i)!.Kind == "gun");
					var fit3 = new System.Collections.Generic.List<string?>();
					for (int i = 0; i <= gb.Hardpoints.Indices.Max(); i++) fit3.Add(null);
					fit3[gs] = "missile_launcher_s_mk2";
					gb.ApplyFit(fit3);
					Check(gb.Hardpoints.WeaponKeyOf(gs) == "missile_s_mk2", $"WV: Werfer auf starrer Stellung zeigt den Werferkasten ({gb.Hardpoints.WeaponKeyOf(gs)})");
					fit3[gs] = "weapon_massdriver_s";
					gb.ApplyFit(fit3);
					Check(gb.Hardpoints.WeaponKeyOf(gs) == "gun_massdriver", $"WV: Massebeschleuniger auf starrer Stellung zeigt das starre Rohr ({gb.Hardpoints.WeaponKeyOf(gs)})");
					gb.Root.QueueFree();
				}
				return true;
			}
		}
		return false;
	}
}
