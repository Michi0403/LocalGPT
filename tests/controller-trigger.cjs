// Run with Node. Exercise the shipped input functions without a browser profile or real actions.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const source = fs.readFileSync(path.join(__dirname, '../src/LocalGPT/wwwroot/js/localgpt-context-menu.js'), 'utf8');
function section(first, after) {
    const start = source.indexOf(first);
    const end = source.indexOf(after, start);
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
