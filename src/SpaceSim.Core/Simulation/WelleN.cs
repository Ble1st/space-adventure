using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Missions;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle N: gespeicherter Zustand (additiv, v17 bleibt). KI-Teil (immer gehasht, wenn vorhanden): seit wann eine eingliedernde KI-Fraktion für eine
/// besiegte auftrat (B2), seit wann ein Kartenteil ohne Werft ist (B3a). Spieler-Teil (nur mit Spielerpolitik gehasht): Sieg des Spielers über eine
/// Fraktion (B2), Wachstumsmerker der Koalition (B1), mitgeführte Fiskalschwellen (B4).
/// </summary>
public sealed class WelleNState
{
    public SortedDictionary<int, long> RivalSince { get; } = new();
    public SortedDictionary<int, long> YardMissingSince { get; } = new();
    public SortedDictionary<int, long> PlayerTook { get; } = new();
    public SortedDictionary<int, long> PlayerVictory { get; } = new();
    public int LastDeclSectors = -1;
    public float LastDeclShare = -1f;
    public int WarStartSectors = -1;
    public bool CoalitionWarRunning;
    public int StaleWars;
    public float FiscalFrom, FiscalTo;

    public static WelleNState Of(Universe u) => u.WelleN ??= new WelleNState();

    internal bool NpcEmpty => RivalSince.Count == 0 && YardMissingSince.Count == 0;
    internal bool PlayerEmpty => PlayerTook.Count == 0 && PlayerVictory.Count == 0 && LastDeclSectors < 0 && WarStartSectors < 0 && !CoalitionWarRunning
        && StaleWars == 0 && FiscalFrom <= 0f && FiscalTo <= 0f;
}

/// <summary>Welle N (B3a): ein Kartenteil ohne Werft bekam eine (Quelle: fund = Händlerfonds, investor = gewöhnliche Ziehung).</summary>
public sealed record YardRescued(StationId Station, SectorId Sector, string Source, float Cost, string Message) : SimEvent;

/// <summary>
/// Welle N (A1): auf welcher Seite stehen Wachen? Vorher: <see cref="FleetGuards.Escorts"/> zählte jedes Schiff mit Wachbefehl an irgendeiner Station des
/// Sektors als Begleitschutz jedes Teilnehmers — auch des KI-Angreifers, der eine Spielerstation belagerte. <see cref="Reinforcements.Step"/> setzte die
/// Wachen des Spielers auf Seite 0, <see cref="StationCombat.Defends"/> sah ein Seite-0-Schiff des Stationsbesitzers und hielt die Station für erobert:
/// Belagerung nach 0 Ticks zu Ende, der Angriffsbefehl startete neu (bis 8700 Starts). Jetzt: Wachen helfen nur Freunden, nie dem Belagerer, und
/// verteidigen die belagerte Station ihres Besitzers. Kein Zufall außer den üblichen zwei Zügen je Beitritt.
/// </summary>
public static class GuardSides
{
    /// <summary>Steht diese Wache dem Schiff bei? Gleicher Besitzer, sonst kein Krieg und keine feindliche Beziehung.</summary>
    public static bool Helps(Universe u, Ship guard, Ship victim)
    {
        if (!u.Rules.GuardsSideAware || guard.Owner == victim.Owner) return true;
        if (Wars.AtWar(u, guard.Owner, victim.Owner)) return false;
        return Relations.Effective(u, guard.Owner, victim.Owner) > u.Rules.HostileRelation;
    }

    /// <summary>Darf dieser Helfer auf Seite <paramref name="side"/> beitreten? Wachen nie auf der Angreiferseite einer Belagerung.</summary>
    public static bool MayJoin(Universe u, Encounter e, Ship helper, int side) =>
        !u.Rules.GuardsSideAware || e.Cause != EncounterCause.Siege || side != 0 || helper.Command is not GuardCommand;

    /// <summary>Wachen der belagerten Station (oder einer Station desselben Besitzers im Sektor) verteidigen sie (Seite 1).</summary>
    public static void JoinDefenders(Universe u, Encounter e)
    {
        if (!u.Rules.GuardsSideAware || e.Cause != EncounterCause.Siege || e.Station.Value == 0 || !u.Stations.TryGetValue(e.Station, out var st)) return;
        if (!SiegeTargets.Defends(u, e)) return;
        int n = 0;
        foreach (var s in u.ShipsById())
        {
            if (s.Id == u.PlayerShip || s.Command is not GuardCommand g || u.Fights.IsEngaged(s.Id) || s.Emergency) continue;
            if (!s.Has(Capability.Combat) || s.Engagement is not (Engagement.Defend or Engagement.Attack)) continue;
            if (!u.Stations.TryGetValue(g.Station, out var home) || home.Sector != e.Sector || home.Owner != st.Owner) continue;
            if (s.Hull < Reinforcements.RetreatHull(u, s) * s.MaxHull || ThreatMap.Where(u, s).Sector != e.Sector) continue;
            if (e.Of(s.Id) is { Active: false } old && old.Side == 0) continue;   // wer (alt) auf der falschen Seite stand, tritt nicht über
            float x = e.StationX - 10f - n * Reinforcements.HelperGap;
            var at = e.Spatial ? CombatSpace.Clear(u, e.Sector, CombatSpace.Around(st.Position, s.Position, st.Radius + 15f)) : (Vec2?)null;
            if (e.Of(s.Id) is { Active: false } prev && prev.Side == 1)
            {
                Engage.Rejoin(u, e, prev, s);
                prev.X = x;
                if (at is { } ap) { prev.Pos = prev.PrevPos = ap; s.Position = ap; }
            }
            else Engage.Join(u, e, s, 1, CombatTactics.Escort, x, at);
            u.Events.Publish(new CombatJoined(e.Id, s.Id, 1, "guard"));
            n++;
        }
    }
}

/// <summary>
/// Welle N (A3): Haltefrist nach einem Besitzwechsel zwischen Spieler und KI. Befund Test 30 (Borealis, 4 Wechsel in 2700 Ticks): Kapitulationen im Krieg
/// gaben den Sektor weiter, das ruhende Sektor-HQ des Spielers (Sparkurs) und die nächste Kapitulation holten ihn zurück. Jetzt wechselt ein Sektor
/// zwischen Spieler und KI in den ersten <see cref="EconomyRules.PlayerSectorHoldTicks"/> nach einem Wechsel nur, wenn der Besitzer gar keinen Einfluss mehr
/// hat; danach braucht der Herausforderer <see cref="EconomyRules.PlayerSectorHoldMargin"/> mehr Vorsprung. KI-KI-Paare unberührt. Rein.
/// </summary>
public static class PlayerSectorHold
{
    public static bool Blocks(Universe u, Sector sector, FactionId challenger, float lead, float cur, float margin)
    {
        var r = u.Rules;
        if ((r.PlayerSectorHoldTicks <= 0 && r.PlayerSectorHoldMargin <= 0f) || cur <= 0f || u.PlayerFaction is not { } me) return false;
        if (sector.Owner != me && challenger != me) return false;
        if (r.PlayerSectorHoldTicks > 0 && u.WelleJ is { } j && j.SectorFlip.TryGetValue(sector.Id.Value, out var t) && u.Tick - t < r.PlayerSectorHoldTicks) return true;
        return lead < cur + margin + MathF.Max(0f, r.PlayerSectorHoldMargin);
    }
}

/// <summary>
/// Welle N (A5): der Sektor der Person folgt dem aktiven Schiff, solange sie an Bord ist. Befund Test 31 (Seed 182): das angedockte aktive Schiff flog mit
/// einem Wachbefehl in Sektor 5, <see cref="Universe.PlayerSector"/> blieb 2 (die Ansicht stellte das nur im Befehlsstand nach). Läuft jeden Tick, kostet
/// nichts, wenn alles passt.
/// </summary>
public sealed class PlayerSectorFollowSystem : ISimSystem
{
    public void Step(Universe u, int dt)
    {
        if (!u.Rules.PlayerSectorFollowsShip || u.PlayerOnFoot || !u.Ships.TryGetValue(u.PlayerShip, out var s)) return;
        if (s.Transit is not null && u.PlayerSpectates) return;   // im Befehlsstand führt die Ansicht den Sektor mit dem Bruchteil-Tick nach (kein Hin und Her an Abschnittsgrenzen)
        var sector = s.Transit is null ? s.Sector : ThreatMap.Where(u, s).Sector;
        if (sector.Value != 0 && sector != u.PlayerSector && u.Sectors.ContainsKey(sector)) u.PlayerSector = sector;
    }
}

/// <summary>
/// Welle N (A6): Konkurrenzsperre. Befund Test 34 (Grenn sperrt Gamma Stufe 1 gegen den Spieler bei Beziehung 0,41, Grund „relation“, 275 000 Ticks kein
/// Bau): die Sperre kam aus der Konkurrenzregel von Welle B (umkämpfter Sektor → mindestens Stufe 1 gegen den Spieler), nicht aus der Beziehung; der Grund
/// war falsch beschriftet, und <see cref="PlayerBuilding.ForeignIssue"/> verbot jeden Bau. Jetzt: die Konkurrenzsperre gilt nur unter
/// <see cref="EconomyRules.PlayerContestLockMaxRelation"/>, heißt „player_contest“, und hält den Spieler nicht vom Bauen in einem Sektor ab, in dem er schon
/// Stationen hat. Rein.
/// </summary>
public static class ContestLock
{
    public static bool Active(Universe u) => u.Rules.PlayerContestLockMaxRelation < 1f;

    /// <summary>Gilt die Konkurrenzsperre gegen den Spieler in diesem Sektor (Beziehung des Besitzers zu ihm unter der Grenze)?</summary>
    public static bool Allows(Universe u, Sector sector)
    {
        if (!Active(u) || u.PlayerFaction is null) return true;
        return Relations.Effective(u, (ActorId)sector.Owner, u.PlayerActor) < u.Rules.PlayerContestLockMaxRelation;
    }

    /// <summary>Ist die durchgesetzte Sperre gegen den Spieler nur eine Konkurrenzsperre (aus der Beziehung allein ergäbe sich keine Stufe)?</summary>
    public static bool OnlyContest(Universe u, Sector sector)
    {
        if (!Active(u) || u.PlayerFaction is not { } pf || sector.Access.Against != pf || sector.Access.EntryLevel >= 4) return false;
        if (!PlayerContest.ContestedByPlayer(u, sector)) return false;
        if (u.Feuds.Count > 0 && Feuds.LockEnemy(u, sector.Owner) == pf) return false;
        float rel = Relations.Effective(u, (ActorId)sector.Owner, u.PlayerActor);
        float aggression = ActorRules.PersonalityOf(u, sector.Owner).Aggression;
        return FactionPolicySystem.LevelFor(u.Rules, rel, aggression) == 0;
    }

    /// <summary>Hat der Spieler im Sektor schon eine Station (fertig oder Baustelle)?</summary>
    public static bool HasOwn(Universe u, Sector sector) =>
        sector.Stations.Any(id => u.Stations.TryGetValue(id, out var st) && st.Owner == u.PlayerActor);
}

/// <summary>
/// Welle N (B1): die Koalition erklärt nur Krieg, wenn der Spieler seit der letzten gemeinsamen Erklärung gewachsen ist, und zerfällt nach
/// <see cref="EconomyRules.CoalitionStaleWars"/> Koalitionskriegen, an deren Ende er nicht größer war als bei ihrem Beginn. Befund Test 33a: ein Spieler,
/// der bei 4–5 Sektoren stehen blieb, bekam 17 Erklärungen. Kein Zufall.
/// </summary>
public static class CoalitionGrowth
{
    public static string? Issue(Universe u)
    {
        if (!u.Rules.CoalitionNeedsGrowth || u.WelleN is not { LastDeclSectors: >= 0 } s) return null;
        var (p, _, share) = CoalitionRules.Share(u);
        if (p > s.LastDeclSectors || share > s.LastDeclShare + 1e-4f) return null;
        return $"Du bist seit der letzten Koalitionserklärung nicht gewachsen ({p} Sektoren).";
    }

    public static void OnDeclared(Universe u)
    {
        if (!u.Rules.CoalitionNeedsGrowth) return;
        var (p, _, share) = CoalitionRules.Share(u);
        var s = WelleNState.Of(u);
        s.LastDeclSectors = p;
        s.LastDeclShare = share;
        s.WarStartSectors = p;
        s.CoalitionWarRunning = true;
    }

    /// <summary>Verfolgt Beginn und Ende von Koalitionskriegen; nach zu vielen ohne Spielerwachstum zerfällt die Koalition.</summary>
    public static void Track(Universe u)
    {
        if (!u.Rules.CoalitionNeedsGrowth || !CoalitionRules.Active(u)) return;
        var me = u.PlayerFaction!.Value;
        var c = CoalitionRules.Current(u);
        bool running = CoalitionGrowthQ.Running(u, c, me);   // Welle Q (B5): nur Kriege, die ein Mitglied erklärt hat
        var s = u.WelleN;
        if (running && s is not { CoalitionWarRunning: true })
        {
            s = WelleNState.Of(u);
            s.CoalitionWarRunning = true;
            s.WarStartSectors = CoalitionRules.Share(u).Player;
        }
        else if (!running && s is { CoalitionWarRunning: true })
        {
            s.CoalitionWarRunning = false;
            // Welle O (A1): ein Krieg, der erst nach dem Zerfall der Koalition endet, zählt für keine Koalition
            if (c is null && CoalitionGrowthReset.Active(u)) { s.WarStartSectors = -1; s.StaleWars = 0; return; }
            int now = CoalitionRules.Share(u).Player;
            if (now > s.WarStartSectors) s.StaleWars = 0; else s.StaleWars++;
            s.WarStartSectors = -1;
            if (c is not null && s.StaleWars >= Math.Max(1, u.Rules.CoalitionStaleWars))
            {
                s.StaleWars = 0;
                s.LastDeclSectors = -1;
                s.LastDeclShare = -1f;
                CoalitionRules.Dissolve(u, "stale");
            }
        }
        if (c is null && s is { } st && !st.CoalitionWarRunning) { st.LastDeclSectors = -1; st.LastDeclShare = -1f; }
    }
}

/// <summary>
/// Welle N (B2): Vorrang des Siegers. Hat der Spieler eine Fraktion selbst besiegt (Krieg mit ihm beim Besiegtsein, oder er nahm ihr kurz zuvor einen Sektor),
/// hat er <see cref="EconomyRules.PlayerAnnexPriorityTicks"/> Vorrang vor der gewöhnlichen KI-Frist. Die KI-Frist beginnt, sobald eine eingliedernde KI-Fraktion
/// auftritt (vorher ab dem Besiegtsein: eine später zahlungsfähige KI gliederte ohne Vorwarnung ein). Kein Zufall.
/// </summary>
public static class PlayerAnnexClaim
{
    const int TookWindow = 1200;

    /// <summary>Aus <see cref="SectorFlips.Note"/>: der Spieler nahm <paramref name="from"/> einen Sektor.</summary>
    public static void NoteTook(Universe u, FactionId from)
    {
        if (!u.Rules.PlayerAnnexPriority || !u.IsNpcFaction(from)) return;
        WelleNState.Of(u).PlayerTook[from.Value] = u.Tick;
    }

    /// <summary>Beim ersten Besiegtsein: Sieg des Spielers merken.</summary>
    public static void NoteDefeated(Universe u, FactionId f, long since)
    {
        if (!u.Rules.PlayerAnnexPriority || u.PlayerFaction is not { } me) return;
        bool war = Wars.AtWar(u, f, me);
        bool took = u.WelleN is { } s0 && s0.PlayerTook.TryGetValue(f.Value, out var t) && since - t <= TookWindow;
        if (war || took) WelleNState.Of(u).PlayerVictory[f.Value] = since;
    }

    public static void NoteRival(Universe u, FactionId f)
    {
        if (!u.Rules.PlayerAnnexPriority) return;
        var s = WelleNState.Of(u);
        if (!s.RivalSince.ContainsKey(f.Value)) s.RivalSince[f.Value] = u.Tick;
    }

    public static void Forget(Universe u, int f)
    {
        if (u.WelleN is not { } s) return;
        s.RivalSince.Remove(f);
        s.PlayerVictory.Remove(f);
    }

    /// <summary>Ab wann darf die KI eingliedern?</summary>
    public static long Due(Universe u, FactionId f, long since)
    {
        var r = u.Rules;
        if (!r.PlayerAnnexPriority) return since + r.AiAnnexGraceTicks;
        long start = since;
        if (u.WelleN is { } s && s.RivalSince.TryGetValue(f.Value, out var rv)) start = Math.Max(start, rv);
        long due = start + r.AiAnnexGraceTicks;
        // Vorrang des Siegers: das Spielerfenster läuft vor der KI-Frist (der Sieger hat PlayerAnnexPriorityTicks für sich allein, danach die gewöhnliche Frist)
        if (u.WelleN is { } s2 && s2.PlayerVictory.TryGetValue(f.Value, out var v)) due = Math.Max(due, v + r.PlayerAnnexPriorityTicks + r.AiAnnexGraceTicks);
        return due;
    }

    public static bool PlayerWon(Universe u, FactionId f) => u.WelleN is { } s && s.PlayerVictory.ContainsKey(f.Value);
}

/// <summary>
/// Welle N (B3a): Werft-Rettung. Befund Test 31 (Seed 182): nach der letzten Eingliederung stand nur noch eine Werft, ohne Bausätze und Module; KI-Händler
/// 64 → 5. Fehlt einem Kartenteil mit Wirtschaft länger als <see cref="EconomyRules.YardRescueTicks"/> eine funktionsfähige Werft (Schiffshändler mit
/// Bausatz-Rezept, auch des Spielers), entsteht eine fertige — bezahlt vom Händlerfonds, sonst von einem Investor der Ziehung; Besitzer die Freien
/// Kapitäne bzw. der Investor. Kein neues Geld: Bau- und Startgeld kommen aus derselben Quelle.
/// </summary>
public static class YardRescue
{
    public const int MinEconomicStations = 3;

    static bool KitRecipe(Universe u, StationType t) =>
        t.Recipes.Any(r => r.Outputs.Keys.Any(g => u.Goods.TryGetValue(g, out var good) && good.Category == "kit"));

    public static bool IsYardType(Universe u, StationType t) => t.ShipDealer is not null && KitRecipe(u, t);

    public static StationType? YardType(Universe u) =>
        u.StationTypes.Values.Where(t => IsYardType(u, t)).OrderBy(t => t.BuildCost).ThenBy(t => t.Key, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>Werften und Wirtschaftsstationen je Kartenteil (Schlüssel <see cref="MapPartition.KeyOf"/>).</summary>
    public static (Dictionary<int, int> Yards, Dictionary<int, int> Economy) Count(Universe u)
    {
        var parts = MapParts.Of(u);
        var yards = new Dictionary<int, int>();
        var eco = new Dictionary<int, int>();
        foreach (var st in u.Stations.Values)
        {
            if (st.IsBuildSite || !u.StationTypes.TryGetValue(st.TypeKey, out var t) || t.Government != GovernmentKind.None || t.Hideout) continue;
            int key = parts.KeyOf(st.Sector);
            eco[key] = eco.GetValueOrDefault(key) + 1;
            if (IsYardType(u, t) && !StationCombat.IsDown(u, st)) yards[key] = yards.GetValueOrDefault(key) + 1;
        }
        return (yards, eco);
    }

    public static void Step(Universe u)
    {
        var r = u.Rules;
        if (!r.YardRescue || YardType(u) is not { } type) return;
        var (yards, eco) = Count(u);
        var s = u.WelleN;
        if (s is not null)
            foreach (var k in s.YardMissingSince.Keys.ToList())
                if (yards.GetValueOrDefault(k) > 0 || eco.GetValueOrDefault(k) < MinEconomicStations) s.YardMissingSince.Remove(k);
        foreach (var (key, n) in eco.OrderBy(kv => kv.Key))
        {
            if (n < MinEconomicStations || yards.GetValueOrDefault(key) > 0) continue;
            s ??= WelleNState.Of(u);
            if (!s.YardMissingSince.TryGetValue(key, out var since)) { s.YardMissingSince[key] = u.Tick; continue; }
            if (u.Tick - since < r.YardRescueTicks) continue;
            if (Build(u, type, key)) { s.YardMissingSince.Remove(key); return; }
        }
    }

    static bool Build(Universe u, StationType type, int key)
    {
        var r = u.Rules;
        var parts = MapParts.Of(u);
        var sectors = parts.IsSplit ? parts.SectorsOf(key) : u.Sectors.Keys.ToList();
        Sector? sector = null; Vec2? spot = null;
        foreach (var c in sectors.Select(id => u.Sectors[id]).Where(c => !Bandits.HoldsSector(u, c))
                     .OrderBy(c => StationProtection.CountEconomic(u, c)).ThenBy(c => c.Id.Value))
        {
            spot = StationLifecycleSystem.FindFreeSpot(u, c, type.Radius);
            if (spot is not null) { sector = c; break; }
        }
        if (sector is null || spot is null) return false;
        float cost = type.BuildCost * r.StationBuildCostFactor;
        var id = u.NewStationId();
        var st = StationFactory.Create(u, id, type, StationFactory.BuiltName(u, type, sector.Id), sector.Id, spot.Value, u.FreeActor);
        float cash = MathF.Max(ConstructionRules.NewStationCredits, WorkingCapital.Of(u, st) * MathF.Max(0f, r.YardRescueCashShare));
        string source;
        if (TraderFund.Active(u) && TraderFund.Balance(u) >= cost + cash)
        {
            WelleLState.Of(u).Fund -= cost + cash;
            source = "fund";
        }
        else
        {
            var cands = Investors.ForStation(u, cost + cash + r.InvestorReserve);
            if (Investors.Draw(u, cands) is not { } inv) return false;
            var owner = inv.Ship is { } payer ? ActorRules.Promote(u, payer) : inv.Holder;
            st.Owner = owner;
            inv.Account(u).Credits -= cost + cash;
            inv.Invested(cost + cash);
            u.Events.Publish(new InvestorChosen("station", inv.Source, inv.Holder, inv.Class, cost, cands.Count));
            source = "investor";
        }
        st.Credits = cash;
        st.BankruptcyProtected = true;
        u.AddStation(st);
        u.LastStationBuildTick = u.Tick;
        u.NotifyStationBuilt(st);
        u.Events.Publish(new YardRescued(st.Id, sector.Id, source, cost,
            $"Neue Werft {st.Name}: kein Kartenteil bleibt ohne Werft ({(source == "fund" ? "Händlerfonds" : "Investor")}, {cost:0} Cr)."));
        return true;
    }
}

/// <summary>
/// Welle N (B3c): Betriebsgeld für eigene Wirtschaftsstationen des Spielers. Befund Test 31: Median-Kasse der Spielerstationen 9 Cr bei 8,7 Mio. in der
/// Spielerkasse — sie konnten keine Händler bezahlen, die Warenkette stand. Aufgefüllt wird bis <see cref="EconomyRules.PlayerStationOperatingShare"/> ×
/// Betriebskapital (die Stationen geben nur Geld <em>über</em> dem Betriebskapital an den Spieler ab — kein Kreislauf), höchstens
/// <see cref="EconomyRules.PlayerStationOperatingPerDay"/> je Station und Tag, nie unter den Vorrat der Behörden (Welle C). Umbuchung (<see cref="StationCashMoved"/>).
/// </summary>
public static class PlayerStationOperating
{
    public static float Target(Universe u, Station st) => WorkingCapital.Of(u, st) * MathF.Max(0f, u.Rules.PlayerStationOperatingShare);

    public static bool Applies(Universe u, Station st) =>
        st.Owner == u.PlayerActor && !st.IsBuildSite && !st.Dormant && st.Market.Count > 0 && st.Production.Count > 0
        && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government == GovernmentKind.None;   // auch Werften (Bausatz-Rezept): Welle D füllt nur ihre Regale

    public static void Step(Universe u, int dt)
    {
        var r = u.Rules;
        if (!r.PlayerStationOperating || u.PlayerActor.Value == 0) return;
        var wallet = u.PlayerWallet;
        float cap = r.PlayerStationOperatingPerDay * dt / MathF.Max(1f, r.DayTicks);
        float keep = PlayerUpkeepOrder.Reserve(u);
        if (wallet.Credits <= keep + 1f) return;
        foreach (var st in u.StationsById())
        {
            if (st.Owner != u.PlayerActor || !Applies(u, st)) continue;
            float need = Target(u, st) - st.Credits;
            if (need <= 1f) continue;
            float amount = MathF.Min(MathF.Min(need, cap), wallet.Credits - keep);
            if (amount <= 1f) return;
            using (MoneyScope.Enter(wallet, MoneyCat.Transfer, () => st.Name)) wallet.Credits -= amount;
            st.Credits += amount;
            Profitability.Transfer(st.Profit, amount);
            u.Events.Publish(new StationCashMoved(st.Id, amount));
        }
    }

    /// <summary>Anzeigezeile („Deine Fraktion“): wie viele Stationen unter dem Betriebsgeld-Ziel liegen.</summary>
    public static string Line(Universe u)
    {
        if (!u.Rules.PlayerStationOperating) return "";
        int n = 0, low = 0;
        foreach (var st in u.Stations.Values)
        {
            if (!Applies(u, st)) continue;
            n++;
            if (st.Credits < Target(u, st) * 0.5f) low++;
        }
        if (n == 0) return "";
        return $"Betriebsgeld eigener Stationen: bis {r(u.Rules.PlayerStationOperatingShare)} des Betriebskapitals, höchstens {u.Rules.PlayerStationOperatingPerDay:0} Cr je Station und Tag — {low} von {n} knapp";
        static string r(float v) => $"{v * 100f:0} %";
    }
}

public sealed class PlayerStationOperatingSystem : ISimSystem
{
    public const int Interval = 50;
    public void Step(Universe u, int dt) => PlayerStationOperating.Step(u, dt);
}

/// <summary>
/// Welle N (B4): geglättete Fiskalschwellen. Befund Test 34: mit nur einer reichen KI-Fraktion sprang die Schwelle auf 17,6 Mio. (Zielkasse = Geld ÷ Zahl der
/// Fraktionen), ohne KI fiel sie auf feste 3/10 Mio. zurück. Jetzt folgen die Schwellen dem Bezugswert höchstens
/// <see cref="EconomyRules.PlayerFiscalFollowPerDay"/> je Spieltag und bleiben ohne KI-Fraktion stehen. Mitgeführt erst, sobald der Spieler einen Sektor hat.
/// </summary>
public static class FiscalSmooth
{
    public static bool Has(Universe u) => u.Rules.PlayerFiscalSmooth && u.WelleN is { FiscalFrom: > 0f } s && s.FiscalTo > s.FiscalFrom;

    public static (float From, float To) Stored(Universe u) => (u.WelleN!.FiscalFrom, u.WelleN.FiscalTo);

    public static void Update(Universe u, int dt)
    {
        var r = u.Rules;
        if (!r.PlayerFiscalSmooth || !r.PlayerFiscalRelative || u.PlayerFaction is not { } me) return;
        bool track = Has(u) || u.Sectors.Values.Any(sec => sec.Owner == me);
        if (!track) return;
        var re = PlayerFiscalReference.Compute(u);
        if (re.Factions == 0 || re.Value <= 0f) return;   // keine KI mehr: Schwellen bleiben stehen
        float from = re.Value * MathF.Max(0f, r.PlayerFiscalRelFrom);
        float to = MathF.Max(from + 1f, re.Value * r.PlayerFiscalRelTo);
        var s = WelleNState.Of(u);
        if (s.FiscalFrom <= 0f) { s.FiscalFrom = from; s.FiscalTo = to; return; }
        float k = MathF.Max(0f, r.PlayerFiscalFollowPerDay) * dt / MathF.Max(1f, r.DayTicks);
        s.FiscalFrom = Follow(s.FiscalFrom, from, k);
        s.FiscalTo = MathF.Max(s.FiscalFrom + 1f, Follow(s.FiscalTo, to, k));
    }

    static float Follow(float cur, float want, float k) => cur + Math.Clamp(want - cur, -cur * k, cur * k);
}

/// <summary>Welle N (Politik-Modul, Intervall 100, nach Welle M): Koalitionskriege verfolgen, Fiskalschwellen nachziehen, Werften retten.</summary>
public sealed class WelleNSystem : ISimSystem
{
    public const int Interval = 100;

    public void Step(Universe u, int dt)
    {
        CoalitionGrowth.Track(u);
        FiscalSmooth.Update(u, dt);
        YardRescue.Step(u);
    }
}

/// <summary>Welle N: Speichern/Laden/Hash (additiv, v17 bleibt).</summary>
public sealed class WelleNSave
{
    public List<long[]>? RivalSince { get; set; }
    public List<long[]>? YardMissingSince { get; set; }
    public List<long[]>? PlayerTook { get; set; }
    public List<long[]>? PlayerVictory { get; set; }
    public int LastDeclSectors { get; set; } = -1;
    public float LastDeclShare { get; set; } = -1f;
    public int WarStartSectors { get; set; } = -1;
    public bool CoalitionWarRunning { get; set; }
    public int StaleWars { get; set; }
    public float FiscalFrom { get; set; }
    public float FiscalTo { get; set; }
}

public static class WelleNCodec
{
    static List<long[]>? L(SortedDictionary<int, long> d) => d.Count > 0 ? d.Select(kv => new[] { (long)kv.Key, kv.Value }).ToList() : null;
    static void R(List<long[]>? l, SortedDictionary<int, long> d) { if (l is not null) foreach (var x in l) if (x.Length >= 2) d[(int)x[0]] = x[1]; }

    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleN is not { } c || (c.NpcEmpty && c.PlayerEmpty)) return;
        s.WelleN = new WelleNSave
        {
            RivalSince = L(c.RivalSince), YardMissingSince = L(c.YardMissingSince), PlayerTook = L(c.PlayerTook), PlayerVictory = L(c.PlayerVictory),
            LastDeclSectors = c.LastDeclSectors, LastDeclShare = c.LastDeclShare, WarStartSectors = c.WarStartSectors, CoalitionWarRunning = c.CoalitionWarRunning,
            StaleWars = c.StaleWars, FiscalFrom = c.FiscalFrom, FiscalTo = c.FiscalTo,
        };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleN is not { } w) return;
        var c = new WelleNState
        {
            LastDeclSectors = w.LastDeclSectors, LastDeclShare = w.LastDeclShare, WarStartSectors = w.WarStartSectors, CoalitionWarRunning = w.CoalitionWarRunning,
            StaleWars = w.StaleWars, FiscalFrom = w.FiscalFrom, FiscalTo = w.FiscalTo,
        };
        R(w.RivalSince, c.RivalSince); R(w.YardMissingSince, c.YardMissingSince); R(w.PlayerTook, c.PlayerTook); R(w.PlayerVictory, c.PlayerVictory);
        u.WelleN = c;
    }

    public static void Mix(Universe u, bool includePlayerPolitics, Action<ulong> mix)
    {
        if (u.WelleN is not { } c) return;
        if (!c.NpcEmpty)
        {
            mix(0x1F51u);
            foreach (var (k, v) in c.RivalSince) { mix((ulong)k); mix((ulong)v); }
            foreach (var (k, v) in c.YardMissingSince) { mix((ulong)k + 0x1F52u); mix((ulong)v); }
        }
        if (!includePlayerPolitics || c.PlayerEmpty) return;
        mix(0x1F53u);
        foreach (var (k, v) in c.PlayerTook) { mix((ulong)k + 0x1F54u); mix((ulong)v); }
        foreach (var (k, v) in c.PlayerVictory) { mix((ulong)k + 0x1F55u); mix((ulong)v); }
        mix((ulong)(c.LastDeclSectors + 1)); mix(BitConverter.SingleToUInt32Bits(c.LastDeclShare)); mix((ulong)(c.WarStartSectors + 1));
        mix(c.CoalitionWarRunning ? 1u : 0u); mix((ulong)c.StaleWars);
        mix(BitConverter.SingleToUInt32Bits(c.FiscalFrom)); mix(BitConverter.SingleToUInt32Bits(c.FiscalTo));
    }
}

/// <summary>
/// Welle N (A4): ehrliche Anzeige der Großkampfschiffe (Bestand/Obergrenze). Nach einem Krieg darf der Bestand über der Friedensgrenze liegen
/// (<see cref="EconomyRules.CapitalKeepInPeace"/>) — dann steht es so da statt als Widerspruch „3/1“; gebaut wird darüber nicht.
/// </summary>
public static class CapitalDisplay
{
    public static string Text(Universe u, FactionId f)
    {
        int n = CapitalOrders.CountOf(u, f), max = AiFleetScale.MaxCapital(u, f);
        if (n <= max) return $"{n}/{max}";
        return u.Rules.CapitalKeepInPeace ? $"{n}/{max} (Bestand aus dem Krieg, kein Neubau)" : $"{n}/{max} (über der Grenze)";
    }
}
