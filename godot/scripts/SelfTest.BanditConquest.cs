using System.Linq;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceAdventure.Ui.Kit;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 196 (Banditen-Eroberung, docs/BANDITEN.md „Eroberung“): neues Spiel (Händler), Banditenwelle Stufe 2; die Bande erobert den
/// Gilden-Sektor Delta (Behörden fallen, Wirtschaftsstationen kapitulieren) → großer Alarm „… erobert …“; Fraktionen: Bandenzeile nennt „erobert: …“, die
/// Gilde „an Banden verloren: …“; eine übernommene Station kapituliert vor dem Spieler (Rückeroberung); Text-über-Text/beschnitten 0.
/// </summary>
public partial class SelfTest
{
	FactionId _bcBandit, _bcVictim;

	bool BanditConquestStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				BanditSurge.ApplyLevel(u.Rules, 2);
				_bcBandit = u.Factions.Keys.FirstOrDefault(x => Bandits.IsEstablished(u, x));
				Check(_bcBandit.Value != 0, "Eroberung: Bandenfraktion vorhanden");
				var delta = u.Sectors.Values.First(s => s.Name.EndsWith("Delta"));
				_bcVictim = delta.Owner;
				Check(_bcVictim.Value != 0 && !Bandits.IsEstablished(u, _bcVictim), $"Eroberung: Delta gehört einem Reich ({_bcVictim.Value})");
				BanditConquest.Conquer(u, u.Actors[new ActorId(_bcBandit.Value)], delta);
				Check(delta.Owner == _bcBandit, $"Eroberung: Delta gehört jetzt der Bande ({delta.Owner.Value})");
				return false;
			}
			case 8:
			{
				Check(_m.TestBanditSurgeAlert && _m.TestBanditSurgeText.Contains("erobert"), $"Eroberung: Alarm ({_m.TestBanditSurgeText})");
				Check(hud.TestAlert.Contains("erobert"), $"Eroberung: Alarm sichtbar ({hud.TestAlert})");
				var captured = u.StationsById().FirstOrDefault(st => BanditConquest.IsCaptured(u, st));
				Check(captured is not null, "Eroberung: übernommene Station vorhanden");
				u.Tick += u.Rules.CapitulationCooldownTicks + 1;   // nach der Kapitulationssperre
				if (captured is not null)
					Check(Capitulation.TakerFor(u, captured, u.PlayerActor) == u.PlayerActor, "Eroberung: übernommene Station kapituliert vor dem Spieler (Rückeroberung)");
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Factions);
				hud.CcFactions.TestSelect(_bcBandit);
				hud.Screens.Current?.Refresh();
				return false;
			}
			case 10:
			{
				var line = hud.CcFactions.TestBandits;
				Check(line.Contains("erobert:"), $"Eroberung: Bandenzeile nennt die Eroberung ({line})");
				hud.CcFactions.TestSelect(_bcVictim);
				hud.Screens.Current?.Refresh();
				return false;
			}
			case 12:
			{
				var loss = hud.CcFactions.TestBanditLoss;
				Check(loss.Contains("an Banden verloren"), $"Eroberung: Reich zeigt den Verlust ({loss})");
				DrawnText.Enabled = true;
				if (hud.Screens.Current is Godot.Control sc) { sc.QueueRedraw(); foreach (var n in UiCheck.Visible(sc)) if (n is Godot.Control cc) cc.QueueRedraw(); }
				return false;
			}
			case 14:
			{
				CheckTexts(hud, "Eroberung: Fraktionen-Detail");
				DrawnText.Enabled = false;
				_m.TestCloseCommand();
				return true;
			}
		}
		return false;
	}
}
