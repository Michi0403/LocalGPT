const assert = require('node:assert/strict');

// node build/taco-wasm/armory.cjs checks the production geometry without an app or browser profile.
if (require.main === module) {
    import('../../src/LocalGPT/wwwroot/js/taco-armory.js').then(({wheelLayout}) => {
        assert.equal(wheelLayout(50,50,390,844,0,66), null);
        assert.equal(wheelLayout(40,40,120,600,8,66), null);
        const desktop = wheelLayout(2394,1469.5,3016,1680,8,202.5);
        assert.equal(desktop.hit(2394,1222), 0, 'allow a small overshoot when returning to the noodle');
        assert.equal(desktop.hit(2394,1170), -1, 'release beyond the wheel');
        let hits = 0;
        for (const [w,h,size] of [[320,568,60],[390,844,66],[668,360,80],[1440,940,150],[3840,2160,162]]) {
            for (const x of [40,w/2,w-40]) for (const y of [40,h/2,h-40]) {
                for (const count of [1,2,3,7,8,12,16]) {
                    const ring = wheelLayout(x,y,w,h,count,size);
                    assert.equal(ring.slots.length, count);
                    assert.equal(ring.hit(ring.cx,ring.cy), -1);
                    assert.equal(ring.hit(0,0), -1);
                    assert.ok(Math.min(ring.cx,w-ring.cx,ring.cy,h-ring.cy) >= ring.radius);
                    ring.slots.forEach(({x,y}, index) => {
                        assert.equal(ring.hit(x,y), index);
                        hits++;
                    });
                }
            }
        }
        console.log('Armory wheel geometry passed for', hits, 'slot centers.');
    });
}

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
        assert.equal(await menu.locator('[data-prop][aria-pressed=true]').count(), 1);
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

    const ring = page.locator('.taco-wheel');
    const pull = async () => {
        const bounds = await face.boundingBox();
        const x = bounds.x + bounds.width/2, y = bounds.y + bounds.height/2;
        await page.mouse.move(x, y);
        await page.mouse.down();
        await page.mouse.move(x+60, y-8, {steps:6});
        await ring.waitFor();
    };
    await pull();
    assert.equal(await ring.locator('[data-slot]').count(), await menu.locator('[data-prop]').count());
    const brush = ring.locator('[data-slot="Brush"]');
    const target = await brush.boundingBox();
    await page.mouse.move(target.x+target.width/2, target.y+target.height/2);
    await brush.and(page.locator('.aimed')).waitFor();
    await page.mouse.up();
    await ready();
    assert.equal(await panel.getAttribute('data-equipped'), 'Brush');
    assert.ok(await menu.isHidden() && await ring.isHidden());
    await toggle.click();
    await menu.locator('.taco-wheel-options summary').click();
    const option = menu.locator('[data-wheel-prop="Brush"]');
    await option.click();
    await menu.locator('[data-prop-close]').click();
    await pull();
    assert.equal(await brush.count(), 0);
    await page.mouse.move(2, 2);
    assert.equal(await panel.getAttribute('data-trick'), 'tug');
    await page.mouse.up();
    assert.ok(await menu.isHidden(), 'Chooser opened before the reaction finished');
    await visible();
    assert.equal(await panel.getAttribute('data-trick'), null);
    await option.click();
    await menu.locator('.taco-wheel-options summary').click();
    await page.keyboard.press('Escape');
    assert.ok(await menu.isHidden() && await panel.isVisible());
    assert.ok(await toggle.evaluate(el => el === document.activeElement));
    await pull();
    await page.setViewportSize({width:820,height:930});
    await page.mouse.up();
    await ready();
    assert.ok(await menu.isHidden() && await ring.isHidden(), 'Canceled drag left Armory open');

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
