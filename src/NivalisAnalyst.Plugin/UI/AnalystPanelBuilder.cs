using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisAnalyst.Plugin.UI;

public sealed class AnalystPanelWidgets
{
    public GameObject RootCanvas { get; init; } = null!;
    public GameObject Panel { get; init; } = null!;

    public TextMeshProUGUI VenueTitleText { get; init; } = null!;
    public TextMeshProUGUI VenueSubtitleText { get; init; } = null!;
    public TextMeshProUGUI PriceAdvisorBadge { get; init; } = null!;
    public TextMeshProUGUI HintText { get; init; } = null!;

    public Button PrevVenueButton { get; init; } = null!;
    public Button NextVenueButton { get; init; } = null!;
    public Button RefreshButton { get; init; } = null!;
    public Button CloseButton { get; init; } = null!;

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

    public TextMeshProUGUI OverviewText { get; init; } = null!;
    public TextMeshProUGUI ReviewsText { get; init; } = null!;
    public RectTransform OverviewContent { get; init; } = null!;
    public RectTransform ReviewsContent { get; init; } = null!;
    public RectTransform AiContent { get; init; } = null!;
    public ScrollRect OverviewScrollRect { get; init; } = null!;
    public ScrollRect ReviewsScrollRect { get; init; } = null!;
    public ScrollRect AiScrollRect { get; init; } = null!;

    public TextMeshProUGUI AiProviderInfoText { get; init; } = null!;
    public TextMeshProUGUI AiCacheStatusText { get; init; } = null!;
    public Button AiCycleProviderButton { get; init; } = null!;
    public Button AiAnalyzeButton { get; init; } = null!;
    public TextMeshProUGUI AiAnalyzeButtonLabel { get; init; } = null!;
    public TextMeshProUGUI AiOutputText { get; init; } = null!;
}

public static class AnalystPanelBuilder
{
    // Dark cyberpunk palette matching Nivalis Nights
    public static readonly Color BgOverlay = new(0.02f, 0.04f, 0.07f, 0.55f);
    public static readonly Color BgPanel = new(0.05f, 0.08f, 0.13f, 0.96f);
    public static readonly Color BgHeader = new(0.03f, 0.06f, 0.10f, 0.98f);
    public static readonly Color BgCard = new(0.08f, 0.12f, 0.19f, 0.92f);
    public static readonly Color BgButton = new(0.11f, 0.19f, 0.29f, 1.0f);
    public static readonly Color BgAccent = new(0.06f, 0.45f, 0.58f, 1.0f);
    public static readonly Color BgTabActive = new(0.08f, 0.36f, 0.48f, 1.0f);
    public static readonly Color BgTabIdle = new(0.08f, 0.12f, 0.18f, 0.95f);
    public static readonly Color BorderCyan = new(0.18f, 0.78f, 0.92f, 0.65f);
    public static readonly Color TextPrimary = new(0.92f, 0.96f, 0.99f, 1.0f);
    public static readonly Color TextMuted = new(0.62f, 0.73f, 0.82f, 1.0f);
    public static readonly Color AccentCyan = new(0.32f, 0.88f, 0.98f, 1.0f);

    public static TMP_FontAsset? FindFont()
    {
        try
        {
            if (TMP_Settings.defaultFontAsset != null)
                return TMP_Settings.defaultFontAsset;
        }
        catch { }

        try
        {
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (fonts != null && fonts.Length > 0)
                return fonts[0];
        }
        catch { }

        return null;
    }

    public static AnalystPanelWidgets Build(Transform parent)
    {
        var font = FindFont();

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

        // Semi-transparent dimmer behind modal panel
        var backdrop = CreatePanel("Backdrop", canvasGo.transform, BgOverlay);
        Stretch(backdrop.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        // Main panel (centered, crisp cyberpunk border)
        var borderGo = CreatePanel("PanelBorder", backdrop.transform, BorderCyan);
        var borderRt = borderGo.GetComponent<RectTransform>();
        borderRt.anchorMin = new Vector2(0.5f, 0.5f);
        borderRt.anchorMax = new Vector2(0.5f, 0.5f);
        borderRt.pivot = new Vector2(0.5f, 0.5f);
        borderRt.sizeDelta = new Vector2(1144f, 784f);

        var panelGo = CreatePanel("Panel", borderGo.transform, BgPanel);
        Stretch(panelGo.GetComponent<RectTransform>(), 2f, 2f, 2f, 2f);

        // Header bar
        var headerGo = CreatePanel("Header", panelGo.transform, BgHeader);
        AnchorTop(headerGo.GetComponent<RectTransform>(), 0f, 74f, 0f, 0f);

        var titleText = CreateText("Title", headerGo.transform, "NIVALIS ANALYST", 24f, FontStyles.Bold, AccentCyan, font);
        Place(titleText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, 14f), new Vector2(320f, 30f));

        var subtitleText = CreateText("Subtitle", headerGo.transform, "Select a venue to inspect ratings and improvement levers", 14f, FontStyles.Normal, TextMuted, font);
        Place(subtitleText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, -15f), new Vector2(540f, 24f));

        var paBadge = CreateText("PABadge", headerGo.transform, "PriceAdvisor: Checking...", 13f, FontStyles.Bold, TextMuted, font, TextAlignmentOptions.MidlineRight);
        Place(paBadge.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-360f, 0f), new Vector2(240f, 28f));

        var (prevBtn, _) = CreateButton("PrevVenue", headerGo.transform, "<", 38f, 38f, BgButton, font, 18f);
        Place(prevBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-300f, 0f), new Vector2(38f, 38f));

        var (nextBtn, _) = CreateButton("NextVenue", headerGo.transform, ">", 38f, 38f, BgButton, font, 18f);
        Place(nextBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-254f, 0f), new Vector2(38f, 38f));

        var (refreshBtn, _) = CreateButton("Refresh", headerGo.transform, "Refresh", 104f, 38f, BgAccent, font, 15f);
        Place(refreshBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-138f, 0f), new Vector2(104f, 38f));

        var (closeBtn, _) = CreateButton("Close", headerGo.transform, "X", 40f, 38f, new Color(0.42f, 0.14f, 0.18f, 1f), font, 16f);
        Place(closeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(40f, 38f));

        // Tab bar
        var tabBar = CreatePanel("TabBar", panelGo.transform, new Color(0.04f, 0.06f, 0.10f, 0.9f));
        AnchorTop(tabBar.GetComponent<RectTransform>(), 74f, 44f, 0f, 0f);

        var (tabOverviewBtn, _) = CreateButton("TabOverview", tabBar.transform, "Overview", 150f, 34f, BgTabActive, font, 15f);
        Place(tabOverviewBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(150f, 34f));

        var (tabReviewsBtn, tabReviewsLabel) = CreateButton("TabReviews", tabBar.transform, "Reviews", 170f, 34f, BgTabIdle, font, 15f);
        Place(tabReviewsBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(178f, 0f), new Vector2(170f, 34f));

        var (tabAiBtn, _) = CreateButton("TabAi", tabBar.transform, "AI Advisor", 150f, 34f, BgTabIdle, font, 15f);
        Place(tabAiBtn.GetComponent<RectTransform>(), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(356f, 0f), new Vector2(150f, 34f));

        // Mode switcher: Venues vs Greenhouse Helper
        var (modeVenuesBtn, _) = CreateButton("ModeVenues", tabBar.transform, "Venues", 118f, 32f, BgAccent, font, 14f);
        Place(modeVenuesBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-334f, 0f), new Vector2(118f, 32f));

        var (modeGhBtn, _) = CreateButton("ModeGreenhouse", tabBar.transform, "Greenhouse", 128f, 32f, BgTabIdle, font, 14f);
        Place(modeGhBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-200f, 0f), new Vector2(128f, 32f));

        var hintText = CreateText("Hint", tabBar.transform, "F7 / Esc to close", 13f, FontStyles.Italic, TextMuted, font, TextAlignmentOptions.MidlineRight);
        Place(hintText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(170f, 24f));

        // Body container
        var bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(panelGo.transform, false);
        var bodyRt = bodyGo.AddComponent<RectTransform>();
        Stretch(bodyRt, 18f, 18f, 128f, 18f);

        // Overview tab
        var (overviewView, overviewText, overviewContent, overviewScroll) = CreateScrollTextView("OverviewView", bodyGo.transform, font, 16f);
        Stretch(overviewView.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        // Reviews tab
        var (reviewsView, reviewsText, reviewsContent, reviewsScroll) = CreateScrollTextView("ReviewsView", bodyGo.transform, font, 15f);
        Stretch(reviewsView.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        reviewsView.SetActive(false);

        // AI Advisor tab
        var aiView = new GameObject("AiView");
        aiView.transform.SetParent(bodyGo.transform, false);
        Stretch(aiView.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        aiView.SetActive(false);

        var aiToolbar = CreatePanel("AiToolbar", aiView.transform, BgCard);
        AnchorTop(aiToolbar.GetComponent<RectTransform>(), 0f, 64f, 0f, 0f);

        var aiInfoText = CreateText("AiProviderInfo", aiToolbar.transform, "Provider: Ollama | Model: qwen2.5:7b | keep_alive=0", 15f, FontStyles.Bold, AccentCyan, font);
        Place(aiInfoText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, 12f), new Vector2(680f, 24f));

        var aiCacheText = CreateText("AiCacheStatus", aiToolbar.transform, "Not analyzed yet — click 'Analyze with AI' when ready.", 13f, FontStyles.Normal, TextMuted, font);
        Place(aiCacheText.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f, -14f), new Vector2(680f, 22f));

        var (cycleBtn, _) = CreateButton("CycleProvider", aiToolbar.transform, "Switch Provider", 158f, 38f, BgButton, font, 14f);
        Place(cycleBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-190f, 0f), new Vector2(158f, 38f));

        var (analyzeBtn, analyzeLabel) = CreateButton("AnalyzeAi", aiToolbar.transform, "Analyze with AI", 166f, 38f, BgAccent, font, 15f);
        Place(analyzeBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(166f, 38f));

        var (aiScrollGo, aiOutputText, aiContent, aiScroll) = CreateScrollTextView("AiOutputScroll", aiView.transform, font, 16f);
        Stretch(aiScrollGo.GetComponent<RectTransform>(), 0f, 0f, 74f, 0f);

        canvasGo.SetActive(false);

        return new AnalystPanelWidgets
        {
            RootCanvas = canvasGo,
            Panel = panelGo,
            VenueTitleText = titleText,
            VenueSubtitleText = subtitleText,
            PriceAdvisorBadge = paBadge,
            HintText = hintText,
            PrevVenueButton = prevBtn,
            NextVenueButton = nextBtn,
            RefreshButton = refreshBtn,
            CloseButton = closeBtn,
            TabOverviewButton = tabOverviewBtn,
            TabReviewsButton = tabReviewsBtn,
            TabReviewsLabel = tabReviewsLabel,
            TabAiButton = tabAiBtn,
            TabOverviewBg = tabOverviewBtn.GetComponent<Image>(),
            TabReviewsBg = tabReviewsBtn.GetComponent<Image>(),
            TabAiBg = tabAiBtn.GetComponent<Image>(),
            ModeVenuesButton = modeVenuesBtn,
            ModeGreenhouseButton = modeGhBtn,
            ModeVenuesBg = modeVenuesBtn.GetComponent<Image>(),
            ModeGreenhouseBg = modeGhBtn.GetComponent<Image>(),
            OverviewView = overviewView,
            ReviewsView = reviewsView,
            AiView = aiView,
            OverviewText = overviewText,
            ReviewsText = reviewsText,
            OverviewContent = overviewContent,
            ReviewsContent = reviewsContent,
            AiContent = aiContent,
            OverviewScrollRect = overviewScroll,
            ReviewsScrollRect = reviewsScroll,
            AiScrollRect = aiScroll,
            AiProviderInfoText = aiInfoText,
            AiCacheStatusText = aiCacheText,
            AiCycleProviderButton = cycleBtn,
            AiAnalyzeButton = analyzeBtn,
            AiAnalyzeButtonLabel = analyzeLabel,
            AiOutputText = aiOutputText
        };
    }

    private static (GameObject ScrollRoot, TextMeshProUGUI ContentText, RectTransform ContentRt, ScrollRect Scroll) CreateScrollTextView(
        string name,
        Transform parent,
        TMP_FontAsset? font,
        float fontSize)
    {
        var scrollGo = CreatePanel(name, parent, BgCard);
        var scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.scrollSensitivity = 32f;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;

        var viewportGo = new GameObject("Viewport");
        viewportGo.transform.SetParent(scrollGo.transform, false);
        var viewportRt = viewportGo.AddComponent<RectTransform>();
        Stretch(viewportRt, 14f, 14f, 12f, 12f);
        viewportGo.AddComponent<RectMask2D>();
        var vpImg = viewportGo.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        vpImg.raycastTarget = true;

        var contentGo = new GameObject("Content");
        contentGo.transform.SetParent(viewportGo.transform, false);
        var contentRt = contentGo.AddComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.offsetMin = Vector2.zero;
        contentRt.offsetMax = Vector2.zero;

        var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.padding = new RectOffset(6, 10, 6, 16);

        var csf = contentGo.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var text = CreateText("Text", contentGo.transform, "", fontSize, FontStyles.Normal, TextPrimary, font, TextAlignmentOptions.TopLeft);
        text.enableWordWrapping = true;
        text.richText = true;
        text.raycastTarget = false;

        scrollRect.viewport = viewportRt;
        scrollRect.content = contentRt;

        return (scrollGo, text, contentRt, scrollRect);
    }

    private static GameObject CreatePanel(string name, Transform parent, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        return go;
    }

    private static TextMeshProUGUI CreateText(
        string name,
        Transform parent,
        string content,
        float fontSize,
        FontStyles style,
        Color color,
        TMP_FontAsset? font,
        TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.richText = true;
        return tmp;
    }

    private static (Button Button, TextMeshProUGUI Label) CreateButton(
        string name,
        Transform parent,
        string labelText,
        float width,
        float height,
        Color bgColor,
        TMP_FontAsset? font,
        float fontSize)
    {
        var go = CreatePanel(name, parent, bgColor);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);

        var btn = go.AddComponent<Button>();
        btn.targetGraphic = go.GetComponent<Image>();

        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
        btn.colors = colors;

        var label = CreateText("Label", go.transform, labelText, fontSize, FontStyles.Bold, TextPrimary, font, TextAlignmentOptions.Center);
        Stretch(label.rectTransform, 4f, 4f, 2f, 2f);
        label.raycastTarget = false;

        return (btn, label);
    }

    public static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    private static void AnchorTop(RectTransform rt, float topOffset, float height, float left, float right)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.offsetMin = new Vector2(left, -(topOffset + height));
        rt.offsetMax = new Vector2(-right, -topOffset);
    }

    private static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    public static void BindClick(Button btn, Action handler)
    {
        btn.onClick.AddListener((UnityAction)handler);
    }
}
