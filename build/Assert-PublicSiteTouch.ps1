[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(1,65535)][int]$FixturePort,
    [ValidateSet('webkit', 'edge')][string]$Browser = 'webkit'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Requires playwright-core and either its matching WebKit build or installed Microsoft Edge.
$driver = @'
const {chromium,webkit} = require('playwright-core');
const assert = require('node:assert/strict');

async function check(port, engine) {
    assert(Number.isInteger(port) && port > 0 && port < 65536);
    const origin = 'http://127.0.0.1:' + port;
    const browser = engine === 'webkit' ? await webkit.launch({headless:true}) :
        await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']});
    const errors = [];
    try {
        const page = await browser.newPage({viewport:{width:390,height:844},hasTouch:true,isMobile:true,deviceScaleFactor:1});
        await page.route('**/*', route => new URL(route.request().url()).origin === origin ? route.continue() : route.abort());
        page.on('pageerror', e => errors.push(e.message));
        page.setDefaultTimeout(7500);
        await page.addInitScript(() => {
            window.starts = 0;
            const play = HTMLMediaElement.prototype.play;
            HTMLMediaElement.prototype.play = function() {
                if (this instanceof HTMLAudioElement) {
                    window.player = this;
                    window.starts++;
                    if (window.refuse) return Promise.reject(new Error('Simulated blocked audio'));
                }
                return play.call(this);
            };
        });
        await page.goto(origin+'/#models',{waitUntil:'networkidle'});
        await page.locator('#matrix.has-peanut').waitFor();
        const panel = page.locator('#peanut'), paw = page.locator('.localgpt-cursor-paw');
        const grid = page.locator('.scroll:has(#scores)');
        const button = page.locator('#scores tbody tr').first().locator('td button').first();
        const name = page.locator('#scores tbody tr').first().locator('th');
        const align = async () => grid.evaluate(g=>g.scrollIntoView({block:'center',behavior:'instant'}));
        await align();
        // Chromium supplies trusted multi-point touch input. Exercise the browser's
        // actual gesture negotiation and pointer cancellation, not scripted DOM events.
        if (engine === 'edge') {
            const input = await page.context().newCDPSession(page);
            async function swipe(x,y,dx,dy) {
                for (let i=0; i<=12; i++) {
                    await input.send('Input.dispatchTouchEvent',{
                        type:i===0?'touchStart':'touchMove',
                        touchPoints:[{x:x+dx*i/12,y:y+dy*i/12,id:1}]
                    });
                }
                await input.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
            }
            const rect = await name.boundingBox();
            const r = await grid.boundingBox();
            await swipe(rect.x+15,rect.y+18,100,0);
            await page.locator('.scratch.finished').waitFor();
            assert.ok(await page.locator('.scratch.finished').evaluate(s=>s.getBBox().width>80));
            await panel.waitFor();
            await page.locator('#peanut-close').tap();
            await swipe(rect.x+30,r.y+r.height-56,0,-94);
            await page.waitForFunction(()=>document.querySelector('#scores').parentElement.scrollTop>20);
            assert.equal(await page.locator('.scratch').count(),0);
            assert.equal(await panel.isVisible(),false);
            await page.waitForTimeout(500);
            await swipe(r.x+r.width-24,r.y+r.height-58,-98,0);
            await page.waitForFunction(()=>document.querySelector('#scores').parentElement.scrollLeft>20);
            assert.equal(await panel.isVisible(),false);
            await page.waitForTimeout(500);
            await grid.evaluate(g=>g.scrollTo(0,0));
            await page.locator('#touch-scratch').tap();
            await align();
            const score = await button.boundingBox();
            await swipe(score.x+8,score.y+12,56,85);
            await panel.waitFor();
            assert.ok(await page.locator('.scratch.finished').last().evaluate(s=>s.getBBox().height>70));
            assert.equal(await grid.evaluate(g=>g.scrollTop),0);
            await page.locator('#peanut-close').tap();
            await page.locator('#touch-scratch').tap();
            await align();
            await input.detach();
            console.log('Passed freehand score drag, default name drag and vertical scroll cancellation.');
        }
        const initial = await page.evaluate(()=>window.starts);
        await button.tap();
        await panel.waitFor();
        await page.locator('#peanut-tip .spoken').first().waitFor();
        await paw.waitFor();
        await page.waitForFunction(()=>document.documentElement.dataset.paw === 'rest');
        assert.equal(await paw.evaluate(p => getComputedStyle(p).pointerEvents), 'none');
        assert.equal(await panel.evaluate(p=>getComputedStyle(p).position),'fixed');
        const words = await page.locator('#peanut-tip span').count();
        assert.equal(await page.evaluate(()=>window.starts),initial+1);
        await page.waitForFunction(()=>window.player && !window.player.paused && window.player.currentTime > .1);
        const pulses = await page.evaluate(async () => {
            const response = await fetch(window.player.src);
            const bytes = new DataView(await response.arrayBuffer());
            const hz = bytes.getUint32(24, true);
            let last = -Infinity, pulses = 0;
            for (let n = 44; n < bytes.byteLength; n += 2) {
                if (Math.abs(bytes.getInt16(n, true)) < 1000) continue;
                if (n - last > .035 * hz * 2) pulses++;
                last = n;
            }
            return pulses;
        });
        assert.equal(pulses,words);
        assert.equal(await page.locator('.scratch.finished').last().locator('.localgpt-tear-void').count(),3);
        console.log(engine,'media playback advanced, audible pulses',pulses,'for',words,'words, tap drew three claws');
        const box = await panel.boundingBox();
        assert.ok(box.x>=0 && box.x+box.width<=391 && box.y>=0 && box.y+box.height<=845);
        await grid.evaluate(g=>g.scrollTop+=120);
        await page.waitForTimeout(100);
        assert.deepEqual(await panel.boundingBox(),box);
        assert.equal(await page.locator('html').getAttribute('data-paw'),'scroll');
        const point = await paw.boundingBox();
        await grid.evaluate(g=>g.scrollTop+=1200);
        await page.waitForFunction(y=>document.querySelector('.localgpt-cursor-paw').getBoundingClientRect().y>y+18,point.y);
        const area = await grid.boundingBox();
        assert.ok(Math.abs(point.x + point.width - area.x - area.width) < 14);
        if (process.env.PEANUT_PREVIEW) await page.screenshot({path:engine+'-tip.jpg',quality:90});
        await page.locator('#peanut.talking').waitFor({state:'hidden',timeout:12000});
        assert.ok(await panel.isVisible());
        await page.waitForFunction(()=>document.querySelector('#peanut.fading') && Number(getComputedStyle(document.getElementById('peanut')).opacity)<.99, null, {timeout:4200});
        await panel.waitFor({state:'hidden'});
        assert.ok(await paw.isVisible());
        await grid.evaluate(g=>g.scrollTop=0);
        await name.tap();
        await panel.waitFor();
        await page.waitForFunction(n=>window.starts>n,initial+1);
        const previous = await page.evaluate(()=>window.starts);
        await page.locator('#peanut-replay').tap();
        await page.waitForFunction(n=>window.starts>n,previous);
        await page.locator('#peanut .peanut-voice').tap();
        assert.equal(await page.locator('#peanut .peanut-voice').getAttribute('aria-pressed'),'false');
        const before = await page.evaluate(()=>window.starts);
        await page.locator('#peanut-close').tap();
        await button.tap();
        await page.locator('#peanut-tip .spoken').first().waitFor();
        assert.equal(await page.evaluate(()=>window.starts),before);
        await page.locator('#peanut-close').tap();
        await page.evaluate(()=>{window.refuse=true;});
        await button.tap();
        await page.locator('#peanut .peanut-voice').tap();
        await page.locator('#peanut-replay:text-is("Retry sound")').waitFor();
        await page.evaluate(()=>{window.refuse=false;});
        await page.locator('#peanut-replay').tap();
        await page.waitForFunction(()=>!window.player.paused && window.player.currentTime > .1);
        await page.locator('#peanut-close').tap();
        await page.locator('#paw').tap();
        await paw.waitFor({state:'hidden'});
        await page.locator('#paw').tap();
        await paw.waitFor();
        assert.deepEqual(errors,[]);
        console.log(engine,'passed touch paw, score, model, voice, scrolling, fade, replay, mute and opt-out');
    } finally { await browser.close(); }
}

check(Number(process.argv[2]),process.argv[3]).catch(e=>{console.error(e);process.exitCode=1;});
'@
$driver | & node --input-type=commonjs - $FixturePort $Browser
if ($LASTEXITCODE -ne 0) { throw "Peanut touch regression in $Browser." }
