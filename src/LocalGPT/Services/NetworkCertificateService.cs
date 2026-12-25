using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LocalGPT.Services;

/// <summary>Creates operator-requested server identities and verifies private LAN trust files.</summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="protection">Platform-specific permissions applied before writing the host identity.</param>
public sealed class NetworkCertificateService(ILogger<NetworkCertificateService> logger,
    IRuntimeSecretFileProtectionService protection) : INetworkCertificateService
{
    /// <inheritdoc />
    public IReadOnlyList<string> GetLanAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Select(entry => entry.Address)
                .Where(IsPrivateAddress)
                .Distinct()
                .OrderBy(ip => ip.AddressFamily)
                .ThenBy(ip => ip.ToString(), StringComparer.Ordinal).Select(ip => ip.ToString()).ToArray();
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or System.Net.Sockets.SocketException)
        {
            logger.LogWarning("Cannot enumerate addresses for browser pairing ({Type}).", ex.GetType().Name);
            return [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Browser endpoint check failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<LanNameBinding> CheckLanNameAsync(string address, string name, CancellationToken cancellationToken = default)
    {
        try
        {
            var selected = NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses
                    .Where(entry => entry.Address.ToString() == address && IsPrivateAddress(entry.Address))
                    .Select(entry => new LanNameBinding(name.Trim().ToLowerInvariant(), address, adapter.Id, entry.PrefixLength)))
                .ToArray();
            if (selected.Length != 1 || (await ResolveLanNameAsync(selected[0], cancellationToken).ConfigureAwait(false))?.ToString() != address)
                throw new ArgumentException("Use a unique DNS name that resolves to the selected private interface.", nameof(name));
            return selected[0];
        }
        catch (ArgumentException)
        {
            logger.LogWarning("The selected DNS identity could not be verified on this interface.");
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot check the selected network identity ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IPAddress?> ResolveLanNameAsync(LanNameBinding binding, CancellationToken cancellationToken)
    {
        try
        {
            var name = binding.Name;
            if (string.IsNullOrEmpty(name) || name.Length > 253 || !name.Contains('.') || name.EndsWith('.') ||
                name.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) || Uri.CheckHostName(name) != UriHostNameType.Dns ||
                name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '.') ||
                !IPAddress.TryParse(binding.Address, out var anchor) || !IsPrivateAddress(anchor) ||
                binding.PrefixLength < 1 || binding.PrefixLength > anchor.GetAddressBytes().Length * 8) return null;
            var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(item =>
                item.Id == binding.InterfaceId && item.OperationalStatus == OperationalStatus.Up &&
                item.NetworkInterfaceType != NetworkInterfaceType.Loopback);
            if (adapter is null) return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            var answers = await Dns.GetHostAddressesAsync(name, anchor.AddressFamily, timeout.Token).ConfigureAwait(false);
            // DNS may have taken several seconds. Check a fresh interface snapshot before binding.
            var current = NetworkInterface.GetAllNetworkInterfaces()
                .Where(item => item.Id == adapter.Id && item.OperationalStatus == OperationalStatus.Up)
                .SelectMany(item => item.GetIPProperties().UnicastAddresses)
                .Where(entry => entry.PrefixLength == binding.PrefixLength).Select(entry => entry.Address);
            return SelectLanAddress(anchor, binding.PrefixLength, answers, current);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogDebug("Local network name resolution timed out.");
            return null;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or NetworkInformationException or ArgumentException)
        {
            logger.LogDebug("Local network identity unavailable ({Type}).", ex.GetType().Name);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot resolve the LAN interface ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Require one unambiguous private address on the approved adapter and network.</summary>
    /// <param name="anchor">Original private address, including its address family.</param>
    /// <param name="prefixLength">Approved network prefix length.</param>
    /// <param name="answers">DNS or multicast DNS answers for the selected address family.</param>
    /// <param name="current">Current addresses on that adapter with the approved prefix length.</param>
    /// <returns>A single eligible address. Unrelated or stale answers leave the listener paused.</returns>
    internal IPAddress? SelectLanAddress(IPAddress anchor, int prefixLength, IEnumerable<IPAddress> answers, IEnumerable<IPAddress> current)
    {
        try
        {
            // Bonjour can include a loopback alias alongside the real lease on the host itself.
            var matches = answers.Where(address => !IPAddress.IsLoopback(address)).Distinct().Take(2).ToArray();
            return matches.Length == 1 && IsPrivateAddress(matches[0]) && matches[0].AddressFamily == anchor.AddressFamily &&
                prefixLength > 0 && new System.Net.IPNetwork(anchor, prefixLength).Contains(matches[0]) && current.Contains(matches[0])
                ? matches[0] : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("LAN address selection failed ({Type}).", ex.GetType().Name);
            return null;
        }
    }

    /// <inheritdoc />
    public NetworkCertificateCreateRequest PrepareLanRequest(string address, LanNameBinding? binding = null)
    {
        try
        {
            if (!GetLanAddresses().Contains(address)) throw new ArgumentException("Choose a current private address.", nameof(address));
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOCALGPT_NETWORK_CERTIFICATE_PASSWORD")) ||
                !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOCALGPT_NETWORK_CERTIFICATE")))
                throw new InvalidOperationException("The listener uses an external certificate override.");
            return new NetworkCertificateCreateRequest
            {
                CommonName = address,
                SubjectAlternativeNames = binding is null ? address : $"{address};{binding.Name}",
                LanName = binding,
                OutputPath = Path.Combine(LocalGptApplicationDataPaths.ResolveUserPath("certificates"), $"LocalGPT-LAN-{Guid.NewGuid():N}.pfx"),
                Password = RandomNumberGenerator.GetHexString(48),
                ValidityDays = 365,
                IssueForLan = true
            };
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            logger.LogWarning("LAN setup is unavailable for the selected address or certificate override.");
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("LAN certificate setup failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CompanionAddress> GetCompanionAddresses(CompanionListener listener)
    {
        try
        {
            if (!listener.Tls || listener.Port <= 0 || listener.ExpiresUtc is null || listener.ExpiresUtc <= DateTime.UtcNow)
                return [];
            var active = listener.ActiveAddress;
            if (listener.Managed && active is null) return [];
            var any = listener.BindAddress is "*" or "0.0.0.0" or "::";
            IPAddress.TryParse(listener.BindAddress, out var bound);
            var addresses = GetLanAddresses().Select(IPAddress.Parse)
                .Where(ip => any || ip.Equals(active ?? bound))
                .Select(ip => new CompanionAddress(
                    new UriBuilder(Uri.UriSchemeHttps, ip.ToString(), listener.Port).Uri.GetLeftPart(UriPartial.Authority),
                    listener.IpNames.Contains(ip)))
                .OrderByDescending(entry => entry.Covered)
                .ThenBy(entry => entry.Origin, StringComparer.Ordinal).ToList();
            if (active != null && listener.LanName is { } binding && addresses.Count != 0 &&
                listener.DnsNames.Contains(binding.Name, StringComparer.OrdinalIgnoreCase))
            {
                addresses.RemoveAll(entry => !entry.Covered);
                addresses.Insert(0, new CompanionAddress(
                    new UriBuilder(Uri.UriSchemeHttps, binding.Name, listener.Port).Uri.GetLeftPart(UriPartial.Authority), true));
            }
            return addresses;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot check HTTPS addresses ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Apply the same private address ranges to selectable interfaces and certificate recipients.</summary>
    /// <param name="ip">An IPv4 or native IPv6 address.</param>
    /// <returns>True for private IPv4, shared address space and unique local IPv6 addresses.</returns>
    private bool IsPrivateAddress(IPAddress ip)
    {
        try
        {
            return ip.GetAddressBytes() is [10, _, _, _] or [172, >= 16 and <= 31, _, _]
                or [192, 168, _, _] or [100, >= 64 and <= 127, _, _] || ip.IsIPv6UniqueLocal;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot classify a LAN address ({Type}).", ex.GetType().Name);
            return false;
        }
    }

    /// <inheritdoc />
    public NetworkTrustFile? ReadLanDownload(CompanionListener listener, IPAddress? local, int port, IPAddress? peer, string? serverName = null)
    {
        try
        {
            if (local is null || peer is null || port != listener.Port || !listener.Tls || listener.SelfIssued) return null;
            if (local.IsIPv4MappedToIPv6) local = local.MapToIPv4();
            if (peer.IsIPv4MappedToIPv6) peer = peer.MapToIPv4();
            var name = listener.LanName?.Name;
            var named = name != null && string.Equals(name, serverName, StringComparison.OrdinalIgnoreCase) &&
                local.Equals(listener.ActiveAddress) && listener.DnsNames.Contains(name, StringComparer.OrdinalIgnoreCase);
            if (!IsPrivateAddress(peer) || !IsPrivateAddress(local) || (!listener.IpNames.Contains(local) && !named)) return null;
            var origin = new UriBuilder(Uri.UriSchemeHttps, named ? name! : local.ToString(), port).Uri.GetLeftPart(UriPartial.Authority);
            return GetCompanionAddresses(listener).Any(entry => entry.Covered && entry.Origin == origin)
                ? ReadLanTrust(listener) : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Public certificate download unavailable ({Type}).", ex.GetType().Name);
            return null;
        }
    }

    /// <inheritdoc />
    public NetworkTrustFile? ReadLanTrust(CompanionListener listener)
    {
        try
        {
            if (!listener.Tls || listener.SelfIssued || listener.ServerDer is null) return null;
            using var server = X509CertificateLoader.LoadCertificate(listener.ServerDer);
            var file = new FileInfo(TrustPath(server));
            if (!file.Exists || file.LinkTarget != null || file.Length is < 1 or > LanCertificateDownload.MaximumBytes) return null;
            using var issuer = X509CertificateLoader.LoadCertificateFromFile(file.FullName);
            return VerifyLanTrust(server, issuer);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("LAN trust file is unavailable ({Type}).", ex.GetType().Name);
            return null;
        }
    }

    /// <summary>Locate the public file by server fingerprint under the configured profile only.</summary>
    /// <param name="server">The issued TLS certificate.</param>
    /// <returns>Path independent of certificate subjects or request paths.</returns>
    private string TrustPath(X509Certificate2 server)
    {
        try
        {
            return Path.Combine(LocalGptApplicationDataPaths.ResolveUserPath("certificates"),
                $"LocalGPT-{server.GetCertHashString(HashAlgorithmName.SHA256)}.cer");
        }
        catch (Exception ex)
        {
            logger.LogError("LAN trust directory unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Verify a direct server-to-root chain offline without modifying operating system trust.</summary>
    /// <param name="server">Server authentication certificate.</param>
    /// <param name="issuer">Expected one-use local root.</param>
    /// <returns>Only the public issuing certificate and its SHA-256 fingerprint.</returns>
    private NetworkTrustFile VerifyLanTrust(X509Certificate2 server, X509Certificate2 issuer)
    {
        try
        {
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(issuer);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.DisableCertificateDownloads = true;
            chain.ChainPolicy.ApplicationPolicy.Add(MapExtendedKeyUsage(NetworkCertificateExtendedKeyUsage.ServerAuthentication));
            if (!chain.Build(server) || chain.ChainElements.Count != 2 || !chain.ChainElements[1].Certificate.RawData.AsSpan().SequenceEqual(issuer.RawData))
                throw new CryptographicException("The selected trust file does not verify this server certificate.");
            return new(Convert.ToBase64String(issuer.RawData), issuer.GetCertHashString(HashAlgorithmName.SHA256));
        }
        catch (Exception ex)
        {
            logger.LogWarning("LAN certificate chain verification failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Creates default request as part of the network certificate service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The network certificate create request produced by the operation.</returns>
    public NetworkCertificateCreateRequest CreateDefaultRequest()
    {
        try
        {
            var directory = LocalGptApplicationDataPaths.ResolveUserPath("certificates");
            var sans = new List<string> { Environment.MachineName, "localhost", "127.0.0.1" };
            try
            {
                sans.AddRange(Dns.GetHostAddresses(Dns.GetHostName())
                    .Where(address => !IPAddress.IsLoopback(address))
                    .Select(address => address.ToString()));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not enumerate local interface addresses for certificate defaults.");
            }

            return new NetworkCertificateCreateRequest
            {
                CommonName = Environment.MachineName,
                SubjectAlternativeNames = string.Join("; ", sans.Distinct(StringComparer.OrdinalIgnoreCase)),
                OutputPath = Path.Combine(directory, "localgpt-network.pfx")
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not create network certificate defaults.");
            throw;
        }
    }

    /// <summary>Validates the local PFX path selected for either HTTPS listener, without opening or importing the certificate.</summary>
    /// <param name="path">User-selected certificate path.</param>
    /// <returns>True if the file exists and has the .pfx extension.</returns>
    public bool IsExistingPfxFile(string? path)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(path)
                && string.Equals(Path.GetExtension(path), ".pfx", StringComparison.OrdinalIgnoreCase)
                && File.Exists(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            logger.LogDebug(ex, "Rejected invalid local PFX certificate path.");
            return false;
        }
    }

    /// <summary>
    /// Performs create as part of the network certificate service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The network certificate create result produced by the operation.</returns>
    public async Task<NetworkCertificateCreateResult> CreateAsync(NetworkCertificateCreateRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(request.CommonName)) throw new ArgumentException("A certificate common name is required.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.OutputPath)) throw new ArgumentException("A PFX output path is required.", nameof(request));
            if (request.ValidityDays is < 1 or > 3650) throw new ArgumentOutOfRangeException(nameof(request), "Certificate validity must be between 1 and 3650 days.");
            var binding = request.LanName;
            if (binding != null && (!request.IssueForLan || binding.Address != request.CommonName ||
                (await ResolveLanNameAsync(binding, cancellationToken).ConfigureAwait(false))?.ToString() != request.CommonName))
                throw new ArgumentException("The selected network name no longer matches this interface.", nameof(request));
            if (request.IssueForLan && (request.IsCertificateAuthority || request.InstallToStore ||
                !request.RequireServerAuthentication || request.Password.Length < 32 || request.ValidityDays > 365 ||
                !GetLanAddresses().Contains(request.CommonName) || request.SubjectAlternativeNames != (binding is null ? request.CommonName : $"{request.CommonName};{binding.Name}") ||
                request.ExtendedKeyUsages is null || !request.ExtendedKeyUsages.SequenceEqual([NetworkCertificateExtendedKeyUsage.ServerAuthentication])))
                throw new ArgumentException("Select a current private address and create a fresh LAN certificate.", nameof(request));

            var outputPath = Environment.ExpandEnvironmentVariables(request.OutputPath.Trim());
            if (!Path.IsPathRooted(outputPath)) outputPath = Path.GetFullPath(outputPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

            if (!Enum.IsDefined(request.KeySize) || !Enum.IsDefined(request.Hash))
                throw new ArgumentException("Select a supported RSA key size and hash algorithm.", nameof(request));
            var selectedKeyUsages = (request.KeyUsages ?? []).Distinct().ToArray();
            if (selectedKeyUsages.Length == 0 || selectedKeyUsages.Contains(X509KeyUsageFlags.None) ||
                selectedKeyUsages.Any(value => !Enum.IsDefined(value)))
                throw new ArgumentException("Select at least one individual X.509 key-usage flag.", nameof(request));
            var keyUsage = selectedKeyUsages.Aggregate(X509KeyUsageFlags.None, (flags, value) => flags | value);
            if ((keyUsage & (X509KeyUsageFlags.EncipherOnly | X509KeyUsageFlags.DecipherOnly)) != 0 &&
                (keyUsage & X509KeyUsageFlags.KeyAgreement) == 0)
                throw new ArgumentException("EncipherOnly/DecipherOnly require KeyAgreement.", nameof(request));
            if (request.IsCertificateAuthority != ((keyUsage & X509KeyUsageFlags.KeyCertSign) != 0))
                throw new ArgumentException("CA certificates require KeyCertSign; end-entity certificates must not have KeyCertSign.", nameof(request));
            if (!request.IsCertificateAuthority && (keyUsage & X509KeyUsageFlags.CrlSign) != 0)
                throw new ArgumentException("CRL signing requires the Certificate Authority option.", nameof(request));
            var selectedRoles = (request.ExtendedKeyUsages ?? []).Distinct().ToArray();
            if (selectedRoles.Any(role => !Enum.IsDefined(role)))
                throw new ArgumentException("Unknown extended-key-usage role.", nameof(request));
            if (!request.IsCertificateAuthority && selectedRoles.Length == 0)
                throw new ArgumentException("An end-entity certificate requires at least one extended-key-usage role.", nameof(request));
            if (request.IsCertificateAuthority && selectedRoles.Length > 0)
                throw new ArgumentException("Certificate Authority certificates cannot contain end-entity extended-key-usage roles.", nameof(request));
            if (request.RequireServerAuthentication &&
                (request.IsCertificateAuthority ||
                 !selectedRoles.Contains(NetworkCertificateExtendedKeyUsage.ServerAuthentication) ||
                 (keyUsage & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment)) == 0))
                throw new ArgumentException("TLS server certificates require Server Authentication EKU and a signing/encipherment key usage.", nameof(request));

            var hash = request.Hash switch
            {
                NetworkCertificateHash.Sha256 => HashAlgorithmName.SHA256,
                NetworkCertificateHash.Sha384 => HashAlgorithmName.SHA384,
                NetworkCertificateHash.Sha512 => HashAlgorithmName.SHA512,
                _ => throw new ArgumentOutOfRangeException(nameof(request), "Unsupported hash algorithm.")
            };

            using var rsa = RSA.Create((int)request.KeySize);
            var certificateRequest = new CertificateRequest(
                $"CN={EscapeDistinguishedNameValue(request.CommonName.Trim())}",
                rsa,
                hash,
                RSASignaturePadding.Pkcs1);
            certificateRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(
                request.IsCertificateAuthority, request.IsCertificateAuthority, 0, true));
            certificateRequest.CertificateExtensions.Add(new X509KeyUsageExtension(keyUsage, true));
            if (selectedRoles.Length > 0)
            {
                var extendedKeyUsages = new OidCollection();
                foreach (var role in selectedRoles)
                    extendedKeyUsages.Add(MapExtendedKeyUsage(role));
                certificateRequest.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(extendedKeyUsages, false));
            }

            var sanBuilder = new SubjectAlternativeNameBuilder();
            var sanValues = ParseSubjectAlternativeNames(request.SubjectAlternativeNames, request.CommonName);
            foreach (var value in sanValues)
            {
                if (IPAddress.TryParse(value, out var address)) sanBuilder.AddIpAddress(address);
                else sanBuilder.AddDnsName(value);
            }
            certificateRequest.CertificateExtensions.Add(sanBuilder.Build());

            var notBefore = DateTimeOffset.UtcNow.AddMinutes(-5);
            var notAfter = notBefore.AddDays(request.ValidityDays);
            NetworkTrustFile? publicTrust = null;
            using var certificate = request.IssueForLan
                ? IssueLanServer(certificateRequest, rsa, notBefore, notAfter, out publicTrust)
                : certificateRequest.CreateSelfSigned(notBefore, notAfter);
            // Fail before touching the previous PFX if the new certificate cannot serve HTTPS.
            // Kestrel requires the real Server Authentication OID, not a similar-looking OID.
            var serverAuthenticationOid = "1.3.6.1.5.5.7.3.1";
            if (request.RequireServerAuthentication && (!certificate.HasPrivateKey ||
                !certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>()
                    .Any(extension => extension.EnhancedKeyUsages.Cast<Oid>()
                        .Any(usage => string.Equals(usage.Value, serverAuthenticationOid, StringComparison.Ordinal)))))
            {
                throw new InvalidOperationException("Generated network certificate is not valid for TLS Server Authentication.");
            }
            var pfx = certificate.Export(X509ContentType.Pfx, request.Password ?? string.Empty);
            try
            {
                if (publicTrust != null)
                {
                    await SaveLanFilesAsync(outputPath, pfx, TrustPath(certificate), publicTrust, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    var temporaryPath = outputPath + ".tmp";
                    await File.WriteAllBytesAsync(temporaryPath, pfx, cancellationToken).ConfigureAwait(false);
                    File.Move(temporaryPath, outputPath, true);
                }
            }
            finally { CryptographicOperations.ZeroMemory(pfx); }

            var storeDescription = "not installed in a certificate store";
            if (request.InstallToStore)
            {
                using var store = new X509Store(request.StoreName, request.StoreLocation);
                store.Open(OpenFlags.ReadWrite);
                store.Add(certificate);
                storeDescription = $"{request.StoreLocation}/{request.StoreName}";
            }

            logger.LogInformation(
                "Created LocalGPT network certificate {Thumbprint} at {CertificatePath}; store={StoreDescription}.",
                certificate.Thumbprint, outputPath, storeDescription);
            return new NetworkCertificateCreateResult(
                outputPath,
                certificate.Thumbprint,
                notBefore,
                notAfter,
                sanValues,
                storeDescription) { PublicTrust = publicTrust };
        }
        catch (OperationCanceledException) { throw; }
        catch (ArgumentException ex)
        {
            logger.LogWarning("Certificate request rejected ({Type}).", ex.GetType().Name);
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError("Could not create the LocalGPT network endpoint certificate ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Sign exactly one server certificate, then dispose the issuer key without exporting it.</summary>
    /// <param name="request">Prepared server certificate with an explicit IP subject alternative name.</param>
    /// <param name="serverKey">Private key for the host only.</param>
    /// <param name="start">Start of server validity in UTC.</param>
    /// <param name="end">End of server validity in UTC.</param>
    /// <param name="trust">Verified public client trust material.</param>
    /// <returns>Server certificate with its own private key for Kestrel.</returns>
    private X509Certificate2 IssueLanServer(CertificateRequest request, RSA serverKey, DateTimeOffset start, DateTimeOffset end,
        out NetworkTrustFile trust)
    {
        try
        {
            using var key = RSA.Create(3072);
            var root = new CertificateRequest($"CN=LocalGPT LAN {RandomNumberGenerator.GetHexString(12)}",
                key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            root.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            root.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            root.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(root.PublicKey, false));
            using var issuer = root.CreateSelfSigned(start.AddMinutes(-1), end.AddDays(1));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, true, false));
            using var leaf = request.Create(issuer, start, end, RandomNumberGenerator.GetBytes(16));
            trust = VerifyLanTrust(leaf, issuer);
            return leaf.CopyWithPrivateKey(serverKey);
        }
        catch (Exception ex)
        {
            logger.LogError("LAN certificate issuance failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Create both files exclusively. Only files created by this invocation can be removed on failure.</summary>
    /// <param name="path">Fresh host PFX path under the local certificate directory.</param>
    /// <param name="pfx">Password-protected server identity.</param>
    /// <param name="publicPath">Public client certificate path.</param>
    /// <param name="trust">Verified public certificate.</param>
    /// <param name="token">Cancels both writes before a draft is offered for saving.</param>
    /// <returns>Completion of both writes.</returns>
    private async Task SaveLanFilesAsync(string path, byte[] pfx, string publicPath, NetworkTrustFile trust, CancellationToken token)
    {
        var hostCreated = false;
        var publicCreated = false;
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = FileOptions.Asynchronous };
            await using var host = new FileStream(path, options);
            hostCreated = true;
            protection.RestrictToCurrentUser(path);
            await host.WriteAsync(pfx, token).ConfigureAwait(false);
            await using var client = new FileStream(publicPath, options);
            publicCreated = true;
            await client.WriteAsync(Convert.FromBase64String(trust.DerBase64), token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException) logger.LogError("LAN certificate write failed ({Type}).", ex.GetType().Name);
            try
            {
                if (hostCreated) File.Delete(path);
                if (publicCreated) File.Delete(publicPath);
            }
            catch (Exception cleanup) { logger.LogWarning("Partial LAN file cleanup failed ({Type}).", cleanup.GetType().Name); }
            throw;
        }
    }

    /// <summary>Resolves the standards-defined OID for a selected extended-key-usage role.</summary>
    /// <param name="role">The EKU role selected in the certificate request.</param>
    /// <returns>The exact OID representing the selected EKU role.</returns>
    private Oid MapExtendedKeyUsage(NetworkCertificateExtendedKeyUsage role)
    {
        try
        {
            return role switch
    {
        NetworkCertificateExtendedKeyUsage.ServerAuthentication => new Oid("1.3.6.1.5.5.7.3.1", "TLS Web Server Authentication"),
        NetworkCertificateExtendedKeyUsage.ClientAuthentication => new Oid("1.3.6.1.5.5.7.3.2", "TLS Web Client Authentication"),
        NetworkCertificateExtendedKeyUsage.CodeSigning => new Oid("1.3.6.1.5.5.7.3.3", "Code Signing"),
        NetworkCertificateExtendedKeyUsage.EmailProtection => new Oid("1.3.6.1.5.5.7.3.4", "Email Protection"),
        NetworkCertificateExtendedKeyUsage.IpsecEndSystem => new Oid("1.3.6.1.5.5.7.3.5", "IPsec End System"),
        NetworkCertificateExtendedKeyUsage.IpsecTunnel => new Oid("1.3.6.1.5.5.7.3.6", "IPsec Tunnel"),
        NetworkCertificateExtendedKeyUsage.IpsecUser => new Oid("1.3.6.1.5.5.7.3.7", "IPsec User"),
        NetworkCertificateExtendedKeyUsage.TimeStamping => new Oid("1.3.6.1.5.5.7.3.8", "Time Stamping"),
        NetworkCertificateExtendedKeyUsage.OcspSigning => new Oid("1.3.6.1.5.5.7.3.9", "OCSP Signing"),
        NetworkCertificateExtendedKeyUsage.AnyExtendedKeyUsage => new Oid("2.5.29.37.0", "Any Extended Key Usage"),
        _ => throw new ArgumentOutOfRangeException(nameof(role), "Unsupported certificate role.")
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NetworkCertificateService.MapExtendedKeyUsage failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Parses subject alternative names as part of the network certificate service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="text">Text value supplied to the network certificate operation and used when producing its result.</param>
    /// <param name="commonName">Common name value supplied to the network certificate operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<string> ParseSubjectAlternativeNames(string? text, string commonName)
    {
        try
        {
            var values = (text ?? string.Empty)
                .Split([';', ',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();
            if (!values.Contains(commonName, StringComparer.OrdinalIgnoreCase)) values.Insert(0, commonName);
            return values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not parse certificate subject alternative names.");
            throw;
        }
    }

    /// <summary>
    /// Performs escape distinguished name value as part of the network certificate service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the network certificate operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string EscapeDistinguishedNameValue(string value)
    {
        try
        {
            return value
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace(",", "\\,", StringComparison.Ordinal)
                .Replace("+", "\\+", StringComparison.Ordinal)
                .Replace("\"", "\\\"", StringComparison.Ordinal)
                .Replace("<", "\\<", StringComparison.Ordinal)
                .Replace(">", "\\>", StringComparison.Ordinal)
                .Replace(";", "\\;", StringComparison.Ordinal);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not escape certificate common-name value.");
            throw;
        }
    }
}
