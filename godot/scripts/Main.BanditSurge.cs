using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>Banditenwelle (docs/BANDITEN.md „Banditenwelle“): Meldungen zu Ausbau, Zusammenschluss, Raubzug, Strafexpedition und Eroberung/Rückeroberung.</summary>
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
			case BanditConquestStarted bq:
			{
				bool mine = u.IsPlayerFaction(bq.Faction);
				if (mine) ShowBanditSurge(bq.Text + " Dein Sektor wird angegriffen!", alert: true);
				else if (SpaceSim.Core.Intel.Knowledge.KnowsSector(u, bq.Sector)) ShowBanditSurge(bq.Text, alert: false);
				return true;
			}
			case BanditSectorConquered sq:
			{
				bool mine = u.IsPlayerFaction(sq.Faction);
				if (mine) ShowBanditSurge(sq.Text + " Greif die Stationen an — sie kapitulieren vor dir.", alert: true);
				else if (SpaceSim.Core.Intel.Knowledge.KnowsSector(u, sq.Sector)) ShowBanditSurge(sq.Text, alert: sq.Taken);
				return true;
			}
			case BanditConquestFailed bf:
				if (u.IsPlayerFaction(bf.Faction) || SpaceSim.Core.Intel.Knowledge.KnowsSector(u, bf.Sector)) { _hud.Info(bf.Text); TestBanditSurgeText = bf.Text; }
				return true;
			case BanditSectorRetaken br:
			{
				bool mine = u.IsPlayerFaction(br.NewOwner) || u.IsPlayerFaction(br.Former);
				if (mine) ShowBanditSurge(br.Text, alert: u.IsPlayerFaction(br.NewOwner));
				else if (SpaceSim.Core.Intel.Knowledge.KnowsSector(u, br.Sector)) ShowBanditSurge(br.Text, alert: false);
				return true;
			}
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
