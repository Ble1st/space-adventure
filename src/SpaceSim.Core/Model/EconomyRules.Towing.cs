namespace SpaceSim.Core.Model;

/// <summary>
/// Abschleppen per Traktorstrahl (docs/SCHIFFSSLOTS.md Abschnitt 15). Code-Vorgabe AUS, die Standardwelt schaltet es an. Aus = der Strahl zieht nur Erzbrocken/Fracht wie
/// bisher. An, aber niemand schleppt = die Welt ist bitgleich (der Zustand <see cref="Universe.Tows"/> bleibt leer und fließt dann weder in Speicherstand noch Hash).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter: das aktive Spielerschiff darf mit einem Traktorstrahl-Modul andere Schiffe abschleppen (<see cref="Flight.Towing"/>).</summary>
    public bool Towing;
    /// <summary>Ruhelänge des Seils in Einheiten: so nah hängt das gezogene Schiff hinter dem ziehenden.</summary>
    public float TowRopeRest = 16f;
    /// <summary>Reißlänge als Vielfaches der Strahlreichweite des Moduls (<c>tractorRange</c>): länger = das Seil reißt.</summary>
    public float TowBreakFactor = 1.5f;
    /// <summary>Gleichstandsband des Kräftemessens: Schub (dann Masse) näher als dieser Anteil beieinander = Patt.</summary>
    public float TowTie = 0.05f;
    /// <summary>Mindesttempo des ziehenden Schiffs als Anteil seines Tempos ohne Last (ein siegreicher Schlepper kommt immer von der Stelle).</summary>
    public float TowMinSpeedShare = 0.12f;
    /// <summary>Einholtempo des Seils (Einheiten/s), solange das gezogene Schiff noch nicht in Ruhelänge hängt; mindestens das 1,5-Fache des Schlepptempos.</summary>
    public float TowReelSpeed = 25f;
    /// <summary>Strafe (Credits) für das Abschleppen eines fremden, nicht herrenlosen Schiffs (Verbrechen „theft“; Fahndungshitze = Vorgabe 1 für unbekannte Schlüssel).</summary>
    public float TowTheftFine = 600f;
}
