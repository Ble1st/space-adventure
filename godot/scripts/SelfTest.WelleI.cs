using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 181 (Welle I): (1) eine besiegte Fraktion (kein Sektor, kein Sitz) per zwei echten Tipps in Comms → Diplomatie eingliedern — ihre
/// Wirtschaftsstationen gehören dem Spieler, sie ist keine KI-Fraktion mehr; (2) eine NPC-Station in einem eigenen Sektor per zwei Tipps kaufen; (3) ein
/// erobertes Hauptquartier per zwei Tipps in „Meine Fraktion“ in eine Sektor-Behörde umwidmen.
/// </summary>
public partial class SelfTest
{
	FactionId _wiDefeated, _wiSeller;
	StationId _wiBuy, _wiHq;
	Vector2 _wiAt;
	float _wiMargin;

	bool WelleIStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
			{
				Check(u.Rules.AnnexDefeated && u.Rules.StationBuyOffers && u.Rules.HqConvert && u.Rules.SeatRelocationStrict, "WI: Eingliedern, Stationskauf, Umwidmen und strenger Not-Sitz an");
				u.Player.Treasury.Credits = 5_000_000f;
				var me = u.PlayerFaction!.Value;
				var npc = u.NpcFactionIds().Where(x => !Bandits.IsEstablished(u, x)).ToList();
				_wiDefeated = npc.Last();
				// besiegt: Sitz weg, Sektoren gehören dem Spieler
				var hq = u.StationsById().First(s => s.Owner == (ActorId)_wiDefeated && StationProtection.KindOf(u, s) == GovernmentKind.Headquarters);
				Departures.RemoveStation(u, hq, DepartureReason.Destroyed, "selftest");
				// je Sektor eine Station an den Spieler und ein großer Wechselvorsprung, damit die Sektorkontrolle zwischen den Tipps nicht zurückkippt
				_wiMargin = u.Rules.OwnerSwitchMargin;
				u.Rules.OwnerSwitchMargin = 100f;
				foreach (var s in u.Sectors.Values.Where(s => s.Owner == _wiDefeated).ToList())
				{
					s.Owner = me;
					var one = s.Stations.Select(id => u.Stations[id]).FirstOrDefault(x => x.Owner == (ActorId)_wiDefeated && u.StationTypes[x.TypeKey].Government == GovernmentKind.None);
					if (one is not null) one.Owner = u.PlayerActor;
				}
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 8: _m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms); hud.Screens.Current?.Refresh(); return false;
			case 10: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 12: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 14: hud.CcComms.TestSelectFaction(_wiDefeated); hud.Screens.Current?.Refresh(); return false;
			case >= 18 and <= 24: return FdTap(hud, f - 18, "Eingliedern", "Eingliedern");
			case >= 28 and <= 34: return FdTap(hud, f - 28, "Wirklich", "Eingliedern bestätigen");
			case 40:
			{
				u.Rules.OwnerSwitchMargin = _wiMargin;
				Check(!u.IsNpcFaction(_wiDefeated) && !u.Stations.Values.Any(s => s.Owner == (ActorId)_wiDefeated),
					$"WI: zwei Tipps gliedern die besiegte Fraktion ein ({hud.CcComms.TestMessage} | {_m.TestWelleIText})");
				Check(u.Stations.Values.Count(s => s.Owner == u.PlayerActor) > 0, "WI: ihre Wirtschaftsstationen gehören dir");
				// Stationskauf: eine Station einer anderen Fraktion in einem eigenen Sektor, Beziehung freundlich
				var me = u.PlayerFaction!.Value;
				_wiSeller = u.NpcFactionIds().First(x => !Bandits.IsEstablished(u, x));
				var st = u.StationsById().First(s => s.Owner == (ActorId)_wiSeller && !s.IsBuildSite && u.StationTypes[s.TypeKey].Government == GovernmentKind.None && !u.StationTypes[s.TypeKey].Hideout);
				_wiBuy = st.Id;
				u.Sectors[st.Sector].Owner = me;
				Relations.Set(u, (ActorId)_wiSeller, u.PlayerActor, 0.6f);
				hud.CcComms.TestSelectFaction(_wiSeller);
				hud.Screens.Current?.Refresh();
				return false;
			}
			case >= 44 and <= 50: return FdTap(hud, f - 44, "Kaufen –", "Station kaufen");
			case >= 54 and <= 60: return FdTap(hud, f - 54, "Wirklich", "Kauf bestätigen");
			case 66:
			{
				Check(u.Stations[_wiBuy].Owner == u.PlayerActor, $"WI: zwei Tipps kaufen die Station ({hud.CcComms.TestMessage})");
				// erobertes Hauptquartier einer verbliebenen Fraktion
				var hq = u.StationsById().First(s => s.Owner == (ActorId)_wiSeller && StationProtection.KindOf(u, s) == GovernmentKind.Headquarters);
				_wiHq = hq.Id;
				Capitulation.Capitulate(u, hq, u.PlayerActor, u.PlayerActor);
				_m.TestCloseCommand();
				return false;
			}
			case 70: _m.TestOpenCcArea(Ui.Screens.CommandAreas.MyFaction); hud.Screens.Current?.Refresh(); return false;
			case >= 74 and <= 90: return TapTwice(f, 74, "In Sektor-Behörde umwidmen", ref _wiAt);
			case 96:
			{
				var st = u.Stations[_wiHq];
				Check(StationProtection.KindOf(u, st) == GovernmentKind.SectorHq && st.Owner == u.PlayerActor,
					$"WI: zwei Tipps widmen das eroberte Hauptquartier zur Sektor-Behörde um ({hud.CcMyFaction.TestPolicyMessage})");
				_m.TestCloseCommand();
				return true;
			}
		}
		return false;
	}
}
