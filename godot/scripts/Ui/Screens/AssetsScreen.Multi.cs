using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// „Besitz → Schiffe“, Mehrfachwahl: Schalter oben, Schiffe in der Liste antippen = ankreuzen („3 gewählt“); mit der Auswahl ein Verband bilden
/// (<see cref="FleetSelection.Form"/>, Anführer und Formation wie im Verbandsbildschirm) oder EIN Befehl an alle (<see cref="FleetSelection.Give"/>,
/// Raster und Ziele aus dem Core: <see cref="FleetSelection.Kinds"/>/<see cref="FleetSelection.Targets"/>). Die Ergebniszeile nennt „n von m übernommen – Gründe“.
/// Ausschalten leert die Auswahl. Keine eigene Befehlslogik in der Ansicht.
/// </summary>
public sealed partial class AssetsScreen
{
	bool _multi;
	readonly HashSet<int> _msel = new();
	ShipId? _mLeader;
	Formation _mForm = Formation.Wedge;
	string? _mPending;
	string _mMsg = "";
	bool _mOk = true;
	readonly Dictionary<string, KitButton> _mButtons = new();
	readonly Dictionary<int, KitButton> _mRows = new();
	readonly List<KitButton> _mTargets = new();

	void ResetMulti() { _multi = false; _msel.Clear(); _mLeader = null; _mForm = Formation.Wedge; _mPending = null; _mMsg = ""; _mOk = true; }

	/// <summary>Selbsttest: Schalter „toggle“, Tasten („alle“, „keine“, „anfuehrer“, „formation“, „bilden“, „cmd:&lt;Befehl&gt;“), Schiffszeile, Zieltaste.</summary>
	public KitButton? TestMultiButton(string key) => _mButtons.TryGetValue(key, out var b) && IsInstanceValid(b) ? b : null;
	public KitButton? TestMultiRow(ShipId id) => _mRows.TryGetValue(id.Value, out var b) && IsInstanceValid(b) ? b : null;
	public KitButton? TestMultiTarget(int i) => i >= 0 && i < _mTargets.Count && IsInstanceValid(_mTargets[i]) ? _mTargets[i] : null;
	public bool TestMultiOn => _multi;
	public IReadOnlyCollection<int> TestMultiSelection => _msel;
	public string TestMultiMessage => _mMsg;
	public bool TestMultiMessageOk => _mOk;
	public Formation TestMultiFormation { get => _mForm; set { _mForm = value; Invalidate(); } }
	/// <summary>Selbsttest/ui-check: Mehrfachwahl ein-/ausschalten wie der Schalter.</summary>
	public void TestSetMulti(bool on) { _tab = "ships"; _detailShip = null; SetMulti(on); }
	/// <summary>Selbsttest/ui-check: Schiffe vorwählen.</summary>
	public void TestMultiSelect(IEnumerable<ShipId> ids) { foreach (var id in ids) _msel.Add(id.Value); Invalidate(); }

	KitButton MBtn(Control parent, string key, string label, string sub, float x, float y, float w, float h, Action act)
	{
		var b = At(parent, new KitButton(label, new Vector2(w, h)) { FontSize = 15, Sub = sub }, x, y);
		b.Pressed += () => { if (b.State == KitButtonState.Disabled) return; act(); Invalidate(); };
		_mButtons[key] = b;
		return b;
	}

	void SetMulti(bool on)
	{
		if (!on) ResetMulti(); else _multi = true;
		Invalidate();
	}

	/// <summary>Der Schalter neben den Reitern (nur im Reiter „Schiffe“).</summary>
	void BuildMultiToggle(Control inner)
	{
		var b = At(inner, new KitButton("Mehrfachwahl", new Vector2(190, 56)) { FontSize = 16, Sub = _multi ? "an · tippen = aus" : "aus", State = _multi ? KitButtonState.On : KitButtonState.Normal }, 556, 72);
		b.Pressed += () => SetMulti(!_multi);
		_mButtons["toggle"] = b;
	}

	void BuildShipsMulti(Control inner, Universe u)
	{
		_mRows.Clear(); _mTargets.Clear();
		var owned = PlayerFleet.Owned(u).OrderBy(s => s.Id.Value).ToList();
		_msel.RemoveWhere(v => !owned.Any(s => s.Id.Value == v));
		var sel = FleetSelection.Ships(u, _msel.Select(v => new ShipId(v)));
		if (_mLeader is { } l0 && !sel.Any(s => s.Id == l0)) _mLeader = null;
		_mLeader ??= DefaultMultiLeader(u, sel)?.Id;
		var leader = _mLeader is { } lid && u.Ships.TryGetValue(lid, out var ls) ? ls : null;

		bool narrow = Narrow(inner);
		float lw = narrow ? InnerW(inner) - 24f : 368f;
		float rowW = lw - 16f;

		// Zähler und Schnellwahl
		At(inner, Text(sel.Count == 0 ? "0 gewählt" : $"{sel.Count} gewählt", 18, sel.Count > 0 ? Cyan : Dim), 12, 134, lw, 24);
		float bw = (lw - 8f) / 2f;
		MBtn(inner, "alle", "Alle", "", 12, 160, bw, 56, () => { foreach (var s in owned) _msel.Add(s.Id.Value); });
		MBtn(inner, "keine", "Keine", "", 12 + bw + 8, 160, bw, 56, () => { _msel.Clear(); _mPending = null; });

		float listH = narrow ? MathF.Min(300f, MathF.Max(1, owned.Count) * 70f - 6f) : MathF.Max(120f, InnerH(inner) - 244f);
		var scroll = At(inner, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, 12, 222, lw, listH);
		var list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		list.AddThemeConstantOverride("separation", 6);
		scroll.AddChild(list);
		foreach (var s in owned)
		{
			bool on = _msel.Contains(s.Id.Value);
			bool active = s.Id == u.PlayerShip && !u.PlayerOnFoot && !u.PlayerSpectates;
			var b = new KitButton(Fit1($"{(on ? "☑" : "☐")} {ShipNames.Display(u, s)}", 16, rowW - 24f), new Vector2(rowW, 64)) { AlignLeft = true, FontSize = 16, State = on ? KitButtonState.On : KitButtonState.Normal };
			string sq = Squadrons.Get(u, s) is { } q ? $"[{q.Name}{(q.Leader == s.Id ? ", Anf." : "")}] " : "";
			b.Sub = Fit1(sq + (active ? "aktiv" : Commands.Describe(u, s)), 13, rowW - 24f);
			b.Detail = Fit1($"{StateText(s, active, s.DockedAt.Value != 0, u)} · Hülle {(int)MathF.Round(s.Hull / MathF.Max(1f, s.MaxHull) * 100f)} %", 12, rowW - 24f);
			var id = s.Id;
			b.Pressed += () => { if (!_msel.Add(id.Value)) _msel.Remove(id.Value); _mPending = null; Invalidate(); };
			_mRows[id.Value] = b;
			list.AddChild(b);
		}

		// Aktionskarte
		float cw = narrow ? MathF.Max(618f, InnerW(inner) - 24f) : 618f;
		float cy = narrow ? 222 + listH + 10 : 134;
		var det = CardBg(inner, narrow ? 12 : 392, cy, cw, 480, Card);
		At(det, Text(sel.Count == 0 ? "Nichts gewählt – links Schiffe antippen" : $"Auswahl: {Commands.Count(sel.Count, "Schiff", "Schiffe")}", 18, White), 14, 8, 590, 24);

		var leaderSq = leader is not null ? Squadrons.Get(u, leader) : null;
		bool leads = leaderSq is not null && leaderSq.Leader == leader!.Id;
		var bLead = MBtn(det, "anfuehrer", leader is null ? "Anführer" : $"Anführer #{leader.Id.Value}", leader is null ? "zuerst wählen" : Fit1(ShipNames.Model(u, leader) + (sel.Count > 1 ? " · tippen = nächster" : ""), 12, 166), 14, 40, 190, 56, () => CycleMultiLeader(sel));
		if (sel.Count < 2) bLead.State = KitButtonState.Disabled;
		MBtn(det, "formation", "Formation", CommandNames.Formation(leads ? leaderSq!.Formation : _mForm), 208, 40, 150, 56, () =>
		{
			if (leads) { leaderSq!.Formation = (Formation)(((int)leaderSq.Formation + 1) % 4); _mForm = leaderSq.Formation; }
			else _mForm = (Formation)(((int)_mForm + 1) % 4);
		});
		string? formIssue = leader is null ? "Schiffe wählen" : FleetSelection.FormIssue(u, leader, sel);
		var bForm = MBtn(det, "bilden", "Verband bilden", formIssue is null ? $"{sel.Count} Schiffe" : Fit1(formIssue, 12, 216), 362, 40, 242, 56, () =>
		{
			var q = FleetSelection.Form(u, leader!, sel, _mForm, out var m);
			MSay(m, q is not null);
		});
		bForm.State = formIssue is null ? KitButtonState.Ready : KitButtonState.Disabled;

		At(det, Text(_mPending is null ? "Befehl an die ganze Auswahl" : _mPending == MultiHomePick ? "Heimatbasis für die Auswahl wählen" : $"{CommandNames.Kind(_mPending)}: Ziel wählen (oder Befehl erneut tippen)", 15, Cyan), 14, 108, 590, 20);
		int i = 0;
		foreach (var kind in FleetSelection.Kinds)
		{
			if (!OrderExecutors.Default.TryGet(kind, out var ex)) continue;
			bool capable = sel.Any(s => ex.Capable(s)) && (kind != CommandKinds.Tow || u.Rules.TowFleet && sel.Any(s => s.Stats.TractorRange > 0f));
			string label = kind == CommandKinds.Patrol ? "Streife" : kind == CommandKinds.Supply ? "Versorgen" : CommandNames.Kind(kind);
			var b = MBtn(det, "cmd:" + kind, label, "", 14 + (i % 6) * 98, 130 + (i / 6) * 62, 94, 56, () => MChoose(u, kind));
			b.FontSize = 14;
			b.State = !capable ? KitButtonState.Disabled : _mPending == kind ? KitButtonState.On : KitButtonState.Normal;
			i++;
		}
		float ty = 130 + (i + 5) / 6 * 62f + 4f;
		ty = BuildMultiOptions(det, u, sel, ty);   // Optionen für alle: Immer tarnen, Heimatbasis
		if (_mPending == MultiHomePick && sel.Count > 0) ty = BuildMultiHomePick(det, u, sel, ty);
		else if (_mPending is { } pk && sel.Count > 0) ty = BuildMultiTargets(det, u, sel, leader ?? sel[0], pk, ty);
		if (_mMsg.Length > 0)
		{
			var lines = Wrap(_mMsg, 13, 590);
			if (lines.Count > 3) lines = new List<string> { lines[0], lines[1], KitButton.Fit(ThemeDB.FallbackFont, string.Join(" ", lines.Skip(2)), 13, 590) };
			for (int k = 0; k < lines.Count; k++) At(det, Text(lines[k], 13, _mOk ? Green : Red), 14, ty + 4 + k * 19, 590, 19);
			ty += lines.Count * 19f;
		}
		var size = new Vector2(cw, MathF.Max(120f, ty + 4 + 20f));
		det.CustomMinimumSize = size; det.Size = size;
	}

	static string Fit1(string s, int size, float w) => KitButton.Fit(ThemeDB.FallbackFont, s, size, w);

	void MSay(string msg, bool ok) { _mMsg = msg; _mOk = ok; }

	static Ship? DefaultMultiLeader(Universe u, IReadOnlyList<Ship> sel)
	{
		if (sel.Count == 0) return null;
		foreach (var s in sel) if (Squadrons.Get(u, s) is { } q && q.Leader == s.Id) return s;
		if (sel.Any(s => s.Id == u.PlayerShip)) return u.Ships[u.PlayerShip];
		return sel[0];
	}

	void CycleMultiLeader(IReadOnlyList<Ship> sel)
	{
		if (sel.Count == 0) return;
		int k = _mLeader is { } l ? sel.ToList().FindIndex(s => s.Id == l) : -1;
		_mLeader = sel[(k + 1) % sel.Count].Id;
	}

	void MChoose(Universe u, string kind)
	{
		var sel = FleetSelection.Ships(u, _msel.Select(v => new ShipId(v)));
		if (sel.Count == 0) { MSay("Zuerst Schiffe wählen.", false); return; }
		if (FleetSelection.Targeted.Contains(kind)) { _mPending = _mPending == kind ? null : kind; _mMsg = ""; return; }
		MRun(u, sel, s => FleetSelection.SimpleCommand(u, kind, s));
	}

	void MRun(Universe u, IReadOnlyList<Ship> sel, Func<Ship, ShipCommand?> make)
	{
		var r = FleetSelection.Give(u, sel, make);
		_mPending = null;
		MSay(FleetSelection.Summary(r, sel.Count), r.Any);
	}

	float BuildMultiTargets(Control det, Universe u, IReadOnlyList<Ship> sel, Ship lead, string kind, float y)
	{
		var options = FleetSelection.Targets(u, kind, sel, lead);
		var scroll = At(det, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, 14, y, 596, 136);
		var grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
		grid.AddThemeConstantOverride("h_separation", 6);
		grid.AddThemeConstantOverride("v_separation", 6);
		scroll.AddChild(grid);
		foreach (var (label, sub, probe) in options)
		{
			bool ok = sel.Any(s => Commands.Check(u, s, probe) is null);
			var b = new KitButton(Fit1(label, 13, 176), new Vector2(190, 64)) { FontSize = 13, Sub = Fit1(sub, 12, 176), State = ok ? KitButtonState.Normal : KitButtonState.Disabled };
			if (ok) { var p = probe; b.Pressed += () => { MRun(u, FleetSelection.Ships(u, _msel.Select(v => new ShipId(v))), _ => p); Invalidate(); }; }
			grid.AddChild(b);
			_mTargets.Add(b);
		}
		if (options.Count == 0) At(det, Text("Keine möglichen Ziele.", 14, Dim), 14, y + 4, 400, 20);
		return y + 142f;
	}
}
