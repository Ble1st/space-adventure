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
/// Flotte: Schiffsoptionen je Schiff (docs/FLOTTEN.md Abschnitt 23) — Schalter „Immer tarnen“ und „Heimatbasis: … · ändern“ (Auswahlliste wie die
/// Zielwahl der Befehle). Alles läuft über <see cref="CloakAuto"/> und <see cref="ShipHome"/> im Core; die Oberfläche zeigt nur und ruft auf.
/// </summary>
public sealed partial class FleetScreen
{
	/// <summary>Marke der Heimatbasis-Auswahl in <c>_pending</c> (kein Befehl).</summary>
	public const string HomePick = "@home";

	/// <summary>Selbsttest: Schalter „Immer tarnen“ und Heimatbasis-Taste.</summary>
	public KitButton? TestCloakButton { get; private set; }
	public KitButton? TestHomeButton { get; private set; }
	/// <summary>Selbsttest: Heimatbasis-Auswahl öffnen (wie der Tipp).</summary>
	public void TestOpenHomePick() { _pending = _pending == HomePick ? null : HomePick; _message = ""; _group.Clear(); Invalidate(); }

	/// <summary>Selbsttest: anderes Schiff wählen wie ein Tipp auf die Listenzeile.</summary>
	public void TestPickShip(ShipId id) { Select(id); Invalidate(); }

	/// <summary>Zeile mit den beiden Optionen; liefert die Unterkante.</summary>
	float BuildShipOptions(Control det, Universe u, Ship ship, float y)
	{
		At(det, Text("Optionen", 14, Cyan), 14, y + 18, 86, 20);
		string? issue = CloakAuto.SetIssue(u, ship);
		bool on = ship.AutoCloak;
		var cloak = At(det, new KitButton("Immer tarnen", new Vector2(190, 56)) { FontSize = 14, AlignLeft = false,
			State = issue is not null && !on ? KitButtonState.Disabled : on ? KitButtonState.On : KitButtonState.Normal,
			Sub = Shorten(issue is not null && !on ? issue : CloakAuto.Describe(u, ship), 26) }, 104, y);
		if (issue is null || on) cloak.Pressed += () => { bool ok = CloakAuto.Set(u, ship, !ship.AutoCloak, out var m); Say(m, ok); };
		TestCloakButton = cloak;

		var home = ShipHome.Current(u, ship);
		string name = home is null ? "keine erreichbar" : StationNames.WithoutOwner(u, home);
		var hb = At(det, new KitButton(Shorten($"Heimatbasis: {name}", 30), new Vector2(298, 56)) { FontSize = 14,
			State = _pending == HomePick ? KitButtonState.On : KitButtonState.Normal,
			Sub = ship.HomeChosen ? "gewählt · ändern" : "Kaufort · ändern" }, 300, y);
		hb.Pressed += () => TestOpenHomePick();
		TestHomeButton = hb;
		return y + 62f;
	}

	/// <summary>Auswahlliste der Heimatbasis (Schritt statt Zielwahl): erste Taste nimmt die Wahl zurück, danach die möglichen Stationen.</summary>
	float BuildHomePick(Control det, Universe u, Ship ship, float y)
	{
		_targetButtons.Clear();
		var scroll = At(det, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, MouseFilter = MouseFilterEnum.Pass }, 14, y, 596, 124);
		var grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore };
		grid.AddThemeConstantOverride("h_separation", 6);
		grid.AddThemeConstantOverride("v_separation", 6);
		scroll.AddChild(grid);
		var reset = new KitButton("Automatisch", new Vector2(194, 56)) { FontSize = 13, Sub = "Kaufort/nächste Reparatur", State = ship.HomeChosen ? KitButtonState.Normal : KitButtonState.Disabled };
		if (ship.HomeChosen) reset.Pressed += () => { ShipHome.Reset(ship); _pending = null; Say("Heimatbasis wieder automatisch.", true); };
		grid.AddChild(reset); _targetButtons.Add(reset);
		var cands = ShipHome.Candidates(u, ship);
		foreach (var st in cands)
		{
			bool cur = ship.HomeChosen && ship.HomeBase == st.Id;
			var b = new KitButton(Shorten(StationNames.WithoutOwner(u, st), 22), new Vector2(194, 56)) { FontSize = 13, Sub = Shorten(SectorName(u, st.Sector), 24), State = cur ? KitButtonState.On : KitButtonState.Normal };
			var sid = st.Id;
			b.Pressed += () =>
			{
				if (!u.Stations.TryGetValue(sid, out var s2)) return;
				bool ok = ShipHome.Set(u, ship, s2, out var m);
				if (ok) _pending = null;
				Say(m, ok);
			};
			grid.AddChild(b); _targetButtons.Add(b);
		}
		if (cands.Count == 0) At(det, Text("Keine mögliche Station (eigene oder mit Hangar, bekannt, erreichbar, nicht feindlich).", 14, Dim), 14, y + 64, 590, 20);
		return y + 130f;
	}
}
