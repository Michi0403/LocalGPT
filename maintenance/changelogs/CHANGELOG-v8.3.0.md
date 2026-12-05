# LocalGPT 8.3.0

- Place Browser Compiler beside Hyperlight in Chat, Install, and Project Maintenance. Release packaging checks the reviewed Wasmer SDK and Clang inputs before bundling them.
- Update Mermaid diagram colors in place when the documentation theme changes.
- List served models with their training capabilities and checkpoint requirements. Check the bound Ollama revision and model layer before local LoRA conversion and verify that the converter loaded the required weights.
- Prepare DX function training cases with typed parameters and compare approved read-only handler results with expected output fields. Keep confirmation-required cases in preview mode during evaluation.

## Acceptance status

Windows testing against LocalGPT 8.2.9 and the updated training components exercised three LoRA checkpoints. Each adapter passed nine held-out cases across three DX functions. With six independently worded prompts per checkpoint, the adapters verified two, zero, and zero handler results respectively. The NUTS regression suite passed all 15 checks. The installed two-model NUTS run passed three of four scenarios.

The audit covered 255 catalog entries. All-model training, wider DX function coverage, and transfer to new phrasing remain open. The installed compiler exercised C and C++ print samples. C++17 samples using `<iostream>` and `<string>` stalled. Full media, team, coding, and five-system installed acceptance remain open.
