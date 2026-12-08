using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Banditenwelle (docs/BANDITEN.md „Banditenwelle“): Meldungen zu Ausbau, Zusammenschluss, Raubzug und Strafexpedition.</summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Meldung der Banditenwelle.</summary>
	public string TestBanditSurgeText { get; private set; } = "";
	/// <summary>Selbsttest: war die letzte Meldung eine große (Alarm)?</summary>
	public bool TestBanditSurgeAlert { get; private set; }

	bool BanditSurgeEvent(SimEvent e)
	{
		if (_session?.U is not { } u) return false;
		switch (e)
		{
			case BanditCampaignStarted bc:
			{
				bool mine = bc.TargetOwner == u.PlayerActor || (u.PlayerFaction is { } pf && u.FactionOf(bc.TargetOwner) == pf);
				if (mine) ShowBanditSurge(bc.Text + " Deine Station wird angegriffen!", alert: true);
				else if (SpaceSim.Core.Intel.Knowledge.KnowsSector(u, bc.Sector)) ShowBanditSurge(bc.Text, alert: false);
				return true;
			}
			case BanditsMerged bm:
				ShowBanditSurge(bm.Text, alert: true);
				return true;
			case BanditExpanded be:
				if (SpaceSim.Core.Intel.Knowledge.KnowsSector(u, be.Sector)) ShowBanditSurge(be.Text, alert: be.Taken);
				return true;
			case BanditCounterStrike cs:
				_hud.Info(cs.Text);
				TestBanditSurgeText = cs.Text;
				return true;
		}
		return false;
	}

	void ShowBanditSurge(string text, bool alert)
	{
		TestBanditSurgeText = text;
		TestBanditSurgeAlert = alert;
		if (alert) _hud.Alert(text, 8f); else _hud.Toast(text, 5f);
	}
}
