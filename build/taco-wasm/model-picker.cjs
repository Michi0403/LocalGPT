// Use the companion opened by setup-guide. Keep all model requests within the test fixture.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const http = require('node:http');
const { once } = require('node:events');

module.exports = async function modelPicker(page, fixture) {
    // Stream from loopback. Embedding a 100 MiB GGUF as base64 can disconnect Chromium.
    const extra = process.env.TACO_SECOND_GGUF;
    const server = http.createServer((request, response) => {
        const path = request.url === '/first' ? fixture : request.url === '/second' ? extra : undefined;
        if (!path) {
            response.writeHead(404);
            return response.end();
        }
        response.writeHead(200, {
            'access-control-allow-origin': '*',
            'cross-origin-resource-policy': 'cross-origin',
            'content-type': 'application/octet-stream',
            'content-length': fs.statSync(path).size
        });
        fs.createReadStream(path).pipe(response);
    });
    server.listen(0, '127.0.0.1');
    await once(server, 'listening');
    const origin = 'http://127.0.0.1:' + server.address().port;
    try {
        await page.context().route(origin + '/*', route => route.continue());
        await checkPicker(page, origin, extra);
    } finally {
        server.close();
        server.closeAllConnections();
    }
};

async function checkPicker(page, origin, extra) {
    const taco = page.locator('#peanut [data-taco-model]');
    const install = page.locator('#model-catalog');
    const first = 'SmolLM2-135M-Instruct-Q4_K_M.gguf';
    const second = 'SmolLM2-135M-Instruct-Q2_K.gguf';
    const status = page.locator('#peanut [data-taco-model-status]');
    const active = page.locator('#peanut [data-taco-active]');
    const openSettings = async () => {
        if (!await taco.evaluate(el => el.open)) await taco.locator(':scope > summary').click();
    };
    await openSettings();
    const selected = file => taco.locator('[data-taco-catalog][data-file="' + file + '"]');
    const saved = (panel, file) => panel.locator('[data-taco-stored="' + file + '"]:not([hidden])');
    const headers = { 'access-control-allow-origin': '*' };
    const delivered = [];
    await page.context().route('https://localgptbymichi0403.legendarymichi.eu/models/*/' + first, route => {
        delivered.push(first);
        return route.fulfill({ status: 302, headers: { ...headers, location: origin + '/first' } });
    });
    await page.context().route('https://huggingface.co/bartowski/SmolLM2-135M-Instruct-GGUF/resolve/*/' + second, route => {
        delivered.push(second);
        return extra ? route.fulfill({ status: 302, headers: { ...headers, location: origin + '/second' } })
            : route.fulfill({ body: 'GGUF truncated', headers });
    });
    console.log('Checking the first catalog download and both saved lists');
    await taco.locator('[data-taco-empty]').waitFor();
    assert.equal(await taco.locator('[data-taco-origin]').textContent(), new URL(page.url()).origin);
    await selected(first).locator('[data-taco-mirror]').click();
    await status.filter({ hasText: 'Saved ' + first }).waitFor({ timeout: 90000 });
    for (const panel of [taco, install]) await saved(panel, first).waitFor({ state: 'attached' });
    await selected(first).locator('[data-taco-stored-badge]').waitFor();
    await taco.locator('[data-taco-percent]').filter({hasText:'100%'}).waitFor();

    const stored = selected(first);
    await stored.locator('[data-taco-verify]').click();
    await status.filter({hasText:'Verified ' + first + ' locally'}).waitFor({timeout:90000});
    assert.ok(await stored.locator('[data-taco-download]').isHidden());
    await stored.locator('[data-taco-replace]').click();
    assert.ok(await stored.locator('[data-taco-mirror]').isVisible());
    await stored.locator('[data-taco-replace]').click();
    assert.ok(await stored.locator('[data-taco-mirror]').isHidden());
    assert.deepEqual(delivered, [first]);

    console.log('Checking pointer selection over the open companion');
    const choices = taco.locator('.taco-model-choices');
    const search = choices.locator('input:not([type=hidden])');
    const fit = selected(first).locator('[data-taco-fit]');
    assert.match(await fit.innerText(), /Mobile or desktop · Taco CPU/);
    assert.match(await fit.innerText(), /CPU WebAssembly only/);
    assert.match(await fit.innerText(), /2 GiB free RAM/);
    for (const [model, device, memory] of [
        ['0.6B', 'Mobile or desktop', 3],
        ['4B', 'High-memory mobile or desktop', 5],
        ['8B', 'Desktop recommended', 7]
    ]) {
        await search.fill('Qwen3 ' + model);
        // Wait for the list filter to settle before the pointer targets a moving row.
        await choices.getByRole('option').nth(1).waitFor({ state: 'hidden' });
        await choices.getByRole('option', { name: 'Qwen3 ' + model }).click({ timeout: 10000 });
        const native = selected('Qwen3-' + model + '-Q4_K_M.gguf');
        const guidance = native.locator('[data-taco-fit]');
        await guidance.waitFor();
        const summary = await guidance.innerText();
        assert.ok(summary.includes(device + ' · Native app'));
        assert.ok(summary.includes(memory + ' GiB free RAM'));
        assert.match(summary, /no GPU or NPU.*NVIDIA CUDA.*Apple Metal.*AMD HIP.*Vulkan/);
        await guidance.locator('summary').click();
        assert.match(await guidance.innerText(), /NPU support is unverified/);
        await guidance.locator('summary').click();
        assert.equal(await native.locator('[data-taco-load-catalog], [data-taco-mirror]').count(), 0);
    }
    assert.deepEqual(delivered, [first]);
    console.log('Taco CPU and native 0.6B, 4B and 8B device guidance passed.');
    await search.fill('Q2_K');
    await choices.getByText(/SmolLM2 135M Instruct · Q4_K_M/).waitFor({ state: 'hidden' });
    // Exercise pointer hit testing instead of forcing a click through the companion.
    await choices.getByRole('option', { name: /SmolLM2 135M Instruct.*Q2_K/ }).click({ timeout: 10000 });
    await selected(second).waitFor();
    await selected(second).locator('[data-taco-stored-badge]').waitFor({ state: 'hidden' });
    await selected(second).locator('[data-taco-download]').click();
    await taco.locator('[data-taco-download]:enabled').waitFor({ state:'attached', timeout: 90000 });
    if (extra) {
        await status.filter({ hasText: 'Saved ' + second }).waitFor({ timeout: 90000 });
        for (const panel of [taco, install]) await saved(panel, second).waitFor({ state: 'attached' });
        await selected(second).locator('[data-taco-load-catalog]').click();
        await status.filter({hasText:second + ' ready'}).waitFor({ timeout: 90000 });
        await active.filter({hasText:second}).waitFor();
        // A spoken turn makes changing models refresh the bubble during teardown.
        await page.locator('#peanut [data-taco-prompt]').fill('Hello. Can you help me get started?');
        await page.locator('#peanut [data-agent-send]').click();
        await page.locator('#peanut [data-agent-history] li').nth(1).waitFor({state:'attached', timeout:90000});
        assert.match(await page.locator('#peanut-task').innerText(), /Taco Gent/);
        const agent = page.locator('#peanut [data-taco-agent]');
        const history = agent.locator('[data-agent-history]');
        await agent.locator('[data-agent-short]').click();
        await history.locator('summary').click();
        // Do not touch the user's clipboard. Verify the text handed to the browser.
        await page.evaluate(() => Object.defineProperty(navigator, 'clipboard', {
            configurable: true, value: {writeText: async value => { window.fixtureTranscript = value; }}
        }));
        await history.locator('[data-agent-copy]').click();
        assert.ok(await history.locator('li').evaluateAll(lines =>
            lines.length === 2 && lines.every(line => window.fixtureTranscript.includes(line.textContent))));
        await page.evaluate(() => { delete navigator.clipboard; delete window.fixtureTranscript; });
        await history.locator('[data-agent-save]').click();
        await agent.locator('[data-agent-status]').filter({hasText:'Snapshot saved'}).waitFor();
        assert.ok(await history.locator('[data-agent-copy]').isEnabled());
        // Keep the open conversation anchored to the viewport as the window changes size.
        const checkPopup = async (width, height) => {
            await page.setViewportSize({width, height});
            const bounds = await page.locator('#peanut').evaluate(panel => {
                const container = panel.getBoundingClientRect();
                const bubble = panel.querySelector('.peanut-bubble');
                const face = panel.querySelector('#taco-poke');
                const popup = bubble.getBoundingClientRect();
                const icon = face.getBoundingClientRect();
                const center = r => r.top + r.height / 2;
                return {
                    visible: [container, popup, icon].every(r => r.width > 0 && r.height > 0 &&
                        r.left >= 0 && r.top >= 0 && r.right <= innerWidth && r.bottom <= innerHeight),
                    aligned: icon.right <= popup.left && Math.abs(center(icon) - center(popup)) <= 1,
                    clickable: face.contains(document.elementFromPoint(icon.left + icon.width / 2, center(icon))),
                    overflow: bubble.scrollWidth - bubble.clientWidth,
                    panelWidth: container.width, width: popup.width
                };
            });
            assert.ok(bounds.visible && bounds.aligned && bounds.clickable && bounds.overflow <= 1,
                `Taco popup at ${width} × ${height}: ${JSON.stringify(bounds)}`);
            return bounds;
        };
        assert.ok((await checkPopup(3840, 2040)).width > 750);
        const desktop = await checkPopup(1440, 850);
        const tablet = await checkPopup(820, 960);
        assert.ok(desktop.width > 700 && tablet.width > 480);
        assert.ok(desktop.panelWidth > tablet.panelWidth && tablet.panelWidth > 600);
        await checkPopup(668, 360);
        await checkPopup(390, 844);
        await checkPopup(1280, 720);
        await openSettings();
    } else {
        await status.filter({ hasText: /size|length|incomplete|catalog|digest/i }).waitFor();
        assert.equal(await saved(taco, second).count(), 0);
    }

    assert.deepEqual(delivered, [first, second]);
    await page.setViewportSize({ width: 390, height: 844 });
    await taco.locator('[data-taco-refresh]').click();
    await taco.locator('[data-taco-library] summary').click();
    await saved(taco, first).locator('[data-taco-choose]').click();
    await selected(first).locator('[data-taco-stored-badge]').waitFor();
    if (extra) await taco.locator('[data-taco-running]').filter({hasText:second}).waitFor();
    await saved(taco, first).locator('[data-taco-switch]').click();
    await status.filter({hasText:first + ' ready'}).waitFor({ timeout: 90000 });
    await active.filter({hasText:first}).waitFor();
    assert.ok(await page.locator('#peanut [data-taco-prompt]').isVisible());
    assert.equal(await page.locator('#peanut [data-agent-history] li').count(), 0);
    await taco.locator('[data-taco-running]').filter({hasText:first}).waitFor({state:'attached'});
    assert.ok(await page.locator('#peanut .peanut-bubble').evaluate(el => el.scrollWidth <= el.clientWidth + 2),
        'Narrow Taco conversation overflows');
    await openSettings();
    assert.equal(await search.inputValue(), '');
    assert.ok(await fit.evaluate(el => el.scrollWidth <= el.clientWidth + 2),
        'Narrow device guidance overflows');
    assert.ok(await page.locator('#peanut .peanut-bubble').evaluate(el => el.scrollWidth <= el.clientWidth + 2),
        'Narrow model library overflows');
    if (extra) {
        assert.ok(await page.locator('#peanut [data-agent-copy]').isDisabled());
        assert.equal(await page.locator('#peanut [data-agent-short]').getAttribute('aria-pressed'),'true');
        await saved(taco, second).locator('[data-taco-choose]').click();
        await selected(second).locator('[data-taco-stored-badge]').waitFor();
    }
    await page.setViewportSize({ width: 1280, height: 800 });
    await page.reload({ waitUntil: 'load' });
    await saved(install, first).waitFor({ state: 'attached' });
    if (extra) {
        await saved(install, second).waitFor({ state: 'attached' });
        await selected(second).waitFor({state:'attached'});
        assert.ok(await page.locator('#peanut [data-taco-agent]').evaluate(el => el.hidden));
    }
    assert.deepEqual(delivered, [first, second]);
    console.log('Taco model picker passed: pointer selection, two attempts, narrow re-selection and saved files after reload.');
}
