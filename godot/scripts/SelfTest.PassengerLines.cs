using System.Linq;
using Godot;
using SpaceSim.Core.Comms;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 290 (Fahrgastsystem der KI, docs/FLOTTEN.md Abschnitt 13, docs/SCHIFFE.md „Pelikan“): neues Spiel (Händler); die Welt läuft, bis ein Linienschiff
/// (Pelikan) unterwegs ist. Dann: der Pelikan hat sein Modell und 20 Plätze; der Spieler wechselt in dessen Sektor, wählt ihn als Ziel — die Zielkarte zeigt
/// „Linie … · n/20 Fahrgäste“, der Scan nennt dasselbe, der Funk bietet „Fahrplan erfragen“ und antwortet; ein eigener Pelikan in der Flotte zeigt im
/// Flottenbildschirm „Fahrgäste“ schon in den Hauptbefehlen (ohne „Mehr …“), ein echter Tipp gibt den Befehl, das Schiff fährt und füllt seine Plätze aus der echten
/// Nachfrage (Fahrgeld kommt an).
/// </summary>
public partial class SelfTest
{
	ShipId _plLiner, _plOwn;
	SectorId _plSector;
	int _plWait;
	float _plFares;

	bool PassengerLinesStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		var fs = hud.CcFleet;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
				Ui.Screens.FleetScreen.TestAllCommands = false;
				Check(u.Rules.NpcPassengers, "PL: Fahrgastsystem in der Standardwelt an");
				Check(u.ShipModels.ContainsKey("pelikan") && u.ShipModels.ContainsKey("shuttle") && u.ShipClasses.ContainsKey("liner"), "PL: Pelikan, Pendler und Linienklasse im Inhalt");
				u.Rules.PlayerRaids = false; u.PendingEncounters.Clear();
				return false;
		}
		// bis ein Linienschiff mit Fahrt unterwegs ist (höchstens 16000 Ticks), je Bild 1000 Ticks
		if (f >= 7 && f < 40)
		{
			if (_plLiner.Value == 0)
			{
				var liner = u.ShipsById().FirstOrDefault(s => s.Role == ShipRole.Liner && s.Transit is not null);
				if (liner is null) { _m.Session.RunTicks(1000); if (f == 39) { Fail($"PL: nach 16000 Ticks kein fahrendes Linienschiff (Linien {u.Lines.Count}, Liner {u.Ships.Values.Count(s => s.Role == ShipRole.Liner)})"); return true; } return false; }
				_plLiner = liner.Id;
				_plSector = ThreatMap.Where(u, liner).Sector;
				Check(u.Lines.Count >= 3, $"PL: Linien eingerichtet ({u.Lines.Count})");
				Check(Passengers.Seats(liner) == 20 && liner.ModelKey == "pelikan", $"PL: Pelikan mit 20 Plätzen ({Passengers.Seats(liner)})");
				Check(Passengers.LineOf(u, liner) is not null, "PL: das Linienschiff fährt auf einer Linie");
				u.Player.Treasury.Credits = System.MathF.Max(u.Player.Treasury.Credits, 50000f);
				_m.TestEnterSector(_plSector);
				_plWait = f;
			}
			return false;
		}
		if (_plLiner.Value == 0) return false;
		switch (f)
		{
			case 41:
			{
				if (!u.Ships.TryGetValue(_plLiner, out var liner) || liner.Transit is null || ThreatMap.Where(u, liner).Sector != u.PlayerSector)
				{   // das Schiff ist inzwischen weitergeflogen: das nächste fahrende Linienschiff nehmen
					var other = u.ShipsById().FirstOrDefault(s => s.Role == ShipRole.Liner && s.Transit is not null);
					if (other is null) { Fail("PL: kein fahrendes Linienschiff mehr"); return true; }
					_plLiner = other.Id; liner = other;
					_m.TestEnterSector(ThreatMap.Where(u, other).Sector);
				}
				liner.Pax = 14;   // fest 14, damit die Anzeige geprüft wird (vorher Max: ein schon voller Liner zeigte 20/20)   // Anzeige prüfen, unabhängig vom Zufall der Auslastung
				_m.TestRefreshScan();
				_m.TestSetShipTarget(liner.Id);
				_m.TestUpdateHud();
				return false;
			}
			case 44:
			{
				var liner = u.Ships[_plLiner];
				_m.TestUpdateHud();
				string card = hud.Flight.TestTargetCaptain;
				Check(card.Contains("/20") && card.Contains("14"), $"PL: Zielkarte zeigt die Auslastung des Linienschiffs („{card}“)");
				var scan = SectorScan.For(u, u.PlayerShip, new Vec2(0, 0)).FirstOrDefault(c => c.Kind == ScanKind.Ship && c.Id == liner.Id.Value);
				Check(scan is not null && scan.Info.StartsWith("Linie ") && scan.Info.Contains("/20 Fahrgäste"), $"PL: Scan nennt die Linie und die Fahrgäste („{scan?.Info}“)");
				var view = Hail.View(u, HailTarget.OfShip(liner.Id));
				var topic = view.Topics.FirstOrDefault(t => t.Key == "schedule");
				Check(topic.Key is not null && topic.Possible && topic.Text == "Fahrplan erfragen", $"PL: Funk bietet „Fahrplan erfragen“ ({string.Join(",", view.Topics.Select(t => t.Key))})");
				var res = Hail.Execute(u, HailTarget.OfShip(liner.Id), "schedule");
				Check(res.Success && res.Message.StartsWith("Linie ") && (res.Message.Contains("Nächster Halt") || res.Message.Contains("Hält in")), $"PL: Funk antwortet mit dem Fahrplan („{res.Message}“)");
				_m.TestOpenHail(HailTarget.OfShip(liner.Id));
				return false;
			}
			case 48:
			{
				_m.TestCloseHail();
				_m.TestSetShipTarget(default);
				// eigener Pelikan in der Flotte: „Fahrgäste“ steht in den Hauptbefehlen
				var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
				var m = u.ShipModels["pelikan"];
				var own = ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
				own.HomeBase = yard.Id;
				u.AddShip(own);
				own.RecomputeStats(u);
				_plOwn = own.Id;
				u.Events.Raised += e => { if (e is SpaceSim.Core.Events.PassengerFarePaid p && p.Ship == _plOwn) _plFares += p.Fare; };
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Fleet);
				fs.Select(_plOwn);
				hud.Screens.Current?.Refresh();
				hud.Screens.Current?.Refresh();
				return false;
			}
			case 52:
			{
				var b = fs.TestCommandButton(CommandKinds.Taxi);
				Check(b is not null, "PL: Flottenbildschirm zeigt „Fahrgäste“ ohne „Mehr …“, sobald das Schiff Kabinen hat");
				Check(Ui.Screens.FleetScreen.MainKindsFor(u, u.Ships[_plOwn]).Contains(CommandKinds.Taxi), "PL: Hauptbefehle des Pelikans enthalten „Fahrgäste“");
				var plain = u.ShipsById().First(s => s.IsPlayer && s.Id != _plOwn && s.Stats.Passengers == 0);
				Check(!Ui.Screens.FleetScreen.MainKindsFor(u, plain).Contains(CommandKinds.Taxi), "PL: ohne Kabine bleibt „Fahrgäste“ hinter „Mehr …“");
				return false;
			}
		}
		if (f >= 54 && f < 58) { FoTap(f, 54, () => fs.TestCommandButton(CommandKinds.Taxi), "Fahrgäste"); return false; }
		switch (f)
		{
			case 59:
				Check(u.Ships[_plOwn].Command is TaxiCommand, $"PL: „Fahrgäste“ per Tipp gegeben ({fs.TestMessage})");
				_m.Session.RunTicks(9000);
				return false;
			case 61:
				Check(_plFares > 0f, $"PL: der eigene Pelikan fährt Fahrgäste aus der echten Nachfrage ({_plFares:0} Cr Fahrgeld)");
				_m.TestCloseCommand();
				return true;
		}
		return false;
	}
}
