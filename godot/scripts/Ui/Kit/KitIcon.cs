using System;
using System.Collections.Generic;
using Godot;

namespace SpaceAdventure.Ui.Kit;

/// <summary>
/// UI-Entscheidung (docs/UI-VORSCHLAEGE.md): eigener Symbolsatz für Flug-HUD und Dock-Menü, prozedural gezeichnet in einem einheitlichen Stil —
/// Linien gleicher Stärke (7 % der Kante), runde Enden, gefüllte Akzente sparsam; gut lesbar auf 64-px-Tasten. Jedes Symbol ist eine kleine
/// Zeichenvorschrift in einem Einheitsquadrat (0…1); <see cref="Draw"/> skaliert sie in ein Rechteck. Unbekannte Schlüssel zeichnen nichts
/// (<see cref="Has"/>). <see cref="Tip"/> liefert den Erklärtext für langes Drücken.
/// </summary>
public static class KitIcon
{
	sealed class Pen
	{
		public CanvasItem G = null!; public Vector2 O; public float S; public Color C; public float W;
		public Vector2 P(float x, float y) => O + new Vector2(x, y) * S;
		public void L(float x0, float y0, float x1, float y1, float wf = 1f) => G.DrawLine(P(x0, y0), P(x1, y1), C, W * wf, true);
		public void Poly(params float[] xy) { var pts = new Vector2[xy.Length / 2]; for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[2 * i], xy[2 * i + 1]); G.DrawPolyline(pts, C, W, true); }
		public void Fill(params float[] xy) { var pts = new Vector2[xy.Length / 2]; for (int i = 0; i < pts.Length; i++) pts[i] = P(xy[2 * i], xy[2 * i + 1]); G.DrawColoredPolygon(pts, C); }
		public void Ring(float x, float y, float r, float wf = 1f) => G.DrawArc(P(x, y), r * S, 0, Mathf.Tau, 36, C, W * wf, true);
		public void Arc(float x, float y, float r, float a0, float a1, float wf = 1f) => G.DrawArc(P(x, y), r * S, Mathf.DegToRad(a0), Mathf.DegToRad(a1), 24, C, W * wf, true);
		public void Dot(float x, float y, float r) => G.DrawCircle(P(x, y), r * S, C);
		public void Box(float x, float y, float w, float h, bool fill = false) => G.DrawRect(new Rect2(P(x, y), new Vector2(w, h) * S), C, fill, fill ? -1f : W);
	}

	static readonly Dictionary<string, Action<Pen>> Shapes = new()
	{
		// ── Waffen und Geräte ──
		["laser"] = p => { p.L(0.15f, 0.85f, 0.85f, 0.15f, 1.3f); p.Dot(0.85f, 0.15f, 0.08f); p.L(0.62f, 0.15f, 0.85f, 0.15f, 0.6f); p.L(0.85f, 0.38f, 0.85f, 0.15f, 0.6f); },
		["gun"] = p => { p.Box(0.15f, 0.42f, 0.5f, 0.24f, true); p.L(0.65f, 0.54f, 0.9f, 0.54f, 1.4f); p.Dot(0.3f, 0.75f, 0.1f); p.Dot(0.5f, 0.75f, 0.1f); },
		["missile"] = p => { p.Fill(0.82f, 0.18f, 0.62f, 0.25f, 0.28f, 0.59f, 0.41f, 0.72f, 0.75f, 0.38f); p.L(0.3f, 0.6f, 0.15f, 0.62f); p.L(0.4f, 0.7f, 0.38f, 0.85f); p.L(0.22f, 0.78f, 0.12f, 0.88f, 0.8f); },
		["cannon"] = p => { p.Ring(0.4f, 0.6f, 0.22f); p.L(0.55f, 0.45f, 0.85f, 0.15f, 1.6f); p.Dot(0.4f, 0.6f, 0.07f); },
		["mining_laser"] = p => { p.Fill(0.2f, 0.85f, 0.35f, 0.62f, 0.55f, 0.75f, 0.48f, 0.9f); p.L(0.42f, 0.7f, 0.82f, 0.18f, 1.2f); p.Dot(0.82f, 0.18f, 0.07f); },
		["contact"] = p => { p.Fill(0.2f, 0.25f, 0.2f, 0.75f, 0.55f, 0.65f, 0.55f, 0.35f); p.Fill(0.55f, 0.38f, 0.88f, 0.5f, 0.55f, 0.62f); p.L(0.3f, 0.35f, 0.45f, 0.65f, 0.6f); },
		["tractor"] = p => { p.Arc(0.5f, 0.85f, 0.18f, 200, 340); p.Arc(0.5f, 0.85f, 0.38f, 210, 330); p.Arc(0.5f, 0.85f, 0.58f, 220, 320); p.Dot(0.5f, 0.2f, 0.07f); },
		["split"] = p => { p.Poly(0.15f, 0.5f, 0.35f, 0.2f, 0.65f, 0.2f, 0.85f, 0.5f, 0.65f, 0.8f, 0.35f, 0.8f, 0.15f, 0.5f); p.Poly(0.45f, 0.2f, 0.55f, 0.45f, 0.42f, 0.6f, 0.55f, 0.8f); },
		["salvage"] = p => { p.L(0.5f, 0.12f, 0.5f, 0.5f); p.Arc(0.5f, 0.62f, 0.16f, -90, 180); p.Box(0.2f, 0.75f, 0.6f, 0.12f, true); },
		["gas"] = p => { p.Ring(0.35f, 0.55f, 0.18f); p.Ring(0.62f, 0.42f, 0.2f); p.Ring(0.58f, 0.72f, 0.12f); },
		["jump"] = p => { p.Ring(0.5f, 0.5f, 0.34f, 0.8f); p.Fill(0.32f, 0.3f, 0.75f, 0.5f, 0.32f, 0.7f, 0.45f, 0.5f); },
		["cloak"] = p => { p.Arc(0.5f, 0.55f, 0.32f, 180, 360); p.L(0.18f, 0.55f, 0.82f, 0.55f); p.Dot(0.38f, 0.62f, 0.05f); p.Dot(0.62f, 0.62f, 0.05f); p.L(0.15f, 0.15f, 0.85f, 0.85f, 0.8f); },
		["flares"] = p => { p.Dot(0.5f, 0.65f, 0.1f); p.L(0.5f, 0.5f, 0.5f, 0.15f); p.L(0.38f, 0.52f, 0.2f, 0.25f); p.L(0.62f, 0.52f, 0.8f, 0.25f); p.L(0.35f, 0.65f, 0.15f, 0.6f); p.L(0.65f, 0.65f, 0.85f, 0.6f); },
		["jammer"] = p => { p.L(0.5f, 0.45f, 0.5f, 0.88f); p.L(0.32f, 0.88f, 0.68f, 0.88f); p.Poly(0.15f, 0.3f, 0.25f, 0.2f, 0.35f, 0.4f, 0.45f, 0.15f, 0.55f, 0.4f, 0.65f, 0.15f, 0.75f, 0.4f, 0.85f, 0.25f); },
		["fighters"] = p => { p.Fill(0.3f, 0.15f, 0.42f, 0.48f, 0.18f, 0.48f); p.Fill(0.7f, 0.15f, 0.82f, 0.48f, 0.58f, 0.48f); p.Fill(0.5f, 0.5f, 0.62f, 0.85f, 0.38f, 0.85f); },
		["fire"] = p => { p.Ring(0.5f, 0.5f, 0.3f); p.L(0.5f, 0.08f, 0.5f, 0.3f); p.L(0.5f, 0.7f, 0.5f, 0.92f); p.L(0.08f, 0.5f, 0.3f, 0.5f); p.L(0.7f, 0.5f, 0.92f, 0.5f); p.Dot(0.5f, 0.5f, 0.08f); },
		["autofire"] = p => { p.Arc(0.5f, 0.5f, 0.32f, 30, 320); p.Fill(0.82f, 0.32f, 0.88f, 0.55f, 0.66f, 0.48f); p.Dot(0.5f, 0.5f, 0.09f); },
		["aim"] = p => { p.Ring(0.5f, 0.5f, 0.34f); p.Ring(0.5f, 0.5f, 0.14f); p.L(0.5f, 0.06f, 0.5f, 0.24f); p.L(0.5f, 0.76f, 0.5f, 0.94f); },
		["nextenemy"] = p => { p.Poly(0.2f, 0.32f, 0.2f, 0.2f, 0.32f, 0.2f); p.Poly(0.68f, 0.2f, 0.8f, 0.2f, 0.8f, 0.32f); p.Poly(0.8f, 0.68f, 0.8f, 0.8f, 0.68f, 0.8f); p.Poly(0.32f, 0.8f, 0.2f, 0.8f, 0.2f, 0.68f); p.Fill(0.42f, 0.38f, 0.62f, 0.5f, 0.42f, 0.62f); },
		["surrender"] = p => { p.L(0.28f, 0.1f, 0.28f, 0.92f); p.Fill(0.3f, 0.14f, 0.82f, 0.2f, 0.7f, 0.36f, 0.82f, 0.52f, 0.3f, 0.48f); },
		["shield"] = p => { p.Poly(0.5f, 0.1f, 0.85f, 0.22f, 0.8f, 0.55f, 0.5f, 0.9f, 0.2f, 0.55f, 0.15f, 0.22f, 0.5f, 0.1f); },
		["power"] = p => { p.Fill(0.58f, 0.08f, 0.25f, 0.55f, 0.48f, 0.55f, 0.4f, 0.92f, 0.75f, 0.42f, 0.52f, 0.42f); },
		["autopilot"] = p => { p.Ring(0.5f, 0.5f, 0.36f, 0.8f); p.Fill(0.5f, 0.2f, 0.68f, 0.75f, 0.5f, 0.62f, 0.32f, 0.75f); },
		["automine"] = p => { p.Poly(0.15f, 0.55f, 0.3f, 0.3f, 0.55f, 0.25f, 0.72f, 0.45f, 0.62f, 0.72f, 0.3f, 0.75f, 0.15f, 0.55f); p.Arc(0.72f, 0.72f, 0.18f, 200, 470, 0.8f); },
		["dock"] = p => { p.Box(0.15f, 0.15f, 0.7f, 0.25f); p.L(0.5f, 0.92f, 0.5f, 0.5f); p.Poly(0.35f, 0.62f, 0.5f, 0.47f, 0.65f, 0.62f); },
		["undock"] = p => { p.Box(0.15f, 0.6f, 0.7f, 0.25f); p.L(0.5f, 0.1f, 0.5f, 0.5f); p.Poly(0.35f, 0.25f, 0.5f, 0.1f, 0.65f, 0.25f); },
		["gate"] = p => { p.Ring(0.5f, 0.5f, 0.36f); p.Ring(0.5f, 0.5f, 0.2f, 0.7f); p.L(0.1f, 0.5f, 0.3f, 0.5f); p.L(0.7f, 0.5f, 0.9f, 0.5f); },
		["hail"] = p => { p.Dot(0.5f, 0.55f, 0.08f); p.Arc(0.5f, 0.55f, 0.2f, 210, 330); p.Arc(0.5f, 0.55f, 0.36f, 215, 325); p.L(0.5f, 0.6f, 0.5f, 0.92f); },
		["attack_station"] = p => { p.Box(0.12f, 0.55f, 0.4f, 0.3f); p.L(0.32f, 0.55f, 0.32f, 0.4f); p.Ring(0.7f, 0.3f, 0.18f); p.L(0.7f, 0.05f, 0.7f, 0.18f, 0.7f); p.L(0.7f, 0.42f, 0.7f, 0.55f, 0.7f); },
		["attack_gate"] = p => { p.Ring(0.35f, 0.62f, 0.22f); p.Ring(0.7f, 0.3f, 0.18f); p.L(0.7f, 0.05f, 0.7f, 0.18f, 0.7f); p.L(0.95f, 0.3f, 0.82f, 0.3f, 0.7f); },
		["map"] = p => { p.Poly(0.1f, 0.2f, 0.35f, 0.12f, 0.65f, 0.22f, 0.9f, 0.14f, 0.9f, 0.8f, 0.65f, 0.88f, 0.35f, 0.78f, 0.1f, 0.86f, 0.1f, 0.2f); p.L(0.35f, 0.12f, 0.35f, 0.78f, 0.6f); p.L(0.65f, 0.22f, 0.65f, 0.88f, 0.6f); },
		["menu"] = p => { p.L(0.2f, 0.28f, 0.8f, 0.28f, 1.2f); p.L(0.2f, 0.5f, 0.8f, 0.5f, 1.2f); p.L(0.2f, 0.72f, 0.8f, 0.72f, 1.2f); },
		["command"] = p => { p.Fill(0.5f, 0.08f, 0.88f, 0.42f, 0.12f, 0.42f); p.Box(0.22f, 0.42f, 0.56f, 0.42f); p.Box(0.42f, 0.6f, 0.16f, 0.24f, true); },
		["time"] = p => { p.Ring(0.5f, 0.52f, 0.36f); p.L(0.5f, 0.52f, 0.5f, 0.28f); p.L(0.5f, 0.52f, 0.68f, 0.62f); },
		["pause"] = p => { p.Box(0.28f, 0.2f, 0.14f, 0.6f, true); p.Box(0.58f, 0.2f, 0.14f, 0.6f, true); },
		["scan"] = p => { p.Ring(0.5f, 0.5f, 0.36f, 0.7f); p.Ring(0.5f, 0.5f, 0.2f, 0.6f); p.L(0.5f, 0.5f, 0.78f, 0.25f); p.Dot(0.66f, 0.62f, 0.05f); },
		["expand"] = p => { p.Box(0.12f, 0.15f, 0.3f, 0.3f); p.Box(0.58f, 0.15f, 0.3f, 0.3f); p.Box(0.12f, 0.55f, 0.3f, 0.3f); p.Box(0.58f, 0.55f, 0.3f, 0.3f); },
		["ship"] = p => { p.Poly(0.5f, 0.1f, 0.72f, 0.55f, 0.72f, 0.8f, 0.5f, 0.68f, 0.28f, 0.8f, 0.28f, 0.55f, 0.5f, 0.1f); p.L(0.5f, 0.3f, 0.5f, 0.55f, 0.7f); p.L(0.36f, 0.88f, 0.64f, 0.88f, 0.7f); },
		["comms"] = p => { p.Box(0.14f, 0.24f, 0.72f, 0.48f); p.Poly(0.14f, 0.24f, 0.5f, 0.52f, 0.86f, 0.24f); },
		["camera"] = p => { p.Box(0.12f, 0.32f, 0.6f, 0.42f); p.Poly(0.72f, 0.44f, 0.9f, 0.32f, 0.9f, 0.74f, 0.72f, 0.62f); p.Ring(0.42f, 0.53f, 0.11f, 0.7f); },
		["inventory"] = p => { p.Box(0.15f, 0.35f, 0.7f, 0.5f); p.L(0.15f, 0.5f, 0.85f, 0.5f, 0.7f); p.Poly(0.35f, 0.35f, 0.35f, 0.2f, 0.65f, 0.2f, 0.65f, 0.35f); },
		["leave"] = p => { p.Poly(0.55f, 0.15f, 0.2f, 0.15f, 0.2f, 0.85f, 0.55f, 0.85f); p.L(0.42f, 0.5f, 0.9f, 0.5f); p.Poly(0.75f, 0.35f, 0.9f, 0.5f, 0.75f, 0.65f); },
		// ── Dock-Dienste ──
		["trade"] = p => { p.L(0.15f, 0.35f, 0.8f, 0.35f); p.Poly(0.65f, 0.2f, 0.8f, 0.35f, 0.65f, 0.5f); p.L(0.85f, 0.65f, 0.2f, 0.65f); p.Poly(0.35f, 0.5f, 0.2f, 0.65f, 0.35f, 0.8f); },
		["repair"] = p => { p.L(0.2f, 0.8f, 0.6f, 0.4f, 1.4f); p.Arc(0.68f, 0.32f, 0.17f, 100, 350); },
		["outfitter"] = p => { p.Ring(0.5f, 0.5f, 0.2f); for (int i = 0; i < 8; i++) { float a = Mathf.Tau * i / 8f; p.L(0.5f + MathF.Cos(a) * 0.26f, 0.5f + MathF.Sin(a) * 0.26f, 0.5f + MathF.Cos(a) * 0.38f, 0.5f + MathF.Sin(a) * 0.38f, 1.3f); } },
		["shipyard"] = p => { p.Fill(0.5f, 0.12f, 0.68f, 0.6f, 0.5f, 0.5f, 0.32f, 0.6f); p.L(0.12f, 0.75f, 0.88f, 0.75f); p.L(0.2f, 0.88f, 0.8f, 0.88f, 0.7f); },
		["hangar"] = p => { p.Poly(0.1f, 0.85f, 0.1f, 0.4f, 0.5f, 0.15f, 0.9f, 0.4f, 0.9f, 0.85f); p.Box(0.32f, 0.55f, 0.36f, 0.3f); },
		["info"] = p => { p.Ring(0.5f, 0.5f, 0.38f); p.L(0.5f, 0.45f, 0.5f, 0.72f, 1.2f); p.Dot(0.5f, 0.3f, 0.06f); },
		["taxi"] = p => { p.Box(0.15f, 0.45f, 0.7f, 0.28f); p.Poly(0.28f, 0.45f, 0.36f, 0.28f, 0.64f, 0.28f, 0.72f, 0.45f); p.Dot(0.3f, 0.78f, 0.08f); p.Dot(0.7f, 0.78f, 0.08f); },
		["storage"] = p => { p.Box(0.15f, 0.2f, 0.7f, 0.25f); p.Box(0.15f, 0.55f, 0.7f, 0.25f); p.L(0.42f, 0.32f, 0.58f, 0.32f); p.L(0.42f, 0.67f, 0.58f, 0.67f); },
		["authority"] = p => { p.Fill(0.5f, 0.1f, 0.88f, 0.3f, 0.12f, 0.3f); p.L(0.25f, 0.35f, 0.25f, 0.75f); p.L(0.5f, 0.35f, 0.5f, 0.75f); p.L(0.75f, 0.35f, 0.75f, 0.75f); p.L(0.12f, 0.85f, 0.88f, 0.85f, 1.2f); },
		["research"] = p => { p.Poly(0.38f, 0.12f, 0.38f, 0.4f, 0.15f, 0.85f, 0.85f, 0.85f, 0.62f, 0.4f, 0.62f, 0.12f); p.L(0.3f, 0.12f, 0.7f, 0.12f); p.L(0.25f, 0.65f, 0.75f, 0.65f, 0.6f); },
		["missions"] = p => { p.Box(0.2f, 0.15f, 0.6f, 0.72f); p.L(0.32f, 0.35f, 0.68f, 0.35f, 0.7f); p.L(0.32f, 0.52f, 0.68f, 0.52f, 0.7f); p.L(0.32f, 0.69f, 0.55f, 0.69f, 0.7f); },
		["blackmarket"] = p => { p.Ring(0.5f, 0.5f, 0.36f); p.L(0.5f, 0.2f, 0.5f, 0.8f); p.Arc(0.5f, 0.4f, 0.13f, 90, 300); p.Arc(0.5f, 0.6f, 0.13f, -90, 120); },
		["bar"] = p => { p.Poly(0.2f, 0.15f, 0.8f, 0.15f, 0.5f, 0.5f, 0.2f, 0.15f); p.L(0.5f, 0.5f, 0.5f, 0.82f); p.L(0.32f, 0.85f, 0.68f, 0.85f); },
	};

	public static bool Has(string key) => key.Length > 0 && Shapes.ContainsKey(key);
	public static IEnumerable<string> Keys => Shapes.Keys;

	/// <summary>Zeichnet <paramref name="key"/> zentriert in <paramref name="box"/> (quadratisch eingepasst) in Farbe <paramref name="color"/>.</summary>
	public static void Draw(CanvasItem g, string key, Rect2 box, Color color)
	{
		if (!Shapes.TryGetValue(key, out var shape)) return;
		float s = MathF.Min(box.Size.X, box.Size.Y);
		var pen = new Pen { G = g, S = s, C = color, W = MathF.Max(2f, s * 0.07f), O = box.Position + (box.Size - new Vector2(s, s)) / 2f };
		shape(pen);
	}

	/// <summary>Schlüssel eines Waffen-/Gerätesymbols aus dem Gruppen- bzw. Schachtschlüssel (Core: BayGroups/WeaponBays).</summary>
	public static string ForBay(string key) => key switch
	{
		"laser" or "gun" or "missile" or "cannon" or "tractor" or "split" or "salvage" or "contact" or "jump" or "cloak" or "gas" or "flares" or "jammer" or "fighters" => key,
		"mining_laser" => "mining_laser",
		_ => "",
	};

	/// <summary>Erklärtext für langes Drücken (Toast); leer = keiner.</summary>
	public static string Tip(string key) => key switch
	{
		"laser" => "Laser: Energiewaffe, schnell, gut gegen Schilde",
		"gun" => "Geschütz: kinetisch, braucht Munition, gut gegen Panzerung",
		"missile" => "Raketen: große Reichweite, begrenzter Vorrat",
		"cannon" => "Kanone: explosiv, schwerer Treffer",
		"mining_laser" => "Abbaulaser: Fels antippen, dann feuern — Brocken mit dem Traktor einsammeln",
		"contact" => "Bohrer: mit dem Bug an den Fels, Anker halten das Schiff",
		"tractor" => "Traktorstrahl an/aus: zieht Brocken und Fracht heran",
		"split" => "Spalter: großen Fels zerteilen",
		"salvage" => "Bergen: Modul aus einem Wrack holen",
		"gas" => "Gassammler an/aus (im Gasfeld)",
		"jump" => "Sprungantrieb: Ziel auf der Sternenkarte wählen",
		"cloak" => "Tarnfeld an/aus",
		"flares" => "Täuschkörper gegen Infrarot-Raketen",
		"jammer" => "Störsender an/aus gegen Radar-Raketen",
		"fighters" => "Bordjäger starten / zurückrufen",
		"fire" => "FEUER: alle bereiten Waffen — halten schaltet Dauerfeuer",
		"autofire" => "Dauerfeuer an/aus",
		"aim" => "Ziel folgen: Bug dreht zum Ziel",
		"nextenemy" => "Nächster Gegner als Ziel",
		"surrender" => "Ergeben: Fracht abgeben bzw. Strafe zahlen",
		"shield" => "Schild ausrichten: ausgeglichen → vorne → hinten",
		"power" => "Energie-Modus: ausgeglichen → Waffen → Schild → Antrieb",
		"autopilot" => "Autopilot zum gewählten Ziel an/aus",
		"automine" => "Auto-Mining an/aus",
		"dock" => "Andocken an der nahen Station",
		"gate" => "Durch das Tor springen",
		"hail" => "Funk: mit dem gewählten Schiff sprechen",
		"attack_station" => "Station angreifen (zweimal tippen)",
		"attack_gate" => "Tor angreifen (zweimal tippen)",
		"map" => "Sternenkarte",
		"menu" => "Regal: Scan, Nachrichten, Karte, Kamera, Schiff, Befehle, Inventar",
		"ship" => "Schiffsmenü des aktiven Schiffs",
		"comms" => "Nachrichten: Posteingang",
		"camera" => "Kamera: Ansicht und Zoom",
		"orders" => "Befehle für das aktive Schiff (Flotte)",
		"command" => "Befehle: Kommandozentrale",
		"time" => "Zeitraffer an/aus",
		"pause" => "Pause und Spielmenü",
		"scan" => "Scan: Objekte im Sektor",
		"expand" => "Einzelne Waffenschächte zeigen",
		"inventory" => "Inventar des aktiven Schiffs",
		"undock" => "Abdocken",
		"leave" => "Schiff verlassen (zu Fuß in der Station)",
		_ => "",
	};
}
