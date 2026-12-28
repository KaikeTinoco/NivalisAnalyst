using NivalisAnalyst.Core.AI;
using NivalisAnalyst.Core.Analysis;
using NivalisAnalyst.Core.Models;
using Xunit;

namespace NivalisAnalyst.Tests;

public class GreenhouseAnalyzerTests
{
    private static GreenhouseSnapshot BaseSnapshot() => new()
    {
        GreenhouseId = "gh-1",
        GreenhouseName = "Lowtown Greenhouse",
        CurrentDay = 12,
        OwnedGreenhousesCount = 1,
        TotalGreenhousesInGame = 3,
        NextAvailableGreenhousePrice = 1500,
        FarmingLevel = 3,
        ConditionsSetupUnlocked = true,
        UpgradesUnlocked = true,
        HasConsole = true,
        Temperature = 22f,
        Humidity = 60f,
        Brightness = 70f,
        CompostingMachinesCount = 1,
        HasCompost = true,
        CompostSpeedBonus = 0.25f,
        StorageNormalUsed = 5,
        StorageNormalCapacity = 30,
        StorageFridgeUsed = 6,
        StorageFridgeCapacity = 30,
        Modules = new[]
        {
            new GreenhouseModuleSnapshot
            {
                ModuleName = "Basic Planter",
                PlantedCropName = "Green Onion",
                IsPlanted = true,
                GrowthProgress = 0.5f,
                AutoHarvest = true,
                AutoPlant = true,
                AvailableSeeds = 8,
                ConditionFactor = 0.95f,
                GrowthSpeedPercent = 125,
                SupportedCrops = new[] { "Green Onion", "Bok Choy" }
            },
            new GreenhouseModuleSnapshot
            {
                ModuleName = "Basic Planter",
                PlantedCropName = "Soybean",
                IsPlanted = true,
                GrowthProgress = 0.4f,
                AutoHarvest = true,
                AutoPlant = true,
                AvailableSeeds = 6,
                ConditionFactor = 0.92f,
                GrowthSpeedPercent = 120,
                SupportedCrops = new[] { "Soybean", "Green Onion" }
            }
        },
        AvailableModuleTypes = new[]
        {
            new FarmingModuleCatalogEntry { Name = "Basic Planter", BasePrice = 150, RequiredFarmingLevel = 1, IsLocked = false, SupportedCrops = new[] { "Green Onion", "Bok Choy", "Soybean" } },
            new FarmingModuleCatalogEntry { Name = "Hydro Rack Pro", BasePrice = 400, RequiredFarmingLevel = 2, IsLocked = false, YieldBonus = 0.30f, GrowthSpeedBonus = 0.25f, SupportedCrops = new[] { "Wasabi", "Green Onion", "Bok Choy" } },
            new FarmingModuleCatalogEntry { Name = "Elite Bio Pod", BasePrice = 900, RequiredFarmingLevel = 5, IsLocked = true, YieldBonus = 0.60f, GrowthSpeedBonus = 0.50f, SupportedCrops = new[] { "Truffle Mushroom" } }
        },
        Upgrades = new[]
        {
            new GreenhouseUpgradeSnapshot { Name = "LED Boost", BuyPrice = 300, YieldBonus = 0.15f, GrowthSpeedBonus = 0.20f, RequiredFarmingLevel = 2, IsOwned = false, IsUnlocked = true }
        },
        PlantCatalog = new[]
        {
            new PlantCatalogEntry { Name = "Green Onion", BaseMarketPrice = 8, Yield = 3, GrowthDuration = 12, OptimalTemperature = 22, OptimalHumidity = 60, OptimalBrightness = 70 },
            new PlantCatalogEntry { Name = "Bok Choy", BaseMarketPrice = 12, Yield = 2, GrowthDuration = 14, OptimalTemperature = 20, OptimalHumidity = 65, OptimalBrightness = 65 },
            new PlantCatalogEntry { Name = "Wasabi", BaseMarketPrice = 24, Yield = 2, GrowthDuration = 20, OptimalTemperature = 16, OptimalHumidity = 80, OptimalBrightness = 50 },
            new PlantCatalogEntry { Name = "Truffle Mushroom", BaseMarketPrice = 50, Yield = 1, GrowthDuration = 24, OptimalTemperature = 14, OptimalHumidity = 85, OptimalBrightness = 25 }
        }
    };

    [Fact]
    public void VenueLowStockCropAndDisabledStock_FlagsCriticalAndRecommendsPlanting()
    {
        var snap = BaseSnapshot() with
        {
            VenuesNotUsingGreenhouseStock = new[] { "Ramen Noir" },
            VenueCropDemands = new[]
            {
                new VenueCropDemandSnapshot
                {
                    CropName = "Bok Choy",
                    UsedInDishesCount = 2,
                    UsedInVenuesCount = 1,
                    VenueNames = new[] { "Ramen Noir" },
                    DishNames = new[] { "Pork Ramen", "Veggie Ramen" },
                    IsLowStockInAnyVenue = true,
                    CurrentlyGrowingCount = 0,
                    MarketPrice = 12
                }
            }
        };

        var report = GreenhouseAnalyzer.Analyze(snap);

        Assert.Contains(report.PlantingRecommendations, r => r.CropName == "Bok Choy" && r.Priority == "High");
        Assert.Contains(report.Findings, f => f.Severity == FindingSeverity.Critical && f.Title.Contains("low-stock venue ingredient"));
        Assert.Contains(report.Findings, f => f.Title.Contains("not pulling from Greenhouse stock"));
    }

    [Fact]
    public void LockedAndUnlockedModules_AreDistinguishedInRecommendations()
    {
        var snap = BaseSnapshot() with
        {
            VenueCropDemands = new[]
            {
                new VenueCropDemandSnapshot { CropName = "Wasabi", UsedInDishesCount = 1, UsedInVenuesCount = 1, CurrentlyGrowingCount = 0, MarketPrice = 24 },
                new VenueCropDemandSnapshot { CropName = "Truffle Mushroom", UsedInDishesCount = 1, UsedInVenuesCount = 1, CurrentlyGrowingCount = 0, MarketPrice = 50 }
            }
        };

        var report = GreenhouseAnalyzer.Analyze(snap);

        var wasabi = Assert.Single(report.PlantingRecommendations, r => r.CropName == "Wasabi");
        Assert.Equal("Hydro Rack Pro", wasabi.RequiredModuleToBuy);
        Assert.False(wasabi.RequiresHigherFarmingLevel);

        var truffle = Assert.Single(report.PlantingRecommendations, r => r.CropName == "Truffle Mushroom");
        Assert.Equal("Elite Bio Pod", truffle.RequiredModuleToBuy);
        Assert.True(truffle.RequiresHigherFarmingLevel);
        Assert.Equal(5, truffle.RequiredFarmingLevel);
    }

    [Fact]
    public void MisalignedEnvironmentAndMissingCompost_ProducesTargetsAndFindings()
    {
        var snap = BaseSnapshot() with
        {
            Temperature = 35f,
            Humidity = 25f,
            Brightness = 20f,
            CompostingMachinesCount = 0,
            HasCompost = false,
            CompostSpeedBonus = 0f,
            Modules = new[]
            {
                new GreenhouseModuleSnapshot
                {
                    ModuleName = "Basic Planter",
                    PlantedCropName = "Green Onion",
                    IsPlanted = true,
                    ConditionFactor = 0.50f,
                    SupportedCrops = new[] { "Green Onion" }
                }
            }
        };

        var report = GreenhouseAnalyzer.Analyze(snap);

        Assert.Equal(22f, report.EnvironmentTarget.TargetTemp);
        Assert.Equal(60f, report.EnvironmentTarget.TargetHumidity);
        Assert.Equal(70f, report.EnvironmentTarget.TargetBrightness);
        Assert.Contains(report.Findings, f => f.Title == "Tune greenhouse environment sliders" && f.Severity == FindingSeverity.Critical);
        Assert.Contains(report.Findings, f => f.Title.Contains("composting machine"));
    }

    [Fact]
    public void ExpansionDecisions_CoverOptimizeFirst_ExpandStorage_AddModules_AndAcquireNewGreenhouse()
    {
        // OptimizeFirst: empty modules
        var idle = BaseSnapshot() with
        {
            Modules = new[]
            {
                new GreenhouseModuleSnapshot { ModuleName = "Basic Planter", IsPlanted = false },
                new GreenhouseModuleSnapshot { ModuleName = "Basic Planter", IsPlanted = false }
            }
        };
        Assert.Equal(GreenhouseExpansionStatus.OptimizeFirst, GreenhouseAnalyzer.Analyze(idle).Expansion.Status);

        // ExpandStorage: fridge saturated
        var fullFridge = BaseSnapshot() with { StorageFridgeUsed = 28, StorageFridgeCapacity = 30 };
        Assert.Equal(GreenhouseExpansionStatus.ExpandStorage, GreenhouseAnalyzer.Analyze(fullFridge).Expansion.Status);

        // AddModules: all active, uncovered venue crop
        var addMods = BaseSnapshot() with
        {
            VenueCropDemands = new[]
            {
                new VenueCropDemandSnapshot { CropName = "Wasabi", UsedInDishesCount = 1, UsedInVenuesCount = 1, CurrentlyGrowingCount = 0 }
            }
        };
        var addReport = GreenhouseAnalyzer.Analyze(addMods);
        Assert.Equal(GreenhouseExpansionStatus.AddModules, addReport.Expansion.Status);
        Assert.True(addReport.Expansion.RecommendedTargetModules > addReport.Expansion.CurrentModules);
        Assert.Contains("Hydro Rack Pro", addReport.Expansion.RecommendedModulesToBuy);

        // AcquireNewGreenhouse: 8+ active modules, upgrades owned, uncovered demand, more greenhouses available
        var manyModules = Enumerable.Range(0, 8)
            .Select(_ => new GreenhouseModuleSnapshot { ModuleName = "Hydro Rack Pro", PlantedCropName = "Green Onion", IsPlanted = true, AutoHarvest = true, AutoPlant = true, AvailableSeeds = 5 })
            .ToList();
        var secondGh = BaseSnapshot() with
        {
            Modules = manyModules,
            Upgrades = new[]
            {
                new GreenhouseUpgradeSnapshot { Name = "LED Boost", IsOwned = true, IsUnlocked = true }
            },
            VenueCropDemands = new[]
            {
                new VenueCropDemandSnapshot { CropName = "Bok Choy", UsedInDishesCount = 2, UsedInVenuesCount = 1, CurrentlyGrowingCount = 0 }
            }
        };
        Assert.Equal(GreenhouseExpansionStatus.AcquireNewGreenhouse, GreenhouseAnalyzer.Analyze(secondGh).Expansion.Status);
    }

    [Fact]
    public void GreenhousePromptBuilder_IncludesLanguageDemandsAndExpansion()
    {
        var snap = BaseSnapshot() with
        {
            VenueCropDemands = new[]
            {
                new VenueCropDemandSnapshot { CropName = "Wasabi", UsedInDishesCount = 2, UsedInVenuesCount = 1, DishNames = new[] { "Spicy Ramen" }, CurrentlyGrowingCount = 0 }
            }
        };

        var report = GreenhouseAnalyzer.Analyze(snap);
        var built = GreenhousePromptBuilder.Build(snap, report, "pt-BR");

        Assert.Contains("pt-BR", built.SystemPrompt);
        Assert.Contains("Wasabi", built.UserPayload);
        Assert.Contains("Hydro Rack Pro", built.UserPayload);
        Assert.Contains("AddModules", built.UserPayload);
    }
}
