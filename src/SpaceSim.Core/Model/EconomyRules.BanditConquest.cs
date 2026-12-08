namespace SpaceSim.Core.Model;

/// <summary>
/// Banditen-Eroberung (docs/BANDITEN.md „Eroberung“, Nutzerwunsch „Banditen können auch einen Sektor übernehmen / einnehmen“): eine etablierte Bande
/// nimmt einen schwachen Nachbarsektor mit Gewalt — Eroberungszug gegen die Behörden des Besitzers (Belagerung), danach kapitulieren dessen
/// Wirtschaftsstationen vor der Bande, ein Vorposten/Sitz kommt dazu, der Sektor kippt über den Einfluss. Der frühere Besitzer (KI-Fraktion oder Spieler)
/// kann ihn zurückerobern: von Banden übernommene Stationen kapitulieren vor ihm, die KI schickt Strafschiffe gezielt in den Sektor und baut nach der
/// Rückeroberung eine Sektor-Behörde. Nur mit der Banditenwelle (<see cref="BanditSurgeActive"/>); Werte setzt <see cref="Simulation.BanditSurge.ApplyLevel"/>.
/// Code-Vorgabe aus (Standardwelt Stufe 0 bitgleich).
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter der Eroberung (aus = Banditenwelle wie vorher: nur Raubzüge und Ausbau).</summary>
    public bool BanditConquest;
    /// <summary>Frühester Tick eines Eroberungszugs.</summary>
    public long BanditConquestAfterTicks = 40000;
    /// <summary>Abklingzeit zwischen zwei Eroberungszügen einer Bande (gelungen oder gescheitert).</summary>
    public int BanditConquestCooldownTicks = 40000;
    /// <summary>Zielsektoren höchstens so viele Sprünge vom Bandengebiet.</summary>
    public int BanditConquestJumps = 1;
    /// <summary>Nur Sektoren, in denen das Einflussgewicht des Besitzers höchstens so groß ist (Sektor-HQ 4, Werk 1).</summary>
    public float BanditConquestMaxWeight = 10f;
    /// <summary>Mindestens so viele einsatzbereite Kriegsschiffe (zusätzlich bleibt die Wache <see cref="BanditSurgeHomeGuard"/> am Sitz).</summary>
    public int BanditConquestMinShips = 3;
    /// <summary>Höchstens so viele Schiffe je Eroberungszug.</summary>
    public int BanditConquestShips = 4;
    /// <summary>Kriegskasse: solange die Bande für eine Eroberung spart, rüstet sie auf so viele Kriegsschiffe auf (über der Vermögensgrenze der Welle; Kauf wie immer aus Fonds und Kasse).</summary>
    public int BanditConquestFleet = 5;
    /// <summary>Der Zug startet nur, wenn die Stärke der Schiffe (<c>CombatRules.Strength</c>) mindestens Faktor × Verteidigung des Sektors ist (Behörden ×0,6 wie die Belagerungsschätzung, Polizei/Kriegsschiffe dort).</summary>
    public float BanditConquestPowerRatio = 3f;
    /// <summary>Kriegskasse: höchstens so lange nach dem letzten Raubzug/Zug spart die Bande (danach darf wieder ein Raubzug, dann spart sie neu).</summary>
    public int BanditConquestSaveTicks = 30000;
    /// <summary>Ein Eroberungszug endet spätestens nach so vielen Ticks (dann gescheitert).</summary>
    public int BanditConquestMaxTicks = 12000;
    /// <summary>Auch Sektoren der Spielerfraktion sind Ziele (Alarm).</summary>
    public bool BanditConquestPlayer = true;
    /// <summary>
    /// Darf die Bande den letzten Sektor einer Fraktion nehmen? Entscheidung: nein — Banden schaffen keine Rumpffraktionen (die über Wellen I/J/M angeschlossen
    /// würden); das Auslöschen bleibt Kriegen und Anschlüssen vorbehalten. Sektoren mit Hauptquartier sind nie Ziel (der Not-Sitz käme sonst in eine Schleife).
    /// </summary>
    public bool BanditConquestLastSector;
    /// <summary>Nach einem Eroberungszug (gelungen oder gescheitert) oder einer Rückeroberung ist derselbe Sektor so lange kein Ziel (kein Hin-und-her).</summary>
    public int BanditConquestRetryTicks = 40000;
    /// <summary>Rückeroberung: von der Bande übernommene Stationen kapitulieren vor dem früheren Besitzer (KI-Fraktion) bzw. dem Spieler.</summary>
    public bool BanditConquestRetake = true;
    /// <summary>Rückeroberung: Ersatzkauf eines Strafschiffs (solange der Sektor gehalten wird) höchstens alle so viele Ticks.</summary>
    public int BanditConquestRetakeBuyTicks = 6000;
    /// <summary>Nach der Rückeroberung baut die KI-Fraktion eine Sektor-Behörde (fertig, aus verfügbarem Geld; sonst keine).</summary>
    public bool BanditConquestRebuildAuthority = true;
    /// <summary>Typ der wiederaufgebauten Behörde.</summary>
    public string BanditConquestAuthorityType = "sector_hq";
}
