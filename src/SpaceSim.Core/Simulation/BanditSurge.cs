using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>Banditenwelle: Fondsbewegung (Diagnose; Kassenbewegungen laufen zusätzlich über TreasuryIncome/Upkeep).</summary>
public sealed record BanditFundChanged(ActorId Bandit, float Delta, string Purpose, float Balance) : SimEvent;
/// <summary>Banditenwelle: eine Bande hat in einem Sektor gebaut; <paramref name="Taken"/> = der Sektor gehört ihr jetzt.</summary>
public sealed record BanditExpanded(ActorId Bandit, SectorId Sector, StationId Station, bool Taken, string Text) : SimEvent;
/// <summary>Banditenwelle: <paramref name="Absorbed"/> ist in <paramref name="Absorber"/> aufgegangen.</summary>
public sealed record BanditsMerged(ActorId Absorber, ActorId Absorbed, int Stations, int Ships, float Money, string Text) : SimEvent;
/// <summary>Banditenwelle: Raubzug (Belagerung) gegen eine Station eines Reichs oder des Spielers.</summary>
public sealed record BanditCampaignStarted(ActorId Bandit, StationId Station, SectorId Sector, ActorId TargetOwner, int Ships, string Text) : SimEvent;
/// <summary>Banditenwelle: eine KI-Fraktion schickt ein Strafschiff gegen die Bande.</summary>
public sealed record BanditCounterStrike(FactionId Faction, ActorId Bandit, ShipId Ship, string Text) : SimEvent;

/// <summary>Laufender Raubzug einer Bande.</summary>
public sealed class BanditCampaign
{
    public int Target;
    public long Since;
    public List<int> Ships = new();
    /// <summary>Eroberung: Zielsektor (0 = gewöhnlicher Raubzug) und die Fraktion, der er gehörte.</summary>
    public int Sector;
    public int Faction;
}

/// <summary>Eroberter Sektor: frühere Fraktion, Bande, Tick.</summary>
public sealed class ConqueredSector
{
    public int Faction;
    public int Bandit;
    public long Since;
}

/// <summary>Zustand der Banditenwelle (gespeichert additiv, gehasht nur wenn vorhanden).</summary>
public sealed class BanditSurgeState
{
    public SortedDictionary<int, float> Fund { get; } = new();
    /// <summary>Aufgegangene Akteure (kleine Gruppen und Banditenfraktionen).</summary>
    public SortedSet<int> Merged { get; } = new();
    public SortedDictionary<int, long> LastExpand { get; } = new();
    public SortedDictionary<int, long> LastSiege { get; } = new();
    public long LastMerge;
    public SortedDictionary<int, BanditCampaign> Campaigns { get; } = new();
    /// <summary>KI-Fraktion → Tick des letzten Raubzugs gegen sie; dazu die Bande.</summary>
    public SortedDictionary<int, long> Besieged { get; } = new();
    public SortedDictionary<int, int> BesiegedBy { get; } = new();
    /// <summary>KI-Fraktion → Raubzüge gegen sie (seit dem letzten Ende ihrer Strafexpedition) und bereits gekaufte Strafschiffe (kein Kauf-Abbau-Kreislauf).</summary>
    public SortedDictionary<int, int> BesiegedCount { get; } = new();
    public SortedDictionary<int, int> CounterBought { get; } = new();
    /// <summary>Sektor → Bauten der Wellen-Ausdehnung dort (gegen endloses Nachbauen in einem Sektor, den die Reiche immer wieder räumen).</summary>
    public SortedDictionary<int, int> Built { get; } = new();
    /// <summary>Strafschiffe der Reiche (Schiff-Ids).</summary>
    public SortedSet<int> Punitive { get; } = new();
    /// <summary>Eroberung: Sektor → (frühere Fraktion, Tick); von der Bande übernommene Station → frühere Fraktion; Bande → letzter Eroberungszug;
    /// Sektor → gesperrt bis (kein Hin-und-her); Fraktion → letzter Ersatzkauf eines Strafschiffs zur Rückeroberung.</summary>
    public SortedDictionary<int, ConqueredSector> Conquered { get; } = new();
    public SortedDictionary<int, int> Captured { get; } = new();
    public SortedDictionary<int, long> LastConquest { get; } = new();
    public SortedDictionary<int, long> ConquestBlocked { get; } = new();
    public SortedDictionary<int, long> RetakeBuy { get; } = new();

    public static BanditSurgeState Of(Universe u) => u.BanditSurge ??= new BanditSurgeState();

    public bool IsEmpty => Fund.Count == 0 && Merged.Count == 0 && LastExpand.Count == 0 && LastSiege.Count == 0 && LastMerge == 0
                           && Campaigns.Count == 0 && Besieged.Count == 0 && Punitive.Count == 0 && BesiegedCount.Count == 0 && CounterBought.Count == 0 && Built.Count == 0
                           && Conquered.Count == 0 && Captured.Count == 0 && LastConquest.Count == 0 && ConquestBlocked.Count == 0 && RetakeBuy.Count == 0;
}

/// <summary>
/// Banditenwelle (docs/BANDITEN.md „Banditenwelle“). Reine Regeln und Schreibpunkte; ohne <see cref="EconomyRules.BanditSurgeActive"/> liefern alle
/// Abfragen die Werte von Punkt 17 (kein Fonds, keine Zusatzschiffe, keine Raubzüge) — die Welt rechnet dann bitgleich wie vorher. Kein Zufall, Id-Reihenfolge.
/// </summary>
public static class BanditSurge
{
    /// <summary>
    /// Stufen für den Zufallsuniversum-Generator und das Balance-Werkzeug: 0 = normal (aus), 1 = stark, 2 = entfesselt. Setzt nur Regeln der Welle;
    /// alles andere (Punkt 17, Welle G) bleibt wie in der Weltdatei.
    /// </summary>
    public static void ApplyLevel(EconomyRules rules, int level)
    {
        level = Math.Clamp(level, 0, 2);
        rules.BanditSurgeLevel = level;
        rules.BanditSurgeActive = level > 0;
        if (level == 0) { rules.BanditConquest = false; return; }
        bool two = level == 2;
        rules.BanditFundShare = two ? 0.8f : 0.5f;
        rules.BanditFundKeep = two ? 8000f : 15000f;
        rules.BanditFundCap = two ? 600000f : 200000f;
        rules.BanditTributeShare = two ? 0.5f : 0.25f;
        rules.BanditPlunderShare = two ? 1f : 0.5f;
        rules.BanditSurgeMaxSectors = two ? 7 : 3;
        rules.BanditSurgeAfterTicks = two ? 6000 : 20000;
        rules.BanditSurgeExpandTicks = two ? 3000 : 10000;
        rules.BanditSurgeExpandCostFactor = two ? 1.5f : 2f;
        rules.BanditSurgeExpandJumps = 2;
        rules.BanditSurgeWeakJumps = two ? 2 : 1;
        rules.BanditSurgeWeakInfluence = two ? 8f : 3f;
        rules.BanditSurgeStationsPerSector = two ? 4 : 3;
        rules.BanditSurgeBuildSeats = two;
        rules.BanditSurgeWarshipsMax = two ? 9 : 5;
        rules.BanditSurgeWealthPerWarship = two ? 20000f : 40000f;
        rules.BanditSurgeHeavyModel = "bastion";
        rules.BanditSurgeUpkeepFactor = two ? 0.4f : 0.7f;
        rules.BanditSurgeHeavyWealth = two ? 50000f : 120000f;
        rules.BanditSurgeRaiderUnitsMax = two ? 5f : 2f;
        rules.BanditSurgeRaiderWealthPer = two ? 25000f : 50000f;
        rules.BanditSurgeSiegeTicks = two ? 5000 : 12000;
        rules.BanditSurgeSiegeMinShips = two ? 3 : 2;
        rules.BanditSurgeSiegeShips = two ? 5 : 3;
        rules.BanditSurgeSiegeJumps = two ? 2 : 1;
        rules.BanditSurgeSiegeMaxTicks = two ? 8000 : 6000;
        rules.BanditSurgeSiegePlayer = true;
        rules.BanditSurgeSiegeGovernment = two;
        rules.BanditSurgeCounterStrike = true;
        rules.BanditSurgeCounterShips = two ? 3 : 2;
        rules.BanditSurgeCounterTicks = 20000;
        rules.BanditSurgeCounterSieges = two ? 1 : 2;
        rules.BanditSurgeHomeGuard = 1;
        rules.BanditSurgeMerge = true;
        rules.BanditSurgeMergeAfterTicks = two ? 10000 : 30000;
        rules.BanditSurgeMergeCooldownTicks = two ? 15000 : 30000;
        rules.BanditSurgeMergeJumps = two ? 1 : 0;
        rules.BanditSurgeMergeRatio = 1.5f;
        // Eroberung (docs/BANDITEN.md „Eroberung“): Stufe 1 gelegentlich, Stufe 2 oft und weiter
        rules.BanditConquest = true;
        rules.BanditConquestAfterTicks = two ? 12000 : 40000;
        rules.BanditConquestCooldownTicks = two ? 15000 : 40000;
        rules.BanditConquestJumps = two ? 2 : 1;
        rules.BanditConquestMaxWeight = two ? 24f : 18f;
        rules.BanditConquestFleet = two ? 8 : 6;
        rules.BanditConquestPowerRatio = two ? 2.5f : 3f;
        rules.BanditConquestSaveTicks = two ? 20000 : 30000;
        rules.BanditConquestMinShips = 3;
        rules.BanditConquestShips = two ? 6 : 5;
        rules.BanditConquestMaxTicks = two ? 20000 : 12000;
        rules.BanditConquestPlayer = true;
        rules.BanditConquestLastSector = false;
        rules.BanditConquestRetryTicks = two ? 20000 : 40000;
        rules.BanditConquestRetake = true;
        rules.BanditConquestRetakeBuyTicks = two ? 4000 : 6000;
        rules.BanditConquestRebuildAuthority = true;
    }

    public static bool Active(Universe u) => u.Rules.BanditSurgeActive && u.Rules.BanditFactions;

    /// <summary>Ist der Akteur in einer Bande aufgegangen?</summary>
    public static bool IsMerged(Universe u, ActorId id) => u.BanditSurge is { } s && s.Merged.Count > 0 && s.Merged.Contains(id.Value);

    public static float Fund(Universe u, ActorId id) => u.BanditSurge is { } s && s.Fund.TryGetValue(id.Value, out var f) ? f : 0f;

    /// <summary>Vermögen = Kasse + Fonds (ohne Welle: die Kasse, exakt wie vorher).</summary>
    public static float Wealth(Universe u, Actor a) => a.Treasury.Credits + Fund(u, a.Id);

    /// <summary>
    /// Bezahlt <paramref name="cost"/> zuerst aus dem Fonds, den Rest aus der Kasse. Liefert den Kassenteil (für das TreasuryUpkeep-Ereignis).
    /// Ohne Fonds: Kasse −= cost, Rückgabe cost (bitgleich wie vorher).
    /// </summary>
    public static float Pay(Universe u, Actor a, float cost, string purpose)
    {
        float fromFund = 0f;
        if (u.BanditSurge is { } s && s.Fund.TryGetValue(a.Id.Value, out var f) && f > 0f)
        {
            fromFund = MathF.Min(f, cost);
            s.Fund[a.Id.Value] = f - fromFund;
            u.Events.Publish(new BanditFundChanged(a.Id, -fromFund, purpose, f - fromFund));
        }
        float fromTreasury = cost - fromFund;
        a.Treasury.Credits -= fromTreasury;
        return fromTreasury;
    }

    internal static void AddFund(Universe u, ActorId id, float amount, string purpose)
    {
        if (amount <= 0f) return;
        var s = BanditSurgeState.Of(u);
        float v = s.Fund.GetValueOrDefault(id.Value) + amount;
        s.Fund[id.Value] = v;
        u.Events.Publish(new BanditFundChanged(id, amount, purpose, v));
    }

    /// <summary>Zusätzliche Kriegsschiffe über <see cref="EconomyRules.BanditWarships"/> (0 ohne Welle).</summary>
    public static int ExtraWarships(Universe u, Actor a)
    {
        var r = u.Rules;
        if (!Active(u) || r.BanditSurgeWealthPerWarship <= 0f) return 0;
        int extra = (int)MathF.Floor(MathF.Max(0f, Wealth(u, a)) / r.BanditSurgeWealthPerWarship);
        return Math.Clamp(extra, 0, Math.Max(0, r.BanditSurgeWarshipsMax - r.BanditWarships));
    }

    /// <summary>Faktor auf den Schutzflotten-Unterhalt (ohne Welle genau 1).</summary>
    public static float UpkeepFactor(Universe u) => Active(u) ? MathF.Max(0f, u.Rules.BanditSurgeUpkeepFactor) : 1f;

    /// <summary>Modell des nächsten Schutzschiffs (ohne Welle <see cref="EconomyRules.BanditWarshipModel"/>).</summary>
    public static string WarshipModel(Universe u, Actor a)
    {
        var r = u.Rules;
        if (Active(u) && r.BanditSurgeHeavyModel.Length > 0 && Wealth(u, a) >= r.BanditSurgeHeavyWealth && u.ShipModels.ContainsKey(r.BanditSurgeHeavyModel))
            return r.BanditSurgeHeavyModel;
        // Eroberung: beim Sparen das schwere Modell, sobald es bezahlbar ist (Stationen der Behörden sind gepanzert — leichte Schiffe kratzen kaum)
        // (auch wenn noch nicht bezahlbar: dann wartet der Kauf, statt Geld in leichte Schiffe zu stecken, die vor den Behörden nur fallen)
        if (Active(u) && r.BanditSurgeHeavyModel.Length > 0 && u.ShipModels.ContainsKey(r.BanditSurgeHeavyModel) && BanditConquest.Saving(u, a))
            return r.BanditSurgeHeavyModel;
        return r.BanditWarshipModel;
    }

    /// <summary>Zusätzliche Kaper-Kapazitätseinheiten (0 ohne Welle).</summary>
    public static float ExtraRaiderUnits(Universe u, Actor a)
    {
        var r = u.Rules;
        if (!Active(u) || r.BanditSurgeRaiderWealthPer <= 0f) return 0f;
        return MathF.Min(r.BanditSurgeRaiderUnitsMax, MathF.Floor(MathF.Max(0f, Wealth(u, a)) / r.BanditSurgeRaiderWealthPer));
    }

    /// <summary>Gehört das Schiff zu einem laufenden Raubzug (die Verwaltung der Schutzflotte lässt es dann in Ruhe)?</summary>
    public static bool OnCampaign(Universe u, Ship s)
    {
        if (u.BanditSurge is not { Campaigns.Count: > 0 } st) return false;
        foreach (var c in st.Campaigns.Values) if (c.Ships.Contains(s.Id.Value)) return true;
        return false;
    }

    public static bool IsPunitive(Universe u, Ship s) => u.BanditSurge is { Punitive.Count: > 0 } st && st.Punitive.Contains(s.Id.Value);

    /// <summary>Darf das Schiff diese Station angreifen (Raubzug einer Bande oder Strafschiff gegen eine Bande)? Ergänzt <see cref="AssaultExecutor.StillTarget(Universe, Ship, Station)"/>.</summary>
    public static bool AssaultAllowed(Universe u, Ship ship, Station st)
    {
        if (!Active(u) || st.IsBuildSite || StationCombat.IsDown(u, st)) return false;
        if (IsPunitive(u, ship)) return Bandits.IsEstablished(u, st.Owner);
        return Bandits.IsEstablished(u, ship.Owner) && IsPrey(u, st);
    }

    /// <summary>Beute eines Raubzugs: Station einer kriegsfähigen KI-Fraktion (Staat/Gilde) oder des Spielers.</summary>
    public static bool IsPrey(Universe u, Station st)
    {
        if (u.PlayerFaction is { } pf && u.FactionOf(st) == pf) return u.Rules.BanditSurgeSiegePlayer;
        if (st.Owner == u.PlayerActor) return u.Rules.BanditSurgeSiegePlayer;
        return u.FactionOf(st) is { } f && Wars.CanWage(u, f);
    }

    /// <summary>Plünderung: zerstört eine Bande eine Station, wandert ein Anteil ihrer Kasse in den Fonds (vor dem Abgang aufgerufen).</summary>
    public static void Plunder(Universe u, Station st, ActorId attacker)
    {
        if (!Active(u) || u.Rules.BanditPlunderShare <= 0f || st.Credits <= 0f) return;
        var bandit = Bandits.IsEstablished(u, attacker) ? attacker
            : u.FactionOf(attacker) is { } fa && Bandits.IsEstablished(u, fa) ? new ActorId(fa.Value) : default;
        if (bandit.Value == 0) return;
        float take = st.Credits * MathF.Min(1f, u.Rules.BanditPlunderShare);
        st.Credits -= take;
        AddFund(u, bandit, take, "plunder");
    }

    /// <summary>Sektoren der Bande (Id-Reihenfolge).</summary>
    public static List<Sector> SectorsOf(Universe u, ActorId id) => u.Sectors.Values.Where(s => s.Owner.Value == id.Value).OrderBy(s => s.Id.Value).ToList();

    /// <summary>Sprünge (Breitensuche über physisch offene Tore) von einer Menge Startsektoren, höchstens <paramref name="max"/>.</summary>
    public static Dictionary<SectorId, int> Hops(Universe u, IEnumerable<SectorId> from, int max)
    {
        var d = new Dictionary<SectorId, int>();
        var q = new Queue<SectorId>();
        foreach (var f in from) if (d.TryAdd(f, 0)) q.Enqueue(f);
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            int h = d[c];
            if (h >= max || !u.Sectors.TryGetValue(c, out var sec)) continue;
            foreach (var gid in sec.Gates)
                if (u.Gates.TryGetValue(gid, out var g) && g.Open && u.Gates.TryGetValue(g.Target, out var t) && d.TryAdd(t.Sector, h + 1)) q.Enqueue(t.Sector);
        }
        return d;
    }

    /// <summary>Einflussgewicht der Fraktion im Sektor (Anteil × Summe).</summary>
    public static float OwnerWeight(Universe u, Sector s, FactionId f)
    {
        var inf = SectorControl.Compute(u, s);
        return inf.Shares.GetValueOrDefault(f) * inf.Total;
    }

    /// <summary>Anzeigezusatz der Fraktionszeile: „Fonds … · n Sektoren“ (leer ohne Welle).</summary>
    public static string Line(Universe u, ActorId id)
    {
        if (!Active(u)) return "";
        int n = u.Sectors.Values.Count(s => s.Owner.Value == id.Value);
        string raid = u.BanditSurge is { } st && st.Campaigns.TryGetValue(id.Value, out var c) && c.Sector == 0 && u.Stations.TryGetValue(new StationId(c.Target), out var t) ? $" · Raubzug gegen {t.Name}" : "";
        return $" · Fonds {Fund(u, id):0} Cr · {n} Sektor{(n == 1 ? "" : "en")}{raid}" + BanditConquest.Line(u, id);
    }

    // ───────────────────────── Schritt ─────────────────────────

    public static void Step(Universe u, int dt)
    {
        if (!Active(u)) return;
        var bandits = u.Actors.Values.Where(a => a.Kind == ActorKind.Outlaw && Bandits.IsEstablished(u, a.Id)).OrderBy(a => a.Id.Value).ToList();
        foreach (var a in bandits)
        {
            FundIntake(u, a);
            Tribute(u, a);
            if (Bandits.Seat(u, a.Id) is null) continue;   // sitzlos: kein Raubzug, kein Ausbau (Welle G baut wieder auf)
            StepCampaign(u, a);
            Expand(u, a);
        }
        Merge(u);
        BanditConquest.Housekeeping(u);   // Eroberung: Rückeroberungen erkennen, Behörde neu bauen, Strafexpedition wach halten
        CounterStrike(u, dt);
    }

    static void FundIntake(Universe u, Actor a)
    {
        var r = u.Rules;
        float room = r.BanditFundCap - Fund(u, a.Id);
        float excess = a.Treasury.Credits - r.BanditFundKeep;
        if (room <= 0f || excess <= 0f || r.BanditFundShare <= 0f) return;
        float move = MathF.Min(room, excess * MathF.Min(1f, r.BanditFundShare));
        if (move < 1f) return;
        a.Treasury.Credits -= move;
        u.Events.Publish(new TreasuryUpkeep(a.Id, "bandit_fund", move, 0f));
        AddFund(u, a.Id, move, "treasury");
    }

    static void Tribute(Universe u, Actor bandit)
    {
        var r = u.Rules;
        if (r.BanditTributeShare <= 0f) return;
        var own = SectorsOf(u, bandit.Id).Select(s => s.Id).ToList();
        if (own.Count == 0) return;
        var near = Hops(u, own, 1);
        foreach (var g in SmallGroups(u))
        {
            if (Hideout(u, g) is not { } h || !near.ContainsKey(h.Sector)) continue;
            float excess = g.Treasury.Credits - 2000f;
            if (excess <= 0f) continue;
            float take = MathF.Min(r.BanditFundCap - Fund(u, bandit.Id), excess * MathF.Min(1f, r.BanditTributeShare));
            if (take < 1f) continue;
            g.Treasury.Credits -= take;
            u.Events.Publish(new TreasuryUpkeep(g.Id, "bandit_tribute", take, 0f));
            AddFund(u, bandit.Id, take, "tribute");
        }
    }

    static IEnumerable<Actor> SmallGroups(Universe u) =>
        u.Actors.Values.Where(a => a.Kind == ActorKind.Outlaw && !Bandits.IsEstablished(u, a.Id) && !u.Factions.ContainsKey(new FactionId(a.Id.Value)) && !IsMerged(u, a.Id))
            .OrderBy(a => a.Id.Value);

    static Station? Hideout(Universe u, Actor a) => u.StationsById().FirstOrDefault(st => st.Owner == a.Id && StationProtection.IsHideout(u, st));

    public static bool Ready(Universe u, Ship s) =>
        u.Ships.ContainsKey(s.Id) && !u.Fights.IsEngaged(s.Id) && !s.Emergency && s.Command is not ReturnCommand && s.Hull >= 0.7f * s.MaxHull && !NavySystem.NeedsBase(u, s);

    // ── Raubzug ──
    static void StepCampaign(Universe u, Actor a)
    {
        var r = u.Rules;
        var state = BanditSurgeState.Of(u);
        if (state.Campaigns.TryGetValue(a.Id.Value, out var c))
        {
            if (c.Sector != 0) { BanditConquest.StepCampaign(u, a, c); return; }   // Eroberungszug
            bool targetOk = u.Stations.TryGetValue(new StationId(c.Target), out var t) && !t.IsBuildSite && !StationCombat.IsDown(u, t) && IsPrey(u, t);
            c.Ships.RemoveAll(id => !u.Ships.TryGetValue(new ShipId(id), out var s) || s.Owner != a.Id || NavySystem.NeedsBase(u, s));
            if (!targetOk || c.Ships.Count == 0 || u.Tick - c.Since >= r.BanditSurgeSiegeMaxTicks)
            {
                foreach (var id in c.Ships)
                    if (u.Ships.TryGetValue(new ShipId(id), out var s) && s.Command is AssaultCommand && !u.Fights.IsEngaged(s.Id)) Commands.Cancel(u, s, "Raubzug beendet");
                state.Campaigns.Remove(a.Id.Value);
                return;
            }
            if (u.FactionOf(t!) is { } tf && u.IsNpcFaction(tf)) { state.Besieged[tf.Value] = u.Tick; state.BesiegedBy[tf.Value] = a.Id.Value; }
            foreach (var id in c.Ships)
            {
                var s = u.Ships[new ShipId(id)];
                if (u.Fights.IsEngaged(s.Id) || s.Emergency) continue;
                if (s.Command is AssaultCommand ac && ac.Station == t!.Id) continue;
                Commands.Give(u, s, new AssaultCommand(t!.Sector, t.Id), out _, ignoreCapacity: true);
            }
            return;
        }
        if (BanditConquest.TryStart(u, a)) return;   // Eroberung geht dem Raubzug vor (ohne Regel nichts)
        if (BanditConquest.Saving(u, a)) return;   // Kriegskasse: kein Raubzug, solange für eine Eroberung gespart wird
        if (u.Tick < r.BanditSurgeAfterTicks || u.Tick - state.LastSiege.GetValueOrDefault(a.Id.Value, long.MinValue / 2) < r.BanditSurgeSiegeTicks) return;
        var ready = u.ShipsById().Where(s => Wars.IsWarship(s) && s.Owner == a.Id && Ready(u, s)).ToList();
        if (ready.Count < Math.Max(1, r.BanditSurgeSiegeMinShips)) return;
        if (PickPrey(u, a, ready[0]) is not { } prey) return;
        if (ready.Count - Math.Max(0, r.BanditSurgeHomeGuard) < Math.Max(1, r.BanditSurgeSiegeMinShips)) return;   // eine Wache bleibt am Sitz
        var team = ready.Take(Math.Min(Math.Max(1, r.BanditSurgeSiegeShips), ready.Count - Math.Max(0, r.BanditSurgeHomeGuard))).ToList();
        var camp = new BanditCampaign { Target = prey.Id.Value, Since = u.Tick };
        foreach (var s in team)
            if (Commands.Give(u, s, new AssaultCommand(prey.Sector, prey.Id), out _, ignoreCapacity: true)) camp.Ships.Add(s.Id.Value);
        if (camp.Ships.Count == 0) return;
        state.Campaigns[a.Id.Value] = camp;
        state.LastSiege[a.Id.Value] = u.Tick;
        if (u.FactionOf(prey) is { } pf && u.IsNpcFaction(pf))
        {
            state.Besieged[pf.Value] = u.Tick;
            state.BesiegedBy[pf.Value] = a.Id.Value;
            state.BesiegedCount[pf.Value] = state.BesiegedCount.GetValueOrDefault(pf.Value) + 1;
        }
        string where = u.Sectors.TryGetValue(prey.Sector, out var sec) ? sec.Name : "?";
        u.Events.Publish(new BanditCampaignStarted(a.Id, prey.Id, prey.Sector, prey.Owner, camp.Ships.Count,
            $"{u.ActorName(a.Id)} zieht mit {camp.Ships.Count} Kriegsschiffen gegen {prey.Name} in {where}."));
    }

    /// <summary>Schwächstes erreichbares Ziel in Reichweite des Bandengebiets (Hülle + Schild + Geschütze + Verteidiger), dann Id.</summary>
    public static Station? PickPrey(Universe u, Actor a, Ship probe)
    {
        var r = u.Rules;
        var own = SectorsOf(u, a.Id).Select(s => s.Id).ToList();
        if (own.Count == 0) return null;
        var near = Hops(u, own, Math.Max(0, r.BanditSurgeSiegeJumps));
        Station? best = null;
        float bestScore = float.MaxValue;
        foreach (var st in u.StationsById())
        {
            if (!near.ContainsKey(st.Sector) || st.IsBuildSite || StationCombat.IsDown(u, st) || !IsPrey(u, st)) continue;
            if (StationProtection.IsHideout(u, st) || SiegeTargets.SiegeOf(u, SiegeRef.Of(st.Id)) is not null) continue;
            var kind = StationProtection.KindOf(u, st);
            if (kind is GovernmentKind.Headquarters or GovernmentKind.Outpost or GovernmentKind.Research or GovernmentKind.Office) continue;   // Hauptquartiere zu stark, Kleinstationen und Büros ohne Beute
            if (kind != GovernmentKind.None && !r.BanditSurgeSiegeGovernment) continue;
            if (!OrderMove.Reachable(u, probe, st.Sector)) continue;
            var def = StationCombat.DefenseOf(u, st);
            float score = StationCombat.MaxHull(u, st) + StationCombat.MaxShield(u, st) + (def?.Guns.Count ?? 0) * 300f;
            // Schwerpunkt: der Sektor mit dem schwächsten Besitzer zuerst (Raubzüge weichen ihn auf, danach baut die Bande sich hinein)
            if (u.Sectors.TryGetValue(st.Sector, out var ps) && ps.Owner.Value != 0) score += 400f * OwnerWeight(u, ps, ps.Owner);
            if (u.FactionOf(st) is { } f && u.Sectors.TryGetValue(st.Sector, out var sec))
                foreach (var sid in u.Tracker.ParkedIn(sec.Id))
                    if (u.Ships.TryGetValue(sid, out var s) && (s.Role == ShipRole.Police || Wars.IsWarship(s)) && u.FactionOf(s) == f) score += 1500f;
            if (score < bestScore) { bestScore = score; best = st; }
        }
        return best;
    }

    // ── Ausdehnung ──
    static void Expand(Universe u, Actor a)
    {
        var r = u.Rules;
        var state = BanditSurgeState.Of(u);
        if (u.Tick < r.BanditSurgeAfterTicks || u.Tick - state.LastExpand.GetValueOrDefault(a.Id.Value, long.MinValue / 2) < r.BanditSurgeExpandTicks) return;
        var ownSectors = SectorsOf(u, a.Id);
        if (ownSectors.Count == 0) return;
        var hops = Hops(u, ownSectors.Select(s => s.Id), Math.Max(r.BanditSurgeExpandJumps, r.BanditSurgeWeakJumps));
        Sector? target = null;
        float targetScore = float.MaxValue;
        var fid = new FactionId(a.Id.Value);
        bool saving = BanditConquest.Saving(u, a) || (state.Campaigns.TryGetValue(a.Id.Value, out var cc) && cc.Sector != 0);   // Eroberung: Sparen bzw. laufender Zug
        foreach (var (sid, h) in hops.OrderBy(kv => kv.Key.Value))
        {
            if (!u.Sectors.TryGetValue(sid, out var sec) || sec.Owner == fid || JumpOnlySectors.Is(u, sec)) continue;
            int mine = sec.Stations.Count(i => u.Stations.TryGetValue(i, out var st) && st.Owner == a.Id);
            if (mine >= r.BanditSurgeStationsPerSector) continue;
            if (state.Built.GetValueOrDefault(sid.Value) >= 2 * Math.Max(1, r.BanditSurgeStationsPerSector)) continue;   // zu oft geräumt: die Bande gibt den Sektor auf
            bool player = sec.Stations.Any(i => u.Stations.TryGetValue(i, out var st) && (st.Owner == u.PlayerActor || (u.PlayerFaction is { } pf && u.FactionOf(st) == pf)))
                          || PlayerSeats.Seats(u).Any(s2 => s2.Sector == sec.Id);
            if (player) continue;
            float score;
            if (sec.Owner.Value == 0)
            {
                if (h > r.BanditSurgeExpandJumps || ownSectors.Count >= r.BanditSurgeMaxSectors) continue;
                score = h;
            }
            else
            {
                if (h > r.BanditSurgeWeakJumps || Bandits.IsEstablished(u, sec.Owner)) continue;
                if (saving) continue;   // Eroberung: beim Sparen kein teurer Ausbau in fremde Sektoren
                if (ownSectors.Count >= r.BanditSurgeMaxSectors && mine == 0) continue;
                // schwach: der Besitzer hat höchstens so viel Einfluss, wie die Bande mit ihren noch erlaubten Bauten dort erreichen kann
                float w = OwnerWeight(u, sec, sec.Owner);
                float reach = r.BanditSurgeWeakInfluence + OwnerWeight(u, sec, fid) + Math.Max(0, r.BanditSurgeStationsPerSector - mine);
                if (w > reach) continue;
                score = 10f + h + w;
            }
            if (score < targetScore) { targetScore = score; target = sec; }
        }
        if (target is null) return;
        var type = TypeFor(u, a, target, ownSectors.Count);
        if (type is null) return;
        float cost = type.BuildCost * r.BanditSurgeExpandCostFactor;
        if (Wealth(u, a) - 2000f < cost) return;
        var spot = Bandits.Spot(u, target, type.Radius) ?? StationLifecycleSystem.FindFreeSpot(u, target, type.Radius);
        if (spot is not { } p) return;
        float fromTreasury = Pay(u, a, cost, "expand");
        if (fromTreasury > 0f) u.Events.Publish(new TreasuryUpkeep(a.Id, "bandit_build", fromTreasury, 0f));
        state.LastExpand[a.Id.Value] = u.Tick;
        var stId = u.NewStationId();
        var st = StationFactory.Create(u, stId, type, StationFactory.BuiltName(u, type, target.Id), target.Id, p, a.Id);
        st.Credits = 0f;
        if (StationProtection.IsHideout(u, st)) st.BankruptcyProtected = true;
        u.AddStation(st);
        u.Events.Publish(new StationBuilt(stId, target.Id, type.Key));
        if (SectorControl.Update(u, target)) u.TouchAccess();
        bool taken = target.Owner == fid;
        if (taken) state.Built.Remove(target.Id.Value); else state.Built[target.Id.Value] = state.Built.GetValueOrDefault(target.Id.Value) + 1;
        string text = taken ? $"{u.ActorName(a.Id)} übernimmt {target.Name} ({st.Name})." : $"{u.ActorName(a.Id)} setzt sich in {target.Name} fest ({st.Name}).";
        u.Events.Publish(new BanditExpanded(a.Id, target.Id, stId, taken, text));
    }

    internal static StationType? TypeFor(Universe u, Actor a, Sector target, int ownSectors)
    {
        var r = u.Rules;
        bool first = !target.Stations.Any(i => u.Stations.TryGetValue(i, out var st) && st.Owner == a.Id);
        // ein weiterer Sitz (Einfluss 3, Geschütze) in einem Zielsektor ohne eigenes Versteck, wenn die Bande schon ≥ 2 Sektoren hält und reich ist
        bool hasHideout = target.Stations.Any(i => u.Stations.TryGetValue(i, out var st) && st.Owner == a.Id && StationProtection.IsHideout(u, st));
        if (r.BanditSurgeBuildSeats && !hasHideout && ownSectors >= 2 && Bandits.Seat(u, a.Id) is { } seat && u.StationTypes.TryGetValue(seat.TypeKey, out var seatType)
            && Wealth(u, a) >= seatType.BuildCost * r.BanditSurgeExpandCostFactor * 1.5f)
            return seatType;
        if (first) return u.StationTypes.TryGetValue(r.BanditExpansionType, out var t) ? t : null;
        // weitere Stationen: Werke aus dem Sollbestand der Bande (Schlüssel-Reihenfolge), sonst wieder der Vorposten-Typ
        foreach (var key in r.BanditEconomyTypes.Keys.OrderBy(k => k, StringComparer.Ordinal))
            if (u.StationTypes.TryGetValue(key, out var w) && !target.Stations.Any(i => u.Stations.TryGetValue(i, out var st) && st.Owner == a.Id && st.TypeKey == key)) return w;
        return u.StationTypes.TryGetValue(r.BanditExpansionType, out var e) ? e : null;
    }

    // ── Zusammenschlüsse ──
    static void Merge(Universe u)
    {
        var r = u.Rules;
        if (!r.BanditSurgeMerge || u.Tick < r.BanditSurgeMergeAfterTicks) return;
        var state = BanditSurgeState.Of(u);
        if (state.LastMerge != 0 && u.Tick - state.LastMerge < r.BanditSurgeMergeCooldownTicks) return;
        var bandits = u.Actors.Values.Where(a => a.Kind == ActorKind.Outlaw && Bandits.IsEstablished(u, a.Id)).OrderBy(a => a.Id.Value).ToList();
        if (bandits.Count == 0) return;
        // (a) eine kleine Piratengruppe mit Versteck im/nahe dem Bandengebiet geht in der Bande auf
        foreach (var g in SmallGroups(u).ToList())
        {
            if (Hideout(u, g) is not { } h) continue;
            foreach (var b in bandits)
            {
                if (Bandits.Seat(u, b.Id) is null) continue;
                var own = SectorsOf(u, b.Id).Select(s => s.Id).ToList();
                if (own.Count == 0 || !Hops(u, own, Math.Max(0, r.BanditSurgeMergeJumps)).ContainsKey(h.Sector)) continue;
                Absorb(u, b, g);
                return;
            }
        }
        // (b) zwei Banden: die schwächere geht in der stärkeren auf (benachbart oder sitzlos)
        if (bandits.Count < 2) return;
        foreach (var weak in bandits.OrderBy(b => Strength(u, b)).ThenBy(b => b.Id.Value))
        {
            bool seatless = Bandits.Seat(u, weak.Id) is null;
            var weakOwn = SectorsOf(u, weak.Id).Select(s => s.Id).ToList();
            var near = Hops(u, weakOwn, 1);
            foreach (var strong in bandits.Where(b => b.Id != weak.Id).OrderByDescending(b => Strength(u, b)).ThenBy(b => b.Id.Value))
            {
                if (Bandits.Seat(u, strong.Id) is null) continue;
                bool adjacent = SectorsOf(u, strong.Id).Any(s => near.ContainsKey(s.Id));
                if (!seatless && !(adjacent && Strength(u, strong) >= Strength(u, weak) * r.BanditSurgeMergeRatio)) continue;
                Absorb(u, strong, weak);
                return;
            }
        }
    }

    /// <summary>Stärke einer Bande: Vermögen + Kriegsschiffe + Sektoren (rein).</summary>
    public static float Strength(Universe u, Actor a) =>
        MathF.Max(0f, Wealth(u, a)) + 4000f * u.Ships.Values.Count(s => s.Owner == a.Id && (Wars.IsWarship(s) || ThreatMap.IsRaider(s)))
        + 10000f * u.Sectors.Values.Count(s => s.Owner.Value == a.Id.Value);

    /// <summary>Lässt <paramref name="absorbed"/> in <paramref name="absorber"/> aufgehen (Stationen, Schiffe, Kasse und Fonds → Fonds). Öffentlich für Tests/Selbsttest.</summary>
    public static void Absorb(Universe u, Actor absorber, Actor absorbed)
    {
        var state = BanditSurgeState.Of(u);
        int stations = 0, ships = 0;
        var sectors = new SortedSet<int>();
        foreach (var st in u.StationsById().Where(x => x.Owner == absorbed.Id).ToList())
        {
            StationOwnership.Transfer(u, st, absorber.Id, "bandit_merge");
            sectors.Add(st.Sector.Value);
            stations++;
        }
        foreach (var s in u.ShipsById().Where(x => x.Owner == absorbed.Id).ToList())
        {
            s.Owner = absorber.Id;
            ships++;
        }
        float money = MathF.Max(0f, absorbed.Treasury.Credits);
        if (money > 0f)
        {
            absorbed.Treasury.Credits -= money;
            u.Events.Publish(new TreasuryUpkeep(absorbed.Id, "bandit_merge", money, 0f));
        }
        float fund = state.Fund.GetValueOrDefault(absorbed.Id.Value);
        state.Fund.Remove(absorbed.Id.Value);
        state.Campaigns.Remove(absorbed.Id.Value);
        AddFund(u, absorber.Id, money + fund, "merge");
        state.Merged.Add(absorbed.Id.Value);
        state.LastMerge = Math.Max(1L, u.Tick);
        var af = new FactionId(absorbed.Id.Value);
        if (u.Factions.ContainsKey(af)) WelleIState.Of(u).Dissolved.Add(af.Value);   // die aufgegangene Bandenfraktion zählt nicht mehr (IsNpcFaction, IsEstablished)
        bool touched = false;
        foreach (var sid in sectors) if (u.Sectors.TryGetValue(new SectorId(sid), out var sec) && SectorControl.Update(u, sec)) touched = true;
        foreach (var sec in u.Sectors.Values.Where(x => x.Owner == af).OrderBy(x => x.Id.Value).ToList()) if (SectorControl.Update(u, sec)) touched = true;
        if (touched) u.TouchAccess();
        u.Events.Publish(new BanditsMerged(absorber.Id, absorbed.Id, stations, ships, money + fund,
            $"{u.ActorName(absorbed.Id)} schließt sich {u.ActorName(absorber.Id)} an ({stations} Station{(stations == 1 ? "" : "en")}, {ships} Schiff{(ships == 1 ? "" : "e")})."));
    }

    // ── Strafexpedition der Reiche ──
    static void CounterStrike(Universe u, int dt)
    {
        var r = u.Rules;
        var state = BanditSurgeState.Of(u);
        // Unterhalt, Befehle und Abbau der vorhandenen Strafschiffe
        var byFaction = new SortedDictionary<int, List<Ship>>();
        foreach (var id in state.Punitive.ToList())
        {
            if (!u.Ships.TryGetValue(new ShipId(id), out var s) || u.FactionOf(s) is not { } f) { state.Punitive.Remove(id); continue; }
            if (!byFaction.TryGetValue(f.Value, out var l)) byFaction[f.Value] = l = new List<Ship>();
            l.Add(s);
        }
        if (r.BanditSurgeCounterStrike)
            foreach (var (fv, since) in state.Besieged.ToList())
            {
                var f = new FactionId(fv);
                if (u.Tick - since > r.BanditSurgeCounterTicks || !u.IsNpcFaction(f) || !Wars.CanWage(u, f)) continue;
                if (state.BesiegedCount.GetValueOrDefault(fv) < Math.Max(1, r.BanditSurgeCounterSieges)) continue;   // erst nach wiederholten Raubzügen
                var have = byFaction.GetValueOrDefault(fv) ?? new List<Ship>();
                bool retakeBuy = false;
                if (state.CounterBought.GetValueOrDefault(fv) >= r.BanditSurgeCounterShips)   // je Strafexpedition höchstens so viele Käufe
                {
                    if (!BanditConquest.RetakeBuyAllowed(u, f, have.Count)) continue;   // Eroberung: Ersatz, solange der Sektor gehalten wird (mit Abklingzeit)
                    retakeBuy = true;
                }
                var anyBandit = BanditTargetFrom(u, u.Factions.TryGetValue(f, out var fac0) ? fac0.Territory.Concat(BanditConquest.LostSectors(u, f)) : BanditConquest.LostSectors(u, f), new ActorId(state.BesiegedBy.GetValueOrDefault(fv)), f);
                if (anyBandit is null) continue;   // nichts mehr anzugreifen — kein Kauf
                if (NavySystem.Commission(u, f) is not { } ship) continue;
                state.CounterBought[fv] = state.CounterBought.GetValueOrDefault(fv) + 1;
                if (retakeBuy || BanditConquest.HeldFrom(u, f)) state.RetakeBuy[fv] = u.Tick;
                state.Punitive.Add(ship.Id.Value);
                have.Add(ship);
                byFaction[fv] = have;
                var bandit = new ActorId(state.BesiegedBy.GetValueOrDefault(fv));
                u.Events.Publish(new BanditCounterStrike(f, bandit, ship.Id,
                    $"{(u.Factions.TryGetValue(f, out var fo) ? fo.Name : "?")} schickt ein Strafschiff gegen {u.ActorName(bandit)}."));
            }
        foreach (var (fv, ships) in byFaction)
        {
            var f = new FactionId(fv);
            if (u.Actors.TryGetValue(f, out var actor) && ships.Count > 0)
            {
                float upkeep = r.WarshipUpkeepPerTick * ships.Count * dt;
                float paid = MathF.Min(upkeep, MathF.Max(0f, actor.Treasury.Credits));
                actor.Treasury.Credits -= paid;
                u.Events.Publish(new TreasuryUpkeep(actor.Id, "punitive", paid, upkeep - paid));
            }
            bool active = state.Besieged.TryGetValue(fv, out var since) && u.Tick - since <= r.BanditSurgeCounterTicks;
            var bandit = new ActorId(state.BesiegedBy.GetValueOrDefault(fv));
            foreach (var s in ships)
            {
                if (u.Fights.IsEngaged(s.Id) || s.Emergency) continue;
                var target = active ? BanditTargetFrom(u, new[] { s.Sector }, bandit, f) : null;
                if (target is null)
                {
                    state.Punitive.Remove(s.Id.Value);
                    Departures.RemoveShip(u, s, DepartureReason.Unprofitable, "punitive_done");
                    continue;
                }
                if (NavySystem.NeedsBase(u, s)) { if (s.Command is not ReturnCommand) Commands.Give(u, s, new ReturnCommand(), out _, ignoreCapacity: true); continue; }
                if (s.Command is ReturnCommand && s.Transit is not null) continue;
                if (s.Command is AssaultCommand ac && ac.Station == target.Id) continue;
                Commands.Give(u, s, new AssaultCommand(target.Sector, target.Id), out _, ignoreCapacity: true);
            }
        }
        foreach (var (fv, since) in state.Besieged.ToList())
            if (u.Tick - since > r.BanditSurgeCounterTicks && !byFaction.ContainsKey(fv))
            {
                state.Besieged.Remove(fv); state.BesiegedBy.Remove(fv); state.BesiegedCount.Remove(fv); state.CounterBought.Remove(fv);
            }
    }

    /// <summary>
    /// Ziel der Strafexpedition: nächste angreifbare Bandenstation (die genannte Bande zuerst), Vorposten und Werke vor dem Sitz — die Reiche drängen die
    /// Ausdehnung zurück, der Sitz fällt zuletzt; dann Sprünge von <paramref name="from"/>, dann Id.
    /// </summary>
    static Station? BanditTargetFrom(Universe u, IEnumerable<SectorId> from, ActorId bandit, FactionId f = default)
    {
        var hops = Hops(u, from, 99);
        Station? best = null;
        var lost = f.Value != 0 ? BanditConquest.LostSectors(u, f) : new List<SectorId>();   // Eroberung: Stationen im verlorenen Sektor zuerst (Rückeroberung)
        (int lost, int pri, int seat, int h, int id) bestKey = (int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue);
        foreach (var st in u.StationsById())
        {
            if (st.IsBuildSite || StationCombat.IsDown(u, st) || !Bandits.IsEstablished(u, st.Owner) || !hops.TryGetValue(st.Sector, out var h)) continue;
            bool seat = Bandits.Seat(u, st.Owner)?.Id == st.Id;
            var key = (lost.Contains(st.Sector) ? 0 : 1, st.Owner == bandit ? 0 : 1, seat ? 1 : 0, h, st.Id.Value);
            if (key.CompareTo(bestKey) < 0) { bestKey = key; best = st; }
        }
        return best;
    }
}

/// <summary>Banditenwelle im Banditenmodul nach der Bandenverwaltung (Intervall 50). Ohne Regel nichts.</summary>
public sealed class BanditSurgeSystem : ISimSystem
{
    public const int Interval = 50;
    public void Step(Universe u, int dt) => BanditSurge.Step(u, dt);
}

/// <summary>Speichern/Laden/Hash der Banditenwelle (additiv, v17 bleibt).</summary>
public sealed class BanditSurgeSave
{
    public Dictionary<int, float>? Fund { get; set; }
    public List<int>? Merged { get; set; }
    public Dictionary<int, long>? LastExpand { get; set; }
    public Dictionary<int, long>? LastSiege { get; set; }
    public long LastMerge { get; set; }
    public List<BanditCampaignSave>? Campaigns { get; set; }
    public Dictionary<int, long>? Besieged { get; set; }
    public Dictionary<int, int>? BesiegedBy { get; set; }
    public Dictionary<int, int>? BesiegedCount { get; set; }
    public Dictionary<int, int>? CounterBought { get; set; }
    public Dictionary<int, int>? Built { get; set; }
    public List<int>? Punitive { get; set; }
    /// <summary>Eroberung (additiv): Sektor → [Fraktion, Bande, Tick]; Station → Fraktion; Bande → Tick; Sektor → gesperrt bis; Fraktion → Tick.</summary>
    public Dictionary<int, long[]>? Conquered { get; set; }
    public Dictionary<int, int>? Captured { get; set; }
    public Dictionary<int, long>? LastConquest { get; set; }
    public Dictionary<int, long>? ConquestBlocked { get; set; }
    public Dictionary<int, long>? RetakeBuy { get; set; }
}

public sealed class BanditCampaignSave
{
    public int Bandit { get; set; }
    public int Target { get; set; }
    public long Since { get; set; }
    public List<int>? Ships { get; set; }
    public int Sector { get; set; }
    public int Faction { get; set; }
}

public static class BanditSurgeCodec
{
    public static void Save(Universe u, SaveGame s)
    {
        if (u.BanditSurge is not { } c || c.IsEmpty) return;
        s.BanditSurge = new BanditSurgeSave
        {
            Fund = c.Fund.Count > 0 ? new Dictionary<int, float>(c.Fund) : null,
            Merged = c.Merged.Count > 0 ? c.Merged.ToList() : null,
            LastExpand = c.LastExpand.Count > 0 ? new Dictionary<int, long>(c.LastExpand) : null,
            LastSiege = c.LastSiege.Count > 0 ? new Dictionary<int, long>(c.LastSiege) : null,
            LastMerge = c.LastMerge,
            Campaigns = c.Campaigns.Count > 0 ? c.Campaigns.Select(kv => new BanditCampaignSave { Bandit = kv.Key, Target = kv.Value.Target, Since = kv.Value.Since, Ships = kv.Value.Ships.ToList(), Sector = kv.Value.Sector, Faction = kv.Value.Faction }).ToList() : null,
            Besieged = c.Besieged.Count > 0 ? new Dictionary<int, long>(c.Besieged) : null,
            BesiegedBy = c.BesiegedBy.Count > 0 ? new Dictionary<int, int>(c.BesiegedBy) : null,
            BesiegedCount = c.BesiegedCount.Count > 0 ? new Dictionary<int, int>(c.BesiegedCount) : null,
            CounterBought = c.CounterBought.Count > 0 ? new Dictionary<int, int>(c.CounterBought) : null,
            Built = c.Built.Count > 0 ? new Dictionary<int, int>(c.Built) : null,
            Punitive = c.Punitive.Count > 0 ? c.Punitive.ToList() : null,
            Conquered = c.Conquered.Count > 0 ? c.Conquered.ToDictionary(kv => kv.Key, kv => new[] { (long)kv.Value.Faction, kv.Value.Bandit, kv.Value.Since }) : null,
            Captured = c.Captured.Count > 0 ? new Dictionary<int, int>(c.Captured) : null,
            LastConquest = c.LastConquest.Count > 0 ? new Dictionary<int, long>(c.LastConquest) : null,
            ConquestBlocked = c.ConquestBlocked.Count > 0 ? new Dictionary<int, long>(c.ConquestBlocked) : null,
            RetakeBuy = c.RetakeBuy.Count > 0 ? new Dictionary<int, long>(c.RetakeBuy) : null,
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.BanditSurge is not { } w) return;
        var c = new BanditSurgeState();
        if (w.Fund is { } f) foreach (var (k, v) in f) c.Fund[k] = v;
        if (w.Merged is { } m) foreach (var k in m) c.Merged.Add(k);
        if (w.LastExpand is { } le) foreach (var (k, v) in le) c.LastExpand[k] = v;
        if (w.LastSiege is { } ls) foreach (var (k, v) in ls) c.LastSiege[k] = v;
        c.LastMerge = w.LastMerge;
        if (w.Campaigns is { } cs)
            foreach (var x in cs) c.Campaigns[x.Bandit] = new BanditCampaign { Target = x.Target, Since = x.Since, Ships = x.Ships?.ToList() ?? new List<int>(), Sector = x.Sector, Faction = x.Faction };
        if (w.Besieged is { } b) foreach (var (k, v) in b) c.Besieged[k] = v;
        if (w.BesiegedBy is { } bb) foreach (var (k, v) in bb) c.BesiegedBy[k] = v;
        if (w.BesiegedCount is { } bc) foreach (var (k, v) in bc) c.BesiegedCount[k] = v;
        if (w.CounterBought is { } cb) foreach (var (k, v) in cb) c.CounterBought[k] = v;
        if (w.Built is { } bu) foreach (var (k, v) in bu) c.Built[k] = v;
        if (w.Punitive is { } p) foreach (var k in p) c.Punitive.Add(k);
        if (w.Conquered is { } cq) foreach (var (k, v) in cq) if (v.Length >= 3) c.Conquered[k] = new ConqueredSector { Faction = (int)v[0], Bandit = (int)v[1], Since = v[2] };
        if (w.Captured is { } ca) foreach (var (k, v) in ca) c.Captured[k] = v;
        if (w.LastConquest is { } lc) foreach (var (k, v) in lc) c.LastConquest[k] = v;
        if (w.ConquestBlocked is { } cbk) foreach (var (k, v) in cbk) c.ConquestBlocked[k] = v;
        if (w.RetakeBuy is { } rb) foreach (var (k, v) in rb) c.RetakeBuy[k] = v;
        u.BanditSurge = c;
    }

    public static void Mix(Universe u, Action<ulong> mix)
    {
        if (u.BanditSurge is not { } c || c.IsEmpty) return;
        mix(0xB5A1u);
        foreach (var (k, v) in c.Fund) { mix((ulong)k); mix(BitConverter.SingleToUInt32Bits(v)); }
        foreach (var k in c.Merged) mix((ulong)k + 0xB5A2u);
        foreach (var (k, v) in c.LastExpand) { mix((ulong)k); mix((ulong)v); }
        foreach (var (k, v) in c.LastSiege) { mix((ulong)k + 7); mix((ulong)v); }
        mix((ulong)c.LastMerge);
        foreach (var (k, v) in c.Campaigns)
        {
            mix((ulong)k); mix((ulong)v.Target); mix((ulong)v.Since); foreach (var sh in v.Ships) mix((ulong)sh);
            if (v.Sector != 0) { mix(0xB5C1u); mix((ulong)v.Sector); mix((ulong)v.Faction); }   // Eroberung: nur wenn gesetzt
        }
        foreach (var (k, v) in c.Besieged) { mix((ulong)k + 11); mix((ulong)v); }
        foreach (var (k, v) in c.BesiegedBy) { mix((ulong)k + 13); mix((ulong)v); }
        foreach (var (k, v) in c.BesiegedCount) { mix((ulong)k + 17); mix((ulong)v); }
        foreach (var (k, v) in c.CounterBought) { mix((ulong)k + 19); mix((ulong)v); }
        foreach (var (k, v) in c.Built) { mix((ulong)k + 23); mix((ulong)v); }
        foreach (var k in c.Punitive) mix((ulong)k + 0xB5A3u);
        foreach (var (k, v) in c.Conquered) { mix((ulong)k + 0xB5C2u); mix((ulong)v.Faction); mix((ulong)v.Bandit); mix((ulong)v.Since); }
        foreach (var (k, v) in c.Captured) { mix((ulong)k + 0xB5C3u); mix((ulong)v); }
        foreach (var (k, v) in c.LastConquest) { mix((ulong)k + 0xB5C4u); mix((ulong)v); }
        foreach (var (k, v) in c.ConquestBlocked) { mix((ulong)k + 0xB5C5u); mix((ulong)v); }
        foreach (var (k, v) in c.RetakeBuy) { mix((ulong)k + 0xB5C6u); mix((ulong)v); }
    }
}
