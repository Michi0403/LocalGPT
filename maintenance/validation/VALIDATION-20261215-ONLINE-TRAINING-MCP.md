# Online learning catalog and Council MCP clients

## Qualification on macOS

LocalGPT compiled in Release mode with four existing nullable warnings in unrelated files. The installed benchmark was left running. These checks cover a source candidate and the private website package. They do not establish live deployment or an installer release.

| Check | Observed |
| --- | --- |
| `tests/DocsFilterCase` | Both public exercise files exactly matched twelve compiled LINQ expressions and the expected EF Core 10 SQLite results. |
| `tests/PublicSite` | The site verified both product catalogs and the new reviewed training index. The test read every payload, checked size, SHA-256, attachment name and ranges, and rejected writes. Private deployment selection and rollback passed. |
| Edge and WebKit | The packaged training page filtered by scenario, reset the filter, opened a preview and displayed both versions at 320, 390, 1024 and 1440 pixels. |
| `tests/OnlineChecks` | The offline handler exercised saved sources, local filtering, integrity failures, both real package previews, separate example consent, MCP JSON and streamed replies, protected credentials, schema changes, endpoint changes and revocation. |
| `tests/LearningExchange` | Example review, consent, versioning, archive, rollback, MLX and PEFT selection and export checks passed. |
| `tests/Test-ManagedSsh.ps1` | The disposable app rendered the MCP panel, exchange and model card controls. The DX registry discovered selected tools, rejected a schema violation and queued a separate exact Inbox decision despite a caller confirmation flag. SSH and SFTP checks passed with in-memory peers. |
| Optional DevExpress discovery | A credential-free handshake and list request returned two tools. No server pairing was saved and no vendor tool was invoked. |

To repeat the app checks, build LocalGPT in Release first. Run `dotnet run -c Release --project tests/OnlineChecks`. The optional `-- --devexpress-discovery` mode contacts only the documented DevExpress endpoint. Rebuild `tests/OneWireInteraction` against the same candidate before running `pwsh -File tests/Test-ManagedSsh.ps1` with its disposable profile. Use the default mode for in-memory checks.

## Release boundary

The first Linux release job stopped at the cross-platform preflight. The source store checked the OS directly before restricting permissions. It now takes the registered platform service and requests owner-only access when creating the temporary settings file on Unix. Windows uses the application profile ACL. The regression checks verify the resulting Unix file mode after a pairing update. The cross-platform preflight, application build, offline catalog and MCP tests, component rendering and disposable approval tests passed locally after the change.

## Maintaining the public catalog

1. Review origin, redistribution rights and the whole payload. Exclude private prompts, evaluation material, operational receipts, credentials, personal data and machine-specific settings. Model weights require separately cleared distribution rights and independent evaluation on the advertised checkpoint and hardware. Keep synthetic exercises distinct from evaluated adapters.
2. Add a new immutable ID and version path in `src/LocalGPT.Public/Training`. Register the exact files in the website project. Add their lengths, SHA-256 and verification scope to the [catalog](../../src/LocalGPT.Public/Training/catalog.json). Extend the independent checks for new material. Preserve existing published bytes and URLs.
3. Run the website checks from the repository root, including the independent answer tests. Use the packaged site verification and normal deployment review described in the [hosting guide](../../docs/guide/managed-ssh.md). The read-only site serves only resources explicitly included in the build. There is no publish endpoint or scan of a user's learning folders.
4. After deployment verify the live pages and payloads against the exact release with `tests/PublicSite --check-mirrors`. Record the reviewed version, checksum, evidence and deployment status privately. Skip uploads when no new material qualifies.
