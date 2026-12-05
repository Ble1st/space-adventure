using System;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 187 (Welle O): (1) Besitz → Stationen: echter Tipp auf „Ausbau“ einer eigenen Farm hebt ihre Ausbaustufe; (2) „Deine Fraktion“: zwei
/// echte Tipps auf „Denkmal errichten“ → „Wirklich?“ bauen den Prestigebau im eigenen Sektor (Einfluss steigt); (3) Comms → Diplomatie: der Montanbund
/// (freundlich, zwei Sektoren, deutlich schwächer) zeigt „Anschluss per Vertrag“ mit Vorschau, zwei Tipps schließen ihn an — seine Sektoren werden deine.
/// </summary>
public partial class SelfTest
{
	Vector2 _woAt;
	bool _woPressed;
	StationId _woFarm;
	SectorId _woSector;
	FactionId _woMontan;
	float _woInfl, _woMargin;

	/// <summary>k: 0..3 vorrollen, 4/5 drücken, 6 loslassen (wie FdTap, aber auf einem beliebigen Bildschirm).</summary>
	bool WoTap(Control screen, Func<Ui.Kit.KitButton, bool> pick, int k, string what)
	{
		Ui.Kit.KitButton? Find() => Buttons(screen).FirstOrDefault(b => b.IsVisibleInTree() && b.State != Ui.Kit.KitButtonState.Disabled && pick(b));
		if (k <= 3) { _woPressed = false; if (Find() is { } b0) HqVisible(b0); return false; }
		if (k is 4 or 5 && !_woPressed)
		{
			var b = Find();
			if (b is null || HqVisible(b) is not { } at)
			{
				if (k == 5) Fail($"WO: „{what}“ fehlt oder nicht sichtbar (Tasten {string.Join(",", Buttons(screen).Where(x => x.IsVisibleInTree()).Select(x => x.Text))})");
				return false;
			}
			_woAt = at; Tap(_woAt, true); _woPressed = true;
			return false;
		}
		if (k == 6 && _woPressed) Tap(_woAt, false);
		return false;
	}

	bool WelleOStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.AnnexTreaty && r.PrestigeCosts.Count == 3 && r.StationUpgradeCosts.Count == 3 && r.BanditPunitiveExpedition && r.TraderFundGrants, "WO: Welle-O-Regeln an");
				u.Player.Treasury.Credits = 50_000_000f;
				_woMargin = u.Rules.OwnerSwitchMargin;
				u.Rules.OwnerSwitchMargin = 100f;   // Sektorkontrolle kippt zwischen den Tipps nicht
				var me = u.PlayerFaction!.Value;
				// eigene Farm (Ausbau) und eigener Sektor mit Behörde (Prestige)
				var farm = u.StationsById().First(s => s.TypeKey == "farm" && !s.IsBuildSite);
				farm.Owner = u.PlayerActor;
				_woFarm = farm.Id;
				var hqType = u.StationTypes.Values.First(t => t.Government == GovernmentKind.SectorHq);
				var sec = u.Sectors.Values.Where(s => s.Owner.Value == 0 && !Bandits.HoldsSector(u, s)).OrderBy(s => s.Id.Value).First();
				var spot = Outposts.FreeSpot(u, sec, new SpaceSim.Core.Model.Vec2(0f, 0f), hqType.Radius, hqType.Radius + 25f, 300f * Mathf.Max(1f, sec.Scale))!.Value;
				var hq = SpaceSim.Core.Content.StationFactory.Create(u, u.NewStationId(), hqType, SpaceSim.Core.Content.StationFactory.BuiltName(u, hqType, sec.Id), sec.Id, spot, u.PlayerActor);
				u.AddStation(hq);
				sec.Owner = me;
				SectorControl.Update(u, sec);
				_woSector = sec.Id;
				Check(sec.Owner == me && Prestige.Issue(u, sec.Id) is null, $"WO: eigener Sektor mit Behörde ({Prestige.Issue(u, sec.Id)})");
				_woInfl = SectorControl.Compute(u, sec).Total;
				// Montanbund: freundlich, zwei Sektoren, der Spieler deutlich stärker (Bollwerke)
				_woMontan = u.NpcFactionIds().First(x => !Bandits.IsEstablished(u, x) && u.Sectors.Values.Count(s => s.Owner == x) is >= 1 and <= 2);
				Relations.Set(u, (ActorId)_woMontan, u.PlayerActor, 0.7f);
				Relations.Set(u, u.PlayerActor, (ActorId)_woMontan, 0.7f);
				u.Actors[_woMontan].Treasury.Credits = 1000f;
				var yard = u.StationsById().First(s => !s.IsBuildSite);
				var m = u.ShipModels["bastion"];
				for (int i = 0; i < 40 && (i < 8 || TreatyAnnex.Issue(u, _woMontan) is { } why && why.Contains("stark genug")); i++)   // Welle P: Gebiet und Stationen zählen zur Stärke
				{
					var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
					u.AddShip(s);
					s.Command = new HoldCommand();
				}
				Check(TreatyAnnex.Issue(u, _woMontan) is null, $"WO: Vertrag möglich ({TreatyAnnex.Issue(u, _woMontan)})");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			// (1) Besitz → Stationen → „Ausbau“
			case 8: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets); hud.Screens.Current?.Refresh(); return false;
			case >= 10 and <= 16: return WoTap(hud.CcAssets, b => b.Text == "Stationen", f - 10, "Stationen");
			case 20: hud.Screens.Current?.Refresh(); return false;
			case >= 22 and <= 28: return WoTap(hud.CcAssets, b => b.Text == "Ausbau", f - 22, "Ausbau");
			case 34:
			{
				Check(StationUpgrades.LevelOf(u, _woFarm) == 1, $"WO: Tipp auf „Ausbau“ hebt die Farm auf Stufe 1 ({StationUpgrades.LevelOf(u, _woFarm)}; Tasten {string.Join(",", hud.CcAssets.TestUpgradeKeys)})");
				Check(StationUpgrades.Factor(u, u.Stations[_woFarm]) > 1f, "WO: Produktionsfaktor über 1");
				_m.TestCloseCommand();
				return false;
			}
			// (2) Deine Fraktion → „Denkmal errichten“ (zwei Tipps)
			case 36: _m.TestOpenCcArea(Ui.Screens.CommandAreas.MyFaction); hud.Screens.Current?.Refresh(); return false;
			case 38:
			{
				Check(hud.CcMyFaction.TestPrestigeKeys.Contains($"prestige:{_woSector.Value}"), $"WO: Prestige-Taste des eigenen Sektors ({string.Join(",", hud.CcMyFaction.TestPrestigeKeys)})");
				Check(hud.CcMyFaction.TestResearchKeys.Count > 0, "WO: Forschung für Geld angeboten");
				return false;
			}
			case >= 40 and <= 46: return WoTap(hud.CcMyFaction, b => b.Text.StartsWith("Denkmal errichten", StringComparison.Ordinal), f - 40, "Denkmal errichten");
			case >= 50 and <= 56: return WoTap(hud.CcMyFaction, b => b.Text.StartsWith("Wirklich", StringComparison.Ordinal), f - 50, "Wirklich? (Denkmal)");
			case 62:
			{
				var sec = u.Sectors[_woSector];
				Check(Prestige.LevelOf(u, _woSector) == 1, $"WO: zwei Tipps errichten das Denkmal ({Prestige.LevelOf(u, _woSector)}; {hud.CcMyFaction.TestPolicyMessage})");
				Check(SectorControl.Compute(u, sec).Total > _woInfl, "WO: Einfluss im Sektor steigt");
				_m.TestCloseCommand();
				return false;
			}
			// (3) Comms → Diplomatie → Montanbund → „Anschluss per Vertrag“
			case 64: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 66: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 68: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 70: hud.CcComms.TestSelectFaction(_woMontan); hud.Screens.Current?.Refresh(); return false;
			case 72:
			{
				Check(hud.CcComms.TestTreatyKey == $"treaty:{_woMontan.Value}", $"WO: Taste „Anschluss per Vertrag“ ({hud.CcComms.TestTreatyKey})");
				Check(Labels(hud.CcComms).Any(l => l.IsVisibleInTree() && l.Text.Contains("Ablöse") && l.Text.Contains("werden deine")), "WO: Vorschau nennt Ablöse und Sektoren");
				return false;
			}
			case >= 74 and <= 80: return WoTap(hud.CcComms, b => b.Text.StartsWith("Anschluss per Vertrag", StringComparison.Ordinal), f - 74, "Anschluss per Vertrag");
			case >= 84 and <= 90: return WoTap(hud.CcComms, b => b.Text.StartsWith("Wirklich", StringComparison.Ordinal), f - 84, "Wirklich? (Vertrag)");
			case 96:
			{
				var me = u.PlayerFaction!.Value;
				Check(!u.IsNpcFaction(_woMontan), $"WO: zwei Tipps schließen den Vertrag ({hud.CcComms.TestMessage})");
				Check(u.Sectors.Values.Count(s => s.Owner == me) >= 3, $"WO: Montan-Sektoren gehören jetzt dir ({u.Sectors.Values.Count(s => s.Owner == me)})");
				u.Rules.OwnerSwitchMargin = _woMargin;
				_m.TestCloseCommand();
				u.Player.Treasury.Credits = 5_000_000f;
				return true;
			}
		}
		return false;
	}
}
