using SpaceSim.Core.Content;
using SpaceSim.Core.Diagnostics;
using SpaceSim.Core.Flight;
using SpaceSim.Core.Model;
using SpaceSim.Core.Persistence;
using SpaceSim.Core.Services;
using SpaceSim.Core.Simulation;
using SpaceSim.Core.Weapons;
using Xunit;

namespace SpaceSim.Tests;

/// <summary>Forschungsboni (docs/FORSCHUNG.md „Forschungsboni“): Projekte mit effects, Prozent-Boni und eingebauter Sprungantrieb.</summary>
public class ForschungsboniTests
{
    /// <summary>Schaltet die Forschungsboni ab — der WorldBuilder lässt dann alle Projekte mit effects weg (Welt wie vorher).</summary>
    internal static void RevertResearchEffects(WorldDef def)
    {
        SkalierungTests.RevertScale(def);   // Maßstab (Handy-Test A15) kam danach: Stationen, Schiffsgrößen, Sonne wie vorher
        BanditSurgeTests.RevertBanditSurge(def);   // Banditenwelle (Standardwelt ohnehin Stufe 0)
        ForschungAusbauTests.RevertResearchExpansion(def);   // Ausbau Punkt 7 zuerst zurück (Referenz-Hash-Tests)
        var r = def.Rules ??= new EconomyRules();
        r.ResearchEffects = false;
        r.AiJumpDrives = false;   // KI springt (Folgeschritt)
        r.JumpMapNeighbours = false;   // Sprungsektoren ohne Tore: ohne Regel fällt „Leere“ im Weltaufbau weg
        // Erzmix (gleiche Runde): Metallasteroid mehr Eisen statt Titan, 65 statt 55 Schürfer — zurück auf den Stand davor
        if (def.AsteroidClasses.FirstOrDefault(a => a.Key == "metal_rock") is { } metal && metal.Yields.GetValueOrDefault("iron_ore") == 4.0f)
        { metal.Yields["iron_ore"] = 3.5f; metal.Yields["titanium_ore"] = 1.5f; }
        if (r.MaxMiners == 65) r.MaxMiners = 55;
    }

    static readonly FactionId Union = new(1);

    static Universe World(Action<WorldDef>? tweak = null)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        tweak?.Invoke(def);
        return WorldBuilder.Build(def);
    }

    static void Complete(Universe u, FactionId f, string key) =>
        Research.AddPoints(u, u.Factions[f], u.Research.Get(key)!, u.Research.Get(key)!.Points);

    static Ship FactionShip(Universe u, FactionId f) =>
        u.ShipsById().First(s => s.HasModel && u.FactionOf(s) == f && s.Stats.JumpRange == 0 && s.Stats.Shield > 0f && s.Stats.FuelUsePerUnit > 0f);

    [Fact]
    public void Schalter_CodeAus_WeltAn_AusLaesstProjekteWeg()
    {
        Assert.False(new EconomyRules().ResearchEffects);
        var on = World();
        Assert.True(on.Rules.ResearchEffects);
        Assert.Equal(25, on.Research.Count);   // Ausbau Punkt 7: zwölf weitere Projekte
        Assert.NotNull(on.Research.Get("jump_technology"));
        var off = World(RevertResearchEffects);
        Assert.Equal(3, off.Research.Count);
        Assert.All(off.Research.Projects, p => Assert.Empty(p.Effects));
    }

    [Fact]
    public void Abgeschaltet_GleicherHashWieWeltOhneBoniProjekte()
    {
        var a = World(RevertResearchEffects);
        var b = World(d => { RevertResearchEffects(d); d.Research.RemoveAll(p => p.Effects.Count > 0); });
        new SimulationRunner().Run(a, 2000); new SimulationRunner().Run(b, 2000);
        Assert.Equal(UniverseHash.Compute(b), UniverseHash.Compute(a));
    }

    [Theory]
    [InlineData("speed", 0.1f, "unbekannt")]
    [InlineData("mining", -0.1f, "> 0")]
    public void Weltdatei_PruefBoni(string key, float value, string msg)
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Research.First(p => p.Key == "drill_efficiency").Effects = new() { [key] = value };
        var ex = Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(def));
        Assert.Contains(msg, ex.Message);
    }

    [Fact]
    public void Weltdatei_SprungOhneLadezeit_Fehler()
    {
        var def = WorldBuilder.Parse(WorldBuilder.DefaultWorldJson());
        def.Research.First(p => p.Key == "jump_technology").Effects = new() { ["jumpRange"] = 1 };
        Assert.Throws<WorldFormatException>(() => WorldBuilder.Build(def));
    }

    [Fact]
    public void Boni_SummiertGedeckelt_NurFuerDieFraktion()
    {
        var u = World();
        Assert.Equal(0f, ResearchEffects.Of(u, Union, ResearchEffects.Mining));
        Complete(u, Union, "drill_efficiency");
        Assert.Equal(0.1f, ResearchEffects.Of(u, Union, ResearchEffects.Mining), 4);
        Complete(u, Union, "ore_processing_2");
        Assert.Equal(0.2f, ResearchEffects.Of(u, Union, ResearchEffects.Mining), 4);
        Assert.Equal(0f, ResearchEffects.Of(u, new FactionId(2), ResearchEffects.Mining));
        Complete(u, Union, "efficient_engines"); Complete(u, Union, "plasma_injection");
        Assert.Equal(0.25f, ResearchEffects.Of(u, Union, ResearchEffects.Fuel), 4);
        u.Rules.ResearchEffectCap = 0.15f;
        Complete(u, Union, "rapid_loading");   // neuer Abschluss → Zwischenspeicher neu
        Assert.Equal(0.15f, ResearchEffects.Of(u, Union, ResearchEffects.Fuel), 4);
    }

    [Fact]
    public void Schiffswerte_SchildUndTreibstoff_NachAbschluss()
    {
        var u = World();
        var ship = FactionShip(u, Union);
        float regen = ship.Stats.ShieldRegen, fuel = ship.Stats.FuelUsePerUnit;
        Complete(u, Union, "shield_matrix");
        Complete(u, Union, "efficient_engines");
        Assert.Equal(regen * 1.15f, ship.Stats.ShieldRegen, 4);
        Assert.Equal(fuel * 0.9f, ship.Stats.FuelUsePerUnit, 6);
    }

    [Fact]
    public void Wartung_Und_Reparatur_Billiger()
    {
        var u = World();
        new SimulationRunner().Run(u, 1);
        var st = u.StationsById().First(s => !s.IsBuildSite && Research.TechOf(u, s) == Union && u.StationTypes[s.TypeKey].Recipes.Count > 0);
        float before = Maintenance.StationFactor(u, st, u.StationTypes[st.TypeKey]);
        var yard = u.StationsById().First(s => s.TypeKey == "shipyard");
        var ship = FactionShip(u, Union);
        float price = RepairService.PricePerHull(u, yard, ship);
        Complete(u, Union, "lightweight_maintenance"); Complete(u, Union, "modular_repair");
        Assert.Equal(before * 0.8f, Maintenance.StationFactor(u, st, u.StationTypes[st.TypeKey]), 4);
        Assert.Equal(price * 0.85f, RepairService.PricePerHull(u, yard, ship), 3);
    }

    [Fact]
    public void Abbau_MehrErzJeSekunde()
    {
        float Mine(bool bonus)
        {
            var u = World();
            var miner = u.ShipsById().First(s => s.HasModel && s.Stats.ContactMining > 0f);
            var f = u.FactionOf(miner) ?? Union;
            if (u.FactionOf(miner) is null) { miner.Owner = new ActorId(Union.Value); miner.RecomputeStats(u); }
            if (bonus) { Complete(u, Union, "drill_efficiency"); Complete(u, Union, "ore_processing_2"); }
            var sector = u.Sectors.Values.OrderBy(x => x.Id.Value).First(x => x.Asteroids.Any(a => a.ClassKey.Length > 0));
            var rock = sector.Asteroids.First(a => a.ClassKey.Length > 0);
            rock.Ore = rock.MaxOre = 100000f;
            var cls = u.AsteroidClasses[rock.ClassKey];
            float progress = 0f, got = 0f;
            miner.Cargo.Clear();
            for (int i = 0; i < 40; i++) got += SpaceSim.Core.Mining.ContactMining.Step(u, u.Rng, miner, sector, rock, cls, ref progress, 0.25f).Sum(x => x.Units);
            return got + progress;
        }
        float plain = Mine(false), more = Mine(true);
        Assert.Equal(plain * 1.2f, more, 1);
    }

    [Fact]
    public void Nachladen_Schneller()
    {
        var u = World();
        var ship = u.ShipsById().First(s => s.HasModel && u.FactionOf(s) == Union && s.Role == ShipRole.Police);
        int slot = Enumerable.Range(0, ship.Fit.Count).First(i => ship.Fit[i] is { } k && u.Modules[k].IsWeapon && !SpaceSim.Core.Combat.Missiles.IsMissile(u.Modules[k]));
        var w = SpaceSim.Core.Combat.WeaponProfile.Of(SpaceSim.Core.Combat.Gunnery.WeaponAt(u, ship, slot)!);
        SpaceSim.Core.Combat.Gunnery.DrawPower(u, ship, w, out float r0);
        Complete(u, Union, "rapid_loading");
        ship.Systems.Heat = 0f;
        SpaceSim.Core.Combat.Gunnery.DrawPower(u, ship, w, out float r1);
        Assert.Equal(r0 * 0.9f, r1, 3);
    }

    [Fact]
    public void Sprungtechnik_AlleSchiffeDerFraktion_AuchKi()
    {
        var u = World();
        var ship = FactionShip(u, Union);
        var free = u.ShipsById().First(s => s.HasModel && u.FactionOf(s) is null && s.Stats.JumpRange == 0);
        Assert.False(JumpDrive.Fitted(u, ship));
        Complete(u, Union, "jump_technology");
        Assert.True(JumpDrive.Fitted(u, ship));
        Assert.True(ship.Has(Capability.Jump));
        Assert.Equal(1, ship.Stats.JumpRange);
        Assert.Equal(120f, ship.Stats.JumpChargeTicks);
        Assert.Equal(2400f, ship.Stats.JumpCooldownTicks);
        Assert.False(JumpDrive.Fitted(u, free));   // freie Kapitäne gehören keiner Fraktion
        Assert.All(u.ShipsById().Where(s => s.HasModel && u.FactionOf(s) == Union), s => Assert.True(s.Stats.JumpRange >= 1));
    }

    [Fact]
    public void Sprungtechnik_Spieler_BekommtSprungschacht_ModulBleibtBesser()
    {
        var u = World();
        var player = u.Ships[u.PlayerShip];
        var pf = u.FactionOf(player)!.Value;
        Assert.DoesNotContain(WeaponBays.For(u, player), b => b.Key == "jump");
        Complete(u, pf, "jump_technology");
        Assert.Contains(WeaponBays.For(u, player), b => b.Key == "jump");
        Assert.Contains(JumpDrive.Targets(u, player), t => t.Hops == 1);
        // ein Schiff mit Sprungmodul behält seine besseren Werte (2 Sprünge, 60 Ticks)
        var mod = u.Modules["jump_drive_s"];
        Assert.Equal(2, (int)mod.Stat("jumpRange"));
    }

    [Fact]
    public void SpeichernLaden_Bitgleich_MitBoni()
    {
        var u = World();
        Complete(u, Union, "jump_technology"); Complete(u, Union, "drill_efficiency");
        new SimulationRunner().Run(u, 300);
        var (v, _) = SaveGameJson.Read(SaveGameJson.Write(u, DateTimeOffset.UnixEpoch));
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
        Assert.True(v.ShipsById().Where(s => s.HasModel && v.FactionOf(s) == Union).All(s => s.Stats.JumpRange >= 1));
        Assert.Equal(0.1f, ResearchEffects.Of(v, Union, ResearchEffects.Mining), 4);
        new SimulationRunner().Run(u, 300); new SimulationRunner().Run(v, 300);
        Assert.Equal(UniverseHash.Compute(u), UniverseHash.Compute(v));
    }
}
