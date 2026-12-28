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

    private AnalystTheme _theme = AnalystTheme.Obsidian;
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
        _widgets.HintText.text = $"{_config.ToggleKey.Value} / Esc  ·  1-3";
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
            HandleMouseWheelScroll();
            HandleKeyboardNavigation();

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

    private void HandleMouseWheelScroll()
    {
        if (_widgets == null) return;

        try
        {
            var mouse = Mouse.current;
            if (mouse == null) return;

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) < 0.01f) return;

            Vector2 mousePos = mouse.position.ReadValue();
            ScrollViewWidgets? target = ResolveHoveredScrollView(mousePos);
            if (target == null) return;

            float mag = Mathf.Abs(scrollY) >= 10f ? Mathf.Abs(scrollY) / 120f : Mathf.Abs(scrollY);
            float step = Mathf.Sign(scrollY) * Mathf.Clamp(mag, 0.25f, 3f);
            ScrollByPixels(target, -step * 90f);
        }
        catch { }
    }

    private void HandleKeyboardNavigation()
    {
        if (_widgets == null) return;

        try
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key?.wasPressedThisFrame == true) SelectTab(0);
            else if (kb.digit2Key?.wasPressedThisFrame == true) SelectTab(1);
            else if (kb.digit3Key?.wasPressedThisFrame == true) SelectTab(2);
            else if (kb.leftBracketKey?.wasPressedThisFrame == true) SwitchEntity(-1);
            else if (kb.rightBracketKey?.wasPressedThisFrame == true) SwitchEntity(1);
            else if (kb.downArrowKey?.wasPressedThisFrame == true) ScrollByPixels(ResolveKeyboardScrollTarget(), 70f);
            else if (kb.upArrowKey?.wasPressedThisFrame == true) ScrollByPixels(ResolveKeyboardScrollTarget(), -70f);
            else if (kb.pageDownKey?.wasPressedThisFrame == true) ScrollByPixels(ResolveKeyboardScrollTarget(), 280f);
            else if (kb.pageUpKey?.wasPressedThisFrame == true) ScrollByPixels(ResolveKeyboardScrollTarget(), -280f);
        }
        catch { }
    }

    private ScrollViewWidgets? ResolveHoveredScrollView(Vector2 mousePos)
    {
        if (_widgets == null) return null;

        if (_activeTab == 0)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(_widgets.MainScroll.Viewport, mousePos, null))
                return _widgets.MainScroll;
            if (RectTransformUtility.RectangleContainsScreenPoint(_widgets.SideScroll.Viewport, mousePos, null))
                return _widgets.SideScroll;
            return null;
        }

        if (_activeTab == 1)
            return RectTransformUtility.RectangleContainsScreenPoint(_widgets.SecondaryScroll.Viewport, mousePos, null)
                ? _widgets.SecondaryScroll
                : null;

        return RectTransformUtility.RectangleContainsScreenPoint(_widgets.AiScroll.Viewport, mousePos, null)
            ? _widgets.AiScroll
            : null;
    }

    private ScrollViewWidgets ResolveKeyboardScrollTarget()
    {
        if (_widgets == null) throw new InvalidOperationException("Widgets not initialized.");

        try
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                var hovered = ResolveHoveredScrollView(mouse.position.ReadValue());
                if (hovered != null) return hovered;
            }
        }
        catch { }

        return _activeTab switch
        {
            1 => _widgets.SecondaryScroll,
            2 => _widgets.AiScroll,
            _ => _widgets.MainScroll
        };
    }

    private static void ScrollByPixels(ScrollViewWidgets sw, float deltaY)
    {
        float contentH = sw.Content.rect.height;
        float viewportH = sw.Viewport.rect.height;
        float maxY = Mathf.Max(0f, contentH - viewportH);
        if (maxY <= 1f)
        {
            ResetScrollToTop(sw);
            return;
        }

        sw.Scroll.StopMovement();
        Vector2 pos = sw.Content.anchoredPosition;
        float newY = Mathf.Clamp(pos.y + deltaY, 0f, maxY);
        sw.Content.anchoredPosition = new Vector2(pos.x, newY);
        sw.Scroll.verticalNormalizedPosition = Mathf.Clamp01(1f - newY / maxY);
    }

    private static void ResetScrollToTop(ScrollViewWidgets sw)
    {
        try
        {
            sw.Scroll.StopMovement();
            Vector2 pos = sw.Content.anchoredPosition;
            sw.Content.anchoredPosition = new Vector2(pos.x, 0f);
            sw.Scroll.verticalNormalizedPosition = 1f;
        }
        catch { }
    }

    private void ResetAllScrollsToTop()
    {
        if (_widgets == null) return;
        ResetScrollToTop(_widgets.MainScroll);
        ResetScrollToTop(_widgets.SideScroll);
        ResetScrollToTop(_widgets.SecondaryScroll);
        ResetScrollToTop(_widgets.AiScroll);
    }

    private static float ReadSafeScroll(ScrollViewWidgets sw, float fallback)
    {
        try
        {
            float contentH = sw.Content.rect.height;
            float viewportH = sw.Viewport.rect.height;
            if (contentH > viewportH + 2f)
                return Mathf.Clamp01(sw.Scroll.verticalNormalizedPosition);
            return 1f;
        }
        catch
        {
            return fallback;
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
        ResetAllScrollsToTop();
        PersistUiState();
    }

    private void SwitchEntity(int delta)
    {
        if (_greenhouseMode)
        {
            if (_greenhouses.Count == 0) return;
            _selectedGhIndex = (_selectedGhIndex + delta + _greenhouses.Count) % _greenhouses.Count;
            RefreshCurrentGreenhouse(manual: true, forceRebuild: true);
            ResetAllScrollsToTop();
            PersistUiState();
            return;
        }

        if (_venues.Count == 0) return;
        _selectedIndex = (_selectedIndex + delta + _venues.Count) % _venues.Count;
        RefreshCurrentVenue(manual: true, forceRebuild: true);
        ResetAllScrollsToTop();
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
            _widgets.VenueSubtitleText.text = "No owned or rented venues detected.";
            UiKit.SetVerdictBanner(
                _widgets.VerdictBanner, _theme,
                "--", _theme.TextMuted, "HEALTH",
                "No player venues detected yet",
                "Load a save where you own or rent at least one venue, then click Refresh.",
                ("Rating", "--", _theme.TextMuted, "0 reviews"),
                ("Capacity", "--", _theme.TextMuted, "0 seats"),
                ("Price Advisor", "Idle", _theme.TextMuted, "Waiting"));

            UiKit.ClearChildren(_widgets.MainScroll.Content);
            UiKit.ClearChildren(_widgets.SideScroll.Content);
            UiKit.ClearChildren(_widgets.SecondaryScroll.Content);
            UiKit.CreateMessageBlock(_widgets.MainScroll.Content, _theme, _widgets.BodyFont, _theme.Info,
                "EMPTY", "No player venues found",
                "Load a save with at least one owned or rented venue and click Refresh to generate diagnostics.");
            UpdateAiHeader();
            RebuildActiveLayout();
            return;
        }

        if (_selectedIndex < 0 || _selectedIndex >= _venues.Count) _selectedIndex = 0;
        var venue = _venues[_selectedIndex];

        var snapshot = _collector.Collect(venue, logSummary: manual, invalidatePriceAdvisorCache: manual);
        if (snapshot == null)
        {
            UiKit.ClearChildren(_widgets.MainScroll.Content);
            UiKit.CreateMessageBlock(_widgets.MainScroll.Content, _theme, _widgets.BodyFont, _theme.Critical,
                "ERROR", "Could not collect venue data",
                "An error occurred while reading game state. Check BepInEx/LogOutput.log for details and click Refresh.");
            RebuildActiveLayout();
            return;
        }

        _lastUpdatedStamp = DateTime.Now.ToString("HH:mm:ss");
        var report = DeterministicAnalyzer.Analyze(snapshot);
        _currentSnapshot = snapshot;
        _currentReport = report;
        _cache.StoreDiagnostics(report);

        string renderKey = $"V|{snapshot.VenueId}|{report.SnapshotFingerprint}|{_theme.Name}";
        RenderVenueHeaderAndBanner(snapshot, report);

        if (forceRebuild || !string.Equals(_lastRenderedKey, renderKey, StringComparison.Ordinal))
        {
            _lastRenderedKey = renderKey;
            RenderVenueOverview(snapshot, report);
            RenderVenueReviews(snapshot, report);
            RenderAiCachedState(report);
            RebuildActiveLayout();
        }
    }

    private void RenderVenueHeaderAndBanner(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;
        _widgets.VenueTitleText.text = $"{UiKit.Escape(s.VenueName)}  <size=14><color={_theme.AccentHex}>({_selectedIndex + 1}/{_venues.Count})</color></size>";
        _widgets.VenueSubtitleText.text = $"{UiKit.Escape(s.DistrictName)}  ·  Lv.{s.Level}  ·  Day {s.CurrentDay}  ·  Updated {_lastUpdatedStamp}";

        int critCount = r.Findings.Count(f => f.Severity == FindingSeverity.Critical);
        int warnCount = r.Findings.Count(f => f.Severity == FindingSeverity.Warning);

        string capLabel = FormatCapacityStatus(r.Capacity);
        Color capColor = r.Capacity.Status switch
        {
            CapacityStatus.Overbooked => _theme.Critical,
            CapacityStatus.CanExpand => _theme.Good,
            CapacityStatus.Underutilized => _theme.Warning,
            _ => _theme.TextPrimary
        };

        string verdictTitle = critCount > 0
            ? $"{critCount} critical issue(s) need attention"
            : r.Capacity.Status == CapacityStatus.CanExpand
                ? $"Ready to expand: {r.Capacity.CurrentSeats} -> {r.Capacity.RecommendedTargetSeats} seats"
                : r.Capacity.Status == CapacityStatus.Overbooked
                    ? "Venue is overbooked"
                    : warnCount > 0
                        ? $"{warnCount} warning(s) to tune"
                        : "Venue is running smoothly";

        string verdictSub = $"{capLabel}  ·  {s.SeatsCount} seats, {s.TablesCount} tables, {s.Staff.TotalStaff} staff  ·  {critCount} critical, {warnCount} warnings";

        UiKit.SetVerdictBanner(
            _widgets.VerdictBanner, _theme,
            $"{r.OverallHealthScore}",
            _theme.ColorForScore(r.OverallHealthScore),
            "HEALTH",
            verdictTitle,
            verdictSub,
            ("Rating", $"{s.AvgReviewScore:0.00} / 5", _theme.ColorForScore((int)(s.AvgReviewScore * 20)),
                $"{r.ReviewIssues.AnalyzedCount} reviews ({r.ReviewIssues.PositiveCount}+ / {r.ReviewIssues.NegativeCount}-)"),
            ("Price Advisor", s.PriceAdvisorActive ? $"Active ({s.PriceAdvisorTargetSatisfaction:0}%)" : "Fallback",
                s.PriceAdvisorActive ? _theme.Good : _theme.Warning,
                $"{s.MenuItems.Count} menu item(s)"),
            ("Capacity", capLabel, capColor,
                $"Clean {s.CleanlinessScore * 100:0}% · Comfort {(s.AverageFurnitureComfort <= 1.5f ? s.AverageFurnitureComfort * 100f : s.AverageFurnitureComfort):0}%"));
    }

    private void RenderVenueOverview(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;
        var main = _widgets.MainScroll.Content;
        var side = _widgets.SideScroll.Content;
        UiKit.ClearChildren(main);
        UiKit.ClearChildren(side);

        // Main left column (63%): Prioritized Findings + aligned Menu & Pricing table
        UiKit.CreateSectionHeader(main, _theme, _widgets.TitleFont, $"Prioritized Findings ({r.Findings.Count})", "Action Queue");
        if (r.Findings.Count == 0)
        {
            UiKit.CreateMessageBlock(main, _theme, _widgets.BodyFont, _theme.Good,
                "CLEAR", "Everything looks balanced",
                "No critical issues or urgent bottlenecks detected in customer reviews, seating, comfort, or stock.");
        }
        else
        {
            foreach (var f in r.Findings)
            {
                UiKit.CreateFindingRow(main, _theme, _widgets.BodyFont, f.Severity, f.Title, f.Evidence, f.Recommendation);
            }
        }

        if (s.MenuItems.Count > 0)
        {
            UiKit.CreateSectionHeader(main, _theme, _widgets.TitleFont, $"Menu & Pricing ({s.MenuItems.Count})");
            UiKit.CreateTableHeader(main, _theme, _widgets.BodyFont,
                new TableColumnSpec("Dish", 160f, true, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Price", 118f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Sat", 62f, false, TMPro.TextAlignmentOptions.MidlineRight),
                new TableColumnSpec("Supply", 132f, false, TMPro.TextAlignmentOptions.MidlineRight));

            for (int i = 0; i < s.MenuItems.Count; i++)
            {
                var m = s.MenuItems[i];
                bool aligned = m.SuggestedPrice <= 0 || m.CurrentPrice == m.SuggestedPrice;
                string priceCell = aligned
                    ? $"{m.CurrentPrice}c <color={_theme.GoodHex}>(aligned)</color>"
                    : $"{m.CurrentPrice}c -> <color={_theme.AccentHex}><b>{m.SuggestedPrice}c</b></color>";
                Color supplyColor = string.Equals(m.SupplyState, "Nominal", StringComparison.OrdinalIgnoreCase)
                    ? _theme.TextMuted
                    : _theme.Warning;

                UiKit.CreateTableRow(main, _theme, _widgets.BodyFont, i % 2 == 1,
                    new TableColumnSpec($"<b>{UiKit.Escape(m.Name)}</b>", 160f, true, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec(priceCell, 118f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"<b>{m.CurrentSatisfaction:0}%</b>", 62f, false, TMPro.TextAlignmentOptions.MidlineRight),
                    new TableColumnSpec($"<color={UiKit.ToHex(supplyColor)}>{UiKit.Escape(m.SupplyState)}</color>", 132f, false, TMPro.TextAlignmentOptions.MidlineRight));
            }
        }

        // Side right column (37%): Pillar Scores + Operations & Comfort
        UiKit.CreateSectionHeader(side, _theme, _widgets.TitleFont, "Pillar Scores");
        foreach (var p in r.Pillars)
        {
            UiKit.CreatePillarRow(side, _theme, _widgets.BodyFont, p.Label, p.Score, p.Summary);
        }

        UiKit.CreateSectionHeader(side, _theme, _widgets.TitleFont, "Operations & Comfort");
        UiKit.CreateMeterRow(side, _theme, _widgets.BodyFont, "Cleanliness", s.CleanlinessScore * 100f, 90f, 100f, "%");
        float comfortPct = s.AverageFurnitureComfort <= 1.5f ? s.AverageFurnitureComfort * 100f : s.AverageFurnitureComfort;
        UiKit.CreateMeterRow(side, _theme, _widgets.BodyFont, "Comfort", comfortPct, 85f, 100f, "%");
        UiKit.CreateKeyValueBlock(side, _theme, _widgets.BodyFont,
            ("Uncovered Seats", $"{s.UncoveredSeatsCount}/{s.SeatsCount}"),
            ("Decorations", $"{s.DecorationsCount} placed  ·  {s.AvailableDecorationSpots} free spot(s)"),
            ("Staff", $"{s.Staff.Cooks}C / {s.Staff.Servers}S / {s.Staff.Cleaners}CL / {s.Staff.Managers}M  ·  Hap {s.Staff.AverageHappiness:0}%"),
            ("Storage", $"Norm {s.StorageNormalUsed}/{s.StorageNormalCapacity}  ·  Fridge {s.StorageFridgeUsed}/{s.StorageFridgeCapacity}"));
    }

    private void RenderVenueReviews(VenueSnapshot s, DiagnosticsReport r)
    {
        if (_widgets == null) return;
        var container = _widgets.SecondaryScroll.Content;
        UiKit.ClearChildren(container);

        var ri = r.ReviewIssues;
        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, "Root-Cause Summary");

        var summaryPairs = new List<(string Key, string Value)>
        {
            ("Analyzed", $"{ri.AnalyzedCount}  (<color={_theme.GoodHex}>{ri.PositiveCount}+</color> / <color={_theme.CriticalHex}>{ri.NegativeCount}-</color>)    Untaken Orders: {ri.OrdersNotTaken}    Missing Food: {ri.IncompleteDeliveries}    Service: {ri.ServiceQualityIssues}"),
            ("Environment", $"Rain Hits: {ri.RainDiscomfortCount}    Snow Hits: {ri.SnowDiscomfortCount}    Uncovered: {s.UncoveredSeatsCount}/{s.SeatsCount}    Cleanliness: {ri.CleanlinessIssues}    Comfort: {ri.FurnitureComfortIssues}")
        };
        if (ri.MostMentionedProblemItems.Count > 0)
            summaryPairs.Add(("Most Criticized", $"<color={_theme.WarningHex}>{UiKit.Escape(string.Join(", ", ri.MostMentionedProblemItems))}</color>"));

        UiKit.CreateKeyValueBlock(container, _theme, _widgets.BodyFont, summaryPairs.ToArray());

        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Recent Reviews ({s.Reviews.Count})");
        if (s.Reviews.Count == 0)
        {
            UiKit.CreateMessageBlock(container, _theme, _widgets.BodyFont, _theme.Info,
                "EMPTY", "No customer reviews recorded yet",
                "Serve customers for a day in this venue, then click Refresh to inspect review root causes.");
        }
        else
        {
            foreach (var rev in s.Reviews.Take(35))
            {
                UiKit.CreateReviewRow(container, _theme, _widgets.BodyFont, rev);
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
            _widgets.VenueSubtitleText.text = "No owned or rented greenhouses detected.";
            UiKit.SetVerdictBanner(
                _widgets.VerdictBanner, _theme,
                "--", _theme.TextMuted, "GH HEALTH",
                "No player greenhouses detected yet",
                "Acquire or rent a greenhouse, then click Refresh for crop and expansion guidance.",
                ("Modules", "--", _theme.TextMuted, "0 installed"),
                ("Expansion", "--", _theme.TextMuted, "Waiting"),
                ("Venue Crops", "--", _theme.TextMuted, "0 tracked"));

            UiKit.ClearChildren(_widgets.MainScroll.Content);
            UiKit.ClearChildren(_widgets.SideScroll.Content);
            UiKit.ClearChildren(_widgets.SecondaryScroll.Content);
            UiKit.CreateMessageBlock(_widgets.MainScroll.Content, _theme, _widgets.BodyFont, _theme.GreenhouseAccent,
                "EMPTY", "No player greenhouses found",
                "Once you own or rent a greenhouse, click Refresh for planting, module, environment, and expansion advice.");
            UpdateAiHeader();
            RebuildActiveLayout();
            return;
        }

        if (_selectedGhIndex < 0 || _selectedGhIndex >= _greenhouses.Count) _selectedGhIndex = 0;
        var gh = _greenhouses[_selectedGhIndex];

        var snapshot = _ghCollector.Collect(gh, logSummary: manual);
        if (snapshot == null)
        {
            UiKit.ClearChildren(_widgets.MainScroll.Content);
            UiKit.CreateMessageBlock(_widgets.MainScroll.Content, _theme, _widgets.BodyFont, _theme.Critical,
                "ERROR", "Could not collect greenhouse data",
                "An error occurred while reading greenhouse state. Check BepInEx/LogOutput.log for details and click Refresh.");
            RebuildActiveLayout();
            return;
        }

        _lastUpdatedStamp = DateTime.Now.ToString("HH:mm:ss");
        var report = GreenhouseAnalyzer.Analyze(snapshot);
        _currentGhSnapshot = snapshot;
        _currentGhReport = report;

        string renderKey = $"G|{snapshot.GreenhouseId}|{report.SnapshotFingerprint}|{_theme.Name}";
        RenderGreenhouseHeaderAndBanner(snapshot, report);

        if (forceRebuild || !string.Equals(_lastRenderedKey, renderKey, StringComparison.Ordinal))
        {
            _lastRenderedKey = renderKey;
            RenderGreenhouseOverview(snapshot, report);
            RenderGreenhouseModulesAndCrops(snapshot, report);
            RenderGreenhouseAiCachedState(report);
            RebuildActiveLayout();
        }
    }

    private void RenderGreenhouseHeaderAndBanner(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        _widgets.VenueTitleText.text = $"{UiKit.Escape(s.GreenhouseName)}  <size=14><color={UiKit.ToHex(_theme.GreenhouseAccent)}>({_selectedGhIndex + 1}/{_greenhouses.Count})</color></size>";
        _widgets.VenueSubtitleText.text = $"Farming Lv.{s.FarmingLevel}  ·  Day {s.CurrentDay}  ·  GH {s.OwnedGreenhousesCount}/{s.TotalGreenhousesInGame}  ·  Updated {_lastUpdatedStamp}";

        int activeMods = s.Modules.Count(m => m.IsPlanted);
        int emptyMods = s.Modules.Count - activeMods;
        int covered = s.VenueCropDemands.Count(d => d.CurrentlyGrowingCount > 0);
        int totalDem = s.VenueCropDemands.Count;
        int missing = Math.Max(0, totalDem - covered);

        string expLabel = FormatExpansionStatus(r.Expansion);
        Color expColor = r.Expansion.Status switch
        {
            GreenhouseExpansionStatus.OptimizeFirst => _theme.Warning,
            GreenhouseExpansionStatus.ExpandStorage => _theme.Warning,
            GreenhouseExpansionStatus.AddModules => _theme.Good,
            GreenhouseExpansionStatus.AcquireNewGreenhouse => _theme.GreenhouseAccent,
            _ => _theme.TextPrimary
        };

        string verdictTitle = missing > 0 && emptyMods > 0
            ? $"{emptyMods} empty module(s), {missing} venue crop(s) missing"
            : expLabel;

        int critCount = r.Findings.Count(f => f.Severity == FindingSeverity.Critical);
        int warnCount = r.Findings.Count(f => f.Severity == FindingSeverity.Warning);
        string verdictSub = $"Farming Lv.{s.FarmingLevel}  ·  {s.Upgrades.Count(u => u.IsOwned)}/{s.Upgrades.Count} upgrades  ·  {critCount} critical, {warnCount} warnings";

        float demRatio = totalDem > 0 ? covered / (float)totalDem : 1f;

        UiKit.SetVerdictBanner(
            _widgets.VerdictBanner, _theme,
            $"{r.OverallHealthScore}",
            _theme.ColorForScore(r.OverallHealthScore),
            "GH HEALTH",
            verdictTitle,
            verdictSub,
            ("Modules", $"{activeMods}/{s.Modules.Count}", _theme.GreenhouseAccent,
                $"{s.Modules.Count(m => m.ReadyForHarvest)} ready · {emptyMods} empty"),
            ("Expansion", expLabel, expColor,
                $"Compost {(s.HasCompost ? "ON" : "OFF")}"),
            ("Venue Crops", totalDem > 0 ? $"{covered}/{totalDem}" : "None",
                _theme.ColorForScore((int)(demRatio * 100)),
                totalDem > 0 ? "growing for menus" : "no plant dishes active"));
    }

    private void RenderGreenhouseOverview(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        var main = _widgets.MainScroll.Content;
        var side = _widgets.SideScroll.Content;
        UiKit.ClearChildren(main);
        UiKit.ClearChildren(side);

        // Main left column (63%): What to Plant table + Findings & Progression
        if (r.PlantingRecommendations.Count > 0)
        {
            UiKit.CreateSectionHeader(main, _theme, _widgets.TitleFont, "What to Plant Now", $"Top {Math.Min(6, r.PlantingRecommendations.Count)}");
            UiKit.CreateTableHeader(main, _theme, _widgets.BodyFont,
                new TableColumnSpec("Crop", 122f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Priority", 72f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Module", 170f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Why", 140f, true, TMPro.TextAlignmentOptions.MidlineLeft));

            var topRecs = r.PlantingRecommendations.Take(6).ToList();
            for (int i = 0; i < topRecs.Count; i++)
            {
                var rec = topRecs[i];
                Color priColor = rec.Priority == "High" ? _theme.Critical : rec.Priority == "Medium" ? _theme.Warning : _theme.Info;
                string modCell = !string.IsNullOrWhiteSpace(rec.CompatibleInstalledModule)
                    ? $"<color={_theme.GoodHex}>Fits: {UiKit.Escape(rec.CompatibleInstalledModule)}</color>"
                    : rec.RequiresHigherFarmingLevel
                        ? $"<color={_theme.MutedHex}>Lv.{rec.RequiredFarmingLevel}: {UiKit.Escape(rec.RequiredModuleToBuy)}</color>"
                        : !string.IsNullOrWhiteSpace(rec.RequiredModuleToBuy)
                            ? $"<color={_theme.WarningHex}>Buy: {UiKit.Escape(rec.RequiredModuleToBuy)}</color>"
                            : "<color=" + _theme.MutedHex + ">Any compatible</color>";

                UiKit.CreateTableRow(main, _theme, _widgets.BodyFont, i % 2 == 1,
                    new TableColumnSpec($"<b>{UiKit.Escape(rec.CropName)}</b>", 122f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"<color={UiKit.ToHex(priColor)}><b>{rec.Priority.ToUpperInvariant()}</b></color>", 72f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec(modCell, 170f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"<color={_theme.SecondaryHex}>{UiKit.Escape(rec.Reason)}</color>", 140f, true, TMPro.TextAlignmentOptions.MidlineLeft));
            }
        }

        UiKit.CreateSectionHeader(main, _theme, _widgets.TitleFont, $"Findings & Progression ({r.Findings.Count})");
        if (r.Findings.Count == 0)
        {
            UiKit.CreateMessageBlock(main, _theme, _widgets.BodyFont, _theme.Good,
                "CLEAR", "Greenhouse is dialed in",
                "Active modules cover menu crop demand and environment settings match target values.");
        }
        else
        {
            foreach (var f in r.Findings)
            {
                UiKit.CreateFindingRow(main, _theme, _widgets.BodyFont, f.Severity, f.Title, f.Evidence, f.Recommendation);
            }
        }

        // Side right column (37%): Pillar Scores + Environment Targets (0..100%)
        UiKit.CreateSectionHeader(side, _theme, _widgets.TitleFont, "Pillar Scores");
        foreach (var p in r.Pillars)
        {
            UiKit.CreatePillarRow(side, _theme, _widgets.BodyFont, p.Label, p.Score, p.Summary);
        }

        UiKit.CreateSectionHeader(side, _theme, _widgets.TitleFont, "Environment Targets");
        var env = r.EnvironmentTarget;
        UiKit.CreateMeterRow(side, _theme, _widgets.BodyFont, "Temperature", env.CurrentTemp, env.TargetTemp, 100f, "%");
        UiKit.CreateMeterRow(side, _theme, _widgets.BodyFont, "Humidity", env.CurrentHumidity, env.TargetHumidity, 100f, "%");
        UiKit.CreateMeterRow(side, _theme, _widgets.BodyFont, "Brightness", env.CurrentBrightness, env.TargetBrightness, 100f, "%");
        UiKit.CreateKeyValueBlock(side, _theme, _widgets.BodyFont,
            ("", UiKit.Escape(env.Rationale)),
            ("Compost", $"{(s.HasCompost ? $"Active (+{s.CompostSpeedBonus * 100:0}%)" : "Inactive")} ({s.CompostingMachinesCount} machine(s))"),
            ("Storage", $"Norm {s.StorageNormalUsed}/{s.StorageNormalCapacity}  ·  Fridge {s.StorageFridgeUsed}/{s.StorageFridgeCapacity}"));
    }

    private void RenderGreenhouseModulesAndCrops(GreenhouseSnapshot s, GreenhouseDiagnosticsReport r)
    {
        if (_widgets == null) return;
        var container = _widgets.SecondaryScroll.Content;
        UiKit.ClearChildren(container);

        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Active Venue Crop Demand ({s.VenueCropDemands.Count})");
        if (s.VenueCropDemands.Count == 0)
        {
            UiKit.CreateMessageBlock(container, _theme, _widgets.BodyFont, _theme.Info,
                "EMPTY", "No plant-based ingredients on active menus",
                "Add plant-based dishes to your venues to track crop supply demand here.");
        }
        else
        {
            UiKit.CreateTableHeader(container, _theme, _widgets.BodyFont,
                new TableColumnSpec("Crop", 220f, true, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Status", 150f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Used In", 240f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("GH Stock", 110f, false, TMPro.TextAlignmentOptions.MidlineRight));

            for (int i = 0; i < s.VenueCropDemands.Count; i++)
            {
                var d = s.VenueCropDemands[i];
                Color statusColor = d.CurrentlyGrowingCount > 0 ? _theme.Good : d.IsLowStockInAnyVenue ? _theme.Critical : _theme.Warning;
                string badge = d.CurrentlyGrowingCount > 0
                    ? $"GROWING ({d.CurrentlyGrowingCount})"
                    : d.IsLowStockInAnyVenue ? "LOW STOCK" : "MISSING";

                UiKit.CreateTableRow(container, _theme, _widgets.BodyFont, i % 2 == 1,
                    new TableColumnSpec($"<b>{UiKit.Escape(d.CropName)}</b>", 220f, true, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"<color={UiKit.ToHex(statusColor)}><b>[{badge}]</b></color>", 150f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"{d.UsedInDishesCount} dish(es) in {d.UsedInVenuesCount} venue(s)", 240f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"{d.StockInGreenhouse}", 110f, false, TMPro.TextAlignmentOptions.MidlineRight));
            }
        }

        UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Installed Modules ({s.Modules.Count})");
        if (s.Modules.Count == 0)
        {
            UiKit.CreateMessageBlock(container, _theme, _widgets.BodyFont, _theme.Warning,
                "EMPTY", "No modules placed yet",
                "Install farming modules in your greenhouse to start growing crops for your venues.");
        }
        else
        {
            foreach (var m in s.Modules)
            {
                UiKit.CreateModuleRow(container, _theme, _widgets.BodyFont, m);
            }
        }

        if (s.Upgrades.Count > 0)
        {
            UiKit.CreateSectionHeader(container, _theme, _widgets.TitleFont, $"Greenhouse Upgrades ({s.Upgrades.Count(u => u.IsOwned)}/{s.Upgrades.Count})");
            UiKit.CreateTableHeader(container, _theme, _widgets.BodyFont,
                new TableColumnSpec("Upgrade", 240f, true, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Status", 130f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                new TableColumnSpec("Bonus", 240f, false, TMPro.TextAlignmentOptions.MidlineRight));

            for (int i = 0; i < s.Upgrades.Count; i++)
            {
                var u = s.Upgrades[i];
                Color statusColor = u.IsOwned ? _theme.Good : u.IsUnlocked ? _theme.Warning : _theme.TextMuted;
                string badge = u.IsOwned ? "OWNED" : u.IsUnlocked ? $"~{u.BuyPrice}c" : $"LV.{u.RequiredFarmingLevel}";

                UiKit.CreateTableRow(container, _theme, _widgets.BodyFont, i % 2 == 1,
                    new TableColumnSpec($"<b>{UiKit.Escape(u.Name)}</b>", 240f, true, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"<color={UiKit.ToHex(statusColor)}><b>[{badge}]</b></color>", 130f, false, TMPro.TextAlignmentOptions.MidlineLeft),
                    new TableColumnSpec($"<color={_theme.SecondaryHex}>Yield +{u.YieldBonus * 100:0}%, Speed +{u.GrowthSpeedBonus * 100:0}%</color>", 240f, false, TMPro.TextAlignmentOptions.MidlineRight));
            }
        }
    }

    private static string FormatCapacityStatus(CapacityAssessment cap) => cap.Status switch
    {
        CapacityStatus.CanExpand => $"Expand ({cap.CurrentSeats} -> {cap.RecommendedTargetSeats})",
        CapacityStatus.Overbooked => "Overbooked",
        CapacityStatus.Underutilized => "Underutilized",
        _ => "Balanced"
    };

    private static string FormatExpansionStatus(GreenhouseExpansionPlan exp) => exp.Status switch
    {
        GreenhouseExpansionStatus.OptimizeFirst => "Optimize Active First",
        GreenhouseExpansionStatus.ExpandStorage => "Expand Storage",
        GreenhouseExpansionStatus.AddModules => $"Add Modules ({exp.CurrentModules} -> {exp.RecommendedTargetModules})",
        GreenhouseExpansionStatus.AcquireNewGreenhouse => "New Greenhouse Ready",
        _ => "Fully Expanded"
    };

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
        RebuildActiveLayout();
        ApplyRestoredScroll(_widgets.MainScroll, _pendingOverviewScroll);
        ResetScrollToTop(_widgets.SideScroll);
        ApplyRestoredScroll(_widgets.SecondaryScroll, _pendingReviewsScroll);
        ApplyRestoredScroll(_widgets.AiScroll, _pendingAiScroll);
    }

    private static void ApplyRestoredScroll(ScrollViewWidgets sw, float saved)
    {
        try
        {
            bool canScroll = sw.Content.rect.height > sw.Viewport.rect.height + 2f;
            if (canScroll && saved > 0.001f && saved < 0.999f)
            {
                float maxY = Mathf.Max(0f, sw.Content.rect.height - sw.Viewport.rect.height);
                sw.Scroll.StopMovement();
                sw.Scroll.verticalNormalizedPosition = Mathf.Clamp01(saved);
                Vector2 pos = sw.Content.anchoredPosition;
                sw.Content.anchoredPosition = new Vector2(pos.x, (1f - Mathf.Clamp01(saved)) * maxY);
            }
            else
            {
                ResetScrollToTop(sw);
            }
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
            _pendingOverviewScroll = ReadSafeScroll(_widgets.MainScroll, _pendingOverviewScroll);
            _pendingReviewsScroll = ReadSafeScroll(_widgets.SecondaryScroll, _pendingReviewsScroll);
            _pendingAiScroll = ReadSafeScroll(_widgets.AiScroll, _pendingAiScroll);
            try
            {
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
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.MainScroll.Content);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_widgets.SideScroll.Content);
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
                ? $"<color={_theme.WarningHex}>Cached (Outdated. Venue changed since Day {cached.GameDay})</color>"
                : $"<color={_theme.GoodHex}>Cached (Up to date · {cached.AiResult.Provider}/{cached.AiResult.Model}, {cached.AiResult.ElapsedMilliseconds / 1000.0:0.0}s)</color>";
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
                ? $"<color={_theme.WarningHex}>Cached (Outdated. Greenhouse changed since Day {cached.GameDay})</color>"
                : $"<color={_theme.GoodHex}>Cached (Up to date · {cached.Result.Provider}/{cached.Result.Model}, {cached.Result.ElapsedMilliseconds / 1000.0:0.0}s)</color>";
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
            AiRequestStage.Streaming => $"<color={_theme.GoodHex}>[{spin}] Streaming {_aiTargetLabel} · {_aiChunks} chunk(s), {_aiChars} chars [{elapsedSec}s]</color>",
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
