using LocalGPT.BusinessObjects;

namespace LocalGPT.Interfaces;

/// <summary>Defines the approved operations exposed by managed SSH profiles.</summary>
internal interface IManagedSshService
{
    IReadOnlyList<SshTarget> Targets();
    SshOperationPlan? Prepare(SshOperation operation, string profile, string revision, string? check, string? file, string? sha256);
    Task<object> ExecuteAsync(SshOperationPlan plan, CancellationToken token);
}

internal interface ISshTransport
{
    Task<int?> RunAsync(SshOperationPlan plan, CancellationToken token);
    Task<IStagedSftpSession> OpenAsync(SshProfile target, CancellationToken token);
}

// The remote root belongs to the operator. Every file name is a single portable segment.
internal interface IStagedSftpSession : IDisposable
{
    Task<IReadOnlyList<SftpEntry>> ListAsync(CancellationToken token);
    Task<Stream> OpenReadAsync(string name, CancellationToken token);
    Task<Stream> CreateAsync(string name, CancellationToken token);
    Task CommitAsync(string temporary, string name, CancellationToken token);
    Task DiscardAsync(string temporary, CancellationToken token);
}
