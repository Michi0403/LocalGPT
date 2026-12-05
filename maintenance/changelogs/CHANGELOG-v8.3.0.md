# LocalGPT 8.3.0

- Place Browser Compiler beside Hyperlight in Chat, Install, and Project Maintenance. Release packaging checks the reviewed Wasmer SDK and Clang inputs before bundling them.
- Update Mermaid diagram colors in place when the documentation theme changes.
- List served models with their training capabilities and checkpoint requirements. Check the bound Ollama revision and model layer before local LoRA conversion and verify that the converter loaded the required weights.
- Prepare DX function training cases with typed parameters and compare approved read-only handler results with expected output fields. Keep confirmation-required cases in preview mode during evaluation.
- Apply the RTX 3060 fixes for disabled automatic Ollama tools, cancellation of LoRA workers on Windows, and the PDFsharp license entry in the packaging helper.
- Verify the original macOS Hyperlight CLI receipt before signing and seal the digest of the signed executable in the app bundle. Keep the existing runtime checks for the CLI and guest images.
- Pass consumed one-use approvals through to diagnostics invoked without a confirmation query parameter. Keep authority in the injected Human Collaboration service.
- Persist compiler probe failures in the existing compiler installation record. Show missing build prerequisites and failed build checks in Project Maintenance.
- Resolve a unique uploaded filename when the exact relative path is unavailable. For ambiguous matches, return workspace paths for the caller to choose from.

## Acceptance status

Windows testing against LocalGPT 8.2.9 and the updated training components exercised three LoRA checkpoints. Each adapter passed nine held-out cases across three DX functions. With six independently worded prompts per checkpoint, the adapters verified two, zero, and zero handler results respectively. The NUTS regression suite passed all 15 checks. The installed two-model NUTS run passed three of four scenarios.

The audit covered 255 catalog entries. All-model training, wider DX function coverage, and transfer to new phrasing remain open. The installed compiler exercised C and C++ print samples. C++17 samples using `<iostream>` and `<string>` stalled. Full media, team, coding, and five-system installed acceptance remain open.

The RTX 3060 ledger reports 245 model-host tags across four responding hosts, with 118 of 184 routes producing at least one exact DX proposal. The M1 Max ledger records real MLX training for one Qwen model on two datasets. Its last quantified benchmark checkpoint records 299 of 83,070 measurements. Both ledgers record an unreachable MacBook Neo during their runs. These are device reports, and the macOS packaging regression fixture runs with simulated signing.

Native retests still need to cover the corrected macOS bundle, the independently reported Python.NET Team ID restriction, the AVR toolchain on Apple silicon, and the signed and installed workflows across devices. The reports also leave open PublisherStudio editor read-back and team routing, Council continuation and structured responses, and the remaining media and model qualification cases.
