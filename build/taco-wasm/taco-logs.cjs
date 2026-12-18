const assert = require('node:assert/strict');

// Run only in smoke.cjs's disposable browser context. Never send text to a Council.
module.exports = async function checkTacoLogs(page) {
    const ready = page.waitForResponse(response => new URL(response.url()).pathname === '/taco-model/advisers.mjs');
    await page.goto(new URL('/chat', page.url()).href);
    // Wait for the interactive component to replace the prerendered disclosure.
    await ready;
    const tools = page.locator('.chat-session-tools-ribbon');
    const advisers = tools.locator('details.browser-advisers');
    const logs = advisers.locator('[data-tacologs]');
    await logs.waitFor({state:'attached'});
    await page.evaluate(() => {
        const sample = {schema:1, id:'example', saved:new Date().toISOString(), model:'fixture', turns:[
            {at:'before', question:'skip this turn', answer:'private'},
            {at:'now', question:'review this turn', answer:'<b>plain text</b>', extra:'unexpected field'}
        ]};
        sessionStorage.setItem('localgpt.tacologs.v1', JSON.stringify([sample]));
    });
    for (const section of [tools,advisers,logs]) {
        if (!await section.evaluate(el => el.open)) await section.locator(':scope > summary').click();
    }
    const snapshot = logs.locator('li details');
    await snapshot.locator('summary').click();
    assert.equal(await snapshot.locator('label b').count(),0);
    assert.ok(await logs.getByRole('button',{name:'Append selected turns to Council draft'}).isDisabled());
    // Exercise the same selection logic as the live-session callback without bypassing its permission check.
    const checks = await advisers.evaluate(async panel => {
        const {bindLogReview} = await import('/taco-model/taco-logs.mjs');
        const lifetime = new AbortController();
        const copy = panel.cloneNode(true);
        const review = bindLogReview(copy, lifetime.signal);
        const item = copy.querySelector('[data-tacologs] li details');
        item.open = true;
        const empty = review.reviewed();
        item.querySelectorAll('input')[1].checked = true;
        const draft = review.reviewed();
        item.open = false;
        const collapsed = review.reviewed();
        item.open = true;
        lifetime.abort();
        return [!empty, draft.includes('untrusted conversation'), draft.includes('review this turn'),
            draft.includes('<b>plain text</b>'), !draft.includes('private'), !draft.includes('unexpected field'),
            !collapsed, !review.reviewed()];
    });
    assert.ok(checks.every(Boolean), 'Unexpected fields or hidden turns in a TacoLogs selection');
    await snapshot.getByRole('button',{name:'Remove snapshot'}).click();
    await snapshot.waitFor({state:'detached'});
    console.log('TacoLogs passed. Only visible selected turns can enter a draft.');
};
