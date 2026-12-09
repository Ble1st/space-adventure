using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Ui;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// UI-Vorschläge (docs/UI-VORSCHLAEGE.md): Dock-Menü in den drei schlanken Varianten. V1 „Minimal“: schmale Spalte rechts mit einer Liste der Dienste;
/// V2 „Kompakt-Cluster“: Leiste unten über die ganze Breite (Station links, Dienste als Kachelraster, Abdocken rechts) — die Station bleibt frei sichtbar;
/// V3 „Radial“: Dienste im Kreis um die große Taste „Abdocken“ in der rechten Hälfte. Inhalte und Ereignisse wie das heutige Menü.
/// </summary>
public sealed partial class DockMenu
{
	/// <summary>Gemeinsame Daten aller Varianten (gleich wie im heutigen Menü).</summary>
	(List<DockAreaDef> Defs, bool OnFoot, int Docked, string CargoLine, string Info) VariantData()
	{
		var u = Ctx.U; var st = Ctx.Station; var ship = Ctx.Ship;
		bool onFoot = u.PlayerOnFoot;
		var docked = SpaceSim.Core.Simulation.Hangar.DockedShips(u, st).Where(s => onFoot || s.Id != ship.Id).ToList();
		var defs = DockAreas.Build(u, st, Ctx.Services, ship).Where(d => d.Available).ToList();
		TestTiles = defs.Count;
		string cargo = "";
		if (!onFoot)
		{
			float used = ship.UsedVolume(u) + ship.MissionCargo;
			cargo = $"Fracht {used:0}/{ship.CargoCapacity:0} m³";
		}
		string info = onFoot ? "Du bist zu Fuß — im Hangar ein Schiff übernehmen." : $"Hülle {(int)ship.Hull}/{(int)ship.MaxHull} · {(int)u.WalletOf(ship).Credits} Cr";
		return (defs, onFoot, docked.Count + (onFoot ? 0 : 1), cargo, info);
	}

	void RebuildVariant()
	{
		var u = Ctx.U; var st = Ctx.Station;
		float k0 = GetParent() is Control lp && lp.Scale.X > 0f ? lp.Scale.X : 1f;
		var safe = UiScale.Div(UiScale.SafeInsets1(), k0);
		var a = new UiRect(safe.Left, safe.Top, MathF.Max(0f, Size.X - safe.Left - safe.Right), MathF.Max(0f, Size.Y - safe.Top - safe.Bottom));
		var (defs, onFoot, docked, cargoLine, info) = VariantData();
		string sector = u.Sectors.TryGetValue(st.Sector, out var sec) ? sec.Name : "?";
		string faction = SpaceSim.Core.Model.ActorNames.Tagged(u, st.Owner);
		TestSubtitle = $"{sector} · Kasse {st.Credits:0} Cr";
		switch (UiVariant.Hud)
		{
			case HudVariant.Minimal: BuildMinimal(a, defs, onFoot, docked, cargoLine, info, sector, faction); break;
			case HudVariant.Cluster: BuildCluster(a, defs, onFoot, docked, cargoLine, info, sector, faction); break;
			default: BuildRadial(a, defs, onFoot, docked, cargoLine, info, sector, faction); break;
		}
	}

	/// <summary>Titelzeile: der Stationsname in der ersten Form, die (Schrift bis 16) passt — erst dann „…“.</summary>
	void FitTitle(Label l, float w)
	{
		var font = ThemeDB.FallbackFont;
		var names = new System.Collections.Generic.List<string> { Ctx.Station.Name, SpaceSim.Core.Model.StationNames.WithoutOwner(Ctx.U, Ctx.Station) };
		foreach (int size in new[] { 22, 19, 16 })
			foreach (var n in names)
				if (font.GetStringSize(n, HorizontalAlignment.Left, -1, size).X <= w) { l.Text = n; l.AddThemeFontSizeOverride("font_size", size); return; }
		l.Text = KitButton.Fit(font, names[^1], 16, w); l.AddThemeFontSizeOverride("font_size", 16);
	}

	KitButton UndockButton(bool onFoot, Vector2 size, int font)
	{
		// Text = feste Kennung wie im alten Menü (Selbsttest); gezeigt werden Symbol und Unterzeile
		var b = onFoot ? new KitButton("Abdocken – du bist zu Fuß", size) { FontSize = font, State = KitButtonState.Disabled, Sub = "erst Schiff betreten", Icon = "undock" }
			: new KitButton("Abdocken", size) { FontSize = font, State = KitButtonState.Ready, Sub = "Abdocken", Icon = "undock", Tip = KitIcon.Tip("undock") };
		b.Pressed += () => UndockPressed?.Invoke();
		return b;
	}

	KitButton AreaButton(DockAreaDef def, Vector2 size, int font, bool sub)
	{
		var b = new KitButton(def.Label, size) { AlignLeft = size.X >= 120f, FontSize = font, Sub = sub ? def.Sub : "", Icon = KitIcon.Has(def.Id) ? def.Id : "" };
		string id = def.Id;
		b.Pressed += () => AreaSelected?.Invoke(id);
		// „Reparatur & Tanken“ passt in schmalen Kacheln nicht — erst kleinere Schrift (KitButton), dann nur der erste Teil (die Unterzeile nennt die Dienste)
		if (def.Label.Contains(" & ")) b.ShortText = def.Label[..def.Label.IndexOf(" & ")];
		return b;
	}

	KitButton MenuIcon()
	{
		var m = new KitButton("≡ Menü", new Vector2(64, 64)) { FontSize = 26, Sub = "Menü", Icon = "menu", Tip = "Spielmenü: Kamera, Ton, Speichern" };
		m.Pressed += () => MenuPressed?.Invoke();
		return m;
	}

	// ───────────── V1: schmale Spalte rechts ─────────────
	void BuildMinimal(UiRect a, List<DockAreaDef> defs, bool onFoot, int docked, string cargoLine, string info, string sector, string faction)
	{
		var st = Ctx.Station;
		float cw = MathF.Min(372f, a.W * 0.4f), ch = a.H - 16f;
		var cr = new UiRect(a.Right - cw - 8f, a.Y + 8f, cw, ch);
		_card = cr;
		_strip = new UiRect(a.X + 10f, a.Y + 70f, MathF.Max(0f, cr.X - a.X - 30f), 150f);
		var card = CardBg(this, cr.X, cr.Y, cr.W, cr.H, new Color(PanelSolid, 0.55f), new Color(Edge, 0.45f), 14, 1);
		float iw = cw - 24f;
		var title = At(card, Text("", 22, Cyan), 12, 8, iw - 72, 30);
		FitTitle(title, iw - 76);
		At(card, Text(KitButton.Fit(ThemeDB.FallbackFont, $"{sector} · Kasse {st.Credits:0} Cr", 14, iw - 76), 14, Dim), 12, 38, iw - 72, 20);
		var menu = At(card, MenuIcon(), cw - 12 - 64, 6);
		At(card, Text($"{docked} Schiff{(docked == 1 ? "" : "e")} angedockt", 12, new Color(Dim, 0.8f)), 12, 60, iw, 16);
		float listTop = 82f, bottomH = onFoot ? 64f : 64f + 8f + 64f;
		var scroll = At(card, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, 12, listTop, iw, ch - listTop - bottomH - 20);
		var col = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		col.AddThemeConstantOverride("separation", 6);
		scroll.AddChild(col);
		foreach (var def in defs) col.AddChild(AreaButton(def, new Vector2(iw - 4, 64), 18, sub: true));
		float by = ch - 12 - 64;
		At(card, UndockButton(onFoot, new Vector2(onFoot ? iw : iw - 64 - 8, 64), 22), 12, by);
		if (!onFoot)
		{
			var leave = At(card, new KitButton("Schiff verlassen", new Vector2(64, 64)) { FontSize = 22, Sub = "zu Fuß", Icon = "leave", Tip = KitIcon.Tip("leave") }, cw - 12 - 64, by);
			leave.Pressed += () => LeavePressed?.Invoke();
			var band = At(card, new KitButton(cargoLine, new Vector2(iw, 64)) { AlignLeft = true, FontSize = 16, Sub = info + "  ▸ Inventar" }, 12, by - 8 - 64);
			band.Pressed += () => InventoryPressed?.Invoke();
		}
	}

	// ───────────── V2: Leiste unten ─────────────
	void BuildCluster(UiRect a, List<DockAreaDef> defs, bool onFoot, int docked, string cargoLine, string info, string sector, string faction)
	{
		var st = Ctx.Station;
		float rows = 3, sh = rows * 64f + (rows - 1) * 8f + 24f;
		var cr = new UiRect(a.X + 8f, a.Bottom - sh - 8f, a.W - 16f, sh);
		_card = cr;
		_strip = new UiRect(a.X + 10f, a.Y + 10f, MathF.Min(560f, a.W - 20f), 120f);
		var card = CardBg(this, cr.X, cr.Y, cr.W, cr.H, new Color(PanelSolid, 0.62f), new Color(Edge, 0.5f), 16, 1);
		float leftW = MathF.Min(280f, cr.W * 0.26f), rightW = 176f;
		// links: Station, Kasse, Schiffe, Fracht
		var title = At(card, Text("", 22, Cyan), 12, 10, leftW, 30);
		FitTitle(title, leftW - 4);
		At(card, Text(KitButton.Fit(ThemeDB.FallbackFont, $"{sector} · Kasse {st.Credits:0} Cr", 14, leftW - 4), 14, Dim), 12, 40, leftW, 20);
		At(card, Text($"{docked} Schiff{(docked == 1 ? "" : "e")} angedockt", 12, new Color(Dim, 0.8f)), 12, 62, leftW, 16);
		if (!onFoot)
		{
			var band = At(card, new KitButton(cargoLine, new Vector2(leftW, 64)) { AlignLeft = true, FontSize = 15, Sub = "▸ Inventar", Icon = "inventory" }, 12, cr.H - 12 - 64);
			band.Pressed += () => InventoryPressed?.Invoke();
			At(card, Text(KitButton.Fit(ThemeDB.FallbackFont, info, 13, leftW), 13, Dim), 12, cr.H - 12 - 64 - 22, leftW, 18);
		}
		// Mitte: Dienste als Kachelraster (3 Reihen), rollt waagerecht nicht — Spalten nach Breite
		float gx = 12 + leftW + 12, gw = cr.W - gx - rightW - 24;
		int cols = Math.Max(1, (int)MathF.Ceiling(defs.Count / rows));
		float tw = MathF.Max(130f, MathF.Min(220f, (gw - (cols - 1) * 8f) / cols));
		int fitCols = Math.Max(1, (int)MathF.Floor((gw + 8f) / (tw + 8f)));
		var scroll = At(card, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, gx, 12, gw, cr.H - 24);
		var grid = new GridContainer { Columns = fitCols, MouseFilter = MouseFilterEnum.Ignore };
		grid.AddThemeConstantOverride("h_separation", 8);
		grid.AddThemeConstantOverride("v_separation", 8);
		scroll.AddChild(grid);
		foreach (var def in defs) grid.AddChild(AreaButton(def, new Vector2(tw, 64), 17, sub: tw >= 170f));
		// rechts: Abdocken groß, darüber Menü | Aussteigen
		float rx = cr.W - 12 - rightW;
		At(card, UndockButton(onFoot, new Vector2(rightW, 64 + 8 + 64), 24), rx, cr.H - 12 - 136);
		At(card, MenuIcon(), rx, 12);
		if (!onFoot)
		{
			var leave = At(card, new KitButton("Schiff verlassen", new Vector2(64, 64)) { FontSize = 22, Sub = "zu Fuß", Icon = "leave", Tip = KitIcon.Tip("leave") }, rx + rightW - 64, 12);
			leave.Pressed += () => LeavePressed?.Invoke();
		}
	}

	// ───────────── V3: Ring um „Abdocken“ ─────────────
	void BuildRadial(UiRect a, List<DockAreaDef> defs, bool onFoot, int docked, string cargoLine, string info, string sector, string faction)
	{
		var st = Ctx.Station;
		// Titel als schwebende Zeile oben links (fast ohne Fläche)
		var head = CardBg(this, a.X + 8, a.Y + 8, MathF.Min(420f, a.W * 0.4f), 62, new Color(PanelSolid, 0.3f), new Color(Edge, 0.25f), 12, 1);
		var title = At(head, Text("", 22, Cyan), 12, 4, head.Size.X - 24, 30);
		FitTitle(title, head.Size.X - 28);
		At(head, Text(KitButton.Fit(ThemeDB.FallbackFont, $"{sector} · Kasse {st.Credits:0} Cr · {docked} Schiff{(docked == 1 ? "" : "e")}", 13, head.Size.X - 28), 13, Dim), 12, 36, head.Size.X - 24, 18);
		// Ring in der rechten Hälfte
		float bw = 150f, bh = 64f;
		var items = new List<KitButton>();
		foreach (var def in defs)
		{
			var b = AreaButton(def, new Vector2(bw, bh), 15, sub: false);
			if (def.Label.Contains(" & ")) { b.Sub = def.Label[(def.Label.IndexOf(" & ") + 1)..]; b.Text = def.Label[..def.Label.IndexOf(" & ")]; }   // „Reparatur“ / „& Tanken“ statt „Reparatur & Ta…“
			items.Add(b);
		}
		if (!onFoot)
		{
			var band = new KitButton("Fracht", new Vector2(bw, bh)) { FontSize = 17, Sub = cargoLine.Replace("Fracht ", "") };
			band.Pressed += () => InventoryPressed?.Invoke();
			items.Add(band);
			var leave = new KitButton("Aussteigen", new Vector2(bw, bh)) { FontSize = 17 };
			leave.Pressed += () => LeavePressed?.Invoke();
			items.Add(leave);
		}
		var menu = new KitButton("≡ Menü", new Vector2(bw, bh)) { FontSize = 17 };
		menu.Pressed += () => MenuPressed?.Invoke();
		items.Add(menu);
		int n = items.Count;
		float sinStep = MathF.Sin(MathF.PI / n);
		float rx = MathF.Max(120f, MathF.Min(330f, a.W / 2f - bw / 2f - 40f));
		bw = MathF.Max(112f, MathF.Min(150f, 2f * rx * sinStep - 10f));
		foreach (var it in items) { it.CustomMinimumSize = new Vector2(bw, bh); it.Size = new Vector2(bw, bh); }
		float ry = MathF.Max(36f / sinStep + 4f, MathF.Min(240f, a.H / 2f - bh / 2f - 12f));
		float cx = a.Right - rx - bw / 2f - 16f, cy = a.Y + a.H / 2f + 10f;
		cy = MathF.Min(cy, a.Bottom - ry - bh / 2f - 8f);
		_card = new UiRect(cx - rx - bw / 2f, cy - ry - bh / 2f, 2 * rx + bw, 2 * ry + bh);
		_strip = new UiRect(a.X + 10f, a.Bottom - 140f, MathF.Max(0f, _card.X - a.X - 30f), 120f);
		// zarte Ellipse als Führung
		var guide = At(this, new RingGuide { Rx = rx, Ry = ry }, cx - rx, cy - ry, 2 * rx, 2 * ry);
		guide.MouseFilter = MouseFilterEnum.Ignore;
		for (int i = 0; i < n; i++)
		{
			float ang = -MathF.PI / 2f + MathF.PI / n + MathF.Tau * i / n;   // halber Schritt versetzt: oben/unten liegen zwei Tasten nebeneinander
			float x = cx + MathF.Cos(ang) * rx, y = cy + MathF.Sin(ang) * ry;
			At(this, items[i], x - bw / 2f, y - bh / 2f);
		}
		float hub = 140f;
		At(this, UndockButton(onFoot, new Vector2(hub, hub), 24), cx - hub / 2f, cy - hub / 2f);
		At(this, Text(KitButton.Fit(ThemeDB.FallbackFont, info, 13, 260f), 13, Dim, HorizontalAlignment.Center), cx - 130f, cy + hub / 2f + 4f, 260f, 18);
	}

	sealed partial class RingGuide : Control
	{
		public float Rx, Ry;
		public override void _Draw()
		{
			var c = Size / 2f;
			var pts = new Vector2[65];
			for (int i = 0; i <= 64; i++) { float t = Mathf.Tau * i / 64f; pts[i] = c + new Vector2(Mathf.Cos(t) * Rx, Mathf.Sin(t) * Ry); }
			DrawPolyline(pts, new Color(Edge, 0.35f), 2f, true);
		}
	}
}
