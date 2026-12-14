using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Flight;

/// <summary>
/// Abschleppen, Ausbau (docs/SCHIFFSSLOTS.md Abschnitt 15b): der Flottenbefehl „Abschleppen“ (<see cref="TowExecutor"/>), Schlepp durch Tore und in den Hangar,
/// Ablieferung (<see cref="Deliver"/>). Rein über <see cref="Universe.Tows"/> und die gewöhnlichen Reisen (<see cref="Transit"/>); kein Zufall.
/// <list type="bullet">
/// <item><b>Flottenschlepp</b> (<see cref="Tow.Fleet"/>): der Schlepper fliegt wie jedes Flottenschiff (Legs, Tore), das Schleppgut bekommt jeden Tick dieselbe Reise
/// gespiegelt (<see cref="SyncFleet"/>) — so liegt es in Tracker und Sektorindex immer dort, wo der Schlepper ist, auch beim Durchqueren eines Tores. Das Tempo bremst
/// <see cref="Strain"/> (Masse und Fracht); <see cref="Slow"/> dehnt die geplante Reise.</item>
/// <item><b>Ablieferung</b>: an einer Station liegt das eigene Schleppgut danach angedockt im Hangar; ein herrenloses Schiff kauft eine Station mit Reparaturdienst für
/// <see cref="EconomyRules.TowSalvageShare"/> × Hangar-Verkaufswert ab (Kasse der Station, höchstens deren Bestand) — es verlässt die Welt (Grund „sold“); ein Auftragsschiff
/// (<see cref="TowMission"/>) bleibt an der Auftragsstation angedockt, der Auftrag prüft es.</item>
/// </list>
/// </summary>
public static partial class Towing
{
    /// <summary>Hängt dieses Schiff an einem Flottenschlepp?</summary>
    public static bool IsFleetTowed(Universe u, ShipId id) => u.Tows.Count > 0 && OfTowed(u, id) is { Fleet: true };

    /// <summary>Versatz hinter dem Schlepper, an dem das Schleppgut parkt (Ruhelänge des Seils).</summary>
    static Vec2 Behind(Universe u) => new(-u.Rules.TowRopeRest, 0f);

    /// <summary>Nimmt diese Station herrenlose Wracks ab (Dienst „repair“: Werft, Reparaturdock)?</summary>
    public static bool BuysWrecks(Universe u, Station st) =>
        !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Services.Contains(Services.RepairService.ServiceKey);

    /// <summary>
    /// Was passiert, wenn <paramref name="towed"/> an <paramref name="st"/> abgeliefert wird? „parked“ (eigenes Schiff), „sold“ (herrenlos, Werft kauft), „mission“
    /// (Auftragsschiff an der Auftragsstation), sonst null (die Station nimmt es nicht). Rein.
    /// </summary>
    public static string? DeliveryKind(Universe u, Station st, Ship towed)
    {
        if (!st.Dockable || Docking.Issue(u, st, towed) is not null) return null;
        if (!towed.IsDerelict) return towed.Owner == u.PlayerActor ? "parked" : null;
        if (TowMission.OfShip(u, towed) is { } m) return m.At == st.Id ? "mission" : null;
        return towed.Owner == u.FreeActor && BuysWrecks(u, st) ? "sold" : null;
    }

    /// <summary>Warum ein Ziel für den Flottenbefehl ausscheidet (null = geht). Rein; die Reichweite zum Schleppgut prüft der Ausführer beim Anflug.</summary>
    public static string? FleetIssue(Universe u, Ship tower, Ship towed)
    {
        var r = u.Rules;
        if (!r.Towing || !r.TowFleet) return "Abschleppen als Befehl ist ausgeschaltet.";
        if (!tower.IsPlayer || tower.Owner != u.PlayerActor) return "Nur für die eigene Flotte.";
        if (tower.Stats.TractorRange <= 0f) return "Kein Traktorstrahl-Modul eingebaut (Traktorstrahl S im Ausrüster).";
        if (tower.Id == towed.Id) return "Das Schiff kann sich nicht selbst schleppen.";
        if (towed.Id == u.PlayerShip && !u.PlayerOnFoot) return "Das aktive Schiff steuerst du selbst.";
        if (OfTowed(u, towed.Id) is { } other && other.Tower != tower.Id) return "Das Schiff hängt schon an einem anderen Strahl.";
        if (OfTower(u, towed.Id) is not null) return "Das Ziel schleppt selbst ein Schiff.";
        if (!towed.IsDerelict && towed.Owner != u.PlayerActor) return "Fremde Schiffe schleppt die Flotte nicht (das wäre Diebstahl).";
        if (towed.Transit is not null || towed.DockedAt.Value != 0) return "Das Ziel fährt oder liegt angedockt — der Strahl findet keinen Halt.";
        if (u.Fights.IsEngaged(towed.Id)) return "Das Ziel ist im Gefecht.";
        if (towed.IsDerelict) return null;
        if (towed.Command is not null and not HoldCommand) return "Das Ziel hat einen Befehl — erst „Halt“ befehlen.";
        if (towed.Squadron.Value != 0) return "Das Ziel gehört zu einem Verband — erst herausnehmen.";
        if (towed.CarrierHome.Value != 0) return "Bordjäger werden nicht geschleppt.";
        return null;
    }

    /// <summary>Warum das Ziel des Befehls für dieses Schleppgut nicht taugt (null = geht). Station: nimmt sie das Schleppgut? Punkt: den Sektor muss es geben.</summary>
    public static string? DestinationIssue(Universe u, Ship towed, StationId station, SectorId sector)
    {
        if (station.Value != 0)
        {
            if (!u.Stations.TryGetValue(station, out var st)) return "Zielstation unbekannt.";
            if (DeliveryKind(u, st, towed) is not null) return null;
            if (!st.Dockable) return $"{st.Name} hat keinen Hangar (Kleinstation).";
            if (Docking.Issue(u, st, towed) is { } why) return why;
            return towed.IsDerelict ? $"{st.Name} nimmt keine herrenlosen Schiffe ab (nur Werften und Reparaturdocks, oder die Auftragsstation)." : $"{st.Name} nimmt dieses Schiff nicht.";
        }
        return u.Sectors.ContainsKey(sector) ? null : "Zielsektor unbekannt.";
    }

    /// <summary>Legt den Flottenschlepp an (Voraussetzungen: <see cref="FleetIssue"/> und die Reichweite beim Anflug). Ein gehaltenes eigenes Schiff behält „Halt“.</summary>
    public static Tow ConnectFleet(Universe u, Ship tower, Ship towed)
    {
        var tow = new Tow { Tower = tower.Id, Towed = towed.Id, Since = u.Tick, Fleet = true, Dir = (towed.Position - tower.Position).Normalized() };
        u.Tows.Add(tow);
        u.Events.Publish(new TowStarted(tower.Id, towed.Id, false, "Traktorstrahl hängt (Flottenbefehl)."));
        return tow;
    }

    /// <summary>Hat das Schleppgut schon dieselbe Reise wie der Schlepper (Start, Ankunft, Ziel und Teilstreckenzahl stimmen)?</summary>
    static bool SameTrip(Transit a, Transit b) =>
        a.ArrivalTick == b.ArrivalTick && a.ToSector == b.ToSector && a.Legs.Count == b.Legs.Count && a.StartTick == b.StartTick;

    /// <summary>Wo das Schleppgut am Reiseziel des Schleppers liegt: am Andockpunkt derselben Station (Hangar), sonst hinter dem Schlepper.</summary>
    static Vec2 Spot(Universe u, Ship towed, SectorId sector, Vec2 towerTo)
    {
        var at = u.StationAt(sector, towerTo);
        if (at.Value != 0 && u.Stations.TryGetValue(at, out var st) && Docking.Allows(u, st, towed)) return st.DockPoint(towed.Id);
        return towerTo + Behind(u);
    }

    /// <summary>
    /// Gleicht das Schleppgut eines Flottenschlepps an den Schlepper an (idempotent; Ausführer und <see cref="TowSystem"/> rufen es jeden Tick): fährt der Schlepper, bekommt
    /// das Schleppgut dieselbe Reise (Teilstrecken, Ankunft; Ziel am Andockpunkt bzw. hinter dem Schlepper); ist der Schlepper angekommen, endet auch seine Reise; liegen
    /// beide, folgt das Schleppgut in den Sektor und an die Stelle des Schleppers, wenn es sonst weit abläge.
    /// </summary>
    public static void SyncFleet(Universe u, Tow tow, Ship tower, Ship towed)
    {
        if (tower.Transit is { } tt)
        {
            if (towed.Transit is { } cur && SameTrip(cur, tt)) return;
            var to = Spot(u, towed, tt.ToSector, tt.ToPosition);
            var copy = new Transit { StartTick = tt.StartTick, ArrivalTick = tt.ArrivalTick, ToSector = tt.ToSector, ToPosition = to, Legs = new List<Leg>(tt.Legs) };
            if (copy.Legs.Count > 0) copy.Legs[^1] = copy.Legs[^1] with { To = to };
            towed.DockedSince = -1;   // die Liegezeit des Schleppers ist in seiner Reise schon eingerechnet
            u.StartTransit(towed, copy);
            return;
        }
        if (towed.Transit is not null) { u.FinishTransit(towed); return; }
        // beide liegen: nahe halten
        if (towed.Sector != tower.Sector) u.MoveShip(towed, tower.Sector);
        if (tower.DockedAt.Value != 0)
        {
            if (towed.DockedAt != tower.DockedAt && u.Stations.TryGetValue(tower.DockedAt, out var st) && Docking.Allows(u, st, towed)) PlaceDocked(u, towed, st);
        }
        else if (Vec2.Distance(towed.Position, tower.Position) > 3f * u.Rules.TowRopeRest)
        {
            towed.Position = tower.Position + Behind(u);
            towed.DockedAt = default;
        }
    }

    /// <summary>Dehnt eine frisch geplante Reise des Schleppers auf das gebremste Tempo (<paramref name="factor"/> 0..1 des Normaltempos); Sektoren und Reihenfolge bleiben.</summary>
    public static void Slow(Transit t, float factor)
    {
        if (factor >= 0.999f || factor <= 0.001f) return;
        long s = t.StartTick;
        long Map(long x) => s + (long)MathF.Ceiling((x - s) / factor);
        t.ArrivalTick = Map(t.ArrivalTick);
        for (int i = 0; i < t.Legs.Count; i++) t.Legs[i] = t.Legs[i] with { StartTick = Map(t.Legs[i].StartTick), EndTick = Map(t.Legs[i].EndTick) };
    }

    /// <summary>Löst einen Flottenschlepp: eine gespiegelte Reise des Schleppguts endet an Ort und Stelle, die KI plant wieder.</summary>
    public static void ReleaseFleet(Universe u, Tow tow, string reason, string message)
    {
        if (!u.Tows.Contains(tow)) return;
        if (tow.Fleet && u.Ships.TryGetValue(tow.Towed, out var towed) && towed.Transit is not null) OrderMove.StopHere(u, towed);
        Release(u, tow, reason, message);
    }

    /// <summary>Setzt <paramref name="towed"/> angedockt an die Station (Hangar): Andockpunkt, Liegezeit, Meldung. Das Schiff bleibt im Sektor der Station.</summary>
    internal static void PlaceDocked(Universe u, Ship towed, Station st)
    {
        if (towed.Transit is not null) u.FinishTransit(towed);
        if (towed.Sector != st.Sector) u.MoveShip(towed, st.Sector);
        towed.Position = st.DockPoint(towed.Id);
        bool was = towed.DockedAt == st.Id;
        towed.DockedAt = st.Id;
        if (u.Rules.DockDwellTicks > 0 || u.Rules.DockDwellTicksPlayer > 0) towed.DockedSince = u.Tick;
        if (!was) u.Events.Publish(new ShipDocked(towed.Id, st.Id));
    }

    /// <summary>
    /// Liefert das Schleppgut an der Station ab (nach <see cref="DeliveryKind"/> ≠ null) und löst den Schlepp: eigenes Schiff parkt im Hangar, ein herrenloses Schiff
    /// wird einer Werft verkauft (Erlös in die Kasse des Schleppers, aus dem Bestand der Station), ein Auftragsschiff bleibt für den Auftrag liegen. Meldet <see cref="TowDelivered"/>.
    /// </summary>
    public static string Deliver(Universe u, Tow tow, Ship tower, Ship towed, Station st, string kind)
    {
        PlaceDocked(u, towed, st);
        float pay = 0f;
        string msg;
        switch (kind)
        {
            case "sold":
                pay = MathF.Min(MathF.Round(Hangar.SellPrice(u, towed) * u.Rules.TowSalvageShare), MathF.Max(0f, st.Credits));
                st.Credits -= pay;
                using (MoneyScope.Enter(u.WalletOf(tower), MoneyCat.Salvage)) u.WalletOf(tower).Credits += pay;
                msg = $"{Derelicts.Name(u, towed)} an {st.Name} abgeliefert — die Werft zahlt {pay:0} Cr.";
                break;
            case "mission":
                msg = $"{Derelicts.Name(u, towed)} an {st.Name} abgeliefert.";
                break;
            default:
                msg = $"{Derelicts.Name(u, towed)} liegt im Hangar von {st.Name}.";
                break;
        }
        Release(u, tow, "delivered", msg);
        u.Events.Publish(new TowDelivered(tower.Id, towed.Id, st.Id, kind, pay, msg));
        if (kind == "sold") Departures.RemoveShip(u, towed, DepartureReason.Sold, "tow_salvage");
        return msg;
    }

    /// <summary>
    /// Das aktive Spielerschiff dockt mit dem Schleppgut am Strahl an (Ansicht): mit <see cref="EconomyRules.TowCarry"/> liefert es ab (<see cref="Deliver"/>), sonst oder wenn
    /// die Station es nicht nimmt, bleibt der Schlepp unberührt (die Ansicht löst ihn dann wie bisher). null = nichts geschehen, sonst die Meldung.
    /// </summary>
    public static string? OnTowerDocked(Universe u, Ship tower, Station st)
    {
        if (!u.Rules.TowCarry || OfTower(u, tower.Id) is not { Fleet: false } tow || !u.Ships.TryGetValue(tow.Towed, out var towed)) return null;
        if (DeliveryKind(u, st, towed) is not { } kind) return null;
        return Deliver(u, tow, tower, towed, st, kind);
    }

    /// <summary>
    /// Das aktive Spielerschiff springt durchs Tor (Ansicht, nach dem Sektorwechsel des Schleppers): mit <see cref="EconomyRules.TowCarry"/> springt das Schleppgut mit und
    /// parkt bei <paramref name="behind"/> (hinter dem Schlepper am Austritt); der Strahl bleibt. false = nichts getan (die Ansicht löst den Strahl).
    /// </summary>
    public static bool JumpWith(Universe u, Ship tower, Vec2 behind)
    {
        if (!u.Rules.TowCarry || OfTower(u, tower.Id) is not { Fleet: false } tow || !u.Ships.TryGetValue(tow.Towed, out var towed)) return false;
        if (towed.Transit is not null || towed.DockedAt.Value != 0) return false;
        u.MoveShip(towed, tower.Sector);
        towed.Position = behind;
        tow.Dir = (tower.Position - behind).Normalized();
        return true;
    }
}
