using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Gründungen des Spielers als Baustelle (docs/POLITIK.md „Gründungen als Baustelle“, Regel <see cref="EconomyRules.FoundingSites"/>): Büro, Firmensitz,
/// Sektorbehörde, Hauptquartier und Polizeiwache werden nicht mehr fertig gekauft, sondern legen über den gewöhnlichen Weg
/// (<see cref="ConstructionRules.StartSite"/>) eine Baustelle des Spielers an — Treuhandgeld = Kosten der Gründung aus der Spielerkasse, Stückliste
/// <see cref="ConstructionRules.Bill"/>, Material und Montage durch eigene Bauschiffe (wie <see cref="PlayerBuilding"/>). Dieselben Voraussetzungen wie bisher werden bei
/// der Gründung geprüft; erst bei Fertigstellung (<see cref="ConstructionRules.Complete"/> → <see cref="OnCompleted"/>) wirken Einfluss, Befehlsbonus und Dienste.
/// KI-Gründungen bleiben unverändert (sie rufen diese Klasse nie auf).
/// </summary>
public static class PlayerFounding
{
    /// <summary>Gründet der Spieler diesen Typ über eine Baustelle (Regel an, eigene Stationen an, Baustellen im Typ möglich)?</summary>
    public static bool Active(Universe u, StationType? t) =>
        t is not null && u.Rules.FoundingSites && u.Rules.PlayerBuilding && ConstructionRules.UsesSites(u, t);

    /// <summary>Laufende Gründungs-Baustellen des Spielers (Ziel ist eine Regierungsstation), Id-Reihenfolge.</summary>
    public static List<Station> PendingSites(Universe u) =>
        u.StationsById().Where(s => s.Owner == u.PlayerActor && s.Site is { Abandoned: false } bs
                                    && u.StationTypes.TryGetValue(bs.TypeKey, out var t) && t.Government != GovernmentKind.None).ToList();

    /// <summary>Laufende eigene Gründungs-Baustellen eines Typs (optional nur in einem Sektor).</summary>
    public static List<Station> Pending(Universe u, string typeKey, SectorId? sector = null) =>
        u.StationsById().Where(s => s.Owner == u.PlayerActor && s.Site is { Abandoned: false } bs && bs.TypeKey == typeKey && (sector is null || s.Sector == sector)).ToList();

    /// <summary>Ist die Station eine Gründungs-Baustelle (Zieltyp eine Regierungsstation)?</summary>
    public static bool IsFoundingSite(Universe u, Station st) =>
        st.Site is { } bs && u.StationTypes.TryGetValue(bs.TypeKey, out var t) && t.Government != GovernmentKind.None;

    /// <summary>
    /// Legt die Gründungs-Baustelle an (ohne Prüfung; die Gründungsprüfung vorher): Kosten aus der Spielerkasse als Treuhandgeld, Besitzer und Investor der Spieleraktor.
    /// </summary>
    public static Station Start(Universe u, StationType t, SectorId sector, Vec2 spot, float cost)
    {
        using (MoneyScope.Enter(u.Player.Treasury, MoneyCat.Build, () => "Baustelle " + t.Name)) u.Player.Treasury.Credits -= cost;   // Geldverlauf: Kategorie Bau
        var site = ConstructionRules.StartSite(u, t, sector, spot, u.PlayerActor, cost, null, null, u.PlayerActor, reuseAbandoned: false);
        u.Events.Publish(new PlayerSiteStarted(site.Id, sector, t.Key, cost));
        return site;
    }

    /// <summary>
    /// Freie eigene Bauschiffe für eine Baustelle (Übersicht „Baustellen“): Schiffe des Spielers mit Bauausleger, die nicht schon eine Baustelle bedienen und die
    /// Baustelle erreichen können; nächstes zuerst (gleicher Sektor, dann Reisezeit, dann Id). Das aktive Schiff zählt nicht.
    /// </summary>
    public static List<Ship> FreeBuilders(Universe u, Station site) =>
        u.ShipsById()
            .Where(s => s.Owner == u.PlayerActor && s.Id != u.PlayerShip && !s.IsDerelict && s.Has(Capability.Construction)
                        && !u.Stations.Values.Any(st => st.Site is { } b && b.Builder == s.Id)
                        && (s.Transit is not null ? u.IsReachable(s.Transit.ToSector, site.Sector, GateAccess.ProfileOf(u, s)) : u.IsReachable(s.Sector, site.Sector, GateAccess.ProfileOf(u, s))))
            .OrderBy(s => s.Sector == site.Sector ? 0 : 1).ThenBy(s => Travel.Estimate(u, s.Sector, s.Position, site.Sector, site.DockPoint(s.Id), s)).ThenBy(s => s.Id.Value)
            .ToList();

    /// <summary>Stückliste der Gründung als Text (Anzeige in den Angeboten).</summary>
    public static string BillText(Universe u, StationType t) =>
        ConstructionRules.Bill(u, t) is { } bill ? PlayerBuilding.BillText(u, bill) : "—";

    /// <summary>Hinweistext für die Angebote: was die Baustellen-Gründung verlangt.</summary>
    public static string SiteHint(Universe u, StationType t) =>
        $"als Baustelle: {PlayerBuilding.BillText(u, ConstructionRules.Bill(u, t) ?? new Dictionary<GoodId, float>())} — ein Bauschiff (Befehl „Bauen“) liefert und montiert, erst danach wirkt es";

    /// <summary>Meldung nach dem Anlegen der Baustelle.</summary>
    public static string SiteMessage(Universe u, Station site, float cost) =>
        $"{site.Name} angelegt ({cost:0} Cr Treuhandgeld) — Material: {BillText(u, u.StationTypes[site.Site!.TypeKey])}. Ein Bauschiff mit Befehl „Bauen“ liefert und montiert; erst die fertige Station wirkt.";

    /// <summary>
    /// Fertigstellung einer Spieler-Baustelle: für Gründungen (Zieltyp Regierungsstation) die Ereignisse und Nebenwirkungen, die sonst der Direktkauf hatte
    /// (Hauptquartier: Heimatbasis eigener Kampfschiffe; Sektorkontrolle sofort neu).
    /// </summary>
    public static void OnCompleted(Universe u, Station st, float cost)
    {
        if (st.Owner != u.PlayerActor || !u.StationTypes.TryGetValue(st.TypeKey, out var t) || t.Government == GovernmentKind.None) return;
        var sec = u.Sectors[st.Sector];
        switch (t.Government)
        {
            case GovernmentKind.Headquarters:
                foreach (var s in u.ShipsById())
                    if (s.Owner == u.PlayerActor && s.Has(Capability.Combat) && !(u.Stations.TryGetValue(s.HomeBase, out var home) && home.Owner == u.PlayerActor))
                        s.HomeBase = st.Id;
                u.Events.Publish(new PlayerHqFounded(st.Id, st.Sector, cost));
                break;
            case GovernmentKind.SectorHq: u.Events.Publish(new PlayerSeatFounded(st.Id, st.Sector, cost)); break;
            case GovernmentKind.CompanySeat: u.Events.Publish(new CompanySeatFounded(u.PlayerActor, st.Id, st.Sector, cost)); break;
            case GovernmentKind.Office: u.Events.Publish(new OfficeFounded(u.PlayerActor, st.Id, st.Sector, cost)); break;
        }
        if (SectorControl.Update(u, sec)) u.TouchAccess();
    }
}

/// <summary>
/// Polizeiwache des Spielers (Regel <see cref="EconomyRules.PlayerPolice"/>): nur in einem Sektor, in dem er eine fertige eigene Sektorbehörde oder ein
/// Hauptquartier hat; immer als Baustelle (<see cref="PlayerFounding"/>). Die fertige Wache gibt Einfluss 2 und Sicherheit 2 (Abdeckung für höhere Sperrstufen
/// über <see cref="SectorControl"/>) und ihre Dienste (Gericht, Kopfgeld, Reparatur, Hangar, Aufrüsten). Eigene Polizeischiffe der Fraktion gibt es nicht:
/// die Polizeilogik (<see cref="SecuritySystem"/>, <c>PoliceCommands</c>) ist auf KI-Fraktionen gebaut (Runde 38) — offen, siehe docs/POLITIK.md.
/// </summary>
public static class PlayerPolice
{
    public static StationType? PoliceType(Universe u) => u.StationTypes.TryGetValue(u.Rules.PlayerPoliceType, out var t) ? t : null;

    public static float Cost(Universe u, StationType t) => t.BuildCost * u.Rules.StationBuildCostFactor;

    /// <summary>Polizeiwachen des Spielers (fertig, Id-Reihenfolge).</summary>
    public static List<Station> Stations(Universe u) =>
        u.StationsById().Where(s => !s.IsBuildSite && s.Owner == u.PlayerActor && StationProtection.KindOf(u, s) == GovernmentKind.Police).ToList();

    /// <summary>Hat der Spieler im Sektor eine fertige eigene Sektorbehörde oder ein Hauptquartier (Voraussetzung)?</summary>
    public static bool HasAuthority(Universe u, SectorId sector) =>
        u.Sectors.TryGetValue(sector, out var sec)
        && sec.Stations.Any(id => u.Stations.TryGetValue(id, out var st) && !st.IsBuildSite && st.Owner == u.PlayerActor
                                  && StationProtection.KindOf(u, st) is GovernmentKind.SectorHq or GovernmentKind.Headquarters);

    /// <summary>Warum der Spieler in <paramref name="sector"/> jetzt keine Polizeiwache bauen kann (null = er kann). Rein.</summary>
    public static string? FoundIssue(Universe u, SectorId sector)
    {
        var r = u.Rules;
        if (!r.PlayerPolice || !r.FoundingSites) return "Eigene Polizeiwachen sind abgeschaltet.";
        if (u.PlayerFaction is null) return "Du bist keine eigene Fraktion.";
        if (PoliceType(u) is not { } t) return "Kein Wachentyp in dieser Welt.";
        if (!PlayerFounding.Active(u, t)) return "Eigene Bauten sind in dieser Welt nicht möglich.";
        if (!u.Sectors.TryGetValue(sector, out var sec)) return "Unbekannter Sektor.";
        if (!HasAuthority(u, sector)) return $"In {sec.Name} brauchst du erst eine fertige eigene Sektorbehörde oder ein Hauptquartier.";
        if (!u.Ships.TryGetValue(u.PlayerShip, out var ship) || ship.Sector != sector || ship.Transit is not null) return "Dein aktives Schiff muss im Sektor sein.";
        int have = Stations(u).Count(s => s.Sector == sector) + PlayerFounding.Pending(u, t.Key, sector).Count;
        if (have >= Math.Max(1, r.PlayerPolicePerSector)) return "Hier hast du schon eine Polizeiwache (oder baust eine).";
        float cost = Cost(u, t);
        if (u.Player.Treasury.Credits < cost) return $"Kasse reicht nicht ({cost:0} Cr nötig).";
        if (Outposts.FreeSpot(u, sec, ship.Position, t.Radius, t.Radius + 18f, 150f) is null) return "Kein freier Platz in der Nähe des Schiffs.";
        return null;
    }

    /// <summary>Legt die Baustelle der Wache an (ohne Prüfung; <see cref="FoundIssue"/> vorher).</summary>
    public static Station Found(Universe u, SectorId sector)
    {
        var t = PoliceType(u)!;
        var sec = u.Sectors[sector];
        var ship = u.Ships[u.PlayerShip];
        var spot = Outposts.FreeSpot(u, sec, ship.Position, t.Radius, t.Radius + 18f, 150f)!.Value;
        return PlayerFounding.Start(u, t, sector, spot, Cost(u, t));
    }

    /// <summary>Warum die Wache <paramref name="id"/> nicht aufgegeben werden kann (null = sie kann).</summary>
    public static string? CloseIssue(Universe u, StationId id)
    {
        if (!u.Stations.TryGetValue(id, out var st) || st.Owner != u.PlayerActor || st.IsBuildSite || StationProtection.KindOf(u, st) != GovernmentKind.Police) return "Keine eigene Polizeiwache.";
        if (SpaceSim.Core.Combat.Siege.Of(u, id) is not null) return "Wird belagert.";
        return null;
    }

    /// <summary>Gibt die Wache auf (kein Erlös), Sektorkontrolle sofort neu.</summary>
    public static void Close(Universe u, StationId id)
    {
        var st = u.Stations[id];
        var sec = u.Sectors[st.Sector];
        Departures.RemoveStation(u, st, DepartureReason.Sold, "closed");
        if (SectorControl.Update(u, sec)) u.TouchAccess();
        if (sec.Access.EntryLevel > SectorControl.MaxLevel(u, sec)) FactionPolicySystem.SetLevel(u, sec, SectorControl.MaxLevel(u, sec));
    }
}
