using SpaceSim.Core.Flight;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Modules;

/// <summary>Abschleppen per Traktorstrahl: Gültigkeitsprüfung der Schlepps und Denkpause gezogener KI-Schiffe (ohne Schlepp sofortige Rückkehr).</summary>
public sealed class TowModule : ISimModule
{
    public string Name => "Towing";
    public void Register(SimulationBuilder b) => b.Add(new TowSystem());
}
