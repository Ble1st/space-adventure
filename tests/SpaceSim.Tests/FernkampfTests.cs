using SpaceSim.Core.Combat;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;

namespace SpaceSim.Tests;

/// <summary>
/// Fernkampf-Ansicht (AP 2, docs/UI.md): reine Anzeigerechnungen — Kameragrenzen, Stationszoom-Gewicht, Taktikzoom, Modell-LOD, Marker, Strahl/Leuchtspur, und die
/// Trefferchance-Vorschau, die genau <see cref="Hit.Chance"/> aufruft (ändert Paket 1 die Kurve, stimmen die Zahlen ohne Änderung).
/// </summary>
public class FernkampfTests
{
    static readonly SectorId Alpha = new(1);

    static (Universe u, Ship me, Ship foe) Duel(float distance)
    {
        var u = TestWorlds.Default(null, fuel: false, research: false);
        u.Rules.PlayerRaids = false;
        Ship Make(string model, ShipRole role, ActorId owner, Controller c)
        {
            var m = u.ShipModels[model]; var cls = u.ShipClasses[m.ClassKey];
            var yard = u.StationsById().First(s => !s.IsBuildSite);
            var ship = ShipPurchase.Create(u, u.NewShipId(), model, cls.Slots, m.Fit, role, c, owner, yard, 0f);
            u.AddShip(ship);
            return ship;
        }
        var me = Make("falcon", ShipRole.Player, u.PlayerActor, Controller.Player);
        var foe = u.ShipsById().First(ThreatMap.IsRaider);
        foreach (var (s, p) in new[] { (me, new Vec2(0f, 0f)), (foe, new Vec2(0f, -distance)) })
        {
            if (s.Transit is not null) u.FinishTransit(s);
            s.Order = null; s.Phase = TradePhase.Idle; s.MinePhase = MinePhase.Idle;
            if (s.Sector != Alpha) u.MoveShip(s, Alpha);
            s.Position = p; s.DockedAt = default;
        }
        PlayerFleet.Activate(u, me, default);
        return (u, me, foe);
    }

    [Fact]
    public void Kamera_MaxDistance_450_Chase_Grenzen_Angehoben()
    {
        Assert.Equal(450f, OrbitCamera.MaxDistance);
        var c = new OrbitCamera();
        c.Zoom(1000f);
        Assert.Equal(450f, c.Distance, 3);
        Assert.Equal(OrbitCamera.DefaultDistance, new OrbitCamera().Distance, 3);   // Standardansicht unverändert
        var ch = new OrbitCamera { Mode = CameraMode.Chase };
        ch.SetChase(1000f, 1000f);
        Assert.Equal(250f, ch.ChaseHeight, 3);
        Assert.Equal(300f, ch.ChaseBack, 3);
    }

    [Fact]
    public void Stationszoom_Gewicht_Nahzoom_Wird_Nicht_Weggedrueckt()
    {
        Assert.Equal(0f, LongRangeView.StationZoomWeight(OrbitCamera.MinDistance), 4);
        Assert.Equal(1f, LongRangeView.StationZoomWeight(OrbitCamera.DefaultDistance), 4);
        Assert.Equal(1f, LongRangeView.StationZoomWeight(300f), 4);
        // am Mindestabstand wirkt kein Stationszoom, im Standardabstand der volle (alte Verhalten unverändert)
        Assert.Equal(1f, LongRangeView.StationZoomEffective(2.5f, OrbitCamera.MinDistance), 4);
        Assert.Equal(2.5f, LongRangeView.StationZoomEffective(2.5f, OrbitCamera.DefaultDistance), 4);
        // der Abstand (Orbit × Faktor) fällt monoton mit dem Zoom: nie ein Sprung, der das Heranzoomen blockiert
        float prev = float.MaxValue;
        for (float d = OrbitCamera.DefaultDistance; d >= OrbitCamera.MinDistance; d -= 1f)
        {
            float shown = d * LongRangeView.StationZoomEffective(2.5f, d);
            Assert.True(shown <= prev + 1e-3f); prev = shown;
        }
        Assert.Equal(OrbitCamera.MinDistance, OrbitCamera.MinDistance * LongRangeView.StationZoomEffective(2.5f, OrbitCamera.MinDistance), 3);
    }

    [Fact]
    public void Taktikzoom_Schiff_Und_Ziel_Passen_Ins_Bild()
    {
        Assert.Equal(OrbitCamera.DefaultDistance, LongRangeView.TacticalDistance(10f), 3);          // nah: Standardabstand
        Assert.Equal(1.15f * 200f + 12f, LongRangeView.TacticalDistance(200f), 3);                   // 242
        Assert.Equal(OrbitCamera.MaxDistance, LongRangeView.TacticalDistance(2000f), 3);             // gedeckelt
        Assert.True(LongRangeView.TacticalDistance(300f, 30f) > LongRangeView.TacticalDistance(300f));   // Zielradius zählt
        Assert.Equal(OrbitCamera.DefaultDistance, LongRangeView.TacticalDistance(float.NaN), 3);
    }

    [Fact]
    public void Taktikzoom_Mit_Kameralage_Ziel_Liegt_Im_Bild_Und_Voraus_Braucht_Mehr_Als_Seitlich()
    {
        float pitch = OrbitCamera.DefaultPitchDeg, fov = 50f, aspect = 1560f / 720f;
        // Ziel 150 m in Blickrichtung (Yaw 0: Kamera auf +Z, Blick nach −Z): die Neigung verkürzt die Bodentiefe
        float ahead = LongRangeView.TacticalDistance(0f, -150f, 0f, pitch, fov, aspect);
        float side = LongRangeView.TacticalDistance(150f, 0f, 0f, pitch, fov, aspect);
        Assert.True(ahead > side, $"voraus {ahead:0} > seitlich {side:0}");
        Assert.True(ahead > LongRangeView.TacticalDistance(150f));   // die Neigung braucht mehr als die Faustregel
        Assert.InRange(ahead, OrbitCamera.DefaultDistance, OrbitCamera.MaxDistance);
        // das Ergebnis passt: Ziel in der Projektion innerhalb des gefüllten Bildanteils
        float a = ahead, b = a * MathF.Cos(pitch * MathF.PI / 180f), h = a * MathF.Sin(pitch * MathF.PI / 180f);
        float tf = 150f;   // Blick −Z: Richtung Kamera → Schiff ist −Z, das Ziel liegt 150 m weiter vorn
        float depth = ((tf + b) * b + h * h) / a, y = tf * h / a;
        Assert.True(MathF.Abs(y / depth) / MathF.Tan(25f * MathF.PI / 180f) <= LongRangeView.TacticalFill + 1e-3f);
        // nah: Standardabstand; weit weg: gedeckelt; Zielradius wirkt; Unsinn ergibt den Standardabstand
        Assert.Equal(OrbitCamera.DefaultDistance, LongRangeView.TacticalDistance(0f, -5f, 0f, pitch, fov, aspect), 2);
        Assert.Equal(OrbitCamera.MaxDistance, LongRangeView.TacticalDistance(0f, -5000f, 0f, pitch, fov, aspect), 2);
        Assert.True(LongRangeView.TacticalDistance(0f, -150f, 0f, pitch, fov, aspect, 40f) >= ahead);
        Assert.Equal(OrbitCamera.DefaultDistance, LongRangeView.TacticalDistance(float.NaN, 0f, 0f, pitch, fov, aspect), 2);
        // gedrehte Kamera (Yaw 90°): das Ziel 300 m „Norden“ liegt seitlich
        Assert.Equal(side, LongRangeView.TacticalDistance(0f, -150f, 90f, pitch, fov, aspect), 0);
    }

    [Fact]
    public void ModellLod_Nach_Groesse_Und_Markergroesse_Und_Effektmassstab()
    {
        Assert.Equal(220f, LongRangeView.ModelLodDistance(SlotSize.S));
        Assert.Equal(400f, LongRangeView.ModelLodDistance(SlotSize.M));
        Assert.Equal(700f, LongRangeView.ModelLodDistance(SlotSize.L));
        Assert.Equal(1000f, LongRangeView.ModelLodDistance(SlotSize.XL));
        // 14 Bildpunkte bei 450 m Abstand, Fov 50°, Bildhöhe 720: ≈ 14/720 × 2·450·tan 25° = 8,2 m
        Assert.Equal(8.16f, LongRangeView.MinWorldSize(LongRangeView.MarkerMinPixels, 450f, 50f, 720f), 0.1f);
        Assert.Equal(1f, LongRangeView.EffectScale(20f));
        Assert.Equal(1f, LongRangeView.EffectScale(45f), 2);
        Assert.Equal(4f, LongRangeView.EffectScale(180f), 1);
        Assert.Equal(6f, LongRangeView.EffectScale(450f));   // höchstens ×6
        Assert.Equal(6f, LongRangeView.EffectScale(5000f));
    }

    [Fact]
    public void Strahl_Waechst_Mit_1200_Leuchtspur_Mit_450_Raketenwarnung()
    {
        Assert.Equal(0.25f, LongRangeView.TravelSeconds(300f, LongRangeView.BeamSpeed), 1e-3f);   // Laser S
        Assert.Equal(0.5f, LongRangeView.TravelSeconds(600f, LongRangeView.BeamSpeed), 1e-3f);
        Assert.Equal(240f / 450f, LongRangeView.TravelSeconds(240f, LongRangeView.TracerSpeed), 1e-3f);
        Assert.Equal(0.5f, LongRangeView.TipFraction(0.125f, 300f, 1200f), 1e-3f);
        Assert.Equal(1f, LongRangeView.TipFraction(5f, 300f, 1200f));
        Assert.Equal(0f, LongRangeView.TipFraction(-1f, 300f, 1200f));
        Assert.Equal(1f, LongRangeView.TipFraction(0f, 0f, 1200f));
        Assert.Equal("Rakete in 4 s", LongRangeView.MissileWarning(3.2f));
        Assert.Equal("Rakete in 1 s", LongRangeView.MissileWarning(0f));
    }

    [Theory]
    [InlineData(0.90f, ChanceBand.Green)]
    [InlineData(0.60f, ChanceBand.Green)]
    [InlineData(0.599f, ChanceBand.Yellow)]
    [InlineData(0.30f, ChanceBand.Yellow)]
    [InlineData(0.299f, ChanceBand.Grey)]
    [InlineData(0f, ChanceBand.Grey)]
    public void Chance_Farbstufen(float chance, ChanceBand band) => Assert.Equal(band, FireForecast.BandOf(chance));

    [Theory]
    [InlineData(30f)]
    [InlineData(80f)]
    [InlineData(150f)]
    public void Vorschau_Entspricht_Genau_Hit_Chance_Des_Schusses(float dist)
    {
        var (u, me, foe) = Duel(dist);
        foreach (int slot in PlayerGunnery.WeaponSlots(u, me))
        {
            var fc = FireForecast.ForShip(u, me, slot, foe.Id);
            Assert.NotNull(fc);
            var m = Gunnery.WeaponAt(u, me, slot)!;
            var w = WeaponProfile.Of(m);
            var tp = PlayerCombat.PositionOf(u, foe.Id)!.Value;
            var prof = new TargetProfile(foe.ShieldNow, foe.Stats.Armor, tp.Speed, Gunnery.Signature(u, foe));
            Assert.Equal(Hit.Chance(w, prof, Vec2.Distance(me.Position, tp.Pos), 1f, u.Rules), fc!.Value.Chance, 6);   // dieselbe Funktion, dieselben Eingänge
            Assert.Equal(dist, fc.Value.Distance, 3);
            Assert.Equal(w.Range, fc.Value.Range, 3);
            Assert.Equal(FireForecast.BandOf(fc.Value.Chance), fc.Value.Band);
        }
        Assert.NotNull(FireForecast.BestForShip(u, me, foe.Id));
    }

    [Fact]
    public void Vorschau_Ausser_Reichweite_Null_Und_Wirksame_Reichweite_Ist_Grenze_Der_Gruenen_Stufe()
    {
        var (u, me, foe) = Duel(5000f);
        int slot = PlayerGunnery.WeaponSlots(u, me)[0];
        var fc = FireForecast.ForShip(u, me, slot, foe.Id)!.Value;
        Assert.Equal(0f, fc.Chance);
        Assert.Equal(ChanceBand.Grey, fc.Band);
        var w = WeaponProfile.Of(Gunnery.WeaponAt(u, me, slot)!);
        var tp = PlayerCombat.PositionOf(u, foe.Id)!.Value;
        var prof = FireForecast.ProfileOf(u, foe, tp.Speed);
        float eff = FireForecast.EffectiveRange(u, w, prof);
        Assert.InRange(eff, 0f, w.Range);
        if (eff > 0f && eff < w.Range)
        {
            Assert.True(FireForecast.ChanceAt(u, w, prof, eff) >= FireForecast.GreenFrom - 1e-3f);
            Assert.True(FireForecast.ChanceAt(u, w, prof, eff + 2f) < FireForecast.GreenFrom + 1e-3f);
        }
    }

    [Fact]
    public void Vorschau_Ohne_Ziel_Ohne_Waffe_Null()
    {
        var (u, me, _) = Duel(100f);
        Assert.Null(FireForecast.ForShip(u, me, 99, default));
        Assert.Null(FireForecast.ForShip(u, me, PlayerGunnery.WeaponSlots(u, me)[0], default));
        Assert.Null(FireForecast.ForShip(u, me, PlayerGunnery.WeaponSlots(u, me)[0], me.Id));   // sich selbst
    }

    [Fact]
    public void Vorschau_Aendert_Weder_Zufall_Noch_Zustand()
    {
        var (u, me, foe) = Duel(100f);
        string h0 = SpaceSim.Core.Diagnostics.UniverseHash.Compute(u).ToString();
        for (int i = 0; i < 50; i++) FireForecast.BestForShip(u, me, foe.Id);
        Assert.Equal(h0, SpaceSim.Core.Diagnostics.UniverseHash.Compute(u).ToString());
    }
}
