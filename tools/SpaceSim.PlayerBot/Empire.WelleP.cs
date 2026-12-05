using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.PlayerBot;

/// <summary>
/// Welle P (Botfixes): (B5b) Belagerungsrückzug nur, wenn alle Waffen trocken sind — der alte Vergleich „NoAmmo &gt; Fired“ zählte jeden Takt jedes leeren
/// Raketenwerfers (Leviathan: 2 Werfer à 6 Raketen) gegen die echten Schüsse der Laser und brach jede Runde ab; (B5c) nach einem Schiffsverlust wird kein
/// Notfall-Leihschiff zum Flaggschiff, solange ein eigenes Schiff existiert — vorher flog der Bot das Leihschiff „Kiebitz“ wieder ins Gefecht (Test 51: vier
/// Verluste in 200 Ticks an derselben Station). <c>--nowellep</c> = alter Bot.
/// </summary>
public sealed partial class Empire
{
    public static bool WelleP = true;
    public int DryRetreats;

    /// <summary>Bestes eigenes Schiff als Ersatz-Flaggschiff (kein Leihschiff): im Feldzug das stärkste Kampfschiff, sonst das stärkste überhaupt.</summary>
    public Ship? OwnReplacementFlag()
    {
        var own = SpaceSim.Core.Simulation.PlayerFleet.Owned(U).Where(s => !s.IsRental() && s.CarrierHome.Value == 0 && s.ModelKey != "foreman").ToList();
        if (own.Count == 0) return null;
        var combat = own.Where(s => s.Has(Capability.Combat) && U.ShipModels.TryGetValue(s.ModelKey, out var m) && m.Jobs.Count == 0).ToList();
        if (CampaignActive && combat.Count > 0) return PickLeader(combat);
        return PickLeader(combat.Count > 0 ? combat : own);
    }
}
