# Mac verification and release handoff · 17 December 2026

The Mac session owns local release verification, integration into main, signing,
notarization, GitHub releases and Plesk deployment for LocalGPT and PublisherStudio.
Keep live provider assessments, training and held-out evaluations on the RX.
Preserve existing profiles, installed apps and work in progress. Use disposable
profiles for smoke tests. Keep secrets, receipts, private prompts and weights out
of Git and public site artifacts.

## Establish the candidate

1. Read each repository's `AGENTS.md`. Fetch both origins and record local status,
   remote main, version files, shipped tags, live downloads and current checksums.
   The RX candidate includes LocalGPT main `728a664b`. BlazorPublisher was at
   `3920ebf942115c0b58e99e63c205076bcabfb6ea` with no RX implementation changes.
   Preserve any newer changes in either repository. Review the diff before integration.
2. In LocalGPT, fetch and verify the bridge commit and its source files.

```sh
git fetch origin
rx=origin/codex/rx-localgpt-validation
git merge-base --is-ancestor 65acdd7cd185e9bb4cef75e63c46fdc253477c3d "$rx"
git ls-tree -r "$rx" -- build/taco-wasm src/LocalGPT/wwwroot/taco-model
git diff --stat origin/main..."$rx"
```

3. Prepare the integration candidate on a clean test branch that includes the latest
   main. Reconcile later scoreboard changes by comparing the underlying rows. Run
   checks on the actual candidate, including any subsequent fixes or version changes.

## Reproduce the browser helper

- [Build instructions and test](../../build/taco-wasm/README.md),
  [bridge source](../../build/taco-wasm/meowreal_llama.cpp),
  [all CMake flags](../../build/taco-wasm/CMakeLists.txt) and
  [runtime checksums](../../src/LocalGPT/wwwroot/taco-model/NOTICE.txt) are in LocalGPT.
  No checkout of the private MeowReal project is required. Rebuild in a temporary
  directory with the pinned llama.cpp revision, Emscripten 3.1.56, Ninja and CMake.
  Keep the worker, ES module, WASM and license together in the package.
- Verify the committed assets against the notice. Run the linked smoke test on
  a fresh loopback app using the verified SmolLM2 135M Q4_K_M file. Repeat against
  the rebuilt pair in a disposable checkout. Check for stale static manifests,
  invalid MIME types, missing headers, stale workers and broken cache updates.
  Compare results on Chrome and Safari where supported. The automated test uses
  Chromium and CPU WebAssembly. WebGPU inference remains unverified.
- Windows Edge passed a live catalog download from Hugging Face, loading the
  downloaded model, stopping and importing a local file. A separate offline
  browser test generated a nonempty reply, reopened the saved copy and removed it.
  These were isolated development tests with one public model. They establish
  neither model quality nor compatibility for every catalog entry.

## Verify the app and public site

- Check `/install?modelCatalog=true#model-catalog` and the Taco panel on other
  routes. Exercise download, cancellation, bad files, offline fallback, storage
  errors, deletion and reload. Browser copies are origin-private. Check host-side
  Hugging Face installs use the configured LocalGPT data directory. Verify the
  distinction between small browser candidates and larger host-only choices.
- Check offline Taco help for multiple overlapping controls and the reachable
  provider model for team binding. Test chat scenario questions alongside
  answers after reload. Review Council Teams grouping and keyboard access at
  phone, tablet and desktop widths. Verify language catalogs open in the editor.
- Check Apple M1 Max 32 GB unified memory detection, preservation of reviewed
  overrides and absence of duplicate GPU memory. Preserve Windows RAM and
  discrete VRAM detection. Test the ASCII popup and embedded terminals, current
  page displays, games, fullscreen, scrolling, C++ and Hyperlight controls.
  Verify approval gates without executing unreviewed content or pairing secrets.
- In the LocalGPT root run the public checks. Use disposable build output.

```sh
site="$(mktemp -d)"
dotnet publish src/LocalGPT.Public/LocalGPT.Public.csproj -c Release -o "$site"
dotnet "$site/LocalGPT.Public.dll" --verify
dotnet run --project tests/PublicSite -c Release -- --check-results
dotnet run --project tests/PublicSite -c Release
```

- Verify `/#taco-models`, `/training#share-weights`, all download links, phone
  filters, the 24-example Taco practice pack and the rights gate for opening the
  user's own Hugging Face repository. No third-party model uploads to our site.
  Keep the pack labeled as examples. No newly trained Taco weights are attached.
- Use one shared scoreboard for all hosts, capabilities and models. Check
  [the reviewed calibration](VALIDATION-20261217-RX-NUTS-CALIBRATION.md) and
  [the checkpoint](ACORN-ZERG-CHECKPOINT.md). At 10:16 UTC the RX had 7,100
  uninterrupted finals plus 354 finals from interrupted work. Combined coverage
  was 64,254 final positions with 1,406 ungraded. One uncertain RX delivery
  stays excluded. Never replay it. Never reopen the closed 56,800-position run
  `56c10cd2-4ca3-45d4-9f26-a79bad3b602f`. Preserve any newer reviewed results.
  The RX calibration does not establish ACORN/ZERG training, held-out performance,
  matching historical revisions or effective thinking budgets.
- Review the [RX policy evidence](VALIDATION-20261217-RX-ACORN.md) separately.
  The first candidate remains inactive. Check the single-turn chat digest and
  exclusion controls with the disposable NUTS fixtures. These commands do not
  send model requests or run live training.

```sh
dotnet build src/LocalGPT/LocalGPT.csproj -c Release -o artifacts/benchmark-checks -p:LocalGptBenchmarkChecks=true -p:BuildLocalGptDocumentation=false
dotnet artifacts/benchmark-checks/LocalGPT.dll --verify-benchmark --neural
for scenario in --planner-comparison --mixed-runtime --strategy-drafts; do
  dotnet artifacts/benchmark-checks/LocalGPT.dll --verify-benchmark --neural "$scenario" || exit 1
done
```

## Release only after verification

Read [release guidance](../../docs/engineering/release-and-docs.md) and each
repository's `build/MACOS-RELEASE-SIGNING.md`. Verify version increments against
actual published versions, dependency compatibility, platform preflights, docs,
installer upgrade and rollback, and package contents. Use the supported release
matrix in each repository. Run the corresponding trust initialization from its
own root, using the existing Mac signing setup without printing credentials.

```sh
# LocalGPT root
pwsh -NoProfile -File ./build/Initialize-MacReleaseTrust.ps1 -ProductName LocalGPT -SelectedRuntimes osx-arm64
# BlazorPublisher root
pwsh -NoProfile -File ./build/Initialize-MacReleaseTrust.ps1 -ProductName PublisherStudio -SelectedRuntimes osx-arm64
# In each root, after its preflights
pwsh -NoProfile -File ./Build-Release.ps1 -Runtime all
```

Verify signatures, notarization, stapling, Gatekeeper, clean installs and
checksums. Identify any Windows-only build gaps. Integrate and push only tested
changes to main. Verify the actual remote commit IDs and release assets. Keep
the previous Plesk deployment recoverable. Verify the deployed versions, links,
shared scoreboard and download hashes after publishing. Report both commit IDs,
artifact URLs, outstanding gates and concrete test outcomes. If any gate fails,
keep the release pending and provide the failure evidence.
