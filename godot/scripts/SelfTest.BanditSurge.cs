using System.Linq;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceAdventure.Ui.Kit;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 194 (Banditenwelle, docs/BANDITEN.md): neues Spiel (Händler), Stufe 2 der Banditenwelle; die Schwarzen Klingen gehen in der
/// Bandenfraktion auf → großer Alarm „… schließt sich … an“; Fraktionen → Bandenfraktion zeigt Fonds und Sektorzahl in der Banditenzeile; ein
/// Raubzug auf eine Station meldet sich als Hinweis; Text-über-Text/beschnitten 0.
/// </summary>
public partial class SelfTest
{
	FactionId _bsFaction;

	bool BanditSurgeStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				BanditSurge.ApplyLevel(u.Rules, 2);
				_bsFaction = u.Factions.Keys.FirstOrDefault(x => Bandits.IsEstablished(u, x));
				Check(_bsFaction.Value != 0, "Banditenwelle: Bandenfraktion vorhanden");
				var bandit = u.Actors[new ActorId(_bsFaction.Value)];
				var small = u.Actors.Values.Where(a => a.Kind == ActorKind.Outlaw && !u.Factions.ContainsKey(new FactionId(a.Id.Value))).OrderBy(a => a.Id.Value).FirstOrDefault();
				Check(small is not null, "Banditenwelle: kleine Piratengruppe vorhanden");
				if (small is not null) BanditSurge.Absorb(u, bandit, small);
				return false;
			}
			case 8:
			{
				Check(_m.TestBanditSurgeAlert && _m.TestBanditSurgeText.Contains("schließt sich"), $"Banditenwelle: Zusammenschluss als Alarm ({_m.TestBanditSurgeText})");
				Check(hud.TestAlert.Contains("schließt sich"), $"Banditenwelle: Alarm sichtbar ({hud.TestAlert})");
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Factions);
				hud.CcFactions.TestSelect(_bsFaction);
				hud.Screens.Current?.Refresh();
				return false;
			}
			case 10:
			{
				var line = hud.CcFactions.TestBandits;
				Check(line.Contains("Fonds") && line.Contains("Sektor"), $"Banditenwelle: Fraktionen-Detail zeigt Fonds und Sektoren ({line})");
				DrawnText.Enabled = true;
				if (hud.Screens.Current is Godot.Control sc) { sc.QueueRedraw(); foreach (var n in UiCheck.Visible(sc)) if (n is Godot.Control cc) cc.QueueRedraw(); }
				return false;
			}
			case 12:
			{
				CheckTexts(hud, "Banditenwelle: Fraktionen-Detail");
				DrawnText.Enabled = false;
				_m.TestCloseCommand();
				return true;
			}
		}
		return false;
	}
}
