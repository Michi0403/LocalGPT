// Run against a disposable LocalGPT profile. No remote requests or model downloads.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const { createHash } = require('node:crypto');
const { chromium } = require('playwright-core');

async function smoke() {
    const [, , origin, fixture] = process.argv;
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
        const page = await context.newPage();
        await page.goto(origin + '/install?modelCatalog=true#model-catalog', { waitUntil: 'domcontentloaded' });
        await page.locator('#model-catalog [data-taco-download]').waitFor();
        assert(await page.evaluate(() => crossOriginIsolated), 'Expected an isolated setup page');
        await page.locator('#peanut [data-taco-weights]').setInputFiles(fixture);
        await page.locator('#peanut [data-taco-weights]').evaluate(async input => {
            const worker = new Worker('/taco-model/model-worker.mjs', { type: 'module' });
            function run(data) {
                return new Promise((resolve, reject) => {
                    const timer = setTimeout(() => reject(new Error('Worker timeout')), 90000);
                    worker.onerror = () => { clearTimeout(timer); reject(new Error('Worker failed')); };
                    worker.onmessage = event => { clearTimeout(timer); resolve(event.data); };
                    worker.postMessage(data);
                });
            }
            try {
                const loaded = await run({ action: 'local', file: input.files[0], remember: true });
                if (!loaded.loaded) throw new Error(loaded.status);
                const reply = await run({ action: 'ask', context: 'Open Setup and choose Languages to edit a language catalog.' });
                if (!reply.loaded || !reply.response?.trim() || reply.response === 'The model returned an empty answer.')
                    throw new Error('Empty or missing local model reply');
                const saved = await run({ action: 'saved' });
                if (!saved.loaded || !saved.status.startsWith('Saved model ready')) throw new Error(saved.status);
                const removed = await run({ action: 'forget' });
                if (!removed.status.startsWith('Saved copy removed')) throw new Error(removed.status);
                const missing = await run({ action: 'saved' });
                if (!missing.status.includes('no saved copy')) throw new Error('Saved copy still exists');
            } finally {
                worker.terminate();
            }
        });
        console.log('Passed isolated model picker, GGUF load, CPU generation, browser storage, reload and removal.');
    } finally {
        await browser.close();
    }
}

smoke().catch(error => {
    console.error(error.message.slice(0, 400));
    process.exitCode = 1;
});
