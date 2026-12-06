# NUTS execution and scoring · 6 December 2026

Codex tested the Windows checkout based on LocalGPT `eed0f36c52b46ee152519facc3c0e914eec65a50`. The independent executable oracle was stdout `15` for the sum of integers 1 through 5. Each deliberately shortened loop printed `10`. The `stdout-sha256-v1` evaluator normalizes CRLF and removes one optional final newline. The frozen normalized output SHA-256 was `E629FA6598D732768F7C726B4B621285F9C3B85303900AA912017DB7617D8BDB`.

## Generated code

The local Ollama route at `127.0.0.1:11434` served `qwen3.5:2b`. UUIDs in the request column are caller-issued correlation IDs. Each row represents a distinct generation. Source SHA-256 prefixes identify the retained artifacts. Functional outcomes come from the separate execution receipts.

| Candidate | Request | Source SHA-256 prefix | Observed outcome |
|---|---|---|---|
| C++ | `32a28ac5-8b60-4a0f-81b8-2188f039cb9e` | `9319E1E1EC03E5E3` | BrowserCC compile 0, link 0, WASI exit 0, stdout matched. |
| C# | `06f23c71-11bf-4f6d-b1fd-62106cdb8ba8` | `5D7322BAF25E6377` | .NET JIT guest exit 0, stdout matched. |
| Python | `095ee0ef-7999-4de3-8f21-9d4616c28d9b` | `E0BB4A153AA3CEB8` | Python guest exit 0, stdout matched. |
| Python repair after a deliberately introduced failing bound | `5a073fbe-ea3f-4fba-98cd-153e214f5506` | `071783065240C531` | Python guest exit 0, stdout matched. |
| TypeScript | `7bfb5172-7fbe-431f-9315-f764d6866ec6` | `7E32FDC4E8B3F2E2` | Installed TS7 compiled successfully. Node 22 guest ran emitted JS `70F7BE5957E2674A`, exited 0 and matched stdout. |
| Java | `8434c0da-97b3-45c1-b038-b635ddbc3d8a` | `39BE2AE7C057884E` | Java 25 JShell guest exited 1. No stdout verdict. |
| Java repair | `8d6018e4-2a6f-4d12-91f0-94bb00da6544` | `0F0024E678FDBC63` | JShell exited 1 again. No stdout verdict. |
| PHP | `ec82beae-8266-415c-96de-99377317b06c` | `B58990F63E340215` | PHP guest exited 0 and returned incorrect stdout. |
| PHP repair | `d6572652-7d70-4698-8452-8551cce3a9da` | `4C597018EF5C8C03` | PHP guest exited 0 and again returned incorrect stdout. |

The terminal guest receipts came from `SessionSandboxExecutionService.Start` with predeclared expected output and the verified Hyperlight v0.19.1 bundle. On service recreation, all 13 receipts matched the original records, including IDs, status, timestamps, source identity, stdout evidence and verdict. The isolated test session was `92e97a92-7be4-49f3-b53f-1c18bb98f1fd`. The Python repair receipt was `86ecc9c7-224c-4103-ba89-6f0ba4fd0928`. Deliberate wrong-output controls for C#, Python, TypeScript, Java and PHP all exited 0 and returned a negative verdict. The eight bundled guest smoke tests also passed, including separate stderr, the PowerShell nonzero exit control and the guest network-isolation check.

Sandboxed Edge exercised the current workbench and local pinned browser toolchain through a loopback test host with the production compiler CSP. The downloaded model-built WASM SHA-256 was `f6548e873e9d26536193616bc7f0bafb3fc06cb4da5a02d8f45d1f628a5f4a7f`. After reloading the workbench, the same bytes and hash executed successfully and matched the oracle. The incorrect C++ control built, linked and exited 0 with stdout 10, artifact `7c17d118f757d701fe7b3c8ba1dd5f2dc0ecc82fb81a3ae1a249b758a5923258`. These browser receipts retain client provenance.

## Accounting and scope

`tests/Test-NutsEvidenceScoring.ps1 -LocalGptAssembly src/LocalGPT/bin/Debug/net10.0/LocalGPT.dll` passed, including compiled semantic controls, strict duplicate-key and malformed JSON rejection, the one-correct/nine-provider-failure denominator, and plan/terminal/archive recovery. `dotnet run --project tests/NutsCaseAccounting` passed eight planned slots, six provider calls, distinct first/final verdicts, three rejected duplicate/ambiguous/foreign receipts, and legacy unknown-denominator recovery. It also checked six typed operational failures, an in-flight call and seven incomplete sandbox-oracle controls.

The streaming fault suite drove the production profile executor and reopened its archived task for every case. A controlled provider injected duplicate-key JSON, a status-only frame, a bounded timeout, caller cancellation and a repeating stream which exhausted its two-send budget. A loopback HTTP server returned 503 and, separately, disconnected before sending the advertised body. Removing the provider dependency produced zero sends. A corrective retry retained the first negative and final positive answer verdicts. Terminating a separate fixture process during its outstanding call, then reopening and exporting through a fresh service, retained the interrupted run, one started call, two planned cases, two unmeasured outcomes and zero assessed answers.

The crash fixture also caught a lost route denominator in the earlier executable. Its report showed zero attempted routes even though the recovered case had a provider call. The same fixture passed on Release assembly `BF7FA3652D94431AD250EB9CF27700DCC3D27F18266D49481253EA9B36CD95C8`. The current JSON export carries one attempted route and its exact unresolved identity. Rendering the compiled audit component with its form layout templates showed 0/1 recommended, one provider call, one unresolved route and the identity in the expandable list. Additional controls covered routes with only a plan, zero-send failures, duplicate receipts, mismatched identities and a historical receipt without a surviving plan.

These are single-file arithmetic exercises. The provider requests used the local Ollama endpoint directly. Council author attribution, multi-file project structure, reopened source project ZIPs and end-to-end user-defined DX/workflow/Publisher effects need independent evidence. The browser run reopened the executable WASM artifact. Java used the installed JShell guest. The full release requirements CR05 and CR06 remain open.

## Windows guest execution under a long profile path

Ordinary trial guest receipt `13c19ce9-37f6-4c2e-bc6a-25d598bf7599` had no measurable output. A Windows process-start control accepted a 258-character working directory and rejected a 259-character one. The native Hyperlight v0.19.1 runner successfully read a 288-character absolute guest source path when launched from the system directory. The product now uses that directory for the runner when the profile's staging path reaches the Windows working-directory limit. The guest image, source bytes and their verification still use their original absolute paths.

The long-profile regression failed on assembly `D941F9C9BF2090495C30988D35EFB1167A33EA0ADF63D0262785607149A87F84`. On corrected assembly `31C82119827C3CD48ECAC7C2F3CEE95CB5A77841A48A5C7066368912E7A86913`, it reopened all 13 receipts from session `b5650886-0a37-455d-ad3b-fc17454bc999`. Four program outputs matched, including the Python repair. All five deliberate wrong-output controls produced negative verdicts. The other four outcomes reproduced the original Java execution failures and PHP output mismatches. Reproduce on a WHP-enabled Windows host with the verified v0.19.1 guests and the retained qualification fixtures using `NutsCaseAccounting --guest-fixtures <fixture-directory>`.
