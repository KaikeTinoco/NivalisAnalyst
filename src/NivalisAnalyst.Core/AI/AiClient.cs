using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NivalisAnalyst.Core.AI;

public enum AiRequestStage
{
    Connecting,
    WaitingForFirstToken,
    Streaming,
    Completed,
    Failed,
    Cancelled
}

public sealed record AiProgressUpdate(
    AiRequestStage Stage,
    long ElapsedMs,
    int ChunksReceived,
    int CharactersReceived,
    string PartialContent,
    string StatusText);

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
        _http = handler != null
            ? new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan }
            : new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        _ownsHttp = true;
    }

    public async Task<AiAnalysisResult> AnalyzeAsync(
        AiProviderConfig config,
        BuiltPrompt prompt,
        CancellationToken cancellationToken = default,
        Action<AiProgressUpdate>? onProgress = null)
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
            string msg = $"API key is required for {config.Preset}. Set it in BepInEx/config/com.kaikdev.nivalis.analyst.cfg or switch to Ollama.";
            Emit(onProgress, AiRequestStage.Failed, sw.ElapsedMilliseconds, 0, 0, "", msg);
            return Failure(config.Preset, model, msg, sw);
        }

        string endpoint;
        try
        {
            endpoint = config.ResolveEndpointUrl();
        }
        catch (Exception ex)
        {
            string msg = AiProviderConfig.SanitizeSecret(ex.Message, config.ApiKey);
            Emit(onProgress, AiRequestStage.Failed, sw.ElapsedMilliseconds, 0, 0, "", msg);
            return Failure(config.Preset, model, msg, sw);
        }

        int idleTimeoutSeconds = Math.Clamp(config.TimeoutSeconds, 15, 600);
        using var idleCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idleCts.CancelAfter(TimeSpan.FromSeconds(idleTimeoutSeconds));

        var currentStage = AiRequestStage.Connecting;

        try
        {
            Emit(onProgress, AiRequestStage.Connecting, sw.ElapsedMilliseconds, 0, 0, "",
                $"Connecting to {config.Preset} ({model})...");

            using var request = config.Preset == AiProviderPreset.Ollama
                ? BuildOllamaRequest(endpoint, model, config, prompt)
                : BuildOpenAiCompatibleRequest(endpoint, model, config, prompt);

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, idleCts.Token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                string errBody = await response.Content.ReadAsStringAsync(idleCts.Token).ConfigureAwait(false);
                string friendly = FormatHttpError(response.StatusCode, config, model, errBody);
                Emit(onProgress, AiRequestStage.Failed, sw.ElapsedMilliseconds, 0, 0, "", friendly);
                return Failure(config.Preset, model, friendly, sw);
            }

            currentStage = AiRequestStage.WaitingForFirstToken;
            Emit(onProgress, AiRequestStage.WaitingForFirstToken, sw.ElapsedMilliseconds, 0, 0, "",
                config.Preset == AiProviderPreset.Ollama
                    ? $"Waiting for first token (Ollama may be loading {model} into VRAM)..."
                    : $"Waiting for first token from {config.Preset} ({model})...");

            // Reset idle timeout now that headers arrived.
            idleCts.CancelAfter(TimeSpan.FromSeconds(idleTimeoutSeconds));

            string text = config.Preset == AiProviderPreset.Ollama
                ? await ReadOllamaStreamOrJsonAsync(response, idleCts, idleTimeoutSeconds, sw, onProgress, stage => currentStage = stage).ConfigureAwait(false)
                : await ReadOpenAiStreamOrJsonAsync(response, idleCts, idleTimeoutSeconds, sw, onProgress, stage => currentStage = stage).ConfigureAwait(false);

            text = StripThinkBlocks(text);
            if (string.IsNullOrWhiteSpace(text))
            {
                const string emptyMsg = "The AI provider returned an empty response.";
                Emit(onProgress, AiRequestStage.Failed, sw.ElapsedMilliseconds, 0, 0, "", emptyMsg);
                return Failure(config.Preset, model, emptyMsg, sw);
            }

            sw.Stop();
            Emit(onProgress, AiRequestStage.Completed, sw.ElapsedMilliseconds, 0, text.Length, text,
                $"Completed in {sw.ElapsedMilliseconds / 1000.0:0.0}s ({text.Length} chars).");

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
            const string cancelMsg = "Analysis cancelled by user.";
            Emit(onProgress, AiRequestStage.Cancelled, sw.ElapsedMilliseconds, 0, 0, "", cancelMsg);
            return Failure(config.Preset, model, cancelMsg, sw);
        }
        catch (OperationCanceledException)
        {
            string stageNote = currentStage == AiRequestStage.WaitingForFirstToken
                ? "waiting for first token (model may still be loading into VRAM/RAM)"
                : currentStage == AiRequestStage.Streaming
                    ? "between streamed chunks"
                    : "connecting to provider";

            string msg = $"Timed out {stageNote} after {idleTimeoutSeconds}s ({config.Preset} / {model}). Try a smaller model or increase TimeoutSeconds.";
            Emit(onProgress, AiRequestStage.Failed, sw.ElapsedMilliseconds, 0, 0, "", msg);
            return Failure(config.Preset, model, msg, sw);
        }
        catch (HttpRequestException ex)
        {
            string msg = config.Preset == AiProviderPreset.Ollama
                ? $"Could not reach Ollama at {config.OllamaBaseUrl}. Make sure Ollama is running and the model '{model}' is pulled."
                : $"Network error calling {config.Preset}: {AiProviderConfig.SanitizeSecret(ex.Message, config.ApiKey)}";
            Emit(onProgress, AiRequestStage.Failed, sw.ElapsedMilliseconds, 0, 0, "", msg);
            return Failure(config.Preset, model, msg, sw);
        }
        catch (Exception ex)
        {
            string msg = $"Unexpected error: {AiProviderConfig.SanitizeSecret(ex.Message, config.ApiKey)}";
            Emit(onProgress, AiRequestStage.Failed, sw.ElapsedMilliseconds, 0, 0, "", msg);
            return Failure(config.Preset, model, msg, sw);
        }
    }

    private static async Task<string> ReadOllamaStreamOrJsonAsync(
        HttpResponseMessage response,
        CancellationTokenSource idleCts,
        int idleTimeoutSeconds,
        System.Diagnostics.Stopwatch sw,
        Action<AiProgressUpdate>? onProgress,
        Action<AiRequestStage> setStage)
    {
        using var stream = await response.Content.ReadAsStreamAsync(idleCts.Token).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var buffer = new StringBuilder(1024);
        int chunks = 0;
        string? line;

        while ((line = await reader.ReadLineAsync().WaitAsync(idleCts.Token).ConfigureAwait(false)) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            idleCts.CancelAfter(TimeSpan.FromSeconds(idleTimeoutSeconds));

            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            string piece = "";
            if (root.TryGetProperty("message", out var msg) &&
                msg.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                piece = content.GetString() ?? "";
            }
            else if (root.TryGetProperty("response", out var resp) && resp.ValueKind == JsonValueKind.String)
            {
                piece = resp.GetString() ?? "";
            }

            if (piece.Length > 0)
            {
                chunks++;
                buffer.Append(piece);
                setStage(AiRequestStage.Streaming);
                string partial = StripThinkBlocks(buffer.ToString());
                Emit(onProgress, AiRequestStage.Streaming, sw.ElapsedMilliseconds, chunks, buffer.Length, partial,
                    $"Streaming... {chunks} chunk(s), {buffer.Length} chars");
            }

            if (root.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True)
                break;
        }

        return buffer.ToString();
    }

    private static async Task<string> ReadOpenAiStreamOrJsonAsync(
        HttpResponseMessage response,
        CancellationTokenSource idleCts,
        int idleTimeoutSeconds,
        System.Diagnostics.Stopwatch sw,
        Action<AiProgressUpdate>? onProgress,
        Action<AiRequestStage> setStage)
    {
        string? mediaType = response.Content.Headers.ContentType?.MediaType;
        bool isSse = string.Equals(mediaType, "text/event-stream", StringComparison.OrdinalIgnoreCase);

        if (!isSse)
        {
            string body = await response.Content.ReadAsStringAsync(idleCts.Token).ConfigureAwait(false);
            if (!body.TrimStart().StartsWith("data:", StringComparison.Ordinal))
            {
                return ExtractOpenAiContent(body);
            }

            return ParseSsePayload(body, sw, onProgress, setStage);
        }

        using var stream = await response.Content.ReadAsStreamAsync(idleCts.Token).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var buffer = new StringBuilder(1024);
        int chunks = 0;
        string? line;

        while ((line = await reader.ReadLineAsync().WaitAsync(idleCts.Token).ConfigureAwait(false)) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;

            idleCts.CancelAfter(TimeSpan.FromSeconds(idleTimeoutSeconds));

            string data = line[5..].Trim();
            if (string.Equals(data, "[DONE]", StringComparison.Ordinal))
                break;

            string piece = ExtractOpenAiDeltaContent(data);
            if (piece.Length > 0)
            {
                chunks++;
                buffer.Append(piece);
                setStage(AiRequestStage.Streaming);
                string partial = StripThinkBlocks(buffer.ToString());
                Emit(onProgress, AiRequestStage.Streaming, sw.ElapsedMilliseconds, chunks, buffer.Length, partial,
                    $"Streaming... {chunks} chunk(s), {buffer.Length} chars");
            }
        }

        return buffer.ToString();
    }

    private static string ParseSsePayload(
        string body,
        System.Diagnostics.Stopwatch sw,
        Action<AiProgressUpdate>? onProgress,
        Action<AiRequestStage> setStage)
    {
        var buffer = new StringBuilder(1024);
        int chunks = 0;
        foreach (var rawLine in body.Split('\n'))
        {
            string line = rawLine.Trim();
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            string data = line[5..].Trim();
            if (string.Equals(data, "[DONE]", StringComparison.Ordinal)) break;

            string piece = ExtractOpenAiDeltaContent(data);
            if (piece.Length > 0)
            {
                chunks++;
                buffer.Append(piece);
                setStage(AiRequestStage.Streaming);
                Emit(onProgress, AiRequestStage.Streaming, sw.ElapsedMilliseconds, chunks, buffer.Length,
                    StripThinkBlocks(buffer.ToString()),
                    $"Streaming... {chunks} chunk(s), {buffer.Length} chars");
            }
        }
        return buffer.ToString();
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
            ["stream"] = true,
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
            ["stream"] = true,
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
                return content.GetString() ?? "";
            }
        }

        return "";
    }

    private static string ExtractOpenAiDeltaContent(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("choices", out var choices) &&
            choices.ValueKind == JsonValueKind.Array &&
            choices.GetArrayLength() > 0)
        {
            var first = choices[0];
            if (first.TryGetProperty("delta", out var delta) &&
                delta.TryGetProperty("content", out var content) &&
                content.ValueKind == JsonValueKind.String)
            {
                return content.GetString() ?? "";
            }
            if (first.TryGetProperty("message", out var msg) &&
                msg.TryGetProperty("content", out var msgContent) &&
                msgContent.ValueKind == JsonValueKind.String)
            {
                return msgContent.GetString() ?? "";
            }
        }

        return "";
    }

    private static string StripThinkBlocks(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        // Remove complete <think>...</think> blocks.
        string cleaned = System.Text.RegularExpressions.Regex.Replace(
            text,
            @"<think>[\s\S]*?</think>\s*",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // If a stream is still inside an unclosed <think> tag, hide incomplete reasoning.
        int openIdx = cleaned.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
        if (openIdx >= 0)
        {
            cleaned = cleaned[..openIdx];
        }

        return cleaned.TrimStart();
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

    private static void Emit(
        Action<AiProgressUpdate>? onProgress,
        AiRequestStage stage,
        long elapsedMs,
        int chunks,
        int chars,
        string partial,
        string statusText)
    {
        if (onProgress == null) return;
        try
        {
            onProgress(new AiProgressUpdate(stage, elapsedMs, chunks, chars, partial, statusText));
        }
        catch
        {
            // Progress listener errors must never break the AI request.
        }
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
