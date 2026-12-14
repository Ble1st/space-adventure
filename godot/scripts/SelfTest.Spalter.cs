using System.Linq;
using Godot;
using SpaceSim.Core;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 270 (Spalter nur nah, docs/SCHIFFE.md „Spalter nur nah“): außerhalb von 12 m Oberflächenabstand zeigt der Spalter-Schacht „zu weit – näher ran“
/// und schießt nicht (Meldung „zu weit — näher ran“); in Nahdistanz baut sich der Strahl auf, der Fels bleibt kurz stehen (Riss-Leuchten), die Fragmente
/// erscheinen erst beim Bersten (Trümmer, Staub, Ton); ein Spaltereignis eines NPC-Brechers im Spielersektor zeigt denselben Effekt.
/// </summary>
public partial class SelfTest
{
	Asteroid? _spRock;
	int _spIdx;
	ulong _spMs;
	string? _spTool;
	int _spBursts;

	bool SpalterStage(int f)
	{
		var m = _m;
		var u = m.Session.U;
		var pl = m.Session.Player;
		if (f == 1) { m.TestMenu("new:miner"); return false; }   // eigenes Bergbauschiff mit Werkzeug-Slot (vorher flog der Spieler je nach Vorstufe einen Träger ohne Werkzeug-Slot)
		if (f == 3)
		{
			m.TestCloseCommand();
			if (m.Docked) m.TestUndock();
			m.TestEnterSector(new SectorId(1));
			return false;
		}
		if (f < 200) return false;
		var sector = u.Sectors[u.PlayerSector];
		if (f == 200)
		{
			int tool = pl.Slots.FindIndex(s => s.Type == "tool");
			_spTool = tool >= 0 ? pl.Fit[tool] : null;
			if (tool >= 0) { pl.Fit[tool] = "split_laser_s"; pl.RecomputeStats(u); }
			_spRock = m.TestAimAtBiggestRock(roomy: true);
			Check(_spRock is not null && pl.Stats.SplitPower > 0f, "SP: Spaltlaser eingebaut, Ziel gewählt");
			Check(u.Rules.SplitRange < MiningRules.LaserRange, $"SP: Regel splitRange in der Standardwelt ({u.Rules.SplitRange})");
			return false;
		}
		if (f == 205)
		{
			m.SyncHudForTest();
			_spIdx = m.TestBayKeys.ToList().IndexOf("split");
			Check(_spIdx >= 0, "SP: Schacht „Spalter“ vorhanden");
			Check(_spIdx >= 0 && m.TestBayDetail(_spIdx) == "SPALTEN", $"SP: in Nahdistanz bereit („{m.TestBayDetail(_spIdx)}“, Abstand {Vec2.Distance(pl.Position, _spRock!.Position) - _spRock.Radius:0.0}, Ziel {_spRock.Id} Radius {_spRock.Radius:0.0})");
			// weit weg (25 m Oberflächenabstand, früher erlaubt)
			var rk = _spRock!;
			m.TestTeleportTo(rk.Position + new Vec2(rk.Radius + 25f, 0f));
			return false;
		}
		if (f == 210)
		{
			var rk = _spRock!;
			m.SyncHudForTest();
			Check(m.TestBayState(_spIdx) == "NoTarget" && m.TestBayDetail(_spIdx).Contains("zu weit"), $"SP: zu weit: nicht feuerbereit, Anzeige „{m.TestBayDetail(_spIdx)}“ ({m.TestBayState(_spIdx)})");
			Check(m.HudRef.Flight.TestBayOverflow.Length == 0, $"SP: Schachttexte passen ({m.HudRef.Flight.TestBayOverflow})");
			m.TestPressBay(_spIdx);
			Check(sector.Asteroids.Any(a => a.Id == rk.Id), "SP: aus der Ferne kein Spaltschuss");
			Check(m.TestLastSplitIssue == "zu weit — näher ran", $"SP: Meldung „{m.TestLastSplitIssue}“");
			m.TestTeleportTo(rk.Position + new Vec2(rk.Radius + 8f, 0f));
			return false;
		}
		if (f == 215)
		{
			var rk = _spRock!;
			m.SyncHudForTest();
			_spBursts = m.SplitBurstCount;
			m.TestPressBay(_spIdx);
			// „Kein Platz für die Fragmente“ ist ein Zufallsfehlschlag der Platzsuche (24 Versuche je Fragment, ≈ 1 % der Schüsse, vorher wie nachher gleich; der Fehlschlag
			// verändert nichts und verbraucht Zufall): der Spieler schießt einfach noch einmal — der Test auch (höchstens 5 Schüsse)
			for (int again = 0; again < 4 && sector.Asteroids.Any(a => a.Id == rk.Id) && m.TestLastSplitIssue == "Kein Platz für die Fragmente"; again++) m.TestPressBay(_spIdx);
			Check(!sector.Asteroids.Any(a => a.Id == rk.Id), $"SP: in Nahdistanz gespalten ({m.TestLastSplitIssue})");
			var (rocks, frags) = m.TestSplitHolds;
			Check(rocks == 1 && frags >= 2, $"SP: Fels gehalten ({rocks}), Fragmente versteckt ({frags})");
			Check(m.TestActiveSplits == 1, $"SP: Spalteffekt läuft ({m.TestActiveSplits})");
			_spMs = Time.GetTicksMsec();
			return false;
		}
		if (f == 216) { Check(m.TestSplitBeamWidth > 0f || m.SplitBurstCount > _spBursts, $"SP: Strahl sichtbar (Breite {m.TestSplitBeamWidth:0.00})"); return false; }
		if (f > 216 && f < 4000 && Time.GetTicksMsec() - _spMs < 900) return false;   // Echtzeit: Effekt dauert ≈ 0,55 s
		if (f < 217) return false;
		if (_spRock is not null && _spIdx >= 0 && _spRock.Id != -1)
		{
			Check(m.SplitBurstCount == _spBursts + 1, $"SP: Fels geborsten (Staub und Ton ausgelöst: {m.SplitBurstCount - _spBursts})");
			var (rocks, frags) = m.TestSplitHolds;
			Check(rocks == 0 && frags == 0, $"SP: Halte aufgelöst, Fragmente sichtbar ({rocks}/{frags})");
			Check(m.TestActiveSplits == 0, "SP: Spalteffekt beendet");
			// NPC-Brecher im Spielersektor: gleiches Ereignis, gleicher Effekt
			var big = sector.Asteroids.Where(a => a.Minable && AsteroidSplitter.Issue(u, sector, a) is null).OrderByDescending(a => a.Radius).FirstOrDefault();
			var npc = u.Ships.Values.FirstOrDefault(s => !s.IsPlayer && s.Id != u.PlayerShip);
			Check(big is not null && npc is not null, "SP: Fels und NPC-Schiff für den NPC-Effekt");
			if (big is not null && npc is not null)
			{
				_spBursts = m.SplitBurstCount;
				var frags2 = AsteroidSplitter.Split(u, sector, big, npc.Id);
				Check(frags2 is not null && m.LastSplitEffectShip == npc.Id, "SP: NPC-Spaltereignis startet den Effekt");
				Check(m.TestSplitHolds.Rocks == 1 && m.TestActiveSplits == 1, "SP: NPC: Fels gehalten, Strahl läuft");
			}
			_spRock = new Asteroid { Id = -1 };   // Zustand: NPC-Teil läuft
			_spMs = Time.GetTicksMsec();
			return false;
		}
		if (Time.GetTicksMsec() - _spMs < 900) return false;
		Check(m.SplitBurstCount == _spBursts + 1, $"SP: NPC-Fels geborsten ({m.SplitBurstCount - _spBursts})");
		int t = pl.Slots.FindIndex(s => s.Type == "tool");
		if (t >= 0) { pl.Fit[t] = _spTool; pl.RecomputeStats(u); }
		return true;
	}
}
