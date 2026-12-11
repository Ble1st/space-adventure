using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Comms;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Funk Stufe 1: „📡 Funk“ in der Scanliste öffnet das Gespräch mit dem Ziel (<see cref="Ui.Screens.HailPanel"/>). Themen und Wirkung kommen nur aus
/// <see cref="Hail"/> (Core); die Ansicht zeigt die Antwort und öffnet bei Bedarf das Schiffsmenü.
/// </summary>
public partial class Main
{
	HailTarget? _hailTarget;
	bool _hailWired;

	partial void OpenHailPartial(ScanContact c, ref bool handled)
	{
		if (c.Kind is not (ScanKind.Ship or ScanKind.Station)) return;
		OpenHailTo(c.Kind == ScanKind.Ship ? HailTarget.OfShip(new ShipId(c.Id)) : HailTarget.OfStation(new StationId(c.Id)));
		handled = true;
	}

	void OpenHailTo(HailTarget t)
	{
		WireHail();
		_hailTarget = t;
		_hud.Flight.SetHailOpen(true);
		_hud.Flight.Hail.SetView(Hail.View(_session.U, t));
	}

	void WireHail()
	{
		if (_hailWired) return;
		_hailWired = true;
		_hud.Flight.Hail.CloseRequested += CloseHail;
		_hud.Flight.Hail.Topic += key =>
		{
			if (_hailTarget is not { } t) return;
			_sfx.Play(SfxId.Click);
			var r = Hail.Execute(_session.U, t, key);
			_hud.Flight.Hail.SetReply(r.Message, r.Success);
			_hud.Flight.Hail.SetView(Hail.View(_session.U, t));
			if (r.OpenShipMenu && t.Ship.Value != 0) { CloseHail(); OpenShipMenu(t.Ship); }
			else if (r.OpenCommands && t.Ship.Value != 0) { CloseHail(); _hud.CcFleet.Select(t.Ship); OpenCcArea(Ui.Screens.CommandAreas.Fleet); }   // Verbandsrunde: Befehlswahl für dieses Schiff
			else if (r.SwitchShip && t.Ship.Value != 0) { CloseHail(); _fight.ClearTarget(); SwitchRemote(t.Ship); }   // gleicher Weg wie „Übernehmen“ in der Flotte
		};
	}

	void CloseHail()
	{
		_hailTarget = null;
		_hud.Flight.SetHailOpen(false);
	}

	/// <summary>Solange offen: Themen neu berechnen (Warnfristen, Kasse, Ziel verschwunden).</summary>
	void RefreshHail()
	{
		if (_hailTarget is not { } t || !_hud.Flight.HailOpen) return;
		_hud.Flight.Hail.SetView(Hail.View(_session.U, t));
	}

	/// <summary>Verbandsrunde: gewähltes Ziel ist ein eigenes (nicht aktives) Schiff → Funk statt Andocken/Springen; null = keins.</summary>
	ShipId? OwnTargetForHail()
	{
		var u = _session.U;
		var id = _fight.Target;
		if (id.Value == 0 || id == u.PlayerShip || !u.Ships.TryGetValue(id, out var s) || !s.IsPlayer || s.Owner != u.PlayerActor) return null;
		return id;
	}

	internal HailTarget? TestHailTarget => _hailTarget;
	internal void TestOpenHail(HailTarget t) => OpenHailTo(t);
	/// <summary>Stufe A: Selbsttest — Funk zum Schiff öffnen und das Thema (Teil des Tastentexts) antippen, wenn es freigegeben ist; false = Thema fehlt oder gesperrt.</summary>
	internal bool TestHailPress(ShipId ship, string topicPart)
	{
		OpenHailTo(HailTarget.OfShip(ship));
		var b = _hud.Flight.Hail.TestTopic(topicPart);
		if (b is null || b.State == Ui.Kit.KitButtonState.Disabled) return false;
		b.TestPress();
		return true;
	}
	/// <summary>Stufe A: Selbsttest — offene Funkansicht des Ziels schließen.</summary>
	internal void TestCloseHail() => CloseHail();
}
