const assert = require('node:assert/strict');

// Synthetic notification delivery only. No appointments, model calls or downloads are started.
module.exports = async function checkMeetingResults(page) {
    await page.waitForFunction(() => typeof window.localGptCompanion?.meeting === 'function');
    const panel = page.locator('#peanut');
    const links = panel.locator('[data-meeting-links]');
    if (await panel.isVisible()) await panel.locator('#peanut-close').click();
    const [first, second, chat, run] = await page.evaluate(() => Array.from({length:4}, () => crypto.randomUUID()));
    const show = (...args) => page.evaluate(ids => window.localGptCompanion.meeting(...ids), args);
    const link = name => links.locator('[data-meeting-' + name + ']');
    const destination = name => link(name).getAttribute('href');
    await show('MeetingCompleted', second, chat, run);
    await links.waitFor();
    assert.equal(await destination('result'), '/schedule?eventId=' + second);
    assert.equal(await destination('chat'), '/chat?rejoinConversationId=' + chat);
    assert.equal(await destination('session'), '/chat?rejoinCouncilRunId=' + run);
    assert.equal(await link('result').getAttribute('target'), '_blank');
    const [calendar] = await Promise.all([
        page.context().waitForEvent('page'),
        link('result').click()
    ]);
    try {
        await calendar.getByText('That calendar entry is no longer available.', {exact:false}).waitFor();
        assert.equal(new URL(calendar.url()).searchParams.get('eventId'), second);
    } finally { await calendar.close(); }
    await page.bringToFront();
    await show('MeetingAttention', first, null, null);
    assert.equal(await destination('result'), '/schedule?eventId=' + first);
    assert.equal(await destination('chat'), null);
    assert.equal(await destination('session'), null);
    await show('MeetingCompleted', '/arbitrary', chat, run);
    assert.ok(await links.isHidden());
    assert.equal(await destination('result'), null);
    await panel.locator('#peanut-close').click();
    await show('MeetingCompleted', first, 'https://invalid.example/', run);
    assert.equal(await destination('chat'), null);
    await panel.locator('#peanut-close').click();
    await page.evaluate(() => window.localGptCompanion.notify('BenchmarkCompleted'));
    assert.ok(await links.isHidden());
    assert.equal(await destination('session'), null);
    await show('MeetingCompleted', second, chat, run);
    assert.ok(await links.isHidden(), 'A meeting interrupted existing guidance');
    console.log('Meeting notifications passed reverse order, missing sessions, invalid IDs and unrelated guidance.');
};
