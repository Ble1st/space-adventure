using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Forschungsboni (docs/FORSCHUNG.md „Forschungsboni“): abgeschlossene Projekte mit <see cref="ResearchProject.Effects"/> wirken fraktionsweit.
/// Prozent-Boni werden über alle abgeschlossenen Projekte summiert (gedeckelt durch <see cref="EconomyRules.ResearchEffectCap"/>), die Sprungwerte
/// (<c>jump*</c>) nehmen den besten Wert. Wirkstellen: Abbau (Kontakt und Laser, an der Abbaustelle — zählt nicht in die Flottenkapazität), Nachladen
/// (<see cref="Combat.Gunnery"/>), Schildregeneration, Treibstoffverbrauch und eingebauter Sprungantrieb (in <see cref="Ship.RecomputeStats"/>),
/// Wartung (<see cref="Maintenance.StationFactor"/>) und Reparaturpreis. Rein, ohne Zufall; je Fraktion zwischengespeichert, bis sie ein weiteres Projekt abschließt.
/// </summary>
public static class ResearchEffects
{
    public const string Mining = "mining", Reload = "reload", ShieldRegen = "shieldRegen", Fuel = "fuel", Maintenance = "maintenance", Repair = "repair";
    /// <summary>Ausbau Punkt 7: Schildkapazität aller Schiffe, Preis von Schiffen und Verbesserungen an Werften der Fraktion.</summary>
    public const string Shield = "shield", ShipPrice = "shipPrice";
    public const string JumpRange = "jumpRange", JumpCharge = "jumpCharge", JumpCooldown = "jumpCooldown", JumpDraw = "jumpDraw", JumpFuel = "jumpFuel";

    /// <summary>Alle gültigen Schlüssel der Weltdatei.</summary>
    public static readonly IReadOnlyList<string> Keys = new[] { Mining, Reload, ShieldRegen, Fuel, Maintenance, Repair, Shield, ShipPrice, JumpRange, JumpCharge, JumpCooldown, JumpDraw, JumpFuel };

    /// <summary>Prozent-Boni (summiert, gedeckelt); die übrigen sind Werte des eingebauten Sprungantriebs (bester Wert).</summary>
    public static bool IsPercent(string key) => key is Mining or Reload or ShieldRegen or Fuel or Maintenance or Repair or Shield or ShipPrice;

    /// <summary>Anzeigetext eines Bonus („Abbau +10 %“, „Sprungantrieb 1 Sprung“).</summary>
    public static string Describe(string key, float value) => key switch
    {
        Mining => $"Abbau +{value * 100f:0} %",
        Reload => $"Nachladen −{value * 100f:0} %",
        ShieldRegen => $"Schildregeneration +{value * 100f:0} %",
        Fuel => $"Treibstoff −{value * 100f:0} %",
        Maintenance => $"Wartung −{value * 100f:0} %",
        Repair => $"Reparatur −{value * 100f:0} %",
        Shield => $"Schildkapazität +{value * 100f:0} %",
        ShipPrice => $"Werftpreise −{value * 100f:0} %",
        JumpRange => $"alle Schiffe: Sprungantrieb {value:0} Sprung",
        _ => "",
    };

    /// <summary>Kurztexte aller Boni eines Projekts (ohne die Nebenwerte des Sprungantriebs).</summary>
    public static IEnumerable<string> Texts(ResearchProject p) =>
        p.Effects.Where(kv => IsPercent(kv.Key) || kv.Key == JumpRange).OrderBy(kv => Array.IndexOf(Keys.ToArray(), kv.Key)).Select(kv => Describe(kv.Key, kv.Value));

    /// <summary>Wirken Forschungsboni überhaupt?</summary>
    public static bool Active(Universe u) => u.Rules.ResearchEffects && u.Rules.ResearchActive && u.Research.Count > 0;

    /// <summary>Bonus einer Fraktion (0 = keiner).</summary>
    public static float Of(Universe u, FactionId? faction, string key)
    {
        if (!Active(u) || faction is not { } f || !u.Factions.TryGetValue(f, out var fac)) return 0f;
        var state = fac.Research;
        if (state.Completed.Count == 0) return 0f;
        if (state.EffectCache is null || state.EffectCacheCount != state.Completed.Count)
        {
            var sum = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (var p in u.Research.Projects)
            {
                if (p.Effects.Count == 0 || !state.IsCompleted(p.Key)) continue;
                foreach (var (k, v) in p.Effects)
                    sum[k] = IsPercent(k) ? sum.GetValueOrDefault(k) + v : MathF.Max(sum.GetValueOrDefault(k), v);
            }
            foreach (var k in sum.Keys.Where(IsPercent).ToList()) sum[k] = Math.Clamp(sum[k], 0f, MathF.Max(0f, u.Rules.ResearchEffectCap));
            state.EffectCache = sum; state.EffectCacheCount = state.Completed.Count;
        }
        return state.EffectCache.GetValueOrDefault(key);
    }

    /// <summary>Bonus für ein Schiff (Fraktion seines Besitzers; freie Kapitäne haben keine).</summary>
    public static float OfShip(Universe u, Ship ship, string key) => Active(u) ? Of(u, u.FactionOf(ship), key) : 0f;

    /// <summary>Ausbau Punkt 7: Preisfaktor für Schiffe und Verbesserungen an dieser Werft (1 = kein Bonus).</summary>
    public static float YardFactor(Universe u, Station st) => Active(u) ? 1f - OfStation(u, st, ShipPrice) : 1f;

    /// <summary>Bonus für eine Station (Tech-Stand wie die Freischaltungen: Fraktion des Besitzers, sonst des Sektors).</summary>
    public static float OfStation(Universe u, Station st, string key) => Active(u) ? Of(u, Research.TechOf(u, st), key) : 0f;

    /// <summary>
    /// Wendet die Schiffsboni auf frisch berechnete Werte an (aus <see cref="Ship.RecomputeStats"/>): Schildregeneration, Treibstoffverbrauch und — wenn das
    /// Schiff selbst keinen besseren hat — den eingebauten Sprungantrieb samt Fähigkeit <see cref="Capability.Jump"/>.
    /// </summary>
    public static void ApplyToShip(Universe u, Ship ship)
    {
        if (!Active(u) || u.FactionOf(ship) is not { } f) return;
        var s = ship.Stats;
        float shield = Of(u, f, ShieldRegen), fuel = Of(u, f, Fuel);
        if (shield > 0f) s.ShieldRegen *= 1f + shield;
        float cap = Of(u, f, Shield);
        if (cap > 0f) s.Shield *= 1f + cap;   // Ausbau Punkt 7: Schildkapazität
        if (fuel > 0f) s.FuelUsePerUnit *= 1f - fuel;
        int range = (int)MathF.Round(Of(u, f, JumpRange));
        if (range <= 0) return;
        if (s.JumpRange <= 0)
        {
            s.JumpRange = range; s.JumpChargeTicks = Of(u, f, JumpCharge); s.JumpCooldownTicks = Of(u, f, JumpCooldown);
            s.JumpDraw = Of(u, f, JumpDraw); s.JumpFuel = Of(u, f, JumpFuel);
        }
        else if (range > s.JumpRange) s.JumpRange = range;   // Modul: bessere Lade-/Abklingwerte bleiben, die Reichweite das Bessere
        s.Capabilities |= Capability.Jump;
        ship.Capabilities = s.Capabilities;
    }

    /// <summary>Nach einem abgeschlossenen Projekt mit Schiffsboni: Werte aller Schiffe der Fraktion neu berechnen (Id-Reihenfolge).</summary>
    public static void OnCompleted(Universe u, FactionId faction, ResearchProject p)
    {
        if (!Active(u) || !p.Effects.Keys.Any(k => k is ShieldRegen or Fuel or JumpRange or Shield)) return;
        foreach (var ship in u.ShipsById())
            if (u.FactionOf(ship) == faction) ship.RecomputeStats(u);
    }
}
