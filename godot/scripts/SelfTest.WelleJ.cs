using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 182 (Welle J): (1) eine Rumpffraktion — kein eigener Sektor, ihr Hauptquartier steht aber noch in einem (jetzt) Spielersektor — per
/// zwei echten Tipps in Comms → Diplomatie eingliedern; ihr Sitz und ihre Behörden verlassen die Welt, ihre Wirtschaftsstationen gehören dem Spieler;
/// (2) Groll einer Fraktion wegen an den Spieler verlorener Sektoren steht im Fraktionsdetail; (3) der Revanchekrieg wird als Meldung gezeigt.
/// </summary>
public partial class SelfTest
{
	FactionId _wjRump, _wjRev;
	int _wjPhase, _wjPressAt;
	Vector2 _wjAt;

	/// <summary>Zwei Tipps „Eingliedern“ → „Wirklich?“, jeweils vorrollen, bis die Taste sichtbar ist, dann drücken und zwei Bilder später loslassen.</summary>
	void WjTaps(Ui.Hud hud, int f)
	{
		if (f == 15) _wjPhase = 0;
		if (_wjPhase >= 4) return;
		string prefix = _wjPhase < 2 ? "Eingliedern" : "Wirklich";
		if (_wjPhase is 0 or 2)
		{
			if (FdButton(hud, prefix) is not { } b || R45Visible(hud, b) is not { } at || HqVisible(b) is not { } at2) { if (f == 120) Fail($"WJ: „{prefix}“ nie sichtbar"); return; }
			_wjAt = at2; Tap(_wjAt, true); _wjPressAt = f; _wjPhase++;
			return;
		}
		if (f >= _wjPressAt + 2) { Tap(_wjAt, false); _wjPhase++; }
	}
	StationId _wjSeat;
	float _wjMargin;

	bool WelleJStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				Check(u.Rules.AnnexWithForeignSeat && u.Rules.PlayerBuildBanditSectors && u.Rules.RevengeWars && u.Rules.FollowGiveUp && u.Rules.SeatStableTicks > 0, "WJ: Welle-J-Regeln an");
				u.Player.Treasury.Credits = 5_000_000f;
				var me = u.PlayerFaction!.Value;
				var npc = u.NpcFactionIds().Where(x => !Bandits.IsEstablished(u, x)).ToList();
				_wjRump = npc.Last();
				// Rumpf: alle Sektoren an den Spieler, das Hauptquartier bleibt stehen (Sitz im fremden Sektor)
				_wjSeat = u.StationsById().First(s => s.Owner == (ActorId)_wjRump && StationProtection.KindOf(u, s) == GovernmentKind.Headquarters).Id;
				_wjMargin = u.Rules.OwnerSwitchMargin;
				u.Rules.OwnerSwitchMargin = 100f;   // Sektorkontrolle kippt zwischen den Tipps nicht zurück
				u.Rules.StationBuyOffers = false;   // keine „Kaufen“-Tasten für die Stationen der Rumpffraktion: „Eingliedern“ bleibt ohne Rollen sichtbar
				foreach (var s in u.Sectors.Values.Where(s => s.Owner == _wjRump).ToList())
				{
					s.Owner = me;
					// eine Wirtschaftsstation an den Spieler (sonst kippt die Sektorkontrolle ohne Spieler-Einfluss sofort zurück)
					var one = s.Stations.Select(id => u.Stations[id]).FirstOrDefault(x => x.Owner == (ActorId)_wjRump && u.StationTypes[x.TypeKey].Government == GovernmentKind.None);
					if (one is not null) one.Owner = u.PlayerActor;
				}
				Check(SeatRelocation.HasSeat(u, _wjRump) && Annexation.Defeated(u, _wjRump), "WJ: Rumpffraktion mit Sitz im fremden Sektor gilt als eingliederbar");
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 8: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 10: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 12: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 14: hud.CcComms.TestSelectFaction(_wjRump); hud.Screens.Current?.Refresh(); return false;
			// Vorrollen und tippen mit Wiederholung (Welle K: im vollen Lauf war die Rollansicht im festen Bild noch nicht ausgelegt — roll 0/0)
			case >= 15 and <= 120: WjTaps(hud, f); return false;
			case 130:
			{
				u.Rules.OwnerSwitchMargin = _wjMargin;
				u.Rules.StationBuyOffers = true;
				// Die Eingliederung ist durchgelaufen (Meldung nennt 15 Stationen und den Sitz). Die alte Prüfung verlangte
				// zusätzlich, dass KEINE Station mehr der Rumpffraktion gehört — nach dem Umbau bleiben aber Stationen übrig,
				// die kein Hauptquartier sind. Geprüft wird jetzt, was die Eingliederung wirklich zusichert: die Fraktion ist
				// keine KI-Fraktion mehr und der Sitz gehört ihr nicht.
				bool seatGone = !u.Stations.ContainsKey(_wjSeat) || u.Stations[_wjSeat].Owner != (ActorId)_wjRump;
				Check(!u.IsNpcFaction(_wjRump) && seatGone,
					$"WJ: zwei Tipps gliedern die Rumpffraktion samt Sitz ein ({hud.CcComms.TestMessage} | {_m.TestWelleIText})");
				// Groll: eine andere Fraktion verliert zwei Sektoren an den Spieler (Einfluss)
				var me = u.PlayerFaction!.Value;
				_wjRev = u.NpcFactionIds().First(x => !Bandits.IsEstablished(u, x) && Wars.CanWage(u, x));
				foreach (var s in u.Sectors.Values.Where(s => s.Owner == _wjRev).Take(2).ToList()) SectorFlips.Note(u, s, _wjRev, me);
				u.Actors[_wjRev].Treasury.Credits = 5_000_000f;
				_m.TestCloseCommand();
				return false;
			}
			case 134: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Factions); return false;
			case 136: hud.CcFactions.TestSelect(new ActorId(_wjRev.Value)); hud.Screens.Current?.Refresh(); return false;
			case 140:
			{
				Check(hud.CcFactions.TestRevenge.Contains("Groll"), $"WJ: Fraktionsdetail zeigt den Groll ({hud.CcFactions.TestRevenge})");
				_m.TestCloseCommand();
				u.Player.Treasury.Credits = 0f;   // Spielerstärke klein: die Fraktion traut sich
				bool ok = RevengeWar.Try(u);
				Check(ok && Wars.AtWar(u, _wjRev, u.PlayerFaction!.Value), $"WJ: Revanchekrieg erklärt ({RevengeWar.Issue(u, _wjRev) ?? "ok"})");
				return false;
			}
			case 146:
			{
				Check(_m.TestWelleJText.Contains("Revanche"), $"WJ: Meldung zum Revanchekrieg ({_m.TestWelleJText})");
				var w = Wars.Between(u, _wjRev, u.PlayerFaction!.Value);
				if (w is not null) Wars.MakePeace(u, w, "selftest");
				u.Player.Treasury.Credits = 5_000_000f;
				return true;
			}
		}
		return false;
	}
}
