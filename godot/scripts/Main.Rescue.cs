using SpaceAdventure.World;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Tankerrettung (docs/FLOTTEN.md Abschnitt 21): der Notruf im Menü ruft einen Tanker (Core <see cref="TankerRescue"/>), die Ansicht meldet das Tempo des
/// aktiven Schiffs (Tanken braucht Stillstand), zeigt Anflug/Tankfortschritt in der Routenzeile und meldet Ankunft und Ende.
/// </summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigte Rettungsmeldung.</summary>
	public string TestRescueText { get; private set; } = "";

	/// <summary>Notruf-Menüpunkt: Tanker rufen (Regel an) bzw. alter Sofort-Notruf (Regel aus).</summary>
	void CallEmergencyRescue()
	{
		SyncPlayerData();
		var u = _session.U;
		string message;
		bool ok;
		if (_docked != null) { ok = false; message = "Angedockt – Notruf nur im Flug."; }
		else
		{
			var r = TankerRescue.Call(u, PlayerData, allowStation: true, allowFallback: true);
			ok = r.Success; message = r.Message;
		}
		TestRescueText = message;
		_sfx.Play(ok ? SfxId.Pickup : SfxId.Click);
		ShowBase();
		_hud.Toast(message, 6f);
	}

	/// <summary>Meldet dem Core das Tempo des aktiven Schiffs (Einheiten/s); angedockt/im Sprung/zu Fuß/Befehlsstand = 0.</summary>
	void SyncRescueSpeed()
	{
		var u = _session.U;
		u.PlayerSpeed = _docked != null || _transition || _spectate || _player.Locked ? 0f : _player.Velocity.Length();
	}

	/// <summary>Routenzeile: Rettung (Anflug, Warten auf Stillstand, Tankfortschritt) vor der Mehrpunkt-Route.</summary>
	string RescueHudLine()
	{
		var u = _session.U;
		if (!TankerRescue.Active(u) || PlayerData.Stats.FuelCapacity <= 0f) return "";
		return TankerRescue.StatusOf(u, PlayerData) is { } s ? TankerRescue.StatusText(u, s) : "";
	}

	internal string TestRescueHudLine => RescueHudLine();

	bool RescueEvent(SimEvent e)
	{
		var u = _session.U;
		switch (e)
		{
			case RescueDispatched d when d.Target == u.PlayerShip: break;   // der Notruf zeigt die Meldung selbst
			case RescueFinished f when f.Target == u.PlayerShip:
				TestRescueText = f.Reason switch
				{
					"full" => "Tank voll – Tanker zieht ab.",
					"empty" => "Tanker leer – Tank gefüllt, Tanker zieht ab (bis zur nächsten Tankstelle reicht es).",
					"timeout" => "Tanker hat aufgegeben: du standest nicht still (Schub 0).",
					"funds" => "Tanker bricht ab: Kasse reicht nicht.",
					"war" => "Tanker bricht ab: seine Fraktion steht im Krieg mit dir.",
					"lost" => "Tanker bricht ab: seine Raffinerie ist weg.",
					_ => "Tanker bricht ab.",
				};
				_hud.Toast(TestRescueText, 5f);
				return true;
			case RescueFinished f2 when u.Ships.TryGetValue(f2.Target, out var ship) && ship.Owner == u.PlayerActor:
				_hud.Info($"{ShipNames.Display(u, ship)}: Rettung beendet ({f2.Reason}).");
				return true;
		}
		return false;
	}
}
