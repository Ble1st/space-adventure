using System.Linq;
using SpaceSim.Core;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 231 (Stationsabstand): in einer frisch gebauten Standardwelt hat jeder Sektor eine Lücke von mindestens 65 (Ziel 80, in dichten Sektoren die größte erreichbare) zwischen den Rümpfen der
/// Startstationen, die Piratenverstecke liegen mindestens 70 % des Platzierungsradius von der Mitte, und eine neue Station hält 40. Mit dem alten
/// Verhalten (Schalter aus) scheitert die Lückenprüfung in Delta/Vesta/Aurelia (49-55).
/// </summary>
public partial class SelfTest
{
	bool StationSpreadStage(int f)
	{
		if (f != 3) return false;
		var u = WorldBuilder.BuildDefault();
		Check(u.Rules.StationSpread, "SA: Regel stationSpread in der Standardwelt an");
		foreach (var s in u.Sectors.Values)
		{
			var l = s.Stations.Select(id => u.Stations[id]).ToList();
			float half = StationPlacement.HalfArea(s), min = float.MaxValue;
			for (int i = 0; i < l.Count; i++)
				for (int j = i + 1; j < l.Count; j++)
					min = System.MathF.Min(min, Vec2.Distance(l[i].Position, l[j].Position) - l[i].Radius - l[j].Radius);
			Check(l.Count < 2 || min >= 65f - 0.01f, $"SA: {s.Name} kleinste Luecke {min:0.0} >= 65");
			foreach (var st in l.Where(x => StationSpread.IsHideout(u, x)))
				Check(st.Position.Length >= 0.7f * half - 0.01f, $"SA: Versteck {st.Name} in {s.Name} bei {st.Position.Length / half:0.00} des Platzierungsradius");
			if (StationLifecycleSystem.FindFreeSpot(u, s, 15f) is { } p)
				Check(l.All(x => Vec2.Distance(p, x.Position) - 15f - x.Radius >= 40f - 0.01f), $"SA: neue Station in {s.Name} haelt 40");
		}
		return true;
	}
}
