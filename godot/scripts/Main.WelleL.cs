using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Welle L: Meldungen — fremdes Büro in einem eigenen Sektor gegründet, ausgewiesen oder geschlossen; Händlerfonds kauft ein Ersatzschiff.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Welle-L-Meldung.</summary>
	public string TestWelleLText { get; private set; } = "";

	bool WelleLEvent(SimEvent e)
	{
		if (_session?.U is not { } u) return false;
		switch (e)
		{
			case OfficeFounded of when of.Owner != u.PlayerActor && u.Sectors.TryGetValue(of.Sector, out var sec) && PlayerHostOffices.HostSector(u, sec):
				TestWelleLText = $"{ActorNames.Tagged(u, of.Owner)} eröffnet ein Büro in deinem Sektor {sec.Name}"
					+ (u.Rules.OfficeRentPerDay > 0f ? $" (Platzmiete {u.Rules.OfficeRentPerDay:0} Cr/Tag)" : "") + " — ausweisen über Comms → Diplomatie.";
				_hud.Info(TestWelleLText);
				return true;
			case OfficeClosed oc when oc.Owner != u.PlayerActor && oc.Reason is "expelled" or "rent" or "player_host" && u.Sectors.TryGetValue(oc.Sector, out var sec2):
				TestWelleLText = $"Büro von {u.ActorName(oc.Owner)} in {sec2.Name} geschlossen ({oc.Reason switch { "expelled" => "ausgewiesen", "rent" => "Platzmiete nicht bezahlt", _ => "du stimmst nicht mehr zu" }}).";
				_hud.Info(TestWelleLText);
				return true;
		}
		return false;
	}
}
