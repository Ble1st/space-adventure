using Godot;

namespace SpaceAdventure;

/// <summary>Prüfwerkzeuge für die Heck-Bindung der freien Kamera (Selbsttest-Stufe 230); keine Spiellogik.</summary>
public partial class Main
{
	/// <summary>Wisch wie vom Finger (Pixel): ruft dieselbe Methode wie die Eingabe.</summary>
	internal void TestCamDrag(float dx, float dy) => _orbit.OrbitDrag(dx, dy);
	internal bool TestRearLocked => _orbit.RearLocked;
	internal float TestHeading { get => _player.Heading; set => _player.Heading = value; }
}
