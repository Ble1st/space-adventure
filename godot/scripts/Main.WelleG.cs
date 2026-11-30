using SpaceSim.Core.Events;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Welle G: Meldungen — Angriffsgruppe gesammelt (Angriff beginnt), Banditensitz gefallen, Banditen mit neuem Sitz.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Sammelmeldung.</summary>
	public string TestMusterText { get; private set; } = "";

	bool WelleGEvent(SimEvent e)
	{
		switch (e)
		{
			case SiegeMusterChanged m when !m.Started:
				TestMusterText = m.Text;
				_hud.Toast(m.Text, 5f);   // eigene Schiffe: wichtig (MessageRules)
				return true;
			case SiegeMusterChanged m:
				TestMusterText = m.Text;   // der Befehl selbst meldet sich über die Flotte bzw. „Verband greift an“
				return true;
			case BanditSeatLost bl:
				_hud.Alert(bl.Text, 6f);
				return true;
			case BanditReseated br:
				_hud.Info(br.Text);
				return true;
		}
		return false;
	}
}
