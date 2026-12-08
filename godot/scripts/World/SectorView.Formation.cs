using System.Collections.Generic;
using Godot;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure.World;

/// <summary>
/// Verbandsrunde (Handytest: „Bei Verband drehen des eigenen Schiffs zieht alle Verbandschiffe einfach mit“): Begleiter eines Verbands, den der Spieler führt,
/// fliegen mit eigener Geschwindigkeit und Wendigkeit zu ihren Formationsplätzen (Core: <see cref="FormationFollow"/>), statt starr mit der Blickrichtung zu
/// schwenken. Der Formationsbezug dreht langsam nach. Reine Darstellung — die Simulation kennt die Formation ohnehin nicht.
/// </summary>
public partial class SectorView
{
	readonly Dictionary<ShipId, FollowerState> _follow = new();
	readonly List<Vec2> _followPlaced = new();
	Vec2 _formHeading;

	/// <summary>Formationsbezug für dieses Bild: dreht mit <see cref="FormationFollow.SlotTurnRate"/> zur Blickrichtung des Spielers.</summary>
	Vec2? FormationHeading(Vec2? playerHeading, float delta)
	{
		_followPlaced.Clear();
		if (playerHeading is not { } ph) return null;
		_formHeading = FormationFollow.StepHeading(_formHeading, ph, delta);
		return _formHeading;
	}

	/// <summary>Begleiter eines Verbands, den das aktive Spielerschiff führt (Person an Bord)?</summary>
	static bool FollowsPlayer(Universe u, Ship? ship, out Squadron? sq)
	{
		sq = null;
		return ship is not null && !u.PlayerOnFoot && ship.Id != u.PlayerShip && u.Squadrons.TryGetValue(ship.Squadron, out sq) && sq.Leader == u.PlayerShip;
	}

	/// <summary>Ein Bild eines Begleiters: geglättete Position (Welt) und Blickrichtung; <paramref name="moving"/> = in Fahrt (Triebwerk).</summary>
	Vector3 FollowStep(Universe u, Squadron sq, ShipId id, Vec2 coreTarget, Vector3 player, float delta, out Vec2 dir, out bool moving)
	{
		float gap = Squadrons.FormationGap(u, sq);
		var leader = new Vec2(player.X, player.Z);
		var st = _follow.TryGetValue(id, out var s0) ? s0 : default;
		var next = FormationFollow.Step(st, coreTarget, _formHeading.Length > 1e-4f ? _formHeading : new Vec2(0, -1), delta, leader, FormationFollow.KeepOut(gap), _followPlaced);
		_follow[id] = next;
		_followPlaced.Add(next.Pos);
		dir = next.Dir;
		moving = next.Vel.Length > 2f;
		return new Vector3(next.Pos.X, 0f, next.Pos.Y);
	}

	/// <summary>Zustände von Begleitern, die nicht mehr angezeigt werden, vergessen.</summary>
	void ForgetFollowers(HashSet<ShipId> seen)
	{
		if (_follow.Count == 0) return;
		List<ShipId>? gone = null;
		foreach (var id in _follow.Keys) if (!seen.Contains(id)) (gone ??= new()).Add(id);
		if (gone is not null) foreach (var id in gone) _follow.Remove(id);
	}

	/// <summary>Selbsttest: angezeigter Zustand eines Begleiters (null = keiner).</summary>
	public FollowerState? TestFollower(ShipId id) => _follow.TryGetValue(id, out var s) ? s : null;
	/// <summary>Selbsttest: aktueller Formationsbezug.</summary>
	public Vec2 TestFormationHeading => _formHeading;
}
