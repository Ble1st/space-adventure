using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Game;
using SpaceAdventure.Ui;
using SpaceAdventure.Ui.Kit;
using SpaceAdventure.Ui.Screens;
using SpaceAdventure.World;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;

namespace SpaceAdventure;

/// <summary>
/// Kompositionswurzel: verdrahtet Session, Sektoransicht, Spielerschiff und Oberfläche und übersetzt Eingaben in
/// Steuerwünsche. Neue Features hängen sich als eigene Komponenten an, statt diese Klasse aufzublähen.
/// Lenkpriorität: Tempo-Slider und Wendetasten/Tasten > Zeiger (gedrückt halten = zum Zeiger fliegen) > Autopilot;
/// manuelle Bedienung bricht Autopilot und Auto-Mining ab. Antippen eines Ziels = Autopilot-Ziel.
/// Kamera: frei um das Schiff schwenkbar (Rechnung in SpaceSim.Core.Flight.OrbitCamera), bleibt immer auf das
/// Schiff ausgerichtet; Standardansicht = früherer fester Offset (0, 38, 24). Zwei Finger schwenken/zoomen,
/// rechte/mittlere Maustaste + Rad am Desktop; „Kamera ↺“ setzt zurück. Wird nicht im Spielstand gespeichert.
/// </summary>
public partial class Main : Node3D
{
	const float GateRadius = 10f;
	const float WheelZoomIn = 0.88f, WheelZoomOut = 1f / 0.88f;

	GameSession _session = null!;
	/// <summary>Ausbau Punkt 16: neue Spiele der Prüfläufe mit vollem Wissen.</summary>
	internal bool TestKnowAll;

	/// <summary>
	/// Reichweiten und Trefferkurve: die Prüfläufe (Selbsttest usw.) sind auf die alten Waffenreichweiten kalibriert (Zielkarten, Annäherung, Raketenreichweite) und
	/// bauen ihre Welt mit den drei Schaltern aus — wie die Kerntests (<c>TestWorlds.Def</c>). Wirkung der neuen Regeln: <c>ReichweiteTests</c>.
	/// </summary>
	void RevertRangesForChecks(SpaceSim.Core.Content.WorldDef def)
	{
		if (!TestKnowAll || TestNewRules) return;
		def.Rules ??= new EconomyRules();
		def.Rules.RangeScaleV2 = false; def.Rules.HitCurveV2 = false; def.Rules.RoleDistances = false;
		def.Rules.FixedMounts = false; def.Rules.LineOfFire = false; def.Rules.StationGiantGuns = false;   // feste Stellungen/Schusslinie/riesige Stationstürme: ältere Prüfstufen sind auf die alten Gefechtswerte kalibriert (Stufe 240 schaltet eigens ein)
		def.Rules.ShipVariants = false;   // Abweichende KI-Ausruestung: Pruefstufen erwarten Werksfits (Stufe 260 schaltet eigens ein)
		def.Rules.EncounterMotion = false;   // NPC-Bewegung bei Begegnungen: Startabstand und Bahnen der Prüfstufen sind auf die feste Bewegung kalibriert (Stufe 220 schaltet eigens ein)
		def.Rules.FleeHoldTicks = 0; def.Rules.PoliceHunt = false;   // Flucht dauert länger / Polizeijagd: ältere Prüfstufen erwarten das sofortige Entkommen und die alte Festnahme (Stufe 350/351 schalten eigens ein)
		def.Rules.CombatDynamics = false;   // Dynamisches Gefecht: ältere Prüfstufen sind auf die alte Bewegung kalibriert (Stufe 350 schaltet eigens ein)
		if (def.Player?.StartOptions?.Find(o => o.Key == "war") is { Scenario: { } war }) war.Wingmen = new() { "bastion", "bastion", "bastion" };   // Fehlerrunde: Kriegstest-Verband mit Zerstörern gilt für die ausgelieferten Regeln; die Prüfstufen (85, 88, 140 …) sind auf vier Bollwerke mit den alten Gefechtswerten kalibriert (KriegstestStandardTests prüft das neue Paket)
	}

	/// <summary>Selbsttest-Stufe 220: das nächste neue Spiel behält die Regeln der Standardwelt (neue Reichweiten, NPC-Bewegung bei Begegnungen).</summary>
	internal bool TestNewRules;

	/// <summary>Neue Standardwelt (Neues Spiel, Startpaket); in Prüfläufen mit den alten Reichweiten.</summary>
	SpaceSim.Core.Model.Universe NewDefaultWorld(string? startOption)
	{
		if (!TestKnowAll) return SpaceSim.Core.Content.WorldBuilder.BuildDefault(startOption: startOption);
		var def = SpaceSim.Core.Content.WorldBuilder.Parse(SpaceSim.Core.Content.WorldBuilder.DefaultWorldJson());
		RevertRangesForChecks(def);
		return SpaceSim.Core.Content.WorldBuilder.Build(def, null, startOption);
	}
	/// <summary>Ausbau Punkt 16: Erkundungs-Stufe — neue Spiele mit beschränktem Wissen wie im echten Spiel.</summary>
	internal bool TestIntelOn;
	bool _allSystems;   // Phase 14: Weltaufbau mit eingeschaltetem Treibstoff und Forschung (Selbsttest, Bildschirmfotos)
	SectorView _view = null!;
	MissionView _missions = null!;   // Runde 41: Leuchtfeuer der Missionsziele
	PlayerShip _player = null!;
	Camera3D _cam = null!;
	Hud _hud = null!;
	Fx _fx = null!;
	AnchorView _anchors = null!;   // Phase 32: Ankertrossen der Kontaktschürfer
	Sfx _sfx = null!;
	/// <summary>Runde 12: Musikregler (Zustand aus dem Core, Schichten/Stimmungen/Signale aus music.json).</summary>
	SpaceAdventure.Audio.MusicDirector _music = null!;
	internal SpaceAdventure.Audio.MusicDirector TestMusic => _music;
	MiningView _mining = null!;
	CombatView _combat = null!;   // Phase 24: Schüsse der NPC-Gefechte im Spielersektor
	/// <summary>Phase 25: Spielerkampf (Zielwahl, Schüsse über die Core-Regel, Dauerfeuer, Beschusswarnung).</summary>
	readonly CombatController _fight = new();
	/// <summary>Phase 26: Bergung (gewähltes Wrack, Traktor zieht Fracht, Schacht „Bergen“ birgt Module).</summary>
	readonly SalvageController _salvage = new();

	// Kamera: Winkel/Abstand als reine Core-Rechnung, Ist-Offset folgt weich (Standard = früherer CamOffset 0,38,24)
	readonly OrbitCamera _orbit = new();
	CamVec3 _camOffset;

	// Abbau: Spieler-Mikrosimulation (flüchtig), Automodus und manuelle Bedienung
	readonly OreChunks _chunks = new();
	readonly MiningAutopilot _miner = new();
	bool _tractorOn;
	bool _fireRequested;   // Einzelschuss angefordert (Tipp auf "Feuer" oder Taste F)
	Asteroid? _mineTarget;
	float _sinceHit = 99f;
	int _hitCount;
	string _lastHit = "";
	float _lowestHull = 100f;
	bool _transition;   // Ein-/Ausdocken läuft (Schiff animiert, keine Kollision)
	string _mineHint = "";
	float _hintCooldown;
	MiningStep? _miningStep;
	int _sales;

	NavTarget? _target;
	StationId? _targetStation;
	/// <summary>Phase 31: gewähltes Tor (Tipp auf ein Tor) — Ziel für „Tor angreifen“ und die Zielkarte.</summary>
	GateId? _targetGate;
	StationId? _docked;
	bool _autopilot, _fast;
	/// <summary>Runde 45 (Befehlsstand): die Person sitzt im aktiven Schiff, das seinen Befehl NPC-artig ausführt — Steuerung gesperrt,
	/// Kamera frei, X unten links (Hud.Spectate) hebt ihn auf (Befehl beendet, Steuerung zurück). Core-Spiegel: Universe.PlayerSpectates.</summary>
	bool _spectate;
	float _jumpCooldown, _autosave, _dockRefresh, _ccRefresh;
	float _hitFlash;

	// Zeiger in der Welt (nicht über Oberfläche): Wischen = Kamera schwenken, Antippen = Ziel wählen (kein Fliegen per Touch)
	int _pointerFinger = -1;
	bool _pointerDragging;
	Vector2 _pointerPos, _pointerStart;
	double _pointerDownAt;

	// Kamera-Gesten: alle aktiven Touch-Finger (ab zweien schwenkt/zoomt die Kamera), Mauszug mit rechter/mittlerer Taste
	readonly Dictionary<int, Vector2> _touch = new();
	bool _camMouseDrag;
	float _pinchLast;

	Ship PlayerData => _session.Player;
	/// <summary>Phase 10: Meldung des letzten Sprungversuchs (Grund einer Ablehnung oder Zollquittung; Selbsttest).</summary>
	public string LastJumpMessage { get; private set; } = "";
	/// <summary>Phase 11: letzte Meldung zu Überfall, Kontrolle oder Vorwarnung (Selbsttest).</summary>
	public string LastSecurityMessage { get; private set; } = "";

	public override void _Ready()
	{
		Ui.InputLog.Init();
		AddChild(new Ui.InputLogNode());   // zweiter Handytest A15: Eingabe-Protokoll „[input]“ (Debug-Build)
		World.GfxVariant.FromArgs(OS.GetCmdlineUserArgs());   // Grafik-Varianten zum Vergleichen (docs/GRAFIK.md)
		BuildEnvironment();
		BuildStars();

		_view = new SectorView(); AddChild(_view);
		_missions = new MissionView(); AddChild(_missions);   // Runde 41
		_mining = new MiningView { GoodColor = id => GoodColor(id) }; AddChild(_mining);
		_combat = new CombatView(); AddChild(_combat);
		// Runde 11: Schüsse und Raketen starten an der sichtbaren Stellung des feuernden Slots (Schiff) bzw. Geschützes (Station)
		_combat.MuzzleOf = (id, slot) => id == _session.U.PlayerShip ? PlayerMuzzle(slot) : _view.Muzzle(id, slot);
		_combat.MuzzleDirOf = (id, slot) => id == _session.U.PlayerShip ? _player.Visual?.Hardpoints.Direction(slot) : _view.MuzzleDirection(id, slot);
		_combat.StationMuzzleOf = _view.StationMuzzle;
		_combat.StationMuzzleDirOf = _view.StationMuzzleDirection;
		_combat.RadiusOf = ShipHalfLength;   // Grafik-Varianten: Größe der Schildschale
		_player = new PlayerShip(); AddChild(_player);
		_fx = new Fx(); AddChild(_fx);
		_siteFx = new SiteTransfer { Name = "SiteTransfer" }; AddChild(_siteFx);   // Baustelle: Materialstrom (Main.SiteTransfer.cs)
		_anchors = new AnchorView { Name = "Anchors", Fx = _fx }; AddChild(_anchors);
		SpaceAdventure.Audio.AudioSettings.Init();   // Runde 12: Busse „Musik“/„Effekte“ und gespeicherte Lautstärken (user://settings.cfg)
		SpaceAdventure.Game.LanguageSettings.Init();   // Sprache: Deutsch/English aus user://settings.cfg (oder --lang=)
		SpaceAdventure.Game.LanguageSettings.Changed += OnLanguageChanged;
		SpaceAdventure.Game.CameraSettings.Load().ApplyTo(_orbit);   // Runde 44: Kameramodus/Rückansicht aus user://settings.cfg
		Ui.Kit.UiScale.Init(GetTree().Root);   // Runde 31: UI-Größe aus DPI und Stufe; Runde 33: wirkt je Schicht (Flug-HUD), Wurzel bleibt 1
		_sfx = new Sfx(); AddChild(_sfx);
		_music = new SpaceAdventure.Audio.MusicDirector(); AddChild(_music);
		_cam = new Camera3D { Fov = 50f, Far = 4000f }; AddChild(_cam);
		_hud = new Hud(); AddChild(_hud);

		_hud.TargetScreenPosition = ScreenPositionOfTarget;
		_hud.StationScreenPositions = StationScreenPositions;
		_hud.MissionEdges = MissionScreenPositions;   // Runde 41: Gold-Randpfeile der Missionsziele
		_hud.SunEdge = SunScreenPosition;   // Sonnen: Randpfeil zur Sonne
		_hud.WormholeEdges = WormholeScreenPositions;   // Wurmlöcher: violette Randpfeile
		_hud.FreeField = () => _session != null ? FreeFieldPixels() : new Rect2();   // Runde 16
		_hud.TargetEdge = TargetEdge;
		_hud.ThreatEdges = ThreatEdges;   // Fernkampf (AP 2): Pfeilgruppe, Reichweitenmarken
		_hud.RangeArcs = RangeArcMarks;
		_hud.Flight.MapPressed += () => { _sfx.Play(SfxId.Click); OpenMapWindow(); };   // Nutzerwunsch: große Karte als eigenes Fenster (Universum/Sektor), die kleine Sternenkarte entfällt
		_hud.Flight.HamburgerPressed += () => { _sfx.Play(SfxId.Click); ToggleCommand(); };
		WireScanAndBar();   // UI-Umbau: Kopfleiste, Scanliste, Frachtzeile
		WireRoute();        // Mehrpunkt-Route: Kartenmenü und Routenliste
		_hud.Flight.AutopilotPressed += () => { if (SpectateBlocks()) { _hud.Flight.SetAutopilot(false); return; } ToggleAutopilot(); };
		_hud.Flight.AutoMinePressed += () => { if (SpectateBlocks()) { _hud.Flight.SetAutoMine(false); return; } SetAutoMining(_hud.Flight.AutoMineOn); };
		_hud.Flight.ContextPressed += () => { if (!SpectateBlocks()) ContextAction(); };
		_hud.Flight.SetCommandBadge(0);   // Runde 40: echter Comms-Zähler folgt in UpdateHud je Bild
		_hud.Flight.BayDown += b => { if (!SpectateBlocks()) OnBayDown(b); };
		_hud.Flight.AllFire += () => { if (!SpectateBlocks()) FireReadyBays(); };
		_hud.Flight.GroupDown += g => { if (!SpectateBlocks()) OnGroupDown(g); };   // HUD-Neu: Gruppenknopf im Daumenbogen
		// Phase 25: Dauerfeuer und „Nächster Gegner“
		_hud.Flight.AutoFirePressed += () =>
		{
			if (SpectateBlocks()) return;
			_fight.AutoFire = !_fight.AutoFire;
			// Spielerkontrolle (2026-12-12): Dauerfeuer dreht das Schiff nicht mehr mit — Ausrichtung entscheidet der Spieler
			_sfx.Play(SfxId.Click);
			_hud.Toast(_fight.AutoFire ? "Dauerfeuer an" : "Dauerfeuer aus");
		};
		_hud.Flight.NextEnemyPressed += SelectNextEnemy;
		_hud.Flight.AimAssistPressed += () =>
		{
			if (SpectateBlocks()) return;
			_aimAssist = !_aimAssist;
			_aimOffFor = _aimAssist ? null : AimKey();   // Runde 4: bewusstes Aus gilt bis zum Zielwechsel
			_sfx.Play(SfxId.Click);
			_hud.Toast(_aimAssist ? "Ziel folgen an: die Nase folgt dem Ziel (◀ ▶ übersteuern)" : "Ziel folgen aus");
		};
		_hud.Flight.StationAttackPressed += () => { if (!SpectateBlocks()) ArmStationAttack(); };   // Phase 28
		_hud.Flight.GateAttackPressed += () => { if (!SpectateBlocks()) ArmGateAttack(); };   // Phase 31
		_hud.Flight.WingAttackPressed += () => { if (!SpectateBlocks()) OrderWingAttack(); };   // Ausbau Punkt 1: „Verband greift an“
		_hud.Flight.SurrenderPressed += () => { if (!SpectateBlocks()) Surrender(); };
		// Phase 23: Leistungsverteilung (Core-Regel; die Taste liefert schon die gewünschte Stellung, erneutes Tippen = ausgeglichen)
		_hud.Flight.PowerModePressed += m =>
		{
			_sfx.Play(SfxId.Click);
			SpaceSim.Core.Combat.ShipSystems.SetMode(_session.U, PlayerData, m);
			_hud.Toast(SpaceSim.Core.Combat.ShipSystems.ModeEffect(PlayerData.PowerMode, PlayerData.Stats.PowerStorage > 0f));   // Gerätetest: spürbare Rückmeldung
		};
		// Richtungsschilde: Taste „Schild ausrichten“ (Core-Regel ShieldSectors.SetFocus; Umlenken pausiert kurz die Regeneration)
		_hud.Flight.ShieldFocusPressed += f =>
		{
			_sfx.Play(SfxId.Click);
			if (SpaceSim.Core.Combat.ShieldSectors.SetFocus(_session.U, PlayerData, f))
				_hud.Toast(f == SpaceSim.Core.Model.ShieldFocus.Balanced ? "Schild ausgeglichen" : $"Schild nach {SpaceSim.Core.Combat.ShieldSectors.FocusName(f)} — Ladung umgelenkt");
		};
		_hud.Command.Action += OnCommandAction;
		_hud.Start.Action += OnStartAction;
		// Mehrere Spielstände: Laden / Speichern unter
		_hud.Saves.LoadRequested += id => OnMenu("loadslot:" + id);
		_hud.Saves.SaveRequested += SaveAs;
		_hud.Universe.StartRequested += (code, pkg) => { _sfx.Play(SfxId.Click); OnMenu($"newcode:{code}:{pkg}"); };   // Ausbau Punkt 18: Zufallsuniversum aus der Einstellseite
		_hud.Universe.Closed += () => _hud.Start.Invalidate();
		_hud.Spectate.ExitPressed += ExitSpectate;   // Runde 45: X des Befehlsstands
		_hud.Map.SectorSelected += sector => SetTarget(Navigator.ForSector(_session.U, sector, _session.U.PlayerShip), null);
		_hud.Map.JumpSelected += StartJumpTo;   // Sprungantrieb: Ziel auf der Karte
		// Runde 37b (Handytest r37 N1, Blocker: Dock → „≡ Menü“ → „Karte“ → „Schließen“ ließ nur die nackte 3D-Szene zurück — die Karte meldete das Schließen,
		// niemand hörte zu, angedockt war weder Dock-Menü noch Flug-HUD sichtbar): jedes Schließen der Karte führt zur Grundansicht zurück
		_hud.Map.Closed += ShowBase;
		_hud.DockMenu.AreaSelected += OnDockArea;
		_hud.DockMenu.UndockPressed += Undock;
		_hud.DockMenu.InventoryPressed += () => { _sfx.Play(SfxId.Click); OpenInventory(); };   // UI-Umbau: Frachtband im Dock-Menü
		_hud.DockMenu.LeavePressed += LeaveShip;   // zu Fuß in der Station (das Schiff bleibt angedockt, Befehl läuft weiter)
		_hud.DockMenu.MenuPressed += ToggleCommand;   // Runde 23
		_hud.DockTrade.AreaSelected += OnDockArea;
		_hud.DockTrade.BackToMenu += ShowDockMenu;
		_hud.DockTrade.UndockPressed += Undock;
		_hud.DockTrade.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockInfo.AreaSelected += OnDockArea;
		_hud.DockInfo.BackToMenu += ShowDockMenu;
		_hud.DockInfo.UndockPressed += Undock;
		_hud.DockRepair.AreaSelected += OnDockArea;
		_hud.DockRepair.BackToMenu += ShowDockMenu;
		_hud.DockRepair.UndockPressed += Undock;
		_hud.DockRepair.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockOutfitter.AreaSelected += OnDockArea;
		_hud.DockOutfitter.BackToMenu += ShowDockMenu;
		_hud.DockOutfitter.UndockPressed += Undock;
		_hud.DockOutfitter.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockShipyard.AreaSelected += OnDockArea;
		_hud.DockShipyard.BackToMenu += ShowDockMenu;
		_hud.DockShipyard.UndockPressed += Undock;
		_hud.DockShipyard.Executed += ok => _sfx.Play(ok ? SfxId.Dock : SfxId.Click);
		_hud.DockStorage.AreaSelected += OnDockArea;
		_hud.DockStorage.BackToMenu += ShowDockMenu;
		_hud.DockStorage.UndockPressed += Undock;
		_hud.DockStorage.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockBlackMarket.AreaSelected += OnDockArea;
		_hud.DockBlackMarket.BackToMenu += ShowDockMenu;
		_hud.DockBlackMarket.UndockPressed += Undock;
		_hud.DockBlackMarket.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockBar.AreaSelected += OnDockArea;
		_hud.DockBar.BackToMenu += ShowDockMenu;
		_hud.DockBar.UndockPressed += Undock;
		_hud.DockBar.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockAuthority.AreaSelected += OnDockArea;
		_hud.DockAuthority.BackToMenu += ShowDockMenu;
		_hud.DockAuthority.UndockPressed += Undock;
		_hud.DockAuthority.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockMissions.AreaSelected += OnDockArea;
		_hud.DockMissions.BackToMenu += ShowDockMenu;
		_hud.DockMissions.UndockPressed += Undock;
		_hud.DockMissions.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockResearch.AreaSelected += OnDockArea;
		_hud.DockResearch.BackToMenu += ShowDockMenu;
		_hud.DockResearch.UndockPressed += Undock;
		_hud.DockResearch.Executed += ok => _sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.DockHangar.Executed += (svc, ok) => _sfx.Play(ok ? SfxId.Dock : SfxId.Click);
		_hud.DockHangar.Executed += (svc, ok) => { if (ok && !_session.U.PlayerOnFoot && PlayerData.Command is not null) SetSpectate(true); };   // Runde 45: z. B. Heimkehr für das eigene Schiff — der Befehl läuft, die Person schaut zu
		_hud.DockHangar.CommandsRequested += id => { _hud.CcFleet.Select(id); OpenCcArea(CommandAreas.Fleet); };
		_hud.DockHangar.AreaSelected += OnDockArea;
		// Phase 12: Taxi — die Fahrt ist gebucht (Spieler sitzt am Ziel im neuen Schiff), die Reisezeit vergeht im Zeitraffer
		_hud.DockTaxi.AreaSelected += OnDockArea;
		_hud.DockTaxi.BackToMenu += ShowDockMenu;
		_hud.DockTaxi.UndockPressed += Undock;
		_hud.DockTaxi.Booked += OnTaxiBooked;
		_hud.DockHangar.BackToMenu += ShowDockMenu;
		_hud.DockHangar.UndockPressed += Undock;
		_hud.DockPlaceholder.AreaSelected += OnDockArea;
		_hud.DockPlaceholder.BackToMenu += ShowDockMenu;
		_hud.DockPlaceholder.UndockPressed += Undock;
		// Kommandozentrale (UI.md Abschnitt 4): Bereiche der linken Leiste, „← Flug“, echte Aktionen
		_hud.CcUniverse.AreaSelected += OpenCcArea;
		_hud.CcSector.AreaSelected += OpenCcArea;
		_hud.CcFactions.AreaSelected += OpenCcArea;
		_hud.CcMyFaction.AreaSelected += OpenCcArea;
		_hud.CcFleet.AreaSelected += OpenCcArea;
		_hud.CcAssets.AreaSelected += OpenCcArea;
		_hud.CcBuild.AreaSelected += OpenCcArea;
		_hud.CcSites.AreaSelected += OpenCcArea;
		_hud.CcSites.BackToFlight += CloseCommand;
		_hud.CcSites.AutopilotRequested += (nav, st) => { SetTarget(nav, st); CloseCommand(); };   // Baustellen-Paket: „Hingehen“
		_hud.CcBuild.PlaceRequested += BeginPlacement;   // eigene Stationen: Bauplatz im Flug wählen
		WirePlacement();
		_hud.CcComms.AreaSelected += OpenCcArea;
		_hud.CcSystem.AreaSelected += OpenCcArea;
		_hud.CcUniverse.BackToFlight += CloseCommand;
		_hud.CcSector.BackToFlight += CloseCommand;
		_hud.CcFactions.BackToFlight += CloseCommand;
		_hud.CcMyFaction.BackToFlight += CloseCommand;
		_hud.CcFleet.BackToFlight += CloseCommand;
		_hud.CcAssets.BackToFlight += CloseCommand;
		_hud.CcBuild.BackToFlight += CloseCommand;
		_hud.CcComms.BackToFlight += CloseCommand;
		_hud.CcSystem.BackToFlight += CloseCommand;
		_hud.CcUniverse.OpenSectorMap += sec => { _hud.CcSector.SelectedSector = sec; _sectorChosen = true; OpenCcArea(CommandAreas.Sector); };
		_hud.CcUniverse.PlanRoute += sec =>
		{
			var uu = _session.U;
			int hops = uu.FindRoute(uu.PlayerSector, sec)?.Count ?? -1;
			SetTarget(Navigator.ForSector(uu, sec, uu.PlayerShip), null);
			CloseCommand();   // Gerätetest Phase 27: Rückmeldung sichtbar — zurück in die Flugansicht, wo der Autopilot fliegt
			_hud.Toast($"Autopilot: Route nach {uu.Sectors[sec].Name} ({hops} {(hops == 1 ? "Sprung" : "Sprünge")})", 4f);
		};
		_hud.CcSector.AutopilotRequested += (nav, st) => { SetTarget(nav, st); CloseCommand(); };
		_hud.CcSector.GateTargetRequested += g => { SelectGate(g); CloseCommand(); };   // Runde 16: Tor über die Sektoransicht wie angetippt
		_hud.CcSector.TargetRequested += (nav, st) => { SelectTarget(nav, st); CloseCommand(); };   // Runde 4: nur als Ziel wählen   // Gerätetest Phase 27: Rückmeldung in der Flugansicht
		_hud.CcFactions.CommsRequested += () => OpenCcArea(CommandAreas.Comms);
		_hud.CcFactions.TerritoryRequested += f =>
		{
			var uu = _session.U;
			_hud.CcUniverse.CurrentLayer = UniverseScreen.Layer.Faction;
			_hud.CcUniverse.MarkFaction = f;
			var terr = uu.Sectors.Values.FirstOrDefault(s => s.Owner == f);
			_hud.CcUniverse.SelectedSector = terr?.Id ?? uu.PlayerSector;
			OpenCcArea(CommandAreas.Universe);
		};
		_hud.CcFleet.AutoMiningToggled += on => SetAutoMining(on);
		_hud.CcFleet.SwitchRequested += SwitchRemote;
		_hud.CcFleet.Given += (id, text) => { if (id == _session.U.PlayerShip && !_session.U.PlayerOnFoot) SetSpectate(true, text); };   // Runde 45: Befehl ans Schiff, in dem die Person sitzt
		_hud.CcAssets.SwitchRequested += SwitchRemote;
		_hud.CcAssets.StationVisitRequested += VisitStation;   // Runde 45: in die eigene Station wechseln
		_hud.CcAssets.CommandsRequested += id => { _hud.CcFleet.Select(id); OpenCcArea(CommandAreas.Fleet); };
		// Kleines Schiffsmenü (Nutzerwunsch): aus Hangar, Flotte und Besitz
		_hud.CcAssets.MenuRequested += OpenShipMenu;
		_hud.CcFleet.MenuRequested += OpenShipMenu;
		_hud.DockHangar.MenuRequested += OpenShipMenu;
		_hud.DockHangar.TransferRequested += id => { _hud.ShipMenu.Current = SpaceAdventure.Ui.Screens.ShipMenuScreen.Tab.Cargo; OpenShipMenu(id); };   // Lücken IP2: Umladen
		// UI-Umbau: Inventar — Ware antippen = Autopilot zum besten Abnehmer
		_hud.ShipMenu.BuyerRequested += sid =>
		{
			var uu = _session.U;
			if (!uu.Stations.ContainsKey(sid)) return;
			CloseShipMenu();
			ShowBase();
			SelectTarget(Navigator.ForStation(uu, sid, uu.PlayerShip), sid);
			if (_docked == null) { _hud.Flight.SetAutopilot(true); ToggleAutopilot(); }
		};
		_hud.ShipMenu.Closed += CloseShipMenu;
		_hud.ShipMenu.CommandsRequested += id => { _shipMenuReturn = null; _hud.CcFleet.Select(id); OpenCcArea(CommandAreas.Fleet); };
		_hud.ShipMenu.SwitchRequested += id => { _shipMenuReturn = null; ShowBase(); SwitchRemote(id); };
		_hud.ShipMenu.OtherShipRequested += id => { _hud.ShipMenu.Ship = id; _hud.ShipMenu.Open(); };
		_hud.CcDebug.AreaSelected += OpenCcArea;
		_hud.CcDebug.BackToFlight += CloseCommand;
		_hud.CcSquadrons.AreaSelected += OpenCcArea;   // Verbandsrunde: Mehrfachauswahl und Verbände
		_hud.CcSquadrons.BackToFlight += CloseCommand;
		_hud.CcSquadrons.Given += (id, text) => { if (id == _session.U.PlayerShip && !_session.U.PlayerOnFoot) SetSpectate(true, text); };
		_hud.CcFleet.SquadronsRequested += sel => { _hud.CcSquadrons.Preselect(sel); OpenCcArea(CommandAreas.Squadrons); };
		_hud.CcStats.AreaSelected += OpenCcArea;   // Lücken IP2: Statistik
		_hud.CcStats.BackToFlight += CloseCommand;
		_hud.CcPilots.AreaSelected += OpenCcArea;   // Piloten: Rangliste
		_hud.CcPilots.BackToFlight += CloseCommand;
		_hud.CcMoney.AreaSelected += OpenCcArea;   // Geldverlauf
		_hud.CcMoney.BackToFlight += CloseCommand;
		_hud.CcHelp.AreaSelected += OpenCcArea;   // Hilfe und Tutorial: Kodex
		_hud.CcHelp.BackToFlight += CloseCommand;
		_hud.CcUniverse.TaxiRequested += to =>
		{
			if (_docked is not { } sid || !_session.U.Stations.TryGetValue(sid, out var st)) return;
			_hud.DockCtx.U = _session.U; _hud.DockCtx.Station = st; _hud.DockCtx.Ship = PlayerData; _hud.DockCtx.Services = _session.Services; _hud.DockCtx.Prices = _session.Prices;
			_hud.DockTaxi.Book($"{SpaceSim.Core.Services.TaxiService.Ride}:{to.Value}");
		};
		_hud.CcSystem.SystemAction += a => OnMenu(a);
		_player.Hit += OnPlayerHit;
		_view.MaterialPulse += (from, to, crates) => _siteFx.Add(from, to, 1.8f, crates);   // Polier: Kisten je fehlender Ware der Stückliste
		_view.WeldSpark += pos => _fx.Burst(pos, new Color(1f, 0.85f, 0.45f), 5, 4f, 0.35f);   // Baustellen-Paket: Funken beim Montieren
		_view.AsteroidSplitBurst += (pos, r) =>
		{
			// Spalter: Bersten — Funkengarbe wie beim Zerbrechen plus Staubwolke (grau, langsam, länger) und Ton (Riss + Zap zu Beginn)
			_fx.Burst(pos, new Color(1f, 0.85f, 0.5f), 26, 14f, 0.7f);
			_fx.Burst(pos, new Color(0.55f, 0.52f, 0.5f), 34, 5f, 1.8f);
			_sfx.Play(SfxId.Explosion);
			SplitBurstCount++;
		};
		_view.AsteroidGone += (pos, r) => { _fx.Burst(pos, new Color(1f, 0.7f, 0.3f), 22, 10f); _sfx.Play(SfxId.Crack); };
		_chunks.Shot += OnShot;
		_chunks.Contacted += OnContact;   // Phase 29: Kontaktabbau

		var args = OS.GetCmdlineUserArgs();
		bool selftest = args.Contains("--selftest");
		// Ausbau Punkt 16: Prüfläufe (Selbsttest, Bildschirmfotos, ui-check) beginnen neue Spiele mit vollem Wissen, damit ältere Stufen unverändert laufen;
		// die Erkundungs-Stufe schaltet es mit TestIntelOn für sich ein
		TestKnowAll = args.Any(a => a is "--selftest" or "--ui-shots" or "--ui-check" or "--phone-shots" or "--model-shots" or "--gfx-shots" or "--variant-shots");
		_camDebug = args.Contains("--camdebug");   // Runde 16: Diagnosezeile der Gefechtskamera
		int shotIdx = Array.IndexOf(args, "--ui-shots");
		string? shotDir = shotIdx >= 0 && shotIdx + 1 < args.Length ? args[shotIdx + 1] : null;
		if (selftest || shotDir != null)
		{
			_allSystems = true;   // Phase 14: Selbsttest/Bildschirmfotos mit Treibstoff und Forschung (Standardwelt: beide aus); der Selbsttest prüft die Standardwelt am Ende
			SaveService.UseFile(selftest ? "selftest.json" : "ui-shots.json");
			SaveService.ClearDir();   // immer frisch beginnen (eigenes Verzeichnis user://test-saves/…)
		}
		// Mehrere Spielstände: ui-check und Handyfotos nutzen eigene Verzeichnisse schon vor dem Start der Sitzung (vorher lud ihr Start den echten Stand)
		if (args.Contains("--ui-check")) { SaveService.UseFile("ui-check.json"); SaveService.ClearDir(); }
		if (args.Contains("--variant-shots")) { SaveService.UseFile("variant-shots.json"); SaveService.ClearDir(); }
		if (args.Contains("--phone-shots")) { SaveService.UseFile("phone-shots.json"); SaveService.ClearDir(); }
		if (args.Contains("--gfx-shots")) { SaveService.UseFile("gfx-shots.json"); SaveService.ClearDir(); }   // Grafik-Varianten: Vergleichsfotos
		// Oberflächen-Texturen: --no-surface-detail = Modelle ohne die gemeinsamen Texturen (Vergleichsbilder)
		if (args.Contains("--no-surface-detail")) World.SurfaceDetail.Enabled = false;
		if (args.Contains("--model-shots")) { SaveService.UseFile("model-shots.json"); UiScale.PinnedFactor = 1f; }   // eigener Spielstand, nie der echte
		// Runde 45 (Nutzerwunsch: Start im Hauptmenü, kein Spiel im Hintergrund): normaler Start zeigt zuerst das Hauptmenü (System-Bereich)
		// ohne laufende Welt — Prüfläufe (Selbsttest, Fotos, ui-check) starten wie bisher direkt
		_startMenu = !TestKnowAll;
		StartSession(menu: _startMenu);
		if (_startMenu) EnterStartMenu();
		if (selftest) { Ui.Screens.CommandMenu.TestOpenGroups = true; Ui.Screens.FleetScreen.TestAllCommands = true; AddChild(new SelfTest(this)); }
		int modelIdx = Array.IndexOf(args, "--model-shots");
		if (modelIdx >= 0 && modelIdx + 1 < args.Length) AddChild(new ModelShots(args[modelIdx + 1], args.Contains("--model-shots-all"),
			args.FirstOrDefault(a => a.StartsWith("--model-shots-ships="))?["--model-shots-ships=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries),
			args.FirstOrDefault(a => a.StartsWith("--model-shots-stations="))?["--model-shots-stations=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries),
			ModelShotExtras(args)));
		// Runde 16: Handyformat-Fotos aus dem echten Spielablauf (PhoneShots)
		// Runde 31 (UI-ANPASSUNG.md Etappe 0): Prüfwerkzeug aller Bildschirme in sechs Fenstergrößen und drei UI-Faktoren
		int checkIdx = Array.IndexOf(args, "--ui-check");
		if (checkIdx >= 0 && checkIdx + 1 < args.Length)
		{
			string dir = args[checkIdx + 1];
			if (!System.IO.Path.IsPathRooted(dir)) dir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), dir);
			string? Opt(string k) => args.FirstOrDefault(a => a.StartsWith(k + "="))?[(k.Length + 1)..];
			var check = new UiCheck(this, dir) { FlightOnly = Array.IndexOf(args, "--ui-check-flight") >= 0, NoFlight = Array.IndexOf(args, "--ui-check-noflight") >= 0 };   // Runde 33/35b
			check.Select(Opt("--ui-check-sizes"), Opt("--ui-check-factors"));   // Runde 35b: Auswahl für schnelle Durchläufe
			// Himmelskugeln (ui-check-Befund „Hinweis verdeckt „Waferfabrik Beta · 10 m“ (gezeichnet)“, nur in einem Lauf): die Prüfung lief nach Main/Hud im selben
			// Bild — sie las die Lage des Hinweises dieses Bildes, die selbst gezeichneten Randnamen aber vom vorigen (ein Bild Versatz, sobald der Hinweis
			// seine Lage wechselt). Jetzt misst sie zuerst im Bild: alles, was sie liest, ist der Stand, der zuletzt gezeichnet wurde.
			check.ProcessPriority = -1000;
			AddChild(check);
		}
		int phoneIdx = Array.IndexOf(args, "--phone-shots");
		int varShotIdx = Array.IndexOf(args, "--variant-shots");   // UI-Vorschläge: gleiche Szenen je Variante im Handyformat
		if (varShotIdx >= 0 && varShotIdx + 1 < args.Length) AddChild(new VariantShots(this, args[varShotIdx + 1]));
		if (phoneIdx >= 0 && phoneIdx + 1 < args.Length) { AddChild(new PhoneShots(this, args[phoneIdx + 1]) { Mining = Array.IndexOf(args, "--phone-mining") >= 0, Hitbox = Array.IndexOf(args, "--phone-hitbox") >= 0 || Array.IndexOf(args, "--phone-hitbox-old") >= 0, HitboxOld = Array.IndexOf(args, "--phone-hitbox-old") >= 0 }); }
		int gfxIdx = Array.IndexOf(args, "--gfx-shots");
		if (gfxIdx >= 0 && gfxIdx + 1 < args.Length) AddChild(new GfxShots(this, args[gfxIdx + 1]) { Mining = Array.IndexOf(args, "--gfx-shots-mining") >= 0 });
		if (shotDir != null)
		{
			if (!System.IO.Path.IsPathRooted(shotDir)) shotDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), shotDir);
			AddChild(new UiShots(this, shotDir));
		}
	}

	// ───────── Spielstand ─────────

	void StartSession(bool menu = false)
	{
		SpaceSim.Core.Model.Universe? u = null; string? error = null; DateTimeOffset savedAt = default;
		if (!menu && SaveService.TryLoadNewest(out u, out savedAt, out error) && u != null)
		{
			_session = new GameSession();
			_session.Use(u);
			// Phase 28 (Prüfpunkt f): das Nachholen läuft über mehrere Bilder mit Fortschrittsanzeige (vorher synchron in _Ready → langer Splash am Gerät)
			_catchUp = OfflineCatchUp.Begin(u, DateTimeOffset.UtcNow - savedAt);
			if (_catchUp.Total <= 0) { _catchUp.Finish(); _catchUp = null; AttachSession(); }
			else _hud.ShowLoading("Spielzeit wird nachgeholt …", 0f);
		}
		else
		{
			if (SaveService.Exists && !menu) GD.PushWarning("Spielstand nicht ladbar, starte neu: " + error);
			SaveService.BeginNewGame("", "");   // Mehrere Spielstände: eigener Autosave-Stand
			_session = GameSession.New(_allSystems ? def => { def.Rules ??= new EconomyRules(); def.Rules.FuelActive = true; def.Rules.ResearchActive = true; RevertRangesForChecks(def); } : null);
			AttachSession();
			if (!menu && SaveService.Exists) _hud.Toast("Spielstand beschädigt – neues Spiel gestartet", 4f);
		}
	}

	/// <summary>Runde 45: Start im Hauptmenü — System-Bereich als Menü ohne laufende Welt (nur Neues Spiel, Laden, Einstellungen); Main
	/// ruht die Simulation und das Autospeichern, bis ein Spiel gewählt ist (kein Spiel im Hintergrund).</summary>
	bool _startMenu;

	void EnterStartMenu()
	{
		// UI-Umbau: eigener Startbildschirm statt des System-Bereichs der Kommandozentrale
		_startMenu = true;
		_hud.Screens.Hide();
		_hud.Map.Visible = false;
		_hud.Command.Close();
		_hud.Flight.Visible = false;
		_hud.HideAlert();
		_hud.Saves.Close();
		_hud.Universe.Close();
		_hud.Start.Open();
	}

	/// <summary>UI-Umbau: Pause-Menü „Zum Hauptmenü“ — speichert, hält die Welt an und zeigt den Startbildschirm (dort Neues Spiel/Fortsetzen).</summary>
	void GoToStartMenu()
	{
		SaveNow(manual: false);
		_fast = false;
		EnterStartMenu();
	}

	void OnStartAction(string a)
	{
		_sfx.Play(SfxId.Click);
		switch (a)
		{
			case "continue": OnMenu("load"); break;
			case "loadlist": _hud.Saves.Open(Ui.Screens.SavesScreen.Mode.Load); break;   // Mehrere Spielstände
			case "universe": _hud.Universe.Open(_hud.Start.RandomOptions, _hud.Start.Package); break;   // Ausbau Punkt 18: Universum einstellen
			case "quit": GetTree().Quit(); break;
			default: if (a.StartsWith("new:", StringComparison.Ordinal) || a.StartsWith("newrand:", StringComparison.Ordinal) || a.StartsWith("newcode:", StringComparison.Ordinal)) OnMenu(a); break;
		}
	}

	float _startOrbit;
	/// <summary>UI-Umbau: Kamera kreist langsam um das (ruhende) Schiff hinter dem Startbildschirm.</summary>
	void StartMenuCamera(float delta)
	{
		_startOrbit += delta * 0.06f;
		float d = 90f, pitch = 0.42f;
		var off = new Vector3(MathF.Sin(_startOrbit) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(_startOrbit) * MathF.Cos(pitch)) * d;
		_cam.Position = _player.Position + off;
		_cam.LookAt(_player.Position);
		foreach (var l in _view.Labels()) l.Visible = false;   // keine Stationsnamen über dem Startbildschirm
	}

	/// <summary>Runde 45: Hauptmenü verlassen — ein Spiel beginnt (Neues Spiel/Laden).</summary>
	void LeaveStartMenu()
	{
		if (!_startMenu) return;
		_startMenu = false;
		_hud.CcSystem.StartMenu = false;
		_hud.Start.Close();
	}

	/// <summary>Hängt Ansicht und Ereignisse an das aktuelle Universum und setzt das Spielerschiff.</summary>
	/// <summary>Runde 17 (Speicher am Gerät wächst mit „Neues Spiel“): schwache Verweise auf alle angehängten Universen — der Selbsttest zählt die lebenden.</summary>
	internal static readonly List<WeakReference> AttachedUniverses = new();
	internal static readonly List<string> AttachedLabels = new();
	static int _attachCount;
	/// <summary>Sprachwechsel (Einstellungen): offene Bildschirme neu aufbauen, selbst gezeichnete Texte neu zeichnen; Labels übersetzt Godots Übersetzer selbst.</summary>
	public override void _ExitTree() => Game.LanguageSettings.DumpRecord();

	void OnLanguageChanged()
	{
		if (_hud is null) return;
		_hud.Start.Invalidate();
		_hud.Command.SetAudioState();
		foreach (var s in _hud.Screens.All)
		{
			if (s.Node is Ui.Screens.CommandScreen cc) cc.Relocalize();
			else if (s.Node is Ui.Screens.DockAreaScreen da) da.Relocalize();
		}
		Game.LanguageSettings.RedrawAll(this);
	}

	void AttachSession()
	{
		var u = _session.U;
		if (_placeType is not null) EndPlacement(null);   // eigene Stationen: kein Geist aus der alten Sitzung
		if (_hailTarget is not null) CloseHail();   // Funk: kein Gespräch aus der alten Sitzung
		_upkeepWarned = false; TestUpkeepWarning = "";   // Welle C: Vorwarnung je Sitzung neu
		AttachedUniverses.Add(new WeakReference(u));
		World.ShipModels.ApplyRules(u.Rules); World.Silhouette.ClearShipCache();   // Maßstab: Schiffsgrößen aus der Kernregel (gleich der Werkzeugreichweite)
		Ui.MapOverlay.BanditFactions.Clear();   // Nachtrag 17b: Banditenfraktionen rot auf den Karten
		foreach (var bf in u.Factions.Keys) if (SpaceSim.Core.Simulation.Bandits.IsEstablished(u, bf)) Ui.MapOverlay.BanditFactions.Add(bf.Value);
		AttachedLabels.Add($"#{++_attachCount} {u.Ships[u.PlayerShip].ModelKey}");
		// Runde 17 (Speicher wächst mit „Neues Spiel“): keine Ansicht hält das alte Universum fest
		_hud.CcCtx.U = u; _hud.CcCtx.Player = u.Ships[u.PlayerShip]; _hud.CcCtx.Comms = _session.Comms;   // Runde 40: Comms-Registry der Sitzung
		_hud.DockCtx.U = u; _hud.DockCtx.Ship = u.Ships[u.PlayerShip]; _hud.DockCtx.Station = null!;
		_hud.Map.Forget();
		foreach (var sc in _hud.Screens.All)
		{
			if (sc is Ui.Screens.CommandScreen cs) cs.DropContent();
			else if (sc is Ui.Screens.DockAreaScreen ds) ds.DropContent();
		}
		u.Events.Raised += OnSimEvent;
		ResetRoute();   // Mehrpunkt-Route: kein Routenflug aus der alten Sitzung
		_target = null; _targetStation = null; _targetGate = null; _docked = null; _autopilot = false;   // Runde 16: auch das Tor (Taste „Tor angreifen“ blieb nach „Neues Spiel“)
		_hud.Flight.SetAutopilot(false);
		_hud.Flight.SetSlider(0f);
		_hud.Screens.Hide();
		_hud.HideAlert();   // zweiter Gerätetest Phase 28: keine Meldung der alten Sitzung (Verlustmeldung blieb nach „Neues Spiel“ stehen)
		_fast = false;      // Runde 4: neue Sitzung beginnt mit Zeit ×1 (der Zeitraffer blieb über „Neues Spiel“ erhalten)
		_aimAssist = false; _aimOffFor = null; _fight.AutoFire = false; _lastDepleted = "";
		_gasOn = false;   // Gasernte: Sammler aus in der neuen Sitzung
		foreach (var sc in _hud.Screens.All.OfType<ISessionScreen>()) sc.ResetSession();
		ResetHelpSession();   // Hilfe und Tutorial   // Gerätetest Phase 27: kein Zustand der alten Sitzung
		SetAutoMining(false, announce: false);
		_chunks.Clear(); _mineTarget = null; _mining.ClearPlayer(); _mining.ResetNpc(); _combat.Reset(); _fight.Reset(); _anchors.Clear();
		_transition = false; _playerTween?.Kill(); _player.Visible = true; _player.Scale = Vector3.One; _player.GiveGrace(2f);
		_hud.Flight.Visible = true;   // Dock-Bildschirme wurden über Screens.Hide() geschlossen
		_view.Rebuild(u);
		var p = PlayerData;
		_player.Position = new Vector3(p.Position.X, 0, p.Position.Y);
		_player.Velocity = Vector3.Zero; _player.Locked = false;
		_camOffset = _orbit.Offset();   // gewählte Ansicht bleibt erhalten (nicht im Spielstand gespeichert)
		SnapCam();
		_reenter = false;
		_player.Heading = 0f;   // zweiter Gerätetest Phase 28: neue Sitzung = Nase nach Norden (vorher blieb die Richtung der alten Sitzung stehen)
		// Runde 19 („Ankertest“): startet ein Kontaktschürfer am Fels, zeigt der Bug zum Fels (er verankert ohne Eingabe)
		if (p.Stats.UsesContact && _chunks.Nearest(u.Sectors[u.PlayerSector], p.Position, SpaceSim.Core.Mining.ContactMining.ContactRange + SpaceSim.Core.Mining.ContactMining.BowOffset + 1f) is { } startRock)
			_player.Heading = AimAssist.Bearing(p.Position, startRock.Position);
		if (u.PlayerOnFoot || u.Stations.ContainsKey(p.DockedAt)) EnterActiveShip();   // Phase 12: gespeichert angedockt bzw. zu Fuß in einer Station (oder in ein angedocktes Schiff gewechselt) → Andock-Menü
		else AnnouncePending();
	}

	/// <summary>
	/// Zweiter Gerätetest Phase 28: ein schon angekündigter Überfall beim Sitzungsbeginn (Gefechtstest) — die Nase zeigt auf den Kaperer und die Warnung
	/// steht die volle Frist (vorher entstand die Ankündigung vor dem Anschluss der Ansicht und wurde nie gezeigt; die Nase zeigte in die alte Richtung).
	/// </summary>
	void AnnouncePending()
	{
		var u = _session.U;
		var warn = u.PendingEncounters.Where(e => e.Target == u.PlayerShip && e.Kind == EncounterKind.Raid).OrderBy(e => e.DueTick).FirstOrDefault();
		if (warn is null || !u.Ships.TryGetValue(warn.Source, out var raider) || raider.Sector != u.PlayerSector) return;
		var d = new Vector2(raider.Position.X - _player.Position.X, raider.Position.Y - _player.Position.Z);
		if (d.LengthSquared() > 0.01f) _player.Heading = Mathf.Atan2(-d.X, -d.Y);
		_pendingTargeted = (raider.Id, warn.DueTick);
		TakeShipTarget(raider.Id);   // Runde 15: Ziel schon in der Warnphase (Gefechtskamera, Randpfeil); Runde 21: gemeinsamer Weg
		float secs = Mathf.Max(1f, (warn.DueTick - u.Tick) / (float)SimClock.TicksPerSecond);
		if (u.Rules.SimpleCombat)
		{
			// Stufe A: Funkmeldung ohne Countdown; Ergeben/Zahlen über den Funk (Scan-Liste „Funk“)
			_hud.Alert($"Funk: {u.ActorName(raider.Owner)} nimmt Kurs auf dich. Andocken, kämpfen oder per Funk verhandeln.", secs + 1f);
			LastSecurityMessage = _hud.TestAlert;
			return;
		}
		_hud.Alert($"Piraten! {u.ActorName(raider.Owner)} nimmt Kurs auf dich — Angriff in {secs:0} s. Andocken oder kämpfen („Nächster Gegner“, „Dauerfeuer“).", secs + 1f);
		LastSecurityMessage = _hud.TestAlert;
		StartCountdown(warn.DueTick);
	}

	// Runde 21 (Handy-Test c01_w1..w3: „Angriff in 15 s“ blieb stehen): die Vorwarnung zählt herunter (Restzeit aus PendingEncounter.DueTick)
	string? _warnText, _warnShown; long _warnDue;
	(ShipId, long) _pendingTargeted;   // Runde 22
	/// <summary>Stufe A: entfernt „(15 s)“ und „in 15 s“ aus einer Warnmeldung (kein Countdown im HUD).</summary>
	internal static string StripCountdown(string m) =>
		System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(m, @"\s*\(\d+ s\)", ""), @"\s+in \d+ s\b", "");
	float WarnSeconds(long due) => SpaceSim.Core.Combat.WarningCountdown.SecondsLeft(due, _session.U.Tick) + 1f;
	void StartCountdown(long due) { _warnText = _hud.TestAlert.Length > 0 ? _hud.TestAlert : null; _warnShown = _warnText; _warnDue = due; }
	void TickCountdown()
	{
		if (_warnText is null || _warnShown is null) return;
		var u = _session.U;
		if (SpaceSim.Core.Combat.WarningCountdown.Pending(u, u.PlayerShip, _warnDue) is null)
		{
			// Runde 41 (A2): Ursache abgelaufen (angedockt, Sektor verlassen, Waffenstillstand/Frieden) — die Warnmeldung verschwindet sofort
			if (_hud.TestAlert == _warnShown) _hud.HideAlert();
			_warnText = null; return;
		}
		string text = SpaceSim.Core.Combat.WarningCountdown.Apply(_warnText, SpaceSim.Core.Combat.WarningCountdown.SecondsLeft(_warnDue, u.Tick));
		if (text == _warnShown) return;
		if (_hud.ReplaceAlertText(_warnShown, text)) _warnShown = text; else _warnText = null;   // Meldung ersetzt oder geschlossen → nicht weiter zählen
	}

	/// <summary>Gerätetest Phase 27: Hindernisse des Sektors plus die Tore (beim Abdocken nicht geradewegs in ein Tor fliegen).</summary>
	List<Obstacle> ObstaclesWithGates(SectorId sector)
	{
		var list = new List<Obstacle>(_view.Obstacles);
		foreach (var g in _session.U.Gates.Values) if (g.Sector == sector) list.Add(new Obstacle(g.Position, GateRadius + 4f));
		return list;
	}

	float _labelCheck;
	/// <summary>
	/// Gerätetest Phase 27: 3D-Beschriftungen, die hinter einem HUD-Element liegen (Drehknöpfe, Regler, Statusleiste), werden fast durchsichtig — sie liefen
	/// sonst unter den Tasten durch und waren unlesbar. Fünfmal je Sekunde geprüft.
	/// </summary>
	/// <summary>Selbsttest (Runde 12): sichtbare 3D-Schilder überlappen sich auf dem Bildschirm nicht.</summary>
	internal bool TestLabelsOverlap()
	{
		var boxes = new List<Rect2>();
		foreach (var l in _view.Labels().Where(x => x.IsInsideTree() && x.Visible && !_cam.IsPositionBehind(x.GlobalPosition)))
		{
			var box = LabelBox(l, _cam.UnprojectPosition(l.GlobalPosition));
			if (boxes.Any(b => b.Intersects(box))) return true;
			boxes.Add(box);
		}
		return false;
	}

	/// <summary>
	/// Runde 16 (Handy-Test: Zustandsschild eines Tors lag halb unter der Statusleiste): Bildschirmfläche eines 3D-Schilds — mehrzeilige Schilder
	/// (Tor: Name + „AUSSER BETRIEB · …“) zählen mit allen Zeilen und der längsten Zeile, nicht als eine 22 px hohe Zeile.
	/// </summary>
	static Rect2 LabelBox(Label3D l, Vector2 sp)
	{
		var lines = l.Text.Split('\n');
		float half = Mathf.Max(20f, lines.Max(x => x.Length) * 4.5f);
		float h = 22f * lines.Length;
		return new Rect2(sp - new Vector2(half, h / 2f), new Vector2(half * 2f, h));
	}

	void HideCoveredLabels(float delta)
	{
		_labelCheck -= delta;
		if (_labelCheck > 0f) return;
		_labelCheck = 0.2f;
		var rects = _hud.Flight.OccupiedRects();
		var shown = new List<Rect2>();
		// Runde 12 (Handy-Test: „[LTR] Elektronikfab…“ über „Wasserwerk Borealis“): nähere Schilder zuerst; ein Schild, das ein näheres überdeckt, wird ausgeblendet
		foreach (var l in _view.Labels().Where(x => x.IsInsideTree()).OrderBy(x => x.GlobalPosition.DistanceSquaredTo(_cam.GlobalPosition)))
		{
			var p = l.GlobalPosition;
			// Runde 4: ganze Beschriftung prüfen (vorher nur ihr Mittelpunkt — „Wrack“ lag halb unter dem rechten HUD)
			var sp = _cam.UnprojectPosition(p);
			var box = LabelBox(l, sp);
			bool behind = _cam.IsPositionBehind(p);
			bool covered = !behind && (rects.Any(r => r.Intersects(box)) || shown.Any(r => r.Intersects(box)));
			// Phase 29 (Handy-Test der Stationsmodelle): unter HUD-Flächen ganz ausblenden (vorher nur abgedunkelt — hohe Modelle schoben Schilder unter Sektor-Chip und Zielkarte)
			l.Visible = !covered;
			if (!covered && !behind) shown.Add(box);
		}
	}

	float _musicClock;
	float _sparkClock;
	double _lastWingToast = -99;
	/// <summary>Phase 31: beschädigte Tore (≤ 50 % Hülle) im Sektor sprühen alle 0,6 s Funken an zufälliger Stelle des Rings (nur Darstellung).</summary>
	void GateSparks(float delta)
	{
		_sparkClock += delta;
		if (_sparkClock < 0.6f) return;
		_sparkClock = 0f;
		var u = _session.U;
		if (!u.Rules.GateCombat) return;
		foreach (var gid in u.Sectors[u.PlayerSector].Gates)
			if (u.Gates.TryGetValue(gid, out var g) && SpaceSim.Core.Combat.GateInfo.State(u, g) == "beschädigt")
			{
				float a = GD.Randf() * Mathf.Tau;
				var at = new Vector3(g.Position.X + Mathf.Cos(a) * 9f, 4f + GD.Randf() * 6f, g.Position.Y + Mathf.Sin(a) * 9f);
				_fx.Burst(at, new Color(1f, 0.75f, 0.3f), 6, 6f, 0.35f);
			}
	}
	readonly Dictionary<string, (double Sum, int N)> _profile = new();
	/// <summary>Runde 13 (FPS): Rechenzeit je Ansichtsteil (Mittel in ms je Bild, Selbsttest-Ausgabe).</summary>
	void Profile(string part, long ticks)
	{
		_profile.TryGetValue(part, out var p);
		_profile[part] = (p.Sum + ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency, p.N + 1);
	}
	internal string TestProfile() => string.Join(", ", _profile.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key} {kv.Value.Sum / Mathf.Max(1, kv.Value.N):0.000} ms"));
	internal void TestResetProfile() => _profile.Clear();
	Vector3 _camFocus;
	internal string TestFrameDebug => $"Kamera {_cam.Position} Fokus {_player.Position + _camFocus} Orbit {_orbit.Distance:0} Pitch {_orbit.PitchDeg:0} Yaw {_orbit.YawDeg:0}";
	/// <summary>Kamera/Hitbox-Runde: weicher Faktor des Herauszoomens nahe großer Stationen (Zeitkonstante 1 ÷ <see cref="StationZoomRate"/> s).</summary>
	float _stationZoomNow = 1f;
	const float StationZoomRate = 0.7f;
	internal float TestStationZoom => _stationZoomNow;
	/// <summary>Selbsttest: Kamera sofort auf ihren Ruhestand (Abstand nach Schiffsgröße, Stationszoom, Anker-Zoom) setzen — danach darf sie sich nicht mehr bewegen.</summary>
	internal void TestSettleCam()
	{
		_stationZoomNow = StationZoomWanted();
		float k = ShipSizeZoom() * _stationZoomNow * _anchorZoomNow;
		var o = _orbit.Offset();
		_camOffset = new CamVec3(o.X * k, o.Y * k, o.Z * k);
	}

	/// <summary>
	/// Runde 14 (Handy-Test 2340×1080): freies Bildfeld der Gefechtskamera aus den tatsächlichen HUD-Flächen der aktuellen Auflösung — oben Sektor-Chip/Lagezeile,
	/// rechts Zielkarte und Kampftasten, links Statusleiste/Drehtasten, unten Regler, Rücktaste und die Meldung. Normalkoordinaten (x −1 … 1, y −1 unten … 1 oben).
	/// </summary>
	internal SpaceSim.Core.Flight.CombatFraming.FreeRect FramingField()
	{
		var b = FreeFieldPixels();
		var size = GetViewport().GetVisibleRect().Size;
		float w = size.X, h = size.Y;
		return new(b.Position.X / w * 2f - 1f, b.End.X / w * 2f - 1f, 1f - b.End.Y / h * 2f, 1f - b.Position.Y / h * 2f);
	}

	Rect2 _freeField; ulong _freeFieldAt; Vector2 _freeFieldSize;
	/// <summary>
	/// Runde 16: freies Feld in Bildpunkten — größtes Rechteck um die Bildmitte ohne HUD-Fläche (Core: <see cref="SpaceSim.Core.Flight.FreeField.Largest"/>; vorher schnitt
	/// eine „billigste Seite“-Regel bei der Tastenspalte rechts oben die obere Kante ab und ließ nur ein Band von 35 % Höhe). Höchstens alle 0,2 s neu.
	/// Auch die Randpfeile liegen an seinem Rand.
	/// </summary>
	internal Rect2 FreeFieldPixels()
	{
		var size = GetViewport().GetVisibleRect().Size;
		ulong now = Time.GetTicksMsec();
		if (_freeFieldSize == size && now - _freeFieldAt < 200 && _freeField.Size.X > 0f) return _freeField;
		var rects = _hud.Flight.OccupiedRects();
		if (_hud.AlertRect is { } ar) rects.Add(ar);
		var boxes = rects.Select(r => new SpaceSim.Core.Flight.FreeField.Box(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y)).ToList();
		var b = SpaceSim.Core.Flight.FreeField.LargestNear(size.X, size.Y, boxes, size.X / 2f, size.Y / 2f);   // Runde 33b: auch wenn die Bildmitte belegt ist
		_freeField = new Rect2(b.X, b.Y, b.W, b.H); _freeFieldAt = now; _freeFieldSize = size;
		return _freeField;
	}

	/// <summary>
	/// Runde 14 (Handy-Test: XL-Station lag unter den HUD-Tasten): nahe einer großen Station (L/XL) zoomt die Standardansicht etwas heraus — Faktor
	/// 1 + (Radius − 15) ÷ 40 innerhalb von Radius + 50 m, nach außen weich auslaufend; sonst 1.
	/// </summary>
	float NearLargeStationZoom()
	{
		if (_session is null || _docked != null) return 1f;
		var u = _session.U;
		float best = 1f;
		foreach (var id in u.Sectors[u.PlayerSector].Stations)
		{
			// Maßstab (Regel StationRadiusScale > 1): jede größere Station zoomt nach ihrem Radius heraus (M ≈ 1,5 · L ≈ 2 · XL ≈ 2,5) in einem mit der
			// Station wachsenden Umkreis; bei Faktor 1 wie Runde 14 (nur L/XL, fest 50 m)
			bool scaled = u.Rules.StationRadiusScale > 1.01f;
			float minR = scaled ? 30f : Station.BodyRadius + 0.5f;
			if (!u.Stations.TryGetValue(id, out var st) || st.Radius <= minR) continue;
			float d = new Vector2(_player.Position.X - st.Position.X, _player.Position.Z - st.Position.Y).Length() - st.Radius;
			float reach = scaled ? 40f + st.Radius * 0.6f : 50f;
			if (d > reach) continue;
			float k = scaled ? 1f + (st.Radius - 30f) / 60f : 1f + (st.Radius - Station.BodyRadius) / 40f;
			best = Mathf.Max(best, Mathf.Lerp(k, 1f, Mathf.Clamp((d - 0.4f * reach) / (0.6f * reach), 0f, 1f)));
		}
		return best;
	}

	/// <summary>
	/// Fernkampf (AP 2): „Taktikzoom“ — einmalig auf Tipp (keine Automatik, die Kamera bewegt sich im Gefecht weiter nicht von selbst): stellt den Abstand so ein,
	/// dass Schiff und gewähltes Ziel (Schiff, Station, Tor) ins Bild passen (Core <see cref="SpaceSim.Core.Flight.LongRangeView.TacticalDistance"/>). Liefert
	/// den neuen Orbit-Abstand, bei fehlendem Ziel -1 (Meldung).
	/// </summary>
	internal float TacticalZoom()
	{
		if (_session is null || _docked != null) return -1f;
		if (CombatTarget() is not { } t) { _hud.Toast("Taktikzoom: erst ein Ziel wählen"); return -1f; }
		var me = _player.Position;
		float d = new Vector2(t.Pos.X - me.X, t.Pos.Z - me.Z).Length();
		var vs = GetViewport().GetVisibleRect().Size;
		float actual = SpaceSim.Core.Flight.LongRangeView.TacticalDistance(t.Pos.X - me.X, t.Pos.Z - me.Z, _orbit.YawDeg, _orbit.PitchDeg, _cam.Fov, vs.X / Mathf.Max(1f, vs.Y), t.Radius);
		float k = Mathf.Max(0.01f, ShipSizeZoom() * _stationZoomNow * _anchorZoomNow);
		float want = actual / k;
		_orbit.Zoom(want / Mathf.Max(1f, _orbit.Distance));
		_hud.Toast($"Taktikzoom: Ziel {d:0} m");
		return _orbit.Distance;
	}

	/// <summary>
	/// Fernkampf (AP 2, Nutzerwunsch „keine Kamerasperre an nahen/großen Stationen“): der Stationszoom wirkt nur auf den Standardabstand und darüber; wer bewusst
	/// näher ans Schiff zoomt, wird nicht wieder weggedrückt (Core <see cref="SpaceSim.Core.Flight.LongRangeView.StationZoomEffective"/>). Ursache der alten Sperre:
	/// der Faktor (bis 2,5) multiplizierte den Kameraabstand unabhängig vom gewählten Zoom, der Mindestabstand 18 wurde so zu 45 m und mehr.
	/// </summary>
	float StationZoomWanted() => 1f;   // Nutzerregel (AP 2): die Kamera zoomt nie von selbst — auch nicht nahe Stationen; nur Tasten/Pinch ändern den Abstand
	/// <summary>Selbsttest: was der frühere automatische Stationszoom an dieser Stelle verlangt hätte (nur Messung, wirkt nicht).</summary>
	internal float TestWouldZoom => SpaceSim.Core.Flight.LongRangeView.StationZoomEffective(NearLargeStationZoom(), _orbit.Distance);

	string _camReason = "";
	/// <summary>
	/// Runde 16 (dritter Handy-Test der Gefechtskamera): Diagnosezeile — „Kamera: Spielerkamera/angedockt · freies Feld · Abstand · Bild“ (Kamera/Hitbox-Runde: keine Gefechtsrahmung mehr); sichtbar mit dem
	/// Schalter im Hamburger-Menü („Kamera-Diagnose“) oder dem Startargument <c>--camdebug</c>.
	/// </summary>
	internal string CameraDebugLine()
	{
		var vs = GetViewport().GetVisibleRect().Size;
		var f = FramingField();
		return $"Takt {_session.TickRate:0.0} Ticks/s{(_fast ? " (×10)" : "")} · Kamera: {(_camReason.Length > 0 ? _camReason : "–")} · Feld x {f.X0:0.00}..{f.X1:0.00} y {f.Y0:0.00}..{f.Y1:0.00} · Abstand {_camOffset.Length:0} · Ziel {_fight.Target.Value} · Bild {vs.X:0}×{vs.Y:0} · Fenster {GetWindow().Size.X}×{GetWindow().Size.Y} · Faktoren Flug {_hud.Flight.Scale.X:0.00}/Dock {_hud.DockFactor:0.00}/Zentrale {_hud.CcFactor:0.00} · {Ui.Kit.UiScale.InsetsText}";
	}
	bool _camDebug;
	/// <summary>Runde 15: liegt das eigene Schiff im freien Feld (Normalkoordinaten mit kleiner Toleranz)?</summary>
	bool ShipInFreeField(float tol = 0.05f)
	{
		if (_cam.IsPositionBehind(_player.Position)) return false;
		var size = GetViewport().GetVisibleRect().Size;
		var sp = _cam.UnprojectPosition(_player.Position);
		var f = FramingField();
		float nx = sp.X / size.X * 2f - 1f, ny = 1f - sp.Y / size.Y * 2f;
		return nx >= f.X0 - tol && nx <= f.X1 + tol && ny >= f.Y0 - tol && ny <= f.Y1 + tol;
	}
	/// <summary>Rückansicht: Anteil des Vorausblicks (1 = voll), gekürzt solange das Schiff sonst aus dem freien Feld fiele.</summary>
	float _chaseLookK = 1f;
	/// <summary>Selbsttest 221: alte Regel (Rückzug nur am Ist-Blickpunkt) zum Nachstellen des Ruckelns.</summary>
	internal bool TestNoChaseFix;
	/// <summary>Selbsttest: Blickpunkt relativ zum Schiff und Vorausblick-Anteil.</summary>
	internal (Vector3 Focus, float K) TestChaseFocus => (_camFocus, _chaseLookK);

	internal float TestCamDistance => _camOffset.Length;
	/// <summary>Kamera/Hitbox-Runde, Selbsttest: Yaw, Neigung, Abstand (Ist) und Modus der Kamera.</summary>
	internal (float Yaw, float Pitch, float Dist, CameraMode Mode) TestCamState => (_orbit.YawDeg, _orbit.PitchDeg, _camOffset.Length, _orbit.Mode);

	/// <summary>
	/// Runde 15/16: Gefechtsziel für den Zielpfeil am Rand — angegriffene Station/Tor, gewähltes feindliches Schiff im Sektor, sonst der Kaperer eines
	/// angekündigten Überfalls. Kamera/Hitbox-Runde: nur noch Hinweis (Zielpfeil), die Kamera bewegt sich dafür nicht mehr.
	/// </summary>
	(Vector3 Pos, float Radius)? CombatTarget()
	{
		if (_docked != null || _session is null) return null;
		var u = _session.U;
		// Runde 16: Position aus der Ansicht, sonst aus dem Core (ein fernes Schiff hat ggf. noch keinen Marker)
		Vector3? Where(ShipId id) => ShipWorld(id) ?? (SpaceSim.Core.Combat.PlayerCombat.PositionOf(u, id) is { } cp && cp.Sector == u.PlayerSector ? new Vector3(cp.Pos.X, 0f, cp.Pos.Y) : null);
		if (_fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var ast) && ast.Sector == u.PlayerSector) return (new Vector3(ast.Position.X, 0f, ast.Position.Y), ast.Radius);
		if (_fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var agt) && agt.Sector == u.PlayerSector) return (new Vector3(agt.Position.X, 0f, agt.Position.Y), SpaceSim.Core.Combat.GateCombat.BodyRadius);
		if (_fight.Target.Value != 0 && u.Ships.TryGetValue(_fight.Target, out var t) && SpaceSim.Core.Combat.PlayerCombat.IsHostile(u, PlayerData, t.Id) && Where(t.Id) is { } tp) return (tp, 0f);
		foreach (var src in SpaceSim.Core.Combat.PlayerCombat.Announced(u, PlayerData)) if (Where(src) is { } sp) return (sp, 0f);
		return null;
	}

	/// <summary>
	/// Runde 15 (Handy-Test: Fregatte füllte das Bild): Kameraabstand nach Schiffsgröße — S 1, M 1,25, L 1,6, XL 2,1 (Standardansicht, Gefechtsrahmung).
	/// </summary>
	float ShipSizeZoom()
	{
		if (_session is null || !_session.U.Ships.TryGetValue(_session.U.PlayerShip, out var me)) return 1f;
		// Maßstab: aus dem Größenfaktor der Klasse (Regel ShipSizeScales) — Faktor^0,6 (Vorgabe ergibt wie bisher ≈ M 1,25 · L 1,6 · XL 2,1)
		var size = SpaceSim.Core.Simulation.Docking.SizeOf(_session.U, me) ?? SlotSize.S;
		return Mathf.Pow(SpaceSim.Core.Model.ShipSizes.Scale(_session.U.Rules, size), 0.6f);
	}

	/// <summary>Setzt die Kamera hart auf Schiff + aktuellen Orbit-Offset und richtet sie auf das Schiff aus (Neustart, Sprung, Teleport).</summary>
	void SnapCam()
	{
		if (_orbit.Mode == CameraMode.Chase) { _orbit.SnapHeading(_player.Heading); _camOffset = _orbit.Offset(); }   // Runde 44: Rückansicht ohne Schwenk
		var o = _camOffset;
		_camFocus = Vector3.Zero;
		if (_session is not null) _stationZoomNow = StationZoomWanted();   // Kamera/Hitbox-Runde: harter Schnitt — der Stationszoom gleitet nicht vom alten Ort nach
		if (PlayerData.AnchorRock == 0) _anchorZoomNow = 1f;   // Runde 43b: harter Schnitt (Teleport, Sitzung) ohne Nachgleiten des Anker-Zooms
		_cam.Position = _player.Position + new Vector3(o.X, o.Y, o.Z);
		_cam.LookAt(_player.Position);
	}

	/// <summary>„Kamera ↺“: Yaw/Pitch/Abstand auf die Standardansicht zurücksetzen (weicher Übergang über Follow).</summary>
	void ResetCamera()
	{
		_orbit.Reset();
		if (_orbit.Mode == CameraMode.Chase) _orbit.ResetChase();   // Runde 44: Rückansicht auf Höhe 45 / Abstand 35
		PersistCamera();
		_sfx.Play(SfxId.Click);
		_hud.Toast("Kamera zurückgesetzt");
	}

	void OnMenu(string action)
	{
		_sfx.Play(SfxId.Click);
		switch (action)
		{
			case "music_mute": SpaceAdventure.Audio.AudioSettings.ToggleMusicMute(); _hud.Command.SetAudioState(); _hud.Toast(SpaceAdventure.Audio.AudioSettings.MusicText); return;   // Runde 12; Runde 38a: Menü bleibt offen (wie „UI-Größe")
			case "money_cheat": _session.U.PlayerWallet.Credits = 100_000_000f; _hud.Toast("Spielerguthaben auf 100.000.000 Cr gesetzt (Debug)", 3f); return;   // Runde 45: Nutzerwunsch, unter Einstellungen im System-Bereich
			case "effects_mute": SpaceAdventure.Audio.AudioSettings.ToggleEffectsMute(); _hud.Command.SetAudioState(); _hud.Toast(SpaceAdventure.Audio.AudioSettings.EffectsText); return;   // Runde 38a: schloss das Menü
			case "ui_size": Ui.Kit.UiScale.Cycle(); _hud.UpdateLayerScales(); _hud.Command.SetAudioState(); _hud.Toast(Ui.Kit.UiScale.ShortText(), 4f); return;   // Runde 31/32: echte Tastengröße; Menü bleibt offen
			case "save": SaveNow(manual: true); break;
			case "mainmenu": GoToStartMenu(); return;   // UI-Umbau
			case "load":
				if (SaveService.TryLoadNewest(out var u, out _, out var error) && u != null) { LeaveStartMenu(); _session.Use(u); AttachSession(); _hud.Toast("Spielstand geladen"); }
				else _hud.Toast("Laden fehlgeschlagen: " + error, 4f);
				break;
			case var ls when ls.StartsWith("loadslot:", StringComparison.Ordinal):   // Mehrere Spielstände: Stand aus der Liste
			{
				string id = ls["loadslot:".Length..];
				if (SaveService.TryLoad(id, out var lu, out _, out var lerr) && lu != null)
				{
					_hud.Saves.Close();
					LeaveStartMenu(); _session.Use(lu); AttachSession();
					_hud.Toast("Spielstand geladen: " + (SaveService.List().Find(m => m.Id == id)?.Name ?? id));
				}
				else { _hud.Saves.ShowMessage("Laden fehlgeschlagen: " + lerr, false); return; }
				break;
			}
			case "new": SaveService.BeginNewGame("", ""); LeaveStartMenu(); _session.Use(NewDefaultWorld(null)); _orbit.Reset(); AttachSession(); _hud.Toast("Neues Spiel"); break;   // Runde 19: neue Sitzung = Standardkamera
			case var rc when rc.StartsWith("newcode:", StringComparison.Ordinal):   // Ausbau Punkt 18 (Oberfläche): Zufallsuniversum aus Weltcode "newcode:<Code>:<Paket>"
			{
				int cut = rc.LastIndexOf(':');
				string code = rc["newcode:".Length..cut], key = rc[(cut + 1)..];
				if (!SpaceSim.Core.Content.UniverseGeneratorOptions.TryFromCode(code, out var opts, out var cerr) || opts is null) { _hud.Toast("Weltcode ungültig: " + cerr, 5f); return; }
				SpaceSim.Core.Model.Universe nu;
				try { nu = SpaceSim.Core.Content.UniverseGenerator.Build(opts, key); }
				catch (SpaceSim.Core.Content.WorldFormatException e) { _hud.Toast("Zufallsuniversum fehlgeschlagen: " + e.Message, 5f); return; }
				var name = SpaceSim.Core.Content.WorldBuilder.DefaultStartOptions().FirstOrDefault(o => o.Key == key)?.Name ?? key;
				SaveService.BeginNewGame(key, $"{name} · Zufall {opts.Seed}");
				if (TestKnowAll && !TestIntelOn) nu.Player.Intel = null;
				_hud.Universe.Close();
				LeaveStartMenu();
				_session.Use(nu);
				_orbit.Reset();
				AttachSession();
				_hud.Toast($"Neues Spiel – Zufallsuniversum (Saat {opts.Seed}, {nu.Sectors.Count} Sektoren, {opts.Empires} Reiche) – {name}");
				break;
			}
			case var ra when ra.StartsWith("newrand:", StringComparison.Ordinal):   // Ausbau Punkt 18: Zufallsuniversum "newrand:<Saat>:<Sektoren>:<Paket>"
			{
				var parts = ra.Split(':');
				ulong rseed = ulong.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
				int rsec = int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture);
				string key = parts[3];
				SpaceSim.Core.Model.Universe nu;
				try { nu = SpaceSim.Core.Content.UniverseGenerator.Build(new SpaceSim.Core.Content.UniverseGeneratorOptions { Seed = rseed, Sectors = rsec }, key); }
				catch (SpaceSim.Core.Content.WorldFormatException e) { _hud.Toast("Zufallsuniversum fehlgeschlagen: " + e.Message, 5f); return; }
				var name = SpaceSim.Core.Content.WorldBuilder.DefaultStartOptions().FirstOrDefault(o => o.Key == key)?.Name ?? key;
				SaveService.BeginNewGame(key, $"{name} · Zufall {rseed}");
				if (TestKnowAll && !TestIntelOn) nu.Player.Intel = null;
				LeaveStartMenu();
				_session.Use(nu);
				_orbit.Reset();
				AttachSession();
				_hud.Toast($"Neues Spiel – Zufallsuniversum (Saat {rseed}, {nu.Sectors.Count} Sektoren) – {name}");
				break;
			}
			case var a when a.StartsWith("new:", StringComparison.Ordinal):   // Phase 5c: Startpaket (player.startOptions)
			{
				string key = a[4..];
				var name = SpaceSim.Core.Content.WorldBuilder.DefaultStartOptions().FirstOrDefault(o => o.Key == key)?.Name ?? key;
				var nu = NewDefaultWorld(key);
				SaveService.BeginNewGame(key, name);   // Mehrere Spielstände: neues Spiel = eigener Autosave-Stand
				if (TestKnowAll && !TestIntelOn) nu.Player.Intel = null;   // Ausbau Punkt 16: Prüfläufe mit vollem Wissen (außer der Erkundungs-Stufe)
				LeaveStartMenu();
				_session.Use(nu);
				_orbit.Reset();   // Runde 19 (Handy-Test: der Gefechtstest begann mit der zuvor verstellten Kamera flach und weit weg); Andocken/Sprung behalten sie
				AttachSession();
				_hud.Toast($"Neues Spiel – Startpaket {name}");
				break;
			}
		}
		// Laden/Neues Spiel hängt die Sitzung an und öffnet angedockt/zu Fuß schon das Dock-Menü (AttachSession → EnterActiveShip): ein blindes Hide()
		// schloss es wieder, das Flug-HUD war ebenfalls aus → gar keine Oberfläche. ShowBase() ist der eine Rückweg (angedockt Dock-Menü, sonst Flug-HUD).
		if (action != "save") ShowBase();
	}

	/// <summary>Aktionen des Hamburger-Menüs: Bereiche der Kommandozentrale öffnen Vollbild-Bildschirme, dazu Karte/Wirtschaft/Spielstand plus Schließen.</summary>
	void OnCommandAction(string action)
	{
		switch (action)
		{
			case "map": _hud.Screens.Hide(); _sfx.Play(SfxId.Click); OpenMapWindow(); break;
			case "help": _sfx.Play(SfxId.Click); _hud.Map.Visible = false; OpenCcArea(CommandAreas.Help); break;   // Hilfe und Tutorial: Kodex
			case "language_toggle": _sfx.Play(SfxId.Click); _hud.Command.HoldRow("language_toggle"); Game.LanguageSettings.Toggle(); break;   // Sprache
			case "hints_toggle": _sfx.Play(SfxId.Click); _hud.Command.HoldRow("hints_toggle"); Game.HintSettings.Toggle(); _hud.Command.SetAudioState(); _hud.Toast(Game.HintSettings.Enabled ? "Hinweise an" : "Hinweise aus"); break;
			case "hints_reset": _sfx.Play(SfxId.Click); _hud.Command.HoldRow("hints_reset"); Game.HintSettings.Reset(); _hud.Toast("Hinweise zurückgesetzt — jeder erscheint wieder einmal."); break;
			case "economy": _sfx.Play(SfxId.Click); _hud.Economy.Visible = !_hud.Economy.Visible; _hud.Economy.Refresh(_session, force: true); ShowBase(); break;
			case "save": case "load": OnMenu(action); break;
			case "saveas": _sfx.Play(SfxId.Click); OpenSaveAs(); break;   // Mehrere Spielstände
			// Runde 13 (Handy-Test „Musik reagiert nicht“): die Ton-Schalter des Hamburger-Menüs kamen hier an, behandelt wurden sie nur in OnMenu
			case "music_mute": case "effects_mute": _sfx.Play(SfxId.Click); OnMenu(action); break;
			// Runde 45 (Nutzerwunsch: unter Einstellungen das Spielergeld setzen können): Debug-Zeile im Menü — setzt die Spielerkasse auf 100.000.000 Cr
			case "money_cheat": _sfx.Play(SfxId.Click); OnMenu(action); break;   // Runde 45: wie die Ton-Zeilen — behandelt in OnMenu
			// Runde 33 (Handytest A15: „UI-Größe“ im Menü ohne Wirkung): dieselbe Ursache — die Aktion kam hier an und fiel in den default-Zweig (kein
			// Kommandozentralen-Bereich); jetzt umgeschaltet, Menü bleibt offen (Beschriftung zeigt die neue Stufe), Hinweis liegt über dem Menü
			case "ui_size": _sfx.Play(SfxId.Click); _hud.Command.HoldRow("ui_size"); Ui.Kit.UiScale.Cycle(); _hud.UpdateLayerScales(); _hud.Command.SetAudioState(); _hud.Toast(Ui.Kit.UiScale.ShortText(), 4f); break;   // Runde 34: kurz (Handytest r33)
			// HUD-Neu: Kommandozentrale und Zeitraffer stehen im Menü (vorher eigene Tasten oben rechts)
			case "command": _sfx.Play(SfxId.Click); _hud.Map.Visible = false; OpenCcArea(CommandAreas.Fleet); break;
			case "fast":
				// Kamera/Hitbox-Runde (Nutzerentscheidung): im Gefecht und während einer Warnung auf das eigene Schiff ist der Zeitraffer gesperrt
				if (FastLocked) { _sfx.Play(SfxId.Click); _hud.Toast("Zeitraffer gesperrt – im Gefecht"); break; }
				_sfx.Play(SfxId.Click); _fast = !_fast; _hud.Command.SetFast(_fast); _hud.Toast(_fast ? "Zeitraffer ×10 an" : "Zeitraffer aus (×1)"); break;
			case "cam_debug": _camDebug = !_camDebug; _hud.SetDebugLine(_camDebug ? CameraDebugLine() : null); _hud.Toast(_camDebug ? "Kamera-Diagnose an" : "Kamera-Diagnose aus"); break;   // Runde 16
			// Gerätetest Phase 27: „Neues Spiel“ startet nicht sofort ein Standardspiel — es führt zur Startpaket-Auswahl (System)
			case "new": _sfx.Play(SfxId.Click); GoToStartMenu(); break;   // UI-Umbau: Neues Spiel nur über den Startbildschirm
			// Kamera-Einstellungen: Menü bleibt offen, damit man die Wirkung sieht
			case "zoom_in": _sfx.Play(SfxId.Click); _orbit.ZoomStep(-1); PersistCamera(); RefreshCameraMenu(); break;   // Runde 12: gleichmäßige Stufen
			case "zoom_out": _sfx.Play(SfxId.Click); _orbit.ZoomStep(+1); PersistCamera(); RefreshCameraMenu(); break;
			case "cam_tactic": _sfx.Play(SfxId.Click); TacticalZoom(); PersistCamera(); RefreshCameraMenu(); break;   // Fernkampf (AP 2): einmalig auf Tipp, keine Automatik
			case "cam_free": _sfx.Play(SfxId.Click); _orbit.Mode = CameraMode.Free; PersistCamera(); RefreshCameraMenu(); break;
			case "cam_chase": _sfx.Play(SfxId.Click); _orbit.Mode = CameraMode.Chase; _orbit.SnapHeading(_player.Heading); PersistCamera(); RefreshCameraMenu(); break;   // Runde 44
			case "chase_up": _sfx.Play(SfxId.Click); _orbit.ChaseRaise(+OrbitCamera.ChaseHeightStep); PersistCamera(); RefreshCameraMenu(); break;
			case "chase_down": _sfx.Play(SfxId.Click); _orbit.ChaseRaise(-OrbitCamera.ChaseHeightStep); PersistCamera(); RefreshCameraMenu(); break;
			case "cam_lock":
				_sfx.Play(SfxId.Click); _orbit.Mode = CameraMode.TargetLock; PersistCamera(); RefreshCameraMenu();
				if (LockTargetPosition() == null) _hud.Toast("Target-Lock: Wähle ein Ziel (Station, Gate, Asteroid antippen)");
				break;
			case "cam_invert": _sfx.Play(SfxId.Click); _orbit.InvertDrag = !_orbit.InvertDrag; PersistCamera(); RefreshCameraMenu(); break;
			case "cam_reset": ResetCamera(); RefreshCameraMenu(); break;
			case "emergency": if (_session.U.Rules.TankerRescue) CallEmergencyRescue(); else CallEmergency(); break;   // Tankerrettung: Notruf ruft einen Tanker
			// UI-Umbau: eingeklappte Gruppen im Pause-Menü, „Zum Hauptmenü“ statt „Neues Spiel“/„Laden“
			case "settings": case "dev": _sfx.Play(SfxId.Click); _hud.Command.ToggleGroup(action); break;
			case "mainmenu": _sfx.Play(SfxId.Click); GoToStartMenu(); break;
			case "close": _sfx.Play(SfxId.Click); ShowBase(); break;   // Runde 23: angedockt zurück ins Dock-Menü
			default:
				if (CommandAreas.All.Any(a => a.Id == action)) OpenCcArea(action);
				break;
		}
	}

	/// <summary>Notruf (Phase 4c): Treibstoff zum Aufpreis bis zur nächsten Tankstelle, nur bei leerem Tank im Flug.</summary>
	void CallEmergency()
	{
		SyncPlayerData();
		var r = _docked != null
			? new Refuel.EmergencyResult(false, 0f, 0f, "Angedockt – Notruf nur im Flug.")
			: Refuel.PlayerEmergency(_session.U, PlayerData);
		_sfx.Play(r.Success ? SfxId.Pickup : SfxId.Click);
		ShowBase();
		_hud.Toast(r.Message, 5f);
	}

	/// <summary>Öffnet einen Bereich der Kommandozentrale im Vollbild (wie ein Tipp in der linken Leiste).</summary>
	bool _sectorChosen;
	/// <summary>Kleines Schiffsmenü öffnen; „✕ Zurück“ führt zum Bildschirm, von dem es geöffnet wurde.</summary>
	void OpenShipMenu(ShipId id)
	{
		var u = _session.U;
		_hud.CcCtx.U = u;
		_hud.CcCtx.Player = PlayerData;
		_hud.CcCtx.Docked = _docked;
		_hud.CcCtx.Services = _session.Services;
		var cur = _hud.Screens.Current;
		if (cur != _hud.ShipMenu) _shipMenuReturn = cur;
		_hud.ShipMenu.Ship = id;
		_hud.Flight.Visible = false;
		if (cur == _hud.ShipMenu) _hud.ShipMenu.Open(); else _hud.Screens.Show(_hud.ShipMenu);
		_sfx.Play(SfxId.Click);
	}
	IScreen? _shipMenuReturn;
	/// <summary>X im Befehlsstand, angedockt: Dock-Menü statt Mitfliegen, bis das Schiff ablegt oder der Befehl wechselt.</summary>
	object? _spectateHoldCmd;
	void CloseShipMenu()
	{
		_sfx.Play(SfxId.Click);
		var back = _shipMenuReturn;
		_shipMenuReturn = null;
		if (back is CommandScreen cs) OpenCcArea(cs.AreaId);
		else if (back is not null && back != _hud.Flight && _docked != null) { _hud.Screens.Show(back); }
		else ShowBase();
	}

	void OpenCcArea(string areaId)
	{
		var u = _session.U;
		_hud.CcCtx.U = u;
		_hud.CcCtx.Player = PlayerData;
		_hud.CcCtx.FractionalTick = () => _session.FractionalTick;
		_hud.CcCtx.AutoMiningOn = () => _miner.Enabled;
		_hud.CcCtx.Docked = _docked;
		_hud.CcCtx.Services = _session.Services;
		_hud.CcCtx.Income = () => _session.Income;   // Runde 38
		// Runde 17: die Sektoransicht zeigt beim Öffnen den Spielersektor, außer die Universumskarte hat bewusst einen anderen gewählt
		if (areaId == CommandAreas.Sector && (!_sectorChosen || _hud.CcSector.SelectedSector == null)) _hud.CcSector.ShowPlayerSector(u.PlayerSector);
		_sectorChosen = false;
		IScreen screen = areaId switch
		{
			CommandAreas.Universe => _hud.CcUniverse,
			CommandAreas.Sector => _hud.CcSector,
			CommandAreas.Factions => _hud.CcFactions,
			CommandAreas.MyFaction => _hud.CcMyFaction,
			CommandAreas.Fleet => _hud.CcFleet,
			CommandAreas.Assets => _hud.CcAssets,
			CommandAreas.Build => _hud.CcBuild,
			CommandAreas.Sites => _hud.CcSites,
			CommandAreas.Comms => _hud.CcComms,
			CommandAreas.System => _hud.CcSystem,
			CommandAreas.Debug => _hud.CcDebug,
			CommandAreas.Stats => _hud.CcStats,
			CommandAreas.Squadrons => _hud.CcSquadrons,
			CommandAreas.Pilots => _hud.CcPilots,
			CommandAreas.Money => _hud.CcMoney,
			CommandAreas.Help => _hud.CcHelp,
			_ => _hud.CcUniverse,
		};
		if (screen is CommandScreen cs) cs.AreaId = areaId;
		_hud.Flight.Visible = false;
		_hud.Screens.Show(screen);
		_sfx.Play(SfxId.Click);
	}

	/// <summary>„← Flug“: Kommandozentrale schließen, zurück zum Flug-HUD.</summary>
	void CloseCommand()
	{
		_sfx.Play(SfxId.Click);
		ShowBase();   // Runde 23: Kommandozentrale/Menü angedockt geöffnet → zurück ins Dock-Menü
	}

	/// <summary>
	/// Runde 37b (N1): Grundansicht — alle Bildschirme und die Karte zu, angedockt das Dock-Menü, sonst das Flug-HUD. Der eine Rückweg für Schließen, „← Flug“,
	/// Karte und Zurück-Taste (vorher an jeder Stelle einzeln, die Karte hatte keinen).
	/// </summary>
	void ShowBase()
	{
		if (_startMenu) { _hud.Screens.Hide(); _hud.Map.Visible = false; _hud.Start.Open(); return; }   // Runde 45 / UI-Umbau: kein Rückweg aus dem Hauptmenü ins (nicht laufende) Spiel
		if (_hud.Screens.Current is CommandScreen) CommandScreen.ForgetRailArea();   // Runde 37c (Prüfung M2): beim Schließen der Zentrale
		_hud.Map.Visible = false;
		_hud.Screens.Hide();
		if (_docked == null) _hud.Flight.Visible = true;
		else ShowDockMenu();
	}

	/// <summary>
	/// Runde 37b (Handytest r37: die Android-Zurück-Taste beendete die App): schließt die oberste Ebene — Karte, Hamburger-Menü, Kommandozentrale, Dock-Bereich
	/// (→ Dock-Menü); im Dock-Menü ein Hinweis (Abdocken bleibt eine bewusste Taste), im Flug öffnet sie das Hamburger-Menü. Nie die App beenden
	/// (project.godot: application/config/quit_on_go_back=false). Escape am Desktop wirkt gleich.
	/// </summary>
	/// <summary>
	/// Runde 37c (Handytest r37b, Blocker: ein Druck der Android-Zurück-Taste löste HandleBack zweimal aus, 2–16 ms Abstand — Menü schloss und öffnete sich,
	/// im Flug passierte nichts): Godot stellt einen Druck auf manchen Geräten doppelt zu (Tasten-Ab und -Auf rufen je onBackPressed; beide kommen als
	/// WM_GO_BACK_REQUEST an). Ein Druck wird nur einmal verarbeitet: jede weitere Zustellung innerhalb von <see cref="BackDebounceFrames"/> Bildern
	/// (gleich, ob Benachrichtigung oder Taste) wird verworfen und protokolliert.
	/// </summary>
	internal string BackRequested(string source)
	{
		ulong frame = Engine.GetProcessFrames();
		// Runde 37d: nur verwerfen, wenn BEIDES gilt — höchstens 6 Bilder UND höchstens 150 ms (bei unter 20 Bildern/s wären 6 Bilder sonst mehr als ein
		// echter schneller Doppeldruck; die Doppelzustellung am Gerät kommt nach 2–16 ms)
		ulong nowMs = BackClock();
		if (_lastBackFrame != ulong.MaxValue && frame - _lastBackFrame <= BackDebounceFrames && nowMs - _lastBackMs <= BackDebounceMs)
		{
			GD.Print($"[ui] Zurück-Taste ({source}) verworfen: zweite Zustellung desselben Drucks ({frame - _lastBackFrame} Bilder)");
			Ui.InputLog.Log($"zurück ({source}) verworfen: zweite Zustellung ({frame - _lastBackFrame} Bilder, {nowMs - _lastBackMs} ms)");
			BackIgnored++;
			return "verworfen";
		}
		string since = _lastBackFrame == ulong.MaxValue ? "erster" : $"{frame - _lastBackFrame} Bilder/{nowMs - _lastBackMs} ms nach dem vorigen";
		_lastBackFrame = frame;
		_lastBackMs = nowMs;
		string r = HandleBack();
		Ui.InputLog.Log($"zurück ({source}, {since}) → {r}");
		BackHandled++;
		LastBackResult = r;
		GD.Print($"[ui] Zurück-Taste ({source}): {r}");
		return r;
	}
	internal const ulong BackDebounceFrames = 6;
	internal const ulong BackDebounceMs = 150;
	ulong _lastBackMs;
	/// <summary>Runde 37d: Uhr der Entprellung (Selbsttest setzt eine eigene, um eine niedrige Bildrate nachzustellen).</summary>
	internal Func<ulong> BackClock = () => Time.GetTicksMsec();
	ulong _lastBackFrame = ulong.MaxValue;
	/// <summary>Selbsttest: verarbeitete und verworfene Zurück-Zustellungen.</summary>
	internal int BackHandled, BackIgnored;
	internal string LastBackResult = "";
	internal bool TestTransition => _transition;

	internal string HandleBack()
	{
		if (_catchUp is not null) return "nachholen";
		// Runde 37d: während der An-/Abdock-Animation nichts (vorher öffnete Zurück mitten im Anflug das Menü)
		if (_transition) return "animation";
		var cur = _hud.Screens.Current;
		// Runde 37c: innerste Ebene zuerst — offene Meldung, Fraktionsdetail (→ Liste), Startpaket-Auswahl, offene Handelszeile
		if (_hud.TestAlert.Length > 0) { _hud.HideAlert(); return "meldung"; }
		if (_hud.Saves.Visible) { _sfx.Play(SfxId.Click); _hud.Saves.Close(); return "spielstände"; }   // Mehrere Spielstände
		if (_hud.Universe.Visible) { _sfx.Play(SfxId.Click); return _hud.Universe.Back() ? "universum" : "universumsvorschau"; }   // Ausbau Punkt 18: Vorschau → Einstellungen → zu
		if (_startMenu) return "hauptmenü";
		if (_hud.Flight.HailOpen && _hud.Flight.IsVisibleInTree()) { CloseHail(); return "funk"; }   // Funk: innerste Ebene im Flug
		if (_hud.Flight.ScanOpen && _hud.Flight.IsVisibleInTree()) { _hud.Flight.SetScanOpen(false); return "scan"; }   // UI-Umbau: der Startbildschirm bleibt (die App beendet sich nie über Zurück)
		if (_hud.Map.Visible) { _hud.Map.Visible = false; ShowBase(); return "karte"; }
		if (cur == _hud.Command) { _sfx.Play(SfxId.Click); ShowBase(); return "menü"; }
		if (cur == _hud.CcFactions && _hud.CcFactions.TestDetailOpen && _hud.CcFactions.IsNarrow) { _hud.CcFactions.TestDetailOpen = false; return "fraktionsliste"; }
		if (cur == _hud.ShipMenu) { CloseShipMenu(); return "schiffsmenü"; }
		if (cur == _hud.CcHelp && _hud.CcHelp.CloseArticle()) { _sfx.Play(SfxId.Click); return "hilfethema"; }   // Hilfe: Artikel → Themenliste
		if (cur is Ui.Screens.IMapPopupHost mph && mph.ClosePopup()) { _sfx.Play(SfxId.Click); return "kartenmenü"; }   // Mehrpunkt-Route: Kartenmenü zuerst
		if (cur is CommandScreen) { CloseCommand(); return "zentrale"; }
		if (cur == _hud.DockTrade && _hud.DockTrade.CloseOpenRow()) return "handelszeile";
		if (cur is not null && cur != _hud.DockMenu && cur != _hud.Flight && _docked != null) { _sfx.Play(SfxId.Click); ShowDockMenu(); return "dockbereich"; }
		if (cur == _hud.DockMenu) { _hud.Toast("Zum Abdocken „Abdocken“ antippen."); return "dockmenü"; }
		if (_placeType is not null) { EndPlacement("Bauplatz-Wahl abgebrochen."); return "platzierung"; }   // eigene Stationen
		ToggleCommand();
		return "flug";
	}

	void ToggleCommand()
	{
		Ui.InputLog.Log($"menü umschalten (jetzt {(_hud.Screens.Current == _hud.Command ? "offen → zu" : "zu → auf")}, Aufrufer {Ui.InputLog.Caller()})");
		if (_hud.Screens.Current == _hud.Command) { ShowBase(); return; }
		else { _hud.Map.Visible = false; RefreshCameraMenu(); _hud.Screens.Show(_hud.Command); }
	}

	/// <summary>Zielposition für den Target-Lock (XZ): gewählter Asteroid, sonst Autopilot-Ziel im selben Sektor; sonst null.</summary>
	Vector3? LockTargetPosition()
	{
		if (_fight.Target.Value != 0 && SpaceSim.Core.Combat.PlayerCombat.PositionOf(_session.U, _fight.Target) is { } sp && sp.Sector == _session.U.PlayerSector)
			return new Vector3(sp.Pos.X, 0f, sp.Pos.Y);   // Phase 25: Kampfkamera — das gewählte Schiff liegt vor dem Schiff
		if (_mineTarget is { Minable: true } rock) return new Vector3(rock.Position.X, 0f, rock.Position.Y);
		if (_target is { } t && t.Sector == _session.U.PlayerSector) return new Vector3(t.Position.X, 0f, t.Position.Y);
		return null;
	}

	/// <summary>Überträgt den Kamerazustand (Modus, Invertierung, Abstand) in die Anzeige des Hamburger-Menüs.</summary>
	void RefreshCameraMenu()
	{
		_hud.Command.SetCameraState(_orbit.Mode, _orbit.InvertDrag, _orbit.Distance, LockTargetPosition() != null, _orbit.ChaseHeight, _orbit.ChaseBack);
		_hud.Command.SetFuelActive(_session.U.Rules.FuelActive);   // Phase 14: Notruf nur mit Treibstoff
		_hud.Command.SetAudioState();   // Runde 12: Ton-Schalter
		_hud.Command.SetFast(_fast);   // HUD-Neu
		_hud.Command.SetCommsBadge(SpaceSim.Core.Comms.Comms.Unread(_session.U));   // Runde 40: echter Zähler
	}

	const float MenuZoomStep = 0.85f;

	/// <summary>Runde 44: Kamera-Einstellungen speichern (Menütipp sofort, Gesten am Gestenende; schreibt nur bei Änderung).</summary>
	void PersistCamera() => SpaceAdventure.Game.CameraSettings.Save(SpaceSim.Core.Flight.CameraPrefs.Of(_orbit));

	void SaveNow(bool manual)
	{
		if (_startMenu) return;   // Runde 45: im Hauptmenü keinen (Leer-)Spielstand überschreiben
		SyncPlayerData();
		bool ok = SaveService.Save(_session.U, out var error);
		if (manual)
		{
			_hud.Toast(ok ? "Gespeichert" : "Speichern fehlgeschlagen: " + error, ok ? 2f : 4f);
			// Gerätetest Phase 27: Rückmeldung auch im System-Bereich der Kommandozentrale (der Toast liegt darunter)
			if (_hud.Screens.TryGet("cc.system", out var sys) && sys is Ui.Screens.SystemScreen ss)
				ss.ShowMessage(ok ? $"Gespeichert ({DateTime.Now:HH:mm:ss})" : "Speichern fehlgeschlagen: " + error, ok);
		}
		else if (!ok) GD.PushWarning("Autosave fehlgeschlagen: " + error);
	}

	/// <summary>Mehrere Spielstände: „Speichern unter“ öffnen, Vorschlag aus Sektor und Datum.</summary>
	void OpenSaveAs()
	{
		if (_startMenu) return;
		var u = _session.U;
		string sector = u.Sectors.TryGetValue(u.PlayerSector, out var sec) ? sec.Name : "";
		_hud.Saves.Open(Ui.Screens.SavesScreen.Mode.SaveAs, SpaceSim.Core.Persistence.SaveSlots.SuggestName(sector, DateTime.Now));
	}

	void SaveAs(string name, string? overwriteId)
	{
		if (_startMenu) return;
		SyncPlayerData();
		var id = SaveService.SaveAs(_session.U, name, overwriteId, out var error);
		_hud.Saves.ShowMessage(id != null ? $"Gespeichert: {SpaceSim.Core.Persistence.SaveSlots.CleanName(name)} ({DateTime.Now:HH:mm:ss})" : "Speichern fehlgeschlagen: " + error, id != null);
		if (id != null) _hud.Toast("Gespeichert: " + SpaceSim.Core.Persistence.SaveSlots.CleanName(name));
	}

	void SyncPlayerData()
	{
		if (_reenter) return;   // Phase 12: das aktive Schiff hat gewechselt — erst die Ansicht umsetzen, sonst bekäme das neue Schiff die alte Position
		if (_session.U.PlayerOnFoot || _spectate) return;   // zu Fuß/Befehlsstand fliegt nichts von Hand: Das Schiff behält seine simulierte Position (kein Schreiben aus der Kamera)
		if (_docked != null && PlayerData.Command is not null) return;   // angedockt mit Befehl: der Core fliegt (Befehlsstand folgt beim Schließen der Zentrale)
		PlayerData.Position = new Vec2(_player.Position.X, _player.Position.Z);
		if (_docked == null && !_transition && PlayerData.DockedAt.Value != 0) PlayerFleet.Undock(_session.U, PlayerData);   // fliegt = nicht angedockt
	}

	/// <summary>Phase 12: Das aktive Schiff liegt woanders (Fernwechsel, Taxi, Leihschiff) — die Ansicht setzt es im nächsten Frame um.</summary>
	bool _reenter;

	/// <summary>
	/// Der Person aussteigen: Sie ist zu Fuß in der angedockten Station (Core <see cref="PlayerFleet.LeaveShip"/>); das Schiff bleibt
	/// geparkt, ein Befehl läuft als Flottenschiff weiter. Abdocken ist zu Fuß aus; an Bord kommt sie über den Hangar zurück.
	/// </summary>
	void LeaveShip()
	{
		SetSpectate(false);   // Runde 45: der Befehlsstand endet mit dem Aussteigen (der Befehl läuft zu Fuß weiter)
		SyncPlayerData();
		CancelAutopilot();
		SetAutoMining(false, announce: false);   // zu Fuß fährt nichts von selbst
		bool ok = PlayerFleet.LeaveShip(_session.U, out var message);
		_sfx.Play(ok ? SfxId.Dock : SfxId.Click);
		if (ok) { _hud.Screens.Hide(); ShowDockMenu(); }
		_hud.Toast(message, 4f);
	}
	/// <summary>Runde 43: laufender Dock-/Abdock-Tween des Spielerschiffs — wird bei Sitzungswechsel/Ansicht-Reset gekillt, sonst schreibt ein
	/// Tween der alten Sitzung nach dem Reset weiter (Schiff blieb z. B. nach „Neues Spiel“ während des Andockens unsichtbar bei Maßstab 0,1).</summary>
	Godot.Tween? _playerTween;

	/// <summary>
	/// Phase 12: Ansicht auf das (neue) aktive Schiff setzen, dort wo es ist: Sektor neu aufbauen, Schiff an seine Position, angedockt → Andock-Menü,
	/// sonst Flug. Autopilot und Auto-Mining enden, die Kamera behält ihre Einstellung.
	/// </summary>
	void EnterActiveShip()
	{
		_reenter = false;
		var u = _session.U; var p = PlayerData;
		// Zu Fuß in einer Station: Die Person sitzt in keinem Schiff — die Ansicht zeigt die Station (Dock-Menü), ohne Schiff.
		if (u.PlayerOnFoot && u.Stations.TryGetValue(u.PlayerAtStation, out var shore))
		{
			EndSpectateOnFoot();   // aus dem Befehlsstand in eine Station gewechselt: das Schiff fliegt allein weiter, die Kamera folgt ihm nicht mehr
			_hud.Screens.Hide();
			_target = null; _targetStation = null; _autopilot = false; _hud.Flight.SetAutopilot(false);
			SetAutoMining(false, announce: false);
			_chunks.Clear(); _mineTarget = null; _mining.ClearPlayer(); _mining.ResetNpc(); _combat.Reset(); _fight.ClearTarget();
			_transition = false; _playerTween?.Kill(); _player.Scale = Vector3.One; _player.Velocity = Vector3.Zero;
			_player.Visible = false;
			_lowestHull = p.Hull;
			_view.Rebuild(u);
			_player.Position = new Vector3(shore.Position.X, 0, shore.Position.Y);
			_camOffset = _orbit.Offset();
			SnapCam();
			_docked = shore.Id;
			ShowDockMenu();
			if (ResetFastOnDock()) _hud.Toast("Zeitraffer aus (angedockt)", 3.5f);
			return;
		}
		_hud.Screens.Hide();
		_target = null; _targetStation = null; _autopilot = false; _hud.Flight.SetAutopilot(false);
		SetAutoMining(false, announce: false);
		_chunks.Clear(); _mineTarget = null; _mining.ClearPlayer(); _mining.ResetNpc(); _combat.Reset(); _fight.ClearTarget();
		_transition = false; _playerTween?.Kill(); _player.Scale = Vector3.One; _player.Velocity = Vector3.Zero; _player.GiveGrace(2f);
		_lowestHull = p.Hull;
		_view.Rebuild(u);
		_player.Position = new Vector3(p.Position.X, 0, p.Position.Y);
		_camOffset = _orbit.Offset();
		SnapCam();
		// Runde 45 (Befehlsstand): übernimmt die Person ein Schiff mit laufendem Befehl (Fernwechsel, Hangar), schaut sie zu — das Schiff
		// führt den Befehl NPC-artig aus; andockende Handelsstopps öffnen kein Menü, X gibt die Steuerung zurück
		if (p.Command is not null && !(p.DockedAt.Value != 0 && u.Stations.ContainsKey(p.DockedAt) && p.Transit is null)) { SetSpectate(true); return; }
		if (p.Command is not null) _spectateHoldCmd = p.Command;   // angedockt übernommen: Dock-Menü wie früher, der Befehl läuft im Core weiter
		SetSpectate(false);
		if (u.Stations.TryGetValue(p.DockedAt, out var st))
		{
			_docked = st.Id;
			_player.Visible = false;
			_player.Position = new Vector3(st.Position.X, 0, st.Position.Y);
			ShowDockMenu();
			// Runde 42c: auch Taxi/Fernwechsel/Load — Andocken schaltet den Zeitraffer auf ×1 (Runde 42d: Meldung sichtbar)
			if (ResetFastOnDock()) _hud.Toast("Zeitraffer aus (angedockt)", 3.5f);
		}
		else
		{
			_docked = null;
			_player.Visible = true;
			_hud.Flight.Visible = true;
		}
	}

	/// <summary>Runde 45 (Nutzeranweisung „in jedes eigene Schiff oder Station wechseln“): Die Person wechselt in ihre eigene Station und steht dort
	/// zu Fuß (Core: <see cref="SpaceSim.Core.Simulation.PlayerFleet.SwitchToStation"/>); die Ansicht folgt dem Ort (Dock-Menü), das Schiff bleibt, wo es ist.</summary>
	void VisitStation(StationId id)
	{
		SyncPlayerData();
		bool ok = PlayerFleet.SwitchToStation(_session.U, id, out var message);
		_sfx.Play(ok ? SfxId.Dock : SfxId.Click);
		if (ok) { _hud.Screens.Hide(); EnterActiveShip(); }
		_hud.Toast(message, 4f);
	}

	/// <summary>Runde 45 (Befehlsstand, siehe <c>docs/UI.md</c> „Befehlsstand“): Die Person sitzt im aktiven Schiff, das seinen Befehl NPC-artig ausführt —
	/// sie schaut nur zu: Steuerung gesperrt (Flug-HUD aus, X unten links mit dem laufenden Befehl), Umschauen/Zoomen bleibt frei, der Zeitraffer ist
	/// einschaltbar. X (<see cref="ExitSpectate"/>) hebt den Stand auf: Steuerung zurück, der Befehl pausiert (wie an Bord im Flug) und läuft weiter,
	/// sobald die Person zu einem anderen Schiff wechselt oder aussteigt. Endet der Befehl (fertig/fehlgeschlagen), kehrt die Steuerung zurück —
	/// liegt das Schiff dann an einer Station, öffnet das Dock-Menü.</summary>
	/// <summary>Die Person ist zu Fuß in einer Station: Befehlsstand aus, ohne Dock-Menü-Seiteneffekte (das Schiff liegt woanders und fliegt allein).</summary>
	void EndSpectateOnFoot()
	{
		if (!_spectate) return;
		_spectate = false;
		_session.U.PlayerSpectates = false;
		_hud.Spectate.HideSpectate();
		_player.Visible = false;
	}

	void SetSpectate(bool on, string? commandText = null)
	{
		var u = _session.U;
		if (u.PlayerOnFoot) on = false;
		if (_spectate == on)
		{
			if (on && commandText is not null) _hud.Spectate.ShowSpectate(commandText);   // Befehl hat gewechselt: Text aktualisieren
			return;
		}
		_spectate = on;
		u.PlayerSpectates = on;
		_sfx.Play(on ? SfxId.Jump : SfxId.Click);
		// Befehlsstand = nur Steuerungssperre plus X in der UI; die Kamera bleibt exakt die des normalen Flugs (keine eigene Kamerasteuerung)
		if (on)
		{
			CancelAutopilot();
			SetAutoMining(false, announce: false);
			_target = null; _targetStation = null;
			_docked = null;   // das Schiff handelt/dockt im Befehl — kein Dock-Menü, kein Andock-Zustand der Ansicht
			_transition = false; _playerTween?.Kill();
			// Handytest „Schiff winzig nach Befehl + X“ (gemessen: Maßstab blieb 0,10): angedockt steht der Knoten nach dem Andock-Tween auf 0,1 (unsichtbar);
			// der Befehlsstand beendet den Andock-Zustand der Ansicht und hat den Maßstab nie zurückgesetzt — beim Ablegen flog das Schiff auf 10 % Größe weiter
			_player.Scale = Vector3.One;
			if (_hud.Screens.Current is SpaceAdventure.Ui.Screens.CommandScreen) { }   // offene Kommandozentrale bleibt offen — dort werden die Befehle gegeben (Befehlsstand läuft dahinter weiter)
			else { _hud.Screens.Hide(); _hud.Flight.Visible = true; }   // Runde 46: Flug-HUD bleibt sichtbar (Menü, Karte, Sektor, Status) — nur die Steuerung ist gesperrt (SpectateBlocks)

			_hud.Spectate.ShowSpectate(commandText ?? SpaceSim.Core.Simulation.Commands.Describe(u, PlayerData));
			_hud.Toast("Befehlsstand: das Schiff führt den Befehl aus — Zuschauen frei umschauen, X beendet den Befehl.", 4.5f);
		}
		else
		{
			_hud.Spectate.HideSpectate();
			_hud.Flight.Visible = true;
			_player.Visible = true;
			_player.Scale = Vector3.One;   // nie mit dem Andock-Maßstab 0,1 in den Flug zurück (siehe oben)
			// X oder Befehlsende: liegt das Schiff gerade an einer Station (Handelsstopp des Befehls), öffnet das Dock-Menü
			if (PlayerData.DockedAt.Value != 0 && u.Stations.ContainsKey(PlayerData.DockedAt))
			{
				_docked = PlayerData.DockedAt;
			_player.Visible = false;
			ShowDockMenu();
			if (ResetFastOnDock()) _hud.Toast("Zeitraffer aus (angedockt)", 3.5f);
			}
		}
	}

	/// <summary>Runde 45: Ansicht im Befehlsstand — das eigene Schiff fliegt die abstrakte Reise (Travel-Legs) oder parkt; die Kamera folgt ihm
	/// (unsichtbarer Spieler-Knoten als Anker), gerendert wird es als Sektor-Schiff (Materializer).</summary>
	/// <summary>Runde 46: im Befehlsstand bleibt das Flug-HUD sichtbar, Steuer- und Waffentasten wirken aber nicht (Menü, Karte, Leistung, Gegnerwahl schon).</summary>
	bool SpectateBlocks()
	{
		if (!_spectate) return false;
		_sfx.Play(SfxId.Click);
		_hud.Toast("Befehlsstand: das Schiff führt den Befehl aus — X unten links beendet den Befehl.", 3f);
		return true;
	}

	bool _spectateAtTarget = true;
	/// <summary>
	/// Runde 46f: Blickpunkt, bei dem die Station (Spielerknoten = Stationsmitte) in der Mitte der freien Fläche links der Dock-Karte steht.
	/// Kamera/Hitbox-Runde („angedockt rüttelt die Kamera“): direkt aus der gedrehten Kameralage berechnet (Lochkamera: Verschieben des Blickpunkts senkrecht
	/// zur Blickrichtung verschiebt die Station im Bild um genau diesen Betrag) — vorher regelte ein Nachführen je Bild (15 % des Bildfehlers, unabhängig
	/// von der Bildzeit) gegen den Freifeld-Rückzug, die Station sprang Bild für Bild hin und her.
	/// </summary>
	Vector3 DockFocus(Vector3 camOffset)
	{
		if (_hud.DockMenu.CardGlobal is not { } card || camOffset.LengthSquared() < 1e-6f) return Vector3.Zero;
		var vs = GetViewport().GetVisibleRect().Size;
		float nx = Mathf.Max(80f, card.Position.X) * 0.5f / Mathf.Max(1f, vs.X) * 2f - 1f;   // gewünschte Bildlage (Normalkoordinaten), senkrecht mittig
		var d = -camOffset.Normalized();
		var right = d.Cross(Vector3.Up);
		if (right.LengthSquared() < 1e-6f) return Vector3.Zero;
		right = right.Normalized();
		float tanV = Mathf.Tan(Mathf.DegToRad(_cam.Fov) * 0.5f);
		float a = nx * camOffset.Length() * tanV * vs.X / Mathf.Max(1f, vs.Y);
		return -right * a;
	}

	void StepSpectate(float delta)
	{
		var u = _session.U;
		var ship = u.Ships[u.PlayerShip];
		// Runde 46 (Nutzerwunsch: Befehlsstand = nur X und gesperrte Steuerung): das Schiff wird wie im normalen Flug als Spielerschiff gezeichnet —
		// gleicher Knoten, gleiches Modell, gleiche Kamera; nur die Position kommt aus dem Core (Reise, Abbau, Andocken)
		bool dockedNow = ship.DockedAt.Value != 0 && ship.Transit is null || SpaceSim.Core.Simulation.Hangar.LeavingFrom(u, ship).Value != 0;   // Liegezeit: liegt noch an, legt gleich ab
		_player.Visible = !dockedNow;
		_player.Velocity = Vector3.Zero;
		// Kamera bleibt am Schiff, auch wenn der Befehl es über ein Tor in einen anderen Sektor führt: die Ansicht wechselt mit dem Schiff
		// (vorher blieb PlayerSector im alten Sektor — die Kamera hing an der letzten Position, das Schiff flog woanders weiter)
		if (ship.Transit is { } tr)
		{
			double now = _session.FractionalTick;   // schon absolut (Tick + Bruchteil)
			foreach (var leg in tr.Legs)
				if (now >= leg.StartTick && now < leg.EndTick) { if (leg.Sector != u.PlayerSector) u.PlayerSector = leg.Sector; break; }
		}
		else if (ship.Sector != u.PlayerSector) u.PlayerSector = ship.Sector;
		// Runde 46e (Gerätetest: Schiff sprang im Befehlsstand von Stelle zu Stelle): Ziel-Lage aus dem Core bestimmen, das angezeigte Schiff fliegt
		// ihr wie ein Autopilot hinterher (Höchsttempo, Drehrate) — keine Sprünge, auch nicht am Ende eines Reiseabschnitts, beim Ansetzen am Fels
		// oder beim An-/Abdocken. Nur bei Sektorwechsel oder sehr großem Abstand (Laden, Fernwechsel) wird gesetzt.
		var target = ship.Position;
		float? wantHeading = null;
		float coreSpeed = 0f;   // Tempo des Core-Abschnitts (Einheiten/s)
		bool moving = false;
		if (ship.Transit is { } t)
		{
			double tick = _session.FractionalTick;   // Runde 46e: war doppelt gezählt → Anzeige immer am Reiseende (Teleport)
			SpaceSim.Core.Model.Leg? last = null;
			bool found = false;
			foreach (var leg in t.Legs)
			{
				if (leg.Sector != u.PlayerSector) continue;
				if (tick >= leg.EndTick) { last = leg; continue; }
				if (tick < leg.StartTick) { if (!found) { target = leg.From; found = true; } break; }
				float f = (float)((tick - leg.StartTick) / (double)(leg.EndTick - leg.StartTick));
				target = SpaceSim.Core.Model.Vec2.Lerp(leg.From, leg.To, f);
				var dl = leg.To - leg.From;
				if (dl.Length > 0.001f) { wantHeading = MathF.Atan2(-dl.X, -dl.Y); coreSpeed = dl.Length / MathF.Max(1e-3f, (float)(leg.EndTick - leg.StartTick)) * SimClock.TicksPerSecond; }
				moving = true; found = true;
				break;
			}
			if (!found && last is { } lg) target = lg.To;   // Abschnitt vorbei, Ankunft im nächsten Tick: am Ende bleiben (nicht zurück zum Start)
		}
		var rock = !dockedNow && u.Sectors.TryGetValue(u.PlayerSector, out var sec)
			? sec.Asteroids.FirstOrDefault(a => a.Id == (ship.AnchorRock != 0 ? ship.AnchorRock : ship.MineAsteroid)) : null;
		if (!moving && rock is not null && ship.Stats.UsesContact && (ship.AnchorRock != 0
			|| (rock.Position - target).Length < rock.Radius + SpaceSim.Core.Mining.ContactMining.ToolReach(ship, u) + 2f))
		{
			// abbauender Kontaktschürfer: Bug zum Fels, Bohrerspitze an der Oberfläche (wie im Flug am Anker)
			float standoff = _player.Visual is { } pv ? pv.TipOffset : Collision.ShipRadius;
			target = SpaceSim.Core.Mining.MiningAnchor.HoldPosition(target, rock, standoff);
			wantHeading = AimAssist.Bearing(target, rock.Position);
		}
		if (dockedNow && u.Stations.TryGetValue(ship.DockedAt, out var dst)) target = dst.Position;

		var cur = new Vec2(_player.Position.X, _player.Position.Z);
		var gap = target - cur;
		float warp = _fast ? WarpFactor : 1f;
		if (gap.Length > 400f) { cur = target; }   // Laden/Fernwechsel/Sektorwechsel: setzen
		else if (moving && gap.Length < coreSpeed * warp * delta * 0.5f + 0.3f) { cur = target; }   // Runde 46h: auf der Reise genau der Core-Lage folgen (sie ist pro Bild interpoliert) — kein Nachlauf
		else
		{
			// Tempo: so schnell wie der Core-Abschnitt, plus Aufholen des Rückstands; nie schneller als das Schiff fliegen kann (× Zeitraffer)
			float maxSpeed = MathF.Max(PlayerShip.MaxSpeed, coreSpeed) * 1.6f * warp;
			float want = coreSpeed * warp + gap.Length * 3f;
			float step = MathF.Min(MathF.Min(want, maxSpeed) * delta, gap.Length);
			if (gap.Length > 1e-4f) cur += gap.Normalized() * step;
			if (wantHeading is null && step > 0.02f && gap.Length > 0.5f) wantHeading = MathF.Atan2(-gap.X, -gap.Y);
		}
		float h = _player.Heading;
		if (wantHeading is { } wh) h = AimAssist.Turn(h, wh, _player.TurnRateNow * warp, delta);
		_spectateAtTarget = (target - cur).Length < 1f;
		_player.ShowThrust(!dockedNow && (moving || gap.Length > 1f));   // Runde 46h: Antriebsschweif auch im Befehlsstand
		_player.Position = new Vector3(cur.X, 0, cur.Y);
		_player.Heading = h;
		_player.Rotation = new Vector3(0f, h, 0f);   // gesperrt dreht PlayerShip.Step das Modell nicht mit (Kegel und Nase liefen auseinander)
		_sfx.SetThrust(0f);
	}

	/// <summary>
	/// X des Befehlsstands: <b>beendet den Befehl</b> und gibt die Steuerung zurück. Handytest („nach X denkt das Schiff, es hätte noch einen Befehl“):
	/// bis dahin pausierte X den Befehl nur (Runde 45) — er blieb im Core stehen, lief beim nächsten Andocken/Wechsel weiter, holte den Befehlsstand
	/// zurück und stand in Schiffsmenü/Flotte als „pausiert im Flug“. Jetzt: eine laufende Reise endet an der gezeigten Stelle, der Befehl wird
	/// abgebrochen (<see cref="SpaceSim.Core.Simulation.Commands.Cancel"/>, Ereignis <c>CommandEnded</c>), kein Autopilot-/Abbau-Rest bleibt.
	/// Angedockt öffnet danach das Dock-Menü.
	/// </summary>
	void ExitSpectate()
	{
		if (!_spectate) return;
		var u = _session.U;
		// läuft das Schiff gerade eine abstrakte Reise, hält es an Ort und Stelle an — die Person übernimmt dort die Steuerung
		if (PlayerData.Transit is not null)
		{
			SpaceSim.Core.Simulation.OrderMove.StopHere(u, PlayerData);
			// Selbsttest 223 (gemessen): X kurz nach dem Ablegen — die Reise endet am Andockpunkt, FinishTransit dockt dort an (Ankunft am Andockpunkt =
			// angedockt) und die Ansicht sprang ins Dock-Menü samt Dock-Kamera. Wer im Flug X drückt, will fliegen: wieder ablegen, kurze Schonfrist.
			if (PlayerData.DockedAt.Value != 0) { PlayerFleet.Undock(u, PlayerData); _player.GiveGrace(2f); }
			_player.Position = new Vector3(PlayerData.Position.X, 0, PlayerData.Position.Y);
		}
		bool had = PlayerData.Command is not null;
		_spectateHoldCmd = null;
		SetSpectate(false);   // zuerst: der CommandEnded-Fall (Befehl endet im Befehlsstand) meldet sonst zusätzlich „Befehl beendet“
		if (had) SpaceSim.Core.Simulation.Commands.Cancel(u, PlayerData, "X im Befehlsstand");
		CancelAutopilot();
		SetAutoMining(false, announce: false);
		_player.Velocity = Vector3.Zero;
		_hud.Toast(had ? "Befehl beendet — du steuerst." : "Steuerung zurück.", 4f);
	}

	/// <summary>Phase 12: Fernwechsel (Flotte, Besitz): in das gewählte eigene Schiff, dort wo es ist (Core: <see cref="PlayerFleet.SwitchRemote"/>).</summary>
	void SwitchRemote(ShipId id)
	{
		SyncPlayerData();
		bool ok = PlayerFleet.SwitchRemote(_session.U, id, out var message);
		_sfx.Play(ok ? SfxId.Dock : SfxId.Click);
		if (_reenter) EnterActiveShip();
		_hud.Toast(message, 3.5f);
	}

	/// <summary>Phase 12: Taxi gebucht — der Spieler sitzt schon im Schiff am Ziel; die Reisezeit vergeht im Zeitraffer, dann übernimmt die Ansicht.</summary>
	void OnTaxiBooked(bool ok, long ticks)
	{
		_sfx.Play(ok ? SfxId.Jump : SfxId.Click);
		if (!ok) return;
		long ran = _session.RunTicks(ticks);
		LastTaxiTicks = ran;
		_reenter = false;   // am Ziel steigt die Person aus, ohne ein Schiff zu übernehmen: die Ansicht folgt der zu-Fuß-Station
		EnterActiveShip();
		var u = _session.U;
		_hud.Toast($"Taxi angekommen ({ran / SimClock.TicksPerSecond:0} s Reise): Du stehst zu Fuß in {(u.Stations.TryGetValue(u.PlayerAtStation, out var st) ? st.Name : "?")} — im Hangar ein Schiff nehmen oder mieten.", 5f);
	}

	/// <summary>Phase 20: letzter Hinweis einer Versorgungspanik (Selbsttest).</summary>
	internal string? LastPanicMessage { get; private set; }
	/// <summary>Ausbau Punkt 16 (Selbsttest): letzte Erkundungsmeldung.</summary>
	internal string LastIntelMessage { get; private set; } = "";
	/// <summary>Phase 22: letzter Hinweis „Station aufgegeben …“ (für den Selbsttest).</summary>
	internal string? LastDepartureMessage { get; private set; }
	/// <summary>Letzte Meldung zu herrenlosen Schiffen (Notsignal, Aussteigen, Übernahme; Selbsttest).</summary>
	internal string LastDerelictMessage { get; private set; } = "";

	/// <summary>Modellrunde: <c>--model-shots-debris=…</c>, <c>--model-shots-lod=…</c>, <c>--model-shots-derelict=…</c> (Schlüssel durch Komma getrennt).</summary>
	static List<(string, string)> ModelShotExtras(string[] args)
	{
		var list = new List<(string, string)>();
		foreach (var kind in new[] { "debris", "lod", "derelict" })
			if (args.FirstOrDefault(a => a.StartsWith($"--model-shots-{kind}=")) is { } a)
				foreach (var k in a[$"--model-shots-{kind}=".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries)) list.Add((kind, k));
		return list;
	}
	/// <summary>Phase 24: letzter Gefechtshinweis im Spielersektor (Selbsttest).</summary>
	internal string? LastCombatMessage { get; private set; }
	/// <summary>Spielersperre: Ansehensverlust des letzten gemeldeten Verbrechens (Selbsttest).</summary>
	internal float LastCrimeToast { get; private set; }
	/// <summary>Phase 27: letzte Meldung des Flottenkampfs (Verstärkung, Zuflucht, Verfolgung, Geleit) — Selbsttest.</summary>
	internal string? LastFleetMessage { get; private set; }
	/// <summary>Phase 25: letzte Verlustmeldung des aktiven Schiffs (Selbsttest).</summary>
	internal string? LastLossMessage { get; private set; }
	int _dropSeq;
	/// <summary>Phase 24: gezeichnete Gefechtsschüsse (Selbsttest).</summary>
	internal int TestCombatShots => _combat.ShotsSeen;
	/// <summary>Runde 12: Bildschirmposition eines Weltpunkts (Selbsttest: Gegner nicht unter Warnflächen).</summary>
	internal Vector2 TestScreenOf(Vector3 world) => _cam.UnprojectPosition(world);
	/// <summary>Runde 11: Darstellung der Schüsse/Raketen (Selbsttest: Mündung des letzten Strahls bzw. der letzten Rakete).</summary>
	internal CombatView TestCombatView => _combat;
	/// <summary>Runde 11: Spielerschiff mit dem Bug an den nächsten abbaubaren Asteroiden setzen (Kontaktabbau), Automatik aus.</summary>
	internal void TestTouchNearestRock()
	{
		var u = _session.U;
		var sector = u.Sectors[u.PlayerSector];
		var rock = sector.Asteroids.Where(a => a.Minable).OrderBy(a => Vec2.Distance(a.Position, new Vec2(_player.Position.X, _player.Position.Z))).FirstOrDefault();
		if (rock is null) return;
		CancelAutopilot();
		if (_miner.Enabled) SetAutoMining(false);
		var pos = rock.Position + new Vec2(1f, 0f) * (rock.Radius + 1.5f);
		_player.Position = new Vector3(pos.X, 0, pos.Y);
		_player.Velocity = Vector3.Zero;
		_player.GiveGrace(5f);
		TestFace(rock.Position);
	}
	/// <summary>Phase 28: zuletzt gezeigte Raketen, letzte Kriegs-/Stationsmeldung, scharfes Stationsziel (Selbsttest).</summary>
	internal int TestMissilesShown => _combat.MissilesShown;
	internal IEnumerable<string> TestBayPlaces => _bayViews.Where(b => b != null).Select(b => b.Place);
	internal IEnumerable<string> TestBayDetails => _bayViews.Where(b => b != null).Select(b => b.Detail);
	internal IEnumerable<string> TestBayNames => _bayViews.Where(b => b != null).Select(b => b.Name);   // Runde 20
	internal int TestTargetStation => _targetStation?.Value ?? 0;
	internal void TestClearTarget() { _target = null; _targetStation = null; }
	internal string LastWarMessage { get; private set; } = "";
	/// <summary>Welle H (3): letzte Alarmmeldung einer eigenen Behörde (Selbsttest).</summary>
	internal string LastStationAlarm { get; private set; } = "";
	internal SpaceSim.Core.Model.StationId TestStationTarget => _fight.StationTarget;
	internal void TestArmStation() => ArmStationAttack();
	internal bool TestFireSlot(int slot) => FireWeapon(slot, quiet: true);
	internal string TestFightMessage => _fight.LastMessage;
	long _panicToastTick = -1;

	/// <summary>Für den Selbsttest: Dauer der letzten Taxifahrt in Ticks.</summary>
	internal long LastTaxiTicks { get; private set; }

	public override void _Notification(int what)
	{
		// Phase 28: Pause mitten im Nachholen — der Rest verfällt, die Regel wird zurückgesetzt, dann gespeichert
		if (_catchUp is { } pending && (what == NotificationWMCloseRequest || what == NotificationApplicationPaused)) FinishCatchUp(pending);
		if (_session != null && (what == NotificationWMCloseRequest || what == NotificationApplicationPaused)) SaveNow(manual: false);
		// Runde 12: Musik hält bei App-Pause an und läuft beim Fortsetzen weiter
		if (_music is not null && what == NotificationApplicationPaused) _music.SetPaused(true);
		if (_music is not null && what == NotificationApplicationResumed) _music.SetPaused(false);
		if (what == NotificationWMGoBackRequest && _hud is not null) BackRequested("Benachrichtigung");   // Runde 37b/37c
	}

	/// <summary>
	/// Ausbau Punkt 16b: Fraktionsnamen in einer Ereignis-Meldung maskieren, wenn der Spieler die Fraktion (oder Piratengruppe) nicht kennt —
	/// „eine unbekannte Fraktion“. Ohne beschränktes Wissen (Regel playerIntel aus, <c>Actor.Intel</c> null) bleibt der Text unverändert;
	/// die eigene Fraktion kennt der Spieler immer (<see cref="SpaceSim.Core.Intel.Knowledge.KnowsFaction"/>).
	/// </summary>
	string MaskUnknownFactions(string message)
	{
		var u = _session.U;
		if (message.Length == 0 || !SpaceSim.Core.Intel.Knowledge.Limited(u)) return message;
		foreach (var a in u.Actors.Values)
		{
			if (a.Name.Length == 0) continue;
			var f = new FactionId(a.Id.Value);
			if (!u.Factions.ContainsKey(f) && a.Kind != ActorKind.Outlaw) continue;   // nur Fraktionen und Piratengruppen, keine Einzelakteure
			if (SpaceSim.Core.Intel.Knowledge.KnowsFaction(u, f)) continue;
			message = message.Replace(a.Name, "eine unbekannte Fraktion");
		}
		return message;
	}

	/// <summary>Selbsttest: Schiff, dessen Greifer zuletzt beim Bergen zugepackt haben.</summary>
	public ShipId LastSalvageSnap { get; private set; }

	void OnSimEvent(SimEvent e)
	{
		if (JumpCloakEvent(e)) return;   // Sprungantrieb und Tarnfeld (Main.JumpCloak.cs)
		if (TowEvent(e)) return;   // Abschleppen (Main.Towing.cs)
		if (CounterEvent(e)) return;   // Raketenlenkung (Main.Guidance.cs)
		if (CarrierEvent(e)) return;   // Träger (Main.Carrier.cs)
		if (BuildEvent(e)) return;   // eigene Stationen (Main.Build.cs)
		if (FleetOpsEvent(e)) return;   // Flottenbefehle (Main.FleetOps.cs)
		if (WelleFEvent(e)) return;   // Welle F (Main.WelleF.cs)
		if (RescueEvent(e)) return;   // Tankerrettung (Main.Rescue.cs)
		if (WelleGEvent(e)) return;   // Welle G (Main.WelleG.cs)
		if (WelleIEvent(e)) return;   // Welle I (Main.WelleI.cs)
		if (WelleJEvent(e)) return;   // Welle J (Main.WelleJ.cs)
		SiteTransferEvent(e);   // Baustelle ohne Liegeplatz: Materialstrom bei Lieferungen (Main.SiteTransfer.cs)
		if (WelleLEvent(e)) return;   // Welle L (Main.WelleL.cs)
		if (ResearchExpansionEvent(e)) return;   // Ausbau Punkt 7: Frühzugang, Rückschritt (Main.ResearchExpansion.cs)
		if (WelleMEvent(e)) return;   // Welle M (Main.WelleM.cs)
		if (WelleNEvent(e)) return;   // Welle N (Main.WelleN.cs)
		if (WelleKEvent(e)) return;   // Welle K (Main.WelleK.cs)
		if (BanditSurgeEvent(e)) return;   // Banditenwelle (Main.BanditSurge.cs)
		if (UniverseEventEvent(e)) return;   // Universumsereignisse (Main.UniverseEvents.cs)
		if (WormholeEvent(e)) return;   // Wurmlöcher (Main.Wormholes.cs)
		if (PilotEvent(e)) return;   // Piloten: Rangwechsel (Main.Pilots.cs)
		if (CapitalEvent(e)) return;   // Welle E: Großkampfschiff-Aufträge (Main.Capital.cs)
		switch (e)
		{
			// Runde 12 (Handy-Test): nur Stationen im eigenen Sektor melden
			case StationBuilt b when _session.U.Stations.TryGetValue(b.Station, out var nb) && nb.Sector == _session.U.PlayerSector: _hud.Info($"Neue Station: {nb.Name}"); break;   // Runde 38a: Info (MessageRules)
			case ConstructionStarted cs when cs.Sector == _session.U.PlayerSector: _hud.Info($"Neue Baustelle: {_session.U.Stations[cs.Site].Name}"); break;
			// Phase 20: Versorgungspanik nach einem geschlossenen/zerstörten Tor (welt-weit sichtbar: die abgeschnittenen und die übrigen Sektoren reagieren)
			case SupplyPanicRaised sp when _session.U.Tick != _panicToastTick:   // je Tick ein Hinweis (eine Sperre löst oft mehrere Waren zugleich aus)
				_panicToastTick = _session.U.Tick;
				LastPanicMessage = SpaceSim.Core.Simulation.SupplyPanic.Describe(_session.U, sp); _hud.Info(LastPanicMessage, 4f); break;
			case EmergencyConstruction ec when _session.U.Stations.TryGetValue(ec.Site, out var es) && es.Sector == _session.U.PlayerSector: _hud.Info($"Notbau: {es.Name}"); break;
			case PlayerSold: _sales++; break;
			// Ausbau Punkt 16: Erkundung — neue Sektoren, Stationen, Fraktionen als kleiner Hinweis (Kauf meldet der Bildschirm selbst)
			case IntelDiscovered idc when idc.Source != "intel" && (idc.Visited > 0 || idc.Stations > 0 || idc.Factions > 0):
				LastIntelMessage = SpaceSim.Core.Intel.Knowledge.Text(_session.U, idc);
				if (LastIntelMessage.Length > 0) _hud.Info(LastIntelMessage, 3f);
				break;
			case MinerShot shot when shot.Sector == _session.U.PlayerSector: OnMinerShot(shot); break;
			case ContactMined cm when cm.Sector == _session.U.PlayerSector: OnContactMined(cm); break;
			case AnchorReleased ar when ar.Sector == _session.U.PlayerSector: OnAnchorReleased(ar); break;   // Phase 32
			case AnchorFired af when af.Ship == _session.U.PlayerShip: _anchorBrokeLeft = 0f; break;   // Runde 18: neues Ansetzen löscht den Rissgrund
			case AsteroidSplit split when split.Sector == _session.U.PlayerSector:   // Runde 12: Spaltbacken klappen
				if (split.Ship == _session.U.PlayerShip) _player.Visual?.SnapJaws(); else _view.SnapJaws(split.Ship);
				StartSplitEffect(split);   // Spalter: Strahl, Riss-Leuchten, danach Bersten (Spieler und NPC-Brecher)
				break;
			// Bergeschiff: Greiferarme (Jaw_*) packen beim Bergen zu — Spieler und NPC-Bergeschiffe im Spielersektor
			case WreckSalvaged ws when _session.U.Ships.TryGetValue(ws.Ship, out var wsShip) && wsShip.Sector == _session.U.PlayerSector:
				if (ws.Ship == _session.U.PlayerShip) _player.Visual?.SnapJaws(); else _view.SnapJaws(ws.Ship);
				LastSalvageSnap = ws.Ship;
				break;
			// Phase 24: NPC-Gefechte im Spielersektor — Schüsse als Strahlen, Beginn als Hinweis
			case ShotFired sf when sf.Sector == _session.U.PlayerSector:
				_fight.OnShot(_session.U, sf, Time.GetTicksMsec() / 1000.0);
				if (sf.Target == _session.U.PlayerShip && sf.Hit) { _hud.Flash(new Color(1f, 0.25f, 0.15f), 0.25f); _sfx.Play(SfxId.Hit); _sinceHit = 0f; }
				if (sf.Target == _session.U.PlayerShip) Danger("du wirst beschossen");
				_combat.Shot(sf.Shooter, sf.Slot, default, -1, sf.Target, null, null, sf.Type, sf.Hit, Time.GetTicksMsec() / 1000.0, sf.Shooter.Value * 37 + _combat.ShotsSeen * 53);
				// Fernkampf (AP 2): Funken, Schildschale und Randimpuls erst, wenn die Spitze des Strahls/der Leuchtspur das Ziel erreicht (die Simulation hat sofort entschieden)
				if (sf.Hit)
				{
					var sfe = sf;
					AtArrival(sf.Shooter, sf.Target, sf.Type, () =>
					{
						if (_session is null) return;
						if (_view.ShipPosition(sfe.Target) is { } hp) _fx.Burst(hp, sfe.Type == DamageType.Energy ? new Color(1f, 0.4f, 0.3f) : new Color(1f, 0.85f, 0.4f), World.GfxVariant.P.ImpactSparks, 5f * (World.GfxVariant.Enhanced ? 1.6f : 1f), 0.3f);   // A: 4 Funken
						if (sfe.ShieldDamage > 0f) _combat.ShieldHit(sfe.Shooter, sfe.Target, Time.GetTicksMsec() / 1000.0);   // Grafik-Varianten B/C: Schildsektor leuchtet
						if (ShipWorld(sfe.Target) is { } hw && sfe.Target != _session.U.PlayerShip) HitPulse(hw, sfe.ShieldDamage > 0f ? new Color(0.4f, 0.75f, 1f) : new Color(1f, 0.6f, 0.3f));
					});
				}
				break;
			// Phase 28: Stationsgeschütze, Schüsse auf Stationen, Raketen, Fall einer Station, Krieg und Frieden
			case StationShot sts when sts.Sector == _session.U.PlayerSector && _session.U.Stations.TryGetValue(sts.Station, out var sst):
				_fight.OnStationShot(_session.U, sts, Time.GetTicksMsec() / 1000.0);
				if (sts.Target == _session.U.PlayerShip) { Danger("Station feuert auf dich"); if (sts.Hit) { _hud.Flash(new Color(1f, 0.25f, 0.15f), 0.25f); _sfx.Play(SfxId.Hit); } }
				_combat.Shot(default, -1, sts.Station, sts.Gun, sts.Target, new Vector3(sst.Position.X, 0, sst.Position.Y), null, sts.Type, sts.Hit, Time.GetTicksMsec() / 1000.0, sts.Station.Value * 41 + _combat.ShotsSeen * 53);
				break;
			case ShotAtStation sas when sas.Sector == _session.U.PlayerSector && _session.U.Stations.TryGetValue(sas.Station, out var sast):
				_combat.Shot(sas.Shooter, sas.Slot, default, -1, default, null, new Vector3(sast.Position.X, 0, sast.Position.Y), sas.Type, sas.Hit, Time.GetTicksMsec() / 1000.0, sas.Shooter.Value * 37 + _combat.ShotsSeen * 53);
				if (sas.Hit) _fx.Burst(new Vector3(sast.Position.X, 0, sast.Position.Y), new Color(1f, 0.6f, 0.3f), 5, 6f, 0.3f);
				break;
			// Phase 31: Schüsse auf Tore, Torangriff, Ausfall und Wiederanlauf
			case ShotAtGate sag when sag.Sector == _session.U.PlayerSector && _session.U.Gates.TryGetValue(sag.Gate, out var sagt):
				_combat.Shot(sag.Shooter, sag.Slot, default, -1, default, null, new Vector3(sagt.Position.X, 0, sagt.Position.Y), sag.Type, sag.Hit, Time.GetTicksMsec() / 1000.0, sag.Shooter.Value * 37 + _combat.ShotsSeen * 53);
				if (sag.Hit) _fx.Burst(new Vector3(sagt.Position.X, 0, sagt.Position.Y), new Color(0.6f, 0.8f, 1f), 5, 6f, 0.3f);
				break;
			// Runde 14 (Handy-Test Kriegstest): der eigene Verband tritt erkennbar bei
			case CombatJoined cj when cj.Reason == "squadron" && _session.U.Ships.TryGetValue(cj.Ship, out var cjs) && cjs.IsPlayer && cjs.Id != _session.U.PlayerShip:
				if (Time.GetTicksMsec() / 1000.0 - _lastWingToast > 20.0) { _lastWingToast = Time.GetTicksMsec() / 1000.0; _hud.Toast("Dein Verband greift mit an.", 3f); }
				break;
			case GateAttacked ga:
				LastWarMessage = MaskUnknownFactions(ga.Message);   // Punkt 16b: unbekannte Fraktion nicht beim Namen nennen
				if (ga.Sector == _session.U.PlayerSector) _hud.Toast(LastWarMessage, 4f);
				break;
			case GateDisabled gd:
				LastWarMessage = MaskUnknownFactions(gd.Message);
				if (_session.U.Gates.TryGetValue(gd.Gate, out var gdg) && (gdg.Sector == _session.U.PlayerSector || _session.U.Gates[gdg.Target].Sector == _session.U.PlayerSector)) _hud.Alert(LastWarMessage, 8f);
				else _hud.Toast(LastWarMessage, 4f);
				break;
			case GateRestored gr:
				LastWarMessage = MaskUnknownFactions(gr.Message);
				// Runde 17 (Handy-Test: Wiederanlauf-Meldung nicht gesehen): im eigenen Sektor als Meldung wie der Ausfall, sonst Hinweis
				if (_session.U.Gates.TryGetValue(gr.Gate, out var grg) && (grg.Sector == _session.U.PlayerSector || _session.U.Gates[grg.Target].Sector == _session.U.PlayerSector)) _hud.Alert(LastWarMessage, 6f);
				else _hud.Toast(LastWarMessage, 4f);
				break;
			case MissileLaunched ml when ml.Sector == _session.U.PlayerSector:
				_sfx.Play(SfxId.Zap);
				if (ml.Target == _session.U.PlayerShip) Danger(SpaceSim.Core.Flight.LongRangeView.MissileWarning(ml.FlightTicks * SpaceSim.Core.Simulation.SimClock.TickInterval));   // Fernkampf (AP 2): „Rakete in n s“
				break;
			case MissileResolved mr when mr.Sector == _session.U.PlayerSector && mr.Outcome == "hit":
				if (mr.TargetStation.Value != 0 && _session.U.Stations.TryGetValue(mr.TargetStation, out var mst)) _fx.Burst(new Vector3(mst.Position.X, 0, mst.Position.Y), new Color(1f, 0.5f, 0.6f), 10, 8f, 0.4f);
				else if (_view.ShipPosition(mr.Target) is { } mp) _fx.Burst(mp, new Color(1f, 0.5f, 0.6f), 10, 8f, 0.4f);
				if (mr.Target == _session.U.PlayerShip) { _hud.Flash(new Color(1f, 0.3f, 0.4f), 0.3f); _sfx.Play(SfxId.Hit); }
				break;
			case StationFell fell:
				LastWarMessage = MaskUnknownFactions(fell.How switch   // Punkt 16b: angreifende Fraktion ggf. maskieren
				{
					"destroyed" => $"{fell.Name} wurde zerstört.",
					"captured" => $"{fell.Name} wurde erobert.",
					// Kapitulation (docs/KAMPF.md): die Station gibt auf — Besitz beim Angreifer, das Gefecht endet
					"capitulated" when fell.Attacker == _session.U.PlayerActor => $"{fell.Name} kapituliert — die Station gehört jetzt dir. Andocken möglich.",
					"capitulated" => $"{fell.Name} kapituliert vor {_session.U.ActorName(fell.Attacker)}.",
					_ => $"{fell.Name} ist ausgeschaltet.",
				});
				if (fell.How == "capitulated" && _fight.StationTarget == fell.Station) { _fight.ArmStation(default); _fight.AutoFire = false; }
				if (fell.Sector == _session.U.PlayerSector) _hud.Alert(LastWarMessage, 6f); else _hud.Info(LastWarMessage, 3f);
				break;
			// Wirtschaftsstationen halten stand (docs/KAMPF.md): Alarm und Notschild — im eigenen Sektor als Meldung, eigene Stationen auch anderswo als Hinweis
			case StationAlarmRaised al:
				var alMsg = MaskUnknownFactions(al.Message);   // Punkt 16b
				// Welle H (3): eine eigene Behörde wird belagert — wichtige Meldung mit Ort, auch aus anderen Sektoren
				if (al.Owner == _session.U.PlayerActor && _session.U.Stations.TryGetValue(al.Station, out var alSt) && SpaceSim.Core.Combat.PlayerStationAlarm.Covers(_session.U, alSt)) { LastStationAlarm = alMsg; _hud.Alert(alMsg, 8f); }
				else if (al.Sector == _session.U.PlayerSector) _hud.Toast(alMsg, 5f);
				else if (al.Owner == _session.U.PlayerActor) _hud.Info(alMsg, 4f);
				break;
			case StationEmergencyShield es when es.Raised && es.Sector == _session.U.PlayerSector:
				_hud.Toast(MaskUnknownFactions(es.Message), 4f);   // Punkt 16b
				if (_session.U.Stations.TryGetValue(es.Station, out var esSt)) _fx.Burst(new Vector3(esSt.Position.X, 0, esSt.Position.Y), new Color(0.5f, 0.8f, 1f), 24, 12f, 0.6f);
				break;
			case StationCapitulationRolled cr when !cr.Capitulated && cr.Taker == _session.U.PlayerActor:
				_hud.Info($"{cr.Name} hält stand (Kapitulation {cr.Chance * 100f:0} % verfehlt) — bei Hülle 0 wird sie zerstört.", 4f);
				break;
			// Ausgleich (Punkt 2): Regierungsunterhalt nicht bezahlt — die Station ruht statt Schulden zu machen
			case PlayerGovernmentUnpaidChanged gu:
				if (gu.Unpaid) _hud.Alert($"{gu.Name}: Unterhalt nicht bezahlt — außer Betrieb (kein Einfluss, keine Sperren, kein Gericht). Mehr unter „Meine Fraktion“.", 8f);
				else _hud.Info($"{gu.Name}: Unterhalt wieder bezahlt — wieder in Betrieb.", 4f);
				break;
			case PlayerGovernmentRested gr:   // Welle C: Behörde ruht / läuft wieder
				_hud.Info(gr.Dormant ? $"{gr.Name} ruht — kein Unterhalt, kein Einfluss." : $"{gr.Name} wieder angeschaltet.", 4f);
				break;
			case SeatRelocated seat:
				_hud.Info(MaskUnknownFactions($"{_session.U.ActorName((ActorId)seat.Faction)} verlegt ihren Sitz nach {(_session.U.Sectors.TryGetValue(seat.Sector, out var seatSec) ? seatSec.Name : "?")}."), 4f);   // Punkt 16b
				break;
			case WarDeclared wd: LastWarMessage = MaskUnknownFactions(wd.Message); _hud.Alert(LastWarMessage, 8f); _music.Sting("sting_war", Now); break;   // Punkt 16b
			case PeaceConcluded pc: LastWarMessage = MaskUnknownFactions(pc.Message); _hud.Alert(LastWarMessage, 6f); _music.Sting("sting_peace", Now); break;   // Punkt 16b
			case BountyEarned be when be.Hunter == _session.U.PlayerActor: _music.Sting("sting_victory", Now); break;   // Runde 12: Signale
			case EncounterStarted siege when siege.Cause == EncounterCause.Siege && siege.Sector == _session.U.PlayerSector:
				LastCombatMessage = MaskUnknownFactions(siege.Message); _hud.Toast(LastCombatMessage, 4f); break;   // Punkt 16b
			// Gerätetest Phase 28: Überfall auf dich — das angreifende Schiff wird Ziel, Hinweis auf Dauerfeuer/Zielhilfe
			case EncounterStarted raid when raid.Cause == EncounterCause.Raid && raid.Defender == _session.U.PlayerShip:
				TakeShipTarget(raid.Attacker);   // Runde 21: räumt Tor-/Stationswahl samt Angriff ab
				LastCombatMessage = MaskUnknownFactions($"Überfall! Ziel gewählt: {(_session.U.Ships.TryGetValue(raid.Attacker, out var ra) ? SpaceSim.Core.Combat.PlayerCombat.Describe(_session.U, ra) : "Kaperschiff")} — " + (_session.U.Rules.SimpleCombat ? "Feuern oder per Funk verhandeln." : (_fight.AutoFire ? "Dauerfeuer läuft." : "„Dauerfeuer“ an?") + " Ausrichten mit ◀ ▶."));   // Runde 22: je nach Zustand; Punkt 16b: Fraktion ggf. maskiert
				Danger("Überfall", LastCombatMessage, 8f);
				break;
			// Ausbau Punkt 6: Fehden, Vermittlung, Regierungskrise — mit dir als Hinweis, sonst Info; unbekannte Fraktionen maskiert (Punkt 16b)
			case FeudStarted fs:
				if (_session.U.IsPlayerFaction(fs.A) || _session.U.IsPlayerFaction(fs.B)) _hud.Toast(MaskUnknownFactions(fs.Message), 5f); else _hud.Info(MaskUnknownFactions(fs.Message), 3f);
				break;
			case FeudEnded fe:
				if (_session.U.IsPlayerFaction(fe.A) || _session.U.IsPlayerFaction(fe.B)) _hud.Toast(MaskUnknownFactions(fe.Message), 4f); else _hud.Info(MaskUnknownFactions(fe.Message), 3f);
				break;
			case MediationConcluded mc when !_session.U.IsPlayerFaction(mc.Mediator):
				_hud.Info(MaskUnknownFactions(mc.Message), 3f);
				break;
			case GovernmentCrisisChanged gc:
				_hud.Info(MaskUnknownFactions(gc.Message), 4f);
				break;
			case EncounterStarted arrest when arrest.Cause == EncounterCause.Arrest:
				LastCombatMessage = MaskUnknownFactions(arrest.Message); Danger("Polizei greift an", LastCombatMessage, 8f); break;   // Punkt 16b
			case EncounterStarted es when es.Sector == _session.U.PlayerSector:
				LastCombatMessage = MaskUnknownFactions(es.Cause == EncounterCause.Assault ? es.Message   // Punkt 16b
					: SpaceSim.Core.Combat.CombatInfo.StartToast(_session.U, es.Cause, _session.U.Fights.Of(es.Attacker)?.RaiderOwner ?? default));
				// Runde 38a: fremdes Gefecht im Sektor = Info; dein eigenes (z. B. Angriff) wichtig
				if (SpaceSim.Core.Ui.MessageRules.InMyFight(_session.U, es.Encounter)) _hud.Toast(LastCombatMessage, 4f); else _hud.Info(LastCombatMessage, 3f);
				break;
			// Phase 22: Station im Spielersektor aufgegeben — Grund (pleite / länger nicht rentabel) im Text
			case StationDeparted mine when _docked is { } dk && mine.Station == dk:
				_lostStationMessage = (SpaceSim.Core.Simulation.Departures.StationToast(mine) ?? "Die Station wurde aufgegeben.") + " Du bist abgedockt und wieder im Flug.";
				break;
			// Grafik-Varianten B/C: zerstörtes Schiff im Spielersektor explodiert sichtbar (A: wie bisher ohne Effekt)
			case ShipDeparted sdx when World.GfxVariant.P.ShipExplosion && sdx.Reason == SpaceSim.Core.Model.DepartureReason.Destroyed && sdx.Sector == _session.U.PlayerSector && sdx.Ship != _session.U.PlayerShip && _view.ShipPosition(sdx.Ship) is { } xp:
				_fx.Explosion(xp, ShipHalfLength(sdx.Ship) / World.ShipModels.BaseHalfLength);
				_sfx.Play(SfxId.Explosion);
				break;
			case StationDeparted sd when sd.Sector == _session.U.PlayerSector && SpaceSim.Core.Simulation.Departures.StationToast(sd) is { } departed:
				LastDepartureMessage = departed; _hud.Info(departed, 3.5f); break;
			case ActiveShipChanged changed: OnActiveShipChanged(changed); break;
			// Herrenlose Schiffe: Notsignal (Zufallsereignis, überall), Aussteigen der Besatzung im Spielersektor, Übernahme
			case SpaceSim.Core.Simulation.DerelictCreated dc when dc.Cause != "abandoned" || dc.Sector == _session.U.PlayerSector:
				LastDerelictMessage = dc.Message; if (dc.Cause == "abandoned") _hud.Info(dc.Message, 4f); else _hud.Toast(dc.Message, 5f); break;
			case SpaceSim.Core.Simulation.DerelictClaimed claimed: LastDerelictMessage = claimed.Message; _hud.Toast(claimed.Message, 4f); break;
			// Runde 45 (Befehlsstand): — der Befehlsstand wird von der Benutzereingabe ausgelöst (CcFleet.Given, Hangar-Aktionen in Main),
			// nicht vom Core-Bus: dieselben Befehle laufen auch in Prüfläufen (NPC/Tests geben Befehle)
			case SpaceSim.Core.Events.CommandEnded ce when ce.Ship == _session.U.PlayerShip && _spectate:
				SetSpectate(false); _hud.Toast("Befehl beendet — du hast die Steuerung.", 3.5f); break;
			// Phase 25: Verlust des aktiven Schiffs — Explosion, Meldung; die Ansicht setzt im nächsten Frame in das neue Schiff um (EnterActiveShip)
			case PlayerShipLost lost when Sting("sting_loss"):
				if (World.GfxVariant.Enhanced) _fx.Explosion(_player.Position, 1.5f);   // Grafik-Varianten B/C: Blitz und Druckwelle
				else _fx.Burst(_player.Position, new Color(1f, 0.5f, 0.2f), 60, 28f, 1.2f);
				_sfx.Play(SfxId.Explosion);
				Danger("Schiff verloren", lost.Message, 10f, sticky: true);   // Gerätetest Phase 28: bleibt über dem Dock-Menü, bis angetippt
				LastLossMessage = lost.Message;
				_reenter = true;
				break;
			case CargoDropped drop when drop.Sector == _session.U.PlayerSector && !_session.U.Rules.DamageActive: CombatController.SpawnDrops(_chunks, drop, _dropSeq++); break;
			case EncounterEnded end when end.Sector == _session.U.PlayerSector && end.Cause == EncounterCause.Assault:
				LastCombatMessage = MaskUnknownFactions(end.Message); _hud.Toast(LastCombatMessage, 4f); break;   // Punkt 16b
			// Phase 11: Vorwarnung, Ausgang von Überfall/Kontrolle, Überfälle in deinem Sektor, Verbrechen
			case EncounterWarning w when w.Target == _session.U.PlayerShip:
				// Runde 15/16: schon in der Warnphase Ziel (Kamera, Randpfeil) — auch wenn das Warnsignal gerade gesperrt ist (vorher hing alles am Signal);
				// ein laufendes Gefechtsziel bleibt
				if (w.Kind == EncounterKind.Raid && w.Source.Value != 0) { if (_fight.Target.Value == 0) TakeShipTarget(w.Source); _pendingTargeted = (w.Source, w.DueTick); }
				Sting("sting_warning");
				if (_session.U.Rules.SimpleCombat)
				{
					// Stufe A (simpleCombat): Funkmeldung ohne Countdown (Sekundenangaben entfernt), Ergeben/Zahlen über den Funk
					string fm = MaskUnknownFactions(StripCountdown(w.Message));
					_sfx.Play(SfxId.Click); Danger("Funk", fm, WarnSeconds(w.DueTick)); LastSecurityMessage = fm;
					break;
				}
				_sfx.Play(SfxId.Click); Danger("Überfall droht", MaskUnknownFactions(w.Message), WarnSeconds(w.DueTick)); LastSecurityMessage = MaskUnknownFactions(w.Message);   // Punkt 16b
				StartCountdown(w.DueTick); break;
			case HeatLockChanged hl when hl.Ship == _session.U.PlayerShip:
				if (hl.Locked) Danger("Überhitzt", SpaceSim.Core.Combat.Heat.Warning(_session.U, PlayerData));
				else _hud.Toast("Abgekühlt — Waffen wieder frei.", 3f);
				break;
			case FireStarted fs when fs.Ship == _session.U.PlayerShip: Danger("Brand an Bord", SpaceSim.Core.Combat.DamageInfo.FireWarning(_session.U, PlayerData) ?? "Brand an Bord"); break;
			case EncounterEscaped x when x.Target == _session.U.PlayerShip:
				LastSecurityMessage = MaskUnknownFactions(x.Message); _hud.Toast(LastSecurityMessage, 4f);   // Punkt 16b
				// Runde 41 (A2): Warnung aufgehoben (z. B. Waffenstillstand) — die stehende Warnmeldung im Alert sofort entfernen
				if (_warnShown is not null && _hud.TestAlert == _warnShown) { _hud.HideAlert(); _warnText = null; }
				break;
			case RaidResolved rr when rr.Player: LastSecurityMessage = MaskUnknownFactions(rr.Message); _hud.Alert(LastSecurityMessage, 8f); break;   // Punkt 16b
			case RaidResolved rn when rn.Sector == _session.U.PlayerSector:
				_hud.Info($"Hier im Sektor: {MaskUnknownFactions(rn.Message)}", 3f); break;   // Runde 38a: fremder Überfall = Info; Punkt 16b   // Runde 4: welches Schiff (vorher klang es mitten im Stationsangriff nach dem eigenen Gefecht)
			case RaiderIntercepted ri when ri.Sector == _session.U.PlayerSector:
				_hud.Info(ri.PoliceWon ? (ri.RaiderDestroyed ? "Polizei hat ein Kaperschiff zerstört" : "Polizei vertreibt ein Kaperschiff") : "Ein Kaperschiff entkommt der Polizei", 3f); break;
			case PlayerIntercepted pi: LastSecurityMessage = MaskUnknownFactions(pi.Message); _hud.Toast(LastSecurityMessage, 6f); break;   // Punkt 16b
			// Phase 27: Flottenkampf — Ergeben, Polizeigefecht, Verstärkung, Zuflucht, Verfolgung, Geleit im Spielersektor
			case PlayerSurrendered ps: LastSecurityMessage = MaskUnknownFactions(ps.Message); _hud.Alert(LastSecurityMessage, 6f); break;   // Punkt 16b
			// Runde 6: Rückzug aus der eigenen Belagerung bzw. ihr Ende — Angriff in der Zielkarte beenden, Dauerfeuer aus, Meldung
			case SiegeWithdrawn sw when sw.Player == _session.U.PlayerShip:
				_fight.ArmStation(default); _fight.AutoFire = false;
				// Runde 7: Sieg als Meldung (ersetzt „… ist ausgeschaltet“ um den Verband); Rückzug als Hinweis — eine danach folgende Fahndungswarnung (Meldung)
				// überdeckt ihn dann nicht, der Hinweis rückt unter sie
				LastCombatMessage = MaskUnknownFactions(sw.Message);   // Punkt 16b
				if (sw.Won) _hud.Alert(LastCombatMessage, 6f); else _hud.Toast(LastCombatMessage, 6f);
				break;
			case EncounterEnded se when se.Cause == EncounterCause.Siege && se.Sector == _session.U.PlayerSector:
				if (_fight.AtStation && _session.U.Stations.TryGetValue(_fight.StationTarget, out var downSt) && SpaceSim.Core.Combat.StationCombat.IsDown(_session.U, downSt))
				{ _fight.ArmStation(default); _fight.AutoFire = false; }
				if (_fight.AtGate && _session.U.Gates.TryGetValue(_fight.GateTarget, out var downG) && SpaceSim.Core.Combat.GateCombat.IsDown(_session.U, downG))
				{ _fight.ArmGate(default); _fight.AutoFire = false; }
				LastCombatMessage = MaskUnknownFactions(se.Message); _hud.Toast(LastCombatMessage, 4f); break;   // Punkt 16b
			case EncounterEnded ae when ae.Cause == EncounterCause.Arrest: LastCombatMessage = MaskUnknownFactions(ae.Message); _hud.Alert(LastCombatMessage, 6f); break;   // Punkt 16b
			case CombatJoined or RefugeReached or PursuitStarted or EscortAssigned or ForceSquadron when SpaceSim.Core.Combat.FleetInfo.Toast(_session.U, e) is { } ft0:
				var ft = MaskUnknownFactions(ft0);   // Punkt 16b
				// Runde 38a (Handy-Abschlusstest z1/z2): fremde Flucht/Verstärkung/Verfolgung nur als Info; groß nur, was dich oder dein Gefecht betrifft
				if (SpaceSim.Core.Ui.MessageRules.FleetWeight(_session.U, e) == SpaceSim.Core.Ui.MessageWeight.Important) _hud.Toast(ft, 3.5f); else _hud.Info(ft, 3f);
				LastFleetMessage = ft; break;
			// Runde 38a (Handy-Abschlusstest k7: der zweite Gegner verschwand ohne Meldung): jeder Ausgang eines Gegners in deinem Gefecht
			case CombatExited cx when SpaceSim.Core.Ui.MessageRules.EnemyExit(_session.U, cx) is { } exitMsg0:
				var exitMsg = MaskUnknownFactions(exitMsg0);   // Punkt 16b
				_hud.Toast(exitMsg, 3.5f); LastCombatMessage = exitMsg; LastEnemyExit = exitMsg; break;
			case CrimeReported cr when cr.Actor == _session.U.PlayerActor:
				// Spielersperre: spürbarer Ansehensverlust steht mit im Hinweis (Sperren folgen der Beziehung); Punkt 16b: Fraktion ggf. maskiert
				_hud.Toast(MaskUnknownFactions($"Fahndung bei {(_session.U.Factions.TryGetValue(cr.Faction, out var cf) ? cf.Name : "?")}: {SecurityNames.WantedLevel(cr.Level)} ({SecurityNames.Crime(cr.Crime)})"
					+ (cr.StandingLoss >= 0.01f ? $" · Beziehung −{SpaceSim.Core.Simulation.CrimeStanding.Num(cr.StandingLoss)}" : "")), 4.5f);
				LastCrimeToast = cr.StandingLoss; break;
		}
	}

	// ───────── Frame ─────────

	/// <summary>Phase 28: laufendes Offline-Nachholen (null = keins). Bis es fertig ist, läuft nur das Nachholen; danach wird die Sitzung angehängt.</summary>
	CatchUpJob? _catchUp;

	/// <summary>Ein Bild Nachholen: Ticks bis etwa <paramref name="budgetMs"/> Millisekunden, Fortschritt anzeigen; fertig → Sitzung anhängen.</summary>
	void StepCatchUp(CatchUpJob job, double budgetMs = 80)   // Runde 14 (Handy-Test: 38 s Nachholen): Ladebild, darf langsamer zeichnen — mehr Ticks je Bild
	{
		var sw = System.Diagnostics.Stopwatch.StartNew();
		while (!job.Done && sw.Elapsed.TotalMilliseconds < budgetMs) job.Step(_session.Runner, 25);
		_hud.ShowLoading($"Spielzeit wird nachgeholt … {job.Progress * 100f:0} %", job.Progress);
		if (!job.Done) return;
		FinishCatchUp(job);
	}

	void FinishCatchUp(CatchUpJob job)
	{
		job.Finish();
		_catchUp = null;
		_hud.HideLoading();
		AttachSession();
		var result = job.Result;
		if (result.TicksRun > 0)
			_hud.Toast($"Willkommen zurück – {result.TicksRun / SimClock.TicksPerSecond / 60} Min Spielzeit nachgeholt{(result.Capped ? " (gedeckelt)" : "")}", 4f);
	}

	/// <summary>Runde 44: Zeitraffer-Faktor und Teilschritt des eigenen Autopilot-Flugs.</summary>
	const float WarpFactor = 10f, WarpSubstep = 1f / 30f;
	/// <summary>Runde 45: angedockt dreht die Ansicht mit diesem Tempo um die Station (Grad je Sekunde) — Hintergrund des rechts liegenden Dock-Menüs.
	/// Rein darstellerisch: der Orbit-Zustand (Yaw/Neigung/Abstand, Selbsttest und Geräteeinstellungen) bleibt unberührt.</summary>
	const float DockOrbitDegPerSec = 5f;
	/// <summary>Runde 46g: angedockt Seitenansicht der Station (Grad über der Ebene).</summary>
	const float DockViewPitchDeg = 12f;
	/// <summary>Runde 45: laufende Anzeige-Drehung des Kamera-Offsets im Angedockt-Zustand (Grad), 0 im Flug.</summary>
	float _dockRot;
	int _lastFlightSteps = 1;
	/// <summary>Selbsttest: Zahl der Flug-Teilschritte im letzten Bild (1 = Echtzeit).</summary>
	internal int TestFlightSteps => _lastFlightSteps;
	/// <summary>
	/// Runde 44g: der eigene Flug läuft im Zeitraffer immer (manuell, Autopilot, Auto-Mining, Abbau) — nicht angedockt, ohne offenes Menü, nicht im Übergang
	/// und nicht im Gefecht bzw. bei angekündigtem Überfall (Schüsse, Zielhilfe und Dauerfeuer laufen im Bildtakt; ×10-Flug mit ×1-Feuer wäre schief).
	/// </summary>
	bool WarpFlightAllowed(bool frozen)
	{
		if (!_fast || frozen || _transition) return false;
		var u = _session.U;
		if (u.Fights.IsEngaged(u.PlayerShip)) return false;
		foreach (var p in u.PendingEncounters) if (p.Target == u.PlayerShip) return false;
		return true;
	}

	public override void _Process(double deltaD)
	{
		if (_catchUp is { } catchUp) { StepCatchUp(catchUp); return; }
		if (_startMenu) { StartMenuCamera((float)deltaD); return; }   // Runde 45: Hauptmenü ohne laufende Welt — nichts tickt; UI-Umbau: die ruhende Welt dreht sich langsam hinter dem Startbildschirm
		float delta = (float)deltaD;
		if (TestFrameJitter) delta *= (Engine.GetProcessFrames() % 3) switch { 0 => 0.5f, 1 => 1.6f, _ => 0.9f };   // Selbsttest: ungleichmäßige Bildzeiten wie am Handy
		if (_reenter)
		{
			EnterActiveShip();   // Phase 12: aktives Schiff liegt woanders (Fernwechsel, Taxi, Leihschiff)
			if (_pendingHangarMenu is { } hid && _session.U.Ships.ContainsKey(hid) && _session.U.PlayerShip == hid) { _pendingHangarMenu = null; _hud.ShipMenu.Current = SpaceAdventure.Ui.Screens.ShipMenuScreen.Tab.Hangar; OpenShipMenu(hid); }
		}
		_jumpCooldown = Mathf.Max(0f, _jumpCooldown - delta);
		_splitReload = Mathf.Max(0f, _splitReload - delta);
		_hitFlash = Mathf.Max(0f, _hitFlash - delta);
		_anchorBrokeLeft = Mathf.Max(0f, _anchorBrokeLeft - delta);   // Runde 18

		_session.Advance(delta, _fast ? 10f : 1f);
		// Runde 37c (Prüfung M1): die angedockte Station kann verschwinden (pleite, aufgegeben, zerstört) — dann zurück in den Flug, mit Meldung (sonst blieb
		// _docked stehen und ShowBase/ShowDockMenu zeigten nichts)
		if (_docked is { } dockedId && !_session.U.Stations.ContainsKey(dockedId)) ForcedUndock(_lostStationMessage ?? "Die Station, an der du angedockt warst, gibt es nicht mehr — du bist wieder im Flug.");
		if (_view.NeedsRebuild(_session.U)) { _view.Rebuild(_session.U); _mining.ResetNpc(); _combat.Reset(); _chunks.Clear(); _mineTarget = null; _anchors.Clear(); }
		_view.SyncAsteroids(_session.U, delta);
		_view.SyncWrecks(_session.U);   // Phase 26: Wracks und Frachtbehälter
		_view.TumbleWrecks(delta);   // Modellrunde: Wracks treiben langsam drehend
		_view.SyncWormholes(_session.U, _cam.GlobalPosition);   // Wurmlöcher: instabile kommen und gehen
		GateSparks(delta);   // Phase 31: beschädigte Tore sprühen Funken
		_view.SyncStations(_session.U);   // Runde 8: Besitzerfarbe und Zustand der Stationsmodelle
		_missions.Sync(_session.U, delta);   // Runde 41: Leuchtfeuer der Missionsziele im Sektor
		HelpTick(delta);   // Hilfe und Tutorial: Kontexthinweise und Tutorialschritte (Main.Help.cs)
		UpkeepWarnTick(delta);   // Welle C: Vorwarnung Regierungsunterhalt (Main.WelleC.cs)
		UpdateJumpCloak(delta);   // Sprungantrieb: Ladeleuchten, Stillhalten; Tarnfeld: Durchsichtigkeit

		// Phase 26: keine Gratis-Regeneration der Hülle mehr (Reparatur nur über den Dienst „repair“); ohne Schadensmodell wie bisher
		_sinceHit += delta;
		if (!_session.U.Rules.DamageActive && _sinceHit > 5f && PlayerData.Hull < PlayerData.MaxHull && !_session.U.Fights.IsEngaged(PlayerData.Id)) PlayerData.Hull = Mathf.Min(PlayerData.MaxHull, PlayerData.Hull + 3f * delta);

		bool frozen = _hud.AnyModalOpen || _docked != null || _spectate;   // Runde 45: im Befehlsstand ist die Handsteuerung gesperrt (Kamera frei)
		// Runde 44 (größere Sektoren): Zeitraffer auch für den eigenen Flug — seit 44g immer, nicht nur mit Autopilot (Nutzerwunsch „Zeitraffer auch immer für
		// Spieler“): manueller Flug, Auto-Mining mit Anflug, Kontaktabbau, Anker, Traktor und Brocken laufen in Teilschritten (≤ 1/30 s, Kollision, Tore,
		// Eingaben, Abbau je Teilschritt), so schnell wie die Simulation (×10). Gefahr, Warnung und Andocken schalten den Zeitraffer wie bisher ab; im Gefecht
		// (und bei angekündigtem Überfall) bleibt der eigene Flug in Echtzeit, weil Schüsse, Zielhilfe und Dauerfeuer im Bildtakt laufen.
		var flightU = _session.U;
		bool warpFlight = WarpFlightAllowed(frozen);
		int flightSteps = warpFlight ? Mathf.Clamp(Mathf.CeilToInt(delta * WarpFactor / WarpSubstep), 1, 40) : 1;
		float flightDt = warpFlight ? delta * WarpFactor / flightSteps : delta;
		_lastFlightSteps = flightSteps;
		var flightSector = flightU.PlayerSector;
		_mineFire = false; _mineAim = null;
		for (int fs = 0; fs < flightSteps; fs++)
		{
		// angedockt, Sprung, Übergang, Menü, Gefahr oder Zeitraffer aus: der Rest des Bilds verfällt
		if (fs > 0 && (!WarpFlightAllowed(_hud.AnyModalOpen || _docked != null) || _reenter || flightU.PlayerSector != flightSector || _session.U != flightU)) break;
		float dt = flightDt;
		_miningStep = _miner.Enabled && !frozen
			? _miner.Step(_session.U, _chunks, PlayerData, new Vec2(_player.Position.X, _player.Position.Z))
			: null;
		// Reglertasten (W/X) wirken in Echtzeit — einmal je Bild; Wenden und Schub wirken je Teilschritt
		var (dir, throttle, speedScale, turn) = frozen || _placeType is not null ? (Vector2.Zero, 0f, 1f, 0f) : ReadSteering(fs == 0 ? delta : 0f);   // eigene Stationen: beim Platzieren hält das Schiff
		// Gerätetest Phase 28: Zielhilfe „Ziel folgen“ — ohne Wendetaste, ohne Autopilot/Auto-Mining dreht die Nase mit der Drehrate des Schiffs zum gewählten Feind
		// (Core-Regel AimAssist.Turn); Schub bleibt beim Regler und zeigt dann in die neue Blickrichtung
		if (!frozen && turn == 0f && _aimAssist && !_autopilot && !_miner.Enabled && AimTarget() is { } aimAt)
		{
			float h = AimAssist.Turn(_player.Heading, AimAssist.Bearing(new Vec2(_player.Position.X, _player.Position.Z), aimAt), _player.TurnRateNow, dt);
			_player.Heading = h;
			if (throttle != 0f) dir = new Vector2(-Mathf.Sin(h), -Mathf.Cos(h));
		}
		_player.Locked = _docked != null || _transition || _spectate;
		bool hold = _miner.Enabled && _miningStep is { Nav: null, Waypoint: null };   // Automatik arbeitet an Ort und Stelle
		// Treibstoff (Phase 4c): leerer Tank deckelt das Tempo (Notantrieb), die geflogene Strecke wird abgebucht
		float fuelCap = PlayerFuel.ThrottleCap(_session.U, PlayerData);
		var before = _player.Position;
		AnchorPin(throttle, turn, frozen);   // Phase 32: Verankerung hält das Schiff am Fels, Schub/Wenden reißt sie
		// Phase 23: Stellung „Antrieb“ hebt das Höchsttempo (Core-Regel ShipSystems.SpeedFactor)
		float engine = SpaceSim.Core.Combat.ShipSystems.SpeedFactor(_session.U, PlayerData);
		_player.Step(dt, turn, dir, throttle, speedScale * fuelCap * engine * TowSpeedFactor(), _view, brake: hold);   // Abschleppen: Last bremst (Main.Towing.cs)
		SyncRescueSpeed();   // Tankerrettung: Tanken braucht Stillstand (Main.Rescue.cs)
		StepTowing(dt);
		if (!_player.Locked)
		{
			PlayerFuel.ConsumeFlown(_session.U, PlayerData, new Vector2(_player.Position.X - before.X, _player.Position.Z - before.Z).Length());
			if (_player.Thrusting) SpaceSim.Core.Combat.Heat.AddThrust(_session.U, PlayerData, Mathf.Abs(throttle), dt);   // Hitze: Schub wärmt (Schalter aus: nichts)
			if (fuelCap >= 1f && PlayerFuel.ThrottleCap(_session.U, PlayerData) < 1f)
				_hud.Toast("Tank leer – Notantrieb. Notruf im Menü oder zur nächsten Tankstelle schleichen.", 5f);
		}
		_sfx.SetThrust(_player.Thrusting ? Mathf.Clamp(Mathf.Abs(throttle), 0.3f, 1f) : 0f);

		if (!frozen) CheckGates();
		// Abbau je Teilschritt (Kontakt, Anker, Laser-Automatik, Brocken, Traktor) — im Sprung-Teilschritt nicht mehr (anderer Sektor)
		if (flightU.PlayerSector == flightSector && _session.U == flightU) StepMining(dt, frozen, fs == 0);
		}
		_hud.Flight.SetSteeringVisible(!_spectate);   // Runde 46: im Befehlsstand statt Regler/◀ ▶/RÜCK die Befehlsstand-Leiste mit X
		if (_spectate && _session.U.PlayerOnFoot) EndSpectateOnFoot();   // zu Fuß (Station besucht, ausgestiegen): kein Mitfliegen mehr — die Ansicht bleibt bei der Station
		if (_spectate) StepSpectate(delta);   // Runde 45: das eigene Schiff fliegt die abstrakte Reise — Ansichtsposition aus Core, Rendering als Sektor-Schiff
		if (!_miner.Enabled && _hud.Flight.AutoMineOn) { _hud.Flight.SetAutoMine(false); _hud.Toast(_miner.Status, 3.5f); }   // Automatik hat sich selbst beendet
		ShowMining(delta);
		SyncPlayerData();
		EnforceFastLock();   // Kamera/Hitbox-Runde: Zeitraffer im Gefecht gesperrt
		// Runde 17: im Gefecht und in der Warnphase nur wenige Stations-Randpfeile
		_hud.EdgeThin = _session.U.Fights.IsEngaged(PlayerData.Id) || _session.U.PendingEncounters.Any(p => p.Target == _session.U.PlayerShip);
		if (!frozen && !_reenter && _fight.AutoFire) FireCombatBays(quiet: true);   // Phase 25: Dauerfeuer

		UpdatePlacement(delta);   // eigene Stationen: Geist, Prüfung, Anzeige
		_view.Animate(delta);
		long tl = System.Diagnostics.Stopwatch.GetTimestamp();
		HideCoveredLabels(delta);
		long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
		_view.UpdateShips(_session.U, _session.FractionalTick, _docked != null ? null : _player.Position, delta, new Vec2(-Mathf.Sin(_player.Heading), -Mathf.Cos(_player.Heading)));   // angedockt: niemand weicht dem unsichtbaren Schiff aus
		long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
		UpdateShipModels(delta);
		long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
		if (_camDebug) _hud.SetDebugLine(CameraDebugLine());   // Runde 16
		_musicClock += delta;
		if (_musicClock >= 0.1f) { UpdateMusic(_musicClock); _musicClock = 0f; }   // Runde 13 (FPS): Musikzustand mit 10 Hz
		long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
		Profile("labels", t0 - tl); Profile("ships", t1 - t0); Profile("models", t2 - t1); Profile("music", t3 - t2);
		// Kamera: Ist-Offset folgt weich dem Orbit-Soll-Offset, Kamera sitzt auf Schiff + Offset und blickt auf das Schiff
		// Runde 43b (Handy-Test: Kamerawinkel springt beim Lösen der Anker): am (verankerten oder eben gelösten) Fels führt der Target-Lock den Yaw nicht nach —
		// das Ziel liegt dort wenige Meter vor der Schiffsmitte, jede kleine Verschiebung (Entpinnen, Abprallen, Schub) drehte die Kamera stark
		if (_orbit.Mode == CameraMode.TargetLock && LockTargetPosition() is { } lt && !LockHeldAtRock())
			_orbit.FollowTarget(lt.X - _player.Position.X, lt.Z - _player.Position.Z, delta);   // Yaw führt das Ziel vor das Schiff
		if (_orbit.Mode == CameraMode.Chase && _docked == null) _orbit.FollowHeading(_player.Heading, delta);   // Runde 44: Rückansicht hinter dem Bug (auch rückwärts)
		if (_docked == null) _orbit.UpdateRear(_player.Heading);   // Freie Kamera hinter dem Schiff bleibt dort (nur durch Spielereingabe eingerastet/gelöst)

		// Kamera/Hitbox-Runde (Nutzerentscheidung): keine automatische Kamerabewegung im Gefecht — die Kamera behält Modus, Abstand und Winkel in der
		// Warnphase, im Kampf und danach; Gegner zeigen Zielpfeil, Zielkarte und Beschussrichtung. Vorher rahmte die Gefechtskamera (Runde 13–18,
		// Maßstab) Schiff und Ziel, zoomte heraus (Warnphase bis 200 × Größe) und schob das Schiff in die Feldmitte. Nur der Spieler ändert die Kamera.
		var want = _orbit.Offset();
		var focus = Vector3.Zero;
		float sz = ShipSizeZoom();
		if (sz > 1f) want = new CamVec3(want.X * sz, want.Y * sz, want.Z * sz);   // Runde 15: Standardabstand nach Schiffsgröße
		_camReason = _docked != null ? "angedockt" : "Spielerkamera";
		// Runde 33b: ist die Bildmitte von HUD-Tasten belegt (Kompakt-HUD bei UI-Faktor > 1), legt der Blickpunkt das Schiff in die Mitte des freien Felds
		if (_docked == null && FramingField() is var ff && !(ff.X0 < -0.08f && ff.X1 > 0.08f && ff.Y0 < -0.08f && ff.Y1 > 0.08f))
		{
			var vsz = GetViewport().GetVisibleRect().Size;
			float dist = Mathf.Sqrt(want.X * want.X + want.Y * want.Y + want.Z * want.Z);
			var cf = SpaceSim.Core.Flight.CombatFraming.CenterShip(_player.Position.X, _player.Position.Z, _orbit.YawDeg, _orbit.PitchDeg, _cam.Fov, vsz.X / Mathf.Max(1f, vsz.Y), dist, ff);
			focus = new Vector3(cf.FocusX - _player.Position.X, 0f, cf.FocusZ - _player.Position.Z);
		}
		// Runde 46f: angedockt mit Dock-Menü — Live-Ansicht der Station im freien Bereich links neben der Menükarte (Kamera kreist, Abstand nach
		// Stationsgröße); der Blickpunkt wird unten aus der gedrehten Kameralage berechnet (DockFocus)
		bool dockFrame = _docked != null && _hud.Screens.Current == _hud.DockMenu && _hud.DockMenu.CardGlobal is not null;
		if (dockFrame)
		{
			float dist = Mathf.Sqrt(want.X * want.X + want.Y * want.Y + want.Z * want.Z);
			if (_session.U.Stations.TryGetValue(_docked!.Value, out var dockSt) && dist > 1e-3f)
			{
				// Nutzerwunsch: Seitenansicht — flach über der Ebene (DockViewPitchDeg), Abstand nach Stationsradius; gedreht wird unten (_dockRot)
				float dd = Mathf.Max(dist, dockSt.Radius * 4.5f);
				var hz = new Vector2(want.X, want.Z);
				hz = hz.LengthSquared() < 1e-6f ? new Vector2(0f, 1f) : hz.Normalized();
				float pr = Mathf.DegToRad(DockViewPitchDeg);
				want = new CamVec3(hz.X * dd * Mathf.Cos(pr), dd * Mathf.Sin(pr), hz.Y * dd * Mathf.Cos(pr));
			}
		}
		// Runde 44: Rückansicht — Vorausblick vor dem Bug statt der Mitte des freien Felds (Schutz ShipInFreeField bleibt)
		if (_docked == null && _orbit.Mode == CameraMode.Chase)
		{
			var la = _orbit.LookAhead(_player.Heading, sz);
			focus = new Vector3(la.X, 0f, la.Z) * _chaseLookK;   // Handytest „Rückansicht ruckelt nahe Objekten“: gekürzter Vorausblick, siehe unten
		}
		// Runde 14/Maßstab: große Stationen — Herauszoomen gleitet (eigener weicher Faktor, ≈ 1,5 s Zeitkonstante), damit es auch beim Ein- und
		// Ausfliegen, Abdocken und Sektorwechsel ohne Sprung läuft (der Abstand folgt zusätzlich weich über Follow)
		_stationZoomNow = Mathf.Lerp(_stationZoomNow, StationZoomWanted(), 1f - Mathf.Exp(-StationZoomRate * delta));
		if (_stationZoomNow > 1.0005f) want = new CamVec3(want.X * _stationZoomNow, want.Y * _stationZoomNow, want.Z * _stationZoomNow);
		// Runde 18 (Handy-Test: Bohrerdrehung kaum zu sehen): verankert rückt die Kamera näher an Bug, Trossen und Werkzeug (manueller Zoom bleibt die Grundlage)
		// Runde 43b: der Anker-Zoom gleitet weich hinein und wieder heraus (nur der Abstand ändert sich, Yaw/Neigung bleiben)
		float zoomWant = 1f;   // Nutzerregel (AP 2): kein automatischer Anker-Zoom — die Kamera bewegt nur der Spieler (Menü, Pinch, Mausrad, Tasten)
		_anchorZoomNow = _docked != null ? 1f : Mathf.MoveToward(_anchorZoomNow, zoomWant, delta * (1f - AnchorZoom) / AnchorZoomSeconds);
		if (_anchorZoomNow < 1f) want = new CamVec3(want.X * _anchorZoomNow, want.Y * _anchorZoomNow, want.Z * _anchorZoomNow);
		if (PlacementCamera(Mathf.Sqrt(want.X * want.X + want.Y * want.Y + want.Z * want.Z)) is { } pc)
		{
			want = new CamVec3(want.X * pc.Scale, want.Y * pc.Scale, want.Z * pc.Scale);   // eigene Stationen: Schiff und Geist im Bild
			focus = pc.Focus;
		}
		_camOffset = OrbitCamera.Follow(_camOffset, want, delta, 4f);
		var co = _camOffset;
		if (_docked != null)
		{
			// Runde 45: angedockt rotiert die Ansicht um die Station — nur das Kamer-Offset wird gedreht (Orbit-Zustand unverändert), im Flug sofort aus
			_dockRot = (_dockRot + DockOrbitDegPerSec * delta) % 360f;
			float rad = _dockRot * Mathf.Pi / 180f;
			co = new CamVec3(co.X * Mathf.Cos(rad) - co.Z * Mathf.Sin(rad), co.Y, co.X * Mathf.Sin(rad) + co.Z * Mathf.Cos(rad));
		}
		else _dockRot = 0f;
		if (dockFrame) focus = DockFocus(new Vector3(co.X, co.Y, co.Z));
		// Runde 15: Blickpunkt zügig zurück (vorher hing das Schiff nach dem Kampf sekundenlang am oberen Rand)
		_camFocus = _camFocus.Lerp(focus, 1f - Mathf.Exp(-5f * delta));
		_cam.Position = _player.Position + _camFocus + new Vector3(co.X, co.Y, co.Z);
		_cam.LookAt(_player.Position + _camFocus);
		FollowBackdrop();   // Runde 44: Sterne kacheln mit, Planet mit Parallaxe
		SunTick();   // Sonnen: Warnung beim Eintritt in Atmosphäre und Korona
		// Runde 15: das eigene Schiff verlässt nie das freie Feld — liegt es (im Übergang) außerhalb, rückt der Blickpunkt sofort zum Schiff
		// Runde 33b: nur wenn die Bildmitte selbst frei ist — im Kompakt-HUD (Mitte unter Kampftasten) zog das Zurückziehen das Schiff genau unter die Tasten
		// Kamera/Hitbox-Runde („angedockt rüttelt die Kamera“): nie angedockt — das freie Feld kommt aus den (verdeckten) Flugtasten, das Schiff liegt
		// links neben der Dock-Karte bewusst außerhalb; der Rückzug zog den Blickpunkt jedes zweite Bild zurück, die Dock-Rahmung schob ihn wieder hinaus
		var gf = FramingField();
		bool centerFree = gf.X0 < -0.02f && gf.X1 > 0.02f && gf.Y0 < -0.02f && gf.Y1 > 0.02f;
		// Handytest „Rückansicht ruckelt nahe Objekten nach vorne und hinten“: nahe Stationen/Toren/Zielen erscheinen Kontexttaste und Zielkarte, das freie Feld
		// wird kleiner und das Schiff (in der Rückansicht unten im Bild) lag am Rand. Der Rückzug kürzte nur den Ist-Blickpunkt, der weiche Nachlauf zog ihn
		// jedes Bild wieder zum vollen Vorausblick — Wechsel raus/rein mehrmals pro Sekunde. Jetzt kürzt der Rückzug auch das Soll (_chaseLookK) und das wächst
		// nur zurück, solange das Schiff deutlich innen liegt (Hysterese zwischen 0,05 außen und 0,15 innen).
		bool chaseFly = _docked == null && _orbit.Mode == CameraMode.Chase;
		for (int guard = 0; guard < 6 && _docked == null && centerFree && !ShipInFreeField(); guard++)
		{
			_camFocus *= 0.6f;
			if (chaseFly) _chaseLookK *= 0.6f;
			_cam.Position = _player.Position + _camFocus + new Vector3(co.X, co.Y, co.Z);
			_cam.LookAt(_player.Position + _camFocus);
		}
		if (TestNoChaseFix) _chaseLookK = 1f;
		else if (!chaseFly || !centerFree) _chaseLookK = 1f;
		else if (_chaseLookK < 1f && ShipInFreeField(-0.15f)) _chaseLookK = Mathf.MoveToward(_chaseLookK, 1f, delta * 0.4f);

		UpdateHud();
		_hud.Economy.Refresh(_session);
		// Nutzer: „Befehl in einer Station → Schiff soll alleine weitermachen“ — angedockt läuft ein Befehl im Core sofort; sitzt die Person an Bord, fliegt sie
		// mit (Befehlsstand), egal über welchen Weg der Befehl kam (Flotte, Besitz, Hangar, Schiffsmenü). Vorher blieb die Ansicht angedockt und schrieb die
		// Stationsposition jedes Bild ins Schiff zurück — es kam nicht weg. Zu Fuß fliegt es ohne die Person (nichts zu tun).
		if (_spectateHoldCmd is not null && (PlayerData.DockedAt != (_docked ?? default) || !ReferenceEquals(PlayerData.Command, _spectateHoldCmd))) _spectateHoldCmd = null;
		if (!_spectate && _docked != null && !_transition && _spectateHoldCmd is null && _session.U is { } su && !su.PlayerOnFoot && PlayerData.Command is not null
			&& !(_hud.Screens.Current is CommandScreen || _hud.Screens.Current == _hud.ShipMenu))
			SetSpectate(true);
		// Handytest: „Befehlsstand bei manchen Schiffen ja, bei anderen nein“ — nur einzelne Wege (Flotte, Hangar, Wechsel) schalteten ihn ein; ein Befehl über
		// Schiffsmenü, Funk, Verbände oder ein Schiff mit schon laufendem Befehl ließ das Schiff pausiert im Flug stehen. Eine Regel für alle: an Bord, im Flug,
		// aktiver Befehl, nicht ausdrücklich per X abgelehnt (Haltemarke) → Befehlsstand.
		if (!_spectate && _docked == null && !_transition && !_reenter && _spectateHoldCmd is null && _session.U is { } fu && !fu.PlayerOnFoot && PlayerData.Command is not null
			&& PlayerData.DockedAt.Value == 0 && !(_hud.Screens.Current is CommandScreen || _hud.Screens.Current == _hud.ShipMenu))
			SetSpectate(true);
		if (_docked != null)   // Dock-Bildschirme aktualisieren sich selbst, gedrosselt (Marktpreise bewegen sich)
		{
			_dockRefresh += delta;
			if (_dockRefresh >= 1f) { _dockRefresh = 0f; _hud.Screens.Current?.Refresh(); }
		}
		if (_hud.Screens.Current is CommandScreen cc)   // Kommandozentrale likewise
		{
			_ccRefresh += delta;
			if (_ccRefresh >= 0.5f) { _ccRefresh = 0f; cc.Refresh(); }
		}
		_autosave += delta;
		int every = SaveSettings.AutosaveSeconds;   // Mehrere Spielstände: einstellbar (0 = aus)
		if (every > 0 && _autosave >= every) { _autosave = 0f; SaveNow(manual: false); }
	}

	/// <summary>
	/// Steuerwunsch nach Lenkpriorität: Tempo-Slider und Wendetasten/Tasten (manuell) > Zeiger (halten) > Autopilot.
	/// Manuelle Bedienung bricht Autopilot und Auto-Mining ab. Rückgabe: Richtung, Solltempo (-1..1), Skalierung, Dreheingang.
	/// </summary>
	(Vector2 dir, float throttle, float speedScale, float turn) ReadSteering(float delta)
	{
		var flight = _hud.Flight;
		float sliderBefore = flight.SliderValue;
		// Zweiter Handytest A15: am Handy ohne Tastatur zählen Tastatur-Steuertasten nicht (Verdacht: Gerät/System meldet Tastenereignisse — das Protokoll
		// „[input] taste …“ zeigt sie; der Regler stieg dann ohne Berührung in Tastenschritten auf 6 % bzw. 56 % und brach den Autopiloten ab)
		bool keys = KeySteering;
		bool K(Key k) => keys && Input.IsKeyPressed(k);
		float turnKeys = (K(Key.D) || K(Key.Right) ? 1 : 0) - (K(Key.A) || K(Key.Left) ? 1 : 0);
		bool keyThrottle = delta > 0f && (K(Key.W) || K(Key.Up) || K(Key.X));
		if (K(Key.W) || K(Key.Up)) flight.SetSlider(flight.SliderValue + delta * 0.8f);   // W bzw. Pfeil hoch erhöht den Slider
		if (K(Key.X)) flight.SetSlider(0f);                                                // X = STOPP
		bool keyReverse = K(Key.S) || K(Key.Down);
		bool reverse = _testReverse || flight.ReverseHeld || keyReverse;                    // eigene Rückwärts-Haltetaste
		float turn = turnKeys + (flight.TurnRightHeld ? 1f : 0f) - (flight.TurnLeftHeld ? 1f : 0f);
		if (!keys && Ui.InputLog.Enabled && (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up) || Input.IsKeyPressed(Key.X) || Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.D)
			|| Input.IsKeyPressed(Key.Left) || Input.IsKeyPressed(Key.Right) || Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) && !_keysIgnoredLogged)
		{ _keysIgnoredLogged = true; Ui.InputLog.Log("steuerung: Tastatur-Steuertaste gedrückt, ignoriert (mobil ohne Hardwaretastatur)"); }
		else if (!Input.IsKeyPressed(Key.W) && !Input.IsKeyPressed(Key.Up)) _keysIgnoredLogged = false;
		// Geräte-Eingabe (Handytest A15: Autopilot fiel nach 2–3 s mit „manuelle Steuerung“ aus, Regler auf 6 % ohne Berührung): Autopilot und
		// Auto-Mining brechen nur auf bewusste Bedienung ab — ein Finger, der auf dem Regler aufgesetzt und ihn bewegt hat, die Reglertasten, Wenden
		// oder RÜCK. Ein Reglerwert ≠ 0 ohne solche Bedienung wird während der Automatik verworfen (der Regler zeigt 0, die Automatik fliegt weiter).
		bool sliderTouched = flight.TakeSliderTouched();
		bool automation = _autopilot || _miner.Enabled;
		if (automation && !sliderTouched && !keyThrottle && flight.SliderValue != 0f) flight.SetSlider(0f);
		float slider = flight.SliderValue;

		if (turn != 0f || reverse || sliderTouched || keyThrottle || Mathf.Abs(slider) > 0.001f)   // manuell: Slider, Rückwärts und/oder Wenden
		{
			if ((_autopilot || _miner.Enabled) && Ui.InputLog.Enabled)
			{
				var why = new List<string>();
				if (flight.TurnLeftHeld) why.Add($"◀ gehalten ({flight.TurnLeftInfo})");
				if (flight.TurnRightHeld) why.Add($"▶ gehalten ({flight.TurnRightInfo})");
				if (turnKeys != 0f) why.Add("Wendetaste Tastatur (A/D/←/→)");
				if (flight.ReverseHeld) why.Add($"RÜCK gehalten ({flight.ReverseInfo})");
				if (keyReverse) why.Add("Rückwärtstaste Tastatur (S/↓)");
				if (_testReverse) why.Add("Selbsttest-Rückwärts");
				if (sliderTouched) why.Add($"Regler per Finger ({flight.SliderInfo})");
				if (keyThrottle) why.Add($"Reglertaste Tastatur (W/↑/X: {(Input.IsKeyPressed(Key.W) ? "W " : "")}{(Input.IsKeyPressed(Key.Up) ? "↑ " : "")}{(Input.IsKeyPressed(Key.X) ? "X" : "")})");
				if (why.Count == 0) why.Add("Reglerwert ≠ 0");
				Ui.InputLog.Log($"{(_autopilot ? "autopilot" : "auto-mining")} AUS (manuelle Steuerung): {string.Join(", ", why)} · Regler {sliderBefore:0.00} → {slider:0.00}");
			}
			if (_autopilot) _hud.Toast("Autopilot aus (manuelle Steuerung)");   // Gerätetest: nie mehr still
			CancelAutopilot("manuelle Steuerung");
			if (_miner.Enabled) SetAutoMining(false, "Auto-Mining aus (manuelle Steuerung)");
			var fwd = new Vector2(-Mathf.Sin(_player.Heading), -Mathf.Cos(_player.Heading));
			return (fwd, Throttle.Fraction(slider, reverse), 1f, turn);
		}

		if (_miner.Enabled && _miningStep is { } ms)
		{
			if (ms.Nav is { } nav) { _targetStation = ms.DockAt; _target = nav; return WithTurn(Autopilot(nav)); }
			if (ms.Waypoint is { } wp)
				return (new Vector2(wp.X - _player.Position.X, wp.Y - _player.Position.Z), ms.Throttle, ClearanceScale(), 0f);
			return (Vector2.Zero, 0f, ClearanceScale(), 0f);
		}
		if (_autopilot && _target is { } target) return WithTurn(Autopilot(target));
		// Runde 15: Annäherungsautomatik beim Stations-/Torangriff (mit „Ziel folgen“): auf Reichweite der eigenen kürzesten Waffe heran und halten
		if (_aimAssist && AttackApproachThrottle() is { } at && at != 0f)
			return (new Vector2(-Mathf.Sin(_player.Heading), -Mathf.Cos(_player.Heading)), at, ClearanceScale(), 0f);
		return (Vector2.Zero, 0f, 1f, 0f);
	}

	/// <summary>Runde 16: Zielkartenzeile einer Station — „Außenhaut 87 m · eig. ab 45 m“ (kurz, passt in die Karte).</summary>
	string StationInfoLine(Universe u, Station st, Vec2 pos)
	{
		string own = SpaceSim.Core.Combat.WarInfo.OwnGunsShort(u, st, PlayerData, pos);
		return $"Außenhaut {Mathf.Max(0f, Vec2.Distance(pos, st.Position) - st.Radius):0} m" + (own.Length > 0 && u.Rules.Warfare ? $" · {own}" : $" · Mitte {Vec2.Distance(pos, st.Position):0} m");
	}

	/// <summary>Runde 15: Schub der Annäherungsautomatik (Core: AttackApproach) — null ohne Stations-/Torangriff oder ohne Waffe.</summary>
	float? AttackApproachThrottle()
	{
		var u = _session.U;
		(Vec2 Pos, float Radius)? t = _fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var st) && st.Sector == u.PlayerSector ? (st.Position, st.Radius)
			: _fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var g) && g.Sector == u.PlayerSector ? (g.Position, SpaceSim.Core.Combat.GateCombat.BodyRadius) : null;
		if (t is not { } tt) return null;
		float shortest = float.MaxValue;
		var me = PlayerData;
		for (int i = 0; i < me.Fit.Count; i++)
			if (me.Fit[i] is { } k && u.Modules.TryGetValue(k, out var m) && m.IsWeapon && !SpaceSim.Core.Combat.Missiles.IsMissile(m) && me.ConditionOf(i) >= u.Rules.ModuleFailCondition)
				shortest = Mathf.Min(shortest, m.Stat("range"));
		if (shortest == float.MaxValue) return null;
		float d = Vec2.Distance(new Vec2(_player.Position.X, _player.Position.Z), tt.Pos);
		return AttackApproach.Throttle(d, tt.Radius, shortest);
	}
	internal float? TestAttackApproach => AttackApproachThrottle();

	static (Vector2, float, float, float) WithTurn((Vector2 dir, float throttle, float speedScale) s) => (s.dir, s.throttle, s.speedScale, 0f);

	readonly PathFollower _follower = new();

	(Vector2, float, float) Autopilot(NavTarget target)
	{
		// Mehrpunkt-Route: erreichter Halt gibt den nächsten frei (oder dockt an / beendet die Route)
		if (RouteTick()) return (Vector2.Zero, 0f, 1f);
		if (_target is { } routeTarget) target = routeTarget;
		var u = _session.U;
		// Phase 10: Route nach dem Mobilitätsprofil des Spielerschiffs (gesperrte Gates werden umflogen, sonst Meldung mit Grund)
		// Gerätetest Phase 28: Autopilot mit Gedächtnis (plant einmal, fliegt die Punkte ab, löst sich aus Sackgassen) — vorher kreiste er vor dem HQ Alpha
		_follower.StallScale = _player.Handling.Sized ? 1f + 2f * Mathf.Pi / Mathf.Max(0.05f, _player.TurnRateNow) : 1f;   // träges Schiff: längere Frist, bevor der Folger „festgefahren“ meldet
		var step = _follower.Next(u, u.PlayerSector, new Vec2(_player.Position.X, _player.Position.Z), target, PlayerData);
		switch (step.Status)
		{
			case NavStatus.Unreachable:
				_hud.Toast("Kein Weg zum Ziel: " + (GateAccess.BlockReason(u, PlayerData, u.PlayerSector, target.Sector) ?? "Gates gesperrt"));
				CancelAutopilot(); return (Vector2.Zero, 0f, 1f);
			case NavStatus.Arrived:
				CancelAutopilot();
				// Prüfer-Empfehlung Phase 28: Ankunft an einer Station dockt selbsttätig an — die Meldung sagt es
				if (_targetStation is { } ssid && u.Stations.TryGetValue(ssid, out var ssite) && ssite.IsBuildSite && u.Rules.SiteNoDock)
					_hud.Toast($"Baustelle erreicht: {ssite.Name} — „Material übergeben“ in der Nähe");   // kein Andocken an Baustellen
				else if (_targetStation is { } sid && u.Stations.ContainsKey(sid)) { Dock(sid); _hud.Toast($"Angedockt per Autopilot: {u.Stations[sid].Name}"); }
				else _hud.Toast($"Ziel erreicht: {target.Label}");
				_target = null; _targetStation = null;
				return (Vector2.Zero, 0f, 1f);
		}
		var to = new Vector2(step.Waypoint.X - _player.Position.X, step.Waypoint.Y - _player.Position.Z);
		// Im Zielsektor sanft abbremsen, damit das Schiff nicht über den Parkpunkt hinausschießt
		float final = u.PlayerSector == target.Sector ? Vec2.Distance(new Vec2(_player.Position.X, _player.Position.Z), target.Position) : 999f;
		float scale = Mathf.Min(Mathf.Clamp(final / 40f, 0.25f, 1f), ClearanceScale());
		// Wenden und Steuerdüsen: ein träges Schiff muss vor einer Kurve Tempo abbauen, sonst kreist es um den Wegpunkt (Wendekreis v/ω größer als der Abstand)
		if (_player.Handling.Sized && to.LengthSquared() > 1e-4f)
		{
			float err = Mathf.Abs(Mathf.AngleDifference(_player.Heading, Mathf.Atan2(-to.X, -to.Y)));
			if (err > 0.35f) scale = Mathf.Min(scale, Mathf.Clamp(_player.TurnRateNow * to.Length() * 0.5f / PlayerShip.MaxSpeed, 0.15f, 1f));
		}
		return (to, 1f, scale);
	}

	/// <summary>Drosselt den Autopiloten in der Nähe fester Hindernisse, damit er mit Schwung nicht in Asteroiden oder Stationen läuft.</summary>
	float ClearanceScale()
	{
		float edge = float.MaxValue;
		foreach (var o in _view.Obstacles)
			edge = Mathf.Min(edge, new Vector2(_player.Position.X - o.Position.X, _player.Position.Z - o.Position.Y).Length() - o.Radius - Collision.ShipRadius);
		return Mathf.Clamp(edge / 30f, 0.22f, 1f);   // bei Berührungsnähe ~10 u/s, unter der Schadensschwelle
	}

	void CheckGates()
	{
		if (_jumpCooldown > 0f) return;
		foreach (var (id, pos) in _view.Gates)
			if (_player.Position.DistanceTo(pos) < GateRadius) { Jump(id); return; }
		CheckUnstableWormholes();   // Wurmlöcher: instabile (die stabilen stehen in _view.Gates)
	}

	/// <summary>Sprung: Core hängt das Schiff um, Szene des alten Sektors wird verworfen, der Zielsektor neu aufgebaut.</summary>
	void Jump(GateId gateId)
	{
		var u = _session.U;
		// Phase 10: Kontrollpunkt am Gate — Sperre (mit Grund) oder Zoll aus der Spielerkasse; abgewiesen prallt das Schiff ab
		var check = GateAccess.TryPlayerJump(u, PlayerData, u.Gates[gateId]);
		if (!check.Allowed)
		{
			LastJumpMessage = check.Message;
			var gp = u.Gates[gateId].Position;
			var away = new Vector3(_player.Position.X - gp.X, 0, _player.Position.Z - gp.Y);
			away = away.LengthSquared() > 0.01f ? away.Normalized() : Vector3.Back;
			_player.Position = new Vector3(gp.X, 0, gp.Y) + away * (GateRadius + 4f);
			_player.Velocity = away * 6f;
			_jumpCooldown = 2f;
			CancelAutopilot();
			_sfx.Play(SfxId.Click);
			_hud.Toast(check.Message);
			return;
		}
		LastJumpMessage = check.Message;
		if (check.Message.Length > 0) _hud.Toast(check.Message);
		var far = u.Gates[u.Gates[gateId].Target];
		if (TowCarries) TowGateCheck(u.Gates[gateId]);   // Fehlerrunde: das Schleppgut passiert den Kontrollpunkt wie jedes Schiff (abgewiesen = Strahl löst sich vor dem Tor)
		if (!TowCarries) TowReleaseFor("jumped", "Sprung durchs Tor — der Strahl löst sich.");   // 15b: mit towCarry springt das Schleppgut mit (TowJumpWith unten)
		JumpDrive.Abort(u, PlayerData, "moved", "Torsprung");   // Sprungantrieb: ein Torsprung beendet das Laden
		u.MoveShip(PlayerData, far.Sector);
		u.PlayerSector = far.Sector;
		_music.Sting("sting_jump", Now);   // Runde 12
		_view.Rebuild(u);
		_mining.ResetNpc(); _combat.Reset(); _mining.ClearPlayer(); _chunks.Clear(); _mineTarget = null;
		_player.GiveGrace(2.5f);

		var gpos = new Vector3(far.Position.X, 0, far.Position.Y);
		var inward = (-gpos).Normalized();
		// Gerätetest Phase 27: Austritt in eine freie Richtung (zur Sektormitte, sonst gedreht) — mit Vollschub prallte das Schiff nach der Schonfrist auf Felsen
		var free = SpaceSim.Core.Flight.UndockPath.Heading(_view.Obstacles, far.Position - new Vec2(inward.X, inward.Z), far.Position);
		var dir = new Vector3(free.X, 0, free.Y);
		_player.Position = new Vector3(far.Position.X, 0, far.Position.Y) + dir * 22f;
		_player.Heading = Mathf.Atan2(-dir.X, -dir.Z);
		_player.Velocity = dir * 12f;
		TowJumpWith(new Vec2(far.Position.X, far.Position.Y), new Vec2(dir.X, dir.Z));   // Abschleppen (15b): das Schleppgut springt mit
		_jumpCooldown = 2f;
		_camOffset = _orbit.Offset();   // gewählte Ansicht bleibt nach dem Sprung erhalten
		SnapCam();
		bool wormhole = u.Gates[gateId].Wormhole;   // Wurmlöcher: violetter Blitz, eigene Meldung
		_hud.Flash(wormhole ? new Color(0.85f, 0.5f, 1f) : new Color(0.6f, 0.85f, 1f));
		_sfx.Play(SfxId.Jump);
		_hud.Toast(wormhole ? $"Wurmloch → {u.Sectors[far.Sector].Name}" : u.Sectors[far.Sector].Name);
		if (wormhole) LastWormholeMessage = $"Wurmloch → {u.Sectors[far.Sector].Name}";
	}

	// ───────── Ziele, Autopilot, Andocken ─────────

	/// <summary>Runde 15 (Handy-Test): Antippen wählt das Tor nur aus (wie Stationen) — „Autopilot“ fliegt hin und springt, „Springen“ in der Nähe, „Tor angreifen“.</summary>
	void SelectGate(GateId id)
	{
		var u = _session.U;
		var gate = u.Gates[id];
		SelectTarget(Navigator.ForSector(u, u.Gates[gate.Target].Sector, u.PlayerShip), null, quiet: true);
		_targetGate = gate.Id;
		// Runde 16: eigener Hinweis für Tore (vorher „Autopilot fliegt hin, Andocken in der Nähe“). Runde 44j (Handytest): ohne den Angriffshinweis —
		// die Taste „Tor angreifen“ nennt „Verbrechen“ selbst; so bleibt der Hinweis höchstens zweizeilig (Tornamen sind schon kurz: „Tor Alpha–Beta“).
		_hud.Toast($"Ziel: {SpaceSim.Core.Combat.GateCombat.NameOf(u, gate)} · „Autopilot“ fliegt hin und springt", 3.5f);
		UpdateHud();
	}
	internal void TestSelectGate(GateId id) => SelectGate(id);
	internal bool TestAutopilot => _autopilot;
	internal void TestSelectStation(StationId id) => SelectTarget(Navigator.ForStation(_session.U, id, _session.U.PlayerShip), id);

	/// <summary>Runde 16: zuletzt gemeldeter Munitionsmangel (Hinweis nur beim Wechsel).</summary>
	string _lastDepleted = "";

	/// <summary>Gerätetest Phase 28: Ziel wählen ohne Autopilot (Tipp auf eine Station).</summary>
	void SelectTarget(NavTarget target, StationId? station, bool quiet = false)
	{
		if (_targetStation != station) _fight.ArmStation(default);
		_fight.ArmGate(default); _targetGate = null;   // Phase 31
		_fight.SetTarget(default);   // Runde 5: das neue Ziel ersetzt ein gewähltes Schiff (vorher zeigte die Zielkarte noch den alten Gegner)
		_target = target; _targetStation = station;
		_routeFlying = false;   // Mehrpunkt-Route: ein anderes Ziel hält die Route an
		_sfx.Play(SfxId.Click);
		// Runde 44i (Handytest u18: dreizeiliger Hinweis über dem Spielfeld): Kurzname mit Kürzel, ohne den Zusatz zum Andocken (die Kontexttaste zeigt ihn)
		string tl = station is { } sid && _session?.U.Stations.TryGetValue(sid, out var tst) == true ? SpaceSim.Core.Model.StationNames.Short(_session.U, tst) : target.Label;
		if (!quiet) _hud.Toast($"Ziel: {tl} · „Autopilot“ fliegt hin");
		if (_session != null) UpdateHud();   // Runde 5: Zielkarte sofort, nicht erst im nächsten Bild
	}

	void SetTarget(NavTarget target, StationId? station)
	{
		if (_targetStation != station || station is null) _fight.ArmStation(default);   // Gerätetest Phase 28: neues Ziel beendet einen Stationsangriff in der Zielkarte
		_fight.ArmGate(default); _targetGate = null;   // Phase 31
		_fight.SetTarget(default);   // Runde 5: auch ein gewähltes Schiff
		_target = target; _targetStation = station;
		_routeFlying = false;   // Mehrpunkt-Route: FlyRoute setzt es danach wieder
		_follower.Reset();   // Prüfer-Empfehlung Phase 28: neuer Plan für das neue Ziel
		_autopilot = true; _hud.Flight.SetAutopilot(true);
		Ui.InputLog.Log($"autopilot AN: {target.Label} (Regler {_hud.Flight.SliderValue:0.00} → 0, Aufrufer {Ui.InputLog.Caller()})");
		_hud.Flight.SetSlider(0f);   // Gerätetest: der Autopilot übernimmt — ein Rest am Regler (1–3 %) hätte ihn sofort wieder abgeschaltet
		_sfx.Play(SfxId.Click);
		_hud.Toast($"Autopilot: {target.Label}");
	}

	void ToggleAutopilot()
	{
		_sfx.Play(SfxId.Click);
		if (_target == null) { _hud.Flight.SetAutopilot(false); _hud.Toast("Kein Ziel – Station oder Gate antippen, oder Karte öffnen"); Ui.InputLog.Log("autopilot: Taste ohne Ziel"); return; }
		_autopilot = _hud.Flight.AutopilotOn;
		Ui.InputLog.Log($"autopilot {(_autopilot ? "AN" : "AUS")} per Taste: {_target.Value.Label} (Regler {_hud.Flight.SliderValue:0.00})");
		if (_autopilot) _follower.Reset();   // Prüfer-Empfehlung Phase 28: Wiedereinschalten plant von der jetzigen Position
		if (_autopilot) ResumeRouteIfTarget();   // Mehrpunkt-Route: Autopilot auf das Routenziel setzt die Route fort
		if (_autopilot) { _hud.Flight.SetSlider(0f); _hud.Toast($"Autopilot an: {_target.Value.Label}"); }   // Gerätetest: übernimmt den Regler
		else _hud.Toast("Autopilot aus");
	}

	void CancelAutopilot(string why = "", [System.Runtime.CompilerServices.CallerMemberName] string caller = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
	{
		if (_routeFlying && why == "manuelle Steuerung") _hud.Toast("Autopilot aus (manuelle Steuerung) · Route angehalten");
		_routeFlying = false;   // Mehrpunkt-Route: angehalten, die Route bleibt
		if (!_autopilot) return;
		if (why != "manuelle Steuerung") Ui.InputLog.Log($"autopilot AUS{(why.Length > 0 ? ": " + why : "")} ({caller}:{line})");
		_autopilot = false; _hud.Flight.SetAutopilot(false);
	}

	/// <summary>
	/// Zweiter Handytest A15: Tastatur-Steuertasten (A/D/W/S/X/Pfeile) nur am Desktop oder mit angeschlossener Hardwaretastatur — am Handy ohne Tastatur
	/// lösen gemeldete Tastenereignisse keine manuelle Steuerung aus (Selbsttest: <see cref="TestKeySteering"/>).
	/// </summary>
	bool KeySteering => TestKeySteering ?? (!OS.HasFeature("mobile") || DisplayServer.HasHardwareKeyboard());
	internal bool? TestKeySteering;
	bool _keysIgnoredLogged;

	Vector2? ScreenPositionOfTarget()
	{
		if (_target is not { } t || _session == null) return null;
		var u = _session.U;
		Vector3 world;
		if (t.Sector == u.PlayerSector) world = new Vector3(t.Position.X, 0, t.Position.Y);
		else
		{
			var route = u.FindRoute(u.PlayerSector, t.Sector, GateAccess.ProfileOf(u, PlayerData));
			if (route is not { Count: > 0 }) return null;
			var g = u.Gates[route[0]].Position;
			world = new Vector3(g.X, 0, g.Y);
		}
		if (_cam.IsPositionBehind(world)) return null;
		return _cam.UnprojectPosition(world);
	}

	/// <summary>Nähestes Gate innerhalb von <paramref name="maxDist"/> (für die Kontexttaste „Springen“).</summary>
	GateId? NearestGate(float maxDist)
	{
		GateId? best = null; float bestD = maxDist;
		foreach (var (id, pos) in _view.Gates)
		{
			float d = _player.Position.DistanceTo(pos);
			if (d < bestD) { bestD = d; best = id; }
		}
		return best;
	}

	/// <summary>Kontexttaste: nahe einer Station „Andocken“, am Gate „Springen“ (vorhandene Logik).</summary>
	(ContextKind Kind, int Id) Context() => ContextChoice.Pick(NearestStation(out _), NearestGate(60f), _targetStation, _targetGate, NearbyCarrier()?.Id, NearbySite()?.Id);

	/// <summary>Eigener Träger in Landereichweite des aktiven Schiffs (Core: <see cref="SpaceSim.Core.Combat.Carriers.NearestFor"/>); nie zu Fuß/im Befehlsstand/beim Dock-Übergang.</summary>
	Ship? NearbyCarrier()
	{
		var u = _session.U;
		if (!u.Rules.Carriers || u.PlayerOnFoot || _spectate || _transition || _docked != null) return null;
		return SpaceSim.Core.Combat.Carriers.NearestFor(u, PlayerData);
	}

	void ContextAction()
	{
		if (OwnTargetForHail() is { } own) { OpenHailTo(SpaceSim.Core.Comms.HailTarget.OfShip(own)); return; }   // Verbandsrunde
		var ctx = Context();
		if (ctx.Kind == ContextKind.Dock) { _sfx.Play(SfxId.Click); Dock(new StationId(ctx.Id)); return; }
		if (ctx.Kind == ContextKind.Jump) { _sfx.Play(SfxId.Click); Jump(new GateId(ctx.Id)); return; }
		if (ctx.Kind == ContextKind.Carrier) { _sfx.Play(SfxId.Click); LandInCarrier(new ShipId(ctx.Id)); return; }
		if (ctx.Kind == ContextKind.Handover) { HandOverMaterial(new StationId(ctx.Id)); return; }
		_hud.Toast("Nichts in Reichweite – näher an Station oder Gate fliegen");
	}

	/// <summary>Nächste andockbare Station in Reichweite; Phase 30: Abstand zur Außenhaut (40, bei einer mittleren Station wie bisher 55 ab Mitte), Kleinstationen nie.
	/// <paramref name="distance"/> = Abstand zur Mitte.</summary>
	StationId? NearestStation(out float distance)
	{
		StationId? best = null; distance = 55f;
		float bestEdge = 40f;
		var u = _session.U;
		foreach (var sid in u.Sectors[u.PlayerSector].Stations)
		{
			var st = u.Stations[sid];
			if (!st.Dockable || (st.IsBuildSite && u.Rules.SiteNoDock)) continue;   // Baustelle ohne Liegeplatz: nur Materialübergabe (Main.SiteTransfer.cs)
			float d = new Vector2(_player.Position.X - st.Position.X, _player.Position.Z - st.Position.Y).Length();
			if (d - st.Radius < bestEdge) { bestEdge = d - st.Radius; distance = d; best = sid; }
		}
		return best;
	}

	/// <summary>Das aktive (kleine) Schiff landet im eigenen Träger: Die Person wechselt an Bord des Trägers, sein Hangar-Reiter öffnet sich (eigenes Dock-Menü des Trägers).</summary>
	void LandInCarrier(ShipId carrierId)
	{
		var u = _session.U;
		SyncPlayerData();
		if (!u.Ships.TryGetValue(carrierId, out var c)) return;
		CancelAutopilot();
		SetAutoMining(false, announce: false);
		bool ok = SpaceSim.Core.Combat.Carriers.TryDockActive(u, c, PlayerData, out var msg);
		_sfx.Play(ok ? SfxId.Dock : SfxId.Click);
		_hud.Toast(msg, 4.5f);
		if (!ok) return;
				_pendingHangarMenu = carrierId;
	}
	/// <summary>Nach dem Landen: Hangar-Reiter des Trägers öffnen, sobald die Ansicht auf den Träger umgesetzt ist (EnterActiveShip).</summary>
	ShipId? _pendingHangarMenu;

	void DockAtNearest() { if (NearestStation(out _) is { } sid) Dock(sid); }

	/// <summary>Setzt den Dock-Kontext und öffnet das Andock-Menü (erscheint beim Andocken wie bisher das Panel).</summary>
	void ShowDockMenu()
	{
		if (_docked is not { } id || !_session.U.Stations.TryGetValue(id, out var st)) return;
		_hud.DockCtx.U = _session.U;
		_hud.DockCtx.Station = st;
		_hud.DockCtx.Ship = PlayerData;
		_hud.DockCtx.Services = _session.Services;
		_hud.DockCtx.Prices = _session.Prices;
		_hud.Flight.Visible = false;
		_hud.Screens.Show(_hud.DockMenu);
	}

	/// <summary>Öffnet einen Dock-Bereich: echte Bereiche nur mit Dienst aus <see cref="SpaceSim.Core.Services.StationServices.ForStation"/>, sonst die Platzhalterseite.</summary>
	void OnDockArea(string areaId)
	{
		if (_docked is null) return;
		var u = _session.U;
		var st = u.Stations[_docked.Value];
		var def = DockAreas.Build(u, st, _session.Services).FirstOrDefault(d => d.Id == areaId);
		if (def == null) return;
		if (!def.Available)
		{
			_hud.DockPlaceholder.OpenWith(def);
			_hud.Screens.Show(_hud.DockPlaceholder);
			return;
		}
		IScreen screen = areaId switch
		{
			DockAreas.Trade => _hud.DockTrade,
			DockAreas.Info => _hud.DockInfo,
			DockAreas.Hangar => _hud.DockHangar,
			DockAreas.Taxi => _hud.DockTaxi,
			DockAreas.Repair => _hud.DockRepair,
			DockAreas.Outfitter => _hud.DockOutfitter,
			DockAreas.Shipyard => _hud.DockShipyard,
			DockAreas.Storage => _hud.DockStorage,
			DockAreas.BlackMarket => _hud.DockBlackMarket,
			DockAreas.Bar => _hud.DockBar,
			DockAreas.Authority => _hud.DockAuthority,
			DockAreas.Missions => _hud.DockMissions,
			DockAreas.Research => _hud.DockResearch,
			_ => _hud.DockMenu,
		};
		if (screen is DockAreaScreen area) area.AreaId = areaId;
		_hud.Screens.Show(screen);
		_sfx.Play(SfxId.Click);
	}

	/// <summary>Hangar „Übernehmen“ (Phase 5c): wechselt an der angedockten Station in ein dort geparktes eigenes Schiff (Core: <see cref="PlayerFleet.SwitchTo"/>).</summary>
	void SwitchShip(ShipId id)
	{
		if (_docked is not { } sid || !_session.U.Stations.TryGetValue(sid, out _)) return;
		SyncPlayerData();
		var r = _hud.DockHangar.Execute(SpaceSim.Core.Services.HangarService.ServiceKey, $"{SpaceSim.Core.Services.HangarService.Switch}:{id.Value}");   // Phase 12: über den Dienst „hangar“
		_hud.Toast(r.Message);
		_hud.Screens.Current?.Refresh();
	}

	/// <summary>
	/// Das aktive Schiff hat gewechselt (Kauf an der Werft oder „Übernehmen“ im Hangar): Dock-Kontext auf das neue Schiff, Abbau-
	/// Mikrosimulation und Automatik zurücksetzen. Die Ansicht liest das Schiff ohnehin über <see cref="GameSession.Player"/>; das alte
	/// Schiff liegt jetzt geparkt an der Station und erscheint wie andere Schiffe in der Sektoransicht.
	/// </summary>
	void OnActiveShipChanged(ActiveShipChanged e)
	{
		// Phase 12: liegt das neue Schiff nicht an der Station, an der die Ansicht angedockt ist (Fernwechsel, Taxi, Leihschiff am Ziel), setzt die
		// Ansicht im nächsten Frame um (EnterActiveShip); an derselben Station wechselt nur der Dock-Kontext
		if (_docked is not { } here || e.Station != here || PlayerData.Sector != _session.U.PlayerSector || PlayerData.DockedAt != here) _reenter = true;
		_hud.DockCtx.Ship = PlayerData;
		_chunks.Clear(); _mineTarget = null; _mining.ClearPlayer();
		SetAutoMining(false, announce: false);
		_lowestHull = PlayerData.Hull;
	}

	/// <summary>Andocken: Das Schiff fliegt in die Station hinein und verschwindet (unsichtbar, keine Kollision); ein Brand erlischt (Phase 26: keine Gratisreparatur mehr).</summary>
	void Dock(StationId id)
	{
		var u = _session.U;
		var st = u.Stations[id];
		// Phase 30: Größenregel — Kleinstationen gar nicht, kleine Stationen nur bis M-Schiffe (dieselbe Regel wie die KI-Zielwahl)
		if (SpaceSim.Core.Simulation.Docking.Issue(u, st, PlayerData) is { } why) { _hud.Toast(why, 3f); CancelAutopilot(); return; }
		// Gerätetest Phase 28: Handels-Editor und alte Meldung („Kauf erfolgreich“) gehören zur vorigen Station
		if (_hud.DockCtx.Station?.Id != id) _hud.DockTrade.ResetSession();
		if (!TowDockDeliver(st)) TowReleaseFor("docked", "Angedockt — der Strahl löst sich.");   // Abschleppen: mit towCarry kommt das Schleppgut in den Hangar (Main.Towing.cs)
		_docked = id;
		_spectateHoldCmd = PlayerData.Command;   // Selbst angedockt (auch mit laufendem Befehl, z. B. Bauschiff): altes Verhalten = Dock-Menü; Befehlsstand erst bei neuem Befehl/Ablegen
		PlayerData.DockedAt = id;   // Phase 12: Liegeplatz des aktiven Schiffs (Hangar, Taxi, Liegegebühr)
		u.Events.Publish(new ShipDocked(PlayerData.Id, id));   // Runde 42b: Andocken über die Ansicht meldet der Bus (z. B. Transport-Ablieferung)
		_transition = true;
		_player.Velocity = Vector3.Zero;
		_miningStep = null;

		var center = new Vector3(st.Position.X, 0, st.Position.Y);
		_playerTween?.Kill();
		var tw = _playerTween = CreateTween();
		tw.TweenProperty(_player, "position", center, 0.7);
		tw.Parallel().TweenProperty(_player, "scale", Vector3.One * 0.1f, 0.7);
		tw.TweenCallback(Callable.From(() => { _player.Visible = false; _transition = false; }));

		// Phase 26: keine Gratis-Vollreparatur beim Andocken mehr (Dienst „Reparatur“); Andocken löscht aber jeden Brand
		bool repaired = !u.Rules.DamageActive && PlayerData.Hull < PlayerData.MaxHull - 0.5f;
		if (repaired) PlayerData.Hull = PlayerData.MaxHull;
		bool burned = PlayerData.Systems.Burning.Count > 0;
		SpaceSim.Core.Combat.ModuleDamage.ExtinguishAll(u, PlayerData, "docked");
		_sfx.Play(SfxId.Dock);
		ShowDockMenu();
		// Runde 42c: im Dock automatisch ×1 — sonst verfallen Auftragsfristen unbemerkt (×10). Runde 42d (Handytest):
		// die Meldung „Zeitraffer aus (angedockt)“ wird mit den übrigen Andock-Meldungen gebündelt, damit kein
		// anderer Toast sie verdrängt.
		var dockMsgs = new List<string>();
		if (ResetFastOnDock()) dockMsgs.Add("Zeitraffer aus (angedockt)");
		if (repaired) dockMsgs.Add("Hülle repariert");
		else if (burned) dockMsgs.Add("Brand beim Andocken gelöscht");
		else if (SpaceSim.Core.Services.RepairService.NeedsRepair(PlayerData)) dockMsgs.Add("Schäden: Reparatur im Dienst „Reparatur“");
		if (dockMsgs.Count > 0) _hud.Toast(string.Join(" · ", dockMsgs), 3.5f);
		if (_miner.Enabled)
		{
			var sale = _miner.OnDocked(u, PlayerData, st);
			if (sale is { Revenue: > 0 }) { _sfx.Play(SfxId.Pickup); _hud.Toast($"Verkauft für {sale.Revenue:0} Credits"); }
			_hud.DockMenu.Refresh();   // Anzeige aktualisieren (Credits/Fracht nach dem Auto-Verkauf)
			// Nach kurzer Pause automatisch abdocken und weiterarbeiten
			var timer = GetTree().CreateTimer(1.8);
			timer.Timeout += () => { if (_docked == id) Undock(); };
			if (!_miner.Enabled) { _hud.Flight.SetAutoMine(false); _hud.Toast(_miner.Status, 3.5f); }
		}
	}

	/// <summary>
	/// Runde 42c (Handytest): Zeitraffer beim Andocken automatisch auf ×1 schalten — im Dock läuft die Simulation sonst
	/// mit ×10 weiter und Auftragsfristen verfallen unbemerkt. Gilt für jeden Andock-Pfad, der die Ansicht ins Dock bringt.
	/// Liefert true, wenn zurückgesetzt wurde; die Meldung „Zeitraffer aus (angedockt)“ zeigt der Aufrufer (Runde 42d:
	/// dort mit den übrigen Andock-Meldungen gebündelt, damit kein anderer Toast sie verdrängt).
	/// </summary>
	bool ResetFastOnDock()
	{
		// Handytest 2026-12-13 (Nutzerwunsch): ein eingeschalteter Zeitraffer bleibt beim Andocken bestehen — nur der Spieler schaltet ihn ab
		// (Gefahr/Gefecht/Warnung schalten weiter ab). Die alte Regel bleibt für Prüfläufe abrufbar.
		if (!TestResetFastOnDock) return false;
		if (!_fast) return false;
		_fast = false;
		_hud.Command.SetFast(false);
		return true;
	}

	/// <summary>Alte Regel (Runde 42c): Andocken schaltet den Zeitraffer auf ×1. Standard aus (Nutzerwunsch 2026-12-13).</summary>
	internal bool TestResetFastOnDock;

	/// <summary>Abdocken: Das Schiff taucht aus der Station auf und fliegt zum Parkpunkt; danach kurze Schonfrist ohne Schaden. Funktioniert aus jedem Dock-Bereich.</summary>
	string? _lostStationMessage;
	/// <summary>Runde 38a, Selbsttest: letzte Meldung zum Ausgang eines Gegners.</summary>
	internal string LastEnemyExit { get; private set; } = "";

	/// <summary>Runde 37c (M1): angedockt, aber die Station ist weg — Dock-Zustand lösen, alle Bildschirme zu, Schiff sichtbar an seiner Lage, Meldung.</summary>
	void ForcedUndock(string message)
	{
		_docked = null;
		_lostStationMessage = null;
		_transition = false;
		_playerTween?.Kill();
		_hud.Map.Visible = false;
		_hud.Screens.Hide();
		_hud.Flight.Visible = true;
		var p = PlayerData.Position;
		_player.Position = new Vector3(p.X, 0, p.Y);
		_player.Scale = Vector3.One;
		_player.Visible = true;
		_player.GiveGrace(2.5f);
		_hud.Alert(message, 8f);
		LastForcedUndock = message;
	}
	/// <summary>Selbsttest: Meldung des letzten erzwungenen Abdockens.</summary>
	internal string LastForcedUndock { get; private set; } = "";

	void Undock()
	{
		if (_docked is not { } id || !_session.U.Stations.TryGetValue(id, out var st)) return;
		if (_session.U.PlayerOnFoot) { _sfx.Play(SfxId.Click); _hud.Toast("Du bist zu Fuß in der Station — im Hangar ein Schiff übernehmen oder mieten.", 4f); return; }
		_sfx.Play(SfxId.Click);
		_docked = null;
		PlayerFleet.Undock(_session.U, PlayerData);
		_transition = true;
		_hud.Screens.Hide();          // schließt Andock-Menü und jeden offenen Bereich
		_hud.Flight.Visible = true;

		var spot = st.DockPoint(_session.U.PlayerShip);
		_player.Position = new Vector3(st.Position.X, 0, st.Position.Y);
		_player.Scale = Vector3.One * 0.1f;
		_player.Visible = true;
		// Gerätetest Phase 27: Abflug in eine freie Richtung (radial, sonst gedreht) — vorher prallte Vollschub nach der Schonfrist auf Felsen/Nachbarstation
		var dir = SpaceSim.Core.Flight.UndockPath.Heading(ObstaclesWithGates(st.Sector), st.Position, spot);
		var outward = new Vector3(dir.X, 0, dir.Y);
		_player.Heading = Mathf.Atan2(-outward.X, -outward.Z);

		_playerTween?.Kill();
		var tw = _playerTween = CreateTween();
		tw.TweenProperty(_player, "position", new Vector3(spot.X, 0, spot.Y), 0.7);
		tw.Parallel().TweenProperty(_player, "scale", Vector3.One, 0.7);
		tw.TweenCallback(Callable.From(() => { _transition = false; _player.Velocity = outward * 8f; _player.GiveGrace(2.5f); ResumeRouteAfterUndock(); }));
	}

	// ───────── Zeiger in der Welt und Kamera-Gesten ─────────

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_catchUp is not null) return;   // Phase 28: während des Nachholens keine Eingaben
		// Runde 37b: Escape wie die Zurück-Taste — Runde 37c: nur am Desktop (auf dem Gerät kommt die Zurück-Taste als Benachrichtigung); eine Taste
		// „Zurück“ (Key.Back), falls ein Gerät sie zusätzlich als Tastenereignis schickt, läuft durch dieselbe Entprellung
		if (_hud != null && @event is InputEventKey { Pressed: true, Echo: false } bk && (bk.Keycode == Key.Back || (bk.Keycode == Key.Escape && !OS.HasFeature("mobile"))))
		{ BackRequested(bk.Keycode == Key.Back ? "Taste Zurück" : "Escape"); GetViewport().SetInputAsHandled(); return; }
		if (_hud == null || _hud.AnyModalOpen) return;   // Menüs/Dock: Eingaben gehören der Oberfläche, Kamera bleibt stehen
		if (@event is InputEventKey pk && PlacementKey(pk)) { GetViewport().SetInputAsHandled(); return; }   // eigene Stationen: Platzierungsmodus
		if (@event is InputEventKey { Pressed: true, Echo: false } key)
		{
			if (key.Keycode == Key.F) _fireRequested = true;
			else if (key.Keycode == Key.G) { if (!TowDown()) { _tractorOn = !_tractorOn; _sfx.Play(SfxId.Click); } }   // Abschleppen: gewähltes Schiff / Schlepp lösen
			else if (key.Keycode == Key.M) SetAutoMining(!_miner.Enabled);
			return;
		}

		if (!Pointer.TouchMode)
		{
			// Maus: Ziehen (linke, rechte oder mittlere Taste) = Kamera schwenken, Mausrad = Zoom; kurzer Linksklick = Ziel wählen
			if (@event is InputEventMouseButton mb && (mb.ButtonIndex == MouseButton.Right || mb.ButtonIndex == MouseButton.Middle))
			{
				_camMouseDrag = mb.Pressed;
				if (!mb.Pressed) PersistCamera();   // Runde 44: Gestenende
				return;
			}
			if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
			{
				_orbit.Zoom(wheel.ButtonIndex == MouseButton.WheelUp ? WheelZoomIn : WheelZoomOut); PersistCamera();
				return;
			}
			if (@event is InputEventMouseMotion mm && _camMouseDrag)
			{
				_orbit.OrbitDrag(mm.Relative.X, mm.Relative.Y);
				return;
			}
			if (!Pointer.TryRead(@event, out int idx, out var pos, out bool pressed, out bool motion)) return;
			HandlePointer(idx, pos, pressed, motion);
			return;
		}

		// Touch: alle Finger verfolgen. Ein Finger: Wischen = Kamera schwenken, kurzes Antippen = Ziel wählen (Touch steuert nie das Schiff).
		// Zwei Finger: Pinch-Zoom (und Schwenken über den Schwerpunkt)
		if (@event is InputEventScreenTouch t)
		{
			if (t.Pressed)
			{
				_touch[t.Index] = t.Position;
				if (_touch.Count >= 2) { _pointerFinger = -1; _pointerDragging = false; _pinchLast = PinchDistance(); }   // zweiter Finger: Kamera-Geste, Welt-Zeiger endet
				else HandlePointer(t.Index, t.Position, pressed: true, motion: false);
			}
			else
			{
				_touch.Remove(t.Index);
				if (_pointerFinger == t.Index && t.Canceled) { _pointerFinger = -1; _pointerDragging = false; }   // Geräte-Eingabe: abgebrochene Geste wählt nichts
				else if (_pointerFinger == t.Index) HandlePointer(t.Index, t.Position, pressed: false, motion: false);
				if (_touch.Count < 2) _pinchLast = 0f;
				if (_touch.Count == 0) PersistCamera();   // Runde 44: Gestenende
			}
			return;
		}
		if (@event is InputEventScreenDrag d && _touch.TryGetValue(d.Index, out var prev))
		{
			var delta = d.Position - prev;
			_touch[d.Index] = d.Position;
			if (_touch.Count >= 2)
			{
				_orbit.OrbitDrag(delta.X / _touch.Count, delta.Y / _touch.Count);   // Schwerpunkt der aktiven Finger
				float pinch = PinchDistance();
				if (_pinchLast > 0f) { _orbit.Zoom(_pinchLast / Mathf.Max(pinch, 1f)); }   // Finger auseinander = hineinzoomen
				_pinchLast = pinch;
			}
			else HandlePointer(d.Index, d.Position, pressed: true, motion: true);
		}
	}

	/// <summary>Abstand der ersten beiden aktiven Touch-Finger (Pinch); 0 bei weniger als zwei Fingern.</summary>
	float PinchDistance()
	{
		if (_touch.Count < 2) return 0f;
		var e = _touch.Values.GetEnumerator();
		e.MoveNext(); var a = e.Current;
		e.MoveNext();
		return a.DistanceTo(e.Current);
	}

	/// <summary>Maximale Bewegung (px) und Dauer (s), bis ein Druck kein Antippen mehr ist, sondern ein Wisch.</summary>
	const float TapMaxMove = 14f;
	const double TapMaxTime = 0.45;

	/// <summary>
	/// Welt-Zeiger (ein Finger / linke Maustaste): Wischen über <see cref="TapMaxMove"/> schwenkt die Kamera, ein kurzes
	/// Antippen ohne Bewegung wählt das Ziel unter dem Zeiger. Der Zeiger gibt dem Schiff nie eine Flugrichtung.
	/// </summary>
	void HandlePointer(int idx, Vector2 pos, bool pressed, bool motion)
	{
		if (!motion && pressed && _pointerFinger < 0)
		{
			_pointerFinger = idx; _pointerPos = _pointerStart = pos; _pointerDragging = false;
			_pointerDownAt = Time.GetTicksMsec() / 1000.0;
		}
		else if (idx == _pointerFinger && motion)
		{
			if (!_pointerDragging && pos.DistanceTo(_pointerStart) > TapMaxMove) _pointerDragging = true;
			if (_pointerDragging) { var d = pos - _pointerPos; _orbit.OrbitDrag(d.X, d.Y); }
			_pointerPos = pos;
		}
		else if (idx == _pointerFinger && !pressed)
		{
			bool tap = !_pointerDragging && Time.GetTicksMsec() / 1000.0 - _pointerDownAt < TapMaxTime;
			if (_pointerDragging) PersistCamera();   // Runde 44: Gestenende
			_pointerFinger = -1; _pointerDragging = false;
			if (tap) TryPickTarget(pos);
		}
	}

	Vector3? GroundPoint(Vector2 screen)
	{
		var from = _cam.ProjectRayOrigin(screen);
		var dir = _cam.ProjectRayNormal(screen);
		if (Mathf.Abs(dir.Y) < 0.001f) return null;
		return from + dir * (-from.Y / dir.Y);
	}

	/// <summary>
	/// Bildposition eines Weltpunkts für die Randpfeile: hinter der Kamera nach unten geschoben (Pfeil am unteren Rand). Null, solange die Kamera nicht im
	/// Baum ist oder der Punkt in der Kameraebene liegt (Tiefe 0) — dort hat die Projektion keinen Wert (Godot meldet „p.d == 0“; Gerätetest: in den
	/// ersten Bildern nach dem Start steht die Kamera noch im Ursprung, eine Station mit z = 0 lag genau in ihrer Ebene).
	/// </summary>
	Vector2? EdgeScreen(Vector3 w)
	{
		if (_cam is null || !IsInstanceValid(_cam) || !_cam.IsInsideTree()) return null;
		float depth = (_cam.GlobalTransform.AffineInverse() * w).Z;
		if (Mathf.Abs(depth) < 1e-3f) return null;
		var p = _cam.UnprojectPosition(w);
		if (_cam.IsPositionBehind(w)) p = new Vector2(p.X, GetViewport().GetVisibleRect().Size.Y * 2f);   // hinter der Kamera: nach unten
		return p;
	}

	/// <summary>Runde 16: gewähltes Ziel (Schiff, angegriffene Station/Tor, angekündigter Kaperer) als Bildposition für den Zielpfeil am Rand des freien Felds.</summary>
	(Vector2 Screen, string Label, bool Hostile, string Chance, SpaceSim.Core.Combat.ChanceBand Band)? TargetEdge()
	{
		if (_session == null || _docked != null || CombatTarget() is not { } t) return null;
		var u = _session.U;
		var w = t.Pos;
		if (EdgeScreen(w) is not { } p) return null;
		string label = _fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var st) ? st.Name
			: _fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var g) ? SpaceSim.Core.Combat.GateCombat.NameOf(u, g)
			: _fight.Target.Value != 0 && u.Ships.TryGetValue(_fight.Target, out var s) ? $"{SpaceSim.Core.Combat.PlayerCombat.Describe(u, s)} · {Vec2.Distance(new Vec2(_player.Position.X, _player.Position.Z), new Vec2(w.X, w.Z)):0} m"
			: u.PendingEncounters.FirstOrDefault(x => x.Target == u.PlayerShip && x.Kind == EncounterKind.Raid) is { } pe && u.Ships.TryGetValue(pe.Source, out var ps)
				? $"{SpaceSim.Core.Combat.PlayerCombat.Describe(u, ps)} · {Vec2.Distance(new Vec2(_player.Position.X, _player.Position.Z), new Vec2(w.X, w.Z)):0} m"
			: "Ziel";
		// Fernkampf (AP 2): Trefferchance der besten Waffe bei diesem Abstand (Core FireForecast → Hit.Chance), Farbstufe grün/gelb/grau
		var fc = TargetForecast();
		return (p, label, true, fc is { } f ? f.PercentText : "", fc?.Band ?? SpaceSim.Core.Combat.ChanceBand.None);
	}

	/// <summary>Gerätetest Phase 28: Stationen des Spielersektors als Bildschirmpositionen (für die Randmarker außerhalb des Bildes); im Dock/Vollbild leer.</summary>
	IReadOnlyList<(Vector2 Screen, string Name, int Id)> StationScreenPositions()
	{
		var list = new List<(Vector2, string, int)>();
		if (_session == null || _docked != null) return list;
		var u = _session.U;
		var me = new Vec2(_player.Position.X, _player.Position.Z);
		// Runde 4: Reihenfolge = Vorrang beim Zeichnen (nahe beieinander liegende Marker: der erste gewinnt) — Stationen mit Verteidigung (HQ, Polizei, Werft)
		// zuerst, dann nach Abstand; höchstens 10
		var order = u.Sectors[u.PlayerSector].Stations.Where(id => u.Stations.ContainsKey(id) && SpaceSim.Core.Intel.Knowledge.KnowsStation(u, id) && !(_targetStation is { } ts && ts == id))   // Ausbau Punkt 16: nur bekannte   // das gewählte Ziel hat seinen eigenen Pfeil
			.Select(id => u.Stations[id])
			.OrderBy(st => SpaceSim.Core.Combat.StationCombat.DefenseOf(u, st) is null ? 1 : 0).ThenBy(st => Vec2.Distance(st.Position, me)).ThenBy(st => st.Id.Value).Take(10);
		foreach (var st in order)
		{
			var w = new Vector3(st.Position.X, 0, st.Position.Y);
			if (EdgeScreen(w) is not { } p) continue;   // Kamera noch nicht bereit / Punkt in der Kameraebene
			// Runde 44: Entfernung am Pfeil (in vergrößerten Sektoren liegt fast alles außerhalb des Bildes)
			list.Add((p, SpaceSim.Core.Model.StationNames.Short(u, st) + " · " + SpaceSim.Core.Flight.DistanceText.Format(MathF.Max(0f, Vec2.Distance(st.Position, me) - st.Radius)), st.Id.Value));   // Phase 29: Kürzel
		}
		return list;
	}

	/// <summary>Runde 41: Bildschirmpositionen der Missionsmarker im aktuellen Sektor (Projektion wie die Stationen; auch außerhalb des Bildes → Randpfeil).</summary>
	IReadOnlyList<(Vector2 Screen, string Label, int MissionId)> MissionScreenPositions()
	{
		var list = new List<(Vector2, string, int)>();
		if (_session == null || _docked != null) return list;
		var u = _session.U;
		foreach (var mk in SpaceSim.Core.Missions.MissionMarkers.For(u))
		{
			if (mk.Sector != u.PlayerSector) continue;   // anderer Sektor: Symbol auf der Karte, kein Randpfeil hier
			var w = new Vector3(mk.Position.X, 0, mk.Position.Y);
			if (EdgeScreen(w) is not { } p) continue;   // Kamera noch nicht bereit / Punkt in der Kameraebene
			list.Add((p, mk.Label, mk.Mission));
		}
		return list;
	}

	/// <summary>Runde 4: Station, deren Körper (projizierter Radius, mindestens 28 Gerätepixel) den Tipp enthält — die nächste gewinnt.</summary>
	StationId? PickStationScreen(Vector2 screen) => PickStationScreen(screen, out _);

	/// <summary>Runde 19: Tor, dessen projizierte Öffnung (Tormodell-Radius, mindestens 28 Gerätepixel) den Tipp enthält — das nächste gewinnt.</summary>
	GateId? PickGateScreen(Vector2 screen, out float centrePx)
	{
		centrePx = float.MaxValue;
		var u = _session.U;
		float minPx = Mathf.Max(20f, DevPx(28f));
		GateId? best = null; float bestD = float.MaxValue;
		foreach (var id in u.Sectors[u.PlayerSector].Gates)
		{
			if (!u.Gates.TryGetValue(id, out var g)) continue;
			var c = new Vector3(g.Position.X, 0, g.Position.Y);
			if (_cam.IsPositionBehind(c)) continue;
			var sc = _cam.UnprojectPosition(c);
			float r = sc.DistanceTo(_cam.UnprojectPosition(c + new Vector3(GateModels.Scale, 0, 0)));
			float d = sc.DistanceTo(screen);
			if (SpaceSim.Core.Flight.TapPick.InBody(d, r, minPx) && d < bestD) { bestD = d; best = id; }
		}
		centrePx = bestD;
		return best;
	}
	internal GateId? TestPickGateAt(Vector2 screen) { TryPickTarget(screen); return _targetGate; }

	/// <summary>Kamera/Hitbox-Runde: Spielraum beim Antippen einer Station über den Draufsicht-Umriss hinaus (Anteil und Gerätepixel).</summary>
	internal const float StationPickSlack = 1.08f, StationPickSlackPx = 10f;
	/// <summary>
	/// Gerätepixel → Bildpunkte der Ansicht. Kamera/Hitbox-Runde: kopflos meldet <c>DisplayServer.WindowGetSize</c> kein echtes Fenster (Teiler ≈ 1), die
	/// Mindest-Tippflächen wurden dort zehntausende Bildpunkte groß und jeder Tipp traf die nächste Station oder das nächste Schiff — dann Maßstab 1.
	/// </summary>
	float DevPx(float px)
	{
		float win = DisplayServer.WindowGetSize().X;
		return win < 200f ? px : px * GetViewport().GetVisibleRect().Size.X / win;
	}
	internal StationId? TestPickStationAt(Vector2 screen) => PickStationScreen(screen, out _);

	StationId? PickStationScreen(Vector2 screen, out float centrePx)
	{
		centrePx = float.MaxValue;
		var u = _session.U;
		float minPx = Mathf.Max(20f, DevPx(28f));
		StationId? best = null; float bestD = float.MaxValue;
		foreach (var id in u.Sectors[u.PlayerSector].Stations)
		{
			if (!u.Stations.TryGetValue(id, out var st)) continue;
			var c = new Vector3(st.Position.X, 0, st.Position.Y);
			if (_cam.IsPositionBehind(c)) continue;
			var sc = _cam.UnprojectPosition(c);
			float d = sc.DistanceTo(screen);
			float r;
			// Kamera/Hitbox-Runde (Handy-Test A15: Tipp neben der Station wählte sie): Auswahl nach dem sichtbaren Umriss in Richtung des Tipps (Draufsicht-Profil
			// des Modells, etwas Spielraum für hohe Aufbauten) statt eines Kreises von 0,8 × Stationsradius — die Modelle füllen nur 17–79 % ihres Kreises
			if (_view.StationBodies.FirstOrDefault(b => b.Id == id) is { Shape: not null } body && GroundPoint(screen) is { } g)
			{
				var dir = new Vector2(g.X - c.X, g.Z - c.Z);
				float ang = dir.LengthSquared() > 1e-6f ? Mathf.Atan2(dir.Y, dir.X) : 0f;
				float e = body.EdgeAt(ang) * StationPickSlack;
				r = sc.DistanceTo(_cam.UnprojectPosition(c + new Vector3(Mathf.Cos(ang) * e, 0f, Mathf.Sin(ang) * e)));
				r = Mathf.Max(minPx, r + DevPx(StationPickSlackPx));
			}
			else r = Mathf.Max(minPx, sc.DistanceTo(_cam.UnprojectPosition(c + new Vector3(st.Radius * 0.8f, 0, 0))));
			if (d <= r && d < bestD) { bestD = d; best = id; }
		}
		centrePx = bestD;
		return best;
	}

	/// <summary>
	/// Schiff als Ziel wählen (Tipp oder Selbsttest); false = kein gültiges Ziel. Runde 20 (Handy-Test s_a: „Tor angreifen“ blieb nach dem Wechsel Tor → Schiff):
	/// ein Schiff als Ziel beendet Tor-/Stationswahl und -angriff; ein laufender Autopilot behält sein Navigationsziel.
	/// </summary>
	bool SelectShip(ShipId picked)
	{
		if (!_session.U.Ships.TryGetValue(picked, out var ps) || !TakeShipTarget(picked)) return false;
		_sfx.Play(SfxId.Click);
		_hud.Toast(OwnTargetForHail() is not null ? $"Eigenes Schiff {SpaceSim.Core.Model.ShipNames.Display(_session.U, ps)} gewählt — „Funk“: Befehl geben oder wechseln" : $"Ziel: {SpaceSim.Core.Combat.PlayerCombat.Describe(_session.U, ps)}");
		UpdateHud();   // Zielkarte sofort
		return true;
	}
	internal bool TestSelectShip(ShipId id) => SelectShip(id);
	internal void TestNextEnemy() { SelectNextEnemy(); UpdateHud(); }   // UI-Entscheidung: die Kampftasten erscheinen mit feindlichem Ziel — sofort sichtbar machen
	/// <summary>Selbsttest: HUD sofort aus dem aktuellen Stand neu füllen (kontextuelle Tasten der Vorgabe-Oberfläche).</summary>
	internal void TestUpdateHud() => UpdateHud();
	internal void TestSwitchRemote(ShipId id) => SwitchRemote(id);
	/// <summary>
	/// Runde 21 (Prüferhinweis): der eine Weg, ein Schiff zum Ziel zu machen (Tipp, „Nächster Gegner“, Überfallwarnung/-beginn): gilt das Ziel, endet die
	/// Tor-/Stationswahl samt Angriffsarmierung; ein laufender Autopilot behält sein Navigationsziel.
	/// </summary>
	bool TakeShipTarget(ShipId id)
	{
		_fight.SetTarget(id);
		_fight.Validate(_session.U);
		if (_fight.Target != id) return false;
		ClearPlaceTarget();
		return true;
	}
	void ClearPlaceTarget()
	{
		_targetGate = null; _fight.ArmGate(default); _fight.ArmStation(default);
		if (!_autopilot) { _target = null; _targetStation = null; }
	}

	void TryPickTarget(Vector2 screen)
	{
		// Gerätetest Phase 28: Randmarker einer Station außerhalb des Bildes antippen wählt sie
		foreach (var (pos, sid) in _hud.EdgeMarkers)
			if (pos.DistanceTo(screen) <= 36f && _session.U.Stations.ContainsKey(new StationId(sid)))
			{
				SelectTarget(Navigator.ForStation(_session.U, new StationId(sid), _session.U.PlayerShip), new StationId(sid));
				return;
			}
		if (GroundPoint(screen) is not { } ground) return;
		// Phase 26: Wracks und Frachtbehälter antippbar (Traktor zieht Fracht, „Bergen“ birgt Module)
		if (_session.U.Rules.DamageActive && SalvageController.Pick(_session.U, new Vec2(ground.X, ground.Z), 4f) is { } wreck)
		{
			_salvage.Select(wreck.Id);
			_sfx.Play(SfxId.Click);
			_hud.Toast(SpaceSim.Core.Combat.DamageInfo.WreckLine(_session.U, wreck));
			return;
		}
		// Stationen und Schiffe im Bildschirmraum: Stationskörper ≥ 28 Gerätepixel, Schiffsmarker ≥ 56 (nächstes gewinnt). Der Stationskörper gewinnt, außer der Tipp
		// liegt näher an einem Schiffsmarker als an der Stationsmitte (Runde 4/5). Ein gewähltes Schiff ist Waffenziel (Zielkarte mit Schild und Hülle).
		float pickPx = Mathf.Max(40f, DevPx(56f));
		Vector2? ToScreen(Vec2 p) => _cam.IsPositionBehind(new Vector3(p.X, 0, p.Y)) ? null : _cam.UnprojectPosition(new Vector3(p.X, 0, p.Y));
		// Runde 19 (Handy-Test K_2: Toast „Ziel: Korsar …“, Zielkarte „Kein Ziel“): nur Schiffe, die als Ziel gültig bleiben (im Sektor nach der Core-Position, wie
		// CombatController.Validate) — ein Marker auf dem Durchflug am Tor ist kein Ziel
		var uu = _session.U;
		var markers = _view.ShipMarkers().Where(m => m.Id != uu.PlayerShip && uu.Ships.ContainsKey(m.Id)
			&& SpaceSim.Core.Combat.PlayerCombat.PositionOf(uu, m.Id) is { } cp && cp.Sector == uu.PlayerSector).ToList();
		var shipHit = CombatController.PickScreen(markers, ToScreen, screen, pickPx);
		float shipPx = shipHit is { } sh && markers.FirstOrDefault(m => m.Id == sh) is var mk && ToScreen(mk.Pos) is { } msp ? msp.DistanceTo(screen) : float.MaxValue;
		if (PickStationScreen(screen, out float stationPx) is { } bodyHit && !(shipHit is not null && SpaceSim.Core.Flight.TapPick.ShipBeatsStation(shipPx, stationPx)))
		{
			SelectTarget(Navigator.ForStation(_session.U, bodyHit, _session.U.PlayerShip), bodyHit);
			return;
		}
		// Runde 19 (K_5–K_7: Tippen aufs Tor wählte immer Händler davor/dahinter): ein Tipp in der projizierten Toröffnung wählt das Tor, außer er liegt deutlich
		// näher an einem Schiffsmarker (Core: TapPick.ShipBeatsGate)
		if (PickGateScreen(screen, out float gatePx) is { } gateHit && !(shipHit is not null && SpaceSim.Core.Flight.TapPick.ShipBeatsGate(shipPx, gatePx)))
		{
			SelectGate(gateHit);
			return;
		}
		if (shipHit is { } picked && SelectShip(picked)) return;
		var sector = _session.U.Sectors[_session.U.PlayerSector];
		Asteroid? rock = null; float rockD = 3f;
		foreach (var a in sector.Asteroids)
		{
			float d = new Vector2(ground.X - a.Position.X, ground.Z - a.Position.Y).Length() - a.Radius;
			if (d < rockD) { rockD = d; rock = a; }
		}
		if (rock != null)
		{
			if (rock.Minable) { _mineTarget = rock; _sfx.Play(SfxId.Click); _hud.Toast($"Laserziel gesetzt (Erz {rock.Ore:0}) – jeder Tipp auf Feuer (Taste F) ist ein Schuss"); }
			else _hud.Toast("Kein Erz in diesem Asteroiden");
			return;
		}
		// Kamera/Hitbox-Runde: Ersatz nur noch für Tore/Wurmlöcher in ihrer Öffnung (12 m) — Stationen wählt der Umriss oben (vorher 22 m um jede Mitte, bei
		// kleinen Stationen und Plattformen weit über den sichtbaren Körper hinaus)
		var best = _view.Targets.Where(t => t.Kind != "station" && t.Position.DistanceTo(ground) < 12f).OrderBy(t => t.Position.DistanceTo(ground)).FirstOrDefault();
		if (best.Label == null) return;
		var u = _session.U;
		if (best.Kind == "station")
		{
			var sid = new StationId(best.Id);
			// Gerätetest Phase 28: Tippen wählt die Station nur als Ziel (vorher Autopilot → nahe Station sofort angedockt; „Station angreifen“ kaum erreichbar);
			// hinfliegen über „Autopilot“, andocken über die Kontexttaste
			SelectTarget(Navigator.ForStation(u, sid, u.PlayerShip), sid);
		}
		else if (best.Kind == "wormhole") SelectUnstableWormhole(best.Id);   // Wurmlöcher: instabiles als Ziel
		else
		{
			SelectGate(new GateId(best.Id));
		}
	}

	// ───────── Rückmeldung ─────────

	/// <summary>
	/// Phase 32: Anker des Spielers in der Ansicht — eigener Schub über der Schwelle oder Wenden reißt die Verankerung (Core-Regel
	/// <c>MiningAnchor.BreaksFromSteering</c>); angedockt/im Übergang holt das Schiff die Anker ein; solange Harpunen hängen, liegt das Schiff an der
	/// Felsoberfläche (<c>MiningAnchor.HoldPosition</c>, Runde 43 mit dem Abstand der Bohrerspitze, damit das Werkzeug die Oberfläche berührt);
	/// kappt es nach Gefechtsbeginn die Trossen, steht es so lange still.
	/// </summary>
	/// <summary>Runde 18: Kamerafaktor während der Verankerung.</summary>
	internal const float AnchorZoom = 0.7f;
	/// <summary>Runde 43b: Dauer, in der der Anker-Zoom ganz hinein- bzw. herausgleitet (Sekunden).</summary>
	internal const float AnchorZoomSeconds = 0.9f;
	/// <summary>Runde 43b: aktueller Anker-Zoomfaktor (1 = frei, <see cref="AnchorZoom"/> = verankert), weich nachgeführt.</summary>
	float _anchorZoomNow = 1f;
	internal float TestAnchorZoomNow => _anchorZoomNow;
	/// <summary>Runde 43b: Abstand zur Felsoberfläche, unterhalb dessen der Target-Lock einen Fels nicht nachführt.</summary>
	const float LockRockMargin = 12f;
	/// <summary>Runde 43b: Fels, von dem sich der Spieler eben gelöst hat (0 = keiner) — bis er sich davon entfernt, hält der Target-Lock Yaw/Neigung.</summary>
	int _lockHoldRock;
	/// <summary>Runde 43b: das Lock-Ziel ist der Fels, an dem das Schiff verankert ist oder (eben gelöst) noch liegt — dann behält die Kamera Yaw/Neigung.</summary>
	bool LockHeldAtRock()
	{
		if (_fight.Target.Value != 0 || _mineTarget is not { } r) { _lockHoldRock = 0; return false; }   // Lock-Ziel ist ein Schiff, eine Station oder ein Tor: normal nachführen
		if (PlayerData.AnchorRock == r.Id) return true;
		if (_lockHoldRock != r.Id) return false;
		var p = new Vec2(_player.Position.X, _player.Position.Z);
		if (Vec2.Distance(p, r.Position) < r.Radius + LockRockMargin) return true;
		_lockHoldRock = 0;   // vom Fels weggeflogen: der Lock führt wieder nach
		return false;
	}
	bool _anchorAllowed = true;
	string _anchorBroke = "", _anchorBrokeShort = "";
	/// <summary>Runde 18: Restzeit (Spielbilder, nicht Uhrzeit) der Rissanzeige an der Werkzeugtaste.</summary>
	float _anchorBrokeLeft;

	/// <summary>Phase 32: Anker gelöst/gerissen — Trossen schnappen zurück (Funken bei einem Riss); beim Spieler kurz der Grund an der Werkzeugtaste.</summary>
	void OnAnchorReleased(AnchorReleased ar)
	{
		_anchors.OnReleased(ar);
		if (ar.Ship != _session.U.PlayerShip) return;
		_lockHoldRock = ar.Asteroid;   // Runde 43b
		_anchorBroke = SpaceSim.Core.Mining.MiningAnchor.ReasonText(ar.Reason);
		_anchorBrokeShort = SpaceSim.Core.Mining.MiningAnchor.ShortReason(ar.Reason);
		_anchorBrokeLeft = 2.5f;
		if (ar.Reason is "thrust" or "turn" or "impact" or "hit" or "split" or "combat") _hud.Toast(_anchorBroke, 2.5f);
	}
	void AnchorPin(float throttle, float turn, bool frozen)
	{
		var u = _session.U;
		var me = PlayerData;
		_player.Pin = null; _player.PinHeading = null;
		_anchorAllowed = frozen || !SpaceSim.Core.Mining.MiningAnchor.BreaksFromSteering(u.Rules, throttle, turn);
		if (me.AnchorRock != 0)
		{
			if (_docked != null || _transition) SpaceSim.Core.Mining.MiningAnchor.Release(u, me, u.PlayerSector, "left");
			else if (!frozen && SpaceSim.Core.Mining.MiningAnchor.SteeringBreak(u.Rules, throttle, turn) is { } why) SpaceSim.Core.Mining.MiningAnchor.Release(u, me, u.PlayerSector, why);   // Runde 18: „Wenden“ eigener Grund
		}
		if (me.AnchorRock != 0 && u.Sectors[u.PlayerSector].Asteroids.FirstOrDefault(a => a.Id == me.AnchorRock) is { } rock)
		{
			var pos = new Vec2(_player.Position.X, _player.Position.Z);
			// Runde 43: das Schiff liegt so am Fels, dass die Bohrerspitze des Modells die Oberfläche berührt (statt des pauschalen Kollisionskreises)
			float standoff = _player.Visual is { } pv ? pv.TipOffset : Collision.ShipRadius;
			var hold = SpaceSim.Core.Mining.MiningAnchor.HoldPosition(pos, rock, standoff);
			_player.Pin = new Vector3(hold.X, 0f, hold.Y);
			_player.PinHeading = AimAssist.Bearing(hold, rock.Position);
			return;
		}
		// Trossen kappen nach Gefechtsbeginn: still stehen
		if (u.Fights.Of(me.Id) is { } e && e.Of(me.Id) is { Active: true } p && u.Tick < p.CastOffUntil) _player.Pin = _player.Position;
	}

	/// <summary>Harter Aufprall auf Asteroid/Station (Schwelle <see cref="PlayerShip.HardImpact"/>); leichte Stöße prallen nur ab.</summary>
	void OnPlayerHit(float impact, Vector3 point)
	{
		_hitCount++;
		var uu = _session.U;
		SpaceSim.Core.Mining.MiningAnchor.Release(uu, PlayerData, uu.PlayerSector, "impact");   // Phase 32: harter Stoß reißt die Trossen
		var near = _view.Obstacles.OrderBy(o => new Vector2(point.X - o.Position.X, point.Z - o.Position.Y).Length() - o.Radius).First();
		_lastHit = $"Aufprall {impact:0.0} u/s bei ({point.X:0},{point.Z:0}) in {uu.Sectors[uu.PlayerSector].Name}, Tempo {_player.Velocity.Length():0}, " +
		           $"Auto-Mining={_miner.Enabled} ({_miner.Status}), Hindernis r={near.Radius:0.0} bei ({near.Position.X:0},{near.Position.Y:0}), Grace={_player.Grace:0.0}, Step={(_miningStep is { } ms ? $"nav={ms.Nav?.Label} wp={ms.Waypoint?.X:0},{ms.Waypoint?.Y:0} thr={ms.Throttle:0.0} fire={ms.Fire}" : "keiner")}, Autopilot={_autopilot}, Ziel={_target?.Label}, Transition={_transition}, Docked={_docked}, Clear={ClearanceScale():0.00}";
		_lowestHull = Mathf.Min(_lowestHull, PlayerData.Hull);
		PlayerData.Hull = Mathf.Max(0f, PlayerData.Hull - (impact - PlayerShip.HardImpact) * 0.5f - 2f);
		_sinceHit = 0f;
		_hitFlash = 0.4f;
		_sfx.Play(SfxId.Hit);
		_fx.Burst(point, new Color(1f, 0.7f, 0.3f), 14, 14f);
		_hud.Flash(new Color(1f, 0.2f, 0.1f), 0.35f);
		if (PlayerData.Hull <= 0f) Respawn();
	}

	/// <summary>
	/// Hülle durch Aufprall zerstört (Phase 25: echter Verlust wie im Gefecht): Core-Regel <see cref="ShipLoss.LoseActive"/> — Schiff und Fracht weg, Geld
	/// bleibt, die Person landet an der nächsten eigenen bzw. neutralen Station im eigenen oder einem Leihschiff; die Ansicht setzt um (PlayerShipLost).
	/// </summary>
	void Respawn()
	{
		SyncPlayerData();
		CancelAutopilot();
		if (_miner.Enabled) SetAutoMining(false, "Auto-Mining unterbrochen (Schiff zerstört)");
		_chunks.Clear();
		if (ShipLoss.LoseActive(_session.U, PlayerData, "collision") is null)
		{
			PlayerData.Hull = PlayerData.MaxHull;   // ohne jede Station: nie handlungsunfähig
			_hud.Toast("Schiff zerstört – notdürftig repariert", 3.5f);
		}
	}

	/// <summary>
	/// Ein Spielerschuss ist gefallen: Ton, Laserblitz, bei Treffer Funken – und Rückstoß: Das Schiff wird
	/// vom Asteroiden weggestoßen (echte Geschwindigkeitsänderung, deshalb bremst die Automatik im Haltemodus aktiv).
	/// </summary>
	/// <summary>Phase 29: Kontaktabbau hat eine Portion gelöst — Funken am Bug (bis die Schiffsmodelle drehende Werkzeuge bekommen).</summary>
	void OnContact(Asteroid rock, GoodId good, float units)
	{
		// Runde 19 (Handy-Test d_crops: Funken verdeckten die Werkzeugspitze): kleine Funken an der Felsoberfläche, abwechselnd seitlich neben dem Werkzeug
		var c = new Vector3(rock.Position.X, 0f, rock.Position.Y);
		var n = _player.Position - c; n.Y = 0f; n = n.LengthSquared() < 1e-4f ? Vector3.Back : n.Normalized();
		var side = new Vector3(-n.Z, 0f, n.X) * ((_contactSparks % 2 == 0) ? 1.8f : -1.8f);
		_fx.Burst(c + n * rock.Radius + side, new Color(1f, 0.75f, 0.35f), 4, 6f, 0.3f);
		_contactSparks++;
	}
	int _contactSparks;
	internal int TestContactSparks => _contactSparks;
	internal ContactState TestContactState => _chunks.LastContact;

	void OnShot(Asteroid rock, LaserShot.Result result)
	{
		float units = result.Units;
		var pos = new Vec2(_player.Position.X, _player.Position.Z);
		var toShip = (pos - rock.Position).Normalized();
		var surface = new Vector3(rock.Position.X + toShip.X * rock.Radius, 0, rock.Position.Y + toShip.Y * rock.Radius);

		_sfx.Play(SfxId.Zap);
		_mining.FirePlayer(surface, Time.GetTicksMsec() / 1000.0);
		_player.Velocity += new Vector3(toShip.X, 0, toShip.Y) * MiningRules.RecoilImpulse;
		if (units > 0f) _fx.Burst(surface, GoodColor(result.Good), 5 + (int)units, 7f, 0.5f);
	}

	Color GoodColor(GoodId good) => _session.U.Goods.TryGetValue(good, out var g) ? Color.FromHtml(g.Color) : new Color(1f, 0.75f, 0.3f);

	/// <summary>Ein NPC-Miner hat laut Simulation geschossen. Im Spielersektor zeigen wir Blitz, fliegenden Brocken und Rückstoß.</summary>
	void OnMinerShot(MinerShot shot)
	{
		var shipPos = _view.ShipPosition(shot.Ship);
		if (shipPos is not { } sp) return;
		var rockPos = new Vector3(shot.AsteroidPosition.X, 0, shot.AsteroidPosition.Y);
		var away = (sp - rockPos).Normalized();
		var surface = rockPos + away * shot.AsteroidRadius;

		_mining.NpcShot(shot.Ship, surface, shot.Units, shot.Good, Time.GetTicksMsec() / 1000.0);
		_view.Kick(shot.Ship, away * (MiningRules.RecoilImpulse * 0.4f));   // Rückstoß, verhältnismäßig zum Spielerschiff
		if (shot.Units > 0f) _fx.Burst(surface, GoodColor(shot.Good), 4 + (int)shot.Units, 6f, 0.4f);
	}

	/// <summary>Phase 29: ein NPC-Schürfer hat laut Simulation mit seinem Kontaktwerkzeug eine Portion gelöst — Funken an der Kontaktstelle, kein Rückstoß.</summary>
	void OnContactMined(ContactMined cm)
	{
		var shipPos = _view.ShipPosition(cm.Ship);
		if (shipPos is not { } sp) return;
		var rockPos = new Vector3(cm.AsteroidPosition.X, 0, cm.AsteroidPosition.Y);
		var surface = rockPos + (sp - rockPos).Normalized() * cm.AsteroidRadius;
		_fx.Burst(surface, GoodColor(cm.Good), 3 + (int)cm.Units, 5f, 0.35f);
	}

	// ───────── Flug-HUD: Daten aus der Simulation an die Oberfläche ─────────

	BayView[] _bayViews = Array.Empty<BayView>();
	BayState[] _bayStates = Array.Empty<BayState>();
	/// <summary>Schächte des aktiven Schiffs (Phase 8: mit Spaltlaser kommt der Schacht „Spalter“ dazu).</summary>
	IReadOnlyList<WeaponBay> _bays = WeaponBays.PlayerDefault;
	/// <summary>Fernkampf (AP 2): Trefferchance je Schacht (−1 = keine Vorschau), gesetzt in <c>UpdateBays</c>.</summary>
	float[] _bayChance = System.Array.Empty<float>();
	/// <summary>Nachladeuhr des Spaltlasers in Sekunden (0 = bereit).</summary>
	float _splitReload;
	string _lastSplitIssue = "";
	Vec2? _bayAimPos;      // aktuelles Laserziel (für Winkel/Anzeigen)
	float _bayAimRadius;

	void UpdateHud()
	{
		TickCountdown();
		TickMissileWarning();   // Raketenlenkung: Raketenwarnung (Main.Guidance.cs)
		int commsUnread = SpaceSim.Core.Comms.Comms.Unread(_session.U);   // Runde 40: Comms-Zähler echt (Hamburger-Menü + Kommando-Knopf)
		_hud.Flight.SetCommandBadge(commsUnread);
		_hud.Command.SetCommsBadge(commsUnread);
		// Runde 22 (Handy-Test h3: „Kein Ziel“ neben dem angekündigten Kaperer): ein verschobener Überfall (kam während eines Gefechts fällig) wird ohne neue
		// Warnung neu terminiert — auch dann ist der ankündigende Kaperer Ziel, solange kein anderes gewählt ist
		if (_fight.Target.Value == 0 && !_fight.AtStation && !_fight.AtGate && _docked is null
			&& _session.U.PendingEncounters.Where(p => p.Target == _session.U.PlayerShip && p.Kind == EncounterKind.Raid && p.Source.Value != 0).OrderBy(p => p.DueTick).FirstOrDefault() is { } pr
			&& _pendingTargeted != (pr.Source, pr.DueTick))   // einmal je Ankündigung — danach darf der Spieler frei wählen (z. B. eine Station zum Andocken)
		{
			_pendingTargeted = (pr.Source, pr.DueTick);
			TakeShipTarget(pr.Source);
		}
		var u = _session.U;
		var sector = u.Sectors[u.PlayerSector];
		var pos = new Vec2(_player.Position.X, _player.Position.Z);
		float headingDeg = Mathf.RadToDeg(_player.Heading);
		SpaceSim.Core.Combat.ShieldSectors.SetPlayerBow(u, headingDeg);   // Richtungsschilde: Treffer kommen relativ zum echten Bug
		UpdateBays(sector, pos, headingDeg);

		var d = new FlightHudData
		{
			Hull = PlayerData.Hull,
			HullMax = PlayerData.MaxHull,
			Fuel = PlayerData.TotalFuel,
			FuelCapacity = PlayerData.Stats.FuelCapacity,
			FuelActive = u.Rules.FuelActive,   // Phase 14
			// Tankanzeige: je angenommener Treibstoffart (Core TankInfo)
			FuelLabel = SpaceSim.Core.Flight.TankInfo.For(u, PlayerData) is { Count: > 0 } tl0 ? tl0[0].Short : "Sprit",
			FuelInfo = SpaceSim.Core.Flight.TankInfo.HudLine(u, PlayerData),
			FuelLow = SpaceSim.Core.Flight.TankInfo.For(u, PlayerData) is { Count: > 0 } tl1 && tl1[0].Low,
			// Phase 23: Schild, Leistungsbilanz, Speicherbank und Verteilung echt
			Shield = PlayerData.ShieldNow, ShieldMax = PlayerData.Stats.Shield,
			ShieldSectors = SpaceSim.Core.Combat.ShieldSectors.Fill(u, PlayerData), ShieldFocus = PlayerData.Systems.Focus,   // Richtungsschilde
			PowerOutput = PlayerData.Stats.PowerOutput, PowerDraw = PlayerData.Stats.PowerDraw,
			Charge = PlayerData.Charge, ChargeMax = PlayerData.Stats.PowerStorage, PowerMode = PlayerData.PowerMode,
			Credits = _session.U.WalletOf(PlayerData).Credits,   // Phase 5b: Spielerkasse
			CostsPerMinute = SpaceSim.Core.Simulation.Hangar.RunningCostsPerMinute(u, u.PlayerActor),   // Runde 16
			SectorName = sector.Name,
			FactionName = u.Factions.TryGetValue(sector.Owner, out var f) ? f.Name : "",
			FactionTag = u.Factions.TryGetValue(sector.Owner, out var ft) ? SpaceSim.Core.Model.ActorNames.Tag(u, ft.Id) : "",   // Runde 33: schmaler Sektorchip im Kompakt-HUD
			// Phase 11: Lage und Fahndung (echt aus der Lagekarte und dem Fahndungsregister)
			Security = SecurityInfo.ForSector(u, sector.Id, PlayerData).Summary,
			Wanted = SecurityInfo.HudLine(u) ?? "",
			WantedSevere = SpaceSim.Core.Simulation.Wanted.MaxLevel(u, u.PlayerActor) >= 3,
			Fire = SpaceSim.Core.Combat.DamageInfo.FireWarning(u, PlayerData) ?? "",   // Phase 26
			// Hitze (Core Heat): Balken im Status, Warnzeile
			HeatActive = SpaceSim.Core.Combat.Heat.Active(u), HeatShare = SpaceSim.Core.Combat.Heat.Share(u, PlayerData),
			HeatLocked = SpaceSim.Core.Combat.Heat.Locked(u, PlayerData), HeatWarning = SunHudWarning(u) is { Length: > 0 } sw ? sw : SpaceSim.Core.Combat.Heat.Warning(u, PlayerData),
			Mission = SpaceSim.Core.Missions.MissionMarkers.First(u) is { } mk ? mk.Label : "",   // Runde 41: Auftragszeile (Gold)
			Route = RescueHudLine() is { Length: > 0 } rescueLine ? rescueLine : RouteHudLine(),   // Tankerrettung vor der Mehrpunkt-Route
			Tutorial = SpaceSim.Core.Help.TutorialRules.HudLine(u),   // Hilfe und Tutorial: Ziel des Schritts
			AutopilotOn = _autopilot,
			AutoMineOn = _miner.Enabled,
			TractorOn = _tractorOn,
			FastOn = _fast,
			FastLocked = FastLocked,
			SliderValue = _hud.Flight.SliderValue,
			Speed = _player.Velocity.Length(),
			Bays = _bayViews,
		};

		// Zielkarte: Phase 25 gewähltes Schiff (Schild/Hülle), sonst Autopilot-Ziel, sonst Laserziel
		Vec2? targetWorld = null;
		d.AutoFireOn = _fight.AutoFire;
		d.AutoFireHint = SpaceSim.Core.Combat.PlayerGunnery.WeaponSlots(u, PlayerData).Count > 0 && _docked is null && (u.PendingEncounters.Any(p => p.Target == u.PlayerShip && p.Kind == EncounterKind.Raid)
			|| u.Fights.Of(u.PlayerShip) is { Cause: EncounterCause.Raid });   // Runde 15
		d.HasWeapons = _bays.Any(b => SpaceSim.Core.Combat.PlayerGunnery.SlotOf(b.Key) >= 0);
		d.EnemyNear = SpaceSim.Core.Combat.PlayerCombat.NextEnemy(_session.U, PlayerData, default).Value != 0;
		d.CanSurrender = _docked is null && SpaceSim.Core.Combat.PlayerSurrender.Issue(_session.U) is null;   // Phase 27
		d.SurrenderRelevant = _docked is null && SpaceSim.Core.Combat.PlayerSurrender.Relevant(_session.U);   // Gerätetest Phase 28: Taste auch ohne Fracht, deaktiviert mit Grund
		d.SurrenderReason = SpaceSim.Core.Combat.PlayerSurrender.Issue(_session.U) ?? "";
		d.HitWarning = _fight.Warning(u, pos, headingDeg, Time.GetTicksMsec() / 1000.0);
		// Phase 28: gewählte Station angreifbar? (Kriegsführung an, Waffen an Bord, nicht angedockt, Core-Regel PlayerGunnery.StationIssue)
		var navStation = _targetStation is { } nsid && u.Stations.TryGetValue(nsid, out var nst) && nst.Sector == u.PlayerSector ? nst : null;
		d.CanAttackStation = _docked is null && u.Rules.Warfare && d.HasWeapons && navStation is not null
			&& SpaceSim.Core.Combat.PlayerGunnery.StationIssue(u, PlayerData, navStation) is null;
		d.StationAttackArmed = _fight.StationTarget.Value != 0;
		d.StationAttackInfo = navStation is not null ? SpaceSim.Core.Combat.WarInfo.DefenseWarning(u, navStation, PlayerData) : "";
		// Welle R (R4): Besitzer und Verbrechen/straflos (dieselbe Regel wie die Fahndung)
		d.StationVerdict = navStation is not null && d.CanAttackStation ? SpaceSim.Core.Simulation.AttackVerdict.Lines(u, navStation) : System.Array.Empty<string>();
		d.StationCrime = navStation is not null && d.CanAttackStation && SpaceSim.Core.Simulation.AttackVerdict.Crime(u, navStation);
		// Runde 5: Kräfteverhältnis für die gewählte bzw. angegriffene Station mit Geschützen (Hinweis „Aussichtslos allein – Fregatte oder Flotte nötig“)
		var oddsStation = _fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var oas) ? oas : navStation;
		if (u.Rules.Warfare && _docked is null && d.HasWeapons && _fight.Target.Value == 0 && oddsStation is not null && oddsStation.Sector == u.PlayerSector
			&& SpaceSim.Core.Combat.StationCombat.DefenseOf(u, oddsStation) is not null)
		{
			d.StationOdds = SpaceSim.Core.Combat.WarInfo.SiegeOddsText(u, oddsStation, PlayerData);
			d.StationHopeless = SpaceSim.Core.Combat.WarInfo.SiegeHopeless(u, oddsStation, PlayerData);
		}
		// Phase 31: gewähltes Tor angreifbar?
		var navGate = _targetGate is { } ngid && u.Gates.TryGetValue(ngid, out var ng) && ng.Sector == u.PlayerSector ? ng : null;
		d.CanAttackGate = _docked is null && u.Rules.Warfare && u.Rules.GateCombat && d.HasWeapons && navGate is not null && !_fight.AtGate
			&& SpaceSim.Core.Combat.PlayerGunnery.GateIssue(u, PlayerData, navGate) is null;
		// Runde 17 (Handy-Test: „Verbrechen · Hülle 35…“, „Notbetrieb – nicht an…“ abgeschnitten): kurze Unterzeilen; die Hülle steht auf der Zielkarte
		d.GateAttackInfo = navGate is not null ? "Verbrechen" : "";
		d.GateAttackBlocked = _docked is null && u.Rules.GateCombat && d.HasWeapons && navGate is not null && SpaceSim.Core.Combat.GateCombat.InGrace(u, navGate)
			? $"Notbetrieb {SpaceSim.Core.Combat.GateCombat.GraceLeft(u, navGate) / SimClock.TicksPerSecond / 60}:{SpaceSim.Core.Combat.GateCombat.GraceLeft(u, navGate) / SimClock.TicksPerSecond % 60:00}" : "";   // Runde 14b: Schonfrist
		d.EscapeStatus = SpaceSim.Core.Combat.PlayerCombat.EscapeStatus(u);
		// Stufe A (simpleCombat): kein eigener Kampfmodus — keine Gegnerwahl-/Ergeben-/Folgen-Tasten, keine Fluchtzeile; Ergeben nur über Funk
		d.SimpleCombat = u.Rules.SimpleCombat;
		if (d.SimpleCombat) { d.CanSurrender = false; d.SurrenderRelevant = false; d.EnemyNear = false; d.EscapeStatus = ""; d.AutoFireHint = false; }
		// Ausbau Punkt 1: „Verband greift an“ — Zielschiff, sonst gewählte Station bzw. gewähltes Tor; nur mit bewaffneten eigenen Schiffen in der Nähe
		_wingCmd = null;
		if (_docked is null)
		{
			if (_fight.Target.Value != 0 && u.Ships.TryGetValue(_fight.Target, out var wts) && !wts.IsPlayer)
				_wingCmd = new SpaceSim.Core.Model.AttackCommand(wts.Id, default, default, SpaceSim.Core.Simulation.ThreatMap.Where(u, wts).Sector);
			else if (navStation is not null) _wingCmd = new SpaceSim.Core.Model.AttackCommand(default, navStation.Id, default, navStation.Sector);
			else if (navGate is not null && u.Rules.GateCombat) _wingCmd = new SpaceSim.Core.Model.AttackCommand(default, default, navGate.Id, navGate.Sector);
		}
		d.WingAttack = _wingCmd is not null ? SpaceSim.Core.Combat.FleetAttack.WingLabel(u, _wingCmd) ?? "" : "";
		d.AimAssistVisible = _docked is null && AimTarget() is not null && !u.Rules.SimpleCombat;
		d.AimAssistOn = _aimAssist;
		if (_fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var ast))
		{
			d.TargetName = $"Angriff: {ActorNames.Tagged(u, ast.Owner, ast.Name)}";
			d.TargetPrefix = "Angriff: "; d.TargetNameOptions = SpaceSim.Core.Model.StationNames.Candidates(u, ast);   // Runde 44i: kürzere Formen statt „…“
			d.TargetHasInfo = true;
			d.TargetHostile = true;
			targetWorld = ast.Position;
			d.TargetDistance = Vec2.Distance(pos, ast.Position);
			d.TargetInfo = StationInfoLine(u, ast, pos);   // Runde 14/16: Außenhaut und ob die eigenen Geschütze reichen (kurz)
			// Prüfung Phase 28: kurz genug für die Zielkarte (vorher „… · Schild 250/250…“ abgeschnitten)
			d.TargetCombat = SpaceSim.Core.Combat.WarInfo.StationShort(u, ast);
		}
		else if (_fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var agt))
		{
			d.TargetName = $"Angriff: {SpaceSim.Core.Combat.GateCombat.NameOf(u, agt)}";
			d.TargetHasInfo = true;
			d.TargetHostile = true;
			targetWorld = agt.Position;
			d.TargetDistance = Vec2.Distance(pos, agt.Position);
			d.TargetInfo = $"Entfernung {d.TargetDistance:0} m · Tor";
			if (TargetForecast() is { } gfc) { d.TargetInfo = $"Entfernung {d.TargetDistance:0} m · Treffer {gfc.PercentText}"; d.TargetChanceBand = gfc.Band; }
			d.TargetCombat = SpaceSim.Core.Combat.GateInfo.Short(u, agt);
		}
		else if (_fight.Target.Value != 0 && u.Ships.TryGetValue(_fight.Target, out var ts) && SpaceSim.Core.Combat.PlayerCombat.PositionOf(u, _fight.Target) is { } tsp)
		{
			bool hostile = SpaceSim.Core.Combat.PlayerCombat.IsHostile(u, PlayerData, ts.Id);
			d.TargetName = SpaceSim.Core.Combat.PlayerCombat.Describe(u, ts);
			d.TargetHasInfo = true;
			d.TargetHostile = hostile;
			// Runde 21 (Handy-Test b03: Begleiter „Entfernung 0 m“): die dargestellte Position (Formationsplatz aus dem Materializer), sonst die Core-Position —
			// ein Folger steht im Core beim Führer
			var shown = _view.ShipPosition(ts.Id) is { } vp3 ? new Vec2(vp3.X, vp3.Z) : tsp.Pos;
			targetWorld = shown;
			d.TargetDistance = Vec2.Distance(pos, shown);
			d.TargetInfo = $"Entfernung {d.TargetDistance:0} m" + (hostile ? " · feindlich" : "");
			// Fernkampf (AP 2): Trefferchance der besten Waffe in Farbstufe (ersetzt „feindlich“ — die Zeile ist nur 246 px breit; die rote Zielfarbe sagt es ohnehin)
			if (TargetForecast() is { } tfc) { d.TargetInfo = $"Entfernung {d.TargetDistance:0} m · Treffer {tfc.PercentText}"; d.TargetChanceBand = tfc.Band; }
			d.TargetCombat = CombatController.TargetLine(u, ts);
			d.TargetCaptain = SpaceSim.Core.Simulation.Passengers.DescribeOptions(u, ts) is { Count: > 0 } paxOpts ? paxOpts : SpaceSim.Core.Pilots.PilotBook.CaptainLineOptions(u, ts);   // Piloten: Kapitän mit Rang; Fahrgastsystem: Linienschiff/Taxi zeigen Linie und Auslastung
		}
		else if (_target is { } t)
		{
			d.TargetName = _targetStation is { } tsn && u.Stations.TryGetValue(tsn, out var tst0) ? ActorNames.Tagged(u, tst0.Owner, tst0.Name) : t.Label;   // Phase 29: Kürzel
			if (_targetStation is { } tsn1 && u.Stations.TryGetValue(tsn1, out var tst1)) d.TargetNameOptions = SpaceSim.Core.Model.StationNames.Candidates(u, tst1);   // Runde 44i
			d.TargetHasInfo = true;
			if (t.Sector == u.PlayerSector)
			{
				targetWorld = t.Position;
				d.TargetDistance = Vec2.Distance(pos, t.Position);
				d.TargetInfo = $"Entfernung {d.TargetDistance:0} m";
				// Runde 14 (Handy-Test: „Entfernung 2 m“ am großen HQ): bei Stationen der Abstand zur Außenhaut, die Mitte dahinter
				if (_targetStation is { } tsr && u.Stations.TryGetValue(tsr, out var tsrs) && tsrs.Sector == u.PlayerSector)
					d.TargetInfo = StationInfoLine(u, tsrs, pos);
			}
			else d.TargetInfo = "anderer Sektor – über Gate fliegen";
			// Phase 31: ein gewähltes Tor zeigt seinen Zustand (Hülle/Schild, beschädigt, außer Betrieb mit Wiederanlauf)
			if (_targetGate is { } tg && u.Gates.TryGetValue(tg, out var tgg) && tgg.Sector == u.PlayerSector && SpaceSim.Core.Combat.GateCombat.TypeOf(u, tgg) is not null)
			{
				d.TargetName = SpaceSim.Core.Combat.GateCombat.NameOf(u, tgg);
				d.TargetCombat = SpaceSim.Core.Combat.GateInfo.Short(u, tgg);
			}
			// zweiter Gerätetest Phase 28: eine gewählte Station mit Verteidigung zeigt Hülle/Schild immer (vorher erst nach Angriffsbeginn)
			if (u.Rules.Warfare && _targetStation is { } tsid && u.Stations.TryGetValue(tsid, out var tst) && tst.Sector == u.PlayerSector && !tst.IsBuildSite
				&& SpaceSim.Core.Combat.StationCombat.DefenseOf(u, tst) is not null)
				d.TargetCombat = SpaceSim.Core.Combat.WarInfo.StationShort(u, tst);
		}
		else if (_mineTarget is { } rock && _bayAimPos is { } aim)
		{
			targetWorld = aim;
			d.TargetName = "Laserziel: Asteroid";
			d.TargetDistance = Vec2.Distance(pos, aim) - rock.Radius;
			d.TargetInfo = $"Erz {rock.Ore:0}/{rock.MaxOre:0} · Kante {d.TargetDistance:0} m";
			d.TargetHasInfo = true;
		}
		if (targetWorld is { } tw)
		{
			float rel = FiringArc.Normalize180(FiringArc.Bearing(tw - pos) - headingDeg);
			d.TargetRelBearing = rel;
			d.TargetScreen = _cam.IsPositionBehind(new Vector3(tw.X, 0, tw.Y)) ? null : _cam.UnprojectPosition(new Vector3(tw.X, 0, tw.Y));
			// Phase 25: mit Schiffsziel zählt der erste Waffenschacht, sonst wie bisher der Laser
			int ai = _bays.Count > 0 && _bays[0].Key is "jump" or "cloak" or "gas" ? _bays.Count : 0;   // Sprung/Tarnung haben keinen Feuerwinkel
			if (d.TargetCombat.Length > 0)
				for (int k = 0; k < _bays.Count; k++) if (SpaceSim.Core.Combat.PlayerGunnery.SlotOf(_bays[k].Key) >= 0) { ai = k; break; }
			var bay = ai < _bays.Count ? _bays[ai] : WeaponBays.PlayerDefault[0];
			var aimAt = d.TargetCombat.Length > 0 ? tw : _bayAimPos;
			d.TargetInArc = _bayStates.Length > ai && _bayStates[ai] is BayState.Ready or BayState.Reloading;
			d.TargetArc = _bayStates.Length > ai && _bayStates[ai] == BayState.OutsideArc && aimAt is { } a
				? TurnHintText(bay, headingDeg, pos, a)
				: _bayStates.Length > ai && _bayStates[ai] == BayState.Ready ? $"Im Feuerwinkel: {bay.Name}" : "";
		}
		// Gerätetest Phase 28 (Runde 4): Station mit Geschützen gewählt — klare Lage „in Geschützreichweite“/„außerhalb“ (Abstand zur Mitte, wie die Schussregel)
		if (u.Rules.Warfare && (_fight.AtStation ? _fight.StationTarget : _targetStation) is { } rsid && rsid.Value != 0 && u.Stations.TryGetValue(rsid, out var rst)
			&& rst.Sector == u.PlayerSector && _fight.Target.Value == 0 && SpaceSim.Core.Combat.WarInfo.RangeShort(u, rst, PlayerData, pos) is { Length: > 0 } rs
			&& d.TargetArc.Length == 0)
			d.TargetArc = rs;
		// Baustellen-Paket: eine gewählte Baustelle zeigt auf der Zielkarte Baustand-Balken, Bauschiff/Montage und die fehlenden Waren (Core: ConstructionInfo)
		if (_fight.Target.Value == 0 && !_fight.AtStation && _targetStation is { } ssid && u.Stations.TryGetValue(ssid, out var sst) && sst.Sector == u.PlayerSector
			&& ConstructionInfo.Of(u, sst) is { Abandoned: false } sinfo)
		{
			d.TargetName = ActorNames.Tagged(u, sst.Owner, ConstructionInfo.Tag(u, sst) ?? sst.Name);
			d.TargetNameOptions = new[] { d.TargetName, ConstructionInfo.Tag(u, sst) ?? sst.Name };
			d.TargetSite = sinfo.Overall;
			d.TargetArc = sinfo.BuilderShip.Value == 0 ? "Kein Bauschiff"
				: sinfo.Assembling ? $"Bauschiff #{sinfo.BuilderShip.Value} · Montage noch {sinfo.AssemblyLeftSeconds} s"
				: $"Bauschiff #{sinfo.BuilderShip.Value} · " + (sinfo.Missing.Any() ? "wartet auf Material" : "fliegt an");
			var miss = sinfo.Missing.ToList();
			var opts = new List<string>();
			if (miss.Count > 0)
			{
				opts.Add("Fehlt: " + string.Join(", ", miss.Take(3).Select(l => $"{l.Required - l.Delivered:0} {l.Name}")) + (miss.Count > 3 ? " …" : ""));
				opts.Add($"Fehlt: {miss.Count} Waren");
			}
			else opts.Add("Material komplett");
			d.TargetCaptain = opts;
		}

		// Runde 16: Munition/Raketen leer im Gefecht — sichtbar auf der Zielkarte und einmal als Hinweis (vorher schwieg der Massetreiber ohne Erklärung)
		{
			bool fighting = u.Fights.Of(PlayerData.Id) is not null;
			string dep = fighting ? SpaceSim.Core.Combat.PlayerGunnery.DepletedText(u, PlayerData) : "";
			if (dep.Length > 0 && d.TargetArc.Length == 0) d.TargetArc = dep;
			if (dep.Length > 0 && dep != _lastDepleted)
				_hud.Toast(dep + ". Nachladen: Werft oder Polizeiwache (Reparatur → Munition).", 4f);
			_lastDepleted = dep;
		}

		// Kontexttaste: nahe Station „Andocken“, am Gate „Springen“
		// Runde 20: das gewählte Ziel hat Vorrang (Core: ContextChoice) — mit gewähltem Tor kein „Andocken“ an einer nahen Station
		var ownHail = OwnTargetForHail();   // Verbandsrunde: eigenes Schiff als Ziel → Kontexttaste „Funk“ (Befehl geben, wechseln)
		var ctx = ownHail is null ? Context() : (Kind: ContextKind.None, Id: 0);
		if (ownHail is { } oh && u.Ships.TryGetValue(oh, out var ohs))
		{
			d.ContextVerb = "Funk";
			d.ContextNameOptions = new[] { SpaceSim.Core.Model.ShipNames.Display(u, ohs), $"#{oh.Value}" };
		}
		else if (ctx.Kind == ContextKind.Dock && u.Stations.TryGetValue(new StationId(ctx.Id), out var cst))
		{
			d.ContextLabel = SpaceSim.Core.Simulation.Docking.Allows(u, cst, PlayerData) ? $"Andocken: {cst.Name}" : $"Zu klein: {cst.Name}";   // Phase 30
			// Runde 44i (Handytest u19/u21: „Andocken: Hauptquartier – Födera…“): kürzere Namensformen, notfalls zweizeilig
			d.ContextVerb = SpaceSim.Core.Simulation.Docking.Allows(u, cst, PlayerData) ? "Andocken" : "Zu klein";
			d.ContextNameOptions = SpaceSim.Core.Model.StationNames.Candidates(u, cst);
		}
		else if (ctx.Kind == ContextKind.Handover && u.Stations.TryGetValue(new StationId(ctx.Id), out var csite))
		{
			d.ContextVerb = "Material übergeben";
			d.ContextNameOptions = SpaceSim.Core.Model.StationNames.Candidates(u, csite);
			d.ContextLabel = $"Material übergeben: {csite.Name}";
		}
		else if (ctx.Kind == ContextKind.Carrier && u.Ships.TryGetValue(new ShipId(ctx.Id), out var ccar))
		{
			d.ContextVerb = "Im Träger landen";
			d.ContextNameOptions = new[] { SpaceSim.Core.Model.ShipNames.Display(u, ccar), $"#{ccar.Id.Value}" };
			d.ContextLabel = $"Im Träger landen: {SpaceSim.Core.Model.ShipNames.Display(u, ccar)}";
		}
		else if (ctx.Kind == ContextKind.Jump && u.Gates.TryGetValue(new GateId(ctx.Id), out var cg))
			d.ContextLabel = $"Springen: {u.Sectors[u.Gates[cg.Target].Sector].Name}";

		// Feuerwinkel-Kegel um das Schiff: Bildschirmwinkel der Nase direkt projiziert (stimmt mit gedrehter Kamera)
		d.ShipScreen = _cam.IsPositionBehind(_player.Position) ? null : _cam.UnprojectPosition(_player.Position);
		if (d.ShipScreen is { } sp0)
		{
			var nose = Vector3.Forward.Rotated(Vector3.Up, _player.Heading);
			var sp1 = _cam.UnprojectPosition(_player.Position + nose * 10f);
			d.ShipScreenNoseDeg = Mathf.RadToDeg(Mathf.Atan2(sp1.Y - sp0.Y, sp1.X - sp0.X));
		}

		int ready = 0, fire = 0;
		var bays = _bays;
		for (int i = 0; i < _bayViews.Length; i++)
		{
			if (bays[i].Key is "tractor" or "split" or "contact" or "jump" or "cloak" or "gas") continue;   // Traktor ist Umschalter, der Spalter feuert nur einzeln; Sprung/Tarnung sind keine Waffen
			fire++;
			if (_bayStates[i] == BayState.Ready) ready++;
		}
		d.ReadyBays = ready;
		d.FireBays = fire;
		d.InCombat = _session.U.Fights.Of(PlayerData.Id) is not null;   // Runde 34b: Schicht im Gefecht festhalten
		// HUD-Neu: Gruppen des Daumenbogens (Core: BayGroups) mit ihrem Zustand aus den Schachtzuständen
		_groups = SpaceSim.Core.Weapons.BayGroups.Of(_session.U, PlayerData, bays);
		var gv = new List<GroupView>(_groups.Count);
		foreach (var g in _groups)
		{
			if (!g.Combat)
			{
				var v = _bayViews[g.Members[0]];
				gv.Add(new GroupView { Key = bays[g.Members[0]].Key == "laser" ? "mining_laser" : bays[g.Members[0]].Key, Label = v.Name, Sub = v.Detail, State = v.State, Reload = v.Reload, Combat = false, On = bays[g.Members[0]].Key == "tractor" && (_tractorOn || CurrentTow is not null) || bays[g.Members[0]].Key == WeaponBays.Cloak.Key && PlayerData.Cloaked || bays[g.Members[0]].Key == WeaponBays.Jammer.Key && PlayerData.JammerOn
					|| bays[g.Members[0]].Key == WeaponBays.Fighters.Key && SpaceSim.Core.Combat.Carriers.Launched(_session.U, PlayerData.Id).Count > 0 });
				continue;
			}
			int rdy = g.Members.Count(m => _bayStates[m] == BayState.Ready);
			BayState st = rdy > 0 ? BayState.Ready : g.Members.Any(m => _bayStates[m] == BayState.Aligning) ? BayState.Aligning : g.Members.Any(m => _bayStates[m] == BayState.OutsideArc) ? BayState.OutsideArc
				: g.Members.Any(m => _bayStates[m] == BayState.Reloading) ? BayState.Reloading : g.Members.All(m => _bayStates[m] == BayState.NoAmmo) ? BayState.NoAmmo : BayState.NoTarget;
			float rel = g.Members.Max(m => _bayViews[m].Reload);
			gv.Add(new GroupView { Key = g.Key, Label = g.Label, Sub = st == BayState.Aligning ? "richtet aus" : g.Members.Where(m => _bayChance[m] >= 0f).Select(m => _bayChance[m]).DefaultIfEmpty(-1f).Max() is var gch and >= 0f ? $"{rdy}/{g.Members.Count} · {gch * 100f:0} %" : $"{rdy}/{g.Members.Count} bereit", State = st, Reload = rel, Combat = true });
		}
		d.Groups = gv;
		FillCargoAndScan(d);   // UI-Umbau: Fracht im Status, Zähler in Kopfleiste und an „☰ Sektor“, Scanliste

		_hud.Flight.Refresh(d);
	}

	/// <summary>Zustände der Waffenschächte als reine Core-Funktion (FiringArc) auswerten.</summary>
	void UpdateBays(Sector sector, Vec2 pos, float headingDeg)
	{
		_bays = WeaponBays.For(_session.U, PlayerData);   // Phase 25: ein Schacht je Kampfwaffe
		_fight.Validate(_session.U);
		var bays = _bays;
		_bayViews = new BayView[bays.Count];
		_bayStates = new BayState[bays.Count];
		_bayChance = Enumerable.Repeat(-1f, bays.Count).ToArray();
		for (int i = 0; i < bays.Count; i++)
		{
			var bay = bays[i];
			Vec2? target = null;
			float radius = 0f;
			bool splitTooFar = false;
			bool reloaded = true;
			int wslot = SpaceSim.Core.Combat.PlayerGunnery.SlotOf(bay.Key);
			if (wslot >= 0)
			{
				// Phase 25: Kampfwaffe — Zustand aus der Core-Regel (Ziel, Reichweite, Munition, Nachladen, Leistung, Winkel)
				// Phase 28: mit scharfer Station ohne Schiffsziel zählt die Station
				var wst = _fight.AtStation ? SpaceSim.Core.Combat.PlayerGunnery.StateAtStation(_session.U, PlayerData, wslot, headingDeg, _fight.StationTarget)
					: _fight.AtGate ? SpaceSim.Core.Combat.PlayerGunnery.StateAtTarget(_session.U, PlayerData, wslot, headingDeg, SiegeRef.Of(_fight.GateTarget))   // Phase 31
					: CombatController.StateOf(_session.U, PlayerData, bay, headingDeg, _fight.Target);
				var tpos = _fight.AtStation && _session.U.Stations.TryGetValue(_fight.StationTarget, out var atSt) ? atSt.Position
					: _fight.AtGate && _session.U.Gates.TryGetValue(_fight.GateTarget, out var atG) ? atG.Position
					: SpaceSim.Core.Combat.PlayerCombat.PositionOf(_session.U, _fight.Target)?.Pos;
				_bayStates[i] = wst;
				string wdetail = wst switch
				{
					BayState.Ready => "FEUER",
					BayState.OutsideArc when tpos is { } tp => TurnHintText(bay, headingDeg, pos, tp),
					BayState.Reloading => "lädt nach",
					BayState.Aligning => "richtet aus",   // Türme richten aus: der Turm dreht noch zum Ziel
					BayState.NoPower => SpaceSim.Core.Combat.Heat.Locked(_session.U, PlayerData) ? "überhitzt" : "keine Leistung",
					BayState.NoAmmo => "keine Munition",
					_ => _fight.Target.Value == 0 && !_fight.AtStation && !_fight.AtGate ? "kein Ziel"
						: !_fight.AtStation && _session.U.Ships.TryGetValue(_fight.Target, out var tgs) && SpaceSim.Core.Combat.PlayerCombat.TargetIssueShort(_session.U, PlayerData, tgs) is { } why
							? why   // Runde 20: Grund aus der Core-Regel (vorher „Ziel angedockt“ geraten)
							: "außer Reichweite",
				};
				string wplace = (bay.IsTurret ? "Turm · 360°" : $"{FacingName(bay.Facing)} · ±{(int)bay.ArcDegrees}°") + $" · {bay.Range:0} m";
				// Phase 25 (Korrektur): lange Modulnamen auf das letzte Wort kürzen („Kinetisches Geschütz“ → „Geschütz“), damit sie in die Taste passen
				string wname = ShortBayName(bay.Name);
				// Gerätetest Phase 28: Raketenvorrat auf der Bucht („Raketen 6/6“)
				if (wslot < PlayerData.Fit.Count && PlayerData.Fit[wslot] is { } wkey && _session.U.Modules.TryGetValue(wkey, out var wmod) && SpaceSim.Core.Combat.Missiles.IsMissile(wmod))
					wplace = $"{SpaceSim.Core.Combat.Missiles.Loaded(_session.U, PlayerData):0}/{PlayerData.Stats.MissileCapacity:0} Rak. · {bay.Range:0} m";   // Runde 18: kurz (vorher „Vorrat 12/12 · 11…“)
				// Fernkampf (AP 2): Trefferchance der Waffe auf das gewählte Ziel bei seinem Abstand (Core FireForecast → Hit.Chance), Farbstufe grün/gelb/grau
				Color? wcol = null;
				if (wst == BayState.Ready && SlotForecast(wslot) is { } wfc) { wdetail = $"FEUER · {wfc.PercentText}"; wcol = Ui.Hud.ChanceColor(wfc.Band); _bayChance[i] = wfc.Chance; }
				_bayViews[i] = new BayView { Name = wname, Place = wplace, Detail = wdetail, State = wst, DetailColor = wcol,
					Reload = SpaceSim.Core.Combat.PlayerGunnery.ReloadProgress(_session.U, PlayerData, wslot), Facing = bay.Facing, ArcDegrees = bay.ArcDegrees };
				continue;
			}
			if (JumpCloakBay(i, bay)) continue;   // Sprungantrieb, Tarnfeld (Main.JumpCloak.cs)
			if (GasBay(i, bay)) continue;   // Gasernte (Main.Gas.cs)
			if (CounterBay(i, bay)) continue;   // Raketenlenkung: Täuschkörper, Störsender (Main.Guidance.cs)
			if (CarrierBay(i, bay)) continue;   // Träger: Bordjäger (Main.Carrier.cs)
			if (TowBay(i, bay)) continue;   // Abschleppen: Taste „Traktor“ bei gewähltem Schiff/Schlepp (Main.Towing.cs)
			if (bay.Key == WeaponBays.Contact.Key)
			{
				// Phase 29: Kontaktwerkzeug — reine Anzeige, Zustand aus der Core-Regel (OreChunks.Contact im selben Bild)
				var cs = _chunks.LastContact;
				var cst = cs is ContactState.Mining or ContactState.Released ? BayState.Ready : cs == ContactState.HoldFull ? BayState.NoAmmo : cs == ContactState.Anchoring ? BayState.Reloading : BayState.NoTarget;
				_bayStates[i] = cst;
				// Phase 32: Ankerzustand („verankert“, „Anker fliegt“ mit Fortschritt, kurz nach einem Abriss der Grund)
				bool anchors = SpaceSim.Core.Mining.MiningAnchor.Active(_session.U);
				string? broke = _anchorBrokeLeft > 0f ? _anchorBrokeShort : null;
				float prog = cs == ContactState.Anchoring ? Mathf.Clamp(PlayerData.AnchorProgress / Mathf.Max(1, _session.U.Rules.AnchorTicks), 0f, 1f) : 1f;
				_bayViews[i] = new BayView { Name = anchors && PlayerData.AnchorRock != 0 ? "Lösen" : cs == ContactState.Released ? "Ankern" : bay.Name, Place = "Bug · Kontakt", Detail = WeaponBays.ContactText(cs, anchors, broke), State = cst, Reload = prog, Facing = bay.Facing, ArcDegrees = bay.ArcDegrees };
				continue;
			}
			if (bay.Key == "laser")
			{
				var aim = _mineTarget ?? _chunks.Nearest(sector, pos, MiningRules.LaserRange);
				target = aim?.Position;
				radius = aim?.Radius ?? 0f;
				reloaded = _chunks.Ready;
				if (i == 0) { _bayAimPos = target; _bayAimRadius = radius; }
			}
			else if (bay.Key == WeaponBays.Splitter.Key)
			{
				// Spalter: gewähltes oder nächstes Erz-Ziel, eigene Nachladeuhr; geschossen wird nur in Nahdistanz (EconomyRules.SplitRange)
				var aim = _mineTarget ?? _chunks.Nearest(sector, pos, MiningRules.LaserRange);
				target = aim?.Position;
				radius = aim?.Radius ?? 0f;
				reloaded = _splitReload <= 0f;
				splitTooFar = aim is not null && Vec2.Distance(pos, aim.Position) - aim.Radius > _session.U.Rules.SplitRange;
			}
			else if (bay.Key == WeaponBays.Salvager.Key)
			{
				// Phase 26: Bergungsgreifer — Ziel ist das gewählte bzw. nächste Wrack mit Modulen in Reichweite
				target = _salvage.Current(_session.U, pos, wantModules: true)?.Position;
			}
			else   // Traktor: Ziel ist die nächste Beute in Reichweite (Erzbrocken, sonst Wrack/Frachtbehälter mit Fracht — Phase 26)
			{
				OreChunk? best = null; float bd = bay.Range;
				foreach (var c in _chunks.Chunks)
				{
					float dd = Vec2.Distance(c.Position, pos);
					if (dd <= bd) { bd = dd; best = c; }
				}
				target = best?.Position ?? _salvage.Current(_session.U, pos, wantModules: false)?.Position;
			}
			float progress = bay.Key == WeaponBays.Splitter.Key ? 1f - _splitReload / WeaponBays.SplitReloadSeconds : _chunks.ReloadProgress;
			var st = FiringArc.State(bay, headingDeg, pos, target, radius, reloaded, progress);
			if (splitTooFar && bay.Key == WeaponBays.Splitter.Key && st != BayState.Reloading) st = BayState.NoTarget;   // zu weit: nicht feuerbereit
			_bayStates[i] = st;
			string place = bay.IsTurret ? "Turm · 360°" : $"{FacingName(bay.Facing)} · ±{(int)bay.ArcDegrees}°";
			string detail = st switch
			{
				BayState.Ready => bay.Key == "tractor" ? (_tractorOn ? "AN" : "aus") : bay.Key == "laser" && _mineTarget is null ? "FEUER · nächster Fels" : "FEUER",   // Gerätetest: ohne gewähltes Ziel sagen, worauf er schießt
				BayState.OutsideArc => TurnHintText(bay, headingDeg, pos, target!.Value),
				BayState.Reloading => "lädt nach",
				_ => bay.Key == "tractor" ? "keine Beute" : "kein Ziel",
			};
			if (splitTooFar && bay.Key == WeaponBays.Splitter.Key && st == BayState.NoTarget) detail = "zu weit – näher ran";   // passt in den Knopf (kurzer Text); die Meldung nennt „zu weit — näher ran“
			if (bay.Key == WeaponBays.Salvager.Key) detail = st == BayState.Ready ? "BERGEN" : st == BayState.NoTarget ? "kein Wrack" : detail;
			_bayViews[i] = new BayView { Name = bay.Name, Place = place, Detail = bay.Key == WeaponBays.Splitter.Key && st == BayState.Ready ? "SPALTEN" : detail, State = st, Reload = progress, Facing = bay.Facing, ArcDegrees = bay.ArcDegrees };
		}
	}

	/// <summary>
	/// Kurzname einer Waffe für die Schachttaste: lange Namen aufs letzte Wort („Kinetisches Geschütz“ → „Geschütz“, Phase 25), Phase 26 (Prüfung): zusammengesetzte
	/// Waffenwörter auf ihren ersten Teil („Laserkanone“ → „Laser“), damit der Name die Taste nicht ausfüllt.
	/// </summary>
	public static string ShortBayName(string name)
	{
		// HUD-Neu: Größen-/Stufenzusatz („Laserkanone M“, „… Mk2“) bleibt erhalten, gekürzt wird das Wort davor → „Laser M“
		int sp = name.LastIndexOf(' ');
		if (sp > 0 && name.Length - sp - 1 is >= 1 and <= 3 && name.Length > 9)
		{
			string tier = name[(sp + 1)..] switch { "Mk2" => "II", "Mk3" => "III", "Mk4" => "IV", var t => t };
			string head = ShortBayName(name[..sp]);
			if (head == "Raketen") head = "Rakete";
			return head + " " + tier;
		}
		if (name.Length > 13 && name.LastIndexOf(' ') > 0) name = name[(name.LastIndexOf(' ') + 1)..];
		foreach (var suffix in new[] { "kanone", "geschütz", "werfer" })
			if (name.Length > 9 && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) && name.Length - suffix.Length >= 3) return name[..^suffix.Length];
		return name;
	}

	static string FacingName(Facing f) => f switch
	{
		Facing.Bow => "Bug", Facing.Port => "Backbord", Facing.Starboard => "Steuerbord", _ => "Heck",
	};

	/// <summary>Drehhinweis als Text: „◀ 41° drehen“ (links/Backbord) bzw. „▶ 41° drehen“.</summary>
	static string TurnHintText(WeaponBay bay, float headingDeg, Vec2 pos, Vec2 target)
	{
		float h = FiringArc.TurnHintDegrees(bay, headingDeg, pos, target);
		if (h > 0.5f) return $"◀ {h:0}° drehen";
		if (h < -0.5f) return $"▶ {-h:0}° drehen";
		return "drehen";
	}

	/// <summary>Finger auf einer Waffenschacht-Taste: Laser feuert einen Schuss (nur bereit und im Winkel), Traktor ist Umschalter.</summary>
	void OnBayDown(int index)
	{
		var bays = _bays;
		if (index < 0 || index >= bays.Count) return;
		if (_docked != null || _hud.AnyModalOpen) return;
		if (bays[index].Key == WeaponBays.Jump.Key || bays[index].Key == WeaponBays.Cloak.Key) { JumpCloakDown(bays[index].Key); return; }   // Sprungantrieb, Tarnfeld
		if (bays[index].Key == WeaponBays.Gas.Key) { GasDown(); return; }   // Gasernte: Umschalter
		if (bays[index].Key == WeaponBays.Fighters.Key) { CarrierDown(); return; }   // Träger: Bordjäger starten/zurückrufen
		if (bays[index].Key == WeaponBays.Flares.Key || bays[index].Key == WeaponBays.Jammer.Key) { CounterDown(bays[index].Key); return; }   // Raketenlenkung
		if (bays[index].Key == WeaponBays.Splitter.Key) { FireSplitter(index); return; }
		if (bays[index].Key == WeaponBays.Salvager.Key) { GrabSalvage(); return; }
		if (bays[index].Key == WeaponBays.Contact.Key)
		{
			// Phase 32: verankert → die Taste löst die Anker
			if (PlayerData.AnchorRock != 0)
			{
				int held = PlayerData.AnchorRock;
				SpaceSim.Core.Mining.MiningAnchor.Release(_session.U, PlayerData, _session.U.PlayerSector, "released");
				_chunks.HoldOff(held);   // Runde 20: kein selbsttätiger Neuanker, solange der Bug am selben Fels bleibt
				if (_miner.Enabled) SetAutoMining(false, "Auto-Mining aus (Anker gelöst)");
				return;
			}
			// Runde 20: nach „Lösen“ mit Bug am Fels — die Taste heißt „Ankern“ und setzt die Harpunen wieder
			if (_chunks.LastContact == ContactState.Released) { _chunks.Rearm(); _hud.Toast("Ankern: Harpunen werden geschossen"); return; }
			_hud.Toast(SpaceSim.Core.Mining.MiningAnchor.Active(_session.U)
				? "Bohrer: mit dem Bug langsam (Schub unter 30 %) an den Asteroiden – die Harpunen verankern das Schiff, dann läuft der Abbau."
				: "Bohrer: mit dem Bug an den Asteroiden fliegen – der Abbau läuft bei Kontakt von selbst.");
			return;
		}
		if (SpaceSim.Core.Combat.PlayerGunnery.SlotOf(bays[index].Key) is int ws and >= 0)
		{
			bool armedNow = ArmSelectionForFire();   // Kampf „Feuer sofort“: gewählte Station/gewähltes Tor ist sofort Ziel
			bool fired = FireWeapon(ws, quiet: false);
			if (armedNow) FinishSelectionFire(fired);
			return;
		}
		if (bays[index].Key == "tractor")
		{
			if (TowDown()) return;   // Abschleppen: gewähltes Schiff verbinden bzw. Schlepp lösen
			_tractorOn = !_tractorOn;
			_sfx.Play(SfxId.Click);
			_hud.Toast(_tractorOn ? "Traktorstrahl an" : "Traktorstrahl aus");
			return;
		}
		switch (_bayStates[index])
		{
			case BayState.Ready: _fireRequested = true; break;
			case BayState.OutsideArc:
				if (_bayAimPos is { } a) Hint(TurnHintText(bays[index], Mathf.RadToDeg(_player.Heading), new Vec2(_player.Position.X, _player.Position.Z), a));
				break;
			case BayState.Reloading: break;   // lädt noch – ein weiterer Schuss ist nicht möglich
			case BayState.Aligning: Hint("Geschütz richtet aus …"); break;
			default: Hint("Kein Ziel in Reichweite"); break;
		}
	}

	/// <summary>
	/// Phase 8: Spaltschuss des Spaltlasers (Asteroidenbrecher) auf das Laserziel — gleiche Core-Regel wie bei NPC-Brechern
	/// (<see cref="AsteroidSplitter.Fire"/>): Fragmente erscheinen über den gespiegelten Asteroiden der Sektoransicht.
	/// </summary>
	public bool FireSplitter(int index)
	{
		_lastSplitIssue = "";
		if (index < 0 || index >= _bayStates.Length) { _lastSplitIssue = "kein Schacht"; return false; }
		if (_bayStates[index] == BayState.Reloading) { _lastSplitIssue = "lädt nach"; return false; }
		var aim = _mineTarget ?? _chunks.Nearest(_session.U.Sectors[_session.U.PlayerSector], new Vec2(_player.Position.X, _player.Position.Z), MiningRules.LaserRange);
		if (aim is null) { Hint("Kein Ziel in Reichweite"); return false; }
		SyncPlayerData();
		var (frags, issue) = AsteroidSplitter.Fire(_session.U, PlayerData, aim.Id);
		if (frags is null) { _lastSplitIssue = issue ?? "Spalten nicht möglich"; Hint(_lastSplitIssue); _sfx.Play(SfxId.Click); return false; }
		_splitReload = WeaponBays.SplitReloadSeconds;
		_mineTarget = frags.OrderByDescending(f => f.Ore).First();
		_sfx.Play(SfxId.Zap);   // Strahl baut sich auf; Trümmer, Staub und Knall folgen beim Bersten (StartSplitEffect)
		_hud.Toast($"Asteroid gespalten: {frags.Count} Fragmente");
		return true;
	}

	/// <summary>Phase 26: Schacht „Bergen“ — ein Modul aus dem gewählten/nächsten Wrack bergen (Core-Regel <see cref="Wrecks.TakeModule"/>). true = geborgen.</summary>
	public bool GrabSalvage()
	{
		SyncPlayerData();
		bool ok = _salvage.Grab(_session.U, PlayerData);
		_sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		_hud.Toast(_salvage.LastMessage);
		return ok;
	}

	/// <summary>
	/// HUD-Neu: Gruppenknopf — eine Kampfgruppe feuert alle ihre bereiten Schächte (dieselbe Regel wie FEUER, <see cref="WeaponBays.ReadyToFire"/>, auf die
	/// Gruppe beschränkt); eine Bergbaugruppe wirkt wie ihr einziger Schacht (Laser, Traktor, Bohrer/Anker, Spalter, Bergen).
	/// </summary>
	void OnGroupDown(int index)
	{
		if (index < 0 || index >= _groups.Count) return;
		var g = _groups[index];
		if (!g.Combat) { OnBayDown(g.Members[0]); return; }
		if (_docked != null || _hud.AnyModalOpen) return;
		bool armedNow = ArmSelectionForFire();
		var members = new HashSet<int>(g.Members);
		bool any = false;
		foreach (int i in WeaponBays.ReadyToFire(_bays, _bayStates))
			if (members.Contains(i) && SpaceSim.Core.Combat.PlayerGunnery.SlotOf(_bays[i].Key) is int ws and >= 0 && FireWeapon(ws, quiet: true)) any = true;
		if (armedNow) FinishSelectionFire(any);
		if (!any) Hint($"{g.Label}: keine Waffe bereit und im Winkel");
		LastGroupFired = any ? g.Label : "";
	}
	List<SpaceSim.Core.Weapons.BayGroup> _groups = new();
	/// <summary>Selbsttest: zuletzt gefeuerte Gruppe („“ = keine) und Gruppen.</summary>
	internal string LastGroupFired { get; private set; } = "";
	internal IReadOnlyList<SpaceSim.Core.Weapons.BayGroup> TestGroups => _groups;
	internal void TestGroupDown(int i) => OnGroupDown(i);

	/// <summary>„Alle Feuer“: löst nur bereite Waffen im Winkel aus (hier: der Laser).</summary>
	void FireReadyBays(int from = 0)
	{
		bool armedNow = ArmSelectionForFire();
		var bays = _bays;
		bool any = false;
		// Runde 34b (Prüfung B8): eine Kernregel für „Alle Feuer“ und die Sammeltaste (bereit = geladen, im Feuerwinkel, mit Ziel)
		foreach (int i in WeaponBays.ReadyToFire(bays, _bayStates, from))
		{
			if (SpaceSim.Core.Combat.PlayerGunnery.SlotOf(bays[i].Key) is int ws and >= 0) { if (FireWeapon(ws, quiet: true)) any = true; }
			else { _fireRequested = true; any = true; }
		}
		if (armedNow) FinishSelectionFire(any);
		if (!any) Hint("Keine Waffe bereit und im Winkel");
	}

	/// <summary>Phase 25: ein Schuss einer Kampfwaffe auf das gewählte Ziel (Core-Regel <see cref="SpaceSim.Core.Combat.PlayerGunnery.TryFire"/>). true = gefeuert.</summary>
	bool FireWeapon(int slot, bool quiet)
	{
		if (_docked != null || _hud.AnyModalOpen) return false;
		SyncPlayerData();
		var r = _fight.Fire(_session.U, PlayerData, slot, Mathf.RadToDeg(_player.Heading));
		if (r.Result == SpaceSim.Core.Combat.GunResult.Fired)
		{
			_sfx.Play(SfxId.Zap);
			return true;
		}
		if (!quiet && r.Result != SpaceSim.Core.Combat.GunResult.Reloading) Hint(r.Message);
		return false;
	}

	/// <summary>Phase 25: Dauerfeuer bzw. „Alle Feuer“ für die Kampfwaffen: jede bereite Waffe im Winkel schießt.</summary>
	void FireCombatBays(bool quiet)
	{
		if (_fight.Target.Value == 0 && !_fight.AtStation && !_fight.AtGate) return;
		var bays = _bays;
		for (int i = 0; i < bays.Count && i < _bayStates.Length; i++)
			if (_bayStates[i] == BayState.Ready && SpaceSim.Core.Combat.PlayerGunnery.SlotOf(bays[i].Key) is int ws and >= 0) FireWeapon(ws, quiet);
	}

	/// <summary>Phase 28: „Station angreifen“ bestätigt — die Waffen schießen auf die gewählte Station (bis ein Schiff gewählt wird oder das Ziel wechselt).</summary>
	SpaceSim.Core.Model.AttackCommand? _wingCmd;

	/// <summary>Ausbau Punkt 1: „Verband greift an“ — bewaffnete eigene Schiffe (Verband des aktiven Schiffs, freie im Sektor) bekommen den Angriffsbefehl.</summary>
	void OrderWingAttack()
	{
		if (_session is null || _wingCmd is null) return;
		int n = SpaceSim.Core.Combat.FleetAttack.OrderWing(_session.U, _wingCmd, out var msg);
		if (n > 0) _hud.Alert(msg, 5f); else _hud.Toast(msg);
	}

	void ArmStationAttack()
	{
		if (_targetStation is not { } sid || !_session.U.Stations.TryGetValue(sid, out var st)) return;
		if (SpaceSim.Core.Combat.PlayerGunnery.StationIssue(_session.U, PlayerData, st) is { } issue) { _hud.Toast(issue, 3f); return; }
		_fight.ClearTarget();
		_fight.ArmStation(sid);
		// Spielerkontrolle (2026-12-12): der Angriff wählt nur das Ziel — Feuern (FEUER/Dauerfeuer) und Ausrichtung entscheidet der Spieler
		AttackCrimeHint(st);
	}

	/// <summary>
	/// Kampf „Feuer sofort“ (docs/KAMPF.md): höchstens ein kurzer Hinweis — nur wenn der Angriff ein Verbrechen ist (Besitzer und fahndende Fraktionen);
	/// Gegenwehr, Kräfte und Kapitulationsschwelle stehen auf der Zielkarte.
	/// </summary>
	void AttackCrimeHint(Station st)
	{
		if (SpaceSim.Core.Simulation.AttackVerdict.Crime(_session.U, st)) _hud.Toast(LastAttackHint = SpaceSim.Core.Simulation.AttackVerdict.Sentence(_session.U, st), 4f);
	}

	/// <summary>Kapitulation (docs/KAMPF.md): Hinweis beim Angriff — ab welcher Hülle die Station aufgeben kann, sonst wird sie bei 0 zerstört.</summary>
	string CapitulationHint(Station st)
	{
		var u = _session.U;
		if (!u.Rules.StationCapitulation) return "";
		if (SpaceSim.Core.Combat.Capitulation.IsPirate(u, st))
			return SpaceSim.Core.Simulation.BanditPunitive.Allowed(u, st.Owner) ? "Strafexpedition gegen Zoll erhebende Banditen — kein Verbrechen; kapituliert nie." : "Piratenstation — kapituliert nie.";   // Welle O (B3a)
		return SpaceSim.Core.Combat.Capitulation.Next(u, st, u.PlayerActor) is { } next
			? $"Kapitulation möglich ab {next.Threshold * 100f:0} % Hülle (Chance ≈ {next.Chance * 100f:0} %), sonst bei 0 zerstört."
			: "Bei Hülle 0 wird die Station zerstört.";
	}
	internal string TestCapitulationHint(StationId id) => _session.U.Stations.TryGetValue(id, out var st) ? CapitulationHint(st) : "";

	/// <summary>
	/// Phase 31: „Tor angreifen“ bestätigt — die Waffen schießen auf das gewählte Tor (schweres Verbrechen bei beiden Endfraktionen; fällt es aus, ist es
	/// geschlossen, bis es repariert ist oder die Notregel es wieder anlaufen lässt).
	/// </summary>
	void ArmGateAttack()
	{
		var u = _session.U;
		if (_targetGate is not { } gid || !u.Gates.TryGetValue(gid, out var g)) return;
		if (SpaceSim.Core.Combat.PlayerGunnery.GateIssue(u, PlayerData, g) is { } issue) { _hud.Toast(issue, 3f); return; }
		_fight.ClearTarget();
		_fight.ArmGate(gid);   // Spielerkontrolle: kein automatisches Dauerfeuer, keine automatische Ausrichtung
		GateCrimeHint(g);
	}
	internal void TestArmGate(GateId id) { _targetGate = id; ArmGateAttack(); }
	/// <summary>Spielerkontrolle: Selbsttests, die nach dem Angriff schießen wollen, drücken wie der Spieler „Dauerfeuer“ und „Ziel folgen“.</summary>
	internal void TestPlayerOpensFire() { _fight.AutoFire = true; _aimAssist = true; }
	/// <summary>Kampf „Feuer sofort“: ein Torangriff ist bei jeder Endfraktion ein schweres Verbrechen — ein kurzer Hinweis (herrenlos: keiner).</summary>
	void GateCrimeHint(Gate g)
	{
		var u = _session.U;
		if (SpaceSim.Core.Combat.GateCombat.DefendersOf(u, g).Any()) _hud.Toast(LastAttackHint = $"Torangriff: schweres Verbrechen bei {GateDefendersText(u, g)}.", 4f);
	}
	internal bool TestAtGate => _fight.AtGate;

	static string GateDefendersText(Universe u, Gate g)
	{
		var list = SpaceSim.Core.Combat.GateCombat.DefendersOf(u, g).Select(f => u.Factions.TryGetValue(f, out var fac) ? fac.Name : "?").ToList();
		return list.Count == 0 ? "niemandem (herrenlos)" : string.Join(" und ", list);
	}

	/// <summary>Phase 25: Taste „Nächster Gegner“ (Gefechtsgegner, dann Kaperschiffe im Sektor, nach Abstand, zyklisch).</summary>
	/// <summary>Phase 27: „Ergeben“ — Polizei: Strafe zahlen und Schmuggelware abgeben; Kaperer: Fracht abwerfen, sie drehen ab (Core: PlayerSurrender).</summary>
	void Surrender()
	{
		var res = SpaceSim.Core.Combat.PlayerSurrender.Surrender(_session.U);
		if (res is null) { _hud.Toast(SpaceSim.Core.Combat.PlayerSurrender.Issue(_session.U) ?? "Ergeben nicht möglich", 3f); return; }
		_sfx.Play(SfxId.Click);
		LastSecurityMessage = res.Message;
	}

	/// <summary>Phase 27: Selbsttest — „Ergeben“ drücken.</summary>
	internal void TestSurrender() => Surrender();
	/// <summary>Phase 27: Selbsttest — HUD-Daten sofort neu setzen (sonst erst im nächsten Frame).</summary>
	internal void SyncHudForTest() => UpdateHud();

	/// <summary>Zielhilfe: Ort des Ziels — scharfe Station, sonst gewähltes feindliches Schiff im Sektor (Gefechts- oder Flugposition); null = keins.</summary>
	Vec2? AimTarget()
	{
		var u = _session.U;
		if (_fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var st) && st.Sector == u.PlayerSector) return st.Position;
		if (_fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var ag) && ag.Sector == u.PlayerSector) return ag.Position;   // Phase 31
		if (_fight.Target.Value != 0 && u.Ships.ContainsKey(_fight.Target) && SpaceSim.Core.Combat.PlayerCombat.IsHostile(u, PlayerData, _fight.Target)
			&& SpaceSim.Core.Combat.PlayerCombat.PositionOf(u, _fight.Target) is { } p && p.Sector == u.PlayerSector) return p.Pos;
		return null;
	}

	/// <summary>Gerätetest Phase 28: Zielhilfe an (Standard; „Dauerfeuer“ schaltet sie mit ein).</summary>
	bool _aimAssist;   // Spielerkontrolle (2026-12-12): „Ziel folgen“ nur auf ausdrücklichen Tastendruck
	/// <summary>Runde 4: Ziel, für das der Spieler „Ziel folgen“ bewusst ausgeschaltet hat (null = keins) — Dauerfeuer/Angriff schalten es dann nicht wieder ein.</summary>
	string? _aimOffFor;
	string AimKey() => _fight.AtStation ? $"st{_fight.StationTarget.Value}" : _fight.AtGate ? $"gt{_fight.GateTarget.Value}" : $"sh{_fight.Target.Value}";
	internal bool TestAimAssist { get => _aimAssist; set => _aimAssist = value; }
	internal float TestHeadingRad => _player.Heading;

	void SelectNextEnemy()
	{
		SyncPlayerData();
		_sfx.Play(SfxId.Click);
		if (!_fight.NextEnemy(_session.U, PlayerData)) { _hud.Toast("Kein Gegner in diesem Sektor"); return; }
		ClearPlaceTarget();   // Runde 21: „Nächster Gegner“ beendet Tor-/Stationswahl und -angriff wie ein Tipp aufs Schiff
		if (_session.U.Ships.TryGetValue(_fight.Target, out var t)) _hud.Toast($"Ziel: {SpaceSim.Core.Combat.PlayerCombat.Describe(_session.U, t)}");
	}

	// ───────── Statische Szene ─────────

	World.NebulaView? _nebula;
	internal World.NebulaView? TestNebula => _nebula;

	/// <summary>Grafik-Varianten: halbe Schiffslänge aus dem Modell (Schildschale, Explosionsgröße).</summary>
	float ShipHalfLength(ShipId id) => _session?.U.Ships.TryGetValue(id, out var sh) == true && sh.ModelKey.Length > 0 ? World.ShipModels.ScaleOf(sh.ModelKey) : World.ShipModels.BaseHalfLength;

	void BuildEnvironment()
	{
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Color,
			BackgroundColor = new Color(0.01f, 0.01f, 0.04f),
		};
		World.GameEnvironment.Apply(env);   // Umgebungslicht, Tonemapping, Glow — dieselben Werte nutzt --model-shots
		AddChild(new WorldEnvironment { Environment = env });
		AddChild(new World.SkyboxView(env, () => _session?.U));   // weltfest in jedem Kameramodus (Handytest: Planet klebte in der Rückansicht am Bild)
		AddChild(_nebula = new World.NebulaView(env, () => _session?.U));   // Gasernte: Nebelsektor (Tiefennebel) und Gasfelder   // Himmelskugel je Sektor (eigene Komponente, folgt dem Spielersektor; weltfest)
		var mainLight = new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0), LightEnergy = World.GfxVariant.P.MainLight };   // A: 1,3; folgt der Sonnenrichtung (SunView)
		AddChild(mainLight);
		AddChild(_sunView = new World.SunView(() => _session?.U, mainLight));   // Sonnen: Kugel, Korona, Atmosphäre, Licht (eigene Komponente)
		// Runde 8: schwaches, kühles Fülllicht von der Gegenseite (ohne Schatten, mobil billig) — die abgewandten Seiten der Modelle versinken sonst
		AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-25, 210, 0), LightEnergy = World.GfxVariant.P.FillLight, LightColor = new Color(0.7f, 0.8f, 1f), ShadowEnabled = false });
	}

	/// <summary>Runde 44: Kantenlänge einer Sternkachel; 3 × 3 Kacheln folgen der Kamera auf diesem Raster (das Muster wiederholt sich lückenlos).</summary>
	const float StarTile = 800f;
	readonly List<MultiMeshInstance3D> _starTiles = new();

	/// <summary>Runde 44 (größere Sektoren): Sterne kacheln mit der Kamera mit, der Planet folgt mit Parallaxe; Sichtweite aus der Ausdehnung.</summary>
	void FollowBackdrop()
	{
		var c = _cam.Position;
		float cx = Mathf.Round(c.X / StarTile) * StarTile, cz = Mathf.Round(c.Z / StarTile) * StarTile;
		for (int i = 0; i < _starTiles.Count; i++)
			_starTiles[i].Position = new Vector3(cx + (i % 3 - 1) * StarTile, 0f, cz + (i / 3 - 1) * StarTile);
		_view.FollowBackdrop(c);
		if (_session != null && _session.U.Sectors.TryGetValue(_session.U.PlayerSector, out var sec))
			_cam.Far = Mathf.Max(Mathf.Max(4000f, sec.Extent * 2f + 1500f), SunFar(c));   // Sonnen: die Sonne liegt außerhalb der Ausdehnung
	}

	/// <summary>Kantenlänge eines Sternwürfels (vor den Himmelskugeln: kleiner als in Runde 44 — 0,5 —, damit es feiner Staub und keine Klötze sind).</summary>
	public const float StarSize = 0.2f;
	/// <summary>Helligkeitsband der Sterne (unbeleuchtet, Farbe je Stern; Runde 44: weiß 0,9–1 mit Leuchten 2 — vor dem Himmel zu grell).</summary>
	public const float StarBrightMin = 0.22f, StarBrightMax = 0.55f;

	void BuildStars()
	{
		var mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = new BoxMesh { Size = new Vector3(StarSize, StarSize, StarSize) },
			InstanceCount = 500,
		};
		var rng = new RandomNumberGenerator { Seed = 42 };
		for (int i = 0; i < 500; i++)
		{
			float s = rng.RandfRange(0.5f, 1.3f);
			mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(new Vector3(s, s, s)),
				new Vector3(rng.RandfRange(-StarTile / 2f, StarTile / 2f), rng.RandfRange(-40, -8), rng.RandfRange(-StarTile / 2f, StarTile / 2f))));
			// gedämpft und kaum gesättigt: leicht kühl oder leicht warm, damit der Staub zum Himmel passt und nicht vor ihm steht
			float b = rng.RandfRange(StarBrightMin, StarBrightMax), tint = rng.RandfRange(-0.06f, 0.06f);
			mm.SetInstanceColor(i, new Color(b * (1f + tint), b, b * (1f - tint) * 1.04f));
		}
		// unbeleuchtet: die Instanzfarbe ist die sichtbare Helligkeit (kein Leuchten, kein Glow-Halo)
		var starMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, AlbedoColor = Colors.White };
		for (int i = 0; i < 9; i++)   // Runde 44: 3 × 3 Kacheln derselben Sterne (gemeinsames MultiMesh)
		{
			var tile = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = starMat, Name = "Sterne" + i, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			AddChild(tile);
			_starTiles.Add(tile);
		}
	}

	// ───────── Abbau ─────────

	void SetAutoMining(bool on, string? message = null, bool announce = true)
	{
		if (on != _miner.Enabled) Ui.InputLog.Log($"auto-mining {(on ? "AN" : "AUS")}{(message is { Length: > 0 } ? ": " + message : "")} (Aufrufer {Ui.InputLog.Caller()})");
		if (on)
		{
			CancelAutopilot(); _target = null; _targetStation = null;
			_fight.ClearTarget();   // Runde 12 (Handy-Test): die Zielkarte zeigte weiter das zuvor gewählte Schiff
			_hud.Flight.SetSlider(0f);   // Gerätetest: Auto-Mining übernimmt den Regler
			_chunks.Rearm();   // Runde 20: Auto-Mining darf nach einem Lösen von Hand wieder verankern
			_miner.Start();
			_hud.Flight.SetAutoMine(true);
			if (announce) _hud.Toast("Auto-Mining an – Slider oder Wenden bewegen zum Abbrechen");
		}
		else
		{
			if (_miner.Enabled) _miner.Stop(message ?? "");
			_hud.Flight.SetAutoMine(false);
			if (announce && message != null) _hud.Toast(message);
		}
	}

	/// <summary>
	/// Kamera/Hitbox-Runde (Nutzerentscheidung): solange das eigene Schiff kämpft oder ein Überfall/eine Festnahme auf es angekündigt ist, ist der Zeitraffer
	/// gesperrt (Taste und Menüzeile ausgegraut, „im Gefecht“). Er schaltet sich danach nicht von selbst wieder ein.
	/// </summary>
	internal bool FastLocked => _session?.U is { } u && u.Ships.ContainsKey(u.PlayerShip)
		&& (u.Fights.IsEngaged(u.PlayerShip) || u.PendingEncounters.Any(p => p.Target == u.PlayerShip));

	/// <summary>Kamera/Hitbox-Runde: läuft der Zeitraffer noch, obwohl gesperrt (Warnung ohne Gefahr-Ereignis, Laden eines Spielstands), schaltet er auf ×1.</summary>
	void EnforceFastLock()
	{
		bool locked = FastLocked;
		if (locked && _fast) { Danger("im Gefecht"); _hud.Command.SetFast(false); }
		_hud.Command.SetFastLocked(locked);
	}

	/// <summary>Gerätetest: Gefahr für das eigene Schiff (Überfallwarnung, Beschuss, Brand, Verlust) — der Zeitraffer schaltet auf ×1, mit Meldung.</summary>
	void Danger(string reason, string? message = null, float seconds = 6f, bool sticky = false)
	{
		if (!_fast) { if (message != null) _hud.Alert(message, seconds, sticky); return; }
		_fast = false;
		_hud.Command.SetFast(false);
		// Runde 35c (Prüfung: „Zeitraffer aus: Überfall — Überfall! …“): beginnt die Meldung schon mit dem Grund, steht er nur einmal da
		string head = message is not null && message.StartsWith(reason, StringComparison.OrdinalIgnoreCase) ? "Zeitraffer aus" : $"Zeitraffer aus: {reason}";
		_hud.Alert(head + (message != null ? $" — {message}" : ""), seconds, sticky);
		LastDangerMessage = reason;
	}

	/// <summary>Selbsttest: letzter Grund, aus dem der Zeitraffer abgeschaltet wurde.</summary>
	internal string? LastDangerMessage { get; private set; }

	void Hint(string text)
	{
		TestLastHint = text;
		if (_hintCooldown > 0f) return;
		_hintCooldown = 1.5f;
		_hud.Toast(text, 1.5f);
	}

	/// <summary>Runde 44g: Feuer, Ziel und Traktor des letzten Abbau-Teilschritts (für die Darstellung einmal je Bild).</summary>
	bool _mineFire, _mineTractor;
	Asteroid? _mineAim;

	/// <summary>
	/// Laser und Traktorstrahl des Spielers (manuell oder durch den Automodus), Kontaktabbau/Anker, Brocken — ein Teilschritt der Simulationszeit
	/// <paramref name="delta"/> (Runde 44g: im Zeitraffer mehrmals je Bild). Ein manueller Schuss gilt nur im ersten Teilschritt.
	/// </summary>
	void StepMining(float delta, bool frozen, bool first)
	{
		var u = _session.U;
		var ship = PlayerData;
		var sector = u.Sectors[u.PlayerSector];
		var pos = new Vec2(_player.Position.X, _player.Position.Z);
		if (_mineTarget != null && !_chunks.IsMinable(sector, _mineTarget)) _mineTarget = null;

		bool fire = false, tractor = _tractorOn;
		Asteroid? aim = null;
		if (!frozen)
		{
			if (_miningStep is { } ms) { fire = ms.Fire; tractor |= ms.Tractor; aim = ms.Aim; }   // Automatik: feuert, sobald nachgeladen
			else
			{
				fire = first && _fireRequested;   // Spieler: ein Tipp / Tastendruck = ein Schuss
				aim = _mineTarget ?? _chunks.Nearest(sector, pos, MiningRules.LaserRange);
			}
		}
		if (first) _fireRequested = false;

		if (fire)
		{
			if (aim == null) Hint("Kein abbaubarer Asteroid in Reichweite");
			else switch (_chunks.TryFire(u, ship, sector, aim, pos))
			{
				case MineResult.OutOfRange: Hint("Zu weit entfernt – näher heranfliegen"); break;
				case MineResult.CargoFull: Hint("Laderaum voll"); break;
				case MineResult.NotMinable: Hint("Kein Erz mehr in diesem Asteroiden"); break;
				case MineResult.NoLaser: Hint("Kein Mining-Laser eingebaut – Ausrüster an Werft oder Handelsstation"); break;
				// Fired: OnShot erledigt Ton, Blitz und Rückstoß; Cooldown: Waffe lädt noch – stillschweigend ignorieren
			}
		}

		tractor &= !frozen;
		// Phase 29: Kontaktabbau läuft von selbst, solange die Werkzeugfront den Fels berührt (gemeinsame Core-Regel mit den NPC-Schürfern)
		if (!frozen && !_transition && ship.Stats.ContactMining > 0f)
			_chunks.Contact(u, ship, sector, pos, new Vec2(-Mathf.Sin(_player.Heading), -Mathf.Cos(_player.Heading)), delta, _anchorAllowed);
		if (!frozen && !_transition) StepGas(delta);   // Gasernte: Sammler schöpft im Gasfeld (Core-Regel GasHarvest)
		if (_chunks.Update(u, ship, pos, tractor, delta) > 0f) _sfx.Play(SfxId.Pickup);
		// Gerätetest: klarer Grund, warum ein Brocken nicht geladen wird (Laderaum für seine Form voll)
		if (_chunks.HoldFull is { } full && u.Goods.TryGetValue(full, out var fg))
			Hint($"Laderaum für {fg.Name} voll ({(fg.Form == GoodForm.Liquid ? "flüssig" : "fest")}) – verkaufen oder abwerfen");
		// Phase 26: der Traktorstrahl zieht auch Fracht aus Wracks und Frachtbehältern in Reichweite (Core-Regel Wrecks.TakeCargo)
		if (tractor && !_transition) { SyncPlayerData(); _salvage.Pull(u, ship, true, delta); }
		_mineFire |= fire;
		if (fire && aim != null) _mineAim = aim;
		_mineTractor = tractor;
	}

	/// <summary>Strahldarstellung von Laser/Traktor, Brocken, NPC-Laser, Schüsse und Raketen — einmal je Bild (Echtzeit).</summary>
	void ShowMining(float delta)
	{
		var u = _session.U;
		var sector = u.Sectors[u.PlayerSector];
		_hintCooldown = Mathf.Max(0f, _hintCooldown - delta);
		var shown = _mineFire && _mineAim != null ? _mineAim : _mineTarget;
		if (shown != null && sector.Asteroids.Contains(shown))
			_mining.SetTarget(new Vector3(shown.Position.X, 0, shown.Position.Y), shown.Radius);
		else _mining.SetTarget(null, 0f);

		double time = Time.GetTicksMsec() / 1000.0;
		_mining.UpdatePlayer(_player.Position, _mineTractor, _chunks.Chunks, time);
		ShowTow();   // Abschleppen: Seil
		_mining.UpdateNpc(_view.ShipPosition, time);
		_mining.UpdateSplits(time);   // Spaltstrahl und Riss-Leuchten
		RunDelayed();   // Fernkampf (AP 2): Einschläge nach Flugzeit
		_combat.CameraDistance = _camOffset.Length;
		_combat.UpdateBeams(ShipWorld, time);   // Runde 11: auch Schüsse des Spielers (vorher ohne Strahl: der Spieler ist kein Marker)
		_combat.UpdateMissiles(u, (float)(_session.FractionalTick - u.Tick));   // Phase 28: Raketen im Flug
	}

	/// <summary>
	/// Runde 11: Schiffsmodell des aktiven Schiffs (Wechsel/Umbau), Schub und Werkzeugdrehung, Türme des Spielers zum Ziel, Stationstürme zu ihren Gegnern.
	/// </summary>
	void UpdateShipModels(float delta)
	{
		var u = _session.U;
		_view.PlayerPosition = _docked != null ? null : _player.Position;
		if (u.Ships.TryGetValue(u.PlayerShip, out var me))
		{
			_player.SetModel(me.ModelKey, ShipModels.AccentOf(u, me.Owner));
			_player.Handling = SpaceSim.Core.Flight.ShipHandling.Of(u.Rules, SpaceSim.Core.Simulation.Docking.SizeOf(u, me), me.Stats);   // Wenden und Steuerdüsen: Drehrate/Schub nach Größenklasse und Schub/Masse
			_player.Visual?.ApplyFit(me.Fit);   // Geschütze je Modul: Waffenoptik je Slot nach dem echten Fit (Umbau am Ausrüster wirkt sofort)
			_player.Animate(SpaceSim.Core.Mining.ContactMining.Spin(me.Stats, _spectate ? (me.AnchorRock != 0 ? SpaceSim.Core.Mining.ContactState.Mining : SpaceSim.Core.Mining.ContactState.NoContact) : _chunks.LastContact), delta);   // Befehlsstand: Werkzeug dreht nach Core-Anker
			if (u.Rules.TurretTracking)
			{
				// Türme richten aus: der Core dreht die Türme des aktiven Schiffs je Bild zum gewählten Ziel; die Ansicht zeigt genau diesen Winkel
				SpaceSim.Core.Combat.TurretTracking.StepPlayer(u, me, Mathf.RadToDeg(_player.Heading), PlayerAimPoint(u), delta);
				_player.Visual?.Hardpoints.ShowAngles(me);
			}
			else if (_player.Visual is { Hardpoints.TurretCount: > 0 } pv && ShipWorld(_fight.Target) is { } aim) pv.Hardpoints.AimAll(aim, delta);
			else if (_player.Visual is { Hardpoints.TurretCount: > 0 } sv && _fight.AtStation && _targetStation is { } ts && u.Stations.TryGetValue(ts, out var tst))
				sv.Hardpoints.AimAll(new Vector3(tst.Position.X, 0, tst.Position.Y), delta);
			else if (_player.Visual is { Hardpoints.TurretCount: > 0 } gv && _fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var tgt))
				gv.Hardpoints.AimAll(new Vector3(tgt.Position.X, 0, tgt.Position.Y), delta);   // Phase 31
		}
		_view.AimStationGuns(u, delta);
		// Phase 32: verankerte NPC-Schürfer zeigen mit dem Bug zum Fels; Trossen aller verankerten Schiffe im Sektor
		var sec = u.Sectors[u.PlayerSector];
		foreach (var id in u.Tracker.ParkedIn(u.PlayerSector))
			if (id != u.PlayerShip && u.Ships.TryGetValue(id, out var ns) && ns.AnchorRock != 0 && sec.Asteroids.FirstOrDefault(a => a.Id == ns.AnchorRock) is { } nr)
				_view.FaceTo(id, new Vector3(nr.Position.X, 0f, nr.Position.Y), delta);
		_anchors.Update(u, id => id == u.PlayerShip ? (_docked == null && !_transition && (!_spectate || _spectateAtTarget) ? (_player.Visual, (Node3D)_player) : null) : _view.BodyOf(id), delta);   // Runde 46h: im Befehlsstand Anker erst nach Ankunft am Fels
	}

	/// <summary>Runde 12: Uhr des Musikreglers (Sekunden, Echtzeit).</summary>
	static double Now => Time.GetTicksMsec() / 1000.0;

	/// <summary>Runde 12: Signal abspielen; immer true (damit es in einer Fall-Bedingung des Ereignis-Schalters stehen kann).</summary>
	bool Sting(string key) { _music.Sting(key, Now); return true; }

	/// <summary>Runde 12: Musikzustand aus dem Core (Menü/Vollbild, angedockt, Abbau) und weich blenden.</summary>
	void UpdateMusic(float delta)
	{
		var u = _session.U;
		bool menu = _hud.Screens.Current != null && _hud.Screens.Current != _hud.Flight && _docked == null;
		bool mining = _miner.Enabled || _chunks.LastContact is ContactState.Mining or ContactState.Anchoring || _tractorOn;   // Phase 32: auch beim Verankern
		_music.Step(SpaceSim.Core.Audio.MusicState.Raw(u, new SpaceSim.Core.Audio.MusicContext(menu, _docked != null, mining)), Now, delta);
	}

	/// <summary>Runde 11: Weltposition eines Schiffs im Sektor (Spieler oder NPC-Marker).</summary>
	/// <summary>Türme richten aus: Zielpunkt der Türme des aktiven Schiffs (Station, Tor oder gewähltes Schiff im Sektor); null = kein Ziel.</summary>
	Vec2? PlayerAimPoint(Universe u)
	{
		if (_fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var st) && st.Sector == u.PlayerSector) return st.Position;
		if (_fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var g) && g.Sector == u.PlayerSector) return g.Position;
		return _fight.Target.Value != 0 && SpaceSim.Core.Combat.PlayerCombat.PositionOf(u, _fight.Target) is { } cp && cp.Sector == u.PlayerSector ? cp.Pos : null;
	}

	Vector3? ShipWorld(ShipId id) => id.Value == 0 ? null : id == _session.U.PlayerShip ? _player.Position : _view.ShipPosition(id);

	/// <summary>Runde 11: Mündung eines Slots des Spielerschiffs (ohne Modell/Stellung die Schiffsmitte).</summary>
	Vector3? PlayerMuzzle(int slot) => slot >= 0 && _player.Visual?.Hardpoints.Muzzle(slot) is { } p ? p : _player.Position;

	// ───────── Zugriff für den Selbsttest ─────────

	internal GameSession Session => _session;
	internal Hud HudRef => _hud;
	internal PlayerShip Player => _player;
	internal SectorView View => _view;
	internal bool Docked => _docked != null;
	internal StationId? TestDockedStation => _docked;
	/// <summary>Bereichsliste der angedockten Station (Daten aus ForStation) – Selbsttest prüft Handel/Platzhalter.</summary>
	internal IReadOnlyList<DockAreaDef> TestDockAreas() =>
		_docked is { } id && _session.U.Stations.TryGetValue(id, out var st)
			? DockAreas.Build(_session.U, st, _session.Services)
			: Array.Empty<DockAreaDef>();
	/// <summary>Öffnet einen Dock-Bereich wie ein Tipp im Menü (Selbsttest/Screenshots).</summary>
	internal void TestOpenDockArea(string areaId) => OnDockArea(areaId);
	internal void TestCommand(string action) => OnCommandAction(action);
	/// <summary>Dockt an der nächsten Station an (Screenshots).</summary>
	internal void TestDockNearest() => DockAtNearest();
	/// <summary>Ist der Bildschirm mit dieser Id gerade exklusiv geöffnet?</summary>
	internal bool TestScreenOpen(string id) => _hud.Screens.TryGet(id, out var s) && _hud.Screens.Current == s;
	internal void TestSetStationTarget(StationId id) { var u = _session.U; SetTarget(Navigator.ForStation(u, id, u.PlayerShip), id); }
	internal bool TestDocked => _docked != null;   // Runde 34: Prüfwerkzeug
	internal void TestUndock() => Undock();
	internal void TestSwitchShip(ShipId id) => SwitchShip(id);
	/// <summary>Phase 12: Flotte öffnen mit diesem Schiff gewählt.</summary>
	internal void TestFleetSelect(ShipId id) { _hud.CcFleet.Select(id); OpenCcArea(CommandAreas.Fleet); }
	/// <summary>Phase 12: Befehl über die Flotten-Oberfläche geben (wie ein Tipp auf Befehl und Ziel).</summary>
	internal bool TestFleetGive(ShipId id, ShipCommand cmd)
	{
		if (!_session.U.Ships.TryGetValue(id, out var s)) return false;
		TestFleetSelect(id);
		return _hud.CcFleet.Give(_session.U, s, cmd);
	}
	internal bool TestSave() { SaveNow(manual: false); return SaveService.Exists; }
	internal void TestMenu(string a) => OnMenu(a);
	internal void TestStartMining() => SetAutoMining(true);
	internal float TestCargoUnits => PlayerData.Cargo.Values.Sum();
	internal int TestSales => _sales;
	internal int TestHits => _hitCount;
	/// <summary>Phase 32: Selbsttest — Ankertrossen, letzter Abrissgrund, Werkzeugtaste.</summary>
	internal AnchorView TestAnchors => _anchors;
	/// <summary>Runde 17: lebende Universen unter den ab Index <paramref name="from"/> angehängten (Sitzungen einer Selbsttest-Stufe).</summary>
	internal int TestLiveUniverses(int from)
	{
		for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
		return AttachedUniverses.Skip(from).Count(w => w.IsAlive);
	}
	internal int TestAttachedCount => AttachedUniverses.Count;
	internal int TestLiveUniverses()
	{
		for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
		var alive = AttachedUniverses.Select((w, i) => w.IsAlive ? (ReferenceEquals(w.Target, _session.U) ? $"{AttachedLabels[i]}=aktuell" : AttachedLabels[i]) : "").Where(x => x.Length > 0);
		GD.Print($"[selftest] Universen lebendig je Index (von {AttachedUniverses.Count}): {string.Join(",", alive)}");
		return AttachedUniverses.Count(w => w.IsAlive);
	}
	internal string TestAnchorBroke => _anchorBroke;
	internal bool TestPinned => _player.Pin is not null;
	internal string TestLastHit => _lastHit;
	internal float TestLowestHull => _lowestHull;
	internal bool TestMinerEnabled => _miner.Enabled;
	internal string TestMinerStatus => _miner.Status;

	// ── Hooks für Slider-, Waffen- und Screenshot-Prüfungen ──

	/// <summary>Setzt den Tempo-Slider (Test: 50 % beschleunigt, -1 = Rückwärtsgrenze 20 %).</summary>
	internal void TestSetSlider(float v) => _hud.Flight.SetSlider(v);
	internal float TestSliderValue => _hud.Flight.SliderValue;
	/// <summary>Zielfluggeschwindigkeit des aktuellen Sliderwerts (Core-Funktion Throttle).</summary>
	internal float TestTargetSpeed => Throttle.TargetSpeed(_hud.Flight.SliderValue, _testReverse, PlayerShip.MaxSpeed);
	bool _testReverse;
	internal void TestSetReverse(bool held) => _testReverse = held;
	/// <summary>Nase-X nach einer Rechts-Drehung aus Kurs 0: muss positiv (rechts auf dem Bildschirm) sein.</summary>
	internal float TestRightTurnNoseX => Vector3.Forward.Rotated(Vector3.Up, PlayerShip.HeadingChange(1f, 0.1f)).X;
	/// <summary>Geschwindigkeit entlang der Schiffsnase (negativ = rückwärts).</summary>
	internal float TestForwardSpeed => _player.Velocity.Dot(Vector3.Forward.Rotated(Vector3.Up, _player.Heading));
	/// <summary>Phase 29: Werkzeugslot des aktiven Schiffs auf ein Modul setzen (Selbsttest: Laserstufen mit dem Mk1-Laser, danach zurück zum Bohrkopf).</summary>
	/// <summary>HUD-Neu (Prüfwerkzeug, Bilder): das aktive Schiff auf ein anderes Modell umrüsten (Slots, Fit, Werte) — z. B. den Leviathan mit zehn Waffen.</summary>
	internal void TestUseModel(string modelKey)
	{
		var u = _session.U;
		if (!u.ShipModels.TryGetValue(modelKey, out var m)) return;
		var ship = PlayerData;
		ship.ModelKey = m.Key;
		ship.Slots = u.ShipClasses[m.ClassKey].Slots.ToList();
		ship.Fit = m.Fit.ToList();
		ship.RecomputeStats(u);
		ship.CargoCapacity = ship.Stats.Cargo;
		ship.Hull = ship.MaxHull;
	}

	internal void TestSetTool(string module)
	{
		var ship = PlayerData;
		int tool = ship.Slots.FindIndex(sl => sl.Type == "tool");
		if (tool < 0) return;
		ship.Fit[tool] = module;
		float cap = ship.CargoCapacity;
		ship.RecomputeStats(_session.U);
		ship.CargoCapacity = cap;
	}

	/// <summary>Teleportiert das Schiff neben den nächsten abbaubaren Asteroiden und setzt das Laserziel.</summary>
	internal void TestAimAtNearestRock()
	{
		var u = _session.U;
		var sector = u.Sectors[u.PlayerSector];
		var rock = sector.Asteroids.FirstOrDefault(a => a.Minable);
		if (rock == null) return;
		var pos = rock.Position + new Vec2(rock.Radius + 15f, 0);
		_player.Position = new Vector3(pos.X, 0, pos.Y);
		_player.Velocity = Vector3.Zero;
		_player.GiveGrace(5f);
		_mineTarget = rock;
		CancelAutopilot();
		if (_miner.Enabled) SetAutoMining(false);
		_camOffset = _orbit.Offset();
		SnapCam();
	}
	/// <summary>Teleportiert das Schiff in Andocknähe der nächsten Station (Kontexttaste wird sichtbar).</summary>
	internal void TestTeleportNearStation()
	{
		var u = _session.U;
		Station? best = null; float bd = float.MaxValue;
		var here = new Vec2(_player.Position.X, _player.Position.Z);
		foreach (var sid in u.Sectors[u.PlayerSector].Stations)
		{
			var st = u.Stations[sid];
			if (st.Market.Count == 0) continue;   // Phase 10: Regierungsstationen ohne Markt überspringen (Test/Bildschirmfotos wollen Handel)
			float d = Vec2.Distance(here, st.Position);
			if (d < bd) { bd = d; best = st; }
		}
		if (best == null) return;
		var st2 = best;
		float r = 12f;
		foreach (var o in _view.Obstacles)
			if (new Vector2(o.Position.X - st2.Position.X, o.Position.Y - st2.Position.Y).Length() < 1f) r = o.Radius;
		var pos = st2.Position + new Vec2(r + 25f, 0);
		_player.Position = new Vector3(pos.X, 0, pos.Y);
		_player.Velocity = Vector3.Zero;
		_player.GiveGrace(5f);
		_mineTarget = null;
		CancelAutopilot();
		_camOffset = _orbit.Offset();
		SnapCam();
	}
	/// <summary>Ein Schuss aus der Waffenschacht-Taste (Test: Zustand wechselt danach auf Nachladen).</summary>
	internal void TestFireWeapon() => _fireRequested = true;
	// Phase 25: Spielerkampf
	internal CombatController TestFight => _fight;
	internal World.Fx TestFx => _fx;
	/// <summary>Zweiter Gerätetest Phase 28: Blickrichtung des Spielerschiffs als Peilung in Grad (wie FiringArc.Bearing).</summary>
	internal float TestHeadingDeg => Mathf.RadToDeg(_player.Heading);
	/// <summary>Zweiter Gerätetest Phase 28: Dock-Bereich schließen, zurück ins Dock-Menü.</summary>
	internal void TestCloseDockArea() => ShowDockMenu();
	internal void TestSetShipTarget(ShipId id) => _fight.SetTarget(id);
	/// <summary>Dreht das Spielerschiff zur Position (Bugwaffen tragen).</summary>
	internal void TestFace(Vec2 at) { var d = new Vector2(at.X - _player.Position.X, at.Y - _player.Position.Z); _player.Heading = Mathf.Atan2(-d.X, -d.Y); }
	/// <summary>„Alle Feuer“ wie ein Tipp auf die Taste.</summary>
	internal void TestAllFire() => FireReadyBays();
	/// <summary>Phase 26: Bergung (Selbsttest).</summary>
	internal SalvageController TestSalvage => _salvage;
	internal bool TestGrabSalvage() => GrabSalvage();
	internal void TestTractor(bool on) => _tractorOn = on;
	/// <summary>Gerätetest: Zeitraffer setzen/lesen (Selbsttest der automatischen Abschaltung bei Gefahr).</summary>
	internal void TestSetFast(bool on) => _fast = on;
	/// <summary>Runde 44: Sektoransicht neu aufbauen (Selbsttest, nach einer Test-Umstellung von Stationen).</summary>
	internal void TestRebuildView() => _view.Rebuild(_session.U);
	internal bool TestFast => _fast;
	/// <summary>Runde 40, Selbsttest: Schiff anhalten (Autopilot aus, Schub 0, Geschwindigkeit 0) — für positionsgenaue Tipp-Prüfungen (Randmarker).</summary>
	internal void TestStopShip() { _autopilot = false; _hud.Flight.SetAutopilot(false); SetAutoMining(false, announce: false); _player.Velocity = Vector3.Zero; }
	/// <summary>HUD-Neu, Selbsttest: zuletzt angeforderter Hinweis (auch wenn er wegen der Sperre nicht gezeigt wurde).</summary>
	internal string TestLastHint { get; private set; } = "";
	internal bool TestAutopilotOn => _autopilot;
	internal bool TestHasTarget => _target != null;
	internal IReadOnlyList<WeaponBay> TestBays => _bays;
	/// <summary>Runde 8: Selbsttest — die Sektoransicht (Stationsmodelle).</summary>
	internal SectorView TestView => _view;
	/// <summary>Phase 8: Setzt das Schiff in einen anderen Sektor (wie ein Sprung, ohne Gate) – Test des Lagerhauses in Gamma.</summary>
	internal void TestEnterSector(SectorId sector)
	{
		var u = _session.U;
		if (u.PlayerSector == sector) return;
		u.MoveShip(PlayerData, sector);
		u.PlayerSector = sector;
		_view.Rebuild(u);
		_mining.ResetNpc(); _combat.Reset(); _mining.ClearPlayer(); _chunks.Clear(); _mineTarget = null;
	}
	/// <summary>Phase 10: Sprung durch ein Gate des aktuellen Sektors auslösen (wie das Einfliegen ins Gate); false = abgewiesen.</summary>
	internal bool TestJumpThrough(GateId gate)
	{
		var before = _session.U.PlayerSector;
		_jumpCooldown = 0f;
		Jump(gate);
		return _session.U.PlayerSector != before;
	}
	/// <summary>Phase 11: Teleport an einen Punkt im aktuellen Sektor (Überfall-Test abseits der Stationen).</summary>
	internal void TestTeleportTo(Vec2 pos)
	{
		SetSpectate(false);   // Runde 45: Prüflauf-Positionierung will die Handsteuerung — ein vorher aktivierter Befehlsstand endet
		// Runde 44: ein laufender Ab-/Andock-Tween überschrieb sonst den Teleport (Selbsttest Stufe 108 nach dem Handel der Vorstufe)
		if (_playerTween is not null && _playerTween.IsValid() && _docked == null) { _playerTween.Kill(); _transition = false; _player.Scale = Vector3.One; _player.Visible = true; }
		_player.Position = new Vector3(pos.X, 0, pos.Y);
		_player.Velocity = Vector3.Zero;
		_player.GiveGrace(5f);
		PlayerData.Position = pos;
		CancelAutopilot();
		_camOffset = _orbit.Offset();
		SnapCam();
	}
	/// <summary>Phase 8: Teleport in Andocknähe einer bestimmten Station (auch Baustelle) und Andocken.</summary>
	internal void TestDockAt(StationId id) { TestEnterSector(_session.U.Stations[id].Sector); TestTeleportNear(id); Dock(id); }
	/// <summary>Runde 41 (Selbsttest): sichtbare Missions-Leuchtfeuer im aktuellen Sektor.</summary>
	internal int TestMissionBeacons => _missions.TestVisible;
	/// <summary>Runde 41 (Selbsttest): Texte der sichtbaren Missions-Leuchtfeuer.</summary>
	internal IReadOnlyList<string> TestMissionBeaconLabels => _missions.TestLabels;
	/// <summary>Phase 8: Teleport in Andocknähe einer bestimmten Station (Bildschirmfotos der Baustelle im Flug).</summary>
	internal void TestTeleportNear(StationId id)
	{
		var st = _session.U.Stations[id];
		var pos = st.Position + new Vec2(st.Radius + 20f, 0);
		_player.Position = new Vector3(pos.X, 0, pos.Y);
		_player.Velocity = Vector3.Zero;
		_player.GiveGrace(5f);
		_mineTarget = null;
		CancelAutopilot();
		_camOffset = _orbit.Offset();
		SnapCam();
	}
	/// <summary>Phase 8: Schiff neben den größten Erz-Asteroiden eines Gürtels setzen und ihn als Ziel wählen (Spalter-Test).</summary>
	internal Asteroid? TestAimAtBiggestRock(bool roomy = false)
	{
		var u = _session.U;
		var sector = u.Sectors[u.PlayerSector];
		var cands = sector.Asteroids.Where(a => a.Minable && sector.FieldFor(a.Position) is { } f && f.ClassKey == a.ClassKey && (!roomy || SpaceSim.Core.Mining.AsteroidSplitter.Issue(u, sector, a) is null && SpaceSim.Core.Mining.AsteroidSplitter.HasRoom(u, sector, a)));
		// roomy (Spalter-Stufe): großer Fels mit viel Freiraum ringsum, sonst „Kein Platz für die Fragmente“ in dichten Gürteln
		float Room(Asteroid a) => sector.Asteroids.Where(o => o != a).Select(o => SpaceSim.Core.Model.Vec2.Distance(o.Position, a.Position) - o.Radius - a.Radius).DefaultIfEmpty(999f).Min();
		var rock = roomy ? cands.OrderByDescending(a => a.Radius).ThenByDescending(a => Room(a)).ThenBy(a => a.Id).FirstOrDefault()
			: cands.OrderByDescending(a => a.Radius).ThenBy(a => a.Id).FirstOrDefault();
		if (rock == null) return null;
		var pos = rock.Position + new Vec2(rock.Radius + 8f, 0);   // Spalter nur nah (SplitRange 12): 8 m vor der Oberfläche
		_player.Position = new Vector3(pos.X, 0, pos.Y);
		_player.Velocity = Vector3.Zero;
		_player.GiveGrace(5f);
		_mineTarget = rock;
		CancelAutopilot();
		if (_miner.Enabled) SetAutoMining(false);
		return rock;
	}
	/// <summary>Phase 8: Schächte des aktiven Schiffs (Schlüssel) und Spaltschuss über die Schacht-Taste.</summary>
	internal IReadOnlyList<string> TestBayKeys => _bays.Select(b => b.Key).ToList();
	internal void TestPressBay(int index) { _lastSplitIssue = "nicht ausgelöst"; OnBayDown(index); }
	internal string TestLastSplitIssue => _lastSplitIssue;
	internal string TestBayDetail(int i) => i >= 0 && i < _bayViews.Length ? _bayViews[i].Detail : "";
	internal int TestActiveSplits => _mining.ActiveSplits;
	internal float TestSplitBeamWidth => _mining.LastSplitBeamWidth;
	internal (int Rocks, int Fragments) TestSplitHolds => _view.TestSplitHolds;
	internal void TestPlaceAt(Vec2 p) { _player.Position = new Vector3(p.X, 0, p.Y); _player.Velocity = Vector3.Zero; _player.GiveGrace(5f); }
	internal bool TestLaserReady => _chunks.Ready;
	internal string TestBayState(int i) => i < _bayStates.Length ? _bayStates[i].ToString() : "?";
	/// <summary>Öffnet das Hamburger-Menü (Screenshot-Werkzeug).</summary>
	internal void TestOpenCommand() { if (_hud.Screens.Current != _hud.Command) ToggleCommand(); }

	// ── Hooks für die Kommandozentrale (Selbsttest/Screenshots) ──

	/// <summary>Öffnet einen Kommandozentralen-Bereich wie ein Tipp in der Leiste (Selbsttest/Screenshots).</summary>
	internal void TestOpenCcArea(string areaId) => OpenCcArea(areaId);
	/// <summary>UI-Umbau, Prüfläufe: Startbildschirm zeigen (Welt ruht) bzw. wieder ins laufende Spiel.</summary>
	internal void TestShowStart() { EnterStartMenu(); _hud.Start.TestRebuild(); }
	internal void TestLeaveStart() { LeaveStartMenu(); ShowBase(); }
	internal void TestLeaveShip() => LeaveShip();   // Selbsttest Stufe 218
	internal bool TestInStartMenu => _startMenu;
	/// <summary>„← Flug“: schließt die Kommandozentrale (Selbsttest).</summary>
	internal void TestCloseCommand() => CloseCommand();
	internal void TestCloseShipMenu() => CloseShipMenu();
	/// <summary>Sektor in der Universumskarte wählen (Selbsttest/Screenshots).</summary>
	internal void TestCcSelectSector(SectorId s) => _hud.CcUniverse.TestSelect(s);
	/// <summary>Sprungzahl der Route zum gewählten Sektor, passend zu Universe.FindRoute.</summary>
	internal int TestCcRouteHops => _hud.CcUniverse.TestRouteHops;
	/// <summary>„Route planen/Autopilot“ für den gewählten Sektor auslösen (Selbsttest).</summary>
	internal void TestCcPlanRoute() => _hud.CcUniverse.TestPlanRoute();
	/// <summary>Fraktion in der Fraktionsliste wählen (Screenshots).</summary>
	internal void TestCcSelectFaction(FactionId f) => _hud.CcFactions.TestSelect(f);
	/// <summary>Schiffsdetail im Besitz öffnen (Screenshots).</summary>
	internal void TestCcOpenShipDetail() => _hud.CcAssets.TestOpenShipDetail();
	/// <summary>Sektoransicht der Kommandozentrale auf einen Sektor setzen (Screenshots).</summary>
	internal void TestCcSelectSectorView(SectorId s) => _hud.CcSector.TestSelectSector(s);
	/// <summary>Aktuelles Autopilot-Ziel (Selbsttest: „Route planen“/„Autopilot hierhin“ setzt ein Ziel).</summary>
	internal NavTarget? TestAutopilotTarget => _target;

	// ── Hooks für die Kamera-Prüfungen (Selbsttest/Screenshots) ──

	/// <summary>Setzt Kamera-Winkel/-Abstand direkt (geklemmt im Core) und schnappt die Kamera darauf.</summary>
	/// <summary>Runde 46 (Prüfbilder): dem aktiven Schiff einen Schürfbefehl geben und den Befehlsstand starten (wie über die Kommandozentrale).</summary>
	internal bool TestSpectateMine()
	{
		var u = _session.U;
		bool ok = SpaceSim.Core.Simulation.Commands.Give(u, PlayerData, new SpaceSim.Core.Model.MineCommand(new SpaceSim.Core.Model.AutoLimits(u.PlayerSector, 0, 2f, 0f)), out var msg, ignoreCapacity: true);
		GD.Print($"[r46] Befehl: {ok} {msg}");
		if (ok) SetSpectate(true);
		return ok;
	}
	internal bool TestSpectating => _spectate;
	/// <summary>X des Befehlsstands wie per Tipp (ohne vorheriges Abbrechen des Befehls).</summary>
	internal void TestPressX() => ExitSpectate();
	/// <summary>Befehl wie über die Flotte der Kommandozentrale an das aktive Schiff (gleicher Weg wie <c>CcFleet.Given</c>).</summary>
	internal bool TestGiveLikeFleet(SpaceSim.Core.Model.ShipCommand cmd)
	{
		bool ok = SpaceSim.Core.Simulation.Commands.Give(_session.U, PlayerData, cmd, out var msg, ignoreCapacity: true);
		if (ok && !_session.U.PlayerOnFoot) SetSpectate(true, msg);
		return ok;
	}
	internal Vector3 TestPlayerScale => _player.Scale;
	/// <summary>Kamera-Diagnose (Selbsttest 223): Modus, Abstand, Blickpunkt, Platzierung, Regler, Tempo, Grund.</summary>
	internal string TestCamDiag => $"mode {_orbit.Mode} orbitDist {_orbit.Distance:0.0} camOff {Mathf.Sqrt(_camOffset.X * _camOffset.X + _camOffset.Y * _camOffset.Y + _camOffset.Z * _camOffset.Z):0.0} focus ({_camFocus.X:0.0},{_camFocus.Z:0.0}) "
		+ $"placing {_placeType ?? "-"} slider {_hud.Flight.SliderValue:0.00} vel {_player.Velocity.Length():0.0} sz {ShipSizeZoom():0.00} station {_stationZoomNow:0.00} anchor {_anchorZoomNow:0.00} "
		+ $"reason {_camReason} autopilot {_autopilot} miner {_miner.Enabled} target {(_target is null ? "-" : "ja")} fight {_fight.Target.Value} screen {_hud.Screens.Current?.GetType().Name ?? "-"} docked {_docked?.Value ?? 0} pos ({_player.Position.X:0},{_player.Position.Z:0})";
	internal void TestVisitStation(StationId id) => VisitStation(id);
	internal void TestOpenShipMenu(ShipId id, SpaceAdventure.Ui.Screens.ShipMenuScreen.Tab tab) { _hud.ShipMenu.Current = tab; OpenShipMenu(id); }
	internal void TestEndSpectate() { SpaceSim.Core.Simulation.Commands.Cancel(_session.U, PlayerData); _fast = false; ExitSpectate(); if (_docked != null) Undock(); }
	internal Vector3 TestPlayerNodePos => _player.Position;
	internal bool TestPlayerNodeVisible => _player.Visible;

	internal void TestSetCam(float yawDeg, float pitchDeg, float distance)
	{
		_orbit.SetAngles(yawDeg, pitchDeg, distance);
		_camOffset = _orbit.Offset();
		SnapCam();
	}
	/// <summary>Rückansicht auf Höhe/Abstand setzen (Selbsttest Himmel; ohne Speichern).</summary>
	internal void TestSetChase(float height, float back)
	{
		_orbit.SetChase(height, back);
		_camOffset = _orbit.Offset();
	}
	/// <summary>„Kamera ↺“ wie ein Tipp auf den Knopf (Selbsttest).</summary>
	internal void TestResetCam() => ResetCamera();
	internal void TestCameraAction(string action) => OnCommandAction(action);
	/// <summary>Schaltet Autopilot und Auto-Mining ab, damit Lenkungstests nur die Handeingabe messen.</summary>
	internal void TestStopAutomation() { CancelAutopilot(); if (_miner.Enabled) SetAutoMining(false); }
	internal CameraMode TestCamMode => _orbit.Mode;
	/// <summary>Runde 44: Höhe und Abstand der Rückansicht.</summary>
	internal (float Height, float Back) TestCamChase => (_orbit.ChaseHeight, _orbit.ChaseBack);
	internal bool TestCamInvert => _orbit.InvertDrag;
	/// <summary>Simuliert einen Ein-Finger-Wisch und liefert das Solltempo aus der Lenkung (muss 0 sein: Touch steuert das Schiff nicht).</summary>
	internal float TestSwipe(Vector2 from, Vector2 to)
	{
		HandlePointer(0, from, pressed: true, motion: false);
		HandlePointer(0, to, pressed: true, motion: true);
		float throttle = ReadSteering(0.016f).throttle;
		HandlePointer(0, to, pressed: false, motion: false);
		return throttle;
	}
	internal bool TestHasLockTarget => LockTargetPosition() != null;
	/// <summary>Horizontale Richtung Schiff → Ziel (XZ, normiert) und Schiff → Kamera (normiert) für den Target-Lock-Test.</summary>
	internal (Vector2 ToTarget, Vector2 ToCamera)? TestLockGeometry()
	{
		if (LockTargetPosition() is not { } t) return null;
		var a = new Vector2(t.X - _player.Position.X, t.Z - _player.Position.Z);
		var c = new Vector2(_camOffset.X, _camOffset.Z);
		return (a.Normalized(), c.Normalized());
	}
	/// <summary>Aktuelle Kamera-Winkel und -Abstand (Selbsttest).</summary>
	internal (float Yaw, float Pitch, float Dist) TestCamAngles => (_orbit.YawDeg, _orbit.PitchDeg, _orbit.Distance);
	/// <summary>Runde 43b: Blickrichtung der Kamera (Welt) — Selbsttest: Winkel vor/nach dem Lösen der Anker.</summary>
	internal Vector3 TestCamForward => -_cam.GlobalTransform.Basis.Z;
	/// <summary>Runde 43b: Abbauziel direkt setzen (Selbsttest: Target-Lock auf den verankerten Fels).</summary>
	internal void TestSetMineTarget(int rockId) => _mineTarget = _session.U.Sectors[_session.U.PlayerSector].Asteroids.FirstOrDefault(a => a.Id == rockId);
	/// <summary>Aktueller Ist-Offset der Kamera relativ zum Schiff (Selbsttest).</summary>
	internal Vector3 TestCamOffset => new(_camOffset.X, _camOffset.Y, _camOffset.Z);
	internal Camera3D TestCam => _cam;
	/// <summary>Kamera/Hitbox-Runde, Selbsttest: ungleichmäßige Bildzeiten (0,5/1,6/0,9 × delta) wie auf dem Handy — die angedockte Kamera muss trotzdem ruhig laufen.</summary>
	internal static bool TestFrameJitter;

	internal Vector3 TestCamPos => _cam.Position;
	/// <summary>Weltposition des Spielerschiffs in der Ansicht (Selbsttest Himmel: Schiff außerhalb der Planetenscheibe).</summary>
	internal Vector3 TestShipViewPos => _player.Position;
	/// <summary>Bildschirm → Welt: Schnitt des Kamerastrahls durch diesen Pixel mit der XZ-Ebene (wie „Halten fliegt zum Zeiger“).</summary>
	internal Vector3? TestGroundPoint(Vector2 screen) => GroundPoint(screen);
	/// <summary>Welt → Bildschirm: projiziert einen Weltpunkt (Roundtrip-Prüfung mit gedrehter Kamera).</summary>
	internal Vector2 TestProject(Vector3 world) => _cam.UnprojectPosition(world);
}
