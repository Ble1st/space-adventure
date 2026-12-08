using System;
using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 197 (Maßstab, Handy-Test A15): Stationen viel größer als das Schiff (Modell = Körperradius), Schiffsklassen gespreizt (Kern-Werkzeugreichweite
/// = Modellmaßstab), Sonne wirkt größer als jeder Hintergrundplanet; im Gefechtstest bleibt die Kamera am eigenen Schiff (Mitte des freien Felds, Ziel im
/// Feld oder Randpfeil); ein echter Tipp an das rechte Reglerende fliegt das Schiff in die Sonne — der Körper ist ein festes Hindernis, die Korona verglüht
/// das Schiff (Verlustmeldung „Sonne“).
/// </summary>
public partial class SelfTest
{
	Vector2 _scTap;
	float _scHull0, _scMinDist = float.MaxValue;
	float _scCentreBest = float.MaxValue; string _scCentreLog = "";
	ShipId _scShip;
	int _scLostFrame = -1;

	bool ScaleStage(int f)
	{
		var u = _m.Session.U;
		if (f == 1) { _m.TestMenu("new:combat"); return false; }
		if (f == 20)
		{
			// Stationen gegen Schiff
			var me = u.Ships[u.PlayerShip];
			Check(u.Rules.StationRadiusScale >= 3f, $"Maßstab: Stationsfaktor in der Standardwelt ({u.Rules.StationRadiusScale})");
			float half = World.ShipModels.ScaleOf(me.ModelKey);
			var sts = u.Sectors[u.PlayerSector].Stations.Select(i => u.Stations[i]).Where(s => s.Dockable).ToList();
			Check(sts.Count > 0 && sts.All(s => s.Radius >= 15f * half), $"Maßstab: jede andockbare Station ≥ 15 × halbe Schiffslänge ({half:0.0}; kleinste {sts.Min(s => s.Radius):0})");
			foreach (var (id, model, _) in _m.TestView.StationModelNodes())
				if (model is not null && u.Stations.TryGetValue(id, out var st) && !st.IsBuildSite)
				{
					float pr = World.StationModels.PlaneRadius(model);
					Check(Mathf.Abs(pr - st.Radius) <= 0.15f * st.Radius + 0.3f, $"Maßstab: Modell von {st.Name} hat den Körperradius ({pr:0} / {st.Radius:0})");
				}
			// Schiffsklassen gespreizt, Ansicht = Kern
			float s = World.ShipModels.ScaleOf("pickaxe"), l = World.ShipModels.ScaleOf("strip_miner"), xl = World.ShipModels.ScaleOf("battlecruiser");
			Check(xl >= 5f * s && l >= 3f * s, $"Maßstab: Klassen gespreizt (S {s:0.0} · L {l:0.0} · XL {xl:0.0})");
			Check(Mathf.Abs(l - ShipSizes.HalfLength(u.Rules, SlotSize.L)) < 0.01f, "Maßstab: Modellmaßstab = Kern-Halblänge (Werkzeugreichweite)");
			Check(xl * 2f < 0.5f * StationSizes.Radius(StationSize.XL) * u.Rules.StationRadiusScale, "Maßstab: XL-Schiff kürzer als der halbe XL-Stationsradius");
			// Sonne gegen Hintergrundplaneten: von der Sektormitte aus wirkt die Sonne größer als der Planet des Himmels
			foreach (var sec in u.Sectors.Values)
			{
				if (sec.Sun is not { } sun || sec.Skybox.Length == 0 || !World.SkyboxView.Manifest.TryGetValue(sec.Skybox, out var e) || !e.Planet) continue;
				float ang = Mathf.RadToDeg(Mathf.Atan(sun.Radius / Math.Max(1f, sun.Position.Length)));
				Check(ang >= e.Radius, $"Maßstab: Sonne in {sec.Name} wirkt größer als der Himmelsplanet ({ang:0.0}° ≥ {e.Radius:0.0}°)");
			}
			Check(World.SunView.BodyEnergy > 1.55f && World.SunView.CoronaStrength > 1.5f, "Maßstab: Sonne heller als vorher (Oberfläche, Korona)");
			return false;
		}
		if (f == 30)
		{
			var pe = u.PendingEncounters.FirstOrDefault(p => p.Target == u.PlayerShip && p.Kind == EncounterKind.Raid);
			Check(pe is not null, "Maßstab: Überfall angekündigt");
			if (pe is null) return true;
			_phLead = pe.Source;
			pe.DueTick = u.Tick;   // Überfall jetzt
			return false;
		}
		if (f >= 140 && f < 150)
		{
			var size = GetViewport().GetVisibleRect().Size;
			var free = _m.FramingField();
			var sp = _m.TestCam.UnprojectPosition(_m.Player.Position);
			float nx = sp.X / size.X * 2f - 1f, ny = 1f - sp.Y / size.Y * 2f;
			float cx = (free.X0 + free.X1) / 2f, cy = (free.Y0 + free.Y1) / 2f;
			float dev = Mathf.Max(Mathf.Abs(nx - cx), Mathf.Abs(ny - cy));
			if (f == 140) _scCentreBest = float.MaxValue;
			if (dev < _scCentreBest) { _scCentreBest = dev; _scCentreLog = $"{nx:0.00}, {ny:0.00}; Mitte {cx:0.00}, {cy:0.00}"; }
			return false;
		}
		if (f == 150)
		{
			Check(Main.CombatCamOnShip, "Gefechtskamera am Schiff verankert (Vorgabe)");
			Check(u.Fights.Of(u.PlayerShip) is not null, "Maßstab: Kampf läuft");
			Check(_m.TestFraming, $"Gefechtskamera aktiv ({_m.TestFramingDebug})");
			// das Schiff liegt in der Mitte des freien Felds (nicht zwischen Schiff und Ziel); die Kamera folgt weich — gemessen wird die beste Lage über f 150–159
			Check(_scCentreBest <= 0.12f, $"Gefechtskamera: Schiff in der Feldmitte (beste Abweichung {_scCentreBest:0.00}; {_scCentreLog})");
			Check(_m.TestCamDistance <= World.ShipModels.BaseHalfLength * 0f + SpaceSim.Core.Flight.OrbitCamera.DefaultDistance * Main.CombatCamMaxZoom * 1.6f + 2f,
				$"Gefechtskamera: zoomt nur maßvoll heraus ({_m.TestCamDistance:0})");
			if (_m.TestView.ShipPosition(_phLead) is { } lp) Check(TargetVisible(lp), "Gefechtskamera: Ziel im freien Feld oder Randpfeil");
			return false;
		}
		// Sonne: neues Spiel (Jäger), vor die Korona, Bug zur Sonne, echter Tipp auf den Regler
		if (f == 160) { _m.TestMenu("new:fighter"); return false; }
		if (f == 175)
		{
			if (_m.TestDocked) _m.TestUndock();
			u.Rules.PlayerRaids = false;
			var sun = Suns.Of(u, u.PlayerSector);
			Check(sun is not null && u.Rules.SunLethal, "Sonne: Startsektor mit gefährlicher Sonne");
			if (sun is null) return true;
			var me = u.Ships[u.PlayerShip];
			_scShip = me.Id;
			float cor = Suns.CoronaRadius(u.Rules, sun);
			var dir = (default(Vec2) - sun.Position) * (1f / MathF.Max(1f, sun.Position.Length));
			_m.TestTeleportTo(sun.Position + dir * (cor + 4f));
			_m.TestFace(sun.Position);
			_scHull0 = me.Hull;
			return false;
		}
		if (f == 182) { var r = _m.HudRef.Flight.TestSliderRect; _scTap = r.Position + new Vector2(r.Size.X * 0.98f, r.Size.Y * 0.5f); Tap(_scTap, true); return false; }
		if (f == 184) { Tap(_scTap, false); return false; }
		if (f < 185) return false;
		var sunNow = Suns.Of(u, u.PlayerSector);
		if (_scLostFrame < 0)
		{
			if (u.PlayerShip != _scShip || !u.Ships.ContainsKey(_scShip)) { _scLostFrame = f; return false; }
			if (sunNow is not null) _scMinDist = MathF.Min(_scMinDist, Vec2.Distance(u.Ships[_scShip].Position, sunNow.Position));
			if (f > 185 + 60 * 40) { Fail($"Sonne: Schiff nach 40 s nicht verglüht (Hülle {u.Ships[_scShip].Hull:0.#}, Abstand {_scMinDist:0})"); return true; }
			return false;
		}
		if (f == _scLostFrame + 30)
		{
			float secs = (_scLostFrame - 185) / 60f;
			Log($"Sonne: verglüht nach {secs:0.0} s (Hülle {_scHull0:0} → 0), kleinster Abstand zur Mitte {_scMinDist:0} (Radius {sunNow?.Radius:0})");
			if (sunNow is not null) Check(_scMinDist >= sunNow.Radius - 0.5f, $"Sonne: Körper ist ein festes Hindernis ({_scMinDist:0} ≥ {sunNow.Radius:0})");
			Check(secs < 25f, $"Sonne: verglüht schnell ({secs:0.0} s)");
			Check(_m.HudRef.TestAlert.Contains("Sonne"), $"Sonne: Verlustmeldung nennt die Sonne („{_m.HudRef.TestAlert}“)");
			return true;
		}
		return false;
	}
}
