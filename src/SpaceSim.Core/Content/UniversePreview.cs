namespace SpaceSim.Core.Content;

/// <summary>Art eines Sektors in der Vorschau des Zufallsuniversums.</summary>
public enum PreviewSectorKind { Empire, Unowned, Bandit, JumpOnly }

/// <summary>Ein Sektor der Vorschau: Rasterlage (X, Y ≥ 0), Besitz (0 = herrenlos), Art, Hauptstadt, Piratenversteck, Banditensitz, Planet, Farbe (#RRGGBB).</summary>
public sealed record PreviewSector(int Id, string Name, int X, int Y, int Owner, PreviewSectorKind Kind, bool Capital, bool PirateHideout, bool BanditSeat,
    string? Planet, bool Nebula, float Scale, int Stations, int Belts, bool GasField, bool Shipyard, string Color);

/// <summary>Eine Fraktion der Vorschau (Reich oder Banditen): Name und Kürzel wie im gebauten Universum, Farbe (#RRGGBB), Hauptstadt (Sektor-Id).</summary>
public sealed record PreviewFaction(int Id, string Name, string Tag, string Kind, string Color, bool Bandit, int Capital, int Sectors, float Aggression, bool PlayerStart);

/// <summary>Eine kleine Piratengruppe der Vorschau mit dem Sektor ihres Verstecks.</summary>
public sealed record PreviewPirates(string Key, string Name, string Tag, int Sector);

/// <summary>Tor- oder Wurmlochverbindung zweier Sektoren (A &lt; B bei Toren); <see cref="MainRoute"/> = Hauptroute (Spannbaum).</summary>
public sealed record PreviewLink(int A, int B, bool MainRoute);

/// <summary>
/// Vorschau des Zufallsuniversums (<see cref="UniverseGenerator.Preview(UniverseGeneratorOptions)"/>): alles, was die Oberfläche vor dem Start zeichnen
/// muss — ohne Lageberechnung und ohne Simulation. <see cref="Width"/>/<see cref="Height"/> = Rastergröße (Felder), <see cref="PlayerSector"/> =
/// Hauptstadt von Reich 1 (Startsektor ohne Startpaket), <see cref="Code"/> = teilbarer Weltcode.
/// </summary>
public sealed record UniversePreview(UniverseGeneratorOptions Options, string Code, IReadOnlyList<PreviewSector> Sectors, IReadOnlyList<PreviewFaction> Factions,
    IReadOnlyList<PreviewPirates> Pirates, IReadOnlyList<PreviewLink> Gates, IReadOnlyList<PreviewLink> Wormholes, int PlayerSector, int Width, int Height,
    int Stations, int DeadEnds);

/// <summary>Farben der Fraktionen (#RRGGBB) für Karten und Vorschau; die ersten vier entsprechen der bisherigen Kartendarstellung.</summary>
public static class FactionPalette
{
    public const string Unowned = "#999aa6", Bandit = "#ff4d40", Player = "#4df2ff";
    static readonly string[] Colors =
    {
        "#59b3ff", "#ffb34d", "#80ff80", "#e680e6", "#ffe666", "#4de6d1", "#ff8099", "#b399ff", "#a6e64d", "#e6a673", "#66a3e6", "#d1d1ff",
    };

    /// <summary>Farbe einer Fraktion nach Id; Banditen rot, 0 grau.</summary>
    public static string Hex(int factionId, bool bandit = false) =>
        bandit ? Bandit : factionId <= 0 ? Unowned : factionId >= Model.ActorId.FirstGenerated ? Player : Colors[(factionId - 1) % Colors.Length];
}
