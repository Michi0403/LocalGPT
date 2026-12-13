# Optional builds across trusted LocalGPT hosts

Proposed for the version after the 8.4.2 and 5.3.2 test pair. This is a design for both projects. These candidates do not expose a build or signing service.

## Keep the developer workflow

- Keep the regular `pwsh Build-Release.ps1` path available with no LocalGPT network, account, GitHub runner or signing machine. Keep local toolchain input and existing CI artifact import. Report missing native ingredients per target.
- Add an explicit opt-in plan in the LocalGPT UI. Split by product, reviewed commit, version, runtime and stage. Show requested inputs, selected host, disk requirement, output and outstanding approvals before queuing. Leave the local choice available for each eligible stage.
- Pick an available trusted peer using its advertised capabilities and capacity. Match the actual CPU, OS, SDK, license availability and packaging tools. Start with win-x64, win-arm64, linux-x64, linux-arm64 and osx-arm64. Never silently substitute x64 for ARM or claim a native guest based on the outer application runtime. Describe any unavailable Hyperlight guest separately.
- A peer owns an isolated workspace on its configured build disk. The worker resolves an exact, locally allowed source revision and verifies inputs before starting a predefined build action with validated arguments. Reject free-form commands, unreviewed changes, stale work or another peer's cached output. Do not copy developer profiles, signing stores or DevExpress credentials. Use only locally licensed dependencies.

## Restrict build and signing authority

1. Use the existing authenticated 1-Wire request, deferred approval, status and receipt flow. Grant build and sign separately, both off by default. Pairing alone confers neither right. Bind approval to the job, host, repo, immutable commit, runtime, stage, input digests and expiry. Changes require new review.
2. Keep compilation isolated from the signer. A signing host verifies the expected build receipt, identity, version and payload digest with its own local policy before requesting operator approval. Only an authorized local signing step can access keys. Do not execute supplied build code with those privileges. Apply platform-specific signing and notarization in the order the packaging helper requires.
3. Return only permitted distributable artifacts, digests, verification outcomes and scoped receipts. Omit private paths, raw prompts, credentials, private keys and proprietary source from diagnostics. Treat incoming files as untrusted. Enforce size limits, expected paths and hashes, refuse traversal, escaping links and unexpected overwrites.
4. Save stage state and verify by job and artifact digest after disconnect or restart. Reconcile a lost acknowledgement with the signer before any retry. Refuse conflicting replays. Surface cancellation and failure without clearing a successful sibling job or claiming an unsigned artifact is signed.

## Acceptance before enabling distribution

- Run clean local-only builds on macOS and Windows. Test a mixed Mac, Windows and Linux plan with a missing ARM worker, busy worker, expired trust, denied review, cancellation and reconnection. Keep a live inference job running while enforcing build resource limits.
- Feed verified native outputs back into the existing packaging path, including LocalGPT's `-ToolchainArtifactsDirectory` for compatible toolchain inputs. Retain the public NuGets, installer helpers, portable archives, platform installers and checksums. Compare shared package identity and bytes across both products before combining a feed.
- Reject an altered artifact, incorrect runtime, unexpected source revision, revoked peer and wrong signing identity. Verify the signed package on the destination OS, including macOS notarization and Gatekeeper where applicable. Install and launch from a clean profile. Test lost acknowledgements and prove one signing operation per approved input.
- Keep publication a separate explicit action under the owner's control. No automatic upload or main merge follows a remote job.
