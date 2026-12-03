using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

/// <summary>Test 21: warum (k)ein Revanchekrieg? Alle 2000 Ticks je KI-Fraktion mit Groll: Grund aus RevengeWar.Issue, Stärken, Kriegskasse.</summary>
public sealed class RevengeProbe
{
    readonly Universe _u; readonly StreamWriter _w; long _next;
    public RevengeProbe(Universe u, string path)
    {
        _u = u; _w = new StreamWriter(path) { AutoFlush = true };
        _w.WriteLine("tick;fraktion;groll;grund;staerke_ki;staerke_spieler;ausgebbar;spieler_krieg");
    }
    public void OnTick()
    {
        if (_u.Tick < _next || _u.PlayerFaction is not { } me) return; _next = _u.Tick + 2000;
        bool war = _u.Wars.Any(w => w.Involves(me));
        foreach (var f in _u.NpcFactionIds())
        {
            float g = RevengeWar.GrievanceOf(_u, f);
            if (g <= 0f) continue;
            string why = RevengeWar.Issue(_u, f) ?? "ERKLÄRBAR";
            _w.WriteLine($"{_u.Tick};{f.Value};{g:0.0};{why};{Wars.Strength(_u, f):0};{Wars.Strength(_u, me):0};{FactionViability.Spendable(_u, _u.Actors[f]):0};{war}");
        }
    }
}
