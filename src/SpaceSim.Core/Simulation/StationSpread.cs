using SpaceSim.Core.Model;

namespace SpaceSim.Core.Simulation;

/// <summary>
/// Stationsabstand (Regel <see cref="EconomyRules.StationSpread"/>, docs/STATIONEN.md „Stationsabstand“): rückt die Startstationen einer frisch gebauten
/// Welt auseinander und die Piratenverstecke an den Rand. Rein deterministisch (Ringsuche in fester Reihenfolge, kein Zufall), Stationen in Id-Reihenfolge;
/// eine Station bleibt stehen, wenn sie die Platzregel (<see cref="StationPlacement"/>, Lücke zwischen den Rümpfen = Faktor × 20) gegenüber Toren, Feldern,
/// Felsen, Sonne und den Stationen mit kleinerer Id einhält — sonst wandert sie zum nächsten freien Platz (kleinster Ring um die alte Stelle).
/// </summary>
public static class StationSpread
{
    /// <summary>Mindestabstand eines Verstecks von der Sektormitte (Anteil der halben Platzierungsfläche).</summary>
    public static float OuterRadius(Universe u, Sector s) => u.Rules.HideoutOuterShare * StationPlacement.HalfArea(s);

    /// <summary>Mindestlücke zwischen den Rümpfen der Startstationen (Rand zu Rand): <see cref="EconomyRules.StartStationGap"/>, mindestens die Lücke neuer Stationen.</summary>
    public static float StartGap(Universe u) => MathF.Max(u.Rules.StartStationGap, 20f * u.Rules.EffectiveGapFactor);

    /// <summary>Ist die Station ein Piratenversteck?</summary>
    public static bool IsHideout(Universe u, Station st) => u.StationTypes.TryGetValue(st.TypeKey, out var t) && t.Hideout;

    /// <summary>Weltaufbau: alle Sektoren (Id-Reihenfolge). Schalter aus = nichts.</summary>
    public static void Apply(Universe u)
    {
        if (!u.Rules.StationSpread) return;
        foreach (var sec in u.Sectors.Values.OrderBy(x => x.Id.Value)) Apply(u, sec);
    }

    static void Apply(Universe u, Sector sec)
    {
        var ids = sec.Stations.Where(u.Stations.ContainsKey).OrderBy(id => id.Value).ToList();
        for (int pass = 0; pass < 12; pass++)
        {
            bool moved = false;
            foreach (var id in ids)
            {
                var st = u.Stations[id];
                bool hide = IsHideout(u, st);
                // nur die Stationslücke (zu Stationen mit kleinerer Id) und der Randabstand der Verstecke lösen eine Verschiebung aus
                bool ok = (!hide || st.Position.Length >= OuterRadius(u, sec)) && ids.All(o => o.Value >= id.Value
                          || Vec2.Distance(st.Position, u.Stations[o].Position) > st.Radius + u.Stations[o].Radius + StartGap(u));
                if (ok) continue;
                if (Relocate(u, sec, st, hide) is { } p) { st.Position = p; moved = true; }
            }
            if (!moved) break;
        }
    }

    /// <summary>
    /// Platzregel für eine Station dieser Welt: Verstecke dürfen (wie in der Weltdatei) hinter der Platzierungsfläche liegen, bleiben aber im Sektor
    /// (Extent) und mindestens <see cref="OuterRadius"/> von der Mitte entfernt.
    /// </summary>
    static bool Free(Universe u, Sector sec, Vec2 p, Station st, bool hide, Predicate<StationId> skip, float gap)
    {
        foreach (var o in sec.Stations)   // Startlücke zu allen anderen (die schon gesetzten haben sie bereits, die späteren rücken selbst)
            if (o != st.Id && Vec2.Distance(p, u.Stations[o].Position) <= st.Radius + u.Stations[o].Radius + gap) return false;
        foreach (var fld in sec.Fields)   // Startstationen halten den Gürtelradius ein (Weltdatei-Regel Radius + 86), nicht nur die Feldmitte + 30 der späteren Bauplätze
            if (Vec2.Distance(p, fld.Position) <= st.Radius + Mining.MiningRules.BeltRadius + 6f) return false;
        foreach (var a in sec.Asteroids)   // Felsen: Weltdatei-/Generatorregel Radius + Fels + 20 (spätere Bauplätze nur + 6), hier 45: Andockpunkt und Pfadplaner brauchen Raum
            if (Vec2.Distance(p, a.Position) <= a.Radius + st.Radius + 45f) return false;
        var c = StationPlacement.Check(u, sec, p, st.Radius, skip);
        if (c.Ok) return !hide || p.Length >= OuterRadius(u, sec);
        return hide && c.Block == PlacementBlock.OutsideSector && p.Length >= OuterRadius(u, sec) && p.Length <= MathF.Max(StationPlacement.HalfArea(sec), st.Position.Length + 20f)
               && OutsideClear(u, sec, p, st, skip);
    }

    /// <summary>Hindernisse außerhalb der Platzierungsfläche (Tore, Felder, Sonne, Stationen) für Verstecke dahinter.</summary>
    static bool OutsideClear(Universe u, Sector sec, Vec2 p, Station st, Predicate<StationId> skip)
    {
        foreach (var g in sec.Gates) if (Vec2.Distance(p, u.Gates[g].Position) <= st.Radius + 35f) return false;
        foreach (var o in sec.Stations)
            if (!skip(o) && Vec2.Distance(p, u.Stations[o].Position) <= st.Radius + u.Stations[o].Radius + 20f * u.Rules.EffectiveGapFactor) return false;
        foreach (var f in sec.Fields) if (Vec2.Distance(p, f.Position) <= st.Radius + 30f) return false;
        return !Suns.TooClose(u, sec, p, st.Radius);
    }

    /// <summary>Kleinste Lücke (Rand zu Rand) von <paramref name="p"/> zu den anderen Stationen des Sektors.</summary>
    static float NearestGap(Universe u, Sector sec, Station st, Vec2 p)
    {
        float min = float.MaxValue;
        foreach (var o in sec.Stations) if (o != st.Id) min = MathF.Min(min, Vec2.Distance(p, u.Stations[o].Position) - st.Radius - u.Stations[o].Radius);
        return min;
    }

    /// <summary>Nächster freier Platz um die alte Stelle (Ringsuche in fester Reihenfolge, Verstecke zusätzlich mit Mindestabstand zur Mitte).</summary>
    static Vec2? Relocate(Universe u, Sector sec, Station st, bool hide)
    {
        float half = StationPlacement.HalfArea(sec);
        float a0 = st.Position.Length < 1e-3f ? st.Id.Value * 0.7f : MathF.Atan2(st.Position.Y, st.Position.X);
        Predicate<StationId> self = other => other == st.Id;
        // Ein Durchlauf: der nächste Platz mit voller Startlücke gewinnt; gibt es keinen (Sektor zu voll: Gürtel + Felsen + Tore), die größte erreichbare
        // Lücke — nie unter der Lücke neuer Stationen und nur, wenn sie besser ist als die jetzige. Grobe Ringe (8 Einheiten, 16 Richtungen): Rechenzeit.
        float now = NearestGap(u, sec, st, st.Position);
        float floor = 20f * u.Rules.EffectiveGapFactor, want = StartGap(u);
        Vec2? best = null; float bestGap = MathF.Max(floor - 0.001f, now + 1f);
        for (float d = 8f; d <= 1.2f * half; d += 8f)
            for (int i = 0; i < 16; i++)
            {
                var p = st.Position + Vec2.FromAngle(a0 + i * MathF.PI / 8f) * d;
                if (!hide && (MathF.Abs(p.X) > half || MathF.Abs(p.Y) > half)) continue;   // billige Vorprüfung
                float g = NearestGap(u, sec, st, p);
                if (g <= bestGap) continue;
                if (!Free(u, sec, p, st, hide, self, MathF.Min(g, want))) continue;
                if (g >= want) return p;
                best = p; bestGap = g;
            }
        return best;
    }

    /// <summary>
    /// Ankerpunkt für neue Verstecke/Banditensitze ohne Sitz im Sektor: am Rand (Hälfte zwischen <see cref="OuterRadius"/> und Fläche), Richtung nach
    /// Sektor-Id gestreut. Schalter aus = Sektormitte (bisher).
    /// </summary>
    public static Vec2 OuterAnchor(Universe u, Sector sec)
    {
        if (!u.Rules.StationSpread) return new Vec2(0f, 0f);
        float half = StationPlacement.HalfArea(sec);
        return Vec2.FromAngle(sec.Id.Value * 2.399963f) * ((OuterRadius(u, sec) + half) * 0.5f);
    }
}
