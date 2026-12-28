namespace NivalisAnalyst.Core.AI;

public enum AiProviderPreset
{
    Ollama,
    Gemini,
    OpenRouter,
    OpenAI,
    Custom
}

public sealed class AiProviderConfig
{
    public const string DefaultOllamaBaseUrl = "http://127.0.0.1:11434";
    public const string DefaultGeminiEndpoint = "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions";
    public const string DefaultOpenRouterEndpoint = "https://openrouter.ai/api/v1/chat/completions";
    public const string DefaultOpenAiEndpoint = "https://api.openai.com/v1/chat/completions";

    public AiProviderPreset Preset { get; set; } = AiProviderPreset.Ollama;
    public string Model { get; set; } = "qwen2.5:7b";
    public string OllamaBaseUrl { get; set; } = DefaultOllamaBaseUrl;
    public string OllamaKeepAlive { get; set; } = "0";
    public string CustomEndpointUrl { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public int TimeoutSeconds { get; set; } = 180;
    public int MaxTokens { get; set; } = 900;
    public float Temperature { get; set; } = 0.3f;
    public string ReportLanguage { get; set; } = "pt-BR";
    public int MaxReviewsInPrompt { get; set; } = 25;

    public string ResolveEndpointUrl() => Preset switch
    {
        AiProviderPreset.Ollama => NormalizeBaseUrl(OllamaBaseUrl, DefaultOllamaBaseUrl) + "/api/chat",
        AiProviderPreset.Gemini => DefaultGeminiEndpoint,
        AiProviderPreset.OpenRouter => DefaultOpenRouterEndpoint,
        AiProviderPreset.OpenAI => DefaultOpenAiEndpoint,
        AiProviderPreset.Custom => string.IsNullOrWhiteSpace(CustomEndpointUrl)
            ? throw new InvalidOperationException("CustomEndpointUrl must be configured when using the Custom provider preset.")
            : CustomEndpointUrl.Trim(),
        _ => throw new ArgumentOutOfRangeException(nameof(Preset), Preset, "Unsupported AI provider preset.")
    };

    public static string DefaultModelForPreset(AiProviderPreset preset) => preset switch
    {
        AiProviderPreset.Ollama => "qwen2.5:7b",
        AiProviderPreset.Gemini => "gemini-2.5-flash",
        AiProviderPreset.OpenRouter => "nousresearch/hermes-3-llama-3.1-8b",
        AiProviderPreset.OpenAI => "gpt-4o-mini",
        AiProviderPreset.Custom => "hermes",
        _ => "qwen2.5:7b"
    };

    public static string SanitizeSecret(string? text, string? apiKey)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        string sanitized = text;
        if (!string.IsNullOrWhiteSpace(apiKey) && apiKey.Length >= 4)
        {
            sanitized = sanitized.Replace(apiKey, "[REDACTED]", StringComparison.Ordinal);
        }

        // Extra defense against echoed Bearer tokens or key query strings.
        sanitized = System.Text.RegularExpressions.Regex.Replace(
            sanitized,
            @"(Bearer\s+)[A-Za-z0-9\-\._~\+\/]+=*",
            "$1[REDACTED]",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        sanitized = System.Text.RegularExpressions.Regex.Replace(
            sanitized,
            @"([?&](?:key|api_key|token)=)[^&\s""]+",
            "$1[REDACTED]",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return sanitized;
    }

    private static string NormalizeBaseUrl(string? raw, string fallback)
    {
        string value = string.IsNullOrWhiteSpace(raw) ? fallback : raw.Trim();
        return value.TrimEnd('/');
    }
}
