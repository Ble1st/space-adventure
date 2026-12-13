using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Welle R (R1): Stationsausbau ehrlich und lohnend. Befund Test 63 (106 eigene Wirtschaftsstationen, Spielstand 1,44 Mio.): die Schätzung der Welle Q
/// (<see cref="StationUpgradeCosts.NextGainPerHour"/>, Wertschöpfung × Auslastung × Zuwachs) versprach +33 707 Cr/h; gemessen brachte Stufe 1 im Endspiel nichts
/// (Spieler gesamt +329 529 gegen +376 552 ohne Ausbau — Absatz begrenzt). Ursache: die Formel rechnet mit der Auslastung, aber eine Station, die pausiert, weil ihr
/// Lager voll ist, pausiert mit mehr Ausstoß je Takt nur öfter. (a) Die Anzeige rechnet mit Mehrabsatz nur, wenn die Station ihre Takte ausschöpft
/// (<see cref="EconomyRules.StationUpgradePausedLimit"/>, <see cref="EconomyRules.StationUpgradeStarvedLimit"/>), sonst „Absatz begrenzt – kaum Mehrertrag“.
/// (b) Echter Nutzen unabhängig vom Absatz: Instandhaltung −<see cref="EconomyRules.StationUpgradeMaintenanceCut"/> je Stufe (eigene Ausgabe gespart, keine
/// Geldschöpfung, wirkt nur an eigenen ausgebauten Stationen). Rein bis auf <see cref="Maintenance.StationFactor"/> (Bedarf).
/// </summary>
public static class StationUpgradeR
{
    /// <summary>Faktor auf den Instandhaltungsbedarf (1 ohne Ausbau, ohne Regel oder für fremde Stationen). Schneller Weg ohne Zustand.</summary>
    public static float MaintenanceFactor(Universe u, Station st)
    {
        float cut = u.Rules.StationUpgradeMaintenanceCut;
        if (cut <= 0f || u.WelleO is not { Upgrades.Count: > 0 } s || !s.Upgrades.TryGetValue(st.Id.Value, out var lv) || lv <= 0 || st.Owner != u.PlayerActor) return 1f;
        return MathF.Max(0f, 1f - Math.Min(lv, StationUpgrades.MaxLevel(u)) * cut);
    }

    const float Hour = SimClock.TicksPerSecond * 3600f;

    /// <summary>Wert des vollen Instandhaltungsbedarfs (Basispreise) je Spielstunde, ohne Ausbau.</summary>
    public static float MaintenancePerHour(Universe u, Station st)
    {
        if (!Maintenance.Applies(u, st) || !u.StationTypes.TryGetValue(st.TypeKey, out var t)) return 0f;
        float perDay = 0f;
        foreach (var (g, d) in Maintenance.NeedPerDay(u, t)) perDay += d * u.Goods[g].BasePrice;
        return perDay * Hour / MathF.Max(1f, u.Rules.DayTicks);
    }

    /// <summary>Ersparnis der nächsten Stufe an Instandhaltung je Spielstunde (0 ohne Regel).</summary>
    public static float NextSavingPerHour(Universe u, Station st) =>
        u.Rules.StationUpgradeMaintenanceCut > 0f && StationUpgrades.LevelOf(u, st.Id) < StationUpgrades.MaxLevel(u)
            ? MaintenancePerHour(u, st) * u.Rules.StationUpgradeMaintenanceCut : 0f;

    /// <summary>Pausierte Takte (Lager voll / keine Abnahme): 1 − Auslastung − Mangel.</summary>
    public static float PausedShare(Station st) => MathF.Max(0f, 1f - Math.Clamp(st.Activity, 0f, 1f) - Math.Clamp(st.Starved, 0f, 1f));

    /// <summary>
    /// Mehrertrag aus Mehrabsatz je Spielstunde und der Grund, warum es keinen gibt (null = Schätzung gilt). Mit der Regel nur, wenn die Station ihre Takte
    /// ausschöpft; sonst die Schätzung der Welle Q (Obergrenze).
    /// </summary>
    public static (float Gain, string? Limit) SalesGain(Universe u, Station st, StationUpgradeCosts.Market? market = null)
    {
        var r = u.Rules;
        if (!r.StationUpgradeHonest) return (StationUpgradeCosts.NextGainPerHour(u, st, market), null);
        if (st.Activity <= 0.01f && st.Starved <= 0.01f) return (0f, "Station steht – kein Mehrertrag");
        if (st.Starved >= r.StationUpgradeStarvedLimit) return (0f, "Zutaten fehlen – kaum Mehrertrag");
        if (PausedShare(st) >= r.StationUpgradePausedLimit) return (0f, "Absatz begrenzt – kaum Mehrertrag");
        float gain = StationUpgradeCosts.NextGainPerHour(u, st, market);
        return gain > 1f ? (gain, null) : (0f, "keine offene Nachfrage – kaum Mehrertrag");
    }

    /// <summary>Anzeige der nächsten Stufe (Besitz → Stationen): Kosten, Wartungsersparnis, Absatz (oder Grenze), Amortisation. null ohne nächste Stufe.</summary>
    public static string? NextLine(Universe u, Station st) => NextLines(u, st) is { Count: > 0 } l ? l[0] : null;

    /// <summary>Dieselbe Zeile in Formen von lang nach kurz (die Ansicht nimmt die erste, die passt). Leer ohne nächste Stufe.</summary>
    public static IReadOnlyList<string> NextLines(Universe u, Station st)
    {
        int next = StationUpgrades.LevelOf(u, st.Id) + 1;
        float cost = StationUpgradeCosts.CostOf(u, st, next);
        if (cost <= 0f) return Array.Empty<string>();
        var (gain, limit) = SalesGain(u, st);
        float save = NextSavingPerHour(u, st), total = gain + save;
        int cut = (int)MathF.Round(u.Rules.StationUpgradeMaintenanceCut * 100f);
        string amort = total > 1f ? $"amortisiert in ≈ {StationUpgradeCosts.Hours(cost / total)} h" : "rechnet sich nicht";
        string amortS = total > 1f ? $"≈ {StationUpgradeCosts.Hours(cost / total)} h" : "lohnt nicht";
        string sales = limit ?? $"Absatz ≈ +{gain:0} Cr/h";
        string salesS = limit is null ? $"Absatz +{gain:0}/h" : limit.Split(" – ")[0].Replace("keine offene Nachfrage", "keine Nachfrage");
        string wart = save > 0f ? $"Wartung −{cut} % (≈ {save:0} Cr/h)" : "", wartS = save > 0f ? $"Wartung −{save:0}/h" : "";
        string J(params string[] p) => string.Join(" · ", p.Where(x => x.Length > 0));
        return new[]
        {
            J($"Ausbau {next}: {cost:0} Cr", wart, sales, amort),
            J($"Ausbau {next}: {cost:0} Cr", wartS, salesS, amort),
            J($"Stufe {next}: {cost:0} Cr", wartS, salesS, amortS),
        };
    }

    /// <summary>Anhang an die Comms-Vorschau (<see cref="StationUpgrades.Preview"/>).</summary>
    public static string PreviewSuffix(Universe u, Station st)
    {
        var (gain, limit) = SalesGain(u, st);
        float save = NextSavingPerHour(u, st), total = gain + save;
        string s = save > 0f ? $" Instandhaltung −{u.Rules.StationUpgradeMaintenanceCut * 100f:0} % je Stufe (spart ≈ {save:0} Cr/h, unabhängig vom Absatz)." : "";
        s += limit is not null ? $" {limit} (die Station pausiert oder wartet auf Zutaten)." : $" Mehrabsatz ≈ +{gain:0} Cr/h (nach Auslastung und offener Nachfrage).";
        float cost = StationUpgrades.Cost(u, st);
        return s + (total > 1f ? $" Zusammen amortisiert in ≈ {StationUpgradeCosts.Hours(cost / total)} h." : " Rechnet sich derzeit nicht.");
    }
}

/// <summary>
/// Welle R (R2): Fondskauf für Schürfer. Befund Test 63 (Spielstand 1,2 Mio., 200 000 Ticks ohne Bot): der Fonds ist nicht auf Händler beschränkt — er kaufte
/// keinen Schürfer, weil <see cref="FleetSystem.CanGrow"/> zu Recht sperrte: 3–5 Schürfer lagen untätig, Erz kostete 0,4–0,6× Basis, alle Erzabnehmer waren
/// Spielerstationen mit vollem Lager oder pausierter Produktion (Stahl und Kupfer im Überfluss). Die 34 „unrentabel“ Ausgemusterten waren Schiffe, deren Erz
/// niemand mehr brauchte. Ein Nachkauf auf 85 % der Grenze erzeugt nur Schiffe, die nach der Schonfrist wieder gehen. Deshalb eigener, tieferer Boden für die
/// Aufgabe „mine“ und kein Fondskauf, solange irgendein KI-Schürfer untätig liegt (auch ein armer — <see cref="FleetSystem.CanGrow"/> zählt nur reiche). Rein.
/// </summary>
public static class MineFundR
{
    public static bool IsMine(IShipJob job) => job.Role == ShipRole.Miner;

    /// <summary>Boden des Fondskaufs für diese Aufgabe.</summary>
    public static float FloorShare(Universe u, IShipJob job) =>
        IsMine(job) && u.Rules.TraderFundMineFloorShare > 0f ? u.Rules.TraderFundMineFloorShare : TraderFund.FloorShare(u);

    /// <summary>Sperrt ein untätiger Schürfer den Fondskauf eines Schürfers im Kartenteil <paramref name="partKey"/>?</summary>
    public static bool Blocks(Universe u, IShipJob job, int partKey)
    {
        if (!IsMine(job) || !u.Rules.TraderFundMineNeedsWork) return false;
        int idle = u.Rules.ExpandIdleTicks > 0 ? u.Rules.ExpandIdleTicks : 1000;
        foreach (var s in u.Ships.Values)
            if (s.IsEconomyAi && s.Role == ShipRole.Miner && s.Transit is null && s.Order is null && s.IdleSince >= 0 && u.Tick - s.IdleSince >= idle
                && FleetCapacity.PartOf(u, s) == partKey) return true;
        return false;
    }
}

/// <summary>
/// Welle R (R3): Freunde bleiben neutral. Eine KI-Fraktion mit Beziehung zum Spieler ≥ Vertragsschwelle in beide Richtungen
/// (<see cref="TreatyP.RelationOk"/>) tritt keiner Koalition bei und verlässt eine bestehende (sie zerfällt, wenn danach weniger als zwei Mitglieder bleiben).
/// Freundschaft (Spenden, Aufträge) ist damit ein friedlicher Schutz vor der Koalition — wie der Vertrag selbst. Rein.
/// </summary>
public static class CoalitionFriendsR
{
    public static bool Spared(Universe u, FactionId f)
    {
        if (!u.Rules.CoalitionSparesFriends || u.PlayerFaction is null) return false;
        float a = Relations.Effective(u, (ActorId)f, u.PlayerActor), b = Relations.Effective(u, u.PlayerActor, (ActorId)f);
        return TreatyP.RelationOk(u, MathF.Min(a, b));
    }

    /// <summary>Zeile für Diplomatie/„Deine Fraktion“ (null = nicht befreundet oder Regel aus).</summary>
    public static string? Line(Universe u, FactionId f) =>
        Spared(u, f) ? $"Befreundet (Beziehung ≥ {TreatyP.MinRelation(u):0.00}) — tritt keiner Koalition gegen dich bei." : null;
}

/// <summary>
/// Welle R (R5): Steuern einer Banditenfraktion ohne Sitz versickern. Befund Test 65 (Kassenprobe ab Spielstand 800 000, 20 000 Ticks): Kasse +39 028, davon
/// Steuer +40 228 (Vermögensabgabe einer Mitgliedsfirma und ihrer Schiffe), Kosten −1 200 — ohne Station, Sektor und Sitz wuchs die Kasse auf 1,3 Mio. Mit Sitz
/// unverändert (Abgrund-Steuern der NPC-Welt). Rein.
/// </summary>
public static class BanditTaxR
{
    public static FactionId? Filter(Universe u, FactionId? authority)
    {
        if (authority is not { } f || !u.Rules.BanditNoTaxWithoutSeat || !Bandits.IsEstablished(u, f)) return authority;
        return Bandits.Seat(u, f) is null ? null : authority;
    }
}

/// <summary>
/// Welle R (R4): Wem gehört eine Station, und ist ihr Angriff ein Verbrechen? Dieselben Bedingungen wie die Meldung (<see cref="Wanted.ReportAssault"/>,
/// <see cref="Combat.Siege"/>): eigener Besitz, Krieg mit dem Besitzer, Strafexpedition gegen Banditen (<see cref="BanditPunitive.Allowed"/>) — sonst
/// Verbrechen bei den zuständigen Fraktionen. Befund Test 65: „Firmensitz Abgrund“ gehörte einer Firma (Mitglied der Banditen), nicht der Bande — der Angriff
/// war ein Verbrechen, obwohl die Strafexpedition lief. Rein.
/// </summary>
public static class AttackVerdict
{
    public enum Kind { Own, War, Punitive, Crime, Free, Lawless }

    public static Kind Of(Universe u, Station st)
    {
        var owner = st.Owner;
        if (owner == u.PlayerActor) return Kind.Own;
        if (Wars.AtWar(u, u.PlayerActor, owner)) return Kind.War;
        if (BanditPunitive.Allowed(u, owner)) return Kind.Punitive;
        if (Combat.LawfulTarget.Lawless(u, owner)) return Kind.Lawless;
        var auth = Combat.LawfulTarget.Authorities(u, st.Sector, owner);
        return auth.Count > 0 ? Kind.Crime : Wanted.AssaultAuthorities(u, st.Sector, owner).Count > 0 ? Kind.Lawless : Kind.Free;
    }

    public static bool Crime(Universe u, Station st) => Of(u, st) == Kind.Crime;

    /// <summary>„Firma“, „Staat“, „Gilde“, „Banditen“, „Piraten“, „frei“ …</summary>
    public static string OwnerKind(Universe u, ActorId owner)
    {
        if (owner == u.FreeActor || !u.Actors.TryGetValue(owner, out var a)) return "frei";
        if (owner == u.PlayerActor) return "du";
        if (Bandits.IsEstablished(u, owner)) return "Banditen";
        return a.Kind switch
        {
            ActorKind.Independent => "Firma",
            ActorKind.State => "Staat",
            ActorKind.Guild => "Gilde",
            ActorKind.Outlaw => "Piraten",
            _ => "frei",
        };
    }

    /// <summary>„[SMO] Syndikat Morvan (Firma, Mitglied [VIP])“.</summary>
    public static string OwnerLabel(Universe u, ActorId owner)
    {
        string kind = OwnerKind(u, owner);
        string member = "";
        if (kind == "Firma" && u.Actors.TryGetValue(owner, out var a) && a.Membership is { } m && u.Actors.ContainsKey((ActorId)m))
            member = $", Mitglied {(ActorNames.Tag(u, (ActorId)m) is { Length: > 0 } mt ? mt : u.ActorName((ActorId)m))}";
        return $"{ActorNames.Tagged(u, owner)} ({kind}{member})";
    }

    static string VerdictLong(Universe u, Station st, Kind k) => k switch
    {
        Kind.War => "Krieg: straflos",
        Kind.Punitive => "Strafexpedition: straflos",
        Kind.Lawless => "Gesetzlose: straflos",
        Kind.Crime => "Angriff = Verbrechen",
        Kind.Free => "keine Fahndung",
        _ => "eigene Station",
    };

    static string VerdictShort(Kind k) => k switch
    {
        Kind.War or Kind.Punitive or Kind.Free or Kind.Lawless => "straflos",
        Kind.Crime => "Verbrechen",
        _ => "eigen",
    };

    /// <summary>Formen für die Zielkarte, längste zuerst (die Ansicht nimmt die erste, die passt).</summary>
    public static IReadOnlyList<string> Lines(Universe u, Station st)
    {
        var k = Of(u, st);
        string tag = ActorNames.Tag(u, st.Owner), kind = OwnerKind(u, st.Owner), lng = VerdictLong(u, st, k), sh = VerdictShort(k);
        string who = tag.Length > 0 ? $"{tag} {kind}" : kind;
        return new[] { $"{OwnerLabel(u, st.Owner)} · {lng}", $"{who} · {lng}", $"{who} · {sh}", sh };
    }

    /// <summary>Langer Satz für die Meldung beim Scharfschalten.</summary>
    public static string Sentence(Universe u, Station st)
    {
        var k = Of(u, st);
        string owner = $"Besitzer {OwnerLabel(u, st.Owner)}";
        return k switch
        {
            Kind.War => $"{owner} — Kriegsgegner, Angriff straflos.",
            Kind.Punitive => $"{owner} — Strafexpedition gegen Zoll erhebende Banditen, kein Verbrechen.",
            Kind.Crime => $"{owner} — Angriff ist ein Verbrechen (Fahndung bei {string.Join(", ", Wanted.AssaultAuthorities(u, st.Sector, st.Owner).Select(f => u.ActorName((ActorId)f)))}).",
            Kind.Free => $"{owner} — keine Fraktion fahndet hier.",
            Kind.Lawless => $"{owner} — Gesetzlose, Angriff straflos (keine Polizei gegen dich).",
            _ => owner + ".",
        };
    }
}
