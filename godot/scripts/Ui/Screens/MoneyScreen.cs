using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SpaceAdventure.Ui.Kit;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using static SpaceAdventure.Ui.Kit.UiKit;

namespace SpaceAdventure.Ui.Screens;

/// <summary>
/// Geldverlauf (Handytest: „wenn ich auf mein Geld drücke … den Verlauf“): Kontostand, Einnahmen/Ausgaben je Zeitraum, kleiner Verlaufsgraph, Summen je
/// Kategorie und die Buchungsliste (neueste oben, Filter nach Kategorie) — nur Anzeige aus <see cref="MoneyHistoryInfo"/> (Core, Journal der Spielerkasse).
/// Wird vom Flug-HUD (Tipp auf die Credits), von der Kopfleiste der Kommandozentrale und der Dock-Kasse geöffnet; Reiter „Politik → Geldverlauf“.
/// </summary>
public sealed partial class MoneyScreen : CommandScreen
{
	public override string Id => "cc.money";
	/// <summary>Zeitraum, Filter und Listenlänge bleiben über das Neuaufbauen (je Tick) erhalten.</summary>
	static MoneyPeriod _period = MoneyPeriod.Day;
	static string _filter = "";
	static int _shown = PageRows;
	public const int PageRows = 40;

	// Selbsttest
	public MoneyPeriod TestPeriod => _period;
	public string TestFilter => _filter;
	public int TestRows { get; private set; }
	public int TestChips { get; private set; }
	public int TestGraphPoints { get; private set; }
	public string TestIn { get; private set; } = "";
	public string TestOut { get; private set; } = "";
	public string TestBalance { get; private set; } = "";
	public List<string> TestCategoriesShown { get; } = new();
	public void TestSetPeriod(MoneyPeriod p) { _period = p; Invalidate(); }
	public void TestSetFilter(string cat) { _filter = cat; _shown = PageRows; Invalidate(); }
	public void TestReset() { _period = MoneyPeriod.Day; _filter = ""; _shown = PageRows; }
	public KitButton? TestMoreButton { get; private set; }

	protected override string HeaderInfo(Universe u, string playerSector) => $"Geldverlauf · {u.PlayerWallet.Credits:0} Cr";
	protected override void OnOpen() { _shown = PageRows; }

	protected override void BuildContent(Control inner)
	{
		var u = Ctx.U;
		float iw = InnerW(inner);
		bool narrow = Narrow(inner);
		float cw = iw - 24f;
		var (inSum, outSum) = MoneyHistoryInfo.Totals(u, _period);
		float bal = u.PlayerWallet.Credits;
		TestCategoriesShown.Clear();

		// ── Karte 1: Kontostand, Zeitraum, Summen, Graph ──
		float h1 = narrow ? 372f : 232f;   // Kontostand, Tasten, drei Summenzeilen; schmal: darunter der Graph (120 hoch)
		var c1 = CardBg(inner, 12, 12, cw, h1, Card);
		At(c1, Text("Kontostand", 15, Dim), 20, 12, 200, 22);
		var balL = At(c1, Text(MoneyHistoryInfo.Money(bal, false), 28, bal < 0f ? Red : Orange), 20, 34, narrow ? cw - 40 : cw * 0.45f - 20, 38);
		balL.ClipText = true; balL.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		TestBalance = MoneyHistoryInfo.Money(bal, false);
		float bx = 20, by = 80;
		foreach (var (p, label) in new[] { (MoneyPeriod.Hour, "Stunde"), (MoneyPeriod.Day, "Tag") })
		{
			var pb = At(c1, new KitButton(label, new Vector2(96, 44)) { FontSize = 17, State = p == _period ? KitButtonState.On : KitButtonState.Normal }, bx, by);
			var pp = p;
			pb.Pressed += () => { _period = pp; Invalidate(); };
			bx += 104;
		}
		float lw = narrow ? cw - 40 : cw * 0.45f - 20;
		float ry = by + 52;
		string pname = _period == MoneyPeriod.Hour ? "letzte Stunde" : "letzter Tag";
		Row(c1, 20, ry, lw, $"Einnahmen ({pname})", MoneyHistoryInfo.Money(inSum), 15);
		Row(c1, 20, ry + 26, lw, "Ausgaben", MoneyHistoryInfo.Money(-outSum), 15);
		Row(c1, 20, ry + 52, lw, "Saldo", MoneyHistoryInfo.Money(inSum - outSum), 15);
		TestIn = MoneyHistoryInfo.Money(inSum); TestOut = MoneyHistoryInfo.Money(-outSum);
		var curve = MoneyHistoryInfo.Curve(u, 96);
		TestGraphPoints = curve.Count;
		float gx = narrow ? 20 : cw * 0.45f + 10, gy = narrow ? by + 52 + 84 + 10 : 14, gw = narrow ? cw - 40 : cw * 0.55f - 30, gh = narrow ? h1 - gy - 14 : h1 - 28;
		At(c1, new BalanceGraph { Points = curve, Now = u.Tick }, gx, gy, gw, gh);

		// ── Karte 2: Summen je Kategorie ──
		var sums = MoneyHistoryInfo.Sums(u, _period);
		float y = 12 + h1 + 12;
		float rowH = 28f;
		float h2 = 52f + MathF.Max(1, sums.Count) * rowH + 8f;
		var c2 = CardBg(inner, 12, y, cw, h2, Card);
		At(c2, Text($"Summen nach Kategorie · {pname}", 18, Cyan), 20, 12, cw - 40, 26);
		float sy = 46;
		if (sums.Count == 0) At(c2, Text("Noch keine Buchungen in diesem Zeitraum.", 14, Dim), 20, sy, cw - 40, 22);
		float colIn = narrow ? 120f : 170f;
		foreach (var s in sums)
		{
			var nm = At(c2, Text(s.Category, 15, White), 20, sy, cw - 40 - 2 * colIn - 8, 24);
			nm.ClipText = true; nm.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			At(c2, Text(s.In > 0f ? MoneyHistoryInfo.Money(s.In) : "", 15, Green, HorizontalAlignment.Right), cw - 20 - 2 * colIn, sy, colIn, 24);
			At(c2, Text(s.Out > 0f ? MoneyHistoryInfo.Money(-s.Out) : "", 15, Red, HorizontalAlignment.Right), cw - 20 - colIn, sy, colIn, 24);
			sy += rowH;
		}
		y += h2 + 12;

		// ── Karte 3: Filter und Buchungsliste ──
		var cats = MoneyHistoryInfo.CategoriesPresent(u);
		if (_filter.Length > 0 && !cats.Contains(_filter)) _filter = "";
		float h3Top = 52f;
		// Filter-Tasten (Umbruch nach Breite)
		var chipItems = new List<(string Key, string Label)> { ("", "Alle") };
		chipItems.AddRange(cats.Select(c => (c, MoneyCat.Name(c))));
		var chipPos = new List<(string Key, string Label, float X, float Y, float W)>();
		float cx = 20, cy = h3Top;
		foreach (var (key, label) in chipItems)
		{
			float w = MathF.Max(70f, Measure(label, 15) + 28f);
			if (cx + w > cw - 20 && cx > 20) { cx = 20; cy += 48f; }
			chipPos.Add((key, label, cx, cy, w)); cx += w + 8f;
		}
		TestChips = chipItems.Count;
		float listTop = cy + 52f;
		var rows = MoneyHistoryInfo.Rows(u, _filter, _shown + 1);
		bool more = rows.Count > _shown;
		if (more) rows = rows.Take(_shown).ToList();
		TestRows = rows.Count;
		float lineH = narrow ? 54f : 32f;
		float h3 = listTop + MathF.Max(1, rows.Count) * lineH + (more ? 64f : 16f);
		var c3 = CardBg(inner, 12, y, cw, h3, Card);
		At(c3, Text("Buchungen", 18, Cyan), 20, 12, 200, 26);
		At(c3, Text(_filter.Length > 0 ? MoneyCat.Name(_filter) : "alle Kategorien", 14, Dim, HorizontalAlignment.Right), cw - 260, 16, 240, 22);
		foreach (var (key, label, x, yy, w) in chipPos)
		{
			var b = At(c3, new KitButton(label, new Vector2(w, 40)) { FontSize = 15, State = key == _filter ? KitButtonState.On : KitButtonState.Normal }, x, yy);
			string k = key;
			b.Pressed += () => { _filter = k; _shown = PageRows; Invalidate(); };
		}
		if (rows.Count == 0) At(c3, Text("Keine Buchungen.", 14, Dim), 20, listTop, cw - 40, 22);
		float ly = listTop;
		float agoW = 110f, amtW = narrow ? 130f : 140f, balW = 130f, catW = 190f;
		foreach (var r in rows)
		{
			TestCategoriesShown.Add(r.CategoryKey);
			string txt = r.Count > 1 ? $"{r.Text} ×{r.Count}".Trim() : r.Text;
			var amtCol = r.Income ? Green : Red;
			if (narrow)
			{
				At(c3, Text(r.Ago, 13, Dim), 20, ly, 120, 20);
				var cat = At(c3, Text(r.Category, 15, White), 20 + 124, ly - 1, cw - 40 - 124 - amtW - 8, 22); Clip(cat);
				At(c3, Text(r.Amount, 16, amtCol, HorizontalAlignment.Right), cw - 20 - amtW, ly - 1, amtW, 22);
				var tx = At(c3, Text(txt, 13, Dim), 20, ly + 24, cw - 40 - balW - 8, 20); Clip(tx);
				At(c3, Text(r.Balance, 13, Dim, HorizontalAlignment.Right), cw - 20 - balW, ly + 24, balW, 20);
			}
			else
			{
				At(c3, Text(r.Ago, 14, Dim), 20, ly, agoW, 24);
				var cat = At(c3, Text(r.Category, 15, White), 20 + agoW + 4, ly, catW, 24); Clip(cat);
				float tx0 = 20 + agoW + 4 + catW + 8;
				var tx = At(c3, Text(txt, 14, Dim), tx0, ly, cw - 20 - balW - amtW - 16 - tx0, 24); Clip(tx);
				At(c3, Text(r.Amount, 15, amtCol, HorizontalAlignment.Right), cw - 20 - balW - amtW - 8, ly, amtW, 24);
				At(c3, Text(r.Balance, 14, Dim, HorizontalAlignment.Right), cw - 20 - balW, ly, balW, 24);
			}
			ly += lineH;
		}
		TestMoreButton = null;
		if (more)
		{
			var mb = At(c3, new KitButton("Mehr anzeigen", new Vector2(200, 44)) { FontSize = 16 }, 20, ly + 8);
			mb.Pressed += () => { _shown += PageRows; Invalidate(); };
			TestMoreButton = mb;
		}
		WrappedText(inner, "Zusammengefasst: Kleinbuchungen (Unterhalt, Gebühren) je Kategorie und Gegenstelle in einer Spielminute. Es bleiben die letzten 500 Buchungen; die Summen reichen einen Spieltag zurück.", 12, y + h3 + 12, cw, 13, new Color(Dim, 0.8f), 18);
	}

	static void Clip(Label l) { l.ClipText = true; l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; }
	static float Measure(string s, int size) => ThemeDB.FallbackFont.GetStringSize(Loc(s), HorizontalAlignment.Left, -1, size).X;
	static string Loc(string s) => SpaceSim.Core.Localization.Loc.T(s);
}

/// <summary>Kleiner Verlaufsgraph des Kontostands (Linie über die jüngsten Buchungen, Spanne links, „jetzt“ rechts).</summary>
public sealed partial class BalanceGraph : Control
{
	public IReadOnlyList<(long Tick, float Balance)> Points { get; set; } = Array.Empty<(long, float)>();
	public long Now { get; set; }

	public BalanceGraph() { MouseFilter = MouseFilterEnum.Ignore; }

	public override void _Draw()
	{
		var size = Size;
		DrawStyleBox(Box(new Color(0, 0, 0, 0.35f), new Color(Edge, 0.35f), 8, 1, 0), new Rect2(Vector2.Zero, size));
		var font = ThemeDB.FallbackFont;
		if (Points.Count < 2 || size.X < 80f || size.Y < 50f) { UiKit.DrawText(this, 0, font, new Vector2(10, size.Y / 2f + 5), "noch kein Verlauf", 14, Dim, HorizontalAlignment.Left, size.X - 20f); return; }
		float min = Points.Min(p => p.Balance), max = Points.Max(p => p.Balance);
		if (max - min < 1f) { max += 1f; min -= 1f; }
		float padL = 8f, padR = 8f, padT = 22f, padB = 22f;
		float w = size.X - padL - padR, h = size.Y - padT - padB;
		long t0 = Points[0].Tick, t1 = Math.Max(Points[^1].Tick, t0 + 1);
		Vector2 P(long t, float v) => new(padL + w * (t - t0) / (float)(t1 - t0), padT + h * (1f - (v - min) / (max - min)));
		if (min < 0f && max > 0f) DrawLine(P(t0, 0f), P(t1, 0f), new Color(Dim, 0.4f), 1f);
		var pts = new List<Vector2>();
		// Treppenlinie: der Kontostand gilt bis zur nächsten Buchung
		for (int i = 0; i < Points.Count; i++)
		{
			var p = P(Points[i].Tick, Points[i].Balance);
			if (i > 0) pts.Add(new Vector2(p.X, pts[^1].Y));
			pts.Add(p);
		}
		DrawPolyline(pts.ToArray(), Cyan, 2f, true);
		DrawCircle(pts[^1], 3.5f, Orange);
		UiKit.DrawText(this, 1, font, new Vector2(padL, 15), MoneyHistoryInfo.Money(max, false), 12, Dim, HorizontalAlignment.Left, size.X * 0.5f - padL);
		UiKit.DrawText(this, 2, font, new Vector2(padL, size.Y - 7), MoneyHistoryInfo.Money(min, false), 12, Dim, HorizontalAlignment.Left, size.X * 0.5f - padL);
		long mins = Math.Max(0, (Now - t0) / MoneyJournal.MinuteTicks);
		UiKit.DrawText(this, 3, font, new Vector2(size.X * 0.5f, size.Y - 7), mins < 1 ? "" : $"{mins} min", 12, Dim, HorizontalAlignment.Right, size.X * 0.5f - padR);
	}
}
