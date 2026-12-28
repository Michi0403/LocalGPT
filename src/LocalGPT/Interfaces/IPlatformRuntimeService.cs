using LocalGPT.BusinessObjects;

namespace LocalGPT.Interfaces;

/// <summary>
/// Provides operating-system-specific filesystem and platform identity behavior behind one injected boundary.
/// Application services use this contract instead of branching on the host operating system directly.
/// </summary>
public interface IPlatformRuntimeService
{
    /// <summary>
    /// Gets the toolchain platform value that forms part of the platform runtime state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The toolchain platform value exposed by <see cref="IPlatformRuntimeService"/>.</value>
    ToolchainPlatformKind ToolchainPlatform { get; }

    /// <summary>Gets the stable provider-bootstrap platform token: windows, linux, macos, or other.</summary>
    /// <value>The provider bootstrap token value exposed by <see cref="IPlatformRuntimeService"/>.</value>
    string ProviderBootstrapToken { get; }

    /// <summary>Checks native architecture before starting a Python interpreter or loading its shared library on Apple silicon.</summary>
    /// <param name="path">Absolute interpreter or shared library path.</param>
    /// <returns>Whether the host can use this Python binary without Intel translation.</returns>
    bool IsCompatiblePythonBinary(string path);

    /// <summary>Checks whether the host OS version and architecture support a PyTorch accelerator profile.</summary>
    /// <param name="backend">The accelerator backend key.</param>
    /// <returns>Whether a compatible platform wheel can be offered on this host.</returns>
    bool SupportsPyTorchBackend(string backend);

    /// <summary>Returns the host-native filename for an executable without invoking any shell or host interpreter.</summary>
    /// <param name="baseName">Executable base name without a platform extension.</param>
    /// <returns>The executable filename for the host platform.</returns>
    string GetNativeExecutableName(string baseName);

    /// <summary>Checks an existing tool file for executable permissions without launching it.</summary>
    /// <param name="path">Absolute candidate path.</param>
    /// <returns>Whether a native executable or launcher is present.</returns>
    bool IsExecutableFile(string path);

    /// <summary>Opens a new, owner-only file without replacing an existing entry.</summary>
    /// <param name="path">Trusted private temporary path.</param>
    /// <param name="executable">Whether the owner also needs execute permission.</param>
    /// <returns>A stream owned by the caller.</returns>
    FileStream CreatePrivateFile(string path, bool executable);

    /// <summary>Gets the comparer that matches the host filesystem's path semantics.</summary>
    /// <value>The path comparer value exposed by <see cref="IPlatformRuntimeService"/>.</value>
    StringComparer PathComparer { get; }

    /// <summary>Gets the comparison that matches the host filesystem's path semantics.</summary>
    /// <value>The path comparison value exposed by <see cref="IPlatformRuntimeService"/>.</value>
    StringComparison PathComparison { get; }

    /// <summary>Normalizes a path to one absolute path without a redundant trailing separator.</summary>
    /// <param name="path">Path value supplied to the platform runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    string NormalizeAbsolutePath(string path);

    /// <summary>Returns whether two filesystem paths identify the same path under host path semantics.</summary>
    /// <param name="left">Left value supplied to the platform runtime operation and used when producing its result.</param>
    /// <param name="right">Right value supplied to the platform runtime operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    bool PathsEqual(string left, string right);

    /// <summary>Returns whether the candidate is the root itself or a descendant of that root.</summary>
    /// <param name="root">Root value supplied to the platform runtime operation and used when producing its result.</param>
    /// <param name="candidate">Candidate value supplied to the platform runtime operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    bool IsSameOrDescendantPath(string root, string candidate);

    /// <summary>Prepares a configured executable and argument string for native process startup using host shell rules when the executable is a platform wrapper.</summary>
    /// <param name="executablePath">Configured executable or wrapper path.</param>
    /// <param name="arguments">Reviewed argument string to pass to the executable.</param>
    /// <returns>The host executable path and argument string to supply to <see cref="System.Diagnostics.ProcessStartInfo"/>.</returns>
    (string ExecutablePath, string Arguments) PrepareToolchainProcessInvocation(string executablePath, string arguments);

    /// <summary>Returns whether a workspace root is too broad or is a protected host/user location.</summary>
    /// <param name="path">Path value supplied to the platform runtime operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    bool IsProtectedWorkspaceRoot(string path);
}
