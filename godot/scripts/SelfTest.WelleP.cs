using System;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 188 (Welle P): (1) Besitz → Stationen: echter Tipp auf „Ausbau“ einer eigenen Farm hebt Produktion und Hülle; (2) Comms →
/// Diplomatie: der Montanbund mit DREI Sektoren (Beziehung genau an der Spendengrenze 0,45) zeigt „Anschluss per Vertrag“ mit der teureren Vorschau
/// („für 3 Sektoren“), zwei Tipps schließen ihn an — alle drei Sektoren werden deine, ihre Behörden bleiben; (3) „Deine Fraktion“: ruht eine Behörde, nennt
/// die Prestige-Karte den Sektor „ohne Behörde – Prestige erst nach Gründung“.
/// </summary>
public partial class SelfTest
{
	StationId _wpFarm, _wpHq;
	SectorId _wpThird;
	FactionId _wpMontan;
	float _wpMargin, _wpTarget, _wpHull;

	bool WellePStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.TreatyAtDonationCap && r.TreatyMaxSectorsP >= 3 && r.AnnexKeepsAuthorities && r.StationUpgradeHullShare > 0f && r.PlayerEconomyInfluenceGraded, "WP: Welle-P-Regeln an");
				u.Player.Treasury.Credits = 80_000_000f;
				_wpMargin = r.OwnerSwitchMargin;
				r.OwnerSwitchMargin = 100f;   // Sektorkontrolle kippt zwischen den Tipps nicht
				// eigene Farm (Ausbau)
				var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
				farm.Owner = u.PlayerActor;
				_wpFarm = farm.Id;
				var outGood = farm.Production[0].Outputs.Keys.First();
				_wpTarget = farm.Stock(outGood).Target;
				_wpHull = SpaceSim.Core.Combat.StationCombat.MaxHull(u, farm);
				// Montanbund: zwei Sektoren + ein dritter (Sektor-HQ im herrenlosen Sektor), Beziehung an der Spendengrenze, Spieler deutlich stärker
				_wpMontan = u.NpcFactionIds().First(x => !Bandits.IsEstablished(u, x) && u.Sectors.Values.Count(s => s.Owner == x) == 2);
				var hqType = u.StationTypes.Values.First(t => t.Government == GovernmentKind.SectorHq);
				var third = u.Sectors.Values.Where(s => s.Owner.Value == 0 && !Bandits.HoldsSector(u, s)).OrderBy(s => s.Id.Value).First();
				var spot = Outposts.FreeSpot(u, third, new SpaceSim.Core.Model.Vec2(0f, 0f), hqType.Radius, hqType.Radius + 25f, 300f * Mathf.Max(1f, third.Scale))!.Value;
				var hq = SpaceSim.Core.Content.StationFactory.Create(u, u.NewStationId(), hqType, SpaceSim.Core.Content.StationFactory.BuiltName(u, hqType, third.Id), third.Id, spot, (ActorId)_wpMontan);
				u.AddStation(hq);
				third.Owner = _wpMontan;
				SectorControl.Update(u, third);
				_wpThird = third.Id; _wpHq = hq.Id;
				float cap = r.DonationMaxRelation;
				Relations.Set(u, (ActorId)_wpMontan, u.PlayerActor, cap);
				Relations.Set(u, u.PlayerActor, (ActorId)_wpMontan, cap);
				u.Actors[_wpMontan].Treasury.Credits = 1000f;
				var yard = u.StationsById().First(s => !s.IsBuildSite);
				var m = u.ShipModels["bastion"];
				for (int i = 0; i < 40 && TreatyAnnex.Issue(u, _wpMontan) is { } why && why.Contains("stark genug"); i++)
				{
					var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
					u.AddShip(s);
					s.Command = new HoldCommand();
				}
				Check(TreatyAnnex.SectorsOf(u, _wpMontan) == 3, $"WP: Montanbund hält drei Sektoren ({TreatyAnnex.SectorsOf(u, _wpMontan)})");
				Check(TreatyAnnex.Issue(u, _wpMontan) is null, $"WP: Vertrag mit drei Sektoren an der Spendengrenze möglich ({TreatyAnnex.Issue(u, _wpMontan)})");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			// (1) Besitz → Stationen → „Ausbau“
			case 8: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets); hud.Screens.Current?.Refresh(); return false;
			case >= 10 and <= 16: return WoTap(hud.CcAssets, b => b.Text == "Stationen", f - 10, "Stationen");
			case 20: hud.Screens.Current?.Refresh(); return false;
			case >= 22 and <= 28: return WoTap(hud.CcAssets, b => b.Text == "Ausbau" && hud.CcAssets.TestUpgradeKeys.Contains($"stationup:{_wpFarm.Value}"), f - 22, "Ausbau");
			case 34:
			{
				var farm = u.Stations[_wpFarm];
				var outGood = farm.Production[0].Outputs.Keys.First();
				Check(StationUpgrades.LevelOf(u, _wpFarm) == 1, $"WP: Tipp auf „Ausbau“ hebt die Farm auf Stufe 1 ({StationUpgrades.LevelOf(u, _wpFarm)})");
				Check(Mathf.IsEqualApprox(StationUpgrades.Factor(u, farm), 1f + u.Rules.StationUpgradeProductionP), $"WP: Produktion ×{StationUpgrades.Factor(u, farm):0.##}");
				Check(Mathf.IsEqualApprox(farm.Stock(outGood).Target, _wpTarget), $"WP: Lagerziel bleibt ({_wpTarget:0} → {farm.Stock(outGood).Target:0})");
				Check(SpaceSim.Core.Combat.StationCombat.MaxHull(u, farm) > _wpHull * 1.4f, "WP: Hülle steigt");
				_m.TestCloseCommand();
				return false;
			}
			// (2) Comms → Diplomatie → Montanbund (drei Sektoren) → „Anschluss per Vertrag“
			case 36: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 38: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 40: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 42: hud.CcComms.TestSelectFaction(_wpMontan); hud.Screens.Current?.Refresh(); return false;
			case 44:
			{
				Check(hud.CcComms.TestTreatyKey == $"treaty:{_wpMontan.Value}", $"WP: Taste „Anschluss per Vertrag“ ({hud.CcComms.TestTreatyKey})");
				string pv = string.Join(" ", Labels(hud.CcComms).Where(l => l.IsVisibleInTree()).Select(l => l.Text));
				Check(pv.Contains("für 3 Sektoren") && pv.Contains("werden deine"), $"WP: Vorschau nennt den Aufschlag für drei Sektoren ({TreatyAnnex.Preview(u, _wpMontan)})");
				return false;
			}
			case >= 46 and <= 52: return WoTap(hud.CcComms, b => b.Text.StartsWith("Anschluss per Vertrag", StringComparison.Ordinal), f - 46, "Anschluss per Vertrag");
			case >= 56 and <= 62: return WoTap(hud.CcComms, b => b.Text.StartsWith("Wirklich", StringComparison.Ordinal), f - 56, "Wirklich? (Vertrag)");
			case 68:
			{
				var me = u.PlayerFaction!.Value;
				Check(!u.IsNpcFaction(_wpMontan), $"WP: zwei Tipps schließen den Vertrag ({hud.CcComms.TestMessage})");
				Check(u.Sectors[_wpThird].Owner == me, "WP: der dritte Sektor gehört jetzt dir");
				Check(u.Stations.TryGetValue(_wpHq, out var hq) && hq.Owner == u.PlayerActor, "WP: seine Behörde im dritten Sektor bleibt (gehört dir)");
				// die Behörde ruht → der Sektor ist ohne Behörde
				u.Stations[_wpHq].Dormant = true;
				Check(AnnexAuthority.Missing(u).Any(s => s.Id == _wpThird), "WP: Sektor ohne Behörde erkannt");
				_m.TestCloseCommand();
				return false;
			}
			// (3) Deine Fraktion: Hinweis „ohne Behörde“
			case 70: _m.TestOpenCcArea(Ui.Screens.CommandAreas.MyFaction); hud.Screens.Current?.Refresh(); return false;
			case 74:
			{
				string name = u.Sectors[_wpThird].Name;
				string hint = hud.CcMyFaction.TestAuthorityHint;
				Check(hint.Contains(name) && hint.Contains("Prestige erst nach Gründung"), $"WP: Hinweis nennt den Sektor ohne Behörde ({hint})");
				Check(Labels(hud.CcMyFaction).Any(l => l.Text == hint), "WP: Hinweiszeile gezeichnet");
				u.Stations[_wpHq].Dormant = false;
				u.Rules.OwnerSwitchMargin = _wpMargin;
				_m.TestCloseCommand();
				u.Player.Treasury.Credits = 5_000_000f;
				return true;
			}
		}
		return false;
	}
}
