namespace SpaceSim.Core.Model;

/// <summary>
/// Schwerer Laser und L-Module (Laser L, Reaktor L, Schild L, Panzerung L): Schalter als eigener Teil der Regeln. Code-Vorgabe AUS = alte Welt
/// (die Module fehlen, Leviathan und Albatros tragen ihre alten Fits, <see cref="Content.HeavyModuleContent"/>); die Standardwelt schaltet ihn an.
/// </summary>
public sealed partial class EconomyRules
{
    /// <summary>Hauptschalter: die L-Module existieren und Leviathan/Albatros sind damit ausgerüstet.</summary>
    public bool HeavyModules;
}
