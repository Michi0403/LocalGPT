// Exercise a real app in a disposable, English-language profile with no running provider.
const assert = require('node:assert/strict');

module.exports = async function setupGuide(page, fixture) {
    const plan = page.locator('#peanut [data-taco-plan]');
    const brief = plan.locator('[data-taco-brief]');
    const choose = async (label, text) => {
        console.log('Checking setup topic', label);
        await plan.getByRole('button', { name: new RegExp('^' + label.replaceAll('.', '\\.') + '$', 'i') }).click();
        await brief.filter({ hasText: text }).waitFor({ timeout: 10000 });
    };
    await page.waitForLoadState('load');
    await page.keyboard.press('F1');
    await plan.locator('summary').click();
    await brief.filter({ hasText: '11434' }).waitFor();
    await choose('LM Studio', '1234/v1');
    await choose('llama.cpp', 'llama-server');
    await choose('Teams', 'Developer prompt');
    await choose('Research', 'Researcher prompt');
    await choose('Writing', 'Editor prompt');
    await choose('Knowledge', 'reviewed fact');
    await choose('Training', 'Taco help examples');
    await choose('MCP', 'Selected servers only');
    await plan.getByRole('button', { name: 'Check saved pairings' }).click();
    await plan.getByText(/Unpaused pairings/).waitFor();
    await choose('Models & storage', 'USB sticks');
    const capacity = plan.locator('[data-taco-capacity]');
    assert.match(await capacity.innerText(), /0 \/ \d+/);
    await plan.getByRole('button', { name: 'Check this computer' }).click();
    await plan.getByText(/Select one drive/).waitFor();
    await plan.getByRole('button', { name: /GiB$/ }).first().click();
    await capacity.filter({ hasNotText: 'Manual estimate' }).waitFor();
    await plan.getByText('I plan to use a USB stick').click();
    await plan.getByText(/sustained use/).waitFor();
    const free = plan.locator('input:visible').first();
    const setFree = async value => {
        await free.fill(value);
        await free.press('Tab');
    };
    await setFree('10');
    await capacity.filter({ hasText: 'Manual estimate' }).filter({ hasText: /0 \/ \d+/ }).waitFor();
    await setFree('11');
    await capacity.filter({ hasText: 'SmolLM2' }).waitFor();
    assert.doesNotMatch(await capacity.innerText(), /Phi-4/);
    await setFree('12345');
    await capacity.filter({ hasText: 'Phi-4' }).waitFor();
    const names = (await capacity.locator('li').allTextContents()).map(label => label.split(' · ')[0]);
    assert.equal(names.length, new Set(names).size);
    assert.ok(names.length >= 10);
    await page.setViewportSize({ width: 390, height: 844 });
    const bubble = page.locator('#peanut .peanut-bubble');
    await plan.getByRole('button', { name: 'Check this computer' }).scrollIntoViewIfNeeded();
    assert.ok(await bubble.evaluate(element => element.scrollWidth <= element.clientWidth + 2), 'Narrow guide overflows');
    await page.setViewportSize({ width: 1280, height: 800 });

    // Capture only predicates, never worker inputs or generated text.
    await page.evaluate(() => {
        const original = Worker.prototype.postMessage;
        Worker.prototype.postMessage = function (message, ...rest) {
            if (message?.action === 'ask') {
                const expected = document.querySelector('[data-taco-brief]').textContent.trim();
                window.guideOnly = message.context === expected && expected.includes('USB sticks') &&
                    !/12345|12,345|sustained use|GiB/.test(expected);
            }
            return original.call(this, message, ...rest);
        };
    });
    const model = page.locator('#peanut [data-taco-model]');
    await model.locator(':scope > summary').click();
    await model.locator('[data-taco-weights]').setInputFiles(fixture);
    await model.locator('[data-taco-load]').click();
    await model.locator('[data-taco-ask]').click({ timeout: 90000 });
    const answer = model.locator('[data-taco-model-answer]');
    await answer.filter({ hasText: /\S/ }).waitFor({ state: 'attached', timeout: 90000 });
    assert.match(await page.locator('#peanut-task').innerText(), /Taco Gent/);
    await page.locator('#peanut .gent-hat:visible').waitFor();
    assert.ok(await page.locator('#peanut-tip span').count());
    assert.ok(await page.evaluate(() => window.guideOnly));
    const gent = page.locator('#peanut [data-taco-agent]');
    await gent.locator('[data-agent-simple]').click();
    await gent.locator('ol li').nth(1).waitFor({ state: 'attached', timeout: 90000 });
    assert.match(await page.locator('#peanut-task').innerText(), /Taco Gent/);
    await gent.locator('[data-agent-clear]').click();
    assert.equal(await gent.locator('ol li').count(), 0);
    assert.doesNotMatch(await page.locator('#peanut-task').innerText(), /Taco Gent/);
    await choose('Teams', 'Editor prompt');
    await answer.filter({ hasText: /^$/ }).waitFor({ state: 'attached' });
    await model.locator('[data-taco-stop]').click();
    console.log('Taco setup passed: offline topics, saved MCP counts, drive estimate, USB guidance, narrow layout and private CPU advice.');
};
