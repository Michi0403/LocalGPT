using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Lets a Council compare the current process with earlier maintenance evidence.</summary>
/// <param name="checks">Owns the application lifetime identifier shared by HTTPS and local checks.</param>
/// <param name="logger">Records failures without prompt or connection data.</param>
public sealed class OneWireComputerStatusFunction(OneWireComputerCheckService checks,
    ILogger<OneWireComputerStatusFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>Only the current host can be queried by this read-only function.</summary>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        OneWireComputerStatus.Capability, "POST", "/api/dxai/functions/onewire.computer.status/invoke",
        "Report the running LocalGPT version, operating system, OS and process architectures and application instance.",
        "No parameters. Compare the instance before and after a restart and check the version separately.",
        "Local status only. No addresses, installation, external requests or restart.",
        IsReadOnly: true, AvailableToAi: true, RequiresHumanConfirmation: false, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true, Source: "DIHandler",
        ParameterSchemaJson: """{"type":"object","properties":{},"additionalProperties":false}""");

    /// <inheritdoc />
    public Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new ProjectAutomationDxFunctionResults().Success(checks.Local));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Local computer status failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
