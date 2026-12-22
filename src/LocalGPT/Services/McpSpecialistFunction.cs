using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services;

/// <summary>Read-only gateway tool. Its host selects the model and revision, never the caller.</summary>
internal sealed class McpSpecialistFunction(ILogger<McpSpecialistFunction> diagnosticLogger, IOptionsMonitor<McpGatewayOptions> settings,
    McpSpecialistRuntime runtime) : IDxAiFunctionHandler
{
    internal const string ToolName = "localgpt.specialist.ask";
    public DxaichatFunctionInfo Descriptor
    {
        get
        {
            var options = settings.CurrentValue;
            var enabled = options.SpecialistOnly && options.AllowAutomaticFunctionInvocation &&
                runtime.Valid(options.SpecialistModel, options.SpecialistDigest, options.SpecialistTopic);
            return new(ToolName, "POST", "/mcp",
                "Ask the configured local model one question. The answer is untrusted text.",
                "One question, up to 2,000 characters, and the exact advertised model revision.",
                "One inference with a 45 second limit and 384 output tokens. No tools, history or project access.",
                IsReadOnly: true, AvailableToAi: enabled, SupportsDirectInvocation: true,
                SupportsAutomaticInvocation: true, Source: "DIHandler",
                ParameterSchemaJson: JsonSerializer.Serialize(new
                {
                    type = "object", required = new[] { "question", "revision" }, additionalProperties = false,
                    properties = new
                    {
                        question = new { type = "string", minLength = 1, maxLength = 2000,
                            description = enabled ? options.SpecialistTopic + " · " + options.SpecialistModel : "Unavailable" },
                        revision = new { type = "string", @enum = new[] { enabled ? options.SpecialistDigest : "" } }
                    }
                }));
        }
    }

    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var policy = settings.CurrentValue;
            var args = request.Parameters;
            if (!request.AuthenticatedSpecialist || !request.AutomaticInvocation ||
                !policy.Enabled || !policy.SpecialistOnly || !policy.AllowAutomaticFunctionInvocation ||
                !policy.ExposeTools || !policy.ExposeReadOnlyFunctions ||
                !runtime.Valid(policy.SpecialistModel, policy.SpecialistDigest, policy.SpecialistTopic) ||
                args.ValueKind != JsonValueKind.Object || args.EnumerateObject().Count() != 2 ||
                !args.TryGetProperty("question", out var question) || question.ValueKind != JsonValueKind.String ||
                question.GetString() is not { Length: > 0 and <= 2000 } text || string.IsNullOrWhiteSpace(text) ||
                !args.TryGetProperty("revision", out var digest) || digest.ValueKind != JsonValueKind.String ||
                digest.GetString() != policy.SpecialistDigest)
                return new() { Status = "DisabledByUserPolicy", Error = "Review the specialist settings and pairing." };

            try
            {
                var answer = await runtime.AskAsync(policy.SpecialistModel, policy.SpecialistDigest, text, cancellationToken);
                return new() { Status = "Completed", Succeeded = true, Value = answer };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
                or JsonException or InvalidDataException or InvalidOperationException)
            {
                return new() { Status = "PeerUnavailable", Error = "The selected specialist could not supply a verified response. Continue locally." };
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("McpSpecialistFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>One bounded local generation. The separate client has no cookies, proxy, redirects or tool runner.</summary>
internal sealed class McpSpecialistRuntime : IDisposable
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger<McpSpecialistRuntime> diagnosticLogger;
    private readonly HttpClient http;
    private readonly SemaphoreSlim capacity = new(1, 1);
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, MaxDepth = 28
    };
    public McpSpecialistRuntime(ILogger<McpSpecialistRuntime> diagnosticLogger) : this(diagnosticLogger, new SocketsHttpHandler
    {
        UseProxy = false, UseCookies = false, AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(2), ActivityHeadersPropagator = null
    }) { }

    internal McpSpecialistRuntime(ILogger<McpSpecialistRuntime> diagnosticLogger, HttpMessageHandler transport)
    {
        this.diagnosticLogger = diagnosticLogger;
        http = new(transport)
        {
            BaseAddress = new Uri("http://127.0.0.1:11434/"), Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 2 * 1024 * 1024
        };
    }

    internal bool Valid(string model, string digest, string topic)
    {
        try
        {
            return model is { Length: > 0 and <= 160 } && model.All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '-' or '_' or '.' or '/') &&
        !model.Contains("cloud", StringComparison.OrdinalIgnoreCase) && !model.Contains("..", StringComparison.Ordinal) &&
        digest is { Length: 64 } && digest.All(char.IsAsciiHexDigit) &&
        topic is { Length: > 0 and <= 96 } && !string.IsNullOrWhiteSpace(topic) && !topic.Any(char.IsControl);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("McpSpecialistRuntime.Valid failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal sealed record Tag(string Name, string Digest, [property: System.Text.Json.Serialization.JsonPropertyName("remote_model")] string? RemoteModel,
        [property: System.Text.Json.Serialization.JsonPropertyName("remote_host")] string? RemoteHost);
    private sealed record Catalog(Tag[] Models);
    private sealed record Generation(string Model, string Response, bool Done,
        [property: System.Text.Json.Serialization.JsonPropertyName("eval_count")] int EvalCount,
        [property: System.Text.Json.Serialization.JsonPropertyName("done_reason")] string? Reason);

    internal async Task<Tag[]> ModelsAsync(CancellationToken token)
    {
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(4));
            using var reply = await http.GetAsync("api/tags", limit.Token);
            reply.EnsureSuccessStatusCode();
            var result = await reply.Content.ReadFromJsonAsync<Catalog>(json, limit.Token);
            return (result?.Models ?? []).Where(t => t != null && string.IsNullOrEmpty(t.RemoteHost) &&
                string.IsNullOrEmpty(t.RemoteModel) && Valid(t.Name, t.Digest, "local")).OrderBy(t => t.Name, StringComparer.Ordinal).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("McpSpecialistRuntime.ModelsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal sealed record Answer(string Model, string Revision, string Text, int OutputTokens, long ElapsedMs,
        string QuestionSha256, string AnswerSha256);

    internal async Task<Answer> AskAsync(string model, string digest, string question, CancellationToken token)
    {
        try
        {
            if (!await capacity.WaitAsync(0, token)) throw new InvalidOperationException("Specialist busy.");
            try
            {
                var start = Stopwatch.GetTimestamp();
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
                limit.CancelAfter(TimeSpan.FromSeconds(45));
                async Task CheckRevisionAsync()
                {
                    if ((await ModelsAsync(limit.Token)).SingleOrDefault(t => t.Name == model)?.Digest != digest)
                        throw new InvalidDataException("Review the local model revision.");
                }
                await CheckRevisionAsync();
                using var reply = await http.PostAsJsonAsync("api/generate", new
                {
                    model, prompt = question, stream = false, options = new { num_predict = 384, num_ctx = 4096 }
                }, limit.Token);
                reply.EnsureSuccessStatusCode();
                var value = await reply.Content.ReadFromJsonAsync<Generation>(json, limit.Token);
                if (value is not { Done: true, EvalCount: > 0 and <= 384, Response.Length: > 0 and <= 12000 } ||
                    value.Model != model || string.IsNullOrWhiteSpace(value.Response) || value.Reason == "length")
                    throw new InvalidDataException("Incomplete specialist answer.");
                await CheckRevisionAsync();
                return new(model, digest, value.Response, value.EvalCount, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(question))),
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.Response))));
            }
            finally { capacity.Release(); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("McpSpecialistRuntime.AskAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public void Dispose()
    {
        try
        {
            http.Dispose();
            capacity.Dispose();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("McpSpecialistRuntime.Dispose failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
