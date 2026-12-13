using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle G: der Sitz einer etablierten Banditenfraktion ist gefallen. <paramref name="Released"/> = Werke im Sektor, die herrenlos wurden;
/// <paramref name="Scattered"/> = zerstreute Schutzschiffe; <paramref name="NewSeat"/> = Not-Sitz (default = keiner, die Bande ist sitzlos). Nur Anzeige.
/// </summary>
public sealed record BanditSeatLost(ActorId Bandit, SectorId Sector, int Released, int Scattered, StationId NewSeat, SectorId NewSector, string Text) : SimEvent;

/// <summary>Welle G: eine sitzlose Banditenfraktion hat wieder einen Sitz gebaut (später, sobald Raum frei und die Kasse reicht). Nur Anzeige.</summary>
public sealed record BanditReseated(ActorId Bandit, StationId Seat, SectorId Sector, float Cost, string Text) : SimEvent;

/// <summary>
/// Welle G (G2, docs/KAMPF.md „Welle G“): Befund der Spieltests — der Sitz der etablierten Banditen (<see cref="Bandits.IsEstablished(Universe, ActorId)"/>,
/// Versteck-Typ „Freistatt“) wurde bei Hülle 0 nur ausgeschaltet (<see cref="Combat.StationCombat"/>, Verstecke) und kam nach der Reparatur mit 25 % Hülle
/// zurück; Abgrund ließ sich nur mit einem Trick halten. Mit <see cref="EconomyRules.BanditSeatFalls"/> wird er zerstört. Folgen (kein Zufall, Id-Reihenfolge):
/// die Werke der Bande im Sitzsektor werden herrenlos (gehören den Freien Kapitänen — die Bande verliert den Sektor über die Einflussregel), die Schutzflotte
/// zerstreut sich (Abgang Grund c „seat_lost“), Kaperschiffe bleiben ohne Heimat. Ein Not-Sitz entsteht sofort nur, wenn die Bandenkasse ihn ganz bezahlt
/// (<see cref="EconomyRules.BanditSeatCostFactor"/>, keine Geldquelle), in einem herrenlosen oder eigenen Sektor ohne Spielereigentum — nicht im verlorenen
/// Sektor vor Ablauf von <see cref="EconomyRules.BanditSeatRebuildTicks"/>. Sonst bleibt die Bande sitzlos; <see cref="BanditSystem"/> versucht es in seinem
/// Takt wieder. Die Handlungsfähigkeitsprüfung meldet „kein Versteck“ (wie bisher), löst aber keine Notbeschaffung aus — Gesetzlose bekommen keine.
/// </summary>
public static class BanditSeatLoss
{
    /// <summary>Fällt diese Station nach der neuen Regel (Sitz einer etablierten Banditenfraktion, nicht unsterblich)?</summary>
    public static bool Applies(Universe u, Station st) =>
        u.Rules.BanditSeatFalls && !st.Immortal && !st.IsBuildSite && StationProtection.IsHideout(u, st) && Bandits.IsEstablished(u, st.Owner)
        && Bandits.Seat(u, st.Owner)?.Id == st.Id;   // Banditenwelle: ein weiteres Versteck (nach einem Zusammenschluss) ist nicht der Sitz

    /// <summary>Folgen des Sitzverlusts (nach dem Abgang der Station).</summary>
    public static void OnLost(Universe u, ActorId bandit, SectorId sector)
    {
        if (!u.Actors.TryGetValue(bandit, out var a)) return;
        a.BanditSeatLostTick = Math.Max(1L, u.Tick);
        a.BanditSeatLostSector = sector.Value;
        // Werke im Sitzsektor: herrenlos (Freie Kapitäne) — Markt, Lager und Kasse bleiben bei der Station
        int released = 0;
        if (u.Sectors.TryGetValue(sector, out var sec))
            foreach (var id in sec.Stations.OrderBy(i => i.Value).ToList())
                if (u.Stations.TryGetValue(id, out var st) && st.Owner == bandit && !StationProtection.IsHideout(u, st))
                {
                    StationOwnership.Transfer(u, st, u.FreeActor, "bandit_seat_lost");   // Welle J (5)
                    released++;
                }
        // Schutzflotte zerstreut sich (Abgang Grund c), Kaperschiffe bleiben, verlieren aber ihre Heimat
        int scattered = 0;
        foreach (var s in u.ShipsById().ToList())
        {
            if (s.Owner != bandit || !u.Ships.ContainsKey(s.Id)) continue;
            if (Wars.IsWarship(s) && !u.Fights.IsEngaged(s.Id)) { Departures.RemoveShip(u, s, DepartureReason.Unprofitable, "seat_lost"); scattered++; continue; }
            if (!u.Stations.ContainsKey(s.HomeBase)) { s.HomeBase = default; if (s.Command is ReturnCommand) Commands.Cancel(u, s, "Sitz gefallen"); }
        }
        if (sec is not null && SectorControl.Update(u, sec)) u.TouchAccess();
        var seat = TryReseat(u, a, immediate: true);
        string name = u.ActorName(bandit);
        string where = sec?.Name ?? "?";
        string text = seat is null
            ? $"Sitz von {name} in {where} zerstört — die Bande ist ohne Sitz, ihre Werke dort sind herrenlos."
            : $"Sitz von {name} in {where} zerstört — Not-Sitz in {u.Sectors[seat.Sector].Name}.";
        u.Events.Publish(new BanditSeatLost(bandit, sector, released, scattered, seat?.Id ?? default, seat?.Sector ?? default, text));
    }

    /// <summary>Sitz-Typ der Banditen: Versteck-Typ mit dem größten Einfluss (dann Schlüssel); null = keiner.</summary>
    public static StationType? SeatType(Universe u) =>
        u.StationTypes.Values.Where(t => t.Hideout).OrderByDescending(t => t.Influence).ThenBy(t => t.Key, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Preis eines neuen Sitzes aus der Bandenkasse.</summary>
    public static float Cost(Universe u, StationType t) => t.BuildCost * MathF.Max(0f, u.Rules.StationBuildCostFactor) * MathF.Max(0f, u.Rules.BanditSeatCostFactor);

    /// <summary>
    /// Mögliche Sitzsektoren (Sprünge vom verlorenen Sektor, dann Id): herrenlos oder eigener Sektor, kein Spielereigentum (Station oder Behörde), der
    /// verlorene Sektor erst nach der Sperrfrist. Rein.
    /// </summary>
    public static IEnumerable<Sector> Candidates(Universe u, Actor a)
    {
        var fid = new FactionId(a.Id.Value);
        var lost = new SectorId(a.BanditSeatLostSector);
        bool blocked = a.BanditSeatLostTick != 0 && u.Tick - a.BanditSeatLostTick < u.Rules.BanditSeatRebuildTicks;
        var player = new HashSet<int>(PlayerSeats.Seats(u).Select(s => s.Sector.Value));
        foreach (var st in u.Stations.Values) if (st.Owner == u.PlayerActor) player.Add(st.Sector.Value);
        int Hop(Sector s) { int h = lost.Value != 0 ? u.Hops(lost, s.Id) : 0; return h < 0 ? int.MaxValue : h; }
        return u.Sectors.Values
            .Where(s => (s.Owner.Value == 0 || s.Owner == fid) && !player.Contains(s.Id.Value) && !(blocked && s.Id == lost)
                        && !JumpOnlySectors.Is(u, s))   // nie in einen torlosen Sprungsektor (die Bande käme nicht hin)
            .OrderBy(Hop).ThenBy(s => s.Id.Value).ToList();
    }

    /// <summary>
    /// Neuer Sitz, wenn die Bande keinen hat, die Kasse den vollen Preis trägt und ein Sektor frei ist (keine Geldquelle). <paramref name="immediate"/> =
    /// direkt nach dem Verlust (Not-Sitz), sonst ein späterer Versuch im Takt des <see cref="BanditSystem"/>. null = keiner.
    /// </summary>
    public static Station? TryReseat(Universe u, Actor a, bool immediate)
    {
        if (!u.Rules.BanditSeatFalls || !Bandits.IsEstablished(u, a.Id) || Bandits.Seat(u, a.Id) is not null || SeatType(u) is not { } t) return null;
        float cost = Cost(u, t);
        if (BanditSurge.Wealth(u, a) < cost) return null;   // Banditenwelle: Kasse + Fonds (ohne Welle die Kasse)
        foreach (var sec in Candidates(u, a))
        {
            var own = sec.Stations.Where(id => u.Stations.TryGetValue(id, out var s) && s.Owner == a.Id).Select(id => u.Stations[id].Position).ToList();
            var anchor = own.Count > 0 ? own[0] : StationSpread.OuterAnchor(u, sec);
            float max = MathF.Max(220f, sec.Extent);
            if ((Outposts.FreeSpot(u, sec, anchor, t.Radius, t.Radius + 30f, max) ?? Outposts.FreeSpot(u, sec, StationSpread.OuterAnchor(u, sec), t.Radius, 0f, max)) is not { } spot) continue;
            float fromTreasury = BanditSurge.Pay(u, a, cost, "seat");
            var id = u.NewStationId();
            string fname = u.Factions.TryGetValue(new FactionId(a.Id.Value), out var fac) ? fac.Name : u.ActorName(a.Id);
            var st = StationFactory.Create(u, id, t, $"{t.Name} – {fname}", sec.Id, spot, a.Id);
            st.BankruptcyProtected = true;
            st.Credits = 0f;
            u.AddStation(st);
            u.Events.Publish(new StationBuilt(id, sec.Id, t.Key));
            if (fromTreasury > 0f) u.Events.Publish(new TreasuryUpkeep(a.Id, "bandit_seat", fromTreasury, 0f));
            foreach (var s in u.ShipsById()) if (s.Owner == a.Id && ThreatMap.IsRaider(s) && !u.Stations.ContainsKey(s.HomeBase)) s.HomeBase = id;
            if (SectorControl.Update(u, sec)) u.TouchAccess();
            if (!immediate) u.Events.Publish(new BanditReseated(a.Id, id, sec.Id, cost, $"{u.ActorName(a.Id)} hat einen neuen Sitz in {sec.Name}."));
            return st;
        }
        return null;
    }

    /// <summary>Anzeigezeile einer sitzlosen Bande (null = hat einen Sitz oder Regel aus).</summary>
    public static string? Text(Universe u, Actor a)
    {
        if (!u.Rules.BanditSeatFalls || !Bandits.IsEstablished(u, a.Id) || Bandits.Seat(u, a.Id) is not null || a.BanditSeatLostTick == 0) return null;
        long rest = a.BanditSeatLostTick + u.Rules.BanditSeatRebuildTicks - u.Tick;
        return rest > 0 ? $"sitzlos (Sitz gefallen, {u.Sectors.GetValueOrDefault(new SectorId(a.BanditSeatLostSector))?.Name ?? "?"} gesperrt noch {Missions.MissionRules.Rest(rest)})"
            : "sitzlos (Neubau, sobald Raum frei und Kasse reicht)";
    }
}
