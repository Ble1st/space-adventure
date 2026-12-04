using SpaceSim.Core.Events;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Welle M: Meldungen — KI gliedert KI ein (Konkurrenz zuvor), Koalition gegen dich entsteht/zerfällt, gemeinsame Kriegserklärung, Beitritt.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Welle-M-Meldung.</summary>
	public string TestWelleMText { get; private set; } = "";

	bool WelleMEvent(SimEvent e)
	{
		if (_session?.U is not { } u) return false;
		switch (e)
		{
			case AnnexRivalNoted ar:
				TestWelleMText = MaskUnknownFactions(ar.Message);
				// Welle N (B2): große Meldung mit Restzeit — wer eingliedern will, muss es sehen (vorher kleiner Hinweis, oft übersehen)
				_hud.Alert(TestWelleMText, 10f);
				return true;
			case FactionAnnexedByAi fa:
				TestWelleMText = MaskUnknownFactions(fa.Message);
				// wichtig, wenn die Eingliedernde dich bekriegt oder zur Koalition gegen dich gehört — sonst nur ein Hinweis
				bool againstMe = u.PlayerFaction is { } me && (Wars.AtWar(u, fa.Annexer, me) || CoalitionRules.IsMember(u, fa.Annexer));
				if (againstMe) _hud.Alert(TestWelleMText, 7f); else _hud.Info(TestWelleMText);
				return true;
			case CoalitionFormed cf:
				TestWelleMText = MaskUnknownFactions(cf.Message);
				_hud.Alert(TestWelleMText, 9f);
				return true;
			case CoalitionDissolved cd:
				TestWelleMText = cd.Message;
				_hud.Toast(cd.Message, 6f);
				return true;
			case CoalitionWarDeclared cw:
				TestWelleMText = MaskUnknownFactions(cw.Message);
				_hud.Alert(TestWelleMText, 9f);
				return true;
			case CoalitionJoinedWar cj:
				TestWelleMText = MaskUnknownFactions(cj.Message);
				_hud.Alert(TestWelleMText, 7f);
				return true;
		}
		return false;
	}
}
