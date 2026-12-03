using SpaceSim.Core.Events;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Welle I: Meldungen — Fraktion eingegliedert, HQ umgewidmet, Station gekauft, Supermacht erreicht.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Welle-I-Meldung.</summary>
	public string TestWelleIText { get; private set; } = "";

	bool WelleIEvent(SimEvent e)
	{
		switch (e)
		{
			case SuperpowerReached sp:
				TestWelleIText = sp.Message;
				_hud.Alert(sp.Message, 8f);
				return true;
			case FactionAnnexed fa:
				TestWelleIText = fa.Message;
				_hud.Alert(fa.Message, 6f);
				return true;
			case HqConverted hc:
				TestWelleIText = hc.Message;
				_hud.Toast(hc.Message, 5f);
				return true;
			case StationBought sb:
				TestWelleIText = sb.Message;
				_hud.Toast(sb.Message, 5f);
				return true;
		}
		return false;
	}
}
