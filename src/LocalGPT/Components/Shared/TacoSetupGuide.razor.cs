using LocalGPT.BusinessObjects;
using LocalGPT.Learning;
using Microsoft.AspNetCore.Components;

namespace LocalGPT.Components.Shared;

/// <summary>Provides model-independent onboarding with an optional, local-only storage and pairing check.</summary>
public partial class TacoSetupGuide
{
    /// <summary>Whether the initial page request came from loopback.</summary>
    [Parameter] public bool LocalConnection { get; set; }
    private bool Local => LocalConnection && new Uri(Navigation.BaseUri).IsLoopback;
    private enum Topic { Providers, Teams, Knowledge, Storage, Mcp, Practice }
    private Topic topic;
    private string provider = "Ollama";
    private int workflow;
    private string? pairingStatus;
    private string? diskStatus;
    private const decimal GiB = 1073741824m;
    private decimal freeGiB;
    private decimal reserveGiB = 10m;
    private decimal otherGiB = 4m;
    private decimal Budget => Math.Max(0, freeGiB - reserveGiB);
    private string? drive;
    private bool removable;
    private bool usbStick;
    private sealed record Volume(string Root, decimal Free, bool Removable);
    private readonly List<Volume> volumes = [];
    private readonly BrowserHelperModel[] choices = BrowserHelperModelCatalog.Models
        .GroupBy(file => file.Name).Select(group => group.MinBy(file => file.Bytes)!)
        .OrderBy(file => file.Bytes).ToArray();

    private string T(string key, string fallback)
    {
        try
        {
            return Localization.Get($"Companion.Plan.{key}", fallback: fallback);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoSetupGuide.T failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private string Title(Topic item)
    {
        try
        {
            return item switch
    {
        Topic.Providers => T("Providers", "Providers"),
        Topic.Teams => T("Teams", "Teams"),
        Topic.Knowledge => T("Knowledge", "Knowledge"),
        Topic.Storage => T("Storage", "Models & storage"),
        Topic.Mcp => "MCP",
        _ => T("Practice", "Training")
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoSetupGuide.Title failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string[] Options => topic == Topic.Providers ? ["Ollama", "LM Studio", "llama.cpp"] :
        [T("Code", "Software"), T("Research", "Research"), T("Writing", "Writing")];

    private string Selected => topic switch
    {
        Topic.Providers => provider,
        Topic.Teams => Options[workflow],
        _ => Title(topic)
    };

    private void SelectOption(int index)
    {
        try
        {
            if (topic == Topic.Providers) provider = Options[index];
            else workflow = index;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoSetupGuide.SelectOption failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private (string Path, string Text) Destination => topic switch
    {
        Topic.Providers => ("/install#providers", T("Connect", "Set up a provider")),
        Topic.Teams => ("/council-teams", T("Edit", "Build a team")),
        Topic.Knowledge => ("/database", T("Seed", "Open Council Knowledge")),
        Topic.Storage => ("/install?modelCatalog=true", T("Find", "Find a model for your device")),
        Topic.Mcp => ("/install#mcp-clients", T("Pair", "Review MCP clients")),
        _ => ("/install?training=true", T("Train", "Explore training packs"))
    };

    private string[] Steps => topic switch
    {
        Topic.Providers => [
            T("Offline", "These steps work before you install anything. For optional on-device AI, open Optional local AI helper and load a small browser GGUF."),
            provider switch
            {
                "Ollama" => T("Ollama", "In AI providers, follow the Ollama setup link. Start Ollama and pull one small chat model. Its usual local address is http://127.0.0.1:11434."),
                "LM Studio" => T("Studio", "In LM Studio, download and load a chat GGUF. Start the local server. Choose an OpenAI-compatible provider and use its displayed address, usually http://127.0.0.1:1234/v1."),
                _ => T("Llama", "Load a chat GGUF with llama-server on loopback. Add its OpenAI-compatible URL ending in /v1 under AI providers. Use the port shown by your server.")
            },
            T("Test", "Test the connection, refresh models and try one short question in Chat. Use the host and model that answered when you build a team.")
        ],
        Topic.Teams => [
            T("Start", "In Council Teams, create a team and name its goal. Start with two roles and one round each. Bind each to a reachable provider model. Start with tools off."),
            workflow switch
            {
                0 => T("CodePlan", "Developer prompt — Propose the smallest change that meets the acceptance criteria. List the tests. Reviewer prompt — Find a failing edge case and give a reproducible check."),
                1 => T("ResearchPlan", "Researcher prompt — Summarize each supplied source with citations. Reviewer prompt — Check each claim against its source and flag gaps."),
                _ => T("WritingPlan", "Author prompt — Draft a short answer for the requested audience. Editor prompt — Check the facts against the brief and return the edited version.")
            },
            T("Review", "Let the second role see the first round and give the final answer. Review and save the team, then try it in a new chat. A browser adviser can suggest changes without receiving tool access.")
        ],
        Topic.Knowledge => [
            T("StartKnowledge", "Open Council Knowledge and add one reviewed fact for a project. Give it a searchable title and identify its source."),
            T("Example", "Example — Title: Demo build. Source: reviewed README, revision 3. Fact: use the Debug profile. Scope: the demo only. Replace these examples with your own facts."),
            T("CheckKnowledge", "Leave out credentials and personal information. Save, ask a test question in the intended project and check the source before adding more.")
        ],
        Topic.Storage => [
            T("Drive", "Choose a drive or enter free space. Prefer a local SSD. USB sticks can disconnect or slow down even when rated fast. The choice is yours."),
            T("Disk", "This estimates GGUF files on disk. Allow extra room for temporary copies and updates. Browser storage has a separate quota. RAM and VRAM determine what can run together."),
            T("Advisory", "The estimate does not change any paths or start downloads. Review the destination in your chosen provider before downloading.")
        ],
        Topic.Mcp => [
            T("Saved", "On the host, check saved MCP pairings without contacting servers. To add one, open MCP clients, inspect the endpoint and choose only the tools you trust."),
            T("Restrict", "In Council Teams, choose Selected servers only. Limit access by role and model. Chat configuration can narrow it again."),
            T("Approve", "Review each proposed call in Approvals & team. Taco can guide you but cannot grant permissions or call remote tools.")
        ],
        _ => [
            T("Learn", "For immediate help, add a reviewed fact to Council Knowledge. This leaves model weights unchanged."),
            T("Pack", "Open training packs and review the Taco help examples. Use a compatible local training runtime and keep separate questions for evaluation."),
            T("Evaluate", "Compare answers against the original model before use. To try your own model in Taco, export a compatible small GGUF and load it in Optional local AI helper.")
        ]
    };

    private BrowserHelperModel[] FittingModels()
    {
        try
        {
            var remaining = Budget * GiB;
            return choices.TakeWhile(file => (remaining -= file.Bytes) >= 0).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoSetupGuide.FittingModels failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void UseManualSpace(decimal value)
    {
        try
        {
            freeGiB = value;
            drive = null;
            removable = false;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoSetupGuide.UseManualSpace failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void SelectDrive(Volume volume)
    {
        try
        {
            drive = volume.Root;
            freeGiB = volume.Free;
            removable = volume.Removable;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("TacoSetupGuide.SelectDrive failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void CheckPairings()
    {
        if (!Local) return;
        try
        {
            var pairs = Clients.Pairs();
            var active = pairs.Where(pair => !Clients.IsPaused(pair)).ToArray();
            pairingStatus = $"{T("Servers", "Unpaused pairings")} · {active.Length}/{pairs.Length} · " +
                $"{T("Tools", "Saved tools")} · {active.Sum(pair => pair.Tools.Length)}. " +
                T("NoCall", "No connection was tested. Team and chat permissions still apply.");
        }
        catch (Exception error)
        {
            Logger.LogWarning("Cannot read saved MCP counts ({ErrorType}).", error.GetType().Name);
            pairingStatus = T("PairFailure", "Open MCP clients to check the saved pairings.");
        }
    }

    private void CheckDrives()
    {
        if (!Local) return;
        volumes.Clear();
        if (drive is not null) UseManualSpace(0);
        try
        {
            foreach (var disk in DriveInfo.GetDrives())
            {
                try
                {
                    if (PlatformRuntime.ToolchainPlatform != ToolchainPlatformKind.Windows && disk.Name != "/" &&
                        !new[] { "/Volumes/", "/media/", "/mnt/", "/run/media/" }.Any(root => CouncilText.StartsWithText(disk.Name, root, StringComparison.Ordinal))) continue;
                    var type = disk.DriveType;
                    if (type is not (DriveType.Fixed or DriveType.Removable) || !disk.IsReady) continue;
                    volumes.Add(new(disk.Name, decimal.Floor(disk.AvailableFreeSpace * 100m / GiB) / 100m, type == DriveType.Removable));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Logger.LogDebug("Skipping unavailable drive ({ErrorType}).", error.GetType().Name);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Logger.LogWarning("Cannot inspect drives ({ErrorType}).", error.GetType().Name);
        }
        diskStatus = volumes.Count == 0 ? T("NoDrive", "Enter free space manually.") :
            T("ChooseDrive", "Select one drive. Check again to refresh free space. A fixed drive may still use USB.");
    }
}
