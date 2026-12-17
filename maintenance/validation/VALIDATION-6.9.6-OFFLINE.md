# LocalGPT 6.9.6 — offline validation record

Environment: Linux container, PowerShell 7 (portable), Python 3. No .NET SDK reachable: not compiled, not run on Windows or in a browser.

## Build-wired guards

All scripts referenced by `Directory.Build.targets` were run against this exact tree. Raw logs: `guard-logs/6.9.6/` (`summary.txt` has the result list). The result is compared against the 6.9.3–6.9.5 baseline (36 / 36 build-wired pass; `Assert-CSharpSyntax` needs the .NET SDK; `Assert-XmlDocumentationCoverage` has the same 2 pre-existing PowerShell documentation issues).

## Format check

A Python check of the restored panel format against the renderer's `CouncilPanelBoundaryRegex`: 3 restored steps → 6 boundaries (start + completion per step), as for live streams. Restored panel identifiers are unique per step (100 of 100).

## Not verified

- C# compilation. Worth a look in the first build: `Chat.LiveCouncil.razor.cs` (`MaterializeCouncilMessages`, rewritten `RestoreCouncilChatFromSpoolAsync`), `Chat.razor.cs` (`ConditionalWeakTable` cache), `CouncilTextService` (new builders).
- Runtime: selecting run `70fae698` after the restart should log `Restored Council 70fae698… into Chat from …` with the Council content size before → after.
