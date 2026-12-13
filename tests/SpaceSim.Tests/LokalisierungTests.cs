using System.Text.RegularExpressions;
using SpaceSim.Core.Localization;
using Xunit;
using Xunit.Abstractions;

namespace SpaceSim.Tests;

/// <summary>
/// Sprache (Deutsch/English): der Übersetzer im Kern, die Tabellen <c>Content/lang/en.*.json</c> und die Abdeckung der Quelltexte.
/// Sprachumschaltung geschieht nur mit <see cref="Loc.Scope"/> (je Thread), damit parallele Tests deutsch bleiben.
/// </summary>
public class LokalisierungTests
{
    readonly ITestOutputHelper _out;
    public LokalisierungTests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Deutsch_IstStandard_UndGibtTextUnveraendertZurueck()
    {
        Assert.Equal(Language.De, Loc.Current);
        Assert.Equal("Einstellungen", Loc.T("Einstellungen"));
        Assert.Equal("Abstand 12", Loc.F("Abstand {0}", 12));
    }

    [Fact]
    public void Englisch_UebersetztExakteTexte_Vorlagen_UndZeilen()
    {
        using var _ = Loc.Scope(Language.En);
        Assert.Equal("Settings", Loc.T("Einstellungen"));
        Assert.Equal("Language: Deutsch", Loc.T("Sprache: Deutsch"));          // Vorlage „Sprache: {0}“
        Assert.Equal("Unbekannter Satz xyz", Loc.T("Unbekannter Satz xyz"));   // unbekannt bleibt stehen
        Assert.Equal("Settings\nMap", Loc.T("Einstellungen\nKarte"));         // mehrzeilig, Zeilen einzeln bekannt
    }

    [Fact]
    public void Sprachwechsel_GiltNurImScope()
    {
        using (Loc.Scope(Language.En)) Assert.Equal(Language.En, Loc.Current);
        Assert.Equal(Language.De, Loc.Current);
    }

    [Fact]
    public void Tabellen_HabenDieselbenPlatzhalterWieDasDeutsche_UndKeineLeerenWerte()
    {
        var bad = new List<string>();
        foreach (var (de, en) in Loc.AllEntries())
        {
            if (string.IsNullOrWhiteSpace(en)) bad.Add("leer: " + de);
            else if (!Loc.Placeholders(de).SequenceEqual(Loc.Placeholders(en))) bad.Add($"Platzhalter: „{de}“ ↔ „{en}“");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(30)));
        Assert.True(Loc.EntryCount > 100, "Tabelle zu klein: " + Loc.EntryCount);
    }

    // ---- Abdeckung der Quelltexte -------------------------------------------------------------------------------------------------------

    static readonly Regex Literal = new("\\$?\"((?:[^\"\\\\\\n]|\\\\.)*)\"", RegexOptions.Compiled);
    static readonly Regex Interp = new("\\{[^{}]*\\}", RegexOptions.Compiled);

    static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "SpaceSim.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Repo-Wurzel nicht gefunden");
    }

    /// <summary>Sichtbare Anzeigetexte in Aufrufen der Oberfläche: Beschriftungen, Texte, Meldungen. Gibt den deutschen Text mit {0}-Platzhaltern zurück.</summary>
    static IEnumerable<(string Text, string Where)> UiLiterals(string root)
    {
        var scripts = Path.Combine(root, "godot", "scripts");
        // Aufrufe, deren erstes/benanntes Literal angezeigt wird
        var call = new Regex("(?:\\bText\\(|new KitButton\\(|\\bSub\\s*=|\\bDetail\\s*=|\\bToast\\(|\\bTitle\\s*=|KitWindow\\(|WrappedText\\([^,]+,|Message\\s*=|\\.Text\\s*=|ShortText\\s*=|Tip\\s*=)\\s*(\\$?\"(?:[^\"\\\\\\n]|\\\\.)*\")", RegexOptions.Compiled);
        foreach (var f in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(f);
            if (name.StartsWith("SelfTest") || name.StartsWith("UiCheck") || name.StartsWith("PhoneShots") || name.StartsWith("GfxShots") || name.StartsWith("ModelShots")) continue;
            int line = 0;
            foreach (var l in File.ReadLines(f))
            {
                line++;
                var code = l.TrimStart();
                if (code.StartsWith("//") || code.StartsWith("///")) continue;
                foreach (Match m in call.Matches(l))
                {
                    var lit = m.Groups[1].Value;
                    bool interp = lit.StartsWith('$');
                    var s = lit.TrimStart('$').Trim('"');
                    if (interp) { int n = 0; s = Interp.Replace(s, _ => "{" + n++ + "}"); }
                    if (s.Length < 2 || !Regex.IsMatch(s, "[A-Za-zÄÖÜäöüß]{2}")) continue;
                    if (s.StartsWith("res://") || s.StartsWith("user://")) continue;
                    yield return (s.Replace("\\\"", "\"").Replace("\\n", "\n"), $"{name}:{line}");
                }
            }
        }
    }

    [Fact]
    public void Abdeckung_Quelltexte_Messung()
    {
        var root = RepoRoot();
        var all = UiLiterals(root).ToList();
        var uniq = all.GroupBy(x => x.Text).ToList();
        int known = 0; var missing = new List<string>();
        using (Loc.Scope(Language.En))
        {
            foreach (var g in uniq)
            {
                string tr = Loc.T(g.Key);
                if (tr != g.Key || IsSameInBoth(g.Key)) known++; else missing.Add(g.Key + "   [" + g.First().Where + "]");
            }
        }
        double pct = 100.0 * known / Math.Max(1, uniq.Count);
        _out.WriteLine($"Abdeckung Quelltexte (Aufrufe der Oberfläche): {known}/{uniq.Count} verschiedene Texte = {pct:0.0} %");
        var report = Environment.GetEnvironmentVariable("SPACESIM_LOC_REPORT");
        if (!string.IsNullOrEmpty(report)) File.WriteAllLines(report, missing);
        // Untergrenze (Ratsche): nur anheben, nie senken
        Assert.True(pct >= MinCoverage, $"Abdeckung {pct:0.0} % unter der Untergrenze {MinCoverage} % — fehlende Texte: SPACESIM_LOC_REPORT=Datei setzen");
    }

    /// <summary>
    /// Laufzeitabdeckung: Der Selbsttest mit <c>--lang=en --loc-dump=Datei</c> schreibt alle in der Oberfläche gesehenen Texte (Zahlen als {#}). Mit
    /// <c>SPACESIM_LOC_DUMP=Datei</c> (und optional <c>SPACESIM_LOC_REPORT=Ausgabe</c>) misst dieser Test, welcher Anteil mit den heutigen Tabellen vollständig übersetzt wird.
    /// </summary>
    [Fact]
    public void Abdeckung_Laufzeitdump_Messung()
    {
        var path = Environment.GetEnvironmentVariable("SPACESIM_LOC_DUMP");
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        // Der Godot-Übersetzer reicht schon übersetzte Texte gelegentlich erneut durch: Zeilen, deren Wörter alle englische Tabellenwörter (oder Zahlen/Einheiten/Kürzel) sind, gelten als „schon englisch“.
        var english = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, en) in Loc.AllEntries()) foreach (Match m in Regex.Matches(en, "\\p{L}[\\p{L}'\\-]*")) english.Add(m.Value);
        bool AlreadyEnglish(string t) => Regex.Matches(t, "\\p{L}[\\p{L}'\\-]*").Cast<Match>().All(m => english.Contains(m.Value) || m.Value.Length <= 3);
        int total = 0, known = 0; long totalW = 0, knownW = 0; var left = new List<(int, string)>();
        foreach (var line in File.ReadLines(path))
        {
            var p = line.Split('\t', 3);
            if (p.Length < 3 || p[0] != "M") continue;
            int n = int.Parse(p[1]);
            var text = p[2].Replace("\\n", "\n");
            Loc.Probe(text.Replace("{#}", "7"), out bool ok);
            ok |= AlreadyEnglish(text);
            total++; totalW += n; if (ok) { known++; knownW += n; } else left.Add((n, text));
        }
        _out.WriteLine($"Laufzeitdump: {known}/{total} verschiedene Texte ({100.0 * known / Math.Max(1, total):0.0} %), gewichtet nach Häufigkeit {100.0 * knownW / Math.Max(1, totalW):0.0} %");
        var report = Environment.GetEnvironmentVariable("SPACESIM_LOC_REPORT");
        if (!string.IsNullOrEmpty(report)) File.WriteAllLines(report, left.OrderByDescending(x => x.Item1).Select(x => x.Item1 + "\t" + x.Item2));
    }

    /// <summary>Mindestabdeckung der verschiedenen Anzeigetexte in den Oberflächen-Aufrufen (Prozent).</summary>
    const double MinCoverage = 85.0;

    /// <summary>Texte, die in beiden Sprachen gleich sind (Eigennamen, Zeichen, Maßeinheiten) und keine Tabelleneinträge brauchen.</summary>
    static bool IsSameInBoth(string s)
    {
        var t = Interp.Replace(s, "").Trim();
        if (!Regex.IsMatch(t, "[A-Za-zÄÖÜäöüß]{3}")) return true;       // nur Zahlen/Symbole/Einheiten
        if (!t.Contains(' ') && Regex.IsMatch(t, "^[a-z0-9_:.\\-/]+$")) return true;   // Schlüssel
        return false;
    }
}
