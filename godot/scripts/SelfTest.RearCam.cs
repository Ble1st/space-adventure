using Godot;
using SpaceSim.Core.Flight;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 230 (freie Kamera bleibt hinten): ohne Spielereingabe rastet die Kamera nie ein (auch nicht bei Yaw = Heck); ein Wisch, der sie
/// innerhalb ±15° ans Heck stellt, bindet sie — sie dreht beim Wenden mit (Abstand zur Heckrichtung bleibt); ein Wisch aus der Toleranz löst sie;
/// Moduswechsel und Zurücksetzen lösen sie. Mit dem alten Verhalten (Yaw bleibt stehen) scheitert die Mitdreh-Prüfung.
/// </summary>
public partial class SelfTest
{
	float _rcYawAtLock;

	static float RcHeadingDeg(float rad) => OrbitCamera.Wrap360(Mathf.RadToDeg(rad));

	bool RearCamStage(int f)
	{
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 5:
				if (_m.Docked) _m.TestUndock();
				return false;
			case 20:
			{
				_m.TestStopAutomation();
				_m.TestCameraAction("cam_free");
				Check(_m.TestCamMode == CameraMode.Free, "RC: Kameramodus frei");
				_m.TestHeading = 0.5f;
				// Yaw genau am Heck, aber nur gesetzt (kein Wisch): keine Bindung
				_m.TestSetCam(RcHeadingDeg(0.5f), 45f, 60f);
				return false;
			}
			case 24:
			{
				Check(!_m.TestRearLocked, "RC: ohne Spielereingabe rastet die Kamera nie ein (Yaw = Heck, kein Wisch)");
				_m.TestHeading = 1.5f;
				return false;
			}
			case 28:
			{
				Check(Mathf.Abs(OrbitCamera.ShortestAngleDelta(_m.TestCamState.Yaw, RcHeadingDeg(0.5f))) < 0.5f, "RC: ungebunden dreht die Kamera beim Wenden nicht mit");
				// Spieler stellt sie 10° neben das Heck (Kurs 1,5 rad), dann ein kleiner Wisch
				_m.TestSetCam(RcHeadingDeg(1.5f) + 10f, 45f, 60f);
				_m.TestCamDrag(1f, 0f);   // -0,35 Grad: Eingabe des Spielers
				return false;
			}
			case 32:
			{
				Check(_m.TestRearLocked, "RC: Wisch in die Heck-Toleranz (+-15 Grad) bindet die Kamera");
				_rcYawAtLock = _m.TestCamState.Yaw;
				float off0 = OrbitCamera.ShortestAngleDelta(RcHeadingDeg(1.5f), _rcYawAtLock);
				Check(Mathf.Abs(off0 - 9.65f) < 0.6f, $"RC: Abstand zur Heckrichtung bleibt wie gewischt ({off0:0.0} Grad)");
				_m.TestHeading = 3.0f;   // Schiff wendet um 1,5 rad
				return false;
			}
			case 36:
			{
				float off = OrbitCamera.ShortestAngleDelta(RcHeadingDeg(3.0f), _m.TestCamState.Yaw);
				Check(_m.TestRearLocked, "RC: Bindung bleibt beim Wenden");
				Check(Mathf.Abs(off - 9.65f) < 0.6f, $"RC: Kamera dreht beim Wenden mit, bleibt hinten ({off:0.0} Grad neben dem Heck)");
				_m.TestCamDrag(0f, 30f);   // nur Neigung: Bindung bleibt
				return false;
			}
			case 38:
			{
				Check(_m.TestRearLocked, "RC: senkrechtes Wischen (Neigung) loest die Bindung nicht");
				_m.TestCamDrag(100f, 0f);   // 35 Grad weg
				return false;
			}
			case 41:
			{
				Check(!_m.TestRearLocked, "RC: Wisch aus der Toleranz loest die Bindung");
				_rcYawAtLock = _m.TestCamState.Yaw;
				_m.TestHeading = 0.2f;
				return false;
			}
			case 45:
			{
				Check(Mathf.Abs(OrbitCamera.ShortestAngleDelta(_rcYawAtLock, _m.TestCamState.Yaw)) < 0.5f, "RC: geloest bleibt der Yaw beim Wenden stehen");
				_m.TestSetCam(RcHeadingDeg(0.2f), 45f, 60f); _m.TestCamDrag(1f, 0f);
				return false;
			}
			case 48:
			{
				Check(_m.TestRearLocked, "RC: erneut gewischt bindet wieder");
				_m.TestResetCam();
				return false;
			}
			case 50:
			{
				Check(!_m.TestRearLocked, "RC: Kamera zuruecksetzen loest die Bindung");
				_m.TestSetCam(RcHeadingDeg(0.2f), 45f, 60f); _m.TestCamDrag(1f, 0f);
				return false;
			}
			case 53:
			{
				Check(_m.TestRearLocked, "RC: gebunden vor Moduswechsel");
				_m.TestCameraAction("cam_chase"); _m.TestCameraAction("cam_free");
				return false;
			}
			case 56:
			{
				Check(!_m.TestRearLocked, "RC: Moduswechsel loest die Bindung");
				_m.TestResetCam();
				return true;
			}
		}
		return false;
	}
}
