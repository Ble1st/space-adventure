using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle J: neue Wege nutzen — nach 11/11 (oder ohne NPC-Sektoren) Rumpffraktionen eingliedern (Regel AnnexWithForeignSeat; geht über
/// <see cref="WelleITick"/>, weil sie jetzt als eingliederbar gelten); ohne die Regel (alter Spielstand) wieder Krieg gegen ihre Sitze (Cleanup);
/// Banditensektoren friedlich über Einfluss gewinnen (Regel PlayerBuildBanditSectors); mit <c>--noflood</c> baut der Dominion-Pfad über Bauschiffe
/// (<see cref="Build"/>). Standardmäßig an (<see cref="WelleJBot"/>, <c>--nowellej</c> = alter Bot).
/// </summary>
public sealed partial class Empire
{
    public static bool WelleJBot = true;
    long _wjNext;
    public int RumpWars, RevengeSeen;

    /// <summary>Rumpffraktionen: KI-Staat/Gilde ohne eigenen Sektor, aber mit Stationen (Sitz, Behörden) in der Welt.</summary>
    List<FactionId> Rumps() =>
        U.NpcFactionIds().Where(f => Wars.CanWage(U, f) && !Bandits.IsEstablished(U, f) && !Annexation.OwnsSector(U, f)
            && U.Stations.Values.Any(st => st.Owner == (ActorId)f)).ToList();

    void WelleJTick()
    {
        if (!WelleJBot || U.PlayerFaction is null || U.Tick < _wjNext) return;
        _wjNext = U.Tick + 1000;
        bool allMine = PlayerSeats.OwnSectors(U).Count >= U.Sectors.Count || !U.Sectors.Values.Any(s => U.IsNpcFaction(s.Owner) && !Bandits.IsEstablished(U, s.Owner));
        if (!allMine) return;
        var rumps = Rumps();
        if (rumps.Count == 0) return;
        // eingliederbar (neue Regel): WelleITick macht es, sobald die Kasse reicht — hier nur Krieg, wenn Eingliedern nicht geht
        var stuck = rumps.Where(f => !Annexation.Defeated(U, f)).ToList();
        if (stuck.Count == 0) return;
        if (_ws == WarState.Done)
        {
            Cleanup = true; _ws = WarState.Idle; _nextWar = U.Tick; RumpWars++;
            Note($"Welle J: Rumpffraktionen {string.Join(", ", stuck.Select(f => f.Value))} nicht eingliederbar (Sitz) — Krieg gegen ihre Sitze");
        }
    }

    /// <summary>Banditensektor im Dominion-Pfad nicht als „Beziehung erst heben“ sperren (friedlicher Einfluss, Regel PlayerBuildBanditSectors).</summary>
    bool BanditPeaceful(FactionId owner) => WelleJBot && U.Rules.PlayerBuildBanditSectors && Bandits.IsEstablished(U, owner);
}
