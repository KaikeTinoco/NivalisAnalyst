using BepInEx.Configuration;
using NivalisAnalyst.Core.AI;
using UnityEngine.InputSystem;

namespace NivalisAnalyst.Plugin.Config;

public sealed class AnalystConfig
{
    public ConfigEntry<Key> ToggleKey { get; }
    public ConfigEntry<bool> InjectVenueButton { get; }
    public ConfigEntry<bool> PauseWhileOpen { get; }
    public ConfigEntry<string> ReportLanguage { get; }
    public ConfigEntry<int> MaxReviewsInPrompt { get; }
    public ConfigEntry<bool> DebugLog { get; }

    public ConfigEntry<AiProviderPreset> ProviderPreset { get; }
    public ConfigEntry<string> Model { get; }
    public ConfigEntry<string> OllamaBaseUrl { get; }
    public ConfigEntry<string> OllamaKeepAlive { get; }
    public ConfigEntry<string> CustomEndpointUrl { get; }
    public ConfigEntry<string> ApiKey { get; }
    public ConfigEntry<int> TimeoutSeconds { get; }
    public ConfigEntry<int> MaxTokens { get; }
    public ConfigEntry<float> Temperature { get; }

    public ConfigEntry<bool> UsePriceAdvisorIfPresent { get; }
    public ConfigEntry<int> FallbackTargetSatisfaction { get; }

    public AnalystConfig(ConfigFile config)
    {
        ToggleKey = config.Bind(
            "General",
            "ToggleKey",
            Key.F7,
            "Keyboard shortcut to open or close the NivalisAnalyst panel.");

        InjectVenueButton = config.Bind(
            "General",
            "InjectVenueButton",
            true,
            "Inject an 'AI Analyst' button into the in-game VenueWindow header.");

        PauseWhileOpen = config.Bind(
            "General",
            "PauseWhileOpen",
            false,
            "Pause in-game time while the NivalisAnalyst dashboard is open.");

        ReportLanguage = config.Bind(
            "General",
            "ReportLanguage",
            "pt-BR",
            "Language used by the AI Analyst report (e.g., pt-BR, en-US, es-ES).");

        MaxReviewsInPrompt = config.Bind(
            "General",
            "MaxReviewsInPrompt",
            25,
            new ConfigDescription("Maximum number of reviews sent to the AI prompt (negative reviews are prioritized).", new AcceptableValueRange<int>(0, 100)));

        DebugLog = config.Bind(
            "General",
            "DebugLog",
            false,
            "Enable verbose diagnostic logging (API keys are always redacted).");

        ProviderPreset = config.Bind(
            "AI",
            "ProviderPreset",
            AiProviderPreset.Ollama,
            "AI provider preset: Ollama (local /api/chat with keep_alive), Gemini, OpenRouter, OpenAI, or Custom (OpenAI-compatible).");

        Model = config.Bind(
            "AI",
            "Model",
            "qwen2.5:7b",
            "Model name for the selected provider (e.g., qwen2.5:7b, qwen3:8b, gemini-2.5-flash, nousresearch/hermes-3-llama-3.1-8b).");

        OllamaBaseUrl = config.Bind(
            "AI",
            "OllamaBaseUrl",
            AiProviderConfig.DefaultOllamaBaseUrl,
            "Base URL for local Ollama server.");

        OllamaKeepAlive = config.Bind(
            "AI",
            "OllamaKeepAlive",
            "0",
            "Ollama keep_alive value. '0' unloads the model from VRAM immediately after each response (recommended while gaming).");

        CustomEndpointUrl = config.Bind(
            "AI",
            "CustomEndpointUrl",
            "",
            "Full chat completions URL for Custom OpenAI-compatible servers (e.g., LM Studio, llama.cpp, local Hermes endpoint).");

        ApiKey = config.Bind(
            "AI",
            "ApiKey",
            "",
            "API key for cloud providers (Gemini, OpenRouter, OpenAI) or authenticated Custom endpoints. Never logged.");

        TimeoutSeconds = config.Bind(
            "AI",
            "TimeoutSeconds",
            180,
            new ConfigDescription("Idle HTTP timeout in seconds for AI analysis requests (resets on every streamed token).", new AcceptableValueRange<int>(15, 600)));

        MaxTokens = config.Bind(
            "AI",
            "MaxTokens",
            900,
            new ConfigDescription("Maximum tokens/num_predict for AI responses.", new AcceptableValueRange<int>(128, 4096)));

        Temperature = config.Bind(
            "AI",
            "Temperature",
            0.3f,
            new ConfigDescription("Sampling temperature for AI responses.", new AcceptableValueRange<float>(0f, 1.5f)));

        UsePriceAdvisorIfPresent = config.Bind(
            "Integration",
            "UsePriceAdvisorIfPresent",
            true,
            "Use Nivalis Price Advisor suggestions and TargetSatisfaction when installed (read-only soft dependency).");

        FallbackTargetSatisfaction = config.Bind(
            "Integration",
            "FallbackTargetSatisfaction",
            80,
            new ConfigDescription("Target satisfaction percentage used when Nivalis Price Advisor is not installed.", new AcceptableValueRange<int>(0, 100)));
    }

    public AiProviderConfig ToAiProviderConfig() => new()
    {
        Preset = ProviderPreset.Value,
        Model = Model.Value,
        OllamaBaseUrl = OllamaBaseUrl.Value,
        OllamaKeepAlive = OllamaKeepAlive.Value,
        CustomEndpointUrl = CustomEndpointUrl.Value,
        ApiKey = ApiKey.Value,
        TimeoutSeconds = TimeoutSeconds.Value,
        MaxTokens = MaxTokens.Value,
        Temperature = Temperature.Value,
        ReportLanguage = ReportLanguage.Value,
        MaxReviewsInPrompt = MaxReviewsInPrompt.Value
    };

    public void CyclePreset(AiProviderPreset preset)
    {
        var previous = ProviderPreset.Value;
        ProviderPreset.Value = preset;

        // If user was still on the previous preset's default model, switch to the new preset's default too.
        if (string.IsNullOrWhiteSpace(Model.Value) ||
            string.Equals(Model.Value.Trim(), AiProviderConfig.DefaultModelForPreset(previous), StringComparison.OrdinalIgnoreCase))
        {
            Model.Value = AiProviderConfig.DefaultModelForPreset(preset);
        }
    }
}
