// Run the actual input adapter with deterministic frames, without touching an application profile.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync(require('node:path').join(__dirname, '../src/LocalGPT/wwwroot/js/localgpt-context-menu.js'), 'utf8');
const start = source.indexOf('function createPadActions(');
const end = source.indexOf('const controllerStorageKey =', start);
assert.ok(start > 0 && end > start);

const events = {};
const listen = (name, fn) => { events[name] = fn; };
const labels = ['Choose','Back','Browse','Direct','Cursor','Actions','Close','Context','Navigation','Next','Duplicate'];
let presses = 0;
function element(x = 0, y = 0) {
    return {
        dataset: {}, children: [], tabIndex: 0, isConnected: true,
        setAttribute(name) { this[name] = true; }, removeAttribute(name) { delete this[name]; },
        append(...nodes) { this.children.push(...nodes); }, replaceChildren(...nodes) { this.children = nodes; },
        getBoundingClientRect() { return { left: x, top: y, width: 40, height: 40 }; },
        getClientRects() { return [this.getBoundingClientRect()]; }, scrollIntoView() {},
        focus() { document.activeElement = this; }, click() { presses++; },
        closest: () => null, matches: () => true, addEventListener: listen
    };
}
const a = element(), b = element(120, 0), c = element(5, 80);
const prompts = element(), choices = element(), navigation = element(), actions = element();
actions.querySelectorAll = () => labels.map(textContent => ({ textContent, dataset: { padLabel: textContent } }));
actions.querySelector = selector => selector === '.pad-choices' ? choices : element();
actions.showModal = () => { actions.open = true; choices.children[0].focus(); };
actions.close = () => { actions.open = false; };
actions.contains = el => choices.children.includes(el);
const document = {
    hasFocus: () => true, activeElement: a, body: element(), documentElement: element(),
    querySelector: key => ({ 'dialog.pad-actions': actions, 'dialog.pad-navigation': navigation, '.pad-prompts': prompts })[key],
    querySelectorAll: key => key.startsWith('dialog') ? [] : [a, b, c],
    createElement: () => element(), addEventListener: listen
};
const make = vm.runInNewContext(source.slice(start, end) + '\ncreatePadActions', {
    document, window: { addEventListener: listen }, getComputedStyle: () => ({ visibility: 'visible' })
});
const pad = { buttons: Array.from({ length: 17 }, () => ({})), axes: [0,0], index: 0,
    mapping: 'standard', physical: Array.from({ length: 17 }, (_, i) => i) };
const wheel = { read: () => pad, busy: () => false, dismiss() {} };
let selected = false, back = 0;
const input = make(wheel, { report(name, error) { throw error; } }, {
    editor: () => false, back: () => { back++; }, cursor: () => false,
    screen: () => ({ scope: 'Direct', actions: [], hints: selected ? [['Duplicate', 2]] : [['Choose', 0]] })
});
function frame(time, ...keys) {
    pad.buttons.forEach((v, i) => { v.pressed = keys.includes(i); });
    return input.consume(pad, time, false);
}
frame(0, 0); frame(1); frame(2);
assert.equal(presses, 0, 'neutral required at connection');
frame(3, 13); frame(4, 13);
assert.equal(document.activeElement, c, 'down follows geometry, not DOM order');
frame(5); frame(6, 0); frame(7, 0); frame(8);
assert.equal(presses, 1, 'select once per press');
frame(9, 1); frame(10, 1); frame(11);
assert.equal(back, 1);
pad.physical[0] = 1; pad.physical[1] = 0;
frame(120);
assert.equal(prompts.children[0].children[0].textContent, 'B');
pad.layout = 'sony'; frame(240);
assert.equal(prompts.children[0].children[0].textContent, '○');
pad.layout = 'nintendo'; frame(360);
assert.equal(prompts.children[0].children[0].textContent, 'A');
pad.mapping = ''; selected = true; frame(480);
assert.equal(prompts.children[0].children[0].textContent, 'B2');
assert.equal(prompts.children[0].children[1], 'Duplicate');
input.open();
assert.ok(actions.open && prompts.hidden);
frame(490, 0); frame(491); frame(492, 1); frame(493, 1); frame(494);
assert.equal(actions.open, false);
assert.equal(document.activeElement, c);
assert.equal(presses, 1);
assert.equal(back, 1, 'cancel must not reach host');
events.pointerdown();
assert.ok(prompts.hidden);
assert.equal(document.documentElement.dataset.padActive, undefined);
frame(510, 0); input.consume(pad, 511, true);
assert.ok(prompts.hidden);
console.log('Controller action tests passed for geometry, edges, prompts, device layouts, modal return and input handoff.');
