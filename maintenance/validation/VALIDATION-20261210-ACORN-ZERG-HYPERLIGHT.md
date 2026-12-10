# ACORN and ZERG Hyperlight evidence · 10 December 2026

The production sandbox now records typed terminal outcomes through the same execution service used by the approved Council and Session Sandbox functions. Each launched Hyperlight run retains its source hash, run ID, protocol revision, verified guest image hash and verified launcher hash. The launcher hash is absent when an operator supplies a launcher override. Run history and the existing exact-bound NUTS journal carry the evidence. Existing stdout oracles, approval, and learning admission rules retain their existing behavior.

## Apple silicon source validation

LocalGPT 8.3.9 source from base `155bf27b19ba7564f7132e2dcc4dd53a63142fe7` built in Release with the DevExpress license and locally staged Hyperlight 0.19.1 bundle. The compile produced four existing nullable warnings and zero errors. Browser compiler provisioning and documentation were off for this targeted app build. The cross-platform source and session sandbox isolation audits passed.

The qualification harness invoked the real execution service and verified persisted receipts from the Apple silicon bundle. Its approved requests used fixed Python controls in an isolated profile. No Council model generated the test programs. The installed application and its saved sessions continued running during the test.

| Control | Observed outcome | Run |
| --- | --- | --- |
| Correct arithmetic with a frozen stdout oracle | `Verified`, exit 0 | `52b480ce-0e18-47fd-a142-7f74ba90b66f` |
| The same source against an incorrect frozen oracle | `OutputMismatch`, exit 0 | `95433dfb-9da8-4050-b09d-bc5faa42d615` |
| Arithmetic without an oracle | `CompletedUnverified`, exit 0 | `55b701f9-4bf1-4faa-b045-0f5a7dcf1ec2` |
| Python output over the capture limit | `OutputTruncated`, exit 0 | `63dfee86-9c50-45e7-b6cc-b92e119b07d6` |
| Python exception after printing an infrastructure-like message | `NonzeroExitUnclassified`, exit 1 | `7154abf2-9eb5-418e-bc16-5043f54c3af0` |
| Explicit stop of an active run | `Stopped` | `1c0661e1-89f4-491f-a6ca-5c5b82e973fe` |
| The same waiting program at the real 120-second deadline | `TimedOut` | `1b0fec18-840c-4570-b472-67171b661639` |
| Missing verified runtime bundle | `PreparationFailed` | `f242b3a9-ac76-4298-ba88-51b8d13cb56d` |

The verified arithmetic receipt retained source SHA-256 `E10D13EE6BEB328301B03CD6651A69E7C0B475C9559E6BF9F3DDE151DC373EEB`, Python image SHA-256 `9C8CD2D65B29F5F167F0CD0164E85960F800720C4CD0F8D971A222ABF251CA02` and launcher SHA-256 `0DB96B0052A30FE858C27C3D3A109ED555B3220D7DA416F6E438D2DC543F8382`. Its stdout comparator was `stdout-sha256-v1` and its host outcome evaluator was `session-sandbox-outcome-v1`. Reopening retained all eight receipts, preserved a legacy receipt exactly and classified an unfinished saved run as `Interrupted`.

The accounting harness also passed the historical planned-case, typed operational fault and stdout controls. Both licensed NUTS policy regressions passed with fixture events. They verified that a duplicate receipt could not replace the original exact source and runtime evidence, alongside split, consent, activation and rollback controls.

## Remaining qualification

The bundled `hluk` launcher maps infrastructure errors to exit 1, which guest failures can also return. The production outcome records this ambiguity and ignores guest-authored diagnostic text as a classification source. The native Rust probe accesses typed errors directly. Shipping and consuming an equivalent trusted host-status channel is required to distinguish guest-language exceptions from in-launcher boot failures in production. [Pinned launcher error handling](https://github.com/hyperlight-dev/hyperlight-unikraft/blob/5f14d1e73039f2cfb4928766586cfe75a87301ad/src/main.rs#L1047-L1079) · [Earlier NUTS qualification](VALIDATION-20261206-NUTS-QUALIFICATION.md)

The ACORN and ZERG generated-code gate remains open until an ordinary Council generates and executes a fresh program through the approved path, the independent verifier drives a measured comparison, and subsequent ordinary work demonstrates the approved learning effect after restart. The Apple silicon run gives no new Windows or Linux runtime coverage.
