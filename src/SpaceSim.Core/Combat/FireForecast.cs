using SpaceSim.Core.Simulation;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Combat;

/// <summary>Farbstufe der Trefferchance in der Anzeige: grün ab 60 %, gelb 30–59 %, grau darunter.</summary>
public enum ChanceBand { None, Grey, Yellow, Green }

/// <summary>Vorschau eines Schusses: Abstand, Reichweite, Trefferchance (0..1), Farbstufe und die „wirksame“ Reichweite (Chance ≥ 60 %).</summary>
public readonly record struct ShotForecast(float Distance, float Range, float Chance, ChanceBand Band, float EffectiveRange)
{
    /// <summary>„62 %“.</summary>
    public string PercentText => $"{Chance * 100f:0} %";
}

/// <summary>
/// Reine Lesefunktion für die Fernkampf-Anzeige (AP 2): Trefferchance der gewählten Waffe auf das gewählte Ziel bei seinem Abstand. Ruft genau dieselbe
/// <see cref="Hit.Chance"/> mit denselben Eingängen auf wie der Schuss des Spielers (<see cref="Gunnery.Shoot"/>: Waffenprofil des Moduls, Ziel-Panzerung,
/// -Tempo und -Signatur, Schützenfaktor 1; Stationen/Tore über deren <c>Profile</c>) — ändert sich die Kurve dahinter, stimmt die Anzeige ohne Änderung.
/// Würfelt nicht, ändert nichts.
/// </summary>
public static class FireForecast
{
    /// <summary>Schwelle der grünen Stufe.</summary>
    public const float GreenFrom = 0.60f;
    /// <summary>Schwelle der gelben Stufe.</summary>
    public const float YellowFrom = 0.30f;

    /// <summary>Farbstufe einer Chance.</summary>
    public static ChanceBand BandOf(float chance) => chance >= GreenFrom ? ChanceBand.Green : chance >= YellowFrom ? ChanceBand.Yellow : ChanceBand.Grey;

    /// <summary>Trefferchance einer Waffe auf ein Ziel in <paramref name="distance"/> m (Hit.Chance, Schützenfaktor 1).</summary>
    public static float ChanceAt(Universe u, in WeaponProfile w, in TargetProfile t, float distance) => Hit.Chance(w, t, distance, 1f, u.Rules);

    /// <summary>Größte Entfernung (m), bei der die Chance noch mindestens <see cref="GreenFrom"/> beträgt (0 = nie); die Chance fällt mit dem Abstand.</summary>
    public static float EffectiveRange(Universe u, in WeaponProfile w, in TargetProfile t)
    {
        if (w.Range <= 0f || ChanceAt(u, w, t, 0f) < GreenFrom) return 0f;
        if (ChanceAt(u, w, t, w.Range) >= GreenFrom) return w.Range;
        float lo = 0f, hi = w.Range;
        for (int i = 0; i < 24; i++) { float mid = (lo + hi) * 0.5f; if (ChanceAt(u, w, t, mid) >= GreenFrom) lo = mid; else hi = mid; }
        return lo;
    }

    /// <summary>Zielprofil eines Schiffs für die Vorschau (Panzerung, Tempo, Signatur; der Schild spielt für die Chance keine Rolle).</summary>
    public static TargetProfile ProfileOf(Universe u, Ship target, float speed) => new(target.ShieldNow, target.Stats.Armor, speed, Gunnery.Signature(u, target));

    /// <summary>Wirksame Reichweite der Waffe in <paramref name="slot"/> gegen ein Zielprofil (für die Marken am Feuerkegel); 0 ohne Waffe.</summary>
    public static float EffectiveRangeOf(Universe u, Ship ship, int slot, in TargetProfile t) =>
        Gunnery.WeaponAt(u, ship, slot) is { } m ? EffectiveRange(u, WeaponProfile.Of(m), t) : 0f;

    /// <summary>Vorschau für die Waffe in <paramref name="slot"/> auf ein Schiff; <c>null</c> ohne Waffe, ohne Ziel oder bei einem Ziel in anderem Sektor.</summary>
    public static ShotForecast? ForShip(Universe u, Ship ship, int slot, ShipId target)
    {
        if (Gunnery.WeaponAt(u, ship, slot) is not { } m) return null;
        if (!u.Ships.TryGetValue(target, out var victim) || PlayerCombat.PositionOf(u, target) is not { } tp || tp.Sector != ship.Sector || target == ship.Id) return null;
        var w = WeaponProfile.Of(m);
        float speed = u.Fights.Of(target) is { Spatial: true } fe && fe.Of(ship.Id) is { Active: true } mp && fe.Of(target) is { } vp
            ? CombatDynamics.HitSpeed(u, fe, mp, vp, SimClock.TickInterval) : tp.Speed;   // Dynamisches Gefecht: Quertempo wie im Schuss
        var prof = ProfileOf(u, victim, speed);
        float dist = Vec2.Distance(ship.Position, tp.Pos);
        float c = ChanceAt(u, w, prof, dist);
        return new ShotForecast(dist, w.Range, c, BandOf(c), EffectiveRange(u, w, prof));
    }

    /// <summary>Vorschau gegen eine Station oder ein Tor (Abstand zur Außenhaut wie im Schuss, <see cref="PlayerGunnery.TryFireAtStation"/>).</summary>
    public static ShotForecast? ForSiege(Universe u, Ship ship, int slot, SiegeRef target)
    {
        if (Gunnery.WeaponAt(u, ship, slot) is not { } m || SiegeTargets.Resolve(u, target) is not { } st || st.Sector != ship.Sector) return null;
        var w = WeaponProfile.Of(m);
        float dist = MathF.Max(0f, Vec2.Distance(ship.Position, st.Position) - st.Radius);
        var prof = st.Profile;
        float c = ChanceAt(u, w, prof, dist);
        return new ShotForecast(dist, w.Range, c, BandOf(c), EffectiveRange(u, w, prof));
    }

    /// <summary>
    /// Die beste Vorschau über alle Waffen des Spielerschiffs gegen ein Schiffsziel (höchste Chance; für den Zielpfeil und die Zielkarte). <c>null</c>, wenn
    /// keine Waffe das Ziel anzeigen kann.
    /// </summary>
    public static ShotForecast? BestForShip(Universe u, Ship ship, ShipId target)
    {
        ShotForecast? best = null;
        foreach (int slot in PlayerGunnery.WeaponSlots(u, ship))
            if (ForShip(u, ship, slot, target) is { } f && (best is null || f.Chance > best.Value.Chance)) best = f;
        return best;
    }
}
