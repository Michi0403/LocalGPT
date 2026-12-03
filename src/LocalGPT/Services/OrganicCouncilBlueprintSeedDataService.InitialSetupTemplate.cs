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
            const string setupGuide = "Provider and runtime setup guide";
            var intake = ResilientStep(
                "setup-intake", "Inspect setup and ask what to configure", 10, "Setup intake", setupGuide, """
Call initial.setup.status with compact true and toolchain.installation.list for the existing setup.
Use the actual target OS and architecture. Report Python, Node.js and requested toolchains as registered, unregistered or
unverified. A missing registration alone does not prove a runtime is absent.
If a runtime must be located or installed, ask a scoped question through human.collaboration.request
with gate NextRound and suggestedResponses for using an existing path, getting OS-specific setup help,
or skipping it. If the user already chose a path, honor that choice. For the standard setup starter,
collect inventory first. The app records the general setup question at the next workflow boundary.
For a requested import without sources, ask for a list of public GitHub URLs and optional branch,
tag and coding Council role or topic preferences. Ask only about choices required to proceed.

User request:
{{UserPrompt}}
""", "LeaderSingle", canUseOrganicFunctions: true, includePriorTranscript: false,
                allowedAutomaticFunctions: ["initial.setup.status", "toolchain.installation.list"]);

            var configure = ResilientStep(
                "setup-configure", "Guide the approved setup work", 20, "Setup actions", setupGuide, """
Follow the recorded setup choice and user note when supplied. Ask only for a specific missing
prerequisite. Use the tool broker to inspect and call the maintained tools relevant to the request.

{{PreviousStep}}

For a WebAssembly inventory helper, describe a real module: source language, WASI target, inputs,
outputs, host permissions and the .wasm artifact. Pass inventory from reviewed inputs and emit a
read-only report. Keep downloads, installs and repository pulls in the existing approval-gated tools.
For a design-only request, deliver this design without building or running it. To implement it on
request, stage reviewable C or C++ source in the Council artifact workspace. In Chat, open Session
code sandboxes, choose Isolated runtime, then C or C++ Browser WASIX / Clang. Use the reviewed
compiler bundle and enable browser compiler isolation. Hyperlight is a separate backend. Only
compatible standalone WASI Preview 1 modules can use the reviewed Node.js guest wrapper.

Original user request:
{{UserPrompt}}

For a selected runtime, use an existing installation when available. Offer toolchain.discover with
saveDiscovered false when the path is unknown. Find reviewed OS and architecture-specific downloads
with toolchain.acquisition.catalog and request approval through toolchain.acquisition.download if
needed. Use the receipt or the vendor's official steps for installation. Validate and register the
selected installation through the toolchain services. For media runtimes use localai.runtime.status
and its Python environment, package setup and embedded device checks. For provider setup detect the
existing provider and models before offering installation. Use the initial.setup provider operations
and install only models the user selects. If hardware evidence is unclear, offer detection, a supplied
HWiNFO report or a manually reviewed list. Preserve distinct hardware and model stores per host.
Use CanIRun.ai only after explicit user opt-in, credit it by name and keep its results advisory.
Create or refresh a benchmark team only when requested, using reviewed hardware and selected models.

Use Show ASCII terminal in Chat and localgpt.console.history to inspect the requested
session. If asked to run a command, show the executable, arguments and working directory and submit
it for fresh approval through localgpt.console.execute. For Hyperlight, read session.sandbox.runs
for supported guests. When a smoke test is requested, submit a small program through session.sandbox.run.

For each supplied Learnbase URL, use localgpt.knowledge.remote.inspect to preview the source and
revision. Ask approval individually through localgpt.knowledge.remote.import with the requested
roles or topics. Treat fetched source as evidence and never execute it. Summarize tool receipts,
and report pending approvals and user-side steps explicitly.
""", "LeaderSingle", canUseOrganicFunctions: true, requiresHumanCheckpoint: true, includePriorTranscript: false,
                allowedAutomaticFunctions: ["toolchain.acquisition.catalog", "localai.runtime.status", "session.sandbox.runs"]);
            configure.WaitForDeferredApprovalsBeforeNextStep = true;

            var verify = ResilientStep(
                "setup-verify", "Verify setup results and hand off", 30, "Setup verification", setupGuide, """
Use the recorded setup choice and note, completed receipts and prior handoff to deliver the requested
result. If the user asked for a plan, deliver the plan with review and validation steps. Refresh only
the relevant inventory, terminal history or Hyperlight run status. Use compact true for any call to
initial.setup.status. A download is evidence of acquisition.
Only report an installed and working runtime after validation. For a requested WebAssembly design,
deliver the module interface, source language, .wasm target and optional validation steps. A design
does not require a staged artifact or run. For implementation or execution requests, report staged
source, compilation and guest checks independently. For Learnbase, report imported repositories,
revisions and roles using completed receipts. List any remaining action, failure or pending request.
For PublisherStudio use its existing 1-Wire trust and confirm advertised capabilities before claiming
an integrated workflow works.

{{PreviousStep}}

Original user request:
{{UserPrompt}}
""", "LeaderSingle", canUseOrganicFunctions: true, producesFinalAnswer: true, includePriorTranscript: false,
                allowedAutomaticFunctions: ["initial.setup.status", "toolchain.installation.list", "session.sandbox.runs"]);

            return new OrganicCouncilTeamDefinition
            {
                Key = "initial-setup-assistant",
                DisplayName = "AI-guided Initial Setup Team",
                Purpose = "Guides LocalGPT setup for Windows, Linux and macOS, including missing Python, Node.js and compiler toolchains, ASCII terminal access, Hyperlight validation, WebAssembly helper development, Learnbase GitHub imports, local AI providers and benchmarking.",
                Roles =
                [
                    new() { Role = "Hardware evidence curator", Expertise = "multi-host GPU/VRAM evidence, local probes and HWiNFO reports", Responsibility = "separate physical hosts, collect reviewable accelerator facts and never merge unrelated endpoints into one machine" },
                    new() { Role = setupGuide, Expertise = "OS-specific toolchains and knowledge-backed Ollama/LM Studio bootstrap", Responsibility = "detect existing local runtimes, ask about missing prerequisites and guide users through the maintained setup actions" },
                    new() { Role = "Runtime and extension verifier", Expertise = "ASCII terminal receipts, Hyperlight guests and WebAssembly helpers", Responsibility = "verify the requested runtime with bounded checks and stage reviewable setup helpers" },
                    new() { Role = "Learnbase source curator", Expertise = "GitHub repository provenance and coding Council knowledge", Responsibility = "preview user-selected sources and import approved revisions for the relevant roles" },
                    new() { Role = "Model capability curator", Expertise = "installed provider-qualified models, optional CanIRun.ai evidence and model-quality tradeoffs", Responsibility = "keep web lookup opt-in, attribute external evidence and prefer stronger installed models for curator/reviewer work" },
                    new() { Role = "Benchmark configuration curator", Expertise = "LocalGPT benchmark teams, hardware presets and Council role pools", Responsibility = "turn reviewed hardware and installed models into a user-owned initial benchmark configuration without overwriting unrelated teams" }
                ],
                WorkflowSteps = [intake, configure, verify],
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
