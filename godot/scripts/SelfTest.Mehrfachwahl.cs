using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 212 (Mehrfachwahl im Besitz): Besitz → Schalter „Mehrfachwahl“ per echtem Tipp, drei Schiffe ankreuzen, „Halten“ an alle,
/// „Verband bilden“, Schalter wieder aus (Auswahl geleert). Danach der Schmalfall (Handygröße) ohne überlaufende Tasten.
/// </summary>
public partial class SelfTest
{
	ShipId _mwA, _mwB, _mwC;

	bool MehrfachwahlStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		var asr = hud.CcAssets;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 4:
				_m.Session.RunTicks(2);
				if (_m.TestDocked) _m.TestUndock();
				u.WalletOf(u.Ships[u.PlayerShip]).Credits = 200000f;
				return false;
			case 90:
			{
				Ship Spawn() { var s = DebugSpawn.SpawnShip(u, "pip", out var m); Check(s is not null, $"MW: Spawn ({m})"); return s!; }
				_mwA = Spawn().Id; _mwB = Spawn().Id; _mwC = Spawn().Id;
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets);
				return false;
			}
			case 95: hud.HideAlert(); hud.Toast("", 0.01f); return false;
			case 96:
				Check(_m.TestScreenOpen("cc.assets"), "MW: Besitz offen");
				asr.TestSetTab("ships");
				return false;
		}
		if (f >= 100 && f < 104) { FoTap(f, 100, () => asr.TestMultiButton("toggle"), "Mehrfachwahl"); return false; }
		if (f == 106)
		{
			Check(asr.TestMultiOn && asr.TestMultiSelection.Count == 0, "MW: Mehrfachwahl per Tipp an, nichts gewählt");
			return false;
		}
		if (f >= 108 && f < 112) { FoTap(f, 108, () => asr.TestMultiRow(_mwA), "Schiff A"); return false; }
		if (f >= 112 && f < 116) { FoTap(f, 112, () => asr.TestMultiRow(_mwB), "Schiff B"); return false; }
		if (f >= 116 && f < 120) { FoTap(f, 116, () => asr.TestMultiRow(_mwC), "Schiff C"); return false; }
		if (f == 122)
		{
			var want = new[] { _mwA.Value, _mwB.Value, _mwC.Value };
			Check(asr.TestMultiSelection.OrderBy(v => v).SequenceEqual(want), $"MW: drei Schiffe per Tipp gewählt ({string.Join(",", asr.TestMultiSelection)})");
			Check(asr.TestMultiRow(_mwA)?.Text.StartsWith("☑") == true, $"MW: Zeile zeigt das Häkchen ({asr.TestMultiRow(_mwA)?.Text})");
			return false;
		}
		if (f >= 124 && f < 128) { FoTap(f, 124, () => asr.TestMultiButton("cmd:" + CommandKinds.Hold), "Halten"); return false; }
		if (f == 130)
		{
			int hold = new[] { _mwA, _mwB, _mwC }.Count(id => u.Ships[id].Command is HoldCommand);
			Check(hold >= 2, $"MW: „Halten“ an die Auswahl ({hold} halten; {asr.TestMultiMessage})");
			Check(asr.TestMultiMessage.Contains("von 3 übernommen"), $"MW: Ergebniszeile „n von 3 übernommen“ ({asr.TestMultiMessage})");
			return false;
		}
		if (f >= 132 && f < 136) { FoTap(f, 132, () => asr.TestMultiButton("bilden"), "Verband bilden"); return false; }
		if (f == 138)
		{
			var q = Squadrons.Get(u, u.Ships[_mwA]);
			Check(q is not null && q.Members.Count == 3 && q.Leader == _mwA, $"MW: Verband aus der Auswahl gebildet ({asr.TestMultiMessage})");
			var ov = Buttons(asr).Where(b => b.IsVisibleInTree()).Select(b => b.Overflow()).Where(o => o.Length > 0).ToList();
			Check(ov.Count == 0, $"MW: keine Taste läuft über ({string.Join(" | ", ov)})");
			return false;
		}
		if (f >= 140 && f < 144) { FoTap(f, 140, () => asr.TestMultiButton("toggle"), "Mehrfachwahl aus"); return false; }
		if (f == 146)
		{
			Check(!asr.TestMultiOn && asr.TestMultiSelection.Count == 0 && asr.TestMultiButton("alle") is null, "MW: Schalter aus leert die Auswahl, Einzelansicht zurück");
			Squadrons.Disband(u, Squadrons.Get(u, u.Ships[_mwA])!, out _);
			foreach (var id in new[] { _mwA, _mwB, _mwC }) Commands.Cancel(u, u.Ships[id]);
			return true;
		}
		return false;
	}
}
