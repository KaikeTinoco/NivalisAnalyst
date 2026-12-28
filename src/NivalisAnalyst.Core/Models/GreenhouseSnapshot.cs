namespace NivalisAnalyst.Core.Models;

public sealed record GreenhouseSnapshot
{
    public string GreenhouseId { get; init; } = "";
    public string GreenhouseName { get; init; } = "";
    public int CurrentDay { get; init; } = 1;

    public int OwnedGreenhousesCount { get; init; } = 1;
    public int TotalGreenhousesInGame { get; init; } = 1;
    public int NextAvailableGreenhousePrice { get; init; }

    public int FarmingLevel { get; init; } = 1;
    public bool ConditionsSetupUnlocked { get; init; }
    public bool UpgradesUnlocked { get; init; }
    public bool HasConsole { get; init; } = true;

    public float Temperature { get; init; }
    public float Humidity { get; init; }
    public float Brightness { get; init; }

    public int CompostingMachinesCount { get; init; }
    public bool HasCompost { get; init; }
    public float CompostSpeedBonus { get; init; }
    public float UpgradeYieldBonus { get; init; }
    public float UpgradeSpeedBonus { get; init; }
    public float ExperienceYieldBonus { get; init; }
    public float ExperienceSpeedBonus { get; init; }

    public float DailyCost { get; init; }
    public int StorageNormalUsed { get; init; }
    public int StorageNormalCapacity { get; init; }
    public int StorageFridgeUsed { get; init; }
    public int StorageFridgeCapacity { get; init; }

    public IReadOnlyList<GreenhouseModuleSnapshot> Modules { get; init; } = Array.Empty<GreenhouseModuleSnapshot>();
    public IReadOnlyList<FarmingModuleCatalogEntry> AvailableModuleTypes { get; init; } = Array.Empty<FarmingModuleCatalogEntry>();
    public IReadOnlyList<GreenhouseUpgradeSnapshot> Upgrades { get; init; } = Array.Empty<GreenhouseUpgradeSnapshot>();
    public IReadOnlyList<PlantCatalogEntry> PlantCatalog { get; init; } = Array.Empty<PlantCatalogEntry>();
    public IReadOnlyList<VenueCropDemandSnapshot> VenueCropDemands { get; init; } = Array.Empty<VenueCropDemandSnapshot>();
    public IReadOnlyList<string> VenuesNotUsingGreenhouseStock { get; init; } = Array.Empty<string>();
}

public sealed record GreenhouseModuleSnapshot
{
    public string ModuleName { get; init; } = "";
    public string PlantedCropName { get; init; } = "";
    public string LastPlantedCropName { get; init; } = "";
    public bool IsPlanted { get; init; }
    public bool ReadyForHarvest { get; init; }
    /// <summary>0..1 growth progress.</summary>
    public float GrowthProgress { get; init; }
    public bool AutoHarvest { get; init; }
    public bool AutoPlant { get; init; }
    public float ExpectedYield { get; init; }
    public int GrowthSpeedPercent { get; init; }
    /// <summary>0..1 environmental condition match factor.</summary>
    public float ConditionFactor { get; init; } = 1f;
    public int AvailableSeeds { get; init; }
    public IReadOnlyList<string> SupportedCrops { get; init; } = Array.Empty<string>();
    public float ModuleYieldBonus { get; init; }
    public float ModuleSpeedBonus { get; init; }
}

public sealed record FarmingModuleCatalogEntry
{
    public string Name { get; init; } = "";
    public int BasePrice { get; init; }
    public int RequiredFarmingLevel { get; init; }
    public bool IsLocked { get; init; }
    public float YieldBonus { get; init; }
    public float GrowthSpeedBonus { get; init; }
    public IReadOnlyList<string> SupportedCrops { get; init; } = Array.Empty<string>();
}

public sealed record GreenhouseUpgradeSnapshot
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public int BuyPrice { get; init; }
    public float YieldBonus { get; init; }
    public float GrowthSpeedBonus { get; init; }
    public int RequiredFarmingLevel { get; init; }
    public bool IsOwned { get; init; }
    public bool IsUnlocked { get; init; }
}

public sealed record PlantCatalogEntry
{
    public string Name { get; init; } = "";
    public int BaseMarketPrice { get; init; }
    public int Yield { get; init; }
    public float GrowthDuration { get; init; }
    public float OptimalTemperature { get; init; }
    public float OptimalHumidity { get; init; }
    public float OptimalBrightness { get; init; }
    public bool RequiresRefrigeration { get; init; }
    public bool WasHarvestedBefore { get; init; }
    public int AvailableSeeds { get; init; }
    public int StockInGreenhouse { get; init; }
}

public sealed record VenueCropDemandSnapshot
{
    public string CropName { get; init; } = "";
    public int UsedInDishesCount { get; init; }
    public int UsedInVenuesCount { get; init; }
    public IReadOnlyList<string> VenueNames { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> DishNames { get; init; } = Array.Empty<string>();
    public bool IsLowStockInAnyVenue { get; init; }
    public bool AnyVenueUsesGreenhouseStock { get; init; }
    public int CurrentlyGrowingCount { get; init; }
    public int StockInGreenhouse { get; init; }
    public int MarketPrice { get; init; }
}
