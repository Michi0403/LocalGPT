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

/// <summary>Device-specific public trust instructions for desktop pairing and the offline client.</summary>
/// <param name="Device">Platform label shown in the expandable help list.</param>
/// <param name="Steps">Instructions in the order the receiving user needs them.</param>
public sealed record LanTrustInstructions(string Device, IReadOnlyList<string> Steps)
{
    /// <summary>Check the source before installation on any device.</summary>
    public const string Before = "Compare all 64 SHA-256 digits with LocalGPT on the original computer first. A trusted root can affect other apps. If the file differs or your device blocks installation, stop and ask your administrator.";

    /// <summary>Verify the result separately from 1-Wire authentication.</summary>
    public const string After = "Reopen the host’s exact HTTPS address on this device. Once it opens without warnings, request pairing in My LocalGPTs. Enter 1-Wire MFA only on the host. Remove old trust entries after replacement.";

    /// <summary>Supported receiving platforms, in the same order in both applications.</summary>
    public static IReadOnlyList<LanTrustInstructions> Platforms { get; } =
    [
        new("iPhone or iPad",
        [
            "Accept AirDrop from your Mac or open the certificate in Safari. Allow the download and select this iPhone or iPad if prompted. Within eight minutes open Settings → Profile Downloaded or General → VPN & Device Management → Downloaded Profile. Check the LocalGPT LAN certificate in More Details before tapping Install. Enter your passcode only in Settings and review each confirmation.",
            "Go to Settings → General → About → Certificate Trust Settings. Enable full trust only for the LocalGPT LAN root you verified.",
        ]),
        new("Android",
        [
            "Save the .cer to Files. In Settings, search for Install a certificate or go to Security & privacy → More security settings → Encryption & credentials. Choose Install a certificate → CA certificate. Confirm with your device lock and select the file. Menu names vary and some apps ignore user-installed roots.",
        ]),
        new("Windows",
        [
            "Double-click the verified .cer → Install Certificate → Current User. Select Place all certificates in the following store → Browse → Trusted Root Certification Authorities. Choose Next → Finish and confirm only the expected root.",
        ]),
        new("macOS or Linux",
        [
            "On a Mac, import the .cer into your login keychain in Keychain Access. Open that certificate, expand Trust and set Secure Sockets Layer (SSL) to Always Trust. On Linux, import the verified .cer into your browser’s Authorities store or use your distribution’s CA installer.",
        ]),
    ];
}
