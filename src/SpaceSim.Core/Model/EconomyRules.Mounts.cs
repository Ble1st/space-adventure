namespace SpaceSim.Core.Model;

/// <summary>
/// Feste Stellungen, Schusslinie und riesige Stationstürme (docs/KAMPF.md „Feste Stellungen, Schusslinie, Raketenwerfer-Sitz“).
/// Code-Vorgabe = alte Regel, die Standardwelt schaltet ein.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Feste Stellungen (Slotbogen &lt; 360) drehen nicht: ohne Ausrichtzeit, feuern, sobald das Ziel im Bogen liegt (nur mit <see cref="TurretTracking"/> wirksam).</summary>
    public bool FixedMounts;
    /// <summary>Eine Stellung am Rand des Rumpfs feuert nicht durch den eigenen Rumpf (Montagepunkte aus <c>Content/mounts.json</c>); eine andere Stellung übernimmt.</summary>
    public bool LineOfFire;
    /// <summary>Schussrichtung gilt als „in den Rumpf“, wenn ihr normiertes Skalarprodukt mit der Außennormalen der Stellung unter diesem Wert liegt (−0.1 ≈ 96°).</summary>
    public float LineOfFireInward = -0.1f;
    /// <summary>Nur Stellungen mit normiertem Randabstand ab diesem Wert prüfen (innen liegende, z. B. Rückentürme, schießen über den Rumpf).</summary>
    public float LineOfFireRim = 0.55f;
    /// <summary>Riesige Stationstürme tragen das <see cref="StationGiantFactor"/>-Fache des Schadens der L-Waffe (Inhalt, <c>Content/GiantGunContent</c>).</summary>
    public bool StationGiantGuns;
    /// <summary>Vielfaches des Schadens der L-Waffe für riesige Stationsgeschütze.</summary>
    public float StationGiantFactor = 3f;
}
