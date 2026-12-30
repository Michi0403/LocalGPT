# Hyperlight guest runtime build and session execution

LocalGPT supports Python, C#/.NET JIT, PowerShell, Node.js, QuickJS, PHP, Java and a BusyBox shell. Each guest has its own runtime inside the micro-VM.

## Provisioning

Use [Install → Toolchains](hyperlight-runtime-packages.md#install-and-test-hyperlight) to download guests. The signed application supplies the launcher, WABT, their licenses and a manifest of expected hashes. The guest images are optional per-user files. The release checks verify the target platform and launcher, check the hashes in the manifest and reject guest images in the application payload.

## Target compatibility

- Windows x64 and ARM64: Windows Hypervisor Platform (WHP) is required to run the guests.
- Linux x64 and ARM64: hardware virtualization with accessible KVM (or a verified alternative Hyperlight backend); use `pwsh` for the LocalGPT repository build pipeline.
- macOS Apple Silicon: Hypervisor.framework with an entitlement-signed `hluk` binary, applied during provisioning. Each `hluk` invocation is a separate subprocess; Apple's one-VM-per-process restriction still applies.
- Windows x86 and Intel macOS: the LocalGPT application targets remain, but this Hyperlight guest provider is unavailable. No host-code execution fallback is allowed.
- Cross-publishing prepares the target launcher from pinned inputs. A supplied offline bundle is checked before copying only the launcher, compiler, license files and receipt.

## Trust and execution

The backend owns sandbox runs by Chat/Council session ID, not by a Blazor component. A navigation/disconnect only stops observing. Only the explicit Stop command or timeout terminates guest execution. No guest network access, host project mounts, or host functions are supplied. Only the explicitly confirmed snippet enters the guest; sandbox execution receipts include source SHA-256, status, bounded stdout/stderr and exit code. Artifact hashes are validated again before runtime start.

For offline guest tests, use a verified local test bundle. Do not include those images in the release inventory.

## Correct a checked result

1. Select **Compare printed output with expected text**, enter the expected stdout, review the source and run it. An empty expected value checks for empty output. LocalGPT normalizes CRLF to LF and ignores one final newline.
2. If the guest exits successfully but the complete output differs, inspect the receipt and edit the source in the workbench. Use the same session, conversation, project and language. After a restart, paste the revision back into the editor. The receipt retains a source digest.
3. On the original receipt, select **Run revised source against saved check**. This explicitly submits the current editor contents once. The saved stdout digest stays fixed even if the expected text box has changed. **Run inside sandbox** starts a separate run.

The second receipt links to the first and records both source digests, the original mismatch and the new result. Both attempts use the same verified guest image and launcher. A changed runtime stops the correction before launch. The repair slot is reserved before execution. Stopping, timing out or losing the application after reservation consumes the slot. There is no automatic resubmission.

The approval-gated `session.sandbox.run` function supports the same operation. Find a run with `repairGuidance` through `session.sandbox.runs`. Set `repairOfRunId` to that run's ID, supply revised source and the original session, project, conversation and language, and omit `expectedStandardOutput`. Each revision requires its own approval. Always inspect the terminal receipt before claiming success.

Runs without a comparison, legacy receipts, incomplete output and unsuccessful launches cannot open a repair. Corrections remain separate from the original NUTS evaluation. A matching stdout check measures only the specified output.

### Request a Council draft in Chat

1. On a checked run that printed the wrong output, open **Ask a Council member for a revision**. Keep the original snippet in the editor. After restarting, paste the exact source again so LocalGPT can verify its digest.
2. Describe the task in up to 2,000 characters and choose an installed chat model with a known revision. Select **Request draft for review**. The selected provider receives your task, original source (up to 12,000 characters), runtime and general feedback. Omit private data and answer keys from the text and code you supply. The app excludes the expected and observed output, both output digests and the conversation history.
3. Inspect the proposal. You can cancel a pending request, keep the original editor contents or select **Replace editor contents with this draft**. Previewing or copying the draft does not execute code.
4. Review the editor before choosing **Run revised source against saved check** on the original receipt. This consumes the remaining attempt. If you submitted the exact draft, the execution receipt links the Council request and the original mismatch. If you changed the code, the run is attributed to a manual edit.

The preview is temporary. The saved receipt retains digests and run IDs, so it cannot restore your source after a restart. A corrected run leaves the original learning verdict intact.

## Client-owned WASM compilation

The separate [browser WASIX compiler](browser-wasix-compiler.md) is available from the Chat sandbox panel. It is not a Hyperlight runtime image and cannot create server-side execution receipts. It complements the existing backend guest lifecycle without changing its permissions or fallback policy.
