using System.Linq;
using Godot;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 220 (Abschleppen, Ausbau 15b, docs/SCHIFFSSLOTS.md Abschnitt 15b): neues Spiel (Schürfer), das aktive Schiff wird Bergeschlepper. (A) Strahl auf ein
/// herrenloses Schiff, Torsprung durchs echte Tor: das Schleppgut springt mit (Strahl bleibt); (B) Andocken an der Werft: der Strahl löst sich nicht, die Werft kauft das Wrack ab
/// (Kasse steigt, Schiff weg); (C) Flottenbefehl „Schleppen“ über die Flottenbildschirm-Taps (Schiff → Befehl → Ziel): das Flottenschiff holt ein zweites Wrack und liefert es an
/// die Werft (Kasse steigt, Befehl endet „done“).
/// </summary>
public partial class SelfTest
{
	ShipId _tcD1, _tcD2, _tcTower;
	StationId _tcYard;
	float _tcMoney;
	System.Collections.Generic.List<TowDelivered>? _tcDelivered;

	bool TowCarryStage(int f)
	{
		var u = _m.Session.U;
		var fs = _m.HudRef.CcFleet;
		Node cc = (Node?)_m.HudRef.Screens.Current?.Node ?? _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:miner"); return false;
			case 8: _m.TestUndock(); u.Rules.PlayerRaids = false; u.Rules.UniverseEventChance = 0f; return false;
			case 30:
			{
				Check(u.Rules.TowFleet && u.Rules.TowCarry && u.Rules.TowCargoMass > 0f, "TC: Schalter in der Standardwelt an");
				var me = u.Ships[u.PlayerShip];
				var model = u.ShipModels["salvager"];
				var cls = u.ShipClasses[model.ClassKey];
				me.ModelKey = "salvager";
				me.Slots = cls.Slots.Select(s => new ClassSlot { Type = s.Type, Size = s.Size, Facing = s.Facing, Arc = s.Arc }).ToList();
				me.Fit = new System.Collections.Generic.List<string?>(model.Fit);
				me.RecomputeStats(u);
				me.FillFuel();
				// eine Werft mit Nachbarsektor, dessen Tor in ihren Sektor führt
				var yard = u.StationsById().First(s => Towing.BuysWrecks(u, s) && s.Dockable && u.Sectors[s.Sector].Gates.Any(g => u.Gates.ContainsKey(u.Gates[g].Target)));
				_tcYard = yard.Id;
				var gate = u.Sectors[yard.Sector].Gates.Select(g => u.Gates[u.Gates[g].Target]).OrderBy(g => g.Id.Value).First();   // Tor im Nachbarsektor, das zur Werft führt
				_m.TestEnterSector(gate.Sector);
				_m.TestTeleportTo(gate.Position + new Vec2(0f, 60f));
				_tcMoney = u.PlayerWallet.Credits;
				var d = Derelicts.Create(u, "pip", me.Sector, me.Position + new Vec2(0f, 22f), u.FreeActor, 0.5f, 0);
				if (d is null) { Fail("TC: kein herrenloses Schiff"); return true; }
				_tcD1 = d.Id;
				_tcDelivered = new System.Collections.Generic.List<TowDelivered>();
				u.Events.Raised += e => { if (e is TowDelivered t) _tcDelivered.Add(t); };
				return false;
			}
			case 40:
				Check(_m.TestTowConnect(_tcD1) && _m.TestTowActive, $"TC: Strahl verbunden ({_m.LastTowMessage})");
				return false;
			case 46:
			{
				var yard = u.Stations[_tcYard];
				var gate = u.Sectors[u.PlayerSector].Gates.Select(g => u.Gates[g]).First(g => u.Gates[g.Target].Sector == yard.Sector);
				bool jumped = _m.TestJumpThrough(gate.Id);
				Check(jumped && u.PlayerSector == yard.Sector, "TC: Torsprung in den Werftsektor");
				var d = u.Ships[_tcD1];
				Check(d.Sector == u.PlayerSector, "TC: das Schleppgut ist durchs Tor mitgesprungen");
				Check(_m.TestTowActive, $"TC: der Strahl bleibt nach dem Sprung ({_m.LastTowMessage})");
				return false;
			}
			case 52:
			{
				var yard = u.Stations[_tcYard];
				_m.TestTeleportTo(yard.Position + new Vec2(yard.Radius + 25f, 0f));
				u.Ships[_tcD1].Position = _m.TestPlayerPos + new Vec2(0f, 18f);
				return false;
			}
			case 58: Check(_m.TestTowActive, "TC: Strahl hängt vor der Werft"); _m.TestDockNearest(); return false;
			case 62:
			{
				Check(_m.TestDocked && _m.TestDockedStation == _tcYard, "TC: an der Werft angedockt");
				Check(!_m.TestTowActive && u.Tows.Count == 0, $"TC: Strahl nach dem Andocken beendet ({_m.LastTowMessage})");
				Check(!u.Ships.ContainsKey(_tcD1), "TC: die Werft hat das Wrack übernommen");
				Check(_tcDelivered!.Count == 1 && _tcDelivered[0].Kind == "sold" && _tcDelivered[0].Payout > 0f, "TC: Ablieferung „sold“ mit Erlös");
				Check(u.PlayerWallet.Credits > _tcMoney, $"TC: die Kasse steigt ({_tcMoney:0} → {u.PlayerWallet.Credits:0})");
				_m.TestUndock();
				return false;
			}
			case 70:
			{
				// (C) Flottenschlepper: ein eigenes Schiff, ein zweites Wrack beim Hof der Werft
				var yard = u.Stations[_tcYard];
				var tower = FoOwn(u, "salvager", yard);
				_tcTower = tower.Id;
				var d = Derelicts.Create(u, "behemoth", yard.Sector, yard.Position + new Vec2(110f, 60f), u.FreeActor, 0.5f, 0);
				if (d is null) { Fail("TC: kein zweites Wrack"); return true; }
				_tcD2 = d.Id;
				_tcMoney = u.PlayerWallet.Credits;
				_tcDelivered!.Clear();
				_m.TestOpenCommand();
				return false;
			}
			case 72: PressButton(_m.HudRef.Command, "Kommando", true); return false;
			case 73: PressButton(_m.HudRef.Command, "Kommando", false); return false;
			case 75: PressButton(cc, "Flotte", true); return false;
			case 76: PressButton(cc, "Flotte", false); return false;
			case 78: Check(_m.TestScreenOpen("cc.fleet"), "TC: Kommando → Flotte offen"); return false;
		}
		if (f >= 80 && f < 84) { FoTap(f, 80, () => FoRowButton(cc, FoRow(u, _tcTower)), "Schlepper"); return false; }
		if (f >= 85 && f < 89) { FoTap(f, 85, () => fs.TestCommandButton(CommandKinds.Tow), "Schleppen"); return false; }
		if (f >= 90 && f < 94) { FoTap(f, 90, () => FoTarget(l => l.EndsWith($"#{_tcD2.Value}")), "Schleppziel"); return false; }
		if (f == 96)
		{
			Check(u.Ships[_tcTower].Command is TowCommand tc && tc.Target == _tcD2 && tc.Station == _tcYard, $"TC: Schleppbefehl per drei Tipps ({fs.TestMessage}; Ziele {string.Join(",", fs.TestTargetLabels)})");
			return false;
		}
		if (f == 100)
		{
			var tower = u.Ships[_tcTower];
			for (int i = 0; i < 300 && tower.Command is not null; i++) _m.Session.RunTicks(20);
			Check(tower.Command is null, "TC: Schleppbefehl beendet");
			Check(_tcDelivered!.Count == 1 && _tcDelivered[0].Towed == _tcD2 && _tcDelivered[0].Kind == "sold", "TC: Flottenschlepp lieferte das Wrack an die Werft");
			Check(!u.Ships.ContainsKey(_tcD2) && u.Tows.Count == 0, "TC: Wrack verkauft, kein Strahl mehr");
			Check(u.WalletOf(tower).Credits > _tcMoney - 500f, $"TC: Erlös gebucht ({_tcMoney:0} → {u.WalletOf(tower).Credits:0})");
			return true;
		}
		return false;
	}
}
