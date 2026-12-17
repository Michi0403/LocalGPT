[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$test = @'
// Exercise the production worker with deterministic streams and an OPFS-style transactional sink.
// No installation, model, browser storage or remote network is used.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';

globalThis.self = globalThis;
let committed = 0, aborted = 0, last;
const file = 'Fixture.Q4_K_M.gguf';
const directory = {
    async getDirectoryHandle() { return this; },
    async getFileHandle(name) {
        assert.equal(name, file);
        return {
            async createWritable() {
                let staged = 0;
                return new WritableStream({
                    write(chunk) { staged += chunk.length; },
                    abort() { aborted++; },
                    close() { committed = staged; }
                });
            }
        };
    }
};
Object.defineProperty(globalThis, 'navigator', { value: { storage: { getDirectory: async () => directory } }, configurable: true });
globalThis.postMessage = data => { if (data.status) last = data.status; };
await import('./src/LocalGPT/wwwroot/taco-model/model-worker.mjs');
const url = `https://huggingface.co/example/fixture/resolve/${'a'.repeat(40)}/${file}`;
const block = new Uint8Array(1024 * 1024);
const header = new TextEncoder().encode('GGUF');
async function exercise(count, invalid = {}, cancel = false) {
    const hash = createHash('sha256').update(header);
    for (let n = 0; n < count; ++n) hash.update(block);
    let offset = 0;
    globalThis.fetch = async () => new Response(new ReadableStream({
        pull(controller) {
            if (offset === 0) controller.enqueue(header.slice(0, 1));
            else if (offset === 1) controller.enqueue(header.slice(1));
            else if (offset < count + 2) controller.enqueue(block);
            else controller.close();
            if (++offset === 4 && cancel) void self.onmessage({ data: { action: 'cancel-download' } });
        }
    }));
    last = '';
    await self.onmessage({data: {action:'download', file, bytes: 4 + count * block.length, url,
        sha256: hash.digest('hex'), ...invalid}});
    return last;
}
assert.match(await exercise(1), /Saved/);
const original = committed;
assert.equal(original, block.length + 4);
assert.match(await exercise(2, {sha256: '0'.repeat(64)}), /SHA-256/);
assert.match(await exercise(2, {bytes: original}), /exceeded/);
assert.match(await exercise(1, {bytes: original + 1}), /file size/);
assert.match(await exercise(5, {}, true), /canceled/);
assert.equal(aborted, 4);
assert.equal(committed, original);
assert.match(await exercise(1, {url: url.replace('huggingface.co','example.org')}), /invalid/);
assert.match(await exercise(384), /compatible native app/);
assert.equal(committed, 384 * block.length + 4);
await self.onmessage({data:{action:'load-catalog', file, bytes: committed}});
assert.match(last, /browser limit/);
console.log('PASS streaming SHA-256, split header, cancellation, truncation, oversize, wrong host, prior copy and native app load guard.');
'@
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $test | & node --input-type=module -
    if ($LASTEXITCODE -ne 0) { throw 'Browser model storage verification failed.' }
}
finally { Pop-Location }
