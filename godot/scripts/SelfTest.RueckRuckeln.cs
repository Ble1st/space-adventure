using Godot;
using SpaceSim.Core.Flight;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 221 (Handytest „Rückansicht: Kamera ruckelt nahe Objekten nach vorne und hinten“): Rückansicht, das Schiff steht; eine zusätzliche belegte
/// Fläche unten im Bild (wie Kontexttaste/Zielkarte nahe einer Station) verkleinert das freie Feld, sodass der volle Vorausblick das Schiff hinausschieben würde.
/// Zuerst mit der alten Regel (Rückzug nur am Ist-Blickpunkt): der Blickpunkt springt vor und zurück. Dann mit der neuen Regel: er kommt zur Ruhe.
/// </summary>
public partial class SelfTest
{
	Vector3 _rrLast;
	int _rrFlipsOld, _rrFlipsNew, _rrDir;
	float _rrMoveNew;

	bool RueckRuckelStage(int f)
	{
		var hud = _m.HudRef.Flight;
		void Track(ref int flips, bool late)
		{
			var c = _m.TestChaseFocus.Focus;
			float d = c.Length() - _rrLast.Length();
			int dir = d > 0.01f ? 1 : d < -0.01f ? -1 : 0;
			if (dir != 0 && _rrDir != 0 && dir != _rrDir) flips++;
			if (dir != 0) _rrDir = dir;
			if (late) _rrMoveNew += (c - _rrLast).Length();
			_rrLast = c;
		}
		switch (f)
		{
			case 1:
				if (_m.TestDocked) _m.TestUndock();
				return false;
			case 20:
			{
				_m.TestCameraAction("cam_chase"); _m.TestCameraAction("cam_reset");
				var vs = _m.GetViewport().GetVisibleRect().Size;
				hud.TestBlock = new Rect2(0f, vs.Y * 0.54f, vs.X, vs.Y * 0.46f);   // unteres Bilddrittel belegt — dort liegt das Schiff in der Rückansicht
				_m.TestNoChaseFix = true; _rrDir = 0; _rrLast = _m.TestChaseFocus.Focus;
				return false;
			}
		}
		if (f > 40 && f <= 160) Track(ref _rrFlipsOld, false);
		if (f == 170) { _m.TestNoChaseFix = false; _rrDir = 0; _rrLast = _m.TestChaseFocus.Focus; }
		if (f == 200) { _rrDir = 0; _rrLast = _m.TestChaseFocus.Focus; }   // nach dem Umschalten 0,5 s einschwingen lassen
		if (f > 200 && f <= 400) Track(ref _rrFlipsNew, f > 280);
		if (f < 410) return false;
		GD.Print($"Rückansicht-Ruckeln: alt {_rrFlipsOld} Richtungswechsel, neu {_rrFlipsNew}, Bewegung nach Einschwingen {_rrMoveNew:0.00} m, Anteil {_m.TestChaseFocus.K:0.00}");
		Check(_rrFlipsOld >= 6, $"Rückansicht: alte Regel ruckelt nachweislich ({_rrFlipsOld} Richtungswechsel in 2 s)");
		Check(_rrFlipsNew <= 1, $"Rückansicht: Blickpunkt ruckelt nicht mehr ({_rrFlipsNew} Richtungswechsel)");
		Check(_rrMoveNew < 0.2f, $"Rückansicht: Blickpunkt steht nach dem Einschwingen ({_rrMoveNew:0.00} m)");
		hud.TestBlock = null;
		_m.TestCameraAction("cam_free");
		return true;
	}
}
