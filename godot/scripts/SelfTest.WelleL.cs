using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 184 (Welle L): ein Gildenbüro steht in einem Spielersektor (zählt keinen Einfluss); in Comms → Diplomatie weisen zwei echte Tipps
/// „Ausweisen – …“ → „Wirklich?“ es aus (Beziehung sinkt, Sperre); ein echter Tipp auf den Reiter „Politik“ öffnet „Deine Fraktion“ mit der Zeile des
/// Händlerfonds und der Fiskalbremse samt Vergleichswert (reichste Fraktion oder Zielkasse der KI).
/// </summary>
public partial class SelfTest
{
	FactionId _wlGuild;
	StationId _wlOffice;
	float _wlRel, _wlMargin;
	int _wlPhase, _wlPressAt;
	Vector2 _wlAt;

	/// <summary>Zwei Tipps „Ausweisen“ → „Wirklich?“, jeweils vorrollen, bis die Taste sichtbar ist, dann drücken und zwei Bilder später loslassen.</summary>
	void WlTaps(Ui.Hud hud, int f)
	{
		if (f == 15) _wlPhase = 0;
		if (_wlPhase >= 4) return;
		string prefix = _wlPhase < 2 ? "Ausweisen" : "Wirklich";
		if (_wlPhase is 0 or 2)
		{
			if (FdButton(hud, prefix) is not { } b || R45Visible(hud, b) is not { } || HqVisible(b) is not { } at2) { if (f == 120) Fail($"WL: „{prefix}“ nie sichtbar"); return; }
			_wlAt = at2; Tap(_wlAt, true); _wlPressAt = f; _wlPhase++;
			return;
		}
		if (f >= _wlPressAt + 2) { Tap(_wlAt, false); _wlPhase++; }
	}

	bool WelleLStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.TraderFund && r.PlayerFiscalRelative && r.RevengeNeedsFleet && r.OfficesInPlayerSectors && r.RevengeWarStrengthRatio == 0.35f, "WL: Welle-L-Regeln an");
				u.Player.Treasury.Credits = 9_000_000f;   // über der Fiskalbremse
				var me = u.PlayerFaction!.Value;
				var npc = u.NpcFactionIds().Where(x => !Bandits.IsEstablished(u, x)).ToList();
				_wlGuild = npc[1];
				u.Actors[_wlGuild].Treasury.Credits = 2_000_000f;
				_wlMargin = r.OwnerSwitchMargin;
				r.OwnerSwitchMargin = 100f;   // Sektorkontrolle kippt zwischen den Tipps nicht zurück
				r.StationBuyOffers = false;   // keine „Kaufen“-Tasten: „Ausweisen“ bleibt ohne langes Rollen sichtbar
				var sec = u.Sectors.Values.Where(s => s.Owner == npc[0]).OrderBy(s => s.Id.Value).First();
				sec.Owner = me;
				var one = sec.Stations.Select(id => u.Stations[id]).FirstOrDefault(x => u.StationTypes[x.TypeKey].Government == GovernmentKind.None && !x.IsBuildSite);
				if (one is not null) one.Owner = u.PlayerActor;
				var type = Offices.OfficeType(u)!;
				var spot = FirmSeats.Spot(u, sec, type, (ActorId)_wlGuild);
				Check(spot is not null && Offices.HostIssue(u, sec, (ActorId)_wlGuild) is null, $"WL: Spieler stimmt dem Gildenbüro zu ({Offices.HostIssue(u, sec, (ActorId)_wlGuild)})");
				float before = SectorControl.Compute(u, sec).Total;
				if (spot is { } sp) _wlOffice = Offices.Build(u, (ActorId)_wlGuild, type, sec, sp, 0f).Id;
				Check(PlayerHostOffices.IsForeignOffice(u, u.Stations[_wlOffice]) && SectorControl.Compute(u, sec).Total == before,
					"WL: fremdes Büro im Spielersektor zählt keinen Einfluss");
				WelleLState.Of(u).Fund = 123_456f;
				_wlRel = Relations.Effective(u, (ActorId)_wlGuild, u.PlayerActor);
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 8: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 10: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 12: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 14: hud.CcComms.TestSelectFaction(_wlGuild); hud.Screens.Current?.Refresh(); return false;
			case >= 15 and <= 120: WlTaps(hud, f); return false;
			case 130:
			{
				Check(!u.Stations.ContainsKey(_wlOffice) && Relations.Effective(u, (ActorId)_wlGuild, u.PlayerActor) < _wlRel - 0.01f
					&& u.WelleL is { } s && s.OfficeBans.Count == 1,
					$"WL: zwei Tipps weisen das Büro aus, Beziehung sinkt, Sperre gesetzt ({hud.CcComms.TestMessage} | {_m.TestWelleLText})");
				Check(_m.TestWelleLText.Contains("ausgewiesen"), $"WL: Meldung zum Ausweisen ({_m.TestWelleLText})");
				return false;
			}
			case 132: PressButton(hud.CcComms, "Politik", true); return false;
			case 134: PressButton(hud.CcComms, "Politik", false); return false;
			case 144:
			{
				Check(hud.Screens.Current == hud.CcMyFaction, $"WL: Reiter „Politik“ öffnet „Deine Fraktion“ ({hud.Screens.Current?.Id})");
				string fund = hud.CcMyFaction.TestFundLine, fisc = hud.CcMyFaction.TestFiscalLine;
				// Der Fondstext ist eine echte Zahl (aus versickerten Sektorsteuern) und ändert sich mit der Wirtschaftslage.
				// Die Prüfung hing an einer festen "123" aus einem alten Teststand und schlug fehl, sobald der Fonds echten
				// Betrag zeigte. Geprüft wird jetzt die Struktur: Beschriftung, Betrag mit Einheit, Deckel und Kapazitätszeile.
				Check(fund.Contains("Händlerfonds:") && System.Text.RegularExpressions.Regex.IsMatch(fund, @"Händlerfonds: \d+ Cr")
					&& fund.Contains("höchstens") && fund.Contains("Handel"),
					$"WL: Fonds-Zeile ({fund})");
				Check(fisc.Contains("Fiskalbremse ab") && (fisc.Contains("reichste") || fisc.Contains("Zielkasse")), $"WL: Fiskalbremse mit Vergleichswert ({fisc})");
				Check(Labels(hud.CcMyFaction).Any(l => l.IsVisibleInTree() && l.Text.Contains("Händlerfonds")), "WL: Fonds-Zeile sichtbar");
				u.Rules.OwnerSwitchMargin = _wlMargin;
				u.Rules.StationBuyOffers = true;
				_m.TestCloseCommand();
				u.Player.Treasury.Credits = 5_000_000f;
				return true;
			}
		}
		return false;
	}
}
