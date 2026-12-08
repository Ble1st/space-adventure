using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>Eroberung: eine Bande zieht gegen einen Sektor (Belagerung seiner Behörden).</summary>
public sealed record BanditConquestStarted(ActorId Bandit, SectorId Sector, FactionId Faction, int Ships, string Text) : SimEvent;
/// <summary>Eroberung: der Zug ist gescheitert (Zeit abgelaufen, keine Schiffe mehr, Sektor anderweitig vergeben).</summary>
public sealed record BanditConquestFailed(ActorId Bandit, SectorId Sector, FactionId Faction, string Reason, string Text) : SimEvent;
/// <summary>Eroberung: die Behörden sind gefallen, <paramref name="Stations"/> Wirtschaftsstationen haben vor der Bande kapituliert; <paramref name="Taken"/> = der Sektor gehört ihr.</summary>
public sealed record BanditSectorConquered(ActorId Bandit, SectorId Sector, FactionId Faction, int Stations, bool Taken, string Text) : SimEvent;
/// <summary>Eroberung: ein von Banden eroberter Sektor gehört nicht mehr der Bande (<paramref name="NewOwner"/> 0 = herrenlos).</summary>
public sealed record BanditSectorRetaken(SectorId Sector, FactionId Former, FactionId NewOwner, string Text) : SimEvent;

/// <summary>
/// Banditen-Eroberung (docs/BANDITEN.md „Eroberung“). Eine etablierte Bande mit Sitz wählt einen schwachen Nachbarsektor einer kriegsfähigen KI-Fraktion
/// (oder des Spielers), belagert nacheinander die Behörden des Besitzers dort (Sektor-HQ, Polizeiwache, Kleinstationen; über die bestehende
/// Belagerungsmaschine — Verteidiger, Alarm, Notschild), und wenn keine mehr steht und ein Schiff der Bande im Sektor ist, kapitulieren die
/// Wirtschaftsstationen des Besitzers dort vor der Bande (<see cref="Capitulation.Capitulate"/>); dazu ein Vorposten bzw. Sitz, der Sektor kippt über den
/// Einfluss. Rückeroberung: von der Bande übernommene Stationen kapitulieren vor dem früheren Besitzer bzw. dem Spieler (<see cref="RetakeTaker"/>), die
/// KI-Fraktion schickt Strafschiffe gezielt in den Sektor und baut danach eine Behörde. Kein Zufall außer den bestehenden Kapitulationszügen; Id-Reihenfolge.
/// Bremsen: Abklingzeit je Bande, Sperre je Sektor (kein Hin-und-her), Höchstzahl Bandensektoren, nie Sprungsektoren, nie Sektoren mit Hauptquartier,
/// nie der letzte Sektor einer Fraktion (Regel <see cref="EconomyRules.BanditConquestLastSector"/>).
/// </summary>
public static class BanditConquest
{
    public static bool Active(Universe u) => BanditSurge.Active(u) && u.Rules.BanditConquest;

    /// <summary>Behörde der Fraktion <paramref name="f"/> im Sektor (Regierungsart ≠ keine), noch stehend.</summary>
    static bool IsAuthority(Universe u, Station st, FactionId f) =>
        !st.IsBuildSite && !StationCombat.IsDown(u, st) && u.FactionOf(st) == f && StationProtection.KindOf(u, st) != GovernmentKind.None;

    /// <summary>Nächste zu belagernde Behörde: Kleinstationen zuerst (sie stehen im Weg), dann nach Stärke aufsteigend, dann Id. Null = keine mehr.</summary>
    public static Station? NextAuthority(Universe u, Sector sec, FactionId f)
    {
        Station? best = null;
        (int outpost, float strength, int id) bestKey = (int.MaxValue, float.MaxValue, int.MaxValue);
        foreach (var sid in sec.Stations.OrderBy(i => i.Value))
        {
            if (!u.Stations.TryGetValue(sid, out var st) || !IsAuthority(u, st, f)) continue;
            var key = (StationProtection.KindOf(u, st) == GovernmentKind.Outpost ? 0 : 1, StationCombat.MaxHull(u, st) + StationCombat.MaxShield(u, st), st.Id.Value);
            if (key.CompareTo(bestKey) < 0) { bestKey = key; best = st; }
        }
        return best;
    }

    static int SectorsOwned(Universe u, FactionId f) => u.Sectors.Values.Count(s => s.Owner == f);

    /// <summary>Warum <paramref name="sec"/> kein Eroberungsziel der Bande ist (null = Ziel möglich; ohne Sprungprüfung und Erreichbarkeit). Rein.</summary>
    public static string? TargetIssue(Universe u, Actor bandit, Sector sec)
    {
        var r = u.Rules;
        var f = sec.Owner;
        if (f.Value == 0) return "herrenlos (Ausbau statt Eroberung)";
        if (f.Value == bandit.Id.Value || Bandits.IsEstablished(u, f)) return "Bandensektor";
        if (JumpOnlySectors.Is(u, sec)) return "Sprungsektor";
        if (u.IsPlayerFaction(f)) { if (!r.BanditConquestPlayer) return "Spielersektor"; }
        else if (!u.IsNpcFaction(f) || !Wars.CanWage(u, f)) return "Besitzer nicht kriegsfähig";
        if (!r.BanditConquestLastSector && SectorsOwned(u, f) < 2) return "letzter Sektor des Besitzers";
        foreach (var sid in sec.Stations)
            if (u.Stations.TryGetValue(sid, out var st) && !st.IsBuildSite && u.FactionOf(st) == f && StationProtection.KindOf(u, st) == GovernmentKind.Headquarters)
                return "Hauptquartier";
        if (u.BanditSurge is { } state && state.ConquestBlocked.TryGetValue(sec.Id.Value, out var until) && u.Tick < until) return "gesperrt (eben umkämpft)";
        if (BanditSurge.OwnerWeight(u, sec, f) > r.BanditConquestMaxWeight) return "Besitzer zu stark";
        if (u.BanditSurge is { } st2) foreach (var c in st2.Campaigns.Values) if (c.Sector == sec.Id.Value) return "schon Ziel eines Eroberungszugs";
        return null;
    }

    /// <summary>
    /// Verteidigung des Sektors gegen einen Eroberungszug (rein): jede stehende Behörde der Fraktion wie in der Belagerungsschätzung (Geschütze als Waffenkraft,
    /// Schild ÷ 20, Hülle ÷ 50, Panzerung ÷ 5, × <see cref="WarInfo.SiegeStationWeight"/>) plus Polizei/Kriegsschiffe der Fraktion im Sektor.
    /// </summary>
    public static float Defence(Universe u, Sector sec, FactionId f)
    {
        float def = 0f;
        foreach (var id in sec.Stations)
        {
            if (!u.Stations.TryGetValue(id, out var st) || !IsAuthority(u, st, f)) continue;
            var d = StationCombat.DefenseOf(u, st);
            float part = StationCombat.Shield(u, st) / 20f + StationCombat.Hull(u, st) / 50f + (d?.Armor ?? 0f) / 5f;
            if (d is not null) foreach (var g in d.Guns) if (u.Modules.TryGetValue(g, out var m)) part += ShipStats.WeaponPowerOf(m);
            def += part * WarInfo.SiegeStationWeight;
        }
        foreach (var shId in u.Tracker.ParkedIn(sec.Id))
            if (u.Ships.TryGetValue(shId, out var s) && (ThreatMap.IsPolice(s) || Wars.IsWarship(s)) && u.FactionOf(s) == f) def += CombatRules.Strength(s);
        return def;
    }

    /// <summary>Stärke einer Schiffsgruppe (Summe <see cref="CombatRules.Strength(Ship)"/>).</summary>
    public static float Power(IEnumerable<Ship> ships) => ships.Sum(CombatRules.Strength);

    /// <summary>Schwächster erreichbarer Zielsektor in Reichweite des Bandengebiets (Behördenstärke + Verteidiger + Sprünge), dann Id. Rein.</summary>
    public static Sector? PickSector(Universe u, Actor bandit, Ship probe, float power = float.MaxValue)
    {
        var r = u.Rules;
        var own = BanditSurge.SectorsOf(u, bandit.Id).Select(s => s.Id).ToList();
        if (own.Count == 0) return null;
        var hops = BanditSurge.Hops(u, own, Math.Max(1, r.BanditConquestJumps));
        Sector? best = null;
        float bestScore = float.MaxValue;
        foreach (var (sid, h) in hops.OrderBy(kv => kv.Key.Value))
        {
            if (h == 0 || !u.Sectors.TryGetValue(sid, out var sec) || TargetIssue(u, bandit, sec) is not null) continue;
            if (!OrderMove.Reachable(u, probe, sec.Id)) continue;
            float def = Defence(u, sec, sec.Owner);
            if (power < u.Rules.BanditConquestPowerRatio * def) continue;   // zu stark verteidigt für diese Flotte
            float score = def + 10f * h;
            if (score < bestScore) { bestScore = score; best = sec; }
        }
        return best;
    }

    /// <summary>
    /// Kriegskasse: die Bande hat Abklingzeit und Sektorgrenze frei und ein mögliches Ziel in Reichweite, aber noch zu wenige Schiffe — dann spart sie: keine
    /// Raubzüge (die Flotte bleibt heil) und kein Ausbau in fremde Sektoren (das Geld geht in Schiffe). Rein.
    /// </summary>
    public static bool Saving(Universe u, Actor a)
    {
        if (!Active(u)) return false;
        var r = u.Rules;
        if (u.Tick < r.BanditConquestAfterTicks) return false;
        var state = u.BanditSurge;
        if (state is not null && state.LastConquest.TryGetValue(a.Id.Value, out var last) && u.Tick - last < r.BanditConquestCooldownTicks) return false;
        if (state is not null && state.Campaigns.ContainsKey(a.Id.Value)) return false;
        // höchstens so lange nach dem letzten Raubzug/Zug sparen, dann darf wieder ein Raubzug (kein Dauerverzicht)
        long since = state is not null && state.LastSiege.TryGetValue(a.Id.Value, out var ls) ? Math.Max(ls, r.BanditConquestAfterTicks) : r.BanditConquestAfterTicks;
        if (u.Tick - since >= r.BanditConquestSaveTicks) return false;
        var own = BanditSurge.SectorsOf(u, a.Id);
        if (own.Count == 0 || own.Count >= r.BanditSurgeMaxSectors) return false;
        foreach (var (sid, h) in BanditSurge.Hops(u, own.Select(s => s.Id), Math.Max(1, r.BanditConquestJumps)))
            if (h > 0 && u.Sectors.TryGetValue(sid, out var sec) && TargetIssue(u, a, sec) is null) return true;
        return false;
    }

    /// <summary>Soll-Zahl der Kriegsschiffe: Grundbestand + Vermögenszuschlag der Welle, beim Sparen für eine Eroberung mindestens <see cref="EconomyRules.BanditConquestFleet"/>.</summary>
    public static int WantedWarships(Universe u, Actor a)
    {
        int n = u.Rules.BanditWarships + BanditSurge.ExtraWarships(u, a);
        return Saving(u, a) ? Math.Max(n, u.Rules.BanditConquestFleet) : n;
    }

    /// <summary>
    /// Umrüsten beim Sparen: ist die Flotte voll, aber zu schwach, und das schwere Modell bezahlbar, wird das schwächste leichte Kriegsschiff
    /// abgemustert (Abgang Grund c „refit“, kein Erlös; geparkt, nicht im Gefecht, nicht auf einem Zug), damit der nächste Kauf ein schweres wird. true = abgemustert.
    /// </summary>
    public static bool Refit(Universe u, Actor a, List<Ship> warships)
    {
        var r = u.Rules;
        if (!Saving(u, a) || warships.Count < WantedWarships(u, a) || r.BanditSurgeHeavyModel.Length == 0 || !u.ShipModels.TryGetValue(r.BanditSurgeHeavyModel, out var heavy)) return false;
        if (u.Tick - a.LastForceTick < r.BanditFleetCooldownTicks) return false;
        if (BanditSurge.Wealth(u, a) - r.BanditWarshipReserve < CombatModels.MaterialValue(u, heavy) * r.StationBuildCostFactor) return false;
        var light = warships.Where(s => s.ModelKey != heavy.Key && u.Ships.ContainsKey(s.Id) && !u.Fights.IsEngaged(s.Id) && s.Transit is null && !BanditSurge.OnCampaign(u, s))
            .OrderBy(CombatRules.Strength).ThenBy(s => s.Id.Value).FirstOrDefault();
        if (light is null) return false;
        warships.Remove(light);
        Departures.RemoveShip(u, light, DepartureReason.Unprofitable, "refit");
        return true;
    }

    /// <summary>
    /// Wache statt Einzeltropfen: solange die Bande weniger Kriegsschiffe hat, als ein Eroberungszug braucht, bleiben sie im Sitzsektor (sonst fliegen
    /// sie einzeln in den umkämpften eroberten Sektor und fallen dort nacheinander). null = wie bisher (eigener Sektor mit der höchsten Bedrohung).
    /// </summary>
    public static SectorId? PatrolSector(Universe u, Actor a, int warships, Station seat) =>
        Active(u) && warships < Math.Max(1, u.Rules.BanditConquestMinShips) ? seat.Sector : null;

    /// <summary>Startet einen Eroberungszug, wenn die Bande darf und ein Ziel hat. true = gestartet (der Raubzug wartet dann).</summary>
    public static bool TryStart(Universe u, Actor a)
    {
        if (!Active(u)) return false;
        var r = u.Rules;
        var state = BanditSurgeState.Of(u);
        if (u.Tick < r.BanditConquestAfterTicks) return false;
        if (state.LastConquest.TryGetValue(a.Id.Value, out var last) && u.Tick - last < r.BanditConquestCooldownTicks) return false;
        if (BanditSurge.SectorsOf(u, a.Id).Count >= r.BanditSurgeMaxSectors) return false;
        var ready = u.ShipsById().Where(s => Wars.IsWarship(s) && s.Owner == a.Id && BanditSurge.Ready(u, s)).ToList();
        int guard = Math.Max(0, r.BanditSurgeHomeGuard);
        if (ready.Count - guard < Math.Max(1, r.BanditConquestMinShips)) return false;
        // die stärksten Schiffe ziehen los (Stärke absteigend, dann Id), die Wache bleibt
        var team = ready.OrderByDescending(CombatRules.Strength).ThenBy(s => s.Id.Value).Take(Math.Min(Math.Max(1, r.BanditConquestShips), ready.Count - guard)).ToList();
        if (PickSector(u, a, team[0], Power(team)) is not { } sec) return false;
        var f = sec.Owner;
        var camp = new BanditCampaign { Since = u.Tick, Sector = sec.Id.Value, Faction = f.Value };
        var first = NextAuthority(u, sec, f);
        foreach (var s in team)
        {
            bool ok = first is not null
                ? Commands.Give(u, s, new AssaultCommand(sec.Id, first.Id), out _, ignoreCapacity: true)
                : Commands.Give(u, s, new PatrolCommand(new[] { sec.Id }), out _, ignoreCapacity: true);
            if (ok) camp.Ships.Add(s.Id.Value);
        }
        if (camp.Ships.Count == 0) return false;
        camp.Target = first?.Id.Value ?? 0;
        state.Campaigns[a.Id.Value] = camp;
        state.LastConquest[a.Id.Value] = u.Tick;
        state.LastSiege[a.Id.Value] = u.Tick;   // ein Zug zählt wie ein Raubzug (kein zweiter gleich danach)
        NoteBesieged(u, state, f, a.Id, bump: true);
        u.Events.Publish(new BanditConquestStarted(a.Id, sec.Id, f, camp.Ships.Count,
            $"{u.ActorName(a.Id)} zieht mit {camp.Ships.Count} Kriegsschiffen aus, um {sec.Name} zu erobern."));
        return true;
    }

    /// <summary>Raubzug-Buchhaltung des Opfers (Strafexpedition): die Eroberung zählt sofort als ausreichend Anlass.</summary>
    static void NoteBesieged(Universe u, BanditSurgeState state, FactionId f, ActorId bandit, bool bump)
    {
        if (!u.IsNpcFaction(f)) return;
        state.Besieged[f.Value] = u.Tick;
        state.BesiegedBy[f.Value] = bandit.Value;
        if (bump) state.BesiegedCount[f.Value] = Math.Max(state.BesiegedCount.GetValueOrDefault(f.Value) + 1, Math.Max(1, u.Rules.BanditSurgeCounterSieges));
    }

    /// <summary>Ein Schritt eines laufenden Eroberungszugs.</summary>
    public static void StepCampaign(Universe u, Actor a, BanditCampaign c)
    {
        var r = u.Rules;
        var state = BanditSurgeState.Of(u);
        var sid = new SectorId(c.Sector);
        var f = new FactionId(c.Faction);
        // Schiffe, die zur Versorgung heim müssen, bleiben im Zug (sie kehren repariert zurück); aus dem Zug fallen nur zerstörte/fremde Schiffe
        c.Ships.RemoveAll(id => !u.Ships.TryGetValue(new ShipId(id), out var s) || s.Owner != a.Id);
        foreach (var id in c.Ships)
        {
            var s = u.Ships[new ShipId(id)];
            if (!u.Fights.IsEngaged(s.Id) && !s.Emergency && s.Command is not ReturnCommand && NavySystem.NeedsBase(u, s))
                Commands.Give(u, s, new ReturnCommand(), out _, ignoreCapacity: true);
        }
        if (!u.Sectors.TryGetValue(sid, out var sec)) { Fail(u, a, c, "Sektor fehlt"); return; }
        bool ownerOk = sec.Owner == f || sec.Owner.Value == a.Id.Value;
        if (!ownerOk) { Fail(u, a, c, "Sektor hat den Besitzer gewechselt"); return; }
        if (c.Ships.Count == 0) { Fail(u, a, c, "keine Schiffe mehr"); return; }
        if (u.Tick - c.Since >= r.BanditConquestMaxTicks) { Fail(u, a, c, "Zeit abgelaufen"); return; }
        NoteBesieged(u, state, f, a.Id, bump: false);
        var next = NextAuthority(u, sec, f);
        if (next is not null)
        {
            c.Target = next.Id.Value;
            foreach (var id in c.Ships)
            {
                var s = u.Ships[new ShipId(id)];
                if (u.Fights.IsEngaged(s.Id) || s.Emergency || s.Command is ReturnCommand || NavySystem.NeedsBase(u, s)) continue;
                if (s.Command is AssaultCommand ac && ac.Station == next.Id) continue;
                Commands.Give(u, s, new AssaultCommand(sec.Id, next.Id), out _, ignoreCapacity: true);
            }
            return;
        }
        c.Target = 0;
        bool present = c.Ships.Any(id => u.Ships.TryGetValue(new ShipId(id), out var s) && s.Transit is null && s.Sector == sec.Id && !NavySystem.NeedsBase(u, s));
        if (present) { Surrender(u, a, c, sec, f); return; }
        foreach (var id in c.Ships)
        {
            var s = u.Ships[new ShipId(id)];
            if (u.Fights.IsEngaged(s.Id) || s.Emergency || s.Command is ReturnCommand || NavySystem.NeedsBase(u, s)) continue;
            if (s.Command is PatrolCommand pc && pc.Sectors.Count == 1 && pc.Sectors[0] == sec.Id) continue;
            Commands.Give(u, s, new PatrolCommand(new[] { sec.Id }), out _, ignoreCapacity: true);
        }
    }

    static void End(Universe u, Actor a, BanditCampaign c)
    {
        var state = BanditSurgeState.Of(u);
        foreach (var id in c.Ships)
            if (u.Ships.TryGetValue(new ShipId(id), out var s) && s.Command is AssaultCommand or PatrolCommand && !u.Fights.IsEngaged(s.Id))
                Commands.Cancel(u, s, "Eroberungszug beendet");
        state.Campaigns.Remove(a.Id.Value);
        state.ConquestBlocked[c.Sector] = u.Tick + Math.Max(0, u.Rules.BanditConquestRetryTicks);
    }

    static void Fail(Universe u, Actor a, BanditCampaign c, string reason)
    {
        End(u, a, c);
        string name = u.Sectors.TryGetValue(new SectorId(c.Sector), out var sec) ? sec.Name : "?";
        u.Events.Publish(new BanditConquestFailed(a.Id, new SectorId(c.Sector), new FactionId(c.Faction), reason,
            $"Eroberungszug von {u.ActorName(a.Id)} gegen {name} gescheitert ({reason})."));
    }

    /// <summary>
    /// Die Behörden sind gefallen: alle Wirtschaftsstationen der Fraktion im Sektor kapitulieren vor der Bande (Besitz, Kasse, Lager gehen über — wie jede
    /// Kapitulation, kein neues Geld); ein Vorposten bzw. Sitz aus Fonds und Kasse (Baukosten × Ausbaufaktor, nur wenn bezahlbar); Sektorkontrolle sofort.
    /// </summary>
    static void Surrender(Universe u, Actor a, BanditCampaign c, Sector sec, FactionId f)
    {
        var r = u.Rules;
        var state = BanditSurgeState.Of(u);
        int n = 0;
        foreach (var sid in sec.Stations.OrderBy(i => i.Value).ToList())
        {
            if (!u.Stations.TryGetValue(sid, out var st) || st.IsBuildSite || st.Immortal || u.FactionOf(st) != f) continue;
            if (StationProtection.KindOf(u, st) != GovernmentKind.None) continue;
            Capitulation.Capitulate(u, st, a.Id, a.Id);
            state.Captured[st.Id.Value] = f.Value;
            n++;
        }
        // Vorposten/Sitz (wie der Ausbau der Welle), nur wenn bezahlbar
        if (BanditSurge.TypeFor(u, a, sec, BanditSurge.SectorsOf(u, a.Id).Count) is { } type)
        {
            float cost = type.BuildCost * r.BanditSurgeExpandCostFactor;
            if (BanditSurge.Wealth(u, a) - 2000f >= cost && (Bandits.Spot(u, sec, type.Radius) ?? StationLifecycleSystem.FindFreeSpot(u, sec, type.Radius)) is { } p)
            {
                float fromTreasury = BanditSurge.Pay(u, a, cost, "conquest");
                if (fromTreasury > 0f) u.Events.Publish(new TreasuryUpkeep(a.Id, "bandit_build", fromTreasury, 0f));
                var stId = u.NewStationId();
                var st = StationFactory.Create(u, stId, type, StationFactory.BuiltName(u, type, sec.Id), sec.Id, p, a.Id);
                st.Credits = 0f;
                if (StationProtection.IsHideout(u, st)) st.BankruptcyProtected = true;
                u.AddStation(st);
                u.Events.Publish(new StationBuilt(stId, sec.Id, type.Key));
            }
        }
        if (SectorControl.Update(u, sec)) u.TouchAccess();
        bool taken = sec.Owner.Value == a.Id.Value;
        if (taken) state.Conquered[sec.Id.Value] = new ConqueredSector { Faction = f.Value, Bandit = a.Id.Value, Since = u.Tick };
        End(u, a, c);
        string owner = u.Factions.TryGetValue(f, out var fo) ? fo.Name : "?";
        string text = taken
            ? $"{u.ActorName(a.Id)} erobert {sec.Name} von {owner} — {n} Station{(n == 1 ? "" : "en")} kapitulieren."
            : $"{u.ActorName(a.Id)} zerschlägt die Behörden von {owner} in {sec.Name} — {n} Station{(n == 1 ? "" : "en")} kapitulieren.";
        u.Events.Publish(new BanditSectorConquered(a.Id, sec.Id, f, n, taken, text));
    }

    /// <summary>
    /// Je Schritt: übernommene Stationen, die nicht mehr der Bande gehören, austragen; eroberte Sektoren prüfen — gehalten: die Strafexpedition des früheren
    /// Besitzers bleibt wach; nicht mehr gehalten: Meldung, Sperre, Behörde neu bauen (KI, aus verfügbarem Geld).
    /// </summary>
    public static void Housekeeping(Universe u)
    {
        if (!Active(u) || u.BanditSurge is not { } state) return;
        foreach (var (stId, _) in state.Captured.ToList())
            if (!u.Stations.TryGetValue(new StationId(stId), out var st) || !Bandits.IsEstablished(u, st.Owner)) state.Captured.Remove(stId);
        foreach (var (secId, cq) in state.Conquered.ToList())
        {
            if (!u.Sectors.TryGetValue(new SectorId(secId), out var sec)) { state.Conquered.Remove(secId); continue; }
            var f = new FactionId(cq.Faction);
            if (Bandits.HoldsSector(u, sec))
            {
                NoteBesieged(u, state, f, sec.Owner.Value != 0 ? new ActorId(sec.Owner.Value) : new ActorId(cq.Bandit), bump: false);
                if (u.IsNpcFaction(f)) state.BesiegedCount[f.Value] = Math.Max(state.BesiegedCount.GetValueOrDefault(f.Value), Math.Max(1, u.Rules.BanditSurgeCounterSieges));
                continue;
            }
            state.Conquered.Remove(secId);
            state.ConquestBlocked[secId] = u.Tick + Math.Max(0, u.Rules.BanditConquestRetryTicks);
            string who = sec.Owner.Value == 0 ? "niemand" : u.Factions.TryGetValue(sec.Owner, out var no) ? no.Name : "?";
            string text = sec.Owner == f
                ? $"{who} erobert {sec.Name} von den Banden zurück."
                : $"Die Banden verlieren {sec.Name} (jetzt: {who}).";
            u.Events.Publish(new BanditSectorRetaken(sec.Id, f, sec.Owner, text));
            if (sec.Owner == f && u.IsNpcFaction(f)) RebuildAuthority(u, f, sec);
        }
    }

    /// <summary>Die zurückerobernde KI-Fraktion baut eine fertige Sektor-Behörde aus verfügbarem Geld (sonst keine).</summary>
    static void RebuildAuthority(Universe u, FactionId f, Sector sec)
    {
        var r = u.Rules;
        if (!r.BanditConquestRebuildAuthority || !u.StationTypes.TryGetValue(r.BanditConquestAuthorityType, out var t) || !u.Actors.TryGetValue(f, out var a)) return;
        if (sec.Stations.Any(i => u.Stations.TryGetValue(i, out var st) && u.FactionOf(st) == f && StationProtection.KindOf(u, st) is GovernmentKind.SectorHq or GovernmentKind.Headquarters)) return;
        float cost = t.BuildCost * r.StationBuildCostFactor;
        if (FactionViability.Spendable(u, a) < cost) return;
        if (StationLifecycleSystem.FindFreeSpot(u, sec, t.Radius) is not { } spot) return;
        a.Treasury.Credits -= cost;
        u.Events.Publish(new TreasuryUpkeep(a.Id, "conquest_rebuild", cost, 0f));
        var id = u.NewStationId();
        var st2 = StationFactory.Create(u, id, t, StationFactory.BuiltName(u, t, sec.Id), sec.Id, spot, a.Id);
        st2.Credits = 0f;
        u.AddStation(st2);
        u.Events.Publish(new StationBuilt(id, sec.Id, t.Key));
        if (SectorControl.Update(u, sec)) u.TouchAccess();
    }

    /// <summary>
    /// Sofort-Eroberung für Tests/Selbsttest: die Behörden der Besitzerfraktion fallen (Abgang Grund a „siege“), dann kapitulieren die Wirtschaftsstationen
    /// wie am Ende eines Eroberungszugs.
    /// </summary>
    public static void Conquer(Universe u, Actor bandit, Sector sec)
    {
        var f = sec.Owner;
        foreach (var sid in sec.Stations.OrderBy(i => i.Value).ToList())
            if (u.Stations.TryGetValue(sid, out var st) && u.FactionOf(st) == f && !st.IsBuildSite && StationProtection.KindOf(u, st) != GovernmentKind.None)
                Departures.RemoveStation(u, st, DepartureReason.Destroyed, "siege");
        Surrender(u, bandit, new BanditCampaign { Sector = sec.Id.Value, Faction = f.Value, Since = u.Tick }, sec, f);
    }

    /// <summary>Hält eine Bande gerade einen Sektor, den sie <paramref name="f"/> abgenommen hat?</summary>
    public static bool HeldFrom(Universe u, FactionId f)
    {
        if (u.BanditSurge is not { Conquered.Count: > 0 } state) return false;
        foreach (var (sid, cq) in state.Conquered)
            if (cq.Faction == f.Value && u.Sectors.TryGetValue(new SectorId(sid), out var sec) && Bandits.HoldsSector(u, sec)) return true;
        return false;
    }

    /// <summary>Von Banden gehaltene Sektoren, die <paramref name="f"/> gehörten (Id-Reihenfolge).</summary>
    public static List<SectorId> LostSectors(Universe u, FactionId f)
    {
        var l = new List<SectorId>();
        if (u.BanditSurge is not { Conquered.Count: > 0 } state) return l;
        foreach (var (sid, cq) in state.Conquered)
            if (cq.Faction == f.Value && u.Sectors.TryGetValue(new SectorId(sid), out var sec) && Bandits.HoldsSector(u, sec)) l.Add(sec.Id);
        return l;
    }

    /// <summary>Rückeroberung: Ersatzkauf eines Strafschiffs über die Expeditionsgrenze hinaus, solange ein Sektor gehalten wird (Abklingzeit).</summary>
    public static bool RetakeBuyAllowed(Universe u, FactionId f, int have)
    {
        if (!Active(u) || !HeldFrom(u, f) || have >= u.Rules.BanditSurgeCounterShips) return false;
        var state = BanditSurgeState.Of(u);
        return !state.RetakeBuy.TryGetValue(f.Value, out var last) || u.Tick - last >= u.Rules.BanditConquestRetakeBuyTicks;
    }

    /// <summary>
    /// Rückeroberung (für <see cref="Capitulation.TakerFor"/>): eine von der Bande übernommene Station kapituliert vor dem Spieler bzw. vor der KI-Fraktion,
    /// der sie gehörte. null = keine solche Station oder anderer Angreifer.
    /// </summary>
    public static ActorId? RetakeTaker(Universe u, Station st, ActorId attacker)
    {
        if (!Active(u) || !u.Rules.BanditConquestRetake || u.BanditSurge is not { Captured.Count: > 0 } state) return null;
        if (!state.Captured.TryGetValue(st.Id.Value, out var former) || !Bandits.IsEstablished(u, st.Owner) || StationProtection.IsHideout(u, st)) return null;
        if (!u.Actors.TryGetValue(attacker, out var a)) return null;
        if (a.Kind == ActorKind.Player) return attacker;
        var ff = new FactionId(former);
        if (u.FactionOf(attacker) == ff && u.IsNpcFaction(ff) && u.Actors.ContainsKey(ff)) return (ActorId)ff;
        return null;
    }

    /// <summary>Ist die Station eine von Banden übernommene (für Anzeige/Tests)?</summary>
    public static bool IsCaptured(Universe u, Station st) => u.BanditSurge is { Captured.Count: > 0 } s && s.Captured.ContainsKey(st.Id.Value);

    /// <summary>Anzeigezusatz der Bandenzeile: „· Eroberungszug gegen X · erobert: A, B“ (leer ohne Eroberung).</summary>
    public static string Line(Universe u, ActorId id)
    {
        if (!Active(u) || u.BanditSurge is not { } state) return "";
        string s = "";
        if (state.Campaigns.TryGetValue(id.Value, out var c) && c.Sector != 0 && u.Sectors.TryGetValue(new SectorId(c.Sector), out var cs)) s += $" · Eroberungszug gegen {cs.Name}";
        var held = state.Conquered.Where(kv => u.Sectors.TryGetValue(new SectorId(kv.Key), out var sec) && sec.Owner.Value == id.Value)
            .Select(kv => u.Sectors[new SectorId(kv.Key)].Name).ToList();
        if (held.Count > 0) s += " · erobert: " + string.Join(", ", held);
        return s;
    }

    /// <summary>Anzeige für die Fraktion, der ein Sektor genommen wurde: „an Banden verloren: X“ (leer sonst).</summary>
    public static string LostLine(Universe u, FactionId f)
    {
        var l = LostSectors(u, f);
        return l.Count == 0 ? "" : "an Banden verloren: " + string.Join(", ", l.Select(s => u.Sectors[s].Name));
    }
}
