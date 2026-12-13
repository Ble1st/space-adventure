using System;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 190 (Welle R): (1) Besitz → Stationen: eine eigene Farm, die pausiert (Lager voll), zeigt in der Ausbauzeile „Absatz begrenzt“ statt
/// einer versprochenen Mehrertrags-Stundenzahl und die Wartungsersparnis; ein echter Tipp auf „Ausbau“ hebt sie auf Stufe 1 und senkt ihre Instandhaltung;
/// (2) Flug: eine Station gehört einer Firma (Mitglied der Banditen) — die Zielkarte nennt Besitzer und „Verbrechen“, die Taste „Station angreifen“ zeigt
/// „Verbr.“; zwei echte Tipps schalten den Angriff scharf, die Meldung nennt Besitzer und Fahndung. Eine Bandenstation zeigt „straflos“.
/// </summary>
public partial class SelfTest
{
	StationId _wrFarm, _wrFirmSt, _wrBandSt;
	float _wrCost, _wrWallet;
	Vector2 _wrAt;

	bool WelleRStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.StationUpgradeHonest && r.StationUpgradeMaintenanceCut > 0f && r.CoalitionSparesFriends && r.BanditNoTaxWithoutSeat && r.TraderFundMineFloorShare > 0f, "WR: Welle-R-Regeln an");
				u.Player.Treasury.Credits = 80_000_000f;
				var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
				farm.Owner = u.PlayerActor;
				farm.Activity = 0.6f; farm.Starved = 0f;   // pausiert 40 % der Takte (Lager voll)
				_wrFarm = farm.Id;
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			// (1) Besitz → Stationen → ehrliche Ausbauzeile und „Ausbau“
			case 8: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets); hud.Screens.Current?.Refresh(); return false;
			case >= 10 and <= 16: return WoTap(hud.CcAssets, b => b.Text == "Stationen", f - 10, "Stationen");
			case 18:
			{
				var farm = u.Stations[_wrFarm];
				farm.Activity = 0.6f; farm.Starved = 0f;
				hud.Screens.Current?.Refresh();
				return false;
			}
			case 20:
			{
				var farm = u.Stations[_wrFarm];
				farm.Activity = 0.6f; farm.Starved = 0f;   // pausiert 40 % der Takte (Lager voll)
				_wrCost = StationUpgrades.Cost(u, farm);
				_wrWallet = u.PlayerWallet.Credits;
				hud.Screens.Current?.Refresh();
				return false;
			}
			case 21:
			{
				var line = hud.CcAssets.TestUpgradeLines.FirstOrDefault(l => l.StartsWith("Ausbau 1:", StringComparison.Ordinal) || l.StartsWith("Stufe 1:", StringComparison.Ordinal));
				Check(line is not null && line.Contains("Absatz begrenzt") && line.Contains("Wartung"), $"WR: Ausbauzeile ehrlich ({line})");
				Check(line is not null && !line.Contains("Absatz ≈"), "WR: kein versprochener Mehrabsatz bei pausierender Station");
				Check(Labels(hud.CcAssets).Any(l => l.IsVisibleInTree() && l.Text == line), "WR: Ausbauzeile gezeichnet");
				return false;
			}
			case >= 22 and <= 28: return WoTap(hud.CcAssets, b => b.Text == "Ausbau" && hud.CcAssets.TestUpgradeKeys.Contains($"stationup:{_wrFarm.Value}"), f - 22, "Ausbau");
			case 34:
			{
				var farm = u.Stations[_wrFarm];
				Check(StationUpgrades.LevelOf(u, _wrFarm) == 1, $"WR: Tipp auf „Ausbau“ hebt die Farm auf Stufe 1 ({hud.CcAssets.TestMessage})");
				Check(Mathf.IsEqualApprox(StationUpgradeR.MaintenanceFactor(u, farm), 1f - u.Rules.StationUpgradeMaintenanceCut), $"WR: Instandhaltung ×{StationUpgradeR.MaintenanceFactor(u, farm):0.##}");
				Check(hud.CcAssets.TestMessage.Contains("Instandhaltung"), $"WR: Meldung nennt die Instandhaltung ({hud.CcAssets.TestMessage})");
				float paid = _wrWallet - u.PlayerWallet.Credits;
				Check(paid >= _wrCost - 1f && paid < _wrCost + 100f, $"WR: gebucht {paid:0} Cr ≈ {_wrCost:0} Cr");
				_m.TestCloseCommand();
				return false;
			}
			// (2) Stationsangriff: Besitzer und Verbrechen auf der Zielkarte
			case 40:
			{
				var me = u.Ships[u.PlayerShip];
				var st = u.StationsById().Where(s => s.Sector == u.PlayerSector && !s.IsBuildSite && s.Owner != u.PlayerActor
						&& u.StationTypes[s.TypeKey].Government == GovernmentKind.None && !u.StationTypes[s.TypeKey].Hideout)
					.OrderBy(s => SpaceSim.Core.Model.Vec2.Distance(s.Position, me.Position)).First();
				var bf = u.NpcFactionIds().First(x => Bandits.IsEstablished(u, x));
				var trader = u.ShipsById().First(s => s.IsEconomyAi && s.Role == ShipRole.Trader && s.Owner == u.FreeActor);
				u.Rules.LawfulTargets = false;   // diese Stufe prüft das Urteil „Firma der Bande = Verbrechen“ der Welle R (gesetzlose Ziele: eigene Stufe 224)
				var firm = ActorRules.Promote(u, trader);
				u.Actors[firm].Membership = bf;
				StationOwnership.Transfer(u, st, firm, "selftest");
				_wrFirmSt = st.Id;
				Check(AttackVerdict.Crime(u, st), "WR: Angriff auf die Firmenstation ist ein Verbrechen");
				_m.TestSelectStation(st.Id);
				_m.SyncHudForTest();
				return false;
			}
			case 44:
			{
				_m.SyncHudForTest();
				string v = hud.Flight.TestStationVerdict;
				Check(hud.Flight.TestStationAttackVisible, "WR: „Station angreifen“ sichtbar");
				Check(v.Contains("Firma") && v.Contains("Verbrechen"), $"WR: Zielkarte nennt Besitzer und Verbrechen ({v})");
				Check(hud.Flight.TestStationAttackSub == "Verbr.", $"WR: Taste zeigt „Verbr.“ ({hud.Flight.TestStationAttackSub})");
				Check(hud.Flight.TestTargetLinesComplete, $"WR: Zielkarte ohne Abschneiden ({hud.Flight.TestTargetLineOverflow})");
				_wrAt = hud.Flight.TestStationAttackRect.GetCenter();
				Tap(_wrAt, true);
				return false;
			}
			case 45: Tap(_wrAt, false); return false;
			case 46:   // Kampf „Feuer sofort“: ein Tipp genügt
			{
				string t = hud.TestToastText;   // gleich nach dem Tipp (der erste Treffer meldet danach den Stationsalarm)
				Check(t.Contains("Besitzer") && t.Contains("Verbrechen"), $"WR: Meldung nennt Besitzer und Verbrechen ({t})");
				return false;
			}
			case 80:
			{
				Check(_m.TestFight.AtStation, "WR: Angriff scharf (ein Tipp)");
				_m.TestFight.ClearTarget();
				_m.TestFight.AutoFire = false;
				// eine Bandenstation (Strafexpedition): straflos
				var band = u.StationsById().First(s => !s.IsBuildSite && Bandits.IsEstablished(u, s.Owner) && !u.StationTypes[s.TypeKey].Hideout);
				_wrBandSt = band.Id;
				Check(AttackVerdict.Of(u, band) == AttackVerdict.Kind.Punitive, $"WR: Bandenstation straflos ({AttackVerdict.Of(u, band)})");
				Check(AttackVerdict.Lines(u, band)[0].Contains("straflos") && AttackVerdict.Lines(u, band)[0].Contains("Banditen"), $"WR: Zeile Bande ({AttackVerdict.Lines(u, band)[0]})");
				return true;
			}
		}
		return false;
	}
}
