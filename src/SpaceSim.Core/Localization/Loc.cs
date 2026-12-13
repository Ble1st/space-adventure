using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpaceSim.Core.Localization;

/// <summary>Anzeigesprache. Deutsch ist die Quellsprache und der Standard.</summary>
public enum Language { De, En }

/// <summary>
/// Übersetzer für Anzeigetexte (gettext-artig: der deutsche Text ist der Schlüssel). Reine Anzeige: kein Simulationszustand, nicht gespeichert, nicht gehasht —
/// Spielstände und <c>UniverseHash</c> sind sprachneutral. Prozessweite Einstellung <see cref="Current"/>; bei Deutsch gibt <see cref="T"/> den Text unverändert zurück.
/// <para>Tabellen: eingebettete Dateien <c>Content/lang/en.*.json</c> (je Bereich eine Datei, Objekt „deutsch“ → „englisch“). Schlüssel mit <c>{0}</c>, <c>{1}</c> …
/// sind Formatvorlagen: sie passen auf fertig zusammengesetzte Texte („Abstand 12“ ↔ „Abstand {0}“), die Platzhalter werden in der englischen Fassung wieder
/// eingesetzt (selbst übersetzt, falls sie bekannte Texte sind). So brauchen auch Texte aus dem Kern, die erst dort zusammengesetzt werden, keine Änderung der Aufrufer.</para>
/// </summary>
public static class Loc
{
	sealed class Template
	{
		public Regex Pattern = null!;
		public string English = "";
		public string German = "";
		public int Count;
	}

	static readonly Dictionary<string, string> _exact = new(StringComparer.Ordinal);
	static readonly Dictionary<char, List<Template>> _byFirst = new();
	static readonly List<Template> _leading = new();
	static readonly HashSet<string> _produced = new(StringComparer.Ordinal);
	static readonly Dictionary<string, string> _cache = new(StringComparer.Ordinal);
	static readonly HashSet<string> _misses = new(StringComparer.Ordinal);
	static readonly HashSet<string> _hits = new(StringComparer.Ordinal);
	static readonly Regex _ph = new(@"\{(\d+)\}", RegexOptions.Compiled);
	static bool _loaded;
	static Language _current = Language.De;

	/// <summary>Aktive Sprache (Standard Deutsch). Ändert nur die Anzeige.</summary>
	public static Language Current
	{
		get => _scoped ?? _current;
		set { if (_current != value) { _current = value; Version++; } }
	}

	[ThreadStatic] static Language? _scoped;

	/// <summary>Tests: Sprache nur für den aktuellen Thread setzen (parallele Tests bleiben deutsch).</summary>
	public static IDisposable Scope(Language l) { var old = _scoped; _scoped = l; return new Restore(() => _scoped = old); }
	sealed class Restore(Action a) : IDisposable { public void Dispose() => a(); }

	/// <summary>Zählt bei jedem Sprachwechsel hoch; Oberflächen bauen neu auf, wenn sie eine andere Zahl sehen.</summary>
	public static int Version { get; private set; }

	/// <summary>Prüfwerkzeug: mitschreiben, welche Texte übersetzt wurden und welche nicht (nur bei Englisch).</summary>
	public static bool Record;
	public static IReadOnlyCollection<string> Misses => _misses;
	public static IReadOnlyCollection<string> Hits => _hits;
	public static void ResetRecord() { _misses.Clear(); _hits.Clear(); }

	public static int EntryCount { get { EnsureLoaded(); return AllEntries().Count(); } }

	public static string Code(Language l) => l == Language.En ? "en" : "de";
	public static Language FromCode(string? code) => string.Equals(code?.Trim(), "en", StringComparison.OrdinalIgnoreCase) ? Language.En : Language.De;
	public static string NativeName(Language l) => l == Language.En ? "English" : "Deutsch";

	/// <summary>Übersetzt einen deutschen Text (Schlüssel) in die aktive Sprache; unbekannte Texte bleiben unverändert.</summary>
	public static string T(string german)
	{
		if (Current == Language.De || string.IsNullOrEmpty(german)) return german;
		return Translate(german);
	}

	/// <summary>Formatvorlage übersetzen und füllen: <c>Loc.F("Abstand {0} m", d)</c>. Die Vorlage ist der Schlüssel, die Argumente bleiben unübersetzt.</summary>
	public static string F(string germanTemplate, params object?[] args)
	{
		string t = Current == Language.De ? germanTemplate : Translate(germanTemplate);
		return args.Length == 0 ? t : string.Format(t, args);
	}

	/// <summary>Prüfwerkzeug: übersetzt unabhängig von der Sprache und meldet, ob der Text vollständig bekannt war.</summary>
	public static string Probe(string german, out bool known) { EnsureLoaded(); return Lookup(german, out known); }

	static string Translate(string s)
	{
		EnsureLoaded();
		if (_produced.Contains(s)) return s;   // schon übersetzt (Aufrufer reicht Ergebnisse von FitText/Wrap erneut durch)
		if (_cache.TryGetValue(s, out var c))
		{
			if (Record && HasLetters(s)) { if (ReferenceEquals(c, s) || c == s) _misses.Add(s); else _hits.Add(s); }
			return c;
		}
		string r = Lookup(s, out bool found);
		if (_cache.Count > 30000) _cache.Clear();
		_cache[s] = r;
		if (!ReferenceEquals(r, s) && r != s && !_exact.ContainsKey(r)) { if (_produced.Count > 60000) _produced.Clear(); _produced.Add(r); }
		if (Record && HasLetters(s)) { if (found) _hits.Add(s); else _misses.Add(s); }
		return r;
	}

	static bool HasLetters(string s) { foreach (var ch in s) if (char.IsLetter(ch)) return true; return false; }

	static string Lookup(string s, out bool found)
	{
		found = true;
		if (_exact.TryGetValue(s, out var e)) return e;
		// Zeilenweise: mehrzeilige Texte, deren Zeilen einzeln bekannt sind
		if (s.Contains('\n'))
		{
			var parts = s.Split('\n'); bool any = false; bool all = true;
			for (int i = 0; i < parts.Length; i++)
			{
				var tr = Lookup(parts[i], out bool f);
				if (f) { parts[i] = tr; any = true; } else if (HasLetters(parts[i])) all = false;
			}
			if (any) { found = all; return string.Join('\n', parts); }
		}
		if (s.Length > 0 && _byFirst.TryGetValue(s[0], out var cands))
			foreach (var t in cands) if (TryTemplate(t, s, out var r)) return r;
		foreach (var t in _leading) if (TryTemplate(t, s, out var r)) return r;
		var words = TranslateWords(s, out bool complete);
		if (words is not null) { found = complete; return words; }
		found = false;
		return s;
	}

	// ---- Wortschatz-Rückfall --------------------------------------------------------------------------------------------------------------
	// Zusammengesetzte Namen und kurze Zeilen („Stahlwerk Alpha · 120 m“, „Entfernung 40 m · Treffer 62 %“) brauchen keinen Eintrag je Zahlenwert: sind ALLE
	// Wörter bekannt (Wortschatz = kurze Einträge ohne Platzhalter), großgeschriebene Unbekannte (Eigennamen) oder Einheiten, wird Wort für Wort übersetzt.
	// Ein kleingeschriebenes unbekanntes Wort deutet auf einen Satz hin — dann bleibt der Text unübersetzt (und erscheint in der Fehlliste).
	static readonly Dictionary<string, string> _glossary = new(StringComparer.Ordinal);
	static readonly HashSet<string> _units = new(StringComparer.Ordinal) { "m", "s", "km", "min", "h", "Cr", "x", "mm", "px", "fps", "ms", "t", "kg", "N", "Hz", "dB", "m³", "pt" };
	static readonly Regex _tag = new(@"^(Mk)?\d+$|^[A-Z]{1,3}\d+$|^[A-Z]{2,5}$", RegexOptions.Compiled);   // Mk2, S2, Fraktionskürzel wie FNY
	static readonly Regex _word = new(@"\p{L}[\p{L}\p{Nd}'\-]*", RegexOptions.Compiled);

	static void AddGlossary(string german, string english)
	{
		if (german.Length > 40 || german.IndexOfAny(new[] { '.', ':', '!', '?', ',', ';', '„', '“', '"', '(', ')', '\n' }) >= 0) return;
		if (german.Count(c => c == ' ') > 3) return;
		_glossary[german] = english;
	}

	static string? TranslateWords(string s, out bool complete)
	{
		complete = true;
		var ms = _word.Matches(s);
		if (ms.Count == 0 || ms.Count > 14) return null;
		var sb = new StringBuilder();
		int pos = 0, i = 0; bool any = false;
		while (i < ms.Count)
		{
			var m = ms[i];
			sb.Append(s, pos, m.Index - pos);
			int used = 0; string? en = null;
			for (int k = Math.Min(4, ms.Count - i); k >= 1 && en is null; k--)
			{
				int end = ms[i + k - 1].Index + ms[i + k - 1].Length;
				var span = s.Substring(m.Index, end - m.Index);
				if (k > 1 && span.Count(c => c == ' ') != k - 1) continue;   // nur durch einzelne Leerzeichen verbundene Wörter
				if (_glossary.TryGetValue(span, out var g)) { en = g; used = k; }
			}
			if (en is not null) { sb.Append(en); any = true; pos = ms[i + used - 1].Index + ms[i + used - 1].Length; i += used; continue; }
			var w = m.Value;
			if (_units.Contains(w) || _tag.IsMatch(w)) { }
			else if (char.IsUpper(w[0]) || w.Any(char.IsDigit)) complete = false;   // Eigenname oder unbekanntes Hauptwort: bleibt stehen, Text gilt als unvollständig
			else return null;                                                        // kleingeschriebenes Unbekanntes: wohl ein Satz
			sb.Append(w); pos = m.Index + m.Length; i++;
		}
		sb.Append(s, pos, s.Length - pos);
		return any ? sb.ToString() : null;
	}

	static bool TryTemplate(Template t, string s, out string result)
	{
		var m = t.Pattern.Match(s);
		if (!m.Success) { result = s; return false; }
		result = _ph.Replace(t.English, x =>
		{
			int i = int.Parse(x.Groups[1].Value);
			if (i >= t.Count) return x.Value;
			return Lookup(m.Groups[i + 1].Value, out _);
		});
		return true;
	}

	static void EnsureLoaded()
	{
		if (_loaded) return;
		_loaded = true;
		var asm = typeof(Loc).Assembly;
		foreach (var name in asm.GetManifestResourceNames().Where(n => n.Contains(".Content.lang.en.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
		{
			using var st = asm.GetManifestResourceStream(name)!;
			using var rd = new StreamReader(st, Encoding.UTF8);
			AddJson(rd.ReadToEnd());
		}
	}

	/// <summary>Tabelle aus JSON („deutsch“ → „englisch“) hinzufügen; spätere Einträge überschreiben frühere. Für Tests und die eingebetteten Dateien.</summary>
	public static void AddJson(string json)
	{
		var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(json, new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
			?? throw new FormatException("Sprachtabelle leer");
		foreach (var (k, v) in dict) Add(k, v);
		_cache.Clear();
	}

	public static void Add(string german, string english)
	{
		if (!_ph.IsMatch(german)) { _exact[german] = english; AddGlossary(german, english); return; }
		int count = _ph.Matches(german).Select(x => int.Parse(x.Groups[1].Value)).Max() + 1;
		var sb = new StringBuilder("^");
		int pos = 0;
		foreach (Match m in _ph.Matches(german))
		{
			sb.Append(Regex.Escape(german.Substring(pos, m.Index - pos)));
			sb.Append("(.+?)");
			pos = m.Index + m.Length;
		}
		sb.Append(Regex.Escape(german.Substring(pos))).Append('$');
		var tpl = new Template { Pattern = new Regex(sb.ToString(), RegexOptions.Compiled | RegexOptions.Singleline), English = english, German = german, Count = count };
		_leading.RemoveAll(x => x.German == german);
		if (german.StartsWith('{')) _leading.Add(tpl);
		else
		{
			if (!_byFirst.TryGetValue(german[0], out var l)) _byFirst[german[0]] = l = new();
			l.RemoveAll(x => x.German == german);
			l.Add(tpl);
		}
	}

	/// <summary>Prüfung: alle Platzhalter-Nummern einer Zeichenkette (sortiert, mit Wiederholungen).</summary>
	public static List<int> Placeholders(string s) => _ph.Matches(s).Select(m => int.Parse(m.Groups[1].Value)).OrderBy(i => i).ToList();

	/// <summary>Alle geladenen Einträge (Schlüssel → Übersetzung), für Prüfungen.</summary>
	public static IEnumerable<KeyValuePair<string, string>> AllEntries()
	{
		EnsureLoaded();
		foreach (var kv in _exact) yield return kv;
		foreach (var t in _leading) yield return new(t.German, t.English);
		foreach (var l in _byFirst.Values) foreach (var t in l) yield return new(t.German, t.English);
	}
}
