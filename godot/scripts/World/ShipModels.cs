using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace SpaceAdventure.World;

/// <summary>
/// Runde 11: eine sichtbare Geschützstellung (Hardpoint) aus <c>ships.json</c> bzw. <c>stations.json</c> — Mündung <see cref="Pos"/> und Grund-Schussrichtung
/// <see cref="Dir"/> im Modellraum (Schiffe: Bug −Z, Halblänge 1; Stationen: Radius 1), bei Türmen der Node <c>Turret_&lt;slot&gt;</c> (Drehachse lokal +Y, Rohr in Ruhe −Z).
/// </summary>
public sealed record HardpointDef(int Index, string Kind, Vector3 Pos, Vector3 Dir, string? Node, bool Empty, Vector3 Size = default, string? Module = null);

/// <summary>Daten eines Schiffsmodells aus <c>ships.json</c> (nur die Felder, die das Spiel braucht).</summary>
public sealed record ShipModelInfo(string Key, string Size, float Scale, List<HardpointDef> Hardpoints, List<string> Rotors, List<string> Jaws, string Mining = "", float ContactRadius = 0f, List<string>? Arms = null, Vector3? ArmTip = null);

/// <summary>
/// Gebundene Stellungen einer Modell-Instanz: löst die Turm-Nodes auf, rechnet die Mündung in das Koordinatensystem des Turms um (dreht der Turm, wandert sie
/// mit) und richtet Türme aus. Nur Darstellung — welche Waffe feuert, entscheidet der Core (Slot im Ereignis).
/// </summary>
public sealed class HardpointSet
{
	sealed class Bound
	{
		public HardpointDef Def = null!;
		public Node3D Anchor = null!;        // Turm-Node oder Modellwurzel
		public Vector3 Local;                // Mündung im Raum des Ankers
		public Vector3 LocalDir;             // Schussrichtung im Raum des Ankers
		public Basis Rest;                   // Ruhelage des Turms (Basis relativ zum Elternknoten)
		public float Angle;                  // aktuelle Drehung um die Turmachse
		public float Facing;                 // zuletzt gezeigter Ausgleichswinkel (Grad, Kernmaßstab): Slot-Richtung minus Ruhelage des Nodes
		public bool Turret;                  // Anker ist ein drehbarer Turm-Node (aus dem Rumpf oder zur Laufzeit erzeugt)
		public bool Aims = true;             // die aufgesetzte Waffe richtet sich aus (Laser/Massebeschleuniger/PD); Raketenwerfer und Abdeckung nicht
		public Node3D? HullAnchor;           // Anker des Rumpfs (Turm-Node bzw. Modellwurzel), zu dem Place() zurückkehrt
		public Basis HullRest;               // Ruhelage des Rumpf-Turms
		public Vector3 HullLocal, HullLocalDir;   // Mündung/Richtung im Raum des Rumpf-Ankers
		public bool HullIsTurret;
		public Node3D? Owned;                // zur Laufzeit erzeugter Turm-Node (Mehrzweck-Sockel auf einer Schacht-/Stumpfstellung)
		public Node3D? Weapon;               // aufgesetztes Waffenmodell (null = nur Sockel bzw. Rumpfstumpf)
		public string? WeaponKey;            // Optikschlüssel der aufgesetzten Waffe ("" = keine)
		public string? Applied = Unset;      // Modulschlüssel, für den die Optik zuletzt gewählt wurde (Unset = noch nie)
	}

	const string Unset = "\u0000";

	readonly Dictionary<int, Bound> _byIndex = new();

	/// <summary>Zahl der gebundenen Stellungen.</summary>
	public int Count => _byIndex.Count;
	/// <summary>Zahl der Stellungen mit drehbarem Turm-Node.</summary>
	public int TurretCount { get { int n = 0; foreach (var b in _byIndex.Values) if (b.Turret && b.Aims) n++; return n; } }

	/// <summary>Stellungen an ein instanziertes Modell (<paramref name="model"/> = Szenenwurzel, Modellraum = ihr lokaler Raum) binden.</summary>
	public static HardpointSet Bind(Node3D model, IEnumerable<HardpointDef> defs)
	{
		var set = new HardpointSet();
		foreach (var d in defs)
		{
			var b = new Bound { Def = d, Anchor = model, Local = d.Pos, LocalDir = d.Dir };
			if (d.Node is { Length: > 0 } name && Find(model, name, Transform3D.Identity, out var node, out var rest) && node is not null)
			{
				// Mündung in den Turmraum: Ruhetransform des Turms im Modellraum invertieren
				var inv = rest.AffineInverse();
				b.Anchor = node; b.Local = inv * d.Pos; b.LocalDir = (inv.Basis * d.Dir).Normalized();
				b.Rest = node.Transform.Basis; b.Turret = true;
			}
			b.HullAnchor = b.Anchor; b.HullRest = b.Rest; b.HullLocal = b.Local; b.HullLocalDir = b.LocalDir; b.HullIsTurret = b.Turret;
			set._byIndex[d.Index] = b;
		}
		return set;
	}

	static bool Find(Node n, string name, Transform3D xf, out Node3D? found, out Transform3D at)
	{
		foreach (var c in n.GetChildren())
		{
			if (c is not Node3D c3) continue;
			var t = xf * c3.Transform;
			if (c3.Name == name) { found = c3; at = t; return true; }
			if (Find(c3, name, t, out found, out at)) return true;
		}
		found = null; at = Transform3D.Identity;
		return false;
	}

	/// <summary>
	/// „Geschütze je Modul“: setzt je Stellung die Waffenoptik des Moduls im Fit-Slot auf (<see cref="WeaponModels"/>); Slot ohne Modul = Abdeckung (Türme) bzw.
	/// nur Sockel/Stumpf (starre Waffen, Schächte). Ändert sich der Modulschlüssel einer Stellung nicht, kostet der Aufruf nur einen String-Vergleich je Stellung.
	/// Stellungen ohne Fit-Eintrag (Slot-Index ≥ Fit-Länge) zeigen das Modul aus <c>ships.json</c> (Standard-Fit des Modells). Die Mündung kommt danach aus dem Waffenmodell.
	/// Liefert true, wenn sich mindestens eine Stellung geändert hat.
	/// </summary>
	public bool ApplyFit(Node3D model, IReadOnlyList<string?>? fit)
	{
		bool changed = false;
		foreach (var b in _byIndex.Values)
		{
			string? module = fit is not null && b.Def.Index >= 0 && b.Def.Index < fit.Count ? fit[b.Def.Index] : b.Def.Module;
			if (ReferenceEquals(module, b.Applied) || (b.Applied != Unset && module == b.Applied)) continue;
			b.Applied = module;
			Place(model, b, module);
			changed = true;
		}
		return changed;
	}

	/// <summary>Optikschlüssel der aufgesetzten Waffe an Stellung <paramref name="index"/> (Selbsttest); "" = nur Sockel, null = keine Stellung.</summary>
	public string? WeaponKeyOf(int index) => _byIndex.TryGetValue(index, out var b) ? b.WeaponKey ?? "" : null;

	/// <summary>Aufgesetztes Waffenmodell an Stellung <paramref name="index"/> (Selbsttest); null = keins.</summary>
	public Node3D? WeaponNodeOf(int index) => _byIndex.TryGetValue(index, out var b) ? b.Weapon : null;

	/// <summary>
	/// Mehrzweck-Sockel: jede Waffenstellung zeigt die Optik des eingebauten Moduls — unabhängig von der Rumpfart der Stellung (Turm, Schacht, starres Rohr).
	/// Laser/Massebeschleuniger/PD sitzen auf einem drehbaren Turm-Node (aus dem Rumpf oder zur Laufzeit auf der Schachtplatte erzeugt, Drehachse = Rumpf-oben bzw. unten),
	/// Raketenwerfer zeigen ihr Schachtfeld (auf Platte, Turmsockel oder als Kasten vor der starren Stellung, Austritt nach <c>dir</c>), leer = Abdeckung.
	/// Starre Bugwaffen (gun) behalten für Laser/Massebeschleuniger die starre Rohrfassung (Bogenstellung), PD sitzt auf einem kleinen Turm, Raketen als Kasten nach vorn.
	/// </summary>
	static void Place(Node3D model, Bound b, string? module)
	{
		// Rückbau: Waffe, zur Laufzeit erzeugter Turm; Anker zurück auf den Rumpf-Anker
		if (b.Weapon is { } old) { old.GetParent()?.RemoveChild(old); old.QueueFree(); b.Weapon = null; }
		if (b.Owned is { } own) { own.GetParent()?.RemoveChild(own); own.QueueFree(); b.Owned = null; }
		b.Anchor = b.HullAnchor!; b.Turret = b.HullIsTurret; b.Rest = b.HullRest; b.Local = b.HullLocal; b.LocalDir = b.HullLocalDir; b.Angle = 0f; b.Facing = 0f; b.Aims = b.HullIsTurret;
		if (b.HullIsTurret) b.Anchor.Basis = b.HullRest;
		var d = b.Def;
		string? key = WeaponModels.Resolve(module, d.Kind);
		b.WeaponKey = key;
		if (key is null || WeaponModels.Instantiate(key) is not { } w) return;
		b.Weapon = w;
		var info = WeaponModels.Info(key)!;
		bool missile = info.Kind == "missile";
		bool aimed = info.Kind is "turret" or "pd";   // "gun" = starre Fassung, nur auf starren Stellungen
		float sz = d.Size.X > 0f ? d.Size.X : 0.1f;
		var dir = d.Dir.Normalized();
		if (d.Kind is "turret" or "pd")
		{
			// Rumpf-Turm: Waffe als Kind des Turm-Nodes (Ursprung = Sockelmitte, oben = +Y, Rohr −Z); Raketenwerfer als nicht drehendes Schachtfeld auf dem Sockel
			float f = missile ? (d.Kind == "pd" ? 0.75f : 1.2f) * sz : sz;
			var scale = missile ? new Vector3(f, 1.5f * f, f) : Vector3.One * f;
			w.Basis = Basis.FromScale(scale);
			w.Position = Vector3.Zero;
			b.Anchor.AddChild(w);
			b.Local = info.Muzzle * scale;
			b.LocalDir = missile ? Vector3.Up : info.Dir;
			b.Aims = aimed;
		}
		else if (d.Kind == "missile")
		{
			float sx = d.Size.X > 0f ? d.Size.X : 0.1f, sy = d.Size.Z > 0f ? d.Size.Z : sx;
			if (aimed)
			{
				// Turm zur Laufzeit auf der Schachtplatte: Drehachse = Rumpf-oben (bei Bauchfeldern unten), Rohr in Ruhe nach vorn (−Z)
				float s = 0.6f * Mathf.Min(sx, sy) / 0.78f;
				var node = RuntimeTurret(model, b, d.Pos, dir.Y < -0.5f);
				w.Basis = Basis.FromScale(Vector3.One * s);
				node.AddChild(w);
				b.Local = info.Muzzle * s;
				b.LocalDir = info.Dir;
			}
			else
			{
				// Schachtfeld (oder Abdeckung): Grundfläche 1×1 → Breite (X) × Tiefe (Z); Austritt nach d.Dir (oben, unten oder vorn)
				var basis = BasisToward(dir);
				var scale = key == "cap" ? Vector3.One * Mathf.Min(sx, sy) : new Vector3(sx, 1.5f * 0.5f * (sx + sy), sy);
				w.Basis = basis * Basis.FromScale(scale);
				w.Position = d.Pos;
				model.AddChild(w);
				b.Local = d.Pos + basis * (info.Muzzle * scale);
				b.LocalDir = dir;
				b.Aims = false;
			}
		}
		else
		{
			// starre Stellung (gun): Laser/Massebeschleuniger = starres Rohr (Mündung auf der Stellungsmündung); PD = kleiner Turm; Rakete = Kasten nach vorn
			if (info.Kind == "gun")
			{
				var basis = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.99f ? Basis.Identity : Basis.LookingAt(dir, Vector3.Up);
				if (Mathf.Abs(dir.Dot(Vector3.Up)) <= 0.99f && !FixedMounts)
				{
					// Bogenstellung (fester Slot, Bogen < 360): das Rohr sitzt auf einem Dreh-Node um die Hochachse; der Core dreht den Turm innerhalb des Bogens
					// (Turmwinkel im Spielzustand), die Ansicht zeigt genau diesen Winkel — vorher stand das Rohr starr und schoss trotzdem seitlich (Handytest).
					var node = new Node3D { Name = $"Turret_{d.Index}", Position = d.Pos, Basis = basis };
					model.AddChild(node);
					b.Owned = node; b.Anchor = node; b.Turret = true; b.Aims = true; b.Rest = node.Basis; b.Angle = 0f; b.Facing = 0f;
					w.Basis = Basis.FromScale(Vector3.One * sz);
					w.Position = -(info.Muzzle * sz);
					node.AddChild(w);
					b.Local = Vector3.Zero; b.LocalDir = new Vector3(0f, 0f, -1f);
				}
				else
				{
					w.Basis = basis * Basis.FromScale(Vector3.One * sz);
					w.Position = d.Pos - basis * (info.Muzzle * sz);
					model.AddChild(w);
					b.Local = d.Pos; b.LocalDir = dir; b.Aims = false;
				}
			}
			else if (aimed)
			{
				var node = RuntimeTurret(model, b, d.Pos - dir * (GunRootAimed * sz), false);   // Sitz = Rohrwurzel der starren Stellung (Stumpf), nicht davor
				float s = 0.8f * sz;
				w.Basis = Basis.FromScale(Vector3.One * s);
				node.AddChild(w);
				b.Local = info.Muzzle * s; b.LocalDir = info.Dir;
			}
			else
			{
				float f = 1.2f * sz;
				var basis = BasisToward(dir);
				var scale = key == "cap" ? Vector3.One * f * 0.6f : new Vector3(f, 1.5f * f, f);
				w.Basis = basis * Basis.FromScale(scale);
				w.Position = d.Pos - dir * (GunRootLauncher * sz);   // Sitz = Rohrwurzel (Mündung − 2 sz), vorher 1 sz: der Werfer schwebte vor dem Stumpf
				model.AddChild(w);
				b.Local = w.Position + basis * (info.Muzzle * scale); b.LocalDir = dir; b.Aims = false;
			}
		}
	}

	/// <summary>Sitz einer Fremdwaffe auf einer starren Bugstellung (kind gun): Abstand der Rohrwurzel hinter der Mündung in Waffenmaßstäben (Blender: Rohrlänge = 2 sz; verify_weapon_mount.py).</summary>
	/// <summary>Regel „feste Stellungen“: Bogenstellungen (kind gun) sitzen starr, nur echte Türme drehen.</summary>
	public static bool FixedMounts;

	const float GunRootLauncher = 2f, GunRootAimed = 2.4f;

	/// <summary>Basis, die Modell-+Y auf die Richtung <paramref name="to"/> dreht (nach unten: halbe Drehung um X).</summary>
	static Basis BasisToward(Vector3 to) => to.Y < -0.99f ? new Basis(Vector3.Right, Mathf.Pi) : new Basis(new Quaternion(Vector3.Up, to));

	/// <summary>Dreh-Node <c>Turret_&lt;slot&gt;</c> zur Laufzeit am Modell (Ursprung <paramref name="at"/>, Drehachse oben bzw. unten, Rohr in Ruhe nach vorn); wird Anker der Stellung.</summary>
	static Node3D RuntimeTurret(Node3D model, Bound b, Vector3 at, bool down)
	{
		var node = new Node3D { Name = $"Turret_{b.Def.Index}", Position = at };
		node.Basis = down ? new Basis(Vector3.Back, Mathf.Pi) : Basis.Identity;   // unten: Y → −Y, Rohr bleibt nach −Z
		model.AddChild(node);
		b.Owned = node; b.Anchor = node; b.Turret = true; b.Aims = true; b.Rest = node.Basis; b.Angle = 0f; b.Facing = 0f;
		return node;
	}

	/// <summary>Gibt es eine Stellung für diesen Slot/dieses Geschütz?</summary>
	public bool Has(int index) => _byIndex.ContainsKey(index);

	/// <summary>Mündung in Weltkoordinaten (Knoten muss im Baum sein); null ohne Stellung.</summary>
	public Vector3? Muzzle(int index) => _byIndex.TryGetValue(index, out var b) && b.Anchor.IsInsideTree() ? b.Anchor.GlobalTransform * b.Local : null;

	/// <summary>Grund-Schussrichtung in Weltkoordinaten (Raketenschächte zeigen nach oben); null ohne Stellung.</summary>
	public Vector3? Direction(int index) => _byIndex.TryGetValue(index, out var b) && b.Anchor.IsInsideTree() ? (b.Anchor.GlobalTransform.Basis * b.LocalDir).Normalized() : null;

	/// <summary>Turm <paramref name="index"/> zum Ziel drehen (weich mit <paramref name="rate"/> rad/s; rate ≤ 0 = sofort). Starre Rohre und Schächte bleiben.</summary>
	public void Aim(int index, Vector3 worldTarget, float delta, float rate = 6f)
	{
		if (!_byIndex.TryGetValue(index, out var b) || !b.Turret || !b.Aims || b.Def.Kind == "gun" || !b.Anchor.IsInsideTree() || b.Anchor.GetParent() is not Node3D parent) return;
		var local = parent.GlobalTransform.AffineInverse() * worldTarget - b.Anchor.Transform.Origin;
		var axis = b.Rest.Y.Normalized();
		var flat = local - axis * local.Dot(axis);
		var fwd = -b.Rest.Z.Normalized();
		fwd -= axis * fwd.Dot(axis);
		if (flat.LengthSquared() < 1e-6f || fwd.LengthSquared() < 1e-6f) return;
		flat = flat.Normalized(); fwd = fwd.Normalized();
		float want = Mathf.Atan2(axis.Dot(fwd.Cross(flat)), fwd.Dot(flat));
		b.Angle = rate <= 0f ? want : Mathf.LerpAngle(b.Angle, want, 1f - Mathf.Exp(-rate * delta));
		b.Facing = 0f;
		b.Anchor.Basis = new Basis(axis, b.Angle) * b.Rest;
	}

	/// <summary>
	/// „Türme richten aus“: zeigt genau den Spielzustand — Winkel je Slot in Grad relativ zur Slot-Richtung (Core <c>ShipSystemsState.TurretDelta</c>, positiv =
	/// nach Backbord/links); null/fehlend = Ruhelage in der Slot-Richtung. Keine Glättung: Bild = Zustand. Starre Rohre, Schächte und Werfer drehen nicht.
	/// Der Ausgleich <paramref name="facingDeg"/> dreht die Ruhelage des Modell-Nodes auf die Slot-Richtung: der Core misst den Turmwinkel an der Slot-Ausrichtung
	/// (<c>slotArcs</c>, z. B. Backbord beim Leviathan), der Modell-Node ruht aber mit Rohr nach Bug — ohne Ausgleich zeigte jeder Turm um den Unterschied daneben.
	/// </summary>
	public void ShowAngles(IReadOnlyList<float>? deltaDeg, IReadOnlyList<float>? facingDeg = null)
	{
		foreach (var (i, b) in _byIndex)
		{
			if (!b.Turret || !b.Aims || !b.Anchor.IsInsideTree()) continue;
			float deg = deltaDeg is not null && i < deltaDeg.Count ? deltaDeg[i] : 0f;
			float facing = facingDeg is not null && i < facingDeg.Count ? facingDeg[i] - RestBearingDeg(b) : 0f;
			ShowTurret(b, deg + facing, facing);
		}
	}

	/// <summary>Wie <see cref="ShowAngles(IReadOnlyList{float}?, IReadOnlyList{float}?)"/>, aber liest Winkel und Slot-Ausrichtungen direkt vom Schiff des Cores.</summary>
	public void ShowAngles(SpaceSim.Core.Model.Ship ship)
	{
		var delta = ship.Systems.TurretDelta;
		foreach (var (i, b) in _byIndex)
		{
			if (!b.Turret || !b.Aims || !b.Anchor.IsInsideTree()) continue;
			float deg = delta is not null && i < delta.Length ? delta[i] : 0f;
			float facing = SpaceSim.Core.Combat.TurretTracking.FacingOf(ship, i) - RestBearingDeg(b);
			ShowTurret(b, deg + facing, facing);
		}
	}

	/// <summary>Setzt den Turm auf <paramref name="deg"/> Grad relativ zur Slot-Richtung (Kernmaßstab; <paramref name="facing"/> = zuletzt genutzter Ausgleich, für <see cref="ShownDeltaDeg"/>).</summary>
	static void ShowTurret(Bound b, float deg, float facing)
	{
		var axis = b.Rest.Y.Normalized();
		float sign = axis.Dot(Vector3.Up) >= 0f ? 1f : -1f;   // Bauchtürme drehen um die nach unten zeigende Achse
		b.Angle = Mathf.DegToRad(deg) * sign;
		b.Facing = facing;
		b.Anchor.Basis = new Basis(axis, b.Angle) * b.Rest;
	}

	/// <summary>Peilung (Grad, Kernmaßstab: Bug 0, Backbord +90) der Ruhelage des Turm-Nodes relativ zum Bug; Bauchtürme gespiegelt. Grundlage des Ausgleichwinkels.</summary>
	static float RestBearingDeg(Bound b)
	{
		var axis = b.Rest.Y.Normalized();
		float sign = axis.Dot(Vector3.Up) >= 0f ? 1f : -1f;
		var bow = Vector3.Forward - axis * Vector3.Forward.Dot(axis);
		var rest = -b.Rest.Z.Normalized(); rest -= axis * rest.Dot(axis);
		if (bow.LengthSquared() < 1e-6f || rest.LengthSquared() < 1e-6f) return 0f;
		bow = bow.Normalized(); rest = rest.Normalized();
		return Mathf.RadToDeg(Mathf.Atan2(axis.Dot(bow.Cross(rest)), bow.Dot(rest))) * sign;
	}

	/// <summary>Selbsttest: tatsächlich gezeigter Winkel (Grad, Vorzeichen wie <see cref="ShowAngles"/>, relativ zur Slot-Richtung) des Turms <paramref name="index"/>, gemessen am Knoten; null ohne drehenden Turm.</summary>
	public float? ShownDeltaDeg(int index)
	{
		if (!_byIndex.TryGetValue(index, out var b) || !b.Turret || !b.Aims) return null;
		var axis = b.Rest.Y.Normalized();
		var f0 = -b.Rest.Z.Normalized(); var f1 = -b.Anchor.Basis.Z.Normalized();
		float sign = axis.Dot(Vector3.Up) >= 0f ? 1f : -1f;
		return Mathf.RadToDeg(Mathf.Atan2(axis.Dot(f0.Cross(f1)), f0.Dot(f1))) * sign - b.Facing;
	}

	/// <summary>Alle Türme zum Ziel drehen.</summary>
	public void AimAll(Vector3 worldTarget, float delta, float rate = 6f)
	{
		foreach (var i in _byIndex.Keys) Aim(i, worldTarget, delta, rate);
	}

	/// <summary>Indizes aller Stellungen (Selbsttest).</summary>
	public IEnumerable<int> Indices => _byIndex.Keys;

	/// <summary>Stellungsdaten (Selbsttest).</summary>
	public HardpointDef? Def(int index) => _byIndex.TryGetValue(index, out var b) ? b.Def : null;

	/// <summary>Liest eine Stellungsliste aus JSON (<paramref name="indexField"/> = „slot“ bei Schiffen, „gun“ bei Stationen); fehlt sie, leer.</summary>
	public static List<HardpointDef> Parse(JsonElement owner, string indexField)
	{
		var list = new List<HardpointDef>();
		if (!owner.TryGetProperty("hardpoints", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
		foreach (var h in arr.EnumerateArray())
		{
			if (!h.TryGetProperty(indexField, out var idx) || idx.ValueKind != JsonValueKind.Number) continue;
			list.Add(new HardpointDef(idx.GetInt32(),
				h.TryGetProperty("kind", out var k) ? k.GetString() ?? "gun" : "gun",
				Vec(h, "pos", Vector3.Zero), Vec(h, "dir", new Vector3(0, 0, -1)),
				h.TryGetProperty("node", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null,
				h.TryGetProperty("empty", out var e) && e.ValueKind == JsonValueKind.True,
				SizeOf(h), h.TryGetProperty("module", out var mo) && mo.ValueKind == JsonValueKind.String ? mo.GetString() : null));
		}
		return list;
	}

	/// <summary>„size“ aus ships.json: Zahl = Turm-/Waffenmaßstab, [Breite, Tiefe] = Schachtfeld (X, 0, Z); fehlt es: (0,0,0) = Standard.</summary>
	static Vector3 SizeOf(JsonElement h)
	{
		if (!h.TryGetProperty("size", out var a)) return default;
		if (a.ValueKind == JsonValueKind.Number) { float n = a.GetSingle(); return new Vector3(n, n, n); }
		if (a.ValueKind == JsonValueKind.Array && a.GetArrayLength() >= 2) return new Vector3(a[0].GetSingle(), 0f, a[1].GetSingle());
		return default;
	}

	static Vector3 Vec(JsonElement h, string name, Vector3 fallback)
	{
		if (!h.TryGetProperty(name, out var a) || a.ValueKind != JsonValueKind.Array || a.GetArrayLength() < 3) return fallback;
		return new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
	}
}

/// <summary>Eine Instanz eines Schiffsmodells in der Szene (Spieler oder NPC-Marker).</summary>
public sealed class ShipVisual
{
	public Node3D Root = null!;            // skalierte Szenenwurzel (Bug −Z)
	public ShipModelInfo Info = null!;
	public HardpointSet Hardpoints = new();
	public readonly List<Node3D> Rotors = new();
	public readonly List<Node3D> Jaws = new();
	/// <summary>Phase 32: Harpunenspitzen (<c>Harpoon_&lt;n&gt;</c>, Ursprung an der Mündung, lokal −Z = Abschussrichtung) — leer = Trossen vom Bug.</summary>
	public readonly List<Node3D> Harpoons = new();
	/// <summary>Grafik (Anker): sichtbare Werfergehäuse an den Harpunenmündungen (bleiben sichtbar, wenn die Spitze fliegt).</summary>
	public readonly List<Node3D> Launchers = new();
	/// <summary>Runde 43: Spitze des Kontaktwerkzeugs im Modellraum (Root) — vorderster Punkt (kleinstes Z) aller Rotor-Meshes; (0,0,-1) ohne Werkzeug.</summary>
	public Vector3 TipLocal { get; internal set; } = new(0f, 0f, -1f);
	/// <summary>Runde 43: Abstand Schiffsmitte → Werkzeugspitze in Welteinheiten entlang der Bugachse (TipLocal mal Maßstab).</summary>
	public float TipOffset { get; internal set; }
	/// <summary>Runde 43: Bohrerachsen im Modellraum (Ursprung je Rotor, Radius = contactRadius aus ships.json bzw. Mesh-AABB) — für die Anker-Flankenprüfung.</summary>
	public readonly List<(Vector3 Axis, float Radius)> DrillAxes = new();
	/// <summary>Runde 45 (Gerätetest: zwischen Trosse und Schiff war Luft): Rumpfhülle im Modellraum (Vereinigung der Rumpf-Meshes, ohne Werkzeuge/Werfer).
	/// Der Seilstart der Ankertrossen wird in diese Box geklemmt — das Seil beginnt sichtbar in/am Rumpf, nie frei daneben.</summary>
	public Aabb HullLocal { get; internal set; } = new(new Vector3(-0.5f, -0.3f, -1f), new Vector3(1f, 0.6f, 2f));
	/// <summary>Runde 46 (Gerätetest: Lücke zwischen Ankertrosse und Schiff): Dreiecke der Rumpf-Meshes im Modellraum (Dreiecksliste, je drei Punkte).</summary>
	public Vector3[] HullTris { get; internal set; } = System.Array.Empty<Vector3>();
	readonly Dictionary<(int, Vector3), Vector3> _hullSnap = new();
	internal readonly List<(MeshInstance3D Mesh, int Surface, Material Source)> Engines = new();
	internal readonly List<(MeshInstance3D Mesh, int Surface, Material Source)> Accents = new();
	int _engineLevel = -1;
	Color _accent;
	bool _accentSet;
	float _accentEnergy = 0.35f;
	readonly List<Basis> _jawRest = new();
	float _jawTime = -1f;
	/// <summary>Dauer einer Backenbewegung (Spalten) in Sekunden und größter Öffnungswinkel.</summary>
	public const float JawSeconds = 0.5f, JawAngle = 0.55f;
	/// <summary>Selbsttest: aktueller Öffnungswinkel der Spaltbacken (0 = Ruhe).</summary>
	public float JawOpen { get; private set; }
	/// <summary>Aktueller Drehwinkel der Werkzeuge (Selbsttest: wächst bei Kontaktabbau).</summary>
	public float RotorAngle { get; private set; }

	/// <summary>„Geschütze je Modul“: Waffenoptiken der Stellungen nach dem Fit des Schiffs (siehe <see cref="HardpointSet.ApplyFit"/>); true = etwas wurde getauscht.</summary>
	public bool ApplyFit(IReadOnlyList<string?>? fit) => Hardpoints.ApplyFit(Root, fit);

	/// <summary>Schubleuchten nach Tempoanteil 0..1 (in fünf Stufen, damit die Überschreibungen geteilt bleiben).</summary>
	public void SetEngine(float share)
	{
		int level = Math.Clamp((int)MathF.Round(Math.Clamp(share, 0f, 1f) * (ShipModels.EngineLevels - 1)), 0, ShipModels.EngineLevels - 1);
		if (level == _engineLevel) return;
		_engineLevel = level;
		foreach (var (mi, i, src) in Engines) mi.SetSurfaceOverrideMaterial(i, ShipModels.EngineVariant(src, level));
	}

	/// <summary>Akzent in der Besitzerfarbe (<paramref name="energy"/> = Eigenleuchten; das Spielerschiff leuchtet kräftiger).</summary>
	public void SetAccent(Color c, float energy = 0.35f)
	{
		if (_accentSet && c == _accent && energy == _accentEnergy) return;
		_accent = c; _accentSet = true; _accentEnergy = energy;
		foreach (var (mi, i, src) in Accents) mi.SetSurfaceOverrideMaterial(i, ShipModels.AccentVariant(src, c, energy));
	}

	/// <summary>Modellrunde: Akzent und Schub neu setzen (nach dem Zurücknehmen einer Überschreibung, z. B. herrenlos → übernommen).</summary>
	public void ResetLook()
	{
		if (_accentSet) { _accentSet = false; SetAccent(_accent, _accentEnergy); }
		int lv = _engineLevel; _engineLevel = -1; if (lv >= 0) SetEngine(lv / (float)(ShipModels.EngineLevels - 1));
	}

	/// <summary>Runde 12: Spaltbacken (<c>Jaw_*</c>) einmal auf- und zuklappen (beim Spalten).</summary>
	public void SnapJaws()
	{
		if (Jaws.Count == 0) return;
		if (_jawRest.Count != Jaws.Count) { _jawRest.Clear(); foreach (var j in Jaws) _jawRest.Add(j.Transform.Basis); }
		_jawTime = 0f;
	}

	/// <summary>Backenbewegung weiterführen (je Bild); Paare klappen gegenläufig um ihre lokale Z-Achse.</summary>
	public void AnimateJaws(float delta)
	{
		if (_jawTime < 0f || Jaws.Count == 0 || _jawRest.Count != Jaws.Count) return;
		_jawTime += delta;
		float t = Mathf.Clamp(_jawTime / JawSeconds, 0f, 1f);
		JawOpen = Mathf.Sin(t * Mathf.Pi) * JawAngle;
		for (int i = 0; i < Jaws.Count; i++)
		{
			float sign = Jaws[i].Name.ToString().EndsWith("_L") ? -1f : 1f;
			Jaws[i].Basis = _jawRest[i] * new Basis(Vector3.Back, sign * JawOpen);
		}
		if (t >= 1f) { _jawTime = -1f; JawOpen = 0f; }
	}

	// ───────── Baustellen-Paket: Manipulator des Poliers (Arm_1 Oberarm, Arm_2 Unterarm, Arm_3 Greifer) ─────────
	/// <summary>Gelenkknoten des Manipulators in Reihenfolge Schulter → Greifer (leer = Modell ohne Arm) und ihre Ruhelagen (gefaltet).</summary>
	public readonly List<Node3D> Arms = new();
	internal readonly List<Transform3D> ArmRest = new();
	/// <summary>Ausklapp-Fortschritt 0 (gefaltet) … 1 (ausgeklappt) — Selbsttest.</summary>
	public float ArmOpen { get; private set; }
	/// <summary>Nickwinkel der Gelenke im ausgeklappten Zustand (Grad: Schulter, Ellbogen, Handgelenk); positiv hebt die Bugrichtung.</summary>
	public static readonly float[] ArmOpenDeg = { 26f, 132f, -38f };
	/// <summary>Sekunden von gefaltet bis ausgeklappt.</summary>
	public const float ArmSeconds = 1.8f;
	/// <summary>Takt des Arbeitszyklus in Sekunden: Schulter/Ellbogen/Greifer schwingen zur Baustelle und zurück (greifen und setzen); der Materialstrom setzt im selben Takt ab.</summary>
	public const float ArmWorkPeriod = 1.2f;
	float _armTime;
	float _armPhase = -1f;
	/// <summary>Der Arbeitszyklus hat in diesem Bild von vorn begonnen (Arm voll ausgeklappt) — der Greifer setzt Material ab (SectorView.AnimateBuilder).</summary>
	public bool ArmPlaceNow { get; private set; }
	/// <summary>Letzte Gelenkwinkel (Grad) — Selbsttest.</summary>
	public readonly float[] ArmAngles = new float[3];

	/// <summary>
	/// Manipulator je Bild: <paramref name="working"/> klappt ihn aus (Vorwärtskinematik: jedes Gelenk dreht um seinen Ursprung in der Modell-Nickachse +X, die
	/// Ruhelagen sind gefaltet), sonst ein. Beim Arbeiten schwingt er dauerhaft im <see cref="ArmWorkPeriod"/>-Takt zur Baustelle und zurück
	/// (Handytest „Polier-Arm bewegt sich nicht beim Bauen“: nach dem Ausklappen stand das Rohr praktisch still — ±4° Zittern sind auf dem Handy unsichtbar)
	/// plus leichtem Zittern von Ellbogen und Greifer. Rein Darstellung.
	/// </summary>
	public void AnimateArm(float delta, bool working)
	{
		if (Arms.Count == 0 || ArmRest.Count != Arms.Count) return;
		float target = working ? 1f : 0f;
		ArmOpen = Mathf.MoveToward(ArmOpen, target, delta / ArmSeconds);
		_armTime += delta;
		if (ArmOpen <= 0f && ArmAngles[0] == 0f && ArmAngles[1] == 0f && ArmAngles[2] == 0f) return;   // gefaltet und schon in Ruhelage
		float e = ArmOpen * ArmOpen * (3f - 2f * ArmOpen);   // sanft anfahren und abbremsen
		float[] deg = new float[3];
		for (int i = 0; i < 3 && i < Arms.Count; i++) deg[i] = ArmOpenDeg[i] * e;
		ArmPlaceNow = false;
		if (Arms.Count >= 3)
		{
			if (ArmOpen >= 0.999f)
			{
				// Arbeitszyklus: greifen (Ellbogen vor) und setzen (Greifer zur Baustelle) im Takt von ArmWorkPeriod
				float cyc = _armTime * Mathf.Tau / ArmWorkPeriod;
				deg[0] += 5f * Mathf.Sin(cyc);
				deg[1] += 14f * Mathf.Sin(cyc + 0.9f);
				deg[2] += 9f * Mathf.Sin(cyc + 2.1f);
				deg[1] += 1.5f * Mathf.Sin(_armTime * 2.3f);
				deg[2] += 2f * Mathf.Sin(_armTime * 5.1f) + Mathf.Sin(_armTime * 11f);
				float phase = _armTime % ArmWorkPeriod;
				ArmPlaceNow = _armPhase >= 0f && phase < _armPhase;
				_armPhase = phase;
			}
			else _armPhase = -1f;
		}
		var chain = Transform3D.Identity;
		for (int i = 0; i < Arms.Count; i++)
		{
			float a = i < 3 ? deg[i] : 0f;
			if (i < 3) ArmAngles[i] = a;
			var pivot = ArmRest[i].Origin;
			var rot = new Transform3D(new Basis(Vector3.Right, Mathf.DegToRad(a)), Vector3.Zero);
			chain = chain * new Transform3D(Basis.Identity, pivot) * rot * new Transform3D(Basis.Identity, -pivot);
			Arms[i].Transform = chain * ArmRest[i];
		}
		_armChain = chain;
	}

	Transform3D _armChain = Transform3D.Identity;

	/// <summary>Greiferspitze im Raum der Modellwurzel (nach der letzten <see cref="AnimateArm"/>); null ohne Arm.</summary>
	public Vector3? ArmTipLocal => Arms.Count > 0 && Info.ArmTip is { } t ? _armChain * t : null;
	/// <summary>Greiferspitze in Weltkoordinaten (Wurzel im Baum); null ohne Arm.</summary>
	public Vector3? ArmTipWorld => ArmTipLocal is { } l && Root.IsInsideTree() ? Root.ToGlobal(l) : null;

	// Schweißlicht und Strahl der Montage (Darstellung): hängen am Elternknoten der Wurzel (unskaliert)
	OmniLight3D? _weldLight;
	MeshInstance3D? _weldBeam;
	/// <summary>Montage-Effekte: Schweißlicht an der Greiferspitze und ein dünner Strahl zum <paramref name="site"/>-Punkt; aus = verbergen.</summary>
	public void WeldFx(bool on, Vector3? site, float time)
	{
		var parent = Root.GetParentOrNull<Node3D>();
		if (parent is null || ArmTipWorld is not { } tip) { if (_weldLight is not null) { _weldLight.Visible = false; if (_weldBeam is not null) _weldBeam.Visible = false; } return; }
		if (on && _weldLight is null)
		{
			_weldLight = new OmniLight3D { LightColor = new Color(0.75f, 0.88f, 1f), OmniRange = 7f, ShadowEnabled = false, TopLevel = true };
			parent.AddChild(_weldLight);
			var mat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.8f, 0.92f, 1f, 0.9f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add };
			_weldBeam = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 1f, RadialSegments = 6 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
			parent.AddChild(_weldBeam);
		}
		if (_weldLight is null) return;
		bool show = on && ArmOpen >= 0.98f;
		_weldLight.Visible = show;
		if (_weldBeam is not null) _weldBeam.Visible = show && site is not null;
		if (!show) return;
		_weldLight.GlobalPosition = tip;
		_weldLight.LightEnergy = 1.2f + 1.6f * Mathf.Abs(Mathf.Sin(time * 31f)) * (0.5f + 0.5f * Mathf.Sin(time * 7.3f));
		if (_weldBeam is not null && site is { } sp)
		{
			var d = sp - tip;
			float len = d.Length();
			if (len > 0.05f)
			{
				var basis = Basis.LookingAt(d / len, Vector3.Up) * new Basis(Vector3.Right, Mathf.Pi / 2f);   // Zylinder liegt in Y; auf die Blickrichtung drehen
				_weldBeam.GlobalTransform = new Transform3D(basis.Scaled(new Vector3(1f, len, 1f)), tip + d * 0.5f);
			}
		}
	}

	/// <summary>Montage-Effekte wegräumen (Modellwechsel).</summary>
	public void ClearFx() { _weldLight?.QueueFree(); _weldBeam?.QueueFree(); _weldLight = null; _weldBeam = null; }

	/// <summary>Werkzeuge drehen (<paramref name="spin"/> 0..1 wie <c>ContactMining.Spin</c>; Drehachse lokal Z).</summary>
	public void Spin(float spin, float delta)
	{
		if (Rotors.Count == 0 || spin <= 0f) return;
		float step = spin * ShipModels.RotorSpeed * delta;
		RotorAngle += step;
		foreach (var r in Rotors) r.RotateObjectLocal(Vector3.Back, step);
	}

	/// <summary>Lokale Position eines Knotens im Raum der Modellwurzel (Root), ohne Weltbaum.</summary>
	public Vector3 LocalOf(Node3D n)
	{
		var t = n.Transform;
		for (var p = n.GetParent(); p is Node3D p3 && p != Root; p = p.GetParent()) t = p3.Transform * t;
		return t.Origin;
	}

	/// <summary>Runde 43: Punkt <paramref name="local"/> (Modellraum) liegt er im Bohrerbereich (lateral näher als Radius + 0,10 an einer Werkzeugachse)?</summary>
	public bool InsideDrill(Vector3 local, out float margin)
	{
		margin = 0f;
		foreach (var (axis, r) in DrillAxes)
		{
			float dx = local.X - axis.X, dy = local.Y - axis.Y;
			float d = MathF.Sqrt(dx * dx + dy * dy);
			if (d < r + 0.10f) { margin = r + 0.10f - d; return true; }
		}
		return false;
	}

	/// <summary>
	/// Runde 43: Ankerpunkt im Modellraum, der außerhalb des Bohrerbereichs liegt: liegt der Harpunenpunkt innen (z. B. mittlerer Werfer
	/// direkt hinter dem Werkzeug), wird er radial auf die Flanke geschoben (Radius + 0,16), sonst bleibt er an der Harpunenmündung.
	/// </summary>
	public Vector3 OutsideDrill(Vector3 local, int index)
	{
		if (DrillAxes.Count == 0) return local;
		// nächste Bohrerachse
		(Vector3 Axis, float Radius) best = (Vector3.Zero, 0f);
		float bestD = float.MaxValue;
		foreach (var a in DrillAxes)
		{
			float dx = local.X - a.Axis.X, dy = local.Y - a.Axis.Y;
			float d = MathF.Sqrt(dx * dx + dy * dy);
			if (d < bestD) { bestD = d; best = a; }
		}
		float want = best.Radius + 0.16f;
		if (bestD >= best.Radius + 0.10f) return local;   // liegt schon außen an der Flanke
		float ux = local.X - best.Axis.X, uy = local.Y - best.Axis.Y;
		float ul = MathF.Sqrt(ux * ux + uy * uy);
		if (ul < 1e-4f) { ux = index % 2 == 0 ? 1f : -1f; uy = 0f; ul = 1f; }
		return new Vector3(best.Axis.X + ux / ul * want, best.Axis.Y + uy / ul * want, local.Z);
	}

	/// <summary>
	/// Runde 44h (Handy-Test r44: Seile liefen von der Rumpfmitte parallel nach vorn, fast eine halbe Schiffslänge): Abstand des Seilstarts hinter der
	/// Werkzeugspitze im Modellraum (Halblänge 1). Der Start liegt so im vorderen Drittel an der Flanke, das Seil ist kurz.
	/// </summary>
	public const float AnchorStartBack = 0.24f;

	/// <summary>
	/// Runde 44h: Seilstart im Modellraum für Harpune <paramref name="index"/> — seitliche Lage (X/Y) des Harpunenwerfers, längs aber nahe am Bug
	/// (höchstens <see cref="AnchorStartBack"/> hinter der Werkzeugspitze), außerhalb des Bohrerbereichs (<see cref="OutsideDrill"/>).
	/// </summary>
	public Vector3 AnchorStart(Vector3 harpoonLocal, int index) => harpoonLocal;   // Runde 46 (Gerätetest: Seil hing frei neben dem Schiff): das Seil beginnt an der Mündung seines Werfers

	/// <summary>Runde 46: nächster Punkt der Rumpfoberfläche zu <paramref name="p"/> (Modellraum), 0,02 zur Rumpfmitte hin versenkt; ohne Dreiecke unverändert.</summary>
	public Vector3 SnapToHull(Vector3 p, int index)
	{
		if (HullTris.Length < 3) return p;
		if (_hullSnap.TryGetValue((index, p), out var cached)) return cached;
		var best = p; float bestD = float.MaxValue;
		for (int i = 0; i + 2 < HullTris.Length; i += 3)
		{
			var q = ClosestOnTriangle(p, HullTris[i], HullTris[i + 1], HullTris[i + 2]);
			float d = q.DistanceSquaredTo(p);
			if (d < bestD) { bestD = d; best = q; }
		}
		var inward = HullLocal.GetCenter() - best;
		if (inward.LengthSquared() > 1e-6f) best += inward.Normalized() * 0.02f;
		_hullSnap[(index, p)] = best;
		return best;
	}

	/// <summary>Nächster Punkt auf dem Dreieck abc (Ericson, Real-Time Collision Detection).</summary>
	static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
	{
		var ab = b - a; var ac = c - a; var ap = p - a;
		float d1 = ab.Dot(ap), d2 = ac.Dot(ap);
		if (d1 <= 0f && d2 <= 0f) return a;
		var bp = p - b; float d3 = ab.Dot(bp), d4 = ac.Dot(bp);
		if (d3 >= 0f && d4 <= d3) return b;
		float vc = d1 * d4 - d3 * d2;
		if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
		var cp = p - c; float d5 = ab.Dot(cp), d6 = ac.Dot(cp);
		if (d6 >= 0f && d5 <= d6) return c;
		float vb = d5 * d2 - d1 * d6;
		if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
		float va = d3 * d6 - d5 * d4;
		if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
		float den = 1f / (va + vb + vc);
		return a + ab * (vb * den) + ac * (vc * den);
	}

	/// <summary>Runde 45: liegt dieser Modellraum-Punkt innerhalb des Bohrerbereichs (nächste Bohrerachse, Rand + 0,1)? Siehe <see cref="OutsideDrill"/>.</summary>
	public bool WithinDrill(Vector3 local)
	{
		if (DrillAxes.Count == 0) return false;
		float bestD = float.MaxValue;
		float bestR = 0f;
		foreach (var (axis, r) in DrillAxes)
		{
			float d = MathF.Sqrt((local.X - axis.X) * (local.X - axis.X) + (local.Y - axis.Y) * (local.Y - axis.Y));
			if (d < bestD) { bestD = d; bestR = r; }
		}
		return bestD < bestR + 0.10f;
	}

	/// <summary>
	/// Runde 43b („Bohrer beim Bohren etwas in den Asteroiden“): reine Darstellung — während verankert abgebaut wird, rückt das Modell (Root) entlang der
	/// Bugachse um <see cref="BiteNow"/> nach vorn, die Spitze steckt so im Fels. Tiefe = max(<see cref="BiteMin"/> × Größenmaßstab, <see cref="BiteShare"/> ×
	/// Bohrradius), weich ein (<see cref="BiteInSeconds"/>) und aus (<see cref="BiteOutSeconds"/>), langsames Vor-/Zurückpulsieren (±<see cref="BitePulse"/>).
	/// Schiffs- und Core-Position bleiben unverändert (kein Kollisions- oder Hash-Einfluss).
	/// </summary>
	public const float BiteShare = 0.32f, BiteMin = 0.3f, BitePulse = 0.12f, BiteInSeconds = 0.8f, BiteOutSeconds = 0.5f, BitePulseSeconds = 1.6f;
	/// <summary>Runde 43b: größter Bohrerradius in Welteinheiten (Rotor ohne messbares Mesh: <c>contactRadius</c> aus ships.json).</summary>
	public float DrillRadiusWorld => (DrillAxes.Count > 0 ? DrillAxes.Max(a => a.Radius) : Info.ContactRadius) * Root.Scale.X;
	/// <summary>Runde 43b: hat das Modell ein Werkzeug, das eindringen kann?</summary>
	public bool HasDrill => DrillAxes.Count > 0 || Rotors.Count > 0;
	/// <summary>Runde 43b: volle Eindringtiefe ohne Pulsieren (0 ohne Werkzeug).</summary>
	public float BiteDepth => !HasDrill ? 0f : MathF.Max(BiteMin * Info.Scale, BiteShare * DrillRadiusWorld);
	/// <summary>Runde 43b: Einfahrfortschritt 0..1 (linear; angezeigt geglättet).</summary>
	public float BiteShown { get; private set; }
	/// <summary>Runde 43b: aktuelle Eindringtiefe in Welteinheiten (Verschiebung des Modells nach vorn).</summary>
	public float BiteNow { get; private set; }
	float _bitePhase;

	/// <summary>Runde 43b: Eindringen je Bild weiterführen (<paramref name="drilling"/> = Anker halten und Abbau läuft).</summary>
	public void AnimateBite(bool drilling, float delta)
	{
		if (!HasDrill) { BiteShown = 0f; BiteNow = 0f; return; }
		BiteShown = Mathf.MoveToward(BiteShown, drilling ? 1f : 0f, delta / (drilling ? BiteInSeconds : BiteOutSeconds));
		_bitePhase = BiteShown > 0f ? _bitePhase + delta : 0f;
		float s = BiteShown * BiteShown * (3f - 2f * BiteShown);
		float pulse = 1f + BitePulse * MathF.Sin(_bitePhase * MathF.Tau / BitePulseSeconds);
		BiteNow = BiteDepth * s * pulse;
		Root.Position = new Vector3(0f, 0f, -BiteNow);
	}

	/// <summary>Runde 43b: sofort ganz heraus (Sektorwechsel, neue Sitzung).</summary>
	public void ResetBite() { BiteShown = 0f; BiteNow = 0f; _bitePhase = 0f; Root.Position = Vector3.Zero; }

	/// <summary>Runde 43: Werkzeugspitze in Weltkoordinaten (Selbsttest: Abstand Spitze↔Felsoberfläche).</summary>
	public Vector3 TipWorld() => Root.GlobalTransform * TipLocal;

	/// <summary>Runde 43: Bohrerachsen in Weltkoordinaten (Selbsttest: Seilstart außerhalb des Bohrerbereichs).</summary>
	public IEnumerable<(Vector3 Axis, float Radius)> DrillAxesWorld()
	{
		float s = Root.Scale.X;   // Root hängt direkt am Marker (Maßstab 1) — Weltmaßstab = lokaler Maßstab
		foreach (var (axis, r) in DrillAxes) yield return (Root.GlobalTransform * axis, r * s);
	}
}

/// <summary>
/// Runde 11: Schiffsmodelle aus <c>res://assets/ships/&lt;modelKey&gt;.glb</c> (Blender-Export, <c>tools/blender/README.md</c>): Bug −Z, Halblänge 1, Rumpf-Node
/// <c>Hull</c>, Werkzeuge <c>Rotor_*</c>/<c>Jaw_*</c>, Türme <c>Turret_&lt;slot&gt;</c>. Maßstab = <see cref="BaseHalfLength"/> × Größenfaktor aus <c>ships.json</c>
/// (S 1,0 · M 1,5 · L 2,4 · XL 3,6). Material <c>Accent</c> = Besitzerfarbe, <c>Engine</c> = Schub. Szenen und Überschreibungsmaterialien sind geteilt (je
/// Modell bzw. je (Material, Farbe/Stufe)), nie je Schiff. Fehlt ein Modell, liefert <see cref="Create"/> null — die Ansicht nimmt den alten Grundkörper.
/// </summary>
public static class ShipModels
{
	public const string Dir = "res://assets/ships/";
	/// <summary>Fahrgastsystem: Modelle mit beleuchteten Fensterreihen (<c>hull_lights.png</c> auf den Rumpfmaterialien, wie bewohnte Stationen).</summary>
	public static readonly System.Collections.Generic.HashSet<string> LitModels = new() { "pelikan" };
	public const string InfoPath = "res://assets/ships/ships.json";
	public const string StationInfoPath = "res://assets/stations/stations.json";
	/// <summary>Halblänge eines S-Schiffs im Spiel (Länge 4,8 ≈ der bisherige Grundkörper; Kollisionskreis bleibt 2,5).</summary>
	public const float BaseHalfLength = 2.4f;
	/// <summary>Stufen der Schubleuchte (geteilte Überschreibungen).</summary>
	public const int EngineLevels = 5;
	/// <summary>Werkzeugdrehung bei vollem Kontaktabbau in rad/s.</summary>
	public const float RotorSpeed = 8f;   // Runde 18: ≈ 1,3 U/s (vorher 14 — bei 30 Bildern/s zu schnell für das Auge)
	/// <summary>Ab diesem Abstand zur Kamera zeigt ein NPC nur den einfachen Grundkörper (Handy-Leistung).</summary>
	public const float LodDistance = 220f;

	static readonly Dictionary<string, PackedScene?> _scenes = new();
	static readonly Dictionary<(ulong, string), Material> _overrides = new();
	static Dictionary<string, ShipModelInfo>? _info;
	static Dictionary<string, List<HardpointDef>>? _stationGuns;
	static Dictionary<string, float> _sizeScale = new() { ["S"] = 1f, ["M"] = 1.5f, ["L"] = 2.4f, ["XL"] = 3.6f };

	/// <summary>Zahl der geteilten Überschreibungsmaterialien (Selbsttest: wächst nicht je Schiff).</summary>
	public static int OverrideCount => _overrides.Count;

	static Dictionary<string, ShipModelInfo> Info()
	{
		if (_info is not null) return _info;
		_info = new();
		try
		{
			if (!FileAccess.FileExists(InfoPath)) return _info;
			using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(InfoPath));
			var root = doc.RootElement;
			if (root.TryGetProperty("sizeScale", out var ss) && ss.ValueKind == JsonValueKind.Object)
				foreach (var p in ss.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.Number) _sizeScale[p.Name] = p.Value.GetSingle();
			if (!root.TryGetProperty("models", out var models)) return _info;
			foreach (var m in models.EnumerateObject())
			{
				var v = m.Value;
				string size = v.TryGetProperty("size", out var sz) ? sz.GetString() ?? "S" : "S";
				float scale = v.TryGetProperty("scale", out var sc) && sc.ValueKind == JsonValueKind.Number ? sc.GetSingle() : _sizeScale.GetValueOrDefault(size, 1f);
				string mining = v.TryGetProperty("mining", out var mi) ? mi.GetString() ?? "" : "";
				float contactRadius = v.TryGetProperty("contactRadius", out var cr) && cr.ValueKind == JsonValueKind.Number ? cr.GetSingle() : 0f;
				var armNames = Names(v, "arms");
				Vector3? armTip = null;
				if (v.TryGetProperty("arms", out var armsEl) && armsEl.ValueKind == JsonValueKind.Array)
					foreach (var ae in armsEl.EnumerateArray())
						if (ae.TryGetProperty("tip", out var tp) && tp.ValueKind == JsonValueKind.Array && tp.GetArrayLength() >= 3) armTip = new Vector3(tp[0].GetSingle(), tp[1].GetSingle(), tp[2].GetSingle());
				_info[m.Name] = new ShipModelInfo(m.Name, size, scale, HardpointSet.Parse(v, "slot"), Names(v, "rotors"), Names(v, "jaws"), mining, contactRadius, armNames.Count > 0 ? armNames : null, armTip);
			}
		}
		catch (Exception ex) { GD.PushWarning($"ships.json nicht lesbar: {ex.Message}"); }
		return _info;
	}

	static List<string> Names(JsonElement v, string field)
	{
		var list = new List<string>();
		if (v.TryGetProperty(field, out var a) && a.ValueKind == JsonValueKind.Array)
			foreach (var e in a.EnumerateArray()) if (e.TryGetProperty("node", out var n) && n.GetString() is { } s) list.Add(s);
		return list;
	}

	/// <summary>Runde 13 (Handy-Test „Strahlen aus der Schiffsmitte?“): wie viele Schiffs- und Stationsmodelle Stellungen aus den Modelldaten haben (Selbsttest-Ausgabe).</summary>
	public static (int Ships, int Stations) HardpointCounts()
	{
		StationGuns("");
		return (Info().Values.Count(i => i.Hardpoints.Count > 0), _stationGuns!.Values.Count(l => l.Count > 0));
	}

	/// <summary>Geschützstellungen eines Stationstyps aus <c>stations.json</c> (leer ohne Eintrag).</summary>
	public static List<HardpointDef> StationGuns(string typeKey)
	{
		if (_stationGuns is null)
		{
			_stationGuns = new();
			try
			{
				if (FileAccess.FileExists(StationInfoPath))
				{
					using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(StationInfoPath));
					if (doc.RootElement.TryGetProperty("models", out var models))
						foreach (var m in models.EnumerateObject()) _stationGuns[m.Name] = HardpointSet.Parse(m.Value, "gun");
				}
			}
			catch (Exception ex) { GD.PushWarning($"stations.json nicht lesbar: {ex.Message}"); }
		}
		return _stationGuns.TryGetValue(typeKey, out var l) ? l : new List<HardpointDef>();
	}

	static PackedScene? Scene(string key)
	{
		if (_scenes.TryGetValue(key, out var s)) return s;
		string path = Dir + key + ".glb";
		s = key.Length > 0 && ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
		_scenes[key] = s;
		return s;
	}

	/// <summary>Gibt es ein Modell für diesen Schlüssel?</summary>
	public static bool Has(string modelKey) => Scene(modelKey) is not null;

	static string _ruleKey = "";
	/// <summary>
	/// Maßstab (Handy-Test A15): Größenfaktoren der Klassen aus der Kernregel <see cref="SpaceSim.Core.Model.EconomyRules.ShipSizeScales"/> — dieselbe Regel
	/// wie die Werkzeugreichweite im Kern (<see cref="SpaceSim.Core.Model.ShipSizes"/>). Leere Regel = Faktoren aus ships.json (bisher).
	/// </summary>
	public static void ApplyRules(SpaceSim.Core.Model.EconomyRules rules)
	{
		HardpointSet.FixedMounts = rules.FixedMounts && rules.TurretTracking;   // feste Stellungen: starres Rohr, kein Dreh-Node (gilt für danach gebaute Modelle)
		string key = string.Join(",", rules.ShipSizeScales);
		if (key == _ruleKey && _info is not null) return;
		_ruleKey = key;
		_info = null; Info();
		if (rules.ShipSizeScales.Count > 0)
			foreach (var k in _info!.Keys.ToList())
			{
				var i = _info[k];
				var size = i.Size switch { "M" => SpaceSim.Core.Model.SlotSize.M, "L" => SpaceSim.Core.Model.SlotSize.L, "XL" => SpaceSim.Core.Model.SlotSize.XL, _ => SpaceSim.Core.Model.SlotSize.S };
				_info[k] = i with { Scale = SpaceSim.Core.Model.ShipSizes.Scale(rules, size) };
			}
		_tipCache.Clear();
	}

	/// <summary>Maßstab (Halblänge im Spiel) eines Modells.</summary>
	public static float ScaleOf(string modelKey) => BaseHalfLength * (Info().TryGetValue(modelKey, out var i) ? i.Scale : 1f);

	static readonly Dictionary<string, float> _tipCache = new();
	/// <summary>
	/// Runde 43: Abstand Schiffsmitte → Bohrerspitze in Welteinheiten entlang der Bugachse (aus dem Modell gemessen, je Modell gecacht).
	/// Ohne Modell (Grundkörper) die Halblänge des Grundkörpers (≈ Kollisionskreis).
	/// </summary>
	public static float TipOffsetOf(string modelKey)
	{
		if (_tipCache.TryGetValue(modelKey, out var t)) return t;
		if (modelKey.Length == 0 || !Has(modelKey)) return 2.5f;
		var v = Create(modelKey, new Color(0.6f, 0.6f, 0.65f));
		if (v is null) return 2.5f;
		t = v.TipOffset;
		v.Root.QueueFree();
		_tipCache[modelKey] = t;
		return t;
	}

	/// <summary>Runde 43: Modelle mit Kontaktwerkzeug (Abbauart „contact“ in ships.json).</summary>
	public static IEnumerable<ShipModelInfo> ContactModels() => Info().Values.Where(i => i.Mining == "contact");

	/// <summary>Daten aus ships.json (null ohne Eintrag).</summary>
	public static ShipModelInfo? InfoOf(string modelKey) => Info().TryGetValue(modelKey, out var i) ? i : null;

	/// <summary>Modellrunde: Modell für Schiffe ohne eigenes Modell (Altdaten, Modellschlüssel leer) — nie mehr ein Grundkörper.</summary>
	public const string FallbackKey = "unit_trader_60";
	public const string LodDir = "res://assets/ships_lod/";
	static readonly Dictionary<string, PackedScene?> _lods = new();

	/// <summary>Schlüssel, dessen Modell gezeigt wird: der eigene, sonst <see cref="FallbackKey"/>.</summary>
	public static string ShownKey(string modelKey) => Has(modelKey) ? modelKey : FallbackKey;

	/// <summary>
	/// Modellrunde: Fern-LOD eines Schiffs (<c>assets/ships_lod/&lt;key&gt;.glb</c>, aus dem Modell dezimiert, ~360 Dreiecke, 3–4 Materialien) mit Akzentfarbe — ersetzt
	/// den früheren Prismen-Grundkörper jenseits von <see cref="LodDistance"/>; ohne LOD-Datei das Vollmodell. Null nur, wenn es gar kein Modell gibt.
	/// </summary>
	public static Node3D? CreateLod(string modelKey, Color accent)
	{
		string key = ShownKey(modelKey);
		if (!_lods.TryGetValue(key, out var scene))
		{
			string path = LodDir + key + ".glb";
			scene = ResourceLoader.Exists(path) ? ResourceLoader.Load<PackedScene>(path) : null;
			_lods[key] = scene;
		}
		if (scene is null) return Create(key, accent)?.Root;
		var node = scene.Instantiate<Node3D>();
		node.Name = "ShipLod";
		node.Scale = Vector3.One * ScaleOf(key);
		SurfaceDetail.Apply(node, ScaleOf(key), SurfaceDetail.ShipTile, false);   // gleiche Helligkeit wie das Vollmodell
		SetLodAccent(node, accent);
		return node;
	}

	/// <summary>Akzentfarbe eines LOD-Knotens setzen (geteilte Überschreibungen); Triebwerke leicht glimmend.</summary>
	public static void SetLodAccent(Node3D node, Color accent)
	{
		void Walk(Node n)
		{
			foreach (var c in n.GetChildren())
			{
				if (c is MeshInstance3D mi && mi.Mesh is { } mesh)
				{
					mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
					for (int i = 0; i < mesh.GetSurfaceCount(); i++)
					{
						if (mesh.SurfaceGetMaterial(i) is not { } src) continue;
						if (src.ResourceName == StationModels.AccentMaterial) mi.SetSurfaceOverrideMaterial(i, AccentVariant(src, accent));
						else if (src.ResourceName == "Engine") mi.SetSurfaceOverrideMaterial(i, EngineVariant(src, 1));
					}
				}
				Walk(c);
			}
		}
		Walk(node);
	}

	/// <summary>Instanz des Modells mit Akzentfarbe; null ohne Modell.</summary>
	public static ShipVisual? Create(string modelKey, Color accent)
	{
		if (Scene(modelKey) is not { } scene) return null;
		var info = InfoOf(modelKey) ?? new ShipModelInfo(modelKey, "S", 1f, new(), new(), new());
		var node = scene.Instantiate<Node3D>();
		node.Name = "ShipModel";
		node.Scale = Vector3.One * ScaleOf(modelKey);
		SurfaceDetail.Apply(node, ScaleOf(modelKey), SurfaceDetail.ShipTile, LitModels.Contains(modelKey));   // gemeinsame Oberflächen-Texturen (einmal je Modell); Fahrgastsystem: das Linienschiff trägt zusätzlich die beleuchteten Fensterreihen (hull_lights)
		var v = new ShipVisual { Root = node, Info = info };
		void Walk(Node n)
		{
			foreach (var c in n.GetChildren())
			{
				if (c is Node3D c3)
				{
					string name = c3.Name;
					if (name.StartsWith("Rotor_")) v.Rotors.Add(c3);
					else if (name.StartsWith("Jaw_")) v.Jaws.Add(c3);
					else if (name.StartsWith("Harpoon_")) v.Harpoons.Add(c3);
					else if (name.StartsWith("Arm_")) v.Arms.Add(c3);
				}
				if (c is MeshInstance3D mi && mi.Mesh is { } mesh)
				{
					mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;   // Handy: keine Schatten
					for (int i = 0; i < mesh.GetSurfaceCount(); i++)
					{
						if (mesh.SurfaceGetMaterial(i) is not { } src) continue;
						if (src.ResourceName == "Engine") v.Engines.Add((mi, i, src));
						else if (src.ResourceName == StationModels.AccentMaterial) v.Accents.Add((mi, i, src));
					}
				}
				Walk(c);
			}
		}
		Walk(node);
		v.Arms.Sort((a, b) => string.CompareOrdinal(a.Name.ToString(), b.Name.ToString()));   // Arm_1 (Schulter) … Arm_n (Greifer)
		foreach (var a in v.Arms) v.ArmRest.Add(a.Transform);
		// Handytest 2026-12-10: die leuchtenden Marker drehten als „Lampen“ mit dem Rad mit — die Modelle tragen ihre Warnstreifen selbst, keine Zusatzlampen mehr
		// foreach (var r in v.Rotors) AddRotorMarker(r);   // Runde 18
		ComputeToolTip(v, info);   // Runde 43: Bohrerspitze und Bohrerachsen messen
		ComputeHull(v);            // Runde 45: Rumpfhülle für die Ankertrossen (Seilstart am Rumpf)
		AddHarpoonLaunchers(v);    // Grafik (Anker): sichtbare Werfergehäuse an den Harpunenmündungen
		v.Hardpoints = HardpointSet.Bind(node, info.Hardpoints);
		v.ApplyFit(null);   // Standard-Fit des Modells (ships.json); Spiel und NPC-Ansicht setzen danach den echten Fit
		v.SetAccent(accent);
		v.SetEngine(0.2f);
		return v;
	}

	static ArrayMesh? _launcherMesh;
	static StandardMaterial3D? _launcherMat;

	/// <summary>
	/// Grafik (docs/GRAFIK.md, „Ankerpunkte der Miningschiffe“): ein Werfergehäuse je <c>Harpoon_*</c>-Knoten — Kasten mit Lauf, der Lauf endet an der
	/// Mündung (Knotenursprung), das Gehäuse liegt dahinter (lokal +Z). Bleibt sichtbar, auch wenn die Harpunenspitze fliegt; ein geteiltes Netz und Material.
	/// Maße im Modellraum (halbe Schiffslänge = 1).
	/// </summary>
	static void AddHarpoonLaunchers(ShipVisual v)
	{
		if (v.Harpoons.Count == 0) return;
		_launcherMat ??= new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.31f, 0.34f), Metallic = 0.7f, Roughness = 0.45f, VertexColorUseAsAlbedo = true };
		if (_launcherMesh is null)
		{
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			void Add(Mesh m, Transform3D t, Color c)
			{
				var tmp = new SurfaceTool();
				tmp.CreateFrom(m, 0);
				var arr = tmp.CommitToArrays();
				var vs = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
				var ns = arr[(int)Mesh.ArrayType.Normal].AsVector3Array();
				var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
				int start = _launcherVerts;
				for (int i = 0; i < vs.Length; i++) { st.SetColor(c); st.SetNormal((t.Basis * ns[i]).Normalized()); st.AddVertex(t * vs[i]); }
				foreach (var ix in idx) st.AddIndex(start + ix);
				_launcherVerts += vs.Length;
			}
			_launcherVerts = 0;
			var dark = new Color(1f, 1f, 1f); var ring = new Color(1.6f, 1.0f, 0.35f);
			// Gehäuse hinter der Mündung, Lauf nach vorn (−Z) bis zur Mündung, Ring an der Mündung
			Add(new BoxMesh { Size = new Vector3(0.075f, 0.06f, 0.14f) }, new Transform3D(Basis.Identity, new Vector3(0f, 0f, 0.13f)), dark);
			Add(new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.026f, Height = 0.08f, RadialSegments = 8, Rings = 1 }, new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0f, 0f, 0.04f)), dark);
			Add(new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.032f, Height = 0.014f, RadialSegments = 8, Rings = 1 }, new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f), new Vector3(0f, 0f, 0.006f)), ring);
			_launcherMesh = st.Commit();
		}
		int n = 0;
		foreach (var h in v.Harpoons)
		{
			if (h.GetParent() is not Node3D parent) continue;
			var t = h.Transform;
			var mi = new MeshInstance3D { Name = $"Launcher_{n++}", Mesh = _launcherMesh, MaterialOverride = _launcherMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			mi.Transform = new Transform3D(t.Basis.Orthonormalized(), t.Origin);
			parent.AddChild(mi);
			v.Launchers.Add(mi);
		}
	}
	static int _launcherVerts;

	/// <summary>Runde 43: misst die Werkzeugspitze (vorderster Punkt aller Rotor-Meshes im Root-Raum) und die Bohrerachsen einer Modellinstanz.</summary>
	/// <summary>Runde 45: Rumpfhülle im Modellraum — Vereinigung der Mesh-AABBs unterhalb von <c>Hull</c>, ohne Werkzeuge/Werfer/Türme und ohne Drehmarken.</summary>
	static void ComputeHull(ShipVisual v)
	{
		Aabb box = new(new Vector3(-0.5f, -0.3f, -1f), new Vector3(1f, 0.6f, 2f));
		bool any = false;
		var tris = new List<Vector3>();
		void Walk(Node n, Transform3D t)
		{
			foreach (var c in n.GetChildren())
			{
				if (c is not Node3D c3) continue;
				string name = c3.Name;
				if (name.StartsWith("Rotor_") || name.StartsWith("Jaw_") || name.StartsWith("Harpoon_") || name.StartsWith("Turret_") || name.StartsWith("RotorMark")) continue;
				var ct = t * c3.Transform;
				if (c3 is MeshInstance3D { Mesh: { } mesh })
				{
					foreach (var f in mesh.GetFaces()) tris.Add(ct * f);   // Dreiecke im Modellraum: Seilstart auf der echten Rumpffläche (Runde 46)
					var aabb = mesh.GetAabb();
					for (int cx = 0; cx < 2; cx++) for (int cy = 0; cy < 2; cy++) for (int cz = 0; cz < 2; cz++)
					{
							var corner = new Vector3(cx == 0 ? aabb.Position.X : aabb.End.X, cy == 0 ? aabb.Position.Y : aabb.End.Y, cz == 0 ? aabb.Position.Z : aabb.End.Z);
						var w = ct * corner;
						box = any ? box.Expand(w) : new Aabb(w, Vector3.Zero);
						any = true;
					}
				}
				Walk(c3, ct);
			}
		}
		Walk(v.Root, Transform3D.Identity);
		if (any) v.HullLocal = box;
		v.HullTris = tris.ToArray();
	}

	static void ComputeToolTip(ShipVisual v, ShipModelInfo info)
	{
		float minZ = -1f;
		foreach (var r in v.Rotors)
		{
			var mesh = r as MeshInstance3D ?? r.GetChildren().OfType<MeshInstance3D>().FirstOrDefault();
			if (mesh?.Mesh is null) continue;
			var t = r.Transform;
			for (var p = r.GetParent(); p is Node3D p3 && p != v.Root; p = p.GetParent()) t = p3.Transform * t;
			var aabb = mesh.Mesh.GetAabb();
			float z = float.MaxValue;
			for (int cx = 0; cx < 2; cx++) for (int cy = 0; cy < 2; cy++) for (int cz = 0; cz < 2; cz++)
			{
				var corner = new Vector3(cx == 0 ? aabb.Position.X : aabb.End.X, cy == 0 ? aabb.Position.Y : aabb.End.Y, cz == 0 ? aabb.Position.Z : aabb.End.Z);
				z = Mathf.Min(z, (t * corner).Z);
			}
			minZ = Mathf.Min(minZ, z);
			float axR = info.ContactRadius > 0f ? info.ContactRadius : Mathf.Max(aabb.Size.X, aabb.Size.Y) * 0.5f;
			v.DrillAxes.Add((t.Origin, axR));
		}
		v.TipLocal = new Vector3(0f, 0f, minZ);
		v.TipOffset = -minZ * v.Root.Scale.X;
	}

	static StandardMaterial3D? _rotorMarkMat;
	/// <summary>
	/// Runde 18 (Handy-Test: Bohrerdrehung kaum erkennbar — die Werkzeugköpfe sind drehsymmetrisch): ein leuchtender Strich außerhalb der Drehachse auf jedem
	/// Werkzeug macht die Drehung sichtbar (Größe aus dem Mesh des Werkzeugs, ein geteiltes Material).
	/// </summary>
	static void AddRotorMarker(Node3D rotor)
	{
		var mesh = rotor as MeshInstance3D ?? rotor.GetChildren().OfType<MeshInstance3D>().FirstOrDefault();
		if (mesh?.Mesh is null) return;
		var box = mesh.Mesh.GetAabb();
		if (mesh != rotor) box = new Aabb(box.Position + mesh.Position, box.Size);
		float r = Mathf.Max(box.Size.X, box.Size.Y) * 0.5f;
		if (r <= 1e-4f) return;
		_rotorMarkMat ??= Gfx.Mat(new Color(0.55f, 1f, 1f), 3f, 0f);   // Runde 19: kühles Weißblau hebt sich vom gelben Werkzeug ab
		var c = box.GetCenter();
		// Runde 19 (Handy-Test d_crops: Marke unter Funken/Trümmern an der Spitze nicht zu sehen): zwei breite Leisten außen am hinteren Teil des Werkzeugs,
		// gegenüberliegend und über den Rand hinaus — sie laufen sichtbar um, auch wenn die Spitze im Abraum steckt
		float len = MathF.Max(box.Size.Z * 0.55f, r * 0.8f);
		float zBack = box.End.Z - len * 0.5f;
		for (int k = 0; k < 2; k++)
		{
			float sgn = k == 0 ? 1f : -1f;
			rotor.AddChild(new MeshInstance3D
			{
				Name = $"RotorMark{k}", Mesh = new BoxMesh { Size = new Vector3(r * 0.45f, r * 0.35f, len) }, MaterialOverride = _rotorMarkMat,
				Position = new Vector3(c.X, c.Y + sgn * r * 1.08f, zBack), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
	}

	internal static Material AccentVariant(Material src, Color accent, float energy = 0.35f)
	{
		var key = (src.GetInstanceId(), "a:" + accent.ToHtml(false) + ":" + energy.ToString("0.00"));
		if (_overrides.TryGetValue(key, out var m)) return m;
		m = (Material)src.Duplicate();
		if (m is BaseMaterial3D b)
		{
			var sat = accent.S > 0.2f ? Color.FromHsv(accent.H, Mathf.Max(accent.S, 0.75f), Mathf.Max(accent.V, 0.9f)) : accent;
			b.AlbedoColor = new Color(sat.R, sat.G, sat.B, b.AlbedoColor.A);
			b.EmissionEnabled = true;
			b.Emission = sat;
			b.EmissionEnergyMultiplier = energy;
		}
		_overrides[key] = m;
		return m;
	}

	/// <summary>Runde 12 (Prüfung: „Spieler-Akzent kaum sichtbar“): kräftiges Cyan und starkes Eigenleuchten für das eigene Schiff.</summary>
	public static readonly Color PlayerAccent = new(0f, 0.85f, 1f);
	public const float PlayerAccentEnergy = 1.4f;

	internal static Material EngineVariant(Material src, int level)
	{
		var key = (src.GetInstanceId(), "e:" + level);
		if (_overrides.TryGetValue(key, out var m)) return m;
		m = (Material)src.Duplicate();
		if (m is BaseMaterial3D b)
		{
			float k = level / (float)(EngineLevels - 1);
			b.EmissionEnabled = true;
			if (b.Emission.Luminance < 0.05f) b.Emission = new Color(1f, 0.55f, 0.2f);
			b.EmissionEnergyMultiplier = Mathf.Lerp(0.3f, 4f, k) * GfxVariant.P.EngineBoost;   // Grafik-Varianten: B/C glühen stärker
		}
		_overrides[key] = m;
		return m;
	}

	/// <summary>Akzentfarbe eines Besitzers: Fraktionsfarbe, Gesetzlose rot, sonst grau (wie die Stationen).</summary>
	public static Color AccentOf(SpaceSim.Core.Model.Universe u, SpaceSim.Core.Model.ActorId owner)
	{
		if (owner == u.PlayerActor) return PlayerAccent;
		if (u.Actors.TryGetValue(owner, out var a))
		{
			if (a.Membership is { } f) return Ui.MapOverlay.FactionColor(f);
			if (a.Kind == SpaceSim.Core.Model.ActorKind.Outlaw) return new Color(1f, 0.28f, 0.22f);
		}
		return new Color(0.62f, 0.64f, 0.68f);
	}
}
