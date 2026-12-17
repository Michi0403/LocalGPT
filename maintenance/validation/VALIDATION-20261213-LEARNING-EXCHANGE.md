# LocalGPT 8.6.2 learning exchange, runtime cleanup and deployment

## Native crash and regression

A CPU-only fixture using the repository Python bridge caused a native segmentation fault at 18:16:05 CET. The supplied macOS report matches its launch at 18:15:43 and names the ChatGPT process as responsible. The first two synthetic outputs were already on disk. The native stack reached PyTorch MPS cache eviction and stream creation. The installed benchmark continued to produce independent case receipts. No crash log or user payload is stored here.

The original bridge attempted all accelerator cleanup paths. Python exception handling cannot catch this native failure. The bridge now records actual backend and canonical path for each cached model. CPU release and empty cache eviction perform garbage collection without accelerator calls. OpenAI Whisper uses its actual fallback device. Tests cover selective eviction, unavailable Metal, an empty cache and CPU-only paths. All 16 Python tests passed and the synthetic CPU render repeated in the original sandbox after the fix.

## Exchange

For the current checkout, build the benchmark checks into LocalGPT in Release. Use a disposable Python environment with PyTorch, Diffusers, Transformers, PEFT, NumPy and Pillow. Set `$python` to its interpreter path. No model download or private material is required.

```powershell
dotnet build src/LocalGPT/LocalGPT.csproj -c Release -p:LocalGptBenchmarkChecks=true -p:BuildLocalGptDocumentation=false -p:EnableLocalGptHyperlightGuestProvisioning=false -p:EnableLocalGptBrowserCompilerProvisioning=false -p:GenerateGitHubPagesSnapshotOnBuild=false -o artifacts/benchmark-checks
pwsh -NoLogo -NoProfile -File tests/Test-LocalGptRuntimeAsr.ps1 -PythonExecutable $python
pwsh -NoLogo -NoProfile -File tests/Test-LearningExchange.ps1 -PythonExecutable $python -LocalGptBin artifacts/benchmark-checks
```

The exercise used a small seeded Stable Diffusion checkpoint and two different random adapters. The .NET service admitted a checked folder into an isolated profile, exported it and imported it into another profile with the same package identity. The test rejected traversal, links, extra members, malformed weights, duplicate publication, stale previews, changed checkpoint contents, wrong revision and architecture, remote code, duplicate layers, cancellation and missing example consent. Selected packages passed into the real Python bridge. Decoded RGB hashes for the five renders were as follows.

| Selection | SHA-256 |
| --- | --- |
| Base and final rollback | `a24a6a1826048024461c854a257ada00abe2ff7b82d3ed9fcd09f771c9c6a7b9` |
| First adapter and removal of second | `4f337fbb5d9a238c123f55cb09e8f8310ecb50743fe5cf993432d38cd9d1c74b` |
| Both adapters | `e77357faac251c4b1ecabf78cb7634aaca1d05bb8daa64819a35901a30b5b955` |

This establishes repeatable loading and unloading on the tested stack. It says nothing about quality or whether an untrusted author is safe. Other package formats remain storage and exchange only. The new panel compiled and passed Razor contract checks. Browser-driven operation against an installed model remains to be verified.

### Windows replay · December 17

The [RX host replay](VALIDATION-20261217-RX-MEDIA.md#stable-diffusion-exchange) passed all 16 runtime tests. Each of the five CPU renders reproduced the corresponding Mac RGB digest above, including both rollback steps. The [installed model evidence](VALIDATION-20261217-RX-MEDIA.md#installed-models-on-the-windows-host) covers a separate set of historical requests. Neither result establishes GPU use on the Radeon.

### 8.6.7 private text dataset preparation

Use the [private split workflow](../../docs/guide/learning-exchange.md#prepare-a-private-text-dataset) with a disposable text checkpoint and synthetic examples. The portable `tests/LearningExchange` executable verifies template creation without copying example text, refusal to overwrite, cancellation, stale package IDs, incomplete data, unexpected approval fields, normalized prompt and family overlap, shared answers, archive and restore, and export isolation. The Unix exercise also refused a linked review file.

The Release build passed with four existing warnings. The compiled `tests/NativeCouncilContext/ExchangePreparationControls.cs` exercise used the panel, training service, a private database fixture and a fake worker queue. It verified that changing from export to preparation clears consent, refusal writes no job, and an identical review after restart reuses the same receipt without replacing damaged evidence. It rejected a folder-only base, changed checkpoint, linked attempts directory on macOS and altered receipt. A change to the review while waiting for the worker prevented trainer startup. The unconfirmed DX request created no attempt. The exchange regressions, five synthetic CPU renders and 16 runtime tests also passed.

A temporary Blazor host displayed two training rows in two families, one held-out row in a third family and one shared normalized answer. The private copy required fresh consent. At 1280 and 390 pixels the page stayed within the viewport. The completed copy displayed the job and installation identifiers. Switching checkpoints removed both. Browser errors numbered zero. The host was stopped. Independent readback verified the job folder digest, private review hash, family and file receipts. The packaged Python trainer's JSONL reader counted two training rows and one evaluation row. The browser fixture had zero attempts and an empty outgoing directory.

This verifies preparation, isolation and refusal. It does not measure learned quality, establish the independence of human-assigned families or authorize training. The next exercise needs a fresh synthetic checkpoint, an isolated compatible trainer and an independent adapter reload. Retain the original inputs and compare held-out outcomes with the base.

### 8.6.6 reviewed training splits

With the 8.6.5 service assembly from `5a54ece0`, a synthetic DX job passed inspection after its held-out family was replaced by a training family and the manifest checksum in the receipt was updated. The preparation step had rejected this overlap. Reopening the prepared job checked hashes but did not repeat the family check. This reproduction only inspected disposable files and never launched training.

The regression cases run in `tests/NativeCouncilContext/FamilyAdmissionControls.cs`. Build the Release executable against the current application's Release assembly and run it using a fresh profile and database with local loopback enabled. The fixture permits DX preview during preparation only. A second preview or handler dispatch during inspection fails the fixture.

The 8.6.6 Release build finished with four existing warnings and no errors. Both interleaved datasets passed, as did their original forms after each restoration. Recomputed receipts failed to admit a crossed family, a normalized duplicate prompt, extra training rows, changed source revision, different Knowledge answer, changed evaluation flag, stale DX schema, inappropriate expected output, incorrect key or duplicated typed call. An intermediate assembly still accepted the injected expected result for a function without automatic invocation. The final rebuild rejected it. Legacy and identity controls stayed unverified. The portable lock tests, compiled exchange tests, five CPU images and 16 runtime tests also passed.

This is a consistency check. It cannot authenticate the person who assigned the families, judge semantic equivalence, or prove that a new prompt was never seen during training. The exchange still cannot supply a training job by itself. Keep the separately approved sources and freeze independent tasks before evaluation.

### 8.6.5 example versions

Reproduce the portable test without model downloads, licensed UI components or Python.

```sh
dotnet run --project tests/LearningExchange/LearningExchange.csproj --configuration Release -p:UseSharedCompilation=false
```

On macOS a second process held the selected layer while a concurrent reader validated it. The writer refused the move. Interrupting the reader released the lock. A new service instance found the archived package, refused to render it and restored it successfully. The release workflow now runs this same test on Linux x64, Windows x64 and macOS ARM64.

Six synthetic rows included two exact repeats and one normalized prompt with different answers. The child kept four distinct pairs and its parent ID. The test checked key order and escapes, rejected malformed rows, changed input, changed checkpoint, altered child ID, missing confirmation and cancellation. The original bytes and outgoing folder stayed unchanged. Repeating creation while the child existed or was archived failed. Restore preserved the four rows.

The Release build passed with four warnings. The compiled service and panel exercise, five seeded CPU renders, 16 runtime tests and the repository PowerShell boundary passed. A temporary Blazor host with synthetic files showed two rows and one repeat at 1280 pixels. Switching from export to version review cleared the checked consent and disabled confirmation. At 390 × 844, the separate confirmation created a fourth library item, selected the child and showed its parent. Review showed one row and zero repeats, no further removal action and export disabled. The page stayed within the viewport and the browser reported zero errors. The test host was stopped. No real examples, training or inference were used in the browser.

These checks address exact repeats within one package. They do not prove task-family separation, model quality or authorization to train.

### 8.6.4 reversible maintenance

[Archive and restore](../../docs/guide/learning-exchange.md#archive-or-restore-a-package) move an immutable package between two private directories. Each move requires its own preview and confirmation. The service revalidates the full checkpoint, payload and source before the move. A reader lock spans the render so a cooperating writer cannot move a layer after selection and before the Python worker reads it. Locks are per package and contain no examples or paths.

The Release build succeeded with the four existing nullable warnings. NutsCaseAccounting compiled without warnings. The isolated exercise on macOS admitted simultaneous readers and rejected a writer using another service instance while both readers were active. A reader in a separate .NET process also blocked the move. Interrupting that test process released the lock. The archive survived service reconstruction. Duplicate import, repeated archive, a conflicting destination, changed revision, altered payload, cancelled move, missing approval and missing independent examples consent were refused. An archived ID could neither be exported nor resolved as one layer of a stack. A second adapter and the original outgoing copy remained available.

The compiled panel removed just the archived layer and cleared its selection when switching views. Restoring it left the remaining adapter selected. The five seeded CPU renders reproduced all three hashes above after restoration. All 16 Python checks passed. Direct NUTS continuation, interrupted provider and stale preview controls passed on the same application build in a separate test profile. The exercise used no installed model, real training data or network transfer.

The in-app browser exercised the compiled component in a temporary DevExpress host with two synthetic checkpoint revisions, two LoRAs, one synthetic dataset and no inference service. The first test exposed an unnamed package selector, a plural count for one result and a six-pixel layout overrun. The standalone host also lacked the application's viewer module. The follow-up moved the switch into its own form item, corrected the count and scoped the row margins and wrapping. The host included the locally installed viewer resource and the application stylesheet. The final browser check found separate control names, zero console errors and no horizontal overflow at 390 or 1280 pixels. Archiving the second layer left just the first selected. Restore displayed three packages and kept that selection. Confirmation stayed disabled for examples without consent. Switching revisions cleared the review and the selection.

The macOS process test leaves Windows and Linux file locking to be qualified. Imported training examples remain separate from any approved training queue.

### 8.6.3 model library

The library now reads bounded manifests and hashes the selected checkpoint once per browse when model and revision match. It only lists matching identities. It displays the format, author, abbreviated ID and declared parent. A refreshed or changed model cannot reuse a review. Listing does not trust or load the weights.

The local Release build passed with four existing nullable warnings. The isolated test restored the library in a new service, checked stable order and parentage, changed model, revision and checkpoint files, and verified cancellation. A malformed manifest and a swapped manifest were each skipped with a count while another package remained available. A payload altered after listing was refused for preview and rendering. Five CPU renders reproduced all three hashes above. All 16 Python checks passed. The installed application was left running its original version.

In a separate disposable Blazor host the compiled 8.6.3 panel showed three matching packages. The two UNet entries included the declared parent relationship. Selecting the child opened the full package, checkpoint, parent and payload hashes. No export or inference occurred. The browser check ended before switching models. The independent [component test](../../tests/BenchmarkChecks/LearningExchangeQualification.cs) invoked the same compiled selection handlers in process with two synthetic installations. It selected both layers in order, left an examples review pending, switched revisions and verified that the list, pending review, package, prompt, parent and layers cleared. Returning to the original revision restored the three entries without reselecting any. The runtime stub allowed only model enumeration. Rendering was tested separately in Python.

## Deployment and recovery

The stable release was [v8.4.0](https://github.com/Michi0403/LocalGPT/releases/tag/v8.4.0). The downloaded checksum list matched its release digest and all 40 listed hashes agreed with GitHub metadata. Seven installer entries were selected. The binaries were not downloaded for a second content hash. The read-only site passed SSR, HTTP method, range, hidden resource, local digest and mirror controls. Its DocFX snapshot had 2,205 allowed files. Browser checks at 1,280 and 390 pixels showed seven downloads and no horizontal overflow with the first digest expanded. The DocFX landing page reported 8.4.0.

`build/New-PublicSiteDeployment.ps1` produced independent local Git commits and ZIP packages. The first two runs produced identical trees. After a news wording change the final 42,893,656-byte package had SHA-256 `DA67CC6BD4BE2E8E919F1F944A67768B5D2F7CBD270DCB161E67D7792A7EF3BA`. All 187 entries matched their Git blobs. Deployment tests refused missing approval, archive traversal, links, duplicates and tampering, and successfully selected and rolled back test releases.

`build/New-PublishedRepositoryCopy.ps1` separately verified the then-published code history from local objects with remote branch and tag lists. Both bare copies passed full object verification without alternates. LocalGPT contained 83 branches and 158 tags at f1b1ce14. PublisherStudio contained 28 branches and 102 tags at 2a433a90. A repository copy does not contain hosted release assets, issues, credentials or application data.

The local suite passed direct continuations, source guards, catalog, neural, transfer, paired workbook, guest, restart, typed EF review recovery and protected Whisper Story checks. Three native drafts out of 459 remain insufficient for a comparison. The installed run has no final report at this checkpoint.
