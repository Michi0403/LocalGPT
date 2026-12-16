[CmdletBinding()]
param([Parameter(Mandatory)][ValidateRange(1,65535)][int]$FixturePort, [string]$PreviewDirectory = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Disposable LocalGPT fixture only. Do not retain screenshots of user sessions.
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
    page.on('response',r=>{if(r.status()>=400&&/peanut|companion|docfx-sky|paw-cursor/.test(r.url()))errors.push(r.status())});
    page.setDefaultTimeout(10000);
    const panel=page.locator('#peanut'), card=page.locator('a.welcome-card[href^="/chat"]').first();
    const snap=async name=>{if(dir) await page.screenshot({path:dir+'/'+name+'.png'})};
    const ready=async()=>{
      await page.goto(host+'/?toggledSidebar=true',{waitUntil:'domcontentloaded'});
      await page.locator('#interactive-startup-overlay').waitFor({state:'hidden'});
      await page.locator('.page[data-testid="main-layout"]').waitFor();
    };
    await ready();
    await snap('home');
    await panel.waitFor();
    assert.match(await panel.innerText(),/Welcome to LocalGPT/);
    const paw=page.locator('#touch-scratch');
    assert.equal(await paw.getAttribute('aria-pressed'),'false');
    await page.locator('#peanut-close').click();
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
    await card.scrollIntoViewIfNeeded();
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
    assert.equal(await panel.locator('a').getAttribute('href'),'https://localgptbymichi0403.legendarymichi.eu/publisherstudio/features#together');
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
    await card.scrollIntoViewIfNeeded();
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
    await mobile.locator('#touch-scratch').tap();
    await mobile.locator('#peanut-close').tap();
    const tile=mobile.locator('a.welcome-card[href^="/install"]').first();
    await mobile.locator('.first-run-status-grid').waitFor();
    await tile.scrollIntoViewIfNeeded();
    const box=await tile.boundingBox();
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
    assert.deepEqual(errors,[]);
    console.log('Passed introduction, logo voice, highlighting, scratch, model help, links, F1, mute, preferences and popup.');
  }finally{await browser.close()}
}
check(Number(process.argv[2]),process.argv[3]).catch(e=>{console.error(e);process.exitCode=1;});
'@
$driver | & node --input-type=commonjs - $FixturePort $PreviewDirectory
if ($LASTEXITCODE -ne 0) { throw 'LocalGPT companion regression.' }
