using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using System.Linq;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// Träger (KAMPF.md „Träger und Bordjäger“): Reiter „Hangar“ des Schiffsmenüs (eigenes Dock-Menü des Trägers) — Belegung, Jäger an Bord (Hülle), „Jäger starten“,
/// „Jäger zurück“ und „Einschleusen“ für eigene S-Schiffe in der Nähe. Nur Anzeige; ausgeführt über <see cref="Carriers"/>.
/// </summary>
public sealed partial class ShipMenuScreen
{
	string _carrierMsg = "";
	/// <summary>Selbsttest: letzte Meldung des Hangar-Abschnitts.</summary>
	internal string TestCarrierMessage => _carrierMsg;

	/// <summary>Selbsttest: sichtbare Taste, deren Text mit <paramref name="text"/> beginnt (null = keine).</summary>
	internal KitButton? TestButton(string text) => Find(this, text);

	static KitButton? Find(Node n, string text)
	{
		foreach (var c in n.GetChildren())
		{
			if (c is KitButton b && b.IsVisibleInTree() && b.Text.StartsWith(text)) return b;
			if (Find(c, text) is { } r) return r;
		}
		return null;
	}

	/// <summary>Was sich am Hangar sichtbar ändern kann (für die Neuaufbau-Signatur).</summary>
	static string CarrierSig(Universe u, Ship s) =>
		!u.Rules.Carriers || !Carriers.IsCarrier(s) ? ""
		: $"{string.Join(",", Carriers.Stowed(u, s.Id).Select(f => $"{f.Id.Value}:{(int)(f.Hull * 10f / System.MathF.Max(1f, f.MaxHull))}"))}|{Carriers.Launched(u, s.Id).Count}|{Carriers.Candidates(u, s).Count}";

	float BuildCarrier(Control p, Universe u, Ship s, float w)
	{
		if (!u.Rules.Carriers || !Carriers.IsCarrier(s)) return 0f;
		float y = 0f;
		y = Line(p, y, w, "Hangar", Carriers.Line(u, s), Cyan);
		var sid = s.Id;
		// Eigenes Dock-Menü des Trägers: Übersicht aller angedockten Schiffe (Modell, Hülle, Tank, Fracht, Magazin) mit „Starten“ je Schiff
		y += 4f;
		if (Carriers.Stowed(u, s.Id).Count == 0) { At(p, Text("Kein Schiff an Bord.", 16, Dim), 0, y, w, 24); y += 30f; }
		foreach (var f in Carriers.Stowed(u, s.Id))
		{
			string model = u.ShipModels.TryGetValue(f.ModelKey, out var fm) ? fm.Name : f.ModelKey;
			float fuel = f.Stats.FuelCapacity > 0f ? f.TotalFuel / f.Stats.FuelCapacity : 1f;
			string cargo = f.CargoCapacity > 0 ? $"Fracht {f.UsedVolume(u):0}/{f.CargoCapacity:0}" : "keine Fracht";
			string role = f.Has(Capability.Combat) ? "bewaffnet" : "unbewaffnet";
			var card = At(p, new Panel { MouseFilter = Control.MouseFilterEnum.Ignore }, 0, y, w, 78);
			((Panel)card).AddThemeStyleboxOverride("panel", Box(new Color(0.05f, 0.1f, 0.16f, 0.8f), new Color(Cyan, 0.35f), 8, 1, 0));
			float bw = 220f;
			At(p, Text(KitButton.Fit(ThemeDB.FallbackFont, $"{ShipNames.Display(u, f)} · {model}", 17, w - bw - 36), 17, White), 12, y + 6, w - bw - 36, 24);
			At(p, Text(KitButton.Fit(ThemeDB.FallbackFont, $"Hülle {f.Hull / System.MathF.Max(1f, f.MaxHull):0%} · Tank {fuel:0%} · {cargo} · {role}", 14, w - bw - 36), 14, Dim), 12, y + 34, w - bw - 36, 20);
			At(p, Text(KitButton.Fit(ThemeDB.FallbackFont, SpaceSim.Core.Simulation.Commands.Describe(u, f) is { Length: > 0 } cd ? cd : "ohne Befehl", 13, w - bw - 36), 13, Dim), 12, y + 54, w - bw - 36, 18);
			var fid = f.Id;
			float half = (bw - 6f) / 2f;
			var board = At(p, new KitButton("Übernehmen", new Vector2(half, 56)) { FontSize = 13 }, w - bw - 10, y + 11);
			if (s.Id != u.PlayerShip) { board.State = KitButtonState.Disabled; board.Sub = "nur vom aktiven Träger"; }
			else if (Carriers.LaunchIssue(u, s) is { } bo) { board.State = KitButtonState.Disabled; board.Sub = KitButton.Fit(ThemeDB.FallbackFont, bo, 10, half - 6); }
			board.Pressed += () => { Carriers.TryBoard(Ctx.U, Ctx.U.Ships[sid], fid, out _carrierMsg); Rebuild(); };
			var one = At(p, new KitButton("Starten", new Vector2(half, 56)) { FontSize = 14 }, w - bw - 10 + half + 6f, y + 11);
			if (Carriers.LaunchIssue(u, s) is { } lo) { one.State = KitButtonState.Disabled; one.Sub = KitButton.Fit(ThemeDB.FallbackFont, lo, 11, bw - 8); }
			one.Pressed += () => { Carriers.TryLaunchOne(Ctx.U, Ctx.U.Ships[sid], fid, out _carrierMsg); Rebuild(); };
			y += 86f;
		}
		y += 4f;
		var launch = At(p, new KitButton("Alle starten", new Vector2(220, 56)) { FontSize = 17 }, 0, y);
		if (Carriers.LaunchIssue(u, s) is { } li) { launch.State = KitButtonState.Disabled; launch.Sub = KitButton.Fit(ThemeDB.FallbackFont, li, 12, 210); }
		launch.Pressed += () => { Carriers.TryLaunch(Ctx.U, Ctx.U.Ships[sid], out _carrierMsg); Rebuild(); };
		var recall = At(p, new KitButton("Alle zurück", new Vector2(220, 56)) { FontSize = 17 }, 236, y);
		if (Carriers.RecallIssue(u, s) is { } ri) { recall.State = KitButtonState.Disabled; recall.Sub = KitButton.Fit(ThemeDB.FallbackFont, ri, 12, 210); }
		recall.Pressed += () => { Carriers.TryRecall(Ctx.U, Ctx.U.Ships[sid], out _carrierMsg); Rebuild(); };
		y += 62f;
		foreach (var f in Carriers.Candidates(u, s))
		{
			var fid = f.Id;
			var b = At(p, new KitButton(KitButton.Fit(ThemeDB.FallbackFont, $"Einschleusen: {ShipNames.Display(u, f)}", 16, w - 40), new Vector2(w, 56)) { AlignLeft = true, FontSize = 16 }, 0, y);
			b.Pressed += () =>
			{
				var uu = Ctx.U;
				if (uu.Ships.TryGetValue(fid, out var ff) && uu.Ships.TryGetValue(sid, out var cc)) Carriers.TryStow(uu, cc, ff, out _carrierMsg);
				Rebuild();
			};
			y += 62f;
		}
		if (_carrierMsg.Length > 0)
		{
			At(p, Text(KitButton.Fit(ThemeDB.FallbackFont, _carrierMsg, 14, w), 14, Dim), 0, y, w, 22);
			y += 26f;
		}
		return y + 8f;
	}
}
