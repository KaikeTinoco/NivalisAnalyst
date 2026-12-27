namespace NivalisAnalyst.Core.Models;

public sealed record VenueSnapshot
{
    public string VenueId { get; init; } = "";
    public string VenueName { get; init; } = "";
    public string DistrictName { get; init; } = "Unknown";
    public int Level { get; init; } = 1;
    public int Tier { get; init; } = 1;
    public bool IsOpen { get; init; }
    public int CurrentDay { get; init; } = 1;

    // Ratings & traffic
    /// <summary>Normalized 0..5 star rating.</summary>
    public float AvgReviewScore { get; init; }
    /// <summary>Raw game average review score if tracked separately (0..5 normalized).</summary>
    public float DayScore { get; init; }
    public int LifetimeReviewCount { get; init; }
    public int TotalVisits { get; init; }
    public int MealsServed { get; init; }
    public int CurrentCustomers { get; init; }

    // Finances
    public float DailyExpenses { get; init; }
    public float RecentAverageDayIncome { get; init; }
    public int RecentProfit { get; init; }

    // Capacity & layout
    public int TablesCount { get; init; }
    public int SeatsCount { get; init; }
    public int TotalChairSpots { get; init; }
    public int TableSlotsCount { get; init; }
    public int UncoveredSeatsCount { get; init; }
    public bool TablesAlwaysCovered { get; init; }
    public bool HasUmbrella { get; init; }
    public int AppliancesCount { get; init; }
    public int MaxTables { get; init; }
    public int MaxStaff { get; init; }
    public int MaxMenuItems { get; init; }
    public LevelRequirementsSnapshot? NextLevelRequirements { get; init; }

    // Environment & furniture
    /// <summary>0..1 cleanliness score (1 = spotless).</summary>
    public float CleanlinessScore { get; init; } = 1f;
    /// <summary>0..1 or normalized comfort score.</summary>
    public float AverageFurnitureComfort { get; init; } = 1f;
    public int DecayedFurnitureCount { get; init; }
    public int DecorationsCount { get; init; }
    public int AvailableDecorationSpots { get; init; }
    public int StolenFurnitureCount { get; init; }
    public bool HasCrimeIncident { get; init; }
    public IReadOnlyDictionary<string, int> FurnitureStyleCounts { get; init; } = new Dictionary<string, int>();

    // Storage & stock
    public int StorageNormalUsed { get; init; }
    public int StorageNormalCapacity { get; init; }
    public int StorageFridgeUsed { get; init; }
    public int StorageFridgeCapacity { get; init; }
    public IReadOnlyList<string> LowStockRecipes { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> CraftingErrors { get; init; } = Array.Empty<string>();

    // People & menu
    public StaffSnapshot Staff { get; init; } = new();
    public IReadOnlyList<DemographicGroupSnapshot> Demographics { get; init; } = Array.Empty<DemographicGroupSnapshot>();
    public IReadOnlyList<MenuItemSnapshot> MenuItems { get; init; } = Array.Empty<MenuItemSnapshot>();
    public IReadOnlyList<RecommendedRecipeSnapshot> RecommendedNewRecipes { get; init; } = Array.Empty<RecommendedRecipeSnapshot>();
    public IReadOnlyList<ReviewSnapshot> Reviews { get; init; } = Array.Empty<ReviewSnapshot>();

    // PriceAdvisor integration
    public bool PriceAdvisorActive { get; init; }
    public float PriceAdvisorTargetSatisfaction { get; init; } = 80f;
}

public sealed record StaffSnapshot
{
    public int TotalStaff { get; init; }
    public int Cooks { get; init; }
    public int Servers { get; init; }
    public int Cleaners { get; init; }
    public int Managers { get; init; }
    /// <summary>0..100 normalized staff happiness.</summary>
    public float AverageHappiness { get; init; } = 100f;
    public int AboutToQuitCount { get; init; }
}

public sealed record DemographicGroupSnapshot
{
    public string Name { get; init; } = "";
    /// <summary>0..1 population share in this district.</summary>
    public float Share { get; init; }
    public string LikeStyle { get; init; } = "None";
    public string DislikeStyle { get; init; } = "None";
    /// <summary>0..100 average menu satisfaction for this group.</summary>
    public float MenuSatisfaction { get; init; }
    public float Popularity { get; init; }
}

public sealed record MenuItemSnapshot
{
    public string Name { get; init; } = "";
    public bool IsDrink { get; init; }
    /// <summary>Price in game coin cents/units (same scale as SuggestedPrice).</summary>
    public int CurrentPrice { get; init; }
    public int SuggestedPrice { get; init; }
    public string PriceSource { get; init; } = "NativeFallback";
    /// <summary>0..100 weighted satisfaction at current price.</summary>
    public float CurrentSatisfaction { get; init; }
    /// <summary>0..100 weighted satisfaction at suggested price.</summary>
    public float SuggestedSatisfaction { get; init; }
    public double EstimatedProfit { get; init; }
    public int OrdersCount { get; init; }
    public string SupplyState { get; init; } = "Nominal";
    public IReadOnlyList<MenuGroupScoreSnapshot> GroupScores { get; init; } = Array.Empty<MenuGroupScoreSnapshot>();
}

public sealed record MenuGroupScoreSnapshot
{
    public string GroupName { get; init; } = "";
    public float Share { get; init; }
    /// <summary>0..100 score at current price.</summary>
    public float ScoreNow { get; init; }
    /// <summary>0..100 score at suggested price.</summary>
    public float ScoreAtSuggested { get; init; }
    public bool OrdersNow { get; init; }
    public bool OrdersAtSuggested { get; init; }
}

public sealed record RecommendedRecipeSnapshot
{
    public string Name { get; init; } = "";
    public bool IsDrink { get; init; }
    public int SuggestedPrice { get; init; }
    public double EstimatedProfit { get; init; }
    public float Satisfaction { get; init; }
    public int SharedIngredientsCount { get; init; }
    public string Source { get; init; } = "NativeFallback";
}

public sealed record ReviewSnapshot
{
    /// <summary>Normalized 0..5 star score.</summary>
    public float Score { get; init; }
    public bool Positive { get; init; }
    public int Day { get; init; }
    public string MainItem { get; init; } = "";
    public string Text { get; init; } = "";
    public bool WasOrderTaken { get; init; } = true;
    /// <summary>0..1 cleanliness perceived by customer.</summary>
    public float RestaurantCleanliness { get; init; } = 1f;
    /// <summary>0..1 discomfort caused by rain (higher = worse).</summary>
    public float RainDiscomfort { get; init; }
    /// <summary>0..1 discomfort caused by snow (higher = worse).</summary>
    public float SnowDiscomfort { get; init; }
    /// <summary>0..1 comfort perceived by customer.</summary>
    public float FurnitureComfort { get; init; } = 1f;
    /// <summary>0..1 service quality perceived by customer.</summary>
    public float ServiceQuality { get; init; } = 1f;
    public bool AllFoodDelivered { get; init; } = true;
    public string DeliveredState { get; init; } = "";
}

public sealed record LevelRequirementsSnapshot
{
    public int TargetLevel { get; init; }
    public int? RequiredMealsServed { get; init; }
    public float? RequiredAvgReviews { get; init; }
    public int? RequiredTables { get; init; }
    public int? RequiredChairs { get; init; }
    public int? RequiredAppliances { get; init; }
    public int? RequiredStaff { get; init; }
    public int? RequiredNormalStorage { get; init; }
    public int? RequiredFridgeStorage { get; init; }
}
