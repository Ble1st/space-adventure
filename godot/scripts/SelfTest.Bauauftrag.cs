using System.Linq;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 209 (Bauauftrag an der Werft, docs/SCHIFFE.md): neues Spiel (Händler), an der Werft angedockt, im Lager fehlt der Bausatz eines
/// kleinen Modells. Die Werft zeigt „In Auftrag geben“; ein echter Tipp gibt den Auftrag (Anzahlung gebucht, Auftragskarte „Teile n/m“). Der Bausatz
/// kommt per Debug ins Lager, die Zeit läuft (Montage S = 1 min), die Karte zeigt „abholbereit“, „Besitz“ zeigt die Auftragszeile, der Hangar zeigt den
/// Auftrag (laufend als Info, fertig mit Restzahlung); ein echter Tipp auf „Abholen“ im Hangar bucht die Restzahlung und das Schiff liegt dort.
/// </summary>
public partial class SelfTest
{
	StationId _boYard;
	string _boModel = "";
	GoodId _boKit;
	float _boCash;
	int _boOrder, _boShips;

	bool BauauftragStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 40:
			{
				u.Rules.PlayerRaids = false; u.PendingEncounters.Clear();
				var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
				_boYard = yard.Id;
				_m.TestDockAt(yard.Id);
				u.Player.Treasury.Credits = 300_000f;
				var model = ShipDealerService.Models(u, yard).First(m => u.ShipClasses[m.ClassKey].Size == SlotSize.S && ShipPurchase.SellsModel(u, yard, m) && ShipPurchase.Materials(u, m) is not null);
				_boModel = model.Key;
				var needs = ShipPurchase.Materials(u, model)!;
				foreach (var n in needs) { var e = yard.Stock(n.Good); e.Amount = n.Units + 3f; if (e.Price <= 0f) e.Price = u.Goods[n.Good].BasePrice; }
				_boKit = u.FindGood(ShipPurchase.KitKeyOf(u, u.ShipClasses[model.ClassKey]))!.Id;
				yard.Stock(_boKit).Amount = 0f;   // der Bausatz fehlt
				_m.TestOpenDockArea(Ui.Screens.DockAreas.Shipyard);
				return false;
			}
			case 60:
			{
				var b = hud.DockShipyard.TestBuyButton($"buy:{_boModel}");
				Check(b is not null && b.Text == "In Auftrag geben" && b.State != Ui.Kit.KitButtonState.Disabled, $"BO: Werft bietet „In Auftrag geben“ ({b?.Text}/{b?.State})");
				Check(b is null || b.Overflow().Length == 0, "BO: Text „In Auftrag geben“ passt");
				if (b is null) { Fail("BO: keine Taste"); return true; }
				BmVisible(b);
				_boCash = u.Player.Treasury.Credits;
				return false;
			}
			case 66: TapKit(hud.DockShipyard.TestBuyButton($"buy:{_boModel}"), true, "In Auftrag geben"); return false;
			case 68: TapKit(hud.DockShipyard.TestBuyButton($"buy:{_boModel}"), false, "In Auftrag geben"); return false;
			case 76:
			{
				var o = PlayerShipOrders.Of(u).LastOrDefault();
				Check(o is not null && o.ModelKey == _boModel && o.Yard == _boYard, $"BO: echter Tipp gibt den Auftrag ({hud.DockShipyard.TestMessage})");
				if (o is null) { Fail("BO: kein Auftrag"); return true; }
				_boOrder = o.Id;
				Check(System.MathF.Abs(_boCash - u.Player.Treasury.Credits - o.Escrow) < 1f && o.Escrow > 0f, $"BO: Anzahlung gebucht ({_boCash:0} → {u.Player.Treasury.Credits:0}, {o.Escrow:0})");
				Check(hud.DockShipyard.TestOrderStatus(o.Id).StartsWith("Teile "), $"BO: Auftragskarte zeigt Teile („{hud.DockShipyard.TestOrderStatus(o.Id)}“)");
				Check(hud.DockShipyard.TestOrderButton($"cancel:{o.Id}") is not null, "BO: Auftragskarte bietet „Stornieren“");
				_m.TestOpenDockArea(Ui.Screens.DockAreas.Hangar);
				return false;
			}
			case 84:
			{
				var o = PlayerShipOrders.Find(u, _boOrder)!;
				var hl = hud.DockHangar.TestOrderLines.FirstOrDefault() ?? "";
				Check(hl.StartsWith("Bauauftrag ") && hl.Contains("Teile "), $"BO: Hangar zeigt den laufenden Auftrag als Info („{hl}“)");
				// Debug: Bausatz ins Werftlager (reichlich, falls die KI-Flotte zugreift), Zeit laufen lassen (S: 240 Ticks Montage)
				u.Stations[_boYard].Stock(_boKit).Amount = 6f;
				_m.Session.RunTicks(20);
				Check(o.AssemblyStart >= 0, $"BO: alle Teile da → Montage beginnt ({PlayerShipOrders.Status(u, o)})");
				_m.Session.RunTicks(260);
				Check(o.ReadyTick >= 0, $"BO: nach 1 min Montage abholbereit ({PlayerShipOrders.Status(u, o)})");
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Assets);
				return false;
			}
			case 90:
			{
				var line = hud.CcAssets.TestOrderLines.FirstOrDefault() ?? "";
				Check(line.Contains("abholbereit"), $"BO: „Besitz“ zeigt den Auftrag („{line}“)");
				_m.TestOpenDockArea(Ui.Screens.DockAreas.Shipyard);
				return false;
			}
			case 100:
			{
				Check(hud.DockShipyard.TestOrderStatus(_boOrder).StartsWith("abholbereit"), $"BO: Karte „abholbereit“ ({hud.DockShipyard.TestOrderStatus(_boOrder)})");
				Check(hud.DockShipyard.TestOrderButton($"pickup:{_boOrder}") is { State: not Ui.Kit.KitButtonState.Disabled }, "BO: Werftkarte bietet „Abholen“");
				_m.TestOpenDockArea(Ui.Screens.DockAreas.Hangar);
				return false;
			}
			case 110:
			{
				var hl = hud.DockHangar.TestOrderLines.FirstOrDefault() ?? "";
				Check(hl.StartsWith("Abholbereit:") && hl.Contains("Restzahlung"), $"BO: Hangar zeigt den abholbereiten Auftrag mit Restzahlung („{hl}“)");
				var b = hud.DockHangar.TestPickupButton(_boOrder);
				Check(b is not null && b.State != Ui.Kit.KitButtonState.Disabled && b.Overflow().Length == 0, "BO: Hangar-„Abholen“ bereit, Text passt");
				_boCash = u.Player.Treasury.Credits;
				_boShips = PlayerFleet.Owned(u).Count;
				return false;
			}
			case 116: TapKit(hud.DockHangar.TestPickupButton(_boOrder), true, "Abholen (Hangar)"); return false;
			case 118: TapKit(hud.DockHangar.TestPickupButton(_boOrder), false, "Abholen (Hangar)"); return false;
			case 126:
			{
				var owned = PlayerFleet.Owned(u);
				var got = owned.OrderBy(s => s.Id.Value).Last();
				Check(owned.Count == _boShips + 1 && got.ModelKey == _boModel && got.DockedAt == _boYard, $"BO: echter Tipp im Hangar holt das Schiff ab, es liegt hier ({hud.DockHangar.TestOrderLines.Count} Auftragszeilen)");
				Check(hud.DockHangar.TestParkedRows >= 1, $"BO: Hangar listet das abgeholte Schiff ({hud.DockHangar.TestParkedRows})");
				Check(u.Player.Treasury.Credits < _boCash - 1f, $"BO: Restzahlung gebucht ({_boCash:0} → {u.Player.Treasury.Credits:0})");
				Check(PlayerShipOrders.Of(u).Count == 0, "BO: Auftrag erledigt");
				return true;
			}
		}
		return false;
	}
}
