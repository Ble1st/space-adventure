using System.Linq;
using SpaceAdventure.World;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 260 (abweichende Ausrüstung der KI): ein neues Spiel mit der Standardwelt (Schalter an) hat KI-Schiffe mit getauschten Modulen; jeder Fit ist
/// nach <see cref="FitRules.Check"/> gültig, das Spielerschiff bleibt unverändert, die Beschreibung nennt die echten Module, jede eingebaute Waffe hat eine
/// Optik (<see cref="WeaponModels.Resolve"/>) und Kampfschiffe behalten ihre Waffenleistung.
/// </summary>
public partial class SelfTest
{
	bool AusruestungStage(int f)
	{
		switch (f)
		{
			case 1: _m.TestNewRules = true; _m.TestMenu("new:war"); return false;
			case 8:
			{
				_m.TestNewRules = false;
				var u = _m.Session.U;
				Check(u.Rules.ShipVariants, "AR: Regel shipVariants in der Standardwelt an");
				int varied = 0, n = 0;
				foreach (var s in u.ShipsById())
				{
					if (!s.HasModel || s.IsPlayer) continue;
					n++;
					var model = u.ShipModels[s.ModelKey];
					var cls = u.ShipClasses[model.ClassKey];
					Check(FitRules.Check(u.SlotTypes, u.Modules, cls, s.Slots, s.Fit) is null, $"AR: Fit von #{s.Id.Value} {model.Key} gültig");
					foreach (var k in s.Fit.Where(k => k is not null && u.Modules[k].IsWeapon))
						Check(WeaponModels.Resolve(k, "turret") is not null, $"AR: Waffenoptik für {k}");
					if ((s.Stats.Capabilities & Capability.Combat) != 0 && model.Fit.Any(k => k is not null && u.Modules[k].IsWeapon))
						Check(s.Stats.WeaponPower > 0f, $"AR: Kampfschiff #{s.Id.Value} {model.Key} behält Waffenleistung");
					if (ShipVariants.Differences(u, s).Count == 0) continue;
					varied++;
					var d = ShipVariants.Differences(u, s)[0];
					Check(ShipVariants.Describe(u, s) is { } text && text.Contains(u.Modules[d.Fitted].Name) && text.Contains(u.Modules[d.Standard].Name), $"AR: Beschreibung nennt die echten Module von #{s.Id.Value}");
					Check(s.Fit[d.Slot] == d.Fitted, "AR: der Fit trägt das getauschte Modul (nicht den Standard)");
				}
				Check(n > 20 && varied > 3, $"AR: abweichende Ausrüstung kommt vor ({varied}/{n})");
				Check(ShipVariants.Differences(u, u.Ships[u.PlayerShip]).Count == 0, "AR: Spielerschiff unverändert");
				return true;
			}
		}
		return false;
	}
}
