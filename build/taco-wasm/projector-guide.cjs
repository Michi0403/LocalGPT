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
        if (await taco.isVisible()) await taco.locator('#peanut-close').click();
        const tip = taco.locator('#peanut-tip');
        const firmware = page.locator('.firmware-projector');
        const active = page.locator('[data-narrated]');
        async function expectStep(key) {
            const spot = page.locator('[data-narrated][data-trace-help="'+key+'"]');
            await spot.waitFor({state:'attached'});
            assert.equal(await active.count(),1);
            assert.equal(await spot.evaluate(el=>getComputedStyle(el).stroke),'rgb(186, 56, 23)');
        }
        // Computed styles in <defs> can differ from what the two <use> instances paint.
        async function painted(svg, key, cx, cy, radius) {
            const png = await svg.screenshot();
            const pixels = await page.evaluate(async ({image,cx,cy,radius}) => {
                const bitmap = await createImageBitmap(new Blob([Uint8Array.from(atob(image),c=>c.charCodeAt(0))],{type:'image/png'}));
                const canvas = new OffscreenCanvas(bitmap.width,bitmap.height);
                const ctx = canvas.getContext('2d');
                ctx.drawImage(bitmap,0,0);
                const counts = [];
                for (const [left,top,scale] of [[36,25,1],[234,299,.348]]) {
                    const x=(left+cx*scale)*bitmap.width/680, y=(top+cy*scale)*bitmap.height/430;
                    const r=radius*scale*bitmap.width/680;
                    const m=Math.ceil(r)+5;
                    const bytes=ctx.getImageData(Math.round(x)-m,Math.round(y)-m,m*2+1,m*2+1).data;
                    let count=0;
                    for(let i=0;i<bytes.length;i+=4) {
                        const distance = Math.hypot((i/4)%(2*m+1)-m,Math.floor(i/4/(2*m+1))-m);
                        if(Math.abs(distance-r)<3 && Math.abs(bytes[i]-186)+Math.abs(bytes[i+1]-56)+Math.abs(bytes[i+2]-23)<24) count++;
                    }
                    counts.push(count);
                }
                bitmap.close();
                return counts;
            },{image:png.toString('base64'),cx,cy,radius});
            console.log(key,'highlighted wall and acetate pixels',pixels);
            assert.ok(pixels[0]>80 && pixels[1]>5);
        }
        const clear = async () => {
            await taco.waitFor({state:'hidden'});
            await active.waitFor({state:'detached'});
        };
        await project('Orchard projection');
        await action('Open architecture projector');
        const drawing = view.locator('svg:has(.acetate)');
        await drawing.scrollIntoViewIfNeeded();
        await action('Explain drawing');
        await expectStep('revision');
        await tip.locator('.spoken').waitFor();
        assert.match(await tip.innerText(),/saved revision/);
        assert.doesNotMatch(await tip.innerText(),/Orchard|Harvest|Daily total|fixture|Hidden|Sensitive/);
        await expectStep('requirement');
        await expectStep('links');
        await painted(drawing,'project',498,38,26);
        await expectStep('files');
        await active.waitFor({state:'detached'});
        await taco.locator('#peanut-replay').click();
        await expectStep('revision');
        await page.keyboard.press('Escape');
        await clear();
        console.log('PASS revision, requirement, links, visible artifacts, replay, Escape and private labels');
        await action('View parent revision');
        await view.getByText('No capability link recorded.',{exact:true}).waitFor();
        await action('Explain drawing');
        await expectStep('revision');
        assert.match(await tip.innerText(),/no capability is linked/);
        assert.match(await tip.innerText(),/no visible artifact/);
        await action('View current revision');
        await clear();
        await action('Explain drawing');
        await expectStep('revision');
        await project('Empty projection');
        await clear();
        console.log('PASS missing evidence and cancellation on revision and project switches');
        // A muted voice still advances the visible words and diagram.
        if (await taco.isHidden()) await page.evaluate(()=>window.localGptCompanion.notify('Greeting'));
        const voice = taco.locator('.peanut-voice');
        if (await voice.getAttribute('aria-pressed') === 'true') await voice.click();
        assert.equal(await voice.getAttribute('aria-pressed'),'false');
        await page.keyboard.press('Escape');
        await clear();
        await page.emulateMedia({reducedMotion:'reduce'});
        const press = name => firmware.getByRole('button',{name,exact:true}).click();
        await press('Open firmware projector');
        const file = firmware.locator('input[type=file]');
        await page.waitForFunction(() => {
            const input = document.querySelector('.firmware-projector input[type=file]');
            return input && '_blazorInputFileNextFileId' in input;
        });
        const open = value => file.setInputFiles({name:'localgpt-plan.json',mimeType:'application/json',
            buffer:Buffer.from(typeof value === 'string' ? value : JSON.stringify(value))});
        const boardProfileKey = 'arduino-uno-r3', protocolKey = 'gpio.digital';
        const draft = {boardProfileKey, nodes:[
            {id:'p',kind:'BoardPin',label:'D2',pinKey:'D2',partKey:boardProfileKey},
            {id:'probe',kind:'Sensor',label:'Orchard counter'},
            {id:'missing',kind:'BoardPin',pinKey:'NO_PIN'}
        ], connections:[
            {id:'sample1',sourceNodeId:'probe',targetNodeId:'p',protocolKey},
            {id:'invalid',sourceNodeId:'probe',targetNodeId:'missing',protocolKey}
        ]};
        const assignment = {pinKey:'D2',gpio:2,sensorKey:'probe',function:'sampleCounter',protocolKey,metric:'items'};
        const plan = {boardProfileKey,wiringDraft:draft,pinAssignments:[assignment],protocolBindings:[
            {role:'TelemetryTransport',protocolKey:'transport.serial-json-lines',capabilityKey:'embedded.sensor.telemetry.publish',
             targetController:'EmbeddedTelemetry',targetMethod:'PublishSensorBatch'}
        ],arduinoSketch:'Hidden code fixture'};
        await open(plan);
        const board = firmware.locator('svg:has(.acetate)');
        await board.scrollIntoViewIfNeeded();
        await press('Explain drawing');
        await expectStep('endpoint');
        assert.doesNotMatch(await tip.innerText(),/sampleCounter|Orchard|D2|PublishSensorBatch|Hidden/);
        await expectStep('pin');
        const [x,y] = await active.evaluate(el=>[el.cx.baseVal.value,el.cy.baseVal.value]);
        await painted(board,'wiring',x,y,13);
        await expectStep('function');
        await press('Next connection');
        await clear();
        await press('Explain drawing');
        await expectStep('no-pin');
        await expectStep('no-function');
        await expectStep('warning');
        await page.keyboard.press('Escape');
        await clear();
        await firmware.getByText('Protocol and firmware layer',{exact:true}).click();
        await page.setViewportSize({width:390,height:844});
        await press('Explain drawing');
        await expectStep('endpoint');
        assert.doesNotMatch(await tip.innerText(),/function/);
        assert.match(await tip.innerText(),/warnings/);
        await page.keyboard.press('Escape');
        await clear();
        console.log('PASS sensor, pin, planned function, invalid draft, warnings, hidden layer and reduced motion on narrow screen');
    } finally { await browser.close(); }
}

check(process.argv[2]).catch(error => {
    console.error(error.message.slice(0,480));
    process.exitCode = 1;
});
