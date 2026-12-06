# F07 multi-project workspace round trip

On December 6, 2026, Codex testing exercised the compiled LocalGPT services on Windows with .NET SDK 10.0.404. Each case created its own SQLite code-generation review and recorded the test approval against the returned review hash. The service exported a ZIP containing the solution, both projects and their sources. The chat upload service reopened each archive and found `Nuts.slnx`, `src/App/App.csproj` and `src/Math/Core.csproj` independently of a search that returned zero matches.

| Case | Review ID | ZIP SHA-256 | Reopened build |
| --- | --- | --- | --- |
| Valid project reference | `166092a9-83fd-406d-bd05-e8d5f3acb49c` | `2D009FE3EDE20F7471CD63291C64D497DB67D0D2445B749DA60715DB9C19CC58` | `BuildPassed`, exit 0. App.dll SHA-256 `AD4DDEE90123680BDB762B7348039A9DE6BDB43775C738E687A863DD5B86E442`. |
| Missing project reference | `cf91e406-adf9-4c1b-8e6f-e9822ff9b549` | `2BE9514BCF36B14CEEAEAD04E48E3DD91455F885E43B0B2522D5049321774F3F` | `BuildFailed`, exit 1. MSBuild reported a missing Core.csproj and Roslyn returned CS0103. No App.dll was produced. |

Both builds used the discovered solution entry point. The test copied the five byte-verified reviewed files to a clean scratch tree to keep the extracted upload read-only. The build service required separate confirmation and invoked the real SDK. The fixture supplied an isolated artifact directory, SQLite database and compiler inventory. The source inputs were deterministic test data.

Run `dotnet run --project tests/NutsWorkspace -- <evidence-directory>` to retain the ZIPs, database, compiler logs and machine-readable receipts under a unique case directory. [Regression](../../tests/NutsWorkspace/Program.cs)
