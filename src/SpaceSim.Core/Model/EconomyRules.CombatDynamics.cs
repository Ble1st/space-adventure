namespace SpaceSim.Core.Model;

/// <summary>
/// Dynamisches Gefecht (docs/KAMPF.md „Dynamisches Gefecht“, Handytest: „es kreist immer noch“). Nur räumliche Gefechte (Spielersektor), nie das aktive
/// Spielerschiff. (1) Gefechtstempo in echten Einheiten je Sekunde (vorher wurde das Reisetempo je Tick als Tempo je Sekunde gelesen — NPCs flogen im Gefecht
/// mit einem Viertel ihres Reisetempos). (2) Angriffsläufe der leichten Schiffe (S/M mit kurzem Haltabstand): Anflug mit Vorhalt → Vorbeiflug mit
/// Feuerfenster → Ausbrechen zur Seite → Wende nach Wendefähigkeit der Klasse → neuer Anflug von der anderen Flanke; Haken unter Beschuss; Absetzen bei
/// Schaden, bis der Schild zurück ist; Rotten greifen versetzt und von beiden Seiten an. (3) Großschiffe und Abstandsschiffe halten den Abstand und
/// pendeln quer zur Ziellinie (Breitseite) statt zu kreisen. (4) Trefferregel: das Quertempo relativ zum Schützen statt des Gesamttempos zählt — ein Schiff,
/// das frontal anfliegt, ist leicht zu treffen, eines, das quer vorbeizieht, schwer. Code-Vorgabe AUS = alte Bewegung (Welt bitgleich), die Standardwelt
/// schaltet ein. Zustand: Manöverphase je Teilnehmer (additiv gespeichert, nur gehasht, wenn gesetzt).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter.</summary>
    public bool CombatDynamics;
    /// <summary>(1) Gefechtstempo = Reisetempo je Sekunde × Anteil.</summary>
    public float DynSpeedShare = 1f;
    /// <summary>(2)/(3) Manöver (false = nur die Tempo-Korrektur, zum Messen).</summary>
    public bool DynManeuvers = true;
    /// <summary>(4) Trefferregel mit Quertempo relativ zum Schützen.</summary>
    public bool DynCrossSpeedHits = true;
    /// <summary>(2) Angriffsläufe bis zu dieser Größe (0 S, 1 M) …</summary>
    public int DynRunMaxSize = 1;
    /// <summary>(2) … und nur bis zu diesem Haltabstand (größer = Abstandsschiff, pendelt wie ein Großschiff).</summary>
    public float DynRunMaxDistance = 120f;
    /// <summary>(2) Vorbeiflug beginnt unter max(Anteil × Haltabstand, 3 × Mindestabstand).</summary>
    public float DynPassShare = 0.35f;
    /// <summary>(2) Seitlicher Abstand des Vorbeiflugs in Mindestabständen (Summe der halben Längen).</summary>
    public float DynPassGapLengths = 3f;
    /// <summary>(2) Gegenanflug: die gemeinsame Ausweichseite wechselt alle so viele Ticks (kein Umrunden in einer Drehrichtung).</summary>
    public int DynHeadOnSideTicks = 36;
    /// <summary>(2) Vorhalt: Abfangpunkt (Ziel mit seinem Tempo, eigenes Tempo), höchstens so viele Sekunden voraus.</summary>
    public float DynLeadSeconds = 4f;
    /// <summary>(2) Anflug höchstens so viele Ticks in Gefechtsnähe (2 × Haltabstand), dann ausbrechen und neu ansetzen (kein Kurvenkampf).</summary>
    public int DynAttackMaxTicks = 24;
    /// <summary>(2) Ausbrechen: Kurs vom Ziel weg, um diesen Winkel zur Seite gedreht (Grad).</summary>
    public float DynBreakAngle = 50f;
    /// <summary>(2) Ausbrechen bis zu diesem Anteil des Haltabstands, dann wenden.</summary>
    public float DynExtendShare = 1.25f;
    /// <summary>(2) … mindestens so viele Sekunden Flug bei Höchsttempo (schnelle Jäger holen weiter aus; höchstens 0,8 × Reichweite).</summary>
    public float DynExtendSeconds = 1.5f;
    /// <summary>(2) Ausbrechen höchstens so viele Ticks.</summary>
    public int DynBreakMaxTicks = 40;
    /// <summary>(2) Wende mit gedrosseltem Tempo (engerer Bogen).</summary>
    public float DynTurnSpeedShare = 0.5f;
    /// <summary>(2) Wende fertig, wenn der Bug höchstens so weit vom Ziel weg zeigt (Grad).</summary>
    public float DynTurnDoneDeg = 25f;
    /// <summary>(2) Haken im Anflug: ab dieser besten Trefferchance eines Gegners (oder nach einem Treffer) wechselt der Kurs alle <see cref="DynJinkTicks"/> um ± Winkel.</summary>
    public float DynJinkChance = 0.3f;
    public float DynJinkDeg = 25f;
    public int DynJinkTicks = 6;
    /// <summary>(2) … und nur näher als dieses Vielfache des Haltabstands (weiter weg fliegt der Jäger geradeaus).</summary>
    public float DynJinkRangeShare = 3f;
    /// <summary>(2)/(3) Absetzen bei Schaden: Hülle unter Anteil und Schild unter Anteil → weg vom Ziel (mit Haken), bis der Schild wieder über <see cref="DynRecoverShield"/> ist (höchstens <see cref="DynWithdrawMaxTicks"/>).</summary>
    public float DynWithdrawHull = 0.45f;
    public float DynWithdrawShield = 0.15f;
    public float DynRecoverShield = 0.6f;
    public int DynWithdrawMaxTicks = 80;
    /// <summary>(3) Breitseite halten: Halbhub des Abstandswechsels als Anteil des Haltabstands, kleiner Quer-Drift als Anteil des Höchsttempos, Abstandsband ±Anteil.</summary>
    public float DynGlideShare = 0.3f;
    public float DynGlideSpeedShare = 0.6f;
    /// <summary>(3) Abstandswechsel: Tempo als Anteil des Höchsttempos (der Halbhub <see cref="DynGlideShare"/> gilt radial: nah = 1 − Anteil, fern = 1 + Anteil).</summary>
    /// <summary>Periode des Quer-Pendelns der Breitseiten-Stellung in Ticks (0 = je Strecke die andere Seite).</summary>
    public int DynGlideWeaveTicks = 30;
    /// <summary>Verfolgung eines weit entfernten Ziels (Breitseiten-Schiffe): Tempo × Faktor, damit ein gleich schneller Fliehender eingeholt wird.</summary>
    public float DynPursuitBoost = 1.12f;
    public float DynGlideRadialShare = 0.6f;
    public float DynGlideBand = 0.15f;

    /// <summary>
    /// Flucht dauert länger (docs/KAMPF.md „Entkommen dauert“): ein Fliehender gilt erst als entkommen, wenn er <see cref="FleeHoldTicks"/> Ticks lang ununterbrochen
    /// außer Reichweite blieb (0 = sofort wie bisher), und „außer Reichweite“ heißt <see cref="FleeDistanceFactor"/> × die Reichweite des Verfolgers. Für Spieler und
    /// NPC gleich; die Verfolger fliegen mit ihrem vollen Tempo hinterher.
    /// </summary>
    public int FleeHoldTicks;
    public float FleeDistanceFactor = 1f;
}
