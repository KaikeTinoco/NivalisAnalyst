using NivalisAnalyst.Core.Models;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace NivalisAnalyst.Plugin.UI;

public sealed class KpiCardWidgets
{
    public Image CardBg { get; init; } = null!;
    public Image AccentBar { get; init; } = null!;
    public TextMeshProUGUI LabelText { get; init; } = null!;
    public TextMeshProUGUI ValueText { get; init; } = null!;
    public TextMeshProUGUI SubText { get; init; } = null!;
    public Image TrackBg { get; init; } = null!;
    public Image FillBar { get; init; } = null!;
}

public sealed class ScrollViewWidgets
{
    public GameObject Root { get; init; } = null!;
    public Image Bg { get; init; } = null!;
    public RectTransform Content { get; init; } = null!;
    public ScrollRect Scroll { get; init; } = null!;
    public Image TrackBg { get; init; } = null!;
    public Image HandleBg { get; init; } = null!;
}

/// <summary>
/// Procedural 9-slice sprite generator and reusable uGUI widget builders.
/// Keeps all allocations minimal and uses HideAndDontSave for procedural assets.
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

    public static Sprite GetRoundedOutline(int radius = 8, int thickness = 2)
    {
        radius = Math.Clamp(radius, 2, 14);
        thickness = Math.Clamp(thickness, 1, 4);
        string key = $"outline_{radius}_{thickness}";
        if (SpriteCache.TryGetValue(key, out var cached) && cached != null)
            return cached;

        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float outer = RoundedRectAlpha(x + 0.5f, y + 0.5f, size, size, radius);
                float inner = RoundedRectAlpha(
                    x + 0.5f - thickness,
                    y + 0.5f - thickness,
                    size - thickness * 2f,
                    size - thickness * 2f,
                    Math.Max(1f, radius - thickness));
                float a = Mathf.Clamp01(outer - inner);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();

        float border = Math.Clamp(radius + thickness + 1, 4, 14);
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
        // If inside inner rectangle, distance is 0 -> alpha 1.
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
        tmp.enableWordWrapping = true;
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
        float fontSize = 14f,
        int radius = 6)
    {
        var go = CreateRoundedPanel(name, parent, bgColor, radius);
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, height);

        var img = go.GetComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;

        var colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.22f, 1.22f, 1.22f, 1f);
        colors.pressedColor = new Color(0.80f, 0.80f, 0.80f, 1f);
        colors.selectedColor = Color.white;
        btn.colors = colors;

        var label = CreateText("Label", go.transform, labelText, fontSize, FontStyles.Bold, textColor, font, TextAlignmentOptions.Center);
        label.enableWordWrapping = false;
        Stretch(label.rectTransform, 6f, 6f, 2f, 2f);
        label.raycastTarget = false;

        return (btn, label, img);
    }

    public static KpiCardWidgets CreateKpiCard(Transform parent, AnalystTheme theme, TMP_FontAsset? titleFont, TMP_FontAsset? bodyFont, string label)
    {
        var cardGo = CreateRoundedPanel($"KPI_{label}", parent, theme.BgCard, 8);
        var le = cardGo.AddComponent<LayoutElement>();
        le.flexibleWidth = 1f;
        le.preferredHeight = 76f;

        var accentBar = CreateFlatPanel("TopBar", cardGo.transform, theme.Accent).GetComponent<Image>();
        var accentRt = accentBar.rectTransform;
        accentRt.anchorMin = new Vector2(0f, 1f);
        accentRt.anchorMax = new Vector2(1f, 1f);
        accentRt.pivot = new Vector2(0.5f, 1f);
        accentRt.offsetMin = new Vector2(10f, -3f);
        accentRt.offsetMax = new Vector2(-10f, 0f);

        var labelText = CreateText("Label", cardGo.transform, label.ToUpperInvariant(), 11f, FontStyles.Bold, theme.TextMuted, bodyFont);
        labelText.enableWordWrapping = false;
        Place(labelText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), 14f, 14f, 9f, 16f);

        var valueText = CreateText("Value", cardGo.transform, "--", 21f, FontStyles.Bold, theme.TextPrimary, titleFont);
        valueText.enableWordWrapping = false;
        Place(valueText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), 14f, 14f, 26f, 28f);

        var subText = CreateText("Sub", cardGo.transform, "", 11.5f, FontStyles.Normal, theme.TextSecondary, bodyFont);
        subText.enableWordWrapping = false;
        Place(subText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), 14f, 14f, 11f, 16f);

        var trackGo = CreateRoundedPanel("Track", cardGo.transform, theme.BarTrack, 3);
        var trackRt = trackGo.GetComponent<RectTransform>();
        trackRt.anchorMin = new Vector2(0f, 0f);
        trackRt.anchorMax = new Vector2(1f, 0f);
        trackRt.pivot = new Vector2(0.5f, 0f);
        trackRt.offsetMin = new Vector2(14f, 6f);
        trackRt.offsetMax = new Vector2(-14f, 10f);

        var fillGo = CreateRoundedPanel("Fill", trackGo.transform, theme.Accent, 3);
        var fillRt = fillGo.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(0.5f, 1f);
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;

        return new KpiCardWidgets
        {
            CardBg = cardGo.GetComponent<Image>(),
            AccentBar = accentBar,
            LabelText = labelText,
            ValueText = valueText,
            SubText = subText,
            TrackBg = trackGo.GetComponent<Image>(),
            FillBar = fillGo.GetComponent<Image>()
        };
    }

    public static void SetKpiCard(KpiCardWidgets card, string label, string value, string sub, float barRatio, Color accentColor, AnalystTheme theme)
    {
        card.LabelText.text = label.ToUpperInvariant();
        card.LabelText.color = theme.TextMuted;
        card.ValueText.text = value;
        card.ValueText.color = theme.TextPrimary;
        card.SubText.text = sub;
        card.SubText.color = theme.TextSecondary;
        card.CardBg.color = theme.BgCard;
        card.AccentBar.color = accentColor;
        card.TrackBg.color = theme.BarTrack;
        card.FillBar.color = accentColor;

        var fillRt = card.FillBar.rectTransform;
        float clamped = Mathf.Clamp01(barRatio);
        fillRt.anchorMax = new Vector2(clamped, 1f);
    }

    public static ScrollViewWidgets CreateScrollViewWithBar(string name, Transform parent, AnalystTheme theme, int spacing = 8)
    {
        var scrollGo = CreateRoundedPanel(name, parent, theme.BgSurface, 8);
        var scroll = scrollGo.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.scrollSensitivity = 36f;
        scroll.movementType = ScrollRect.MovementType.Clamped;

        var viewportGo = new GameObject("Viewport");
        viewportGo.transform.SetParent(scrollGo.transform, false);
        var viewportRt = viewportGo.AddComponent<RectTransform>();
        Stretch(viewportRt, 10f, 18f, 10f, 10f);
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
        vlg.padding = new RectOffset(2, 4, 2, 12);

        var csf = contentGo.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Visible rounded vertical scrollbar on right edge
        var barGo = CreateRoundedPanel("Scrollbar", scrollGo.transform, theme.ScrollbarTrack, 4);
        var barRt = barGo.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(1f, 0f);
        barRt.anchorMax = new Vector2(1f, 1f);
        barRt.pivot = new Vector2(1f, 0.5f);
        barRt.offsetMin = new Vector2(-13f, 10f);
        barRt.offsetMax = new Vector2(-5f, -10f);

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
            Content = contentRt,
            Scroll = scroll,
            TrackBg = barGo.GetComponent<Image>(),
            HandleBg = handleGo.GetComponent<Image>()
        };
    }

    public static void CreateSectionHeader(Transform parent, AnalystTheme theme, TMP_FontAsset? titleFont, string title)
    {
        var go = new GameObject($"Header_{title}");
        go.transform.SetParent(parent, false);
        var le = go.AddComponent<LayoutElement>();
        le.preferredHeight = 26f;

        var text = CreateText("Title", go.transform, title.ToUpperInvariant(), 12.5f, FontStyles.Bold, theme.Accent, titleFont);
        text.enableWordWrapping = false;
        Stretch(text.rectTransform, 2f, 2f, 2f, 4f);

        var line = CreateFlatPanel("Underline", go.transform, theme.BorderSubtle);
        var lineRt = line.GetComponent<RectTransform>();
        lineRt.anchorMin = new Vector2(0f, 0f);
        lineRt.anchorMax = new Vector2(1f, 0f);
        lineRt.offsetMin = new Vector2(2f, 0f);
        lineRt.offsetMax = new Vector2(-2f, 1.5f);
    }

    public static void CreatePillarBarRow(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, string label, int score, string summary)
    {
        var row = CreateRoundedPanel($"Pillar_{label}", parent, theme.BgCard, 6);
        var le = row.AddComponent<LayoutElement>();
        le.preferredHeight = 46f;

        Color barColor = theme.ColorForScore(score);

        var nameText = CreateText("Name", row.transform, label, 13f, FontStyles.Bold, theme.TextPrimary, bodyFont);
        nameText.enableWordWrapping = false;
        Place(nameText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), 10f, 58f, 6f, 18f);

        var scoreText = CreateText("Score", row.transform, $"{score}", 14f, FontStyles.Bold, barColor, bodyFont, TextAlignmentOptions.MidlineRight);
        scoreText.enableWordWrapping = false;
        Place(scoreText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), 0f, 0f, 5f, 19f);
        scoreText.rectTransform.anchoredPosition = new Vector2(-10f, -5f);
        scoreText.rectTransform.sizeDelta = new Vector2(46f, 19f);

        var trackGo = CreateRoundedPanel("Track", row.transform, theme.BarTrack, 3);
        var trackRt = trackGo.GetComponent<RectTransform>();
        trackRt.anchorMin = new Vector2(0f, 0f);
        trackRt.anchorMax = new Vector2(1f, 0f);
        trackRt.offsetMin = new Vector2(10f, 17f);
        trackRt.offsetMax = new Vector2(-10f, 23f);

        var fillGo = CreateRoundedPanel("Fill", trackGo.transform, barColor, 3);
        var fillRt = fillGo.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(Mathf.Clamp01(score / 100f), 1f);
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;

        var sumText = CreateText("Summary", row.transform, summary, 11f, FontStyles.Normal, theme.TextMuted, bodyFont);
        sumText.enableWordWrapping = false;
        Place(sumText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), 10f, 10f, 2f, 14f);
    }

    public static void CreateMeterRow(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, string label, float current, float target, float maxScale, string unit)
    {
        var row = CreateRoundedPanel($"Meter_{label}", parent, theme.BgCard, 6);
        var le = row.AddComponent<LayoutElement>();
        le.preferredHeight = 42f;

        float curRatio = maxScale > 0f ? Mathf.Clamp01(current / maxScale) : 0f;
        float tgtRatio = maxScale > 0f ? Mathf.Clamp01(target / maxScale) : 0f;
        float diff = Math.Abs(current - target) / Math.Max(1f, maxScale);
        Color barColor = diff < 0.10f ? theme.Good : diff < 0.25f ? theme.Warning : theme.Critical;

        var nameText = CreateText("Name", row.transform, $"{label}", 12.5f, FontStyles.Bold, theme.TextPrimary, bodyFont);
        nameText.enableWordWrapping = false;
        Place(nameText.rectTransform, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), 10f, 4f, 6f, 16f);

        var valText = CreateText("Val", row.transform, $"{current:0.#}{unit}  ->  <color={theme.AccentHex}>{target:0.#}{unit}</color>", 11.5f, FontStyles.Bold, theme.TextSecondary, bodyFont, TextAlignmentOptions.MidlineRight);
        valText.enableWordWrapping = false;
        Place(valText.rectTransform, new Vector2(0.4f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), 4f, 10f, 6f, 16f);

        var trackGo = CreateRoundedPanel("Track", row.transform, theme.BarTrack, 3);
        var trackRt = trackGo.GetComponent<RectTransform>();
        trackRt.anchorMin = new Vector2(0f, 0f);
        trackRt.anchorMax = new Vector2(1f, 0f);
        trackRt.offsetMin = new Vector2(10f, 9f);
        trackRt.offsetMax = new Vector2(-10f, 16f);

        var fillGo = CreateRoundedPanel("Fill", trackGo.transform, barColor, 3);
        var fillRt = fillGo.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(curRatio, 1f);
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;

        // Vertical marker showing the optimal target on the bar
        var marker = CreateFlatPanel("TargetMarker", trackGo.transform, theme.TextPrimary);
        var mRt = marker.GetComponent<RectTransform>();
        mRt.anchorMin = new Vector2(tgtRatio, 0f);
        mRt.anchorMax = new Vector2(tgtRatio, 1f);
        mRt.offsetMin = new Vector2(-1.5f, -3f);
        mRt.offsetMax = new Vector2(1.5f, 3f);
    }

    public static void CreateFindingCard(
        Transform parent,
        AnalystTheme theme,
        TMP_FontAsset? bodyFont,
        FindingSeverity severity,
        string title,
        string evidence,
        string recommendation)
    {
        Color stripe = severity switch
        {
            FindingSeverity.Critical => theme.Critical,
            FindingSeverity.Warning => theme.Warning,
            FindingSeverity.Opportunity => theme.Good,
            _ => theme.Info
        };
        string badge = severity switch
        {
            FindingSeverity.Critical => "CRITICAL",
            FindingSeverity.Warning => "WARNING",
            FindingSeverity.Opportunity => "OPPORTUNITY",
            _ => "INFO"
        };

        var body = $"<color={ToHex(stripe)}><b>[{badge}]</b></color>  <b>{Escape(title)}</b>";
        if (!string.IsNullOrWhiteSpace(evidence))
            body += $"\n<color={theme.SecondaryHex}>{Escape(evidence)}</color>";
        if (!string.IsNullOrWhiteSpace(recommendation))
            body += $"\n<color={theme.AccentHex}><b>></b></color> {Escape(recommendation)}";

        CreateStripedCard(parent, theme, bodyFont, stripe, body, 13f);
    }

    public static void CreateReviewCard(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, ReviewSnapshot rev)
    {
        Color stripe = rev.Positive ? theme.Good : theme.Critical;
        int filled = Math.Clamp((int)Math.Round(rev.Score), 0, 5);
        string stars = new string('★', filled) + new string('☆', 5 - filled);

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

        string body = $"<color={ToHex(stripe)}><b>{stars} {rev.Score:0.0}</b></color>  <color={theme.MutedHex}>Day {rev.Day}</color>{itemPart}{tagPart}";
        if (!string.IsNullOrWhiteSpace(rev.Text))
            body += $"\n<color={theme.SecondaryHex}>{Escape(rev.Text)}</color>";

        CreateStripedCard(parent, theme, bodyFont, stripe, body, 12.5f);
    }

    public static void CreateModuleCard(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, GreenhouseModuleSnapshot mod)
    {
        Color stripe = !mod.IsPlanted ? theme.Warning : mod.ReadyForHarvest ? theme.Good : theme.Accent;

        var card = CreateRoundedPanel($"Mod_{mod.ModuleName}", parent, theme.BgCard, 6);
        var vlg = card.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(14, 12, 8, 8);
        vlg.spacing = 5f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        AddLeftStripe(card.transform, stripe);

        string statusText = !mod.IsPlanted
            ? $"<color={theme.WarningHex}>[EMPTY]</color>"
            : mod.ReadyForHarvest
                ? $"<color={theme.GoodHex}>[READY 100%]</color> <b>{Escape(mod.PlantedCropName)}</b>"
                : $"<b>{Escape(mod.PlantedCropName)}</b> <color={theme.MutedHex}>({mod.GrowthProgress * 100:0}%)</color>";

        string autoPills =
            $"<color={(mod.AutoHarvest ? theme.GoodHex : theme.MutedHex)}>[AUTO-H:{(mod.AutoHarvest ? "ON" : "OFF")}]</color> " +
            $"<color={(mod.AutoPlant ? theme.GoodHex : theme.MutedHex)}>[AUTO-P:{(mod.AutoPlant ? "ON" : "OFF")}]</color>" +
            (mod.AutoPlant && mod.AvailableSeeds == 0 ? $" <color={theme.CriticalHex}>[NO SEEDS]</color>" : "");

        var topTxt = CreateText("Top", card.transform, $"<b>{Escape(mod.ModuleName)}</b>  —  {statusText}", 13f, FontStyles.Normal, theme.TextPrimary, bodyFont);
        topTxt.enableWordWrapping = true;

        // Growth progress bar
        var barWrap = new GameObject("BarWrap");
        barWrap.transform.SetParent(card.transform, false);
        var barLe = barWrap.AddComponent<LayoutElement>();
        barLe.preferredHeight = 7f;
        barLe.minHeight = 7f;

        var trackGo = CreateRoundedPanel("Track", barWrap.transform, theme.BarTrack, 3);
        Stretch(trackGo.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);
        var fillGo = CreateRoundedPanel("Fill", trackGo.transform, stripe, 3);
        var fRt = fillGo.GetComponent<RectTransform>();
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = new Vector2(mod.IsPlanted ? Mathf.Clamp01(mod.ReadyForHarvest ? 1f : mod.GrowthProgress) : 0f, 1f);
        fRt.offsetMin = Vector2.zero;
        fRt.offsetMax = Vector2.zero;

        var metaTxt = CreateText("Meta", card.transform,
            $"<color={theme.MutedHex}>Speed {mod.GrowthSpeedPercent}%  ·  Env {mod.ConditionFactor * 100:0}%  ·  Seeds {mod.AvailableSeeds}</color>   {autoPills}",
            11.5f, FontStyles.Normal, theme.TextSecondary, bodyFont);
        metaTxt.enableWordWrapping = true;
    }

    public static void CreateCompactInfoCard(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, Color stripe, string richBody, float fontSize = 12.5f)
    {
        CreateStripedCard(parent, theme, bodyFont, stripe, richBody, fontSize);
    }

    private static void CreateStripedCard(Transform parent, AnalystTheme theme, TMP_FontAsset? bodyFont, Color stripe, string richBody, float fontSize)
    {
        var card = CreateRoundedPanel("Card", parent, theme.BgCard, 6);
        var vlg = card.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(14, 12, 8, 8);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        AddLeftStripe(card.transform, stripe);

        var txt = CreateText("Body", card.transform, richBody, fontSize, FontStyles.Normal, theme.TextPrimary, bodyFont, TextAlignmentOptions.TopLeft);
        txt.enableWordWrapping = true;
        txt.raycastTarget = false;
    }

    private static void AddLeftStripe(Transform cardTransform, Color stripe)
    {
        var strip = CreateFlatPanel("Stripe", cardTransform, stripe);
        var le = strip.AddComponent<LayoutElement>();
        le.ignoreLayout = true;
        var rt = strip.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.offsetMin = new Vector2(0f, 4f);
        rt.offsetMax = new Vector2(4f, -4f);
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

    public static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, float left, float right, float top, float height)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.offsetMin = new Vector2(left, -(top + height));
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
