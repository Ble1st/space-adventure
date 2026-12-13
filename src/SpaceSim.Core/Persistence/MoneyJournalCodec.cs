using SpaceSim.Core.Model;

namespace SpaceSim.Core.Persistence;

/// <summary>Geldverlauf: <see cref="MoneyJournal"/> ↔ <see cref="MoneyJournalSave"/> (additiv, Save bleibt v17) (nicht gehasht: reine Aufzeichnung der Kassenbewegungen, die Kasse selbst ist gehasht; ein Test vergleicht die Einträge nach dem Laden).</summary>
public static class MoneyJournalCodec
{
    public static MoneyJournalSave? ToSave(MoneyJournal? j) => j is null || !j.Started ? null : new MoneyJournalSave
    {
        Opening = j.Opening, Dropped = j.Dropped,
        Entries = j.Entries.Select(e => new MoneyEntrySave { T = e.Tick, A = e.Amount, C = e.Cat, X = e.Text.Length > 0 ? e.Text : null, B = e.Balance, N = e.Count == 1 ? 0 : e.Count, S = e.Source }).ToList(),
        Buckets = j.Buckets.Select(b => new MoneyBucketSave { H = b.Hour, C = b.Cat, I = b.In, O = b.Out }).ToList(),
    };

    public static MoneyJournal? FromSave(MoneyJournalSave? s)
    {
        if (s is null) return null;
        var j = new MoneyJournal { Opening = s.Opening, Dropped = s.Dropped, Started = true };
        foreach (var e in s.Entries) j.Entries.Add(new MoneyEntry { Tick = e.T, Amount = e.A, Cat = e.C, Text = e.X ?? "", Balance = e.B, Count = e.N == 0 ? 1 : e.N, Source = e.S });
        foreach (var b in s.Buckets) j.Buckets.Add(new MoneyBucket { Hour = b.H, Cat = b.C, In = b.I, Out = b.O });
        return j;
    }
}
