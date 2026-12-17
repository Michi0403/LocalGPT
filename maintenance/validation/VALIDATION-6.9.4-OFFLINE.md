# LocalGPT 6.9.4 — offline validation record

Environment: Linux container, PowerShell 7 (portable), Python 3, Node.js. **No .NET SDK reachable** (no NuGet/SDK download), so nothing was compiled and nothing ran on Windows or in a browser.

## Build-wired guards

All scripts referenced by `Directory.Build.targets` were run against this exact tree with `pwsh -NoProfile -NonInteractive -ExecutionPolicy Bypass -File <script>`. Raw output of every script: `guard-logs/6.9.4/` (one `.log` per script, plus `summary.txt`).

| Result | 6.9.3 baseline | 6.9.4 |
|---|---|---|
| Build-wired guards | 36 / 36 pass | 36 / 36 pass |
| `Assert-CSharpSyntax` (extra, not build-wired here) | fails: .NET SDK required | fails: .NET SDK required |
| `Assert-XmlDocumentationCoverage` (extra) | fails: 2 PowerShell doc issues | identical log, same 2 issues |

Two guards failed on the first 6.9.4 run and were fixed in the code, not in the guards:

- `Assert-TextServiceOwnership`: the new component searched the transcript with `IndexOf`/`Substring`. Moved into `CouncilTextService.FindCouncilStreamSegmentEnd`, `TakeTextProbeBefore`, `HasTextProbeBefore`.
- `Assert-JavaScriptDiagnostics`: `ChatGameConsole.razor.js` changed (Pixel screen fix). Its entry in `build/javascript-diagnostics-files.sha256` was refreshed with the guard's own normalization (UTF-8, LF). This is the review manifest of that file — please review the JS diff (`renderPixelFrame` only) before accepting the new hash.

`Assert-CouncilXRoundWiring` contracts kept on purpose: the Live Council feed still calls `CouncilLiveSessions.GetTranscriptForDisplay(currentLiveCouncil.RunId)`; `AsciiChatTextService` still contains `messages.Count == 0 && participantActivities.Count == 0` and `AppendCouncilParticipantActivities(builder, participantActivities)` (the builder is now the block list).

## Other checks

- `node --check src/LocalGPT/Components/Shared/ChatGameConsole.razor.js` → OK.
- Repetition watchdog: Python port of `TryFindRepeatedTokenCycle` with the seeded thresholds on the looping paragraph from the screenshot (7 copies + partial): 94-token cycle at 99.6 % agreement → detected. The 6.9.3 changelog as ordinary prose → not detected. Python port of `TrimRepeatedTail` keeps prefix + exactly one copy (716 of 4382 characters, ends with "Good luck!"); a 200 000-character single-character string finishes in ~13 ms in Python (early exit).
- Pixel screen: Python port of `renderPixelFrame` before/after on the 6.9.3 battle-view preview scene (`LocalGPT-6.9.4-pixel-screen-preview.png`). Before: sky, grass and panels are missing because styled spaces were skipped. After: backgrounds painted, 6×12 cells. This previews the drawing logic, not a browser screenshot.

## Not verified

- C# compilation (no SDK). Particularly worth a look in the first build: `LiveCouncilChatTranscript.razor` (new component, nested records in `@code`), `AsciiChatTextService` (`ConditionalWeakTable`, `Regex.Matches(string, int)`), `BuildDebugInventoryService` (`Volatile.Read` on the cached listing).
- Runtime behavior with DevExpress `DxAIChat` (owner window and second window), render-batch size for very long transcripts, browser performance of the complete ASCII transcript.
- Windows PowerShell 5.1 (guards were run with PowerShell 7).
