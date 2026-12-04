using SpaceSim.Core.Events;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Welle N: Meldung zur Werft-Rettung (ein Kartenteil ohne Werft bekam eine).</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Welle-N-Meldung.</summary>
	public string TestWelleNText { get; private set; } = "";

	bool WelleNEvent(SimEvent e)
	{
		if (_session?.U is null) return false;
		switch (e)
		{
			case YardRescued yr:
				TestWelleNText = yr.Message;
				_hud.Info(yr.Message);
				return true;
		}
		return false;
	}
}
