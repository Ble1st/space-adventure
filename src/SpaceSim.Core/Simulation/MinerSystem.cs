using SpaceSim.Core.Events;
using SpaceSim.Core.Mining;
using SpaceSim.Core.Model;
using SpaceSim.Core.Trading;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Miner-KI: wählt Rohstofffeld + Abnehmerstation mit dem besten Wert pro Zeit, fliegt abstrakt zum Feld,
/// baut dort mit denselben Laserschüssen ab wie der Spieler (Nachladezeit, Trefferchance der Asteroidenklasse, zufällige
/// Brockengröße und Erzsorte, Erz stammt aus dem Asteroiden), liefert aus und verkauft, was die Station führt. Bleibt Fracht übrig,
/// fährt der Miner die nächste Station an, die sie kauft. Baut nicht ab, wenn die Mischung kaum etwas wert ist.
/// </summary>
public sealed class MinerSystem : ISimSystem
{
    /// <summary>Mindestwert der Mischung an der Zielstation relativ zu ihrem Basiswert, ab dem sich Abbau lohnt.</summary>
    public const float MinPriceFactor = 0.5f;
    public const int ThinkInterval = 10;
    /// <summary>Abschlag je weiterem Miner am selben Feld.</summary>
    public const float CrowdPenalty = 0.6f;

    public void Step(Universe u, int dt)
    {
        foreach (var ship in u.Ships.Values)
        {
            // Aufgabenfilter bleibt die Rolle, zusätzlich muss das Schiff schürfen können; fehlt das Werkzeug, wird das Schiff freigegeben
            if (ship.Role != ShipRole.Miner) continue;
            if (FuelPriority.WaitsInEmergency(u, ship)) continue;   // Welle F (2): Notfall-Ebene führt, Schürfen ruht
            if (u.Fights.IsEngaged(ship.Id)) continue;   // Phase 24: im Gefecht gesperrt
            if (!ship.Has(Capability.Mining)) { JobRelease.Release(u, ship); continue; }

            if (ship.Transit is { } t)
            {
                if (u.Tick >= t.ArrivalTick) Arrive(u, ship, t);
                continue;
            }
            switch (ship.MinePhase)
            {
                case MinePhase.Idle:
                    if (u.Tick < ship.NextThinkTick) break;
                    if (NpcRepair.Seek(u, ship)) break;   // Phase 26: schwer beschädigt (leerer Laderaum) — erst zur Reparatur
                    if (!PickOrder(u, ship))
                    {
                        if (ship.IdleSince < 0) ship.IdleSince = u.Tick;
                        ship.NextThinkTick = u.Tick + TraderSystem.IdleBackoff(u, ship) + ship.Id.Value % 7;
                    }
                    break;
                case MinePhase.Mining: Mine(u, ship); break;
            }
        }
    }

    /// <summary>Erwarteter Erlös einer Einheit der Mischung dieser Klasse an dieser Station (Preise der Waren, die sie kauft).</summary>
    static float MixValue(Universe u, AsteroidClass cls, Station st) => MixValue(u, cls, st, cls.Yields.Sum(y => y.Weight));

    /// <summary>Welle J (4): wie oben mit vorab summiertem Gewicht (gleiche Summe, gleiche Rechnung; der Markteintrag wird nur einmal gesucht).</summary>
    static float MixValue(Universe u, AsteroidClass cls, Station st, float total)
    {
        if (total <= 0f) return 0f;
        float value = 0f;
        foreach (var y in cls.Yields)
            if (st.Market.TryGetValue(y.Good, out var e) && st.AcceptableUnits(e, u.Rules) >= 5f) value += y.Weight / total * e.Price;
        return value;
    }

    /// <summary>
    /// Bester Abbauauftrag für dieses Schiff jetzt (Phase 6 auch für die Aufgabenwahl, <see cref="MineJob"/>): Auftrag, Arbeitspunkt am Feld
    /// und Bewertung = Wert einer Einheit der Mischung je Tick Umlaufzeit, gemindert durch Gedränge am Feld. Reine Auswertung.
    /// Die Abbaurate berücksichtigt die Laserstufe des Schiffs (bei Stufe 1 wie bisher).
    /// </summary>
    [ThreadStatic] static Dictionary<AsteroidClass, float>? t_basis;
    // Welle J (4, Rechenzeit): je Aufruf und Gesteinsklasse die Stationen (in der Aufzählreihenfolge) mit Mischungswert > 0 — Stationen ohne Erzhandel
    // (bei ~900 Spielerstationen fast alle) haben Wert 0, ihre Bewertung wäre nie > 0 und damit nie gewählt
    [ThreadStatic] static Dictionary<AsteroidClass, List<(Station St, float Value)>>? t_oreStations;
    [ThreadStatic] static HashSet<AsteroidClass>? t_oreDone;
    [ThreadStatic] static Dictionary<(SectorId, int), int>? t_crowd;

    // Welle J (4, Rechenzeit): Stationen (in der Aufzählreihenfolge von u.Stations) mit Markteintrag für mindestens eine Erzart der Klasse — nur sie können
    // einen Mischungswert > 0 haben. Gültig, solange der Handelsindex jeder dieser Waren derselbe ist (er baut bei jeder Struktur- oder Eintragsänderung neue
    // Listen; ohne Neuaufbau ist auch die Stationsmenge und ihre Reihenfolge unverändert).
    sealed class OreHolderCache { public object[] Keys = Array.Empty<object>(); public readonly List<Station> List = new(); }
    [ThreadStatic] static Dictionary<AsteroidClass, OreHolderCache>? t_oreHolders;

    static List<Station> OreHolders(Universe u, AsteroidClass cls)
    {
        var all = t_oreHolders ??= new Dictionary<AsteroidClass, OreHolderCache>();
        if (!all.TryGetValue(cls, out var c)) all[cls] = c = new OreHolderCache();
        var keys = new object[cls.Yields.Count];
        for (int i = 0; i < keys.Length; i++) keys[i] = u.StationsTrading(cls.Yields[i].Good);
        bool same = keys.Length == c.Keys.Length;
        for (int i = 0; same && i < keys.Length; i++) same = ReferenceEquals(keys[i], c.Keys[i]);
        if (same) return c.List;
        c.List.Clear();
        var holders = new HashSet<Station>(ReferenceEqualityComparer.Instance);
        foreach (var k in keys) foreach (var st in (IReadOnlyList<Station>)k) holders.Add(st);
        foreach (var st in u.Stations.Values) if (holders.Contains(st)) c.List.Add(st);
        c.Keys = keys;
        return c.List;
    }

    public static (MineOrder? Order, Vec2 FieldPos, float Score) BestMine(Universe u, Ship ship)
    {
        var shipSize = Docking.SizeOf(u, ship);   // Phase 30
        var basisOf = t_basis ??= new Dictionary<AsteroidClass, float>();
        basisOf.Clear();
        var oreStations = t_oreStations ??= new Dictionary<AsteroidClass, List<(Station, float)>>();
        foreach (var l in oreStations.Values) l.Clear();
        var oreDone = t_oreDone ??= new HashSet<AsteroidClass>();
        oreDone.Clear();
        var crowdOf = t_crowd ??= new Dictionary<(SectorId, int), int>();
        crowdOf.Clear();
        foreach (var other in u.Ships.Values)
            if (other != ship && other.Order is MineOrder mo) crowdOf[(mo.Sector, mo.Field)] = crowdOf.GetValueOrDefault((mo.Sector, mo.Field)) + 1;
        MineOrder? best = null;
        Vec2 bestFieldPos = default;
        float bestScore = 0f;
        var profile = GateAccess.ProfileOf(u, ship);   // Phase 10: Gate-Zugang des Schiffs
        var laden = profile with { Laden = true };     // ausgeliefert wird beladen (Embargo)
        var limits = AutoLimitRules.Of(ship);          // Phase 12: Reichweite eines Automatikauftrags (KI ohne Befehl: keine)
        // Welle D (1): Treibstoffpreis für eigene Schiffe (0 = ohne Treibstoffrechnung, wie bisher)
        float fuelPrice = 0f; GoodId? fuelGood = null;
        if (u.Rules.PlayerMinerFuelCost && u.PlayerActor.Value != 0 && ship.Owner == u.PlayerActor && Refuel.Active(u) && Refuel.ActiveFuel(ship) is { } fg && ship.Stats.FuelUsePerUnit > 0f)
        { fuelGood = fg; fuelPrice = Refuel.FuelPrice(u, ship, fg); }
        foreach (var sector in u.Sectors.Values)
        {
            if (!u.IsReachable(ship.Sector, sector.Id, profile)) continue;
            if (limits is not null && !AutoLimitRules.InRange(u, limits, sector.Id)) continue;
            for (int fi = 0; fi < sector.Fields.Count; fi++)
            {
                var field = sector.Fields[fi];
                if (!u.AsteroidClasses.TryGetValue(field.ClassKey, out var cls) || !Belt.HasOre(sector, field, 1f)) continue;

                // Phase 6: Laserstufe des Schiffs (Trefferchance und Brockengröße); Stufe 1 = bisherige Rate
                float orePerTick = ContactMining.OrePerSecond(ship.Stats, cls) * SimClock.TickInterval;   // Phase 29: Laser oder Kontaktwerkzeug (das bessere)
                float mineTicks = ship.CapacityVolumeFor(GoodForm.Solid) / MathF.Max(0.01f, orePerTick);   // Erz ist fest
                if (!basisOf.TryGetValue(cls, out float basis)) basisOf[cls] = basis = cls.MeanBasePrice(u);
                // Gedränge am Feld mindert den Wert: Jeder weitere Miner teilt sich dieselben Asteroiden und drückt den Preis (Herdenschutz)
                int crowd = crowdOf.GetValueOrDefault((sector.Id, fi));   // Welle J (4): einmal je Aufruf gezählt (gleiche Zahl)
                float crowding = 1f / (1f + CrowdPenalty * crowd);
                // Punkt 13 (Rechenzeit): Anflug zum Feld und Arbeitspunkt hängen nicht an der Station — einmal je Feld (bei Bedarf) statt je Station
                var workPoint = field.WorkPoint(ship.Id);
                float toField = float.NaN;
                if (oreDone.Add(cls))
                {
                    if (!oreStations.TryGetValue(cls, out var build)) oreStations[cls] = build = new List<(Station, float)>();
                    // Phase 17: Mischungswert je Klasse und Station nur einmal je Aufruf (reine Funktion; Felder gleicher Klasse teilen ihn)
                    float wsum = cls.Yields.Sum(y => y.Weight);
                    if (wsum > 0f) foreach (var st0 in OreHolders(u, cls)) { float v0 = MixValue(u, cls, st0, wsum); if (v0 > 0f) build.Add((st0, v0)); }
                }
                foreach (var (st, value) in oreStations[cls])
                {
                    if (limits is not null && !AutoLimitRules.InRange(u, limits, st.Sector)) continue;
                    if (!Docking.Allows(st, shipSize)) continue;   // Phase 30: Station groß genug
                    if (value < basis * MinPriceFactor) continue;
                    if (!TraderSystem.CanAfford(st, value, ship.CapacityVolumeFor(GoodForm.Solid))) continue;
                    if (!u.IsReachable(sector.Id, st.Sector, laden)) continue;
                    if (float.IsNaN(toField)) toField = Travel.Estimate(u, ship.Sector, ship.Position, sector.Id, workPoint, ship);
                    // Welle J (4, Rechenzeit): obere Schranke ohne Lieferweg, Risiko und Treibstoff (alle mindern nur) — kann sie das bisher Beste nicht schlagen
                    // (gewählt wird nur bei „größer“), entfällt die Schätzung des Lieferwegs; Reihenfolge unverändert, gleiche Wahl
                    if (value / (toField + mineTicks) * crowding * 1.0001f <= bestScore) continue;
                    float time = toField + mineTicks
                               + Travel.Estimate(u, sector.Id, workPoint, st.Sector, st.DockPoint(ship.Id), ship, laden);
                    // Phase 11: Risikoabschlag aus der Lagekarte — Liegezeit im Feldsektor und beladene Fahrt zur Station
                    float risk = MathF.Min(0.5f, ThreatMap.RiskOf(u, sector.Id) + ThreatMap.RouteRisk(u, sector.Id, st.Sector));
                    float score = value / time * crowding * (1f - risk);
                    // Welle D (1): eigene Schiffe rechnen die Treibstoffkosten der Runde mit (KI unverändert)
                    //   value ist der Wert je Einheit; eine Runde bringt eine Laderaumfüllung — Treibstoffkosten je Einheit der Ladung abziehen
                    if (fuelPrice > 0f)
                    {
                        float hold = MathF.Max(1f, ship.CapacityVolumeFor(GoodForm.Solid));
                        float fuelCost = Refuel.Consumption(ship, Travel.EstimateDistance(u, ship.Sector, ship.Position, sector.Id, workPoint, ship)
                            + Travel.EstimateDistance(u, sector.Id, workPoint, st.Sector, st.DockPoint(ship.Id), laden), fuelGood) * fuelPrice;
                        score = (value * crowding * (1f - risk) - fuelCost / hold) / time;
                    }
                    if (score > bestScore) { bestScore = score; bestFieldPos = workPoint; best = new MineOrder(sector.Id, fi, st.Id); }
                }
            }
        }
        return (best, bestFieldPos, bestScore);
    }

    static bool PickOrder(Universe u, Ship ship)
    {
        var (best, bestFieldPos, _) = BestMine(u, ship);
        if (best is null) return false;
        long idleBefore = ship.IdleSince;   // ein Liegenbleiber (Stuck) behält seinen Leerlauf-Beginn, sonst wird er nie aufgegeben
        ship.IdleSince = -1;
        ship.Order = best;
        ship.MinePhase = MinePhase.GoingToField;
        // Phase 4b: Treibstoff für die Fahrt zum Feld sichern (Tankstopp unterwegs oder Notkauf)
        var plan = Refuel.PrepareTrip(u, ship, best.Sector, bestFieldPos);
        if (plan == Refuel.TripPlan.FuelStop) return true;   // Order ist jetzt GoToOrder zur Tankstelle, Transit läuft
        if (plan == Refuel.TripPlan.Stuck)
        {
            // pleite: nicht reisen, liegen bleiben (FleetSystem gibt das Schiff nach Leerlauf auf)
            ship.Order = null; ship.MinePhase = MinePhase.Idle; ship.IdleSince = idleBefore >= 0 ? idleBefore : u.Tick;
            return false;
        }
        Travel.Start(u, ship, best.Sector, bestFieldPos);
        return true;
    }

    static void Arrive(Universe u, Ship ship, Transit t)
    {
        u.FinishTransit(ship);
        NpcRepair.OnArrival(u, ship);   // Phase 26: angedockt an einer Station mit Reparatur — Schäden bezahlt beheben
        if (ship.Order is GoToOrder g && u.Stations.ContainsKey(g.Target))
        {
            // Tankstopp (Phase 4b): bei Ankunft volltanken; eine laufende Auslieferung wird danach an den besten Käufer neu gehangen
            var st = u.Stations[g.Target];
            Refuel.TankUp(u, ship, st);
            ship.Order = null;
            if (ship.MinePhase == MinePhase.GoingToStation && ship.Cargo.Values.Sum() > 0.001f)
            {
                var next = TradeActions.BestBuyer(u, ship, ship.Sector, ship.Position);
                if (next is not null)
                {
                    ship.Order = new MineOrder(ship.Sector, -1, next.Id);   // Feld -1: nur noch ausliefern
                    var plan = Refuel.PrepareTrip(u, ship, next.Sector, next.DockPoint(ship.Id));
                    if (plan == Refuel.TripPlan.FuelStop) return;
                    if (plan == Refuel.TripPlan.Depart)
                    {
                        Travel.Start(u, ship, next.Sector, next.DockPoint(ship.Id));
                        return;
                    }
                }
            }
            ship.Order = null;
            ship.MinePhase = MinePhase.Idle;
            ship.IdleSince = u.Tick;
            return;
        }
        if (ship.Order is not MineOrder order || !u.Stations.ContainsKey(order.DeliverTo))
        {
            ship.Order = null; ship.MinePhase = MinePhase.Idle; ship.Cargo.Clear();
            return;
        }

        if (ship.MinePhase == MinePhase.GoingToField)
        {
            ship.MinePhase = MinePhase.Mining;
            ship.ShotTimer = 0f; ship.MineAsteroid = 0;
        }
        else if (ship.MinePhase == MinePhase.GoingToStation)
        {
            var st = u.Stations[order.DeliverTo];
            if (BlackMarketNpc.Active(u) && BlackMarketNpc.OnMinerArrive(u, ship, st)) return;   // Schwarzmarkt NPC: Rest an den Hehler
            TradeActions.SellAll(u, ship, st);   // veröffentlicht je Ware ein MineDelivered

            if (ship.Cargo.Values.Sum() > 0.001f)
            {
                // Rest, den diese Station nicht kauft oder nicht bezahlen kann: nächste Station, die ihn nimmt
                var next = TradeActions.BestBuyer(u, ship, ship.Sector, ship.Position, exclude: st.Id);
                if (next != null)
                {
                    ship.Order = order with { DeliverTo = next.Id };
                    // Phase 4b: Treibstoff für die Fahrt zur nächsten Station sichern
                    var plan = Refuel.PrepareTrip(u, ship, next.Sector, next.DockPoint(ship.Id));
                    if (plan == Refuel.TripPlan.FuelStop) return;
                    if (plan == Refuel.TripPlan.Stuck)
                    {
                        ship.Order = null; ship.MinePhase = MinePhase.Idle; ship.IdleSince = u.Tick;
                        return;
                    }
                    Travel.Start(u, ship, next.Sector, next.DockPoint(ship.Id));
                    return;
                }
                if (BlackMarketNpc.TrySendMiner(u, ship, order)) return;   // Schwarzmarkt NPC (a): gesetzlose Schürfer fahren den Rest zum Hehler
                ship.Cargo.Clear();   // niemand will es: über Bord
            }
            ship.Order = null;
            ship.MinePhase = MinePhase.Idle;
            ship.IdleSince = u.Tick;
        }
    }

    static void Mine(Universe u, Ship ship)
    {
        if (ship.Order is not MineOrder order) { ship.MinePhase = MinePhase.Idle; return; }

        var sector = u.Sectors[ship.Sector];
        ResourceField? field = order.Field >= 0 && order.Field < sector.Fields.Count ? sector.Fields[order.Field] : null;
        bool cargoFull = ship.FreeVolumeForForm(u, GoodForm.Solid) < MiningRules.MinChunkUnits;   // Erz ist fest

        if (field is null || cargoFull || !Belt.HasOre(sector, field, 0.01f))
        {
            MiningAnchor.Release(u, ship, sector.Id, cargoFull ? "hold_full" : "depleted");   // Phase 32
            if (ship.Cargo.Values.Sum() > 0f)
            {
                ship.MinePhase = MinePhase.GoingToStation;
                // Phase 4b: Treibstoff für die Fahrt zur Abnehmerstation sichern
                var plan = Refuel.PrepareTrip(u, ship, u.Stations[order.DeliverTo].Sector, u.Stations[order.DeliverTo].DockPoint(ship.Id));
                if (plan == Refuel.TripPlan.FuelStop) return;
                if (plan == Refuel.TripPlan.Stuck)
                {
                    ship.Order = null; ship.MinePhase = MinePhase.Idle; ship.IdleSince = u.Tick;
                    return;
                }
                Travel.Start(u, ship, u.Stations[order.DeliverTo].Sector, u.Stations[order.DeliverTo].DockPoint(ship.Id));
            }
            else { ship.Order = null; ship.MinePhase = MinePhase.Idle; }
            return;
        }

        // Phase 29: Kontaktabbau (Bohrkopf, Schneidrad, Schneidwalze) — dieselbe Regel wie beim Spieler; der Arbeitspunkt am Feld steht am Fels (abstrakt),
        // ShotTimer dient als Fortschritt bis zur nächsten Portion
        if (ship.Stats.UsesContact)
        {
            // Phase 32: der verankerte Fels ist weg (erschöpft) — Anker lösen, am nächsten neu ansetzen
            if (ship.AnchorRock != 0 && ship.AnchorRock != ship.MineAsteroid) MiningAnchor.Release(u, ship, sector.Id, "depleted");
            var crock = PickRock(sector, field, ship);
            if (crock is null || !u.AsteroidClasses.TryGetValue(crock.ClassKey, out var ccls)) return;
            if (ship.AnchorRock != 0 && ship.AnchorRock != crock.Id) MiningAnchor.Release(u, ship, sector.Id, "depleted");
            // Spaltzange (Felsbrecher II, Steinbruch) zerlegt große Brocken zuerst, wie beim Laser
            if (ship.Stats.SplitPower > 0f && crock.Radius >= u.Rules.NpcSplitMinRadius && AsteroidSplitter.InSplitRange(u, ship, crock) && AsteroidSplitter.Split(u, sector, crock, ship.Id) is not null)
            {
                ship.MineAsteroid = 0;
                return;
            }
            // Runde 43: echter Kontakt wie beim Spieler — die Werkzeugfront steht an der Felsoberfläche (ContactMining-Geometrie). Steht das
            // Schiff noch nicht am Fels (Arbeitspunkt des Feldes, Wechsel zum nächsten Fels), fliegt es mit seinem Tempo an den Ansetzpunkt
            // (Schiffsmitte auf Radius + Werkzeugreichweite, auf der Linie Felsmitte → Schiff) — kein Sprung, und abgebaut wird nie aus der Ferne.
            if (!ApproachRock(u, ship, crock)) return;
            // Spalter nur nah: erst am Fels (Berührung) ist die Spaltreichweite erfüllt
            if (ship.Stats.SplitPower > 0f && crock.Radius >= u.Rules.NpcSplitMinRadius && u.Rules.SplitRange < MiningRules.LaserRange && AsteroidSplitter.Split(u, sector, crock, ship.Id) is not null)
            {
                ship.MineAsteroid = 0;
                return;
            }
            // Phase 32: erst verankern (abstrakt am Arbeitspunkt), dann abbauen — dieselbe Regel wie beim Spieler
            if (MiningAnchor.Active(u))
            {
                MiningAnchor.Attach(u, ship, sector.Id, crock);
                if (!MiningAnchor.Advance(u, ship, sector.Id, 1f)) return;
            }
            float progress = ship.ShotTimer;
            foreach (var (good, units) in ContactMining.Step(u, u.Rng, ship, sector, crock, ccls, ref progress, SimClock.TickInterval))
                u.Events.Publish(new ContactMined(sector.Id, ship.Id, crock.Id, crock.Position, crock.Radius, units, good));
            ship.ShotTimer = progress;
            return;
        }
        // Jeder Tick lädt die Waffe nach; ist sie bereit, fällt genau ein Schuss (nie mehrere auf einmal)
        ship.ShotTimer = MathF.Min(ship.ShotTimer + SimClock.TickInterval, MiningRules.ShotInterval + SimClock.TickInterval);
        if (ship.ShotTimer < MiningRules.ShotInterval) return;
        var rock = PickRock(sector, field, ship);
        if (rock is null || !u.AsteroidClasses.TryGetValue(rock.ClassKey, out var cls)) return;

        ship.ShotTimer -= MiningRules.ShotInterval;
        // Phase 8: Brecher (Spaltlaser) zerlegen große Brocken zuerst, damit mehrere Miner parallel arbeiten können (gleiche Regel wie der Spieler)
        if (ship.Stats.SplitPower > 0f && rock.Radius >= u.Rules.NpcSplitMinRadius && AsteroidSplitter.InSplitRange(u, ship, rock) && AsteroidSplitter.Split(u, sector, rock, ship.Id) is not null)
        {
            ship.MineAsteroid = 0;
            return;
        }
        var shot = LaserShot.Roll(u.Rng, cls, rock, ship.Stats.LaserChunkChanceMult, ship.Stats.LaserChunkSizeMult * (1f + ResearchEffects.OfShip(u, ship, ResearchEffects.Mining)));   // Forschungsboni: größere Brocken
        if (shot.Hit)
        {
            Belt.Remove(u, sector, rock, shot.Units);
            ship.Cargo[shot.Good] = ship.Cargo.GetValueOrDefault(shot.Good) + MathF.Min(shot.Units, ship.FreeUnits(u, shot.Good));   // Traktorstrahl lädt ein
        }
        u.Events.Publish(new MinerShot(sector.Id, ship.Id, rock.Id, rock.Position, rock.Radius, shot.Units, shot.Good));
    }

    /// <summary>
    /// Runde 43: Kontaktschürfer an den Fels heranführen. true = die Werkzeugfront berührt den Fels (<see cref="ContactMining.InContact"/> mit
    /// <see cref="ContactMining.ToolReach"/>), es darf abgebaut werden. Sonst fährt das Schiff in diesem Tick höchstens sein Tempo
    /// (<see cref="Travel.SpeedOf"/>, Einheiten je Tick) geradlinig auf den Ansetzpunkt zu und baut nicht ab. Ein laufender Anker an einem
    /// anderen Ort wird dabei nicht berührt (er gehört zu genau diesem Fels und hält das Schiff am Ansetzpunkt). Keine Zufallszahl.
    /// </summary>
    internal static bool ApproachRock(Universe u, Ship ship, Asteroid rock)
    {
        float reach = ContactMining.ToolReach(ship, u);
        var to = rock.Position - ship.Position;
        if (to.Length > 1e-4f && ContactMining.InContact(ship.Position, to.Normalized(), rock, reach)) return true;
        var spot = MiningAnchor.HoldPosition(ship.Position, rock, reach);
        var d = spot - ship.Position;
        float len = d.Length, step = Travel.SpeedOf(ship);
        ship.Position = len <= step ? spot : ship.Position + d * (step / len);
        to = rock.Position - ship.Position;
        return len <= step && to.Length > 1e-4f && ContactMining.InContact(ship.Position, to.Normalized(), rock, reach);
    }

    /// <summary>Asteroid im Gürtel des Feldes, auf den der Miner feuert: bleibt beim selben, bis er leer ist; sonst der nächste in Laserreichweite.</summary>
    static Asteroid? PickRock(Sector sector, ResourceField field, Ship ship)
    {
        if (ship.MineAsteroid != 0)
        {
            var current = sector.Asteroids.FirstOrDefault(a => a.Id == ship.MineAsteroid);
            if (current is { Minable: true }) return current;
        }
        // Punkt 13 (Rechenzeit): vorher sortiert nach (Abstand zur Oberfläche, Id) und der erste in Laserreichweite, sonst der erste — beides ist das erste
        // Element der Sortierung, also das Minimum nach (Abstand, Id); ohne Liste und Sortierung
        Asteroid? pick = null;
        float bestKey = 0f;
        foreach (var a in Belt.AsteroidsOf(sector, field))
        {
            float key = Vec2.Distance(a.Position, ship.Position) - a.Radius;
            if (pick is null || key < bestKey || (key == bestKey && a.Id < pick.Id)) { pick = a; bestKey = key; }
        }
        ship.MineAsteroid = pick?.Id ?? 0;
        return pick;
    }
}
