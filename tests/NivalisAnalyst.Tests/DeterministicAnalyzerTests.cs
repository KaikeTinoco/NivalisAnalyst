using NivalisAnalyst.Core.Analysis;
using NivalisAnalyst.Core.Models;
using Xunit;

namespace NivalisAnalyst.Tests;

public class DeterministicAnalyzerTests
{
    private static VenueSnapshot BaseHealthySnapshot() => new()
    {
        VenueId = "venue-1",
        VenueName = "Neon Ramen",
        DistrictName = "Lowtown",
        Level = 2,
        Tier = 1,
        IsOpen = true,
        CurrentDay = 10,
        AvgReviewScore = 4.6f,
        DayScore = 4.5f,
        LifetimeReviewCount = 40,
        TotalVisits = 120,
        MealsServed = 110,
        CurrentCustomers = 4,
        TablesCount = 2,
        SeatsCount = 4,
        TotalChairSpots = 8,
        TableSlotsCount = 4,
        UncoveredSeatsCount = 0,
        TablesAlwaysCovered = false,
        HasUmbrella = true,
        AppliancesCount = 3,
        MaxTables = 4,
        MaxStaff = 4,
        MaxMenuItems = 6,
        CleanlinessScore = 0.95f,
        AverageFurnitureComfort = 0.85f,
        DecayedFurnitureCount = 0,
        DecorationsCount = 4,
        AvailableDecorationSpots = 0,
        StorageNormalUsed = 10,
        StorageNormalCapacity = 30,
        StorageFridgeUsed = 8,
        StorageFridgeCapacity = 24,
        Staff = new StaffSnapshot { TotalStaff = 2, Cooks = 1, Servers = 1, Cleaners = 0, AverageHappiness = 88f },
        Demographics = new[]
        {
            new DemographicGroupSnapshot { Name = "Workers", Share = 0.6f, LikeStyle = "Industrial", DislikeStyle = "ArtDeco", MenuSatisfaction = 86f },
            new DemographicGroupSnapshot { Name = "Hipsters", Share = 0.4f, LikeStyle = "Contemporary", DislikeStyle = "None", MenuSatisfaction = 82f }
        },
        MenuItems = new[]
        {
            new MenuItemSnapshot { Name = "Pork Ramen", CurrentPrice = 28, SuggestedPrice = 28, PriceSource = "PriceAdvisor", CurrentSatisfaction = 86f, SuggestedSatisfaction = 86f },
            new MenuItemSnapshot { Name = "Green Tea", IsDrink = true, CurrentPrice = 10, SuggestedPrice = 10, PriceSource = "PriceAdvisor", CurrentSatisfaction = 84f, SuggestedSatisfaction = 84f }
        },
        Reviews = new[]
        {
            new ReviewSnapshot { Score = 5f, Positive = true, Day = 10, MainItem = "Pork Ramen", Text = "Delicious!" },
            new ReviewSnapshot { Score = 4.5f, Positive = true, Day = 10, MainItem = "Green Tea", Text = "Cozy spot." },
            new ReviewSnapshot { Score = 4.5f, Positive = true, Day = 9, MainItem = "Pork Ramen", Text = "Fast service." },
            new ReviewSnapshot { Score = 4.5f, Positive = true, Day = 9, MainItem = "Pork Ramen", Text = "Great price." }
        },
        PriceAdvisorActive = true,
        PriceAdvisorTargetSatisfaction = 80f
    };

    [Fact]
    public void HealthyVenueWithHeadroom_SuggestsSafeExpansionFromXToY()
    {
        var snap = BaseHealthySnapshot();

        var report = DeterministicAnalyzer.Analyze(snap);

        Assert.Equal(CapacityStatus.CanExpand, report.Capacity.Status);
        Assert.Equal(4, report.Capacity.CurrentSeats);
        Assert.True(report.Capacity.RecommendedTargetSeats > report.Capacity.CurrentSeats);
        Assert.Contains(report.Findings, f =>
            f.Pillar == DiagnosticPillar.CapacityAndDemand &&
            f.Severity == FindingSeverity.Opportunity &&
            f.Title.Contains("4 ->"));
        Assert.DoesNotContain(report.Findings, f => f.Severity == FindingSeverity.Critical);
        Assert.True(report.OverallHealthScore >= 80);
    }

    [Fact]
    public void UncoveredSeatsWithRainAndSnow_ReportsWeatherExposureAndRecommendsCovers()
    {
        var snap = BaseHealthySnapshot() with
        {
            UncoveredSeatsCount = 4,
            TablesAlwaysCovered = false,
            HasUmbrella = false,
            Reviews = new[]
            {
                new ReviewSnapshot { Score = 2f, Positive = false, Day = 10, RainDiscomfort = 0.8f, Text = "Got soaked in the rain." },
                new ReviewSnapshot { Score = 2.5f, Positive = false, Day = 10, RainDiscomfort = 0.7f, SnowDiscomfort = 0.4f, Text = "Too cold and wet." },
                new ReviewSnapshot { Score = 2f, Positive = false, Day = 9, RainDiscomfort = 0.9f, Text = "No umbrella!" }
            }
        };

        var report = DeterministicAnalyzer.Analyze(snap);

        Assert.Equal(3, report.ReviewIssues.RainDiscomfortCount);
        Assert.Equal(1, report.ReviewIssues.SnowDiscomfortCount);
        var weatherFinding = Assert.Single(report.Findings, f => f.Title == "Customers exposed to bad weather");
        Assert.Equal(FindingSeverity.Critical, weatherFinding.Severity);
        Assert.Contains("umbrellas", weatherFinding.Recommendation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MissedOrdersAndLowService_DetectsOverbooking()
    {
        var snap = BaseHealthySnapshot() with
        {
            SeatsCount = 12,
            TablesCount = 4,
            TotalChairSpots = 12,
            MaxTables = 4,
            Staff = new StaffSnapshot { TotalStaff = 1, Cooks = 1, Servers = 0, AverageHappiness = 75f },
            Reviews = new[]
            {
                new ReviewSnapshot { Score = 1f, Positive = false, Day = 10, WasOrderTaken = false, ServiceQuality = 0.2f },
                new ReviewSnapshot { Score = 2f, Positive = false, Day = 10, AllFoodDelivered = false, ServiceQuality = 0.3f },
                new ReviewSnapshot { Score = 2f, Positive = false, Day = 9, WasOrderTaken = false, ServiceQuality = 0.4f },
                new ReviewSnapshot { Score = 4f, Positive = true, Day = 9, ServiceQuality = 0.8f }
            }
        };

        var report = DeterministicAnalyzer.Analyze(snap);

        Assert.Equal(CapacityStatus.Overbooked, report.Capacity.Status);
        Assert.True(report.Capacity.RecommendedTargetSeats < snap.SeatsCount);
        Assert.Contains(report.Findings, f => f.Severity == FindingSeverity.Critical && f.Pillar == DiagnosticPillar.CapacityAndDemand);
    }

    [Fact]
    public void LargeVenueWithVeryLowTraffic_DetectsUnderutilized()
    {
        var snap = BaseHealthySnapshot() with
        {
            AvgReviewScore = 3.2f,
            CurrentDay = 12,
            MealsServed = 18, // 1.5 meals/day for 12 seats
            TotalVisits = 20,
            CurrentCustomers = 0,
            TablesCount = 4,
            SeatsCount = 12,
            TotalChairSpots = 12,
            MaxTables = 4
        };

        var report = DeterministicAnalyzer.Analyze(snap);

        Assert.Equal(CapacityStatus.Underutilized, report.Capacity.Status);
        Assert.Contains(report.Findings, f => f.Title == "Underutilized seating capacity");
    }

    [Fact]
    public void DecorComfortDecayAndLevelGaps_AreReportedClearly()
    {
        var snap = BaseHealthySnapshot() with
        {
            AverageFurnitureComfort = 0.42f,
            DecayedFurnitureCount = 2,
            AvailableDecorationSpots = 3,
            DecorationsCount = 1,
            FurnitureStyleCounts = new Dictionary<string, int> { ["ArtDeco"] = 2 },
            NextLevelRequirements = new LevelRequirementsSnapshot
            {
                TargetLevel = 3,
                RequiredTables = 4,
                RequiredAppliances = 5,
                RequiredFridgeStorage = 40
            },
            Reviews = new[]
            {
                new ReviewSnapshot { Score = 2.5f, Positive = false, Day = 10, FurnitureComfort = 0.3f },
                new ReviewSnapshot { Score = 2.5f, Positive = false, Day = 10, FurnitureComfort = 0.4f }
            }
        };

        var report = DeterministicAnalyzer.Analyze(snap);

        Assert.Contains(report.Findings, f => f.Title.Contains("Low furniture comfort"));
        Assert.Contains(report.Findings, f => f.Title.Contains("worn/decayed furniture"));
        Assert.Contains(report.Findings, f => f.Title.Contains("Add decorations"));
        Assert.Contains(report.Findings, f => f.Title.Contains("Decor style clashes with Workers"));
        Assert.Contains(report.Findings, f => f.Title == "Level 3 upgrade checklist" && f.Evidence.Contains("appliances"));
    }

    [Fact]
    public void PriceAdvisorDiscrepancyAndOpenMenuSlots_ProducesAlignedFindings()
    {
        var snap = BaseHealthySnapshot() with
        {
            MenuItems = new[]
            {
                new MenuItemSnapshot { Name = "Expensive Sushi", CurrentPrice = 55, SuggestedPrice = 34, PriceSource = "PriceAdvisor", CurrentSatisfaction = 52f, SuggestedSatisfaction = 84f },
                new MenuItemSnapshot { Name = "Cheap Tea", IsDrink = true, CurrentPrice = 6, SuggestedPrice = 12, PriceSource = "PriceAdvisor", CurrentSatisfaction = 92f, SuggestedSatisfaction = 86f }
            },
            RecommendedNewRecipes = new[]
            {
                new RecommendedRecipeSnapshot { Name = "Soy Ramen", SuggestedPrice = 24, EstimatedProfit = 14, Satisfaction = 88f, Source = "PriceAdvisor" }
            }
        };

        var report = DeterministicAnalyzer.Analyze(snap);

        Assert.Contains(report.Findings, f => f.Title.Contains("overpriced vs NivalisPriceAdvisor") && f.Severity == FindingSeverity.Critical);
        Assert.Contains(report.Findings, f => f.Title.Contains("underpriced"));
        Assert.Contains(report.Findings, f => f.Title.Contains("Add new menu items") && f.Evidence.Contains("Soy Ramen"));
    }
}
