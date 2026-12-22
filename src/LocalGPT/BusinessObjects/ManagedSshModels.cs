namespace LocalGPT.BusinessObjects;

/// <summary>Identifies an operation permitted by a managed SSH profile.</summary>
internal enum SshOperation { Status, ReloadNginx, SelectSite, List, Upload, Download }

internal sealed record SshProfile(string Alias, string Host, int Port, string UserName, string PrivateKeyPath,
    string HostKeySha256, string RemoteRoot, bool AllowUpload, bool AllowDownload, bool AllowReload, bool AllowSiteSelection, long MaxBytes)
{
    internal string Revision => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(this)));

    public override string ToString() => Alias;
}

internal sealed record SshTarget(string Profile, string Revision, bool AllowUpload, bool AllowDownload, bool AllowReload, bool AllowSiteSelection, long MaxBytes);
internal sealed record SshOperationPlan(SshProfile Target, SshOperation Operation, string? Check, string? File, string? Sha256);
internal sealed record SftpEntry(string Name, long Bytes);
internal sealed record SftpReceipt(string Profile, string File, long Bytes, string Sha256);
internal sealed record SshStatus(string Profile, string Check, int? ExitStatus);
