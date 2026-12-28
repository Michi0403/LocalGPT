[CmdletBinding()]
param([switch]$RunTriggerSmoke)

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

if ($RunTriggerSmoke) {
    $node = Get-Command node -CommandType Application -ErrorAction Stop | Select-Object -First 1
    $probe = @'
// Run with Node. Exercise the shipped input functions without a browser profile or real actions.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');

const source = fs.readFileSync(process.argv[2], 'utf8');
function section(first, after) {
    const start = source.indexOf(first);
    const end = source.indexOf(after, start);
    assert.equal(source.indexOf(after, end + after.length), -1, 'ambiguous end of input adapter section');
    assert.ok(start > 0 && end > start, 'input adapter section missing');
    assert.equal(source.indexOf(first, start + first.length), -1, 'ambiguous input adapter section');
    return source.slice(start, end);
}
const state = { x: 60, y: 120, buttons: [] };
const listeners = new Map(), phases = [];
const listen = (name, action) => listeners.set(name, action);
const pad = { buttons: Array.from({ length: 8 }, () => ({ value: 0 })) };
let target = {}, clicks = 0;
const trigger = vm.runInNewContext(section('function controllerButtonPressed(', 'function controllerAxis(')
    + section('let triggerStroke = null;', 'function pollController(') + '\ntriggerAction', {
    localGptDiagnostics: { report(_, error) { throw error; } },
    controllerState: state,
    controllerTarget: () => target,
    controllerPrimaryAction: () => { clicks++; },
    CustomEvent: class { constructor(type, data) { this.type = type; this.detail = data.detail; } },
    window: { addEventListener: listen },
    document: {
        addEventListener: listen,
        dispatchEvent(event) {
            assert.equal(event.type, 'localgpt:controller-scratch');
            phases.push(event.detail.phase);
        }
    }
});
function frame(value, x = state.x) {
    state.x = x;
    pad.buttons[7].value = value;
    trigger(pad);
}
frame(0); frame(.58); frame(1); frame(.75, 64);
assert.equal(clicks, 0, 'wait for release');
frame(.1); frame(0);
assert.deepEqual(phases.splice(0), ['start', 'end']);
assert.equal(clicks, 1, 'one short tap selects once');
frame(1); frame(1, 80); frame(0, 64);
assert.deepEqual(phases.splice(0), ['start', 'move', 'move', 'end']);
assert.equal(clicks, 1, 'returning from a scratch to its origin must not click');
frame(1); target = {}; frame(0);
assert.equal(clicks, 1, 'never click a control that replaced the original target');
phases.length = 0;
for (const name of ['pointerdown', 'blur', 'visibilitychange', 'gamepaddisconnected']) {
    frame(1);
    listeners.get(name)();
    frame(1); frame(0);
    assert.deepEqual(phases.splice(0), ['start', 'cancel'], name);
    assert.equal(clicks, 1, name);
}
console.log('Controller RT passed release, threshold, scratch, replacement, handoff and disconnect checks.');
'@
    $probe | & $node.Source - (Join-Path $root $sourcePath)
    if ($LASTEXITCODE -ne 0) { throw 'Controller trigger smoke check failed.' }
}
