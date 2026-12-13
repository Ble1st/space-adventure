using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Combat;

/// <summary>
/// Gesetzlose Ziele (Schalter <see cref="EconomyRules.LawfulTargets"/>, docs/KAMPF.md „Gesetzlose Ziele“; Handytest: „Wenn die Fraktion nicht kriminell oder
/// boshaft ist, soll sie nicht eingreifen“). Greift der Spieler Ziele einer kriminellen oder boshaften Partei an, ist das kein Verbrechen — keine Fahndung, kein
/// Ansehensverlust, keine Polizei gegen ihn. Eine einzige reine Regel für alle Pfade (Schiffsangriff <c>PlayerCombat.Engage</c>, Flottenangriff, Belagerung,
/// Abschüsse, Stationsurteil <see cref="AttackVerdict"/>, Stationsverteidigung):
/// <list type="bullet">
/// <item><b>Gesetzlos für alle Behörden</b> (<see cref="Lawless"/>): Akteure der Art Gesetzloser (Piratengruppen, Banditenfraktion) und Mitglieder einer etablierten
/// Banditenfraktion (ihre Firmen, Stationen, Schiffe).</item>
/// <item><b>Für eine bestimmte Behörde</b> (<see cref="ExemptFor"/>): das Ziel wird von ihr gesucht (Fahndungseintrag bei dieser Fraktion) oder seine Fraktion
/// führt Krieg mit ihr.</item>
/// </list>
/// Angriffe auf rechtschaffene Fraktionen bleiben Verbrechen wie bisher. Kein Zufall, kein Zustand.
/// </summary>
public static class LawfulTarget
{
    public static bool Active(Universe u) => u.Rules.LawfulTargets;

    /// <summary>Ist der Besitzer für jede Behörde gesetzlos (Gesetzloser oder Mitglied einer etablierten Banditenfraktion)? Nur mit Schalter.</summary>
    public static bool Lawless(Universe u, ActorId owner)
    {
        if (!u.Rules.LawfulTargets || owner == u.PlayerActor || !u.Actors.TryGetValue(owner, out var a)) return false;
        if (a.Kind == ActorKind.Outlaw) return true;
        return a.Membership is { } m && Bandits.IsEstablished(u, m);
    }

    /// <summary>Ist der Angriff auf diesen Besitzer für die Behörde <paramref name="authority"/> straflos (gesetzlos, von ihr gesucht oder mit ihr im Krieg)?</summary>
    public static bool ExemptFor(Universe u, ActorId owner, FactionId authority)
    {
        if (!u.Rules.LawfulTargets) return false;
        if (Lawless(u, owner)) return true;
        if (u.Actors.TryGetValue(owner, out var a) && a.Wanted.TryGetValue(authority, out var w) && Wanted.Level(u.Rules, w.Heat) >= 1) return true;
        return u.FactionOf(owner) is { } f && f != authority && Wars.AtWar(u, f, authority);
    }

    /// <summary>Behörden, bei denen ein Angriff auf <paramref name="victimOwner"/> in <paramref name="sector"/> ein Verbrechen wäre (ohne Schalter: alle zuständigen).</summary>
    public static List<FactionId> Authorities(Universe u, SectorId sector, ActorId victimOwner)
    {
        var all = Wanted.AssaultAuthorities(u, sector, victimOwner);
        if (!u.Rules.LawfulTargets) return all;
        return all.Where(f => !ExemptFor(u, victimOwner, f)).ToList();
    }

    /// <summary>
    /// Ist ein Angriff des Spielers auf einen Besitzer ein Verbrechen? Alte Regel (kein Gesetzloser, kein Krieg) und mit Schalter zusätzlich: es gibt noch eine
    /// zuständige Behörde, für die das Ziel nicht straflos ist. Ohne zuständige Behörde (frei) bleibt es wie bisher.
    /// </summary>
    public static bool IsCrime(Universe u, SectorId sector, ActorId victimOwner)
    {
        if (PlayerCombat.IsOutlaw(u, victimOwner) || Wars.AtWar(u, u.PlayerActor, victimOwner)) return false;
        if (!u.Rules.LawfulTargets) return true;
        if (Lawless(u, victimOwner)) return false;
        var all = Wanted.AssaultAuthorities(u, sector, victimOwner);
        return all.Count == 0 || all.Any(f => !ExemptFor(u, victimOwner, f));
    }
}
