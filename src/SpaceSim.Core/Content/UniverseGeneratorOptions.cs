using System.Globalization;
using System.Text;

namespace SpaceSim.Core.Content;

/// <summary>Rohstoffreichtum des Zufallsuniversums: Gürtelgröße, Erzfaktor, Nachwachsen, Gasdichte, zusätzliche Gürtel.</summary>
public enum UniverseResources { Poor = 0, Normal = 1, Rich = 2 }

/// <summary>Stärke der Banditen (0 Normal, 1 Stark, 2 Entfesselt) — wird an <see cref="UniverseGenerator.ApplyBanditLevel"/> weitergereicht.</summary>
public enum BanditStrength { Normal = 0, Strong = 1, Supercharged = 2 }

/// <summary>Voreinstellungen des Zufallsuniversums.</summary>
public enum UniversePreset { Klein, Mittel, Gross, Chaos }

/// <summary>
/// Einstellungen des Zufallsuniversums (Ausbau Punkt 18, frei einstellbar). Alle Werte sind Daten; <see cref="Issue"/> prüft sie, <see cref="ToCode"/> /
/// <see cref="FromCode"/> machen daraus einen teilbaren Weltcode (Saat + alle Werte). Kommawerte werden auf Hundertstel gerundet
/// (<see cref="Normalized"/>), damit der Weltcode dieselbe Welt ergibt.
/// </summary>
public sealed class UniverseGeneratorOptions
{
    public const int MinSectors = 8, MaxSectors = 64, DefaultSectors = 11;
    public const int MinEmpires = 2, MaxEmpires = 10, MaxJumpOnly = 4, MaxBanditFactions = 4, MaxPirateGroups = 8, MaxWormholePairs = 8;
    public const int MaxEmpireSectors = 64;
    public const float MaxUnownedShare = 0.6f;

    /// <summary>Saat der Karte — dieselbe Saat ergibt dieselbe Welt (Karte, Stationen, Schiffe) und ist zugleich der Welt-Seed.</summary>
    public ulong Seed { get; set; } = 1;
    /// <summary>Sektoren mit Toren (ohne Sprungsektoren), 8–64; Standard 11 wie die feste Karte.</summary>
    public int Sectors { get; set; } = DefaultSectors;
    /// <summary>Torlose Sprungsektoren 0–4; −1 = zufällig 1 oder 2 (Vorgabe).</summary>
    public int JumpOnly { get; set; } = -1;
    /// <summary>KI-Reiche (Staaten/Gilden), 2–10; Standard 3.</summary>
    public int Empires { get; set; } = 3;
    /// <summary>Mindestzahl Sektoren je Reich (1–64); Standard 2.</summary>
    public int EmpireSectorsMin { get; set; } = 2;
    /// <summary>Höchstzahl Sektoren je Reich (0 = unbegrenzt); was kein Reich bekommt, bleibt herrenlos.</summary>
    public int EmpireSectorsMax { get; set; }
    /// <summary>Anteil herrenloser Sektoren mit Toren (0–0,6); Standard 0,1 (≈ ein Grenzsektor bei 11).</summary>
    public float UnownedShare { get; set; } = 0.1f;
    /// <summary>Gemischte Größen: ein (ab 5 Reichen zwei) Großreich neben kleinen Staaten.</summary>
    public bool MixedSizes { get; set; }
    /// <summary>Etablierte Banditenfraktionen (Sitz und Werke, am Rand/in Sackgassen), 0–4; Standard 1.</summary>
    public int BanditFactions { get; set; } = 1;
    /// <summary>Kleine Piratengruppen (je ein Versteck mit Kaperern), 0–8; Standard 2.</summary>
    public int PirateGroups { get; set; } = 2;
    /// <summary>Stärke der Banditen (Normal / Stark / Entfesselt).</summary>
    public BanditStrength BanditLevel { get; set; } = BanditStrength.Normal;
    /// <summary>Rohstoffreichtum (arm / normal / reich).</summary>
    public UniverseResources Resources { get; set; } = UniverseResources.Normal;
    /// <summary>Ringdichte 0–1: Anteil zusätzlicher Tore (× Sektoren − 1) über den Spannbaum hinaus; Standard 0,4.</summary>
    public float RingDensity { get; set; } = 0.4f;
    /// <summary>Stabile Wurmlochpaare 0–8; −1 = Vorgabe (2, nur mit Regel <c>wormholes</c>).</summary>
    public int WormholePairs { get; set; } = -1;
    /// <summary>Schlängeligkeit 0–1: 0 = kompakter Klumpen, 1 = lange Ketten und Äste mit vielen Sackgassen.</summary>
    public float Snakiness { get; set; }
    /// <summary>KI-Angriffslust 0–1: Aggression der Persönlichkeiten und Startbeziehungen (0,3 ≈ Standardwelt, 1 = Kriege fast sicher).</summary>
    public float Aggression { get; set; } = 0.3f;

    /// <summary>Tiefe Kopie.</summary>
    public UniverseGeneratorOptions Clone() => (UniverseGeneratorOptions)MemberwiseClone();

    static float Q(float v) => MathF.Round(v * 100f) / 100f;

    /// <summary>Kopie mit Kommawerten auf Hundertstel gerundet (so liegen sie im Weltcode; der Generator rechnet immer damit).</summary>
    public UniverseGeneratorOptions Normalized()
    {
        var o = Clone();
        o.UnownedShare = Q(o.UnownedShare); o.RingDensity = Q(o.RingDensity); o.Snakiness = Q(o.Snakiness); o.Aggression = Q(o.Aggression);
        return o;
    }

    /// <summary>Herrenlose Sektoren mit Toren aus dem Anteil.</summary>
    public int UnownedCount => (int)MathF.Round(Q(UnownedShare) * Sectors);
    /// <summary>Sektoren, die die Reiche unter sich aufteilen.</summary>
    public int EmpireCells => Sectors - BanditFactions - UnownedCount;

    /// <summary>Prüft die Werte; null = gültig, sonst ein deutscher Satz mit dem Grund (für Oberfläche und Werkzeuge).</summary>
    public string? Issue()
    {
        if (Sectors < MinSectors || Sectors > MaxSectors) return $"Sektoren {Sectors} — erlaubt {MinSectors}–{MaxSectors}";
        if (JumpOnly < -1 || JumpOnly > MaxJumpOnly) return $"Sprungsektoren {JumpOnly} — erlaubt 0–{MaxJumpOnly} (−1 = zufällig 1–2)";
        if (Empires < MinEmpires || Empires > MaxEmpires) return $"Reiche {Empires} — erlaubt {MinEmpires}–{MaxEmpires}";
        if (EmpireSectorsMin < 1 || EmpireSectorsMin > MaxEmpireSectors) return $"Mindestsektoren je Reich {EmpireSectorsMin} — erlaubt 1–{MaxEmpireSectors}";
        if (EmpireSectorsMax != 0 && (EmpireSectorsMax < EmpireSectorsMin || EmpireSectorsMax > MaxEmpireSectors)) return $"Höchstsektoren je Reich {EmpireSectorsMax} — 0 (unbegrenzt) oder {EmpireSectorsMin}–{MaxEmpireSectors}";
        if (!float.IsFinite(UnownedShare) || UnownedShare < 0f || UnownedShare > MaxUnownedShare) return $"Herrenloser Anteil {UnownedShare:0.00} — erlaubt 0–{MaxUnownedShare:0.0}";
        if (BanditFactions < 0 || BanditFactions > MaxBanditFactions) return $"Banditenfraktionen {BanditFactions} — erlaubt 0–{MaxBanditFactions}";
        if (PirateGroups < 0 || PirateGroups > MaxPirateGroups) return $"Piratengruppen {PirateGroups} — erlaubt 0–{MaxPirateGroups}";
        if (!Enum.IsDefined(BanditLevel)) return "Banditenstärke unbekannt";
        if (!Enum.IsDefined(Resources)) return "Rohstoffreichtum unbekannt";
        if (!float.IsFinite(RingDensity) || RingDensity < 0f || RingDensity > 1f) return "Ringdichte — erlaubt 0–1";
        if (WormholePairs < -1 || WormholePairs > MaxWormholePairs) return $"Wurmlochpaare {WormholePairs} — erlaubt 0–{MaxWormholePairs} (−1 = Vorgabe)";
        if (!float.IsFinite(Snakiness) || Snakiness < 0f || Snakiness > 1f) return "Schlängeligkeit — erlaubt 0–1";
        if (!float.IsFinite(Aggression) || Aggression < 0f || Aggression > 1f) return "Angriffslust — erlaubt 0–1";
        int cells = EmpireCells;
        if (cells < Math.Max(5, Empires * EmpireSectorsMin))
            return $"Zu wenige Sektoren für die Reiche: {cells} bleiben nach {BanditFactions} Banditen- und {UnownedCount} herrenlosen Sektoren, nötig {Math.Max(5, Empires * EmpireSectorsMin)} ({Empires} Reiche × mindestens {EmpireSectorsMin}, wenigstens 5)";
        return null;
    }

    /// <summary>Voreinstellung mit Saat.</summary>
    public static UniverseGeneratorOptions Preset(UniversePreset p, ulong seed = 1) => p switch
    {
        UniversePreset.Klein => new() { Seed = seed, Sectors = 9, JumpOnly = 1, Empires = 2, EmpireSectorsMin = 2, UnownedShare = 0.12f, BanditFactions = 1, PirateGroups = 1, RingDensity = 0.45f, WormholePairs = 1, Aggression = 0.25f },
        UniversePreset.Mittel => new() { Seed = seed, Sectors = 16, JumpOnly = 2, Empires = 4, EmpireSectorsMin = 2, UnownedShare = 0.12f, BanditFactions = 1, PirateGroups = 2, RingDensity = 0.4f, WormholePairs = 2, Snakiness = 0.2f, Aggression = 0.3f },
        UniversePreset.Gross => new() { Seed = seed, Sectors = 32, JumpOnly = 3, Empires = 6, EmpireSectorsMin = 3, UnownedShare = 0.12f, MixedSizes = true, BanditFactions = 2, PirateGroups = 4, RingDensity = 0.35f, WormholePairs = 3, Snakiness = 0.3f, Aggression = 0.35f },
        UniversePreset.Chaos => new() { Seed = seed, Sectors = 48, JumpOnly = 4, Empires = 8, EmpireSectorsMin = 2, UnownedShare = 0.2f, MixedSizes = true, BanditFactions = 4, PirateGroups = 6, BanditLevel = BanditStrength.Supercharged, Resources = UniverseResources.Rich, RingDensity = 0.25f, WormholePairs = 6, Snakiness = 0.7f, Aggression = 0.85f },
        _ => throw new ArgumentOutOfRangeException(nameof(p)),
    };

    /// <summary>Voreinstellung nach Namen (klein, mittel, gross/groß, chaos; Groß-/Kleinschreibung egal).</summary>
    public static bool TryPreset(string name, out UniversePreset p)
    {
        switch (name.Trim().ToLowerInvariant())
        {
            case "klein": case "small": p = UniversePreset.Klein; return true;
            case "mittel": case "medium": p = UniversePreset.Mittel; return true;
            case "gross": case "groß": case "large": p = UniversePreset.Gross; return true;
            case "chaos": p = UniversePreset.Chaos; return true;
        }
        p = default; return false;
    }

    /// <summary>Namen der einzelnen Werte für <see cref="Set"/> (Kommandozeilen der Werkzeuge: <c>--name wert</c>).</summary>
    public static readonly IReadOnlyList<string> OptionNames = new[]
    {
        "sectors", "jumponly", "empires", "empiremin", "empiremax", "unowned", "mixedsizes", "banditfactions", "pirategroups", "banditlevel", "resources",
        "rings", "wormholepairs", "snake", "aggression",
    };

    /// <summary>Setzt einen Wert nach Namen (siehe <see cref="OptionNames"/>); wirft <see cref="WorldFormatException"/> bei unbekanntem Namen oder Wert.</summary>
    public void Set(string name, string value)
    {
        var inv = CultureInfo.InvariantCulture;
        int I() => int.TryParse(value, NumberStyles.Integer, inv, out var v) ? v : throw new WorldFormatException($"Zufallsuniversum: {name} erwartet eine Zahl, nicht '{value}'");
        float F() => float.TryParse(value, NumberStyles.Float, inv, out var v) ? v : throw new WorldFormatException($"Zufallsuniversum: {name} erwartet eine Kommazahl, nicht '{value}'");
        bool B() => value.ToLowerInvariant() switch
        {
            "on" or "an" or "1" or "true" or "ja" => true, "off" or "aus" or "0" or "false" or "nein" => false,
            _ => throw new WorldFormatException($"Zufallsuniversum: {name} erwartet on/off, nicht '{value}'"),
        };
        switch (name.ToLowerInvariant())
        {
            case "sectors": Sectors = I(); break;
            case "jumponly": JumpOnly = value is "random" or "zufall" ? -1 : I(); break;
            case "empires": Empires = I(); break;
            case "empiremin": EmpireSectorsMin = I(); break;
            case "empiremax": EmpireSectorsMax = I(); break;
            case "unowned": UnownedShare = F(); break;
            case "mixedsizes": MixedSizes = B(); break;
            case "banditfactions": BanditFactions = I(); break;
            case "pirategroups": PirateGroups = I(); break;
            case "banditlevel":
                BanditLevel = value.ToLowerInvariant() switch
                {
                    "0" or "normal" => BanditStrength.Normal, "1" or "stark" or "strong" => BanditStrength.Strong,
                    "2" or "super" or "supercharged" or "entfesselt" => BanditStrength.Supercharged,
                    _ => throw new WorldFormatException($"Zufallsuniversum: banditlevel normal|stark|super, nicht '{value}'"),
                };
                break;
            case "resources":
                Resources = value.ToLowerInvariant() switch
                {
                    "0" or "arm" or "poor" => UniverseResources.Poor, "1" or "normal" => UniverseResources.Normal, "2" or "reich" or "rich" => UniverseResources.Rich,
                    _ => throw new WorldFormatException($"Zufallsuniversum: resources arm|normal|reich, nicht '{value}'"),
                };
                break;
            case "rings": RingDensity = F(); break;
            case "wormholepairs": WormholePairs = I(); break;
            case "snake": Snakiness = F(); break;
            case "aggression": Aggression = F(); break;
            default: throw new WorldFormatException($"Zufallsuniversum: unbekannte Einstellung '{name}'");
        }
    }

    /// <summary>
    /// Einstellungen aus Werkzeug-Argumenten (Schlüssel ohne „--“): <c>worldcode</c>, dann <c>preset</c> (behält die Saat des Codes), dann
    /// <c>randomworld</c> (Saat), dann die Einzelwerte aus <see cref="OptionNames"/>. null = kein Zufallsuniversum verlangt (weder randomworld noch
    /// worldcode noch preset). Wirft <see cref="WorldFormatException"/> bei ungültigen Werten.
    /// </summary>
    public static UniverseGeneratorOptions? FromArgs(IReadOnlyDictionary<string, string> a)
    {
        UniverseGeneratorOptions? o = null;
        if (a.TryGetValue("worldcode", out var code)) o = FromCode(code);
        if (a.TryGetValue("preset", out var pn))
        {
            if (!TryPreset(pn, out var p)) throw new WorldFormatException($"Zufallsuniversum: unbekannte Voreinstellung '{pn}' (klein, mittel, gross, chaos)");
            o = Preset(p, o?.Seed ?? 1);
        }
        if (a.TryGetValue("randomworld", out var seed))
        {
            o ??= new UniverseGeneratorOptions();
            o.Seed = ulong.TryParse(seed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv) ? sv : throw new WorldFormatException($"Zufallsuniversum: Saat '{seed}' ist keine Zahl");
        }
        if (o is null) return null;
        foreach (var n in OptionNames) if (a.TryGetValue(n, out var v)) o.Set(n, v);
        if (o.Issue() is { } iss) throw new WorldFormatException("Zufallsuniversum: " + iss);
        return o;
    }

    /// <summary>Eine Zeile mit allen Werten (Balance-Werkzeug, Protokolle).</summary>
    public string Describe()
    {
        var inv = CultureInfo.InvariantCulture;
        string lvl = BanditLevel switch { BanditStrength.Strong => "stark", BanditStrength.Supercharged => "entfesselt", _ => "normal" };
        string res = Resources switch { UniverseResources.Poor => "arm", UniverseResources.Rich => "reich", _ => "normal" };
        return string.Create(inv,
            $"Saat {Seed}, {Sectors} Sektoren, Sprungsektoren {(JumpOnly < 0 ? "zufällig" : JumpOnly.ToString(inv))}, {Empires} Reiche ({EmpireSectorsMin}–{(EmpireSectorsMax == 0 ? "∞" : EmpireSectorsMax.ToString(inv))} Sektoren{(MixedSizes ? ", gemischt" : "")}), " +
            $"herrenlos {UnownedShare:0.00}, Banditen {BanditFactions} ({lvl}), Piratengruppen {PirateGroups}, Rohstoffe {res}, Ringe {RingDensity:0.00}, " +
            $"Wurmlochpaare {(WormholePairs < 0 ? "Vorgabe" : WormholePairs.ToString(inv))}, Schlange {Snakiness:0.00}, Angriffslust {Aggression:0.00} · Code {ToCode()}");
    }

    // ─── Weltcode: Version, Saat und alle Werte als Base32 (Crockford) mit Prüfsumme ───

    /// <summary>Aktuelle Version des Weltcodes.</summary>
    public const byte CodeVersion = 1;
    const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    static byte Pct(float v) => (byte)Math.Clamp((int)MathF.Round(v * 100f), 0, 255);

    /// <summary>Teilbarer Weltcode (Großbuchstaben/Ziffern in Vierergruppen, z. B. „1A2B-…“): Version, Saat, alle Einstellungen, Prüfsumme.</summary>
    public string ToCode()
    {
        var b = new List<byte> { CodeVersion };
        ulong s = Seed;
        do { byte x = (byte)(s & 0x7F); s >>= 7; b.Add((byte)(x | (s != 0 ? 0x80 : 0))); } while (s != 0);
        b.Add((byte)Sectors); b.Add((byte)(JumpOnly + 1)); b.Add((byte)Empires); b.Add((byte)EmpireSectorsMin); b.Add((byte)EmpireSectorsMax);
        b.Add(Pct(UnownedShare)); b.Add((byte)(MixedSizes ? 1 : 0)); b.Add((byte)BanditFactions); b.Add((byte)PirateGroups); b.Add((byte)BanditLevel);
        b.Add((byte)Resources); b.Add(Pct(RingDensity)); b.Add((byte)(WormholePairs + 1)); b.Add(Pct(Snakiness)); b.Add(Pct(Aggression));
        b.Add(Checksum(b));
        var raw = Base32(b);
        var sb = new StringBuilder();
        for (int i = 0; i < raw.Length; i++) { if (i > 0 && i % 4 == 0) sb.Append('-'); sb.Append(raw[i]); }
        return sb.ToString();
    }

    /// <summary>Liest einen Weltcode; wirft <see cref="WorldFormatException"/> mit klarem Grund (Zeichen, Länge, Prüfsumme, Version, Werte).</summary>
    public static UniverseGeneratorOptions FromCode(string code) =>
        TryFromCode(code, out var o, out var err) ? o! : throw new WorldFormatException(err!);

    /// <summary>Wie <see cref="FromCode"/> ohne Ausnahme: false und ein deutscher Grund bei Fehlern.</summary>
    public static bool TryFromCode(string? code, out UniverseGeneratorOptions? options, out string? error)
    {
        options = null; error = null;
        if (string.IsNullOrWhiteSpace(code)) { error = "Weltcode ist leer"; return false; }
        var bits = new List<byte>();
        int acc = 0, n = 0;
        foreach (var ch0 in code.Trim())
        {
            if (ch0 is '-' or ' ' or '_') continue;
            char ch = char.ToUpperInvariant(ch0) switch { 'O' => '0', 'I' or 'L' => '1', var c => c };
            int v = Alphabet.IndexOf(ch);
            if (v < 0) { error = $"Weltcode: ungültiges Zeichen '{ch0}'"; return false; }
            acc = (acc << 5) | v; n += 5;
            if (n >= 8) { n -= 8; bits.Add((byte)((acc >> n) & 0xFF)); acc &= (1 << n) - 1; }
        }
        if (bits.Count < 3) { error = "Weltcode zu kurz"; return false; }
        if (bits[0] != CodeVersion) { error = $"Weltcode: Version {bits[0]} wird nicht unterstützt (erwartet {CodeVersion})"; return false; }
        // Prüfsumme: letztes Byte des Nutzteils — die Länge folgt aus der Saat (Varint) + 15 feste Bytes
        int p = 1; ulong seed = 0; int shift = 0;
        while (true)
        {
            if (p >= bits.Count || shift > 63) { error = "Weltcode zu kurz (Saat unvollständig)"; return false; }
            byte x = bits[p++];
            seed |= (ulong)(x & 0x7F) << shift; shift += 7;
            if ((x & 0x80) == 0) break;
        }
        const int Fixed = 15;
        if (bits.Count < p + Fixed + 1) { error = "Weltcode zu kurz (Werte fehlen)"; return false; }
        if (bits.Skip(p + Fixed + 1).Any(x => x != 0)) { error = "Weltcode zu lang"; return false; }
        if (Checksum(bits.Take(p + Fixed)) != bits[p + Fixed]) { error = "Weltcode: Prüfsumme falsch (Tippfehler?)"; return false; }
        var o = new UniverseGeneratorOptions
        {
            Seed = seed, Sectors = bits[p], JumpOnly = bits[p + 1] - 1, Empires = bits[p + 2], EmpireSectorsMin = bits[p + 3], EmpireSectorsMax = bits[p + 4],
            UnownedShare = bits[p + 5] / 100f, MixedSizes = bits[p + 6] != 0, BanditFactions = bits[p + 7], PirateGroups = bits[p + 8],
            BanditLevel = (BanditStrength)bits[p + 9], Resources = (UniverseResources)bits[p + 10], RingDensity = bits[p + 11] / 100f,
            WormholePairs = bits[p + 12] - 1, Snakiness = bits[p + 13] / 100f, Aggression = bits[p + 14] / 100f,
        };
        if (bits[p + 6] > 1) { error = "Weltcode: ungültiger Wert (gemischte Größen)"; return false; }
        if (o.Issue() is { } iss) { error = "Weltcode: " + iss; return false; }
        options = o;
        return true;
    }

    static byte Checksum(IEnumerable<byte> data)
    {
        // CRC-8 (Polynom 0x07): erkennt jeden Einzelfehler und vertauschte Nachbarzeichen
        byte crc = 0;
        foreach (var d in data)
        {
            crc ^= d;
            for (int i = 0; i < 8; i++) crc = (byte)((crc & 0x80) != 0 ? (crc << 1) ^ 0x07 : crc << 1);
        }
        return crc;
    }

    static string Base32(List<byte> data)
    {
        var sb = new StringBuilder();
        int acc = 0, n = 0;
        foreach (var d in data)
        {
            acc = (acc << 8) | d; n += 8;
            while (n >= 5) { n -= 5; sb.Append(Alphabet[(acc >> n) & 31]); }
            acc &= (1 << n) - 1;
        }
        if (n > 0) sb.Append(Alphabet[(acc << (5 - n)) & 31]);
        return sb.ToString();
    }
}
