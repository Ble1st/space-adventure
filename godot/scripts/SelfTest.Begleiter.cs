using System.Collections.Generic;
using System.Linq;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 250 (Begleiter: Modell bleibt sichtbar, kein Clippen in den Träger): zwei Bordjäger starten aus dem Albatros, ein dritter eigener Falke folgt
/// ihm per Folgen-Befehl (Reise endet, Neuplanung, Liegen). Über 280 Ticks (ein Tick je Bild) hat jeder Begleiter in jedem Bild einen Marker mit sichtbarem
/// Modell (Voll- oder LOD-Körper), und sein Mittenabstand zum Träger liegt nie unter der Summe der halben Schiffslängen. Mit dem alten Verhalten
/// (Start auf Radius 10, Folgen bis zur Mitte, Marker-Abbau bei fehlender Momentaufnahme) scheitert die Prüfung.
/// </summary>
public partial class SelfTest
{
	ShipId _bgCarrier, _bgFollower;
	readonly List<ShipId> _bgShips = new();
	int _bgBad, _bgClip; float _bgMinGap = 1e9f;

	bool BegleiterStage(int f)
	{
		var u = _m.Session.U;
		if (f == 1) { _m.TestMenu("new:carrier"); return false; }
		if (f == 10)
		{
			u.Rules.PlayerRaids = false; u.PendingEncounters.Clear();
			u.Rules.EscortClearance = true;
			var c = u.Ships[u.PlayerShip]; _bgCarrier = c.Id;
			Carriers.Launch(u, c, auto: false);
			foreach (var s in Carriers.Launched(u, c.Id)) _bgShips.Add(s.Id);
			var model = u.ShipModels["falcon"]; var cls = u.ShipClasses[model.ClassKey];
			var at = u.StationsById().First(s => !s.IsBuildSite);
			var s2 = ShipPurchase.Create(u, u.NewShipId(), model.Key, cls.Slots, model.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, at, 0f);
			s2.DockedAt = default; s2.Sector = c.Sector; s2.Position = c.Position + new Vec2(130f, 20f);
			u.AddShip(s2); _bgFollower = s2.Id; _bgShips.Add(s2.Id);
			bool ok = Commands.Give(u, s2, new FollowCommand(c.Id), out var msg, ignoreCapacity: true);
			Check(ok, $"BG: Folgen-Befehl ({msg})");
			Check(_bgShips.Count == 3, $"BG: zwei Jäger gestartet + Folger ({_bgShips.Count})");
			_bgBad = 0; _bgClip = 0;
			return false;
		}
		if (f >= 12 && f < 292)
		{
			_m.Session.RunTicks(1);
			var view = _m.TestView;
			foreach (var id in _bgShips)
			{
				if (!u.Ships.ContainsKey(id)) { _bgBad++; continue; }
				if (view.TestModelVisible(id) != true) _bgBad++;
				var a = view.ShipPosition(id); var b = u.Ships.TryGetValue(_bgCarrier, out var cc) ? new Godot.Vector3(cc.Position.X, 0f, cc.Position.Y) : (Godot.Vector3?)null;   // der aktive Träger ist kein Marker (die Ansicht zeichnet ihn selbst)
				if (f > 14 && a is { } pa && b is { } pb && u.Ships.TryGetValue(id, out var sh) && u.Ships.TryGetValue(_bgCarrier, out var car))
				{
					float need = ShipStandoff.HalfLength(u, sh) + ShipStandoff.HalfLength(u, car);
					float gap = new Vec2(pa.X - pb.X, pa.Z - pb.Z).Length - need; _bgMinGap = System.MathF.Min(_bgMinGap, gap);
					if (gap < -0.5f) _bgClip++;
				}
			}
			return false;
		}
		if (f == 292)
		{
			Check(_bgBad == 0, $"BG: Begleiter immer mit sichtbarem Modell ({_bgBad} Fehlbilder)");
			Check(_bgClip == 0, $"BG: Begleiter nie im Rumpf des Trägers ({_bgClip} Bilder, kleinster Abstand über den halben Längen {_bgMinGap:0.0})");
			return true;
		}
		return false;
	}
}
