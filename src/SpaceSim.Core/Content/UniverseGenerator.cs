using SpaceSim.Core.Model;

namespace SpaceSim.Core.Content;

/// <summary>
/// Ausbau Punkt 18 (docs/ZUFALLSKARTE.md): Zufallsuniversum. Erzeugt aus Saat und Einstellungen (<see cref="UniverseGeneratorOptions"/>) eine
/// Weltbeschreibung (<see cref="WorldDef"/>), die über den normalen <see cref="WorldBuilder.Build"/> läuft — alle Regeln, Schalter und Prüfungen gelten
/// unverändert. Waren, Module, Schiffsklassen und -modelle, Stationstypen, Forschung und Regeln kommen aus der Standardwelt; erzeugt werden die Geografie
/// (Raster bis 64 Sektoren, kompakt bis schlangenförmig, Maßstäbe, Tore mit Ringen und Hauptrouten-Spannbaum, Sackgassen, Wurmlöcher, Sprungsektoren,
/// Sonnen, Himmel, Nebel, Gasfelder, Gürtel), 2–10 KI-Reiche mit Persönlichkeit und Startbeziehungen, 0–4 Banditenfraktionen, 0–8 Piratengruppen, die
/// Besitzverhältnisse und die Verteilung und Lage aller Stationen und Gründerschiffe.
/// <para>
/// Wirtschaftsprofile: die Wirtschaftsstationen der Standardwelt sind je Sektor gebündelt (z. B. Erzhütten am Gürtel, Kolonie mit Farm am Planeten) — diese
/// Bündel („Vorlagen“) wandern als Ganzes auf Reichssektoren; bei weniger Sektoren werden Vorlagen zusammengelegt, bei mehr ganze Sätze verdoppelt. Jedes
/// Reich bekommt möglichst verschiedene Vorlagen (zuerst eine Werft), so bleibt die Kette weltweit vollständig und jedes Gebiet hat eine eigene Wirtschaft.
/// </para>
/// Rein, kein Datei-Zugriff, kein <c>System.Random</c>: aller Zufall aus zwei <see cref="DeterministicRng"/> der Saat — einer für den Aufbau (Raster,
/// Besitz, Vorlagen, Namen), einer für die Lage im Sektor. So braucht die Vorschau (<see cref="Preview(UniverseGeneratorOptions)"/>) keine Lageberechnung.
/// </summary>
public static class UniverseGenerator
{
    public const int MinSectors = UniverseGeneratorOptions.MinSectors, MaxSectors = UniverseGeneratorOptions.MaxSectors, DefaultSectors = UniverseGeneratorOptions.DefaultSectors;

    /// <summary>
    /// Banditenstärke (0 Normal, 1 Stark, 2 Entfesselt) auf die Regeln anwenden. Ist ein Haken gesetzt (z. B. <c>BanditSurge.ApplyLevel</c> aus den
    /// Entfesselt-Regeln der Simulation), entscheidet er allein; sonst hebt die Ersatzregel nur vorhandene Banditenwerte an (Flottengröße, Kaperer,
    /// Ausdehnung). Stufe 0 ändert nichts.
    /// </summary>
    public static Action<EconomyRules, int>? BanditLevelHook { get; set; }

    /// <summary>Wendet die Banditenstärke an (siehe <see cref="BanditLevelHook"/>).</summary>
    public static void ApplyBanditLevel(EconomyRules r, int level)
    {
        if (level <= 0) return;
        if (BanditLevelHook is { } hook) { hook(r, level); return; } // Haken für Messungen/Tests: ersetzt beides
        r.BanditMaxRaiderUnits += level;
        r.BanditWarships += level;
        r.MaxRaiderUnitsPerActor += 0.5f * level;
        r.BanditRebuildCooldownTicks = Math.Max(600, r.BanditRebuildCooldownTicks / (1 + level));
        r.BanditExpansionAfterTicks /= 1 + level;
        // Entfesselt-Regeln der Simulation (Banditenfonds, Ausdehnung, Raubzüge, Fusionen) zusätzlich zu den Grundwerten.
        Simulation.BanditSurge.ApplyLevel(r, level);
    }

    /// <summary>Baut ein Zufallsuniversum direkt (Saat = Welt-Seed); <paramref name="startOption"/> wie bei <see cref="WorldBuilder.Build"/>.</summary>
    public static Universe Build(UniverseGeneratorOptions o, string? startOption = null) => WorldBuilder.Build(Generate(o), null, startOption);

    /// <summary>Kurzform: Saat und Sektorzahl.</summary>
    public static WorldDef Generate(ulong seed, int sectors = DefaultSectors) => Generate(new UniverseGeneratorOptions { Seed = seed, Sectors = sectors });

    /// <summary>Erzeugt die Weltbeschreibung aus der eingebetteten Standardwelt (Inhalte) und der Saat (Geografie).</summary>
    public static WorldDef Generate(UniverseGeneratorOptions o) => Generate(o, WorldBuilder.DefaultWorldJson());

    /// <summary>Wie <see cref="Generate(UniverseGeneratorOptions)"/> mit einer eigenen Inhaltsquelle (JSON einer Welt im Format der Standardwelt).</summary>
    public static WorldDef Generate(UniverseGeneratorOptions o, string baseJson)
    {
        var g = Prepare(o, baseJson);
        g.RunGeometry();
        return g.Def;
    }

    /// <summary>Vorschau ohne Lageberechnung und ohne Simulation (Karte zum Zeichnen vor dem Start); gleiche Saat und Werte ergeben dieselbe Welt wie <see cref="Generate(UniverseGeneratorOptions)"/>.</summary>
    public static UniversePreview Preview(UniverseGeneratorOptions o) => Preview(o, WorldBuilder.DefaultWorldJson());

    /// <summary>Wie <see cref="Preview(UniverseGeneratorOptions)"/> mit eigener Inhaltsquelle.</summary>
    public static UniversePreview Preview(UniverseGeneratorOptions o, string baseJson) => Prepare(o, baseJson).ToPreview();

    static Gen Prepare(UniverseGeneratorOptions o0, string baseJson)
    {
        var o = o0.Normalized();
        if (o.Issue() is { } issue) throw new WorldFormatException("Zufallsuniversum: " + issue);
        var g = new Gen(WorldBuilder.Parse(baseJson), o);
        g.RunStructure();
        return g;
    }

    // ─────────────────────────────────────────────────────────────────────────────

    sealed class Tpl
    {
        public string Origin = "";
        public List<StationDef> Stations = new();
        public List<FieldDef> Fields = new();
        public PlanetDef? Planet;
        public bool Nebula;
        public List<GasFieldDef> Gas = new();
        public int Asteroids = 25;
        public List<ShipGroupDef> Groups = new();
        public int EconCount;
        /// <summary>Maßstab des Herkunftssektors der Standardwelt (0 = unbekannt); Wirtschaftssektoren erben ihn (Export auf großen Karten).</summary>
        public float Scale;

        public Tpl Copy(string suffix) => new()
        {
            Origin = Origin + suffix, Stations = Stations.Select(Clone).ToList(), Fields = Fields.Select(Clone).ToList(), Planet = Planet, Nebula = Nebula,
            Gas = Gas.Select(Clone).ToList(), Asteroids = Asteroids, Groups = Groups.Select(Clone).ToList(), EconCount = EconCount, Scale = Scale,
        };
        public string BaseOrigin => Origin.TrimEnd('*');
        public bool HasYard => Stations.Any(s => s.Type == "shipyard");
    }

    sealed class Cell
    {
        public int X, Y;
        public int Id;               // Sektor-Id
        public List<Cell> Links = new();   // Tor-Nachbarn
        public bool JumpOnly;
        public Tpl? Tpl;
        public int Owner;            // Fraktions-Id, 0 = herrenlos
        public string Role = "";     // econ, frontier, bandit, jump
        public bool Capital, Hideout, BanditSeat;
        public float Scale;
        public string Name = "";
        public List<(StationDef St, bool Far)> Pending = new();
        // Platzierung (Grundmaßstab)
        public List<(Vec2 P, float R)> Blocks = new();
        public List<Vec2> Ends = new();   // Tor- und Wurmlochenden
        public SectorDef Def = new();
    }

    /// <summary>Zuschlag auf die Schürfergrenze großer Karten: 1 bis 20 Tor-Sektoren, linear bis 1,5 bei 60 und mehr.</summary>
    public static float MinerTripFactor(int gatedSectors) => 1f + 0.5f * Math.Clamp((gatedSectors - 20) / 40f, 0f, 1f);

    static readonly string[] SectorNames =
    {
        "Alpha", "Beta", "Gamma", "Delta", "Epsilon", "Zeta", "Theta", "Kappa", "Lambda", "Sigma", "Tau", "Omega", "Borealis", "Vesta",
        "Hephaistos", "Aurelia", "Nebelmark", "Kalypso", "Orion", "Cygnus", "Lyra", "Draco", "Vega", "Rigel", "Altair", "Kastor", "Pollux",
        "Antares", "Ceres", "Juno", "Pallas", "Thule", "Arkadia", "Hyperion", "Rhea", "Phoebe", "Atlas", "Mira", "Deneb", "Sirius",
        "Andromeda", "Perseus", "Kassiopeia", "Pegasus", "Aquila", "Fornax", "Carina", "Vela", "Puppis", "Hydra", "Lupus", "Ara", "Pavo",
        "Tucana", "Grus", "Phoenix", "Eridanus", "Orcus", "Ixion", "Varuna", "Quaoar", "Sedna", "Makemake", "Haumea", "Eris", "Titan",
        "Oberon", "Triton", "Nereide", "Proteus", "Larissa", "Galatea", "Despina", "Thalia", "Kallisto", "Ganymed", "Europa", "Io",
    };
    static readonly string[] JumpNames = { "Leere", "Ödnis", "Stille", "Weite", "Schatten", "Ferne", "Kluft", "Tiefe" };
    static readonly string[] PlanetNames =
    {
        "Korvan", "Thalassa", "Elysion", "Tethys", "Nerea", "Okeanos", "Selva", "Halkyon", "Pyrene", "Ilios", "Damara", "Veridia", "Marisol", "Aerith",
        "Kalmar", "Sorrell", "Brisa", "Aldora", "Tirsa", "Melos", "Kyra", "Ondine", "Saphira", "Terrane", "Nova Hesper", "Valdis", "Ostara", "Lumen",
        "Cerulea", "Drakon", "Ysolde", "Arvon", "Fennor", "Galen", "Hesperia", "Irkut", "Jorvik", "Kelpa", "Liora", "Morva",
    };
    static readonly string[] PlanetSkies = { "desert_planet", "earthlike_planet", "ice_planet", "earthlike_planet_close" };
    static readonly (string Kind, string Color)[] StarKinds = { ("white", "#f5f3ea"), ("blue", "#a8c8ff"), ("red", "#ff6b4a") };

    sealed class Gen
    {
        public readonly WorldDef Def;
        readonly WorldDef _d;
        readonly UniverseGeneratorOptions _o;
        readonly DeterministicRng _rng;   // Aufbau: Raster, Rollen, Besitz, Vorlagen, Namen
        readonly DeterministicRng _geo;   // Lage im Sektor: Tore, Gürtel, Stationen, Sonnen, Himmel
        readonly Dictionary<string, StationTypeDef> _types;
        readonly Dictionary<string, StationDef> _proto = new();
        readonly List<Tpl> _econ = new();
        Tpl? _bandit, _frontier, _jump;
        readonly List<(StationDef St, List<ShipGroupDef> Groups, ActorDef Actor)> _hideoutProtos = new();
        ShipGroupDef? _builderProto, _policeProto;
        FactionDef? _outlawProto;
        readonly List<FactionDef> _empireProtos = new();
        readonly List<Cell> _cells = new();
        readonly List<Cell> _jumpCells = new();
        readonly List<(Cell A, Cell B, bool Main)> _links = new();
        readonly List<(Cell A, Cell B)> _wormholes = new();
        readonly Dictionary<int, Cell> _capital = new();
        readonly List<int> _empireIds = new();
        readonly List<int> _banditIds = new();
        readonly List<Cell> _banditCells = new();
        readonly List<Cell> _econCells = new();
        readonly List<Cell> _frontierCells = new();
        readonly List<ShipGroupDef> _ships = new();
        readonly List<(string Key, Cell Cell)> _pirates = new();
        int _defaultEcon;
        readonly List<string> _baseStationTypes = new();
        int _nextStation = 1;
        Cell _hub = null!;

        public Gen(WorldDef d, UniverseGeneratorOptions o)
        {
            Def = _d = d; _o = o;
            _rng = new DeterministicRng(o.Seed * 0x9E3779B97F4A7C15UL ^ 0x5EC7_0A1EUL);
            _geo = new DeterministicRng(o.Seed * 0xC2B2AE3D27D4EB4FUL ^ 0x6E0_57A7EUL);
            _types = d.StationTypes.ToDictionary(t => t.Key, StringComparer.Ordinal);
        }

        bool IsEcon(string type) => _types.TryGetValue(type, out var t) && t.Government is null && !t.Hideout;

        int Next(int n) => _rng.NextInt(n);
        float Range(float a, float b) => _rng.Range(a, b);
        float GRange(float a, float b) => _geo.Range(a, b);
        void Shuffle<T>(List<T> list) { for (int i = list.Count - 1; i > 0; i--) { int j = Next(i + 1); (list[i], list[j]) = (list[j], list[i]); } }

        /// <summary>Aufbau ohne Lage: Raster, Tore, Rollen, Fraktionen, Vorlagen, Sektoren, Stationsverteilung, Schiffe, Spieler, Regeln.</summary>
        public void RunStructure()
        {
            ExtractTemplates();
            BuildGrid();
            BuildLinks();
            AssignRoles();
            BuildFactions();
            FixTemplateCount();
            AssignTemplates();
            ArrangeTemplates();
            BalanceChain();
            EnsureOres();
            BuildSectors();
            ChooseWormholes();
            AssignStations();
            BuildShips();
            BuildPlayer();
            AdjustRules();
        }

        /// <summary>Lage aller Dinge im Sektor (nur für die echte Welt, nicht die Vorschau).</summary>
        public void RunGeometry() => PlaceAll();

        // ─── Vorlagen aus der Standardwelt ───
        void ExtractTemplates()
        {
            var gated = new HashSet<int>();
            foreach (var l in _d.Gates) { gated.Add(l.A.Sector); gated.Add(l.B.Sector); }
            var outlawFactions = _d.Factions.Where(f => string.Equals(f.Kind, "outlaw", StringComparison.OrdinalIgnoreCase)).Select(f => f.Id).ToHashSet();
            _outlawProto = _d.Factions.Where(f => outlawFactions.Contains(f.Id)).OrderBy(f => f.Id).FirstOrDefault();
            _empireProtos.AddRange(_d.Factions.Where(f => !outlawFactions.Contains(f.Id)).OrderBy(f => f.Id));
            var bySector = new Dictionary<int, Tpl>();
            var hideouts = new Dictionary<string, (StationDef St, List<ShipGroupDef> Groups)>(StringComparer.Ordinal);
            foreach (var s in _d.Sectors)
            {
                foreach (var st in s.Stations) if (!_proto.ContainsKey(st.Type)) _proto[st.Type] = st;
                var t = new Tpl
                {
                    Origin = s.Name, Fields = s.Fields.Select(Clone).ToList(), Planet = s.Planet, Nebula = s.Nebula, Scale = s.Scale,
                    Gas = s.GasFields.Select(Clone).ToList(), Asteroids = s.Asteroids,
                };
                bySector[s.Id] = t;
                foreach (var st in s.Stations)
                    if (st.Owner is { Length: > 0 } ok && _types.TryGetValue(st.Type, out var ht) && ht.Hideout)
                    { if (!hideouts.ContainsKey(ok)) hideouts[ok] = (Clone(st), new List<ShipGroupDef>()); }
                if (!gated.Contains(s.Id)) { _jump ??= t; continue; }
                if (outlawFactions.Contains(s.Owner))
                {
                    t.Stations = s.Stations.Where(x => !(x.Owner is { Length: > 0 } && _types.TryGetValue(x.Type, out var tt) && tt.Hideout)).Select(Clone).ToList();
                    t.EconCount = t.Stations.Count(x => IsEcon(x.Type));
                    _bandit ??= t;
                    continue;
                }
                foreach (var st in s.Stations)
                    if (IsEcon(st.Type) && !(st.Owner is { Length: > 0 })) t.Stations.Add(Clone(st));
                t.EconCount = t.Stations.Count;
                if (s.Owner == 0) { _frontier ??= t; continue; }
                _econ.Add(t);
            }
            _defaultEcon = _d.Sectors.SelectMany(s => s.Stations).Count(st => IsEcon(st.Type));
            _baseStationTypes.AddRange(_d.Sectors.SelectMany(s => s.Stations).Where(st => IsEcon(st.Type)).Select(st => st.Type));
            // Schiffsgruppen zuordnen
            foreach (var gdef in _d.Ships)
            {
                var c = Clone(gdef);
                string owner = (c.Owner ?? "faction").ToLowerInvariant();
                if (owner == "free") { if (bySector.TryGetValue(c.Sector, out var t)) t.Groups.Add(c); }
                else if (owner == "faction")
                {
                    if (outlawFactions.Contains(c.Faction)) _bandit?.Groups.Add(c);
                    else if (c.Role == "builder") _builderProto ??= c;
                    else if (c.Role == "police") _policeProto ??= c;
                }
                else if (hideouts.TryGetValue(c.Owner!, out var h)) h.Groups.Add(c);
            }
            foreach (var ad in _d.Actors)
                if (hideouts.TryGetValue(ad.Key, out var h)) _hideoutProtos.Add((h.St, h.Groups, ad));
            _frontier ??= new Tpl { Origin = "Grenze", Fields = new() { new FieldDef { Class = "rare_rock", Belt = 12, Respawn = 90 }, new FieldDef { Class = "ice_rock", Belt = 12, Respawn = 90 } }, Asteroids = 35 };
            _jump ??= new Tpl { Origin = "Sprung", Fields = new() { new FieldDef { Class = "rare_rock", Belt = 16, Respawn = 70 }, new FieldDef { Class = "metal_rock", Belt = 14, Respawn = 80 } }, Nebula = true, Asteroids = 30 };
            if (_econ.Count == 0) throw new WorldFormatException("Zufallsuniversum: die Inhaltsquelle hat keine Wirtschaftssektoren");
            if (_empireProtos.Count == 0) throw new WorldFormatException("Zufallsuniversum: die Inhaltsquelle hat keine Fraktion");
        }

        // ─── Raster ───
        void BuildGrid()
        {
            int n = _o.Sectors;
            float s = _o.Snakiness;
            var taken = new Dictionary<(int, int), Cell>();
            var first = new Cell { X = 0, Y = 0 };
            _cells.Add(first); taken[(0, 0)] = first;
            var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            // Rahmen: kompakt höchstens ⌈√N⌉+1, mit Schlängeligkeit weiter (lange Ketten)
            int box = (int)MathF.Ceiling(MathF.Sqrt(n) * (1f + 2.5f * s)) + 1;
            int minX = 0, maxX = 0, minY = 0, maxY = 0;
            var cand = new Dictionary<(int, int), int>();
            var order = new List<(int, int)>();
            while (_cells.Count < n)
            {
                // Kandidaten: freie Nachbarfelder; kompakt bevorzugt Felder mit vielen Nachbarn (Ringe), schlängelnd Felder an Spitzen (Ketten, Äste)
                cand.Clear(); order.Clear();
                foreach (var c in _cells)
                {
                    int cDeg = 0;
                    foreach (var (dx, dy) in dirs) if (taken.ContainsKey((c.X + dx, c.Y + dy))) cDeg++;
                    foreach (var (dx, dy) in dirs)
                    {
                        var p = (c.X + dx, c.Y + dy);
                        if (taken.ContainsKey(p) || cand.ContainsKey(p)) continue;
                        int w2 = Math.Max(maxX, p.Item1) - Math.Min(minX, p.Item1) + 1, h2 = Math.Max(maxY, p.Item2) - Math.Min(minY, p.Item2) + 1;
                        if (w2 > box || h2 > box) continue;
                        int nb = 0;
                        foreach (var (ex, ey) in dirs) if (taken.ContainsKey((p.Item1 + ex, p.Item2 + ey))) nb++;
                        float w = nb == 1 ? 1f + 12f * s : nb == 2 ? 7f * (1f - s) + 0.3f : 9f * (1f - s) + 0.2f;
                        if (nb == 1 && cDeg <= 1) w *= 1f + 6f * s;   // Spitze verlängern
                        cand[p] = Math.Max(1, (int)MathF.Round(w * 10f));
                        order.Add(p);
                    }
                }
                if (order.Count == 0) { box++; continue; }
                int sum = 0; foreach (var p in order) sum += cand[p];
                int r = Next(sum);
                foreach (var p in order)
                {
                    if ((r -= cand[p]) >= 0) continue;
                    var cell = new Cell { X = p.Item1, Y = p.Item2 };
                    taken[p] = cell; _cells.Add(cell);
                    minX = Math.Min(minX, p.Item1); maxX = Math.Max(maxX, p.Item1); minY = Math.Min(minY, p.Item2); maxY = Math.Max(maxY, p.Item2);
                    break;
                }
            }
            foreach (var c in _cells) { c.X -= minX; c.Y -= minY; }
            // Sprungsektoren: freie Rasterfelder mit mindestens einem Nachbarn (auch diagonal), bevorzugt am Rand (wenige Nachbarn)
            int jumps = _o.JumpOnly >= 0 ? _o.JumpOnly : 1 + Next(2);
            var occupied = _cells.Select(c => (c.X, c.Y)).ToHashSet();
            int gx = maxX - minX, gy = maxY - minY;
            for (int k = 0; k < jumps; k++)
            {
                var free = new List<((int X, int Y) P, int Nb)>();
                for (int x = -1; x <= gx + 1; x++)
                    for (int y = -1; y <= gy + 1; y++)
                    {
                        if (occupied.Contains((x, y))) continue;
                        int nb = 0;
                        for (int ex = -1; ex <= 1; ex++) for (int ey = -1; ey <= 1; ey++) if ((ex != 0 || ey != 0) && occupied.Contains((x + ex, y + ey)) && !_jumpCells.Any(j => j.X == x + ex && j.Y == y + ey)) nb++;
                        bool nearJump = _jumpCells.Any(j => Math.Abs(j.X - x) <= 1 && Math.Abs(j.Y - y) <= 1);
                        if (nb > 0 && !nearJump) free.Add(((x, y), nb));
                    }
                if (free.Count == 0) break;
                int best = free.Min(f => f.Nb);
                var pick = free.Where(f => f.Nb <= best + 1).ToList();
                var pp = pick[Next(pick.Count)].P;
                occupied.Add(pp);
                _jumpCells.Add(new Cell { X = pp.X, Y = pp.Y, JumpOnly = true, Role = "jump" });
            }
            // Sprungsektoren am Rand (x = −1 oder y = −1): alles verschieben, damit Kartenlagen ≥ 0 bleiben
            int sx = Math.Min(0, _jumpCells.Count == 0 ? 0 : _jumpCells.Min(c => c.X)), sy = Math.Min(0, _jumpCells.Count == 0 ? 0 : _jumpCells.Min(c => c.Y));
            foreach (var c in _cells.Concat(_jumpCells)) { c.X -= sx; c.Y -= sy; }
            // Ids in Lesereihenfolge (oben links zuerst), Sprungsektoren zuletzt
            int id = 1;
            foreach (var c in _cells.OrderBy(c => c.Y).ThenBy(c => c.X)) c.Id = id++;
            foreach (var c in _jumpCells) c.Id = id++;
            _cells.Sort((a, b) => a.Id.CompareTo(b.Id));
            _at = _cells.ToDictionary(c => (c.X, c.Y));
        }

        Dictionary<(int, int), Cell> _at = new();
        Cell? At(int x, int y) => _at.TryGetValue((x, y), out var c) ? c : null;

        // ─── Tore: Spannbaum (Hauptrouten), Ringe, Sackgassen ───
        void BuildLinks()
        {
            var adj = new List<(Cell A, Cell B)>();
            foreach (var c in _cells)
            {
                if (At(c.X + 1, c.Y) is { } r) adj.Add((c, r));
                if (At(c.X, c.Y + 1) is { } d) adj.Add((c, d));
            }
            // Hauptrouten: Breitensuche ab einem zentralen Sektor (kurze Wege zum Drehkreuz) mit zufälliger Nachbarreihenfolge
            double cx = _cells.Average(c => c.X), cy = _cells.Average(c => c.Y);
            _hub = _cells.OrderBy(c => Math.Abs(c.X - cx) + Math.Abs(c.Y - cy)).ThenBy(c => c.Id).First();
            var seen = new HashSet<Cell> { _hub };
            var q = new Queue<Cell>(); q.Enqueue(_hub);
            var tree = new List<(Cell, Cell)>();
            var nbOf = _cells.ToDictionary(c => c, _ => new List<Cell>());
            foreach (var (a, b) in adj) { nbOf[a].Add(b); nbOf[b].Add(a); }
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                var nbs = nbOf[c].ToList();
                Shuffle(nbs);
                foreach (var nb in nbs)
                    if (seen.Add(nb)) { tree.Add((c, nb)); q.Enqueue(nb); }
            }
            foreach (var (a, b) in tree) Link(a, b, true);
            // Sackgassen: Blätter des Baums bleiben Sackgasse (Banditen bevorzugt dort); schlängelnde Karten behalten mehr
            var leaves = _cells.Where(c => c.Links.Count == 1).ToList();
            Shuffle(leaves);
            int keep = Math.Max(_o.BanditFactions + (_o.Snakiness >= 0.5f ? 1 : 0), _cells.Count >= 11 ? 2 : 1) + (int)MathF.Round(_o.Snakiness * 0.85f * leaves.Count);
            keep = Math.Min(leaves.Count, keep);
            var deadEnds = leaves.Take(keep).ToHashSet();
            // Ringe: weitere Nachbarkanten (Anteil RingDensity), danach Brücken schließen, soweit das Raster es erlaubt (schlängelnd nur teilweise)
            var extra = adj.Where(e => !e.A.Links.Contains(e.B) && !deadEnds.Contains(e.A) && !deadEnds.Contains(e.B)).ToList();
            Shuffle(extra);
            int want = (int)MathF.Round((_cells.Count - 1) * _o.RingDensity * (1f - 0.6f * _o.Snakiness));   // schlängelnd: weniger Ringe
            int added = 0;
            foreach (var e in extra.ToList())
            {
                if (added >= want) break;
                Link(e.A, e.B, false); extra.Remove(e); added++;
            }
            int closeBridges = _o.Snakiness < 0.5f ? 200 : (int)MathF.Round((1f - _o.Snakiness) * 8f);
            for (int guard = 0; guard < closeBridges; guard++)
            {
                var bridge = Bridges().FirstOrDefault(b => !(b.Small.Count == 1 && deadEnds.Contains(b.Small[0])));
                if (bridge.Small is null) break;
                var side = bridge.Small.ToHashSet();
                var fix = extra.FirstOrDefault(e => side.Contains(e.A) != side.Contains(e.B));
                if (fix.A is null) break;
                Link(fix.A, fix.B, false); extra.Remove(fix);
            }
        }

        void Link(Cell a, Cell b, bool main) { a.Links.Add(b); b.Links.Add(a); _links.Add((a, b, main)); }

        /// <summary>Brücken des Torgraphen (Tarjan): je Brücke der kleinere abgetrennte Teil, kleinste zuerst.</summary>
        List<(Cell A, Cell B, List<Cell> Small)> Bridges()
        {
            var index = new Dictionary<Cell, int>(); var low = new Dictionary<Cell, int>(); var size = new Dictionary<Cell, int>();
            var result = new List<(Cell A, Cell B, Cell Child)>();
            int counter = 0;
            void Dfs(Cell v, Cell? parent)
            {
                index[v] = low[v] = counter++; size[v] = 1;
                bool skippedParent = false;
                foreach (var w in v.Links)
                {
                    if (w == parent && !skippedParent) { skippedParent = true; continue; }
                    if (!index.ContainsKey(w))
                    {
                        Dfs(w, v);
                        size[v] += size[w];
                        low[v] = Math.Min(low[v], low[w]);
                        if (low[w] > index[v]) result.Add((v, w, w));
                    }
                    else low[v] = Math.Min(low[v], index[w]);
                }
            }
            Dfs(_cells[0], null);
            var list = new List<(Cell, Cell, List<Cell>)>();
            foreach (var (a, b, child) in result)
            {
                var sub = new HashSet<Cell> { child }; var q = new Queue<Cell>(); q.Enqueue(child);
                while (q.Count > 0) foreach (var nb in q.Dequeue().Links) if (!(nb == a && sub.Contains(b)) && nb != a && sub.Add(nb)) q.Enqueue(nb);
                var small = sub.Count <= _cells.Count - sub.Count ? sub.OrderBy(c => c.Id).ToList() : _cells.Where(c => !sub.Contains(c)).ToList();
                list.Add((a, b, small));
            }
            return list.OrderBy(r => r.Item3.Count).ThenBy(r => Math.Min(r.Item1.Id, r.Item2.Id)).ThenBy(r => Math.Max(r.Item1.Id, r.Item2.Id)).ToList();
        }

        Dictionary<Cell, int> Hops(Cell from, Func<Cell, bool>? pass = null)
        {
            var d = new Dictionary<Cell, int> { [from] = 0 };
            var q = new Queue<Cell>(); q.Enqueue(from);
            while (q.Count > 0) { var c = q.Dequeue(); foreach (var nb in c.Links) if ((pass is null || pass(nb)) && !d.ContainsKey(nb)) { d[nb] = d[c] + 1; q.Enqueue(nb); } }
            return d;
        }

        // ─── Rollen: Banditen am Rand, Reiche mit Quoten, Rest herrenlos ───
        void AssignRoles()
        {
            var fromHub = Hops(_hub);
            int far(Cell c) => fromHub.TryGetValue(c, out var h) ? h : 0;
            // Banditen: Sackgassen weit vom Zentrum, dann Randfelder (wenig Tore); untereinander weit auseinander
            int nb = _o.BanditFactions;
            int banditBase = _o.Empires;
            for (int i = 0; i < nb; i++)
            {
                var pool = _cells.Where(c => c.Role.Length == 0 && c != _hub).ToList();
                var cand = pool.OrderBy(c => c.Links.Count)
                    .ThenByDescending(c => _banditCells.Count == 0 ? 0 : _banditCells.Min(b => Math.Abs(b.X - c.X) + Math.Abs(b.Y - c.Y)))
                    .ThenByDescending(far).ThenBy(c => c.Id).Take(3).ToList();
                var pick = cand[Next(cand.Count)];
                pick.Role = "bandit"; pick.Owner = banditBase + 1 + i; pick.BanditSeat = true;
                _banditCells.Add(pick); _banditIds.Add(pick.Owner);
            }
            // Reiche: Hauptstädte weit auseinander (Weiten nur über Nicht-Banditen), Wachstum reihum bis zur Quote
            int k = _o.Empires;
            for (int i = 1; i <= k; i++) _empireIds.Add(i);
            var free = _cells.Where(c => c.Role.Length == 0).ToList();
            var dist = free.ToDictionary(c => c, c => Hops(c, x => x.Role != "bandit"));
            int Dist(Cell a, Cell b) => dist[a].TryGetValue(b, out var h) ? h : 99;
            var capPool = free.Where(c => c.Links.Count(x => x.Role != "bandit") >= 2).ToList();
            if (capPool.Count < k) capPool = free.ToList();
            var caps = new List<Cell> { capPool[Next(capPool.Count)] };
            while (caps.Count < k)
                caps.Add(capPool.Where(c => !caps.Contains(c)).OrderByDescending(c => caps.Min(x => Dist(x, c))).ThenBy(c => c.Id).First());
            // Quoten
            int cells = _o.EmpireCells;
            var weight = new float[k];
            int big = _o.MixedSizes ? (k >= 5 ? 2 : 1) : 0;
            var bigIdx = Enumerable.Range(0, k).ToList(); Shuffle(bigIdx);
            for (int i = 0; i < k; i++) weight[i] = 1f;
            for (int i = 0; i < big; i++) weight[bigIdx[i]] = k >= 5 ? 4f : 3.5f;
            var quota = Distribute(cells, weight, _o.EmpireSectorsMin, _o.EmpireSectorsMax);
            var count = new int[k];
            var front = new List<List<Cell>>();
            for (int i = 0; i < k; i++)
            {
                caps[i].Owner = _empireIds[i]; caps[i].Role = "econ"; caps[i].Capital = true;
                _capital[_empireIds[i]] = caps[i];
                count[i] = 1;
                front.Add(new List<Cell> { caps[i] });
            }
            bool Grow(int i)
            {
                var f = front[i];
                while (f.Count > 0)
                {
                    var c = f[0];
                    var nbs = c.Links.Where(x => x.Role.Length == 0).OrderBy(x => x.Id).ToList();
                    if (nbs.Count == 0) { f.RemoveAt(0); continue; }
                    var pick = nbs[Next(nbs.Count)];
                    pick.Owner = _empireIds[i]; pick.Role = "econ"; count[i]++; f.Add(pick);
                    return true;
                }
                return false;
            }
            for (bool progress = true; progress;)
            {
                progress = false;
                for (int i = 0; i < k; i++) if (count[i] < quota[i] && Grow(i)) progress = true;
            }
            // Reiche unter der Mindestzahl: Sektoren größerer Nachbarn übernehmen (deren Gebiet bleibt möglichst zusammenhängend)
            for (int guard = 0; guard < 4 * _cells.Count; guard++)
            {
                int poorIdx = Enumerable.Range(0, k).FirstOrDefault(i => Owned(_empireIds[i]).Count() < _o.EmpireSectorsMin, -1);
                if (poorIdx < 0) break;
                int poor = _empireIds[poorIdx];
                var mine = Owned(poor).ToHashSet();
                var steal = _cells.Where(c => c.Role is "econ" && c.Owner != poor && !c.Capital && c.Links.Any(mine.Contains) && Owned(c.Owner).Count() > _o.EmpireSectorsMin)
                    .OrderBy(c => StaysConnected(c) ? 0 : 1).ThenBy(c => c.Id).FirstOrDefault();
                steal ??= _cells.Where(c => c.Role.Length == 0 && c.Links.Any(mine.Contains)).OrderBy(c => c.Id).FirstOrDefault();
                steal ??= _cells.Where(c => c.Role is "econ" && c.Owner != poor && !c.Capital && Owned(c.Owner).Count() > _o.EmpireSectorsMin).OrderBy(c => c.Id).FirstOrDefault();
                steal ??= _cells.Where(c => c.Role.Length == 0).OrderBy(c => c.Id).FirstOrDefault();
                if (steal is null) break;
                steal.Owner = poor; steal.Role = "econ";
            }
            foreach (var c in _cells.Where(c => c.Role.Length == 0)) { c.Role = "frontier"; c.Owner = 0; }
            _econCells.AddRange(_cells.Where(c => c.Role == "econ"));
            _frontierCells.AddRange(_cells.Where(c => c.Role == "frontier"));
        }

        IEnumerable<Cell> Owned(int f) => _cells.Where(c => c.Role == "econ" && c.Owner == f);

        static int[] Distribute(int total, float[] weight, int min, int max)
        {
            int k = weight.Length;
            float sum = weight.Sum();
            var q = new int[k];
            var frac = new float[k];
            for (int i = 0; i < k; i++) { float v = total * weight[i] / sum; q[i] = (int)MathF.Floor(v); frac[i] = v - q[i]; }
            int rest = total - q.Sum();
            foreach (var i in Enumerable.Range(0, k).OrderByDescending(i => frac[i]).ThenBy(i => i).Take(rest)) q[i]++;
            for (int i = 0; i < k; i++) { q[i] = Math.Max(min, q[i]); if (max > 0) q[i] = Math.Min(max, q[i]); }
            // Überzahl durch Mindestwerte: den Größten kürzen (nie unter min)
            for (int guard = 0; guard < 1000 && q.Sum() > total; guard++)
            {
                int i = Enumerable.Range(0, k).Where(j => q[j] > min).OrderByDescending(j => q[j]).ThenBy(j => j).FirstOrDefault(-1);
                if (i < 0) break;
                q[i]--;
            }
            return q;
        }

        bool StaysConnected(Cell without)
        {
            var rest = _cells.Where(c => c.Role == "econ" && c.Owner == without.Owner && c != without).ToList();
            if (rest.Count == 0) return false;
            var seen = new HashSet<Cell> { rest[0] }; var q = new Queue<Cell>(seen);
            while (q.Count > 0) foreach (var nb in q.Dequeue().Links) if (nb != without && nb.Owner == without.Owner && nb.Role == "econ" && seen.Add(nb)) q.Enqueue(nb);
            return seen.Count == rest.Count;
        }

        // ─── Fraktionen: Reiche (Staaten/Gilden) mit Persönlichkeit nach Angriffslust, Banditenfraktionen, Piratengruppen ───
        void BuildFactions()
        {
            float a = _o.Aggression;
            var factions = new List<FactionDef>();
            foreach (var id in _empireIds)
            {
                var proto = _empireProtos[(id - 1) % _empireProtos.Count];
                string kind = id == 1 ? "state" : Next(100) < 50 ? "state" : "guild";
                bool state = kind == "state";
                factions.Add(new FactionDef
                {
                    Id = id, Name = "", Kind = kind, Treasury = proto.Treasury,
                    Personality = new PersonalityDef
                    {
                        Aggression = Clamp01(0.15f + 0.7f * a + Range(-0.12f, 0.12f)),
                        Greed = Clamp01(state ? Range(0.35f, 0.55f) : Range(0.5f, 0.75f)),
                        Cooperation = Clamp01(0.75f - 0.4f * a + Range(-0.1f, 0.1f)),
                        Lawfulness = Clamp01(state ? Range(0.6f, 0.85f) : Range(0.4f, 0.65f)),
                    },
                    Relations = new Dictionary<int, float>(),
                });
            }
            // Startbeziehungen: symmetrisch, Mittel 0,4 − 0,65 × Angriffslust (0,3 → ≈ 0,2 wie die Standardwelt); Nachbarn etwas kühler
            for (int i = 0; i < factions.Count; i++)
                for (int j = i + 1; j < factions.Count; j++)
                {
                    int fa = factions[i].Id, fb = factions[j].Id;
                    bool neighbours = _cells.Any(c => c.Owner == fa && c.Role == "econ" && c.Links.Any(x => x.Owner == fb && x.Role == "econ"));
                    float v = 0.4f - 0.65f * a + Range(-0.05f, 0.05f) * (1f + a) - (neighbours ? 0.1f * a : 0f);
                    v = MathF.Round(Math.Clamp(v, -0.9f, 0.9f) * 100f) / 100f;
                    factions[i].Relations![fb] = v; factions[j].Relations![fa] = v;
                }
            foreach (var id in _banditIds)
            {
                var p = _outlawProto;
                var pers = p?.Personality;
                factions.Add(new FactionDef
                {
                    Id = id, Name = "", Kind = "outlaw",
                    Treasury = (p?.Treasury ?? 20000f) * (1f + 0.75f * (int)_o.BanditLevel),
                    Personality = pers is null ? new PersonalityDef { Aggression = 0.85f, Greed = 0.9f, Cooperation = 0.1f, Lawfulness = 0f }
                        : new PersonalityDef { Aggression = pers.Aggression, Greed = pers.Greed, Cooperation = pers.Cooperation, Lawfulness = pers.Lawfulness },
                });
            }
            _d.Factions = factions;
            // Piratengruppen: Akteure nach den Vorlagen der Standardwelt (reihum), Namen gewürfelt beim Weltaufbau
            var actors = new List<ActorDef>();
            for (int i = 0; i < _o.PirateGroups && _hideoutProtos.Count > 0; i++)
            {
                var src = _hideoutProtos[i % _hideoutProtos.Count].Actor;
                string key = i < _hideoutProtos.Count ? src.Key : $"{_hideoutProtos[i % _hideoutProtos.Count].Actor.Key}{i + 1}";
                actors.Add(new ActorDef
                {
                    Key = key, Name = "", Kind = src.Kind, Treasury = src.Treasury,
                    Personality = src.Personality is { } pp ? new PersonalityDef { Aggression = pp.Aggression, Greed = pp.Greed, Cooperation = pp.Cooperation, Lawfulness = pp.Lawfulness } : null,
                });
            }
            _d.Actors = actors;
        }

        static float Clamp01(float v) => MathF.Round(Math.Clamp(v, 0f, 1f) * 100f) / 100f;

        // ─── Vorlagen auf die Zahl der Reichssektoren bringen ───
        void FixTemplateCount()
        {
            int e = _econCells.Count;
            var list = new List<Tpl>();
            if (e >= _econ.Count)
            {
                // ganze Sätze, Rest als Teilsatz in zufälliger Reihenfolge
                for (int set = 0; set < e / _econ.Count; set++) list.AddRange(_econ.Select(t => set == 0 ? t : t.Copy(new string('*', set))));
                var order = _econ.ToList(); Shuffle(order);
                int sets = e / _econ.Count;
                foreach (var t in order.Take(e - list.Count)) list.Add(t.Copy(new string('*', sets)));
            }
            else
            {
                list.AddRange(_econ);
                // weniger Sektoren: die kleinste Vorlage in eine andere legen (nie zwei Planeten zusammen)
                while (list.Count > e)
                {
                    var small = list.OrderBy(t => t.Stations.Count).ThenBy(t => t.Origin, StringComparer.Ordinal).First();
                    var partners = list.Where(t => t != small && !(t.Planet is not null && small.Planet is not null)).OrderBy(t => t.Stations.Count).ThenBy(t => t.Origin, StringComparer.Ordinal).ToList();
                    if (partners.Count == 0) partners = list.Where(t => t != small).ToList();
                    var into = partners[0];
                    into.Stations.AddRange(small.Stations);
                    into.EconCount += small.EconCount;
                    into.Groups.AddRange(small.Groups);
                    into.Planet ??= small.Planet;
                    into.Nebula |= small.Nebula;
                    if (into.Gas.Count == 0) into.Gas.AddRange(small.Gas);
                    foreach (var f in small.Fields)
                        if (into.Fields.Count < 2 && !into.Fields.Any(x => x.Class == f.Class)) into.Fields.Add(f);
                    into.Origin += "+" + small.Origin;
                    list.Remove(small);
                }
            }
            _econ.Clear(); _econ.AddRange(list);
        }

        /// <summary>Vorlagen reihum an die Reiche verteilen: jedes Reich möglichst verschiedene, zuerst eine Werft; Werften nicht in Sackgassen.</summary>
        void AssignTemplates()
        {
            var deck = _econ.ToList();
            Shuffle(deck);
            var hands = _empireIds.ToDictionary(f => f, _ => new List<Tpl>());
            var need = _empireIds.ToDictionary(f => f, f => Owned(f).Count());
            var order = _empireIds.OrderByDescending(f => need[f]).ThenBy(f => f).ToList();
            while (deck.Count > 0 && order.Any(f => hands[f].Count < need[f]))
            {
                foreach (var f in order)
                {
                    if (hands[f].Count >= need[f] || deck.Count == 0) continue;
                    var hand = hands[f];
                    var fresh = deck.Where(t => !hand.Any(h => h.BaseOrigin == t.BaseOrigin)).ToList();
                    if (fresh.Count == 0) fresh = deck;
                    var pool = !hand.Any(h => h.HasYard) && need[f] >= 2 && fresh.Any(t => t.HasYard) ? fresh.Where(t => t.HasYard).ToList() : fresh;
                    var pick = pool[Next(pool.Count)];
                    hand.Add(pick); deck.Remove(pick);
                }
            }
            foreach (var f in _empireIds)
            {
                var cells = Owned(f).OrderBy(c => c.Id).ToList();
                var hand = hands[f];
                // Werften auf Sektoren mit mindestens zwei Toren
                var yards = hand.Where(t => t.HasYard).ToList();
                var rest = hand.Where(t => !t.HasYard).ToList();
                Shuffle(rest);
                var open = cells.Where(c => c.Links.Count >= 2).ToList(); Shuffle(open);
                var dead = cells.Where(c => c.Links.Count < 2).ToList();
                foreach (var c in open.Concat(dead))
                {
                    if (yards.Count > 0 && c.Links.Count >= 2) { c.Tpl = yards[0]; yards.RemoveAt(0); }
                    else if (rest.Count > 0) { c.Tpl = rest[0]; rest.RemoveAt(0); }
                    else if (yards.Count > 0) { c.Tpl = yards[0]; yards.RemoveAt(0); }
                    else c.Tpl = _econ[0].Copy("°");
                }
            }
            for (int i = 0; i < _banditCells.Count; i++) _banditCells[i].Tpl = (_bandit ?? new Tpl { Origin = "Banditen" }).Copy("");
            for (int i = 0; i < _frontierCells.Count; i++)
            {
                var c = _frontierCells[i];
                if (i == 0) { c.Tpl = _frontier!.Copy(""); continue; }
                var classes = _d.AsteroidClasses.Select(x => x.Key).ToList();
                Shuffle(classes);
                int belts = _o.Resources == UniverseResources.Poor ? 1 : _o.Resources == UniverseResources.Rich ? 2 : 1 + Next(2);
                c.Tpl = new Tpl
                {
                    Origin = "Grenze", Asteroids = 30 + Next(6),
                    Fields = classes.Take(belts).Select(k => new FieldDef { Class = k, Belt = 12, Respawn = 90 }).ToList(),
                };
            }
            foreach (var j in _jumpCells) j.Tpl = _jump!.Copy("");
        }

        /// <summary>
        /// Export auf großen Karten (docs/ZUFALLSKARTE.md): Vorlagen innerhalb jedes Reichs so auf die Sektoren legen, dass die Zutaten der Endwaren
        /// (Stahl, Elektronik, Platin … — direkte Zutaten von Rezepten mit Endware, Gewicht 3) und deren Zutaten (Kupfer, Wafer …, Gewicht 1) nahe beim
        /// Abnehmer hergestellt werden. Bewertung je Vorlage und benötigter Schlüsselware: Abstand zum nächsten Hersteller (gleicher Sektor 3, ein Sprung 2,
        /// zwei Sprünge 1). Getauscht wird nur innerhalb eines Reichs, Werften bleiben auf Sektoren mit ≥ 2 Toren. Kein Zufall (Bergsteigen in fester
        /// Reihenfolge, höchstens zehn Durchgänge).
        /// </summary>
        void ArrangeTemplates()
        {
            var cells = _econCells.Where(c => c.Tpl is not null).OrderBy(c => c.Id).ToList();
            if (cells.Count < 2) return;
            var weight = KeyGoodWeights();
            var makes = new Dictionary<Tpl, HashSet<string>>();
            var needs = new Dictionary<Tpl, List<(string Good, float W)>>();
            foreach (var t in cells.Select(c => c.Tpl!).Distinct())
            {
                var m = new HashSet<string>(StringComparer.Ordinal); var n = new HashSet<string>(StringComparer.Ordinal);
                foreach (var st in t.Stations)
                    if (_types.TryGetValue(st.Type, out var ty))
                        foreach (var r in ty.Recipes)
                        {
                            if (r.In.Count == 0) continue;   // Grundversorgung (Solar) steht überall
                            foreach (var g in r.Out.Keys) m.Add(g);
                            foreach (var g in r.In.Keys) n.Add(g);
                        }
                makes[t] = m;
                needs[t] = n.Where(weight.ContainsKey).OrderBy(g => g, StringComparer.Ordinal).Select(g => (g, weight[g])).ToList();
            }
            int idx = 0; var index = cells.ToDictionary(c => c, _ => idx++);
            var hop = new int[cells.Count, cells.Count];
            foreach (var c in cells)
            {
                var h = Hops(c);
                foreach (var d in cells) hop[index[c], index[d]] = h.TryGetValue(d, out var v) ? v : 99;
            }
            float Score()
            {
                float s = 0f;
                for (int i = 0; i < cells.Count; i++)
                    foreach (var (g, w) in needs[cells[i].Tpl!])
                    {
                        int best = 99;
                        for (int j = 0; j < cells.Count && best > 0; j++) if (hop[i, j] < best && makes[cells[j].Tpl!].Contains(g)) best = hop[i, j];
                        s += w * Math.Max(0, 3 - best);
                    }
                return s;
            }
            bool YardOk(Cell c, Tpl t) => !t.HasYard || c.Links.Count >= 2;
            float current = Score();
            for (int pass = 0; pass < 10; pass++)
            {
                bool improved = false;
                for (int i = 0; i < cells.Count; i++)
                    for (int j = i + 1; j < cells.Count; j++)
                    {
                        var a = cells[i]; var b = cells[j];
                        if (a.Owner != b.Owner) continue;
                        var ta = a.Tpl!; var tb = b.Tpl!;
                        if (ta == tb || !YardOk(a, tb) || !YardOk(b, ta)) continue;
                        a.Tpl = tb; b.Tpl = ta;
                        float after = Score();
                        if (after > current + 0.01f) { current = after; improved = true; }
                        else { a.Tpl = ta; b.Tpl = tb; }
                    }
                if (!improved) break;
            }
        }

        /// <summary>
        /// Export auf großen Karten: Kettenausgleich. Die Vorlagen sind die Sektoren der Standardwelt ohne Banditengebiet — dort fehlen die Werke der
        /// Banditen (u. a. eine Elektronikfabrik), so dass ein Vorlagensatz nur ≈ 2/3 der Elektronik der Standardwelt je Abnehmer herstellt; die
        /// Konsumgüterfabriken und Luxuswerkstätten stehen dann ohne Elektronik. Für jede Schlüsselware (Stahl, Elektronik, Platin …, danach deren
        /// Zutaten Kupfer, Wafer …) werden Hersteller ergänzt, bis Herstellung ÷ Verbrauch (Rezeptraten, ohne Werften und Modulwerke) mindestens den
        /// Wert der Standardwelt erreicht — in dem Reich mit dem größten Fehlbetrag, im Sektor mit den meisten Abnehmern (höchstens 11
        /// Wirtschaftsstationen je Sektor). Kein Zufall.
        /// </summary>
        void BalanceChain()
        {
            var weight = KeyGoodWeights();
            if (weight.Count == 0 || _econCells.Count == 0) return;
            (Dictionary<string, float> Make, Dictionary<string, float> Use) Rates(string type)
            {
                var mk = new Dictionary<string, float>(StringComparer.Ordinal); var us = new Dictionary<string, float>(StringComparer.Ordinal);
                if (!_types.TryGetValue(type, out var t) || t.ModuleFactory is not null || t.ShipDealer is not null) return (mk, us);
                foreach (var r in t.Recipes)
                {
                    if (r.In.Count == 0 || r.Ticks <= 0) continue;
                    foreach (var (g, a) in r.Out) mk[g] = mk.GetValueOrDefault(g) + a / r.Ticks;
                    foreach (var (g, a) in r.In) us[g] = us.GetValueOrDefault(g) + a / r.Ticks;
                }
                return (mk, us);
            }
            var rateCache = new Dictionary<string, (Dictionary<string, float>, Dictionary<string, float>)>(StringComparer.Ordinal);
            (Dictionary<string, float> Make, Dictionary<string, float> Use) R(string type) => rateCache.TryGetValue(type, out var v) ? v : rateCache[type] = Rates(type);
            float Sum(IEnumerable<string> types, string g, bool make) => types.Sum(ty => (make ? R(ty).Make : R(ty).Use).GetValueOrDefault(g));
            // Sollverhältnis aus der Standardwelt (alle Stationen der Inhaltsquelle, auch die der Banditen)
            var baseTypes = _baseStationTypes;
            // Hersteller je Ware: Typ mit Rezept (mit Zutaten), der die Ware macht und eine Vorlage in der Standardwelt hat
            string? MakerOf(string g) => _types.Values.Where(t => _proto.ContainsKey(t.Key) && t.Government is null && !t.Hideout && R(t.Key).Make.ContainsKey(g))
                .OrderBy(t => R(t.Key).Make.Count).ThenBy(t => t.Key, StringComparer.Ordinal).Select(t => t.Key).FirstOrDefault();
            foreach (var level in new[] { 3f, 1f })
                foreach (var g in weight.Where(kv => kv.Value == level).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal))
                {
                    float baseUse = Sum(baseTypes, g, false);
                    if (baseUse <= 0f) continue;
                    float target = Sum(baseTypes, g, true) / baseUse;
                    var maker = MakerOf(g);
                    if (maker is null) continue;
                    for (int guard = 0; guard < 4 * _econCells.Count; guard++)
                    {
                        var all = _econCells.SelectMany(c => c.Tpl!.Stations.Select(st => st.Type)).ToList();
                        float use = Sum(all, g, false), make = Sum(all, g, true);
                        if (use <= 0f || make >= target * use - 1e-4f) break;
                        // Reich mit dem größten Fehlbetrag, dort der Sektor mit dem meisten Verbrauch (Platz vorausgesetzt)
                        var byEmpire = _empireIds.Select(f =>
                        {
                            var types = Owned(f).SelectMany(c => c.Tpl!.Stations.Select(st => st.Type)).ToList();
                            return (F: f, Gap: target * Sum(types, g, false) - Sum(types, g, true));
                        }).OrderByDescending(x => x.Gap).ThenBy(x => x.F).ToList();
                        Cell? cell = null;
                        foreach (var (f, _) in byEmpire)
                        {
                            cell = Owned(f).Where(c => c.Tpl!.Stations.Count(st => IsEcon(st.Type)) < 11)
                                .OrderByDescending(c => Sum(c.Tpl!.Stations.Select(st => st.Type), g, false) + 0.5f * c.Links.Where(x => x.Role == "econ" && x.Owner == f).Sum(x => Sum(x.Tpl!.Stations.Select(st => st.Type), g, false)))
                                .ThenBy(c => c.Tpl!.Stations.Count).ThenBy(c => c.Id).FirstOrDefault();
                            if (cell is not null) break;
                        }
                        if (cell is null) break;
                        var st = Clone(_proto[maker]);
                        st.Owner = null; st.Name = "";
                        cell.Tpl!.Stations.Add(st);
                        cell.Tpl.EconCount++;
                    }
                }
        }

        /// <summary>Schlüsselwaren der Endwaren-Kette: direkte Zutaten von Rezepten mit Endware 3, deren Zutaten 1 (ohne Erze und Grundversorgung).</summary>
        Dictionary<string, float> KeyGoodWeights()
        {
            var end = _d.Goods.Where(g => g.Category == "end").Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            var ore = _d.Goods.Where(g => g.Category == "ore").Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            var basic = _d.StationTypes.SelectMany(t => t.Recipes).Where(r => r.In.Count == 0).SelectMany(r => r.Out.Keys).ToHashSet(StringComparer.Ordinal);
            HashSet<string> InputsOf(IEnumerable<string> outs)
            {
                var set = outs.ToHashSet(StringComparer.Ordinal);
                return _d.StationTypes.SelectMany(t => t.Recipes).Where(r => r.In.Count > 0 && r.Out.Keys.Any(set.Contains))
                    .SelectMany(r => r.In.Keys).Where(g => !ore.Contains(g) && !basic.Contains(g) && !end.Contains(g)).ToHashSet(StringComparer.Ordinal);
            }
            var first = InputsOf(end);
            var w = first.ToDictionary(g => g, _ => 3f, StringComparer.Ordinal);
            foreach (var g in InputsOf(first)) w.TryAdd(g, 1f);
            return w;
        }

        /// <summary>Jedes Erz der Inhaltsquelle in mindestens zwei Tor-Sektoren (fehlt es, bekommt ein Sektor mit weniger als zwei Gürteln einen dazu).</summary>
        void EnsureOres()
        {
            // Export auf großen Karten: jede Erzhütte bekommt ihr Erz im eigenen Sektor (fehlt es und hat der Sektor weniger als zwei Gürtel, kommt der
            // Gürtel mit dem höchsten Anteil dieses Erzes dazu) — sonst fahren Schürfer über mehrere Tore und die Hütte steht ohne Erz.
            var ores = _d.Goods.Where(g => g.Category == "ore").Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            foreach (var c in _econCells.OrderBy(c => c.Id))
            {
                var t = c.Tpl!;
                foreach (var st in t.Stations)
                {
                    if (!_types.TryGetValue(st.Type, out var ty)) continue;
                    foreach (var ore in ty.Recipes.SelectMany(r => r.In.Keys).Where(ores.Contains).Distinct().OrderBy(k => k, StringComparer.Ordinal))
                    {
                        if (t.Fields.Count >= 2) break;
                        if (t.Fields.Any(f => _d.AsteroidClasses.FirstOrDefault(a => a.Key == f.Class)?.Yields.ContainsKey(ore) == true)) continue;
                        var best = _d.AsteroidClasses.Where(a => a.Yields.TryGetValue(ore, out var w) && w > 0)
                            .OrderByDescending(a => a.Yields[ore] / a.Yields.Values.Sum()).ThenBy(a => a.Key, StringComparer.Ordinal).FirstOrDefault();
                        if (best is not null) t.Fields.Add(new FieldDef { Class = best.Key, Belt = 12, Respawn = 90 });
                    }
                }
            }
            foreach (var cls in _d.AsteroidClasses.Select(a => a.Key))
            {
                int want = Math.Max(2, _cells.Count / 8);
                for (int guard = 0; guard < want + 2; guard++)
                {
                    int n = _cells.Count(c => c.Tpl!.Fields.Any(f => f.Class == cls));
                    if (n >= want) break;
                    var cand = _cells.Where(c => c.Tpl!.Fields.Count < 2 && !c.Tpl.Fields.Any(f => f.Class == cls) && c.Role != "bandit").ToList();
                    if (cand.Count == 0) break;
                    cand[Next(cand.Count)].Tpl!.Fields.Add(new FieldDef { Class = cls, Belt = 12, Respawn = 90 });
                }
            }
            // Reichtum: reich = ein zusätzlicher Gürtel in jedem zweiten Sektor mit nur einem Gürtel
            if (_o.Resources == UniverseResources.Rich)
                foreach (var c in _cells.Where(c => c.Role is "econ" or "frontier" && c.Tpl!.Fields.Count == 1))
                {
                    if (Next(2) == 0) continue;
                    var cls = _d.AsteroidClasses.Select(x => x.Key).Where(k => c.Tpl!.Fields.All(f => f.Class != k)).ToList();
                    if (cls.Count > 0) c.Tpl!.Fields.Add(new FieldDef { Class = cls[Next(cls.Count)], Belt = 12, Respawn = 90 });
                }
        }

        // ─── Sektoren: Namen, Maßstab, Planeten, Gürtelwerte ───
        void BuildSectors()
        {
            var names = SectorNames.ToList(); Shuffle(names);
            var jnames = JumpNames.ToList(); Shuffle(jnames);
            var pnames = PlanetNames.ToList(); Shuffle(pnames);
            var psky = PlanetSkies.ToList(); Shuffle(psky);
            int ni = 0, pi = 0, si = 0, ji = 0;
            static string Suffixed(List<string> list, int i) => i < list.Count ? list[i] : $"{list[i % list.Count]} {Roman(2 + i / list.Count - 1)}";
            (float belt, float respawn, float gas, float ore) = _o.Resources switch
            {
                UniverseResources.Poor => (0.75f, 1.4f, 0.75f, 0.75f),
                UniverseResources.Rich => (1.3f, 0.75f, 1.3f, 1.3f),
                _ => (1f, 1f, 1f, 1f),
            };
            if (ore != 1f) foreach (var ac in _d.AsteroidClasses) ac.OreFactor *= ore;
            _d.Sectors.Clear();
            foreach (var c in _cells.Concat(_jumpCells))
            {
                var t = c.Tpl!;
                c.Name = c.JumpOnly ? Suffixed(jnames, ji++) : Suffixed(names, ni++);
                // Sektorgröße ×2: jeder Sektor würfelt seinen Maßstab aus dem Seed (verschiedene Größen je Welt); Sprungsektoren ohne Tore etwas kleiner
                c.Scale = c.JumpOnly ? MathF.Round(Range(SectorScales.JumpMin, SectorScales.JumpMax), 1)
                    : MathF.Round(Range(SectorScales.Min, SectorScales.Max2), 1);
                var sd = new SectorDef
                {
                    Id = c.Id, Name = "Sektor " + c.Name, Owner = c.Owner, Map = new float[] { c.X, c.Y }, Scale = c.Scale, Asteroids = t.Asteroids,
                    Nebula = c.JumpOnly || t.Nebula,
                    Fields = t.Fields.Select(f => new FieldDef
                    {
                        Class = f.Class, Belt = Math.Clamp((int)MathF.Round(f.Belt * belt), 6, 20), Respawn = Math.Max(20, (int)MathF.Round(f.Respawn * respawn)),
                    }).ToList(),
                };
                if (t.Planet is not null)
                {
                    sd.Planet = new PlanetDef { Name = Suffixed(pnames, pi++), Color = t.Planet.Color, Radius = t.Planet.Radius };
                    sd.Skybox = psky[si++ % psky.Count];
                    sd.SkyboxYaw = sd.Skybox == "earthlike_planet_close" ? 16 : 12;
                }
                var gasList = t.Gas.Count > 0 ? t.Gas.Take(1).Select(Clone).ToList() : c.JumpOnly ? new List<GasFieldDef> { new() { Radius = 40, Density = 1.5f } } : new();
                foreach (var g in gasList) g.Density = MathF.Round(g.Density * gas * 100f) / 100f;
                sd.GasFields = gasList;
                c.Def = sd;
                _d.Sectors.Add(sd);
            }
        }

        // ─── Wurmlöcher: Paare zwischen Sektoren, die im Raster und im Torgraphen weit auseinander liegen (nie Banditen- oder Sprungsektoren) ───
        void ChooseWormholes()
        {
            if (_d.Rules?.Wormholes != true) return;
            int pairsWanted = _o.WormholePairs < 0 ? 2 : _o.WormholePairs;
            var pool = _cells.Where(c => c.Role is "econ" or "frontier").ToList();
            var hops = pool.ToDictionary(c => c, c => Hops(c));
            var used = new HashSet<Cell>();
            for (int k = 0; k < pairsWanted; k++)
            {
                List<(Cell, Cell)> pairs = new();
                for (int minHops = 3; minHops >= 2 && pairs.Count == 0; minHops--)
                    foreach (var a in pool)
                    {
                        if (used.Contains(a)) continue;
                        foreach (var b in pool)
                            if (b.Id > a.Id && !used.Contains(b) && hops[a].TryGetValue(b, out var hb) && hb >= minHops && Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) >= 2) pairs.Add((a, b));
                    }
                if (pairs.Count == 0) break;
                var (wa, wb) = pairs[Next(pairs.Count)];
                used.Add(wa); used.Add(wb);
                _wormholes.Add((wa, wb));
            }
        }

        // ─── Stationen verteilen (ohne Lage): Vorlagen, Regierung nach Besitz, Piratenverstecke ───
        void AssignStations()
        {
            foreach (var c in _cells)
                foreach (var st in c.Tpl!.Stations) Add(c, st, keepName: c.Role == "bandit");
            foreach (var f in _empireIds)
            {
                var cap = _capital[f];
                var owned = Owned(f).OrderBy(x => x.Id).ToList();
                Add(cap, Proto("headquarters", "Hauptquartier – {owner}"), keepName: true);
                Add(cap, Proto("research_station", "Forschungsinstitut – {owner}"), keepName: true);
                Add(cap, Proto("satellite_sensor", null));
                foreach (var c in owned.Where(x => x != cap)) Add(c, Proto("sector_hq", null));
                var nonCap = owned.Where(x => x != cap).ToList();
                var plat = nonCap.Count > 0 ? nonCap[Next(nonCap.Count)] : cap;
                Add(plat, Proto("platform_light", null));
                // Polizeiwache: Reich 1 und jedes Reich ab fünf Sektoren (nicht in der Hauptstadt)
                if (f == _empireIds[0] || owned.Count >= 5)
                    Add(nonCap.Count > 0 ? nonCap[Next(nonCap.Count)] : cap, Proto("police_station", null));
            }
            // Piratenverstecke: ungerade Gruppen bei den Banditen (eine je Banditensektor), sonst in Grenzsektoren eines Reichs (neben Grenze oder Banditen),
            // nicht in Hauptstädten; fehlen Plätze, auch herrenlose Sektoren und zuletzt jeder Sektor mit den wenigsten Verstecken
            var hideoutCount = _cells.ToDictionary(c => c, _ => 0);
            for (int i = 0; i < _d.Actors.Count; i++)
            {
                var proto = _hideoutProtos[i % _hideoutProtos.Count];
                Cell? c = null;
                if (i % 2 == 1 && _banditCells.Count > 0)
                    c = _banditCells.Where(b => hideoutCount[b] == 0).OrderBy(b => b.Id).FirstOrDefault();
                if (c is null)
                {
                    var cand = _econCells.Where(x => !x.Capital && hideoutCount[x] == 0 && x.Links.Any(y => y.Role is "frontier" or "bandit")).ToList();
                    if (cand.Count == 0) cand = _econCells.Where(x => !x.Capital && hideoutCount[x] == 0).ToList();
                    if (cand.Count == 0) cand = _frontierCells.Where(x => hideoutCount[x] == 0).ToList();
                    if (cand.Count == 0) { int m = _cells.Min(x => hideoutCount[x]); cand = _cells.Where(x => hideoutCount[x] == m && !x.Capital).ToList(); }
                    if (cand.Count == 0) cand = _cells.ToList();
                    c = cand[Next(cand.Count)];
                }
                hideoutCount[c]++;
                c.Hideout = true;
                var h = Clone(proto.St);
                h.Owner = _d.Actors[i].Key;
                Add(c, h, keepName: true, far: true);
                _pirates.Add((h.Owner, c));
                foreach (var g in proto.Groups) { var gg = Clone(g); gg.Sector = c.Id; gg.Owner = h.Owner; _ships.Add(gg); }
            }
        }

        StationDef Proto(string type, string? name)
        {
            var st = _proto.TryGetValue(type, out var p) ? Clone(p) : new StationDef { Type = type, Essential = true, Credits = 0 };
            st.Owner = null;
            st.Name = name ?? "";
            return st;
        }

        void Add(Cell c, StationDef st, bool keepName = false, bool far = false)
        {
            if (!_types.ContainsKey(st.Type)) return;
            var type = _types[st.Type];
            st = Clone(st);
            st.Id = _nextStation++;
            if (!keepName || st.Name.Length == 0)
            {
                string baseName = type.Name + " " + c.Name;
                string name = baseName;
                int n = 2;
                while (c.Pending.Any(x => x.St.Name == name)) name = baseName + " " + Roman(n++);
                st.Name = name;
            }
            c.Pending.Add((st, far));
        }

        // ─── Schiffe ───
        void BuildShips()
        {
            var ships = new List<ShipGroupDef>();
            foreach (var c in _cells.Where(c => c.Role != "bandit"))
                foreach (var g in c.Tpl!.Groups) { var gg = Clone(g); gg.Sector = c.Id; ships.Add(gg); }
            foreach (var f in _empireIds)
            {
                var cap = _capital[f];
                if (_builderProto is { } b) { var gg = Clone(b); gg.Faction = f; gg.Sector = cap.Id; ships.Add(gg); }
                if (_policeProto is { } p) { var gg = Clone(p); gg.Faction = f; gg.Sector = cap.Id; ships.Add(gg); }
            }
            for (int i = 0; i < _banditCells.Count; i++)
            {
                var c = _banditCells[i];
                foreach (var g in c.Tpl!.Groups)
                {
                    var gg = Clone(g); gg.Sector = c.Id; gg.Faction = _banditIds[i];
                    if (gg.Role == "pirate") gg.Count += (int)_o.BanditLevel;
                    ships.Add(gg);
                }
            }
            ships.AddRange(_ships);
            _d.Ships = ships;
        }

        // ─── Spieler und Startpakete ───
        void BuildPlayer()
        {
            var f1 = _empireIds[0];
            var cap = _capital[f1];
            _d.Player.Faction = f1;
            _d.Player.Sector = cap.Id;
            bool HasStation(Cell c, string type) => c.Pending.Any(x => x.St.Type == type);
            var owned = _econCells.OrderBy(c => c.Owner == f1 ? 0 : 1).ThenBy(c => c.Id).ToList();
            Cell? First(Func<Cell, bool> pred, IEnumerable<Cell> pool) => pool.Where(pred).OrderBy(c => c.Owner == f1 ? 0 : 1).ThenBy(c => c.Id).FirstOrDefault();
            var yard = First(c => HasStation(c, "shipyard"), owned.Where(c => c.Links.Any(x => x.Role is "frontier" or "bandit")))
                       ?? First(c => HasStation(c, "shipyard"), owned) ?? cap;
            var trade = First(c => HasStation(c, "trade_station"), owned) ?? owned.OrderByDescending(c => c.Links.Count).ThenBy(c => c.Id).First();
            var mine = First(c => c.Def.Fields.Any(f => f.Class == "metal_rock") && HasStation(c, "steelworks"), owned)
                       ?? First(c => c.Def.Fields.Count > 0, owned) ?? cap;
            var keep = new List<StartOptionDef>();
            foreach (var o in _d.Player.StartOptions.Where(o => o.Scenario is null))
            {
                switch (o.Key)
                {
                    case "fighter": o.Sector = yard.Id; o.Description = $"Kampfjäger an der Werft in Sektor {yard.Name} — nah an Grenze und Gesetzlosen. Zufallsuniversum."; break;
                    case "trader": o.Sector = trade.Id; o.Description = $"Kleiner Frachter am Handelsplatz Sektor {trade.Name}. Zufallsuniversum."; break;
                    case "miner": o.Sector = mine.Id; o.Description = $"Kontaktschürfer an den Gürteln von Sektor {mine.Name}. Zufallsuniversum."; break;
                    default: o.Sector = cap.Id; break;
                }
                keep.Add(o);
            }
            _d.Player.StartOptions = keep;
        }

        // ─── Regeln an die Größe der Karte anpassen ───
        void AdjustRules()
        {
            _d.Seed = _o.Seed == 0 ? 1 : _o.Seed;
            var r = _d.Rules;
            if (r is null) return;
            int econ = _cells.Sum(c => c.Pending.Count(x => IsEcon(x.St.Type)));
            float ratio = _defaultEcon > 0 ? econ / (float)_defaultEcon : 1f;
            // Export auf großen Karten: der Bauspielraum des Lebenszyklus (freie Plätze über den Startstationen) und sein Bautakt wachsen mit der
            // Wirtschaft — sonst bleiben auf großen Karten (6 Plätze für die 6-fache Wirtschaft) Engpässe bei Kupfer/Elektronik/Stahl unbeantwortet.
            int headroom = Math.Max(0, r.MaxStations - _defaultEcon);
            r.MaxStations = Math.Max(econ, econ + (int)MathF.Round(headroom * Math.Max(1f, ratio)));
            if (ratio > 1f) r.BuildCooldown = Math.Max(300, (int)MathF.Round(r.BuildCooldown / ratio));
            int maxPer = _cells.Max(c => c.Pending.Count(x => IsEcon(x.St.Type)));
            r.MaxStationsPerSector = Math.Max(r.MaxStationsPerSector, maxPer + 1);
            r.MaxTraders = Math.Max(10, (int)MathF.Round(r.MaxTraders * ratio));
            // Export auf großen Karten: Schürferfahrten werden mit der Kartengröße länger (Erz geht über mehr Tore), die Erzhütten stünden ohne Erz —
            // ab 20 Tor-Sektoren wächst die Schürfergrenze bis × 1,5 bei 60 Sektoren (gemessen: 64 Sektoren +28 % Konsumgüter; mehr Händler schadeten).
            r.MaxMiners = Math.Max(8, (int)MathF.Round(r.MaxMiners * ratio * MinerTripFactor(_cells.Count)));
            if (r.MaxCollectors > 0) r.MaxCollectors = MathF.Max(2f, MathF.Round(r.MaxCollectors * ratio));
            // Fehlerrunde 2 (17): Liniendienst, Taxis und Bergeschiffe wachsen mit der Wirtschaft wie Sammler (vorher blieb die Grenze der 11-Sektor-Welt auf jeder Karte)
            if (r.MaxLiners > 0) r.MaxLiners = MathF.Max(2f, MathF.Round(r.MaxLiners * ratio));
            if (r.MaxTaxis > 0) r.MaxTaxis = MathF.Max(2f, MathF.Round(r.MaxTaxis * ratio));
            if (r.MaxSalvagers > 0) r.MaxSalvagers = MathF.Max(2f, MathF.Round(r.MaxSalvagers * ratio));
            int factions0 = Math.Max(1, _empireProtos.Count);
            r.MaxBuilders = Math.Max(r.MaxBuilders, (int)MathF.Ceiling(r.MaxBuilders * _empireIds.Count / (float)factions0));
            r.MaxActiveSites = Math.Max(r.MaxActiveSites, (int)MathF.Round(r.MaxActiveSites * MathF.Sqrt(ratio)));
            // Ausdehnungsziel der Banditen: herrenlose Sektoren bis zwei Sprünge von einem Banditensektor
            if (r.BanditExpansionSectors.Count > 0)
            {
                var near = new List<int>();
                foreach (var b in _banditCells)
                {
                    var h = Hops(b);
                    near.AddRange(_frontierCells.Where(f => h.TryGetValue(f, out var d) && d <= 2).Select(f => f.Id));
                }
                r.BanditExpansionSectors = near.Distinct().OrderBy(x => x).ToList();
            }
            if (_banditCells.Count == 0) r.BanditExpansionSectors = new List<int>();
            ApplyBanditLevel(r, (int)_o.BanditLevel);
        }

        // ─── Lage: Tore, Wurmlöcher, Gürtel, Gas, Stationen, Sonne ───
        void PlaceAll()
        {
            _d.Gates.Clear(); _d.Wormholes.Clear();
            int gid = 1;
            foreach (var (a, b, main) in _links.OrderBy(l => Math.Min(l.A.Id, l.B.Id)).ThenBy(l => Math.Max(l.A.Id, l.B.Id)))
            {
                var pa = GatePos(a, b); var pb = GatePos(b, a);
                _d.Gates.Add(new GateLinkDef { A = new GateEndDef { Id = gid, Sector = a.Id, Pos = Arr(pa) }, B = new GateEndDef { Id = gid + 1, Sector = b.Id, Pos = Arr(pb) }, MainRoute = main });
                a.Blocks.Add((pa, 10f)); b.Blocks.Add((pb, 10f)); a.Ends.Add(pa); b.Ends.Add(pb);
                gid += 2;
            }
            foreach (var (wa, wb) in _wormholes)
            {
                var pa = FreeDiagonal(wa); var pb = FreeDiagonal(wb);
                _d.Wormholes.Add(new WormholeDef { A = new GateEndDef { Id = gid, Sector = wa.Id, Pos = Arr(pa) }, B = new GateEndDef { Id = gid + 1, Sector = wb.Id, Pos = Arr(pb) } });
                wa.Blocks.Add((pa, 10f)); wb.Blocks.Add((pb, 10f)); wa.Ends.Add(pa); wb.Ends.Add(pb);
                gid += 2;
            }
            foreach (var c in _cells.Concat(_jumpCells)) PlaceFields(c);
            foreach (var c in _cells)
                foreach (var (st, far) in c.Pending)
                {
                    var type = _types[st.Type];
                    float r = BaseRadius(c, type);
                    st.Pos = Arr(FindSpot(c, r, far));
                    c.Def.Stations.Add(st);
                    c.Blocks.Add((V(st.Pos), r));
                }
            foreach (var c in _cells.Concat(_jumpCells)) PlaceSun(c);
        }

        Vec2 GatePos(Cell from, Cell to)
        {
            var dir = new Vec2(to.X - from.X, to.Y - from.Y);
            var perp = new Vec2(-dir.Y, dir.X);
            return dir * GRange(140f, 160f) + perp * GRange(-25f, 25f);
        }

        Vec2 FreeDiagonal(Cell c)
        {
            var dirs = new[] { new Vec2(1, 1), new Vec2(-1, 1), new Vec2(1, -1), new Vec2(-1, -1) };
            return dirs.Select(d => d * 150f).OrderByDescending(p => c.Blocks.Count == 0 ? 999f : c.Blocks.Min(b => Vec2.Distance(p, b.P))).First();
        }

        void PlaceFields(Cell c)
        {
            var sd = c.Def;
            foreach (var f in sd.Fields)
            {
                Vec2 p = default;
                for (int tries = 0; tries < 400; tries++)
                {
                    float rad = GRange(70f, 115f + tries * 0.2f);
                    p = Vec2.FromAngle(GRange(0f, MathF.Tau)) * rad;
                    if (c.Blocks.All(b => Vec2.Distance(p, b.P) > 86f + 12f) && sd.Fields.TakeWhile(x => x != f).All(x => Vec2.Distance(p, V(x.Pos)) > 150f)) break;
                }
                f.Pos = Arr(p);
            }
            foreach (var f in sd.Fields) c.Blocks.Add((V(f.Pos), Mining.MiningRules.BeltRadius));
            foreach (var g in sd.GasFields)
            {
                Vec2 p = default;
                for (int tries = 0; tries < 400; tries++)
                {
                    p = Vec2.FromAngle(GRange(0f, MathF.Tau)) * GRange(150f, 200f + tries * 0.3f);
                    if (c.Blocks.All(b => Vec2.Distance(p, b.P) > b.R + g.Radius + 15f)) break;
                }
                g.Pos = Arr(p);
                c.Blocks.Add((p, g.Radius));
            }
        }

        /// <summary>Freier Platz mit den Abständen der Standardwelt: Gürtelmitte ≥ Radius + 86, Tor ≥ Radius + 35, Station ≥ Summe der Radien + 20 (je mit Rand).</summary>
        Vec2 FindSpot(Cell c, float r, bool far)
        {
            // Stationsabstand (Regel stationSpread): erst mit der großen Startlücke (Verstecke: Versteck-Lücke), in Weltmaß ÷ Sektormaßstab, innerhalb der
            // Platzierungsfläche; gibt es dort keinen Platz, die alte Lücke (die Weltaufbau-Regel schiebt danach noch auseinander, wo Platz ist)
            var rules = _d.Rules;
            if (rules is { StationSpread: true })
            {
                float need = (far ? MathF.Max(rules.StartStationGap, rules.HideoutGap) : rules.StartStationGap) / MathF.Max(1f, c.Def.Scale);
                for (int tries = 0; tries < 1500; tries++)
                {
                    Vec2 p = far ? Vec2.FromAngle(GRange(0f, MathF.Tau)) * GRange(190f, 230f) : new Vec2(GRange(-150f, 150f), GRange(-150f, 150f));
                    if (Fits(c, p, r, need, rules.HideoutGap / MathF.Max(1f, c.Def.Scale))) return p;
                }
            }
            float lim = far ? 230f : 165f;
            for (int ring = 0; ring < 40; ring++, lim += 12f)
                for (int tries = 0; tries < 300; tries++)
                {
                    Vec2 p = far ? Vec2.FromAngle(GRange(0f, MathF.Tau)) * GRange(lim - 40f, lim) : new Vec2(GRange(-lim, lim), GRange(-lim, lim));
                    if (Fits(c, p, r, 26f, 0f)) return p;
                }
            throw new WorldFormatException($"Zufallsuniversum: kein Platz für eine Station in Sektor {c.Name}");
        }

        /// <summary>Maßstab: Stationsradius in Grundkoordinaten (Weltradius × Regelfaktor ÷ Sektormaßstab), nie kleiner als der Typradius.</summary>
        float BaseRadius(Cell c, StationTypeDef t)
        {
            var size = StationSizes.Parse(t.Size);
            float r = t.Radius ?? StationSizes.Radius(size);
            float k = _d.Rules is { } rules ? (size == StationSize.XS ? rules.SmallStationRadiusScale : rules.StationRadiusScale) : 1f;
            return r * MathF.Max(1f, k / MathF.Max(1f, c.Def.Scale));
        }

        bool Fits(Cell c, Vec2 p, float r, float gap, float hideGap)
        {
            foreach (var f in c.Def.Fields) if (Vec2.Distance(p, V(f.Pos)) <= r + 86f + 8f) return false;
            foreach (var g in c.Def.GasFields) if (Vec2.Distance(p, V(g.Pos)) <= r + g.Radius + 5f) return false;
            foreach (var st in c.Def.Stations)
            {
                var t = _types[st.Type];
                float rr = BaseRadius(c, t);
                if (Vec2.Distance(p, V(st.Pos)) <= r + rr + MathF.Max(gap, (t.Hideout ? hideGap : 0f))) return false;
            }
            foreach (var e in GateEnds(c)) if (Vec2.Distance(p, e) <= r + 35f + 8f) return false;
            return true;
        }

        static List<Vec2> GateEnds(Cell c)
        {
            return c.Ends;
        }

        void PlaceSun(Cell c)
        {
            if (_d.Rules?.Suns != true) return;
            float clear = (_d.Rules?.SunClearance ?? 40f) + 15f, atmF = MathF.Max(1f, _d.Rules?.SunAtmosphereFactor ?? 2.2f);
            // Sternart nach Himmel: Planetenhimmel mit ihrem Stern, sonst zufällig (Nebelsektoren mit Nebelhimmel)
            var sd = c.Def;
            (string Kind, string Color) star;
            if (sd.Skybox is { } ps) star = ps == "desert_planet" ? ("orange", "#ffb565") : ps == "ice_planet" ? ("white", "#e4ecff") : ("yellow", "#ffe08a");
            else
            {
                star = StarKinds[_geo.NextInt(StarKinds.Length)];
                bool neb = sd.Nebula || _geo.NextInt(2) == 0;
                sd.Skybox = $"{star.Kind}_local_star_{(neb ? "and" : "no")}_nebulae";
                sd.SkyboxYaw = _geo.NextInt(36) * 10f;
            }
            float radius = MathF.Round(GRange(28f, 40f));
            float atm = radius * atmF;
            float bestD = float.MaxValue; Vec2 bestDir = new(1, 0);
            for (int k = 0; k < 36; k++)
            {
                var dir = Vec2.FromAngle(k * MathF.Tau / 36f + 0.05f);
                for (float d = 220f; d < 900f; d += 5f)
                {
                    var p = dir * d;
                    if (c.Blocks.All(b => Vec2.Distance(p, b.P) >= atm + b.R + clear) && Vec2.Distance(p, default) >= atm + 60f)
                    {
                        if (d < bestD) { bestD = d; bestDir = dir; }
                        break;
                    }
                }
            }
            var pos = bestDir * (bestD + GRange(0f, 20f));
            sd.Sun = new SunDef { Pos = Arr(new Vec2(MathF.Round(pos.X), MathF.Round(pos.Y))), Radius = radius, Color = star.Color, Kind = star.Kind };
        }

        // ─── Vorschau ───
        public UniversePreview ToPreview()
        {
            // Namen und Kürzel wie beim Weltaufbau (WorldBuilder: Fraktionen nach Id, dann Akteure; Kürzel in Id-Reihenfolge nach FRE/SPL)
            var nameRng = FactionNames.WorldRng(_d.Seed);
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var names = new Dictionary<int, string>();
            var actorNames = new List<string>();
            bool banditsOn = _d.Rules?.BanditFactions ?? false;
            string NameOf(string current, ActorKind kind)
            {
                string n = _d.RandomNames || current.Length == 0 ? FactionNames.Pick(kind, nameRng, taken) : current;
                taken.Add(n);
                return n;
            }
            foreach (var f in _d.Factions.OrderBy(f => f.Id))
            {
                if (!banditsOn && f.Kind == "outlaw") continue;
                names[f.Id] = NameOf(f.Name, f.Kind switch { "guild" => ActorKind.Guild, "outlaw" => ActorKind.Outlaw, _ => ActorKind.State });
            }
            foreach (var a in _d.Actors) actorNames.Add(NameOf(a.Name, a.Kind == "independent" ? ActorKind.Independent : ActorKind.Outlaw));
            var usedTags = new HashSet<string>(StringComparer.Ordinal) { "FRE", "SPL" };
            string TagOf(string name) { var t = ActorTags.Derive(name, usedTags.Contains); usedTags.Add(t); return t; }
            var factions = new List<PreviewFaction>();
            foreach (var f in _d.Factions.OrderBy(f => f.Id))
            {
                if (!names.TryGetValue(f.Id, out var n)) continue;
                bool bandit = f.Kind == "outlaw";
                var cells = _cells.Where(c => c.Owner == f.Id && c.Role is "econ" or "bandit").ToList();
                factions.Add(new PreviewFaction(f.Id, n, TagOf(n), f.Kind ?? "state", FactionPalette.Hex(f.Id, bandit), bandit,
                    _capital.TryGetValue(f.Id, out var cap) ? cap.Id : cells.Select(c => c.Id).DefaultIfEmpty(0).First(), cells.Count,
                    f.Personality?.Aggression ?? 0.5f, f.Id == _d.Player.Faction));
            }
            var pirates = new List<PreviewPirates>();
            for (int i = 0; i < _d.Actors.Count; i++)
            {
                var n = actorNames[i];
                pirates.Add(new PreviewPirates(_d.Actors[i].Key, n, TagOf(n), _pirates.FirstOrDefault(p => p.Key == _d.Actors[i].Key).Cell?.Id ?? 0));
            }
            var sectors = new List<PreviewSector>();
            foreach (var c in _cells.Concat(_jumpCells))
            {
                var kind = c.JumpOnly ? PreviewSectorKind.JumpOnly : c.Role switch { "bandit" => PreviewSectorKind.Bandit, "frontier" => PreviewSectorKind.Unowned, _ => PreviewSectorKind.Empire };
                int owner = kind == PreviewSectorKind.Bandit && !banditsOn ? 0 : c.Owner;
                sectors.Add(new PreviewSector(c.Id, c.Def.Name, c.X, c.Y, owner, kind, c.Capital, c.Hideout, c.BanditSeat && banditsOn, c.Def.Planet?.Name,
                    c.Def.Nebula, c.Scale, c.Pending.Count, c.Def.Fields.Count, c.Def.GasFields.Count > 0, c.Pending.Any(x => x.St.Type == "shipyard"),
                    owner == 0 ? FactionPalette.Unowned : FactionPalette.Hex(owner, kind == PreviewSectorKind.Bandit)));
            }
            var gates = _links.OrderBy(l => Math.Min(l.A.Id, l.B.Id)).ThenBy(l => Math.Max(l.A.Id, l.B.Id)).Select(l => new PreviewLink(Math.Min(l.A.Id, l.B.Id), Math.Max(l.A.Id, l.B.Id), l.Main)).ToList();
            var worm = _wormholes.Select(w => new PreviewLink(w.A.Id, w.B.Id, false)).ToList();
            int w0 = _cells.Concat(_jumpCells).Max(c => c.X) + 1, h0 = _cells.Concat(_jumpCells).Max(c => c.Y) + 1;
            return new UniversePreview(_o.Clone(), _o.ToCode(), sectors, factions, pirates, gates, worm, _d.Player.Sector, w0, h0,
                _cells.Sum(c => c.Pending.Count), _cells.Count(c => c.Links.Count == 1));
        }
    }

    // ─── Hilfen ───
    static string Roman(int n) => n switch { 2 => "II", 3 => "III", 4 => "IV", 5 => "V", 6 => "VI", 7 => "VII", 8 => "VIII", 9 => "IX", 10 => "X", _ => n.ToString() };
    static float[] Arr(Vec2 p) => new[] { MathF.Round(p.X), MathF.Round(p.Y) };
    static Vec2 V(float[] a) => new(a[0], a[1]);

    static StationDef Clone(StationDef s) => new()
    {
        Id = s.Id, Type = s.Type, Name = s.Name, Pos = (float[])s.Pos.Clone(), Essential = s.Essential, BankruptcyProtected = s.BankruptcyProtected,
        Credits = s.Credits, Immortal = s.Immortal, Owner = s.Owner, Stock = s.Stock.ToDictionary(kv => kv.Key, kv => (float[])kv.Value.Clone()),
    };
    static FieldDef Clone(FieldDef f) => new() { Class = f.Class, Pos = (float[])f.Pos.Clone(), Belt = f.Belt, Respawn = f.Respawn };
    static GasFieldDef Clone(GasFieldDef g) => new() { Pos = (float[])g.Pos.Clone(), Radius = g.Radius, Density = g.Density };
    static ShipGroupDef Clone(ShipGroupDef g) => new()
    {
        Role = g.Role, Faction = g.Faction, Owner = g.Owner, Sector = g.Sector, Credits = g.Credits, Cargo = g.Cargo, Count = g.Count, Model = g.Model,
    };
}
