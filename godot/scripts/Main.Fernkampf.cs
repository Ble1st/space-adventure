using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Ui;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Fernkampf-Ansicht (AP 2, docs/UI.md „Fernkampf-Ansicht“): Zielpfeil mit Entfernung und Trefferchance, Pfeilgruppe weiterer Gegner, Reichweitenmarken, Randimpuls und
/// verzögerte Einschläge. Nur Anzeige: die Zahlen kommen aus den reinen Core-Funktionen <see cref="FireForecast"/> (ruft <see cref="Hit.Chance"/> wie der Schuss selbst) und
/// <see cref="LongRangeView"/>; hier wird nichts gewürfelt und kein Spielzustand verändert.
/// </summary>
public partial class Main
{
	readonly List<(double At, Action Do)> _delayed = new();

	/// <summary>Selbsttest: gerade vorgemerkte, noch nicht angekommene Einschläge.</summary>
	internal int TestDelayedImpacts => _delayed.Count;

	/// <summary>Einschlag (Funken, Schildschale, Randimpuls) erst, wenn die Spitze des Strahls/der Leuchtspur das Ziel erreicht — kurze Wege sofort.</summary>
	void AtArrival(ShipId shooter, ShipId target, DamageType type, Action effect)
	{
		float speed = type == DamageType.Kinetic ? LongRangeView.TracerSpeed : LongRangeView.BeamSpeed;
		var a = ShipWorld(shooter); var b = ShipWorld(target);
		float delay = a is { } pa && b is { } pb ? LongRangeView.TravelSeconds((pa - pb).Length(), speed) : 0f;
		if (delay < 0.03f) { effect(); return; }
		_delayed.Add((Time.GetTicksMsec() / 1000.0 + delay, effect));
	}

	void RunDelayed()
	{
		if (_delayed.Count == 0) return;
		double now = Time.GetTicksMsec() / 1000.0;
		for (int i = 0; i < _delayed.Count; i++)
			if (_delayed[i].At <= now) { var fx = _delayed[i].Do; _delayed.RemoveAt(i--); fx(); }
	}

	/// <summary>Randimpuls, falls <paramref name="world"/> außerhalb des freien Felds liegt (Treffer außerhalb des Bildes).</summary>
	void HitPulse(Vector3 world, Color color)
	{
		if (EdgeScreen(world) is not { } p) return;
		var f = FreeFieldPixels();
		if (!f.HasPoint(p)) _hud.EdgePulse(p, color);
	}

	/// <summary>Ziel des Zielpfeils/der Zielkarte als Schiff, sonst Station/Tor — die gleiche Wahl wie beim Feuern.</summary>
	bool ForecastTargetIsSiege => _fight.AtStation || _fight.AtGate;

	/// <summary>Vorschau einer Waffe auf das gewählte Ziel (Schiff, Station oder Tor); null ohne Ziel/Waffe.</summary>
	internal ShotForecast? SlotForecast(int slot)
	{
		if (_session is null || _docked != null) return null;
		var u = _session.U;
		if (_fight.AtStation) return FireForecast.ForSiege(u, PlayerData, slot, SiegeRef.Of(_fight.StationTarget));
		if (_fight.AtGate) return FireForecast.ForSiege(u, PlayerData, slot, SiegeRef.Of(_fight.GateTarget));
		return _fight.Target.Value != 0 ? FireForecast.ForShip(u, PlayerData, slot, _fight.Target) : null;
	}

	/// <summary>Beste Vorschau über alle Waffen (höchste Chance) auf das gewählte Ziel — für Zielpfeil und Zielkarte.</summary>
	internal ShotForecast? TargetForecast()
	{
		if (_session is null || _docked != null) return null;
		ShotForecast? best = null;
		foreach (int slot in SpaceSim.Core.Combat.PlayerGunnery.WeaponSlots(_session.U, PlayerData))
			if (SlotForecast(slot) is { } f && (best is null || f.Chance > best.Value.Chance)) best = f;
		return best;
	}

	/// <summary>Weitere Gegner außerhalb des Bildes (Pfeilgruppe): ohne das gewählte Ziel, nächste zuerst; Beschriftung „Korsar · 412 m“.</summary>
	IReadOnlyList<(Vector2 Screen, string Label)> ThreatEdges()
	{
		var list = new List<(Vector2, string)>();
		if (_session == null || _docked != null) return list;
		var u = _session.U;
		var me = new Vec2(_player.Position.X, _player.Position.Z);
		foreach (var id in SpaceSim.Core.Combat.PlayerCombat.Enemies(u, PlayerData))
		{
			if (id == _fight.Target || !u.Ships.TryGetValue(id, out var s) || ShipWorld(id) is not { } w) continue;
			if (EdgeScreen(w) is not { } p) continue;
			list.Add((p, $"{SpaceSim.Core.Combat.PlayerCombat.Describe(u, s)} · {Vec2.Distance(me, new Vec2(w.X, w.Z)):0} m"));
			if (list.Count >= 6) break;
		}
		return list;
	}

	/// <summary>
	/// Reichweitenmarken: für die Waffe mit der größten Reichweite ein Ringbogen um das Schiff in Richtung des Ziels — wirksam (Chance ≥ 60 %, grün) und maximal (gelb),
	/// bis zum Bildrand; ohne Ziel keine Marken (kein Dauerrauschen).
	/// </summary>
	IReadOnlyList<RangeArcView> RangeArcMarks()
	{
		var list = new List<RangeArcView>();
		if (_session == null || _docked != null || _cam is null || !IsInstanceValid(_cam) || !_cam.IsInsideTree()) return list;
		var u = _session.U;
		Vec2 targetPos; TargetProfile prof; float radius = 0f;
		if (_fight.AtStation && SiegeTargets.Resolve(u, SiegeRef.Of(_fight.StationTarget)) is { } sst) { targetPos = sst.Position; prof = sst.Profile; radius = sst.Radius; }
		else if (_fight.AtGate && SiegeTargets.Resolve(u, SiegeRef.Of(_fight.GateTarget)) is { } sgt) { targetPos = sgt.Position; prof = sgt.Profile; radius = sgt.Radius; }
		else if (_fight.Target.Value != 0 && u.Ships.TryGetValue(_fight.Target, out var victim) && SpaceSim.Core.Combat.PlayerCombat.IsHostile(u, PlayerData, victim.Id)
			&& SpaceSim.Core.Combat.PlayerCombat.PositionOf(u, victim.Id) is { } tp)
		{ targetPos = tp.Pos; prof = FireForecast.ProfileOf(u, victim, tp.Speed); }
		else return list;
		// die Waffe mit der größten Reichweite gibt die Marken (Kampfwaffen mit Reichweite > 0)
		float best = 0f; int bestSlot = -1;
		foreach (int slot in SpaceSim.Core.Combat.PlayerGunnery.WeaponSlots(u, PlayerData))
			if (SpaceSim.Core.Combat.Gunnery.WeaponAt(u, PlayerData, slot) is { } m && m.Stat("range") > best) { best = m.Stat("range"); bestSlot = slot; }
		if (bestSlot < 0) return list;
		float eff = FireForecast.EffectiveRangeOf(u, PlayerData, bestSlot, prof);
		var me = new Vector2(_player.Position.X, _player.Position.Z);
		var toT = new Vector2(targetPos.X, targetPos.Y) - me;
		float centerDeg = toT.LengthSquared() < 1f ? Mathf.RadToDeg(Mathf.Atan2(-Mathf.Cos(_player.Heading), -Mathf.Sin(_player.Heading))) : Mathf.RadToDeg(Mathf.Atan2(toT.Y, toT.X));
		var vs = GetViewport().GetVisibleRect().Size;
		var screen = new Rect2(Vector2.Zero, vs);
		void Add(float range, Color col, string label)
		{
			float r = range + radius;
			if (range < 12f) return;
			var pts = new List<Vector2>();
			for (int i = 0; i <= 40; i++)
			{
				float a = Mathf.DegToRad(centerDeg - 40f + 80f * i / 40f);
				var w = new Vector3(me.X + Mathf.Cos(a) * r, 0f, me.Y + Mathf.Sin(a) * r);
				if (_cam.IsPositionBehind(w)) continue;
				var sp = _cam.UnprojectPosition(w);
				if (screen.HasPoint(sp)) pts.Add(sp);
			}
			if (pts.Count >= 2) list.Add(new RangeArcView(pts, col, label));
		}
		if (eff > 12f && eff < best - 12f) Add(eff, UiKit.Green, $"{eff:0} m wirksam");
		Add(best, new Color(1f, 0.85f, 0.25f), $"{best:0} m max");
		return list;
	}
}
