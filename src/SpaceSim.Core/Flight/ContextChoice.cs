using SpaceSim.Core.Model;

namespace SpaceSim.Core.Flight;

/// <summary>Was die Kontexttaste tut: andocken, springen, im Träger landen oder nichts.</summary>
public enum ContextKind { None, Dock, Jump, Carrier, Handover }

/// <summary>
/// Runde 20 (Handy-Test: mit einem gewählten Tor blieb „Andocken: &lt;Station&gt;“ stehen): Wahl der Kontexttaste aus dem, was in Reichweite ist, mit Vorrang für das
/// gewählte Ziel — ein gewähltes Tor in Reichweite gewinnt gegen eine nahe Station, eine gewählte Station gegen ein nahes Tor; ohne passende Wahl wie bisher
/// (Station vor Tor). Rein.
/// </summary>
public static class ContextChoice
{
    public static (ContextKind Kind, int Id) Pick(StationId? nearStation, GateId? nearGate, StationId? selectedStation, GateId? selectedGate, ShipId? nearCarrier = null, StationId? nearSite = null)
    {
        if (selectedGate is { } sg && nearGate is { } ng && sg == ng) return (ContextKind.Jump, ng.Value);
        if (selectedStation is { } ss && nearStation is { } ns && ss == ns) return (ContextKind.Dock, ns.Value);
        if (selectedGate is not null && nearGate is { } ng2) return (ContextKind.Jump, ng2.Value);   // Tor gewählt: das nahe Tor statt einer Station
        if (selectedStation is { } sh && nearSite is { } nh && sh == nh) return (ContextKind.Handover, nh.Value);   // Baustelle gewählt: Material übergeben
        if (nearStation is { } s) return (ContextKind.Dock, s.Value);
        if (nearSite is { } site) return (ContextKind.Handover, site.Value);   // Baustelle ohne Liegeplatz: Material im Raum übergeben
        if (nearCarrier is { } c) return (ContextKind.Carrier, c.Value);   // Träger: eigenes Schiff landet im Hangar (nach Station, vor Tor)
        if (nearGate is { } g) return (ContextKind.Jump, g.Value);
        return (ContextKind.None, 0);
    }
}
