# LocalGPT 6.9.9 — offline validation record

Environment: Linux container, PowerShell 7 (portable), Python 3 (scratch checks only). No .NET SDK: not compiled here; 6.9.8 compiled and ran on the user's machine (log `LocalGPT 6.9.8`, tournament running).

## Evidence used

- 6.9.8 run log: tournament running; repetition watchdog salvages (qwen3.5:0.8b, phi4-mini-reasoning); no member failure reached round recovery.
- Screenshots: "no sprite drawn by gemma4:e2b / gemma3:1b" placeholders; in fullscreen the control bar covers the arena title row and an equally high empty band remains below the status bar.
- Debugger stop: `JsonReaderException: 'T' is an invalid start of a value … BytePositionInLine: 2` in `StructuredTextTranslationService.TranslateJson` line 182 while `[[TOURNAMENT_CONTINUE]]` was in the text (byte 2 = `T` after `[[`).

## Checks performed

- `guard-logs/6.9.9/`: 36 / 36 build-wired guards pass; same 2 pre-existing documentation findings; `Assert-CSharpSyntax` needs the SDK.
- Brace/parenthesis/bracket balance of the eight changed C# files: balanced.
- Seed JSON of `KernelTournamentSpritePolicyJson`, `GoalRecoveryHelperTextsJson` and `CouncilExecutionRuntimeParametersJson` parsed as JSON; the prompt template decodes to the intended multi-line text.
- JSON pre-check mirrored in a scratch script: `[[TOURNAMENT_CONTINUE]]`, `[[TOURNAMENT_COMPLETE]]`, `[x]`, `{"x": NaN}` rejected; `{"a":1e5,"b":true,"c":null,"d":[1.5E-3,false]}`, `{"name":"Tom"}`, `[1, 2, 3]` accepted.
- No JavaScript changed (manifest unchanged); the fullscreen fix is CSS only (`ChatGameConsole.razor.css`).
- `patches/MANUAL-MERGE-6.9.9.patch`: 11 files.

## Places to look at first when it does not compile

- `RunKernelTournamentSystemStepAsync` has a new optional last parameter (`Func<KernelTournamentSpriteRequest, CancellationToken, Task<KernelTournamentSpriteDraft?>>?`); the caller in `WorkflowDefinitionExecution` builds it as a local variable.
- New internal records `KernelTournamentSpriteRequest` / `KernelTournamentSpriteDraft` in `CouncilServiceStateModels.cs`.
- `DrawKernelTournamentSpriteAsync` calls `RunConfiguredParticipantAsync` with 27 positional arguments.

## Suggested runtime checks

1. New tournament with small creature models: creatures without a sprite get "Creature sprite check · <name> · 1" turns before the lineup, then the artist's turns; the arena shows the new drawings.
2. Two creatures with the same drawing: the later one is redrawn.
3. Fullscreen: control bar above the arena, no empty band at the bottom; all scale modes.
4. Debugger with the tournament running: no stop in `TranslateJson`.

## Not verified

Compilation, real model behaviour for the sprite turns, the fullscreen layout in Edge/Chrome (CSS reasoning from the screenshot only).
