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
/// Schiffsmenü, Reiter „Befehl“: die Optionen „Immer tarnen“ und „Heimatbasis“ (docs/FLOTTEN.md Abschnitt 23). Anzeige und Aufruf von
/// <see cref="CloakAuto"/>/<see cref="ShipHome"/> — keine eigene Regel.
/// </summary>
public sealed partial class ShipMenuScreen
{
	bool _homePick;
	string _optMsg = "";
	bool _optOk = true;
	KitButton? _optCloak, _optHome;
	readonly List<KitButton> _optTargets = new();

	public KitButton? TestOptionCloak => _optCloak;
	public KitButton? TestOptionHome => _optHome;
	public IReadOnlyList<KitButton> TestOptionTargets => _optTargets;
	public string TestOptionMessage => _optMsg;

	/// <summary>Zustand der Optionen für die Signatur (Neuaufbau bei Änderung).</summary>
	string OptionsSig(Ship s) => $"{s.AutoCloak}{s.Cloaked}{s.HomeBase.Value}{s.HomeChosen}{_homePick}{_optMsg}";

	float BuildOptions(Control p, Universe u, Ship s, float w, float y)
	{
		_optCloak = null; _optHome = null; _optTargets.Clear();
		y += 8f;
		y = Line(p, y, w, "Optionen", "für dieses Schiff", Cyan);
		string? issue = CloakAuto.SetIssue(u, s);
		bool on = s.AutoCloak;
		var sid = s.Id;
		var cloak = At(p, new KitButton("Immer tarnen", new Vector2(300, 56)) { FontSize = 17,
			State = issue is not null && !on ? KitButtonState.Disabled : on ? KitButtonState.On : KitButtonState.Normal,
			Sub = KitButton.Fit(ThemeDB.FallbackFont, issue is not null && !on ? $"nicht möglich: {issue}" : CloakAuto.Describe(u, s), 13, 276) }, 0, y);
		if (issue is null || on)
			cloak.Pressed += () => { if (u.Ships.TryGetValue(sid, out var sh)) { _optOk = CloakAuto.Set(u, sh, !sh.AutoCloak, out _optMsg); Rebuild(); } };
		_optCloak = cloak;

		var home = ShipHome.Current(u, s);
		string name = home is null ? "keine erreichbar" : SpaceSim.Core.Model.StationNames.WithoutOwner(u, home);
		var hb = At(p, new KitButton(KitButton.Fit(ThemeDB.FallbackFont, $"Heimatbasis: {name}", 17, 410), new Vector2(436, 56)) { FontSize = 17,
			State = _homePick ? KitButtonState.On : KitButtonState.Normal, Sub = s.HomeChosen ? "gewählt · ändern" : "Kaufort · ändern" }, 316, y);
		hb.Pressed += () => { _homePick = !_homePick; Rebuild(); };
		_optHome = hb;
		y += 64f;
		if (_homePick)
		{
			float x = 0f;
			void Add(string label, string sub, bool enabled, Action act)
			{
				if (x + 236f > w) { x = 0f; y += 62f; }
				var b = At(p, new KitButton(KitButton.Fit(ThemeDB.FallbackFont, label, 15, 212), new Vector2(236, 56)) { FontSize = 15, Sub = KitButton.Fit(ThemeDB.FallbackFont, sub, 12, 212), State = enabled ? KitButtonState.Normal : KitButtonState.Disabled }, x, y);
				if (enabled) b.Pressed += () => act();
				_optTargets.Add(b);
				x += 242f;
			}
			Add("Automatisch", "Kaufort / nächste Reparatur", s.HomeChosen, () => { if (u.Ships.TryGetValue(sid, out var sh)) { ShipHome.Reset(sh); _optMsg = "Heimatbasis wieder automatisch."; _optOk = true; _homePick = false; Rebuild(); } });
			foreach (var st in ShipHome.Candidates(u, s))
			{
				var stid = st.Id;
				Add(SpaceSim.Core.Model.StationNames.WithoutOwner(u, st), u.Sectors.TryGetValue(st.Sector, out var sec) ? sec.Name : "", true, () =>
				{
					if (u.Ships.TryGetValue(sid, out var sh) && u.Stations.TryGetValue(stid, out var st2))
					{ _optOk = ShipHome.Set(u, sh, st2, out _optMsg); if (_optOk) _homePick = false; Rebuild(); }
				});
			}
			y += 62f;
		}
		if (_optMsg.Length > 0) y = Line(p, y + 2, w, "", _optMsg, _optOk ? Green : Red);
		return y;
	}
}
