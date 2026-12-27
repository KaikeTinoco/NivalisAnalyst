using System.Security.Cryptography;
using System.Text;
using NivalisAnalyst.Core.Models;

namespace NivalisAnalyst.Core.Analysis;

public static class DeterministicAnalyzer
{
    private const float CleanlinessIssueThreshold = 0.65f;
    private const float ComfortIssueThreshold = 0.60f;
    private const float ServiceIssueThreshold = 0.60f;
    private const float WeatherDiscomfortThreshold = 0.25f;

    public static DiagnosticsReport Analyze(VenueSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);

        var findings = new List<DiagnosticFinding>();
        var reviewSummary = SummarizeReviews(s.Reviews);

        var reviewsPillar = EvaluateReviews(s, reviewSummary, findings);
        var pricingPillar = EvaluatePricingAndMenu(s, findings);
        var demoPillar = EvaluateDemographics(s, findings);
        var (capacityPillar, capacityAssessment) = EvaluateCapacityAndDemand(s, reviewSummary, findings);
        var cleanlinessPillar = EvaluateCleanliness(s, reviewSummary, findings);
        var comfortPillar = EvaluateComfortWeatherAndDecor(s, reviewSummary, findings);
        var opsPillar = EvaluateOperationsAndStock(s, findings);

        var pillars = new List<PillarScore>
        {
            reviewsPillar,
            pricingPillar,
            demoPillar,
            capacityPillar,
            cleanlinessPillar,
            comfortPillar,
            opsPillar
        };

        // Weighted overall health score emphasizing customer-facing review drivers.
        double weighted =
            reviewsPillar.Score * 0.24 +
            pricingPillar.Score * 0.16 +
            demoPillar.Score * 0.12 +
            capacityPillar.Score * 0.14 +
            cleanlinessPillar.Score * 0.12 +
            comfortPillar.Score * 0.12 +
            opsPillar.Score * 0.10;

        int overall = ClampScore((int)Math.Round(weighted));

        var orderedFindings = findings
            .OrderBy(f => f.Severity)
            .ThenBy(f => f.Pillar)
            .ToList();

        return new DiagnosticsReport
        {
            VenueId = s.VenueId,
            VenueName = s.VenueName,
            DistrictName = s.DistrictName,
            GameDay = s.CurrentDay,
            OverallHealthScore = overall,
            AvgReviewScore = s.AvgReviewScore,
            PriceAdvisorActive = s.PriceAdvisorActive,
            PriceAdvisorTargetSatisfaction = s.PriceAdvisorTargetSatisfaction,
            Pillars = pillars,
            ReviewIssues = reviewSummary,
            Capacity = capacityAssessment,
            Findings = orderedFindings,
            SnapshotFingerprint = ComputeFingerprint(s)
        };
    }

    public static ReviewIssueSummary SummarizeReviews(IReadOnlyList<ReviewSnapshot> reviews)
    {
        if (reviews.Count == 0)
        {
            return new ReviewIssueSummary();
        }

        int pos = 0, neg = 0, notTaken = 0, incomplete = 0, clean = 0, rain = 0, snow = 0, comfort = 0, service = 0;
        var problemItemCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in reviews)
        {
            if (r.Positive || r.Score >= 3.5f) pos++;
            else neg++;

            if (!r.WasOrderTaken) notTaken++;
            if (!r.AllFoodDelivered) incomplete++;
            if (r.RestaurantCleanliness < CleanlinessIssueThreshold) clean++;
            if (r.RainDiscomfort >= WeatherDiscomfortThreshold) rain++;
            if (r.SnowDiscomfort >= WeatherDiscomfortThreshold) snow++;
            if (r.FurnitureComfort < ComfortIssueThreshold) comfort++;
            if (r.ServiceQuality < ServiceIssueThreshold) service++;

            if (!r.Positive && !string.IsNullOrWhiteSpace(r.MainItem))
            {
                problemItemCounts.TryGetValue(r.MainItem, out int c);
                problemItemCounts[r.MainItem] = c + 1;
            }
        }

        var topProblemItems = problemItemCounts
            .OrderByDescending(kv => kv.Value)
            .Take(3)
            .Select(kv => $"{kv.Key} ({kv.Value})")
            .ToList();

        return new ReviewIssueSummary
        {
            AnalyzedCount = reviews.Count,
            PositiveCount = pos,
            NegativeCount = neg,
            OrdersNotTaken = notTaken,
            IncompleteDeliveries = incomplete,
            CleanlinessIssues = clean,
            RainDiscomfortCount = rain,
            SnowDiscomfortCount = snow,
            FurnitureComfortIssues = comfort,
            ServiceQualityIssues = service,
            MostMentionedProblemItems = topProblemItems
        };
    }

    private static PillarScore EvaluateReviews(VenueSnapshot s, ReviewIssueSummary r, List<DiagnosticFinding> findings)
    {
        int score = s.AvgReviewScore > 0
            ? ClampScore((int)Math.Round((s.AvgReviewScore / 5f) * 100f))
            : (r.AnalyzedCount > 0 ? ClampScore((int)Math.Round(r.PositiveCount * 100f / r.AnalyzedCount)) : 70);

        if (r.AnalyzedCount == 0)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Info,
                Pillar = DiagnosticPillar.Reviews,
                Title = "No recent reviews yet",
                Evidence = $"Avg rating: {s.AvgReviewScore:0.0}/5.0, Lifetime reviews: {s.LifetimeReviewCount}.",
                Recommendation = "Open the venue and serve customers to gather review feedback."
            });
            return new PillarScore { Pillar = DiagnosticPillar.Reviews, Label = "Reviews", Score = score, Summary = "No recent reviews" };
        }

        float negRate = r.NegativeCount / (float)r.AnalyzedCount;
        if (s.AvgReviewScore > 0 && s.AvgReviewScore < 3.0f)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = DiagnosticPillar.Reviews,
                Title = "Low overall venue rating",
                Evidence = $"Rating is {s.AvgReviewScore:0.00}/5.00 ({r.NegativeCount}/{r.AnalyzedCount} negative recent reviews).",
                Recommendation = "Prioritize the top critical root causes below (missed orders, weather cover, cleanliness, or pricing) before expanding."
            });
        }
        else if (negRate >= 0.35f)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.Reviews,
                Title = "High share of negative recent reviews",
                Evidence = $"{r.NegativeCount}/{r.AnalyzedCount} ({negRate * 100:0}%) recent reviews are negative.",
                Recommendation = r.MostMentionedProblemItems.Count > 0
                    ? $"Inspect frequently criticized items: {string.Join(", ", r.MostMentionedProblemItems)}."
                    : "Address the highest-frequency structured complaints listed in the Reviews tab."
            });
        }

        string summary = $"{s.AvgReviewScore:0.0}/5 ({r.PositiveCount}+ / {r.NegativeCount}-)";
        return new PillarScore { Pillar = DiagnosticPillar.Reviews, Label = "Reviews", Score = score, Summary = summary };
    }

    private static PillarScore EvaluatePricingAndMenu(VenueSnapshot s, List<DiagnosticFinding> findings)
    {
        if (s.MenuItems.Count == 0)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = DiagnosticPillar.PricingAndMenu,
                Title = "Venue menu is empty",
                Evidence = "0 items on the active menu.",
                Recommendation = s.RecommendedNewRecipes.Count > 0
                    ? $"Add high-profit recipes suited for {s.DistrictName}: {string.Join(", ", s.RecommendedNewRecipes.Take(3).Select(x => x.Name))}."
                    : "Add at least one food and one drink recipe tailored to the district's demographics."
            });
            return new PillarScore { Pillar = DiagnosticPillar.PricingAndMenu, Label = "Pricing & Menu", Score = 10, Summary = "Empty menu" };
        }

        int score = 95;
        float targetSat = s.PriceAdvisorTargetSatisfaction > 0 ? s.PriceAdvisorTargetSatisfaction : 80f;
        string sourceLabel = s.PriceAdvisorActive ? "NivalisPriceAdvisor" : "native formula fallback";

        var overpriced = s.MenuItems
            .Where(m => m.SuggestedPrice > 0 && m.CurrentPrice > m.SuggestedPrice + 1 && m.CurrentSatisfaction < targetSat)
            .OrderByDescending(m => m.CurrentPrice - m.SuggestedPrice)
            .ToList();

        var underpriced = s.MenuItems
            .Where(m => m.SuggestedPrice > 0 && m.CurrentPrice < m.SuggestedPrice - 2 && m.SuggestedSatisfaction >= targetSat - 2f)
            .OrderByDescending(m => m.SuggestedPrice - m.CurrentPrice)
            .ToList();

        var belowTarget = s.MenuItems
            .Where(m => m.CurrentSatisfaction > 0 && m.CurrentSatisfaction < targetSat - 5f)
            .ToList();

        if (overpriced.Count > 0)
        {
            score -= Math.Min(35, overpriced.Count * 10);
            var examples = string.Join(", ", overpriced.Take(3).Select(m => $"{m.Name} ({m.CurrentPrice}->{m.SuggestedPrice})"));
            findings.Add(new DiagnosticFinding
            {
                Severity = overpriced.Any(m => m.CurrentSatisfaction < 55f) ? FindingSeverity.Critical : FindingSeverity.Warning,
                Pillar = DiagnosticPillar.PricingAndMenu,
                Title = $"{overpriced.Count} menu item(s) overpriced vs {sourceLabel}",
                Evidence = $"Items above suggested price and below {targetSat:0}% satisfaction target: {examples}.",
                Recommendation = $"Lower prices toward the {sourceLabel} suggestions to protect satisfaction and ratings."
            });
        }

        if (underpriced.Count > 0)
        {
            score -= Math.Min(12, underpriced.Count * 4);
            var examples = string.Join(", ", underpriced.Take(3).Select(m => $"{m.Name} ({m.CurrentPrice}->{m.SuggestedPrice})"));
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.PricingAndMenu,
                Title = $"{underpriced.Count} menu item(s) underpriced",
                Evidence = $"Room to raise prices without hurting satisfaction: {examples}.",
                Recommendation = $"Adjust prices up to {sourceLabel} recommendations to increase profit margin."
            });
        }

        if (belowTarget.Count > 0 && overpriced.Count == 0)
        {
            score -= Math.Min(25, belowTarget.Count * 8);
            var examples = string.Join(", ", belowTarget.Take(3).Select(m => $"{m.Name} ({m.CurrentSatisfaction:0}%)"));
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.PricingAndMenu,
                Title = "Menu items underperform district taste target",
                Evidence = $"Low satisfaction even near suggested price: {examples}.",
                Recommendation = "Consider swapping weak items for recipes with better taste/exclusivity match for this district."
            });
        }

        // Open menu slots + recommended new dishes/drinks.
        int openSlots = s.MaxMenuItems > 0 ? Math.Max(0, s.MaxMenuItems - s.MenuItems.Count) : 0;
        if (openSlots > 0 && s.RecommendedNewRecipes.Count > 0)
        {
            score -= Math.Min(10, openSlots * 2);
            var picks = string.Join(", ", s.RecommendedNewRecipes.Take(3).Select(r =>
                r.SuggestedPrice > 0 ? $"{r.Name} (price ~{r.SuggestedPrice}, sat {r.Satisfaction:0}%)" : r.Name));
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.PricingAndMenu,
                Title = $"Add new menu items ({openSlots} open slot(s))",
                Evidence = $"Active menu has {s.MenuItems.Count}/{s.MaxMenuItems} items. Top district picks ({s.RecommendedNewRecipes[0].Source}): {picks}.",
                Recommendation = $"Add {Math.Min(openSlots, 3)} of these recipes to widen appeal and boost daily revenue."
            });
        }
        else if (s.RecommendedNewRecipes.Count > 0 && s.MenuItems.Count <= 2)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.PricingAndMenu,
                Title = "Very small menu limits variety",
                Evidence = $"Only {s.MenuItems.Count} item(s) active. Recommended additions: {string.Join(", ", s.RecommendedNewRecipes.Take(3).Select(r => r.Name))}.",
                Recommendation = "Add complementary food or drink options to attract more customer groups."
            });
        }

        float avgSat = s.MenuItems.Average(m => m.CurrentSatisfaction);
        string summary = avgSat > 0
            ? $"{s.MenuItems.Count} items | sat {avgSat:0}% ({(s.PriceAdvisorActive ? "PA" : "native")})"
            : $"{s.MenuItems.Count} items ({overpriced.Count} high / {underpriced.Count} low)";

        return new PillarScore { Pillar = DiagnosticPillar.PricingAndMenu, Label = "Pricing & Menu", Score = ClampScore(score), Summary = summary };
    }

    private static PillarScore EvaluateDemographics(VenueSnapshot s, List<DiagnosticFinding> findings)
    {
        if (s.Demographics.Count == 0)
        {
            return new PillarScore { Pillar = DiagnosticPillar.DemographicsFit, Label = "Demographics Fit", Score = 75, Summary = "No district data" };
        }

        float totalShare = s.Demographics.Sum(d => Math.Max(0, d.Share));
        float weightedSat = totalShare > 0
            ? s.Demographics.Sum(d => d.MenuSatisfaction * Math.Max(0, d.Share)) / totalShare
            : s.Demographics.Average(d => d.MenuSatisfaction);

        int score = weightedSat > 0 ? ClampScore((int)Math.Round(weightedSat)) : 75;

        var underserved = s.Demographics
            .Where(d => d.Share >= 0.20f && d.MenuSatisfaction > 0 && d.MenuSatisfaction < 65f)
            .OrderByDescending(d => d.Share)
            .ToList();

        foreach (var g in underserved)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = g.Share >= 0.40f ? FindingSeverity.Warning : FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.DemographicsFit,
                Title = $"{g.Name} customers are underserved",
                Evidence = $"{g.Name} represent {g.Share * 100:0}% of {s.DistrictName} but score only {g.MenuSatisfaction:0}% menu satisfaction.",
                Recommendation = $"Adjust pricing or add recipes matching {g.Name} preferences (and consider {g.LikeStyle} furniture if applicable)."
            });
        }

        // Furniture style match against dominant customer group.
        var dominant = s.Demographics.OrderByDescending(d => d.Share).FirstOrDefault();
        if (dominant != null && !string.Equals(dominant.DislikeStyle, "None", StringComparison.OrdinalIgnoreCase) &&
            s.FurnitureStyleCounts.TryGetValue(dominant.DislikeStyle, out int dislikedCount) && dislikedCount > 0)
        {
            score -= Math.Min(15, dislikedCount * 5);
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.DemographicsFit,
                Title = $"Decor style clashes with {dominant.Name} ({dominant.Share * 100:0}% of district)",
                Evidence = $"{dislikedCount} placed piece(s) use {dominant.DislikeStyle} style, which {dominant.Name} dislike.",
                Recommendation = !string.Equals(dominant.LikeStyle, "None", StringComparison.OrdinalIgnoreCase)
                    ? $"Replace {dominant.DislikeStyle} pieces with {dominant.LikeStyle} decorations/furniture."
                    : $"Replace {dominant.DislikeStyle} pieces with a neutral or favored style."
            });
        }
        else if (dominant != null && !string.Equals(dominant.LikeStyle, "None", StringComparison.OrdinalIgnoreCase) &&
                 s.AvailableDecorationSpots > 0)
        {
            s.FurnitureStyleCounts.TryGetValue(dominant.LikeStyle, out int likedCount);
            if (likedCount == 0)
            {
                findings.Add(new DiagnosticFinding
                {
                    Severity = FindingSeverity.Opportunity,
                    Pillar = DiagnosticPillar.DemographicsFit,
                    Title = $"Add {dominant.LikeStyle} decorations for {dominant.Name}",
                    Evidence = $"{dominant.Name} ({dominant.Share * 100:0}% of district) like {dominant.LikeStyle} style; you have {s.AvailableDecorationSpots} free decor spot(s) and 0 {dominant.LikeStyle} pieces.",
                    Recommendation = $"Place {dominant.LikeStyle} decorations to align venue vibe with the dominant crowd."
                });
            }
        }

        string summary = dominant != null
            ? $"Top: {dominant.Name} ({dominant.Share * 100:0}%) | fit {score}%"
            : $"Fit {score}%";

        return new PillarScore { Pillar = DiagnosticPillar.DemographicsFit, Label = "Demographics Fit", Score = ClampScore(score), Summary = summary };
    }

    private static (PillarScore Pillar, CapacityAssessment Assessment) EvaluateCapacityAndDemand(
        VenueSnapshot s,
        ReviewIssueSummary r,
        List<DiagnosticFinding> findings)
    {
        int activeStaffForService = Math.Max(0, s.Staff.Cooks + s.Staff.Servers);
        float seatsPerStaff = activeStaffForService > 0
            ? s.SeatsCount / (float)activeStaffForService
            : s.SeatsCount;

        float orderFailRate = r.AnalyzedCount > 0
            ? (r.OrdersNotTaken + r.IncompleteDeliveries) / (float)r.AnalyzedCount
            : 0f;
        float serviceIssueRate = r.AnalyzedCount > 0
            ? r.ServiceQualityIssues / (float)r.AnalyzedCount
            : 0f;

        int safeDays = Math.Max(1, s.CurrentDay);
        float mealsPerDay = s.MealsServed > 0
            ? s.MealsServed / (float)safeDays
            : (s.TotalVisits > 0 ? s.TotalVisits / (float)safeDays : 0f);

        bool overbooked = r.AnalyzedCount >= 3 && (
            orderFailRate >= 0.15f ||
            serviceIssueRate >= 0.30f ||
            (s.SeatsCount >= 6 && activeStaffForService == 0) ||
            (s.SeatsCount >= 8 && seatsPerStaff > 8f && serviceIssueRate >= 0.15f));

        int maxTableCapacity = s.MaxTables > 0
            ? (s.TableSlotsCount > 0 ? Math.Min(s.MaxTables, s.TableSlotsCount) : s.MaxTables)
            : s.TableSlotsCount;

        int seatHeadroom = Math.Max(0, s.TotalChairSpots - s.SeatsCount);
        int tableHeadroom = maxTableCapacity > 0 ? Math.Max(0, maxTableCapacity - s.TablesCount) : 0;

        bool canExpand = !overbooked &&
                         s.AvgReviewScore >= 4.0f &&
                         orderFailRate < 0.05f &&
                         serviceIssueRate < 0.12f &&
                         (seatHeadroom > 0 || tableHeadroom > 0) &&
                         (s.MealsServed >= 10 || s.CurrentCustomers >= Math.Max(1, s.SeatsCount / 2) || r.AnalyzedCount >= 4);

        bool underutilized = !overbooked &&
                             !canExpand &&
                             s.SeatsCount >= 6 &&
                             s.CurrentDay >= 3 &&
                             mealsPerDay < s.SeatsCount * 0.75f &&
                             s.CurrentCustomers < s.SeatsCount / 3;

        if (overbooked)
        {
            int targetSeats = Math.Max(2, (int)Math.Floor(s.SeatsCount * 0.75f));
            int targetTables = s.TablesCount > 1 ? Math.Max(1, s.TablesCount - 1) : s.TablesCount;
            string staffAction = (s.MaxStaff <= 0 || s.Staff.TotalStaff < s.MaxStaff)
                ? "Hire more cooks/servers (or add kitchen appliances)"
                : $"You are at staff cap ({s.Staff.TotalStaff}/{s.MaxStaff}); reduce seats from {s.SeatsCount} to ~{targetSeats} or upgrade the venue level";

            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = DiagnosticPillar.CapacityAndDemand,
                Title = "Overbooking / service bottleneck detected",
                Evidence = $"{r.OrdersNotTaken} untaken orders, {r.IncompleteDeliveries} incomplete deliveries, {r.ServiceQualityIssues} poor-service reviews ({seatsPerStaff:0.0} seats per cook/server).",
                Recommendation = $"{staffAction} to stop missed orders before adding more tables."
            });

            int score = ClampScore(65 - (int)Math.Round(orderFailRate * 100) - (int)Math.Round(serviceIssueRate * 40));
            return (
                new PillarScore { Pillar = DiagnosticPillar.CapacityAndDemand, Label = "Capacity & Demand", Score = score, Summary = "Overbooked" },
                new CapacityAssessment
                {
                    Status = CapacityStatus.Overbooked,
                    CurrentSeats = s.SeatsCount,
                    RecommendedTargetSeats = targetSeats,
                    CurrentTables = s.TablesCount,
                    RecommendedTargetTables = targetTables,
                    SeatsPerStaff = seatsPerStaff,
                    EstimatedMealsPerDay = mealsPerDay,
                    OrderFailureRate = orderFailRate,
                    Rationale = $"Failure rate {orderFailRate * 100:0}% with {seatsPerStaff:0.0} seats/service-staff."
                }
            );
        }

        if (canExpand)
        {
            // Conservative target: respect chair spots, table limits, and keep seatsPerStaff <= 6.
            int staffSafeSeats = activeStaffForService > 0
                ? Math.Max(s.SeatsCount, activeStaffForService * 6)
                : Math.Max(s.SeatsCount, 4);

            int addSeatsFromSpots = seatHeadroom > 0 ? Math.Min(seatHeadroom, Math.Max(2, (int)Math.Ceiling(s.SeatsCount * 0.35f))) : 0;
            int addTables = tableHeadroom > 0 ? Math.Min(tableHeadroom, Math.Max(1, tableHeadroom >= 2 ? 2 : 1)) : 0;
            int estimatedSeatsFromTables = addSeatsFromSpots == 0 && addTables > 0 ? addTables * 2 : 0;

            int rawTargetSeats = s.SeatsCount + Math.Max(addSeatsFromSpots, estimatedSeatsFromTables);
            int targetSeats = Math.Min(rawTargetSeats, Math.Max(s.SeatsCount + (addSeatsFromSpots > 0 ? 1 : 0), staffSafeSeats));
            if (targetSeats <= s.SeatsCount && addTables > 0) targetSeats = s.SeatsCount + addTables * 2;
            int targetTables = s.TablesCount + addTables;

            string seatText = targetSeats > s.SeatsCount
                ? $"expand customer capacity from {s.SeatsCount} to {targetSeats} seats"
                : $"add {addTables} table(s) ({s.TablesCount} -> {targetTables})";

            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.CapacityAndDemand,
                Title = $"Safe to expand capacity ({s.SeatsCount} -> {targetSeats} seats)",
                Evidence = $"Strong rating ({s.AvgReviewScore:0.00}/5), low order failure ({orderFailRate * 100:0}%), {seatsPerStaff:0.0} seats/service-staff, and available room ({seatHeadroom} free chair spot(s), {tableHeadroom} table slot(s)).",
                Recommendation = $"You can safely {seatText} without hurting your venue rating. Pair extra tables with weather cover if outdoors."
            });

            return (
                new PillarScore { Pillar = DiagnosticPillar.CapacityAndDemand, Label = "Capacity & Demand", Score = 92, Summary = $"Can expand ({s.SeatsCount}->{targetSeats})" },
                new CapacityAssessment
                {
                    Status = CapacityStatus.CanExpand,
                    CurrentSeats = s.SeatsCount,
                    RecommendedTargetSeats = targetSeats,
                    CurrentTables = s.TablesCount,
                    RecommendedTargetTables = targetTables,
                    SeatsPerStaff = seatsPerStaff,
                    EstimatedMealsPerDay = mealsPerDay,
                    OrderFailureRate = orderFailRate,
                    Rationale = $"Healthy rating and service allow scaling from {s.SeatsCount} to {targetSeats} seats."
                }
            );
        }

        if (underutilized)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.CapacityAndDemand,
                Title = "Underutilized seating capacity",
                Evidence = $"Venue has {s.SeatsCount} seats across {s.TablesCount} tables, but averages only ~{mealsPerDay:0.0} meals/day.",
                Recommendation = "Focus on attracting customers before adding furniture: check overpriced items, district demographic fit, menu variety, and venue cleanliness."
            });

            return (
                new PillarScore { Pillar = DiagnosticPillar.CapacityAndDemand, Label = "Capacity & Demand", Score = 65, Summary = $"Low traffic ({mealsPerDay:0.0}/day)" },
                new CapacityAssessment
                {
                    Status = CapacityStatus.Underutilized,
                    CurrentSeats = s.SeatsCount,
                    RecommendedTargetSeats = s.SeatsCount,
                    CurrentTables = s.TablesCount,
                    RecommendedTargetTables = s.TablesCount,
                    SeatsPerStaff = seatsPerStaff,
                    EstimatedMealsPerDay = mealsPerDay,
                    OrderFailureRate = orderFailRate,
                    Rationale = $"Low throughput (~{mealsPerDay:0.0} meals/day) for {s.SeatsCount} installed seats."
                }
            );
        }

        return (
            new PillarScore { Pillar = DiagnosticPillar.CapacityAndDemand, Label = "Capacity & Demand", Score = 82, Summary = $"Balanced ({s.SeatsCount} seats)" },
            new CapacityAssessment
            {
                Status = CapacityStatus.Balanced,
                CurrentSeats = s.SeatsCount,
                RecommendedTargetSeats = s.SeatsCount,
                CurrentTables = s.TablesCount,
                RecommendedTargetTables = s.TablesCount,
                SeatsPerStaff = seatsPerStaff,
                EstimatedMealsPerDay = mealsPerDay,
                OrderFailureRate = orderFailRate,
                Rationale = "Capacity matches current staffing and demand."
            }
        );
    }

    private static PillarScore EvaluateCleanliness(VenueSnapshot s, ReviewIssueSummary r, List<DiagnosticFinding> findings)
    {
        int score = ClampScore((int)Math.Round(Math.Clamp(s.CleanlinessScore, 0f, 1f) * 100f));
        if (r.CleanlinessIssues > 0)
        {
            score -= Math.Min(35, r.CleanlinessIssues * 8);
        }

        if (s.CleanlinessScore < 0.60f || r.CleanlinessIssues >= 3)
        {
            string cleanerHint = s.Staff.Cleaners == 0
                ? "Assign or hire a cleaner to keep trash cleared automatically."
                : "Increase cleaning shift coverage or clean trash/tables manually during peak hours.";

            findings.Add(new DiagnosticFinding
            {
                Severity = s.CleanlinessScore < 0.40f ? FindingSeverity.Critical : FindingSeverity.Warning,
                Pillar = DiagnosticPillar.Cleanliness,
                Title = "Cleanliness is hurting reviews",
                Evidence = $"Current cleanliness: {s.CleanlinessScore * 100:0}%; {r.CleanlinessIssues} recent review(s) cited cleanliness.",
                Recommendation = cleanerHint
            });
        }
        else if (r.CleanlinessIssues > 0)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.Cleanliness,
                Title = "Minor cleanliness complaints",
                Evidence = $"{r.CleanlinessIssues} recent review(s) reported lower cleanliness (current score {s.CleanlinessScore * 100:0}%).",
                Recommendation = s.Staff.Cleaners == 0 ? "Consider assigning cleaning duties to a staff member." : "Monitor peak-hour trash buildup."
            });
        }

        return new PillarScore
        {
            Pillar = DiagnosticPillar.Cleanliness,
            Label = "Cleanliness",
            Score = ClampScore(score),
            Summary = $"{s.CleanlinessScore * 100:0}% ({r.CleanlinessIssues} complaints)"
        };
    }

    private static PillarScore EvaluateComfortWeatherAndDecor(VenueSnapshot s, ReviewIssueSummary r, List<DiagnosticFinding> findings)
    {
        int score = 95;
        int weatherComplaints = r.RainDiscomfortCount + r.SnowDiscomfortCount;

        // Rain / snow exposure check
        if (!s.TablesAlwaysCovered && s.UncoveredSeatsCount > 0 && weatherComplaints > 0)
        {
            score -= Math.Min(45, 18 + weatherComplaints * 7);
            string weatherLabel = (r.RainDiscomfortCount > 0, r.SnowDiscomfortCount > 0) switch
            {
                (true, true) => $"rain ({r.RainDiscomfortCount}) and snow ({r.SnowDiscomfortCount})",
                (true, false) => $"rain ({r.RainDiscomfortCount})",
                _ => $"snow ({r.SnowDiscomfortCount})"
            };

            findings.Add(new DiagnosticFinding
            {
                Severity = weatherComplaints >= 3 ? FindingSeverity.Critical : FindingSeverity.Warning,
                Pillar = DiagnosticPillar.ComfortAndWeather,
                Title = "Customers exposed to bad weather",
                Evidence = $"{s.UncoveredSeatsCount}/{s.SeatsCount} seat(s) are uncovered and recent reviews reported {weatherLabel} discomfort.",
                Recommendation = "Add umbrellas or overhead cover to outdoor/exposed tables so customers stay protected when it rains or snows."
            });
        }
        else if (!s.TablesAlwaysCovered && s.UncoveredSeatsCount > 0 && s.UncoveredSeatsCount >= Math.Max(2, s.SeatsCount / 2))
        {
            score -= 10;
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.ComfortAndWeather,
                Title = "Uncovered seats risk rain/snow penalties",
                Evidence = $"{s.UncoveredSeatsCount}/{s.SeatsCount} seat(s) currently lack cover.",
                Recommendation = "Place umbrellas/awnings over exposed tables proactively before rainy or snowy days hit ratings."
            });
        }

        // Furniture comfort & decay
        float comfortPct = s.AverageFurnitureComfort <= 1.5f
            ? Math.Clamp(s.AverageFurnitureComfort, 0f, 1f) * 100f
            : Math.Clamp(s.AverageFurnitureComfort, 0f, 100f);

        if (comfortPct < 60f || r.FurnitureComfortIssues >= 2)
        {
            score -= Math.Min(30, 12 + r.FurnitureComfortIssues * 6);
            findings.Add(new DiagnosticFinding
            {
                Severity = r.FurnitureComfortIssues >= 3 ? FindingSeverity.Critical : FindingSeverity.Warning,
                Pillar = DiagnosticPillar.ComfortAndWeather,
                Title = "Low furniture comfort pulling down reviews",
                Evidence = $"Average comfort is {comfortPct:0}% with {r.FurnitureComfortIssues} comfort complaint(s).",
                Recommendation = "Upgrade chairs/tables to higher-comfort models and add quality decorations to boost atmosphere."
            });
        }

        if (s.DecayedFurnitureCount > 0)
        {
            score -= Math.Min(20, s.DecayedFurnitureCount * 5);
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.ComfortAndWeather,
                Title = $"{s.DecayedFurnitureCount} worn/decayed furniture piece(s)",
                Evidence = $"{s.DecayedFurnitureCount} table(s) or chair(s) show significant wear.",
                Recommendation = "Repair or replace worn furniture pieces to restore comfort and customer impressions."
            });
        }

        if (s.StolenFurnitureCount > 0 || s.HasCrimeIncident)
        {
            score -= 15;
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.ComfortAndWeather,
                Title = "Missing/stolen furniture detected",
                Evidence = $"{s.StolenFurnitureCount} stolen item(s) recorded on this venue.",
                Recommendation = "Restock missing furniture/decorations to restore seating capacity and atmosphere."
            });
        }

        // Decorations opportunity
        if (s.AvailableDecorationSpots > 0)
        {
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.ComfortAndWeather,
                Title = $"Add decorations ({s.AvailableDecorationSpots} free spot(s))",
                Evidence = $"Currently {s.DecorationsCount} placed decoration(s) with {s.AvailableDecorationSpots} open surface/decor spot(s).",
                Recommendation = "Add decorations or table accents (matching the district's preferred furniture style) to improve overall appeal."
            });
        }

        // Next venue level missing furniture / equipment checklist
        if (s.NextLevelRequirements != null)
        {
            var req = s.NextLevelRequirements;
            var gaps = new List<string>();
            if (req.RequiredTables is > 0 && s.TablesCount < req.RequiredTables) gaps.Add($"tables ({s.TablesCount}/{req.RequiredTables})");
            if (req.RequiredChairs is > 0 && s.SeatsCount < req.RequiredChairs) gaps.Add($"chairs ({s.SeatsCount}/{req.RequiredChairs})");
            if (req.RequiredAppliances is > 0 && s.AppliancesCount < req.RequiredAppliances) gaps.Add($"appliances ({s.AppliancesCount}/{req.RequiredAppliances})");
            if (req.RequiredStaff is > 0 && s.Staff.TotalStaff < req.RequiredStaff) gaps.Add($"staff ({s.Staff.TotalStaff}/{req.RequiredStaff})");
            if (req.RequiredNormalStorage is > 0 && s.StorageNormalCapacity < req.RequiredNormalStorage) gaps.Add($"normal storage ({s.StorageNormalCapacity}/{req.RequiredNormalStorage})");
            if (req.RequiredFridgeStorage is > 0 && s.StorageFridgeCapacity < req.RequiredFridgeStorage) gaps.Add($"fridge storage ({s.StorageFridgeCapacity}/{req.RequiredFridgeStorage})");
            if (req.RequiredAvgReviews is > 0 && s.AvgReviewScore < req.RequiredAvgReviews) gaps.Add($"avg rating ({s.AvgReviewScore:0.0}/{req.RequiredAvgReviews:0.0})");
            if (req.RequiredMealsServed is > 0 && s.MealsServed < req.RequiredMealsServed) gaps.Add($"meals served ({s.MealsServed}/{req.RequiredMealsServed})");

            if (gaps.Count > 0)
            {
                findings.Add(new DiagnosticFinding
                {
                    Severity = FindingSeverity.Info,
                    Pillar = DiagnosticPillar.ComfortAndWeather,
                    Title = $"Level {req.TargetLevel} upgrade checklist",
                    Evidence = $"Missing requirements: {string.Join(", ", gaps)}.",
                    Recommendation = "Add the missing pieces/upgrades above to unlock higher table, staff, and menu limits."
                });
            }
        }

        string summary = weatherComplaints > 0
            ? $"Weather hits: {weatherComplaints} | comfort {comfortPct:0}%"
            : $"Comfort {comfortPct:0}% | {s.UncoveredSeatsCount} uncovered";

        return new PillarScore { Pillar = DiagnosticPillar.ComfortAndWeather, Label = "Comfort & Weather", Score = ClampScore(score), Summary = summary };
    }

    private static PillarScore EvaluateOperationsAndStock(VenueSnapshot s, List<DiagnosticFinding> findings)
    {
        int score = 95;

        if (s.LowStockRecipes.Count > 0)
        {
            score -= Math.Min(35, s.LowStockRecipes.Count * 10);
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.OperationsAndStock,
                Title = $"{s.LowStockRecipes.Count} recipe(s) running low on ingredients",
                Evidence = $"Affected: {string.Join(", ", s.LowStockRecipes.Take(5))}.",
                Recommendation = "Restock missing ingredients before opening hours to avoid rejected or unfulfilled orders."
            });
        }

        if (s.CraftingErrors.Count > 0)
        {
            score -= Math.Min(30, s.CraftingErrors.Count * 12);
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = DiagnosticPillar.OperationsAndStock,
                Title = $"{s.CraftingErrors.Count} kitchen/crafting error(s)",
                Evidence = $"Errors: {string.Join(" | ", s.CraftingErrors.Take(3))}.",
                Recommendation = "Verify required processors/appliances and washing basin are placed and accessible."
            });
        }

        if (s.StorageNormalCapacity > 0 && s.StorageNormalUsed / (float)s.StorageNormalCapacity >= 0.88f)
        {
            score -= 8;
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.OperationsAndStock,
                Title = "Normal storage nearly full",
                Evidence = $"{s.StorageNormalUsed}/{s.StorageNormalCapacity} slots used.",
                Recommendation = "Add cupboard/storage furniture to avoid restocking bottlenecks."
            });
        }

        if (s.StorageFridgeCapacity > 0 && s.StorageFridgeUsed / (float)s.StorageFridgeCapacity >= 0.88f)
        {
            score -= 8;
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Opportunity,
                Pillar = DiagnosticPillar.OperationsAndStock,
                Title = "Refrigerated storage nearly full",
                Evidence = $"{s.StorageFridgeUsed}/{s.StorageFridgeCapacity} slots used.",
                Recommendation = "Add fridge storage so perishable ingredients do not get blocked or spoil."
            });
        }

        if (s.Staff.AboutToQuitCount > 0)
        {
            score -= 20;
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Critical,
                Pillar = DiagnosticPillar.OperationsAndStock,
                Title = $"{s.Staff.AboutToQuitCount} staff member(s) about to quit",
                Evidence = $"Average staff happiness: {s.Staff.AverageHappiness:0}%.",
                Recommendation = "Increase wages or adjust shift hours to prevent losing trained staff."
            });
        }
        else if (s.Staff.TotalStaff > 0 && s.Staff.AverageHappiness < 55f)
        {
            score -= 12;
            findings.Add(new DiagnosticFinding
            {
                Severity = FindingSeverity.Warning,
                Pillar = DiagnosticPillar.OperationsAndStock,
                Title = "Low staff happiness",
                Evidence = $"Average staff happiness is {s.Staff.AverageHappiness:0}%.",
                Recommendation = "Review wages and working hours to keep service quality stable."
            });
        }

        string summary = $"{s.LowStockRecipes.Count} low stock | staff {s.Staff.TotalStaff}";
        return new PillarScore { Pillar = DiagnosticPillar.OperationsAndStock, Label = "Operations & Stock", Score = ClampScore(score), Summary = summary };
    }

    public static string ComputeFingerprint(VenueSnapshot s)
    {
        var sb = new StringBuilder(256);
        sb.Append(s.VenueId).Append('|')
          .Append(s.CurrentDay).Append('|')
          .Append(s.Level).Append('|')
          .Append(s.AvgReviewScore.ToString("0.00")).Append('|')
          .Append(s.LifetimeReviewCount).Append('|')
          .Append(s.Reviews.Count).Append('|')
          .Append(s.TablesCount).Append('|')
          .Append(s.SeatsCount).Append('|')
          .Append(s.UncoveredSeatsCount).Append('|')
          .Append(s.DecorationsCount).Append('|')
          .Append(s.DecayedFurnitureCount).Append('|')
          .Append(s.CleanlinessScore.ToString("0.00")).Append('|')
          .Append(s.Staff.TotalStaff).Append('|')
          .Append(s.LowStockRecipes.Count).Append('|')
          .Append(s.CraftingErrors.Count).Append('|')
          .Append(s.PriceAdvisorActive ? '1' : '0').Append('|')
          .Append(s.PriceAdvisorTargetSatisfaction.ToString("0"));

        foreach (var item in s.MenuItems.OrderBy(m => m.Name, StringComparer.Ordinal))
        {
            sb.Append('|').Append(item.Name).Append(':').Append(item.CurrentPrice).Append('>').Append(item.SuggestedPrice);
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexString(hash)[..16];
    }

    private static int ClampScore(int value) => Math.Clamp(value, 0, 100);
}
