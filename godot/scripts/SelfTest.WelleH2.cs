using System.Collections.Generic;
using System.Linq;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 180 (Welle H2): neues Spiel (Jäger), Befehlskapazität fest 2, vier freie Bollwerke neben dem Spieler, eine Wirtschaftsstation als Ziel
/// → „Verband greift an“ mit zwei echten Tipps → nur zwei bekommen den Angriffsbefehl, die Meldung nennt die zwei übrigen („ohne freien Einzelbefehl – erst
/// einen Verband bilden“), die Zahl der Einzelbefehle bleibt in der Grenze (auch nach einigen Takten).
/// </summary>
public partial class SelfTest
{
	readonly List<ShipId> _wh2Ships = new();

	bool WelleH2Stage(int f)
	{
		var u = _m.Session.U;
		switch (f)
		{
			case 1: _m.TestMenu("new:fighter"); return false;
			case 6:
			{
				Check(u.Rules.FleetCapacityHonest, "WH2: ehrliche Befehlsgrenze in der Standardwelt an");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.CommandShips = new() { 2, 2, 2, 2, 2 };
				u.Rules.CommandSquadrons = new() { 1, 1, 1, 1, 1 };
				var me = u.Ships[u.PlayerShip];
				var st = u.StationsById().Where(s => s.Sector == me.Sector && !s.IsBuildSite && s.Production.Count > 0 && s.Owner != u.PlayerActor)
					.OrderBy(s => Vec2.Distance(s.Position, me.Position)).First();
				var yard = u.StationsById().Where(s => s.Sector == me.Sector && !s.IsBuildSite && Docking.Allows(u, s, me)).OrderBy(s => Vec2.Distance(s.Position, me.Position)).First();
				_wh2Ships.Clear();
				for (int i = 0; i < 4; i++)
				{
					var s = FoOwn(u, "bastion", yard);
					s.DockedAt = default; s.Position = me.Position + new Vec2(12f + 4f * i, 8f);
					_wh2Ships.Add(s.Id);
				}
				_m.TestSetStationTarget(st.Id);
				_m.SyncHudForTest();
				return false;
			}
			case 9:
			{
				var w = _m.HudRef.Flight.TestWingAttack;
				Check(w.IsVisibleInTree(), $"WH2: „Verband greift an“ sichtbar ({w.Sub})");
				Check(w.Sub.Contains("2 Schiffe"), $"WH2: Taste zählt nur die erlaubten Schiffe ({w.Sub})");
				TapNode(w, true);
				return false;
			}
			case 10: if (_p28Press is { } p0) Tap(p0, false); return false;
			case 12: TapNode(_m.HudRef.Flight.TestWingAttack, true); return false;
			case 13: if (_p28Press is { } p1) Tap(p1, false); return false;
			case 16:
			{
				int attacking = _wh2Ships.Count(id => u.Ships.TryGetValue(id, out var s) && s.Command is AttackCommand);
				Check(attacking == 2, $"WH2: nur zwei Bollwerke bekommen den Befehl ({attacking})");
				Check(Commands.Commanded(u, u.PlayerActor) <= 2, $"WH2: Einzelbefehle in der Grenze ({Commands.Commanded(u, u.PlayerActor)})");
				string text = _m.HudRef.TestAlert + " | " + _m.TestMusterText;
				Check(text.Contains("2 Schiffe ohne freien Einzelbefehl – erst einen Verband bilden"), $"WH2: Meldung nennt die abgewiesenen Schiffe ({text})");
				_m.Session.RunTicks(200);
				Check(Commands.Commanded(u, u.PlayerActor) <= 2, $"WH2: nach 200 Takten weiter in der Grenze ({Commands.Commanded(u, u.PlayerActor)})");
				return true;
			}
		}
		return f > 16;
	}
}
