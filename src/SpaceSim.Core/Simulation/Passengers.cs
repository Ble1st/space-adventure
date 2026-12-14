using SpaceSim.Core.Events;
using SpaceSim.Core.Localization;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Fahrgastsystem der KI (docs/FLOTTEN.md Abschnitt 13 „Linienverkehr“): reine Regeln und Auswertungen — bewohnte Stationen, Fahrpreis, Lösegeld, Anzeigetext.
/// Die Ausführung (Aufkommen, Linien, Schiffe, Käufe) liegt in <see cref="PassengerSystem"/>. Alles hängt am Schalter <see cref="EconomyRules.NpcPassengers"/>;
/// aus = kein Zustand, kein Zufall, die Welt ist bitgleich. Kein neues Geld: das Fahrgeld zahlt die Abfahrtstation aus ihrer Kasse in die Betriebskasse des
/// Schiffs; Unterhalt und Treibstoff zahlt der Betreiber (das Schiff selbst) wie jedes KI-Schiff.
/// </summary>
public static class Passengers
{
    /// <summary>Ab so vielen Plätzen ist ein Schiff ein Linienschiff (Pelikan 20), darunter ein Taxi (Pendler 2).</summary>
    public const int LinerMinSeats = 8;

    /// <summary>Ist es ein Linien- oder Taxischiff der KI?</summary>
    public static bool IsPassengerShip(Ship s) => s.Role is ShipRole.Liner or ShipRole.Taxi && s.Controller == Controller.Ai;

    /// <summary>Fahrgastplätze des Schiffs (Summe der Kabinen).</summary>
    public static int Seats(Ship s) => s.Stats.Passengers;

    /// <summary>Größenindex für Aufkommen und Pool (0 S … 3 XL); −1 = XS (erzeugt keine Fahrgäste).</summary>
    public static int SizeIndex(Universe u, Station st) =>
        u.StationTypes.TryGetValue(st.TypeKey, out var t) ? t.Size switch { StationSize.S => 0, StationSize.M => 1, StationSize.L => 2, StationSize.XL => 3, _ => -1 } : -1;

    /// <summary>
    /// Bewohnte Station: fertig, andockbar, in Betrieb, ihr Typ steht in <see cref="EconomyRules.PassengerStationTypes"/> und sie gehört einer KI-Fraktion (Staat oder Gilde,
    /// nicht Gesetzlosen, nicht dem Spieler — der Spieler hat sein eigenes Auftragsbrett). Rein.
    /// </summary>
    public static bool IsInhabited(Universe u, Station st)
    {
        if (st.IsBuildSite || !st.Dockable || st.Dormant || st.Unpaid || !u.Rules.PassengerStationTypes.Contains(st.TypeKey) || SizeIndex(u, st) < 0) return false;
        if (u.FactionOf(st) is not { } f || !u.IsNpcFaction(f) || !u.Actors.TryGetValue(new ActorId(f.Value), out var a)) return false;
        return a.Kind is ActorKind.State or ActorKind.Guild;
    }

    /// <summary>Erzeugtes Aufkommen je Tick der Station (0 = keines).</summary>
    public static float RateOf(Universe u, Station st)
    {
        int i = SizeIndex(u, st);
        return i < 0 || i >= u.Rules.PassengerRate.Length ? 0f : u.Rules.PassengerRate[i];
    }

    /// <summary>Höchstzahl wartender Fahrgäste der Station.</summary>
    public static float PoolOf(Universe u, Station st)
    {
        int i = SizeIndex(u, st);
        return i < 0 || i >= u.Rules.PassengerPool.Length ? 0f : u.Rules.PassengerPool[i];
    }

    /// <summary>Fahrpreis je Fahrgast für eine Fahrt von <paramref name="ticks"/> Ticks.</summary>
    public static float Fare(Universe u, float ticks) => u.Rules.PassengerFareBase + u.Rules.PassengerFarePerTick * MathF.Max(0f, ticks);

    /// <summary>Linie des Schiffs (null = keine).</summary>
    public static PassengerLine? LineOf(Universe u, Ship s)
    {
        if (s.LineId == 0) return null;
        foreach (var l in u.Lines) if (l.Id == s.LineId) return l;
        return null;
    }

    /// <summary>Linie mit dieser Id (null = keine).</summary>
    public static PassengerLine? Line(Universe u, int id)
    {
        foreach (var l in u.Lines) if (l.Id == id) return l;
        return null;
    }

    /// <summary>Anzahl der Linienschiffe/Taxis der KI mit dieser Rolle (Kauf- und Grenzprüfung).</summary>
    public static int CountShips(Universe u, ShipRole role)
    {
        int n = 0;
        foreach (var s in u.ShipsById()) if (s.Role == role && s.Controller == Controller.Ai) n++;
        return n;
    }

    /// <summary>Kurzer Haltestellenname: der Sektorname ohne „Sektor “, bei zwei Haltestellen im selben Sektor der Stationsname.</summary>
    public static string StopName(Universe u, PassengerLine line, int index)
    {
        if (index < 0 || index >= line.Stops.Count || !u.Stations.TryGetValue(line.Stops[index], out var st)) return "?";
        bool shared = false;
        for (int i = 0; i < line.Stops.Count; i++)
            if (i != index && u.Stations.TryGetValue(line.Stops[i], out var o) && o.Sector == st.Sector) shared = true;
        if (shared) return st.Name;
        string name = u.Sectors.TryGetValue(st.Sector, out var sec) ? sec.Name : st.Name;
        return name.StartsWith("Sektor ", StringComparison.Ordinal) ? name[7..] : name;
    }

    /// <summary>Linienname für die Anzeige: „Alpha – Delta“ (Rundkurs: „Alpha – Delta – Beta“).</summary>
    public static string LineName(Universe u, PassengerLine line)
    {
        var parts = new List<string>();
        for (int i = 0; i < line.Stops.Count; i++) parts.Add(StopName(u, line, i));
        return string.Join(" – ", parts);
    }

    /// <summary>
    /// Anzeigetext für Zielkarte und Scan: „Linie Alpha – Delta · 14/20 Fahrgäste“ bzw. „Taxi · 2/2 Fahrgäste“; null = kein Fahrgastschiff der KI.
    /// </summary>
    public static string? Describe(Universe u, Ship s)
    {
        if (!IsPassengerShip(s)) return null;
        int seats = Seats(s);
        if (s.Role == ShipRole.Taxi) return Loc.F("Taxi · {0}/{1} Fahrgäste", s.Pax, seats);
        var line = LineOf(u, s);
        return line is null ? Loc.F("Linienschiff · {0}/{1} Fahrgäste", s.Pax, seats) : Loc.F("Linie {0} · {1}/{2} Fahrgäste", LineName(u, line), s.Pax, seats);
    }

    /// <summary>Kürzer werdende Formen des Anzeigetexts (für schmale Felder, längste zuerst); leer = kein Fahrgastschiff der KI.</summary>
    public static IReadOnlyList<string> DescribeOptions(Universe u, Ship s)
    {
        if (Describe(u, s) is not { } full) return Array.Empty<string>();
        int seats = Seats(s);
        var list = new List<string> { full };
        if (s.Role == ShipRole.Liner && LineOf(u, s) is { } line) list.Add(Loc.F("Linie {0} · {1}/{2}", LineName(u, line), s.Pax, seats));
        list.Add(Loc.F("{0}/{1} Fahrgäste", s.Pax, seats));
        list.Add($"{s.Pax}/{seats}");
        return list;
    }

    /// <summary>
    /// Fahrplanauskunft für den Funk (Hail): Linie, aktueller bzw. nächster Halt, danach, Auslastung; beim Taxi das Ziel der Fahrt. null = kein Fahrgastschiff der KI.
    /// </summary>
    public static string? Schedule(Universe u, Ship s)
    {
        if (!IsPassengerShip(s)) return null;
        int seats = Seats(s);
        if (s.Role == ShipRole.Taxi)
        {
            if (s.Pax > 0 && u.Stations.TryGetValue(s.HomeBase, out var dest)) return Loc.F("Fahrt zu {0} — {1} Fahrgäste an Bord.", dest.Name, s.Pax);
            if (u.Stations.TryGetValue(s.HomeBase, out var pick)) return Loc.F("Holt Fahrgäste ab: {0}.", pick.Name);
            return Loc.T("Wartet auf Fahrgäste.");
        }
        var line = LineOf(u, s);
        if (line is null || line.Stops.Count < 2 || s.LineStop < 0 || s.LineStop >= line.Stops.Count) return Loc.T("Keine feste Linie.");
        int n = line.Stops.Count;
        bool atStop = s.MinePhase == MinePhase.Idle && s.Transit is null;
        int next = atStop ? (s.LineStop + 1) % n : s.LineStop;
        int after = (next + 1) % n;
        string head = Loc.F("Linie {0}.", LineName(u, line));
        string where = atStop ? Loc.F("Hält in {0}, weiter nach {1}.", StopName(u, line, s.LineStop), StopName(u, line, next))
            : Loc.F("Nächster Halt {0}, danach {1}.", StopName(u, line, next), StopName(u, line, after));
        return $"{head} {where} {Loc.F("{0}/{1} Fahrgäste an Bord.", s.Pax, seats)}";
    }

    /// <summary>
    /// Lösegeld, das die Fahrgäste an Bord wert sind (Fahrgäste × <see cref="EconomyRules.PassengerRansomPerPax"/>, höchstens die Betriebskasse des Schiffs);
    /// 0 ohne Fahrgäste oder mit ausgeschaltetem Schalter. Fließt in den Beutewert (<see cref="ThreatMap.CargoValue"/>), damit Kaperer Linienschiffe als Beute sehen.
    /// </summary>
    public static float RansomOf(Universe u, Ship s)
    {
        if (!u.Rules.NpcPassengers || s.Pax <= 0 || !IsPassengerShip(s)) return 0f;
        return MathF.Min(MathF.Max(0f, s.Credits), s.Pax * u.Rules.PassengerRansomPerPax);
    }

    /// <summary>
    /// Polizeigeleit: Eine Streife im Raidbereich hilft einem Linienschiff mit Fahrgästen sicher (kein Zufallswurf) — in Sektoren mit Gefahr ab
    /// <see cref="EconomyRules.LinerEscortRisk"/> (Lagekarte) immer, sonst wie jeder andere Händler nach der Ansprechchance. Rein, ohne Zufall.
    /// </summary>
    public static bool PoliceAlways(Universe u, Ship victim) =>
        u.Rules.NpcPassengers && victim.Pax > 0 && IsPassengerShip(victim) && ThreatMap.RiskOf(u, ThreatMap.Where(u, victim).Sector) >= u.Rules.LinerEscortRisk;

    /// <summary>Lösegeld bezahlen: aus der Betriebskasse des Opfers (kein neues Geld); liefert den Betrag (0 = nichts).</summary>
    public static float TakeRansom(Universe u, Ship victim, ActorId raider)
    {
        float amount = RansomOf(u, victim);
        if (amount <= 0f) return 0f;
        victim.Credits -= amount;
        u.Events.Publish(new PassengerRansomPaid(victim.Id, raider, amount));
        return amount;
    }

    /// <summary>
    /// Verlust eines Linienschiffs mit Fahrgästen (aus <see cref="Combat.Engage.Destroy"/> vor dem Abgang): die Betreiberfraktion verliert Ansehen beim Täter
    /// (<see cref="EconomyRules.LinerLossRelation"/>, Beziehung zum Besitzer des Überfallers bzw. des ersten Gegners).
    /// </summary>
    public static void OnLost(Universe u, Encounter e, Ship ship)
    {
        if (!u.Rules.NpcPassengers || !IsPassengerShip(ship) || ship.Pax <= 0) return;
        ActorId killer = e.RaiderOwner;
        if (killer.Value == 0)
            foreach (var p in e.Participants)
                if (p.Active && u.Ships.TryGetValue(p.Ship, out var o) && o.Owner != ship.Owner && p.Ship != ship.Id && p.Side != SideOf(e, ship.Id)) { killer = o.Owner; break; }
        float loss = MathF.Max(0f, u.Rules.LinerLossRelation);
        var op = ship.Owner;
        if (killer.Value != 0 && loss > 0f && op != killer && u.Actors.ContainsKey(op) && u.Actors.ContainsKey(killer))
            Relations.Set(u, op, killer, Relations.Effective(u, op, killer) - loss);
        u.Events.Publish(new LinerLost(ship.Id, op, killer, ship.Pax, loss));
    }

    static int SideOf(Encounter e, ShipId id)
    {
        foreach (var p in e.Participants) if (p.Ship == id) return p.Side;
        return -1;
    }
}
