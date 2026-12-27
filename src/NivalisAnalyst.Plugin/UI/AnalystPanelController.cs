using System.Collections.Concurrent;
using System.Text;
using BepInEx.Logging;
using Nivalis.GhostSystem.CustomerLoop;
using NivalisAnalyst.Core.AI;
using NivalisAnalyst.Core.Analysis;
using NivalisAnalyst.Core.Cache;
using NivalisAnalyst.Core.Models;
using NivalisAnalyst.Plugin.Collectors;
using NivalisAnalyst.Plugin.Config;
using NivalisAnalyst.Plugin.Patches;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NivalisAnalyst.Plugin.UI;

public sealed class AnalystPanelController : IDisposable
{
    public static AnalystPanelController? Instance { get; private set; }

    private readonly ConcurrentQueue<Action> _mainThreadQueue = new();
    private readonly ReportCache _cache = new();
    private readonly AiClient _aiClient = new();

    private readonly ManualLogSource _log;
    private readonly AnalystConfig _config;
    private readonly GameDataCollector _collector;
    private readonly Transform _uiRoot;
    private AnalystPanelWidgets? _widgets;

    private List<Venue> _venues = new();
    private int _selectedIndex;
    private VenueSnapshot? _currentSnapshot;
    private DiagnosticsReport? _currentReport;
    private int _activeTab; // 0=Overview, 1=Reviews, 2=AI
    private bool _isOpen;
    private bool _cursorWasVisible;
    private CursorLockMode _previousLockState;
    private CancellationTokenSource? _aiCts;
    private bool _aiBusy;
    private bool _disposed;
    private bool _inputErrorLogged;
    private float _nextAutoRefreshTime;
    private string _lastUpdatedStamp = "";
    private const float AutoRefreshIntervalSeconds = 2.5f;

    public AnalystPanelController(ManualLogSource log, AnalystConfig config, GameDataCollector collector, Transform uiRoot)
    {
        _log = log;
        _config = config;
        _collector = collector;
        _uiRoot = uiRoot;
        Instance = this;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _aiCts?.Cancel();
        _aiCts?.Dispose();
        _aiClient.Dispose();
        if (Instance == this) Instance = null;
    }

    private void EnsureUi()
    {
        if (_widgets != null) return;

        _widgets = AnalystPanelBuilder.Build(_uiRoot);
        AnalystPanelBuilder.BindClick(_widgets.PrevVenueButton, () => SwitchVenue(-1));
        AnalystPanelBuilder.BindClick(_widgets.NextVenueButton, () => SwitchVenue(1));
        AnalystPanelBuilder.BindClick(_widgets.RefreshButton, () => RefreshCurrentVenue(manual: true));
        AnalystPanelBuilder.BindClick(_widgets.CloseButton, Close);
        AnalystPanelBuilder.BindClick(_widgets.TabOverviewButton, () => SelectTab(0));
        AnalystPanelBuilder.BindClick(_widgets.TabReviewsButton, () => SelectTab(1));
        AnalystPanelBuilder.BindClick(_widgets.TabAiButton, () => SelectTab(2));
        AnalystPanelBuilder.BindClick(_widgets.AiCycleProviderButton, CycleAiProvider);
        AnalystPanelBuilder.BindClick(_widgets.AiAnalyzeButton, OnAiButtonClicked);
        _widgets.HintText.text = $"{_config.ToggleKey.Value} / Esc to close";
        UpdateAiHeader();
    }

    public void Tick()
    {
        // Drain results posted from async AI worker tasks.
        while (_mainThreadQueue.TryDequeue(out var action))
        {
            if (_isOpen)
        {
            // Keep cursor usable while modal panel is open in case game controllers re-lock it.
            if (!Cursor.visible) Cursor.visible = true;
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;

            if (Time.unscaledTime >= _nextAutoRefreshTime)
            {
                _nextAutoRefreshTime = Time.unscaledTime + AutoRefreshIntervalSeconds;
                RefreshCurrentVenue(manual: false);
            }
        }

        try
            {
                action();
            }
            catch (Exception ex)
            {
                _log.LogError($"Main-thread UI callback failed: {ex.Message}");
            }
        }

        if (_isOpen)
        {
            // Keep cursor usable while modal panel is open in case game controllers re-lock it.
            if (!Cursor.visible) Cursor.visible = true;
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;

            if (Time.unscaledTime >= _nextAutoRefreshTime)
            {
                _nextAutoRefreshTime = Time.unscaledTime + AutoRefreshIntervalSeconds;
                RefreshCurrentVenue(manual: false);
            }
        }

        try
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            var toggleKey = _config.ToggleKey.Value;
            if (toggleKey != Key.None && kb[toggleKey]?.wasPressedThisFrame == true)
            {
                if (_isOpen) Close();
                else OpenForVenue(null);
            }
            else if (_isOpen && kb.escapeKey?.wasPressedThisFrame == true)
            {
                Close();
            }
        }
        catch (Exception ex)
        {
            if (!_inputErrorLogged)
            {
                _inputErrorLogged = true;
                _log.LogError($"Input polling failed: {ex.Message}");
            }
        }
    }

    public void OpenForVenue(Venue? preferredVenue)
    {
        if (_collector == null) return;

        EnsureUi();
        if (_widgets == null) return;

        if (!_isOpen)
        {
            _cursorWasVisible = Cursor.visible;
            _previousLockState = Cursor.lockState;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            _isOpen = true;
        }

        _venues = _collector.GetPlayerVenues();
        var targetVenue = preferredVenue ?? VenueWindowPatch.LastSelectedVenue;
        if (targetVenue != null && _venues.Count > 0)
        {
            int idx = _venues.FindIndex(v => v != null && v.Pointer == targetVenue.Pointer);
            if (idx >= 0) _selectedIndex = idx;
        }

        if (_selectedIndex >= _venues.Count) _selectedIndex = 0;

        _widgets.RootCanvas.SetActive(true);
        _nextAutoRefreshTime = Time.unscaledTime + AutoRefreshIntervalSeconds;
        _log.LogInfo($"Panel opened (preferred={(preferredVenue != null ? preferredVenue.EntryName : "hotkey")}, venues={_venues.Count}).");
        RefreshCurrentVenue(manual: true);
    }

    public void Close()
    {
        if (!_isOpen) return;
        _isOpen = false;
        _widgets?.RootCanvas.SetActive(false);
        Cursor.visible = _cursorWasVisible;
        Cursor.lockState = _previousLockState;
        _log.LogInfo("Panel closed.");
    }

    private void SwitchVenue(int delta)
    {
        if (_venues.Count == 0) return;
        _selectedIndex = (_selectedIndex + delta + _venues.Count) % _venues.Count;
        RefreshCurrentVenue(manual: true);
    }

    private void SelectTab(int tab)
    {
        if (_widgets == null) return;
        _activeTab = tab;

        _widgets.OverviewView.SetActive(tab == 0);
        _widgets.ReviewsView.SetActive(tab == 1);
        _widgets.AiView.SetActive(tab == 2);

        _widgets.TabOverviewBg.color = tab == 0 ? AnalystPanelBuilder.BgTabActive : AnalystPanelBuilder.BgTabIdle;
        _widgets.TabReviewsBg.color = tab == 1 ? AnalystPanelBuilder.BgTabActive : AnalystPanelBuilder.BgTabIdle;
        _widgets.TabAiBg.color = tab == 2 ? AnalystPanelBuilder.BgTabActive : AnalystPanelBuilder.BgTabIdle;
    }

    private void RefreshCurrentVenue(bool manual)
    {
        if (_widgets == null || _collector == null) return;

        _venues = _collector.GetPlayerVenues();
        if (_venues.Count == 0)
        {
            _currentSnapshot = null;
            _currentReport = null;
            _widgets.VenueTitleText.text = "NIVALIS ANALYST";
            _widgets.VenueSubtitleText.text = "No owned/rented venues found yet. Open a venue save and refresh.";
            _widgets.PriceAdvisorBadge.text = "";
            _widgets.OverviewText.text = "No player venues detected.\n\nLoad a save where you own or rent at least one venue, then click <b>Refresh</b>.";
            _widgets.ReviewsText.text = "No review data available.";
            UpdateAiHeader();
            RebuildActiveLayout();
            return;
        }

        if (_selectedIndex < 0 || _selectedIndex >= _venues.Count) _selectedIndex = 0;
        var venue = _venues[_selectedIndex];

        var snapshot = _collector.Collect(venue, logSummary: manual, invalidatePriceAdvisorCache: manual);
        if (snapshot == null)
        {
            _widgets.OverviewText.text = "Could not collect venue data. Check BepInEx/LogOutput.log for details.";
            RebuildActiveLayout();
            return;
        }

        _lastUpdatedStamp = DateTime.Now.ToString("HH:mm:ss");
        var report = DeterministicAnalyzer.Analyze(snapshot);
        _currentSnapshot = snapshot;
        _currentReport = report;
        _cache.StoreDiagnostics(report);

        RenderHeader(snapshot, report);
        RenderOverview(snapshot, report);
        RenderReviews(snapshot, report);
        RenderAiCachedState(report);
        RebuildActiveLayout();
    }

    private void RebuildActiveLayout()
    {
        if (_widgets == null) return;
        try
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.OverviewContent);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.ReviewsContent);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.AiContent);
        }
        catch { }
    }

    private void RenderHeader(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;

        _widgets.VenueTitleText.text = $"{Escape(s.VenueName)}  <size=16><color=#7AD7F0>({_selectedIndex + 1}/{_venues.Count})</color></size>";
        string stamp = string.IsNullOrEmpty(_lastUpdatedStamp) ? "" : $"  |  Updated {_lastUpdatedStamp}";
        _widgets.VenueSubtitleText.text = $"{Escape(s.DistrictName)}  |  Lv.{s.Level}  |  Day {s.CurrentDay}  |  Health: <b>{r.OverallHealthScore}/100</b>  |  Rating: <b>{s.AvgReviewScore:0.00}/5</b>{stamp}";
        _widgets.PriceAdvisorBadge.text = s.PriceAdvisorActive
            ? $"<color=#64E6A0>PriceAdvisor: Active ({s.PriceAdvisorTargetSatisfaction:0}%)</color>"
            : "<color=#E6C664>PriceAdvisor: Fallback</color>";
    }

    private void RenderOverview(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;

        var sb = new StringBuilder(1024);

        string capColor = r.Capacity.Status switch
        {
            CapacityStatus.Overbooked => "#FF6B6B",
            CapacityStatus.CanExpand => "#64E6A0",
            CapacityStatus.Underutilized => "#F4C95D",
            _ => "#7AD7F0"
        };

        sb.AppendLine($"<b><color=#52E0FA>VENUE HEALTH: {r.OverallHealthScore}/100</color></b>   |   Rating: <b>{s.AvgReviewScore:0.00}/5.00</b>   |   Capacity: <color={capColor}><b>{r.Capacity.Status}</b></color> ({s.SeatsCount} seats, {s.TablesCount} tables)");
        if (r.Capacity.Status == CapacityStatus.CanExpand && r.Capacity.RecommendedTargetSeats > r.Capacity.CurrentSeats)
        {
            sb.AppendLine($"<color=#64E6A0>Expansion target: {r.Capacity.CurrentSeats} -> {r.Capacity.RecommendedTargetSeats} seats</color>  ({Escape(r.Capacity.Rationale)})");
        }
        else
        {
            sb.AppendLine($"<color=#9FB9CC>{Escape(r.Capacity.Rationale)}</color>");
        }

        sb.AppendLine();
        sb.AppendLine("<b><color=#52E0FA>PILLAR SCORES</color></b>");
        foreach (var p in r.Pillars)
        {
            string color = p.Score >= 80 ? "#64E6A0" : p.Score >= 60 ? "#F4C95D" : "#FF6B6B";
            sb.AppendLine($"  <color={color}><b>{p.Score,3}/100</b></color>  <b>{Escape(p.Label)}</b>  <color=#9FB9CC>— {Escape(p.Summary)}</color>");
        }

        sb.AppendLine();
        sb.AppendLine("<b><color=#52E0FA>KEY DIAGNOSTIC FINDINGS (OFFLINE)</color></b>");
        if (r.Findings.Count == 0)
        {
            sb.AppendLine("  <color=#64E6A0>Everything looks well balanced! No critical issues detected.</color>");
        }
        else
        {
            foreach (var f in r.Findings)
            {
                string tag = f.Severity switch
                {
                    FindingSeverity.Critical => "<color=#FF6B6B>[CRITICAL]</color>",
                    FindingSeverity.Warning => "<color=#F4C95D>[WARNING]</color>",
                    FindingSeverity.Opportunity => "<color=#64E6A0>[OPPORTUNITY]</color>",
                    _ => "<color=#7AD7F0>[INFO]</color>"
                };
                sb.AppendLine($"{tag} <b>{Escape(f.Title)}</b>");
                sb.AppendLine($"    <color=#B8CBD9>{Escape(f.Evidence)}</color>");
                sb.AppendLine($"    <color=#DCEAF4>> {Escape(f.Recommendation)}</color>");
                sb.AppendLine();
            }
        }

        if (s.MenuItems.Count > 0)
        {
            sb.AppendLine("<b><color=#52E0FA>MENU & PRICING SNAPSHOT</color></b>");
            foreach (var m in s.MenuItems)
            {
                string diff = m.SuggestedPrice > 0 && m.CurrentPrice != m.SuggestedPrice
                    ? $" -> sug <b>{m.SuggestedPrice}</b>"
                    : " (aligned)";
                sb.AppendLine($"  - <b>{Escape(m.Name)}</b>: {m.CurrentPrice}{diff}  |  sat {m.CurrentSatisfaction:0}%  |  {m.SupplyState}");
            }
        }

        _widgets.OverviewText.text = sb.ToString();
    }

    private void RenderReviews(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;

        var ri = r.ReviewIssues;
        var sb = new StringBuilder(1024);

        sb.AppendLine("<b><color=#52E0FA>STRUCTURED ROOT-CAUSE SUMMARY</color></b>");
        sb.AppendLine($"  Analyzed: <b>{ri.AnalyzedCount}</b>  |  Positive: <color=#64E6A0>{ri.PositiveCount}</color>  |  Negative: <color=#FF6B6B>{ri.NegativeCount}</color>");
        sb.AppendLine($"  Untaken Orders: <b>{ri.OrdersNotTaken}</b>   |   Incomplete Deliveries: <b>{ri.IncompleteDeliveries}</b>   |   Service Issues: <b>{ri.ServiceQualityIssues}</b>");
        sb.AppendLine($"  Rain Discomfort: <b>{ri.RainDiscomfortCount}</b>   |   Snow Discomfort: <b>{ri.SnowDiscomfortCount}</b>   |   Uncovered Seats: <b>{s.UncoveredSeatsCount}/{s.SeatsCount}</b>");
        sb.AppendLine($"  Cleanliness Hits: <b>{ri.CleanlinessIssues}</b>   |   Furniture Comfort Hits: <b>{ri.FurnitureComfortIssues}</b>");
        if (ri.MostMentionedProblemItems.Count > 0)
        {
            sb.AppendLine($"  Most Criticized Items: <color=#F4C95D>{Escape(string.Join(", ", ri.MostMentionedProblemItems))}</color>");
        }

        sb.AppendLine();
        sb.AppendLine("<b><color=#52E0FA>RECENT REVIEWS</color></b>");
        if (s.Reviews.Count == 0)
        {
            sb.AppendLine("  <color=#9FB9CC>No reviews recorded yet.</color>");
        }
        else
        {
            foreach (var rev in s.Reviews.Take(30))
            {
                string c = rev.Positive ? "#64E6A0" : "#FF6B6B";
                var tags = new List<string>();
                if (!rev.WasOrderTaken) tags.Add("NoOrder");
                if (!rev.AllFoodDelivered) tags.Add("MissingFood");
                if (rev.RainDiscomfort >= 0.25f) tags.Add("Rain");
                if (rev.SnowDiscomfort >= 0.25f) tags.Add("Snow");
                if (rev.RestaurantCleanliness < 0.65f) tags.Add("Dirty");
                if (rev.FurnitureComfort < 0.60f) tags.Add("Comfort");
                if (rev.ServiceQuality < 0.60f) tags.Add("Service");

                string tagStr = tags.Count > 0 ? $" <color=#F4C95D>[{string.Join(", ", tags)}]</color>" : "";
                string itemStr = !string.IsNullOrWhiteSpace(rev.MainItem) ? $" — {Escape(rev.MainItem)}" : "";
                sb.AppendLine($"<color={c}><b>{rev.Score:0.0}★</b></color> Day {rev.Day}{itemStr}{tagStr}");
                if (!string.IsNullOrWhiteSpace(rev.Text))
                {
                    sb.AppendLine($"  <color=#DCEAF4>{Escape(rev.Text)}</color>");
                }
                sb.AppendLine();
            }
        }

        _widgets.ReviewsText.text = sb.ToString();
    }

    private void CycleAiProvider()
    {
        if (_config == null) return;
        var values = (AiProviderPreset[])Enum.GetValues(typeof(AiProviderPreset));
        int idx = Array.IndexOf(values, _config.ProviderPreset.Value);
        var next = values[(idx + 1) % values.Length];
        _config.CyclePreset(next);
        UpdateAiHeader();
    }

    private void UpdateAiHeader()
    {
        if (_widgets == null || _config == null) return;

        string extra = _config.ProviderPreset.Value == AiProviderPreset.Ollama
            ? $"keep_alive={_config.OllamaKeepAlive.Value}"
            : $"lang={_config.ReportLanguage.Value}";

        _widgets.AiProviderInfoText.text = $"Provider: {_config.ProviderPreset.Value}  |  Model: {_config.Model.Value}  |  {extra}";
    }

    private void RenderAiCachedState(DiagnosticsReport report)
    {
        if (_widgets == null) return;
        UpdateAiHeader();

        var cached = _cache.Get(report.VenueId);
        if (cached?.AiResult == null)
        {
            _widgets.AiCacheStatusText.text = "No cached AI report for this venue yet. Click 'Analyze with AI'.";
            _widgets.AiOutputText.text =
                "The offline diagnostic in <b>Overview</b> is ready immediately.\n\n" +
                "Click <b>Analyze with AI</b> to synthesize customer reviews, capacity/expansion (X -> Y), weather cover, " +
                "decorations, menu/PriceAdvisor gaps, and level upgrades into a prioritized action plan.\n\n" +
                "<color=#9FB9CC>Tip: For local Ollama while gaming, keep_alive=0 unloads the model from VRAM right after replying.</color>";
            return;
        }

        bool stale = _cache.IsAiStale(report.VenueId, report.SnapshotFingerprint);
        if (cached.AiResult.Success)
        {
            string status = stale
                ? $"<color=#F4C95D>Cached (Outdated — venue changed since Day {cached.GameDay})</color>"
                : $"<color=#64E6A0>Cached (Up to date — {cached.AiResult.Provider}/{cached.AiResult.Model}, {cached.AiResult.ElapsedMilliseconds} ms)</color>";
            _widgets.AiCacheStatusText.text = status;
            _widgets.AiOutputText.text = FormatAiText(cached.AiResult.Content);
        }
        else
        {
            _widgets.AiCacheStatusText.text = "<color=#FF6B6B>Last AI request failed</color>";
            _widgets.AiOutputText.text = $"<color=#FF6B6B>{Escape(cached.AiResult.ErrorMessage)}</color>";
        }
    }

    private void OnAiButtonClicked()
    {
        if (_aiBusy)
        {
            _aiCts?.Cancel();
            return;
        }

        if (_config == null || _currentSnapshot == null || _currentReport == null || _widgets == null)
            return;

        var providerCfg = _config.ToAiProviderConfig();
        var snapshot = _currentSnapshot;
        var report = _currentReport;
        var prompt = PromptBuilder.Build(snapshot, report, providerCfg.ReportLanguage, providerCfg.MaxReviewsInPrompt);
        var model = providerCfg.Model;

        _aiBusy = true;
        _widgets.AiAnalyzeButtonLabel.text = "Cancel";
        _widgets.AiCacheStatusText.text = $"<color=#52E0FA>Analyzing with {providerCfg.Preset} ({model})...</color>";
        _widgets.AiOutputText.text = "Sending compact venue snapshot to AI provider...\n\nGame remains responsive while waiting.";

        _aiCts?.Dispose();
        _aiCts = new CancellationTokenSource();
        var token = _aiCts.Token;

        _ = Task.Run(async () =>
        {
            var result = await _aiClient.AnalyzeAsync(providerCfg, prompt, token).ConfigureAwait(false);
            if (!result.Success)
            {
                _log?.LogWarning($"AI analysis failed ({result.Provider}/{result.Model}): {AiProviderConfig.SanitizeSecret(result.ErrorMessage, providerCfg.ApiKey)}");
            }
            else if (_config.DebugLog.Value)
            {
                _log?.LogInfo($"AI analysis succeeded ({result.Provider}/{result.Model}) in {result.ElapsedMilliseconds} ms.");
            }

            _mainThreadQueue.Enqueue(() =>
            {
                _aiBusy = false;
                if (_widgets != null) _widgets.AiAnalyzeButtonLabel.text = "Analyze with AI";
                _cache.StoreAiResult(report, result);
                if (_currentReport != null && string.Equals(_currentReport.VenueId, report.VenueId, StringComparison.OrdinalIgnoreCase))
                {
                    RenderAiCachedState(_currentReport);
                }
            });
        }, token);
    }

    private static string FormatAiText(string raw)
    {
        // Escape angle brackets before adding minimal TMP formatting for markdown bold/headings.
        string safe = Escape(raw);
        var lines = safe.Split('\n');
        var sb = new StringBuilder(safe.Length + 64);
        foreach (var line in lines)
        {
            string trimmed = line.TrimEnd();
            if (trimmed.StartsWith("### "))
                sb.AppendLine($"<b><color=#52E0FA>{trimmed[4..]}</color></b>");
            else if (trimmed.StartsWith("## "))
                sb.AppendLine($"<size=18><b><color=#52E0FA>{trimmed[3..]}</color></b></size>");
            else if (trimmed.StartsWith("# "))
                sb.AppendLine($"<size=20><b><color=#52E0FA>{trimmed[2..]}</color></b></size>");
            else
                sb.AppendLine(System.Text.RegularExpressions.Regex.Replace(trimmed, @"\*\*(.+?)\*\*", "<b>$1</b>"));
        }
        return sb.ToString();
    }

    private static string Escape(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Replace("<", "\u2039").Replace(">", "\u203A");
    }
}
