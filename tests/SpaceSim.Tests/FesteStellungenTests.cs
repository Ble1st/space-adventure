using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Feste Stellungen drehen nicht, Schusslinie (nicht durch den eigenen Rumpf), riesige Stationstürme (docs/KAMPF.md „Feste Stellungen, Schusslinie, Raketenwerfer-Sitz“).
/// </summary>
public class FesteStellungenTests
{
    static readonly SectorId Nebelmark = new(9);

    /// <summary>Rücknahme (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>, von <see cref="TestWorlds.Def"/>): alle drei Schalter aus.</summary>
    internal static void RevertMounts(WorldDef def)
    {
        var r = def.Rules ??= new EconomyRules();
        r.FixedMounts = false; r.LineOfFire = false; r.StationGiantGuns = false;
    }

    static Universe World(bool fixedMounts, bool lof = false, bool giants = false)
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.TurretTracking = true; def.Rules.FixedMounts = fixedMounts; def.Rules.LineOfFire = lof; def.Rules.StationGiantGuns = giants;
        var u = WorldBuilder.Build(def, null, "war");
        u.Rules.PlayerRaids = false;
        u.PlayerSector = Nebelmark;
        return u;
    }

    static Ship Falcon(Universe u)
    {
        var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
        var s = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, Nebelmark, 0f, 0f, "falcon");
        u.AddShip(s);
        s.Position = new Vec2(0f, 0f); s.DockedAt = default;
        return s;
    }

    static Vec2 At(float bearingDeg) => new(-MathF.Sin(bearingDeg * MathF.PI / 180f), -MathF.Cos(bearingDeg * MathF.PI / 180f));

    [Fact]
    public void FesteStellung_DrehtNicht_FeuertImBogenOhneAusrichtzeit()
    {
        var on = World(true); var fOn = Falcon(on);
        int slot = fOn.Fit.IndexOf("weapon_laser_s");
        var m = on.Modules["weapon_laser_s"];
        var target = fOn.Position + At(30f) * 100f;   // 30° neben dem Bug, Bogen ±45°
        Assert.True(TurretTracking.IsFixedMount(on, fOn, slot));
        Assert.False(TurretTracking.IsTurretAt(on, fOn, slot, m));
        Assert.True(Gunnery.InArc(on, fOn, slot, m, 0f, fOn.Position, target));   // sofort, keine Ausrichtzeit
        for (int i = 0; i < 8; i++) TurretTracking.Advance(on, fOn, 0f, fOn.Position, target, 0.25f);
        Assert.Null(fOn.Systems.TurretDelta);   // dreht nicht
        Assert.False(Gunnery.InArc(on, fOn, slot, m, 0f, fOn.Position, fOn.Position + At(60f) * 100f));   // außerhalb des Bogens

        var off = World(false); var fOff = Falcon(off);
        for (int i = 0; i < 8; i++) TurretTracking.Advance(off, fOff, 0f, fOff.Position, fOff.Position + At(30f) * 100f, 0.25f);
        Assert.NotNull(fOff.Systems.TurretDelta);   // Schalter aus: der alte Bogenturm dreht
    }

    [Fact]
    public void Leviathan_Bugturm_IstKeineFesteStellung_DrehtImModellbogen()
    {
        // Handytest „vordere L-Türme des Leviathan drehen gar nicht“: echte Drehturm-Sockel am Bug — Klassenbogen 360 (keine feste Stellung),
        // Feuerbereich unverändert über den Modell-Schwenkbereich Bug ±120°
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.TurretTracking = true; def.Rules.FixedMounts = true; def.Rules.ModelSlotArcs = true;
        var u = WorldBuilder.Build(def, null, "war");
        u.Rules.PlayerRaids = false;
        var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
        var cruiser = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, Nebelmark, 0f, 0f, "battlecruiser");
        u.AddShip(cruiser);
        cruiser.Position = new Vec2(0f, 0f); cruiser.DockedAt = default;
        int slot = cruiser.Fit.IndexOf("weapon_laser_l");
        Assert.True(slot >= 0);
        Assert.False(TurretTracking.IsFixedMount(u, cruiser, slot));
        Assert.True(TurretTracking.IsTurretAt(u, cruiser, slot, u.Modules[cruiser.Fit[slot]!]));
        Assert.Equal(120f, TurretTracking.SlotArc(cruiser, slot));
        var side = cruiser.Position + new Vec2(-100f, 0f);   // Peilung +90 (Backbord), im Bogen
        for (int i = 0; i < 40; i++) TurretTracking.Advance(u, cruiser, 0f, cruiser.Position, side, 0.25f);
        Assert.Equal(90f, TurretTracking.DeltaOf(cruiser, slot), 3);
        Assert.True(TurretTracking.Aligned(u, cruiser, slot, 0f, cruiser.Position, side));
        TurretTracking.Reset(cruiser);
        var behind = cruiser.Position + new Vec2(0f, 100f);   // Peilung 180, außerhalb ±120
        for (int i = 0; i < 40; i++) TurretTracking.Advance(u, cruiser, 0f, cruiser.Position, behind, 0.25f);
        Assert.Equal(120f, MathF.Abs(TurretTracking.DeltaOf(cruiser, slot)), 3);   // am Anschlag, nicht weiter
        Assert.False(TurretTracking.CanReach(u, cruiser, slot, 0f, cruiser.Position, behind));
    }

    [Fact]
    public void Tuerme_MitModellSchwenkbereich_BleibenTuerme()
    {
        // Handytest „Turrets drehen jetzt überhaupt nicht“: echte Türme mit je Modell enger gesetztem Schwenkbereich (slotArcs) sind keine festen Stellungen
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.TurretTracking = true; def.Rules.FixedMounts = true; def.Rules.ModelSlotArcs = true;
        var u = WorldBuilder.Build(def, null, "war");
        var model = u.ShipModels.Values.First(m => m.SlotArcs is { Count: > 0 } && m.SlotArcs.Keys.Any(i => i < u.ShipClasses[m.ClassKey].Slots.Count
            && u.ShipClasses[m.ClassKey].Slots[i].Arc is null && m.Fit[i] is { } k && u.Modules[k].IsWeapon && !Missiles.IsMissile(u.Modules[k])));
        var cls = u.ShipClasses[model.ClassKey];
        int slot = model.SlotArcs.Keys.First(i => i < cls.Slots.Count && cls.Slots[i].Arc is null && model.Fit[i] is { } k && u.Modules[k].IsWeapon && !Missiles.IsMissile(u.Modules[k]));
        var raid0 = u.ShipsById().First(ThreatMap.IsRaider);
        var s = WorldBuilder.NewShip(u, u.NewShipId(), raid0.Role, raid0.Owner, raid0.Sector, 0f, 0f, model.Key);
        u.AddShip(s);
        Assert.True(TurretTracking.SlotArc(s, slot) < 360f, $"{model.Key} Slot {slot}: Modellbogen enger");
        Assert.False(TurretTracking.IsFixedMount(u, s, slot));
        Assert.True(TurretTracking.IsTurretAt(u, s, slot, u.Modules[model.Fit[slot]!]));
    }

    [Fact]
    public void Schusslinie_RandStellungSchiesstNichtInDenRumpf()
    {
        var r = new EconomyRules { LineOfFire = true };
        // Falke: Backbord-Rohr bei x −0.42, z −0.62, halbe Breite 0.5
        Assert.True(LineOfFire.IntoHull(r, -0.42f, -0.62f, 0.5f, 1f, 0f));      // quer nach Steuerbord = in den Rumpf
        Assert.False(LineOfFire.IntoHull(r, -0.42f, -0.62f, 0.5f, 0f, -1f));    // geradeaus
        Assert.False(LineOfFire.IntoHull(r, -0.42f, -0.62f, 0.5f, -1f, 0f));   // nach Backbord
        Assert.False(LineOfFire.IntoHull(r, 0f, -0.08f, 0.5f, 0f, 1f));         // Rückenturm in der Mitte: schießt über den Rumpf
    }

    [Fact]
    public void Schusslinie_AndereStellungUebernimmt()
    {
        var u = World(true, lof: true); var f = Falcon(u);
        var laser = f.Fit.IndexOf("weapon_laser_s"); var md = f.Fit.IndexOf("weapon_massdriver_s");
        var mL = u.Modules["weapon_laser_s"]; var mM = u.Modules["weapon_massdriver_s"];
        // Slots 2 (Backbord, x < 0) und 3 (Steuerbord): ein Ziel 45° an Steuerbord (40° lag nach der Modellprüfung genau an der Schwelle: der Falke wurde 0,03 breiter) liegt im Bogen beider — nur das Steuerbord-Rohr hat freie Linie
        var to = f.Position + At(-45f) * 100f;
        Assert.True(Gunnery.InArc(u, f, md, mM, 0f, f.Position, to));
        bool port = Gunnery.InArc(u, f, laser, mL, 0f, f.Position, to);
        Assert.False(port);
        var off = World(true, lof: false); var f2 = Falcon(off);
        Assert.True(Gunnery.InArc(off, f2, laser, off.Modules["weapon_laser_s"], 0f, f2.Position, f2.Position + At(-45f) * 100f));
    }

    [Fact]
    public void MountsJson_DeckertStandardmodelleUndStationen()
    {
        Assert.NotNull(LineOfFire.ShipMount("falcon", 2));
        Assert.NotNull(LineOfFire.ShipMount("battlecruiser", 4));
        Assert.NotNull(LineOfFire.StationMount("shipyard", 0));
        Assert.NotNull(LineOfFire.StationMount("headquarters", 4));
        Assert.Null(LineOfFire.ShipMount("falcon", 99));
    }

    [Fact]
    public void RiesigeStationstuerme_DreifachesL_NurGrosseStationen_KeineWerfer()
    {
        var u = World(true, giants: true);
        var lDamage = u.Modules["weapon_laser_l"].Stat("damage");
        var laser = u.Modules["weapon_laser_s"];
        var yard = u.Stations.Values.First(s => s.TypeKey == "shipyard");
        var police = u.Stations.Values.First(s => s.TypeKey == "police_station");
        var w = GiantGuns.Profile(u, yard, laser, WeaponProfile.Of(laser));
        Assert.Equal(3f * lDamage, w.Damage);
        Assert.Equal(laser.Stat("range"), w.Range);       // Reichweite und Nachladen bleiben die des Moduls
        Assert.Equal(laser.Stat("reload"), w.Reload);
        Assert.Equal(laser.Stat("damage"), GiantGuns.Profile(u, police, laser, WeaponProfile.Of(laser)).Damage);   // M-Station: unverändert
        var ml = u.Modules["missile_launcher_s"];
        Assert.Equal(ml.Stat("damage"), GiantGuns.Profile(u, yard, ml, WeaponProfile.Of(ml)).Damage);              // Werfer nie
        var off = World(true, giants: false);
        var yard2 = off.Stations.Values.First(s => s.TypeKey == "shipyard");
        Assert.Equal(off.Modules["weapon_laser_s"].Stat("damage"), GiantGuns.Profile(off, yard2, off.Modules["weapon_laser_s"], WeaponProfile.Of(off.Modules["weapon_laser_s"])).Damage);
    }

    [Fact]
    public void Rücknahme_SchaltetAllesAus_DefaultWeltHatSieAn()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.FixedMounts && def.Rules.LineOfFire && def.Rules.StationGiantGuns);
        RevertMounts(def);
        var r = WorldBuilder.Build(def).Rules;
        Assert.False(r.FixedMounts || r.LineOfFire || r.StationGiantGuns);
    }
}
