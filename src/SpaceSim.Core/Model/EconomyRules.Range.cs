namespace SpaceSim.Core.Model;

/// <summary>
/// Reichweiten und Trefferkurve (docs/KAMPF.md „Reichweiten und Trefferkurve“): drei Schalter, Code-Vorgabe AUS = alte Regel (Welt bitgleich), die Standardwelt
/// schaltet ein. Gespeichert wie alle Regeln (additiv, v17).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Größere Waffenreichweiten (Modulwerte aus der Weltdatei). Aus: <see cref="Content.RangeContent.Strip"/> setzt die alten Werte zurück.</summary>
    public bool RangeScaleV2;

    /// <summary>Neue Trefferkurve (<see cref="Combat.Hit.Chance"/>): Abfall erst nach der wirksamen Reichweite, Zielgröße gegen Auflösung, Querbewegung.</summary>
    public bool HitCurveV2;
    /// <summary>Abfall der Abstandskurve am Ende der Reichweite: 1 − Abfall · s².</summary>
    public float HitCurveFalloff = 0.65f;
    /// <summary>Skalierung der Grundtreffsicherheit (kurze Duelle bleiben ähnlich lang).</summary>
    public float HitCurveAccuracyScale = 0.86f;
    /// <summary>Nenner der Querbewegung: D = Quertempo · (Zielverzug + Flugzeit) / (Faktor · Zielradius).</summary>
    public float HitCurveLateralK = 1.6f;
    /// <summary>Energiewaffen eines NPC feuern erst ab dieser Trefferchance (nur mit <see cref="RoleDistances"/>).</summary>
    public float EnergyMinHitChance = 0.25f;

    /// <summary>Bevorzugter Gefechtsabstand je Rolle (<see cref="Combat.CombatSense.Preferred"/>) und Rückzug nach der Gegnerchance statt nach der Waffenreichweite.</summary>
    public bool RoleDistances;
    /// <summary>Anteil der nach Schadensleistung gewichteten wirksamen Reichweite je Größe S, M, L, XL.</summary>
    public List<float> RoleDistanceShares = new() { 0.4f, 0.65f, 0.57f, 0.8f };
    /// <summary>Anteile je Klassenschlüssel (überschreiben die Größe).</summary>
    public Dictionary<string, float> RoleDistanceByClass = new() { ["missile_boat"] = 1f };
    /// <summary>Mindestabstand in Schiffslängen.</summary>
    public float RoleDistanceMinLengths = 2.5f;
    /// <summary>Höchstabstand als Anteil der größten wirksamen Reichweite.</summary>
    public float RoleDistanceMaxShare = 0.8f;
    /// <summary>Ein Rückzug gilt als gelungen, wenn die beste Trefferchance des Gegners darunter liegt.</summary>
    public float RetreatChance = 0.3f;
}
