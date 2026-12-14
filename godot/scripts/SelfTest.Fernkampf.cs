using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 219 (Fernkampf-Ansicht, AP 2): die Kamera zoomt bis 450 m; an einer großen Station ist Nahzoom bis zum Mindestabstand erlaubt (keine
/// „Kamerasperre“), im Standardabstand zoomt die Station wie bisher heraus; der Zielpfeil am Rand zeigt Entfernung und die Trefferchance aus <c>Hit.Chance</c>,
/// Zielkarte und Waffentaste ebenso; eine Pfeilgruppe weist auf weitere Gegner außerhalb; „Taktikzoom“ bringt Schiff und Ziel ins Bild und die Reichweitenmarken
/// erscheinen; der Strahl wächst mit 1200 m/s, die Leuchtspur mit 450 m/s; der Randimpuls blitzt auf.
/// </summary>
public partial class SelfTest
{
	Ship? _frFoe, _frFoe2;
	Vec2 _frOff1, _frOff2;

	/// <summary>Hält die zwei Probe-Gegner jedes Bild auf ihrem Platz (NPCs würden sonst weiterfliegen) — nur Anzeige wird geprüft.</summary>
	void FrHold(Universe u)
	{
		if (_frFoe is null || _frFoe2 is null || !u.Ships.TryGetValue(u.PlayerShip, out var me)) return;
		foreach (var (s, off) in new[] { (_frFoe, _frOff1), (_frFoe2, _frOff2) })
		{
			if (s.Transit is not null) u.FinishTransit(s);
			s.Order = null; s.Phase = TradePhase.Idle; s.MinePhase = MinePhase.Idle; s.Command = null;
			if (s.Sector != u.PlayerSector) u.MoveShip(s, u.PlayerSector);
			s.Position = me.Position + off; s.DockedAt = default;
		}
	}

	bool FernkampfStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		if (f >= 21 && f < 100) FrHold(u);
		switch (f)
		{
			case 1: GetWindow().Size = new Vector2I(1560, 720); _m.TestMenu("new:combat"); return false;
			case 20:
			{
				u.Rules.PlayerRaids = false; u.PendingEncounters.Clear();   // nur Anzeige prüfen — kein Überfall
				// ── Kamera bis 450 ──
				_m.TestSetCam(0f, 45f, OrbitCamera.DefaultDistance);
				for (int i = 0; i < OrbitCamera.ZoomSteps + 2; i++) _m.TestCameraAction("zoom_out");
				Check(Mathf.Abs(_m.TestCamAngles.Dist - 450f) < 0.5f, $"Fernkampf: Kamera zoomt bis 450 ({_m.TestCamAngles.Dist:0})");
				Check(OrbitCamera.MaxDistance == 450f && OrbitCamera.MaxChaseBack >= 300f && OrbitCamera.MaxChaseHeight >= 250f, "Fernkampf: Chase-Grenzen angehoben");
				_m.TestSetCam(0f, OrbitCamera.DefaultPitchDeg, OrbitCamera.DefaultDistance);   // Standardansicht
				_m.TestSettleCam();
				// ── zwei Gegner: einer 300 m voraus (Ziel), einer 380 m östlich (außerhalb des Bildes) ──
				var raiders = u.ShipsById().Where(ThreatMap.IsRaider).Take(2).ToList();
				Check(raiders.Count == 2, "Fernkampf: zwei Kaperschiffe zum Aufstellen");
				if (raiders.Count < 2) return true;
				_frFoe = raiders[0]; _frFoe2 = raiders[1];
				var me = u.Ships[u.PlayerShip];
				_frOff1 = new Vec2(0f, -300f); _frOff2 = new Vec2(380f, 0f);
				_m.TestSetShipTarget(_frFoe.Id);
				return false;
			}
			case 40:
			{
				var me = u.Ships[u.PlayerShip];
				_m.TestUpdateHud();
				var fc = _m.TargetForecast();
				Check(fc is not null, "Fernkampf: Vorschau für das gewählte Ziel");
				if (fc is not { } c) return true;
				// dieselbe Zahl wie Hit.Chance der Waffe mit der höchsten Chance
				float want = 0f;
				foreach (int slot in PlayerGunnery.WeaponSlots(u, me))
				{
					var w = WeaponProfile.Of(Gunnery.WeaponAt(u, me, slot)!);
					var tp = PlayerCombat.PositionOf(u, _frFoe!.Id)!.Value;
					float ch = Hit.Chance(w, new TargetProfile(_frFoe.ShieldNow, _frFoe.Stats.Armor, tp.Speed, Gunnery.Signature(u, _frFoe)), Vec2.Distance(me.Position, tp.Pos), 1f, u.Rules);
					if (ch > want) want = ch;
				}
				Check(Mathf.Abs(c.Chance - want) < 1e-4f, $"Fernkampf: Anzeige = Hit.Chance ({c.Chance:0.000} / {want:0.000})");
				Check(Mathf.Abs(c.Distance - 300f) < 15f, $"Fernkampf: Abstand ≈ 300 m ({c.Distance:0})");
				Check(hud.TargetArrowShown, "Fernkampf: Zielpfeil am Rand (Ziel 300 m voraus, Standardkamera)");
				Check(hud.TargetArrowText.Contains(" m") && hud.TargetArrowChance == c.PercentText && hud.TargetArrowBand == c.Band,
					$"Fernkampf: Pfeil zeigt Entfernung „{hud.TargetArrowText}“ und Chance „{hud.TargetArrowChance}“ (Stufe {hud.TargetArrowBand})");
				Check(hud.Flight.TestTargetInfo.Contains("Treffer") && hud.Flight.TestTargetInfo.Contains(c.PercentText), $"Fernkampf: Zielkarte „{hud.Flight.TestTargetInfo}“");
				Check(hud.ThreatArrowMarkers.Count >= 1, $"Fernkampf: Pfeilgruppe zeigt den zweiten Gegner außerhalb ({hud.ThreatArrowMarkers.Count})");
				return false;
			}
			case 41:
			{
				// ── Waffentaste mit Chance: Gegner nah vor die Nase (60 m), in Reichweite und Winkel ──
				_frOff1 = new Vec2(0f, -60f);
				return false;
			}
			case 60:
			{
				_m.TestUpdateHud();
				string[] details = _m.TestBayDetails.ToArray();
				var states = _m.TestBayKeys.Select((_, i) => _m.TestBayState(i)).ToArray();
				bool anyReady = states.Contains("Ready");
				var fc = _m.TargetForecast();
				if (anyReady) Check(details.Any(d => d.StartsWith("FEUER · ") && d.EndsWith(" %")), $"Fernkampf: Waffentaste „FEUER · n %“ ({string.Join(" | ", details)})");
				else Check(true, $"Fernkampf: keine Waffe bereit ({string.Join(" | ", states)}) — Tastentext nicht prüfbar");
				Check(fc is { Distance: > 40f and < 80f }, "Fernkampf: Ziel jetzt ≈ 60 m");
				return false;
			}
			case 62:
			{
				// ── Taktikzoom: Ziel auf 150 m ──
				_frOff1 = new Vec2(0f, -150f); _frOff2 = new Vec2(600f, 0f);
				return false;
			}
			case 70:
			{
				_m.TestSetCam(0f, OrbitCamera.DefaultPitchDeg, OrbitCamera.DefaultDistance);
				_m.TestSettleCam();
				float d = _m.TacticalZoom();
				Check(d > 0f, $"Fernkampf: Taktikzoom setzt den Abstand ({d:0})");
				_m.TestSettleCam();
				float shown = _m.TestCamDistance;
				Check(shown >= 1.15f * 150f && shown <= 450f * 1.01f, $"Fernkampf: Taktikzoom bringt Schiff und Ziel ins Bild (Abstand {shown:0} ≥ {1.15f * 150f:0})");
				return false;
			}
			case 90:
			{
				Check(hud.RangeArcsDrawn >= 1, $"Fernkampf: Reichweitenmarken gezeichnet ({hud.RangeArcsDrawn})");
				var tw = _m.View.ShipPosition(_frFoe!.Id); Vector2? target = tw is { } v3 ? _m.TestCam.UnprojectPosition(v3) : null;
				Check(target is null || new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size).HasPoint(target.Value), $"Fernkampf: Ziel liegt nach dem Taktikzoom im Bild ({target})");
				return false;
			}
			case 92:
			{
				// ── Strahl wächst, Leuchtspur fliegt, Einschlag erst bei Ankunft ──
				var cv = _m.TestCombatView;
				cv.Reset();   // Strahlen früherer Stufen (Startzeit aus dem langen Lauf, später als t0) zählten sonst als „wachsend mit Spitze 0“ mit — im vollen Lauf rot, ab Stufe 219 grün
				var a = new ShipId(910001); var b = new ShipId(910002);
				Vector3? Pos(ShipId id) => id == a ? new Vector3(0f, 0f, 0f) : new Vector3(0f, 0f, -600f);
				double t0 = 1000.0;
				cv.Shot(a, b, DamageType.Energy, true, t0, 1);
				cv.UpdateBeams(Pos, t0 + 0.1);
				Check(cv.GrowingBeams == 1 && Mathf.Abs(cv.MinTipFraction - 0.2f) < 0.03f && cv.ImpactsShown == 0, $"Fernkampf: Strahl wächst mit 1200 m/s (Spitze {cv.MinTipFraction:0.00} nach 0,1 s von 0,5 s, Einschläge {cv.ImpactsShown})");
				cv.UpdateBeams(Pos, t0 + 0.55);
				Check(cv.GrowingBeams == 0, "Fernkampf: Strahl am Ziel angekommen");
				cv.Reset();
				double t1 = 2000.0;
				cv.Shot(a, b, DamageType.Kinetic, true, t1, 2);
				cv.UpdateBeams(Pos, t1 + 0.6);
				Check(cv.GrowingBeams == 1 && Mathf.Abs(cv.MinTipFraction - 0.45f) < 0.05f, $"Fernkampf: Leuchtspur fliegt mit 450 m/s (Spitze {cv.MinTipFraction:0.00} nach 0,6 s von 1,33 s)");
				cv.UpdateBeams(Pos, t1 + 1.6);
				Check(cv.GrowingBeams == 0, "Fernkampf: Leuchtspur am Ziel");
				cv.Reset();
				// Randimpuls außerhalb des Bildes
				hud.EdgePulse(new Vector2(-400f, 300f), Colors.Orange);
				return false;
			}
			case 95:
			{
				Check(hud.EdgePulsesDrawn >= 1, $"Fernkampf: Randimpuls sichtbar ({hud.EdgePulsesDrawn})");
				Check(LongRangeView.MissileWarning(3.1f) == "Rakete in 4 s", "Fernkampf: Raketenwarnung „Rakete in n s“");
				return false;
			}
			case 100:
			{
				// ── keine Kamerasperre an großen Stationen ──
				_m.TestSetShipTarget(default);
				var st = u.Sectors[u.PlayerSector].Stations.Select(id => u.Stations[id]).OrderByDescending(s => s.Radius).First();
				_m.TestTeleportTo(st.Position + new Vec2(st.Radius + 20f, 0f));
				_m.TestSetCam(0f, OrbitCamera.DefaultPitchDeg, OrbitCamera.DefaultDistance);
				_m.TestSettleCam();
				Check(_m.TestStationZoom == 1f, $"Fernkampf: Kamera zoomt nahe der großen Station nicht von selbst ({_m.TestStationZoom:0.00})");
				_m.TestSetCam(0f, OrbitCamera.DefaultPitchDeg, OrbitCamera.MinDistance);
				_m.TestSettleCam();
				Check(_m.TestCamDistance < OrbitCamera.MinDistance * 1.3f, $"Fernkampf: Nahzoom bis zum Mindestabstand an der Station (Abstand {_m.TestCamDistance:0.0})");
				return false;
			}
			case 101:
				return true;
		}
		return false;
	}
}
