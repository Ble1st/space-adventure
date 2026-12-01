using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle H (1): Deckel für den Ansehensverlust des Spielers durch umkämpfte Sektoren (<see cref="EconomyRules.PlayerContestLossPerDay"/>). Rein, ohne Zustand:
/// der Tagesdeckel wird gleichmäßig auf die Beziehungsschritte (<see cref="EconomyRules.RelationStepTicks"/>) verteilt.
/// </summary>
public static class PlayerContestCap
{
    /// <summary>Verlust eines Beziehungsschritts (positiv) nach dem Deckel; ohne Regel unverändert.</summary>
    public static float Limit(EconomyRules r, float raw)
    {
        if (raw <= 0f || r.PlayerContestLossPerDay <= 0f || r.DayTicks <= 0 || r.RelationStepTicks <= 0) return raw;
        float perStep = r.PlayerContestLossPerDay * r.RelationStepTicks / r.DayTicks;
        return MathF.Min(raw, perStep);
    }
}

/// <summary>
/// Welle H (2): Durchgangsrecht des Spielers trotz Sperren (<see cref="EconomyRules.PlayerTransitRight"/>). Außerhalb eines Krieges mit der Sektorfraktion
/// wird eine Abweisung ohne Verbrechen (Politik, Embargo) zu Zoll, wenn (a) der Spieler im Sektor eine eigene, fertige und bezahlte Station hat oder
/// (b) ein leeres Spielerschiff ein Tor der Hauptroute benutzt. Nur Spielerprofile; NPCs und Krieg bleiben wie bisher.
/// </summary>
public static class PlayerTransit
{
    /// <summary>Darf eine Abweisung ohne Verbrechen für dieses Profil an dieser Seite zu Zoll werden?</summary>
    public static bool Relieved(Universe u, Gate? gate, Sector sector, MobilityProfile profile)
    {
        if (!u.Rules.PlayerTransitRight || profile.Actor != u.PlayerActor || u.PlayerFaction is not { } me) return false;
        if (sector.Owner.Value == 0 || sector.Owner == me || Wars.AtWar(u, sector.Owner, me)) return false;
        // gesucht (ab „verwarnt“) bei der Sektorfraktion: kein Durchgangsrecht — die Spielersperre für Verbrecher bleibt
        if (Wanted.LevelOf(u, u.PlayerActor, sector.Owner) >= 2) return false;
        if (OwnPresence(u, sector)) return true;
        return gate is { MainRoute: true } && !profile.Laden;
    }

    /// <summary>Hat der Spieler im Sektor eine eigene, fertige und bezahlte (nicht ruhende) Station?</summary>
    public static bool OwnPresence(Universe u, Sector sector)
    {
        foreach (var id in sector.Stations)
            if (u.Stations.TryGetValue(id, out var st) && st.Owner == u.PlayerActor && !st.IsBuildSite && !PlayerUpkeep.Unpaid(u, st)) return true;
        return false;
    }
}
