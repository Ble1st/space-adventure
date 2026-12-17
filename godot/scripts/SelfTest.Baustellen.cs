using System.Linq;
using Godot;
using SpaceSim.Core.Comms;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 280 (Baustellen-Paket, docs/POLITIK.md „Gründungen als Baustelle“, docs/UI.md „Baustellen sichtbar“, docs/SCHIFFE.md „Polier“): (A) Sektorbehörde in Nebelmark
/// per Comms gründen → Baustelle statt Behörde (Kasse belastet, noch kein Besitz des Sektors); (B) Namensschild über der Baustelle mit Prozent, Zielkarte mit Balken, Übersicht
/// „Baustellen“ mit Zeile; (C) eigener Polier mit Befehl „Bauen“ schwebt neben der Baustelle (nicht im Körper), klappt bei der Montage den Arm aus (Gelenkwinkel, Greiferspitze)
/// und arbeitet dauerhaft durch (Schulter schwingt je Bild, der Greifer setzt im eigenen Takt Material der Stückliste ab), nach der Fertigstellung ist die Behörde da
/// (Sektor gehört dem Spieler) und der Arm klappt wieder ein; (D) Polizeiwache nur mit eigener Behörde — als Baustelle, fertig → Wache da.
/// </summary>
public partial class SelfTest
{
	StationId _bsSite, _bsPolice;
	ShipId _bsForeman;
	SectorId _bsNeb;
	float _bsShoulder;
	int _bsMoving, _bsPlaced;
	GoodId _bsShort;

	bool BaustellenStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		// je Bild gesampelt (31–260): zählt Bilder mit anderem Schulterwinkel — der Arm arbeitet durch, die Schulter schwingt.
		// Der Greifer zählt am eigenen Polier (ArmPlaceNow), nicht am Sektor-Event: Aktivität einer anderen Baustelle darf den Test nicht grün machen.
		if (f > 31 && f < 260 && _bsForeman.Value != 0 && _m.TestView.TestVisual(_bsForeman) is { } bvis)
		{
			if (System.MathF.Abs(bvis.ArmAngles[0] - _bsShoulder) > 0.01f) _bsMoving++;
			_bsShoulder = bvis.ArmAngles[0];
			if (bvis.ArmPlaceNow) _bsPlaced++;
		}
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 8:
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.PlayerRaids = false; u.Rules.UniverseEventChance = 0f;
				return false;
			case 20:
			{
				Check(u.Rules.FoundingSites && u.Rules.PlayerPolice, "BS: Schalter in der Standardwelt an");
				u.Player.Treasury.Credits = 3_000_000f;
				_bsNeb = u.Sectors.Values.First(s => s.Name.Contains("Nebelmark")).Id;
				_m.TestEnterSector(_bsNeb);
				var cands = new[] { new Vec2(0, 0), new(200, 200), new(-200, 200), new(200, -200), new(-200, -200), new(400, 0), new(-400, 0), new(0, 400), new(0, -400) };
				foreach (var c in cands) { _m.TestTeleportTo(c); if (PlayerSeats.FoundIssue(u, _bsNeb) is null) break; }
				Check(PlayerSeats.FoundIssue(u, _bsNeb) is null, $"BS: Behörde in Nebelmark möglich ({PlayerSeats.FoundIssue(u, _bsNeb)})");
				float before = u.Player.Treasury.Credits;
				var res = CommsActions.Default().Execute(u, $"seat:found:{_bsNeb.Value}");
				Check(res.Success && res.Message.Contains("Baustelle"), $"BS: Gründung meldet Baustelle ({res.Message})");
				Check(PlayerSeats.Seats(u).Count == 0 && PlayerFounding.PendingSites(u).Count == 1, "BS: noch keine Behörde, eine Baustelle");
				Check(u.Player.Treasury.Credits < before - 1f, "BS: Treuhandgeld aus der Kasse");
				Check(u.Sectors[_bsNeb].Owner != u.PlayerFaction, "BS: der Sektor gehört noch nicht dem Spieler");
				var site = PlayerFounding.PendingSites(u)[0];
				_bsSite = site.Id;
				// halb beliefert: zwei Waren zur Hälfte
				foreach (var (g, units) in site.Site!.Required.Take(2)) site.Stock(g).Amount = units * 0.5f;
				_m.TestSelectStation(site.Id);
				return false;
			}
			case 30:
			{
				var site = u.Stations[_bsSite];
				var bar = hud.Flight.TestSiteBar;
				Check(bar.Visible && bar.Value > 0.5 && bar.Value < 79.5, $"BS: Zielkarte mit Balken ({bar.Visible} {bar.Value:0.#})");
				Check(hud.Flight.TestTargetName.StartsWith("[") || hud.Flight.TestTargetName.Contains("Baustelle"), $"BS: Zielkarte nennt die Baustelle ({hud.Flight.TestTargetName})");
				Check(hud.Flight.TestTargetCaptain.Contains("Fehlt"), $"BS: Zielkarte nennt fehlende Waren ({hud.Flight.TestTargetCaptain})");
				var tag = _m.TestView.Labels().FirstOrDefault(l => l.Text.Contains("Baustelle") && l.Text.Contains("%"));
				Check(tag is not null, $"BS: Namensschild mit Prozent ({string.Join(" | ", _m.TestView.Labels().Select(l => l.Text).Where(t => t.Contains("Baustelle")))})");
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Sites);
				hud.CcSites.Refresh();
				Check(hud.CcSites.TestCount == 1 && hud.CcSites.TestLines.Count == 1 && hud.CcSites.TestLines[0].Contains("Fehlt"), $"BS: Übersicht zeigt die Baustelle ({hud.CcSites.TestCount}: {string.Join("; ", hud.CcSites.TestLines)})");
				var go = Buttons(hud.CcSites).FirstOrDefault(b => b.Text == "Hingehen" && b.IsVisibleInTree());
				Check(go is not null && go.GetGlobalRect().Size.Y >= 50f, "BS: Taste „Hingehen“ in der Übersicht");
				var send = Buttons(hud.CcSites).FirstOrDefault(b => b.Text == "Bauschiff schicken" && b.IsVisibleInTree());
				Check(send is not null, "BS: Taste „Bauschiff schicken“ in der Übersicht");
				Check(send is not null && send.State == Ui.Kit.KitButtonState.Disabled, "BS: ohne freies Bauschiff gesperrt");
				_m.TestCloseCommand();
				// eigener Polier mit Befehl „Bauen“, am Liegeplatz der Baustelle (Rolle Builder: nur dann gilt er der Simulation als Bauschiff — IsSiteBuilder —
				// und nur dann zeigt die Momentaufnahme „arbeitet“ (BuilderWork), Montage und Arm-Animation laufen)
				var m = u.ShipModels["foreman"];
				var s = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Builder, Controller.Player, u.PlayerActor, site, 0f);
				s.DockedAt = default;
				u.AddShip(s);
				s.FillFuel();
				Check(Commands.Give(u, s, new BuildCommand(site.Id), out var msg, ignoreCapacity: true), $"BS: Befehl Bauen ({msg})");
				s.Position = site.DockPoint(s.Id);
				_bsForeman = s.Id;
				// Material komplett, Montage fast fertig (kurz vor dem Ende, damit der Selbsttest nicht minutenlang wartet)
				foreach (var (g, units) in site.Site!.Required) site.Stock(g).Amount = units;
				site.Site.AssemblyTicks = u.Rules.ConstructionAssemblyTicks - 160;
				return false;
			}
			case 31:
				u.Rules.ConstructionAssemblyTicks = 4000;   // Montage läuft lang genug zum Beobachten (nur dieser Test)
				_bsMoving = 0; _bsPlaced = 0; _bsShoulder = 0f;
				_bsShort = u.Stations[_bsSite].Site!.Required.Keys.First();
				u.Stations[_bsSite].Stock(_bsShort).Amount -= 2f;   // eine Ware der Stückliste fehlt: der Greifer setzt sichtbar Material ab
				// Polier bleibt vor Ort: sonst denkt die Bau-KI (Think, Schritt „fehlendes Material holen") und fliegt zum Lieferanten —
				// Montage und Arm stehen dann still (die 2 fehlenden Einheiten sind nur für den sichtbaren Materialstrom da)
				u.Ships[_bsForeman].NextThinkTick = u.Tick + 1_000_000;
				return false;
			case 90:
			{
				var site = u.Stations[_bsSite];
				var vis = _m.TestView.TestVisual(_bsForeman);
				Check(site.IsBuildSite, "BS: Baustelle wird noch montiert");
				if (vis is null) { Fail("BS: Polier ohne Modell"); return true; }
				Check(vis.Arms.Count == 3, $"BS: Polier hat drei Armgelenke ({vis.Arms.Count})");
				var p = _m.TestView.ShipPosition(_bsForeman);
				float d = p is { } pp ? Vec2.Distance(new Vec2(pp.X, pp.Z), site.Position) : -1f;
				Check(d > site.Radius + 3f && d < site.Radius + 12f, $"BS: Polier schwebt neben der Baustelle, nicht im Körper ({d:0.0} bei Radius {site.Radius:0.0})");
				return false;
			}
			case 260:
			{
				var site = u.Stations[_bsSite];
				site.Stock(_bsShort).Amount = site.Site!.Required[_bsShort];   // Stückliste wieder komplett → die Montage kann enden
				var vis = _m.TestView.TestVisual(_bsForeman);
				Check(vis is not null && vis.ArmOpen > 0.99f, $"BS: Arm ausgeklappt bei der Montage ({vis?.ArmOpen:0.00})");
				Check(_bsMoving > 60, $"BS: Arm arbeitet durch, die Schulter schwingt je Bild ({_bsMoving})");
				Check(_bsPlaced >= 1, $"BS: Greifer setzt im eigenen Takt Material ab ({_bsPlaced})");
				if (vis is not null)
				{
					Check(vis.ArmAngles[0] > 20f && vis.ArmAngles[1] > 100f, $"BS: Gelenkwinkel Schulter/Ellbogen ({vis.ArmAngles[0]:0}°/{vis.ArmAngles[1]:0}°)");
					var tip = vis.ArmTipLocal;
					var rest = vis.Info.ArmTip;
					Check(tip is { } t && rest is { } r && t.DistanceTo(r) > 0.3f, "BS: Greiferspitze hat sich bewegt");
				}
				// Montage beenden
				u.Rules.ConstructionAssemblyTicks = 200;
				u.Stations[_bsSite].Site!.AssemblyTicks = 199;
				return false;
			}
			case 300:
			{
				// Handytest „Polizeistation bauen: bei mir nicht sichtbar“: die Sektorpolitik-Karte zeigt die Taste (nicht nur die Comms-Registry)
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.MyFaction);
				var pb = R45Button(hud.CcMyFaction, "Polizeiwache bauen");
				Check(pb is not null && pb.State != Ui.Kit.KitButtonState.Disabled, $"BS: Taste „Polizeiwache bauen“ in der Sektorpolitik ({(pb is null ? "fehlt" : hud.CcMyFaction.TestPoliceLine)})");
				Check(hud.CcMyFaction.TestPoliceLine.Length > 0, $"BS: Karte nennt die Polizeiwache ({hud.CcMyFaction.TestPoliceLine})");
				_m.TestCloseCommand();
				Check(PlayerSeats.Seats(u).Count == 1, $"BS: Behörde nach der Montage da ({PlayerSeats.Seats(u).Count})");
				Check(u.Sectors[_bsNeb].Owner == u.PlayerFaction, "BS: der Sektor gehört jetzt dem Spieler");
				Check(PlayerFounding.PendingSites(u).Count == 0, "BS: keine Gründungs-Baustelle mehr");
				// Polizeiwache: mit eigener Behörde im Sektor als Baustelle
				u.Player.Treasury.Credits = 3_000_000f;
				Check(PlayerPolice.FoundIssue(u, _bsNeb) is null, $"BS: Wache in Nebelmark möglich ({PlayerPolice.FoundIssue(u, _bsNeb)})");
				var res = CommsActions.Default().Execute(u, $"police:found:{_bsNeb.Value}");
				Check(res.Success && res.Message.Contains("Baustelle"), $"BS: Wache wird Baustelle ({res.Message})");
				Check(PlayerPolice.Stations(u).Count == 0 && PlayerFounding.PendingSites(u).Count == 1, "BS: noch keine Wache");
				Check(PlayerPolice.FoundIssue(u, u.Sectors.Values.First(s => s.Name.Contains("Alpha")).Id) is not null, "BS: ohne Behörde keine Wache (Alpha)");
				_bsPolice = PlayerFounding.PendingSites(u)[0].Id;
				return false;
			}
			case 320:
			{
				var site = u.Stations[_bsPolice];
				foreach (var (g, units) in site.Site!.Required) site.Stock(g).Amount = units;
				ConstructionRules.Complete(u, site);
				Check(PlayerPolice.Stations(u).Count == 1, "BS: Wache nach Fertigstellung da");
				var vis = _m.TestView.TestVisual(_bsForeman);
				Check(vis is not null && vis.ArmOpen < 0.5f, $"BS: Arm klappt nach der Arbeit wieder ein ({vis?.ArmOpen:0.00})");
				return true;
			}
		}
		return false;
	}
}
