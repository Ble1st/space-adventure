using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle G (G4): der Bot greift Stationen gemeinsam an — vor der ersten Belagerungsrunde bekommt der ganze Kriegsverband (alle Kampfschiffe des Verbands,
/// auch außerhalb des Zielsektors) einen gemeinsamen Angriffsbefehl mit Sammelpunkt (<see cref="SiegeMuster.Order"/>); das Flaggschiff wartet am Sammelpunkt,
/// bis die Gruppe gesammelt ist (oder die Frist abläuft), und greift dann mit an. <c>--nomuster</c> schaltet es aus (alter Weg: Schiffe einzeln, sobald sie im
/// Zielsektor sind).
/// </summary>
public sealed partial class Empire
{
    /// <summary>Gemeinsamer Angriff (Standard an).</summary>
    public static bool Muster = true;
    public int MusterOrders, MusterShips, MusterCapRefused; public long MusterWait;
    StationId _musterFor;

    /// <summary>Kampfschiffe des Kriegsverbands (wie <see cref="OrderMilWing"/>, ohne Sektorfilter).</summary>
    List<Ship> MusterWing()
    {
        var list = new List<Ship>();
        foreach (var s in PlayerFleet.Owned(U))
        {
            if (s.Id == U.PlayerShip || s.IsRental() || s.Squadron.Value == 0 || s.Command is AttackCommand || _garrison.ContainsKey(s.Id) || _resup.ContainsKey(s.Id)) continue;
            if (!s.Has(Capability.Combat) || !U.ShipModels.TryGetValue(s.ModelKey, out var m) || m.Jobs.Count > 0 || s.Role == ShipRole.Trader || s.Role == ShipRole.Miner) continue;
            if (s.Hull < s.MaxHull * RetreatHull) continue;
            list.Add(s);
        }
        return list;
    }

    /// <summary>Vor der ersten Runde gegen diese Station: Verband sammeln, Flaggschiff wartet am Sammelpunkt. true = es wurde gesammelt.</summary>
    bool MusterBeforeSiege(Station st)
    {
        if (!Muster || !U.Rules.SiegeMuster || _musterFor == st.Id) return false;
        _musterFor = st.Id;
        var wing = MusterWing();
        if (wing.Count < 2) return false;
        int n = SiegeMuster.Order(U, wing, new AttackCommand(default, st.Id, default, st.Sector), s => s.Squadron.Value != 0 || !U.Rules.FleetCapacityHonest, out var msg, out _, out int capRefused);
        var cmd = wing.Select(s => s.Command).OfType<AttackCommand>().FirstOrDefault(a => SiegeMuster.Gathering(a));
        if (cmd is null) { Note($"Sammeln: {msg}"); return false; }
        MusterOrders++; MusterShips += n; MusterCapRefused += capRefused;
        Note($"Sammeln vor {st.Name}: {msg}");
        long t0 = U.Tick;
        P.FlyTo(cmd.Muster + new Vec2(-10f, 6f));
        string why = "Frist";
        while (U.Tick < cmd.MusterUntil + 20)
        {
            if (wing.Any(s => U.Ships.TryGetValue(s.Id, out var x) && x.Command is AttackCommand a && a.MusterUntil < 0)) { why = "Gruppe gesammelt"; break; }
            P.Step();
            if (!U.Ships.ContainsKey(P.Me.Id)) { why = "Flaggschiff verloren"; break; }
            // Welle K: eine bloße Warnung (Flaggschiff steht bei der Kriegserklärung schon im Zielsektor) bricht das Sammeln nicht ab — es zieht sich an den
            // Sammelpunkt außerhalb der Geschützreichweite zurück und wartet weiter; nur ein laufendes Gefecht beendet das Warten
            if (U.Fights.Of(U.PlayerShip) is not null) { why = "Flaggschiff im Gefecht"; break; }
            if (P.Danger() && Vec2.Distance(P.Me.Position, cmd.Muster) > 25f && P.Me.Sector == cmd.Sector) P.FlyTo(cmd.Muster + new Vec2(-10f, 6f));
        }
        // Welle J (9): ehrliche Meldung — am Platz (SiegeMuster.Status), greifen schon an, noch unterwegs, Befehl verloren; dazu der Grund des Endes
        int attacking = wing.Count(s => U.Ships.TryGetValue(s.Id, out var x) && x.Command is AttackCommand a && a.MusterUntil < 0);
        int gathering = wing.Count(s => U.Ships.TryGetValue(s.Id, out var x) && x.Command is AttackCommand a && a.MusterUntil > 0);
        int lost = wing.Count - attacking - gathering;
        var (ready, total) = SiegeMuster.Status(U, cmd);
        MusterWait += U.Tick - t0;
        Note($"Sammeln endet nach {U.Tick - t0} Ticks ({why}): {attacking} greifen an, {gathering} sammeln noch ({ready}/{Math.Max(total, gathering)} am Platz), {lost} ohne Angriffsbefehl");
        return true;
    }
}
