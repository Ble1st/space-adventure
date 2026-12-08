using SpaceSim.Core.Events;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Ausbau Punkt 7 (Forschung): Meldungen — Frühzugang erhalten, Forschung einer bekannten Fraktion zurückgeworfen.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Forschungsmeldung.</summary>
	public string TestResearchText { get; private set; } = "";

	bool ResearchExpansionEvent(SimEvent e)
	{
		if (_session?.U is not { } u) return false;
		switch (e)
		{
			case ResearchEarlyAccessGranted g when u.Research.Get(g.Project) is { } p:
				TestResearchText = $"Frühzugang: {p.Name} ist für dich freigeschaltet (dein Anteil {g.Share * 100f:0} % bei {u.ActorName(new SpaceSim.Core.Model.ActorId(g.Faction.Value))}).";
				_hud.Alert(TestResearchText, 7f);
				return true;
			case ResearchRegressed r when u.Research.Get(r.Project) is { } p2 && SpaceSim.Core.Intel.Knowledge.KnowsFaction(u, r.Faction):
				TestResearchText = $"{u.ActorName(new SpaceSim.Core.Model.ActorId(r.Faction.Value))} hat die letzte Forschungsstation verloren — {p2.Name} fällt um {r.Lost:0} FP zurück.";
				_hud.Info(TestResearchText);
				return true;
		}
		return false;
	}
}
