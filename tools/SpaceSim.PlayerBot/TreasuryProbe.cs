using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Welle R (R5): woher wächst die Kasse eines Akteurs? Ereignisse mit Geldfluss (Steuer, Einnahmen, Ausgaben) und der Rest, den kein Ereignis erklärt.
/// Aufruf: --load spielstand.json --treasuryprobe AKTEUR TICKS.
/// </summary>
static class TreasuryProbe
{
    public static void Run(Universe u, int actor, int ticks, TextWriter o)
    {
        var id = new ActorId(actor);
        var a = u.Actors[id];
        var inc = new SortedDictionary<string, float>();
        u.Events.Raised += e =>
        {
            switch (e)
            {
                case TaxCollected t when t.Treasury == id: inc["Steuer"] = inc.GetValueOrDefault("Steuer") + t.Amount; break;
                case TreasuryIncome ti when ti.Actor == id: inc["+" + ti.Purpose] = inc.GetValueOrDefault("+" + ti.Purpose) + ti.Amount; break;
                case TreasuryUpkeep tu when tu.Actor == id: inc["-" + tu.Purpose] = inc.GetValueOrDefault("-" + tu.Purpose) - tu.Amount; break;
            }
        };
        int members = u.Actors.Values.Count(x => x.Membership is { } m && m.Value == actor && x.Id != id);
        int memberShips = u.Ships.Values.Count(s => s.IsEconomyAi && u.FactionOf(s) is { } f && f.Value == actor && s.Owner != id);
        float c0 = a.Treasury.Credits;
        o.WriteLine($"Akteur {actor} {a.Name}: Kasse {c0:0}, Stationen {u.Stations.Values.Count(s => s.Owner == id)}, Schiffe {u.Ships.Values.Count(s => s.Owner == id)}, Mitglieds-Akteure {members}, Mitgliedsschiffe {memberShips}, Sitz {(Bandits.Seat(u, id) is { } st ? st.Name : "keiner")}");
        new SimulationRunner().Run(u, ticks);
        float c1 = a.Treasury.Credits, sum = inc.Values.Sum();
        o.WriteLine($"nach {ticks} Ticks: Kasse {c1:0} ({c1 - c0:+0;-0}), erklärt {sum:+0;-0}, Rest {c1 - c0 - sum:+0;-0}");
        foreach (var (k, v) in inc.OrderByDescending(kv => MathF.Abs(kv.Value))) o.WriteLine($"  {k}: {v:+0;-0}");
    }
}
