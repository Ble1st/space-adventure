using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// Welle O (B5a, B5b): Prestigebauten je eigenem Sektor und Forschung für Geld — Vorschau und Ausführung nur über die Comms-Registry
/// („prestige:&lt;Sektor&gt;“, „research:&lt;Projekt&gt;“), zwei Tipps, weil es teuer ist.
/// </summary>
public sealed partial class MyFactionScreen
{
	/// <summary>Selbsttest: Schlüssel der Prestige-Knöpfe und der Forschungskauf-Knöpfe.</summary>
	public readonly List<string> TestPrestigeKeys = new();
	public readonly List<string> TestResearchKeys = new();

	float BuildWelleO(Control card, Universe u, float y, float width)
	{
		TestPrestigeKeys.Clear();
		TestResearchKeys.Clear();
		float bw = MathF.Min(320f, width - 40);
		if (Prestige.MaxLevel(u) > 0 && u.PlayerFaction is { } me)
		{
			var own = u.Sectors.Values.Where(s => s.Owner == me).OrderBy(s => s.Id.Value).ToList();
			if (own.Count > 0)
			{
				At(card, Text("Prestigebauten", 16, Cyan), 20, y, width - 40, 22);
				y += 26;
				foreach (var sec in own)
				{
					int lv = Prestige.LevelOf(u, sec.Id);
					string key = $"prestige:{sec.Id.Value}";
					var offer = Ctx.Comms.Preview(u, key);
					string head = $"{sec.Name}: {(lv == 0 ? "kein Prestigebau" : Prestige.Name(lv))}{(lv > 0 && Prestige.Effective(u, sec) == 0 ? " (ruht – Behörde fehlt)" : "")}";
					y = WrappedText(card, head, 20, y, width - 40, 14, White, 19) + 4;
					if (lv < Prestige.MaxLevel(u))
					{
						TestPrestigeKeys.Add(key);
						PolicyButton(card, key, lv == 0 ? $"{Prestige.Name(1)} errichten" : $"Zu {Prestige.Name(lv + 1)} ausbauen", 20, y, bw, confirm: true);
						y += 62;
						y = WrappedText(card, offer.Possible ? offer.Preview : offer.Reason ?? "", 20, y, width - 40, 12, offer.Possible ? new Color(Dim, 0.95f) : Orange, 16) + 8;
					}
				}
			}
		}
		if (u.Rules.ResearchBuyFactor > 0f && u.Rules.ResearchActive && u.PlayerFaction is not null)
		{
			var projects = ResearchPurchase.Projects(u).Take(3).ToList();
			if (projects.Count > 0)
			{
				At(card, Text("Forschung für Geld", 16, Cyan), 20, y, width - 40, 22);
				y += 26;
				foreach (var p in projects)
				{
					string key = SpaceSim.Core.Comms.ResearchBuyAction.KeyFor(p.Key);
					TestResearchKeys.Add(key);
					var offer = Ctx.Comms.Preview(u, key);
					PolicyButton(card, key, $"Forschen: {p.Name}", 20, y, bw, confirm: true);
					y += 62;
					y = WrappedText(card, offer.Possible ? offer.Preview : offer.Reason ?? "", 20, y, width - 40, 12, offer.Possible ? new Color(Dim, 0.95f) : Orange, 16) + 8;
				}
			}
		}
		return y;
	}
}
