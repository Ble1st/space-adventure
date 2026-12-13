namespace SpaceSim.Core.Model;

/// <summary>Warenform: fest oder flüssig (Gase verdichtet). Flüssigstoffe reisen in Kanistern (Frachtmodul mit holds liquid).</summary>
public enum GoodForm { Solid, Liquid }

public sealed class Good
{
    public GoodId Id;
    /// <summary>Stabiler Schlüssel aus den Inhaltsdaten ("iron_ore"); Verweise zwischen Daten und Regeln laufen darüber.</summary>
    public string Key = "";
    public string Name = "";
    /// <summary>Farbe für Brocken und Anzeige (#RRGGBB).</summary>
    public string Color = "#c8c8c8";
    public float BasePrice;
    public float VolumePerUnit = 1f;
    /// <summary>Warenform aus den Inhaltsdaten; wird als eigener (optionaler) Wert im Save mitgespeichert (alte Spielstände ohne das Feld laden als <see cref="GoodForm.Solid"/>).</summary>
    public GoodForm Form = GoodForm.Solid;
    /// <summary>Phase 14: Warenkategorie aus den Inhaltsdaten (ore, refined, component, end, kit, fuel; Modul-Waren "module"); "" = keine. Gespeichert.</summary>
    public string Category = "";
}

public sealed class Recipe
{
    public Dictionary<GoodId, float> Inputs = new();
    public Dictionary<GoodId, float> Outputs = new();
    public int TicksPerCycle = 10;
    /// <summary>Ausbau Punkt 7: Schlüssel des Forschungsrezepts, wenn dieses Rezept aus der Forschung stammt (null = Grundrezept des Typs). Gespeichert.</summary>
    public string? Research;
}

public sealed class StockEntry
{
    public float Amount;
    /// <summary>Wunschbestand. Amount unter Target erhöht den Preis, darüber senkt er ihn.</summary>
    public float Target = 100f;
    public float Price;
    /// <summary>
    /// Phase 15: abgeleitete Annahmegrenze dieses Eintrags als Vielfaches des Wunschbestands (0 = <see cref="EconomyRules.OverstockFactor"/>). Wird jeden
    /// Tick vom <see cref="Simulation.MarketSystem"/> gesetzt (Regale ohne Rezept: <see cref="EconomyRules.ShelfOverstockFactor"/>, Exportwaren wieder der
    /// Überhang); nicht gespeichert, nicht im Hash — vor dem ersten Markt-Tick gilt die Regel.
    /// </summary>
    public float Overstock;
    /// <summary>
    /// Phase 15: abgeleitet (jeden Tick vom <see cref="Simulation.MarketSystem"/>, nicht gespeichert): reiner Produkt-Eintrag — die Station stellt die Ware
    /// her und verbraucht sie in keinem Rezept, sie nimmt also keine Lieferung an. Vorher fuhren Händler Energie zwischen Solar- und Kraftwerk hin und
    /// her (und Wasser zwischen Wasserwerken): Der Hersteller mit dem kleineren Lager kaufte sein eigenes Produkt teuer zu und ging pleite.
    /// </summary>
    public bool NoIntake;
    /// <summary>
    /// Ausbau Punkt 12: Tick der letzten Bewegung (Bestand hat sich geändert: Kauf, Lieferung, Verbrauch durch Schiffsbau, Reparatur, Upgrade …) dieses
    /// Eintrags; null = seit Weltbeginn (Tick 0) keine. Wird nur gesetzt, solange <see cref="EconomyRules.IdleShelfActive"/> an ist, und nur für
    /// Modulregale (<see cref="Simulation.IdleShelfSystem.Tracked"/>). Additiv gespeichert; im Hash nur gemischt, wenn gesetzt.
    /// </summary>
    public long? LastMove;
    /// <summary>
    /// Ausbau Punkt 12: zuletzt beobachteter Bestand eines Modulregals (<see cref="Simulation.IdleShelfSystem"/> vergleicht ihn alle 100 Ticks mit
    /// <see cref="Amount"/> — jede Änderung, gleich über welchen Weg, zählt als Bewegung). null = noch nicht beobachtet. Additiv gespeichert,
    /// im Hash nur gemischt, wenn gesetzt.
    /// </summary>
    public float? SeenAmount;
}

/// <summary>Phase 30: Größenklasse eines Stationstyps (wie bei Schiffen); XS = Kleinstation mit eigenem Radius (Satellit, Waffenstellung).</summary>
public enum StationSize { XS, S, M, L, XL }

/// <summary>
/// Phase 30: Regeln der Stationsgrößen (Körperradius, Grundhülle, Geschützgrenze, größte andockbare Schiffsklasse, Kosten-/Unterhaltsfaktor) — eine Tabelle,
/// keine Sonderfälle. XS hat keinen festen Radius (je Typ <c>radius</c>) und ist nicht andockbar.
/// </summary>
public static class StationSizes
{
    public static float Radius(StationSize s) => s switch { StationSize.S => 10f, StationSize.M => 15f, StationSize.L => 22f, StationSize.XL => 30f, _ => 3f };
    public static float BaseHull(StationSize s) => s switch { StationSize.S => 600f, StationSize.M => 800f, StationSize.L => 1400f, StationSize.XL => 2500f, _ => 200f };
    /// <summary>Höchste Zahl Geschützstellungen (XS: inklusive Punktverteidigung).</summary>
    public static int MaxGuns(StationSize s) => s switch { StationSize.XS => 7, StationSize.S => 2, StationSize.M => 3, StationSize.L => 4, _ => 6 };
    /// <summary>Größte Schiffsklasse, die andocken kann (null = keine).</summary>
    public static SlotSize? MaxShip(StationSize s) => s switch { StationSize.XS => null, StationSize.S => SlotSize.M, StationSize.M => SlotSize.L, _ => SlotSize.XL };
    /// <summary>Moderater Faktor auf Baukosten und Unterhalt.</summary>
    public static float CostFactor(StationSize s) => s switch { StationSize.S => 0.9f, StationSize.L => 1.1f, StationSize.XL => 1.2f, _ => 1f };
    public static StationSize Parse(string? text) => text switch
    {
        null or "" or "M" => StationSize.M, "XS" => StationSize.XS, "S" => StationSize.S, "L" => StationSize.L, "XL" => StationSize.XL,
        _ => throw new Content.WorldFormatException($"unbekannte Stationsgröße '{text}' (XS, S, M, L, XL)"),
    };
}

public sealed class StationType
{
    /// <summary>Phase 30: Größenklasse (JSON <c>size</c>, Vorgabe M) und Körperradius (aus der Klasse, bei XS bzw. mit JSON <c>radius</c> je Typ).</summary>
    public StationSize Size = StationSize.M;
    public float Radius = 15f;
    /// <summary>Phase 30: andockbar (alle außer XS).</summary>
    public bool Dockable => Size != StationSize.XS;
    public string Key = "";
    public string Name = "";
    public List<Recipe> Recipes = new();
    public float BuildCost = 5000f;
    public float UpkeepPerTick = 0.05f;
    /// <summary>Einnahmen aus Verkäufen außerhalb der simulierten Welt (Faucet).</summary>
    public float IncomePerTick;
    /// <summary>Dienst-Schlüssel, die Stationen dieses Typs anbieten, in Reihenfolge; Standard ["trade"] (Handel).</summary>
    public List<string> Services = new() { "trade" };
    /// <summary>
    /// Lager ohne Rezept (Phase 5a): Waren mit Anfangs- und Wunschbestand, für die eine neue Station dieses Typs zusätzlich zu den
    /// Rezepten einen Markteintrag bekommt (z. B. Module im Werftlager). Steht die Ware auch in einem Rezept, legt der Eintrag
    /// deren Anfangs-/Wunschbestand fest. Händler beliefern solche Lager über den normalen Handel.
    /// </summary>
    public List<StationStock> Stocks = new();
    /// <summary>
    /// Schiffshändler (Phase 5c, Dienst „shipdealer“): welche Schiffsklassen die Station aus ihrem Lager montiert und verkauft;
    /// null = Station verkauft keine Schiffe.
    /// </summary>
    public ShipDealerConfig? ShipDealer;
    /// <summary>Schiffshändler mit fertigen Schiffen (Dienst „shipstock“): Vorratsmodelle und Obergrenze; null = kein Vorrat.</summary>
    public DealerStockConfig? DealerStock;
    /// <summary>
    /// Phase 8: eigene Stückliste für den Bau einer Station dieses Typs (Ware → Einheiten); null = Regel
    /// <see cref="EconomyRules.ConstructionMaterials"/> × <see cref="EconomyRules.ConstructionMaterialShare"/> der Bausumme.
    /// </summary>
    public Dictionary<GoodId, float>? Construction;
    /// <summary>
    /// Phase 10: Regierungsform (Hauptquartier, Firmensitz, Sektor-HQ, Büro, Polizeiwache; JSON <c>government</c>). Regierungsstationen zahlen
    /// ihren Unterhalt aus der Kasse des Besitzers, sind vor Pleite geschützt und zählen nicht gegen die Bau-Obergrenzen.
    /// </summary>
    public GovernmentKind Government;
    /// <summary>Phase 10: Einflussgewicht einer Station dieses Typs in der Sektorkontrolle (JSON <c>influence</c>, Standard 1; Baustellen 0).</summary>
    public float Influence = 1f;
    /// <summary>Phase 10: Kann eine Station dieses Typs erobert werden (sofern die Regel <see cref="EconomyRules.AllowStationCapture"/> es erlaubt)? Standard ja.</summary>
    public bool Capturable = true;
    /// <summary>Phase 10: Kann eine Station dieses Typs zerstört werden (erst mit Kampf relevant)? Standard ja.</summary>
    public bool Destructible = true;
    /// <summary>
    /// Phase 11: Grundschutz einer Station dieses Typs auf der Lagekarte (JSON <c>security</c>, Standard 0): Wache, Hauptquartier und Sektor-HQ
    /// sichern ihren Sektor auch ohne Streife ein Stück ab (zählt nur für die Fraktion des Besitzers, die den Sektor hält).
    /// </summary>
    public float Security;
    /// <summary>
    /// Phase 11: Piratenversteck (JSON <c>hideout</c>): Heimat der Kaperschiffe eines gesetzlosen Akteurs. Zählt nicht gegen die Bau-Obergrenzen, geht
    /// nicht pleite und hat keinen Einfluss auf die Sektorkontrolle (Einfluss 0 in der Weltdatei).
    /// </summary>
    public bool Hideout;
    /// <summary>
    /// Phase 13: Forschungsbetrieb (JSON <c>research</c>, Stationstyp mit Regierungsform „research“): Takt, FP, Personalkosten, Grundverbrauch und
    /// Budget aus der Fraktionskasse; null = keine Forschungsstation.
    /// </summary>
    public ResearchConfig? Research;
    /// <summary>Phase 14: Exportsenke (JSON <c>export</c>); null = keine. Stationen dieses Typs stehen nur in Sektoren mit Planet.</summary>
    public ExportConfig? Export;
    /// <summary>Phase 28: Stationsverteidigung (JSON <c>defense</c>: Hülle, Schild, Panzerung, Geschütze, Punktabwehr); null = nur die Grundhülle, keine Geschütze.</summary>
    public StationDefenseConfig? Defense;
}

/// <summary>
/// Einschränkung des Schiffshändlers eines Stationstyps (SCHIFFSSLOTS.md, „Kleine Schiffe an anderen Stationen“): erlaubte Klassen
/// (null = alle), größte Klassengröße und Montagegebühr als Anteil auf Bausatz- und Materialpreis.
/// </summary>
public sealed class ShipDealerConfig
{
    /// <summary>Erlaubte Klassen-Schlüssel; null = alle Klassen (Werft).</summary>
    public List<string>? Classes;
    /// <summary>Größte Klassengröße, die die Station verkauft.</summary>
    public SlotSize MaxSize = SlotSize.XL;
    /// <summary>Montagegebühr: Kaufpreis = (Bausatz + Module zum Marktpreis) × (1 + Assembly).</summary>
    public float Assembly;
    /// <summary>Bauauftrag an der Werft: Helgen für Aufträge der Klassen S/M (gleichzeitige Montagen).</summary>
    public int Slipways = 2;
    /// <summary>Bauauftrag an der Werft: Großdocks für L/XL (geteilt mit den Großkampfschiff-Aufträgen der KI, Welle E).</summary>
    public int LargeDocks = 1;

    /// <summary>Darf diese Station Schiffe dieser Klasse verkaufen?</summary>
    public bool Allows(ShipClass cls) => cls.Size <= MaxSize && (Classes is null ? !cls.Restricted : Classes.Contains(cls.Key));
}

/// <summary>
/// Schiffshändler mit fertigen Schiffen (docs/SCHIFFE.md „Schiffshändler“, Regel <see cref="EconomyRules.ShipDealers"/>): Modelle, von denen die Station je
/// ein fertiges Schiff vorrätig hält (Ziel 1 je Modell), und die Obergrenze des ganzen Vorrats (fertig + bestellt + unterwegs). Nur Klassen S/M.
/// </summary>
public sealed class DealerStockConfig
{
    public List<string> Models = new();
    public int Max = 1;
}

/// <summary>Lagerposten eines Stationstyps: Ware, Anfangsbestand, Wunschbestand (Phase 5a, <see cref="StationType.Stocks"/>).</summary>
public sealed record StationStock(GoodId Good, float Amount, float Target);

public sealed class Station
{
    public StationId Id;
    public string TypeKey = "";
    /// <summary>
    /// Vor Pleite geschützt (Phase 8, STATIONEN.md „Essential aufgedröselt“; früher <c>Essential</c>): die Station wird bei Pleite nie
    /// aufgegeben. Quelle: JSON <c>essential</c> (Alias) bzw. <c>bankruptcyProtected</c>, Startwelt. Ob eine Station die letzte ihrer Kette ist
    /// (<c>Critical</c>), wird dagegen abgeleitet (<see cref="Simulation.StationCriticality"/>) und nicht gespeichert.
    /// </summary>
    public bool BankruptcyProtected;
    /// <summary>Baustelle (Phase 8): gesetzt, solange die Station im Bau ist (oder als verlassene Baustelle Material lagert); null = fertige Station.</summary>
    public BuildSite? Site;
    /// <summary>
    /// Phase 10 (STATIONEN.md „Essential aufgedröselt“): unzerstörbar und nicht eroberbar (Tutorial, Szenario); nur aus der Weltdatei
    /// (<c>immortal</c>), gespeichert. Die übrigen Eigenschaften (<c>Government</c>, <c>Capturable</c>, <c>Destructible</c>) folgen aus dem Typ
    /// (<see cref="Simulation.StationProtection"/>).
    /// </summary>
    public bool Immortal;
    /// <summary>Ist die Station eine Baustelle (auch verlassen)? Baustellen produzieren nicht, zahlen keinen Unterhalt und gehen nicht pleite.</summary>
    public bool IsBuildSite => Site is not null;
    /// <summary>
    /// Persönliches Lager des Spielers an dieser Station (Phase 8, Dienst „storage“ am Lagerhaus): Ware → Menge. Getrennt vom Markt; gespeichert.
    /// </summary>
    public Dictionary<GoodId, float> PlayerStorage = new();
    /// <summary>
    /// Schwarzmarkt: Hehlerware eines Verstecks (Ware → Menge; Dienst „blackmarket“, <see cref="Trading.BlackMarket"/>) — Beute der Kaperer und was der Spieler
    /// hier verkauft. Getrennt vom Markt (KI-Händler sehen sie nie); gespeichert, im Hash nur wenn nicht leer.
    /// </summary>
    public Dictionary<GoodId, float> BlackStock = new();
    /// <summary>Phase 14: angekaufte Chargen der Exportsenke, in Ankaufsreihenfolge; gespeichert. Leer bei Stationen ohne Exportsenke.</summary>
    public List<ExportBatch> Exports = new();
    /// <summary>
    /// Phase 15: offene Instandhaltung (Ware → fehlende Einheiten, höchstens ein Tagesbedarf; <see cref="Simulation.MaintenanceSystem"/>). Nur ein Statuswert:
    /// ohne Material verfällt nichts, die Station holt nach, sobald Material da ist. Gespeichert.
    /// </summary>
    public Dictionary<GoodId, float> MaintenanceBacklog = new();
    /// <summary>
    /// Ausbau Punkt 8: Zustand der Station (0..1, 1 = einwandfrei). Sinkt bei lange offener Instandhaltung, steigt mit Reparaturmaterial
    /// (<see cref="Simulation.StationWear"/>); unter <see cref="EconomyRules.WearSlowBelow"/> langsamere, unter <see cref="EconomyRules.WearStopBelow"/> keine Produktion.
    /// Gespeichert und gehasht nur, wenn ≠ 1.
    /// </summary>
    public float Integrity = 1f;
    public long BelowLimitSince = -1;
    /// <summary>Phase 19: Tick, an dem die Station fertig wurde (Startwelt 0); Schonfrist der Stilllegung. Gespeichert.</summary>
    public long BuiltTick;
    /// <summary>
    /// Phase 19: Auslastung — gleitender Mittelwert (Fenster <see cref="EconomyRules.UtilizationWindowTicks"/>) des Anteils der fälligen Produktionstakte, in
    /// denen mindestens ein Rezept lief (<see cref="Simulation.ProductionSystem"/>); 1 bei Baubeginn. Gespeichert und gehasht.
    /// </summary>
    public float Activity = 1f;
    /// <summary>Phase 19: wie <see cref="Activity"/>, Anteil der fälligen Takte, in denen nichts lief, weil Zutaten fehlten (der Rest pausierte ohne Abnehmer).</summary>
    public float Starved;
    /// <summary>
    /// Phase 20: als Ersatz in einer Versorgungspanik gebaut (<see cref="Simulation.SupplyPanic"/>): zählt gegen die Notreserve seines Kartenteils und wird
    /// nach Wiederverbindung bevorzugt stillgelegt, wenn er überzählig ist. Gespeichert.
    /// </summary>
    public bool Panic;
    /// <summary>Phase 22: Rentabilitätsmessung (Grund c für die Stilllegung; <see cref="Simulation.Profitability"/>). Gespeichert und gehasht.</summary>
    public ProfitMeter Profit = new();
    /// <summary>Phase 28: Kampfschaden (fehlende Hülle/Schild, Geschützuhren, ausgeschaltet); null = unbeschädigt. Gespeichert und gehasht nur, wenn gesetzt.</summary>
    public StationCondition? Condition;
    public string Name = "";
    public SectorId Sector;
    /// <summary>Besitzer (Phase 9: ein Akteur; die Startstationen gehören den Fraktionsakteuren, Id = Fraktions-Id).</summary>
    public ActorId Owner;
    public Vec2 Position;
    public float Credits;

    /// <summary>Kollisionsradius einer mittleren Station (Phase 30: Vorgabe; der echte Radius steht in <see cref="Radius"/>).</summary>
    public const float BodyRadius = 15f;
    /// <summary>
    /// Phase 30: Körper-/Kollisionsradius aus der Größenklasse des Typs (Baustellen: Radius des Zieltyps). Abgeleitet, nicht gespeichert
    /// (<see cref="Content.StationFactory"/> und das Laden setzen ihn).
    /// </summary>
    public float Radius = BodyRadius;
    /// <summary>Phase 30: andockbar (Typ nicht XS); abgeleitet wie <see cref="Radius"/>.</summary>
    public bool Dockable = true;
    /// <summary>Phase 30: größte Schiffsklasse, die hier andocken darf (null = jede; abgeleitet aus dem Typ, nicht gespeichert — schnelle Andockprüfung der Planer).</summary>
    public SlotSize? MaxShip;
    /// <summary>Phase 30: Kleinstation — seit wann ihr Sektor ruhig ist (−1 = nicht ruhig); Abbau nach langer Ruhe. Gespeichert, gehasht wenn gesetzt.</summary>
    public long CalmSince = -1;
    /// <summary>
    /// Eigene Stationen: Drehung des Modells um die Hochachse in Grad (rein optisch — der Core rechnet mit Kreis-Hindernissen). 0 = Vorgabe (alle KI-Stationen,
    /// alte Spielstände). Gespeichert und gehasht nur, wenn gesetzt; die Baustelle trägt sie, die fertige Station übernimmt sie.
    /// </summary>
    public float Rotation;
    /// <summary>Ausgleich (Regel <see cref="EconomyRules.CapitulationCooldownTicks"/>): bis zu diesem Tick kann die Station nicht erneut kapitulieren (0 = keine Sperre).</summary>
    public long CapitulationLockUntil;
    /// <summary>Tankerrettung: Minizisterne dieser Raffinerie — 0 = noch nie gebaut (sofort bauen), −1 = steht oder wird gerade gebraucht, sonst Tick, ab dem eine verlorene ersetzt wird. Gespeichert, gehasht nur wenn ≠ 0.</summary>
    public long TankerRespawnAt;
    /// <summary>Fahrgastsystem (<c>npcPassengers</c>): wartende Fahrgäste an dieser (bewohnten) Station; wächst nach Größe, Linienschiffe und Taxis holen sie ab. Gespeichert, gehasht nur wenn &gt; 0.</summary>
    public float Waiting;
    /// <summary>Ausgleich (Regel <see cref="EconomyRules.PlayerUpkeepFloorActive"/>): Regierungsstation des Spielers, deren Unterhalt nicht bezahlt ist — außer Betrieb.</summary>
    public bool Unpaid;
    /// <summary>Welle C (Regel <see cref="EconomyRules.PlayerUpkeepPriority"/>): vom Spieler ruhen gelassene eigene Behörde — kein Unterhalt, kein Einfluss, kein Gericht.</summary>
    public bool Dormant;

    /// <summary>Parkposition eines Schiffs an der Station, knapp außerhalb des Körpers (Radius + 7; mittlere Station wie bisher 22).</summary>
    public Vec2 DockPoint(ShipId ship) => Position + Vec2.FromAngle(ship.Value * 2.4f) * (Radius + 7f);

    /// <summary>Phase 30: Liegeplatz-Erkennung (Radius + 15; mittlere Station wie bisher 30).</summary>
    public float BerthRadius => Radius + 15f;

    /// <summary>Phase 30: Schutzzone gegen Überfälle (Radius + Abstand der Regel; mittlere Station wie bisher 35). Nicht andockbare Stationen haben keine.</summary>
    public float SafeRadius(EconomyRules r) => Dockable ? Radius + (r.StationSafeRadius - BodyRadius) : 0f;
    public List<Recipe> Production = new();
    public Dictionary<GoodId, StockEntry> Market = new();

    /// <summary>
    /// Wie viele Einheiten die Station noch annimmt, bevor ihr Lager voll ist (Wunschbestand × <see cref="EconomyRules.OverstockFactor"/>).
    /// Eine volle Station kauft nicht mehr – sonst würde Beifang einer Erzmischung ewig auf Halde landen.
    /// </summary>
    public float AcceptableUnits(GoodId good, EconomyRules rules) =>
        !Market.TryGetValue(good, out var e) ? 0f : AcceptableUnits(e, rules);

    /// <summary>Wie <see cref="AcceptableUnits(GoodId, EconomyRules)"/> für einen schon nachgeschlagenen Markteintrag dieser Station (Phase 17: spart die Suche).</summary>
    public float AcceptableUnits(StockEntry e, EconomyRules rules) =>
        // Phase 8: Eine Baustelle nimmt genau das noch fehlende Material an (verlangt − geliefert); verlassene Baustellen nichts mehr
        Site is { } site ? (site.Abandoned ? 0f : MathF.Max(0f, e.Target - e.Amount))
        : e.NoIntake ? 0f
        : MathF.Max(0f, e.Target * (e.Overstock > 0f ? e.Overstock : rules.OverstockFactor) - e.Amount);

    /// <summary>
    /// Lagerware ohne Rezept (Phase 5a, <see cref="StationType.Stocks"/>): Die Station führt die Ware, aber kein Rezept verwendet oder
    /// erzeugt sie (z. B. Module im Werftlager). KI-Händler beliefern solche Lager, kaufen dort aber nicht ein — sonst pendelt die Ware
    /// zwischen Lager und Fabrik (die Fabrik kauft ihr leeres Produkt teuer zurück). Spieler und spätere Dienste dürfen dort kaufen.
    /// </summary>
    public bool IsStockOnly(GoodId good) => Market.ContainsKey(good) && RoleOf(good) == 0;

    /// <summary>Phase 15: Verbraucht ein Rezept der Station diese Ware?</summary>
    public bool Consumes(GoodId good) => (RoleOf(good) & RoleInput) != 0;

    /// <summary>Phase 14: Stellt eine Rezeptzeile der Station diese Ware her? KI-Händler kaufen nur beim Hersteller ein.</summary>
    public bool Produces(GoodId good) => (RoleOf(good) & RoleOutput) != 0;

    /// <summary>Bits von <see cref="RoleOf"/>: Zutat eines Rezepts bzw. Produkt eines Rezepts.</summary>
    public const byte RoleInput = 1, RoleOutput = 2;

    // Phase 17 (Leistung): Rolle je Ware über alle Rezepte (Zutat/Produkt), einmal aufgebaut statt bei jeder Abfrage alle Rezepte zu durchsuchen.
    // Rezepte werden zur Laufzeit nur als Ganzes angehängt, entfernt oder ausgetauscht (Fabrik, Bauabschluss = neue Station, Laden, Tests), nie in ihren
    // Zutaten/Produkten verändert. Gültig daher, solange es dieselbe Liste mit derselben Länge und demselben ersten und letzten Rezept ist (O(1)-Prüfung
    // bei jeder Abfrage).
    byte[] _roles = Array.Empty<byte>();
    List<Recipe>? _rolesList;
    int _rolesCount = -1;
    Recipe? _rolesFirst, _rolesLast;

    /// <summary>Rolle der Ware in den Rezepten der Station: 0 = keine, <see cref="RoleInput"/>, <see cref="RoleOutput"/> (oder beides).</summary>
    public byte RoleOf(GoodId good) => RoleIn(Roles(), good);

    /// <summary>
    /// Rollen aller Waren (Index = <see cref="GoodId.Value"/>, siehe <see cref="RoleIn"/>), einmal geprüft — für Schleifen über viele Waren einer Station.
    /// Das Feld gilt nur, solange die Rezepte der Station nicht geändert werden.
    /// </summary>
    public byte[] Roles()
    {
        if (!RolesValid()) RebuildRoles();
        return _roles;
    }

    /// <summary>Rolle einer Ware in einem Feld aus <see cref="Roles"/>.</summary>
    public static byte RoleIn(byte[] roles, GoodId good)
    {
        int i = good.Value;
        return (uint)i < (uint)roles.Length ? roles[i] : (byte)0;
    }

    bool RolesValid()
    {
        var list = Production;
        int n = list.Count;
        return ReferenceEquals(list, _rolesList) && n == _rolesCount
            && (n == 0 || (ReferenceEquals(list[0], _rolesFirst) && ReferenceEquals(list[n - 1], _rolesLast)));
    }

    void RebuildRoles()
    {
        int max = 0;
        foreach (var r in Production)
        {
            foreach (var g in r.Inputs.Keys) max = Math.Max(max, g.Value);
            foreach (var g in r.Outputs.Keys) max = Math.Max(max, g.Value);
        }
        var roles = new byte[max + 1];
        foreach (var r in Production)
        {
            foreach (var g in r.Inputs.Keys) if (g.Value >= 0) roles[g.Value] |= RoleInput;
            foreach (var g in r.Outputs.Keys) if (g.Value >= 0) roles[g.Value] |= RoleOutput;
        }
        int n = Production.Count;
        _roles = roles; _rolesList = Production; _rolesCount = n;
        _rolesFirst = n > 0 ? Production[0] : null; _rolesLast = n > 0 ? Production[n - 1] : null;
    }

    public StockEntry Stock(GoodId good)
    {
        if (!Market.TryGetValue(good, out var e)) Market[good] = e = new StockEntry();
        return e;
    }
}
