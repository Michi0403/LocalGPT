// Run against a disposable LocalGPT profile or the packaged assets in isolation.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const http = require('node:http');
const path = require('node:path');
const { once } = require('node:events');
const { createHash } = require('node:crypto');
const { chromium } = require('playwright-core');

async function main() {
    const [, , target, fixture] = process.argv;
    if (target !== '--assets') return smoke(target, fixture, false);

    // Keep CI independent of application credentials, setup, and installed models.
    const assets = new Map([
        ['/taco-model/model-worker.mjs', 'text/javascript'],
        ['/taco-model/meowreal-llama.mjs', 'text/javascript'],
        ['/taco-model/meowreal-llama.wasm', 'application/wasm'],
        ...['sha2', '_md', '_u64', 'utils'].map(name => ['/js/vendor/noble-hashes/' + name + '.js', 'text/javascript'])
    ]);
    const server = http.createServer((request, response) => {
        response.setHeader('Cross-Origin-Opener-Policy', 'same-origin');
        response.setHeader('Cross-Origin-Embedder-Policy', 'require-corp');
        if (request.url === '/') {
            response.writeHead(200, { 'Content-Type': 'text/html' });
            return response.end('<!DOCTYPE html><input type="file">');
        }
        const type = assets.get(request.url);
        if (!type) return response.writeHead(404).end();
        const file = path.join(__dirname, '../../src/LocalGPT/wwwroot', request.url);
        response.setHeader('Content-Type', type);
        fs.createReadStream(file).on('error', () => response.destroy()).pipe(response);
    });
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    try {
        await smoke('http://127.0.0.1:' + server.address().port, fixture, true);
    } finally {
        server.close();
        server.closeAllConnections();
    }
}

async function smoke(origin, fixture, assetsOnly) {
    assert.match(origin ?? '', /^http:\/\/127\.0\.0\.1:\d{1,5}$/);
    assert.equal(fs.statSync(fixture).size, 105454144);
    assert.equal(createHash('sha256').update(fs.readFileSync(fixture)).digest('hex'),
        'bda484992f9655d22504b14e57985257fa6a86937c61f957cf99c10a3bcae169');
    const browser = await chromium.launch({
        channel: process.env.TACO_BROWSER || 'chrome',
        headless: true,
        args: ['--disable-background-networking', '--disable-gpu']
    });
    try {
        const context = await browser.newContext({ serviceWorkers: 'block' });
        await context.route('**/*', route =>
            new URL(route.request().url()).origin === origin ? route.continue() : route.abort());
        const fixtureBytes = Buffer.from('GGUF0123456789AB');
        const entry = {
            file: 'integrity.gguf', bytes: fixtureBytes.length,
            sha256: createHash('sha256').update(fixtureBytes).digest('hex'),
            url: 'https://huggingface.co/example/fixture/resolve/' + '1'.repeat(40) + '/integrity.gguf'
        };
        const headers = { 'access-control-allow-origin': '*' };
        await context.route(entry.url, route => route.fulfill({ body: fixtureBytes, headers }));
        await context.route('https://localgptbymichi0403.legendarymichi.eu/models/' + entry.sha256 + '/' + entry.file,
            route => route.fulfill({ body: Buffer.from('GGUF0123456789AA'), headers }));
        const page = await context.newPage();
        await page.goto(origin + (assetsOnly ? '/' : '/install?modelCatalog=true#model-catalog'), { waitUntil: 'domcontentloaded' });
        if (!assetsOnly) await page.locator('#model-catalog [data-taco-download]').waitFor();
        assert(await page.evaluate(() => crossOriginIsolated), 'Expected an isolated setup page');
        if (!assetsOnly) {
            // The server-rendered buttons can be visible before Blazor attaches their handlers.
            await page.locator('#peanut [data-taco-origin]').filter({ hasText: origin }).waitFor({ state: 'attached' });
            await require('./setup-guide.cjs')(page, fixture);
            await require('./model-picker.cjs')(page, fixture);
        }
        const picker = page.locator(assetsOnly ? 'input[type=file]' : '#peanut [data-taco-weights]');
        await picker.setInputFiles(fixture);
        await picker.evaluate(async (input, entry) => {
            const worker = new Worker('/taco-model/model-worker.mjs', { type: 'module' });
            function run(data) {
                return new Promise((resolve, reject) => {
                    const timer = setTimeout(() => reject(new Error('Worker timeout')), 90000);
                    worker.onerror = () => { clearTimeout(timer); reject(new Error('Worker failed')); };
                    worker.onmessage = event => {
                        if (event.data.progress) return;
                        clearTimeout(timer);
                        resolve(event.data);
                    };
                    worker.postMessage(data);
                });
            }
            try {
                const download = await run({ action: 'download', ...entry });
                if (!download.status.startsWith('Saved ')) throw new Error(download.status);
                const corrupt = await run({ action: 'download', ...entry, mirror: true });
                if (!corrupt.status.includes('SHA-256 verification failed')) throw new Error('Bad mirror accepted');
                const exported = await run({ action: 'export', ...entry });
                if (await exported.exportFile?.text() !== 'GGUF0123456789AB') throw new Error('Saved bytes changed');
                await run({ action: 'remove-catalog', ...entry });
                const loaded = await run({ action: 'local', file: input.files[0], remember: true });
                if (!loaded.loaded) throw new Error(loaded.status);
                const reply = await run({ action: 'ask', context: 'Open Setup and choose Languages to edit a language catalog.' });
                if (!reply.loaded || !reply.response?.trim() || reply.response === 'The model returned an empty answer.')
                    throw new Error('Empty or missing local model reply');
                const start = {action:'ask', task:'chat', context:'Write a detailed example of a C# console program.', tokens:2,
                    contextSize:2048, allowContinuation:true, charactersPerToken:3.2};
                let section = await run(start);
                for (let i = 1; i <= 4; i++) {
                    if (!section.limited || section.usage?.generated !== i * 2 || section.usage?.context !== 2048 ||
                        section.usage?.reason !== 'length' || !(section.usage?.estimatedPrompt > 0))
                        throw new Error('Reply stopped early or lost its generation state at section ' + i);
                    if (i < 4) section = await run({...start, intent:'continue', contextSize:1024});
                }
                const direct = await run({...start, tokens:8});
                if (section.response !== direct.response) throw new Error('Continue changed the reply.');
                const smaller = await run({...start, contextSize:1024, allowContinuation:false});
                if (smaller.usage?.context !== 1024 || smaller.limited) throw new Error('Failed to restore smaller window.');
                const stale = await run({...start, intent:'continue'});
                if (stale.response || !stale.status.includes('has ended')) throw new Error('Unrelated request retained a reply.');
                const saved = await run({ action: 'saved' });
                if (!saved.loaded || !saved.status.startsWith('Saved model ready')) throw new Error(saved.status);
                const removed = await run({ action: 'forget' });
                if (!removed.status.startsWith('Saved copy removed')) throw new Error(removed.status);
                const missing = await run({ action: 'saved' });
                if (!missing.status.includes('no saved copy')) throw new Error('Saved copy still exists');
            } finally {
                worker.terminate();
            }
        }, entry);
        if (!assetsOnly) {
            await require('./taco-logs.cjs')(page);
            await require('./meeting-results.cjs')(page);
            await require('./armory.cjs')(page);
            await require('./team.cjs')(page);
        }
        console.log(assetsOnly ? 'Isolated worker assets passed.' : 'LocalGPT Install model picker passed.');
        console.log('Verified corrupt mirror rejection, export, GGUF load, CPU generation, browser storage, reload and removal.');
    } finally {
        await browser.close();
    }
}

main().catch(error => {
    console.error(error.message.slice(0, 400));
    process.exitCode = 1;
});
