using System.Diagnostics;

namespace SpaceSim.Core.Model;

/// <summary>Kategorien des Geldverlaufs (Schlüssel gespeichert; deutsche Namen über <see cref="MoneyCat.Name"/>).</summary>
public static class MoneyCat
{
    public const string TradeBuy = "trade_buy", TradeSell = "trade_sell", Mining = "mining", Mission = "mission", Bounty = "bounty",
        Tax = "tax", UpkeepShip = "upkeep_ship", UpkeepStation = "upkeep_station", UpkeepGov = "upkeep_gov", Berth = "berth", Rent = "rent",
        Fuel = "fuel", Repair = "repair", Ammo = "ammo", Build = "build", ShipBuy = "ship_buy", ShipSale = "ship_sale", Module = "module",
        Fine = "fine", Merc = "merc", Protection = "protection", Order = "order", Donation = "donation", Diplomacy = "diplomacy",
        Research = "research", Service = "service", Income = "income", Transfer = "transfer", Salvage = "salvage", Other = "other";

    /// <summary>Alle Schlüssel in Anzeigereihenfolge.</summary>
    public static readonly string[] All =
    {
        TradeBuy, TradeSell, Mining, Mission, Bounty, Income, Tax, UpkeepShip, UpkeepStation, UpkeepGov, Berth, Rent, Fuel, Repair, Ammo, Build, ShipBuy, ShipSale, Module,
        Fine, Merc, Protection, Order, Donation, Diplomacy, Research, Service, Transfer, Salvage, Other,
    };

    static readonly Dictionary<string, string> Names = new()
    {
        [TradeBuy] = "Handel – Kauf", [TradeSell] = "Handel – Verkauf", [Mining] = "Abbau (Erzverkauf)", [Mission] = "Aufträge", [Bounty] = "Kopfgeld",
        [Income] = "Stationseinnahmen", [Tax] = "Steuern & Abgaben", [UpkeepShip] = "Unterhalt Schiffe", [UpkeepStation] = "Unterhalt Stationen",
        [UpkeepGov] = "Unterhalt Regierung", [Berth] = "Liegegebühr", [Rent] = "Miete", [Fuel] = "Treibstoff", [Repair] = "Reparatur", [Ammo] = "Munition",
        [Build] = "Bau", [ShipBuy] = "Schiffskauf", [ShipSale] = "Schiffsverkauf", [Module] = "Module & Umbau", [Fine] = "Strafen", [Merc] = "Söldner",
        [Protection] = "Schutzvertrag", [Order] = "Bauaufträge", [Donation] = "Spenden", [Diplomacy] = "Diplomatie & Tribut", [Research] = "Forschung",
        [Service] = "Dienste", [Transfer] = "Umbuchungen", [Salvage] = "Bergung", [Other] = "Sonstiges",
    };

    public static string Name(string key) => Names.TryGetValue(key, out var n) ? n : key;
}

/// <summary>Eine Buchung der Spielerkasse (ggf. zusammengefasst: <see cref="Count"/> Einzelbuchungen derselben Kategorie und Gegenstelle in einer Spielminute).</summary>
public sealed class MoneyEntry
{
    public long Tick;
    /// <summary>Vorzeichen: + Einnahme, − Ausgabe.</summary>
    public float Amount;
    public string Cat = MoneyCat.Other;
    /// <summary>Gegenstelle / Anlass (Station, Schiff, Fraktion, Ware); leer = unbekannt.</summary>
    public string Text = "";
    /// <summary>Kontostand nach der (letzten) Buchung.</summary>
    public float Balance;
    public int Count = 1;
    /// <summary>Nur bei „Sonstiges“: buchende Stelle (Typ.Methode) — Diagnose für die Zuordnung.</summary>
    public string? Source;
}

/// <summary>Summe je 5-Minuten-Fenster und Kategorie (bleibt auch, wenn die Einzelbuchungen schon aus der Liste gefallen sind).</summary>
public sealed class MoneyBucket
{
    public long Hour;
    public string Cat = MoneyCat.Other;
    public float In, Out;
}

/// <summary>
/// Buchungsjournal der Spielerkasse (Wunsch Handytest „Geldverlauf“). Hängt am <see cref="Treasury"/> des Spielerakteurs und sieht deshalb jede
/// Kassenbewegung vollständig (der Setter von <see cref="Treasury.Credits"/> meldet jede Änderung). Die Kategorie kommt aus dem Buchungsbereich
/// (<see cref="MoneyScope"/>) oder, wenn keiner gesetzt ist, aus der aufrufenden Stelle (<see cref="MoneyAttribution"/>). Begrenzte Länge
/// (<see cref="MaxEntries"/>), Fenstersummen für einen Tag. Kein Zufall, keine Wirkung auf die Simulation.
/// </summary>
public sealed class MoneyJournal
{
    public const int DefaultMaxEntries = 500;
    /// <summary>Summenfenster: 5 Spielminuten (1200 Ticks); 12 Fenster = 1 Stunde, 288 = 1 Tag (so viele bleiben erhalten).</summary>
    public const int BucketTicks = 1200;
    public const int HourBuckets = 12, DayBuckets = 288;
    /// <summary>Spielminute in Ticks (4 Ticks je Sekunde).</summary>
    public const int MinuteTicks = 240;

    public int MaxEntries = DefaultMaxEntries;
    public List<MoneyEntry> Entries = new();
    public List<MoneyBucket> Buckets = new();
    /// <summary>Kontostand vor der ersten Buchung (nach dem Anlegen des Journals).</summary>
    public float Opening;
    /// <summary>Summe der Buchungen, die aus der Liste herausgefallen sind (Kontrolle: Opening + Dropped + Σ Entries = Kontostand).</summary>
    public double Dropped;
    public bool Started;
    /// <summary>Nicht gespeichert: Uhr (Tick).</summary>
    public Func<long> Clock = () => 0;
    /// <summary>Diagnose (Tests): bei „Sonstiges“ die buchende Stelle mitschreiben.</summary>
    public static bool TraceOther;
    /// <summary>Diagnose (Tests): bei jeder Buchung die buchende Stelle mitschreiben.</summary>
    public static bool TraceAll;
    /// <summary>Diagnose: Umgebungsvariable <c>SPACESIM_MONEY_TRACE</c> = Datei, in die jede „Sonstiges“-Buchung (buchende Stelle, Betrag) angehängt wird (ganzer Testlauf, Zuordnungstabelle prüfen).</summary>
    static readonly string? TraceFile = Environment.GetEnvironmentVariable("SPACESIM_MONEY_TRACE");

    /// <summary>Verwirft alles (Weltaufbau: Startkapital ist der Anfangsstand).</summary>
    public void Reset() { Entries.Clear(); Buckets.Clear(); Dropped = 0; Started = false; Opening = 0; }

    /// <summary>Wird vom Setter der Kasse gerufen.</summary>
    public void Moved(float amount, float balanceAfter)
    {
        if (amount == 0f || float.IsNaN(amount)) return;
        if (!Started) { Opening = balanceAfter - amount; Started = true; }
        long tick = Clock();
        var (cat, text, source) = MoneyAttribution.Resolve(amount, TraceFile is not null || TraceAll || TraceOther);
        long minute = tick / MinuteTicks;
        if (TraceFile is not null) { try { File.AppendAllText(TraceFile, source + "\t" + amount.ToString("0.0") + "\t" + cat + "\n"); } catch (IOException) { } }
        if (Entries.Count > 0 && MoneyAttribution.Mergeable(cat))
        {
            // Kleinbuchungen derselben Kategorie und Gegenstelle in derselben Spielminute: in die jüngste passende Buchung (nur Einträge derselben Minute)
            for (int i = Entries.Count - 1, seen = 0; i >= 0 && seen < 24; i--, seen++)
            {
                var last = Entries[i];
                if (last.Tick / MinuteTicks != minute) break;
                if (last.Cat == cat && last.Text == text && Math.Sign(last.Amount) == Math.Sign(amount))
                {
                    last.Amount += amount; last.Count++;
                    if (i == Entries.Count - 1) { last.Balance = balanceAfter; last.Tick = tick; }
                    else { Entries.RemoveAt(i); Entries.Add(last); last.Balance = balanceAfter; last.Tick = tick; }   // jüngste Buchung nach hinten: Kontostand bleibt stimmig
                    Bucket(tick, cat, amount);
                    return;
                }
            }
        }
        Entries.Add(new MoneyEntry { Tick = tick, Amount = amount, Cat = cat, Text = text, Balance = balanceAfter, Source = (cat == MoneyCat.Other && TraceOther) || TraceAll ? source : null });
        while (Entries.Count > Math.Max(1, MaxEntries)) { Dropped += Entries[0].Amount; Entries.RemoveAt(0); }
        Bucket(tick, cat, amount);
    }

    void Bucket(long tick, string cat, float amount)
    {
        long hour = tick / BucketTicks;
        MoneyBucket? b = null;
        for (int i = Buckets.Count - 1; i >= 0; i--)
        {
            if (Buckets[i].Hour < hour - DayBuckets) { Buckets.RemoveRange(0, i + 1); break; }
            if (Buckets[i].Hour == hour && Buckets[i].Cat == cat) { b = Buckets[i]; break; }
        }
        if (b is null) { b = new MoneyBucket { Hour = hour, Cat = cat }; Buckets.Add(b); }
        if (amount > 0f) b.In += amount; else b.Out += -amount;
    }

    /// <summary>Einnahmen/Ausgaben je Kategorie der letzten <paramref name="buckets"/> Fenster (<see cref="HourBuckets"/> = Stunde, <see cref="DayBuckets"/> = Tag; laufendes Fenster eingeschlossen).</summary>
    public Dictionary<string, (float In, float Out)> Sums(long now, int buckets)
    {
        long cur = now / BucketTicks;
        var d = new Dictionary<string, (float In, float Out)>();
        foreach (var b in Buckets)
        {
            if (b.Hour <= cur - buckets || b.Hour > cur) continue;
            d.TryGetValue(b.Cat, out var v);
            d[b.Cat] = (v.In + b.In, v.Out + b.Out);
        }
        return d;
    }
}

/// <summary>Buchungsbereich: ordnet Kassenbewegungen innerhalb des <c>using</c> einer Kategorie und einer Gegenstelle zu (nur Beschriftung, kein Spielzustand).</summary>
public static class MoneyScope
{
    [ThreadStatic] static string? _cat;
    [ThreadStatic] static string? _text;
    [ThreadStatic] static string? _sellCat;

    public readonly struct Token : IDisposable
    {
        readonly string? _pc, _pt, _ps; readonly bool _on;
        internal Token(string? pc, string? pt, string? ps) { _pc = pc; _pt = pt; _ps = ps; _on = true; }
        public void Dispose() { if (_on) { _cat = _pc; _text = _pt; _sellCat = _ps; } }
    }

    /// <summary>Nur wirksam, wenn die Kasse ein Journal führt (Spielerkasse); sonst ein leeres Zeichen ohne Kosten.</summary>
    public static Token Enter(ICreditAccount? wallet, string cat, Func<string>? text = null)
    {
        if (wallet is not Treasury { Journal: not null }) return default;
        var t = new Token(_cat, _text, _sellCat);
        _cat = cat; _text = text?.Invoke() ?? _text ?? "";
        return t;
    }

    /// <summary>
    /// Nur Beschriftung (Gegenstelle), die Kategorie bleibt der aufrufenden Stelle überlassen; <paramref name="tradeSell"/> ersetzt „Handel – Verkauf“
    /// (z. B. Erzverkauf = Abbau). Ein bereits gesetzter Text bleibt (der äußere Bereich kennt den Anlass besser).
    /// </summary>
    public static Token Label(ICreditAccount? wallet, Func<string> text, string? tradeSell = null)
    {
        if (wallet is not Treasury { Journal: not null } || _text is not null) return default;
        var t = new Token(_cat, _text, _sellCat);
        _text = text(); _sellCat = tradeSell;
        return t;
    }

    internal static (string? Cat, string? Text, string? SellCat) Current => (_cat, _text, _sellCat);
}

/// <summary>
/// Kategorie einer Kassenbewegung: nur aus dem Buchungsbereich (<see cref="MoneyScope"/>), den die buchende Stelle setzt; ohne Bereich „Sonstiges“.
/// Keine Laufzeit-Reflexion im Spiel. Nur mit der Umgebungsvariable <c>SPACESIM_MONEY_TRACE</c> (Test/Diagnose) wird die buchende Stelle aus dem Aufrufstapel
/// ermittelt und in die Datei geschrieben — so findet ein langer Testlauf alle Buchungsstellen, die noch keinen Bereich haben.
/// </summary>
public static class MoneyAttribution
{
    /// <summary>Kategorien, deren Buchungen je Spielminute zusammengefasst werden (Kleinbuchungen).</summary>
    public static bool Mergeable(string cat) => cat is MoneyCat.UpkeepShip or MoneyCat.UpkeepStation or MoneyCat.UpkeepGov or MoneyCat.Tax or MoneyCat.Berth
        or MoneyCat.Income or MoneyCat.Rent or MoneyCat.Fuel or MoneyCat.Transfer or MoneyCat.Other;

    static readonly HashSet<string> Skip = new() { "Treasury", "Ship", "MoneyJournal", "MoneyScope", "MoneyAttribution", "Universe", "Actor", "EconomyRules" };

    public static (string Cat, string Text, string? Source) Resolve(float amount, bool diagnose)
    {
        var (sc, st, sell) = MoneyScope.Current;
        string? where = diagnose ? Caller() : null;
        if (sc is not null) return (sc, st ?? "", where);
        string cat = MoneyCat.Other;
        if (sell is not null && amount > 0f) cat = sell;
        return (cat, st ?? "", where);
    }

    /// <summary>Nur Diagnose: erste Core-Stelle außerhalb von Kasse und Journal („Typ.Methode“).</summary>
    static string? Caller()
    {
        var frames = new StackTrace(1, false);
        for (int i = 0; i < Math.Min(frames.FrameCount, 16); i++)
        {
            var m = frames.GetFrame(i)?.GetMethod();
            var t = m?.DeclaringType;
            if (t is null) continue;
            while (t.DeclaringType is not null) t = t.DeclaringType;
            if (Skip.Contains(t.Name) || t.Name.StartsWith("<")) continue;
            return t.Name + "." + m!.Name;
        }
        return null;
    }
}
