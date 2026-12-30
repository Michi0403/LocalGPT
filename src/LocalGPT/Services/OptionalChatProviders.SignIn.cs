using LocalGPT.BusinessObjects;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LocalGPT.Services;

/// <summary>Desktop ChatGPT sign-in with a device registration and a short-lived IPv4 loopback callback.</summary>
public sealed partial class OptionalChatProviders
{
    /// <summary>OpenID issuer and authorization origin.</summary>
    private const string Issuer = "https://auth.openai.com";
    /// <summary>Prevents overlapping browser transactions without blocking existing requests.</summary>
    private readonly SemaphoreSlim signIn = new(1, 1);

    /// <summary>Opens a temporary listener before exposing the authorization link. Never takes credentials from the browser.</summary>
    /// <param name="showLink">Publishes a browser link for this attempt only.</param>
    /// <param name="token">Cancels when the setup page closes or the user cancels.</param>
    /// <returns>True when the first account was connected.</returns>
    internal async Task<bool> ConnectAsync(Func<string, Task> showLink, CancellationToken token)
    {
        bool held = false, started = false;
        try
        {
            started = await signIn.WaitAsync(0, token).ConfigureAwait(false);
            if (!started) throw new InvalidOperationException("Another sign-in is pending.");
            await gate.WaitAsync(token).ConfigureAwait(false);
            held = true;
            if (!File.Exists(file)) await SaveAsync(accounts, token).ConfigureAwait(false);
            var prior = accounts;
            gate.Release();
            held = false;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(5));
            var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var nonce = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
            using var port = new TcpListener(IPAddress.Loopback, 0);
            port.Start();
            var origin = $"http://127.0.0.1:{((IPEndPoint)port.LocalEndpoint).Port}";
            port.Stop();
            var redirect = origin + "/auth/callback";
            using var listener = new HttpListener();
            listener.Prefixes.Add(origin + "/");
            listener.Start();
            Dictionary<string, string?> query = new()
            {
                ["client_id"] = prior.Client.Length == 0 ? "dynamic_agent_client" : prior.Client,
                ["ext_agent_host_id"] = prior.Host, ["response_type"] = "code", ["redirect_uri"] = redirect,
                ["scope"] = "openid profile email offline_access resource.invoke chatgpt.tokens.use.direct",
                ["resource"] = OpenAI, ["state"] = state, ["nonce"] = nonce, ["code_challenge_method"] = "S256",
                ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            };
            if (prior.Client.Length == 0) query.Add("agent_name_hint", "LocalGPT");
            await showLink(QueryHelpers.AddQueryString(Issuer + "/api/accounts/authorize", query)).ConfigureAwait(false);

            using var cancellation = timeout.Token.Register(listener.Close);
            HttpListenerContext context;
            try { context = await listener.GetContextAsync().ConfigureAwait(false); }
            catch (Exception exception) when (timeout.IsCancellationRequested && exception is HttpListenerException or ObjectDisposedException)
            {
                throw new OperationCanceledException("ChatGPT sign-in cancelled.", exception, timeout.Token);
            }
            var request = context.Request;
            var parameters = request.QueryString;
            var valid = request.HttpMethod == "GET" && request.Url?.GetLeftPart(UriPartial.Path) == redirect &&
                request.RemoteEndPoint.Address.Equals(IPAddress.Loopback) && parameters["state"] == state;
            using (var response = context.Response)
            {
                response.StatusCode = valid ? 200 : 400;
                response.Headers["Cache-Control"] = "no-store";
                response.Headers["Referrer-Policy"] = "no-referrer";
                response.ContentType = "text/plain; charset=utf-8";
                await response.OutputStream.WriteAsync("Return to LocalGPT to check sign-in. You can close this tab."u8.ToArray(), timeout.Token).ConfigureAwait(false);
            }
            listener.Stop();
            if (!valid || parameters["error"] is not null || parameters["code"] is not { Length: > 0 } code)
                throw new InvalidOperationException("Sign-in denied or invalid callback.");
            var issued = parameters["client_id"] ?? prior.Client;
            if (issued.Length is 0 or > 256 || issued == "dynamic_agent_client" ||
                issued.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')) ||
                (prior.Client.Length > 0 && issued != prior.Client))
                throw new InvalidOperationException("Unexpected registration.");

            await gate.WaitAsync(timeout.Token).ConfigureAwait(false);
            held = true;
            if (prior.Client != accounts.Client || prior.Access != accounts.Access)
                throw new InvalidOperationException("Account changed during sign-in.");
            if (prior.Client.Length == 0)
                await SaveAsync(accounts with { Client = issued }, timeout.Token).ConfigureAwait(false);
            await ExchangeAsync(new() { ["grant_type"] = "authorization_code", ["code"] = code,
                ["code_verifier"] = verifier, ["redirect_uri"] = redirect }, nonce, timeout.Token).ConfigureAwait(false);
            return prior.Subject.Length == 0;
        }
        catch (OperationCanceledException) { logger.LogDebug("ChatGPT sign-in cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("ChatGPT sign-in did not complete ({Type}).", exception.GetType().Name);
            throw;
        }
        finally
        {
            if (held) gate.Release();
            if (started) signIn.Release();
        }
    }

    /// <summary>Exchanges a code or rotates a refresh token while the provider gate is held.</summary>
    /// <param name="values">Grant-specific form fields.</param>
    /// <param name="nonce">Required nonce for the interactive flow, null for refresh.</param>
    /// <param name="token">Deadline for the HTTP exchange.</param>
    /// <returns>Completes once the verified token set is saved.</returns>
    private async Task ExchangeAsync(Dictionary<string, string> values, string? nonce, CancellationToken token)
    {
        try
        {
            values["client_id"] = accounts.Client;
            values["resource"] = OpenAI;
            using var client = clients.CreateClient("OptionalChatProviders");
            using var body = new FormUrlEncodedContent(values);
            using var response = await client.PostAsync(Issuer + "/api/accounts/oauth/token", body, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var document = await response.Content.ReadFromJsonAsync<JsonDocument>(token).ConfigureAwait(false) ?? throw new InvalidDataException();
            var data = document.RootElement;
            var scope = data.TryGetProperty("scope", out var granted) ? granted.GetString() : nonce is null ? accounts.Scope : null;
            var scopes = scope?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (!scopes.Contains("chatgpt.tokens.use.direct") || !scopes.Contains("resource.invoke") ||
                !string.Equals(data.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase) ||
                data.GetProperty("access_token").GetString() is not { Length: > 0 } access ||
                !data.GetProperty("expires_in").TryGetInt32(out var seconds) || seconds <= 0)
                throw new InvalidOperationException("ChatGPT plan usage was not granted.");
            var next = accounts with
            {
                Access = access, Scope = scope!, Expiry = DateTimeOffset.UtcNow.AddSeconds(seconds),
                Refresh = data.TryGetProperty("refresh_token", out var replacement) ? replacement.GetString() ?? "" :
                    nonce is null ? accounts.Refresh : ""
            };
            if (nonce is not null || data.TryGetProperty("id_token", out _))
            {
                var jwt = data.GetProperty("id_token").GetString() ?? throw new InvalidDataException();
                var keys = new JsonWebKeySet(await client.GetStringAsync(Issuer + "/.well-known/jwks.json", token).ConfigureAwait(false));
                var validation = await new JsonWebTokenHandler { MapInboundClaims = false }.ValidateTokenAsync(jwt, new TokenValidationParameters
                {
                    RequireSignedTokens = true, ValidateIssuerSigningKey = true, IssuerSigningKeys = keys.GetSigningKeys(),
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256], ValidateIssuer = true, ValidIssuer = Issuer,
                    ValidateAudience = true, ValidAudience = accounts.Client, IgnoreTrailingSlashWhenValidatingAudience = false,
                    ValidateLifetime = true, RequireExpirationTime = true, ClockSkew = TimeSpan.FromSeconds(30)
                }).ConfigureAwait(false);
                if (!validation.IsValid || validation.ClaimsIdentity.FindFirst("sub")?.Value is not { Length: > 0 } subject ||
                    nonce is not null && validation.ClaimsIdentity.FindFirst("nonce")?.Value != nonce ||
                    accounts.Subject.Length > 0 && accounts.Subject != subject)
                    throw new InvalidOperationException("ChatGPT identity validation failed.");
                next = next with { Identity = jwt, Subject = subject,
                    Email = validation.ClaimsIdentity.FindFirst("email")?.Value ?? "Connected account" };
            }
            await SaveAsync(next, CancellationToken.None).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { logger.LogDebug("Token exchange cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogWarning("Token exchange failed ({Type}).", exception.GetType().Name);
            throw new InvalidOperationException("Sign in again and allow ChatGPT plan usage.");
        }
    }

    /// <summary>Removes the chosen credential locally, attempting remote refresh-token revocation first.</summary>
    /// <param name="kind">Registration to remove. Only the delegated plan has remote revocation.</param>
    /// <param name="token">Cancels waiting for other profile updates.</param>
    /// <returns>False if remote revocation could not be verified.</returns>
    internal async Task<bool> DisconnectAsync(string kind, CancellationToken token)
    {
        var held = false;
        try
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            held = true;
            var provider = catalog.All.Single(p => p.Kind == kind);
            var revoked = !provider.Plan || accounts.Refresh.Length == 0;
            if (!revoked)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                    using var client = clients.CreateClient("OptionalChatProviders");
                    using var discovery = await client.GetFromJsonAsync<JsonDocument>(Issuer + "/.well-known/openid-configuration", timeout.Token).ConfigureAwait(false);
                    var address = discovery!.RootElement.GetProperty("revocation_endpoint").GetString();
                    if (discovery.RootElement.GetProperty("issuer").GetString() == Issuer &&
                        address?.StartsWith(Issuer + "/", StringComparison.Ordinal) == true)
                    {
                        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = accounts.Client,
                            ["token"] = accounts.Refresh, ["token_type_hint"] = "refresh_token" });
                        using var result = await client.PostAsync(address, form, timeout.Token).ConfigureAwait(false);
                        revoked = result.StatusCode == HttpStatusCode.OK;
                    }
                }
                catch (Exception exception)
                {
                    logger.LogWarning("Remote revocation unconfirmed ({Type}).", exception.GetType().Name);
                }
            }
            var models = new Dictionary<string, Selection>(accounts.Models);
            models.Remove(kind);
            var next = accounts with { Models = models };
            if (provider.Plan) next = next with { Access = "", Refresh = "", Identity = "", Scope = "",
                Email = "", PlanModel = "", Expiry = default };
            if (kind == ProviderModelKinds.Claude) next = next with { ClaudeKey = "", ClaudeModel = "" };
            await SaveAsync(next, CancellationToken.None).ConfigureAwait(false);
            return revoked;
        }
        catch (OperationCanceledException) { logger.LogDebug("Disconnect cancelled."); throw; }
        catch (Exception exception)
        {
            logger.LogError("Local provider disconnect failed ({Type}).", exception.GetType().Name);
            throw;
        }
        finally { if (held) gate.Release(); }
    }
}
