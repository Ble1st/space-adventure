using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Sprungantrieb und Tarnfeld (SCHIFFSSLOTS.md 4 und 6): je Tick das Aufladen fortschreiben (<see cref="JumpDrive.Step"/>) und die Tarnung prüfen
/// (<see cref="Cloak.Check"/>). Nur Schiffe mit gesetztem Zustand kosten Rechenzeit — Spielerschiffe, Schmuggler und KI-Schiffe, die per <see cref="AiJump"/> springen; ohne sie bleibt
/// die NPC-Welt unberührt. Skaliert mit <c>dt</c>.
/// </summary>
public sealed class JumpCloakSystem : ISimSystem
{
    readonly List<Ship> _work = new();

    public void Step(Universe u, int dt)
    {
        _work.Clear();
        foreach (var s in u.Ships.Values)
            if (s.Cloaked || s.JumpTarget.Value != 0 || s.AutoCloak) _work.Add(s);
        if (_work.Count == 0) return;
        _work.Sort((a, b) => a.Id.Value.CompareTo(b.Id.Value));
        foreach (var s in _work)
        {
            Cloak.Check(u, s);
            CloakAuto.Step(u, s);   // Option „Immer tarnen“ (nur eigene Schiffe, nicht das selbst geflogene)
            if (s.JumpTarget.Value != 0 && s.Id != u.PlayerShip && s.IsPlayer) JumpDrive.Abort(u, s, "ship", "Schiffswechsel");
            JumpDrive.Step(u, s, dt);
        }
    }
}
