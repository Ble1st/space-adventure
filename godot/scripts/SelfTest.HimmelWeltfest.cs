using System.Linq;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Flight;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 222 (Handytest „Planet im Hintergrund nicht an der Spielerkamera hängen“): in der Rückansicht steht der Himmelsplanet in einer
/// festen Weltrichtung. Eine Kurve um 60° dreht die Kamera — der Planet bleibt in der Welt stehen und wandert dadurch im Bild; zurück auf den alten
/// Kurs steht er wieder an der alten Bildstelle. Mit dem alten Verhalten (Runde 44: Himmel dreht und neigt sich in der Rückansicht mit der Kamera)
/// drehte sich die Weltrichtung des Planeten um genau den Kurswechsel mit und er stand im Bild still — beide Prüfungen scheiterten.
/// </summary>
public partial class SelfTest
{
	Vector3 _hwDirA;
	(float Share, float Cx, float Cy) _hwA;

	/// <summary>Weltrichtung der Planetenmitte aus der Drehung, die die Umgebung gerade trägt.</summary>
	Vector3 PlanetWorldDir()
	{
		var u = _m.Session.U;
		var sec = u.Sectors[u.PlayerSector];
		if (!SkyboxView.Manifest.TryGetValue(sec.Skybox, out var e)) return Vector3.Zero;
		var env = _m.GetChildren().OfType<WorldEnvironment>().First().Environment;
		var rot = Basis.FromEuler(env.SkyRotation).Transposed();   // Welt → Panorama
		return (rot.Transposed() * SkyboxView.PanoramaDir(e.FocusU, e.FocusV)).Normalized();
	}

	bool HimmelWeltfestStage(int f)
	{
		var u = _m.Session.U;
		switch (f)
		{
			case 1:
			{
				var p = u.Sectors.Values.Where(s => s.Planet is not null && SkyboxView.Manifest.TryGetValue(s.Skybox, out var e) && e.Planet)
					.OrderBy(s => s.Id.Value).First();
				_m.TestEnterSector(p.Id);
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 60:
				_m.TestCameraAction("cam_chase"); _m.TestCameraAction("cam_reset");
				_m.TestFace(ShipAhead(0f));
				_m.TestCameraAction("cam_chase");   // SnapHeading auf den Kurs
				return false;
			case 180:
				_hwDirA = PlanetWorldDir();
				_hwA = PlanetOnScreen();
				Check(_hwA.Share > 0.005f, $"Himmel weltfest: Planet in der Standard-Rückansicht sichtbar (Anteil {_hwA.Share:P1})");
				_m.TestFace(ShipAhead(60f));   // Kurve um 60°: die Rückansicht dreht mit
				return false;
			case 360:
			{
				float yaw = _m.TestCamAngles.Yaw;
				Check(Mathf.Abs(Mathf.Wrap(yaw - 60f, -180f, 180f)) < 3f, $"Himmel weltfest: Rückansicht hat die Kurve mitgedreht (Kamera-Gier {yaw:0.0}°)");
				var dir = PlanetWorldDir();
				float turned = Mathf.RadToDeg(dir.AngleTo(_hwDirA));
				Check(turned < 0.5f, $"Himmel weltfest: Weltrichtung des Planeten bleibt bei der Kurve (gedreht um {turned:0.0}°; altes Mitdrehen: ≈ 60°)");
				var b = PlanetOnScreen();
				float moved = b.Share <= 0f ? 1f : Mathf.Sqrt((b.Cx - _hwA.Cx) * (b.Cx - _hwA.Cx) + (b.Cy - _hwA.Cy) * (b.Cy - _hwA.Cy));
				Check(moved > 0.1f, $"Himmel weltfest: Planet wandert im Bild, wenn die Kamera dreht (Schwerpunkt x {_hwA.Cx:0.00}→{b.Cx:0.00}, y {_hwA.Cy:0.00}→{b.Cy:0.00}, Anteil {b.Share:P1})");
				GD.Print($"Himmel weltfest: Kurve 60° — Planet gedreht {turned:0.00}°, im Bild verschoben {moved:0.00}");
				_m.TestFace(ShipAhead(0f));
				return false;
			}
			case 540:
			{
				var c = PlanetOnScreen();
				Check(Mathf.Abs(c.Cx - _hwA.Cx) < 0.03f && Mathf.Abs(c.Cy - _hwA.Cy) < 0.03f,
					$"Himmel weltfest: zurück auf Kurs -Z steht der Planet wieder an der alten Bildstelle (x {_hwA.Cx:0.00}/{c.Cx:0.00}, y {_hwA.Cy:0.00}/{c.Cy:0.00})");
				_m.TestCameraAction("cam_free");
				_m.TestSetCam(90f, OrbitCamera.DefaultPitchDeg, 44.94f);
				return false;
			}
			case 600:
			{
				float turned = Mathf.RadToDeg(PlanetWorldDir().AngleTo(_hwDirA));
				Check(turned < 0.5f, $"Himmel weltfest: freie Kamera um 90° gedreht — Planet bleibt in der Welt stehen ({turned:0.0}°)");
				_m.TestCameraAction("cam_reset");
				return true;
			}
		}
		return false;
	}
}
