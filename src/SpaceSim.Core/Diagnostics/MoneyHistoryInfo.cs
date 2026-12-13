using SpaceSim.Core.Model;

namespace SpaceSim.Core.Diagnostics;

/// <summary>Zeitraum der Summen im Geldverlauf.</summary>
public enum MoneyPeriod { Hour, Day }

/// <summary>Eine Zeile der Buchungsliste (fertig formatiert, nur Anzeige).</summary>
public sealed record MoneyRow(long Tick, string Ago, string Category, string CategoryKey, string Text, string Amount, bool Income, string Balance, int Count);

/// <summary>Summe einer Kategorie im Zeitraum.</summary>
public sealed record MoneySum(string CategoryKey, string Category, float In, float Out);

/// <summary>
/// Geldverlauf, Anzeigefunktionen (reine Lesefunktionen über <see cref="MoneyJournal"/> der Spielerkasse): Buchungsliste (neueste oben, Filter nach
/// Kategorie), Summen je Zeitraum und Kategorie, Kontostandkurve. Gemeinsam für das Flug-HUD-Fenster und den Bereich der Kommandozentrale.
/// </summary>
public static class MoneyHistoryInfo
{
    public static MoneyJournal? JournalOf(Universe u) => u.Actors.TryGetValue(u.PlayerActor, out var a) ? a.Treasury.Journal : null;

    /// <summary>„gerade eben“, „vor 5 min“, „vor 2 h 5 min“ (Spielminute = 240 Ticks).</summary>
    public static string Ago(long now, long tick)
    {
        long min = Math.Max(0, now - tick) / MoneyJournal.MinuteTicks;
        if (min < 1) return "gerade eben";
        if (min < 60) return $"vor {min} min";
        return min % 60 == 0 ? $"vor {min / 60} h" : $"vor {min / 60} h {min % 60} min";
    }

    /// <summary>Betrag mit Vorzeichen und Tausenderpunkt-freier Ganzzahl („+1 250 Cr“ bei ≥ 1000 mit festem Leerzeichen).</summary>
    public static string Money(float v, bool sign = true)
    {
        long r = (long)MathF.Round(MathF.Abs(v));
        string digits = r.ToString("N0", System.Globalization.CultureInfo.InvariantCulture).Replace(",", " ");
        string s = v < 0f && r > 0 ? "−" : sign && r > 0 ? "+" : "";
        return $"{s}{digits} Cr";
    }

    /// <summary>Kategorien, die im Journal vorkommen (Anzeigereihenfolge).</summary>
    public static IReadOnlyList<string> CategoriesPresent(Universe u)
    {
        var j = JournalOf(u);
        if (j is null) return Array.Empty<string>();
        var have = new HashSet<string>(j.Entries.Select(e => e.Cat));
        foreach (var b in j.Buckets) have.Add(b.Cat);
        return MoneyCat.All.Where(have.Contains).ToList();
    }

    /// <summary>Buchungen, neueste oben; <paramref name="filter"/> = Kategorieschlüssel (null/leer = alle); höchstens <paramref name="max"/>.</summary>
    public static IReadOnlyList<MoneyRow> Rows(Universe u, string? filter, int max)
    {
        var j = JournalOf(u);
        if (j is null) return Array.Empty<MoneyRow>();
        var rows = new List<MoneyRow>();
        for (int i = j.Entries.Count - 1; i >= 0 && rows.Count < max; i--)
        {
            var e = j.Entries[i];
            if (!string.IsNullOrEmpty(filter) && e.Cat != filter) continue;
            string text = e.Text.Length > 0 ? e.Text : e.Source ?? "";
            rows.Add(new MoneyRow(e.Tick, Ago(u.Tick, e.Tick), MoneyCat.Name(e.Cat), e.Cat, text, Money(e.Amount), e.Amount >= 0f, Money(e.Balance, false), e.Count));
        }
        return rows;
    }

    /// <summary>Summen je Kategorie im Zeitraum (nach Betrag absteigend); null/leere Menge, wenn nichts gebucht wurde.</summary>
    public static IReadOnlyList<MoneySum> Sums(Universe u, MoneyPeriod period)
    {
        var j = JournalOf(u);
        if (j is null) return Array.Empty<MoneySum>();
        var d = j.Sums(u.Tick, period == MoneyPeriod.Hour ? MoneyJournal.HourBuckets : MoneyJournal.DayBuckets);
        return d.Select(kv => new MoneySum(kv.Key, MoneyCat.Name(kv.Key), kv.Value.In, kv.Value.Out)).OrderByDescending(s => s.In + s.Out).ToList();
    }

    /// <summary>Gesamteinnahmen und -ausgaben im Zeitraum.</summary>
    public static (float In, float Out) Totals(Universe u, MoneyPeriod period)
    {
        var s = Sums(u, period);
        return (s.Sum(x => x.In), s.Sum(x => x.Out));
    }

    /// <summary>Kontostandkurve für den Graphen: bis zu <paramref name="maxPoints"/> Punkte (Tick, Stand), ältester zuerst; der letzte Punkt ist der heutige Kontostand.</summary>
    public static IReadOnlyList<(long Tick, float Balance)> Curve(Universe u, int maxPoints)
    {
        var j = JournalOf(u);
        var pts = new List<(long, float)>();
        if (j is not null)
        {
            if (j.Entries.Count > 0) pts.Add((j.Entries[0].Tick, j.Entries[0].Balance - j.Entries[0].Amount));   // Stand vor der ältesten Buchung
            foreach (var e in j.Entries) pts.Add((e.Tick, e.Balance));
        }
        pts.Add((u.Tick, u.PlayerWallet.Credits));
        if (pts.Count <= maxPoints) return pts;
        var res = new List<(long, float)>(maxPoints);
        for (int i = 0; i < maxPoints; i++) res.Add(pts[(int)((long)i * (pts.Count - 1) / (maxPoints - 1))]);
        return res;
    }
}
