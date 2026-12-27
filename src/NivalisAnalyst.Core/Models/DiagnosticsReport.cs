namespace NivalisAnalyst.Core.Models;

public enum FindingSeverity
{
    Critical = 0,
    Warning = 1,
    Opportunity = 2,
    Info = 3
}

public enum DiagnosticPillar
{
    Reviews,
    PricingAndMenu,
    DemographicsFit,
    CapacityAndDemand,
    Cleanliness,
    ComfortAndWeather,
    OperationsAndStock
}

public enum CapacityStatus
{
    Balanced,
    CanExpand,
    Overbooked,
    Underutilized
}

public sealed record PillarScore
{
    public DiagnosticPillar Pillar { get; init; }
    public string Label { get; init; } = "";
    /// <summary>0..100 health score for this pillar.</summary>
    public int Score { get; init; }
    public string Summary { get; init; } = "";
}

public sealed record ReviewIssueSummary
{
    public int AnalyzedCount { get; init; }
    public int PositiveCount { get; init; }
    public int NegativeCount { get; init; }
    public int OrdersNotTaken { get; init; }
    public int IncompleteDeliveries { get; init; }
    public int CleanlinessIssues { get; init; }
    public int RainDiscomfortCount { get; init; }
    public int SnowDiscomfortCount { get; init; }
    public int FurnitureComfortIssues { get; init; }
    public int ServiceQualityIssues { get; init; }
    public IReadOnlyList<string> MostMentionedProblemItems { get; init; } = Array.Empty<string>();
}

public sealed record CapacityAssessment
{
    public CapacityStatus Status { get; init; } = CapacityStatus.Balanced;
    public int CurrentSeats { get; init; }
    public int RecommendedTargetSeats { get; init; }
    public int CurrentTables { get; init; }
    public int RecommendedTargetTables { get; init; }
    public float SeatsPerStaff { get; init; }
    public float EstimatedMealsPerDay { get; init; }
    public float OrderFailureRate { get; init; }
    public string Rationale { get; init; } = "";
}

public sealed record DiagnosticFinding
{
    public FindingSeverity Severity { get; init; }
    public DiagnosticPillar Pillar { get; init; }
    public string Title { get; init; } = "";
    public string Evidence { get; init; } = "";
    public string Recommendation { get; init; } = "";
}

public sealed record DiagnosticsReport
{
    public string VenueId { get; init; } = "";
    public string VenueName { get; init; } = "";
    public string DistrictName { get; init; } = "";
    public int GameDay { get; init; }
    public int OverallHealthScore { get; init; }
    public float AvgReviewScore { get; init; }
    public bool PriceAdvisorActive { get; init; }
    public float PriceAdvisorTargetSatisfaction { get; init; }
    public IReadOnlyList<PillarScore> Pillars { get; init; } = Array.Empty<PillarScore>();
    public ReviewIssueSummary ReviewIssues { get; init; } = new();
    public CapacityAssessment Capacity { get; init; } = new();
    public IReadOnlyList<DiagnosticFinding> Findings { get; init; } = Array.Empty<DiagnosticFinding>();
    public string SnapshotFingerprint { get; init; } = "";
}
