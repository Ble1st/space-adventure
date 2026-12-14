using Godot;
using SpaceAdventure.Ui.Screens;
using SpaceAdventure.World;
using SpaceSim.Core.Events;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Weapons;

namespace SpaceAdventure;

/// <summary>
/// Abschleppen per Traktorstrahl (docs/SCHIFFSSLOTS.md Abschnitt 15) in der Ansicht. Die Taste „Traktor“ gilt dem Schlepp, sobald ein Schiff als Ziel gewählt ist (verbinden) oder
/// einer hängt (lösen); sonst bleibt sie der Erzstrahl. Alle Regeln liegen im Kern (<see cref="Towing"/>); hier nur: Tempofaktor auf das Flugmodell, Schritt mit Lage des Schleppers,
/// Seil, Taste und Meldungen.
/// </summary>
public partial class Main
{
	float _towBrokeLeft;
	/// <summary>Letzte Meldung des Abschleppens (Selbsttest).</summary>
	internal string LastTowMessage { get; private set; } = "";

	Tow? CurrentTow => _session.U.Tows.Count > 0 ? Towing.OfTower(_session.U, PlayerData.Id) : null;
	internal bool TestTowActive => CurrentTow is not null;
	internal Tow? TestTow => CurrentTow;
	/// <summary>Selbsttest: Strahl auf ein Schiff (gleicher Weg wie die Taste mit gewähltem Ziel).</summary>
	internal bool TestTowConnect(ShipId id) { if (!TestSelectShip(id)) return false; return TowDown(); }
	internal bool TestTowRelease() => TowDown();
	internal bool TestTowRopeVisible => _mining.TowRopeVisible;
	internal Vec2 TestPlayerPos => new(_player.Position.X, _player.Position.Z);
	internal float TestPlayerSpeed => _player.Velocity.Length();

	/// <summary>Tempofaktor des Schleppers für das Flugmodell (1 ohne Schlepp; Patt 0).</summary>
	float TowSpeedFactor()
	{
		var tow = CurrentTow;
		if (tow is null || !_session.U.Ships.TryGetValue(tow.Towed, out var towed)) return 1f;
		return Towing.Strain(_session.U, PlayerData, towed).TowerSpeedFactor;
	}

	/// <summary>Ein Schleppschritt (je Flug-Teilschritt, nach dem Flugmodell): das gezogene Schiff folgt dem Seil, ein unterlegener Schlepper wird mitgerissen.</summary>
	void StepTowing(float dt)
	{
		_towBrokeLeft = Mathf.Max(0f, _towBrokeLeft - dt);
		var tow = CurrentTow;
		if (tow is null || _docked != null || _transition) return;
		var pos = new Vec2(_player.Position.X, _player.Position.Z);
		var res = Towing.Step(_session.U, tow, pos, new Vec2(-Mathf.Sin(_player.Heading), -Mathf.Cos(_player.Heading)), _player.Velocity.Length(), dt, _view.PlayerObstacles);
		if (res.TowerShift.Length > 0f) _player.Position += new Vector3(res.TowerShift.X, 0, res.TowerShift.Y);
	}

	/// <summary>Seil zeichnen (einmal je Bild, aus <see cref="ShowMining"/>).</summary>
	void ShowTow()
	{
		var tow = CurrentTow;
		if (tow is null || _docked != null || _view.ShipPosition(tow.Towed) is not { } at) { _mining.SetTow(null, null, false); return; }
		var u = _session.U;
		float max = Towing.MaxLength(u, PlayerData);
		bool strained = tow.Outcome is TowOutcome.Stalemate or TowOutcome.TowedWins || max > 0f && tow.Length > 0.8f * max;
		_mining.SetTow(_player.Position, at, strained);
	}

	/// <summary>Taste „Traktor“ bei gewähltem Ziel bzw. laufendem Schlepp (true = behandelt, sonst bleibt der Erzstrahl).</summary>
	bool TowDown()
	{
		var u = _session.U;
		if (!u.Rules.Towing) return false;
		var tow = CurrentTow;
		if (tow is not null)
		{
			Towing.Release(u, tow, "manual", "Strahl gelöst.");
			return true;
		}
		if (_fight.Target.Value == 0 || !u.Ships.TryGetValue(_fight.Target, out var target)) return false;
		SyncPlayerData();
		var pos = new Vec2(_player.Position.X, _player.Position.Z);
		var made = Towing.Connect(u, PlayerData, target, pos, out var message);
		LastTowMessage = message;
		if (made is null) { _hud.Toast(message, 4f); _sfx.Play(SfxId.Click); return true; }
		_tractorOn = false;   // der Erzstrahl ruht, solange der Schlepp hängt
		if (_miner.Enabled) SetAutoMining(false, "Auto-Mining aus (Schlepp)");
		_sfx.Play(SfxId.Pickup);
		return true;
	}

	/// <summary>Zustand der Taste „Traktor“ bei gewähltem Schiff/Schlepp (true = behandelt, sonst Erzstrahl-Anzeige).</summary>
	bool TowBay(int i, WeaponBay bay)
	{
		var u = _session.U;
		if (bay.Key != "tractor" || !u.Rules.Towing) return false;
		var tow = CurrentTow;
		if (tow is not null)
		{
			BayState st = tow.Outcome is TowOutcome.Stalemate or TowOutcome.TowedWins ? BayState.OutsideArc : BayState.Ready;   // orange = Strahl lösen
			string detail = _towBrokeLeft > 0f ? "gerissen" : Towing.StatusText(u, tow);
			_bayStates[i] = st;
			_bayViews[i] = new BayView { Name = "Traktor", Place = "Schlepp · Lösen", Detail = detail, State = st, Reload = 1f, Facing = bay.Facing, ArcDegrees = bay.ArcDegrees };
			return true;
		}
		if (_fight.Target.Value == 0 || !u.Ships.TryGetValue(_fight.Target, out var target)) return false;
		var pos = new Vec2(_player.Position.X, _player.Position.Z);
		string? issue = Towing.ConnectIssue(u, PlayerData, target, pos);
		if (issue is null)
		{
			_bayStates[i] = BayState.Ready;
			_bayViews[i] = new BayView { Name = "Traktor", Place = $"Strahl · {PlayerData.Stats.TractorRange:0} m", Detail = "SCHLEPPEN", State = BayState.Ready, Reload = 1f, Facing = bay.Facing, ArcDegrees = bay.ArcDegrees };
			return true;
		}
		// Kurzgrund (passt in die 176-px-Taste); der volle Satz kommt beim Tippen als Meldung
		string shortWhy = issue.StartsWith("Zu weit") ? $"zu weit · {Vec2.Distance(pos, target.Position):0} m" : issue.StartsWith("Kein Traktorstrahl") ? "kein Modul"
			: issue.StartsWith("Nicht im Gefecht") ? "im Gefecht" : issue.Contains("Befehl") || issue.Contains("Kommando") ? "unter Befehl" : "kein Halt";
		bool noModule = PlayerData.Stats.TractorRange <= 0f;
		if (noModule) return false;   // ohne Modul bleibt die Taste der Erzstrahl, die Meldung kommt erst beim Tippen
		_bayStates[i] = BayState.NoTarget;
		_bayViews[i] = new BayView { Name = "Traktor", Place = $"Strahl · {PlayerData.Stats.TractorRange:0} m", Detail = shortWhy, State = BayState.NoTarget, Reload = 0f, Facing = bay.Facing, ArcDegrees = bay.ArcDegrees };
		return true;
	}

	/// <summary>Abschleppen (15b): bleibt der Strahl beim Torsprung bestehen (towCarry, manueller Schlepp, Schleppgut parkt frei)?</summary>
	bool TowCarries => _session.U.Rules.TowCarry && CurrentTow is { Fleet: false } t && _session.U.Ships.TryGetValue(t.Towed, out var w) && w.Transit is null && w.DockedAt.Value == 0;

	/// <summary>Vor dem Torsprung mit Schleppgut: Kontrollpunkt für das Schleppgut (Core <see cref="Towing.CarryGateIssue"/>); abgewiesen = der Strahl löst sich, Meldung.</summary>
	void TowGateCheck(Gate gate)
	{
		var u = _session.U;
		if (CurrentTow is not { Fleet: false } t || !u.Ships.TryGetValue(t.Towed, out var towed)) return;
		SyncPlayerData();
		if (Towing.CarryGateIssue(u, PlayerData, towed, gate) is not { } why) return;
		TowReleaseFor("gate", why);
		LastTowMessage = why;
		_hud.Toast(why, 4f);
	}

	/// <summary>Nach dem Torsprung: das Schleppgut parkt hinter dem Schlepper am Austritt (Ruhelänge des Seils).</summary>
	void TowJumpWith(Vec2 gate, Vec2 dir)
	{
		var u = _session.U;
		if (u.Tows.Count == 0 || CurrentTow is not { Fleet: false }) return;
		SyncPlayerData();
		var behind = new Vec2(_player.Position.X, _player.Position.Z) - dir * u.Rules.TowRopeRest;
		if (Towing.JumpWith(u, PlayerData, behind)) _hud.Toast("Das Schleppgut springt mit durchs Tor.", 3f);
		else TowReleaseFor("jumped", "Sprung durchs Tor — der Strahl löst sich.");
	}

	/// <summary>Andocken mit Schleppgut (15b): liefert es an der Station ab (Hangar bzw. Werft kauft das Wrack). false = der Strahl wird wie bisher gelöst.</summary>
	bool TowDockDeliver(Station st)
	{
		var u = _session.U;
		if (u.Tows.Count == 0 || CurrentTow is not { Fleet: false }) return false;
		SyncPlayerData();
		string? msg = Towing.OnTowerDocked(u, PlayerData, st);
		if (msg is null) return false;
		LastTowMessage = msg;
		_hud.Toast(msg, 5f);
		return true;
	}

	/// <summary>Löst den Strahl vor Andocken/Sprung/Schiffswechsel (der Kern löst sonst im nächsten Tick).</summary>
	void TowReleaseFor(string reason, string message)
	{
		if (_session.U.Tows.Count > 0) Towing.ReleaseOf(_session.U, PlayerData.Id, reason, message);
	}

	bool TowEvent(SimEvent e)
	{
		switch (e)
		{
			case TowStarted ts:
				_hud.Toast(ts.Message, ts.Theft ? 5f : 3f);
				if (ts.Theft) _hud.Alert("Fremdes Schiff im Schlepp — Diebstahl!", 4f);
				return true;
			case TowReleased tr:
				LastTowMessage = tr.Message;
				if (tr.Reason == "snapped") _towBrokeLeft = 4f;
				_mining.SetTow(null, null, false);
				if (tr.Tower == _session.U.PlayerShip) { _hud.Toast(tr.Message, tr.Reason == "snapped" ? 4f : 3f); _sfx.Play(tr.Reason == "snapped" ? SfxId.Crack : SfxId.Click); }
				return true;
		}
		return false;
	}
}
