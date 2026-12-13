namespace SpaceSim.Core.Model;

/// <summary>
/// Zuordnung der buchenden Core-Regel (Typname oder „Typ.Methode“) zur Geldverlauf-Kategorie. Nur Beschriftung; neue Buchungsstellen, die hier fehlen,
/// erscheinen als „Sonstiges“ mit der buchenden Stelle (Test <c>GeldverlaufTests</c> hält diese Liste klein).
/// </summary>
public static class MoneyAttributionTable
{
    /// <summary>Marker: Kategorie nach Vorzeichen (Ausgabe = Kauf, Einnahme = Verkauf).</summary>
    public const string BySign = "*sign";

    public static Dictionary<string, string> Build()
    {
        var d = new Dictionary<string, string>();
        void Add(string cat, params string[] keys) { foreach (var k in keys) d[k] = cat; }
        Add(MoneyCat.TradeBuy, "TradeActions.Buy");
        Add(MoneyCat.TradeSell, "TradeActions.Sell", "TradeActions.SellAll");
        Add(BySign, "TradeActions", "TradeService", "TradeJournal", "CargoTransfer");
        Add(BySign, "~PlayerLedger", "TraderSystem", "MinerSystem");
        Add(MoneyCat.Tax, "FleetLevy");
        Add(MoneyCat.Mission, "MissionSystem", "MissionRules", "PassengerMission", "TransportMission", "BountyMission", "EscortMission", "PatrolMission", "TowMission", "SmuggleMission", "ResearchMission", "ShipDeliveryMission", "DeliveryMission", "MissionService", "MissionBoardSystem");
        Add(MoneyCat.Bounty, "BountyService", "Bounties", "PlayerCombat");
        Add(MoneyCat.UpkeepShip, "UpkeepSystem.ShipUpkeep");
        Add(MoneyCat.UpkeepStation, "UpkeepSystem", "MaintenanceSystem", "Maintenance", "StationWear");
        Add(MoneyCat.UpkeepGov, "PlayerUpkeep", "PlayerUpkeepOrder", "EmpireBalance", "WelleF", "PlayerGovernment");
        Add(MoneyCat.Tax, "WelleC", "SectorTaxes", "WelleBState", "Wealth", "TaxService");
        Add(MoneyCat.Berth, "HangarSystem", "Hangar.BerthFee", "Hangar.ChargeBerth", "HangarService");
        Add(MoneyCat.Rent, "HangarSystem.ChargeRent", "Hangar", "RentalService");
        Add(MoneyCat.Fuel, "Refuel", "RefuelService", "TankerRescue", "WelleD", "FuelCommand", "SupplyCommand", "Rescue");
        Add(MoneyCat.Repair, "RepairService", "NpcRepair", "ModuleRepair", "StationRepair");
        Add(MoneyCat.Ammo, "Rearm", "RearmService", "Magazine", "Missiles");
        Add(MoneyCat.Build, "PlayerBuilding", "Construction", "ConstructionRules", "PlayerHq", "PlayerSeats", "Outposts", "BuildService", "PlayerBuildingRules");
        Add(MoneyCat.ShipBuy, "ShipPurchase", "ShipDealerService", "ShipDealers", "ShipStockService", "Blueprints", "DebugSpawn");
        Add(MoneyCat.Order, "PlayerShipOrders", "CapitalOrders", "PlayerShipOrderSystem");
        Add(MoneyCat.Module, "OutfitterService", "ShipUpgrade", "UpgradeService", "FitService", "Outfitter");
        Add(MoneyCat.Fine, "CourtService", "PlayerSurrender", "Wanted", "Arrest", "CrimeStanding", "SecuritySystem", "PoliceCommands", "ForceExecutors", "GateAccess", "Customs");
        Add(MoneyCat.Merc, "Mercenaries");
        Add(MoneyCat.Protection, "Protection");
        Add(MoneyCat.Donation, "Donations", "DonationService", "WelleB");
        Add(MoneyCat.Diplomacy, "Wars", "Politics", "Feuds", "CommsActions", "FeudActions", "SeatOfficeActions", "WelleI", "WelleO", "WelleN", "WelleL", "WelleK", "WelleOActions", "WelleIActions", "OfficeExpelAction", "Hail", "PlayerContest", "Seats", "SeatRelocation", "Tribute", "Treaty", "Bribe");
        Add(MoneyCat.Research, "ResearchService", "Research", "ResearchSystem");
        Add(MoneyCat.Service, "TaxiService", "StorageService", "Bars", "BarService", "BlackMarketService", "BlackMarketNpc", "IntelMarket", "FenceService", "CarrierService");
        Add(MoneyCat.Salvage, "Wrecks", "SalvageSystem", "Salvage", "FleetOpsExecutors", "TowingFleet", "Towing", "TowExecutor");
        Add(MoneyCat.Transfer, "PlayerStationFunding", "PlayerStationOperating", "PlayerBuilding.Transfer", "PlayerFleet", "DebugScreen");
        return d;
    }
}
