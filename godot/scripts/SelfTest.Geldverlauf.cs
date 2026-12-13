using System.Linq;
using SpaceSim.Core;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 271 (Geldverlauf): ein Tipp auf die Credits im Flug-HUD öffnet den Verlauf (Kontostand, Summen, Graph, Buchungsliste), der Filter nach
/// Kategorie und der Zeitraum wirken, der Reiter „Politik → Geldverlauf“ der Kommandozentrale zeigt dieselbe Ansicht, die Zurück-Taste schließt.
/// </summary>
public partial class SelfTest
{
	bool GeldverlaufStage(int f)
	{
		var m = _m;
		var u = m.Session.U;
		var hud = m.HudRef;
		var money = hud.CcMoney;
		if (f == 3)
		{
			m.TestCloseCommand();
			if (m.Docked) m.TestUndock();
			money.TestReset();
			var w = u.PlayerWallet;
			using (MoneyScope.Enter(w, MoneyCat.TradeBuy, () => "Eisen bei Teststation")) w.Credits -= 120f;
			using (MoneyScope.Enter(w, MoneyCat.TradeSell, () => "Wasser an Teststation")) w.Credits += 300f;
			using (MoneyScope.Enter(w, MoneyCat.Bounty, () => "Kopfgeld Testpirat")) w.Credits += 500f;
			using (MoneyScope.Enter(w, MoneyCat.UpkeepShip, () => "Testschiff")) w.Credits -= 4f;
			using (MoneyScope.Enter(w, MoneyCat.TradeBuy, () => "Silizium bei Teststation")) w.Credits -= 60f;
			m.SyncHudForTest();
			return false;
		}
		if (f == 6)
		{
			Check(hud.Flight.TestCreditsTap.IsVisibleInTree(), "GV: Credits-Anzeige im Flug-HUD ist eine Taste");
			hud.Flight.TestCreditsTap.TestPress();
			return false;
		}
		if (f == 9)
		{
			Check(m.TestScreenOpen("cc.money"), "GV: Tipp auf die Credits öffnet den Geldverlauf");
			money.Refresh();
			Check(money.TestRows >= 5, $"GV: Buchungen gelistet ({money.TestRows})");
			Check(money.TestChips >= 5, $"GV: Filtertasten ({money.TestChips})");
			Check(money.TestGraphPoints >= 3, $"GV: Verlaufsgraph hat Punkte ({money.TestGraphPoints})");
			Check(money.TestBalance.EndsWith("Cr") && money.TestBalance.Any(char.IsDigit), $"GV: Kontostand „{money.TestBalance}“");
			Check(money.TestIn.StartsWith("+") && money.TestOut.StartsWith("−"), $"GV: Einnahmen {money.TestIn}, Ausgaben {money.TestOut}");
			money.TestSetFilter(MoneyCat.TradeBuy);
			return false;
		}
		if (f == 12)
		{
			Check(money.TestFilter == MoneyCat.TradeBuy && money.TestRows >= 2 && money.TestCategoriesShown.All(c => c == MoneyCat.TradeBuy), $"GV: Filter „Handel – Kauf“ zeigt nur Käufe ({money.TestRows})");
			money.TestSetFilter("");
			money.TestSetPeriod(MoneyPeriod.Hour);
			return false;
		}
		if (f == 15)
		{
			Check(money.TestPeriod == MoneyPeriod.Hour && money.TestIn.StartsWith("+"), $"GV: Zeitraum Stunde ({money.TestIn})");
			// die gleiche Ansicht als Reiter der Kommandozentrale: Politik → Geldverlauf
			m.TestOpenCcArea(Ui.Screens.CommandAreas.Stats);
			hud.CcStats.Refresh();
			hud.CcStats.TestTab("sub:money")?.TestPress();
			return false;
		}
		if (f == 18)
		{
			Check(m.TestScreenOpen("cc.money"), "GV: Reiter „Geldverlauf“ in der Kommandozentrale");
			string r = m.BackRequested("selftest");
			Check(!m.TestScreenOpen("cc.money") && hud.Flight.IsVisibleInTree(), $"GV: Zurück schließt den Geldverlauf ({r})");
			return true;
		}
		return false;
	}
}
