namespace SpaceSim.Core.Model;

/// <summary>
/// Baustellen-Paket (docs/POLITIK.md „Gründungen als Baustelle“): Büro, Firmensitz, Sektorbehörde, Hauptquartier und Polizeiwache des Spielers werden nicht mehr
/// fertig gekauft, sondern als Baustelle angelegt (Treuhandgeld, Stückliste, Bauschiff). Code aus = alter Weg (sofort fertig), Standardwelt an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>
    /// Hauptschalter: Gründungen des Spielers (Büro, Firmensitz, Sektorbehörde, Hauptquartier, Polizeiwache) legen eine Baustelle an; erst die fertige Station wirkt.
    /// Gilt nur mit <see cref="PlayerBuilding"/> (Bauschiffe des Spielers). KI-Gründungen bleiben unverändert.
    /// </summary>
    public bool FoundingSites;
    /// <summary>
    /// Der Spieler darf eine Polizeiwache (<see cref="PlayerPoliceType"/>) bauen — nur in einem Sektor, in dem er eine fertige eigene Sektorbehörde oder ein
    /// Hauptquartier hat (und mit <see cref="FoundingSites"/>).
    /// </summary>
    public bool PlayerPolice;
    /// <summary>Stationstyp der Spieler-Polizeiwache.</summary>
    public string PlayerPoliceType = "police_station";
    /// <summary>Höchstzahl eigener Polizeiwachen je Sektor (fertig oder im Bau).</summary>
    public int PlayerPolicePerSector = 1;
}
