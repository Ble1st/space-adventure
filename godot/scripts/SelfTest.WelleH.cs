using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 179 (Welle H): (1) eine Spende per echtem Tipp in Comms → Diplomatie hebt die Beziehung über die erste Sperrschwelle (samt Rückweg-Spanne),
/// und ein umkämpfter Sektor zieht danach je Beziehungsschritt höchstens den Tagesdeckel ab; (2) Alarm für eine belagerte eigene Behörde: die große Meldung
/// nennt Station und Sektor, ein echter Tipp auf „✕“ schließt sie.
/// </summary>
public partial class SelfTest
{
	FactionId _whF;
	float _whRel;
	StationId _whHq;

	bool WelleHStage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef;
		switch (f)
		{
			case 1: _m.TestMenu("new:trader"); return false;
			case 6:
				Check(u.Rules.PlayerContestLossPerDay > 0f && u.Rules.PlayerTransitRight && u.Rules.PlayerStationAlarm, "WH: Contest-Deckel, Durchgangsrecht und Behördenalarm in der Standardwelt an");
				u.Player.Treasury.Credits = 50_000f;
				_whF = u.NpcFactionIds()[0];
				// knapp unter der Rückweg-Spanne der ersten Sperrschwelle (Schwelle + Spanne)
				_whRel = u.Rules.LockThresholds[0] + u.Rules.LockHysteresis - 0.06f;
				Relations.Set(u, _whF, u.PlayerFaction!.Value, _whRel); Relations.Set(u, u.PlayerFaction.Value, _whF, _whRel);
				_m.TestCloseCommand();
				if (_m.TestDocked) _m.TestUndock();
				return false;
			case 8:
				_m.TestOpenCcArea(Ui.Screens.CommandAreas.Comms);
				hud.Screens.Current?.Refresh();
				return false;
			case 10: PressButton(hud.CcComms, "Diplomatie", true); return false;
			case 12: PressButton(hud.CcComms, "Diplomatie", false); hud.Screens.Current?.Refresh(); return false;
			case 14: hud.CcComms.TestSelectFaction(_whF); hud.Screens.Current?.Refresh(); return false;
			case >= 18 and <= 24: return FdTap(hud, f - 18, "Spende 5000", "Spende");
			case 28:
			{
				hud.Screens.Current?.Refresh();
				float rel = Relations.Effective(u, _whF, u.PlayerFaction!.Value);
				float lift = u.Rules.LockThresholds[0] + u.Rules.LockHysteresis;
				Check(rel > lift, $"WH: Spende hebt die Beziehung über die Sperrschwelle ({_whRel:0.00} → {rel:0.00}, Schwelle {lift:0.00}; {hud.CcComms.TestMessage})");
				// ein umkämpfter Sektor gegen diese Fraktion: je Beziehungsschritt höchstens der Tagesdeckel (vorher 0,02 je Sektor und Schritt)
				var me = u.PlayerFaction.Value;
				var sec = u.Sectors.Values.First(s => s.Owner == _whF);
				sec.Contested = true; sec.Influence[me] = 0.4f; sec.Influence[_whF] = 0.6f;
				float before = Relations.Effective(u, _whF, u.PlayerActor);
				FactionPolicySystem.StepRelations(u);
				float loss = before - Relations.Effective(u, _whF, u.PlayerActor);
				float cap = u.Rules.PlayerContestLossPerDay * u.Rules.RelationStepTicks / u.Rules.DayTicks;
				Check(loss > 0f && loss <= cap + 1e-4f, $"WH: umkämpfter Sektor kostet je Schritt höchstens den Tagesdeckel ({loss:0.0000} ≤ {cap:0.0000})");
				_m.TestCloseCommand();
				// eigene Behörde (Sektor-HQ Beta) unter Belagerung durch ein KI-Kriegsschiff im Krieg
				var hq = u.StationsById().First(s => s.TypeKey == "sector_hq" && u.Sectors[s.Sector].Name.Contains("Beta"));
				hq.Owner = u.PlayerActor; _whHq = hq.Id;
				var enemy = u.NpcFactionIds().First(x => x != _whF && !Bandits.IsEstablished(u, x));
				u.Wars.Add(new War { A = enemy, B = me, Since = u.Tick });
				var m = u.ShipModels["bastion"];
				var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
				var att = SpaceSim.Core.Simulation.ShipPurchase.Create(u, u.NewShipId(), m.Key, u.ShipClasses[m.ClassKey].Slots, m.Fit, ShipRole.Warship, Controller.Ai, new ActorId(enemy.Value), yard, 0f);
				u.AddShip(att); att.RecomputeStats(u);
				att.Command = new AssaultCommand(hq.Sector, hq.Id);
				Siege.Start(u, att, hq);
				return false;
			}
			case 32:
			{
				var hq = u.Stations[_whHq];
				string sec = u.Sectors[hq.Sector].Name;
				Check(hud.TestAlert.Contains(hq.Name) && hud.TestAlert.Contains(sec) && _m.LastStationAlarm.Contains("deine Behörde"),
					$"WH: große Meldung bei belagerter Behörde nennt Station und Ort („{hud.TestAlert}“)");
				Tap(hud.TestAlertCloseCenter, true);
				return false;
			}
			case 34: Tap(hud.TestAlertCloseCenter, false); return false;
			case 37:
				Check(hud.TestAlert == "", "WH: „✕“ schließt die Alarmmeldung");
				return true;
		}
		return false;
	}
}
