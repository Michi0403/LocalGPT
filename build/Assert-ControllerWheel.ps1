# Validate the shared controller input contract without requiring a browser or emulating a physical device.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$sourcePath = 'src/LocalGPT/wwwroot/js/localgpt-context-menu.js'
$source = [IO.File]::ReadAllText((Join-Path $root $sourcePath))
$failures = [System.Collections.Generic.List[string]]::new()
foreach ($required in @(
    'function createControllerWheel(',
    'function createPadActions(',
    'function pulse(point, badge',
    "document.addEventListener('pointerdown', pointerFeedback, { capture: true, passive: true })",
    'if (host.cursor() && !activeDialog()) host.snap(el);',
    'const padCommands = createPadActions(',
    'const claimed = padCommands.consume(gamepad, time, false)',
    'physical: map, mapping: pad.mapping',
    'if (screen.primary) screen.primary();',
    'if (back) host.back();',
    'if (!ready) {',
    'menu.showModal();',
    'if (event.gamepad.index === device) { leave(); hide();',
    'if (control.isConnected && !control.disabled) { control.focus(); control.click(); }',
    "storageKey + '.buttons.' + pad.mapping + '.' + pad.id + '.' + pad.buttons.length",
    'localStorage.setItem(identity, JSON.stringify(next))',
    'localStorage.removeItem(identity)',
    'now - heldAt < 360',
    "window.addEventListener('gamepaddisconnected', event => { if (event.gamepad.index === activeIndex) dismiss();",
    "window.addEventListener('blur', dismiss)",
    'if (actionWheel.tick(',
    'shouldConsumeGameInput: () => !actionWheel.busy()'
)) {
    $count = [regex]::Matches($source, [regex]::Escape($required)).Count
    if ($count -ne 1) {
        $failures.Add("${sourcePath}: expected one controller binding for '$required', found $count. Check input ownership and mapping persistence.")
    }
}
$shellPath = 'src/LocalGPT/Components/App.razor'
$shell = [IO.File]::ReadAllText((Join-Path $root $shellPath))
foreach ($required in @('<dialog class="pad-actions"', '<dialog class="pad-navigation"', '<aside class="pad-prompts"')) {
    $count = [regex]::Matches($shell, [regex]::Escape($required)).Count
    if ($count -ne 1) {
        $failures.Add("$shellPath expected one shell element '$required', found $count.")
    }
}
if ($failures.Count -gt 0) { throw ($failures -join [Environment]::NewLine) }
Write-Host 'Controller wheel source checks passed for gesture ownership, dismissal and per-device mappings.'
