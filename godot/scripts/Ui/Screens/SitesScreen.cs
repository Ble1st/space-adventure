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
/// Kommandozentrale „Baustellen“ (Baustellen-Paket, docs/UI.md „Baustellen sichtbar“): alle eigenen laufenden Bauten auf einen Blick — je Baustelle ein Balken mit dem
/// Gesamtstand (<see cref="ConstructionInfo"/>: Material 80 %, Montage 20 %), die fehlenden Waren, das Bauschiff mit Zustand, die Montage-Restzeit; „Hingehen“ setzt
/// den Autopiloten, „Bauschiff schicken“ gibt dem nächsten freien eigenen Bauschiff den Befehl „Bauen“ (<see cref="PlayerFounding.FreeBuilders"/>, <see cref="Commands.Give"/>).
/// Gründungen (Büro, Sitz, Behörde, Hauptquartier, Wache) und Wirtschaftsbauten stehen zusammen darin. Regeln nur im Core.
/// </summary>
public sealed partial class SitesScreen : CommandScreen, ISessionScreen
{
	public override string Id => "cc.sites";
	public void ResetSession() { _message = ""; }

	/// <summary>„Hingehen“: Autopilot zur Baustelle (Main setzt das Ziel und schließt die Zentrale).</summary>
	public event Action<NavTarget, StationId?>? AutopilotRequested;

	string _message = "";

	/// <summary>Selbsttest: Zahl der gezeigten Baustellen und ihre Texte.</summary>
	public int TestCount { get; private set; }
	public List<string> TestLines { get; } = new();
	/// <summary>Selbsttest: wie ein Tipp auf „Bauschiff schicken“ der ersten Baustelle.</summary>
	public string TestSendBuilder(StationId site) => SendBuilder(site);
	/// <summary>Selbsttest: wie ein Tipp auf „Hingehen“.</summary>
	public bool TestGoTo(StationId site) => GoTo(site);

	protected override string HeaderInfo(Universe u, string playerSector) => $"Eigene Bauten · {ConstructionInfo.OwnSites(u).Count} laufend";

	protected override void BuildContent(Control inner)
	{
		var u = Ctx.U;
		var sites = ConstructionInfo.OwnSites(u);
		TestCount = sites.Count;
		TestLines.Clear();
		float w = InnerW(inner) - 24f;
		if (sites.Count == 0)
		{
			WrappedText(inner, "Keine eigenen Baustellen. Gründungen (Büro, Firmensitz, Behörde, Hauptquartier, Wache) und Stationen unter „Bauen“ erscheinen hier, solange sie gebaut werden.", 24, 24, InnerW(inner) - 48f, 18, Dim);
			return;
		}
		var scroll = At(inner, new KitScroll { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }, 12, 12, w, InnerH(inner) - 24f);
		var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		list.AddThemeConstantOverride("separation", 10);
		scroll.AddChild(list);
		if (_message.Length > 0) list.AddChild(Text(_message, 14, Orange));
		foreach (var (site, info) in sites) list.AddChild(SiteCard(u, site, info, w - 12f));
	}

	Control SiteCard(Universe u, Station site, SiteStatus info, float w)
	{
		float cw = w - 32f;
		bool narrow = w < 720f;
		float h = narrow ? 252f : 190f;
		var card = new Control { CustomMinimumSize = new Vector2(w, h), MouseFilter = MouseFilterEnum.Pass };
		CardBg(card, 0, 0, w, h, Card_);
		string sector = u.Sectors.TryGetValue(site.Sector, out var sec) ? sec.Name : "?";
		At(card, Text(ConstructionInfo.Tag(u, site) ?? site.Name, 20, Cyan), 16, 8, cw, 28);
		At(card, Text($"{info.TypeName} · {sector} · Treuhandgeld {info.Escrow:0} Cr", 13, Dim), 16, 36, cw, 20);
		var bar = At(card, new KitBar(cw, 14, info.Assembling ? Green : Orange), 16, 60);
		bar.Set(info.Overall * 100f, null, 100f);
		string miss = info.Missing.Any() ? "Fehlt: " + string.Join(", ", info.Missing.Take(6).Select(l => $"{l.Required - l.Delivered:0} {l.Name}")) + (info.Missing.Count() > 6 ? " …" : "") : "Material komplett";
		float y = WrappedText(card, miss, 16, 80, cw, 14, info.Missing.Any() ? White : Green, 19);
		string asm = info.Assembling ? $"Montage {info.AssemblyShare * 100f:0} % · noch {info.AssemblyLeftSeconds} s"
			: !info.Missing.Any() ? $"Montage dauert {info.AssemblyLeftSeconds} s, sobald das Bauschiff vor Ort ist" : $"Montage danach {info.AssemblyLeftSeconds} s";
		At(card, Text($"Bauschiff: {info.Builder} · {asm}", 13, Dim), 16, y + 2, cw, 20);
		TestLines.Add($"{ConstructionInfo.Tag(u, site)} | {miss} | {asm}");
		var id = site.Id;
		float by = h - 62f;
		var go = At(card, new KitButton("Hingehen", new Vector2(narrow ? (cw - 8f) / 2f : 180f, 52)) { FontSize = 16, Sub = "Autopilot" }, 16, by);
		go.Pressed += () => { if (!GoTo(id)) { _message = "Kein Weg zur Baustelle."; Invalidate(); } };
		var free = PlayerFounding.FreeBuilders(u, site);
		var send = At(card, new KitButton("Bauschiff schicken", new Vector2(narrow ? (cw - 8f) / 2f : 230f, 52)) { FontSize = 16, Sub = info.BuilderShip.Value != 0 ? "hat schon eins" : free.Count == 0 ? "kein freies Schiff" : $"{free.Count} frei" }, narrow ? 24f + (cw - 8f) / 2f : 204f, by);
		if (info.BuilderShip.Value != 0 || free.Count == 0) send.State = KitButtonState.Disabled;
		else send.Pressed += () => { _message = SendBuilder(id); Invalidate(); };
		return card;
	}

	static readonly Color Card_ = new(0.05f, 0.09f, 0.16f, 0.9f);

	bool GoTo(StationId id)
	{
		var u = Ctx.U;
		if (!u.Stations.TryGetValue(id, out var st)) return false;
		if (st.Sector != u.PlayerSector && !u.IsReachable(u.PlayerSector, st.Sector, GateAccess.ProfileOf(u, u.Ships[u.PlayerShip]))) return false;
		var nav = st.Sector == u.PlayerSector ? Navigator.ForStation(u, id, u.PlayerShip) : Navigator.ForSector(u, st.Sector, u.PlayerShip);
		AutopilotRequested?.Invoke(nav, st.Sector == u.PlayerSector ? id : null);
		return true;
	}

	string SendBuilder(StationId id)
	{
		var u = Ctx.U;
		if (!u.Stations.TryGetValue(id, out var st) || st.Site is null) return "Baustelle nicht mehr da.";
		var free = PlayerFounding.FreeBuilders(u, st);
		if (free.Count == 0) return "Kein freies eigenes Bauschiff.";
		foreach (var ship in free)
			if (Commands.Give(u, ship, new BuildCommand(id), out var msg))
				return $"{(u.ShipModels.TryGetValue(ship.ModelKey, out var md) ? md.Name : "Bauschiff")} #{ship.Id.Value} baut jetzt an {st.Name}.";
			else if (ship == free[^1]) return msg;
		return "Kein Bauschiff nimmt den Auftrag an.";
	}
}
