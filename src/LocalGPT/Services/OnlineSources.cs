using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

// Public HTTPS only. Connect to the address we checked, without a second DNS lookup.
internal sealed class SourceHttp : IDisposable
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger<SourceHttp> diagnosticLogger;
    private readonly HttpClient client;
    private readonly string[] local;
    private readonly HttpClient peers;

    public SourceHttp(ILogger<SourceHttp> diagnosticLogger, IConfiguration configuration)
    {
        this.diagnosticLogger = diagnosticLogger;
        // Keep private IP traffic out of the public catalog client's pool. Require normal TLS validation.
        peers = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ActivityHeadersPropagator = null,
            ConnectTimeout = TimeSpan.FromSeconds(3), MaxConnectionsPerServer = 2,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2), MaxResponseHeadersLength = 32
        }) { Timeout = Timeout.InfiniteTimeSpan };
        local = configuration.GetSection("McpClients:LocalEndpoints").Get<string[]>() ?? [];
        client = new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectCallback = ConnectAsync,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2), MaxResponseHeadersLength = 32,
            ConnectTimeout = TimeSpan.FromSeconds(10), MaxConnectionsPerServer = 4,
            ActivityHeadersPropagator = null
        }) { Timeout = Timeout.InfiniteTimeSpan };
    }

    internal SourceHttp(ILogger<SourceHttp> diagnosticLogger, HttpMessageHandler fixture) {
        this.diagnosticLogger = diagnosticLogger; local = []; client = new(fixture); peers = client; }

    internal Uri PeerEndpoint(string input)
    {
        try
        {
            if (input is { Length: > 0 and <= 320 } && Uri.TryCreate(input, UriKind.Absolute, out var uri) &&
                uri.Scheme == "https" && uri.HostNameType == UriHostNameType.IPv4 && uri.Port > 0 &&
                uri.AbsolutePath.Length > 1 && uri.AbsoluteUri == input && uri.UserInfo.Length == 0 &&
                !input.Any(c => c <= 32 || c >= 127 || c is '\\' or '#' or '?' or '@' or '%'))
            {
                var bytes = IPAddress.Parse(uri.Host).GetAddressBytes();
                if (bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
                    bytes[0] == 192 && bytes[1] == 168) return uri;
            }
            throw new InvalidDataException("A LocalGPT peer needs an exact private IPv4 HTTPS endpoint.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SourceHttp.PeerEndpoint failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<HttpResponseMessage> SendPeerAsync(HttpRequestMessage request, CancellationToken token)
    {
        try
        {
            _ = PeerEndpoint(request.RequestUri!.OriginalString);
            return peers.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SourceHttp.SendPeerAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Uri Endpoint(string input, bool mcp = false)
    {
        try
        {
            if (input is { Length: > 0 and <= 320 } && Uri.TryCreate(input, UriKind.Absolute, out var uri) &&
                !input.Any(c => c <= 32 || c >= 127 || c is '\\' or '#' or '?' or '@') &&
                uri.UserInfo.Length == 0 && uri.Port > 0 && uri.AbsolutePath.Length > 0 &&
                ((uri.Scheme == "https" && uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.') &&
                  !uri.IsLoopback && !uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)) ||
                 (mcp && uri.Scheme is "http" or "https" && uri.Host == "127.0.0.1" &&
                  local.Contains(uri.AbsoluteUri, StringComparer.Ordinal))))
                return uri;
            throw new InvalidDataException("Use a public HTTPS URL with no credentials, query or fragment.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SourceHttp.Endpoint failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        try
        {
            return client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SourceHttp.SendAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool Public(IPAddress ip)
    {
        try
        {
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            var b = ip.GetAddressBytes();
            if (b.Length == 16)
                return (b[0] & 0xe0) == 0x20 && !(b[0] == 0x20 && (b[1] == 2 ||
                    b[1] == 1 && (b[2] == 0 || b[2] == 13 && b[3] == 184)));
            return b[0] is not (0 or 10 or 127 or >= 224) &&
                !(b[0] == 100 && b[1] is >= 64 and <= 127 || b[0] == 169 && b[1] == 254 ||
                  b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && (b[1] == 168 || b[1] == 0 && b[2] is 0 or 2) ||
                  b[0] == 198 && (b[1] is 18 or 19 || b[1] == 51 && b[2] == 100) || b[0] == 203 && b[1] == 0 && b[2] == 113);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SourceHttp.Public failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        var host = context.DnsEndPoint;
        var addresses = await Dns.GetHostAddressesAsync(host.Host, token);
        if (addresses.Length == 0 || (host.Host != "127.0.0.1" && !addresses.All(Public)))
            throw new HttpRequestException("Public network addresses required.");
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, host.Port, token);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch {
            diagnosticLogger.LogError("SourceHttp.ConnectAsync failed.");
             socket.Dispose(); throw; }
    }

    public void Dispose()
    {
        try
        {
            client.Dispose();
            if (!ReferenceEquals(client, peers)) peers.Dispose();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("SourceHttp.Dispose failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

// Store only explicit subscriptions and paired tools. Catalog and server responses stay transient.
internal sealed class OnlineSources(ILogger<OnlineSources> diagnosticLogger, ILocalGptApplicationPathService paths, IPlatformRuntimeService platform)
{
    internal sealed record Lists(string[] Catalogs, McpPair[] Servers);
    private readonly Lock gate = new();
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, MaxDepth = 8, RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true, PropertyNameCaseInsensitive = false
    };

    internal Lists Read()
    {
        try
        {
            lock (gate)
            {
                var file = Location();
                if (!File.Exists(file)) return new([], []);
                if (new FileInfo(file).Length > 4 * 1024 * 1024) throw new InvalidDataException();
                return JsonSerializer.Deserialize<Lists>(File.ReadAllBytes(file), json)
                    ?? throw new InvalidDataException();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OnlineSources.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Update(Func<Lists, Lists> change)
    {
        try
        {
            lock (gate)
            {
                var data = change(Read());
                var bytes = JsonSerializer.SerializeToUtf8Bytes(data, json);
                if (data.Catalogs.Length > 32 || data.Servers.Length > 32 || bytes.Length > 4 * 1024 * 1024)
                    throw new InvalidOperationException("Source limit exceeded.");
                var file = Location();
                var temp = file + "." + Guid.NewGuid().ToString("N");
                var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
                if (platform.ToolchainPlatform != ToolchainPlatformKind.Windows)
                    options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                var stream = new FileStream(temp, options);
                try
                {
                    using (stream)
                    {
                        stream.Write(bytes);
                        stream.Flush(true);
                    }
                    File.Move(temp, file, overwrite: true);
                }
                catch
                {
                    File.Delete(temp);
                    throw;
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OnlineSources.Update failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Location()
    {
        try
        {
            var root = paths.GetLayout().UserDataRoot;
            var file = Path.Combine(root, "online-sources.json");
            if (File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint) || new FileInfo(file).LinkTarget != null)
                throw new InvalidDataException();
            return file;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("OnlineSources.Location failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
