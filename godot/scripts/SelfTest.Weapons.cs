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
				return true;
			}
		}
		return false;
	}
}
