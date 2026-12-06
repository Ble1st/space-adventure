using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle R (R6): Wirtschaftsmodus baut nicht in Sektoren der Gegner. Befund Test 64: der Bot baute während der Koalitionskriege weiter Wirtschaftsstationen
/// in Sektoren der Koalitionsmitglieder — 32 kapitulierten im Krieg. Solange eine Koalition besteht oder ein Krieg läuft, gilt ein Sektor eines Koalitions-
/// mitglieds oder Kriegsgegners nicht als Bauziel (ein laufendes Ziel wird aufgegeben). Außerdem zählt der Bot Verträge getrennt von Eingliederungen.
/// <c>--noweller</c> = alter Bot.
/// </summary>
public sealed partial class Empire
{
    public static bool WelleR = true;
    public int Treaties;
    public float TreatySpent;
    readonly HashSet<int> _rEnemyNoted = new();

    /// <summary>Darf der Wirtschaftsmodus in einem Sektor dieser Fraktion bauen? Nein, solange sie in der Koalition gegen dich steht oder mit dir im Krieg ist.</summary>
    bool EnemyBuildBlocked(FactionId owner, string sectorName)
    {
        if (!WelleR || owner.Value == 0 || !U.IsNpcFaction(owner) || U.PlayerFaction is not { } me) return false;
        bool member = CoalitionRules.IsMember(U, owner), war = Wars.Hostile(U, owner, me);
        if (!member && !war) { _rEnemyNoted.Remove(owner.Value); return false; }
        if (_rEnemyNoted.Add(owner.Value)) DNote($"Welle R: kein Bau in {sectorName} — Besitzer {U.ActorName((ActorId)owner)} {(war ? "im Krieg mit dir" : "in der Koalition gegen dich")}");
        return true;
    }
}
