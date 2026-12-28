using System.Security.Cryptography;
using System.Text;
using NivalisAnalyst.Core.Models;

namespace NivalisAnalyst.Core.Analysis;

public static class GreenhouseAnalyzer
{
    public static GreenhouseDiagnosticsReport Analyze(GreenhouseSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);

        var findings = new List<GreenhouseFinding>();
        var plantRecs = BuildPlantingRecommendations(s);

        var cropPillar = EvaluateCropDemand(s, plantRecs, findings);
        var modulePillar = EvaluateModuleUtilization(s, findings);
        var (envPillar, envTarget) = EvaluateEnvironment(s, plantRecs, findings);
        var progPillar = EvaluateProgressionAndUpgrades(s, findings);
        var storagePillar = EvaluateStorageAndAutomation(s, findings);
        var (expansionPillar, expansionPlan) = EvaluateExpansionReadiness(s, plantRecs, findings);

        var pillars = new List<GreenhousePillarScore>
        {
            cropPillar,
            modulePillar,
            envPillar,
            progPillar,
            expansionPillar,
            storagePillar
        };

        double weighted =
            cropPillar.Score * 0.24 +
            modulePillar.Score * 0.18 +
            envPillar.Score * 0.18 +
            progPillar.Score * 0.15 +
            expansionPillar.Score * 0.13 +
            storagePillar.Score * 0.12;

        return new GreenhouseDiagnosticsReport
        {
            GreenhouseId = s.GreenhouseId,
            GreenhouseName = s.GreenhouseName,
            GameDay = s.CurrentDay,
            OverallHealthScore = Clamp(weighted),
            Pillars = pillars,
            EnvironmentTarget = envTarget,
            Expansion = expansionPlan,
            PlantingRecommendations = plantRecs,
            Findings = findings.OrderBy(f => f.Severity).ThenBy(f => f.Pillar).ToList(),
            SnapshotFingerprint = ComputeFingerprint(s)
        };
    }

    private static List<CropPlantingRecommendation> BuildPlantingRecommendations(GreenhouseSnapshot s)
    {
        var recs = new List<CropPlantingRecommendation>();
        var plantLookup = s.PlantCatalog
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var demand in s.VenueCropDemands)
        {
            if (demand.CurrentlyGrowingCount > 0 && !demand.IsLowStockInAnyVenue)
                continue;

            string priority = (demand.IsLowStockInAnyVenue, demand.UsedInVenuesCount >= 2 || demand.UsedInDishesCount >= 2, demand.CurrentlyGrowingCount == 0) switch
            {
                (true, _, _) => "High",
                (_, true, true) => "High",
                (_, _, true) => "Medium",
                _ => "Low"
            };

            string reason = demand.IsLowStockInAnyVenue
                ? $"Low stock in venue(s); used in {demand.UsedInDishesCount} dish(es) across {demand.UsedInVenuesCount} venue(s)."
                : $"Used in {demand.UsedInDishesCount} dish(es) ({string.Join(", ", demand.DishNames.Take(3))}) and not currently growing.";

            var (installedMod, buyMod, lockedLevel) = ResolveModuleForCrop(s, demand.CropName);
            double valueScore = demand.MarketPrice + demand.UsedInDishesCount * 15 + (demand.IsLowStockInAnyVenue ? 40 : 0) + demand.UsedInVenuesCount * 10;

            recs.Add(new CropPlantingRecommendation
            {
                CropName = demand.CropName,
                Priority = priority,
                Reason = reason,
                CompatibleInstalledModule = installedMod,
                RequiredModuleToBuy = buyMod,
                RequiresHigherFarmingLevel = lockedLevel > 0,
                RequiredFarmingLevel = lockedLevel,
                EstimatedValueScore = valueScore
            });
        }

        // If venues have no uncovered crop demand, suggest top market-value crops the player can grow.
        if (recs.Count < 3)
        {
            var growingSet = s.Modules
                .Where(m => m.IsPlanted && !string.IsNullOrWhiteSpace(m.PlantedCropName))
                .Select(m => m.PlantedCropName)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var existingRecs = recs.Select(r => r.CropName).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var profitCrops = s.PlantCatalog
                .Where(p => !growingSet.Contains(p.Name) && !existingRecs.Contains(p.Name))
                .Select(p => new
                {
                    Plant = p,
                    Score = p.BaseMarketPrice * Math.Max(1, p.Yield) / Math.Max(1.0, p.GrowthDuration > 0 ? p.GrowthDuration : 1.0)
                })
                .OrderByDescending(x => x.Score)
                .Take(3 - recs.Count);

            foreach (var entry in profitCrops)
            {
                var (installedMod, buyMod, lockedLevel) = ResolveModuleForCrop(s, entry.Plant.Name);
                recs.Add(new CropPlantingRecommendation
                {
                    CropName = entry.Plant.Name,
                    Priority = "Low",
                    Reason = $"High market value crop (~{entry.Plant.BaseMarketPrice} coins, yield {Math.Max(1, entry.Plant.Yield)}) for extra profit or future recipes.",
                    CompatibleInstalledModule = installedMod,
                    RequiredModuleToBuy = buyMod,
                    RequiresHigherFarmingLevel = lockedLevel > 0,
                    RequiredFarmingLevel = lockedLevel,
                    EstimatedValueScore = entry.Score
                });
            }
        }

        // Suppress unused variable warning if plantLookup is extended later.
        _ = plantLookup;

        return recs
            .OrderByDescending(r => r.Priority == "High" ? 3 : r.Priority == "Medium" ? 2 : 1)
            .ThenByDescending(r => r.EstimatedValueScore)
            .Take(8)
            .ToList();
    }

    private static (string InstalledModule, string ModuleToBuy, int LockedFarmingLevel) ResolveModuleForCrop(
        GreenhouseSnapshot s,
        string cropName)
    {
        var installed = s.Modules.FirstOrDefault(m =>
            m.SupportedCrops.Any(c => string.Equals(c, cropName, StringComparison.OrdinalIgnoreCase)));

        if (installed != null)
            return (installed.ModuleName, "", 0);

        var unlockedCat = s.AvailableModuleTypes
            .Where(m => !m.IsLocked && m.SupportedCrops.Any(c => string.Equals(c, cropName, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(m => m.YieldBonus + m.GrowthSpeedBonus)
            .ThenBy(m => m.BasePrice)
            .FirstOrDefault();

        if (unlockedCat != null)
            return ("", unlockedCat.Name, 0);

        var lockedCat = s.AvailableModuleTypes
            .Where(m => m.IsLocked && m.SupportedCrops.Any(c => string.Equals(c, cropName, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(m => m.RequiredFarmingLevel)
            .FirstOrDefault();

        if (lockedCat != null)
            return ("", lockedCat.Name, Math.Max(s.FarmingLevel + 1, lockedCat.RequiredFarmingLevel));

        return ("", "", 0);
    }

    private static GreenhousePillarScore EvaluateCropDemand(
        GreenhouseSnapshot s,
        List<CropPlantingRecommendation> recs,
        List<GreenhouseFinding> findings)
    {
        if (s.VenuesNotUsingGreenhouseStock.Count > 0)
        {
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = GreenhousePillar.CropDemandMatch,
                Title = "Venue(s) not pulling from Greenhouse stock",
                Evidence = $"Disabled on: {string.Join(", ", s.VenuesNotUsingGreenhouseStock)}.",
                Recommendation = "Enable 'Use Greenhouse Stock' in each venue's management settings so grown crops cut ingredient costs automatically."
            });
        }

        if (s.VenueCropDemands.Count == 0)
        {
            return new GreenhousePillarScore
            {
                Pillar = GreenhousePillar.CropDemandMatch,
                Label = "Venue Crop Match",
                Score = 80,
                Summary = "No plant ingredients on active menus"
            };
        }

        int covered = s.VenueCropDemands.Count(d => d.CurrentlyGrowingCount > 0);
        int total = s.VenueCropDemands.Count;
        int score = Clamp((covered * 100.0) / total);

        var lowStockMissing = s.VenueCropDemands
            .Where(d => d.IsLowStockInAnyVenue && d.CurrentlyGrowingCount == 0)
            .ToList();

        if (lowStockMissing.Count > 0)
        {
            score = Math.Max(15, score - lowStockMissing.Count * 15);
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = GreenhousePillar.CropDemandMatch,
                Title = $"{lowStockMissing.Count} low-stock venue ingredient(s) not growing",
                Evidence = $"Needed right now: {string.Join(", ", lowStockMissing.Select(d => d.CropName))}.",
                Recommendation = "Prioritize planting these crops immediately (or buy the required module) to prevent missed orders in your venues."
            });
        }

        var uncovered = s.VenueCropDemands.Where(d => d.CurrentlyGrowingCount == 0).ToList();
        if (uncovered.Count > 0)
        {
            var needModule = recs.Where(r => !string.IsNullOrWhiteSpace(r.RequiredModuleToBuy) && !r.RequiresHigherFarmingLevel).ToList();
            var locked = recs.Where(r => r.RequiresHigherFarmingLevel).ToList();

            if (needModule.Count > 0)
            {
                findings.Add(new GreenhouseFinding
                {
                    Severity = FindingSeverity.Opportunity,
                    Pillar = GreenhousePillar.CropDemandMatch,
                    Title = "Buy module(s) for venue menu crops",
                    Evidence = string.Join("; ", needModule.Take(3).Select(r => $"{r.CropName} -> {r.RequiredModuleToBuy}")),
                    Recommendation = "Placing these unlocked module types lets your greenhouse supply your active venue menus directly."
                });
            }

            if (locked.Count > 0)
            {
                findings.Add(new GreenhouseFinding
                {
                    Severity = FindingSeverity.Info,
                    Pillar = GreenhousePillar.CropDemandMatch,
                    Title = "Crops gated behind Farming level",
                    Evidence = string.Join("; ", locked.Take(3).Select(r => $"{r.CropName} needs {r.RequiredModuleToBuy} (Lv.{r.RequiredFarmingLevel})")),
                    Recommendation = "Keep harvesting current crops to gain Farming XP and unlock those higher-tier modules."
                });
            }
        }

        if (s.VenuesNotUsingGreenhouseStock.Count > 0)
            score = Math.Max(0, score - 10);

        return new GreenhousePillarScore
        {
            Pillar = GreenhousePillar.CropDemandMatch,
            Label = "Venue Crop Match",
            Score = score,
            Summary = $"{covered}/{total} venue crops growing"
        };
    }

    private static GreenhousePillarScore EvaluateModuleUtilization(GreenhouseSnapshot s, List<GreenhouseFinding> findings)
    {
        if (s.Modules.Count == 0)
        {
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = GreenhousePillar.ModuleUtilization,
                Title = "No farming modules placed",
                Evidence = "0 greenhouse modules installed.",
                Recommendation = s.AvailableModuleTypes.Any(m => !m.IsLocked)
                    ? $"Place an unlocked starter module (e.g., {s.AvailableModuleTypes.First(m => !m.IsLocked).Name}) to start growing."
                    : "Purchase and place farming modules inside this greenhouse."
            });
            return new GreenhousePillarScore { Pillar = GreenhousePillar.ModuleUtilization, Label = "Modules", Score = 0, Summary = "No modules" };
        }

        int empty = s.Modules.Count(m => !m.IsPlanted);
        int readyIdle = s.Modules.Count(m => m.ReadyForHarvest && !m.AutoHarvest);
        int planted = s.Modules.Count - empty;
        int score = Clamp((planted * 100.0) / s.Modules.Count);

        if (empty > 0)
        {
            findings.Add(new GreenhouseFinding
            {
                Severity = empty >= Math.Max(2, s.Modules.Count / 2) ? FindingSeverity.Warning : FindingSeverity.Opportunity,
                Pillar = GreenhousePillar.ModuleUtilization,
                Title = $"{empty}/{s.Modules.Count} module(s) are empty",
                Evidence = "Idle modules generate zero yield while consuming greenhouse space.",
                Recommendation = "Fill empty modules with recommended venue crops before buying extra modules."
            });
        }

        if (readyIdle > 0)
        {
            score = Math.Max(0, score - readyIdle * 8);
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = GreenhousePillar.ModuleUtilization,
                Title = $"{readyIdle} crop(s) ready for harvest without Auto-Harvest",
                Evidence = "Modules at 100% growth stop producing until harvested.",
                Recommendation = "Harvest them now and enable Auto-Harvest on active modules to keep cycles running."
            });
        }

        // Suggest upgrading to better unlocked modules if any installed module has lower bonus than an unlocked alternative.
        var bestUnlocked = s.AvailableModuleTypes
            .Where(m => !m.IsLocked)
            .OrderByDescending(m => m.YieldBonus + m.GrowthSpeedBonus)
            .FirstOrDefault();

        if (bestUnlocked != null && bestUnlocked.YieldBonus + bestUnlocked.GrowthSpeedBonus > 0.05f)
        {
            bool hasLower = s.Modules.Any(m => (m.ModuleYieldBonus + m.ModuleSpeedBonus) + 0.05f < (bestUnlocked.YieldBonus + bestUnlocked.GrowthSpeedBonus));
            if (hasLower)
            {
                findings.Add(new GreenhouseFinding
                {
                    Severity = FindingSeverity.Opportunity,
                    Pillar = GreenhousePillar.ModuleUtilization,
                    Title = $"Better module unlocked: {bestUnlocked.Name}",
                    Evidence = $"Yield +{bestUnlocked.YieldBonus * 100:0}%, Speed +{bestUnlocked.GrowthSpeedBonus * 100:0}% (price ~{bestUnlocked.BasePrice}).",
                    Recommendation = "When replacing or expanding, favor this higher-tier module for better throughput per slot."
                });
            }
        }

        return new GreenhousePillarScore
        {
            Pillar = GreenhousePillar.ModuleUtilization,
            Label = "Modules",
            Score = score,
            Summary = $"{planted}/{s.Modules.Count} active ({readyIdle} ready)"
        };
    }

    private static (GreenhousePillarScore Pillar, EnvironmentTargetRecommendation Target) EvaluateEnvironment(
        GreenhouseSnapshot s,
        List<CropPlantingRecommendation> recs,
        List<GreenhouseFinding> findings)
    {
        // Compute weighted target environment from planted crops (or top recommended crops if none planted).
        var targetPlantNames = s.Modules
            .Where(m => m.IsPlanted && !string.IsNullOrWhiteSpace(m.PlantedCropName))
            .Select(m => m.PlantedCropName)
            .ToList();

        if (targetPlantNames.Count == 0)
        {
            targetPlantNames = recs.Take(3).Select(r => r.CropName).ToList();
        }

        var matchedPlants = s.PlantCatalog
            .Where(p => targetPlantNames.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
            .ToList();

        float targetTemp = matchedPlants.Count > 0 ? matchedPlants.Average(p => p.OptimalTemperature) : s.Temperature;
        float targetHum = matchedPlants.Count > 0 ? matchedPlants.Average(p => p.OptimalHumidity) : s.Humidity;
        float targetLight = matchedPlants.Count > 0 ? matchedPlants.Average(p => p.OptimalBrightness) : s.Brightness;

        var plantedModules = s.Modules.Where(m => m.IsPlanted).ToList();
        float avgCondFactor = plantedModules.Count > 0
            ? plantedModules.Average(m => Math.Clamp(m.ConditionFactor, 0f, 1f))
            : 1f;

        int score = Clamp(avgCondFactor * 100.0);
        string rationale;

        if (!s.ConditionsSetupUnlocked)
        {
            rationale = "Conditions setup is locked — level up Farming to adjust temperature, humidity, and brightness.";
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Info,
                Pillar = GreenhousePillar.EnvironmentTuning,
                Title = "Environment sliders not yet unlocked",
                Evidence = $"Current Farming Lv.{s.FarmingLevel}. Average crop condition factor: {avgCondFactor * 100:0}%.",
                Recommendation = "Focus on growing crops matched to default conditions until Farming unlocks Conditions Setup."
            });
        }
        else if (matchedPlants.Count > 0)
        {
            float dTemp = Math.Abs(s.Temperature - targetTemp);
            float dHum = Math.Abs(s.Humidity - targetHum);
            float dLight = Math.Abs(s.Brightness - targetLight);

            rationale = $"Target for active/recommended crops: Temp {targetTemp:0.#}, Humidity {targetHum:0.#}, Brightness {targetLight:0.#}.";

            if (avgCondFactor < 0.80f || dTemp >= 4f || dHum >= 12f || dLight >= 12f)
            {
                score = Math.Min(score, 72);
                findings.Add(new GreenhouseFinding
                {
                    Severity = avgCondFactor < 0.60f ? FindingSeverity.Critical : FindingSeverity.Warning,
                    Pillar = GreenhousePillar.EnvironmentTuning,
                    Title = "Tune greenhouse environment sliders",
                    Evidence = $"Temp {s.Temperature:0.#}->{targetTemp:0.#}, Humidity {s.Humidity:0.#}->{targetHum:0.#}, Brightness {s.Brightness:0.#}->{targetLight:0.#} (match {avgCondFactor * 100:0}%).",
                    Recommendation = "Adjust sliders in the Greenhouse Console toward the target values to boost growth speed."
                });
            }
        }
        else
        {
            rationale = "Plant crops to calculate optimal temperature, humidity, and brightness targets.";
        }

        return (
            new GreenhousePillarScore
            {
                Pillar = GreenhousePillar.EnvironmentTuning,
                Label = "Environment",
                Score = score,
                Summary = s.ConditionsSetupUnlocked ? $"Match {avgCondFactor * 100:0}%" : "Locked (level up)"
            },
            new EnvironmentTargetRecommendation
            {
                CurrentTemp = s.Temperature,
                TargetTemp = targetTemp,
                CurrentHumidity = s.Humidity,
                TargetHumidity = targetHum,
                CurrentBrightness = s.Brightness,
                TargetBrightness = targetLight,
                ConditionsUnlocked = s.ConditionsSetupUnlocked,
                Rationale = rationale
            }
        );
    }

    private static GreenhousePillarScore EvaluateProgressionAndUpgrades(GreenhouseSnapshot s, List<GreenhouseFinding> findings)
    {
        int score = 90;

        if (!s.HasConsole)
        {
            score -= 35;
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = GreenhousePillar.ProgressionAndUpgrades,
                Title = "Missing Greenhouse Console",
                Evidence = "No console is placed inside this greenhouse.",
                Recommendation = "Place a Greenhouse Console to unlock environment tuning, upgrades, and module oversight."
            });
        }

        if (s.CompostingMachinesCount == 0 || !s.HasCompost)
        {
            score -= 15;
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = GreenhousePillar.ProgressionAndUpgrades,
                Title = s.CompostingMachinesCount == 0 ? "Add a composting machine for speed bonus" : "Greenhouse compost is inactive",
                Evidence = $"Composting machines: {s.CompostingMachinesCount} | Active compost bonus: +{s.CompostSpeedBonus * 100:0}%.",
                Recommendation = s.CompostingMachinesCount == 0
                    ? "Install a composting machine to convert organic waste into free growth speed bonuses."
                    : "Keep composting active so crops stay sped up."
            });
        }

        var availableUpgrades = s.Upgrades
            .Where(u => !u.IsOwned && u.IsUnlocked && s.UpgradesUnlocked)
            .OrderByDescending(u => (u.YieldBonus + u.GrowthSpeedBonus) / Math.Max(1.0, u.BuyPrice > 0 ? u.BuyPrice : 100))
            .ToList();

        if (availableUpgrades.Count > 0)
        {
            var top = availableUpgrades[0];
            score -= Math.Min(15, availableUpgrades.Count * 4);
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = GreenhousePillar.ProgressionAndUpgrades,
                Title = $"Best next upgrade: {top.Name}",
                Evidence = $"Cost ~{top.BuyPrice} coins | Yield +{top.YieldBonus * 100:0}%, Speed +{top.GrowthSpeedBonus * 100:0}% ({availableUpgrades.Count} upgrade(s) unlocked).",
                Recommendation = "Prioritize this upgrade before opening a second greenhouse to maximize return per module."
            });
        }
        else if (!s.UpgradesUnlocked)
        {
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Info,
                Pillar = GreenhousePillar.ProgressionAndUpgrades,
                Title = "Greenhouse upgrades locked",
                Evidence = $"Current Farming Lv.{s.FarmingLevel}.",
                Recommendation = "Harvest regularly to unlock greenhouse yield and growth speed upgrades."
            });
        }

        int ownedCount = s.Upgrades.Count(u => u.IsOwned);
        return new GreenhousePillarScore
        {
            Pillar = GreenhousePillar.ProgressionAndUpgrades,
            Label = "Progression",
            Score = Clamp(score),
            Summary = $"Lv.{s.FarmingLevel} | {ownedCount}/{s.Upgrades.Count} upgrades"
        };
    }

    private static GreenhousePillarScore EvaluateStorageAndAutomation(GreenhouseSnapshot s, List<GreenhouseFinding> findings)
    {
        int score = 95;
        float normRatio = s.StorageNormalCapacity > 0 ? s.StorageNormalUsed / (float)s.StorageNormalCapacity : 0f;
        float fridgeRatio = s.StorageFridgeCapacity > 0 ? s.StorageFridgeUsed / (float)s.StorageFridgeCapacity : 0f;

        if (fridgeRatio >= 0.85f)
        {
            score -= 25;
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = GreenhousePillar.StorageAndAutomation,
                Title = "Greenhouse fridge storage nearly full",
                Evidence = $"{s.StorageFridgeUsed}/{s.StorageFridgeCapacity} slots used ({fridgeRatio * 100:0}%).",
                Recommendation = "Transfer harvested crops to your venues or add refrigerated storage before Auto-Harvest stalls."
            });
        }

        if (normRatio >= 0.85f)
        {
            score -= 20;
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = GreenhousePillar.StorageAndAutomation,
                Title = "Greenhouse normal storage nearly full",
                Evidence = $"{s.StorageNormalUsed}/{s.StorageNormalCapacity} slots used ({normRatio * 100:0}%).",
                Recommendation = "Clear excess items or add storage furniture so harvests and seeds always have room."
            });
        }

        int noAutoPlant = s.Modules.Count(m => m.IsPlanted && !m.AutoPlant);
        int noSeeds = s.Modules.Count(m => m.AutoPlant && m.AvailableSeeds == 0);

        if (noSeeds > 0)
        {
            score -= Math.Min(25, noSeeds * 8);
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = GreenhousePillar.StorageAndAutomation,
                Title = $"{noSeeds} Auto-Plant module(s) out of seeds",
                Evidence = "Auto-Plant cannot replant after harvest without available seeds.",
                Recommendation = "Restock seeds for those crops so production does not pause."
            });
        }

        if (noAutoPlant > 0 && s.Modules.Count >= 2)
        {
            score -= Math.Min(10, noAutoPlant * 2);
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = GreenhousePillar.StorageAndAutomation,
                Title = $"Enable Auto-Plant on {noAutoPlant} module(s)",
                Evidence = $"{noAutoPlant} active module(s) require manual replanting.",
                Recommendation = "Turn on Auto-Plant & Auto-Harvest to turn your greenhouse into reliable passive supply."
            });
        }

        return new GreenhousePillarScore
        {
            Pillar = GreenhousePillar.StorageAndAutomation,
            Label = "Storage & Auto",
            Score = Clamp(score),
            Summary = $"Fridge {fridgeRatio * 100:0}% | Norm {normRatio * 100:0}%"
        };
    }

    private static (GreenhousePillarScore Pillar, GreenhouseExpansionPlan Plan) EvaluateExpansionReadiness(
        GreenhouseSnapshot s,
        List<CropPlantingRecommendation> recs,
        List<GreenhouseFinding> findings)
    {
        int totalMods = s.Modules.Count;
        int activeMods = s.Modules.Count(m => m.IsPlanted);
        int emptyMods = totalMods - activeMods;
        float emptyRatio = totalMods > 0 ? emptyMods / (float)totalMods : 1f;
        float fridgeRatio = s.StorageFridgeCapacity > 0 ? s.StorageFridgeUsed / (float)s.StorageFridgeCapacity : 0f;
        float normRatio = s.StorageNormalCapacity > 0 ? s.StorageNormalUsed / (float)s.StorageNormalCapacity : 0f;

        int uncoveredVenueCrops = s.VenueCropDemands.Count(d => d.CurrentlyGrowingCount == 0);
        int lowStockUncovered = s.VenueCropDemands.Count(d => d.IsLowStockInAnyVenue && d.CurrentlyGrowingCount == 0);

        var recommendedModules = recs
            .Where(r => !string.IsNullOrWhiteSpace(r.RequiredModuleToBuy) && !r.RequiresHigherFarmingLevel)
            .Select(r => r.RequiredModuleToBuy)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();

        if (recommendedModules.Count == 0)
        {
            var topUnlocked = s.AvailableModuleTypes
                .Where(m => !m.IsLocked)
                .OrderByDescending(m => m.YieldBonus + m.GrowthSpeedBonus)
                .FirstOrDefault();
            if (topUnlocked != null)
                recommendedModules.Add(topUnlocked.Name);
        }

        // Decision priority: OptimizeFirst -> ExpandStorage -> AcquireNewGreenhouse -> AddModules -> Balanced
        if (totalMods == 0 || !s.HasConsole || emptyRatio >= 0.35f)
        {
            string why = !s.HasConsole
                ? "Place a Greenhouse Console first before expanding."
                : totalMods == 0
                    ? "Place your first farming modules before planning expansion."
                    : $"{emptyMods}/{totalMods} installed module(s) are currently empty — fill existing capacity before buying more.";

            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = GreenhousePillar.ExpansionReadiness,
                Title = "Optimize current greenhouse before expanding",
                Evidence = why,
                Recommendation = "Fill empty modules with recommended venue crops and set up console/compost first."
            });

            return (
                new GreenhousePillarScore { Pillar = GreenhousePillar.ExpansionReadiness, Label = "Expansion", Score = 62, Summary = "Optimize first" },
                new GreenhouseExpansionPlan
                {
                    Status = GreenhouseExpansionStatus.OptimizeFirst,
                    CurrentModules = totalMods,
                    RecommendedTargetModules = totalMods,
                    RecommendedModulesToBuy = Array.Empty<string>(),
                    Rationale = why
                }
            );
        }

        if (fridgeRatio >= 0.85f || normRatio >= 0.85f)
        {
            string why = $"Storage is saturated (Fridge {fridgeRatio * 100:0}%, Normal {normRatio * 100:0}%). Adding crop output without space will stall Auto-Harvest.";
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = GreenhousePillar.ExpansionReadiness,
                Title = "Expand storage before adding more modules",
                Evidence = why,
                Recommendation = "Move crops to venue storage or add cupboard/fridge furniture first."
            });

            return (
                new GreenhousePillarScore { Pillar = GreenhousePillar.ExpansionReadiness, Label = "Expansion", Score = 68, Summary = "Expand storage" },
                new GreenhouseExpansionPlan
                {
                    Status = GreenhouseExpansionStatus.ExpandStorage,
                    CurrentModules = totalMods,
                    RecommendedTargetModules = totalMods,
                    RecommendedModulesToBuy = Array.Empty<string>(),
                    Rationale = why
                }
            );
        }

        int ownedUpgrades = s.Upgrades.Count(u => u.IsOwned);
        bool wellUpgraded = !s.UpgradesUnlocked || s.Upgrades.Count == 0 || ownedUpgrades >= Math.Max(1, s.Upgrades.Count / 2);

        if (totalMods >= 8 && wellUpgraded && uncoveredVenueCrops > 0 && s.TotalGreenhousesInGame > s.OwnedGreenhousesCount)
        {
            string priceNote = s.NextAvailableGreenhousePrice > 0 ? $" (~{s.NextAvailableGreenhousePrice} coins)" : "";
            string why = $"Greenhouse is heavily utilized ({activeMods}/{totalMods} active, {ownedUpgrades}/{s.Upgrades.Count} upgrades) with {uncoveredVenueCrops} uncovered venue crop(s).";
            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = GreenhousePillar.ExpansionReadiness,
                Title = $"Ready to acquire a new greenhouse{priceNote}",
                Evidence = why,
                Recommendation = "Buy/rent an additional greenhouse to dedicate separate climate zones for different crop families."
            });

            return (
                new GreenhousePillarScore { Pillar = GreenhousePillar.ExpansionReadiness, Label = "Expansion", Score = 92, Summary = "Ready for 2nd GH" },
                new GreenhouseExpansionPlan
                {
                    Status = GreenhouseExpansionStatus.AcquireNewGreenhouse,
                    CurrentModules = totalMods,
                    RecommendedTargetModules = totalMods + Math.Max(2, uncoveredVenueCrops),
                    RecommendedModulesToBuy = recommendedModules,
                    Rationale = why
                }
            );
        }

        if (uncoveredVenueCrops > 0 || lowStockUncovered > 0)
        {
            int addCount = Math.Min(4, Math.Max(1, uncoveredVenueCrops));
            int targetMods = totalMods + addCount;
            string modHint = recommendedModules.Count > 0 ? $" ({string.Join(", ", recommendedModules)})" : "";
            string why = $"{activeMods}/{totalMods} modules active, with {uncoveredVenueCrops} venue crop(s) not yet growing.";

            findings.Add(new GreenhouseFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = GreenhousePillar.ExpansionReadiness,
                Title = $"Add {addCount} module(s) ({totalMods} -> {targetMods})",
                Evidence = why,
                Recommendation = $"Expand from {totalMods} to {targetMods} modules{modHint} to cover your active venue menus."
            });

            return (
                new GreenhousePillarScore { Pillar = GreenhousePillar.ExpansionReadiness, Label = "Expansion", Score = 86, Summary = $"Add mods ({totalMods}->{targetMods})" },
                new GreenhouseExpansionPlan
                {
                    Status = GreenhouseExpansionStatus.AddModules,
                    CurrentModules = totalMods,
                    RecommendedTargetModules = targetMods,
                    RecommendedModulesToBuy = recommendedModules,
                    Rationale = why
                }
            );
        }

        return (
            new GreenhousePillarScore { Pillar = GreenhousePillar.ExpansionReadiness, Label = "Expansion", Score = 90, Summary = $"Balanced ({totalMods} mods)" },
            new GreenhouseExpansionPlan
            {
                Status = GreenhouseExpansionStatus.Balanced,
                CurrentModules = totalMods,
                RecommendedTargetModules = totalMods,
                RecommendedModulesToBuy = Array.Empty<string>(),
                Rationale = "All active venue crop demands are covered and module capacity is well balanced."
            }
        );
    }

    public static string ComputeFingerprint(GreenhouseSnapshot s)
    {
        var sb = new StringBuilder(256);
        sb.Append("GH|").Append(s.GreenhouseId).Append('|')
          .Append(s.CurrentDay).Append('|')
          .Append(s.FarmingLevel).Append('|')
          .Append(s.HasConsole ? '1' : '0').Append('|')
          .Append(s.Temperature.ToString("0.0")).Append('|')
          .Append(s.Humidity.ToString("0.0")).Append('|')
          .Append(s.Brightness.ToString("0.0")).Append('|')
          .Append(s.CompostingMachinesCount).Append('|')
          .Append(s.HasCompost ? '1' : '0').Append('|')
          .Append(s.Modules.Count).Append('|')
          .Append(s.Upgrades.Count(u => u.IsOwned)).Append('|')
          .Append(s.StorageNormalUsed).Append('/').Append(s.StorageFridgeUsed);

        foreach (var m in s.Modules.OrderBy(x => x.ModuleName, StringComparer.Ordinal))
        {
            sb.Append('|').Append(m.ModuleName).Append(':').Append(m.PlantedCropName).Append(':').Append(m.ReadyForHarvest ? '1' : '0');
        }

        foreach (var d in s.VenueCropDemands.OrderBy(x => x.CropName, StringComparer.Ordinal))
        {
            sb.Append('|').Append(d.CropName).Append(':').Append(d.UsedInDishesCount).Append(':').Append(d.IsLowStockInAnyVenue ? '1' : '0');
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    private static int Clamp(double value) => Math.Clamp((int)Math.Round(value), 0, 100);
}
