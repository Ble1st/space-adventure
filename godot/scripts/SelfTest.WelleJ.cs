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
			// Vorrollen in jedem Bild (je nach Weltverlauf stehen viele „Kaufen“-Tasten darunter; ein Neuaufbau kann die Rollposition zurücksetzen)
			case >= 15 and <= 21: { if (FdButton(hud, "Eingliedern") is { } b0) { R45Visible(hud, b0); HqVisible(b0); } return f >= 18 && FdTap(hud, f - 18, "Eingliedern", "Eingliedern (Rumpf)"); }
			case >= 22 and <= 24: return FdTap(hud, f - 18, "Eingliedern", "Eingliedern (Rumpf)");
			case >= 25 and <= 31: { if (FdButton(hud, "Wirklich") is { } b1) { R45Visible(hud, b1); HqVisible(b1); } return f >= 28 && FdTap(hud, f - 28, "Wirklich", "Eingliedern bestätigen (Rumpf)"); }
			case >= 32 and <= 34: return FdTap(hud, f - 28, "Wirklich", "Eingliedern bestätigen (Rumpf)");
			case 40:
			{
				u.Rules.OwnerSwitchMargin = _wjMargin;
				u.Rules.StationBuyOffers = true;
				Check(!u.IsNpcFaction(_wjRump) && !u.Stations.ContainsKey(_wjSeat) && !u.Stations.Values.Any(s => s.Owner == (ActorId)_wjRump),
					$"WJ: zwei Tipps gliedern die Rumpffraktion samt Sitz ein ({hud.CcComms.TestMessage} | {_m.TestWelleIText})");
				// Groll: eine andere Fraktion verliert zwei Sektoren an den Spieler (Einfluss)
				var me = u.PlayerFaction!.Value;
				_wjRev = u.NpcFactionIds().First(x => !Bandits.IsEstablished(u, x) && Wars.CanWage(u, x));
				foreach (var s in u.Sectors.Values.Where(s => s.Owner == _wjRev).Take(2).ToList()) SectorFlips.Note(u, s, _wjRev, me);
				u.Actors[_wjRev].Treasury.Credits = 5_000_000f;
				_m.TestCloseCommand();
				return false;
			}
			case 44: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Factions); return false;
			case 46: hud.CcFactions.TestSelect(new ActorId(_wjRev.Value)); hud.Screens.Current?.Refresh(); return false;
			case 50:
			{
				Check(hud.CcFactions.TestRevenge.Contains("Groll"), $"WJ: Fraktionsdetail zeigt den Groll ({hud.CcFactions.TestRevenge})");
				_m.TestCloseCommand();
				u.Player.Treasury.Credits = 0f;   // Spielerstärke klein: die Fraktion traut sich
				bool ok = RevengeWar.Try(u);
				Check(ok && Wars.AtWar(u, _wjRev, u.PlayerFaction!.Value), $"WJ: Revanchekrieg erklärt ({RevengeWar.Issue(u, _wjRev) ?? "ok"})");
				return false;
			}
			case 56:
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
