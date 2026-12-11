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
/// Kommandozentrale „Besitz → Verbände“ (Handytest: „Eigener UI-Screen für Verbandbildung mit Befehl für ganzen Verband und Mehrfachauswahl eigener
/// Schiffe“): links die eigenen Schiffe zum Antippen (Mehrfachauswahl, oben „Alle/Keine/Freie“ und die bestehenden Verbände als Schnellwahl), rechts der
/// Verband aus der Auswahl (Anführer, Formation, bilden, hinzufügen, entfernen, auflösen) und ein Befehl an die ganze Auswahl. Alles wirkt über die
/// Core-API (<see cref="FleetSelection"/>, <see cref="Squadrons"/>, <see cref="Commands"/>) — Befehlskapazität und ehrliche Kapazität gelten unverändert.
/// </summary>
public sealed partial class SquadronScreen : CommandScreen, ISessionScreen
{
	public override string Id => "cc.squadrons";
	public void ResetSession() { _sel.Clear(); _leader = null; _formation = Formation.Wedge; _pending = null; _message = ""; _msgOk = true; }

	readonly HashSet<int> _sel = new();
	ShipId? _leader;
	Formation _formation = Formation.Wedge;
	/// <summary>Selbsttest: gewählte Formation für einen neuen Verband (und Nachsetzen, wenn ein Tipp unter Last verloren ging).</summary>
	public Formation TestFormation { get => _formation; set { _formation = value; Invalidate(); } }
	string? _pending;
	string _message = "";
	bool _msgOk = true;

	/// <summary>Befehle im Raster (Reihenfolge); mit Ziel → Zielliste darunter.</summary>
	static readonly string[] Kinds = { CommandKinds.Hold, CommandKinds.Return, CommandKinds.GoTo, CommandKinds.Patrol, CommandKinds.Guard, CommandKinds.Escort,
		CommandKinds.Follow, CommandKinds.Trade, CommandKinds.Mine, CommandKinds.Attack, CommandKinds.Supply };
	static readonly string[] Targeted = { CommandKinds.GoTo, CommandKinds.Patrol, CommandKinds.Guard, CommandKinds.Escort, CommandKinds.Follow, CommandKinds.Attack };

	readonly Dictionary<string, KitButton> _buttons = new();
	readonly Dictionary<int, KitButton> _shipButtons = new();
	readonly List<KitButton> _targetButtons = new();

	/// <summary>Selbsttest: Taste („alle“, „keine“, „freie“, „anfuehrer“, „formation“, „bilden“, „hinzu“, „entfernen“, „aufloesen“, „cmd:&lt;Befehl&gt;“).</summary>
	public KitButton? TestButton(string key) => _buttons.TryGetValue(key, out var b) && IsInstanceValid(b) ? b : null;
	/// <summary>Selbsttest: Auswahltaste eines Schiffs.</summary>
	public KitButton? TestShipButton(ShipId id) => _shipButtons.TryGetValue(id.Value, out var b) && IsInstanceValid(b) ? b : null;
	/// <summary>Selbsttest: Zieltaste der laufenden Zielwahl.</summary>
	public KitButton? TestTargetButton(int i) => i >= 0 && i < _targetButtons.Count && IsInstanceValid(_targetButtons[i]) ? _targetButtons[i] : null;
	public IReadOnlyCollection<int> TestSelection => _sel;
	public string TestMessage => _message;
	public bool TestMessageOk => _msgOk;
	public ShipId? TestLeader => _leader;

	/// <summary>Selbsttest/Prüfwerkzeug: Befehl wählen wie ein Tipp im Raster.</summary>
	public void TestChoose(string kind) => Choose(Ctx.U, kind);

	/// <summary>Wählt Schiffe vor (aus der Flotte).</summary>
	public void Preselect(IEnumerable<ShipId> ids) { _sel.Clear(); foreach (var id in ids) _sel.Add(id.Value); _leader = null; _pending = null; _message = ""; }

	protected override string HeaderInfo(Universe u, string playerSector) => $"Verbände & Mehrfachauswahl · aktuell: {playerSector}";

	protected override void BuildContent(Control inner)
	{
		var u = Ctx.U;
		_buttons.Clear(); _shipButtons.Clear(); _targetButtons.Clear();
		var owned = PlayerFleet.Owned(u).OrderBy(s => s.Id.Value).ToList();
		_sel.RemoveWhere(v => !owned.Any(s => s.Id.Value == v));
		var sel = FleetSelection.Ships(u, _sel.Select(v => new ShipId(v)));
		if (_leader is { } l0 && !sel.Any(s => s.Id == l0)) _leader = null;
		_leader ??= DefaultLeader(u, sel);
		var leader = _leader is { } lid && u.Ships.TryGetValue(lid, out var ls) ? ls : null;

		bool narrow = Narrow(inner);
		float lw = narrow ? InnerW(inner) - 24f : 368f;
		var (capShips, capSquads) = Commands.Capacity(u, u.PlayerActor);
		var squads = Squadrons.Of(u, u.PlayerActor);
		At(inner, Text("Mehrfachauswahl", 18, Cyan), 12, 6, 220, 24);
		At(inner, Text(KitButton.Fit(ThemeDB.FallbackFont, $"{sel.Count} gewählt · Einzelbefehle {Commands.Commanded(u, u.PlayerActor)}/{capShips} · Verbände {squads.Count}/{capSquads}", 13, lw), 13, Dim), 12, 32, lw, 18);
		float bw = (lw - 8f) / 3f;
		Btn(inner, "alle", "Alle", "", 12, 56, bw, () => { foreach (var s in owned) _sel.Add(s.Id.Value); });
		Btn(inner, "keine", "Keine", "", 12 + bw + 4, 56, bw, () => { _sel.Clear(); _pending = null; });
		Btn(inner, "freie", "Freie", "ohne Verband", 12 + 2 * (bw + 4), 56, bw, () => { _sel.Clear(); foreach (var s in owned.Where(s => s.Squadron.Value == 0)) _sel.Add(s.Id.Value); });

		// Liste: Verbände als Schnellwahl, dann die Schiffe (Antippen = an/aus)
		int rows = squads.Count + owned.Count;
		float listH = narrow ? MathF.Min(300f, MathF.Max(1, rows) * 70f - 6f) : InnerH(inner) - 132f;
		var scroll = At(inner, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, 12, 126, lw, listH);
		var list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
		list.AddThemeConstantOverride("separation", 6);
		scroll.AddChild(list);
		float rowW = lw - 16f;
		foreach (var sq in squads)
		{
			var members = sq.Members.Where(id => u.Ships.ContainsKey(id)).ToList();
			bool all = members.Count > 0 && members.All(id => _sel.Contains(id.Value));
			var b = new KitButton(KitButton.Fit(ThemeDB.FallbackFont, $"▣ {sq.Name} · {members.Count} Schiffe", 16, rowW - 24f), new Vector2(rowW, 64)) { AlignLeft = true, FontSize = 16,
				State = all ? KitButtonState.On : KitButtonState.Normal, Sub = Fit($"{CommandNames.Formation(sq.Formation)} · Anführer #{sq.Leader.Value}", 13, rowW - 24f) };
			var sid = sq.Id;
			b.Pressed += () =>
			{
				if (!u.Squadrons.TryGetValue(sid, out var q)) return;
				_sel.Clear(); foreach (var id in q.Members) _sel.Add(id.Value);
				_leader = q.Leader; _formation = q.Formation; Invalidate();
			};
			list.AddChild(b);
		}
		foreach (var s in owned)
		{
			bool on = _sel.Contains(s.Id.Value);
			var b = new KitButton(Fit($"{(on ? "✓ " : "")}{ShipNames.Display(u, s)}", 16, rowW - 24f), new Vector2(rowW, 64)) { AlignLeft = true, FontSize = 16,
				State = on ? KitButtonState.On : KitButtonState.Normal };
			string sq = Squadrons.Get(u, s) is { } q ? $"[{q.Name}{(q.Leader == s.Id ? ", Anf." : "")}] " : "";
			b.Sub = Fit(sq + (s.Id == u.PlayerShip ? "aktiv" : Commands.Describe(u, s)), 13, rowW - 24f);
			b.Detail = Fit($"{Where(u, s)} · Hülle {Hull(s)} %", 12, rowW - 24f);
			var id = s.Id;
			b.Pressed += () => { if (!_sel.Add(id.Value)) _sel.Remove(id.Value); _pending = null; Invalidate(); };
			_shipButtons[id.Value] = b;
			list.AddChild(b);
		}

		// ── Rechts: Verband aus der Auswahl und Befehl an die Auswahl ──
		float cw = narrow ? MathF.Max(618f, InnerW(inner) - 24f) : 618f;
		var det = narrow ? CardBg(inner, 12, 126 + listH + 10, cw, 506, Card) : CardBg(inner, 392, 6, 618, 506, Card);
		At(det, Text(sel.Count == 0 ? "Nichts gewählt — links Schiffe antippen" : $"Auswahl: {Commands.Count(sel.Count, "Schiff", "Schiffe")}", 18, White), 14, 8, 590, 24);

		// Verband
		var leaderSq = leader is not null ? Squadrons.Get(u, leader) : null;
		bool leads = leaderSq is not null && leaderSq.Leader == leader!.Id;
		var bLead = Btn(det, "anfuehrer", leader is null ? "Anführer" : $"Anführer #{leader.Id.Value}", leader is null ? "zuerst wählen" : Fit(ModelName(u, leader) + (sel.Count > 1 ? " · tippen = nächster" : ""), 12, 166), 14, 40, 190,
			() => CycleLeader(sel));
		if (sel.Count < 2) bLead.State = KitButtonState.Disabled;
		Btn(det, "formation", $"Formation", CommandNames.Formation(leads ? leaderSq!.Formation : _formation), 208, 40, 150, () =>
		{
			if (leads) { leaderSq!.Formation = (Formation)(((int)leaderSq.Formation + 1) % 4); _formation = leaderSq.Formation; }
			else _formation = (Formation)(((int)_formation + 1) % 4);
			Say($"Formation {CommandNames.Formation(leads ? leaderSq!.Formation : _formation)} (nur Darstellung).", true);
		});
		string? formIssue = leader is null ? "Schiffe wählen" : FleetSelection.FormIssue(u, leader, sel);
		var bForm = Btn(det, "bilden", "Verband bilden", formIssue is null ? $"{sel.Count} Schiffe" : Fit(formIssue, 12, 216), 362, 40, 242, () =>
		{
			var q = FleetSelection.Form(u, leader!, sel, _formation, out var m);
			Say(m, q is not null);
		});
		bForm.State = formIssue is null ? KitButtonState.Ready : KitButtonState.Disabled;

		var addable = leads ? sel.Where(s => s.Squadron.Value == 0 && s.Id != u.PlayerShip).ToList() : new List<Ship>();
		var bAdd = Btn(det, "hinzu", "Hinzufügen", leads ? (addable.Count > 0 ? $"{addable.Count} zu {Fit(leaderSq!.Name, 12, 110)}" : "keine freien gewählt") : "Anführer ohne Verband", 14, 110, 190, () =>
		{
			int n = FleetSelection.Add(u, leaderSq!, addable, out var m);
			Say(m, n > 0);
		});
		if (addable.Count == 0) bAdd.State = KitButtonState.Disabled;
		var removable = sel.Where(s => s.Squadron.Value != 0).ToList();
		var bRem = Btn(det, "entfernen", "Entfernen", removable.Count > 0 ? $"{removable.Count} aus Verband" : "keins im Verband", 208, 110, 190, () =>
		{
			int n = FleetSelection.Remove(u, removable, out var m);
			Say(m, n > 0);
		});
		if (removable.Count == 0) bRem.State = KitButtonState.Disabled;
		var disband = squads.Where(q => sel.Any(s => s.Id == q.Leader)).ToList();
		var bDis = Btn(det, "aufloesen", "Auflösen", disband.Count > 0 ? $"{disband.Count} Verb{(disband.Count == 1 ? "and" : "ände")}" : "Anführer wählen", 402, 110, 202, () =>
		{
			var msgs = new List<string>(); bool any = false;
			foreach (var q in disband) { bool ok = Squadrons.Disband(u, q, out var dm); any |= ok; msgs.Add(ok ? $"{q.Name} aufgelöst." : dm); }
			Say(string.Join(" ", msgs), any);
		});
		if (disband.Count == 0) bDis.State = KitButtonState.Disabled;

		// Befehl an die Auswahl
		At(det, Text(_pending is null ? "Befehl an die ganze Auswahl (Verband = ein Befehl)" : $"{CommandNames.Kind(_pending)}: Ziel wählen (oder Befehl erneut tippen)", 15, Cyan), 14, 182, 590, 20);
		int i = 0;
		foreach (var kind in Kinds)
		{
			if (!SpaceSim.Core.Simulation.OrderExecutors.Default.TryGet(kind, out var ex)) continue;
			bool capable = sel.Any(s => ex.Needs == Capability.None || s.Has(ex.Needs));
			var b = Btn(det, "cmd:" + kind, ButtonLabel(kind), "", 14 + (i % 6) * 98, 206 + (i / 6) * 68, 94, () => Choose(u, kind));
			b.FontSize = 14;
			b.State = !capable ? KitButtonState.Disabled : _pending == kind ? KitButtonState.On : KitButtonState.Normal;
			i++;
		}
		float ty = 206 + (i + 5) / 6 * 68f + 4f;
		if (_pending is { } pk && sel.Count > 0) ty = BuildTargets(det, u, sel, leader ?? sel[0], pk, ty);
		MessageLines(det, ty + 4);
		FitCard(det, ty + 4 + 44f);
	}

	static string ButtonLabel(string kind) => kind switch
	{
		CommandKinds.Patrol => "Streife",
		CommandKinds.Supply => "Versorgen",
		_ => CommandNames.Kind(kind),
	};

	ShipId? DefaultLeader(Universe u, IReadOnlyList<Ship> sel)
	{
		if (sel.Count == 0) return null;
		foreach (var s in sel) if (Squadrons.Get(u, s) is { } q && q.Leader == s.Id) return s.Id;
		if (sel.Any(s => s.Id == u.PlayerShip)) return u.PlayerShip;
		return sel[0].Id;
	}

	void CycleLeader(IReadOnlyList<Ship> sel)
	{
		if (sel.Count == 0) return;
		int k = _leader is { } l ? sel.ToList().FindIndex(s => s.Id == l) : -1;
		_leader = sel[(k + 1) % sel.Count].Id;
		Invalidate();
	}

	void Choose(Universe u, string kind)
	{
		var sel = FleetSelection.Ships(u, _sel.Select(v => new ShipId(v)));
		if (sel.Count == 0) { Say("Zuerst Schiffe wählen.", false); return; }
		if (Targeted.Contains(kind)) { _pending = _pending == kind ? null : kind; _message = ""; Invalidate(); return; }
		Run(u, sel, s => kind switch
		{
			CommandKinds.Hold => new HoldCommand(),
			CommandKinds.Return => new ReturnCommand(),
			CommandKinds.Trade => new TradeCommand(DefaultLimits(u, s)),
			CommandKinds.Mine => new MineCommand(DefaultLimits(u, s)),
			CommandKinds.Supply => new SupplyCommand(ThreatMap.Where(u, s).Sector),
			_ => null,
		});
	}

	static AutoLimits DefaultLimits(Universe u, Ship s) => new(s.Sector, u.Rules.AutoRadiusJumps, u.Rules.AutoMaxBuyFactor, u.Rules.AutoReserve);

	void Run(Universe u, IReadOnlyList<Ship> sel, Func<Ship, ShipCommand?> make)
	{
		var r = FleetSelection.Give(u, sel, make);
		_pending = null;
		Say(r.Message, r.Any);
		if (r.Any) foreach (var s in sel) if (s.Id == u.PlayerShip && s.Command is not null) Given?.Invoke(s.Id, r.Message);
	}

	/// <summary>Befehl ans aktive Schiff (Person an Bord) gegeben — Main startet den Befehlsstand (wie in der Flotte).</summary>
	public event Action<ShipId, string>? Given;

	float BuildTargets(Control det, Universe u, IReadOnlyList<Ship> sel, Ship lead, string kind, float y)
	{
		var options = new List<(string Label, string Sub, Func<Ship, ShipCommand?> Make, ShipCommand Probe)>();
		switch (kind)
		{
			case CommandKinds.GoTo:
			case CommandKinds.Guard:
				foreach (var st in u.Stations.Values.Where(s => !s.IsBuildSite && SpaceSim.Core.Intel.Knowledge.KnowsStation(u, s.Id))
					.OrderBy(s => Hops(u, lead.Sector, s.Sector)).ThenBy(s => s.Id.Value).Take(24))
				{
					var sid = st.Id;
					ShipCommand c = kind == CommandKinds.GoTo ? new GoToCommand(default, default, sid) : new GuardCommand(sid);
					options.Add((st.Name, SectorName(u, st.Sector), _ => c, c));
				}
				break;
			case CommandKinds.Patrol:
				foreach (var sec in u.Sectors.Values.OrderBy(s => Hops(u, lead.Sector, s.Id)).ThenBy(s => s.Id.Value))
				{
					ShipCommand c = new PatrolCommand(new[] { sec.Id });
					options.Add((sec.Name, "", _ => c, c));
				}
				break;
			case CommandKinds.Escort:
			case CommandKinds.Follow:
				foreach (var other in PlayerFleet.Owned(u).Where(s => !sel.Any(x => x.Id == s.Id)).OrderBy(s => s.Id.Value))
				{
					var oid = other.Id;
					ShipCommand c = kind == CommandKinds.Escort ? new EscortCommand(oid) : new FollowCommand(oid);
					options.Add((ShipNames.Display(u, other), other.Id == u.PlayerShip ? "aktiv" : Where(u, other), _ => c, c));
				}
				break;
			case CommandKinds.Attack:
				foreach (var t in FleetTargets.Attack(u, lead).Take(24)) { var c = t.Command; options.Add((t.Label, t.Sub, _ => c, c)); }
				break;
		}
		var scroll = At(det, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, 14, y, 596, 136);
		var grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
		grid.AddThemeConstantOverride("h_separation", 6);
		grid.AddThemeConstantOverride("v_separation", 6);
		scroll.AddChild(grid);
		foreach (var (label, sub, make, probe) in options)
		{
			bool ok = sel.Any(s => Commands.Check(u, s, probe) is null);
			var b = new KitButton(Fit(label, 13, 176), new Vector2(190, 64)) { FontSize = 13, Sub = Fit(sub, 12, 176), State = ok ? KitButtonState.Normal : KitButtonState.Disabled };
			if (ok) { var mk = make; b.Pressed += () => Run(u, FleetSelection.Ships(u, _sel.Select(v => new ShipId(v))), mk); }
			grid.AddChild(b);
			_targetButtons.Add(b);
		}
		if (options.Count == 0) At(det, Text("Keine möglichen Ziele.", 14, Dim), 14, y + 4, 400, 20);
		return y + 142f;
	}

	KitButton Btn(Control parent, string key, string label, string sub, float x, float y, float w, Action act)
	{
		var b = At(parent, new KitButton(label, new Vector2(w, 64)) { FontSize = 15, Sub = sub }, x, y);
		b.Pressed += () => { if (b.State == KitButtonState.Disabled) return; act(); Invalidate(); };
		_buttons[key] = b;
		return b;
	}

	void Say(string msg, bool ok) { _message = msg; _msgOk = ok; Invalidate(); }

	void MessageLines(Control det, float y)
	{
		if (_message.Length == 0) return;
		var lines = Wrap(_message, 13, 590);
		if (lines.Count > 2) lines = new List<string> { lines[0], KitButton.Fit(ThemeDB.FallbackFont, string.Join(" ", lines.Skip(1)), 13, 590) };
		for (int k = 0; k < lines.Count; k++) At(det, Text(lines[k], 13, _msgOk ? Green : Red), 14, y + k * 19, 590, 19);
	}

	static void FitCard(Control det, float h)
	{
		var size = new Vector2(det.Size.X, MathF.Max(det.Size.Y, h));
		det.CustomMinimumSize = size;
		det.Size = size;
	}

	static string Fit(string s, int size, float w) => KitButton.Fit(ThemeDB.FallbackFont, s, size, w);
	static int Hull(Ship s) => (int)MathF.Round(s.Hull / MathF.Max(1f, s.MaxHull) * 100f);
	static int Hops(Universe u, SectorId from, SectorId to) => from == to ? 0 : u.FindRoute(from, to)?.Count ?? int.MaxValue;
	static string ModelName(Universe u, Ship s) => ShipNames.Model(u, s);
	static string Where(Universe u, Ship s)
	{
		if (s.Transit is { } t) return $"→ {SectorName(u, t.ToSector)}";
		if (u.Stations.TryGetValue(s.DockedAt, out var st)) return $"angedockt: {st.Name}";
		return SectorName(u, s.Sector);
	}
}
