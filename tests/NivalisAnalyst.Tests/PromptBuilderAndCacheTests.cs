using NivalisAnalyst.Core.AI;
using NivalisAnalyst.Core.Analysis;
using NivalisAnalyst.Core.Cache;
using NivalisAnalyst.Core.Models;
using Xunit;

namespace NivalisAnalyst.Tests;

public class PromptBuilderAndCacheTests
{
    [Fact]
    public void SelectReviewsForPrompt_RespectsLimitAndPrioritizesNegatives()
    {
        var reviews = Enumerable.Range(1, 20)
            .Select(i => new ReviewSnapshot
            {
                Day = i,
                Score = i <= 10 ? 2f : 5f,
                Positive = i > 10,
                Text = $"Review {i}"
            })
            .ToList();

        var selected = PromptBuilder.SelectReviewsForPrompt(reviews, maxReviews: 8);

        Assert.Equal(8, selected.Count);
        int negCount = selected.Count(r => !r.Positive);
        Assert.True(negCount >= 6, $"Expected at least 6 negative reviews, got {negCount}");
    }

    [Fact]
    public void Build_IncludesLanguageCapacityWeatherAndPriceAdvisorData()
    {
        var snap = new VenueSnapshot
        {
            VenueId = "v1",
            VenueName = "Cloud Noodle",
            DistrictName = "Meridian Market",
            CurrentDay = 5,
            AvgReviewScore = 4.4f,
            TablesCount = 2,
            SeatsCount = 4,
            TotalChairSpots = 8,
            UncoveredSeatsCount = 2,
            MealsServed = 30,
            PriceAdvisorActive = true,
            PriceAdvisorTargetSatisfaction = 80f,
            MenuItems = new[]
            {
                new MenuItemSnapshot { Name = "Spicy Ramen", CurrentPrice = 30, SuggestedPrice = 28, PriceSource = "PriceAdvisor", CurrentSatisfaction = 79f, SuggestedSatisfaction = 84f }
            },
            Reviews = new[]
            {
                new ReviewSnapshot { Score = 4.5f, Positive = true, Day = 5, Text = "Great!" },
                new ReviewSnapshot { Score = 4.5f, Positive = true, Day = 5, Text = "Nice!" },
                new ReviewSnapshot { Score = 4.5f, Positive = true, Day = 4, Text = "Loved it!" },
                new ReviewSnapshot { Score = 4.5f, Positive = true, Day = 4, Text = "Solid!" }
            }
        };

        var report = DeterministicAnalyzer.Analyze(snap);
        var built = PromptBuilder.Build(snap, report, reportLanguage: "pt-BR", maxReviews: 10);

        Assert.Contains("pt-BR", built.SystemPrompt);
        Assert.Contains("expand from X to Y", built.SystemPrompt);
        Assert.Contains("Cloud Noodle", built.UserPayload);
        Assert.Contains("CanExpand", built.UserPayload);
        Assert.Contains("Spicy Ramen", built.UserPayload);
        Assert.Contains("\"uncoveredSeats\":2", built.UserPayload);
    }

    [Fact]
    public void ReportCache_DetectsStaleWhenFingerprintChanges()
    {
        var cache = new ReportCache();
        var baseSnap = new VenueSnapshot
        {
            VenueId = "v1",
            VenueName = "Bar One",
            CurrentDay = 3,
            SeatsCount = 4,
            MenuItems = new[]
            {
                new MenuItemSnapshot { Name = "Drink A", CurrentPrice = 10, SuggestedPrice = 10 }
            }
        };

        var report1 = DeterministicAnalyzer.Analyze(baseSnap);
        cache.StoreAiResult(report1, new AiAnalysisResult { Success = true, Content = "Advice v1" });

        Assert.False(cache.IsAiStale("v1", report1.SnapshotFingerprint));

        var changedSnap = baseSnap with
        {
            MenuItems = new[]
            {
                new MenuItemSnapshot { Name = "Drink A", CurrentPrice = 14, SuggestedPrice = 10 }
            }
        };
        var report2 = DeterministicAnalyzer.Analyze(changedSnap);

        Assert.True(cache.IsAiStale("v1", report2.SnapshotFingerprint));
    }
}
