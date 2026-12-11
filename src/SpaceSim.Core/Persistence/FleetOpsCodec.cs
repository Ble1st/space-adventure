using SpaceSim.Core.Model;

namespace SpaceSim.Core.Persistence;

/// <summary>Flottenbefehle (Punkt 1/1b) im erweiterten <see cref="OrderSave"/> — additiv, Save bleibt v17. null = kein Flottenbefehl.</summary>
public static class FleetOpsCodec
{
    public static OrderSave? ToSave(ShipCommand c) => c switch
    {
        AttackCommand a => Attack(a),
        SalvageCommand s => new OrderSave { Kind = CommandKinds.Salvage, A = s.Sector.Value },
        BlockadeCommand b => new OrderSave { Kind = CommandKinds.Blockade, A = b.Gate.Value, B = b.Faction.Value },
        DeliverCommand d => new OrderSave { Kind = CommandKinds.Deliver, A = d.From.Value, B = d.To.Value, C = d.Good.Value, Values = d.AllowLoss ? new List<float> { d.Amount, d.MaxBuyFactor, 1f } : new List<float> { d.Amount, d.MaxBuyFactor } },   // 1c: dritter Wert nur bei erlaubtem Verlust
        RallyCommand r => new OrderSave { Kind = CommandKinds.Rally, A = r.At.Value, B = r.Leader.Value, C = r.Until },   // 1c: Frist (0 = keine)
        ConvoyCommand v => UniverseSerializer.LimitsSave(CommandKinds.Convoy, v.Limits),
        ExploreSectorCommand e => new OrderSave { Kind = CommandKinds.ExploreSector, A = e.Sector.Value },   // Ausbau Punkt 16
        ExploreUniverseCommand => new OrderSave { Kind = CommandKinds.ExploreUniverse },
        TaxiCommand t => Taxi(t),   // Ausbau Punkt 14
        SupplyCommand v => new OrderSave { Kind = CommandKinds.Supply, A = v.Sector.Value },   // Welle D
        RescueCommand r => new OrderSave { Kind = CommandKinds.Rescue, A = r.Target.Value, B = r.Phase, C = r.Since, Values = r.Price > 0f ? new List<float> { r.Price } : null, Inner = r.Previous is null ? null : UniverseSerializer.ToSave(r.Previous) },   // Tankerrettung
        TowCommand w => new OrderSave { Kind = CommandKinds.Tow, A = w.Target.Value, B = w.Station.Value, C = w.Sector.Value, Values = new List<float> { w.Point.X, w.Point.Y } },   // Abschleppen
        _ => null,
    };

    public static ShipCommand? FromSave(OrderSave o) => o.Kind switch
    {
        CommandKinds.Attack => new AttackCommand(new ShipId(o.A), new StationId(o.B), new GateId(o.C), new SectorId(o.Ids?.ElementAtOrDefault(0) ?? 0),
            (o.Values?.ElementAtOrDefault(0) ?? 0f) > 0.5f, (o.Values?.ElementAtOrDefault(1) ?? 0f) > 0.5f,
            new ShipId(o.Ids?.ElementAtOrDefault(1) ?? 0), o.Ids?.ElementAtOrDefault(2) ?? 0,   // Welle G: Sammelgruppe und Frist (Ids, damit der Tick ganzzahlig bleibt)
            new Vec2(o.Values?.ElementAtOrDefault(2) ?? 0f, o.Values?.ElementAtOrDefault(3) ?? 0f)),
        CommandKinds.Salvage => new SalvageCommand(new SectorId(o.A)),
        CommandKinds.Blockade => new BlockadeCommand(new GateId(o.A), new FactionId(o.B)),
        CommandKinds.Deliver => new DeliverCommand(new StationId(o.A), new StationId(o.B), new GoodId(o.C), o.Values?.ElementAtOrDefault(0) ?? 0f, o.Values?.ElementAtOrDefault(1) ?? 0f, (o.Values?.ElementAtOrDefault(2) ?? 0f) > 0.5f),
        CommandKinds.Rally => new RallyCommand(new StationId(o.A), new ShipId(o.B), o.C),
        CommandKinds.Convoy => new ConvoyCommand(UniverseSerializer.LimitsFrom(o)),
        CommandKinds.ExploreSector => new ExploreSectorCommand(new SectorId(o.A)),
        CommandKinds.ExploreUniverse => new ExploreUniverseCommand(),
        CommandKinds.Taxi => new TaxiCommand(UniverseSerializer.LimitsFrom(o), new StationId(o.Ids?.ElementAtOrDefault(0) ?? 0), new StationId(o.Ids?.ElementAtOrDefault(1) ?? 0), o.Ids?.ElementAtOrDefault(2) ?? 0),
        CommandKinds.Supply => new SupplyCommand(new SectorId(o.A)),   // Welle D
        CommandKinds.Rescue => new RescueCommand(new ShipId(o.A), o.Inner is null ? null : UniverseSerializer.CommandFromSave(o.Inner), o.B, o.C, o.Values?.ElementAtOrDefault(0) ?? 0f),   // Tankerrettung
        CommandKinds.Tow => new TowCommand(new ShipId(o.A), new StationId(o.B), new SectorId(o.C), new Vec2(o.Values?.ElementAtOrDefault(0) ?? 0f, o.Values?.ElementAtOrDefault(1) ?? 0f)),   // Abschleppen
        _ => null,
    };

    /// <summary>Angreifen: Welle A (Krieg, gemeldet) und Welle G (Sammelgruppe, Frist, Sammelpunkt) nur wenn gesetzt — alte Spielstände unverändert.</summary>
    static OrderSave Attack(AttackCommand a)
    {
        var o = new OrderSave { Kind = CommandKinds.Attack, A = a.Ship.Value, B = a.Station.Value, C = a.Gate.Value, Ids = new List<int> { a.Sector.Value } };
        bool muster = a.Group.Value != 0;
        if (a.War || a.Reported || muster) o.Values = new List<float> { a.War ? 1f : 0f, a.Reported ? 1f : 0f };
        if (muster)
        {
            o.Ids.Add(a.Group.Value);
            o.Ids.Add((int)Math.Clamp(a.MusterUntil, int.MinValue, int.MaxValue));
            o.Values!.Add(a.Muster.X); o.Values.Add(a.Muster.Y);
        }
        return o;
    }

    static OrderSave Taxi(TaxiCommand t)
    {
        var o = UniverseSerializer.LimitsSave(CommandKinds.Taxi, t.Limits);
        if (t.Dest.Value != 0 || t.From.Value != 0 || t.Pax != 0) o.Ids = new List<int> { t.Dest.Value, t.From.Value, t.Pax };
        return o;
    }
}
