# LocalGPT 6.9.7 — offline validation record

Environment: Linux container, PowerShell 7 (portable), Python 3, Node.js. No .NET SDK reachable: not compiled, not run on Windows or in a browser.

## Build-wired guards

`guard-logs/6.9.7/`: 36 / 36 build-wired guards pass, identical to the 6.9.3–6.9.6 baseline. `Assert-CSharpSyntax` needs the .NET SDK; `Assert-XmlDocumentationCoverage` reports the same 2 pre-existing PowerShell documentation issues.

`build/javascript-diagnostics-files.sha256` was refreshed for `ChatGameConsole.razor.js` (animation pause on hidden page only). Please review that diff before accepting the hash.

## Evidence used

- `chat restore skipped: no Council chat session is registered` twice at start-up (log 6.9.6), later a successful manual restore `durable spool (2 messages; Council content 63 -> 7549 characters)` → start-up ordering problem, now deferred until `RebuildDynamicSessions`.
- `ChatGameConsole.razor.js`: `renderSequenceFrame`/`scheduleSequence` returned on `!state.windowFocused`, and `blur` cancelled the sequence timer → frozen animation whenever another window had focus.
- Log 6.9.6: qwen3.5:2b stopped by the watchdog in Creature actions without a salvageable copy; round recovery immediately used codegemma:2b and qwen3:1.7b (role pool), never the same member.

## Text cleanup simulation (Python port)

`"<one short trainer line> Bunny's paws are quick and precise! Bunny's paws are quick and precise!"` → `"Bunny's paws are quick and precise!"`; `"<one new compact printable-ASCII arena HUD>"` → empty (fallback HUD is used); `"Use <b>bold</b> and <span class=\"x\">y</span>."` unchanged; `"Score 3.5 is fine. Score 3.5 is fine."` → `"Score 3.5 is fine."`.

## Not verified

C# compilation (new `LiveCouncilLaneBoard` component, `System.Threading.Lock` field, records in `@code`), DevExpress rendering of the lane board inside the DxAIChat message, live tournament run.
