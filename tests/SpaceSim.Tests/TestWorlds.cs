using SpaceSim.Core.Content;
using SpaceSim.Core.Model;

namespace SpaceSim.Tests;

/// <summary>
/// Phase 14 schaltete Treibstoff und Forschung in der Standardwelt ab; seit „Treibstoff und Forschung dauerhaft an“ sind beide in der Standardwelt wieder an
/// (<c>rules.fuelActive</c>/<c>researchActive</c> true). Tests, die einen Schalter aus brauchen, bauen ihre Welt hier — vor dem Weltaufbau, denn mit dem
/// Schalter aus fehlen Treibstoffraffinerien und Forschungsstationen in der Welt.
/// </summary>
public static class TestWorlds
{
    /// <summary>Standardwelt mit den angegebenen Schaltern (Standard: beide an, wie bis Phase 13).</summary>
    public static Universe Default(ulong? seed = null, bool fuel = true, bool research = true, string? startOption = null, bool founderQuality = true)
    {
        var def = Def(fuel, research);
        def.Rules!.FounderQuality = founderQuality;
        return WorldBuilder.Build(def, seed, startOption);
    }

    /// <summary>
    /// Türme richten aus: Messhilfe — die Umgebungsvariable <c>SPACESIM_TURRETS</c> (<c>on</c>/<c>off</c>) überschreibt den Schalter, sonst gilt <paramref name="fallback"/>.
    /// So lassen sich die bestehenden Kampftests vorher/nachher messen, ohne sie zu ändern.
    /// </summary>
    internal static void ApplyTurretEnv(EconomyRules rules, bool fallback) =>
        rules.TurretTracking = Environment.GetEnvironmentVariable("SPACESIM_TURRETS") switch { "on" => true, "off" => false, _ => fallback };

    /// <summary>
    /// Reichweiten und Trefferkurve: ältere Tests laufen mit den alten Reichweiten, alter Kurve und alten Abständen; die Umgebungsvariable <c>SPACESIM_RANGE=on</c>
    /// lässt sie mit den neuen Regeln laufen (Messhilfe für den Bericht „alt/neu“).
    /// </summary>
    internal static void ApplyRangeEnv(EconomyRules rules)
    {
        if (Environment.GetEnvironmentVariable("SPACESIM_RANGE") == "on") return;
        rules.RangeScaleV2 = false; rules.HitCurveV2 = false; rules.RoleDistances = false;
    }

    /// <summary>
    /// Die Standardwelt wie vor „Sektorgröße“ (Maßstäbe und Ausgleichswerte der Runde 44), sonst unverändert wie <c>DemoUniverse.Create()</c> —
    /// für ältere Tests, die auf Regalwerte, Flottengrenzen oder Wege dieser Welt kalibriert sind.
    /// </summary>
    public static Universe Runde44(ulong? seed = null, Action<WorldDef>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        SektorgroesseTests.RevertSektorgroesse(def);
        def.Rules!.FleeHoldTicks = 0; def.Rules.PoliceHunt = false;   // Kampfdynamik 2: die Runde-44-Kalibrierung kennt weder verlängerte Flucht noch Polizeijagd
        tweak?.Invoke(def);
        return WorldBuilder.Build(def, seed);
    }

    /// <summary>Weltbeschreibung der Standardwelt mit den angegebenen Schaltern.</summary>
    /// <summary>
    /// Zweites Wasserwerk in Alpha (Id 96, „Wasserwerk Alpha II“, Wasserwerk-Nachtrag zu den Fahrgastlinien, docs/FLOTTEN.md Abschnitt 13) zurücknehmen:
    /// Station entfernen, <c>maxStations</c> um 1 senken (Lebenszyklus-Spielraum wie vorher). Ältere Tests und die Referenz-Hash-Tests sind auf die Welt
    /// ohne diese Station kalibriert (erste Zeile in <c>SchutzKonvoiTests.RevertSchutz</c> und in <see cref="Def"/>).
    /// </summary>
    internal static void RevertWaterStart(WorldDef def)
    {
        int removed = 0;
        foreach (var s in def.Sectors) removed += s.Stations.RemoveAll(st => st.Type == "water_plant" && st.Id == 96);
        if (removed > 0 && def.Rules is { } r) r.MaxStations -= removed;
    }

    /// <summary>Standardwelt ohne das zweite Wasserwerk Alpha (Id 96) — für ältere Tests, die auf die Zufallsfolge der Welt ohne die Station kalibriert sind (<see cref="RevertWaterStart"/>).</summary>
    public static Universe DefaultWithoutWaterStart()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        RevertWaterStart(def);
        return WorldBuilder.Build(def, null, null);
    }

    public static WorldDef Def(bool fuel = true, bool research = true, bool newSectors = false)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Rules ??= new EconomyRules();
        if (!newSectors && Environment.GetEnvironmentVariable("SPACESIM_SECTORS") != "v2") SektorgroesseTests.RevertSektorgroesse(def);   // Sektorgröße ×2: ältere Tests sind auf die Maßstäbe und Ausgleichswerte der Runde 44 kalibriert (SektorgroesseTests: eigens die neuen)
        Fehlerrunde2Tests.RevertFehlerrunde2(def);   // Fehlerrunde 2: ältere Tests sind auf das alte Verhalten kalibriert (Fehlerrunde2Tests: eigens an)
        KriegstestStandardTests.RevertWarPackage(def);   // Fehlerrunde: Kriegstest mit Zerstörern; ältere Kampftests sind auf vier Bollwerke kalibriert (KriegstestStandardTests: eigens das ausgelieferte Paket)
        RevertWaterStart(def);   // zweites Wasserwerk Alpha: ältere Tests sind auf die Welt ohne die Station kalibriert (CargoWaterOreTests: eigens an)
        def.Rules.FuelActive = fuel;
        def.Rules.ResearchActive = research;
        def.RandomNames = false;   // Phase 29: Tests behalten die festen Fraktionsnamen der Weltdatei (gewürfelte Namen: Phase29NamesTests)
        def.Rules.ShipDamageFactor = 1f; def.Rules.HeavyShipDamageFactor = 1f; def.Rules.MissileSpeedFactor = 1f;   // Flug-Feuerfrei: ältere Kampftests sind auf die alten Werte kalibriert (KampfTests: neue Regeln eigens)
        ApplyTurretEnv(def.Rules, false);   // Türme richten aus: ältere Tests sind auf Türme ohne Ausrichtzeit kalibriert (TurmTests: eigens an)
        def.Rules.MissileLaunchStraight = false; def.Rules.LawfulTargets = false;   // Raketen erst geradeaus / gesetzlose Ziele: ältere Kampf- und Fahndungstests sind auf die alten Regeln kalibriert (TuermeRaketenPolizeiTests: eigens an)
        def.Rules.SplitRange = 40f;   // Spalter nur nah: ältere Tests sind auf die alte Reichweite (Laserreichweite) kalibriert (SpalterNahTests: eigens)
        def.Rules.ModelSlotArcs = false;   // Schwenkbereich je Modell: ältere Kampftests (Phase 28/31: Belagerungszeiten, Kriegsverlauf) sind auf die Klassenwerte der Slots kalibriert (SchwenkbereichTests: eigens an)
        ApplyRangeEnv(def.Rules);   // Reichweiten und Trefferkurve: ältere Kampftests sind auf die alten Reichweiten kalibriert (ReichweiteTests: eigens an)
        def.Rules.EncounterMotion = Environment.GetEnvironmentVariable("SPACESIM_MOTION") == "on";   // NPC-Bewegung bei Begegnungen: ältere Kampftests sind auf die feste Bewegung kalibriert (BegegnungsbewegungTests: eigens an)
        def.Rules.PlayerIntel = false;   // Ausbau Punkt 16: ältere Tests setzen volles Wissen voraus (Erkundung: ErkundungTests mit Regel an)
        def.Rules.ShipVariants = Environment.GetEnvironmentVariable("SPACESIM_VARIANTS") == "on";   // Abweichende KI-Ausrüstung: ältere Tests sind auf die Werksfits kalibriert (AbweichendeAusruestungTests: eigens an)
        def.Rules.StationSpread = Environment.GetEnvironmentVariable("SPACESIM_SPREAD") == "on";   // Stationsabstand: ältere Tests sind auf die alten Stationspositionen kalibriert (StationsabstandTests: eigens an)
        def.Rules.EscortClearance = Environment.GetEnvironmentVariable("SPACESIM_STANDOFF") == "on";   // Begleiter-Abstand: ältere Tests sind auf Folgen bis zur Schiffsmitte kalibriert (Stationsabstand2Tests: eigens an)
        FesteStellungenTests.RevertMounts(def);   // Feste Stellungen / Schusslinie / riesige Stationstürme: ältere Kampftests sind auf die alten Werte kalibriert (FesteStellungenTests: eigens an)
        RegierungsunterhaltTests.RevertWelleS(def);   // Welle S: ältere Tests sind auf den alten Regierungsunterhalt kalibriert (RegierungsunterhaltTests: eigens an)
        def.Rules.FoundingSites = false; def.Rules.PlayerPolice = false;   // Baustellen-Paket: ältere Tests gründen sofort fertig (GruendungsBaustellenTests: eigens an)
        def.Rules.NpcPassengers = Environment.GetEnvironmentVariable("SPACESIM_PAX") == "on";   // Fahrgastsystem: ältere Tests sind auf die Welt ohne Linienverkehr kalibriert (FahrgastLinienTests: eigens an)
        def.Rules.SiteNoDock = Environment.GetEnvironmentVariable("SPACESIM_SITEDOCK") == "on";   // Baustelle ohne Liegeplatz: ältere Tests docken an Baustellen an (BaustellenAndockTests: eigens an)
        def.Rules.CombatDynamics = Environment.GetEnvironmentVariable("SPACESIM_DYN") == "on";   // Dynamisches Gefecht: ältere Kampftests sind auf die alte Bewegung und Tempo-Lesart kalibriert (KampfdynamikTests: eigens an)
        def.Rules.FleeHoldTicks = 0;   // Flucht dauert länger: ältere Tests erwarten das sofortige Entkommen (Kampfdynamik-Tests schalten eigens ein)
        def.Rules.PoliceHunt = Environment.GetEnvironmentVariable("SPACESIM_HUNT") == "on";   // Polizeijagd: ältere Tests erwarten die alte Festnahme
        return def;
    }

    // Runde 44 hatte hier „FuelBaseScale“ (Standardwelt im Grundmaßstab für die Treibstoff-Langläufe). Seit der Neukalibrierung des Treibstoffs für den
    // Großmaßstab (fuelUse halbiert, fünf Raffinerien, siehe docs/SCHIFFSSLOTS.md) laufen diese Tests wieder in der Standardwelt; der Helfer ist entfallen.

    /// <summary>
    /// Referenz-Hash-Tests: die Standardwelt wie vor „Treibstoff und Forschung dauerhaft an“ (beide Schalter aus — die Weltdatei war sonst gleich).
    /// Teil der Rücknahmekette (<c>SprungTarnTests.RevertSprungTarn</c> → <c>Runde44ScaleTests.RevertRunde44</c> → <c>Phase29Tests.RevertRunde24</c> …).
    /// </summary>
    public static void RevertFuelResearchOn(WorldDef def)
    {
        def.Rules ??= new EconomyRules();
        def.Rules.FuelActive = false;
        def.Rules.ResearchActive = false;
    }

    /// <summary>Standardwelt mit den beiden Schaltern aus (Stand vor „Treibstoff und Forschung dauerhaft an“).</summary>
    public static Universe DefaultOff(ulong? seed = null, string? startOption = null) => Default(seed, fuel: false, research: false, startOption: startOption);

    /// <summary>Standardwelt mit eingeschaltetem Treibstoff, Forschung aus.</summary>
    public static Universe WithFuel(ulong? seed = null) => Default(seed, fuel: true, research: false);

    /// <summary>Standardwelt mit eingeschalteter Forschung, Treibstoff aus.</summary>
    public static Universe WithResearch(ulong? seed = null) => Default(seed, fuel: false, research: true);

    /// <summary>
    /// Phase 21: die bisherige 4-Sektoren-Standardwelt (Alpha, Beta, Gamma, Delta; Stand Phase 20) als eingebettete Test-Ressource. Tests, die eine
    /// kleine, kontrollierte Karte brauchen (Sternkarte um Beta, genau eine Werft, Platin nur in Delta, feste Messwerte aus der Kalibrierung),
    /// bauen diese Welt statt der 11-Sektoren-Standardwelt.
    /// </summary>
    public static string ClassicJson()
    {
        using var stream = typeof(TestWorlds).Assembly.GetManifestResourceStream("SpaceSim.Tests.Content.classic-world.json")
            ?? throw new InvalidOperationException("Test-Ressource classic-world.json fehlt");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Weltbeschreibung der klassischen 4-Sektoren-Welt (Schalter wie in der Datei: Treibstoff und Forschung aus).</summary>
    public static WorldDef ClassicDef() => WorldBuilder.Parse(ClassicJson());

    /// <summary>Klassische 4-Sektoren-Welt (Phase 20), wie in der Datei.</summary>
    public static Universe Classic(ulong? seed = null, string? startOption = null) => WorldBuilder.Build(ClassicDef(), seed, startOption);

    /// <summary>Klassische 4-Sektoren-Welt mit den angegebenen Schaltern (wie <see cref="Default"/>).</summary>
    public static Universe Classic(ulong? seed, bool fuel, bool research, bool founderQuality = true)
    {
        var def = ClassicDef();
        def.Rules ??= new EconomyRules();
        def.Rules.FuelActive = fuel;
        def.Rules.ResearchActive = research;
        def.Rules.FounderQuality = founderQuality;
        return WorldBuilder.Build(def, seed, null);
    }
}
