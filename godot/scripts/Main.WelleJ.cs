using SpaceSim.Core.Events;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Welle J: Meldungen — Revanchekrieg, aufgegebenes Gefolge.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Welle-J-Meldung.</summary>
	public string TestWelleJText { get; private set; } = "";

	bool WelleJEvent(SimEvent e)
	{
		switch (e)
		{
			case RevengeWarDeclared rw:
				TestWelleJText = rw.Message;
				_hud.Alert(rw.Message, 8f);
				return true;
			case FollowGaveUp fg when _session?.U is { } u && u.Ships.TryGetValue(fg.Ship, out var s) && s.Owner == u.PlayerActor:
				TestWelleJText = $"{SpaceSim.Core.Simulation.OrderMove.ShipName(u, fg.Ship)} folgt nicht mehr: {fg.Reason}.";
				_hud.Toast(TestWelleJText, 5f);
				return true;
		}
		return false;
	}
}
