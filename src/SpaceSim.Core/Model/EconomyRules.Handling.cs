namespace SpaceSim.Core.Model;

/// <summary>
/// Wenden und Schub nach Schiffsgröße (docs/SCHIFFE.md „Wenden und Steuerdüsen“). Designer-Rückmeldung: Schiffe drehen zu schnell. Code-Vorgabe = alte Regel
/// (Spieler 3,2 rad/s = 183 Grad/s und fester Schub 40/60; NPC im Gefecht <see cref="CombatTurnRate"/> 120 Grad/s für alle); die Standardwelt schaltet ein.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Wendegeschwindigkeit nach Größenklasse (Grad je Sekunde S · M · L · XL) für Spieler, Gefechts-KI und Ansicht der NPC-Schiffe.</summary>
    public bool SizeTurnRates;
    /// <summary>Drehrate je Größenklasse in Grad/s (S, M, L, XL); fehlende Einträge: Vorgabe 120 · 75 · 40 · 25.</summary>
    public List<float> SizeTurnDeg = new() { 120f, 75f, 40f, 25f };
    /// <summary>Beschleunigung und Bremsen nach Schub/Masse des Schiffs (Spieler-Flugmodell und Triebwerksleuchten).</summary>
    public bool ThrustByMass;
    /// <summary>Beschleunigung (Einheiten/s²) = Faktor × Schub/Masse (Einheitsschiff 8 → 40, Träger 2,3 → 11,5).</summary>
    public float AccelPerThrustRatio = 5f;
    /// <summary>Untere/obere Grenze der Beschleunigung.</summary>
    public float AccelMin = 8f, AccelMax = 70f;
    /// <summary>Bremsen = Beschleunigung × Faktor (alt: 60 / 40).</summary>
    public float BrakeFactor = 1.5f;
}
