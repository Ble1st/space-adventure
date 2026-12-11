using System.Linq;
using SpaceSim.Core.Model;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 212 (Schiffshändler, docs/SCHIFFE.md „Schiffshändler“): neues Spiel (Händler), an der Handelsstation angedockt. Der Bereich
/// „Werft“ zeigt oben „Sofort lieferbar“ mit den fertigen Schiffen (Kiebitz, Nomade, Maultier, Wächter); ein echter Tipp auf „Kaufen“ beim Kiebitz bucht
/// Werftpreis + Händleraufschlag, das Schiff liegt im Hangar der Handelsstation und die Karte wechselt auf „Ausverkauft – …“.
/// </summary>
public partial class SelfTest
{
	StationId _sdStation;
	int _sdItem, _sdShips;
	float _sdCash, _sdPrice;

	bool SchiffshaendlerStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 40:
			{
				u.Rules.PlayerRaids = false; u.PendingEncounters.Clear();
				var ts = u.StationsById().First(s => s.TypeKey == "trade_station");
				_sdStation = ts.Id;
				_m.TestDockAt(ts.Id);
				u.Player.Treasury.Credits = 300_000f;
				var areas = Ui.Screens.DockAreas.Build(u, ts, _m.Session.Services, u.Ships[u.PlayerShip]);
				var area = areas.FirstOrDefault(a => a.Id == Ui.Screens.DockAreas.Shipyard);
				Check(area is not null && area.Available && area.Sub.Contains("sofort"), $"SH: Werft-Bereich nennt fertige Schiffe („{area?.Sub}“)");
				_m.TestOpenDockArea(Ui.Screens.DockAreas.Shipyard);
				return false;
			}
			case 60:
			{
				var item = ShipDealers.StockAt(u, _sdStation).FirstOrDefault(i => i.ModelKey == "pip");
				Check(item is not null, "SH: Handelsstation hat einen Kiebitz vorrätig");
				if (item is null) { Fail("SH: kein Vorrat"); return true; }
				_sdItem = item.Id;
				Check(hud.DockShipyard.TestStockStatus("pip") == "", $"SH: Kiebitz-Karte „vorrätig“ ({hud.DockShipyard.TestStockStatus("pip")})");
				foreach (var m in new[] { "nomad", "mule", "warden" })
					Check(hud.DockShipyard.TestStockStatus(m) is not null, $"SH: Karte für {m}");
				var b = hud.DockShipyard.TestBuyButton($"{ShipStockService.Prefix}{_sdItem}");
				Check(b is not null && b.State != Ui.Kit.KitButtonState.Disabled, $"SH: „Kaufen“ bereit ({b?.State})");
				if (b is null) { Fail("SH: keine Taste"); return true; }
				BmVisible(b);
				_sdCash = u.Player.Treasury.Credits;
				_sdShips = PlayerFleet.Owned(u).Count;
				_sdPrice = ShipDealers.PlayerPrice(u, u.Stations[_sdStation], item, u.PlayerActor);
				return false;
			}
			case 66: TapKit(hud.DockShipyard.TestBuyButton($"{ShipStockService.Prefix}{_sdItem}"), true, "Kaufen"); return false;
			case 68: TapKit(hud.DockShipyard.TestBuyButton($"{ShipStockService.Prefix}{_sdItem}"), false, "Kaufen"); return false;
			case 80:
			{
				var owned = PlayerFleet.Owned(u);
				var got = owned.OrderBy(s => s.Id.Value).Last();
				Check(owned.Count == _sdShips + 1 && got.ModelKey == "pip" && got.DockedAt == _sdStation, $"SH: echter Tipp kauft den Kiebitz, er liegt im Hangar ({hud.DockShipyard.TestMessage})");
				Check(System.MathF.Abs(_sdCash - u.Player.Treasury.Credits - _sdPrice) < 1f, $"SH: Preis mit Händleraufschlag gebucht ({_sdCash:0} → {u.Player.Treasury.Credits:0}, {_sdPrice:0})");
				Check(ShipDealers.FindItem(u, _sdItem) is null, "SH: Vorratsposten verschwunden");
				string st = hud.DockShipyard.TestStockStatus("pip") ?? "";
				Check(st.StartsWith("Ausverkauft"), $"SH: Kiebitz-Karte wechselt auf „Ausverkauft – …“ („{st}“)");
				return true;
			}
		}
		return false;
	}
}
