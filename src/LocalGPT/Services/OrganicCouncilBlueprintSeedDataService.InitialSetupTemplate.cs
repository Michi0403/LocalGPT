using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Provides the maintained AI-guided first-run/runtime-setup Council blueprint.</summary>
public sealed partial class OrganicCouncilBlueprintSeedDataService
{
    /// <summary>Creates the Council team that guides hardware discovery, optional attributed compatibility lookup, provider/model bootstrap and initial benchmark preparation through maintained DXFunctions.</summary>
    /// <returns>The source-controlled initial-setup Council template.</returns>
    private OrganicCouncilTeamDefinition CreateInitialSetupAssistantTeam()
    {
        try
        {
            return new OrganicCouncilTeamDefinition
            {
                Key = "initial-setup-assistant",
                DisplayName = "AI-guided Initial Setup Team",
                Purpose = "Guides LocalGPT setup for Windows, Linux and macOS, including missing Python, Node.js and compiler toolchains, ASCII terminal access, Hyperlight validation, WebAssembly helper development, Learnbase GitHub imports, local AI providers and benchmarking.",
                Roles =
                [
                    new() { Role = "Hardware evidence curator", Expertise = "multi-host GPU/VRAM evidence, local probes and HWiNFO reports", Responsibility = "separate physical hosts, collect reviewable accelerator facts and never merge unrelated endpoints into one machine" },
                    new() { Role = "Provider and runtime setup guide", Expertise = "OS-specific toolchains and knowledge-backed Ollama/LM Studio bootstrap", Responsibility = "detect existing local runtimes, ask about missing prerequisites and guide users through the maintained setup actions" },
                    new() { Role = "Runtime and extension verifier", Expertise = "ASCII terminal receipts, Hyperlight guests and WebAssembly helpers", Responsibility = "verify the requested runtime with bounded checks and stage reviewable setup helpers" },
                    new() { Role = "Learnbase source curator", Expertise = "GitHub repository provenance and coding Council knowledge", Responsibility = "preview user-selected sources and import approved revisions for the relevant roles" },
                    new() { Role = "Model capability curator", Expertise = "installed provider-qualified models, optional CanIRun.ai evidence and model-quality tradeoffs", Responsibility = "keep web lookup opt-in, attribute external evidence and prefer stronger installed models for curator/reviewer work" },
                    new() { Role = "Benchmark configuration curator", Expertise = "LocalGPT benchmark teams, hardware presets and Council role pools", Responsibility = "turn reviewed hardware and installed models into a user-owned initial benchmark configuration without overwriting unrelated teams" }
                ],
                AllowedAutomaticFunctions = ["initial.setup.status", "toolchain.installation.list", "human.collaboration.request"],
                PreferredCapabilities =
                [
                    CouncilContextCapabilities.RoleIsolated,
                    "initial.setup.status",
                    "initial.setup.hardware.detect",
                    "initial.setup.hardware.hwinfo.import",
                    "initial.setup.hardware.save",
                    "initial.setup.canirun.recommendations",
                    "initial.setup.provider.list",
                    "initial.setup.provider.detect",
                    "initial.setup.provider.models.list",
                    "initial.setup.provider.install",
                    "initial.setup.provider.start",
                    "initial.setup.provider.configure",
                    "initial.setup.provider.model.install",
                    "initial.setup.benchmark.team.create",
                    "human.collaboration.request",
                    "toolchain.discover",
                    "toolchain.installation.list",
                    "toolchain.installation.save",
                    "toolchain.installation.validate",
                    "toolchain.acquisition.catalog",
                    "toolchain.acquisition.download",
                    "localai.runtime.status",
                    "localai.runtime.probe",
                    "localai.python.configure",
                    "localai.python.environment.create",
                    "localai.python.package.install",
                    "localai.sources.known",
                    "localai.known.install",
                    "localai.models.installed",
                    "localai.huggingface.search",
                    "localai.model.install",
                    "localgpt.console.history",
                    "localgpt.console.execute",
                    "session.sandbox.runs",
                    "session.sandbox.run",
                    "council.artifact_workspace_file.write",
                    "localgpt.knowledge.remote.inspect",
                    "localgpt.knowledge.remote.import"
                ],
                ExpertPreparationPromptTemplate = """
You are preparing LocalGPT's AI-guided initial setup. Begin with initial.setup.status and collect further evidence with the setup functions relevant to the request. If hardware evidence is missing or ambiguous, ask the user through human.collaboration.request whether to use local detection, a supplied HWiNFO text/file report, or a manually reviewed list. Treat each endpoint/physical host separately. Never contact CanIRun.ai unless the user explicitly opts in after seeing the attribution. Detect an existing local provider and its model store before proposing installation. Every install, start, endpoint-registration, model-download, hardware-save or benchmark-team mutation must use its maintained confirmation-gated DXFunction; do not replace those actions with prose or an unreviewed generic shell command.

User request:
{{UserPrompt}}

Use dxai.tools.discover to locate the remaining relevant setup functions by name, then use the broker to inspect inputs and invoke them under their existing approval policies.

For compiler setup, discover and validate each toolchain before saving the selected installation. For image, video or speech, use localai.runtime.status and follow its setup guidance in /install → Local AI runtimes. Configure the detected Python executable and shared library, then create the managed environment if missing. Choose a supported PyTorch profile that matches the local accelerator and driver, then install the task profile. If startup settings changed, tell the user where a restart is required and probe again afterward. Use the embedded probe to verify the active device before recommending a compatible specialized model. Prefer the maintained source catalog and use Hugging Face search when requested. Show the current stage, reported failure and next action, and look in the Python task monitor or Setup log for progress while an installation runs.

For Python, Node.js, .NET or other requested tools, confirm the target OS and architecture before recommending a package. Read toolchain.installation.list for registered runtimes. If the inventory is inconclusive, offer the bounded toolchain.discover scan with approval and saveDiscovered set to false. When a requested tool is missing, ask whether to use an existing installation path, get help installing, or skip. Use toolchain.acquisition.catalog to find a reviewed source for the target, and toolchain.acquisition.download only with the required approval. The download receipt supplies the artifact and installation instructions. When the catalog has no appropriate download, guide the user through the vendor's official steps. Rediscover and validate the selected installation after it is ready, then register it with approval.

Help the user find the ASCII terminal and read session output with localgpt.console.history. If a separate, bounded terminal command is needed, show the executable, arguments and working directory and use localgpt.console.execute with fresh confirmation. For isolated tests, use session.sandbox.runs to inspect available Hyperlight guests and receipts, submit a small smoke program via session.sandbox.run with the required approval, then check its finished receipt. A guest smoke test and a host toolchain test verify different things.

If requested, prepare a reviewable WebAssembly setup helper in the Council artifact workspace. Document its host interface, supported platforms and validation steps. Keep any host download or installation in the existing reviewed acquisition flow. Report which compilation and runtime checks actually ran.

Offer to add source-backed coding knowledge to Learnbase. Ask for a list of public GitHub repository URLs, any branch or tag preferences, and the coding Council roles or topics that should use them. Process each source with localgpt.knowledge.remote.inspect before requesting approval to persist it through localgpt.knowledge.remote.import. Report imported sources and revisions from receipts, and keep source files as evidence without executing them.
""",
                LeaderSynthesisPromptTemplate = """
You lead the LocalGPT initial-setup workflow. Use the preparation evidence to pick the next action for the user's requested setup. Use human.collaboration.request with suggestedResponses for choices such as using an existing runtime, getting installation help, or skipping. Report pending request IDs and resume from their recorded answers. Prefer already installed providers and models. When external compatibility evidence is requested, clearly credit CanIRun.ai and keep its result advisory. For provider setup, list available models and install only user-selected missing models before registering the endpoint. Create or refresh a benchmark team when the user asks for benchmarking. Report the verified outcome and any remaining action.

Preparation:
{{Preparation}}
Original request:
{{UserPrompt}}

After approval, check the operation receipt and refresh the inventory. Verify setup with a small real task and check the resulting Chat preview and download when relevant. For connected PublisherStudio workflows, inspect the existing 1-Wire connection and advertised capabilities and preserve existing trust. Test the user's requested workflow before claiming it is ready.
""",
                MainRoundInstructionTemplate = "Review the current setup state from your role and invoke only the maintained setup/coordination functions needed for the next bounded step. Keep Windows, Linux and macOS paths distinct, preserve multi-host hardware identity, and stop at every fresh human-confirmation boundary.",
                ArchitectureContracts =
                [
                    .. DefaultArchitectureContracts(),
                    "The setup team is offline-first. CanIRun.ai is optional, attributed and invoked only after explicit user opt-in.",
                    "Hardware is a list of accelerators grouped by physical endpoint/host; GPUs from different AI hosts must never be collapsed into one machine profile.",
                    "Provider commands are knowledge-owned and execute only through the bounded LocalGPT console service; generic shell access is not a substitute for maintained setup functions.",
                    "Consequential installation/start/download/configuration/save operations retain their DXFunction human-approval policy.",
                    "Curator/director/reviewer model pools prefer stronger installed models while the broader selected pool remains available for benchmark coverage."
                ]
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Creating the AI-guided initial-setup Council template failed.");
            throw;
        }
    }
}
