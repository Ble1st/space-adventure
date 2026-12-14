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
/// Mehrfachwahl: Schiffsoptionen für alle gewählten Schiffe (docs/FLOTTEN.md Abschnitt 23): „Immer tarnen“ (alle an, sonst alle aus) und „Heimatbasis“
/// (Auswahlliste; Schiffe, für die die Station nicht geht, bleiben unverändert und werden in der Ergebniszeile genannt).
/// </summary>
public sealed partial class AssetsScreen
{
	/// <summary>Marke der Heimatbasis-Auswahl in <c>_mPending</c> (kein Befehl).</summary>
	public const string MultiHomePick = "@home";

	/// <summary>Zeile mit den beiden Optionen für die Auswahl; liefert die Unterkante.</summary>
	float BuildMultiOptions(Control det, Universe u, IReadOnlyList<Ship> sel, float y)
	{
		At(det, Text("Optionen für alle", 14, Cyan), 14, y + 2, 300, 18);
		y += 24f;
		bool any = sel.Count > 0;
		int withOn = sel.Count(s => s.AutoCloak), capable = sel.Count(s => CloakAuto.SetIssue(u, s) is null);
		bool allOn = any && withOn == sel.Count;
		string sub = !any ? "zuerst wählen" : capable == 0 ? "kein Tarnfeld" : allOn ? "alle an · tippen = aus" : $"{withOn} von {sel.Count} an · {capable} mit Tarnfeld";
		var cloak = MBtn(det, "optcloak", "Immer tarnen", Fit1(sub, 12, 166), 14, y, 190, 56, () =>
		{
			var (done, refused) = CloakAuto.SetAll(u, sel, !allOn, out var msg);
			MSay(msg, done > 0 || refused == 0);
		});
		if (!any || (capable == 0 && !allOn)) cloak.State = KitButtonState.Disabled;
		else if (allOn) cloak.State = KitButtonState.On;

		int chosen = sel.Count(s => s.HomeChosen);
		var home = MBtn(det, "opthome", "Heimatbasis", Fit1(!any ? "zuerst wählen" : chosen == 0 ? "ändern …" : $"{chosen} von {sel.Count} gewählt · ändern …", 12, 270), 212, y, 292, 56,
			() => { _mPending = _mPending == MultiHomePick ? null : MultiHomePick; _mMsg = ""; });
		if (!any) home.State = KitButtonState.Disabled;
		else if (_mPending == MultiHomePick) home.State = KitButtonState.On;
		return y + 62f;
	}

	/// <summary>Auswahlliste der Heimatbasis für die Auswahl: Stationen, die für mindestens ein gewähltes Schiff gehen; „Automatisch“ nimmt die Wahl zurück.</summary>
	float BuildMultiHomePick(Control det, Universe u, IReadOnlyList<Ship> sel, float y)
	{
		var scroll = At(det, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, 14, y, 596, 136);
		var grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
		grid.AddThemeConstantOverride("h_separation", 6);
		grid.AddThemeConstantOverride("v_separation", 6);
		scroll.AddChild(grid);
		var reset = new KitButton("Automatisch", new Vector2(190, 64)) { FontSize = 13, Sub = "Wahl zurücknehmen", State = sel.Any(s => s.HomeChosen) ? KitButtonState.Normal : KitButtonState.Disabled };
		if (sel.Any(s => s.HomeChosen)) reset.Pressed += () =>
		{
			foreach (var s in FleetSelection.Ships(u, _msel.Select(v => new ShipId(v)))) ShipHome.Reset(s);
			_mPending = null; MSay("Heimatbasis wieder automatisch.", true); Invalidate();
		};
		grid.AddChild(reset); _mTargets.Add(reset);
		var cands = u.Stations.Values.Where(st => sel.Any(s => ShipHome.Issue(u, s, st) is null))
			.OrderBy(st => u.FindRoute(sel[0].Sector, st.Sector)?.Count ?? int.MaxValue).ThenBy(st => st.Id.Value).ToList();
		foreach (var st in cands)
		{
			int fits = sel.Count(s => ShipHome.Issue(u, s, st) is null);
			var b = new KitButton(Fit1(StationNames.WithoutOwner(u, st), 13, 176), new Vector2(190, 64)) { FontSize = 13, Sub = Fit1($"{SectorName(u, st.Sector)} · {fits}/{sel.Count}", 12, 176) };
			var sid = st.Id;
			b.Pressed += () =>
			{
				if (!u.Stations.TryGetValue(sid, out var s2)) return;
				var (done, _) = ShipHome.SetAll(u, FleetSelection.Ships(u, _msel.Select(v => new ShipId(v))), s2, out var msg);
				if (done > 0) _mPending = null;
				MSay(msg, done > 0); Invalidate();
			};
			grid.AddChild(b); _mTargets.Add(b);
		}
		if (cands.Count == 0) At(det, Text("Keine mögliche Station für diese Auswahl.", 14, Dim), 14, y + 4, 400, 20);
		return y + 142f;
	}
}
