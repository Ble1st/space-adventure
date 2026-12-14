using System;
using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Events;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Spalter nur in Nahdistanz (docs/SCHIFFE.md „Spalter nur nah“): die Regel (<see cref="EconomyRules.SplitRange"/>) steht im Core
/// (<see cref="AsteroidSplitter.InSplitRange"/>, Spieler und NPC-Brecher gleich); hier die Darstellung — Schachtanzeige „zu weit — näher ran“ und der
/// Spalteffekt aus dem Ereignis <see cref="AsteroidSplit"/> (Strahl vom Werkzeug, Riss-Leuchten, Bersten mit Trümmern, Staub und Ton).
/// </summary>
public partial class Main
{
	/// <summary>Selbsttest: wie oft ein Fels nach dem Spalten geborsten ist (Staub und Ton ausgelöst).</summary>
	public int SplitBurstCount;

	/// <summary>Spalter-Schacht: ist das Ziel in Spaltreichweite (Oberflächenabstand ≤ <see cref="EconomyRules.SplitRange"/>)?</summary>
	bool SplitInRange(Vector2 shipPos, Vec2 rockPos, float rockRadius)
	{
		float d = Vec2.Distance(new Vec2(shipPos.X, shipPos.Y), rockPos) - rockRadius;
		return d <= _session.U.Rules.SplitRange;
	}

	/// <summary>Beginnt die Spaltdarstellung für ein Spaltereignis im Spielersektor.</summary>
	void StartSplitEffect(AsteroidSplit e)
	{
		double now = Time.GetTicksMsec() / 1000.0;
		if (_view.BeginSplit(e.Asteroid, e.Fragments, now) is not { } rock) return;
		var id = e.Ship;
		bool player = id == _session.U.PlayerShip;
		Func<Vector3?> from = player
			? () => _player.Visual?.TipWorld() ?? _player.Position
			: () => _view.TestVisual(id)?.TipWorld() ?? _view.ShipPosition(id);
		_mining.StartSplit(from, rock.Pos, rock.Radius, now);
		if (!player) _sfx.Play(SfxId.Zap);
		LastSplitEffectShip = id;
	}

	/// <summary>Selbsttest: Schiff des zuletzt gestarteten Spalteffekts.</summary>
	public ShipId LastSplitEffectShip;
}
