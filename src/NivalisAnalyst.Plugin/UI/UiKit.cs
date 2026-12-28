using NivalisAnalyst.Core.Models;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisAnalyst.Plugin.UI;

public sealed class VerdictMetricWidgets
{
    public Image Divider { get; init; } = null!;
    public TextMeshProUGUI LabelText { get; init; } = null!;
    public TextMeshProUGUI ValueText { get; init; } = null!;
    public TextMeshProUGUI SubText { get; init; } = null!;
}

public sealed class VerdictBannerWidgets
{
    public Image Bg { get; init; } = null!;
    public Image BottomLine { get; init; } = null!;
    public TextMeshProUGUI ScoreValue { get; init; } = null!;
    public TextMeshProUGUI ScoreCaption { get; init; } = null!;
    public TextMeshProUGUI VerdictTitle { get; init; } = null!;
    public TextMeshProUGUI VerdictSubtitle { get; init; } = null!;
    public VerdictMetricWidgets Metric1 { get; init; } = null!;
    public VerdictMetricWidgets Metric2 { get; init; } = null!;
    public VerdictMetricWidgets Metric3 { get; init; } = null!;
}

public sealed class ScrollViewWidgets
{
    public GameObject Root { get; init; } = null!;
    public Image Bg { get; init; } = null!;
    public RectTransform Viewport { get; init; } = null!;
    public RectTransform Content { get; init; } = null!;
    public ScrollRect Scroll { get; init; } = null!;
    public Image TrackBg { get; init; } = null!;
    public Image HandleBg { get; init; } = null!;
}

public readonly record struct TableColumnSpec(string Text, float Width, bool Flex, TextAlignmentOptions Align);

/// <summary>
/// Procedural 9-slice sprite generator and layout-driven uGUI widget builders.
/// All stacked content uses VerticalLayoutGroup/HorizontalLayoutGroup to prevent clipping.
/// </summary>
public static class UiKit
{
    private static readonly Dictionary<string, Sprite> SpriteCache = new(StringComparer.Ordinal);

    public static Sprite GetRoundedSolid(int radius = 8)
    {
        radius = Math.Clamp(radius, 2, 14);
        string key = $"solid_{radius}";
        if (SpriteCache.TryGetValue(key, out var cached) && cached != null)
            return cached;

        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        float r = radius;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float a = RoundedRectAlpha(x + 0.5f, y + 0.5f, size, size, r);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();

        float border = Math.Clamp(radius + 2, 4, 14);
        var sprite = Sprite.Create(
            tex,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(border, border, border, border));
        sprite.hideFlags = HideFlags.HideAndDontSave;
        SpriteCache[key] = sprite;
        return sprite;
    }

    private static float RoundedRectAlpha(float px, float py, float w, float h, float r)
    {
        float cx = Mathf.Clamp(px, r, w - r);
        float cy = Mathf.Clamp(py, r, h - r);
        float dx = px - cx;
        float dy = py - cy;
        float dist = Mathf.Sqrt(dx * dx + dy * dy);
        if (px >= r && px <= w - r && py >= r && py <= h - r)
            return 1f;
        return Mathf.Clamp01(r + 0.5f - dist);
    }

    public static GameObject CreateRoundedPanel(string name, Transform parent, Color color, int radius = 8)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.sprite = GetRoundedSolid(radius);
        img.type = Image.Type.Sliced;
        img.color = color;
        return go;
    }

    public static GameObject CreateFlatPanel(string name, Transform parent, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        return go;
    }

    public static TextMeshProUGUI CreateText(
        string name,
        Transform parent,
        string content,
        float fontSize,
        FontStyles style,
        Color color,
        TMP_FontAsset? font,
        TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft,
        bool raycastTarget = false)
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
        tmp.enableWordWrapping = true;
        tmp.raycastTarget = raycastTarget;
        return tmp;
    }

    public static (Button Button, TextMeshProUGUI Label, Image Bg) CreateButton(
        string name,
        Transform parent,
        string labelText,
        float width,
        float height,
        Color bgColor,
        Color textColor,
        TMP_FontAsset? font,
        float fontSize = 13.5f,
        int radius = 5)
    {
        var go = CreateRoundedPanel(name, parent, bgColor, radius);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);

        var img = go.GetComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;

        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        colors.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
        colors.selectedColor = Color.white;
        btn.colors = colors;

        var label = CreateText("Label", go.transform, labelText, fontSize, FontStyles.Bold, textColor, font, TextAlignmentOptions.Center, raycastTarget: false);
        label.enableWordWrapping = false;
        Stretch(label.rectTransform, 6f, 6f, 2f, 2f);

        return (btn, label, img);
    }

    public static VerdictBannerWidgets CreateVerdictBanner(Transform parent, AnalystTheme theme, TMP_FontAsset? titleFont, TMP_FontAsset? bodyFont)
    {
        var bannerGo = CreateFlatPanel("VerdictBanner", parent, theme.BgVerdict);
        var hlg = bannerGo.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(20, 20, 10, 10);
        hlg.spacing = 16f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;

        // Left focal area: health score + concise operational verdict
        var focalGo = new GameObject("FocalVerdict");
        focalGo.transform.SetParent(bannerGo.transform, false);
        var focalLe = focalGo.AddComponent<LayoutElement>();
        focalLe.flexibleWidth = 1.2f;
        focalLe.minWidth = 360f;
        var focalHlg = focalGo.AddComponent<HorizontalLayoutGroup>();
        focalHlg.spacing = 14f;
        focalHlg.childControlWidth = true;
        focalHlg.childControlHeight = true;
        focalHlg.childForceExpandWidth = false;
        focalHlg.childForceExpandHeight = true;

        var scoreBox = new GameObject("ScoreBox");
        scoreBox.transform.SetParent(focalGo.transform, false);
        var scoreBoxLe = scoreBox.AddComponent<LayoutElement>();
        scoreBoxLe.preferredWidth = 84f;
        scoreBoxLe.minWidth = 84f;
        var scoreVlg = scoreBox.AddComponent<VerticalLayoutGroup>();
        scoreVlg.childAlignment = TextAnchor.MiddleCenter;
        scoreVlg.spacing = 0f;
        scoreVlg.childControlWidth = true;
        scoreVlg.childControlHeight = true;
        scoreVlg.childForceExpandWidth = true;
        scoreVlg.childForceExpandHeight = false;

        var scoreValue = CreateText("ScoreValue", scoreBox.transform, "--", 30f, FontStyles.Bold, theme.TextPrimary, titleFont, TextAlignmentOptions.Center);
        scoreValue.enableWordWrapping = false;
        scoreValue.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;

        var scoreCaption = CreateText("ScoreCaption", scoreBox.transform, "HEALTH", 10.5f, FontStyles.Bold, theme.TextMuted, bodyFont, TextAlignmentOptions.Center);
        scoreCaption.enableWordWrapping = false;
        scoreCaption.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;

        var verdictTextBox = new GameObject("VerdictText");
        verdictTextBox.transform.SetParent(focalGo.transform, false);
        var vtLe = verdictTextBox.AddComponent<LayoutElement>();
        vtLe.flexibleWidth = 1f;
        var vtVlg = verdictTextBox.AddComponent<VerticalLayoutGroup>();
        vtVlg.childAlignment = TextAnchor.MiddleLeft;
        vtVlg.spacing = 2f;
        vtVlg.childControlWidth = true;
        vtVlg.childControlHeight = true;
        vtVlg.childForceExpandWidth = true;
        vtVlg.childForceExpandHeight = false;

        var verdictTitle = CreateText("VerdictTitle", verdictTextBox.transform, "Loading diagnostics...", 15f, FontStyles.Bold, theme.TextPrimary, titleFont, TextAlignmentOptions.MidlineLeft);
        verdictTitle.enableWordWrapping = true;
        verdictTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

        var verdictSubtitle = CreateText("VerdictSubtitle", verdictTextBox.transform, "", 12.5f, FontStyles.Normal, theme.TextSecondary, bodyFont, TextAlignmentOptions.MidlineLeft);
        verdictSubtitle.enableWordWrapping = true;
        verdictSubtitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 19f;

        var m1 = CreateVerdictMetric(bannerGo.transform, theme, titleFont, bodyFont, "Metric1", 178f);
        var m2 = CreateVerdictMetric(bannerGo.transform, theme, titleFont, bodyFont, "Metric2", 190f);
        var m3 = CreateVerdictMetric(bannerGo.transform, theme, titleFont, bodyFont, "Metric3", 184f);

        var bottomLine = CreateFlatPanel("BottomLine", bannerGo.transform, theme.BorderSubtle).GetComponent<Image>();
        var bLe = bottomLine.gameObject.AddComponent<LayoutElement>();
        bLe.ignoreLayout = true;
        var bRt = bottomLine.rectTransform;
        bRt.anchorMin = new Vector2(0f, 0f);
        bRt.anchorMax = new Vector2(1f, 0f);
        bRt.offsetMin = Vector2.zero;
        bRt.offsetMax = new Vector2(0f, 1f);

        return new VerdictBannerWidgets
        {
            Bg = bannerGo.GetComponent<Image>(),
            BottomLine = bottomLine,
            ScoreValue = scoreValue,
            ScoreCaption = scoreCaption,
            VerdictTitle = verdictTitle,
            VerdictSubtitle = verdictSubtitle,
            Metric1 = m1,
            Metric2 = m2,
            Metric3 = m3
        };
    }

    private static VerdictMetricWidgets CreateVerdictMetric(Transform parent, AnalystTheme theme, TMP_FontAsset? titleFont, TMP_FontAsset? bodyFont, string name, float width)
    {
        var divGo = CreateFlatPanel($"{name}_Div", parent, theme.BorderSubtle);
        var divLe = divGo.AddComponent<LayoutElement>();
        divLe.preferredWidth = 1f;
        divLe.minWidth = 1f;
        divLe.flexibleWidth = 0f;

        var colGo = new GameObject(name);
        colGo.transform.SetParent(parent, false);
        var colLe = colGo.AddComponent<LayoutElement>();
        colLe.preferredWidth = width;
        colLe.minWidth = 140f;
        colLe.flexibleWidth = 0f;
        var vlg = colGo.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment = TextAnchor.MiddleLeft;
        vlg.spacing = 1f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var label = CreateText("Label", colGo.transform, "", 10.5f, FontStyles.Bold, theme.TextMuted, bodyFont, TextAlignmentOptions.MidlineLeft);
        label.enableWordWrapping = false;
        label.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;

        var value = CreateText("Value", colGo.transform, "--", 16f, FontStyles.Bold, theme.TextPrimary, titleFont, TextAlignmentOptions.MidlineLeft);
        value.enableWordWrapping = false;
        value.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

        var sub = CreateText("Sub", colGo.transform, "", 11.5f, FontStyles.Normal, theme.TextSecondary, bodyFont, TextAlignmentOptions.MidlineLeft);
        sub.enableWordWrapping = false;
        sub.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

        return new VerdictMetricWidgets
        {
            Divider = divGo.GetComponent<Image>(),
            LabelText = label,
            ValueText = value,
            SubText = sub
        };
    }

    public static void SetVerdictBanner(
        VerdictBannerWidgets banner,
        AnalystTheme theme,
        string scoreValue,
        Color scoreColor,
        string scoreCaption,
        string verdictTitle,
        string verdictSubtitle,
        (string Label, string Value, Color ValueColor, string Sub) metric1,
        (string Label, string Value, Color ValueColor, string Sub) metric2,
        (string Label, string Value, Color ValueColor, string Sub) metric3)
    {
        banner.Bg.color = theme.BgVerdict;
        banner.BottomLine.color = theme.BorderSubtle;
        banner.ScoreValue.text = scoreValue;
        banner.ScoreValue.color = scoreColor;
        banner.ScoreCaption.text = scoreCaption.ToUpperInvariant();
        banner.ScoreCaption.color = theme.TextMuted;
        banner.VerdictTitle.text = verdictTitle;
        banner.VerdictTitle.color = theme.TextPrimary;
        banner.VerdictSubtitle.text = verdictSubtitle;
        banner.VerdictSubtitle.color = theme.TextSecondary;

        SetVerdictMetric(banner.Metric1, theme, metric1);
        SetVerdictMetric(banner.Metric2, theme, metric2);
        SetVerdictMetric(banner.Metric3, theme, metric3);
    }

    private static void SetVerdictMetric(VerdictMetricWidgets m, AnalystTheme theme, (string Label, string Value, Color ValueColor, string Sub) data)
    {
        m.Divider.color = theme.BorderSubtle;
        m.LabelText.text = data.Label.ToUpperInvariant();
        m.LabelText.color = theme.TextMuted;
        m.ValueText.text = data.Value;
        m.ValueText.color = data.ValueColor;
        m.SubText.text = data.Sub;
        m.SubText.color = theme.TextSecondary;
    }

    public static ScrollViewWidgets CreateScrollViewWithBar(string name, Transform parent, AnalystTheme theme, int spacing = 4, int horizontalPad = 10)
    {
        var scrollGo = CreateRoundedPanel(name, parent, theme.BgSurface, 7);
        var scroll = scrollGo.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        // Wheel scrolling is driven directly by Mouse.current.scroll in Tick() for consistent InputSystem behavior.
        scroll.scrollSensitivity = 0f;
        scroll.movementType = ScrollRect.MovementType.Clamped;

        var viewportGo = new GameObject("Viewport");
        viewportGo.transform.SetParent(scrollGo.transform, false);
        var viewportRt = viewportGo.AddComponent<RectTransform>();
        Stretch(viewportRt, horizontalPad, 22f, 10f, 10f);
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
        vlg.spacing = spacing;
        vlg.padding = new RectOffset(2, 4, 2, 16);

        var csf = contentGo.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Visible rounded vertical scrollbar on right edge (supports handle drag).
        var barGo = CreateRoundedPanel("Scrollbar", scrollGo.transform, theme.ScrollbarTrack, 4);
        var barRt = barGo.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(1f, 0f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(1f, 0.5f);
        barRt.offsetMin = new Vector2(-14f, 10f);
        barRt.offsetMax = new Vector2(-4f, -10f);

        var slidingArea = new GameObject("SlidingArea");
        slidingArea.transform.SetParent(barGo.transform, false);
        Stretch(slidingArea.AddComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        var handleGo = CreateRoundedPanel("Handle", slidingArea.transform, theme.ScrollbarHandle, 4);
        Stretch(handleGo.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        var scrollbar = barGo.AddComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.targetGraphic = handleGo.GetComponent<Image>();
        scrollbar.handleRect = handleGo.GetComponent<RectTransform>();

        scroll.viewport = viewportRt;
        scroll.content = contentRt;
        scroll.verticalScrollbar = scrollbar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        return new ScrollViewWidgets
        {
            Root = scrollGo,
            Bg = scrollGo.GetComponent<Image>(),
            Viewport = viewportRt,
            Content = contentRt,
            Scroll = scroll,
            TrackBg = barGo.GetComponent<Image>(),
            HandleBg = handleGo.GetComponent<Image>()
        };
    }

    public static void CreateSectionHeader(Transform parent, AnalystTheme theme, TMP_FontAsset? titleFont, string title, string? rightHint = null)
    {
        var wrap = new GameObject($"Header_{title}");
        wrap.transform.SetParent(parent, false);
        var vlg = wrap.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(6, 6, 8, 2);
        vlg.spacing = 4f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var row = new GameObject("Row");
        row.transform.SetParent(wrap.transform, false);
        var hlg = row.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 8f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        var t = CreateText("Title", row.transform, title.ToUpperInvariant(), 12f, FontStyles.Bold, theme.TextPrimary, titleFont, TextAlignmentOptions.MidlineLeft);
        t.enableWordWrapping = false;
        var tLe = t.gameObject.AddComponent<LayoutElement>();
        tLe.flexibleWidth = 1f;
        tLe.preferredHeight = 20f;

        if (!string.IsNullOrWhiteSpace(rightHint))
        {
            var r = CreateText("Hint", row.transform, rightHint, 11.5f, FontStyles.Normal, theme.TextMuted, titleFont, TextAlignmentOptions.MidlineRight);
            r.enableWordWrapping = false;
            var rLe = r.gameObject.AddComponent<LayoutElement>();
            rLe.preferredHeight = 20f;
            rLe.preferredWidth = 140f;
        }

        CreateDivider(wrap.transform, theme.Border);
    }

    public static void CreateDivider(Transform parent, Color color)
    {
        var line = CreateFlatPanel("Divider", parent, color);
        var le = line.AddComponent<LayoutElement>();
        le.preferredHeight = 1f;
        le.minHeight = 1f;
    }

    public static void CreatePillarRow(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, string label, int score, string summary)
    {
        var row = new GameObject($"Pillar_{label}");
        row.transform.SetParent(parent, false);
        var vlg = row.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 6, 8);
        vlg.spacing = 4f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        Color barColor = theme.ColorForScore(score);

        var top = new GameObject("Top");
        top.transform.SetParent(row.transform, false);
        var topHlg = top.AddComponent<HorizontalLayoutGroup>();
        topHlg.spacing = 8f;
        topHlg.childControlWidth = true;
        topHlg.childControlHeight = true;
        topHlg.childForceExpandWidth = false;
        topHlg.childForceExpandHeight = false;

        var nameText = CreateText("Name", top.transform, Escape(label), 13.5f, FontStyles.Bold, theme.TextPrimary, bodyFont, TextAlignmentOptions.MidlineLeft);
        nameText.enableWordWrapping = false;
        var nameLe = nameText.gameObject.AddComponent<LayoutElement>();
        nameLe.flexibleWidth = 1f;
        nameLe.preferredHeight = 20f;

        var scoreText = CreateText("Score", top.transform, $"{score}", 14f, FontStyles.Bold, barColor, bodyFont, TextAlignmentOptions.MidlineRight);
        scoreText.enableWordWrapping = false;
        var scoreLe = scoreText.gameObject.AddComponent<LayoutElement>();
        scoreLe.preferredWidth = 42f;
        scoreLe.preferredHeight = 20f;

        CreateProgressBar(row.transform, theme.BarTrack, barColor, score / 100f, 5f);

        if (!string.IsNullOrWhiteSpace(summary))
        {
            var sumText = CreateText("Summary", row.transform, Escape(summary), 12f, FontStyles.Normal, theme.TextMuted, bodyFont, TextAlignmentOptions.TopLeft);
            sumText.enableWordWrapping = true;
        }

        CreateDivider(parent, theme.BorderSubtle);
    }

    public static void CreateMeterRow(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, string label, float current, float target, float maxScale, string unit)
    {
        var row = new GameObject($"Meter_{label}");
        row.transform.SetParent(parent, false);
        var vlg = row.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 6, 8);
        vlg.spacing = 5f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        float curRatio = maxScale > 0f ? Mathf.Clamp01(current / maxScale) : 0f;
        float tgtRatio = maxScale > 0f ? Mathf.Clamp01(target / maxScale) : 0f;
        float diff = Math.Abs(current - target) / Math.Max(1f, maxScale);
        Color barColor = diff < 0.10f ? theme.Good : diff < 0.25f ? theme.Warning : theme.Critical;

        var top = new GameObject("Top");
        top.transform.SetParent(row.transform, false);
        var topHlg = top.AddComponent<HorizontalLayoutGroup>();
        topHlg.spacing = 8f;
        topHlg.childControlWidth = true;
        topHlg.childControlHeight = true;
        topHlg.childForceExpandWidth = false;
        topHlg.childForceExpandHeight = false;

        var nameText = CreateText("Name", top.transform, Escape(label), 13f, FontStyles.Bold, theme.TextPrimary, bodyFont, TextAlignmentOptions.MidlineLeft);
        nameText.enableWordWrapping = false;
        var nameLe = nameText.gameObject.AddComponent<LayoutElement>();
        nameLe.flexibleWidth = 1f;
        nameLe.preferredHeight = 19f;

        var valText = CreateText("Value", top.transform, $"{current:0.#}{unit}  ->  <color={theme.AccentHex}>{target:0.#}{unit}</color>", 12.5f, FontStyles.Bold, theme.TextSecondary, bodyFont, TextAlignmentOptions.MidlineRight);
        valText.enableWordWrapping = false;
        var valLe = valText.gameObject.AddComponent<LayoutElement>();
        valLe.preferredWidth = 152f;
        valLe.preferredHeight = 19f;

        var barWrap = CreateProgressBar(row.transform, theme.BarTrack, barColor, curRatio, 6f);
        var marker = CreateFlatPanel("TargetMarker", barWrap.transform, theme.TextPrimary);
        var mRt = marker.GetComponent<RectTransform>();
        mRt.anchorMin = new Vector2(tgtRatio, 0f);
        mRt.anchorMax = new Vector2(tgtRatio, 1f);
        mRt.offsetMin = new Vector2(-1.5f, -3f);
        mRt.offsetMax = new Vector2(1.5f, 3f);

        CreateDivider(parent, theme.BorderSubtle);
    }

    public static GameObject CreateProgressBar(Transform parent, Color trackColor, Color fillColor, float ratio, float height)
    {
        var wrap = new GameObject("BarWrap");
        wrap.transform.SetParent(parent, false);
        var le = wrap.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        le.minHeight = height;

        var trackGo = CreateRoundedPanel("Track", wrap.transform, trackColor, 2);
        Stretch(trackGo.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

        var fillGo = CreateRoundedPanel("Fill", trackGo.transform, fillColor, 2);
        var fRt = fillGo.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;

        return wrap;
    }

    public static void CreateFindingRow(
        Transform parent,
        AnalystTheme theme,
        TMP_FontAsset? bodyFont,
        FindingSeverity severity,
        string title,
        string evidence,
        string recommendation)
    {
        (Color tagColor, string tag) = severity switch
        {
            FindingSeverity.Critical => (theme.Critical, "CRIT"),
            FindingSeverity.Warning => (theme.Warning, "WARN"),
            FindingSeverity.Opportunity => (theme.Good, "NEXT"),
            _ => (theme.Info, "INFO")
        };

        var block = new GameObject($"Finding_{tag}");
        block.transform.SetParent(parent, false);
        var vlg = block.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 8, 10);
        vlg.spacing = 3f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var headTxt = CreateText("Head", block.transform,
            $"<color={ToHex(tagColor)}><b>[{tag}]</b></color>  <b>{Escape(title)}</b>",
            13.5f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
        headTxt.enableWordWrapping = true;

        if (!string.IsNullOrWhiteSpace(evidence))
        {
            var evTxt = CreateText("Evidence", block.transform, Escape(evidence), 12.5f, FontStyles.Normal, theme.TextSecondary, bodyFont, TextAlignmentOptions.TopLeft);
            evTxt.enableWordWrapping = true;
        }

        if (!string.IsNullOrWhiteSpace(recommendation))
        {
            var actTxt = CreateText("Action", block.transform,
                $"<color={theme.AccentHex}><b>Action:</b></color> {Escape(recommendation)}",
                12.5f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
            actTxt.enableWordWrapping = true;
        }

        CreateDivider(parent, theme.BorderSubtle);
    }

    public static void CreateTableHeader(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, params TableColumnSpec[] columns)
    {
        var row = new GameObject("TableHeader");
        row.transform.SetParent(parent, false);
        var hlg = row.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(8, 8, 6, 5);
        hlg.spacing = 8f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        foreach (var col in columns)
        {
            var txt = CreateText("Col", row.transform, col.Text.ToUpperInvariant(), 10.5f, FontStyles.Bold, theme.TextMuted, bodyFont, col.Align);
            txt.enableWordWrapping = false;
            var le = txt.gameObject.AddComponent<LayoutElement>();
            if (col.Flex)
            {
                le.flexibleWidth = 1f;
                le.minWidth = col.Width;
            }
            else
            {
                le.preferredWidth = col.Width;
                le.minWidth = col.Width;
                le.flexibleWidth = 0f;
            }
            le.preferredHeight = 16f;
        }

        CreateDivider(parent, theme.Border);
    }

    public static void CreateTableRow(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, bool altRow, params TableColumnSpec[] cells)
    {
        var row = altRow
            ? CreateFlatPanel("TableRowAlt", parent, theme.BgRowAlt)
            : new GameObject("TableRow");
        if (!altRow) row.transform.SetParent(parent, false);

        var hlg = row.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(8, 8, 6, 6);
        hlg.spacing = 8f;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        foreach (var cell in cells)
        {
            var txt = CreateText("Cell", row.transform, cell.Text, 12.5f, FontStyles.Normal, theme.TextPrimary, bodyFont, cell.Align);
            txt.enableWordWrapping = cell.Flex;
            var le = txt.gameObject.AddComponent<LayoutElement>();
            if (cell.Flex)
            {
                le.flexibleWidth = 1f;
                le.minWidth = cell.Width;
            }
            else
            {
                le.preferredWidth = cell.Width;
                le.minWidth = cell.Width;
                le.flexibleWidth = 0f;
            }
        }
    }

    public static void CreateReviewRow(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, ReviewSnapshot rev)
    {
        Color scoreColor = rev.Positive ? theme.Good : theme.Critical;

        var tags = new List<string>();
        if (!rev.WasOrderTaken) tags.Add("NoOrder");
        if (!rev.AllFoodDelivered) tags.Add("MissingFood");
        if (rev.RainDiscomfort >= 0.25f) tags.Add("Rain");
        if (rev.SnowDiscomfort >= 0.25f) tags.Add("Snow");
        if (rev.RestaurantCleanliness < 0.65f) tags.Add("Dirty");
        if (rev.FurnitureComfort < 0.60f) tags.Add("Comfort");
        if (rev.ServiceQuality < 0.60f) tags.Add("Service");

        string itemPart = !string.IsNullOrWhiteSpace(rev.MainItem) ? $"  ·  <b>{Escape(rev.MainItem)}</b>" : "";
        string tagPart = tags.Count > 0 ? $"  <color={theme.WarningHex}>[{string.Join("] [", tags)}]</color>" : "";

        var block = new GameObject("ReviewRow");
        block.transform.SetParent(parent, false);
        var vlg = block.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 8, 9);
        vlg.spacing = 3f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var headTxt = CreateText("Head", block.transform,
            $"<color={ToHex(scoreColor)}><b>{rev.Score:0.0} / 5</b></color>  <color={theme.MutedHex}>·  Day {rev.Day}</color>{itemPart}{tagPart}",
            12.5f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
        headTxt.enableWordWrapping = true;

        if (!string.IsNullOrWhiteSpace(rev.Text))
        {
            var bodyTxt = CreateText("Body", block.transform, Escape(rev.Text), 12.5f, FontStyles.Normal, theme.TextSecondary, bodyFont, TextAlignmentOptions.TopLeft);
            bodyTxt.enableWordWrapping = true;
        }

        CreateDivider(parent, theme.BorderSubtle);
    }

    public static void CreateModuleRow(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, GreenhouseModuleSnapshot mod)
    {
        Color barColor = !mod.IsPlanted ? theme.Warning : mod.ReadyForHarvest ? theme.Good : theme.Accent;

        var block = new GameObject($"Mod_{mod.ModuleName}");
        block.transform.SetParent(parent, false);
        var vlg = block.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 8, 10);
        vlg.spacing = 5f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        string statusText = !mod.IsPlanted
            ? $"<color={theme.WarningHex}><b>[EMPTY]</b></color>"
            : mod.ReadyForHarvest
                ? $"<color={theme.GoodHex}><b>[READY 100%]</b></color>  <b>{Escape(mod.PlantedCropName)}</b>"
                : $"<b>{Escape(mod.PlantedCropName)}</b>  <color={theme.MutedHex}>({mod.GrowthProgress * 100:0}%)</color>";

        var topTxt = CreateText("Top", block.transform, $"<b>{Escape(mod.ModuleName)}</b>  ·  {statusText}", 13f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
        topTxt.enableWordWrapping = true;

        float ratio = mod.IsPlanted ? Mathf.Clamp01(mod.ReadyForHarvest ? 1f : mod.GrowthProgress) : 0f;
        CreateProgressBar(block.transform, theme.BarTrack, barColor, ratio, 6f);

        string autoFlags =
            $"<color={(mod.AutoHarvest ? theme.GoodHex : theme.MutedHex)}>[AUTO-H:{(mod.AutoHarvest ? "ON" : "OFF")}]</color>  " +
            $"<color={(mod.AutoPlant ? theme.GoodHex : theme.MutedHex)}>[AUTO-P:{(mod.AutoPlant ? "ON" : "OFF")}]</color>" +
            (mod.AutoPlant && mod.AvailableSeeds == 0 ? $"  <color={theme.CriticalHex}>[NO SEEDS]</color>" : "");

        var metaTxt = CreateText("Meta", block.transform,
            $"<color={theme.MutedHex}>Speed {mod.GrowthSpeedPercent}%  ·  Env {mod.ConditionFactor * 100:0}%  ·  Seeds {mod.AvailableSeeds}</color>   {autoFlags}",
            12f, FontStyles.Normal, theme.TextSecondary, bodyFont, TextAlignmentOptions.TopLeft);
        metaTxt.enableWordWrapping = true;

        CreateDivider(parent, theme.BorderSubtle);
    }

    public static void CreateKeyValueBlock(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, params (string Key, string Value)[] pairs)
    {
        var box = CreateRoundedPanel("KeyValueBlock", parent, theme.BgCard, 6);
        var vlg = box.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(12, 12, 9, 9);
        vlg.spacing = 4f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        foreach (var (key, val) in pairs)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                var note = CreateText("Note", box.transform, val, 12f, FontStyles.Normal, theme.TextSecondary, bodyFont, TextAlignmentOptions.TopLeft);
                note.enableWordWrapping = true;
                continue;
            }

            var line = CreateText("KV", box.transform, $"<color={theme.MutedHex}>{Escape(key)}:</color>  {val}", 12f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
            line.enableWordWrapping = true;
        }
    }

    public static void CreateMessageBlock(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, Color tagColor, string tag, string title, string detail)
    {
        var box = CreateRoundedPanel("MessageBlock", parent, theme.BgCard, 6);
        var vlg = box.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(14, 14, 12, 12);
        vlg.spacing = 4f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var head = CreateText("Head", box.transform, $"<color={ToHex(tagColor)}><b>[{Escape(tag)}]</b></color>  <b>{Escape(title)}</b>", 13.5f, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
        head.enableWordWrapping = true;

        if (!string.IsNullOrWhiteSpace(detail))
        {
            var body = CreateText("Detail", box.transform, Escape(detail), 12.5f, FontStyles.Normal, theme.TextSecondary, bodyFont, TextAlignmentOptions.TopLeft);
            body.enableWordWrapping = true;
        }
    }

    public static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i).gameObject;
            child.SetActive(false);
            UnityEngine.Object.Destroy(child);
        }
    }

    public static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    public static void BindClick(Button btn, Action handler)
    {
        btn.onClick.AddListener((UnityAction)handler);
    }

    public static string ToHex(Color c)
    {
        int r = Math.Clamp((int)Math.Round(c.r * 255f), 0, 255);
        int g = Math.Clamp((int)Math.Round(c.g * 255f), 0, 255);
        int b = Math.Clamp((int)Math.Round(c.b * 255f), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static string Escape(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Replace("<", "\u2039").Replace(">", "\u203A");
    }
}
