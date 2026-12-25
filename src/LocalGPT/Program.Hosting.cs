using Azure;
using Azure.AI.OpenAI;
using DevExpress.AIIntegration.Blazor.Chat;
using DevExpress.CodeParser;
using DevExpress.DataProcessing.InMemoryDataProcessor;
using LocalGPT.BusinessObjects;
using ConfigurationManager = Microsoft.Extensions.Configuration.ConfigurationManager;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Components;
using LocalGPT.Diagnostics;
using LocalGPT.Helper;
using LocalGPT.Hubs;
using LocalGPT.Interfaces;
using LocalGPT.Mcp;
using LocalGPT.Services;
using LocalGPT.Services.Formatting;
using LocalGPT.Services.Persistence;
using LocalGPT.Services.OneWire;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Hosting.StaticWebAssets;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.ServiceModel.Channels;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LocalGPT.Services.Helpers;

namespace LocalGPT
{
    /// <summary>
    /// Represents a program application type, grouping the state and behavior that belong to that domain concept.
    /// </summary>
    public static partial class Program
    {
        /// <summary>
        /// Performs configure kestrel for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="builder">Builder value supplied to the program operation and used when producing its result.</param>
        /// <param name="requestedPort">Requested port value supplied to the program operation and used when producing its result.</param>
        /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        /// <param name="browserOrigin">The installed app's preferred loopback port for browser storage.</param>
        /// <returns>The int produced by the operation.</returns>
        private static int ConfigureKestrel(WebApplicationBuilder builder, int requestedPort, string[]? args, ILogger logger,
            BrowserOriginPreference browserOrigin)
        {
            try
            {
                // Remote TLS is optional. Invalid network settings must not prevent the local UI,
                // MFA configuration, 1-Wire transport or project services from starting.
                var remote = ResolveRemoteWebEndpoint(args, builder.Configuration, builder.Environment.ContentRootPath, builder.Environment.ApplicationName, logger, out var companionListener);
                if (companionListener.Managed && builder.Configuration.GetSection("Kestrel:Endpoints:LocalGPTLan").Exists())
                {
                    logger.LogWarning("A custom Kestrel endpoint already uses LocalGPTLan. Skipping the optional managed listener.");
                    companionListener = new("", 0, false, null, false, []);
                    remote = null;
                }
                builder.Services.AddSingleton(companionListener);
                var mcp = ResolveMcpGatewayOptions(builder.Configuration, builder.Environment.ContentRootPath, logger);
                var requestedLoopbackPort = requestedPort;
                if (requestedPort <= 0)
                {
                    int[] reserved = [OneWirePort, OneWireDiscoveryPort, remote?.Port ?? 0,
                        mcp.Enabled && mcp.DedicatedListenerEnabled ? mcp.Port : 0];
                    var preferred = browserOrigin.Read();
                    requestedLoopbackPort = preferred is int candidate && !reserved.Contains(candidate) &&
                        ProbeLoopbackPort(candidate) is null ? candidate : GetFreePortExcluding(logger, reserved);
                    if (preferred.HasValue && preferred != requestedLoopbackPort)
                        logger.LogWarning("The usual browser port is busy. Taco downloads stay at the original address. Close the other app and restart LocalGPT to return there.");
                }
                var port = ResolvePrimaryListenerPortForStartup(requestedLoopbackPort, remote, mcp, logger);
                System.Threading.Volatile.Write(ref runtimePort, port);
                try
                {
                    ValidateMcpPortContract(mcp, remote);
                }
                catch (InvalidOperationException exception)
                {
                    logger.LogWarning(exception, "The optional MCP endpoint configuration conflicts with an existing LocalGPT listener. MCP is disabled for this run so the primary application can continue starting.");
                    mcp.Enabled = false;
                    mcp.DedicatedListenerEnabled = false;
                    mcp.ExposeOnPrimaryEndpoint = false;
                    SetMcpEnabledForRun(false);
                    SetMcpDedicatedListenerState(false, 0);
                    SetMcpPrimaryExposureForRun(false);
                }
                builder.Services.AddSingleton(new McpDedicatedListenerSettings(
                    mcp.Enabled && mcp.DedicatedListenerEnabled,
                    mcp.ExposeOnPrimaryEndpoint,
                    !mcp.AllowRemoteClients && IsLoopbackMcpAddress(mcp.Address),
                    mcp.Address,
                    mcp.Port,
                    mcp.Path,
                    mcp.CertificatePath,
                    mcp.CertificatePassword));

                ConfigurationManager? lan = null;
                if (remote != null && companionListener.Managed)
                {
                    var existing = builder.Configuration.GetSection("Kestrel");
                    // Keep Kestrel's existing settings. Only the last, process-local source changes with DHCP.
                    lan = new ConfigurationManager();
                    ((IConfigurationBuilder)lan).AddConfiguration(existing).AddInMemoryCollection();
                    builder.Services.AddKeyedSingleton<ConfigurationManager>("LocalGPTLan", (_, _) => lan);
                    builder.Services.AddKeyedSingleton("LocalGPTLan", remote);
                    builder.Services.AddHostedService<LanEndpointHostedService>();
                }

                builder.WebHost.ConfigureKestrel(options =>
                {
                    // Keep the historical desktop/installer endpoint exactly loopback-only.
                    options.Limits.MaxRequestBodySize = null;
                    options.Limits.MaxRequestBufferSize = null;
                    options.Listen(IPAddress.Loopback, port);

                    if (remote is null)
                        return;
                    if (lan != null)
                    {
                        options.Configure(lan, reloadOnChange: true);
                        return;
                    }

                    void ConfigureRemote(Microsoft.AspNetCore.Server.Kestrel.Core.ListenOptions listen)
                    {
                        if (!string.IsNullOrWhiteSpace(remote.CertificatePath))
                        {
                            listen.UseHttps(remote.CertificatePath, remote.CertificatePassword);
                        }
                    }

                    if (remote.Address.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase) ||
                        remote.Address.Equals("*", StringComparison.OrdinalIgnoreCase))
                    {
                        options.ListenAnyIP(remote.Port, ConfigureRemote);
                    }
                    else if (remote.Address.Equals("::", StringComparison.OrdinalIgnoreCase))
                    {
                        options.Listen(IPAddress.IPv6Any, remote.Port, ConfigureRemote);
                    }
                    else if (IPAddress.TryParse(remote.Address, out var bindAddress))
                    {
                        options.Listen(bindAddress, remote.Port, ConfigureRemote);
                    }
                    else
                    {
                        throw new InvalidOperationException($"Configured LocalGPT remote bind address '{remote.Address}' is not an IP address. Use 0.0.0.0, ::, or a concrete interface address.");
                    }
                });

                if (remote is not null && lan is null)
                {
                    var scheme = string.IsNullOrWhiteSpace(remote.CertificatePath) ? "http" : "https";
                    logger.LogWarning(
                        "Optional LocalGPT network endpoint enabled at {Scheme}://{Address}:{Port}. Access control remains the responsibility of the host firewall/VPN; HTTP does not encrypt browser traffic.",
                        scheme, remote.Address, remote.Port);
                }

                return port;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Kestrel endpoint configuration failed.");
                throw;
            }
        }


        /// <summary>
        /// Resolves a startable primary loopback port while preserving the historical requested port whenever Windows permits it.
        /// Access-denied socket reservations are recoverable because they do not identify another LocalGPT instance; address-in-use remains
        /// authoritative so the WinUI wrapper can probe and reuse an already-running LocalGPT process instead of starting a duplicate host.
        /// </summary>
        /// <param name="requestedPort">Requested loopback application port.</param>
        /// <param name="remote">Optional remote web endpoint that must not collide with a recovered loopback port.</param>
        /// <param name="mcp">MCP gateway options whose dedicated listener must remain on a separate port.</param>
        /// <param name="logger">Logger used to record startup diagnostics.</param>
        /// <returns>The requested port, or an available loopback replacement only when the requested port is denied by the operating system.</returns>
        private static int ResolvePrimaryListenerPortForStartup(
            int requestedPort,
            RemoteWebEndpointOptions? remote,
            McpGatewayOptions mcp,
            ILogger logger)
        {
            if (requestedPort <= 0)
                return requestedPort;

            var bindError = ProbeLoopbackPort(requestedPort);
            if (bindError is null)
                return requestedPort;

            if (bindError == SocketError.AddressAlreadyInUse)
            {
                logger.LogInformation(
                    "The requested LocalGPT loopback port {Port} is already in use. Keeping that endpoint so the desktop wrapper can reuse an existing LocalGPT instance when its health probe succeeds.",
                    requestedPort);
                return requestedPort;
            }

            if (bindError != SocketError.AccessDenied)
            {
                logger.LogWarning(
                    "The requested LocalGPT loopback port {Port} failed its startup preflight with socket error {SocketError}. Kestrel will keep the requested endpoint so the original failure remains visible instead of silently changing application identity.",
                    requestedPort, bindError);
                return requestedPort;
            }

            var excludedPorts = new List<int>
            {
                requestedPort,
                OneWirePort,
                OneWireDiscoveryPort
            };
            if (remote is not null && remote.Port > 0)
                excludedPorts.Add(remote.Port);
            if (mcp.Enabled && mcp.DedicatedListenerEnabled && mcp.Port > 0)
                excludedPorts.Add(mcp.Port);

            var replacement = GetFreePortExcluding(logger, excludedPorts.ToArray());
            if (replacement <= 0)
            {
                logger.LogError(
                    "Windows denied the requested LocalGPT loopback port {Port}, and no safe replacement loopback port could be reserved. Kestrel will keep the requested endpoint so startup diagnostics remain accurate.",
                    requestedPort);
                return requestedPort;
            }

            logger.LogWarning(
                "Windows denied the requested LocalGPT loopback port {RequestedPort}. LocalGPT recovered startup by selecting loopback port {ReplacementPort}; runtime/server.json and the desktop wrapper will use the recovered endpoint.",
                requestedPort, replacement);
            return replacement;
        }

        /// <summary>
        /// Probes the loopback bind that Kestrel will need without retaining the socket.
        /// </summary>
        /// <param name="port">Loopback TCP port to probe.</param>
        /// <returns><see langword="null"/> when the bind succeeds; otherwise the socket error reported by the operating system.</returns>
        private static SocketError? ProbeLoopbackPort(int port)
        {
            TcpListener? listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                listener.Server.ExclusiveAddressUse = true;
                listener.Start();
                return null;
            }
            catch (SocketException exception)
            {
                return exception.SocketErrorCode;
            }
            finally
            {
                listener?.Stop();
            }
        }

        /// <summary>
        /// Resolves remote web endpoint for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
        /// <param name="configuration">Configuration containing the caller-supplied values that control this operation.</param>
        /// <param name="contentRootPath">Content root path value supplied to the program operation and used when producing its result.</param>
        /// <param name="applicationName">Application name value supplied to the program operation and used when producing its result.</param>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        /// <param name="listener">Effective port and public certificate facts for the phone pairing guide.</param>
        /// <returns>The remote web endpoint options produced by the operation.</returns>
        private static RemoteWebEndpointOptions? ResolveRemoteWebEndpoint(
            string[]? args,
            IConfiguration configuration,
            string contentRootPath,
            string applicationName,
            ILogger logger,
            out CompanionListener listener)
        {
            listener = new("", 0, false, null, false, []);
            try
            {
                var configured = configuration.GetSection(RemoteWebEndpointOptions.SectionName).Get<RemoteWebEndpointOptions>()
                    ?? new RemoteWebEndpointOptions();

                var address = FirstNonEmpty(
                    GetCommandLineValue(args ?? Array.Empty<string>(), "--network-address"),
                    Environment.GetEnvironmentVariable("LOCALGPT_NETWORK_ADDRESS"),
                    configured.Address) ?? "0.0.0.0";

                var portText = FirstNonEmpty(
                    GetCommandLineValue(args ?? Array.Empty<string>(), "--network-port"),
                    Environment.GetEnvironmentVariable("LOCALGPT_NETWORK_PORT"));
                var port = configured.Port;
                if (!string.IsNullOrWhiteSpace(portText) && !int.TryParse(portText, out port))
                    throw new InvalidOperationException("LOCALGPT network port must be numeric.");

                var enabledText = FirstNonEmpty(
                    GetCommandLineValue(args ?? Array.Empty<string>(), "--network-enabled"),
                    Environment.GetEnvironmentVariable("LOCALGPT_NETWORK_ENABLED"));
                var enabled = configured.Enabled || port > 0;
                if (!string.IsNullOrWhiteSpace(enabledText) && bool.TryParse(enabledText, out var parsedEnabled))
                    enabled = parsedEnabled;

                if (!enabled)
                    return null;
                if (port is <= 0 or > 65535)
                    throw new InvalidOperationException("The optional LocalGPT network endpoint requires a port between 1 and 65535.");
                if (port == Port)
                    throw new InvalidOperationException("The optional LocalGPT network endpoint must use a different port than the authoritative loopback endpoint.");
                var normalizedAddress = address.Trim();
                if (!normalizedAddress.Equals("0.0.0.0", StringComparison.OrdinalIgnoreCase) &&
                    !normalizedAddress.Equals("*", StringComparison.OrdinalIgnoreCase) &&
                    !normalizedAddress.Equals("::", StringComparison.OrdinalIgnoreCase) &&
                    !IPAddress.TryParse(normalizedAddress, out _))
                    throw new InvalidOperationException("The optional LocalGPT network endpoint bind address must be an IP address, 0.0.0.0, ::, or *.");

                var certificatePath = FirstNonEmpty(
                    GetCommandLineValue(args ?? Array.Empty<string>(), "--network-certificate"),
                    Environment.GetEnvironmentVariable("LOCALGPT_NETWORK_CERTIFICATE"),
                    configured.CertificatePath) ?? string.Empty;
                var certificatePassword = FirstNonEmpty(
                    GetCommandLineValue(args ?? Array.Empty<string>(), "--network-certificate-password"),
                    Environment.GetEnvironmentVariable("LOCALGPT_NETWORK_CERTIFICATE_PASSWORD"),
                    configured.CertificatePassword) ?? string.Empty;

                if (!string.IsNullOrWhiteSpace(certificatePath))
                {
                    certificatePath = Environment.ExpandEnvironmentVariables(certificatePath.Trim());
                    if (!Path.IsPathRooted(certificatePath))
                        certificatePath = Path.GetFullPath(Path.Combine(contentRootPath, certificatePath));
                    // A configured HTTPS endpoint must never silently downgrade to HTTP.
                    // If TLS is unavailable, disable only this optional endpoint and keep loopback active.
                    if (!File.Exists(certificatePath))
                    {
                        logger.LogWarning(
                            "Configured LocalGPT network TLS certificate is missing at {CertificatePath}. " +
                            "Disabling the optional network endpoint for this run; the local loopback application remains available. No HTTP downgrade is permitted.",
                            certificatePath);
                        return null;
                    }
                    else
                    {
                        try
                        {
                            using var endpointCertificate = X509CertificateLoader.LoadPkcs12FromFile(
                                certificatePath, certificatePassword, X509KeyStorageFlags.DefaultKeySet);
                            // A certificate that advertises EKU must explicitly permit HTTPS server authentication.
                            // This preflight avoids Kestrel aborting the entire LocalGPT process at host startup.
                            var enhancedKeyUsages = endpointCertificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().ToList();
                            var supportsServerAuthentication = enhancedKeyUsages.Count == 0 ||
                                enhancedKeyUsages.Any(extension => extension.EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>()
                                    .Any(usage => string.Equals(usage.Value, "1.3.6.1.5.5.7.3.1", StringComparison.Ordinal)));
                            if (!endpointCertificate.HasPrivateKey ||
                                DateTime.UtcNow < endpointCertificate.NotBefore.ToUniversalTime() ||
                                DateTime.UtcNow > endpointCertificate.NotAfter.ToUniversalTime() ||
                                !supportsServerAuthentication)
                            {
                                throw new InvalidOperationException(
                                    "Configured network TLS certificate has no usable private key, is outside its validity period, or lacks Server Authentication EKU.");
                            }
                            // Keep the pairing hint independent of the private key and of future settings edits.
                            listener = new(normalizedAddress, port, true, endpointCertificate.NotAfter.ToUniversalTime(),
                                endpointCertificate.SubjectName.RawData.AsSpan().SequenceEqual(endpointCertificate.IssuerName.RawData), [])
                            {
                                ServerDer = endpointCertificate.RawData
                            };
                            try
                            {
                                var names = endpointCertificate.Extensions.OfType<X509SubjectAlternativeNameExtension>()
                                    .SelectMany(extension => extension.EnumerateIPAddresses()).ToArray();
                                var dns = endpointCertificate.Extensions.OfType<X509SubjectAlternativeNameExtension>()
                                    .SelectMany(extension => extension.EnumerateDnsNames()).ToArray();
                                listener = listener with { IpNames = names, DnsNames = dns };
                            }
                            catch (System.Security.Cryptography.CryptographicException)
                            {
                                logger.LogWarning("Cannot read the HTTPS certificate names for browser pairing.");
                            }
                        }
                        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or InvalidOperationException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
                        {
                            logger.LogWarning(ex,
                                "Configured LocalGPT network TLS certificate is unusable at {CertificatePath}. " +
                                "Disabling only the optional network endpoint for this run; no HTTP downgrade is permitted.",
                                certificatePath);
                            return null;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(certificatePath))
                    listener = new(normalizedAddress, port, false, null, false, []);
                var binding = configured.LanName;
                if (binding != null && normalizedAddress == binding.Address)
                {
                    if (!listener.Tls || !listener.DnsNames.Contains(binding.Name, StringComparer.OrdinalIgnoreCase))
                    {
                        logger.LogWarning("The selected stable name is missing from this HTTPS certificate. Review TLS setup.");
                        listener = new("", 0, false, null, false, []);
                        return null;
                    }
                    listener = listener with { LanName = binding };
                }
                // Follow only opted-in names or the exact saved address of a wizard-created certificate.
                if (listener.Tls && IPAddress.TryParse(normalizedAddress, out var selected) &&
                    !selected.Equals(IPAddress.Any) && !selected.Equals(IPAddress.IPv6Any) && !IPAddress.IsLoopback(selected) &&
                    (listener.LanName != null || Path.GetFileName(certificatePath).StartsWith("LocalGPT-LAN-", StringComparison.OrdinalIgnoreCase)))
                    listener = listener with { Managed = true };
                return new RemoteWebEndpointOptions
                {
                    Enabled = true,
                    Address = normalizedAddress,
                    Port = port,
                    CertificatePath = certificatePath,
                    CertificatePassword = certificatePassword
                };
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Security.Cryptography.CryptographicException or IOException or UnauthorizedAccessException or PlatformNotSupportedException or System.Net.NetworkInformation.NetworkInformationException)
            {
                logger.LogWarning(ex,
                    "The optional LocalGPT network endpoint configuration is invalid for {ApplicationName}. " +
                    "Disabling this endpoint for the current run; the primary loopback application remains available.",
                    applicationName);
                return null;
            }
        }

        /// <summary>
        /// Retrieves command line value for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
        /// <param name="switchName">Switch name value supplied to the program operation and used when producing its result.</param>
        /// <returns>The string produced by the operation.</returns>
        private static string? GetCommandLineValue(string[] args, string switchName)
        {
            for (var index = 0; index < args.Length; index++)
            {
                var current = args[index];
                if (current.StartsWith(switchName + "=", StringComparison.OrdinalIgnoreCase))
                    return current[(switchName.Length + 1)..];
                if (current.Equals(switchName, StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
                    return args[index + 1];
            }
            return null;
        }

        /// <summary>
        /// Performs first non empty for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="values">Values value supplied to the program operation and used when producing its result.</param>
        /// <returns>The string produced by the operation.</returns>
        private static string? FirstNonEmpty(params string?[] values) =>
            values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        /// <summary>
        /// Resolves requested port for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
        /// <param name="configuration">Configuration containing the caller-supplied values that control this operation.</param>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        /// <returns>The int produced by the operation.</returns>
        private static int ResolveRequestedPort(string[]? args, IConfiguration configuration, ILogger logger)
        {
            // The installer historically starts LocalGPT.exe with a positional numeric port.
            // Keep that contract first, while also supporting explicit switches/configuration.
            if (args is { Length: > 0 } && int.TryParse(args[0], out var positionalPort))
            {
                if (positionalPort is > 0 and <= 65535)
                    return positionalPort;
                logger.LogWarning("Ignoring invalid positional LocalGPT port {RequestedPort}; default {DefaultPort} remains active.", args[0], DefaultPort);
            }

            return ResolveConfiguredPort(
                args,
                configuration,
                "--port",
                "LOCALGPT_PORT",
                "LocalGPT:Port",
                configuration.GetValue<int?>("ApiCore:HttpPort") is > 0 and <= 65535 ? configuration.GetValue<int>("ApiCore:HttpPort") : DefaultPort,
                allowDynamic: true,
                logger);
        }

        /// <summary>
        /// Resolves configured port for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="args">Args value supplied to the program operation and used when producing its result.</param>
        /// <param name="configuration">Configuration containing the caller-supplied values that control this operation.</param>
        /// <param name="switchName">Switch name value supplied to the program operation and used when producing its result.</param>
        /// <param name="environmentName">Environment name value supplied to the program operation and used when producing its result.</param>
        /// <param name="configurationKey">Configuration key value supplied to the program operation and used when producing its result.</param>
        /// <param name="fallback">Fallback value supplied to the program operation and used when producing its result.</param>
        /// <param name="allowDynamic">Value indicating whether allow dynamic should apply to this operation.</param>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        /// <returns>The int produced by the operation.</returns>
        private static int ResolveConfiguredPort(
            string[]? args,
            IConfiguration configuration,
            string switchName,
            string environmentName,
            string configurationKey,
            int fallback,
            bool allowDynamic,
            ILogger logger)
        {
            if (args is { Length: > 0 })
            {
                for (var index = 0; index < args.Length; index++)
                {
                    if (!string.Equals(args[index], switchName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (index + 1 < args.Length && int.TryParse(args[index + 1], out var commandLinePort) &&
                        ((commandLinePort is > 0 and <= 65535) || (allowDynamic && commandLinePort == 0)))
                        return commandLinePort;
                    logger.LogWarning("Ignoring invalid {SwitchName} value; fallback port {FallbackPort} remains active.", switchName, fallback);
                }
            }

            var environmentValue = Environment.GetEnvironmentVariable(environmentName);
            if (int.TryParse(environmentValue, out var environmentPort) &&
                ((environmentPort is > 0 and <= 65535) || (allowDynamic && environmentPort == 0)))
                return environmentPort;

            var configuredPort = configuration.GetValue<int?>(configurationKey);
            if ((configuredPort is > 0 and <= 65535) || (allowDynamic && configuredPort == 0))
                return configuredPort.Value;

            return fallback;
        }

        /// <summary>
        /// Validates port contracts for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        private static void ValidatePortContracts(ILogger logger)
        {
            // The installer-selected web port is authoritative. Optional organic wiring must adapt
            // around it and must never prevent the desktop bootstrap from starting.
            if (OneWirePort == Port || OneWirePort == OneWireDiscoveryPort)
            {
                var previous = OneWirePort;
                var replacement = GetFreePortExcluding(logger, Port, OneWireDiscoveryPort);
                if (replacement <= 0)
                {
                    logger.LogError(
                        "No safe organic 1-Wire TCP port could be reserved. The LocalGPT installer/bootstrap port {ApplicationPort} remains authoritative; organic TCP startup will be fault-contained.",
                        Port);
                }
                else
                {
                    System.Threading.Volatile.Write(ref runtimeOneWirePort, replacement);
                    logger.LogWarning(
                        "Reassigned conflicting optional organic TCP port {PreviousPort} to {ReplacementPort}; the installer/bootstrap application port {ApplicationPort} was preserved unchanged.",
                        previous, replacement, Port);
                }
            }

            if (Port == OneWireDiscoveryPort)
            {
                logger.LogInformation(
                    "Application TCP and organic discovery UDP both use numeric port {Port}. They are separate transports; the installer/bootstrap listener remains unchanged.",
                    Port);
            }

            logger.LogInformation(
                "Validated LocalGPT port contracts: app/installer TCP {ApplicationPort}, organic TCP {OneWirePort}, discovery UDP {DiscoveryPort}.",
                Port, OneWirePort, OneWireDiscoveryPort);
        }

        /// <summary>
        /// Retrieves free port excluding for <see cref="Program"/>, keeping the operation consistent with the state and invariants of the surrounding program workflow.
        /// </summary>
        /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
        /// <param name="excludedPorts">Excluded ports value supplied to the program operation and used when producing its result.</param>
        /// <returns>The int produced by the operation.</returns>
        private static int GetFreePortExcluding(ILogger logger, params int[] excludedPorts)
        {
            var excluded = excludedPorts.ToHashSet();
            for (var attempt = 0; attempt < 12; attempt++)
            {
                var candidate = GetFreePort(logger);
                if (candidate > 0 && !excluded.Contains(candidate))
                    return candidate;
            }
            return 0;
        }

    }
}
