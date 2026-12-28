# No network, local profile or pairing data. Exercise the actual boot script and worker.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$client = Join-Path $PSScriptRoot '../src/LocalGPT.Public.Client'
$checks = @'
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {runInNewContext} from 'node:vm';
import {join} from 'node:path';
const read = file => readFileSync(join(process.argv[2], file), 'utf8');
const markup = read('App.razor');
const base = 'https://site.invalid/companion/';
const origin = new URL(base).origin;
const script = read('wwwroot/launch.js');
const controls = new Map();
let focus = false;
for (const id of ['companion-install','install-options','offline-check','install-status','kde-shortcut']) {
    assert.equal(markup.split('id="' + id + '"').length - 1, 1, 'Expected one ' + id);
    controls.set(id, Object.assign(new EventTarget(), {
        querySelector: () => ({focus() {focus = true;}})
    }));
}
const window = Object.assign(new EventTarget(), {matchMedia: () => ({matches:false})});
const document = Object.assign(new EventTarget(), {getElementById: id => controls.get(id)});
const location = new URL(base + '#host=private&invite=private');
let cleared;
runInNewContext(script, {window, document, navigator:{}, location, URLSearchParams,
    history:{replaceState: (_,__,url) => {cleared = url;}}});
assert.equal(cleared, '/companion/');
let offered = 0;
const prompt = Object.assign(new Event('beforeinstallprompt', {cancelable:true}), {
    prompt: async () => { offered++; return {outcome:'accepted'}; }
});
window.dispatchEvent(prompt);
assert.ok(prompt.defaultPrevented);
document.dispatchEvent(new Event('companion-ready'));
const button = controls.get('companion-install');
assert.equal(button.textContent,'Install My LocalGPTs');
assert.equal(offered,0);
const shortcut = decodeURIComponent(controls.get('kde-shortcut').href);
assert.match(shortcut, /Type=Link\n/);
assert.doesNotMatch(shortcut, /private|Exec=|invite=|host=/);
button.dispatchEvent(new Event('click'));
await Promise.resolve();
assert.equal(offered,1);
assert.equal(focus,false);
button.dispatchEvent(new Event('click'));
assert.equal(offered,1);
assert.ok(controls.get('install-options').open && focus);
window.dispatchEvent(new Event('appinstalled'));
assert.equal(button.textContent,'Offline settings');

const listeners = {};
const self = {registration:{scope:base}, importScripts() {},
    assetsManifest:{version:'test', assets:[{url:'index.html',hash:'sha256-test'}]},
    addEventListener(type, handler) {listeners[type] = handler;}};
const entries = new Set();
let deny = false, writes = 0;
const cache = {
    keys: async () => Array.from(entries,url => ({url})),
    addAll: async items => {
        if (deny) throw Error('unavailable');
        assert.ok(items.length <= 12);
        for (const request of items) {
            assert.equal(new URL(request.url).origin,origin);
            assert.equal(request.credentials,'omit');
            assert.equal(request.redirect,'error');
            if (request.url === base+'index.html') assert.equal(request.integrity,'sha256-test');
            entries.add(request.url);
            writes++;
        }
    }
};
const caches = {async open(name) {assert.equal(name,'localgpt-companion-test'); return cache;}};
runInNewContext(read('wwwroot/service-worker.published.js'), {self,caches,URL,Request});
async function message(type, url=base) {
    let reply, task;
    listeners.message({ports:[{postMessage(data) {reply=data.ready;},close(){}}],
        source:{url},data:{type,url:'https://unrelated.invalid/'},waitUntil(value){task=value;}});
    await task;
    return reply;
}
assert.equal(await message('repair-companion',origin+'/elsewhere/'),undefined);
assert.equal(await message('unrecognized'),undefined);
assert.equal(await message('check-companion'),false);
assert.equal(writes,0);
assert.equal(await message('repair-companion'),true);
assert.ok(entries.delete(base+'index.html'));
const total = writes;
deny = true;
assert.equal(await message('repair-companion'),false);
deny = false;
assert.equal(await message('repair-companion'),true);
assert.equal(await message('check-companion'),true);
assert.equal(writes,total+1);
for (const request of [new Request('https://host.invalid/'),new Request(base+'pair'),
    new Request(base,{headers:{Authorization:'test'}}),new Request(base,{headers:{Range:'bytes=0-8'}})]) {
    listeners.fetch({request,respondWith(){assert.fail('Private or partial response intercepted');}});
}
'@
$checks | & node --input-type=module - $client
if ($LASTEXITCODE -ne 0) { throw 'Companion installation checks failed.' }
Write-Host 'Verified one-use install prompt, offline repair, shortcut and host exclusions.'
