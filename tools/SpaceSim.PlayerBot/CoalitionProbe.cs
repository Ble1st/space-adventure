using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>
/// Welle M: Messausgabe koalition.csv (alle 2000 Ticks: Sektoranteil des Spielers, Koalitionsmitglieder, Kriege des Spielers, Koalitionskriege, Stärken,
/// Kriegs-/Großkampfschiffe der KI je Fraktion mit Obergrenze) und Zähler der Welle-M-Ereignisse (KI-Eingliederungen, Konkurrenz, Koalitionen, Beitritte).
/// </summary>
public sealed class CoalitionProbe
{
    readonly Universe _u; readonly StreamWriter _w; long _next;
    public int AiAnnexed, RivalNoted, Formed, Dissolved, JointWars, Joins;
    public readonly List<string> Log = new();

    public CoalitionProbe(Universe u, string path)
    {
        _u = u; _w = new StreamWriter(path) { AutoFlush = true };
        _w.WriteLine("tick;anteil;sektoren_spieler;sektoren_gezaehlt;koalition;spielerkriege;koalitionskriege;staerke_spieler;staerke_koalition;kriegsschiffe_je_fraktion(ist/soll_extra);grosskampf_je_fraktion(ist/max)");
        u.Events.Raised += On;
    }

    void On(SimEvent e)
    {
        switch (e)
        {
            case FactionAnnexedByAi a: AiAnnexed++; Log.Add($"[{_u.Tick}] {a.Message}"); break;
            case AnnexRivalNoted r: RivalNoted++; Log.Add($"[{_u.Tick}] {r.Message}"); break;
            case CoalitionFormed f: Formed++; Log.Add($"[{_u.Tick}] {f.Message}"); break;
            case CoalitionDissolved d: Dissolved++; Log.Add($"[{_u.Tick}] {d.Message}"); break;
            case CoalitionWarDeclared w: JointWars++; Log.Add($"[{_u.Tick}] {w.Message}"); break;
            case CoalitionJoinedWar j: Joins++; Log.Add($"[{_u.Tick}] {j.Message}"); break;
        }
    }

    public void OnTick()
    {
        if (_u.Tick < _next || _u.PlayerFaction is not { } me) return;
        _next = _u.Tick + 2000;
        var (p, t, share) = CoalitionRules.Share(_u);
        var c = CoalitionRules.Current(_u);
        int pw = _u.Wars.Count(w => w.Involves(me));
        int cw = _u.Wars.Count(w => w.Involves(me) && CoalitionRules.IsCoalitionWar(_u, w, w.Other(me)));
        string ships = string.Join(" ", _u.NpcFactionIds().Select(f => $"{f.Value}:{Wars.WarshipsOf(_u, f).Count}/+{AiFleetScale.ExtraWarships(_u, f)}"));
        string caps = string.Join(" ", _u.NpcFactionIds().Select(f => $"{f.Value}:{CapitalOrders.CountOf(_u, f)}/{AiFleetScale.MaxCapital(_u, f)}"));
        _w.WriteLine($"{_u.Tick};{share:0.000};{p};{t};{(c is null ? "-" : string.Join("+", c.Members))};{pw};{cw};{Wars.Strength(_u, me):0};{(c is null ? 0 : CoalitionRules.Strength(_u, c)):0};{ships};{caps}");
    }

    public string Summary() =>
        $"Welle M: KI-Eingliederungen {AiAnnexed} (Konkurrenz gemeldet {RivalNoted}), Koalitionen {Formed} (aufgelöst {Dissolved}), gemeinsame Kriegserklärungen {JointWars}, Beitritte {Joins}";
}
