using SpaceSim.Core.Model;

namespace SpaceSim.Core.Diagnostics;

/// <summary>Flottenbefehle (Punkt 1/1b) im <see cref="UniverseHash"/>: nur Spielerschiffe tragen sie, die NPC-Welt mischt nichts davon.</summary>
public static class FleetOpsHash
{
    public static void Mix(ShipCommand c, Action<ulong> mix, Action<float> mixF)
    {
        switch (c)
        {
            case AttackCommand a: mix(0xF101u); mix((ulong)a.Ship.Value); mix((ulong)a.Station.Value); mix((ulong)a.Gate.Value); mix((ulong)a.Sector.Value); if (a.War || a.Reported) { mix(0xF1A0u); mix(a.War ? 1ul : 0ul); mix(a.Reported ? 1ul : 0ul); }
                if (a.Group.Value != 0) { mix(0xF1A1u); mix((ulong)a.Group.Value); mix((ulong)a.MusterUntil); mixF(a.Muster.X); mixF(a.Muster.Y); }   // Welle G: Sammeln
                break;
            case SalvageCommand s: mix(0xF102u); mix((ulong)s.Sector.Value); break;
            case BlockadeCommand b: mix(0xF103u); mix((ulong)b.Gate.Value); mix((ulong)b.Faction.Value); break;
            case DeliverCommand d: mix(0xF104u); mix((ulong)d.From.Value); mix((ulong)d.To.Value); mix((ulong)d.Good.Value); mixF(d.Amount); mixF(d.MaxBuyFactor); if (d.AllowLoss) mix(0xA110u); break;
            case RallyCommand r: mix(0xF105u); mix((ulong)r.At.Value); mix((ulong)r.Leader.Value); if (r.Until != 0) mix((ulong)(uint)r.Until); break;
            case ConvoyCommand v:
                mix(0xF106u); mix((ulong)v.Limits.Center.Value); mix((ulong)(uint)v.Limits.RadiusJumps); mixF(v.Limits.MaxBuyFactor); mixF(v.Limits.Reserve);
                if (v.Limits.AllowLoss) mix(0xA110u);
                break;
            case ExploreSectorCommand e: mix(0xF116u); mix((ulong)e.Sector.Value); break;   // Ausbau Punkt 16
            case ExploreUniverseCommand: mix(0xF117u); break;
            case RescueCommand r:   // Tankerrettung
                mix(0xF11Au); mix((ulong)r.Target.Value); mix((ulong)(uint)r.Phase); mix((ulong)(uint)r.Since); if (r.Price > 0f) { mix(0xF11Cu); mixF(r.Price); }
                if (r.Previous is { } pv) { mix(0xF11Bu); foreach (var ch in pv.Kind) mix(ch); }
                break;
            case TowCommand w: mix(0xF11Du); mix((ulong)w.Target.Value); mix((ulong)w.Station.Value); mix((ulong)w.Sector.Value); mixF(w.Point.X); mixF(w.Point.Y); break;   // Abschleppen
            case SupplyCommand v: mix(0xF119u); mix((ulong)v.Sector.Value); break;   // Welle D
            case TaxiCommand t:   // Ausbau Punkt 14
                mix(0xF118u); mix((ulong)t.Limits.Center.Value); mix((ulong)(uint)t.Limits.RadiusJumps); mixF(t.Limits.MaxBuyFactor); mixF(t.Limits.Reserve);
                mix((ulong)t.Dest.Value); mix((ulong)t.From.Value); mix((ulong)(uint)t.Pax);
                break;
        }
    }
}
