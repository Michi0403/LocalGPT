# Mac review of the Windows record editor and setup links

On 17 December 2026 the Mac combined Windows commit `585b4ca3` with the Install and Council layout changes. The first run exposed an additional issue. The case-insensitive date suffix “On” also matched “Json”. With the explicit JSON rule taking precedence, the default editor offered 13 multiline fields for the test team, up from four.

## Repeat with a disposable LocalGPT profile

1. Open Data Management and choose CouncilTeamConfigurations. Select the first record and save it untouched. Expect “No changes to save.”
2. Reformat PreferredCapabilitiesJson as multiline JSON with a final newline. Save immediately. Select a different row, return to the original and then restart the app. Compare the entire value at each step.
3. In Field editor preferences, require confirmation for this column. Change the text and verify that Save is disabled. Review this test change, then change another character and confirm that Save is disabled again. Restore the original text without saving the second change.
4. Visit the Install links for Languages and Setup guide in the same tab. Open a translation catalog, then try the short and legacy links, browser history and an unknown section. Open the Council team editor at 320, 390, 768 and 1440 CSS pixels with a workflow panel expanded.

The Release build finished with no warnings or errors. Mac Edge reopened the exact value after an application restart. Independent read-only SQLite checks compared all columns in the 34 seeded team rows. Only the intended field changed. The extra edit revoked the prior review and was never saved. Both ASCII terminals opened by keyboard. Setup reported Apple M1 Max, 32 GiB unified memory and no duplicated VRAM. All four viewport checks and same-tab navigation passed. The Windows source selection tests covered three architectures, cancellation, integrity and offline fallback. No live chat or training was started.
