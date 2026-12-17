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
            window.tears = [];
            const start = AudioBufferSourceNode.prototype.start;
            AudioBufferSourceNode.prototype.start = function(...args) {
                const samples = this.buffer.getChannelData(0);
                const tear = {duration:this.buffer.duration, state:this.context.state, ended:false,
                    energy:samples.reduce((sum,n)=>sum+n*n,0)/samples.length};
                window.tears.push(tear);
                this.addEventListener('ended', () => tear.ended = true, {once:true});
                return start.apply(this,args);
            };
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
        const sounds = () => page.evaluate(()=>window.tears.length);
        await align();
        assert.equal(await sounds(),0);
        // Chromium supplies trusted multi-point touch input. Exercise the browser's
        // actual gesture negotiation and pointer cancellation, not scripted DOM events.
        if (engine === 'edge') {
            const input = await page.context().newCDPSession(page);
            async function swipe(x,y,dx,dy,slow=false) {
                for (let i=0; i<=12; i++) {
                    await input.send('Input.dispatchTouchEvent',{
                        type:i===0?'touchStart':'touchMove',
                        touchPoints:[{x:x+dx*i/12,y:y+dy*i/12,id:1}]
                    });
                    if (slow && (i === 4 || i === 8)) await page.waitForTimeout(260);
                }
                await input.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
            }
            const rect = await name.boundingBox();
            const r = await grid.boundingBox();
            await swipe(rect.x+15,rect.y+18,100,0);
            await page.locator('.scratch.finished').waitFor();
            assert.ok(await page.locator('.scratch.finished').evaluate(s=>s.getBBox().width>80));
            assert.equal(await sounds(),1);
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
            assert.equal(await sounds(),1, 'Scrolling must not play the scratch sound');
            await page.waitForTimeout(500);
            await grid.evaluate(g=>g.scrollTo(0,0));
            await page.locator('#touch-scratch').tap();
            await align();
            const score = await button.boundingBox();
            await swipe(score.x+8,score.y+12,56,85,true);
            await panel.waitFor();
            assert.ok(await page.locator('.scratch.finished').last().evaluate(s=>s.getBBox().height>70));
            assert.equal(await grid.evaluate(g=>g.scrollTop),0);
            const dragged = await sounds();
            assert.ok(dragged >= 4, 'Free scratching should repeat the sound while the finger moves');
            await page.waitForTimeout(310);
            assert.equal(await sounds(),dragged,'Sound should stop on release');
            await page.locator('#peanut-close').tap();
            await page.locator('#touch-scratch').tap();
            await align();
            await input.detach();
            console.log('Passed freehand score drag, default name drag and vertical scroll cancellation.');
        }
        const initial = await page.evaluate(()=>window.starts);
        const beforeTap = await sounds();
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
        await page.waitForFunction(n=>window.tears.length>n && window.tears.at(-1).ended, beforeTap);
        assert.equal(await sounds(),beforeTap+1);
        const tear = await page.evaluate(()=>window.tears.at(-1));
        assert.equal(tear.state,'running');
        assert.ok(tear.duration >= .084 && tear.duration <= .131 && tear.energy > .05);
        console.log(engine,'paper scratch played alongside voice',tear);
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
        // Exercise replay while audio is playing, after WebKit has begun decoding the clip.
        await page.waitForFunction(()=>!window.player.paused && window.player.currentTime > .1);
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
        await page.locator('#effects').tap();
        assert.equal(await page.locator('html').getAttribute('data-effects'),'off');
        const muted = await sounds();
        await button.tap();
        await panel.waitFor();
        await page.waitForTimeout(300);
        assert.equal(await sounds(),muted,'Muted effects must stay silent');
        await page.locator('#peanut-close').tap();
        await page.locator('#effects').tap();
        await page.emulateMedia({reducedMotion:'reduce'});
        await page.waitForFunction(()=>document.documentElement.dataset.effects==='off');
        await button.tap();
        await panel.waitFor();
        await page.waitForTimeout(300);
        assert.equal(await sounds(),muted,'Reduced motion must stay silent');
        await page.locator('#peanut-close').tap();

        // Both archived tags are fixed members of the public roster, including in the offline snapshot.
        const search = page.locator('#find-model');
        await search.fill('codex-nuts-gguf-base:all57');
        const rows = page.locator('#scores tbody tr');
        assert.equal(await rows.count(),1);
        await rows.first().locator('th button').tap();
        const note = page.locator('#pair-info');
        assert.equal(await rows.count(),2);
        assert.match(await note.innerText(),/three examples.*21 weight tensors/s);
        assert.match(await note.innerText(),/no answer to grade/i);
        assert.match(await rows.nth(1).locator('th').innerText(),/merged LoRA/);
        assert.equal(await panel.isVisible(),false);
        const unknown = rows.first().locator('td button.unknown').first();
        await unknown.tap();
        await panel.waitFor();
        assert.match(await page.locator('#peanut-tip').textContent(),/server error/);
        assert.match(await page.locator('#cell-info').textContent(),/No answer to grade/);
        await page.locator('#peanut-close').tap();
        await note.getByRole('button',{name:/Qwen2/}).tap();
        assert.equal(await rows.count(),2);
        assert.match(await rows.first().locator('th').innerText(),/Qwen2.5/);
        assert.match(await note.innerText(),/160 synthetic examples/);
        assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth),true);
        await page.locator('#reset').tap();
        assert.equal(await note.isVisible(),false);
        // A shared model must stay comparable in one grid, including on narrow screens.
        await page.goto(origin+'/#rx-calibration',{waitUntil:'networkidle'});
        await page.locator('#matrix.has-peanut').waitFor();
        assert.equal(new URL(page.url()).hash,'#models');
        assert.equal(await page.locator('#models table:not(.stock-answer)').count(),1);
        const hardware = page.locator('#hardware');
        const labels = await hardware.innerText();
        assert.match(labels,/M1 Max\s+32 GB unified memory/);
        assert.match(labels,/RTX 3060\s+12 GB VRAM · 16 GB DDR5 RAM/);
        assert.match(labels,/RX 7900 XTX\s+24 GB VRAM · 64 GB RAM/);
        // Recompute coverage independently from the recorded task outcomes.
        const rx = await page.evaluate(async () => {
            const response = await fetch('/results/latest');
            const {models} = await response.json();
            const routes = models.filter(m => m.platform === 'RX');
            const count = samples => samples.flatMap(m => m.taskOutcomes).join('').replace(/[-?]/g,'').length;
            const full = count(routes.filter(m => m.calibration).map(m => m.calibration));
            const split = count(routes.filter(m => m.recovery).flatMap(m => [m.recovery.original, m.recovery.continuation]));
            return {full, split};
        });
        const fmt = n => n.toLocaleString('en-US');
        assert.ok(rx.split > 0);
        const rxText = await hardware.getByRole('button',{name:/7900 XTX/}).innerText();
        assert.ok(rxText.includes(fmt(rx.full + rx.split) + ' of 23,075 NUTS cases finished'));
        assert.ok(rxText.includes(fmt(rx.full) + ' uninterrupted'));
        const snapshotText = await page.locator('#snapshot').innerText();
        assert.ok(snapshotText.includes(fmt(56800 + rx.full + rx.split) + ' NUTS cases finished'));
        assert.ok(snapshotText.includes(fmt(rx.split) + ' from interrupted runs count toward coverage only'));
        const total = await rows.count();
        assert.ok(total >= 225);
        await search.fill('qwen3:1.7b');
        assert.equal(await rows.count(),3);
        const rowLabels = await rows.locator('th').allInnerTexts();
        for (const [device, memory] of [
            ['M1 Max', '32 GB unified memory'],
            ['RTX 3060', '12 GB VRAM · 16 GB DDR5 RAM'],
            ['RX 7900 XTX', '24 GB VRAM · 64 GB RAM']
        ]) {
            assert.ok(rowLabels.some(text => text.includes(device) && text.includes(memory)),
                'Missing visible memory for ' + device);
        }
        await hardware.getByRole('button',{name:/7900 XTX/}).tap();
        assert.equal(await page.locator('#platform').inputValue(),'RX');
        assert.equal(await rows.count(),1);
        await page.locator('#find-task').fill('adaptive-model-benchmark 1');
        assert.equal(await rows.locator('td').count(),1);
        await rows.locator('td button').tap();
        assert.equal(await page.locator('#case-detail li').count(),10);
        assert.match(await page.locator('#case-detail').innerText(),/185 first try.*32768\/1024/s);
        assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth <= innerWidth),true);
        await page.locator('#peanut-close').tap();
        await page.locator('#find-task').fill('workbook');
        assert.match(await rows.locator('th').innerText(),/Not tested/);
        assert.equal(await page.locator('#case-detail').isVisible(),false);
        await page.locator('#coverage').selectOption('pending');
        assert.equal(await rows.count(),0);
        await page.locator('#reset').tap();
        assert.equal(await rows.count(),total);
        assert.equal(await hardware.locator('[aria-pressed=true]').count(),0);
        await page.locator('#show-media').tap();
        await page.locator('#platform').selectOption('RX');
        await search.fill('diffusers');
        const tiny = rows.filter({hasText:'seinpark/'});
        await tiny.getByRole('button',{name:/0 decoded files from 3 requests/}).tap();
        assert.match(await page.locator('#cell-info').innerText(),/3 failed/);
        assert.match(await page.locator('#case-detail a').getAttribute('href'),/RX-MEDIA/);
        await page.locator('#platform').selectOption('Mac');
        await rows.filter({hasText:'InstructPix2Pix'}).getByRole('button',{name:/blue square pixels/}).tap();
        assert.match(await page.locator('#case-detail a').getAttribute('href'),/GRAFT-EDIT-TASK/);
        assert.equal(await page.locator('#snapshot').innerText(),snapshotText);
        assert.equal(await page.locator('#models table:not(.stock-answer)').count(),1);
        await page.goto(origin+'/?pair=all57#models',{waitUntil:'networkidle'});
        await note.waitFor();
        assert.equal(await search.inputValue(),'all57');
        assert.equal(await rows.count(),2);
        assert.deepEqual(errors,[]);
        console.log(engine,'passed touch paw, score, model, voice, scrolling, fade, replay, mute and opt-out');
    } finally { await browser.close(); }
}

check(Number(process.argv[2]),process.argv[3]).catch(e=>{console.error(e);process.exitCode=1;});
'@
$driver | & node --input-type=commonjs - $FixturePort $Browser
if ($LASTEXITCODE -ne 0) { throw "Peanut touch regression in $Browser." }
