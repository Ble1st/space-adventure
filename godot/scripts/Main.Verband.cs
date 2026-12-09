using Godot;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>Verbandsrunde: Selbsttest-Haken (Spieler drehen, angezeigte Spielerposition).</summary>
public partial class Main
{
	/// <summary>Selbsttest: dreht das Spielerschiff schlagartig um <paramref name="rad"/> (wie eine sehr schnelle Wende).</summary>
	internal void TestTurnPlayer(float rad) => _player.Heading += rad;
	/// <summary>Selbsttest: angezeigte Position des Spielerschiffs in der Ebene.</summary>
	internal Vec2 TestPlayerPlanePos => new(_player.Position.X, _player.Position.Z);
	/// <summary>Selbsttest: Blickrichtung des Spielerschiffs in der Ebene.</summary>
	internal Vec2 TestPlayerHeadingVec => new(-Mathf.Sin(_player.Heading), -Mathf.Cos(_player.Heading));
}
