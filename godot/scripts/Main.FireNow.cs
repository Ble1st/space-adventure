using Godot;
using SpaceSim.Core.Model;

namespace SpaceAdventure;

/// <summary>
/// Kampf „Feuer sofort“ (docs/KAMPF.md, Handy-Test): FEUER, eine Waffengruppe oder ein Waffenschacht schießt ohne Scharfschalten auf die gewählte Station
/// bzw. das gewählte Tor, wenn kein Schiff Ziel ist — keine Zweitippbestätigung mehr. Wird dabei nichts abgefeuert (außer Reichweite, im falschen Winkel),
/// bleibt die Auswahl ein reines Ziel (der Autopilot zum Andocken wird nicht zu einem Anflug auf Waffenreichweite). Ist der Angriff ein Verbrechen,
/// erscheint genau ein kurzer Hinweis.
/// </summary>
public partial class Main
{
	/// <summary>Selbsttest: zuletzt gezeigter Verbrechenshinweis eines Angriffs („“ = keiner).</summary>
	internal string LastAttackHint { get; set; } = "";

	/// <summary>Macht die gewählte Station/das gewählte Tor zum Feuerziel, wenn noch kein Ziel scharf ist. true = gerade scharf gemacht.</summary>
	bool ArmSelectionForFire()
	{
		if (_session is null || _docked != null) return false;
		if (_fight.Target.Value != 0 || _fight.AtStation || _fight.AtGate) return false;
		var u = _session.U;
		if (_targetStation is { } sid && u.Stations.TryGetValue(sid, out var st) && st.Sector == u.PlayerSector
			&& SpaceSim.Core.Combat.PlayerGunnery.StationIssue(u, PlayerData, st) is null)
			_fight.ArmStation(sid);
		else if (_targetGate is { } gid && u.Gates.TryGetValue(gid, out var g) && g.Sector == u.PlayerSector
			&& SpaceSim.Core.Combat.PlayerGunnery.GateIssue(u, PlayerData, g) is null)
			_fight.ArmGate(gid);
		else return false;
		var sector = u.Sectors[u.PlayerSector];
		UpdateBays(sector, new Vec2(_player.Position.X, _player.Position.Z), Mathf.RadToDeg(_player.Heading));
		return true;
	}

	/// <summary>Nach dem Feuern: getroffen → Ziel bleibt scharf und „Ziel folgen“ hält es (ein Verbrechenshinweis); nichts abgefeuert → wieder nur Auswahl.</summary>
	void FinishSelectionFire(bool fired)
	{
		var u = _session.U;
		if (!fired)
		{
			_fight.ArmStation(default);
			_fight.ArmGate(default);
			var sector = u.Sectors[u.PlayerSector];
			UpdateBays(sector, new Vec2(_player.Position.X, _player.Position.Z), Mathf.RadToDeg(_player.Heading));
			return;
		}
		EnableAimAssist();
		if (_fight.AtStation && u.Stations.TryGetValue(_fight.StationTarget, out var st)) AttackCrimeHint(st);
		else if (_fight.AtGate && u.Gates.TryGetValue(_fight.GateTarget, out var g)) GateCrimeHint(g);
	}
}
