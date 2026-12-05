namespace SpaceSim.PlayerBot;

public sealed partial class Empire
{
    int _soDiag;
    void SinkAdd(string line)
    {
        SinkLog.Add(line);
        if (SinkOutDir is not null) File.AppendAllText(Path.Combine(SinkOutDir, "senken-live.txt"), line + "\n");
    }

    /// <summary>Alle 100 000 Ticks: warum geht Prestige nicht (Gründe der unmöglichen Angebote)?</summary>
    void SinkDiag()
    {
        if (SinkOutDir is null || U.Tick < (long)_soDiag * 100_000) return;
        _soDiag = (int)(U.Tick / 100_000) + 1;
        var offers = C.Offers(U).Where(o => o.Key.StartsWith("prestige:")).ToList();
        var lines = offers.Select(o => $"{o.Key} {(o.Possible ? "MÖGLICH" : "nein")} {o.Cost:0} {o.Reason}");
        var au = new List<string>();
        foreach (var sec in U.Sectors.Values.OrderBy(x => x.Id.Value))
            foreach (var id in sec.Stations)
                if (U.Stations.TryGetValue(id, out var st) && SpaceSim.Core.Simulation.StationProtection.KindOf(U, st) is SpaceSim.Core.Model.GovernmentKind.Headquarters or SpaceSim.Core.Model.GovernmentKind.SectorHq)
                    au.Add($"{sec.Name}: {st.Name} Besitzer {st.Owner.Value} Unpaid={st.Unpaid} Dormant={st.Dormant} Fraktion={U.FactionOf(st)?.Value}");
        File.AppendAllText(Path.Combine(SinkOutDir, "senken-live.txt"), $"[{U.Tick}] Behörden:\n  " + string.Join("\n  ", au) + "\n");
        File.AppendAllText(Path.Combine(SinkOutDir, "senken-live.txt"), $"[{U.Tick}] Prestige-Angebote ({offers.Count}):\n  " + string.Join("\n  ", lines) + "\n");
    }
}
