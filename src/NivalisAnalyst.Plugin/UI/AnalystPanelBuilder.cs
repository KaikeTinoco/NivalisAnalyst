using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisAnalyst.Plugin.UI;

public sealed class AnalystPanelWidgets
{
    public GameObject RootCanvas { get; init; } = null!;
    public Canvas Canvas { get; init; } = null!;
    public Image BackdropBg { get; init; } = null!;
    public RectTransform WindowRoot { get; init; } = null!;
    public Image WindowBorder { get; init; } = null!;
    public Image WindowBg { get; init; } = null!;
    public RectTransform HeaderRect { get; init; } = null!;
    public Image HeaderBg { get; init; } = null!;
    public Image HeaderAccentLine { get; init; } = null!;
    public Image TabBarBg { get; init; } = null!;
    public Image ModeSwitchBg { get; init; } = null!;
    public Image AiToolbarBg { get; init; } = null!;

    public TMP_FontAsset? TitleFont { get; init; }
    public TMP_FontAsset? BodyFont { get; init; }

    public TextMeshProUGUI VenueTitleText { get; init; } = null!;
    public TextMeshProUGUI VenueSubtitleText { get; init; } = null!;
    public TextMeshProUGUI HintText { get; init; } = null!;

    public KpiCardWidgets Kpi1 { get; init; } = null!;
    public KpiCardWidgets Kpi2 { get; init; } = null!;
    public KpiCardWidgets Kpi3 { get; init; } = null!;
    public KpiCardWidgets Kpi4 { get; init; } = null!;

    public Button PrevVenueButton { get; init; } = null!;
    public Image PrevVenueBg { get; init; } = null!;
    public Button NextVenueButton { get; init; } = null!;
    public Image NextVenueBg { get; init; } = null!;
    public Button RefreshButton { get; init; } = null!;
    public Image RefreshBg { get; init; } = null!;
    public Button ThemeButton { get; init; } = null!;
    public TextMeshProUGUI ThemeButtonLabel { get; init; } = null!;
    public Image ThemeBg { get; init; } = null!;
    public Button CloseButton { get; init; } = null!;
    public Image CloseBg { get; init; } = null!;

    public Button TabOverviewButton { get; init; } = null!;
    public Button TabReviewsButton { get; init; } = null!;
    public TextMeshProUGUI TabReviewsLabel { get; init; } = null!;
    public Button TabAiButton { get; init; } = null!;
    public Image TabOverviewBg { get; init; } = null!;
    public Image TabReviewsBg { get; init; } = null!;
    public Image TabAiBg { get; init; } = null!;

    public Button ModeVenuesButton { get; init; } = null!;
    public Button ModeGreenhouseButton { get; init; } = null!;
    public Image ModeVenuesBg { get; init; } = null!;
    public Image ModeGreenhouseBg { get; init; } = null!;

    public GameObject OverviewView { get; init; } = null!;
    public GameObject ReviewsView { get; init; } = null!;
    public GameObject AiView { get; init; } = null!;

    public ScrollViewWidgets LeftScroll { get; init; } = null!;
    public ScrollViewWidgets RightScroll { get; init; } = null!;
    public ScrollViewWidgets SecondaryScroll { get; init; } = null!;
    public ScrollViewWidgets AiScroll { get; init; } = null!;

    public RectTransform OverviewContent => RightScroll.Content;
    public RectTransform ReviewsContent => SecondaryScroll.Content;
    public RectTransform AiContent => AiScroll.Content;

    public TextMeshProUGUI AiProviderInfoText { get; init; } = null!;
    public TextMeshProUGUI AiCacheStatusText { get; init; } = null!;
    public Button AiCycleProviderButton { get; init; } = null!;
    public Image AiCycleProviderBg { get; init; } = null!;
    public Button AiAnalyzeButton { get; init; } = null!;
    public TextMeshProUGUI AiAnalyzeButtonLabel { get; init; } = null!;
    public Image AiAnalyzeBg { get; init; } = null!;
    public TextMeshProUGUI AiOutputText { get; init; } = null!;

    // Keep references to interactive header rects so header drag ignores clicks on them.
    public RectTransform[] HeaderInteractiveRects { get; init; } = Array.Empty<RectTransform>();
}

public static class AnalystPanelBuilder
{
    public static TMP_FontAsset? FindFont() => AnalystTheme.FindBodyFont();

    public static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
        => UiKit.Stretch(rt, left, right, top, bottom);

    public static void BindClick(Button btn, Action handler)
        => UiKit.BindClick(btn, handler);

    public static AnalystPanelWidgets Build(Transform parent, AnalystTheme theme)
    {
        var titleFont = AnalystTheme.FindTitleFont();
        var bodyFont = AnalystTheme.FindBodyFont();

        var canvasGo = new GameObject("NivalisAnalystCanvas");
        canvasGo.transform.SetParent(parent, false);

        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<GraphicRaycaster>();

        // Soft dimmed backdrop
        var backdropGo = UiKit.CreateFlatPanel("Backdrop", canvasGo.transform, theme.BgBackdrop);
        Stretch(backdropGo.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        // Draggable window root with neon 9-slice outline
        var borderGo = UiKit.CreateRoundedPanel("WindowRoot", backdropGo.transform, theme.Border, 10);
        var windowRt = borderGo.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.sizeDelta = new Vector2(1240f, 820f);
        windowRt.anchoredPosition = Vector2.zero;

        var windowGo = UiKit.CreateRoundedPanel("WindowBg", borderGo.transform, theme.BgWindow, 9);
        Stretch(windowGo.GetComponent<RectTransform>(), 2f, 2f, 2f, 2f);

        // Header bar (draggable area)
        var headerGo = UiKit.CreateFlatPanel("Header", windowGo.transform, theme.BgHeader);
        var headerRt = headerGo.GetComponent<RectTransform>();
        AnchorTop(headerRt, 0f, 68f, 0f, 0f);

        var headerAccent = UiKit.CreateFlatPanel("TopAccent", headerGo.transform, theme.Accent).GetComponent<Image>();
        AnchorTop(headerAccent.rectTransform, 0f, 2.5f, 0f, 0f);

        var gripText = UiKit.CreateText("Grip", headerGo.transform, "::", 18f, FontStyles.Bold, theme.TextMuted, titleFont, TextAlignmentOptions.Center);
        PlaceFixed(gripText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(22f, 36f));

        var titleText = UiKit.CreateText("Title", headerGo.transform, "NIVALIS ANALYST", 23f, FontStyles.Bold, theme.TextPrimary, titleFont);
        titleText.enableWordWrapping = false;
        PlaceFixed(titleText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 12f), new Vector2(600f, 30f));

        var subtitleText = UiKit.CreateText("Subtitle", headerGo.transform, "Loading venue diagnostics...", 13f, FontStyles.Normal, theme.TextMuted, bodyFont);
        subtitleText.enableWordWrapping = false;
        PlaceFixed(subtitleText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, -15f), new Vector2(720f, 22f));

        // Segmented mode toggle (Venues | Greenhouse) inside header
        var modeSwitchGo = UiKit.CreateRoundedPanel("ModeSwitch", headerGo.transform, theme.BgSurface, 7);
        var modeSwitchRt = modeSwitchGo.GetComponent<RectTransform>();
        PlaceFixed(modeSwitchRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-68f, 0f), new Vector2(246f, 38f));

        var (modeVenuesBtn, _, modeVenuesBg) = UiKit.CreateButton("ModeVenues", modeSwitchGo.transform, "Venues", 112f, 30f, theme.AccentDim, theme.TextPrimary, bodyFont, 13.5f, 5);
        PlaceFixed(modeVenuesBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(112f, 30f));

        var (modeGhBtn, _, modeGhBg) = UiKit.CreateButton("ModeGreenhouse", modeSwitchGo.transform, "Greenhouse", 122f, 30f, Color.clear, theme.TextSecondary, bodyFont, 13.5f, 5);
        PlaceFixed(modeGhBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-4f, 0f), new Vector2(122f, 30f));

        var (closeBtn, _, closeBg) = UiKit.CreateButton("Close", headerGo.transform, "X", 38f, 36f, theme.BgButtonClose, theme.TextPrimary, bodyFont, 15f, 6);
        PlaceFixed(closeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(38f, 36f));

        // KPI Strip (4 visual cards with thin progress bars)
        var kpiStripGo = new GameObject("KpiStrip");
        kpiStripGo.transform.SetParent(windowGo.transform, false);
        AnchorTop(kpiStripGo.AddComponent<RectTransform>(), 76f, 76f, 16f, 16f);
        var kpiHlg = kpiStripGo.AddComponent<HorizontalLayoutGroup>();
        kpiHlg.spacing = 12f;
        kpiHlg.childControlWidth = true;
        kpiHlg.childControlHeight = true;
        kpiHlg.childForceExpandWidth = true;
        kpiHlg.childForceExpandHeight = true;

        var kpi1 = UiKit.CreateKpiCard(kpiStripGo.transform, theme, titleFont, bodyFont, "Health Score");
        var kpi2 = UiKit.CreateKpiCard(kpiStripGo.transform, theme, titleFont, bodyFont, "Rating");
        var kpi3 = UiKit.CreateKpiCard(kpiStripGo.transform, theme, titleFont, bodyFont, "Capacity");
        var kpi4 = UiKit.CreateKpiCard(kpiStripGo.transform, theme, titleFont, bodyFont, "Integration");

        // Tab + Action bar
        var tabBarGo = UiKit.CreateRoundedPanel("TabBar", windowGo.transform, theme.BgHeader, 7);
        AnchorTop(tabBarGo.GetComponent<RectTransform>(), 162f, 44f, 16f, 16f);

        var (tabOverviewBtn, _, tabOverviewBg) = UiKit.CreateButton("TabOverview", tabBarGo.transform, "Overview", 142f, 32f, theme.AccentDim, theme.TextPrimary, bodyFont, 13.5f, 5);
        PlaceFixed(tabOverviewBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(142f, 32f));

        var (tabReviewsBtn, tabReviewsLabel, tabReviewsBg) = UiKit.CreateButton("TabReviews", tabBarGo.transform, "Reviews", 168f, 32f, theme.BgButton, theme.TextSecondary, bodyFont, 13.5f, 5);
        PlaceFixed(tabReviewsBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(158f, 0f), new Vector2(168f, 32f));

        var (tabAiBtn, _, tabAiBg) = UiKit.CreateButton("TabAi", tabBarGo.transform, "AI Advisor", 142f, 32f, theme.BgButton, theme.TextSecondary, bodyFont, 13.5f, 5);
        PlaceFixed(tabAiBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(334f, 0f), new Vector2(142f, 32f));

        var hintText = UiKit.CreateText("Hint", tabBarGo.transform, "F1 / Esc", 11.5f, FontStyles.Italic, theme.TextMuted, bodyFont, TextAlignmentOptions.MidlineRight);
        hintText.enableWordWrapping = false;
        PlaceFixed(hintText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-416f, 0f), new Vector2(120f, 24f));

        var (themeBtn, themeLabel, themeBg) = UiKit.CreateButton("Theme", tabBarGo.transform, $"Theme: {theme.Name}", 134f, 30f, theme.BgButton, theme.TextSecondary, bodyFont, 12.5f, 5);
        PlaceFixed(themeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-274f, 0f), new Vector2(134f, 30f));

        var (prevBtn, _, prevBg) = UiKit.CreateButton("Prev", tabBarGo.transform, "<", 34f, 30f, theme.BgButton, theme.TextPrimary, bodyFont, 16f, 5);
        PlaceFixed(prevBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-232f, 0f), new Vector2(34f, 30f));

        var (nextBtn, _, nextBg) = UiKit.CreateButton("Next", tabBarGo.transform, ">", 34f, 30f, theme.BgButton, theme.TextPrimary, bodyFont, 16f, 5);
        PlaceFixed(nextBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-192f, 0f), new Vector2(34f, 30f));

        var (refreshBtn, _, refreshBg) = UiKit.CreateButton("Refresh", tabBarGo.transform, "Refresh", 104f, 30f, theme.AccentDim, theme.TextPrimary, bodyFont, 13f, 5);
        PlaceFixed(refreshBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-80f, 0f), new Vector2(104f, 30f));
        // Re-align Refresh flush-right with 8px pad and shift others cleanly.
        PlaceFixed(refreshBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(96f, 30f));
        PlaceFixed(nextBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-112f, 0f), new Vector2(34f, 30f));
        PlaceFixed(prevBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-152f, 0f), new Vector2(34f, 30f));
        PlaceFixed(themeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-194f, 0f), new Vector2(138f, 30f));
        PlaceFixed(hintText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-344f, 0f), new Vector2(140f, 24f));

        // Body area
        var bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(windowGo.transform, false);
        Stretch(bodyGo.AddComponent<RectTransform>(), 16f, 16f, 216f, 16f);

        // === Overview (2-column dashboard) ===
        var overviewView = new GameObject("OverviewView");
        overviewView.transform.SetParent(bodyGo.transform, false);
        Stretch(overviewView.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        var leftScroll = UiKit.CreateScrollViewWithBar("OverviewLeftScroll", overviewView.transform, theme, spacing: 6);
        var leftRt = leftScroll.Root.GetComponent<RectTransform>();
        leftRt.anchorMin = new Vector2(0f, 0f);
        leftRt.anchorMax = new Vector2(0.38f, 1f);
        leftRt.offsetMin = Vector2.zero;
        leftRt.offsetMax = new Vector2(-6f, 0f);

        var rightScroll = UiKit.CreateScrollViewWithBar("OverviewRightScroll", overviewView.transform, theme, spacing: 8);
        var rightRt = rightScroll.Root.GetComponent<RectTransform>();
        rightRt.anchorMin = new Vector2(0.38f, 0f);
        rightRt.anchorMax = new Vector2(1f, 1f);
        rightRt.offsetMin = new Vector2(6f, 0f);
        rightRt.offsetMax = Vector2.zero;

        // === Secondary Tab (Reviews / Modules & Crops) ===
        var reviewsView = new GameObject("SecondaryView");
        reviewsView.transform.SetParent(bodyGo.transform, false);
        Stretch(reviewsView.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        reviewsView.SetActive(false);

        var secondaryScroll = UiKit.CreateScrollViewWithBar("SecondaryScroll", reviewsView.transform, theme, spacing: 8);
        Stretch(secondaryScroll.Root.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        // === AI Advisor Tab ===
        var aiView = new GameObject("AiView");
        aiView.transform.SetParent(bodyGo.transform, false);
        Stretch(aiView.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        aiView.SetActive(false);

        var aiToolbarGo = UiKit.CreateRoundedPanel("AiToolbar", aiView.transform, theme.BgCard, 8);
        AnchorTop(aiToolbarGo.GetComponent<RectTransform>(), 0f, 68f, 0f, 0f);

        var aiInfoText = UiKit.CreateText("AiProviderInfo", aiToolbarGo.transform, "Provider: Ollama | Model: qwen2.5:7b | keep_alive=0", 14.5f, FontStyles.Bold, theme.Accent, titleFont);
        aiInfoText.enableWordWrapping = false;
        PlaceFixed(aiInfoText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 12f), new Vector2(780f, 24f));

        var aiCacheText = UiKit.CreateText("AiCacheStatus", aiToolbarGo.transform, "Not analyzed yet — click 'Analyze with AI' when ready.", 12.5f, FontStyles.Normal, theme.TextSecondary, bodyFont);
        aiCacheText.enableWordWrapping = false;
        PlaceFixed(aiCacheText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, -14f), new Vector2(780f, 22f));

        var (cycleBtn, _, cycleBg) = UiKit.CreateButton("CycleProvider", aiToolbarGo.transform, "Switch Provider", 156f, 38f, theme.BgButton, theme.TextPrimary, bodyFont, 13.5f, 6);
        PlaceFixed(cycleBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-188f, 0f), new Vector2(156f, 38f));

        var (analyzeBtn, analyzeLabel, analyzeBg) = UiKit.CreateButton("AnalyzeAi", aiToolbarGo.transform, "Analyze with AI", 164f, 38f, theme.AccentDim, theme.TextPrimary, bodyFont, 14f, 6);
        PlaceFixed(analyzeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(164f, 38f));

        var aiScroll = UiKit.CreateScrollViewWithBar("AiScroll", aiView.transform, theme, spacing: 6);
        Stretch(aiScroll.Root.GetComponent<RectTransform>(), 0f, 0f, 78f, 0f);

        var aiOutputText = UiKit.CreateText("AiOutputText", aiScroll.Content, "", 14.5f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
        aiOutputText.enableWordWrapping = true;
        aiOutputText.raycastTarget = false;

        canvasGo.SetActive(false);

        return new AnalystPanelWidgets
        {
            RootCanvas = canvasGo,
            Canvas = canvas,
            BackdropBg = backdropGo.GetComponent<Image>(),
            WindowRoot = windowRt,
            WindowBorder = borderGo.GetComponent<Image>(),
            WindowBg = windowGo.GetComponent<Image>(),
            HeaderRect = headerRt,
            HeaderBg = headerGo.GetComponent<Image>(),
            HeaderAccentLine = headerAccent,
            TabBarBg = tabBarGo.GetComponent<Image>(),
            ModeSwitchBg = modeSwitchGo.GetComponent<Image>(),
            AiToolbarBg = aiToolbarGo.GetComponent<Image>(),
            TitleFont = titleFont,
            BodyFont = bodyFont,
            VenueTitleText = titleText,
            VenueSubtitleText = subtitleText,
            HintText = hintText,
            Kpi1 = kpi1,
            Kpi2 = kpi2,
            Kpi3 = kpi3,
            Kpi4 = kpi4,
            PrevVenueButton = prevBtn,
            PrevVenueBg = prevBg,
            NextVenueButton = nextBtn,
            NextVenueBg = nextBg,
            RefreshButton = refreshBtn,
            RefreshBg = refreshBg,
            ThemeButton = themeBtn,
            ThemeButtonLabel = themeLabel,
            ThemeBg = themeBg,
            CloseButton = closeBtn,
            CloseBg = closeBg,
            TabOverviewButton = tabOverviewBtn,
            TabReviewsButton = tabReviewsBtn,
            TabReviewsLabel = tabReviewsLabel,
            TabAiButton = tabAiBtn,
            TabOverviewBg = tabOverviewBg,
            TabReviewsBg = tabReviewsBg,
            TabAiBg = tabAiBg,
            ModeVenuesButton = modeVenuesBtn,
            ModeGreenhouseButton = modeGhBtn,
            ModeVenuesBg = modeVenuesBg,
            ModeGreenhouseBg = modeGhBg,
            OverviewView = overviewView,
            ReviewsView = reviewsView,
            AiView = aiView,
            LeftScroll = leftScroll,
            RightScroll = rightScroll,
            SecondaryScroll = secondaryScroll,
            AiScroll = aiScroll,
            AiProviderInfoText = aiInfoText,
            AiCacheStatusText = aiCacheText,
            AiCycleProviderButton = cycleBtn,
            AiCycleProviderBg = cycleBg,
            AiAnalyzeButton = analyzeBtn,
            AiAnalyzeButtonLabel = analyzeLabel,
            AiAnalyzeBg = analyzeBg,
            AiOutputText = aiOutputText,
            HeaderInteractiveRects = new[] { modeSwitchRt, closeBtn.GetComponent<RectTransform>() }
        };
    }

    public static void ApplyTheme(AnalystPanelWidgets w, AnalystTheme theme, bool greenhouseMode, int activeTab)
    {
        Color modeAccent = greenhouseMode ? theme.GreenhouseAccent : theme.Accent;
        Color modeAccentDim = greenhouseMode ? theme.GreenhouseAccentDim : theme.AccentDim;

        w.BackdropBg.color = theme.BgBackdrop;
        w.WindowBorder.color = greenhouseMode ? theme.GreenhouseAccent : theme.Border;
        w.WindowBg.color = theme.BgWindow;
        w.HeaderBg.color = theme.BgHeader;
        w.HeaderAccentLine.color = modeAccent;
        w.TabBarBg.color = theme.BgHeader;
        w.ModeSwitchBg.color = theme.BgSurface;
        w.AiToolbarBg.color = theme.BgCard;

        w.VenueTitleText.color = theme.TextPrimary;
        w.VenueSubtitleText.color = theme.TextMuted;
        w.HintText.color = theme.TextMuted;
        w.ThemeButtonLabel.text = $"Theme: {theme.Name}";

        w.PrevVenueBg.color = theme.BgButton;
        w.NextVenueBg.color = theme.BgButton;
        w.ThemeBg.color = theme.BgButton;
        w.RefreshBg.color = modeAccentDim;
        w.CloseBg.color = theme.BgButtonClose;
        w.AiCycleProviderBg.color = theme.BgButton;
        w.AiAnalyzeBg.color = modeAccentDim;
        w.AiProviderInfoText.color = modeAccent;
        w.AiOutputText.color = theme.TextPrimary;

        w.ModeVenuesBg.color = greenhouseMode ? Color.clear : theme.AccentDim;
        w.ModeGreenhouseBg.color = greenhouseMode ? theme.GreenhouseAccentDim : Color.clear;

        w.TabOverviewBg.color = activeTab == 0 ? modeAccentDim : theme.BgButton;
        w.TabReviewsBg.color = activeTab == 1 ? modeAccentDim : theme.BgButton;
        w.TabAiBg.color = activeTab == 2 ? modeAccentDim : theme.BgButton;
        w.TabReviewsLabel.text = greenhouseMode ? "Modules & Crops" : "Reviews";

        ApplyScrollTheme(w.LeftScroll, theme);
        ApplyScrollTheme(w.RightScroll, theme);
        ApplyScrollTheme(w.SecondaryScroll, theme);
        ApplyScrollTheme(w.AiScroll, theme);
    }

    private static void ApplyScrollTheme(ScrollViewWidgets sw, AnalystTheme theme)
    {
        sw.Bg.color = theme.BgSurface;
        sw.TrackBg.color = theme.ScrollbarTrack;
        sw.HandleBg.color = theme.ScrollbarHandle;
    }

    private static void AnchorTop(RectTransform rt, float topOffset, float height, float left, float right)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(left, -(topOffset + height));
        rt.offsetMax = new Vector2(-right, -topOffset);
    }

    private static void PlaceFixed(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }
}
