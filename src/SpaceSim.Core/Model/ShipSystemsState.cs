namespace SpaceSim.Core.Model;

/// <summary>
/// Phase 23 (KAMPF.md Abschnitt 3.2): Leistungsverteilung eines Schiffs. Die Stellung verschiebt den Reaktorüberschuss zwischen Waffen (lädt die
/// Speicherbank), Schild (Regeneration) und Antrieb. <see cref="Balanced"/> teilt gleichmäßig. Der Spieler wählt sie über drei Tasten, NPCs später über
/// ihre Taktik (Phase 24).
/// </summary>
public enum PowerMode { Balanced, Weapons, Shield, Engine }

/// <summary>
/// Richtungsschilde: Ausrichtung des Schilds. <see cref="Balanced"/> = alle vier Sektoren gleich; sonst bekommt der genannte Sektor mehr Kapazität, der
/// gegenüberliegende weniger (<see cref="EconomyRules.ShieldFocusShare"/>). Die Zahlenwerte − 1 sind die Sektorindizes (0 vorne, 1 rechts, 2 hinten, 3 links).
/// </summary>
public enum ShieldFocus { Balanced, Front, Right, Back, Left }

/// <summary>
/// Phase 23 (KAMPF.md Abschnitt 3.1): Laufzeitzustand der Bordsysteme eines Schiffs, getrennt von Laderaum und Tank. Gespeichert werden die
/// <b>Fehlbeträge</b> gegenüber dem Höchstwert aus <see cref="ShipStats"/> (Schild, Speicherbank, Magazin): 0 = voll. So ist jedes neue Schiff ohne
/// weiteres Zutun voll, und ein unbeschädigtes Schiff hat nur Standardwerte (nichts im Spielstand, keine Rechenzeit).
/// </summary>
public sealed class ShipSystemsState
{
    /// <summary>Fehlender Schild (0 = voll); höchstens <see cref="ShipStats.Shield"/>.</summary>
    public float ShieldMissing;
    /// <summary>Fehlende Ladung der Speicherbank (0 = voll); höchstens <see cref="ShipStats.PowerStorage"/>.</summary>
    public float ChargeMissing;
    /// <summary>Fehlende Munition im Magazin (0 = voll); höchstens <see cref="ShipStats.AmmoCapacity"/>. Mit abgeschaltetem Schalter <c>ammoActive</c> gilt das Magazin als voll.</summary>
    public float AmmoMissing;
    /// <summary>Phase 28: fehlende Raketen im Raketenmagazin (0 = voll); höchstens <see cref="ShipStats.MissileCapacity"/>.</summary>
    public float MissilesMissing;
    /// <summary>
    /// Zustand je Slot 0..1 (Index = Slot). Fehlende Einträge (auch eine leere Liste) gelten als 1. Unter <see cref="EconomyRules.ModuleFailCondition"/>
    /// fällt das Modul aus (<see cref="ShipStats.Compute(ShipClass, IReadOnlyList{Module?}, IReadOnlyList{float}?, float)"/>). In Phase 23 senkt noch nichts
    /// den Zustand (Modulschaden kommt mit Phase 26); Modell, Spielstand, Hash und Wertberechnung sind vorbereitet.
    /// </summary>
    public List<float> Condition = new();
    /// <summary>Leistungsverteilung (Standard: ausgeglichen).</summary>
    public PowerMode Mode;
    /// <summary>Bis zu diesem Tick (ausschließlich) lädt der Schild nach einem Treffer nicht nach (KAMPF.md 3.3 „nach einer kurzen Pause“); 0 = keine Pause.</summary>
    public long ShieldPauseUntil;

    /// <summary>
    /// Phase 26 (KAMPF.md 3.3): brennende Module (Slot-Indizes, aufsteigend, ohne Doppel). Ein Brand frisst je Runde Zustand und etwas Hülle, bis er
    /// gelöscht ist, das Modul ausfällt oder das Schiff andockt (<see cref="Combat.FireSystem"/>).
    /// </summary>
    public List<int> Burning = new();

    /// <summary>
    /// Hitze (KAMPF.md „Hitze und Wärmeabfuhr“): angestaute Hitzeeinheiten (0 = kalt, höchstens die Wärmekapazität aus <see cref="Combat.Heat.Capacity"/>).
    /// Nur mit <see cref="EconomyRules.ShipHeat"/>; gespeichert und gehasht nur, wenn gesetzt.
    /// </summary>
    public float Heat;
    /// <summary>Hitzesperre: ab <see cref="EconomyRules.HeatLockShare"/> gesetzt, erst unter <see cref="EconomyRules.HeatResumeShare"/> wieder frei (Waffen gesperrt, Schild lädt nicht).</summary>
    public bool HeatLocked;

    /// <summary>
    /// Richtungsschilde: fehlender Schild je Sektor (vorne, rechts, hinten, links; Summe = <see cref="ShieldMissing"/>). null = der Fehlbetrag verteilt sich
    /// nach den Kapazitätsanteilen der Ausrichtung (der Normalfall; nichts gespeichert). Nur mit <see cref="EconomyRules.ShieldSectors"/>.
    /// </summary>
    public float[]? SectorMissing;
    /// <summary>Richtungsschilde: Ausrichtung des Schilds (Standard: ausgeglichen).</summary>
    public ShieldFocus Focus;

    /// <summary>
    /// Türme richten aus (<see cref="EconomyRules.TurretTracking"/>): Drehwinkel je Slot in Grad relativ zur Slot-Richtung (Peilungsmaßstab wie
    /// <see cref="Weapons.FiringArc.Bearing"/>: positiv = nach Backbord/links; 0 = Ruhelage entlang der Stellungsrichtung). null = alle Türme in Ruhelage
    /// (der Normalfall; nichts gespeichert). Wird nur für Schiffe in einem räumlichen Gefecht (Spielersektor) und für das aktive Spielerschiff mit Ziel
    /// geführt; die Ansicht zeigt genau diesen Winkel.
    /// </summary>
    public float[]? TurretDelta;

    /// <summary>Brennt das Modul in diesem Slot?</summary>
    public bool IsBurning(int slot) => Burning.Contains(slot);

    /// <summary>Zustand eines Slots (fehlender Eintrag = 1).</summary>
    public float ConditionOf(int slot) => slot >= 0 && slot < Condition.Count ? Condition[slot] : 1f;

    /// <summary>Alles auf Standard (voll, ausgeglichen, unbeschädigt)? Dann wird nichts gespeichert.</summary>
    public bool IsDefault =>
        ShieldMissing == 0f && ChargeMissing == 0f && AmmoMissing == 0f && MissilesMissing == 0f && Mode == PowerMode.Balanced && ShieldPauseUntil == 0 && AllIntact && Burning.Count == 0 && Heat == 0f && !HeatLocked
        && SectorMissing is null && Focus == ShieldFocus.Balanced && TurretDelta is null;

    /// <summary>Alle Slots im Zustand 1?</summary>
    public bool AllIntact
    {
        get
        {
            foreach (var c in Condition) if (c != 1f) return false;
            return true;
        }
    }
}
