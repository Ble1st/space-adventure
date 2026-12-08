using System.Collections.Generic;
using System.Linq;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Events;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;
using SpaceSim.Core.Weapons;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 99 (Runde 20): Zielwechsel Tor → Schiff → Tor → Station → Tor halten Zielkarte, Angriffstasten und Kontexttaste stimmig; die leere Zielkarte
/// passt; Auto-Mining übernimmt einen bestehenden Anker (kein „Anker fliegt“); nach „Lösen“ mit Bug am Fels wird nicht von selbst neu verankert — die Taste heißt
/// „Ankern“ und setzt die Harpunen wieder.
/// </summary>
public partial class SelfTest
{
	int _r20AnchorWait;
	GateId _r20Gate; StationId _r20Station, _r20Near; ShipId _r20Ship;
	List<SimEvent>? _r20Ev;

	bool Round20Stage(int f)
	{
		var u = _m.Session.U;
		var hud = _m.HudRef.Flight;
		switch (f)
		{
			case 1:
				_m.TestMenu("new:war");
				return false;
			case 5:
			{
				_m.SyncHudForTest();
				Check(hud.TestTargetLineOverflow.Length == 0, $"leere Zielkarte passt ({hud.TestTargetLineOverflow})");
				var me = u.Ships[u.PlayerShip];
				var sector = u.Sectors[u.PlayerSector];
				_r20Gate = sector.Gates.Select(id => u.Gates[id]).OrderBy(g => g.Id.Value).First(g => GateCombat.TypeOf(u, g) is not null).Id;
				_r20Station = u.Stations.Values.First(s => s.Name == "Sektor-HQ Beta").Id;
				var npc = u.ShipsById().FirstOrDefault(s => s.Sector == u.PlayerSector && !s.IsPlayer && s.Transit is null && s.DockedAt.Value == 0 && !u.Fights.IsEngaged(s.Id))
					?? u.ShipsById().First(s => s.Role == ShipRole.Trader && !s.IsPlayer && !u.Fights.IsEngaged(s.Id));
				if (npc.Transit is not null) u.FinishTransit(npc);
				if (npc.Sector != u.PlayerSector) u.MoveShip(npc, u.PlayerSector);
				npc.Position = me.Position + new Vec2(25f, 0f); npc.DockedAt = default; npc.Order = null; npc.NextThinkTick = u.Tick + 100000;
				_r20Ship = npc.Id;
				var gate = u.Gates[_r20Gate];
				string gname = GateCombat.NameOf(u, gate);
				// Tor → Schiff
				_m.TestSelectGate(_r20Gate); _m.SyncHudForTest();
				Check(hud.TestGateAttackVisible, "Tor gewählt: „Tor angreifen“ sichtbar");
				Check(_m.TestSelectShip(_r20Ship), "Schiff als Ziel gültig");
				_m.SyncHudForTest();
				Check(!hud.TestGateAttackVisible && !hud.TestStationAttackVisible && hud.TestTargetName.Contains($"#{_r20Ship.Value}"),
					$"Tor → Schiff: kein „Tor angreifen“, Zielkarte zeigt das Schiff ({hud.TestTargetName}, Tor {hud.TestGateAttackVisible})");
				// Schiff → Tor
				_m.TestSelectGate(_r20Gate); _m.SyncHudForTest();
				Check(_m.TestFight.Target.Value == 0 && hud.TestGateAttackVisible && hud.TestTargetName.Contains("Tor"),
					$"Schiff → Tor: Zielkarte zeigt das Tor, „Tor angreifen“ ({hud.TestTargetName}, {gname})");
				// Tor → Station
				_m.TestSelectStation(_r20Station); _m.SyncHudForTest();
				Check(!hud.TestGateAttackVisible && hud.TestStationAttackVisible && hud.TestTargetName.Contains("Sektor-HQ"),
					$"Tor → Station: „Station angreifen“, kein „Tor angreifen“ ({hud.TestTargetName})");
				// Station → Tor
				_m.TestSelectGate(_r20Gate); _m.SyncHudForTest();
				Check(hud.TestGateAttackVisible && !hud.TestStationAttackVisible && hud.TestTargetName.Contains("Tor"),
					$"Station → Tor: „Tor angreifen“, kein „Station angreifen“ ({hud.TestTargetName})");
				// Kontexttaste (Handy-Test: mit gewähltem Tor blieb „Andocken: <Station>“): am Tor neben einer Station — Station gewählt → Andocken, Tor gewählt → Springen
				// Runde 44: in den vergrößerten Sektoren steht keine Station mehr in Andockreichweite eines Tors (nächstes Paar ~150 m) — die nächste andockbare
				// Station wird für diesen Fall neben das Tor gesetzt (die Stufe endet mit „Neues Spiel“)
				{
					var meShip = u.Ships[u.PlayerShip];   // Kriegstest: Bollwerk (L) — nur Stationen, an denen es andocken darf
					var dockable = u.Stations.Values.Where(s => s.Sector == u.PlayerSector && s.Dockable && !s.IsBuildSite && SpaceSim.Core.Simulation.Docking.Allows(u, s, meShip))
						.OrderBy(s => Vec2.Distance(s.Position, gate.Position)).First();
					var inward = gate.Position.Length > 1f ? (gate.Position * -1f).Normalized() : new Vec2(1f, 0f);
					var side = new Vec2(-inward.Y, inward.X);
					dockable.Position = gate.Position + side * (dockable.Radius + 30f) + inward * 10f;
					_m.TestRebuildView();
				}
				// Runde 44: außerhalb des Sprungradius (10) — 4 m vom Tor sprang das Schiff durch das Tor und prüfte den Fall im Nachbarsektor
				_m.TestTeleportTo(gate.Position + (gate.Position.Length > 1f ? (gate.Position * -1f).Normalized() : new Vec2(1f, 0f)) * 16f);
				return false;
			}
			case 8:
			{
				_m.SyncHudForTest();
				var me = u.Ships[u.PlayerShip];
				var near = u.Stations.Values.Where(s => s.Sector == u.PlayerSector && s.Dockable && SpaceSim.Core.Simulation.Docking.Allows(u, s, me)).OrderBy(s => Vec2.Distance(s.DockPoint(me.Id), me.Position)).First();
				_r20Near = near.Id;
				_m.TestSelectGate(_r20Gate); _m.SyncHudForTest();
				Check(hud.TestContextLabel.Contains("Spring"), $"am Tor mit gewähltem Tor: Springen ({hud.TestContextLabel})");
				// Runde 21 (Prüferhinweis: Fall war zu lax): dieselbe Stelle, die Station neben dem Tor gewählt → „Andocken: <Station>“
				_m.TestSelectStation(near.Id); _m.SyncHudForTest();
				Check(hud.TestContextLabel.Contains("Andock") && hud.TestContextLabel.Contains(near.Name.Split(' ')[0]),
					$"am Tor mit gewählter Station daneben: Andocken ({hud.TestContextLabel}, {near.Name})");
				_m.TestTeleportTo(near.DockPoint(me.Id) + new Vec2(0f, 2f));
				return false;
			}
			case 11:
				_m.SyncHudForTest();
				Check(hud.TestContextLabel.Contains("Andock"), $"an der gewählten Station: Andocken ({hud.TestContextLabel})");
				_m.TestSelectStation(_r20Near); _m.SyncHudForTest();
				Check(!hud.TestGateAttackVisible, $"Station gewählt: kein „Tor angreifen“ ({hud.TestContextLabel})");
				_m.TestMenu("new:anchor");
				return false;
			case 14:
			{
				// Maßstab: nach den vorigen Schritten dieser Stufe (Station/Tor in Beta) stand das Schiff nach „Neues Spiel“ 5 m vor dem Fels statt am Fels
				// (in Stufe 98 mit demselben Startpaket am Fels) — hier geht es um die Übernahme des Ankers: Bug an den nächsten Fels setzen, falls nötig
				var me = u.Ships[u.PlayerShip];
				var rk = u.Sectors[u.PlayerSector].Asteroids.Where(a => a.Minable).OrderBy(a => Vec2.Distance(a.Position, me.Position) - a.Radius).First();
				float edge = Vec2.Distance(rk.Position, me.Position) - rk.Radius;
				Log($"Ankertest Bild {f}: Kante {edge:0.0}, Tempo {_m.Player.Velocity.Length():0.0}, Kontakt {_m.TestContactState}");
				if (edge > ContactMining.ContactRange + ContactMining.BowOffset)
				{
					var dir = (me.Position - rk.Position).Normalized();
					_m.TestTeleportTo(rk.Position + dir * (rk.Radius + 2.6f));
					_m.TestFace(rk.Position);
				}
				return false;
			}
			case 200:
			{
				var me = u.Ships[u.PlayerShip];
				// Maßstab: das Laden der größeren Welt dauert im Prüflauf länger — bis zu 6 s auf den Anker warten (Stufenzähler hält still)
				if (MiningAnchor.State(u, me) != AnchorState.Held && _r20AnchorWait++ < 360) { _stageStart++; return false; }
				var rk = u.Sectors[u.PlayerSector].Asteroids.Where(a => a.Minable).OrderBy(a => Vec2.Distance(a.Position, me.Position) - a.Radius).First();
				Check(MiningAnchor.State(u, me) == AnchorState.Held, $"Ankertest verankert ({me.AnchorRock}, {me.AnchorProgress:0.0}, Kontakt {_m.TestContactState}, Kante {Vec2.Distance(rk.Position, me.Position) - rk.Radius:0.0}, Kurs {_m.Player.Heading:0.00} zu {SpaceSim.Core.Flight.AimAssist.Bearing(me.Position, rk.Position):0.00}, angedockt {me.DockedAt.Value}, Sektor {u.PlayerSector.Value}, Modell {me.ModelKey})");
				_r20Ev = new(); u.Events.Raised += _r20Ev.Add;
				_m.TestStartMining();
				return false;
			}
			case 260:
			{
				var me = u.Ships[u.PlayerShip];
				Check(MiningAnchor.State(u, me) == AnchorState.Held && !_r20Ev!.Any(e => e is AnchorFired af && af.Ship == me.Id || e is AnchorReleased ar && ar.Ship == me.Id) && _m.TestContactState != ContactState.Anchoring,
					$"Auto-Mining übernimmt den bestehenden Anker ({string.Join(",", _r20Ev!.Where(e => e is AnchorFired or AnchorReleased).Select(e => e.ToString()))}, {_m.TestContactState}, {_m.TestMinerStatus})");
				// „Lösen“ (beendet auch Auto-Mining)
				int bay = _m.TestBayKeys.ToList().IndexOf(WeaponBays.Contact.Key);
				_m.TestPressBay(bay);
				return false;
			}
			case 320:   // 1 s später: Bug am Fels, aber kein selbsttätiger Neuanker
			{
				var me = u.Ships[u.PlayerShip];
				_m.SyncHudForTest();
				Check(me.AnchorRock == 0 && !_m.TestMinerEnabled && _m.TestContactState == ContactState.Released,
					$"nach „Lösen“ kein Neuanker ({me.AnchorRock}, {_m.TestContactState})");
				Check(_m.TestBayNames.Contains("Ankern") && _m.TestBayDetails.Contains("gelöst") && hud.TestBayOverflow.Length == 0,
					$"Taste „Ankern“ · „gelöst“ ({string.Join("|", _m.TestBayNames)} / {string.Join("|", _m.TestBayDetails)})");
				_m.TestPressBay(_m.TestBayKeys.ToList().IndexOf(WeaponBays.Contact.Key));
				return false;
			}
			case 560:
			{
				var me = u.Ships[u.PlayerShip];
				Check(MiningAnchor.State(u, me) == AnchorState.Held, $"„Ankern“ setzt die Harpunen neu ({_m.TestContactState})");
				if (_r20Ev is not null) u.Events.Raised -= _r20Ev.Add;
				return true;
			}
		}
		return false;
	}
}
