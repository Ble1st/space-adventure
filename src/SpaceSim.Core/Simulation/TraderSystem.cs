using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Trading;

namespace SpaceSim.Core.Simulation;

/// <summary>Händler-KI: sucht die beste Handelsspanne, reist abstrakt (Fahrplan) und handelt bei Ankunft.</summary>
public sealed class TraderSystem : ISimSystem
{
    /// <summary>Ticks, die ein Schiff ohne Auftrag wartet, bevor es erneut nach Geschäften sucht.</summary>
    public const int ThinkInterval = 10;

    public void Step(Universe u, int dt)
    {
        foreach (var ship in u.Ships.Values)
        {
            // Aufgabenfilter bleibt die Rolle, zusätzlich muss das Schiff Frachtraum haben; fehlt er, wird das Schiff freigegeben
            if (ship.Role != ShipRole.Trader) continue;
            if (u.Fights.IsEngaged(ship.Id)) continue;
            if (FuelPriority.WaitsInEmergency(u, ship)) continue;   // Welle F (2): Notfall-Ebene führt, Handel ruht   // Phase 24: im Gefecht gesperrt (Auftrag und Reise ruhen nicht — sie wurden beim Eintritt beendet)
            if (!ship.Has(Capability.Cargo)) { JobRelease.Release(u, ship); continue; }

            if (ship.Transit is { } t)
            {
                if (u.Tick >= t.ArrivalTick) Arrive(u, ship, t);
            }
            else if (ship.Order is null && u.Tick >= ship.NextThinkTick)
            {
                // Phase 10: Fracht ohne Auftrag (Reise wegen einer Sperre angehalten, Abnehmer weggefallen) zuerst verkaufen
                if (SellStranded(u, ship)) continue;
                if (BlackMarketNpc.Active(u) && BlackMarketNpc.TryBuyRound(u, ship)) continue;   // Schwarzmarkt NPC (b): gesetzlose Händler, selten
                DiscardUnsellable(u, ship);   // Phase 19: niemand nimmt die Fracht — nach der Frist im All abwerfen statt sie ewig mitzuschleppen
                if (NpcRepair.Seek(u, ship)) continue;   // Phase 26: schwer beschädigt (leerer Laderaum) — erst zur Reparatur
                if (!PickOrder(u, ship))
                {
                    if (ship.IdleSince < 0) ship.IdleSince = u.Tick;
                    ship.NextThinkTick = u.Tick + IdleBackoff(u, ship) + ship.Id.Value % 7;
                }
            }
        }
    }

    /// <summary>
    /// Bewertet jede Kauf-/Verkaufsstation je Ware nach Gewinn pro Tick (Spanne × Menge / Reisezeit).
    /// Bestände, die andere Händler bereits angefahren haben, gelten als reserviert; sonst würden alle auf dieselbe Route laufen.
    /// </summary>
    /// <summary>
    /// Wartezeit bis zur nächsten Suche: wächst mit der Dauer der Arbeitslosigkeit (bis zum Fünffachen). Wer lange nichts findet,
    /// muss nicht jede Sekunde den ganzen Markt durchsuchen – das spart bei vielen Schiffen den Hauptteil der Rechenzeit.
    /// </summary>
    public static int IdleBackoff(Universe u, Ship ship) =>
        ThinkInterval * (1 + (int)Math.Min(4, Math.Max(0, u.Tick - ship.IdleSince) / 100));

    /// <summary>
    /// Beste Handelsrunde für dieses Schiff jetzt (Phase 6 auch für die Aufgabenwahl, <see cref="TradeJob"/>): Auftrag und Bewertung
    /// = Gewinn nach Treibstoffkosten je Tick Reisezeit (Credits/Tick). Reine Auswertung ohne Zustandsänderung; (null, 0) = nichts lohnt.
    /// </summary>
    // Phase 17 (Leistung): wiederverwendete Puffer der Bewertung (je Thread; BestTrade ruft sich nicht selbst auf). Reine Zwischenwerte eines Aufrufs.
    [ThreadStatic] static Dictionary<(StationId, GoodId), float>? t_reserved;
    [ThreadStatic] static Dictionary<StationId, (float ToBuy, float DistToBuy, float FuelPrice)>? t_buyLeg;
    [ThreadStatic] static Dictionary<(StationId, StationId), (float ToSell, float FuelCost, float Risk)>? t_sellLeg;
    [ThreadStatic] static Dictionary<(SectorId, SectorId), (List<GateId>? Route, float Risk)>? t_risk;
    // Welle J (4): Verkaufsstationen einer Ware nach Preis absteigend (Index aufsteigend bei Gleichstand) — je Kaufstation endet die Suche beim ersten
    // Abnehmer, dessen Schranke das bisher Beste nicht mehr schlagen kann (alle folgenden sind billiger). Reiner Puffer eines Aufrufs.
    readonly record struct BuyCand(float Ub0, int Gi, int Bi, Good Good, IReadOnlyList<Station> Traders, IReadOnlyList<StockEntry> Entries, float Units, float Available, float MaxSell, float MaxCap);
    [ThreadStatic] static List<BuyCand>? t_cands;
    /// <summary>Welle J (4): Abnehmer eines Sektors mit Ladegrenze ≥ 1, nach Preis absteigend (Index aufsteigend bei Gleichstand), je Aufruf.</summary>
    sealed class LiveSells
    {
        public int Count;
        public (float NegPrice, int Index)[] Key = new (float, int)[16];
        public float[] Cap = new float[16], Suffix = new float[16];
    }
    sealed class GoodSells
    {
        public int Stamp = -1; public float MaxPrice, MaxCap;
        public LiveSells?[] BySector = new LiveSells?[16];   // je Sektor-Id
        public readonly List<int> Sectors = new();          // vorhandene Sektor-Ids aufsteigend (feste Reihenfolge)
    }
    [ThreadStatic] static Dictionary<GoodId, GoodSells>? t_goodSells;
    [ThreadStatic] static int t_callStamp;
    [ThreadStatic] static HashSet<GoodId>? t_incomingGoods;

    /// <summary>
    /// Welle J (4, Rechenzeit): je Aufruf und Ware einmal die Abnehmer, die überhaupt etwas nehmen könnten — Ladegrenze = was er annimmt (abzüglich dessen,
    /// was andere Händler schon bringen) und bezahlen kann, genau die Grenzen der Ladung in der Bewertung —, nach Sektor getrennt und nach Preis absteigend
    /// sortiert, mit dem Suffix-Maximum der Grenze (die Schranke über alle weiteren Abnehmer eines Sektors sinkt damit monoton). Reine Zwischenwerte.
    /// </summary>
    static GoodSells LiveFor(Universe u, GoodId good, IReadOnlyList<Station> traders, IReadOnlyList<StockEntry> entries, Dictionary<(StationId, GoodId), float>? incoming,
        HashSet<GoodId>? incomingGoods)
    {
        var all = t_goodSells ??= new Dictionary<GoodId, GoodSells>();
        if (!all.TryGetValue(good, out var g)) all[good] = g = new GoodSells();
        if (g.Stamp == t_callStamp) return g;
        foreach (int sk0 in g.Sectors) g.BySector[sk0]!.Count = 0;
        g.MaxPrice = 0f; g.MaxCap = 0f;
        bool anyIncoming = incoming is not null && incomingGoods is not null && incomingGoods.Contains(good);
        var rules = u.Rules;
        for (int k = 0; k < traders.Count; k++)
        {
            var ek = entries[k];
            float pk = ek.Price;
            if (pk <= 0f) continue;
            var stk = traders[k];
            float acc = stk.AcceptableUnits(ek, rules);
            if (anyIncoming) acc -= incoming!.GetValueOrDefault((stk.Id, good));
            float cap = MathF.Min(MathF.Floor(acc), MathF.Floor(MathF.Max(0f, stk.Credits) / pk));
            if (cap < 1f) continue;   // nimmt nichts an oder kann nichts bezahlen (in der Bewertung wäre load < 1)
            int sec = stk.Sector.Value;
            if (sec < 0) continue;
            if (sec >= g.BySector.Length) Array.Resize(ref g.BySector, Math.Max(sec + 1, g.BySector.Length * 2));
            var l = g.BySector[sec];
            if (l is null)
            {
                g.BySector[sec] = l = new LiveSells();
                int at = g.Sectors.BinarySearch(sec);
                g.Sectors.Insert(at < 0 ? ~at : at, sec);
            }
            if (l.Count == l.Key.Length) { int n2 = l.Key.Length * 2; Array.Resize(ref l.Key, n2); Array.Resize(ref l.Cap, n2); Array.Resize(ref l.Suffix, n2); }
            l.Key[l.Count] = (-pk, k); l.Cap[l.Count] = cap; l.Count++;
            g.MaxPrice = MathF.Max(g.MaxPrice, pk); g.MaxCap = MathF.Max(g.MaxCap, cap);
        }
        foreach (int sk1 in g.Sectors)
        {
            var l = g.BySector[sk1]!;
            if (l.Count == 0) continue;
            Array.Sort(l.Key, l.Cap, 0, l.Count);   // Schlüssel eindeutig (Index) → feste Reihenfolge
            float run = 0f;
            for (int k = l.Count - 1; k >= 0; k--) { run = MathF.Max(run, l.Cap[k]); l.Suffix[k] = run; }
        }
        g.Stamp = t_callStamp;
        return g;
    }

    // Welle J (4): Indizes der Hersteller einer Ware in der Händlerliste (StationsTrading), je Liste und Tick einmal ermittelt. Die Liste wechselt mit jeder
    // Strukturänderung (neue Liste), Rezepte ändern sich zur Laufzeit nur mit ihr — innerhalb eines Ticks und derselben Liste ist die Herstellermenge fest.
    sealed class ProducerCache { public object? List; public long Tick = long.MinValue; public int[] Index = new int[16]; public int Count; }
    [ThreadStatic] static Dictionary<GoodId, ProducerCache>? t_producers;

    static ProducerCache ProducerIndices(Universe u, GoodId good, IReadOnlyList<Station> traders)
    {
        var all = t_producers ??= new Dictionary<GoodId, ProducerCache>();
        if (!all.TryGetValue(good, out var c)) all[good] = c = new ProducerCache();
        if (ReferenceEquals(c.List, traders) && c.Tick == u.Tick) return c;
        if (c.Index.Length < traders.Count) c.Index = new int[Math.Max(traders.Count, c.Index.Length * 2)];
        int n = 0;
        for (int bi = 0; bi < traders.Count; bi++) if (traders[bi].Produces(good)) c.Index[n++] = bi;
        c.Count = n; c.List = traders; c.Tick = u.Tick;
        return c;
    }

    public static (TradeOrder? Order, float Score) BestTrade(Universe u, Ship ship)
    {
        var shipSize = Docking.SizeOf(u, ship);   // Phase 30: Andockprüfung je Paar ohne Wörterbuchsuchen
        var reserved = t_reserved ??= new Dictionary<(StationId, GoodId), float>();
        reserved.Clear();
        // Phase 17: Reisezeiten, Treibstoffkosten und Routenrisiko hängen nur an Kauf-/Verkaufsstation, nicht an der Ware — je Aufruf einmal je Station
        // bzw. Stationspaar berechnet (gleiche Formeln, gleiche Werte) statt für jede Ware erneut
        var buyLegs = t_buyLeg ??= new Dictionary<StationId, (float, float, float)>();
        var sellLegs = t_sellLeg ??= new Dictionary<(StationId, StationId), (float, float, float)>();
        buyLegs.Clear(); sellLegs.Clear();
        var risks = t_risk ??= new Dictionary<(SectorId, SectorId), (List<GateId>? Route, float Risk)>();
        risks.Clear();
        foreach (var o in u.Ships.Values)
            if (o.Order is TradeOrder to && o.Phase == TradePhase.GoingToBuy)
                reserved[(to.Buy, to.Good)] = reserved.GetValueOrDefault((to.Buy, to.Good)) + o.CapacityVolumeFor(u, to.Good) / u.Goods[to.Good].VolumePerUnit;

        // Phase 8: Baustellen nehmen nur die fehlende Menge an; was andere Händler schon dorthin fahren (unterwegs zum Kauf: ihre Kapazität,
        // unterwegs zum Verkauf: ihre Ladung), gilt als vergeben — sonst fahren alle dieselbe Lieferung und laden sie unbezahlt ab.
        // Phase 19: für alle Abnehmer (Regel ReserveIncoming) — seit kein Händler mehr über die Annahme ablädt, blieb der zweite Händler auf einer Ladung
        // sitzen, die schon ein anderer brachte, warf sie ab und verlor das Geld dafür (KI-Händler gingen reihenweise pleite)
        Dictionary<(StationId, GoodId), float>? incoming = null;
        HashSet<GoodId>? incomingGoods = null;
        t_incomingGoods?.Clear();
        bool reserveAll = u.Rules.ReserveIncoming;
        foreach (var o in u.Ships.Values)
            if (o != ship && o.Order is TradeOrder io && u.Stations.TryGetValue(io.Sell, out var target) && (reserveAll || target.IsBuildSite))
            {
                incoming ??= new Dictionary<(StationId, GoodId), float>();
                float amount = o.Phase == TradePhase.GoingToSell ? o.Cargo.GetValueOrDefault(io.Good)
                    : o.CapacityVolumeFor(u, io.Good) / u.Goods[io.Good].VolumePerUnit;
                incoming[(io.Sell, io.Good)] = incoming.GetValueOrDefault((io.Sell, io.Good)) + amount;
                (incomingGoods ??= t_incomingGoods ??= new HashSet<GoodId>()).Add(io.Good);
            }

        TradeOrder? best = null;
        float bestScore = 0f;
        // Welle J (4): Schlüssel des Besten (Ware in Aufzählreihenfolge, Kauf-, Verkaufsindex) — die sortierte Suche besucht Paare in anderer Reihenfolge;
        // bei exakt gleicher Bewertung gewinnt wie zuvor das in der alten Reihenfolge erste Paar (gleiche Wahl, gleiche Hashes)
        int bestG = int.MaxValue, bestBi = int.MaxValue, bestSi = int.MaxValue, gi = -1;
        // Phase 12: Grenzen eines Automatikauftrags (Spielerflotte: Reichweite, höchster Einkaufspreis, Rücklage); KI ohne Befehl: keine
        var limits = AutoLimitRules.Of(ship);
        // Runde 24: die Verlustkauf-Sperre gilt auch für die Spieler-Automatik (je Auftrag abschaltbar: AutoLimits.AllowLoss)
        bool planGuard = u.Rules.TraderBuyGuard && u.Rules.TraderPlanGuard && LossGuarded(ship, limits);
        // Phase 19: auch ohne Automatikgrenzen nur planen, was die eigene Kasse bezahlen kann — sonst fuhr ein mittelloses Schiff immer wieder zur
        // Kaufstation, konnte dort nichts kaufen und plante sofort neu (Leerlauf nie erreicht, nie als pleite aufgegeben)
        // Phase 20: ein KI-Händler behält eine Betriebsreserve (TraderCashReserve) — vorher setzte er die ganze Kasse auf eine Ladung, und blieb sie liegen
        // (Abnehmer pausiert), war er pleite
        float reserve = limits is null && ship.Controller == Controller.Ai ? u.Rules.TraderCashReserve : 0f;
        float spendable = limits is null ? MathF.Max(0f, u.WalletOf(ship).Credits - reserve) : AutoLimitRules.Spendable(u, ship, limits);
        float upkeepPerTick = u.Rules.TripCountsUpkeep ? u.Rules.ShipUpkeepPerTick : 0f;
        var fuelGood = Refuel.Active(u) ? Refuel.ActiveFuel(ship) : null;   // Phase 14: Treibstoff aus = keine Treibstoffkosten
        // Phase 10: Die Verkaufsfahrt geht beladen — mit diesem Profil schätzen, damit ein Embargo die Route schon hier ausschließt
        var shipProfile = GateAccess.ProfileOf(u, ship);   // Punkt 13: einmal je Aufruf (der Zustand des Schiffs ändert sich in der Bewertung nicht)
        var ladenProfile = shipProfile with { Laden = true };
        // Treibstoffpreis wie Refuel.FuelPrice (aktuelle Station, sonst Kaufstation, sonst Durchschnitt), aber nur einmal je Suche ermittelt
        float fuelHere = 0f, fuelAvg = 0f;
        if (fuelGood is { } fg)
        {
            var here = Refuel.CurrentStation(u, ship);
            if (here is not null && here.Market.TryGetValue(fg, out var he) && he.Price > 0f) fuelHere = he.Price;
            fuelAvg = Refuel.FuelPrice(u, ship, fg);
        }
        // Welle J (4, Rechenzeit): erst alle Kaufkandidaten (Ware, Herstellerstation) mit ihrer billigen oberen Schranke sammeln, dann in absteigender
        // Schranke prüfen — das bisher Beste wächst früh, der Rest fällt über dieselben Schranken weg (bei ~900 Spielerstationen kostete ein Aufruf 2 ms).
        // Die Wahl bleibt dieselbe: jede Schranke liegt echt über jeder Bewertung, die sie verdeckt, und Gleichstände entscheidet der Schlüssel der alten
        // Reihenfolge (Ware, Kauf-, Verkaufsindex).
        t_callStamp++;   // Welle J (4): Kassen-Suffixe gelten nur innerhalb dieses Aufrufs
        var cands = t_cands ??= new List<BuyCand>();
        cands.Clear();
        foreach (var good in u.Goods.Values)
        {
            gi++;
            float capacityUnits = ship.CapacityVolumeFor(good.Form) / good.VolumePerUnit;
            if (capacityUnits < 1f) continue;   // Ware passt nicht in den Laderaum (Frachtform-Regel)
            var traders = u.StationsTrading(good.Id);
            if (traders.Count < 2) continue;
            var entries = u.StationsTradingEntries(good.Id);   // Phase 17: Eintrag i = Markt der Station i (spart die Suche je Paar)
            // Punkt 13: höchster Preis der Ware (obere Schranke jeder Spanne) für die Schranke je Kaufstation unten
            var producers = ProducerIndices(u, good.Id, traders);   // Welle J (4): nur Hersteller der Ware (vorher jede handelnde Station geprüft)
            if (producers.Count == 0) continue;
            // Welle J (4): höchster Preis und höchste Ladegrenze unter den Abnehmern, die überhaupt etwas nehmen können (LiveFor) — enger als der höchste
            // Preis aller Einträge; ohne einen solchen Abnehmer gibt es für diese Ware keine Runde
            GoodSells? liveG = null;   // erst beim ersten Hersteller mit Ware (spart die Abnehmerliste für Waren ohne Angebot)
            float maxSell = 0f;
            for (int pi = 0; pi < producers.Count; pi++)
            {
                int bi = producers.Index[pi];
                var buy = traders[bi];
                // Phase 5a: Lager ohne Rezept beliefern, nicht leerkaufen (IsStockOnly). Phase 14: nur beim Hersteller einkaufen (Rezeptausgang). Vorher
                // kauften Händler Zutaten bei Verbrauchern wieder auf und fuhren sie zum nächsten Verbraucher (Nahrung Kolonie → Farm, Wasser Lebenserhaltung
                // → Farm): Der Verbraucher kaufte teuer und verkaufte billig zurück, die Kolonie blutete so aus (dauerhaft am Preisdeckel, Kasse leer).
                // Beides zusammen = die Station stellt die Ware her (ein Lager ohne Rezept stellt nichts her).
                var b = entries[bi];
                // Welle J (4): billigste Filter zuerst (reine Filter, Reihenfolge ohne Einfluss): Bestand < 1 ⇒ verfügbar < 1; Preis ≤ 0 fällt unten ohnehin
                if (b.Amount < 1f || b.Price <= 0f) continue;
                if (liveG is null) { liveG = LiveFor(u, good.Id, traders, entries, incoming, incomingGoods); maxSell = liveG.MaxPrice; }
                if (liveG.MaxCap < 1f) break;
                if (!Docking.Allows(buy, shipSize)) continue;   // Phase 30: Station zu klein für dieses Schiff
                float available = reserved.Count == 0 ? b.Amount : b.Amount - reserved.GetValueOrDefault((buy.Id, good.Id));
                if (available < 1f) continue;
                float units = MathF.Min(capacityUnits, available);
                if (limits is not null && (!AutoLimitRules.InRange(u, limits, buy.Sector) || !AutoLimitRules.PriceOk(limits, good, b.Price))) continue;
                if (b.Price <= 0f) continue;
                units = MathF.Min(units, MathF.Floor(spendable / b.Price));
                if (units < 1f) continue;
                if (maxSell - b.Price <= 0f) continue;   // kein Abnehmer zahlt mehr
                // Punkt 13 (Rechenzeit): Schranke wie je Paar unten, mit der höchsten Spanne der Ware und Fahrzeit ≥ 2 (Hin- und Weiterweg je ≥ 1 Tick) —
                // kann keine Verkaufsstation diese Kaufstation über das bisher Beste heben, entfällt die Suche samt Hinweg-Schätzung
                float ub0 = MathF.Min(units, liveG.MaxCap) * (maxSell - b.Price) / 2f * 1.001f + 0.01f - upkeepPerTick;
                if (ub0 <= bestScore) continue;
                cands.Add(new BuyCand(ub0, gi, bi, good, traders, entries, units, available, maxSell, liveG.MaxCap));
            }
        }
        cands.Sort(static (x, y) => y.Ub0 != x.Ub0 ? y.Ub0.CompareTo(x.Ub0) : x.Gi != y.Gi ? x.Gi.CompareTo(y.Gi) : x.Bi.CompareTo(y.Bi));
        foreach (var cand in cands)
        {
            if (cand.Ub0 <= bestScore) break;   // absteigend: keine weitere Kaufstation kann das Beste noch schlagen
            var good = cand.Good; var traders = cand.Traders; var entries = cand.Entries;
            int gi_ = cand.Gi, bi = cand.Bi;
            float units = cand.Units, available = cand.Available, maxSell = cand.MaxSell;
            var buy = traders[bi];
            var b = entries[bi];
            {
                if (!buyLegs.TryGetValue(buy.Id, out var leg))
                {
                    // Punkt 13: Reisezeit und Strecke des Hinwegs in einem Durchgang mit dem einmal ermittelten Profil des Schiffs (gleiche Route, gleiche Rechnung)
                    float tb = Travel.EstimateWithDistance(u, ship.Sector, ship.Position, buy.Sector, buy.DockPoint(ship.Id), ship, shipProfile, out float distBuy);
                    float fp = fuelHere > 0f ? fuelHere
                        : fuelGood is { } fgb && buy.Market.TryGetValue(fgb, out var be) && be.Price > 0f ? be.Price : fuelAvg;
                    float db = fuelGood is null || float.IsPositiveInfinity(tb) ? 0f : distBuy;
                    buyLegs[buy.Id] = leg = (tb, db, fp);
                }
                float toBuy = leg.ToBuy;
                if (float.IsPositiveInfinity(toBuy)) continue;
                float fuelPrice = leg.FuelPrice, distToBuy = leg.DistToBuy;
                float unitsUb = MathF.Min(units, cand.MaxCap);
                if (unitsUb * (maxSell - b.Price) / (toBuy + 1f) * 1.001f + 0.01f - upkeepPerTick <= bestScore) continue;   // Punkt 13: dieselbe Schranke mit dem Hinweg
                // Welle J (4): dazu der Treibstoff des Hinwegs (jede Runde zahlt ihn; Verbrauch wächst mit der Strecke) — ohne lohnende Runde (Bestes 0) prüfte
                // ein Aufruf sonst alle Paare, um nichts zu finden (Spielstand Test 19 B2: 307 von 360 Aufrufen)
                float fuelBuy = Refuel.TripFuelCostWithLeg(u, ship, distToBuy, 0f, fuelPrice);
                if (Hopeless(unitsUb * (maxSell - b.Price) - fuelBuy, toBuy + 1f, upkeepPerTick, bestScore)) continue;
                var buyDock = buy.DockPoint(ship.Id);
                float speed = Travel.SpeedOf(ship);
                var liveAll = LiveFor(u, good.Id, traders, entries, incoming, incomingGoods);
                foreach (int secKey in liveAll.Sectors)
                {
                    var live = liveAll.BySector[secKey]!;
                    if (live.Count == 0) continue;
                    // Welle J (4): kürzester möglicher Weg in den Sektor der Verkaufsstationen — Hinweg + Sprünge + 1 + Strecke bis zum ersten Tor (die echte
                    // Strecke ist mindestens so lang). Ab der ersten Station dieses Sektors ohne Aussicht kommt im Sektor nichts Besseres (absteigender Preis).
                    var secB = new SectorId(secKey);
                    if (!risks.TryGetValue((buy.Sector, secB), out var lrS))
                    {
                        var lrouteS = u.CachedRoute(buy.Sector, secB, ladenProfile);
                        risks[(buy.Sector, secB)] = lrS = (lrouteS, lrouteS is null ? 0f : ThreatMap.RouteRisk(u, buy.Sector, secB));
                    }
                    if (lrS.Route is null) continue;
                    float dGate = lrS.Route.Count > 0 ? Vec2.Distance(buyDock, u.Gates[lrS.Route[0]].Position) : 0f;
                    float lbT = toBuy + dGate / speed + lrS.Route.Count + 1;
                    float fuelLb = Refuel.TripFuelCostWithLeg(u, ship, distToBuy, dGate, fuelPrice);   // Treibstoff mindestens bis zum ersten Tor
                    var suffix = live.Suffix;
                    var caps = live.Cap;
                for (int oi = 0; oi < live.Count; oi++)
                {
                    int si = live.Key[oi].Index;
                    // Welle J (4): absteigender Preis — ab der ersten Station ohne Spanne oder ohne Aussicht (Schranke wie unten) kommt nichts Besseres;
                    // die Kassengrenze aller weiteren Abnehmer (Suffix-Maximum) fällt ebenfalls nur — die Schranke sinkt also monoton
                    if (entries[si].Price - b.Price <= 0f) break;
                    if (Hopeless(MathF.Min(units, suffix[oi]) * (entries[si].Price - b.Price) - fuelLb, lbT, upkeepPerTick, bestScore)) break;
                    float capS = caps[oi];
                    var sell = traders[si];
                    if (sell.Id == buy.Id) continue;
                    if (!Docking.Allows(sell, shipSize)) continue;   // Phase 30
                    if (limits is not null && !AutoLimitRules.InRange(u, limits, sell.Sector)) continue;
                    var s = entries[si];
                    float margin = s.Price - b.Price;
                    if (margin <= 0f) continue;
                    // Punkt 13 (Rechenzeit): obere Schranke der Bewertung — Gewinn ≤ Menge × Spanne, Treibstoff und Risiko ≥ 0, Fahrzeit ≥ Hinweg + 1 (jede Schätzung
                    // zählt mindestens einen Tick), Unterhalt je Tick fest. Kann das Paar selbst mit Spielraum gegen Rundung (0,1 % + 0,01) das bisher Beste nicht
                    // übertreffen (gewählt wird nur bei „größer“), wird es übersprungen: dieselbe Wahl, nur ohne die teuren Schritte für aussichtslose Paare.
                    if (units * margin / (toBuy + 1f) * 1.001f + 0.01f - upkeepPerTick <= bestScore) continue;
                    // Welle J (4, Rechenzeit): dieselbe Schranke mit der echten Fahrzeit Kauf → Verkauf (billig: Route je Sektorpaar zwischengespeichert, Strecke
                    // aus Luftlinien) — vorher erst nach Annahme-, Kassen- und Treibstoffrechnung; bei vielen Stationen bestanden Zehntausende Paare die lose Schranke
                    var lr0 = lrS;   // Verkaufsstation liegt im Sektor secB
                    // die geplante Ladung ist höchstens, was die Kasse des Abnehmers bezahlt (unten: load ≤ floor(Kasse ÷ Preis)) — gleiche Schranke, enger
                    float uLoad = MathF.Min(units, capS);
                    if (uLoad < 1f) continue;
                    if (Hopeless(uLoad * margin - fuelLb, lbT, upkeepPerTick, bestScore)) continue;
                    float d0 = Travel.DistanceAlongRoute(u, lr0.Route, buyDock, sell.DockPoint(ship.Id));
                    float ts0 = d0 / speed + lr0.Route.Count + 1;
                    if (Hopeless(uLoad * margin - Refuel.TripFuelCostWithLeg(u, ship, distToBuy, d0, fuelPrice), toBuy + ts0, upkeepPerTick, bestScore)) continue;
                    // Prüfung Runde 2 (Leerfahrten): schon beim Planen die Kaufschutz-Bedingung mit dem erwarteten Einkaufspreis bei Ankunft prüfen — Bestand des
                    // Herstellers nach den Käufen, die andere Händler dort schon vorhaben (Preisformel Ziel ÷ Bestand, als Verhältnis auf den heutigen Preis).
                    // Gemessen: die Abnehmerseite (unterwegs befindliche Lieferungen) zusätzlich einzurechnen senkte Umsatz und Exporte — nur die Verkäuferseite.
                    if (planGuard && b.Price * StockFactor(b, available) / StockFactor(b, b.Amount) >= s.Price * u.Rules.TraderBuyGuardShare)
                        continue;
                    // Die Station zahlt nur, was ihre Kasse hergibt (der Rest der Ladung wird ohne Bezahlung abgeladen): mit dem
                    // tatsächlichen Erlös rechnen statt arme Abnehmer ganz zu überspringen. Sonst verhungert eine Station, deren
                    // Eingangsware knapp und damit teuer ist, endgültig — sie kann die volle Ladung nie zu 25 % anzahlen.
                    // Phase 5a: Händler kaufen nur, was der Abnehmer noch annimmt (Wunschbestand × OverstockFactor). Vorher wurde der Rest
                    // unbezahlt abgeladen; bei kleinen Wunschbeständen (Modulfabriken, Lager) drückte das die Preise dauerhaft auf 0,25×.
                    float acceptAll = sell.AcceptableUnits(s, u.Rules);
                    float accept = acceptAll;
                    if (incoming is not null) accept -= incoming.GetValueOrDefault((sell.Id, good.Id));
                    float load = MathF.Min(units, MathF.Floor(accept));
                    // Phase 14: nur so viel einplanen, wie der Abnehmer bezahlen kann (beim Einkauf gilt dieselbe Grenze). Vorher rechnete die Bewertung mit
                    // voller Ladung und unbezahltem Rest: Bei teuren Waren und knapper Kasse des Abnehmers (Kolonie, Exportsenke) galt jede Runde als
                    // Verlust, Luxusgüter wurden nie gefahren.
                    load = MathF.Min(load, MathF.Floor(MathF.Max(0f, sell.Credits) / s.Price));
                    if (load < 1f) continue;
                    float paidUnits = MathF.Min(load, MathF.Max(0f, sell.Credits) / s.Price);
                    float profit = paidUnits * s.Price - load * b.Price;
                    if (profit <= 0f) continue;
                    if (acceptAll < MathF.Min(load, 5f)) continue;   // Lager voll: nimmt nichts mehr
                    if (!sellLegs.TryGetValue((buy.Id, sell.Id), out var sl))
                    {
                        // Punkt 13: Reisezeit und Strecke Kauf → Verkauf in einem Durchgang (vorher schätzte TripFuelCost dieselbe Route noch einmal);
                        // Routenrisiko je Sektorpaar einmal je Aufruf (reine Funktion der Lagekarte, die sich in der Bewertung nicht ändert)
                        // (beladene Route und Risiko je Sektorpaar einmal je Aufruf; Rechnung wie Travel.EstimateWithDistance)
                        if (!risks.TryGetValue((buy.Sector, sell.Sector), out var lr))
                        {
                            var lroute = u.CachedRoute(buy.Sector, sell.Sector, ladenProfile);
                            risks[(buy.Sector, sell.Sector)] = lr = (lroute, lroute is null ? 0f : ThreatMap.RouteRisk(u, buy.Sector, sell.Sector));
                        }
                        if (lr.Route is null) sl = (float.PositiveInfinity, 0f, 0f);
                        else
                        {
                            float buyToSell = Travel.DistanceAlongRoute(u, lr.Route, buy.DockPoint(ship.Id), sell.DockPoint(ship.Id));
                            float ts = buyToSell / Travel.SpeedOf(ship) + lr.Route.Count + 1;
                            sl = (ts, Refuel.TripFuelCostWithLeg(u, ship, distToBuy, buyToSell, fuelPrice), lr.Risk);
                        }
                        sellLegs[(buy.Id, sell.Id)] = sl;
                    }
                    float toSell = sl.ToSell;
                    if (float.IsPositiveInfinity(toSell)) continue;
                    // Phase 4b: Treibstoffkosten der Runde (Hin- und Rückfahrt) vom Gewinn abziehen
                    float fuelCost = sl.FuelCost;
                    // Phase 11: Risikoabschlag der beladenen Fahrt aus der Lagekarte (erwarteter Verlust = Routenrisiko × Wert der Ladung).
                    // Gleicher Abschlag für alle Händler, gedeckelt je Sektor — er verschiebt Routen, statt alle auf eine zu treiben.
                    float risk = sl.Risk * load * s.Price;
                    // Phase 22: Schiffsunterhalt der Fahrzeit abziehen — vorher nahmen arme Schiffe Runden, deren Spanne (1 Energie, ≈ 1 Cr) den Unterhalt nicht
                    // deckte, und verloren bei jeder Fahrt Geld bis zur Pleite (Lauf M: 215 Händler-Pleiten in 144 h)
                    float upkeep = upkeepPerTick * (toBuy + toSell);
                    float score = (profit - fuelCost - risk - upkeep) / (toBuy + toSell);
                    if (score > bestScore || (best is not null && score == bestScore && (gi_, bi, si).CompareTo((bestG, bestBi, bestSi)) < 0))
                    {
                        bestScore = score; best = new TradeOrder(buy.Id, sell.Id, good.Id);
                        bestG = gi_; bestBi = bi; bestSi = si;
                    }
                }
                }
            }
        }
        return (best, bestScore);
    }

    /// <summary>
    /// Welle J (4): obere Schranke einer Bewertung (Zähler = höchstens möglicher Gewinn nach Treibstoff, Nenner = kürzeste mögliche Fahrzeit) mit Spielraum
    /// gegen Rundung in beide Richtungen; true = kann das bisher Beste nicht schlagen (gewählt wird nur bei „größer“).
    /// </summary>
    static bool Hopeless(float num, float time, float upkeepPerTick, float best) =>
        (num >= 0f ? num * 1.001f : num * 0.999f) / time + 0.01f - upkeepPerTick <= best;

    /// <summary>Prüfung Runde 2: Preisfaktor der Marktformel Ziel ÷ Bestand (gedeckelt 0,25…4) — für den Vergleich erwarteter mit heutigen Preisen.</summary>
    static float StockFactor(StockEntry e, float amount) => Math.Clamp(e.Target / MathF.Max(amount, 1f), 0.25f, 4f);

    static bool PickOrder(Universe u, Ship ship)
    {
        var (best, _) = BestTrade(u, ship);
        if (best is null) return false;
        ship.Order = best;
        ship.Phase = TradePhase.GoingToBuy;
        long idleBefore = ship.IdleSince;   // ein Liegenbleiber (Stuck) behält seinen Leerlauf-Beginn, sonst wird er nie aufgegeben
        ship.IdleSince = -1;
        // Phase 4b: Treibstoff für die Reise sichern (Tanken hier oder Tankstopp unterwegs), erst dann starten
        var plan = Refuel.PrepareTrip(u, ship, u.Stations[best.Buy].Sector, u.Stations[best.Buy].DockPoint(ship.Id));
        if (plan == Refuel.TripPlan.FuelStop) return true;   // Order ist jetzt GoToOrder zur Tankstelle, Transit läuft
        if (plan == Refuel.TripPlan.Stuck)
        {
            // pleite: nicht reisen, liegen bleiben (FleetSystem gibt das Schiff nach Leerlauf auf)
            ship.Order = null; ship.Phase = TradePhase.Idle; ship.IdleSince = idleBefore >= 0 ? idleBefore : u.Tick;
            return false;
        }
        Travel.Start(u, ship, u.Stations[best.Buy].Sector, u.Stations[best.Buy].DockPoint(ship.Id));
        return true;
    }

    /// <summary>
    /// Phase 10: Ein Händler ohne Auftrag mit Fracht an Bord (angehaltene Reise hinter einer Sperre, weggefallener Abnehmer) fährt sie zum besten
    /// erreichbaren Käufer, statt sie dauerhaft mitzuschleppen. false = keine Fracht oder kein Käufer erreichbar.
    /// </summary>
    static bool SellStranded(Universe u, Ship ship)
    {
        if (!ship.Cargo.Values.Any(n => n > 0.001f)) return false;
        var buyer = TradeActions.BestBuyer(u, ship, ship.Sector, ship.Position);
        if (buyer is null) return false;
        if (AutoLimitRules.Of(ship) is { } lim && !AutoLimitRules.InRange(u, lim, buyer.Sector)) return false;   // Phase 19: Automatik bleibt im Umkreis
        // Phase 19: die (kleinste) Ware an Bord, die dieser Käufer führt — vorher galt nur die erste Ware an Bord, und eine andere blieb liegen
        var good = ship.Cargo.Where(kv => kv.Value > 0.001f && buyer.Market.ContainsKey(kv.Key)).Select(kv => kv.Key).OrderBy(g => g.Value).FirstOrDefault();
        if (good.Value == 0) return false;
        // Phase 19: ohne Einkaufsstation (Id 0) — die Ware stammt aus einer früheren Runde, der Käufer ist nicht ihr Hersteller
        ship.Order = new TradeOrder(default, buyer.Id, good);
        ship.Phase = TradePhase.GoingToSell;
        ship.IdleSince = -1;
        var plan = Refuel.PrepareTrip(u, ship, buyer.Sector, buyer.DockPoint(ship.Id));
        if (plan == Refuel.TripPlan.FuelStop) return true;
        if (plan == Refuel.TripPlan.Stuck) { AccessEnforcement.Release(u, ship); return false; }
        return Travel.Start(u, ship, buyer.Sector, buyer.DockPoint(ship.Id));
    }

    /// <summary>Käufer muss einen nennenswerten Teil einer Ladung bezahlen können, sonst lohnt die Fahrt nicht.</summary>
    public static bool CanAfford(Station buyer, float price, float units) => buyer.Credits > 0.25f * units * price;

    static void Arrive(Universe u, Ship ship, Transit t)
    {
        u.FinishTransit(ship);
        NpcRepair.OnArrival(u, ship);   // Phase 26: angedockt an einer Station mit Reparatur — Schäden bezahlt beheben
        if (ship.Order is GoToOrder g && u.Stations.ContainsKey(g.Target))
        {
            // Tankstopp (Phase 4b): bei Ankunft an der Tankstelle volltanken; ein laufender Verkauf wird danach neu gehangen
            var st = u.Stations[g.Target];
            Refuel.TankUp(u, ship, st);
            ship.Order = null;
            if (ship.Phase == TradePhase.GoingToSell && ship.Cargo.Count > 0)
            {
                var good = ship.Cargo.Keys.OrderBy(k => k.Value).First();
                var next = TradeActions.BestBuyer(u, ship, ship.Sector, ship.Position);
                if (next is not null)
                {
                    // Restverkauf (Phase 19: Einkaufsstation Id 0) — die Tankstelle ist nicht die Einkaufsstation; vorher stand sie hier und der Verkauf
                    // meldete die Raffinerie als Herkunft (TradeCompleted.From), als hätte der Händler dort Titan oder Elektronik gekauft
                    ship.Order = new TradeOrder(default, next.Id, good);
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
            ship.Phase = TradePhase.Idle;
            ship.IdleSince = u.Tick;
            return;
        }
        // Phase 19: ein Restverkauf (SellStranded) hat keine Einkaufsstation (Id 0)
        if (ship.Order is not TradeOrder order || !(u.Stations.ContainsKey(order.Buy) || (order.Buy.Value == 0 && ship.Phase == TradePhase.GoingToSell))
            || !u.Stations.ContainsKey(order.Sell))
        {
            ship.Order = null; ship.Phase = TradePhase.Idle; ship.Cargo.Clear();
            return;
        }

        if (BlackMarketNpc.Active(u) && BlackMarketNpc.OnTraderArrive(u, ship, order)) return;   // Schwarzmarkt NPC: Kauf/Verkauf beim Hehler

        if (ship.Phase == TradePhase.GoingToBuy)
        {
            var st = u.Stations[order.Buy];
            var stock = st.Stock(order.Good);
            var good = u.Goods[order.Good];
            float free = ship.FreeVolumeFor(u, order.Good);   // Frachtform-Regel: Flüssigkeiten nur in liquid+any
            // Phase 12: Spielerschiffe buchen auf die Kasse des Besitzers (NPC: das Schiff selbst) und halten die Rücklage ihres Auftrags
            var wallet = u.WalletOf(ship);
            // Phase 20: KI-Händler ohne Automatikgrenzen behalten die Betriebsreserve (wie in der Bewertung)
            float money = AutoLimitRules.Of(ship) is { } lim ? AutoLimitRules.Spendable(u, ship, lim)
                : MathF.Max(0f, wallet.Credits - (ship.Controller == Controller.Ai ? u.Rules.TraderCashReserve : 0f));
            float amount = MathF.Min(MathF.Min(free / good.VolumePerUnit, stock.Amount),
                                     stock.Price > 0 ? money / stock.Price : 0f);
            // Phase 5a: nur so viel kaufen, wie der Abnehmer jetzt noch annimmt (sonst würde der Rest dort unbezahlt abgeladen)
            // Phase 19: abzüglich der Ladung anderer Händler, die schon auf dem Weg dorthin sind (ReserveIncoming)
            var sellSt = u.Stations[order.Sell];
            amount = MathF.Min(amount, MathF.Floor(sellSt.AcceptableUnits(order.Good, u.Rules) - (u.Rules.ReserveIncoming ? LadenTowards(u, ship, sellSt.Id, order.Good) : 0f)));
            // Phase 14: nur so viel kaufen, wie der Abnehmer jetzt bezahlen kann (wie in der Bewertung)
            if (sellSt.Market.TryGetValue(order.Good, out var se) && se.Price > 0f)
                amount = MathF.Min(amount, MathF.Floor(MathF.Max(0f, sellSt.Credits) / se.Price));
            // Phase 28 (Nacharbeit, Händlerpleiten): kein Einkauf mit sicherem Verlust — ist der Einkaufspreis bei der Ankunft über den Verkaufspreis des
            // Abnehmers gestiegen (Lager des Herstellers inzwischen leer, Knappheitspreis), verwirft der KI-Händler den Auftrag und plant neu. Vorher kaufte er
            // trotzdem (Energie für 13 Cr/Einheit, Verkauf zu 4 Cr) und rutschte in die Spirale dünner Ladungen bis zur Pleite.
            if (u.Rules.TraderBuyGuard && LossGuarded(ship, AutoLimitRules.Of(ship)) && se is { Price: > 0f } && stock.Price >= se.Price * u.Rules.TraderBuyGuardShare && amount > 0f)
            {
                u.Events.Publish(new TraderBuyRefused(ship.Id, st.Id, sellSt.Id, order.Good, stock.Price, se.Price));
                amount = 0f;
            }
            // Flottentest (Fehler): die Automatikgrenze „höchster Einkaufspreis“ galt nur bei der Planung — stieg der Preis bis zur Ankunft, kaufte ein
            // Spieler-Flottenschiff darüber (gemessen: Nahrung zu 1,5×, Konsumgüter zu 1,9× bei Grenze 1,3×). Jetzt auch beim Kauf; nur Schiffe mit Grenzen
            if (amount > 0f && AutoLimitRules.Of(ship) is { } buyLim && !AutoLimitRules.PriceOk(buyLim, good, stock.Price))
            {
                u.Events.Publish(new TraderBuyRefused(ship.Id, st.Id, sellSt.Id, order.Good, stock.Price, se?.Price ?? 0f, "price_limit"));   // Runde 24: Verweigerung sichtbar
                amount = 0f;
            }
            // Runde 30: Schiffe des Spielers (Flotte) zahlen beim Rückkauf eigener Lieferungen mindestens den erhaltenen Preis und legen Kauf-Posten an
            // (PlayerLedger) — sonst kaufte ein Flottenschiff leer und das Spielerschiff verkaufte teuer zurück; NPC-Schiffe unberührt
            if (amount > 0 && PlayerLedger.Applies(u, ship) && PlayerLedger.BuyCost(u, ship, st, order.Good, amount, stock.Price).Cost > wallet.Credits)
                amount = PlayerLedger.Affordable(u, ship, st, order.Good, MathF.Floor(amount), stock.Price, wallet.Credits);
            if (amount > 0)
            {
                float cost = PlayerLedger.BookBuy(u, ship, st, order.Good, amount, wallet).Money;   // Runde 31: die eine Buchung (NPC: Menge × Preis wie vorher)
                ship.Cargo[order.Good] = ship.Cargo.GetValueOrDefault(order.Good) + amount;
                u.Events.Publish(new TraderBought(ship.Id, st.Id, order.Good, amount, cost));   // Phase 28 (Nacharbeit): Diagnose der Händlerpleiten
                ship.Phase = TradePhase.GoingToSell;
                if (ConvoyRules.Hold(u, ship, st, order)) return;   // Ausbau Punkt 3: wartet auf den Konvoi (höchstens ConvoyWaitTicks)
                DepartToSell(u, ship, order);
            }
            else { ship.Order = null; ship.Phase = TradePhase.Idle; ship.IdleSince = u.Tick; }
        }
        else if (ship.Phase == TradePhase.GoingToSell)
        {
            var st = u.Stations[order.Sell];
            if (!st.Market.ContainsKey(order.Good))
            {
                // Phase 8: Der Abnehmer führt die Ware nicht mehr (z. B. Baustelle inzwischen fertig): nächsten Käufer anfahren statt
                // unbezahlt abzuladen (und der Station einen falschen Markteintrag zu geben)
                var next = TradeActions.BestBuyer(u, ship, ship.Sector, ship.Position, exclude: st.Id);
                if (next is not null)
                {
                    ship.Order = new TradeOrder(order.Buy, next.Id, order.Good);
                    var plan = Refuel.PrepareTrip(u, ship, next.Sector, next.DockPoint(ship.Id));
                    if (plan == Refuel.TripPlan.FuelStop) return;
                    if (plan == Refuel.TripPlan.Depart) { Travel.Start(u, ship, next.Sector, next.DockPoint(ship.Id)); return; }
                }
                ship.Cargo.Remove(order.Good);
                ship.Order = null; ship.Phase = TradePhase.Idle; ship.IdleSince = u.Tick;
                return;
            }
            var stock = st.Stock(order.Good);
            float have = ship.Cargo.GetValueOrDefault(order.Good);
            // Phase 14: Die Station nimmt nur, was sie noch annimmt und bezahlen kann. Ein Rest (andere Händler waren schneller, Kasse inzwischen knapp)
            // fährt zum nächsten Käufer.
            // Phase 19: Menge nach der gemeinsamen Verkaufsregel (ganze Einheiten bis zur Annahme, alles bei einem Überhang unter der Resttoleranz,
            // TradeActions.SaleUnits). Einen Rest ohne weiteren Käufer lädt der Händler nicht mehr unbezahlt über die Annahme ab (vorher: Wasserstoff, Titan,
            // Elektronik in kleinen Lagern dauerhaft am unteren Preisdeckel) — er behält ihn und versucht es beim nächsten Nachdenken (SellStranded);
            // findet sich dann niemand, wirft ein KI-Händler ihn im All ab.
            float? honoured = HonouredAcceptance(u, st, stock, order);
            var (cap, allCap) = stock.Price > 0f ? TradeActions.SaleCaps(u, st, order.Good, MathF.Max(0f, st.Credits), honoured) : (0f, 0f);
            float amount = TradeActions.SaleUnits(have, have, cap, allCap);
            if (st.IsBuildSite) amount = MathF.Min(have, MathF.Max(0f, st.AcceptableUnits(stock, u.Rules)));   // Baustelle: genau die fehlende Menge (Treuhand zahlt)
            if (amount > 0.0001f) Deliver(u, ship, st, stock, order, amount, honoured);
            float rest = ship.Cargo.GetValueOrDefault(order.Good);
            if (rest <= 0.0001f) ship.Cargo.Remove(order.Good);
            // Phase 21: ein Flottenschiff mit Automatik-Grenzen fährt den Rest nur zu Käufern im Umkreis (vorher konnte der Rest aus dem Umkreis führen)
            else if (TradeActions.BestBuyerFor(u, ship, order.Good, rest, st.Id,
                         AutoLimitRules.Of(ship) is { } restLimits ? x => AutoLimitRules.InRange(u, restLimits, x.Sector) : null) is { } next)
            {
                ship.Order = new TradeOrder(order.Buy, next.Id, order.Good);
                ship.Phase = TradePhase.GoingToSell;
                var restPlan = Refuel.PrepareTrip(u, ship, next.Sector, next.DockPoint(ship.Id));
                if (restPlan == Refuel.TripPlan.FuelStop) return;
                if (restPlan == Refuel.TripPlan.Depart && Travel.Start(u, ship, next.Sector, next.DockPoint(ship.Id))) return;
            }
            ship.Order = null;
            ship.Phase = TradePhase.Idle;
            ship.IdleSince = u.Tick;
        }
    }

    /// <summary>
    /// Phase 22: Zusage einer geplanten Lieferung (<see cref="EconomyRules.HonourPlannedDelivery"/>). Hat der Händler für diese Station eingekauft (Runde mit
    /// Einkaufsstation) und nimmt sie die Ware nur noch bis zum Wunschbestand, weil das verbrauchende Rezept inzwischen pausiert (Phase 15), gilt für diese
    /// Lieferung die normale Annahme (Wunschbestand × <see cref="EconomyRules.OverstockFactor"/>). null = übliche Annahme.
    /// </summary>
    static float? HonouredAcceptance(Universe u, Station st, StockEntry e, TradeOrder order)
    {
        if (!u.Rules.HonourPlannedDelivery || order.Buy.Value == 0 || st.IsBuildSite || e.NoIntake || !st.Consumes(order.Good)) return null;
        if (e.Overstock <= 0f || e.Overstock >= u.Rules.OverstockFactor) return null;
        return MathF.Max(0f, e.Target * u.Rules.OverstockFactor - e.Amount);
    }

    /// <summary>Runde 24: gilt die Verlustkauf-Sperre für dieses Schiff? KI-Händler immer, Spielerschiffe mit Automatikauftrag, solange er Verlust nicht erlaubt.</summary>
    /// <summary>Abfahrt zum Verkäufer nach dem Einkauf (Phase 4b: Treibstoff sichern; Tankstopp verwirft den Auftrag, Ankunft hängt ihn neu). true = unterwegs.</summary>
    internal static bool DepartToSell(Universe u, Ship ship, TradeOrder order)
    {
        var plan = Refuel.PrepareTrip(u, ship, u.Stations[order.Sell].Sector, u.Stations[order.Sell].DockPoint(ship.Id));
        if (plan == Refuel.TripPlan.FuelStop) return false;
        if (plan == Refuel.TripPlan.Stuck)
        {
            ship.Order = null; ship.Phase = TradePhase.Idle; ship.IdleSince = u.Tick;
            return false;
        }
        Travel.Start(u, ship, u.Stations[order.Sell].Sector, u.Stations[order.Sell].DockPoint(ship.Id));
        return ship.Transit is not null;
    }

    static bool LossGuarded(Ship ship, AutoLimits? limits) => ship.Controller == Controller.Ai || limits is { AllowLoss: false };

    /// <summary>Phase 19: Ladung dieser Ware, die andere Händler gerade zu dieser Station fahren (unterwegs zum Verkauf).</summary>
    internal static float LadenTowards(Universe u, Ship ship, StationId station, GoodId good)
    {
        float sum = 0f;
        foreach (var o in u.Ships.Values)
            if (o != ship && o.Order is TradeOrder io && io.Sell == station && io.Good == good && o.Phase == TradePhase.GoingToSell)
                sum += o.Cargo.GetValueOrDefault(good);
        return sum;
    }

    /// <summary>
    /// Phase 19: Ein KI-Händler behält Fracht, die gerade keine erreichbare Station annimmt, höchstens <see cref="EconomyRules.StrandedCargoTicks"/> lang (er
    /// versucht sie bei jedem Nachdenken zu verkaufen und fährt mit dem übrigen Laderaum weiter) und wirft sie dann im All ab (wie Schürfer ihre unverkäuflichen
    /// Reste) — statt sie unbezahlt bei einer vollen Station abzuladen. Spielerschiffe behalten sie (die Person entscheidet, <see cref="Trading.CargoJettison"/>).
    /// </summary>
    static void DiscardUnsellable(Universe u, Ship ship)
    {
        if (!ship.Cargo.Values.Any(n => n > 0.0001f)) { ship.Cargo.Clear(); ship.StrandedSince = -1; return; }
        if (ship.IsPlayer) return;
        if (ship.StrandedSince < 0) { ship.StrandedSince = u.Tick; return; }
        if (u.Tick - ship.StrandedSince < u.Rules.StrandedCargoTicks) return;   // Frist: behalten und beim nächsten Nachdenken wieder versuchen
        ship.StrandedSince = -1;
        if (BlackMarketNpc.TrySendTrader(u, ship)) return;   // Schwarzmarkt NPC (a): gesetzlose Händler verkaufen den Rest an den Hehler statt ihn abzuwerfen
        foreach (var (g, n) in ship.Cargo.OrderBy(kv => kv.Key.Value).ToList())
        {
            if (n > 0.0001f) u.Events.Publish(new CargoDiscarded(ship.Id, ship.Sector, g, n));
            ship.Cargo.Remove(g);
        }
    }

    /// <summary>Verkauf einer Teilmenge an die Station: sie zahlt, was ihre Kasse hergibt (Rest unbezahlt), Ereignisse und Buchungshaken.</summary>
    static void Deliver(Universe u, Ship ship, Station st, StockEntry stock, TradeOrder order, float amount, float? acceptance = null)
    {
        // Phase 19: Menge über der Annahme der Station (Abladen als letzter Ausweg) als Messwert melden
        // Phase 22: gemessen an der für diese Lieferung geltenden Annahme (zugesagte Lieferung: Wunschbestand × Überbestand)
        float over = amount - MathF.Max(0f, acceptance ?? st.AcceptableUnits(stock, u.Rules));
        if (over > 0.0001f) u.Events.Publish(new CargoDumped(ship.Id, st.Id, order.Good, over));
        float paid = stock.Price > 0 ? MathF.Min(amount, MathF.Max(0f, st.Credits) / stock.Price) : 0f;
        float revenue = PlayerLedger.BookSale(u, ship, st, order.Good, amount, u.WalletOf(ship), paid).Money;   // Runde 31: die eine Buchung (NPC wie vorher)
        ship.Cargo[order.Good] = MathF.Max(0f, ship.Cargo.GetValueOrDefault(order.Good) - amount);
        u.Events.Publish(new TradeCompleted(ship.Id, order.Buy, order.Sell, order.Good, paid, revenue));
        if (st.IsBuildSite) ConstructionRules.OnDelivered(u, st, ship, order.Good, amount, "trader");
        ExportRules.OnDelivered(u, st, order.Good, amount, revenue);   // Phase 14: Lieferung an eine Exportsenke wird eine Charge
    }
}
