namespace SpaceSim.Core.Model;

/// <summary>Slot-/Modulgrößen; ein Modul passt, wenn seine Größe höchstens der Slotgröße entspricht.</summary>
public enum SlotSize { S, M, L, XL }

/// <summary>Welche Warenform ein Frachtmodul aufnehmen kann.</summary>
public enum ModuleHolds { Solid, Liquid, Any }

/// <summary>Slotart (Reaktor, Antrieb, …): was in einen Slot passt. Content aus der Weltdatei.</summary>
public sealed class SlotType
{
    public string Key = "";
    public string Name = "";
    /// <summary>Pflichtslot: ein Fit ohne Modul in diesem Slot ist ungültig (Reaktor, Antrieb).</summary>
    public bool Required;
    /// <summary>Anzeigefarbe (#RRGGBB) der Modul-Waren dieser Slotart (Phase 5a); null = Standardfarbe.</summary>
    public string? Color;
}

/// <summary>Ein zulässiger Treibstoff eines Antriebsmoduls: Ware + efficiency (Phase 4).</summary>
public sealed record FuelType(GoodId Good, float Efficiency);

/// <summary>Modul (Schiffsbauteil): sitzt in genau einem Slot und bestimmt mit seinen Stats die Schiffs­werte.</summary>
public sealed class Module
{
    public string Key = "";
    /// <summary>Anzeigename (auch Name der Modul-Ware, Phase 5a); leer = Schlüssel.</summary>
    public string Name = "";
    /// <summary>Slotart-Schlüssel, in die dieses Modul passt.</summary>
    public string Slot = "";
    public SlotSize Size = SlotSize.S;
    /// <summary>Stufe Mk1–Mk3.</summary>
    public int Tier = 1;
    /// <summary>Fähigkeiten, die dieses Modul dem Schiff verleiht.</summary>
    public List<Capability> Grants = new();
    /// <summary>Freie Kennzahlen des Moduls (z.B. powerOutput, capacity, thrust, armor, chunkChanceMult).</summary>
    public Dictionary<string, float> Stats = new();
    /// <summary>Dauer-Leistungsaufnahme.</summary>
    public float PowerDraw;
    /// <summary>Kurzzeitige Spitzenlast (z.B. Waffen), gepuffert von der Speicherbank.</summary>
    public float PeakDraw;
    public float Mass;
    /// <summary>Credits-Unterhalt pro Tick.</summary>
    public float Upkeep;
    /// <summary>Welche Warenform das Frachtmodul fasst; Standard Any (bei Nicht-Frachtmodulen ohne Bedeutung).</summary>
    public ModuleHolds Holds = ModuleHolds.Any;
    /// <summary>Herstellkosten: Warenschlüssel → Menge. Seit Phase 5a das Rezept der Modulfabrik (Eingänge; Ausgang 1 Modul-Ware gleichen Schlüssels).</summary>
    public Dictionary<string, float> Cost = new();
    /// <summary>Zulässige Treibstoffe des Antriebs (Ware → efficiency); leer bei Nicht-Antrieben. Verbrauch erst ab Phase 4b.</summary>
    public List<FuelType> FuelTypes = new();
    /// <summary>Phase 7: Modul, zu dem dieses verbessert werden kann (Dienst „upgrade“, Güteklassen beim Kauf); null = keine Verbesserung.</summary>
    public string? UpgradeTo;
    /// <summary>Phase 7: Material je Upgrade-Versuch (Warenschlüssel → Menge) aus dem Stationslager; verbraucht auch bei Misserfolg.</summary>
    public Dictionary<string, float> UpgradeCost = new();
    /// <summary>
    /// Phase 24: Schadensart der Waffe (JSON <c>damageType</c>: energy/kinetic). Die übrigen Waffenwerte stehen als freie Kennzahlen in <see cref="Stats"/>:
    /// <c>damage</c>, <c>reload</c> (Sekunden), <c>range</c>, <c>accuracy</c> (0..1), <c>tracking</c> (0..1), <c>ammoPerShot</c> (0 = keine Munition).
    /// Ein Modul ist eine Waffe, wenn <c>damage</c> &gt; 0 (<see cref="IsWeapon"/>).
    /// </summary>
    public DamageType DamageType;
    /// <summary>Raketenlenkung (JSON <c>guidance</c>: optical/infrared/radar_semi/radar_active; fehlt = keine Lenkart, altes Verhalten). Nur bei Raketenwerfern.</summary>
    public MissileGuidance Guidance;

    /// <summary>Phase 24: Waffe mit Waffenwerten (stats damage &gt; 0)?</summary>
    public bool IsWeapon => Stats.TryGetValue("damage", out var d) && d > 0f;

    /// <summary>Phase 24: Waffenwert (0, wenn nicht gesetzt).</summary>
    public float Stat(string key) => Stats.TryGetValue(key, out var v) ? v : 0f;
}

/// <summary>Ein Slot einer Schiffsklasse, in fester Reihenfolge; der Fit füllt sie per Index.</summary>
public sealed class ClassSlot
{
    /// <summary>Slotart-Schlüssel.</summary>
    public string Type = "";
    public SlotSize Size = SlotSize.S;
    /// <summary>Ausrichtung des Slots (bow/port/starboard/stern), nur Waffen- und Werkzeug-Slots.</summary>
    public string? Facing;
    /// <summary>Halber Öffnungswinkel in Grad, nur Waffen- und Werkzeug-Slots.</summary>
    public float? Arc;
}

/// <summary>Schiffsklasse: Rumpf mit Größe, Basiswerten und fester Slotliste.</summary>
public sealed class ShipClass
{
    public string Key = "";
    public string Name = "";
    public SlotSize Size = SlotSize.S;
    public float BaseHull = 100f;
    public float BaseMass = 10f;
    /// <summary>Tankkapazität des Rumpfs; Standard 0. Zusammen mit fuelCapacity-Modulen ergibt sich <see cref="ShipStats.FuelCapacity"/>.</summary>
    public float BaseFuel;
    public List<ClassSlot> Slots = new();
    /// <summary>Warenschlüssel des Bausatzes, aus dem die Werft Schiffe dieser Klasse baut (Phase 5a: ship_kit_light/medium/heavy); null = Regel <see cref="EconomyRules.ShipKitGoodKey"/>.</summary>
    public string? Kit;
    /// <summary>Phase 29: so viele Bausätze verbraucht ein Schiff dieser Klasse (Schlachtkreuzer: drei schwere); Standard 1.</summary>
    public int KitCount = 1;
    /// <summary>Träger: Hangarplätze des Rumpfs für Bordjäger der Klasse S (JSON <c>hangarBays</c>; 0 = kein Träger). Module können mit dem Wert <c>hangarBays</c> weitere Plätze geben.</summary>
    public int HangarBays;
    /// <summary>
    /// Phase 6: Wirkungsgrad der Werkzeug-Slots dieses Rumpfs (Multiplikator auf die Trefferchance des Mining-Lasers); Standard 1.
    /// Mehrzweckrümpfe (leichter Frachter, Tinker) haben weniger, damit ein Generalist nie so gut schürft wie ein Spezialist
    /// (SCHIFFE.md Abschnitt 7: „schwächerer Laser durch geteilte Leistung“).
    /// </summary>
    public float ToolEfficiency = 1f;
    /// <summary>
    /// Phase 7: Höchstzahl der Slot-Upgrades je Schiff dieser Klasse (Bonusslots plus vergrößerte Slots, aus Güteklasse oder Dienst „upgrade“);
    /// Standard 1. Die genutzte Zahl ergibt sich aus der Slotliste des Schiffs im Vergleich zur Klasse.
    /// </summary>
    public int MaxSlotUpgrades = 1;
    /// <summary>
    /// Phase 11: nicht im freien Handel (JSON <c>restricted</c>): Schiffshändler verkaufen die Klasse nur, wenn ihre Liste sie ausdrücklich nennt
    /// (Kaperschiffe der Piraten).
    /// </summary>
    public bool Restricted;
    /// <summary>
    /// Phase 12: Liegegebühr je Tag an fremden Stationen (JSON <c>berthFee</c>; 0 = nach Größe, Regel <see cref="EconomyRules.BerthFeeBySize"/>).
    /// </summary>
    public float BerthFee;
}

/// <summary>Schiffsmodell: eine Klasse mit festem Fit (Modulschlüssel pro Slot, null = leerer Slot).</summary>
public sealed class ShipModel
{
    public string Key = "";
    /// <summary>Klassen-Schlüssel.</summary>
    public string ClassKey = "";
    public string Name = "";
    /// <summary>Modulschlüssel je Slot der Klasse, null erlaubt; Länge = Slotanzahl der Klasse.</summary>
    public List<string?> Fit = new();
    /// <summary>
    /// Phase 6: Aufgaben, die die KI mit diesem Modell ausführen darf (Schlüssel aus <c>ShipJobs</c>, z. B. "trade", "mine").
    /// Leer = kein KI-Kaufkandidat und keine Aufgabenwahl (Spielermodelle, ältere Spielstände). Ein Eintrag = Spezialist,
    /// zwei und mehr = Multirole (die <c>JobAssignmentSystem</c> wählt die Aufgabe).
    /// </summary>
    public List<string> Jobs = new();
    /// <summary>
    /// Schwenkbereich je Slot dieses Modells (JSON <c>slotArcs</c>, Slotindex → Ausrichtung/Halbbogen): überschreibt beim Anlegen von
    /// <see cref="Ship.Slots"/> die Werte der Klasse, weil mehrere Modelle eine Klasse teilen, aber verschiedene Rümpfe um den Turm haben.
    /// Wirkt nur bei <see cref="EconomyRules.ModelSlotArcs"/>; null = keine Abweichung.
    /// </summary>
    public Dictionary<int, SlotArcOverride>? SlotArcs;

    /// <summary>Legt die Modellwerte (Ausrichtung/Bogen) über eine frisch kopierte Slotliste; ohne Regel oder ohne Eintrag unverändert. Idempotent.</summary>
    public void ApplySlotArcs(IList<ClassSlot> slots, EconomyRules rules)
    {
        if (!rules.ModelSlotArcs || SlotArcs is null) return;
        foreach (var (i, o) in SlotArcs)
        {
            if (i < 0 || i >= slots.Count) continue;
            if (o.Facing is not null) slots[i].Facing = o.Facing;
            if (o.Arc is not null) slots[i].Arc = o.Arc;
        }
    }
}

/// <summary>Abweichung eines Modells von den Slotwerten seiner Klasse (null = Klassenwert behalten).</summary>
public sealed record SlotArcOverride(string? Facing, float? Arc);
