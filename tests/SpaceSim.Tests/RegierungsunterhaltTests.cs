using SpaceSim.Core.Comms;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Events;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Welle S (Regierungsunterhalt des Spielers): Instandhaltung mit dem Unterhaltsanteil, Sektorsteuern zahlen zuerst die Behörden des Sektors (+ Netto-Zeile),
/// Mengenrabatt und halber Unterhalt der Polizeiwache neben eigener Behörde, Sparbetrieb, Ausbaulinie „Effizienz“. Dazu die Messtabelle vorher/nachher.
/// </summary>
public class RegierungsunterhaltTests
{
    readonly Xunit.Abstractions.ITestOutputHelper _out;
    public RegierungsunterhaltTests(Xunit.Abstractions.ITestOutputHelper o) => _out = o;

    /// <summary>Referenzhash-Tests: alle Schalter der Welle S aus (alte Regeln); erste Zeile in <see cref="SchutzKonvoiTests.RevertSchutz"/>.</summary>
    internal static void RevertWelleS(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.GovernmentMaintenanceLinked = false;
        r.SectorTaxPaysAuthorities = false;
        r.GovernmentDiscountPerExtra = 0f;
        r.PolicePairedFactor = 1f;
        r.PlayerHqUpkeepFactor = 1f;
        r.GovernmentSaving = false;
        r.EfficiencyCosts = new List<float>();
    }

    static Universe World(bool on = true, Action<EconomyRules>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        if (!on) RevertWelleS(def);
        tweak?.Invoke(def.Rules!);
        var u = WorldBuilder.Build(def);
        new SimulationRunner().Run(u, 1);
        u.PlayerWallet.Credits = 2_000_000f;
        return u;
    }

    static Sector Sec(Universe u, string name) => u.Sectors.Values.First(s => s.Name.Contains(name));

    static Station Place(Universe u, Sector sec, string type)
    {
        var t = u.StationTypes[type];
        var id = u.NewStationId();
        var st = StationFactory.Create(u, id, t, $"Test {id.Value}", sec.Id, new Vec2(4000f + id.Value * 60f, 4000f), u.PlayerActor);
        st.Credits = 0f;
        u.AddStation(st);
        SectorControl.Update(u, sec);
        return st;
    }

    /// <summary>Gut geführtes Reich: Hauptquartier und drei Behörden in Nebelmark, Sektorbehörde, Polizeiwache und Büro in Leere; freie Schiffe zahlen Steuern.</summary>
    static (List<Station> Gov, List<Sector> Secs) Realm(Universe u, float shipCredits = 120_000f, int ships = 6)
    {
        var a = Sec(u, "Nebelmark"); var b = Sec(u, "Leere");
        var gov = new List<Station>
        {
            Place(u, a, "headquarters"), Place(u, a, "sector_hq"), Place(u, a, "police_station"),
            Place(u, b, "sector_hq"), Place(u, b, "police_station"), Place(u, b, "office"),
        };
        new SimulationRunner().Run(u, 300);
        var free = u.ShipsById().Where(s => s.IsEconomyAi && u.FactionOf(s) is null && s.Transit is null).Take(ships).ToList();
        for (int i = 0; i < free.Count; i++) { u.MoveShip(free[i], (i % 2 == 0 ? a : b).Id); free[i].Credits = shipCredits; }
        return (gov, new List<Sector> { a, b });
    }

    static (float Tax, float Gov, float Maint, float Locks) Sum(Universe u)
    {
        var bs = EmpireBalance.All(u);
        return (bs.Sum(x => x.Tax), bs.Sum(x => x.Government), bs.Sum(x => x.Maintenance), bs.Sum(x => x.Locks));
    }

    static void Table(Xunit.Abstractions.ITestOutputHelper o, string title, Universe u)
    {
        o.WriteLine($"--- {title} (Cr je Spielstunde) ---");
        foreach (var b in EmpireBalance.All(u))
            o.WriteLine($"{b.Name,-18} Steuer {b.Tax,8:0}  Behörden {b.Government,8:0}  Instandh. {b.Maintenance,8:0}  Sperren {b.Locks,6:0}  Behörden-Netto {b.AuthorityNet,8:+0;-0}  Netto gesamt {b.Net,8:+0;-0}");
        var s = Sum(u);
        o.WriteLine($"SUMME              Steuer {s.Tax,8:0}  Behörden {s.Gov,8:0}  Instandh. {s.Maint,8:0}  Sperren {s.Locks,6:0}  Netto {s.Tax - s.Gov - s.Maint - s.Locks,8:+0;-0}");
    }

    /// <summary>Echte Simulation über <paramref name="ticks"/> Ticks: Steuern, Unterhalt, Instandhaltung, Sperren aus den Ereignissen; Kassenänderung.</summary>
    static readonly Dictionary<string, float> Purposes = new();
    static string LastPurposes = "";
    static (float Tax, float Gov, float Maint, float Lock, float Delta) Run(Universe u, int ticks)
    {
        float tax = 0, gov = 0, maint = 0, lck = 0;
        u.Events.Raised += e =>
        {
            if (e is StationCashMoved m && u.Stations.TryGetValue(m.Station, out var ms) && ms.Owner == u.PlayerActor) Purposes["Umbuchung_in_Stationen"] = Purposes.GetValueOrDefault("Umbuchung_in_Stationen") + m.Amount;
            else if (e is PlayerSectorTaxCollected t) tax += t.Amount;
            else if (e is TreasuryUpkeep k && k.Actor == u.PlayerActor)
            {
                Purposes[k.Purpose] = Purposes.GetValueOrDefault(k.Purpose) + k.Amount;
                if (k.Purpose == "government") gov += k.Amount;
                else if (k.Purpose == "maintenance") maint += k.Amount;
                else if (k.Purpose == "lock") lck += k.Amount;
            }
        };
        float before = u.PlayerWallet.Credits;
        Purposes.Clear();
        new SimulationRunner().Run(u, ticks);
        LastPurposes = string.Join(", ", Purposes.Select(kv => $"{kv.Key} {kv.Value:0}"));
        float h = 14400f / ticks;   // auf Cr je Spielstunde
        return (tax * h, gov * h, maint * h, lck * h, (u.PlayerWallet.Credits - before) * h);
    }

    /// <summary>Kontrolle: Kassenänderung der Messwelt ohne jedes Reich (Hintergrundabfluss der Testwelt, z. B. Liegegebühr/Schiffsunterhalt des Startschiffs).</summary>
    [Fact]
    public void Messung_Hintergrund_OhneReich()
    {
        var u = World(true);
        var r = Run(u, 14400);
        _out.WriteLine($"Hintergrund ohne Reich: Kasse {r.Delta:+0;-0} Cr/h (Steuern {r.Tax:0}, Unterhalt {r.Gov:0}); Zwecke: {LastPurposes}");
    }

    [Fact]
    public void Messung_VorherNachher_Tabelle()
    {
        const int ticks = 14400;
        var rows = new List<(string, (float Tax, float Gov, float Maint, float Lock, float Delta))>();
        foreach (var (name, on, eff) in new[] { ("vorher", false, 0), ("nachher", true, 0), ("nachher+Eff.2", true, 2), ("nachher+Eff.3", true, 3) })
        {
            var u = World(on);
            var (gov, _) = Realm(u, 4000f);
            if (eff > 0) foreach (var g in gov) WelleSState.Of(u).Efficiency[g.Id.Value] = eff;
            var snap = Sum(u);
            _out.WriteLine($"{name}: Rechnung nach den Regeln (Cr/h) Behörden {snap.Gov:0}, Instandhaltung (Obergrenze) {snap.Maint:0}");
            rows.Add((name, Run(u, ticks)));
            _out.WriteLine($"{name}: Zwecke je {ticks} Ticks: {LastPurposes}");
        }
        _out.WriteLine("Messung über 1 Spielstunde (14400 Ticks), Cr/h, Reich: HQ + Sektorbehörde + Polizei (Nebelmark), Sektorbehörde + Polizei + Büro (Leere)");
        foreach (var (n, r) in rows)
            _out.WriteLine($"{n,-8} Steuern {r.Tax,8:0}  Unterhalt {r.Gov,8:0}  Instandh. {r.Maint,8:0}  Sperren {r.Lock,6:0}  -> Kasse {r.Delta,+9:0;-0}");
        _out.WriteLine("Hinweis: „Kasse“ enthält auch Umbuchungen der Welle D in Versorgungsstationen (Munitions-/Raketenregale der Wachen); sie sind keine Reichskosten.");
        float Net((string, (float Tax, float Gov, float Maint, float Lock, float Delta)) x) => x.Item2.Tax - x.Item2.Gov - x.Item2.Maint - x.Item2.Lock;
        Assert.True(rows[1].Item2.Gov + rows[1].Item2.Maint < 0.85f * (rows[0].Item2.Gov + rows[0].Item2.Maint), "Regeln senken die Reichskosten");
        Assert.True(rows[3].Item2.Gov + rows[3].Item2.Maint < 0.4f * (rows[0].Item2.Gov + rows[0].Item2.Maint), "mit Effizienz 3 unter 40 % der alten Kosten");
        Assert.True(Net(rows[3]) > 0f, "gut geführtes Reich (Effizienz 3) liegt im Plus");
    }

    // ───────── Schalter, Hash ─────────

    [Fact]
    public void Schalter_CodeAus_WeltAn_RevertAus()
    {
        var c = new EconomyRules();
        Assert.False(c.GovernmentMaintenanceLinked || c.SectorTaxPaysAuthorities || c.GovernmentSaving);
        Assert.Equal(0f, c.GovernmentDiscountPerExtra); Assert.Equal(1f, c.PolicePairedFactor); Assert.Empty(c.EfficiencyCosts);
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        var r = def.Rules!;
        Assert.True(r.GovernmentMaintenanceLinked && r.SectorTaxPaysAuthorities && r.GovernmentSaving);
        Assert.Equal(0.25f, r.GovernmentDiscountPerExtra); Assert.Equal(0.5f, r.GovernmentDiscountMax); Assert.Equal(0.5f, r.PolicePairedFactor); Assert.Equal(0.667f, r.PlayerHqUpkeepFactor); Assert.Equal(1f, c.PlayerHqUpkeepFactor);
        Assert.Equal(3, r.EfficiencyCosts.Count);
        RevertWelleS(def);
        Assert.False(r.GovernmentMaintenanceLinked || r.SectorTaxPaysAuthorities || r.GovernmentSaving);
        Assert.Empty(r.EfficiencyCosts);
    }

    /// <summary>Ohne Spielerreich ändert Welle S nichts an der NPC-Welt.</summary>
    [Fact]
    public void SchalterAus_GleicherHash_20000Ticks()
    {
        ulong Run(bool on)
        {
            var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
            if (!on) RevertWelleS(def);
            var u = WorldBuilder.Build(def);
            new SimulationRunner().Run(u, 20000);
            return UniverseHash.Compute(u);
        }
        Assert.Equal(Run(false), Run(true));
    }

    // ───────── S1: Instandhaltung folgt dem Unterhaltsanteil ─────────

    [Theory]
    [InlineData(true, 0.15f)]
    [InlineData(false, 0.25f)]
    public void Instandhaltung_FolgtDemUnterhaltsanteil(bool linked, float expected)
    {
        var u = World(true, r => r.GovernmentMaintenanceLinked = linked);
        var hq = Place(u, Sec(u, "Nebelmark"), "sector_hq");
        var t = u.StationTypes[hq.TypeKey];
        Assert.Equal(expected, Maintenance.StationFactor(u, hq, t), 3);
        var ai = u.StationsById().First(s => s.TypeKey == "sector_hq" && s.Owner != u.PlayerActor);   // KI-Behörden unberührt
        Assert.Equal(1f, Maintenance.StationFactor(u, ai, t), 3);
    }

    // ───────── S3: Mengenrabatt, Polizeiwache neben Behörde ─────────

    static float Rel(Universe u, Station st) { var t = u.StationTypes[st.TypeKey]; return PlayerUpkeep.GovernmentPerTick(u, st, t) / PlayerUpkeep.PlayerPerTick(u, t); }

    [Fact]
    public void Mengenrabatt_JeWeitereBehoerde_BisMinusFuenfzigProzent_HqVoll()
    {
        var u = World();
        var a = Sec(u, "Nebelmark");
        var hq = Place(u, a, "headquarters");
        var seats = Enumerable.Range(0, 4).Select(_ => Place(u, a, "sector_hq")).ToList();
        Assert.Equal(0.667f, Rel(u, hq), 3);   // Hauptquartier: Faktor playerHqUpkeepFactor, kein Mengenrabatt
        Assert.Equal(1f, Rel(u, seats[0]), 4);
        Assert.Equal(0.75f, Rel(u, seats[1]), 4);
        Assert.Equal(0.5f, Rel(u, seats[2]), 4);
        Assert.Equal(0.5f, Rel(u, seats[3]), 4);
        u.Rules.GovernmentDiscountPerExtra = 0f;   // aus: alle Behörden voll (das Hauptquartier behält seinen eigenen Faktor)
        Assert.Equal(1f, Rel(u, seats[3]), 4);
    }

    [Fact]
    public void Polizeiwache_NebenEigenerBehoerde_HalberUnterhalt()
    {
        var u = World();
        var a = Sec(u, "Nebelmark"); var b = Sec(u, "Leere");
        var pa = Place(u, a, "police_station");
        Assert.Equal(1f, Rel(u, pa), 4);   // keine eigene Behörde im Sektor
        Place(u, a, "sector_hq");
        Assert.Equal(0.5f, Rel(u, pa), 4);   // Polizei ist die erste Behörde (kein Mengenrabatt), jetzt neben Sektorbehörde
        var pb = Place(u, b, "police_station");
        Assert.Equal(0.5f, Rel(u, pb), 4);   // dritte Behörde (Mengenrabatt −50 %), aber keine Behörde im Sektor: keine Paarung
        Place(u, b, "headquarters");
        Assert.Equal(0.25f, Rel(u, pb), 4);   // HQ im Sektor: × 0,5 zusätzlich
        u.Rules.PolicePairedFactor = 1f;
        Assert.Equal(0.5f, Rel(u, pb), 4);
    }

    // ───────── S4: Sparbetrieb ─────────

    [Fact]
    public void Sparbetrieb_HalberUnterhalt_WenigerSchutz_ZollRuht()
    {
        var u = World();
        var a = Sec(u, "Nebelmark");
        var hq = Place(u, a, "headquarters");
        var seat = Place(u, a, "sector_hq");
        var t = u.StationTypes[seat.TypeKey];
        var me = u.PlayerFaction!.Value;
        float full = PlayerUpkeep.GovernmentPerTick(u, seat, t);
        float sec0 = ThreatMap.BaseSecurity(u, a, me);
        FactionPolicySystem.SetLevel(u, a, 1);
        Assert.Equal(1, a.Access.EntryLevel);
        var comms = CommsActions.Default();
        Assert.True(comms.Preview(u, $"saving:on:{seat.Id.Value}").Possible);
        Assert.True(comms.Execute(u, $"saving:on:{seat.Id.Value}").Success);
        Assert.Equal(full * 0.5f, PlayerUpkeep.GovernmentPerTick(u, seat, t), 4);
        Assert.Equal(sec0 - u.StationTypes["sector_hq"].Security * 0.5f, ThreatMap.BaseSecurity(u, a, me), 3);
        Assert.False(comms.Execute(u, $"saving:on:{seat.Id.Value}").Success);   // zweimal an geht nicht
        Assert.False(GovernmentSaving.CustomsRest(u, a));   // das HQ läuft normal: Zoll läuft
        Assert.True(comms.Execute(u, $"saving:on:{hq.Id.Value}").Success);
        Assert.True(GovernmentSaving.CustomsRest(u, a));
        Assert.Equal(0, SectorControl.MaxLevel(u, a));
        Assert.Equal(0, a.Access.EntryLevel);   // die Sperre fällt mit dem Deckel
        Assert.True(comms.Execute(u, $"saving:off:{seat.Id.Value}").Success);
        Assert.False(GovernmentSaving.CustomsRest(u, a));
        Assert.Equal(full, PlayerUpkeep.GovernmentPerTick(u, seat, t), 4);
        u.Rules.GovernmentSaving = false;   // Schalter aus: nicht verfügbar
        Assert.False(comms.Execute(u, $"saving:on:{seat.Id.Value}").Success);
    }

    [Fact]
    public void Sparbetrieb_HalbiertEinfluss_NurFuerDieseStation()
    {
        var u = World();
        var a = Sec(u, "Nebelmark");
        var seat = Place(u, a, "sector_hq");
        var other = Place(u, a, "police_station");
        float total0 = SectorControl.Compute(u, a).Total;
        GovernmentSaving.Set(u, seat.Id, true);
        float total1 = SectorControl.Compute(u, a).Total;
        Assert.Equal(total0 - u.StationTypes["sector_hq"].Influence * 0.5f, total1, 3);
        Assert.True(GovernmentCosts.IsSaving(u, seat)); Assert.False(GovernmentCosts.IsSaving(u, other));
    }

    // ───────── S5: Effizienz ─────────

    [Fact]
    public void Effizienz_DreiStufen_MinusZwanzigProzentJeStufe_KostetAusDerKasse()
    {
        var u = World();
        var a = Sec(u, "Nebelmark");
        var seat = Place(u, a, "sector_hq");
        var t = u.StationTypes[seat.TypeKey];
        float full = PlayerUpkeep.GovernmentPerTick(u, seat, t);
        float build = t.BuildCost * u.Rules.StationBuildCostFactor;
        var comms = CommsActions.Default();
        for (int lv = 1; lv <= 3; lv++)
        {
            float cost = GovernmentEfficiency.Cost(u, seat);
            Assert.Equal(build * new[] { 0.5f, 1f, 1.5f }[lv - 1], cost, 1);
            float wallet = u.PlayerWallet.Credits;
            Assert.True(comms.Execute(u, $"efficiency:{seat.Id.Value}").Success);
            Assert.Equal(wallet - cost, u.PlayerWallet.Credits, 1);
            Assert.Equal(full * (1f - 0.2f * lv), PlayerUpkeep.GovernmentPerTick(u, seat, t), 4);
        }
        Assert.False(comms.Execute(u, $"efficiency:{seat.Id.Value}").Success);   // höchste Stufe
        Assert.Contains("Höchste", GovernmentEfficiency.Issue(u, seat.Id));
        var seat2 = Place(u, a, "sector_hq");
        u.PlayerWallet.Credits = 10f;
        Assert.Contains("kostet", GovernmentEfficiency.Issue(u, seat2.Id));
        u.Rules.EfficiencyCosts = new List<float>();   // Schalter aus: kein Effekt
        Assert.Equal(1f, GovernmentCosts.EfficiencyFactor(u, seat), 4);
    }

    // ───────── S2: Steuertopf, Netto-Zeile ─────────

    [Fact]
    public void Steuertopf_FuelltSichAusSektorsteuern_ZahltBehoerdenZuerst()
    {
        var u = World();
        var (gov, secs) = Realm(u, 4000f, 8);
        var ev = new List<SimEvent>(); u.Events.Raised += ev.Add;
        new SimulationRunner().Run(u, 600);
        Assert.True(ev.OfType<PlayerSectorTaxCollected>().Sum(x => x.Amount) > 0f);
        Assert.True(secs.Sum(s => SectorTaxPool.Of(u, s.Id)) > 0f, "Topf gefüllt");
        var seat = gov[1];
        var owner = u.Actors[u.PlayerActor];
        WelleSState.Of(u).Pool[seat.Sector.Value] = 1000f;
        seat.Unpaid = false;
        owner.Treasury.Credits = 600f;
        Assert.True(PlayerUpkeep.Charge(u, seat, owner, 100f, reserve: 5000f), "Topf deckt, trotz Vorrat");
        Assert.True(owner.Treasury.Credits >= 0f);
        Assert.True(SectorTaxPool.Of(u, seat.Sector) < 1000f);
        u.Rules.SectorTaxPaysAuthorities = false;   // ohne Topf scheitert dieselbe Buchung
        owner.Treasury.Credits = 600f; seat.Unpaid = false;
        Assert.False(PlayerUpkeep.Charge(u, seat, owner, 100f, reserve: 5000f));
    }

    [Fact]
    public void NettoZeile_SteuernMinusBehoerden_JeSektor()
    {
        var u = World();
        Realm(u, 4000f, 8);
        foreach (var b in EmpireBalance.All(u))
        {
            Assert.Equal(b.Tax - b.Government, b.AuthorityNet, 1);
            Assert.Contains("Steuern − Behörden", EmpireBalance.Line(b));
        }
    }

    // ───────── Speichern ─────────

    [Fact]
    public void SparbetriebEffizienzTopf_SpeichernLaden_HashGleich()
    {
        var u = World();
        var (gov, _) = Realm(u, 4000f, 6);
        GovernmentSaving.Set(u, gov[1].Id, true);
        WelleSState.Of(u).Efficiency[gov[0].Id.Value] = 2;
        new SimulationRunner().Run(u, 400);
        ulong h = UniverseHash.Compute(u);
        var u2 = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch)).Universe;
        Assert.Equal(h, UniverseHash.Compute(u2));
        Assert.True(GovernmentCosts.IsSaving(u2, u2.Stations[gov[1].Id]));
        Assert.Equal(2, GovernmentCosts.EfficiencyLevel(u2, gov[0].Id));
        Assert.Equal(SectorTaxPool.Of(u, gov[0].Sector), SectorTaxPool.Of(u2, gov[0].Sector), 3);
    }
}
