using System.Text;
using System.Text.Json;
using System.Runtime.InteropServices;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Formats saved workspace build arguments without owning compiler selection or inventing build flags.</summary>
public sealed class ProjectBuildArgumentTemplate(ILogger<ProjectBuildArgumentTemplate> diagnosticLogger)
{
    /// <summary>Interpret locally saved opt-ins. Native test builds alone are available by default.</summary>
    /// <param name="workspace">Project-specific workspace selected on this computer.</param>
    /// <returns>Native and cross targets, optional local recipes and an existing shared folder.</returns>
    internal MaintenanceRecipe MeetingPolicy(ProjectWorkspaceRoot workspace)
    {
        try
        {
            var environment = string.IsNullOrWhiteSpace(workspace.EnvironmentVariablesJson) ? new Dictionary<string, string>() :
                JsonSerializer.Deserialize<Dictionary<string, string>>(workspace.EnvironmentVariablesJson) ?? [];
            var runtime = RuntimeInformation.RuntimeIdentifier;
            var native = new MeetingTarget(runtime).Valid ? runtime : string.Empty;
            var targets = (environment.GetValueOrDefault("LOCALGPT_COUNCIL_TARGETS") ?? string.Empty)
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Append(native).Where(t => new MeetingTarget(t).Valid).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            var share = environment.GetValueOrDefault("LOCALGPT_COUNCIL_SHARE");
            if (string.IsNullOrWhiteSpace(share) || !Path.IsPathFullyQualified(share) || !Directory.Exists(share)) share = null;
            var docs = environment.GetValueOrDefault("LOCALGPT_COUNCIL_DOCUMENTATION");
            var release = environment.GetValueOrDefault("LOCALGPT_COUNCIL_RELEASE");
            return new(native, targets, release?.Contains("{runtime}", StringComparison.Ordinal) == true ? release : null,
                share != null && docs?.Contains("{handbook}", StringComparison.Ordinal) == true ? docs : null, share,
                environment.GetValueOrDefault("LOCALGPT_COUNCIL_RELEASE_BRANCH") ?? "main");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diagnosticLogger.LogWarning("Invalid local meeting settings ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Resolve the assigned runtime and optional handbook only in the local operator's selected recipe.</summary>
    /// <param name="workspace">Assessed project-specific workspace.</param>
    /// <param name="work">Typed meeting assignment.</param>
    /// <param name="handbook">Path constructed on this host from the meeting ID.</param>
    /// <returns>The saved compiler template with bounded meeting placeholders expanded.</returns>
    internal string MeetingArguments(ProjectWorkspaceRoot workspace, MaintenanceWork work, string? handbook)
    {
        try
        {
            var policy = MeetingPolicy(workspace);
            var docs = work.Target == "documentation";
            var recipe = docs ? policy.Documentation : work.Mode == "release" ? policy.Release : workspace.BuildArguments;
            if (!work.Valid || string.IsNullOrWhiteSpace(recipe) ||
                !docs && (!policy.Targets.Contains(work.Target) || work.Target != policy.Native && !recipe.Contains("{runtime}", StringComparison.Ordinal)) ||
                (docs || work.HandbookSha256 != null) && (handbook == null || !recipe.Contains("{handbook}", StringComparison.Ordinal)) ||
                !docs && work.Mode == "release" && work.Target.StartsWith("osx-", StringComparison.Ordinal) && !policy.Native.StartsWith("osx-", StringComparison.Ordinal))
                throw new InvalidOperationException("The selected target is not configured in this workspace.");
            return recipe.Replace("{runtime}", work.Target, StringComparison.Ordinal)
                .Replace("\"{handbook}\"", QuoteArgument(handbook ?? string.Empty), StringComparison.Ordinal)
                .Replace("{handbook}", QuoteArgument(handbook ?? string.Empty), StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diagnosticLogger.LogWarning("Meeting recipe unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }
    /// <summary>Expands persisted workspace argument templates for any registered language toolchain.</summary>
    public string Expand(string template, string target, string configuration, string? outputDirectory)
    {
        try
        {
            var targetDirectory = Path.GetDirectoryName(target) ?? string.Empty;
            foreach (var (name, value) in new[]
            {
                ("target", target), ("targetDirectory", targetDirectory),
                ("configuration", string.IsNullOrWhiteSpace(configuration) ? "Debug" : configuration.Trim()),
                ("outputDirectory", outputDirectory ?? string.Empty)
            })
            {
                var placeholder = "{" + name + "}";
                var quoted = QuoteArgument(value);
                template = template.Replace("\"" + placeholder + "\"", quoted, StringComparison.OrdinalIgnoreCase)
                    .Replace(placeholder, quoted, StringComparison.OrdinalIgnoreCase);
            }
            return template;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProjectBuildArgumentTemplate.Expand failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Quotes a single process argument, including trailing backslashes and embedded quotation marks.</summary>
    private string QuoteArgument(string value)
    {
        try
        {
            var result = new StringBuilder("\"");
            var pendingBackslashes = 0;
            foreach (var ch in value)
            {
                if (ch == '\\') { pendingBackslashes++; continue; }
                if (ch == '"')
                {
                    result.Append('\\', pendingBackslashes * 2 + 1).Append('"');
                    pendingBackslashes = 0;
                    continue;
                }
                result.Append('\\', pendingBackslashes).Append(ch);
                pendingBackslashes = 0;
            }
            result.Append('\\', pendingBackslashes * 2).Append('"');
            return result.ToString();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ProjectBuildArgumentTemplate.QuoteArgument failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

}
