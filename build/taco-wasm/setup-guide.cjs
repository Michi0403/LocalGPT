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
                window.freshQuestion = !message.previous;
                window.tacoIntent = message.intent;
                window.continuation = !!message.previous &&
                    message.previous.question === document.querySelector('[data-taco-question] span').textContent &&
                    message.previous.reply === document.getElementById('peanut-tip').textContent;
            }
            return original.call(this, message, ...rest);
        };
    });
    const model = page.locator('#peanut [data-taco-model]');
    await model.locator(':scope > summary').click();
    await model.locator('[data-taco-weights]').setInputFiles(fixture);
    await model.locator('[data-taco-load]').click();
    const dialog = bubble.locator('[data-taco-dialog]');
    const question = bubble.locator('[data-taco-question]:not([hidden]) span');
    const answer = bubble.locator('#peanut-tip');
    const prompt = dialog.locator('[data-taco-prompt]');
    await dialog.locator('[data-taco-active]').filter({hasText:/\.gguf/i}).waitFor({timeout:90000});
    assert.ok(!await model.evaluate(el => el.open));
    await dialog.locator('[data-taco-ask]').click();
    await question.filter({hasText:'Ask for a next step'}).waitFor({timeout:90000});
    await bubble.locator('#peanut-task').filter({hasText:'Weaponized Taco · Local AI'}).waitFor();
    await answer.locator('.spoken').waitFor({timeout:10000});
    assert.ok(await page.evaluate(() => window.guideOnly && window.freshQuestion && window.tacoIntent === 'next'));
    await bubble.locator('#peanut-replay').click();
    await answer.locator('.spoken').waitFor({timeout:10000});
    await dialog.locator('[data-taco-follow="simple"]').waitFor();
    await dialog.locator('[data-taco-follow="example"]').click();
    await question.filter({hasText:'Give an example'}).waitFor({timeout:90000});
    assert.ok(await page.evaluate(() => window.guideOnly && window.continuation && window.tacoIntent === 'example'));
    const limited = (await bubble.locator('[data-taco-model-status]').textContent()).includes('96-token');
    assert.equal(await dialog.locator('[data-taco-follow="continue"]').isVisible(), limited);
    if (limited) {
        const start = (await answer.textContent()).slice(0, 60);
        await dialog.locator('[data-taco-follow="continue"]').click();
        await page.waitForFunction(() => window.tacoIntent === 'continue' &&
            !document.querySelector('[data-taco-prompt]').disabled, null, {timeout:90000});
        assert.ok((await answer.textContent()).startsWith(start), 'Continuation lost the first part');
        assert.ok((await question.textContent()).includes('Give an example'), 'Continuation replaced the original question');
        console.log('Resumed a paused model reply in place.');
    }
    // Headless hosts need no installed speech pack. A remote-only list must never enable reading.
    const read = dialog.locator('[data-taco-read]');
    await page.evaluate(() => {
        const lang = document.documentElement.lang || navigator.language;
        const remote = {localService:false, lang};
        const local = {localService:true, lang};
        window.SpeechSynthesisUtterance = class { constructor(text) { this.text = text; } };
        speechSynthesis.getVoices = () => [remote];
        window.spokenParts = [];
        speechSynthesis.speak = request => {
            window.spokenParts.push({request, local:request.voice === local});
        };
        speechSynthesis.cancel = () => { window.stoppedReading = true; };
        window.offerDeviceVoice = () => {
            speechSynthesis.getVoices = () => [remote, local];
            speechSynthesis.dispatchEvent(new Event('voiceschanged'));
        };
        speechSynthesis.dispatchEvent(new Event('voiceschanged'));
    });
    await read.waitFor({state:'hidden'});
    await page.evaluate(() => window.offerDeviceVoice());
    await page.setViewportSize({width:390, height:844});
    await read.click();
    assert.ok(await page.evaluate(() => {
        const parts = window.spokenParts;
        const reply = document.getElementById('peanut-tip').textContent;
        let spoken = '';
        for (let i = 0; i < parts.length && i < 300; i++) {
            const {request, local} = parts[i];
            if (!local || request.rate < .8 || request.rate > 1.2 || request.pitch < .8 || request.pitch > 1.2) return false;
            spoken += request.text;
            if (spoken === reply) return true;
            request.onend();
        }
        return false;
    }));
    assert.ok(await bubble.evaluate(el => el.scrollWidth <= el.clientWidth + 2), 'Narrow follow-up controls overflow');
    await read.filter({hasText:'Stop reading'}).click();
    assert.ok(await page.evaluate(() => window.stoppedReading));
    const voice = bubble.locator('.peanut-voice');
    await page.evaluate(() => { window.stoppedReading = false; });
    await read.click();
    await voice.click();
    assert.ok(await read.isDisabled() && await page.evaluate(() => window.stoppedReading));
    assert.ok(await page.evaluate(() => {
        const before = window.spokenParts.length;
        window.spokenParts.at(-1).request.onend();
        return window.spokenParts.length === before;
    }), 'Late voice completion restarted muted speech');
    await voice.click();
    assert.ok(await read.isEnabled());
    await page.setViewportSize({width:1280, height:800});
    await dialog.locator('[data-taco-reset]').click();
    await question.waitFor({state:'hidden'});
    assert.ok(!(await bubble.locator('[data-taco-model-status]').textContent()).includes('token'));
    await prompt.fill('How do I choose a drive?');
    await prompt.press('Enter');
    await question.filter({hasText:'How do I choose a drive?'}).waitFor({timeout:90000});
    assert.ok(await page.evaluate(() => window.guideOnly && window.freshQuestion && !window.tacoIntent));
    assert.equal(await prompt.inputValue(), '');
    await choose('Teams', 'Editor prompt');
    await question.waitFor({state:'hidden'});
    assert.ok(!await bubble.locator('#peanut-task').evaluate(el => el.textContent.includes('Local AI')));
    await dialog.locator('[data-taco-stop]').click();
    await dialog.waitFor({state:'hidden'});
    console.log('Taco conversation passed: highlighted reply, Replay, device speech fixture, contextual follow-up, reset, typed question, topic change and unload.');
    console.log('Taco setup passed: offline topics, saved MCP counts, drive estimate, USB guidance, narrow layout and private CPU advice.');
};
