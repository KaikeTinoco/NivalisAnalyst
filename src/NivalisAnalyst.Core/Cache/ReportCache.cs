using System.Collections.Concurrent;
using NivalisAnalyst.Core.AI;
using NivalisAnalyst.Core.Models;

namespace NivalisAnalyst.Core.Cache;

public sealed record CachedVenueReport
{
    public string VenueId { get; init; } = "";
    public string SnapshotFingerprint { get; init; } = "";
    public int GameDay { get; init; }
    public DiagnosticsReport Diagnostics { get; init; } = new();
    public AiAnalysisResult? AiResult { get; init; }
    public DateTimeOffset SavedAtUtc { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class ReportCache
{
    private readonly ConcurrentDictionary<string, CachedVenueReport> _entries = new(StringComparer.OrdinalIgnoreCase);

    public void StoreDiagnostics(DiagnosticsReport diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        _entries.AddOrUpdate(
            diagnostics.VenueId,
            _ => new CachedVenueReport
            {
                VenueId = diagnostics.VenueId,
                SnapshotFingerprint = diagnostics.SnapshotFingerprint,
                GameDay = diagnostics.GameDay,
                Diagnostics = diagnostics
            },
            (_, existing) => existing with
            {
                Diagnostics = diagnostics
            });
    }

    public void StoreAiResult(DiagnosticsReport diagnostics, AiAnalysisResult aiResult)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(aiResult);

        _entries[diagnostics.VenueId] = new CachedVenueReport
        {
            VenueId = diagnostics.VenueId,
            SnapshotFingerprint = diagnostics.SnapshotFingerprint,
            GameDay = diagnostics.GameDay,
            Diagnostics = diagnostics,
            AiResult = aiResult,
            SavedAtUtc = DateTimeOffset.UtcNow
        };
    }

    public CachedVenueReport? Get(string venueId)
    {
        if (string.IsNullOrWhiteSpace(venueId)) return null;
        return _entries.TryGetValue(venueId, out var entry) ? entry : null;
    }

    public bool IsAiStale(string venueId, string currentFingerprint)
    {
        var entry = Get(venueId);
        if (entry?.AiResult == null || !entry.AiResult.Success)
            return false;

        return !string.Equals(entry.SnapshotFingerprint, currentFingerprint, StringComparison.Ordinal);
    }

    public void Clear() => _entries.Clear();
}
