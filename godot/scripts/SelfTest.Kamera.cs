using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Kamera/Hitbox-Runde (SelfTest.Kamera.cs): ruhige Kamera im Gefecht (Abstand/Winkel/Modus von der Warnung bis nach dem Kampf), Zeitraffer im Gefecht gesperrt
/// und danach nicht von selbst an, Hitboxen nach dem sichtbaren Umriss (Tipp knapp neben der Station wählt sie nicht, Kollision am Umriss), ruhige Kamera
/// angedockt (Bild für Bild, bei ungleichmäßigen Bildzeiten), Regal „☰“ mit Schiff/Befehle/Inventar — alles über echte Tipps.
/// </summary>
public partial class SelfTest
{
	readonly List<(Vector3 Pos, Vector3 Fwd)> _kmDock = new();
	readonly List<Vector2> _kmScreen = new();
	(float Yaw, float Pitch, float Dist, SpaceSim.Core.Flight.CameraMode Mode) _kmCam;
	int _kmFightFrame = -1;
	StationId _kmStation;
	Vector2 _kmNotchScreen, _kmBodyScreen;
	Vec2 _kmCollide; float _kmEdge;

	/// <summary>Messung: sichtbarer Umriss (Draufsicht) je Stationstyp und Schiffsmodell gegen die Hitboxen.</summary>
	void HitboxReport()
	{
		var u = _m.Session.U;
		foreach (var key in u.StationTypes.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
		{
			if (Silhouette.ForStation(StationModels.Has(key) ? key : StationModels.FallbackKey) is not { } s) continue;
			GD.Print($"[hitbox] Station {key,-20} · Umriss mittel {s.MeanRadius:0.00} flächengleich {s.EquivRadius:0.00} Fläche {s.AreaShare * 100f:0}% · kleinster Randabstand {s.Radius.Min():0.00} (× Stationsradius)");
		}
		foreach (var key in u.ShipModels.Keys.OrderBy(k => k, System.StringComparer.Ordinal))
		{
			if (Silhouette.ForShip(key) is not { } s) continue;
			float half = ShipModels.ScaleOf(key);
			GD.Print($"[hitbox] Schiff {key,-16} halbe Länge {half,5:0.0} · halbe Breite {s.HalfWidth * half,5:0.0} · Kollision neu {Silhouette.ShipHitRadius(key),5:0.0} (alt 2,5 bzw. {Mathf.Max(Collision.ShipRadius, half * 0.6f),4:0.0})");
		}
	}

	void KamTap(Vector2 at, bool down) => Tap(at, down);
	Vector2 FastCenter() => _m.HudRef.Flight.TestFastButton.GetGlobalRect().GetCenter();
	Vector2 MenuCenter() => _m.HudRef.Flight.TestScanButton.GetGlobalRect().GetCenter();

	static (float Ang, float Edge) Extreme(SectorView.StationBody b, bool smallest)
	{
		float best = smallest ? float.MaxValue : 0f, ang = 0f;
		for (int i = 0; i < 72; i++)
		{
			float a = i * Mathf.Tau / 72f, e = b.EdgeAt(a);
			if (smallest ? e < best : e > best) { best = e; ang = a; }
		}
		return (ang, best);
	}

	bool KameraStage(int f)
	{
		var u = _m.Session.U;
		// ── Teil 1: Gefecht — Kamera bleibt, Zeitraffer gesperrt ──
		switch (f)
		{
			case 1: GetWindow().Size = new Vector2I(1560, 720); _m.TestMenu("new:combat"); return false;   // Handyformat (kopflos sonst 64 × 64 — Bildmaße ohne Aussage)
			case 10: HitboxReport(); return false;
			case 60:
			{
				var pe = u.PendingEncounters.FirstOrDefault(p => p.Target == u.PlayerShip && p.Kind == EncounterKind.Raid);
				Check(pe is not null, "Kamera: Überfall angekündigt");
				if (pe is null) return true;
				_m.TestSettleCam();   // Ruhestand der Kamera ab der Warnung (Vorstufen hinterlassen Zoom/Abstand, die sonst noch nachgleiten)
				_kmCam = _m.TestCamState;
				_m.SyncHudForTest();
				Check(_m.FastLocked && _m.HudRef.Flight.TestFastButton.State == Ui.Kit.KitButtonState.Disabled, "Warnung: Zeitraffer-Taste gesperrt");
				return false;
			}
			case 62: KamTap(FastCenter(), true); return false;
			case 64: KamTap(FastCenter(), false); return false;
			case 66: Check(!_m.TestFast, "Warnung: Tipp auf „Zeitraffer“ schaltet nicht ein"); _m.TestOpenCommand(); return false;
			case 68:
			{
				var e = _m.HudRef.Command.TestEntry("fast");
				Check(e is not null && e.State == Ui.Kit.KitButtonState.Disabled && e.Sub.Contains("Gefecht"), $"Menü: Zeitraffer gesperrt „{e?.Sub}“");
				if (e is not null) KamTap(e.GetGlobalRect().GetCenter(), true);
				return false;
			}
			case 70: if (_m.HudRef.Command.TestEntry("fast") is { } e2) KamTap(e2.GetGlobalRect().GetCenter(), false); return false;
			case 72:
			{
				Check(!_m.TestFast, "Menü: Tipp auf „Zeitraffer“ schaltet im Gefecht nicht ein");
				_m.TestCloseCommand();
				CamSame("Warnphase");
				var pe = u.PendingEncounters.FirstOrDefault(p => p.Target == u.PlayerShip && p.Kind == EncounterKind.Raid);
				if (pe is not null) pe.DueTick = u.Tick;   // Überfall jetzt
				return false;
			}
		}
		if (f > 72 && _kmFightFrame < 0)
		{
			if (u.Fights.Of(u.PlayerShip) is not null) _kmFightFrame = f;
			else if (f >= 400) { Check(false, "Kamera: Kampf beginnt nicht"); return true; }
			return false;
		}
		if (_kmFightFrame < 0) return false;
		int k = f - _kmFightFrame;
		if (k < 200)
		{
			if (k % 30 == 0 && k < 120) CamSame($"Kampf (Bild {k})");
			if (k == 40) { _m.SyncHudForTest(); KamTap(FastCenter(), true); }
			if (k == 42) KamTap(FastCenter(), false);
			if (k == 44) Check(!_m.TestFast && _m.FastLocked, "Kampf: Zeitraffer bleibt gesperrt (Tipp wirkungslos)");
			if (k == 120)
			{
				foreach (var fe in u.Fights.Encounters.ToList()) foreach (var p in fe.Participants.Where(x => x.Active).ToList()) Engage.Leave(u, fe, p, CombatExit.Fled);
				foreach (var r in u.ShipsById().Where(ThreatMap.IsRaider).Where(r => r.Sector == u.PlayerSector).ToList()) { if (r.Transit is not null) u.FinishTransit(r); u.MoveShip(r, new SectorId(11)); }
				u.PendingEncounters.Clear();
				u.Rules.PlayerRaids = false;
				_m.TestFight.SetTarget(default);
			}
			if (k == 199)
			{
				CamSame("nach dem Kampf");
				_m.SyncHudForTest();
				Check(!_m.FastLocked && !_m.TestFast && _m.HudRef.Flight.TestFastButton.State != Ui.Kit.KitButtonState.Disabled, "nach dem Kampf: Zeitraffer frei, aber nicht von selbst an");
			}
			return false;
		}
		int h = k - 200;
		// ── Teil 2: Hitboxen — Tipp neben die sichtbare Station, Kollision am Umriss ──
		switch (h)
		{
			case 0: _m.TestMenu("new"); return false;
			case 10:
			{
				u.Rules.PlayerRaids = false;
				SectorView.StationBody best = default; float bestEdge = float.MaxValue;
				foreach (var b in _m.TestView.StationBodies)
				{
					var (_, e) = Extreme(b, true);
					if (e / b.Radius < bestEdge) { bestEdge = e / b.Radius; best = b; }
				}
				Check(best.Shape is not null && bestEdge < 0.55f, $"Hitbox: Station mit Einbuchtung im Sektor ({bestEdge:0.00})");
				if (best.Shape is null) return true;
				_kmStation = best.Id;
				var (ang, _) = Extreme(best, true);
				var dir = new Vec2(Mathf.Cos(ang), Mathf.Sin(ang));
				_m.TestTeleportTo(best.Centre + dir * (best.Radius * 1.1f));
				_m.TestFace(best.Centre);
				// Kamera steil von oben, die Station seitlich neben dem Schiff (im freien Feld, kein Randpfeil)
				_m.TestSetCam(Mathf.RadToDeg(Mathf.Atan2(dir.X, dir.Y)) + 90f, 80f, best.Radius * 3.4f);
				return false;
			}
			case 20:
			{
				var b = _m.TestView.StationBodies.First(x => x.Id == _kmStation);
				var c = b.Centre;
				var (ang, edge) = Extreme(b, true);
				var notch = c + new Vec2(Mathf.Cos(ang), Mathf.Sin(ang)) * (b.Radius * 0.72f);
				var cam = _m.TestCam;
				_kmNotchScreen = cam.UnprojectPosition(new Vector3(notch.X, 0f, notch.Y));
				var cs = cam.UnprojectPosition(new Vector3(c.X, 0f, c.Y));
				float oldR = cs.DistanceTo(cam.UnprojectPosition(new Vector3(c.X + b.Radius * 0.8f, 0f, c.Y)));
				Check(cs.DistanceTo(_kmNotchScreen) <= oldR, "Hitbox: der Prüfpunkt lag im alten Auswahlkreis (0,8 × Radius)");
				GD.Print($"[hitbox] Einbuchtung bei {edge / b.Radius:0.00} × Radius, Prüftipp bei 0,72 × Radius ({_kmNotchScreen}), Station {u.Stations[_kmStation].Name}");
				Check(_m.TestPickStationAt(_kmNotchScreen) is null, "Hitbox: Tipp neben dem sichtbaren Umriss wählt die Station nicht (Auswahlregel)");
				var (fang, fedge) = Extreme(b, false);
				var body = c + new Vec2(Mathf.Cos(fang), Mathf.Sin(fang)) * (fedge * 0.5f);
				_kmBodyScreen = cam.UnprojectPosition(new Vector3(body.X, 0f, body.Y));
				_m.TestClearTarget();
				_m.SyncHudForTest();
				Check(!_m.HudRef.EdgeMarkers.Any(e => e.Pos.DistanceTo(_kmNotchScreen) < 40f), "Hitbox: kein Randpfeil am Prüftipp");
				KamTap(_kmNotchScreen, true);
				return false;
			}
			case 22: KamTap(_kmNotchScreen, false); return false;
			case 26:
				Check(_m.TestTargetStation != _kmStation.Value, $"Hitbox: echter Tipp neben die Station wählt sie nicht (Ziel {_m.TestTargetStation})");
				KamTap(_kmBodyScreen, true);
				return false;
			case 28: KamTap(_kmBodyScreen, false); return false;
			case 32:
			{
				Check(_m.TestTargetStation == _kmStation.Value, $"Hitbox: echter Tipp auf den Stationskörper wählt sie ({_m.TestTargetStation} statt {_kmStation.Value})");
				// Kollision: in der Einbuchtung (innerhalb des alten Kreises) bleibt das Schiff stehen
				var b = _m.TestView.StationBodies.First(x => x.Id == _kmStation);
				float r = _m.Player.CollisionRadius;
				var (ang, _) = Extreme(b, true);
				var q = b.Centre + new Vec2(Mathf.Cos(ang), Mathf.Sin(ang)) * (b.Radius * 0.5f);
				Collision.ResolveRadial(ref q, r, b.Centre, b.Outer, b.EdgeAt, out _);
				float rest = (q - b.Centre).Length;
				Check(rest < b.Radius - r, $"Hitbox: Einbuchtung liegt im alten Kollisionskreis ({rest:0.0} < {b.Radius - r:0.0})");
				_kmCollide = b.Centre + (q - b.Centre) * ((rest + 0.5f) / rest);
				_m.TestTeleportTo(_kmCollide);
				return false;
			}
			case 40:
			{
				var p = new Vec2(_m.Player.Position.X, _m.Player.Position.Z);
				Check((p - _kmCollide).Length < 0.6f, $"Hitbox: in der Einbuchtung kein Abprallen am unsichtbaren Kreis (verschoben um {(p - _kmCollide).Length:0.00} m)");
				var b = _m.TestView.StationBodies.First(x => x.Id == _kmStation);
				var (fang, fedge) = Extreme(b, false);
				_kmEdge = fedge;
				_kmCollide = b.Centre + new Vec2(Mathf.Cos(fang), Mathf.Sin(fang)) * (fedge * 0.85f);
				_m.TestTeleportTo(_kmCollide);
				return false;
			}
			case 46:
			{
				var b = _m.TestView.StationBodies.First(x => x.Id == _kmStation);
				var p = new Vec2(_m.Player.Position.X, _m.Player.Position.Z);
				Check((p - b.Centre).Length >= _kmEdge + _m.Player.CollisionRadius - 0.5f, $"Hitbox: an der sichtbaren Hülle prallt das Schiff ab ({(p - b.Centre).Length:0.0} m ≥ {_kmEdge + _m.Player.CollisionRadius:0.0})");
				var me = u.Ships[u.PlayerShip];
				Check(_m.Player.CollisionRadius <= Mathf.Max(Collision.ShipRadius, ShipModels.ScaleOf(me.ModelKey) * 0.6f) + 0.01f, $"Hitbox: Spieler-Kollisionskreis nicht größer als vorher ({_m.Player.CollisionRadius:0.0})");
				return false;
			}
		}
		if (h < 50) return false;
		// ── Teil 3: angedockt ruhige Kamera ──
		int d = h - 50;
		if (d == 0)
		{
			var me = u.Ships[u.PlayerShip];
			var st = u.Stations.Values.Where(s => s.Sector == u.PlayerSector && s.Dockable && !s.IsBuildSite).OrderBy(s => Vec2.Distance(s.Position, me.Position)).First();
			_m.TestDockAt(st.Id);
			return false;
		}
		if (d == 130) { Main.TestFrameJitter = true; _m.HudRef.Alert("Prüfmeldung über dem Dock-Menü (Kamera-Messung)", 10f); }
		if (d > 140 && d <= 320)
		{
			var c = _m.TestCam;
			_kmDock.Add((c.GlobalPosition, -c.GlobalTransform.Basis.Z));
			_kmScreen.Add(c.UnprojectPosition(_m.Player.Position));
			return false;
		}
		if (d == 321)
		{
			Main.TestFrameJitter = false;
			_m.HudRef.HideAlert();
			var sd = new List<float>(); int sflips = 0;
			for (int i = 1; i < _kmScreen.Count; i++) sd.Add(_kmScreen[i].DistanceTo(_kmScreen[i - 1]));
			for (int i = 2; i < _kmScreen.Count; i++) { var a = _kmScreen[i] - _kmScreen[i - 1]; var b = _kmScreen[i - 1] - _kmScreen[i - 2]; if (a.Length() > 0.05f && b.Length() > 0.05f && a.Dot(b) < 0f) sflips++; }
			float smax = sd.Max();
			var steps = new List<float>(); var turns = new List<float>();
			for (int i = 1; i < _kmDock.Count; i++)
			{
				steps.Add(_kmDock[i].Pos.DistanceTo(_kmDock[i - 1].Pos));
				turns.Add(Mathf.RadToDeg(_kmDock[i].Fwd.AngleTo(_kmDock[i - 1].Fwd)));
			}
			int flips = 0;
			for (int i = 2; i < _kmDock.Count; i++)
			{
				var a = _kmDock[i].Pos - _kmDock[i - 1].Pos; var b = _kmDock[i - 1].Pos - _kmDock[i - 2].Pos;
				if (a.Length() > 1e-4f && b.Length() > 1e-4f && a.Normalized().Dot(b.Normalized()) < 0.5f) flips++;
			}
			float med = steps.OrderBy(x => x).ElementAt(steps.Count / 2), max = steps.Max();
			float tmed = turns.OrderBy(x => x).ElementAt(turns.Count / 2), tmax = turns.Max();
			GD.Print($"[kamera] angedockt {_kmDock.Count} Bilder (Bildzeiten 0,5/1,6/0,9 × delta, Meldung offen): Kameraschritt Median {med:0.000} max {max:0.000} · Drehung Median {tmed:0.0000}° max {tmax:0.0000}° · Richtungswechsel {flips} · Station im Bild: Schritt max {smax:0.00} px, Richtungswechsel {sflips}");
			// ungleichmäßige Bildzeiten: Schritt je Bild ∝ Bildzeit (Faktor bis 3,2) — darüber hinaus kein Ausreißer, keine Hin-und-her-Bewegung
			Check(max <= med * 3.6f + 0.02f && tmax <= tmed * 3.6f + 0.002f && flips == 0, $"angedockt: Kamera kreist gleichmäßig (Schritt max {max:0.000} / Median {med:0.000}, Drehung max {tmax:0.000}° / {tmed:0.000}°, Wechsel {flips})");
			Check(smax <= 3f && sflips == 0, $"angedockt: Station steht ruhig im Bild (Schritt max {smax:0.00} px, Wechsel {sflips})");
			_m.TestUndock();
			return false;
		}
		if (d < 330) return false;
		// ── Teil 4: Regal „☰“ → Schiff / Befehle / Inventar ──
		switch (d - 330)
		{
			case 60: _m.TestCloseCommand(); _m.SyncHudForTest(); KamTap(MenuCenter(), true); return false;
			case 62: KamTap(MenuCenter(), false); return false;
			case 64: ShelfTap("ship", true); return false;
			case 66: ShelfTap("ship", false); return false;
			case 70:
				Check(_m.TestScreenOpen("ship.menu") && _m.HudRef.ShipMenu.Ship == u.PlayerShip && _m.HudRef.ShipMenu.Current == Ui.Screens.ShipMenuScreen.Tab.Overview, $"Regal „Schiff“: Schiffsmenü des aktiven Schiffs, Übersicht ({_m.HudRef.Screens.Current?.Id})");
				_m.HandleBack();
				Check(!_m.TestScreenOpen("ship.menu"), "Regal „Schiff“: Zurück führt in den Flug");
				return false;
			case 74: KamTap(MenuCenter(), true); return false;
			case 76: KamTap(MenuCenter(), false); return false;
			case 78: ShelfTap("orders", true); return false;
			case 80: ShelfTap("orders", false); return false;
			case 84:
				Check(_m.TestScreenOpen("cc.fleet") && _m.HudRef.CcFleet.TestSelected == u.PlayerShip, $"Regal „Befehle“: Flotte mit dem aktiven Schiff ({_m.HudRef.Screens.Current?.Id}, gewählt {_m.HudRef.CcFleet.TestSelected.Value})");
				_m.HandleBack();
				Check(_m.HudRef.Screens.Current is not Ui.Screens.CommandScreen, "Regal „Befehle“: Zurück führt in den Flug");
				return false;
			case 88: KamTap(MenuCenter(), true); return false;
			case 90: KamTap(MenuCenter(), false); return false;
			case 92: ShelfTap("inventory", true); return false;
			case 94: ShelfTap("inventory", false); return false;
			case 98:
				Check(_m.TestScreenOpen("ship.menu") && _m.HudRef.ShipMenu.Ship == u.PlayerShip && _m.HudRef.ShipMenu.Current == Ui.Screens.ShipMenuScreen.Tab.Cargo, "Regal „Inventar“: Schiffsmenü, Fracht");
				_m.HandleBack();
				Check(!_m.TestScreenOpen("ship.menu"), "Regal „Inventar“: Zurück führt in den Flug");
				GetWindow().Size = new Vector2I(1280, 720);
				return true;
		}
		return false;
	}

	void ShelfTap(string key, bool down)
	{
		var b = _m.HudRef.Flight.TestShelf(key);
		if (down)
		{
			Check(b is not null && b.IsVisibleInTree() && b.Size.Y >= 64f, $"Regal „{key}“ sichtbar, mindestens 64 px hoch ({b?.Size})");
			if (b is not null)
			{
				var vr = GetViewport().GetVisibleRect();
				var gr = b.GetGlobalRect();
				Check(vr.Encloses(gr), $"Regal „{key}“ im Bild ({gr})");
			}
		}
		if (b is not null) KamTap(b.GetGlobalRect().GetCenter(), down);
	}

	void CamSame(string when)
	{
		var c = _m.TestCamState;
		Check(c.Mode == _kmCam.Mode && Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(c.Yaw), Mathf.DegToRad(_kmCam.Yaw))) < 0.01f && Mathf.Abs(c.Pitch - _kmCam.Pitch) < 0.5f
			&& Mathf.Abs(c.Dist - _kmCam.Dist) <= 0.02f * _kmCam.Dist + 0.5f, $"{when}: Kamera behält Abstand/Winkel/Modus (Abstand {c.Dist:0.0} statt {_kmCam.Dist:0.0}, Yaw {c.Yaw:0.0}/{_kmCam.Yaw:0.0}, Neigung {c.Pitch:0.0}/{_kmCam.Pitch:0.0}, {c.Mode}/{_kmCam.Mode})");
	}
}
