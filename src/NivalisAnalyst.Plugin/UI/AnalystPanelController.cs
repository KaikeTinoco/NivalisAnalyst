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

    private AnalystTheme _theme = AnalystTheme.Cyan;
    private bool _greenhouseMode;
    private string _lastVenueName = "";
    private string _lastGreenhouseName = "";
    private float _pendingOverviewScroll = 1f;
    private float _pendingReviewsScroll = 1f;
    private float _pendingAiScroll = 1f;
    private float _panelOffsetX;
    private float _panelOffsetY;
    private bool _restoreScrollOnNextOpen;

    private bool _isDragging;
    private Vector2 _dragStartMouse;
    private Vector2 _dragStartOffset;

    private Nivalis.OverrideableBool.OverrideLock? _pauseLock;

    private List<Venue> _venues = new();
    private List<Greenhouse> _greenhouses = new();
    private int _selectedIndex;
    private int _selectedGhIndex;
    private VenueSnapshot? _currentSnapshot;
    private DiagnosticsReport? _currentReport;
    private GreenhouseSnapshot? _currentGhSnapshot;
    private GreenhouseDiagnosticsReport? _currentGhReport;

    private string _lastRenderedKey = "";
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
        _theme = AnalystTheme.FromName(saved.ThemeName);
        _greenhouseMode = saved.GreenhouseMode;
        _activeTab = saved.ActiveTab;
        _lastVenueName = saved.LastVenueName;
        _lastGreenhouseName = saved.LastGreenhouseName;
        _pendingOverviewScroll = saved.OverviewScroll;
        _pendingReviewsScroll = saved.ReviewsScroll;
        _pendingAiScroll = saved.AiScroll;
        _panelOffsetX = saved.PanelOffsetX;
        _panelOffsetY = saved.PanelOffsetY;
        _restoreScrollOnNextOpen = true;

        Instance = this;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ReleasePauseLock();
        _aiCts?.Cancel();
        _aiCts?.Dispose();
        _aiClient.Dispose();
        if (Instance == this) Instance = null;
    }

    private void EnsureUi()
    {
        if (_widgets != null) return;

        _widgets = AnalystPanelBuilder.Build(_uiRoot, _theme);
        _widgets.WindowRoot.anchoredPosition = new Vector2(_panelOffsetX, _panelOffsetY);

        AnalystPanelBuilder.BindClick(_widgets.PrevVenueButton, () => SwitchEntity(-1));
        AnalystPanelBuilder.BindClick(_widgets.NextVenueButton, () => SwitchEntity(1));
        AnalystPanelBuilder.BindClick(_widgets.RefreshButton, () => RefreshCurrent(manual: true, forceRebuild: true));
        AnalystPanelBuilder.BindClick(_widgets.ThemeButton, CycleTheme);
        AnalystPanelBuilder.BindClick(_widgets.CloseButton, Close);
        AnalystPanelBuilder.BindClick(_widgets.TabOverviewButton, () => SelectTab(0));
        AnalystPanelBuilder.BindClick(_widgets.TabReviewsButton, () => SelectTab(1));
        AnalystPanelBuilder.BindClick(_widgets.TabAiButton, () => SelectTab(2));
        AnalystPanelBuilder.BindClick(_widgets.ModeVenuesButton, () => SwitchMode(greenhouseMode: false));
        AnalystPanelBuilder.BindClick(_widgets.ModeGreenhouseButton, () => SwitchMode(greenhouseMode: true));
        AnalystPanelBuilder.BindClick(_widgets.AiCycleProviderButton, CycleAiProvider);
        AnalystPanelBuilder.BindClick(_widgets.AiAnalyzeButton, OnAiButtonClicked);
        _widgets.HintText.text = $"{_config.ToggleKey.Value} / Esc";
        AnalystPanelBuilder.ApplyTheme(_widgets, _theme, _greenhouseMode, _activeTab);
        UpdateAiHeader();
    }

    public void Tick()
    {
        while (_mainThreadQueue.TryDequeue(out var action))
        {
            try { action(); }
            catch (Exception ex) { _log.LogError($"Main-thread UI callback failed: {ex.Message}"); }
        }

        if (_isOpen)
        {
            if (!Cursor.visible) Cursor.visible = true;
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;

            HandleWindowDrag();

            if (_aiBusy && Time.unscaledTime >= _nextAiUiTick)
            {
                _nextAiUiTick = Time.unscaledTime + 0.3f;
                RenderLiveAiProgress();
            }

            if (Time.unscaledTime >= _nextAutoRefreshTime)
            {
                _nextAutoRefreshTime = Time.unscaledTime + AutoRefreshIntervalSeconds;
                RefreshCurrent(manual: false, forceRebuild: false);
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

    private void HandleWindowDrag()
    {
        if (_widgets == null) return;

        try
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 mousePos = mouse.position.ReadValue();

            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(_widgets.HeaderRect, mousePos, null))
                {
                    bool overButton = false;
                    foreach (var br in _widgets.HeaderInteractiveRects)
                    {
                        if (br != null && RectTransformUtility.RectangleContainsScreenPoint(br, mousePos, null))
                        {
                            overButton = true;
                            break;
                        }
                    }

                    if (!overButton)
                    {
                        _isDragging = true;
                        _dragStartMouse = mousePos;
                        _dragStartOffset = _widgets.WindowRoot.anchoredPosition;
                    }
                }
            }
            else if (_isDragging && mouse.leftButton.isPressed)
            {
                float scale = _widgets.Canvas.scaleFactor > 0.01f ? _widgets.Canvas.scaleFactor : 1f;
                Vector2 delta = (mousePos - _dragStartMouse) / scale;
                float clampedX = Mathf.Clamp(_dragStartOffset.x + delta.x, -700f, 700f);
                float clampedY = Mathf.Clamp(_dragStartOffset.y + delta.y, -420f, 420f);
                _widgets.WindowRoot.anchoredPosition = new Vector2(clampedX, clampedY);
                _panelOffsetX = clampedX;
                _panelOffsetY = clampedY;
            }
            else if (_isDragging && mouse.leftButton.wasReleasedThisFrame)
            {
                _isDragging = false;
                PersistUiState();
            }
        }
        catch
        {
            _isDragging = false;
        }
    }

    public void OpenRemembered()
    {
        if (_greenhouseMode) OpenForGreenhouse(null);
        else OpenForVenue(null);
    }

    public void OpenForVenue(Venue? preferredVenue)
    {
        EnsureUi();
        if (_widgets == null) return;

        _greenhouseMode = false;
        AnalystPanelBuilder.ApplyTheme(_widgets, _theme, _greenhouseMode, _activeTab);
        ApplyActiveTabVisuals();
        EnsureOpenCursorAndPause();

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
        _log.LogInfo($"Panel opened [Venues, tab={_activeTab}, theme={_theme.Name}] (preferred={(preferredVenue != null ? preferredVenue.EntryName : "remembered")}, venues={_venues.Count}).");
        RefreshCurrentVenue(manual: true, forceRebuild: true);
        RestorePendingScrollsIfNeeded();
        PersistUiState();
    }

    public void OpenForGreenhouse(Greenhouse? preferredGreenhouse)
    {
        EnsureUi();
        if (_widgets == null) return;

        _greenhouseMode = true;
        AnalystPanelBuilder.ApplyTheme(_widgets, _theme, _greenhouseMode, _activeTab);
        ApplyActiveTabVisuals();
        EnsureOpenCursorAndPause();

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
        _log.LogInfo($"Panel opened [Greenhouse, tab={_activeTab}, theme={_theme.Name}] (greenhouses={_greenhouses.Count}).");
        RefreshCurrentGreenhouse(manual: true, forceRebuild: true);
        RestorePendingScrollsIfNeeded();
        PersistUiState();
    }

    private void EnsureOpenCursorAndPause()
    {
        if (_isOpen) return;
        _cursorWasVisible = Cursor.visible;
        _previousLockState = Cursor.lockState;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        _isOpen = true;

        if (_config.PauseWhileOpen.Value && _pauseLock == null)
        {
            try
            {
                _pauseLock = TimeOfDayManager.Pause(new Il2CppSystem.Object());
            }
            catch (Exception ex)
            {
                _log.LogWarning($"Could not pause game time while panel is open: {ex.Message}");
            }
        }
    }

    private void ReleasePauseLock()
    {
        if (_pauseLock == null) return;
        try { _pauseLock.Release(); }
        catch { }
        _pauseLock = null;
    }

    public void Close()
    {
        if (!_isOpen) return;
        _isDragging = false;
        PersistUiState();
        _restoreScrollOnNextOpen = true;
        _isOpen = false;
        _widgets?.RootCanvas.SetActive(false);
        Cursor.visible = _cursorWasVisible;
        Cursor.lockState = _previousLockState;
        ReleasePauseLock();
        _log.LogInfo("Panel closed.");
    }

    private void CycleTheme()
    {
        _theme = AnalystTheme.Next(_theme.Name);
        if (_widgets != null)
        {
            AnalystPanelBuilder.ApplyTheme(_widgets, _theme, _greenhouseMode, _activeTab);
        }
        RefreshCurrent(manual: false, forceRebuild: true);
        PersistUiState();
    }

    private void SwitchMode(bool greenhouseMode)
    {
        if (_greenhouseMode == greenhouseMode) return;
        _greenhouseMode = greenhouseMode;
        if (_widgets != null)
            AnalystPanelBuilder.ApplyTheme(_widgets, _theme, _greenhouseMode, _activeTab);
        RefreshCurrent(manual: true, forceRebuild: true);
        PersistUiState();
    }

    private void SwitchEntity(int delta)
    {
        if (_greenhouseMode)
        {
            if (_greenhouses.Count == 0) return;
            _selectedGhIndex = (_selectedGhIndex + delta + _greenhouses.Count) % _greenhouses.Count;
            RefreshCurrentGreenhouse(manual: true, forceRebuild: true);
            PersistUiState();
            return;
        }

        if (_venues.Count == 0) return;
        _selectedIndex = (_selectedIndex + delta + _venues.Count) % _venues.Count;
        RefreshCurrentVenue(manual: true, forceRebuild: true);
        PersistUiState();
    }

    private void RefreshCurrent(bool manual, bool forceRebuild)
    {
        if (_greenhouseMode) RefreshCurrentGreenhouse(manual, forceRebuild);
        else RefreshCurrentVenue(manual, forceRebuild);
    }

    private void SelectTab(int tab)
    {
        _activeTab = Math.Clamp(tab, 0, 2);
        ApplyActiveTabVisuals();
        if (_widgets != null)
            AnalystPanelBuilder.ApplyTheme(_widgets, _theme, _greenhouseMode, _activeTab);
        RebuildActiveLayout();
        PersistUiState();
    }

    private void ApplyActiveTabVisuals()
    {
        if (_widgets == null) return;
        _widgets.OverviewView.SetActive(_activeTab == 0);
        _widgets.ReviewsView.SetActive(_activeTab == 1);
        _widgets.AiView.SetActive(_activeTab == 2);
    }

    private void RefreshCurrentVenue(bool manual, bool forceRebuild)
    {
        if (_widgets == null) return;

        _venues = _collector.GetPlayerVenues();
        if (_venues.Count == 0)
        {
            _currentSnapshot = null;
            _currentReport = null;
            _lastRenderedKey = "EMPTY_VENUE";
            _widgets.VenueTitleText.text = "NIVALIS ANALYST";
            _widgets.VenueSubtitleText.text = "No owned/rented venues found yet. Load a venue save and click Refresh.";
            UiKit.SetKpiCard(_widgets.Kpi1, "Health Score", "--", "No venue", 0f, _theme.TextMuted, _theme);
            UiKit.SetKpiCard(_widgets.Kpi2, "Rating", "--", "0 reviews", 0f, _theme.TextMuted, _theme);
            UiKit.SetKpiCard(_widgets.Kpi3, "Capacity", "--", "0 seats", 0f, _theme.TextMuted, _theme);
            UiKit.SetKpiCard(_widgets.Kpi4, "Price Advisor", "Idle", "Waiting", 0f, _theme.TextMuted, _theme);
            UiKit.ClearChildren(_widgets.LeftScroll.Content);
            UiKit.ClearChildren(_widgets.RightScroll.Content);
            UiKit.ClearChildren(_widgets.SecondaryScroll.Content);
            UiKit.CreateCompactInfoCard(_widgets.RightScroll.Content, _theme, _widgets.BodyFont, _theme.Info,
                "<b>No player venues detected.</b>\nLoad a save where you own or rent at least one venue, then click <b>Refresh</b>.");
            UpdateAiHeader();
            RebuildActiveLayout();
            return;
        }

        if (_selectedIndex < 0 || _selectedIndex >= _venues.Count) _selectedIndex = 0;
        var venue = _venues[_selectedIndex];

        var snapshot = _collector.Collect(venue, logSummary: manual, invalidatePriceAdvisorCache: manual);
        if (snapshot == null)
        {
            UiKit.ClearChildren(_widgets.RightScroll.Content);
            UiKit.CreateCompactInfoCard(_widgets.RightScroll.Content, _theme, _widgets.BodyFont, _theme.Critical,
                "<b>Could not collect venue data.</b>\nCheck BepInEx/LogOutput.log for details.");
            RebuildActiveLayout();
            return;
        }

        _lastUpdatedStamp = DateTime.Now.ToString("HH:mm:ss");
        var report = DeterministicAnalyzer.Analyze(snapshot);
        _currentSnapshot = snapshot;
        _currentReport = report;
        _cache.StoreDiagnostics(report);

        string renderKey = $"V|{snapshot.VenueId}|{report.SnapshotFingerprint}|{_theme.Name}";
        RenderVenueHeaderAndKpis(snapshot, report);

        if (forceRebuild || !string.Equals(_lastRenderedKey, renderKey, StringComparison.Ordinal))
        {
            _lastRenderedKey = renderKey;
            RenderVenueOverviewCards(snapshot, report);
            RenderVenueReviewCards(snapshot, report);
            RenderAiCachedState(report);
            RebuildActiveLayout();
        }
    }

    private void RenderVenueHeaderAndKpis(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;
        _widgets.VenueTitleText.text = $"{UiKit.Escape(s.VenueName)}  <size=14><color={_theme.AccentHex}>({_selectedIndex + 1}/{_venues.Count})</color></size>";
        _widgets.VenueSubtitleText.text = $"{UiKit.Escape(s.DistrictName)}  ·  Lv.{s.Level}  ·  Day {s.CurrentDay}  ·  Updated {_lastUpdatedStamp}";

        UiKit.SetKpiCard(_widgets.Kpi1, "Health Score", $"{r.OverallHealthScore}/100",
            $"{r.Findings.Count(f => f.Severity == FindingSeverity.Critical)} critical · {r.Findings.Count(f => f.Severity == FindingSeverity.Warning)} warn",
            r.OverallHealthScore / 100f, _theme.ColorForScore(r.OverallHealthScore), _theme);

        int starsFilled = Math.Clamp((int)Math.Round(s.AvgReviewScore), 0, 5);
        string starGlyph = new string('★', starsFilled) + new string('☆', 5 - starsFilled);
        UiKit.SetKpiCard(_widgets.Kpi2, "Rating", $"{s.AvgReviewScore:0.00}  <size=14>{starGlyph}</size>",
            $"{r.ReviewIssues.AnalyzedCount} recent ({r.ReviewIssues.PositiveCount}+ / {r.ReviewIssues.NegativeCount}-)",
            s.AvgReviewScore / 5f, _theme.ColorForScore((int)(s.AvgReviewScore * 20)), _theme);

        Color capColor = r.Capacity.Status switch
        {
            CapacityStatus.Overbooked => _theme.Critical,
            CapacityStatus.CanExpand => _theme.Good,
            CapacityStatus.Underutilized => _theme.Warning,
            _ => _theme.Accent
        };
        string capValue = r.Capacity.Status == CapacityStatus.CanExpand
            ? $"Expand {r.Capacity.CurrentSeats} -> {r.Capacity.RecommendedTargetSeats}"
            : r.Capacity.Status.ToString();
        UiKit.SetKpiCard(_widgets.Kpi3, "Capacity", capValue,
            $"{s.SeatsCount} seats · {s.TablesCount} tables · {s.Staff.TotalStaff} staff",
            r.Capacity.Status == CapacityStatus.Overbooked ? 0.25f : r.Capacity.Status == CapacityStatus.Underutilized ? 0.5f : 0.92f,
            capColor, _theme);

        UiKit.SetKpiCard(_widgets.Kpi4, "Price Advisor",
            s.PriceAdvisorActive ? $"Active ({s.PriceAdvisorTargetSatisfaction:0}%)" : "Fallback",
            $"{s.MenuItems.Count} menu items · Clean {s.CleanlinessScore * 100:0}%",
            s.PriceAdvisorActive ? 1f : 0.65f,
            s.PriceAdvisorActive ? _theme.Good : _theme.Warning, _theme);
    }

    private void RenderVenueOverviewCards(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;
        var left = _widgets.LeftScroll.Content;
        var right = _widgets.RightScroll.Content;
        UiKit.ClearChildren(left);
        UiKit.ClearChildren(right);

        // Left column: Pillar bars + quick environment/capacity stats
        UiKit.CreateSectionHeader(left, _theme, _widgets.TitleFont, "Pillar Scores");
        foreach (var p in r.Pillars)
        {
            UiKit.CreatePillarBarRow(left, _theme, _widgets.BodyFont, p.Label, p.Score, p.Summary);
        }

        UiKit.CreateSectionHeader(left, _theme, _widgets.TitleFont, "Operations & Comfort");
        UiKit.CreateMeterRow(left, _theme, _widgets.BodyFont, "Cleanliness", s.CleanlinessScore * 100f, 90f, 100f, "%");
        float comfortPct = s.AverageFurnitureComfort <= 1.5f ? s.AverageFurnitureComfort * 100f : s.AverageFurnitureComfort;
        UiKit.CreateMeterRow(left, _theme, _widgets.BodyFont, "Comfort", comfortPct, 85f, 100f, "%");
        UiKit.CreateCompactInfoCard(left, _theme, _widgets.BodyFont, _theme.Info,
            $"<b>Uncovered Seats:</b> {s.UncoveredSeatsCount}/{s.SeatsCount}\n" +
            $"<b>Decorations:</b> {s.DecorationsCount} placed  ·  {s.AvailableDecorationSpots} free spots\n" +
            $"<b>Staff:</b> {s.Staff.Cooks}C / {s.Staff.Servers}S / {s.Staff.Cleaners}CL / {s.Staff.Managers}M  ·  Hap {s.Staff.AverageHappiness:0}%\n" +
            $"<b>Storage:</b> Norm {s.StorageNormalUsed}/{s.StorageNormalCapacity}  ·  Fridge {s.StorageFridgeUsed}/{s.StorageFridgeCapacity}", 12f);

        // Right column: Prioritized finding cards + Menu pricing cards
        UiKit.CreateSectionHeader(right, _theme, _widgets.TitleFont, $"Prioritized Findings ({r.Findings.Count})");
        if (r.Findings.Count == 0)
        {
            UiKit.CreateCompactInfoCard(right, _theme, _widgets.BodyFont, _theme.Good,
                "<b>Everything looks balanced!</b>\nNo critical issues or urgent bottlenecks detected.");
        }
        else
        {
            foreach (var f in r.Findings)
            {
                UiKit.CreateFindingCard(right, _theme, _widgets.BodyFont, f.Severity, f.Title, f.Evidence, f.Recommendation);
            }
        }

        if (s.MenuItems.Count > 0)
        {
            UiKit.CreateSectionHeader(right, _theme, _widgets.TitleFont, $"Menu & Pricing ({s.MenuItems.Count})");
            foreach (var m in s.MenuItems)
            {
                bool aligned = m.SuggestedPrice <= 0 || m.CurrentPrice == m.SuggestedPrice;
                Color stripe = aligned ? _theme.Good : (m.CurrentPrice > m.SuggestedPrice ? _theme.Warning : _theme.Info);
                string priceLine = aligned
                    ? $"{m.CurrentPrice}c <color={_theme.GoodHex}>(aligned)</color>"
                    : $"{m.CurrentPrice}c -> <color={_theme.AccentHex}><b>{m.SuggestedPrice}c</b></color>";
                UiKit.CreateCompactInfoCard(right, _theme, _widgets.BodyFont, stripe,
                    $"<b>{UiKit.Escape(m.Name)}</b>  ·  {priceLine}  ·  Sat <b>{m.CurrentSatisfaction:0}%</b>  ·  <color={_theme.MutedHex}>{m.SupplyState}</color>", 12.5f);
            }
        }
    }

    private void RenderVenueReviewCards(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;
        var container = _widgets.SecondaryScroll.Content;
        UiKit.ClearChildren(container);

        var ri = r.ReviewIssues;
        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, "Root-Cause Summary");
        UiKit.CreateCompactInfoCard(container, _theme, _widgets.BodyFont, _theme.Accent,
            $"<b>Analyzed:</b> {ri.AnalyzedCount}  (<color={_theme.GoodHex}>{ri.PositiveCount}+</color> / <color={_theme.CriticalHex}>{ri.NegativeCount}-</color>)    " +
            $"<b>Untaken Orders:</b> {ri.OrdersNotTaken}    <b>Missing Food:</b> {ri.IncompleteDeliveries}    <b>Service:</b> {ri.ServiceQualityIssues}\n" +
            $"<b>Rain Hits:</b> {ri.RainDiscomfortCount}    <b>Snow Hits:</b> {ri.SnowDiscomfortCount}    <b>Uncovered:</b> {s.UncoveredSeatsCount}/{s.SeatsCount}    " +
            $"<b>Cleanliness:</b> {ri.CleanlinessIssues}    <b>Comfort:</b> {ri.FurnitureComfortIssues}" +
            (ri.MostMentionedProblemItems.Count > 0 ? $"\n<b>Most Criticized:</b> <color={_theme.WarningHex}>{UiKit.Escape(string.Join(", ", ri.MostMentionedProblemItems))}</color>" : ""), 12.5f);

        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Recent Reviews ({s.Reviews.Count})");
        if (s.Reviews.Count == 0)
        {
            UiKit.CreateCompactInfoCard(container, _theme, _widgets.BodyFont, _theme.Info, "No customer reviews recorded yet.");
        }
        else
        {
            foreach (var rev in s.Reviews.Take(35))
            {
                UiKit.CreateReviewCard(container, _theme, _widgets.BodyFont, rev);
            }
        }
    }

    private void RefreshCurrentGreenhouse(bool manual, bool forceRebuild)
    {
        if (_widgets == null) return;

        _greenhouses = _ghCollector.GetPlayerGreenhouses();
        if (_greenhouses.Count == 0)
        {
            _currentGhSnapshot = null;
            _currentGhReport = null;
            _lastRenderedKey = "EMPTY_GH";
            _widgets.VenueTitleText.text = "GREENHOUSE HELPER";
            _widgets.VenueSubtitleText.text = "No owned/rented greenhouses found yet. Acquire one and click Refresh.";
            UiKit.SetKpiCard(_widgets.Kpi1, "GH Health", "--", "No greenhouse", 0f, _theme.TextMuted, _theme);
            UiKit.SetKpiCard(_widgets.Kpi2, "Farming", "--", "Lv.--", 0f, _theme.TextMuted, _theme);
            UiKit.SetKpiCard(_widgets.Kpi3, "Expansion", "--", "0 modules", 0f, _theme.TextMuted, _theme);
            UiKit.SetKpiCard(_widgets.Kpi4, "Venue Demand", "--", "0 crops", 0f, _theme.TextMuted, _theme);
            UiKit.ClearChildren(_widgets.LeftScroll.Content);
            UiKit.ClearChildren(_widgets.RightScroll.Content);
            UiKit.ClearChildren(_widgets.SecondaryScroll.Content);
            UiKit.CreateCompactInfoCard(_widgets.RightScroll.Content, _theme, _widgets.BodyFont, _theme.GreenhouseAccent,
                "<b>No player greenhouses detected.</b>\nOnce you own or rent a greenhouse, click <b>Refresh</b> for crop, module, environment, and expansion guidance.");
            UpdateAiHeader();
            RebuildActiveLayout();
            return;
        }

        if (_selectedGhIndex < 0 || _selectedGhIndex >= _greenhouses.Count) _selectedGhIndex = 0;
        var gh = _greenhouses[_selectedGhIndex];

        var snapshot = _ghCollector.Collect(gh, logSummary: manual);
        if (snapshot == null)
        {
            UiKit.ClearChildren(_widgets.RightScroll.Content);
            UiKit.CreateCompactInfoCard(_widgets.RightScroll.Content, _theme, _widgets.BodyFont, _theme.Critical,
                "<b>Could not collect greenhouse data.</b>\nCheck BepInEx/LogOutput.log for details.");
            RebuildActiveLayout();
            return;
        }

        _lastUpdatedStamp = DateTime.Now.ToString("HH:mm:ss");
        var report = GreenhouseAnalyzer.Analyze(snapshot);
        _currentGhSnapshot = snapshot;
        _currentGhReport = report;

        string renderKey = $"G|{snapshot.GreenhouseId}|{report.SnapshotFingerprint}|{_theme.Name}";
        RenderGreenhouseHeaderAndKpis(snapshot, report);

        if (forceRebuild || !string.Equals(_lastRenderedKey, renderKey, StringComparison.Ordinal))
        {
            _lastRenderedKey = renderKey;
            RenderGreenhouseOverviewCards(snapshot, report);
            RenderGreenhouseModulesAndCropsCards(snapshot, report);
            RenderGreenhouseAiCachedState(report);
            RebuildActiveLayout();
        }
    }

    private void RenderGreenhouseHeaderAndKpis(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        _widgets.VenueTitleText.text = $"{UiKit.Escape(s.GreenhouseName)}  <size=14><color={UiKit.ToHex(_theme.GreenhouseAccent)}>({_selectedGhIndex + 1}/{_greenhouses.Count})</color></size>";
        _widgets.VenueSubtitleText.text = $"Farming Lv.{s.FarmingLevel}  ·  Day {s.CurrentDay}  ·  GH {s.OwnedGreenhousesCount}/{s.TotalGreenhousesInGame}  ·  Updated {_lastUpdatedStamp}";

        UiKit.SetKpiCard(_widgets.Kpi1, "GH Health", $"{r.OverallHealthScore}/100",
            $"{r.Findings.Count(f => f.Severity == FindingSeverity.Critical)} critical · {r.Findings.Count(f => f.Severity == FindingSeverity.Warning)} warn",
            r.OverallHealthScore / 100f, _theme.ColorForScore(r.OverallHealthScore), _theme);

        int activeMods = s.Modules.Count(m => m.IsPlanted);
        float activeRatio = s.Modules.Count > 0 ? activeMods / (float)s.Modules.Count : 0f;
        UiKit.SetKpiCard(_widgets.Kpi2, "Modules", $"{activeMods}/{s.Modules.Count}",
            $"{s.Modules.Count(m => m.ReadyForHarvest)} ready · Farming Lv.{s.FarmingLevel}",
            activeRatio, _theme.GreenhouseAccent, _theme);

        Color expColor = r.Expansion.Status switch
        {
            GreenhouseExpansionStatus.OptimizeFirst => _theme.Warning,
            GreenhouseExpansionStatus.ExpandStorage => _theme.Warning,
            GreenhouseExpansionStatus.AddModules => _theme.Good,
            GreenhouseExpansionStatus.AcquireNewGreenhouse => _theme.Accent,
            _ => _theme.Info
        };
        string expVal = r.Expansion.Status == GreenhouseExpansionStatus.AddModules
            ? $"Add ({r.Expansion.CurrentModules} -> {r.Expansion.RecommendedTargetModules})"
            : r.Expansion.Status.ToString();
        UiKit.SetKpiCard(_widgets.Kpi3, "Expansion", expVal,
            $"{s.Upgrades.Count(u => u.IsOwned)}/{s.Upgrades.Count} upgrades · Compost {(s.HasCompost ? "ON" : "OFF")}",
            r.Expansion.Status == GreenhouseExpansionStatus.OptimizeFirst ? 0.45f : 0.9f, expColor, _theme);

        int covered = s.VenueCropDemands.Count(d => d.CurrentlyGrowingCount > 0);
        int totalDem = s.VenueCropDemands.Count;
        float demRatio = totalDem > 0 ? covered / (float)totalDem : 1f;
        UiKit.SetKpiCard(_widgets.Kpi4, "Venue Crops", totalDem > 0 ? $"{covered}/{totalDem}" : "None",
            totalDem > 0 ? "growing for active menus" : "no plant dishes active",
            demRatio, _theme.ColorForScore((int)(demRatio * 100)), _theme);
    }

    private void RenderGreenhouseOverviewCards(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        var left = _widgets.LeftScroll.Content;
        var right = _widgets.RightScroll.Content;
        UiKit.ClearChildren(left);
        UiKit.ClearChildren(right);

        UiKit.CreateSectionHeader(left, _theme, _widgets.TitleFont, "Pillar Scores");
        foreach (var p in r.Pillars)
        {
            UiKit.CreatePillarBarRow(left, _theme, _widgets.BodyFont, p.Label, p.Score, p.Summary);
        }

        UiKit.CreateSectionHeader(left, _theme, _widgets.TitleFont, "Environment Targets");
        var env = r.EnvironmentTarget;
        UiKit.CreateMeterRow(left, _theme, _widgets.BodyFont, "Temperature", env.CurrentTemp, env.TargetTemp, 40f, "°");
        UiKit.CreateMeterRow(left, _theme, _widgets.BodyFont, "Humidity", env.CurrentHumidity, env.TargetHumidity, 100f, "%");
        UiKit.CreateMeterRow(left, _theme, _widgets.BodyFont, "Brightness", env.CurrentBrightness, env.TargetBrightness, 100f, "%");
        UiKit.CreateCompactInfoCard(left, _theme, _widgets.BodyFont, _theme.GreenhouseAccent,
            $"<color={_theme.SecondaryHex}>{UiKit.Escape(env.Rationale)}</color>\n" +
            $"<b>Compost:</b> {(s.HasCompost ? $"Active (+{s.CompostSpeedBonus * 100:0}%)" : "Inactive")} ({s.CompostingMachinesCount} machine(s))\n" +
            $"<b>Storage:</b> Norm {s.StorageNormalUsed}/{s.StorageNormalCapacity}  ·  Fridge {s.StorageFridgeUsed}/{s.StorageFridgeCapacity}", 11.5f);

        // Right column: What to Plant + Findings
        if (r.PlantingRecommendations.Count > 0)
        {
            UiKit.CreateSectionHeader(right, _theme, _widgets.TitleFont, "What to Plant Now");
            foreach (var rec in r.PlantingRecommendations.Take(6))
            {
                Color stripe = rec.Priority == "High" ? _theme.Critical : rec.Priority == "Medium" ? _theme.Warning : _theme.Info;
                string modTag = !string.IsNullOrWhiteSpace(rec.CompatibleInstalledModule)
                    ? $"<color={_theme.GoodHex}>[Fits: {UiKit.Escape(rec.CompatibleInstalledModule)}]</color>"
                    : rec.RequiresHigherFarmingLevel
                        ? $"<color={_theme.MutedHex}>[Needs {UiKit.Escape(rec.RequiredModuleToBuy)} Lv.{rec.RequiredFarmingLevel}]</color>"
                        : !string.IsNullOrWhiteSpace(rec.RequiredModuleToBuy)
                            ? $"<color={_theme.WarningHex}>[Buy: {UiKit.Escape(rec.RequiredModuleToBuy)}]</color>"
                            : "";
                UiKit.CreateCompactInfoCard(right, _theme, _widgets.BodyFont, stripe,
                    $"<color={UiKit.ToHex(stripe)}><b>[{rec.Priority.ToUpperInvariant()}]</b></color>  <b>{UiKit.Escape(rec.CropName)}</b>  {modTag}\n" +
                    $"<color={_theme.SecondaryHex}>{UiKit.Escape(rec.Reason)}</color>", 12.5f);
            }
        }

        UiKit.CreateSectionHeader(right, _theme, _widgets.TitleFont, $"Findings & Progression ({r.Findings.Count})");
        foreach (var f in r.Findings)
        {
            UiKit.CreateFindingCard(right, _theme, _widgets.BodyFont, f.Severity, f.Title, f.Evidence, f.Recommendation);
        }
    }

    private void RenderGreenhouseModulesAndCropsCards(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        var container = _widgets.SecondaryScroll.Content;
        UiKit.ClearChildren(container);

        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Active Venue Crop Demand ({s.VenueCropDemands.Count})");
        if (s.VenueCropDemands.Count == 0)
        {
            UiKit.CreateCompactInfoCard(container, _theme, _widgets.BodyFont, _theme.Info, "No plant-based ingredients found on active venue menus.");
        }
        else
        {
            foreach (var d in s.VenueCropDemands)
            {
                Color stripe = d.CurrentlyGrowingCount > 0 ? _theme.Good : d.IsLowStockInAnyVenue ? _theme.Critical : _theme.Warning;
                string badge = d.CurrentlyGrowingCount > 0
                    ? $"GROWING ({d.CurrentlyGrowingCount})"
                    : d.IsLowStockInAnyVenue ? "LOW STOCK" : "MISSING";
                UiKit.CreateCompactInfoCard(container, _theme, _widgets.BodyFont, stripe,
                    $"<color={UiKit.ToHex(stripe)}><b>[{badge}]</b></color>  <b>{UiKit.Escape(d.CropName)}</b>  ·  {d.UsedInDishesCount} dish(es) in {d.UsedInVenuesCount} venue(s)  ·  GH stock: {d.StockInGreenhouse}", 12.5f);
            }
        }

        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Installed Modules ({s.Modules.Count})");
        if (s.Modules.Count == 0)
        {
            UiKit.CreateCompactInfoCard(container, _theme, _widgets.BodyFont, _theme.Warning, "No modules placed yet.");
        }
        else
        {
            foreach (var m in s.Modules)
            {
                UiKit.CreateModuleCard(container, _theme, _widgets.BodyFont, m);
            }
        }

        if (s.Upgrades.Count > 0)
        {
            UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Greenhouse Upgrades ({s.Upgrades.Count(u => u.IsOwned)}/{s.Upgrades.Count})");
            foreach (var u in s.Upgrades)
            {
                Color stripe = u.IsOwned ? _theme.Good : u.IsUnlocked ? _theme.Warning : _theme.TextMuted;
                string badge = u.IsOwned ? "OWNED" : u.IsUnlocked ? $"~{u.BuyPrice}c" : $"LV.{u.RequiredFarmingLevel}";
                UiKit.CreateCompactInfoCard(container, _theme, _widgets.BodyFont, stripe,
                    $"<color={UiKit.ToHex(stripe)}><b>[{badge}]</b></color>  <b>{UiKit.Escape(u.Name)}</b>  <color={_theme.MutedHex}>(Yield +{u.YieldBonus * 100:0}%, Speed +{u.GrowthSpeedBonus * 100:0}%)</color>", 12.5f);
            }
        }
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
            _widgets.RightScroll.Scroll.verticalNormalizedPosition = _pendingOverviewScroll;
            _widgets.SecondaryScroll.Scroll.verticalNormalizedPosition = _pendingReviewsScroll;
            _widgets.AiScroll.Scroll.verticalNormalizedPosition = _pendingAiScroll;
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
                _pendingOverviewScroll = _widgets.RightScroll.Scroll.verticalNormalizedPosition;
                _pendingReviewsScroll = _widgets.SecondaryScroll.Scroll.verticalNormalizedPosition;
                _pendingAiScroll = _widgets.AiScroll.Scroll.verticalNormalizedPosition;
                _panelOffsetX = _widgets.WindowRoot.anchoredPosition.x;
                _panelOffsetY = _widgets.WindowRoot.anchoredPosition.y;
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
            AiScroll = _pendingAiScroll,
            ThemeName = _theme.Name,
            PanelOffsetX = _panelOffsetX,
            PanelOffsetY = _panelOffsetY
        });
    }

    private void RebuildActiveLayout()
    {
        if (_widgets == null) return;
        try
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.LeftScroll.Content);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.RightScroll.Content);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.SecondaryScroll.Content);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.AiScroll.Content);
        }
        catch { }
    }

    private void CycleAiProvider()
    {
        var values = (AiProviderPreset[])Enum.GetValues(typeof(AiProviderPreset));
        int idx = Array.IndexOf(values, _config.ProviderPreset.Value);
        _config.CyclePreset(values[(idx + 1) % values.Length]);
        UpdateAiHeader();
    }

    private void UpdateAiHeader()
    {
        if (_widgets == null) return;
        string extra = _config.ProviderPreset.Value == AiProviderPreset.Ollama
            ? $"keep_alive={_config.OllamaKeepAlive.Value}  ·  stream=on"
            : $"lang={_config.ReportLanguage.Value}  ·  stream=on";

        _widgets.AiProviderInfoText.text = $"Provider: {_config.ProviderPreset.Value}  ·  Model: {_config.Model.Value}  ·  {extra}";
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
                "The offline dashboard in <b>Overview</b> and <b>Reviews</b> is ready immediately.\n\n" +
                "Click <b>Analyze with AI</b> to synthesize customer reviews, capacity/expansion (X -> Y), weather cover, " +
                "decorations, menu/PriceAdvisor gaps, and level upgrades into a prioritized action plan.\n\n" +
                $"<color={_theme.MutedHex}>Tip: With local Ollama while gaming, keep_alive=0 unloads the model from VRAM right after replying.</color>";
            return;
        }

        bool stale = _cache.IsAiStale(report.VenueId, report.SnapshotFingerprint);
        if (cached.AiResult.Success)
        {
            string status = stale
                ? $"<color={_theme.WarningHex}>Cached (Outdated — venue changed since Day {cached.GameDay})</color>"
                : $"<color={_theme.GoodHex}>Cached (Up to date — {cached.AiResult.Provider}/{cached.AiResult.Model}, {cached.AiResult.ElapsedMilliseconds / 1000.0:0.0}s)</color>";
            _widgets.AiCacheStatusText.text = status;
            _widgets.AiOutputText.text = FormatAiText(cached.AiResult.Content);
        }
        else
        {
            _widgets.AiCacheStatusText.text = $"<color={_theme.CriticalHex}>Last AI request failed</color>";
            _widgets.AiOutputText.text = $"<color={_theme.CriticalHex}>{UiKit.Escape(cached.AiResult.ErrorMessage)}</color>";
        }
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
                ? $"<color={_theme.WarningHex}>Cached (Outdated — greenhouse changed since Day {cached.GameDay})</color>"
                : $"<color={_theme.GoodHex}>Cached (Up to date — {cached.Result.Provider}/{cached.Result.Model}, {cached.Result.ElapsedMilliseconds / 1000.0:0.0}s)</color>";
            _widgets.AiCacheStatusText.text = status;
            _widgets.AiOutputText.text = FormatAiText(cached.Result.Content);
        }
        else
        {
            _widgets.AiCacheStatusText.text = $"<color={_theme.CriticalHex}>Last AI request failed</color>";
            _widgets.AiOutputText.text = $"<color={_theme.CriticalHex}>{UiKit.Escape(cached.Result.ErrorMessage)}</color>";
        }
    }

    private void StartAiRequest(
        AiProviderConfig providerCfg,
        BuiltPrompt prompt,
        bool isGreenhouse,
        string targetId,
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
                _log.LogInfo($"AI analysis succeeded ({result.Provider}/{result.Model}) in {result.ElapsedMilliseconds / 1000.0:0.0}s ({result.Content.Length} chars).");
            else
                _log.LogWarning($"AI analysis failed ({result.Provider}/{result.Model}) after {result.ElapsedMilliseconds / 1000.0:0.0}s: {AiProviderConfig.SanitizeSecret(result.ErrorMessage, providerCfg.ApiKey)}");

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

        _widgets.AiCacheStatusText.text = _aiStage switch
        {
            AiRequestStage.Streaming => $"<color={_theme.GoodHex}>[{spin}] Streaming {_aiTargetLabel} — {_aiChunks} chunk(s), {_aiChars} chars [{elapsedSec}s]</color>",
            AiRequestStage.WaitingForFirstToken => $"<color={_theme.AccentHex}>[{spin}] Waiting for first token from {_aiTargetLabel} [{elapsedSec}s] (loading model / prompt eval...)</color>",
            _ => $"<color={_theme.AccentHex}>[{spin}] {UiKit.Escape(_aiStatusText)} [{elapsedSec}s]</color>"
        };

        if (_aiOutputDirty)
        {
            _aiOutputDirty = false;
            _widgets.AiOutputText.text = !string.IsNullOrEmpty(_aiPartialText)
                ? FormatAiText(_aiPartialText) + $"\n<color={_theme.AccentHex}>...</color>"
                : $"<b><color={_theme.AccentHex}>Status:</color></b> {UiKit.Escape(_aiStatusText)}\n" +
                  $"<color={_theme.MutedHex}>Elapsed: {elapsedSec}s  ·  Idle timeout resets on every streamed chunk.\n" +
                  "You can click Cancel at any time or browse Overview/Reviews while waiting.</color>";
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
            if (_currentGhSnapshot == null || _currentGhReport == null) return;
            var cfg = _config.ToAiProviderConfig();
            var ghReport = _currentGhReport;
            var ghPrompt = GreenhousePromptBuilder.Build(_currentGhSnapshot, ghReport, cfg.ReportLanguage);
            StartAiRequest(cfg, ghPrompt, isGreenhouse: true, ghReport.GreenhouseId, result =>
            {
                _ghAiCache[ghReport.GreenhouseId] = new CachedGreenhouseAi(ghReport.SnapshotFingerprint, ghReport.GameDay, result);
                if (_greenhouseMode && _currentGhReport != null && string.Equals(_currentGhReport.GreenhouseId, ghReport.GreenhouseId, StringComparison.OrdinalIgnoreCase))
                {
                    RenderGreenhouseAiCachedState(_currentGhReport);
                    RebuildActiveLayout();
                }
            });
            return;
        }

        if (_currentSnapshot == null || _currentReport == null) return;
        var providerCfg = _config.ToAiProviderConfig();
        var report = _currentReport;
        var prompt = PromptBuilder.Build(_currentSnapshot, report, providerCfg.ReportLanguage, providerCfg.MaxReviewsInPrompt);
        StartAiRequest(providerCfg, prompt, isGreenhouse: false, report.VenueId, result =>
        {
            _cache.StoreAiResult(report, result);
            if (!_greenhouseMode && _currentReport != null && string.Equals(_currentReport.VenueId, report.VenueId, StringComparison.OrdinalIgnoreCase))
            {
                RenderAiCachedState(_currentReport);
                RebuildActiveLayout();
            }
        });
    }

    private string FormatAiText(string raw)
    {
        string safe = UiKit.Escape(raw);
        var lines = safe.Split('\n');
        var sb = new StringBuilder(safe.Length + 64);
        string accentHex = _greenhouseMode ? UiKit.ToHex(_theme.GreenhouseAccent) : _theme.AccentHex;

        foreach (var line in lines)
        {
            string trimmed = line.TrimEnd();
            if (trimmed.StartsWith("### "))
                sb.AppendLine($"<b><color={accentHex}>{trimmed[4..]}</color></b>");
            else if (trimmed.StartsWith("## "))
                sb.AppendLine($"<size=17><b><color={accentHex}>{trimmed[3..]}</color></b></size>");
            else if (trimmed.StartsWith("# "))
                sb.AppendLine($"<size=19><b><color={accentHex}>{trimmed[2..]}</color></b></size>");
            else
                sb.AppendLine(System.Text.RegularExpressions.Regex.Replace(trimmed, @"\*\*(.+?)\*\*", "<b>$1</b>"));
        }
        return sb.ToString();
    }
}
