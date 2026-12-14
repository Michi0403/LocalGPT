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
            window.cues = 0;
            const start = OscillatorNode.prototype.start;
            OscillatorNode.prototype.start = function(t) {
                window.cues++;
                window.clock = this.context;
                return start.call(this,t);
            };
            // Meter the signal on a parallel branch of the live, connected output.
            const connect = AudioNode.prototype.connect;
            AudioNode.prototype.connect = function(...args) {
                const output = connect.apply(this,args);
                if (args[0] === this.context.destination) {
                    const tap = this.context.createAnalyser();
                    connect.call(this,tap);
                    window.meter = tap;
                }
                return output;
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
        await button.tap();
        await panel.waitFor();
        await page.locator('#peanut-tip .spoken').first().waitFor();
        await paw.waitFor();
        await page.waitForFunction(()=>document.documentElement.dataset.paw === 'rest');
        assert.equal(await paw.evaluate(p => getComputedStyle(p).pointerEvents), 'none');
        assert.equal(await panel.evaluate(p=>getComputedStyle(p).position),'fixed');
        const words = await page.locator('#peanut-tip span').count();
        assert.equal(await page.evaluate(()=>window.cues),words);
        await page.waitForFunction(()=>{
            if (!window.meter || window.clock?.state !== 'running') return false;
            const samples = new Float32Array(window.meter.fftSize);
            window.meter.getFloatTimeDomainData(samples);
            return samples.some(s=>Math.abs(s)>.001);
        });
        console.log(engine,'tapped score, live output detected, cues',words);
        const box = await panel.boundingBox();
        assert.ok(box.x>=0 && box.x+box.width<=391 && box.y>=0 && box.y+box.height<=845);
        await grid.evaluate(g=>g.scrollTop+=120);
        await page.waitForTimeout(100);
        assert.deepEqual(await panel.boundingBox(),box);
        assert.equal(await page.locator('html').getAttribute('data-paw'),'rest');
        assert.ok((await paw.boundingBox()).x > 340);
        if (process.env.PEANUT_PREVIEW) await page.screenshot({path:engine+'-tip.jpg',quality:90});
        await page.locator('#peanut.talking').waitFor({state:'hidden',timeout:12000});
        assert.ok(await panel.isVisible());
        await page.waitForFunction(()=>document.querySelector('#peanut.fading') && Number(getComputedStyle(document.getElementById('peanut')).opacity)<.99, null, {timeout:4200});
        await panel.waitFor({state:'hidden'});
        assert.ok(await paw.isVisible());
        await grid.evaluate(g=>g.scrollTop=0);
        await name.tap();
        await panel.waitFor();
        await page.waitForFunction(n=>window.cues>n,words);
        const previous = await page.evaluate(()=>window.cues);
        await page.locator('#peanut-replay').tap();
        await page.waitForFunction(n=>window.cues>n,previous);
        await page.locator('#peanut .peanut-voice').tap();
        assert.equal(await page.locator('#peanut .peanut-voice').getAttribute('aria-pressed'),'false');
        const before = await page.evaluate(()=>window.cues);
        await page.locator('#peanut-close').tap();
        await button.tap();
        await page.locator('#peanut-tip .spoken').first().waitFor();
        assert.equal(await page.evaluate(()=>window.cues),before);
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
