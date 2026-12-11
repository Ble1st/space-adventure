using System.Globalization;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Missions;

/// <summary>
/// Auftragsart <b>Abschleppauftrag</b> (docs/SCHIFFSSLOTS.md 15b): Werften, Reparaturdocks und Stationen mit Hangar melden ein liegengebliebenes Schiff ihrer Fraktion. Das Angebot nennt Ort
/// und Modell (rein); erst die Annahme legt das Schiff als herrenloses, gesperrtes Fraktionsschiff an (wie <see cref="BreakdownMission"/>, kein Verfall) — aber übernehmen kann man es
/// <b>nicht</b>: es muss mit dem Traktorstrahl zur Auftragsstation geschleppt werden (aktives Schiff per Taste „Traktor“, oder ein Flottenschiff mit dem Befehl „Abschleppen“, auch durch
/// Tore). Liegt es dort angedockt (<see cref="Flight.Towing.Deliver"/>, Art „mission“), ist der Auftrag erfüllt (Belohnung, das Schiff geht an die Fraktion zurück); Scheitern
/// (Frist, Abbruch, Schiff verloren) holt die Fraktion es zurück. Eigener Missions-RNG (nur bei eingeschaltetem Schalter und Auftragsstation).
/// </summary>
public sealed class TowMission : IMissionType
{
    public const string KeyId = "tow";
    public string Key => KeyId;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static (SectorId Sector, Vec2 Pos, string Model) Spot(IReadOnlyDictionary<string, string> a) =>
        (new SectorId(int.Parse(a["sector"], Inv)), new Vec2(float.Parse(a["x"], Inv), float.Parse(a["y"], Inv)), a["model"]);

    /// <summary>Schleppschiff des Auftrags (Args „ship“), null = (noch) keins.</summary>
    public static Ship? ShipOf(Universe u, Mission m) =>
        int.TryParse(m.Args.GetValueOrDefault("ship"), out var v) && u.Ships.TryGetValue(new ShipId(v), out var s) ? s : null;

    /// <summary>Läuft ein Abschleppauftrag des Spielers, der dieses Schiff betrifft?</summary>
    public static Mission? OfShip(Universe u, Ship ship)
    {
        if (u.Missions.Count == 0) return null;
        string id = ship.Id.Value.ToString(Inv);
        foreach (var m in u.Missions)
            if (m.State == MissionState.Active && m.Type == KeyId && m.Args.GetValueOrDefault("ship") == id) return m;
        return null;
    }

    /// <summary>
    /// Stationen, die Abschleppaufträge melden: fertige Stationen mit Reparatur- oder Hangardienst, die zugleich zahlen können — Sektor-HQ, Hauptquartier, Polizeiwache
    /// oder Werft mit Schiffshändler (wie die Panne; Firmenstationen haben zu kleine Tagesbudgets für die Belohnung).
    /// </summary>
    static bool IsOfferStation(Universe u, Station st) =>
        !st.IsBuildSite && st.Dockable && u.StationTypes.TryGetValue(st.TypeKey, out var t) && (t.Services.Contains("repair") || t.Services.Contains("hangar"))
        && (BountyMission.IsOfferStation(u, st) || t.ShipDealer is not null);

    public MissionOffer? Generate(Universe u, Station st, DeterministicRng rng, long bucket)
    {
        var r = u.Rules;
        if (r.MissionTowChance <= 0f || !r.Towing || !r.TowCarry || !IsOfferStation(u, st)) return null;
        if (u.FactionOf(st.Owner) is not { } f || !u.IsNpcFaction(f)) return null;
        if (MissionRules.Forbidden(u, st.Owner) || MissionRules.Blocked(u, st.Owner.Value)) return null;
        if (MissionRng.NextFloat(rng) >= r.MissionTowChance) return null;
        var sectors = u.Sectors.Values.Where(s => s.Owner == f && u.IsReachable(st.Sector, s.Id) && u.Hops(st.Sector, s.Id) <= 2).OrderBy(s => s.Id.Value).ToList();
        var sec = sectors.Count > 0 ? sectors[MissionRng.NextInt(rng, sectors.Count)] : u.Sectors[st.Sector];
        var anchors = sec.Stations.Where(id => u.Stations.ContainsKey(id)).Select(id => u.Stations[id].Position)
            .Concat(sec.Gates.Where(id => u.Gates.ContainsKey(id)).Select(id => u.Gates[id].Position)).ToList();
        var anchor = anchors.Count == 0 ? default : anchors[MissionRng.NextInt(rng, anchors.Count)];
        if (Derelicts.Spot(u, sec, anchor) is not { } pos) return null;
        // nur Modelle, die diese Station aufnehmen kann (sonst ließe sich der Auftrag nie erfüllen)
        var models = u.ShipModels.Values.Where(m => m.Jobs.Count > 0 && u.ShipClasses.TryGetValue(m.ClassKey, out var c) && Docking.Allows(st, c.Size)).OrderBy(m => m.Key, StringComparer.Ordinal).ToList();
        if (models.Count == 0) return null;
        var model = models[MissionRng.NextInt(rng, models.Count)];
        long trip = MissionRules.TripTicks(u, sec.Id, pos, st.Sector, st.DockPoint(default), null);
        float reward = MathF.Round(r.MissionTowBaseReward + r.MissionTowRewardPerMinute * 2f * trip / (60f * SimClock.TicksPerSecond));
        if (!u.Actors.TryGetValue(st.Owner, out var client)) return null;
        if (MissionRules.SpentToday(u, st.Owner.Value) + reward > MissionRules.BudgetOf(u, client) + 0.0001f) return null;
        if (FactionViability.Spendable(u, client) < reward - 0.0001f) return null;
        var o = new MissionOffer { Type = KeyId, Reward = reward };
        o.Args["sector"] = sec.Id.Value.ToString(Inv);
        o.Args["x"] = pos.X.ToString("0.##", Inv);
        o.Args["y"] = pos.Y.ToString("0.##", Inv);
        o.Args["model"] = model.Key;
        o.Args["channel"] = "comms";
        o.Args["contract"] = "0";
        return o;
    }

    public string? AcceptIssue(Universe u, MissionOffer o, Ship ship, bool remote)
    {
        var (sector, _, model) = Spot(o.Args);
        if (!u.Sectors.ContainsKey(sector)) return "Der Ort existiert nicht mehr.";
        if (!u.ShipModels.ContainsKey(model)) return "Unbekanntes Schiffsmodell.";
        if (!u.Rules.Towing || !u.Rules.TowCarry) return "Abschleppen ist ausgeschaltet.";
        return null;
    }

    public Mission Accept(Universe u, MissionOffer o, Ship ship, bool remote)
    {
        var (sector, pos, model) = Spot(o.Args);
        var d = Derelicts.Create(u, model, sector, pos, o.Client, 0.35f, 0)!;
        var m = new Mission
        {
            Type = KeyId, Client = o.Client, At = o.At,
            Args = new Dictionary<string, string>(o.Args) { ["ship"] = d.Id.Value.ToString(Inv) },
        };
        m.Deadline = u.Tick + DeadlineOf(u, o, ship);
        u.Events.Publish(new DerelictCreated(d.Id, sector, default, "breakdown",
            $"Liegengeblieben: {Derelicts.Name(u, d)} in {u.Sectors[sector].Name} — mit dem Traktorstrahl zur Auftragsstation schleppen."));
        return m;
    }

    public void OnEvent(Universe u, Mission m, SimEvent e) { }

    public bool TargetGone(Universe u, Mission m) => !u.Stations.ContainsKey(m.At) || ShipOf(u, m) is null;

    public (SectorId Sector, Vec2 Pos, string Label, MissionMarkerKind Kind)? Marker(Universe u, Mission m)
    {
        if (ShipOf(u, m) is not { } s) return null;
        if (s.DockedAt != m.At && Flight.Towing.OfTowed(u, s.Id) is null && s.DockedAt.Value == 0 && !IsTowedAway(u, m, s)) return (s.Sector, s.Position, Describe(u, m), MissionMarkerKind.Ship);
        return u.Stations.TryGetValue(m.At, out var st) ? (st.Sector, st.Position, Describe(u, m), MissionMarkerKind.Station) : null;
    }

    /// <summary>Ist das Schiff schon am Strahl (dann zeigt der Marker die Auftragsstation)?</summary>
    static bool IsTowedAway(Universe u, Mission m, Ship s) => u.Tows.Count > 0 && Flight.Towing.OfTowed(u, s.Id) is not null;

    public string DescribeOffer(Universe u, MissionOffer o)
    {
        var (sector, _, model) = Spot(o.Args);
        string mname = u.ShipModels.TryGetValue(model, out var md) ? md.Name : model;
        string sname = u.Sectors.TryGetValue(sector, out var sec) ? sec.Name : "?";
        string home = u.Stations.TryGetValue(o.At, out var st) ? st.Name : "die Station";
        return $"Abschleppen: {mname} in {sname} liegengeblieben — mit dem Traktorstrahl nach {home} schleppen. Belohnung {o.Reward:0} Cr.";
    }

    public string TargetText(Universe u, MissionOffer o)
    {
        var (sector, _, _) = Spot(o.Args);
        return u.Sectors.TryGetValue(sector, out var sec) ? sec.Name : "";
    }

    public long DeadlineOf(Universe u, MissionOffer o, Ship ship)
    {
        var (sector, pos, _) = Spot(o.Args);
        if (!u.Stations.TryGetValue(o.At, out var st)) return u.Rules.MissionMinDeadlineTicks;
        long there = MissionRules.TripTicks(u, ship.Sector, ship.Position, sector, pos, ship);
        long back = MissionRules.TripTicks(u, sector, pos, st.Sector, st.DockPoint(default), null);
        return Math.Max(u.Rules.MissionMinDeadlineTicks, (long)((there + 2L * back) * Math.Max(2f, u.Rules.MissionDeadlineFactor)));   // der Rückweg im Schlepp dauert länger
    }

    public string Describe(Universe u, Mission m)
    {
        long left = Math.Max(0L, m.Deadline - u.Tick);
        var s = ShipOf(u, m);
        string home = u.Stations.TryGetValue(m.At, out var st) ? st.Name : "?";
        if (s is null) return $"Auftrag #{m.Id}: Schleppschiff weg";
        bool hooked = u.Tows.Count > 0 && Flight.Towing.OfTowed(u, s.Id) is not null;
        return hooked
            ? $"Auftrag: Abschleppen — {Derelicts.Name(u, s)} nach {home} schleppen · noch {MissionRules.Rest(left)}"
            : $"Auftrag: Abschleppen — {Derelicts.Name(u, s)} in {(u.Sectors.TryGetValue(s.Sector, out var sec) ? sec.Name : "?")} an den Strahl nehmen · noch {MissionRules.Rest(left)}";
    }

    public void Check(Universe u, Mission m)
    {
        if (u.Tick >= m.Deadline) { MissionRules.Fail(u, m, "Frist abgelaufen"); return; }
        if (TargetGone(u, m)) { MissionRules.Fail(u, m, ShipOf(u, m) is null ? "Schiff verloren" : "Zielstation weg"); return; }
        var s = ShipOf(u, m)!;
        if (s.Transit is not null || s.DockedAt != m.At) return;
        MissionRules.Complete(u, m);
        Departures.RemoveShip(u, s, DepartureReason.Returned, "tow_returned");
    }

    /// <summary>Beim Scheitern (Frist, Abbruch): die Fraktion holt ihr Schiff zurück (aus der Welt; ein hängender Strahl löst sich).</summary>
    public static void Recall(Universe u, Mission m)
    {
        if (ShipOf(u, m) is { } s) Departures.RemoveShip(u, s, DepartureReason.Returned, "tow_recalled");
    }

    public string? DeliverIssue(Universe u, Mission m, Ship ship, Station st) => "Das Schleppschiff wird durch Abschleppen an der Auftragsstation abgeliefert.";

    public void Deliver(Universe u, Mission m, Ship ship, Station st) { }
}
