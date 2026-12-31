using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

public sealed partial class ProjectMaintenanceService
{
    /// <summary>Check the local registered repository without running arguments from a peer or changing branches.</summary>
    /// <param name="root">Selected, assessed local build directory.</param>
    /// <param name="git">Local Git executable inspected in Toolchains.</param>
    /// <param name="expected">Checkout and test requirements reviewed by the operator.</param>
    /// <param name="token">Cancels Git inspection before continuing the build.</param>
    /// <returns>Completion only for a clean, matching Git root.</returns>
    private async Task CheckPeerCheckoutAsync(string root, string git, ComputerBuildBrief expected, CancellationToken token)
    {
        try
        {
            if (!Directory.Exists(root) || (!Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git"))) ||
                !Path.IsPathFullyQualified(git) || !string.Equals(Path.GetFileName(git), platform.GetNativeExecutableName("git"), StringComparison.OrdinalIgnoreCase) ||
                !platform.IsExecutableFile(git) || IsPathInside(root, git) ||
                new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR" }.Any(name => Environment.GetEnvironmentVariable(name) != null))
                throw new InvalidOperationException("Select the Git repository root and verify the external Git executable in Toolchains.");
            var result = await RunProcessAsync(git,
                "--no-optional-locks -c core.fsmonitor=false status --porcelain=v2 --branch --no-ahead-behind --untracked-files=normal --ignore-submodules=none",
                root, null, 30, token).ConfigureAwait(false);
            var limit = Math.Max(1, runtimePolicy.GetInt("ProjectMaintenanceMaximumCapturedCharacters"));
            if (result.ExitCode != 0 || result.Output.Length >= limit || !MatchesPeerCheckout(result.Output, expected))
                throw new InvalidOperationException("The selected Git checkout must be clean and match the requested branch and full commit.");
        }
        catch (InvalidOperationException)
        {
            logger.LogWarning("Peer verification stopped because the local checkout could not be confirmed.");
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Git inspection for a build request failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Match complete Git porcelain headers and reject file changes, detached heads and incomplete reports.</summary>
    /// <param name="output">Bounded local Git status output, never included in the response.</param>
    /// <param name="expected">Exact reviewed coordinates.</param>
    /// <returns>True only for a single matching branch and object ID with no file records.</returns>
    internal bool MatchesPeerCheckout(string output, ComputerBuildBrief expected)
    {
        try
        {
            var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            return expected.Valid &&
                lines.Count(line => line.StartsWith("# branch.oid ", StringComparison.Ordinal)) == 1 &&
                lines.Count(line => line.StartsWith("# branch.head ", StringComparison.Ordinal)) == 1 &&
                lines.Contains("# branch.oid " + expected.Commit.ToLowerInvariant(), StringComparer.Ordinal) &&
                lines.Contains("# branch.head " + expected.Branch, StringComparer.Ordinal) &&
                lines.All(line => line.StartsWith("# branch.", StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot compare local Git metadata ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
