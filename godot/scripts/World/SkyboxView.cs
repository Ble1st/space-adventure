using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using SpaceSim.Core.Model;

namespace SpaceAdventure.World;

/// <summary>
/// Himmelskugel (Skybox) des Spielersektors: ein equirektangulares Panorama als Hintergrund des <see cref="Godot.Environment"/>
/// (<see cref="PanoramaSkyMaterial"/>). Welcher Himmel zu welchem Sektor gehört, steht in der Welt-Datei (<c>sectors[].skybox</c>,
/// <c>skyboxYaw</c>); Datei, Planet ja/nein und der Bildpunkt, der in Blickrichtung liegen soll, stehen im Verzeichnis
/// <c>res://assets/skyboxes/skyboxes.json</c>. Reine Darstellung: liest Core-Daten, schreibt nichts.
/// <para>
/// Die Kamera blickt schräg <b>nach unten</b> auf die Spielebene (Neigung 15–85°), der sichtbare Himmel liegt also vor allem unterhalb des
/// Horizonts. Deshalb dreht die Komponente jedes Panorama so, dass der Fokus-Bildpunkt (Planetenmitte bzw. Galaxienband) in Höhe
/// <c>elevation</c> vor der Standardkamera (Blick nach -Z, gedreht um <c>skyboxYaw</c>) liegt. Planeten stehen <b>unter</b> der Ebene, aber so hoch, dass die
/// Standardansicht (Neigung 57,7°, Bildoberkante <see cref="DefaultTopEdgeDeg"/>) und die Rückansicht ihre beleuchtete Sichel am oberen Bildrand zeigen und das
/// Schiff außerhalb der Scheibe bleibt; in sehr flachen Ansichten steht der Planet hinter dem Schiff — die Planetentexturen sind dafür abgedunkelt. Das Umgebungslicht bleibt eine feste Farbe, Spiegelungen aus dem Himmel sind aus —
/// die Textur färbt Schiffe, Stationen und Felsen nicht ein.
/// </para>
/// <para>
/// Der Himmel ist in <b>jedem</b> Kameramodus weltfest: seine Drehung hängt nur vom Sektor (<c>skyboxYaw</c>) ab, nie von der Kamera. Handytest
/// („Planet im Hintergrund nicht an der Spielerkamera hängen“): bis dahin drehte und neigte sich der Himmel in der Rückansicht mit der Kamera
/// (Runde 44, <c>ChaseFollow</c>) — der Planet stand bei jedem Kurs an derselben Bildstelle, klebte also am Bild. Jetzt steht er in einer festen
/// Weltrichtung; dreht die Kamera (Kurswechsel in der Rückansicht, Wischen in der freien Kamera), wandert er durchs Bild bzw. hinaus. Eine Himmelskugel
/// liegt im Unendlichen — Verschieben der Kamera bewegt sie nicht (richtig für einen fernen Planeten); Bewegung zeigen die Sternstaub-Kacheln.
/// </para>
/// Die Textur wird nur beim Wechsel des Himmels geladen (<see cref="Loads"/>); der vorige Himmel wird freigegeben (ein Himmel im Speicher).
/// </summary>
public partial class SkyboxView : Node
{
	/// <param name="Radius">Winkelradius des Planeten in Grad (0 = kein Planet); mit <see cref="Elevation"/> legt er fest, wie weit die Scheibe in die
	/// Standardansicht hineinreicht (<see cref="LowerLimb"/>).</param>
	public sealed record Entry(string Key, string File, bool Planet, float FocusU, float FocusV, float Elevation, float Radius = 0f)
	{
		/// <summary>Höhe des unteren Planetenrands in Grad über der Spielebene (Elevation − Radius).</summary>
		public float LowerLimb => Elevation - Radius;
	}

	/// <summary>Höhe der Bildoberkante der Standardkamera in Grad über der Ebene (Neigung 57,7°, vertikales Sichtfeld 50°): −32,7°.</summary>
	public static float DefaultTopEdgeDeg => -SpaceSim.Core.Flight.OrbitCamera.DefaultPitchDeg + 25f;

	const string Dir = "res://assets/skyboxes/";
	static Dictionary<string, Entry>? _manifest;

	/// <summary>Alle bekannten Himmel (aus <c>skyboxes.json</c>, einmal gelesen).</summary>
	public static IReadOnlyDictionary<string, Entry> Manifest => _manifest ??= LoadManifest();

	/// <summary>True, wenn der Schlüssel einen Himmel mit vorhandener Datei ergibt (dann zeigt die Sektoransicht keinen eigenen Planeten).</summary>
	public static bool Resolves(string? key) => !string.IsNullOrEmpty(key) && Manifest.TryGetValue(key, out var e) && !_missing.Contains(e.File);

	/// <summary>Selbsttest: gemerkte gescheiterte Dateien vergessen (nur für eine eigens eingesetzte Testdatei).</summary>
	public static void TestForgetFailed(string file) => _missing.Remove(file);

	readonly Godot.Environment _env;
	readonly Func<Universe?> _universe;
	readonly Color _fallbackColor;
	readonly Sky _sky;
	readonly PanoramaSkyMaterial _mat;

	/// <summary>Schlüssel des gerade gezeigten Himmels ("" = keiner, einfacher Farbhintergrund).</summary>
	public string CurrentKey { get; private set; } = "";
	/// <summary>Der gezeigte Himmel enthält einen Planeten.</summary>
	public bool CurrentHasPlanet { get; private set; }
	/// <summary>Sektor, für den der Himmel zuletzt gesetzt wurde.</summary>
	public SectorId CurrentSector { get; private set; }
	/// <summary>Zahl der Texturladevorgänge seit dem Start (Selbsttest: nicht pro Bild).</summary>
	public int Loads { get; private set; }
	/// <summary>Die gerade gezeigte Textur (null ohne Himmel).</summary>
	public Texture2D? Texture => _mat.Panorama;
	/// <summary>Drehung des Himmels (Basis Welt → Panorama), für den Selbsttest.</summary>
	public Basis Rotation { get; private set; } = Basis.Identity;

	float _yaw = float.NaN;
	static readonly HashSet<string> _missing = new();   // Dateien, deren Laden scheiterte: nie wieder laden, nur einmal melden

	Entry? _entry;
	float _appliedYaw = float.NaN;

	/// <summary>Gier, mit dem der Himmel gerade ausgerichtet ist (= Sektor-<c>skyboxYaw</c>; die Kamera spielt keine Rolle), Grad.</summary>
	public float AppliedYaw => _appliedYaw;

	public SkyboxView(Godot.Environment env, Func<Universe?> universe)
	{
		Name = "Himmel";
		_env = env;
		_universe = universe;
		_fallbackColor = env.BackgroundColor;
		_mat = new PanoramaSkyMaterial { Filter = true, EnergyMultiplier = 1f };
		// Spiegelungen/Umgebung kommen nicht aus dem Himmel (siehe unten) — kleinste Radiance-Größe, nur bei Bedarf neu berechnet
		_sky = new Sky { SkyMaterial = _mat, RadianceSize = Sky.RadianceSizeEnum.Size32, ProcessMode = Sky.ProcessModeEnum.Automatic };
		_env.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
	}

	public override void _Ready() =>
		GD.Print($"[sky] Start: Verzeichnis {Manifest.Count} Himmel, Renderer {RenderingServer.GetCurrentRenderingMethod()}/{RenderingServer.GetCurrentRenderingDriverName()}, " +
			$"Grafik {RenderingServer.GetVideoAdapterName()}, ETC2 {OS.HasFeature("etc2")}, S3TC {OS.HasFeature("s3tc")}, ASTC {OS.HasFeature("astc")}");

	public override void _Process(double delta)
	{
		var u = _universe();
		if (u is null || !u.Sectors.TryGetValue(u.PlayerSector, out var sec)) return;
		if (sec.Id != CurrentSector || sec.Skybox != CurrentKey || sec.SkyboxYaw != _yaw) Apply(sec);
	}

	/// <summary>Richtet den aktuellen Himmel aus — nur nach Sektor-Gier, weltfest (einmal je Himmel/Sektor; die Kamera ändert nichts).</summary>
	void Orient()
	{
		if (_entry is null || _env.Sky is null) return;
		_appliedYaw = _yaw;
		Rotation = Orientation(_entry, _yaw);   // Welt → Panorama
		// Godot dreht die Blickrichtung mit der Inversen der Himmelsorientierung in den Himmelsraum (sky.glsl) — also die Inverse setzen
		_env.SkyRotation = Rotation.Transposed().GetEuler();
	}

	/// <summary>Setzt den Himmel des Sektors (lädt die Textur nur, wenn sich der Himmel ändert).</summary>
	public void Apply(Sector sector)
	{
		CurrentSector = sector.Id;
		_yaw = sector.SkyboxYaw;
		if (!Manifest.TryGetValue(sector.Skybox, out var e))
		{
			Log(sector, $"kein Himmel (Schlüssel '{sector.Skybox}', Verzeichnis {Manifest.Count} Einträge) → Farbhintergrund");
			ShowColor(sector.Skybox);
			return;
		}
		if (_missing.Contains(e.File))
		{
			// Schon einmal gescheitert: nie wieder laden (Godot schreibt bei jedem Versuch Fehler + Backtrace ins Log)
			ShowColor(sector.Skybox);
			return;
		}
		if (e.Key != CurrentKey || _mat.Panorama is null)
		{
			var tex = ResourceLoader.Load<Texture2D>(Dir + e.File);
			Loads++;
			if (tex is null)
			{
				// Ursache der 250-MB-Logschleife (OFFENE-PUNKTE.md Abschnitt 4): ResourceLoader.Exists ist true, sobald die .import-Datei da ist,
				// auch wenn die importierte Textur fehlt (frischer Worktree ohne --import, unvollständiges Paket). Früher blieb CurrentKey "" —
				// _Process rief Apply dann jedes Bild erneut auf. Jetzt: Datei als gescheitert merken, einmal melden, Farbhintergrund zeigen.
				_missing.Add(e.File);
				FailedLoads++;
				GD.PushWarning($"Himmel {e.File} fehlt");
				ShowColor(sector.Skybox);
				Log(sector, $"Textur {e.File} NICHT geladen → Farbhintergrund (kein weiterer Versuch)");
				return;
			}
			_mat.Panorama = tex;
			ReleaseTexture(tex);
		}
		CurrentKey = e.Key; CurrentHasPlanet = e.Planet; _entry = e;
		_env.Sky = _sky;
		_env.BackgroundMode = Godot.Environment.BGMode.Sky;
		Orient();
		Log(sector, $"Himmel '{e.Key}' {Describe(_mat.Panorama)}");
	}

	/// <summary>Zahl der gescheiterten Texturladevorgänge (Selbsttest: höchstens einer je Datei).</summary>
	public int FailedLoads { get; private set; }

	/// <summary>Selbsttest: Manifest-Eintrag ersetzen/hinzufügen (z. B. auf eine Datei, die nicht ladbar ist); null entfernt ihn.</summary>
	public static void TestSetEntry(string key, Entry? entry)
	{
		var m = (Dictionary<string, Entry>)Manifest;
		if (entry is null) m.Remove(key); else m[key] = entry;
	}

	/// <summary>Kein Himmel: einfacher Farbhintergrund; der Schlüssel gilt als angewendet (kein erneuter Versuch je Bild).</summary>
	void ShowColor(string key)
	{
		CurrentKey = key; CurrentHasPlanet = false; _entry = null;
		_mat.Panorama = null;
		ReleaseTexture(null);
		_env.BackgroundMode = Godot.Environment.BGMode.Color;
		_env.BackgroundColor = _fallbackColor;
		_env.Sky = null;
	}

	Texture2D? _tex;

	/// <summary>
	/// Gerätetest (Speicher 775 → 838 MB PSS über 5 Sektoren): der vorige Himmel wird sofort freigegeben. Vorher hielt seine C#-Hülle (vom Laden) die
	/// Textur fest, bis der .NET-Speicherbereiniger zufällig lief — die verwaltete Halde ist klein, also selten: im Selbsttest lebten bis zu 9 der
	/// 4096²-Himmel gleichzeitig (je 4 MiB auf der Grafikkarte, beim A15 Teil des Arbeitsspeichers). <see cref="GodotObject.Dispose()"/> gibt nur diese
	/// Referenz ab; das Material hält die neue Textur selbst.
	/// </summary>
	void ReleaseTexture(Texture2D? next)
	{
		var old = _tex;
		_tex = next;
		if (old is not null && !ReferenceEquals(old, next)) old.Dispose();
	}

	/// <summary>Diagnosezeile „[sky] …“ (läuft auch auf dem Gerät, je Himmelswechsel eine Zeile).</summary>
	void Log(Sector sector, string what)
	{
		string drv = RenderingServer.GetCurrentRenderingDriverName(), meth = RenderingServer.GetCurrentRenderingMethod();
		GD.Print($"[sky] Sektor {sector.Name} ({sector.Id.Value}): {what} · Hintergrund {_env.BackgroundMode}, Himmel {(_env.Sky is null ? "keiner" : "gesetzt")}, " +
			$"Material {(_env.Sky?.SkyMaterial is PanoramaSkyMaterial pm && pm.Panorama is not null ? "Panorama" : "leer")} · Renderer {meth}/{drv}, Ladevorgänge {Loads}");
	}

	static string Describe(Texture2D? t)
	{
		if (t is null) return "Textur keine";
		string fmt = "?";
		try { var rid = t.GetRid(); fmt = RenderingServer.TextureGetFormat(rid).ToString(); } catch (Exception ex) { fmt = "Fehler " + ex.Message; }
		return $"Textur {t.ResourcePath} {t.GetWidth()}×{t.GetHeight()} Format {fmt}";
	}

	/// <summary>Richtung eines Panorama-Bildpunkts (u, v) im Himmelsraum (Godot: u = atan2(x, -z)/2π, v = acos(y)/π).</summary>
	public static Vector3 PanoramaDir(float u, float v)
	{
		float az = u * Mathf.Tau, pol = v * Mathf.Pi;
		return new Vector3(Mathf.Sin(pol) * Mathf.Sin(az), Mathf.Cos(pol), -Mathf.Sin(pol) * Mathf.Cos(az));
	}

	/// <summary>Weltrichtung zu Gierwinkel (Grad, 0 = -Z, positiv = nach rechts/+X) und Höhe (Grad über der Ebene).</summary>
	public static Vector3 WorldDir(float yawDeg, float elevationDeg)
	{
		float y = Mathf.DegToRad(yawDeg), el = Mathf.DegToRad(elevationDeg);
		return new Vector3(Mathf.Cos(el) * Mathf.Sin(y), Mathf.Sin(el), -Mathf.Cos(el) * Mathf.Cos(y));
	}

	/// <summary>
	/// Drehung Welt → Panorama: die Weltrichtung (Gier <paramref name="yawDeg"/>, Höhe <see cref="Entry.Elevation"/>) zeigt auf den Fokus-Bildpunkt,
	/// „oben“ bleibt oben (kein Rollen). Godot dreht mit <see cref="Godot.Environment.SkyRotation"/> die Blickrichtung in den Himmelsraum.
	/// </summary>
	public static Basis Orientation(Entry e, float yawDeg)
	{
		var local = Frame(PanoramaDir(e.FocusU, e.FocusV));
		var world = Frame(WorldDir(yawDeg, e.Elevation));
		return local * world.Transposed();
	}

	/// <summary>Orthonormale Basis, deren -Z-Achse <paramref name="dir"/> ist und deren Y-Achse möglichst nach oben zeigt.</summary>
	static Basis Frame(Vector3 dir)
	{
		var z = -dir.Normalized();
		var x = Vector3.Up.Cross(z);
		if (x.LengthSquared() < 1e-6f) x = Vector3.Right;
		x = x.Normalized();
		var y = z.Cross(x).Normalized();
		return new Basis(x, y, z);
	}

	static Dictionary<string, Entry> LoadManifest()
	{
		var map = new Dictionary<string, Entry>(StringComparer.Ordinal);
		const string path = Dir + "skyboxes.json";
		if (!FileAccess.FileExists(path)) { GD.Print("[sky] " + path + " fehlt — kein Himmel"); return map; }
		try
		{
			using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(path));
			foreach (var s in doc.RootElement.GetProperty("skyboxes").EnumerateArray())
			{
				string key = s.GetProperty("key").GetString() ?? "";
				string file = s.GetProperty("file").GetString() ?? "";
				if (key.Length == 0 || file.Length == 0 || !ResourceLoader.Exists(Dir + file)) { GD.PushWarning($"Himmel '{key}' ohne Datei"); GD.Print($"[sky] Himmel '{key}' ohne Datei {file}"); continue; }
				map[key] = new Entry(key, file, s.GetProperty("planet").GetBoolean(),
					s.GetProperty("focusU").GetSingle(), s.GetProperty("focusV").GetSingle(), s.GetProperty("elevation").GetSingle(),
					s.TryGetProperty("radius", out var rad) ? rad.GetSingle() : 0f);
			}
		}
		catch (Exception ex) { GD.PushWarning("skyboxes.json unlesbar: " + ex.Message); GD.Print("[sky] skyboxes.json unlesbar: " + ex.Message); }
		return map;
	}
}
