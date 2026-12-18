// Use a disposable --companion fixture reopened on its isolated loopback port.
const {chromium} = require('playwright-core');
const assert = require('node:assert/strict');

async function check(origin) {
    assert.match(origin ?? '', /^http:\/\/127\.0\.0\.1:\d{1,5}$/);
    const browser = await chromium.launch({channel:process.env.TACO_BROWSER || 'chrome',
        headless:true, args:['--disable-background-networking']});
    try {
        const context = await browser.newContext({serviceWorkers:'block', viewport:{width:1440,height:940},
            reducedMotion:'no-preference', locale:'en-US'});
        await context.route('**/*', route =>
            new URL(route.request().url()).origin === origin ? route.continue() : route.abort());
        const page = await context.newPage();
        page.setDefaultTimeout(13000);
        await page.goto(origin + '/projects', {waitUntil:'domcontentloaded'});
        await page.locator('html.localgpt-interactive-ready').waitFor();
        const view = page.locator('#taco-projector');
        const project = name => page.locator('.project-select').filter({hasText:name}).click();
        const action = name => view.getByRole('button',{name,exact:true}).click();
        const taco = page.locator('#peanut');
        await page.waitForFunction(() => typeof window.localGptCompanion?.notify === 'function');
        if (await taco.isHidden()) await page.evaluate(()=>window.localGptCompanion.notify('Greeting'));
        const toggle = taco.locator('[data-armory-toggle]');
        await toggle.click();
        await taco.locator('[data-prop="Projector"]').click();
        const shortcut = taco.locator('.armory-projects a');
        await shortcut.waitFor();
        assert.equal(await shortcut.getAttribute('href'), '/projects');
        assert.equal(await shortcut.getAttribute('target'), '_blank');
        await toggle.click();
        await taco.locator('[data-prop="Noodle"]').click();
        assert.ok(await shortcut.isHidden());
        await taco.locator('#peanut-close').click();
        await project('Orchard projection');
        await action('Open architecture projector');
        const drawing = view.locator('svg[aria-hidden=true]').filter({has:page.locator('.acetate')});
        await drawing.waitFor();
        assert.notEqual(await drawing.locator('.marker').evaluate(el=>getComputedStyle(el).animationName),'none');
        const refs = await drawing.locator('use').evaluateAll(nodes => nodes.map(n=>n.getAttribute('href')));
        assert.equal(refs.length,2);
        assert.equal(refs[0],refs[1]);
        assert.match(refs[0],/^#trace-[a-f0-9]{32}$/);
        assert.equal(await drawing.locator('path.recorded').count(),3);
        assert.ok(await view.getByText('Service · OrchardCounter · Unapproved',{exact:true}).isVisible());
        await view.getByText('Configuration · Daily total',{exact:true}).waitFor();
        assert.doesNotMatch(await view.innerText(),/Wrong revision sample|Sensitive sample|Never projected|Hidden value fixture/);
        const ids = await view.locator('a').evaluateAll(links=>links.map(a=>[a.hash,!!document.querySelector(a.hash)]));
        assert.equal(ids.length,3);
        for (const [hash,ok] of ids) {
            assert.match(hash,/^#(?:revision|requirement|artifact)-[a-f0-9]{32}$/);
            assert.ok(ok);
        }
        // A bare fragment resolves to the site root under the Blazor base href.
        for (const [hash] of ids) {
            await view.locator('a[href$="' + hash + '"]').click();
            await page.waitForFunction(value => location.pathname === '/projects' && location.hash === value &&
                document.activeElement?.id === value.slice(1),hash);
            await drawing.waitFor();
        }
        await action('Pause');
        await view.getByRole('button',{name:'Resume',exact:true}).waitFor();
        assert.equal(await drawing.locator('.recorded').first().evaluate(path=>getComputedStyle(path).animationPlayState),'paused');
        await action('Replay');
        await page.waitForFunction(old=>!document.querySelector(old),refs[0]);
        await action('View parent revision');
        await view.getByText('No capability link recorded.',{exact:true}).waitFor();
        await view.getByText('No visible artifact linked in this revision.',{exact:true}).waitFor();
        assert.equal(await drawing.locator('path.missing').count(),2);
        assert.doesNotMatch(await view.innerText(),/OrchardCounter|Daily total/);
        await action('View current revision');
        await view.getByText('Configuration · Daily total',{exact:true}).waitFor();
        console.log('PASS matching acetate and wall, replay, parent, missing links and project metadata isolation');
        await page.emulateMedia({reducedMotion:'reduce'});
        assert.equal(await drawing.locator('.recorded').first().evaluate(path=>getComputedStyle(path).animationName),'none');
        await page.setViewportSize({width:390,height:844});
        await action('Enlarge drawing');
        await view.locator('.viewport.enlarged').waitFor();
        assert.ok(await view.locator('.viewport').evaluate(el=>el.scrollWidth>el.clientWidth));
        await action('Fit drawing');
        await page.waitForFunction(()=>!document.querySelector('.viewport.enlarged'));
        assert.ok(await view.evaluate(el=>el.scrollWidth<=el.clientWidth+1));
        await action('Close architecture projector');
        await drawing.waitFor({state:'detached'});
        await project('Empty projection');
        await page.locator('.project-select.selected').filter({hasText:'Empty projection'}).waitFor();
        await action('Open architecture projector');
        await view.getByText('No saved revisions or unassigned requirements to show.').waitFor();
        assert.doesNotMatch(await view.innerText(),/Orchard|Harvest|Daily total/);
        console.log('PASS reduced motion, narrow layout, zoom, dismissal and empty project');
    } finally { await browser.close(); }
}

check(process.argv[2]).catch(error => {
    console.error(error.message.slice(0,480));
    process.exitCode = 1;
});
