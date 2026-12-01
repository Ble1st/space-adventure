using SpaceSim.Core.Combat;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle H (4): Bot-Fehler aus drei Spieltests. (a) Krieg erst erklären, wenn der Verband im Zielsektor steht, nie zwei Kriege gleichzeitig; (b) Anführer =
/// stärkstes gesundes Kampfschiff; (c) nicht zu früh Frieden, solange die Belagerung vorankommt; (d) nach Totalverlust neu beginnen; (e) nur Ziele mit
/// Einfluss; (f) nicht über die Befehlskapazität kaufen.
/// </summary>
public sealed partial class Empire
{
    /// <summary>Kampfkraft bei voller Hülle (Modellwert, nicht der Schaden).</summary>
    public static float Power(Ship s) => CombatModels.Strength(s.Stats);

    /// <summary>(b) Anführer: stärkstes Kampfschiff mit mindestens halber Hülle; sonst das stärkste überhaupt.</summary>
    public static Ship? PickLeader(IEnumerable<Ship> ships)
    {
        var list = ships.Where(s => !s.IsRental()).ToList();
        return list.Where(s => s.Hull >= s.MaxHull * 0.5f).OrderByDescending(Power).ThenBy(s => s.Id.Value).FirstOrDefault()
            ?? list.OrderByDescending(Power).ThenBy(s => s.Id.Value).FirstOrDefault();
    }

    /// <summary>(a) Läuft schon ein Krieg des Spielers (gegen eine andere Fraktion als <paramref name="except"/>)?</summary>
    bool OtherWar(FactionId except) =>
        U.PlayerFaction is { } me && U.Wars.Any(w => w.Involves(me) && U.IsNpcFaction(w.Other(me)) && w.Other(me) != except);

    /// <summary>(a) Steht der Verband im Zielsektor (mindestens drei Viertel der Mitglieder, mindestens zwei)?</summary>
    bool SquadronReady(SectorId target, out int there, out int total)
    {
        there = 0; total = 0;
        if (Squadrons.Get(U, P.Me) is not { } sq) return false;
        foreach (var id in sq.Members)
        {
            if (id == P.Me.Id || !U.Ships.TryGetValue(id, out var m)) continue;
            // Nachzügler, die nicht kommen können (Tank leer, kein Weg), zählen nicht — sonst wartet der Verband ewig (Händler Seed 31: zwei Schiffe mit
            // leerem Tank an der Werft Hephaistos, 25 Feldzüge ohne Kriegserklärung abgebrochen)
            if (m.Sector != target && ((m.Stats.FuelCapacity > 0f && m.TotalFuel < 1f) || U.FindRoute(m.Sector, target, GateAccess.ProfileOf(U, m)) is null)) continue;
            total++;
            if (m.Sector == target) there++;
        }
        int need = Math.Max(2, (int)Math.Ceiling(total * 0.75));
        return total == 0 ? false : there >= Math.Min(need, total);
    }

    /// <summary>(c) Hülle des Ziels am Ende der letzten Belagerungsrunden — kommt die Belagerung voran?</summary>
    readonly List<float> _siegeHull = new();
    bool SiegeProgress()
    {
        int n = _siegeHull.Count;
        if (n < 4) return true;
        return _siegeHull[n - 1] < _siegeHull[n - 4] * 0.95f;
    }

    /// <summary>(d) Totalverlust: kein eigener Sektor mehr, aber Geld — neu beginnen (Ziel neu wählen, Verband neu kaufen).</summary>
    bool Restarting => Rich && PlayerSeats.OwnSectors(U).Count == 0 && PlayerHq.Current(U) is null && Wallet >= 150000f;

    /// <summary>(e) Lohnt das Ziel (hat es Einflusswirkung)?</summary>
    bool HasInfluence(Station s) => U.StationTypes.TryGetValue(s.TypeKey, out var t) && t.Influence > 0f && t.Government != GovernmentKind.Outpost;

    /// <summary>(f) Ist die Befehlskapazität für Einzelbefehle erschöpft?</summary>
    public static bool AtCapacity(Universe u) => Commands.Commanded(u, u.PlayerActor) >= Commands.Capacity(u, u.PlayerActor).Ships;

    /// <summary>(f) Platz für ein Kampfschiff: ein Einzelbefehl ist frei oder ein Streifenverband nimmt es auf (Verband zählt als ein Befehl).</summary>
    public static bool RoomForCombat(Universe u) => !AtCapacity(u) || PatrolSquadronRoom(u);

    static bool PatrolSquadronRoom(Universe u) =>
        u.Squadrons.Values.Any(s => s.Owner == u.PlayerActor && s.Name.StartsWith(PatrolSquadronName) && s.Members.Count < u.Rules.SquadronMaxMembers)
        || u.Squadrons.Values.Count(s => s.Owner == u.PlayerActor) < Commands.Capacity(u, u.PlayerActor).Squadrons;

    public const string PatrolSquadronName = "Streifenverband";

    /// <summary>
    /// (f) Ein Kampfschiff ohne freien Einzelbefehl in einen Streifenverband (bestehend mit Platz, sonst neu mit Streife über die eigenen Sektoren): der
    /// Spielerweg, mehr Schiffe als Einzelbefehle zu führen (vorher half sich der Bot mit „ignoreCapacity“ beim Flügelangriff).
    /// </summary>
    public static bool JoinPatrolSquadron(Universe u, Ship s, List<SectorId> sectors)
    {
        var sq = u.Squadrons.Values.Where(x => x.Owner == u.PlayerActor && x.Name.StartsWith(PatrolSquadronName) && x.Members.Count < u.Rules.SquadronMaxMembers)
            .OrderBy(x => x.Id.Value).FirstOrDefault();
        if (sq is not null) return Squadrons.Join(u, sq, s, out _);
        if (u.Squadrons.Values.Count(x => x.Owner == u.PlayerActor) >= Commands.Capacity(u, u.PlayerActor).Squadrons || sectors.Count == 0) return false;
        var created = Squadrons.Create(u, s, PatrolSquadronName, out _);
        if (created is null) return false;
        Squadrons.SetRules(u, created, Engagement.Defend);
        return Squadrons.Command(u, created, new PatrolCommand(sectors), out _);
    }
}
