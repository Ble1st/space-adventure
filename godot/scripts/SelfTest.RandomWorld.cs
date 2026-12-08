using System.Linq;
using Godot;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 192 (Ausbau Punkt 18, Zufallsuniversum): Startbildschirm → echter Tipp auf „Feste Karte“ schaltet auf „Zufallsuniversum“, Saat wird
/// angezeigt; echter Tipp auf „Starten“ beim Händlerpaket → neues Spiel aus der Saat. Geprüft: Sektorzahl, Tore, Karte zusammenhängend, 1–2 torlose
/// Sprungsektoren mit gültigem Kartennachbarn, Spielerschiff im Startsektor, das Spiel läuft (Ticks vergehen), und gleiche Saat = gleiche Karte.
/// </summary>
public partial class SelfTest
{
	Vector2 _rwAt;
	ulong _rwSeed;
	long _rwTick;

	bool RandomWorldStage(int f)
	{
		var hud = _m.HudRef;
		switch (f)
		{
			case 1:
				GetTree().Root.Size = new Vector2I(1280, 720);
				hud.Start.Random = false;
				hud.Start.RandomOptions = new SpaceSim.Core.Content.UniverseGeneratorOptions { Seed = 424242 };   // Universum einstellen: gespeicherte Werte früherer Läufe nicht übernehmen
				_m.TestShowStart();
				return false;
			case 6:
			{
				var b = hud.Start.TestRandomToggle;
				if (b is null) { Fail("RW: keine Taste „Feste Karte/Zufallsuniversum“"); return true; }
				Check(b.Text == "Feste Karte", $"RW: Vorgabe ist die feste Karte ({b.Text})");
				_rwAt = b.GetGlobalRect().GetCenter();
				Tap(_rwAt, true);
				return false;
			}
			case 8: Tap(_rwAt, false); return false;
			case 14:
			{
				Check(hud.Start.Random, "RW: Tipp schaltet auf Zufallsuniversum");
				var sb = hud.Start.TestSeedButton;
				Check(sb is not null && sb.Text.StartsWith("Saat "), $"RW: Saat angezeigt ({sb?.Text})");
				_rwSeed = hud.Start.RandomSeed;
				Check(hud.Start.TestStartButton("tutorial") is null, "RW: kein Tutorial auf der Zufallskarte");
				var b = hud.Start.TestStartButton("trader");
				if (b is null) { Fail("RW: keine Starttaste für den Händler"); return true; }
				ScrollIntoView(b);
				return false;
			}
			case 18:
			{
				var b = hud.Start.TestStartButton("trader");
				if (b is null) { Fail("RW: Starttaste verschwunden"); return true; }
				_rwAt = b.GetGlobalRect().GetCenter();
				Tap(_rwAt, true);
				return false;
			}
			case 20: Tap(_rwAt, false); return false;
			case 40:
			{
				var u = _m.Session.U;
				Check(!_m.TestInStartMenu, "RW: Spiel gestartet (Startbildschirm zu)");
				Check(u.Seed == _rwSeed, $"RW: Welt-Seed = Saat ({u.Seed} / {_rwSeed})");
				int gated = u.Sectors.Values.Count(s => !JumpOnlySectors.Is(u, s));
				int jump = u.Sectors.Values.Count(s => JumpOnlySectors.Is(u, s));
				Check(gated == hud.Start.RandomSectors, $"RW: {gated} Sektoren mit Toren (gewählt {hud.Start.RandomSectors})");
				Check(jump is >= 1 and <= 2, $"RW: {jump} torlose Sprungsektoren");
				Check(JumpOnlySectors.Validate(u) is null, "RW: Sprungsektoren haben Kartennachbarn mit Toren");
				Check(u.Gates.Count >= 2 * (gated - 1), $"RW: genug Tore ({u.Gates.Count})");
				Check(!MapParts.Of(u).IsSplit, "RW: Karte über Tore zusammenhängend");
				Check(u.Ships.ContainsKey(u.PlayerShip) && u.Ships[u.PlayerShip].Sector == u.PlayerSector, "RW: Spielerschiff im Startsektor");
				Check(u.Sectors[u.PlayerSector].Stations.Any(id => u.Stations[id].TypeKey == "trade_station") || u.Sectors[u.PlayerSector].Stations.Count > 0, "RW: Händler startet an einem Handelsplatz");
				// gleiche Saat = gleiche Karte
				var again = SpaceSim.Core.Content.UniverseGenerator.Generate(_rwSeed, hud.Start.RandomSectors);
				Check(again.Sectors.Count == u.Sectors.Count && again.Sectors.All(s => u.Sectors.TryGetValue(new SpaceSim.Core.Model.SectorId(s.Id), out var us) && us.Name == s.Name),
					"RW: gleiche Saat ergibt dieselbe Karte");
				_rwTick = u.Tick;
				return false;
			}
			case 160:
			{
				var u = _m.Session.U;
				Check(u.Tick > _rwTick + 4, $"RW: das Spiel läuft ({_rwTick} → {u.Tick})");
				hud.Start.Random = false;   // nachfolgende Läufe/Stufen wieder mit der Standardkarte
				return true;
			}
		}
		return false;
	}
}
