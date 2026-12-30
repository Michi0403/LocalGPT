using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Security.Cryptography;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Services;

/// <summary>Device-local registrations for independently enabled cloud providers. No credentials enter provider metadata.</summary>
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
    /// <summary>Fixed destinations allowed to receive a matching account credential.</summary>
    private readonly OptionalProviderCatalog catalog = new();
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
        public Dictionary<string, Selection> Models { get; init; } = [];
        public string ClaudeKey { get; init; } = "";
        public string ClaudeModel { get; init; } = "";
        public override string ToString() => "Private provider registration";
    }

    /// <summary>Private registration. The legacy plan and Anthropic keys keep their original storage fields.</summary>
    private sealed record Selection(string Model, string Key, OllamaThinkingChoice[] Choices, OllamaThinkingChoice? Default)
    {
        public override string ToString() => "Private model selection";
    }

    /// <summary>Public catalog metadata. Efforts are limited to values supported by this transport.</summary>
    public sealed record Choice(string Id, string Label, OllamaThinkingChoice[] Efforts);

    /// <summary>True after delegated sign-in, even if the account supplied no email claim.</summary>
    internal bool Connected => accounts.Access.Length > 0;
    /// <summary>Only explicitly activated models are advertised.</summary>
    internal IReadOnlyList<ProviderModelReference> Enabled
    {
        get
        {
            var state = accounts;
            List<ProviderModelReference> result = [];
            foreach (var provider in catalog.All)
            {
                var selection = state.Models.GetValueOrDefault(provider.Kind);
                var model = provider.Plan ? state.PlanModel : provider.Compatible ? selection?.Model : state.ClaudeModel;
                if (string.IsNullOrEmpty(model) || (provider.Plan ? state.Access.Length == 0 :
                    provider.Compatible ? string.IsNullOrEmpty(selection?.Key) : state.ClaudeKey.Length == 0)) continue;
                result.Add(new() { ProviderKind = provider.Kind, ProviderName = provider.Name, Endpoint = provider.Endpoint,
                    ModelName = model, IsLocal = false, IsConfigured = true, SupportsBenchmark = true,
                    ThinkingChoices = selection?.Choices ?? (provider.Plan && model == Astra ? AstraChoices : []) });
            }
            return result;
        }
    }

    /// <summary>Saved default, including the requested initial High for an existing Astra registration.</summary>
    internal OllamaThinkingChoice? DefaultFor(ProviderModelReference route)
    {
        try
        {
            return accounts.Models.TryGetValue(route.ProviderKind, out var saved) && saved.Model == route.ModelName ? saved.Default :
                route.ProviderKind == ProviderModelKinds.ChatGptPlan && route.ModelName == Astra ? new(null, "high") : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("DefaultFor could not resolve the model setting ({Type}).", ex.GetType().Name);
            throw;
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

    /// <summary>Reads model identities from the selected account without sending any chat content.</summary>
    /// <param name="kind">Fixed registration from the setup tabs.</param>
    /// <param name="key">Temporary candidate key, empty to reuse this account's own saved key.</param>
    /// <param name="token">Cancels catalog discovery.</param>
    /// <returns>Distinct, selectable models and supported reasoning values.</returns>
    internal async Task<Choice[]> DiscoverAsync(string kind, string key, CancellationToken token)
    {
        try
        {
            var provider = catalog.All.Single(p => p.Kind == kind);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var request = new HttpRequestMessage(HttpMethod.Get, provider.Endpoint +
                (kind == ProviderModelKinds.Claude ? "/models?limit=100" : "/models"));
            await AuthorizeAsync(request, provider, key, timeout.Token).ConfigureAwait(false);
            using var client = clients.CreateClient("OptionalChatProviders");
            using var response = await client.SendAsync(request, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var data = await response.Content.ReadFromJsonAsync<JsonDocument>(timeout.Token).ConfigureAwait(false) ?? throw new InvalidDataException();
            return ReadCatalog(kind, data.RootElement);
        }
        catch (OperationCanceledException) { logger.LogDebug("Model discovery cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("Model discovery unavailable ({Type}).", exception.GetType().Name);
            throw;
        }
    }

    /// <summary>Enables exactly one catalog-verified model for Chat and Council after a human choice.</summary>
    /// <param name="kind">Provider tab requesting activation.</param>
    /// <param name="key">New key or empty to retain the selected provider's existing key.</param>
    /// <param name="model">Exact model id.</param>
    /// <param name="effort">Verified reasoning setting, or null for provider defaults.</param>
    /// <param name="confirmed">Explicit permission to expose the selected model.</param>
    /// <param name="token">Cancels the verification or save.</param>
    /// <returns>Completes once new sessions can resolve the model.</returns>
    internal async Task EnableAsync(string kind, string key, string model, OllamaThinkingChoice? effort, bool confirmed, CancellationToken token)
    {
        var held = false;
        try
        {
            if (!confirmed) throw new InvalidOperationException("Choose a model and confirm its use.");
            var before = accounts;
            var choices = await DiscoverAsync(kind, key, token).ConfigureAwait(false);
            var choice = choices.SingleOrDefault(item => item.Id == model);
            if (choice is null || effort is not null && !choice.Efforts.Contains(effort))
                throw new ArgumentException("Refresh the available models.");
            await gate.WaitAsync(token).ConfigureAwait(false);
            held = true;
            if (before.Subject != accounts.Subject || before.Client != accounts.Client || before.ClaudeKey != accounts.ClaudeKey ||
                before.Models != accounts.Models || before.Access.Length > 0 && accounts.Access.Length == 0)
                throw new InvalidOperationException("The connected account changed.");
            var provider = catalog.All.Single(p => p.Kind == kind);
            var credential = provider.Compatible ? key.Length > 0 ? key : accounts.Models[kind].Key : "";
            var models = new Dictionary<string, Selection>(accounts.Models)
            {
                [kind] = new(model, credential, choice.Efforts, effort)
            };
            var next = accounts with { Models = models };
            if (provider.Plan) next = next with { PlanModel = model };
            if (kind == ProviderModelKinds.Claude)
                next = next with { ClaudeKey = key.Length > 0 ? key : accounts.ClaudeKey, ClaudeModel = model };
            await SaveAsync(next, token).ConfigureAwait(false);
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
    /// <param name="provider">Registration owning the destination and key.</param>
    /// <param name="candidate">Temporary key allowed only for catalog inspection.</param>
    /// <param name="token">Cancels authentication.</param>
    /// <returns>Completes once the request is authorized.</returns>
    private async Task AuthorizeAsync(HttpRequestMessage request, OptionalProvider provider, string candidate, CancellationToken token)
    {
        var held = false;
        try
        {
            if (request.RequestUri is not { IsAbsoluteUri: true } uri ||
                !catalog.All.Contains(provider) || !uri.AbsoluteUri.StartsWith(provider.Endpoint + "/", StringComparison.Ordinal))
                throw new InvalidOperationException("Provider endpoint mismatch.");
            await gate.WaitAsync(token).ConfigureAwait(false);
            held = true;
            if (provider.Compatible)
            {
                var credential = candidate.Length > 0 ? candidate : accounts.Models.GetValueOrDefault(provider.Kind)?.Key;
                if (string.IsNullOrWhiteSpace(credential)) throw new InvalidOperationException("Enter an API key.");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
                return;
            }
            if (provider.Kind == ProviderModelKinds.Claude)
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
