using TMPro;
using UnityEngine;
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
    public Image HeaderDivider { get; init; } = null!;
    public Image TabBarBg { get; init; } = null!;
    public Image TabBarDivider { get; init; } = null!;
    public Image ModeSwitchBg { get; init; } = null!;
    public Image AiToolbarBg { get; init; } = null!;

    public TMP_FontAsset? TitleFont { get; init; }
    public TMP_FontAsset? BodyFont { get; init; }

    public TextMeshProUGUI VenueTitleText { get; init; } = null!;
    public TextMeshProUGUI VenueSubtitleText { get; init; } = null!;
    public TextMeshProUGUI HintText { get; init; } = null!;

    public VerdictBannerWidgets VerdictBanner { get; init; } = null!;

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
    public Image TabOverviewIndicator { get; init; } = null!;
    public Image TabReviewsIndicator { get; init; } = null!;
    public Image TabAiIndicator { get; init; } = null!;

    public Button ModeVenuesButton { get; init; } = null!;
    public Button ModeGreenhouseButton { get; init; } = null!;
    public Image ModeVenuesBg { get; init; } = null!;
    public Image ModeGreenhouseBg { get; init; } = null!;

    public GameObject OverviewView { get; init; } = null!;
    public GameObject ReviewsView { get; init; } = null!;
    public GameObject AiView { get; init; } = null!;

    public ScrollViewWidgets MainScroll { get; init; } = null!;
    public ScrollViewWidgets SideScroll { get; init; } = null!;
    public ScrollViewWidgets SecondaryScroll { get; init; } = null!;
    public ScrollViewWidgets AiScroll { get; init; } = null!;

    public TextMeshProUGUI AiProviderInfoText { get; init; } = null!;
    public TextMeshProUGUI AiCacheStatusText { get; init; } = null!;
    public Button AiCycleProviderButton { get; init; } = null!;
    public Image AiCycleProviderBg { get; init; } = null!;
    public Button AiAnalyzeButton { get; init; } = null!;
    public TextMeshProUGUI AiAnalyzeButtonLabel { get; init; } = null!;
    public Image AiAnalyzeBg { get; init; } = null!;
    public TextMeshProUGUI AiOutputText { get; init; } = null!;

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

        // Native dark rounded window shell with restrained 1.5px hairline border
        var borderGo = UiKit.CreateRoundedPanel("WindowRoot", backdropGo.transform, theme.Border, 10);
        var windowRt = borderGo.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.sizeDelta = new Vector2(1260f, 830f);
        windowRt.anchoredPosition = Vector2.zero;

        var windowGo = UiKit.CreateRoundedPanel("WindowBg", borderGo.transform, theme.BgWindow, 9);
        Stretch(windowGo.GetComponent<RectTransform>(), 1.5f, 1.5f, 1.5f, 1.5f);

        // Header bar (draggable region)
        var headerGo = UiKit.CreateRoundedPanel("Header", windowGo.transform, theme.BgHeader, 8);
        var headerRt = headerGo.GetComponent<RectTransform>();
        AnchorTop(headerRt, 0f, 58f, 0f, 0f);

        var headerDivider = UiKit.CreateFlatPanel("HeaderDivider", headerGo.transform, theme.BorderSubtle).GetComponent<Image>();
        AnchorBottom(headerDivider.rectTransform, 0f, 1f, 0f, 0f);

        var gripText = UiKit.CreateText("Grip", headerGo.transform, "::", 17f, FontStyles.Bold, theme.TextMuted, titleFont, TextAlignmentOptions.Center);
        PlaceFixed(gripText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(20f, 34f));

        var titleText = UiKit.CreateText("Title", headerGo.transform, "NIVALIS ANALYST", 21f, FontStyles.Bold, theme.TextPrimary, titleFont);
        titleText.enableWordWrapping = false;
        PlaceFixed(titleText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(38f, 10f), new Vector2(680f, 26f));

        var subtitleText = UiKit.CreateText("Subtitle", headerGo.transform, "Loading diagnostics...", 12.5f, FontStyles.Normal, theme.TextMuted, bodyFont);
        subtitleText.enableWordWrapping = false;
        PlaceFixed(subtitleText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(38f, -12f), new Vector2(760f, 18f));

        // Segmented mode toggle (Venues | Greenhouse) inside header
        var modeSwitchGo = UiKit.CreateRoundedPanel("ModeSwitch", headerGo.transform, theme.BgSurface, 6);
        var modeSwitchRt = modeSwitchGo.GetComponent<RectTransform>();
        PlaceFixed(modeSwitchRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-62f, 0f), new Vector2(236f, 34f));

        var (modeVenuesBtn, _, modeVenuesBg) = UiKit.CreateButton("ModeVenues", modeSwitchGo.transform, "Venues", 108f, 26f, theme.AccentDim, theme.TextPrimary, bodyFont, 13f, 4);
        PlaceFixed(modeVenuesBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4f, 0f), new Vector2(108f, 26f));

        var (modeGhBtn, _, modeGhBg) = UiKit.CreateButton("ModeGreenhouse", modeSwitchGo.transform, "Greenhouse", 116f, 26f, Color.clear, theme.TextSecondary, bodyFont, 13f, 4);
        PlaceFixed(modeGhBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-4f, 0f), new Vector2(116f, 26f));

        var (closeBtn, _, closeBg) = UiKit.CreateButton("Close", headerGo.transform, "X", 34f, 34f, theme.BgButtonClose, theme.TextPrimary, bodyFont, 14f, 5);
        PlaceFixed(closeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(34f, 34f));

        // Asymmetric Verdict Banner (replaces 4 identical KPI cards)
        var verdictBanner = UiKit.CreateVerdictBanner(windowGo.transform, theme, titleFont, bodyFont);
        AnchorTop(verdictBanner.Bg.rectTransform, 58f, 74f, 0f, 0f);

        // Tab + Action bar
        var tabBarGo = UiKit.CreateFlatPanel("TabBar", windowGo.transform, theme.BgHeader);
        AnchorTop(tabBarGo.GetComponent<RectTransform>(), 132f, 44f, 0f, 0f);

        var tabBarDivider = UiKit.CreateFlatPanel("TabBarDivider", tabBarGo.transform, theme.BorderSubtle).GetComponent<Image>();
        AnchorBottom(tabBarDivider.rectTransform, 0f, 1f, 0f, 0f);

        var (tabOverviewBtn, _, tabOverviewBg) = UiKit.CreateButton("TabOverview", tabBarGo.transform, "Overview", 136f, 30f, theme.AccentDim, theme.TextPrimary, bodyFont, 13f, 4);
        PlaceFixed(tabOverviewBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 1f), new Vector2(136f, 30f));
        var tabOverviewInd = AddTabIndicator(tabOverviewBtn.transform, theme.Accent);

        var (tabReviewsBtn, tabReviewsLabel, tabReviewsBg) = UiKit.CreateButton("TabReviews", tabBarGo.transform, "Reviews", 164f, 30f, Color.clear, theme.TextSecondary, bodyFont, 13f, 4);
        PlaceFixed(tabReviewsBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(156f, 1f), new Vector2(164f, 30f));
        var tabReviewsInd = AddTabIndicator(tabReviewsBtn.transform, theme.Accent);

        var (tabAiBtn, _, tabAiBg) = UiKit.CreateButton("TabAi", tabBarGo.transform, "AI Advisor", 136f, 30f, Color.clear, theme.TextSecondary, bodyFont, 13f, 4);
        PlaceFixed(tabAiBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(326f, 1f), new Vector2(136f, 30f));
        var tabAiInd = AddTabIndicator(tabAiBtn.transform, theme.Accent);

        // Right utility controls flush right
        var (refreshBtn, _, refreshBg) = UiKit.CreateButton("Refresh", tabBarGo.transform, "Refresh", 94f, 28f, theme.AccentDim, theme.TextPrimary, bodyFont, 12.5f, 4);
        PlaceFixed(refreshBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(94f, 28f));

        var (nextBtn, _, nextBg) = UiKit.CreateButton("Next", tabBarGo.transform, ">", 30f, 28f, theme.BgButton, theme.TextPrimary, bodyFont, 14f, 4);
        PlaceFixed(nextBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-114f, 0f), new Vector2(30f, 28f));

        var (prevBtn, _, prevBg) = UiKit.CreateButton("Prev", tabBarGo.transform, "<", 30f, 28f, theme.BgButton, theme.TextPrimary, bodyFont, 14f, 4);
        PlaceFixed(prevBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-150f, 0f), new Vector2(30f, 28f));

        var (themeBtn, themeLabel, themeBg) = UiKit.CreateButton("Theme", tabBarGo.transform, $"Theme: {theme.Name}", 152f, 28f, theme.BgButton, theme.TextSecondary, bodyFont, 12f, 4);
        PlaceFixed(themeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-188f, 0f), new Vector2(152f, 28f));

        var hintText = UiKit.CreateText("Hint", tabBarGo.transform, "F1 / Esc  ·  1-3", 11.5f, FontStyles.Normal, theme.TextMuted, bodyFont, TextAlignmentOptions.MidlineRight);
        hintText.enableWordWrapping = false;
        PlaceFixed(hintText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-352f, 0f), new Vector2(160f, 22f));

        // Body area
        var bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(windowGo.transform, false);
        Stretch(bodyGo.AddComponent<RectTransform>(), 14f, 14f, 186f, 14f);

        // === Overview (63% Main Left: Findings & Tables | 37% Telemetry Right: Pillars & Env) ===
        var overviewView = new GameObject("OverviewView");
        overviewView.transform.SetParent(bodyGo.transform, false);
        Stretch(overviewView.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        var mainScroll = UiKit.CreateScrollViewWithBar("OverviewMainScroll", overviewView.transform, theme, spacing: 2, horizontalPad: 12);
        var mainRt = mainScroll.Root.GetComponent<RectTransform>();
        mainRt.anchorMin = new Vector2(0f, 0f);
        mainRt.anchorMax = new Vector2(0.63f, 1f);
        mainRt.offsetMin = Vector2.zero;
        mainRt.offsetMax = new Vector2(-6f, 0f);

        var sideScroll = UiKit.CreateScrollViewWithBar("OverviewSideScroll", overviewView.transform, theme, spacing: 2, horizontalPad: 10);
        var sideRt = sideScroll.Root.GetComponent<RectTransform>();
        sideRt.anchorMin = new Vector2(0.63f, 0f);
        sideRt.anchorMax = new Vector2(1f, 1f);
        sideRt.offsetMin = new Vector2(6f, 0f);
        sideRt.offsetMax = Vector2.zero;

        // === Secondary Tab (Reviews / Modules & Crops) ===
        var reviewsView = new GameObject("SecondaryView");
        reviewsView.transform.SetParent(bodyGo.transform, false);
        Stretch(reviewsView.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        reviewsView.SetActive(false);

        var secondaryScroll = UiKit.CreateScrollViewWithBar("SecondaryScroll", reviewsView.transform, theme, spacing: 2, horizontalPad: 14);
        Stretch(secondaryScroll.Root.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        // === AI Advisor Tab ===
        var aiView = new GameObject("AiView");
        aiView.transform.SetParent(bodyGo.transform, false);
        Stretch(aiView.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        aiView.SetActive(false);

        var aiToolbarGo = UiKit.CreateRoundedPanel("AiToolbar", aiView.transform, theme.BgCard, 7);
        AnchorTop(aiToolbarGo.GetComponent<RectTransform>(), 0f, 66f, 0f, 0f);

        var aiInfoText = UiKit.CreateText("AiProviderInfo", aiToolbarGo.transform, "Provider: Ollama  ·  Model: qwen2.5:7b  ·  keep_alive=0", 14f, FontStyles.Bold, theme.Accent, titleFont);
        aiInfoText.enableWordWrapping = false;
        PlaceFixed(aiInfoText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 11f), new Vector2(820f, 22f));

        var aiCacheText = UiKit.CreateText("AiCacheStatus", aiToolbarGo.transform, "Not analyzed yet. Click 'Analyze with AI' when ready.", 12.5f, FontStyles.Normal, theme.TextSecondary, bodyFont);
        aiCacheText.enableWordWrapping = false;
        PlaceFixed(aiCacheText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, -13f), new Vector2(820f, 20f));

        var (cycleBtn, _, cycleBg) = UiKit.CreateButton("CycleProvider", aiToolbarGo.transform, "Switch Provider", 150f, 36f, theme.BgButton, theme.TextPrimary, bodyFont, 13f, 5);
        PlaceFixed(cycleBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-184f, 0f), new Vector2(150f, 36f));

        var (analyzeBtn, analyzeLabel, analyzeBg) = UiKit.CreateButton("AnalyzeAi", aiToolbarGo.transform, "Analyze with AI", 160f, 36f, theme.AccentDim, theme.TextPrimary, bodyFont, 13.5f, 5);
        PlaceFixed(analyzeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(160f, 36f));

        var aiScroll = UiKit.CreateScrollViewWithBar("AiScroll", aiView.transform, theme, spacing: 6, horizontalPad: 16);
        Stretch(aiScroll.Root.GetComponent<RectTransform>(), 0f, 0f, 76f, 0f);

        var aiOutputText = UiKit.CreateText("AiOutputText", aiScroll.Content, "", 14f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
        aiOutputText.enableWordWrapping = true;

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
            HeaderDivider = headerDivider,
            TabBarBg = tabBarGo.GetComponent<Image>(),
            TabBarDivider = tabBarDivider,
            ModeSwitchBg = modeSwitchGo.GetComponent<Image>(),
            AiToolbarBg = aiToolbarGo.GetComponent<Image>(),
            TitleFont = titleFont,
            BodyFont = bodyFont,
            VenueTitleText = titleText,
            VenueSubtitleText = subtitleText,
            HintText = hintText,
            VerdictBanner = verdictBanner,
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
            TabOverviewIndicator = tabOverviewInd,
            TabReviewsIndicator = tabReviewsInd,
            TabAiIndicator = tabAiInd,
            ModeVenuesButton = modeVenuesBtn,
            ModeGreenhouseButton = modeGhBtn,
            ModeVenuesBg = modeVenuesBg,
            ModeGreenhouseBg = modeGhBg,
            OverviewView = overviewView,
            ReviewsView = reviewsView,
            AiView = aiView,
            MainScroll = mainScroll,
            SideScroll = sideScroll,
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
        w.WindowBorder.color = theme.Border;
        w.WindowBg.color = theme.BgWindow;
        w.HeaderBg.color = theme.BgHeader;
        w.HeaderDivider.color = theme.BorderSubtle;
        w.TabBarBg.color = theme.BgHeader;
        w.TabBarDivider.color = theme.BorderSubtle;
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

        w.TabOverviewBg.color = activeTab == 0 ? modeAccentDim : Color.clear;
        w.TabReviewsBg.color = activeTab == 1 ? modeAccentDim : Color.clear;
        w.TabAiBg.color = activeTab == 2 ? modeAccentDim : Color.clear;

        w.TabOverviewIndicator.color = activeTab == 0 ? modeAccent : Color.clear;
        w.TabReviewsIndicator.color = activeTab == 1 ? modeAccent : Color.clear;
        w.TabAiIndicator.color = activeTab == 2 ? modeAccent : Color.clear;

        w.TabReviewsLabel.text = greenhouseMode ? "Modules & Crops" : "Reviews";

        ApplyScrollTheme(w.MainScroll, theme);
        ApplyScrollTheme(w.SideScroll, theme);
        ApplyScrollTheme(w.SecondaryScroll, theme);
        ApplyScrollTheme(w.AiScroll, theme);
    }

    private static Image AddTabIndicator(Transform tabTransform, Color color)
    {
        var line = UiKit.CreateFlatPanel("ActiveIndicator", tabTransform, color).GetComponent<Image>();
        var rt = line.rectTransform;
        rt.anchorMin = new Vector2(0.12f, 0f);
        rt.anchorMax = new Vector2(0.88f, 0f);
        rt.offsetMin = new Vector2(0f, -2f);
        rt.offsetMax = new Vector2(0f, 0f);
        return line;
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

    private static void AnchorBottom(RectTransform rt, float bottomOffset, float height, float left, float right)
    {
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(left, bottomOffset);
        rt.offsetMax = new Vector2(-right, bottomOffset + height);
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
