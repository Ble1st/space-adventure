using System.Linq;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 214 (Tankerrettung, docs/FLOTTEN.md Abschnitt 21): neues Spiel (Händler), Standardwelt (Regel an, Minizisternen an den Raffinerien); das
/// aktive Schiff fliegt mit leerem Tank im Raum, der Menüpunkt „Notruf“ ruft die Minizisterne („unterwegs“, Routenzeile); sie kommt an, tankt nur bei
/// Stillstand (Tempo &gt; 0 = kein Fluss, Hinweis „anhalten“), die Routenzeile zeigt „Tanken n %“, die Kasse zahlt, der Tank füllt sich, das Tempo ist wieder voll.
/// </summary>
public partial class SelfTest
{
	bool RescueStage(int f)
	{
		var u = _m.Session.U;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				_m.Session.RunTicks(80);
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.PlayerRaids = false; u.PendingEncounters.Clear();
				Check(u.Rules.TankerRescue && u.Rules.TankerStationTypes.Count > 0, "RS: Tankerrettung in der Standardwelt an");
				Check(u.Ships.Values.Any(s => s.Role == ShipRole.Tanker && s.HomeBase.Value != 0), "RS: Minizisternen stehen an den Raffinerien");
				var me = u.Ships[u.PlayerShip];
				u.PlayerWallet.Credits = 100000f;
				me.Fuel.Clear();
				Check(PlayerFuel.ThrottleCap(u, me) < 1f, "RS: leerer Tank deckelt das Tempo");
				float cr = u.PlayerWallet.Credits;
				_m.TestCommand("emergency");
				Check(TankerRescue.RescuerOf(u, me.Id) is { } t && t.Role == ShipRole.Tanker, $"RS: Notruf ruft die Minizisterne ({_m.TestRescueText})");
				Check(_m.TestRescueText.Contains("unterwegs") && _m.TestRescueText.Contains("min"), "RS: Meldung „… unterwegs · n Sprünge · ~n min“");
				Check(me.TotalFuel < 0.5f && u.PlayerWallet.Credits == cr, "RS: kein Sofortkauf mehr (Tank leer, nichts bezahlt)");
				Check(_m.TestRescueHudLine.Contains("unterwegs"), $"RS: Routenzeile zeigt den Anflug ({_m.TestRescueHudLine})");
				return false;
			}
			case 10:
			{
				var me = u.Ships[u.PlayerShip];
				var tanker = TankerRescue.RescuerOf(u, me.Id)!;
				for (int i = 0; i < 400 && !(tanker.Command is RescueCommand { Phase: 1 }); i++) _m.Session.RunTicks(50);
				Check(tanker.Command is RescueCommand { Phase: 1 }, "RS: Minizisterne ist angekommen");
				u.PlayerSpeed = 3f;   // das Schiff fliegt noch
				float f0 = me.TotalFuel;   // (beim Eintreffen ist schon etwas geflossen, solange das Schiff stand)
				_m.Session.RunTicks(40);
				Check(me.TotalFuel == f0, $"RS: in Fahrt fließt kein Treibstoff ({f0:0.#} → {me.TotalFuel:0.#})");
				Check(_m.TestRescueHudLine.Contains("anhalten"), $"RS: Hinweis zum Anhalten ({_m.TestRescueHudLine})");
				u.PlayerSpeed = 0f;
				float cr = u.PlayerWallet.Credits;
				_m.Session.RunTicks(40);
				Check(me.TotalFuel > 10f, $"RS: im Stillstand fließt Treibstoff ({me.TotalFuel:0.#})");
				Check(_m.TestRescueHudLine.StartsWith("Tanken"), $"RS: Routenzeile „Tanken n %“ ({_m.TestRescueHudLine})");
				Check(u.PlayerWallet.Credits < cr, "RS: die Kasse bezahlt den Treibstoff");
				for (int i = 0; i < 40 && TankerRescue.RescuerOf(u, me.Id)?.Command is RescueCommand { Phase: < 2 }; i++) _m.Session.RunTicks(40);
				Check(me.TotalFuel > 80f, $"RS: Tank gefüllt ({me.TotalFuel:0}/{me.Stats.FuelCapacity:0})");
				Check(PlayerFuel.ThrottleCap(u, me) >= 1f, "RS: danach wieder volles Tempo");
				return true;
			}
		}
		return false;
	}
}
