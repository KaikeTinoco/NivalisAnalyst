using System.Collections.Concurrent;
using System.Text;
using BepInEx.Logging;
using Nivalis;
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

    private sealed record CachedGreenhouseAi(string Fingerprint, int GameDay, AiAnalysisResult Result);

    private readonly ConcurrentQueue<Action> _mainThreadQueue = new();
    private readonly ReportCache _cache = new();
    private readonly ConcurrentDictionary<string, CachedGreenhouseAi> _ghAiCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly AiClient _aiClient = new();
    private readonly UiStateStore _uiStateStore;

    private readonly ManualLogSource _log;
    private readonly AnalystConfig _config;
    private readonly GameDataCollector _collector;
    private readonly GreenhouseDataCollector _ghCollector;
    private readonly Transform _uiRoot;
    private AnalystPanelWidgets? _widgets;

    private bool _greenhouseMode;
    private string _lastVenueName = "";
    private string _lastGreenhouseName = "";
    private float _pendingOverviewScroll = 1f;
    private float _pendingReviewsScroll = 1f;
    private float _pendingAiScroll = 1f;
    private bool _restoreScrollOnNextOpen;

    private List<Venue> _venues = new();
    private List<Greenhouse> _greenhouses = new();
    private int _selectedIndex;
    private int _selectedGhIndex;
    private VenueSnapshot? _currentSnapshot;
    private DiagnosticsReport? _currentReport;
    private GreenhouseSnapshot? _currentGhSnapshot;
    private GreenhouseDiagnosticsReport? _currentGhReport;
    private int _activeTab; // 0=Overview, 1=Reviews/Modules, 2=AI
    private bool _isOpen;
    private bool _cursorWasVisible;
    private CursorLockMode _previousLockState;
    private CancellationTokenSource? _aiCts;
    private bool _aiBusy;
    private bool _aiRunningForGreenhouse;
    private string _aiTargetId = "";
    private string _aiTargetLabel = "";
    private AiRequestStage _aiStage = AiRequestStage.Connecting;
    private string _aiStatusText = "";
    private string _aiPartialText = "";
    private int _aiChunks;
    private int _aiChars;
    private float _aiStartUnscaledTime;
    private float _nextAiUiTick;
    private bool _aiFirstTokenLogged;
    private bool _aiOutputDirty;
    private bool _disposed;
    private bool _inputErrorLogged;
    private float _nextAutoRefreshTime;
    private string _lastUpdatedStamp = "";
    private const float AutoRefreshIntervalSeconds = 2.5f;
    private static readonly char[] SpinnerFrames = { '|', '/', '-', '\\' };

    public AnalystPanelController(
        ManualLogSource log,
        AnalystConfig config,
        GameDataCollector collector,
        GreenhouseDataCollector ghCollector,
        Transform uiRoot,
        string uiStateFilePath)
    {
        _log = log;
        _config = config;
        _collector = collector;
        _ghCollector = ghCollector;
        _uiRoot = uiRoot;
        _uiStateStore = new UiStateStore(uiStateFilePath);

        var saved = _uiStateStore.Load();
        _greenhouseMode = saved.GreenhouseMode;
        _activeTab = saved.ActiveTab;
        _lastVenueName = saved.LastVenueName;
        _lastGreenhouseName = saved.LastGreenhouseName;
        _pendingOverviewScroll = saved.OverviewScroll;
        _pendingReviewsScroll = saved.ReviewsScroll;
        _pendingAiScroll = saved.AiScroll;
        _restoreScrollOnNextOpen = true;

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
        AnalystPanelBuilder.BindClick(_widgets.PrevVenueButton, () => SwitchEntity(-1));
        AnalystPanelBuilder.BindClick(_widgets.NextVenueButton, () => SwitchEntity(1));
        AnalystPanelBuilder.BindClick(_widgets.RefreshButton, () => RefreshCurrent(manual: true));
        AnalystPanelBuilder.BindClick(_widgets.CloseButton, Close);
        AnalystPanelBuilder.BindClick(_widgets.TabOverviewButton, () => SelectTab(0));
        AnalystPanelBuilder.BindClick(_widgets.TabReviewsButton, () => SelectTab(1));
        AnalystPanelBuilder.BindClick(_widgets.TabAiButton, () => SelectTab(2));
        AnalystPanelBuilder.BindClick(_widgets.ModeVenuesButton, () => SwitchMode(greenhouseMode: false));
        AnalystPanelBuilder.BindClick(_widgets.ModeGreenhouseButton, () => SwitchMode(greenhouseMode: true));
        AnalystPanelBuilder.BindClick(_widgets.AiCycleProviderButton, CycleAiProvider);
        AnalystPanelBuilder.BindClick(_widgets.AiAnalyzeButton, OnAiButtonClicked);
        _widgets.HintText.text = $"{_config.ToggleKey.Value} / Esc to close";
        UpdateModeChrome();
        ApplyActiveTabVisuals();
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
                RefreshCurrent(manual: false);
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

            if (_aiBusy && Time.unscaledTime >= _nextAiUiTick)
            {
                _nextAiUiTick = Time.unscaledTime + 0.3f;
                RenderLiveAiProgress();
            }

            if (Time.unscaledTime >= _nextAutoRefreshTime)
            {
                _nextAutoRefreshTime = Time.unscaledTime + AutoRefreshIntervalSeconds;
                RefreshCurrent(manual: false);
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
                else OpenRemembered();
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

    public void OpenRemembered()
    {
        if (_greenhouseMode)
            OpenForGreenhouse(null);
        else
            OpenForVenue(null);
    }

    public void OpenForVenue(Venue? preferredVenue)
    {
        EnsureUi();
        if (_widgets == null) return;

        _greenhouseMode = false;
        UpdateModeChrome();
        ApplyActiveTabVisuals();
        EnsureOpenCursor();

        _venues = _collector.GetPlayerVenues();
        var targetVenue = preferredVenue ?? FindVenueByName(_lastVenueName) ?? VenueWindowPatch.LastSelectedVenue;
        if (targetVenue != null && _venues.Count > 0)
        {
            int idx = _venues.FindIndex(v => v != null && v.Pointer == targetVenue.Pointer);
            if (idx >= 0) _selectedIndex = idx;
        }

        if (_selectedIndex >= _venues.Count) _selectedIndex = 0;

        _widgets.RootCanvas.SetActive(true);
        _nextAutoRefreshTime = Time.unscaledTime + AutoRefreshIntervalSeconds;
        _log.LogInfo($"Panel opened [Venues, tab={_activeTab}] (preferred={(preferredVenue != null ? preferredVenue.EntryName : "remembered")}, venues={_venues.Count}).");
        RefreshCurrentVenue(manual: true);
        RestorePendingScrollsIfNeeded();
        PersistUiState();
    }

    public void OpenForGreenhouse(Greenhouse? preferredGreenhouse)
    {
        EnsureUi();
        if (_widgets == null) return;

        _greenhouseMode = true;
        UpdateModeChrome();
        ApplyActiveTabVisuals();
        EnsureOpenCursor();

        _greenhouses = _ghCollector.GetPlayerGreenhouses();
        var targetGh = preferredGreenhouse ?? FindGreenhouseByName(_lastGreenhouseName) ?? GreenhouseConsolePatch.LastSelectedGreenhouse;
        if (targetGh != null && _greenhouses.Count > 0)
        {
            int idx = _greenhouses.FindIndex(g => g != null && g.Pointer == targetGh.Pointer);
            if (idx >= 0) _selectedGhIndex = idx;
        }

        if (_selectedGhIndex >= _greenhouses.Count) _selectedGhIndex = 0;

        _widgets.RootCanvas.SetActive(true);
        _nextAutoRefreshTime = Time.unscaledTime + AutoRefreshIntervalSeconds;
        _log.LogInfo($"Panel opened [Greenhouse, tab={_activeTab}] (greenhouses={_greenhouses.Count}).");
        RefreshCurrentGreenhouse(manual: true);
        RestorePendingScrollsIfNeeded();
        PersistUiState();
    }

    private Venue? FindVenueByName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return _venues.FirstOrDefault(v =>
        {
            if (v == null) return false;
            try { return string.Equals(v.EntryName, name, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        });
    }

    private Greenhouse? FindGreenhouseByName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return _greenhouses.FirstOrDefault(g =>
        {
            if (g?.RuntimeData == null) return false;
            try { return string.Equals(g.RuntimeData.GetNameWithDistrict(), name, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        });
    }

    private void RestorePendingScrollsIfNeeded()
    {
        if (!_restoreScrollOnNextOpen || _widgets == null) return;
        _restoreScrollOnNextOpen = false;
        try
        {
            _widgets.OverviewScrollRect.verticalNormalizedPosition = _pendingOverviewScroll;
            _widgets.ReviewsScrollRect.verticalNormalizedPosition = _pendingReviewsScroll;
            _widgets.AiScrollRect.verticalNormalizedPosition = _pendingAiScroll;
        }
        catch { }
    }

    private void PersistUiState()
    {
        if (_currentSnapshot != null && !string.IsNullOrWhiteSpace(_currentSnapshot.VenueName))
            _lastVenueName = _currentSnapshot.VenueName;
        if (_currentGhSnapshot != null && !string.IsNullOrWhiteSpace(_currentGhSnapshot.GreenhouseName))
            _lastGreenhouseName = _currentGhSnapshot.GreenhouseName;

        if (_widgets != null)
        {
            try
            {
                _pendingOverviewScroll = _widgets.OverviewScrollRect.verticalNormalizedPosition;
                _pendingReviewsScroll = _widgets.ReviewsScrollRect.verticalNormalizedPosition;
                _pendingAiScroll = _widgets.AiScrollRect.verticalNormalizedPosition;
            }
            catch { }
        }

        _uiStateStore.Save(new UiStateSnapshot
        {
            GreenhouseMode = _greenhouseMode,
            ActiveTab = _activeTab,
            LastVenueName = _lastVenueName,
            LastGreenhouseName = _lastGreenhouseName,
            OverviewScroll = _pendingOverviewScroll,
            ReviewsScroll = _pendingReviewsScroll,
            AiScroll = _pendingAiScroll
        });
    }

    private void EnsureOpenCursor()
    {
        if (_isOpen) return;
        _cursorWasVisible = Cursor.visible;
        _previousLockState = Cursor.lockState;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        _isOpen = true;
    }

    private void SwitchMode(bool greenhouseMode)
    {
        if (_greenhouseMode == greenhouseMode) return;
        _greenhouseMode = greenhouseMode;
        UpdateModeChrome();
        RefreshCurrent(manual: true);
        PersistUiState();
    }

    private void UpdateModeChrome()
    {
        if (_widgets == null) return;
        _widgets.ModeVenuesBg.color = _greenhouseMode ? AnalystPanelBuilder.BgTabIdle : AnalystPanelBuilder.BgAccent;
        _widgets.ModeGreenhouseBg.color = _greenhouseMode ? new Color(0.10f, 0.48f, 0.34f, 1f) : AnalystPanelBuilder.BgTabIdle;
        _widgets.TabReviewsLabel.text = _greenhouseMode ? "Modules & Crops" : "Reviews";
    }

    public void Close()
    {
        if (!_isOpen) return;
        PersistUiState();
        _restoreScrollOnNextOpen = true;
        _isOpen = false;
        _widgets?.RootCanvas.SetActive(false);
        Cursor.visible = _cursorWasVisible;
        Cursor.lockState = _previousLockState;
        _log.LogInfo("Panel closed.");
    }

    private void SwitchEntity(int delta)
    {
        if (_greenhouseMode)
        {
            if (_greenhouses.Count == 0) return;
            _selectedGhIndex = (_selectedGhIndex + delta + _greenhouses.Count) % _greenhouses.Count;
            RefreshCurrentGreenhouse(manual: true);
            PersistUiState();
            return;
        }

        if (_venues.Count == 0) return;
        _selectedIndex = (_selectedIndex + delta + _venues.Count) % _venues.Count;
        RefreshCurrentVenue(manual: true);
        PersistUiState();
    }

    private void RefreshCurrent(bool manual)
    {
        if (_greenhouseMode) RefreshCurrentGreenhouse(manual);
        else RefreshCurrentVenue(manual);
    }

    private void SelectTab(int tab)
    {
        _activeTab = Math.Clamp(tab, 0, 2);
        ApplyActiveTabVisuals();
        PersistUiState();
    }

    private void ApplyActiveTabVisuals()
    {
        if (_widgets == null) return;
        _widgets.OverviewView.SetActive(_activeTab == 0);
        _widgets.ReviewsView.SetActive(_activeTab == 1);
        _widgets.AiView.SetActive(_activeTab == 2);

        _widgets.TabOverviewBg.color = _activeTab == 0 ? AnalystPanelBuilder.BgTabActive : AnalystPanelBuilder.BgTabIdle;
        _widgets.TabReviewsBg.color = _activeTab == 1 ? AnalystPanelBuilder.BgTabActive : AnalystPanelBuilder.BgTabIdle;
        _widgets.TabAiBg.color = _activeTab == 2 ? AnalystPanelBuilder.BgTabActive : AnalystPanelBuilder.BgTabIdle;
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

        if (_aiBusy && !_aiRunningForGreenhouse && string.Equals(_aiTargetId, report.VenueId, StringComparison.OrdinalIgnoreCase))
        {
            RenderLiveAiProgress();
            return;
        }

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

    private void RefreshCurrentGreenhouse(bool manual)
    {
        if (_widgets == null) return;

        _greenhouses = _ghCollector.GetPlayerGreenhouses();
        if (_greenhouses.Count == 0)
        {
            _currentGhSnapshot = null;
            _currentGhReport = null;
            _widgets.VenueTitleText.text = "GREENHOUSE HELPER";
            _widgets.VenueSubtitleText.text = "No owned/rented greenhouses found yet. Acquire one and click Refresh.";
            _widgets.PriceAdvisorBadge.text = "";
            _widgets.OverviewText.text = "No player greenhouses detected.\n\nOnce you own or rent a greenhouse, click <b>Refresh</b> to see what to plant, module advice, environment targets, and expansion timing.";
            _widgets.ReviewsText.text = "No greenhouse modules available.";
            UpdateAiHeader();
            RebuildActiveLayout();
            return;
        }

        if (_selectedGhIndex < 0 || _selectedGhIndex >= _greenhouses.Count) _selectedGhIndex = 0;
        var gh = _greenhouses[_selectedGhIndex];

        var snapshot = _ghCollector.Collect(gh, logSummary: manual);
        if (snapshot == null)
        {
            _widgets.OverviewText.text = "Could not collect greenhouse data. Check BepInEx/LogOutput.log for details.";
            RebuildActiveLayout();
            return;
        }

        _lastUpdatedStamp = DateTime.Now.ToString("HH:mm:ss");
        var report = GreenhouseAnalyzer.Analyze(snapshot);
        _currentGhSnapshot = snapshot;
        _currentGhReport = report;

        RenderGreenhouseHeader(snapshot, report);
        RenderGreenhouseOverview(snapshot, report);
        RenderGreenhouseModulesAndCrops(snapshot, report);
        RenderGreenhouseAiCachedState(report);
        RebuildActiveLayout();
    }

    private void RenderGreenhouseHeader(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        _widgets.VenueTitleText.text = $"{Escape(s.GreenhouseName)}  <size=16><color=#64E6A0>({_selectedGhIndex + 1}/{_greenhouses.Count})</color></size>";
        string stamp = string.IsNullOrEmpty(_lastUpdatedStamp) ? "" : $"  |  Updated {_lastUpdatedStamp}";
        _widgets.VenueSubtitleText.text = $"Farming Lv.{s.FarmingLevel}  |  Day {s.CurrentDay}  |  Health: <b>{r.OverallHealthScore}/100</b>  |  Modules: <b>{s.Modules.Count}</b>{stamp}";
        _widgets.PriceAdvisorBadge.text = $"<color=#64E6A0>GH Owned: {s.OwnedGreenhousesCount}/{s.TotalGreenhousesInGame}</color>";
    }

    private void RenderGreenhouseOverview(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        var sb = new StringBuilder(1280);

        string expColor = r.Expansion.Status switch
        {
            GreenhouseExpansionStatus.OptimizeFirst => "#F4C95D",
            GreenhouseExpansionStatus.ExpandStorage => "#F4C95D",
            GreenhouseExpansionStatus.AddModules => "#64E6A0",
            GreenhouseExpansionStatus.AcquireNewGreenhouse => "#52E0FA",
            _ => "#7AD7F0"
        };

        sb.AppendLine($"<b><color=#64E6A0>GREENHOUSE HEALTH: {r.OverallHealthScore}/100</color></b>   |   Farming Lv.<b>{s.FarmingLevel}</b>   |   Expansion: <color={expColor}><b>{r.Expansion.Status}</b></color>");
        if (r.Expansion.RecommendedTargetModules > r.Expansion.CurrentModules)
        {
            string buyMods = r.Expansion.RecommendedModulesToBuy.Count > 0
                ? $" — consider: {Escape(string.Join(", ", r.Expansion.RecommendedModulesToBuy))}"
                : "";
            sb.AppendLine($"<color=#64E6A0>Target modules: {r.Expansion.CurrentModules} -> {r.Expansion.RecommendedTargetModules}{buyMods}</color>");
        }
        sb.AppendLine($"<color=#9FB9CC>{Escape(r.Expansion.Rationale)}</color>");

        sb.AppendLine();
        sb.AppendLine("<b><color=#52E0FA>PILLAR SCORES</color></b>");
        foreach (var p in r.Pillars)
        {
            string color = p.Score >= 80 ? "#64E6A0" : p.Score >= 60 ? "#F4C95D" : "#FF6B6B";
            sb.AppendLine($"  <color={color}><b>{p.Score,3}/100</b></color>  <b>{Escape(p.Label)}</b>  <color=#9FB9CC>— {Escape(p.Summary)}</color>");
        }

        sb.AppendLine();
        sb.AppendLine("<b><color=#52E0FA>ENVIRONMENT TARGET</color></b>");
        var env = r.EnvironmentTarget;
        sb.AppendLine($"  Temp: <b>{env.CurrentTemp:0.#}</b> -> <b>{env.TargetTemp:0.#}</b>  |  Humidity: <b>{env.CurrentHumidity:0.#}</b> -> <b>{env.TargetHumidity:0.#}</b>  |  Brightness: <b>{env.CurrentBrightness:0.#}</b> -> <b>{env.TargetBrightness:0.#}</b>");
        sb.AppendLine($"  <color=#9FB9CC>{Escape(env.Rationale)}</color>");

        if (r.PlantingRecommendations.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("<b><color=#52E0FA>WHAT TO PLANT NOW (VENUES &amp; PROFIT)</color></b>");
            foreach (var rec in r.PlantingRecommendations.Take(6))
            {
                string pc = rec.Priority == "High" ? "#FF6B6B" : rec.Priority == "Medium" ? "#F4C95D" : "#7AD7F0";
                string modInfo = !string.IsNullOrWhiteSpace(rec.CompatibleInstalledModule)
                    ? $"[Fits: {Escape(rec.CompatibleInstalledModule)}]"
                    : rec.RequiresHigherFarmingLevel
                        ? $"[Needs {Escape(rec.RequiredModuleToBuy)} (Lv.{rec.RequiredFarmingLevel})]"
                        : !string.IsNullOrWhiteSpace(rec.RequiredModuleToBuy)
                            ? $"[Buy module: {Escape(rec.RequiredModuleToBuy)}]"
                            : "";
                sb.AppendLine($"  <color={pc}>[{rec.Priority}]</color> <b>{Escape(rec.CropName)}</b>  {modInfo}");
                sb.AppendLine($"    <color=#B8CBD9>{Escape(rec.Reason)}</color>");
            }
        }

        sb.AppendLine();
        sb.AppendLine("<b><color=#52E0FA>KEY FINDINGS &amp; PROGRESSION STEPS</color></b>");
        if (r.Findings.Count == 0)
        {
            sb.AppendLine("  <color=#64E6A0>Greenhouse looks well optimized!</color>");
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

        _widgets.OverviewText.text = sb.ToString();
    }

    private void RenderGreenhouseModulesAndCrops(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        var sb = new StringBuilder(1280);

        sb.AppendLine("<b><color=#52E0FA>ACTIVE VENUE CROP DEMAND</color></b>");
        if (s.VenueCropDemands.Count == 0)
        {
            sb.AppendLine("  <color=#9FB9CC>No plant-based ingredients found on your active venue menus.</color>");
        }
        else
        {
            foreach (var d in s.VenueCropDemands)
            {
                string state = d.CurrentlyGrowingCount > 0
                    ? $"<color=#64E6A0>Growing ({d.CurrentlyGrowingCount})</color>"
                    : d.IsLowStockInAnyVenue
                        ? "<color=#FF6B6B>LOW STOCK - NOT GROWING</color>"
                        : "<color=#F4C95D>Not growing</color>";
                sb.AppendLine($"  - <b>{Escape(d.CropName)}</b>: {state}  |  {d.UsedInDishesCount} dish(es) in {d.UsedInVenuesCount} venue(s)  |  GH stock: {d.StockInGreenhouse}");
            }
        }

        sb.AppendLine();
        sb.AppendLine($"<b><color=#52E0FA>INSTALLED MODULES ({s.Modules.Count})</color></b>");
        if (s.Modules.Count == 0)
        {
            sb.AppendLine("  <color=#9FB9CC>No modules placed yet.</color>");
        }
        else
        {
            foreach (var m in s.Modules)
            {
                string crop = m.IsPlanted
                    ? (m.ReadyForHarvest ? $"<color=#64E6A0>{Escape(m.PlantedCropName)} (READY)</color>" : $"{Escape(m.PlantedCropName)} ({m.GrowthProgress * 100:0}%)")
                    : "<color=#F4C95D>EMPTY</color>";
                string auto = $"AutoH:{(m.AutoHarvest ? "ON" : "off")} AutoP:{(m.AutoPlant ? "ON" : "off")}";
                sb.AppendLine($"  - <b>{Escape(m.ModuleName)}</b>: {crop}  |  Spd:{m.GrowthSpeedPercent}%  Cond:{m.ConditionFactor * 100:0}%  Seeds:{m.AvailableSeeds}  [{auto}]");
            }
        }

        if (s.Upgrades.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("<b><color=#52E0FA>GREENHOUSE UPGRADES</color></b>");
            foreach (var u in s.Upgrades)
            {
                string st = u.IsOwned
                    ? "<color=#64E6A0>[OWNED]</color>"
                    : u.IsUnlocked
                        ? $"<color=#F4C95D>[~{u.BuyPrice}c]</color>"
                        : $"<color=#9FB9CC>[Lv.{u.RequiredFarmingLevel}]</color>";
                sb.AppendLine($"  {st} <b>{Escape(u.Name)}</b>  <color=#9FB9CC>(Yield +{u.YieldBonus * 100:0}%, Speed +{u.GrowthSpeedBonus * 100:0}%)</color>");
            }
        }

        _widgets.ReviewsText.text = sb.ToString();
    }

    private void RenderGreenhouseAiCachedState(GreenhouseDiagnosticsReport report)
    {
        if (_widgets == null) return;
        UpdateAiHeader();

        if (_aiBusy && _aiRunningForGreenhouse && string.Equals(_aiTargetId, report.GreenhouseId, StringComparison.OrdinalIgnoreCase))
        {
            RenderLiveAiProgress();
            return;
        }

        if (!_ghAiCache.TryGetValue(report.GreenhouseId, out var cached))
        {
            _widgets.AiCacheStatusText.text = "No cached AI Greenhouse report yet. Click 'Analyze with AI'.";
            _widgets.AiOutputText.text =
                "The offline Greenhouse Helper in <b>Overview</b> and <b>Modules &amp; Crops</b> is ready immediately.\n\n" +
                "Click <b>Analyze with AI</b> for a prioritized plan covering what to plant for your venues, environment tuning, " +
                "upgrades, and when/how to expand.";
            return;
        }

        bool stale = !string.Equals(cached.Fingerprint, report.SnapshotFingerprint, StringComparison.Ordinal);
        if (cached.Result.Success)
        {
            string status = stale
                ? $"<color=#F4C95D>Cached (Outdated — greenhouse changed since Day {cached.GameDay})</color>"
                : $"<color=#64E6A0>Cached (Up to date — {cached.Result.Provider}/{cached.Result.Model}, {cached.Result.ElapsedMilliseconds} ms)</color>";
            _widgets.AiCacheStatusText.text = status;
            _widgets.AiOutputText.text = FormatAiText(cached.Result.Content);
        }
        else
        {
            _widgets.AiCacheStatusText.text = "<color=#FF6B6B>Last AI request failed</color>";
            _widgets.AiOutputText.text = $"<color=#FF6B6B>{Escape(cached.Result.ErrorMessage)}</color>";
        }
    }

    private void StartAiRequest(
        AiProviderConfig providerCfg,
        BuiltPrompt prompt,
        bool isGreenhouse,
        string targetId,
        string targetLabel,
        Action<AiAnalysisResult> onCompleted)
    {
        if (_widgets == null) return;

        string model = string.IsNullOrWhiteSpace(providerCfg.Model)
            ? AiProviderConfig.DefaultModelForPreset(providerCfg.Preset)
            : providerCfg.Model.Trim();

        _aiBusy = true;
        _aiRunningForGreenhouse = isGreenhouse;
        _aiTargetId = targetId;
        _aiTargetLabel = $"{providerCfg.Preset}/{model}";
        _aiStage = AiRequestStage.Connecting;
        _aiStatusText = $"Connecting to {_aiTargetLabel}...";
        _aiPartialText = "";
        _aiChunks = 0;
        _aiChars = 0;
        _aiStartUnscaledTime = Time.unscaledTime;
        _nextAiUiTick = Time.unscaledTime + 0.1f;
        _aiFirstTokenLogged = false;
        _aiOutputDirty = true;

        _widgets.AiAnalyzeButtonLabel.text = "Cancel";
        RenderLiveAiProgress();
        _log.LogInfo($"AI request started ({(isGreenhouse ? "Greenhouse" : "Venue")}: {targetId}, {_aiTargetLabel}, timeout={providerCfg.TimeoutSeconds}s).");

        _aiCts?.Dispose();
        _aiCts = new CancellationTokenSource();
        var token = _aiCts.Token;

        _ = Task.Run(async () =>
        {
            var result = await _aiClient.AnalyzeAsync(providerCfg, prompt, token, update =>
            {
                _mainThreadQueue.Enqueue(() =>
                {
                    if (!_aiBusy) return;
                    _aiStage = update.Stage;
                    _aiStatusText = update.StatusText;
                    if (update.ChunksReceived > 0)
                    {
                        _aiChunks = update.ChunksReceived;
                        _aiChars = update.CharactersReceived;
                    }
                    if (!string.IsNullOrEmpty(update.PartialContent))
                    {
                        if (!_aiFirstTokenLogged)
                        {
                            _aiFirstTokenLogged = true;
                            _log.LogInfo($"AI first token received in {update.ElapsedMs / 1000.0:0.0}s ({_aiTargetLabel}).");
                        }
                        _aiPartialText = update.PartialContent;
                        _aiOutputDirty = true;
                    }
                });
            }).ConfigureAwait(false);

            if (result.Success)
            {
                _log.LogInfo($"AI analysis succeeded ({result.Provider}/{result.Model}) in {result.ElapsedMilliseconds / 1000.0:0.0}s ({result.Content.Length} chars).");
            }
            else
            {
                _log.LogWarning($"AI analysis failed ({result.Provider}/{result.Model}) after {result.ElapsedMilliseconds / 1000.0:0.0}s: {AiProviderConfig.SanitizeSecret(result.ErrorMessage, providerCfg.ApiKey)}");
            }

            _mainThreadQueue.Enqueue(() =>
            {
                _aiBusy = false;
                _aiPartialText = "";
                if (_widgets != null) _widgets.AiAnalyzeButtonLabel.text = "Analyze with AI";
                onCompleted(result);
            });
        }, token);
    }

    private void RenderLiveAiProgress()
    {
        if (_widgets == null || !_aiBusy) return;

        bool viewingTarget = _greenhouseMode == _aiRunningForGreenhouse &&
                             string.Equals(_aiTargetId, _greenhouseMode ? _currentGhReport?.GreenhouseId : _currentReport?.VenueId, StringComparison.OrdinalIgnoreCase);
        if (!viewingTarget) return;

        int elapsedSec = Math.Max(0, (int)(Time.unscaledTime - _aiStartUnscaledTime));
        char spin = SpinnerFrames[(int)(Time.unscaledTime * 4f) % SpinnerFrames.Length];

        string line = _aiStage switch
        {
            AiRequestStage.Streaming => $"<color=#64E6A0>[{spin}] Streaming {_aiTargetLabel} — {_aiChunks} chunk(s), {_aiChars} chars [{elapsedSec}s]</color>",
            AiRequestStage.WaitingForFirstToken => $"<color=#52E0FA>[{spin}] Waiting for first token from {_aiTargetLabel} [{elapsedSec}s] (loading model / prompt eval...)</color>",
            _ => $"<color=#52E0FA>[{spin}] {Escape(_aiStatusText)} [{elapsedSec}s]</color>"
        };

        _widgets.AiCacheStatusText.text = line;

        if (_aiOutputDirty)
        {
            _aiOutputDirty = false;
            if (!string.IsNullOrEmpty(_aiPartialText))
            {
                _widgets.AiOutputText.text = FormatAiText(_aiPartialText) + "\n<color=#52E0FA>...</color>";
            }
            else
            {
                _widgets.AiOutputText.text =
                    $"<b><color=#52E0FA>Status:</color></b> {Escape(_aiStatusText)}\n" +
                    $"<color=#9FB9CC>Elapsed: {elapsedSec}s  |  Timeout resets automatically once tokens start streaming.\n" +
                    "You can click Cancel at any time or keep browsing Overview/Reviews while waiting.</color>";
            }
            RebuildActiveLayout();
        }
    }

    private void OnAiButtonClicked()
    {
        if (_aiBusy)
        {
            _aiCts?.Cancel();
            return;
        }

        if (_widgets == null) return;

        if (_greenhouseMode)
        {
            RunGreenhouseAiAnalysis();
            return;
        }

        if (_currentSnapshot == null || _currentReport == null)
            return;

        var providerCfg = _config.ToAiProviderConfig();
        var report = _currentReport;
        var prompt = PromptBuilder.Build(_currentSnapshot, report, providerCfg.ReportLanguage, providerCfg.MaxReviewsInPrompt);

        StartAiRequest(providerCfg, prompt, isGreenhouse: false, report.VenueId, report.VenueName, result =>
        {
            _cache.StoreAiResult(report, result);
            if (!_greenhouseMode && _currentReport != null && string.Equals(_currentReport.VenueId, report.VenueId, StringComparison.OrdinalIgnoreCase))
            {
                RenderAiCachedState(_currentReport);
                RebuildActiveLayout();
            }
        });
    }

    private void RunGreenhouseAiAnalysis()
    {
        if (_currentGhSnapshot == null || _currentGhReport == null || _widgets == null)
            return;

        var providerCfg = _config.ToAiProviderConfig();
        var ghReport = _currentGhReport;
        var prompt = GreenhousePromptBuilder.Build(_currentGhSnapshot, ghReport, providerCfg.ReportLanguage);

        StartAiRequest(providerCfg, prompt, isGreenhouse: true, ghReport.GreenhouseId, ghReport.GreenhouseName, result =>
        {
            _ghAiCache[ghReport.GreenhouseId] = new CachedGreenhouseAi(ghReport.SnapshotFingerprint, ghReport.GameDay, result);
            if (_greenhouseMode && _currentGhReport != null && string.Equals(_currentGhReport.GreenhouseId, ghReport.GreenhouseId, StringComparison.OrdinalIgnoreCase))
            {
                RenderGreenhouseAiCachedState(_currentGhReport);
                RebuildActiveLayout();
            }
        });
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
