using System.Linq;
using Godot;
using SpaceAdventure.World;

namespace SpaceAdventure;

/// <summary>
/// Selbsttest-Stufe 193 (kaputter Himmel, OFFENE-PUNKTE.md Abschnitt 4): ein Verzeichniseintrag, dessen Textur nicht ladbar ist, darf nur
/// <b>einen</b> Ladeversuch (und damit eine Godot-Fehlermeldung samt Backtrace) auslösen — früher versuchte <c>SkyboxView.Apply</c> es jedes Bild
/// erneut (gemessen: 102 MB Log in 60 s). Danach Farbhintergrund, das Spiel läuft weiter, und ein gültiger Himmel kommt wieder.
/// </summary>
public partial class SelfTest
{
	const string BrokenSkyKey = "selftest_broken_sky";
	const string BrokenSkyFile = "selftest_fehlt_absichtlich.jpg";
	int _sfLoads, _sfFailed;
	long _sfTick;
	string _sfOldKey = "";
	SpaceSim.Core.Model.Sector? _sfSector;

	bool SkyFailStage(int f)
	{
		if (f == 0) { _m.TestMenu("new"); return false; }   // eigene, ruhige Sitzung
		if (f < 60) return false;
		var u = _m.Session.U;
		var sky = Sky;
		if (sky is null) { Fail("Himmel (kaputt): keine Himmelskomponente"); return true; }
		if (f == 60)
		{
			var s0 = _sfSector = u.Sectors[u.PlayerSector];
			SkyboxView.TestSetEntry(BrokenSkyKey, new SkyboxView.Entry(BrokenSkyKey, BrokenSkyFile, false, 0.5f, 0.5f, 0f));
			SkyboxView.TestForgetFailed(BrokenSkyFile);
			_sfLoads = sky.Loads; _sfFailed = sky.FailedLoads; _sfTick = u.Tick;
			_sfOldKey = s0.Skybox;
			s0.Skybox = BrokenSkyKey;
			return false;
		}
		var sec = _sfSector!;
		if (f == 180)
		{
			var env = _m.GetChildren().OfType<WorldEnvironment>().First().Environment;
			Check(sky.FailedLoads - _sfFailed == 1, $"Himmel (kaputt): genau ein gescheiterter Ladeversuch in 120 Bildern ({sky.FailedLoads - _sfFailed})");
			Check(sky.Loads - _sfLoads == 1, $"Himmel (kaputt): genau ein Ladevorgang ({sky.Loads - _sfLoads})");
			Check(sky.CurrentKey == BrokenSkyKey && sky.Texture is null, $"Himmel (kaputt): Schlüssel gilt als angewendet, keine Textur ({sky.CurrentKey})");
			Check(env.BackgroundMode == Godot.Environment.BGMode.Color && env.Sky is null, "Himmel (kaputt): Farbhintergrund");
			Check(!SkyboxView.Resolves(BrokenSkyKey), "Himmel (kaputt): gilt nicht mehr als auflösbar (Sektoransicht darf eigenen Planeten zeigen)");
			Check(u.Tick > _sfTick, $"Himmel (kaputt): Simulation läuft weiter (Tick {_sfTick} → {u.Tick})");
			sec.Skybox = _sfOldKey;   // zurück zum echten Himmel
			return false;
		}
		if (f == 200)
		{
			if (SkyboxView.Manifest.ContainsKey(_sfOldKey))
				Check(sky.CurrentKey == _sfOldKey && sky.Texture is not null, $"Himmel (kaputt): echter Himmel wieder da ({sky.CurrentKey})");
			Check(sky.FailedLoads - _sfFailed == 1, "Himmel (kaputt): kein weiterer Fehlversuch nach der Rückkehr");
			SkyboxView.TestSetEntry(BrokenSkyKey, null);
			return true;
		}
		return false;
	}
}
