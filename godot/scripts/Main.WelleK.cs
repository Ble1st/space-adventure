using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Welle K: Meldungen — Sektorgewinn/-verlust, Beitritt zur Revanche, Groll nach Eingliederung, aufgegebene Firmensitze und Büros in eigenen Sektoren.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Welle-K-Meldung.</summary>
	public string TestWelleKText { get; private set; } = "";

	bool WelleKEvent(SimEvent e)
	{
		if (_session?.U is not { } u) return false;
		switch (e)
		{
			case SectorOwnerChanged so when SectorChangeText.For(u, so) is { } text:
				TestWelleKText = text;
				if (u.PlayerFaction is { } me && so.From == me) _hud.Alert(text, 7f); else _hud.Toast(text, 5f);
				return false;   // andere Empfänger (Karte usw.) laufen weiter
			case RevengeAllyJoined ra:
				TestWelleKText = ra.Message;
				_hud.Alert(ra.Message, 8f);
				return true;
			case AnnexFearNoted af:
				TestWelleKText = af.Message;
				_hud.Info(af.Message);
				return true;
			case CompanySeatLost cl when cl.Owner != u.PlayerActor && InOwnSector(u, cl.Station):
				TestWelleKText = $"Firmensitz von {u.ActorName(cl.Owner)} in deinem Gebiet aufgegeben ({(cl.Reason == "unpaid" ? "Firmenkasse leer" : cl.Reason)}).";
				_hud.Info(TestWelleKText);
				return true;
			case OfficeClosed oc when oc.Owner != u.PlayerActor && u.Sectors.TryGetValue(oc.Sector, out var sec) && u.PlayerFaction is { } pf && sec.Owner == pf:
				TestWelleKText = $"Büro von {u.ActorName(oc.Owner)} in {sec.Name} geschlossen ({(oc.Reason == "unwelcome" ? "kein Gastgeber mehr — der Sektor gehört dir" : oc.Reason)}).";
				_hud.Info(TestWelleKText);
				return true;
		}
		return false;
	}

	static bool InOwnSector(Universe u, StationId id) =>
		u.Stations.TryGetValue(id, out var st) && u.Sectors.TryGetValue(st.Sector, out var sec) && u.PlayerFaction is { } pf && sec.Owner == pf;
}
