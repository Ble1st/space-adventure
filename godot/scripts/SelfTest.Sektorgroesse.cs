using System.Linq;
using Godot;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 320 (Sektorgröße): die Standardwelt hat für jeden Sektor einen eigenen Maßstab in 4–11. Im größten und im kleinsten Sektor tragen
/// Ansicht und Karten die Größe: Sichtweite ≥ 2 × Ausdehnung (Sonne eingerechnet), Sternkacheln um die Kamera, Randpfeile mit Entfernung in km, Skybox/Planet
/// vorhanden, Maßstabsleiste der Sektorkarte mit passender Länge und die Universumkarte „Ø … km · Flug …“; der Autopilot im Zeitraffer legt im größten
/// Sektor die Strecke zu einer Station ohne harten Aufprall zurück.
/// </summary>
public partial class SelfTest
{
	SectorId _sgBig, _sgSmall;
	StationId _sgTarget;
	int _sgDock = -1, _sgT;
	float _sgHull;

	bool SektorgroesseStage(int f)
	{
		var u = _m.Session.U;
		if (_sgDock == -2) { if (f == _sgT + 40) { CheckSektor(u, _sgSmall, "kleinster"); return true; } return false; }
		if (f == 0) { _m.TestMenu("new:trader"); return false; }
		if (f == 10)
		{
			var scales = u.Sectors.Values.Select(s => s.Scale).ToList();
			Check(scales.All(s => s >= SectorScales.Min - 0.01f && s <= SectorScales.Max2 + 0.01f), "Sektorgröße: alle Maßstäbe in 4–11 (" + string.Join(" ", scales.Select(s => s.ToString("0.0"))) + ")");
			Check(scales.Distinct().Count() >= scales.Count - 1, "Sektorgröße: praktisch jeder Sektor einen eigenen Maßstab (" + scales.Distinct().Count() + " von " + scales.Count + ")");
			_sgBig = u.Sectors.Values.Where(s => s.Stations.Any(id => u.Stations[id].Dockable)).OrderByDescending(s => s.Scale).ThenBy(s => s.Id.Value).First().Id;   // der größte Sektor mit andockbarer Station (Nebelmark, 10,4, hat keine)
			_sgSmall = u.Sectors.Values.Where(s => s.Stations.Any(id => u.Stations[id].Dockable)).OrderBy(s => s.Scale).ThenBy(s => s.Id.Value).First().Id;
			_m.TestEnterSector(_sgBig);
			return false;
		}
		if (f == 40) { CheckSektor(u, _sgBig, "größter"); _m.TestOpenCcArea(Ui.Screens.CommandAreas.Sector); return false; }
		if (f == 100)
		{
			var sec = u.Sectors[_sgBig];
			var bar = _m.HudRef.CcSector.TestScaleBar;
			Log($"Sektorgröße: Maßstabsleiste Bild {f}, Karte sichtbar {_m.HudRef.CcSector.Visible}, Text „{bar.Text}“");
			Check(bar.Text.Length > 0 && bar.Px > 20f && bar.Px <= 151f, $"Sektorgröße: Maßstabsleiste im größten Sektor „{bar.Text}“ ({bar.Px:0} px)");
			_m.HudRef.CcUniverse.TestSelect(u.Sectors.Values.Where(x => x.Id != u.PlayerSector).OrderByDescending(x => x.Scale).ThenBy(x => x.Id.Value).First().Id);   // ein anderer Sektor als der eigene (nur dann steht „Flug ~“ in der Zeile)
			_m.TestOpenCcArea(Ui.Screens.CommandAreas.Universe);
			return false;
		}
		if (f == 130)
		{
			string line = _m.HudRef.CcUniverse.TestSizeLine;
			Check(line.StartsWith("Ø ") && line.Contains("km") && line.Contains("Flug ~"), $"Sektorgröße: Universumkarte „{line}“");
			_m.TestCloseCommand();
			var me = u.Ships[u.PlayerShip];
			var far = u.Sectors[_sgBig].Stations.Select(id => u.Stations[id]).Where(s => s.Dockable && s.Id != me.DockedAt)
				.OrderByDescending(s => Vec2.Distance(s.Position, me.Position)).First();
			_sgTarget = far.Id;
			if (_m.TestDocked) _m.TestUndock();
			return false;
		}
		if (f == 150)
		{
			_m.TestSetStationTarget(_sgTarget);
			_m.TestSetFast(true);
			_sgHull = u.Ships[u.PlayerShip].Hull;
			return false;
		}
		if (f > 150 && f < 150 + 60 * 90)
		{
			var me = u.Ships[u.PlayerShip];
			_sgHull = Mathf.Min(_sgHull, me.Hull);
			if (_m.TestDocked && _sgDock < 0) _sgDock = f;
			if (_sgDock >= 0 && f >= _sgDock + 10)
			{
				Check(_m.TestDockedStation == _sgTarget, $"Sektorgröße: Autopilot im Zeitraffer im größten Sektor angedockt ({(_sgDock - 150) / 60f:0.0} s Echtzeit)");
				_m.TestSetFast(false);
				Check(_sgHull >= me.MaxHull - 0.01f, $"Sektorgröße: kein Aufprall auf dem langen Flug (Hülle min {_sgHull:0}/{me.MaxHull:0})");
				_m.TestUndock();
				_m.TestEnterSector(_sgSmall);
				_sgDock = -2; _sgT = f;
				return false;
			}
			return false;
		}
		if (f >= 150 + 60 * 90) { Check(false, "Sektorgröße: Autopilot-Flug im größten Sektor kam nicht an"); _m.TestSetFast(false); return true; }
		return false;
	}

	void CheckSektor(Universe u, SectorId id, string was)
	{
		var sec = u.Sectors[id];
		Check(u.PlayerSector == id, $"Sektorgröße ({was}): Spieler im Sektor {sec.Name} (Maßstab {sec.Scale:0.0})");
		Check(_m.TestCam.Far >= sec.Extent * 2f, $"Sektorgröße ({was}): Sichtweite {_m.TestCam.Far:0} ≥ 2 × Ausdehnung {sec.Extent:0}");
		var cam = _m.TestCam.Position;
		var tiles = _m.GetChildren().OfType<MultiMeshInstance3D>().Where(n => n.Name.ToString().StartsWith("Sterne")).ToList();
		Check(tiles.Count == 9 && tiles.Any(t => Mathf.Abs(t.Position.X - cam.X) <= 400.1f && Mathf.Abs(t.Position.Z - cam.Z) <= 400.1f), $"Sektorgröße ({was}): Sternkacheln um die Kamera ({tiles.Count})");
		var list = _m.HudRef.StationScreenPositions?.Invoke();
		Check(list is { Count: > 0 } && list.All(e => e.Name.Contains(" · ") && (e.Name.EndsWith(" km") || e.Name.EndsWith(" m"))), $"Sektorgröße ({was}): Randpfeile mit Entfernung");
		// Entfernungen ab 1000 m stehen in km (die Liste enthält nur Randpfeile, also nicht jede Station; im Gesamtlauf liegt der Spieler je nach Stand anders)
		float PlayerDist(int stationId) => _m.Player.Position.DistanceTo(new Vector3(u.Stations[new StationId(stationId)].Position.X, 0f, u.Stations[new StationId(stationId)].Position.Y));
		var farOff = list?.Where(e => u.Stations.ContainsKey(new StationId(e.Id)) && PlayerDist(e.Id) >= 1000f).ToList() ?? new();
		Log($"Sektorgröße ({was}): Randpfeile {list?.Count ?? 0}, davon ≥ 1 km entfernt {farOff.Count}");
		if (farOff.Count > 0) Check(farOff.All(e => e.Name.EndsWith(" km")), $"Sektorgröße ({was}): Entfernungen ab 1 km in km ({string.Join(" | ", farOff.Take(3).Select(e => e.Name))})");
		Check(sec.Extent > 60f * sec.Scale * 0.5f, $"Sektorgröße ({was}): Ausdehnung {sec.Extent:0} wächst mit dem Maßstab");
	}
}
