using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Modellrunde: keine schlichten Grundkörper mehr — jedes Schiffsmodell, jeder Stationstyp, Wracks, Behälter, herrenlose Schiffe, Fern-LOD (SelfTest.Models.cs).</summary>
public partial class SelfTest
{
	readonly System.Collections.Generic.List<int> _mdWrecks = new();
	ShipId _mdDerelict;

	bool ModelsStage(int f)
	{
		var u = _m.Session.U;
		switch (f)
		{
			case 1: _m.TestMenu("new"); return false;
			case 6:
			{
				// jedes Schiffsmodell und jeder Stationstyp der Welt hat ein Modell und ein Fern-LOD
				int lods = 0;
				foreach (var key in u.ShipModels.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
				{
					Check(ShipModels.Has(key), $"Modell: Schiffsmodell {key} hat ein .glb");
					var lod = ShipModels.CreateLod(key, new Color(0.3f, 0.6f, 1f));
					Check(lod is not null && lod.Name == "ShipLod", $"Modell: Fern-LOD für {key}");
					if (lod is not null)
					{
						int tris = DebrisModels.Meshes(lod).Sum(mi => mi.Mesh.GetFaces().Length / 3);
						int surf = DebrisModels.Meshes(lod).Sum(mi => mi.Mesh.GetSurfaceCount());
						Check(tris <= 1100 && surf <= 4, $"Modell: LOD {key} billig ({tris} Dreiecke, {surf} Flächen)");
						lods++;
						lod.Free();
					}
				}
				foreach (var t in u.StationTypes.Keys) Check(StationModels.Has(t), $"Modell: Stationstyp {t} hat ein .glb");
				foreach (var sz in new[] { "s", "m", "l", "xl" }) Check(DebrisModels.Variants(sz) >= 3, $"Modell: drei Wrackbilder für Größe {sz} ({DebrisModels.Variants(sz)})");
				foreach (var c in new[] { "container_box", "container_pair", "container_tank", "missile" }) Check(DebrisModels.Has(c), $"Modell: {c}");
				Check(DebrisModels.ChunkMesh() is ArrayMesh, "Modell: Erzbrocken aus Modell, keine Kugel");
				GD.Print($"[selftest] Modelle: {u.ShipModels.Count} Schiffe mit LOD ({lods}), {u.StationTypes.Count} Stationstypen");
				// Wracks je Größenklasse, Behälter mit fester und flüssiger Fracht, ein herrenloses Schiff neben dem Spieler
				var me = u.Ships[u.PlayerShip];
				string[] sources = { "corsair", "hauler", "bastion", "battlecruiser" };
				int i = 0;
				foreach (var src in sources)
				{
					var w = Wrecks.Add(u, new Wreck { Kind = WreckKind.Wreck, Sector = u.PlayerSector, Position = me.Position + new Vec2(-60f + 40f * i, 40f), Name = $"Wrack: {u.ShipModels[src].Name} #9{i}", ExpiresTick = u.Tick + 100000 });
					w.Modules.Add(new WreckModule { Key = "weapon_laser_s", Condition = 0.9f });
					_mdWrecks.Add(w.Id); i++;
				}
				var water = u.FindGood("water")!.Id; var steel = u.FindGood("steel")!.Id;
				var cl = Wrecks.Add(u, new Wreck { Kind = WreckKind.Container, Sector = u.PlayerSector, Position = me.Position + new Vec2(20f, -30f), Name = "Frachtbehälter", ExpiresTick = u.Tick + 100000 });
				cl.Cargo[water] = 10f; _mdWrecks.Add(cl.Id);
				var cs = Wrecks.Add(u, new Wreck { Kind = WreckKind.Container, Sector = u.PlayerSector, Position = me.Position + new Vec2(30f, -40f), Name = "Frachtbehälter", ExpiresTick = u.Tick + 100000 });
				cs.Cargo[steel] = 10f; _mdWrecks.Add(cs.Id);
				var d = Derelicts.Create(u, "hauler", u.PlayerSector, me.Position + new Vec2(25f, 25f), u.FreeActor, 0.3f, u.Tick + 100000);
				if (d is not null) { u.AddShip(d); _mdDerelict = d.Id; }
				Check(d is not null, "Modell: herrenloses Schiff angelegt");
				return false;
			}
			case 14:
			{
				foreach (var id in _mdWrecks)
				{
					var w = u.Wrecks.FirstOrDefault(x => x.Id == id);
					var model = _m.TestView.TestWreckModel(id);
					Check(w is not null && model is not null && model.Name == DebrisModels.NameOf(u, w), $"Modell: Wrack/Behälter {id} zeigt {(w is null ? "?" : DebrisModels.NameOf(u, w))} ({model?.Name})");
				}
				var names = _mdWrecks.Select(id => _m.TestView.TestWreckModel(id)?.Name.ToString() ?? "").ToList();
				Check(names.Take(4).Select(n => n.Split('_')[1]).SequenceEqual(new[] { "s", "m", "l", "xl" }), $"Modell: Wrackgröße folgt dem Quellschiff ({string.Join(",", names)})");
				Check(names[4] == "container_tank" && names[5] != "container_tank", $"Modell: flüssige Fracht im Tankcontainer ({names[4]}, {names[5]})");
				Check(_mdDerelict.Value != 0 && _m.TestView.TestDerelictLook(_mdDerelict), "Modell: herrenloses Schiff abgedunkelt");
				int prim = _m.TestView.TestPrimitiveBodies();
				var (lod, all) = _m.TestView.TestLodBodies();
				Check(prim == 0, $"Modell: keine schlichten Grundkörper an Schiffen, Stationen und Wracks ({prim})");
				Check(lod == all, $"Modell: jeder Schiffsmarker hat ein Fern-LOD statt Prisma ({lod}/{all})");
				Check(_m.Player.Visual is not null, "Modell: Spielerschiff mit Modell");
				// Übernahme hebt die Abdunklung auf
				if (u.Ships.TryGetValue(_mdDerelict, out var dd)) { dd.Role = ShipRole.Trader; dd.Controller = Controller.Ai; }
				return false;
			}
			case 18:
				Check(!_m.TestView.TestDerelictLook(_mdDerelict), "Modell: übernommenes Schiff wieder normal");
				foreach (var id in _mdWrecks) u.Wrecks.RemoveAll(w => w.Id == id);
				if (u.Ships.ContainsKey(_mdDerelict)) u.RemoveShip(_mdDerelict, "test");
				return true;
		}
		return false;
	}
}
