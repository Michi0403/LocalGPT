namespace LocalGPT.BusinessObjects;

/// <summary>Public issuer download shared by the LAN host and the independently shipped WebAssembly client.</summary>
public static class LanCertificateDownload
{
    /// <summary>Fixed path on the selected host, without a grant, invitation or file name supplied by the caller.</summary>
    public const string Path = "/api/network/certificates/lan.cer";

    /// <summary>DER certificate media type recognized by native certificate installers.</summary>
    public const string MediaType = "application/x-x509-ca-cert";

    /// <summary>Maximum public file size accepted by the host and the browser fingerprint checker.</summary>
    public const int MaximumBytes = 16_384;
}
