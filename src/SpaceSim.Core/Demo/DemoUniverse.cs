using SpaceSim.Core.Content;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Demo;

/// <summary>Kurzform für die mitgelieferte, datengetriebene Standardwelt (Content/default-world.json).</summary>
public static class DemoUniverse
{
    public static Universe Create(ulong? seed = null) => WorldBuilder.BuildDefault(seed);

    // Waren-IDs der Standardwelt (Reihenfolge in der JSON-Datei). Ein Test prüft, dass sie zu den Schlüsseln passen.
    public static readonly GoodId IronOre = new(1), Ice = new(2), CopperOre = new(3), Silicon = new(4), TitaniumOre = new(5), PlatinumOre = new(6);
    public static readonly GoodId Energy = new(7), Steel = new(8), Water = new(9), Hydrogen = new(10), Copper = new(11), Wafers = new(12), Titanium = new(13), Platinum = new(14);
    public static readonly GoodId Electronics = new(15), HullPlates = new(16), FuelCells = new(17), LifeSupport = new(18);
    public static readonly GoodId Food = new(19), ConsumerGoods = new(20), LuxuryGoods = new(21);
    /// <summary>Leichter Schiffsbausatz (Schlüssel ship_kit_light; bis Phase 4 hieß die Ware ship_kit, die Id 22 blieb).</summary>
    public static readonly GoodId ShipKitLight = new(22);
    public static readonly GoodId Propellant = new(23);   // Treibstoff (Phase 4), ans Ende der goods-Liste
    public static readonly GoodId ShipKitMedium = new(24), ShipKitHeavy = new(25);   // Bausatzstufen (Phase 5a), angehängt
    public static readonly GoodId Ammo = new(26);   // Munition (Phase 23), angehängt
    /// <summary>Erste Modul-Ware: Modul-Waren folgen automatisch hinter den JSON-Waren, nach Modulschlüssel sortiert (Phase 5a; seit Phase 23 hinter der Munition).</summary>
    public static readonly GoodId Missile = new(27);   // Rakete (Phase 28), angehängt
    public static readonly GoodId Gas = new(28);   // Nebelgas (Gasernte), angehängt
    public static readonly GoodId IonGas = new(29);   // Ionengas (Gasernte), angehängt
    public static readonly GoodId FusionFuel = new(30);   // Fusionsbrennstoff, angehängt
    public static readonly GoodId Flare = new(31);   // Täuschkörper (Raketenlenkung), angehängt — nur mit Schalter missileGuidance (aus: fehlt, Modul-Waren ab 31)
    public static readonly GoodId Medicine = new(32);   // Medizin (Ausbau Punkt 7), angehängt — nur mit Schalter researchExpansion (aus: fehlt, Modul-Waren ab 32)
    public const int FirstModuleGoodId = 33;

    /// <summary>Kurzform: der Bausatz der Einheitsmodelle (leicht).</summary>
    public static GoodId ShipKit => ShipKitLight;

    /// <summary>Kurzformen für ältere Aufrufer.</summary>
    public static GoodId Ore => IronOre;
    public static GoodId Metal => Steel;
}
