using TMPro;
using UnityEngine;

namespace NivalisAnalyst.Plugin.UI;

public sealed class AnalystTheme
{
    public string Name { get; init; } = "Cyan";

    public Color BgBackdrop { get; init; }
    public Color BgWindow { get; init; }
    public Color BgHeader { get; init; }
    public Color BgSurface { get; init; }
    public Color BgCard { get; init; }
    public Color BgCardAlt { get; init; }
    public Color BgButton { get; init; }
    public Color BgButtonClose { get; init; }
    public Color Border { get; init; }
    public Color BorderSubtle { get; init; }

    public Color Accent { get; init; }
    public Color AccentDim { get; init; }
    public Color GreenhouseAccent { get; init; }
    public Color GreenhouseAccentDim { get; init; }

    public Color TextPrimary { get; init; }
    public Color TextSecondary { get; init; }
    public Color TextMuted { get; init; }

    public Color Good { get; init; }
    public Color Warning { get; init; }
    public Color Critical { get; init; }
    public Color Info { get; init; }

    public Color BarTrack { get; init; }
    public Color ScrollbarTrack { get; init; }
    public Color ScrollbarHandle { get; init; }

    public string AccentHex => "#" + ColorUtility.ToHtmlStringRGB(Accent);
    public string GoodHex => "#" + ColorUtility.ToHtmlStringRGB(Good);
    public string WarningHex => "#" + ColorUtility.ToHtmlStringRGB(Warning);
    public string CriticalHex => "#" + ColorUtility.ToHtmlStringRGB(Critical);
    public string InfoHex => "#" + ColorUtility.ToHtmlStringRGB(Info);
    public string MutedHex => "#" + ColorUtility.ToHtmlStringRGB(TextMuted);
    public string SecondaryHex => "#" + ColorUtility.ToHtmlStringRGB(TextSecondary);

    public static readonly AnalystTheme Cyan = new()
    {
        Name = "Cyan",
        BgBackdrop = new Color(0.01f, 0.02f, 0.05f, 0.58f),
        BgWindow = new Color(0.045f, 0.068f, 0.11f, 0.97f),
        BgHeader = new Color(0.028f, 0.046f, 0.082f, 0.99f),
        BgSurface = new Color(0.058f, 0.088f, 0.14f, 0.94f),
        BgCard = new Color(0.075f, 0.112f, 0.175f, 0.96f),
        BgCardAlt = new Color(0.092f, 0.138f, 0.21f, 0.96f),
        BgButton = new Color(0.105f, 0.165f, 0.25f, 1f),
        BgButtonClose = new Color(0.45f, 0.14f, 0.19f, 1f),
        Border = new Color(0.20f, 0.78f, 0.94f, 0.72f),
        BorderSubtle = new Color(0.22f, 0.42f, 0.56f, 0.35f),
        Accent = new Color(0.26f, 0.87f, 0.98f, 1f),
        AccentDim = new Color(0.06f, 0.38f, 0.52f, 1f),
        GreenhouseAccent = new Color(0.32f, 0.88f, 0.58f, 1f),
        GreenhouseAccentDim = new Color(0.09f, 0.42f, 0.29f, 1f),
        TextPrimary = new Color(0.93f, 0.97f, 1f, 1f),
        TextSecondary = new Color(0.76f, 0.85f, 0.92f, 1f),
        TextMuted = new Color(0.55f, 0.67f, 0.77f, 1f),
        Good = new Color(0.34f, 0.89f, 0.58f, 1f),
        Warning = new Color(0.97f, 0.78f, 0.34f, 1f),
        Critical = new Color(0.98f, 0.38f, 0.42f, 1f),
        Info = new Color(0.44f, 0.81f, 0.98f, 1f),
        BarTrack = new Color(0.13f, 0.19f, 0.28f, 0.95f),
        ScrollbarTrack = new Color(0.04f, 0.06f, 0.10f, 0.7f),
        ScrollbarHandle = new Color(0.24f, 0.66f, 0.82f, 0.75f)
    };

    public static readonly AnalystTheme Amber = new()
    {
        Name = "Amber",
        BgBackdrop = new Color(0.03f, 0.02f, 0.01f, 0.60f),
        BgWindow = new Color(0.085f, 0.068f, 0.052f, 0.97f),
        BgHeader = new Color(0.062f, 0.048f, 0.036f, 0.99f),
        BgSurface = new Color(0.11f, 0.088f, 0.066f, 0.94f),
        BgCard = new Color(0.135f, 0.108f, 0.082f, 0.96f),
        BgCardAlt = new Color(0.165f, 0.132f, 0.098f, 0.96f),
        BgButton = new Color(0.19f, 0.15f, 0.108f, 1f),
        BgButtonClose = new Color(0.48f, 0.16f, 0.14f, 1f),
        Border = new Color(0.96f, 0.68f, 0.24f, 0.72f),
        BorderSubtle = new Color(0.55f, 0.40f, 0.22f, 0.35f),
        Accent = new Color(0.98f, 0.73f, 0.28f, 1f),
        AccentDim = new Color(0.48f, 0.30f, 0.08f, 1f),
        GreenhouseAccent = new Color(0.46f, 0.88f, 0.48f, 1f),
        GreenhouseAccentDim = new Color(0.14f, 0.40f, 0.18f, 1f),
        TextPrimary = new Color(0.99f, 0.96f, 0.91f, 1f),
        TextSecondary = new Color(0.88f, 0.81f, 0.71f, 1f),
        TextMuted = new Color(0.68f, 0.59f, 0.49f, 1f),
        Good = new Color(0.44f, 0.86f, 0.48f, 1f),
        Warning = new Color(0.99f, 0.76f, 0.26f, 1f),
        Critical = new Color(0.98f, 0.36f, 0.32f, 1f),
        Info = new Color(0.95f, 0.78f, 0.44f, 1f),
        BarTrack = new Color(0.22f, 0.17f, 0.12f, 0.95f),
        ScrollbarTrack = new Color(0.06f, 0.045f, 0.03f, 0.7f),
        ScrollbarHandle = new Color(0.82f, 0.56f, 0.20f, 0.78f)
    };

    public static readonly AnalystTheme Emerald = new()
    {
        Name = "Emerald",
        BgBackdrop = new Color(0.01f, 0.03f, 0.02f, 0.58f),
        BgWindow = new Color(0.042f, 0.082f, 0.064f, 0.97f),
        BgHeader = new Color(0.028f, 0.058f, 0.044f, 0.99f),
        BgSurface = new Color(0.055f, 0.105f, 0.082f, 0.94f),
        BgCard = new Color(0.072f, 0.132f, 0.102f, 0.96f),
        BgCardAlt = new Color(0.092f, 0.162f, 0.125f, 0.96f),
        BgButton = new Color(0.11f, 0.195f, 0.148f, 1f),
        BgButtonClose = new Color(0.45f, 0.15f, 0.18f, 1f),
        Border = new Color(0.26f, 0.88f, 0.58f, 0.70f),
        BorderSubtle = new Color(0.22f, 0.50f, 0.36f, 0.35f),
        Accent = new Color(0.32f, 0.92f, 0.62f, 1f),
        AccentDim = new Color(0.08f, 0.42f, 0.26f, 1f),
        GreenhouseAccent = new Color(0.45f, 0.94f, 0.68f, 1f),
        GreenhouseAccentDim = new Color(0.11f, 0.48f, 0.30f, 1f),
        TextPrimary = new Color(0.92f, 0.99f, 0.95f, 1f),
        TextSecondary = new Color(0.75f, 0.89f, 0.81f, 1f),
        TextMuted = new Color(0.54f, 0.71f, 0.61f, 1f),
        Good = new Color(0.36f, 0.92f, 0.58f, 1f),
        Warning = new Color(0.96f, 0.80f, 0.34f, 1f),
        Critical = new Color(0.98f, 0.40f, 0.42f, 1f),
        Info = new Color(0.44f, 0.88f, 0.80f, 1f),
        BarTrack = new Color(0.11f, 0.21f, 0.16f, 0.95f),
        ScrollbarTrack = new Color(0.03f, 0.06f, 0.045f, 0.7f),
        ScrollbarHandle = new Color(0.26f, 0.74f, 0.50f, 0.78f)
    };

    public static readonly AnalystTheme Magenta = new()
    {
        Name = "Magenta",
        BgBackdrop = new Color(0.03f, 0.01f, 0.04f, 0.58f),
        BgWindow = new Color(0.072f, 0.052f, 0.105f, 0.97f),
        BgHeader = new Color(0.052f, 0.034f, 0.078f, 0.99f),
        BgSurface = new Color(0.095f, 0.068f, 0.138f, 0.94f),
        BgCard = new Color(0.118f, 0.084f, 0.168f, 0.96f),
        BgCardAlt = new Color(0.146f, 0.104f, 0.205f, 0.96f),
        BgButton = new Color(0.17f, 0.12f, 0.24f, 1f),
        BgButtonClose = new Color(0.50f, 0.13f, 0.24f, 1f),
        Border = new Color(0.92f, 0.36f, 0.78f, 0.70f),
        BorderSubtle = new Color(0.52f, 0.28f, 0.58f, 0.36f),
        Accent = new Color(0.96f, 0.42f, 0.84f, 1f),
        AccentDim = new Color(0.42f, 0.12f, 0.38f, 1f),
        GreenhouseAccent = new Color(0.36f, 0.90f, 0.66f, 1f),
        GreenhouseAccentDim = new Color(0.10f, 0.42f, 0.30f, 1f),
        TextPrimary = new Color(0.98f, 0.94f, 1f, 1f),
        TextSecondary = new Color(0.84f, 0.76f, 0.90f, 1f),
        TextMuted = new Color(0.64f, 0.55f, 0.73f, 1f),
        Good = new Color(0.36f, 0.90f, 0.64f, 1f),
        Warning = new Color(0.98f, 0.78f, 0.34f, 1f),
        Critical = new Color(0.99f, 0.36f, 0.48f, 1f),
        Info = new Color(0.76f, 0.62f, 0.99f, 1f),
        BarTrack = new Color(0.18f, 0.13f, 0.25f, 0.95f),
        ScrollbarTrack = new Color(0.05f, 0.03f, 0.07f, 0.7f),
        ScrollbarHandle = new Color(0.78f, 0.32f, 0.68f, 0.78f)
    };

    public static readonly AnalystTheme[] All = { Cyan, Amber, Emerald, Magenta };

    public static AnalystTheme FromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Cyan;
        return All.FirstOrDefault(t => string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Cyan;
    }

    public static AnalystTheme Next(string? currentName)
    {
        int idx = Array.FindIndex(All, t => string.Equals(t.Name, currentName, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return Amber;
        return All[(idx + 1) % All.Length];
    }

    private static TMP_FontAsset? _cachedTitleFont;
    private static TMP_FontAsset? _cachedBodyFont;
    private static bool _fontsSearched;

    public static TMP_FontAsset? FindBodyFont()
    {
        EnsureFonts();
        return _cachedBodyFont ?? _cachedTitleFont;
    }

    public static TMP_FontAsset? FindTitleFont()
    {
        EnsureFonts();
        return _cachedTitleFont ?? _cachedBodyFont;
    }

    private static void EnsureFonts()
    {
        if (_fontsSearched && _cachedBodyFont != null) return;
        _fontsSearched = true;

        try
        {
            if (TMP_Settings.defaultFontAsset != null)
                _cachedBodyFont = TMP_Settings.defaultFontAsset;
        }
        catch { }

        try
        {
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            if (fonts != null && fonts.Length > 0)
            {
                foreach (var f in fonts)
                {
                    if (f == null) continue;
                    string n = f.name ?? "";
                    if (_cachedBodyFont == null && !n.Contains("Title", StringComparison.OrdinalIgnoreCase))
                        _cachedBodyFont = f;

                    if (_cachedTitleFont == null &&
                        (n.Contains("Title", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Display", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Bold", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Header", StringComparison.OrdinalIgnoreCase)))
                    {
                        _cachedTitleFont = f;
                    }
                }

                _cachedBodyFont ??= fonts[0];
                _cachedTitleFont ??= _cachedBodyFont;
            }
        }
        catch { }
    }

    public static Sprite? FindNativeSprite(string partialName)
    {
        try
        {
            var sprites = Resources.FindObjectsOfTypeAll<Sprite>();
            if (sprites == null) return null;
            for (int i = 0; i < sprites.Length; i++)
            {
                var sp = sprites[i];
                if (sp != null && !string.IsNullOrEmpty(sp.name) &&
                    sp.name.Contains(partialName, StringComparison.OrdinalIgnoreCase))
                {
                    return sp;
                }
            }
        }
        catch { }
        return null;
    }

    public Color ColorForScore(int score)
        => score >= 80 ? Good : score >= 60 ? Warning : Critical;
}
