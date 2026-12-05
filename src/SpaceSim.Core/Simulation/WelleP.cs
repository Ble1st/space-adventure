using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle P: gespeicherter Zustand (additiv, v17 bleibt). Nur der Beginn der Zeit, in der der Sektoranteil des Spielers unter der Zerfallsgrenze der Koalition
/// liegt (B5a). Spielerpolitik: gehasht nur mit Spielerpolitik und nur, wenn gesetzt.
/// </summary>
public sealed class WellePState
{
    public long CoalitionBelowSince = -1;

    public static WellePState Of(Universe u) => u.WelleP ??= new WellePState();
    internal bool Empty => CoalitionBelowSince < 0;
}

/// <summary>
/// Welle P (B1): Vertragsanschluss erreichbar. Befund Tests 51–56: der Vertrag (Welle O) war nie möglich — Spenden enden bei 0,45, der Vertrag verlangte 0,5;
/// nur Fraktionen mit höchstens 2 Sektoren; und die Stärke einer Fraktion zählte nur Polizei, Kriegsschiffe und freies Geld (8 Kriegsschiffe für 190 000 Cr
/// reichten für das Dreifache, auch gegen eine Fraktion mit dutzenden Stationen). Jetzt: Schwelle = Spendengrenze, bis <see cref="EconomyRules.TreatyMaxSectorsP"/>
/// Sektoren mit teurerer Ablöse je zusätzlichem Sektor, und Gebiet und Stationen zählen zur Stärke der Fraktion. Rein.
/// </summary>
public static class TreatyP
{
    /// <summary>Schwelle der Beziehung (beide Richtungen). Mit <see cref="EconomyRules.TreatyAtDonationCap"/> höchstens die Spendengrenze.</summary>
    public static float MinRelation(Universe u)
    {
        var r = u.Rules;
        return r.TreatyAtDonationCap && r.Donations ? MathF.Min(r.TreatyMinRelation, r.DonationMaxRelation) : r.TreatyMinRelation;
    }

    /// <summary>Erreicht die Beziehung die Schwelle? (Spenden enden genau auf der Grenze — kleine Rundungstoleranz.)</summary>
    public static bool RelationOk(Universe u, float rel) => rel >= MinRelation(u) - (u.Rules.TreatyAtDonationCap ? 1e-3f : 0f);

    public static int MaxSectors(Universe u) => Math.Max(1, u.Rules.TreatyMaxSectorsQ > 0 ? u.Rules.TreatyMaxSectorsQ : u.Rules.TreatyMaxSectorsP > 0 ? u.Rules.TreatyMaxSectorsP : u.Rules.TreatyMaxSectors);   // Welle Q (B4b)

    /// <summary>Aufschlag der Ablöse je Sektor über 2.</summary>
    public static float PriceFactor(Universe u, int sectors) =>
        u.Rules.TreatyExtraSectorPrice > 0f && sectors > 2 ? 1f + u.Rules.TreatyExtraSectorPrice * (sectors - 2) : 1f;

    /// <summary>
    /// Stärke für den Vertragsvergleich: Kriegsstärke + Gebiet + Stationen — für beide Seiten gleich gerechnet (die Fraktion zählt ihre Stationen, der Spieler
    /// seine): ein großes friedliches Wirtschaftsreich schluckt eine kleine Fraktion, acht Kriegsschiffe allein reichen gegen eine Fraktion mit Gebiet nicht.
    /// </summary>
    public static float Strength(Universe u, FactionId f)
    {
        float s = Wars.Strength(u, f);
        var r = u.Rules;
        if (r.TreatySectorStrength <= 0f && r.TreatyStationStrength <= 0f) return s;
        int sectors = 0, stations = 0;
        ActorId owner = u.IsPlayerFaction(f) ? u.PlayerActor : (ActorId)f;
        foreach (var sec in u.Sectors.Values) if (sec.Owner == f) sectors++;
        foreach (var st in u.Stations.Values) if (!st.IsBuildSite && st.Owner == owner) stations++;
        return s + sectors * MathF.Max(0f, r.TreatySectorStrength) + stations * MathF.Max(0f, r.TreatyStationStrength);
    }

    /// <summary>Nötiges Stärkeverhältnis (0 = <see cref="EconomyRules.TreatyStrengthRatio"/>).</summary>
    public static float Ratio(Universe u) => MathF.Max(1f, u.Rules.TreatyStrengthRatioP > 0f ? u.Rules.TreatyStrengthRatioP : u.Rules.TreatyStrengthRatio);
}

/// <summary>
/// Welle P (B2a): abgestufter Wirtschaftseinfluss. Der Faktor steigt linear von 1 (Spieler hat die Hälfte der Wirtschaftsstationen des Besitzers) bis zum vollen
/// Faktor (Gleichstand); hat der Besitzer keine, gilt der volle Faktor ab der ersten Station. Rein.
/// </summary>
public static class EconomyInfluenceP
{
    public static float FullFactor(Universe u) => u.Rules.PlayerEconomyInfluenceFactorP > 0f ? u.Rules.PlayerEconomyInfluenceFactorP : u.Rules.PlayerEconomyInfluenceFactor;

    public static float Graded(float full, int mine, int theirs)
    {
        if (full <= 1f || mine <= 0) return 1f;
        if (theirs <= 0) return full;
        float half = theirs * 0.5f;
        float t = Math.Clamp((mine - half) / half, 0f, 1f);
        return 1f + (full - 1f) * t;
    }
}

/// <summary>
/// Welle P (B2b): Gegenbehörden gedämpft. Befund Test 55: ein Sektor kippte erst bei 22–30 Spielerstationen, weil der Besitzer alle 2400 Ticks Sektor-HQs und
/// Polizeiwachen (je 2) dagegen baute. Jetzt höchstens eine je <see cref="EconomyRules.PlayerContestCounterCooldown"/> Ticks (Baudatum seiner Stationen der
/// Gegenbau-Typen im Sektor, zustandslos) und höchstens <see cref="EconomyRules.PlayerContestCounterTotal"/> insgesamt. Rein.
/// </summary>
public static class PlayerContestP
{
    public static bool Allows(Universe u, Sector sector, FactionId f)
    {
        var r = u.Rules;
        if (r.PlayerContestCounterCooldown <= 0 && r.PlayerContestCounterTotal <= 0) return true;
        int total = 0;
        foreach (var id in sector.Stations)
        {
            if (!u.Stations.TryGetValue(id, out var st) || st.IsBuildSite || u.FactionOf(st) != f || !r.PlayerContestCounterTypes.Contains(st.TypeKey)) continue;
            total++;
            if (r.PlayerContestCounterCooldown > 0 && st.BuiltTick > 0 && u.Tick - st.BuiltTick < r.PlayerContestCounterCooldown) return false;
        }
        return r.PlayerContestCounterTotal <= 0 || total < r.PlayerContestCounterTotal;
    }

    /// <summary>Anzeige: wann der Besitzer frühestens wieder gegenbauen darf (0 = jetzt bzw. nie gedeckelt, −1 = Gesamtdeckel erreicht).</summary>
    public static long NextCounterTick(Universe u, Sector sector, FactionId f)
    {
        var r = u.Rules;
        long next = 0; int total = 0;
        foreach (var id in sector.Stations)
        {
            if (!u.Stations.TryGetValue(id, out var st) || st.IsBuildSite || u.FactionOf(st) != f || !r.PlayerContestCounterTypes.Contains(st.TypeKey)) continue;
            total++;
            if (r.PlayerContestCounterCooldown > 0 && st.BuiltTick > 0) next = Math.Max(next, st.BuiltTick + r.PlayerContestCounterCooldown);
        }
        if (r.PlayerContestCounterTotal > 0 && total >= r.PlayerContestCounterTotal) return -1;
        return next > u.Tick ? next : 0;
    }
}

/// <summary>Welle P (B3): Werte des Händlerzuschusses (Welle O B4a) mit den Welle-P-Regeln.</summary>
public static class TraderGrantP
{
    public static float Median(Universe u) => u.Rules.TraderGrantMedianP > 0f ? u.Rules.TraderGrantMedianP : u.Rules.TraderGrantMedian;
    public static float PerDay(Universe u) => u.Rules.TraderGrantPerDayP > 0f ? u.Rules.TraderGrantPerDayP : u.Rules.TraderGrantPerDay;
    public static float Target(Universe u) => MathF.Max(u.Rules.NewShipStartCredits, u.Rules.TraderGrantTarget);
}

/// <summary>
/// Welle P (B4a): Behörden bleiben bei der Eingliederung. Befund Test 56: Prestige verlangt eine bezahlte Behörde im Sektor, aber die gewöhnliche Eingliederung
/// ließ die Sektor-HQs der Fraktion (auch Gegenbehörden in Spielersektoren) verschwinden, ohne Hinweis. Jetzt gehen Behörden in Sektoren, die danach dem Spieler
/// gehören, an ihn (wie beim Vertrag); zusätzlich nennt eine Zeile eigene Sektoren ohne Behörde.
/// </summary>
public static class AnnexAuthority
{
    /// <summary>Sektoren, in denen Behörden der Fraktion beim Spieler bleiben (null = keine).</summary>
    public static HashSet<SectorId>? KeepSet(Universe u, FactionId f, bool treaty, bool byPlayer)
    {
        if (!byPlayer) return null;
        bool keepPlayer = u.Rules.AnnexKeepsAuthorities && u.PlayerFaction is not null;
        if (!treaty && !keepPlayer) return null;
        var set = new HashSet<SectorId>();
        foreach (var sec in u.Sectors.Values)
        {
            if (treaty && sec.Owner == f) set.Add(sec.Id);
            if (keepPlayer && sec.Owner == u.PlayerFaction) set.Add(sec.Id);
        }
        return set;
    }

    /// <summary>Eigene Sektoren ohne bezahlte eigene Behörde (Hauptquartier oder Sektor-HQ), Id-Reihenfolge.</summary>
    public static List<Sector> Missing(Universe u)
    {
        var list = new List<Sector>();
        if (u.PlayerFaction is not { } me) return list;
        foreach (var sec in u.Sectors.Values.OrderBy(s => s.Id.Value))
            if (sec.Owner == me && !SectorControl.HasAuthority(u, sec, me)) list.Add(sec);
        return list;
    }

    public static string? Line(Universe u)
    {
        var m = Missing(u);
        if (m.Count == 0) return null;
        string names = string.Join(", ", m.Select(s => s.Name));
        string head = m.All(s => s.Name.StartsWith("Sektor", StringComparison.Ordinal)) ? "" : (m.Count == 1 ? "Sektor " : "Sektoren ");
        return $"{head}{names} ohne Behörde – Prestige erst nach Gründung.";
    }

    /// <summary>Anhang für die Eingliederungsmeldung (nur mit der Regel).</summary>
    public static string Suffix(Universe u) => u.Rules.AnnexKeepsAuthorities && Line(u) is { } l ? " " + l : "";
}

/// <summary>
/// Welle P (B4b): Stationsausbau mit mehr Wirkung. Befund Test 56: eine Stufe brachte ~4 Cr/Tick — die Produktion stieg um 25 %, pausierte aber am gleichen
/// Lagerziel. Jetzt Produktion je Stufe <see cref="EconomyRules.StationUpgradeProductionP"/> und Hülle × (1 + <see cref="EconomyRules.StationUpgradeHullShare"/> × Stufe).
/// Größere Lagerziele wurden gemessen und verworfen: der Marktpreis folgt Ziel ÷ Bestand, höhere Ziele hoben Gebote und Betriebsgeld der Station und kosteten
/// den Spieler im Messlauf (1301 Stationen, 40 000 Ticks) 1,5 Mio. Cr statt etwas zu bringen. Kein neues Geld: mehr Ware kostet mehr Zutaten, die Grundeinnahme bleibt
/// gedeckelt (<see cref="PlayerBuilding.IncomePerTick"/>).
/// </summary>
public static class StationUpgradesP
{
    public static float ProductionPerLevel(Universe u) => u.Rules.StationUpgradeProductionP > 0f ? u.Rules.StationUpgradeProductionP : u.Rules.StationUpgradeProduction;

    /// <summary>Hüllenfaktor einer ausgebauten eigenen Station (1 ohne Ausbau). Schneller Weg ohne Zustand.</summary>
    public static float HullFactor(Universe u, Station st)
    {
        if (u.Rules.StationUpgradeHullShare <= 0f || u.WelleO is not { Upgrades.Count: > 0 } s || !s.Upgrades.TryGetValue(st.Id.Value, out var lv) || lv <= 0
            || st.Owner != u.PlayerActor) return 1f;
        return 1f + Math.Min(lv, StationUpgrades.MaxLevel(u)) * u.Rules.StationUpgradeHullShare;
    }

    public static string Extra(Universe u, int level)
    {
        var r = u.Rules;
        var parts = new List<string>();
        if (r.StationUpgradeHullShare > 0f) parts.Add($"Hülle ×{1f + level * r.StationUpgradeHullShare:0.##}");
        return parts.Count == 0 ? "" : ", " + string.Join(", ", parts);
    }
}

/// <summary>
/// Welle P (B5a): Zerfall der Koalition am Sektoranteil mit Haltezeit. Befund Test 51/53: im Krieg verlor der Spieler kurz ein Hauptquartier, der Anteil fiel
/// für wenige Ticks von 36 % auf 27 % und die Koalition zerfiel „unter 30 %“ — die Auswertung alle 2000 Ticks sah nur 36 %. Jetzt muss der Anteil
/// <see cref="EconomyRules.CoalitionBreakTicks"/> ununterbrochen darunter liegen; die Meldung nennt den Anteil.
/// </summary>
public static class CoalitionBreak
{
    public static bool Below(Universe u, float share)
    {
        var r = u.Rules;
        if (r.CoalitionBreakTicks <= 0) return share < r.CoalitionBreakShare;
        if (share >= r.CoalitionBreakShare) { Reset(u); return false; }
        var s = WellePState.Of(u);
        if (s.CoalitionBelowSince < 0) s.CoalitionBelowSince = u.Tick;
        return u.Tick - s.CoalitionBelowSince >= r.CoalitionBreakTicks;
    }

    public static void Reset(Universe u) { if (u.WelleP is { } s) s.CoalitionBelowSince = -1; }

    /// <summary>Text des Zerfallsgrunds „share“ (mit Anteil, wenn die Regel an ist).</summary>
    public static string ShareText(Universe u, float share)
    {
        var r = u.Rules;
        if (r.CoalitionBreakTicks <= 0 || share < 0f) return $"dein Sektoranteil fiel unter {r.CoalitionBreakShare:P0}";
        return $"dein Sektoranteil lag {r.CoalitionBreakTicks / (float)SimClock.TicksPerSecond / 60f:0} min unter {r.CoalitionBreakShare:P0}, jetzt {share:P0}";
    }
}

/// <summary>Welle P: Speichern/Laden/Hash (additiv, v17 bleibt).</summary>
public sealed class WellePSave
{
    public long CoalitionBelowSince { get; set; } = -1;
}

public static class WellePCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleP is not { } c || c.Empty) return;
        s.WelleP = new WellePSave { CoalitionBelowSince = c.CoalitionBelowSince };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleP is not { } w) return;
        u.WelleP = new WellePState { CoalitionBelowSince = w.CoalitionBelowSince };
    }

    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix)
    {
        if (!includePlayerPolitics || u.WelleP is not { } c || c.Empty) return;
        mix(0x2071u);
        mix((ulong)(c.CoalitionBelowSince + 1));
    }
}
