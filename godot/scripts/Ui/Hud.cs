using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceAdventure.Ui.Screens;

namespace SpaceAdventure.Ui;

/// <summary>
/// Komposition der Bedienoberfläche: Flug-HUD, Hamburger-Menü und die Dock-Bildschirme (Andock-Menü plus
/// Bereiche) als registrierte Bildschirme (Ui/Kit, Ui/Screens), dazu die bestehenden Panels (Karte,
/// Wirtschaft). Hinweise, Zielmarker und Vollbild-Blitz liegen hier. Enthält keine Spiellogik, sondern meldet
/// Eingaben über Ereignisse.
/// </summary>
public partial class Hud : CanvasLayer
{
	public FlightHud Flight { get; } = new();
	public CommandMenu Command { get; } = new();
	/// <summary>UI-Umbau: eigener Startbildschirm (Hauptmenü) beim App-Start und über „Zum Hauptmenü“.</summary>
	public StartScreen Start { get; } = new();
	/// <summary>Mehrere Spielstände: „Laden“ und „Speichern unter“ (über Startbildschirm bzw. Spiel).</summary>
	public SavesScreen Saves { get; } = new();
	/// <summary>Ausbau Punkt 18 (Oberfläche): Seite „Universum einstellen“ mit Vorschau (Menü-Schicht, über dem Startbildschirm).</summary>
	public UniverseSettingsScreen Universe { get; } = new();
	public MapOverlay Map { get; } = new();
	public EconomyPanel Economy { get; } = new();
	// Dock (UI.md Abschnitt 3): Auswahlmenü plus Vollbild-Bereiche; der Kontext hält Main aktuell
	public DockContext DockCtx { get; } = new();
	public DockMenu DockMenu { get; } = new();
	public TradeScreen DockTrade { get; } = new();
	public StationInfoScreen DockInfo { get; } = new();
	public HangarScreen DockHangar { get; } = new();
	/// <summary>Phase 12: Taxi (Dienst „taxi“).</summary>
	public TaxiScreen DockTaxi { get; } = new();
	public RepairFuelScreen DockRepair { get; } = new();
	public OutfitterScreen DockOutfitter { get; } = new();
	public ShipyardScreen DockShipyard { get; } = new();
	public StorageScreen DockStorage { get; } = new();
	public BlackMarketScreen DockBlackMarket { get; } = new();
	/// <summary>Bars: Gerüchte, Söldner, Rubbellos (Dienst „bar“).</summary>
	public BarScreen DockBar { get; } = new();
	public AuthorityScreen DockAuthority { get; } = new();
	/// <summary>Runde 41: Aufträge (Dienst „missions“).</summary>
	public MissionsScreen DockMissions { get; } = new();
	/// <summary>Phase 13: Forschung (Dienst „research“ an Forschungsstationen).</summary>
	public ResearchScreen DockResearch { get; } = new();
	public PlaceholderAreaScreen DockPlaceholder { get; } = new();
	// Kommandozentrale (UI.md Abschnitt 4): Vollbild-Bereiche mit linker Leiste; Kontext hält Main aktuell
	public CommandContext CcCtx { get; } = new();
	public UniverseScreen CcUniverse { get; } = new();
	public SectorScreen CcSector { get; } = new();
	public FactionsScreen CcFactions { get; } = new();
	public MyFactionScreen CcMyFaction { get; } = new();
	public FleetScreen CcFleet { get; } = new();
	public AssetsScreen CcAssets { get; } = new();
	public BuildScreen CcBuild { get; } = new();
	public SitesScreen CcSites { get; } = new();
	public DebugScreen CcDebug { get; } = new();
	/// <summary>Lücken gegenüber IP2: Spielerstatistik („Politik → Statistik“).</summary>
	public StatsScreen CcStats { get; } = new();
	public SquadronScreen CcSquadrons { get; } = new();   // Verbandsrunde
	public PilotsScreen CcPilots { get; } = new();
	public MoneyScreen CcMoney { get; } = new();   // Geldverlauf (Politik → Geldverlauf; Tipp auf die Credits)
	/// <summary>Hilfe und Tutorial: Kodex („Nachrichten → Hilfe“).</summary>
	public HelpScreen CcHelp { get; } = new();
	/// <summary>Kleines Schiffsmenü (Werte, Module, Inventar, Befehl, Verband), getrennt von der Kommandozentrale.</summary>
	public ShipMenuScreen ShipMenu { get; } = new();
	/// <summary>Eigene Stationen: Platzierungsmodus im Flug (ersetzt das Flug-HUD, gleicher UI-Faktor).</summary>
	public PlacementHud Placement { get; } = new();
	/// <summary>Runde 45 (Befehlsstand): Leiste unten links mit dem X — das aktive Schiff führt seinen Befehl NPC-artig aus, die Person schaut zu.</summary>
	public Screens.SpectateBar Spectate { get; } = new();
	public CommsScreen CcComms { get; } = new();
	public SystemScreen CcSystem { get; } = new();
	/// <summary>Registry aller Bildschirme; ein neuer Bildschirm ist eine Klasse plus ein Register-Aufruf.</summary>
	public ScreenRegistry Screens { get; } = new();

	/// <summary>Liefert die Bildschirmposition des Autopilot-Ziels (oder null), damit der Marker gezeichnet werden kann.</summary>
	public Func<Vector2?>? TargetScreenPosition { get; set; }
	/// <summary>
	/// Gerätetest Phase 28 (Station im Flugbild nicht auffindbar): Bildschirmpositionen der Stationen des Sektors (Projektion, auch außerhalb des Bildes) mit
	/// Namen und Id — außerhalb des Bildes zeichnet die Anzeige am Rand des freien Mittelfelds einen kleinen Pfeil mit Namen, antippbar.
	/// </summary>
	public Func<IReadOnlyList<(Vector2 Screen, string Name, int Id)>>? StationScreenPositions { get; set; }
	/// <summary>Zuletzt gezeichnete Randmarker (Bildschirmposition, Stations-Id) — für das Antippen.</summary>
	public List<(Vector2 Pos, int Id)> EdgeMarkers { get; } = new();
	/// <summary>Runde 41: Bildschirmpositionen der Missionsmarker im aktuellen Sektor (Projektion, auch außerhalb des Bildes) mit Label und Auftrags-Id — Gold-Randpfeile.</summary>
	public Func<IReadOnlyList<(Vector2 Screen, string Label, int MissionId)>>? MissionEdges { get; set; }
	/// <summary>Runde 41: zuletzt gezeichnete Missions-Randpfeile (Bildschirmposition, Auftrags-Id).</summary>
	public List<(Vector2 Pos, int MissionId)> MissionEdgeMarkers { get; } = new();
	/// <summary>Sonnen: Bildschirmlage und Beschriftung der Sonne des Spielersektors (null = keine); zuletzt gezeichneter Randpfeil (Selbsttest).</summary>
	public Func<(Vector2 Screen, string Label)?>? SunEdge { get; set; }
	public Vector2? SunEdgeMarker { get; private set; }
	internal void SetSunEdgeMarker(Vector2? p) => SunEdgeMarker = p;
	/// <summary>Wurmlöcher: Bildschirmlage und Beschriftung der Wurmlöcher im Spielersektor; zuletzt gezeichnete Randpfeile (Selbsttest).</summary>
	public Func<IReadOnlyList<(Vector2 Screen, string Label)>>? WormholeEdges { get; set; }
	public List<Vector2> WormholeEdgeMarkers { get; } = new();
	/// <summary>Runde 16: freies Feld (Bildpunkte) für Randpfeile; Zielpfeil (Bildposition, Name, feindlich) — gesetzt von Main.</summary>
	public Func<Rect2>? FreeField { get; set; }
	public Func<(Vector2 Screen, string Label, bool Hostile, string Chance, SpaceSim.Core.Combat.ChanceBand Band)?>? TargetEdge { get; set; }
	/// <summary>Fernkampf (AP 2): weitere Gegner außerhalb des Bildes (Pfeilgruppe; Bildposition, Beschriftung mit Entfernung), nächste zuerst; zuletzt gezeichnete Spitzen (Selbsttest).</summary>
	public Func<IReadOnlyList<(Vector2 Screen, string Label)>>? ThreatEdges { get; set; }
	public List<Vector2> ThreatArrowMarkers { get; } = new();
	/// <summary>Fernkampf (AP 2): Reichweitenmarken (Ringbogen wirksam grün / maximal gelb) in Bildpunkten; zuletzt gezeichnete Bögen (Selbsttest).</summary>
	public Func<IReadOnlyList<RangeArcView>>? RangeArcs { get; set; }
	public int RangeArcsDrawn { get; set; }
	/// <summary>Fernkampf (AP 2): Randimpuls — ein Treffer fiel außerhalb des Bildes; der Impuls blitzt am Rand des freien Felds in Richtung der Bildposition auf.</summary>
	public void EdgePulse(Vector2 screen, Color color) { _pulses.Add((screen, color, Time.GetTicksMsec() / 1000.0)); if (_pulses.Count > 12) _pulses.RemoveAt(0); }
	readonly List<(Vector2 Screen, Color Color, double At)> _pulses = new();
	/// <summary>Selbsttest: Zahl der noch sichtbaren Randimpulse und der zuletzt gezeichneten.</summary>
	public int EdgePulsesDrawn { get; set; }
	public int EdgePulsesQueued => _pulses.Count;
	public bool TargetArrowShown { get; set; }
	/// <summary>Fernkampf (AP 2): zuletzt gezeichneter Text am Zielpfeil („Korsar · 412 m“) und Farbstufe der Trefferchance (Selbsttest).</summary>
	public string TargetArrowText { get; set; } = "";
	public string TargetArrowChance { get; set; } = "";
	public SpaceSim.Core.Combat.ChanceBand TargetArrowBand { get; set; }
	public Vector2 TargetArrowAt { get; set; }

	/// <summary>Farbe der Trefferchance-Stufe (Anzeige am Zielpfeil, auf der Waffentaste und der Zielkarte).</summary>
	public static Color ChanceColor(SpaceSim.Core.Combat.ChanceBand b) => b switch
	{
		SpaceSim.Core.Combat.ChanceBand.Green => UiKit.Green,
		SpaceSim.Core.Combat.ChanceBand.Yellow => new Color(1f, 0.85f, 0.25f),
		_ => new Color(0.65f, 0.67f, 0.7f),
	};


	readonly Label _toast = new();
	readonly ColorRect _flash = new() { Color = Colors.White, MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
	readonly TargetMarker _marker = new();
	Tween? _toastTween;

	/// <summary>UI-Entscheidung: langes Drücken auf eine Symboltaste zeigt ihren Erklärtext als Hinweis.</summary>
	void OnTip(SpaceAdventure.Ui.Kit.KitButton b, string text) { if (IsInstanceValid(this) && IsInsideTree()) { Toast(text, 2.5f); TestLastTip = text; } }
	public string TestLastTip { get; private set; } = "";
	public override void _ExitTree() => SpaceAdventure.Ui.Kit.KitButton.TipRequested -= OnTip;

	public override void _Ready()
	{
		SpaceAdventure.Ui.Kit.KitButton.TipRequested += OnTip;
		var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
		root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		AddChild(root);

		Screens.Register(Flight);
		Screens.Register(Command);
		Screens.Register(DockMenu);
		Screens.Register(DockTrade);
		Screens.Register(DockInfo);
		Screens.Register(DockHangar);
		Screens.Register(DockTaxi);
		Screens.Register(DockRepair);
		Screens.Register(DockOutfitter);
		Screens.Register(DockShipyard);
		Screens.Register(DockStorage);
		Screens.Register(DockBlackMarket);
		Screens.Register(DockBar);
		Screens.Register(DockAuthority);
		Screens.Register(DockMissions);
		Screens.Register(DockResearch);
		Screens.Register(DockPlaceholder);
		DockMenu.Ctx = DockCtx;
		DockTrade.Ctx = DockCtx;
		DockInfo.Ctx = DockCtx;
		DockHangar.Ctx = DockCtx;
		DockTaxi.Ctx = DockCtx;
		DockRepair.Ctx = DockCtx;
		DockOutfitter.Ctx = DockCtx;
		DockShipyard.Ctx = DockCtx;
		DockStorage.Ctx = DockCtx;
		DockBlackMarket.Ctx = DockCtx;
		DockBar.Ctx = DockCtx;
		DockAuthority.Ctx = DockCtx;
		DockMissions.Ctx = DockCtx;
		DockResearch.Ctx = DockCtx;
		DockPlaceholder.Ctx = DockCtx;
		Screens.Register(CcUniverse);
		Screens.Register(CcSector);
		Screens.Register(CcFactions);
		Screens.Register(CcMyFaction);
		Screens.Register(CcFleet);
		Screens.Register(CcAssets);
		Screens.Register(CcBuild);
		Screens.Register(CcSites);
		Screens.Register(CcDebug);
		Screens.Register(CcStats);
		Screens.Register(CcSquadrons);
		Screens.Register(CcPilots);
		Screens.Register(CcMoney);
		Screens.Register(CcHelp);
		Screens.Register(ShipMenu);
		Screens.Register(CcComms);
		Screens.Register(CcSystem);
		CcUniverse.Ctx = CcCtx;
		CcSector.Ctx = CcCtx;
		CcFactions.Ctx = CcCtx;
		CcMyFaction.Ctx = CcCtx;
		CcFleet.Ctx = CcCtx;
		CcAssets.Ctx = CcCtx;
		CcBuild.Ctx = CcCtx;
		CcSites.Ctx = CcCtx;
		CcDebug.Ctx = CcCtx;
		CcStats.Ctx = CcCtx;
		CcSquadrons.Ctx = CcCtx;
		CcPilots.Ctx = CcCtx;
		CcMoney.Ctx = CcCtx;
		CcHelp.Ctx = CcCtx;
		ShipMenu.Ctx = CcCtx;
		CcComms.Ctx = CcCtx;
		CcSystem.Ctx = CcCtx;

		_marker.Hud = this;
		root.AddChild(_marker);
		root.AddChild(Flight);
		root.AddChild(Placement);
		root.AddChild(Spectate);
		Flight.Extra = Placement.OccupiedGlobal;

		// Hinweistext oben Mitte
		_toast.HorizontalAlignment = HorizontalAlignment.Center;
		_toast.AddThemeFontSizeOverride("font_size", 22);
		_toast.Modulate = new Color(1, 1, 1, 0);
		_toast.MouseFilter = Control.MouseFilterEnum.Ignore;
		_toast.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop);
		// Gerätetest: schmaler und zweizeilig (ein langer Hinweis überdeckte die Zielkarte), mit dunklem Hintergrund lesbar
		_toast.Position = new Vector2(-300, 112); _toast.Size = new Vector2(600, 60);
		_toast.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_toast.AddThemeStyleboxOverride("normal", UiKit.Box(new Color(0.02f, 0.04f, 0.09f, 0.78f), null, 10, 0, 6));

		// Wichtige Meldungen (Überfall, Schiffsverlust, Zeitraffer aus). Zweiter Gerätetest Phase 28: eigene Ebene über allem (CanvasLayer 100) —
		// sie bekommt Tipps zuerst und fängt sie selbst ab (vorher lag sie im Baum vor den Dock-Bildschirmen, der Tipp ging an die Kachel darunter);
		// schmal oben mittig unter der Kopfleiste, höchstens drei Zeilen, eigener „✕“-Knopf, Höchstdauer 20 s
		_alertLayer.Layer = 100;
		AddChild(_alertLayer);
		var alertRoot = _alertRoot;
		alertRoot.MouseFilter = Control.MouseFilterEnum.Ignore;
		_alertLayer.AddChild(alertRoot);
		// Runde 16: Diagnosezeile (Kamera) — oben links unter dem Statusfeld, klein, nur auf Wunsch
		_debugLine.AddThemeFontSizeOverride("font_size", 12);
		_debugLine.AddThemeColorOverride("font_color", new Color(1f, 1f, 0.4f));
		_debugLine.AddThemeColorOverride("font_outline_color", Colors.Black);
		_debugLine.AddThemeConstantOverride("outline_size", 4);
		_debugLine.MouseFilter = Control.MouseFilterEnum.Ignore;
		_debugLine.Position = new Vector2(8, 300); _debugLine.Size = new Vector2(900, 18);
		_debugLine.Visible = false;
		alertRoot.AddChild(_debugLine);
		_alert.MouseFilter = Control.MouseFilterEnum.Stop;
		_alert.Size = new Vector2(AlertWidth, AlertHeight);
		_alert.AddThemeStyleboxOverride("panel", UiKit.Box(new Color(0.22f, 0.04f, 0.04f, 0.97f), UiKit.Red, 12, 3, 0));
		_alertText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_alertText.VerticalAlignment = VerticalAlignment.Center;
		_alertText.AddThemeFontSizeOverride("font_size", 15);
		_alertText.AddThemeColorOverride("font_color", UiKit.White);
		_alertText.MouseFilter = Control.MouseFilterEnum.Ignore;
		_alertText.MaxLinesVisible = 3;
		_alertText.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		_alertText.ClipText = true;
		_alertText.Position = new Vector2(12, 6); _alertText.Size = new Vector2(AlertWidth - 12 - 64, AlertHeight - 12);
		_alert.AddChild(_alertText);
		_alertClose.Position = new Vector2(AlertWidth - 62, (AlertHeight - 56) / 2f);
		_alertClose.Pressed += HideAlert;
		_alert.AddChild(_alertClose);
		_alert.Visible = false;
		// Tipp irgendwo auf die Meldung schließt sie; das Ereignis endet hier (Stop + AcceptEvent), nichts darunter löst aus
		_alert.GuiInput += e =>
		{
			if (!Pointer.TryRead(e, out _, out _, out bool pressed, out bool motion)) return;
			_alert.AcceptEvent();
			if (!pressed && !motion) HideAlert();
		};
		alertRoot.AddChild(_alert);
		// Gerätetest Phase 28: Hinweise (z. B. „Gespeichert“) über allen Bildschirmen — vorher lagen sie unter dem Hintergrund offener Menüs
		alertRoot.AddChild(_toast);

		// Phase 28 (Prüfpunkt f): Fortschritt des Offline-Nachholens beim Start (statt langem Splash) — dunkle Fläche mit Text und Balken, blockiert Eingaben
		_loading.Color = new Color(0.01f, 0.02f, 0.05f, 0.97f);
		_loading.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_loading.MouseFilter = Control.MouseFilterEnum.Stop;
		_loadingText.HorizontalAlignment = HorizontalAlignment.Center;
		_loadingText.AddThemeFontSizeOverride("font_size", 24);
		_loadingText.AddThemeColorOverride("font_color", UiKit.Cyan);
		_loadingText.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
		_loadingText.Position = new Vector2(-300, -50); _loadingText.Size = new Vector2(600, 40);
		_loading.AddChild(_loadingText);
		_loadingBar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
		_loadingBar.Position = new Vector2(-250, 10); _loadingBar.Size = new Vector2(500, 14);
		_loading.AddChild(_loadingBar);
		_loading.Visible = false;
		root.AddChild(_loading);

		// Panels: Wirtschaft oben rechts, Karte vollflächig; Dock-Bildschirme kommen ans Ende (liegen oben)
		Economy.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
		Economy.Position = new Vector2(-470, 10);
		root.AddChild(Economy);
		// Gerätetest (breite Displays): Vollbild-Bildschirme sind für 1280 × 720 gebaut — sie liegen mittig in einer 1280 breiten Fläche, die Ränder deckt
		// ein dunkler Hintergrund ab (statt schwarzer Balken über das ganze Spiel); Flug-HUD, Karte und Meldungen nutzen die volle Breite
		_backdrop.Color = new Color(0.01f, 0.02f, 0.05f, 0.2f);   // UI-Umbau: das laufende Spiel bleibt hinter jeder Ebene sichtbar (Glas statt Schwarz)
		_backdrop.MouseFilter = Control.MouseFilterEnum.Ignore;
		_backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		_backdrop.Visible = false;
		root.AddChild(_backdrop);
		_center.MouseFilter = Control.MouseFilterEnum.Ignore;
		_center.AnchorLeft = 0.5f; _center.AnchorRight = 0.5f; _center.AnchorTop = 0f; _center.AnchorBottom = 1f;
		_center.OffsetLeft = -640f; _center.OffsetRight = 640f; _center.OffsetTop = 0f; _center.OffsetBottom = 0f;
		root.AddChild(_center);
		// Runde 37 (UI-ANPASSUNG.md E5): Sternenkarte und Hamburger-Menü in einer eigenen, ganzflächigen Schicht mit dem UI-Faktor (vorher fest 1 in einer
		// 1280 breiten Mitte) — beide legen sich aus ihrer Fläche aus
		_menuLayer.MouseFilter = Control.MouseFilterEnum.Ignore;
		root.AddChild(_menuLayer);
		_menuLayer.AddChild(Map);
		_menuLayer.AddChild(Command);
		_menuLayer.AddChild(Start);
		_menuLayer.AddChild(Saves);
		_menuLayer.AddChild(Universe);
		// Runde 34 (UI-ANPASSUNG.md E3): Dock-Menü und Dock-Bereiche liegen in einer eigenen Schicht über die ganze Fläche (statt mittig in 1280 Breite), mit
		// dem Faktor der Dock-Schicht (DockLayout.FitFactor) — gleiche Idee wie das Flug-HUD
		_dockLayer.MouseFilter = Control.MouseFilterEnum.Ignore;
		root.AddChild(_dockLayer);
		foreach (var sc in new Control[] { DockMenu, DockTrade, DockInfo, DockHangar, DockTaxi, DockRepair, DockOutfitter, DockShipyard, DockStorage, DockBlackMarket, DockBar, DockAuthority, DockMissions, DockResearch, DockPlaceholder })
			_dockLayer.AddChild(sc);
		// Runde 35 (E4): Kommandozentrale in eigener, ganzflächiger Schicht mit eigenem Faktor (CommandLayout.FitFactor)
		_ccLayer.MouseFilter = Control.MouseFilterEnum.Ignore;
		root.AddChild(_ccLayer);
		foreach (var sc in new Control[] { CcUniverse, CcSector, CcFactions, CcMyFaction, CcFleet, CcAssets, CcBuild, CcSites, CcComms, CcSystem, CcDebug, CcStats, CcSquadrons, CcPilots, CcMoney, CcHelp, ShipMenu }) _ccLayer.AddChild(sc);

		_flash.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
		root.AddChild(_flash);
		ApplyLayerScale();   // Runde 33
	}

	/// <summary>Ein Modal (Karte, Hamburger-Menü, Dock-Menü/-Bereich) ist offen – Weltzeiger und Tasten bleiben gesperrt.</summary>
	public bool AnyModalOpen => Map.Visible || Screens.Current != null;

	readonly Control _center = new();
	/// <summary>Runde 37 (E5): Schicht von Sternenkarte und Hamburger-Menü (ganze Fläche, Faktor <see cref="MenuFactor"/>).</summary>
	readonly Control _menuLayer = new();
	public float MenuFactor => _menuLayer.Scale.X;
	bool _menuPending = true;
	/// <summary>Runde 34: Schicht der Dock-Bildschirme (ganze Fläche, Faktor <see cref="DockFactor"/>).</summary>
	readonly Control _dockLayer = new();
	/// <summary>Runde 35: Schicht der Kommandozentrale (ganze Fläche, Faktor <see cref="CcFactor"/>).</summary>
	readonly Control _ccLayer = new();
	public float CcFactor => _ccLayer.Scale.X;
	/// <summary>Runde 34: wirksamer Faktor der Dock-Schicht (Stufe, gesenkt bis jeder Bereich seine Mindestfläche hat).</summary>
	public float DockFactor => _dockLayer.Scale.X;
	public Control DockLayerNode => _dockLayer;
	/// <summary>Runde 33: Ebene von Meldung, Hinweis und Diagnosezeile — im Flug mit dem Faktor der Flug-Schicht skaliert, über Vollbildern mit 1.</summary>
	readonly Control _alertRoot = new();
	/// <summary>Runde 33: aktueller Maßstab der Meldungsebene; <see cref="AlertSpace"/> = ihre logische Fläche.</summary>
	float _alertScale = 1f;
	Vector2 AlertSpace => GetViewport().GetVisibleRect().Size / _alertScale;

	/// <summary>
	/// Runde 33 (UI-ANPASSUNG.md E2): Faktor je Schicht. Flug-HUD (und im Flug Meldung/Hinweis) mit <see cref="UiScale.Factor"/>; Vollbild-Bildschirme,
	/// Menü, Karte und Zielmarker bleiben bei 1 (E3–E5). Jedes Bild geprüft — billig, nur bei Änderung wird umgebaut.
	/// </summary>
	/// <summary>Runde 34: Schichtfaktoren sofort neu rechnen (z. B. nach dem Umschalten der UI-Größe, damit der Hinweis die neuen Werte nennt).</summary>
	public void UpdateLayerScales() => ApplyLayerScale();

	void ApplyLayerScale()
	{
		var vp = GetViewport().GetVisibleRect().Size;
		float f = UiScale.Factor;
		Flight.ApplyScale(vp, f);
		Spectate.ApplyScale(vp, Flight.Scale.X > 0f ? Flight.Scale.X : f, UiScale.SafeInsets1());
		Placement.ApplyScale(vp, Flight.Scale.X > 0f ? Flight.Scale.X : f, UiScale.SafeInsets1());
		// Runde 34: Dock-Schicht — ein Faktor für alle Dock-Bildschirme (Core: DockLayout.FitFactor), nur bei Änderung neu
		var dkey = (vp, f, UiScale.SafeInsets1());
		if (dkey != _dockKey)
		{
			_dockKey = dkey;
			float df = SpaceSim.Core.Ui.DockLayout.FitFactor(vp.X, vp.Y, dkey.Item3, f);
			_dockLayer.AnchorLeft = 0f; _dockLayer.AnchorTop = 0f; _dockLayer.AnchorRight = 0f; _dockLayer.AnchorBottom = 0f;
			_dockLayer.Position = Vector2.Zero;
			_dockLayer.Scale = new Vector2(df, df);
			_dockLayer.Size = vp / df;
			UiScale.DockFactor = df;
			float cf = SpaceSim.Core.Ui.CommandLayout.FitFactor(vp.X, vp.Y, dkey.Item3, f);
			_ccLayer.AnchorLeft = 0f; _ccLayer.AnchorTop = 0f; _ccLayer.AnchorRight = 0f; _ccLayer.AnchorBottom = 0f;
			_ccLayer.Position = Vector2.Zero;
			_ccLayer.Scale = new Vector2(cf, cf);
			_ccLayer.Size = vp / cf;
			UiScale.CommandFactor = cf;
			// Runde 37 (E5): Menü-Schicht mit der Stufe selbst (UiScale.Factor ist schon auf die Mindestfläche 960 × 540 begrenzt; das Menüfenster wird
			// höchstens so hoch wie die Fläche, die Sternenkarte rechnet ihren Maßstab aus der Fläche)
			_menuPending = true;
		}
		// Runde 38a (Handy-Abschlusstest v4 → v7: beim Wechsel der UI-Größe im offenen Menü sprang alles, der nächste Tipp traf „Schließen“): die Menü-Schicht
		// übernimmt einen neuen Faktor erst, wenn das Menü zu ist — solange es offen ist, bleibt alles unter dem Finger; der Hinweis nennt die neue Größe
		if (_menuPending && !Command.Visible)
		{
			_menuPending = false;
			_menuLayer.AnchorLeft = 0f; _menuLayer.AnchorTop = 0f; _menuLayer.AnchorRight = 0f; _menuLayer.AnchorBottom = 0f;
			_menuLayer.Position = Vector2.Zero;
			_menuLayer.Scale = new Vector2(f, f);
			_menuLayer.Size = vp / f;
			UiScale.MenuFactor = f;
		}
		else if (_menuPending && Command.Visible && (_menuLayer.Size * _menuLayer.Scale.X - vp).LengthSquared() > 1f)
		{
			// Fenstergröße geändert (Drehen): dann sofort, mit dem bisherigen Faktor
			_menuLayer.Size = vp / _menuLayer.Scale.X;
		}
		bool flight = Screens.Current == null || Screens.Current == Flight;
		float s = flight ? Flight.Scale.X : UiScale.ScreensFactor;   // Runde 33b: der wirksame Faktor der Flug-Schicht (kann unter der Stufe liegen)
		var size = vp / s;
		if (Mathf.Abs(_alertScale - s) > 1e-4f || (_alertRoot.Size - size).LengthSquared() > 0.01f)
		{
			_alertScale = s;
			_alertRoot.AnchorLeft = 0f; _alertRoot.AnchorTop = 0f; _alertRoot.AnchorRight = 0f; _alertRoot.AnchorBottom = 0f;
			_alertRoot.Position = Vector2.Zero;
			_alertRoot.Scale = new Vector2(s, s);
			_alertRoot.Size = size;
		}
	}
	/// <summary>
	/// Runde 37c (Prüfung M3): Meldung/Hinweis in die sichere Fläche schieben (Ränder in Einheiten der Meldungsebene) — erst verschieben, dann schmaler.
	/// </summary>
	void ClampSafe(Control c)
	{
		var si = UiScale.Div(UiScale.SafeInsets1(), _alertScale);
		var vp = AlertSpace;
		float h = MathF.Max(c.Size.Y, c.GetCombinedMinimumSize().Y);
		float maxW = vp.X - si.Left - si.Right;
		var size = c.Size;
		if (size.X > maxW) size = new Vector2(maxW, size.Y);
		float x = Mathf.Clamp(c.Position.X, si.Left, MathF.Max(si.Left, vp.X - si.Right - size.X));
		float y = Mathf.Clamp(c.Position.Y, si.Top, MathF.Max(si.Top, vp.Y - si.Bottom - h));
		var pos = new Vector2(x, y);
		if (pos != c.Position) c.Position = pos;
		if (size != c.Size) c.Size = size;
	}

	/// <summary>Runde 33: Maßstab der Meldungsebene (Selbsttest).</summary>
	public float TestAlertScale => _alertScale;
	readonly ColorRect _backdrop = new();
	const float AlertWidth = 560f, AlertHeight = 62f;
	/// <summary>Zweiter Gerätetest Phase 28: Höchstdauer jeder Meldung (auch der stehenden Verlustmeldung).</summary>
	public const float AlertMaxSeconds = 20f;
	readonly CanvasLayer _alertLayer = new();
	readonly KitButton _alertClose = new("✕", new Vector2(56, 56));
	readonly Panel _alert = new();
	readonly Label _alertText = new();
	double _alertUntil;
	/// <summary>Selbsttest: sichtbare wichtige Meldung (leer = keine).</summary>
	public string TestAlert => _alert.Visible ? _alertText.Text : "";
	/// <summary>Selbsttest Phase 28: Bildschirmrechteck der großen Meldung (Überdeckung mit Zielkarte/Kampftasten prüfen).</summary>
	public Rect2 TestAlertRect => _alert.GetGlobalRect();

	/// <summary>
	/// Gerätetest: wichtige Meldung — rot hinterlegt, groß, bleibt <paramref name="seconds"/> (mindestens 6 s) oder bis sie angetippt wird.
	/// </summary>
	/// <summary>Runde 21: Text der sichtbaren Meldung ersetzen (Countdown der Vorwarnung), nur wenn sie noch <paramref name="expect"/> zeigt; Dauer bleibt.</summary>
	public bool ReplaceAlertText(string expect, string text)
	{
		if (!_alert.Visible || _alertText.Text != expect) return false;
		_alertText.Text = text;
		return true;
	}

	public void Alert(string text, float seconds = 6f, bool sticky = false)
	{
		double now = Time.GetTicksMsec() / 1000.0;
		// Zweiter Gerätetest Phase 28: eine stehende Meldung (Schiffsverlust) wird von einer gewöhnlichen nicht verdrängt — die kommt als Hinweis darunter
		if (_alert.Visible && _alertSticky && !sticky) { Toast(text, 4f); return; }
		_alertSticky = sticky;
		_alertText.Text = text;   // ein neues Ereignis ersetzt das alte (es gibt nur ein Meldungsfeld)
		_alert.Visible = true;
		_alertShown = now;
		_alertUntil = now + (sticky ? AlertMaxSeconds : System.Math.Clamp(seconds, 6f, AlertMaxSeconds));
		PlaceAlert();
		// Prüfung Phase 28: nie zwei Meldungsfelder zugleich — ein laufender Hinweis weicht der wichtigen Meldung
		_toastTween?.Kill();
		_toast.Modulate = new Color(1, 1, 1, 0);
	}

	/// <summary>
	/// Oben: im Flug mittig unter Sektorchip und Lagezeile (frei bis zur Zielkarte, höchstens drei Zeilen); über Vollbildern und dem Dock-Menü in der
	/// Kopfleiste zwischen Bereichstitel und Kasse, zwei Zeilen hoch über dem Fensterrand (Prüfung Runde 2: sie verdeckte Lagezeile bzw. Bereichstitel).
	/// </summary>
	/// <summary>Runde 37b (Prüfauflage A2): Meldungsstreifen der Sternenkarte in Einheiten der Meldungsebene (null = Karte zu).</summary>
	Rect2? MapStrip => Map.Visible && Map.MessageStripGlobal is { } g ? new Rect2(g.Position / _alertScale, g.Size / _alertScale) : null;

	void PlaceAlert()
	{
		var vp = AlertSpace;
		// Runde 37b (A2): über der Sternenkarte in deren Meldungsstreifen (unten, frei von Knoten und Namen)
		if (MapStrip is { } mstrip0)
		{
			// mit Hinweis teilen sich Meldung (links) und Hinweis (rechts) den Streifen
			bool share = _toast.Modulate.A > 0.02f && _toast.Text.Length > 0;
			var mstrip = share ? new Rect2(mstrip0.Position, new Vector2(mstrip0.Size.X / 2f - 6f, mstrip0.Size.Y)) : mstrip0;
			_alert.Size = mstrip.Size;
			_alert.Position = mstrip.Position;
			_alertText.MaxLinesVisible = 2;
			_alertText.AddThemeFontSizeOverride("font_size", 14);
			_alertText.Position = new Vector2(12, 4); _alertText.Size = new Vector2(mstrip.Size.X - 12 - 64, mstrip.Size.Y - 8);
			_alertClose.Position = new Vector2(mstrip.Size.X - 60, (mstrip.Size.Y - 56) / 2f);
			return;
		}
		bool screen = Screens.Current != null && Screens.Current != Flight;
		// Gerätetest Phase 28: über dem Dock-Menü (schmales Fenster in der Mitte, Titel oben) links neben dem Fenster, mehrzeilig — oben verdeckte es den Titel
		bool dockMenu = Screens.Current == DockMenu;
		float side = DockMenuSide();
		// Runde 12: im Flug unten, links der Kampftasten (zweite Schachtspalte ab x 906) — 536 breit ab der Bildmitte − 280
		var size = dockMenu ? new Vector2(MathF.Max(300f, side), 150f) : screen ? new Vector2(ScreenAlertWidth, ScreenAlertHeight) : new Vector2(FlightAlertWidth, AlertHeight);
		_alert.Size = size;
		// Runde 33: im Flug unten verankert (720er-Entwurf: y 508 = Unterkante − 212)
		_alert.Position = dockMenu ? new Vector2(10f, 90f) : screen ? new Vector2((vp.X - 1280f) / 2f + ScreenAlertX, 0f) : new Vector2(vp.X / 2f - 280f, vp.Y - (720f - FlightAlertY));
		// Runde 34: Dock-Bereiche liegen über die ganze Fläche — die Meldung in die Lücke der Kopfleiste (Core: DockShell.AlertSlot, in Bildpunkten)
		// Runde 34b (Prüfung B2): in den Meldungsstreifen (keine Taste, kein Text darunter)
		if (screen && Screens.Current is IMessageStrip ms && ms.MessageStripGlobal is { } slot)
		{
			size = new Vector2(slot.Size.X, dockMenu ? slot.Size.Y : ScreenAlertHeight);
			_alert.Size = size;
			_alert.Position = slot.Position;
		}
		if (dockMenu || screen)
		{
			_alertText.MaxLinesVisible = dockMenu ? 6 : 2;
			_alertText.AddThemeFontSizeOverride("font_size", 14);
			_alertText.Position = new Vector2(12, 4); _alertText.Size = new Vector2(size.X - 12 - 64, size.Y - 8);
			_alertClose.Position = new Vector2(size.X - 60, dockMenu ? size.Y - 60 : (size.Y - 56) / 2f);
			return;
		}
		// ── Flug ── Runde 35b (Prüfung: bei Faktor 1,3 auf 16:9 lag die große Meldung über dem Statusfeld und war gekürzt): Höhe aus dem Text (mit der Schrift
		// gemessen, kein „…“); gesucht wird zuerst neben allem (Tasten, Texte, Schiff), dabei schmaler und mit kleinerer Schrift bis zur Untergrenze der Ebene
		// (Core: UiLayout.FontFloor) und bis drei Zeilen; dann nur neben Tasten und Schiff bis fünf Zeilen; zuletzt die Grundlage in voller Höhe
		var occ = Flight.OccupiedLocal();
		if (Flight.ShipRectLocal() is { } shipR) occ.Add(shipR);   // Runde 33b: nie über dem eigenen Schiff
		// Runde 19 (Handy-Test B_4): die Beschriftung „RÜCK · max 20 %“ bleibt frei
		if (Flight.ReverseLabelLocal is { Size.Y: > 0f } rl) occ.Add(rl.Grow(6f));
		var font = _alertText.GetThemeFont("font");
		int floor = SpaceSim.Core.Ui.UiLayout.FontFloor(15, UiKit.LayerFactor(_alert));
		var key = (vp, _alertText.Text.GetHashCode(), occ.Count, occ.Aggregate(0f, (a, r) => a + r.Position.X * 3f + r.Position.Y * 7f + r.Size.X + r.Size.Y * 5f));
		// gleiche Meldung und die bisherige Lage ist noch frei: bleiben (kein Springen, wenn sich das Schiff bewegt)
		bool keep = key.Item2 == _flightAlertKey.Item2 && key.Item1 == _flightAlertKey.Item1 && _flightAlert.R.W > 0f
			// ui-check (A15 mit Rändern, Leviathan): gegen alles prüfen (auch die Lagezeile) — eine Lage aus einer Notstufe blieb sonst stehen, obwohl sich
			// das HUD inzwischen so verschoben hatte, dass eine freie Lage neben allem bestand
			&& !occ.Any(r => r.Intersects(new Rect2(_flightAlert.R.X, _flightAlert.R.Y, _flightAlert.R.W, _flightAlert.R.H)));
		if (key != _flightAlertKey && !keep)
		{
			_flightAlertKey = key;
			var sa = UiScale.Div(UiScale.SafeInsets1(), _alertScale);   // Runde 37c: nur in der sicheren Fläche suchen
			var area = new SpaceSim.Core.Ui.UiRect(sa.Left, sa.Top, vp.X - sa.Left - sa.Right, vp.Y - sa.Top - sa.Bottom);
			int ls = _alertText.GetThemeConstant("line_spacing");
			int Lines(float w, int fs) => (int)MathF.Round(font.GetMultilineStringSize(_alertText.Text, HorizontalAlignment.Left, w - 12 - 64, fs).Y / font.GetHeight(fs));
			float H(float w, int fs) => MathF.Max(AlertHeight, Lines(w, fs) * (font.GetHeight(fs) + ls) + 12f);
			var taps = Flight.OccupiedLocal(interactiveOnly: true);
			if (Flight.ShipRectLocal() is { } shipR2) taps.Add(shipR2);
			(SpaceSim.Core.Ui.UiRect R, int Fs)? pick = null;
			var important = Flight.OccupiedLocal(importantOnly: true);
			if (Flight.ShipRectLocal() is { } shipR3) important.Add(shipR3);
			if (Flight.ReverseLabelLocal is { Size.Y: > 0f } rl2) important.Add(rl2.Grow(6f));
			foreach (var (rects, maxLines, minW) in new[] { (occ, 3, 300f), (occ, 6, 216f), (occ, 10, 216f), (important, 6, 216f), (taps, 5, 300f) })   // ui-check (A15 mit Rändern, Leviathan aufgeklappt): lieber schmal und hoch neben allem als über der Lagezeile
			{
				var list = rects.Select(r => new SpaceSim.Core.Ui.UiRect(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y)).ToList();
				for (float w = FlightAlertWidth; w >= minW && pick is null; w -= 40f)
					for (int fs = 15; fs >= floor && pick is null; fs--)
					{
						if (Lines(w, fs) > maxLines) continue;
						float h = H(w, fs);
						if (SpaceSim.Core.Ui.FlightHudLayout.FindSpot(area, list, w, h, w, vp.X / 2f, _alert.Position.Y) is { } sp) pick = (sp with { H = h }, fs);
					}
				if (pick is not null) break;
			}
			_flightAlert = pick ?? (new SpaceSim.Core.Ui.UiRect(_alert.Position.X, _alert.Position.Y, FlightAlertWidth, H(FlightAlertWidth, floor)), floor);
		}
		var (ar, afs) = _flightAlert;
		size = new Vector2(ar.W, ar.H);
		_alert.Size = size; _alert.Position = new Vector2(ar.X, ar.Y);
		_alertText.MaxLinesVisible = -1;
		_alertText.AddThemeFontSizeOverride("font_size", afs);
		_alertText.Position = new Vector2(12, 4); _alertText.Size = new Vector2(size.X - 12 - 64, size.Y - 8);
		_alertClose.Position = new Vector2(size.X - 60, (size.Y - 56) / 2f);
	}
	const float DockMenuWidth = 580f;
	/// <summary>Runde 34: Platz links neben der Dock-Menü-Karte (Bildpunkte; die Karte liegt in der skalierten Dock-Schicht).</summary>
	float DockMenuSide() => DockMenu.CardGlobal is { } c && c.Size.X > 0f ? c.Position.X - 20f : (AlertSpace.X - DockMenuWidth) / 2f - 20f;
	(Vector2, float, SpaceSim.Core.Ui.UiInsets) _dockKey;
	(Vector2, int, int, float) _flightAlertKey;
	(SpaceSim.Core.Ui.UiRect R, int Fs) _flightAlert;
	(Vector2, string, int, float) _toastKey;
	SpaceSim.Core.Ui.UiRect? _toastSpot;
	int _toastFs = 22;
	// HUD-Neu: unten mittig zwischen Wendetasten und Daumenbogen (y 598 bei 720) — höher lag sie mitten im freien Feld der Gefechtskamera
	// Runde 12 (Handy-Test: Meldung und Beschusszeile verdeckten den Gegner vor dem Bug): im Flug unten mittig über dem Tempo-Regler — hinter dem eigenen
	// Schiff, dort steht im Gefecht kein Gegner (die Kamera blickt über das Heck nach vorn); oben bleibt die Bildmitte frei
	const float FlightAlertWidth = 536f;
	const float FlightAlertY = 598f, ScreenAlertX = 420f, ScreenAlertWidth = 600f, ScreenAlertHeight = 56f;

	/// <summary>Runde 14: Fläche der Meldung im Flug (für das freie Feld der Gefechtskamera); null = keine sichtbar oder nicht im Flug.</summary>
	/// <summary>Runde 17: Fläche der sichtbaren Kurzmeldung (Randpfeil-Beschriftungen weichen ihr aus); null = keine.</summary>
	// Runde 44h: Höhe wie gezeichnet (umgebrochener Text ist kurz nach dem Setzen höher als Size) — sonst lagen Randnamen unter der Kurzmeldung
	public Rect2? ToastRect => _toast.Modulate.A > 0.05f && _toast.Text.Length > 0
		? _toast.GetGlobalTransform() * new Rect2(Vector2.Zero, new Vector2(_toast.Size.X, ToastDrawnHeight()))
		: null;
	/// <summary>Runde 44h: gezeichnete Höhe des Hinweises, mit der Schrift gemessen (ein umbrechendes Label meldet als Mindestgröße nur eine Zeile).</summary>
	float ToastDrawnHeight()
	{
		var f = _toast.GetThemeFont("font"); int fs = _toast.GetThemeFontSize("font_size");
		if (f is null || _toast.Size.X <= 12f) return MathF.Max(_toast.Size.Y, _toast.GetCombinedMinimumSize().Y);
		float lines = MathF.Round(f.GetMultilineStringSize(_toast.Text, HorizontalAlignment.Left, _toast.Size.X - 12f, fs).Y / f.GetHeight(fs));
		float h = lines * (f.GetHeight(fs) + _toast.GetThemeConstant("line_spacing")) + 12f;
		return MathF.Max(h, MathF.Max(_toast.Size.Y, _toast.GetCombinedMinimumSize().Y));
	}
	/// <summary>Runde 17: im Gefecht/in der Warnphase nur wenige Stations-Randpfeile (Main setzt das je Bild).</summary>
	public bool EdgeThin { get; set; }
	public Rect2? AlertRect => _alert.Visible && (Screens.Current == null || Screens.Current == Flight) ? _alert.GetGlobalRect() : null;

	/// <summary>Selbsttest: Mittelpunkt der Meldung und des „✕“ (für simulierte Tipps).</summary>
	public Vector2 TestAlertCenter => _alert.GetGlobalRect().GetCenter();
	public Vector2 TestAlertCloseCenter => _alertClose.GetGlobalRect().GetCenter();
	public bool TestAlertSticky => _alert.Visible && _alertSticky;

	double _alertShown;
	bool _alertSticky;

	public void HideAlert() => _alert.Visible = false;

	readonly ColorRect _loading = new();
	readonly Label _loadingText = new();
	readonly SpaceAdventure.Ui.Kit.KitBar _loadingBar = new(500, 14, UiKit.Cyan);

	/// <summary>Phase 28: Fortschrittsanzeige (Offline-Nachholen beim Start); <paramref name="progress"/> 0..1.</summary>
	public void ShowLoading(string text, float progress)
	{
		_loading.Visible = true;
		_loadingText.Text = text;
		_loadingBar.Set(progress, UiKit.Cyan, 1f);
	}

	public void HideLoading() => _loading.Visible = false;
	public bool LoadingVisible => _loading.Visible;

	public override void _Process(double delta)
	{
		ApplyLayerScale();
		if (_alert.Visible && Time.GetTicksMsec() / 1000.0 > _alertUntil) _alert.Visible = false;
		// Runde 41 (A2): abgelaufene Hinweise (Info-Meldungen) werden nach ihrer Zeit auch aus dem Meldungsstreifen ausgeblendet — Text weg,
		// sobald die Zeit um ist (auch wenn das Ausblend-Tween inzwischen gekillt wurde, z. B. von einer Meldung)
		if (_toast.Text.Length > 0 && Time.GetTicksMsec() / 1000.0 > _toastUntil)
		{
			_toastTween?.Kill();
			_toast.Modulate = new Color(1, 1, 1, 0);
			_toast.Text = "";
		}
		if (_alert.Visible) { PlaceAlert(); ClampSafe(_alert); }
		// der Hinweis rückt unter eine stehende Meldung (statt sie zu überdecken)
		// Prüfung Runde 2: unter einer Meldung im Flug schmaler und links der Kampftasten („Nächster Gegner“ beginnt bei x 764 im 1280er-Raster)
		bool onScreen = Screens.Current != null && Screens.Current != Flight;
		bool below = _alert.Visible && !onScreen;
		// Runde 4: über Vollbildern unten mittig (zwischen „← Menü“/„← Flug“ und „Abdocken“), im Flug mit Abstand zur Lage-/Brandzeile
		var vpSize = AlertSpace;   // Runde 33: in Einheiten der Meldungsebene (im Flug skaliert)
		_toast.AddThemeFontSizeOverride("font_size", onScreen ? 16 : _toastQuiet ? 15 : 22);   // Runde 38a: Info-Meldungen klein   // Runde 34b: über Vollbildern kleiner (passt in den Meldungsstreifen)
		bool onMap = MapStrip is not null;
		if (MapStrip is { } mapStrip)
		{
			// Runde 37b (A2): über der Sternenkarte im Meldungsstreifen (mit Meldung darüber)
			_toast.AddThemeFontSizeOverride("font_size", 16);
			float half = mapStrip.Size.X / 2f - 6f;
			_toast.Size = new Vector2(_alert.Visible ? half : mapStrip.Size.X, 0f);
			_toast.Position = _alert.Visible ? new Vector2(mapStrip.Position.X + mapStrip.Size.X - half, mapStrip.Position.Y) : mapStrip.Position;
		}
		else if (onScreen && Screens.Current is IMessageStrip tms && tms.MessageStripGlobal is { } tstrip)
		{
			// Runde 34b (Prüfung B2): Hinweis im Meldungsstreifen statt über „Alles verkaufen“/„Tempo …“
			_toast.Position = tstrip.Position;
			_toast.Size = new Vector2(tstrip.Size.X, 0f);
		}
		else if (Screens.Current == Command && Command.WindowGlobal is { } mw)   // Hamburger-Menü: links neben dem Fenster (unten mittig lag er auf „Schließen“)
		{
			float sl = UiScale.Div(UiScale.SafeInsets1(), _alertScale).Left;   // Runde 37c: neben der Aussparung
			_toast.Position = new Vector2(sl + 10f, 90f);
			_toast.Size = new Vector2(MathF.Max(200f, mw.Position.X / _alertScale - 20f - sl), 0f);
		}
		else if (Screens.Current == DockMenu)   // Dock-Menü: links neben dem Fenster, unter einer Meldung
		{
			_toast.Position = new Vector2(10f, _alert.Visible ? 250f : 90f);
			_toast.Size = new Vector2(MathF.Max(300f, DockMenuSide()), 0f);   // Runde 21: Höhe folgt dem Text
		}
		else if (!onScreen && EdgeThin)
		{
			// Runde 17 (Handy-Test: Warnphase — Zielpfeil, Stationsnamen und Start-Hinweis als Textknäuel oben): im Gefecht/in der Warnphase links unter den
			// Leistungstasten, das freie Feld oben bleibt für Ziel und Zielpfeil
			_toast.Position = new Vector2(Flight.LeftColumnX(), Flight.LeftColumnTop());
			_toast.Size = new Vector2(300f, 0f);   // Runde 21: Höhe folgt dem Text
		}
		else
		{
			_toast.Position = new Vector2(vpSize.X / 2f - 300f, onScreen ? vpSize.Y - 70f : 122f);
			float tw = below ? 416f : 600f;
			// Runde 17 (Handy-Test: Hintergrund des Hinweises überdeckte den Rand von „Nächster Gegner“): im Flug vor der ersten HUD-Fläche rechts enden
			if (!onScreen)
				foreach (var r in Flight.OccupiedLocal())
					if (r.Position.X > vpSize.X / 2f && r.Position.Y < _toast.Position.Y + 100f && r.End.Y > _toast.Position.Y)
						tw = MathF.Min(tw, MathF.Max(300f, r.Position.X - 6f - _toast.Position.X));
			_toast.Size = new Vector2(tw, 0f);   // Runde 21: Höhe folgt dem Text
			// Runde 34 (Handytest r33 c2/c4: über dem offenen Menü lief ein mehrzeiliger Hinweis unten aus dem Bild): über Vollbildern endet er 12 über dem Rand
			if (onScreen)
			{
				float th = MathF.Max(_toast.Size.Y, _toast.GetCombinedMinimumSize().Y);
				_toast.Position = new Vector2(_toast.Position.X, MathF.Min(_toast.Position.Y, vpSize.Y - 12f - th));
			}
		}
		// Runde 33 (E2): im Kompakt-HUD (UI-Faktor > 1) kann die Wunschlage auf Tasten oder Beschuss-/Fluchtzeile fallen — dann die nächste freie Lage
		// Runde 35b (Prüfwerkzeug: im klassischen HUD bei Faktor 1,3 lag der Hinweis über „Ziel folgen“, „RÜCK“ und der Beschusszeile): auch klassisch
		if (!onScreen && !onMap && Screens.Current != DockMenu && Screens.Current != Command && _toast.Modulate.A > 0.02f && _toast.Text.Length > 0)
		{
			var occ = Flight.OccupiedLocal();
			if (Flight.ShipRectLocal() is { } shipR) occ.Add(shipR);   // Runde 33b: nie über dem eigenen Schiff
			if (_alert.Visible) occ.Add(new Rect2(_alert.Position, _alert.Size).Grow(6f));
			// Runde 35b: Höhe mit der Schrift gemessen — die Mindestgröße eines umbrechenden Labels ist nur eine Zeile (der Hinweis wuchs über die Fluchtzeile)
			var mfont = _toast.GetThemeFont("font");
			int mfs = _toast.GetThemeFontSize("font_size");
			float th = MathF.Max(_toast.GetCombinedMinimumSize().Y, MathF.Round(mfont.GetMultilineStringSize(_toast.Text, HorizontalAlignment.Left, _toast.Size.X - 12f, mfs).Y / mfont.GetHeight(mfs))
				* (mfont.GetHeight(mfs) + _toast.GetThemeConstant("line_spacing")) + 12f);
			var want = new Rect2(_toast.Position, new Vector2(_toast.Size.X, th));
			if (occ.Exists(r => r.Intersects(want)))
			{
				var key = (vpSize, _toast.Text, occ.Count, occ.Aggregate(0f, (a, r) => a + r.Position.X * 3f + r.Position.Y * 7f + r.Size.X));
				if (key != _toastKey)
				{
					_toastKey = key;
					// Runde 35b: Höhe je Breite mit der Schrift gemessen (vorher: schmalere Lage mit der Höhe der breiten — der Text wuchs nach unten über die
					// Beschusszeilen); Stufen: neben allem → alles außer Sektorchip/Lagezeile → nur Tasten und Schiff
					var tfont = _toast.GetThemeFont("font");
					int tfs = _toast.GetThemeFontSize("font_size");
					int tls = _toast.GetThemeConstant("line_spacing");
					float TH(float w, int fs) => MathF.Round(tfont.GetMultilineStringSize(_toast.Text, HorizontalAlignment.Left, w - 12f, fs).Y / tfont.GetHeight(fs)) * (tfont.GetHeight(fs) + tls) + 12f;
					int tfloor = SpaceSim.Core.Ui.UiLayout.FontFloor(22, UiKit.LayerFactor(_toast));   // Grundgröße im Flug 22
					var st = UiScale.Div(UiScale.SafeInsets1(), _alertScale);   // Runde 37c: nur in der sicheren Fläche suchen
					var full = new SpaceSim.Core.Ui.UiRect(st.Left, st.Top, vpSize.X - st.Left - st.Right, vpSize.Y - st.Top - st.Bottom);
					var imp = Flight.OccupiedLocal(importantOnly: true);
					if (_alert.Visible) imp.Add(new Rect2(_alert.Position, _alert.Size).Grow(6f));
					if (Flight.ShipRectLocal() is { } sr2) imp.Add(sr2);
					var taps = Flight.OccupiedLocal(interactiveOnly: true);
					if (Flight.ShipRectLocal() is { } sr) taps.Add(sr);
					if (_alert.Visible) taps.Add(new Rect2(_alert.Position, _alert.Size).Grow(6f));
					_toastSpot = null;
					foreach (var rects in new[] { occ, imp, taps })
					{
						var list = rects.Select(r => new SpaceSim.Core.Ui.UiRect(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y)).ToList();
						// Runde 37b (Prüfwerkzeug mit echter Aussparung: der Hinweis lag über Sektorchip und Lagezeile): auch breiter als die Wunschlage suchen
						for (float w = MathF.Max(want.Size.X, 600f); w >= 220f && _toastSpot is null; w -= 40f)
							for (int fs = tfs; fs >= tfloor && _toastSpot is null; fs--)
							{
								float h = TH(w, fs);
								if (SpaceSim.Core.Ui.FlightHudLayout.FindSpot(full, list, w, h, w, want.GetCenter().X, want.Position.Y, 12f) is { } spot) { _toastSpot = spot; _toastFs = fs; }
							}
						if (_toastSpot is not null) break;
					}
				}
				if (_toastSpot is { } sp) { _toast.Position = new Vector2(sp.X, sp.Y); _toast.Size = new Vector2(sp.W, 0f); _toast.AddThemeFontSizeOverride("font_size", _toastFs); }
			}
		}
		if (_toast.Text.Length > 0) ClampSafe(_toast);   // Runde 37c (Prüfung M3): Hinweis nie in der Aussparung
		// Runde 46f (Gerätetest: angedockt keine Live-Ansicht der Station): das Dock-Menü ist eine Karte rechts — links bleibt das Spiel sichtbar
		// (Kamera kreist um die Station); nur Vollbild-Bereiche decken den Hintergrund ab
		_backdrop.Visible = Screens.Current != null && Screens.Current != Flight && Screens.Current != DockMenu;
		// Runde 7: Beschuss- und Fluchtzeile unter einen mehrzeiligen Hinweis im Flug
		bool toastShown = _toast.Modulate.A > 0.02f && !onScreen && Screens.Current != DockMenu;
		Flight.AvoidToast(toastShown ? _toast.Position.Y + MathF.Max(_toast.Size.Y, _toast.GetCombinedMinimumSize().Y) : 0f);
	}

	/// <summary>Selbsttest Runde 7: Lage des Hinweises (mit gewachsener Höhe).</summary>
	/// <summary>Runde 34b: Ebene von Meldung/Hinweis (Prüfwerkzeug schließt ihre eigenen Elemente aus).</summary>
	public Node TestAlertLayer => _alertLayer;
	public string TestToastText => _toast.Modulate.A > 0.05f ? _toast.Text : "";
	/// <summary>Runde 44i: Zeilenzahl des sichtbaren Hinweises, mit der Schrift in seiner Breite gemessen.</summary>
	public int TestToastLines
	{
		get
		{
			var f = _toast.GetThemeFont("font"); int fs = _toast.GetThemeFontSize("font_size");
			if (f is null || _toast.Text.Length == 0) return 0;
			return (int)MathF.Round(f.GetMultilineStringSize(_toast.Text, HorizontalAlignment.Left, _toast.Size.X - 12f, fs).Y / f.GetHeight(fs));
		}
	}
	public Rect2 TestToastRect => new(_toast.Position, new Vector2(_toast.Size.X, MathF.Max(_toast.Size.Y, _toast.GetCombinedMinimumSize().Y)));

	readonly Label _debugLine = new();
	/// <summary>Runde 16: Diagnosezeile setzen (null = aus).</summary>
	public void SetDebugLine(string? text) { _debugLine.Visible = text is not null; if (text is not null) _debugLine.Text = text; }
	public string TestDebugLine => _debugLine.Visible ? _debugLine.Text : "";

	/// <summary>
	/// Runde 38a (MessageRules): Info-Meldung — fremdes Geschehen in deinem Sektor; klein, gedimmt, kurz, und sie verdrängt keinen wichtigen Hinweis
	/// (steht gerade einer, entfällt sie).
	/// </summary>
	public void Info(string text, float seconds = 2.5f)
	{
		// das Schiffsmenü hat keinen Meldungsstreifen — fremdes Geschehen im Sektor (Info) würde dort über den Werten liegen (ui-check: „Hinweis verdeckt Kasse“)
		if (ShipMenu.Visible) return;
		if (!_toastQuiet && _toast.Modulate.A > 0.3f && _toast.Text.Length > 0) return;
		Toast(text, seconds);
		_toastQuiet = true;
		_toast.AddThemeColorOverride("font_color", new Color(0.78f, 0.84f, 0.92f, 0.85f));
		TestLastInfo = text;
	}
	bool _toastQuiet;
	/// <summary>Selbsttest: letzte Info-Meldung und ob der sichtbare Hinweis leise ist.</summary>
	public string TestLastInfo { get; private set; } = "";
	public bool TestToastQuiet => _toastQuiet;

	public void Toast(string text, float seconds = 2.5f)
	{
		_toastQuiet = false;
		_toast.RemoveThemeColorOverride("font_color");
		// Prüfung Phase 28: ein neuer Hinweis ersetzt eine ältere Meldung, die schon mindestens 3 s stand (keine zwei Felder übereinander)
		if (_alert.Visible && !_alertSticky && Time.GetTicksMsec() / 1000.0 - _alertShown >= 3.0) _alert.Visible = false;
		_toast.Text = text;
		// Runde 41 (A2): Verfallszeit merken — Info-Meldungen verschwinden nach ihrer Zeit auch aus dem Meldungsstreifen (auch wenn das
		// Ausblend-Tween inzwischen gekillt wurde, z. B. von einer Meldung), statt dort als alter Text stehen zu bleiben
		_toastUntil = Time.GetTicksMsec() / 1000.0 + seconds + 0.6;
		// Runde 21 (Handy-Test b08: nach einem mehrzeiligen Hinweis blieb die dunkle Fläche dreizeilig hoch): Höhe auf den neuen Text zurücksetzen
		_toast.Size = new Vector2(_toast.Size.X, 0f);
		_toastTween?.Kill();
		_toast.Modulate = Colors.White;
		_toastTween = CreateTween();
		_toastTween.TweenInterval(seconds);
		_toastTween.TweenProperty(_toast, "modulate:a", 0.0, 0.6);
	}
	double _toastUntil;

	public void Flash(Color color, float seconds = 0.5f)
	{
		_flash.Color = color;
		_flash.Modulate = new Color(1, 1, 1, 0.85f);
		var tw = CreateTween();
		tw.TweenProperty(_flash, "modulate:a", 0.0, seconds);
	}

	/// <summary>Zeichnet Ring am Ziel bzw. Pfeil am Bildschirmrand, wenn das Ziel außerhalb liegt.</summary>
	sealed partial class TargetMarker : Control
	{
		/// <summary>Freies Mittelfeld (zwischen Status-/Kampfspalten), an dessen Rand die Stations-Randmarker liegen.</summary>
		// Runde 16: das freie Feld der Gefechtskamera (größtes Rechteck ohne HUD-Fläche) — Randpfeile liegen strikt darin
		Rect2 Field() => (Hud.FreeField?.Invoke() is { } f && f.Size.X > 40f && f.Size.Y > 40f ? f : new Rect2(Size.X * 0.27f, 180f, Size.X * 0.46f, Size.Y - 180f - 130f)).Grow(-24f);

		readonly List<Rect2> _labelBoxes = new();
		/// <summary>Runde 17: HUD-Flächen samt Kurzmeldung und Meldung — Beschriftungen, Pfeile und Ringe weichen ihnen aus.</summary>
		List<Rect2> Occupied()
		{
			var occ = Hud.Flight.OccupiedRects();
			if (Hud.ToastRect is { } tr) occ.Add(tr.Grow(6f));
			if (Hud.AlertRect is { } ar) occ.Add(ar.Grow(6f));
			return occ;
		}
		Rect2? _arrowBox;

		/// <summary>Runde 16: roter Zielpfeil am Rand des freien Felds, wenn das gewählte (feindliche) Ziel außerhalb liegt — immer, nicht nur in der Warnphase.</summary>
		void DrawTargetArrow()
		{
			Hud.TargetArrowShown = false;
			if (Hud.Start.Visible || Hud.TargetEdge?.Invoke() is not { } t || Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight) return;
			var field = Field();
			if (field.HasPoint(t.Screen)) return;
			var c = field.GetCenter();
			var dir = (t.Screen - c).Normalized();
			if (dir == Vector2.Zero) return;
			float k = Mathf.Min(Mathf.Abs(field.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(field.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
			var tip = c + dir * k;
			var side = new Vector2(-dir.Y, dir.X) * 14f;
			var col = t.Hostile ? new Color(1f, 0.3f, 0.25f, 0.95f) : new Color(0.5f, 1f, 0.6f, 0.95f);
			DrawColoredPolygon(new[] { tip, tip - dir * 28f + side, tip - dir * 28f - side }, col);
			var font = ThemeDB.FallbackFont;
			// Runde 35c: mit der Schrift eingepasst (erst kleiner, dann „…“) statt nach 22 Zeichen abgeschnitten
			// lange Zielnamen ohne Besitzernamen (Kürzel bleibt): „Korsar #22 ([RSC] Rostige Schakale)“ → „Korsar #22 [RSC]“
			string tl = System.Text.RegularExpressions.Regex.Replace(t.Label, @"\s*\((\[[A-Z]{2,4}\])[^)]*\)", " $1");
			// Fernkampf (AP 2): Trefferchance der Waffe hinter dem Namen, in der Farbstufe (grün ≥ 60 %, gelb 30–59 %, grau darunter)
			string chance = t.Chance.Length > 0 ? " · " + t.Chance : "";
			float cw = chance.Length > 0 ? font.GetStringSize(chance, HorizontalAlignment.Left, -1, 14).X : 0f;
			var (label, lfs) = UiKit.FitText(this, font, tl, 14, 220f - cw);
			float lw = font.GetStringSize(label, HorizontalAlignment.Left, -1, lfs).X;
			float w = lw + cw;
			var lp = tip - dir * 44f - new Vector2(w / 2f, -5f);
			var box = new Rect2(lp - new Vector2(4f, 14f), new Vector2(w + 8f, 19f));
			// Runde 17: Beschriftung nicht über HUD/Kurzmeldung (Warnphase: Textknäuel oben) — sonst weiter innen, notfalls nur der Pfeil
			var occ = Occupied();
			for (int step = 0; step < 4 && occ.Exists(r => r.Intersects(box)); step++) { lp -= dir * 22f; box.Position -= dir * 22f; }
			_arrowBox = new Rect2(tip - new Vector2(30f, 30f), new Vector2(60f, 60f)).Merge(box);
			if (!occ.Exists(r => r.Intersects(box)))
			{
				DrawRect(box, new Color(0.1f, 0.02f, 0.02f, 0.8f));
				UiKit.DrawText(this, 0, font, lp, label, lfs, col, full: tl);
				if (chance.Length > 0) UiKit.DrawText(this, 1, font, lp + new Vector2(lw, 0f), chance, 14, ChanceColor(t.Band));
			}
			Hud.TargetArrowText = label; Hud.TargetArrowChance = t.Chance; Hud.TargetArrowBand = t.Band;
			Hud.TargetArrowShown = true;
			Hud.TargetArrowAt = tip;
		}

		/// <summary>Fernkampf (AP 2): Pfeilgruppe — weitere Gegner außerhalb des Bildes als kleine rote Pfeile mit Entfernung (höchstens 3, nächste zuerst).</summary>
		void DrawThreatEdges()
		{
			Hud.ThreatArrowMarkers.Clear();
			if (Hud.Start.Visible || Hud.ThreatEdges?.Invoke() is not { } list || list.Count == 0 || Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight) return;
			var font = ThemeDB.FallbackFont;
			var field = Field();
			var c = field.GetCenter();
			var occupied = Occupied();
			if (_arrowBox is { } ab) occupied.Add(ab.Grow(12f));
			var col = new Color(1f, 0.45f, 0.35f, 0.9f);
			foreach (var (screen, label1) in list)
			{
				if (Hud.ThreatArrowMarkers.Count >= 3) break;
				string label0 = System.Text.RegularExpressions.Regex.Replace(label1, @"\s*\((\[[A-Z]{2,4}\])[^)]*\)", " $1");   // wie am Zielpfeil: „Korsar #22 ([RSC] Rostige Schakale)“ → „Korsar #22 [RSC]“

				if (field.HasPoint(screen)) continue;
				var dir = (screen - c).Normalized();
				if (dir == Vector2.Zero) continue;
				float k = Mathf.Min(Mathf.Abs(field.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(field.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
				var tip = c + dir * k;
				if (occupied.Exists(r => r.HasPoint(tip))) continue;
				bool near = false;
				foreach (var m in Hud.ThreatArrowMarkers) if (m.DistanceTo(tip) < 60f) { near = true; break; }
				if (near) continue;
				var side = new Vector2(-dir.Y, dir.X) * 8f;
				DrawColoredPolygon(new[] { tip, tip - dir * 16f + side, tip - dir * 16f - side }, col);
				var (label, lfs) = UiKit.FitText(this, font, label0, 12, 150f);
				float w = font.GetStringSize(label, HorizontalAlignment.Left, -1, lfs).X;
				var lp = tip - dir * 26f - new Vector2(w / 2f, -4f);
				var box = new Rect2(lp - new Vector2(3f, 12f), new Vector2(w + 6f, 16f));
				if (!_labelBoxes.Exists(b => b.Intersects(box)) && !occupied.Exists(r => r.Intersects(box)))
				{
					_labelBoxes.Add(box);
					DrawRect(box, new Color(0.1f, 0.02f, 0.02f, 0.75f));
					UiKit.DrawText(this, 300 + Hud.ThreatArrowMarkers.Count, font, lp, label, lfs, col, full: label0);
				}
				Hud.ThreatArrowMarkers.Add(tip);
			}
		}

		/// <summary>Fernkampf (AP 2): Reichweitenmarken — Ringbögen um das Schiff (wirksam grün, maximal gelb) bis zum Bildrand mit Entfernungsbeschriftung.</summary>
		void DrawRangeArcs()
		{
			Hud.RangeArcsDrawn = 0;
			if (Hud.Start.Visible || Hud.RangeArcs?.Invoke() is not { } arcs || Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight) return;
			var font = ThemeDB.FallbackFont;
			var occupied = Occupied();
			int slot = 310;
			foreach (var a in arcs)
			{
				if (a.Points.Count < 2) continue;
				DrawPolyline(a.Points.ToArray(), new Color(a.Color, 0.75f), 2f, true);
				Hud.RangeArcsDrawn++;
				var lp = a.Points[a.Points.Count / 2] + new Vector2(6f, -4f);
				var (label, lfs) = UiKit.FitText(this, font, a.Label, 12, 130f);
				float w = font.GetStringSize(label, HorizontalAlignment.Left, -1, lfs).X;
				var box = new Rect2(lp - new Vector2(2f, 12f), new Vector2(w + 4f, 16f));
				if (!occupied.Exists(r => r.Intersects(box)) && new Rect2(Vector2.Zero, Size).Grow(-4f).Encloses(box))
					UiKit.DrawText(this, slot++, font, lp, label, lfs, new Color(a.Color, 0.95f), full: a.Label);
			}
		}

		/// <summary>Fernkampf (AP 2): Randimpuls — kurzer Lichtring am Rand des freien Felds in Richtung eines Treffers außerhalb des Bildes.</summary>
		void DrawEdgePulses()
		{
			double now = Time.GetTicksMsec() / 1000.0;
			Hud.EdgePulsesDrawn = 0;
			Hud._pulses.RemoveAll(p => now - p.At > 0.5);
			if (Hud._pulses.Count == 0 || Hud.Start.Visible || Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight) return;
			var field = Field();
			var c = field.GetCenter();
			foreach (var (screen, color, at) in Hud._pulses)
			{
				if (field.HasPoint(screen)) continue;   // im Bild: dort zeigt der Treffer selbst
				var dir = (screen - c).Normalized();
				if (dir == Vector2.Zero) continue;
				float k = Mathf.Min(Mathf.Abs(field.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(field.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
				var tip = c + dir * k;
				float t = (float)((now - at) / 0.5);
				DrawArc(tip, 10f + 26f * t, 0f, Mathf.Tau, 24, new Color(color, 0.9f * (1f - t)), 3f);
				Hud.EdgePulsesDrawn++;
			}
		}

		void DrawEdgeStations()
		{
			Hud.EdgeMarkers.Clear();
			_labelBoxes.Clear();
			if (Hud.Start.Visible || Hud.StationScreenPositions?.Invoke() is not { } list || Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight) return;   // UI-Umbau: nicht hinter dem Startbildschirm
			var font = ThemeDB.FallbackFont;
			var col = new Color(0.45f, 0.85f, 1f, 0.9f);
			var field = Field();
			var c = field.GetCenter();
			var occupied = Occupied();   // Runde 4: Namen und Pfeile nie über HUD-Tasten/-Beschriftungen (Runde 17: auch Kurzmeldung/Meldung)
			// Runde 37c (Prüfung M3): Aussparung als belegte Fläche — weder Pfeil noch Name dort
			{
				var si = UiScale.SafeInsets1(); var vs = GetViewportRect().Size;
				if (si.Left > 0f) occupied.Add(new Rect2(0, 0, si.Left, vs.Y));
				if (si.Right > 0f) occupied.Add(new Rect2(vs.X - si.Right, 0, si.Right, vs.Y));
				if (si.Top > 0f) occupied.Add(new Rect2(0, 0, vs.X, si.Top));
				if (si.Bottom > 0f) occupied.Add(new Rect2(0, vs.Y - si.Bottom, vs.X, si.Bottom));
			}
			// Runde 17: dem Gefechtsziel und seinem Pfeil ausweichen; im Gefecht nur die drei wichtigsten Stationen (verteidigte zuerst)
			if (_arrowBox is { } ab) occupied.Add(ab.Grow(12f));
			if (Hud.TargetScreenPosition?.Invoke() is { } tsp) occupied.Add(new Rect2(tsp - new Vector2(60f, 40f), new Vector2(120f, 80f)));
			int maxMarkers = Hud.EdgeThin ? 3 : 10;
			foreach (var (screen, name, id) in list)
			{
				// Runde 16 (Handy-Test: Pfeile lagen unter „Karte“, Stationen unter HUD-Tasten waren nicht wählbar): nur Stationen im freien Feld sind selbst
				// antippbar — alles andere (außerhalb des Bildes oder unter einer HUD-Fläche) bekommt einen Pfeil am Rand des freien Feldes
				if (field.Grow(24f).HasPoint(screen) && !occupied.Exists(r => r.HasPoint(screen))) continue;
				var dir = (screen - c).Normalized();
				if (dir == Vector2.Zero) continue;
				float t = Mathf.Min(Mathf.Abs(field.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(field.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
				var tip = c + dir * t;
				// dicht beieinander liegende Stationen: nur ein Marker (Namen liefen übereinander)
				if (occupied.Exists(r => r.HasPoint(tip))) continue;
				bool near = false;
				foreach (var (mp, _) in Hud.EdgeMarkers) if (mp.DistanceTo(tip - dir * 18f) < 70f) { near = true; break; }
				if (near) continue;
				if (Hud.EdgeMarkers.Count >= maxMarkers) break;
				var side = new Vector2(-dir.Y, dir.X) * 9f;
				DrawColoredPolygon(new[] { tip, tip - dir * 18f + side, tip - dir * 18f - side }, col);
				// Runde 35c (Prüfwerkzeug: Randbeschriftungen nach 20 Zeichen abgeschnitten): ohne Besitzerkürzel (der Pfeil zeigt nur die Richtung), mit der
				// Schrift eingepasst — erst kleiner bis zur Untergrenze, dann „…“
				string bare = System.Text.RegularExpressions.Regex.Replace(name, @"^\[[A-Z]{2,4}\]\s*", "");
				// Runde 44: die Entfernung („ · 1,2 km“) bleibt immer sichtbar — gekürzt wird nur der Name davor
				int dk = bare.LastIndexOf(" · ", StringComparison.Ordinal);
				string distPart = dk >= 0 ? bare[dk..] : "";
				float dw = distPart.Length > 0 ? font.GetStringSize(distPart, HorizontalAlignment.Left, -1, 13).X : 0f;
				var (namePart, lfs) = UiKit.FitText(this, font, dk >= 0 ? bare[..dk] : bare, 13, (dk >= 0 ? 290f : 190f) - dw);   // Runde 44: mit Entfernung breiter (Kleinstationen „Leichte Waffenstellung Alpha · 220 m“ wurden gekürzt)
				string label = namePart + distPart;
				float w = font.GetStringSize(label, HorizontalAlignment.Left, -1, lfs).X;
				var lp = tip - dir * 30f - new Vector2(w / 2f, -4f);
				// HUD-Neu: rechts reicht das freie Feld bis an den Bildrand — den Namen in die sichere Fläche schieben (lief rechts aus dem Bild)
				{
					var si2 = UiScale.SafeInsets1(); var vs2 = GetViewportRect().Size;
					lp.X = Mathf.Clamp(lp.X, si2.Left + 6f, MathF.Max(si2.Left + 6f, vs2.X - si2.Right - 6f - w));
				}
				var box = new Rect2(lp - new Vector2(4f, 13f), new Vector2(w + 8f, 18f));
				// Namen nur, wo sie nicht über einem schon gezeichneten Namen liegen (der Pfeil bleibt)
				if (!_labelBoxes.Exists(b => b.Intersects(box)) && !occupied.Exists(r => r.Intersects(box)))
				{
					_labelBoxes.Add(box);
					DrawRect(box, new Color(0.02f, 0.04f, 0.09f, 0.75f));
					UiKit.DrawText(this, 100 + _labelBoxes.Count, font, lp, label, lfs, col, full: bare);
				}
				Hud.EdgeMarkers.Add((tip - dir * 18f, id));
			}
		}

		/// <summary>Runde 41: Gold-Randpfeile der Missionsziele am Rand des freien Felds (höchstens 3, wie Runde 17); im Bild zeichnet das Leuchtfeuer selbst.</summary>
		void DrawMissionEdges()
		{
			Hud.MissionEdgeMarkers.Clear();
			if (Hud.Start.Visible || Hud.MissionEdges?.Invoke() is not { } list || (Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight)) return;
			var font = ThemeDB.FallbackFont;
			var col = FlightHud.MissionGold;
			var field = Field();
			var c = field.GetCenter();
			var occupied = Occupied();
			if (_arrowBox is { } ab) occupied.Add(ab.Grow(12f));
			foreach (var (screen, label0, mid) in list)
			{
				if (Hud.MissionEdgeMarkers.Count >= 3) break;
				if (field.Grow(24f).HasPoint(screen) && !occupied.Exists(r => r.HasPoint(screen))) continue;   // im freien Feld sichtbar: Leuchtfeuer in der Welt
				var dir = (screen - c).Normalized();
				if (dir == Vector2.Zero) continue;
				float t = Mathf.Min(Mathf.Abs(field.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(field.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
				var tip = c + dir * t;
				if (occupied.Exists(r => r.HasPoint(tip))) continue;
				bool near = false;
				foreach (var (mp, _) in Hud.EdgeMarkers) if (mp.DistanceTo(tip - dir * 18f) < 70f) { near = true; break; }
				foreach (var (mp, _) in Hud.MissionEdgeMarkers) if (mp.DistanceTo(tip - dir * 20f) < 70f) { near = true; break; }
				if (near) continue;
				var side = new Vector2(-dir.Y, dir.X) * 10f;
				DrawColoredPolygon(new[] { tip, tip - dir * 20f + side, tip - dir * 20f - side }, new Color(col, 0.95f));
				var (label, lfs) = UiKit.FitText(this, font, label0, 13, 190f);
				float w = font.GetStringSize(label, HorizontalAlignment.Left, -1, lfs).X;
				var lp = tip - dir * 32f - new Vector2(w / 2f, -4f);
				{
					var si2 = UiScale.SafeInsets1(); var vs2 = GetViewportRect().Size;
					lp.X = Mathf.Clamp(lp.X, si2.Left + 6f, MathF.Max(si2.Left + 6f, vs2.X - si2.Right - 6f - w));
				}
				var box = new Rect2(lp - new Vector2(4f, 13f), new Vector2(w + 8f, 18f));
				if (!_labelBoxes.Exists(b => b.Intersects(box)) && !occupied.Exists(r => r.Intersects(box)))
				{
					_labelBoxes.Add(box);
					DrawRect(box, new Color(0.09f, 0.07f, 0.01f, 0.8f));
					UiKit.DrawText(this, 200 + _labelBoxes.Count, font, lp, label, lfs, col, full: label0);
				}
				Hud.MissionEdgeMarkers.Add((tip - dir * 20f, mid));
			}
		}

		/// <summary>Sonnen: ein orangefarbener Randpfeil mit Entfernung zur Sonne, solange ihr Mittelpunkt außerhalb des freien Felds liegt.</summary>
		void DrawSunEdge()
		{
			Hud.SetSunEdgeMarker(null);
			if (Hud.Start.Visible || Hud.SunEdge?.Invoke() is not { } sun || (Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight)) return;
			var field = Field();
			var occupied = Occupied();
			if (_arrowBox is { } ab) occupied.Add(ab.Grow(12f));   // nie über dem Zielpfeil samt Namen
			if (field.Grow(24f).HasPoint(sun.Screen) && !occupied.Exists(r => r.HasPoint(sun.Screen))) return;
			var c = field.GetCenter();
			var dir = (sun.Screen - c).Normalized();
			if (dir == Vector2.Zero) return;
			float t = Mathf.Min(Mathf.Abs(field.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(field.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
			var tip = c + dir * t;
			if (occupied.Exists(r => r.HasPoint(tip))) return;
			var col = new Color(1f, 0.62f, 0.25f);
			var side = new Vector2(-dir.Y, dir.X) * 11f;
			DrawColoredPolygon(new[] { tip, tip - dir * 22f + side, tip - dir * 22f - side }, new Color(col, 0.95f));
			var font = ThemeDB.FallbackFont;
			var (label, lfs) = UiKit.FitText(this, font, sun.Label, 13, 190f);
			float w = font.GetStringSize(label, HorizontalAlignment.Left, -1, lfs).X;
			var lp = tip - dir * 34f - new Vector2(w / 2f, -4f);
			var si = UiScale.SafeInsets1(); var vs = GetViewportRect().Size;
			lp.X = Mathf.Clamp(lp.X, si.Left + 6f, MathF.Max(si.Left + 6f, vs.X - si.Right - 6f - w));
			var box = new Rect2(lp - new Vector2(4f, 13f), new Vector2(w + 8f, 18f));
			if (!_labelBoxes.Exists(b => b.Intersects(box)) && !occupied.Exists(r => r.Intersects(box)))
			{
				_labelBoxes.Add(box);
				DrawRect(box, new Color(0.12f, 0.05f, 0.01f, 0.8f));
				UiKit.DrawText(this, 300, font, lp, label, lfs, col, full: sun.Label);
			}
			Hud.SetSunEdgeMarker(tip - dir * 22f);
		}

		/// <summary>Wurmlöcher: violette Randpfeile mit Entfernung (wie die Sonne), solange das Wurmloch außerhalb des freien Felds liegt.</summary>
		void DrawWormholeEdges()
		{
			Hud.WormholeEdgeMarkers.Clear();
			if (Hud.Start.Visible || Hud.WormholeEdges?.Invoke() is not { Count: > 0 } list || (Hud.Screens.Current != null && Hud.Screens.Current != Hud.Flight)) return;
			var field = Field();
			var occupied = Occupied();
			if (_arrowBox is { } ab) occupied.Add(ab.Grow(12f));   // nie über dem Zielpfeil samt Namen
			var font = ThemeDB.FallbackFont;
			var col = new Color(0.78f, 0.55f, 1f);
			foreach (var (screen, text) in list)
			{
				if (field.Grow(24f).HasPoint(screen) && !occupied.Exists(r => r.HasPoint(screen))) continue;
				var c = field.GetCenter();
				var dir = (screen - c).Normalized();
				if (dir == Vector2.Zero) continue;
				float t = Mathf.Min(Mathf.Abs(field.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(field.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
				var tip = c + dir * t;
				if (occupied.Exists(r => r.HasPoint(tip))) continue;
				var side = new Vector2(-dir.Y, dir.X) * 10f;
				DrawColoredPolygon(new[] { tip, tip - dir * 20f + side, tip - dir * 20f - side }, new Color(col, 0.95f));
				var (label, lfs) = UiKit.FitText(this, font, text, 13, 200f);
				float w = font.GetStringSize(label, HorizontalAlignment.Left, -1, lfs).X;
				var lp = tip - dir * 32f - new Vector2(w / 2f, -4f);
				var si = UiScale.SafeInsets1(); var vs = GetViewportRect().Size;
				lp.X = Mathf.Clamp(lp.X, si.Left + 6f, MathF.Max(si.Left + 6f, vs.X - si.Right - 6f - w));
				var box = new Rect2(lp - new Vector2(4f, 13f), new Vector2(w + 8f, 18f));
				if (!_labelBoxes.Exists(b => b.Intersects(box)) && !occupied.Exists(r => r.Intersects(box)))
				{
					_labelBoxes.Add(box);
					DrawRect(box, new Color(0.08f, 0.02f, 0.14f, 0.8f));
					UiKit.DrawText(this, 320 + Hud.WormholeEdgeMarkers.Count, font, lp, label, lfs, col, full: text);
				}
				Hud.WormholeEdgeMarkers.Add(tip - dir * 20f);
			}
		}

		public Hud Hud = null!;
		public TargetMarker() { MouseFilter = MouseFilterEnum.Ignore; SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); }
		public override void _Process(double delta) => QueueRedraw();

		public override void _Draw()
		{
			DrawnText.Clear(this);   // Runde 35c: Randbeschriftungen werden je Bild neu gemeldet
			_arrowBox = null;
			DrawTargetArrow();   // Runde 16 (Runde 17: zuerst — die Stationspfeile weichen ihm aus)
			DrawRangeArcs();     // Fernkampf (AP 2): Reichweitenmarken
			DrawEdgePulses();    // Fernkampf (AP 2): Randimpuls bei Treffern außerhalb des Bildes
			DrawEdgeStations();
			DrawThreatEdges();   // Fernkampf (AP 2): Pfeilgruppe weiterer Gegner außerhalb
			DrawMissionEdges();   // Runde 41: Gold-Randpfeile der Missionsziele (höchstens 3)
			DrawSunEdge();   // Sonnen: Randpfeil zur Sonne, wenn sie nicht im Bild ist
			DrawWormholeEdges();   // Wurmlöcher: violette Randpfeile
			var p = Hud.TargetScreenPosition?.Invoke();
			if (p is not { } pos) return;
			var rect = new Rect2(Vector2.Zero, Size).Grow(-30f);
			var col = new Color(1f, 0.9f, 0.3f);
			// Runde 17: Zielring nie über HUD-Tasten (rechts über Laser/Geschütz gesehen)
			if (rect.HasPoint(pos)) { if (!Occupied().Exists(r => r.Intersects(new Rect2(pos - new Vector2(24f, 24f), new Vector2(48f, 48f))))) DrawArc(pos, 22f, 0, Mathf.Tau, 32, col, 3f); return; }
			var c = Size / 2f;
			var dir = (pos - c).Normalized();
			float t = Mathf.Min(Mathf.Abs(rect.Size.X / 2f / (dir.X == 0 ? 0.0001f : dir.X)), Mathf.Abs(rect.Size.Y / 2f / (dir.Y == 0 ? 0.0001f : dir.Y)));
			var tip = c + dir * t;
			var side = new Vector2(-dir.Y, dir.X) * 12f;
			DrawColoredPolygon(new[] { tip, tip - dir * 24f + side, tip - dir * 24f - side }, col);
		}
	}
}

/// <summary>Fernkampf (AP 2): ein Reichweitenbogen in Bildpunkten (Punktfolge, Farbe, Beschriftung).</summary>
public sealed record RangeArcView(List<Vector2> Points, Color Color, string Label);
