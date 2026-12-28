using TMPro;
using UnityEngine;

namespace NivalisAnalyst.Plugin.UI;

public sealed class AnalystTheme
{
    public string Name { get; init; } = "Obsidian";

    public Color BgBackdrop { get; init; }
    public Color BgWindow { get; init; }
    public Color BgHeader { get; init; }
    public Color BgVerdict { get; init; }
    public Color BgSurface { get; init; }
    public Color BgCard { get; init; }
    public Color BgRowAlt { get; init; }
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

    public string AccentHex => UiKit.ToHex(Accent);
    public string GoodHex => UiKit.ToHex(Good);
    public string WarningHex => UiKit.ToHex(Warning);
    public string CriticalHex => UiKit.ToHex(Critical);
    public string InfoHex => UiKit.ToHex(Info);
    public string MutedHex => UiKit.ToHex(TextMuted);
    public string SecondaryHex => UiKit.ToHex(TextSecondary);

    /// <summary>
    /// Pure C# hex color parser. Avoids UnityEngine.ColorUtility which is stripped by IL2CPP.
    /// </summary>
    private static Color Hex(string hex, float alpha = 1f)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return new Color(1f, 1f, 1f, alpha);

        string h = hex.Trim();
        if (h.StartsWith('#'))
            h = h[1..];

        if (h.Length != 6)
            return new Color(1f, 1f, 1f, alpha);

        int r = Convert.ToInt32(h.Substring(0, 2), 16);
        int g = Convert.ToInt32(h.Substring(2, 2), 16);
        int b = Convert.ToInt32(h.Substring(4, 2), 16);
        return new Color(r / 255f, g / 255f, b / 255f, alpha);
    }

    public static readonly AnalystTheme Obsidian = new()
    {
        Name = "Obsidian",
        BgBackdrop = Hex("#07080A", 0.55f),
        BgWindow = Hex("#121417", 0.96f),
        BgHeader = Hex("#0D0F12", 0.98f),
        BgVerdict = Hex("#15181C", 0.96f),
        BgSurface = Hex("#181B20", 0.95f),
        BgCard = Hex("#1E2229", 0.95f),
        BgRowAlt = Hex("#1B1F26", 0.90f),
        BgButton = Hex("#232830", 1f),
        BgButtonClose = Hex("#5C2229", 1f),
        Border = Hex("#38424F", 0.85f),
        BorderSubtle = Hex("#2A313C", 0.75f),
        Accent = Hex("#68D2E8"),
        AccentDim = Hex("#1D4E5F"),
        GreenhouseAccent = Hex("#5FD99A"),
        GreenhouseAccentDim = Hex("#1B5139"),
        TextPrimary = Hex("#F0F3F7"),
        TextSecondary = Hex("#C6D0DC"),
        TextMuted = Hex("#94A3B4"),
        Good = Hex("#5CD68D"),
        Warning = Hex("#F2BE52"),
        Critical = Hex("#F87272"),
        Info = Hex("#7BC4FA"),
        BarTrack = Hex("#272D36"),
        ScrollbarTrack = Hex("#0F1216"),
        ScrollbarHandle = Hex("#4D5B6E")
    };

    public static readonly AnalystTheme Amber = new()
    {
        Name = "Amber",
        BgBackdrop = Hex("#090705", 0.56f),
        BgWindow = Hex("#16120E", 0.96f),
        BgHeader = Hex("#100D0A", 0.98f),
        BgVerdict = Hex("#1A1510", 0.96f),
        BgSurface = Hex("#1D1813", 0.95f),
        BgCard = Hex("#241E18", 0.95f),
        BgRowAlt = Hex("#211B15", 0.90f),
        BgButton = Hex("#2B231B", 1f),
        BgButtonClose = Hex("#622420", 1f),
        Border = Hex("#574530", 0.85f),
        BorderSubtle = Hex("#3A2E21", 0.75f),
        Accent = Hex("#F4B852"),
        AccentDim = Hex("#6B4414"),
        GreenhouseAccent = Hex("#68DC7F"),
        GreenhouseAccentDim = Hex("#1E522B"),
        TextPrimary = Hex("#F7F2EA"),
        TextSecondary = Hex("#DDD0BF"),
        TextMuted = Hex("#B09E88"),
        Good = Hex("#68DC7F"),
        Warning = Hex("#F5C04E"),
        Critical = Hex("#F8726B"),
        Info = Hex("#E8B974"),
        BarTrack = Hex("#33291F"),
        ScrollbarTrack = Hex("#120E0B"),
        ScrollbarHandle = Hex("#876841")
    };

    public static readonly AnalystTheme Cyan = new()
    {
        Name = "Cyan",
        BgBackdrop = Hex("#06090D", 0.56f),
        BgWindow = Hex("#0E141B", 0.96f),
        BgHeader = Hex("#0A0F14", 0.98f),
        BgVerdict = Hex("#111821", 0.96f),
        BgSurface = Hex("#141C26", 0.95f),
        BgCard = Hex("#1A2430", 0.95f),
        BgRowAlt = Hex("#17202B", 0.90f),
        BgButton = Hex("#202C3A", 1f),
        BgButtonClose = Hex("#5C2029", 1f),
        Border = Hex("#2D4C61", 0.85f),
        BorderSubtle = Hex("#223647", 0.75f),
        Accent = Hex("#59D2EE"),
        AccentDim = Hex("#154D63"),
        GreenhouseAccent = Hex("#5CD999"),
        GreenhouseAccentDim = Hex("#18523B"),
        TextPrimary = Hex("#EEF5FA"),
        TextSecondary = Hex("#C2D4E3"),
        TextMuted = Hex("#8FA8BD"),
        Good = Hex("#5CD999"),
        Warning = Hex("#F4C152"),
        Critical = Hex("#F87278"),
        Info = Hex("#7AC7FA"),
        BarTrack = Hex("#233142"),
        ScrollbarTrack = Hex("#0B1016"),
        ScrollbarHandle = Hex("#3D6D8A")
    };

    public static readonly AnalystTheme Emerald = new()
    {
        Name = "Emerald",
        BgBackdrop = Hex("#050A07", 0.56f),
        BgWindow = Hex("#0E1612", 0.96f),
        BgHeader = Hex("#0A100D", 0.98f),
        BgVerdict = Hex("#111B16", 0.96f),
        BgSurface = Hex("#14201A", 0.95f),
        BgCard = Hex("#1A2921", 0.95f),
        BgRowAlt = Hex("#17251E", 0.90f),
        BgButton = Hex("#203228", 1f),
        BgButtonClose = Hex("#5B2228", 1f),
        Border = Hex("#2B523F", 0.85f),
        BorderSubtle = Hex("#203B2E", 0.75f),
        Accent = Hex("#5ED998"),
        AccentDim = Hex("#175237"),
        GreenhouseAccent = Hex("#72E5A8"),
        GreenhouseAccentDim = Hex("#1D5E3F"),
        TextPrimary = Hex("#EEF8F2"),
        TextSecondary = Hex("#C0D9CA"),
        TextMuted = Hex("#8DAE9B"),
        Good = Hex("#5ED998"),
        Warning = Hex("#F2C354"),
        Critical = Hex("#F87478"),
        Info = Hex("#70D6CB"),
        BarTrack = Hex("#22362C"),
        ScrollbarTrack = Hex("#0B120E"),
        ScrollbarHandle = Hex("#3D7859")
    };

    public static readonly AnalystTheme Crimson = new()
    {
        Name = "Crimson",
        BgBackdrop = Hex("#0A0607", 0.56f),
        BgWindow = Hex("#161012", 0.96f),
        BgHeader = Hex("#100B0D", 0.98f),
        BgVerdict = Hex("#1A1315", 0.96f),
        BgSurface = Hex("#1E1518", 0.95f),
        BgCard = Hex("#261B1F", 0.95f),
        BgRowAlt = Hex("#22181B", 0.90f),
        BgButton = Hex("#2F2126", 1f),
        BgButtonClose = Hex("#6B202A", 1f),
        Border = Hex("#5C333B", 0.85f),
        BorderSubtle = Hex("#3E252A", 0.75f),
        Accent = Hex("#F97D88"),
        AccentDim = Hex("#6E222D"),
        GreenhouseAccent = Hex("#60DA98"),
        GreenhouseAccentDim = Hex("#1C5238"),
        TextPrimary = Hex("#FAF0F2"),
        TextSecondary = Hex("#DFC7CC"),
        TextMuted = Hex("#B3959C"),
        Good = Hex("#60DA98"),
        Warning = Hex("#F4C254"),
        Critical = Hex("#FA7A7A"),
        Info = Hex("#E69DB5"),
        BarTrack = Hex("#36262B"),
        ScrollbarTrack = Hex("#120C0E"),
        ScrollbarHandle = Hex("#8C4854")
    };

    public static readonly AnalystTheme Violet = new()
    {
        Name = "Violet",
        BgBackdrop = Hex("#08070C", 0.56f),
        BgWindow = Hex("#13111A", 0.96f),
        BgHeader = Hex("#0D0C13", 0.98f),
        BgVerdict = Hex("#171420", 0.96f),
        BgSurface = Hex("#1A1724", 0.95f),
        BgCard = Hex("#211D2E", 0.95f),
        BgRowAlt = Hex("#1E1A29", 0.90f),
        BgButton = Hex("#282338", 1f),
        BgButtonClose = Hex("#622036", 1f),
        Border = Hex("#4A3E6B", 0.85f),
        BorderSubtle = Hex("#312A47", 0.75f),
        Accent = Hex("#BCA0FA"),
        AccentDim = Hex("#4A2E7A"),
        GreenhouseAccent = Hex("#60DC9E"),
        GreenhouseAccentDim = Hex("#1A523B"),
        TextPrimary = Hex("#F3F0FA"),
        TextSecondary = Hex("#CFC7E3"),
        TextMuted = Hex("#A297BD"),
        Good = Hex("#60DC9E"),
        Warning = Hex("#F4C254"),
        Critical = Hex("#F87285"),
        Info = Hex("#9BB5FC"),
        BarTrack = Hex("#2E2840"),
        ScrollbarTrack = Hex("#0F0D15"),
        ScrollbarHandle = Hex("#6D5A9E")
    };

    public static readonly AnalystTheme Mono = new()
    {
        Name = "Mono",
        BgBackdrop = Hex("#060607", 0.56f),
        BgWindow = Hex("#111214", 0.96f),
        BgHeader = Hex("#0B0C0E", 0.98f),
        BgVerdict = Hex("#151619", 0.96f),
        BgSurface = Hex("#18191C", 0.95f),
        BgCard = Hex("#202226", 0.95f),
        BgRowAlt = Hex("#1C1E22", 0.90f),
        BgButton = Hex("#282A30", 1f),
        BgButtonClose = Hex("#5C2226", 1f),
        Border = Hex("#444852", 0.85f),
        BorderSubtle = Hex("#2D3038", 0.75f),
        Accent = Hex("#E2E6ED"),
        AccentDim = Hex("#3F444E"),
        GreenhouseAccent = Hex("#72DC9F"),
        GreenhouseAccentDim = Hex("#2B4B3B"),
        TextPrimary = Hex("#F5F6F8"),
        TextSecondary = Hex("#CFD3DA"),
        TextMuted = Hex("#9BA1AC"),
        Good = Hex("#6EDB96"),
        Warning = Hex("#F0C258"),
        Critical = Hex("#F67676"),
        Info = Hex("#C0C8D6"),
        BarTrack = Hex("#2E3138"),
        ScrollbarTrack = Hex("#0E0F11"),
        ScrollbarHandle = Hex("#656B78")
    };

    public static readonly AnalystTheme[] All = { Obsidian, Amber, Cyan, Emerald, Crimson, Violet, Mono };

    public static AnalystTheme FromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Obsidian;
        string trimmed = name.Trim();
        if (string.Equals(trimmed, "Magenta", StringComparison.OrdinalIgnoreCase))
            return Violet;
        return All.FirstOrDefault(t => string.Equals(t.Name, trimmed, StringComparison.OrdinalIgnoreCase)) ?? Obsidian;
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
