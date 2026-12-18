// Use the disposable --companion profile after it has shut down and LocalGPT has reopened it.
// No models, appointments or external requests are started by this test.
const { chromium } = require('playwright-core');
const assert = require('node:assert/strict');

async function check(origin) {
    assert.match(origin ?? '', /^http:\/\/127\.0\.0\.1:\d{1,5}$/);
    const browser = await chromium.launch({channel:process.env.TACO_BROWSER || 'chrome',
        headless:true, args:['--disable-background-networking']});
    try {
        const context = await browser.newContext({acceptDownloads:true, serviceWorkers:'block', locale:'en-US'});
        await context.route('**/*', route =>
            new URL(route.request().url()).origin === origin ? route.continue() : route.abort());
        const page = await context.newPage();
        await page.goto(origin + '/schedule');
        const title = 'Offline meeting history check';
        const row = page.locator('.activity-line').filter({hasText:title});
        await row.getByRole('button',{name:title, exact:true}).click();
        const result = page.locator('.calendar-result').filter({hasText:title});
        await result.waitFor();
        await result.getByText('File unavailable · removed.zip', {exact:true}).waitFor();
        await result.getByText(/Report unavailable or changed · .*\.xlsx/).waitFor();
        assert.equal(await result.locator('a[href*="removed-"]').count(), 0);
        const file = result.locator('a[download][href^="/__artifacts/council/"]');
        const path = await file.getAttribute('href');
        const id = /^\/__artifacts\/council\/sample-([0-9a-f]{32})\.cs$/.exec(path)?.[1];
        assert.ok(id);
        const missing = await context.request.get(origin + '/__artifacts/council/removed-' + id + '.zip');
        assert.equal(missing.status(), 404);
        const download = async (item, expected) => {
            const [receipt] = await Promise.all([page.waitForEvent('download'), item.click()]);
            const chunks = [];
            for await (const chunk of await receipt.createReadStream()) chunks.push(chunk);
            assert.ok(Buffer.concat(chunks).equals(Buffer.from(expected)), 'Unexpected download content');
            await receipt.delete();
        };
        await download(file, '// Offline calendar sample 742\n');
        await download(result.locator('a[download$=".json"]'), '{"sample":742}');
        console.log('Passed two download readbacks alongside missing files.');
        for (const [label, key] of [['Open saved conversation','rejoinConversationId'], ['Open Council session','rejoinCouncilRunId']]) {
            const link = result.getByRole('link', {name:label, exact:true});
            const href = await link.getAttribute('href');
            assert.ok(href.startsWith('/chat?' + key + '='));
            if (key === 'rejoinCouncilRunId') assert.equal(href.split('=')[1].replaceAll('-',''),id);
            await link.click();
            await page.waitForURL(origin + href);
            const answer = page.locator('#localgpt-chat-host')
                .getByText('Orchard folder 742 is the scheduled sample.', {exact:false}).first();
            await answer.waitFor();
            await page.reload();
            await answer.waitFor();
            await page.goto(origin + '/schedule');
            await row.getByRole('button',{name:title, exact:true}).click();
            await result.waitFor();
            console.log('Passed saved result and reload for ' + key);
        }
        await page.reload();
        await row.locator('.state.Completed').waitFor();
        assert.equal(await row.count(),1);
    } finally { await browser.close(); }
}

check(process.argv[2]).catch(error => {
    console.error(error.message.slice(0,320));
    process.exitCode = 1;
});
