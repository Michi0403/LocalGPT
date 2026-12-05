# 20261205-r3 evidence

The [installed acceptance matrix](../../VALIDATION-20261205-r3-rtx3060.md) and [model qualification report](../../VALIDATION-20261205-r3-model-qualification.md) explain the acceptance criteria, installed versions, and remaining cases. This directory contains payload-free receipts. The main scorecards record a row for each surveyed route or function proposal. The four host catalog scorecards include batched results and individual retests. The schema validator receipt covers registered descriptors and fixture types. The two dispatch logs use a stub Ollama endpoint and a harmless test handler.

- `installed-lora-approval.json` records the one-use human decision, installed operation and worker results, and adapter digest.
- `offline-approval-*.json` records synthetic guidance outcomes with two answer budgets and a separate schema-constrained pass. The route has no function interface.
- `lora/` contains scored evaluations and experiment manifests. The model weights, intermediate datasets, and full build receipts remain in the workstation's adjacent `model-qualification` directory. The exact installed training attempt is under the installed data root in `ModelTraining/codex-qa-20261205-r3-dx-lora`.

To repeat the provider and model evaluations, run the focused scripts from `maintenance/validation` and give them a new scratch output directory. Start with `probe-ollama-model-routes.py` for current host inventory. Use `probe-ollama-dx-supplement.py` for proposal-only catalog tests. The ledgers record timeouts, memory-budget exclusions and cases without a compatible probe. This command reruns the isolated approval guidance test from the repository root with `$qaOutput` set to the scratch directory.

```powershell
python maintenance/validation/probe-offline-approval-guidance.py `
  --route rtx3060/qwen3:1.7b --budget 64 --schema --output (Join-Path $qaOutput 'guidance.json')
```

For adapter comparisons, reuse the existing frozen fixtures and compare the fixture hashes before scoring. Use `qualify-dx-lora.py evaluate` for PEFT scoring, `Export-QALoraGguf.ps1` for F16 export, and `Test-IsolatedLoraNutsScoring.ps1` for the installed scorer against a scratch Ollama process. Run each evaluation before considering a role assignment, and keep the catalog, frozen paraphrases, ordinary controls and serving scores visible.

The [Trial 3 manifest](lora/qwen25-trial-3-manifest.json) records the pinned base, preparation flags, training parameters, fixture and artifact hashes, and output scores. The [Trial 2 serving receipt](lora/isolated-gguf-nuts-qwen25-trial-2.json) and [Trial 3 serving receipt](lora/isolated-gguf-nuts-qwen25-trial-3.json) use the same scoring cases. The installed SmolLM2 adapter has separate plain and served-chat receipts in the same directory.
