using SpaceSim.Core.Events;
using SpaceSim.Core.Combat;
using SpaceSim.Core.Persistence;
using System.Diagnostics;
using SpaceSim.Core.Content;
using SpaceSim.Core.Model;
using SpaceSim.Core.Simulation;
using SpaceSim.PlayerBot;

string? loadFile = null, saveFile = null, savePrefix = null; long saveAt = -1, saveEvery = 0, nextSave = 0;
string world = "tools/SpaceSim.PlayerBot/Content/world24.json", start = "miner", outDir = "spielerbot-out";
ulong seed = 11; long ticks = 2_000_000, every = 20_000;
var genArgs = new Dictionary<string, string>(StringComparer.Ordinal);   // Ausbau Punkt 18: Zufallsuniversum (Inhalt aus --world)
var genNames = new HashSet<string>(UniverseGeneratorOptions.OptionNames.Concat(new[] { "randomworld", "worldcode", "preset" }).Select(n => "--" + n));
for (int i = 0; i < args.Length; i++)
    switch (args[i])
    {
        case var g when genNames.Contains(g) && i + 1 < args.Length: genArgs[g[2..]] = args[++i]; break;
        case "--world": world = args[++i]; break;
        case "--start": start = args[++i]; break;
        case "--seed": seed = ulong.Parse(args[++i]); break;
        case "--ticks": ticks = long.Parse(args[++i]); break;
        case "--out": outDir = args[++i]; break;
        case "--every": every = long.Parse(args[++i]); break;
        case "--load": loadFile = args[++i]; break;
        case "--save-at": saveAt = long.Parse(args[++i]); saveFile = args[++i]; break;
        case "--save-every": saveEvery = long.Parse(args[++i]); savePrefix = args[++i]; break;
        case "--richgate": Empire.RichGate = double.Parse(args[++i]); break;
        case "--nocourt": Empire.NoCourt = true; break;
        case "--novertrag": Empire.NoTreaty = true; break;
        case "--fundbuffer": Empire.FundBuffer = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
        case "--richtick": Empire.RichTick = long.Parse(args[++i]); break;   // Bot 11: alte Zeitschranke (Tick ≥ N gilt als reich), Vorgabe aus
        case "--buildstall": Empire.BuildStall = long.Parse(args[++i]); break;   // Bot 11: Kriegsschranke „erst die Kette bauen“ endet nach N Ticks ohne Bauzug
        case "--oldbot11": Empire.RichGate = 9_999_999; Empire.RichTick = 500_000; Empire.OldBot11 = true; Bot.NoReachFilter = true; Empire.NoCourt = false; break;   // Vergleichslauf: Bot vor den fünf Verbesserungen
        case "--only": Empire.Only = args[++i]; break;
        case "--persector": Empire.PerSector = int.Parse(args[++i]); break;   // Welle K: Bot-Grenze eigener Stationen je Sektor (Vorgabe 4)
        case "--dominion": Empire.Dom = true; break;
        case "--domwar": Empire.DomWar = true; break;
        case "--banditonly": Empire.BanditOnly = true; Empire.BanditFirst = true; break;
        case "--austerity": Empire.Aus = true; Empire.AusMin = int.Parse(args[++i]); break;
        case "--ausinfl": Empire.AusInfl = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
        case "--nodonate": Empire.NoDonate = true; break;
        case "--banditfirst": Empire.BanditFirst = true; break;
        case "--domshare": Empire.DomShare = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
        case "--domforemen": Empire.DomForemen = int.Parse(args[++i]); break;
        case "--mixed": Empire.Dom = true; Empire.DomWar = true; Empire.MilOn = true; Empire.Mixed = true; Empire.RetreatHull = 0.5f; break;
        case "--s4": Empire.S4 = true; Empire.Dom = true; Empire.DomWar = true; Empire.MilOn = true; Empire.Mixed = true; Empire.RetreatHull = 0.5f; break;
        case "--supply": Empire.Supply = true; break;
        case "--needbig": Empire.NeedBig = int.Parse(args[++i]); break;
        case "--noflood": Empire.NoFlood = true; break;
        case "--refinery": Empire.Refinery = true; break;
        case "--haulerfb": Empire.HaulerFallback = true; break;
        case "--flagswaps": Empire.FlagSwapMax = int.Parse(args[++i]); break;
        case "--stripcap": Empire.StripCap = int.Parse(args[++i]); break;
        case "--cleanup": Empire.Cleanup = true; break;
        case "--cleanupauto": Empire.CleanupAuto = long.Parse(args[++i]); break;
        case "--hqpolicy": Empire.HqPolicy = args[++i]; break;
        case "--cleanupat": Empire.CleanupAt = long.Parse(args[++i]); break;
        case "--seccap": Empire.SecCap = int.Parse(args[++i]); break;
        case "--warcap": Empire.WarCap = int.Parse(args[++i]); break;
        case "--peaceextras": Empire.PeaceExtras = true; break;
        case "--nofund": Empire.NoFund = true; break;
        case "--focus": Empire.FocusNames = args[++i].Split(',').ToList(); break;
        case "--defense": Empire.Defense = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
        case "--diverse": Empire.Diverse = true; break;
        case "--nostop": Empire.NoStop = true; break;
        case "--ziel": Empire.GoalStop = true; Empire.NoCourt = true; break;   // Stopp, sobald Kasse >= 10 Mio, >= 5 eigene Sektoren und eigenes HQ
        case "--nowellej": Empire.WelleJBot = false; break;   // Welle J: alter Bot (kein Rumpf-Feldzug, Banditen nur per Krieg, --noflood ohne Bauschiffe)
        case "--sinks": Empire.Sinks = true; break;
        case "--sinkreserve": Empire.SinkReserve = float.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture); break;
        case "--nowellei": Empire.WelleIBot = false; break;
        case "--nowellep": Empire.WelleP = false; break;
        case "--nowelleq": Empire.WelleQ = false; break;
        case "--noweller": Empire.WelleR = false; break;   // Welle R: alter Bot (baut auch in Sektoren von Gegnern, zählt Verträge als Eingliederung)   // Welle Q: alter Bot (feste Grenze im Wirtschaftsmodus)   // Welle P: alter Bot (Rückzug bei „NoAmmo > Fired“, Leihschiff als Flaggschiff)   // Welle I: alter Bot (kein Eingliedern/Stationskauf, Ende bei 10 Sektoren)
        case "--nomuster": Empire.Muster = false; break;   // Welle G: alter Weg (Angriff einzeln)
        case "--capfleet": Bot.CapFleet = true; break;
        case "--hunter": Hunter.On = true; break;
        case "--mix": Hunter.Mix = true; Hunter.MixAt = long.Parse(args[++i]); break;
    }
// Welle J: unbekannte Schalter abweisen (Test 5 lief mit „--dom“ unbemerkt in einen Krieg)
{
    var known = new HashSet<string>(genNames) { "--world", "--start", "--seed", "--ticks", "--out", "--every", "--load", "--save-at", "--save-every", "--richgate", "--richtick", "--buildstall", "--oldbot11", "--nocourt", "--novertrag", "--fundbuffer", "--only",
        "--dominion", "--domwar", "--banditonly", "--austerity", "--ausinfl", "--nodonate", "--banditfirst", "--domshare", "--domforemen", "--mixed", "--s4",
        "--supply", "--needbig", "--noflood", "--refinery", "--haulerfb", "--flagswaps", "--stripcap", "--cleanup", "--cleanupauto", "--hqpolicy", "--cleanupat",
        "--warcap", "--seccap", "--persector", "--peaceextras", "--diverse", "--nofund", "--focus", "--defense", "--nostop", "--ziel", "--nowellei", "--nomuster", "--capfleet", "--hunter", "--mix", "--wellec", "--welled", "--wellef", "--welleg",
        "--welleh2", "--wellej", "--nowellej", "--noh12", "--probe3", "--sites", "--run", "--fuelreport", "--fightreport", "--shelfreport", "--sectorreport",
        "--wellem", "--expel", "--wlreport", "--opexp", "--noop", "--wellen", "--welleo", "--wellep", "--welleq", "--nowellep", "--nowelleq", "--sinks", "--sinkreserve", "--upall", "--upto", "--noup", "--atkprobe", "--yardprobe", "--flowprobe", "--mineprobe", "--treasuryprobe", "--weller", "--noweller", "--rcut", "--warprobe", "--probe", "--catalog", "--shiptable", "--evlog", "--pricereport", "--founding" };
    var bad = args.Where(a => a.StartsWith("--", StringComparison.Ordinal) && !known.Contains(a)).ToList();
    if (bad.Count > 0) { Console.Error.WriteLine($"Unbekannte Schalter: {string.Join(", ", bad)}"); Environment.Exit(64); }
}
Directory.CreateDirectory(outDir); Empire.S4Out = outDir;
var genOptions = UniverseGeneratorOptions.FromArgs(genArgs);
if (genOptions is not null) Console.WriteLine($"Zufallsuniversum: {genOptions.Normalized().Describe()}");
var def = genOptions is not null ? UniverseGenerator.Generate(genOptions, File.ReadAllText(world)) : WorldBuilder.Parse(File.ReadAllText(world));
var u = loadFile is null ? WorldBuilder.Build(def, seed, start) : SaveGameJson.Read(File.ReadAllText(loadFile)).Universe;
// Baustellen-Paket: der Bot gründet Behörde/Sitz/HQ/Büro noch sofort fertig (kein Baustellenweg) — Gründungs-Baustellen nur mit --founding (dann ohne Gewähr)
if (!args.Contains("--founding")) u.Rules.FoundingSites = false;
// Welle C: ein älterer Spielstand trägt seine gespeicherten Regeln (ohne Welle C) — mit --wellec gelten die Welle-C-Regeln der Welt-Datei
if (args.Contains("--wellec") && def.Rules is { } wr)
{
    var ur = u.Rules;
    ur.PlayerSectorTaxes = wr.PlayerSectorTaxes; ur.PlayerSectorTaxShare = wr.PlayerSectorTaxShare; ur.PlayerUpkeepPriority = wr.PlayerUpkeepPriority; ur.PlayerUpkeepReserveTicks = wr.PlayerUpkeepReserveTicks;
    ur.PlayerUpkeepWarnDays = wr.PlayerUpkeepWarnDays; ur.PlayerStandingFloor = wr.PlayerStandingFloor; ur.PlayerStandingRecoveryPerDay = wr.PlayerStandingRecoveryPerDay;
    ur.PlayerStandingSoftReasons = new List<string>(wr.PlayerStandingSoftReasons); ur.PlayerSeatContested = wr.PlayerSeatContested;
}
// Welle D: wie --wellec die Welle-D-Regeln der Welt-Datei auf einen älteren Spielstand
if (args.Contains("--welled") && def.Rules is { } wdr)
{
    var ur = u.Rules;
    ur.IdleShelfKeepLargeYard = wdr.IdleShelfKeepLargeYard; ur.IdleShelfKeepKeys = new List<string>(wdr.IdleShelfKeepKeys);
    ur.PlayerStationFunding = wdr.PlayerStationFunding; ur.PlayerStationFundPerDay = wdr.PlayerStationFundPerDay;
    ur.PlayerStationAmmoTarget = wdr.PlayerStationAmmoTarget; ur.PlayerStationMissileTarget = wdr.PlayerStationMissileTarget;
    ur.FleetSupply = wdr.FleetSupply; ur.FleetSupplyRange = wdr.FleetSupplyRange; ur.FleetSupplyTicks = wdr.FleetSupplyTicks;
    ur.PlayerMinerFuelCost = wdr.PlayerMinerFuelCost; ur.PlayerTankReserve = wdr.PlayerTankReserve; ur.PlayerWaitForSupplier = wdr.PlayerWaitForSupplier;
}
// Welle F: wie --welled die Welle-F-Regeln (und den Steueranteil) der Welt-Datei auf einen älteren Spielstand
if (args.Contains("--wellef") && def.Rules is { } wfr)
{
    var ur = u.Rules;
    ur.PlayerSectorTaxShare = wfr.PlayerSectorTaxShare; ur.PlayerGovernmentMaintenanceShare = wfr.PlayerGovernmentMaintenanceShare;
    ur.PlayerFuelPriority = wfr.PlayerFuelPriority; ur.PlayerFuelDebtLimit = wfr.PlayerFuelDebtLimit; ur.PlayerStrandedWaitTicks = wfr.PlayerStrandedWaitTicks;
    ur.WarBrokeTicks = wfr.WarBrokeTicks; ur.WarBrokeMaxTicks = wfr.WarBrokeMaxTicks;
}
// Welle G: wie --wellef die Welle-G-Regeln der Welt-Datei auf einen älteren Spielstand
if (args.Contains("--welleg") && def.Rules is { } wgr)
{
    var ur = u.Rules;
    ur.SiegeMuster = wgr.SiegeMuster; ur.SiegeMusterShare = wgr.SiegeMusterShare; ur.SiegeMusterTicks = wgr.SiegeMusterTicks; ur.SiegeMusterMargin = wgr.SiegeMusterMargin;
    ur.BanditSeatFalls = wgr.BanditSeatFalls; ur.BanditSeatCostFactor = wgr.BanditSeatCostFactor; ur.BanditSeatRebuildTicks = wgr.BanditSeatRebuildTicks;
    ur.CapitalCooldownFromLoss = wgr.CapitalCooldownFromLoss; ur.SupplyAllGoods = wgr.SupplyAllGoods; ur.OwnStationsAlwaysTrade = wgr.OwnStationsAlwaysTrade;
}
// Welle H2: Vergleichslauf ohne Durchgangsrecht (H2) und ohne Contest-Tagesdeckel (H1); --welleh2 setzt die ehrliche Befehlsgrenze der Welt-Datei auf einen älteren Spielstand
if (args.Contains("--noh12")) { u.Rules.PlayerTransitRight = false; u.Rules.PlayerContestLossPerDay = 0f; }
if (args.Contains("--welleh2") && def.Rules is { } wh2r) u.Rules.FleetCapacityHonest = wh2r.FleetCapacityHonest;
// Welle J: ein älterer Spielstand trägt seine gespeicherten Regeln — mit --wellej gelten die Welle-J-Regeln der Welt-Datei
if (args.Contains("--wellej") && def.Rules is { } wjr)
{
    u.Rules.AnnexWithForeignSeat = wjr.AnnexWithForeignSeat; u.Rules.PlayerBuildBanditSectors = wjr.PlayerBuildBanditSectors;
    u.Rules.RevengeWars = wjr.RevengeWars; u.Rules.RevengeWarWarWeight = wjr.RevengeWarWarWeight; u.Rules.RevengeWarInfluenceWeight = wjr.RevengeWarInfluenceWeight;
    u.Rules.RevengeWarMinGrievance = wjr.RevengeWarMinGrievance; u.Rules.RevengeWarStrengthRatio = wjr.RevengeWarStrengthRatio; u.Rules.RevengeWarCooldownTicks = wjr.RevengeWarCooldownTicks;
    u.Rules.FollowGiveUp = wjr.FollowGiveUp; u.Rules.FollowGiveUpTries = wjr.FollowGiveUpTries; u.Rules.SeatStableTicks = wjr.SeatStableTicks;
}
// Welle M: ein älterer Spielstand trägt seine gespeicherten Regeln — mit --wellem gelten die Welle-M-Regeln der Welt-Datei
if (args.Contains("--wellem") && def.Rules is { } wmr)
{
    var ur = u.Rules;
    ur.AiAnnex = wmr.AiAnnex; ur.AiAnnexGraceTicks = wmr.AiAnnexGraceTicks; ur.AiAnnexWarMemoryTicks = wmr.AiAnnexWarMemoryTicks; ur.AiAnnexPriceFactor = wmr.AiAnnexPriceFactor;
    ur.Coalition = wmr.Coalition; ur.CoalitionFormShare = wmr.CoalitionFormShare; ur.CoalitionBreakShare = wmr.CoalitionBreakShare; ur.CoalitionMinSectors = wmr.CoalitionMinSectors;
    ur.CoalitionMinMembers = wmr.CoalitionMinMembers; ur.CoalitionCooldownTicks = wmr.CoalitionCooldownTicks; ur.CoalitionRelationLoss = wmr.CoalitionRelationLoss;
    ur.CoalitionDeclareDelayTicks = wmr.CoalitionDeclareDelayTicks; ur.CoalitionWarCooldownTicks = wmr.CoalitionWarCooldownTicks; ur.CoalitionStrengthRatio = wmr.CoalitionStrengthRatio;
    ur.CoalitionMinWarTicks = wmr.CoalitionMinWarTicks; ur.CoalitionMaxPlayerWars = wmr.CoalitionMaxPlayerWars;
    ur.AiFleetScaling = wmr.AiFleetScaling; ur.AiFleetStrengthPerWarship = wmr.AiFleetStrengthPerWarship; ur.AiFleetMaxWarships = wmr.AiFleetMaxWarships;
    ur.AiFleetStrengthPerCapital = wmr.AiFleetStrengthPerCapital; ur.AiFleetMaxCapital = wmr.AiFleetMaxCapital; ur.AiFleetCapitalCooldownTicks = wmr.AiFleetCapitalCooldownTicks;
}
// Welle N: mit --wellen gelten die Welle-N-Regeln der Welt-Datei auch für einen älteren Spielstand
if (args.Contains("--wellen") && def.Rules is { } wnr)
{
    var ur = u.Rules;
    ur.GuardsSideAware = wnr.GuardsSideAware; ur.RevengeChecksWar = wnr.RevengeChecksWar; ur.PlayerSectorHoldTicks = wnr.PlayerSectorHoldTicks; ur.PlayerSectorHoldMargin = wnr.PlayerSectorHoldMargin;
    ur.PoliceNoCapital = wnr.PoliceNoCapital; ur.PlayerSectorFollowsShip = wnr.PlayerSectorFollowsShip; ur.PlayerContestLockMaxRelation = wnr.PlayerContestLockMaxRelation;
    ur.CoalitionNeedsGrowth = wnr.CoalitionNeedsGrowth; ur.CoalitionStaleWars = wnr.CoalitionStaleWars; ur.PlayerAnnexPriority = wnr.PlayerAnnexPriority; ur.PlayerAnnexPriorityTicks = wnr.PlayerAnnexPriorityTicks;
    ur.YardRescue = wnr.YardRescue; ur.YardRescueTicks = wnr.YardRescueTicks; ur.YardRescueCashShare = wnr.YardRescueCashShare; ur.TraderFundPlayerYards = wnr.TraderFundPlayerYards;
    ur.PlayerStationOperating = wnr.PlayerStationOperating; ur.PlayerStationOperatingShare = wnr.PlayerStationOperatingShare; ur.PlayerStationOperatingPerDay = wnr.PlayerStationOperatingPerDay;
    ur.PlayerFiscalSmooth = wnr.PlayerFiscalSmooth; ur.PlayerFiscalFollowPerDay = wnr.PlayerFiscalFollowPerDay;
}
// Welle O: mit --welleo gelten die Welle-O-Regeln der Welt-Datei auch für einen älteren Spielstand
if (args.Contains("--welleo") && def.Rules is { } wor)
{
    var ur = u.Rules;
    ur.CoalitionGrowthPerCoalition = wor.CoalitionGrowthPerCoalition; ur.AnnexTreaty = wor.AnnexTreaty; ur.TreatyMaxSectors = wor.TreatyMaxSectors; ur.TreatyMinRelation = wor.TreatyMinRelation;
    ur.TreatyStrengthRatio = wor.TreatyStrengthRatio; ur.TreatyGovernmentShare = wor.TreatyGovernmentShare; ur.TreatyGrievanceShare = wor.TreatyGrievanceShare;
    ur.PlayerEconomyInfluenceFactor = wor.PlayerEconomyInfluenceFactor; ur.BanditPunitiveExpedition = wor.BanditPunitiveExpedition;
    ur.YardKeepConstructionKeys = new List<string>(wor.YardKeepConstructionKeys); ur.YardKeepConstructionTarget = wor.YardKeepConstructionTarget;
    ur.TraderFundGrants = wor.TraderFundGrants; ur.TraderGrantMedian = wor.TraderGrantMedian; ur.TraderGrantPerDay = wor.TraderGrantPerDay; ur.EndgameYardModuleTarget = wor.EndgameYardModuleTarget;
    ur.PrestigeCosts = new List<float>(wor.PrestigeCosts); ur.PrestigeInfluence = wor.PrestigeInfluence; ur.PrestigeSecurity = wor.PrestigeSecurity; ur.PrestigeHoldMargin = wor.PrestigeHoldMargin;
    ur.ResearchBuyFactor = wor.ResearchBuyFactor; ur.ResearchBuyPoints = wor.ResearchBuyPoints;
    ur.StationUpgradeCosts = new List<float>(wor.StationUpgradeCosts); ur.StationUpgradeProduction = wor.StationUpgradeProduction;
}
// Welle P: mit --wellep gelten die Welle-P-Regeln der Welt-Datei auch für einen älteren Spielstand
if (args.Contains("--wellep") && def.Rules is { } wpr)
{
    var ur = u.Rules;
    ur.TreatyAtDonationCap = wpr.TreatyAtDonationCap; ur.TreatyMaxSectorsP = wpr.TreatyMaxSectorsP; ur.TreatyExtraSectorPrice = wpr.TreatyExtraSectorPrice;
    ur.TreatySectorStrength = wpr.TreatySectorStrength; ur.TreatyStationStrength = wpr.TreatyStationStrength; ur.TreatyStrengthRatioP = wpr.TreatyStrengthRatioP;
    ur.PlayerEconomyInfluenceGraded = wpr.PlayerEconomyInfluenceGraded; ur.PlayerEconomyInfluenceFactorP = wpr.PlayerEconomyInfluenceFactorP;
    ur.PlayerContestCounterCooldown = wpr.PlayerContestCounterCooldown; ur.PlayerContestCounterTotal = wpr.PlayerContestCounterTotal;
    ur.TraderGrantMedianP = wpr.TraderGrantMedianP; ur.TraderGrantPerDayP = wpr.TraderGrantPerDayP; ur.TraderGrantTarget = wpr.TraderGrantTarget; ur.TraderGrantRescueBelow = wpr.TraderGrantRescueBelow;
    ur.AnnexKeepsAuthorities = wpr.AnnexKeepsAuthorities; ur.StationUpgradeProductionP = wpr.StationUpgradeProductionP;
    ur.StationUpgradeHullShare = wpr.StationUpgradeHullShare; ur.CoalitionBreakTicks = wpr.CoalitionBreakTicks;
}
// Welle Q: mit --welleq gelten die Welle-Q-Regeln der Welt-Datei auch für einen älteren Spielstand
if (args.Contains("--welleq") && def.Rules is { } wqr)
{
    var ur = u.Rules;
    ur.TraderGrantFirms = wqr.TraderGrantFirms; ur.BanditPunitiveStations = wqr.BanditPunitiveStations; ur.StationUpgradeCostsQ = new List<float>(wqr.StationUpgradeCostsQ);
    ur.TreatyCoalitionGraceTicks = wqr.TreatyCoalitionGraceTicks; ur.TreatyMaxSectorsQ = wqr.TreatyMaxSectorsQ; ur.CoalitionGrowthTheirWars = wqr.CoalitionGrowthTheirWars;
    ur.AnnexAuthorityAlways = wqr.AnnexAuthorityAlways; ur.EconomyInfluenceKeepsOwned = wqr.EconomyInfluenceKeepsOwned;
}
// Welle R: mit --weller gelten die Welle-R-Regeln der Welt-Datei auch für einen älteren Spielstand
if (args.Contains("--weller") && def.Rules is { } wrr)
{
    var ur = u.Rules;
    ur.StationUpgradeHonest = wrr.StationUpgradeHonest; ur.StationUpgradePausedLimit = wrr.StationUpgradePausedLimit; ur.StationUpgradeStarvedLimit = wrr.StationUpgradeStarvedLimit;
    ur.StationUpgradeMaintenanceCut = wrr.StationUpgradeMaintenanceCut; ur.TraderFundMineFloorShare = wrr.TraderFundMineFloorShare; ur.TraderFundMineNeedsWork = wrr.TraderFundMineNeedsWork;
    ur.CoalitionSparesFriends = wrr.CoalitionSparesFriends; ur.BanditNoTaxWithoutSeat = wrr.BanditNoTaxWithoutSeat;
}
if (Array.IndexOf(args, "--rcut") is var rci && rci >= 0) u.Rules.StationUpgradeMaintenanceCut = float.Parse(args[rci + 1], System.Globalization.CultureInfo.InvariantCulture);   // Welle R: Wartungsabschlag je Stufe (Messung)
if (Array.IndexOf(args, "--probe3") is var p3 && p3 >= 0) { Probe3.Run(u, args[p3 + 1], seed, outDir); return; }
if (Array.IndexOf(args, "--opexp") is var ope && ope >= 0)   // Test 49: Betriebsgeld-Missbrauchsprobe — reine Simulation ab Spielstand, kein Bot; Summen Spieler (Kasse + Stationskassen) und Welt
{
    if (args.Contains("--noop")) u.Rules.PlayerStationOperating = false;
    if (args.Contains("--noup")) { WelleOState.Of(u).Upgrades.Clear(); Console.WriteLine("Ausbau auf 0 zurückgesetzt"); }
    if (args.Contains("--upall")) { int nu = 0; foreach (var st in u.StationsById().Where(s => StationUpgrades.Applies(u, s))) { int lv0 = StationUpgrades.LevelOf(u, st.Id); WelleOState.Of(u).Upgrades[st.Id.Value] = StationUpgrades.MaxLevel(u); nu++; } Console.WriteLine($"Ausbau Stufe {StationUpgrades.MaxLevel(u)} gesetzt an {nu} Stationen"); }
    if (Array.IndexOf(args, "--upto") is var upi && upi >= 0)   // Welle Q (B3): alle eigenen Wirtschaftsstationen auf Stufe N (Ertrag je Stufe messen)
    {
        int lvq = Math.Min(int.Parse(args[upi + 1]), StationUpgrades.MaxLevel(u)); int nq = 0; double costq = 0;
        foreach (var st in u.StationsById().Where(s => StationUpgrades.Applies(u, s)))
        {
            for (int l = StationUpgrades.LevelOf(u, st.Id); l < lvq; l++) { costq += StationUpgradeCosts.CostOf(u, st, l + 1); }
            WelleOState.Of(u).Upgrades[st.Id.Value] = lvq; nq++;
        }
        Console.WriteLine($"Ausbau Stufe {lvq} gesetzt an {nq} Stationen, Kosten nach geltender Regel {costq:0} Cr");
    }
    {   // Welle Q (B3): Ertragsschätzung der nächsten Stufe (Obergrenze) gegen die Messung
        double est = 0; int ne = 0; var mk = new StationUpgradeCosts.Market(u);
        foreach (var st in u.StationsById().Where(s => StationUpgrades.Applies(u, s))) { est += StationUpgradeCosts.NextGainPerHour(u, st, mk); ne++; }
        Console.WriteLine($"Schätzung Mehrertrag nächste Stufe: {est:0} Cr/h über {ne} Stationen ({est / (SimClock.TicksPerSecond * 3600.0):0.00} Cr/Tick)");
        // Welle R (R1): ehrliche Anzeige — Mehrabsatz nur ohne Pause/Mangel, dazu die Wartungsersparnis
        double hon = 0, save = 0; var lim = new SortedDictionary<string, int>();
        foreach (var st in u.StationsById().Where(s => StationUpgrades.Applies(u, s)))
        {
            var (g, l) = StationUpgradeR.SalesGain(u, st, mk); hon += g; save += StationUpgradeR.NextSavingPerHour(u, st);
            var k = l ?? "Absatz"; lim[k] = lim.GetValueOrDefault(k) + 1;
        }
        Console.WriteLine($"Welle R: ehrlicher Mehrabsatz {hon:0} Cr/h, Wartungsersparnis nächste Stufe {save:0} Cr/h; Gründe: {string.Join(", ", lim.Select(kv => $"{kv.Key} {kv.Value}"))}");
    }
    long n = long.Parse(args[ope + 1]);
    (double w, double sc, double ai, double npcSt, double tot, double tre) Snap()
    {
        double w = u.PlayerWallet.Credits;
        double sc = u.Stations.Values.Where(st => st.Owner == u.PlayerActor).Sum(st => (double)st.Credits);
        double ai = u.Ships.Values.Where(sh => sh.IsEconomyAi).Sum(sh => (double)sh.Credits);
        double ns = u.Stations.Values.Where(st => st.Owner != u.PlayerActor).Sum(st => (double)st.Credits);
        double tr = u.Actors.Values.Where(a => a.Id != u.PlayerActor).Sum(a => (double)a.Treasury.Credits);
        return (w, sc, ai, ns, w + sc + ai + ns + tr, tr);
    }
    double moved = 0, maintRefund = 0, maintUnpaid = 0;
    u.Events.Raised += e => { if (e is SpaceSim.Core.Events.TreasuryUpkeep tu && tu.Actor == u.PlayerActor && tu.Purpose == "maintenance") { maintRefund += tu.Amount; maintUnpaid += tu.Unpaid; } };   // Welle R (R1b)
    u.Events.Raised += e => { if (e is SpaceSim.Core.Events.StationCashMoved m && u.Stations.TryGetValue(m.Station, out var st) && st.Owner == u.PlayerActor) moved += m.Amount; };
    var a0 = Snap();
    var runner = new SimulationRunner();
    for (long t = 0; t < n; t += 1000) runner.Run(u, (int)Math.Min(1000, n - t));
    var a1 = Snap();
    Console.WriteLine($"opexp tick {u.Tick} noop={args.Contains("--noop")}: Betriebsgeld bewegt {moved:0}; Instandhaltung erstattet {maintRefund:0} Cr (offen {maintUnpaid:0})");
    Console.WriteLine($"  Spielerkasse {a0.w:0} -> {a1.w:0} ({a1.w - a0.w:+0;-0}); Spielerstationen-Kassen {a0.sc:0} -> {a1.sc:0} ({a1.sc - a0.sc:+0;-0}); Spieler gesamt {a0.w + a0.sc:0} -> {a1.w + a1.sc:0} ({a1.w + a1.sc - a0.w - a0.sc:+0;-0})");
    Console.WriteLine($"  KI-Schiffe {a0.ai:0} -> {a1.ai:0}; NPC-Stationen {a0.npcSt:0} -> {a1.npcSt:0}; NPC-Kassen {a0.tre:0} -> {a1.tre:0}; Welt gesamt {a0.tot:0} -> {a1.tot:0} ({a1.tot - a0.tot:+0;-0})");
    var wcs = u.Stations.Values.Where(st => PlayerStationOperating.Applies(u, st)).ToList();
    var cashes = wcs.Select(st => st.Credits).OrderBy(x => x).ToList();
    Console.WriteLine($"  Betriebsgeld-Stationen {wcs.Count}, Median-Kasse {(cashes.Count > 0 ? cashes[cashes.Count / 2] : 0):0}, unter halbem Ziel {wcs.Count(st => st.Credits < PlayerStationOperating.Target(u, st) * 0.5f)}, Ziel-Summe {wcs.Sum(st => (double)PlayerStationOperating.Target(u, st)):0}");
    return;
}
if (args.Contains("--wlreport"))   // Test 34: Welle-K/L/M-Zeilen eines Spielstands (Händlerfonds, Fiskalbremse, Büros, Koalition)
{
    Console.WriteLine($"Tick {u.Tick} Kasse {u.PlayerWallet.Credits:0}");
    Console.WriteLine(TraderFund.Line(u));
    Console.WriteLine(PlayerFiscalReference.Line(u));
    Console.WriteLine($"PlayerFiscal.Factor {PlayerFiscal.Factor(u):0.000}");
    var offs = PlayerHostOffices.Foreign(u);
    Console.WriteLine($"Fremde Büros in Spielersektoren: {offs.Count} — " + string.Join(", ", offs.Select(o => $"{o.Name} ({u.ActorName(o.Owner)})")));
    var freeTr = u.Ships.Values.Where(sh => sh.IsEconomyAi && sh.Role == ShipRole.Trader).ToList();
    Console.WriteLine($"KI-Händler {freeTr.Count}, Geld Summe {freeTr.Sum(x => x.Credits):0}, Median {(freeTr.Count > 0 ? freeTr.Select(x => x.Credits).OrderBy(x => x).ElementAt(freeTr.Count / 2) : 0):0}");
    foreach (var f in u.NpcFactionIds()) Console.WriteLine($"  Fraktion {f.Value} {u.ActorName((ActorId)f)}: Kasse {u.Actors[(ActorId)f].Treasury.Credits:0}");
    return;
}
if (args.Contains("--sites"))
{
    if (args.Contains("--run")) new SimulationRunner().Run(u, 60);
    foreach (var st in PlayerBuilding.OwnSites(u))
    {
        var sec = u.Sectors[st.Sector]; var site = st.Site!;
        Console.WriteLine($"Baustelle {st.Id.Value} {site.TypeKey} in {sec.Name} (Besitzer {sec.Owner.Value}) seit {site.StartedTick}, Fortschritt {site.LastProgressTick}, blockiert seit {site.BlockedSince}, Bauschiff {site.Builder.Value}, Montage {site.AssemblyTicks} Treuhand {st.Credits:0.0}");
        foreach (var kv in site.Required) Console.WriteLine($"   {u.Goods[kv.Key].Name}: {st.Stock(kv.Key).Amount:0.0000}/{kv.Value:0.0000} fehlt {site.Missing(st, kv.Key):0.0000}");
    }
    foreach (var f in PlayerFleet.Owned(u).Where(x => x.ModelKey == "foreman")) Console.WriteLine($"Bauschiff {f.Id.Value} in {u.Sectors[f.Sector].Name} Befehl {f.Command?.GetType().Name} Ladung {f.UsedVolume(u):0} Kasse {f.Credits:0} Tick {u.Tick} Pos {f.Position.X:0},{f.Position.Y:0} Transit {(f.Transit is null ? "nein" : "ja")} Order {f.Order?.GetType().Name} Treibstoff {f.TotalFuel:0}/{f.Stats.FuelCapacity:0} Bauplatz-Abstand {PlayerBuilding.OwnSites(u).Select(x => Vec2.Distance(f.Position, x.Position)).DefaultIfEmpty(-1).Min():0}");
    return;
}
if (args.Contains("--pricereport"))   // Test 19: Preise/Warenwege je Gut aus einem Spielstand (nach 200 Ticks Takt)
{
    new SimulationRunner().Run(u, 200);
    var sn = SpaceSim.Core.Diagnostics.EconomyStats.Snapshot(u);
    foreach (var g in sn.Goods.OrderBy(x => x.PriceRatio)) Console.WriteLine($"{g.Name,-24} Ø {g.PriceRatio:0.00}x Basis, Bestand {g.TotalStock:0}");
    int mine = u.StationsById().Count(s => s.Owner == u.PlayerActor), npc = u.StationsById().Count(s => s.Owner != u.PlayerActor && !s.IsBuildSite && s.Market.Count > 0);
    Console.WriteLine($"Stationen mit Markt: Spieler {mine}, andere {npc}; Händler/Schürfer KI: {u.Ships.Values.Count(s => s.IsEconomyAi && s.Role == ShipRole.Trader)}/{u.Ships.Values.Count(s => s.IsEconomyAi && s.Role == ShipRole.Miner)}");
    return;
}
if (args.Contains("--fuelreport"))
{
    foreach (var g in u.Goods.Values.Where(g => g.Category == "fuel"))
    {
        Console.WriteLine($"Treibstoff {g.Name} (id {g.Id.Value}, Basis {g.BasePrice})");
        foreach (var st in u.StationsById().Where(s => s.Market.ContainsKey(g.Id)))
        { var e = st.Market[g.Id]; Console.WriteLine($"  {st.Name} [{u.Sectors[st.Sector].Name}] Bestand {e.Amount:0}/{e.Target:0} Preis {e.Price:0.0} Kasse {st.Credits:0} verkauft:{st.Produces(g.Id)}"); }
    }
    foreach (var sh in PlayerFleet.Owned(u).OrderBy(s => s.Id.Value))
        Console.WriteLine($"Schiff #{sh.Id.Value} {sh.ModelKey} {sh.Role} Befehl {sh.Command?.GetType().Name} Sektor {u.Sectors[sh.Sector].Name} Tank {sh.TotalFuel:0}/{sh.Stats.FuelCapacity:0} Kasse {sh.Credits:0} angedockt {sh.DockedAt.Value}");
    return;
}
if (args.Contains("--fightreport"))
{
    Console.WriteLine($"Tick {u.Tick} Aktives Schiff #{u.PlayerShip.Value} Kriege: {string.Join(", ", u.Wars.Select(w => w.A.Value + "-" + w.B.Value))}");
    foreach (var f in u.Fights.Encounters) { Console.WriteLine($"Gefecht {f.Id} {f.Cause} Sektor {u.Sectors[f.Sector].Name} seit {f.StartTick} Station {f.Station.Value} Teilnehmer {string.Join(",", f.Participants.Select(p => (p.Side == 0 ? "A" : "B") + p.Ship.Value + (p.Active ? "" : "(raus)")))}"); }
    foreach (var p in u.PendingEncounters) Console.WriteLine($"Warnung gegen {p.Target.Value}");
    return;
}
if (args.Contains("--shelfreport"))   // Welle D: Regalwaren eigener Stationen (Bestand/Ziel/Preis/Kasse)
{
    if (args.Contains("--run")) new SimulationRunner().Run(u, 2000);
    foreach (var st in u.StationsById().Where(x => !x.IsBuildSite && x.Owner == u.PlayerActor))
    {
        var shelves = st.Market.Where(kv => st.IsStockOnly(kv.Key)).Select(kv => $"{u.Goods[kv.Key].Key} {kv.Value.Amount:0.#}/{kv.Value.Target:0.#} @{kv.Value.Price:0.0}");
        Console.WriteLine($"{st.Name} [{st.TypeKey}] {u.Sectors[st.Sector].Name} Kasse {st.Credits:0} Dienste {string.Join(",", u.StationTypes[st.TypeKey].Services)} | {string.Join("; ", shelves)}");
    }
    Console.WriteLine($"Kasse Spieler {u.PlayerWallet.Credits:0}");
    return;
}
if (args.Contains("--sectorreport"))
{
    foreach (var sec in u.Sectors.Values.OrderBy(x => x.Id.Value))
        Console.WriteLine($"Sektor {sec.Id.Value} {sec.Name} Besitzer {(sec.Owner == u.PlayerFaction ? "SPIELER" : sec.Owner.Value.ToString())} Stufe {sec.Control} Sperrstufe {sec.Access.EntryLevel} gegen {sec.Access.Against?.Value} Einfluss {string.Join(" ", sec.Influence.Select(kv => $"{kv.Key.Value}:{kv.Value:0.00}"))} Stationen {sec.Stations.Count(id => u.Stations.TryGetValue(id, out var st) && st.Owner == u.PlayerActor)}/{sec.Stations.Count}");
    var own = PlayerFleet.Owned(u);
    Console.WriteLine($"Schiffe {own.Count}; ohne Befehl {own.Count(x => x.Command is null)}; nach Modell/Befehl:");
    foreach (var g in own.GroupBy(x => x.ModelKey + " / " + (x.Command?.GetType().Name ?? "-")).OrderByDescending(g => g.Count())) Console.WriteLine($"  {g.Key}: {g.Count()}");
    Console.WriteLine($"Befehlskapazität {Commands.Capacity(u, u.PlayerActor)}");
    return;
}
if (args.Contains("--atkprobe"))
{
    var comms = SpaceSim.Core.Comms.CommsActions.Default();
    var runner = new SimulationRunner(); runner.Run(u, 10);
    var f = u.NpcFactionIds().First(x => x.Value == 3);
    var st = u.StationsById().First(x => !x.IsBuildSite && u.FactionOf(x) == f && u.Sectors[x.Sector].Owner == f && u.StationTypes[x.TypeKey].Government == GovernmentKind.None && !StationProtection.IsHideout(u, x));
    var ships = PlayerFleet.Owned(u).Where(x => x.Id != u.PlayerShip && x.Has(Capability.Combat) && u.ShipModels.TryGetValue(x.ModelKey, out var m) && m.Jobs.Count == 0).OrderByDescending(x => x.Stats.WeaponPower).Take(3).ToList();
    Console.WriteLine($"Ziel {st.Name} ({u.Sectors[st.Sector].Name}), Schiffe {string.Join(",", ships.Select(x => x.ModelKey))}");
    var crimes = new List<string>();
    u.Events.Raised += e => { if (e is SpaceSim.Core.Events.CrimeReported c && c.Actor == u.PlayerActor) crimes.Add($"[{u.Tick}] {c.Crime} F{c.Faction.Value}"); if (e is SpaceSim.Core.Combat.FleetAttackStarted fa) crimes.Add($"[{u.Tick}] FleetAttackStarted crime={fa.Crime}"); };
    Console.WriteLine("Krieg: " + comms.Execute(u, "war:3").Message);
    foreach (var sh in ships) { var ok = Commands.Give(u, sh, new AttackCommand(default, st.Id, default, st.Sector), out var msg, ignoreCapacity: true); Console.WriteLine($"Befehl #{sh.Id.Value}: {ok} {msg}"); }
    for (int i = 0; i < 6000; i++) { runner.Step(u); if (i % 1000 == 999) Console.WriteLine($"[{u.Tick}] Hülle Ziel {StationCombat.Hull(u, u.Stations[st.Id]):0}; Schiffe {string.Join(" ", ships.Where(x => u.Ships.ContainsKey(x.Id)).Select(x => $"{x.ModelKey}:{u.Sectors[x.Sector].Name}:{x.Command?.GetType().Name}:{x.Hull:0}"))}"); }
    Console.WriteLine("Waffenstillstand: " + comms.Execute(u, "ceasefire:3").Message + " | im Krieg: " + (SpaceSim.Core.Simulation.Wars.PlayerWar(u, f) is not null));
    int c0 = crimes.Count;
    for (int i = 0; i < 6000; i++) { runner.Step(u); if (i % 1000 == 999) Console.WriteLine($"[{u.Tick}] nach Waffenstillstand: Hülle Ziel {StationCombat.Hull(u, u.Stations[st.Id]):0}; Krieg {(SpaceSim.Core.Simulation.Wars.PlayerWar(u, f) is not null)}; Befehle {string.Join(" ", ships.Where(x => u.Ships.ContainsKey(x.Id)).Select(x => x.Command?.GetType().Name ?? "-"))}; Verbrechen seit Waffenstillstand {crimes.Count - c0}; Beziehung {SpaceSim.Core.Simulation.Relations.Effective(u, u.PlayerActor, new ActorId(3)):0.00}"); }
    Console.WriteLine("Frieden: " + comms.Execute(u, "peace:3").Message + " | im Krieg: " + (SpaceSim.Core.Simulation.Wars.PlayerWar(u, f) is not null));
    int c1 = crimes.Count(x => !x.Contains("FleetAttackStarted"));
    for (int i = 0; i < 4000; i++) { runner.Step(u); if (i % 1000 == 999) Console.WriteLine($"[{u.Tick}] nach Frieden: Hülle Ziel {StationCombat.Hull(u, u.Stations[st.Id]):0}; Krieg {(SpaceSim.Core.Simulation.Wars.PlayerWar(u, f) is not null)}; Befehle {string.Join(" ", ships.Where(x => u.Ships.ContainsKey(x.Id)).Select(x => (x.Command?.GetType().Name ?? "-") + "@" + u.Sectors[x.Sector].Name))}; Verbrechen {crimes.Count(x => !x.Contains("FleetAttackStarted")) - c1}; Beziehung {SpaceSim.Core.Simulation.Relations.Effective(u, u.PlayerActor, new ActorId(3)):0.00}; Fahndung {u.Actors[u.PlayerActor].Wanted.GetValueOrDefault(new FactionId(3))?.Heat:0.0}"); }
    foreach (var c in crimes.Where(x => !x.Contains("FleetAttackStarted")).Take(20)) Console.WriteLine(c);
    return;
}
if (Array.IndexOf(args, "--mineprobe") is var mpi && mpi >= 0) { MineProbe.Run(u, int.Parse(args[mpi + 1]), every > 0 ? (int)every : 20000, Console.Out); return; }   // Welle R (R2)
if (Array.IndexOf(args, "--treasuryprobe") is var tpi && tpi >= 0) { TreasuryProbe.Run(u, int.Parse(args[tpi + 1]), int.Parse(args[tpi + 2]), Console.Out); return; }   // Welle R (R5)
if (Array.IndexOf(args, "--flowprobe") is var fpi && fpi >= 0)   // Test 60: Warenwege/Exporte/Händlerpleiten eines Spielstands ohne Bot (reine NPC-Welt weiterlaufen lassen)
{
    int n = int.Parse(args[fpi + 1]);
    var trips = new Dictionary<string, (int n, float units)>(); var exp = new Dictionary<string, (float amt, float rev)>(); int bankrupt = 0, grants = 0; float grantSum = 0; var routes = new Dictionary<string, int>();
    float tradeRev = 0; var bankByKind = new SortedDictionary<string, int>(); var grantByKind = new SortedDictionary<string, float>();
    u.Events.Raised += e =>
    {
        switch (e)
        {
            case TradeCompleted t: { var k = u.Goods[t.Good].Name; var c = trips.GetValueOrDefault(k); trips[k] = (c.n + 1, c.units + t.Amount); tradeRev += t.Revenue; if (u.Stations.TryGetValue(t.From, out var fs) && u.Stations.TryGetValue(t.To, out var ts)) { var rk = $"{fs.Name}->{ts.Name}"; routes[rk] = routes.GetValueOrDefault(rk) + 1; } break; }
            case GoodsExported g: { var k = u.Goods[g.Good].Name; var c = exp.GetValueOrDefault(k); exp[k] = (c.amt + g.Amount, c.rev + g.Revenue); break; }
            case ShipDeparted sd when sd.Role is ShipRole.Trader or ShipRole.Miner && sd.Reason == DepartureReason.Bankrupt: { if (sd.Role == ShipRole.Trader) bankrupt++; var bk = $"{sd.Role}/{(sd.Owner == u.FreeActor ? "frei" : u.Actors.TryGetValue(sd.Owner, out var bo) ? bo.Kind.ToString() : "weg")}"; bankByKind[bk] = bankByKind.GetValueOrDefault(bk) + 1; break; }
            case TraderGrantPaid gp: { grants++; grantSum += gp.Amount; var gk = u.Ships.TryGetValue(gp.Ship, out var gs) ? $"{gs.Role}/{(gs.Owner == u.FreeActor ? "frei" : u.Actors.TryGetValue(gs.Owner, out var go) ? go.Kind.ToString() : "?")}" : "?"; grantByKind[gk] = grantByKind.GetValueOrDefault(gk) + gp.Amount; break; }
        }
    };
    var runner = new SimulationRunner(); runner.Run(u, n);
    Console.WriteLine($"flowprobe Tick {u.Tick} Ticks {n}: Handelsumsatz {tradeRev:0}, Händlerpleiten {bankrupt}, Zuschüsse {grants} ({grantSum:0} Cr), Fonds {SpaceSim.Core.Simulation.TraderFund.Balance(u):0}");
    foreach (var kv in trips.OrderByDescending(k => k.Value.units).Take(14)) Console.WriteLine($"  Fahrt {kv.Key}: {kv.Value.n} Fahrten, {kv.Value.units:0} Einheiten");
    foreach (var kv in exp.OrderByDescending(k => k.Value.rev)) Console.WriteLine($"  Export {kv.Key}: {kv.Value.amt:0} Einheiten, {kv.Value.rev:0} Cr");
    var own = u.Stations.Values.Where(st => !st.IsBuildSite && st.Owner == u.PlayerActor).ToList();
    Console.WriteLine($"  Spieler-Wirtschaftsstationen {own.Count}, Ø Kasse {(own.Count > 0 ? own.Average(x => x.Credits) : 0):0}; Routen {routes.Count} verschieden, top: {string.Join("; ", routes.OrderByDescending(k => k.Value).Take(5).Select(k => k.Key + " " + k.Value))}");
    foreach (var grp in u.Ships.Values.Where(sh => sh.IsEconomyAi && sh.Role is ShipRole.Trader or ShipRole.Miner).GroupBy(sh => (sh.Role == ShipRole.Trader ? "Händler " : "Schürfer ") + (sh.Owner == u.FreeActor ? "frei" : (u.Actors.TryGetValue(sh.Owner, out var oa) ? oa.Kind.ToString() : "?"))).OrderBy(g => g.Key))
    { var cs = grp.Select(x => x.Credits).OrderBy(x => x).ToList(); Console.WriteLine($"  {grp.Key}: {cs.Count}, Median {cs[cs.Count / 2]:0}, unter 600: {cs.Count(x => x < 600)}, unter 2500: {cs.Count(x => x < 2500)}"); }
    Console.WriteLine($"  Pleiten je Art: {string.Join(", ", bankByKind.Select(k => $"{k.Key} {k.Value}"))}; Zuschuss je Art: {string.Join(", ", grantByKind.Select(k => $"{k.Key} {k.Value:0}"))}; {EndgameEconomy.Line(u)}");
    return;
}
if (args.Contains("--yardprobe"))
{
    if (args.Contains("--run")) new SimulationRunner().Run(u, 20000);   // Welle O: Regale nach 20 000 Ticks ohne Bot
    var me2 = u.Ships[u.PlayerShip];
    // Welle O (B4b): Modulregale der Werften — wie viele leer, mittleres Ziel, Besitzer; Median der Kassen freier KI-Händler
    foreach (var yard in u.StationsById().Where(x => !x.IsBuildSite && u.StationTypes.TryGetValue(x.TypeKey, out var yt) && yt.ShipDealer is not null))
    {
        var mods = yard.Market.Where(kv => yard.IsStockOnly(kv.Key) && u.Goods[kv.Key].Category == "module").ToList();
        Console.WriteLine($"Modulregale {yard.Name} ({u.ActorName(yard.Owner)}): {mods.Count} Regale, leer {mods.Count(kv => kv.Value.Amount < 1f)}, Ø Ziel {(mods.Count > 0 ? mods.Average(kv => kv.Value.Target) : 0):0.00}, Ø Bestand {(mods.Count > 0 ? mods.Average(kv => kv.Value.Amount) : 0):0.00}");
    }
    var trCash = u.Ships.Values.Where(sh => sh.IsEconomyAi && sh.Role == ShipRole.Trader && sh.Owner == u.FreeActor).Select(sh => sh.Credits).OrderBy(x => x).ToList();
    Console.WriteLine($"Freie KI-Händler {trCash.Count}, Median-Kasse {(trCash.Count > 0 ? trCash[trCash.Count / 2] : 0):0}, NPC-Fraktionen {u.NpcFactionIds().Count(f => !Bandits.IsEstablished(u, f))}, Fonds {TraderFund.Balance(u):0}");
    foreach (var yard in u.StationsById().Where(x => x.TypeKey == "shipyard"))
        foreach (var g in u.Goods.Values.Where(g => g.Category == "module" && new[] { "reactor_m", "shield_m", "weapon_laser_m", "fusion_drive_l", "weapon_massdriver_s", "armor_plating_m", "cargo_universal_100", "cargo_universal_60", "construction_rig_s", "reactor_mk1", "chem_engine_m" }.Contains(g.Key)))
            Console.WriteLine($"  Regal {yard.Name} {g.Key}: {(yard.Market.TryGetValue(g.Id, out var me3) ? $"Bestand {me3.Amount:0.0} Ziel {me3.Target:0.0} akzeptiert {yard.AcceptableUnits(g.Id, u.Rules):0.0} Preis {me3.Price:0.0}" : "KEIN Marktplatz")}");
    foreach (var yard in u.StationsById().Where(x => x.TypeKey == "shipyard"))
        foreach (var key in new[] { "battlecruiser", "destroyer", "bastion", "carrier", "gunboat", "foreman" })
            if (SpaceSim.Core.Services.ShipDealerService.Quote(u, yard, me2, key) is { } q)
                Console.WriteLine($"{yard.Name}: {key} Preis {q.Price:0} {(q.Buyable ? "LIEFERBAR" : "fehlt: " + string.Join(", ", q.Missing.Select(m => u.Goods[m.Good].Name + " " + m.Units.ToString("0.#"))))}");
    return;
}
if (args.Contains("--warprobe"))
{
    foreach (var f in u.NpcFactionIds())
        Console.WriteLine($"Fraktion {f.Value}: Beziehung zum Spieler {SpaceSim.Core.Simulation.Relations.Effective(u, new ActorId(f.Value), u.PlayerActor):0.00}/{SpaceSim.Core.Simulation.Relations.Effective(u, u.PlayerActor, new ActorId(f.Value)):0.00}; Schwelle {SpaceSim.Core.Simulation.Wars.DeclareThreshold(u, f):0.00}; DeclareIssue(KI→Spieler) = {SpaceSim.Core.Simulation.Wars.DeclareIssue(u, f, u.PlayerFaction!.Value) ?? "ja"}; Stärke KI {SpaceSim.Core.Simulation.Wars.Strength(u, f):0.0} Spieler {SpaceSim.Core.Simulation.Wars.Strength(u, u.PlayerFaction!.Value):0.0}; Kasse spendable {SpaceSim.Core.Simulation.FactionViability.Spendable(u, u.Actors[new ActorId(f.Value)]):0}");
    foreach (var f in u.NpcFactionIds()) SpaceSim.Core.Simulation.Relations.Set(u, new ActorId(f.Value), u.PlayerActor, -1f);
    foreach (var f in u.NpcFactionIds()) Console.WriteLine($"[Probe, Beziehung künstlich -1,0 nur zur Diagnose] Fraktion {f.Value}: {SpaceSim.Core.Simulation.Wars.DeclareIssue(u, f, u.PlayerFaction!.Value) ?? "würde erklären"}");
    Console.WriteLine($"WarChest {u.Rules.WarChest} MinStrengthRatio {u.Rules.WarMinStrengthRatio}");
    return;
}
if (args.Contains("--probe"))
{
    new SimulationRunner().Run(u, 400);
    var me = u.Ships[u.PlayerShip];
    Console.WriteLine($"Schiff {me.ModelKey} Sektor {u.Sectors[me.Sector].Name} Station {me.DockedAt.Value} Hülle {me.Hull}/{me.MaxHull} Cargo {me.Stats.Cargo} Speed {me.Stats.Speed} WP {me.Stats.WeaponPower} Shield {me.Stats.Shield} Fuel {me.Stats.FuelCapacity} Kasse {u.PlayerWallet.Credits}");
    foreach (var s in u.Ships.Values.Where(s => s.Role == ShipRole.Pirate)) Console.WriteLine($"Pirat #{s.Id.Value} {s.ModelKey} {u.Sectors[s.Sector].Name} owner {s.Owner.Value} hull {s.Hull}");
    foreach (var o in u.MissionOffers.OrderBy(o => o.Id)) Console.WriteLine($"Offer {o.Id} {o.Type} at {u.Stations[o.At].Name} reward {o.Reward}");
    foreach (var f in u.NpcFactionIds()) Console.WriteLine($"Fraktion {f.Value} {u.Actors[new ActorId(f.Value)].Name} rel {SpaceSim.Core.Simulation.Relations.Effective(u, u.PlayerActor, new ActorId(f.Value)):0.00}");
    return;
}
if (args.Contains("--catalog")) { Catalog.Dump(u); return; }
if (args.Contains("--shiptable")) { Catalog.ShipTable(u); return; }
var emerg = new Dictionary<string, (int n, float units, float cost)>();
u.Events.Raised += e => { if (e is SpaceSim.Core.Events.EmergencyRefuel er && u.Ships.TryGetValue(er.Ship, out var es) && es.Owner == u.PlayerActor) { var k = $"{es.ModelKey} {u.Goods[er.Good].Name} cmd={es.Command?.GetType().Name} in {u.Sectors[es.Sector].Name}"; var o = emerg.GetValueOrDefault(k); emerg[k] = (o.n + 1, o.units + er.Units, o.cost + er.Cost); } };
// Welle D: Treibstoffkäufe der Spielerflotte nach Modell, Befehl, Sorte (Messung der Flotten-Treibstoffkosten)
var fuelBuys = new Dictionary<string, (int n, float units, float cost)>();
var fuelHour = new Dictionary<long, (float cost, float units, float emerg)>();
u.Events.Raised += e =>
{
    if (e is SpaceSim.Core.Events.FuelBought fb && u.Ships.TryGetValue(fb.Ship, out var fs) && fs.Owner == u.PlayerActor)
    { var k = $"{fs.ModelKey} {u.Goods[fb.Good].Name} cmd={fs.Command?.GetType().Name} role={fs.Role}"; var o = fuelBuys.GetValueOrDefault(k); fuelBuys[k] = (o.n + 1, o.units + fb.Units, o.cost + fb.Cost); var h = u.Tick / 14400; var oh = fuelHour.GetValueOrDefault(h); fuelHour[h] = (oh.cost + fb.Cost, oh.units + fb.Units, oh.emerg); }
    if (e is SpaceSim.Core.Events.EmergencyRefuel er2 && u.Ships.TryGetValue(er2.Ship, out var es2) && es2.Owner == u.PlayerActor)
    { var h = u.Tick / 14400; var oh = fuelHour.GetValueOrDefault(h); fuelHour[h] = (oh.cost, oh.units, oh.emerg + er2.Cost); }
};
var log = new Log(Path.Combine(outDir, "ereignisse.log"), () => u.Tick);
if (args.Contains("--evlog")) { var evNames = new HashSet<string> { "StationFell", "StationDeparted", "WarDeclared", "PeaceConcluded", "SectorOwnerChanged", "PlayerGovernmentUnpaidChanged", "AllianceFormed", "TributePaid", "SupplyPanicRaised", "SectorControlChanged", "SectorAccessChanged", "StationCapitulationRolled", "CapitalOrderPlaced", "CapitalShipCompleted", "CapitalOrderEnded", "StationOwnerChanged", "StationBought", "FactionAnnexed", "RevengeWarDeclared", "FactionAnnexedByAi", "AnnexRivalNoted", "CoalitionFormed", "CoalitionDissolved", "CoalitionWarDeclared", "CoalitionJoinedWar", "GrievanceNoted", "BanditSeatLost", "BanditReseated", "FollowGaveUp", "TraderGrantPaid", "TraderFundBought" }; u.Events.Raised += e => { if (evNames.Contains(e.GetType().Name)) log.Event("KERN " + e.GetType().Name + (e is FactionAnnexed fa && fa.Message.Contains("per Vertrag") ? " (Vertrag)" : "") + " " + e); };   // Welle R (R6): Vertrag markiert
    // Welle F: bei Frieden „broke“ beide Kassen gegen ihre Rücklage (welche Seite ist pleite?)
    u.Events.Raised += e => { if (e is SpaceSim.Core.Events.PeaceConcluded pc && pc.Reason == "broke") foreach (var f in new[] { pc.A, pc.B }) if (u.Actors.TryGetValue(f, out var a)) log.Event($"KERN broke-Seite {f.Value} {a.Name}: Kasse {a.Treasury.Credits:0} Rücklage {FactionViability.Reserve(u, f):0} Spieler {u.IsPlayerFaction(f)}"); }; }
var pilot = new Pilot(u, log, seed);
var h2 = new H2Measure(u, outDir);
var metrics = new Metrics(u, pilot, Path.Combine(outDir, "zeitleiste.csv"), Path.Combine(outDir, "zeitleiste.txt"), every);
var levOut = new StreamWriter(Path.Combine(outDir, "leviathane.csv")) { AutoFlush = true }; levOut.WriteLine("tick;eigene_leviathane;npc_leviathane_je_fraktion;eigene_grosse;krieg_paare;sektoren_eigen;sperren");
long nextLev = 0;
var cm = new CleanupMeasure(u, outDir, metrics);
var audit = new StationAudit(u, Path.Combine(outDir, "stationsabgleich.csv"));
var revp = new RevengeProbe(u, Path.Combine(outDir, "revanche.csv"));
var coal = new CoalitionProbe(u, Path.Combine(outDir, "koalition.csv"));   // Welle M
var endg = new EndgameProbe(u, Path.Combine(outDir, "endspiel.csv"));   // Test 31
var navy = new NavyProbe(u, outDir);   // Test 32
var fis = new FiscalProbe(u, Path.Combine(outDir, "fiskal.csv"));   // Test 33
if (Array.IndexOf(args, "--expel") is var exi && exi >= 0) fis.ExpelAt = long.Parse(args[exi + 1]);
pilot.OnTick = uu => { metrics.OnTick(uu); h2.OnTick(); cm.OnTick(); audit.OnTick(); revp.OnTick(); coal.OnTick(); endg.OnTick(); navy.OnTick(); fis.OnTick(); if (u.Tick >= nextLev) { nextLev = u.Tick + 10000; var all = u.Ships.Values.Where(s => s.ModelKey == "battlecruiser" || s.ModelKey == "carrier"); levOut.WriteLine($"{u.Tick};{all.Count(s => s.Owner == u.PlayerActor && s.ModelKey == "battlecruiser")};{string.Join(" ", all.Where(s => s.Owner != u.PlayerActor && s.ModelKey == "battlecruiser").GroupBy(s => s.Owner.Value).Select(g => g.Key + ":" + g.Count()))};{all.Count(s => s.Owner == u.PlayerActor)};{string.Join(" ", u.Wars.Select(w => w.A.Value + "-" + w.B.Value))};{u.Sectors.Values.Count(x => x.Owner == u.PlayerFaction)};{u.Sectors.Values.Count(x => x.Access.EntryLevel > 0)}"); } };
var bot = new Bot(pilot, log, metrics);
pilot.Runner.Run(u, 200);   // Preise stehen erst nach dem ersten Takt
pilot.Led = new Ledger(u);
var sw = Stopwatch.StartNew();
var wd = new Thread(() =>
{
    long last = -1; int same = 0;
    while (true)
    {
        Thread.Sleep(20000);
        long t = u.Tick;
        if (t == last) { if (++same >= 2) log.Event($"WACHHUND: Tick steht seit {same * 20} s bei {t}, Ort: {pilot.Where}"); } else same = 0;
        last = t;
    }
}) { IsBackground = true };
wd.Start();
long lastTick = -1; int stuck = 0;
Empire.SinkOutDir = outDir; Directory.CreateDirectory(outDir);
while (u.Tick < ticks && (Empire.NoStop || !(Empire.GoalStop ? metrics.GoalMet : metrics.AllGoals)))
{
    if (saveEvery > 0 && savePrefix is not null && u.Tick >= nextSave) { nextSave = (u.Tick / saveEvery + 1) * saveEvery; File.WriteAllText($"{savePrefix}{u.Tick / saveEvery * saveEvery}.json", SaveGameJson.Write(u, DateTimeOffset.UtcNow)); }
    if (saveAt >= 0 && u.Tick >= saveAt && saveFile is not null) { File.WriteAllText(saveFile, SaveGameJson.Write(u, DateTimeOffset.UtcNow)); saveAt = -1; log.Event("Spielstand gespeichert " + saveFile); }
    try { bot.Step(); }
    catch (Exception ex) { log.Event("AUSNAHME: " + ex); metrics.Exceptions++; pilot.Run(100); }
    if (u.Tick == lastTick) { if (++stuck > 20) { pilot.Run(50); stuck = 0; } } else { stuck = 0; lastTick = u.Tick; }
    metrics.Phase = bot.Phase;
}
metrics.Final(sw.Elapsed.TotalMilliseconds);
var summary = metrics.Summary(sw.Elapsed.TotalMilliseconds)
    + $"\nTest14: Cleanup ab Tick {bot.Emp.CleanupStarted}, HQ-Politik {Empire.HqPolicy}, HQ geschlossen {bot.Emp.HqClosed}, geruht {bot.Emp.HqRested}; Stationsfaelle {cm.Falls}, Notsitze {cm.Reseats} (gezahlt {cm.SeatPaid:0}, erlassen {cm.SeatWaived:0}), je Fraktion {string.Join(" ", cm.SeatsPerFaction.Select(k => k.Key + ":" + k.Value))}, ganz ohne Stationen: {string.Join(" ", cm.FirstGone.Select(k => k.Key + "@" + k.Value))}"
    + $"\nBot 11: Tausch großer Kampfschiffe {bot.BigSwaps}, Vertragsweg: Spenden {bot.Emp.TreatyDonations} ({bot.Emp.TreatyDonated:0} Cr), Beziehungsarbeit {bot.Emp.TreatyJobs}; Aufträge ohne Andockrecht übersprungen {bot.X.MissionsNoDock}; Stationsumbuchungen {bot.Emp.FundBooked} ({bot.Emp.FundSum:0} Cr), verweigert {bot.Emp.FundDenied}; stille Abbrüche {string.Join(", ", pilot.WhyCount.Select(k => k.Key + " " + k.Value))}"
    + $"\nWelle I: HQ umgewidmet {bot.Emp.HqConverted}, eingegliedert {bot.Emp.Annexed} ({bot.Emp.AnnexSpent:0} Cr), per Vertrag {bot.Emp.Treaties} ({bot.Emp.TreatySpent:0} Cr), Stationen gekauft {bot.Emp.StationsBought} ({bot.Emp.BuySpent:0} Cr), {bot.Emp.WelleIText}"
    + $"\nÜberzählige verkauft (capfleet): {bot.SoldIdle}" + $"\nWelle P: Belagerungsrückzüge wegen trockener Waffen {bot.Emp.DryRetreats}, Leihschiff nicht als Flaggschiff {bot.RentalAvoided}×" + $"\nSammeln vor Belagerung (Welle G): {bot.Emp.MusterOrders} Befehle, {bot.Emp.MusterShips} Schiffe, gewartet {bot.Emp.MusterWait} Ticks";
summary += "\n" + audit.Summary();
summary += "\n" + navy.Summary();
summary += "\n" + coal.Summary() + $", vor der KI eingegliedert (Bot) {bot.Emp.AnnexRaces}";
File.WriteAllText(Path.Combine(outDir, "endspiel.txt"), endg.Summary());
summary += "\n" + fis.Summary();
File.WriteAllText(Path.Combine(outDir, "fiskal.txt"), fis.Summary() + "\n" + string.Join("\n", fis.Log));
File.WriteAllText(Path.Combine(outDir, "koalition.txt"), coal.Summary() + "\n" + string.Join("\n", coal.Log));
Console.WriteLine(summary);
{ var h2s = h2.Summary() + $"Sammeln: abgewiesen mangels Einzelbefehl {bot.Emp.MusterCapRefused} Schiffe\n"; File.WriteAllText(Path.Combine(outDir, "durchgang.txt"), h2s); Console.WriteLine(h2s); }
if (pilot.Led is { } led2)
{
    double hrs = u.Tick / 4.0 / 3600.0;
    var sb = new System.Text.StringBuilder();
    sb.AppendLine(led2.Check()); sb.AppendLine(led2.Report(led2.Sources, hrs)); sb.AppendLine("Takte mit unerklärtem Rest nach Ereignisart:"); sb.AppendLine(led2.ResidReport());
    File.WriteAllText(Path.Combine(outDir, "kasse.txt"), sb.ToString());
    Console.WriteLine(sb.ToString());
}
{
    var sbT = new System.Text.StringBuilder("Baufenster-Typen am Ende des Laufs (Grund aus PlayerBuilding.TypeIssue für das aktive Schiff):\n");
    foreach (var t in PlayerBuilding.Catalog(u)) sbT.AppendLine($"  {t.Key}: {(PlayerBuilding.TypeIssue(u, t) ?? "baubar")} | eigene {PlayerBuilding.OwnEconomic(u).Count(s => s.TypeKey == t.Key)}");
    sbT.AppendLine($"Eigene Wirtschaftsstationen {PlayerBuilding.OwnEconomic(u).Count} von {u.Rules.PlayerMaxStations}; Sektoren: " + string.Join(", ", PlayerBuilding.OwnEconomic(u).GroupBy(s => u.Sectors[s.Sector].Name).Select(g => $"{g.Key} {g.Count()}")));
    File.WriteAllText(Path.Combine(outDir, "baufenster.txt"), sbT.ToString());
}
File.WriteAllText(Path.Combine(outDir, "stationen.csv"), bot.Emp.Book.Report());
File.WriteAllText(Path.Combine(outDir, "senken.txt"), $"Prestige {bot.Emp.PrestigeN}x {bot.Emp.PrestigeSpent:0} Cr, Forschung {bot.Emp.ResearchN}x {bot.Emp.ResearchSpent:0} Cr, Ausbau {bot.Emp.UpgradeN}x {bot.Emp.UpgradeSpent:0} Cr\n" + string.Join("\n", bot.Emp.SinkLog) + "\n");
File.WriteAllText(Path.Combine(outDir, "empire.txt"), string.Join("\n", bot.Emp.Notes) + "\n--- Gericht ---\n" + string.Join("\n", bot.Emp.CourtLog) + "\n--- Vertragsweg ---\n" + string.Join("\n", bot.Emp.TreatyLog) + "\n--- Krieg ---\n" + string.Join("\n", bot.Emp.WarLog) + "\n--- Nachschub (S5) ---\n" + string.Join("\n", bot.Emp.SupNotes) + "\n--- Bau ---\n" + string.Join("\n", bot.Emp.BuildLog) + $"\nKopfgeld abgeholt {bot.Emp.BountyClaimed:0} in {bot.Emp.BountyClaims} Abholungen\n");
File.WriteAllText(Path.Combine(outDir, "zusammenfassung.txt"), summary);
File.WriteAllText(Path.Combine(outDir, "treibstoff.txt"), string.Join("\n", fuelBuys.OrderByDescending(k => k.Value.cost).Select(k => $"{k.Key}: {k.Value.n}x {k.Value.units:0} E {k.Value.cost:0} Cr (Ø {k.Value.cost / Math.Max(1, k.Value.units):0.0} Cr/E)")) + "\n--- je Stunde ---\n" + string.Join("\n", fuelHour.OrderBy(k => k.Key).Select(k => $"Stunde {k.Key}: Treibstoff {k.Value.cost:0} Cr ({k.Value.units:0} E, Ø {k.Value.cost / Math.Max(1, k.Value.units):0.0}) Notbetankung {k.Value.emerg:0} Cr")));
File.WriteAllText(Path.Combine(outDir, "notbetankung.txt"), string.Join("\n", emerg.OrderByDescending(k => k.Value.cost).Select(k => $"{k.Key}: {k.Value.n}x {k.Value.units:0} E {k.Value.cost:0} Cr")));
