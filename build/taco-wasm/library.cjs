// Opt-in integration test. Use an isolated, English LocalGPT fixture and an empty disposable Edge profile.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { chromium } = require('playwright-core');

const origin = process.argv[2];
assert.match(origin ?? '', /^http:\/\/127\.0\.0\.1:\d{1,5}$/);
const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'taco-library-'));
const models = ['SmolLM2-135M-Instruct-Q5_K_M.gguf', 'SmolLM2-360M-Instruct-Q4_K_M.gguf'];
const mirror = 'https://localgptbymichi0403.legendarymichi.eu/models/';
const received = [];

async function importCase(panel, status, reopen) {
    const field = panel.locator('[data-taco-weights]');
    const selected = panel.locator('[data-taco-import-name]');
    if (!reopen) {
        const keep = panel.locator('[data-taco-remember]');
        await keep.click();
        assert.equal(await keep.getAttribute('aria-pressed'),'true');
        for (const [index, model] of models.entries()) {
            await field.evaluate(async (input, [model, index]) => {
                const dir = await (await navigator.storage.getDirectory()).getDirectoryHandle('localgpt-taco');
                const file = await (await (await dir.getDirectoryHandle('catalog')).getFileHandle(model)).getFile();
                if (index === 0) {
                    const old = await dir.getFileHandle('helper.gguf', {create:true});
                    await file.stream().pipeTo(await old.createWritable());
                }
                const selection = new DataTransfer();
                selection.items.add(new File([file], 'local-model.gguf'));
                input.files = selection.files;
                input.dispatchEvent(new Event('change', { bubbles:true }));
            }, [model, index]);
            await panel.locator('[data-taco-load]').click();
            await selected.filter({hasText: '/ ' + (index + 2) + ' · local-model'}).waitFor({timeout:90000});
            assert.match(await status.innerText(), /Saved in this browser/);
        }
        console.log('Saved two different same-name imports alongside the legacy copy.');
    } else {
        await selected.filter({hasText:'/ 3 ·'}).waitFor();
        const seen = new Set();
        for (let i=0; i<3; i++) {
            seen.add((await selected.innerText()).split(' · ').slice(1).join(' · '));
            await panel.locator('[data-taco-reload]').click();
            await status.filter({hasText:'Saved model ready'}).waitFor({timeout:90000});
            if(i!==2) await panel.locator('[data-taco-next]').click();
        }
        assert.equal(seen.size,3);
        await panel.locator('[data-taco-forget]').click();
        await selected.filter({hasText:'/ 2 ·'}).waitFor();
        await panel.locator('[data-taco-reload]').click();
        await status.filter({hasText:'Saved model ready'}).waitFor({timeout:90000});
        console.log('Loaded all three offline, removed one and reloaded a remaining import.');
    }
}

async function run(offline) {
    const browser = await chromium.launchPersistentContext(profile, {
        channel: process.env.TACO_BROWSER || 'msedge', headless: true,
        serviceWorkers: 'block', args: ['--disable-background-networking'],
        viewport: {width: 1440, height: 950}
    });
    try {
        await browser.route('**/*', route => {
            const url = new URL(route.request().url());
            if (url.origin === origin) return route.continue();
            if (!offline && url.href.startsWith(mirror) && models.includes(url.pathname.split('/').pop())) {
                received.push(url.pathname.split('/').pop());
                return route.continue();
            }
            return route.abort();
        });
        const page = await browser.newPage();
        const errors = [];
        page.on('pageerror', e => errors.push(e.name));
        page.setDefaultTimeout(25000);
        await page.goto(origin + '/install?modelCatalog=true#model-catalog', {waitUntil:'domcontentloaded'});
        const install = page.locator('#model-catalog [data-taco-picker]');
        await install.locator('[data-taco-catalog]').waitFor();
        await install.locator('[data-taco-count]').filter({hasText:/\d+ ·/}).waitFor({state:'attached'});
        await page.locator('body').press('F1');
        const panel = page.locator('#peanut [data-taco-model]');
        await panel.locator('summary').first().click();
        const picker = panel.locator('[data-taco-picker]');
        const catalog = picker.locator('[data-taco-catalog]');
        const status = panel.locator('[data-taco-model-status]');
        const stored = name => picker.locator('[data-taco-stored="' + name + '"]');
        const choose = async (label, file) => {
            const field = picker.getByRole('combobox');
            await field.locator('../..').locator('button').last().click();
            await page.getByRole('option').filter({hasText:label}).first().click();
            await picker.locator('[data-taco-catalog][data-file="' + file + '"]').waitFor();
        };
        const load = async name => {
            await catalog.locator('[data-taco-load-catalog]').click();
            await status.filter({hasText: name + ' ready'}).waitFor({ timeout: 90000 });
        };
        if (!offline) {
            for (let i=0; i<models.length; i++) {
                await choose(i ? /360M.*Q4_K_M/ : /135M.*Q5_K_M/, models[i]);
                await catalog.locator('[data-taco-mirror]').click();
                const transfer = picker.locator('[data-taco-transfer]');
                await transfer.waitFor();
                await transfer.locator('[data-taco-percent]').filter({hasText:/^[1-9]\d?%$/}).waitFor({timeout: 95000});
                await transfer.locator('[role="progressbar"][aria-valuenow]:not([aria-valuenow="0"])').waitFor();
                assert.match(await transfer.locator('[data-taco-transfer-size]').innerText(), /MiB \/ .* MiB/);
                await transfer.locator('[data-taco-percent]').filter({hasText:'100%'}).waitFor({timeout: 240000});
                await stored(models[i]).waitFor({state:'attached'});
                await install.locator('[data-taco-count]').filter({hasText:(i+1) + ' ·'}).waitFor({state:'attached'});
                await load(models[i]);
                console.log('Installed and loaded', models[i]);
            }
            await importCase(panel, status, false);
        } else {
            await importCase(panel, status, true);
            await picker.locator('[data-taco-count]').filter({hasText:'2 ·'}).waitFor();
            await picker.locator('[data-taco-library] summary').click();
            for (const name of models) {
                await stored(name).getByRole('button').click();
                await picker.locator('[data-taco-catalog][data-file="' + name + '"]').waitFor();
                await load(name);
            }
            await catalog.locator('[data-taco-remove-catalog]').click();
            await picker.locator('[data-taco-count]').filter({hasText:'1 ·'}).waitFor();
            await stored(models[1]).waitFor({state:'hidden'});
            await stored(models[0]).getByRole('button').click();
            await load(models[0]);
            console.log('Retained both after restart. Switched offline, removed one and reloaded the other.');
        }
        await page.setViewportSize({width:390, height:844});
        const bubble = page.locator('#peanut .peanut-bubble');
        assert(await bubble.evaluate(e => e.scrollWidth <= e.clientWidth + 2), 'Narrow picker overflows');
        assert.deepEqual(errors, []);
    } finally { await browser.close(); }
}

(async () => {
    try {
        await run(false);
        await run(true);
        assert.deepEqual(received, models);
    } finally {
        fs.rmSync(profile, {recursive:true, force:true});
    }
})().catch(error => { console.error(error.message.slice(0, 360)); process.exitCode = 1; });
