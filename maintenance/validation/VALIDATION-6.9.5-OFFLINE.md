# LocalGPT 6.9.5 — offline validation record

Environment: Linux container, PowerShell 7 (portable), Python 3, Node.js. No .NET SDK reachable: not compiled, not run on Windows.

## Build-wired guards

All scripts referenced by `Directory.Build.targets` were run against this exact tree (`pwsh -NoProfile -NonInteractive -ExecutionPolicy Bypass -File <script>`). Raw logs: `guard-logs/6.9.5/`. The result is compared against the 6.9.3/6.9.4 baseline (36 / 36 build-wired pass; `Assert-CSharpSyntax` needs the .NET SDK; `Assert-XmlDocumentationCoverage` has the same 2 pre-existing PowerShell documentation issues). See `guard-logs/6.9.5/summary.txt` for this run.

## Watchdog simulation

`symbol_sim` (Python port of `TryFindRepeatedTokenCycle`, `TryFindRepeatedSymbolCycle` and `TrimRepeatedTail` with the seeded thresholds). Results (table below): the llama grid is detected (period 4, 98.6 %) and salvaged to 169 characters. An empty 10×10 board, prose, C# and JavaScript sources are not flagged.

## Not verified

C# compilation, live tournament run, Windows PowerShell 5.1.

## Simulation (Python port of the C# logic)

| Input | Word pass | Symbol pass | Salvage |
|---|---|---|---|
| `NAME:/FORM:` + 120 identical `-+---+…` lines (16.6 KB) | none | period 4, 98.6 % → fires | keeps 169 chars: NAME, FORM and one grid line |
| same with two alternating line variants | none | period 4, 99.3 % → fires | keeps 306 chars |
| empty 10×10 board (882 chars) | none | below the 4096-char window → never fires | – |
| 6.9.4 changelog, `AsciiChatTextService.cs`, `ChatGameConsole.razor.js` | none | none | – |
| `LocalGptRuntimePolicySeedDataService.cs`, every 2 KB step | – | 0 windows flagged | – |

When the lines are not character-identical, nothing can be salvaged. In that case the participant ends with the bounded watchdog failure, as before 6.9.4, and the workflow's failure policy decides what happens next.
