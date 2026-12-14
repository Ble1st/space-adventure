using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Core.Flight;

/// <summary>Ausgang des Kräftemessens am Seil (<see cref="Towing.Strain"/>).</summary>
public enum TowOutcome
{
    /// <summary>Das gezogene Schiff hat keinen aktiven Antrieb: das ziehende fährt mit Last (langsamer nach Masse).</summary>
    Passive,
    /// <summary>Beide haben aktiven Antrieb, das ziehende ist stärker: es fährt mit dem Schubüberschuss.</summary>
    TowerWins,
    /// <summary>Beide gleich stark: nichts bewegt sich, das Seil hält, bis es von Hand gelöst wird.</summary>
    Stalemate,
    /// <summary>Das gezogene Schiff ist stärker und schleppt das ziehende hinter sich her.</summary>
    TowedWins,
}

/// <summary>Kräftemessen: Ausgang, Tempoanteil des ziehenden Schiffs (0..1 des Tempos ohne Last) und Schleppanteil des unterlegenen ziehenden (0..1 des Höchsttempos).</summary>
public readonly record struct TowStrain(TowOutcome Outcome, float TowerSpeedFactor, float DragShare);

/// <summary>Ein Schlepp: <see cref="Tower"/> (aktives Spielerschiff) hält <see cref="Towed"/> am Strahl. Gespeichert (Tower, Towed, Since) und gehasht; <see cref="Dir"/> nur Anzeige.</summary>
public sealed class Tow
{
    public ShipId Tower, Towed;
    public long Since;
    /// <summary>Flottenbefehl „Abschleppen“ (<see cref="Simulation.TowExecutor"/>): der Schlepper ist ein Flottenschiff, das Schleppgut fährt per gespiegelter Reise mit (Tore inklusive). Gespeichert (vierter Wert), gehasht nur wenn gesetzt.</summary>
    public bool Fleet;
    /// <summary>Blickrichtung des gezogenen Schiffs (nur Darstellung, nicht gespeichert).</summary>
    public Vec2 Dir = new(0, -1);
    /// <summary>Zuletzt gemessene Seillänge und Ausgang (nur Anzeige, nicht gespeichert).</summary>
    public float Length;
    public TowOutcome Outcome;
}

/// <summary>Ergebnis eines Schleppschritts: Seil gerissen? (dann ist der Schlepp schon gelöst), Verschiebung des ziehenden Schiffs (unterlegener Schlepper), Ausgang, Seillänge.</summary>
public readonly record struct TowStep(bool Released, Vec2 TowerShift, TowOutcome Outcome, float Length, string Message);

/// <summary>Ein Schiff hängt am Traktorstrahl des Spielers (<c>Theft</c>: fremdes, nicht herrenloses Schiff — Verbrechen „theft“).</summary>
public sealed record TowStarted(ShipId Tower, ShipId Towed, bool Theft, string Message) : SimEvent;

/// <summary>
/// Schleppgut abgeliefert (Ausbau 15b). <c>Kind</c>: „parked“ (eigenes Schiff liegt im Hangar der Station), „sold“ (Werft hat das herrenlose Schiff abgekauft, <c>Payout</c> Cr),
/// „mission“ (herrenloses Auftragsschiff liegt an der Auftragsstation — der Auftrag prüft es), „refused“ (die Station nimmt es nicht: der Schlepp ist nur gelöst).
/// </summary>
public sealed record TowDelivered(ShipId Tower, ShipId Towed, StationId Station, string Kind, float Payout, string Message) : SimEvent;

/// <summary>Der Schlepp ist gelöst. <c>Reason</c>: manual, snapped (gerissen), docked, jumped, fight, ship_changed, gone, resisted, off.</summary>
public sealed record TowReleased(ShipId Tower, ShipId Towed, string Reason, string Message) : SimEvent;

/// <summary>
/// Abschleppen per Traktorstrahl (docs/SCHIFFSSLOTS.md Abschnitt 15). Reine Regeln über <see cref="Universe.Tows"/>; die Ansicht liefert nur Lage und Zeit des
/// ziehenden Spielerschiffs und wendet <see cref="TowStep.TowerShift"/> sowie <see cref="TowStrain.TowerSpeedFactor"/> auf sein Flugmodell an. Kein Zufall.
/// <list type="bullet">
/// <item><b>Wer schleppt:</b> das aktive Spielerschiff mit einem Traktorstrahl-Modul (<see cref="ShipStats.TractorRange"/> &gt; 0). Wer ein Fremdschiff in den Schlepp nimmt, das
/// weder herrenlos noch eigen ist, begeht „theft“ (<see cref="Wanted"/>, Ansehensverlust, Strafe <see cref="EconomyRules.TowTheftFine"/>).</item>
/// <item><b>Aktiver Antrieb</b> (<see cref="DriveActive"/>): Antrieb betriebsbereit (Schub, Reaktorleistung, Treibstoff, nicht überhitzt) <b>und</b> das Schiff will fahren: KI-Schiffe
/// immer; herrenlose und geparkte eigene Schiffe nie.</item>
/// <item><b>Tempo (<see cref="Strain"/>):</b> ohne aktiven Antrieb am gezogenen Schiff v = Schub ÷ (m<sub>zieh</sub> + m<sub>gezogen</sub>), relativ zu Schub ÷ m<sub>zieh</sub>; mit beiden aktiv
/// zählt die Differenz der Schübe, bei Gleichstand (±<see cref="EconomyRules.TowTie"/>) die Masse, sonst Patt.</item>
/// </list>
/// </summary>
public static partial class Towing
{
    /// <summary>Hängt dieses Schiff als ziehendes am Strahl?</summary>
    public static Tow? OfTower(Universe u, ShipId tower)
    {
        foreach (var t in u.Tows) if (t.Tower == tower) return t;
        return null;
    }

    /// <summary>Wird dieses Schiff gerade gezogen?</summary>
    public static Tow? OfTowed(Universe u, ShipId towed)
    {
        foreach (var t in u.Tows) if (t.Towed == towed) return t;
        return null;
    }

    /// <summary>Masse eines Schiffs fürs Schleppen (Modellmasse; ohne Modell eine kleine Pauschale).</summary>
    public static float MassOf(Ship s) => s.Stats.Mass > 0f ? s.Stats.Mass : 10f;

    /// <summary>Masse fürs Schleppen samt Fracht: Modellmasse + Frachteinheiten × <see cref="EconomyRules.TowCargoMass"/> (Schalter 0 = nur Modellmasse).</summary>
    public static float LoadedMass(Universe u, Ship s)
    {
        float m = MassOf(s);
        float per = u.Rules.TowCargoMass;
        if (per <= 0f || s.Cargo.Count == 0) return m;
        float units = 0f;
        foreach (var kv in s.Cargo) units += kv.Value;
        return m + units * per;
    }

    /// <summary>Ist der Antrieb betriebsbereit? Schub &gt; 0 (ein ausgefallener Antrieb liefert den halben), Reaktorleistung &gt; 0, Treibstoff an Bord (wo er verbraucht wird), nicht überhitzt.</summary>
    public static bool DriveCapable(Universe u, Ship s) =>
        s.Stats.Thrust > 0f && s.Stats.PowerOutput > 0f && !Combat.Heat.Locked(u, s) && (s.Stats.FuelUsePerUnit <= 0f || s.TotalFuel > 0.001f);

    /// <summary>
    /// Aktiver Antrieb eines <b>gezogenen</b> Schiffs: betriebsbereit und das Schiff will fahren — nicht herrenlos, von der KI gesteuert (die KI stemmt sich immer gegen den Strahl).
    /// Geparkte eigene Schiffe (Halt/ohne Befehl) und herrenlose Schiffe haben nie einen aktiven Antrieb; auch ein ausgefallener, leerer oder stromloser Antrieb zählt nicht.
    /// Der Antrieb des <b>ziehenden</b> Schiffs gilt als aktiv, sobald er betriebsbereit ist (Flugassistent hält die Stellung).
    /// </summary>
    public static bool DriveActive(Universe u, Ship s) => !s.IsDerelict && s.Controller == Controller.Ai && s.Owner != u.PlayerActor && DriveCapable(u, s);

    /// <summary>
    /// Kräftemessen. Rein. Ohne aktiven Antrieb am gezogenen Schiff: Faktor = min(<see cref="ShipStats.MaxSpeed"/>, Schub/(m+M)) ÷ min(MaxSpeed, Schub/m) (mindestens
    /// <see cref="EconomyRules.TowMinSpeedShare"/>). Beide aktiv: Schub gegen Schub, Differenz ÷ (m+M) ergibt das Tempo des Siegers; innerhalb des Gleichstandsbands zählt die Masse
    /// (der Größere gewinnt knapp), sonst Patt (Faktor 0).
    /// </summary>
    public static TowStrain Strain(Universe u, Ship tower, Ship towed)
    {
        var r = u.Rules;
        float mt0 = MassOf(tower);   // Leermasse des Schleppers: sein Tempo ohne Last (der Maßstab des Faktors)
        float mt = LoadedMass(u, tower), mw = LoadedMass(u, towed);   // Ausbau 15b: Fracht zählt zur Masse (Schalter towCargoMass; aus = Modellmassen wie vorher)
        float tt = tower.Stats.Thrust, tw = towed.Stats.Thrust;
        float v0 = MathF.Min(ShipStats.MaxSpeed, tt / mt0);
        float min = r.TowMinSpeedShare;
        float Factor(float thrust) => v0 <= 1e-4f ? min : Math.Clamp(MathF.Min(ShipStats.MaxSpeed, thrust / (mt + mw)) / v0, min, 1f);
        if (!DriveActive(u, towed)) return new TowStrain(TowOutcome.Passive, Factor(tt), 0f);
        float tie = r.TowTie;
        if (tt >= tw * (1f + tie)) return new TowStrain(TowOutcome.TowerWins, Factor(tt - tw), 0f);
        if (tw >= tt * (1f + tie)) return new TowStrain(TowOutcome.TowedWins, 0f, Math.Clamp(MathF.Min(ShipStats.MaxSpeed, (tw - tt) / (mt + mw)) / ShipStats.MaxSpeed, min, 1f));
        // gleicher Schub: der Größere gewinnt knapp, sonst Patt
        if (mt >= mw * (1f + tie)) return new TowStrain(TowOutcome.TowerWins, min, 0f);
        if (mw >= mt * (1f + tie)) return new TowStrain(TowOutcome.TowedWins, 0f, min);
        return new TowStrain(TowOutcome.Stalemate, 0f, 0f);
    }

    /// <summary>Reißlänge des Seils dieses Schleppers.</summary>
    public static float MaxLength(Universe u, Ship tower) => tower.Stats.TractorRange * u.Rules.TowBreakFactor;

    /// <summary>Sperrgrund für „Strahl auf <paramref name="towed"/>“ (null = möglich). Rein. <paramref name="towerPos"/> = Lage des Spielerschiffs (die Ansicht kennt sie genauer als <see cref="Ship.Position"/>).</summary>
    public static string? ConnectIssue(Universe u, Ship tower, Ship towed, Vec2 towerPos)
    {
        if (!u.Rules.Towing) return "Abschleppen ist ausgeschaltet.";
        if (!tower.IsPlayer || tower.Id != u.PlayerShip) return "Nur das aktive Schiff kann schleppen.";
        if (tower.Stats.TractorRange <= 0f) return "Kein Traktorstrahl-Modul eingebaut (Traktorstrahl S im Ausrüster).";
        if (tower.Id == towed.Id) return "Das eigene Schiff lässt sich nicht schleppen.";
        if (OfTower(u, tower.Id) is not null) return "Der Strahl hält schon ein Schiff — erst lösen.";
        if (OfTowed(u, towed.Id) is not null) return "Das Schiff hängt schon am Strahl.";
        if (tower.Transit is not null || tower.DockedAt.Value != 0 || u.PlayerOnFoot) return "Erst im Raum anhalten.";
        if (towed.Sector != tower.Sector || towed.Sector != u.PlayerSector) return "Nicht im selben Sektor.";
        if (towed.Transit is not null || towed.DockedAt.Value != 0) return "Das Schiff fliegt oder liegt angedockt — der Strahl findet keinen Halt.";
        if (u.Fights.IsEngaged(tower.Id) || u.Fights.IsEngaged(towed.Id)) return "Nicht im Gefecht.";
        float dist = Vec2.Distance(towerPos, towed.Position), range = tower.Stats.TractorRange;
        if (dist > range) return $"Zu weit weg ({dist:0} m, Strahl reicht {range:0} m).";
        if (towed.IsDerelict) return null;
        if (towed.Owner == u.PlayerActor)
            return towed.Command is null or HoldCommand ? null : "Hat einen Befehl — erst „Halt“ befehlen.";
        // fremdes Schiff: eines mit aktivem Antrieb nur, wenn es nur von den Rollensystemen gelenkt wird (die ruhen während des Schlepps); Kommandos (Polizei, Piraten, Flotte) nicht
        if (DriveActive(u, towed) && (towed.Command is not null || towed.Role is not (ShipRole.Trader or ShipRole.Miner))) return "Das Schiff steht unter Kommando — der Strahl findet keinen Halt.";
        return null;
    }

    /// <summary>
    /// Strahl auf ein Schiff: legt den Schlepp an. Ein fremdes, nicht herrenloses Schiff ist ein Diebstahlversuch (Verbrechen „theft“ bei den zuständigen Fraktionen, einmalig); eine KI
    /// verliert Auftrag und Denkpause, solange sie hängt. null mit Grund = nichts geändert.
    /// </summary>
    public static Tow? Connect(Universe u, Ship tower, Ship towed, Vec2 towerPos, out string message)
    {
        if (ConnectIssue(u, tower, towed, towerPos) is { } issue) { message = issue; return null; }
        var tow = new Tow { Tower = tower.Id, Towed = towed.Id, Since = u.Tick, Dir = (towed.Position - towerPos).Normalized() };
        u.Tows.Add(tow);
        bool theft = !towed.IsDerelict && towed.Owner != u.PlayerActor;
        if (DriveActive(u, towed)) HoldAi(u, towed);
        if (theft)
        {
            foreach (var f in Wanted.AssaultAuthorities(u, towed.Sector, towed.Owner))
                Wanted.Report(u, u.PlayerActor, f, "theft", u.Rules.TowTheftFine);
        }
        message = theft ? "Traktorstrahl hängt am fremden Schiff — Diebstahl! Die Behörden sehen es." : "Traktorstrahl hängt.";
        u.Events.Publish(new TowStarted(tower.Id, towed.Id, theft, message));
        return tow;
    }

    /// <summary>Eine KI-Schiff, das am Strahl hängt, plant nichts (Auftrag weg, Denkpause) — sonst finge es nebenher eine Reise an.</summary>
    internal static void HoldAi(Universe u, Ship towed)
    {
        towed.Order = null; towed.Phase = TradePhase.Idle; towed.MinePhase = MinePhase.Idle;
        if (towed.NextThinkTick < u.Tick + 10) towed.NextThinkTick = u.Tick + 10;
    }

    /// <summary>Löst den Schlepp (von Hand, gerissen, Andocken, Sprung, Gefecht …) und meldet es.</summary>
    public static void Release(Universe u, Tow tow, string reason, string message)
    {
        if (!u.Tows.Remove(tow)) return;
        if (u.Ships.TryGetValue(tow.Towed, out var towed) && towed.NextThinkTick > u.Tick) towed.NextThinkTick = u.Tick;   // die KI plant wieder
        u.Events.Publish(new TowReleased(tow.Tower, tow.Towed, reason, message));
    }

    /// <summary>Löst den Schlepp des Schleppers, falls einer besteht. true = es gab einen.</summary>
    public static bool ReleaseOf(Universe u, ShipId tower, string reason, string message)
    {
        var t = OfTower(u, tower);
        if (t is null) return false;
        Release(u, t, reason, message);
        return true;
    }

    /// <summary>
    /// Ein Schiff wurde aus der Welt genommen: der Schlepp endet. Verschwindet der Schlepper eines Flottenschlepps, hält das Schleppgut an Ort und Stelle an
    /// (<see cref="ReleaseFleet"/>) — vorher behielt es die gespiegelte Reise, die niemand mehr beendete (Geisterreise: nie angekommen, keine Befehle möglich).
    /// </summary>
    public static void OnShipRemoved(Universe u, ShipId id)
    {
        foreach (var t in u.Tows.ToList())
        {
            if (t.Tower == id) ReleaseFleet(u, t, "gone", "Der Schlepper ist weg — das Schleppgut treibt, wo es ist.");
            else if (t.Towed == id) Release(u, t, "gone", "Das Schiff ist weg — der Strahl hängt im Leeren.");
        }
    }

    /// <summary>
    /// Ein Schleppschritt von <paramref name="dt"/> Sekunden (Echtzeit der Ansicht): das gezogene Schiff folgt dem Seil (Einholtempo), weicht Hindernissen aus (weich, nie Schaden), das
    /// Seil reißt über der Reißlänge. Ist das gezogene Schiff stärker, entfernt es sich mit seinem Überschusstempo und zieht das ziehende (<see cref="TowStep.TowerShift"/>).
    /// <paramref name="towerSpeed"/> = Tempo des Spielerschiffs (Einheiten/s), <paramref name="towerHeading"/> = seine Blickrichtung.
    /// </summary>
    public static TowStep Step(Universe u, Tow tow, Vec2 towerPos, Vec2 towerHeading, float towerSpeed, float dt, IReadOnlyList<Obstacle>? obstacles)
    {
        if (!u.Ships.TryGetValue(tow.Tower, out var tower) || !u.Ships.TryGetValue(tow.Towed, out var towed))
        {
            Release(u, tow, "gone", "Das Schiff ist weg — der Strahl hängt im Leeren.");
            return new TowStep(true, default, tow.Outcome, 0f, "Das Schiff ist weg.");
        }
        var strain = Strain(u, tower, towed);
        tow.Outcome = strain.Outcome;
        float rest = u.Rules.TowRopeRest;
        var pos = towed.Position;
        var d = towerPos - pos;
        float dist = d.Length;
        var shift = default(Vec2);
        switch (strain.Outcome)
        {
            case TowOutcome.Passive:
            case TowOutcome.TowerWins:
                if (dist > rest)
                {
                    float follow = MathF.Max(u.Rules.TowReelSpeed, 1.5f * towerSpeed);
                    float move = MathF.Min(dist - rest, follow * dt);
                    pos += d.Normalized() * move;
                }
                tow.Dir = towerHeading;
                break;
            case TowOutcome.TowedWins:
            {
                var away = (pos - towerPos).Normalized();
                float v = strain.DragShare * Collision.PlayerMaxSpeed * dt;
                pos += away * v;
                float newDist = Vec2.Distance(towerPos, pos);
                if (newDist > rest) shift = away * (newDist - rest);   // das Seil ist gespannt: der unterlegene Schlepper wird mitgerissen
                tow.Dir = away;
                break;
            }
            default:   // Patt: nichts bewegt sich, das Seil hält
                break;
        }
        if (obstacles is not null && obstacles.Count > 0 && Collision.Resolve(ref pos, 3f, obstacles, out _)) { /* weich geschoben, nie Schaden */ }
        towed.Position = pos;
        float len = Vec2.Distance(towerPos + shift, pos);
        tow.Length = len;
        float max = MaxLength(u, tower);
        if (len > max)
        {
            const string text = "Das Seil ist gerissen — zu lang.";
            Release(u, tow, "snapped", text);
            return new TowStep(true, shift, strain.Outcome, len, text);
        }
        return new TowStep(false, shift, strain.Outcome, len, "");
    }

    /// <summary>Kurztext für die Schachttaste „Traktor“ (passt in die 176-px-Taste).</summary>
    public static string StatusText(Universe u, Tow tow)
    {
        float len = tow.Length;
        float max = u.Ships.TryGetValue(tow.Tower, out var t) ? MaxLength(u, t) : 0f;
        return tow.Outcome switch
        {
            TowOutcome.Stalemate => "Patt – lösen",
            TowOutcome.TowedWins => "unterlegen – lösen",
            _ => max > 0f && len > 0.8f * max ? $"gespannt · {len:0} m" : $"zieht · {len:0} m",
        };
    }

    /// <summary>Ausführlicher Hinweis zum Zustand (Zielkarte/Toast).</summary>
    public static string DescribeOutcome(TowOutcome o, TowStrain s) => o switch
    {
        TowOutcome.Passive => $"Im Schlepp ohne Antrieb — Tempo {s.TowerSpeedFactor * 100f:0} % (Masse bremst).",
        TowOutcome.TowerWins => $"Tauziehen gewonnen — Tempo {s.TowerSpeedFactor * 100f:0} %.",
        TowOutcome.Stalemate => "Patt: gleich stark — Strahl von Hand lösen.",
        _ => "Tauziehen verloren: das andere Schiff zieht dich mit — Strahl lösen.",
    };
}

/// <summary>
/// Prüft jeden Tick, ob die Schlepps noch gelten: Schiffe da, derselbe Sektor, Spielerschiff aktiv und frei, nichts im Gefecht; ein gezogenes KI-Schiff bleibt in Denkpause. Läuft ohne Schlepp
/// nicht (sofortige Rückkehr).
/// </summary>
public sealed class TowSystem : ISimSystem
{
    public void Step(Universe u, int dt)
    {
        if (u.Tows.Count == 0) return;
        foreach (var t in u.Tows.ToList())
        {
            if (!u.Rules.Towing) { Towing.ReleaseFleet(u, t, "off", "Abschleppen ist ausgeschaltet."); continue; }
            if (!u.Ships.TryGetValue(t.Tower, out var tower) || !u.Ships.TryGetValue(t.Towed, out var towed)) { Towing.ReleaseFleet(u, t, "gone", "Das Schiff ist weg."); continue; }
            if (t.Fleet) { StepFleet(u, t, tower, towed); continue; }
            if (t.Tower != u.PlayerShip || u.PlayerOnFoot) { Towing.Release(u, t, "ship_changed", "Schiffswechsel — der Strahl löst sich."); continue; }
            if (tower.Sector != towed.Sector) { Towing.Release(u, t, "jumped", "Sektorwechsel — der Strahl löst sich."); continue; }
            if (tower.Transit is not null || tower.DockedAt.Value != 0) { Towing.Release(u, t, "docked", "Angedockt — der Strahl löst sich."); continue; }
            if (towed.Transit is not null) { Towing.Release(u, t, "resisted", "Das Schiff hat sich losgerissen."); continue; }
            if (u.Fights.IsEngaged(tower.Id) || u.Fights.IsEngaged(towed.Id)) { Towing.Release(u, t, "fight", "Gefecht — der Strahl löst sich."); continue; }
            if (Towing.DriveActive(u, towed)) Towing.HoldAi(u, towed);
        }
    }

    /// <summary>
    /// Flottenschlepp (Ausbau 15b): gilt nur, solange der Schlepper den passenden Befehl „Abschleppen“ hat, nicht kämpft und nicht vom Spieler gesteuert wird, und das
    /// Schleppgut nichts anderes tut; sonst wird er gelöst. Danach wird das Schleppgut an den Schlepper angeglichen (<see cref="Towing.SyncFleet"/>).
    /// </summary>
    static void StepFleet(Universe u, Tow t, Ship tower, Ship towed)
    {
        if (!u.Rules.TowFleet) { Towing.ReleaseFleet(u, t, "off", "Abschleppen als Befehl ist ausgeschaltet."); return; }
        if (tower.Command is not TowCommand tc || tc.Target != t.Towed) { Towing.ReleaseFleet(u, t, "ended", "Der Schleppbefehl ist beendet — der Strahl löst sich."); return; }
        if (tower.Id == u.PlayerShip && !u.PlayerOnFoot && !u.PlayerSpectates) { Towing.ReleaseFleet(u, t, "ship_changed", "Du steuerst den Schlepper selbst — der Strahl löst sich."); return; }
        if (towed.Id == u.PlayerShip && !u.PlayerOnFoot) { Towing.ReleaseFleet(u, t, "ship_changed", "Du steuerst das Schleppgut selbst — der Strahl löst sich."); return; }   // Fehlerrunde 2 (4)
        if (u.Fights.IsEngaged(tower.Id) || u.Fights.IsEngaged(towed.Id)) { Towing.ReleaseFleet(u, t, "fight", "Gefecht — der Strahl löst sich."); return; }
        if (towed.Command is not null and not HoldCommand) { Towing.ReleaseFleet(u, t, "resisted", "Das Schiff hat einen eigenen Befehl — der Strahl löst sich."); return; }
        Towing.SyncFleet(u, t, tower, towed);
    }
}
