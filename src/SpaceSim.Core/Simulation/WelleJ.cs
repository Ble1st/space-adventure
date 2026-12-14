using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle J: gespeicherter Zustand — Groll der KI-Fraktionen gegen den Spieler (Sektorverluste), letzter Revanchekrieg je Fraktion und der letzte
/// Besitzwechsel eines Sektors zwischen Spieler und KI. Entsteht nur durch Spielerhandlungen (die NPC-Welt bleibt bitgleich).
/// </summary>
public sealed class WelleJState
{
    public SortedDictionary<int, float> Grievance { get; } = new();
    public SortedDictionary<int, long> LastRevenge { get; } = new();
    public SortedDictionary<int, long> SectorFlip { get; } = new();

    public static WelleJState Of(Universe u) => u.WelleJ ??= new WelleJState();
}

/// <summary>Welle J: ein Sektor wechselte zwischen Spieler und einer KI-Fraktion (Groll, Not-Sitz-Sperre).</summary>
public sealed record GrievanceNoted(FactionId Faction, SectorId Sector, float Added, float Total, bool War) : SimEvent;
/// <summary>Welle J (3): eine KI-Fraktion erklärt dem Spieler einen Revanchekrieg.</summary>
public sealed record RevengeWarDeclared(FactionId Faction, float Grievance, string Message) : SimEvent;
/// <summary>Welle J (5): eine Station wechselte den Besitzer (jeder Weg: Kapitulation, Kauf, Eingliederung, Banditensitz, Bauplatz).</summary>
public sealed record StationOwnerChanged(StationId Station, string Name, SectorId Sector, ActorId From, ActorId To, string Reason) : SimEvent;
/// <summary>Welle J (6): ein Gefolgsschiff gibt seinen Folge-/Begleitbefehl auf.</summary>
public sealed record FollowGaveUp(ShipId Ship, ShipId Target, string Reason) : SimEvent;

/// <summary>Welle J (5): Besitzwechsel einer Station mit Ereignis (eine Stelle für alle Wege).</summary>
public static class StationOwnership
{
    public static void Transfer(Universe u, Station st, ActorId to, string reason)
    {
        var from = st.Owner;
        if (from == to) return;
        st.Owner = to;
        // Fehlerrunde 2 (16): Spielerzustände der Behörde gehören zum Besitzer, nicht zur Station — Sparbetrieb, Effizienz-/Ausbaustufe, Ruhen und „Unterhalt offen“
        // blieben sonst beim Besitzwechsel hängen (wirkten nach dem Zurückerobern wieder, oder die neue Besitzerin erbte „ruhend“)
        if (from == u.PlayerActor || to == u.PlayerActor)
        {
            st.Dormant = false;
            st.Unpaid = false;
            if (u.WelleS is { } ws) { ws.Saving.Remove(st.Id.Value); ws.Efficiency.Remove(st.Id.Value); }
            if (u.WelleO is { } wo) wo.Upgrades.Remove(st.Id.Value);
        }
        u.Events.Publish(new StationOwnerChanged(st.Id, st.Name, st.Sector, from, to, reason));
    }
}

/// <summary>
/// Welle J (3, 8): Sektorwechsel zwischen Spieler und KI merken. Groll (<see cref="EconomyRules.RevengeWars"/>): verliert eine KI-Fraktion einen Sektor an
/// den Spieler, steigt ihr Groll um <see cref="EconomyRules.RevengeWarWarWeight"/> (im Krieg mit ihm) bzw. <see cref="EconomyRules.RevengeWarInfluenceWeight"/>
/// (friedlich über Einfluss). Not-Sitz-Sperre (<see cref="EconomyRules.SeatStableTicks"/>): Zeitpunkt des Wechsels je Sektor.
/// </summary>
public static class SectorFlips
{
    public static void Note(Universe u, Sector sector, FactionId from, FactionId to)
    {
        if (u.PlayerFaction is not { } me || (from != me && to != me)) return;
        if (u.Rules.SeatStableTicks > 0 || u.Rules.PlayerSectorHoldTicks > 0) WelleJState.Of(u).SectorFlip[sector.Id.Value] = u.Tick;   // Welle N (A3): auch für die Haltefrist
        if (to == me) PlayerAnnexClaim.NoteTook(u, from);   // Welle N (B2)
        if (!u.Rules.RevengeWars || to != me || !u.IsNpcFaction(from) || !Wars.CanWage(u, from)) return;
        bool war = Wars.AtWar(u, from, me);
        float add = war ? u.Rules.RevengeWarWarWeight : u.Rules.RevengeWarInfluenceWeight;
        if (add <= 0f) return;
        var s = WelleJState.Of(u);
        float total = s.Grievance.GetValueOrDefault(from.Value) + add;
        s.Grievance[from.Value] = total;
        u.Events.Publish(new GrievanceNoted(from, sector.Id, add, total, war));
    }

    /// <summary>Wechselte der Besitz dieses Sektors zuletzt vor weniger als <see cref="EconomyRules.SeatStableTicks"/> zwischen Spieler und KI?</summary>
    public static bool RecentlyFlipped(Universe u, SectorId sector) =>
        u.Rules.SeatStableTicks > 0 && u.WelleJ is { } s && s.SectorFlip.TryGetValue(sector.Value, out var t) && u.Tick - t < u.Rules.SeatStableTicks;
}

/// <summary>
/// Welle J (3): Revanchekrieg. Befund (gemessen an den Spielständen der Tests 15–19): die Beziehungen der KI zum Spieler lagen bei 0,45…0,94, nie in der
/// Nähe der Erklärungsschwelle (−0,6 ± Aggression) — die Ansehens-Untergrenze von Welle C (−0,45) liegt darüber, Spenden und Frieden heben sie
/// zusätzlich. Neu: eine Fraktion mit Groll ≥ <see cref="EconomyRules.RevengeWarMinGrievance"/> erklärt unabhängig von der Beziehung, wenn sie zahlen
/// (Kriegskasse) und kämpfen (Stärke ≥ Anteil der Spielerstärke) kann; nie während einer Friedens-Abklingzeit, höchstens ein Krieg des Spielers zugleich,
/// Abklingzeit je Fraktion. Der Groll wird mit der Erklärung verbraucht.
/// </summary>
public static class RevengeWar
{
    public static float GrievanceOf(Universe u, FactionId f) => u.WelleJ is { } s ? s.Grievance.GetValueOrDefault(f.Value) : 0f;

    public static string? Issue(Universe u, FactionId f)
    {
        var r = u.Rules;
        if (!r.RevengeWars || !r.AiWarOnPlayer || !Wars.Active(u)) return "Revanchekrieg ist abgeschaltet.";
        if (u.PlayerFaction is not { } me) return "Keine Spielerfraktion.";
        if (!u.IsNpcFaction(f) || !Wars.CanWage(u, f) || Bandits.IsEstablished(u, f)) return "Keine kriegsfähige Fraktion.";
        float g = GrievanceOf(u, f);
        if (g < r.RevengeWarMinGrievance) return $"Kein Groll ({g:0.0}).";
        if (u.Rules.RevengeChecksWar && Wars.AtWar(u, f, me)) return "Schon im Krieg mit dir.";   // Welle N (A2)
        if (RevengeK.PlayerWarIssue(u, me) is { } busy) return busy;   // Welle K (1): Zweifrontenkrieg statt Sperre
        if (u.PeaceSince.TryGetValue(Wars.Key(f, me), out var peace) && u.Tick - peace < r.PeaceCooldownTicks) return "Frieden ist zu frisch.";
        if (u.WelleJ is { } s && s.LastRevenge.TryGetValue(f.Value, out var last) && u.Tick - last < r.RevengeWarCooldownTicks) return "Abklingzeit.";
        if (FactionViability.Spendable(u, u.Actors[f]) < r.WarChest) return "Keine Kriegskasse.";
        if (RevengeFleet.Issue(u, f) is { } fleet) return fleet;   // Welle L (3): nur mit kampffähiger Flotte (oder Geld für ein Schiff)
        float own = RevengeK.Strength(u, f), enemy = Wars.Strength(u, me);   // Welle K (1): mit Regel samt Verbündeten
        if (own < r.RevengeWarStrengthRatio * enemy) return $"Zu schwach ({own:0} gegen {enemy:0}).";
        return null;
    }

    /// <summary>Erklärt höchstens einen Revanchekrieg (Fraktionen in Id-Reihenfolge). true = erklärt.</summary>
    public static bool Try(Universe u)
    {
        if (!u.Rules.RevengeWars || u.WelleJ is not { } s || s.Grievance.Count == 0 || u.PlayerFaction is not { } me) return false;
        foreach (var f in u.NpcFactionIds())
        {
            if (Issue(u, f) is not null) continue;
            float g = s.Grievance[f.Value];
            s.Grievance.Remove(f.Value);
            s.LastRevenge[f.Value] = u.Tick;
            var war = Wars.Declare(u, f, me);
            string name = u.Factions.TryGetValue(f, out var fa) ? fa.Name : "?";
            u.Events.Publish(new RevengeWarDeclared(f, g, $"{name} will verlorene Sektoren zurück und erklärt dir den Krieg (Revanche)."));
            RevengeK.OnDeclared(u, f, war);   // Welle K (1): Merker, Verbündete treten bei
            return true;
        }
        return false;
    }

    /// <summary>Anzeigezeile für das Fraktionsdetail (null = kein Groll).</summary>
    public static string? Line(Universe u, FactionId f)
    {
        float g = GrievanceOf(u, f);
        if (g <= 0f) return null;
        return $"Groll wegen verlorener Sektoren: {g:0.0} (ab {u.Rules.RevengeWarMinGrievance:0.#} Revanchekrieg möglich)";
    }
}

/// <summary>Welle J: Speichern/Laden/Hash (additiv, v17 bleibt; nur Spielerpolitik).</summary>
public sealed class WelleJSave
{
    public List<float[]>? Grievance { get; set; }      // [Fraktion, Groll]
    public List<long[]>? LastRevenge { get; set; }     // [Fraktion, Tick]
    public List<long[]>? SectorFlip { get; set; }      // [Sektor, Tick]
}

public static class WelleJCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleJ is not { } c || (c.Grievance.Count == 0 && c.LastRevenge.Count == 0 && c.SectorFlip.Count == 0)) return;
        s.WelleJ = new WelleJSave
        {
            Grievance = c.Grievance.Count > 0 ? c.Grievance.Select(kv => new[] { kv.Key, kv.Value }).ToList() : null,
            LastRevenge = c.LastRevenge.Count > 0 ? c.LastRevenge.Select(kv => new[] { kv.Key, kv.Value }).ToList() : null,
            SectorFlip = c.SectorFlip.Count > 0 ? c.SectorFlip.Select(kv => new[] { kv.Key, kv.Value }).ToList() : null,
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleJ is not { } w) return;
        var c = new WelleJState();
        if (w.Grievance is { } g) foreach (var d in g) if (d.Length >= 2) c.Grievance[(int)d[0]] = d[1];
        if (w.LastRevenge is { } l) foreach (var d in l) if (d.Length >= 2) c.LastRevenge[(int)d[0]] = d[1];
        if (w.SectorFlip is { } f) foreach (var d in f) if (d.Length >= 2) c.SectorFlip[(int)d[0]] = d[1];
        u.WelleJ = c;
    }

    /// <summary>Alles hier entsteht nur aus Spielerhandlungen — gemischt nur mit Spielerpolitik und nur, wenn vorhanden.</summary>
    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix)
    {
        if (!includePlayerPolitics || u.WelleJ is not { } c || (c.Grievance.Count == 0 && c.LastRevenge.Count == 0 && c.SectorFlip.Count == 0)) return;
        mix(0x1F11u);
        foreach (var (k, v) in c.Grievance) { mix((ulong)k); mix(BitConverter.SingleToUInt32Bits(v)); }
        foreach (var (k, v) in c.LastRevenge) { mix((ulong)k + 0x1F12u); mix((ulong)v); }
        foreach (var (k, v) in c.SectorFlip) { mix((ulong)k + 0x1F13u); mix((ulong)v); }
    }
}
