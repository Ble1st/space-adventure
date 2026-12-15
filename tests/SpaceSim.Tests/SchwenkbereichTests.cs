using SpaceSim.Core.Combat;
using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>
/// Schwenkbereich je Schiffsmodell (<c>shipModels[].slotArcs</c>, Regel <c>modelSlotArcs</c>; docs/SCHIFFE.md „Schwenkbereiche und Turmachsen“):
/// Feld gelesen, Validierung, Slots übernehmen die Werte, Turm dreht nicht über den Bogen, Schalter aus = Klassenwerte (bitgleich), Speichern/Laden.
/// </summary>
public class SchwenkbereichTests
{
    /// <summary>Schwenkbereiche zurücknehmen (zuerst in <see cref="SchutzKonvoiTests.RevertSchutz"/>): nur die Klassenwerte gelten, die Modelle tragen keine Abweichung.</summary>
    internal static void RevertSlotArcs(WorldDef def)
    {
        (def.Rules ??= new EconomyRules()).ModelSlotArcs = false;
        foreach (var m in def.ShipModels) m.SlotArcs = null;
    }

    static WorldDef Def()
    {
        var def = TestWorlds.Def(fuel: false, research: false);
        def.Rules!.TurretTracking = true;
        def.Rules.ModelSlotArcs = true;
        return def;
    }

    /// <summary>Schiff des Modells ohne Station: Slotliste wird von Modell/Klasse angelegt (<see cref="Ship.RecomputeStats"/>).</summary>
    static Ship Fresh(Universe u, string model)
    {
        var s = new Ship { Id = u.NewShipId(), ModelKey = model, Sector = new SectorId(9) };
        s.Fit = new List<string?>(u.ShipModels[model].Fit);
        Assert.True(s.RecomputeStats(u));
        return s;
    }

    [Fact]
    public void Feld_WirdGelesen()
    {
        var def = Def();
        var bc = def.ShipModels.Single(m => m.Key == "battlecruiser");
        Assert.NotNull(bc.SlotArcs);
        Assert.Equal("port", bc.SlotArcs![18].Facing);
        Assert.Equal(105f, bc.SlotArcs[18].Arc);
        var u = WorldBuilder.Build(def);
        Assert.Equal("stern", u.ShipModels["battlecruiser"].SlotArcs![20].Facing);
        Assert.Null(u.ShipModels["unit_trader_100"].SlotArcs);
    }

    [Fact]
    public void Validierung_Wirft()
    {
        void Throws(Action<WorldDef> edit, string part)
        {
            var def = Def();
            edit(def);
            var ex = Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(def));
            Assert.Contains(part, ex.Message);
        }
        SlotArcDef A(string? f, float? a) => new() { Facing = f, Arc = a };
        Throws(d => d.ShipModels.Single(m => m.Key == "cistern").SlotArcs = new() { [99] = A(null, 90f) }, "existiert nicht");
        Throws(d => d.ShipModels.Single(m => m.Key == "cistern").SlotArcs = new() { [-1] = A(null, 90f) }, "existiert nicht");
        Throws(d => d.ShipModels.Single(m => m.Key == "cistern").SlotArcs = new() { [9] = A("oben", 90f) }, "Ausrichtung");
        Throws(d => d.ShipModels.Single(m => m.Key == "cistern").SlotArcs = new() { [9] = A(null, 0f) }, "arc");
        Throws(d => d.ShipModels.Single(m => m.Key == "cistern").SlotArcs = new() { [9] = A(null, 361f) }, "arc");
        Throws(d => d.ShipModels.Single(m => m.Key == "cistern").SlotArcs = new() { [9] = A(null, null) }, "weder facing noch arc");
    }

    [Fact]
    public void Slots_UebernehmenModellwerte_KlasseBleibtUnveraendert()
    {
        var u = WorldBuilder.Build(Def());
        var bc = Fresh(u, "battlecruiser");
        Assert.Equal("port", bc.Slots[18].Facing);
        Assert.Equal(105f, bc.Slots[18].Arc);
        Assert.Equal("starboard", bc.Slots[19].Facing);
        Assert.Equal("stern", bc.Slots[20].Facing);
        Assert.Equal(110f, bc.Slots[20].Arc);
        var cls = u.ShipClasses[u.ShipModels["battlecruiser"].ClassKey];
        Assert.NotEqual(105f, cls.Slots[18].Arc);   // die Klasse wird nicht verändert (andere Modelle derselben Klasse)
        Assert.Equal(120f, bc.Slots[4].Arc);        // Bug-L-Türme: Modell-Eintrag Bug ±120° (Klasse 360°, kein fester Slot mehr)
        // Modell nur mit arc: Ausrichtung bleibt die der Klasse
        var cis = Fresh(u, "cistern");
        Assert.Equal(100f, cis.Slots[9].Arc);
        Assert.Equal(cls.Slots.Count, bc.Slots.Count);
        // starre Bugrohre von Korsar/Wächter: 45 statt 60
        Assert.Equal(45f, Fresh(u, "corsair").Slots[2].Arc);
        Assert.Equal(45f, Fresh(u, "warden").Slots[3].Arc);
    }

    [Fact]
    public void Kauf_UebernimmtModellwerte()
    {
        var u = WorldBuilder.Build(Def());
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        var m = u.ShipModels["carrier"];
        var cls = u.ShipClasses[m.ClassKey];
        var s = ShipPurchase.Create(u, u.NewShipId(), "carrier", cls.Slots, m.Fit, ShipRole.Player, Controller.Player, u.PlayerActor, yard, 0f);
        Assert.Equal("starboard", s.Slots[9].Facing);
        Assert.Equal(85f, s.Slots[9].Arc);
        Assert.Equal("port", s.Slots[10].Facing);
        Assert.NotEqual(85f, cls.Slots[9].Arc);
    }

    [Fact]
    public void Turm_DrehtNichtUeberDenBogen()
    {
        var u = WorldBuilder.Build(Def());
        var bc = Fresh(u, "battlecruiser");
        int slot = 18;   // Backbord, ±105°
        Assert.Equal("weapon_laser_m", bc.Fit[slot]);
        Assert.Equal(105f, TurretTracking.SlotArc(bc, slot));
        Vec2 At(float bearingDeg) => new(-MathF.Sin(bearingDeg * MathF.PI / 180f), -MathF.Cos(bearingDeg * MathF.PI / 180f));
        var from = new Vec2(0f, 0f);
        var starboard = At(-90f) * 100f;   // 180° vom Slot (Backbord) entfernt
        for (int i = 0; i < 60; i++) TurretTracking.Advance(u, bc, 0f, from, starboard, 0.25f);
        Assert.Equal(105f, MathF.Abs(TurretTracking.DeltaOf(bc, slot)), 3);   // am Anschlag, nicht weiter
        Assert.False(TurretTracking.CanReach(u, bc, slot, 0f, from, starboard));
        Assert.False(TurretTracking.Aligned(u, bc, slot, 0f, from, starboard));
        // Ziel auf der Backbordseite, knapp im Bogen (Peilung +90 ± 100): erreichbar; Peilung 90 + 112 nicht
        Assert.True(TurretTracking.CanReach(u, bc, slot, 0f, from, At(90f + 100f) * 50f));
        Assert.False(TurretTracking.CanReach(u, bc, slot, 0f, from, At(90f + 112f) * 50f));
        // Die Waffe zeigt „außerhalb des Winkels“ (Taste): Bay aus Slotdaten + FiringArc
        var bay = Gunnery.BayOf(u, bc, slot, u.Modules[bc.Fit[slot]!]);
        Assert.False(FiringArc.Contains(bay, 0f, from, starboard));
        Assert.True(FiringArc.Contains(bay, 0f, from, At(90f) * 50f));
    }

    [Fact]
    public void SchalterAus_KlassenwerteUndBitgleich()
    {
        var on = Def();
        var off = Def();
        RevertSlotArcs(off);
        var uOn = WorldBuilder.Build(on);
        var uOff = WorldBuilder.Build(off);
        Assert.False(uOff.Rules.ModelSlotArcs);
        var bc = Fresh(uOff, "battlecruiser");
        var cls = uOff.ShipClasses[uOff.ShipModels["battlecruiser"].ClassKey];
        Assert.Equal(cls.Slots[18].Arc, bc.Slots[18].Arc);
        Assert.Equal(cls.Slots[18].Facing, bc.Slots[18].Facing);
        Assert.Null(uOff.ShipModels["battlecruiser"].SlotArcs);
        Assert.Equal(60f, Fresh(uOff, "corsair").Slots[2].Arc);
        // Regel aus, Daten vorhanden: dieselbe Welt wie ohne Daten (kein Eintrag wirkt)
        var offWithData = Def();
        offWithData.Rules!.ModelSlotArcs = false;
        var u1 = WorldBuilder.Build(offWithData);
        var u2 = WorldBuilder.Build(off);   // frisch: Fresh() oben hat in uOff Schiffsnummern verbraucht
        Assert.Equal(UniverseHash.Compute(u1), UniverseHash.Compute(u2));
        new SimulationRunner().Run(u1, 600);
        new SimulationRunner().Run(u2, 600);
        Assert.Equal(UniverseHash.Compute(u1), UniverseHash.Compute(u2));
        Assert.NotNull(uOn.ShipModels["battlecruiser"].SlotArcs);
    }

    [Fact]
    public void Standardwelt_SchalterAn_UndZurueckgenommen()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        Assert.True(def.Rules!.ModelSlotArcs);
        RevertSlotArcs(def);
        Assert.False(WorldBuilder.Build(def).Rules.ModelSlotArcs);
    }

    [Fact]
    public void Speichern_Laden_BehaeltSchwenkbereich()
    {
        var u = WorldBuilder.Build(Def());
        var ship = Fresh(u, "carrier");
        Assert.Equal(85f, ship.Slots[9].Arc);
        var json = SaveGameJson.Write(u, DateTimeOffset.UnixEpoch);
        var (v, _) = SaveGameJson.Read(json);
        Assert.Equal("port", v.ShipModels["carrier"].SlotArcs![10].Facing);
        Assert.Equal(85f, v.ShipModels["carrier"].SlotArcs![9].Arc);
        Assert.True(v.Rules.ModelSlotArcs);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.Equal(json, SaveGameJson.Write(v, DateTimeOffset.UnixEpoch));   // Inhalt stabil gespeichert
        // ein neues Schiff nach dem Laden bekommt die Werte aus dem gespeicherten Modell
        Assert.Equal(85f, Fresh(v, "carrier").Slots[9].Arc);
    }
}
