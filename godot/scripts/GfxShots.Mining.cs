using System.Linq;
using Godot;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Grafik (docs/GRAFIK.md, Asteroiden und Anker): Vergleichsfotos <c>--gfx-shots &lt;ordner&gt; --gfx-shots-mining</c>. Ablauf mit festen Bildnummern:
/// Startpaket „Ankertest“ (großer Fels, Spieler ankert ohne Eingabe) — Anker im Flug, verankert aus zwei Blickwinkeln, Gürtel von oben; dann
/// „Bergbautest“ — die KI-Schürfer (Spitzhacke S, Maulwurf L) ankern an ihren Felsen, Nahaufnahmen; zuletzt zerbricht ein Fels vor der Kamera.
/// </summary>
public partial class GfxShots
{
	int _npcAt = -1, _breakFrame = -1;
	ShipId[] _npcs = System.Array.Empty<ShipId>();

	float YawTo(Vec2 target)
	{
		var p = _m.Player.Position;
		var d = target - new Vec2(p.X, p.Z);
		return Mathf.RadToDeg(Mathf.Atan2(-d.X, -d.Y));
	}

	Asteroid? PlayerRock()
	{
		var u = _m.Session.U; var me = u.Ships[u.PlayerShip];
		return me.AnchorRock != 0 ? u.Sectors[u.PlayerSector].Asteroids.FirstOrDefault(a => a.Id == me.AnchorRock)
			: u.Sectors[u.PlayerSector].Asteroids.OrderBy(a => Vec2.Distance(a.Position, me.Position)).FirstOrDefault();
	}

	void MiningFrame()
	{
		var u = _m.Session.U;
		switch (_frame)
		{
			case 20: _m.TestMenu("new:anchor"); return;
			case 30: if (PlayerRock() is { } r0) _m.TestSetCam(YawTo(r0.Position) + 75f, 28f, 26f); return;
			case 62: Capture("a01-anker-fliegt.png"); return;
			case 240: Capture("a02-verankert-seite.png"); Measure("Anker (verankert)", 40); return;
			case 250: if (PlayerRock() is { } r1) _m.TestSetCam(YawTo(r1.Position) - 140f, 38f, 30f); return;
			case 290: Capture("a03-verankert-hinten.png"); return;
			case 300: if (PlayerRock() is { } r2) _m.TestSetCam(YawTo(r2.Position) + 55f, 30f, 13f); return;
			case 340: Capture("a04-anker-nah.png"); return;
			case 350: _m.TestSetCam(30f, 55f, 120f); return;
			case 400: Capture("a05-guertel-oben.png"); Measure("Gürtel", 40); return;
			case 450: _m.TestMenu("new:mining"); return;
		}
		if (_frame < 470) return;
		// KI-Schürfer: warten, bis beide verankert sind (Core-Zustand „gehalten“), dann Nahaufnahmen
		if (_npcAt < 0)
		{
			var held = u.Ships.Values.Where(s => !s.IsPlayer && s.Sector == u.PlayerSector && s.AnchorRock != 0 && MiningAnchor.State(u, s) == AnchorState.Held).OrderBy(s => s.Id.Value).ToList();
			if (held.Count >= 2 || (_frame > 2400 && held.Count >= 1)) { _npcs = held.Select(s => s.Id).ToArray(); _npcAt = _frame; }
			else if (_frame > 3600) { _log.Add("keine verankerten KI-Schürfer"); Finish(); }
			return;
		}
		int f = _frame - _npcAt;
		if (f == 1) LookAtNpc(_npcs[0], 24f, 26f);
		if (f == 60) Capture("a06-ki-anker-1.png");
		if (f == 61 && _npcs.Length > 1) LookAtNpc(_npcs[1], 40f, 28f);
		if (f == 120) Capture("a07-ki-anker-2.png");
		if (f == 121)
		{
			// Fels vor der Kamera leer abbauen → zerbricht (Runde 43)
			var me = u.Ships[u.PlayerShip];
			var rb = u.Sectors[u.PlayerSector].Asteroids.Where(a => a.Minable && _npcs.All(n => u.Ships.TryGetValue(n, out var ns) && ns.AnchorRock != a.Id))
				.OrderBy(a => Vec2.Distance(a.Position, me.Position)).FirstOrDefault();
			if (rb is not null) { _m.TestSetCam(YawTo(rb.Position), 30f, 30f); Belt.Remove(u, u.Sectors[u.PlayerSector], rb, rb.Ore); }
			_breakFrame = _frame;
		}
		if (_breakFrame > 0 && _frame - _breakFrame == 8) Capture("a08-fels-zerbricht.png");
		if (_breakFrame > 0 && _frame - _breakFrame == 40) Finish();
	}

	void LookAtNpc(ShipId id, float dist, float pitch)
	{
		var u = _m.Session.U;
		if (!u.Ships.TryGetValue(id, out var npc)) return;
		var rock = u.Sectors[u.PlayerSector].Asteroids.FirstOrDefault(a => a.Id == npc.AnchorRock);
		if (rock is null) return;
		var fside = (npc.Position - rock.Position).Length > 1e-3f ? (npc.Position - rock.Position).Normalized() : new Vec2(1f, 0f);
		var perp = new Vec2(-fside.Y, fside.X);
		// Spieler hinter-seitlich des KI-Schiffs: Kamera schaut über ihn auf Schiff, Seile und Fels
		var at = npc.Position + fside * (dist * 0.3f) + perp * (dist * 0.22f);
		_m.TestTeleportTo(at);
		_m.TestFace(rock.Position);
		_m.TestSetSlider(0f);
		_m.TestSetCam(YawTo(npc.Position) + 20f, pitch, dist * 0.5f);
	}
}
