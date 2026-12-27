using System.Text.Json;
using NivalisAnalyst.Core.Models;

namespace NivalisAnalyst.Core.AI;

public sealed record BuiltPrompt(string SystemPrompt, string UserPayload);

public static class PromptBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public static BuiltPrompt Build(
        VenueSnapshot snapshot,
        DiagnosticsReport report,
        string reportLanguage = "pt-BR",
        int maxReviews = 25)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(report);

        string lang = string.IsNullOrWhiteSpace(reportLanguage) ? "pt-BR" : reportLanguage.Trim();
        int reviewLimit = Math.Clamp(maxReviews, 0, 100);

        var selectedReviews = SelectReviewsForPrompt(snapshot.Reviews, reviewLimit);

        string systemPrompt = $"""
            You are NivalisAnalyst, a pragmatic restaurant & venue operations advisor for the game Nivalis Nights.
            Write your entire response in language: {lang}.
            Rules:
            - Ground every claim STRICTLY in the provided JSON data. Never invent stats, prices, or recipes.
            - Do NOT contradict the deterministic pricing suggestions (especially when PriceAdvisorActive is true). Comment on gaps between CurrentPrice and SuggestedPrice.
            - Explicitly address every applicable lever:
              1. Weather exposure (rain/snow discomfort & uncovered seats -> advise adding umbrellas/overhead cover).
              2. Capacity & demand (if Overbooked, warn to add staff/appliances or trim tables; if CanExpand, state clearly you can expand from X to Y seats/tables without hurting rating; if Underutilized, diagnose low traffic).
              3. Decorations, furniture comfort, decayed/worn pieces, preferred/disliked district furniture styles, new menu items for open slots, and missing level-upgrade items.
            - Format cleanly for a compact in-game panel using plain headings and short bullets (no wide markdown tables).
            Sections required:
            1. Executive Summary (2-3 sentences)
            2. Top 3 Root Causes (tie customer review text to numeric evidence)
            3. Prioritized Action Plan (ordered by rating impact)
            4. Capacity, Weather & Upgrades (expansion X->Y / overbooking / low traffic, covers, decor, next level)
            5. Menu & Pricing Notes (PriceAdvisor alignment + recommended new items)
            """;

        var payload = new
        {
            venue = new
            {
                name = snapshot.VenueName,
                district = snapshot.DistrictName,
                level = snapshot.Level,
                tier = snapshot.Tier,
                day = snapshot.CurrentDay,
                isOpen = snapshot.IsOpen,
                avgRating = Math.Round(snapshot.AvgReviewScore, 2),
                overallHealth = report.OverallHealthScore,
                totalVisits = snapshot.TotalVisits,
                mealsServed = snapshot.MealsServed,
                currentCustomers = snapshot.CurrentCustomers,
                dailyExpenses = Math.Round(snapshot.DailyExpenses, 1),
                recentAvgIncome = Math.Round(snapshot.RecentAverageDayIncome, 1),
                recentProfit = snapshot.RecentProfit
            },
            capacity = new
            {
                status = report.Capacity.Status.ToString(),
                currentSeats = report.Capacity.CurrentSeats,
                recommendedTargetSeats = report.Capacity.RecommendedTargetSeats,
                currentTables = report.Capacity.CurrentTables,
                recommendedTargetTables = report.Capacity.RecommendedTargetTables,
                totalChairSpots = snapshot.TotalChairSpots,
                tableSlotsCount = snapshot.TableSlotsCount,
                maxTables = snapshot.MaxTables,
                maxStaff = snapshot.MaxStaff,
                maxMenuItems = snapshot.MaxMenuItems,
                appliancesCount = snapshot.AppliancesCount,
                seatsPerServiceStaff = Math.Round(report.Capacity.SeatsPerStaff, 1),
                estimatedMealsPerDay = Math.Round(report.Capacity.EstimatedMealsPerDay, 1),
                orderFailureRate = Math.Round(report.Capacity.OrderFailureRate, 2),
                rationale = report.Capacity.Rationale
            },
            environment = new
            {
                cleanlinessPct = Math.Round(snapshot.CleanlinessScore * 100, 0),
                avgComfort = Math.Round(snapshot.AverageFurnitureComfort, 2),
                tablesAlwaysCovered = snapshot.TablesAlwaysCovered,
                uncoveredSeats = snapshot.UncoveredSeatsCount,
                hasUmbrella = snapshot.HasUmbrella,
                decayedFurniture = snapshot.DecayedFurnitureCount,
                stolenFurniture = snapshot.StolenFurnitureCount,
                decorationsCount = snapshot.DecorationsCount,
                availableDecorSpots = snapshot.AvailableDecorationSpots,
                furnitureStyles = snapshot.FurnitureStyleCounts
            },
            stockAndStaff = new
            {
                staff = snapshot.Staff,
                lowStockRecipes = snapshot.LowStockRecipes,
                craftingErrors = snapshot.CraftingErrors,
                storageNormal = $"{snapshot.StorageNormalUsed}/{snapshot.StorageNormalCapacity}",
                storageFridge = $"{snapshot.StorageFridgeUsed}/{snapshot.StorageFridgeCapacity}"
            },
            nextLevelRequirements = snapshot.NextLevelRequirements,
            priceAdvisor = new
            {
                active = snapshot.PriceAdvisorActive,
                targetSatisfaction = snapshot.PriceAdvisorTargetSatisfaction
            },
            demographics = snapshot.Demographics.Select(d => new
            {
                d.Name,
                sharePct = Math.Round(d.Share * 100, 0),
                menuSatPct = Math.Round(d.MenuSatisfaction, 0),
                d.LikeStyle,
                d.DislikeStyle
            }),
            menu = snapshot.MenuItems.Select(m => new
            {
                m.Name,
                m.IsDrink,
                m.CurrentPrice,
                m.SuggestedPrice,
                m.PriceSource,
                currentSat = Math.Round(m.CurrentSatisfaction, 0),
                suggestedSat = Math.Round(m.SuggestedSatisfaction, 0),
                m.OrdersCount,
                m.SupplyState
            }),
            recommendedNewRecipes = snapshot.RecommendedNewRecipes.Take(5).Select(r => new
            {
                r.Name,
                r.IsDrink,
                r.SuggestedPrice,
                profit = Math.Round(r.EstimatedProfit, 1),
                sat = Math.Round(r.Satisfaction, 0),
                r.SharedIngredientsCount,
                r.Source
            }),
            pillars = report.Pillars.Select(p => new { p.Label, p.Score, p.Summary }),
            reviewIssueCounts = report.ReviewIssues,
            deterministicFindings = report.Findings.Take(12).Select(f => new
            {
                severity = f.Severity.ToString(),
                pillar = f.Pillar.ToString(),
                f.Title,
                f.Evidence,
                f.Recommendation
            }),
            recentReviews = selectedReviews.Select(r => new
            {
                score = Math.Round(r.Score, 1),
                r.Positive,
                r.Day,
                item = r.MainItem,
                text = Truncate(r.Text, 180),
                orderTaken = r.WasOrderTaken,
                deliveredAll = r.AllFoodDelivered,
                clean = Math.Round(r.RestaurantCleanliness, 2),
                rain = Math.Round(r.RainDiscomfort, 2),
                snow = Math.Round(r.SnowDiscomfort, 2),
                comfort = Math.Round(r.FurnitureComfort, 2),
                service = Math.Round(r.ServiceQuality, 2)
            })
        };

        return new BuiltPrompt(systemPrompt, JsonSerializer.Serialize(payload, JsonOptions));
    }

    public static IReadOnlyList<ReviewSnapshot> SelectReviewsForPrompt(IReadOnlyList<ReviewSnapshot> reviews, int maxReviews)
    {
        if (maxReviews <= 0 || reviews.Count == 0)
            return Array.Empty<ReviewSnapshot>();

        if (reviews.Count <= maxReviews)
            return reviews.OrderByDescending(r => r.Day).ThenBy(r => r.Score).ToList();

        // Prioritize negative/neutral reviews (up to 75% of budget), fill rest with newest positive reviews.
        var negatives = reviews
            .Where(r => !r.Positive || r.Score < 3.5f)
            .OrderByDescending(r => r.Day)
            .ThenBy(r => r.Score)
            .ToList();

        var positives = reviews
            .Where(r => r.Positive && r.Score >= 3.5f)
            .OrderByDescending(r => r.Day)
            .ToList();

        int negQuota = Math.Min(negatives.Count, (int)Math.Ceiling(maxReviews * 0.75));
        int posQuota = Math.Min(positives.Count, maxReviews - negQuota);
        int leftover = maxReviews - negQuota - posQuota;
        if (leftover > 0 && negatives.Count > negQuota)
        {
            negQuota = Math.Min(negatives.Count, negQuota + leftover);
        }

        return negatives.Take(negQuota)
            .Concat(positives.Take(posQuota))
            .OrderByDescending(r => r.Day)
            .ThenBy(r => r.Score)
            .ToList();
    }

    private static string Truncate(string? s, int maxLen)
    {
        if (string.IsNullOrEmpty(s)) return "";
        string clean = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= maxLen ? clean : clean[..maxLen] + "...";
    }
}
