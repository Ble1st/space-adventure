using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufen 351/352. 351 „Polizeijagd“: neues Spiel (Regeln der Standardwelt), der Spieler wird bei einer Fraktion gesucht und springt durch ein echtes Gate in
/// deren Sektor; die Streifen sind schwächer als der Verband nötig wäre → sie rufen Verstärkung statt anzugreifen; dann stehen genug Streifen bereit → Warnung und
/// Festnahme-Gefecht. 352 „Großschiffe kreisen nicht“: zwei Bollwerke im Spielersektor halten Stellung und wechseln den Abstand (Netto-Umläufe, Abstandsband, Pendeln).
/// </summary>
public partial class SelfTest
{
	readonly List<SimEvent> _phEvents = new();
	SectorId _phSector;
	FactionId _phFaction;
	int _phStrongAt = -1;
	bool _phHooked;

	bool PolizeijagdStage(int f)
	{
		var u = _m.Session.U;
		switch (f)
		{
			case 1: _m.TestNewRules = true; _m.TestMenu("new:fighter"); return false;
			case 8:
			{
				_m.TestNewRules = false;
				if (_m.TestDocked) _m.TestUndock();
				return false;
			}
			case 30:
			{
				Check(u.Rules.PoliceHunt && u.Rules.FleeHoldTicks > 0, "Polizeijagd: Schalter und Fluchtfrist in der Standardwelt an");
				var home = u.Sectors[u.PlayerSector];
				GateId gate = default; SectorId target = default;
				foreach (var g in home.Gates.OrderBy(x => x.Value))
				{
					var far = u.Gates[u.Gates[g].Target].Sector;
					if (u.Sectors.TryGetValue(far, out var fs) && u.IsNpcFaction(fs.Owner) && SecuritySystem.PoliceOf(u, fs.Owner).Count() >= 2) { gate = g; target = far; break; }
				}
				Check(target.Value != 0, "Polizeijagd: Nachbarsektor mit Polizei gefunden");
				if (target.Value == 0) return true;
				_phSector = target; _phFaction = u.Sectors[target].Owner;
				Wanted.Report(u, u.PlayerActor, _phFaction, "assault");
				Check(Wanted.LevelOf(u, u.PlayerActor, _phFaction) >= u.Rules.PoliceHuntMinLevel, "Polizeijagd: Spieler wird gesucht");
				if (!_phHooked) { u.Events.Raised += ev => { if (ev is EncounterWarning or PoliceMustered or EncounterStarted or EncounterEscaped) _phEvents.Add(ev); }; _phHooked = true; }
				_phEvents.Clear();
				Check(_m.TestJumpThrough(gate), "Polizeijagd: Sprung durch das Gate in den Sektor der gesuchten Fraktion");
				return false;
			}
			case 45:
			{
				// Die Polizei dieser Fraktion: eine Streife nahe beim Spieler, die zweite im selben Sektor außerhalb der Reichweite, der Rest weit weg im Nachbarsektor.
				// Der Faktor ist so gewählt, dass eine Streife allein nicht reicht, zwei zusammen schon → erst Verstärkung rufen, dann angreifen.
				var me = u.Ships[u.PlayerShip];
				var police = SecuritySystem.PoliceOf(u, _phFaction).OrderBy(s => s.Id.Value).ToList();
				for (int i = 0; i < police.Count; i++)
				{
					var s = police[i];
					if (s.Command is not null) Commands.Cancel(u, s);
					if (Squadrons.Get(u, s) is { } sq) Squadrons.Disband(u, sq);
					if (s.Transit is not null) u.FinishTransit(s);
					s.DutySector = _phSector;
					if (s.Sector != _phSector) u.MoveShip(s, _phSector);
					s.DockedAt = default;
					float range = Mathf.Max(300f, u.Rules.PoliceResponseRange);
					s.Position = i == 0 ? CombatSpace.Clear(u, _phSector, me.Position + new Vec2(80f, 0f))
						: CombatSpace.Clear(u, _phSector, me.Position + new Vec2(-range * 1.3f, 40f * i));
				}
				float s0 = CombatRules.Strength(police[0]), sm = PoliceHunt.PlayerSide(u, me);
				u.Rules.PoliceHuntStrengthRatio = 1.5f * s0 / sm;
				var plan = PoliceHunt.Assess(u, me, u.Sectors[_phSector]);
				GD.Print($"Polizeijagd: Streifen {police.Count}, in Reichweite {plan.Ready.Count}, herbeizurufen {plan.Coming.Count}, nötig {plan.Need:0.0}, vorhanden {plan.Have:0.0} (in Reichweite {plan.ReadyStrength:0.0}), Spielerseite {sm:0.0}");
				Check(plan.Ready.Count >= 1 && !plan.Attack && plan.Enough, "Polizeijagd: Ausgangslage — Streife in Reichweite zu schwach, alle zusammen genug");
				_phEvents.Clear();
				return false;
			}
			case 3400:
			{
				var me = u.Ships[u.PlayerShip];
				GD.Print($"Polizeijagd: Ereignisse {string.Join(" | ", _phEvents.Select(e => e.GetType().Name))}");
				int iMuster = _phEvents.FindIndex(e => e is PoliceMustered), iWarn = _phEvents.FindIndex(e => e is EncounterWarning { Kind: EncounterKind.Intercept });
				Check(iMuster >= 0, "Polizeijagd: zu schwache Streife ruft Verstärkung");
				Check(iWarn > iMuster, "Polizeijagd: Warnung erst nach dem Zusammenrufen (Angriff nur mit überlegenem Verband)");
				var fight = u.Fights.Of(me.Id);
				bool arrest = fight is { Cause: EncounterCause.Arrest } || _phEvents.Any(e => e is EncounterStarted { Cause: EncounterCause.Arrest });
				Check(arrest, "Polizeijagd: Festnahme-Gefecht gegen den gesuchten Spieler");
				if (fight is not null) Check(fight.Participants.Count(p => p.Side == 0) >= 2, $"Polizeijagd: der Verband greift an ({fight.Participants.Count(p => p.Side == 0)} Streifen)");
				return true;
			}
		}
		return false;
	}

	// ───────── Stufe 352: Großschiffe kreisen nicht ─────────

	ShipId _gsA, _gsB;
	Encounter? _gsE;
	long _gsTick = -1;
	float _gsAngle, _gsPrevAng = float.NaN, _gsMin = float.MaxValue, _gsMax;
	int _gsTicks, _gsGlide;

	bool GrossschiffStage(int f)
	{
		var u = _m.Session.U;
		if (_gsE is not null && f > 30 && _gsE.Of(_gsA) is { Active: true } pa && _gsE.Of(_gsB) is { Active: true } pb && u.Tick != _gsTick)
		{
			_gsTick = u.Tick; _gsTicks++;
			if (pa.Run == RunPhase.Glide) _gsGlide++;
			var rel = pa.Pos - pb.Pos;
			float ang = Mathf.Atan2(rel.Y, rel.X), d = rel.Length;
			if (!float.IsNaN(_gsPrevAng)) _gsAngle += Mathf.Wrap(ang - _gsPrevAng, -Mathf.Pi, Mathf.Pi);
			_gsPrevAng = ang;
			_gsMin = Mathf.Min(_gsMin, d); _gsMax = Mathf.Max(_gsMax, d);
		}
		switch (f)
		{
			case 1: _m.TestNewRules = true; _m.TestMenu("new:war"); return false;
			case 8:
			{
				_m.TestNewRules = false;
				if (_m.TestDocked) _m.TestUndock();
				u.Rules.PlayerRaids = false;
				return false;
			}
			case 30:
			{
				var me = u.Ships[u.PlayerShip];
				var cop0 = u.ShipsById().First(ThreatMap.IsPolice);
				var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
				var a = WorldBuilder.NewShip(u, u.NewShipId(), cop0.Role, cop0.Owner, u.PlayerSector, 0f, 0f, "bastion"); u.AddShip(a);
				var b = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, u.PlayerSector, 0f, 0f, "bastion"); u.AddShip(b);
				float h = _m.TestHeadingRad;
				var away = new Vec2(Mathf.Cos(h + 2f), -Mathf.Sin(h + 2f));
				a.Position = CombatSpace.Clear(u, u.PlayerSector, me.Position + away * 400f); a.DockedAt = default;
				b.Position = CombatSpace.Clear(u, u.PlayerSector, a.Position + away * 160f); b.DockedAt = default;
				_gsA = a.Id; _gsB = b.Id;
				_gsE = Engage.StartIntercept(u, a, b);
				Check(_gsE.Spatial, "Großschiffe: Gefecht im Spielersektor räumlich");
				return false;
			}
			case 1800:
			{
				float turns = Mathf.Abs(_gsAngle) / Mathf.Tau;
				GD.Print($"Großschiffe: {_gsTicks} Ticks, netto {turns:0.00} Umläufe, Abstand {_gsMin:0}–{_gsMax:0} m, Pendeln {_gsGlide}/{_gsTicks}");
				Check(_gsTicks >= 60, $"Großschiffe: Gefecht lief lang genug ({_gsTicks} Ticks)");
				Check(turns < 0.5f, $"Großschiffe: kein Kreisen ({turns:0.00} Netto-Umläufe)");
				Check(_gsGlide > _gsTicks / 2, $"Großschiffe: halten Stellung ({_gsGlide} von {_gsTicks} Ticks)");
				Check(_gsMax - _gsMin > 25f, $"Großschiffe: Abstand wechselt ({_gsMin:0}–{_gsMax:0} m)");
				return true;
			}
		}
		return false;
	}
}
