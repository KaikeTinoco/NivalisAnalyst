namespace NivalisAnalyst.Core.Models;

public enum GreenhousePillar
{
    CropDemandMatch,
    ModuleUtilization,
    EnvironmentTuning,
    ProgressionAndUpgrades,
    ExpansionReadiness,
    StorageAndAutomation
}

public enum GreenhouseExpansionStatus
{
    OptimizeFirst,
    Balanced,
    AddModules,
    ExpandStorage,
    AcquireNewGreenhouse
}

public sealed record GreenhousePillarScore
{
    public GreenhousePillar Pillar { get; init; }
    public string Label { get; init; } = "";
    public int Score { get; init; }
    public string Summary { get; init; } = "";
}

public sealed record EnvironmentTargetRecommendation
{
    public float CurrentTemp { get; init; }
    public float TargetTemp { get; init; }
    public float CurrentHumidity { get; init; }
    public float TargetHumidity { get; init; }
    public float CurrentBrightness { get; init; }
    public float TargetBrightness { get; init; }
    public bool ConditionsUnlocked { get; init; }
    public string Rationale { get; init; } = "";
}

public sealed record CropPlantingRecommendation
{
    public string CropName { get; init; } = "";
    /// <summary>High | Medium | Low</summary>
    public string Priority { get; init; } = "Medium";
    public string Reason { get; init; } = "";
    public string CompatibleInstalledModule { get; init; } = "";
    public string RequiredModuleToBuy { get; init; } = "";
    public bool RequiresHigherFarmingLevel { get; init; }
    public int RequiredFarmingLevel { get; init; }
    public double EstimatedValueScore { get; init; }
}

public sealed record GreenhouseExpansionPlan
{
    public GreenhouseExpansionStatus Status { get; init; } = GreenhouseExpansionStatus.Balanced;
    public int CurrentModules { get; init; }
    public int RecommendedTargetModules { get; init; }
    public IReadOnlyList<string> RecommendedModulesToBuy { get; init; } = Array.Empty<string>();
    public string Rationale { get; init; } = "";
}

public sealed record GreenhouseFinding
{
    public FindingSeverity Severity { get; init; }
    public GreenhousePillar Pillar { get; init; }
    public string Title { get; init; } = "";
    public string Evidence { get; init; } = "";
    public string Recommendation { get; init; } = "";
}

public sealed record GreenhouseDiagnosticsReport
{
    public string GreenhouseId { get; init; } = "";
    public string GreenhouseName { get; init; } = "";
    public int GameDay { get; init; }
    public int OverallHealthScore { get; init; }
    public IReadOnlyList<GreenhousePillarScore> Pillars { get; init; } = Array.Empty<GreenhousePillarScore>();
    public EnvironmentTargetRecommendation EnvironmentTarget { get; init; } = new();
    public GreenhouseExpansionPlan Expansion { get; init; } = new();
    public IReadOnlyList<CropPlantingRecommendation> PlantingRecommendations { get; init; } = Array.Empty<CropPlantingRecommendation>();
    public IReadOnlyList<GreenhouseFinding> Findings { get; init; } = Array.Empty<GreenhouseFinding>();
    public string SnapshotFingerprint { get; init; } = "";
}
