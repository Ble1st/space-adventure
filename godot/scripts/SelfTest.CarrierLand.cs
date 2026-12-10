using System.Linq;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 207 (Träger-Landung): Der Spieler fliegt einen kleinen eigenen Falken neben dem Albatros. Die Kontexttaste zeigt „Im Träger landen“,
/// ein echter Tipp darauf legt den Falken in den Hangar, die Person ist an Bord des Trägers und dessen Hangar-Reiter (eigenes Dock-Menü) ist offen —
/// mit dem Falken in der Liste. Ein Tipp auf „Übernehmen“ startet ihn und die Person fliegt ihn wieder.
/// </summary>
public partial class SelfTest
{
	ShipId _clCarrier, _clSmall;

	bool CarrierLandStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:carrier"); return false;
			case 10:
			{
				u.Rules.PlayerRaids = false; u.PendingEncounters.Clear();
				var c = u.Ships[u.PlayerShip]; _clCarrier = c.Id;
				var model = u.ShipModels["falcon"]; var cls = u.ShipClasses[model.ClassKey];
				var at = u.StationsById().First(s => !s.IsBuildSite);
				var s2 = ShipPurchase.Create(u, u.NewShipId(), model.Key, cls.Slots, model.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
				s2.DockedAt = default; s2.Sector = c.Sector; s2.Position = c.Position + new Vec2(30f, 0f);
				u.AddShip(s2); _clSmall = s2.Id;
				Carriers.Launch(u, c, auto: false);   // Hangar leer: sicher Platz
				PlayerFleet.SwitchRemote(u, s2.Id, out _);
				return false;
			}
			case 30:
			{
				Check(u.PlayerShip == _clSmall, "TL: Person fliegt den kleinen Falken");
				Check(hud.Flight.TestContextLabel.Contains("Träger") || hud.Flight.TestContextLabel.Contains("landen"), $"TL: Kontexttaste bietet das Landen an („{hud.Flight.TestContextLabel}“)");
				Check(hud.Flight.TestContextOverflow.Length == 0, "TL: Text der Kontexttaste passt");
				Tap(hud.Flight.TestContextRect.GetCenter(), true);
				return false;
			}
			case 33: Tap(hud.Flight.TestContextRect.GetCenter(), false); return false;
			case 80:
			{
				var c = u.Ships[_clCarrier];
				Check(u.PlayerShip == _clCarrier, "TL: Person ist an Bord des Trägers");
				Check(Carriers.Stowed(u, _clCarrier).Any(x => x.Id == _clSmall) && !u.Ships.ContainsKey(_clSmall), "TL: Falke liegt im Hangar");
				Check(hud.Screens.Current == hud.ShipMenu && hud.ShipMenu.Current == Ui.Screens.ShipMenuScreen.Tab.Hangar, "TL: Hangar-Reiter des Trägers ist offen");
				var b = hud.ShipMenu.TestButton("Übernehmen");
				Check(b is not null && b.Overflow().Length == 0, "TL: „Übernehmen“ sichtbar, Text passt");
				TapKit(b, true, "Übernehmen");
				return false;
			}
			case 84: TapKit(hud.ShipMenu.TestButton("Übernehmen"), false, "Übernehmen"); return false;
			case 120:
			{
				Check(u.PlayerShip == _clSmall && u.Ships.ContainsKey(_clSmall), $"TL: Übernehmen — Person fliegt den Falken wieder ({u.PlayerShip.Value})");
				return true;
			}
		}
		return false;
	}
}
