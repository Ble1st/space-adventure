namespace SpaceSim.Core.Model;

/// <summary>
/// Ausbau Punkt 7 (docs/FORSCHUNG.md „Forschung Ausbau“): neue Projekte (Forschungsrezepte, Ware Medizin mit Pharmalabor, Werft-/Bohr-/Schild-/Nachladeboni),
/// Frühzugang für den mitfinanzierenden Spieler und Rückschritt beim Verlust der letzten Forschungsstation. Code-Vorgabe AUS: dann nimmt der WorldBuilder die
/// neuen Inhalte heraus (<see cref="Content.ResearchExpansionContent"/>) und nichts der neuen Regeln wirkt — die Welt ist bitgleich zum Stand davor.
/// Die Standardwelt schaltet alles an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Neue Inhalte: Projekte, Medizin, Pharmalabor, Forschungsrezepte, Boni „shield“ und „shipPrice“.</summary>
    public bool ResearchExpansion;

    /// <summary>Frühzugang: wer mindestens <see cref="ResearchEarlyAccessShare"/> der FP eines Projekts mitfinanziert, bekommt es früher.</summary>
    public bool ResearchEarlyAccess;
    /// <summary>Nötiger Anteil der vom Spieler bezahlten FP an den Projektpunkten.</summary>
    public float ResearchEarlyAccessShare = 0.25f;
    /// <summary>So viele Ticks vor dem (nominellen) Abschluss bei der forschenden Fraktion bekommt der Spieler das Projekt.</summary>
    public int ResearchEarlyAccessTicks = 6000;

    /// <summary>Rückschritt: verliert eine Fraktion ihre letzte Forschungsstation, verliert ihr laufendes Projekt einen Teil seines Fortschritts.</summary>
    public bool ResearchRegression;
    /// <summary>Anteil des Fortschritts des laufenden Projekts, der dabei verloren geht.</summary>
    public float ResearchRegressionShare = 0.5f;
}
