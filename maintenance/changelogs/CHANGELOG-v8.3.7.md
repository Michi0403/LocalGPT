# LocalGPT 8.3.7 · Portable Pika

- Merge and verify the full offline handbook with the repository-owned packaging helper. Release builds skip external PDF rewriting even on systems with Ghostscript or qpdf installed.
- Load the standard Utility and Management cmdlets directly from the verified Hyperlight PowerShell guest. Scripts can use commands such as `Write-Output`, `ConvertTo-Json`, and `Join-Path` without adding module imports.
- Install RPM tooling through Homebrew only when requested with `-ProvisionNativePackagingTools`. Builds continue to use an installed RPM builder when available.

[Changes introduced in LocalGPT 8.3.6](CHANGELOG-v8.3.6.md)
