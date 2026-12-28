using System.Text.Json;

namespace NivalisAnalyst.Core.Cache;

public sealed record UiStateSnapshot
{
    public bool GreenhouseMode { get; init; }
    /// <summary>0=Overview, 1=Reviews/Modules&amp;Crops, 2=AI Advisor.</summary>
    public int ActiveTab { get; init; }
    public string LastVenueName { get; init; } = "";
    public string LastGreenhouseName { get; init; } = "";
    /// <summary>Unity ScrollRect verticalNormalizedPosition (1=top, 0=bottom).</summary>
    public float OverviewScroll { get; init; } = 1f;
    public float ReviewsScroll { get; init; } = 1f;
    public float AiScroll { get; init; } = 1f;
    public string ThemeName { get; init; } = "Obsidian";
    public float PanelOffsetX { get; init; }
    public float PanelOffsetY { get; init; }
}

public sealed class UiStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _filePath;

    public UiStateStore(string filePath)
    {
        _filePath = filePath;
    }

    public UiStateSnapshot Load()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_filePath) || !File.Exists(_filePath))
                return new UiStateSnapshot();

            string json = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(json))
                return new UiStateSnapshot();

            var parsed = JsonSerializer.Deserialize<UiStateSnapshot>(json, JsonOptions);
            if (parsed == null)
                return new UiStateSnapshot();

            return parsed with
            {
                ActiveTab = Math.Clamp(parsed.ActiveTab, 0, 2),
                OverviewScroll = Math.Clamp(parsed.OverviewScroll, 0f, 1f),
                ReviewsScroll = Math.Clamp(parsed.ReviewsScroll, 0f, 1f),
                AiScroll = Math.Clamp(parsed.AiScroll, 0f, 1f),
                LastVenueName = parsed.LastVenueName ?? "",
                LastGreenhouseName = parsed.LastGreenhouseName ?? "",
                ThemeName = string.IsNullOrWhiteSpace(parsed.ThemeName) ? "Obsidian" : parsed.ThemeName.Trim(),
                PanelOffsetX = Math.Clamp(parsed.PanelOffsetX, -700f, 700f),
                PanelOffsetY = Math.Clamp(parsed.PanelOffsetY, -420f, 420f)
            };
        }
        catch
        {
            return new UiStateSnapshot();
        }
    }

    public void Save(UiStateSnapshot state)
    {
        ArgumentNullException.ThrowIfNull(state);

        try
        {
            if (string.IsNullOrWhiteSpace(_filePath))
                return;

            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            var normalized = state with
            {
                ActiveTab = Math.Clamp(state.ActiveTab, 0, 2),
                OverviewScroll = Math.Clamp(state.OverviewScroll, 0f, 1f),
                ReviewsScroll = Math.Clamp(state.ReviewsScroll, 0f, 1f),
                AiScroll = Math.Clamp(state.AiScroll, 0f, 1f),
                LastVenueName = state.LastVenueName ?? "",
                LastGreenhouseName = state.LastGreenhouseName ?? "",
                ThemeName = string.IsNullOrWhiteSpace(state.ThemeName) ? "Obsidian" : state.ThemeName.Trim(),
                PanelOffsetX = Math.Clamp(state.PanelOffsetX, -700f, 700f),
                PanelOffsetY = Math.Clamp(state.PanelOffsetY, -420f, 420f)
            };

            string json = JsonSerializer.Serialize(normalized, JsonOptions);
            string tmpPath = _filePath + ".tmp";
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, _filePath, overwrite: true);
        }
        catch
        {
            // Persisting UI preferences must never break gameplay.
        }
    }
}
