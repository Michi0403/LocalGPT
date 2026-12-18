const assert = require('node:assert/strict');

// Run in the isolated companion profile without invoking a tool or sending model input.
module.exports = async function checkArmory(page) {
    await page.waitForFunction(() => typeof window.localGptCompanion?.notify === 'function');
    const panel = page.locator('#peanut');
    const menu = panel.locator('#taco-armory');
    const toggle = panel.locator('[data-armory-toggle]');
    const face = panel.locator('#taco-poke');
    const ready = () => page.waitForFunction(() => !document.querySelector('#peanut').hasAttribute('data-trick'));
    const prop = key => menu.locator('[data-prop="' + key + '"]');
    const visible = async () => {
        await menu.waitFor();
        assert.equal(await toggle.getAttribute('aria-expanded'), 'true');
        assert.equal(await menu.locator('[aria-pressed=true]').count(), 1);
        assert.ok(await panel.locator('.peanut-bubble').evaluate(el =>
            el.scrollWidth <= el.clientWidth + 1 && el.getBoundingClientRect().top >= 0 &&
            el.getBoundingClientRect().bottom <= innerHeight + 1));
    };
    if (await panel.isVisible()) await panel.locator('#peanut-close').click();
    await page.evaluate(() => window.localGptCompanion.notify('Scratch','Mild'));
    await toggle.waitFor();
    await toggle.focus();
    await ready();
    assert.ok(await menu.isHidden(), 'Notification opened Armory');
    await face.click();
    await ready();
    assert.ok(await menu.isHidden(), 'Tap opened Armory');

    const bounds = await face.boundingBox();
    const x = bounds.x + bounds.width/2, y = bounds.y + bounds.height/2;
    await page.mouse.move(x, y);
    await page.mouse.down();
    await page.mouse.move(x+92, y-32, {steps:6});
    assert.equal(await panel.getAttribute('data-trick'), 'tug');
    await page.mouse.up();
    assert.ok(await menu.isHidden(), 'Chooser opened before the reaction finished');
    await visible();
    assert.equal(await panel.getAttribute('data-trick'), null);
    await page.keyboard.press('Escape');
    assert.ok(await menu.isHidden() && await panel.isVisible());
    assert.ok(await toggle.evaluate(el => el === document.activeElement));
    await page.mouse.move(x, y);
    await page.mouse.down();
    await page.mouse.move(x+92, y-32, {steps:5});
    await page.setViewportSize({width:820,height:930});
    await page.mouse.up();
    await ready();
    assert.ok(await menu.isHidden(), 'Canceled drag opened Armory');

    for (const key of ['Pencil','Brush','Palette','Camera','Projector','Ruler','Magnifier']) {
        await toggle.press('Enter');
        await visible();
        await prop(key).click();
        assert.ok(await menu.isHidden());
        assert.equal(await panel.getAttribute('data-equipped'), key);
        assert.equal(await panel.getAttribute('data-trick'), null);
        assert.ok(await face.locator('canvas').isVisible());
        await face.click();
        await page.locator('.taco-crack[data-mark="' + key + '"]').first().waitFor();
        await ready();
        assert.ok(await menu.isHidden());
        assert.equal(await panel.getAttribute('data-equipped'), key);
    }
    // Hold the companion open until the last cosmetic mark has faded.
    await toggle.press('Enter');
    await visible();
    await page.waitForFunction(() => !document.querySelector('.taco-crack'));
    await page.emulateMedia({reducedMotion:'reduce'});
    for (const size of [{width:390,height:844}, {width:668,height:360}, {width:1440,height:940}]) {
        await page.setViewportSize(size);
        await visible();
    }
    await menu.locator('[data-prop-close]').click();
    await face.click();
    assert.equal(await panel.getAttribute('data-trick'), null);
    await toggle.press('Enter');
    await prop('Noodle').press('Enter');
    assert.equal(await panel.getAttribute('data-equipped'), null);
    assert.ok(await face.locator('canvas').isHidden());
    await toggle.click();
    await menu.locator('[data-prop-help]').click();
    assert.ok(await menu.isHidden());
    await panel.locator('#peanut-close').click();
    await page.emulateMedia({reducedMotion:'no-preference'});
    console.log('Armory passed pull, cancellation, tap, seven props, restoration, keyboard and reduced motion.');
};
