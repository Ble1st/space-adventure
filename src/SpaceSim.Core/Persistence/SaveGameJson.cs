using System.Text.Json;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;

namespace SpaceSim.Core.Persistence;

public sealed class SaveFormatException : Exception
{
    public SaveFormatException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>JSON-Ein-/Ausgabe für Spielstände. Dateizugriff liegt beim Aufrufer (Godot: user://), Core bleibt IO-frei.</summary>
public static class SaveGameJson
{
    static readonly JsonSerializerOptions Options = new() { IncludeFields = true, WriteIndented = false };

    /// <summary>
    /// Inhalte der Standardwelt, die erst nach dem Speicherformat v17 dazukamen (Phase 23: Munition und Munitionsmagazin). Die Migrationskette ist
    /// eingefroren (alte Spielstände sind egal, Entscheidung des Nutzers) und sieht die Standardwelt im Stand v17: Sie trägt diese Waren, Module, Rezepte
    /// und Lagerposten nicht in alte Stände nach. Spätere Phasen hängen ihre Schlüssel hier an.
    /// </summary>
    static readonly string[] AfterV17Keys = { "medicine", "pharma_lab",   // Ausbau Punkt 7: Medizin und Pharmalabor
        "ammo", "weapon_magazine_s", "weapon_massdriver_s", "mule_armed", "hauler_armed", "fighter", "falcon", "wet_suppressor_s", "wreck_grapple_s",   // Phase 26: Löschanlage, Bergungsgreifer
        "missile", "missile_launcher_s", "point_defense_s", "frigate", "bastion",
        // Phase 29: Schiffsraster — Kampfmodule Mk2/M, Reaktor M, Korvette, Raketenboot
        "shield_mk2", "shield_m", "armor_plating_s_mk2", "armor_plating_m", "weapon_laser_s_mk2", "weapon_laser_m", "weapon_massdriver_s_mk2",
        "missile_launcher_s_mk2", "power_bank_s_mk2", "point_defense_s_mk2", "reactor_m", "corvette", "missile_boat",
        "bomber", "gunboat", "destroyer", "battlecruiser", "strip_miner",
        "drill_head_s", "cutting_wheel_s", "cutting_wheel_m", "cutting_drum_l",
        "jump_drive_s", "cloak_s", "cloak_s_mk2",
        // Gasernte und Nebel: Gas, Ionengas, Gassammler, Ionentriebwerke, Gasraffinerie, Gasschöpfer
        "gas", "ion_gas", "gas_scoop_s", "ion_engine_s", "ion_engine_m", "gas_refinery", "skimmer",
        // Fusionsbrennstoff: Ware, Fusionstriebwerk, Anreicherungsanlage
        "fusion_fuel", "fusion_drive_l", "enrichment_plant",
        // Laser L und L-Module (Reaktor, Schild, Panzerung)
        "weapon_laser_l", "reactor_l", "shield_l", "armor_plating_l",
        // Ausbau Punkt 4: NPC-Bergung — Bergeschiff
        "salvager", "salvage_tug",
        // Ausbau Punkte 5/14: Passagierkabinen, Blockadebrecher, Schatten
        "passenger_cabin_s", "passenger_cabin_m", "blockade_runner", "shadow",
        // Ausbau Punkt 17: zwei Banditenarten — Sitz (Freistatt) der etablierten Banditenfraktion
        "bandit_seat",
        // Raketenlenkung: Täuschkörper, optischer und halbaktiver Werfer, Täuschkörperwerfer, Störsender
        "flare", "missile_launcher_optical_s", "missile_launcher_radar_s", "flare_launcher_s", "jammer_s",
        // Hitze: Kühlermodule
        "heat_sink_s", "heat_sink_m",
        // Träger: Trägerklasse und -modell
        "carrier",
        // Tankerrettung: Minizisterne der Raffinerien
        "mini_cistern",
        // Fahrgastsystem: Linienschiff (Klasse, Modell) und Taxi
        "liner", "pelikan", "shuttle" };   // Sprungantrieb und Tarnfeld   // Phase 29: Kontaktabbau   // Phase 28: Rakete, Raketenwerfer, Punktabwehr, Fregatte
    /// <summary>Phase 24: Modelle, deren Fit sich nach v17 geändert hat (Geschütz, Magazin) — für die Migrationskette der Fit im Stand v17.</summary>
    static readonly (string Model, string?[] Fit)[] AfterV17Fits =
    {
        ("warden", new string?[] { "reactor_mk2", "chem_engine_m", "weapon_laser_s", "weapon_laser_s", "shield_mk1", "armor_plating_s", null }),
        ("corsair", new string?[] { "reactor_mk2", "chem_engine_s", "weapon_laser_s", "weapon_laser_s", "shield_mk1", null }),
        // Phase 25 („jeder Händler bewaffnet“): Handelsmodelle im Stand v17 (ohne Laser)
        ("unit_trader_100", new string?[] { "reactor_mk1", "chem_engine_s", null, "cargo_universal_100" }),
        ("unit_trader_60", new string?[] { "reactor_mk1", "chem_engine_s", null, "cargo_universal_60" }),
        ("mule", new string?[] { "reactor_mk1", "chem_engine_m", null, null, "cargo_universal_60", "cargo_universal_60", null }),
        ("hauler", new string?[] { "reactor_mk1", "chem_engine_s", null, null, "cargo_universal_100", "cargo_universal_60", null }),
        ("tinker", new string?[] { "reactor_mk1", "chem_engine_s", "mining_laser_1", null, "cargo_universal_60", null, null }),
        ("behemoth", new string?[] { "reactor_mk1", "chem_engine_m", "cargo_universal_100", "cargo_universal_100", "cargo_universal_100", "cargo_universal_100", "cargo_universal_100", null }),
        // Runde 9: Tanker und Kurier handeln (Laser im angehängten Waffenslot)
        ("cistern", new string?[] { "reactor_mk1", "chem_engine_m", "canister_bay_s", "canister_bay_s", "canister_bay_s", "canister_bay_s", "canister_bay_s", "canister_bay_s", null }),
        ("swift", new string?[] { "reactor_mk1", "chem_engine_s", "cargo_solid_s", null }),
        // Phase 29: Skiffs als Standardmodelle (Waffenslot angehängt)
        ("pip", new string?[] { "reactor_mk1", "chem_engine_s", "mining_laser_1", "cargo_solid_s", "canister_bay_s", null }),
        ("nomad", new string?[] { "reactor_mk1", "chem_engine_s", null, "cargo_universal_70", "cargo_solid_s", null }),
        ("prospector", new string?[] { "reactor_mk1", "chem_engine_s", "mining_laser_1", "cargo_universal_60", null, null }),
        // Phase 29: Kontaktabbau statt Laser
        ("unit_miner_100", new string?[] { "reactor_mk1", "chem_engine_s", "mining_laser_1", "cargo_universal_100" }),
        ("unit_miner_60", new string?[] { "reactor_mk1", "chem_engine_s", "mining_laser_1", "cargo_universal_60" }),
        ("pickaxe", new string?[] { "reactor_mk1", "chem_engine_s", "mining_laser_1", "cargo_universal_60", null }),
        ("rockbreaker", new string?[] { "reactor_mk1", "chem_engine_m", "mining_laser_2", null, "cargo_universal_100", "cargo_universal_60", null }),
        ("quarry", new string?[] { "reactor_mk1", "chem_engine_m", "split_laser_s", null, null, "cargo_universal_60", null, null }),
        ("rockbreaker_ii", new string?[] { "reactor_mk2", "chem_engine_m", "split_laser_s", "mining_laser_2", null, "cargo_universal_100", "cargo_universal_60", null }),
        ("excavator", new string?[] { "reactor_mk3", "chem_engine_m", "mining_laser_3", null, "cargo_universal_100", "cargo_universal_60", null }),
    };
    /// <summary>Runde 9: Modelle, die erst nach v17 eine KI-Aufgabe bekamen (im Stand v17 ohne <c>jobs</c>).</summary>
    static readonly string[] AfterV17Jobs = { "cistern", "swift", "pip", "nomad", "prospector" };   // Phase 29: Skiffs
    /// <summary>Phase 25: Klassen, denen nach v17 am Ende ein Waffenslot angehängt wurde (für die Migrationskette wieder entfernt).</summary>
    static readonly string[] AfterV17WeaponSlot = { "unit_trader", "heavy_freighter", "tanker", "courier", "skiff" };
    /// <summary>Phase 25: Grundmasse der Handelsklassen im Stand v17 (die Laserkanone wiegt 2; die Klassen wurden um 2 leichter, damit das Tempo gleich bleibt).</summary>
    static readonly (string Class, float Mass)[] AfterV17ClassMass = { ("unit_trader", 10f), ("light_freighter", 16f), ("heavy_freighter", 30f), ("tanker", 16f), ("courier", 4f), ("skiff", 6f) };
    /// <summary>Lagerposten (Stationstyp, Ware), die nach v17 nur für ein spätes Rezept dazukamen (Phase 23: Stahl für die Munition im Waffenwerk).</summary>
    static readonly (string Type, string Good)[] AfterV17Stocks = { ("weapons_works", "steel"), ("shipyard", "power_bank_s"),
        // Phase 26: Reparaturlager der Regierungsstationen
        ("headquarters", "hull_plates"), ("headquarters", "electronics"), ("sector_hq", "hull_plates"), ("sector_hq", "electronics"),
        ("police_station", "hull_plates"), ("police_station", "electronics") };
    /// <summary>Phase 26: Stationstypen, die den Dienst „repair“ erst nach v17 bekamen.</summary>
    static readonly string[] AfterV17RepairTypes = { "headquarters", "sector_hq", "police_station" };

    static readonly Lazy<string> MigrationBase = new(() =>
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(WorldBuilder.DefaultWorldJson())!.AsObject();
        bool Late(string? key) => key is not null && AfterV17Keys.Contains(key);
        void RemoveWhere(System.Text.Json.Nodes.JsonArray? arr, Func<System.Text.Json.Nodes.JsonNode, bool> drop)
        {
            if (arr is null) return;
            for (int i = arr.Count - 1; i >= 0; i--) if (arr[i] is { } n && drop(n)) arr.RemoveAt(i);
        }
        RemoveWhere(root["goods"]?.AsArray(), n => Late((string?)n["key"]));
        RemoveWhere(root["modules"]?.AsArray(), n => Late((string?)n["key"]));
        // Runde 9: Kanisterraum im Stand v17 (30 statt 60)
        foreach (var m in root["modules"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (m is not null && (string?)m["key"] == "canister_bay_s" && m["stats"] is System.Text.Json.Nodes.JsonObject ms) ms["capacity"] = 30;
        RemoveWhere(root["shipModels"]?.AsArray(), n => Late((string?)n["key"]));
        RemoveWhere(root["shipClasses"]?.AsArray(), n => Late((string?)n["key"]));   // Phase 25: Jäger
        foreach (var c in root["shipClasses"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (c is not null && AfterV17WeaponSlot.Contains((string?)c["key"]) && c["slots"] is System.Text.Json.Nodes.JsonArray sl && sl.Count > 0
                && (string?)sl[^1]?["type"] == "weapon") sl.RemoveAt(sl.Count - 1);
        foreach (var c in root["shipClasses"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            foreach (var (cls, mass) in AfterV17ClassMass)
                if (c is not null && (string?)c["key"] == cls) c["baseMass"] = mass;
        RemoveWhere(root["player"]?["startOptions"]?.AsArray(), n => Late((string?)n["model"]) || n["scenario"] is not null);   // Phase 26: Testszenario
        foreach (var m in root["shipModels"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            foreach (var (model, fit) in AfterV17Fits)
                if (m is not null && (string?)m["key"] == model)
                {
                    var arr = new System.Text.Json.Nodes.JsonArray();
                    foreach (var k in fit) arr.Add(k is null ? null : System.Text.Json.Nodes.JsonValue.Create(k));
                    m["fit"] = arr;
                }
        foreach (var m in root["shipModels"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (m is not null && AfterV17Jobs.Contains((string?)m["key"])) m.AsObject().Remove("jobs");
        // Phase 29: Upgrade-Pfade zu späten Modulen, Korsar gesperrt, Slotgrößen des Patrouillenboots, Stufe des Waffenwerks im Stand v17
        foreach (var m in root["modules"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (m is not null && m["upgrade"] is { } up && Late((string?)up["to"])) m.AsObject().Remove("upgrade");
        foreach (var c in root["shipClasses"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
        {
            if (c is null) continue;
            if ((string?)c["key"] == "raider") c["restricted"] = true;
            if ((string?)c["key"] == "miner_heavy" && c["slots"] is System.Text.Json.Nodes.JsonArray mh)
                foreach (var sl in mh) if (sl is not null && (string?)sl["type"] == "tool") sl["size"] = "S";   // Phase 29: Werkzeugslot M (Schneidrad)
            if ((string?)c["key"] == "patrol_craft" && c["slots"] is System.Text.Json.Nodes.JsonArray ps)
            {
                foreach (var sl in ps) if (sl is not null && (string?)sl["size"] == "M" && (string?)sl["type"] != "engine") sl["size"] = "S";
                while (ps.Count > 7) ps.RemoveAt(ps.Count - 1);   // Runde 12: Turmslot des Wächters kam nach v17
            }
        }
        foreach (var t in root["stationTypes"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
        {
            if (t is not null && (string?)t["key"] == "weapons_works" && t["moduleFactory"] is System.Text.Json.Nodes.JsonObject mf) mf["maxTier"] = 1;
            if (t?["moduleFactory"] is System.Text.Json.Nodes.JsonObject mf2) mf2.Remove("inputTarget");   // Runde 11: Zutatenziel 20 (v17: Vorgabe 10)
        }
        foreach (var t in root["stationTypes"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
        {
            if (t is null) continue;
            RemoveWhere(t["recipes"]?.AsArray(), r =>
                (r["in"]?.AsObject().Any(kv => Late(kv.Key)) ?? false) || (r["out"]?.AsObject().Any(kv => Late(kv.Key)) ?? false));
            if (t["stocks"] is System.Text.Json.Nodes.JsonObject stocks)
            {
                foreach (var key in stocks.Select(kv => kv.Key).Where(Late).ToList()) stocks.Remove(key);
                foreach (var (type, good) in AfterV17Stocks) if ((string?)t["key"] == type) stocks.Remove(good);
                // Runde 9: Werft-Regal der Kanisterräume (für den Tanker) im Stand v17
                if ((string?)t["key"] == "shipyard" && stocks.ContainsKey("canister_bay_s")) stocks["canister_bay_s"] = new System.Text.Json.Nodes.JsonArray(1, 3);
                // Runde 11: Platin der Modulwerke als eigener Eintrag (bleibt bei 10, während die übrigen Zutaten auf 20 steigen) — im Stand v17 kein Eintrag
                if ((string?)t["key"] is "drive_works" or "weapons_works" or "systems_works") stocks.Remove("platinum");
                // Runde 11: Werftregale starten voll — im Stand v17 begannen Reaktor/Triebwerk/Laser Mk1 mit 2 von 5 und die Laserkanone mit 2 von 4
                if ((string?)t["key"] == "shipyard")
                    foreach (var (good, amount, target) in new[] { ("reactor_mk1", 2, 5), ("chem_engine_s", 2, 5), ("mining_laser_1", 2, 5), ("weapon_laser_s", 2, 4),
                        // Runde 24: Werften am Start lieferfähig — im Stand v17 kleinere Startbestände
                        ("cargo_universal_60", 2, 5), ("cargo_universal_100", 2, 5), ("chem_engine_m", 1, 2), ("reactor_mk2", 1, 2), ("reactor_mk3", 0, 1),
                        // Runde 44: Schild/Panzerung starten mit 2 (ein Bollwerk ist am Start lieferbar) — im Stand v17 1 von 3
                        ("shield_mk1", 1, 3), ("armor_plating_s", 1, 3) })
                        if (stocks.ContainsKey(good)) stocks[good] = new System.Text.Json.Nodes.JsonArray(amount, target);
            }
            // Phase 25: Dienst „rearm“ kam nach v17
            if (t["services"] is System.Text.Json.Nodes.JsonArray svc)
            {
                RemoveWhere(svc, n => (string?)n == "rearm");
                if (AfterV17RepairTypes.Contains((string?)t["key"])) RemoveWhere(svc, n => (string?)n == "repair");   // Phase 26
                if ((string?)t["key"] == "office") RemoveWhere(svc, n => (string?)n == "hangar");   // Ausbau Punkt 9: Büro bekam den Hangar nach v17
            }
            if (t["stocks"] is System.Text.Json.Nodes.JsonObject st2 && st2.Count == 0) t.AsObject().Remove("stocks");
            t.AsObject().Remove("defense");   // Phase 28: Stationsverteidigung kam nach v17
            t.AsObject().Remove("size"); t.AsObject().Remove("radius");   // Phase 30: Größenklassen kamen nach v17
        }
        // Phase 30: Kleinstationen (Regierungsform outpost) und ihre Startexemplare gab es in v17 nicht; zwei Startstationen wurden für die Größen verschoben
        if (root["stationTypes"] is System.Text.Json.Nodes.JsonArray sts)
        {
            var small = sts.Where(t => t is not null && (string?)t["government"] == "outpost").Select(t => (string?)t!["key"]).ToHashSet();
            RemoveWhere(sts, t => small.Contains((string?)t["key"]));
            foreach (var sec in root["sectors"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
                if (sec?["stations"] is System.Text.Json.Nodes.JsonArray list)
                {
                    RemoveWhere(list, st => small.Contains((string?)st["type"]));
                    foreach (var st in list)
                    {
                        if (st is null) continue;
                        if ((int?)st["id"] == 32) st["pos"] = new System.Text.Json.Nodes.JsonArray(130, -25);
                        if ((int?)st["id"] == 13) st["pos"] = new System.Text.Json.Nodes.JsonArray(-60, -5);
                        if ((int?)st["id"] == 18) st["pos"] = new System.Text.Json.Nodes.JsonArray(5, 65);
                    }
                }
        }
        // Treibstoff im Großmaßstab: drei weitere Raffinerien (Gamma, Delta, Vesta), größere Raffinerie-Lager und halbierter Antriebsverbrauch kamen
        // nach v17 — im Stand v17 zwei Raffinerien mit Lager 60/100/100 und fuelUse 0,002/0,003/0,0018
        foreach (var sec in root["sectors"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (sec?["stations"] is System.Text.Json.Nodes.JsonArray list)
            {
                RemoveWhere(list, st => (int?)st["id"] is 82 or 83 or 84);
                foreach (var st in list)
                    if (st is not null && (int?)st["id"] is 25 or 26 && st["stock"] is System.Text.Json.Nodes.JsonObject rs)
                    {
                        rs["hydrogen"] = new System.Text.Json.Nodes.JsonArray(60, 60);
                        rs["energy"] = new System.Text.Json.Nodes.JsonArray(120, 100);
                        rs["propellant"] = new System.Text.Json.Nodes.JsonArray(100, 100);
                    }
            }
        // Gasernte und Nebel (nach v17): Gas aus den Schildkosten, Gasraffinerie-Typ und -Stationen, Nebel/Gasfelder der Sektoren, Gassammler-Gründer
        foreach (var m in root["modules"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (m?["cost"] is System.Text.Json.Nodes.JsonObject mc) foreach (var key in mc.Select(kv => kv.Key).Where(Late).ToList()) mc.Remove(key);
        RemoveWhere(root["stationTypes"]?.AsArray(), n => Late((string?)n["key"]));
        foreach (var sec in root["sectors"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
        {
            if (sec is not System.Text.Json.Nodes.JsonObject so) continue;
            so.Remove("nebula"); so.Remove("gasFields"); so.Remove("sun");
            RemoveWhere(so["stations"]?.AsArray(), st => Late((string?)st["type"]));
        }
        RemoveWhere(root["ships"]?.AsArray(), n => Late((string?)n["model"]));
        (root as System.Text.Json.Nodes.JsonObject)?.Remove("wormholes");   // Wurmlöcher
        foreach (var sm in root["shipModels"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray()) (sm as System.Text.Json.Nodes.JsonObject)?.Remove("slotArcs");   // Schwenkbereiche je Modell (die Klassen der Basis sind alt)
        if (root["rules"] is System.Text.Json.Nodes.JsonObject rr) { rr.Remove("maxCollectors"); rr.Remove("nebulaEffects"); rr.Remove("maxSalvagers"); rr.Remove("npcSalvage"); rr.Remove("derelictShips"); rr.Remove("derelictEventTicks"); rr.Remove("missionBreakdownChance"); rr.Remove("missionShipDeliveryChance"); rr.Remove("missileGuidance"); rr.Remove("shipHeat"); rr.Remove("heavyModules"); rr.Remove("suns"); rr.Remove("wormholes"); rr.Remove("pilotRanks"); rr.Remove("bars"); rr.Remove("barStationTypes"); rr.Remove("carriers"); foreach (var k in new[] { "shipVariants", "shipVariantChance", "shipVariantMaxSlots", "shipVariantTierSpan", "foundingSites", "playerPolice", "playerPoliceType", "playerPolicePerSector", "npcPassengers", "maxLiners", "maxTaxis", "passengerStationTypes", "passengerRate", "passengerPool", "passengerFareBase", "passengerFarePerTick", "passengerStationReserve", "passengerPayShare", "linesPerFaction", "lineMaxHops", "linerWaitTicks", "linerBoardShare", "taxiMaxTicks", "taxiMinWaiting", "passengerRansomPerPax", "linerLossRelation", "linerEscortRisk", "linerBuyCooldownTicks", "governmentMaintenanceLinked", "sectorTaxPaysAuthorities", "sectorTaxPoolDays", "governmentDiscountPerExtra", "governmentDiscountMax", "policePairedFactor", "governmentSaving", "savingUpkeepFactor", "savingInfluenceFactor", "savingSecurityFactor", "efficiencyCosts", "efficiencyUpkeepCut", "playerHqUpkeepFactor", "splitRange", "playerStationNoMint", "fixedMounts", "lineOfFire", "lineOfFireInward", "lineOfFireRim", "stationGiantGuns", "stationGiantFactor", "fleetAttackOnce", "playerTributeOnlyIfAiAhead", "playerWarMoneyShare", "playerWarMoneyCap", "gateBrokeNoEvasion", "bountyReachableTargets", "playerModuleShelfFactor", "yardLargeModuleTarget", "yardLargeModuleKeys", "influenceFullStations", "influenceExtraFactor", "playerContestReaction", "playerContestLockLevel", "playerContestReactTicks", "playerContestCounterTypes", "playerContestCounterMax", "playerFleetLevyShare", "playerFleetLevyTicks", "donations", "donationPer1000", "donationDailyCap", "donationMaxRelation", "missionLowStandingExtraChance", "playerAllianceMinRelation", "shipyardCapacityWarning", "playerSectorTaxes", "playerSectorTaxShare", "playerUpkeepPriority", "playerUpkeepReserveTicks", "playerUpkeepWarnDays", "playerStandingFloor", "playerStandingRecoveryPerDay", "playerStandingSoftReasons", "playerSeatContested", "fleetSupply", "playerMinerFuelCost", "playerTankReserve", "playerWaitForSupplier", "idleShelfKeepLargeYard", "idleShelfKeepKeys", "playerStationFunding", "playerStationFundPerDay", "playerStationAmmoTarget", "playerStationMissileTarget", "capitalOrders", "capitalModels", "capitalPriceFactor", "maxCapitalShipsPerFaction", "capitalOrderCooldownTicks", "capitalOrderExpiryTicks", "capitalAssemblyTicks", "capitalThreat", "capitalRichFactor", "capitalKeepInPeace", "playerGovernmentMaintenanceShare", "playerFuelPriority", "playerFuelDebtLimit", "playerStrandedWaitTicks", "warBrokeTicks", "warBrokeMaxTicks", "siegeMuster", "siegeMusterShare", "siegeMusterTicks", "siegeMusterMargin", "banditSeatFalls", "banditSeatCostFactor", "banditSeatRebuildTicks", "capitalCooldownFromLoss", "supplyAllGoods", "ownStationsAlwaysTrade", "playerContestLossPerDay", "playerTransitRight", "playerStationAlarm", "playerAlarmJumps", "fleetCapacityHonest", "seatRelocationStrict", "seatRelocationCooldownTicks", "seatRelocationFirstShare", "annexDefeated", "annexBaseCost", "annexStationShare", "hqConvert", "hqConvertCostShare", "musterDuringPlayerSiege", "warProgressHoldsWeariness", "warProgressTicks", "warProgressMaxTicks", "playerRewarCooldownTicks", "superpowerGoal", "stationBuyOffers", "stationBuyFactor", "stationBuyMinRelation", "warshipsRespectLocks", "annexWithForeignSeat", "playerBuildBanditSectors", "revengeWars", "revengeWarWarWeight", "revengeWarInfluenceWeight", "revengeWarMinGrievance", "revengeWarStrengthRatio", "revengeWarCooldownTicks", "followGiveUp", "followGiveUpTries", "seatStableTicks", "revengeDuringPlayerWar", "revengeMaxPlayerWars", "revengeCountsAllies", "revengeAnnexGrievance", "revengeMinTicks", "revengeTributeFactor", "revengeTributeWalletShare", "playerFiscalBrake", "playerFiscalBrakeFrom", "playerFiscalBrakeTo", "buildSkipUnprofitableType", "buildSkipUnprofitableShare", "buildSkipUnprofitableMin", "playerStationsNoInvest", "traderFund", "traderFundMax", "traderFundFloorShare", "playerFiscalRelative", "playerFiscalRelFrom", "playerFiscalRelTo", "revengeNeedsFleet", "officesInPlayerSectors", "officeExpelRelationLoss", "officeExpelBanTicks", "officeRentPerDay", "aiAnnex", "aiAnnexGraceTicks", "aiAnnexWarMemoryTicks", "aiAnnexPriceFactor", "coalition", "coalitionFormShare", "coalitionBreakShare", "coalitionMinSectors", "coalitionMinMembers", "coalitionCooldownTicks", "coalitionRelationLoss", "coalitionDeclareDelayTicks", "coalitionWarCooldownTicks", "coalitionStrengthRatio", "coalitionMinWarTicks", "coalitionMaxPlayerWars", "aiFleetScaling", "aiFleetStrengthPerWarship", "aiFleetMaxWarships", "aiFleetStrengthPerCapital", "aiFleetMaxCapital", "aiFleetCapitalCooldownTicks", "guardsSideAware", "revengeChecksWar", "playerSectorHoldTicks", "playerSectorHoldMargin", "policeNoCapital", "playerSectorFollowsShip", "playerContestLockMaxRelation", "coalitionNeedsGrowth", "coalitionStaleWars", "playerAnnexPriority", "playerAnnexPriorityTicks", "yardRescue", "yardRescueTicks", "yardRescueCashShare", "traderFundPlayerYards", "playerStationOperating", "playerStationOperatingShare", "playerStationOperatingPerDay", "playerFiscalSmooth", "playerFiscalFollowPerDay", "coalitionGrowthPerCoalition", "annexTreaty", "treatyMaxSectors", "treatyMinRelation", "treatyStrengthRatio", "treatyGovernmentShare", "treatyGrievanceShare", "playerEconomyInfluenceFactor", "banditPunitiveExpedition", "yardKeepConstructionKeys", "yardKeepConstructionTarget", "traderFundGrants", "traderGrantMedian", "traderGrantPerDay", "endgameYardModuleTarget", "prestigeCosts", "prestigeInfluence", "prestigeSecurity", "prestigeHoldMargin", "researchBuyFactor", "researchBuyPoints", "stationUpgradeCosts", "stationUpgradeProduction", "treatyAtDonationCap", "treatyMaxSectorsP", "treatyExtraSectorPrice", "treatySectorStrength", "treatyStationStrength", "treatyStrengthRatioP", "playerEconomyInfluenceGraded", "playerEconomyInfluenceFactorP", "playerContestCounterCooldown", "playerContestCounterTotal", "traderGrantMedianP", "traderGrantPerDayP", "traderGrantTarget", "traderGrantRescueBelow", "annexKeepsAuthorities", "stationUpgradeProductionP", "stationUpgradeHullShare", "coalitionBreakTicks", "traderGrantFirms", "banditPunitiveStations", "stationUpgradeCostsQ", "treatyCoalitionGraceTicks", "treatyMaxSectorsQ", "coalitionGrowthTheirWars", "annexAuthorityAlways", "economyInfluenceKeepsOwned", "stationUpgradeHonest", "stationUpgradePausedLimit", "stationUpgradeStarvedLimit", "stationUpgradeMaintenanceCut", "traderFundMineFloorShare", "traderFundMineNeedsWork", "coalitionSparesFriends", "banditNoTaxWithoutSeat", "researchEffects", "researchEffectCap", "aiJumpDrives", "aiJumpMinSaveTicks", "jumpMapNeighbours", "researchExpansion", "researchEarlyAccess", "researchEarlyAccessShare", "researchEarlyAccessTicks", "researchRegression", "researchRegressionShare", "combatManeuvers", "strafeRuns", "simpleCombat", "simpleCombatWarningTicks", "combatUntilDecided", "armorMaxShare", "escortClearance", "escortClearGap", "hideoutGap", "stationSpread", "stationGapFactor", "startStationGap", "hideoutOuterShare", "missileLaunchStraight", "missileStraightMeters", "missileTurnMeters", "lawfulTargets", "encounterMotion", "encounterWeaveChance", "encounterWeaveShares", "encounterWeaveTicks", "encounterBreathShare", "encounterBreathTicks", "encounterBreathSpeedShare", "encounterBackShare", "encounterStrafePassShare", "encounterStrafeMinLengths", "encounterStrafeCycleTicks", "encounterStrafeRunShare", "encounterStartFactor", "encounterStartRangeShare", "encounterSlotStaggerTicks", "modelSlotArcs", "rangeScaleV2", "hitCurveV2", "hitCurveFalloff", "hitCurveAccuracyScale", "hitCurveLateralK", "energyMinHitChance", "roleDistances", "roleDistanceShares", "roleDistanceByClass", "roleDistanceMinLengths", "roleDistanceMaxShare", "retreatChance", "towFleet", "towCarry", "towCargoMass", "towSalvageShare", "missionTowChance", "missionTowBaseReward", "missionTowRewardPerMinute", "sizeTurnRates", "sizeTurnDeg", "thrustByMass", "accelPerThrustRatio", "accelMin", "accelMax", "brakeFactor", "turretTracking", "turretTurnRateS", "turretTurnRateM", "turretTurnRateL", "turretTurnRateXL", "turretAimToleranceDegrees", "launcherArcDegrees", "turretLineAlignDegrees", "towing", "towRopeRest", "towBreakFactor", "towTie", "towMinSpeedShare", "towReelSpeed", "towTheftFine", "combatStalemateTicks", "combatDecidedMaxTicks", "shipDamageFactor", "missileSpeedFactor", "heavyShipDamageFactor", "strafeHeavyMass", "strafePassShare", "strafeExtendShare", "strafeTurnSpeedShare", "factionDefendsStations", "stationRadiusScale", "smallStationRadiusScale", "shipSizeScales", "sunRadiusScale", "sunLethal", "sunHullPerSecond", "sunHeatMax", "playerShipOrders", "playerOrderAssemblyTicks", "playerOrderDepositShare", "playerOrderCancelFeeShare", "playerOrderMax", "playerOrderMaxXl", "playerOrderReminderTicks", "shipDealers", "dealerMarkup", "dealerDepositShare", "dealerCashReserveShare", "dealerFerryLootShare", "dealerShelfKeepShare", "tankerRescue", "tankerRescueModel", "tankerStationTypes", "tankerRespawnTicks", "tankerRateS", "tankerRateM", "tankerRateL", "tankerRateXl", "tankerTransferRange", "tankerStillSpeed", "tankerWaitTicks", "tankerPriceFactor", "tankerCallFee", "tankerPriceCap", "tankerNotrufFallback", "tankerFleetAutoCall", "siteNoDock", "siteHandoverRange", "combatDynamics", "dynSpeedShare", "dynManeuvers", "dynCrossSpeedHits", "dynRunMaxSize", "dynRunMaxDistance", "dynPassShare", "dynPassGapLengths", "dynLeadSeconds", "dynAttackMaxTicks", "dynBreakAngle", "dynExtendShare", "dynExtendSeconds", "dynBreakMaxTicks", "dynTurnSpeedShare", "dynTurnDoneDeg", "dynJinkChance", "dynJinkDeg", "dynJinkTicks", "dynWithdrawHull", "dynWithdrawShield", "dynRecoverShield", "dynWithdrawMaxTicks", "dynGlideShare", "dynGlideSpeedShare", "dynGlideBand", "dynGlideRadialShare", "dynJinkRangeShare", "dynHeadOnSideTicks", "dynGlideWeaveTicks", "dynPursuitBoost", "fleeHoldTicks", "fleeDistanceFactor", "policeHunt", "policeHuntMinLevel", "policeHuntStrengthRatio", "policeHuntMusterHops", "policeHuntRetreatRatio", "bountyShelteredAtDeadline", "crippledWorkerRepair", "gunTimersPerTick", "rejoinSuspends" }) rr.Remove(k); if ((int?)rr["maxStations"] == 79) rr["maxStations"] = 78; if ((int?)rr["maxStations"] == 73) rr["maxStations"] = 69; }
        // Ausbau Punkt 7: neue Forschungsprojekte (Rezepte, Boni) gab es im Stand v17 nicht
        RemoveWhere(root["research"]?.AsArray(), n => Array.IndexOf(Content.ResearchExpansionContent.Projects, (string?)n["key"]) >= 0);
        // Sprungsektoren ohne Tore (nach v17): Sektoren, die kein Tor erreicht, gab es im Stand v17 nicht
        if (root["sectors"] is System.Text.Json.Nodes.JsonArray secs && root["gates"] is System.Text.Json.Nodes.JsonArray gl)
        {
            var linked = new HashSet<int>();
            foreach (var l in gl) { if ((int?)l?["a"]?["sector"] is { } x) linked.Add(x); if ((int?)l?["b"]?["sector"] is { } y) linked.Add(y); }
            RemoveWhere(secs, n => (int?)n["id"] is { } id && !linked.Contains(id));
        }
        // Erzmix nach v17: Metallasteroid 4,0 Eisen / 1,0 Titan und 65 Schürfer — im Stand v17 3,5 / 1,5 und 55
        foreach (var a in root["asteroidClasses"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if ((string?)a?["key"] == "metal_rock" && a?["yields"] is System.Text.Json.Nodes.JsonObject ay && (float?)ay["iron_ore"] == 4.0f) { ay["iron_ore"] = 3.5; ay["titanium_ore"] = 1.5; }
        if (root["rules"] is System.Text.Json.Nodes.JsonObject rm && (int?)rm["maxMiners"] == 65) rm["maxMiners"] = 55;
        foreach (var m in root["modules"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
            if (m?["stats"] is System.Text.Json.Nodes.JsonObject fs && fs["fuelUse"] is not null)
                switch ((string?)m["key"])
                {
                    case "chem_engine_s": fs["fuelUse"] = 0.002; break;
                    case "chem_engine_m": fs["fuelUse"] = 0.003; break;
                    case "chem_engine_s_mk2": fs["fuelUse"] = 0.0018; break;
                }
        return root.ToJsonString();
    });

    /// <summary>Standardwelt im Stand v17 für die Migrationskette (<see cref="AfterV17Keys"/>).</summary>
    static string MigrationBaseJson() => MigrationBase.Value;

    public static string Write(Universe u, DateTimeOffset now) =>
        JsonSerializer.Serialize(UniverseSerializer.ToSave(u, now), Options);

    public static (Universe Universe, DateTimeOffset SavedAt) Read(string json)
    {
        SaveGame save;
        try { save = JsonSerializer.Deserialize<SaveGame>(json, Options) ?? throw new SaveFormatException("Leerer Spielstand"); }
        catch (JsonException e) { throw new SaveFormatException("Spielstand ist beschädigt: " + e.Message, e); }

        if (save.Version > SaveGame.CurrentVersion)
            throw new SaveFormatException($"Spielstand stammt aus einer neueren Version ({save.Version} > {SaveGame.CurrentVersion})");
        int loadedVersion = save.Version;
        save = Migrate(save);

        try
        {
            var u = UniverseSerializer.FromSave(save);
            // Phase 10: Stände vor v13 kennen Einfluss und Kontrollstufe nicht — wie beim Weltaufbau einmal berechnen
            // Phase 11: Stände vor v14 kennen die Lagekarte nicht — Sicherheit und Verkehr einmal messen (vor der Sektorkontrolle, Patrouillenabdeckung)
            if (loadedVersion < 14 && u.Sectors.Values.All(x => x.Security == 0f && x.Traffic == 0f && x.Threat == 0f)) Simulation.ThreatMap.Initialize(u);
            // Phase 12: Stände vor v15 kennen keinen Liegeplatz — wie beim Weltaufbau aus der Position bestimmen
            if (loadedVersion < 15)
                foreach (var ship in u.Ships.Values.Where(x => x.Transit is null && x.Id != u.PlayerShip).OrderBy(x => x.Id.Value)) ship.DockedAt = u.StationAt(ship.Sector, ship.Position);
            if (loadedVersion < 13)
            {
                foreach (var sector in u.Sectors.Values.OrderBy(x => x.Id.Value)) Simulation.SectorControl.Update(u, sector);
                Simulation.GateAccess.SyncRestricted(u);
            }
            var savedAt = DateTimeOffset.TryParse(save.SavedAtUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t : DateTimeOffset.UtcNow;
            return (u, savedAt);
        }
        catch (Exception e) when (e is KeyNotFoundException or ArgumentException or FormatException or InvalidOperationException or WorldFormatException)
        {
            throw new SaveFormatException("Spielstand ist inkonsistent: " + e.Message, e);
        }
    }

    /// <summary>
    /// v1 → v2: Der Erzvorrat lag im Rohstofffeld, Asteroiden waren reine Hindernisse. Jetzt trägt jeder Gürtel-Asteroid
    /// seinen Anteil des alten Feldvorrats; Asteroiden außerhalb jedes Gürtels bleiben erzlose Hindernisse.
    /// </summary>
    static void MigrateV1ToV2(SaveGame s)
    {
        int nextId = Math.Max(1, s.NextAsteroidId);
        foreach (var sector in s.Sectors)
        {
            var legacy = sector.Asteroids ?? new List<Obstacle>();
            int FieldOf(Obstacle o)
            {
                int best = -1; float bestD = Mining.MiningRules.BeltRadius;
                for (int i = 0; i < sector.Fields.Count; i++)
                {
                    float d = Vec2.Distance(o.Position, sector.Fields[i].Pos);
                    if (d <= bestD) { bestD = d; best = i; }
                }
                return best;
            }
            var belongs = legacy.Select(FieldOf).ToList();
            for (int i = 0; i < legacy.Count; i++)
            {
                var o = legacy[i];
                int f = belongs[i];
                float ore = 0f; int good = 0;
                if (f >= 0)
                {
                    int n = belongs.Count(x => x == f);
                    ore = sector.Fields[f].Amount / Math.Max(1, n);
                    good = sector.Fields[f].Good;
                }
                sector.Rocks.Add(new AsteroidSave
                {
                    Id = nextId++, Pos = o.Position, BaseRadius = o.Radius, Good = good,
                    Ore = ore, MaxOre = Math.Max(ore, f >= 0 ? Asteroid.OrePerArea * o.Radius * o.Radius : 0f),
                });
            }
            sector.Asteroids = null;
            foreach (var field in sector.Fields)
            {
                field.TargetAsteroids = Math.Max(field.TargetAsteroids, 8);
                field.Amount = field.RegenPerTick = field.Capacity = 0f;
            }
        }
        s.NextAsteroidId = nextId;
        s.Version = 2;
    }

    /// <summary>
    /// v2 → v3: Felder und Asteroiden trugen eine einzelne Erzsorte (<c>Good</c>); jetzt gehören sie zu einer Asteroidenklasse mit
    /// Erzmischung. Jede alte Sorte wird zu einer Klasse "legacy_&lt;id&gt;" mit genau dieser Sorte. Bergbauaufträge verweisen statt auf die
    /// Ware auf den Feldindex.
    /// </summary>
    static void MigrateV2ToV3(SaveGame s)
    {
        var classes = new Dictionary<int, string>();
        string ClassFor(int good)
        {
            if (good <= 0) return "";
            if (!classes.TryGetValue(good, out var key))
            {
                key = "legacy_" + good;
                classes[good] = key;
                var name = s.Goods.FirstOrDefault(g => g.Id == good)?.Name ?? ("Ware " + good);
                s.AsteroidClasses.Add(new AsteroidClassSave
                {
                    Key = key, Name = name + "-Asteroid",
                    Yields = new List<YieldSave> { new() { Good = good, Weight = 1f } },
                });
            }
            return key;
        }

        var sectorFields = new Dictionary<int, List<FieldSave>>();
        foreach (var sector in s.Sectors)
        {
            foreach (var f in sector.Fields) { f.Class = ClassFor(f.Good); f.Good = 0; }
            foreach (var r in sector.Rocks) { r.Class = ClassFor(r.Good); r.Good = 0; }
            sectorFields[sector.Id] = sector.Fields;
        }
        foreach (var ship in s.Ships)
        {
            if (ship.Order is not { Kind: "mine" } order) continue;
            // Alt: B = Warenid. Neu: B = Index des Feldes dieser Ware im Sektor
            string key = ClassFor(order.B);
            var fields = sectorFields.GetValueOrDefault(order.A) ?? new List<FieldSave>();
            int idx = fields.FindIndex(f => f.Class == key);
            if (idx < 0) { ship.Order = null; ship.MinePhase = "Idle"; ship.Cargo.Clear(); continue; }
            order.B = idx;
        }
        s.Version = 3;
    }

    /// <summary>
    /// v3 → v4: Schiffe bekommen <c>ModelKey</c> (Einheitsmodell nach Rolle und Laderaum, dieselbe Zuordnung wie
    /// <c>WorldBuilder.UnitModelFor</c>: trader/100 → unit_trader_100, trader/60 → unit_trader_60,
    /// miner/100 → unit_miner_100, miner/60 → unit_miner_60, player → unit_miner_100 (Phase 29; früher unit_player mit denselben Werten), sonst "" ohne Slots).
    /// Slots/Fit setzt die Migration nicht; sie werden beim Laden aus dem Modell gefüllt. Da v3-Saves die
    /// Slot-Content-Sektionen nicht kennen, reicht die Migration die Default-Welt-Registry nach (v4-Saves
    /// speichern die Sektionen selbst wie die übrigen Content-Sektionen).
    /// </summary>
    static void MigrateV3ToV4(SaveGame s)
    {
        foreach (var ship in s.Ships)
        {
            var role = Enum.TryParse<ShipRole>(ship.Role, ignoreCase: true, out var r) ? r : (ShipRole)(-1);
            ship.ModelKey = WorldBuilder.UnitModelFor(role, ship.CargoCapacity);
        }
        if (s.ShipModels.Count == 0 && s.Ships.Any(sh => !string.IsNullOrEmpty(sh.ModelKey)))
        {
            var def = WorldBuilder.Parse(MigrationBaseJson());
            var content = new Universe();
            // Waren mitladen, damit WriteSlotContent die Treibstoff-GoodIds der Module als Schlüssel schreiben kann
            for (int i = 0; i < def.Goods.Count; i++)
            {
                var g = def.Goods[i];
                content.Goods[new GoodId(i + 1)] = new Good { Id = new GoodId(i + 1), Key = g.Key, Name = g.Name, Color = g.Color, BasePrice = g.BasePrice, VolumePerUnit = g.Volume };
            }
            WorldBuilder.LoadSlotContent(content, def);
            UniverseSerializer.WriteSlotContent(content, s);
        }
        s.Version = 4;
    }

    /// <summary>
    /// v4 → v5: Schiffe bekommen <c>Fuel</c> — Schiffe mit Modell einen vollen Tank ihres ersten zulässigen Treibstoffs
    /// (in der Default-Welt propellant), Schiffe ohne Modell bleiben leer. Die Content-Sektionen des Save sind v4-Stand:
    /// Die neue Ware <c>propellant</c> wird ans Ende der Warenliste angehängt (GoodId = Index+1, bestehende Ids verschieben
    /// sich nicht; die Ware hat noch keinen Erzeuger/Markt — Stationen und ihre Märkte bleiben unberührt, Phase 4b), und
    /// die geänderten Slot-Content-Einträge (Module mit <c>fuel</c>, Klassen mit <c>baseFuel</c>) werden per Upsert nach
    /// Schlüssel aus der Default-Welt nachgereicht, wie MigrateV3ToV4 die Slot-Registry nachgereicht hat; eigene Einträge
    /// des Save, die die Default-Welt nicht kennt, bleiben erhalten.
    /// </summary>
    static void MigrateV4ToV5(SaveGame s)
    {
        var def = WorldBuilder.Parse(MigrationBaseJson());

        // 1) Ware propellant ans Ende der Warenliste anhängen (GoodIds der bestehenden Waren bleiben stabil)
        int propId = s.Goods.FirstOrDefault(g => g.Key == "propellant")?.Id ?? 0;
        var propDef = def.Goods.FirstOrDefault(g => g.Key == "propellant");
        if (propId == 0 && propDef is not null)
        {
            propId = s.Goods.Count + 1;
            s.Goods.Add(new GoodSave
            {
                Id = propId, Key = propDef.Key, Name = propDef.Name, Color = propDef.Color,
                BasePrice = propDef.BasePrice, Volume = propDef.Volume, Form = propDef.Form,
            });
        }

        // 2) Geänderte Module/Klassen (fuel, baseFuel) aus der Default-Welt nachreichen; Slotarten/Modelle haben keine neuen Felder
        foreach (var md in def.Modules)
        {
            var converted = new ModuleSave
            {
                Key = md.Key, Slot = md.Slot, Size = md.Size, Tier = md.Tier, Grants = new List<string>(md.Grants),
                Stats = new Dictionary<string, float>(md.Stats), PowerDraw = md.PowerDraw, PeakDraw = md.PeakDraw,
                Mass = md.Mass, Upkeep = md.Upkeep, Holds = md.Holds ?? "any", Cost = new Dictionary<string, float>(md.Cost),
                Fuel = md.Fuel.Select(f => new FuelSave { Good = f.Good, Efficiency = f.Efficiency }).ToList(),
            };
            int i = s.Modules.FindIndex(m => m.Key == md.Key);
            if (i < 0) s.Modules.Add(converted); else s.Modules[i] = converted;
        }
        foreach (var cd in def.ShipClasses)
        {
            var converted = new ShipClassSave
            {
                Key = cd.Key, Name = cd.Name, Size = cd.Size, BaseHull = cd.BaseHull, BaseMass = cd.BaseMass, BaseFuel = cd.BaseFuel,
                Slots = cd.Slots.Select(sl => new ShipSlotSave { Type = sl.Type, Size = sl.Size, Facing = sl.Facing, Arc = sl.Arc }).ToList(),
            };
            int i = s.ShipClasses.FindIndex(c => c.Key == cd.Key);
            if (i < 0) s.ShipClasses.Add(converted); else s.ShipClasses[i] = converted;
        }

        // 3) Schiffe mit Modell: voller Tank des ersten zulässigen Treibstoffs (Kapazität = baseFuel der Klasse + fuelCapacity der Fit-Module)
        // (alte Spielstände haben Waren ohne Schlüssel — doppelte/leere Schlüssel überspringen)
        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);
        foreach (var ship in s.Ships)
        {
            ship.Fuel ??= new Dictionary<int, float>();
            if (ship.ModelKey is not { Length: > 0 } mk) continue;   // Schiff ohne Modell: leer
            var model = s.ShipModels.FirstOrDefault(m => m.Key == mk);
            var cls = model is null ? null : s.ShipClasses.FirstOrDefault(c => c.Key == model.Class);
            if (model is null || cls is null) continue;
            float cap = cls.BaseFuel;
            string? firstFuel = null;
            foreach (var fk in model.Fit)
            {
                var m = fk is null ? null : s.Modules.FirstOrDefault(x => x.Key == fk);
                if (m is null) continue;
                if (m.Stats.TryGetValue("fuelCapacity", out var fc)) cap += fc;
                if (firstFuel is null && m.Fuel.Count > 0) firstFuel = m.Fuel[0].Good;   // erster zulässiger Treibstoff im Fit
            }
            if (firstFuel is not null && cap > 0f && goodIdByKey.TryGetValue(firstFuel, out var fid))
                ship.Fuel[fid] = cap;
        }

        // 4) Treibstoffraffinerien nachreichen: Welten vor Phase 4 haben keine Treibstoffquelle, die KI-Flotte bliebe sonst
        //    nach dem ersten Tank liegen. Stationstyp und die Raffinerien der Default-Welt werden ergänzt, wo der Sektor existiert
        //    und noch keine Raffinerie steht; Hindernis-Asteroiden am Bauplatz werden entfernt.
        var refType = def.StationTypes.FirstOrDefault(t => t.Key == "fuel_refinery");
        //    Sehr alte Welten kennen Wasserstoff/Energie nicht als Schlüssel: dort bleibt nur die Rezeptur ohne Eingänge (Gasförderung).
        var usable = refType?.Recipes.Where(r => r.In.Keys.Concat(r.Out.Keys).All(goodIdByKey.ContainsKey)).ToList();
        if (refType is not null && usable is { Count: > 0 })
        {
            List<RecipeSave> Recipes() => usable.Select(r => new RecipeSave
            {
                Ticks = r.Ticks,
                In = r.In.ToDictionary(kv => goodIdByKey[kv.Key], kv => kv.Value),
                Out = r.Out.ToDictionary(kv => goodIdByKey[kv.Key], kv => kv.Value),
            }).ToList();
            if (s.StationTypes.All(t => t.Key != refType.Key))
                s.StationTypes.Add(new StationTypeSave
                {
                    Key = refType.Key, Name = refType.Name, BuildCost = refType.BuildCost, Upkeep = refType.Upkeep, Income = refType.Income,
                    Recipes = Recipes(), Services = new List<string>(refType.Services),
                });
            AddDefaultStations(s, def, refType.Key, Recipes, null, goodIdByKey);
        }
        s.Version = 5;
    }

    /// <summary>
    /// Ergänzt die Stationen eines Typs aus der Default-Welt (Migrationen v4→v5 Raffinerien, v5→v6 Modulfabriken): je Default-Sektor,
    /// der im Save existiert und noch keine Station dieses Typs hat; Bauplatz der Default-Welt, sonst gespiegelte Ausweichplätze frei von
    /// Stationen, Gates und Gürtelzentren. Markt: Rezeptwaren 50/100, dann die Lagerposten des Typs, dann der Stationsbestand der
    /// Default-Welt; Preise = Basispreis. Hindernis-Asteroiden am Bauplatz werden entfernt.
    /// </summary>
    static void AddDefaultStations(SaveGame s, WorldDef def, string typeKey, Func<List<RecipeSave>> recipes, List<StationStockSave>? stocks, Dictionary<string, int> goodIdByKey, string? ownerKey = null)
    {
        foreach (var sd in def.Sectors)
        {
            var sector = s.Sectors.FirstOrDefault(x => x.Id == sd.Id);
            if (sector is null) continue;
            if (s.Stations.Any(st => st.Sector == sd.Id && st.Type == typeKey)) continue;
            // Phase 21: optional nur die Default-Stationen eines Akteurs (zwei Piratengruppen mit je eigenem Versteck)
            foreach (var std in sd.Stations.Where(x => x.Type == typeKey && (ownerKey is null || x.Owner == ownerKey)))
            {
                // Bauplatz der Default-Welt, sonst gespiegelte Ausweichplätze: frei von Stationen, Gates und Gürtelzentren
                var p0 = new Vec2(std.Pos[0], std.Pos[1]);
                Vec2? free = null;
                foreach (var c in new[] { p0, new Vec2(-p0.X, p0.Y), new Vec2(p0.X, -p0.Y), new Vec2(-p0.X, -p0.Y), new Vec2(p0.Y, p0.X), new Vec2(-p0.Y, -p0.X) })
                {
                    if (s.Stations.Any(st => st.Sector == sd.Id && Vec2.Distance(st.Pos, c) < 50f)) continue;
                    if (s.Gates.Any(g => g.Sector == sd.Id && Vec2.Distance(g.Pos, c) < 50f)) continue;
                    if (sector.Fields.Any(f => Vec2.Distance(f.Pos, c) < 60f)) continue;
                    free = c; break;
                }
                if (free is not { } pos) continue;   // kein Platz
                int id = s.Stations.Any(st => st.Id == std.Id) ? Math.Max(s.NextStationId, s.Stations.Max(st => st.Id) + 1) : std.Id;
                var save = new StationSave
                {
                    Id = id, Type = typeKey, Name = std.Name, Sector = sd.Id, Owner = sector.Owner, Pos = pos,
                    Credits = std.Credits, Essential = std.Essential, BelowLimitSince = -1, Recipes = recipes(),
                };
                foreach (var rc in save.Recipes)
                    foreach (var g in rc.In.Keys.Concat(rc.Out.Keys))
                        save.Market.TryAdd(g, new StockSave { Amount = 50f, Target = 100f });
                if (stocks is not null)
                    foreach (var x in stocks) save.Market[x.Good] = new StockSave { Amount = x.Amount, Target = x.Target };
                foreach (var (key, v) in std.Stock)
                    if (goodIdByKey.TryGetValue(key, out var gid) && v.Length >= 2)
                        save.Market[gid] = new StockSave { Amount = v[0], Target = v[1] };
                foreach (var (gid, e) in save.Market)
                    e.Price = s.Goods.First(g => g.Id == gid).BasePrice;
                s.Stations.Add(save);
                sector.Stations.Add(id);
                if (id >= s.NextStationId) s.NextStationId = id + 1;
                sector.Rocks.RemoveAll(a => Vec2.Distance(a.Pos, pos) < a.BaseRadius + 30f);
            }
        }
    }

    /// <summary>
    /// v5 → v6 (Phase 5a): Module sind Waren, drei Modulfabriken, Bausatzstufen. Alle Schritte arbeiten nach Schlüssel und hängen nur an,
    /// damit bestehende GoodIds nicht verschoben werden:
    /// 1) Ware ship_kit heißt jetzt ship_kit_light (gleiche Id), Regel ShipKitGoodKey ebenso.
    /// 2) ship_kit_medium und ship_kit_heavy werden ans Ende der Warenliste angehängt.
    /// 3) Slot-Content (Slotarten mit Farbe, Module mit Namen und die neuen Mk1-Module, Klassen mit Bausatz) per Upsert nach Schlüssel aus der Default-Welt.
    /// 4) Je Modul ohne Ware wird eine Modul-Ware angehängt (nach Modulschlüssel; Preis = Σ cost × Basispreis × ModuleMarkup).
    /// 5) Stationstypen der Default-Welt: fehlende Modulfabrik-Typen werden ergänzt; bei vorhandenen Typen werden fehlende Rezepte
    ///    (nach Ausgangswaren, z. B. die Bausatzstufen der Werft) und die Lagerposten (stocks) an Typ und bestehenden Stationen nachgetragen.
    /// 6) Die Modulfabriken der Default-Welt werden gesetzt, wo der Sektor existiert (wie die Raffinerien in v4→v5).
    /// Sehr alte Welten ohne Warenschlüssel bekommen nur, was sich auflösen lässt.
    /// </summary>
    static void MigrateV5ToV6(SaveGame s)
    {
        var def = WorldBuilder.Parse(MigrationBaseJson());
        var dw = WorldBuilder.Build(def);   // Default-Welt mit Modul-Waren und ausgeklappten Modulfabrik-Rezepten

        // 1) ship_kit → ship_kit_light (Id bleibt)
        var lightDef = def.Goods.First(g => g.Key == "ship_kit_light");
        var oldKit = s.Goods.FirstOrDefault(g => g.Key == "ship_kit");
        if (oldKit is not null && s.Goods.All(g => g.Key != lightDef.Key)) { oldKit.Key = lightDef.Key; oldKit.Name = lightDef.Name; }
        if (s.Rules.ShipKitGoodKey == "ship_kit") s.Rules.ShipKitGoodKey = lightDef.Key;

        // 2) neue Bausatzstufen anhängen
        foreach (var key in new[] { "ship_kit_medium", "ship_kit_heavy" })
        {
            var gd = def.Goods.FirstOrDefault(g => g.Key == key);
            if (gd is null || s.Goods.Any(g => g.Key == key)) continue;
            s.Goods.Add(new GoodSave { Id = NextGoodId(s), Key = gd.Key, Name = gd.Name, Color = gd.Color, BasePrice = gd.BasePrice, Volume = gd.Volume, Form = gd.Form });
        }

        // 3) Slot-Content per Upsert nach Schlüssel (eigene Einträge des Save bleiben)
        var content = new SaveGame();
        UniverseSerializer.WriteSlotContent(dw, content);
        foreach (var t in content.SlotTypes) Upsert(s.SlotTypes, t, x => x.Key);
        foreach (var m in content.Modules) Upsert(s.Modules, m, x => x.Key);
        foreach (var c in content.ShipClasses) Upsert(s.ShipClasses, c, x => x.Key);
        foreach (var m in content.ShipModels) if (s.ShipModels.All(x => x.Key != m.Key)) s.ShipModels.Add(m);

        // 4) Modul-Waren anhängen (feste Reihenfolge nach Modulschlüssel)
        float? PriceOf(string key) => s.Goods.FirstOrDefault(g => g.Key == key)?.BasePrice ?? def.Goods.FirstOrDefault(g => g.Key == key)?.BasePrice;
        foreach (var m in ModuleGoods.InGoodOrder(s.Modules, m => m.Key))
        {
            if (s.Goods.Any(g => g.Key == m.Key)) continue;
            s.Goods.Add(new GoodSave
            {
                Id = NextGoodId(s), Key = m.Key, Name = m.Name ?? m.Key,
                Color = s.SlotTypes.FirstOrDefault(t => t.Key == m.Slot)?.Color ?? ModuleGoods.DefaultColor,
                BasePrice = ModuleGoods.BasePrice(m.Cost, PriceOf, s.Rules.ModuleMarkup), Volume = ModuleGoods.Volume(m.Mass), Form = "solid",
            });
        }

        // 5) Stationstypen: Default-Ids → Schlüssel → Save-Ids
        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);
        int? Map(GoodId dg) => goodIdByKey.TryGetValue(dw.Goods[dg].Key, out var id) ? id : null;
        RecipeSave? ConvertRecipe(Recipe r)
        {
            var rs = new RecipeSave { Ticks = r.TicksPerCycle };
            foreach (var (g, v) in r.Inputs) { if (Map(g) is not { } id) return null; rs.In[id] = v; }
            foreach (var (g, v) in r.Outputs) { if (Map(g) is not { } id) return null; rs.Out[id] = v; }
            return rs;
        }
        List<StationStockSave> ConvertStocks(StationType t) =>
            t.Stocks.Where(x => Map(x.Good) is not null).Select(x => new StationStockSave { Good = Map(x.Good)!.Value, Amount = x.Amount, Target = x.Target }).ToList();
        var addedTypes = new List<StationTypeSave>();
        foreach (var dt in dw.StationTypes.Values)
        {
            var recipes = dt.Recipes.Select(ConvertRecipe).Where(r => r is not null).Select(r => r!).ToList();
            var stocks = ConvertStocks(dt);
            var existing = s.StationTypes.FirstOrDefault(t => t.Key == dt.Key);
            if (existing is null)
            {
                // nur die neuen Modulfabriken ergänzen (alle Ausgänge sind Modul-Waren); andere fehlende Typen älterer Welten bleiben weg
                bool moduleFactory = dt.Recipes.Count > 0 && dt.Recipes.All(r => r.Outputs.Count > 0 && r.Outputs.Keys.All(g => dw.Modules.ContainsKey(dw.Goods[g].Key)));
                if (!moduleFactory || recipes.Count == 0) continue;   // kein Modulwerk, oder Welt ohne die nötigen Waren
                var added = new StationTypeSave
                {
                    Key = dt.Key, Name = dt.Name, BuildCost = dt.BuildCost, Upkeep = dt.UpkeepPerTick, Income = dt.IncomePerTick,
                    Recipes = recipes, Services = new List<string>(dt.Services), Stocks = stocks.Count > 0 ? stocks : null,
                };
                s.StationTypes.Add(added);
                addedTypes.Add(added);
                continue;
            }
            // vorhandener Typ: Rezepte mit neuen Ausgangswaren und Lagerposten nachtragen (Typ und bestehende Stationen) — nur wenn
            // die Welt alle Waren des Default-Typs kennt (sehr alte Welten ohne Schlüssel bleiben unverändert)
            if (recipes.Count != dt.Recipes.Count) continue;
            var newRecipes = recipes.Where(r => r.Out.Count > 0 && !existing.Recipes.Any(e => e.Out.Keys.ToHashSet().SetEquals(r.Out.Keys))).ToList();
            var newStocks = existing.Stocks is null && stocks.Count > 0 ? stocks : new List<StationStockSave>();
            if (newRecipes.Count == 0 && newStocks.Count == 0) continue;
            existing.Recipes.AddRange(newRecipes.Select(CloneRecipe));
            if (newStocks.Count > 0) existing.Stocks = newStocks;
            foreach (var st in s.Stations.Where(x => x.Type == dt.Key))
            {
                foreach (var r in newRecipes)
                {
                    st.Recipes.Add(CloneRecipe(r));
                    foreach (var g in r.In.Keys.Concat(r.Out.Keys))
                        st.Market.TryAdd(g, new StockSave { Amount = 50f, Target = 100f, Price = s.Goods.First(x => x.Id == g).BasePrice });
                }
                foreach (var x in newStocks)
                {
                    // Lagerposten des Typs: neue Einträge anlegen, für frisch angelegte Rezeptwaren den Wunschbestand des Typs setzen
                    bool fresh = !st.Market.TryGetValue(x.Good, out var e) || newRecipes.Any(r => r.Out.ContainsKey(x.Good) || r.In.ContainsKey(x.Good));
                    if (fresh) st.Market[x.Good] = new StockSave { Amount = x.Amount, Target = x.Target, Price = s.Goods.First(g => g.Id == x.Good).BasePrice };
                }
            }
        }

        // 6) Modulfabriken (neu ergänzte Typen) an ihren Default-Plätzen setzen
        foreach (var t in addedTypes)
            AddDefaultStations(s, def, t.Key, () => t.Recipes.Select(CloneRecipe).ToList(), t.Stocks, goodIdByKey);

        s.Version = 6;
    }

    /// <summary>
    /// v6 → v7 (Phase 5b, Spielerkasse): Das Geld des Spielers hängt an der Person, nicht am Schiff. Die Credits aller
    /// Spielerschiffe (Steuerer „Player“, in alten Ständen ohne Steuerer die Rolle „Player“) wandern in die Spielerkasse,
    /// die Schiffe behalten 0. Fraktion der Kasse = die des gespeicherten Spielerschiffs. NPC-Schiffe bleiben unverändert.
    /// </summary>
    static void MigrateV6ToV7(SaveGame s)
    {
        var wallet = new PlayerWalletSave();
        foreach (var sh in s.Ships.OrderBy(x => x.Id))
        {
            bool player = sh.Controller is { } c ? c == nameof(Controller.Player) : sh.Role == nameof(ShipRole.Player);
            if (!player) continue;
            wallet.Credits += sh.Credits;
            sh.Credits = 0f;
        }
        var main = s.Ships.FirstOrDefault(x => x.Id == s.PlayerShip);
        if (main is not null) wallet.Faction = main.Faction;
        s.PlayerWallet = wallet;
        s.Version = 7;
    }

    /// <summary>
    /// v7 → v8 (Phase 5c, Ausrüster und Schiffskauf): Alles nach Schlüssel, nur ergänzend (eigene Einträge des Save bleiben):
    /// 1) Schiffsklassen und -modelle der Default-Welt, die fehlen (Skiff: Pip, Nomad, Prospector), werden angehängt.
    /// 2) Stationstypen, die es in Save und Default-Welt gibt: fehlende Dienste (outfitter, shipdealer), der Schiffshändler und fehlende
    ///    Lagerposten (stocks) werden nachgetragen — an Typ und bestehenden Stationen (neuer Markteintrag mit Preis = Basispreis).
    /// 3) Die Handelsstation (Typ ohne Rezept, nur stocks) wird als Typ ergänzt und an ihrem Default-Platz gesetzt, wenn alle ihre
    ///    Lagerwaren auflösbar sind; die Stationsobergrenze steigt je gesetzter Station um 1 (wie in der Default-Welt).
    /// Mehrere Spielerschiffe brauchen kein neues Feld: Besitz = Steuerer „Player“, aktiv = <c>PlayerShip</c>.
    /// </summary>
    static void MigrateV7ToV8(SaveGame s)
    {
        var def = WorldBuilder.Parse(MigrationBaseJson());
        var dw = WorldBuilder.Build(def);
        var content = new SaveGame();
        UniverseSerializer.WriteSlotContent(dw, content);
        foreach (var c in content.ShipClasses) if (s.ShipClasses.All(x => x.Key != c.Key)) s.ShipClasses.Add(c);
        foreach (var m in content.ShipModels)
            if (s.ShipModels.All(x => x.Key != m.Key) && s.ShipClasses.Any(c => c.Key == m.Class)
                && m.Fit.All(k => k is null || s.Modules.Any(x => x.Key == k)))
                s.ShipModels.Add(m);

        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);
        int? Map(GoodId dg) => goodIdByKey.TryGetValue(dw.Goods[dg].Key, out var id) ? id : null;
        float BasePrice(int id) => s.Goods.First(g => g.Id == id).BasePrice;
        ShipDealerSave? Dealer(StationType t) => t.ShipDealer is { } sd
            ? new ShipDealerSave { Classes = sd.Classes is null ? null : new List<string>(sd.Classes), MaxSize = sd.MaxSize.ToString(), Assembly = sd.Assembly,
                Slipways = sd.Slipways == 2 ? null : sd.Slipways, LargeDocks = sd.LargeDocks == 1 ? null : sd.LargeDocks }
            : null;

        // 2) vorhandene Typen: Dienste, Schiffshändler, Lagerposten nachtragen
        foreach (var dt in dw.StationTypes.Values.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            var existing = s.StationTypes.FirstOrDefault(t => t.Key == dt.Key);
            if (existing is null) continue;
            var services = existing.Services ?? new List<string> { Services.TradeService.ServiceKey };
            foreach (var key in dt.Services) if (!services.Contains(key)) services.Add(key);
            existing.Services = services;
            existing.ShipDealer ??= Dealer(dt);
            var newStocks = dt.Stocks.Where(x => Map(x.Good) is { } id && (existing.Stocks is null || existing.Stocks.All(e => e.Good != id)))
                .Select(x => new StationStockSave { Good = Map(x.Good)!.Value, Amount = x.Amount, Target = x.Target }).ToList();
            if (newStocks.Count == 0) continue;
            existing.Stocks = (existing.Stocks ?? new List<StationStockSave>()).Concat(newStocks).ToList();
            foreach (var st in s.Stations.Where(x => x.Type == dt.Key))
                foreach (var x in newStocks)
                    st.Market.TryAdd(x.Good, new StockSave { Amount = x.Amount, Target = x.Target, Price = BasePrice(x.Good) });
        }

        // 3) neue Typen ohne Rezept (Handelsstation): ergänzen und an ihren Default-Plätzen setzen
        foreach (var dt in dw.StationTypes.Values.Where(t => t.Recipes.Count == 0 && t.Stocks.Count > 0).OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            if (s.StationTypes.Any(t => t.Key == dt.Key) || dt.Stocks.Any(x => Map(x.Good) is null)) continue;
            var stocks = dt.Stocks.Select(x => new StationStockSave { Good = Map(x.Good)!.Value, Amount = x.Amount, Target = x.Target }).ToList();
            s.StationTypes.Add(new StationTypeSave
            {
                Key = dt.Key, Name = dt.Name, BuildCost = dt.BuildCost, Upkeep = dt.UpkeepPerTick, Income = dt.IncomePerTick,
                Recipes = new List<RecipeSave>(), Services = new List<string>(dt.Services), Stocks = stocks, ShipDealer = Dealer(dt),
            });
            int before = s.Stations.Count;
            AddDefaultStations(s, def, dt.Key, () => new List<RecipeSave>(), stocks, goodIdByKey);
            s.Rules.MaxStations += s.Stations.Count - before;
        }
        s.Version = 8;
    }

    /// <summary>
    /// v8 → v9 (Phase 6, Multirole): Schiffe bekommen <c>JobSince</c> (fehlt = 0, nichts zu tun). Der neue Content wird nach Schlüssel und
    /// nur ergänzend nachgereicht, eigene Einträge des Save bleiben:
    /// 1) fehlende Module der Default-Welt (Frachtraum M, Kanisterraum M, Triebwerk M, Mining-Laser Mk2) und je Modul ohne Ware eine Modul-Ware
    ///    (angehängt nach Modulschlüssel, bestehende GoodIds bleiben);
    /// 2) fehlende Schiffsklassen und -modelle (Kurier, Frachter, Bergbauer, Tanker; Tinker als erstes Multirole-Modell); vorhandene Modelle der
    ///    Default-Welt ohne Aufgabenliste bekommen deren <c>jobs</c> (Einheitsmodelle: Handel bzw. Schürfen);
    /// 3) vorhandene Stationstypen: fehlende Rezepte (nach Ausgangswaren, nur wenn alle Waren auflösbar sind; z. B. die neuen Module der
    ///    Modulwerke) und fehlende Lagerposten an Typ und Stationen.
    /// Wird auch beim Anheben älterer Stände durchlaufen; alle Schritte prüfen, was die früheren Migrationen schon ergänzt haben.
    /// </summary>
    static void MigrateV8ToV9(SaveGame s)
    {
        AddMissingDefaultContent(s);
        s.Version = 9;
    }

    /// <summary>
    /// v9 → v10 (Phase 7, Güteklassen und Upgrades): Schiffe bekommen <c>Quality</c> (fehlt = Standard) und <c>UpgradePity</c> (fehlt = leer);
    /// Bonusslots stehen ohnehin in der gespeicherten Slotliste. Content nach Schlüssel und nur ergänzend: neue Module (Reaktor Mk2, Triebwerk S Mk2)
    /// mit Waren, Fabrikrezepten und Werftlager (wie v8→v9), Verbesserungen (<c>upgrade</c>) an den Default-Modulen, die noch keine haben,
    /// <c>maxSlotUpgrades</c> der Default-Klassen und der Dienst „upgrade“ an den Stationstypen der Default-Welt, die ihn führen (Werft).
    /// </summary>
    static void MigrateV9ToV10(SaveGame s)
    {
        AddMissingDefaultContent(s);
        var def = WorldBuilder.Parse(MigrationBaseJson());
        foreach (var md in def.Modules)
            if (md.Upgrade is { } up && s.Modules.FirstOrDefault(m => m.Key == md.Key) is { UpgradeTo: null } ms && s.Modules.Any(m => m.Key == up.To))
            { ms.UpgradeTo = up.To; ms.UpgradeCost = new Dictionary<string, float>(up.Cost); }
        foreach (var cd in def.ShipClasses)
            if (s.ShipClasses.FirstOrDefault(c => c.Key == cd.Key) is { } cs) cs.MaxSlotUpgrades = cd.MaxSlotUpgrades;
        s.Version = 10;
    }

    /// <summary>
    /// v10 → v11 (Phase 8, Bau, Brecher, Lagerhaus). Alles nach Schlüssel und nur ergänzend:
    /// 1) Content der Default-Welt (<see cref="AddMissingDefaultContent"/>): Bauausleger und Spaltlaser als Module mit Waren, Systemwerk-Rezepte
    ///    und Lagerposten, Klassen Bauschiff und Asteroidenbrecher, Modelle Foreman, Quarry, Rockbreaker II.
    /// 2) neue Stationstypen ohne Rezept: Baustelle (ohne Waren, immer) und Lagerhaus (nur wenn seine Lagerwaren auflösbar sind) samt der
    ///    Lagerhaus-Station der Default-Welt; die Stationsobergrenze steigt je gesetzter Station um 1.
    /// 3) Startbestand an Bauschiffen: je Fraktion ohne KI-Bauschiff ein Foreman (Sektor wie in der Default-Welt, sonst der erste eigene), mit
    ///    vollem Tank — nur wenn das Modell existiert und die Stückliste auflösbar ist (sonst baut die Welt weiter direkt, z. B. v2-Stände
    ///    ohne Warenschlüssel).
    /// 4) <c>Essential</c> heißt jetzt <c>BankruptcyProtected</c> (beim Laden ohnehin gleichbedeutend gelesen).
    /// Baustellen, Spielerlager und Notbau-Zeitstempel fehlen in v10 und starten leer.
    /// </summary>
    static void MigrateV10ToV11(SaveGame s)
    {
        AddMissingDefaultContent(s);
        var def = WorldBuilder.Parse(MigrationBaseJson());
        var dw = WorldBuilder.Build(def);
        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);
        int? Map(GoodId dg) => goodIdByKey.TryGetValue(dw.Goods[dg].Key, out var id) ? id : null;

        // 2) Baustellen-Typ und Lagerhaus
        // Regierungstypen (Phase 10) ergänzt erst die Migration v12→v13, das Piratenversteck (Phase 11) die Migration v13→v14
        foreach (var dt in dw.StationTypes.Values.Where(t => t.Recipes.Count == 0 && t.ShipDealer is null && t.Government == GovernmentKind.None && !t.Hideout).OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            if (s.StationTypes.Any(t => t.Key == dt.Key) || dt.Stocks.Any(x => Map(x.Good) is null)) continue;
            var stocks = dt.Stocks.Select(x => new StationStockSave { Good = Map(x.Good)!.Value, Amount = x.Amount, Target = x.Target }).ToList();
            s.StationTypes.Add(new StationTypeSave
            {
                Key = dt.Key, Name = dt.Name, BuildCost = dt.BuildCost, Upkeep = dt.UpkeepPerTick, Income = dt.IncomePerTick,
                Recipes = new List<RecipeSave>(), Services = new List<string>(dt.Services), Stocks = stocks.Count == 0 ? null : stocks,
            });
            int before = s.Stations.Count;
            AddDefaultStations(s, def, dt.Key, () => new List<RecipeSave>(), stocks, goodIdByKey);
            s.Rules.MaxStations += s.Stations.Count - before;
        }

        // 3) ein Bauschiff je Fraktion
        bool billResolvable = s.Rules.ConstructionMaterials.Keys.All(goodIdByKey.ContainsKey);
        var model = s.ShipModels.FirstOrDefault(m => m.Key == "foreman");
        var cls = model is null ? null : s.ShipClasses.FirstOrDefault(c => c.Key == model.Class);
        if (billResolvable && model is not null && cls is not null && model.Fit.All(k => k is null || s.Modules.Any(m => m.Key == k)))
        {
            var fitted = model.Fit.Where(k => k is not null).Select(k => s.Modules.First(m => m.Key == k)).ToList();
            float fuelCap = cls.BaseFuel + fitted.Sum(m => m.Stats.GetValueOrDefault("fuelCapacity"));
            var fuelKey = fitted.SelectMany(m => m.Fuel).Select(f => f.Good).FirstOrDefault();
            float cargo = fitted.Sum(m => m.Stats.GetValueOrDefault("capacity"));
            float hull = cls.BaseHull + fitted.Sum(m => m.Stats.GetValueOrDefault("armor"));
            foreach (var f in s.Factions.OrderBy(f => f.Id))
            {
                if (s.Ships.Any(x => x.Faction == f.Id && x.Role == nameof(ShipRole.Builder))) continue;
                int? sectorId = def.Ships.Where(g => g.Role.Equals("builder", StringComparison.OrdinalIgnoreCase) && g.Faction == f.Id)
                    .Select(g => (int?)g.Sector).FirstOrDefault(id => s.Sectors.Any(x => x.Id == id && x.Owner == f.Id))
                    ?? s.Sectors.Where(x => x.Owner == f.Id).OrderBy(x => x.Id).Select(x => (int?)x.Id).FirstOrDefault();
                if (sectorId is not { } sid) continue;
                int id = Math.Max(s.NextShipId, s.Ships.Count == 0 ? 1 : s.Ships.Max(x => x.Id) + 1);
                var anchor = s.Stations.Where(x => x.Sector == sid).OrderBy(x => x.Id).FirstOrDefault();
                var pos = anchor is null ? default : anchor.Pos + Vec2.FromAngle(id * 2.4f) * 22f;
                var ship = new ShipSave
                {
                    Id = id, Faction = f.Id, Role = nameof(ShipRole.Builder), Controller = nameof(Controller.Ai), ModelKey = model.Key,
                    CargoCapacity = cargo, Credits = 1500f, Hull = hull, Sector = sid, Pos = pos,
                    Phase = nameof(TradePhase.Idle), MinePhase = nameof(MinePhase.Idle), NextThinkTick = s.Tick, IdleSince = -1, JobSince = s.Tick,
                };
                if (fuelKey is not null && goodIdByKey.TryGetValue(fuelKey, out var fuelId) && fuelCap > 0f) ship.Fuel[fuelId] = fuelCap;
                s.Ships.Add(ship);
                s.NextShipId = id + 1;
            }
        }

        // 4) Essential → BankruptcyProtected
        foreach (var st in s.Stations) { st.BankruptcyProtected |= st.Essential; st.Essential = false; }
        s.Version = 11;
    }

    /// <summary>
    /// v11 → v12 (Phase 9, Akteure und Fraktionen; POLITIK.md „Migration“):
    /// 1) Jede Fraktion wird ein Akteur gleicher Id-Zahl, Mitglied ihrer selbst, mit leerer Kasse; Art und Persönlichkeit aus der Default-Welt,
    ///    wenn dort eine Fraktion mit derselben Id und demselben Namen steht, sonst Staat/neutral.
    /// 2) Sammelgruppe „Freie“ und Spielerakteur (Ids ab 1000, über der größten Fraktions-Id); die Spielerkasse (v7) wird die Kasse des
    ///    Spielerakteurs, seine Mitgliedschaft die bisherige Fraktion der Kasse — so ändert sich beim Laden für den Spieler nichts.
    /// 3) <c>Ship.Faction</c> wird <c>Ship.Owner</c>: Spielerschiffe gehören dem Spieler, Händler und Miner werden freie Einzelschiffe (Sammelgruppe,
    ///    wie die Startwelt), alle übrigen (Bauschiffe, Jäger) dem Akteur ihrer Fraktion. Stationsbesitzer bleiben (Fraktions-Id = Akteur-Id).
    /// </summary>
    static void MigrateV11ToV12(SaveGame s)
    {
        var def = WorldBuilder.Parse(MigrationBaseJson());
        int baseId = Math.Max(ActorId.FirstGenerated, s.Factions.Count == 0 ? 0 : s.Factions.Max(f => f.Id) + 1);
        s.Actors = new List<ActorSave>();
        foreach (var f in s.Factions.OrderBy(f => f.Id))
        {
            var df = def.Factions.FirstOrDefault(x => x.Id == f.Id && x.Name == f.Name);
            var p = df?.Personality;
            s.Actors.Add(new ActorSave
            {
                Id = f.Id, Name = f.Name, Kind = df?.Kind is { } k && Enum.TryParse<ActorKind>(k, true, out var kind) ? kind.ToString() : nameof(ActorKind.State),
                Membership = f.Id, Aggression = p?.Aggression ?? 0.5f, Greed = p?.Greed ?? 0.5f, Cooperation = p?.Cooperation ?? 0.5f, Lawfulness = p?.Lawfulness ?? 0.5f,
            });
        }
        s.FreeActor = baseId;
        s.PlayerActor = baseId + 1;
        s.NextActorId = baseId + 2;
        s.Actors.Add(new ActorSave { Id = s.FreeActor, Name = "Freie Kapitäne", Kind = nameof(ActorKind.Free) });
        int? membership = s.PlayerWallet is { } w && s.Factions.Any(f => f.Id == w.Faction) ? w.Faction : null;
        s.Actors.Add(new ActorSave
        {
            Id = s.PlayerActor, Name = "Du", Kind = nameof(ActorKind.Player), Membership = membership, Credits = s.PlayerWallet?.Credits ?? 0f, ShipsUseTreasury = true,
        });
        foreach (var sh in s.Ships)
        {
            bool player = sh.Controller is { } c ? c == nameof(Controller.Player) : sh.Role == nameof(ShipRole.Player);
            if (player) sh.Owner = s.PlayerActor;
            else if (sh.Role is nameof(ShipRole.Trader) or nameof(ShipRole.Miner)) sh.Owner = s.FreeActor;
            else sh.Owner = s.Factions.Any(f => f.Id == sh.Faction) ? sh.Faction : s.FreeActor;
            sh.Faction = 0;
        }
        s.PlayerWallet = null;
        s.Version = 12;
    }

    /// <summary>
    /// v12 → v13 (Phase 10, Gate-Zugang und Sektorkontrolle):
    /// 1) Gates: Zustand folgt aus dem alten Schalter <c>Open</c> (beim Laden); Gate-Paare der Default-Welt (gleiche Ids und Sektoren) werden
    ///    Hauptroute wie dort.
    /// 2) Regierungs-Stationstypen der Default-Welt (Hauptquartier, Firmensitz, Sektor-HQ, Büro, Polizeiwache) werden ergänzt, wenn sie fehlen,
    ///    und ihre Default-Stationen gesetzt, wo der Sektor existiert (wie die Raffinerien in v4→v5). Sie zählen nicht gegen die Bau-Obergrenzen.
    /// 3) Sperren starten offen, Einfluss und Kontrollstufe berechnet die Sektorkontrolle beim ersten Schritt.
    /// </summary>
    static void MigrateV12ToV13(SaveGame s)
    {
        var def = WorldBuilder.Parse(MigrationBaseJson());
        var dw = WorldBuilder.Build(def);
        foreach (var link in def.Gates.Where(l => l.MainRoute))
        {
            var a = s.Gates.FirstOrDefault(g => g.Id == link.A.Id && g.Sector == link.A.Sector);
            var b = s.Gates.FirstOrDefault(g => g.Id == link.B.Id && g.Sector == link.B.Sector);
            if (a is null || b is null || a.Target != b.Id) continue;
            a.MainRoute = b.MainRoute = true;
        }
        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);
        // Phase 13: Forschungsstationen ergänzt erst die Migration v15→v16 (mit Forschungsbetrieb und Lager)
        foreach (var dt in dw.StationTypes.Values.Where(t => t.Government != GovernmentKind.None && t.Research is null).OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            if (s.StationTypes.FirstOrDefault(t => t.Key == dt.Key) is { } existing)
            {
                // gleicher Schlüssel aus einer früheren Migration oder eigener Welt: Regierungsform nur ergänzen, wenn sie fehlt
                if (existing.Government is null && existing.Recipes.Count == 0)
                {
                    existing.Government = WorldBuilder.GovernmentKey(dt.Government);
                    existing.Influence ??= dt.Influence == 1f ? null : dt.Influence;
                    existing.Capturable ??= dt.Capturable ? null : false;
                }
                continue;
            }
            s.StationTypes.Add(new StationTypeSave
            {
                Key = dt.Key, Name = dt.Name, BuildCost = dt.BuildCost, Upkeep = dt.UpkeepPerTick, Income = dt.IncomePerTick,
                Recipes = new List<RecipeSave>(), Services = new List<string>(dt.Services),
                Government = WorldBuilder.GovernmentKey(dt.Government), Influence = dt.Influence == 1f ? null : dt.Influence,
                Capturable = dt.Capturable ? null : false, Destructible = dt.Destructible ? null : false,
            });
            AddDefaultStations(s, def, dt.Key, () => new List<RecipeSave>(), null, goodIdByKey);
        }
        s.Version = 13;
    }

    /// <summary>
    /// v13 → v14 (Phase 11, Polizei, Fahndung, Piraten; alles nach Schlüssel und nur ergänzend):
    /// 1) Content der Default-Welt (<see cref="AddMissingDefaultContent"/>): Laserkanone als Modul-Ware (Rezept im Waffenwerk), Klassen Patrouillenboot und
    ///    Kaperschiff, Modelle Wächter und Korsar, Dienste Gericht/Kopfgeldbüro an den Regierungstypen, Werftlager für Waffen/Schild/Panzerung.
    /// 2) Grundschutz (<c>security</c>) der Regierungstypen aus der Default-Welt, wo er fehlt; Typ Piratenversteck.
    /// 3) Gründer-Polizei je Fraktion wie in der Default-Welt (an ihrer Heimatbasis, voller Tank), wenn das Modell auflösbar ist und die Fraktion eine
    ///    Regierungsstation hat.
    /// 4) Piraten: der gesetzlose Akteur der Default-Welt (falls es noch keinen gesetzlosen Akteur gibt) mit Kasse und Persönlichkeit, sein Versteck, wo der
    ///    Sektor existiert, und seine Kaperschiffe (wenn das Modell auflösbar ist) — nur, wenn die Flotte Verluste ersetzen kann (Bausatz-Ware auflösbar;
    ///    sehr alte Stände ohne Warenschlüssel bekommen keine Piraten, ihre Flotte könnte nicht nachwachsen).
    /// Neue Schiffe bekommen Ids in der Lücke hinter den Gründerschiffen (unter der Spieler-Id) wie beim Weltaufbau, sonst fortlaufende. Ist die Sicherheit
    /// abgeschaltet (Regel <c>SecurityActive</c>), entfallen 3) und 4).
    /// Fahndung leer, Lagekarte ohne Bedrohung; Sicherheit und Verkehr misst das Laden.
    /// </summary>
    static void MigrateV13ToV14(SaveGame s)
    {
        AddMissingDefaultContent(s);
        var def = WorldBuilder.Parse(MigrationBaseJson());
        var dw = WorldBuilder.Build(def);
        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);

        // 2) Grundschutz der Regierungstypen, Typ Piratenversteck
        foreach (var dt in dw.StationTypes.Values.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            var existing = s.StationTypes.FirstOrDefault(t => t.Key == dt.Key);
            if (existing is not null) { if (existing.Security is null && dt.Security > 0f) existing.Security = dt.Security; continue; }
            if (!dt.Hideout) continue;
            s.StationTypes.Add(new StationTypeSave
            {
                Key = dt.Key, Name = dt.Name, BuildCost = dt.BuildCost, Upkeep = dt.UpkeepPerTick, Income = dt.IncomePerTick,
                Recipes = new List<RecipeSave>(), Services = new List<string>(dt.Services), Influence = dt.Influence == 1f ? null : dt.Influence,
                Capturable = dt.Capturable ? null : false, Destructible = dt.Destructible ? null : false, Hideout = true,
            });
        }

        // Gründer-Polizei und Piraten nur, wenn die Sicherheit nicht abgeschaltet ist (eigene Welten, Tests)
        if (!s.Rules.SecurityActive) { s.Version = 14; return; }
        // Neue Schiffe: in der Lücke hinter den Gründerschiffen (Ids unter der Spieler-Id, wie der Weltaufbau sie vergibt), sonst fortlaufend
        int founderLimit = s.PlayerShip > 0 ? s.PlayerShip : 100;
        int nextFounder = s.Ships.Where(x => x.Id < founderLimit).Select(x => x.Id).DefaultIfEmpty(0).Max() + 1;
        int NextShipId()
        {
            if (nextFounder < founderLimit && s.Ships.All(x => x.Id != nextFounder)) return nextFounder++;
            nextFounder = int.MaxValue;
            return Math.Max(s.NextShipId, s.Ships.Count == 0 ? 1 : s.Ships.Max(x => x.Id) + 1);
        }
        ShipSave? NewShip(string modelKey, string role, int owner, StationSave at)
        {
            var model = s.ShipModels.FirstOrDefault(m => m.Key == modelKey);
            var cls = model is null ? null : s.ShipClasses.FirstOrDefault(c => c.Key == model.Class);
            if (model is null || cls is null || !model.Fit.All(k => k is null || s.Modules.Any(m => m.Key == k))) return null;
            var fitted = model.Fit.Where(k => k is not null).Select(k => s.Modules.First(m => m.Key == k)).ToList();
            float fuelCap = cls.BaseFuel + fitted.Sum(m => m.Stats.GetValueOrDefault("fuelCapacity"));
            var fuelKey = fitted.SelectMany(m => m.Fuel).Select(f => f.Good).FirstOrDefault();
            int id = NextShipId();
            var sh = new ShipSave
            {
                Id = id, Owner = owner, Role = role, Controller = nameof(Controller.Ai), ModelKey = model.Key, CargoCapacity = 0f, Credits = 0f,
                Hull = cls.BaseHull + fitted.Sum(m => m.Stats.GetValueOrDefault("armor")), Sector = at.Sector, Pos = at.Pos + Vec2.FromAngle(id * 2.4f) * 22f,
                Phase = nameof(TradePhase.Idle), MinePhase = nameof(MinePhase.Idle), NextThinkTick = s.Tick, IdleSince = -1, JobSince = s.Tick, HomeBase = at.Id,
            };
            if (fuelKey is not null && goodIdByKey.TryGetValue(fuelKey, out var fuelId) && fuelCap > 0f) sh.Fuel[fuelId] = fuelCap;
            s.Ships.Add(sh);
            if (id >= s.NextShipId) s.NextShipId = id + 1;
            return sh;
        }
        // 3) Gründer-Polizei je Fraktion (Heimatbasis: Wache, sonst Hauptquartier, sonst Sektor-HQ)
        int Rank(StationSave st) => s.StationTypes.FirstOrDefault(t => t.Key == st.Type)?.Government switch
        {
            "police" => 0, "headquarters" => 1, "sector_hq" => 2, null => 9, _ => 3,
        };
        foreach (var f in s.Factions.OrderBy(f => f.Id))
        {
            if (s.Ships.Any(x => x.Role == nameof(ShipRole.Police) && x.Owner == f.Id)) continue;
            var home = s.Stations.Where(st => st.Owner == f.Id && Rank(st) < 9).OrderBy(Rank).ThenBy(st => st.Id).FirstOrDefault();
            if (home is null) continue;
            foreach (var g in def.Ships.Where(g => g.Role.Equals("police", StringComparison.OrdinalIgnoreCase) && g.Faction == f.Id))
                for (int i = 0; i < g.Count; i++)
                    if (g.Model is { } mk) NewShip(mk, nameof(ShipRole.Police), f.Id, home);
        }
        // 4) Piraten: Akteur, Versteck, Kaperschiffe (nach der Polizei, wie in der Weltdatei)
        var hideoutType = dw.StationTypes.Values.FirstOrDefault(t => t.Hideout);
        // nur in Welten, deren Flotte Verluste ersetzen kann (Bausatz-Ware auflösbar) — sehr alte Stände ohne Warenschlüssel bauen keine Schiffe nach
        bool canRebuild = goodIdByKey.ContainsKey(s.Rules.ShipKitGoodKey);
        if (canRebuild && !s.Actors.Any(a => a.Kind == nameof(ActorKind.Outlaw)) && hideoutType is not null && s.StationTypes.Any(t => t.Key == hideoutType.Key))
            foreach (var ad in def.Actors.Where(a => a.Kind.Equals("outlaw", StringComparison.OrdinalIgnoreCase)))
            {
                // Phase 21: nur Gruppen, deren Versteck in einem Sektor des Stands liegt (die Klingen sitzen im Phase-21-Sektor Abgrund)
                if (!def.Sectors.Any(sd => s.Sectors.Any(x => x.Id == sd.Id) && sd.Stations.Any(st => st.Type == hideoutType.Key && st.Owner == ad.Key))) continue;
                int actorId = Math.Max(s.NextActorId, s.Actors.Count == 0 ? ActorId.FirstGenerated : s.Actors.Max(a => a.Id) + 1);
                s.NextActorId = actorId + 1;
                var p = ad.Personality;
                s.Actors.Add(new ActorSave
                {
                    Id = actorId, Name = ad.Name, Kind = nameof(ActorKind.Outlaw), Credits = ad.Treasury, Created = s.Tick,
                    Aggression = p?.Aggression ?? 0.5f, Greed = p?.Greed ?? 0.5f, Cooperation = p?.Cooperation ?? 0.5f, Lawfulness = p?.Lawfulness ?? 0.5f,
                });
                int before = s.Stations.Count;
                AddDefaultStations(s, def, hideoutType.Key, () => new List<RecipeSave>(), null, goodIdByKey, ad.Key);
                foreach (var st in s.Stations.Skip(before)) { st.Owner = actorId; st.BankruptcyProtected = true; st.Essential = false; }
                var hideout = s.Stations.Skip(before).FirstOrDefault();
                if (hideout is null) continue;
                foreach (var g in def.Ships.Where(g => g.Owner == ad.Key))
                    for (int i = 0; i < g.Count; i++)
                        if (g.Model is { } mk) NewShip(mk, nameof(ShipRole.Pirate), actorId, hideout);
            }

        s.Version = 14;
    }

    /// <summary>
    /// v14 → v15 (Phase 12: Befehle, Verbände, Hangar, Taxi, Leihschiff): Content der Default-Welt ergänzen (<see cref="AddMissingDefaultContent"/>; neue
    /// Dienste „hangar“, „taxi“, „rental“ an den Default-Typen) und — für Stände mit eigenen Stationstypen (sehr alte Stände) — jedem Typ mit Handel
    /// außer Baustellen den Dienst „hangar“ geben. Befehle, Verbände und Leihschiffe gibt es noch nicht; den Liegeplatz bestimmt das Laden aus der Position.
    /// </summary>
    static void MigrateV14ToV15(SaveGame s)
    {
        AddMissingDefaultContent(s);
        foreach (var t in s.StationTypes)
        {
            var services = t.Services ?? new List<string> { Services.TradeService.ServiceKey };
            if (services.Contains(Services.TradeService.ServiceKey) && !services.Contains(Services.HangarService.ServiceKey) && t.Key != "build_site")
                services.Add(Services.HangarService.ServiceKey);
            t.Services = services;
        }
        s.NextSquadronId = Math.Max(1, s.NextSquadronId);
        s.Version = 15;
    }

    /// <summary>
    /// v15 → v16 (Phase 13, Forschung; alles nach Schlüssel und nur ergänzend):
    /// 1) Content der Default-Welt (<see cref="AddMissingDefaultContent"/>): Reaktor Mk3 und Mining-Laser Mk3 als Module mit Waren, Fabrikrezepten und
    ///    Lagerposten, Modell Excavator.
    /// 2) Verbesserungspfade der Default-Module, die noch keinen haben (Reaktor Mk2 → Mk3, Laser Mk2 → Mk3), wenn Ziel und Material auflösbar sind.
    /// 3) Forschungsstations-Typ (Regierungsform „research“) samt Default-Stationen, wo der Sektor existiert — nur, wenn Verbrauch und Lager auflösbar sind.
    /// 4) Forschungsprojekte nur, wenn die Welt danach eine Forschungsstation hat und Freischaltungen und Verbrauch auflösbar sind. Sonst bleibt alles frei
    ///    (sehr alte Stände ohne Warenschlüssel: keine Forschung, nichts gesperrt). Bestehender Content wird nie gesperrt — die Projekte nennen nur Neues.
    /// Forschungsstände starten leer.
    /// </summary>
    static void MigrateV15ToV16(SaveGame s)
    {
        AddMissingDefaultContent(s);
        var def = WorldBuilder.Parse(MigrationBaseJson());
        var dw = WorldBuilder.Build(def);
        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);
        int? Map(GoodId dg) => goodIdByKey.TryGetValue(dw.Goods[dg].Key, out var id) ? id : null;

        // 2) Verbesserungspfade
        foreach (var dm in dw.Modules.Values.OrderBy(m => m.Key, StringComparer.Ordinal))
        {
            if (dm.UpgradeTo is not { } to || s.Modules.FirstOrDefault(m => m.Key == dm.Key) is not { } ms || ms.UpgradeTo is not null) continue;
            if (s.Modules.All(m => m.Key != to) || !dm.UpgradeCost.Keys.All(goodIdByKey.ContainsKey)) continue;
            ms.UpgradeTo = to;
            ms.UpgradeCost = new Dictionary<string, float>(dm.UpgradeCost);
        }

        // 3) Forschungsstationen
        foreach (var dt in dw.StationTypes.Values.Where(t => t.Research is not null).OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            var rc = dt.Research!;
            if (s.StationTypes.Any(t => t.Key == dt.Key) || rc.Inputs.Keys.Any(g => Map(g) is null) || dt.Stocks.Any(x => Map(x.Good) is null)) continue;
            var stocks = dt.Stocks.Select(x => new StationStockSave { Good = Map(x.Good)!.Value, Amount = x.Amount, Target = x.Target }).ToList();
            s.StationTypes.Add(new StationTypeSave
            {
                Key = dt.Key, Name = dt.Name, BuildCost = dt.BuildCost, Upkeep = dt.UpkeepPerTick, Income = dt.IncomePerTick,
                Recipes = new List<RecipeSave>(), Services = new List<string>(dt.Services), Stocks = stocks.Count == 0 ? null : stocks,
                Government = WorldBuilder.GovernmentKey(dt.Government), Influence = dt.Influence == 1f ? null : dt.Influence,
                Capturable = dt.Capturable ? null : false, Destructible = dt.Destructible ? null : false,
                Research = new ResearchConfigSave
                {
                    Ticks = rc.Ticks, Points = rc.Points, Credits = rc.Credits, FundTarget = rc.FundTarget, FundPerTick = rc.FundPerTick,
                    Inputs = rc.Inputs.OrderBy(kv => kv.Key.Value).ToDictionary(kv => Map(kv.Key)!.Value, kv => kv.Value),
                },
            });
            int before = s.Stations.Count;
            AddDefaultStations(s, def, dt.Key, () => new List<RecipeSave>(), stocks, goodIdByKey);
            foreach (var st in s.Stations.Skip(before)) { st.BankruptcyProtected = true; st.Essential = false; }
        }

        // 4) Projekte nur mit Forschungsstation und auflösbarem Inhalt
        if (s.Research is null && s.StationTypes.Any(t => t.Research is not null) && s.Stations.Any(st => s.StationTypes.Any(t => t.Key == st.Type && t.Research is not null)))
        {
            var added = new List<ResearchProjectSave>();
            foreach (var p in dw.Research.Projects)
            {
                bool ok = p.Requires.All(r => added.Any(a => a.Key == r)) && p.Inputs.Keys.All(g => Map(g) is not null)
                    && p.Unlocks.All(x => x.Kind switch
                    {
                        UnlockKind.Module => s.Modules.Any(m => m.Key == x.Key),
                        UnlockKind.Model => s.ShipModels.Any(m => m.Key == x.Key),
                        _ => s.StationTypes.Any(t => t.Key == x.Key),
                    })
                    // nie bestehenden Inhalt sperren: kein Schiff nutzt die Freischaltung schon
                    && !p.Unlocks.Any(x => s.Ships.Any(sh => x.Kind == UnlockKind.Model ? sh.ModelKey == x.Key : x.Kind == UnlockKind.Module && sh.Fit is { } fit && fit.Contains(x.Key)));
                if (!ok) continue;
                added.Add(new ResearchProjectSave
                {
                    Key = p.Key, Name = p.Name, Description = p.Description, Points = p.Points, Requires = new List<string>(p.Requires),
                    Unlocks = p.Unlocks.Select(x => x.ToString()).ToList(),
                    Inputs = p.Inputs.OrderBy(kv => kv.Key.Value).ToDictionary(kv => Map(kv.Key)!.Value, kv => kv.Value),
                });
            }
            if (added.Count > 0) s.Research = added;
        }
        s.Version = 16;
    }

    /// <summary>
    /// Reicht den Content der Default-Welt nach Schlüssel und nur ergänzend nach (gemeinsamer Schritt der Migrationen ab v8→v9):
    /// 1) fehlende Module und je Modul ohne Ware eine Modul-Ware (angehängt nach Modulschlüssel, bestehende GoodIds bleiben);
    /// 2) fehlende Schiffsklassen und -modelle; vorhandene Default-Modelle ohne Aufgabenliste bekommen deren <c>jobs</c>;
    /// 3) vorhandene Stationstypen: fehlende Dienste, fehlende Rezepte (nach Ausgangswaren, nur wenn alle Waren auflösbar sind) und fehlende
    ///    Lagerposten an Typ und Stationen.
    /// </summary>
    static void AddMissingDefaultContent(SaveGame s)
    {
        var def = WorldBuilder.Parse(MigrationBaseJson());
        var dw = WorldBuilder.Build(def);
        var content = new SaveGame();
        UniverseSerializer.WriteSlotContent(dw, content);

        // 1) Module und ihre Waren
        foreach (var m in content.Modules) if (s.Modules.All(x => x.Key != m.Key)) s.Modules.Add(m);
        float? PriceOf(string key) => s.Goods.FirstOrDefault(g => g.Key == key)?.BasePrice ?? def.Goods.FirstOrDefault(g => g.Key == key)?.BasePrice;
        foreach (var m in ModuleGoods.InGoodOrder(s.Modules, m => m.Key))
        {
            if (s.Goods.Any(g => g.Key == m.Key)) continue;
            s.Goods.Add(new GoodSave
            {
                Id = NextGoodId(s), Key = m.Key, Name = m.Name ?? m.Key,
                Color = s.SlotTypes.FirstOrDefault(t => t.Key == m.Slot)?.Color ?? ModuleGoods.DefaultColor,
                BasePrice = ModuleGoods.BasePrice(m.Cost, PriceOf, s.Rules.ModuleMarkup), Volume = ModuleGoods.Volume(m.Mass), Form = "solid",
            });
        }

        // 2) Klassen, Modelle, Aufgabenlisten
        foreach (var c in content.ShipClasses) if (s.ShipClasses.All(x => x.Key != c.Key)) s.ShipClasses.Add(c);
        foreach (var m in content.ShipModels)
        {
            var existing = s.ShipModels.FirstOrDefault(x => x.Key == m.Key);
            if (existing is not null) { existing.Jobs ??= m.Jobs is null ? null : new List<string>(m.Jobs); continue; }
            if (s.ShipClasses.Any(c => c.Key == m.Class) && m.Fit.All(k => k is null || s.Modules.Any(x => x.Key == k)))
                s.ShipModels.Add(m);
        }

        // 3) Stationstypen: Rezepte und Lagerposten nachtragen
        var goodIdByKey = new Dictionary<string, int>();
        foreach (var g in s.Goods) if (g.Key.Length > 0) goodIdByKey.TryAdd(g.Key, g.Id);
        int? Map(GoodId dg) => goodIdByKey.TryGetValue(dw.Goods[dg].Key, out var id) ? id : null;
        float BasePrice(int id) => s.Goods.First(g => g.Id == id).BasePrice;
        foreach (var dt in dw.StationTypes.Values.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            var existing = s.StationTypes.FirstOrDefault(t => t.Key == dt.Key);
            if (existing is null) continue;
            var services = existing.Services ?? new List<string> { Services.TradeService.ServiceKey };
            foreach (var key in dt.Services) if (!services.Contains(key)) services.Add(key);
            existing.Services = services;
            var newRecipes = new List<RecipeSave>();
            foreach (var r in dt.Recipes)
            {
                var rs = new RecipeSave { Ticks = r.TicksPerCycle };
                bool ok = true;
                foreach (var (g, v) in r.Inputs) { if (Map(g) is { } id) rs.In[id] = v; else ok = false; }
                foreach (var (g, v) in r.Outputs) { if (Map(g) is { } id) rs.Out[id] = v; else ok = false; }
                if (!ok || rs.Out.Count == 0 || existing.Recipes.Any(e => e.Out.Keys.ToHashSet().SetEquals(rs.Out.Keys))) continue;
                newRecipes.Add(rs);
            }
            var newStocks = dt.Stocks.Where(x => Map(x.Good) is { } id && (existing.Stocks is null || existing.Stocks.All(e => e.Good != id)))
                .Select(x => new StationStockSave { Good = Map(x.Good)!.Value, Amount = x.Amount, Target = x.Target }).ToList();
            if (newRecipes.Count == 0 && newStocks.Count == 0) continue;
            existing.Recipes.AddRange(newRecipes.Select(CloneRecipe));
            if (newStocks.Count > 0) existing.Stocks = (existing.Stocks ?? new List<StationStockSave>()).Concat(newStocks).ToList();
            foreach (var st in s.Stations.Where(x => x.Type == dt.Key))
            {
                var fresh = new HashSet<int>();
                foreach (var r in newRecipes)
                {
                    st.Recipes.Add(CloneRecipe(r));
                    foreach (var g in r.In.Keys.Concat(r.Out.Keys))
                        if (st.Market.TryAdd(g, new StockSave { Amount = 50f, Target = 100f, Price = BasePrice(g) })) fresh.Add(g);
                }
                foreach (var x in newStocks)
                    if (fresh.Contains(x.Good) || !st.Market.ContainsKey(x.Good))
                        st.Market[x.Good] = new StockSave { Amount = x.Amount, Target = x.Target, Price = BasePrice(x.Good) };
            }
        }
    }

    static int NextGoodId(SaveGame s) => s.Goods.Count == 0 ? 1 : s.Goods.Max(g => g.Id) + 1;

    static RecipeSave CloneRecipe(RecipeSave r) => new() { Ticks = r.Ticks, In = new Dictionary<int, float>(r.In), Out = new Dictionary<int, float>(r.Out) };

    static void Upsert<T>(List<T> list, T item, Func<T, string> key)
    {
        int i = list.FindIndex(x => key(x) == key(item));
        if (i < 0) list.Add(item); else list[i] = item;
    }

    /// <summary>Hebt ältere Spielstände schrittweise auf das aktuelle Format. Bei Formatänderungen hier je Version einen Schritt ergänzen.</summary>
    static SaveGame Migrate(SaveGame s)
    {
        if (s.Version < 2) MigrateV1ToV2(s);
        if (s.Version < 3) MigrateV2ToV3(s);
        if (s.Version < 4) MigrateV3ToV4(s);
        if (s.Version < 5) MigrateV4ToV5(s);
        if (s.Version < 6) MigrateV5ToV6(s);
        if (s.Version < 7) MigrateV6ToV7(s);
        if (s.Version < 8) MigrateV7ToV8(s);
        if (s.Version < 9) MigrateV8ToV9(s);
        if (s.Version < 10) MigrateV9ToV10(s);
        if (s.Version < 11) MigrateV10ToV11(s);
        if (s.Version < 12) MigrateV11ToV12(s);
        if (s.Version < 13) MigrateV12ToV13(s);
        if (s.Version < 14) MigrateV13ToV14(s);
        if (s.Version < 15) MigrateV14ToV15(s);
        if (s.Version < 16) MigrateV15ToV16(s);
        // v17 (Phase 14: Planeten, Exportsenke, Warenkategorien) ist additiv; alte Stände laden ohne Planeten und Exportsenken (keine Migration, REGELN)
        if (s.Version < 17) s.Version = 17;
        return s;
    }
}
