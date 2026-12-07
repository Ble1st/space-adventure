using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>Welle I: Not-Sitze einer Fraktion (letzter, Anzahl, zuletzt verlorener Sitz).</summary>
public sealed class SeatRelocationRecord
{
    public long Last;
    public int Total;
    public int LostSector;
    public long LostTick;
}

/// <summary>Welle I: gespeicherter Zustand (Not-Sitze je Fraktion, eingegliederte Fraktionen, Supermacht-Meilenstein).</summary>
public sealed class WelleIState
{
    public SortedDictionary<int, SeatRelocationRecord> Seats { get; } = new();
    /// <summary>Vom Spieler eingegliederte (aufgelöste) KI-Fraktionen: bleiben im Fraktionsverzeichnis, sind aber keine handelnde KI-Fraktion mehr.</summary>
    public SortedSet<int> Dissolved { get; } = new();
    /// <summary>Tick, an dem der Spieler zum ersten Mal alle Sektoren hielt (0 = nie).</summary>
    public long SuperpowerTick;

    public static WelleIState Of(Universe u) => u.WelleI ??= new WelleIState();
    public static bool IsDissolved(Universe u, FactionId f) => u.WelleI is { } s && s.Dissolved.Count > 0 && s.Dissolved.Contains(f.Value);
}

/// <summary>Welle I: eine Fraktion wurde vom Spieler eingegliedert.</summary>
public sealed record FactionAnnexed(FactionId Faction, string Name, float Price, int Stations, int ShipsGone, string Message) : SimEvent;
/// <summary>Welle I: ein erobertes Hauptquartier wurde zur Sektor-Behörde umgewidmet.</summary>
public sealed record HqConverted(StationId Station, SectorId Sector, float Cost, string Message) : SimEvent;
/// <summary>Welle I: der Spieler hat eine NPC-Station gekauft.</summary>
public sealed record StationBought(StationId Station, ActorId Seller, float Price, string Message) : SimEvent;
/// <summary>Welle I: Meilenstein „Supermacht: alle Sektoren“.</summary>
public sealed record SuperpowerReached(int Sectors, string Message) : SimEvent;

/// <summary>
/// Welle I (1): strenger Not-Sitz (<see cref="EconomyRules.SeatRelocationStrict"/>). Befund Lauf P: 280 Not-Sitze, Fraktion 3 baute 252× in Hephaistos —
/// jeder Verlust erzeugte sofort ein neues Hauptquartier im selben, gerade vom Spieler eroberten Sektor, 99,5 % der Kosten erlassen. Jetzt nur in einem
/// eigenen, nicht umkämpften Sektor (nicht der des verlorenen Sitzes), mit Abklingzeit und nur einmal mit Erlass.
/// </summary>
public static class StrictSeat
{
    public static bool Active(Universe u) => u.Rules.SeatRelocationStrict;

    /// <summary>Den Ort des verlorenen Sitzes merken (aus Kapitulation/Zerstörung).</summary>
    public static void NoteLost(Universe u, FactionId f, SectorId sector)
    {
        if (!Active(u) || !u.IsNpcFaction(f)) return;
        var rec = Rec(u, f);
        rec.LostSector = sector.Value;
        rec.LostTick = u.Tick;
    }

    static SeatRelocationRecord Rec(Universe u, FactionId f)
    {
        var s = WelleIState.Of(u);
        if (!s.Seats.TryGetValue(f.Value, out var r)) s.Seats[f.Value] = r = new SeatRelocationRecord();
        return r;
    }

    /// <summary>Warum gerade kein Not-Sitz entstehen darf (Abklingzeit), null = darf.</summary>
    public static string? CooldownIssue(Universe u, FactionId f)
    {
        if (u.WelleI is not { } s || !s.Seats.TryGetValue(f.Value, out var r) || r.Total == 0) return null;
        return u.Tick - r.Last < u.Rules.SeatRelocationCooldownTicks ? "Abklingzeit" : null;
    }

    /// <summary>Darf in diesem Sektor ein Not-Sitz entstehen? Eigener Sektor, nicht der verlorene, nicht umkämpft, keine Belagerung gegen die Fraktion.</summary>
    public static bool SectorAllowed(Universe u, FactionId f, Sector sec)
    {
        if (sec.Owner != f) return false;
        if (u.WelleI is { } s && s.Seats.TryGetValue(f.Value, out var r) && r.LostSector == sec.Id.Value && r.LostTick > 0) return false;
        float limit = u.Rules.ContestedShare;
        foreach (var (g, share) in sec.Influence)
        {
            if (g == f || share <= limit) continue;
            if (u.IsPlayerFaction(g) || Wars.AtWar(u, f, g)) return false;
        }
        foreach (var e in u.Fights.Encounters)
            if (!e.Done && e.Cause == EncounterCause.Siege && e.Sector == sec.Id && SiegeTargets.Of(u, e) is { } t && u.FactionOf(t.Owner) == f) return false;
        return true;
    }

    /// <summary>Was die Kasse für einen Not-Sitz zahlt; null = sie kann ihn nicht tragen (zweiter und weiterer Not-Sitz: volle Kosten).</summary>
    public static float? Payment(Universe u, FactionId f, Actor actor, float cost)
    {
        bool first = u.WelleI is not { } s || !s.Seats.TryGetValue(f.Value, out var r) || r.Total == 0;
        if (first) return MathF.Min(cost * Math.Clamp(u.Rules.SeatRelocationFirstShare, 0f, 1f), MathF.Max(0f, actor.Treasury.Credits));
        return actor.Treasury.Credits >= cost ? cost : null;
    }

    public static void Record(Universe u, FactionId f)
    {
        var r = Rec(u, f);
        r.Last = u.Tick;
        r.Total++;
    }
}

/// <summary>
/// Welle I (2): eine besiegte KI-Fraktion (kein eigener Sektor, kein Sitz) eingliedern (<see cref="EconomyRules.AnnexDefeated"/>). Entscheidung: ihre
/// Wirtschaftsstationen gehen an den Spieler (sie wirtschaften nach den Regeln eigener Stationen: Unterhalt aus der Stationskasse, sonst aus der Spielerkasse;
/// Einnahme höchstens Unterhalt — keine Geldquelle); ihre Kasse und die Stationskassen verschwinden mit ihr (Senke), Behörden, Baustellen und Schiffe der
/// Fraktion verlassen die Welt über <see cref="Departures"/>. Die Fraktion bleibt als „aufgelöst“ im Verzeichnis (Beziehungen, alte Nachrichten, Hash
/// zeigen weiter auf eine gültige Fraktion), ist aber keine KI-Fraktion mehr (<see cref="Universe.IsNpcFaction"/>): keine Polizei, kein Sitz, keine Kriege.
/// </summary>
public static class Annexation
{
    public static bool OwnsSector(Universe u, FactionId f)
    {
        foreach (var s in u.Sectors.Values) if (s.Owner == f) return true;
        return false;
    }

    /// <summary>Besiegt = KI-Fraktion (Staat/Gilde, keine Banditen) ohne eigenen Sektor und ohne Sitz.</summary>
    public static bool Defeated(Universe u, FactionId f) =>
        u.IsNpcFaction(f) && u.Actors.TryGetValue(f, out var a) && a.Kind is ActorKind.State or ActorKind.Guild
        && !Bandits.IsEstablished(u, f) && !OwnsSector(u, f) && (u.Rules.AnnexWithForeignSeat || !SeatRelocation.HasSeat(u, f));   // Welle J (1): Sitz im fremden Sektor erlaubt

    static bool Economic(Universe u, Station st) =>
        !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government == GovernmentKind.None && !t.Hideout;

    public static List<Station> StationsOf(Universe u, FactionId f) =>
        u.StationsById().Where(st => st.Owner == (ActorId)f).ToList();

    public static float Price(Universe u, FactionId f)
    {
        float sum = 0f;
        foreach (var st in StationsOf(u, f))
            if (Economic(u, st) && u.StationTypes.TryGetValue(st.TypeKey, out var t)) sum += t.BuildCost;
        return MathF.Ceiling(u.Rules.AnnexBaseCost + u.Rules.AnnexStationShare * sum);
    }

    public static string? Issue(Universe u, FactionId f)
    {
        if (!u.Rules.AnnexDefeated) return "Eingliedern ist abgeschaltet.";
        if (u.PlayerFaction is null) return "Du bist keine eigene Fraktion.";
        if (!u.IsNpcFaction(f)) return "Keine KI-Fraktion.";
        if (!u.Actors.TryGetValue(f, out var a) || a.Kind is not (ActorKind.State or ActorKind.Guild) || Bandits.IsEstablished(u, f)) return "Diese Fraktion lässt sich nicht eingliedern.";
        if (OwnsSector(u, f)) return "Sie hält noch einen Sektor — erst besiegen.";
        // Welle J (1): ohne eigenen Sektor steht ein verbliebener Sitz zwangsläufig in einem fremden Sektor — mit AnnexWithForeignSeat eingliederbar
        if (!u.Rules.AnnexWithForeignSeat && SeatRelocation.HasSeat(u, f)) return "Sie hat noch einen Sitz.";
        float price = Price(u, f);
        if (u.PlayerWallet.Credits < price) return $"Ablöse {price:0} Cr fehlt.";
        return null;
    }

    public static string Preview(Universe u, FactionId f)
    {
        var list = StationsOf(u, f);
        int eco = list.Count(st => Economic(u, st));
        int ships = u.ShipsById().Count(s => s.Owner == (ActorId)f);
        return $"Ablöse {Price(u, f):0} Cr (Senke). {eco} Wirtschaftsstation{(eco == 1 ? "" : "en")} gehen an dich (Unterhalt aus ihrer Kasse, sonst aus deiner); "
            + $"{list.Count - eco} Behörden/Baustellen und {ships} Schiffe verlassen die Welt; Kasse, Kriege, Bündnisse und Aufträge enden."
            + (AiAnnexRules.RivalText(u, f) is { } rival ? " " + rival : "");   // Welle M (1): Konkurrenz einer KI-Fraktion
    }

    /// <summary>Gliedert ein (ohne Prüfung; vorher <see cref="Issue"/>). Liefert die Meldung.</summary>
    public static string Annex(Universe u, FactionId f)
    {
        var (name, price, moved, gone) = AnnexInto(u, f, null, Price(u, f));
        string msg = $"{name} eingegliedert ({price:0} Cr): {moved} Station{(moved == 1 ? "" : "en")} gehören jetzt dir, {gone} Schiffe verlassen die Welt." + AnnexAuthorityQ.Suffix(u);   // Welle Q (B6)
        u.Events.Publish(new FactionAnnexed(f, name, price, moved, gone, msg));
        return msg;
    }

    /// <summary>
    /// Gemeinsame Eingliederung (Welle I für den Spieler, Welle M für eine KI-Fraktion <paramref name="annexer"/>). Spieler: Ablöse aus der Spielerkasse,
    /// Stationskassen und Fraktionskasse verschwinden (Senke), Mitglieder werden frei, die übrigen KI-Fraktionen bekommen Groll (Welle K). KI: Ablöse aus der
    /// Kasse der Eingliedernden (Ereignis „annex“), Stationskassen bleiben bei den Stationen (Betriebskonto — kein neues Geld, ohne Kasse gingen sie pleite),
    /// die Fraktionskasse geht an die Eingliedernde, Mitglieder (Firmen) treten ihr bei; kein Groll. Behörden, Baustellen, Schiffe, Kriege, Bündnisse, Fehden,
    /// Aufträge usw. enden in beiden Fällen gleich.
    /// </summary>
    internal static (string Name, float Price, int Moved, int Gone) AnnexInto(Universe u, FactionId f, FactionId? annexer, float price,
        bool keepGovernment = false, float grievanceShare = 1f)
    {
        var actor = u.Actors[f];
        string name = u.Factions.TryGetValue(f, out var fac) ? fac.Name : actor.Name;
        Actor? aiActor = annexer is { } af ? u.Actors[af] : null;
        ActorId to = aiActor?.Id ?? u.PlayerActor;
        if (aiActor is null) u.PlayerWallet.Credits -= price;
        else
        {
            aiActor.Treasury.Credits -= price;
            u.Events.Publish(new TreasuryUpkeep(aiActor.Id, "annex", price, 0f));
        }
        // Aufträge dieser Fraktion enden ohne Strafe (Reservierung zurück, dann verschwindet die Kasse)
        foreach (var m in u.Missions.Where(m => m.State == MissionState.Active && m.Client == (ActorId)f).ToList()) MissionRules.Fail(u, m, "annexed", penalty: false);
        foreach (var w in u.Wars.Where(w => w.Involves(f)).ToList()) Wars.MakePeace(u, w, "annexed");
        foreach (var al in u.Alliances.Where(a => a.Involves(f)).ToList()) Alliances.Dissolve(u, al, "annexed");
        foreach (var fd in u.Feuds.Where(fd => fd.A == f || fd.B == f).ToList()) Feuds.End(u, fd, "annexed");
        u.Crises.Remove(f.Value);
        if (u.Protections.Any(p => p.Faction == f)) Protection.End(u, f, "annexed");
        if (u.CapitalOrders is { } co) foreach (var o in co.Orders.Where(o => o.Faction == f).ToList()) CapitalOrders.End(u, o, "annexed");
        int moved = 0;
        var sectors = new HashSet<SectorId>();
        // Welle O (B1): beim Vertragsanschluss gehen die Behörden in ihren eigenen Sektoren an den Spieler (vor dem Leeren des Gebiets bestimmt)
        // Welle P (B4a): mit AnnexKeepsAuthorities auch bei der gewöhnlichen Eingliederung — Behörden in Spielersektoren bleiben beim Spieler
        var ownSectors = AnnexAuthority.KeepSet(u, f, keepGovernment, aiActor is null);
        foreach (var st in StationsOf(u, f))
        {
            sectors.Add(st.Sector);
            if (ownSectors is not null && aiActor is null && TreatyAnnex.KeepsGovernment(u, st, ownSectors))
            {
                TreatyAnnex.TakeGovernment(u, st);
                moved++;
            }
            else if (Economic(u, st))
            {
                StationOwnership.Transfer(u, st, to, "annexed");   // Welle J (5): Besitzwechsel mit Ereignis
                if (aiActor is null) st.Credits = 0f;
                st.Condition?.Timers.Clear();
                moved++;
            }
            else Departures.RemoveStation(u, st, DepartureReason.Sold, "annexed");
        }
        int gone = 0;
        foreach (var s in u.ShipsById().Where(s => s.Owner == (ActorId)f).ToList()) { Departures.RemoveShip(u, s, DepartureReason.Sold, "annexed"); gone++; }
        foreach (var a in u.Actors.Values) if (a.Membership == f) a.Membership = a.Id == (ActorId)f ? null : annexer;   // Welle M: Firmen treten der KI bei, beim Spieler werden sie frei
        foreach (var a in u.Actors.Values) a.Wanted.Remove(f);
        if (aiActor is not null && actor.Treasury.Credits > 0f)
        {
            float left = actor.Treasury.Credits;
            aiActor.Treasury.Credits += left;
            u.Events.Publish(new TreasuryUpkeep(actor.Id, "annexed", left, 0f));
            u.Events.Publish(new TreasuryIncome(aiActor.Id, "annex_treasury", left));
        }
        actor.Treasury.Credits = 0f;
        if (u.WelleJ is { } wj) { wj.Grievance.Remove(f.Value); wj.LastRevenge.Remove(f.Value); }   // Welle J: kein Groll einer aufgelösten Fraktion
        if (aiActor is null) RevengeK.OnAnnexed(u, f, grievanceShare);   // Welle K (1): nur Spieler-Eingliederungen wecken Groll (Welle M)
        WelleIState.Of(u).Dissolved.Add(f.Value);
        if (u.Factions.TryGetValue(f, out var ff)) ff.Territory.Clear();
        foreach (var sid in sectors.OrderBy(s => s.Value)) if (u.Sectors.TryGetValue(sid, out var sec)) SectorControl.Update(u, sec);
        foreach (var sec in u.Sectors.Values) if (sec.Access.Against == f) { sec.Access.Against = null; }
        u.TouchStructure();
        u.TouchAccess();
        return (name, price, moved, gone);
    }
}

/// <summary>
/// Welle I (3): ein vom Spieler erobertes Hauptquartier in eine Sektor-Behörde umwidmen (<see cref="EconomyRules.HqConvert"/>). Befund Lauf P: das Schließen
/// des eroberten HQs nahm dem Spieler den Einfluss 6, die übrigen Stationen der Fraktion holten den Sektor zurück (Hephaistos dutzendfach hin und her). Die
/// Umwidmung hält den Sektor (Einfluss 4) mit dem Unterhalt einer Sektor-Behörde; die Unterhaltsregel eroberter HQs selbst bleibt unverändert.
/// </summary>
public static class HqConversion
{
    public static StationType? Target(Universe u) =>
        u.StationTypes.Values.Where(t => t.Government == GovernmentKind.SectorHq).OrderBy(t => t.Key, StringComparer.Ordinal).FirstOrDefault();

    public static float Cost(Universe u, StationType t) =>
        MathF.Ceiling(t.BuildCost * MathF.Max(0f, u.Rules.StationBuildCostFactor) * MathF.Max(0f, u.Rules.HqConvertCostShare));

    public static string? Issue(Universe u, StationId id)
    {
        if (!u.Rules.HqConvert) return "Umwidmen ist abgeschaltet.";
        if (!u.Stations.TryGetValue(id, out var st) || st.IsBuildSite || st.Owner != u.PlayerActor) return "Nicht deine Station.";
        if (StationProtection.KindOf(u, st) != GovernmentKind.Headquarters) return "Kein Hauptquartier.";
        if (Target(u) is not { } t) return "Kein Behördentyp in dieser Welt.";
        if (StationCombat.UnderSiege(u, id)) return "Wird gerade belagert.";
        float cost = Cost(u, t);
        if (u.PlayerWallet.Credits < cost) return $"{cost:0} Cr fehlen.";
        return null;
    }

    public static string Convert(Universe u, StationId id)
    {
        var old = u.Stations[id];
        var t = Target(u)!;
        float cost = Cost(u, t);
        u.PlayerWallet.Credits -= cost;
        string name = StationFactory.BuiltName(u, t, old.Sector, old.Id);
        var st = StationFactory.Create(u, old.Id, t, name, old.Sector, old.Position, old.Owner);
        st.Credits = old.Credits;
        st.Rotation = old.Rotation;
        st.Integrity = old.Integrity;
        st.BankruptcyProtected = old.BankruptcyProtected;
        st.Dormant = old.Dormant;
        u.ReplaceStation(st);
        u.Events.Publish(new StationBuilt(st.Id, st.Sector, t.Key));
        if (u.Sectors.TryGetValue(st.Sector, out var sec) && SectorControl.Update(u, sec)) u.TouchAccess();
        string msg = $"{old.Name} zu „{name}“ umgewidmet ({cost:0} Cr) — Einfluss {t.Influence:0.#}, Unterhalt einer Sektor-Behörde.";
        u.Events.Publish(new HqConverted(st.Id, st.Sector, cost, msg));
        return msg;
    }
}

/// <summary>Welle I (Nachtrag 4): Routen der KI-Streitkräfte mit dem echten Profil (<see cref="EconomyRules.WarshipsRespectLocks"/>), sonst physisch.</summary>
public static class WarshipLocks
{
    public static List<GateId>? Route(Universe u, Ship s, SectorId from, SectorId to) =>
        u.Rules.WarshipsRespectLocks ? u.CachedRoute(from, to, GateAccess.ProfileOf(u, s)) : u.CachedRoute(from, to);

    /// <summary>Sprünge (0 im selben Sektor, −1 unerreichbar).</summary>
    public static int Hops(Universe u, Ship s, SectorId from, SectorId to)
    {
        if (from == to) return 0;
        if (Route(u, s, from, to) is { } r) return r.Count;
        // KI springt: ein per Sprung erreichbares Ziel zählt mit seiner Sprungweite
        return from == s.Sector && AiJump.CanReach(u, s, to) ? Math.Max(1, SpaceSim.Core.Flight.JumpDrive.Hops(u, from, to)) : -1;
    }
}

/// <summary>Welle I (6): Fortschritt des Spielers im Krieg hält die Müdigkeit auf; kürzere Abklingzeit gegen Fraktionen im Spielergebiet.</summary>
public static class WarProgress
{
    /// <summary>Der Spieler macht in diesem Krieg Fortschritt: laufende Belagerung gegen die KI-Seite oder ein Verlust der KI-Seite in den letzten Ticks.</summary>
    public static bool Progressing(Universe u, War w)
    {
        if (!u.Rules.WarProgressHoldsWeariness || u.PlayerFaction is not { } me || !w.Involves(me)) return false;
        if (u.Tick - w.Since >= u.Rules.WarProgressMaxTicks) return false;
        if (w.ProgressTick > 0 && u.Tick - w.ProgressTick <= u.Rules.WarProgressTicks) return true;
        var ai = w.Other(me);
        foreach (var e in u.Fights.Encounters)
        {
            if (e.Done || e.Cause != EncounterCause.Siege || SiegeTargets.Of(u, e) is not { } t || u.FactionOf(t.Owner) != ai) continue;
            foreach (var p in e.Participants)
                if (p.Active && p.Side == 0 && u.Ships.TryGetValue(p.Ship, out var s) && s.Owner == u.PlayerActor) return true;
        }
        return false;
    }

    /// <summary>Verlust der KI-Seite in einem Krieg mit dem Spieler merken (aus <see cref="Wars.OnLoss"/>).</summary>
    public static void Note(Universe u, War w, FactionId loser)
    {
        if (!u.Rules.WarProgressHoldsWeariness || u.PlayerFaction is not { } me || !w.Involves(me) || loser == me) return;
        w.ProgressTick = u.Tick;
    }

    /// <summary>Hält <paramref name="f"/> noch einen Sektor im Spielergebiet (grenzt an einen Spielersektor oder ist vom Spieler umkämpft)?</summary>
    public static bool HoldsPlayerArea(Universe u, FactionId f)
    {
        if (u.PlayerFaction is not { } me) return false;
        foreach (var sec in u.Sectors.Values)
        {
            if (sec.Owner != f) continue;
            if (sec.Influence.TryGetValue(me, out var share) && share > u.Rules.ContestedShare) return true;
            foreach (var gid in sec.Gates)
                if (u.Gates.TryGetValue(gid, out var g) && u.Gates.TryGetValue(g.Target, out var far) && u.Sectors.TryGetValue(far.Sector, out var other) && other.Owner == me) return true;
        }
        return false;
    }

    /// <summary>Abklingzeit nach dem Frieden für eine neue Kriegserklärung des Spielers.</summary>
    public static int PeaceCooldown(Universe u, FactionId f) =>
        u.Rules.PlayerRewarCooldownTicks > 0 && HoldsPlayerArea(u, f) ? Math.Min(u.Rules.PeaceCooldownTicks, u.Rules.PlayerRewarCooldownTicks) : u.Rules.PeaceCooldownTicks;
}

/// <summary>
/// Welle I (7): Endspiel. Meilenstein „Supermacht“ (alle Sektoren) und Kaufangebot für NPC-Wirtschaftsstationen in eigenen Sektoren
/// (<see cref="EconomyRules.StationBuyOffers"/>): Preis = Baukosten × Faktor + Stationskasse + Lager zum Grundpreis, an die Kasse des Besitzers (keine
/// Geldquelle: die Kasse der Station gehört danach dem Spieler, ist aber im Preis bezahlt). Zustimmung: Beziehung des Besitzers ≥ Schwelle, besiegte
/// Fraktion, oder Besitzer ohne Fraktion.
/// </summary>
public static class StationBuy
{
    public static bool Candidate(Universe u, Station st)
    {
        if (st.IsBuildSite || st.Owner == u.PlayerActor || !u.StationTypes.TryGetValue(st.TypeKey, out var t)) return false;
        if (t.Government != GovernmentKind.None || t.Hideout || !u.Sectors.TryGetValue(st.Sector, out var sec) || u.PlayerFaction is not { } me || sec.Owner != me) return false;
        if (!u.Actors.TryGetValue(st.Owner, out var owner) || owner.Kind == ActorKind.Outlaw) return false;
        if (u.FactionOf(st.Owner) is { } f && Bandits.IsEstablished(u, f)) return false;
        return true;
    }

    public static IEnumerable<Station> Candidates(Universe u) => u.StationsById().Where(st => Candidate(u, st));

    public static float Price(Universe u, Station st)
    {
        float stock = 0f;
        foreach (var (g, e) in st.Market) if (e.Amount > 0f && u.Goods.TryGetValue(g, out var good)) stock += e.Amount * good.BasePrice;
        float build = u.StationTypes.TryGetValue(st.TypeKey, out var t) ? t.BuildCost : 0f;
        return MathF.Ceiling(build * MathF.Max(0f, u.Rules.StationBuyFactor) + MathF.Max(0f, st.Credits) + stock);
    }

    public static string? ConsentIssue(Universe u, Station st)
    {
        if (u.FactionOf(st.Owner) is { } f && u.IsNpcFaction(f))
        {
            if (Annexation.Defeated(u, f)) return null;
            if (Wars.AtWar(u, f, u.PlayerFaction!.Value)) return "Im Krieg — kein Verkauf.";
            float rel = Relations.Effective(u, f, u.PlayerActor);
            return rel >= u.Rules.StationBuyMinRelation ? null : $"Besitzer will nicht verkaufen (Beziehung {rel:0.00}, nötig {u.Rules.StationBuyMinRelation:0.00}).";
        }
        return null;
    }

    public static string? Issue(Universe u, StationId id)
    {
        if (!u.Rules.StationBuyOffers) return "Stationskauf ist abgeschaltet.";
        if (!u.Stations.TryGetValue(id, out var st) || !Candidate(u, st)) return "Diese Station steht nicht zum Kauf (nur NPC-Wirtschaftsstationen in deinen Sektoren).";
        if (StationCombat.UnderSiege(u, id)) return "Wird gerade belagert.";
        if (ConsentIssue(u, st) is { } c) return c;
        float price = Price(u, st);
        if (u.PlayerWallet.Credits < price) return $"{price:0} Cr fehlen.";
        return null;
    }

    public static string Buy(Universe u, StationId id)
    {
        var st = u.Stations[id];
        float price = Price(u, st);
        var seller = st.Owner;
        u.PlayerWallet.Credits -= price;
        if (u.Actors.TryGetValue(seller, out var a))
        {
            a.Treasury.Credits += price;
            u.Events.Publish(new TreasuryIncome(seller, "station_sale", price));
        }
        StationOwnership.Transfer(u, st, u.PlayerActor, "bought");   // Welle J (5): Besitzwechsel mit Ereignis
        st.Condition?.Timers.Clear();
        foreach (var s in u.ShipsById())
            if (s.HomeBase == st.Id && s.Owner != u.PlayerActor)
                s.HomeBase = u.FactionOf(s) is { } sf ? SecuritySystem.HomeBaseFor(u, sf, st.Sector)?.Id ?? default : default;
        if (u.Sectors.TryGetValue(st.Sector, out var sec) && SectorControl.Update(u, sec)) u.TouchAccess();
        u.TouchStructure();
        string msg = $"{st.Name} gekauft ({price:0} Cr an {u.ActorName(seller)}).";
        u.Events.Publish(new StationBought(st.Id, seller, price, msg));
        return msg;
    }
}

/// <summary>Welle I: Meilenstein „Supermacht“ (Politik-Modul, Intervall 100). Ohne Regel/Spielerfraktion nichts.</summary>
public sealed class WelleISystem : ISimSystem
{
    public const int Interval = 100;

    public void Step(Universe u, int dt)
    {
        if (!u.Rules.SuperpowerGoal || u.PlayerFaction is not { } me || u.Sectors.Count == 0) return;
        if (u.WelleI is { SuperpowerTick: > 0 }) return;
        foreach (var s in u.Sectors.Values) if (s.Owner != me) return;
        WelleIState.Of(u).SuperpowerTick = Math.Max(1, u.Tick);
        u.Events.Publish(new SuperpowerReached(u.Sectors.Count, $"Supermacht: alle {u.Sectors.Count} Sektoren gehören dir."));
    }

    /// <summary>Spielzeit seit dem Meilenstein (h:mm).</summary>
    public static string Since(Universe u, long tick) { long sec = Math.Max(0, u.Tick - tick) / 4; return $"{sec / 3600}:{sec / 60 % 60:00} h"; }

    public static int OwnSectors(Universe u) => u.PlayerFaction is { } me ? u.Sectors.Values.Count(s => s.Owner == me) : 0;
}

/// <summary>Welle I: Speichern/Laden/Hash (additiv, v17 bleibt).</summary>
public sealed class WelleISave
{
    public List<long[]>? Seats { get; set; }   // [Fraktion, Last, Total, LostSector, LostTick]
    public List<int>? Dissolved { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public long SuperpowerTick { get; set; }
}

public static class WelleICodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleI is not { } c) return;
        s.WelleI = new WelleISave
        {
            Seats = c.Seats.Count > 0 ? c.Seats.Select(kv => new[] { kv.Key, kv.Value.Last, kv.Value.Total, kv.Value.LostSector, kv.Value.LostTick }).ToList() : null,
            Dissolved = c.Dissolved.Count > 0 ? c.Dissolved.ToList() : null,
            SuperpowerTick = c.SuperpowerTick,
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleI is not { } w) return;
        var c = new WelleIState { SuperpowerTick = w.SuperpowerTick };
        if (w.Seats is { } list) foreach (var d in list) if (d.Length >= 5) c.Seats[(int)d[0]] = new SeatRelocationRecord { Last = d[1], Total = (int)d[2], LostSector = (int)d[3], LostTick = d[4] };
        if (w.Dissolved is { } dl) foreach (var f in dl) c.Dissolved.Add(f);
        u.WelleI = c;
    }

    /// <summary>Not-Sitze und Auflösungen gehören zur Welt (immer, wenn vorhanden); der Meilenstein nur zur Spielerpolitik.</summary>
    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix)
    {
        if (u.WelleI is not { } c) return;
        if (c.Seats.Count > 0 || c.Dissolved.Count > 0) mix(0x1E11u);
        foreach (var (k, r) in c.Seats) { mix((ulong)k); mix((ulong)r.Last); mix((ulong)r.Total); mix((ulong)r.LostSector); mix((ulong)r.LostTick); }
        foreach (var f in c.Dissolved) mix((ulong)f + 0x1E12u);
        if (includePlayerPolitics && c.SuperpowerTick > 0) mix((ulong)c.SuperpowerTick + 0x1E13u);
    }
}
