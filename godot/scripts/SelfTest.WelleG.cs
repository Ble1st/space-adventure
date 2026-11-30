using System.Collections.Generic;
using System.Linq;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 178 (Welle G, G1): neues Spiel (Jäger), zwei eigene Bollwerke frei neben dem Spieler, eine Wirtschaftsstation als Ziel gewählt →
/// „Verband greift an“ mit zwei echten Tipps → beide sammeln sich (Befehl mit Sammelgruppe, Meldung „sammeln sich“, Flottentext „Sammelt sich vor …“),
/// greifen erst gemeinsam an (Meldung „Angriff … beginnt“), die Belagerung läuft mit beiden.
/// </summary>
public partial class SelfTest
{
	ShipId _wgA, _wgB;
	StationId _wgSt;
	List<SpaceSim.Core.Events.SimEvent>? _wgEvents;
	int _wgWait;

	bool WelleGStage(int f)
	{
		var u = _m.Session.U;
		switch (f)
		{
			case 1: _m.TestMenu("new:fighter"); return false;
			case 6:
			{
				Check(u.Rules.SiegeMuster && u.Rules.BanditSeatFalls && u.Rules.SupplyAllGoods, "WG: Welle-G-Regeln in der Standardwelt an");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				u.WalletOf(u.Ships[u.PlayerShip]).Credits = 200000f;
				var me = u.Ships[u.PlayerShip];
				var st = u.StationsById().Where(s => s.Sector == me.Sector && !s.IsBuildSite && s.Production.Count > 0 && s.Owner != u.PlayerActor)
					.OrderBy(s => Vec2.Distance(s.Position, me.Position)).First();
				_wgSt = st.Id;
				var yard = u.StationsById().Where(s => s.Sector == me.Sector && !s.IsBuildSite && Docking.Allows(u, s, me)).OrderBy(s => Vec2.Distance(s.Position, me.Position)).First();
				var a = FoOwn(u, "bastion", yard); var b = FoOwn(u, "bastion", yard);
				foreach (var s in new[] { a, b }) { s.DockedAt = default; s.Position = me.Position + new Vec2(12f + s.Id.Value % 5, 8f); }
				_wgA = a.Id; _wgB = b.Id;
				_m.TestSetStationTarget(st.Id);
				_m.SyncHudForTest();
				return false;
			}
			case 9:
			{
				var w = _m.HudRef.Flight.TestWingAttack;
				Check(w.IsVisibleInTree(), $"WG: „Verband greift an“ sichtbar ({w.Visible}, {w.Sub})");
				TapNode(w, true);
				return false;
			}
			case 10: if (_p28Press is { } p0) Tap(p0, false); return false;
			case 12: TapNode(_m.HudRef.Flight.TestWingAttack, true); return false;
			case 13: if (_p28Press is { } p1) Tap(p1, false); return false;
			case 15:
			{
				var cmds = new[] { _wgA, _wgB }.Select(id => u.Ships[id].Command as AttackCommand).ToList();
				Check(cmds.All(c => c is not null && c.Station == _wgSt && SiegeMuster.Gathering(c) && c.Group.Value != 0), "WG: zwei Tipps → beide Bollwerke sammeln sich (Befehl mit Sammelgruppe)");
				Check(_m.HudRef.TestAlert.Contains("sammeln sich") || _m.TestMusterText.Contains("sammeln sich"), $"WG: Meldung nennt das Sammeln ({_m.HudRef.TestAlert} / {_m.TestMusterText})");
				Check(Commands.Describe(u, u.Ships[_wgA]).StartsWith("Sammelt sich vor"), $"WG: Flottentext ({Commands.Describe(u, u.Ships[_wgA])})");
				var c0 = cmds[0]!;
				var tgt = u.Stations[_wgSt];
				Check(Vec2.Distance(c0.Muster, tgt.Position) >= SpaceSim.Core.Combat.StationCombat.GunRange(u, tgt), "WG: Sammelpunkt außerhalb der Geschützreichweite");
				_wgEvents = new List<SpaceSim.Core.Events.SimEvent>();
				u.Events.Raised += _wgEvents.Add;
				_wgWait = 0;
				return false;
			}
		}
		if (f > 15 && f < 400)
		{
			if (!_wgEvents!.Any(e => e is SiegeMusterChanged { Started: false }) && _wgWait < 6000) { _m.Session.RunTicks(20); _wgWait += 20; return false; }
			Check(_wgEvents!.Any(e => e is SiegeMusterChanged { Started: false }), $"WG: Gruppe gesammelt nach {_wgWait} Ticks");
			Check(_m.TestMusterText.Contains("beginnt"), $"WG: Meldung „Angriff beginnt“ ({_m.TestMusterText})");
			Check(new[] { _wgA, _wgB }.All(id => !u.Ships.ContainsKey(id) || u.Ships[id].Command is not AttackCommand ac || ac.MusterUntil < 0), "WG: beide greifen jetzt an");
			_m.Session.RunTicks(200);
			var e2 = SpaceSim.Core.Combat.SiegeTargets.SiegeOf(u, SiegeRef.Of(_wgSt));
			Check(e2 is not null && new[] { _wgA, _wgB }.Count(id => e2.Participants.Any(p => p.Ship == id)) == 2 || !u.Stations.ContainsKey(_wgSt),
				"WG: Belagerung läuft mit beiden Bollwerken");
			u.Events.Raised -= _wgEvents!.Add;
			return true;
		}
		return f >= 400;
	}
}
