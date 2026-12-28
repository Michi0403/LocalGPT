const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync(require('node:path').join(__dirname, '../src/LocalGPT/wwwroot/js/localgpt-context-menu.js'), 'utf8');
const start = source.indexOf('function createControllerWheel(');
const end = source.indexOf('const controllerStorageKey =', start);
assert.ok(start >= 0 && end > start);
const events = {}, saved = new Map(), pads = [];
const element = () => ({
    children: [], classList: { toggle() {} }, setAttribute() {}, remove() {},
    append(child) { this.children.push(child); this.lastChild = child; }
});
const env = {
    window: { addEventListener(name, callback) { events[name] = callback; } },
    navigator: { getGamepads: () => pads },
    document: {
        documentElement: { lang: 'en' }, hasFocus: () => true, body: element(), createElement: element,
        addEventListener(name, callback) { events[name] = callback; }
    },
    localStorage: {
        getItem: key => saved.get(key), setItem: (key, value) => saved.set(key, value), removeItem: key => saved.delete(key)
    }
};
const make = vm.runInNewContext(source.slice(start, end) + '\ncreateControllerWheel', env);
const wheel = make('test', { report(name, error) { throw error; } });
const pad = index => ({ index, id: 'pad' + index, mapping: 'standard', axes: [0,0,0,0], buttons: Array.from({ length: 17 }, () => ({ pressed: false })) });
let toggled = 0, context = 0;
const frame = (time, ...keys) => {
    pads[0].buttons.forEach((b, i) => { b.pressed = keys.includes(i); });
    return wheel.tick(wheel.read(), time, () => toggled++, () => context++);
};
assert.equal(wheel.read(), null);
pads.push(pad(0));
frame(0);
assert.equal(frame(1), false);
frame(10,9); frame(90); frame(95);
assert.equal(context, 1);
frame(100,9); frame(500,9,12); frame(510,12); frame(520);
assert.equal(toggled, 1);
frame(600,9); frame(1000,9,13); frame(1010,13); frame(1020);
frame(1030,0); frame(1040); frame(1050,1); frame(1060);
assert.equal(saved.size, 1);
frame(1070,1);
assert.ok(wheel.read().buttons[0].pressed);
assert.ok(!wheel.read().buttons[1].pressed);
frame(1080);
frame(1090,9); frame(1590,9,12); events.blur(); frame(1600);
assert.equal(toggled, 1);
pads.push(pad(1));
pads[1].buttons[1].pressed = true;
assert.ok(wheel.read().buttons[1].pressed);
assert.ok(wheel.busy());
pads.pop();
pads[0].buttons[1].pressed = true;
assert.ok(wheel.read().buttons[0].pressed);
console.log('Controller wheel passed tap, hold, swap, blur, device change and mapping restoration.');
