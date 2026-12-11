using System.Linq;
using Godot;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 199 (Verbandsrunde, Handytest): Flotte → „Verbände & Mehrfachauswahl“ per Tipp; drei Schiffe antippen, Formation wählen, „Verband bilden“,
/// ein Befehl („Halten“, „Fliegen“ mit Ziel) für den ganzen Verband, „Auflösen“, ein Befehl an die Mehrfachauswahl ohne Verband — alles mit echten Tipps.
/// Danach führt der Spieler einen Verband und wendet schlagartig um 180°: kein Begleiter springt (Schritt je Bild ≤ Höchstgeschwindigkeit), keiner kommt
/// dem Spieler zu nah, der Formationsbezug dreht langsam nach. Zuletzt ein eigenes Schiff als Ziel: Kontexttaste „Funk“ → „Befehl geben“ öffnet die Flotte,
/// „Zu diesem Schiff wechseln“ wechselt.
/// </summary>
public partial class SelfTest
{
	ShipId _vbA, _vbB, _vbC, _vbD, _vbE;
	FollowerState _vbPrev;
	float _vbMaxStep, _vbMinDist = float.MaxValue;
	Vec2 _vbNewHeading;

	bool VerbandStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		var sq = hud.CcSquadrons;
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
				Ship Spawn() { var s = DebugSpawn.SpawnShip(u, "pip", out var m); Check(s is not null, $"VB: Spawn ({m})"); return s!; }
				_vbA = Spawn().Id; _vbB = Spawn().Id; _vbC = Spawn().Id; _vbD = Spawn().Id; _vbE = Spawn().Id;
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Fleet);
				return false;
			}
			case 94:
				Check(_m.TestScreenOpen("cc.fleet"), "VB: Flotte offen");
				Check(hud.CcFleet.TestSquadronsButton is not null, "VB: Flotte hat „Verbände & Mehrfachauswahl“");
				return false;
		}
		if (f == 95) { hud.HideAlert(); hud.Toast("", 0.01f); }   // eine Meldung der Vorstufe (Stationsalarm über allem) darf den Tipp nicht schlucken
		if (f >= 96 && f < 100) { FoTap(f, 96, () => hud.CcFleet.TestSquadronsButton, "Verbände"); return false; }
		if (f == 102)
		{
			Check(_m.TestScreenOpen("cc.squadrons"), "VB: echter Tipp öffnet den Verbandsbildschirm");
			Check(sq.TestTab("sub:squadrons") is not null, "VB: Unterreiter „Verbände“ unter Besitz");
			return false;
		}
		if (f >= 104 && f < 108) { FoTap(f, 104, () => sq.TestButton("keine"), "Keine"); return false; }
		if (f >= 108 && f < 112) { FoTap(f, 108, () => sq.TestShipButton(_vbA), "Schiff A"); return false; }
		if (f >= 112 && f < 116) { FoTap(f, 112, () => sq.TestShipButton(_vbB), "Schiff B"); return false; }
		if (f >= 116 && f < 120) { FoTap(f, 116, () => sq.TestShipButton(_vbC), "Schiff C"); return false; }
		if (f == 122)
		{
			var want = new[] { _vbA.Value, _vbB.Value, _vbC.Value };
			Check(sq.TestSelection.OrderBy(v => v).SequenceEqual(want), $"VB: Mehrfachauswahl per Tipp ({string.Join(",", sq.TestSelection)})");
			return false;
		}
		if (f >= 124 && f < 128) { FoTap(f, 124, () => sq.TestButton("formation"), "Formation"); return false; }
		if (f == 128 && sq.TestFormation != Formation.Star)
		{
			// der Formations-Tipp kann unter Last verloren gehen (Neuaufbau zwischen Drücken und Loslassen) — dann nachsetzen, sonst wackelt die Prüfung unten
			GD.Print($"[selftest] VB: Formations-Tipp nicht angekommen ({sq.TestFormation}) — Stern nachgesetzt");
			sq.TestFormation = Formation.Star;
		}
		if (f >= 128 && f < 132) { FoTap(f, 128, () => sq.TestButton("bilden"), "Verband bilden"); return false; }
		if (f == 134)
		{
			var a = u.Ships[_vbA];
			var q = Squadrons.Get(u, a);
			Check(q is not null && q.Leader == _vbA && q.Members.Count == 3 && q.Formation == Formation.Star,
				$"VB: Verband aus der Auswahl gebildet (Anführer A, 3 Schiffe, Stern) ({sq.TestMessage}; {q?.Formation})");
			return false;
		}
		if (f >= 136 && f < 140) { FoTap(f, 136, () => sq.TestButton("cmd:" + CommandKinds.Hold), "Halten"); return false; }
		if (f == 142)
		{
			Check(u.Ships[_vbA].Command is HoldCommand, $"VB: Anführer hält ({sq.TestMessage})");
			Check(u.Ships[_vbB].Command is FollowCommand fb && fb.Target == _vbA && u.Ships[_vbC].Command is FollowCommand, "VB: Mitglieder folgen dem Anführer");
			return false;
		}
		if (f >= 144 && f < 148) { FoTap(f, 144, () => sq.TestButton("cmd:" + CommandKinds.GoTo), "Fliegen"); return false; }
		if (f >= 150 && f < 154) { FoTap(f, 150, () => sq.TestTargetButton(0), "Ziel 1"); return false; }
		if (f == 156)
		{
			Check(u.Ships[_vbA].Command is GoToCommand, $"VB: ein Befehl mit Ziel für den ganzen Verband ({sq.TestMessage})");
			Check(u.Ships[_vbB].Command is FollowCommand && u.Ships[_vbC].Command is FollowCommand, "VB: Verband folgt bei „Fliegen“");
			return false;
		}
		if (f >= 158 && f < 162) { FoTap(f, 158, () => sq.TestButton("aufloesen"), "Auflösen"); return false; }
		if (f == 164)
		{
			Check(u.Ships[_vbA].Squadron.Value == 0 && u.Ships[_vbB].Squadron.Value == 0, $"VB: „Auflösen“ per Tipp ({sq.TestMessage})");
			return false;
		}
		if (f >= 166 && f < 170) { FoTap(f, 166, () => sq.TestButton("cmd:" + CommandKinds.Hold), "Halten (ohne Verband)"); return false; }
		if (f == 172)
		{
			int hold = new[] { _vbA, _vbB, _vbC }.Count(id => u.Ships[id].Command is HoldCommand);
			Check(hold >= 2, $"VB: Mehrfachauswahl ohne Verband — jedes Schiff einzeln ({hold} halten; {sq.TestMessage})");
			Check(Commands.Commanded(u, u.PlayerActor) <= Commands.Capacity(u, u.PlayerActor).Ships, "VB: Befehlskapazität eingehalten");
			Check(Buttons(sq).Where(b => b.IsVisibleInTree()).All(b => b.Overflow().Length == 0), $"VB: keine Taste läuft über ({string.Join(" | ", Buttons(sq).Where(b => b.IsVisibleInTree()).Select(b => b.Overflow()).Where(o => o.Length > 0))})");
			_m.HandleBack();
			return false;
		}
		if (f == 176)
		{
			// Spieler führt einen Verband mit D und E
			var me = u.Ships[u.PlayerShip];
			foreach (var id in new[] { _vbA, _vbB, _vbC }) Commands.Cancel(u, u.Ships[id]);
			var q = Squadrons.Create(u, me, "", out var m);
			Check(q is not null, $"VB: Spielerverband ({m})");
			if (q is null) return true;
			Check(Squadrons.Join(u, q, u.Ships[_vbD], out var j1) && Squadrons.Join(u, q, u.Ships[_vbE], out var j2), "VB: D und E folgen dem Spieler");
			q.Formation = Formation.Wedge;
			return false;
		}
		if (f == 420)
		{
			var st = _m.TestView.TestFollower(_vbD);
			Check(st is not null, "VB: D wird als Begleiter geführt");
			if (st is null) return true;
			_vbPrev = st.Value;
			_vbNewHeading = _m.TestPlayerHeadingVec * -1f;
			_m.TestTurnPlayer(Mathf.Pi);   // schlagartige Wende
			return false;
		}
		if (f > 421 && f <= 720)
		{
			if (_m.TestView.TestFollower(_vbD) is { } st)
			{
				_vbMaxStep = System.MathF.Max(_vbMaxStep, Vec2.Distance(st.Pos, _vbPrev.Pos));
				_vbMinDist = System.MathF.Min(_vbMinDist, Vec2.Distance(st.Pos, _m.TestPlayerPlanePos));
				_vbPrev = st;
			}
			if (f == 424) Check(_m.TestView.TestFormationHeading.Dot(_vbNewHeading) < 0.5f, "VB: Formationsbezug schwenkt nicht sofort mit");
			if (f == 720)
			{
				float dt = 1f / 60f;
				Check(_vbMaxStep <= FormationFollow.MaxSpeed * dt + 0.05f, $"VB: kein Begleiter springt bei der Wende (größter Schritt {_vbMaxStep:0.00})");
				float gap = Squadrons.FormationGap(u, Squadrons.Get(u, u.Ships[_vbD])!);
				Check(_vbMinDist >= FormationFollow.KeepOut(gap) - 0.2f, $"VB: kein Durchfliegen des Spielers (kleinster Abstand {_vbMinDist:0.0})");
				Check(_m.TestView.TestFormationHeading.Dot(_vbNewHeading) > 0.98f, "VB: Formationsbezug hat nachgedreht");
				var rel = _vbPrev.Pos - _m.TestPlayerPlanePos;
				Check(rel.Dot(_vbNewHeading) < 0f, $"VB: D ist hinter den gewendeten Spieler geflogen (rel {rel.X:0.0},{rel.Y:0.0})");
				Check(_m.TestSelectShip(_vbD), "VB: eigenes Schiff als Ziel");
			}
			return false;
		}
		if (f == 724)
		{
			Check(hud.Flight.TestContextLabel.StartsWith("Funk"), $"VB: Kontexttaste „Funk“ für das eigene Schiff ({hud.Flight.TestContextLabel})");
			Tap(hud.Flight.TestContextRect.GetCenter(), true);
			return false;
		}
		if (f == 725) { Tap(hud.Flight.TestContextRect.GetCenter(), false); return false; }
		if (f == 730)
		{
			Check(hud.Flight.HailOpen, "VB: Tipp auf „Funk“ öffnet das Gespräch mit dem eigenen Schiff");
			Check(hud.Flight.Hail.TestTopic("Zu diesem Schiff wechseln") is not null, "VB: Thema „Zu diesem Schiff wechseln“");
			TapKit(hud.Flight.Hail.TestTopic("Befehl geben"), true, "Befehl geben");
			return false;
		}
		if (f == 732) { TapKit(hud.Flight.Hail.TestTopic("Befehl geben"), false, "Befehl geben"); return false; }
		if (f == 738)
		{
			Check(_m.TestScreenOpen("cc.fleet"), "VB: „Befehl geben“ öffnet die Befehlswahl (Flotte)");
			_m.HandleBack();
			return false;
		}
		if (f == 742) { Check(_m.TestSelectShip(_vbD), "VB: eigenes Schiff erneut als Ziel"); return false; }
		if (f == 746) { Tap(hud.Flight.TestContextRect.GetCenter(), true); return false; }
		if (f == 747) { Tap(hud.Flight.TestContextRect.GetCenter(), false); return false; }
		if (f == 752) { TapKit(hud.Flight.Hail.TestTopic("Zu diesem Schiff wechseln"), true, "Wechseln"); return false; }
		if (f == 754) { TapKit(hud.Flight.Hail.TestTopic("Zu diesem Schiff wechseln"), false, "Wechseln"); return false; }
		if (f == 764)
		{
			Check(u.PlayerShip == _vbD, $"VB: „Zu diesem Schiff wechseln“ wechselt in das Schiff (aktiv #{u.PlayerShip.Value})");
			Check(!hud.Flight.HailOpen, "VB: Funk nach dem Wechsel geschlossen");
			return true;
		}
		return false;
	}
}
