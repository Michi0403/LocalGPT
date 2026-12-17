// Run with playwright-core and Edge against a disposable LocalGPT or public site fixture.
// node build/Assert-DocfxSky.cjs app|site <loopback-port|live> [capture-directory]
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require('playwright-core');
const { setTimeout: delay } = require('node:timers/promises');

const [surface, endpoint, output] = process.argv.slice(2);
assert(['app', 'site'].includes(surface));
const app = surface === 'app';
assert((!app && endpoint === 'live') || (/^\d+$/.test(endpoint) && +endpoint > 0 && +endpoint <= 65535));
const origin = endpoint === 'live' ? 'https://localgptbymichi0403.legendarymichi.eu' : 'http://127.0.0.1:' + endpoint;
const sky = '.localgpt-kawaii-sky';
const satellite = '.localgpt-kawaii-satellite';

// Both projects link DocFX's JS directly. Its drawing rules live in the larger
// documentation theme, so guard the shared app/site subset against visual drift.
function checkArtwork() {
    const read = file => fs.readFileSync(path.join(__dirname, '..', file), 'utf8').replace(/\s+/g,' ');
    const docs = read('docs/templates/localgpt/public/main.css');
    const shared = read('src/LocalGPT.Public/wwwroot/docfx-stars.css');
    for (const [first, last] of [
        ['.localgpt-kawaii-star { animation:', 'html.localgpt-kawaii-docs :is('],
        ['@keyframes localgpt-kawaii-star-glide {', '@keyframes localgpt-kawaii-star-pulse {'],
        ['@keyframes localgpt-kawaii-shooting-star {', '@keyframes localgpt-kawaii-satellite-orbit {']
    ]) {
        const start = docs.indexOf(first);
        const end = docs.indexOf(last, start);
        assert(start >= 0 && end > start && shared.includes(docs.slice(start,end).trim()), first);
    }
    for (const name of ['star-pulse', 'satellite-orbit']) {
        const start = docs.lastIndexOf('@keyframes localgpt-kawaii-' + name + ' {');
        const end = docs.indexOf('} }',start);
        assert(start >= 0 && end > start && shared.includes(docs.slice(start,end+3)), name);
    }
}

// A running transform can be hidden behind a solid shell. Check the actual composite
// against the same area with just the satellite hidden. Ignore faint twinkling stars.
async function paintedPixels(page, target) {
    const bounds = await target.boundingBox();
    assert(bounds && bounds.x >= 0 && bounds.y >= 0 && bounds.x + bounds.width <= page.viewportSize().width);
    const clip = { x: Math.floor(bounds.x), y: Math.floor(bounds.y),
        width: Math.ceil(bounds.width), height: Math.ceil(bounds.height) };
    const capture = async () => (await page.screenshot({clip})).toString('base64');
    const before = await capture();
    const hidden = await page.addStyleTag({content: satellite + ' {visibility:hidden!important}'});
    try {
        return await page.evaluate(async images => {
            const [a, b] = await Promise.all(images.map(async source => {
                const bytes = Uint8Array.from(atob(source), c => c.charCodeAt(0));
                const bitmap = await createImageBitmap(new Blob([bytes], {type:'image/png'}));
                const ctx = new OffscreenCanvas(bitmap.width, bitmap.height).getContext('2d');
                ctx.drawImage(bitmap, 0, 0);
                return ctx.getImageData(0, 0, bitmap.width, bitmap.height).data;
            }));
            let count = 0;
            for (let i = 0; i < a.length; i += 4) {
                if (Math.abs(a[i]-b[i]) + Math.abs(a[i+1]-b[i+1]) + Math.abs(a[i+2]-b[i+2]) > 75) count++;
            }
            return count;
        }, [before, await capture()]);
    } finally {
        await hidden.evaluate(el => el.remove());
    }
}

async function check(browser, width) {
    const desktop = width >= 768;
    const page = await browser.newPage({viewport: {width, height: 900}, deviceScaleFactor: 1, reducedMotion:'no-preference'});
    try {
        await page.route('**/*', route => new URL(route.request().url()).origin === origin ? route.continue() : route.abort());
        await page.goto(origin + (app ? '/chat' : '/'), {waitUntil:'domcontentloaded'});
        await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
        const target = page.locator(satellite).first();
        await target.waitFor({timeout:15000});
        await page.evaluate(() => document.fonts.ready);
        assert.equal(await page.locator(sky).count(), 1);
        assert.equal(await page.locator('.localgpt-kawaii-star').count(), desktop ? 112 : 48);
        assert.equal(await page.locator(satellite).count(), desktop ? 2 : 1);
        assert.equal(await target.locator('.localgpt-kawaii-satellite-panel').count(), 2);
        if (app) {
            const sizes = await page.locator('.page[data-testid="main-layout"]').evaluate(el => getComputedStyle(el).backgroundSize);
            assert.doesNotMatch(sizes, /421px|233px/);
            const contracts = await page.locator('link[href*="localgpt-theme-contract.css"]').evaluateAll(els => els.map(el => el.href));
            assert(contracts.length > 0 && contracts.every(url => new URL(url).searchParams.get('v')));
        }
        const start = await target.boundingBox();
        if (output) {
            const dir = path.join(output, surface + '-' + width);
            fs.mkdirSync(dir, {recursive:true, mode:0o700});
            const clip = {x:0, y:0, width, height:app ? 146 : 248};
            const startTime = performance.now();
            for (let i = 0; i < (desktop ? 72 : 1); i++) {
                await delay(Math.max(0, startTime + i * 125 - performance.now()));
                await page.screenshot({clip, path:path.join(dir, String(i).padStart(3,'0')+'.png')});
            }
            console.log(surface, width, 'recorded ms', Math.round(performance.now()-startTime));
        }
        await page.waitForFunction(([selector,x]) =>
            Math.abs(document.querySelector(selector).getBoundingClientRect().x - x) > 1, [satellite,start.x], {timeout:16000});
        const end = await target.boundingBox();
        const painted = await paintedPixels(page, target);
        console.log(surface, width, 'satellite x', start.x.toFixed(1), end.x.toFixed(1), 'painted pixels', painted);
        assert(painted >= 30, 'Satellite is obscured');
        if (!app) {
            await page.locator('#theme').click();
            assert.equal(await page.locator('html').getAttribute('data-theme'), 'day');
            assert(await paintedPixels(page, target) >= 30, 'Satellite is obscured in the day theme');
        }
        await page.emulateMedia({reducedMotion:'reduce'});
        assert.equal(await page.locator(sky + ' span').evaluateAll(nodes =>
            nodes.filter(el => getComputedStyle(el).animationName !== 'none').length), 0);
    } finally {
        await page.close();
    }
}

(async () => {
    checkArtwork();
    const browser = await chromium.launch({channel:'msedge', headless:true, args:['--disable-background-networking']});
    try {
        await check(browser, 1440);
        await check(browser, 390);
        await check(browser, 320);
    } finally {
        await browser.close();
    }
})().catch(err => {console.error(err); process.exitCode = 1;});
