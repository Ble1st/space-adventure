using System.Linq;
using Godot;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 223 (Handytest „Befehl geben, im Befehlsstand mit X beenden — das Schiff denkt noch, es hätte einen Befehl, und mit Zeit ×10 ist
/// das Schiff winzig, ohne Zoomänderung“). Gemessen (Sonde dieser Stufe vor der Korrektur): (1) nach X blieb <c>Ship.Command</c> gesetzt (X pausierte
/// nur, Runde 45); (2) wurde der Befehl angedockt gegeben, blieb der Spielerknoten auf dem Andock-Maßstab 0,10 — der Befehlsstand beendete den
/// Andock-Zustand der Ansicht, setzte den Maßstab aber nie zurück; das Schiff flog auf 10 % Größe weiter, auch nach X und im Zeitraffer, während
/// der Kameraabstand unverändert blieb (44,9). Diese Stufe gibt den Befehl angedockt über denselben Weg wie die Flotte, drückt X im Flug, schaltet
/// ×10 ein und prüft: Befehl wirklich weg, kein Befehlsstand-Rest, kein Wiedereintritt, Maßstab 1, Kamera unverändert, Schiff in der Bildmitte.
/// </summary>
public partial class SelfTest
{
	float _bxDist;

	bool BefehlXStage(int f)
	{
		var u = _m.Session.U;
		var me = u.Ships[u.PlayerShip];
		float CamDist() => (_m.TestCam.GlobalPosition - _m.TestPlayerNodePos).Length();
		switch (f)
		{
			case 1:
				if (_m.TestDocked) _m.TestUndock();
				_m.TestCameraAction("cam_free"); _m.TestCameraAction("cam_reset");
				return false;
			case 60:
			{
				var dock = u.Stations.Values.Where(s => s.Sector == u.PlayerSector && s.Site is null && SpaceSim.Core.Simulation.Docking.Issue(u, s, me) is null)
					.OrderBy(s => (s.Position - me.Position).Length).First();
				_m.TestDockAt(dock.Id);
				return false;
			}
			case 150:
			{
				Check(_m.TestDocked, "Befehl+X: angedockt");
				var st = u.Stations.Values.Where(s => s.Sector == u.PlayerSector && s.Id != me.DockedAt).OrderByDescending(s => (s.Position - me.Position).Length).First();
				// Zielpunkt (keine Station): das Schiff soll bei X noch unterwegs sein, nicht schon am Ziel angedockt (großes Schiff aus Vorstufen ist schnell)
				var to = st.Position - me.Position;
				var point = me.Position + to * (System.MathF.Min(1500f, to.Length * 0.8f) / System.MathF.Max(1f, to.Length));
				bool ok = _m.TestGiveLikeFleet(new GoToCommand(u.PlayerSector, point, default));
				Check(ok && _m.TestSpectating, "Befehl+X: Befehl (angedockt, über die Flotte) startet den Befehlsstand");
				return false;
			}
			case 280:
			{
				Check(me.Transit is not null && _m.TestPlayerNodeVisible, "Befehl+X: Schiff hat abgelegt und fliegt sichtbar");
				float sc = _m.TestPlayerScale.X;
				Check(Mathf.Abs(sc - 1f) < 0.01f, $"Befehl+X: Schiff fliegt in voller Größe (Maßstab {sc:0.00}; vorher blieb der Andock-Maßstab 0,10)");
				return false;
			}
			case 300:
				Check(me.Transit is not null && me.DockedAt.Value == 0, "Befehl+X: X während der Reise (unterwegs, nicht angedockt)");
				_m.TestPressX();
				return false;
			case 302:
			{
				Check(me.Command is null, $"Befehl+X: X beendet den Befehl ({me.Command?.Kind ?? "keiner"})");
				Check(me.Order is null && me.Transit is null, "Befehl+X: kein Arbeitsauftrag und keine Reise mehr");
				Check(!_m.TestSpectating && !u.PlayerSpectates && !_m.HudRef.Spectate.Visible, "Befehl+X: Befehlsstand aus (keine Leiste „Befehl läuft“)");
				Check(_m.TestAutopilotTarget is null, "Befehl+X: kein Autopilot-Rest");
				string d = SpaceSim.Core.Simulation.Commands.Describe(u, me);
				Check(!d.Contains("pausiert"), $"Befehl+X: Schiffsanzeige ohne Befehl („{d}“)");
				_bxDist = CamDist();
				_m.TestSetFast(true);
				return false;
			}
		}
		if (f == 290 || f == 310 || f == 700) GD.Print($"[bx] f{f} {_m.TestCamDiag} camDist {CamDist():0.0}");
		if (f > 302 && f <= 700 && f % 20 == 0)
		{
			float sc = _m.TestPlayerScale.X;
			float dd = CamDist();
			var sp = _m.TestProject(_m.TestPlayerNodePos) / _m.GetViewport().GetVisibleRect().Size;
			if (me.Command is not null || _m.TestSpectating) Check(false, $"Befehl+X (×10, Bild {f}): Befehl/Befehlsstand kam zurück ({me.Command?.Kind}, Befehlsstand {_m.TestSpectating})");
			if (Mathf.Abs(sc - 1f) > 0.01f) Check(false, $"Befehl+X (×10, Bild {f}): Schiff verkleinert (Maßstab {sc:0.00})");
			if (Mathf.Abs(dd - _bxDist) > 0.5f) Check(false, $"Befehl+X (×10, Bild {f}): Kameraabstand ohne Eingabe geändert ({_bxDist:0.0} → {dd:0.0})");
			if (Mathf.Abs(sp.X - 0.5f) > 0.05f || Mathf.Abs(sp.Y - 0.5f) > 0.05f) Check(false, $"Befehl+X (×10, Bild {f}): Schiff nicht in der Bildmitte ({sp.X:0.00}, {sp.Y:0.00})");
		}
		if (f < 720) return false;
		Check(_m.TestFast, "Befehl+X: Zeitraffer blieb an (kein Andocken, kein Gefecht)");
		GD.Print($"Befehl+X: Befehl {(me.Command?.Kind ?? "keiner")}, Maßstab {_m.TestPlayerScale.X:0.00}, Kameraabstand {_bxDist:0.0} → {CamDist():0.0}");
		_m.TestSetFast(false);
		return true;
	}
}
