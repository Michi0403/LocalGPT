# Windows release sources

The new setup option is included in source after the 5.3.4 and 8.8.2 release builds. The published release files and checksums remain unchanged. Use `--help` to check availability in a particular setup executable.

The existing download routine runs first in `auto`. An unavailable GitHub release or a timed-out request selects the website for the Windows pair. Cancelling setup, a bad local file or an invalid archive stops the operation. Explicit ZIPs keep priority. Website downloads use a fixed HTTPS origin, disable redirects, check the exact response length and strong SHA-256 entity tag, and require matching embedded release and source markers. Setup checks the installed version before invoking the existing stop, deletion or extraction logic.

## Evidence

- Both installer projects built with zero warnings and zero errors. All three Windows self-contained console targets cross-published from macOS. Their PE headers matched x86, x64 and ARM64.
- `dotnet run --project tests/InstallerReleaseSource -c Release` covered the no-argument defaults, the source-only command, explicit update actions, GitHub success, failure on either archive, a timeout, local overrides, cancellation, a disk error, tampering, invalid markers, redirects, downgrades and temporary file cleanup.
- The same tests ran with `-- --release-folder <path>` against the real ZIP pairs and release SHA-256 files for LocalGPT 8.6.7 and 8.8.2 and PublisherStudio 5.3.4. The test transport reads these bundles offline. It never launches a downloaded program.
- Both console help paths and missing or invalid values were tested with standard input closed. No source prompt or new key wait appeared. The existing PublisherStudio installer workflow and runtime ownership PowerShell checks passed.
- The site tests used a prepopulated local cache, verified a complete pair and refused incomplete, cross-version and cross-product requests.

## Published release checks

The [LocalGPT Windows runner](https://github.com/Michi0403/LocalGPT/actions/runs/49424757856) and [PublisherStudio Windows runner](https://github.com/Michi0403/BlazorPublisher/actions/runs/49424776352) passed the offline scenarios and the x64 single-file executable checks. The consoles returned the expected exit code for help, all three source values, a missing value and an invalid value with standard input closed. No check launched an install.

The [shared website](https://localgptbymichi0403.legendarymichi.eu/) now lists LocalGPT 8.8.2 and PublisherStudio 5.3.4. Website 1.5.3 passed both DocFX checks and the 20 direct download checks. All 12 Windows aliases matched the catalog lengths and SHA-256 entity tags.

An isolated harness used the two console download classes with the real HTTPS site. It simulated a failed first GitHub request on x64, a failed second request on ARM64 and explicit website selection on x86. All six full ZIP pairs matched the release manifests and embedded build identities. Each download directory was removed on disposal.

Native Windows installation, process replacement and SmartScreen behavior remain unverified.
