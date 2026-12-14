[CmdletBinding()]
param([Parameter(Mandatory)][ValidateRange(1,65535)][int]$FixturePort)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$driver = @'
// Run against an isolated public-site fixture with playwright-core and Microsoft Edge.
const { chromium } = require('playwright-core');
const assert = require('node:assert/strict');

async function check() {
    const port = Number(process.argv[2]);
    assert(Number.isInteger(port) && port > 0 && port <= 65535);
    const origin = 'http://127.0.0.1:' + port;
    const browser = await chromium.launch({
        channel: 'msedge', headless: true, ignoreDefaultArgs: ['--hide-scrollbars'],
        args: ['--disable-background-networking', '--disable-features=OverlayScrollbar']
    });
    try {
        const page = await browser.newPage({viewport: {width: 1250, height: 820}});
        await page.route('**/*', route => new URL(route.request().url()).origin === origin
            ? route.continue() : route.abort());
        const errors = [];
        page.on('pageerror', error => errors.push(error.message));
        page.setDefaultTimeout(6000);
        await page.goto(origin + '/#models', {waitUntil:'networkidle'});
        await page.locator('#scores tbody td').first().waitFor();
        const grid = page.locator('.scroll:has(#scores)');
        await grid.evaluate(panel => panel.scrollIntoView({block:'center', behavior:'instant'}));
        const frame = () => page.evaluate(() => new Promise(resolve =>
            requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));
        await frame();
        const {x, y, width, height} = await grid.boundingBox();
        const size = await grid.evaluate(panel => ({
            w: panel.clientWidth, h: panel.clientHeight, win: document.documentElement.clientWidth,
            top: scrollY, total: document.documentElement.scrollHeight
        }));
        assert(width - size.w > 8 && height - size.h > 8 && size.win < 1245, 'Enable non-overlay scrollbars for this check.');

        async function follow(x, y) {
            await page.mouse.move(x, y);
            await frame();
            const location = await page.locator('.localgpt-cursor-paw').evaluate(paw =>
                [paw.hidden, parseFloat(paw.style.left), parseFloat(paw.style.top), document.documentElement.dataset.paw]);
            assert.deepEqual(location, [false, x, y, 'mouse']);
        }
        async function handedOff() {
            await frame();
            const state = await page.evaluate(() => ({
                hidden: document.querySelector('.localgpt-cursor-paw').hidden,
                mode: document.documentElement.dataset.paw ?? null,
                stale: document.querySelectorAll('.scratch,.localgpt-paw-trail').length,
                cursor: getComputedStyle(document.documentElement).cursor
            }));
            assert(state.hidden && !state.mode && !state.stale, 'A stale paw or scratch remained while scrolling.');
            assert.match(state.cursor, /paw-cursor\.svg/);
        }
        async function drag(fromX, fromY, dx, dy) {
            await follow(800, 330);
            await page.mouse.move(fromX, fromY);
            await page.mouse.down();
            await page.mouse.move(fromX + dx, fromY + dy, {steps: 10});
            await handedOff();
            await page.mouse.up();
        }

        await drag(x + width - 7, y + 23, 0, 144);
        assert(await grid.evaluate(panel => panel.scrollTop > 0), 'Vertical grid thumb did not move.');
        await drag(x + 24, y + height - 7, 150, 0);
        assert(await grid.evaluate(panel => panel.scrollLeft > 0), 'Horizontal grid thumb did not move.');
        const before = await grid.evaluate(panel => panel.scrollTop);
        await follow(704, 438);
        await page.mouse.wheel(0, 354);
        await page.waitForFunction(top => document.querySelector('#scores').parentElement.scrollTop > top, before);
        await handedOff();
        await follow(714, 435);
        await grid.focus();
        await grid.evaluate(panel => panel.addEventListener('scrollend', () => panel.dataset.settled = 'yes', {once:true}));
        await page.keyboard.press('PageDown');
        await page.waitForFunction(top => {
            const panel = document.querySelector('#scores').parentElement;
            return panel.scrollTop > top && panel.dataset.settled === 'yes';
        }, before + 354);
        await handedOff();
        const thumb = 16 + (820 - 32) * (size.top + 410) / size.total;
        await drag(1244, thumb, 0, 104);
        assert(await page.evaluate(() => scrollY) > size.top, 'Page thumb did not move.');
        await follow(775, 214);
        await page.emulateMedia({forcedColors:'active'});
        await page.waitForFunction(() => document.documentElement.dataset.cursor === 'off');
        await page.mouse.move(820, 253);
        assert(await page.locator('.localgpt-cursor-paw').isHidden());
        assert.deepEqual(errors, []);
        console.log('Passed page and grid scrollbar drags, wheel, Page Down, paw recovery and forced colors.');
    } finally {
        await browser.close();
    }
}

check().catch(error => { console.error(error); process.exitCode = 1; });
'@
$driver | & node --input-type=commonjs - $FixturePort
if ($LASTEXITCODE -ne 0) { throw 'Public site scrollbar regression.' }
