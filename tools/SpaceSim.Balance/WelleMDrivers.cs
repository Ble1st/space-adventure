using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>Welle M: Testtreiber des Bilanz-Werkzeugs (Eroberung einer Fraktion, Spielerreich als Auslöser der Koalition).</summary>
static class WelleMDrivers
{
    /// <summary>Alle Stationen von <paramref name="b"/> in Sektoren, die <paramref name="b"/> gehören, gehen an <paramref name="a"/> (wie Kapitulationen); Sektoren neu berechnet.</summary>
    public static string Conquer(Universe u, FactionId a, FactionId b)
    {
        if (!u.Actors.ContainsKey(a) || !u.Actors.ContainsKey(b)) return "Eroberung: unbekannte Fraktion";
        var secs = u.Sectors.Values.Where(s => s.Owner == b).Select(s => s.Id).ToHashSet();
        int n = 0;
        foreach (var st in u.StationsById().Where(st => st.Owner == (ActorId)b && secs.Contains(st.Sector)).ToList())
        {
            if (st.IsBuildSite) continue;
            StationOwnership.Transfer(u, st, a, "test_conquer");
            n++;
        }
        foreach (var id in secs.OrderBy(x => x.Value)) SectorControl.Update(u, u.Sectors[id]);
        u.TouchAccess();
        return $"Eroberung {a.Value}→{b.Value} bei Tick {u.Tick}: {n} Stationen, {b.Value} hält noch {u.Sectors.Values.Count(s => s.Owner == b)} Sektoren, besiegt {Annexation.Defeated(u, b)}";
    }

    /// <summary>Die Spielerfraktion bekommt <paramref name="n"/> Sektoren (zuerst herrenlose, dann KI-Sektoren; keine Banditen) über Sektor-Behörden.</summary>
    public static string PlayerSectors(Universe u, int n)
    {
        if (u.PlayerFaction is not { } me) return "Spielersektoren: keine Spielerfraktion";
        u.PlayerWallet.Credits = Math.Max(u.PlayerWallet.Credits, 5_000_000f);
        var t = u.StationTypes.Values.First(x => x.Government == GovernmentKind.SectorHq);
        int got = 0;
        foreach (var sec in u.Sectors.Values.OrderBy(s => s.Owner.Value == 0 ? 0 : 1).ThenBy(s => s.Id.Value).ToList())
        {
            if (got >= n) break;
            if (sec.Owner == me || (sec.Owner.Value != 0 && Bandits.IsEstablished(u, sec.Owner))) continue;
            for (int i = 0; i < 8 && sec.Owner != me; i++)
            {
                var spot = Outposts.FreeSpot(u, sec, new Vec2(0f, 0f), t.Radius, t.Radius + 25f, 300f * MathF.Max(1f, sec.Scale));
                if (spot is null) break;
                var st = StationFactory.Create(u, u.NewStationId(), t, StationFactory.BuiltName(u, t, sec.Id), sec.Id, spot.Value, u.PlayerActor);
                u.AddStation(st);
                u.Events.Publish(new StationBuilt(st.Id, sec.Id, t.Key));
                SectorControl.Update(u, sec);
            }
            if (sec.Owner == me) got++;
        }
        u.TouchAccess();
        var (p, tot, share) = CoalitionRules.Share(u);
        return $"Spielersektoren bei Tick {u.Tick}: {got} gewonnen, Anteil {share:P0} ({p} von {tot})";
    }
}
