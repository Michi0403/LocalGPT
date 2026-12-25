using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration.Memory;
using System.Net;
using ConfigurationManager = Microsoft.Extensions.Configuration.ConfigurationManager;

namespace LocalGPT.Services;

/// <summary>Reconcile a single private HTTPS listener without restarting the app or its active 1-Wire sessions.</summary>
/// <param name="configuration">Isolated Kestrel configuration with a replaceable final memory source.</param>
/// <param name="endpoint">Validated startup TLS settings, independent of unsaved installer edits.</param>
/// <param name="listener">Public certificate information and confirmed live address for pairing.</param>
/// <param name="certificates">Private address and DNS scope validation.</param>
/// <param name="server">Running server used to confirm successful endpoint reloads.</param>
/// <param name="lifetime">Delays initial binding until the primary local UI is listening.</param>
/// <param name="logger">Diagnostics without addresses, names or private certificate details.</param>
internal sealed class LanEndpointHostedService(
    [FromKeyedServices("LocalGPTLan")] ConfigurationManager configuration,
    [FromKeyedServices("LocalGPTLan")] RemoteWebEndpointOptions endpoint,
    CompanionListener listener, INetworkCertificateService certificates, IServer server,
    IHostApplicationLifetime lifetime, ILogger<LanEndpointHostedService> logger) : BackgroundService
{
    private string? requestedOrigin;

    /// <summary>Check for late Wi-Fi, VPN or DNS availability and reconcile a changed lease until shutdown.</summary>
    /// <param name="stoppingToken">Application shutdown cancellation.</param>
    /// <returns>Completion after the last in-flight lookup and timer disposal.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = lifetime.ApplicationStarted.Register(() => ready.TrySetResult());
            await ready.Task.WaitAsync(stoppingToken).ConfigureAwait(false);
            using var check = new PeriodicTimer(TimeSpan.FromSeconds(10));
            do
            {
                await RefreshAsync(stoppingToken).ConfigureAwait(false);
            }
            while (await check.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError("LAN listener monitoring stopped ({Type}). Local access is unaffected.", ex.GetType().Name);
        }
        finally { listener.ActiveAddress = null; }
    }

    /// <summary>Replace only the managed endpoint and advertise it only after Kestrel reports the exact binding.</summary>
    /// <param name="cancellationToken">Stops a pending name check on shutdown.</param>
    /// <returns>Completion of one observation and any requested reload.</returns>
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            IPAddress? next = null;
            if (listener.Tls && listener.ExpiresUtc > DateTime.UtcNow)
            {
                if (listener.LanName is { } binding)
                    next = await certificates.ResolveLanNameAsync(binding, cancellationToken).ConfigureAwait(false);
                else if (IPAddress.TryParse(listener.BindAddress, out var saved) && certificates.GetLanAddresses().Contains(saved.ToString()))
                    next = saved;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var origin = next == null ? null : new UriBuilder(Uri.UriSchemeHttps, next.ToString(), listener.Port).Uri.GetLeftPart(UriPartial.Authority);
            if (origin != requestedOrigin)
                RequestReload(origin);
            else if (origin != null && !IsBound(origin))
            {
                // A failed bind can leave the same configuration in Kestrel. Withdraw it before a retry.
                logger.LogWarning("Private HTTPS has not bound. Retrying after the next address check.");
                RequestReload(null);
                return;
            }

            if (origin == null || next == null || next.Equals(listener.ActiveAddress)) return;
            for (var attempt = 0; attempt < 30 && !IsBound(origin); attempt++)
                await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken).ConfigureAwait(false);
            if (IsBound(origin))
            {
                listener.ActiveAddress = next;
                logger.LogInformation("The private HTTPS listener is ready for browser pairing.");
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("LAN address check failed ({Type}). Pausing private HTTPS.", ex.GetType().Name);
            RequestReload(null);
        }
    }

    /// <summary>Inspect the actual listener list rather than inferring success from a configuration write.</summary>
    /// <param name="origin">Exact private HTTPS authority requested from Kestrel.</param>
    /// <returns>True when the server advertises this authority.</returns>
    private bool IsBound(string origin)
    {
        try
        {
            return server.Features.Get<IServerAddressesFeature>()?.Addresses.Any(item =>
                Uri.TryCreate(item, UriKind.Absolute, out var address) && address.GetLeftPart(UriPartial.Authority) == origin) == true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug("Kestrel binding check unavailable ({Type}).", ex.GetType().Name);
            return false;
        }
    }

    /// <summary>Atomically replace the isolated endpoint source. An empty source removes every key of this endpoint.</summary>
    /// <param name="origin">Concrete private HTTPS address or null to stop listening.</param>
    private void RequestReload(string? origin)
    {
        try
        {
            listener.ActiveAddress = null;
            var values = new Dictionary<string, string?>();
            if (origin != null)
            {
                values["Endpoints:LocalGPTLan:Url"] = origin;
                values["Endpoints:LocalGPTLan:Certificate:Path"] = endpoint.CertificatePath;
                values["Endpoints:LocalGPTLan:Certificate:Password"] = endpoint.CertificatePassword;
            }
            ((IConfigurationBuilder)configuration).Sources[^1] = new MemoryConfigurationSource { InitialData = values };
            requestedOrigin = origin;
            if (origin == null) logger.LogInformation("Private HTTPS paused until the approved address is available.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot update the private HTTPS listener ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
