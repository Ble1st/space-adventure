using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>Test 10 (--probe3 einfluss): Einflussanteile je Sektor, mit und ohne Welle-B-Deckel (gleiche Typen), und wer wie viele Stationen hält.</summary>
public static class ProbeInfluence
{
    public static void Run(Universe u, Action<string> P)
    {
        foreach (var s in u.Sectors.Values.OrderBy(x => x.Id.Value))
        {
            string Line(string tag)
            {
                var inf = SectorControl.Compute(u, s);
                return $"{tag} " + string.Join(" ", inf.Shares.OrderByDescending(k => k.Value).Select(k => $"{(u.IsPlayerFaction(k.Key) ? "Spieler" : "F" + k.Key.Value)}={k.Value:0.00}")) + $" frei={inf.Unaffiliated:0.00} gesamt={inf.Total:0.0}";
            }
            var capped = Line("mit Deckel");
            int old = u.Rules.InfluenceFullStations; u.Rules.InfluenceFullStations = 0;
            var raw = Line("ohne Deckel");
            u.Rules.InfluenceFullStations = old;
            var own = s.Stations.Select(id => u.Stations[id]).Where(st => st.Owner == u.PlayerActor).ToList();
            var byOwner = s.Stations.Select(id => u.Stations[id]).GroupBy(st => u.FactionOf(st)?.Value.ToString() ?? "-").Select(g => $"{g.Key}:{g.Count()}");
            P($"{s.Name,-18} Besitzer {(u.IsPlayerFaction(s.Owner) ? "Spieler" : "F" + s.Owner.Value)} Stufe {s.Control} | Stationen {string.Join(" ", byOwner)} | eigene Typen {string.Join(",", own.GroupBy(x => x.TypeKey).Select(g => g.Key + "x" + g.Count()))}");
            P("    " + capped); P("    " + raw);
            float W(Station st) => u.StationTypes.TryGetValue(st.TypeKey, out var t) ? MathF.Max(0f, t.Influence) : 1f;
            var ownReal = own.Where(x => !x.IsBuildSite).ToList();
            float rawW = ownReal.Sum(W), dormW = ownReal.Where(x => PlayerUpkeep.Unpaid(u, x)).Sum(W);
            var cnt = new Dictionary<string, int>(); float capLoss = 0f;
            foreach (var st in ownReal.Where(x => !PlayerUpkeep.Unpaid(u, x)).OrderBy(x => x.Id.Value)) { int n = cnt.GetValueOrDefault(st.TypeKey); cnt[st.TypeKey] = n + 1; if (n >= u.Rules.InfluenceFullStations) capLoss += W(st) * (1f - u.Rules.InfluenceExtraFactor); }
            P($"    Spieler: {ownReal.Count} Stationen, Rohgewicht {rawW:0.0}, davon ruhend/unbezahlt {dormW:0.0}, durch Typ-Deckel verloren {capLoss:0.0}");
        }
    }
}
