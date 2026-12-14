using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 300 (Welle S, Regierungsunterhalt): neues Spiel (Händler), Sektorbehörde in Nebelmark → „Meine Fraktion“ zeigt die Netto-Zeile
/// „Steuern − Behörden“, „Sparbetrieb“ per echtem Tipp halbiert den Unterhalt (Zeile nennt den Grund, Knopf wird „Normalbetrieb“), „Effizienz 1“ per
/// zwei Tipps (Bestätigung) senkt ihn weiter und bucht die Kosten aus der Kasse.
/// </summary>
public partial class SelfTest
{
	Vector2 _rgAt;
	StationId _rgSeat;
	float _rgUpkeep0, _rgWallet;

	string RgNebelmarkLine() => _m.HudRef.CcMyFaction.TestEmpireLines.FirstOrDefault(l => l.Contains("Nebelmark")) ?? "";

	bool RegierungStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		var neb = u.Sectors.Values.First(s => s.Name.Contains("Nebelmark")).Id;
		float PerDay() => PlayerUpkeep.GovernmentPerTick(u, u.Stations[_rgSeat], u.StationTypes[u.Stations[_rgSeat].TypeKey]);
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
				Check(u.Rules.GovernmentSaving && u.Rules.SectorTaxPaysAuthorities && u.Rules.EfficiencyCosts.Count == 3 && u.Rules.PolicePairedFactor < 1f, "RG: Welle-S-Regeln in der Standardwelt an");
				u.Player.Treasury.Credits = 2_000_000f;
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				_m.TestEnterSector(neb);
				return false;
			case 12:
			{
				u.Rules.FoundingSites = false;   // Baustellen-Paket: dieser Strang prüft die fertige Behörde
				foreach (var c in new[] { new Vec2(0, 0), new(200, 200), new(-200, 200), new(200, -200), new(-200, -200), new(400, 0), new(-400, 0), new(0, 400), new(0, -400) })
				{
					_m.TestTeleportTo(c);
					if (PlayerSeats.FoundIssue(u, neb) is null) break;
				}
				Check(PlayerSeats.FoundIssue(u, neb) is null, $"RG: Behörde in Nebelmark möglich ({PlayerSeats.FoundIssue(u, neb)})");
				_rgSeat = PlayerSeats.Found(u, neb).Id;
				_rgUpkeep0 = PerDay();
				return false;
			}
			case 20:
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.MyFaction);
				hud.Screens.Current?.Refresh();
				return false;
			case 26:
			{
				hud.Screens.Current?.Refresh();
				string line = RgNebelmarkLine();
				Check(line.Contains("Steuern − Behörden"), $"RG: Netto-Zeile je Sektor „Steuern − Behörden“ ({line})");
				var b = R45Button(hud.CcMyFaction, "Sparbetrieb");
				Check(b is not null, "RG: Knopf „Sparbetrieb“ vorhanden");
				if (b is not null && HqVisible(b) is { } p) _rgAt = p;
				return false;
			}
			case 29:
			{
				hud.Screens.Current?.Refresh();
				if (R45Button(hud.CcMyFaction, "Sparbetrieb") is { } b && HqVisible(b) is { } p) _rgAt = p;
				return false;
			}
			case 30:
			{
				if (R45Button(hud.CcMyFaction, "Sparbetrieb") is { } b && HqVisible(b) is { } p) _rgAt = p;
				Tap(_rgAt, true);
				return false;
			}
			case 32: Tap(_rgAt, false); return false;
			case 38:
			{
				hud.Screens.Current?.Refresh();
				Check(GovernmentCosts.IsSaving(u, u.Stations[_rgSeat]), $"RG: Tipp schaltet den Sparbetrieb ein ({hud.CcMyFaction.TestPolicyMessage})");
				Check(PerDay() < _rgUpkeep0 * 0.51f, $"RG: Unterhalt halbiert ({PerDay()} gegen {_rgUpkeep0})");
				Check(R45Button(hud.CcMyFaction, "Normalbetrieb") is not null, "RG: Knopf wird „Normalbetrieb“");
				return false;
			}
			case >= 42 and <= 58:
			{
				if (f == 42) { _rgWallet = u.Player.Treasury.Credits; _rgUpkeep0 = PerDay(); }
				var st = u.Stations[_rgSeat];
				return TapTwice(f, 42, $"Effizienz 1: {GovernmentEfficiency.Cost(u, st):0} Cr", ref _rgAt);
			}
			case 64:
			{
				hud.Screens.Current?.Refresh();
				Check(GovernmentCosts.EfficiencyLevel(u, _rgSeat) == 1, $"RG: zwei Tipps bauen Effizienzstufe 1 ({hud.CcMyFaction.TestPolicyMessage})");
				Check(PerDay() < _rgUpkeep0 * 0.81f, $"RG: Unterhalt −20 % ({PerDay()} gegen {_rgUpkeep0})");
				Check(u.Player.Treasury.Credits < _rgWallet - 1000f, "RG: Kosten aus der Kasse gebucht");
				_m.TestCloseCommand();
				return true;
			}
		}
		return false;
	}

}
