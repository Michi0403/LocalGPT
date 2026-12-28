using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Security.Cryptography;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Services;

/// <summary>Device-local registrations for two independently enabled cloud providers. No credentials enter provider metadata.</summary>
/// <param name="clients">Bounded HTTPS transport with cookies, redirects and request logging disabled.</param>
/// <param name="protection">User profile data protection for registrations and credentials.</param>
/// <param name="platform">Owns restrictive file creation on this OS.</param>
/// <param name="logger">Reports operation and failure types only.</param>
public sealed partial class OptionalChatProviders(IHttpClientFactory clients, IDataProtectionProvider protection,
    IPlatformRuntimeService platform, ILogger<OptionalChatProviders> logger) : IHostedService
{
    /// <summary>Public Responses resource used for registration, discovery and inference.</summary>
    internal const string OpenAI = "https://api.openai.com/v1";
    /// <summary>Anthropic Messages resource.</summary>
    internal const string Anthropic = "https://api.anthropic.com/v1";
    /// <summary>Serializes access to the rotating credential and profile writes.</summary>
    private readonly SemaphoreSlim gate = new(1, 1);
    /// <summary>Protected registration file outside application settings and project workspaces.</summary>
    private readonly string file = LocalGptApplicationDataPaths.ResolveUserPath("private", "chat-providers.bin");
    /// <summary>Independent data protection purpose.</summary>
    private readonly IDataProtector protector = protection.CreateProtector("LocalGPT.OptionalChatProviders.v1");
    /// <summary>Immutable state read by synchronous session factories.</summary>
    private volatile Accounts accounts = new();
    /// <summary>Tracks a load failure without permitting a fresh write over inaccessible credentials.</summary>
    private bool unavailable;

    /// <summary>Private local registration. Its string representation must never include secrets.</summary>
    private sealed record Accounts
    {
        public string Host { get; init; } = $"urn:uuid:{Guid.NewGuid():D}";
        public string Client { get; init; } = "";
        public string Subject { get; init; } = "";
        public string Email { get; init; } = "";
        public string Access { get; init; } = "";
        public string Refresh { get; init; } = "";
        public string Identity { get; init; } = "";
        public string Scope { get; init; } = "";
        public DateTimeOffset Expiry { get; init; }
        public string PlanModel { get; init; } = "";
        public string ClaudeKey { get; init; } = "";
        public string ClaudeModel { get; init; } = "";
        public override string ToString() => "Private provider registration";
    }

    /// <summary>Display-only model identity from the authenticated catalog.</summary>
    /// <param name="Id">Exact ID for inference.</param>
    /// <param name="Label">Friendly provider display name.</param>
    public sealed record Choice(string Id, string Label);

    /// <summary>Account label for the local setup page.</summary>
    internal string Account => accounts.Access.Length > 0 ? accounts.Email : "";
    /// <summary>Only explicitly activated models are advertised.</summary>
    internal IReadOnlyList<ProviderModelReference> Enabled
    {
        get
        {
            var state = accounts;
            List<ProviderModelReference> result = [];
            if (state.PlanModel.Length > 0 && state.Access.Length > 0)
                result.Add(new() { ProviderKind = ProviderModelKinds.ChatGptPlan, ProviderName = "ChatGPT Plan", Endpoint = OpenAI,
                    ModelName = state.PlanModel, IsLocal = false, IsConfigured = true, SupportsBenchmark = true });
            if (state.ClaudeModel.Length > 0 && state.ClaudeKey.Length > 0)
                result.Add(new() { ProviderKind = ProviderModelKinds.Claude, ProviderName = "Claude", Endpoint = Anthropic,
                    ModelName = state.ClaudeModel, IsLocal = false, IsConfigured = true, SupportsBenchmark = true });
            return result;
        }
    }

    /// <summary>Loads device credentials without making any network requests or blocking local startup on a key-ring failure.</summary>
    /// <param name="token">Host shutdown signal.</param>
    /// <returns>Completes once active routes are available.</returns>
    public async Task StartAsync(CancellationToken token)
    {
        try
        {
            if (!File.Exists(file)) return;
            accounts = JsonSerializer.Deserialize<Accounts>(protector.Unprotect(await File.ReadAllBytesAsync(file, token).ConfigureAwait(false)))
                ?? throw new InvalidDataException();
        }
        catch (OperationCanceledException) { logger.LogDebug("Loading optional providers cancelled."); throw; }
        catch (Exception exception)
        {
            unavailable = true;
            logger.LogWarning("Optional providers remain disabled. Local registration unavailable ({Type}).", exception.GetType().Name);
        }
    }

    /// <summary>Every successful edit is already durable. There is no network work at shutdown.</summary>
    /// <param name="cancellationToken">Host shutdown signal.</param>
    /// <returns>Completed immediately.</returns>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            accounts = new();
            return Task.CompletedTask;
        }
        catch (OperationCanceledException) { logger.LogDebug("Optional provider shutdown cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogError("Optional provider shutdown failed ({Type}).", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Publishes the whole encrypted registration after a successful durable write.</summary>
    /// <param name="next">Validated replacement state.</param>
    /// <param name="token">Cancels before publication.</param>
    /// <returns>Completes after the in-process snapshot changes.</returns>
    private async Task SaveAsync(Accounts next, CancellationToken token)
    {
        var temp = file + "." + Guid.NewGuid().ToString("N");
        var owned = false;
        try
        {
            if (unavailable) throw new InvalidOperationException("The private provider store is inaccessible.");
            var payload = protector.Protect(JsonSerializer.SerializeToUtf8Bytes(next));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await using (var output = platform.CreatePrivateFile(temp, executable: false))
            {
                owned = true;
                await output.WriteAsync(payload, token).ConfigureAwait(false);
                await output.FlushAsync(token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp, file, overwrite: true);
            owned = false;
            accounts = next;
        }
        catch (OperationCanceledException) { logger.LogDebug("Saving private registration cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogError("Saving private registration failed ({Type}).", exception.GetType().Name);
            throw;
        }
        finally
        {
            if (owned) File.Delete(temp);
        }
    }

    /// <summary>Lists only the signed-in user's visible models. Supplying a Claude key checks it without saving it.</summary>
    /// <param name="claude">Select the Anthropic catalog.</param>
    /// <param name="key">Optional temporary API key for a new Anthropic registration.</param>
    /// <param name="token">Cancels catalog discovery.</param>
    /// <returns>Ordered model IDs and display names.</returns>
    internal async Task<Choice[]> DiscoverAsync(bool claude, string key, CancellationToken token)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var request = new HttpRequestMessage(HttpMethod.Get, claude ? Anthropic + "/models?limit=100" : OpenAI + "/models");
            await AuthorizeAsync(request, claude, key, timeout.Token).ConfigureAwait(false);
            using var client = clients.CreateClient("OptionalChatProviders");
            using var response = await client.SendAsync(request, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var data = await response.Content.ReadFromJsonAsync<JsonDocument>(timeout.Token).ConfigureAwait(false) ?? throw new InvalidDataException();
            return data.RootElement.GetProperty(claude ? "data" : "models").EnumerateArray()
                .Where(entry => claude || entry.TryGetProperty("visibility", out var visibility) && visibility.GetString() == "list")
                .Select(entry => new Choice(entry.GetProperty(claude ? "id" : "slug").GetString() ?? "",
                    entry.GetProperty("display_name").GetString() ?? ""))
                .Where(choice => choice.Id.Length is > 0 and <= 160 &&
                    choice.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')).ToArray();
        }
        catch (OperationCanceledException) { logger.LogDebug("Model discovery cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("Model discovery unavailable ({Type}).", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Enables exactly one catalog-verified model for Chat and Council after a human choice.</summary>
    /// <param name="claude">Select Anthropic rather than the ChatGPT account.</param>
    /// <param name="key">API key entered in the local setup editor, if changing it.</param>
    /// <param name="model">Selected catalog ID.</param>
    /// <param name="confirmed">Explicit permission to expose the selected model.</param>
    /// <param name="token">Cancels the verification or save.</param>
    /// <returns>Completes once new sessions can resolve the model.</returns>
    internal async Task EnableAsync(bool claude, string key, string model, bool confirmed, CancellationToken token)
    {
        var held = false;
        try
        {
            if (!confirmed) throw new InvalidOperationException("Choose a model and confirm its use.");
            var before = accounts;
            var choices = await DiscoverAsync(claude, key, token).ConfigureAwait(false);
            if (!choices.Any(choice => choice.Id == model)) throw new ArgumentException("Refresh the available models.");
            await gate.WaitAsync(token).ConfigureAwait(false);
            held = true;
            if (before.Subject != accounts.Subject || before.Client != accounts.Client || before.ClaudeKey != accounts.ClaudeKey)
                throw new InvalidOperationException("The connected account changed.");
            await SaveAsync(claude ? accounts with { ClaudeKey = key.Length > 0 ? key : accounts.ClaudeKey, ClaudeModel = model }
                : accounts with { PlanModel = model }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { logger.LogDebug("Provider selection cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("Provider selection not saved ({Type}).", exception.GetType().Name);
            throw;
        }
        finally { if (held) gate.Release(); }
    }

    /// <summary>Authenticates a fixed provider request and serializes refresh token rotation.</summary>
    /// <param name="request">HTTPS request with no redirect handler.</param>
    /// <param name="claude">Whether the destination must be Anthropic.</param>
    /// <param name="candidate">Temporary key allowed only for catalog inspection.</param>
    /// <param name="token">Cancels authentication.</param>
    /// <returns>Completes once the request is authorized.</returns>
    private async Task AuthorizeAsync(HttpRequestMessage request, bool claude, string candidate, CancellationToken token)
    {
        var held = false;
        try
        {
            if (request.RequestUri is not { IsAbsoluteUri: true } uri ||
                !uri.AbsoluteUri.StartsWith((claude ? Anthropic : OpenAI) + "/", StringComparison.Ordinal))
                throw new InvalidOperationException("Provider endpoint mismatch.");
            await gate.WaitAsync(token).ConfigureAwait(false);
            held = true;
            if (claude)
            {
                request.Headers.Add("anthropic-version", "2026-10-21");
                var key = candidate.Length == 0 ? accounts.ClaudeKey : candidate;
                if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Enter a Claude API key.");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                return;
            }
            if (accounts.Access.Length == 0) throw new InvalidOperationException("Continue with ChatGPT in Install.");
            if (accounts.Expiry <= DateTimeOffset.UtcNow.AddMinutes(2))
            {
                if (accounts.Refresh.Length == 0) throw new InvalidOperationException("Sign in again.");
                await ExchangeAsync(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = accounts.Refresh }, null, token).ConfigureAwait(false);
            }
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accounts.Access);
        }
        catch (OperationCanceledException) { logger.LogDebug("Provider authentication cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("Provider authentication unavailable ({Type}).", exception.GetType().Name);
            throw;
        }
        finally { if (held) gate.Release(); }
    }
}
