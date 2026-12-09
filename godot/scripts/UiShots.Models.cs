using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Modellrunde (<c>--ui-shots-models</c>, Stufen 600_5xx): Szene im Handyformat mit Wracks aller Größenklassen, Frachtbehältern (Kiste, Tank), einem herrenlosen
/// Schiff und dem Pharmalabor — Spielkamera und herausgezoomt (Fern-LOD). Aufruf: <c>godot-mono --path godot --resolution 1560x720 -- --ui-shots &lt;ordner&gt; --ui-shots-models</c>.
/// </summary>
public partial class UiShots
{
	const int ModelShotsStart = 600_501;

	void ModelSceneShots()
	{
		var u = _m.Session.U;
		switch (_stage)
		{
			case ModelShotsStart: _m.TestMenu("new"); _stage = 600_510; _wait = 120; return;
			case 600_510:
			{
				if (_m.TestDocked) _m.TestUndock();
				var lab = u.Stations.Values.FirstOrDefault(s => s.TypeKey == "pharma_lab");
				if (lab is not null) _m.TestEnterSector(lab.Sector);
				var at = (lab?.Position ?? default) + new Vec2(0f, 90f);
				_m.TestTeleportTo(at);
				string[] src = { "corsair", "hauler", "bastion", "battlecruiser" };
				for (int i = 0; i < src.Length; i++)
				{
					var w = Wrecks.Add(u, new Wreck { Kind = WreckKind.Wreck, Sector = u.PlayerSector, Position = at + new Vec2(-30f + 22f * i, -14f + (i % 2) * 16f), Name = $"Wrack: {u.ShipModels[src[i]].Name} #8{i}", ExpiresTick = u.Tick + 100000 });
					w.Modules.Add(new WreckModule { Key = "weapon_laser_s", Condition = 0.9f });
				}
				var c1 = Wrecks.Add(u, new Wreck { Kind = WreckKind.Container, Sector = u.PlayerSector, Position = at + new Vec2(18f, 14f), Name = "Frachtbehälter", ExpiresTick = u.Tick + 100000 });
				c1.Cargo[u.FindGood("water")!.Id] = 10f;
				var c2 = Wrecks.Add(u, new Wreck { Kind = WreckKind.Container, Sector = u.PlayerSector, Position = at + new Vec2(26f, 6f), Name = "Frachtbehälter", ExpiresTick = u.Tick + 100000 });
				c2.Cargo[u.FindGood("steel")!.Id] = 10f;
				if (Derelicts.Create(u, "mule", u.PlayerSector, at + new Vec2(-22f, 18f), u.FreeActor, 0.3f, u.Tick + 100000) is { } d) u.AddShip(d);
				_m.TestCameraAction("cam_free");
				_m.TestSetCam(200f, 50f, 70f);
				_stage = 600_511; _wait = 40; return;
			}
			case 600_511: Capture("99m-modelle-wracks.png"); _m.TestSetCam(200f, 62f, 40f); _stage = 600_512; _wait = 20; return;
			case 600_512: Capture("99n-modelle-wracks-nah.png"); _m.TestSetCam(160f, 40f, 260f); _stage = 600_513; _wait = 30; return;
			case 600_513: Capture("99o-modelle-pharmalabor-fern.png"); _m.TestMenu("cam_reset"); _stage = 600_600; _wait = 5; return;
		}
	}
}
