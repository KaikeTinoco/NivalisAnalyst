using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NivalisAnalyst.Core.AI;

public sealed record AiAnalysisResult
{
    public bool Success { get; init; }
    public string Content { get; init; } = "";
    public string ErrorMessage { get; init; } = "";
    public AiProviderPreset Provider { get; init; }
    public string Model { get; init; } = "";
    public DateTimeOffset CompletedAtUtc { get; init; } = DateTimeOffset.UtcNow;
    public long ElapsedMilliseconds { get; init; }
}

public sealed class AiClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public AiClient(HttpMessageHandler? handler = null)
    {
        if (handler != null)
        {
            _http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
            _ownsHttp = true;
        }
        else
        {
            _http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            _ownsHttp = true;
        }
    }

    public async Task<AiAnalysisResult> AnalyzeAsync(
        AiProviderConfig config,
        BuiltPrompt prompt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(prompt);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        string model = string.IsNullOrWhiteSpace(config.Model)
            ? AiProviderConfig.DefaultModelForPreset(config.Preset)
            : config.Model.Trim();

        if (config.Preset is AiProviderPreset.Gemini or AiProviderPreset.OpenRouter or AiProviderPreset.OpenAI
            && string.IsNullOrWhiteSpace(config.ApiKey))
        {
            return Failure(config.Preset, model,
                $"API key is required for {config.Preset}. Set it in BepInEx/config/com.kaikdev.nivalis.analyst.cfg or switch to Ollama.", sw);
        }

        string endpoint;
        try
        {
            endpoint = config.ResolveEndpointUrl();
        }
        catch (Exception ex)
        {
            return Failure(config.Preset, model, AiProviderConfig.SanitizeSecret(ex.Message, config.ApiKey), sw);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        int timeoutSeconds = Math.Clamp(config.TimeoutSeconds, 10, 300);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            using var request = config.Preset == AiProviderPreset.Ollama
                ? BuildOllamaRequest(endpoint, model, config, prompt)
                : BuildOpenAiCompatibleRequest(endpoint, model, config, prompt);

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeoutCts.Token)
                .ConfigureAwait(false);

            string body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                string friendly = FormatHttpError(response.StatusCode, config, model, body);
                return Failure(config.Preset, model, friendly, sw);
            }

            string text = config.Preset == AiProviderPreset.Ollama
                ? ExtractOllamaContent(body)
                : ExtractOpenAiContent(body);

            if (string.IsNullOrWhiteSpace(text))
            {
                return Failure(config.Preset, model, "The AI provider returned an empty response.", sw);
            }

            sw.Stop();
            return new AiAnalysisResult
            {
                Success = true,
                Content = text.Trim(),
                Provider = config.Preset,
                Model = model,
                ElapsedMilliseconds = sw.ElapsedMilliseconds
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Failure(config.Preset, model, "Analysis cancelled by user.", sw);
        }
        catch (OperationCanceledException)
        {
            return Failure(config.Preset, model,
                $"Request timed out after {timeoutSeconds}s ({config.Preset} / {model}). Try a smaller model or increase TimeoutSeconds.", sw);
        }
        catch (HttpRequestException ex)
        {
            string msg = config.Preset == AiProviderPreset.Ollama
                ? $"Could not reach Ollama at {config.OllamaBaseUrl}. Make sure Ollama is running and the model '{model}' is pulled."
                : $"Network error calling {config.Preset}: {AiProviderConfig.SanitizeSecret(ex.Message, config.ApiKey)}";
            return Failure(config.Preset, model, msg, sw);
        }
        catch (Exception ex)
        {
            return Failure(config.Preset, model,
                $"Unexpected error: {AiProviderConfig.SanitizeSecret(ex.Message, config.ApiKey)}", sw);
        }
    }

    private static HttpRequestMessage BuildOllamaRequest(
        string endpoint,
        string model,
        AiProviderConfig config,
        BuiltPrompt prompt)
    {
        var payload = new JsonObject
        {
            ["model"] = model,
            ["stream"] = false,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = prompt.SystemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = prompt.UserPayload }
            },
            ["options"] = new JsonObject
            {
                ["temperature"] = config.Temperature,
                ["num_predict"] = Math.Clamp(config.MaxTokens, 128, 4096)
            }
        };

        string keepAliveRaw = string.IsNullOrWhiteSpace(config.OllamaKeepAlive) ? "0" : config.OllamaKeepAlive.Trim();
        if (int.TryParse(keepAliveRaw, out int keepAliveInt))
            payload["keep_alive"] = keepAliveInt;
        else
            payload["keep_alive"] = keepAliveRaw;

        return new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };
    }

    private static HttpRequestMessage BuildOpenAiCompatibleRequest(
        string endpoint,
        string model,
        AiProviderConfig config,
        BuiltPrompt prompt)
    {
        var payload = new JsonObject
        {
            ["model"] = model,
            ["temperature"] = config.Temperature,
            ["max_tokens"] = Math.Clamp(config.MaxTokens, 128, 4096),
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = prompt.SystemPrompt },
                new JsonObject { ["role"] = "user", ["content"] = prompt.UserPayload }
            }
        };

        var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(config.ApiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey.Trim());
        }

        if (config.Preset == AiProviderPreset.OpenRouter)
        {
            req.Headers.TryAddWithoutValidation("X-Title", "NivalisAnalyst");
        }

        return req;
    }

    private static string ExtractOllamaContent(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("message", out var msg) &&
            msg.TryGetProperty("content", out var content) &&
            content.ValueKind == JsonValueKind.String)
        {
            return StripThinkBlocks(content.GetString() ?? "");
        }

        if (root.TryGetProperty("response", out var resp) && resp.ValueKind == JsonValueKind.String)
        {
            return StripThinkBlocks(resp.GetString() ?? "");
        }

        return "";
    }

    private static string ExtractOpenAiContent(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("choices", out var choices) &&
            choices.ValueKind == JsonValueKind.Array &&
            choices.GetArrayLength() > 0)
        {
            var first = choices[0];
            if (first.TryGetProperty("message", out var msg) &&
                msg.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                return StripThinkBlocks(content.GetString() ?? "");
            }
        }

        return "";
    }

    private static string StripThinkBlocks(string text)
    {
        // Models like qwen3 or deepseek-r1 may emit <think>...</think> reasoning tags.
        return System.Text.RegularExpressions.Regex.Replace(
            text,
            @"<think>[\s\S]*?</think>\s*",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
    }

    private static string FormatHttpError(HttpStatusCode status, AiProviderConfig config, string model, string body)
    {
        string detail = ExtractErrorMessage(body);
        detail = AiProviderConfig.SanitizeSecret(detail, config.ApiKey);
        if (detail.Length > 200) detail = detail[..200] + "...";

        return status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                $"Authentication failed (HTTP {(int)status}) for {config.Preset}. Check your API key in BepInEx/config/com.kaikdev.nivalis.analyst.cfg.",
            HttpStatusCode.NotFound =>
                config.Preset == AiProviderPreset.Ollama
                    ? $"Ollama model '{model}' not found (HTTP 404). Run 'ollama pull {model}' or pick an installed model."
                    : $"Endpoint or model '{model}' not found (HTTP 404) at {config.Preset}.",
            (HttpStatusCode)429 =>
                $"Rate limit reached (HTTP 429) on {config.Preset}. Wait a moment and try again.",
            _ => string.IsNullOrWhiteSpace(detail)
                ? $"Provider {config.Preset} returned HTTP {(int)status}."
                : $"Provider {config.Preset} returned HTTP {(int)status}: {detail}"
        };
    }

    private static string ExtractErrorMessage(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var err))
            {
                if (err.ValueKind == JsonValueKind.String) return err.GetString() ?? "";
                if (err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                    return m.GetString() ?? "";
            }
        }
        catch
        {
            // Fall through to plain text excerpt.
        }

        return body.Trim();
    }

    private static AiAnalysisResult Failure(AiProviderPreset preset, string model, string error, System.Diagnostics.Stopwatch sw)
    {
        sw.Stop();
        return new AiAnalysisResult
        {
            Success = false,
            ErrorMessage = error,
            Provider = preset,
            Model = model,
            ElapsedMilliseconds = sw.ElapsedMilliseconds
        };
    }

    public void Dispose()
    {
        if (_ownsHttp)
            _http.Dispose();
    }
}
