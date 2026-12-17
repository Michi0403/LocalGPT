[CmdletBinding()]
param([Parameter(Mandatory)][ValidateRange(1,65535)][int]$FixturePort, [string]$PreviewDirectory = '', [switch]$ChatOnly)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Disposable LocalGPT fixture only. Do not retain screenshots of user sessions.
if (-not $ChatOnly) {
    $training = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../src/LocalGPT/Components/Shared/ModelTrainingCatalog.razor')
    if ($training -notmatch '<DxButton\b(?=[^>]*data-companion="setup-request")(?=[^>]*Click="@RequestTrainingAsync")') {
        throw 'Training approval must retain its contextual help binding.'
    }
}
$driver = @'
const {chromium}=require('playwright-core'),assert=require('node:assert/strict');
async function check(port, dir) {
  assert(Number.isInteger(port)&&port>0&&port<65536);
  const host='http://127.0.0.1:'+port, errors=[];
  const browser=await chromium.launch({channel:'msedge',headless:true,args:['--disable-background-networking']});
  try {
    const page=await browser.newPage({viewport:{width:1440,height:940}});
    await page.route('**/*',r=>new URL(r.request().url()).origin===host?r.continue():r.abort());
    page.on('pageerror',e=>errors.push(e.name));
    page.on('response',r=>{if(r.status()>=400&&/peanut|taco-|companion|docfx-sky|paw-cursor/.test(r.url()))errors.push(r.status())});
    page.setDefaultTimeout(10000);
    const panel=page.locator('#peanut'), card=page.locator('a.welcome-card[href^="/chat"]').first();
    const snap=async name=>{if(dir) await page.screenshot({path:dir+'/'+name+'.png'})};
    const ready=async()=>{
      await page.goto(host+'/?toggledSidebar=true',{waitUntil:'domcontentloaded'});
      await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
      await page.locator('.page[data-testid="main-layout"]').waitFor();
    };
    if(process.argv[4]==='True'){
      await page.goto(host+'/Chat?toggledSidebar=true',{waitUntil:'domcontentloaded'});
      await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
      await page.locator('#touch-scratch').waitFor();
      await page.locator('.companion-logo').first().click();
      await page.locator('.peanut-voice').click();
      await page.locator('#peanut-close').click();
      await checkChat();
      assert.deepEqual(errors,[]);
      return;
    }
    await ready();
    await snap('home');
    await panel.waitFor();
    assert.match(await panel.innerText(),/Welcome to LocalGPT/);
    assert.match(await panel.innerText(),/Weaponized Taco/);
    assert.equal(await panel.getAttribute('data-cue'),'welcome');
    assert.equal(await panel.locator('.spoken').count(),0);
    assert.equal(await page.locator('#companion-catalog').count(),1);
    const paw=page.locator('#touch-scratch');
    await paw.waitFor();
    const brush=page.locator('[aria-label="Themes"]').first();
    const [paint,sizePaw]=await Promise.all([brush.boundingBox(),paw.boundingBox()]);
    assert(paint&&sizePaw&&Math.abs(paint.width-sizePaw.width)<1&&Math.abs(paint.height-sizePaw.height)<1);
    assert(Math.abs(paint.y-sizePaw.y)<2 && sizePaw.x>paint.x);
    assert.equal(await panel.locator('[data-taco-portrait]').count(),1);
    const taco=page.locator('#taco-poke');
    const mascot=taco.locator('img').first();
    const mask=await mascot.evaluate(el=>getComputedStyle(el.parentElement,'::after').maskImage);
    assert(mask.includes('/images/taco-noodle.webp')&&!mask.includes('/css/images/'));
    await page.waitForFunction(()=>document.querySelector('#taco-poke img + img')?.naturalWidth>0);
    const face=await taco.boundingBox();
    await page.mouse.move(face.x+face.width*.48,face.y+face.height*.81);
    await page.mouse.down();
    await page.mouse.move(face.x-34,face.y+face.height*.58,{steps:10});
    await page.locator('#peanut[data-trick=tug]').waitFor();
    await snap('tug');
    await page.mouse.up();
    await page.locator('#peanut[data-trick=toss]').waitFor();
    await page.locator('.taco-crack').first().waitFor();
    await snap('smack');
    assert.equal(await page.locator('.taco-crack').first().evaluate(el=>getComputedStyle(el).pointerEvents),'none');
    await page.waitForFunction(()=>document.querySelectorAll('.taco-crack').length===0);
    assert.equal(await page.locator('canvas.taco-stage').count(),0);
    assert.equal(await paw.getAttribute('aria-pressed'),'false');
    await page.mouse.move(2,2);
    await panel.waitFor({state:'hidden'});
    await page.locator('.companion-logo').first().click();
    await page.locator('#peanut.voicing .spoken').waitFor();
    const first=await page.locator('.spoken').textContent();
    await page.waitForFunction(word=>document.querySelector('#peanut .spoken')?.textContent&&document.querySelector('#peanut .spoken').textContent!==word,first);
    await paw.click();
    assert.equal(await paw.getAttribute('aria-pressed'),'true');
    await page.locator('#peanut-close').click();
    await page.goto(host+'/?toggledSidebar=false',{waitUntil:'domcontentloaded'});
    await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
    await page.locator('.first-run-status-grid').waitFor();
    await page.evaluate(()=>document.fonts.ready);
    await card.hover({position:{x:40,y:38}});
    await card.evaluate(el=>el.scrollIntoView({block:'center',behavior:'instant'}));
    await snap('cards');
    await card.hover({position:{x:40,y:38}});
    const b=await card.boundingBox();
    assert(await page.evaluate(b=>!!document.elementFromPoint(b.x+40,b.y+38)?.closest('a.welcome-card'),b));
    assert.notEqual(await card.evaluate(el=>getComputedStyle(el).backdropFilter),'none');
    await page.mouse.move(b.x+40,b.y+38);
    await page.mouse.down();
    await page.mouse.move(b.x+140,b.y+105,{steps:10});
    await page.mouse.up();
    await page.locator('#peanut.voicing .spoken').waitFor();
    assert.match(await panel.innerText(),/One model or a Council/);
    assert.equal(new URL(page.url()).pathname,'/');
    assert.equal(await page.locator('.companion-marks .localgpt-tear-void').count(),3);
    await snap('chat-tip');
    await page.locator('.peanut-voice').click();
    assert.equal(await page.locator('#peanut .spoken').count(),0);
    await page.locator('.peanut-links button').click();
    assert.match(await panel.innerText(),/PublisherStudio with LocalGPT/);
    assert.equal(await panel.locator('[data-guide-link]').getAttribute('href'),'https://localgptbymichi0403.legendarymichi.eu/publisherstudio/features#together');
    await ready();
    assert.equal(await panel.isVisible(),false);
    await card.focus();
    await page.keyboard.press('F1');
    assert.match(await panel.innerText(),/One model or a Council/);
    assert.equal(await paw.getAttribute('aria-pressed'),'true');
    assert.equal(await page.locator('.peanut-voice').getAttribute('aria-pressed'),'false');
    await paw.click();
    await page.keyboard.press('Escape');
    await panel.waitFor({state:'hidden'});
    assert.equal(await page.locator('html[data-companion-paw]').count(),0);
    await page.locator('[aria-label="Themes"]').first().click();
    const popup=page.locator('[role=dialog]:has(.themeswitcher-container)').last();
    await page.locator('.theme-sky-picker').waitFor();
    await snap('theme');
    const size=await popup.boundingBox();
    console.log('Theme dialog',size);
    assert(size.width>=1440*.8 && size.height>=940*.8);
    await page.locator('.theme-sky-picker').getByText('Pick color').click();
    const palette=page.locator('[class*=color-palette], dxbl-color-palette').first();
    await palette.waitFor();
    await snap('palette');
    await palette.locator('td').nth(8).click();
    await palette.waitFor({state:'hidden'});
    await page.waitForFunction(()=>/^#[0-9a-f]{6}$/i.test(document.documentElement.style.getPropertyValue('--localgpt-sky-accent')));
    const glass=page.locator('.theme-glass-amount input:visible').first();
    for(const n of [0,100]){
      await glass.fill(String(n));
      await glass.press('Tab');
      await page.waitForFunction(value=>JSON.parse(localStorage.getItem('LocalGPT.ShellSky'))?.glassPercent===value,n);
      for(const entry of [card,page.locator('.first-run-status-card').first()]){
        if(await entry.count()) assert.equal(await entry.evaluate(el=>getComputedStyle(el).backdropFilter==='none'),n===0);
      }
    }
    await page.setViewportSize({width:2400,height:1350});
    await page.waitForFunction(()=>document.querySelector('.themeswitcher-container')?.closest('[role=dialog]')?.getBoundingClientRect().width>=innerWidth*.8);
    await page.setViewportSize({width:1440,height:940});
    await page.getByRole('button',{name:'Done',exact:true}).first().click();
    await popup.waitFor({state:'hidden'});
    await page.goto(host+'/?toggledSidebar=false',{waitUntil:'domcontentloaded'});
    await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
    await page.locator('.first-run-status-grid').waitFor();
    await page.evaluate(()=>document.fonts.ready);
    await card.hover({position:{x:40,y:38}});
    await snap('glass');
    assert.equal(await card.evaluate(el=>getComputedStyle(el).backdropFilter==='none'),false);
    const mobile=await browser.newPage({viewport:{width:390,height:844},hasTouch:true,isMobile:true,reducedMotion:'reduce'});
    await mobile.route('**/*',r=>new URL(r.request().url()).origin===host?r.continue():r.abort());
    mobile.setDefaultTimeout(10000);
    mobile.on('pageerror',e=>errors.push(e.name));
    await mobile.goto(host+'/?toggledSidebar=false',{waitUntil:'domcontentloaded'});
    await mobile.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
    const tip=mobile.locator('#peanut');
    await tip.waitFor();
    assert(await tip.evaluate(el=>el.getBoundingClientRect().right<=innerWidth && el.scrollWidth<=el.clientWidth+1));
    await mobile.locator('#taco-poke').tap();
    assert.equal(await mobile.locator('.taco-stage').count(),0);
    await mobile.locator('#peanut-close').tap();
    await mobile.goto(host+'/?toggledSidebar=true',{waitUntil:'domcontentloaded'});
    await mobile.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
    await mobile.locator('#touch-scratch').tap();
    await mobile.locator('html[data-companion-paw]').waitFor({state:'attached'});
    await mobile.goto(host+'/?toggledSidebar=false',{waitUntil:'domcontentloaded'});
    await mobile.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
    const tile=mobile.locator('a.welcome-card[href^="/install"]').first();
    await mobile.locator('.first-run-status-grid').waitFor();
    await mobile.locator('html[data-companion-paw]').waitFor({state:'attached'});
    const box=await (await mobile.waitForFunction(()=>{
      const el=document.querySelector('a.welcome-card[href^="/install"]');
      if(!el?.isConnected||!el.offsetHeight)return false;
      el.scrollIntoView({block:'center',behavior:'instant'});
      const {x,y,width,height}=el.getBoundingClientRect();
      return width>90&&height>70&&y>=0&&y<innerHeight-60&&{x,y};
    })).jsonValue();
    const touch={pointerType:'touch',pointerId:72,isPrimary:true,button:0,clientY:box.y+55,clientX:box.x+36};
    await tile.dispatchEvent('pointerdown',touch);
    await tile.dispatchEvent('pointermove',{...touch,clientX:touch.clientX+64});
    assert(await mobile.locator('.companion-touch').isVisible());
    await tile.dispatchEvent('pointercancel',touch);
    assert(!await tip.isVisible());
    await tile.dispatchEvent('pointerdown',touch);
    await tile.dispatchEvent('pointermove',{...touch,clientX:touch.clientX+80});
    await tile.dispatchEvent('pointerup',{...touch,clientX:touch.clientX+80});
    await tip.waitFor();
    assert.match(await tip.innerText(),/Connect a model/);
    if(dir) await mobile.screenshot({path:dir+'/phone.png'});
    assert(await tip.evaluate(el=>el.getBoundingClientRect().right<=innerWidth && el.scrollWidth<=el.clientWidth+1));
    assert(!await mobile.locator('.companion-touch').isVisible());
    assert.equal(await mobile.locator('.taco-stage').count(),0);
    async function checkSetup(){
      if(await page.locator('#touch-scratch').getAttribute('aria-pressed')!=='true') await page.locator('#touch-scratch').click();
      // The open navigation drawer overlays the workbench on narrower desktops.
      await page.goto(host+'/install?section=guide&toggledSidebar=false',{waitUntil:'domcontentloaded'});
      await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
      await page.locator('html[data-companion-paw]').waitFor({state:'attached'});
      const catalog=await page.evaluate(()=>Array.from(document.querySelector('#companion-catalog').content.querySelectorAll('[data-component^="setup-"]'),
        el=>[el.dataset.component,el.dataset.guide,el.dataset.title]));
      const topics=new Map(catalog.map(([id,guide,title])=>[id,{anchor:guide.split('#')[1],title}]));
      assert(catalog.length>=64 && catalog.length===topics.size);
      const doc=await page.request.get(host+'/help-docs/guide/setup-controls.html',{headers:{Connection:'close'},maxRedirects:0});
      assert.equal(doc.status(),200);
      const html=await doc.text();
      await doc.dispose();
      for(const [id,{anchor,title}] of topics) assert(title&&anchor&&html.includes('id="'+anchor+'"'),id);
      const close=()=>page.locator('#peanut-close').click();
      const seen=new Set();
      const verify=async id=>{
        const {anchor,title}=topics.get(id);
        assert((await panel.locator('#peanut-task').textContent()).endsWith(title),id);
        assert.equal(await panel.locator('[data-controls-link]').getAttribute('href'),'/help-docs/guide/setup-controls.html#'+anchor);
        seen.add(id);
      };
      for(const [event,key] of [['OllamaReady','inventory'],['ModelInstalled','ready'],['BenchmarkTeamReady','team-ready'],['BenchmarkCompleted','bench-ready']]){
        await page.evaluate(cue=>window.localGptCompanion.notify(cue),event);
        await verify('setup-'+key);
        assert.equal(await panel.locator('.spoken').count(),0);
        await close();
      }
      // Only switch views and request explanations. Never click an installer, training or approval action.
      for(const section of ['guide','providers','local-ai']){
        const nav=page.locator('.install-workbench button[data-workbench-section="'+section+'"]');
        await nav.press('F1');
        await verify('setup-'+section);
        await close();
        await nav.click();
        const active=page.locator('.configuration-workbench-panel[data-workbench-section="'+section+'"]');
        await active.waitFor();
        if(section==='guide') await active.locator('.initial-setup-assistant [data-companion="setup-machine"]').first().waitFor({state:'attached'});
        const keys=await active.evaluate(el=>Array.from(el.querySelectorAll('[data-companion^="setup-"]'),n=>n.dataset.companion));
        assert(keys.length>=5,section);
        for(const key of new Set(keys)){
          await active.locator('[data-companion="'+key+'"]').first().dispatchEvent('keydown',{key:'F1',bubbles:true});
          await verify(key);
        }
        await close();
        if(section==='guide'){
          const install=active.locator('[data-companion="setup-pull"]').first();
          await install.scrollIntoViewIfNeeded();
          // Keep the entire stroke on the real button. Crossing other controls requests multi-topic help.
          const box=await install.boundingBox();
          assert(box && box.width>38 && box.height>0);
          const midpoint=box.x+box.width/2;
          const pointer={pointerType:'touch',pointerId:45,isPrimary:true,button:0,clientX:midpoint-16,clientY:box.y+box.height/2};
          await install.dispatchEvent('pointerdown',pointer);
          await install.dispatchEvent('pointermove',{...pointer,clientX:midpoint+16});
          await install.dispatchEvent('pointerup',{...pointer,clientX:midpoint+16});
          await verify('setup-pull');
          if(dir) await page.screenshot({path:dir+'/install-help.png'});
          await close();
        }
      }
      for(const key of ['machine','pull','tag','readiness','train','exchange','online','inventory'])
        assert(seen.has('setup-'+key),key);
      const missing=Array.from(topics.keys()).filter(id=>!seen.has(id));
      // A fresh profile lacks checkpoints and training routes. Exercise those hints separately
      // without querying a real provider or requesting approval.
      for(const id of missing){
        await page.evaluate(key=>{
          const button=document.createElement('button');
          button.type='button';
          button.dataset.companion=key;
          document.body.append(button);
          try{button.dispatchEvent(new KeyboardEvent('keydown',{key:'F1',bubbles:true}));}
          finally{button.remove();}
        },id);
        await verify(id);
      }
      if(missing.length) await close();
      assert.equal(seen.size,topics.size);
      console.log('Verified '+topics.size+' setup guide entries including '+missing.length+' isolated hints for absent controls, and all four progress events.');
    }
    async function checkChat() {
      await page.locator('#touch-scratch').click();
      await page.goto(host+'/Chat?toggledSidebar=false',{waitUntil:'domcontentloaded'});
      await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
      await page.locator('html[data-companion-paw]').waitFor({state:'attached'});
      await page.locator('#localgpt-chat-host .localgpt-send-button').first().waitFor();
      const close=()=>page.locator('#peanut-close').click();
      const expectTip=async(key)=>{
        await panel.waitFor();
        const info=await page.evaluate(key=>{
          const row=document.querySelector('#companion-catalog').content.querySelector('[data-component="chat-'+key+'"]');
          return {
            expected:row?.dataset.title, section:row?.dataset.guide.split('#')[1],
            title:document.querySelector('#peanut-task').textContent,
            link:document.querySelector('[data-controls-link]').getAttribute('href'),
            public:document.querySelector('[data-guide-link]').getAttribute('href')
          };
        },key);
        assert(info.expected && info.title.endsWith(info.expected),key+' received '+info.title);
        assert.equal(info.link,'/help-docs/guide/chat-controls.html#'+info.section,key);
        assert(info.public.startsWith('https://localgptbymichi0403.legendarymichi.eu/docs/guide/'));
        assert.equal(await panel.locator('[href="/help"]').count(),1);
      };
      const catalog=await page.evaluate(()=>Array.from(document.querySelector('#companion-catalog').content.querySelectorAll('[data-component^="chat-"]'),
        el=>[el.dataset.component,el.dataset.guide,el.dataset.title]));
      assert(catalog.length>=120);
      const doc=await page.request.get(host+'/help-docs/guide/chat-controls.html',{headers:{Connection:'close'},maxRedirects:0});
      assert.equal(doc.status(),200);
      const html=await doc.text();
      await doc.dispose();
      for(const [key,guide,title] of catalog){
        assert(title && guide.startsWith('chat-controls#') && html.includes('id="'+guide.split('#')[1]+'"'),key);
      }
      // A real drag begins and ends inside Send. Guard the test as well as the app against accidental submission.
      const editor=page.locator('#localgpt-chat-host textarea').first();
      await editor.waitFor();
      const sentinel='Unsaved fixture draft';
      const send=page.locator('#localgpt-chat-host .localgpt-send-button:visible').first();
      const drag=async(locator,key)=>{
        // DxAIChat can replace its initial composer as provider discovery completes.
        let b;
        for(let attempt=0;attempt<4&&!b;attempt++){
          await locator.hover();
          b=await locator.boundingBox();
        }
        assert(b&&b.width>20,key);
        const x=b.x+b.width/2, y=b.y+b.height/2;
        await page.mouse.move(x-10,y);
        await page.mouse.down();
        await page.mouse.move(x+10,y,{steps:4});
        await page.mouse.up();
        await expectTip(key);
        if(key==='send' && await editor.inputValue()===sentinel) await snap('send-help');
        await close();
      };
      await drag(send,'send');
      await editor.fill(sentinel);
      await page.waitForFunction(()=>!document.querySelector('#localgpt-chat-host .localgpt-send-button').disabled);
      await page.evaluate(()=>{
        window.missedScratch=false;
        document.addEventListener('click',e=>{
          if (!e.target.closest('.localgpt-send-button,.localgpt-upload-button,.chat-microphone-trigger,.localgpt-prompt-suggestion')) return;
          window.missedScratch=true;
          e.preventDefault();
          e.stopImmediatePropagation();
        },true);
      });
      await drag(send,'send');
      assert.equal(await editor.inputValue(),sentinel);
      await drag(page.locator('.localgpt-upload-button:visible').first(),'attach');
      await drag(page.locator('.chat-microphone-trigger:visible').first(),'microphone');
      assert.equal(await page.evaluate(()=>window.missedScratch),false);
      await editor.press('F1');
      await expectTip('compose');
      await close();
      const ribbon=page.locator('[data-testid=chat-configuration-ribbon]');
      const header=ribbon.locator(':scope > summary');
      await drag(header,'configuration');
      assert.equal(await ribbon.getAttribute('open'),null);
      await header.click();
      const covered=new Set();
      for (const section of ['provider','council','memory','architecture']) {
        const tab=ribbon.locator('button[data-workbench-section="'+section+'"]');
        await tab.press('F1');
        await expectTip(section);
        await close();
        await tab.click();
        const active=ribbon.locator('.configuration-workbench-panel[data-workbench-section="'+section+'"]');
        await active.waitFor();
        const keys=await active.evaluate(el=>Array.from(el.querySelectorAll('[data-companion^="chat-"]'),n=>n.dataset.companion));
        assert(keys.length>=4,section);
        for(const key of new Set(keys)){
          const control=active.locator('[data-companion="'+key+'"]').first();
          await control.dispatchEvent('keydown',{key:'F1',bubbles:true});
          await expectTip(key.slice(5));
          covered.add(key);
        }
        await close();
      }
      await header.click();
      for (const [selector,key] of [['team','team'],['models','preset'],['performance','performance'],['voice','microphone']]) {
        await page.locator('.chat-quick-'+selector).first().dispatchEvent('keydown',{key:'F1',bubbles:true});
        await expectTip(key);
        await close();
      }
      await page.locator('[data-testid=chat-session-tools-ribbon] > summary').click();
      for (const key of ['sessions','sandbox','contribution']) {
        await page.locator('[data-companion="chat-'+key+'"]').first().dispatchEvent('keydown',{key:'F1',bubbles:true});
        await expectTip(key);
        await close();
      }
      assert.equal(await editor.inputValue(),sentinel);
      console.log('Verified '+catalog.length+' catalog entries, '+covered.size+' rendered configuration topics, quick bar, live tools and draft preservation.');
    }
    for(const [path,title] of [['Chat','One model or a Council'],['install','Connect a model'],['council-teams','Build a team'],['test-lab','Test before training']]){
      await page.goto(host+'/'+path+'?toggledSidebar=true',{waitUntil:'domcontentloaded'});
      await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
      await page.locator('.companion-logo').first().click();
      await panel.waitFor();
      assert((await panel.innerText()).includes(title),path);
      assert.equal(await panel.count(),1);
      await page.locator('#peanut-close').click();
      if(path==='Chat') await checkChat();
      if(path==='install'){
        await page.evaluate(()=>window.localGptCompanion.notify('Unknown'));
        assert.equal(await panel.isVisible(),false);
        await page.evaluate(()=>window.localGptCompanion.notify('ProviderConnected'));
        await page.locator('#peanut[data-cue=connected]').waitFor();
        assert.match(await panel.innerText(),/The host answered/);
        assert.equal(await panel.locator('.spoken').count(),0);
        await page.locator('#peanut-close').click();
        await page.waitForFunction(()=>document.querySelector('#taco-poke img + img')?.naturalWidth>0);
        await page.evaluate(()=>window.localGptCompanion.notify('Scratch'));
        await page.locator('canvas.taco-stage').waitFor();
        assert.match(await panel.innerText(),/Connect a model/);
        await page.keyboard.press('Escape');
        await page.locator('canvas.taco-stage').waitFor({state:'detached'});
        // Count actual impacts even if an earlier mark has already faded on a busy machine.
        await page.evaluate(()=>{
          new MutationObserver(changes=>{
            for(const change of changes) for(const node of change.addedNodes)
              if(node.matches?.('canvas.taco-crack')) window.impacts++;
          }).observe(document.body,{childList:true});
        });
        for(const [anger,count] of [['Mild',1],['Annoyed',2],['Furious',3]]) {
          await page.evaluate(level=>{window.impacts=0;window.localGptCompanion.notify('Scratch',level)},anger);
          await page.locator('canvas.taco-stage:not(.taco-crack)').waitFor();
          await page.locator('canvas.taco-stage:not(.taco-crack)').waitFor({state:'detached'});
          assert.equal(await page.evaluate(()=>window.impacts),count,anger);
          if(count===3) await snap('furious');
          await page.keyboard.press('Escape');
          await page.waitForFunction(()=>document.querySelectorAll('.taco-stage').length===0);
        }
        await page.evaluate(()=>window.localGptCompanion.notify('Greeting'));
        await page.locator('#peanut[data-cue=welcome]').waitFor();
        assert.match(await panel.innerText(),/Welcome to LocalGPT/);
        await page.locator('#peanut-close').click();
        await checkSetup();
      }
    }
    assert.deepEqual(errors,[]);
    console.log('Passed five routes, seven cues, three anger levels, tug, toss, temporary crack, touch, reduced motion, logo voice, highlighting, scratch, links, F1, mute, preferences and popup.');
  }finally{await browser.close()}
}
check(Number(process.argv[2]),process.argv[3]).catch(e=>{console.error(e);process.exitCode=1;});
'@
$driver | & node --input-type=commonjs - $FixturePort $PreviewDirectory $ChatOnly.IsPresent
if ($LASTEXITCODE -ne 0) { throw 'LocalGPT companion regression.' }
