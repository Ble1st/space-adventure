using System;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 189 (Welle Q): (1) Besitz → Stationen: die eigene Farm zeigt die Ausbauzeile mit Kosten und geschätztem Mehrertrag (Cr/h,
/// Amortisation); ein echter Tipp auf „Ausbau“ bucht genau die neuen, niedrigeren Kosten; (2) Comms → Diplomatie: ein Vertrag (zwei Tipps), der deinen
/// Sektoranteil über die Koalitionsschwelle hebt, löst keine sofortige Koalition aus — die Meldung nennt die Schonfrist und den Behördenstand, „Deine Fraktion“
/// zeigt die Schonfrist in der Koalitionszeile.
/// </summary>
public partial class SelfTest
{
	StationId _wqFarm;
	FactionId _wqMontan;
	float _wqMargin, _wqWallet, _wqCost;

	bool WelleQStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.TraderGrantFirms && r.BanditPunitiveStations && r.StationUpgradeCostsQ.Count == 3 && r.TreatyCoalitionGraceTicks > 0 && r.TreatyMaxSectorsQ == 5, "WQ: Welle-Q-Regeln an");
				u.Player.Treasury.Credits = 80_000_000f;
				_wqMargin = r.OwnerSwitchMargin;
				r.OwnerSwitchMargin = 100f;   // Sektorkontrolle kippt zwischen den Tipps nicht
				var me = u.PlayerFaction!.Value;
				// eigene Farm (Ausbau), läuft voll
				var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
				farm.Owner = u.PlayerActor;
				farm.Activity = 1f;
				_wqFarm = farm.Id;
				// Montanbund: zwei Sektoren, Beziehung an der Spendengrenze; der Spieler hält Nebelmark und einen Union-Sektor (Anteil unter der Schwelle)
				_wqMontan = u.NpcFactionIds().First(x => !Bandits.IsEstablished(u, x) && u.Sectors.Values.Count(s => s.Owner == x) == 2);
				var free = u.Sectors.Values.Where(s => s.Owner.Value == 0 && !Bandits.HoldsSector(u, s)).OrderBy(s => s.Id.Value).First();
				free.Owner = me;
				var union = u.NpcFactionIds().First(x => !Bandits.IsEstablished(u, x) && u.Sectors.Values.Count(s => s.Owner == x) >= 4);
				var us = u.Sectors.Values.Where(s => s.Owner == union).OrderBy(s => s.Id.Value).First();
				us.Owner = me;
				// eine eigene Sektorbehörde dort, sonst holt die Union ihn zurück (Welle N: Rückwechsel, wenn der Spieler dort keinen Einfluss hat)
				var hqType = u.StationTypes.Values.First(t => t.Government == GovernmentKind.SectorHq);
				var spot = Outposts.FreeSpot(u, us, new SpaceSim.Core.Model.Vec2(0f, 0f), hqType.Radius, hqType.Radius + 25f, 300f * Mathf.Max(1f, us.Scale))!.Value;
				u.AddStation(SpaceSim.Core.Content.StationFactory.Create(u, u.NewStationId(), hqType, SpaceSim.Core.Content.StationFactory.BuiltName(u, hqType, us.Id), us.Id, spot, u.PlayerActor));
				float cap = r.DonationMaxRelation;
				Relations.Set(u, (ActorId)_wqMontan, u.PlayerActor, cap);
				Relations.Set(u, u.PlayerActor, (ActorId)_wqMontan, cap);
				u.Actors[_wqMontan].Treasury.Credits = 1000f;
				var yard = u.StationsById().First(s => !s.IsBuildSite);
				var m = u.ShipModels["bastion"];
				// bis der Vertrag möglich ist, dann acht Bollwerke Vorsprung (die Stärke beider Seiten schwankt mit den Ticks bis zum Tipp)
				for (int i = 0, extra = 8; i < 80 && extra > 0; i++)
				{
					if (TreatyAnnex.Issue(u, _wqMontan) is not { } why || !why.Contains("stark genug")) extra--;
					var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
					u.AddShip(s);
					s.Command = new HoldCommand();
				}
				Check(TreatyAnnex.Issue(u, _wqMontan) is null, $"WQ: Vertrag möglich ({TreatyAnnex.Issue(u, _wqMontan)})");
				var (_, _, share) = CoalitionRules.Share(u);
				Check(share < r.CoalitionFormShare && CoalitionRules.Current(u) is null, $"WQ: vor dem Vertrag keine Koalition (Anteil {share:P0})");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			// (1) Besitz → Stationen → Ausbauzeile und „Ausbau“
			case 8: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets); hud.Screens.Current?.Refresh(); return false;
			case >= 10 and <= 16: return WoTap(hud.CcAssets, b => b.Text == "Stationen", f - 10, "Stationen");
			case 20:
			{
				hud.Screens.Current?.Refresh();
				var farm = u.Stations[_wqFarm];
				farm.Activity = 1f;
				_wqWallet = u.PlayerWallet.Credits;
				_wqCost = StationUpgrades.Cost(u, farm);
				return false;
			}
			case 21:
			{
				var line = hud.CcAssets.TestUpgradeLines.FirstOrDefault(l => l.StartsWith("Ausbau 1:", StringComparison.Ordinal));
				Check(line is not null && line.Contains($"{_wqCost:0} Cr") && line.Contains("Cr/h") && line.Contains("amortisiert"), $"WQ: Ausbauzeile mit Kosten und Mehrertrag ({line})");
				Check(Labels(hud.CcAssets).Any(l => l.IsVisibleInTree() && l.Text == line), "WQ: Ausbauzeile gezeichnet");
				float build = u.StationTypes[u.Stations[_wqFarm].TypeKey].BuildCost;
				Check(Mathf.IsEqualApprox(_wqCost, Mathf.Ceil(build * u.Rules.StationUpgradeCostsQ[0])), $"WQ: Stufe 1 kostet {_wqCost:0} Cr (Baukosten × {u.Rules.StationUpgradeCostsQ[0]})");
				return false;
			}
			case >= 22 and <= 28: return WoTap(hud.CcAssets, b => b.Text == "Ausbau" && hud.CcAssets.TestUpgradeKeys.Contains($"stationup:{_wqFarm.Value}"), f - 22, "Ausbau");
			case 34:
			{
				Check(StationUpgrades.LevelOf(u, _wqFarm) == 1, $"WQ: Tipp auf „Ausbau“ hebt die Farm auf Stufe 1 ({hud.CcAssets.TestMessage})");
				float paid = _wqWallet - u.PlayerWallet.Credits;   // dazwischen laufen Ticks (Unterhalt) — gebucht mindestens die Ausbaukosten, kaum mehr
				Check(paid >= _wqCost - 1f && paid < _wqCost + 100f, $"WQ: gebucht {paid:0} Cr ≈ {_wqCost:0} Cr");
				_m.TestCloseCommand();
				return false;
			}
			// (2) Comms → Diplomatie → Montanbund → „Anschluss per Vertrag“
			case 36: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 38: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 40: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 42: hud.CcComms.TestSelectFaction(_wqMontan); hud.Screens.Current?.Refresh(); return false;
			case 44:
			{
				if (Buttons(hud.CcComms).FirstOrDefault(b => b.Text.StartsWith("Anschluss per Vertrag", StringComparison.Ordinal)) is { } tb) HqVisible(tb);   // vorrollen
				string pv = string.Join(" ", Labels(hud.CcComms).Where(l => l.IsVisibleInTree()).Select(l => l.Text));
				Check(hud.CcComms.TestTreatyKey == $"treaty:{_wqMontan.Value}", $"WQ: Taste „Anschluss per Vertrag“ ({hud.CcComms.TestTreatyKey})");
				Check(pv.Contains("Schonfrist"), $"WQ: Vorschau nennt die Schonfrist (gezeichnet: {pv[Math.Max(0, pv.IndexOf("Ablöse", StringComparison.Ordinal))..]})");
				return false;
			}
			case >= 46 and <= 52: return WoTap(hud.CcComms, b => b.Text.StartsWith("Anschluss per Vertrag", StringComparison.Ordinal), f - 46, "Anschluss per Vertrag");
			case >= 56 and <= 62: return WoTap(hud.CcComms, b => b.Text.StartsWith("Wirklich", StringComparison.Ordinal), f - 56, "Wirklich? (Vertrag)");
			case 68:
			{
				Check(!u.IsNpcFaction(_wqMontan), $"WQ: zwei Tipps schließen den Vertrag ({hud.CcComms.TestMessage})");
				var (_, _, share) = CoalitionRules.Share(u);
				Check(share >= u.Rules.CoalitionFormShare, $"WQ: Anteil jetzt über der Schwelle ({share:P0})");
				CoalitionRules.Step(u);
				Check(CoalitionRules.Current(u) is null, "WQ: keine sofortige Koalition nach dem Vertrag");
				string msg = hud.CcComms.TestMessage;
				Check(msg.Contains("Schonfrist") && (msg.Contains("Behörde")), $"WQ: Meldung nennt Schonfrist und Behördenstand ({msg})");
				_m.TestCloseCommand();
				return false;
			}
			// (3) Deine Fraktion: Schonfrist in der Koalitionszeile
			case 70: _m.TestOpenCcArea(Ui.Screens.CommandAreas.MyFaction); hud.Screens.Current?.Refresh(); return false;
			case 74:
			{
				string line = hud.CcMyFaction.TestCoalitionLine;
				Check(line.Contains("Schonfrist"), $"WQ: Koalitionszeile nennt die Schonfrist ({line})");
				u.Rules.OwnerSwitchMargin = _wqMargin;
				_m.TestCloseCommand();
				u.Player.Treasury.Credits = 5_000_000f;
				return true;
			}
		}
		return false;
	}
}
