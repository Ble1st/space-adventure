using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Content;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>Ausbau Punkt 18 (Oberfläche): Vorschau des Zufallsuniversums — Karte links, Legende und Fraktionen rechts, Zoomtasten und Sektor-Info unten.</summary>
public sealed partial class UniverseSettingsScreen
{
	UniversePreview? _preview;
	string _previewCode = "";
	string _previewError = "";
	int _selected;
	float _zoom = 1f;
	Vector2 _pan;
	UniversePreviewMap? _map;
	Label? _info;

	/// <summary>Vorschau zu den aktuellen Werten (nur neu erzeugt, wenn sich der Weltcode ändert).</summary>
	public UniversePreview? CurrentPreview()
	{
		if (_o.Issue() is not null) return null;
		var n = _o.Normalized();
		string code = n.ToCode();
		if (_preview is not null && code == _previewCode) return _preview;
		_previewCode = code;
		try { _preview = UniverseGenerator.Preview(n); _previewError = ""; }
		catch (WorldFormatException e) { _preview = null; _previewError = e.Message; }
		return _preview;
	}

	void BuildPreview(Control card, float cw, float top, float h)
	{
		var pv = CurrentPreview();
		if (pv is null)
		{
			WrappedText(card, _previewError.Length > 0 ? "Vorschau nicht möglich: " + _previewError : "Erst gültige Werte einstellen.", 20, top + 10, cw - 40, 17, Orange, 24);
			return;
		}
		float side = Math.Clamp(cw * 0.32f, 250f, 360f);
		float mapW = cw - side - 50f, infoH = 66f, mapH = h - infoH - 8f;
		_map = At(card, new UniversePreviewMap(), 20, top, mapW, mapH);
		_map.Preview = pv;
		_map.Selected = _selected;
		_map.Zoom = _zoom;
		_map.Pan = _pan;
		_map.SectorTapped += id => { _selected = _selected == id ? 0 : id; if (_map is not null) _map.Selected = _selected; UpdateInfo(); };
		_map.ViewChanged += () => { if (_map is not null) { _zoom = _map.Zoom; _pan = _map.Pan; } };
		// Zoomtasten oben rechts in der Karte (die Karte hält ihre Fläche von Beschriftungen frei), Sektor-Info über die ganze Breite darunter
		float zx = 20f + mapW - 8f - (60f + 4f + 60f + 4f + 92f), zy = top + 8f;
		_map.Reserved = new Rect2(zx - 20f - 4f, 4f, mapW - (zx - 20f) + 4f, 68f);
		var zin = At(card, new KitButton("+", new Vector2(60, 60)) { FontSize = 24, State = _zoom < UniversePreviewMap.MaxZoom - 0.01f ? KitButtonState.Normal : KitButtonState.Disabled }, zx, zy);
		zin.Pressed += () => { _zoom = MathF.Min(UniversePreviewMap.MaxZoom, _zoom * 1.5f); _dirty = true; };
		_buttons["zoom:+"] = zin;
		var zout = At(card, new KitButton("−", new Vector2(60, 60)) { FontSize = 24, State = _zoom > 1.01f ? KitButtonState.Normal : KitButtonState.Disabled }, zx + 64f, zy);
		zout.Pressed += () => { _zoom = MathF.Max(1f, _zoom / 1.5f); if (_zoom < 1.01f) _pan = Vector2.Zero; _dirty = true; };
		_buttons["zoom:-"] = zout;
		var fit = At(card, new KitButton("Alles", new Vector2(92, 60)) { FontSize = 17, State = _zoom > 1.01f ? KitButtonState.Normal : KitButtonState.Disabled }, zx + 128f, zy);
		fit.Pressed += () => { _zoom = 1f; _pan = Vector2.Zero; _dirty = true; };
		_buttons["zoom:fit"] = fit;
		_info = At(card, new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore }, 20, top + mapH + 4, mapW, infoH);
		_info.AddThemeFontSizeOverride("font_size", 14);
		UpdateInfo();

		// rechte Spalte: Zahlen, Legende, Fraktionen, Piraten (rollt)
		var scroll = At(card, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }, cw - side - 20f, top, side, h);
		var pad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		pad.AddThemeConstantOverride("margin_right", CommandMenu.ScrollbarGap);
		scroll.AddChild(pad);
		var body = new Control { MouseFilter = MouseFilterEnum.Pass };
		pad.AddChild(body);
		float w = side - CommandMenu.ScrollbarGap - 14f, y = 0f;
		int gated = pv.Sectors.Count(s => s.Kind != PreviewSectorKind.JumpOnly), jumps = pv.Sectors.Count - gated;
		y = WrappedText(body, $"{gated} Sektoren mit Toren · {jumps} Sprungsektoren · {pv.Gates.Count} Torverbindungen · {pv.Wormholes.Count} Wurmlöcher · {pv.DeadEnds} Sackgassen · {pv.Stations} Stationen", 0, y, w, 14, White, 19) + 8f;
		TestPreviewSummary = $"{gated}/{jumps}";
		At(body, Text("Legende", 18, Cyan), 0, y, w, 26); y += 30f;
		foreach (var (kind, text) in Legend)
		{
			At(body, new PreviewIcon { Kind = kind, MouseFilter = MouseFilterEnum.Ignore }, 0, y, 26, 26);
			y = WrappedText(body, text, 32, y + 1, w - 32, 14, Dim, 19) + 4f;
		}
		y += 6f;
		At(body, Text($"Fraktionen ({pv.Factions.Count})", 18, Cyan), 0, y, w, 26); y += 30f;
		foreach (var f in pv.Factions.OrderBy(f => f.Bandit).ThenByDescending(f => f.Sectors).ThenBy(f => f.Id))
		{
			At(body, new PreviewIcon { Kind = PreviewIcon.Shape.Swatch, Tint = Color.FromHtml(f.Color), MouseFilter = MouseFilterEnum.Ignore }, 0, y + 1, 26, 26);
			y = WrappedText(body, $"{f.Name} [{f.Tag}]", 32, y, w - 32, 15, White, 20);
			string cap = pv.Sectors.FirstOrDefault(s => s.Id == f.Capital)?.Name ?? "—";
			string kind = f.Bandit ? "Banditen" : f.Kind == "guild" ? "Gilde" : "Staat";
			y = WrappedText(body, $"{kind} · {f.Sectors} Sektoren · Sitz {cap}{(f.PlayerStart ? " · dein Start" : "")}", 32, y, w - 32, 13, Dim, 18) + 6f;
		}
		if (pv.Pirates.Count > 0)
		{
			At(body, Text($"Piratengruppen ({pv.Pirates.Count})", 18, Cyan), 0, y, w, 26); y += 30f;
			foreach (var p in pv.Pirates)
			{
				string sec = pv.Sectors.FirstOrDefault(s => s.Id == p.Sector)?.Name ?? "—";
				y = WrappedText(body, $"{p.Name} [{p.Tag}] · Versteck in {sec}", 0, y, w, 13, Dim, 18) + 4f;
			}
		}
		body.CustomMinimumSize = new Vector2(w, y + 8f);
		TestFactionCount = pv.Factions.Count;
	}

	static readonly (PreviewIcon.Shape, string)[] Legend =
	{
		(PreviewIcon.Shape.Start, "Dein Startsektor (Händler/Schürfer/Jäger können im Spiel woanders beginnen)"),
		(PreviewIcon.Shape.Capital, "Hauptstadt eines Reichs"),
		(PreviewIcon.Shape.Unowned, "Herrenloser Sektor"),
		(PreviewIcon.Shape.JumpOnly, "Sprungsektor ohne Tore"),
		(PreviewIcon.Shape.BanditSeat, "Sitz einer Banditenfraktion"),
		(PreviewIcon.Shape.Pirates, "Piratenversteck"),
		(PreviewIcon.Shape.Gate, "Tor (dick: Hauptroute)"),
		(PreviewIcon.Shape.Wormhole, "Wurmloch"),
		(PreviewIcon.Shape.Nebula, "Nebel · kleiner Punkt: Planet"),
	};

	void UpdateInfo()
	{
		if (_info is null || _preview is not { } pv) return;
		var s = pv.Sectors.FirstOrDefault(x => x.Id == _selected);
		string text;
		if (s is null) text = $"Tippe einen Sektor an für Name und Besitzer. Saat {pv.Options.Seed} · Weltcode {pv.Code}";
		else
		{
			string owner = s.Kind == PreviewSectorKind.JumpOnly ? "Sprungsektor ohne Tore" : s.Owner == 0 ? "herrenlos"
				: pv.Factions.FirstOrDefault(f => f.Id == s.Owner) is { } f ? $"{f.Name} [{f.Tag}]" : "—";
			var parts = new List<string> { s.Name, owner };
			if (s.Id == pv.PlayerSector) parts.Add("dein Start");
			if (s.Capital) parts.Add("Hauptstadt");
			if (s.BanditSeat) parts.Add("Banditensitz");
			if (s.PirateHideout) parts.Add("Piratenversteck");
			if (s.Planet is { } pl) parts.Add("Planet " + pl);
			if (s.Nebula) parts.Add("Nebel");
			if (s.Shipyard) parts.Add("Werft");
			parts.Add($"{s.Stations} Stationen · {s.Belts} Gürtel{(s.GasField ? " · Gasfeld" : "")}");
			int links = pv.Gates.Count(g => g.A == s.Id || g.B == s.Id);
			parts.Add(links == 1 ? "1 Tor" : $"{links} Tore");
			text = string.Join(" · ", parts);
		}
		_info.Text = text;
		_info.AddThemeColorOverride("font_color", s is null ? Dim : White);
		TestInfo = text;
	}

	// ── Selbsttest ──
	public string TestInfo { get; private set; } = "";
	public string TestPreviewSummary { get; private set; } = "";
	public int TestFactionCount { get; private set; }
	public UniversePreviewMap? TestMap => _map;
	public int TestSelected => _selected;
	public void TestSelectSector(int id) { _selected = id; _dirty = true; }
	public void TestSetZoom(float z) { _zoom = z; _dirty = true; }
}

/// <summary>Kleines gezeichnetes Symbol der Legende (gleiche Zeichen wie die Karte).</summary>
public sealed partial class PreviewIcon : Control
{
	public enum Shape { Start, Capital, Unowned, JumpOnly, BanditSeat, Pirates, Gate, Wormhole, Nebula, Swatch }
	public Shape Kind { get; set; }
	public Color Tint { get; set; } = Colors.White;

	public override void _Draw()
	{
		var c = Size / 2f;
		const float r = 8f;
		switch (Kind)
		{
			case Shape.Start: DrawCircle(c, r, new Color(0.35f, 0.7f, 1f)); UniversePreviewMap.StartRing(this, c, r); break;
			case Shape.Capital: DrawCircle(c, r, new Color(0.35f, 0.7f, 1f)); UniversePreviewMap.CapitalMark(this, c, r); break;
			case Shape.Unowned: DrawCircle(c, r, Color.FromHtml(FactionPalette.Unowned)); break;
			case Shape.JumpOnly: UniversePreviewMap.JumpRing(this, c, r); break;
			case Shape.BanditSeat: DrawCircle(c, r, Color.FromHtml(FactionPalette.Bandit)); UniversePreviewMap.BanditMark(this, c, r); break;
			case Shape.Pirates: DrawCircle(c, r, Color.FromHtml(FactionPalette.Unowned)); UniversePreviewMap.PirateMark(this, c, r); break;
			case Shape.Gate: DrawLine(new Vector2(2, c.Y - 4), new Vector2(Size.X - 2, c.Y - 4), new Color(0.6f, 0.7f, 0.85f), 3f); DrawLine(new Vector2(2, c.Y + 5), new Vector2(Size.X - 2, c.Y + 5), new Color(0.45f, 0.5f, 0.6f), 1.2f); break;
			case Shape.Wormhole: DrawDashedLine(new Vector2(2, c.Y), new Vector2(Size.X - 2, c.Y), UniversePreviewMap.WormColor, 2f, 4f); break;
			case Shape.Nebula: UniversePreviewMap.NebulaHalo(this, c, r); DrawCircle(c, r, Color.FromHtml(FactionPalette.Unowned)); DrawCircle(c + new Vector2(r * 0.7f, r * 0.7f), 3f, new Color(0.55f, 0.85f, 1f)); break;
			case Shape.Swatch: DrawCircle(c, r, Tint); break;
		}
	}
}

/// <summary>
/// Karte der Vorschau: Sektoren im Raster (Farbe = Besitzer), Tore, Wurmlöcher, Markierungen; eingepasst in die Fläche, Zoom 1–4 mit Verschieben per Zug.
/// Tippen wählt den nächsten Sektor (Name unten). Namen stehen nur, wo Platz ist (Beschriftungs-Layout ohne Überlappung): Start, Auswahl und Hauptstädte
/// zuerst, die übrigen nur bei großen Feldern.
/// </summary>
public sealed partial class UniversePreviewMap : Control
{
	public const float MaxZoom = 4f;
	public static readonly Color WormColor = new(0.75f, 0.45f, 1f);
	public UniversePreview? Preview { get => _pv; set { _pv = value; QueueRedraw(); } }
	public int Selected { get => _sel; set { _sel = value; QueueRedraw(); } }
	public float Zoom { get; set; } = 1f;
	/// <summary>Fläche ohne Beschriftungen (Zoomtasten darüber).</summary>
	public Rect2 Reserved { get; set; }
	public Vector2 Pan { get; set; }
	public event Action<int>? SectorTapped;
	public event Action? ViewChanged;

	UniversePreview? _pv;
	int _sel;
	Vector2? _down;
	Vector2 _downPan;
	bool _drag;

	public UniversePreviewMap() { ClipContents = true; MouseFilter = MouseFilterEnum.Stop; }

	(int MinX, int MinY, float Cell, Vector2 Origin) Frame()
	{
		var pv = _pv!;
		int minX = pv.Sectors.Min(s => s.X), maxX = pv.Sectors.Max(s => s.X), minY = pv.Sectors.Min(s => s.Y), maxY = pv.Sectors.Max(s => s.Y);
		int gw = maxX - minX + 1, gh = maxY - minY + 1;
		float cell = MathF.Min((Size.X - 16f) / gw, (Size.Y - 16f) / gh) * Zoom;
		var content = new Vector2(gw * cell, gh * cell);
		var origin = (Size - content) / 2f + Pan;
		return (minX, minY, cell, origin);
	}

	public Vector2 PosOf(PreviewSector s)
	{
		var (mx, my, cell, o) = Frame();
		return o + new Vector2((s.X - mx + 0.5f) * cell, (s.Y - my + 0.5f) * cell);
	}

	float Radius() => Math.Clamp(Frame().Cell * 0.24f, 5f, 22f);

	void ClampPan()
	{
		if (_pv is null) return;
		var (_, _, cell, _) = Frame();
		int gw = _pv.Sectors.Max(s => s.X) - _pv.Sectors.Min(s => s.X) + 1, gh = _pv.Sectors.Max(s => s.Y) - _pv.Sectors.Min(s => s.Y) + 1;
		float lx = MathF.Max(0f, (gw * cell - Size.X) / 2f + 20f), ly = MathF.Max(0f, (gh * cell - Size.Y) / 2f + 20f);
		Pan = new Vector2(Math.Clamp(Pan.X, -lx, lx), Math.Clamp(Pan.Y, -ly, ly));
	}

	public override void _GuiInput(InputEvent e)
	{
		if (_pv is null || !Pointer.TryRead(e, out _, out var pos, out bool pressed, out bool motion)) return;
		if (motion)
		{
			if (!pressed || _down is not { } d) return;
			if (!_drag && d.DistanceTo(pos) > KitScroll.Deadzone && Zoom > 1.01f) _drag = true;
			if (_drag) { Pan = _downPan + (pos - d); ClampPan(); QueueRedraw(); AcceptEvent(); }
			return;
		}
		if (pressed) { _down = pos; _downPan = Pan; _drag = false; AcceptEvent(); return; }
		bool tap = _down is { } d0 && !_drag && d0.DistanceTo(pos) <= KitScroll.Deadzone;
		if (_drag) ViewChanged?.Invoke();
		_down = null; _drag = false;
		if (!tap) return;
		AcceptEvent();
		var hit = HitTest(pos);
		if (hit != 0) SectorTapped?.Invoke(hit);
	}

	/// <summary>Nächster Sektor zum Punkt (innerhalb von max(1,6 × Radius, 28 Pixel)), sonst 0.</summary>
	public int HitTest(Vector2 local)
	{
		if (_pv is null) return 0;
		float reach = MathF.Max(Radius() * 1.6f, 28f), best = float.MaxValue;
		int id = 0;
		foreach (var s in _pv.Sectors)
		{
			float d = PosOf(s).DistanceTo(local);
			if (d <= reach && d < best) { best = d; id = s.Id; }
		}
		return id;
	}

	public int TestDrawnSectors { get; private set; }
	public int TestDrawnLabels { get; private set; }

	public override void _Draw()
	{
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.02f, 0.035f, 0.07f, 0.95f));
		DrawRect(new Rect2(Vector2.Zero, Size), new Color(UiKit.Edge, 0.5f), false, 1f);
		if (_pv is not { } pv) return;
		var pos = pv.Sectors.ToDictionary(s => s.Id, PosOf);
		float r = Radius();
		// Tore unter den Sektoren
		foreach (var g in pv.Gates)
			if (pos.TryGetValue(g.A, out var a) && pos.TryGetValue(g.B, out var b))
				DrawLine(a, b, g.MainRoute ? new Color(0.6f, 0.7f, 0.85f, 0.9f) : new Color(0.45f, 0.5f, 0.6f, 0.75f), g.MainRoute ? MathF.Max(2f, r * 0.28f) : MathF.Max(1.2f, r * 0.12f));
		foreach (var wl in pv.Wormholes)
			if (pos.TryGetValue(wl.A, out var a) && pos.TryGetValue(wl.B, out var b))
				DrawDashedLine(a, b, WormColor, 2f, MathF.Max(5f, r * 0.6f));
		int drawn = 0;
		foreach (var s in pv.Sectors)
		{
			var p = pos[s.Id];
			if (s.Nebula) NebulaHalo(this, p, r);
			if (s.Kind == PreviewSectorKind.JumpOnly) JumpRing(this, p, r);
			else DrawCircle(p, r, Color.FromHtml(s.Color));
			if (s.Capital) CapitalMark(this, p, r);
			if (s.BanditSeat) BanditMark(this, p, r);
			if (s.PirateHideout) PirateMark(this, p, r);
			if (s.Planet is not null) DrawCircle(p + new Vector2(r * 0.75f, r * 0.75f), MathF.Max(2f, r * 0.22f), new Color(0.55f, 0.85f, 1f));
			if (s.Id == pv.PlayerSector) StartRing(this, p, r);
			if (s.Id == _sel) DrawArc(p, r + 6f, 0f, MathF.Tau, 32, Colors.White, 2.5f);
			drawn++;
		}
		TestDrawnSectors = drawn;
		// Namen: Start, Auswahl, Hauptstädte, Banditensitze; die übrigen nur bei großen Feldern — ohne Überlappung
		var font = ThemeDB.FallbackFont;
		var ll = new LabelLayout(new Rect2(Vector2.Zero, Size).Grow(-2f), font);
		foreach (var s in pv.Sectors) ll.ReserveCircle(pos[s.Id], r + 3f);
		if (Reserved.Size != Vector2.Zero) ll.Reserve(Reserved);
		float cell = Frame().Cell;
		int size = cell >= 90f ? 14 : 12;
		IEnumerable<PreviewSector> order = pv.Sectors.Where(s => s.Id == pv.PlayerSector)
			.Concat(pv.Sectors.Where(s => s.Id == _sel && s.Id != pv.PlayerSector))
			.Concat(pv.Sectors.Where(s => s.Id != pv.PlayerSector && s.Id != _sel && (s.Capital || s.BanditSeat)))
			.Concat(cell >= 70f ? pv.Sectors.Where(s => s.Id != pv.PlayerSector && s.Id != _sel && !s.Capital && !s.BanditSeat) : Enumerable.Empty<PreviewSector>());
		int labels = 0;
		foreach (var s in order)
		{
			string text = s.Id == pv.PlayerSector ? "Start: " + s.Name : s.Name;
			var col = s.Id == pv.PlayerSector ? UiKit.Cyan : s.Id == _sel ? Colors.White : new Color(0.85f, 0.88f, 0.95f);
			if (Rect(pos[s.Id]) && ll.Draw(this, pos[s.Id], text, size, col, r + 4f, 220f)) labels++;
		}
		TestDrawnLabels = labels;
	}

	bool Rect(Vector2 p) => new Rect2(Vector2.Zero, Size).HasPoint(p);

	public static void StartRing(CanvasItem ci, Vector2 p, float r) => ci.DrawArc(p, r + 3.5f, 0f, MathF.Tau, 32, UiKit.Cyan, 2.5f);
	public static void CapitalMark(CanvasItem ci, Vector2 p, float r)
	{
		float k = r * 0.5f;
		ci.DrawColoredPolygon(new[] { p + new Vector2(0, -k), p + new Vector2(k, 0), p + new Vector2(0, k), p + new Vector2(-k, 0) }, Colors.White);
	}
	public static void BanditMark(CanvasItem ci, Vector2 p, float r)
	{
		float k = r * 0.55f;
		ci.DrawLine(p + new Vector2(-k, -k), p + new Vector2(k, k), new Color(0.1f, 0.02f, 0.02f), 2.5f);
		ci.DrawLine(p + new Vector2(-k, k), p + new Vector2(k, -k), new Color(0.1f, 0.02f, 0.02f), 2.5f);
	}
	public static void PirateMark(CanvasItem ci, Vector2 p, float r)
	{
		float k = MathF.Max(4f, r * 0.55f);
		var c = p + new Vector2(0, -r - k * 0.4f);
		ci.DrawColoredPolygon(new[] { c + new Vector2(0, -k), c + new Vector2(k, k * 0.6f), c + new Vector2(-k, k * 0.6f) }, new Color(1f, 0.3f, 0.25f));
	}
	public static void JumpRing(CanvasItem ci, Vector2 p, float r)
	{
		var col = new Color(0.55f, 0.8f, 1f);
		const int n = 10;
		for (int i = 0; i < n; i++)
		{
			float a0 = i * MathF.Tau / n, a1 = a0 + MathF.Tau / n * 0.55f;
			ci.DrawArc(p, r, a0, a1, 6, col, 2f);
		}
	}
	public static void NebulaHalo(CanvasItem ci, Vector2 p, float r) => ci.DrawCircle(p, r * 1.55f, new Color(0.6f, 0.35f, 0.85f, 0.35f));
}
