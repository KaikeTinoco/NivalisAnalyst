using System.Net;
using System.Text;
using NivalisAnalyst.Core.AI;
using Xunit;

namespace NivalisAnalyst.Tests;

public class AiClientTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;
        public HttpRequestMessage? LastRequest { get; private set; }
        public string LastBody { get; private set; } = "";

        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
            => _responder = responder;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content != null ? await request.Content.ReadAsStringAsync(cancellationToken) : "";
            return await _responder(request, cancellationToken);
        }
    }

    private static BuiltPrompt SamplePrompt() => new("system prompt", "{\"venue\":\"test\"}");

    [Fact]
    public async Task OllamaRequest_UsesNativeChatEndpointAndKeepAliveZeroAndStripsThinkTags()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"message\":{\"content\":\"<think>reasoning</think>Action plan ready.\"},\"done\":true}\n", Encoding.UTF8, "application/x-ndjson")
        }));

        using var client = new AiClient(handler);
        var cfg = new AiProviderConfig
        {
            Preset = AiProviderPreset.Ollama,
            Model = "qwen3:8b",
            OllamaBaseUrl = "http://127.0.0.1:11434/",
            OllamaKeepAlive = "0"
        };

        var result = await client.AnalyzeAsync(cfg, SamplePrompt());

        Assert.True(result.Success);
        Assert.Equal("Action plan ready.", result.Content);
        Assert.Equal("http://127.0.0.1:11434/api/chat", handler.LastRequest!.RequestUri!.ToString());
        Assert.Contains("\"keep_alive\":0", handler.LastBody);
        Assert.Contains("\"stream\":true", handler.LastBody);
        Assert.Null(handler.LastRequest.Headers.Authorization);
    }

    [Fact]
    public async Task OllamaStreaming_EmitsProgressStagesAndPartialContent()
    {
        string ndjson =
            "{\"message\":{\"content\":\"Step 1: \"},\"done\":false}\n" +
            "{\"message\":{\"content\":\"Add cover.\"},\"done\":false}\n" +
            "{\"done\":true}\n";

        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ndjson, Encoding.UTF8, "application/x-ndjson")
        }));

        var stages = new List<AiRequestStage>();
        var partials = new List<string>();
        using var client = new AiClient(handler);
        var cfg = new AiProviderConfig { Preset = AiProviderPreset.Ollama, Model = "qwen2.5:7b" };

        var result = await client.AnalyzeAsync(cfg, SamplePrompt(), onProgress: u =>
        {
            stages.Add(u.Stage);
            if (!string.IsNullOrEmpty(u.PartialContent)) partials.Add(u.PartialContent);
        });

        Assert.True(result.Success);
        Assert.Equal("Step 1: Add cover.", result.Content);
        Assert.Contains(AiRequestStage.Connecting, stages);
        Assert.Contains(AiRequestStage.WaitingForFirstToken, stages);
        Assert.Contains(AiRequestStage.Streaming, stages);
        Assert.Contains(AiRequestStage.Completed, stages);
        Assert.Contains("Step 1: ", partials);
    }

    [Fact]
    public async Task OpenAiCompatibleSseStreaming_ParsesDeltaChunks()
    {
        string sse =
            "data: {\"choices\":[{\"delta\":{\"content\":\"Hello \"}}]}\n\n" +
            "data: {\"choices\":[{\"delta\":{\"content\":\"world!\"}}]}\n\n" +
            "data: [DONE]\n";

        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(sse, Encoding.UTF8, "text/event-stream")
        }));

        var stages = new List<AiRequestStage>();
        using var client = new AiClient(handler);
        var cfg = new AiProviderConfig { Preset = AiProviderPreset.OpenRouter, Model = "nousresearch/hermes-3-llama-3.1-8b", ApiKey = "sk-test-sse" };

        var result = await client.AnalyzeAsync(cfg, SamplePrompt(), onProgress: u => stages.Add(u.Stage));

        Assert.True(result.Success);
        Assert.Equal("Hello world!", result.Content);
        Assert.Contains(AiRequestStage.Streaming, stages);
        Assert.Contains(AiRequestStage.Completed, stages);
    }

    [Theory]
    [InlineData(AiProviderPreset.Gemini, "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions")]
    [InlineData(AiProviderPreset.OpenRouter, "https://openrouter.ai/api/v1/chat/completions")]
    [InlineData(AiProviderPreset.OpenAI, "https://api.openai.com/v1/chat/completions")]
    public async Task CloudPresets_UseOpenAiCompatibleEndpointAndBearerHeader(AiProviderPreset preset, string expectedUrl)
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"Cloud advice.\"}}]}", Encoding.UTF8, "application/json")
        }));

        using var client = new AiClient(handler);
        var cfg = new AiProviderConfig
        {
            Preset = preset,
            Model = "test-model",
            ApiKey = "sk-super-secret-12345"
        };

        var result = await client.AnalyzeAsync(cfg, SamplePrompt());

        Assert.True(result.Success);
        Assert.Equal("Cloud advice.", result.Content);
        Assert.Equal(expectedUrl, handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization?.Scheme);
        Assert.Equal("sk-super-secret-12345", handler.LastRequest.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task CustomEndpoint_AllowsEmptyApiKeyForLocalServers()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"choices\":[{\"message\":{\"content\":\"Hermes local reply.\"}}]}", Encoding.UTF8, "application/json")
        }));

        using var client = new AiClient(handler);
        var cfg = new AiProviderConfig
        {
            Preset = AiProviderPreset.Custom,
            CustomEndpointUrl = "http://127.0.0.1:8080/v1/chat/completions",
            Model = "hermes-3"
        };

        var result = await client.AnalyzeAsync(cfg, SamplePrompt());

        Assert.True(result.Success);
        Assert.Equal("Hermes local reply.", result.Content);
        Assert.Null(handler.LastRequest!.Headers.Authorization);
    }

    [Fact]
    public async Task HttpErrorsAndExceptions_NeverLeakApiKey()
    {
        const string secret = "sk-NEVER-LEAK-THIS-TOKEN-9999";
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent($"{{\"error\":{{\"message\":\"Bad token {secret} / Bearer {secret}\"}}}}", Encoding.UTF8, "application/json")
        }));

        using var client = new AiClient(handler);
        var cfg = new AiProviderConfig
        {
            Preset = AiProviderPreset.OpenRouter,
            Model = "nousresearch/hermes-3-llama-3.1-8b",
            ApiKey = secret
        };

        var result = await client.AnalyzeAsync(cfg, SamplePrompt());

        Assert.False(result.Success);
        Assert.DoesNotContain(secret, result.ErrorMessage);
        Assert.Contains("[REDACTED]", result.ErrorMessage);
    }

    [Fact]
    public async Task UnauthorizedAndRateLimit_ReturnFriendlyMessages()
    {
        const string secret = "sk-TEST-KEY-401";
        var handler401 = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        var handler429 = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)429)));

        using var c401 = new AiClient(handler401);
        using var c429 = new AiClient(handler429);
        var cfg = new AiProviderConfig { Preset = AiProviderPreset.Gemini, ApiKey = secret };

        var r401 = await c401.AnalyzeAsync(cfg, SamplePrompt());
        var r429 = await c429.AnalyzeAsync(cfg, SamplePrompt());

        Assert.False(r401.Success);
        Assert.Contains("401", r401.ErrorMessage);
        Assert.DoesNotContain(secret, r401.ErrorMessage);

        Assert.False(r429.Success);
        Assert.Contains("429", r429.ErrorMessage);
    }
}
