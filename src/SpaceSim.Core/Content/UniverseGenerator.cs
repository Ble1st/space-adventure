using SpaceSim.Core.Model;

namespace SpaceSim.Core.Content;

/// <summary>Einstellungen des Zufallsuniversums (Ausbau Punkt 18).</summary>
public sealed class UniverseGeneratorOptions
{
    /// <summary>Saat der Karte — dieselbe Saat ergibt dieselbe Welt (Karte, Stationen, Schiffe) und ist zugleich der Welt-Seed.</summary>
    public ulong Seed { get; set; } = 1;
    /// <summary>Sektoren mit Toren (ohne Sprungsektoren), <see cref="UniverseGenerator.MinSectors"/>–<see cref="UniverseGenerator.MaxSectors"/>; Standard 11 wie die feste Karte.</summary>
    public int Sectors { get; set; } = UniverseGenerator.DefaultSectors;
    /// <summary>Torlose Sprungsektoren (1–2); 0 = zufällig 1 oder 2.</summary>
    public int JumpOnly { get; set; }
}

/// <summary>
/// Ausbau Punkt 18 (docs/ZUFALLSKARTE.md): Zufallsuniversum. Erzeugt aus Saat und Einstellungen eine Weltbeschreibung (<see cref="WorldDef"/>), die über den
/// normalen <see cref="WorldBuilder.Build"/> läuft — alle Regeln, Schalter und Prüfungen gelten unverändert. Waren, Module, Schiffsklassen und -modelle,
/// Stationstypen, Forschung, Fraktionen und Regeln kommen aus der Standardwelt; erzeugt werden die Geografie (Raster, Maßstäbe, Tore mit Ringen und
/// Hauptrouten-Spannbaum, Sackgassen, Wurmlöcher, Sprungsektoren, Sonnen, Himmel, Nebel, Gasfelder, Gürtel), die Besitzverhältnisse und die Verteilung
/// und Lage aller Stationen und Gründerschiffe.
/// <para>
/// Wirtschaftsprofile: die Wirtschaftsstationen der Standardwelt sind je Sektor gebündelt (z. B. Erzhütten am Gürtel, Kolonie mit Farm am Planeten) — diese
/// Bündel („Vorlagen“) wandern als Ganzes auf zufällige Sektoren; bei weniger Sektoren werden Vorlagen zusammengelegt, bei mehr verdoppelt. So bleibt die
/// geeichte Produktionskette vollständig, die Karte aber neu. Regierungsstationen (Hauptquartier, Sektor-HQ, Forschung, Wache, Satelliten, Stellungen),
/// Piratenversteck, Banditensitz und Grenzsektor verteilt der Generator nach dem erzeugten Besitz.
/// </para>
/// Rein, kein Datei-Zugriff, kein <c>System.Random</c>: aller Zufall aus einem <see cref="DeterministicRng"/> der Saat.
/// </summary>
public static class UniverseGenerator
{
    public const int MinSectors = 8, MaxSectors = 16, DefaultSectors = 11;

    /// <summary>Baut ein Zufallsuniversum direkt (Saat = Welt-Seed); <paramref name="startOption"/> wie bei <see cref="WorldBuilder.Build"/>.</summary>
    public static Universe Build(UniverseGeneratorOptions o, string? startOption = null) => WorldBuilder.Build(Generate(o), null, startOption);

    /// <summary>Kurzform: Saat und Sektorzahl.</summary>
    public static WorldDef Generate(ulong seed, int sectors = DefaultSectors) => Generate(new UniverseGeneratorOptions { Seed = seed, Sectors = sectors });

    /// <summary>Erzeugt die Weltbeschreibung aus der eingebetteten Standardwelt (Inhalte) und der Saat (Geografie).</summary>
    public static WorldDef Generate(UniverseGeneratorOptions o) => Generate(o, WorldBuilder.DefaultWorldJson());

    /// <summary>Wie <see cref="Generate(UniverseGeneratorOptions)"/> mit einer eigenen Inhaltsquelle (JSON einer Welt im Format der Standardwelt).</summary>
    public static WorldDef Generate(UniverseGeneratorOptions o, string baseJson)
    {
        if (o.Sectors < MinSectors || o.Sectors > MaxSectors) throw new WorldFormatException($"Zufallsuniversum: {o.Sectors} Sektoren — erlaubt {MinSectors}–{MaxSectors}");
        if (o.JumpOnly is < 0 or > 2) throw new WorldFormatException("Zufallsuniversum: 0–2 Sprungsektoren (0 = zufällig)");
        var def = WorldBuilder.Parse(baseJson);
        var g = new Gen(def, o);
        g.Run();
        return def;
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
        public float Scale;
        public string Name = "";
        // Platzierung (Grundmaßstab)
        public List<(Vec2 P, float R)> Blocks = new();
        public SectorDef Def = new();
    }

    static readonly string[] SectorNames =
    {
        "Alpha", "Beta", "Gamma", "Delta", "Epsilon", "Zeta", "Theta", "Kappa", "Lambda", "Sigma", "Tau", "Omega", "Borealis", "Vesta",
        "Hephaistos", "Aurelia", "Nebelmark", "Kalypso", "Orion", "Cygnus", "Lyra", "Draco", "Vega", "Rigel", "Altair", "Kastor", "Pollux",
        "Antares", "Ceres", "Juno", "Pallas", "Thule", "Arkadia", "Hyperion", "Rhea", "Phoebe", "Atlas", "Mira", "Deneb", "Sirius",
    };
    static readonly string[] JumpNames = { "Leere", "Ödnis", "Stille", "Weite", "Schatten", "Ferne" };
    static readonly string[] PlanetNames =
    {
        "Korvan", "Thalassa", "Elysion", "Tethys", "Nerea", "Okeanos", "Selva", "Halkyon", "Pyrene", "Ilios", "Damara", "Veridia", "Marisol", "Aerith",
    };
    static readonly string[] PlanetSkies = { "desert_planet", "earthlike_planet", "ice_planet", "earthlike_planet_close" };
    static readonly (string Kind, string Color)[] StarKinds = { ("white", "#f5f3ea"), ("blue", "#a8c8ff"), ("red", "#ff6b4a") };

    sealed class Gen
    {
        readonly WorldDef _d;
        readonly UniverseGeneratorOptions _o;
        readonly DeterministicRng _rng;
        readonly Dictionary<string, StationTypeDef> _types;
        readonly Dictionary<string, StationDef> _proto = new();
        readonly List<Tpl> _econ = new();
        Tpl? _bandit, _frontier, _jump;
        readonly List<(StationDef St, List<ShipGroupDef> Groups)> _hideouts = new();
        readonly List<ShipGroupDef> _factionGroups = new();   // Bauschiffe, Polizei der Staaten/Gilden
        readonly List<Cell> _cells = new();
        readonly List<Cell> _jumpCells = new();
        readonly List<(Cell A, Cell B, bool Main)> _links = new();
        readonly Dictionary<int, Cell> _capital = new();
        int _defaultEcon;
        int _banditFaction;
        int _nextStation = 1;

        public Gen(WorldDef d, UniverseGeneratorOptions o)
        {
            _d = d; _o = o;
            _rng = new DeterministicRng(o.Seed * 0x9E3779B97F4A7C15UL ^ 0x5EC7_0A1EUL);
            _types = d.StationTypes.ToDictionary(t => t.Key, StringComparer.Ordinal);
        }

        bool IsGov(string type) => _types.TryGetValue(type, out var t) && (t.Government is not null || t.Hideout);
        bool IsEcon(string type) => _types.TryGetValue(type, out var t) && t.Government is null && !t.Hideout;

        int Next(int n) => _rng.NextInt(n);
        float Range(float a, float b) => _rng.Range(a, b);
        void Shuffle<T>(List<T> list) { for (int i = list.Count - 1; i > 0; i--) { int j = Next(i + 1); (list[i], list[j]) = (list[j], list[i]); } }

        public void Run()
        {
            ExtractTemplates();
            BuildGrid();
            BuildLinks();
            AssignRoles();
            FixTemplateCount();
            AssignTemplates();
            EnsureOres();
            BuildSectors();
            PlaceAll();
            BuildShips();
            BuildPlayer();
            AdjustRules();
        }

        // ─── Vorlagen aus der Standardwelt ───
        void ExtractTemplates()
        {
            var gated = new HashSet<int>();
            foreach (var l in _d.Gates) { gated.Add(l.A.Sector); gated.Add(l.B.Sector); }
            var outlawFactions = _d.Factions.Where(f => string.Equals(f.Kind, "outlaw", StringComparison.OrdinalIgnoreCase)).Select(f => f.Id).ToHashSet();
            _banditFaction = outlawFactions.Count > 0 ? outlawFactions.Min() : 0;
            var bySector = new Dictionary<int, Tpl>();
            var hideoutActors = new Dictionary<string, (StationDef, List<ShipGroupDef>)>(StringComparer.Ordinal);
            foreach (var s in _d.Sectors)
            {
                foreach (var st in s.Stations) if (!_proto.ContainsKey(st.Type)) _proto[st.Type] = st;
                var t = new Tpl
                {
                    Origin = s.Name, Fields = s.Fields.Select(Clone).ToList(), Planet = s.Planet, Nebula = s.Nebula,
                    Gas = s.GasFields.Select(Clone).ToList(), Asteroids = s.Asteroids,
                };
                bySector[s.Id] = t;
                if (!gated.Contains(s.Id)) { _jump ??= t; continue; }
                if (outlawFactions.Contains(s.Owner))
                {
                    t.Stations = s.Stations.Select(Clone).ToList();
                    t.EconCount = t.Stations.Count(x => IsEcon(x.Type));
                    _bandit ??= t;
                    continue;
                }
                foreach (var st in s.Stations)
                {
                    if (st.Owner is { Length: > 0 } ok && _types.TryGetValue(st.Type, out var ht) && ht.Hideout)
                    { if (!hideoutActors.ContainsKey(ok)) hideoutActors[ok] = (Clone(st), new List<ShipGroupDef>()); }
                    else if (IsEcon(st.Type)) t.Stations.Add(Clone(st));
                }
                t.EconCount = t.Stations.Count;
                if (s.Owner == 0) { _frontier ??= t; continue; }
                _econ.Add(t);
            }
            _defaultEcon = _d.Sectors.SelectMany(s => s.Stations).Count(st => IsEcon(st.Type));
            // Schiffsgruppen zuordnen
            foreach (var gdef in _d.Ships)
            {
                var c = Clone(gdef);
                string owner = (c.Owner ?? "faction").ToLowerInvariant();
                if (owner == "free") { if (bySector.TryGetValue(c.Sector, out var t)) t.Groups.Add(c); }
                else if (owner == "faction")
                {
                    if (outlawFactions.Contains(c.Faction)) _bandit?.Groups.Add(c);
                    else _factionGroups.Add(c);
                }
                else
                {
                    // Piratengruppe: lebt in ihrem Versteck — liegt das im Banditensektor, gehört sie zur Banditen-Vorlage
                    var hs = _d.Sectors.FirstOrDefault(s => s.Stations.Any(x => x.Owner == c.Owner && _types.TryGetValue(x.Type, out var tt) && tt.Hideout));
                    if (hs is not null && outlawFactions.Contains(hs.Owner)) _bandit?.Groups.Add(c);
                    else if (hideoutActors.TryGetValue(c.Owner!, out var h)) h.Item2.Add(c);
                }
            }
            // Verstecke im Banditensektor gehören zur Banditen-Vorlage; die anderen werden eigens verteilt
            foreach (var (key, h) in hideoutActors)
            {
                var hs = _d.Sectors.First(s => s.Stations.Any(x => x.Owner == key && _types.TryGetValue(x.Type, out var tt) && tt.Hideout));
                if (!outlawFactions.Contains(hs.Owner)) _hideouts.Add(h);
            }
            _frontier ??= new Tpl { Origin = "Grenze", Fields = new() { new FieldDef { Class = "rare_rock", Belt = 12, Respawn = 90 }, new FieldDef { Class = "ice_rock", Belt = 12, Respawn = 90 } }, Asteroids = 35 };
            _jump ??= new Tpl { Origin = "Sprung", Fields = new() { new FieldDef { Class = "rare_rock", Belt = 16, Respawn = 70 }, new FieldDef { Class = "metal_rock", Belt = 14, Respawn = 80 } }, Nebula = true, Asteroids = 30 };
            if (_econ.Count == 0) throw new WorldFormatException("Zufallsuniversum: die Inhaltsquelle hat keine Wirtschaftssektoren");
        }

        // ─── Raster ───
        void BuildGrid()
        {
            int n = _o.Sectors;
            var taken = new HashSet<(int, int)> { (0, 0) };
            _cells.Add(new Cell { X = 0, Y = 0 });
            var dirs = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            while (_cells.Count < n)
            {
                // Kandidaten: freie Nachbarfelder, Gewicht nach Zahl der belegten Nachbarn (kompakte Karte mit Ringen), Breite höchstens 5
                var cand = new List<((int X, int Y) P, int W)>();
                int minX = _cells.Min(c => c.X), maxX = _cells.Max(c => c.X), minY = _cells.Min(c => c.Y), maxY = _cells.Max(c => c.Y);
                foreach (var c in _cells)
                    foreach (var (dx, dy) in dirs)
                    {
                        var p = (c.X + dx, c.Y + dy);
                        if (taken.Contains(p) || cand.Any(k => k.P == p)) continue;
                        int w2 = Math.Max(maxX, p.Item1) - Math.Min(minX, p.Item1) + 1, h2 = Math.Max(maxY, p.Item2) - Math.Min(minY, p.Item2) + 1;
                        int box = (int)MathF.Ceiling(MathF.Sqrt(n)) + 1;
                        if (w2 > box || h2 > box) continue;
                        int nb = dirs.Count(d2 => taken.Contains((p.Item1 + d2.Item1, p.Item2 + d2.Item2)));
                        cand.Add((p, nb == 1 ? 1 : nb == 2 ? 7 : 9));
                    }
                int sum = cand.Sum(k => k.W), r = Next(sum);
                foreach (var k in cand)
                {
                    if ((r -= k.W) >= 0) continue;
                    taken.Add(k.P);
                    _cells.Add(new Cell { X = k.P.X, Y = k.P.Y });
                    break;
                }
            }
            int ox = _cells.Min(c => c.X), oy = _cells.Min(c => c.Y);
            foreach (var c in _cells) { c.X -= ox; c.Y -= oy; }
            // Sprungsektoren: freie Rasterfelder mit mindestens einem Nachbarn (auch diagonal), bevorzugt am Rand (wenige Nachbarn)
            int jumps = _o.JumpOnly > 0 ? _o.JumpOnly : 1 + Next(2);
            var occupied = _cells.Select(c => (c.X, c.Y)).ToHashSet();
            for (int k = 0; k < jumps; k++)
            {
                var free = new List<((int X, int Y) P, int Nb)>();
                for (int x = -1; x <= _cells.Max(c => c.X) + 1; x++)
                    for (int y = -1; y <= _cells.Max(c => c.Y) + 1; y++)
                    {
                        if (occupied.Contains((x, y))) continue;
                        int nb = _cells.Count(c => Math.Abs(c.X - x) <= 1 && Math.Abs(c.Y - y) <= 1);
                        bool nearJump = _jumpCells.Any(j => Math.Abs(j.X - x) <= 1 && Math.Abs(j.Y - y) <= 1);
                        if (nb > 0 && !nearJump) free.Add(((x, y), nb));
                    }
                if (free.Count == 0) break;
                int best = free.Min(f => f.Nb);
                var pick = free.Where(f => f.Nb <= best + 1).ToList();
                var p = pick[Next(pick.Count)].P;
                occupied.Add(p);
                _jumpCells.Add(new Cell { X = p.X, Y = p.Y, JumpOnly = true, Role = "jump" });
            }
            // Ids in Lesereihenfolge (oben links zuerst), Sprungsektoren zuletzt
            int id = 1;
            foreach (var c in _cells.OrderBy(c => c.Y).ThenBy(c => c.X)) c.Id = id++;
            foreach (var c in _jumpCells) c.Id = id++;
            _cells.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        Cell? At(int x, int y) => _cells.FirstOrDefault(c => c.X == x && c.Y == y);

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
            var hub = _cells.OrderBy(c => Math.Abs(c.X - cx) + Math.Abs(c.Y - cy)).ThenBy(c => c.Id).First();
            var seen = new HashSet<Cell> { hub };
            var q = new Queue<Cell>(); q.Enqueue(hub);
            var tree = new List<(Cell, Cell)>();
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                var nbs = adj.Where(e => e.A == c || e.B == c).Select(e => e.A == c ? e.B : e.A).ToList();
                Shuffle(nbs);
                foreach (var nb in nbs)
                    if (seen.Add(nb)) { tree.Add((c, nb)); q.Enqueue(nb); }
            }
            foreach (var (a, b) in tree) Link(a, b, true);
            // Sackgassen: 1–2 Blätter des Baums bleiben Sackgasse (eine davon wird der Banditensektor)
            var leaves = _cells.Where(c => c.Links.Count == 1).ToList();
            Shuffle(leaves);
            int keep = Math.Min(leaves.Count, _cells.Count >= 11 ? 2 : 1);
            var deadEnds = leaves.Take(keep).ToHashSet();
            // Ringe: weitere Nachbarkanten, bis jeder Sektor außer den Sackgassen in einem Ring liegt (keine Brücke außer zu Sackgassen)
            var extra = adj.Where(e => !e.A.Links.Contains(e.B) && !deadEnds.Contains(e.A) && !deadEnds.Contains(e.B)).ToList();
            Shuffle(extra);
            int want = (int)MathF.Round((_cells.Count - 1) * 0.4f);
            int added = 0;
            foreach (var e in extra.ToList())
            {
                if (added >= want) break;
                Link(e.A, e.B, false); extra.Remove(e); added++;
            }
            for (int guard = 0; guard < 50; guard++)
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

        /// <summary>Brücken des Torgraphen: je Brücke der kleinere abgetrennte Teil.</summary>
        List<(Cell A, Cell B, List<Cell> Small)> Bridges()
        {
            var result = new List<(Cell, Cell, List<Cell>)>();
            foreach (var (a, b, _) in _links)
            {
                var part = new HashSet<Cell> { a };
                var q = new Queue<Cell>(); q.Enqueue(a);
                while (q.Count > 0)
                {
                    var c = q.Dequeue();
                    foreach (var nb in c.Links)
                        if (!(c == a && nb == b || c == b && nb == a) && part.Add(nb)) q.Enqueue(nb);
                }
                if (part.Contains(b)) continue;
                var other = _cells.Where(c => !part.Contains(c)).ToList();
                var small = part.Count <= other.Count ? part.OrderBy(c => c.Id).ToList() : other;
                result.Add((a, b, small));
            }
            return result.OrderBy(r => r.Item3.Count).ToList();
        }

        Dictionary<Cell, int> Hops(Cell from)
        {
            var d = new Dictionary<Cell, int> { [from] = 0 };
            var q = new Queue<Cell>(); q.Enqueue(from);
            while (q.Count > 0) { var c = q.Dequeue(); foreach (var nb in c.Links) if (!d.ContainsKey(nb)) { d[nb] = d[c] + 1; q.Enqueue(nb); } }
            return d;
        }

        // ─── Rollen: Banditen in einer Sackgasse, Grenzsektor, drei Fraktionsgebiete ───
        readonly List<Cell> _econCells = new();
        Cell _banditCell = null!, _frontierCell = null!;

        void AssignRoles()
        {
            var deadEnds = _cells.Where(c => c.Links.Count == 1).ToList();
            var center = _cells.OrderByDescending(c => c.Links.Count).ThenBy(c => c.Id).First();
            var fromCenter = Hops(center);
            _banditCell = (deadEnds.Count > 0 ? deadEnds : _cells).OrderByDescending(c => fromCenter[c]).ThenBy(_ => Next(1000)).First();
            _banditCell.Role = "bandit"; _banditCell.Owner = _banditFaction;
            var nearBandit = _banditCell.Links.ToHashSet();
            var frontierCand = _cells.Where(c => c.Role.Length == 0 && c.Links.Count >= 2 && !nearBandit.Contains(c)).ToList();
            if (frontierCand.Count == 0) frontierCand = _cells.Where(c => c.Role.Length == 0).ToList();
            int minDeg = frontierCand.Min(c => c.Links.Count); frontierCand = frontierCand.Where(c => c.Links.Count == minDeg).ToList();
            _frontierCell = frontierCand[Next(frontierCand.Count)];
            _frontierCell.Role = "frontier";
            foreach (var c in _cells.Where(c => c.Role.Length == 0)) { c.Role = "econ"; _econCells.Add(c); }

            // Fraktionen: Hauptstädte weit auseinander (Weiten im Torgraphen nur über Wirtschaftssektoren), Wachstum reihum
            var factions = _d.Factions.Where(f => f.Id != _banditFaction).Select(f => f.Id).OrderBy(x => x).ToList();
            int nf = Math.Min(factions.Count, Math.Max(1, _econCells.Count / 2));
            factions = factions.Take(nf).ToList();
            var dist = _econCells.ToDictionary(c => c, EconHops);
            var capPool = _econCells.Where(c => c.Links.Count(x => x.Role == "econ") >= 1).ToList(); if (capPool.Count < nf) capPool = _econCells.ToList();
            var caps = new List<Cell> { capPool[Next(capPool.Count)] };
            while (caps.Count < nf)
                caps.Add(capPool.Where(c => !caps.Contains(c)).OrderByDescending(c => caps.Min(k => dist[k].TryGetValue(c, out var h) ? h : 99)).ThenBy(c => c.Id).First());
            // Kapital von Fraktion 1 ist die erste gewählte
            var quota = new int[nf];
            int e = _econCells.Count;
            for (int i = 0; i < nf; i++) quota[i] = e / nf + (i < e % nf ? 1 : 0);
            var frontiers = new List<Queue<Cell>>();
            for (int i = 0; i < nf; i++)
            {
                caps[i].Owner = factions[i];
                _capital[factions[i]] = caps[i];
                frontiers.Add(new Queue<Cell>(new[] { caps[i] }));
            }
            var count = new int[nf]; for (int i = 0; i < nf; i++) count[i] = 1;
            bool progress = true;
            while (progress)
            {
                progress = false;
                for (int i = 0; i < nf; i++)
                {
                    if (count[i] >= quota[i]) continue;
                    while (frontiers[i].Count > 0)
                    {
                        var c = frontiers[i].Peek();
                        var nb = c.Links.Where(x => x.Role == "econ" && x.Owner == 0).OrderBy(x => x.Id).ToList();
                        if (nb.Count == 0) { frontiers[i].Dequeue(); continue; }
                        var pick = nb[Next(nb.Count)];
                        pick.Owner = factions[i]; count[i]++; frontiers[i].Enqueue(pick); progress = true;
                        break;
                    }
                }
            }
            // Reste (abgeschnitten): an eine benachbarte Fraktion, sonst Fraktion 1
            for (int guard = 0; guard < 20 && _econCells.Any(c => c.Owner == 0); guard++)
                foreach (var c in _econCells.Where(c => c.Owner == 0))
                    c.Owner = c.Links.Where(x => x.Owner != 0 && x.Role == "econ").Select(x => x.Owner).OrderBy(x => x).FirstOrDefault();
            foreach (var c in _econCells.Where(c => c.Owner == 0)) c.Owner = factions[0];
            // jede Fraktion mindestens zwei Sektoren: Grenzsektoren von größeren Nachbarn übernehmen (deren Gebiet bleibt zusammenhängend)
            for (int guard = 0; guard < 40; guard++)
            {
                int poor = factions.FirstOrDefault(f => _econCells.Count(c => c.Owner == f) < 2);
                if (poor == 0) break;
                var mine = _econCells.Where(c => c.Owner == poor).ToHashSet();
                var steal = _econCells
                    .Where(c => c.Owner != poor && !_capital.ContainsValue(c) && c.Links.Any(mine.Contains)
                                && _econCells.Count(x => x.Owner == c.Owner) > 2)
                    .OrderBy(c => StaysConnected(c) ? 0 : 1).ThenBy(c => c.Id).FirstOrDefault();
                steal ??= _econCells.Where(c => c.Owner != poor && !_capital.ContainsValue(c) && _econCells.Count(x => x.Owner == c.Owner) > 2).OrderBy(c => c.Id).FirstOrDefault();
                if (steal is null) break;
                steal.Owner = poor;
            }
        }

        bool StaysConnected(Cell without)
        {
            var rest = _econCells.Where(c => c.Owner == without.Owner && c != without).ToList();
            if (rest.Count == 0) return false;
            var seen = new HashSet<Cell> { rest[0] }; var q = new Queue<Cell>(seen);
            while (q.Count > 0) foreach (var nb in q.Dequeue().Links) if (nb != without && nb.Owner == without.Owner && seen.Add(nb)) q.Enqueue(nb);
            return seen.Count == rest.Count;
        }

        Dictionary<Cell, int> EconHops(Cell from)
        {
            var d = new Dictionary<Cell, int> { [from] = 0 };
            var q = new Queue<Cell>(); q.Enqueue(from);
            while (q.Count > 0) { var c = q.Dequeue(); foreach (var nb in c.Links) if (nb.Role == "econ" && !d.ContainsKey(nb)) { d[nb] = d[c] + 1; q.Enqueue(nb); } }
            return d;
        }

        // ─── Vorlagen auf die Zahl der Wirtschaftssektoren bringen ───
        void FixTemplateCount()
        {
            int e = _econCells.Count;
            var list = _econ.ToList();
            // mehr Sektoren: Vorlagen verdoppeln (in zufälliger Reihenfolge)
            var order = _econ.ToList(); Shuffle(order);
            for (int i = 0; list.Count < e; i++)
            {
                var src = order[i % order.Count];
                var copy = new Tpl
                {
                    Origin = src.Origin + "*", Stations = src.Stations.Select(Clone).ToList(), Fields = src.Fields.Select(Clone).ToList(), Planet = src.Planet,
                    Nebula = src.Nebula, Gas = src.Gas.Select(Clone).ToList(), Asteroids = src.Asteroids, Groups = src.Groups.Select(Clone).ToList(), EconCount = src.EconCount,
                };
                list.Add(copy);
            }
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
            _econ.Clear(); _econ.AddRange(list);
        }

        static bool HasYard(Tpl t) => t.Stations.Any(s => s.Type == "shipyard");

        void AssignTemplates()
        {
            var tpls = _econ.ToList();
            Shuffle(tpls);
            for (int i = 0; i < _econCells.Count; i++) _econCells[i].Tpl = tpls[i];
            // Werften nicht in Sackgassen: tauschen mit einem Sektor ohne Werft, der keine Sackgasse ist
            foreach (var c in _econCells.Where(c => c.Links.Count == 1 && HasYard(c.Tpl!)).ToList())
            {
                var swap = _econCells.FirstOrDefault(o => o.Links.Count > 1 && !HasYard(o.Tpl!));
                if (swap is not null) (c.Tpl, swap.Tpl) = (swap.Tpl, c.Tpl);
            }
            _banditCell.Tpl = _bandit ?? new Tpl { Origin = "Banditen" };
            _frontierCell.Tpl = _frontier;
            foreach (var j in _jumpCells) j.Tpl = _jump;
        }

        /// <summary>Jedes Erz der Inhaltsquelle in mindestens zwei Tor-Sektoren (fehlt es, bekommt ein Sektor mit weniger als zwei Gürteln einen dazu).</summary>
        void EnsureOres()
        {
            foreach (var c in _cells.Concat(_jumpCells)) c.Tpl!.Fields = c.Tpl.Fields.Select(Clone).ToList();   // eigene Kopien je Sektor
            foreach (var cls in _d.AsteroidClasses.Select(a => a.Key))
            {
                for (int guard = 0; guard < 4; guard++)
                {
                    int n = _cells.Count(c => c.Tpl!.Fields.Any(f => f.Class == cls));
                    if (n >= 2) break;
                    var cand = _cells.Where(c => c.Tpl!.Fields.Count < 2 && !c.Tpl.Fields.Any(f => f.Class == cls) && c.Role != "bandit").ToList();
                    if (cand.Count == 0) break;
                    cand[Next(cand.Count)].Tpl!.Fields.Add(new FieldDef { Class = cls, Belt = 12, Respawn = 90 });
                }
            }
        }

        // ─── Sektoren: Namen, Maßstab, Planeten, Himmel ───
        void BuildSectors()
        {
            var names = SectorNames.ToList(); Shuffle(names);
            var jnames = JumpNames.ToList(); Shuffle(jnames);
            var pnames = PlanetNames.ToList(); Shuffle(pnames);
            var psky = PlanetSkies.ToList(); Shuffle(psky);
            int ni = 0, pi = 0, si = 0;
            _d.Sectors.Clear();
            foreach (var c in _cells.Concat(_jumpCells))
            {
                var t = c.Tpl!;
                c.Name = c.JumpOnly ? jnames[(c.Id) % jnames.Count] : names[ni++ % names.Count];
                c.Scale = c.JumpOnly ? MathF.Round(Range(3f, 5f), 1) : MathF.Round(Range(3f, 8f), 1);
                var sd = new SectorDef
                {
                    Id = c.Id, Name = "Sektor " + c.Name, Owner = c.Owner, Map = new float[] { c.X, c.Y }, Scale = c.Scale, Asteroids = t.Asteroids,
                    Nebula = c.JumpOnly || t.Nebula, Fields = t.Fields.Select(Clone).ToList(),
                };
                if (t.Planet is not null)
                {
                    sd.Planet = new PlanetDef { Name = pnames[pi++ % pnames.Count], Color = t.Planet.Color, Radius = t.Planet.Radius };
                    sd.Skybox = psky[si++ % psky.Count];
                    sd.SkyboxYaw = sd.Skybox == "earthlike_planet_close" ? 16 : 12;
                }
                c.Def = sd;
                _d.Sectors.Add(sd);
            }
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
                a.Blocks.Add((pa, 10f)); b.Blocks.Add((pb, 10f));
                gid += 2;
            }
            // Wurmlöcher: zwei Paare zwischen Sektoren, die im Raster und im Torgraphen weit auseinander liegen (nie Banditen- oder Sprungsektoren)
            if (_d.Rules?.Wormholes == true)
            {
                var pool = _cells.Where(c => c.Role is "econ" or "frontier").ToList();
                var used = new HashSet<Cell>();
                for (int k = 0; k < 2; k++)
                {
                    var pairs = new List<(Cell, Cell)>();
                    foreach (var a in pool)
                    {
                        if (used.Contains(a)) continue;
                        var h = Hops(a);
                        foreach (var b in pool)
                            if (b.Id > a.Id && !used.Contains(b) && h.TryGetValue(b, out var hb) && hb >= 3 && Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) >= 2) pairs.Add((a, b));
                    }
                    if (pairs.Count == 0) break;
                    var (wa, wb) = pairs[Next(pairs.Count)];
                    used.Add(wa); used.Add(wb);
                    var pa = FreeDiagonal(wa); var pb = FreeDiagonal(wb);
                    _d.Wormholes.Add(new WormholeDef { A = new GateEndDef { Id = gid, Sector = wa.Id, Pos = Arr(pa) }, B = new GateEndDef { Id = gid + 1, Sector = wb.Id, Pos = Arr(pb) } });
                    wa.Blocks.Add((pa, 10f)); wb.Blocks.Add((pb, 10f));
                    gid += 2;
                }
            }
            foreach (var c in _cells.Concat(_jumpCells)) PlaceFields(c);
            PlaceStations();
            foreach (var c in _cells.Concat(_jumpCells)) PlaceSun(c);
        }

        Vec2 GatePos(Cell from, Cell to)
        {
            var dir = new Vec2(to.X - from.X, to.Y - from.Y);
            var perp = new Vec2(-dir.Y, dir.X);
            return dir * Range(140f, 160f) + perp * Range(-25f, 25f);
        }

        Vec2 FreeDiagonal(Cell c)
        {
            var dirs = new[] { new Vec2(1, 1), new Vec2(-1, 1), new Vec2(1, -1), new Vec2(-1, -1) };
            var best = dirs.Select(d => d * 150f).OrderByDescending(p => c.Blocks.Count == 0 ? 999f : c.Blocks.Min(b => Vec2.Distance(p, b.P))).First();
            return best;
        }

        void PlaceFields(Cell c)
        {
            var sd = c.Def;
            foreach (var f in sd.Fields)
            {
                Vec2 p = default;
                for (int tries = 0; tries < 400; tries++)
                {
                    float rad = Range(70f, 115f + tries * 0.2f);
                    p = Vec2.FromAngle(Range(0f, MathF.Tau)) * rad;
                    if (c.Blocks.All(b => Vec2.Distance(p, b.P) > 86f + 12f) && sd.Fields.TakeWhile(x => x != f).All(x => Vec2.Distance(p, V(x.Pos)) > 150f)) break;
                }
                f.Pos = Arr(p);
            }
            foreach (var f in sd.Fields) c.Blocks.Add((V(f.Pos), Mining.MiningRules.BeltRadius));
            sd.GasFields = new List<GasFieldDef>();
            var gas = c.Tpl!.Gas.Count > 0 ? c.Tpl.Gas.Take(1).Select(Clone).ToList() : c.JumpOnly ? new List<GasFieldDef> { new() { Radius = 40, Density = 1.5f } } : new();
            foreach (var g in gas)
            {
                Vec2 p = default;
                for (int tries = 0; tries < 400; tries++)
                {
                    p = Vec2.FromAngle(Range(0f, MathF.Tau)) * Range(150f, 200f + tries * 0.3f);
                    if (c.Blocks.All(b => Vec2.Distance(p, b.P) > b.R + g.Radius + 15f)) break;
                }
                g.Pos = Arr(p);
                sd.GasFields.Add(g);
                c.Blocks.Add((p, g.Radius));
            }
        }

        void PlaceStations()
        {
            var factions = _capital.Keys.OrderBy(x => x).ToList();
            // Wirtschaftsstationen der Vorlagen; Banditensektor mit seinen Stationen
            foreach (var c in _cells)
                foreach (var st in c.Tpl!.Stations) Add(c, st, keepName: c.Role == "bandit");
            // Regierungsstationen nach Besitz
            foreach (var f in factions)
            {
                var cap = _capital[f];
                var owned = _econCells.Where(x => x.Owner == f).OrderBy(x => x.Id).ToList();
                Add(cap, Proto("headquarters", "Hauptquartier – {owner}"), keepName: true);
                Add(cap, Proto("research_station", "Forschungsinstitut – {owner}"), keepName: true);
                Add(cap, Proto("satellite_sensor", null));
                foreach (var c in owned.Where(x => x != cap)) Add(c, Proto("sector_hq", null));
                var nonCap = owned.Where(x => x != cap).ToList();
                var plat = nonCap.Count > 0 ? nonCap[Next(nonCap.Count)] : cap;
                Add(plat, Proto("platform_light", null));
            }
            // eine Polizeiwache bei der größten Fraktion (nicht in der Hauptstadt)
            if (factions.Count > 0)
            {
                var f1 = factions[0];
                var nonCap = _econCells.Where(x => x.Owner == f1 && x != _capital[f1]).OrderBy(x => x.Id).ToList();
                Add(nonCap.Count > 0 ? nonCap[Next(nonCap.Count)] : _capital[f1], Proto("police_station", null));
            }
            // Piratenverstecke: in Grenzsektoren einer Fraktion (Nachbar von Grenze oder Banditen), nicht in Hauptstädten, am Rand
            var used = new HashSet<Cell>();
            foreach (var (st, groups) in _hideouts)
            {
                var cand = _econCells.Where(c => !_capital.ContainsValue(c) && !used.Contains(c) && c.Links.Any(x => x == _frontierCell || x == _banditCell)).ToList();
                if (cand.Count == 0) cand = _econCells.Where(c => !_capital.ContainsValue(c) && !used.Contains(c)).ToList();
                if (cand.Count == 0) cand = _econCells.ToList();
                var c = cand[Next(cand.Count)];
                used.Add(c);
                var h = Clone(st);
                Add(c, h, keepName: true, far: true);
                foreach (var g in groups) { var gg = Clone(g); gg.Sector = c.Id; _extraGroups.Add(gg); }
            }
        }
        readonly List<ShipGroupDef> _extraGroups = new();

        StationDef Proto(string type, string? name)
        {
            var st = _proto.TryGetValue(type, out var p) ? Clone(p) : new StationDef { Type = type, Essential = true, Credits = 0 };
            st.Owner = null;
            if (name is not null) st.Name = name;
            else st.Name = "";
            return st;
        }

        void Add(Cell c, StationDef st, bool keepName = false, bool far = false)
        {
            if (!_types.TryGetValue(st.Type, out var type)) return;
            float r = type.Radius ?? StationSizes.Radius(StationSizes.Parse(type.Size));
            st.Id = _nextStation++;
            if (!keepName || st.Name.Length == 0)
            {
                string baseName = type.Name + " " + c.Name;
                string name = baseName;
                int n = 2;
                while (c.Def.Stations.Any(x => x.Name == name)) name = baseName + " " + Roman(n++);
                st.Name = name;
            }
            st.Pos = Arr(FindSpot(c, r, far));
            c.Def.Stations.Add(st);
            c.Blocks.Add((V(st.Pos), r));
        }

        static string Roman(int n) => n switch { 2 => "II", 3 => "III", 4 => "IV", 5 => "V", _ => n.ToString() };

        /// <summary>Freier Platz mit den Abständen der Standardwelt: Gürtelmitte ≥ Radius + 86, Tor ≥ Radius + 35, Station ≥ Summe der Radien + 20 (je mit Rand).</summary>
        Vec2 FindSpot(Cell c, float r, bool far)
        {
            float lim = far ? 230f : 165f;
            for (int ring = 0; ring < 40; ring++, lim += 12f)
                for (int tries = 0; tries < 300; tries++)
                {
                    Vec2 p = far ? Vec2.FromAngle(Range(0f, MathF.Tau)) * Range(lim - 40f, lim) : new Vec2(Range(-lim, lim), Range(-lim, lim));
                    if (Fits(c, p, r)) return p;
                }
            throw new WorldFormatException($"Zufallsuniversum: kein Platz für eine Station in Sektor {c.Name}");
        }

        bool Fits(Cell c, Vec2 p, float r)
        {
            foreach (var f in c.Def.Fields) if (Vec2.Distance(p, V(f.Pos)) <= r + 86f + 8f) return false;
            foreach (var g in c.Def.GasFields) if (Vec2.Distance(p, V(g.Pos)) <= r + g.Radius + 5f) return false;
            foreach (var st in c.Def.Stations)
            {
                var t = _types[st.Type];
                float rr = t.Radius ?? StationSizes.Radius(StationSizes.Parse(t.Size));
                if (Vec2.Distance(p, V(st.Pos)) <= r + rr + 20f + 6f) return false;
            }
            foreach (var e in GateEnds(c)) if (Vec2.Distance(p, e) <= r + 35f + 8f) return false;
            return true;
        }

        IEnumerable<Vec2> GateEnds(Cell c)
        {
            foreach (var l in _d.Gates) { if (l.A.Sector == c.Id) yield return V(l.A.Pos); if (l.B.Sector == c.Id) yield return V(l.B.Pos); }
            foreach (var w in _d.Wormholes) { if (w.A.Sector == c.Id) yield return V(w.A.Pos); if (w.B.Sector == c.Id) yield return V(w.B.Pos); }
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
                star = StarKinds[Next(StarKinds.Length)];
                bool neb = sd.Nebula || Next(2) == 0;
                sd.Skybox = $"{star.Kind}_local_star_{(neb ? "and" : "no")}_nebulae";
                sd.SkyboxYaw = Next(36) * 10f;
            }
            float radius = MathF.Round(Range(28f, 40f));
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
            var pos = bestDir * (bestD + Range(0f, 20f));
            sd.Sun = new SunDef { Pos = Arr(new Vec2(MathF.Round(pos.X), MathF.Round(pos.Y))), Radius = radius, Color = star.Color, Kind = star.Kind };
        }

        // ─── Schiffe ───
        void BuildShips()
        {
            var ships = new List<ShipGroupDef>();
            foreach (var c in _cells)
                foreach (var g in c.Tpl!.Groups) { var gg = Clone(g); gg.Sector = c.Id; ships.Add(gg); }
            foreach (var g in _factionGroups)
            {
                var gg = Clone(g);
                gg.Sector = _capital.TryGetValue(g.Faction, out var cap) ? cap.Id : _capital.Values.OrderBy(x => x.Id).First().Id;
                if (!_capital.ContainsKey(g.Faction)) gg.Faction = _capital.Keys.Min();
                ships.Add(gg);
            }
            ships.AddRange(_extraGroups);
            _d.Ships = ships;
        }

        // ─── Spieler und Startpakete ───
        void BuildPlayer()
        {
            var f1 = _capital.Keys.Min();
            var cap = _capital[f1];
            _d.Player.Faction = f1;
            _d.Player.Sector = cap.Id;
            Cell? With(Func<SectorDef, bool> pred, IEnumerable<Cell> pool) => pool.Where(c => pred(c.Def)).OrderBy(c => c.Id).FirstOrDefault();
            var owned = _econCells.OrderBy(c => c.Owner == f1 ? 0 : 1).ThenBy(c => c.Id).ToList();
            var yard = With(s => s.Stations.Any(x => x.Type == "shipyard"), owned.Where(c => c.Links.Contains(_frontierCell) || c.Links.Contains(_banditCell)))
                       ?? With(s => s.Stations.Any(x => x.Type == "shipyard"), owned) ?? cap;
            var trade = With(s => s.Stations.Any(x => x.Type == "trade_station"), owned)
                        ?? owned.OrderByDescending(c => c.Links.Count).ThenBy(c => c.Id).First();
            var mine = With(s => s.Fields.Any(f => f.Class == "metal_rock") && s.Stations.Any(x => x.Type == "steelworks"), owned)
                       ?? With(s => s.Fields.Count > 0, owned) ?? cap;
            var keep = new List<StartOptionDef>();
            foreach (var o in _d.Player.StartOptions.Where(o => o.Scenario is null))
            {
                switch (o.Key)
                {
                    case "fighter": o.Sector = yard.Id; o.Description = $"Kampfjäger an der Werft in {yard.Def.Name} — nah an Grenze und Gesetzlosen. Zufallsuniversum."; break;
                    case "trader": o.Sector = trade.Id; o.Description = $"Kleiner Frachter am Handelsplatz {trade.Def.Name}. Zufallsuniversum."; break;
                    case "miner": o.Sector = mine.Id; o.Description = $"Kontaktschürfer an den Gürteln von {mine.Def.Name}. Zufallsuniversum."; break;
                    default: o.Sector = cap.Id; break;
                }
                keep.Add(o);
            }
            _d.Player.StartOptions = keep;
        }

        // ─── Regeln an die Größe der Karte anpassen ───
        void AdjustRules()
        {
            var r = _d.Rules;
            if (r is null) return;
            int econ = _d.Sectors.SelectMany(s => s.Stations).Count(st => IsEcon(st.Type));
            float ratio = _defaultEcon > 0 ? econ / (float)_defaultEcon : 1f;
            r.MaxStations = Math.Max(econ, r.MaxStations + econ - _defaultEcon);
            int maxPer = _d.Sectors.Max(s => s.Stations.Count(st => IsEcon(st.Type)));
            r.MaxStationsPerSector = Math.Max(r.MaxStationsPerSector, maxPer + 1);
            r.MaxTraders = Math.Max(10, (int)MathF.Round(r.MaxTraders * ratio));
            r.MaxMiners = Math.Max(8, (int)MathF.Round(r.MaxMiners * ratio));
            if (r.MaxCollectors > 0) r.MaxCollectors = MathF.Max(2f, MathF.Round(r.MaxCollectors * ratio));
            if (r.BanditExpansionSectors.Count > 0) r.BanditExpansionSectors = new List<int> { _frontierCell.Id };
            _d.Seed = _o.Seed == 0 ? 1 : _o.Seed;
        }
    }

    // ─── Hilfen ───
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
