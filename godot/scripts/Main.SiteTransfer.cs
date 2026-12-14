using Godot;
using SpaceAdventure.World;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Baustelle ohne Liegeplatz (Regel <c>siteNoDock</c>, docs/STATIONEN.md): Kontexttaste „Material übergeben“ in der Nähe einer Baustelle, die etwas von der Fracht
/// braucht (Core <see cref="SiteHandover"/>), und der Materialstrom (<see cref="SiteTransfer"/>) bei jeder Lieferung im Spielersektor — Händler, Bauschiffe, Spieler.
/// Der Strom wird nur aus <see cref="ConstructionDelivered"/> und der Polier-Haltung gespeist; die Ansicht erfindet nichts.
/// </summary>
public partial class Main
{
	SiteTransfer _siteFx = null!;

	/// <summary>Selbsttest: der Materialstrom.</summary>
	internal SiteTransfer SiteFx => _siteFx;

	/// <summary>Baustelle in Übergabereichweite des aktiven Schiffs, die etwas von seiner Fracht braucht.</summary>
	Station? NearbySite()
	{
		var u = _session.U;
		if (!u.Rules.SiteNoDock || u.PlayerOnFoot || _spectate || _transition || _docked != null || PlayerData.Cargo.Count == 0) return null;
		return SiteHandover.Nearest(u, PlayerData);
	}

	void HandOverMaterial(StationId id)
	{
		var u = _session.U;
		if (!u.Stations.TryGetValue(id, out var site)) return;
		SyncPlayerData();
		bool ok = SiteHandover.Deliver(u, PlayerData, site, out var msg);   // ConstructionDelivered → SiteTransferEvent zeigt den Strom
		_sfx.Play(ok ? SfxId.Dock : SfxId.Click);
		_hud.Toast(msg, 4f);
	}

	/// <summary>Materialstrom zur Baustelle bei einer Lieferung im Spielersektor (immer „nicht verbraucht“: andere Handler sehen das Ereignis ebenfalls).</summary>
	void SiteTransferEvent(SimEvent e)
	{
		if (e is not ConstructionDelivered cd) return;
		var u = _session.U;
		if (!u.Stations.TryGetValue(cd.Site, out var site) || site.Sector != u.PlayerSector) return;
		Vector3? from = cd.Ship == u.PlayerShip ? _player.Position : _view.ShipPosition(cd.Ship);
		if (from is null && u.Ships.TryGetValue(cd.Ship, out var s)) from = new Vector3(s.Position.X, 0f, s.Position.Y);
		if (from is not { } f) return;
		var toShip = new Vec2(f.X, f.Z) - site.Position;
		var dir = toShip.Length < 0.01f ? Vec2.FromAngle(0f) : toShip.Normalized();
		var edge = site.Position + dir * (site.Radius * 0.96f);
		int crates = Mathf.Clamp((int)(cd.Units / 4f) + 2, 3, 10);
		_siteFx.Add(f + Vector3.Up * 0.6f, new Vector3(edge.X, 0.5f, edge.Y), 2.6f, crates);
	}
}
