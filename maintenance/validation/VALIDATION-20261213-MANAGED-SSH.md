# Managed SSH and public site qualification

LocalGPT 8.6.0 was built on Apple silicon without touching installed application binaries, the active direct benchmark, private host configuration or any real server. [Operator instructions](../../docs/guide/managed-ssh.md) document the approval model, supported actions and separate hosting roles.

## Corrections and scope

The initial [57521479 run](https://github.com/Michi0403/LocalGPT/actions/runs/49136067540) stopped at the Linux cross-platform preflight. The transport used direct platform detection. A subsequent local preflight also found an optional Python test file in the source test tree. [e3da3c84](https://github.com/Michi0403/LocalGPT/commit/e3da3c8409d27dc2c4643c3cad38e2db8d86bde3) moved the platform check to the injected host service and uses a PowerShell test runner with an optional, independently supplied loopback peer. The guards remain intact. All three jobs of [the replacement workflow](https://github.com/Michi0403/LocalGPT/actions/runs/49137062079) passed with four retained artifacts.

The stable [SSH.NET 2026.0.1 package](https://www.nuget.org/packages/SSH.NET/2026.0.1) restored with BouncyCastle.Cryptography 2.7.0. Direct and transitive NuGet audit at low severity produced no NU190x warnings. Both corrected build guards passed. The local Release compile had four existing nullable warnings and zero errors. Do not equate that result with a security guarantee.

## Reproduction

Run these commands from the repository root with .NET 10, DevExpress access and PowerShell. The public website test uses a Unix host, a temporary release tree and an ephemeral loopback port.

```sh
pwsh -NoLogo -NoProfile -File build/Assert-RepositoryPowerShellBoundary.ps1
pwsh -NoLogo -NoProfile -File build/Assert-CrossPlatformBoundaries.ps1
dotnet build tests/OneWireInteraction/OneWireInteraction.csproj -c Release -p:BuildLocalGptDocumentation=false
pwsh -NoLogo -NoProfile -File tests/Test-ManagedSsh.ps1
dotnet restore src/LocalGPT.Public/LocalGPT.Public.csproj
dotnet restore src/LocalGPT.SiteDeployment/LocalGPT.SiteDeployment.csproj
dotnet run --project tests/PublicSite/PublicSite.csproj -c Release
```

The default PowerShell check passed with the real application dispatcher in a disposable profile. It verified the Council specialist, seven descriptors, alias-only metadata, wrong key rejection, changed profile, a forged confirmation, a refused decision and single-use policy. The in-memory remote tested byte limits, portable names, links, staging, corrupted readback, duplicate refusal and cancellation.

The optional transport check also passed with a separate AsyncSSH 2.24.2 process bound only to loopback, disposable Ed25519 keys and a temporary SFTP root. Supply `-LoopbackFixture` to the PowerShell test with a private folder containing `port`, `pin` and an owner-only `fixture.key`. The external fixture accepts only that key for the fixture user and returns an exit status for the fixed nginx check without running a shell. Its root contains a real stage directory, a linked directory named linked, and a linked.zip symlink under stage pointing to sample.zip. The test rejected the wrong key and linked paths, verified a pinned connection, listed and transferred the file and rejected a second upload. No production approval was created.

## Site and rollback

The independent .NET 10 website served 2,205 allowed documentation files from the existing 8.4.0 Pages snapshot. Firefox desktop and mobile renders exposed a hidden server-rendered changelog. A CSS fallback corrected this before publication testing. The suite passed read-only HTTP, GET and HEAD, checked partial download responses, rejected unknown mirrors and a mismatched local file and did not expose raw catalogs, archive files or private endpoints. An isolated deployment validated a 42,604,198-byte bundle. The automated test exercised two different packages, rollback, missing independent approval, path traversal, absolute paths, symlinks, duplicate names and altered bytes. The local selection test verified the selected build with `--verify`.

Live Ubuntu and Plesk permissions, service restart, HTTPS routing, retention policy, mirror uploads and actual public publication remain separate operator work. The server utility changes the selected release link. It has no web listener and executes no package contents.
