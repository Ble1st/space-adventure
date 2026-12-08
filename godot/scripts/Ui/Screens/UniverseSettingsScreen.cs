using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Content;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// Ausbau Punkt 18 (Oberfläche): Seite „Universum einstellen“ vom Startbildschirm aus, wenn „Zufallsuniversum“ gewählt ist. Zwei Ansichten:
/// <list type="bullet">
/// <item>Einstellungen — Voreinstellungen (Klein/Mittel/Groß/Chaos), Saat mit „Neu würfeln“, Weltcode (anzeigen, kopieren, eingeben), dann jede Einstellung
/// von <see cref="UniverseGeneratorOptions"/> in vier Gruppen (Karte, Reiche, Banditen &amp; Piraten, Welt).</item>
/// <item>Vorschau — die erzeugte Karte (<see cref="UniverseGenerator.Preview(UniverseGeneratorOptions)"/>) mit Legende, Fraktionsliste, „Neu würfeln“
/// (neue Saat, gleiche Einstellungen), Sektor antippen = Name und Eigenschaften.</item>
/// </list>
/// Unten in beiden Ansichten: Prüfung (<see cref="UniverseGeneratorOptions.Issue"/> — „Starten“ gesperrt, solange ungültig), Startpaket, Starten.
/// Liegt in der Menü-Schicht (Faktor der Ebene). Die Einstellungen sind dasselbe Objekt wie die des Startbildschirms; jede Änderung landet in
/// <see cref="Game.UniverseSettings"/>. Starten meldet Weltcode und Paket an Main („newcode:&lt;Code&gt;:&lt;Paket&gt;“).
/// </summary>
public sealed partial class UniverseSettingsScreen : Control
{
	public enum Page { Settings, Preview }
	public Page Current { get; private set; }
	/// <summary>Spiel starten: Weltcode, Startpaket.</summary>
	public event Action<string, string>? StartRequested;
	/// <summary>Seite geschlossen (Einstellungen sind schon gespeichert).</summary>
	public event Action? Closed;

	UniverseGeneratorOptions _o = new();
	string _package = Game.UniverseSettings.DefaultPackage;
	bool _dirty = true;
	string _msg = "";
	bool _msgOk = true;
	string _codeInput = "";
	LineEdit? _codeEdit;
	readonly Dictionary<string, KitButton> _buttons = new();
	static IReadOnlyList<StartOptionDef>? _packages;

	public UniverseSettingsScreen()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		MouseFilter = MouseFilterEnum.Stop;
		Visible = false;
	}

	/// <summary>Öffnen mit den Einstellungen des Startbildschirms (wird direkt bearbeitet) und dem gewählten Startpaket.</summary>
	public void Open(UniverseGeneratorOptions options, string package, Page page = Page.Settings)
	{
		_o = options;
		_package = package;
		Current = page;
		_msg = "";
		_codeInput = "";
		_selected = 0;
		_zoom = 1f; _pan = Vector2.Zero;
		Visible = true;
		_dirty = true;
	}

	public void Close() { Visible = false; _codeEdit = null; }
	public UniverseGeneratorOptions Options => _o;
	public string Package => _package;
	public void Invalidate() => _dirty = true;

	/// <summary>Zurück-Taste: Vorschau → Einstellungen, Einstellungen → schließen. Liefert true, wenn die Seite danach zu ist.</summary>
	public bool Back()
	{
		if (Current == Page.Preview) { ShowPage(Page.Settings); return false; }
		Close(); Closed?.Invoke();
		return true;
	}

	void ShowPage(Page p) { Current = p; _msg = ""; _dirty = true; }

	public override void _Notification(int what) { if (what == NotificationResized) _dirty = true; }

	public override void _Process(double delta)
	{
		if (!Visible || !_dirty || Size.X <= 0f || KitButton.AnyHeld > 0 || KitScroll.Dragging) return;
		_dirty = false;
		Rebuild();
	}

	public override void _Draw() => DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.01f, 0.02f, 0.05f, 0.88f));

	static IReadOnlyList<StartOptionDef> Packages => _packages ??= WorldBuilder.DefaultStartOptions().Where(o => o.Scenario is null).ToList();

	/// <summary>Einstellungen geändert: gültige Werte speichern, neu aufbauen (Vorschau wird beim Anzeigen neu erzeugt).</summary>
	void Changed(string msg = "")
	{
		_msg = msg; _msgOk = true;
		Game.UniverseSettings.Save(true, _o, _package);
		_dirty = true;
	}

	void Rebuild()
	{
		if (_codeEdit is not null && IsInstanceValid(_codeEdit)) _codeInput = _codeEdit.Text;
		var scrollPos = KitScroll.Capture(this);
		foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
		_buttons.Clear();
		_values.Clear();
		_codeEdit = null; _map = null; _info = null;
		QueueRedraw();
		var si = UiScale.Div(UiScale.SafeInsets1(), IsInsideTree() ? MathF.Max(1f, GetGlobalTransform().Scale.X) : 1f);
		float uw = Size.X - si.Left - si.Right, uh = Size.Y - si.Top - si.Bottom;
		float cw = MathF.Min(Current == Page.Preview ? 1500f : 1100f, uw - 24f), ch = uh - 24f;
		var card = CardBg(this, si.Left + (uw - cw) / 2f, si.Top + 12f, cw, ch, new Color(0.03f, 0.06f, 0.12f, 0.95f), new Color(Cyan, 0.45f), 14, 2);
		TestCard = card;
		// Kopf: Titel links, Tasten rechts
		float hx = cw - 16f;
		var back = HeadButton(card, ref hx, "✕ Zurück", 160, "back");
		back.Pressed += () => Back();
		if (Current == Page.Preview)
		{
			var roll = HeadButton(card, ref hx, "Neu würfeln", 180, "reroll");
			roll.Pressed += () => { _o.Seed = NewSeed(_o.Seed); _selected = 0; Changed($"Neue Saat {_o.Seed} — Einstellungen bleiben"); };
		}
		At(card, Text(Current == Page.Preview ? "Vorschau" : "Universum einstellen", 24, Cyan), 20, 14, MathF.Max(120f, hx - 30f), 40);

		float fh = FooterHeight(cw);
		float bodyTop = 74f, bodyH = ch - bodyTop - fh - 8f;
		if (Current == Page.Settings) BuildSettings(card, cw, bodyTop, bodyH);
		else BuildPreview(card, cw, bodyTop, bodyH);
		BuildFooter(card, cw, ch - fh, fh);
		KitScroll.Restore(this, scrollPos);
	}

	KitButton HeadButton(Control card, ref float right, string text, float w, string key)
	{
		right -= w;
		var b = At(card, new KitButton(text, new Vector2(w, 56)) { FontSize = 18 }, right, 10);
		_buttons[key] = b;
		right -= 10f;
		return b;
	}

	// ─── Fußzeile: Prüfung, Startpaket, Vorschau/Einstellungen, Starten ───

	static bool Narrow(float cw) => cw < 760f;
	float FooterHeight(float cw) => 52f + (Narrow(cw) ? 132f : 66f);

	void BuildFooter(Control card, float cw, float y, float fh)
	{
		var issue = _o.Issue();
		string status = issue is not null ? "Ungültig: " + issue
			: _msg.Length > 0 ? _msg
			: $"Gültig · Saat {_o.Seed} · {_o.Sectors} Sektoren · {_o.Empires} Reiche";
		var col = issue is not null ? Red : _msg.Length > 0 && !_msgOk ? Orange : _msg.Length > 0 ? Green : Dim;
		var lines = Wrap(status, 14, cw - 40f);
		int size = lines.Count > 2 ? 12 : 14;
		if (lines.Count > 2) lines = Wrap(status, 12, cw - 40f);
		float ly = y;
		foreach (var l in lines.Take(2)) { At(card, Text(l, size, col), 20, ly, cw - 40, 22); ly += 22; }
		TestStatus = status;
		float by = y + 52f, bx = 20f;
		foreach (var p in Packages)
		{
			var b = At(card, new KitButton(p.Name, new Vector2(118, 60)) { FontSize = 17, State = p.Key == _package ? KitButtonState.On : KitButtonState.Normal }, bx, by);
			string key = p.Key;
			b.Pressed += () => { _package = key; Changed(); };
			_buttons["pkg:" + key] = b;
			bx += 124f;
		}
		float ay = Narrow(cw) ? by + 66f : by;
		float rx = cw - 20f - 170f;
		var start = At(card, new KitButton("Starten", new Vector2(170, 60)) { FontSize = 20, State = issue is null ? KitButtonState.Ready : KitButtonState.Disabled, Sub = issue is null ? "" : "erst gültig machen" }, rx, ay);
		start.Pressed += () =>
		{
			if (_o.Issue() is not null) return;
			Game.UniverseSettings.Save(true, _o, _package);
			StartRequested?.Invoke(_o.Normalized().ToCode(), _package);
		};
		_buttons["start"] = start;
		var other = At(card, new KitButton(Current == Page.Preview ? "Einstellungen" : "Vorschau", new Vector2(170, 60)) { FontSize = 18, State = Current == Page.Settings && issue is not null ? KitButtonState.Disabled : KitButtonState.Normal }, rx - 180f, ay);
		other.Pressed += () => { if (Current == Page.Preview) ShowPage(Page.Settings); else if (_o.Issue() is null) ShowPage(Page.Preview); };
		_buttons[Current == Page.Preview ? "settings" : "preview"] = other;
	}

	// ─── Einstellungen ───

	void BuildSettings(Control card, float cw, float top, float h)
	{
		var scroll = At(card, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }, 10, top, cw - 20, h);
		TestSettingsScroll = scroll;
		var pad = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		pad.AddThemeConstantOverride("margin_right", CommandMenu.ScrollbarGap);
		scroll.AddChild(pad);
		var body = new Control { MouseFilter = MouseFilterEnum.Pass };
		pad.AddChild(body);
		float w = cw - 20 - CommandMenu.ScrollbarGap - 14f;
		float y = 4f;

		Heading(body, "Voreinstellung", ref y, w);
		float bx = 10f;
		foreach (var (p, name) in new[] { (UniversePreset.Klein, "Klein"), (UniversePreset.Mittel, "Mittel"), (UniversePreset.Gross, "Groß"), (UniversePreset.Chaos, "Chaos") })
		{
			var pr = UniverseGeneratorOptions.Preset(p, _o.Seed);
			var b = At(body, new KitButton(name, new Vector2(150, 64)) { FontSize = 19, Sub = $"{pr.Sectors} Sektoren · {pr.Empires} Reiche", State = SameAs(pr) ? KitButtonState.On : KitButtonState.Normal }, bx, y);
			var preset = p;
			b.Pressed += () => { Apply(UniverseGeneratorOptions.Preset(preset, _o.Seed)); Changed($"Voreinstellung {name} übernommen (Saat bleibt)"); };
			_buttons["preset:" + name] = b;
			bx += 158f;
			if (bx + 150f > w && p != UniversePreset.Chaos) { bx = 10f; y += 72f; }
		}
		y += 76f;
		y = WrappedText(body, "Voreinstellungen setzen alle Werte (die Saat bleibt). Danach lässt sich jeder Wert einzeln ändern.", 12, y, w - 20, 14, Dim, 19) + 8f;

		Heading(body, "Saat und Weltcode", ref y, w);
		At(body, Text($"Saat {_o.Seed}", 19, White), 12, y + 16, 220, 30);
		var roll = At(body, new KitButton("Neu würfeln", new Vector2(180, 60)) { FontSize = 18, Sub = "neue Karte, gleiche Werte" }, 240, y);
		roll.Pressed += () => { _o.Seed = NewSeed(_o.Seed); Changed($"Neue Saat {_o.Seed}"); };
		_buttons["seed"] = roll;
		y += 70f;
		string code = _o.Issue() is null ? _o.Normalized().ToCode() : "— (Werte ungültig)";
		TestCode = _o.Issue() is null ? code : "";
		float copyW = 160f;
		At(body, Text("Weltcode", 15, Dim), 12, y, 200, 22); y += 24f;
		At(body, Text(code, 18, _o.Issue() is null ? Cyan : Dim), 12, y + 16, w - copyW - 36f, 30);
		var copy = At(body, new KitButton("Kopieren", new Vector2(copyW, 60)) { FontSize = 18, State = _o.Issue() is null ? KitButtonState.Normal : KitButtonState.Disabled }, w - copyW - 10f, y);
		copy.Pressed += () => { if (_o.Issue() is null) { DisplayServer.ClipboardSet(_o.Normalized().ToCode()); Changed("Weltcode in die Zwischenablage kopiert"); } };
		_buttons["copy"] = copy;
		y += 70f;
		float applyW = 170f;
		_codeEdit = At(body, KitLineEdit.Create(_codeInput, "Weltcode eingeben (z. B. von Freunden)", new Vector2(w - applyW - 32f, 60), 80, 18), 12, y);
		_codeEdit.TextChanged += t => _codeInput = t;
		var apply = At(body, new KitButton("Übernehmen", new Vector2(applyW, 60)) { FontSize = 18 }, w - applyW - 10f, y);
		apply.Pressed += ApplyCode;
		_buttons["applycode"] = apply;
		y += 72f;

		Heading(body, "Karte", ref y, w);
		Rows(body, ref y, w, new[]
		{
			Step("Sektoren", $"{_o.Sectors}", () => _o.Sectors > UniverseGeneratorOptions.MinSectors, () => _o.Sectors--, () => _o.Sectors < UniverseGeneratorOptions.MaxSectors, () => _o.Sectors++, "sectors"),
			Step("Sprungsektoren", _o.JumpOnly < 0 ? "zufällig" : $"{_o.JumpOnly}", () => _o.JumpOnly > -1, () => _o.JumpOnly--, () => _o.JumpOnly < UniverseGeneratorOptions.MaxJumpOnly, () => _o.JumpOnly++, "jumponly"),
			Step("Ringdichte", Pct(_o.RingDensity), () => _o.RingDensity > 0.001f, () => _o.RingDensity = F(_o.RingDensity - 0.05f, 0f, 1f), () => _o.RingDensity < 0.999f, () => _o.RingDensity = F(_o.RingDensity + 0.05f, 0f, 1f), "rings"),
			Step("Schlängeligkeit", Pct(_o.Snakiness), () => _o.Snakiness > 0.001f, () => _o.Snakiness = F(_o.Snakiness - 0.1f, 0f, 1f), () => _o.Snakiness < 0.999f, () => _o.Snakiness = F(_o.Snakiness + 0.1f, 0f, 1f), "snake"),
			Step("Wurmlochpaare", _o.WormholePairs < 0 ? "Vorgabe" : $"{_o.WormholePairs}", () => _o.WormholePairs > -1, () => _o.WormholePairs--, () => _o.WormholePairs < UniverseGeneratorOptions.MaxWormholePairs, () => _o.WormholePairs++, "wormholes"),
		});
		y = WrappedText(body, "Sprungsektoren haben keine Tore (nur per Sprungantrieb). Ringdichte = zusätzliche Tore über den Grundbaum hinaus; Schlängeligkeit = lange Ketten mit Sackgassen.", 12, y, w - 20, 14, Dim, 19) + 8f;

		Heading(body, "Reiche", ref y, w);
		Rows(body, ref y, w, new[]
		{
			Step("Reiche", $"{_o.Empires}", () => _o.Empires > UniverseGeneratorOptions.MinEmpires, () => _o.Empires--, () => _o.Empires < UniverseGeneratorOptions.MaxEmpires, () => _o.Empires++, "empires"),
			Step("Sektoren je Reich min.", $"{_o.EmpireSectorsMin}", () => _o.EmpireSectorsMin > 1, () => _o.EmpireSectorsMin--, () => _o.EmpireSectorsMin < UniverseGeneratorOptions.MaxEmpireSectors, () =>
			{
				_o.EmpireSectorsMin++;
				if (_o.EmpireSectorsMax != 0 && _o.EmpireSectorsMax < _o.EmpireSectorsMin) _o.EmpireSectorsMax = _o.EmpireSectorsMin;
			}, "empiremin"),
			Step("Sektoren je Reich max.", _o.EmpireSectorsMax == 0 ? "unbegrenzt" : $"{_o.EmpireSectorsMax}", () => _o.EmpireSectorsMax != 0, () =>
			{
				_o.EmpireSectorsMax = _o.EmpireSectorsMax <= _o.EmpireSectorsMin ? 0 : _o.EmpireSectorsMax - 1;
			}, () => _o.EmpireSectorsMax < UniverseGeneratorOptions.MaxEmpireSectors, () =>
			{
				_o.EmpireSectorsMax = _o.EmpireSectorsMax == 0 ? Math.Max(_o.EmpireSectorsMin, 1) : _o.EmpireSectorsMax + 1;
			}, "empiremax"),
			Step("Herrenlos", Pct(_o.UnownedShare), () => _o.UnownedShare > 0.001f, () => _o.UnownedShare = F(_o.UnownedShare - 0.05f, 0f, UniverseGeneratorOptions.MaxUnownedShare), () => _o.UnownedShare < UniverseGeneratorOptions.MaxUnownedShare - 0.001f, () => _o.UnownedShare = F(_o.UnownedShare + 0.05f, 0f, UniverseGeneratorOptions.MaxUnownedShare), "unowned"),
			Step("Angriffslust", Pct(_o.Aggression), () => _o.Aggression > 0.001f, () => _o.Aggression = F(_o.Aggression - 0.05f, 0f, 1f), () => _o.Aggression < 0.999f, () => _o.Aggression = F(_o.Aggression + 0.05f, 0f, 1f), "aggression"),
		});
		Choice(body, ref y, w, "Größen", new[] { ("Gleich", !_o.MixedSizes), ("Gemischt", _o.MixedSizes) }, i => _o.MixedSizes = i == 1, "mixed");
		y = WrappedText(body, "„Gemischt“: ein Großreich (ab fünf Reichen zwei) neben kleinen Staaten. Angriffslust 30 % entspricht der festen Karte, 100 % heißt fast sicher Krieg.", 12, y, w - 20, 14, Dim, 19) + 8f;

		Heading(body, "Banditen & Piraten", ref y, w);
		Rows(body, ref y, w, new[]
		{
			Step("Banditenfraktionen", $"{_o.BanditFactions}", () => _o.BanditFactions > 0, () => _o.BanditFactions--, () => _o.BanditFactions < UniverseGeneratorOptions.MaxBanditFactions, () => _o.BanditFactions++, "bandits"),
			Step("Piratengruppen", $"{_o.PirateGroups}", () => _o.PirateGroups > 0, () => _o.PirateGroups--, () => _o.PirateGroups < UniverseGeneratorOptions.MaxPirateGroups, () => _o.PirateGroups++, "pirates"),
		});
		Choice(body, ref y, w, "Banditenstärke", new[] { ("Normal", _o.BanditLevel == BanditStrength.Normal), ("Stark", _o.BanditLevel == BanditStrength.Strong), ("Entfesselt", _o.BanditLevel == BanditStrength.Supercharged) },
			i => _o.BanditLevel = (BanditStrength)i, "banditlevel");
		y = WrappedText(body, "Banditen haben einen Sitz mit Werken am Rand der Karte, Piratengruppen ein Versteck mit Kaperern.", 12, y, w - 20, 14, Dim, 19) + 8f;

		Heading(body, "Welt", ref y, w);
		Choice(body, ref y, w, "Rohstoffe", new[] { ("Arm", _o.Resources == UniverseResources.Poor), ("Normal", _o.Resources == UniverseResources.Normal), ("Reich", _o.Resources == UniverseResources.Rich) },
			i => _o.Resources = (UniverseResources)i, "resources");
		y = WrappedText(body, "Rohstoffe: Größe und Erzgehalt der Gürtel, Nachwachsen, Gasdichte und zusätzliche Gürtel.", 12, y, w - 20, 14, Dim, 19) + 12f;
		body.CustomMinimumSize = new Vector2(w, y);
	}

	bool SameAs(UniverseGeneratorOptions p) => p.Sectors == _o.Sectors && p.JumpOnly == _o.JumpOnly && p.Empires == _o.Empires && p.EmpireSectorsMin == _o.EmpireSectorsMin
		&& p.EmpireSectorsMax == _o.EmpireSectorsMax && MathF.Abs(p.UnownedShare - _o.UnownedShare) < 0.005f && p.MixedSizes == _o.MixedSizes && p.BanditFactions == _o.BanditFactions
		&& p.PirateGroups == _o.PirateGroups && p.BanditLevel == _o.BanditLevel && p.Resources == _o.Resources && MathF.Abs(p.RingDensity - _o.RingDensity) < 0.005f
		&& p.WormholePairs == _o.WormholePairs && MathF.Abs(p.Snakiness - _o.Snakiness) < 0.005f && MathF.Abs(p.Aggression - _o.Aggression) < 0.005f;

	void Apply(UniverseGeneratorOptions n)
	{
		_o.Seed = n.Seed; _o.Sectors = n.Sectors; _o.JumpOnly = n.JumpOnly; _o.Empires = n.Empires; _o.EmpireSectorsMin = n.EmpireSectorsMin; _o.EmpireSectorsMax = n.EmpireSectorsMax;
		_o.UnownedShare = n.UnownedShare; _o.MixedSizes = n.MixedSizes; _o.BanditFactions = n.BanditFactions; _o.PirateGroups = n.PirateGroups; _o.BanditLevel = n.BanditLevel;
		_o.Resources = n.Resources; _o.RingDensity = n.RingDensity; _o.WormholePairs = n.WormholePairs; _o.Snakiness = n.Snakiness; _o.Aggression = n.Aggression;
		_selected = 0;
	}

	void ApplyCode()
	{
		if (_codeEdit is not null && IsInstanceValid(_codeEdit)) _codeInput = _codeEdit.Text;
		if (!UniverseGeneratorOptions.TryFromCode(_codeInput, out var o, out var err) || o is null)
		{
			_msg = err ?? "Weltcode ungültig"; _msgOk = false; _dirty = true;
			return;
		}
		Apply(o);
		_codeInput = "";
		Changed($"Weltcode übernommen: Saat {o.Seed}, {o.Sectors} Sektoren, {o.Empires} Reiche");
	}

	static float F(float v, float lo, float hi) => Math.Clamp(MathF.Round(v * 100f) / 100f, lo, hi);
	static string Pct(float v) => ((int)MathF.Round(v * 100f)).ToString(CultureInfo.InvariantCulture) + " %";

	/// <summary>Saat sechsstellig aus der vorigen (wie der Startbildschirm).</summary>
	public static ulong NewSeed(ulong from)
	{
		ulong x = from * 0x9E3779B97F4A7C15UL + 0x632BE59BD9B4E019UL;
		x ^= x >> 31; x *= 0xBF58476D1CE4E5B9UL; x ^= x >> 29;
		return 100_000 + x % 900_000;
	}

	sealed record Row(string Label, string Value, Func<bool> CanDec, Action Dec, Func<bool> CanInc, Action Inc, string Key);
	static Row Step(string label, string value, Func<bool> canDec, Action dec, Func<bool> canInc, Action inc, string key) => new(label, value, canDec, dec, canInc, inc, key);

	const float LabelW = 210f, ValueW = 120f, RowW = LabelW + 64f + ValueW + 64f + 8f;

	static void Heading(Control body, string text, ref float y, float w)
	{
		At(body, Text(text, 20, White), 10, y, w - 20, 30);
		y += 34f;
	}

	void Rows(Control body, ref float y, float w, Row[] rows)
	{
		int cols = w >= 2 * RowW + 30f ? 2 : 1;
		float colW = cols == 2 ? (w - 10f) / 2f : w;
		for (int i = 0; i < rows.Length; i++)
		{
			var r = rows[i];
			float x = 10f + (i % cols) * colW, ry = y + (i / cols) * 70f;
			At(body, Text(r.Label, 16, Dim), x, ry + 18, LabelW, 26);
			var minus = At(body, new KitButton("−", new Vector2(60, 60)) { FontSize = 24, State = r.CanDec() ? KitButtonState.Normal : KitButtonState.Disabled }, x + LabelW, ry);
			minus.Pressed += () => { if (!r.CanDec()) return; r.Dec(); Changed(); };
			At(body, Text(r.Value, 19, White, HorizontalAlignment.Center), x + LabelW + 64f, ry + 16, ValueW, 30);
			var plus = At(body, new KitButton("+", new Vector2(60, 60)) { FontSize = 24, State = r.CanInc() ? KitButtonState.Normal : KitButtonState.Disabled }, x + LabelW + 64f + ValueW + 4f, ry);
			plus.Pressed += () => { if (!r.CanInc()) return; r.Inc(); Changed(); };
			_buttons[r.Key + ":-"] = minus;
			_buttons[r.Key + ":+"] = plus;
			_values[r.Key] = r.Value;
		}
		y += ((rows.Length + cols - 1) / cols) * 70f + 6f;
	}

	void Choice(Control body, ref float y, float w, string label, (string Text, bool On)[] items, Action<int> pick, string key)
	{
		At(body, Text(label, 16, Dim), 10, y + 18, LabelW, 26);
		float bx = 10f + LabelW;
		for (int i = 0; i < items.Length; i++)
		{
			if (bx + 140f > w) { bx = 10f + LabelW; y += 68f; }
			var b = At(body, new KitButton(items[i].Text, new Vector2(140, 60)) { FontSize = 18, State = items[i].On ? KitButtonState.On : KitButtonState.Normal }, bx, y);
			int idx = i;
			b.Pressed += () => { pick(idx); Changed(); };
			_buttons[key + ":" + items[i].Text] = b;
			bx += 148f;
		}
		y += 72f;
	}

	readonly Dictionary<string, string> _values = new();

	// ── Selbsttest / ui-check ──
	public Control? TestCard { get; private set; }
	public KitScroll? TestSettingsScroll { get; private set; }
	public string TestStatus { get; private set; } = "";
	public string TestCode { get; private set; } = "";
	public LineEdit? TestCodeEdit => _codeEdit;
	/// <summary>Taste nach Schlüssel ("back", "reroll", "seed", "copy", "applycode", "preview", "settings", "start", "pkg:&lt;Paket&gt;", "preset:&lt;Name&gt;", "&lt;Wert&gt;:+"/"-").</summary>
	public KitButton? TestButton(string key) => Visible && _buttons.TryGetValue(key, out var b) && IsInstanceValid(b) && b.IsInsideTree() ? b : null;
	public string? TestValue(string key) => _values.TryGetValue(key, out var v) ? v : null;
	/// <summary>Sofort neu aufbauen (Selbsttest/ui-check).</summary>
	public void TestRebuild() { _dirty = false; Rebuild(); }
	public void TestShowPage(Page p) => ShowPage(p);
}
