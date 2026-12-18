// Run only against an isolated LocalGPT profile. No benchmark or model is started.
const {chromium} = require('playwright-core');
const assert = require('node:assert/strict');

async function check(origin) {
    assert.match(origin ?? '', /^http:\/\/127\.0\.0\.1:\d{1,5}$/);
    const browser = await chromium.launch({channel:process.env.TACO_BROWSER || 'chrome',
        headless:true, args:['--disable-background-networking']});
    try {
        const context = await browser.newContext({serviceWorkers:'block', viewport:{width:1440,height:940},
            reducedMotion:'reduce', locale:'en-US'});
        await context.route('**/*', route =>
            new URL(route.request().url()).origin === origin ? route.continue() : route.abort());
        const page = await context.newPage();
        page.setDefaultTimeout(14000);
        await page.goto(origin + '/install?training=true#training', {waitUntil:'domcontentloaded'});
        await page.locator('html.localgpt-interactive-ready').waitFor();
        const studio = page.locator('.training-home');
        const click = async label => studio.getByText(label, {exact:true}).first().click();
        await click('NUTS role assessment');
        const panel = studio.locator('.conversation-practice');
        await panel.locator('summary').click();
        const feedback = panel.getByRole('status');
        const choose = async (group, option) => {
            const button = panel.locator(group + ' button').nth(option);
            await button.click();
            await button.locator('xpath=self::*[@aria-pressed="true"]').waitFor();
        };
        const fit = () => panel.evaluate(node =>
            [node, ...node.querySelectorAll('button')].every(el => el.scrollWidth <= el.clientWidth + 2));
        const score = async (finding, reply, expected) => {
            await choose('.findings', finding);
            await choose('.alternatives', reply);
            await click('Review my choices');
            await feedback.getByText(expected,{exact:true}).waitFor();
        };
        assert.ok(await panel.getByRole('button',{name:'Review my choices'}).isDisabled());
        await score(1,0,'Compare your choices with the review.');
        await score(0,1,'Both choices match.');
        await panel.locator('li').filter({hasText:'Revisit'}).waitFor();
        assert.ok(await fit(), 'Wide layout overflow');
        await page.setViewportSize({width:390,height:844});
        await click('Next example');
        await panel.getByText('A message written in anger',{exact:true}).waitFor();
        assert.ok(await fit(), 'Phone layout overflow');
        await score(1,0,'Both choices match.');
        await click('Previous example');
        await feedback.getByText('Both choices match.',{exact:true}).waitFor();
        await panel.locator('li').filter({hasText:'Revisit'}).waitFor();
        assert.equal(await panel.locator('li').count(),2);
        console.log('PASS offline review, retained first attempt, corrected reply and live resize');
        await page.setViewportSize({width:1440,height:940});
        await click('Open conversation comparison');
        const editor = studio.locator('.nuts-scenario-editor');
        await editor.locator('.scenario-advanced summary').click();
        const json = editor.locator('.scenario-advanced textarea').first();
        const read = async id => {
            await page.waitForFunction(value => document.querySelector('.training-home .scenario-advanced textarea')?.value.includes(value), id);
            const definition = JSON.parse(await json.inputValue());
            assert.equal(definition.scenarioId,id);
            assert.equal(definition.heldOut,false);
            assert.equal(definition.cases.length,12);
            assert.ok(definition.cases.every(c => c.role === 'Council participant' && c.teamKey === 'general'));
            return definition;
        };
        const original = '026626da-3446-4474-a193-88f573875180';
        const practice = await read(original);
        await click('Open follow-up comparison');
        const follow = await read('1b05f9fd-f5eb-467b-a1ac-bcaeed38ea89');
        assert.ok(!follow.cases.some(c => practice.cases.some(p => p.prompt === c.prompt)));
        await click('Swap with previous draft · ' + practice.name);
        assert.deepEqual(await read(original),practice);
        console.log('PASS two distinct scenario drafts with 12 cases each and restored prior draft');
        const guided = studio.locator('.practice').filter({hasText:'Guided practice'});
        await guided.locator('summary').click();
        await click('Check EF Core in memory');
        await guided.getByText(/^Tenant isolation verified/).waitFor();
        await click('Check a copy with ACORN');
        await guided.getByText(/^ACORN corrected/).waitFor();
        console.log('PASS existing EF Core and ACORN exercises');
    } finally { await browser.close(); }
}

check(process.argv[2]).catch(error => {
    console.error(error.message.slice(0,380));
    process.exitCode = 1;
});
