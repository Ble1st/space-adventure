namespace SpaceSim.Core.Model;

/// <summary>
/// NPC-Bewegung bei Begegnungen (docs/KAMPF.md „NPC-Bewegung bei Begegnungen“, Paket 3 der Kampfwerte): Ausweichen unter Beschuss, atmender Abstand,
/// Vorbeiflug leichter Schiffe auf den neuen Abständen, Anflug aus einem Startabstand nach Ausrüstung, versetzte Auslösung der Module. Nur im räumlichen
/// Gefecht (Spielersektor) und nie für das aktive Spielerschiff. Code-Vorgabe AUS = alte Bewegung (Welt bitgleich), die Standardwelt schaltet ein.
/// Gespeichert wie alle Regeln (additiv, v17); kein neuer Zustand — Phasen kommen aus Schiffs-Id und Tick.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter.</summary>
    public bool EncounterMotion;

    /// <summary>(1) Ausweichen: ab dieser besten Trefferchance eines Gegners (<see cref="Combat.Hit.PreviewChance"/>, Ziel stehend gerechnet) schlagen S/M-Schiffe Haken.</summary>
    public float EncounterWeaveChance = 0.35f;
    /// <summary>(1) Querschub als Anteil des Höchsttempos je Größe S, M (L/XL weichen nicht aus).</summary>
    public List<float> EncounterWeaveShares = new() { 0.6f, 0.4f };
    /// <summary>(1) Periode einer vollen Hakenschwingung in Ticks je Größe S, M.</summary>
    public List<int> EncounterWeaveTicks = new() { 24, 40 };

    /// <summary>(2) Halbhub des atmenden Abstands als Anteil des Rollenabstands (0,15 = 0,85 … 1,15).</summary>
    public float EncounterBreathShare = 0.15f;
    /// <summary>(2) Kleinste Periode des Atmens in Ticks je Größe S, M, L, XL (wird länger, wenn das Tempo den Hub sonst nicht schafft).</summary>
    public List<int> EncounterBreathTicks = new() { 80, 120, 180, 240 };
    /// <summary>(2) Höchstens dieser Anteil des Tempos geht in die Abstandsänderung (bestimmt die Periode großer Schiffe).</summary>
    public float EncounterBreathSpeedShare = 0.5f;
    /// <summary>(2) Rückwärts weichen (Bug zum Ziel) mit höchstens diesem Anteil des Höchsttempos, wenn der Abstand wachsen soll.</summary>
    public float EncounterBackShare = 0.5f;

    /// <summary>(3) Vorbeiflug: Annäherung bis zu diesem Anteil des Haltabstands (vorher <see cref="StrafePassShare"/>).</summary>
    public float EncounterStrafePassShare = 0.5f;
    /// <summary>(3) Vorbeiflug: Mindestannäherung in eigenen Schiffslängen.</summary>
    public float EncounterStrafeMinLengths = 2.5f;
    /// <summary>(3) Zyklus der S-Schiffe im Folge-Flug (Stufe A) in Ticks; im ersten Anteil fliegen sie Vorbeiflüge, danach halten sie Abstand.</summary>
    public int EncounterStrafeCycleTicks = 160;
    /// <summary>(3) Anteil des Zyklus mit Vorbeiflügen.</summary>
    public float EncounterStrafeRunShare = 0.4f;

    /// <summary>(4) Startabstand im Spielersektor = min(Faktor × Haltabstand, <see cref="EncounterStartRangeShare"/> × größte wirksame Reichweite), mindestens der alte Wert.</summary>
    public float EncounterStartFactor = 1.5f;
    /// <summary>(4) Obergrenze des Startabstands als Anteil der größten wirksamen Reichweite.</summary>
    public float EncounterStartRangeShare = 0.9f;

    /// <summary>(5) Erste Auslösung je Slot um 0 … so viele Ticks versetzt (fest aus Schiffs-Id und Slot).</summary>
    public int EncounterSlotStaggerTicks = 2;
}
