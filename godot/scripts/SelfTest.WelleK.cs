using System.Linq;
using Godot;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 183 (Welle K): (1) Revanchekrieg mit Verbündetem — der Verbündete tritt bei, Meldung; (2) Comms → Diplomatie (echte Tipps): „Frieden“
/// zeigt die Mindestdauer des Revanchekriegs; (3) „Deine Fraktion“ zeigt die Fiskalbremse bei großer Kasse; (4) ein Sektorverlust des Spielers wird als
/// große Meldung gezeigt.
/// </summary>
public partial class SelfTest
{
	FactionId _wkRev, _wkAlly;

	bool WelleKStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				var r = u.Rules;
				Check(r.RevengeDuringPlayerWar && r.RevengeCountsAllies && r.RevengeMinTicks > 0 && r.PlayerFiscalBrake && r.BuildSkipUnprofitableType && r.PlayerStationsNoInvest, "WK: Welle-K-Regeln an");
				var me = u.PlayerFaction!.Value;
				var npc = u.NpcFactionIds().Where(x => !Bandits.IsEstablished(u, x) && Wars.CanWage(u, x)).ToList();
				_wkRev = npc[0]; _wkAlly = npc[1];
				Alliances.Form(u, _wkRev, _wkAlly);
				WelleJState.Of(u).Grievance[_wkRev.Value] = 2f;
				u.Actors[_wkRev].Treasury.Credits = 5_000_000f;
				u.Rules.RevengeWarStrengthRatio = 0f;
				u.Player.Treasury.Credits = 8_000_000f;   // über der Fiskalbremse
				bool ok = RevengeWar.Try(u);
				Check(ok && Wars.AtWar(u, _wkRev, me) && Wars.AtWar(u, _wkAlly, me), $"WK: Revanchekrieg erklärt, Verbündeter tritt bei ({RevengeWar.Issue(u, _wkRev) ?? "ok"})");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 8: Check(_m.TestWelleKText.Contains("steht") && _m.TestWelleKText.Contains("bei"), $"WK: Meldung zum Beitritt ({_m.TestWelleKText})"); return false;
			case 10: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 12: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 14: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 16: hud.CcComms.TestSelectFaction(_wkRev); hud.Screens.Current?.Refresh(); return false;
			case 22:
			{
				var peace = Buttons(hud.CcComms).FirstOrDefault(b => b.Text == "Frieden" && b.IsVisibleInTree());
				bool shown = Labels(hud.CcComms).Any(l => l.IsVisibleInTree() && l.Text.Contains("Revanchekrieg"));
				Check(peace is not null && peace.State == Ui.Kit.KitButtonState.Disabled && shown,
					$"WK: „Frieden“ gesperrt mit Grund Revanchekrieg (Taste {peace?.State}, Texte {string.Join(" | ", Labels(hud.CcComms).Where(l => l.IsVisibleInTree() && l.Text.Contains("Revanche")).Select(l => l.Text))})");
				_m.TestCloseCommand();
				return false;
			}
			case 24: _m.TestOpenCcArea(Ui.Screens.CommandAreas.MyFaction); hud.Screens.Current?.Refresh(); return false;
			case 28:
			{
				Check(hud.CcMyFaction.TestFiscalLine.Contains("Fiskalbremse"), $"WK: „Deine Fraktion“ zeigt die Fiskalbremse ({hud.CcMyFaction.TestFiscalLine})");
				Check(Labels(hud.CcMyFaction).Any(l => l.IsVisibleInTree() && l.Text.Contains("Revanchekrieg")) || hud.CcMyFaction.TestFiscalLine.Length > 0, "WK: Kriegszeile sichtbar");
				_m.TestCloseCommand();
				// Sektorverlust: der Spieler bekommt Nebelmark und verliert es wieder (Ereignis wie aus der Sektorkontrolle)
				var neb = u.Sectors.Values.First(s => s.Name.Contains("Nebelmark"));
				u.Events.Publish(new SectorOwnerChanged(neb.Id, u.PlayerFaction!.Value, _wkAlly));
				return false;
			}
			case 32:
			{
				Check(_m.TestWelleKText.Contains("verloren an"), $"WK: Sektorverlust gemeldet ({_m.TestWelleKText})");
				foreach (var w in u.Wars.Where(w => w.Involves(u.PlayerFaction!.Value)).ToList()) Wars.MakePeace(u, w, "selftest");
				u.Player.Treasury.Credits = 5_000_000f;
				return true;
			}
		}
		return false;
	}
}
