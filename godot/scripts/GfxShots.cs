using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Grafik-Varianten (docs/GRAFIK.md): Vergleichsfotos im Handyformat. Aufruf (nicht headless, braucht DISPLAY):
/// <c>godot-mono --path godot --resolution 1560x720 --fixed-fps 60 -- --gfx-shots &lt;ordner&gt; --gfx-variant=a|b|c</c>.
/// Gleicher Ablauf für jede Variante (Standardwelt mit festem Seed, feste Bildnummern): Flug vor einer Station im Sonnenlicht aus zwei Blickwinkeln,
/// Gefechtstest (Überfall, „Dauerfeuer“) mit einem echten und einem erzwungenen Schusswechsel (Strahl, Mündungsblitz, Einschlag, Schildsektor), dann eine
/// erzwungene Explosion am Kaperschiff. Je Szene misst es die Bildzeit (CPU/GPU der Ansicht, Zeichenaufrufe) und schreibt <c>messung.txt</c>.
/// </summary>
public partial class GfxShots : Node
{
	readonly Main _m;
	readonly string _dir;
	int _frame, _fightFrame = -1;
	readonly List<string> _log = new();
	// Messung: Summe der Ansicht-Renderzeiten über ein Fenster von Bildern
	string _measName = ""; int _measLeft; double _cpu, _gpu, _draws, _prims; int _n;
	ShipId _raider;

	public GfxShots(Main m, string dir) { _m = m; _dir = dir; }

	public override void _Ready()
	{
		Ui.Kit.UiScale.PinnedFactor = 1f; Ui.Kit.UiScale.Apply();
		ProcessPriority = -1000;   // vor Main: ein erzwungener Strahl ist im selben Bild gezeichnet (Strahlen laufen nach Wandzeit)
		DirAccess.MakeDirRecursiveAbsolute(_dir);
		RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
		_log.Add($"Variante {World.GfxVariant.Name} · Renderer {RenderingServer.GetVideoAdapterName()} · {ProjectSettings.GetSetting("rendering/renderer/rendering_method")}");
	}

	void Capture(string file)
	{
		string path = Path.Combine(_dir, file);
		RenderingServer.FramePostDraw += Shot;
		void Shot()
		{
			RenderingServer.FramePostDraw -= Shot;
			var img = GetViewport().GetTexture().GetImage();
			img.SavePng(path);
			GD.Print($"[gfx-shots] {file} {img.GetWidth()}x{img.GetHeight()}");
		}
	}

	void Measure(string name, int frames) { _measName = name; _measLeft = frames; _cpu = _gpu = _draws = _prims = 0; _n = 0; }

	void StepMeasure()
	{
		if (_measLeft <= 0) return;
		var vp = GetViewport().GetViewportRid();
		_cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(vp);
		_gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(vp);
		_draws += Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
		_prims += Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
		_n++;
		if (--_measLeft == 0)
		{
			string line = $"{_measName}: Ansicht CPU {_cpu / _n:0.00} ms · GPU {_gpu / _n:0.00} ms · Zeichenaufrufe {_draws / _n:0} · Primitive {_prims / _n:0} (Mittel über {_n} Bilder)";
			GD.Print("[gfx-shots] " + line);
			_log.Add(line);
		}
	}

	void PlaceAtStation(float yaw, float pitch, float dist, bool sunSide = true)
	{
		var u = _m.Session.U;
		var sec = u.Sectors[u.PlayerSector];
		var st = u.Stations.Values.Where(s => s.Sector == u.PlayerSector && s.Dockable && s.Site is null).OrderBy(s => s.Id.Value).First();
		// Spieler zwischen Station und Sonne: die beleuchtete Seite der Station liegt im Bild
		var toSun = sec.Sun is { } sun ? (sun.Position - st.Position).Normalized() : new Vec2(1f, 0f);
		var side = new Vec2(-toSun.Y, toSun.X);
		var at = st.Position + toSun * ((sunSide ? 1f : -1f) * (st.Radius + 20f)) + side * 10f;
		_m.TestTeleportTo(at);
		_m.TestFace(st.Position);
		_m.TestSetSlider(0f);
		var d = st.Position - at;
		float baseYaw = Mathf.RadToDeg(Mathf.Atan2(-d.X, -d.Y));
		_m.TestSetCam(baseYaw + yaw, pitch, dist);
	}

	/// <summary>Asteroiden und Anker (<c>--gfx-shots-mining</c>): Gürtel, verankerter Spieler, verankerte KI-Schürfer, zerbrechender Fels.</summary>
	public bool Mining { get; init; }

	public override void _Process(double delta)
	{
		_frame++;
		StepMeasure();
		if (Mining) { MiningFrame(); return; }
		var u = _m.Session.U;
		switch (_frame)
		{
			case 20: PlaceAtStation(0f, 22f, 30f); break;
			case 80: Capture("01-station-anflug.png"); Measure("Station (Flug)", 60); break;
			case 150: PlaceAtStation(0f, 22f, 30f, sunSide: false); break;
			case 210: Capture("02-station-schattenseite.png"); break;
			case 230: _m.TestMenu("new:combat"); break;
		}
		if (_frame > 240 && _fightFrame < 0 && u.Fights.Of(u.PlayerShip) is not null)
		{
			_fightFrame = _frame;
			_m.TestNextEnemy();
		}
		if (_fightFrame > 0)
		{
			int f = _frame - _fightFrame;
			if (_m.TestFight.Target.Value != 0) _raider = _m.TestFight.Target;   // Ziel aus „Nächster Gegner“ (der nächste Angreifer)
			switch (f)
			{
				case 90: Capture("03-gefecht.png"); Measure("Gefecht", 60); break;
				case 158: ForceExchange(); Capture("04-gefecht-schusswechsel.png"); break;   // gleiches Bild: Strahlen laufen nach Wandzeit (0,18 s)
				case 200: ForceExplosion(); Measure("Explosion", 40); break;
				case 206: Capture("05-explosion-frueh.png"); break;
				case 224: Capture("06-explosion-spaet.png"); break;
				case 280: Finish(); break;
			}
		}
		if (_frame == 2400 && _fightFrame < 0) { _log.Add("kein Kampf nach 40 s"); Finish(); }
	}

	/// <summary>Erzwungener Schusswechsel (nur Darstellung, keine Simulation): Spieler trifft das Kaperschiff (Energie, mit Schildtreffer), das Kaperschiff
	/// trifft den Spieler (kinetisch).</summary>
	void ForceExchange()
	{
		var u = _m.Session.U;
		if (_raider.Value == 0) return;
		var cv = _m.TestCombatView;
		double now = Time.GetTicksMsec() / 1000.0;
		cv.Shot(u.PlayerShip, -1, default, -1, _raider, null, null, DamageType.Energy, true, now, 11);
		cv.ShieldHit(u.PlayerShip, _raider, now);
		cv.Shot(_raider, -1, default, -1, u.PlayerShip, null, null, DamageType.Kinetic, true, now, 23);
		cv.ShieldHit(_raider, u.PlayerShip, now);
		if (_m.TestView.ShipPosition(_raider) is { } rp) _m.TestFx.Burst(rp, new Color(1f, 0.4f, 0.3f), World.GfxVariant.P.ImpactSparks, 5f * (World.GfxVariant.Enhanced ? 1.6f : 1f), 0.3f);
	}

	void ForceExplosion()
	{
		if (_raider.Value == 0 || _m.TestView.ShipPosition(_raider) is not { } rp) return;
		_m.TestFx.Explosion(rp, 1f);
	}

	void Finish()
	{
		File.WriteAllLines(Path.Combine(_dir, "messung.txt"), _log);
		GD.Print("[gfx-shots] fertig");
		GetTree().Quit(0);
	}
}
