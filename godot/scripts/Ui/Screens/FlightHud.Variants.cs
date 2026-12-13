using System;
using System.Collections.Generic;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Model;
using SpaceSim.Core.Ui;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// UI-Vorschläge (docs/UI-VORSCHLAEGE.md): Ansichtsteile der drei schlanken Varianten des Flug-HUD (<c>--ui-variant=1|2|3</c>). Die Anordnung kommt aus
/// <see cref="FlightHudLayout"/> (Core, <see cref="HudVariant"/>); hier nur Aussehen: kleine Statusanzeige statt Statuskarte, durchsichtigere Flächen,
/// Symboltasten ohne Beschriftung, Einklappen der Zielkarte (V2), Aktionsring (V3) und das Ausblenden ungenutzter Tasten (V1). Variante 0 berührt nichts.
/// </summary>
public partial class FlightHud
{
	static HudVariant Var => UiVariant.Hud;
	static bool Slim => UiVariant.Slim;

	KitButton? _miniTap;
	MiniStatus? _mini;
	KitButton? _radialBtn;
	bool _radialOpen, _cardOpen;
	double _idle;
	float _fade = 1f;
	HudContext _layoutCtx;

	/// <summary>Selbsttest: zeigt die Vorgabe-Oberfläche gerade die Kampftasten (Gefecht, feindliches Ziel, Warnung)?</summary>
	public bool TestCombatContext => _layoutCtx.Combat;
	/// <summary>Selbsttest: Gefecht vortäuschen (Kampftasten sichtbar), z. B. für echte Tipps auf „Dauerfeuer“.</summary>
	public bool TestForceCombat;
	/// <summary>Selbsttest/Fotos: Aktionsring (V3) und Zielkarte (V2) von außen schalten.</summary>
	public bool TestRadialOpen { get => _radialOpen; set { _radialOpen = value; LayoutForData(force: true); } }
	public bool TestCardOpen { get => _cardOpen; set { _cardOpen = value; LayoutForData(force: true); } }
	public KitButton? TestRadialButton => _radialBtn;

	/// <summary>
	/// Zustand für die schlanken Varianten aus den aktuellen Daten. Nutzerentscheidung: Kampftasten nur im Gefecht bzw. mit feindlichem Ziel oder
	/// Warnung (angekündigter Überfall, Beschuss, Ergeben ist ein Thema, Angriff scharf) — ein Gegner irgendwo im Sektor allein zählt nicht.
	/// </summary>
	HudContext VariantContext() => Var == HudVariant.Current ? default : new HudContext(
		Combat: CombatHeld(TestForceCombat || _d.InCombat || _d.TargetHostile || _d.AutoFireHint || _d.SurrenderRelevant || _d.HitWarning.Length > 0 || _d.StationAttackArmed || _d.AutoFireOn),
		Target: _d.TargetHasInfo || _d.TargetCombat.Length > 0,
		CardOpen: _cardOpen ^ CardAuto(), RadialOpen: _radialOpen,
		Weapons: _d.CanAttackStation || _d.CanAttackGate || _d.StationAttackArmed);

	/// <summary>
	/// Zielkarte (V2) von selbst voll, wenn sie Kampfwerte trägt (Schild/Hülle des Gegners, Kräfte, Urteil zum Stationsangriff, Kapitän) — ein Tipp
	/// klappt sie trotzdem um (<see cref="_cardOpen"/> kehrt den Vorschlag um).
	/// </summary>
	bool CardAuto() => Var == HudVariant.Cluster && (_d.TargetCombat.Length > 0 || _d.StationOdds.Length > 0 || _d.StationVerdict.Count > 0 || _d.TargetCaptain.Count > 0
		|| _d.CanAttackStation || _d.CanAttackGate || _d.GateAttackBlocked.Length > 0);

	ulong _combatUntil;
	/// <summary>Kampftasten bleiben nach dem Ende der Lage noch <see cref="CombatHoldMs"/> stehen — keine flackernden Tasten, wenn eine Warnung kurz wechselt
	/// (ui-check: „instabil“ in der Warnphase).</summary>
	public const ulong CombatHoldMs = 2000;
	bool CombatHeld(bool raw)
	{
		ulong now = Time.GetTicksMsec();
		if (raw) _combatUntil = now + CombatHoldMs;
		return raw || now < _combatUntil;
	}

	/// <summary>Taste i → Gruppe in <see cref="FlightHudData.Groups"/>: ohne Gefecht nur Geräte-Gruppen (Bohrer, Traktor, Sprung …), sonst alle.</summary>
	readonly List<int> _groupMap = new();
	void RebuildGroupMap()
	{
		_groupMap.Clear();
		var vc = VariantContext();
		bool combat = Var == HudVariant.Current || vc.Combat || vc.Weapons;
		for (int i = 0; i < _d.Groups.Count; i++) if (combat || !_d.Groups[i].Combat) _groupMap.Add(i);
	}
	int GroupIndex(int button) => button < _groupMap.Count ? _groupMap[button] : button;

	/// <summary>Einmal in <c>_Ready</c>: Zusatzteile und das Aussehen der Variante.</summary>
	void SetupVariant()
	{
		var v = Var;
		if (v == HudVariant.Current) return;
		// Statuskarte → kleine Anzeige (Tipp = Inventar wie bisher)
		_miniTap = new KitButton("", new Vector2(196, 66)) { Flat = true, Name = "MiniStatus" };
		_miniTap.Pressed += () => CargoPressed?.Invoke();
		_mini = new MiniStatus(v) { MouseFilter = MouseFilterEnum.Ignore };
		_miniTap.AddChild(_mini);
		// Richtungsschilde: die kleine Raute steht in der Statusanzeige an der Stelle des Kürzels „S“
		_shieldRowDiamond.GetParent().RemoveChild(_shieldRowDiamond);
		_miniTap.AddChild(_shieldRowDiamond);
		AddChild(_miniTap);
		MoveChild(_miniTap, 1);
		// durchsichtigere Flächen (Nutzerentscheidung: Glas aus V3 auch für V2)
		float bgA = v == HudVariant.Radial ? 0.28f : v == HudVariant.Minimal ? 0.5f : GlassAlpha;
		SetPanelAlpha(_card, bgA, v == HudVariant.Radial ? 0.35f : 0.7f);
		SetPanelAlpha(_topBar, v == HudVariant.Cluster ? 0.4f : 0f, v == HudVariant.Cluster ? 0.25f : 0f);
		SetupIcons();
		// Kopfzeilen schlanker: Symbole ohne Unterschrift (V1/V3), kürzere Texte der Automatik
		_iconLabels = v == HudVariant.Cluster;
		if (v != HudVariant.Cluster)
		{
			_autopilotBtn.Text = "AP"; _autopilotBtn.Sub = "Pilot"; _autopilotBtn.FontSize = 20;
			_autoMineBtn.Text = "AM"; _autoMineBtn.Sub = "Mining"; _autoMineBtn.FontSize = 20;
		}
		_reverse.Sub = "20 %";
		foreach (var l in new[] { _security, _wanted, _hitWarning, _escape, _mission, _route })
			l.AddThemeStyleboxOverride("normal", UiKit.Box(new Color(0.02f, 0.04f, 0.09f, v == HudVariant.Radial ? 0.35f : 0.55f), null, 8, 0, 2));
		if (v == HudVariant.Radial)
		{
			_radialBtn = new KitButton("", new Vector2(88, 88)) { Toggle = true, Name = "Radial" };
			_radialBtn.Symbol = g =>
			{
				var c = g.Size / 2f;
				g.DrawArc(c, 26, 0, Mathf.Tau, 40, _radialOpen ? UiKit.Green : UiKit.Cyan, 3f);
				for (int i = 0; i < 6; i++) { float a = Mathf.Tau * i / 6f - Mathf.Pi / 2f; g.DrawCircle(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 15f, 3.5f, UiKit.White); }
				string state = _autopilotBtn.On ? "AP an" : _autoMineBtn.On ? "AM an" : _radialOpen ? "zu" : "Aktion";
				UiKit.DrawText(g, 10, ThemeDB.FallbackFont, new Vector2(0, g.Size.Y - 6), state, 13, UiKit.Dim, HorizontalAlignment.Center, g.Size.X);
			};
			_radialBtn.Pressed += () => { _radialOpen = !_radialOpen; _radialBtn.On = _radialOpen; LayoutForData(force: true); };
			AddChild(_radialBtn);
			_items[HudItem.Radial] = _radialBtn;
			// Aktionen im Ring schließen ihn nach dem Tipp (Schalter im Gefecht bleiben offen)
			foreach (var b in new[] { _autopilotBtn, _autoMineBtn, _commandBtn, _fastBtn, _hamburger, _expand })
				b.Pressed += () => { if (_radialOpen) { _radialOpen = false; _radialBtn.On = false; LayoutForData(force: true); } };
		}
		if (v == HudVariant.Cluster)
		{
			// Zielkarte: Tipp klappt auf/zu
			_card.MouseFilter = MouseFilterEnum.Stop;
			_card.GuiInput += e =>
			{
				bool up = e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } || e is InputEventScreenTouch { Pressed: false };
				if (up) { _cardOpen = !_cardOpen; LayoutForData(force: true); }
			};
		}
	}

	bool _iconLabels = true;

	/// <summary>Deckkraft der Glasflächen in der Vorgabe-Oberfläche (V2 mit dem Glas aus V3).</summary>
	public const float GlassAlpha = 0.4f;

	/// <summary>UI-Entscheidung „Symbole zur Vereinfachung“: Symbol statt Text auf den Tasten; Text bleibt als feste Kennung (Selbsttest), Erklärtext beim langen Drücken.</summary>
	void SetupIcons()
	{
		void I(KitButton b, string icon, bool tip = true) { b.Symbol = null; b.Icon = icon; if (tip) b.Tip = KitIcon.Tip(icon); }
		I(_power, "power"); I(_nextEnemy, "nextenemy"); I(_aimAssist, "aim"); I(_autoFire, "autofire"); I(_surrender, "surrender");
		I(_stationAttack, "attack_station", tip: false); I(_gateAttack, "attack_gate", tip: false);   // zwei Tipps (KitConfirm): kein Erklärtext, er würde das Scharfmachen schlucken
		I(_allFire, "fire", tip: false);   // langes Drücken schaltet Dauerfeuer
		I(_expand, "expand"); I(_autopilotBtn, "autopilot"); I(_autoMineBtn, "automine");
		I(_commandBtn, "command"); I(_fastBtn, "time"); I(_hamburger, "pause"); I(_scanBtn, "menu");
		_shieldFocus.Tip = KitIcon.Tip("shield");   // die Raute auf der Taste ist das Symbol
		_autopilotBtn.Sub = ""; _autoMineBtn.Sub = "";
		_power.Sub = ""; _nextEnemy.Sub = ""; _aimAssist.Sub = ""; _autoFire.Sub = ""; _surrender.Sub = "";
	}
	/// <summary>Symboltasten der Kopfzeile: Zeichnung für 72 breit, in schmaleren Tasten mittig; ohne Unterschrift etwas tiefer (V1/V3).</summary>
	void IconOffset(KitButton g) { if (Slim) g.DrawSetTransform(new Vector2((g.Size.X - 72f) / 2f, _iconLabels ? -2f : 8f)); }
	void IconLabel(KitButton g, string text)
	{
		if (!_iconLabels) { g.DrawSetTransform(Vector2.Zero); return; }
		UiKit.DrawText(g, 10, ThemeDB.FallbackFont, new Vector2(2, 56), text, 13, UiKit.Dim, HorizontalAlignment.Center, 68);
		g.DrawSetTransform(Vector2.Zero);
	}

	static void SetPanelAlpha(Control win, float bgA, float borderA)
	{
		if (win.GetChildCount() == 0 || win.GetChild(0) is not Panel p) return;
		if (p.GetThemeStylebox("panel") is StyleBoxFlat sb)
		{
			var n = (StyleBoxFlat)sb.Duplicate();
			n.BgColor = new Color(n.BgColor, bgA);
			n.BorderColor = new Color(n.BorderColor, borderA);
			p.AddThemeStyleboxOverride("panel", n);
		}
	}

	/// <summary>Nach <see cref="Relayout"/>: Teile, die die Variante anders zeigt (Statusanzeige, Zielkarte in Größe der Anordnung).</summary>
	void RelayoutVariant(FlightHudLayout layout)
	{
		if (Var == HudVariant.Current || _miniTap is null || _mini is null) return;
		var s = layout[HudItem.Status];
		_miniTap.Position = new Vector2(s.X, s.Y);
		_miniTap.CustomMinimumSize = new Vector2(s.W, s.H); _miniTap.Size = new Vector2(s.W, s.H);
		bool strip = Var == HudVariant.Cluster;   // V2: Balken in der 48 hohen Leiste, Tippfläche darunter verlängert
		_mini.Position = new Vector2(0, strip ? 3f : 0f); _mini.Size = new Vector2(s.W, strip ? FlightHudLayout.StripH - 6f : s.H);
		_mini.Heat = _layoutHeat;
		_mini.ShieldMark = _layoutShield;
		_shieldRowDiamond.Position = _mini.Position + _mini.ShieldAnchor(14f);
		if (!layout.Hidden(HudItem.Card))
		{
			var c = layout[HudItem.Card];
			_card.CustomMinimumSize = new Vector2(c.W, c.H); _card.Size = new Vector2(c.W, c.H);
			_cardFull = c.H >= 100f;
			CompactCard();
			float tw = _cardFull ? c.W - 84f : c.W - 24f;
			foreach (var l in new Control[] { _tName, _tInfo, _tArc, _tCombat }) l.CustomMinimumSize = new Vector2(tw, 0);
			_tOdds.CustomMinimumSize = new Vector2(_cardFull ? c.W - 24f : tw, 0);
			if (_tName.GetParent() is Control tv) tv.Size = new Vector2(_cardFull ? c.W - 24f : tw, tv.Size.Y);
			_radar.Position = new Vector2(c.W - 72f, 6f);
		}
		if (_radialBtn is not null && layout.Has(HudItem.Radial))
		{
			var r = layout[HudItem.Radial];
			_radialBtn.Position = new Vector2(r.X, r.Y);
		}
	}

	/// <summary>Am Ende von <see cref="ApplyHidden"/>: alles, was die Varianten-Anordnung verbirgt, bleibt verborgen; Statuskarte → kleine Anzeige.</summary>
	void ApplyHiddenVariant(FlightHudLayout l)
	{
		if (Var == HudVariant.Current) return;
		foreach (var (item, c) in _items)
			if (l.Hidden(item) && item is not (HudItem.Status or HudItem.ScanPanel)) c.Visible = false;
		if (l.Hidden(HudItem.Attack)) { _stationAttack.Visible = false; _gateAttack.Visible = false; }
		if (l.Hidden(HudItem.Context)) _wingAttack.Visible = false;
		// Tasten, die nur die Varianten verbergen (Ring zu): beim Öffnen wieder zeigen
		foreach (var it in new[] { HudItem.Power, HudItem.Command, HudItem.Fast, HudItem.Hamburger })
			if (!l.Hidden(it)) _items[it].Visible = true;
		_status.Visible = false;
		if (_miniTap is not null) _miniTap.Visible = !_scanOpen && !_hailOpen;
		_topBar.Visible = !l.Hidden(HudItem.TopBar);
		if (!l.Hidden(HudItem.Card)) _card.Visible = true;
		if (_radialBtn is not null) { _radialBtn.Visible = !l.Hidden(HudItem.Radial); _radialBtn.QueueRedraw(); }
	}

	bool _cardFull = true;
	/// <summary>Eingeklappte/schmale Zielkarte: nur Name und Infozeile (die übrigen Zeilen setzt <see cref="Apply"/> jedes Mal neu).</summary>
	void CompactCard()
	{
		if (Var == HudVariant.Current) return;
		if (!_cardFull) foreach (var l in new Control[] { _tArc, _tCombat, _tOdds, _tSite }) l.Visible = false;
		_radar.Visible = _cardFull;
	}

	/// <summary>Am Ende von <see cref="Apply"/>: Werte der kleinen Statusanzeige; Karte ohne Ziel aus.</summary>
	void ApplyVariant(FlightHudData d)
	{
		CompactCard();
		if (Slim)
		{
			// Symboltasten: nur Zahlen bzw. kurze Zustände in der Unterzeile
			_fastBtn.Sub = d.FastLocked ? "gesperrt" : d.FastOn ? "×10" : "";
			_scanBtn.Sub = d.ScanHostile > 0 ? $"{d.ScanHostile} feindl." : "";
			_power.Sub = d.PowerMode switch { PowerMode.Weapons => "Waffen", PowerMode.Shield => "Schild", PowerMode.Engine => "Antrieb", _ => "" };
			_nextEnemy.Sub = ""; _aimAssist.Sub = ""; _autoFire.Sub = d.AutoFireOn ? "AN" : ""; _surrender.Sub = "";
			if (_stationAttack.Text != "Wirklich?") _stationAttack.Sub = d.StationVerdict.Count > 0 && d.StationCrime ? "Verbr." : d.StationHopeless ? "aussichtsl." : "";
			if (_gateAttack.Text != "Wirklich?") _gateAttack.Sub = d.GateAttackBlocked.Length > 0 ? "gesperrt" : "";
			_expand.Sub = $"{d.Bays.Count}";
			string verb = d.ContextVerb.Length > 0 ? d.ContextVerb : d.ContextLabel.Split(':')[0];
			_contextBtn.Icon = verb switch { "Andocken" or "Zu klein" => "dock", "Springen" => "gate", "Funk" => "hail", _ => "" };
			_contextBtn.AlignLeft = _contextBtn.Icon.Length > 0;
			_contextBtn.Tip = KitIcon.Tip(_contextBtn.Icon);
		}
		if (_mini is null) return;
		_mini.HullPct = Math.Clamp(d.Hull, 0f, 100f);
		_mini.ShieldPct = d.ShieldMax > 0f ? 100f * d.Shield / d.ShieldMax : -1f;
		_mini.FuelPct = d.FuelActive && d.FuelCapacity > 0f ? 100f * d.Fuel / d.FuelCapacity : -1f;
		_mini.PowerPct = d.PowerOutput > 0f ? 100f * d.PowerDraw / d.PowerOutput : 100f;
		_mini.HeatPct = d.HeatShare * 100f;
		_mini.CargoUsed = d.CargoUsed; _mini.CargoCap = d.CargoCap;
		_mini.Over = d.PowerDraw > d.PowerOutput;
		_mini.QueueRedraw();
	}

	static readonly HashSet<string> FadeNames = new();
	/// <summary>V1: nach <see cref="IdleFadeSeconds"/> ohne Eingabe (und ohne Gefecht) treten Anzeigen und ungenutzte Tasten zurück; jede Berührung holt sie.</summary>
	public const double IdleFadeSeconds = 4.0;
	public const float IdleFadeAlpha = 0.3f;
	/// <summary>Selbsttest/Fotos: aktuelle Deckkraft der zurückgetretenen Teile (1 = voll).</summary>
	public float TestFade => _fade;

	void ProcessVariant(double delta)
	{
		if (Var != HudVariant.Minimal || _miniTap is null) return;
		_idle += delta;
		bool calm = !_layoutCtx.Combat && !_shelfOpen && !_scanOpen && !_hailOpen && !_autopilotBtn.On;
		float want = calm && _idle >= IdleFadeSeconds ? IdleFadeAlpha : 1f;
		float step = (float)delta * (want < _fade ? 1.2f : 6f);
		_fade = want < _fade ? MathF.Max(want, _fade - step) : MathF.Min(want, _fade + step);
		ApplyFade();
	}

	/// <summary>Fotos/Selbsttest: wie eine Berührung — alles sofort wieder voll sichtbar.</summary>
	public void TestWake() { _idle = 0; _fade = 1f; if (Var == HudVariant.Minimal && _miniTap is not null) ApplyFade(); }

	void ApplyFade()
	{
		foreach (var c in new Control[] { _miniTap!, _chip, _credits, _security, _commandBtn, _fastBtn, _hamburger, _power, _shieldFocus, _scanBtn, _turnL, _turnR, _reverse, _slider })
			c.Modulate = new Color(1, 1, 1, _fade);
		foreach (var b in new[] { _autopilotBtn, _autoMineBtn }) b.Modulate = new Color(1, 1, 1, b.On ? 1f : _fade);
		foreach (var g in _groupButtons) g.Modulate = new Color(1, 1, 1, _fade);
	}

	public override void _Input(InputEvent e)
	{
		if (Var != HudVariant.Minimal) return;
		if (e is InputEventScreenTouch or InputEventMouseButton or InputEventKey or InputEventScreenDrag) _idle = 0;
	}

	/// <summary>Kleine Statusanzeige der schlanken Varianten: V1 sechs dünne Balken, V2 zwei Reihen in der Infoleiste, V3 Ring.</summary>
	sealed partial class MiniStatus : Control
	{
		readonly HudVariant _v;
		public float HullPct, ShieldPct = -1f, FuelPct = -1f, PowerPct, HeatPct, CargoUsed, CargoCap;
		public bool Heat, Over;
		/// <summary>Richtungsschilde: an der Stelle des Kürzels „S“ steht die Raute (eigenes Steuerelement darüber).</summary>
		public bool ShieldMark;
		/// <summary>Lage der Raute (Kantenmaß <paramref name="d"/>) in dieser Anzeige: wo sonst „S“ steht.</summary>
		public Vector2 ShieldAnchor(float d)
		{
			int n = Rows().Length;
			if (_v == HudVariant.Cluster) { int per = (n + 1) / 2; float cw = Size.X / per, rh = Size.Y / 2f; return new Vector2(cw * 1 + 1f, rh / 2f - d / 2f); }
			if (_v == HudVariant.Radial) return new Vector2(Size.X - d, 0f);
			float row = Size.Y / n; return new Vector2(0f, row * 1.5f - d / 2f);
		}
		public MiniStatus(HudVariant v) { _v = v; }

		static Color HullCol(float p) => p > 60f ? UiKit.Green : p > 30f ? UiKit.Orange : UiKit.Red;
		static readonly Color Back = new(1f, 1f, 1f, 0.12f);

		(string Key, string Val, float Pct, Color Col)[] Rows()
		{
			var rows = new List<(string, string, float, Color)>
			{
				("H", $"{HullPct:0}", HullPct, HullCol(HullPct)),
				("S", ShieldPct < 0f ? "–" : $"{ShieldPct:0}", Math.Max(0f, ShieldPct), UiKit.Cyan),
			};
			if (FuelPct >= 0f) rows.Add(("T", $"{FuelPct:0}", FuelPct, FuelPct < 20f ? UiKit.Red : UiKit.Orange));
			rows.Add(("L", $"{PowerPct:0}", Math.Min(100f, PowerPct), Over ? UiKit.Red : new Color(1f, 0.85f, 0.4f)));
			if (Heat) rows.Add(("W", $"{HeatPct:0}", HeatPct, HeatPct >= 70f ? UiKit.Red : new Color(0.95f, 0.6f, 0.3f)));
			rows.Add(("F", CargoCap > 0f ? $"{CargoUsed:0}/{CargoCap:0}" : "–", CargoCap > 0f ? 100f * CargoUsed / CargoCap : 0f, new Color(0.6f, 0.8f, 0.6f)));
			return rows.ToArray();
		}

		public override void _Draw()
		{
			var font = ThemeDB.FallbackFont;
			DrawnText.Clear(this);   // gemeldete Texte dieses Bildes (das ausgelassene „S“ der Raute bliebe sonst gemeldet stehen)
			var rows = Rows();
			if (_v == HudVariant.Radial) { DrawRing(rows, font); return; }
			if (_v == HudVariant.Cluster)
			{
				// zwei Reihen à drei Zellen: Kürzel, Balken, Wert
				int per = (rows.Length + 1) / 2;
				float cw = Size.X / per, rh = Size.Y / 2f;
				for (int i = 0; i < rows.Length; i++)
				{
					var (k, v, p, col) = rows[i];
					float x = (i % per) * cw, y = (i / per) * rh;
					if (!(ShieldMark && k == "S")) UiKit.DrawText(this, 30 + i * 2, font, new Vector2(x + 4, y + rh / 2f + 5), k, 13, UiKit.Dim);
					// Zelle: Kürzel · Balken · Wert rechtsbündig mit 10 px Abstand zur nächsten Zelle (ui-check: „100“ lag über dem „S“ daneben)
					float vw = MathF.Min(46f, cw * 0.32f), bx = x + 20, bw = MathF.Max(8f, cw - 20 - vw - 14);
					DrawRect(new Rect2(bx, y + rh / 2f - 4, bw, 8), Back);
					DrawRect(new Rect2(bx, y + rh / 2f - 4, bw * Math.Clamp(p, 0f, 100f) / 100f, 8), col);
					UiKit.DrawText(this, 31 + i * 2, font, new Vector2(x + cw - 10 - vw, y + rh / 2f + 5), v, 11, new Color(UiKit.Dim, 0.85f), HorizontalAlignment.Right, vw);
				}
				return;
			}
			// V1: dünne Balken untereinander
			float row = Size.Y / rows.Length;
			for (int i = 0; i < rows.Length; i++)
			{
				var (k, v, p, col) = rows[i];
				float y = i * row + row / 2f;
				if (!(ShieldMark && k == "S")) UiKit.DrawText(this, 30 + i * 2, font, new Vector2(0, y + 4.5f), k, 11, UiKit.Dim);
				float bx = 14, bw = Size.X - 14 - 52;
				DrawRect(new Rect2(bx, y - 2.5f, bw, 5), Back);
				DrawRect(new Rect2(bx, y - 2.5f, bw * Math.Clamp(p, 0f, 100f) / 100f, 5), col);
				UiKit.DrawText(this, 31 + i * 2, font, new Vector2(Size.X - 48, y + 4.5f), v, 11, new Color(UiKit.Dim, 0.85f), HorizontalAlignment.Right, 48f);
			}
		}

		void DrawRing((string Key, string Val, float Pct, Color Col)[] rows, Font font)
		{
			// konzentrische Bögen (270°, Öffnung unten): außen Hülle, dann Schild, Treibstoff, Leistung; Mitte Fracht
			var c = Size / 2f;
			float r = MathF.Min(Size.X, Size.Y) / 2f - 4f;
			int k = 0;
			foreach (var row in rows)
			{
				if (row.Key is "F" or "W") continue;
				float rr = r - k * 9f;
				if (rr < 14f) break;
				float a0 = Mathf.DegToRad(135f), span = Mathf.DegToRad(270f);
				DrawArc(c, rr, a0, a0 + span, 40, new Color(1, 1, 1, 0.1f), 5f, true);
				if (row.Pct > 0.5f) DrawArc(c, rr, a0, a0 + span * Math.Clamp(row.Pct, 0f, 100f) / 100f, 40, row.Col, 5f, true);
				k++;
			}
			string cargo = CargoCap > 0f ? $"{CargoUsed:0}/{CargoCap:0}" : "–";
			UiKit.DrawText(this, 30, font, new Vector2(0, c.Y + 5), cargo, 12, UiKit.White, HorizontalAlignment.Center, Size.X);
			UiKit.DrawText(this, 31, font, new Vector2(0, Size.Y - 2), $"H {HullPct:0} %", 12, HullCol(HullPct), HorizontalAlignment.Center, Size.X);
		}
	}
}
