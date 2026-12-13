using SpaceSim.Core.Content;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle O: gespeicherter Zustand (additiv, v17 bleibt). Prestigestufen je Sektor (B5a), Ausbaustufen je eigener Station (B5c) und der Tageszähler des
/// Händlerzuschusses (B4a). Alles wirkt auf die Welt (Einfluss, Produktion, KI-Händlerkassen) und wird daher gehasht, sobald es gesetzt ist; ohne
/// Spieleraktion bleibt der Zustand leer (Hash unverändert).
/// </summary>
public sealed class WelleOState
{
    public SortedDictionary<int, int> Prestige { get; } = new();
    public SortedDictionary<int, int> Upgrades { get; } = new();
    public long GrantDay = -1;
    public float GrantSpent;

    public static WelleOState Of(Universe u) => u.WelleO ??= new WelleOState();
    internal bool Empty => Prestige.Count == 0 && Upgrades.Count == 0 && GrantDay < 0 && GrantSpent <= 0f;
}

/// <summary>Welle O (B4a): der Händlerfonds gab einem armen freien KI-Händler Startkapital.</summary>
public sealed record TraderGrantPaid(ShipId Ship, float Amount, float Median, float FundLeft) : SimEvent;
/// <summary>Welle O (B5a): Prestigebau in einem eigenen Sektor errichtet bzw. ausgebaut.</summary>
public sealed record PrestigeBuilt(SectorId Sector, int Level, float Cost, string Message) : SimEvent;
/// <summary>Welle O (B5b): Forschungspunkte für Geld gekauft.</summary>
public sealed record ResearchBought(string Project, float Points, float Cost, bool Completed, string Message) : SimEvent;
/// <summary>Welle O (B5c): eigene Wirtschaftsstation ausgebaut.</summary>
public sealed record StationUpgraded(StationId Station, int Level, float Cost, string Message) : SimEvent;

/// <summary>
/// Welle O (A1): der Wachstumszähler der Koalition gehört zur jeweiligen Koalition. Befund Tests 41–50: „Die Koalition zerfällt (2 Koalitionskriege nicht
/// gewachsen)“ nach dem ersten Krieg einer neuen Koalition — <see cref="WelleNState.StaleWars"/> stammte aus der früheren (ein Krieg, der erst nach dem
/// Zerfall durch Sektoranteil endete, zählte noch weiter). Jetzt: Neubildung setzt Zähler und Bezugsgrößen zurück; ein Krieg ohne Koalition zählt nicht.
/// </summary>
public static class CoalitionGrowthReset
{
    public static bool Active(Universe u) => u.Rules.CoalitionGrowthPerCoalition;

    public static void OnFormed(Universe u)
    {
        if (!Active(u) || u.WelleN is not { } s) return;
        s.StaleWars = 0;
        s.WarStartSectors = -1;
        s.CoalitionWarRunning = false;
        s.LastDeclSectors = -1;
        s.LastDeclShare = -1f;
    }
}

/// <summary>
/// Welle O (B1): friedlicher Anschluss per Vertrag. Eine kleine KI-Staats- oder -Gildenfraktion (höchstens <see cref="EconomyRules.TreatyMaxSectors"/>
/// Sektoren), die dem Spieler freundlich gesinnt ist (beide Richtungen ≥ <see cref="EconomyRules.TreatyMinRelation"/>) und deutlich schwächer ist
/// (<see cref="Wars.Strength"/> des Spielers ≥ <see cref="EconomyRules.TreatyStrengthRatio"/> × ihre), schließt sich dem Spieler an. Dieselbe Eingliederung
/// wie bei besiegten Fraktionen (<see cref="Annexation.AnnexInto"/>), nur behalten ihre Behörden in ihren eigenen Sektoren (Hauptquartier, Sektor-HQ,
/// Polizeiwache, Forschung, Kleinstationen) ihren Platz und gehören danach dem Spieler (Unterhalt nach Spielerregeln) — so werden ihre Sektoren seine.
/// Ein zweites Hauptquartier wird zur Sektor-Behörde. Ablöse = gewöhnliche Eingliederungsformel + Baukosten der Regierungsstationen ×
/// <see cref="EconomyRules.TreatyGovernmentShare"/> + Fraktionskasse (Senke). Groll der übrigen Fraktionen nur <see cref="EconomyRules.TreatyGrievanceShare"/>
/// des gewöhnlichen: der Anschluss ist freiwillig, verschiebt aber Macht.
/// </summary>
public static class TreatyAnnex
{
    public const string Reason = "treaty";

    public static int SectorsOf(Universe u, FactionId f) { int n = 0; foreach (var s in u.Sectors.Values) if (s.Owner == f) n++; return n; }

    /// <summary>Kommt die Fraktion überhaupt für einen Vertrag in Frage (Schalter, KI-Staat/-Gilde, keine Banditen, 1..max Sektoren)? Für die Anzeige.</summary>
    public static bool Candidate(Universe u, FactionId f)
    {
        if (!u.Rules.AnnexTreaty || u.PlayerFaction is null || !u.IsNpcFaction(f)) return false;
        if (!u.Actors.TryGetValue(f, out var a) || a.Kind is not (ActorKind.State or ActorKind.Guild) || Bandits.IsEstablished(u, f)) return false;
        int n = SectorsOf(u, f);
        return n >= 1 && n <= TreatyP.MaxSectors(u);   // Welle P (B1): bis TreatyMaxSectorsP
    }

    static bool IsGovernmentKind(GovernmentKind k) =>
        k is GovernmentKind.Headquarters or GovernmentKind.SectorHq or GovernmentKind.Police or GovernmentKind.Research or GovernmentKind.Outpost;

    /// <summary>Bleibt diese Station beim Vertragsanschluss (Behörde in einem eigenen Sektor der Fraktion)?</summary>
    public static bool KeepsGovernment(Universe u, Station st, HashSet<SectorId> ownSectors) =>
        !st.IsBuildSite && ownSectors.Contains(st.Sector) && u.StationTypes.TryGetValue(st.TypeKey, out var t) && !t.Hideout && IsGovernmentKind(t.Government);

    public static float Price(Universe u, FactionId f)
    {
        float gov = 0f;
        var own = u.Sectors.Values.Where(s => s.Owner == f).Select(s => s.Id).ToHashSet();
        foreach (var st in Annexation.StationsOf(u, f))
            if (KeepsGovernment(u, st, own) && u.StationTypes.TryGetValue(st.TypeKey, out var t)) gov += t.BuildCost;
        float treasury = u.Actors.TryGetValue(f, out var a) ? MathF.Max(0f, a.Treasury.Credits) : 0f;
        return MathF.Ceiling((Annexation.Price(u, f) + gov * MathF.Max(0f, u.Rules.TreatyGovernmentShare) + treasury) * TreatyP.PriceFactor(u, SectorsOf(u, f)));   // Welle P (B1): teurer je Sektor über 2
    }

    public static string? Issue(Universe u, FactionId f)
    {
        var r = u.Rules;
        if (!r.AnnexTreaty) return "Anschluss per Vertrag ist abgeschaltet.";
        if (u.PlayerFaction is not { } me) return "Du bist keine eigene Fraktion.";
        if (!u.IsNpcFaction(f)) return "Keine KI-Fraktion.";
        if (!u.Actors.TryGetValue(f, out var a) || a.Kind is not (ActorKind.State or ActorKind.Guild) || Bandits.IsEstablished(u, f)) return "Diese Fraktion schließt keine Verträge.";
        int n = SectorsOf(u, f);
        if (n == 0) return "Sie hält keinen Sektor — gewöhnliche Eingliederung.";
        if (n > TreatyP.MaxSectors(u)) return $"Sie hält {n} Sektoren — ein Vertrag geht nur bis {TreatyP.MaxSectors(u)}.";
        if (Wars.AtWar(u, f, me)) return "Ihr seid im Krieg.";
        if (CoalitionRules.IsMember(u, f)) return "Sie steht in der Koalition gegen dich.";
        float relA = Relations.Effective(u, (ActorId)f, u.PlayerActor), relB = Relations.Effective(u, u.PlayerActor, (ActorId)f);
        float rel = MathF.Min(relA, relB);
        if (!TreatyP.RelationOk(u, rel)) return $"Beziehung {rel:0.00} — nötig sind {TreatyP.MinRelation(u):0.00} in beide Richtungen.";   // Welle P (B1): Spendengrenze
        float mine = TreatyP.Strength(u, me), theirs = TreatyP.Strength(u, f), ratio = TreatyP.Ratio(u);   // Welle P (B1): Gebiet und Stationen zählen beidseitig
        if (mine < theirs * ratio) return $"Du bist nicht stark genug (Stärke {mine:0} gegen {theirs:0}, nötig das {ratio:0.#}-fache).";
        foreach (var ally in Alliances.AlliesOf(u, f))
            if (!u.IsPlayerFaction(ally) && Wars.Strength(u, ally) > theirs) return $"Sie ist mit der stärkeren {u.ActorName((ActorId)ally)} verbündet.";
        float price = Price(u, f);
        if (u.PlayerWallet.Credits < price) return $"Ablöse {price:0} Cr fehlt.";
        return null;
    }

    public static string Preview(Universe u, FactionId f)
    {
        var own = u.Sectors.Values.Where(s => s.Owner == f).Select(s => s.Id).ToHashSet();
        var list = Annexation.StationsOf(u, f);
        int gov = list.Count(st => KeepsGovernment(u, st, own));
        int eco = list.Count(st => !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government == GovernmentKind.None && !t.Hideout);
        string sectors = string.Join(", ", own.Select(id => u.Sectors[id].Name));
        float pf = TreatyP.PriceFactor(u, own.Count);
        // Welle R (R4): die Vorschau nennt das wirklich geltende Stärkeverhältnis (Welle P: Gebiet und Stationen zählen beidseitig)
        string strength = u.PlayerFaction is { } me ? $" Stärke {TreatyP.Strength(u, me):0} gegen {TreatyP.Strength(u, f):0} (nötig das {TreatyP.Ratio(u):0.#}-fache)." : "";
        return $"Ablöse {Price(u, f):0} Cr (Senke, mit ihrer Kasse{(pf > 1f ? $", ×{pf:0.##} für {own.Count} Sektoren" : "")}). Sektoren {sectors} werden deine: {gov} Behörde{(gov == 1 ? "" : "n")} und {eco} Wirtschaftsstation{(eco == 1 ? "" : "en")} "
            + $"gehören dann dir (Unterhalt nach Spielerregeln). Die übrigen Fraktionen nehmen es halb so übel wie eine Eingliederung (Groll × {u.Rules.TreatyGrievanceShare:0.##})."
            + (u.Rules.TreatyCoalitionGraceTicks > 0 ? $" Danach {Missions.MissionRules.Rest(u.Rules.TreatyCoalitionGraceTicks)} min Schonfrist: keine Koalition aus deinem Anteil." : "") + strength;   // Welle Q (B4a)
    }

    /// <summary>Schließt den Vertrag (ohne Prüfung; vorher <see cref="Issue"/>). Liefert die Meldung.</summary>
    public static string Annex(Universe u, FactionId f)
    {
        float price = Price(u, f);
        var (name, _, moved, gone) = Annexation.AnnexInto(u, f, null, price, keepGovernment: true, grievanceShare: MathF.Max(0f, u.Rules.TreatyGrievanceShare));
        string msg = $"{name} schließt sich per Vertrag an ({price:0} Cr): {moved} Station{(moved == 1 ? "" : "en")} gehören jetzt dir, {gone} Schiffe verlassen die Welt." + AnnexAuthorityQ.Suffix(u)   // Welle Q (B6)
            + (u.Rules.TreatyCoalitionGraceTicks > 0 && CoalitionRules.Current(u) is null ? $" Schonfrist {Missions.MissionRules.Rest(u.Rules.TreatyCoalitionGraceTicks)} min: keine Koalition aus deinem Anteil." : "");
        TreatyGrace.Note(u);   // Welle Q (B4a)
        u.Events.Publish(new FactionAnnexed(f, name, price, moved, gone, msg));
        return msg;
    }

    /// <summary>Aus <see cref="Annexation.AnnexInto"/>: die Behörde geht an den Spieler; ein zweites Hauptquartier wird zur Sektor-Behörde.</summary>
    internal static void TakeGovernment(Universe u, Station st)
    {
        var cur = st;
        if (u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government == GovernmentKind.Headquarters && PlayerHq.Current(u) is not null && HqConversion.Target(u) is { } sec)
        {
            string name = StationFactory.BuiltName(u, sec, st.Sector, st.Id);
            var repl = StationFactory.Create(u, st.Id, sec, name, st.Sector, st.Position, st.Owner);
            repl.Rotation = st.Rotation;
            repl.Integrity = st.Integrity;
            repl.BankruptcyProtected = st.BankruptcyProtected;
            u.ReplaceStation(repl);
            u.Events.Publish(new StationBuilt(repl.Id, repl.Sector, sec.Key));
            cur = repl;
        }
        StationOwnership.Transfer(u, cur, u.PlayerActor, Reason);
        cur.Credits = 0f;
        cur.Dormant = false;
        cur.Condition?.Timers.Clear();
    }
}

/// <summary>
/// Welle O (B2): Wirtschaftseinfluss. Befund Tests 47/48: ein friedlicher Spieler ohne Flut blieb bei einem Sektor, weil eine Wirtschaftsstation
/// (Einfluss 1) gegen Behörden (4–6) nichts ausrichtet. Hat der Spieler in einem KI-Sektor mehr fertige Wirtschaftsstationen als der Besitzer, zählen
/// seine Wirtschaftsstationen mit <see cref="EconomyRules.PlayerEconomyInfluenceFactor"/>; die Welle-B-Flutbremse je Typ wirkt danach unverändert (zwei
/// volle, jede weitere ein Bruchteil). KI-Stationen bleiben unberührt. Rein.
/// </summary>
public static class EconomyInfluence
{
    static bool Economic(Universe u, Station st) =>
        !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government == GovernmentKind.None && !t.Hideout;

    /// <summary>Faktor für die Wirtschaftsstationen des Spielers in diesem Sektor (1 = keiner).</summary>
    public static float Factor(Universe u, Sector sector)
    {
        bool graded = u.Rules.PlayerEconomyInfluenceGraded;   // Welle P (B2a)
        float k = graded ? EconomyInfluenceP.FullFactor(u) : u.Rules.PlayerEconomyInfluenceFactor;
        if (k <= 1f || u.PlayerFaction is not { } me) return 1f;
        var rival = sector.Owner;
        if (sector.Owner == me && u.Rules.EconomyInfluenceKeepsOwned) rival = EconomyInfluenceQ.Rival(u, sector);   // Welle Q: der Faktor hält den Sektor auch
        if (rival == me || !u.IsNpcFaction(rival)) return 1f;
        int mine = 0, theirs = 0;
        foreach (var id in sector.Stations)
        {
            if (!u.Stations.TryGetValue(id, out var st) || !Economic(u, st)) continue;
            if (st.Owner == u.PlayerActor) mine++;
            else if (u.FactionOf(st) == rival) theirs++;
        }
        if (graded) return EconomyInfluenceP.Graded(k, mine, theirs);
        return mine > theirs ? k : 1f;
    }

    public static bool Applies(Universe u, Station st) => st.Owner == u.PlayerActor && Economic(u, st);
}

/// <summary>
/// Welle O (B3a): Strafexpedition gegen Banditen. Befund: ein Angriff auf Sitz und Werke einer etablierten Banditenfraktion außerhalb eines Kriegs war
/// „assault_station“ bei den Banditen (Fahndung und Ansehensverlust); einen Krieg gegen Gesetzlose gibt es nicht (Kriegsparteien sind nur Staaten und
/// Gilden). Erhebt die Bande Zoll oder eine Sperre (in ihrem Sektor stets Zoll Stufe 1), ist ein Angriff auf ihre Stationen und Schiffe kein Verbrechen.
/// Ihre Stationen kapitulieren weiter nie (Welle G: der Sitz fällt). Rein.
/// </summary>
public static class BanditPunitive
{
    public static bool Allowed(Universe u, ActorId owner)
    {
        if (!u.Rules.BanditPunitiveExpedition || !Bandits.IsEstablished(u, owner)) return false;
        if (u.Rules.BanditPunitiveStations && BanditPunitiveQ.OwnsStation(u, owner)) return true;   // Welle Q (B2): solange sie Stationen besitzt (auch in Spielersektoren)
        var f = new FactionId(owner.Value);
        foreach (var s in u.Sectors.Values)
            if (s.Owner == f && s.Access.EntryLevel >= 1 && (s.Access.Against is null || s.Access.Against == u.PlayerFaction)) return true;
        return false;
    }
}

/// <summary>
/// Welle O (B3b): Bauschiff-Teile an Werften. Befund Spielstände der Tests 41/44/50: „Bauschiff nicht kaufbar, fehlt Material“ 643× — das Regal
/// „Universalfrachtraum 100“ der Werft Delta war leer bei Ziel 1: der Leerlauf-Rabatt (Punkt 12) hatte die Ziele der Bauschiff-Teile von 6/2/5 auf 1
/// gesenkt, ein Kauf leerte es. Untergrenze für die Teile aus <see cref="EconomyRules.YardKeepConstructionKeys"/> an Werften: das Typziel, mindestens
/// <see cref="EconomyRules.YardKeepConstructionTarget"/>.
/// </summary>
public static class YardKeep
{
    public static float Floor(Universe u, StationType t, Good g)
    {
        var r = u.Rules;
        if (r.YardKeepConstructionKeys.Count == 0 || t.ShipDealer is null || !r.YardKeepConstructionKeys.Contains(g.Key)) return 0f;
        float typeTarget = 0f;
        foreach (var s in t.Stocks) if (s.Good == g.Id) typeTarget = s.Target;
        return MathF.Max(typeTarget, r.YardKeepConstructionTarget);
    }
}

/// <summary>
/// Welle O (B4a, B4b): Endspiel-Wirtschaft. (a) Händlerzuschuss: liegt der Median der Kassen freier KI-Händler unter
/// <see cref="EconomyRules.TraderGrantMedian"/>, füllt der Händlerfonds die ärmsten bis <see cref="EconomyRules.NewShipStartCredits"/> auf, höchstens
/// <see cref="EconomyRules.TraderGrantPerDay"/> je Spieltag — nur Fondsgeld (versickerte Sektorsteuern), kein neues Geld. (b) Endspiel-Werften: gehört eine
/// Werft dem Spieler oder gibt es keine KI-Staats-/Gildenfraktion mehr, steigen ihre Modulregalziele auf mindestens
/// <see cref="EconomyRules.EndgameYardModuleTarget"/> — die Modulwerke sehen wieder Nachfrage (Befund: Regale leer, Modulwerke ohne Bedarf).
/// </summary>
public static class EndgameEconomy
{
    public static bool IsFreeTrader(Universe u, Ship s) => s.IsEconomyAi && s.Role == ShipRole.Trader && s.Owner == u.FreeActor;

    public static float Median(Universe u)
    {
        var cash = new List<float>();
        foreach (var s in u.ShipsById()) if (TraderGrantQ.Eligible(u, s)) cash.Add(s.Credits);   // Welle Q (B1): auch Firmenschiffe
        if (cash.Count == 0) return float.MaxValue;
        cash.Sort();
        return cash[cash.Count / 2];
    }

    public static void Grants(Universe u)
    {
        var r = u.Rules;
        if (!r.TraderFundGrants || !TraderFund.Active(u) || TraderFund.Balance(u) <= 1f) return;
        long day = u.Tick / Math.Max(1, r.DayTicks);
        float perDay = TraderGrantP.PerDay(u), threshold = TraderGrantP.Median(u), target = TraderGrantP.Target(u);   // Welle P (B3)
        if (u.WelleO is { } st0 && st0.GrantDay == day && st0.GrantSpent >= perDay) return;
        float median = Median(u);
        // Welle P (B3): über der Medianschwelle nur noch die Rettung knapp vor der Pleite (TraderGrantRescueBelow)
        float below = median < threshold ? MathF.Min(threshold, target) : r.TraderGrantRescueBelow;
        if (below <= 0f) return;
        var poor = u.ShipsById().Where(s => TraderGrantQ.Eligible(u, s) && s.Credits < below).OrderBy(s => s.Credits).ThenBy(s => s.Id.Value).ToList();
        float spent = u.WelleO is { } st1 && st1.GrantDay == day ? st1.GrantSpent : 0f;
        foreach (var ship in poor)
        {
            float left = MathF.Min(perDay - spent, TraderFund.Balance(u));
            if (left <= 1f) break;
            float amount = MathF.Min(MathF.Max(0f, target - ship.Credits), left);
            if (amount <= 1f) continue;
            var s = WelleOState.Of(u);   // Zustand erst mit der ersten Zahlung (sonst bliebe der Hash unberührter Welten gleich)
            if (s.GrantDay != day) { s.GrantDay = day; s.GrantSpent = 0f; }
            spent += amount;
            WelleLState.Of(u).Fund -= amount;
            ship.Credits += amount;
            s.GrantSpent += amount;
            Profitability.Transfer(ship.Profit, amount);
            u.Events.Publish(new TraderGrantPaid(ship.Id, amount, median, TraderFund.Balance(u)));
        }
    }

    static bool NoNpcStates(Universe u)
    {
        foreach (var f in u.NpcFactionIds())
            if (u.Actors.TryGetValue(f, out var a) && a.Kind is ActorKind.State or ActorKind.Guild && !Bandits.IsEstablished(u, f)) return false;
        return true;
    }

    /// <summary>Gilt die Endspiel-Regel für diese Werft (Schiffshändler; dem Spieler oder keine KI-Fraktion mehr)?</summary>
    public static bool EndgameYard(Universe u, Station st, bool noNpc) =>
        u.Rules.EndgameYardModuleTarget > 0f && !st.IsBuildSite && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.ShipDealer is not null
        && (noNpc || st.Owner == u.PlayerActor);

    public static float Floor(Universe u, Station st) =>
        EndgameYard(u, st, NoNpcStates(u)) ? u.Rules.EndgameYardModuleTarget : 0f;

    public static void Yards(Universe u)
    {
        if (u.Rules.EndgameYardModuleTarget <= 0f) return;
        bool noNpc = NoNpcStates(u);
        foreach (var st in u.StationsById())
        {
            if (!EndgameYard(u, st, noNpc)) continue;
            foreach (var (g, e) in st.Market)
                if (st.IsStockOnly(g) && u.GoodOf(g) is { } good && good.Category == ModuleGoods.ModuleCategory && e.Target < u.Rules.EndgameYardModuleTarget)
                    e.Target = u.Rules.EndgameYardModuleTarget;
        }
    }

    /// <summary>Balancezeile: Median freier Händlerkassen und Fondsstand.</summary>
    public static string Line(Universe u)
    {
        float m = Median(u);
        return $"{TraderGrantQ.Label(u)} Median-Kasse {(m == float.MaxValue ? 0 : m):0} Cr, Fonds {TraderFund.Balance(u):0} Cr";
    }
}

/// <summary>
/// Welle O (B5a): Prestigebau — Ausbau der eigenen Sektorbehörde (kein eigener Stationstyp: eine Stufe je Sektor statt beliebig vieler Stationen, so bleibt
/// die Flutbremse unberührt; ohne bezahlte Behörde ruht die Wirkung). Je Stufe Einfluss +<see cref="EconomyRules.PrestigeInfluence"/> für den Spieler im
/// Sektor, Grundschutz +<see cref="EconomyRules.PrestigeSecurity"/> (Bedrohung sinkt über die Lagekarte), Haltevorsprung +
/// <see cref="EconomyRules.PrestigeHoldMargin"/>. Kosten aus <see cref="EconomyRules.PrestigeCosts"/> — reine Geldsenke fürs Endspiel.
/// </summary>
public static class Prestige
{
    public static int MaxLevel(Universe u) => u.Rules.PrestigeCosts.Count;

    public static int LevelOf(Universe u, SectorId sector) => u.WelleO is { } s && s.Prestige.TryGetValue(sector.Value, out var l) ? l : 0;

    /// <summary>Wirksame Stufe: nur im eigenen Sektor mit bezahlter eigener Behörde (Hauptquartier oder Sektor-HQ).</summary>
    public static int Effective(Universe u, Sector sector)
    {
        if (u.WelleO is not { Prestige.Count: > 0 } s || !s.Prestige.TryGetValue(sector.Id.Value, out var lv) || lv <= 0) return 0;
        if (u.PlayerFaction is not { } me || sector.Owner != me || !SectorControl.HasAuthority(u, sector, me)) return 0;
        return Math.Min(lv, MaxLevel(u));
    }

    public static float Influence(Universe u, Sector sector) => Effective(u, sector) * MathF.Max(0f, u.Rules.PrestigeInfluence);
    public static float Security(Universe u, Sector sector, FactionId f) => u.IsPlayerFaction(f) ? Effective(u, sector) * MathF.Max(0f, u.Rules.PrestigeSecurity) : 0f;
    public static float HoldMargin(Universe u, Sector sector) => Effective(u, sector) * MathF.Max(0f, u.Rules.PrestigeHoldMargin);

    public static string Name(int level) => level switch { 1 => "Denkmal", 2 => "Kulturzentrum", 3 => "Ruhmeshalle", _ => $"Prestigestufe {level}" };

    public static float Cost(Universe u, SectorId sector)
    {
        int next = LevelOf(u, sector) + 1;
        return next <= MaxLevel(u) ? u.Rules.PrestigeCosts[next - 1] : 0f;
    }

    public static string? Issue(Universe u, SectorId sector)
    {
        if (MaxLevel(u) == 0) return "Prestigebauten sind abgeschaltet.";
        if (u.PlayerFaction is not { } me) return "Du bist keine eigene Fraktion.";
        if (!u.Sectors.TryGetValue(sector, out var sec)) return "Unbekannter Sektor.";
        if (sec.Owner != me) return "Nur in eigenen Sektoren.";
        if (!SectorControl.HasAuthority(u, sec, me)) return "Erst eine bezahlte eigene Behörde (Sektor-HQ oder Hauptquartier) im Sektor.";
        int lv = LevelOf(u, sector);
        if (lv >= MaxLevel(u)) return $"Höchste Stufe erreicht ({Name(lv)}).";
        float cost = Cost(u, sector);
        if (u.PlayerWallet.Credits < cost) return $"{Name(lv + 1)} kostet {cost:0} Cr.";
        return null;
    }

    public static string Preview(Universe u, SectorId sector)
    {
        int next = LevelOf(u, sector) + 1;
        var r = u.Rules;
        return $"{Name(next)} ({Cost(u, sector):0} Cr, Senke): Einfluss +{next * r.PrestigeInfluence:0.#}, Schutz +{next * r.PrestigeSecurity:0.#}, Haltevorsprung +{next * r.PrestigeHoldMargin:P0} im Sektor (wirkt mit bezahlter Behörde).";
    }

    public static string Build(Universe u, SectorId sector)
    {
        float cost = Cost(u, sector);
        var s = WelleOState.Of(u);
        int lv = LevelOf(u, sector) + 1;
        s.Prestige[sector.Value] = lv;
        u.PlayerWallet.Credits -= cost;
        var sec = u.Sectors[sector];
        if (SectorControl.Update(u, sec)) u.TouchAccess();
        string msg = $"{Name(lv)} in {sec.Name} errichtet ({cost:0} Cr): Einfluss, Schutz und Halt im Sektor steigen.";
        u.Events.Publish(new PrestigeBuilt(sector, lv, cost, msg));
        return msg;
    }
}

/// <summary>
/// Welle O (B5b): Forschung für Geld. Die Spielerfraktion forscht sonst nur mit eigenen Forschungsstationen (Tech-Stand gilt an seinen Stationen:
/// eigene Werften und Modulwerke, Baukatalog). Gekauft werden <see cref="EconomyRules.ResearchBuyPoints"/> Punkte für ein verfügbares Projekt der eigenen
/// Fraktion zu <see cref="EconomyRules.ResearchCreditsPerPoint"/> × <see cref="EconomyRules.ResearchBuyFactor"/> je Punkt (Senke); weniger, wenn das Projekt
/// vorher fertig wird.
/// </summary>
public static class ResearchPurchase
{
    public static float PricePerPoint(Universe u) => u.Rules.ResearchCreditsPerPoint * u.Rules.ResearchBuyFactor;

    public static (float Points, float Cost) Quote(Universe u, ResearchProject p)
    {
        if (u.PlayerFaction is not { } me || !u.Factions.TryGetValue(me, out var fac)) return (0f, 0f);
        float left = MathF.Max(0f, p.Points - fac.Research.Progress.GetValueOrDefault(p.Key));
        float pts = MathF.Min(MathF.Max(1f, u.Rules.ResearchBuyPoints), left);
        return (pts, MathF.Ceiling(pts * PricePerPoint(u)));
    }

    public static IEnumerable<ResearchProject> Projects(Universe u) =>
        u.PlayerFaction is { } me && u.Factions.TryGetValue(me, out var fac) ? Research.AvailableProjects(u, fac.Research) : Enumerable.Empty<ResearchProject>();

    public static string? Issue(Universe u, string key)
    {
        var r = u.Rules;
        if (r.ResearchBuyFactor <= 0f) return "Forschung für Geld ist abgeschaltet.";
        if (!r.ResearchActive) return "Forschung ist abgeschaltet.";
        if (u.PlayerFaction is not { } me || !u.Factions.TryGetValue(me, out var fac)) return "Du bist keine eigene Fraktion.";
        if (u.Research.Get(key) is not { } p) return "Unbekanntes Projekt.";
        if (fac.Research.IsCompleted(p.Key)) return "Schon erforscht.";
        if (!Research.RequirementsMet(fac.Research, p)) return "Voraussetzungen fehlen.";
        var (_, cost) = Quote(u, p);
        if (u.PlayerWallet.Credits < cost) return $"{cost:0} Cr fehlen.";
        return null;
    }

    public static string Buy(Universe u, string key)
    {
        var p = u.Research.Get(key)!;
        var fac = u.Factions[u.PlayerFaction!.Value];
        var (pts, cost) = Quote(u, p);
        u.PlayerWallet.Credits -= cost;
        bool done = Research.AddPoints(u, fac, p, pts);
        string msg = done ? $"{p.Name} erforscht ({cost:0} Cr für {pts:0} Punkte)." : $"{pts:0} Forschungspunkte für {p.Name} gekauft ({cost:0} Cr) — {fac.Research.Progress.GetValueOrDefault(p.Key):0}/{p.Points:0}.";
        u.Events.Publish(new ResearchBought(p.Key, pts, cost, done, msg));
        return msg;
    }
}

/// <summary>
/// Welle O (B5c): Ausbau eigener Wirtschaftsstationen. Stufe n kostet Baukosten × <see cref="EconomyRules.StationUpgradeCosts"/>[n−1] (Senke) und hebt
/// Zutaten und Ausstoß je Zyklus um <see cref="EconomyRules.StationUpgradeProduction"/> je Stufe (wie der Verschleißfaktor, nur nach oben). Keine
/// Gelderzeugung: die Grundeinnahme eigener Stationen bleibt durch <see cref="PlayerBuilding.IncomePerTick"/> gedeckelt; mehr Ware heißt nur mehr Handel.
/// Wirkt nur, solange die Station dem Spieler gehört.
/// </summary>
public static class StationUpgrades
{
    public static int MaxLevel(Universe u) => StationUpgradeCosts.Shares(u).Count;   // Welle Q (B3): eigene Kostenliste

    public static int LevelOf(Universe u, StationId id) => u.WelleO is { } s && s.Upgrades.TryGetValue(id.Value, out var l) ? l : 0;

    /// <summary>Produktionsfaktor (1 ohne Ausbau). Schneller Weg ohne Zustand.</summary>
    public static float Factor(Universe u, Station st)
    {
        if (u.WelleO is not { Upgrades.Count: > 0 } s || !s.Upgrades.TryGetValue(st.Id.Value, out var lv) || lv <= 0 || st.Owner != u.PlayerActor) return 1f;
        return 1f + Math.Min(lv, MaxLevel(u)) * MathF.Max(0f, StationUpgradesP.ProductionPerLevel(u));   // Welle P (B4b)
    }

    public static bool Applies(Universe u, Station st) =>
        st.Owner == u.PlayerActor && !st.IsBuildSite && st.Production.Count > 0
        && u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Government == GovernmentKind.None && !t.Hideout;

    public static float Cost(Universe u, Station st)
    {
        return StationUpgradeCosts.CostOf(u, st, LevelOf(u, st.Id) + 1);   // Welle Q (B3)
    }

    public static string? Issue(Universe u, StationId id)
    {
        if (MaxLevel(u) == 0) return "Stationsausbau ist abgeschaltet.";
        if (!u.Stations.TryGetValue(id, out var st)) return "Unbekannte Station.";
        if (!Applies(u, st)) return "Nur eigene Wirtschaftsstationen mit Produktion.";
        int lv = LevelOf(u, id);
        if (lv >= MaxLevel(u)) return $"Höchste Ausbaustufe ({lv}) erreicht.";
        float cost = Cost(u, st);
        if (u.PlayerWallet.Credits < cost) return $"Stufe {lv + 1} kostet {cost:0} Cr.";
        return null;
    }

    public static string Preview(Universe u, Station st)
    {
        int next = LevelOf(u, st.Id) + 1;
        string text = $"Ausbaustufe {next} ({Cost(u, st):0} Cr): {(1f + next * StationUpgradesP.ProductionPerLevel(u)):0.##}× Zutaten und Ausstoß je Zyklus{StationUpgradesP.Extra(u, next)}.";
        if (u.Rules.StationUpgradeHonest || u.Rules.StationUpgradeMaintenanceCut > 0f) return text + StationUpgradeR.PreviewSuffix(u, st);   // Welle R (R1)
        if (u.Rules.StationUpgradeCostsQ.Count == 0) return text;
        // Welle Q (B3): Ertragsschätzung (Obergrenze — ohne Absatz bringt mehr Ausstoß nichts)
        float gain = StationUpgradeCosts.NextGainPerHour(u, st);
        return text + (gain > 1f ? $" Mehrertrag ≈ +{gain:0} Cr/h (nach Auslastung und Abnahme geschätzt), amortisiert in ≈ {StationUpgradeCosts.Hours(Cost(u, st) / gain)} h." : " Derzeit kein Mehrertrag (keine Abnahme oder Station steht).");
    }

    public static string Upgrade(Universe u, StationId id)
    {
        var st = u.Stations[id];
        float cost = Cost(u, st);
        int lv = LevelOf(u, id) + 1;
        WelleOState.Of(u).Upgrades[id.Value] = lv;
        u.PlayerWallet.Credits -= cost;
        string msg = $"{st.Name} auf Ausbaustufe {lv} ({cost:0} Cr): {Factor(u, st):0.##}× Produktion je Zyklus{StationUpgradesP.Extra(u, lv)}"
            + (u.Rules.StationUpgradeMaintenanceCut > 0f ? $", Instandhaltung ×{StationUpgradeR.MaintenanceFactor(u, st):0.##}" : "") + ".";   // Welle R (R1b)
        u.Events.Publish(new StationUpgraded(id, lv, cost, msg));
        return msg;
    }

    /// <summary>Verwaiste Einträge (Station weg) aufräumen.</summary>
    public static void Prune(Universe u)
    {
        if (u.WelleO is not { Upgrades.Count: > 0 } s) return;
        foreach (var k in s.Upgrades.Keys.ToList()) if (!u.Stations.ContainsKey(new StationId(k))) s.Upgrades.Remove(k);
    }
}

/// <summary>Welle O (Wirtschaftsmodul, Intervall 50): Händlerzuschuss, Endspiel-Werften, Aufräumen.</summary>
public sealed class WelleOSystem : ISimSystem
{
    public const int Interval = 50;

    public void Step(Universe u, int dt)
    {
        EndgameEconomy.Grants(u);
        EndgameEconomy.Yards(u);
        StationUpgrades.Prune(u);
        GovernmentCosts.Prune(u);   // Welle S
    }
}

/// <summary>Welle O: Speichern/Laden/Hash (additiv, v17 bleibt).</summary>
public sealed class WelleOSave
{
    public List<int[]>? Prestige { get; set; }
    public List<int[]>? Upgrades { get; set; }
    public long GrantDay { get; set; } = -1;
    public float GrantSpent { get; set; }
}

public static class WelleOCodec
{
    static List<int[]>? L(SortedDictionary<int, int> d) => d.Count > 0 ? d.Select(kv => new[] { kv.Key, kv.Value }).ToList() : null;
    static void R(List<int[]>? l, SortedDictionary<int, int> d) { if (l is not null) foreach (var x in l) if (x.Length >= 2) d[x[0]] = x[1]; }

    public static void Save(Universe u, SaveGame s)
    {
        if (u.WelleO is not { } c || c.Empty) return;
        s.WelleO = new WelleOSave { Prestige = L(c.Prestige), Upgrades = L(c.Upgrades), GrantDay = c.GrantDay, GrantSpent = c.GrantSpent };
    }

    public static void Load(SaveGame s, Universe u)
    {
        if (s.WelleO is not { } w) return;
        var c = new WelleOState { GrantDay = w.GrantDay, GrantSpent = w.GrantSpent };
        R(w.Prestige, c.Prestige); R(w.Upgrades, c.Upgrades);
        u.WelleO = c;
    }

    public static void Mix(Universe u, Action<ulong> mix)
    {
        if (u.WelleO is not { } c || c.Empty) return;
        mix(0x1F61u);
        foreach (var (k, v) in c.Prestige) { mix((ulong)k + 0x1F62u); mix((ulong)v); }
        foreach (var (k, v) in c.Upgrades) { mix((ulong)k + 0x1F63u); mix((ulong)v); }
        mix((ulong)(c.GrantDay + 1)); mix(BitConverter.SingleToUInt32Bits(c.GrantSpent));
    }
}
