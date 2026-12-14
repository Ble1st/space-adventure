using System.Linq;
using Godot;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 330 (Baustelle ohne Liegeplatz, docs/STATIONEN.md): neben einer eigenen Baustelle bietet die Kontexttaste „Material übergeben“ statt „Andocken“;
/// die Taste übergibt die Fracht der Stückliste (Kasse steigt, Treuhand sinkt, Lager der Baustelle wächst), der Materialstrom (Strahl und Kisten) läuft und endet; der
/// Spieler dockt dort nicht an; nirgends liegt ein Schiff an einer Baustelle angedockt.
/// </summary>
public partial class SelfTest
{
	StationId _bdSite;
	GoodId _bdGood;
	float _bdWallet, _bdEscrow, _bdStock;
	int _bdSerial;

	bool BaustellenAndockenStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 8:
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.PlayerRaids = false; u.Rules.UniverseEventChance = 0f;
				return false;
			case 20:
			{
				Check(u.Rules.SiteNoDock, "BA: Schalter siteNoDock in der Standardwelt an");
				var me = u.Ships[u.PlayerShip];
				var sec = u.Sectors[u.PlayerSector];
				var spot = SpaceSim.Core.Simulation.StationLifecycleSystem.FindFreeSpot(u, sec);
				Check(spot is not null, "BA: freier Bauplatz im Sektor");
				var site = ConstructionRules.StartSite(u, u.StationTypes["solar_plant"], sec.Id, spot!.Value, u.PlayerActor, 20000f, null, null, u.PlayerActor, reuseAbandoned: false);
				_bdSite = site.Id;
				_bdGood = site.Site!.Required.Keys.OrderBy(g => g.Value).First();
				me.CargoCapacity = System.Math.Max(me.CargoCapacity, 200);
				me.Cargo.Clear();
				me.Cargo[_bdGood] = 10f;
				_m.TestTeleportNear(site.Id);
				_m.TestSelectStation(site.Id);
				return false;
			}
			case 30:
			{
				var site = u.Stations[_bdSite];
				var me = u.Ships[u.PlayerShip];
				Check(hud.Flight.TestContextLabel.StartsWith("Material übergeben"), $"BA: Kontexttaste bietet „Material übergeben“ ({hud.Flight.TestContextLabel})");
				Check(hud.Flight.TestContextOverflow.Length == 0, "BA: Text der Kontexttaste passt");
				Check(SpaceSim.Core.Simulation.Docking.Issue(u, site, me) is { } why && why.Contains("Baustelle"), "BA: Docking.Issue verweigert das Andocken an der Baustelle");
				_m.TestDockNearest();
				Check(!_m.TestDocked, "BA: Andocken an der Baustelle geschieht nicht");
				_bdWallet = u.WalletOf(me).Credits; _bdEscrow = site.Credits; _bdStock = site.Market[_bdGood].Amount;
				Tap(hud.Flight.TestContextRect.GetCenter(), true);
				return false;
			}
			case 33: Tap(hud.Flight.TestContextRect.GetCenter(), false); return false;
			case 40:
			{
				var site = u.Stations[_bdSite];
				var me = u.Ships[u.PlayerShip];
				Check(u.WalletOf(me).Credits > _bdWallet, "BA: Kasse stieg durch die Übergabe");
				Check(site.Credits < _bdEscrow, "BA: Treuhand der Baustelle sank");
				Check(site.Market[_bdGood].Amount > _bdStock, "BA: Lager der Baustelle wuchs");
				Check(!me.Cargo.ContainsKey(_bdGood), "BA: Fracht ist abgegeben");
				Check(_m.SiteFx.Started > 0, "BA: Materialstrom gestartet");
				Check(_m.SiteFx.ActiveCount > 0 && _m.SiteFx.CrateCount >= 3, $"BA: Strahl und Kisten laufen ({_m.SiteFx.ActiveCount} Ströme, {_m.SiteFx.CrateCount} Kisten)");
				Check(!_m.TestDocked && me.DockedAt.Value == 0, "BA: das Schiff liegt nicht angedockt");
				Check(!u.Ships.Values.Any(s => s.DockedAt.Value != 0 && u.Stations.TryGetValue(s.DockedAt, out var st) && st.IsBuildSite), "BA: kein Schiff liegt an einer Baustelle");
				_bdSerial = _m.SiteFx.Started;   // Fehlerrunde: nur die bis hier gestarteten Ströme prüfen (Polier-Pulse und NPC-Lieferungen danach zählen nicht)
				return false;
			}
			case 40 + 60 * 5:
			{
				Check(_m.SiteFx.ActiveStartedBefore(_bdSerial) == 0, $"BA: der Materialstrom ist zu Ende ({_m.SiteFx.ActiveStartedBefore(_bdSerial)} von {_m.SiteFx.ActiveCount})");   // Spielzeit 5 s > 2,6 s Dauer
				Check(string.IsNullOrEmpty(hud.Flight.TestContextLabel) || !hud.Flight.TestContextLabel.StartsWith("Material"), "BA: ohne Fracht keine Übergabetaste");
				return true;
			}
		}
		return false;
	}
}
