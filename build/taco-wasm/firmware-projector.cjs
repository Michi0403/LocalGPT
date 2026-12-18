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
        const panel = page.locator('.firmware-projector');
        const action = name => panel.getByRole('button',{name,exact:true}).click();
        await action('Open firmware projector');
        const file = panel.locator('input[type=file]');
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
        const drawing = panel.locator('.screen svg');
        const info = panel.locator('[aria-live="polite"]').filter({has:page.locator('strong')});
        const status = panel.locator('p[role=status]');
        const reject = async value => {
            await open(value);
            await status.filter({hasText:'Could not read'}).waitFor();
            assert.equal(await drawing.count(),0);
            assert.doesNotMatch(await panel.innerText(),/Orchard|sampleCounter/);
        };
        // Blazor attaches the file listener after the popup has rendered.
        await file.waitFor();
        await page.waitForFunction(() => {
            const input = document.querySelector('.firmware-projector input[type=file]');
            return input && '_blazorInputFileNextFileId' in input;
        });
        await open(plan);
        await drawing.waitFor();
        await action('Pause');
        await drawing.locator('.trace.still').waitFor({state:'attached'});
        assert.equal(await drawing.locator('.trace').evaluate(el=>getComputedStyle(el).animationPlayState),'paused');
        await action('Resume');
        await action('Replay');
        const refs = await drawing.locator('use').evaluateAll(nodes=>nodes.map(el=>el.getAttribute('href')));
        assert.equal(refs.length,2);
        assert.equal(refs[0],refs[1]);
        assert.equal(await drawing.locator('[data-pin]').count(),23);
        assert.match(await info.innerText(),/sampleCounter items/);
        assert.match(await info.innerText(),/EmbeddedTelemetry.PublishSensorBatch/);
        assert.doesNotMatch(await info.innerText(),/PIN_NOT_IN_PROFILE/);
        assert.doesNotMatch(await panel.innerText(),/Hidden code fixture/);
        await page.waitForFunction(()=>getComputedStyle(document.querySelector('.circuit .trace')).strokeDashoffset==='0px');
        await panel.getByText('Protocol and firmware layer',{exact:true}).click();
        await info.getByText(/Planned function/).waitFor({state:'detached'});
        await panel.getByText('Protocol and firmware layer',{exact:true}).click();
        await action('Next connection');
        await info.locator('.warning').filter({hasText:'PIN_NOT_IN_PROFILE'}).waitFor();
        assert.equal(await drawing.locator('.trace').count(),0);
        assert.doesNotMatch(await info.innerText(),/sampleCounter/);
        console.log('PASS saved plan, shared drawing, exact handler, plan telemetry, playback, layers and connection warnings');
        await page.emulateMedia({reducedMotion:'reduce'});
        await open(draft);
        await info.getByText(/sample1/).waitFor();
        assert.doesNotMatch(await info.innerText(),/PublishSensorBatch|sampleCounter/);
        assert.equal(await drawing.locator('.trace').evaluate(el=>getComputedStyle(el).animationName),'none');
        assert.ok(await panel.locator('.motion').first().isHidden());
        await page.setViewportSize({width:390,height:844});
        await action('Enlarge drawing');
        await panel.locator('.screen.large').waitFor();
        assert.ok(await panel.locator('.screen').evaluate(el=>el.scrollWidth>el.clientWidth));
        await action('Fit drawing');
        await panel.locator('.screen.large').waitFor({state:'detached'});
        assert.ok(await panel.evaluate(el=>el.scrollWidth<=el.clientWidth+1));
        await reject({...plan,boardProfileKey:'different'});
        await open({...plan,pinAssignments:[assignment,assignment]});
        await info.getByText(/No unique assignment/).waitFor();
        assert.doesNotMatch(await info.innerText(),/sampleCounter/);
        await open({...plan,protocolBindings:[...plan.protocolBindings,...plan.protocolBindings]});
        await info.getByText(/No unique LocalGPT telemetry binding/).waitFor();
        assert.match(await info.innerText(),/sampleCounter/);
        assert.doesNotMatch(await info.innerText(),/PublishSensorBatch/);
        await reject({...draft,nodes:[...draft.nodes,draft.nodes[0]]});
        await open({...draft,connections:[]});
        await panel.getByText('No saved connections to trace.').waitFor();
        await reject(JSON.stringify(draft).replace('"nodes":','"nodes":[],"nodes":'));
        await open({...draft,connections:[{...draft.connections[0],sourceNodeId:'absent'}]});
        await info.locator('.warning').filter({hasText:'CONNECTION_ENDPOINT'}).waitFor();
        assert.equal(await drawing.locator('.trace').count(),0);
        await open(' '.repeat(1048577));
        await status.filter({hasText:'Embedded:ProjectionBytes'}).waitFor();
        assert.equal(await drawing.count(),0);
        await action('Close firmware projector');
        await file.waitFor({state:'detached'});
        console.log('PASS bare draft, reduced motion, narrow layout, zoom, mismatched board, duplicate IDs, ambiguous handler and empty draft');
    } finally { await browser.close(); }
}

check(process.argv[2]).catch(error => {
    console.error(error.message.slice(0,480));
    process.exitCode = 1;
});
